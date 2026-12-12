namespace Erp.SharedKernel.Messaging;

// The DbContext type tells the dispatcher which module's outbox holds the event.
public sealed record PendingIntegrationEvent(Type ContextType, Guid EventId);

// Tracks the events enqueued in the current request (or handler invocation) so they can be dispatched right after
// commit. The outbox row is the source of truth; an id whose transaction rolled back simply finds no row.
public static class IntegrationEventCollector
{
    private static readonly AsyncLocal<List<PendingIntegrationEvent>?> Current = new();

    public static IDisposable BeginScope()
    {
        var previous = Current.Value;
        Current.Value = [];
        return new Scope(previous);
    }

    internal static void Track(Type contextType, Guid eventId)
    {
        var bag = Current.Value;
        if (bag is null)
            return;
        lock (bag)
            bag.Add(new PendingIntegrationEvent(contextType, eventId));
    }

    public static IReadOnlyList<PendingIntegrationEvent> TakeAll()
    {
        var bag = Current.Value;
        if (bag is null)
            return [];
        lock (bag)
        {
            var ids = bag.Distinct().ToList();
            bag.Clear();
            return ids;
        }
    }

    private sealed class Scope(List<PendingIntegrationEvent>? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
