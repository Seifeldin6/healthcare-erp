namespace Erp.SharedKernel.Payments;

// Bound from the "Payments" configuration section; the platform charges in a single configured currency.
public sealed class PaymentOptions
{
    public const string DefaultCurrency = "EGP";

    public string Currency { get; init; } = DefaultCurrency;
    public int RefundingTimeoutMinutes { get; init; } = 15;
    public int RefundSweepIntervalSeconds { get; init; } = 60;

    // A charge still Pending (or an online booking still awaiting payment on a claimed slot) after this many minutes
    // lost its request mid-charge; it is moved to manual review because the gateway outcome is unknown.
    public int PendingChargeTimeoutMinutes { get; init; } = 15;
}
