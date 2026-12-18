using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Erp.Modules.Consultations.Adapters.Video;

// Compact JWS signing (HS256 with a shared secret, RS256 with a private key and key id), which is all Jitsi token
// authentication and JaaS need. Only signing happens here; Jitsi and JaaS verify the tokens.
internal sealed class JitsiTokenSigner
{
    private readonly byte[]? _secret;
    private readonly RSA? _rsa;
    private readonly Lock _rsaLock = new();
    private readonly string _encodedHeader;

    private JitsiTokenSigner(byte[]? secret, RSA? rsa, string? keyId)
    {
        _secret = secret;
        _rsa = rsa;

        var header = new Dictionary<string, string> { ["alg"] = rsa is null ? "HS256" : "RS256", ["typ"] = "JWT" };
        if (keyId is not null)
            header["kid"] = keyId;
        _encodedHeader = Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(header));
    }

    public string Algorithm => _rsa is null ? "HS256" : "RS256";

    public static JitsiTokenSigner ForSecret(string secret)
        => new(Encoding.UTF8.GetBytes(secret), null, null);

    public static JitsiTokenSigner ForRsaKey(RSA rsa, string keyId)
        => new(null, rsa, keyId);

    public string Sign(IReadOnlyDictionary<string, object?> payload)
    {
        var signingInput = $"{_encodedHeader}.{Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(payload))}";
        var data = Encoding.ASCII.GetBytes(signingInput);

        byte[] signature;
        if (_rsa is null)
        {
            signature = HMACSHA256.HashData(_secret!, data);
        }
        else
        {
            lock (_rsaLock)
                signature = _rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }

        return $"{signingInput}.{Base64Url.EncodeToString(signature)}";
    }
}
