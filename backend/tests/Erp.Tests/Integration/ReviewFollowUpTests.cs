using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Entities;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Consultations.Services;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Legal;
using Erp.Modules.Core.Services.Notifications;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Endpoints;
using Erp.Modules.Inpatient.Entities;
using Erp.Modules.Inpatient.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Patients;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Xunit;
using static Erp.Modules.Core.Endpoints.PatientRegistryEndpoints;

namespace Erp.Tests.Integration;

// Remaining review findings and small gaps: background passes isolate a failing item (L-11), merge warnings (M-12),
// the walk-in history access notice (M-02), the upload size (P-07), booking refund times, remote sign-out notices and the
// legal publication rules. Runs on its own database with the legal placeholders published (desk registration needs them).
[Collection("IntegrationTests")]
public class ReviewFollowUpTests : IClassFixture<LegalTestWebApplicationFactory>
{
    private const string WithInpatient = "[\"HospitalBookings\",\"Inpatient\"]";
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly LegalTestWebApplicationFactory _factory;

    public ReviewFollowUpTests(LegalTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task StayCensus_OneFailingAdmission_NeverStopsTheOthers_AndIsRetriedNextRun()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var beds = await SetUpBedsAsync(tenant, 2);
        var failing = await AdmitAsync(tenant, beds[0], (await s.RegisterPatientAsync(tenant.TenantId)).PatientId);
        var healthy = await AdmitAsync(tenant, beds[1], (await s.RegisterPatientAsync(tenant.TenantId)).PatientId);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InpatientDbContext>();
        var earlier = DateTimeOffset.UtcNow.AddDays(-3);
        var ids = new[] { failing.Id, healthy.Id };
        await db.Admissions.Where(a => ids.Contains(a.Id)).ExecuteUpdateAsync(x => x.SetProperty(a => a.AdmittedAtUtc, earlier));
        await db.BedStays.Where(st => ids.Contains(st.AdmissionId)).ExecuteUpdateAsync(x => x.SetProperty(st => st.StartedAtUtc, earlier));

        await using (await FailWritesAsync("inpatient.stay_charge_days", "INSERT", "NEW.\"AdmissionId\"", failing.Id))
        {
            await scope.ServiceProvider.GetRequiredService<StayCensusRunner>().RunAsync(DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Equal(0, await db.StayChargeDays.CountAsync(d => d.AdmissionId == failing.Id));
            Assert.InRange(await db.StayChargeDays.CountAsync(d => d.AdmissionId == healthy.Id), 3, 4);
        }

        await scope.ServiceProvider.GetRequiredService<StayCensusRunner>().RunAsync(DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.InRange(await db.StayChargeDays.CountAsync(d => d.AdmissionId == failing.Id), 3, 4);
    }

    [Fact]
    public async Task StaleChargeSweep_AndRequestExpiry_IsolateAFailingItem()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var first = await NewAppPatientAsync(s);
        var second = await NewAppPatientAsync(s);
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);
        Assert.Equal(HttpStatusCode.OK, (await first.Client.PostAsync($"/api/hospital-bookings/schedules/slots/{slots[0].Id}/hold", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.Client.PostAsync($"/api/hospital-bookings/schedules/slots/{slots[1].Id}/hold", null)).StatusCode);

        using var scope = _factory.Services.CreateScope();
        var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var slotIds = slots.Select(x => x.Id).ToArray();
        await hospitalDb.ScheduleSlots.Where(x => slotIds.Contains(x.Id)).ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.Status, HospitalSlotStatus.Booked)
            .SetProperty(x => x.HeldUntilUtc, (DateTimeOffset?)null)
            .SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow.AddHours(-1)));
        var failingBooking = await hospitalDb.Bookings.AsNoTracking().SingleAsync(b => b.ScheduleSlotId == slots[0].Id);
        var hospitalCleanup = scope.ServiceProvider.GetServices<IHostedService>().OfType<ExpiredHospitalSlotCleanupService>().Single();

        await using (await FailWritesAsync("hospital_bookings.bookings", "UPDATE", "OLD.\"Id\"", failingBooking.Id))
        {
            await hospitalCleanup.CancelStalePendingChargesAsync(CancellationToken.None);
            Assert.Equal(BookingStatus.PendingPayment, (await hospitalDb.Bookings.AsNoTracking().SingleAsync(b => b.Id == failingBooking.Id)).Status);
            Assert.Equal(BookingStatus.Cancelled, (await hospitalDb.Bookings.AsNoTracking().SingleAsync(b => b.ScheduleSlotId == slots[1].Id)).Status);
        }

        await hospitalCleanup.CancelStalePendingChargesAsync(CancellationToken.None);
        Assert.Equal(BookingStatus.Cancelled, (await hospitalDb.Bookings.AsNoTracking().SingleAsync(b => b.Id == failingBooking.Id)).Status);

        // Consultation requests past their window: the same isolation
        var requests = new List<Guid>();
        foreach (var patient in new[] { first, second })
        {
            var created = await patient.Client.PostAsJsonAsync("/api/v1/consultations",
                new Erp.Modules.Consultations.Endpoints.ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Headache since yesterday", true), Json);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            requests.Add((await created.Content.ReadFromJsonAsync<Erp.Modules.Consultations.Endpoints.ConsultationEndpoints.ConsultationResponse>(Json))!.Id);
        }

        var consultationsDb = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        await consultationsDb.Consultations.Where(c => requests.Contains(c.Id))
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.ExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
        var consultationCleanup = scope.ServiceProvider.GetServices<IHostedService>().OfType<ExpiredSlotCleanupService>().Single();

        await using (await FailWritesAsync("consultations.consultations", "UPDATE", "OLD.\"Id\"", requests[0]))
        {
            await consultationCleanup.ExpireUnansweredRequestsAsync(CancellationToken.None);
            Assert.NotEqual(ConsultationStatus.Expired, (await consultationsDb.Consultations.AsNoTracking().SingleAsync(c => c.Id == requests[0])).Status);
            Assert.Equal(ConsultationStatus.Expired, (await consultationsDb.Consultations.AsNoTracking().SingleAsync(c => c.Id == requests[1])).Status);
        }

        await consultationCleanup.ExpireUnansweredRequestsAsync(CancellationToken.None);
        Assert.Equal(ConsultationStatus.Expired, (await consultationsDb.Consultations.AsNoTracking().SingleAsync(c => c.Id == requests[0])).Status);
    }

    [Fact]
    public async Task Merge_WhenBothPatientsAreAdmitted_KeepsTheDuplicatesAdmission_AndTellsTheDesk()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var consent = await PatientRegistryTests.HealthConsentAsync(s);
        var keep = await PatientRegistryTests.RegisterAsync(tenant.Reception.Client, PatientRegistryTests.NewPatient(consent));
        var duplicate = await PatientRegistryTests.RegisterAsync(tenant.Reception.Client,
            PatientRegistryTests.NewPatient(consent, keep.DateOfBirth) with { FullName = keep.FullName, ConfirmNotDuplicate = true });
        var beds = await SetUpBedsAsync(tenant, 2);
        await AdmitAsync(tenant, beds[0], keep.PatientId);
        var duplicateAdmission = await AdmitAsync(tenant, beds[1], duplicate.PatientId);

        // The duplicate's money at the tenant: a stay charge and a deposit of the open admission, and an outpatient charge
        var stayCharge = Guid.NewGuid();
        var outpatientCharge = Guid.NewGuid();
        var deposit = Guid.NewGuid();
        using (var seed = _factory.Services.CreateScope())
        {
            var accounting = seed.ServiceProvider.GetRequiredService<AccountingDbContext>();
            accounting.ChargeItems.Add(Charge(stayCharge, tenant.TenantId, tenant.CenterId, duplicate.PatientId, EncounterTypes.Inpatient, duplicateAdmission.Id));
            accounting.ChargeItems.Add(Charge(outpatientCharge, tenant.TenantId, tenant.CenterId, duplicate.PatientId, EncounterTypes.Outpatient, Guid.NewGuid()));
            accounting.PatientAccountEntries.Add(PatientAccountEntry.Create(deposit, tenant.TenantId, duplicate.PatientId, EncounterTypes.Inpatient, duplicateAdmission.Id,
                AccountEntryType.Deposit, 500m, "EGP", "Cash", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            await accounting.SaveChangesAsync();
        }

        var merged = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{keep.PatientId}/merge",
            new MergePatientsRequest(duplicate.PatientId, "Registered twice at the desk"), Json);
        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);
        var result = (await merged.Content.ReadFromJsonAsync<PatientMergeResponse>(Json))!;
        Assert.Equal(SourceOpenAdmissionKeptWarning, Assert.Single(result.Warnings!));

        using var scope = _factory.Services.CreateScope();
        var inpatient = scope.ServiceProvider.GetRequiredService<InpatientDbContext>();
        Assert.Equal(duplicate.PatientId, await inpatient.Admissions.AsNoTracking().Where(a => a.Id == duplicateAdmission.Id).Select(a => a.PatientId).SingleAsync());

        // The kept admission's charges and deposit stay with it on the duplicate; everything else moves
        var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
        Assert.Equal(duplicate.PatientId, await accountingDb.ChargeItems.AsNoTracking().Where(c => c.Id == stayCharge).Select(c => c.PatientId).SingleAsync());
        Assert.Equal(duplicate.PatientId, await accountingDb.PatientAccountEntries.AsNoTracking().Where(e => e.Id == deposit).Select(e => e.PatientId).SingleAsync());
        Assert.Equal(keep.PatientId, await accountingDb.ChargeItems.AsNoTracking().Where(c => c.Id == outpatientCharge).Select(c => c.PatientId).SingleAsync());

        // The list and undo responses carry no warning (it is only known at merge time)
        var listed = await tenant.Reception.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<PatientMergeResponse>>("/api/v1/tenant/patient-merges", Json);
        Assert.Null(Assert.Single(listed!.Items, m => m.Id == result.Id).Warnings);
    }

    [Fact]
    public async Task MergeUndo_DeliveredBeforeTheMerge_LeavesTheMergeNothingToMove()
    {
        var (tenantId, branchId, source, target, mergeId, charge) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        using (var seed = _factory.Services.CreateScope())
        {
            var accounting = seed.ServiceProvider.GetRequiredService<AccountingDbContext>();
            accounting.ChargeItems.Add(Charge(charge, tenantId, branchId, source, EncounterTypes.Outpatient, Guid.NewGuid()));
            await accounting.SaveChangesAsync();
        }

        var now = DateTimeOffset.UtcNow;
        using (var scope = _factory.Services.CreateScope())
        {
            await new Erp.Modules.Accounting.Handlers.PatientMergeHandlers(scope.ServiceProvider.GetRequiredService<AccountingDbContext>())
                .Handle(new PatientMergeUndoneIntegrationEvent(mergeId, tenantId, source, target, Guid.NewGuid(), now), CancellationToken.None);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            await new Erp.Modules.Accounting.Handlers.PatientMergeHandlers(scope.ServiceProvider.GetRequiredService<AccountingDbContext>())
                .Handle(new PatientsMergedIntegrationEvent(mergeId, tenantId, source, target, Guid.NewGuid(), now), CancellationToken.None);
        }

        using var check = _factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<AccountingDbContext>();
        Assert.Equal(source, await db.ChargeItems.AsNoTracking().Where(c => c.Id == charge).Select(c => c.PatientId).SingleAsync());
        var moves = await db.Set<PatientRecordMove>().AsNoTracking().Where(m => m.MergeId == mergeId).ToListAsync();
        Assert.Equal(PatientRecordMoves.MergeUndoneMarker, Assert.Single(moves).EntityType);
    }

    [Fact]
    public async Task MergedAwayDependent_TakesNoOnlineBookingOrSlotHold()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var consent = await PatientRegistryTests.HealthConsentAsync(s);
        var dob = new DateOnly(1987, 4, 4);
        var nationalId = IdentityProtectionAndQueueDisplayTests.ValidNationalId(dob);
        var registered = await s.Root.PostAsync("/api/v1/core/auth/register-patient", IdentityProtectionAndQueueDisplayTests.RegistrationPayload(nationalId, null, null, dob));
        var registeredRaw = await registered.Content.ReadAsStringAsync();
        Assert.True(registered.StatusCode == HttpStatusCode.OK, registeredRaw);
        var guardian = JsonSerializer.Deserialize<AuthEndpoints.RegisterPatientResponse>(registeredRaw, Json)!;
        var guardianClient = TestAuthHelper.CreateAuthenticatedClient(_factory, guardian.Token);
        await ScenarioHelper.AcceptAllPendingAsync(guardianClient);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            PatientRegistryTests.NewPatient(consent, dob) with { NationalId = nationalId }, Json)).StatusCode);

        var linked = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{guardian.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.Parent, NewDependent: new NewDependentInput($"Merged Child {Guid.NewGuid().ToString("N")[..6]}", new DateOnly(2021, 1, 1), Gender.Female, consent)), Json);
        var linkedRaw = await linked.Content.ReadAsStringAsync();
        Assert.True(linked.StatusCode == HttpStatusCode.Created, linkedRaw);
        var childId = JsonSerializer.Deserialize<DependentLinkResponse>(linkedRaw, Json)!.DependentPatientId;
        var keep = await PatientRegistryTests.RegisterAsync(tenant.Reception.Client, PatientRegistryTests.NewPatient(consent, new DateOnly(2021, 1, 1)));
        var merged = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{keep.PatientId}/merge",
            new MergePatientsRequest(childId, "Registered twice at the desk"), Json);
        Assert.True(merged.StatusCode == HttpStatusCode.OK, await merged.Content.ReadAsStringAsync());

        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);
        await ScenarioHelper.AssertErrorAsync(await guardianClient.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/online",
            new CreateOnlineBookingRequest(slots[0].Id, DependentPatientId: childId), Json), HttpStatusCode.Conflict, "PATIENT_MERGED");
        await ScenarioHelper.AssertErrorAsync(await guardianClient.PostAsync($"/api/v1/hospital-bookings/schedules/slots/{slots[1].Id}/hold?dependentPatientId={childId}", null),
            HttpStatusCode.Conflict, "PATIENT_MERGED");
    }

    [Fact]
    public async Task WalkInNotice_ForConcurrentWalkIns_IsSentOnce()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await NewAppPatientAsync(s);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<MediatR.IPublisher>().Publish(
                new WalkInBookingRecordedIntegrationEvent(Guid.NewGuid(), patient.PatientId, tenant.TenantId, tenant.CenterId, DateTimeOffset.UtcNow));
        })));

        using var check = _factory.Services.CreateScope();
        var core = check.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Equal(1, await core.Notifications.CountAsync(n => n.RecipientUserId == patient.UserId && n.Type == NotificationTypeCatalog.HistoryAccessApprovalAvailable));
    }

    [Fact]
    public async Task BookingReminders_OneFailingBooking_NeverStopsTheOthers_AndIsRetriedNextPass()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);
        var bookingIds = new List<Guid>();
        foreach (var slot in slots)
        {
            var patient = await NewAppPatientAsync(s);
            var walkIn = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
                new CreateWalkInBookingRequest(patient.PatientId, BookingPaymentMethod.Cash, ScheduleSlotId: slot.Id), Json);
            Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);
            bookingIds.Add((await walkIn.Content.ReadFromJsonAsync<BookingResponse>(Json))!.Id);
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var soon = DateTimeOffset.UtcNow.AddMinutes(30);
        await db.Bookings.Where(b => bookingIds.Contains(b.Id)).ExecuteUpdateAsync(set => set
            .SetProperty(b => b.Status, BookingStatus.Confirmed)
            .SetProperty(b => b.ReminderSentAtUtc, (DateTimeOffset?)null)
            .SetProperty(b => b.ScheduledStartUtc, soon));

        await using (await FailWritesAsync("hospital_bookings.bookings", "UPDATE", "OLD.\"Id\"", bookingIds[0]))
        {
            await scope.ServiceProvider.GetRequiredService<BookingReminderRunner>().RunOnceAsync(DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Null(await ReminderSentAsync(db, bookingIds[0]));
            Assert.NotNull(await ReminderSentAsync(db, bookingIds[1]));
        }

        await scope.ServiceProvider.GetRequiredService<BookingReminderRunner>().RunOnceAsync(DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.NotNull(await ReminderSentAsync(db, bookingIds[0]));
    }

    private static Task<DateTimeOffset?> ReminderSentAsync(HospitalBookingsDbContext db, Guid bookingId)
        => db.Bookings.AsNoTracking().Where(b => b.Id == bookingId).Select(b => b.ReminderSentAtUtc).SingleAsync();

    private static ChargeItem Charge(Guid id, Guid tenantId, Guid branchId, Guid patientId, string encounterType, Guid encounterId)
        => ChargeItem.FromEvent(new NormalizedChargeItem(
            id, ChargeableServiceContract.CurrentVersion, "InpatientStay", null, null, "Inpatient", id, encounterType, encounterId, patientId, tenantId, branchId,
            null, null, null, null, null, null, 1m, 100m, 100m, 100m, "EGP", ChargePriceSources.PriceList, null, "OnAccount",
            ChargeSettlementStatuses.OnAccount, DateTimeOffset.UtcNow), Guid.NewGuid(), DateTimeOffset.UtcNow);

    [Fact]
    public async Task WalkIn_AtAnUnapprovedTenant_TellsThePatientOnceHowToApproveIt()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await NewAppPatientAsync(s);
        var approved = await NewAppPatientAsync(s);
        Assert.Equal(HttpStatusCode.OK, (await approved.Client.PostAsJsonAsync("/api/v1/core/patients/me/history-access",
            new HistoryAccessEndpoints.GrantHistoryAccessRequest(TenantId: tenant.TenantId), Json)).StatusCode);

        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 3);
        foreach (var (patientId, slot) in new[] { (patient.PatientId, slots[0]), (patient.PatientId, slots[1]), (approved.PatientId, slots[2]) })
        {
            Assert.Equal(HttpStatusCode.Created, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
                new CreateWalkInBookingRequest(patientId, BookingPaymentMethod.Cash, ScheduleSlotId: slot.Id), Json)).StatusCode);
        }

        using var scope = _factory.Services.CreateScope();
        var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var notice = Assert.Single(await core.Notifications.AsNoTracking()
            .Where(n => n.RecipientUserId == patient.UserId && n.Type == NotificationTypeCatalog.HistoryAccessApprovalAvailable).ToListAsync());
        Assert.Contains(tenant.TenantId.ToString(), notice.MetadataJson!);
        Assert.Contains("History access", notice.Message);
        Assert.False(await core.Notifications.AnyAsync(n => n.RecipientUserId == approved.UserId && n.Type == NotificationTypeCatalog.HistoryAccessApprovalAvailable));
    }

    [Fact]
    public async Task UploadTicket_TellsTheClientTheExactSizeTheLinkAccepts()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await NewAppPatientAsync(s);
        var response = await patient.Client.PostAsJsonAsync("/api/v1/core/patients/me/documents/uploads",
            new PatientDocumentEndpoints.RequestDocumentUploadRequest("lab.pdf", "application/pdf", 12345), Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        var ticket = JsonSerializer.Deserialize<PatientDocumentEndpoints.DocumentUploadResponse>(raw, Json)!.Upload;
        Assert.Equal(12345, ticket.RequiredSizeBytes);
        Assert.Equal(12345, ticket.MaxSizeBytes);
        Assert.Contains("\"requiredSizeBytes\":12345", raw);
    }

    [Fact]
    public async Task BookingRefunds_RecordWhenTheyCompleted_AtTheGatewayAndAtTheDesk()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await NewAppPatientAsync(s);
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);

        // Gateway refund: the booking stays without a time until Core reports the completed refund
        var paymentId = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[0].Id);
        Guid onlineId;
        using (var scope = _factory.Services.CreateScope())
        {
            onlineId = await scope.ServiceProvider.GetRequiredService<CoreDbContext>().Payments.AsNoTracking()
                .Where(p => p.Id == paymentId).Select(p => p.ReferenceEntityId).SingleAsync();
        }

        Assert.Null((await BookingAsync(tenant.Reception.Client, onlineId)).RefundedAtUtc);
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/tenant/payments/{paymentId}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Cancelled ahead of time", null), Json)).StatusCode);
        var refunded = await BookingAsync(tenant.Reception.Client, onlineId);
        Assert.Equal("Refunded", refunded.PaymentStatus);
        Assert.True(refunded.RefundedAtUtc >= before);

        // Desk refund: recorded by the TenantAdmin (the default refund mode)
        var walkIn = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patient.PatientId, BookingPaymentMethod.Cash, ScheduleSlotId: slots[1].Id), Json);
        var desk = (await walkIn.Content.ReadFromJsonAsync<BookingResponse>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{desk.Id}/cancel",
            new CancelBookingRequest("Doctor unavailable"), Json)).StatusCode);
        Assert.Null((await BookingAsync(tenant.Reception.Client, desk.Id)).RefundedAtUtc);
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{desk.Id}/desk-refund",
            new DeskRefundRequest(), Json)).StatusCode);
        var deskRefunded = await BookingAsync(tenant.Reception.Client, desk.Id);
        Assert.Equal("RefundedAtDesk", deskRefunded.PaymentStatus);
        Assert.NotNull(deskRefunded.RefundedAtUtc);
    }

    [Fact]
    public async Task RemoteSignOut_NotifiesTheSessionOwner_ButSigningOutTheCurrentSessionDoesNot()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        var email = $"signout.{Guid.NewGuid().ToString("N")[..10]}@erp.local";
        var created = await superAdmin.PostAsJsonAsync("/api/admin/users",
            new AdminEndpoints.CreateStaffUserRequest(tenant.TenantId, email, ScenarioHelper.RandomPhone(), "Password123!", "Sign Out Nurse", UserRole.Nurse), Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var nurseId = (await created.Content.ReadFromJsonAsync<AdminEndpoints.AdminUserResponse>(Json))!.Id;

        var phone = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(s.Root, email)).AccessToken);
        var desk = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(s.Root, email)).AccessToken);
        var tablet = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(s.Root, email)).AccessToken);
        var sessions = (await phone.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<SessionEndpoints.SessionResponse>>("/api/v1/core/me/sessions", Json))!.Items;
        Assert.Equal(3, sessions.Count);
        var current = sessions.Single(x => x.IsCurrent).Id;
        var others = sessions.Where(x => !x.IsCurrent).Select(x => x.Id).ToList();

        // The owner signs out another own session from this one
        Assert.Equal(HttpStatusCode.OK, (await phone.PostAsync($"/api/v1/core/me/sessions/{others[0]}/sign-out", null)).StatusCode);
        // The TenantAdmin signs out a third one
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsync($"/api/v1/tenant/staff/{nurseId}/sessions/{others[1]}/sign-out", null)).StatusCode);
        // Signing out the session in use is a plain sign-out
        Assert.Equal(HttpStatusCode.OK, (await phone.PostAsync($"/api/v1/core/me/sessions/{current}/sign-out", null)).StatusCode);

        using var scope = _factory.Services.CreateScope();
        var notices = await scope.ServiceProvider.GetRequiredService<CoreDbContext>().Notifications.AsNoTracking()
            .Where(n => n.RecipientUserId == nurseId && n.Type == NotificationTypeCatalog.SessionSignedOutRemotely)
            .ToListAsync();
        Assert.Equal(2, notices.Count);
        Assert.Single(notices, n => n.MetadataJson!.Contains(others[0].ToString()) && n.MetadataJson.Contains("Self"));
        Assert.Single(notices, n => n.MetadataJson!.Contains(others[1].ToString()) && n.MetadataJson.Contains("TenantAdmin"));
        Assert.DoesNotContain(notices, n => n.MetadataJson!.Contains(current.ToString()));
        Assert.Equal(HttpStatusCode.Unauthorized, (await desk.GetAsync("/api/v1/core/me/sessions")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await tablet.GetAsync("/api/v1/core/me/sessions")).StatusCode);
    }

    [Fact]
    public async Task NewLegalVersion_NotifiesOnlyTheUsersWhoMustAcceptIt_OnceEach()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await NewAppPatientAsync(s);
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        var document = Assert.Single((await superAdmin.GetFromJsonAsync<List<LegalEndpoints.AdminLegalDocumentResponse>>(
            "/api/v1/admin/legal/documents?audience=Staff&documentType=AcceptableUsePolicy", Json))!);

        var version = await DraftAsync(superAdmin, document.DocumentId);
        Assert.Equal(HttpStatusCode.OK, (await superAdmin.PostAsJsonAsync($"/api/v1/admin/legal/versions/{version}/publish",
            new LegalEndpoints.PublishLegalVersionRequest("Clarified the device rules"), Json)).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var runner = scope.ServiceProvider.GetRequiredService<LegalVersionNotificationRunner>();
            await runner.RunOnceAsync(DateTimeOffset.UtcNow, CancellationToken.None, batchSize: 3, maxBatches: 1000);
            await runner.RunOnceAsync(DateTimeOffset.UtcNow, CancellationToken.None, batchSize: 3, maxBatches: 1000);

            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            async Task<int> NoticesAsync(Guid userId) => (await core.Notifications.AsNoTracking()
                    .Where(n => n.RecipientUserId == userId && n.Type == NotificationTypeCatalog.LegalDocumentUpdated).ToListAsync())
                .Count(n => n.MetadataJson!.Contains(version.ToString()));

            foreach (var staff in new[] { tenant.Doctor, tenant.Nurse, tenant.Reception })
                Assert.Equal(1, await NoticesAsync(staff.UserId));
            Assert.Equal(0, await NoticesAsync(tenant.TenantAdmin.UserId));
            Assert.Equal(0, await NoticesAsync(patient.UserId));
            Assert.NotNull((await core.LegalDocumentVersions.AsNoTracking().SingleAsync(v => v.Id == version)).NotificationsCompletedAtUtc);
        }

        // An editorial fix (earlier acceptances stay valid) is not announced
        var editorial = await DraftAsync(superAdmin, document.DocumentId);
        Assert.Equal(HttpStatusCode.OK, (await superAdmin.PostAsJsonAsync($"/api/v1/admin/legal/versions/{editorial}/publish",
            new LegalEndpoints.PublishLegalVersionRequest("Typo", RequiresReacceptance: false), Json)).StatusCode);
        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.NotNull((await core.LegalDocumentVersions.AsNoTracking().SingleAsync(v => v.Id == editorial)).NotificationsCompletedAtUtc);
            await scope.ServiceProvider.GetRequiredService<LegalVersionNotificationRunner>().RunOnceAsync(DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.DoesNotContain((await core.Notifications.AsNoTracking().Where(n => n.RecipientUserId == tenant.Nurse.UserId).ToListAsync()),
                n => n.MetadataJson is not null && n.MetadataJson.Contains(editorial.ToString()));
        }
    }

    [Fact]
    public async Task PlaceholderLegalTexts_AreNeverPublishedOrInForceOutsideDevelopment()
    {
        // A database of its own: the placeholders start as drafts, as on a real server.
        var fresh = new ErpTestWebApplicationFactory();
        await fresh.InitializeAsync();
        try
        {
            var s = new ScenarioHelper(fresh);
            var superAdmin = await s.LoginAsync("superadmin@erp.local");
            var placeholder = (await superAdmin.GetFromJsonAsync<List<LegalEndpoints.AdminLegalDocumentResponse>>(
                    "/api/v1/admin/legal/documents?audience=Website&documentType=CookiePolicy", Json))!
                .Single().Versions.Single(v => v.IsPlaceholder && v.Status == "Draft");

            // Outside Development the publish route refuses the placeholder text
            await using (var production = Production(fresh))
            {
                var productionAdmin = TestAuthHelper.CreateAuthenticatedClient(production, (await TestAuthHelper.LoginAsync(production.CreateClient(), "superadmin@erp.local")).AccessToken);
                await ScenarioHelper.AssertErrorAsync(await productionAdmin.PostAsJsonAsync($"/api/v1/admin/legal/versions/{placeholder.VersionId}/publish",
                    new LegalEndpoints.PublishLegalVersionRequest("Go live"), Json), HttpStatusCode.Conflict, LegalEndpoints.PlaceholderNotPublishableCode);
            }

            // A placeholder published on a Development copy stops a production start
            Assert.Equal(HttpStatusCode.OK, (await superAdmin.PostAsJsonAsync($"/api/v1/admin/legal/versions/{placeholder.VersionId}/publish",
                new LegalEndpoints.PublishLegalVersionRequest("Demo"), Json)).StatusCode);
            await using (var refused = Production(fresh))
            {
                var error = Assert.ThrowsAny<Exception>(() => refused.CreateClient());
                Assert.Contains("Legal:RetirePublishedPlaceholders", error.ToString());
            }

            // The operator's explicit retire lets it start, and the retirement is audited
            await using (var retiring = Production(fresh, new() { ["Legal:RetirePublishedPlaceholders"] = "true" }))
            {
                Assert.Equal(HttpStatusCode.OK, (await retiring.CreateClient().GetAsync("/health")).StatusCode);
            }

            using var scope = fresh.Services.CreateScope();
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.Equal(LegalVersionStatus.Retired, (await core.LegalDocumentVersions.AsNoTracking().SingleAsync(v => v.Id == placeholder.VersionId)).Status);
            Assert.True(await core.AuditLogs.AnyAsync(a => a.EntityId == placeholder.VersionId.ToString() && a.ActionType == AuditActionType.RetireLegalPlaceholder));
        }
        finally
        {
            await ((IAsyncLifetime)fresh).DisposeAsync();
        }
    }

    private static Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Production(ErpTestWebApplicationFactory factory, Dictionary<string, string?>? settings = null)
        => factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            if (settings is not null)
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
        });

    private static async Task<Guid> DraftAsync(HttpClient superAdmin, Guid documentId)
    {
        var tag = Guid.NewGuid().ToString("N")[..6];
        var draft = await superAdmin.PostAsJsonAsync($"/api/v1/admin/legal/documents/{documentId}/versions",
            new LegalEndpoints.LegalVersionContentRequest($"سياسة الاستخدام {tag}", $"Acceptable Use {tag}", "نص", "Text"), Json);
        Assert.Equal(HttpStatusCode.Created, draft.StatusCode);
        return (await draft.Content.ReadFromJsonAsync<LegalEndpoints.LegalVersionResponse>(Json))!.VersionId;
    }

    private async Task<PatientScenario> NewAppPatientAsync(ScenarioHelper s)
    {
        var patient = await s.RegisterPatientAsync();
        await ScenarioHelper.AcceptAllPendingAsync(patient.Client);
        return patient;
    }

    private static async Task<BookingResponse> BookingAsync(HttpClient client, Guid bookingId)
        => (await client.GetFromJsonAsync<BookingDetailResponse>($"/api/v1/hospital-bookings/bookings/{bookingId}", Json))!.Booking;

    private static async Task<List<Guid>> SetUpBedsAsync(TenantScenario tenant, int count)
    {
        var admin = tenant.TenantAdmin.Client;
        var tag = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var type = await admin.PostAsJsonAsync("/api/v1/inpatient/room-types", new CreateRoomTypeRequest($"WARD{tag}", "Ward bed"), Json);
        Assert.Equal(HttpStatusCode.Created, type.StatusCode);
        var roomType = (await type.Content.ReadFromJsonAsync<RoomTypeResponse>(Json))!;
        var ward = await admin.PostAsJsonAsync("/api/v1/inpatient/wards", new CreateWardRequest(tenant.CenterId, $"W{tag}", "Medical ward", WardType.Medical, GenderPolicy.Mixed), Json);
        Assert.Equal(HttpStatusCode.Created, ward.StatusCode);
        var wardId = (await ward.Content.ReadFromJsonAsync<WardResponse>(Json))!.Id;
        var room = await admin.PostAsJsonAsync($"/api/v1/inpatient/wards/{wardId}/rooms", new CreateRoomRequest("R1", roomType.Id), Json);
        Assert.Equal(HttpStatusCode.Created, room.StatusCode);
        var roomId = (await room.Content.ReadFromJsonAsync<RoomResponse>(Json))!.Id;

        var beds = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            var bed = await admin.PostAsJsonAsync($"/api/v1/inpatient/rooms/{roomId}/beds", new CreateBedRequest($"B{i + 1}"), Json);
            Assert.Equal(HttpStatusCode.Created, bed.StatusCode);
            beds.Add((await bed.Content.ReadFromJsonAsync<BedResponse>(Json))!.Id);
        }

        return beds;
    }

    private static async Task<AdmissionResponse> AdmitAsync(TenantScenario tenant, Guid bedId, Guid patientId)
    {
        var response = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            new AdmitPatientRequest(bedId, PatientId: patientId, AttendingDoctorUserId: tenant.Doctor.UserId, AdmissionType: AdmissionType.Emergency), Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return JsonSerializer.Deserialize<AdmissionResponse>(raw, Json)!;
    }

    // A temporary trigger that makes every write of one row fail, so a test can force one item of a background pass to
    // fail; disposing it drops the trigger. The test collection runs one test at a time.
    private async Task<IAsyncDisposable> FailWritesAsync(string table, string operation, string rowExpression, Guid rowId)
    {
        var name = $"erp_test_fail_{Guid.NewGuid():N}";
        await ExecAsync($"""
            CREATE FUNCTION public.{name}() RETURNS trigger LANGUAGE plpgsql AS $f$
            BEGIN
                IF {rowExpression} = '{rowId}'::uuid THEN
                    RAISE EXCEPTION 'forced test failure';
                END IF;
                RETURN NEW;
            END
            $f$;
            CREATE TRIGGER {name} BEFORE {operation} ON {table} FOR EACH ROW EXECUTE FUNCTION public.{name}();
            """);
        return new DropTrigger(this, name, table);
    }

    private async Task ExecAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class DropTrigger(ReviewFollowUpTests owner, string name, string table) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
            => await owner.ExecAsync($"DROP TRIGGER IF EXISTS {name} ON {table}; DROP FUNCTION IF EXISTS public.{name}();");
    }
}
