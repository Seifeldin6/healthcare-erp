using Erp.SharedKernel.Pagination;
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

// One store per module DbContext; the dispatcher and the platform owner console use it without touching another
// module's DbContext directly.
public interface IOutboxStore
{
    string Module { get; }

    Type ContextType { get; }

    Task<IReadOnlyList<OutboxMessage>> ClaimAsync(IReadOnlyCollection<Guid>? ids, int batchSize, TimeSpan lease, CancellationToken ct);

    Task MarkProcessedAsync(Guid id, CancellationToken ct);

    Task MarkFailedAsync(Guid id, string error, DateTimeOffset? nextAttemptAtUtc, CancellationToken ct);

    Task<IReadOnlyList<OutboxMessageSummary>> ListAsync(OutboxMessageStatus status, int take, CancellationToken ct);

    Task<int> CountAsync(OutboxMessageStatus status, CancellationToken ct);

    Task<bool> RequeueAsync(Guid id, CancellationToken ct);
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
    public async Task<IReadOnlyList<OutboxMessage>> ClaimAsync(IReadOnlyCollection<Guid>? ids, int batchSize, TimeSpan lease, CancellationToken ct)
    {
        var entity = _db.Model.FindEntityType(typeof(OutboxMessage))!;
        var table = $"\"{entity.GetSchema()}\".\"{entity.GetTableName()}\"";
        var now = DateTimeOffset.UtcNow;
        var idFilter = ids is null ? string.Empty : "AND \"Id\" = ANY({3})";

        var sql = $$"""
            UPDATE {{table}}
            SET "Status" = 'Processing', "LockedUntilUtc" = {0}, "Attempts" = "Attempts" + 1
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
            ? [now.Add(lease), now, batchSize]
            : [now.Add(lease), now, batchSize, ids.ToArray()];

        var claimed = await Messages.FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(ct);
        return claimed.OrderBy(m => m.Sequence).ToList();
    }

    public Task MarkProcessedAsync(Guid id, CancellationToken ct)
        => Messages.Where(m => m.Id == id).ExecuteUpdateAsync(setters => setters
            .SetProperty(m => m.Status, OutboxMessageStatus.Processed)
            .SetProperty(m => m.ProcessedAtUtc, DateTimeOffset.UtcNow)
            .SetProperty(m => m.LockedUntilUtc, (DateTimeOffset?)null)
            .SetProperty(m => m.LastError, (string?)null), ct);

    // nextAttemptAtUtc null means the message ran out of attempts and is dead-lettered.
    public Task MarkFailedAsync(Guid id, string error, DateTimeOffset? nextAttemptAtUtc, CancellationToken ct)
    {
        var truncated = error.Length > 2000 ? error[..2000] : error;
        var now = DateTimeOffset.UtcNow;
        return nextAttemptAtUtc is { } next
            ? Messages.Where(m => m.Id == id).ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.Status, OutboxMessageStatus.Pending)
                .SetProperty(m => m.NextAttemptAtUtc, next)
                .SetProperty(m => m.LockedUntilUtc, (DateTimeOffset?)null)
                .SetProperty(m => m.LastError, truncated), ct)
            : Messages.Where(m => m.Id == id).ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.Status, OutboxMessageStatus.DeadLettered)
                .SetProperty(m => m.DeadLetteredAtUtc, now)
                .SetProperty(m => m.LockedUntilUtc, (DateTimeOffset?)null)
                .SetProperty(m => m.LastError, truncated), ct);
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
                .SetProperty(m => m.DeadLetteredAtUtc, (DateTimeOffset?)null), ct) == 1;
}
