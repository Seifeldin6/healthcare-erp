using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Erp.Api.Sync;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Erp.SharedKernel.Sync;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

// Runs on its own database where the seeded placeholder texts are published (as on a Development server). Tests read the
// current version ids from the API instead of assuming them, so they do not depend on each other's publications.
[Collection("IntegrationTests")]
public class LegalAndConsentTests : IClassFixture<LegalTestWebApplicationFactory>
{
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly LegalTestWebApplicationFactory _factory;

    public LegalAndConsentTests(LegalTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SeededPlaceholders_AreMarkedAsDraftsForALawyer_InArabicAndEnglish_AndDraftsAreNeverPublic()
    {
        var root = _factory.CreateClient();
        var patientDocs = await DocumentsAsync(root, "Patient");
        foreach (var type in new[] { "TermsOfUse", "PrivacyPolicy", "HealthDataConsent", "HistorySharingConsent", "TelemedicineConsent", "CancellationRefundPolicy" })
            Assert.Contains(patientDocs, d => d.DocumentType == type);
        Assert.All(patientDocs, d => Assert.Equal("Patient", d.Audience));

        var privacy = patientDocs.Single(d => d.DocumentType == "PrivacyPolicy").Current!;
        Assert.True(privacy.IsPlaceholder);
        Assert.StartsWith(LegalDocumentSeeder.PlaceholderTitlePrefixEn, privacy.TitleEn);
        Assert.StartsWith(LegalDocumentSeeder.PlaceholderTitlePrefixAr, privacy.TitleAr);
        Assert.Contains("lawyer", privacy.BodyEn);
        Assert.Contains("محامٍ", privacy.BodyAr);
        Assert.Equal(64, privacy.ContentSha256.Length);

        Assert.Contains(await DocumentsAsync(root, "Website"), d => d.DocumentType == "CookiePolicy");
        Assert.Equal(HttpStatusCode.OK, (await root.GetAsync($"/api/v1/legal/documents/{privacy.DocumentId}/versions/{privacy.VersionNumber}")).StatusCode);

        var sa = await new ScenarioHelper(_factory).LoginAsync("superadmin@erp.local");
        var cookie = (await DocumentsAsync(root, "Website")).Single(d => d.DocumentType == "CookiePolicy");
        var draft = await CreateDraftAsync(sa, cookie.DocumentId, "Cookie policy");
        await ScenarioHelper.AssertErrorAsync(await root.GetAsync($"/api/v1/legal/documents/{cookie.DocumentId}/versions/{draft.VersionNumber}"), HttpStatusCode.NotFound, "LEGAL_DOCUMENT_NOT_FOUND");
        Assert.Equal(cookie.Current!.VersionId, (await DocumentsAsync(root, "Website")).Single(d => d.DocumentType == "CookiePolicy").Current!.VersionId);
    }

    [Fact]
    public async Task Patient_IsBlockedFromNewActivity_UntilAcceptingAndConsenting_WhileFrontDeskAndClinicalWorkContinue()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var first = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var second = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 1);
        var (registration, patient) = await RegisterAsync(s);

        var pending = registration.PendingLegalDocuments!;
        Assert.Contains(pending.Documents, d => d.DocumentType == "TermsOfUse" && d.Kind == "Acceptance");
        Assert.Contains(pending.Documents, d => d.DocumentType == "PrivacyPolicy" && d.Kind == "Acceptance");
        Assert.Contains(pending.Documents, d => d.DocumentType == "HealthDataConsent" && d.Kind == "Consent" && d.ConsentType == "HealthDataProcessing");
        Assert.Contains(pending.Documents, d => d.DocumentType == "TelemedicineConsent" && d.RequiredFor == "ConsultationRequest");
        Assert.DoesNotContain(pending.Documents, d => d.DocumentType == "HistorySharingConsent");

        var holdPath = $"/api/v1/hospital-bookings/schedules/slots/{first[0].Id}/hold";
        var blocked = await patient.PostAsync(holdPath, null);
        var error = await AssertErrorAsync(blocked, HttpStatusCode.Forbidden, "LEGAL_ACCEPTANCE_REQUIRED");
        Assert.NotEmpty(error.Errors!["documentVersionIds"]);

        var acceptanceIds = pending.Documents.Where(d => d.Kind == "Acceptance").Select(d => d.DocumentVersionId).ToList();
        var accepted = await patient.PostAsJsonAsync("/api/v1/legal/acceptances", new LegalEndpoints.AcceptLegalDocumentsRequest(acceptanceIds, AcceptanceChannel.PatientApp, "ar"), Json);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var afterAccept = (await accepted.Content.ReadFromJsonAsync<LegalEndpoints.AcceptLegalDocumentsResponse>(Json))!;
        Assert.Equal(2, afterAccept.Acceptances.Count);
        Assert.All(afterAccept.Pending.Documents, d => Assert.Equal("Consent", d.Kind));

        // Accepting again returns the same rows
        var again = (await (await patient.PostAsJsonAsync("/api/v1/legal/acceptances", new LegalEndpoints.AcceptLegalDocumentsRequest(acceptanceIds, AcceptanceChannel.PatientApp), Json))
            .Content.ReadFromJsonAsync<LegalEndpoints.AcceptLegalDocumentsResponse>(Json))!;
        Assert.Equal(afterAccept.Acceptances.Select(a => a.Id).OrderBy(x => x), again.Acceptances.Select(a => a.Id).OrderBy(x => x));

        await AssertErrorAsync(await patient.PostAsync(holdPath, null), HttpStatusCode.Forbidden, "CONSENT_REQUIRED");

