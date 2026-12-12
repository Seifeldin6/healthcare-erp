using System.Collections.Concurrent;
using Erp.SharedKernel.Interfaces;

namespace Erp.Tests.Helpers;

// Counts every gateway call and honours idempotency keys like a real provider, so tests can assert "zero charges".
public sealed class SpyPaymentGateway : IPaymentGateway
{
    private readonly ConcurrentDictionary<string, string> _chargesByKey = new();
    private readonly ConcurrentDictionary<string, string> _refundsByKey = new();
    private readonly ConcurrentDictionary<string, byte> _declinedIntents = new();
    private int _createIntentCalls;
    private int _confirmCalls;
    private int _refundCalls;

    public string ProviderName => "SpyGateway";

    public int CreateIntentCalls => _createIntentCalls;
    public int ConfirmCalls => _confirmCalls;
    public int RefundCalls => _refundCalls;
    public ConcurrentQueue<string> ChargeIdempotencyKeys { get; } = new();
    public ConcurrentQueue<string> RefundIdempotencyKeys { get; } = new();

    public bool DeclineConfirmations { get; set; }
    // Simulates a timeout or lost response during capture: the charge may or may not have happened.
    public bool ThrowOnConfirm { get; set; }
    public bool FailRefunds { get; set; }
    public Func<string, Task>? OnConfirmed { get; set; }

    public Task<string> CreatePaymentIntentAsync(decimal amount, string currency, string description, string idempotencyKey, CancellationToken ct = default)
    {
        Interlocked.Increment(ref _createIntentCalls);
        ChargeIdempotencyKeys.Enqueue(idempotencyKey);
        return Task.FromResult(_chargesByKey.GetOrAdd(idempotencyKey, _ => $"spy_txn_{Guid.NewGuid():N}"));
    }

    public async Task<bool> ConfirmPaymentAsync(string paymentIntentId, CancellationToken ct = default)
    {
        Interlocked.Increment(ref _confirmCalls);
        if (ThrowOnConfirm)
            throw new TimeoutException("Spy gateway timed out while confirming.");
        // Like a real provider, an intent (one idempotency key) that was declined stays declined.
        if (DeclineConfirmations || _declinedIntents.ContainsKey(paymentIntentId))
        {
            _declinedIntents.TryAdd(paymentIntentId, 0);
            return false;
        }
        if (OnConfirmed is not null)
            await OnConfirmed(paymentIntentId);
        return true;
    }

    public Task<RefundResult> RefundAsync(string providerTransactionId, decimal amount, string reason, string idempotencyKey, CancellationToken ct = default)
    {
        Interlocked.Increment(ref _refundCalls);
        RefundIdempotencyKeys.Enqueue(idempotencyKey);
        if (FailRefunds)
            return Task.FromResult(new RefundResult(false, null, "Declined by spy gateway"));
        var referenceId = _refundsByKey.GetOrAdd(idempotencyKey, _ => $"SPYREF-{Guid.NewGuid():N}"[..20]);
        return Task.FromResult(new RefundResult(true, referenceId, null));
    }
}
