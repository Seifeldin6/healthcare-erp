using System.Linq.Expressions;
using System.Reflection;
using Erp.SharedKernel.Entities;
using Microsoft.EntityFrameworkCore;

namespace Erp.SharedKernel.Sync;

public enum SyncOperation
{
    Upsert,
    Delete
}

public sealed class SyncOptions
{
    public const string SectionName = "Sync";
    public const int DefaultPageSize = 100;
    public const int MaxPageSize = 500;

    // Operational feeds (slots, bookings) only carry records scheduled from this many days ago onwards, so a new device
    // downloads a recent window instead of the whole history.
    public int OperationalWindowDays { get; set; } = 30;
}

public sealed record SyncFeedRequest(string? Cursor = null, int? Limit = null)
{
    public int EffectiveLimit => Limit ?? SyncOptions.DefaultPageSize;
}

// Data is null for a tombstone (Delete): a deleted record's content is never sent again.
public sealed record SyncChange<T>(
    Guid Id,
    SyncOperation Operation,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt,
    T? Data)
    where T : class;

public sealed record SyncFeedResponse<T>(
    string Collection,
    IReadOnlyList<SyncChange<T>> Changes,
    string NextCursor,
    bool HasMore,
    DateTimeOffset ServerTimeUtc)
    where T : class;

public static class SyncFeedReader
{
    // Oldest transaction still running anywhere in the cluster. Every transaction below it has finished, and every
    // transaction that commits later has an id at or above it, so rows below it form a stable, gap-free prefix.
    public static Task<long> GetWatermarkAsync(DbContext db, CancellationToken ct)
        => db.Database
            .SqlQueryRaw<long>("SELECT pg_snapshot_xmin(pg_current_snapshot())::text::bigint AS \"Value\"")
            .SingleAsync(ct);

    public static async Task<SyncFeedResponse<TDto>> ReadAsync<TEntity, TDto>(
        DbContext db,
        IQueryable<TEntity> scoped,
        SyncCursor cursor,
        int limit,
        Expression<Func<TEntity, TDto>> projection,
        CancellationToken ct)
        where TEntity : BaseEntity
        where TDto : class
    {
        var watermark = await GetWatermarkAsync(db, ct);
        var transactionId = cursor.TransactionId;
        var sequence = cursor.Sequence;

        var rows = await scoped
            .AsNoTracking()
            .Where(e => EF.Property<long>(e, SyncTracking.TransactionIdProperty) < watermark &&
                        (EF.Property<long>(e, SyncTracking.TransactionIdProperty) > transactionId ||
                         (EF.Property<long>(e, SyncTracking.TransactionIdProperty) == transactionId &&
                          EF.Property<long>(e, SyncTracking.SequenceProperty) > sequence)))
            .OrderBy(e => EF.Property<long>(e, SyncTracking.TransactionIdProperty))
            .ThenBy(e => EF.Property<long>(e, SyncTracking.SequenceProperty))
            .Select(RowProjection(projection))
            .Take(limit + 1)
            .ToListAsync(ct);

        var hasMore = rows.Count > limit;
        if (hasMore)
            rows.RemoveAt(rows.Count - 1);

        var next = rows.Count == 0
            ? cursor
            : cursor with { TransactionId = rows[^1].TransactionId, Sequence = rows[^1].Sequence };

        var changes = rows
            .Select(r => new SyncChange<TDto>(
                r.Id,
                r.IsDeleted ? SyncOperation.Delete : SyncOperation.Upsert,
                r.CreatedAt,
                r.UpdatedAt,
                r.DeletedAt,
                r.IsDeleted ? null : r.Data))
            .ToList();

        return new SyncFeedResponse<TDto>(cursor.Collection, changes, next.Encode(), hasMore, DateTimeOffset.UtcNow);
    }

    private static Expression<Func<TEntity, SyncRow<TDto>>> RowProjection<TEntity, TDto>(Expression<Func<TEntity, TDto>> projection)
        where TEntity : BaseEntity
    {
        var entity = projection.Parameters[0];
        var efProperty = typeof(EF).GetMethod(nameof(EF.Property), BindingFlags.Public | BindingFlags.Static)!.MakeGenericMethod(typeof(long));
        var rowType = typeof(SyncRow<TDto>);

        MemberAssignment Bind(string member, Expression value) => Expression.Bind(rowType.GetProperty(member)!, value);

        var body = Expression.MemberInit(
            Expression.New(rowType),
            Bind(nameof(SyncRow<TDto>.TransactionId), Expression.Call(efProperty, entity, Expression.Constant(SyncTracking.TransactionIdProperty))),
            Bind(nameof(SyncRow<TDto>.Sequence), Expression.Call(efProperty, entity, Expression.Constant(SyncTracking.SequenceProperty))),
            Bind(nameof(SyncRow<TDto>.Id), Expression.Property(entity, nameof(BaseEntity.Id))),
            Bind(nameof(SyncRow<TDto>.IsDeleted), Expression.Property(entity, nameof(BaseEntity.IsDeleted))),
            Bind(nameof(SyncRow<TDto>.CreatedAt), Expression.Property(entity, nameof(BaseEntity.CreatedAt))),
            Bind(nameof(SyncRow<TDto>.UpdatedAt), Expression.Property(entity, nameof(BaseEntity.UpdatedAt))),
            Bind(nameof(SyncRow<TDto>.DeletedAt), Expression.Property(entity, nameof(BaseEntity.DeletedAt))),
            Bind(nameof(SyncRow<TDto>.Data), projection.Body));

        return Expression.Lambda<Func<TEntity, SyncRow<TDto>>>(body, entity);
    }

    internal sealed class SyncRow<TDto>
    {
        public long TransactionId { get; init; }
        public long Sequence { get; init; }
        public Guid Id { get; init; }
        public bool IsDeleted { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }
        public DateTimeOffset? DeletedAt { get; init; }
        public TDto? Data { get; init; }
    }
}
