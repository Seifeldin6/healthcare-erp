using Erp.Api.Services;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Erp.Api.HealthChecks;

// Sessions, sign-in lockouts and SignalR fan-out depend on Redis when Cache:Provider is Redis, so an instance that cannot
// reach it is not ready.
public sealed class RedisHealthCheck : IHealthCheck
{
    private readonly RedisConnection _redis;

    public RedisHealthCheck(RedisConnection redis)
    {
        _redis = redis;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var connection = await _redis.GetAsync().WaitAsync(cancellationToken);
            await connection.GetDatabase().PingAsync().WaitAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("Redis is unreachable.");
        }
    }
}
