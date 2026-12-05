using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Pagination;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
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
    public async Task CreateHerb_AsClinicalStaff_Succeeds()
    {
        var rootClient = _factory.CreateClient();
        var consultantLogin = await TestAuthHelper.LoginAsync(rootClient, "pharmacist@erp.local", "Password123!");
        var consultantClient = TestAuthHelper.CreateAuthenticatedClient(_factory, consultantLogin.Token);

        var uniqueScientific = $"Mentha piperita {Guid.NewGuid():N}";
        var newHerbRequest = new HerbsEndpoints.CreateHerbRequest(
            ScientificName: uniqueScientific,
            ArabicCommonName: "نعناع فلفلي",
            EnglishCommonName: "Peppermint",
            ActiveIngredients: "[\"Menthol\", \"Menthone\"]",
            ContraindicationsJson: "[\"GERD\", \"Hiatal hernia\"]",
            StandardPreparationForms: "Infusion, Essential Oil",
            IsApprovedForPrescription: true);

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
        Assert.Equal("Dr. Sarah Ahmed, PharmD", seeded.FullName);
    }

    [Fact]
    public async Task UpdateConsultantProfile_And_VerifyToggle_Succeeds()
    {
        var rootClient = _factory.CreateClient();
        var consultantLogin = await TestAuthHelper.LoginAsync(rootClient, "pharmacist@erp.local", "Password123!");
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

        var verifyRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/consultants/{ConsultationsDbSeeder.DefaultConsultantProfileId}/verify",
            new ConsultantEndpoints.VerifyConsultantRequest(Approve: true),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, verifyRes.StatusCode);
        var verifiedProfile = await verifyRes.Content.ReadFromJsonAsync<ConsultantEndpoints.ConsultantResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(verifiedProfile);
        Assert.Equal("Approved", verifiedProfile.VerificationStatus);

        await consultantClient.PutAsJsonAsync(
            "/api/consultations/consultants/me/profile",
            new ConsultantEndpoints.UpsertConsultantProfileRequest(
                Specialization: ConsultationSpecialization.HerbalAndComplementaryMedicine,
                Bio: "Licensed clinical pharmacist specializing in herbal pharmacology, natural remedies, and drug-herb interactions.",
                ConsultationFee: 150.00m),
            TestAuthHelper.JsonOptions);
    }
}
