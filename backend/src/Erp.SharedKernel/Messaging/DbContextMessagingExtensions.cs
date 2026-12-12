using Microsoft.EntityFrameworkCore;

namespace Erp.SharedKernel.Messaging;

public static class DbContextMessagingExtensions
{
    // Stages the event in this context's outbox; it is stored by the same SaveChanges/transaction as the state change.
    public static void AddIntegrationEvent(this DbContext db, IntegrationEvent integrationEvent)
    {
        db.Set<OutboxMessage>().Add(OutboxMessage.Create(
            integrationEvent.EventId,
            IntegrationEventSerializer.TypeName(integrationEvent.GetType()),
            IntegrationEventSerializer.Serialize(integrationEvent),
            DateTimeOffset.UtcNow));
        IntegrationEventCollector.Track(db.GetType(), integrationEvent.EventId);
    }

    // Runs a handler at most once per event: the inbox row and the handler's changes commit in one transaction, and a
    // concurrent duplicate delivery waits on the inbox key and then skips. Pushes the handler sends through AfterCommit
    // go out only after that commit.
    public static async Task HandleOnceAsync(
        this DbContext db,
        IntegrationEvent integrationEvent,
        string handlerName,
        Func<CancellationToken, Task> handle,
        CancellationToken ct)
    {
        AfterCommit.Scope afterCommit;
        using (afterCommit = AfterCommit.Begin())
        {
            if (!await HandleInTransactionAsync(db, integrationEvent, handlerName, handle, ct))
                return;
        }

        await afterCommit.FlushAsync();
    }

    private static async Task<bool> HandleInTransactionAsync(
        DbContext db,
        IntegrationEvent integrationEvent,
        string handlerName,
        Func<CancellationToken, Task> handle,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var inbox = db.Model.FindEntityType(typeof(InboxMessage))!;
        var table = $"\"{inbox.GetSchema()}\".\"{inbox.GetTableName()}\"";
        // The table name comes from the EF model, never from input; the values are parameters.
#pragma warning disable EF1002
        var inserted = await db.Database.ExecuteSqlRawAsync(
            $"INSERT INTO {table} (\"EventId\", \"Handler\", \"ProcessedAtUtc\") VALUES ({{0}}, {{1}}, {{2}}) ON CONFLICT DO NOTHING",
            [integrationEvent.EventId, handlerName, DateTimeOffset.UtcNow],
            ct);
#pragma warning restore EF1002

        if (inserted == 0)
        {
            await transaction.RollbackAsync(ct);
            return false;
        }

        await handle(ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
