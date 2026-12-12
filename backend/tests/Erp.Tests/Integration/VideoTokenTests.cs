using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Erp.Modules.Consultations.Adapters;
using Erp.Modules.Consultations.Adapters.Video;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Erp.Tests.Integration;

// Real Jitsi JWTs: every key is generated here, and the end-meeting call goes to an in-memory handler (no network).
[Collection("IntegrationTests")]
public class VideoTokenTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public VideoTokenTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SelfHostedJitsi_IssuesRoomScopedShortLivedTokens_ToThePatientAndTheConsultantOnly()
    {
        var s = new ScenarioHelper(_factory);
        var consultant = await s.LoginAsync("consultant@erp.local");
        var otherConsultant = await s.LoginAsync("pharmacist@erp.local");
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        var patient = await s.RegisterPatientAsync();
        var otherPatient = await s.RegisterPatientAsync();
        var consultationId = await CreatePaidConsultationAsync(patient.Client, consultant);

        await ScenarioHelper.AssertErrorAsync(await JoinAsync(patient.Client, consultationId), HttpStatusCode.Conflict, "VIDEO_CALL_NOT_ACTIVE");
        await ScenarioHelper.AssertErrorAsync(await JoinAsync(consultant, consultationId), HttpStatusCode.Conflict, "VIDEO_CALL_NOT_ACTIVE");

        var started = await ReadAsync<ConsultationEndpoints.VideoJoinResponse>(await consultant.PostAsync($"/api/consultations/{consultationId}/start-video", null));
        var secret = _factory.Services.GetRequiredService<IConfiguration>()["Jitsi:AppSecret"]!;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));

        Assert.Equal("Jitsi", started.Provider);
        Assert.True(started.IsModerator);
        Assert.Equal(started.RoomName.ToLowerInvariant(), started.RoomName);
        Assert.DoesNotContain(consultationId.ToString("N"), started.RoomName);
        Assert.Equal("HS256", new JsonWebToken(started.Token).Alg);
        var consultantClaims = await ValidateAsync(started.Token, key, "healthcare-erp", "jitsi");
        Assert.Equal("*", consultantClaims.GetProperty("sub").GetString());
        Assert.Equal(started.RoomName, consultantClaims.GetProperty("room").GetString());
        Assert.Equal(ConsultationsDbSeeder.DefaultConsultantUserId.ToString(), User(consultantClaims).GetProperty("id").GetString());
        Assert.True(User(consultantClaims).GetProperty("moderator").GetBoolean());
        Assert.False(consultantClaims.GetProperty("context").GetProperty("features").GetProperty("recording").GetBoolean());
        var lifetime = consultantClaims.GetProperty("exp").GetInt64() - consultantClaims.GetProperty("iat").GetInt64();
        Assert.Equal(VideoConfiguration.DefaultTokenLifetimeMinutes * 60, lifetime);
        Assert.Equal(consultantClaims.GetProperty("exp").GetInt64(), started.TokenExpiresAtUtc.ToUnixTimeSeconds());

        var joined = await ReadAsync<ConsultationEndpoints.VideoJoinResponse>(await JoinAsync(patient.Client, consultationId));
        Assert.False(joined.IsModerator);
        Assert.Equal(started.VideoSessionId, joined.VideoSessionId);
        Assert.Equal(started.RoomName, joined.RoomName);
        Assert.Equal($"{_factory.VideoServerUrl}/{started.RoomName}", joined.JoinUrl);
        Assert.NotEqual(started.Token, joined.Token);
        var patientClaims = await ValidateAsync(joined.Token, key, "healthcare-erp", "jitsi");
        Assert.Equal(started.RoomName, patientClaims.GetProperty("room").GetString());
        Assert.Equal(patient.UserId.ToString(), User(patientClaims).GetProperty("id").GetString());
        Assert.StartsWith("Batch3 Patient", User(patientClaims).GetProperty("name").GetString());
        Assert.False(User(patientClaims).GetProperty("moderator").GetBoolean());

        // The consultant can fetch a fresh token for the same call (for example after the first one expired)
        var refreshed = await ReadAsync<ConsultationEndpoints.VideoJoinResponse>(await JoinAsync(consultant, consultationId));
        Assert.True(refreshed.IsModerator);
        Assert.Equal(started.RoomName, refreshed.RoomName);

        await ScenarioHelper.AssertErrorAsync(await JoinAsync(otherPatient.Client, consultationId), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await JoinAsync(otherConsultant, consultationId), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await JoinAsync(superAdmin, consultationId), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(HttpStatusCode.Unauthorized, (await JoinAsync(_factory.CreateClient(), consultationId)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await JoinAsync(patient.Client, Guid.NewGuid()), HttpStatusCode.NotFound, "CONSULTATION_NOT_FOUND");

        // The patient cannot start or end the call
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.PostAsync($"/api/consultations/{consultationId}/start-video", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.PostAsync($"/api/consultations/{consultationId}/end-video", null)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsync($"/api/consultations/{consultationId}/end-video", null)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await JoinAsync(patient.Client, consultationId), HttpStatusCode.Conflict, "VIDEO_CALL_NOT_ACTIVE");

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var audits = await coreDb.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == started.VideoSessionId.ToString())
            .ToListAsync();
        Assert.Contains(audits, a => a.ActionType == AuditActionType.StartVideoCall && a.UserId == ConsultationsDbSeeder.DefaultConsultantUserId);
        Assert.Contains(audits, a => a.ActionType == AuditActionType.JoinVideoCall && a.UserId == patient.UserId);
        Assert.Contains(audits, a => a.ActionType == AuditActionType.EndVideoCall);
        Assert.All(audits, a => Assert.DoesNotContain(started.Token, a.NewValuesJson ?? string.Empty));
        Assert.All(audits, a => Assert.DoesNotContain(joined.Token, a.NewValuesJson ?? string.Empty));
    }

    [Fact]
    public async Task Jaas_SignsRs256TokensWithTheKeyId_UnderTheAppIdRoom_AndDisablesRecording()
    {
        using var rsa = RSA.Create(2048);
        const string appId = "vpaas-magic-cookie-0123456789abcdef0123456789abcdef";
        const string keyId = appId + "/a1b2c3";
        await using var jaas = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Video:Provider"] = "JaaS",
                ["Video:TokenLifetimeMinutes"] = "3",
                ["JaaS:AppId"] = appId,
                ["JaaS:KeyId"] = keyId,
                // Environment-variable form: the PEM line breaks written as "\n"
                ["JaaS:PrivateKey"] = rsa.ExportPkcs8PrivateKeyPem().Replace("\n", "\\n", StringComparison.Ordinal)
            })));

        var s = new ScenarioHelper(jaas);
        var consultant = await s.LoginAsync("consultant@erp.local");
        var patient = await s.RegisterPatientAsync();
        var consultationId = await CreatePaidConsultationAsync(patient.Client, consultant);

        var started = await ReadAsync<ConsultationEndpoints.VideoJoinResponse>(await consultant.PostAsync($"/api/consultations/{consultationId}/start-video", null));
        var joined = await ReadAsync<ConsultationEndpoints.VideoJoinResponse>(await JoinAsync(patient.Client, consultationId));

        Assert.Equal("JaaS", started.Provider);
        Assert.Equal(VideoConfiguration.JaasDefaultServerUrl, started.ServerUrl);
        Assert.StartsWith(appId + "/consultation-", started.RoomName);
        Assert.Equal($"{VideoConfiguration.JaasDefaultServerUrl}/{started.RoomName}", started.JoinUrl);

        var key = new RsaSecurityKey(rsa.ExportParameters(false)) { KeyId = keyId };
        var header = new JsonWebToken(started.Token);
        Assert.Equal("RS256", header.Alg);
        Assert.Equal(keyId, header.Kid);

        var consultantClaims = await ValidateAsync(started.Token, key, "chat", "jitsi");
        Assert.Equal(appId, consultantClaims.GetProperty("sub").GetString());
        Assert.Equal(started.RoomName[(appId.Length + 1)..], consultantClaims.GetProperty("room").GetString());
        Assert.Equal("true", User(consultantClaims).GetProperty("moderator").GetString());
        var features = consultantClaims.GetProperty("context").GetProperty("features");
        foreach (var feature in new[] { "recording", "livestreaming", "transcription", "outbound-call" })
            Assert.False(features.GetProperty(feature).GetBoolean());
        Assert.Equal(3 * 60, consultantClaims.GetProperty("exp").GetInt64() - consultantClaims.GetProperty("iat").GetInt64());

        var patientClaims = await ValidateAsync(joined.Token, key, "chat", "jitsi");
        Assert.Equal("false", User(patientClaims).GetProperty("moderator").GetString());
        Assert.Equal(consultantClaims.GetProperty("room").GetString(), patientClaims.GetProperty("room").GetString());

        // A token signed by another key is not accepted by the JaaS key
        using var otherRsa = RSA.Create(2048);
        var wrong = await new JsonWebTokenHandler().ValidateTokenAsync(started.Token, Parameters(new RsaSecurityKey(otherRsa.ExportParameters(false)) { KeyId = keyId }, "chat", "jitsi"));
        Assert.False(wrong.IsValid);

        var detail = await patient.Client.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>($"/api/consultations/{consultationId}", TestAuthHelper.JsonOptions);
        Assert.Equal(started.RoomName, detail!.VideoSession!.RoomName);
        Assert.Equal(started.JoinUrl, detail.VideoSession.JoinUrl);
    }

    [Fact]
    public async Task SelfHostedJitsi_WithRsaKeys_EndsTheMeetingOnTheServer_AndToleratesAnUnreachableServer()
    {
        using var participantKey = RSA.Create(2048);
        using var systemKey = RSA.Create(2048);
        var endMeeting = new RecordingHandler();
        await using var selfHosted = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Video:ServerUrl"] = "https://video.clinic.test",
                ["Jitsi:AppSecret"] = string.Empty,
                ["Jitsi:AppId"] = "erp-video",
                ["Jitsi:KeyId"] = "erp-video/participants-1",
                ["Jitsi:PrivateKey"] = participantKey.ExportPkcs8PrivateKeyPem(),
                ["Jitsi:EndMeeting:Url"] = "http://prosody.internal:5280/end-meeting",
                ["Jitsi:EndMeeting:KeyId"] = "erp-video/system-1",
                ["Jitsi:EndMeeting:PrivateKey"] = systemKey.ExportRSAPrivateKeyPem()
            }));
            builder.ConfigureTestServices(services =>
                services.AddHttpClient(JitsiVideoProvider.EndMeetingHttpClientName).ConfigurePrimaryHttpMessageHandler(() => endMeeting));
        });

        var s = new ScenarioHelper(selfHosted);
        var consultant = await s.LoginAsync("consultant@erp.local");
        var patient = await s.RegisterPatientAsync();
        var consultationId = await CreatePaidConsultationAsync(patient.Client, consultant);

        var started = await ReadAsync<ConsultationEndpoints.VideoJoinResponse>(await consultant.PostAsync($"/api/consultations/{consultationId}/start-video", null));
        Assert.Equal("https://video.clinic.test", started.ServerUrl);
        Assert.Equal("erp-video/participants-1", new JsonWebToken(started.Token).Kid);
        await ValidateAsync(started.Token, new RsaSecurityKey(participantKey.ExportParameters(false)) { KeyId = "erp-video/participants-1" }, "erp-video", "jitsi");

        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsync($"/api/consultations/{consultationId}/end-video", null)).StatusCode);

        var request = Assert.Single(endMeeting.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("http://prosody.internal:5280/end-meeting", request.Uri.GetLeftPart(UriPartial.Path));
        Assert.Equal($"?conference={Uri.EscapeDataString(started.RoomName + "@muc.meet.jitsi")}", request.Uri.Query);
        Assert.Equal("erp-video/system-1", new JsonWebToken(request.BearerToken).Kid);
        var systemClaims = await ValidateAsync(request.BearerToken, new RsaSecurityKey(systemKey.ExportParameters(false)) { KeyId = "erp-video/system-1" }, "erp-video", "jitsi");
        Assert.False(systemClaims.TryGetProperty("room", out _));
        Assert.True(systemClaims.GetProperty("exp").GetInt64() - systemClaims.GetProperty("iat").GetInt64() <= 60);

        // A video server that fails does not fail the request: the end is already committed and no token is issued again
        endMeeting.Status = HttpStatusCode.InternalServerError;
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsync($"/api/consultations/{consultationId}/start-video", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsync($"/api/consultations/{consultationId}/end-video", null)).StatusCode);
        Assert.Equal(2, endMeeting.Requests.Count);
        await ScenarioHelper.AssertErrorAsync(await JoinAsync(patient.Client, consultationId), HttpStatusCode.Conflict, "VIDEO_CALL_NOT_ACTIVE");

        // Cancellation during a call closes the room too
        endMeeting.Status = HttpStatusCode.OK;
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsync($"/api/consultations/{consultationId}/start-video", null)).StatusCode);
        var cancel = await consultant.PostAsJsonAsync($"/api/consultations/{consultationId}/cancel", new ConsultationEndpoints.CancelConsultationRequest("Connection problems"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Equal(3, endMeeting.Requests.Count);
        await ScenarioHelper.AssertErrorAsync(await JoinAsync(patient.Client, consultationId), HttpStatusCode.Conflict, "VIDEO_CALL_NOT_ACTIVE");
    }

    [Fact]
    public async Task ConcurrentStarts_LeaveExactlyOneActiveSession()
    {
        var s = new ScenarioHelper(_factory);
        var consultant = await s.LoginAsync("consultant@erp.local");
        var patient = await s.RegisterPatientAsync();
        var consultationId = await CreatePaidConsultationAsync(patient.Client, consultant);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => consultant.PostAsync($"/api/consultations/{consultationId}/start-video", null)));
        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.OK);
        foreach (var conflict in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
            await ScenarioHelper.AssertErrorAsync(conflict, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        Assert.Equal(1, await db.VideoSessions.AsNoTracking().CountAsync(v => v.ConsultationId == consultationId && v.SessionStatus == VideoSessionStatus.Active));
    }

    [Fact]
    public void Configuration_RefusesUnsafeOrIncompleteVideoSettings_OutsideDevelopment()
    {
        using var rsa = RSA.Create(2048);
        var pem = rsa.ExportPkcs8PrivateKeyPem();
        using var weak = RSA.Create(1024);
        var strongSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        var jitsi = new Dictionary<string, string?> { ["Video:ServerUrl"] = "https://video.clinic.test", ["Jitsi:AppSecret"] = strongSecret };
        var jaas = new Dictionary<string, string?> { ["Video:Provider"] = "JaaS", ["JaaS:AppId"] = "vpaas-magic-cookie-x", ["JaaS:KeyId"] = "vpaas-magic-cookie-x/k1", ["JaaS:PrivateKey"] = pem };

        VideoConfiguration.Validate(Build(jitsi), isDevelopment: false);
        VideoConfiguration.Validate(Build(jaas), isDevelopment: false);

        AssertInvalid(With(jitsi, ("Video:Provider", "Zoom")), "Video:Provider");
        AssertInvalid(With(jitsi, ("Video:ServerUrl", "https://meet.jit.si")), "meet.jit.si");
        AssertInvalid(With(jitsi, ("Video:ServerUrl", "http://video.clinic.test")), "https");
        AssertInvalid(With(jitsi, ("Video:ServerUrl", "")), "Video:ServerUrl is required");
        AssertInvalid(With(jitsi, ("Jitsi:AppSecret", "")), "Jitsi:AppSecret is required");
        AssertInvalid(With(jitsi, ("Jitsi:AppSecret", "short-secret")), "at least");
        AssertInvalid(With(jitsi, ("Jitsi:PrivateKey", pem), ("Jitsi:KeyId", "k")), "not both");
        AssertInvalid(With(jitsi, ("Jitsi:AppSecret", ""), ("Jitsi:PrivateKey", pem)), "Jitsi:KeyId");
        AssertInvalid(With(jitsi, ("Video:TokenLifetimeMinutes", "0")), "Video:TokenLifetimeMinutes");
        AssertInvalid(With(jitsi, ("Video:TokenLifetimeMinutes", "61")), "Video:TokenLifetimeMinutes");
        AssertInvalid(With(jitsi, ("Jitsi:EndMeeting:Url", "http://prosody:5280/end-meeting")), "Jitsi:EndMeeting:PrivateKey");
        AssertInvalid(With(jaas, ("JaaS:PrivateKey", "")), "JaaS:PrivateKey");
        AssertInvalid(With(jaas, ("JaaS:KeyId", "other-app/k1")), "JaaS:KeyId");
        AssertInvalid(With(jaas, ("JaaS:AppId", "")), "JaaS:AppId");
        AssertInvalid(With(jaas, ("JaaS:PrivateKey", weak.ExportPkcs8PrivateKeyPem())), "2048");
        AssertInvalid(With(jaas, ("JaaS:PrivateKey", rsa.ExportSubjectPublicKeyInfoPem())), "not a valid");
        AssertInvalid(With(jaas, ("JaaS:PrivateKey", "not a key")), "not a valid");
        AssertInvalid(With(jaas, ("JaaS:PrivateKey", ""), ("JaaS:PrivateKeyPath", "/nonexistent/jaas.pem")), "does not exist");

        // Development: public meet.jit.si and plain http are allowed, and a missing secret becomes a random per-process one
        var development = Build(new Dictionary<string, string?> { ["Video:ServerUrl"] = "http://localhost:8000" });
        VideoConfiguration.Validate(development, isDevelopment: true);
        Assert.True(development["Jitsi:AppSecret"]!.Length >= VideoConfiguration.MinimumSecretLength);
        VideoConfiguration.Validate(Build(new Dictionary<string, string?> { ["Video:ServerUrl"] = "https://meet.jit.si" }), isDevelopment: true);
    }

    private static void AssertInvalid(Dictionary<string, string?> settings, string expected)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VideoConfiguration.Validate(Build(settings), isDevelopment: false));
        Assert.Contains(expected, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE KEY", ex.Message, StringComparison.Ordinal);
    }

    private static Dictionary<string, string?> With(Dictionary<string, string?> baseSettings, params (string Key, string? Value)[] changes)
    {
        var copy = new Dictionary<string, string?>(baseSettings);
        foreach (var (k, v) in changes)
            copy[k] = v;
        return copy;
    }

    private static IConfigurationRoot Build(Dictionary<string, string?> settings)
        => new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

    private static JsonElement User(JsonElement claims) => claims.GetProperty("context").GetProperty("user");

    private static TokenValidationParameters Parameters(SecurityKey key, string issuer, string audience) => new()
    {
        ValidIssuer = issuer,
        ValidAudience = audience,
        IssuerSigningKey = key,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        ClockSkew = TimeSpan.Zero
    };

    private static async Task<JsonElement> ValidateAsync(string token, SecurityKey key, string issuer, string audience)
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, Parameters(key, issuer, audience));
        Assert.True(result.IsValid, result.Exception?.Message);
        using var payload = JsonDocument.Parse(Base64Url.DecodeFromChars(token.Split('.')[1]));
        return payload.RootElement.Clone();
    }

    private static Task<HttpResponseMessage> JoinAsync(HttpClient client, Guid consultationId)
        => client.PostAsync($"/api/consultations/{consultationId}/join-video", null);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Expected 200, got {(int)response.StatusCode}: {text}");
        return JsonSerializer.Deserialize<T>(text, TestAuthHelper.JsonOptions)!;
    }

    private static async Task<Guid> CreatePaidConsultationAsync(HttpClient patientClient, HttpClient consultantClient)
    {
        var create = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Recurring dizziness when standing up", true),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var consultation = (await create.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions))!;

        var accept = await consultantClient.PostAsJsonAsync($"/api/consultations/{consultation.Id}/accept", new ConsultationEndpoints.AcceptConsultationRequest(null), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        var pay = await patientClient.PostAsJsonAsync("/api/core/payments/checkout", new PaymentEndpoints.PaymentCheckoutRequest(consultation.Id, consultation.AgreedFeeAmount), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, pay.StatusCode);
        return consultation.Id;
    }

    private sealed record RecordedRequest(HttpMethod Method, Uri Uri, string BearerToken);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public ConcurrentQueue<RecordedRequest> Queue { get; } = new();

        public IReadOnlyList<RecordedRequest> Requests => Queue.ToArray();

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Queue.Enqueue(new RecordedRequest(request.Method, request.RequestUri!, request.Headers.Authorization?.Parameter ?? string.Empty));
            return Task.FromResult(new HttpResponseMessage(Status));
        }
    }
}
