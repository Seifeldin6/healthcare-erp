using Erp.SharedKernel.Idempotency;

namespace Erp.SharedKernel.Interfaces;

// Keys are scoped per user. The fingerprint covers method, path, query and body, so reusing a key for a different
// request is detected instead of replaying an unrelated result.
public interface IIdempotencyStore
{
    Task<IdempotencyClaim> ClaimAsync(Guid userId, string key, string requestFingerprint, string method, string path, CancellationToken ct);

    Task CompleteAsync(Guid recordId, StoredIdempotentResponse response, CancellationToken ct);

    Task ReleaseAsync(Guid recordId, CancellationToken ct);
}
