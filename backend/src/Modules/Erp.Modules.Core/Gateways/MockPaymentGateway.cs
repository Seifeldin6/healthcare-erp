using System.Collections.Concurrent;
using Erp.SharedKernel.Interfaces;

namespace Erp.Modules.Core.Gateways;

// Development and test only: simulates a gateway that honours idempotency keys the way real providers do.
public sealed class MockPaymentGateway : IPaymentGateway
{
    private static readonly ConcurrentDictionary<string, string> ChargesByKey = new();
    private static readonly ConcurrentDictionary<string, string> RefundsByKey = new();

    public string ProviderName => "MockGateway";

    public Task<string> CreatePaymentIntentAsync(decimal amount, string currency, string description, string idempotencyKey, CancellationToken ct = default)
        => Task.FromResult(ChargesByKey.GetOrAdd(idempotencyKey, _ => $"mock_txn_{Guid.NewGuid():N}"));

    public Task<bool> ConfirmPaymentAsync(string paymentIntentId, CancellationToken ct = default)
        => Task.FromResult(true);

    public Task<RefundResult> RefundAsync(string providerTransactionId, decimal amount, string reason, string idempotencyKey, CancellationToken ct = default)
    {
        var referenceId = RefundsByKey.GetOrAdd(idempotencyKey, _ => $"REF-{Guid.NewGuid():N}"[..20].ToUpperInvariant());
        return Task.FromResult(new RefundResult(true, referenceId, null));
    }
}
