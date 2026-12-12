using System.Data;
using Erp.Modules.Core.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Erp.MediaWorker.Queue;

// The queue is core.stored_files itself: a confirmed upload is Queued, and a worker claims one job at a time with an
// atomic UPDATE. Fair order: partitions with fewer jobs in processing first, then each partition's oldest job before
// any partition's second job (round robin), then age. A busy hospital therefore never starves a small clinic.
public sealed class MediaJobQueue
{
    // Claims are serialized so the per-partition limit is exact across worker instances.
    private const long ClaimLockKey = 0x4D45444941514C4B;

    private const string ClaimSql = """
        UPDATE core.stored_files AS f
        SET "Status" = 'Processing', "LeaseUntilUtc" = @lease_until, "Attempts" = f."Attempts" + 1, "UpdatedAt" = @now
        WHERE f."Id" = (
            SELECT c."Id" FROM core.stored_files AS c
            WHERE NOT c."IsDeleted"
              AND ((c."Status" = 'Queued' AND (c."NextAttemptAtUtc" IS NULL OR c."NextAttemptAtUtc" <= @now))
                OR (c."Status" = 'Processing' AND c."LeaseUntilUtc" < @now))
              AND (NOT @restrict OR c."Id" = ANY(@ids))
              AND (SELECT count(*) FROM core.stored_files p
                   WHERE p."PartitionId" = c."PartitionId" AND p."Status" = 'Processing' AND p."LeaseUntilUtc" >= @now) < @max_per_partition
            ORDER BY
              (SELECT count(*) FROM core.stored_files p
               WHERE p."PartitionId" = c."PartitionId" AND p."Status" = 'Processing' AND p."LeaseUntilUtc" >= @now),
              (SELECT count(*) FROM core.stored_files q
               WHERE q."PartitionId" = c."PartitionId" AND q."Status" = 'Queued' AND q."QueuedAtUtc" < c."QueuedAtUtc"),
              c."QueuedAtUtc",
              c."Id"
            LIMIT 1
            FOR UPDATE SKIP LOCKED)
        RETURNING f."Id";
        """;

    private readonly CoreDbContext _db;

    public MediaJobQueue(CoreDbContext db)
    {
        _db = db;
    }

    // onlyFileIds restricts the claim (tests); a job whose lease expired (crashed worker) is claimed again.
    public async Task<Guid?> ClaimNextAsync(int maxPerPartition, TimeSpan lease, IReadOnlyCollection<Guid>? onlyFileIds, CancellationToken ct)
    {
        var connection = (NpgsqlConnection)_db.Database.GetDbConnection();
        var opened = false;
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(ct);
            opened = true;
        }

        try
        {
            await using var transaction = await connection.BeginTransactionAsync(ct);

            await using (var lockCommand = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@key)", connection, transaction))
            {
                lockCommand.Parameters.AddWithValue("key", ClaimLockKey);
                await lockCommand.ExecuteNonQueryAsync(ct);
            }

            var now = DateTimeOffset.UtcNow;
            Guid? claimed;
            await using (var command = new NpgsqlCommand(ClaimSql, connection, transaction))
            {
                command.Parameters.AddWithValue("now", now);
                command.Parameters.AddWithValue("lease_until", now.Add(lease));
                command.Parameters.AddWithValue("max_per_partition", (long)Math.Max(1, maxPerPartition));
                command.Parameters.AddWithValue("restrict", onlyFileIds is not null);
                command.Parameters.AddWithValue("ids", onlyFileIds?.ToArray() ?? Array.Empty<Guid>());
                claimed = await command.ExecuteScalarAsync(ct) as Guid?;
            }

            await transaction.CommitAsync(ct);
            return claimed;
        }
        finally
        {
            if (opened)
                await connection.CloseAsync();
        }
    }
}
