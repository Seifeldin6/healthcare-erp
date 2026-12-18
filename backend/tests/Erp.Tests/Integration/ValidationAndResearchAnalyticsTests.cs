using System.Net;
using System.Net.Http.Json;
using System.Text;
using Erp.Modules.Core.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class ValidationAndResearchAnalyticsTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public ValidationAndResearchAnalyticsTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task RegisterPatient_InvalidFields_Returns400_WithEveryFieldError()
    {
        var client = _factory.CreateClient();
        var payload = PatientPayload(
            email: "not-an-email",
            password: "short",
            dateOfBirth: DateTime.UtcNow.AddYears(1).ToString("yyyy-MM-dd"),
            weightKg: -4m);

        var response = await client.PostAsync("/api/core/auth/register-patient", Json(payload));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(error);
        Assert.Equal("VALIDATION_ERROR", error.Code);
        Assert.NotNull(error.Errors);
        foreach (var field in new[] { "email", "password", "dateOfBirth", "weightKg" })
            Assert.True(error.Errors.ContainsKey(field), $"Missing validation error for {field}.");
        Assert.False(error.Errors.ContainsKey("fullName"));
    }

    [Fact]
    public async Task RegisterPatient_PasswordWithoutDigit_IsRejected_AndValidPayloadSucceeds()
    {
        var client = _factory.CreateClient();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var weak = await client.PostAsync("/api/core/auth/register-patient", Json(PatientPayload($"weak.{suffix}@erp.local", "OnlyLetters!")));
        await ScenarioHelper.AssertErrorAsync(weak, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        var ok = await client.PostAsync("/api/core/auth/register-patient", Json(PatientPayload($"strong.{suffix}@erp.local", "Password123!")));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task Email_IsUniqueIgnoringCase_AndLoginAcceptsAnyCase()
    {
        var client = _factory.CreateClient();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"Case.Patient.{suffix}@ERP.local";

        var first = await client.PostAsync("/api/core/auth/register-patient", Json(PatientPayload(email, "Password123!")));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var duplicate = await client.PostAsync("/api/core/auth/register-patient", Json(PatientPayload(email.ToLowerInvariant(), "Password123!")));
        await ScenarioHelper.AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "EMAIL_ALREADY_EXISTS");

        var login = await TestAuthHelper.LoginAsync(client, $"  {email.ToUpperInvariant()} ", "Password123!");
        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var stored = await coreDb.Users.AsNoTracking().SingleAsync(u => u.NormalizedEmail == email.ToLowerInvariant());
        Assert.Equal(email, stored.Email);
    }

    [Fact]
    public async Task Validation_RunsAfterAuthorization()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var invalidSlots = new { hospitalCenterId = Guid.Empty, doctorName = "" };

        var anonymous = await _factory.CreateClient().PostAsJsonAsync("/api/hospital-bookings/schedules/slots", invalidSlots, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var wrongRole = await patient.Client.PostAsJsonAsync("/api/hospital-bookings/schedules/slots", invalidSlots, TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(wrongRole, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task ResearchAnalytics_RequiresBoundedDateRange()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var client = tenant.TenantAdmin.Client;
        var now = DateTimeOffset.UtcNow;

        await ScenarioHelper.AssertErrorAsync(await client.GetAsync("/api/hospital-bookings/analytics/research"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");
        await ScenarioHelper.AssertErrorAsync(await client.GetAsync($"/api/hospital-bookings/analytics/research?{Range(now, now.AddDays(-1))}"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");
        await ScenarioHelper.AssertErrorAsync(await client.GetAsync($"/api/hospital-bookings/analytics/research?{Range(now, now.AddDays(400))}"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/hospital-bookings/analytics/research?{Range(now, now.AddDays(366))}")).StatusCode);
    }

    [Fact]
    public async Task ResearchAnalytics_AreTenantScoped_DeIdentified_AndGroupDiagnosesByIcd10()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var otherTenant = await s.ProvisionTenantAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 5);

        for (var i = 0; i < slots.Count; i++)
        {
            var patient = await s.RegisterPatientAsync();
            var walkIn = await tenant.Reception.Client.PostAsJsonAsync(
                "/api/hospital-bookings/bookings/walk-in",
                new CreateWalkInBookingRequest(patient.PatientId, BookingPaymentMethod.Cash, slots[i].Id),
                TestAuthHelper.JsonOptions);
            Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);
            var booking = (await walkIn.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;

            if (i == 0)
            {
                var badCode = await CompleteVisit(tenant.Doctor.Client, booking.Id, "XYZ");
                await ScenarioHelper.AssertErrorAsync(badCode, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
            }

            var visit = await CompleteVisit(tenant.Doctor.Client, booking.Id, i % 2 == 0 ? "j20.9" : "J20.9");
            Assert.Equal(HttpStatusCode.OK, visit.StatusCode);
            Assert.Equal("J20.9", (await visit.Content.ReadFromJsonAsync<ClinicalVisitResponse>(TestAuthHelper.JsonOptions))!.DiagnosisCode);
        }

        var path = $"/api/hospital-bookings/analytics/research?{ScenarioHelper.ResearchRange(slots[0].StartAtUtc)}";

        // The center, specialty and booking type filters were removed (task 15b) and are refused, never silently ignored
        foreach (var removed in new[] { $"hospitalCenterId={tenant.CenterId}", "specialty=General", "bookingType=WalkIn" })
            await ScenarioHelper.AssertErrorAsync(await tenant.Doctor.Client.GetAsync($"{path}&{removed}"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        var doctorRaw = await tenant.Doctor.Client.GetStringAsync(path);
        Assert.DoesNotContain("Bronchitis free text", doctorRaw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("revenue", doctorRaw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("paid", doctorRaw, StringComparison.OrdinalIgnoreCase);
        var doctorView = System.Text.Json.JsonSerializer.Deserialize<ResearchAnalyticsResponse>(doctorRaw, TestAuthHelper.JsonOptions)!;
        Assert.Equal(5, doctorView.TotalBookings);
        Assert.Equal(5, doctorView.WalkInBookingsCount);
        Assert.Equal(5, doctorView.CompletedVisitsCount);
        Assert.Null(doctorView.OnlineBookingsCount);
        Assert.Null(doctorView.CancelledCount);
        var diagnosis = Assert.Single(doctorView.ByDiagnosis);
        Assert.Equal("J20.9", diagnosis.DiagnosisCode);
        Assert.Equal(5, diagnosis.Count);
        var specialty = Assert.Single(doctorView.BySpecialty);
        Assert.Equal(5, specialty.BookingsCount);
        Assert.Null(specialty.OnlineCount);

        var adminView = await tenant.TenantAdmin.Client.GetFromJsonAsync<ResearchAnalyticsResponse>(path, TestAuthHelper.JsonOptions);
        Assert.Equal(5, adminView!.TotalBookings);
        Assert.Empty(adminView.ByDiagnosis);

        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        var platformView = await superAdmin.GetFromJsonAsync<ResearchAnalyticsResponse>(path, TestAuthHelper.JsonOptions);
        // The platform view covers every tenant, so other tests' bookings on the same days may add to it
        Assert.True(platformView!.TotalBookings >= 5);

        foreach (var outsider in new[] { otherTenant.TenantAdmin.Client, otherTenant.Doctor.Client })
        {
            var view = await outsider.GetFromJsonAsync<ResearchAnalyticsResponse>(path, TestAuthHelper.JsonOptions);
            Assert.Null(view!.TotalBookings);
            Assert.Empty(view.BySpecialty);
            Assert.Empty(view.ByDiagnosis);
        }

        var patientCaller = await s.RegisterPatientAsync();
        await ScenarioHelper.AssertErrorAsync(await patientCaller.Client.GetAsync(path), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    private static Task<HttpResponseMessage> CompleteVisit(HttpClient doctor, Guid bookingId, string diagnosisCode)
        => doctor.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{bookingId}/visit",
            new CompleteVisitRequest("Bronchitis free text", DiagnosisCode: diagnosisCode),
            TestAuthHelper.JsonOptions);

    private static string Range(DateTimeOffset from, DateTimeOffset to)
        => $"from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";

    private static StringContent Json(string payload) => new(payload, Encoding.UTF8, "application/json");

    private static string PatientPayload(string email, string password, string dateOfBirth = "1990-03-15", decimal weightKg = 70m)
        => $$"""
        {
          "email": "{{email}}",
          "phoneNumber": "{{ScenarioHelper.RandomPhone()}}",
          "password": "{{password}}",
          "fullName": "Validation Patient",
          "nationalId": "28{{Random.Shared.NextInt64(100000000000, 999999999999)}}",
          "dateOfBirth": "{{dateOfBirth}}",
          "gender": "Female",
          "bloodType": "APositive",
          "weightKg": {{weightKg}},
          "heightCm": 165.0
        }
        """;
}
