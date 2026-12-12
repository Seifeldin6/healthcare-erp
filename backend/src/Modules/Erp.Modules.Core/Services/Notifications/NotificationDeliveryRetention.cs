using Erp.Modules.Core.Data;
using Erp.SharedKernel.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.Notifications;

// Deletes finished external deliveries (Sent, Failed, Skipped) whose last change is older than
// Notifications:DeliveryRetentionDays, in batches. Queued and Sending rows are never touched, and the in-app notification
// itself stays. A batch skips rows another instance has locked, so several instances can run it at once.
public sealed class NotificationDeliveryRetention
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly NotificationOptions _options;
    private readonly ILogger<NotificationDeliveryRetention> _logger;

    public NotificationDeliveryRetention(IServiceScopeFactory scopeFactory, IOptions<NotificationOptions> options, ILogger<NotificationDeliveryRetention> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<int> PurgeAsync(DateTimeOffset nowUtc, CancellationToken ct)
    {
        var batchSize = Math.Max(1, _options.DeliveryRetentionBatchSize);
        var cutoff = nowUtc.AddDays(-Math.Max(1, _options.DeliveryRetentionDays));
        var total = 0;

        while (true)
        {
            int deleted;
            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
                deleted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM core.notification_deliveries
                    WHERE "Id" IN (
                        SELECT "Id" FROM core.notification_deliveries
                        WHERE "Status" IN ('Sent', 'Failed', 'Skipped') AND "UpdatedAt" < {cutoff}
                        ORDER BY "UpdatedAt"
                        LIMIT {batchSize}
                        FOR UPDATE SKIP LOCKED)
                    """, ct);
            }

            total += deleted;
            if (deleted < batchSize)
                break;
        }

        ErpTelemetry.RecordRetentionDeletes("notification_deliveries", total);
        if (total > 0)
            _logger.LogInformation("Notification delivery retention deleted {Count} finished deliveries.", total);
        return total;
    }
}

public sealed class NotificationDeliveryRetentionService : BackgroundService
{
    private readonly NotificationDeliveryRetention _retention;
    private readonly NotificationOptions _options;
    private readonly ILogger<NotificationDeliveryRetentionService> _logger;

    public NotificationDeliveryRetentionService(NotificationDeliveryRetention retention, IOptions<NotificationOptions> options, ILogger<NotificationDeliveryRetentionService> logger)
    {
        _retention = retention;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.DeliveryRetentionEnabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.DeliveryRetentionIntervalMinutes)));
        do
        {
            try
            {
                await ErpTelemetry.RunJobAsync("notification-delivery-retention", ct => _retention.PurgeAsync(DateTimeOffset.UtcNow, ct), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Notification delivery retention pass failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
