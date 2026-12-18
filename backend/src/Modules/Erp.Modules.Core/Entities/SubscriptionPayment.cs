using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Core.Entities;

// A payment the platform owner received outside the system (cash, transfer). Append-only: it is never edited or
// deleted, only voided with a reason. Created through TenantSubscription.RecordPayment, which applies its coverage.
public class SubscriptionPayment : BaseEntity
{
    private readonly List<SubscriptionPaymentLine> _lines = [];

    public Guid TenantId { get; private set; }
    public decimal AmountReceived { get; private set; }
    public SubscriptionPaymentMethod Method { get; private set; }
    public DateTimeOffset ReceivedAtUtc { get; private set; }
    public string? Reference { get; private set; }
    public string? Notes { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public SubscriptionPaymentStatus Status { get; private set; }
    public string? VoidReason { get; private set; }
    public DateTimeOffset? VoidedAtUtc { get; private set; }
    public Guid? VoidedByUserId { get; private set; }

    public IReadOnlyList<SubscriptionPaymentLine> Lines => _lines;

    private SubscriptionPayment() { }

    internal static SubscriptionPayment Create(
        Guid id,
        Guid tenantId,
        decimal amountReceived,
        SubscriptionPaymentMethod method,
        DateTimeOffset receivedAtUtc,
        string? reference,
        string? notes,
        Guid recordedByUserId,
        DateTimeOffset now)
        => new()
        {
            Id = id,
            TenantId = tenantId,
            AmountReceived = decimal.Round(amountReceived, 2),
            Method = method,
            ReceivedAtUtc = receivedAtUtc,
            Reference = reference,
            Notes = notes,
            RecordedByUserId = recordedByUserId,
            Status = SubscriptionPaymentStatus.Recorded,
            CreatedAt = now,
            UpdatedAt = now
        };

    internal void AddLine(SubscriptionPaymentLine line) => _lines.Add(line);

    internal void Void(string reason, Guid voidedByUserId, DateTimeOffset now)
    {
        if (Status == SubscriptionPaymentStatus.Voided)
            throw new DomainException("PAYMENT_ALREADY_VOIDED", "This payment is already voided.");

        Status = SubscriptionPaymentStatus.Voided;
        VoidReason = reason;
        VoidedAtUtc = now;
        VoidedByUserId = voidedByUserId;
        UpdatedAt = now;
    }
}

// One module paid for PeriodsCount periods. ListAmount comes from the current module price; DiscountAmount is
// ListAmount - AgreedAmount (negative when the agreed amount is above the list amount).
public class SubscriptionPaymentLine : BaseEntity
{
    public Guid SubscriptionPaymentId { get; private set; }
    public string ModuleName { get; private set; } = default!;
    public BillingPeriod BillingPeriod { get; private set; }
    public int PeriodsCount { get; private set; }
    public decimal ListAmount { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal AgreedAmount { get; private set; }
    public DateTimeOffset CoversFromUtc { get; private set; }
    public DateTimeOffset CoversToUtc { get; private set; }

    private SubscriptionPaymentLine() { }

    internal static SubscriptionPaymentLine Create(
        Guid paymentId,
        string moduleName,
        BillingPeriod period,
        int periodsCount,
        decimal listAmount,
        decimal agreedAmount,
        DateTimeOffset coversFromUtc,
        DateTimeOffset now)
        => new()
        {
            SubscriptionPaymentId = paymentId,
            ModuleName = moduleName,
            BillingPeriod = period,
            PeriodsCount = periodsCount,
            ListAmount = decimal.Round(listAmount, 2),
            AgreedAmount = decimal.Round(agreedAmount, 2),
            DiscountAmount = decimal.Round(listAmount - agreedAmount, 2),
            CoversFromUtc = coversFromUtc,
            CoversToUtc = period == BillingPeriod.Yearly ? coversFromUtc.AddYears(periodsCount) : coversFromUtc.AddMonths(periodsCount),
            CreatedAt = now,
            UpdatedAt = now
        };
}
