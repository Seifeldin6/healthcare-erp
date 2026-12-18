using Erp.SharedKernel.Interfaces;

namespace Erp.SharedKernel.Payments;

public enum ChargeResult
{
    Captured,
    NotCharged,
    Unknown
}

public sealed record ChargeOutcome(ChargeResult Result, string? TransactionId);

public static class PaymentGatewayCharging
{
    // Money is captured only by ConfirmPaymentAsync. A failure while creating the intent therefore means no charge and a
    // decline is a definite "no charge", while an exception or timeout during confirmation may hide a capture: that
    // outcome is Unknown and must go to manual review, never be reported as "no charge". Calls ignore the request token
    // so a client disconnect cannot abandon a charge halfway.
    public static async Task<ChargeOutcome> ChargeAsync(
        this IPaymentGateway gateway,
        decimal amount,
        string currency,
        string description,
        string idempotencyKey)
    {
        string transactionId;
        try
        {
            transactionId = await gateway.CreatePaymentIntentAsync(amount, currency, description, idempotencyKey, CancellationToken.None);
        }
        catch (Exception)
        {
            return new ChargeOutcome(ChargeResult.NotCharged, null);
        }

        try
        {
            var confirmed = await gateway.ConfirmPaymentAsync(transactionId, CancellationToken.None);
            return new ChargeOutcome(confirmed ? ChargeResult.Captured : ChargeResult.NotCharged, transactionId);
        }
        catch (Exception)
        {
            return new ChargeOutcome(ChargeResult.Unknown, transactionId);
        }
    }
}
