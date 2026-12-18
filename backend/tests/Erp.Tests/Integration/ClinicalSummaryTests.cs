using System.Net;
using System.Net.Http.Json;
using System.Text;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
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
public class ClinicalSummaryTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public ClinicalSummaryTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetMyClinicalSummary_AsAuthenticatedPatient_ReturnsProfileAndSummary()
    {
        var rootClient = _factory.CreateClient();
        var login = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local", "Password123!");

        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, login.Token);

        var response = await patientClient.GetAsync("/api/core/patients/me/clinical-summary");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(result);
        Assert.NotNull(result.Patient);
        Assert.NotNull(result.ClinicalSummary);
        Assert.Equal("29001011234567", result.Patient.NationalId);
        Assert.Equal("Male", result.Patient.Gender);
        Assert.Equal("APositive", result.Patient.BloodType);
        Assert.Contains("Penicillin", result.ClinicalSummary.AllergiesJson);
    }

    [Fact]
    public async Task UpdateMyClinicalSummary_WithValidJson_UpdatesSuccessfully()
    {
        var rootClient = _factory.CreateClient();
        var login = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local", "Password123!");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, login.Token);

        var updatedAllergies = "[\"Penicillin\", \"Pollen\", \"Latex\"]";
        var updatedConditions = "[\"Mild Hypertension\"]";
        var updatedMeds = "[\"Amlodipine 5mg\"]";
        var updatedSurgeries = "[\"Appendectomy (2018)\", \"Tonsillectomy (2005)\"]";

        var updateRequest = new PatientEndpoints.UpdateClinicalSummaryRequest(
            AllergiesJson: updatedAllergies,
            ChronicConditionsJson: updatedConditions,
            ActiveMedicationsJson: updatedMeds,
            MajorSurgeriesJson: updatedSurgeries);

        var response = await patientClient.PutAsJsonAsync(
            "/api/core/patients/me/clinical-summary",
            updateRequest,
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var summary = await response.Content.ReadFromJsonAsync<PatientEndpoints.PatientClinicalSummaryResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(summary);
        Assert.Equal(updatedAllergies, summary.AllergiesJson);
        Assert.Equal(updatedConditions, summary.ChronicConditionsJson);
        Assert.Equal(updatedMeds, summary.ActiveMedicationsJson);
        Assert.Equal(updatedSurgeries, summary.MajorSurgeriesJson);
    }

    [Theory]
    [InlineData("not a valid json", "[]", "[]", "[]")]
    [InlineData("[]", "{invalid json conditions", "[]", "[]")]
    [InlineData("[]", "[]", "{bad meds", "[]")]
    [InlineData("[]", "[]", "[]", "invalid surgery [}")]
    public async Task UpdateMyClinicalSummary_WithInvalidJson_FailsGuardCheck_ReturnsBadRequest(
        string allergies, string conditions, string meds, string surgeries)
    {
        var rootClient = _factory.CreateClient();
        var login = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local", "Password123!");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, login.Token);

        var updateRequest = new PatientEndpoints.UpdateClinicalSummaryRequest(
            AllergiesJson: allergies,
            ChronicConditionsJson: conditions,
            ActiveMedicationsJson: meds,
            MajorSurgeriesJson: surgeries);

        var response = await patientClient.PutAsJsonAsync(
            "/api/core/patients/me/clinical-summary",
            updateRequest,
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(error);
        Assert.Equal("The submitted data format is invalid.", error.Message);
    }

    [Fact]
    public async Task GetPatientClinicalSummary_ConsultantNeedsConsentedConsultation_AndAccessIsAudited()
    {
        var rootClient = _factory.CreateClient();
        var consultantLogin = await TestAuthHelper.LoginAsync(rootClient, "consultant@erp.local", "Password123!");
        var consultantClient = TestAuthHelper.CreateAuthenticatedClient(_factory, consultantLogin.AccessToken);
        var pharmacistClient = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(rootClient, "pharmacist@erp.local")).AccessToken);

        var (consentingPatientId, consentingPatientClient) = await RegisterPatientAsync(rootClient);
        var (refusingPatientId, refusingPatientClient) = await RegisterPatientAsync(rootClient);
        var (unrelatedPatientId, _) = await RegisterPatientAsync(rootClient);

        await CreateConsultationAsync(consentingPatientClient, consent: true);
        await CreateConsultationAsync(refusingPatientClient, consent: false);

        var allowed = await consultantClient.GetAsync($"/api/core/patients/{consentingPatientId}/clinical-summary");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        var detail = await allowed.Content.ReadFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(detail);
        Assert.Equal(consentingPatientId, detail.ClinicalSummary.PatientId);

        foreach (var patientId in new[] { refusingPatientId, unrelatedPatientId })
            await AssertForbiddenAsync(await consultantClient.GetAsync($"/api/core/patients/{patientId}/clinical-summary"));

        // Pharmacist without any consultation with the patient
        await AssertForbiddenAsync(await pharmacistClient.GetAsync($"/api/core/patients/{consentingPatientId}/clinical-summary"));

        // Roles outside the policy
        foreach (var email in new[] { "superadmin@erp.local", "admin@erp.local", "reception@erp.local" })
        {
            var client = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(rootClient, email)).AccessToken);
            await AssertForbiddenAsync(await client.GetAsync($"/api/core/patients/{consentingPatientId}/clinical-summary"));
        }

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var audits = await coreDb.AuditLogs.AsNoTracking()
            .Where(a => a.UserId == consultantLogin.UserId && a.ActionType == AuditActionType.AccessClinicalSummary)
            .Select(a => a.NewValuesJson)
            .ToListAsync();
        Assert.Single(audits, json => json != null && json.Contains(consentingPatientId.ToString()));
        Assert.DoesNotContain(audits, json => json != null && (json.Contains(refusingPatientId.ToString()) || json.Contains(unrelatedPatientId.ToString())));
    }

    [Fact]
    public async Task ConsultationChat_IsNotReadableBySuperAdmin()
    {
        var rootClient = _factory.CreateClient();
        var (_, patientClient) = await RegisterPatientAsync(rootClient);
        var consultation = await CreateConsultationAsync(patientClient, consent: true);

        var saClient = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local")).AccessToken);
        await AssertForbiddenAsync(await saClient.GetAsync($"/api/consultations/{consultation.Id}/messages?pageNumber=1&pageSize=20"));
        await AssertForbiddenAsync(await saClient.GetAsync($"/api/consultations/{consultation.Id}/attachments/{Guid.NewGuid()}"));
        await AssertForbiddenAsync(await saClient.GetAsync($"/api/consultations/{consultation.Id}/attachments"));
        await AssertForbiddenAsync(await saClient.GetAsync($"/api/consultations/{consultation.Id}/messages/history"));
    }

    [Fact]
    public async Task ConsultantSummaryAccess_EndsThirtyDaysAfterTheConsultationEnds()
    {
        var rootClient = _factory.CreateClient();
        var consultantClient = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(rootClient, "consultant@erp.local")).AccessToken);
        var (patientId, patientClient) = await RegisterPatientAsync(rootClient);
        var consultation = await CreateConsultationAsync(patientClient, consent: true);
        var summaryPath = $"/api/core/patients/{patientId}/clinical-summary";

        var cancelRes = await patientClient.PostAsJsonAsync(
            $"/api/consultations/{consultation.Id}/cancel",
            new ConsultationEndpoints.CancelConsultationRequest("No longer needed"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);

        // Still inside the window right after cancellation
        Assert.Equal(HttpStatusCode.OK, (await consultantClient.GetAsync(summaryPath)).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var consultDb = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
            await consultDb.Consultations
                .Where(c => c.Id == consultation.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.CancelledAtUtc, (DateTimeOffset?)DateTimeOffset.UtcNow.AddDays(-31)));
        }

        await AssertForbiddenAsync(await consultantClient.GetAsync(summaryPath));
    }

    [Fact]
    public async Task SuperAdmin_ReceivesNoConsultationClinicalFields()
    {
        var rootClient = _factory.CreateClient();
        var (_, patientClient) = await RegisterPatientAsync(rootClient);
        var consultation = await CreateConsultationAsync(patientClient, consent: true);
        var saClient = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local")).AccessToken);

        var detail = await saClient.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>(
            $"/api/consultations/{consultation.Id}", TestAuthHelper.JsonOptions);
        Assert.NotNull(detail);
        Assert.Equal(consultation.Id, detail.Consultation.Id);
        Assert.Null(detail.Consultation.ChiefComplaintAndSymptoms);
        Assert.Null(detail.Prescription);

        var list = await saClient.GetFromJsonAsync<PagedResult<ConsultationEndpoints.ConsultationResponse>>(
            "/api/consultations?pageNumber=1&pageSize=100", TestAuthHelper.JsonOptions);
        Assert.NotNull(list);
        Assert.All(list.Items, item =>
        {
            Assert.Null(item.ChiefComplaintAndSymptoms);
            Assert.Null(item.RejectionReason);
            Assert.Null(item.CancellationReason);
        });

        var patientView = await patientClient.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>(
            $"/api/consultations/{consultation.Id}", TestAuthHelper.JsonOptions);
        Assert.Equal("Recurring headaches for two weeks", patientView!.Consultation.ChiefComplaintAndSymptoms);
    }

    private static async Task AssertForbiddenAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal("FORBIDDEN", error?.Code);
    }

    private static async Task<ConsultationEndpoints.ConsultationResponse> CreateConsultationAsync(HttpClient patientClient, bool consent)
    {
        var res = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(
                ConsultationsDbSeeder.DefaultConsultantProfileId,
                "Recurring headaches for two weeks",
                consent),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions))!;
    }

    private async Task<(Guid PatientId, HttpClient Client)> RegisterPatientAsync(HttpClient rootClient)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var payload = $$"""
        {
          "email": "summary.patient.{{suffix}}@erp.local",
          "phoneNumber": "+2015{{Random.Shared.Next(10000000, 99999999)}}",
          "password": "Password123!",
          "fullName": "Summary Patient {{suffix}}",
          "nationalId": "29{{Random.Shared.NextInt64(100000000000, 999999999999)}}",
          "dateOfBirth": "1988-07-21",
          "gender": "Male",
          "bloodType": "BPositive",
          "weightKg": 80.0,
          "heightCm": 180.0
        }
        """;

        var res = await rootClient.PostAsync("/api/core/auth/register-patient", new StringContent(payload, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        var reg = (await res.Content.ReadFromJsonAsync<AuthEndpoints.RegisterPatientResponse>(TestAuthHelper.JsonOptions))!;
        return (reg.PatientId, TestAuthHelper.CreateAuthenticatedClient(_factory, reg.Token));
    }
}
