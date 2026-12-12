using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Consultations.Services;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Handlers;
using Erp.Modules.Core.Services;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Erp.Tests.Integration;

// Regression tests for the findings of docs/VERIFICATION_REPORT.md (task 03).
[Collection("IntegrationTests")]
public class VerificationFindingsTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public VerificationFindingsTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ConsultationCheckout_GatewayTimeoutDuringCapture_GoesToManualReview_NeverNoCharge()
    {
        var (spy, spyFactory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = spyFactory;
        var s = new ScenarioHelper(spyFactory);
        var patient = await s.RegisterPatientAsync();
        var consultant = await s.LoginAsync("consultant@erp.local");
        var consultation = await CreateInstantAsync(patient.Client);
        Assert.Equal(HttpStatusCode.OK, (await Accept(consultant, consultation.Id, null)).StatusCode);

        spy.ThrowOnConfirm = true;
        await ScenarioHelper.AssertErrorAsync(await Checkout(patient.Client, consultation.Id, consultation.AgreedFeeAmount), HttpStatusCode.Conflict, "PAYMENT_REQUIRES_MANUAL_REVIEW");

        using (var scope = spyFactory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var payment = await coreDb.Payments.AsNoTracking().SingleAsync(p => p.ReferenceEntityId == consultation.Id);
            Assert.Equal(PaymentStatus.RequiresManualReview, payment.Status);
            Assert.NotNull(payment.GatewayTransactionId);
            Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == payment.Id.ToString() && a.ActionType == AuditActionType.PaymentRequiresManualReview));
        }

        // The flagged payment keeps the consultation claimed: a retry cannot charge a second time.
        spy.ThrowOnConfirm = false;
        await ScenarioHelper.AssertErrorAsync(await Checkout(patient.Client, consultation.Id, consultation.AgreedFeeAmount), HttpStatusCode.Conflict, "PAYMENT_ALREADY_EXISTS");
        Assert.Equal(1, spy.ConfirmCalls);
    }

    [Fact]
    public async Task OnlineBooking_GatewayTimeoutDuringCapture_CancelsBooking_ReleasesSlot_AndFlagsPayment()
    {
        var (spy, spyFactory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = spyFactory;
        var s = new ScenarioHelper(spyFactory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);

        spy.ThrowOnConfirm = true;
        var res = await patient.Client.PostAsJsonAsync("/api/hospital-bookings/bookings/online", new CreateOnlineBookingRequest(slots[0].Id), TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(res, HttpStatusCode.Conflict, "PAYMENT_REQUIRES_MANUAL_REVIEW");

        using var scope = spyFactory.Services.CreateScope();
        var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var booking = await hospitalDb.Bookings.AsNoTracking().SingleAsync(b => b.ScheduleSlotId == slots[0].Id);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(HospitalSlotStatus.Available, (await hospitalDb.ScheduleSlots.AsNoTracking().SingleAsync(x => x.Id == slots[0].Id)).Status);

        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var payment = await coreDb.Payments.AsNoTracking().SingleAsync(p => p.ReferenceEntityId == booking.Id);
        Assert.Equal(PaymentStatus.RequiresManualReview, payment.Status);
        Assert.NotNull(payment.GatewayTransactionId);
        Assert.Contains($"hospital-booking-{booking.Id}", payment.ManualReviewReason);
        Assert.True(await coreDb.Notifications.AsNoTracking().AnyAsync(n => n.RecipientUserId == tenant.TenantAdmin.UserId && n.Type == "PAYMENT_REQUIRES_MANUAL_REVIEW"));
        Assert.True(await coreDb.Notifications.AsNoTracking().AnyAsync(n => n.RecipientUserId == patient.UserId && n.Type == "BOOKING_CANCELLED"));
    }

    [Fact]
    public async Task StaleCharges_WithNoRecordedOutcome_AreMovedToManualReview()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsync($"/api/hospital-bookings/schedules/slots/{slots[0].Id}/hold", null)).StatusCode);

        using var scope = _factory.Services.CreateScope();
        var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

        // A booking request that died after claiming the slot: Booked slot, PendingPayment booking, long ago.
        var longAgo = DateTimeOffset.UtcNow.AddHours(-1);
        await hospitalDb.ScheduleSlots.Where(x => x.Id == slots[0].Id).ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.Status, HospitalSlotStatus.Booked)
            .SetProperty(x => x.HeldUntilUtc, (DateTimeOffset?)null)
            .SetProperty(x => x.UpdatedAt, longAgo));
        var cleanup = scope.ServiceProvider.GetServices<IHostedService>().OfType<ExpiredHospitalSlotCleanupService>().Single();
        Assert.True(await cleanup.CancelStalePendingChargesAsync(CancellationToken.None) >= 1);

        var booking = await hospitalDb.Bookings.AsNoTracking().SingleAsync(b => b.ScheduleSlotId == slots[0].Id);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        var last = await hospitalDb.BookingHistories.AsNoTracking().Where(h => h.BookingId == booking.Id).OrderByDescending(h => h.OccurredAtUtc).FirstAsync();
        Assert.Equal(SystemActor.Role, last.PerformedByRole);
        Assert.Equal(HospitalSlotStatus.Available, (await hospitalDb.ScheduleSlots.AsNoTracking().SingleAsync(x => x.Id == slots[0].Id)).Status);
        var bookingPayment = await coreDb.Payments.AsNoTracking().SingleAsync(p => p.ReferenceEntityId == booking.Id);
        Assert.Equal(PaymentStatus.RequiresManualReview, bookingPayment.Status);
        Assert.Null(bookingPayment.GatewayTransactionId);

        // A consultation checkout that never recorded its outcome stays Pending; the sweeper moves it to review.
        var pending = Payment.Create(patient.PatientId, null, Guid.NewGuid(), ModuleNames.Consultations, 100m, "EGP", "SpyGateway", null);
        coreDb.Payments.Add(pending);
        await coreDb.SaveChangesAsync();
        await coreDb.Payments.Where(p => p.Id == pending.Id).ExecuteUpdateAsync(setters => setters.SetProperty(p => p.UpdatedAt, longAgo));

        Assert.True(await scope.ServiceProvider.GetRequiredService<StuckRefundSweeper>().SweepAsync(CancellationToken.None) >= 1);
        Assert.Equal(PaymentStatus.RequiresManualReview, (await coreDb.Payments.AsNoTracking().SingleAsync(p => p.Id == pending.Id)).Status);
        Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == pending.Id.ToString() && a.ActionType == AuditActionType.PaymentRequiresManualReview));
    }

    [Fact]
    public async Task CancellationArrivingBeforeThePaidEvent_IsRetried_UntilThePaymentExists()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var bookingId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var cancelled = new HospitalBookingCancelledIntegrationEvent(
            bookingId, patient.PatientId, null, IsOnlinePayment: true, IsRefundEligible: true, Roles.Patient, patient.UserId, "Plans changed", DateTimeOffset.UtcNow, tenantId);
        var paid = new HospitalBookingPaidIntegrationEvent(
            bookingId, patient.PatientId, tenantId, 150m, "EGP", $"spy_txn_{Guid.NewGuid():N}", DateTimeOffset.UtcNow, Guid.NewGuid(), GatewayProvider: "SpyGateway");

        // The paid event failed its first delivery: the cancellation must not complete as a no-op.
        using (var scope = _factory.Services.CreateScope())
        {
            var handler = ActivatorUtilities.CreateInstance<CancellationAndConsistencyHandlers>(scope.ServiceProvider);
            await Assert.ThrowsAsync<PaymentNotYetRecordedException>(() => handler.Handle(cancelled, CancellationToken.None));
        }

        using (var scope = _factory.Services.CreateScope())
            await new HospitalBookingPaidHandler(scope.ServiceProvider.GetRequiredService<CoreDbContext>()).Handle(paid, CancellationToken.None);

        using (var scope = _factory.Services.CreateScope())
            await ActivatorUtilities.CreateInstance<CancellationAndConsistencyHandlers>(scope.ServiceProvider).Handle(cancelled, CancellationToken.None);

        using (var scope = _factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.Equal(PaymentStatus.RefundPending, (await coreDb.Payments.AsNoTracking().SingleAsync(p => p.ReferenceEntityId == bookingId)).Status);
        }

        // An unconfirmed charge is recorded straight into manual review, whatever arrives next.
        var unconfirmedBookingId = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            await new HospitalBookingPaidHandler(scope.ServiceProvider.GetRequiredService<CoreDbContext>()).Handle(
                new HospitalBookingPaidIntegrationEvent(
                    unconfirmedBookingId, patient.PatientId, tenantId, 150m, "EGP", null, DateTimeOffset.UtcNow, Guid.NewGuid(),
                    IsConfirmed: false, GatewayProvider: "SpyGateway", FailureReason: "Outcome unknown."),
                CancellationToken.None);
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var payment = await coreDb.Payments.AsNoTracking().SingleAsync(p => p.ReferenceEntityId == unconfirmedBookingId);
            Assert.Equal(PaymentStatus.RequiresManualReview, payment.Status);
            Assert.Equal("Outcome unknown.", payment.ManualReviewReason);
        }
    }

    [Fact]
    public async Task UnansweredConsultationRequest_Expires_StopsConsentAndCheckout()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var consultantLogin = await TestAuthHelper.LoginAsync(s.Root, "consultant@erp.local");
        var consultant = TestAuthHelper.CreateAuthenticatedClient(_factory, consultantLogin.AccessToken);
        await EnsureClinicalSummaryAsync(patient.Client);
        var summaryPath = $"/api/core/patients/{patient.PatientId}/clinical-summary";

        var accepted = await CreateInstantAsync(patient.Client);
        Assert.Equal(HttpStatusCode.OK, (await Accept(consultant, accepted.Id, null)).StatusCode);
        var unanswered = await CreateInstantAsync(patient.Client);
        Assert.Equal(HttpStatusCode.OK, (await consultant.GetAsync(summaryPath)).StatusCode);

        using var scope = _factory.Services.CreateScope();
        var consultationsDb = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        await consultationsDb.Consultations.Where(c => c.Id == accepted.Id || c.Id == unanswered.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.ExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));

        // Past its window the request can no longer be paid, even before the job runs
        await ScenarioHelper.AssertErrorAsync(await Checkout(patient.Client, accepted.Id, accepted.AgreedFeeAmount), HttpStatusCode.Conflict, "CONSULTATION_EXPIRED");

        var cleanup = scope.ServiceProvider.GetServices<IHostedService>().OfType<ExpiredSlotCleanupService>().Single();
        Assert.True(await cleanup.ExpireUnansweredRequestsAsync(CancellationToken.None) >= 2);
        foreach (var id in new[] { accepted.Id, unanswered.Id })
            Assert.Equal(ConsultationStatus.Expired, (await consultationsDb.Consultations.AsNoTracking().SingleAsync(c => c.Id == id)).Status);

        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await coreDb.Notifications.AsNoTracking().AnyAsync(n => n.RecipientUserId == patient.UserId && n.Type == "CONSULTATION_EXPIRED"));

        // Consent lasts 30 days after expiry, then ends
        Assert.Equal(HttpStatusCode.OK, (await consultant.GetAsync(summaryPath)).StatusCode);
        await consultationsDb.Consultations.Where(c => c.PatientId == patient.PatientId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.ExpiresAtUtc, DateTimeOffset.UtcNow.AddDays(-31)));
        await ScenarioHelper.AssertErrorAsync(await consultant.GetAsync(summaryPath), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task ConsultantBrief_HidesIdentityAndContactData_TreatingDoctorSeesFullProfile()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var consultant = await s.LoginAsync("consultant@erp.local");
        await EnsureClinicalSummaryAsync(patient.Client);
        await CreateInstantAsync(patient.Client);
        var summaryPath = $"/api/core/patients/{patient.PatientId}/clinical-summary";

        var brief = await consultant.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(summaryPath, TestAuthHelper.JsonOptions);
        Assert.NotNull(brief!.Patient.FullName);
        Assert.Null(brief.Patient.NationalId);
        Assert.Null(brief.Patient.Email);
        Assert.Null(brief.Patient.EmergencyContactPhone);
        Assert.Null(brief.Patient.DateOfBirth);
        Assert.Contains("Penicillin", brief.ClinicalSummary.AllergiesJson);

        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        var full = await tenant.Doctor.Client.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(summaryPath, TestAuthHelper.JsonOptions);
        Assert.NotNull(full!.Patient.NationalId);
        Assert.NotNull(full.Patient.Email);
    }

    [Fact]
    public async Task PrescriptionEditsAfterTheVisit_ReachTheCoreClinicalSummary()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{booking.Id}/check-in", null)).StatusCode);
        var visitRes = await tenant.Doctor.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/visit",
            new CompleteVisitRequest("Sinusitis", PrescriptionItems: [new PrescriptionItemInput("Amoxicillin", "500 mg")]),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, visitRes.StatusCode);
        var visit = (await visitRes.Content.ReadFromJsonAsync<ClinicalVisitResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Contains("Amoxicillin", await MedicationsAsync(patient.Client));

        var itemId = visit.Prescription!.Items.Single().Id;
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.DeleteAsync($"/api/hospital-bookings/visits/{visit.Id}/prescription/items/{itemId}")).StatusCode);
        Assert.DoesNotContain("Amoxicillin", await MedicationsAsync(patient.Client));

        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/visits/{visit.Id}/prescription/items", new PrescriptionItemInput("Azithromycin", "250 mg"), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Contains("Azithromycin", await MedicationsAsync(patient.Client));
    }

    [Fact]
    public async Task DeskRefunds_FollowTheTenantRefundApprovalMode()
    {
        var s = new ScenarioHelper(_factory);
        var adminOnly = await s.ProvisionTenantAsync();
        var receptionAllowed = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var setMode = await receptionAllowed.TenantAdmin.Client.PutAsJsonAsync(
            "/api/tenant/refund-settings", new RefundApprovalEndpoints.UpdateRefundSettingsRequest(RefundApprovalMode.ReceptionAllowed, "Desk workflow"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, setMode.StatusCode);

        // Reception allowed: the cancellation refunds at the desk directly
        var allowedWalkIn = await WalkInAsync(receptionAllowed, patient.PatientId);
        Assert.Equal("RefundedAtDesk", (await CancelAsync(receptionAllowed.Reception.Client, allowedWalkIn.Id)).PaymentStatus);

        // TenantAdmin only: pending until the tenant's own admin approves; another tenant cannot touch it
        var pendingWalkIn = await WalkInAsync(adminOnly, patient.PatientId);
        Assert.Equal("RefundPending", (await CancelAsync(adminOnly.Reception.Client, pendingWalkIn.Id)).PaymentStatus);
        await ScenarioHelper.AssertErrorAsync(await receptionAllowed.TenantAdmin.Client.PostAsync($"/api/hospital-bookings/bookings/{pendingWalkIn.Id}/desk-refund", null), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await adminOnly.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{pendingWalkIn.Id}/desk-refund", null), HttpStatusCode.Forbidden, "REFUND_APPROVAL_NOT_PERMITTED");
        var sa = await s.LoginAsync("superadmin@erp.local");
        Assert.Equal(HttpStatusCode.Forbidden, (await sa.PostAsync($"/api/hospital-bookings/bookings/{pendingWalkIn.Id}/desk-refund", null)).StatusCode);

        var pending = await adminOnly.TenantAdmin.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<BookingResponse>>(
            "/api/hospital-bookings/bookings?paymentStatus=RefundPending&pageNumber=1&pageSize=50", TestAuthHelper.JsonOptions);
        Assert.Contains(pending!.Items, b => b.Id == pendingWalkIn.Id);

        var approved = await adminOnly.TenantAdmin.Client.PostAsync($"/api/hospital-bookings/bookings/{pendingWalkIn.Id}/desk-refund", null);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        Assert.Equal("RefundedAtDesk", (await approved.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!.PaymentStatus);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == pendingWalkIn.Id.ToString() && a.ActionType == AuditActionType.ApproveDeskRefund && a.UserId == adminOnly.TenantAdmin.UserId));
        Assert.Contains(await MetadataAsync(coreDb, adminOnly.TenantAdmin.UserId, "REFUND_PENDING"), m => m.Contains(pendingWalkIn.Id.ToString()));

        // Every walk-in recorded a chargeable service item in the HospitalBookings outbox
        var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var chargeableType = typeof(ChargeableServiceRenderedIntegrationEvent).FullName!;
        var payloads = await hospitalDb.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.EventType.StartsWith(chargeableType))
            .Select(m => m.Payload)
            .ToListAsync();
        Assert.Equal(2, payloads.Count(p => p.Contains(allowedWalkIn.Id.ToString()) || p.Contains(pendingWalkIn.Id.ToString())));
    }

    [Fact]
    public async Task StartVideo_UsesUnguessableRooms_AndHidesRoomsFromSuperAdmin()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var consultant = await s.LoginAsync("consultant@erp.local");
        var consultation = await CreateInstantAsync(patient.Client);
        Assert.Equal(HttpStatusCode.OK, (await Accept(consultant, consultation.Id, null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Checkout(patient.Client, consultation.Id, consultation.AgreedFeeAmount)).StatusCode);

        var first = await StartVideoAsync(consultant, consultation.Id);
        var second = await StartVideoAsync(consultant, consultation.Id);
        Assert.DoesNotContain(consultation.Id.ToString("N"), first.RoomName);
        Assert.NotEqual(first.RoomName, second.RoomName);
        Assert.True(first.RoomName.Length >= 32);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
            Assert.Equal(1, await db.VideoSessions.AsNoTracking().CountAsync(v => v.ConsultationId == consultation.Id && v.SessionStatus == VideoSessionStatus.Active));
        }

        var patientView = await patient.Client.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>($"/api/consultations/{consultation.Id}", TestAuthHelper.JsonOptions);
        Assert.Equal(second.RoomName, patientView!.VideoSession!.RoomName);

        var sa = await s.LoginAsync("superadmin@erp.local");
        var adminView = await sa.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>($"/api/consultations/{consultation.Id}", TestAuthHelper.JsonOptions);
        Assert.NotNull(adminView!.VideoSession);
        Assert.Null(adminView.VideoSession.RoomName);
        Assert.Null(adminView.VideoSession.JoinUrl);
        Assert.Null(adminView.Consultation.PatientName);
    }

    [Fact]
    public async Task ConsultationRequestLifecycle_NotifiesConsultantAndPatient_AndRejectIsAudited()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var consultantLogin = await TestAuthHelper.LoginAsync(s.Root, "consultant@erp.local");
        var consultant = TestAuthHelper.CreateAuthenticatedClient(_factory, consultantLogin.AccessToken);

        var feeChanged = await CreateInstantAsync(patient.Client);
        Assert.Equal(HttpStatusCode.OK, (await Accept(consultant, feeChanged.Id, feeChanged.AgreedFeeAmount + 50m)).StatusCode);
        var accepted = await CreateInstantAsync(patient.Client);
        Assert.Equal(HttpStatusCode.OK, (await Accept(consultant, accepted.Id, null)).StatusCode);
        var rejected = await CreateInstantAsync(patient.Client);
        var reject = await consultant.PostAsJsonAsync($"/api/consultations/{rejected.Id}/reject", new ConsultationEndpoints.RejectConsultationRequest("Outside my specialty"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        async Task<bool> Notified(Guid userId, string type, Guid consultationId)
            => (await MetadataAsync(coreDb, userId, type)).Any(m => m.Contains(consultationId.ToString()));

        Assert.True(await Notified(consultantLogin.UserId, "CONSULTATION_REQUESTED", rejected.Id));
        Assert.True(await Notified(patient.UserId, "CONSULTATION_FEE_CHANGED", feeChanged.Id));
        Assert.True(await Notified(patient.UserId, "CONSULTATION_ACCEPTED", accepted.Id));
        Assert.True(await Notified(patient.UserId, "CONSULTATION_REJECTED", rejected.Id));
        Assert.False(await Notified(patient.UserId, "CONSULTATION_ACCEPTED", feeChanged.Id));
        Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == rejected.Id.ToString() && a.ActionType == AuditActionType.RejectConsultation && a.UserId == consultantLogin.UserId));
    }

    [Fact]
    public async Task HospitalOperationalMutations_AreAudited_AndPlatformOwnerSeesNoPatientNames()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 3);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/reschedule", new RescheduleBookingRequest(slots[1].Id, "Doctor delayed"), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{booking.Id}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.DeleteAsync($"/api/hospital-bookings/schedules/slots/{slots[2].Id}")).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var actions = await coreDb.AuditLogs.AsNoTracking().Where(a => a.TenantId == tenant.TenantId).Select(a => a.ActionType).ToListAsync();
            Assert.Contains(AuditActionType.CreateDepartment, actions);
            Assert.Contains(AuditActionType.CreateScheduleSlots, actions);
            Assert.Contains(AuditActionType.RescheduleHospitalBooking, actions);
            Assert.Contains(AuditActionType.CheckInHospitalBooking, actions);
            Assert.Contains(AuditActionType.DeleteScheduleSlot, actions);
        }

        var tenantView = await tenant.TenantAdmin.Client.GetFromJsonAsync<BookingDetailResponse>($"/api/hospital-bookings/bookings/{booking.Id}", TestAuthHelper.JsonOptions);
        Assert.NotNull(tenantView!.Booking.PatientName);
        Assert.Contains(tenantView.History, h => h.Notes == "Doctor delayed");

        var sa = await s.LoginAsync("superadmin@erp.local");
        var adminView = await sa.GetFromJsonAsync<BookingDetailResponse>($"/api/hospital-bookings/bookings/{booking.Id}", TestAuthHelper.JsonOptions);
        Assert.Null(adminView!.Booking.PatientName);
        Assert.All(adminView.History, h => Assert.Null(h.Notes));
    }

    [Fact]
    public async Task SuperAdminResponses_NeverCarryPatientPersonalOrClinicalData()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var consultant = await s.LoginAsync("consultant@erp.local");
        var sa = await s.LoginAsync("superadmin@erp.local");

        string fullName, email, phone, nationalId;
        using (var scope = _factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var user = await coreDb.Users.AsNoTracking().SingleAsync(u => u.Id == patient.UserId);
            (fullName, email, phone) = (user.FullName, user.Email, user.PhoneNumber);
            nationalId = await ScenarioHelper.NationalIdOfAsync(_factory.Services, patient.PatientId);
        }

        // Hospital: a booking cancelled by the patient (refund pending) and one completed with a diagnosis
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);
        var cancelled = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{cancelled.Id}/cancel", new CancelBookingRequest($"Travelling, call {phone}"), TestAuthHelper.JsonOptions)).StatusCode);
        var visited = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[1].Id);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{visited.Id}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{visited.Id}/visit", new CompleteVisitRequest("Unique diagnosis XQ-77"), TestAuthHelper.JsonOptions)).StatusCode);

        // Consultations: a paid one cancelled by the patient
        var consultation = await CreateInstantAsync(patient.Client);
        Assert.Equal(HttpStatusCode.OK, (await Accept(consultant, consultation.Id, null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Checkout(patient.Client, consultation.Id, consultation.AgreedFeeAmount)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsJsonAsync(
            $"/api/consultations/{consultation.Id}/cancel", new ConsultationEndpoints.CancelConsultationRequest($"Personal reason {nationalId}"), TestAuthHelper.JsonOptions)).StatusCode);

        var responses = new List<string>
        {
            await sa.GetStringAsync("/api/admin/payments?status=RefundPending,Paid,RequiresManualReview&pageNumber=1&pageSize=100"),
            await sa.GetStringAsync($"/api/hospital-bookings/bookings?hospitalCenterId={tenant.CenterId}&pageNumber=1&pageSize=50"),
            await sa.GetStringAsync($"/api/hospital-bookings/bookings/{cancelled.Id}"),
            await sa.GetStringAsync($"/api/hospital-bookings/bookings/{visited.Id}"),
            await sa.GetStringAsync($"/api/hospital-bookings/reports/visits?hospitalCenterId={tenant.CenterId}&pageNumber=1&pageSize=50"),
            await sa.GetStringAsync($"/api/hospital-bookings/analytics/research?{ScenarioHelper.ResearchRange(slots[0].StartAtUtc)}"),
            await sa.GetStringAsync("/api/consultations?pageNumber=1&pageSize=100"),
            await sa.GetStringAsync($"/api/consultations/{consultation.Id}"),
            await sa.GetStringAsync("/api/admin/dashboard")
        };

        var suspend = await sa.PatchAsJsonAsync($"/api/admin/users/{patient.UserId}/status", new AdminEndpoints.UpdateAccountStatusRequest(false, "Fraud check"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);
        responses.Add(await suspend.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await sa.PatchAsJsonAsync($"/api/admin/users/{patient.UserId}/status", new AdminEndpoints.UpdateAccountStatusRequest(true, "Cleared"), TestAuthHelper.JsonOptions)).StatusCode);

        foreach (var body in responses)
        {
            foreach (var personal in new[] { fullName, email, phone, nationalId, "Recurring headaches", "Unique diagnosis XQ-77" })
                Assert.DoesNotContain(personal, body, StringComparison.OrdinalIgnoreCase);
        }

        // The same data stays visible to the tenant's own staff, so the redaction is SuperAdmin-specific
        var tenantView = await tenant.TenantAdmin.Client.GetStringAsync($"/api/hospital-bookings/bookings/{cancelled.Id}");
        Assert.Contains(fullName, tenantView);
    }

    private static Task<List<string>> MetadataAsync(CoreDbContext coreDb, Guid userId, string type)
        => coreDb.Notifications.AsNoTracking()
            .Where(n => n.RecipientUserId == userId && n.Type == type && n.MetadataJson != null)
            .Select(n => n.MetadataJson!)
            .ToListAsync();

    private static async Task EnsureClinicalSummaryAsync(HttpClient patientClient)
    {
        var res = await patientClient.PutAsJsonAsync(
            "/api/core/patients/me/clinical-summary",
            new PatientEndpoints.UpdateClinicalSummaryRequest("[\"Penicillin\"]", "[\"Asthma\"]", "[\"Salbutamol\"]", "[]"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    private static async Task<string> MedicationsAsync(HttpClient patientClient)
    {
        var summary = await patientClient.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>("/api/core/patients/me/clinical-summary", TestAuthHelper.JsonOptions);
        return summary!.ClinicalSummary.ActiveMedicationsJson;
    }

    private static async Task<ConsultationEndpoints.VideoJoinResponse> StartVideoAsync(HttpClient consultant, Guid consultationId)
    {
        var res = await consultant.PostAsync($"/api/consultations/{consultationId}/start-video", null);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ConsultationEndpoints.VideoJoinResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static async Task<BookingResponse> WalkInAsync(TenantScenario tenant, Guid patientId)
    {
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var res = await tenant.Reception.Client.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in", new CreateWalkInBookingRequest(patientId, BookingPaymentMethod.Cash, slots[0].Id), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static async Task<BookingResponse> CancelAsync(HttpClient client, Guid bookingId)
    {
        var res = await client.PostAsJsonAsync($"/api/hospital-bookings/bookings/{bookingId}/cancel", new CancelBookingRequest("Patient left"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static async Task<ConsultationEndpoints.ConsultationResponse> CreateInstantAsync(HttpClient patientClient)
    {
        var res = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Recurring headaches", true),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static Task<HttpResponseMessage> Accept(HttpClient consultant, Guid consultationId, decimal? fee)
        => consultant.PostAsJsonAsync($"/api/consultations/{consultationId}/accept", new ConsultationEndpoints.AcceptConsultationRequest(fee), TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> Checkout(HttpClient patientClient, Guid consultationId, decimal amount)
        => patientClient.PostAsJsonAsync("/api/core/payments/checkout", new PaymentEndpoints.PaymentCheckoutRequest(consultationId, amount), TestAuthHelper.JsonOptions);
}
