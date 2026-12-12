using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Erp.Modules.Core.Services.Security;
using Erp.SharedKernel.Interfaces;

namespace Erp.Modules.Core.Services.PatientRegistry;

// An identity number at rest: AES-GCM ciphertext with its key id, the keyed lookup hash, and the last four characters for
// masked display (the desk shows "**********4567" without decrypting).
public sealed record ProtectedIdentifier(byte[] Ciphertext, string KeyId, byte[] LookupHash, string Last4);

// National IDs and passport numbers are never stored in plaintext (owner decision, task 15b). Exact search, uniqueness and
// duplicate detection use the keyed hash; only the patient's own profile decrypts the number.
public sealed partial class PatientIdentityProtector
{
    private const string NationalIdPurpose = "national-id";
    private const string PassportPurpose = "passport";

    private readonly IFieldEncryptor _encryptor;
    private readonly LookupHasher _hasher;

    public PatientIdentityProtector(IFieldEncryptor encryptor, LookupHasher hasher)
    {
        _encryptor = encryptor;
        _hasher = hasher;
    }

    // Spaces, dashes and letter case never make two numbers different.
    public static string Normalize(string? raw)
        => new string((raw ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray()).ToUpperInvariant();

    public static string NormalizeNationality(string? raw) => (raw ?? string.Empty).Trim().ToUpperInvariant();

    // ISO 3166-1 alpha-2. Egyptians register with the national ID, so EG is not a passport nationality here.
    public static bool IsForeignNationality(string nationality) => NationalityPattern().IsMatch(nationality) && nationality != "EG";

    // 5 to 20 letters and digits after normalization (passport formats differ by country).
    public static bool IsValidPassportNumber(string normalized) => PassportPattern().IsMatch(normalized);

    public byte[] NationalIdHash(string normalized) => _hasher.Hash(NationalIdPurpose, normalized);

    public byte[] PassportHash(string nationality, string normalized) => _hasher.Hash(PassportPurpose, nationality + ":" + normalized);

    public ProtectedIdentifier ProtectNationalId(string normalized) => Protect(normalized, NationalIdHash(normalized));

    public ProtectedIdentifier ProtectPassport(string nationality, string normalized) => Protect(normalized, PassportHash(nationality, normalized));

    // Null when the value cannot be decrypted (for example a Development key that changed after a restart).
    public string? TryReveal(byte[]? ciphertext, string? keyId)
    {
        if (ciphertext is null || keyId is null)
            return null;

        try
        {
            return _encryptor.Decrypt(new EncryptedValue(ciphertext, keyId));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public static string? MaskNationalId(string? last4) => last4 is null ? null : new string('*', 10) + last4;

    public static string? MaskPassport(string? last4) => last4 is null ? null : new string('*', 4) + last4;

    private ProtectedIdentifier Protect(string normalized, byte[] hash)
    {
        var encrypted = _encryptor.Encrypt(normalized);
        return new ProtectedIdentifier(encrypted.Ciphertext, encrypted.KeyId, hash, normalized.Length > 4 ? normalized[^4..] : string.Empty);
    }

    [GeneratedRegex("^[A-Z]{2}$")]
    private static partial Regex NationalityPattern();

    [GeneratedRegex("^[A-Z0-9]{5,20}$")]
    private static partial Regex PassportPattern();
}
