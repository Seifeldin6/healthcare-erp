using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Erp.SharedKernel.Observability;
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
            var claimToken = Guid.NewGuid();
            IReadOnlyList<OutboxMessage> claimed;
            using (var scope = _scopeFactory.CreateScope())
                claimed = await Store(scope, module.Name).ClaimAsync(null, _options.BatchSize, Lease, claimToken, ct);

            foreach (var message in claimed)
            {
                if (await ProcessAsync(module.Name, message, claimToken, ct) is { } raised)
                {
                    followUps.AddRange(raised);
                    processed++;
                }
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
            var claimToken = Guid.NewGuid();
            IReadOnlyList<OutboxMessage> claimed;
            using (var scope = _scopeFactory.CreateScope())
                claimed = await Store(scope, module.Name).ClaimAsync(ids, ids.Count, Lease, claimToken, ct);

            foreach (var message in claimed)
            {
                if (await ProcessAsync(module.Name, message, claimToken, ct) is { } raised)
                    followUps.AddRange(raised);
            }
        }

        // Events raised by handlers (for example a confirmation after a payment) are delivered in the same pass.
        if (followUps.Count > 0 && depth < MaxChainDepth)
            await DispatchAsync(followUps, depth + 1, ct);
    }

    private TimeSpan Lease => TimeSpan.FromSeconds(_options.LeaseSeconds);

    // Each handler runs in its own DI scope, so one failing handler neither blocks the others nor leaves tracked
    // changes behind for them. Handlers are idempotent through the inbox, so a retry only re-runs what failed.
    // Null when the message was not handled here because this claim no longer holds its lease.
    private async Task<IReadOnlyList<PendingIntegrationEvent>?> ProcessAsync(string module, OutboxMessage message, Guid claimToken, CancellationToken ct)
    {
        // A batch is handled one message after another, so the lease taken at the claim may have run out by now: renew it
        // for this message, and leave the message to the dispatcher that re-claimed it when the renewal fails.
        using (var scope = _scopeFactory.CreateScope())
        {
            if (!await Store(scope, module).RenewLeaseAsync(message.Id, claimToken, Lease, CancellationToken.None))
            {
                _logger.LogInformation("Integration event {EventId} ({EventType}) was re-claimed by another dispatcher; skipped here.", message.Id, message.EventType);
                return null;
            }
        }

        using var activity = ErpTelemetry.StartOutboxMessage(module, message.EventType);
        activity?.SetTag("messaging.message.id", message.Id.ToString());
        var started = Stopwatch.GetTimestamp();
        using var collector = IntegrationEventCollector.BeginScope();
        var failures = new List<string>();
        var deliverable = true;

        try
        {
            var integrationEvent = IntegrationEventSerializer.Deserialize(message.EventType, message.Payload);
            var handlerType = typeof(INotificationHandler<>).MakeGenericType(integrationEvent.GetType());
            var invoker = Invokers.GetOrAdd(integrationEvent.GetType(), type =>
                InvokeMethod.MakeGenericMethod(type).CreateDelegate<Func<object, IntegrationEvent, CancellationToken, Task>>());

            int handlerCount;
            using (var countScope = _scopeFactory.CreateScope())
                handlerCount = countScope.ServiceProvider.GetServices(handlerType).Count();

            // An event nobody handles would otherwise count as delivered and be lost: it is dead-lettered at once and
            // stays visible to the platform owner until a handler exists and it is requeued.
            if (handlerCount == 0)
            {
                deliverable = false;
                failures.Add("Dispatcher: no handler is registered for this event type.");
            }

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

        bool recorded;
        using (var scope = _scopeFactory.CreateScope())
        {
            var store = Store(scope, module);
            if (failures.Count == 0)
            {
                recorded = await store.MarkProcessedAsync(message.Id, claimToken, CancellationToken.None);
            }
            else
            {
                var next = !deliverable || message.Attempts >= _options.MaxAttempts
                    ? (DateTimeOffset?)null
                    : DateTimeOffset.UtcNow.Add(_options.RetryDelay(message.Attempts));
                if (!deliverable)
                    _logger.LogError("Integration event {EventId} ({EventType}) has no handler and was dead-lettered.", message.Id, message.EventType);
                else if (next is null)
                    _logger.LogError("Integration event {EventId} ({EventType}) was dead-lettered after {Attempts} attempts.", message.Id, message.EventType, message.Attempts);
                recorded = await store.MarkFailedAsync(message.Id, claimToken, string.Join(" | ", failures), next, CancellationToken.None);
            }
        }

        // The lease ran out while the handlers ran and another dispatcher owns the message now; its outcome wins, and the
        // inbox keeps the handlers' effects single.
        if (!recorded)
            _logger.LogWarning("The lease on integration event {EventId} ({EventType}) was lost while it was handled; the outcome was left to the current owner.", message.Id, message.EventType);

        var outcome = failures.Count == 0 ? ErpTelemetry.OutcomeSuccess : ErpTelemetry.OutcomeFailure;
        if (failures.Count > 0)
            activity?.SetStatus(ActivityStatusCode.Error, deliverable ? "handler failed" : "no handler");
        ErpTelemetry.RecordOutboxMessage(module, message.EventType, outcome, Stopwatch.GetElapsedTime(started));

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
