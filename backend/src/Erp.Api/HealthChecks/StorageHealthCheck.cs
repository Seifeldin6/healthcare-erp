using Erp.SharedKernel.Interfaces;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Erp.Api.HealthChecks;

// Object storage down means file operations answer 503 STORAGE_UNAVAILABLE while everything else keeps working, so it
// reports Degraded (still ready, HTTP 200) rather than taking the instance out of the load balancer.
public sealed class StorageHealthCheck : IHealthCheck
{
    private const string ProbeKey = "health/readiness-probe";

    private readonly IFileStorageService _storage;

    public StorageHealthCheck(IFileStorageService storage)
    {
        _storage = storage;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await _storage.GetInfoAsync(ProbeKey, cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Degraded("Object storage is unreachable.");
        }
    }
}