        var healthDataVersion = pending.Documents.Single(d => d.DocumentType == "HealthDataConsent").DocumentVersionId;
        var granted = await patient.PostAsJsonAsync("/api/v1/core/patients/me/consents", new ConsentEndpoints.GrantConsentRequest(ConsentType.HealthDataProcessing, healthDataVersion), Json);
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        Assert.True((await granted.Content.ReadFromJsonAsync<ConsentEndpoints.PatientConsentResponse>(Json))!.IsActive);
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsync(holdPath, null)).StatusCode);

        // A consultation request also needs the telemedicine consent
        var consultation = new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Recurring headaches", true);
        await AssertErrorAsync(await patient.PostAsJsonAsync("/api/v1/consultations", consultation, Json), HttpStatusCode.Forbidden, "CONSENT_REQUIRED");
        var telemedicineVersion = pending.Documents.Single(d => d.DocumentType == "TelemedicineConsent").DocumentVersionId;
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsJsonAsync("/api/v1/legal/acceptances",
            new LegalEndpoints.AcceptLegalDocumentsRequest([telemedicineVersion], AcceptanceChannel.PatientApp), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await patient.PostAsJsonAsync("/api/v1/consultations", consultation, Json)).StatusCode);

        // Withdrawing health-data processing blocks new activity again and deletes nothing
        var withdrawn = await patient.PostAsync("/api/v1/core/patients/me/consents/HealthDataProcessing/withdraw", null);
        Assert.Equal(HttpStatusCode.OK, withdrawn.StatusCode);
        Assert.False((await withdrawn.Content.ReadFromJsonAsync<ConsentEndpoints.PatientConsentResponse>(Json))!.IsActive);
        await AssertErrorAsync(await patient.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/online", new CreateOnlineBookingRequest(second[0].Id), Json), HttpStatusCode.Forbidden, "CONSENT_REQUIRED");
        await AssertErrorAsync(await patient.PostAsync("/api/v1/core/patients/me/consents/HealthDataProcessing/withdraw", null), HttpStatusCode.NotFound, "CONSENT_NOT_FOUND");
        await AssertErrorAsync(await patient.PostAsync("/api/v1/core/patients/me/consents/Everything/withdraw", null), HttpStatusCode.BadRequest, "BAD_REQUEST");
        var history = await patient.GetFromJsonAsync<PagedResult<ConsentEndpoints.PatientConsentResponse>>("/api/v1/core/patients/me/consents?pageNumber=1&pageSize=20", Json);
        Assert.Contains(history!.Items, c => c.ConsentType == "HealthDataProcessing" && !c.IsActive);
        Assert.Contains(history.Items, c => c.ConsentType == "Telemedicine" && c.IsActive);

        // Reception and doctors still have the acceptable use policy pending, but front desk and clinical work never stop
        var receptionPending = await tenant.Reception.Client.GetFromJsonAsync<LegalEndpoints.LegalPendingResponse>("/api/v1/legal/me/pending", Json);
        Assert.Contains(receptionPending!.Documents, d => d.DocumentType == "AcceptableUsePolicy" && d.Audience == "Staff");
        var walkIn = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(registration.PatientId, BookingPaymentMethod.Cash, ScheduleSlotId: second[0].Id), Json);
        Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);
        var booking = (await walkIn.Content.ReadFromJsonAsync<BookingResponse>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.SecondDoctor.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/visit", new CompleteVisitRequest("Migraine"), Json)).StatusCode);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var audits = await coreDb.AuditLogs.AsNoTracking().Where(a => a.UserId == registration.UserId).Select(a => a.ActionType).ToListAsync();
        Assert.Contains(AuditActionType.GrantConsent, audits);
        Assert.Contains(AuditActionType.WithdrawConsent, audits);
        Assert.True(await coreDb.LegalAcceptances.AsNoTracking().AnyAsync(a => a.UserId == registration.UserId && a.Locale == "ar" && a.Channel == AcceptanceChannel.PatientApp));
    }

    [Fact]
    public async Task Registration_RecordsAcceptedVersionsAndHistorySharing_AndRefusesUnknownVersionsWithoutCreatingTheAccount()
    {
        var s = new ScenarioHelper(_factory);
        var docs = await DocumentsAsync(s.Root, "Patient");
        var ids = new[] { "TermsOfUse", "PrivacyPolicy", "HealthDataConsent", "TelemedicineConsent" }
            .Select(t => docs.Single(d => d.DocumentType == t).Current!.VersionId)
            .ToList();

        var (registration, patient) = await RegisterAsync(s, ids, historySharing: true);
        Assert.Empty(registration.PendingLegalDocuments!.DocumentVersionIds);
        var status = await patient.GetFromJsonAsync<ConsentEndpoints.ConsentStatusResponse>("/api/v1/core/patients/me/consents/status", Json);
        Assert.True(status!.HealthDataProcessing.Active);
        Assert.True(status.HistorySharing.Active);
        Assert.True(status.Telemedicine.Active);
        var acceptances = await patient.GetFromJsonAsync<PagedResult<LegalEndpoints.LegalAcceptanceResponse>>("/api/v1/legal/me/acceptances?pageNumber=1&pageSize=50", Json);
        Assert.Equal(5, acceptances!.TotalCount);

        // A version of another audience, or an unknown id, is refused before any account is created
        var tenantDoc = (await DocumentsAsync(s.Root, "Tenant")).Single(d => d.DocumentType == "TenantSubscriptionAgreement").Current!.VersionId;
        foreach (var bad in new[] { tenantDoc, Guid.NewGuid() })
        {
            var email = $"legal.reg.{Guid.NewGuid():N}@erp.local";
            await AssertErrorAsync(await RegisterRawAsync(s.Root, email, [bad]), HttpStatusCode.NotFound, "LEGAL_DOCUMENT_NOT_FOUND");
            await AssertErrorAsync(await s.Root.PostAsJsonAsync("/api/v1/core/auth/login", new AuthEndpoints.LoginRequest(email, "Password123!"), Json), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        }

        // Login and refresh carry the same pending list
        var login = await TestAuthHelper.LoginAsync(s.Root, _registeredEmails[registration.UserId]);
        Assert.NotNull(login.PendingLegalDocuments);
        Assert.Empty(login.PendingLegalDocuments!.DocumentVersionIds);
        var refresh = await s.Root.PostAsJsonAsync("/api/v1/core/auth/refresh", new AuthEndpoints.RefreshRequest(login.RefreshToken), Json);
        Assert.NotNull((await refresh.Content.ReadFromJsonAsync<AuthEndpoints.RefreshResponse>(Json))!.PendingLegalDocuments);
    }

    [Fact]
    public async Task NewVersion_RequiresReacceptance_EditorialFixDoesNot_AndANoticePeriodDefersIt()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();
        var (_, patient) = await RegisterAsync(s);
        await ScenarioHelper.AcceptAllPendingAsync(patient);
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsync(HoldPath(await NewSlotAsync(tenant, tenant.Doctor.UserId)), null)).StatusCode);

        var terms = (await sa.GetFromJsonAsync<List<LegalEndpoints.AdminLegalDocumentResponse>>("/api/v1/admin/legal/documents", Json))!
            .Single(d => d.DocumentType == "TermsOfUse" && d.Audience == "Patient");
        var previous = (await DocumentsAsync(s.Root, "Patient")).Single(d => d.DocumentType == "TermsOfUse").Current!.VersionId;

        // Only the SuperAdmin manages versions
        foreach (var other in new[] { tenant.TenantAdmin.Client, patient, tenant.Doctor.Client })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync($"/api/v1/admin/legal/documents/{terms.DocumentId}/versions",
                new LegalEndpoints.LegalVersionContentRequest("ar", "en", "ar", "en"), Json)).StatusCode);
        }

        var draft = await CreateDraftAsync(sa, terms.DocumentId, "Terms v-next");
        Assert.Equal("Draft", draft.Status);
        var edited = await sa.PutAsJsonAsync($"/api/v1/admin/legal/versions/{draft.VersionId}", new LegalEndpoints.LegalVersionContentRequest("شروط", "Terms (edited)", "نص", "Edited text"), Json);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.False((await edited.Content.ReadFromJsonAsync<LegalEndpoints.LegalVersionResponse>(Json))!.IsPlaceholder);
        await AssertErrorAsync(await sa.PostAsJsonAsync($"/api/v1/admin/legal/versions/{draft.VersionId}/publish", new LegalEndpoints.PublishLegalVersionRequest(" "), Json), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var published = await sa.PostAsJsonAsync($"/api/v1/admin/legal/versions/{draft.VersionId}/publish", new LegalEndpoints.PublishLegalVersionRequest("Clarified the refund section"), Json);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Equal("Published", (await published.Content.ReadFromJsonAsync<LegalEndpoints.LegalVersionResponse>(Json))!.Status);
        await AssertErrorAsync(await sa.PutAsJsonAsync($"/api/v1/admin/legal/versions/{draft.VersionId}", new LegalEndpoints.LegalVersionContentRequest("a", "b", "c", "d"), Json), HttpStatusCode.Conflict, "LEGAL_VERSION_NOT_DRAFT");
        await AssertErrorAsync(await sa.PostAsJsonAsync($"/api/v1/admin/legal/versions/{draft.VersionId}/publish", new LegalEndpoints.PublishLegalVersionRequest("Again"), Json), HttpStatusCode.Conflict, "LEGAL_VERSION_NOT_DRAFT");

        // The new version is required again: new activity stops until it is accepted; the old one is outdated
        var blocked = await AssertErrorAsync(await patient.PostAsync(HoldPath(await NewSlotAsync(tenant, tenant.Doctor.UserId)), null), HttpStatusCode.Forbidden, "LEGAL_ACCEPTANCE_REQUIRED");
        Assert.Contains(draft.VersionId.ToString(), blocked.Errors!["documentVersionIds"]);
        await AssertErrorAsync(await patient.PostAsJsonAsync("/api/v1/legal/acceptances", new LegalEndpoints.AcceptLegalDocumentsRequest([previous], AcceptanceChannel.PatientApp), Json), HttpStatusCode.Conflict, "LEGAL_VERSION_OUTDATED");
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsJsonAsync("/api/v1/legal/acceptances", new LegalEndpoints.AcceptLegalDocumentsRequest([draft.VersionId], AcceptanceChannel.PatientApp), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsync(HoldPath(await NewSlotAsync(tenant, tenant.Doctor.UserId)), null)).StatusCode);

        // An editorial fix keeps earlier acceptances valid
        var fix = await CreateDraftAsync(sa, terms.DocumentId, "Terms typo fix");
        Assert.Equal(HttpStatusCode.OK, (await sa.PostAsJsonAsync($"/api/v1/admin/legal/versions/{fix.VersionId}/publish", new LegalEndpoints.PublishLegalVersionRequest("Typo", RequiresReacceptance: false), Json)).StatusCode);
        Assert.DoesNotContain(fix.VersionId, (await patient.GetFromJsonAsync<LegalEndpoints.LegalPendingResponse>("/api/v1/legal/me/pending", Json))!.DocumentVersionIds);
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsync(HoldPath(await NewSlotAsync(tenant, tenant.SecondDoctor.UserId)), null)).StatusCode);

        // A future effective date is a notice period: shown as upcoming, not required yet
        var upcoming = await CreateDraftAsync(sa, terms.DocumentId, "Terms next year");
        Assert.Equal(HttpStatusCode.OK, (await sa.PostAsJsonAsync($"/api/v1/admin/legal/versions/{upcoming.VersionId}/publish",
            new LegalEndpoints.PublishLegalVersionRequest("New services", EffectiveAtUtc: DateTimeOffset.UtcNow.AddDays(10)), Json)).StatusCode);
        var listed = (await DocumentsAsync(s.Root, "Patient")).Single(d => d.DocumentType == "TermsOfUse");
        Assert.Equal(fix.VersionId, listed.Current!.VersionId);
        Assert.Equal(upcoming.VersionId, listed.Upcoming!.VersionId);
        Assert.DoesNotContain(listed.DocumentId, (await patient.GetFromJsonAsync<LegalEndpoints.LegalPendingResponse>("/api/v1/legal/me/pending", Json))!.Documents.Select(d => d.DocumentId));

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == draft.VersionId.ToString() && a.ActionType == AuditActionType.PublishLegalDocument && a.Reason == "Clarified the refund section"));
    }

    [Fact]
    public async Task TenantAdminWrites_WaitForAcceptance_ButReceptionKeepsWorking_AndTheAdminSeesStaffStatus()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();

        var aup = (await sa.GetFromJsonAsync<List<LegalEndpoints.AdminLegalDocumentResponse>>("/api/v1/admin/legal/documents", Json))!
            .Single(d => d.DocumentType == "AcceptableUsePolicy" && d.Audience == "Tenant");
        var draft = await CreateDraftAsync(sa, aup.DocumentId, "AUP for tenants");
        Assert.Equal(HttpStatusCode.OK, (await sa.PostAsJsonAsync($"/api/v1/admin/legal/versions/{draft.VersionId}/publish", new LegalEndpoints.PublishLegalVersionRequest("New rules"), Json)).StatusCode);

        var department = new CreateDepartmentRequest($"Cardiology {Guid.NewGuid():N}"[..20], "Cardiology", "Room 2");
        await AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/hospitals/{tenant.CenterId}/departments", department, Json), HttpStatusCode.Forbidden, "LEGAL_ACCEPTANCE_REQUIRED");

        var status = await tenant.TenantAdmin.Client.GetFromJsonAsync<PagedResult<LegalEndpoints.StaffLegalStatusResponse>>("/api/v1/tenant/staff/legal-status?pageNumber=1&pageSize=50", Json);
        Assert.Contains(status!.Items, u => u.UserId == tenant.Reception.UserId && u.PendingDocuments.Any(p => p.DocumentType == "AcceptableUsePolicy" && p.Audience == "Staff"));
        Assert.Contains(status.Items, u => u.UserId == tenant.TenantAdmin.UserId && u.PendingDocuments.Any(p => p.Audience == "Tenant"));
        var raw = await tenant.TenantAdmin.Client.GetStringAsync("/api/v1/tenant/staff/legal-status?pageNumber=1&pageSize=50");
        Assert.DoesNotContain("DRAFT - to be replaced", raw);
        foreach (var other in new[] { tenant.Reception.Client, tenant.Doctor.Client, sa })
            Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/v1/tenant/staff/legal-status")).StatusCode);

        // Reception front-desk work does not wait for anything
        var slot = await NewSlotAsync(tenant, tenant.Doctor.UserId, acceptFirst: false, creator: tenant.Reception.Client);
        Assert.NotEqual(Guid.Empty, slot);

        await ScenarioHelper.AcceptAllPendingAsync(tenant.TenantAdmin.Client);
        Assert.Equal(HttpStatusCode.Created, (await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/hospitals/{tenant.CenterId}/departments", department, Json)).StatusCode);
    }

    // Task 26 (owner decision M-02): a walk-in opens no cross-tenant history until the patient approves that tenant in the
    // app, even with history-sharing consent and even though the walk-in opened a file at the tenant.
    [Fact]
    public async Task WalkInTenant_SeesOtherTenantsRecords_OnlyAfterThePatientApprovesItInTheApp()
    {
        var s = new ScenarioHelper(_factory);
        var tenantA = await s.ProvisionTenantAsync();
        var tenantB = await s.ProvisionTenantAsync();
        var (registration, patient) = await RegisterAsync(s);
        await ScenarioHelper.AcceptAllPendingAsync(patient);
        var patientId = registration.PatientId;
        var historyVersion = (await DocumentsAsync(s.Root, "Patient")).Single(d => d.DocumentType == "HistorySharingConsent").Current!.VersionId;
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsJsonAsync("/api/v1/core/patients/me/consents", new ConsentEndpoints.GrantConsentRequest(ConsentType.HistorySharing, historyVersion), Json)).StatusCode);

        // Tenant B records a visit with a prescription.
        var bBooking = await ScenarioHelper.BookOnlineAsync(patient, await NewSlotAsync(tenantB, tenantB.Doctor.UserId));
        Assert.Equal(HttpStatusCode.OK, (await tenantB.Reception.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{bBooking.Id}/check-in", null)).StatusCode);
        var visitRes = await tenantB.Doctor.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{bBooking.Id}/visit",
            new CompleteVisitRequest("Otitis media WB-1", PrescriptionItems: [new PrescriptionItemInput("Amoxicillin 500mg", "1 capsule", "Every 8 hours", "7 days")]), Json);
        Assert.Equal(HttpStatusCode.OK, visitRes.StatusCode);
        var bVisit = (await visitRes.Content.ReadFromJsonAsync<ClinicalVisitResponse>(Json))!;

        // Tenant A's desk books the patient as a walk-in: A's doctor treats the patient but sees only A's records.
        var walkIn = await tenantA.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patientId, BookingPaymentMethod.Cash, await NewSlotAsync(tenantA, tenantA.Doctor.UserId)), Json);
        Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);
        await s.OpenFileAsync(tenantA.TenantId, patientId);
        var historyPath = $"/api/v1/hospital-bookings/patients/{patientId}/visits?pageNumber=1&pageSize=50";
        var summaryPath = $"/api/v1/core/patients/{patientId}/clinical-summary";
        var feedPath = $"/api/v1/hospital-bookings/sync/patients/{patientId}/clinical-visits";
        Assert.DoesNotContain((await HistoryAsync(tenantA.Doctor.Client, historyPath)).Items, v => v.VisitId == bVisit.Id);
        Assert.True((await tenantA.Doctor.Client.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(summaryPath, Json))!.ClinicalSummary.OtherProviderRecordsHidden);
        Assert.DoesNotContain((await tenantA.Doctor.Client.GetFromJsonAsync<SyncFeedResponse<ClinicalVisitSyncDto>>(feedPath, Json))!.Changes, c => c.Id == bVisit.Id);

        // Only the patient (or a linked guardian) approves: staff, another patient and an unknown tenant are refused.
        const string accessPath = "/api/v1/core/patients/me/history-access";
        var approveA = new HistoryAccessEndpoints.GrantHistoryAccessRequest(HospitalCenterId: tenantA.CenterId);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenantA.Doctor.Client.PostAsJsonAsync(accessPath, approveA, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenantA.Reception.Client.PostAsJsonAsync(accessPath, approveA, Json)).StatusCode);
        var (_, stranger) = await RegisterAsync(s);
        await AssertErrorAsync(await stranger.PostAsJsonAsync(accessPath, approveA with { DependentPatientId = patientId }, Json), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        await AssertErrorAsync(await patient.PostAsJsonAsync(accessPath, new HistoryAccessEndpoints.GrantHistoryAccessRequest(TenantId: Guid.NewGuid()), Json), HttpStatusCode.NotFound, "TENANT_NOT_FOUND");
        Assert.DoesNotContain((await HistoryAsync(tenantA.Doctor.Client, historyPath)).Items, v => v.VisitId == bVisit.Id);

        // The patient approves tenant A in the app: A's doctor now sees B's visit and medication.
        var approved = await patient.PostAsJsonAsync(accessPath, approveA, Json);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var approval = (await approved.Content.ReadFromJsonAsync<HistoryAccessEndpoints.HistoryAccessApprovalResponse>(Json))!;
        Assert.Equal(tenantA.TenantId, approval.TenantId);
        Assert.Equal("App", approval.Source);
        Assert.Contains((await HistoryAsync(tenantA.Doctor.Client, historyPath)).Items, v => v.VisitId == bVisit.Id);
        Assert.Contains("Amoxicillin", (await tenantA.Doctor.Client.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(summaryPath, Json))!.ClinicalSummary.ActiveMedicationsJson);
        Assert.Contains((await tenantA.Doctor.Client.GetFromJsonAsync<SyncFeedResponse<ClinicalVisitSyncDto>>(feedPath, Json))!.Changes, c => c.Id == bVisit.Id);
        var mine = (await patient.GetFromJsonAsync<List<HistoryAccessEndpoints.HistoryAccessApprovalResponse>>(accessPath, Json))!;
        Assert.Contains(mine, a => a.TenantId == tenantA.TenantId && a.IsActive);

        // Tenant B, where the patient booked online in the app, is approved by a SelfBooked row the patient can see (P-01).
        Assert.Contains(mine, a => a.TenantId == tenantB.TenantId && a.Source == "SelfBooked" && a.IsActive);

        // Revocation applies to the next read and is audited; a second revocation finds nothing.
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsync($"{accessPath}/{tenantA.TenantId}/revoke", null)).StatusCode);
        Assert.DoesNotContain((await HistoryAsync(tenantA.Doctor.Client, historyPath)).Items, v => v.VisitId == bVisit.Id);
        await AssertErrorAsync(await patient.PostAsync($"{accessPath}/{tenantA.TenantId}/revoke", null), HttpStatusCode.NotFound, "HISTORY_ACCESS_NOT_FOUND");
        using var scope = _factory.Services.CreateScope();
        var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await core.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == approval.Id.ToString() && a.ActionType == AuditActionType.GrantTenantHistoryAccess));
        Assert.True(await core.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == approval.Id.ToString() && a.ActionType == AuditActionType.RevokeTenantHistoryAccess));
    }

    [Fact]
    public async Task P01_RevokingATenantThePatientBookedOnlineAt_HidesOtherTenantsRecords_AndANewOnlineBookingReapproves()
    {
        var s = new ScenarioHelper(_factory);
        var tenantA = await s.ProvisionTenantAsync();
        var tenantB = await s.ProvisionTenantAsync();
        var (registration, patient) = await RegisterAsync(s);
        await ScenarioHelper.AcceptAllPendingAsync(patient);
        var patientId = registration.PatientId;
        var historyVersion = (await DocumentsAsync(s.Root, "Patient")).Single(d => d.DocumentType == "HistorySharingConsent").Current!.VersionId;
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsJsonAsync("/api/v1/core/patients/me/consents", new ConsentEndpoints.GrantConsentRequest(ConsentType.HistorySharing, historyVersion), Json)).StatusCode);

        var bBooking = await ScenarioHelper.BookOnlineAsync(patient, await NewSlotAsync(tenantB, tenantB.Doctor.UserId));
        Assert.Equal(HttpStatusCode.OK, (await tenantB.Reception.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{bBooking.Id}/check-in", null)).StatusCode);
        var bVisit = (await (await tenantB.Doctor.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{bBooking.Id}/visit",
            new CompleteVisitRequest("Otitis media P01-B"), Json)).Content.ReadFromJsonAsync<ClinicalVisitResponse>(Json))!;

        // Tenant A, booked online and treating the patient, sees B's visit through its SelfBooked approval.
        var aBooking = await ScenarioHelper.BookOnlineAsync(patient, await NewSlotAsync(tenantA, tenantA.Doctor.UserId));
        Assert.Equal(HttpStatusCode.OK, (await tenantA.Reception.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{aBooking.Id}/check-in", null)).StatusCode);
        var aVisit = (await (await tenantA.Doctor.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{aBooking.Id}/visit",
            new CompleteVisitRequest("Sinusitis P01-A"), Json)).Content.ReadFromJsonAsync<ClinicalVisitResponse>(Json))!;
        var historyPath = $"/api/v1/hospital-bookings/patients/{patientId}/visits?pageNumber=1&pageSize=50";
        Assert.Contains((await HistoryAsync(tenantA.Doctor.Client, historyPath)).Items, v => v.VisitId == bVisit.Id);

        // Revoking A takes effect although the patient booked online there: A's doctor sees only A's own records.
        const string accessPath = "/api/v1/core/patients/me/history-access";
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsync($"{accessPath}/{tenantA.TenantId}/revoke", null)).StatusCode);
        var afterRevoke = (await HistoryAsync(tenantA.Doctor.Client, historyPath)).Items;
        Assert.Contains(afterRevoke, v => v.VisitId == aVisit.Id);
        Assert.DoesNotContain(afterRevoke, v => v.VisitId == bVisit.Id);
        Assert.Contains((await HistoryAsync(tenantB.Doctor.Client, historyPath)).Items, v => v.VisitId == bVisit.Id);

        // A new online booking at A approves it again (decision recorded in the task 26c report).
        await ScenarioHelper.BookOnlineAsync(patient, await NewSlotAsync(tenantA, tenantA.SecondDoctor.UserId));
        var mine = (await patient.GetFromJsonAsync<List<HistoryAccessEndpoints.HistoryAccessApprovalResponse>>(accessPath, Json))!;
        Assert.Contains(mine, a => a.TenantId == tenantA.TenantId && a.Source == "SelfBooked" && a.IsActive);
        Assert.Contains((await HistoryAsync(tenantA.Doctor.Client, historyPath)).Items, v => v.VisitId == bVisit.Id);
    }

    [Fact]
    public async Task HistorySharingConsent_DecidesWhetherOtherTenantsRecordsAreShown_AndEveryReadIsAudited()
    {
        var s = new ScenarioHelper(_factory);
        var tenantA = await s.ProvisionTenantAsync();
        var tenantB = await s.ProvisionTenantAsync();
        var tenantC = await s.ProvisionTenantAsync();
        var (registration, patient) = await RegisterAsync(s);
        await ScenarioHelper.AcceptAllPendingAsync(patient);
        Assert.Equal(HttpStatusCode.OK, (await patient.PutAsJsonAsync("/api/v1/core/patients/me/clinical-summary",
            new PatientEndpoints.UpdateClinicalSummaryRequest("[\"Penicillin\"]", "[\"Asthma\"]", "[\"Vitamin D\"]", "[\"Appendectomy\"]"), Json)).StatusCode);
        var patientId = registration.PatientId;

        // Tenant B records a visit with a prescription
        var bBooking = await ScenarioHelper.BookOnlineAsync(patient, await NewSlotAsync(tenantB, tenantB.Doctor.UserId));
        Assert.Equal(HttpStatusCode.OK, (await tenantB.Reception.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{bBooking.Id}/check-in", null)).StatusCode);
        var visitRes = await tenantB.Doctor.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{bBooking.Id}/visit",
            new CompleteVisitRequest("Otitis media XB-1", PrescriptionItems: [new PrescriptionItemInput("Amoxicillin 500mg", "1 capsule", "Every 8 hours", "7 days")]), Json);
        Assert.Equal(HttpStatusCode.OK, visitRes.StatusCode);
        var bVisit = (await visitRes.Content.ReadFromJsonAsync<ClinicalVisitResponse>(Json))!;

        // Tenant A's doctor treats the patient now
        var aBooking = await ScenarioHelper.BookOnlineAsync(patient, await NewSlotAsync(tenantA, tenantA.Doctor.UserId));
        var historyPath = $"/api/v1/hospital-bookings/patients/{patientId}/visits?pageNumber=1&pageSize=50";
        var summaryPath = $"/api/v1/core/patients/{patientId}/clinical-summary";
        var feedPath = $"/api/v1/hospital-bookings/sync/patients/{patientId}/clinical-visits";

        Assert.DoesNotContain((await HistoryAsync(tenantA.Doctor.Client, historyPath)).Items, v => v.VisitId == bVisit.Id);
        var hidden = (await tenantA.Doctor.Client.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(summaryPath, Json))!.ClinicalSummary;
        Assert.Contains("Penicillin", hidden.AllergiesJson);
        Assert.Contains("Appendectomy", hidden.MajorSurgeriesJson);
        Assert.Contains("Vitamin D", hidden.ActiveMedicationsJson);
        Assert.DoesNotContain("Amoxicillin", hidden.ActiveMedicationsJson);
        Assert.True(hidden.OtherProviderRecordsHidden);

        // The recording tenant always sees its own entry
        var own = (await tenantB.Doctor.Client.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(summaryPath, Json))!.ClinicalSummary;
        Assert.Contains("Amoxicillin", own.ActiveMedicationsJson);
        Assert.False(own.OtherProviderRecordsHidden);

        var firstFeed = await tenantA.Doctor.Client.GetFromJsonAsync<SyncFeedResponse<ClinicalVisitSyncDto>>(feedPath, Json);
        Assert.DoesNotContain(firstFeed!.Changes, c => c.Id == bVisit.Id);

        // The patient grants the platform-wide history-sharing consent
        var historyVersion = (await DocumentsAsync(s.Root, "Patient")).Single(d => d.DocumentType == "HistorySharingConsent").Current!.VersionId;
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsJsonAsync("/api/v1/core/patients/me/consents", new ConsentEndpoints.GrantConsentRequest(ConsentType.HistorySharing, historyVersion), Json)).StatusCode);

        Assert.Contains((await HistoryAsync(tenantA.Doctor.Client, historyPath)).Items, v => v.VisitId == bVisit.Id);
        await AssertHistoryAuditAsync(tenantA.Doctor.UserId, patientId, crossTenant: true);
        var shared = (await tenantA.Doctor.Client.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(summaryPath, Json))!.ClinicalSummary;
        Assert.Contains("Amoxicillin", shared.ActiveMedicationsJson);
        Assert.False(shared.OtherProviderRecordsHidden);

        // A cursor issued before the consent change is refused, so the device starts again with the new scope
        await AssertErrorAsync(await tenantA.Doctor.Client.GetAsync($"{feedPath}?cursor={Uri.EscapeDataString(firstFeed.NextCursor)}"), HttpStatusCode.BadRequest, "SYNC_CURSOR_INVALID");
        var sharedFeed = await tenantA.Doctor.Client.GetFromJsonAsync<SyncFeedResponse<ClinicalVisitSyncDto>>(feedPath, Json);
        Assert.Contains(sharedFeed!.Changes, c => c.Id == bVisit.Id);

        // Consent never widens who may read: wrong roles, an unrelated tenant, an unassigned nurse
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        foreach (var client in new[] { tenantA.Reception.Client, tenantA.TenantAdmin.Client, superAdmin, tenantC.Doctor.Client, tenantA.Nurse.Client, tenantA.SecondDoctor.Client })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(historyPath)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(summaryPath)).StatusCode);
        }

        // Withdrawal applies to the next read
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsync("/api/v1/core/patients/me/consents/HistorySharing/withdraw", null)).StatusCode);
        Assert.DoesNotContain((await HistoryAsync(tenantA.Doctor.Client, historyPath)).Items, v => v.VisitId == bVisit.Id);
        Assert.DoesNotContain("Amoxicillin", (await tenantA.Doctor.Client.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(summaryPath, Json))!.ClinicalSummary.ActiveMedicationsJson);

        // The consultant brief keeps only the medications, without hospital, doctor or diagnosis context
        var consultant = await s.LoginAsync("consultant@erp.local");
        Assert.Equal(HttpStatusCode.Created, (await patient.PostAsJsonAsync("/api/v1/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Ear pain follow-up", true), Json)).StatusCode);
        var brief = (await consultant.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(summaryPath, Json))!.ClinicalSummary.ActiveMedicationsJson;
        Assert.Contains("Amoxicillin", brief);
        foreach (var context in new[] { "HospitalName", "DoctorName", "Diagnosis", "Otitis", tenantB.Doctor.UserId.ToString() })
            Assert.DoesNotContain(context, brief);

        // Past the 30-day window the relationship, and with it every read, ends even with consent
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsJsonAsync("/api/v1/core/patients/me/consents", new ConsentEndpoints.GrantConsentRequest(ConsentType.HistorySharing, historyVersion), Json)).StatusCode);
        using (var scope = _factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            var expired = DateTimeOffset.UtcNow.AddDays(-31);
            await hospitalDb.Bookings.Where(b => b.Id == aBooking.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(b => b.ScheduledStartUtc, expired.AddHours(-1)).SetProperty(b => b.ScheduledEndUtc, expired));
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await tenantA.Doctor.Client.GetAsync(historyPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenantA.Doctor.Client.GetAsync(summaryPath)).StatusCode);
    }

    [Fact]
    public async Task FrontDesk_RecordsSignedConsent_OnlyForItsOwnPatients_AndOffline()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var otherTenant = await s.ProvisionTenantAsync();
        var (registration, patient) = await RegisterAsync(s);
        var (stranger, _) = await RegisterAsync(s);
        var patientId = registration.PatientId;
        var consentsPath = $"/api/v1/tenant/patients/{patientId}/consents";
        var statusPath = $"/api/v1/tenant/patients/{patientId}/consent-status";
        var healthDataVersion = (await DocumentsAsync(s.Root, "Patient")).Single(d => d.DocumentType == "HealthDataConsent").Current!.VersionId;
        var request = new ConsentEndpoints.StaffConsentRequest(ConsentType.HealthDataProcessing, healthDataVersion, Id: Guid.NewGuid(), PaperReference: "DESK-2026-001");

        // Without a booking at the tenant the patient is not visible to the desk
        await AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(consentsPath, request, Json), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");

        var walkIn = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patientId, BookingPaymentMethod.Cash, ScheduleSlotId: await NewSlotAsync(tenant, tenant.Doctor.UserId)), Json);
        Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);

        var recorded = await tenant.Reception.Client.PostAsJsonAsync(consentsPath, request, Json);
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        var consent = (await recorded.Content.ReadFromJsonAsync<ConsentEndpoints.PatientConsentResponse>(Json))!;
        Assert.Equal(request.Id, consent.Id);
        Assert.Equal("StaffRecordedSigned", consent.Method);
        await AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(consentsPath, request, Json), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");

        var status = await tenant.TenantAdmin.Client.GetFromJsonAsync<ConsentEndpoints.ConsentStatusResponse>(statusPath, Json);
        Assert.True(status!.HealthDataProcessing.Active);
        Assert.False(status.HistorySharing.Active);
        Assert.DoesNotContain((await patient.GetFromJsonAsync<LegalEndpoints.LegalPendingResponse>("/api/v1/legal/me/pending", Json))!.Documents, d => d.DocumentType == "HealthDataConsent");

        // Shape rules: telemedicine is app-only, and a scan or a paper reference is required
        await AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(consentsPath, request with { Id = null, ConsentType = ConsentType.Telemedicine }, Json), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(consentsPath, request with { Id = null, PaperReference = null }, Json), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(consentsPath, request with { Id = null, SignedFormFileId = Guid.NewGuid() }, Json), HttpStatusCode.NotFound, "FILE_NOT_FOUND");

        // Another tenant, another patient, and roles outside the desk
        await AssertErrorAsync(await otherTenant.Reception.Client.PostAsJsonAsync(consentsPath, request with { Id = null }, Json), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");
        await AssertErrorAsync(await otherTenant.TenantAdmin.Client.GetAsync(statusPath), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");
        await AssertErrorAsync(await tenant.Reception.Client.GetAsync($"/api/v1/tenant/patients/{stranger.PatientId}/consent-status"), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        foreach (var client in new[] { tenant.Doctor.Client, tenant.Nurse.Client, superAdmin, patient })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(consentsPath, request with { Id = null }, Json)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(statusPath)).StatusCode);
        }

        // A desk that was offline sends the signed history-sharing form in a sync batch
        var historyVersion = (await DocumentsAsync(s.Root, "Patient")).Single(d => d.DocumentType == "HistorySharingConsent").Current!.VersionId;
        var body = JsonSerializer.SerializeToElement(new ConsentEndpoints.StaffConsentRequest(ConsentType.HistorySharing, historyVersion, Id: Guid.NewGuid(), PaperReference: "DESK-2026-002"), Json);
        var batch = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/sync/batch",
            new SyncBatchRequest([new SyncBatchOperation(Guid.NewGuid(), $"consent-{Guid.NewGuid():N}", "POST", consentsPath, body)]), Json);
        Assert.Equal(HttpStatusCode.OK, batch.StatusCode);
        Assert.Equal(SyncBatchOperationStatus.Applied, Assert.Single((await batch.Content.ReadFromJsonAsync<SyncBatchResponse>(Json))!.Results).Status);
        Assert.True((await tenant.Reception.Client.GetFromJsonAsync<ConsentEndpoints.ConsentStatusResponse>(statusPath, Json))!.HistorySharing.Active);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == consent.Id.ToString() && a.ActionType == AuditActionType.GrantConsent && a.TenantId == tenant.TenantId && a.UserId == tenant.Reception.UserId));
    }

    private async Task<(AuthEndpoints.RegisterPatientResponse Response, HttpClient Client)> RegisterAsync(
        ScenarioHelper s, IReadOnlyList<Guid>? accepted = null, bool historySharing = false)
    {
        var email = $"legal.patient.{Guid.NewGuid():N}@erp.local";
        var res = await RegisterRawAsync(s.Root, email, accepted, historySharing);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var registration = (await res.Content.ReadFromJsonAsync<AuthEndpoints.RegisterPatientResponse>(Json))!;
        _registeredEmails[registration.UserId] = email;
        return (registration, TestAuthHelper.CreateAuthenticatedClient(_factory, registration.Token));
    }

    private readonly Dictionary<Guid, string> _registeredEmails = [];

    private static Task<HttpResponseMessage> RegisterRawAsync(HttpClient root, string email, IReadOnlyList<Guid>? accepted, bool historySharing = false)
    {
        var request = new AuthEndpoints.RegisterPatientRequest(
            email,
            ScenarioHelper.RandomPhone(),
            "Password123!",
            "Legal Patient",
            $"29{Random.Shared.NextInt64(100000000000, 999999999999)}",
            new DateOnly(1985, 3, 14),
            Gender.Female,
            BloodType.OPositive,
            64m,
            165m,
            AcceptedDocumentVersionIds: accepted?.ToList(),
            HistorySharingConsent: historySharing,
            Locale: "en");
        return root.PostAsJsonAsync("/api/v1/core/auth/register-patient", request, Json);
    }

    private static async Task<List<LegalEndpoints.LegalDocumentResponse>> DocumentsAsync(HttpClient client, string audience)
        => (await client.GetFromJsonAsync<List<LegalEndpoints.LegalDocumentResponse>>($"/api/v1/legal/documents?audience={audience}", Json))!;

    private static async Task<LegalEndpoints.LegalVersionResponse> CreateDraftAsync(HttpClient superAdmin, Guid documentId, string title)
    {
        var res = await superAdmin.PostAsJsonAsync($"/api/v1/admin/legal/documents/{documentId}/versions",
            new LegalEndpoints.LegalVersionContentRequest($"{title} (ar)", title, "نص عربي", $"{title} text"), Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<LegalEndpoints.LegalVersionResponse>(Json))!;
    }

    // One slot on a far-future day of its own, so holds never hit the one-per-doctor-per-day limit.
    private static async Task<Guid> NewSlotAsync(TenantScenario tenant, Guid doctorUserId, bool acceptFirst = false, HttpClient? creator = null)
    {
        if (acceptFirst)
            await ScenarioHelper.AcceptAllPendingAsync(tenant.TenantAdmin.Client);
        return (await ScenarioHelper.CreateSlotsAsync(creator ?? tenant.TenantAdmin.Client, tenant, doctorUserId, 1))[0].Id;
    }

    private static string HoldPath(Guid slotId) => $"/api/v1/hospital-bookings/schedules/slots/{slotId}/hold";

    private static async Task<PagedResult<HospitalVisitSummaryResponse>> HistoryAsync(HttpClient client, string path)
    {
        var res = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<PagedResult<HospitalVisitSummaryResponse>>(Json))!;
    }

    private async Task AssertHistoryAuditAsync(Guid userId, Guid patientId, bool crossTenant)
    {
        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var entries = await coreDb.AuditLogs.AsNoTracking()
            .Where(a => a.UserId == userId && a.EntityId == patientId.ToString() && a.ActionType == AuditActionType.ReadClinicalHistory)
            .Select(a => a.NewValuesJson!)
            .ToListAsync();
        Assert.Contains(entries, json =>
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.GetProperty("CrossTenant").GetBoolean() == crossTenant &&
                   doc.RootElement.GetProperty("HistorySharing").GetBoolean();
        });
    }

    private static async Task<ErrorResponse> AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Expected {(int)status} {code}, got {(int)response.StatusCode}: {text}");
        var error = JsonSerializer.Deserialize<ErrorResponse>(text, Json)!;
        Assert.Equal(code, error.Code);
        return error;
    }
}
