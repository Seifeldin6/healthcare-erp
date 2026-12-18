using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace Erp.Modules.Core.Services.Security;

// Keyed HMAC-SHA256 of identity numbers (national ID, passport), stored next to their AES-GCM ciphertext so exact search,
// uniqueness and duplicate detection work without decrypting. The key (Encryption:LookupHashKey, base64 32 bytes) is
// separate from the field encryption key: either one alone reveals nothing. Each purpose is hashed in its own domain, so a
// national ID and a passport number with the same characters never collide.
public sealed class LookupHasher
{
    public const string KeySetting = "Encryption:LookupHashKey";

    private const int KeySize = 32;

    private readonly byte[] _key;

    public LookupHasher(IConfiguration configuration)
    {
        _key = FieldEncryptor.DecodeKey(configuration[KeySetting], KeySetting);
    }

    public byte[] Hash(string purpose, string normalizedValue)
        => HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(purpose + "\u001f" + normalizedValue));

    // Outside Development a missing, malformed, short or all-equal key, or one equal to the field encryption key, stops
    // startup. In Development a missing key is replaced by a random per-process key: hashes written before a restart no
    // longer match, so exact search and duplicate checks miss those rows until the key is set (user-secrets).
    public static void ResolveKey(IConfiguration configuration, bool isDevelopment)
    {
        var configured = configuration[KeySetting];
        if (string.IsNullOrWhiteSpace(configured))
        {
            if (!isDevelopment)
                throw new InvalidOperationException($"{KeySetting} is required outside Development. Set a base64 32-byte key through the Encryption__LookupHashKey environment variable or user-secrets.");
            configuration[KeySetting] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(KeySize));
            return;
        }

        var key = FieldEncryptor.DecodeKey(configured, KeySetting);
        if (configuration[FieldEncryptor.KeySetting] is { Length: > 0 } fieldKey &&
            CryptographicOperations.FixedTimeEquals(key, FieldEncryptor.DecodeKey(fieldKey, FieldEncryptor.KeySetting)))
        {
            throw new InvalidOperationException($"{KeySetting} must be a different key from {FieldEncryptor.KeySetting}.");
        }
    }
}
