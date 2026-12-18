using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Media;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Pagination;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;
using static Erp.Modules.Consultations.Endpoints.ConsultationEndpoints;
using static Erp.Modules.Core.Endpoints.PatientRegistryEndpoints;

namespace Erp.Tests.Integration;

// A file saved from a dependent child's consultation goes to both the child's documents and the acting guardian's own
// documents; a linked guardian reads the child's documents while the family link is open, and keeps the own copy after.
[Collection("IntegrationTests")]
public class DependentConsultationDocumentsTests : IClassFixture<LegalTestWebApplicationFactory>
{
    private const string Consultations = "/api/v1/consultations";
    private const string MyDocuments = "/api/v1/core/patients/me/documents";
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly LegalTestWebApplicationFactory _factory;

    public DependentConsultationDocumentsTests(LegalTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SavingAChildsConsultationFile_WritesBothLibraries_AndTheGuardiansCopyOutlivesTheLink()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var otherTenant = await s.ProvisionTenantAsync();
        var consent = await PatientRegistryTests.HealthConsentAsync(s);
        var mother = await RegisterAppPatientAsync(s, new DateOnly(1986, 3, 3));
        var father = await RegisterAppPatientAsync(s, new DateOnly(1984, 5, 5));
        var stranger = await RegisterAppPatientAsync(s, new DateOnly(1990, 2, 2));
        foreach (var parent in new[] { mother, father })
            Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
                PatientRegistryTests.NewPatient(consent, parent.DateOfBirth) with { NationalId = parent.NationalId }, Json)).StatusCode);

        var linked = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{mother.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.Parent, NewDependent: new NewDependentInput(
                $"Salma{Guid.NewGuid().ToString("N")[..4]} Child", DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-6), Gender.Female, consent)), Json);
        Assert.Equal(HttpStatusCode.Created, linked.StatusCode);
        var childId = (await linked.Content.ReadFromJsonAsync<DependentLinkResponse>(Json))!.DependentPatientId;
        Assert.Equal(HttpStatusCode.Created, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{father.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.Parent, DependentPatientId: childId), Json)).StatusCode);

        var consultant = await s.LoginAsync("consultant@erp.local");
        await ScenarioHelper.AcceptAllPendingAsync(consultant);
        var created = await mother.Client.PostAsJsonAsync(Consultations, new CreateConsultationRequest(
            ConsultationsDbSeeder.DefaultConsultantProfileId, "Itchy rash on both arms", true, DependentPatientId: childId, DependentWeightKg: 21.5m), Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var consultation = (await created.Content.ReadFromJsonAsync<ConsultationResponse>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsJsonAsync($"{Consultations}/{consultation.Id}/accept", new AcceptConsultationRequest(null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mother.Client.PostAsJsonAsync("/api/v1/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(consultation.Id, consultation.AgreedFeeAmount), Json)).StatusCode);

        var chat = await MediaTestHelper.UploadAndConfirmAsync(_factory, mother.Client, consultation.Id, "rash.png", "image/png", MediaTestHelper.Png(8, 8));
        Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, chat.File.Id));
        var savePath = $"{Consultations}/{consultation.Id}/attachments/{chat.File.Id}/save-to-documents";

        // Only the acting guardian saves: the other linked guardian, a stranger and staff of another tenant are refused
        foreach (var client in new[] { father.Client, stranger.Client })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(savePath, new SaveAttachmentToDocumentsRequest("Rash"), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await otherTenant.Reception.Client.PostAsJsonAsync(savePath, new SaveAttachmentToDocumentsRequest("Rash"), Json), HttpStatusCode.Forbidden, "FORBIDDEN");
        var sameIds = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await mother.Client.PostAsJsonAsync(savePath,
            new SaveAttachmentToDocumentsRequest("Rash", sameIds, sameIds), Json)).StatusCode);

        var guardianDocumentId = Guid.NewGuid();
        var childDocumentId = Guid.NewGuid();
        var saved = await mother.Client.PostAsJsonAsync(savePath, new SaveAttachmentToDocumentsRequest("Rash photo", guardianDocumentId, childDocumentId), Json);
        var raw = await saved.Content.ReadAsStringAsync();
        Assert.True(saved.StatusCode == HttpStatusCode.Created, raw);
        var both = JsonSerializer.Deserialize<SavedConsultationDocumentResponse>(raw, Json)!;
        Assert.Equal(guardianDocumentId, both.Id);
        Assert.Equal(mother.PatientId, both.PatientId);
        Assert.Equal("ConsultationChat", both.Source);
        Assert.Equal(consultation.Id, both.SourceConsultationId);
        Assert.NotNull(both.DependentCopy);
        Assert.Equal(childDocumentId, both.DependentCopy!.Id);
        Assert.Equal(childId, both.DependentCopy.PatientId);
        Assert.Equal("Rash photo", both.DependentCopy.Title);
        Assert.NotEqual(both.File.Id, both.DependentCopy.File.Id);

        // A retry with the same ids records nothing twice
        await ScenarioHelper.AssertErrorAsync(await mother.Client.PostAsJsonAsync(savePath,
            new SaveAttachmentToDocumentsRequest("Rash photo", guardianDocumentId, childDocumentId), Json), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");

        // The guardian's own library has its copy; the child's library is read with dependentPatientId while linked
        Assert.Contains((await ListAsync(mother.Client, MyDocuments)).Items, d => d.Id == guardianDocumentId);
        Assert.DoesNotContain((await ListAsync(mother.Client, MyDocuments)).Items, d => d.Id == childDocumentId);
        var childLibrary = $"{MyDocuments}?dependentPatientId={childId}";
        Assert.Contains((await ListAsync(mother.Client, childLibrary)).Items, d => d.Id == childDocumentId);
        Assert.Contains((await ListAsync(father.Client, childLibrary)).Items, d => d.Id == childDocumentId);
        var childDocument = await mother.Client.GetFromJsonAsync<PatientDocumentEndpoints.PatientDocumentResponse>($"{MyDocuments}/{childDocumentId}?dependentPatientId={childId}", Json);
        Assert.NotNull(childDocument!.Links);

        // A document is read only through its owner's library; strangers, another patient and staff are refused
        await ScenarioHelper.AssertErrorAsync(await mother.Client.GetAsync($"{MyDocuments}/{childDocumentId}"), HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await mother.Client.GetAsync($"{MyDocuments}/{guardianDocumentId}?dependentPatientId={childId}"), HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await stranger.Client.GetAsync(childLibrary), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        await ScenarioHelper.AssertErrorAsync(await stranger.Client.GetAsync($"{MyDocuments}/{childDocumentId}?dependentPatientId={childId}"), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        await ScenarioHelper.AssertErrorAsync(await mother.Client.GetAsync($"{MyDocuments}?dependentPatientId={stranger.PatientId}"), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        await ScenarioHelper.AssertErrorAsync(await stranger.Client.GetAsync($"{MyDocuments}/{guardianDocumentId}"), HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");
        foreach (var staff in new[] { tenant.Reception.Client, otherTenant.Doctor.Client, consultant })
            await ScenarioHelper.AssertErrorAsync(await staff.GetAsync(childLibrary), HttpStatusCode.Forbidden, "FORBIDDEN");

        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var copies = await core.PatientDocuments.AsNoTracking().Where(d => d.Id == guardianDocumentId || d.Id == childDocumentId).ToListAsync();
            Assert.Equal(2, copies.Count);
            var files = await core.StoredFiles.AsNoTracking().Where(f => copies.Select(c => c.StoredFileId).Contains(f.Id)).ToListAsync();
            Assert.Contains(files, f => f.ScopeId == mother.PatientId && f.ScopeType == MediaScopeTypes.PatientDocuments);
            Assert.Contains(files, f => f.ScopeId == childId && f.ScopeType == MediaScopeTypes.PatientDocuments);
            Assert.True(await core.AuditLogs.AsNoTracking().AnyAsync(a =>
                a.ActionType == AuditActionType.SaveDependentConsultationDocument && a.EntityId == childDocumentId.ToString() && a.UserId == mother.UserId));
            Assert.True(await core.AuditLogs.AsNoTracking().AnyAsync(a =>
                a.ActionType == AuditActionType.ReadDependentRecord && a.EntityId == childDocumentId.ToString() && a.UserId == mother.UserId));
            Assert.True(await core.AuditLogs.AsNoTracking().AnyAsync(a =>
                a.ActionType == AuditActionType.ReadDependentRecord && a.EntityId == childId.ToString() && a.UserId == father.UserId));
        }

        // Once the desk ends the mother's link she no longer reads the child's library, but keeps her own copy
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{mother.PatientId}/dependents/{childId}/end",
            new EndDependentLinkRequest("Custody order"), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await mother.Client.GetAsync(childLibrary), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        await ScenarioHelper.AssertErrorAsync(await mother.Client.GetAsync($"{MyDocuments}/{childDocumentId}?dependentPatientId={childId}"), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        Assert.Contains((await ListAsync(mother.Client, MyDocuments)).Items, d => d.Id == guardianDocumentId);
        Assert.Equal(HttpStatusCode.OK, (await mother.Client.GetAsync($"{MyDocuments}/{guardianDocumentId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await mother.Client.PostAsJsonAsync(savePath, new SaveAttachmentToDocumentsRequest("Again"), Json)).StatusCode);

        // The child keeps the copy, still readable by the guardian whose link is open
        Assert.Contains((await ListAsync(father.Client, childLibrary)).Items, d => d.Id == childDocumentId);
    }

    [Fact]
    public async Task SavingAChildsConsultationFile_WhenTheChildsSpaceIsFull_SavesNothingAndCopiesNoObject()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var consent = await PatientRegistryTests.HealthConsentAsync(s);
        var mother = await RegisterAppPatientAsync(s, new DateOnly(1987, 4, 4));
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            PatientRegistryTests.NewPatient(consent, mother.DateOfBirth) with { NationalId = mother.NationalId }, Json)).StatusCode);
        var linked = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{mother.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.Parent, NewDependent: new NewDependentInput(
                $"Omar{Guid.NewGuid().ToString("N")[..4]} Child", DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-4), Gender.Male, consent)), Json);
        Assert.Equal(HttpStatusCode.Created, linked.StatusCode);
        var childId = (await linked.Content.ReadFromJsonAsync<DependentLinkResponse>(Json))!.DependentPatientId;

        var consultant = await s.LoginAsync("consultant@erp.local");
        await ScenarioHelper.AcceptAllPendingAsync(consultant);
        var created = await mother.Client.PostAsJsonAsync(Consultations, new CreateConsultationRequest(
            ConsultationsDbSeeder.DefaultConsultantProfileId, "Fever since last night", true, DependentPatientId: childId, DependentWeightKg: 16m), Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var consultation = (await created.Content.ReadFromJsonAsync<ConsultationResponse>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsJsonAsync($"{Consultations}/{consultation.Id}/accept", new AcceptConsultationRequest(null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mother.Client.PostAsJsonAsync("/api/v1/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(consultation.Id, consultation.AgreedFeeAmount), Json)).StatusCode);
        var chat = await MediaTestHelper.UploadAndConfirmAsync(_factory, mother.Client, consultation.Id, "fever.png", "image/png", MediaTestHelper.Png(8, 8));
        Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, chat.File.Id));

        // The child's document space is full; the guardian's own space has room
        var filler = Guid.NewGuid();
        string storageRoot;
        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var quota = scope.ServiceProvider.GetRequiredService<IOptions<MediaOptions>>().Value.PatientDocumentsQuotaBytes;
            core.StoredFiles.Add(StoredFile.CreatePendingUpload(
                filler,
                new StoragePartition(StoragePartitionKind.Patient, childId),
                new MediaScope(MediaScopeTypes.PatientDocuments, childId),
                Guid.NewGuid(),
                MediaKind.Pdf,
                "filler.pdf",
                "application/pdf",
                quota,
                null,
                $"quarantine/patients/{childId:N}/{filler:N}",
                DateTimeOffset.UtcNow.AddMinutes(10)));
            await core.SaveChangesAsync();
            storageRoot = scope.ServiceProvider.GetRequiredService<IConfiguration>()["FileStorage:RootPath"]!;
        }

        var guardianDocumentId = Guid.NewGuid();
        var childDocumentId = Guid.NewGuid();
        await ScenarioHelper.AssertErrorAsync(await mother.Client.PostAsJsonAsync($"{Consultations}/{consultation.Id}/attachments/{chat.File.Id}/save-to-documents",
            new SaveAttachmentToDocumentsRequest("Fever chart", guardianDocumentId, childDocumentId), Json), HttpStatusCode.Conflict, "STORAGE_QUOTA_EXCEEDED");

        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.False(await core.PatientDocuments.IgnoreQueryFilters().AsNoTracking().AnyAsync(d =>
                d.Id == guardianDocumentId || d.Id == childDocumentId || d.SourceConsultationId == consultation.Id));
            Assert.False(await core.StoredFiles.IgnoreQueryFilters().AsNoTracking().AnyAsync(f =>
                f.ScopeType == MediaScopeTypes.PatientDocuments && (f.ScopeId == mother.PatientId || f.ScopeId == childId) && f.Id != filler));
            Assert.False(await core.AuditLogs.AsNoTracking().AnyAsync(a =>
                a.ActionType == AuditActionType.SaveDependentConsultationDocument && a.EntityId == childDocumentId.ToString()));
        }

        // The guardian's copy was refused before any object was written to the guardian's partition
        var guardianFiles = Path.Combine(storageRoot, "files", "patients", mother.PatientId.ToString("N"));
        Assert.False(Directory.Exists(guardianFiles) && Directory.EnumerateFileSystemEntries(guardianFiles).Any());

        // Once the child's space has room the same ids save both copies
        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            await core.StoredFiles.Where(f => f.Id == filler).ExecuteDeleteAsync();
        }

        var saved = await mother.Client.PostAsJsonAsync($"{Consultations}/{consultation.Id}/attachments/{chat.File.Id}/save-to-documents",
            new SaveAttachmentToDocumentsRequest("Fever chart", guardianDocumentId, childDocumentId), Json);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        Assert.Equal(childDocumentId, (await saved.Content.ReadFromJsonAsync<SavedConsultationDocumentResponse>(Json))!.DependentCopy!.Id);
    }

    [Fact]
    public async Task SavingFromAnAdultsOwnConsultation_WritesOnlyTheCallersLibrary()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await RegisterAppPatientAsync(s, new DateOnly(1992, 7, 7));
        var consultant = await s.LoginAsync("consultant@erp.local");
        await ScenarioHelper.AcceptAllPendingAsync(consultant);
        var created = await patient.Client.PostAsJsonAsync(Consultations,
            new CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Skin rash for a week", true), Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var consultation = (await created.Content.ReadFromJsonAsync<ConsultationResponse>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsJsonAsync($"{Consultations}/{consultation.Id}/accept", new AcceptConsultationRequest(null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsJsonAsync("/api/v1/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(consultation.Id, consultation.AgreedFeeAmount), Json)).StatusCode);

        var chat = await MediaTestHelper.UploadAndConfirmAsync(_factory, patient.Client, consultation.Id, "scan.png", "image/png", MediaTestHelper.Png(8, 8));
        Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, chat.File.Id));

        var saved = await patient.Client.PostAsJsonAsync($"{Consultations}/{consultation.Id}/attachments/{chat.File.Id}/save-to-documents",
            new SaveAttachmentToDocumentsRequest("Scan", DependentDocumentId: Guid.NewGuid()), Json);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        var document = (await saved.Content.ReadFromJsonAsync<SavedConsultationDocumentResponse>(Json))!;
        Assert.Equal(patient.PatientId, document.PatientId);
        Assert.Null(document.DependentCopy);

        using var scope = _factory.Services.CreateScope();
        var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Equal(1, await core.PatientDocuments.AsNoTracking().CountAsync(d => d.SourceConsultationId == consultation.Id));
    }

    [Fact]
    public async Task GuardianOfAChild_ReadsTheWholeLibrary()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var consent = await PatientRegistryTests.HealthConsentAsync(s);
        var mother = await RegisterAppPatientAsync(s, new DateOnly(1985, 8, 8));
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            PatientRegistryTests.NewPatient(consent, mother.DateOfBirth) with { NationalId = mother.NationalId }, Json)).StatusCode);
        var linked = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{mother.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.Parent, NewDependent: new NewDependentInput(
                $"Nour{Guid.NewGuid().ToString("N")[..4]} Child", DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-10), Gender.Female, consent)), Json);
        Assert.Equal(HttpStatusCode.Created, linked.StatusCode);
        var childId = (await linked.Content.ReadFromJsonAsync<DependentLinkResponse>(Json))!.DependentPatientId;

        var otherUserId = Guid.NewGuid();
        var upload = await AddDocumentAsync(childId, PatientDocumentSource.Upload, null, otherUserId);
        var chatCopy = await AddDocumentAsync(childId, PatientDocumentSource.ConsultationChat, Guid.NewGuid(), otherUserId);

        var library = (await ListAsync(mother.Client, $"{MyDocuments}?dependentPatientId={childId}")).Items;
        Assert.Contains(library, d => d.Id == upload);
        Assert.Contains(library, d => d.Id == chatCopy);
        Assert.Equal(HttpStatusCode.OK, (await mother.Client.GetAsync($"{MyDocuments}/{upload}?dependentPatientId={childId}")).StatusCode);
    }

    [Fact]
    public async Task GuardianOfAnAdult_ReadsOnlyTheConsultationCopiesThatGuardianSaved()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var consent = await PatientRegistryTests.HealthConsentAsync(s);
        var guardian = await RegisterAppPatientAsync(s, new DateOnly(1960, 1, 9));
        var otherGuardian = await RegisterAppPatientAsync(s, new DateOnly(1962, 6, 11));
        var adult = await RegisterAppPatientAsync(s, new DateOnly(1993, 9, 14));
        foreach (var patient in new[] { guardian, otherGuardian, adult })
            Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
                PatientRegistryTests.NewPatient(consent, patient.DateOfBirth) with { NationalId = patient.NationalId }, Json)).StatusCode);
        foreach (var linkedGuardian in new[] { guardian, otherGuardian })
            Assert.Equal(HttpStatusCode.Created, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{linkedGuardian.PatientId}/dependents",
                new LinkDependentRequest(GuardianRelationship.LegalGuardian, DependentPatientId: adult.PatientId), Json)).StatusCode);

        var ownUpload = await AddDocumentAsync(adult.PatientId, PatientDocumentSource.Upload, null, adult.UserId);
        var ownChatCopy = await AddDocumentAsync(adult.PatientId, PatientDocumentSource.ConsultationChat, Guid.NewGuid(), adult.UserId);
        var guardianCopy = await AddDocumentAsync(adult.PatientId, PatientDocumentSource.ConsultationChat, Guid.NewGuid(), guardian.UserId);
        var otherGuardianCopy = await AddDocumentAsync(adult.PatientId, PatientDocumentSource.ConsultationChat, Guid.NewGuid(), otherGuardian.UserId);

        // Each guardian sees only the copies that guardian saved; the adult's own documents stay private
        var library = $"{MyDocuments}?dependentPatientId={adult.PatientId}";
        var seen = (await ListAsync(guardian.Client, library)).Items.Select(d => d.Id).ToList();
        Assert.Contains(guardianCopy, seen);
        Assert.DoesNotContain(ownUpload, seen);
        Assert.DoesNotContain(ownChatCopy, seen);
        Assert.DoesNotContain(otherGuardianCopy, seen);
        var otherSeen = (await ListAsync(otherGuardian.Client, library)).Items.Select(d => d.Id).ToList();
        Assert.Contains(otherGuardianCopy, otherSeen);
        Assert.DoesNotContain(guardianCopy, otherSeen);

        Assert.Equal(HttpStatusCode.OK, (await guardian.Client.GetAsync($"{MyDocuments}/{guardianCopy}?dependentPatientId={adult.PatientId}")).StatusCode);
        foreach (var hidden in new[] { ownUpload, ownChatCopy, otherGuardianCopy })
            await ScenarioHelper.AssertErrorAsync(await guardian.Client.GetAsync($"{MyDocuments}/{hidden}?dependentPatientId={adult.PatientId}"), HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");

        // The adult reads the whole own library
        var own = (await ListAsync(adult.Client, MyDocuments)).Items.Select(d => d.Id).ToList();
        Assert.Contains(ownUpload, own);
        Assert.Contains(ownChatCopy, own);
        Assert.Contains(guardianCopy, own);
        Assert.Contains(otherGuardianCopy, own);

        // An ended link reads nothing
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{guardian.PatientId}/dependents/{adult.PatientId}/end",
            new EndDependentLinkRequest("Guardianship ended"), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await guardian.Client.GetAsync(library), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        await ScenarioHelper.AssertErrorAsync(await guardian.Client.GetAsync($"{MyDocuments}/{guardianCopy}?dependentPatientId={adult.PatientId}"), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
    }

    private async Task<Guid> AddDocumentAsync(Guid patientId, PatientDocumentSource source, Guid? consultationId, Guid createdByUserId)
    {
        using var scope = _factory.Services.CreateScope();
        var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var fileId = Guid.NewGuid();
        core.StoredFiles.Add(StoredFile.CreatePendingUpload(
            fileId,
            new StoragePartition(StoragePartitionKind.Patient, patientId),
            new MediaScope(MediaScopeTypes.PatientDocuments, patientId),
            createdByUserId,
            MediaKind.Pdf,
            "record.pdf",
            "application/pdf",
            1024,
            null,
            $"quarantine/patients/{patientId:N}/{fileId:N}",
            DateTimeOffset.UtcNow.AddMinutes(10)));
        var documentId = Guid.NewGuid();
        core.PatientDocuments.Add(PatientDocument.Create(documentId, patientId, fileId, "Record", source, consultationId, createdByUserId));
        await core.SaveChangesAsync();
        return documentId;
    }

    private static async Task<PagedResult<PatientDocumentEndpoints.PatientDocumentResponse>> ListAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, raw);
        return JsonSerializer.Deserialize<PagedResult<PatientDocumentEndpoints.PatientDocumentResponse>>(raw, Json)!;
    }

    private sealed record AppPatient(Guid PatientId, Guid UserId, HttpClient Client, DateOnly DateOfBirth, string NationalId);

    private async Task<AppPatient> RegisterAppPatientAsync(ScenarioHelper s, DateOnly dob)
    {
        var nationalId = IdentityProtectionAndQueueDisplayTests.ValidNationalId(dob);
        var response = await s.Root.PostAsync("/api/v1/core/auth/register-patient", IdentityProtectionAndQueueDisplayTests.RegistrationPayload(nationalId, null, null, dob));
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, raw);
        var registration = JsonSerializer.Deserialize<AuthEndpoints.RegisterPatientResponse>(raw, Json)!;
        var client = TestAuthHelper.CreateAuthenticatedClient(_factory, registration.Token);
        await ScenarioHelper.AcceptAllPendingAsync(client);
        return new AppPatient(registration.PatientId, registration.UserId, client, dob, nationalId);
    }
}
