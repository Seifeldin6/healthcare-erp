namespace Erp.SharedKernel.Interfaces;

public enum PayoutOutcome
{
    Paid,
    Declined
}

// AccountDetails is the decrypted account number or wallet id; it is passed to the provider only and never logged.
public sealed record PayoutRequest(
    Guid PayoutId,
    string Method,
    string HolderName,
    string AccountDetails,
    decimal Amount,
    string Currency,
    string IdempotencyKey);

// FailureCode is a short provider code (never raw provider text), set when the payout was declined.
public sealed record PayoutResult(PayoutOutcome Outcome, string? GatewayPayoutId, string? FailureCode);

// Sends consultant payouts. A declined payout returns a result; a timeout or any exception means the outcome is unknown
// and the caller moves the payout to manual review instead of retrying, so no one is paid twice.
public interface IPayoutGateway
{
    string ProviderName { get; }

    // Repeating a call with the same idempotency key must not pay twice.
    Task<PayoutResult> CreatePayoutAsync(PayoutRequest request, CancellationToken ct = default);
}
