using Erp.MediaWorker.Queue;
using Microsoft.Extensions.Options;

namespace Erp.MediaWorker;

// Runs MediaWorker:Concurrency processing loops plus a maintenance loop. Each job runs in its own DI scope; failures
// are logged and never stop the loops, so one bad file or a storage outage cannot take the worker down.
public sealed class MediaWorkerService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MediaWorkerOptions _options;
    private readonly ILogger<MediaWorkerService> _logger;

    public MediaWorkerService(IServiceScopeFactory scopeFactory, IOptions<MediaWorkerOptions> options, ILogger<MediaWorkerService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var loops = Enumerable.Range(0, Math.Clamp(_options.Concurrency, 1, 32))
            .Select(_ => ProcessLoopAsync(stoppingToken))
            .Append(MaintenanceLoopAsync(stoppingToken));
        return Task.WhenAll(loops);
    }

    private async Task ProcessLoopAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var worked = false;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var queue = scope.ServiceProvider.GetRequiredService<MediaJobQueue>();
                var fileId = await queue.ClaimNextAsync(_options.MaxConcurrentPerPartition, TimeSpan.FromSeconds(_options.LeaseSeconds), null, stoppingToken);
                if (fileId is { } id)
                {
                    worked = true;
                    await scope.ServiceProvider.GetRequiredService<MediaProcessor>().ProcessAsync(id, stoppingToken);
                }

                Heartbeat();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Media worker pass failed.");
            }

            if (!worked)
                await DelayAsync(TimeSpan.FromMilliseconds(Math.Max(200, _options.PollIntervalMilliseconds)), stoppingToken);
        }
    }

    private async Task MaintenanceLoopAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<MediaMaintenance>().ExpireUnconfirmedUploadsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Media maintenance pass failed.");
            }

            await DelayAsync(TimeSpan.FromSeconds(Math.Max(5, _options.MaintenanceIntervalSeconds)), stoppingToken);
        }
    }

    private void Heartbeat()
    {
        if (string.IsNullOrWhiteSpace(_options.HeartbeatFile))
            return;

        try
        {
            File.WriteAllText(_options.HeartbeatFile, DateTimeOffset.UtcNow.ToString("O"));
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Heartbeat file could not be written.");
        }
    }

    private static async Task DelayAsync(TimeSpan delay, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(delay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
