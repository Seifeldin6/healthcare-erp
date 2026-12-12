using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;

namespace Erp.Modules.Consultations.Adapters.Video;

public enum VideoProviderMode
{
    Jitsi,
    JaaS
}

internal sealed record EndMeetingSettings(Uri Url, string MucDomain, string Issuer, string Audience, JitsiTokenSigner Signer);

internal sealed record JitsiSettings(string ServerUrl, string AppId, string Audience, string Subject, JitsiTokenSigner Signer, EndMeetingSettings? EndMeeting);

internal sealed record JaasSettings(string ServerUrl, string AppId, JitsiTokenSigner Signer);

internal sealed record VideoSettings(VideoProviderMode Mode, TimeSpan TokenLifetime, JitsiSettings? Jitsi, JaasSettings? Jaas);

// Reads and validates the Video, Jitsi and JaaS sections. Startup calls Validate, so a deployment with a missing or weak
// signing key, an unknown mode, or public meet.jit.si outside Development never starts.
public static class VideoConfiguration
{
    public const int MinimumSecretLength = 32;
    public const int MinimumRsaKeyBits = 2048;
    public const int DefaultTokenLifetimeMinutes = 10;
    public const int MaximumTokenLifetimeMinutes = 60;
    public const string JaasDefaultServerUrl = "https://8x8.vc";
    public const string PublicJitsiHost = "meet.jit.si";

    public static void Validate(IConfiguration configuration, bool isDevelopment) => Load(configuration, isDevelopment);

    internal static VideoSettings Load(IConfiguration configuration, bool isDevelopment)
    {
        var modeText = configuration["Video:Provider"];
        VideoProviderMode mode;
        if (string.IsNullOrWhiteSpace(modeText))
            mode = VideoProviderMode.Jitsi;
        else if (!Enum.TryParse(modeText.Trim(), ignoreCase: true, out mode) || !Enum.IsDefined(mode))
            throw new InvalidOperationException("Video:Provider must be Jitsi (self-hosted Jitsi with JWT authentication) or JaaS.");

        var lifetimeMinutes = DefaultTokenLifetimeMinutes;
        if (configuration["Video:TokenLifetimeMinutes"] is { Length: > 0 } lifetimeText &&
            (!int.TryParse(lifetimeText, out lifetimeMinutes) || lifetimeMinutes < 1 || lifetimeMinutes > MaximumTokenLifetimeMinutes))
        {
            throw new InvalidOperationException($"Video:TokenLifetimeMinutes must be between 1 and {MaximumTokenLifetimeMinutes}.");
        }

        var lifetime = TimeSpan.FromMinutes(lifetimeMinutes);
        return mode == VideoProviderMode.JaaS
            ? new VideoSettings(mode, lifetime, null, LoadJaas(configuration, isDevelopment))
            : new VideoSettings(mode, lifetime, LoadJitsi(configuration, isDevelopment), null);
    }

