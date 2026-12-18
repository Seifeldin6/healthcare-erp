using System.Security.Cryptography;
using System.Text;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

public class RefreshToken : BaseEntity
{
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    // All tokens rotated from one login share a family; presenting a rotated token again revokes the family.
    public Guid FamilyId { get; private set; }
    public Guid? ReplacedByTokenId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    private RefreshToken() { }

    public bool IsActive =>
        !IsDeleted &&
        RevokedAtUtc is null &&
        ExpiresAtUtc > DateTimeOffset.UtcNow;

    public static (RefreshToken Entity, string RawToken) Create(Guid userId, int expiryDays = 30)
        => Create(userId, Guid.NewGuid(), expiryDays);

    public static (RefreshToken Entity, string RawToken) Create(Guid userId, Guid familyId, int expiryDays = 30)
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        var now = DateTimeOffset.UtcNow;
        var entity = new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = HashToken(rawToken),
            ExpiresAtUtc = now.AddDays(expiryDays),
            CreatedAtUtc = now
        };

        return (entity, rawToken);
    }

    public static string HashToken(string rawToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(bytes);
    }

    public void Revoke()
    {
        if (RevokedAtUtc is null)
            RevokedAtUtc = DateTimeOffset.UtcNow;
    }
}
