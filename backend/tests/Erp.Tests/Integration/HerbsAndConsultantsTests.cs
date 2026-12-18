using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class HerbsAndConsultantsTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public HerbsAndConsultantsTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetHerbs_AsAuthenticatedUser_ReturnsSeededHerbs()
    {
        var rootClient = _factory.CreateClient();
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local", "Password123!");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.Token);

        var response = await patientClient.GetAsync("/api/consultations/herbs?pageNumber=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PagedResult<HerbsEndpoints.HerbResponse>>(TestAuthHelper.JsonOptions);
        Assert.NotNull(result);
        Assert.True(result.TotalCount >= 5);
        Assert.Contains(result.Items, h => h.EnglishCommonName == "Ginger");
        Assert.Contains(result.Items, h => h.EnglishCommonName == "Chamomile");
    }

    [Fact]
    public async Task CreateHerb_IsConsultantStaffOnly_AndAudited()
    {
        var rootClient = _factory.CreateClient();
        var consultantLogin = await TestAuthHelper.LoginAsync(rootClient, "consultant@erp.local", "Password123!");
        var consultantClient = TestAuthHelper.CreateAuthenticatedClient(_factory, consultantLogin.Token);
        var doctorLogin = await TestAuthHelper.LoginAsync(rootClient, "doctor@erp.local", "Password123!");
        var doctorClient = TestAuthHelper.CreateAuthenticatedClient(_factory, doctorLogin.Token);
        var superAdminLogin = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local", "Password123!");
        var superAdminClient = TestAuthHelper.CreateAuthenticatedClient(_factory, superAdminLogin.Token);

        var uniqueScientific = $"Mentha piperita {Guid.NewGuid():N}";
        var newHerbRequest = new HerbsEndpoints.CreateHerbRequest(
            ScientificName: uniqueScientific,
            ArabicCommonName: "نعناع فلفلي",
            EnglishCommonName: "Peppermint",
            ActiveIngredients: "[\"Menthol\", \"Menthone\"]",
            ContraindicationsJson: "[\"GERD\", \"Hiatal hernia\"]",
            StandardPreparationForms: "Infusion, Essential Oil",
            IsApprovedForPrescription: true);

        // Only consultants and pharmacists add herbs; doctors and the platform admin cannot
        foreach (var clinician in new[] { superAdminClient, doctorClient })
        {
            var denied = await clinician.PostAsJsonAsync("/api/consultations/herbs", newHerbRequest, TestAuthHelper.JsonOptions);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }

        var response = await consultantClient.PostAsJsonAsync(
            "/api/consultations/herbs",
            newHerbRequest,
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var createdHerb = await response.Content.ReadFromJsonAsync<HerbsEndpoints.HerbResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(createdHerb);
        Assert.Equal(uniqueScientific, createdHerb.ScientificName);
        Assert.Equal("Peppermint", createdHerb.EnglishCommonName);
        Assert.True(createdHerb.IsApprovedForPrescription);

        var getByIdRes = await consultantClient.GetAsync($"/api/consultations/herbs/{createdHerb.Id}");
        Assert.Equal(HttpStatusCode.OK, getByIdRes.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<Erp.Modules.Core.Data.CoreDbContext>();
        Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == createdHerb.Id.ToString() && a.UserId == consultantLogin.UserId));
    }

    [Fact]
    public async Task GetApprovedAvailableConsultants_ReturnsSeededConsultant()
    {
        var rootClient = _factory.CreateClient();
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local", "Password123!");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.Token);

        var response = await patientClient.GetAsync("/api/consultations/consultants?pageNumber=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PagedResult<ConsultantEndpoints.ConsultantResponse>>(TestAuthHelper.JsonOptions);
        Assert.NotNull(result);
        Assert.True(result.TotalCount >= 1);
        var seeded = Assert.Single(result.Items, p => p.Id == ConsultationsDbSeeder.DefaultConsultantProfileId);
        Assert.Equal("Dr. Laila Farouk", seeded.FullName);
    }

    [Fact]
    public async Task UpdateConsultantProfile_And_AvailabilityToggle_Succeeds()
    {
        var rootClient = _factory.CreateClient();
        var consultantLogin = await TestAuthHelper.LoginAsync(rootClient, "consultant@erp.local", "Password123!");
        var consultantClient = TestAuthHelper.CreateAuthenticatedClient(_factory, consultantLogin.Token);

        var updateRequest = new ConsultantEndpoints.UpsertConsultantProfileRequest(
            Specialization: ConsultationSpecialization.HerbalAndComplementaryMedicine,
            Bio: "Updated bio for clinical phytotherapy consultations.",
            ConsultationFee: 175.00m);

        var updateRes = await consultantClient.PutAsJsonAsync(
            "/api/consultations/consultants/me/profile",
            updateRequest,
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
        var updatedProfile = await updateRes.Content.ReadFromJsonAsync<ConsultantEndpoints.ConsultantResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(updatedProfile);
        Assert.Equal("Updated bio for clinical phytotherapy consultations.", updatedProfile.Bio);
        Assert.Equal(175.00m, updatedProfile.ConsultationFee);

        var availRes = await consultantClient.PutAsJsonAsync(
            "/api/consultations/consultants/me/availability",
            new ConsultantEndpoints.UpdateAvailabilityRequest(IsAvailable: false),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, availRes.StatusCode);
        var availResult = await availRes.Content.ReadFromJsonAsync<ConsultantEndpoints.ConsultantAvailabilityResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(availResult);
        Assert.False(availResult.IsAvailableForRequests);

        var resetAvailRes = await consultantClient.PutAsJsonAsync(
            "/api/consultations/consultants/me/availability",
            new ConsultantEndpoints.UpdateAvailabilityRequest(IsAvailable: true),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, resetAvailRes.StatusCode);

        await consultantClient.PutAsJsonAsync(
            "/api/consultations/consultants/me/profile",
            new ConsultantEndpoints.UpsertConsultantProfileRequest(
                Specialization: ConsultationSpecialization.HerbalAndComplementaryMedicine,
                Bio: "Licensed clinical pharmacist specializing in herbal pharmacology, natural remedies, and drug-herb interactions.",
                ConsultationFee: 150.00m),
            TestAuthHelper.JsonOptions);
    }

    [Fact]
    public async Task VerifyConsultant_IsSuperAdminOnly_RequiresReason_AndIsAudited()
    {
        var rootClient = _factory.CreateClient();
        var saLogin = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local");
        var saClient = TestAuthHelper.CreateAuthenticatedClient(_factory, saLogin.AccessToken);
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local")).AccessToken);

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var consultantEmail = $"verify.consultant.{suffix}@erp.local";
        var provisionRes = await saClient.PostAsJsonAsync(
            "/api/admin/consultants",
            new AdminConsultantEndpoints.ProvisionConsultantRequest(
                consultantEmail,
                $"+2012{Random.Shared.Next(10000000, 99999999)}",
                "Password123!",
                $"Pending Consultant {suffix}",
                $"LIC-VER-{suffix}",
                ConsultationSpecialization.HerbalAndComplementaryMedicine,
                90m,
                AutoApprove: false,
                CommissionPercent: 10m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, provisionRes.StatusCode);
        var pending = (await provisionRes.Content.ReadFromJsonAsync<ConsultantEndpoints.ConsultantResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("PendingReview", pending.VerificationStatus);

        var consultantClient = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(rootClient, consultantEmail)).AccessToken);
        var verifyPath = $"/api/admin/consultants/{pending.Id}/verify";
        var request = new AdminConsultantEndpoints.VerifyConsultantRequest(Approve: true, Reason: "License checked against syndicate registry");

        foreach (var client in new[] { patientClient, consultantClient })
        {
            var forbidden = await client.PostAsJsonAsync(verifyPath, request, TestAuthHelper.JsonOptions);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            Assert.Equal("FORBIDDEN", (await forbidden.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions))?.Code);
        }

        var legacyRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/consultants/{pending.Id}/verify", request, TestAuthHelper.JsonOptions);
        Assert.True(legacyRes.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed);

        var missingReason = await saClient.PostAsJsonAsync(verifyPath, request with { Reason = " " }, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);
        Assert.Equal("VALIDATION_ERROR", (await missingReason.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions))?.Code);

        var approved = await saClient.PostAsJsonAsync(verifyPath, request, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var approvedProfile = (await approved.Content.ReadFromJsonAsync<ConsultantEndpoints.ConsultantResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("Approved", approvedProfile.VerificationStatus);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var audit = await coreDb.AuditLogs.AsNoTracking()
            .SingleAsync(a => a.EntityName == "ConsultantProfile" &&
                              a.EntityId == pending.Id.ToString() &&
                              a.ActionType == AuditActionType.VerifyConsultant);
        Assert.Equal(saLogin.UserId, audit.UserId);
        Assert.Equal("License checked against syndicate registry", audit.Reason);
    }
}
