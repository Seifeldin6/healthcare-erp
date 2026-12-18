using Microsoft.EntityFrameworkCore;

namespace Erp.SharedKernel.Messaging;

public sealed record OutboxMessageSummary(
    string Module,
    Guid Id,
    string EventType,
    OutboxMessageStatus Status,
    int Attempts,
    DateTimeOffset OccurredAtUtc,
    DateTimeOffset NextAttemptAtUtc,
    DateTimeOffset? ProcessedAtUtc,
    DateTimeOffset? DeadLetteredAtUtc,
    string? LastError);

// One store per module DbContext; the dispatcher, the retention job and the platform owner console use it without
// touching another module's DbContext directly.
public interface IOutboxStore
{
    string Module { get; }

    Type ContextType { get; }

    // Leases due messages to one claim; every later call about them names the same claim token.
    Task<IReadOnlyList<OutboxMessage>> ClaimAsync(IReadOnlyCollection<Guid>? ids, int batchSize, TimeSpan lease, Guid claimToken, CancellationToken ct);

    // False when the lease was lost (it expired and another dispatcher claimed the message, or it was already resolved).
    Task<bool> RenewLeaseAsync(Guid id, Guid claimToken, TimeSpan lease, CancellationToken ct);

    Task<bool> MarkProcessedAsync(Guid id, Guid claimToken, CancellationToken ct);

    Task<bool> MarkFailedAsync(Guid id, Guid claimToken, string error, DateTimeOffset? nextAttemptAtUtc, CancellationToken ct);

    Task<IReadOnlyList<OutboxMessageSummary>> ListAsync(OutboxMessageStatus status, int take, CancellationToken ct);

    Task<int> CountAsync(OutboxMessageStatus status, CancellationToken ct);

    Task<bool> RequeueAsync(Guid id, CancellationToken ct);

    // Ids of the messages that may still be delivered (pending, in flight or dead-lettered).
    Task<IReadOnlyList<Guid>> ListUndeliveredIdsAsync(CancellationToken ct);

    // Deletes one batch of messages processed before the cutoff; dead letters are never deleted.
    Task<int> PurgeProcessedAsync(DateTimeOffset processedBeforeUtc, int batchSize, CancellationToken ct);

    // Deletes one batch of inbox records written before the cutoff, except those of events that may still be delivered.
    Task<int> PurgeInboxAsync(DateTimeOffset processedBeforeUtc, IReadOnlyCollection<Guid> keepEventIds, int batchSize, CancellationToken ct);
}

public sealed class OutboxStore<TContext> : IOutboxStore where TContext : DbContext
{
    private readonly TContext _db;

    public OutboxStore(TContext db, string module)
    {
        _db = db;
        Module = module;
    }

    public string Module { get; }

    public Type ContextType => typeof(TContext);

    private DbSet<OutboxMessage> Messages => _db.Set<OutboxMessage>();

    // Leases due messages with FOR UPDATE SKIP LOCKED, so several API instances never deliver the same message at
    // the same time; an expired lease (crashed instance) makes the message due again.
    public async Task<IReadOnlyList<OutboxMessage>> ClaimAsync(IReadOnlyCollection<Guid>? ids, int batchSize, TimeSpan lease, Guid claimToken, CancellationToken ct)
    {
        var table = TableName<OutboxMessage>();
        var now = DateTimeOffset.UtcNow;
        var idFilter = ids is null ? string.Empty : "AND \"Id\" = ANY({4})";

        var sql = $$"""
            UPDATE {{table}}
            SET "Status" = 'Processing', "LockedUntilUtc" = {0}, "LockedBy" = {3}, "Attempts" = "Attempts" + 1
            WHERE "Id" IN (
                SELECT "Id" FROM {{table}}
                WHERE (("Status" = 'Pending' AND "NextAttemptAtUtc" <= {1}) OR ("Status" = 'Processing' AND "LockedUntilUtc" < {1}))
                {{idFilter}}
                ORDER BY "Sequence"
                LIMIT {2}
                FOR UPDATE SKIP LOCKED)
            RETURNING *
            """;

        object[] parameters = ids is null
            ? [now.Add(lease), now, batchSize, claimToken]
            : [now.Add(lease), now, batchSize, claimToken, ids.ToArray()];

        var claimed = await Messages.FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(ct);
        return claimed.OrderBy(m => m.Sequence).ToList();
    }

    public async Task<bool> RenewLeaseAsync(Guid id, Guid claimToken, TimeSpan lease, CancellationToken ct)
    {
        DateTimeOffset? lockedUntil = DateTimeOffset.UtcNow.Add(lease);
        return await Held(id, claimToken).ExecuteUpdateAsync(setters => setters
            .SetProperty(m => m.LockedUntilUtc, lockedUntil), ct) == 1;
    }

    public async Task<bool> MarkProcessedAsync(Guid id, Guid claimToken, CancellationToken ct)
        => await Held(id, claimToken).ExecuteUpdateAsync(setters => setters
            .SetProperty(m => m.Status, OutboxMessageStatus.Processed)
            .SetProperty(m => m.ProcessedAtUtc, DateTimeOffset.UtcNow)
            .SetProperty(m => m.LockedUntilUtc, (DateTimeOffset?)null)
            .SetProperty(m => m.LockedBy, (Guid?)null)
            .SetProperty(m => m.LastError, (string?)null), ct) == 1;

