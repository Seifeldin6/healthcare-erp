using System.Net;
using System.Net.Http.Json;
using System.Text;
using Erp.Api;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Helpers;

public sealed record StaffMember(Guid UserId, HttpClient Client);

public sealed record TenantScenario(
    Guid TenantId,
    Guid CenterId,
    Guid DepartmentId,
    StaffMember TenantAdmin,
    StaffMember Reception,
    StaffMember Nurse,
    StaffMember Doctor,
    StaffMember SecondDoctor);

public sealed record PatientScenario(Guid PatientId, Guid UserId, HttpClient Client);

// Builds isolated tenants, staff and patients through the public API so each test owns the data it asserts on.
public sealed class ScenarioHelper
{
    private readonly WebApplicationFactory<Program> _factory;

    public ScenarioHelper(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
        Root = factory.CreateClient();
    }

    public HttpClient Root { get; }

    public IServiceProvider Services => _factory.Services;

    public static (SpyPaymentGateway Spy, WebApplicationFactory<Program> Factory) CreateSpyFactory(WebApplicationFactory<Program> baseFactory)
    {
        var spy = new SpyPaymentGateway();
        var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IPaymentGateway>(spy)));
        return (spy, factory);
    }

    public async Task<HttpClient> LoginAsync(string email)
        => TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(Root, email)).AccessToken);

    public async Task<TenantScenario> ProvisionTenantAsync(string? enabledModulesJson = null)
    {
        var sa = await LoginAsync("superadmin@erp.local");
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var taEmail = $"b3.admin.{suffix}@erp.local";

        var tenantRes = await sa.PostAsJsonAsync(
            "/api/admin/tenants",
            new AdminEndpoints.CreateTenantRequest(
                Name: $"Batch3 Hospital {suffix}",
                TenantType: TenantType.Hospital,
                SubscriptionPlan: SubscriptionPlan.Enterprise,
                AdminEmail: taEmail,
                AdminPhoneNumber: RandomPhone(),
                AdminPassword: "Password123!",
                AdminFullName: $"Batch3 Admin {suffix}",
                SubscriptionStatus: SubscriptionStatus.Active,
                SubscriptionExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(30),
                EnabledModulesJson: enabledModulesJson),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, tenantRes.StatusCode);
        var provisioned = (await tenantRes.Content.ReadFromJsonAsync<AdminEndpoints.TenantProvisionedResponse>(TestAuthHelper.JsonOptions))!;
        var tenantId = provisioned.Tenant.Id;

        var tenantAdmin = new StaffMember(provisioned.AdminUser.Id, await LoginAsync(taEmail));
        await AcceptAllPendingAsync(tenantAdmin.Client);
        var reception = await CreateStaffAsync(sa, tenantId, UserRole.Reception, "rec");
        var nurse = await CreateStaffAsync(sa, tenantId, UserRole.Nurse, "nurse");
        var doctor = await CreateStaffAsync(sa, tenantId, UserRole.Doctor, "doc");
        var secondDoctor = await CreateStaffAsync(sa, tenantId, UserRole.Doctor, "doc2");

        Guid centerId;
        using (var scope = _factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            centerId = await hospitalDb.HospitalCenters.AsNoTracking()
                .Where(h => h.TenantId == tenantId && !h.IsDeleted)
                .Select(h => h.Id)
                .SingleAsync();
        }

        var deptRes = await tenantAdmin.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/hospitals/{centerId}/departments",
            new CreateDepartmentRequest("Internal Medicine", "InternalMedicine", "Room 3"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, deptRes.StatusCode);
        var department = (await deptRes.Content.ReadFromJsonAsync<DepartmentResponse>(TestAuthHelper.JsonOptions))!;

        return new TenantScenario(tenantId, centerId, department.Id, tenantAdmin, reception, nurse, doctor, secondDoctor);
    }

    public async Task<StaffMember> CreateStaffAsync(HttpClient superAdmin, Guid tenantId, UserRole role, string label)
    {
        var email = $"b3.{label}.{Guid.NewGuid().ToString("N")[..10]}@erp.local";
        var res = await superAdmin.PostAsJsonAsync(
            "/api/admin/users",
            new AdminEndpoints.CreateStaffUserRequest(tenantId, email, RandomPhone(), "Password123!", $"Batch3 {role} {label}", role),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var user = (await res.Content.ReadFromJsonAsync<AdminEndpoints.AdminUserResponse>(TestAuthHelper.JsonOptions))!;
        return new StaffMember(user.Id, await LoginAsync(email));
    }

    public async Task<PatientScenario> RegisterPatientAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var payload = $$"""
        {
          "email": "b3.patient.{{suffix}}@erp.local",
          "phoneNumber": "{{RandomPhone()}}",
          "password": "Password123!",
          "fullName": "Batch3 Patient {{suffix}}",
          "nationalId": "29{{Random.Shared.NextInt64(100000000000, 999999999999)}}",
          "dateOfBirth": "1988-06-20",
          "gender": "Male",
          "bloodType": "BPositive",
          "weightKg": 78.0,
          "heightCm": 176.0
        }
        """;

        var res = await Root.PostAsync("/api/core/auth/register-patient", new StringContent(payload, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        var reg = (await res.Content.ReadFromJsonAsync<AuthEndpoints.RegisterPatientResponse>(TestAuthHelper.JsonOptions))!;
        return new PatientScenario(reg.PatientId, reg.UserId, TestAuthHelper.CreateAuthenticatedClient(_factory, reg.Token));
    }

    // An app patient who also has a file at the tenant (as after an earlier visit there): the relationship a tenant needs
    // before it may admit the patient or request an admission (task 26, M-01).
    public async Task<PatientScenario> RegisterPatientAsync(Guid fileAtTenantId)
    {
        var patient = await RegisterPatientAsync();
        await OpenFileAsync(fileAtTenantId, patient.PatientId);
        return patient;
    }

    public async Task OpenFileAsync(Guid tenantId, Guid patientId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync();
        await Erp.Modules.Core.Services.PatientRegistry.PatientFileNumbers.EnsureOpenAsync(db, tenantId, patientId, null, CancellationToken.None);
        await tx.CommitAsync();
    }

    public static async Task<List<ScheduleSlotResponse>> CreateSlotsAsync(HttpClient client, TenantScenario tenant, Guid doctorUserId, int count, DateTimeOffset? start = null)
    {
        var from = start ?? FutureStart();
        var res = await client.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(
                tenant.CenterId,
                tenant.DepartmentId,
                doctorUserId,
                "Batch3 Doctor",
                "InternalMedicine",
                from,
                from.AddMinutes(30 * count),
                120.00m,
                30),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var slots = (await res.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(count, slots.Count);
        return slots;
    }

    public static async Task<BookingResponse> BookOnlineAsync(HttpClient patientClient, Guid slotId)
    {
        var res = await patientClient.PostAsJsonAsync("/api/hospital-bookings/bookings/online", new CreateOnlineBookingRequest(slotId), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;
    }

    // Books online and cancels as the patient more than 24 hours ahead, which leaves a RefundPending payment.
    public async Task<Guid> CreateRefundPendingPaymentAsync(HttpClient patientClient, Guid slotId)
    {
        var booking = await BookOnlineAsync(patientClient, slotId);
        var cancel = await patientClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/cancel", new CancelBookingRequest("Plans changed"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var payment = await coreDb.Payments.AsNoTracking().SingleAsync(p => p.ReferenceEntityId == booking.Id);
        Assert.Equal(PaymentStatus.RefundPending, payment.Status);
        return payment.Id;
    }

    // Accepts every required legal version (and, for a patient, grants every required consent) the caller still has
    // pending. Nothing is pending on the shared test database, where the legal placeholders stay drafts.
    public static async Task<IReadOnlyList<Guid>> AcceptAllPendingAsync(HttpClient client)
    {
        var pending = await client.GetFromJsonAsync<LegalEndpoints.LegalPendingResponse>("/api/v1/legal/me/pending", TestAuthHelper.JsonOptions);
        if (pending!.DocumentVersionIds.Count == 0)
            return [];

        var accepted = await client.PostAsJsonAsync(
            "/api/v1/legal/acceptances",
            new LegalEndpoints.AcceptLegalDocumentsRequest(pending.DocumentVersionIds.ToList(), AcceptanceChannel.WebPortal, "en"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        return pending.DocumentVersionIds;
    }

    public static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(error);
        Assert.Equal(code, error.Code);
    }

    // Each call lands on a distinct far-future day so slots never overlap across tests or reruns on the same database.
    public static DateTimeOffset FutureStart()
    {
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(12500, 20000));
        return new DateTimeOffset(day.Year, day.Month, day.Day, Random.Shared.Next(8, 14), 0, 0, TimeSpan.Zero);
    }

    // Research analytics require a bounded range; this one covers the given instant with a day of margin each side.
    public static string ResearchRange(DateTimeOffset around)
        => $"from={Uri.EscapeDataString(around.AddDays(-1).ToString("O"))}&to={Uri.EscapeDataString(around.AddDays(1).ToString("O"))}";

    public static string RandomPhone() => $"+2012{Random.Shared.Next(10000000, 99999999)}";

    // National ids are stored encrypted (task 15b); tests that check a value never leaks decrypt it here.
    public static async Task<string> NationalIdOfAsync(IServiceProvider services, Guid patientId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var row = await db.Patients.AsNoTracking().IgnoreQueryFilters()
            .Where(p => p.Id == patientId)
            .Select(p => new { p.NationalIdCiphertext, p.NationalIdKeyId })
            .SingleAsync();
        return scope.ServiceProvider.GetRequiredService<IFieldEncryptor>().Decrypt(new EncryptedValue(row.NationalIdCiphertext!, row.NationalIdKeyId!));
    }
}
