using System.Net;
using System.Net.Http.Json;
using System.Text;
using Erp.Modules.Core.Endpoints;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class AuthAndRegistrationTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public AuthAndRegistrationTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task RegisterPatient_WithStringEnums_Succeeds_And_ReturnsValidJwt()
    {
        var client = _factory.CreateClient();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"patient_{suffix}@erp.local";
        var phone = $"+2010{Random.Shared.Next(10000000, 99999999)}";
        var nationalId = $"29{Random.Shared.NextInt64(100000000000, 999999999999)}";

        // JSON payload sending Gender and BloodType as explicit readable strings ("Male", "APositive")
        var jsonPayload = $$"""
        {
          "email": "{{email}}",
          "phoneNumber": "{{phone}}",
          "password": "Password123!",
          "fullName": "Test Patient {{suffix}}",
          "nationalId": "{{nationalId}}",
          "dateOfBirth": "1994-06-15",
          "gender": "Male",
          "bloodType": "APositive",
          "weightKg": 76.5,
          "heightCm": 178.0,
          "emergencyContactName": "Emergency Contact",
          "emergencyContactPhone": "+201011112222"
        }
        """;

        var response = await client.PostAsync(
            "/api/core/auth/register-patient",
            new StringContent(jsonPayload, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<AuthEndpoints.RegisterPatientResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(result);
        Assert.False(string.IsNullOrWhiteSpace(result.Token));
        Assert.NotEqual(Guid.Empty, result.UserId);
        Assert.NotEqual(Guid.Empty, result.PatientId);
        Assert.Equal("Patient", result.Role);

        // Verify patient can now log in
        var loginResponse = await client.PostAsJsonAsync("/api/core/auth/login", new AuthEndpoints.LoginRequest(
            email,
            "Password123!"), TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var loginResult = await loginResponse.Content.ReadFromJsonAsync<AuthEndpoints.LoginResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(loginResult);
        Assert.Equal(result.UserId, loginResult.UserId);
        Assert.Equal(result.PatientId, loginResult.PatientId);
    }

    [Fact]
    public async Task PublicNonPatientRegistration_Endpoints_AreDisabled()
    {
        var client = _factory.CreateClient();

        var pharmRes = await client.PostAsJsonAsync("/api/core/auth/register-pharmacist", new
        {
            Email = "blocked.pharm@erp.local",
            PhoneNumber = "+201099990001",
            Password = "Password123!",
            FullName = "Blocked Pharm"
        }, TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.NotFound, pharmRes.StatusCode);

        var consultantRes = await client.PostAsJsonAsync("/api/core/auth/register-consultant", new
        {
            Email = "blocked.consultant@erp.local",
            PhoneNumber = "+201099990002",
            Password = "Password123!",
            FullName = "Blocked Consultant"
        }, TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.NotFound, consultantRes.StatusCode);
    }

    [Fact]
    public async Task Login_WithSeededSuperAdmin_Succeeds_And_VerifiesJwtClaims()
    {
        var client = _factory.CreateClient();
        var login = await TestAuthHelper.LoginAsync(client, "superadmin@erp.local", "Password123!");

        Assert.NotNull(login);
        Assert.Equal("SuperAdmin", login.Role);
        Assert.Null(login.TenantId);
        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));
    }

    [Fact]
    public async Task Login_WithSeededPatient_Succeeds_And_ReturnsClaims()
    {
        var client = _factory.CreateClient();

        var login = await TestAuthHelper.LoginAsync(client, "patient@erp.local", "Password123!");

        Assert.NotNull(login);
        Assert.False(string.IsNullOrWhiteSpace(login.Token));
        Assert.Equal("Patient", login.Role);
        Assert.NotNull(login.PatientId);
    }

    [Fact]
    public async Task Login_WithSeededPharmacist_Succeeds_And_VerifiesJwtClaims()
    {
        var client = _factory.CreateClient();

        var login = await TestAuthHelper.LoginAsync(client, "pharmacist@erp.local", "Password123!");

        Assert.NotNull(login);
        Assert.False(string.IsNullOrWhiteSpace(login.Token));
        Assert.Equal("Pharmacist", login.Role);
        Assert.NotNull(login.TenantId);
        Assert.Equal(Erp.Modules.Core.Data.CoreDbSeeder.DefaultTenantId, login.TenantId.Value);

        var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(login.Token);

        Assert.Equal(login.UserId.ToString(), jwt.Claims.First(c => c.Type == "sub").Value);
        Assert.Equal(login.TenantId.Value.ToString(), jwt.Claims.First(c => c.Type == "tenant_id").Value);
        Assert.Equal("Pharmacist", jwt.Claims.First(c => c.Type == System.Security.Claims.ClaimTypes.Role || c.Type == "role").Value);
    }

    [Fact]
    public async Task Login_WithInvalidPassword_ReturnsUnauthorized_WithUnifiedJsonBody()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/core/auth/login", new AuthEndpoints.LoginRequest(
            "patient@erp.local",
            "WrongPassword!"), TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var err = await response.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(err);
        Assert.False(err.Success);
        Assert.Equal(401, err.StatusCode);
        Assert.Equal("INVALID_CREDENTIALS", err.Code);
        Assert.False(string.IsNullOrWhiteSpace(err.Message));
    }

    [Fact]
    public async Task RegisterPatient_DuplicateEmail_ReturnsConflict()
    {
        var client = _factory.CreateClient();

        var jsonPayload = """
        {
          "email": "patient@erp.local",
          "phoneNumber": "+201099999999",
          "password": "Password123!",
          "fullName": "Duplicate Patient",
          "nationalId": "29999999999999",
          "dateOfBirth": "1990-01-01",
          "gender": "Female",
          "bloodType": "BPositive",
          "weightKg": 60.0,
          "heightCm": 165.0
        }
        """;

        var response = await client.PostAsync(
            "/api/core/auth/register-patient",
            new StringContent(jsonPayload, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var err = await response.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(err);
        Assert.False(err.Success);
        Assert.Equal(409, err.StatusCode);
        Assert.Equal("EMAIL_ALREADY_EXISTS", err.Code);
        Assert.Contains("email", err.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(err.Errors);
    }

    [Fact]
    public async Task RefreshToken_Rotation_IssuesNewTokens_And_RejectsReusedToken()
    {
        var client = _factory.CreateClient();
        var login = await TestAuthHelper.LoginAsync(client, "patient@erp.local", "Password123!");

        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(login.RefreshToken));
        Assert.Equal(login.Token, login.AccessToken);

        var refreshRes = await client.PostAsJsonAsync(
            "/api/core/auth/refresh",
            new AuthEndpoints.RefreshRequest(login.RefreshToken),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, refreshRes.StatusCode);

        var rotated = await refreshRes.Content.ReadFromJsonAsync<AuthEndpoints.RefreshResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(rotated);
        Assert.False(string.IsNullOrWhiteSpace(rotated.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(rotated.RefreshToken));
        Assert.NotEqual(login.RefreshToken, rotated.RefreshToken);
        Assert.Equal(login.UserId, rotated.UserId);
        Assert.Equal(login.PatientId, rotated.PatientId);

        // Reusing the old/rotated refresh token must fail with 401 INVALID_REFRESH_TOKEN
        var reuseRes = await client.PostAsJsonAsync(
            "/api/core/auth/refresh",
            new AuthEndpoints.RefreshRequest(login.RefreshToken),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Unauthorized, reuseRes.StatusCode);
        var err = await reuseRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(err);
        Assert.False(err.Success);
        Assert.Equal(401, err.StatusCode);
        Assert.Equal("INVALID_REFRESH_TOKEN", err.Code);
    }

    [Fact]
    public async Task Logout_RevokesActiveRefreshToken_And_RequiresAuth()
    {
        var anonymousClient = _factory.CreateClient();
        var unauthLogoutRes = await anonymousClient.PostAsync("/api/core/auth/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthLogoutRes.StatusCode);

        var login = await TestAuthHelper.LoginAsync(anonymousClient, "pharmacist@erp.local", "Password123!");
        var authedClient = TestAuthHelper.CreateAuthenticatedClient(_factory, login.AccessToken);

        var logoutRes = await authedClient.PostAsJsonAsync(
            "/api/core/auth/logout",
            new AuthEndpoints.LogoutRequest(login.RefreshToken),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, logoutRes.StatusCode);
        var logoutBody = await logoutRes.Content.ReadFromJsonAsync<AuthEndpoints.LogoutResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(logoutBody);
        Assert.True(logoutBody.Success);

        var refreshAfterLogoutRes = await anonymousClient.PostAsJsonAsync(
            "/api/core/auth/refresh",
            new AuthEndpoints.RefreshRequest(login.RefreshToken),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterLogoutRes.StatusCode);
        var err = await refreshAfterLogoutRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(err);
        Assert.Equal("INVALID_REFRESH_TOKEN", err.Code);

        // Also verify logout with no body revokes all active refresh tokens for the authenticated user
        var secondLogin = await TestAuthHelper.LoginAsync(anonymousClient, "pharmacist@erp.local", "Password123!");
        var secondAuthedClient = TestAuthHelper.CreateAuthenticatedClient(_factory, secondLogin.AccessToken);
        var blankLogoutRes = await secondAuthedClient.PostAsync("/api/core/auth/logout", null);
        Assert.Equal(HttpStatusCode.OK, blankLogoutRes.StatusCode);

        var refreshAfterBlankLogoutRes = await anonymousClient.PostAsJsonAsync(
            "/api/core/auth/refresh",
            new AuthEndpoints.RefreshRequest(secondLogin.RefreshToken),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterBlankLogoutRes.StatusCode);
    }

    [Fact]
    public async Task AuthEndpoints_ExceedingRateLimit_Returns429TooManyRequests()
    {
        using var rateLimitedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitLimit"] = "3",
                    ["RateLimiting:AuthWindowSeconds"] = "60"
                });
            });
        });

        var client = rateLimitedFactory.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            var okRes = await client.PostAsJsonAsync(
                "/api/core/auth/login",
                new AuthEndpoints.LoginRequest("nobody@erp.local", "wrong"),
                TestAuthHelper.JsonOptions);
            Assert.Equal(HttpStatusCode.Unauthorized, okRes.StatusCode);
        }

        var limitedRes = await client.PostAsJsonAsync(
            "/api/core/auth/login",
            new AuthEndpoints.LoginRequest("nobody@erp.local", "wrong"),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.TooManyRequests, limitedRes.StatusCode);
        Assert.Equal("application/json", limitedRes.Content.Headers.ContentType?.MediaType);

        var err = await limitedRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(err);
        Assert.False(err.Success);
        Assert.Equal(429, err.StatusCode);
        Assert.Equal("TOO_MANY_REQUESTS", err.Code);
    }
}
