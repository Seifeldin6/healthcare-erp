using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Core.Entities;

public enum LedgerEntryType
{
    Earning,
    Commission,
    RefundReversal,
    CommissionReversal,
    Payout,
    PayoutReturned,
    Adjustment
}

public enum LedgerEntryState
{
    Pending,
    Available
}

public enum PayoutMethod
{
    BankAccount,
    MobileWallet
}

public enum PayoutStatus
{
    Pending,
    Processing,
    Paid,
    Failed,
    RequiresManualReview
}

// One commission percent of a consultant from EffectiveFromUtc on. Rows are never edited: a change is a new row, and a
// payment uses the rate in effect when it is paid (snapshotted on its ledger entries).
public class ConsultantCommissionRate : BaseEntity
{
    public const int MaxReasonLength = 1000;

    public Guid ConsultantUserId { get; private set; }
    public decimal Percent { get; private set; }
    public DateTimeOffset EffectiveFromUtc { get; private set; }
    public Guid? SetByUserId { get; private set; }
    public string Reason { get; private set; } = string.Empty;

    private ConsultantCommissionRate() { }

    public static ConsultantCommissionRate Create(Guid consultantUserId, decimal percent, DateTimeOffset effectiveFromUtc, Guid? setByUserId, string reason, DateTimeOffset now)
    {
        if (percent is < 0m or > 100m || decimal.Round(percent, 2) != percent)
            throw new DomainException("VALIDATION_ERROR", "Commission percent must be between 0 and 100 with at most two decimals.", 400);
        if (effectiveFromUtc < now)
            throw new DomainException("VALIDATION_ERROR", "A commission rate cannot take effect in the past.", 400);

        return new ConsultantCommissionRate
        {
            ConsultantUserId = consultantUserId,
            Percent = percent,
            EffectiveFromUtc = effectiveFromUtc,
            SetByUserId = setByUserId,
            Reason = reason.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static decimal CommissionOf(decimal gross, decimal percent)
        => decimal.Round(gross * percent / 100m, 2, MidpointRounding.AwayFromZero);
}

// Append-only money movement of one consultant, signed, in Payments:Currency. The amount, type and references never
// change (a database trigger refuses it, and refuses deletes); only State and AvailableAtUtc move a Pending entry to
// Available when its hold ends. Balances are sums over these rows.
public class ConsultantLedgerEntry : BaseEntity
{
    public const int MaxReasonLength = 1000;

    public Guid ConsultantUserId { get; private set; }
    public LedgerEntryType EntryType { get; private set; }
    public decimal Amount { get; private set; }
    public decimal? CommissionPercent { get; private set; }
    public Guid? PaymentId { get; private set; }
    public Guid? ConsultationId { get; private set; }
    public Guid? PayoutId { get; private set; }
    public LedgerEntryState State { get; private set; }
    public DateTimeOffset? AvailableAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public string? Reason { get; private set; }

    private ConsultantLedgerEntry() { }

    public static ConsultantLedgerEntry ForPayment(
        Guid consultantUserId, LedgerEntryType type, decimal amount, decimal? commissionPercent, Guid paymentId, Guid consultationId,
        LedgerEntryState state, DateTimeOffset? availableAtUtc, DateTimeOffset now)
        => new()
        {
            ConsultantUserId = consultantUserId,
            EntryType = type,
            Amount = amount,
            CommissionPercent = commissionPercent,
            PaymentId = paymentId,
            ConsultationId = consultationId,
            State = state,
            AvailableAtUtc = availableAtUtc,
            CreatedAt = now,
            UpdatedAt = now
        };

    public static ConsultantLedgerEntry ForPayout(Guid consultantUserId, LedgerEntryType type, decimal amount, Guid payoutId, DateTimeOffset now)
    {
        if (type is not (LedgerEntryType.Payout or LedgerEntryType.PayoutReturned))
            throw new ArgumentOutOfRangeException(nameof(type));

        return new ConsultantLedgerEntry
        {
            ConsultantUserId = consultantUserId,
            EntryType = type,
            Amount = amount,
            PayoutId = payoutId,
            State = LedgerEntryState.Available,
            AvailableAtUtc = now,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static ConsultantLedgerEntry Adjustment(Guid consultantUserId, decimal amount, Guid createdByUserId, string reason, DateTimeOffset now)
    {
        if (amount == 0m || decimal.Round(amount, 2) != amount)
            throw new DomainException("INVALID_AMOUNT", "An adjustment must be a non-zero amount with at most two decimals.", 400);

        return new ConsultantLedgerEntry
        {
            ConsultantUserId = consultantUserId,
            EntryType = LedgerEntryType.Adjustment,
            Amount = amount,
            State = LedgerEntryState.Available,
            AvailableAtUtc = now,
            CreatedByUserId = createdByUserId,
            Reason = reason.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };
    }
}

// A payout hold placed by the platform owner; releasing it closes the row (history is kept). At most one open hold per
// consultant (partial unique index).
public class ConsultantPayoutHold : BaseEntity
{
    public Guid ConsultantUserId { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid PlacedByUserId { get; private set; }
    public DateTimeOffset PlacedAtUtc { get; private set; }
    public DateTimeOffset? ReleasedAtUtc { get; private set; }
    public Guid? ReleasedByUserId { get; private set; }
    public string? ReleaseReason { get; private set; }

    private ConsultantPayoutHold() { }

    public static ConsultantPayoutHold Place(Guid consultantUserId, Guid placedByUserId, string reason, DateTimeOffset now)
        => new()
        {
            ConsultantUserId = consultantUserId,
            PlacedByUserId = placedByUserId,
            Reason = reason.Trim(),
            PlacedAtUtc = now,
            CreatedAt = now,
            UpdatedAt = now
        };

    public void Release(Guid releasedByUserId, string reason, DateTimeOffset now)
    {
        if (ReleasedAtUtc.HasValue)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The payout hold is already released.");
        ReleasedAtUtc = now;
        ReleasedByUserId = releasedByUserId;
        ReleaseReason = reason.Trim();
        UpdatedAt = now;
    }
}

// The consultant's payout destination. The account number or wallet id is stored only encrypted (IFieldEncryptor) with
// the id of the key; responses show MaskedSuffix (last 4 characters). Payouts wait AccountChangeHoldHours after any change.
public class ConsultantPayoutAccount : BaseEntity
{
    public const int MaxHolderNameLength = 200;
    public const int MaxBankNameLength = 200;
    public const int MaxDetailsLength = 64;

    public Guid ConsultantUserId { get; private set; }
    public PayoutMethod Method { get; private set; }
    public string HolderName { get; private set; } = string.Empty;
    public string? BankName { get; private set; }
    public byte[] EncryptedDetails { get; private set; } = [];
    public string KeyId { get; private set; } = string.Empty;
    public string MaskedSuffix { get; private set; } = string.Empty;
    public DateTimeOffset ChangedAtUtc { get; private set; }

    private ConsultantPayoutAccount() { }

    public static ConsultantPayoutAccount Create(Guid consultantUserId, DateTimeOffset now)
        => new() { ConsultantUserId = consultantUserId, CreatedAt = now };

    public void Set(PayoutMethod method, string holderName, string? bankName, byte[] encryptedDetails, string keyId, string maskedSuffix, DateTimeOffset now)
    {
        Method = method;
        HolderName = holderName.Trim();
        BankName = string.IsNullOrWhiteSpace(bankName) ? null : bankName.Trim();
        EncryptedDetails = encryptedDetails;
        KeyId = keyId;
        MaskedSuffix = maskedSuffix;
        ChangedAtUtc = now;
        UpdatedAt = now;
    }

    public DateTimeOffset UsableFromUtc(int holdHours) => ChangedAtUtc.AddHours(Math.Max(0, holdHours));

    public static string Mask(string details)
    {
        var compact = new string(details.Where(c => !char.IsWhiteSpace(c)).ToArray());
        return compact.Length <= 4 ? new string('*', compact.Length) : compact[^4..];
    }
}

// One weekly payout of a consultant's available balance. Its id is the gateway idempotency key; the unique
// (ConsultantUserId, PeriodStartUtc) index allows one payout per consultant and week, so a repeated or concurrent run
// never pays twice. An unknown gateway outcome goes to RequiresManualReview and keeps the balance claimed.
public class ConsultantPayout : BaseEntity
{
    public const int MaxFailureCodeLength = 64;

    public Guid ConsultantUserId { get; private set; }
    public DateTimeOffset PeriodStartUtc { get; private set; }
    public DateTimeOffset PeriodEndUtc { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public PayoutStatus Status { get; private set; } = PayoutStatus.Pending;
    public PayoutMethod Method { get; private set; }
    public string AccountMaskedSuffix { get; private set; } = string.Empty;
    public string? GatewayProvider { get; private set; }
    public string? GatewayPayoutId { get; private set; }
    public string? FailureCode { get; private set; }
    public DateTimeOffset? ProcessingStartedAtUtc { get; private set; }
    public DateTimeOffset? PaidAtUtc { get; private set; }
    public DateTimeOffset? FailedAtUtc { get; private set; }
    public Guid? ResolvedByUserId { get; private set; }
    public string? ResolutionReason { get; private set; }
    public uint RowVersion { get; private set; }

    private ConsultantPayout() { }

    public static ConsultantPayout Claim(
        Guid consultantUserId, DateTimeOffset periodStartUtc, DateTimeOffset periodEndUtc, decimal amount, string currency,
        PayoutMethod method, string accountMaskedSuffix, DateTimeOffset now)
    {
        if (amount <= 0m)
            throw new DomainException("INVALID_AMOUNT", "A payout amount must be positive.", 400);

        return new ConsultantPayout
        {
            ConsultantUserId = consultantUserId,
            PeriodStartUtc = periodStartUtc,
            PeriodEndUtc = periodEndUtc,
            Amount = amount,
            Currency = currency,
            Method = method,
            AccountMaskedSuffix = accountMaskedSuffix,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void MarkPaid(string gatewayPayoutId, DateTimeOffset now)
    {
        Require(PayoutStatus.Processing);
        Status = PayoutStatus.Paid;
        GatewayPayoutId = gatewayPayoutId;
        PaidAtUtc = now;
        UpdatedAt = now;
    }

    public void MarkFailed(string failureCode, DateTimeOffset now)
    {
        Require(PayoutStatus.Processing);
        Fail(failureCode, now);
    }

    public void MarkRequiresManualReview(string failureCode, DateTimeOffset now)
    {
        Require(PayoutStatus.Processing);
        Status = PayoutStatus.RequiresManualReview;
        FailureCode = Truncate(failureCode);
        UpdatedAt = now;
    }

    // The platform owner checked the gateway: either the money left (Paid) or it did not (Failed, balance returned).
    public void ResolvePaid(string? gatewayReference, Guid resolvedByUserId, string reason, DateTimeOffset now)
    {
        Require(PayoutStatus.RequiresManualReview);
        Status = PayoutStatus.Paid;
        GatewayPayoutId = string.IsNullOrWhiteSpace(gatewayReference) ? GatewayPayoutId : gatewayReference.Trim();
        PaidAtUtc = now;
        ResolvedByUserId = resolvedByUserId;
        ResolutionReason = reason.Trim();
        UpdatedAt = now;
    }

    public void ResolveFailed(Guid resolvedByUserId, string reason, DateTimeOffset now)
    {
        Require(PayoutStatus.RequiresManualReview);
        Fail(FailureCode ?? "RESOLVED_AS_FAILED", now);
        ResolvedByUserId = resolvedByUserId;
        ResolutionReason = reason.Trim();
    }

    private void Fail(string failureCode, DateTimeOffset now)
    {
        Status = PayoutStatus.Failed;
        FailureCode = Truncate(failureCode);
        FailedAtUtc = now;
        UpdatedAt = now;
    }

    private void Require(PayoutStatus status)
    {
        if (Status != status)
            throw new DomainException("PAYOUT_NOT_RESOLVABLE", $"The payout is {Status}; this change needs {status}.");
    }

    private static string Truncate(string code) => code.Length <= MaxFailureCodeLength ? code : code[..MaxFailureCodeLength];
}

// The weekly statement of a consultant, written once by the weekly run for the week before it (Cairo local week).
// Amounts come from the ledger entries created in the week: a refund after a payout shows in the week it happened.
public class ConsultantStatement : BaseEntity
{
    public Guid ConsultantUserId { get; private set; }
    public DateTimeOffset WeekStartUtc { get; private set; }
    public DateTimeOffset WeekEndUtc { get; private set; }
    public int ConsultationsPaid { get; private set; }
    public decimal Gross { get; private set; }
    public decimal Commission { get; private set; }
    public decimal Refunds { get; private set; }
    public decimal Adjustments { get; private set; }
    public decimal Net { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public Guid? PayoutId { get; private set; }

    private ConsultantStatement() { }

    public static ConsultantStatement Create(
        Guid consultantUserId, DateTimeOffset weekStartUtc, DateTimeOffset weekEndUtc, int consultationsPaid, decimal gross,
        decimal commission, decimal refunds, decimal adjustments, string currency, DateTimeOffset now)
        => new()
        {
            ConsultantUserId = consultantUserId,
            WeekStartUtc = weekStartUtc,
            WeekEndUtc = weekEndUtc,
            ConsultationsPaid = consultationsPaid,
            Gross = gross,
            Commission = commission,
            Refunds = refunds,
            Adjustments = adjustments,
            Net = gross - commission - refunds + adjustments,
            Currency = currency,
            CreatedAt = now,
            UpdatedAt = now
        };

    public void LinkPayout(Guid payoutId, DateTimeOffset now)
    {
        PayoutId ??= payoutId;
        UpdatedAt = now;
    }
}

// Marks a weekly run as done for its period, so later ticks of the scheduler skip it until the next week.
public class ConsultantPayoutRun
{
    public DateTimeOffset PeriodStartUtc { get; private set; }
    public DateTimeOffset PeriodEndUtc { get; private set; }
    public DateTimeOffset CompletedAtUtc { get; private set; }
    public bool PayoutsEnabled { get; private set; }
    public int StatementsCreated { get; private set; }
    public int PayoutsCreated { get; private set; }

    private ConsultantPayoutRun() { }

    public static ConsultantPayoutRun Complete(DateTimeOffset periodStartUtc, DateTimeOffset periodEndUtc, bool payoutsEnabled, int statements, int payouts, DateTimeOffset now)
        => new()
        {
            PeriodStartUtc = periodStartUtc,
            PeriodEndUtc = periodEndUtc,
            PayoutsEnabled = payoutsEnabled,
            StatementsCreated = statements,
            PayoutsCreated = payouts,
            CompletedAtUtc = now
        };
}
