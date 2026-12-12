using Erp.Modules.Core.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Erp.Api.HealthChecks;

public sealed class DatabaseHealthCheck : IHealthCheck
{
    private readonly CoreDbContext _db;

    public DatabaseHealthCheck(CoreDbContext db)
    {
        _db = db;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("Database is unreachable.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Database is unreachable.");
        }
    }
}
