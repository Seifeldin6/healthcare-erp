using Erp.SharedKernel.Media;

namespace Erp.SharedKernel.Billing;

public sealed record StorageLimits(long QuotaBytes, int UploadsPerMinutePerPartition, int UploadsPerMinutePerUser);

// Storage quota and upload rates of a storage partition: a tenant partition reads its plan (a plan value left empty
// uses the platform default); independent consultant and patient partitions use the platform Media:* defaults.
public interface ITenantPlanLimitsReader
{
    Task<StorageLimits> GetStorageLimitsAsync(StoragePartition partition, CancellationToken ct);

    // API requests per minute for the whole tenant (per API instance): the plan's value, or the platform default
    // RateLimiting:TenantRequestsPerMinute when the plan leaves it empty. Cached with the plan limits.
    Task<int> GetApiRequestsPerMinuteAsync(Guid tenantId, CancellationToken ct);
}
