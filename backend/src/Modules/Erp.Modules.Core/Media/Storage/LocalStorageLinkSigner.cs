using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Media.Storage;

// What a development signed link allows: one verb on one object until the expiry, like an S3 pre-signed URL.
public sealed record LocalStorageGrant(
    string Verb,
    string Key,
    string ContentType,
    long MaxSizeBytes,
    string? FileName,
    bool Inline,
    long ExpiresAtUnixSeconds);

// Development and test stand-in for S3 pre-signing: an HMAC-signed token instead of a SigV4 signature.
public sealed class LocalStorageLinkSigner
{
    private readonly byte[] _key;

    public LocalStorageLinkSigner(IOptions<FileStorageOptions> options)
    {
        var configured = options.Value.Local.SigningKey;
        _key = string.IsNullOrWhiteSpace(configured)
            ? RandomNumberGenerator.GetBytes(32)
            : Encoding.UTF8.GetBytes(configured);
    }

    public string Sign(LocalStorageGrant grant)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(grant);
        var signature = HMACSHA256.HashData(_key, payload);
        return $"{WebEncoders.Base64UrlEncode(payload)}.{WebEncoders.Base64UrlEncode(signature)}";
    }

    public LocalStorageGrant? Validate(string token, string verb, DateTimeOffset now)
    {
        var parts = token.Split('.');
        if (parts.Length != 2)
            return null;

        try
        {
            var payload = WebEncoders.Base64UrlDecode(parts[0]);
            var signature = WebEncoders.Base64UrlDecode(parts[1]);
            if (!CryptographicOperations.FixedTimeEquals(signature, HMACSHA256.HashData(_key, payload)))
                return null;

            var grant = JsonSerializer.Deserialize<LocalStorageGrant>(payload);
            if (grant is null ||
                !string.Equals(grant.Verb, verb, StringComparison.Ordinal) ||
                now.ToUnixTimeSeconds() > grant.ExpiresAtUnixSeconds)
            {
                return null;
            }

            return grant;
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return null;
        }
    }
}
