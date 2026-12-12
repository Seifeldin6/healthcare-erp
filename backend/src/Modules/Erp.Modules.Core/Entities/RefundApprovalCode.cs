using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

// A short-lived, single-use code that lets Reception approve one specific refund: a gateway payment, a desk refund of a
// booking, or a deposit refund of an exact amount (RefundApprovalTargets). Only the hash is stored.
public class RefundApprovalCode : BaseEntity
{
    public const int LifetimeMinutes = 5;
    public const int MaxFailedAttempts = 5;

    public Guid TenantId { get; private set; }
    public string TargetType { get; private set; } = string.Empty;
    public Guid TargetId { get; private set; }
    public decimal? Amount { get; private set; }
    public string CodeHash { get; private set; } = string.Empty;
    public Guid IssuedByUserId { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? UsedAtUtc { get; private set; }
    public Guid? UsedByUserId { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public int FailedAttempts { get; private set; }

    private RefundApprovalCode() { }

    public static RefundApprovalCode Create(
        Guid tenantId,
        string targetType,
        Guid targetId,
        decimal? amount,
        string codeHash,
        Guid issuedByUserId,
        DateTimeOffset issuedAtUtc)
    {
        return new RefundApprovalCode
        {
            TenantId = tenantId,
            TargetType = targetType,
            TargetId = targetId,
            Amount = amount,
            CodeHash = codeHash,
            IssuedByUserId = issuedByUserId,
            ExpiresAtUtc = issuedAtUtc.AddMinutes(LifetimeMinutes),
            CreatedAt = issuedAtUtc,
            UpdatedAt = issuedAtUtc
        };
    }
}