    // nextAttemptAtUtc null means the message ran out of attempts (or can never be delivered) and is dead-lettered.
    public async Task<bool> MarkFailedAsync(Guid id, Guid claimToken, string error, DateTimeOffset? nextAttemptAtUtc, CancellationToken ct)
    {
        var truncated = error.Length > 2000 ? error[..2000] : error;
        var now = DateTimeOffset.UtcNow;
        var updated = nextAttemptAtUtc is { } next
            ? await Held(id, claimToken).ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.Status, OutboxMessageStatus.Pending)
                .SetProperty(m => m.NextAttemptAtUtc, next)
                .SetProperty(m => m.LockedUntilUtc, (DateTimeOffset?)null)
                .SetProperty(m => m.LockedBy, (Guid?)null)
                .SetProperty(m => m.LastError, truncated), ct)
            : await Held(id, claimToken).ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.Status, OutboxMessageStatus.DeadLettered)
                .SetProperty(m => m.DeadLetteredAtUtc, now)
                .SetProperty(m => m.LockedUntilUtc, (DateTimeOffset?)null)
                .SetProperty(m => m.LockedBy, (Guid?)null)
                .SetProperty(m => m.LastError, truncated), ct);
        return updated == 1;
    }

    public async Task<IReadOnlyList<OutboxMessageSummary>> ListAsync(OutboxMessageStatus status, int take, CancellationToken ct)
        => await Messages.AsNoTracking()
            .Where(m => m.Status == status)
            .OrderByDescending(m => m.Sequence)
            .Take(take)
            .Select(m => new OutboxMessageSummary(
                Module, m.Id, m.EventType, m.Status, m.Attempts, m.OccurredAtUtc, m.NextAttemptAtUtc, m.ProcessedAtUtc, m.DeadLetteredAtUtc, m.LastError))
            .ToListAsync(ct);

    public Task<int> CountAsync(OutboxMessageStatus status, CancellationToken ct)
        => Messages.AsNoTracking().CountAsync(m => m.Status == status, ct);

    public async Task<bool> RequeueAsync(Guid id, CancellationToken ct)
        => await Messages
            .Where(m => m.Id == id && m.Status == OutboxMessageStatus.DeadLettered)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.Status, OutboxMessageStatus.Pending)
                .SetProperty(m => m.Attempts, 0)
                .SetProperty(m => m.NextAttemptAtUtc, DateTimeOffset.UtcNow)
                .SetProperty(m => m.LockedBy, (Guid?)null)
                .SetProperty(m => m.DeadLetteredAtUtc, (DateTimeOffset?)null), ct) == 1;

    public async Task<IReadOnlyList<Guid>> ListUndeliveredIdsAsync(CancellationToken ct)
        => await Messages.AsNoTracking()
            .Where(m => m.Status != OutboxMessageStatus.Processed)
            .Select(m => m.Id)
            .ToListAsync(ct);

    public Task<int> PurgeProcessedAsync(DateTimeOffset processedBeforeUtc, int batchSize, CancellationToken ct)
    {
        var table = TableName<OutboxMessage>();
        var sql = $$"""
            DELETE FROM {{table}}
            WHERE "Id" IN (
                SELECT "Id" FROM {{table}}
                WHERE "Status" = 'Processed' AND "ProcessedAtUtc" < {0}
                ORDER BY "ProcessedAtUtc"
                LIMIT {1}
                FOR UPDATE SKIP LOCKED)
            """;
        return ExecuteAsync(sql, [processedBeforeUtc, batchSize], ct);
    }

    public Task<int> PurgeInboxAsync(DateTimeOffset processedBeforeUtc, IReadOnlyCollection<Guid> keepEventIds, int batchSize, CancellationToken ct)
    {
        var table = TableName<InboxMessage>();
        var sql = $$"""
            DELETE FROM {{table}}
            WHERE ("EventId", "Handler") IN (
                SELECT "EventId", "Handler" FROM {{table}}
                WHERE "ProcessedAtUtc" < {0} AND NOT ("EventId" = ANY({1}))
                ORDER BY "ProcessedAtUtc"
                LIMIT {2}
                FOR UPDATE SKIP LOCKED)
            """;
        return ExecuteAsync(sql, [processedBeforeUtc, keepEventIds.ToArray(), batchSize], ct);
    }

    private IQueryable<OutboxMessage> Held(Guid id, Guid claimToken)
        => Messages.Where(m => m.Id == id && m.Status == OutboxMessageStatus.Processing && m.LockedBy == claimToken);

    private Task<int> ExecuteAsync(string sql, object[] parameters, CancellationToken ct)
        => _db.Database.ExecuteSqlRawAsync(sql, parameters, ct);

    // Table names come from the EF model, never from input; the values are parameters.
    private string TableName<TEntity>()
    {
        var entity = _db.Model.FindEntityType(typeof(TEntity))!;
        return $"\"{entity.GetSchema()}\".\"{entity.GetTableName()}\"";
    }
}
