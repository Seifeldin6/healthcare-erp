using System.Security.Cryptography;
using System.Text;
using Erp.SharedKernel.Interfaces;
using Microsoft.Extensions.Configuration;

namespace Erp.Modules.Core.Services.Security;

// AES-256-GCM field encryption. The current key is Encryption:FieldKey (base64, 32 bytes) with id Encryption:FieldKeyId;
// keys retired by a rotation stay readable under Encryption:RetiredFieldKeys:<id>. Stored value: nonce (12) | tag (16) | ciphertext.
public sealed class FieldEncryptor : IFieldEncryptor
{
    public const string KeySetting = "Encryption:FieldKey";
    public const string KeyIdSetting = "Encryption:FieldKeyId";
    public const string RetiredKeysSection = "Encryption:RetiredFieldKeys";
    public const string DefaultKeyId = "k1";

    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;

    private readonly string _currentKeyId;
    private readonly Dictionary<string, byte[]> _keys;

    public FieldEncryptor(IConfiguration configuration)
    {
        _currentKeyId = CurrentKeyId(configuration);
        _keys = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [_currentKeyId] = DecodeKey(configuration[KeySetting], KeySetting)
        };
        foreach (var retired in configuration.GetSection(RetiredKeysSection).GetChildren())
            _keys.TryAdd(retired.Key, DecodeKey(retired.Value, $"{RetiredKeysSection}:{retired.Key}"));
    }

    public EncryptedValue Encrypt(string plaintext)
    {
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var output = new byte[NonceSize + TagSize + plain.Length];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_keys[_currentKeyId], TagSize);
        aes.Encrypt(nonce, plain, output.AsSpan(NonceSize + TagSize), output.AsSpan(NonceSize, TagSize));
        return new EncryptedValue(output, _currentKeyId);
    }

    public string Decrypt(EncryptedValue value)
    {
        if (!_keys.TryGetValue(value.KeyId, out var key))
            throw new CryptographicException($"No field encryption key with id '{value.KeyId}' is configured.");
        if (value.Ciphertext.Length < NonceSize + TagSize)
            throw new CryptographicException("The encrypted value is too short.");

        var data = value.Ciphertext.AsSpan();
        var plain = new byte[data.Length - NonceSize - TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(data[..NonceSize], data[(NonceSize + TagSize)..], data.Slice(NonceSize, TagSize), plain);
        return Encoding.UTF8.GetString(plain);
    }

    // Outside Development a missing, malformed, short or all-zero key stops startup. In Development a missing key is
    // replaced by a random per-process key: values encrypted before a restart can no longer be read (payouts to such an
    // account fail safely, before any money moves).
    public static void ResolveKey(IConfiguration configuration, bool isDevelopment)
    {
        var configured = configuration[KeySetting];
        if (string.IsNullOrWhiteSpace(configured))
        {
            if (!isDevelopment)
                throw new InvalidOperationException($"{KeySetting} is required outside Development. Set a base64 32-byte key through the Encryption__FieldKey environment variable or user-secrets.");
            configuration[KeySetting] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(KeySize));
            return;
        }

        DecodeKey(configured, KeySetting);
        if (CurrentKeyId(configuration).Length > 32)
            throw new InvalidOperationException($"{KeyIdSetting} must be at most 32 characters.");
        foreach (var retired in configuration.GetSection(RetiredKeysSection).GetChildren())
            DecodeKey(retired.Value, $"{RetiredKeysSection}:{retired.Key}");
    }

    private static string CurrentKeyId(IConfiguration configuration)
        => string.IsNullOrWhiteSpace(configuration[KeyIdSetting]) ? DefaultKeyId : configuration[KeyIdSetting]!.Trim();

    internal static byte[] DecodeKey(string? value, string setting)
    {
        byte[] key;
        try
        {
            key = Convert.FromBase64String(value ?? string.Empty);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{setting} must be a base64-encoded 32-byte key.");
        }

        if (key.Length != KeySize)
            throw new InvalidOperationException($"{setting} must be a base64-encoded 32-byte key.");
        if (key.All(b => b == key[0]))
            throw new InvalidOperationException($"{setting} is not a random key.");
        return key;
    }
}
