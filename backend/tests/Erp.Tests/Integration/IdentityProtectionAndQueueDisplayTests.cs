using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.Modules.Core.Services.Security;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.SharedKernel.Interfaces;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

// Task 15b: national ids and passport numbers encrypted at rest with a keyed lookup hash (and the startup backfill of
// plaintext rows), and the queue display device credential.
[Collection("IntegrationTests")]
public class IdentityProtectionAndQueueDisplayTests
{
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly ErpTestWebApplicationFactory _factory;

    public IdentityProtectionAndQueueDisplayTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task NationalIds_AreEncryptedAtRest_FoundOnlyByExactKeyedHash_AndRevealedOnlyToThePatient()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var dob = new DateOnly(1988, 6, 20);
        var nationalId = ValidNationalId(dob);

        // Typed with dashes and spaces: the same number after normalization
        var (patientId, patientClient) = await RegisterAppPatientAsync(s, $"{nationalId[..7]}-{nationalId[7..9]} {nationalId[9..]}", dob);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var identity = scope.ServiceProvider.GetRequiredService<PatientIdentityProtector>();
            var row = await db.Patients.AsNoTracking().SingleAsync(p => p.Id == patientId);
            Assert.Null(row.LegacyNationalId);
            Assert.NotNull(row.NationalIdCiphertext);
            Assert.DoesNotContain(nationalId, Encoding.UTF8.GetString(row.NationalIdCiphertext!));
            Assert.Equal(identity.NationalIdHash(nationalId), row.NationalIdHash);
            Assert.Equal(nationalId[^4..], row.NationalIdLast4);
            Assert.Equal(0, await db.Database.SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM core.patients WHERE "NationalId" = {nationalId}""").SingleAsync());
        }

        // The same number again is refused, however it is typed
        var duplicate = await s.Root.PostAsync("/api/v1/core/auth/register-patient", RegistrationPayload(nationalId, null, null, dob));
        await ScenarioHelper.AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "NATIONAL_ID_ALREADY_EXISTS");

        // Only the patient's own profile decrypts it
        var own = await patientClient.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>("/api/v1/core/patients/me/clinical-summary", Json);
        Assert.Equal(nationalId, own!.Patient.NationalId);

        // The desk finds the patient by the exact number only, always masked
        var found = await tenant.Reception.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<PatientRegistryEndpoints.PatientRegistryCard>>(
            $"/api/v1/tenant/patients/search?q={nationalId}", Json);
        var card = Assert.Single(found!.Items);
        Assert.Equal(patientId, card.PatientId);
        Assert.Equal(new string('*', 10) + nationalId[^4..], card.MaskedNationalId);
        Assert.DoesNotContain((await tenant.Reception.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<PatientRegistryEndpoints.PatientRegistryCard>>(
            $"/api/v1/tenant/patients/search?q={nationalId[..13]}{(nationalId[13] == '9' ? '8' : '9')}", Json))!.Items, c => c.PatientId == patientId);

        // A passport and a national id are hashed in separate domains
        using (var scope = _factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<PatientIdentityProtector>();
            Assert.NotEqual(identity.NationalIdHash(nationalId), identity.PassportHash("SY", nationalId));
            Assert.NotEqual(identity.PassportHash("SY", "A1234567"), identity.PassportHash("JO", "A1234567"));
        }
    }

    [Fact]
    public async Task ForeignPatients_RegisterInTheAppWithAPassport_UniquePerNationality()
    {
        var s = new ScenarioHelper(_factory);
        var passport = $"P{Random.Shared.Next(1000000, 9999999)}";
        var dob = new DateOnly(1979, 2, 3);

        var created = await s.Root.PostAsync("/api/v1/core/auth/register-patient", RegistrationPayload(null, passport.ToLowerInvariant(), "sy", dob));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var registration = (await created.Content.ReadFromJsonAsync<AuthEndpoints.RegisterPatientResponse>(Json))!;
        var client = TestAuthHelper.CreateAuthenticatedClient(_factory, registration.Token);
        var own = await client.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>("/api/v1/core/patients/me/clinical-summary", Json);
        Assert.Equal(passport, own!.Patient.PassportNumber);
        Assert.Equal("SY", own.Patient.Nationality);
        Assert.Null(own.Patient.NationalId);

        await ScenarioHelper.AssertErrorAsync(await s.Root.PostAsync("/api/v1/core/auth/register-patient", RegistrationPayload(null, passport, "SY", dob)),
            HttpStatusCode.Conflict, "PASSPORT_ALREADY_EXISTS");
        Assert.Equal(HttpStatusCode.OK, (await s.Root.PostAsync("/api/v1/core/auth/register-patient", RegistrationPayload(null, passport, "JO", dob))).StatusCode);

        // Egyptians use the national id; one document only; at least one document
        foreach (var payload in new[]
                 {
                     RegistrationPayload(null, passport + "1", "EG", dob),
                     RegistrationPayload(ValidNationalId(dob), passport + "2", "SY", dob),
                     RegistrationPayload(null, null, null, dob),
                     RegistrationPayload(null, "12", "SY", dob)
                 })
        {
            await ScenarioHelper.AssertErrorAsync(await s.Root.PostAsync("/api/v1/core/auth/register-patient", payload), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        }
    }

    [Fact]
    public async Task Backfill_EncryptsPlaintextNationalIds_IsSafeToRerun_AndKeepsANormalizedDuplicateWithoutHash()
    {
        var s = new ScenarioHelper(_factory);
        var dob = new DateOnly(1990, 1, 2);
        var first = await s.RegisterPatientAsync();
        var second = await s.RegisterPatientAsync();
        var third = await s.RegisterPatientAsync();
        var shared = ValidNationalId(dob);
        var unique = ValidNationalId(dob);

        // Rows as they were before task 15b: plaintext only. Two spellings of one number become the same after normalization.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            foreach (var (id, plain) in new[] { (first.PatientId, shared), (second.PatientId, $"{shared[..7]} {shared[7..]}"), (third.PatientId, unique) })
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE core.patients SET "NationalId" = {plain}, "NationalIdCiphertext" = NULL, "NationalIdKeyId" = NULL,
                        "NationalIdHash" = NULL, "NationalIdLast4" = NULL WHERE "Id" = {id}
                    """);
            }
        }

        using (var scope = _factory.Services.CreateScope())
        {
            Assert.Equal(3, await scope.ServiceProvider.GetRequiredService<PatientIdentityBackfill>().RunAsync(CancellationToken.None));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var identity = scope.ServiceProvider.GetRequiredService<PatientIdentityProtector>();
            var ids = new[] { first.PatientId, second.PatientId, third.PatientId };
            var rows = await db.Patients.AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync();
            Assert.All(rows, r => Assert.Null(r.LegacyNationalId));
            Assert.All(rows, r => Assert.NotNull(r.NationalIdCiphertext));
            Assert.Equal(shared, await ScenarioHelper.NationalIdOfAsync(_factory.Services, first.PatientId));
            Assert.Equal(shared, await ScenarioHelper.NationalIdOfAsync(_factory.Services, second.PatientId));
            Assert.Equal(unique, await ScenarioHelper.NationalIdOfAsync(_factory.Services, third.PatientId));

            // One of the two spellings keeps the lookup hash; the other is kept for a duplicate review
            var sharedRows = rows.Where(r => r.Id != third.PatientId).ToList();
            Assert.Single(sharedRows, r => r.NationalIdHash is not null);
            Assert.Equal(identity.NationalIdHash(shared), sharedRows.Single(r => r.NationalIdHash is not null).NationalIdHash);
            Assert.Equal(identity.NationalIdHash(unique), rows.Single(r => r.Id == third.PatientId).NationalIdHash);
        }

        // Nothing is left: a second run (every startup) changes nothing
        using (var scope = _factory.Services.CreateScope())
        {
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<PatientIdentityBackfill>().RunAsync(CancellationToken.None));
        }
    }

    [Fact]
    public async Task LookupHashKey_IsRequiredStrongAndSeparateOutsideDevelopment()
    {
        var fieldKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());
        var goodKey = Convert.ToBase64String(Enumerable.Range(40, 32).Select(i => (byte)i).ToArray());

        static IConfiguration Config(string? fieldKey, string? lookupKey)
            => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Encryption:FieldKey"] = fieldKey,
                ["Encryption:LookupHashKey"] = lookupKey
            }).Build();

        Assert.Throws<InvalidOperationException>(() => LookupHasher.ResolveKey(Config(fieldKey, null), isDevelopment: false));
        Assert.Throws<InvalidOperationException>(() => LookupHasher.ResolveKey(Config(fieldKey, "c2hvcnQ="), isDevelopment: false));
        Assert.Throws<InvalidOperationException>(() => LookupHasher.ResolveKey(Config(fieldKey, Convert.ToBase64String(new byte[32])), isDevelopment: false));
        Assert.Throws<InvalidOperationException>(() => LookupHasher.ResolveKey(Config(fieldKey, fieldKey), isDevelopment: false));
        LookupHasher.ResolveKey(Config(fieldKey, goodKey), isDevelopment: false);

        // Development without a key gets a random one for the process
        var development = Config(fieldKey, null);
        LookupHasher.ResolveKey(development, isDevelopment: true);
        Assert.Equal(32, Convert.FromBase64String(development["Encryption:LookupHashKey"]!).Length);

        // A production host without the key, or with the field key reused, does not start
        foreach (var settings in new Dictionary<string, string?>[]
                 {
                     new() { ["Encryption:LookupHashKey"] = "" },
                     new() { ["Encryption:LookupHashKey"] = _factory.FieldKey }
                 })
        {
            await using var production = _factory.WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            });
            var error = Assert.ThrowsAny<Exception>(() => production.CreateClient());
            Assert.Contains("Encryption:LookupHashKey", error.ToString());
        }
    }

    [Fact]
    public async Task QueueDisplayDevice_ReadsOnlyItsBranchFeed_AndItsKeyWorksNowhereElse()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");

        // Only the TenantAdmin registers a display, for one of the tenant's own branches
        var request = new DeviceEndpoints.RegisterDeviceRequest("Waiting room screen", tenant.CenterId, DeviceKind.QueueDisplay);
        foreach (var client in new[] { tenant.Reception.Client, tenant.Doctor.Client, sa })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/tenant/devices", request, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PostAsJsonAsync("/api/v1/tenant/devices", request, Json), HttpStatusCode.NotFound, "BRANCH_NOT_FOUND");
        var display = await RegisterDeviceAsync(tenant.TenantAdmin.Client, request);
        Assert.Equal("QueueDisplay", display.Device.Kind);
        var workstation = await RegisterDeviceAsync(tenant.TenantAdmin.Client, new DeviceEndpoints.RegisterDeviceRequest("Desk PC", tenant.CenterId));
        Assert.Equal("Workstation", workstation.Device.Kind);
        var otherDisplay = await RegisterDeviceAsync(other.TenantAdmin.Client, new DeviceEndpoints.RegisterDeviceRequest("Other screen", other.CenterId, DeviceKind.QueueDisplay));

        // A checked-in patient appears by queue number only
        var patient = await s.RegisterPatientAsync();
        var soon = DateTimeOffset.UtcNow.AddMinutes(40);
        soon = new DateTimeOffset(soon.Year, soon.Month, soon.Day, soon.Hour, soon.Minute, 0, TimeSpan.Zero);
        var slot = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1, soon))[0];
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slot.Id);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/check-in", null)).StatusCode);

        var feed = await DisplayAsync(s.Root, display.DeviceKey);
        Assert.Equal(HttpStatusCode.OK, feed.StatusCode);
        var raw = await feed.Content.ReadAsStringAsync();
        var screen = JsonSerializer.Deserialize<QueueDisplayResponse>(raw, Json)!;
        Assert.Equal(tenant.CenterId, screen.HospitalCenterId);
        Assert.Contains(screen.Departments.SelectMany(d => d.Waiting.Concat(d.NowServing)), n => n.QueueNumber == booking.QueueNumber);
        Assert.DoesNotContain(booking.PatientName!, raw);
        Assert.DoesNotContain(patient.PatientId.ToString(), raw);

        // Another tenant's display reads its own branch, never this one
        var otherScreen = (await (await DisplayAsync(s.Root, otherDisplay.DeviceKey)).Content.ReadFromJsonAsync<QueueDisplayResponse>(Json))!;
        Assert.Equal(other.CenterId, otherScreen.HospitalCenterId);

        // Missing, wrong and workstation keys are refused alike
        await ScenarioHelper.AssertErrorAsync(await s.Root.GetAsync("/api/v1/hospital-bookings/queue-display/device"), HttpStatusCode.Unauthorized, "DISPLAY_KEY_INVALID");
        await ScenarioHelper.AssertErrorAsync(await DisplayAsync(s.Root, display.DeviceKey + "x"), HttpStatusCode.Unauthorized, "DISPLAY_KEY_INVALID");
        await ScenarioHelper.AssertErrorAsync(await DisplayAsync(s.Root, workstation.DeviceKey), HttpStatusCode.Unauthorized, "DISPLAY_KEY_INVALID");

        // The display key is no credential anywhere else: as a bearer token or as the display header, across modules and hubs
        var paths = new[]
        {
            $"/api/v1/hospital-bookings/queue-display?hospitalCenterId={tenant.CenterId}",
            "/api/v1/hospital-bookings/bookings?pageNumber=1&pageSize=5",
            $"/api/v1/hospital-bookings/bookings/{booking.Id}",
            "/api/v1/tenant/patients/search?q=Batch3",
            $"/api/v1/tenant/patients/{patient.PatientId}",
            "/api/v1/core/me",
            "/api/v1/tenant/devices",
            "/api/v1/consultations/consultants?pageNumber=1&pageSize=5",
            "/api/v1/consultations?pageNumber=1&pageSize=5",
            "/api/v1/reports/catalog"
        };
        var bearer = _factory.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", display.DeviceKey);
        var header = _factory.CreateClient();
        header.DefaultRequestHeaders.Add(IQueueDisplayDeviceAuthenticator.HeaderName, display.DeviceKey);
        foreach (var path in paths)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await header.GetAsync(path)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/online", new CreateOnlineBookingRequest(slot.Id), Json)).StatusCode);
        foreach (var hub in new[] { "/hubs/notifications", "/hubs/consultation" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.PostAsync($"{hub}/negotiate?negotiateVersion=1", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await s.Root.PostAsync($"{hub}/negotiate?negotiateVersion=1&access_token={Uri.EscapeDataString(display.DeviceKey)}", null)).StatusCode);
        }

        // Nobody signs in with a display key, not even staff of its own tenant
        var email = $"display.staff.{Guid.NewGuid():N}@erp.local";
        Assert.Equal(HttpStatusCode.Created, (await sa.PostAsJsonAsync("/api/admin/users",
            new AdminEndpoints.CreateStaffUserRequest(tenant.TenantId, email, ScenarioHelper.RandomPhone(), "Password123!", "Display Staff", UserRole.Reception), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await s.Root.PostAsJsonAsync("/api/v1/core/auth/login",
            new AuthEndpoints.LoginRequest(email, "Password123!", display.DeviceKey), Json), HttpStatusCode.Forbidden, "DEVICE_NOT_FOR_SIGN_IN");
        Assert.Equal(HttpStatusCode.OK, (await s.Root.PostAsJsonAsync("/api/v1/core/auth/login",
            new AuthEndpoints.LoginRequest(email, "Password123!", workstation.DeviceKey), Json)).StatusCode);

        // Rotation and revocation apply at once; registration is audited without the key
        var rotated = (await (await tenant.TenantAdmin.Client.PostAsync($"/api/v1/tenant/devices/{display.Device.Id}/rotate-key", null))
            .Content.ReadFromJsonAsync<DeviceEndpoints.DeviceKeyResponse>(Json))!;
        await ScenarioHelper.AssertErrorAsync(await DisplayAsync(s.Root, display.DeviceKey), HttpStatusCode.Unauthorized, "DISPLAY_KEY_INVALID");
        Assert.Equal(HttpStatusCode.OK, (await DisplayAsync(s.Root, rotated.DeviceKey)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/tenant/devices/{display.Device.Id}/revoke",
            new DeviceEndpoints.RevokeDeviceRequest("Screen replaced"), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await DisplayAsync(s.Root, rotated.DeviceKey), HttpStatusCode.Unauthorized, "DISPLAY_KEY_INVALID");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var audit = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.EntityId == display.Device.Id.ToString() && a.ActionType == AuditActionType.RegisterDevice);
        Assert.Contains("QueueDisplay", audit.NewValuesJson);
        Assert.DoesNotContain(display.DeviceKey, audit.NewValuesJson!);
        Assert.NotNull((await db.RegisteredDevices.AsNoTracking().SingleAsync(d => d.Id == otherDisplay.Device.Id)).LastSeenAtUtc);
    }

    internal static string ValidNationalId(DateOnly dob)
        => $"{(dob.Year >= 2000 ? 3 : 2)}{dob:yyMMdd}01{Random.Shared.Next(1000, 9999)}{Random.Shared.Next(0, 10)}";

    private async Task<(Guid PatientId, HttpClient Client)> RegisterAppPatientAsync(ScenarioHelper s, string nationalId, DateOnly dob)
    {
        var response = await s.Root.PostAsync("/api/v1/core/auth/register-patient", RegistrationPayload(nationalId, null, null, dob));
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, raw);
        var registration = JsonSerializer.Deserialize<AuthEndpoints.RegisterPatientResponse>(raw, Json)!;
        return (registration.PatientId, TestAuthHelper.CreateAuthenticatedClient(_factory, registration.Token));
    }

    internal static StringContent RegistrationPayload(string? nationalId, string? passportNumber, string? nationality, DateOnly dob)
        => new(JsonSerializer.Serialize(new
        {
            email = $"id.patient.{Guid.NewGuid():N}@erp.local",
            phoneNumber = ScenarioHelper.RandomPhone(),
            password = "Password123!",
            fullName = "Identity Patient",
            nationalId,
            passportNumber,
            nationality,
            dateOfBirth = dob.ToString("yyyy-MM-dd"),
            gender = "Female",
            bloodType = "APositive",
            weightKg = 60.0,
            heightCm = 160.0
        }), Encoding.UTF8, "application/json");

    private static async Task<DeviceEndpoints.DeviceKeyResponse> RegisterDeviceAsync(HttpClient admin, DeviceEndpoints.RegisterDeviceRequest request)
    {
        var response = await admin.PostAsJsonAsync("/api/v1/tenant/devices", request, Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DeviceEndpoints.DeviceKeyResponse>(Json))!;
    }

    private static Task<HttpResponseMessage> DisplayAsync(HttpClient client, string key)
    {
        var message = new HttpRequestMessage(HttpMethod.Get, "/api/v1/hospital-bookings/queue-display/device");
        message.Headers.Add(IQueueDisplayDeviceAuthenticator.HeaderName, key);
        return client.SendAsync(message);
    }
}
