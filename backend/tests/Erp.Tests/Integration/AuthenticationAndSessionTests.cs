using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using Erp.Api;
using Erp.Api.Services;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Hubs;
using Erp.Modules.Core.Services;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Pagination;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class AuthenticationAndSessionTests
{
    private const string ReadPath = "/api/core/notifications/unread-count";
    private const string HubNegotiatePath = "/hubs/notifications/negotiate?negotiateVersion=1";

    private readonly ErpTestWebApplicationFactory _factory;

    public AuthenticationAndSessionTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task DeactivatedUser_StillValidAccessToken_IsRejectedOnNextRequestAndOnTheHub()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var receptionLogin = await TestAuthHelper.LoginAsync(s.Root, await EmailOfAsync(tenant.Reception.UserId));
        var reception = TestAuthHelper.CreateAuthenticatedClient(_factory, receptionLogin.AccessToken);
        Assert.NotNull(receptionLogin.AccessTokenExpiresAtUtc);
        Assert.True(receptionLogin.AccessTokenExpiresAtUtc <= DateTimeOffset.UtcNow.AddMinutes(15).AddSeconds(5));

        Assert.Equal(HttpStatusCode.OK, (await reception.GetAsync(ReadPath)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reception.PostAsync(HubNegotiatePath, null)).StatusCode);
        var filter = _factory.Services.GetRequiredService<SessionValidationHubFilter>();
        Assert.Equal("ok", await InvokeHubFilterAsync(filter, receptionLogin.AccessToken));

        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PatchAsJsonAsync(
            $"/api/tenant/staff/{tenant.Reception.UserId}/status", new TenantEndpoints.UpdateTenantStaffStatusRequest(false, "Left the clinic"), TestAuthHelper.JsonOptions)).StatusCode);

        await ScenarioHelper.AssertErrorAsync(await reception.GetAsync(ReadPath), HttpStatusCode.Unauthorized, "SESSION_REVOKED");
        await ScenarioHelper.AssertErrorAsync(await reception.PostAsync(HubNegotiatePath, null), HttpStatusCode.Unauthorized, "SESSION_REVOKED");
        var context = new ConsultationHubInvoker.FakeCallerContext(PrincipalFromToken(receptionLogin.AccessToken));
        await Assert.ThrowsAsync<HubException>(() => InvokeHubFilterAsync(filter, context));
        Assert.True(context.Aborted);

        await ScenarioHelper.AssertErrorAsync(await s.Root.PostAsJsonAsync(
            "/api/core/auth/refresh", new AuthEndpoints.RefreshRequest(receptionLogin.RefreshToken), TestAuthHelper.JsonOptions), HttpStatusCode.Unauthorized, "INVALID_REFRESH_TOKEN");
        await ScenarioHelper.AssertErrorAsync(await s.Root.PostAsJsonAsync(
            "/api/core/auth/login", new AuthEndpoints.LoginRequest(await EmailOfAsync(tenant.Reception.UserId), "Password123!"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "ACCOUNT_DEACTIVATED");

        // Colleagues in the same tenant are unaffected
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.GetAsync(ReadPath)).StatusCode);
    }

    [Fact]
    public async Task OpenHubConnections_AreClosedOnRevocation_WithoutAnyClientInvocation()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var bystanderTenant = await s.ProvisionTenantAsync();
        var filter = _factory.Services.GetRequiredService<SessionValidationHubFilter>();

        var reception = await ConnectAsync(filter, (await TestAuthHelper.LoginAsync(s.Root, await EmailOfAsync(tenant.Reception.UserId))).AccessToken);
        var doctor = await ConnectAsync(filter, (await TestAuthHelper.LoginAsync(s.Root, await EmailOfAsync(tenant.Doctor.UserId))).AccessToken);
        var bystander = await ConnectAsync(filter, (await TestAuthHelper.LoginAsync(s.Root, await EmailOfAsync(bystanderTenant.Doctor.UserId))).AccessToken);

        // Deactivating one user closes that user's connection only
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PatchAsJsonAsync(
            $"/api/tenant/staff/{tenant.Reception.UserId}/status", new TenantEndpoints.UpdateTenantStaffStatusRequest(false, "Left the clinic"), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.True(reception.Aborted);
        Assert.False(doctor.Aborted);

        // Deactivating the tenant closes its staff connections; other tenants keep theirs
        var sa = await s.LoginAsync("superadmin@erp.local");
        Assert.Equal(HttpStatusCode.OK, (await SetTenantStatus(sa, tenant.TenantId, false, "Contract ended")).StatusCode);
        Assert.True(doctor.Aborted);
        Assert.False(bystander.Aborted);

        // A connection whose session is already invalid is refused at connect time
        var refused = await ConnectAsync(filter, (await TestAuthHelper.LoginAsync(s.Root, await EmailOfAsync(bystanderTenant.Nurse.UserId))).AccessToken, revokeFirst: bystanderTenant.Nurse.UserId);
        Assert.True(refused.Aborted);
    }

    [Theory]
    [InlineData("Jitsi:AppSecret", "", "Jitsi:AppSecret is required")]
    [InlineData("Jitsi:AppSecret", "short-secret", "at least")]
    [InlineData("SUPERADMIN_PASSWORD", "Password123!", "SUPERADMIN_PASSWORD")]
    [InlineData("SUPERADMIN_PASSWORD", "short1", "SUPERADMIN_PASSWORD")]
    public void Startup_FailsOutsideDevelopment_WithUnsafeVideoSecretOrSuperAdminPassword(string key, string value, string expectedMessagePart)
    {
        using var production = ProductionFactory(_factory.JwtKey, new Dictionary<string, string?>
        {
            [key] = value,
            ["SUPERADMIN_EMAIL"] = "owner@example.com",
            ["SUPERADMIN_PASSWORD"] = key == "SUPERADMIN_PASSWORD" ? value : "A-long-unique-passphrase-2026"
        });
        var ex = Assert.ThrowsAny<Exception>(() => production.CreateClient());
        Assert.Contains(expectedMessagePart, FlattenMessages(ex), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SecurityStampChanges_EndExistingAccessTokens()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var validator = _factory.Services.GetRequiredService<SessionValidator>();

        var cases = new (StaffMember Member, Action<Erp.Modules.Core.Entities.User> Change)[]
        {
            (tenant.Doctor, u => u.ChangeRole(UserRole.Nurse)),
            (tenant.Nurse, u => u.ChangePassword("new-hash")),
            (tenant.SecondDoctor, u => u.MoveToTenant(other.TenantId)),
            (tenant.Reception, u => u.Delete("test"))
        };

        foreach (var (member, change) in cases)
        {
            Assert.Equal(HttpStatusCode.OK, (await member.Client.GetAsync(ReadPath)).StatusCode);
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
                var user = await db.Users.SingleAsync(u => u.Id == member.UserId);
                var before = user.SecurityStamp;
                change(user);
                Assert.NotEqual(before, user.SecurityStamp);
                await db.SaveChangesAsync();
            }

            await validator.InvalidateUserAsync(member.UserId, CancellationToken.None);
            await ScenarioHelper.AssertErrorAsync(await member.Client.GetAsync(ReadPath), HttpStatusCode.Unauthorized, "SESSION_REVOKED");
        }

        // A no-op change keeps the stamp, and an untouched user keeps access
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var admin = await db.Users.SingleAsync(u => u.Id == tenant.TenantAdmin.UserId);
            var stamp = admin.SecurityStamp;
            admin.ChangeRole(UserRole.TenantAdmin);
            admin.SetActive(true);
            Assert.Equal(stamp, admin.SecurityStamp);
        }
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.GetAsync(ReadPath)).StatusCode);
    }

    [Fact]
    public async Task DeactivatedTenant_RevokesItsUsers_WhileExpiredSubscriptionKeepsLoginAndReads()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var deactivated = await s.ProvisionTenantAsync();
        var expired = await s.ProvisionTenantAsync();
        var bystander = await s.ProvisionTenantAsync();
        var doctorEmail = await EmailOfAsync(deactivated.Doctor.UserId);

        await ScenarioHelper.AssertErrorAsync(await SetTenantStatus(sa, deactivated.TenantId, false, ""), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await SetTenantStatus(deactivated.TenantAdmin.Client, deactivated.TenantId, false, "Self"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await SetTenantStatus(sa, Guid.NewGuid(), false, "Unknown"), HttpStatusCode.NotFound, "TENANT_NOT_FOUND");

        var res = await SetTenantStatus(sa, deactivated.TenantId, false, "Contract terminated");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.False((await res.Content.ReadFromJsonAsync<AdminEndpoints.TenantResponse>(TestAuthHelper.JsonOptions))!.IsActive);

        foreach (var member in new[] { deactivated.TenantAdmin, deactivated.Doctor, deactivated.Reception })
            await ScenarioHelper.AssertErrorAsync(await member.Client.GetAsync(ReadPath), HttpStatusCode.Unauthorized, "TENANT_DEACTIVATED");
        await ScenarioHelper.AssertErrorAsync(await s.Root.PostAsJsonAsync(
            "/api/core/auth/login", new AuthEndpoints.LoginRequest(doctorEmail, "Password123!"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "TENANT_DEACTIVATED");
        Assert.Equal(HttpStatusCode.OK, (await bystander.Doctor.Client.GetAsync(ReadPath)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await SetTenantStatus(sa, deactivated.TenantId, true, "Contract renewed")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Root.PostAsJsonAsync(
            "/api/core/auth/login", new AuthEndpoints.LoginRequest(doctorEmail, "Password123!"), TestAuthHelper.JsonOptions)).StatusCode);

        // An expired subscription only blocks new activity: tokens, login, refresh and reads keep working
        Assert.Equal(HttpStatusCode.OK, (await sa.PatchAsJsonAsync(
            $"/api/admin/tenants/{expired.TenantId}/subscription",
            new AdminEndpoints.UpdateTenantSubscriptionRequest(SubscriptionStatus.Expired, null, DateTimeOffset.UtcNow.AddDays(-1), "Not renewed"),
            TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await expired.Reception.Client.GetAsync(ReadPath)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await expired.Reception.Client.GetAsync("/api/hospital-bookings/bookings?pageNumber=1&pageSize=10")).StatusCode);
        var expiredLogin = await TestAuthHelper.LoginAsync(s.Root, await EmailOfAsync(expired.Doctor.UserId));
        Assert.Equal(HttpStatusCode.OK, (await s.Root.PostAsJsonAsync(
            "/api/core/auth/refresh", new AuthEndpoints.RefreshRequest(expiredLogin.RefreshToken), TestAuthHelper.JsonOptions)).StatusCode);
        var slotStart = ScenarioHelper.FutureStart();
        var slotRes = await expired.TenantAdmin.Client.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(expired.CenterId, expired.DepartmentId, expired.Doctor.UserId, "Doctor", "InternalMedicine",
                slotStart, slotStart.AddMinutes(30), 100m),
            TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(slotRes, HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Equal(2, await coreDb.AuditLogs.AsNoTracking().CountAsync(a =>
            a.ActionType == AuditActionType.UpdateTenantStatus && a.EntityId == deactivated.TenantId.ToString()));
    }

    [Fact]
    public async Task RefreshTokenReuse_RevokesTheFamily_AndOtherSessionsSurvive()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var email = await EmailOfAsync(patient.UserId);

        var session = await TestAuthHelper.LoginAsync(s.Root, email);
        var otherSession = await TestAuthHelper.LoginAsync(s.Root, email);

        var rotated = await RefreshOkAsync(s.Root, session.RefreshToken);
        Assert.NotEqual(session.RefreshToken, rotated.RefreshToken);

        // Within the grace window a replay is refused but does not revoke anything (duplicate client requests)
        await ScenarioHelper.AssertErrorAsync(await Refresh(s.Root, session.RefreshToken), HttpStatusCode.Unauthorized, "INVALID_REFRESH_TOKEN");
        rotated = await RefreshOkAsync(s.Root, rotated.RefreshToken);
        using (var backdateScope = _factory.Services.CreateScope())
        {
            var db = backdateScope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var originalHash = Erp.Modules.Core.Entities.RefreshToken.HashToken(session.RefreshToken);
            await db.RefreshTokens.Where(t => t.TokenHash == originalHash)
                .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.RevokedAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        // Replaying the rotated token revokes the whole family, including the newest token
        await ScenarioHelper.AssertErrorAsync(await Refresh(s.Root, session.RefreshToken), HttpStatusCode.Unauthorized, "INVALID_REFRESH_TOKEN");
        await ScenarioHelper.AssertErrorAsync(await Refresh(s.Root, rotated.RefreshToken), HttpStatusCode.Unauthorized, "INVALID_REFRESH_TOKEN");

        // A separate login is a separate family
        await RefreshOkAsync(s.Root, otherSession.RefreshToken);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a =>
            a.ActionType == AuditActionType.RefreshTokenReuseDetected && a.UserId == patient.UserId));
        var tokens = await coreDb.RefreshTokens.AsNoTracking().Where(t => t.UserId == patient.UserId).ToListAsync();
        var family = tokens.Single(t => t.TokenHash == Erp.Modules.Core.Entities.RefreshToken.HashToken(session.RefreshToken)).FamilyId;
        Assert.All(tokens.Where(t => t.FamilyId == family), t => Assert.NotNull(t.RevokedAtUtc));
        Assert.Contains(tokens, t => t.FamilyId != family && t.RevokedAtUtc == null);
    }

    [Fact]
    public async Task ConcurrentRefreshWithTheSameToken_HasExactlyOneWinner()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var login = await TestAuthHelper.LoginAsync(s.Root, await EmailOfAsync(patient.UserId));

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Refresh(_factory.CreateClient(), login.RefreshToken)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));

        // Losing the race is not treated as reuse: the winner's new token keeps working
        var winner = (await responses.Single(r => r.StatusCode == HttpStatusCode.OK).Content.ReadFromJsonAsync<AuthEndpoints.RefreshResponse>(TestAuthHelper.JsonOptions))!;
        await RefreshOkAsync(s.Root, winner.RefreshToken);
    }

    [Fact]
    public async Task RegisterStaff_BySuperAdmin_RequiresAnExistingTenant()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();
        var deleted = await s.ProvisionTenantAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            await db.Tenants.Where(t => t.Id == deleted.TenantId).ExecuteUpdateAsync(setters => setters.SetProperty(t => t.IsDeleted, true));
        }

        await ScenarioHelper.AssertErrorAsync(await RegisterStaff(sa, null), HttpStatusCode.BadRequest, "TENANT_REQUIRED");
        await ScenarioHelper.AssertErrorAsync(await RegisterStaff(sa, Guid.NewGuid()), HttpStatusCode.NotFound, "TENANT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await RegisterStaff(sa, deleted.TenantId), HttpStatusCode.NotFound, "TENANT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await RegisterStaff(tenant.TenantAdmin.Client, deleted.TenantId), HttpStatusCode.Forbidden, "FORBIDDEN");

        var ok = await RegisterStaff(sa, tenant.TenantId);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(tenant.TenantId, (await ok.Content.ReadFromJsonAsync<AuthEndpoints.RegisterStaffResponse>(TestAuthHelper.JsonOptions))!.TenantId);

        var byTenantAdmin = await RegisterStaff(tenant.TenantAdmin.Client, null);
        Assert.Equal(HttpStatusCode.OK, byTenantAdmin.StatusCode);
        Assert.Equal(tenant.TenantId, (await byTenantAdmin.Content.ReadFromJsonAsync<AuthEndpoints.RegisterStaffResponse>(TestAuthHelper.JsonOptions))!.TenantId);
    }

    [Fact]
    public async Task Login_IsLockedPerIdentifier_AfterRepeatedFailures()
    {
        var s = new ScenarioHelper(_factory);
        var target = await s.RegisterPatientAsync();
        var bystander = await s.RegisterPatientAsync();
        var email = await EmailOfAsync(target.UserId);

        // A success resets the counter
        for (var i = 0; i < 4; i++)
            await ScenarioHelper.AssertErrorAsync(await Login(s.Root, email, "wrong"), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        Assert.Equal(HttpStatusCode.OK, (await Login(s.Root, email, "Password123!")).StatusCode);

        for (var i = 0; i < 5; i++)
            await ScenarioHelper.AssertErrorAsync(await Login(s.Root, email, "wrong"), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");

        var locked = await Login(s.Root, email, "Password123!");
        await ScenarioHelper.AssertErrorAsync(locked, HttpStatusCode.TooManyRequests, "LOGIN_LOCKED");
        Assert.True(locked.Headers.RetryAfter is not null);
        await ScenarioHelper.AssertErrorAsync(await Login(s.Root, email.ToUpperInvariant(), "Password123!"), HttpStatusCode.TooManyRequests, "LOGIN_LOCKED");

        // Same IP, other identifier: unaffected; unknown identifiers are locked the same way
        Assert.Equal(HttpStatusCode.OK, (await Login(s.Root, await EmailOfAsync(bystander.UserId), "Password123!")).StatusCode);
        var ghost = $"ghost.{Guid.NewGuid():N}@erp.local";
        for (var i = 0; i < 5; i++)
            await ScenarioHelper.AssertErrorAsync(await Login(s.Root, ghost, "wrong"), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        await ScenarioHelper.AssertErrorAsync(await Login(s.Root, ghost, "wrong"), HttpStatusCode.TooManyRequests, "LOGIN_LOCKED");
    }

    [Fact]
    public async Task Health_ReportsDatabaseState()
    {
        var healthy = await _factory.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, healthy.StatusCode);
        Assert.Equal("Healthy", await healthy.Content.ReadAsStringAsync());

        await using var unreachable = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:MigrateOnStartup"] = "false",
                ["ConnectionStrings:DefaultConnection"] = "Host=127.0.0.1;Port=1;Database=missing;Username=nobody;Password=x;Timeout=2"
            }));
        });
        var unhealthy = await unreachable.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unhealthy.StatusCode);
        Assert.Equal("Unhealthy", await unhealthy.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(StartupSecrets.RetiredSampleJwtKey, "retired")]
    [InlineData("", "required")]
    [InlineData("too-short-key", "at least")]
    public void Startup_FailsOutsideDevelopment_WithAnUnsafeJwtKey(string key, string expectedMessagePart)
    {
        using var production = ProductionFactory(key);
        var ex = Assert.ThrowsAny<Exception>(() => production.CreateClient());
        Assert.Contains(expectedMessagePart, FlattenMessages(ex), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Production_WithStrongKey_Starts_AndCorsAllowsOnlyConfiguredOrigins()
    {
        await using var production = ProductionFactory(_factory.JwtKey, new Dictionary<string, string?>
        {
            ["Cors:AllowedOrigins:0"] = "https://portal.example.com"
        });
        var client = production.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);

        Assert.Equal("https://portal.example.com", await PreflightAllowedOriginAsync(client, "https://portal.example.com"));
        Assert.Null(await PreflightAllowedOriginAsync(client, "https://evil.example.com"));

        // Development stays permissive
        Assert.Equal("https://anything.example.com", await PreflightAllowedOriginAsync(_factory.CreateClient(), "https://anything.example.com"));
    }

    private WebApplicationFactory<Program> ProductionFactory(string key, Dictionary<string, string?>? extra = null)
        => _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            var settings = new Dictionary<string, string?> { ["Jwt:Key"] = key };
            foreach (var (k, v) in extra ?? [])
                settings[k] = v;
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
        });

    private static async Task<string?> PreflightAllowedOriginAsync(HttpClient client, string origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/core/auth/login");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        var response = await client.SendAsync(request);
        return response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values) ? values.Single() : null;
    }

    private static string FlattenMessages(Exception ex)
    {
        var messages = new List<string>();
        for (var current = ex; current is not null; current = current.InnerException)
            messages.Add(current.Message);
        if (ex is AggregateException aggregate)
            messages.AddRange(aggregate.Flatten().InnerExceptions.Select(e => e.Message));
        return string.Join(" | ", messages);
    }

    private async Task<string> EmailOfAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CoreDbContext>().Users.AsNoTracking()
            .Where(u => u.Id == userId).Select(u => u.Email).SingleAsync();
    }

    private static ClaimsPrincipal PrincipalFromToken(string accessToken)
    {
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        var claims = jwt.Claims.Select(c => c.Type == JwtRegisteredClaimNames.Sub ? new Claim(ClaimTypes.NameIdentifier, c.Value) : c);
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    private Task<string?> InvokeHubFilterAsync(SessionValidationHubFilter filter, string accessToken)
        => InvokeHubFilterAsync(filter, new ConsultationHubInvoker.FakeCallerContext(PrincipalFromToken(accessToken)));

    private async Task<string?> InvokeHubFilterAsync(SessionValidationHubFilter filter, HubCallerContext context)
    {
        var invocation = new HubInvocationContext(context, _factory.Services, new NotificationHub(), typeof(NotificationHub).GetMethod(nameof(NotificationHub.OnConnectedAsync))!, []);
        return (string?)await filter.InvokeMethodAsync(invocation, _ => ValueTask.FromResult<object?>("ok"));
    }

    private async Task<ConsultationHubInvoker.FakeCallerContext> ConnectAsync(SessionValidationHubFilter filter, string accessToken, Guid? revokeFirst = null)
    {
        if (revokeFirst is { } userId)
        {
            using var scope = _factory.Services.CreateScope();
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var user = await coreDb.Users.SingleAsync(u => u.Id == userId);
            user.SetActive(false);
            await coreDb.SaveChangesAsync();
            await _factory.Services.GetRequiredService<SessionValidator>().InvalidateUserAsync(userId, CancellationToken.None);
        }

        var context = new ConsultationHubInvoker.FakeCallerContext(PrincipalFromToken(accessToken));
        await filter.OnConnectedAsync(new HubLifetimeContext(context, _factory.Services, new NotificationHub()), _ => Task.CompletedTask);
        return context;
    }

    private static Task<HttpResponseMessage> SetTenantStatus(HttpClient client, Guid tenantId, bool isActive, string reason)
        => client.PatchAsJsonAsync($"/api/admin/tenants/{tenantId}/status", new AdminEndpoints.UpdateTenantStatusRequest(isActive, reason), TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> Refresh(HttpClient client, string refreshToken)
        => client.PostAsJsonAsync("/api/core/auth/refresh", new AuthEndpoints.RefreshRequest(refreshToken), TestAuthHelper.JsonOptions);

    private static async Task<AuthEndpoints.RefreshResponse> RefreshOkAsync(HttpClient client, string refreshToken)
    {
        var res = await Refresh(client, refreshToken);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<AuthEndpoints.RefreshResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static Task<HttpResponseMessage> Login(HttpClient client, string identifier, string password)
        => client.PostAsJsonAsync("/api/core/auth/login", new AuthEndpoints.LoginRequest(identifier, password), TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> RegisterStaff(HttpClient client, Guid? tenantId)
        => client.PostAsJsonAsync(
            "/api/core/auth/register-staff",
            new AuthEndpoints.RegisterStaffRequest($"b4.staff.{Guid.NewGuid():N}@erp.local", ScenarioHelper.RandomPhone(), "Password123!", "Batch4 Nurse", "Nurse", tenantId),
            TestAuthHelper.JsonOptions);
}
