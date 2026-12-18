using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Core.Media.Storage;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Endpoints;
using Erp.Modules.Inpatient.Entities;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

// Task 26: final review privacy findings L-01 to L-04 and M-05 (M-01, M-03 and M-04 are covered next to their
// existing tests in InpatientCoreTests and ReportingEngineTests).
[Collection("IntegrationTests")]
public class PrivacyReviewFindingsTests
{
    private const string WithInpatient = "[\"HospitalBookings\",\"Inpatient\"]";
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly ErpTestWebApplicationFactory _factory;

    public PrivacyReviewFindingsTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task DischargeClassification_IsClinicalOnly_AndTheSummaryWindowAppliesToDoctorsToo()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var patient = await s.RegisterPatientAsync(tenant.TenantId);
        var admission = await AdmitAsync(tenant, patient.PatientId);

        var order = new OrderDischargeRequest(DischargeType.Routine, new DischargeSummaryRequest("J18.9", "Pneumonia treated; stable."));
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge-order", order, Json)).StatusCode);

        // L-02: the desk cannot turn the ordered discharge into AMA, and a doctor outside the care team cannot record a death.
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge",
            new DischargePatientRequest(DischargeType: DischargeType.AgainstMedicalAdvice), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge",
            new DischargePatientRequest(DischargeType: DischargeType.AgainstMedicalAdvice), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge",
            new DischargePatientRequest(DischargeType: DischargeType.Death), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge", new DischargePatientRequest(), Json)).StatusCode);

        // L-01: inside the window the care-team doctor and the nurses read the summary; another doctor never does.
        var summaryUrl = $"/api/v1/inpatient/admissions/{admission.Id}/discharge-summary";
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.GetAsync(summaryUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Nurse.Client.GetAsync(summaryUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.GetAsync(summaryUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.GetAsync(summaryUrl)).StatusCode);

        // After the window the care-team doctor is refused as well (before task 26 the window applied to nurses only).
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InpatientDbContext>();
            var longAgo = DateTimeOffset.UtcNow.AddDays(-60);
            await db.Admissions.Where(a => a.Id == admission.Id).ExecuteUpdateAsync(x => x.SetProperty(a => a.DischargedAtUtc, longAgo));
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Doctor.Client.GetAsync(summaryUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Nurse.Client.GetAsync(summaryUrl)).StatusCode);
    }

    [Fact]
    public async Task RejectedConsultation_BriefWindow_RunsFromTheRejection_NotFromLaterWrites()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var created = await patient.Client.PostAsJsonAsync("/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Persistent cough", true), Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var consultation = (await created.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(Json))!;

        async Task<bool> HasBriefAsync()
        {
            using var scope = _factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IConsultationConsentReader>()
                .HasClinicalSummaryConsentAsync(patient.PatientId, ConsultationsDbSeeder.DefaultConsultantUserId);
        }

        async Task SetRejectedAsync(DateTimeOffset rejectedAt)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
            await db.Consultations.Where(c => c.Id == consultation.Id).ExecuteUpdateAsync(x => x
                .SetProperty(c => c.Status, ConsultationStatus.Rejected)
                .SetProperty(c => c.RejectedAtUtc, rejectedAt)
                .SetProperty(c => c.UpdatedAt, DateTimeOffset.UtcNow));
        }

        await SetRejectedAsync(DateTimeOffset.UtcNow.AddDays(-5));
        Assert.True(await HasBriefAsync());

        // Rejected 40 days ago but touched today: the brief is closed.
        await SetRejectedAsync(DateTimeOffset.UtcNow.AddDays(-40));
        Assert.False(await HasBriefAsync());
    }

    [Fact]
    public async Task ConfirmedBookingThatNeverTookPlace_GrantsHistoryOnlyUntilShortlyAfterItsSlot()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slot = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1))[0];
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slot.Id);

        async Task<bool> DoctorHasRelationshipAfterEndAsync(TimeSpan sinceEnd)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            var end = DateTimeOffset.UtcNow - sinceEnd;
            await db.Bookings.Where(b => b.Id == booking.Id).ExecuteUpdateAsync(x => x
                .SetProperty(b => b.ScheduledStartUtc, end.AddMinutes(-30))
                .SetProperty(b => b.ScheduledEndUtc, end));
            return await scope.ServiceProvider.GetRequiredService<IHospitalCareRelationshipReader>()
                .HasActiveCareRelationshipAsync(patient.PatientId, tenant.Doctor.UserId, Roles.Doctor, tenant.TenantId);
        }

        Assert.True(await DoctorHasRelationshipAfterEndAsync(TimeSpan.FromHours(2)));
        Assert.False(await DoctorHasRelationshipAfterEndAsync(TimeSpan.FromDays(3)));
    }

    [Fact]
    public async Task UploadLinks_SignTheDeclaredSize()
    {
        using var storage = new S3FileStorageService(new S3StorageOptions
        {
            ServiceUrl = "http://storage.invalid:8333",
            AccessKey = "test-access",
            SecretKey = "test-secret-key-for-signing-only"
        });

        var link = await storage.CreateUploadUrlAsync("quarantine/t/file.bin", "image/png", 2048, TimeSpan.FromMinutes(15));
        var signedHeaders = Uri.UnescapeDataString(link.Url.Split("X-Amz-SignedHeaders=")[1].Split('&')[0]);
        Assert.Contains("content-length", signedHeaders.Split(';'));
    }

    private static async Task<AdmissionResponse> AdmitAsync(TenantScenario tenant, Guid patientId)
    {
        var admin = tenant.TenantAdmin.Client;
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var roomType = (await (await admin.PostAsJsonAsync("/api/v1/inpatient/room-types", new CreateRoomTypeRequest($"T{suffix}", "Ward bed"), Json)).Content.ReadFromJsonAsync<RoomTypeResponse>(Json))!;
        var ward = (await (await admin.PostAsJsonAsync("/api/v1/inpatient/wards", new CreateWardRequest(tenant.CenterId, $"W{suffix}", "Medical ward", WardType.Medical, GenderPolicy.Mixed), Json)).Content.ReadFromJsonAsync<WardResponse>(Json))!;
        var room = (await (await admin.PostAsJsonAsync($"/api/v1/inpatient/wards/{ward.Id}/rooms", new CreateRoomRequest("R1", roomType.Id), Json)).Content.ReadFromJsonAsync<RoomResponse>(Json))!;
        var bed = (await (await admin.PostAsJsonAsync($"/api/v1/inpatient/rooms/{room.Id}/beds", new CreateBedRequest("B1"), Json)).Content.ReadFromJsonAsync<BedResponse>(Json))!;

        var response = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            new AdmitPatientRequest(bed.Id, PatientId: patientId, AttendingDoctorUserId: tenant.Doctor.UserId, AdmissionType: AdmissionType.Emergency), Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return JsonSerializer.Deserialize<AdmissionResponse>(raw, Json)!;
    }
}
