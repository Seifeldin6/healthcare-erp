using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Erp.Modules.Consultations.Endpoints.ConsultationEndpoints;
using static Erp.Modules.Core.Endpoints.PatientRegistryEndpoints;

namespace Erp.Tests.Integration;

// Task 26b: a guardian requests, pays and attends a consultation for a dependent child; the child's weight goes with the
// request, the prescription lands on the child's record, and every open-link guardian is notified.
[Collection("IntegrationTests")]
public class DependentConsultationTests : IClassFixture<LegalTestWebApplicationFactory>
{
    private const string Consultations = "/api/v1/consultations";
    private const string ConsultationList = "/api/v1/consultations?pageNumber=1&pageSize=100";
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly LegalTestWebApplicationFactory _factory;

    public DependentConsultationTests(LegalTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Guardian_RequestsPaysAndAttends_ForAChild_AndOnlyTheActingGuardianTakesPart()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var consent = await PatientRegistryTests.HealthConsentAsync(s);
        var mother = await RegisterAppPatientAsync(s, new DateOnly(1987, 4, 4));
        var father = await RegisterAppPatientAsync(s, new DateOnly(1985, 6, 6));
        var stranger = await RegisterAppPatientAsync(s, new DateOnly(1991, 1, 1));
        foreach (var parent in new[] { mother, father })
            Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
                PatientRegistryTests.NewPatient(consent, parent.DateOfBirth) with { NationalId = parent.NationalId }, Json)).StatusCode);

        var firstName = "Yara" + Guid.NewGuid().ToString("N")[..4];
        var childDob = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-4).AddMonths(-3);
        var linked = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{mother.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.Parent, NewDependent: new NewDependentInput($"{firstName} Child", childDob, Gender.Female, consent)), Json);
        Assert.Equal(HttpStatusCode.Created, linked.StatusCode);
        var childId = (await linked.Content.ReadFromJsonAsync<DependentLinkResponse>(Json))!.DependentPatientId;
        Assert.Equal(HttpStatusCode.Created, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{father.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.Parent, DependentPatientId: childId), Json)).StatusCode);

        var consultant = await s.LoginAsync("consultant@erp.local");
        await ScenarioHelper.AcceptAllPendingAsync(consultant);
        var otherConsultant = await s.LoginAsync("pharmacist@erp.local");
        var superAdmin = await s.LoginAsync("superadmin@erp.local");

        var request = new CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Fever and cough for two days", true,
            DependentPatientId: childId, DependentWeightKg: 16.4m);

        // The weight is required with a dependent, must be plausible, and is never sent without one
        Assert.Equal(HttpStatusCode.BadRequest, (await mother.Client.PostAsJsonAsync(Consultations, request with { DependentWeightKg = null }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await mother.Client.PostAsJsonAsync(Consultations, request with { DependentWeightKg = 0.1m }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await mother.Client.PostAsJsonAsync(Consultations, request with { DependentWeightKg = 400m }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await mother.Client.PostAsJsonAsync(Consultations, request with { DependentPatientId = null }, Json)).StatusCode);

        // Only a guardian with an open link; the same answer for an unknown id and for the caller's own id
        await ScenarioHelper.AssertErrorAsync(await stranger.Client.PostAsJsonAsync(Consultations, request, Json), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        await ScenarioHelper.AssertErrorAsync(await mother.Client.PostAsJsonAsync(Consultations, request with { DependentPatientId = Guid.NewGuid() }, Json), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        await ScenarioHelper.AssertErrorAsync(await mother.Client.PostAsJsonAsync(Consultations, request with { DependentPatientId = mother.PatientId }, Json), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");

        var created = await mother.Client.PostAsJsonAsync(Consultations, request, Json);
        var raw = await created.Content.ReadAsStringAsync();
        Assert.True(created.StatusCode == HttpStatusCode.Created, raw);
        var consultation = JsonSerializer.Deserialize<ConsultationResponse>(raw, Json)!;
        Assert.Equal(childId, consultation.PatientId);
        Assert.True(consultation.IsForDependent);
        Assert.Equal(mother.PatientId, consultation.ActingGuardianPatientId);
        Assert.Equal(16.4m, consultation.DependentWeightKg);

        // The weight is on the child's record with the guardian and the time, and the app offers it next time
        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var child = await core.Patients.AsNoTracking().SingleAsync(p => p.Id == childId);
            Assert.Equal(16.4m, child.WeightKg);
            Assert.Equal(mother.UserId, child.WeightRecordedByUserId);
            Assert.NotNull(child.WeightRecordedAtUtc);
            Assert.True(await core.AuditLogs.AnyAsync(a => a.EntityId == childId.ToString() && a.ActionType == AuditActionType.RecordDependentWeight && a.UserId == mother.UserId));
            Assert.True(await core.AuditLogs.AnyAsync(a => a.EntityId == consultation.Id.ToString() && a.ActionType == AuditActionType.RequestConsultationForDependent));
        }

        var dependents = (await mother.Client.GetFromJsonAsync<List<MyDependentResponse>>("/api/v1/core/patients/me/dependents", Json))!;
        Assert.Equal(16.4m, Assert.Single(dependents, d => d.PatientId == childId).LastWeightKg);

        // The consultant sees the weight and the child's age before prescribing; SuperAdmin sees neither
        var forConsultant = (await consultant.GetFromJsonAsync<ConsultationDetailResponse>($"{Consultations}/{consultation.Id}", Json))!.Consultation;
        Assert.Equal(16.4m, forConsultant.DependentWeightKg);
        Assert.Equal(4, forConsultant.DependentAgeYears);
        Assert.Equal(51, forConsultant.DependentAgeMonths);
        Assert.Equal(childDob, forConsultant.DependentDateOfBirth);
        var forAdmin = (await superAdmin.GetFromJsonAsync<ConsultationDetailResponse>($"{Consultations}/{consultation.Id}", Json))!.Consultation;
        Assert.Null(forAdmin.DependentWeightKg);
        Assert.Null(forAdmin.DependentAgeYears);

        // The acting guardian reads and lists it; the other guardian, a stranger and another consultant cannot
        Assert.Equal(HttpStatusCode.OK, (await mother.Client.GetAsync($"{Consultations}/{consultation.Id}")).StatusCode);
        Assert.Contains((await mother.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<ConsultationResponse>>(ConsultationList, Json))!.Items, c => c.Id == consultation.Id);
        Assert.DoesNotContain((await father.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<ConsultationResponse>>(ConsultationList, Json))!.Items, c => c.Id == consultation.Id);
        foreach (var client in new[] { father.Client, stranger.Client, otherConsultant })
            await ScenarioHelper.AssertErrorAsync(await client.GetAsync($"{Consultations}/{consultation.Id}"), HttpStatusCode.Forbidden, "FORBIDDEN");

        // Fee change: only the acting guardian approves it and pays
        var accepted = await consultant.PostAsJsonAsync($"{Consultations}/{consultation.Id}/accept", new AcceptConsultationRequest(consultation.AgreedFeeAmount + 50), Json);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var fee = (await accepted.Content.ReadFromJsonAsync<ConsultationResponse>(Json))!.AgreedFeeAmount;
        await ScenarioHelper.AssertErrorAsync(await father.Client.PostAsync($"{Consultations}/{consultation.Id}/approve-fee", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(HttpStatusCode.OK, (await mother.Client.PostAsync($"{Consultations}/{consultation.Id}/approve-fee", null)).StatusCode);

        var checkout = new PaymentEndpoints.PaymentCheckoutRequest(consultation.Id, fee);
        foreach (var client in new[] { father.Client, stranger.Client })
            await ScenarioHelper.AssertErrorAsync(await client.PostAsJsonAsync("/api/v1/core/payments/checkout", checkout, Json), HttpStatusCode.Forbidden, "FORBIDDEN");
        var paid = await mother.Client.PostAsJsonAsync("/api/v1/core/payments/checkout", checkout, Json);
        Assert.True(paid.StatusCode == HttpStatusCode.OK, await paid.Content.ReadAsStringAsync());

        // Chat: the acting guardian and the consultant only
        Assert.Equal(HttpStatusCode.Created, (await mother.Client.PostAsJsonAsync($"{Consultations}/{consultation.Id}/messages", new SendChatMessageRequest("She still has a fever tonight."), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await consultant.PostAsJsonAsync($"{Consultations}/{consultation.Id}/messages", new SendChatMessageRequest("Please measure her temperature."), Json)).StatusCode);
        foreach (var client in new[] { father.Client, stranger.Client, otherConsultant, superAdmin })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"{Consultations}/{consultation.Id}/messages", new SendChatMessageRequest("Hello"), Json)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{Consultations}/{consultation.Id}/messages?pageNumber=1&pageSize=10")).StatusCode);
        }

        // Video: the guardian joins with an own token and display name, never as moderator; the other guardian is refused
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsync($"{Consultations}/{consultation.Id}/start-video", null)).StatusCode);
        var joined = await mother.Client.PostAsync($"{Consultations}/{consultation.Id}/join-video", null);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        Assert.False((await joined.Content.ReadFromJsonAsync<VideoJoinResponse>(Json))!.IsModerator);
        foreach (var client in new[] { father.Client, stranger.Client, otherConsultant, superAdmin })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"{Consultations}/{consultation.Id}/join-video", null)).StatusCode);

        // The prescription goes to the child's record
        var prescribed = await consultant.PostAsJsonAsync($"{Consultations}/{consultation.Id}/prescriptions", new IssuePrescriptionRequest(
            "Viral upper respiratory infection", [new CreatePrescriptionItemRequest("Medication", null, "Paracetamol syrup", "7.5 ml every 6 hours")]), Json);
        Assert.True(prescribed.StatusCode == HttpStatusCode.OK, await prescribed.Content.ReadAsStringAsync());
        Assert.Equal(childId, (await prescribed.Content.ReadFromJsonAsync<PrescriptionResponse>(Json))!.PatientId);
        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var summary = await core.PatientClinicalSummaries.AsNoTracking().SingleAsync(x => x.PatientId == childId);
            Assert.Contains("Paracetamol syrup", summary.ActiveMedicationsJson);
            var motherSummary = await core.PatientClinicalSummaries.AsNoTracking().SingleOrDefaultAsync(x => x.PatientId == mother.PatientId);
            Assert.DoesNotContain("Paracetamol syrup", motherSummary?.ActiveMedicationsJson ?? string.Empty);
        }

        // The consultant brief of the child carries the guardian-recorded weight and the age
        var brief = await consultant.GetAsync($"/api/v1/core/patients/{childId}/clinical-summary");
        var briefRaw = await brief.Content.ReadAsStringAsync();
        Assert.True(brief.StatusCode == HttpStatusCode.OK, briefRaw);
        var briefPatient = JsonSerializer.Deserialize<PatientEndpoints.PatientClinicalSummaryDetailResponse>(briefRaw, Json)!.Patient;
        Assert.Equal(16.4m, briefPatient.WeightKg);
        Assert.Equal(4, briefPatient.AgeYears);
        Assert.NotNull(briefPatient.WeightRecordedAtUtc);

        // Every open-link guardian is notified, naming the child by first name in the message only; a stranger is not
        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            foreach (var parent in new[] { mother, father })
            {
                foreach (var type in new[] { "CONSULTATION_FEE_CHANGED", "CONSULTATION_CONFIRMED" })
                {
                    var note = Assert.Single(await NotificationsAsync(core, parent.UserId, type, consultation.Id));
                    Assert.Contains(firstName, note.Message);
                    Assert.DoesNotContain(firstName, note.Title);
                    Assert.Contains(PatientNotificationFanOut.DependentMetadataKey, note.MetadataJson!);
                }
            }

            Assert.Empty(await NotificationsAsync(core, stranger.UserId, "CONSULTATION_CONFIRMED", consultation.Id));
        }

        // An adult's own consultation stays private even when the adult has a guardian link
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            PatientRegistryTests.NewPatient(consent, stranger.DateOfBirth) with { NationalId = stranger.NationalId }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{father.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.LegalGuardian, DependentPatientId: stranger.PatientId), Json)).StatusCode);
        var adultOwn = await stranger.Client.PostAsJsonAsync(Consultations, request with { DependentPatientId = null, DependentWeightKg = null }, Json);
        Assert.Equal(HttpStatusCode.Created, adultOwn.StatusCode);
        var adultConsultation = (await adultOwn.Content.ReadFromJsonAsync<ConsultationResponse>(Json))!;
        Assert.False(adultConsultation.IsForDependent);
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsJsonAsync($"{Consultations}/{adultConsultation.Id}/accept", new AcceptConsultationRequest(null), Json)).StatusCode);
        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.Single(await NotificationsAsync(core, stranger.UserId, "CONSULTATION_ACCEPTED", adultConsultation.Id));
            Assert.Empty(await NotificationsAsync(core, father.UserId, "CONSULTATION_ACCEPTED", adultConsultation.Id));
        }

        // Once the desk ends the mother's link she no longer reads or lists the consultation
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{mother.PatientId}/dependents/{childId}/end",
            new EndDependentLinkRequest("Custody order"), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await mother.Client.GetAsync($"{Consultations}/{consultation.Id}"), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.DoesNotContain((await mother.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<ConsultationResponse>>(ConsultationList, Json))!.Items, c => c.Id == consultation.Id);
        await ScenarioHelper.AssertErrorAsync(await mother.Client.PostAsJsonAsync(Consultations, request, Json), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
            var stored = await db.Consultations.AsNoTracking().SingleAsync(c => c.Id == consultation.Id);
            Assert.Equal(mother.UserId, stored.ActingGuardianUserId);
            Assert.Equal(16.4m, stored.DependentWeightKg);
        }
    }

    [Fact]
    public void DependentConsultation_PatientSide_IsTheActingGuardianOnly_NeverTheChildRecordItself()
    {
        var child = Guid.NewGuid();
        var guardian = Guid.NewGuid();
        var consultation = Consultation.Create(child, Guid.NewGuid(), null, 100m, "Rash", true, DateTimeOffset.UtcNow.AddHours(4));
        consultation.RequestedByGuardian(guardian, Guid.NewGuid(), 12m, DateTimeOffset.UtcNow);

        Assert.True(consultation.IsPatientSide(guardian));
        Assert.False(consultation.IsPatientSide(child));
        Assert.False(consultation.IsPatientSide(Guid.NewGuid()));
        Assert.False(consultation.IsPatientSide(null));

        var own = Consultation.Create(child, Guid.NewGuid(), null, 100m, "Rash", true, DateTimeOffset.UtcNow.AddHours(4));
        Assert.True(own.IsPatientSide(child));
        Assert.False(own.IsPatientSide(guardian));

        Assert.Equal("DEPENDENT_WEIGHT_INVALID", Assert.Throws<Erp.SharedKernel.Exceptions.DomainException>(() =>
            Consultation.Create(child, Guid.NewGuid(), null, 100m, "Rash", true, DateTimeOffset.UtcNow.AddHours(4))
                .RequestedByGuardian(guardian, Guid.NewGuid(), 0m, DateTimeOffset.UtcNow)).Code);
    }

    [Fact]
    public async Task ChildWeight_AcceptsAtMostTwoDecimals()
    {
        var s = new ScenarioHelper(_factory);
        var family = await FamilyAsync(s);
        var request = new CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Ear pain since this morning", true,
            DependentPatientId: family.ChildId, DependentWeightKg: 12.345m);

        await ScenarioHelper.AssertErrorAsync(await family.Mother.Client.PostAsJsonAsync(Consultations, request, Json), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var created = await family.Mother.Client.PostAsJsonAsync(Consultations, request with { DependentWeightKg = 12.35m }, Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(12.35m, (await created.Content.ReadFromJsonAsync<ConsultationResponse>(Json))!.DependentWeightKg);
    }

    [Fact]
    public async Task ChildConsultation_RejectedCancelledAndExpired_ReachEveryGuardian_WithTheFreeTextReasonOnlyForTheActingOne()
    {
        var s = new ScenarioHelper(_factory);
        var family = await FamilyAsync(s);
        var consultant = await s.LoginAsync("consultant@erp.local");
        await ScenarioHelper.AcceptAllPendingAsync(consultant);
        var request = new CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Rash on both arms", true,
            DependentPatientId: family.ChildId, DependentWeightKg: 18m);

        async Task<Guid> RequestAsync()
        {
            var created = await family.Mother.Client.PostAsJsonAsync(Consultations, request, Json);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            return (await created.Content.ReadFromJsonAsync<ConsultationResponse>(Json))!.Id;
        }

        var rejected = await RequestAsync();
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsJsonAsync($"{Consultations}/{rejected}/reject", new RejectConsultationRequest("Outside my specialty"), Json)).StatusCode);

        var cancelled = await RequestAsync();
        var reason = $"Grandmother took her to a clinic {Guid.NewGuid().ToString("N")[..6]}";
        Assert.Equal(HttpStatusCode.OK, (await family.Mother.Client.PostAsJsonAsync($"{Consultations}/{cancelled}/cancel", new CancelConsultationRequest(reason), Json)).StatusCode);

        var expired = await RequestAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
            await db.Consultations.Where(c => c.Id == expired)
                .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.ExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
            var cleanup = scope.ServiceProvider.GetServices<Microsoft.Extensions.Hosting.IHostedService>()
                .OfType<Erp.Modules.Consultations.Services.ExpiredSlotCleanupService>().Single();
            Assert.True(await cleanup.ExpireUnansweredRequestsAsync(CancellationToken.None) >= 1);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            foreach (var (type, id) in new[] { ("CONSULTATION_REJECTED", rejected), ("CONSULTATION_CANCELLED", cancelled), ("CONSULTATION_EXPIRED", expired) })
            {
                var mother = Assert.Single(await NotificationsAsync(core, family.Mother.UserId, type, id));
                var father = Assert.Single(await NotificationsAsync(core, family.Father.UserId, type, id));
                Assert.Contains(family.FirstName, mother.Message);
                Assert.Contains(family.FirstName, father.Message);
                Assert.Contains(PatientNotificationFanOut.DependentMetadataKey, father.MetadataJson!);
                Assert.DoesNotContain("Reason:", father.Message);
            }

            var motherCancel = Assert.Single(await NotificationsAsync(core, family.Mother.UserId, "CONSULTATION_CANCELLED", cancelled));
            var fatherCancel = Assert.Single(await NotificationsAsync(core, family.Father.UserId, "CONSULTATION_CANCELLED", cancelled));
            Assert.Contains(reason, motherCancel.Message);
            Assert.Contains(reason, motherCancel.MetadataJson!);
            Assert.DoesNotContain(reason, fatherCancel.Message);
            Assert.DoesNotContain(reason, fatherCancel.MetadataJson!);
            Assert.Contains("Reason:", Assert.Single(await NotificationsAsync(core, family.Mother.UserId, "CONSULTATION_EXPIRED", expired)).Message);
        }
    }

    private sealed record Family(AppPatient Mother, AppPatient Father, Guid ChildId, string FirstName);

    private async Task<Family> FamilyAsync(ScenarioHelper s)
    {
        var tenant = await s.ProvisionTenantAsync();
        var consent = await PatientRegistryTests.HealthConsentAsync(s);
        var mother = await RegisterAppPatientAsync(s, new DateOnly(1989, 3, 3));
        var father = await RegisterAppPatientAsync(s, new DateOnly(1986, 7, 7));
        foreach (var parent in new[] { mother, father })
            Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
                PatientRegistryTests.NewPatient(consent, parent.DateOfBirth) with { NationalId = parent.NationalId }, Json)).StatusCode);

        var firstName = "Lina" + Guid.NewGuid().ToString("N")[..4];
        var linked = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{mother.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.Parent, NewDependent: new NewDependentInput($"{firstName} Child",
                DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-6), Gender.Female, consent)), Json);
        Assert.Equal(HttpStatusCode.Created, linked.StatusCode);
        var childId = (await linked.Content.ReadFromJsonAsync<DependentLinkResponse>(Json))!.DependentPatientId;
        Assert.Equal(HttpStatusCode.Created, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{father.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.Parent, DependentPatientId: childId), Json)).StatusCode);
        return new Family(mother, father, childId, firstName);
    }

    private static async Task<List<Erp.Modules.Core.Entities.Notification>> NotificationsAsync(CoreDbContext db, Guid userId, string type, Guid consultationId)
        => (await db.Notifications.AsNoTracking().Where(n => n.RecipientUserId == userId && n.Type == type).ToListAsync())
            .Where(n => n.MetadataJson is not null && n.MetadataJson.Contains(consultationId.ToString()))
            .ToList();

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
