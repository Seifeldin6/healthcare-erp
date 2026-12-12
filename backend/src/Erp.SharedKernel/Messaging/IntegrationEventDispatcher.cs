using System.Collections.Concurrent;
using System.Reflection;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.SharedKernel.Messaging;

public interface IIntegrationEventDispatcher
{
    // Delivers the events enqueued in the current scope right after their transaction committed. Never throws: a
    // failed delivery stays in the outbox and is retried by the background dispatcher.
    Task FlushPendingAsync(CancellationToken ct);

    // Delivers every due message of every module (background polling, and tests).
    Task<int> DispatchDueAsync(CancellationToken ct);
}

public sealed class IntegrationEventDispatcher : IIntegrationEventDispatcher
{
    private const int MaxChainDepth = 5;

    private static readonly ConcurrentDictionary<Type, Func<object, IntegrationEvent, CancellationToken, Task>> Invokers = new();
    private static readonly MethodInfo InvokeMethod =
        typeof(IntegrationEventDispatcher).GetMethod(nameof(InvokeHandler), BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OutboxOptions _options;
    private readonly ILogger<IntegrationEventDispatcher> _logger;

    public IntegrationEventDispatcher(IServiceScopeFactory scopeFactory, IOptions<OutboxOptions> options, ILogger<IntegrationEventDispatcher> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task FlushPendingAsync(CancellationToken ct)
    {
        var pending = IntegrationEventCollector.TakeAll();
        if (pending.Count == 0)
            return;

        try
        {
            await DispatchAsync(pending, depth: 0, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Immediate dispatch of {Count} integration events failed; they stay in the outbox for retry.", pending.Count);
        }
    }

    public async Task<int> DispatchDueAsync(CancellationToken ct)
    {
        var processed = 0;
        var followUps = new List<PendingIntegrationEvent>();

        foreach (var module in Modules)
        {
            IReadOnlyList<OutboxMessage> claimed;
            using (var scope = _scopeFactory.CreateScope())
                claimed = await Store(scope, module.Name).ClaimAsync(null, _options.BatchSize, TimeSpan.FromSeconds(_options.LeaseSeconds), ct);

            foreach (var message in claimed)
            {
                followUps.AddRange(await ProcessAsync(module.Name, message, ct));
                processed++;
            }
        }

        if (followUps.Count > 0)
            await DispatchAsync(followUps, depth: 1, ct);

        return processed;
    }

    private async Task DispatchAsync(IReadOnlyList<PendingIntegrationEvent> pending, int depth, CancellationToken ct)
    {
        var followUps = new List<PendingIntegrationEvent>();

        foreach (var group in pending.GroupBy(p => p.ContextType))
        {
            var module = Modules.FirstOrDefault(m => m.ContextType == group.Key);
            if (module is null)
                continue;

            var ids = group.Select(p => p.EventId).Distinct().ToList();
            IReadOnlyList<OutboxMessage> claimed;
            using (var scope = _scopeFactory.CreateScope())
                claimed = await Store(scope, module.Name).ClaimAsync(ids, ids.Count, TimeSpan.FromSeconds(_options.LeaseSeconds), ct);

            foreach (var message in claimed)
                followUps.AddRange(await ProcessAsync(module.Name, message, ct));
        }

        // Events raised by handlers (for example a confirmation after a payment) are delivered in the same pass.
        if (followUps.Count > 0 && depth < MaxChainDepth)
            await DispatchAsync(followUps, depth + 1, ct);
    }

    // Each handler runs in its own DI scope, so one failing handler neither blocks the others nor leaves tracked
    // changes behind for them. Handlers are idempotent through the inbox, so a retry only re-runs what failed.
    private async Task<IReadOnlyList<PendingIntegrationEvent>> ProcessAsync(string module, OutboxMessage message, CancellationToken ct)
    {
        using var collector = IntegrationEventCollector.BeginScope();
        var failures = new List<string>();

        try
        {
            var integrationEvent = IntegrationEventSerializer.Deserialize(message.EventType, message.Payload);
            var handlerType = typeof(INotificationHandler<>).MakeGenericType(integrationEvent.GetType());
            var invoker = Invokers.GetOrAdd(integrationEvent.GetType(), type =>
                InvokeMethod.MakeGenericMethod(type).CreateDelegate<Func<object, IntegrationEvent, CancellationToken, Task>>());

            int handlerCount;
            using (var countScope = _scopeFactory.CreateScope())
                handlerCount = countScope.ServiceProvider.GetServices(handlerType).Count();

            for (var index = 0; index < handlerCount; index++)
            {
                using var scope = _scopeFactory.CreateScope();
                var handler = scope.ServiceProvider.GetServices(handlerType).ElementAt(index)!;
                try
                {
                    await invoker(handler, integrationEvent, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "Handler {Handler} failed for integration event {EventId} ({EventType}).", handler.GetType().Name, message.Id, message.EventType);
                    failures.Add($"{handler.GetType().Name}: {ex.GetType().Name}");
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Dispatching integration event {EventId} ({EventType}) failed.", message.Id, message.EventType);
            failures.Add($"Dispatcher: {ex.GetType().Name}");
        }

        using (var scope = _scopeFactory.CreateScope())
        {
            var store = Store(scope, module);
            if (failures.Count == 0)
            {
                await store.MarkProcessedAsync(message.Id, CancellationToken.None);
            }
            else
            {
                var next = message.Attempts >= _options.MaxAttempts
                    ? (DateTimeOffset?)null
                    : DateTimeOffset.UtcNow.Add(_options.RetryDelay(message.Attempts));
                if (next is null)
                    _logger.LogError("Integration event {EventId} ({EventType}) was dead-lettered after {Attempts} attempts.", message.Id, message.EventType, message.Attempts);
                await store.MarkFailedAsync(message.Id, string.Join(" | ", failures), next, CancellationToken.None);
            }
        }

        return IntegrationEventCollector.TakeAll();
    }

    private sealed record OutboxModule(string Name, Type ContextType);

    // The registered stores never change after startup, so they are listed once.
    private IReadOnlyList<OutboxModule> Modules => _modules ??= LoadModules();

    private IReadOnlyList<OutboxModule>? _modules;

    private IReadOnlyList<OutboxModule> LoadModules()
    {
        using var scope = _scopeFactory.CreateScope();
        return scope.ServiceProvider.GetServices<IOutboxStore>().Select(s => new OutboxModule(s.Module, s.ContextType)).ToList();
    }

    private static IOutboxStore Store(IServiceScope scope, string module)
        => scope.ServiceProvider.GetServices<IOutboxStore>().Single(s => s.Module == module);

    private static Task InvokeHandler<TEvent>(object handler, IntegrationEvent integrationEvent, CancellationToken ct)
        where TEvent : IntegrationEvent
        => ((INotificationHandler<TEvent>)handler).Handle((TEvent)integrationEvent, ct);
}
