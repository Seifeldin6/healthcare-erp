using System.Collections.Concurrent;
using Erp.SharedKernel.Interfaces;

namespace Erp.Modules.Core.Gateways;

// Development and test only: every payout succeeds, and a repeated idempotency key returns the same payout reference.
public sealed class MockPayoutGateway : IPayoutGateway
{
    private static readonly ConcurrentDictionary<string, string> PayoutsByKey = new();

    public string ProviderName => "MockPayoutGateway";

    public Task<PayoutResult> CreatePayoutAsync(PayoutRequest request, CancellationToken ct = default)
        => Task.FromResult(new PayoutResult(
            PayoutOutcome.Paid,
            PayoutsByKey.GetOrAdd(request.IdempotencyKey, _ => $"mock_payout_{Guid.NewGuid():N}"),
            null));
}
