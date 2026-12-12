using System.Collections.Concurrent;
using Erp.SharedKernel.Observability;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Core.Services;

public sealed record HubConnectionEntry(string ConnectionId, Guid UserId, string? SecurityStamp, Action Abort, Guid? SessionId = null);

// Open SignalR connections of this API instance. Server pushes (notifications, chat broadcasts) reach a connection
// without any client invocation, so the session is re-checked here and invalid connections are aborted: right after a
// user or tenant is revoked on this instance, and periodically for revocations made on other instances.
public sealed class HubConnectionRegistry
{
    private readonly ConcurrentDictionary<string, HubConnectionEntry> _connections = new();

    public void Register(HubConnectionEntry entry) => _connections[entry.ConnectionId] = entry;

    public void Unregister(string connectionId) => _connections.TryRemove(connectionId, out _);

    public IReadOnlyList<HubConnectionEntry> Snapshot(Func<HubConnectionEntry, bool>? filter = null)
        => filter is null ? _connections.Values.ToList() : _connections.Values.Where(filter).ToList();
}

public sealed class HubSessionRevalidationService : BackgroundService
{
    private const int DefaultIntervalSeconds = 30;

    private readonly IServiceProvider _services;
    private readonly ILogger<HubSessionRevalidationService> _logger;
    private readonly TimeSpan _interval;

    public HubSessionRevalidationService(IServiceProvider services, IConfiguration configuration, ILogger<HubSessionRevalidationService> logger)
    {
        _services = services;
        _logger = logger;
        _interval = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue<int?>("Auth:HubRevalidationSeconds") ?? DefaultIntervalSeconds, 5, 300));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var aborted = await ErpTelemetry.RunJobAsync("hub-session-revalidation",
                    ct => _services.GetRequiredService<SessionValidator>().RevalidateHubConnectionsAsync(null, ct), stoppingToken);
                if (aborted > 0)
                    _logger.LogInformation("Closed {Count} hub connections whose session is no longer valid.", aborted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Hub session revalidation failed.");
            }
        }
    }
}
