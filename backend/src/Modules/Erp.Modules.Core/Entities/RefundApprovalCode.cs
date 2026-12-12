using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

// A short-lived, single-use code that lets Reception approve one specific refund. Only the hash is stored.
public class RefundApprovalCode : BaseEntity
{
    public const int LifetimeMinutes = 5;
    public const int MaxFailedAttempts = 5;

    public Guid TenantId { get; private set; }
    public Guid PaymentId { get; private set; }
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
        Guid paymentId,
        string codeHash,
        Guid issuedByUserId,
        DateTimeOffset issuedAtUtc)
    {
        return new RefundApprovalCode
        {
            TenantId = tenantId,
            PaymentId = paymentId,
            CodeHash = codeHash,
            IssuedByUserId = issuedByUserId,
            ExpiresAtUtc = issuedAtUtc.AddMinutes(LifetimeMinutes),
            CreatedAt = issuedAtUtc,
            UpdatedAt = issuedAtUtc
        };
    }
}
