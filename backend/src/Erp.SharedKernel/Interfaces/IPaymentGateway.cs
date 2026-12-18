namespace Erp.SharedKernel.Interfaces;

public sealed record RefundResult(
    bool Success,
    string? RefundReferenceId,
    string? ErrorMessage);

public interface IPaymentGateway
{
    // Stored on Payment.GatewayProvider for every charge made through this implementation.
    string ProviderName { get; }

    // The idempotency key identifies the payable target; repeating a call with the same key must not charge twice.
    // Creating the intent never captures money; ConfirmPaymentAsync captures it (see PaymentGatewayCharging).
    Task<string> CreatePaymentIntentAsync(decimal amount, string currency, string description, string idempotencyKey, CancellationToken ct = default);
    Task<bool> ConfirmPaymentAsync(string paymentIntentId, CancellationToken ct = default);
    Task<RefundResult> RefundAsync(string providerTransactionId, decimal amount, string reason, string idempotencyKey, CancellationToken ct = default);
}
