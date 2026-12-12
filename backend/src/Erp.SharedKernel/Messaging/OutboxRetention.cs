using Erp.SharedKernel.Observability;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.SharedKernel.Messaging;

public sealed record OutboxRetentionResult(int OutboxMessagesDeleted, int InboxRecordsDeleted);

// Keeps the outbox and inbox tables of every module bounded: processed messages go after Outbox:ProcessedRetentionDays and
// inbox records after Outbox:InboxRetentionDays, in batches. Dead letters are never deleted, and the inbox records of any
// event that may still be delivered (pending, in flight, dead-lettered in any module) are kept, so a requeued or retried
// message never runs a handler twice.
public sealed class OutboxRetention
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OutboxOptions _options;
    private readonly ILogger<OutboxRetention> _logger;

    public OutboxRetention(IServiceScopeFactory scopeFactory, IOptions<OutboxOptions> options, ILogger<OutboxRetention> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<OutboxRetentionResult> PurgeAsync(DateTimeOffset nowUtc, CancellationToken ct)
    {
        var batchSize = Math.Max(1, _options.RetentionBatchSize);
        var outboxCutoff = nowUtc.AddDays(-Math.Max(1, _options.ProcessedRetentionDays));
        var inboxCutoff = nowUtc.AddDays(-Math.Max(1, _options.InboxRetentionDays));

        List<string> modules;
        var undelivered = new HashSet<Guid>();
        using (var scope = _scopeFactory.CreateScope())
        {
            var stores = scope.ServiceProvider.GetServices<IOutboxStore>().ToList();
            modules = stores.Select(s => s.Module).ToList();
            // Read before any delete: an event that becomes undelivered later was written after the inbox cutoff anyway.
            foreach (var store in stores)
                undelivered.UnionWith(await store.ListUndeliveredIdsAsync(ct));
        }

        var outboxDeleted = 0;
        var inboxDeleted = 0;
        foreach (var module in modules)
        {
            outboxDeleted += await DeleteInBatchesAsync(module, (store, token) => store.PurgeProcessedAsync(outboxCutoff, batchSize, token), batchSize, ct);
            inboxDeleted += await DeleteInBatchesAsync(module, (store, token) => store.PurgeInboxAsync(inboxCutoff, undelivered, batchSize, token), batchSize, ct);
        }

        ErpTelemetry.RecordRetentionDeletes("outbox_messages", outboxDeleted);
        ErpTelemetry.RecordRetentionDeletes("inbox_messages", inboxDeleted);
        if (outboxDeleted > 0 || inboxDeleted > 0)
            _logger.LogInformation("Outbox retention deleted {OutboxDeleted} processed messages and {InboxDeleted} inbox records.", outboxDeleted, inboxDeleted);

        return new OutboxRetentionResult(outboxDeleted, inboxDeleted);
    }

    private async Task<int> DeleteInBatchesAsync(string module, Func<IOutboxStore, CancellationToken, Task<int>> deleteBatch, int batchSize, CancellationToken ct)
    {
        var total = 0;
        while (true)
        {
            int deleted;
            using (var scope = _scopeFactory.CreateScope())
            {
                var store = scope.ServiceProvider.GetServices<IOutboxStore>().Single(s => s.Module == module);
                deleted = await deleteBatch(store, ct);
            }

            total += deleted;
            if (deleted < batchSize)
                return total;
        }
    }
}

public sealed class OutboxRetentionService : BackgroundService
{
    private readonly OutboxRetention _retention;
    private readonly OutboxOptions _options;
    private readonly ILogger<OutboxRetentionService> _logger;

    public OutboxRetentionService(OutboxRetention retention, IOptions<OutboxOptions> options, ILogger<OutboxRetentionService> logger)
    {
        _retention = retention;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.RetentionEnabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.RetentionIntervalMinutes)));
        do
        {
            try
            {
                await ErpTelemetry.RunJobAsync("outbox-retention", ct => _retention.PurgeAsync(DateTimeOffset.UtcNow, ct), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Outbox retention pass failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