    private static JitsiSettings LoadJitsi(IConfiguration configuration, bool isDevelopment)
    {
        var secret = configuration["Jitsi:AppSecret"];
        var hasKey = HasPem(configuration, "Jitsi");
        if (!string.IsNullOrWhiteSpace(secret) && hasKey)
            throw new InvalidOperationException("Configure either Jitsi:AppSecret (HS256) or Jitsi:PrivateKey with Jitsi:KeyId (RS256), not both.");

        JitsiTokenSigner signer;
        if (hasKey)
        {
            signer = JitsiTokenSigner.ForRsaKey(ReadRsaKey(configuration, "Jitsi"), Required(configuration, "Jitsi:KeyId"));
        }
        else
        {
            if (string.IsNullOrWhiteSpace(secret))
            {
                if (!isDevelopment)
                    throw new InvalidOperationException("Jitsi:AppSecret is required outside Development (or Jitsi:PrivateKey with Jitsi:KeyId). Set it through the Jitsi__AppSecret environment variable or user-secrets.");

                // Development JWT mode: a random per-process secret, so tokens are real JWTs but nothing secret is committed.
                secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
                configuration["Jitsi:AppSecret"] = secret;
            }

            if (secret.Length < MinimumSecretLength)
                throw new InvalidOperationException($"Jitsi:AppSecret must be at least {MinimumSecretLength} characters long.");

            signer = JitsiTokenSigner.ForSecret(secret);
        }

        var serverUrl = ServerUrl(configuration["Video:ServerUrl"], "Video:ServerUrl", isDevelopment);
        if (!isDevelopment && string.Equals(new Uri(serverUrl).Host, PublicJitsiHost, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Video:ServerUrl must not be public meet.jit.si outside Development: it does not enforce this platform's tokens. Use a self-hosted Jitsi with JWT authentication, or JaaS.");

        var appId = Optional(configuration, "Jitsi:AppId") ?? "healthcare-erp";
        return new JitsiSettings(
            serverUrl,
            appId,
            Optional(configuration, "Jitsi:Audience") ?? "jitsi",
            Optional(configuration, "Jitsi:Subject") ?? "*",
            signer,
            LoadEndMeeting(configuration, appId));
    }

    private static EndMeetingSettings? LoadEndMeeting(IConfiguration configuration, string appId)
    {
        var url = Optional(configuration, "Jitsi:EndMeeting:Url");
        if (url is null)
            return null;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("Jitsi:EndMeeting:Url must be an absolute http or https URL.");

        if (!HasPem(configuration, "Jitsi:EndMeeting"))
            throw new InvalidOperationException("Jitsi:EndMeeting:PrivateKey (or Jitsi:EndMeeting:PrivateKeyPath) is required when Jitsi:EndMeeting:Url is set.");

        return new EndMeetingSettings(
            uri,
            Optional(configuration, "Jitsi:EndMeeting:MucDomain") ?? "muc.meet.jitsi",
            Optional(configuration, "Jitsi:EndMeeting:Issuer") ?? appId,
            Optional(configuration, "Jitsi:EndMeeting:Audience") ?? "jitsi",
            JitsiTokenSigner.ForRsaKey(ReadRsaKey(configuration, "Jitsi:EndMeeting"), Required(configuration, "Jitsi:EndMeeting:KeyId")));
    }

    private static JaasSettings LoadJaas(IConfiguration configuration, bool isDevelopment)
    {
        var appId = Required(configuration, "JaaS:AppId");
        var keyId = Required(configuration, "JaaS:KeyId");
        if (!keyId.StartsWith(appId + "/", StringComparison.Ordinal))
            throw new InvalidOperationException("JaaS:KeyId must be the full key id from the JaaS console, starting with JaaS:AppId followed by '/'.");

        if (!HasPem(configuration, "JaaS"))
            throw new InvalidOperationException("JaaS:PrivateKey (or JaaS:PrivateKeyPath) is required when Video:Provider is JaaS.");

        var serverUrl = ServerUrl(Optional(configuration, "JaaS:ServerUrl") ?? JaasDefaultServerUrl, "JaaS:ServerUrl", isDevelopment);
        return new JaasSettings(serverUrl, appId, JitsiTokenSigner.ForRsaKey(ReadRsaKey(configuration, "JaaS"), keyId));
    }

    private static string ServerUrl(string? value, string key, bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"{key} is required: the base URL of the video server.");

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(isDevelopment && uri.Scheme == Uri.UriSchemeHttp)))
        {
            throw new InvalidOperationException($"{key} must be an absolute https URL.");
        }

        return value.Trim().TrimEnd('/');
    }

    private static bool HasPem(IConfiguration configuration, string section)
        => !string.IsNullOrWhiteSpace(configuration[$"{section}:PrivateKey"]) || !string.IsNullOrWhiteSpace(configuration[$"{section}:PrivateKeyPath"]);

    // The key comes inline (PEM; "\n" escapes allowed for environment variables) or from a file such as a Docker secret.
    // Error messages name the setting only, never any key material.
    private static RSA ReadRsaKey(IConfiguration configuration, string section)
    {
        var inline = configuration[$"{section}:PrivateKey"];
        string pem;
        if (!string.IsNullOrWhiteSpace(inline))
        {
            pem = inline.Replace("\\n", "\n", StringComparison.Ordinal);
        }
        else
        {
            var path = configuration[$"{section}:PrivateKeyPath"]!;
            if (!File.Exists(path))
                throw new InvalidOperationException($"{section}:PrivateKeyPath points to a file that does not exist.");
            pem = File.ReadAllText(path);
        }

        var rsa = RSA.Create();
        try
        {
            rsa.ImportFromPem(pem);
            // A public key alone imports fine but cannot sign.
            rsa.ExportParameters(includePrivateParameters: true);
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException)
        {
            rsa.Dispose();
            throw new InvalidOperationException($"{section}:PrivateKey is not a valid PEM-encoded RSA private key.");
        }

        if (rsa.KeySize < MinimumRsaKeyBits)
        {
            rsa.Dispose();
            throw new InvalidOperationException($"{section}:PrivateKey must be an RSA key of at least {MinimumRsaKeyBits} bits.");
        }

        return rsa;
    }

    private static string Required(IConfiguration configuration, string key)
        => Optional(configuration, key) ?? throw new InvalidOperationException($"{key} is required for the configured video provider.");

    private static string? Optional(IConfiguration configuration, string key)
        => configuration[key] is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}
