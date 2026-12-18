using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

public class Payment : BaseEntity
{
    public Guid PatientId { get; private set; }
    public Guid? TenantId { get; private set; }
    public Guid? ProviderUserId { get; private set; }
    public Guid ReferenceEntityId { get; private set; }
    public string ReferenceModule { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "EGP";
    public string GatewayProvider { get; private set; } = string.Empty;
    public string? GatewayTransactionId { get; private set; }
    public PaymentStatus Status { get; private set; } = PaymentStatus.Pending;
    public string? RefundReferenceId { get; private set; }
    public string? RefundReason { get; private set; }
    public DateTimeOffset? RefundedAtUtc { get; private set; }
    public Guid? RefundApprovedByUserId { get; private set; }
    public string? ManualReviewReason { get; private set; }
    public uint RowVersion { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PaidAtUtc { get; private set; }

    private Payment() { }

    public static Payment Create(
        Guid patientId,
        Guid? tenantId,
        Guid referenceEntityId,
        string referenceModule,
        decimal amount,
        string currency,
        string gatewayProvider,
        string? gatewayTransactionId,
        Guid? providerUserId = null)
    {
        return new Payment
        {
            PatientId = patientId,
            TenantId = tenantId,
            ProviderUserId = providerUserId,
            ReferenceEntityId = referenceEntityId,
            ReferenceModule = referenceModule,
            Amount = amount,
            Currency = currency,
            GatewayProvider = gatewayProvider,
            GatewayTransactionId = gatewayTransactionId
        };
    }

    public static Payment Create(
        Guid id,
        Guid patientId,
        Guid? tenantId,
        Guid referenceEntityId,
        string referenceModule,
        decimal amount,
        string currency,
        string gatewayProvider,
        string? gatewayTransactionId,
        Guid? providerUserId = null)
    {
        var payment = Create(
            patientId,
            tenantId,
            referenceEntityId,
            referenceModule,
            amount,
            currency,
            gatewayProvider,
            gatewayTransactionId,
            providerUserId);
        payment.Id = id;
        return payment;
    }

    public void MarkAsPaid(string gatewayTransactionId)
    {
        Status = PaymentStatus.Paid;
        GatewayTransactionId = gatewayTransactionId;
        PaidAtUtc = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkAsFailed()
    {
        Status = PaymentStatus.Failed;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkRefundPending(string reason)
    {
        Status = PaymentStatus.RefundPending;
        RefundReason = reason;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkAsRefunded()
    {
        Status = PaymentStatus.Refunded;
        RefundedAtUtc = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkAsRefunded(string refundReferenceId, Guid approvedByUserId, string? reason = null)
    {
        Status = PaymentStatus.Refunded;
        RefundReferenceId = refundReferenceId;
        RefundApprovedByUserId = approvedByUserId;
        if (!string.IsNullOrWhiteSpace(reason))
            RefundReason = reason;
        RefundedAtUtc = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkRequiresManualReview(string reason)
    {
        Status = PaymentStatus.RequiresManualReview;
        ManualReviewReason = reason;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
