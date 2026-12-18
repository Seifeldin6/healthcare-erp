using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.SharedKernel.Messaging;

// Safety net behind the immediate post-commit dispatch: retries failed deliveries with backoff and picks up messages
// left by a crashed instance once their lease expires.
public sealed class OutboxBackgroundService : BackgroundService
{
    private readonly IIntegrationEventDispatcher _dispatcher;
    private readonly OutboxOptions _options;
    private readonly ILogger<OutboxBackgroundService> _logger;

    public OutboxBackgroundService(IIntegrationEventDispatcher dispatcher, IOptions<OutboxOptions> options, ILogger<OutboxBackgroundService> logger)
    {
        _dispatcher = dispatcher;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.BackgroundDispatchEnabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(200, _options.PollIntervalMilliseconds)));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _dispatcher.DispatchDueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Outbox dispatch pass failed.");
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken))
                break;
        }
    }
}
