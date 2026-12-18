using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Erp.SharedKernel.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Erp.Modules.Core.Services.Notifications;

// Firebase Cloud Messaging HTTP v1 (free; covers Android, iOS through APNs, and web). The message carries a generic
// title and the notification type and id only. Authentication is the service-account OAuth flow with a signed JWT.
public sealed class FcmPushNotificationSender : IPushNotificationSender
{
    private const string Scope = "https://www.googleapis.com/auth/firebase.messaging";
    private const string DefaultTokenUri = "https://oauth2.googleapis.com/token";

    private readonly HttpClient _http;
    private readonly FcmOptions _options;
    private readonly ILogger<FcmPushNotificationSender> _logger;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private ServiceAccount? _account;
    private string? _accessToken;
    private DateTimeOffset _accessTokenExpiresAt;

    public FcmPushNotificationSender(HttpClient http, IOptions<NotificationOptions> options, ILogger<FcmPushNotificationSender> logger)
    {
        _http = http;
        _options = options.Value.Fcm;
        _logger = logger;
        _http.Timeout = TimeSpan.FromSeconds(Math.Max(1, _options.TimeoutSeconds));
    }

    private sealed record ServiceAccount(string ClientEmail, string PrivateKey, string TokenUri);

    public async Task<DeliveryResult> SendAsync(PushTarget target, string title, string type, Guid notificationId, CancellationToken ct = default)
    {
        string accessToken;
        try
        {
            accessToken = await GetAccessTokenAsync(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or CryptographicException or JsonException)
        {
            _logger.LogWarning(ex, "FCM authentication failed.");
            return DeliveryResult.Failed("PROVIDER_AUTH", retryable: true);
        }

        var message = new
        {
            message = new
            {
                token = target.Token,
                notification = new { title },
                data = new Dictionary<string, string> { ["type"] = type, ["notificationId"] = notificationId.ToString() },
                android = new { priority = "high" },
                apns = new { headers = new Dictionary<string, string> { ["apns-priority"] = "10" } }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_options.ApiBaseUrl.TrimEnd('/')}/v1/projects/{Uri.EscapeDataString(_options.ProjectId!)}/messages:send")
        {
            Content = JsonContent.Create(message)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "FCM request failed.");
            return DeliveryResult.Failed("PROVIDER_UNAVAILABLE", retryable: true);
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                var body = await TryReadAsync(response, ct);
                return DeliveryResult.Sent(body?.RootElement.TryGetProperty("name", out var name) == true ? name.GetString() : null);
            }

            var status = ErrorStatus(await TryReadAsync(response, ct));
            if (response.StatusCode == HttpStatusCode.NotFound || status is "UNREGISTERED" or "INVALID_ARGUMENT")
                return DeliveryResult.Invalid("PUSH_TOKEN_INVALID");

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _accessToken = null;
                return DeliveryResult.Failed("PROVIDER_AUTH", retryable: true);
            }

            var retryable = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
            return DeliveryResult.Failed(retryable ? "PROVIDER_UNAVAILABLE" : "PROVIDER_REJECTED", retryable);
        }
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken ct)
    {
        if (_accessToken is not null && _accessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
            return _accessToken;

        await _tokenLock.WaitAsync(ct);
        try
        {
            if (_accessToken is not null && _accessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
                return _accessToken;

            var account = _account ??= await LoadAccountAsync(ct);
            using var rsa = RSA.Create();
            rsa.ImportFromPem(account.PrivateKey);
            var now = DateTime.UtcNow;
            var jwt = new JwtSecurityToken(
                issuer: account.ClientEmail,
                audience: account.TokenUri,
                claims: [new System.Security.Claims.Claim("scope", Scope)],
                notBefore: now,
                expires: now.AddMinutes(55),
                signingCredentials: new SigningCredentials(new RsaSecurityKey(rsa), SecurityAlgorithms.RsaSha256) { CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false } });
            var assertion = new JwtSecurityTokenHandler().WriteToken(jwt);

            using var response = await _http.PostAsync(account.TokenUri, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = assertion
            }), ct);
            response.EnsureSuccessStatusCode();

            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            _accessToken = body.RootElement.GetProperty("access_token").GetString()
                ?? throw new InvalidOperationException("The token response has no access token.");
            var lifetime = body.RootElement.TryGetProperty("expires_in", out var expires) ? expires.GetInt32() : 3600;
            _accessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(lifetime);
            return _accessToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private async Task<ServiceAccount> LoadAccountAsync(CancellationToken ct)
    {
        var json = !string.IsNullOrWhiteSpace(_options.ServiceAccountJson)
            ? _options.ServiceAccountJson
            : await File.ReadAllTextAsync(_options.ServiceAccountJsonPath!, ct);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new ServiceAccount(
            root.GetProperty("client_email").GetString() ?? throw new InvalidOperationException("The service account has no client_email."),
            root.GetProperty("private_key").GetString() ?? throw new InvalidOperationException("The service account has no private_key."),
            root.TryGetProperty("token_uri", out var uri) && uri.GetString() is { Length: > 0 } tokenUri ? tokenUri : DefaultTokenUri);
    }

    private static async Task<JsonDocument?> TryReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ErrorStatus(JsonDocument? body)
        => body is not null &&
           body.RootElement.TryGetProperty("error", out var error) &&
           error.ValueKind == JsonValueKind.Object &&
           error.TryGetProperty("status", out var status)
            ? status.GetString()
            : null;
}
