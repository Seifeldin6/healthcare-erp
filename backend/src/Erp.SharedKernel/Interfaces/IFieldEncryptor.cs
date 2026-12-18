namespace Erp.SharedKernel.Interfaces;

// Ciphertext is nonce, tag and encrypted bytes; KeyId names the key that encrypted it, so keys can be rotated.
public sealed record EncryptedValue(byte[] Ciphertext, string KeyId);

// Encrypts sensitive fields at rest (consultant payout account details; patients' national ids and passport numbers).
public interface IFieldEncryptor
{
    EncryptedValue Encrypt(string plaintext);

    // Throws when the key id is unknown or the value was tampered with.
    string Decrypt(EncryptedValue value);
}
