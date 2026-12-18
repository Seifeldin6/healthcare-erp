namespace Erp.Modules.Core.Enums;

public enum BillingPeriod
{
    Monthly,
    Yearly
}

// Pending: never paid (read-only). Active: paid through PaidThroughUtc. PastDue: paid period ended, still writable for
// Billing:GraceDays. Expired: grace period over (read-only). Suspended and Removed: set by the platform owner (read-only).
public enum SubscriptionModuleState
{
    Pending,
    Active,
    PastDue,
    Expired,
    Suspended,
    Removed
}

public enum SubscriptionPaymentMethod
{
    Cash,
    BankTransfer,
    Cheque,
    Other
}

public enum SubscriptionPaymentStatus
{
    Recorded,
    Voided
}
