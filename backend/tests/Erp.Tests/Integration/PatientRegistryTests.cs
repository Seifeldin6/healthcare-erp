using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Accounting.Data;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Entities;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Erp.Modules.Core.Endpoints.PatientRegistryEndpoints;

namespace Erp.Tests.Integration;

// Desk registration needs a published health-data consent text, so these tests run on the database where the seeded
// legal placeholders are published.
[Collection("IntegrationTests")]
public class PatientRegistryTests : IClassFixture<LegalTestWebApplicationFactory>
{
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly LegalTestWebApplicationFactory _factory;

    public PatientRegistryTests(LegalTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task FrontDesk_RegistersAPatientWithoutAnAppAccount_WithSignedConsent_AndAFileNumberPerTenant()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var consent = await HealthConsentAsync(s);
        var request = NewPatient(consent);

        // Roles outside the desk, a national id that does not match the date of birth, and a missing consent are refused
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        foreach (var client in new[] { tenant.Doctor.Client, tenant.Nurse.Client, superAdmin })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/tenant/patients", request, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            request with { DateOfBirth = request.DateOfBirth.AddDays(1) }, Json), HttpStatusCode.BadRequest, "NATIONAL_ID_INVALID");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            request with { HealthDataConsent = consent with { PaperReference = null } }, Json), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        var created = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients", request, Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var registered = (await created.Content.ReadFromJsonAsync<RegisteredPatientResponse>(Json))!;
        Assert.True(registered.Created);
        Assert.Equal(request.Id, registered.Patient.PatientId);
        Assert.Equal(1, registered.Patient.FileNumber);
        Assert.False(registered.Patient.HasAppAccount);
        Assert.True(registered.Patient.RegisteredByThisTenant);
        Assert.EndsWith(request.NationalId![^4..], registered.Patient.MaskedNationalId);
        Assert.DoesNotContain(request.NationalId[..10], registered.Patient.MaskedNationalId);

        // The signed consent is on record, the desk sees its status, and the account cannot sign in
        var status = await tenant.Reception.Client.GetFromJsonAsync<ConsentEndpoints.ConsentStatusResponse>($"/api/v1/tenant/patients/{registered.Patient.PatientId}/consent-status", Json);
        Assert.True(status!.HealthDataProcessing.Active);
        Assert.Equal("StaffRecordedSigned", status.HealthDataProcessing.Method);
        var login = await s.Root.PostAsJsonAsync("/api/core/auth/login", new AuthEndpoints.LoginRequest(request.PhoneNumber, "Password123!"), Json);
        await ScenarioHelper.AssertErrorAsync(login, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");

        // Replaying the client id is a duplicate; the same person registered at another tenant links to the same patient
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients", request, Json), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");
        var linked = await other.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients", request with { Id = null, HealthDataConsent = consent with { Id = null } }, Json);
        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        var link = (await linked.Content.ReadFromJsonAsync<RegisteredPatientResponse>(Json))!;
        Assert.True(link.LinkedExisting);
        Assert.Equal(registered.Patient.PatientId, link.Patient.PatientId);
        Assert.Equal(1, link.Patient.FileNumber);
        Assert.False(link.Patient.RegisteredByThisTenant);

        // A different person with a known national id, or a phone already in use, is refused
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            NewPatient(consent) with { NationalId = request.NationalId }, Json), HttpStatusCode.BadRequest, "NATIONAL_ID_INVALID");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            NewPatient(consent) with { PhoneNumber = request.PhoneNumber }, Json), HttpStatusCode.Conflict, "PHONE_ALREADY_EXISTS");

        // The next registration at the tenant gets the next file number
        var second = await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/tenant/patients", NewPatient(consent), Json);
        Assert.Equal(2, (await second.Content.ReadFromJsonAsync<RegisteredPatientResponse>(Json))!.Patient.FileNumber);

        // A walk-in booking works with the registered patient
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var walkIn = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(registered.Patient.PatientId, BookingPaymentMethod.Cash, ScheduleSlotId: slots[0].Id), Json);
        Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);

        // The registry card is tenant-scoped
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.GetAsync($"/api/v1/tenant/patients/{registered.Patient.PatientId}")).StatusCode);
        var third = await s.ProvisionTenantAsync();
        await ScenarioHelper.AssertErrorAsync(await third.Reception.Client.GetAsync($"/api/v1/tenant/patients/{registered.Patient.PatientId}"), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");
        Assert.Equal(HttpStatusCode.Forbidden, (await superAdmin.GetAsync($"/api/v1/tenant/patients/{registered.Patient.PatientId}")).StatusCode);

        // Registration is audited
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == registered.Patient.PatientId.ToString() && a.ActionType == AuditActionType.RegisterPatientAtDesk));
    }

    [Fact]
    public async Task Registration_DetectsSameNameAndBirthDate_AndSearch_IsTenantScopedMaskedAndAudited()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var consent = await HealthConsentAsync(s);
        var tag = "Q" + Guid.NewGuid().ToString("N")[..6];
        var name = $"Mona Hassan {tag}";
        var first = await RegisterAsync(tenant.Reception.Client, NewPatient(consent) with { FullName = name });

        // Same name (other spacing and case) and birth date: refused until the desk confirms it is another person
        var twin = NewPatient(consent, first.DateOfBirth) with { FullName = "  " + name.ToUpperInvariant().Replace(" ", "  ") };
        var duplicate = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients", twin, Json);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var error = (await duplicate.Content.ReadFromJsonAsync<ErrorResponse>(Json))!;
        Assert.Equal("POSSIBLE_DUPLICATE_PATIENT", error.Code);
        Assert.Equal(first.PatientId.ToString(), Assert.Single(error.Errors!["candidatePatientIds"]));
        var second = await RegisterAsync(tenant.Reception.Client, twin with { ConfirmNotDuplicate = true });

        // Another tenant has no file for them, so registering the same name there is not a duplicate
        await RegisterAsync(other.Reception.Client, NewPatient(consent, first.DateOfBirth) with { FullName = name });

        var groups = await tenant.TenantAdmin.Client.GetFromJsonAsync<PagedResult<DuplicatePatientGroup>>("/api/v1/tenant/patients/duplicates", Json);
        var group = Assert.Single(groups!.Items, g => g.Patients.Any(p => p.PatientId == first.PatientId));
        Assert.Equal(new[] { first.PatientId, second.PatientId }.Order(), group.Patients.Select(p => p.PatientId).Order());

        // Name search finds the tenant's own patients only
        var byName = await SearchAsync(tenant.Doctor.Client, tag.ToLowerInvariant());
        Assert.Equal(2, byName.TotalCount);
        Assert.All(byName.Items, c => Assert.True(c.KnownToTenant));
        var otherByName = await SearchAsync(other.Reception.Client, tag);
        Assert.Single(otherByName.Items);

        // Exact national id and phone find a platform patient the tenant has no file for, masked
        var stranger = await s.RegisterPatientAsync();
        string nationalId, phone;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            phone = await db.Users.AsNoTracking().Where(u => u.Id == stranger.UserId).Select(u => u.PhoneNumber).SingleAsync();
            nationalId = await ScenarioHelper.NationalIdOfAsync(_factory.Services, stranger.PatientId);
        }

        var byNationalId = Assert.Single((await SearchAsync(tenant.Reception.Client, nationalId)).Items);
        Assert.Equal(stranger.PatientId, byNationalId.PatientId);
        Assert.False(byNationalId.KnownToTenant);
        Assert.Null(byNationalId.FileNumber);
        Assert.NotEqual(phone, byNationalId.Phone);
        Assert.Equal(stranger.PatientId, Assert.Single((await SearchAsync(tenant.Reception.Client, phone)).Items).PatientId);
        Assert.Empty((await SearchAsync(tenant.Reception.Client, nationalId[..10])).Items);

        // File number search is per tenant
        Assert.Equal(first.PatientId, Assert.Single((await SearchAsync(tenant.Reception.Client, first.FileNumber!.Value.ToString())).Items).PatientId);

        // Staff only, never SuperAdmin or patients; the query must be long enough
        Assert.Equal(HttpStatusCode.Forbidden, (await (await s.LoginAsync("superadmin@erp.local")).GetAsync($"/api/v1/tenant/patients/search?q={name}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.Client.GetAsync($"/api/v1/tenant/patients/search?q={name}")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.GetAsync("/api/v1/tenant/patients/search?q=a"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        // Every search is audited with its kind and result count, never the search text
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var audits = await db.AuditLogs.AsNoTracking()
                .Where(a => a.UserId == tenant.Reception.UserId && a.ActionType == AuditActionType.SearchPatients)
                .ToListAsync();
            Assert.Contains(audits, a => a.NewValuesJson!.Contains("NationalId"));
            Assert.All(audits, a => Assert.DoesNotContain(nationalId, a.NewValuesJson!));
        }
    }

    [Fact]
    public async Task PatientSearch_IsRateLimitedPerUser()
    {
        var limited = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:PatientSearchPermitLimit"] = "2" })));
        var s = new ScenarioHelper(limited);
        var tenant = await s.ProvisionTenantAsync();

        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.GetAsync("/api/v1/tenant/patients/search?q=Ahmed")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.GetAsync("/api/v1/tenant/patients/search?q=Ahmed")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.GetAsync("/api/v1/tenant/patients/search?q=Ahmed"), HttpStatusCode.TooManyRequests, "TOO_MANY_REQUESTS");

        // Another user has an own budget
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.GetAsync("/api/v1/tenant/patients/search?q=Ahmed")).StatusCode);
    }

    [Fact]
    public async Task Merge_MovesTheDuplicatesBookingsToTheSurvivingPatient_IsRestricted_AndUndoRestoresThem()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var consent = await HealthConsentAsync(s);
        var keep = await RegisterAsync(tenant.Reception.Client, NewPatient(consent));
        var duplicate = await RegisterAsync(tenant.Reception.Client, NewPatient(consent, keep.DateOfBirth) with { FullName = keep.FullName, ConfirmNotDuplicate = true });

        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var walkIn = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(duplicate.PatientId, BookingPaymentMethod.Cash, ScheduleSlotId: slots[0].Id), Json);
        var booking = (await walkIn.Content.ReadFromJsonAsync<BookingResponse>(Json))!;
        Assert.Equal(duplicate.PatientId, booking.PatientId);

        // M-12: an admission request of the duplicate at this tenant and one at another tenant (which never moves).
        var ownRequestId = Guid.NewGuid();
        var foreignRequestId = Guid.NewGuid();
        var independentConsultation = Consultation.Create(duplicate.PatientId, ConsultationsDbSeeder.DefaultConsultantProfileId, null, 100m, "Rash", false, DateTimeOffset.UtcNow.AddHours(1));
        var foreignConsultation = Consultation.Create(duplicate.PatientId, ConsultationsDbSeeder.DefaultConsultantProfileId, other.TenantId, 100m, "Rash", false, DateTimeOffset.UtcNow.AddHours(1));
        var prescription = Prescription.Create(independentConsultation.Id, duplicate.PatientId, ConsultationsDbSeeder.DefaultConsultantProfileId,
            $"RX-MERGE-{Guid.NewGuid().ToString("N")[..10]}", "Contact dermatitis", null, null, 7, null);
        using (var seed = _factory.Services.CreateScope())
        {
            var inpatient = seed.ServiceProvider.GetRequiredService<InpatientDbContext>();
            foreach (var (id, tenantId, branchId) in new[] { (ownRequestId, tenant.TenantId, tenant.CenterId), (foreignRequestId, other.TenantId, other.CenterId) })
            {
                inpatient.AdmissionRequests.Add(AdmissionRequest.Create(id, tenantId, branchId, duplicate.PatientId, AdmissionSourceType.Direct, null, tenant.Doctor.UserId, Roles.Doctor,
                    tenant.Doctor.UserId, AdmissionType.Elective, null, null, null, null, null, null, null, DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow));
            }
            await inpatient.SaveChangesAsync();

            var core = seed.ServiceProvider.GetRequiredService<CoreDbContext>();
            var duplicateSummary = await core.PatientClinicalSummaries.FirstOrDefaultAsync(x => x.PatientId == duplicate.PatientId);
            if (duplicateSummary is null)
            {
                duplicateSummary = Erp.Modules.Core.Entities.PatientClinicalSummary.Create(duplicate.PatientId);
                core.PatientClinicalSummaries.Add(duplicateSummary);
            }
            duplicateSummary.Update("[\"Merge-test allergy\"]", "[]", "[]", "[]", "[]");
            await core.SaveChangesAsync();

            var consultations = seed.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
            consultations.Consultations.Add(independentConsultation);
            consultations.Consultations.Add(foreignConsultation);
            consultations.Prescriptions.Add(prescription);
            await consultations.SaveChangesAsync();
        }

        var mergePath = $"/api/v1/tenant/patients/{keep.PatientId}/merge";
        var merge = new MergePatientsRequest(duplicate.PatientId, "Registered twice at the desk");

        // Wrong roles and another tenant
        foreach (var client in new[] { tenant.Doctor.Client, tenant.Nurse.Client, await s.LoginAsync("superadmin@erp.local") })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(mergePath, merge, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync(mergePath, merge, Json), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");

        // A patient with an app account is never merged away by a tenant
        var appPatient = await s.RegisterPatientAsync();
        await ScenarioHelper.AcceptAllPendingAsync(appPatient.Client);
        var appSlots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 1);
        await ScenarioHelper.BookOnlineAsync(appPatient.Client, appSlots[0].Id);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(mergePath, merge with { SourcePatientId = appPatient.PatientId }, Json),
            HttpStatusCode.Conflict, "PATIENT_MERGE_NOT_ALLOWED");

        var merged = await tenant.Reception.Client.PostAsJsonAsync(mergePath, merge, Json);
        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);
        var mergeResult = (await merged.Content.ReadFromJsonAsync<PatientMergeResponse>(Json))!;
        Assert.True(mergeResult.IsActive);
        Assert.Empty(mergeResult.Warnings!);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(mergePath, merge, Json), HttpStatusCode.Conflict, "PATIENT_ALREADY_MERGED");

        // The booking now belongs to the surviving patient; the duplicate's file number resolves to them
        var moved = await tenant.Reception.Client.GetFromJsonAsync<BookingDetailResponse>($"/api/v1/hospital-bookings/bookings/{booking.Id}", Json);
        Assert.Equal(keep.PatientId, moved!.Booking.PatientId);
        Assert.Contains(moved.History, h => h.ActionType == "PatientMerged");
        Assert.Equal(keep.PatientId, Assert.Single((await SearchAsync(tenant.Reception.Client, duplicate.FileNumber!.Value.ToString())).Items).PatientId);
        Assert.Equal((keep.PatientId, keep.PatientId, duplicate.PatientId), await MergeOwnersAsync(booking.Id, ownRequestId, foreignRequestId));
        Assert.Contains("Merge-test allergy", await AllergiesAsync(keep.PatientId));
        Assert.Equal((keep.PatientId, duplicate.PatientId), await ConsultationOwnersAsync(independentConsultation.Id, foreignConsultation.Id));
        Assert.Equal(keep.PatientId, await PrescriptionOwnerAsync(prescription.Id));

        // A merged-away record takes no new bookings
        var secondSlot = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 1);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(duplicate.PatientId, BookingPaymentMethod.Cash, ScheduleSlotId: secondSlot[0].Id), Json), HttpStatusCode.Conflict, "PATIENT_MERGED");

        // Only the TenantAdmin undoes it, and exactly the moved records go back
        var undoPath = $"/api/v1/tenant/patient-merges/{mergeResult.Id}/undo";
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync(undoPath, new UndoPatientMergeRequest("Wrong patient"), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PostAsJsonAsync(undoPath, new UndoPatientMergeRequest("Wrong patient"), Json), HttpStatusCode.NotFound, "PATIENT_MERGE_NOT_FOUND");
        var undone = await tenant.TenantAdmin.Client.PostAsJsonAsync(undoPath, new UndoPatientMergeRequest("Wrong patient"), Json);
        Assert.Equal(HttpStatusCode.OK, undone.StatusCode);
        Assert.False((await undone.Content.ReadFromJsonAsync<PatientMergeResponse>(Json))!.IsActive);
        var restored = await tenant.Reception.Client.GetFromJsonAsync<BookingDetailResponse>($"/api/v1/hospital-bookings/bookings/{booking.Id}", Json);
        Assert.Equal(duplicate.PatientId, restored!.Booking.PatientId);
        Assert.Equal((duplicate.PatientId, duplicate.PatientId, duplicate.PatientId), await MergeOwnersAsync(booking.Id, ownRequestId, foreignRequestId));
        Assert.DoesNotContain("Merge-test allergy", await AllergiesAsync(keep.PatientId));
        Assert.Contains("Merge-test allergy", await AllergiesAsync(duplicate.PatientId));
        Assert.Equal((duplicate.PatientId, duplicate.PatientId), await ConsultationOwnersAsync(independentConsultation.Id, foreignConsultation.Id));
        Assert.Equal(duplicate.PatientId, await PrescriptionOwnerAsync(prescription.Id));
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync(undoPath, new UndoPatientMergeRequest("Again"), Json), HttpStatusCode.NotFound, "PATIENT_MERGE_NOT_FOUND");

        // L-15: a merge message delivered (or retried) after the undo moves nothing in any module
        using (var replay = _factory.Services.CreateScope())
        {
            await replay.ServiceProvider.GetRequiredService<MediatR.IPublisher>().Publish(new Erp.SharedKernel.Events.PatientsMergedIntegrationEvent(
                mergeResult.Id, tenant.TenantId, duplicate.PatientId, keep.PatientId, tenant.Reception.UserId, mergeResult.MergedAtUtc));
        }

        Assert.Equal(duplicate.PatientId, (await tenant.Reception.Client.GetFromJsonAsync<BookingDetailResponse>($"/api/v1/hospital-bookings/bookings/{booking.Id}", Json))!.Booking.PatientId);
        Assert.Equal((duplicate.PatientId, duplicate.PatientId, duplicate.PatientId), await MergeOwnersAsync(booking.Id, ownRequestId, foreignRequestId));
        Assert.Equal((duplicate.PatientId, duplicate.PatientId), await ConsultationOwnersAsync(independentConsultation.Id, foreignConsultation.Id));
        Assert.Equal(duplicate.PatientId, await PrescriptionOwnerAsync(prescription.Id));
        Assert.DoesNotContain("Merge-test allergy", await AllergiesAsync(keep.PatientId));

        var merges = await tenant.Reception.Client.GetFromJsonAsync<PagedResult<PatientMergeResponse>>("/api/v1/tenant/patient-merges", Json);
        Assert.Single(merges!.Items);
        Assert.Empty((await other.TenantAdmin.Client.GetFromJsonAsync<PagedResult<PatientMergeResponse>>("/api/v1/tenant/patient-merges", Json))!.Items);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == mergeResult.Id.ToString() && a.ActionType == AuditActionType.MergePatients));
        Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == mergeResult.Id.ToString() && a.ActionType == AuditActionType.UndoPatientMerge));
    }

    internal static async Task<DeskConsentInput> HealthConsentAsync(ScenarioHelper s)
    {
        var documents = await s.Root.GetFromJsonAsync<List<LegalEndpoints.LegalDocumentResponse>>("/api/v1/legal/documents?audience=Patient", Json);
        var version = documents!.Single(d => d.DocumentType == "HealthDataConsent").Current!.VersionId;
        return new DeskConsentInput(version, PaperReference: $"DESK-{Guid.NewGuid().ToString("N")[..8]}");
    }

    // A valid Egyptian national number for the date of birth: century, YYMMDD, governorate, sequence and check digit.
    internal static RegisterDeskPatientRequest NewPatient(DeskConsentInput consent, DateOnly? dateOfBirth = null)
    {
        var dob = dateOfBirth ?? new DateOnly(Random.Shared.Next(1950, 2005), Random.Shared.Next(1, 13), Random.Shared.Next(1, 29));
        var nationalId = $"{(dob.Year >= 2000 ? 3 : 2)}{dob:yyMMdd}01{Random.Shared.Next(1000, 9999)}{Random.Shared.Next(0, 10)}";
        return new RegisterDeskPatientRequest(
            $"Desk Patient {Guid.NewGuid().ToString("N")[..8]}",
            ScenarioHelper.RandomPhone(),
            nationalId,
            dob,
            Gender.Female,
            consent,
            Id: Guid.NewGuid());
    }

    internal static async Task<PatientRegistryCard> RegisterAsync(HttpClient client, RegisterDeskPatientRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/v1/tenant/patients", request, Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return (await response.Content.ReadFromJsonAsync<RegisteredPatientResponse>(Json))!.Patient;
    }

    // Owner of the booking's charge item (Accounting) and of the two seeded admission requests (Inpatient).
    private async Task<(Guid Charge, Guid OwnRequest, Guid ForeignRequest)> MergeOwnersAsync(Guid bookingId, Guid ownRequestId, Guid foreignRequestId)
    {
        using var scope = _factory.Services.CreateScope();
        var accounting = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
        var inpatient = scope.ServiceProvider.GetRequiredService<InpatientDbContext>();
        var charge = await accounting.ChargeItems.AsNoTracking().Where(c => c.EncounterId == bookingId).Select(c => c.PatientId).SingleAsync();
        var own = await inpatient.AdmissionRequests.AsNoTracking().Where(r => r.Id == ownRequestId).Select(r => r.PatientId).SingleAsync();
        var foreign = await inpatient.AdmissionRequests.AsNoTracking().Where(r => r.Id == foreignRequestId).Select(r => r.PatientId).SingleAsync();
        return (charge, own, foreign);
    }

    private async Task<(Guid Independent, Guid Foreign)> ConsultationOwnersAsync(Guid independentId, Guid foreignId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        var independent = await db.Consultations.AsNoTracking().Where(c => c.Id == independentId).Select(c => c.PatientId).SingleAsync();
        var foreign = await db.Consultations.AsNoTracking().Where(c => c.Id == foreignId).Select(c => c.PatientId).SingleAsync();
        return (independent, foreign);
    }

    private async Task<Guid> PrescriptionOwnerAsync(Guid prescriptionId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>().Prescriptions.AsNoTracking()
            .Where(p => p.Id == prescriptionId).Select(p => p.PatientId).SingleAsync();
    }

    private async Task<string> AllergiesAsync(Guid patientId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CoreDbContext>().PatientClinicalSummaries.AsNoTracking()
            .Where(x => x.PatientId == patientId).Select(x => x.AllergiesJson).FirstOrDefaultAsync() ?? "[]";
    }

    private static async Task<PagedResult<PatientRegistryCard>> SearchAsync(HttpClient client, string q)
    {
        var response = await client.GetAsync($"/api/v1/tenant/patients/search?q={Uri.EscapeDataString(q)}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PagedResult<PatientRegistryCard>>(Json))!;
    }
}
