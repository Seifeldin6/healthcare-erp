using Microsoft.EntityFrameworkCore;

namespace Erp.SharedKernel.Patients;

// One row a patient merge moved from the source to the target patient, kept in the owning module's schema, so an undo
// moves exactly those rows back (rows created for the target after the merge stay with the target).
public class PatientRecordMove
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid MergeId { get; private set; }
    public string EntityType { get; private set; } = string.Empty;
    public Guid EntityId { get; private set; }
    public Guid SourcePatientId { get; private set; }
    public Guid TargetPatientId { get; private set; }
    public DateTimeOffset MovedAtUtc { get; private set; }
    public DateTimeOffset? RevertedAtUtc { get; private set; }

    private PatientRecordMove() { }

    public static PatientRecordMove Record(Guid mergeId, string entityType, Guid entityId, Guid sourcePatientId, Guid targetPatientId, DateTimeOffset now)
        => new()
        {
            MergeId = mergeId,
            EntityType = entityType,
            EntityId = entityId,
            SourcePatientId = sourcePatientId,
            TargetPatientId = targetPatientId,
            MovedAtUtc = now
        };

    public void Revert(DateTimeOffset now) => RevertedAtUtc = now;
}

public static class PatientRecordMoves
{
    // A row with this entity type records that the merge was undone in this module (EntityId is the merge id). A merge
    // message retried after the undo finds it and moves nothing, so an undone merge is never applied again.
    public const string MergeUndoneMarker = "MergeUndone";

    // "MRGE": namespace of the per-merge lock shared by a module's merge and undo handlers.
    private const int MergeLockNamespace = 0x4D52_4745;

    // Serializes a module's merge and undo handlers of one merge (transaction-scoped), so the undo either sees the moves
    // the merge committed or leaves its marker before the merge looks for it.
    public static Task LockMergeAsync(DbContext db, Guid mergeId, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock({MergeLockNamespace}, {BitConverter.ToInt32(mergeId.ToByteArray(), 0)})", ct);

    public static Task<bool> IsUndoneAsync(DbContext db, Guid mergeId, CancellationToken ct)
        => db.Set<PatientRecordMove>().AnyAsync(m => m.MergeId == mergeId && m.EntityType == MergeUndoneMarker, ct);

    // Called first by a module's merge handler: false when the merge was already undone here, so nothing may move.
    public static async Task<bool> MayApplyMergeAsync(DbContext db, Guid mergeId, CancellationToken ct)
    {
        await LockMergeAsync(db, mergeId, ct);
        return !await IsUndoneAsync(db, mergeId, ct);
    }

    public static PatientRecordMove UndoneMarker(Guid mergeId, Guid sourcePatientId, Guid targetPatientId, DateTimeOffset now)
    {
        var marker = PatientRecordMove.Record(mergeId, MergeUndoneMarker, mergeId, sourcePatientId, targetPatientId, now);
        marker.Revert(now);
        return marker;
    }

    public static ModelBuilder ApplyPatientRecordMoves(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PatientRecordMove>(builder =>
        {
            builder.ToTable("patient_record_moves");
            builder.HasKey(m => m.Id);
            builder.Property(m => m.Id).ValueGeneratedNever();
            builder.Property(m => m.EntityType).IsRequired().HasMaxLength(64);
            builder.Property(m => m.MovedAtUtc).IsRequired().HasColumnType("timestamptz");
            builder.Property(m => m.RevertedAtUtc).HasColumnType("timestamptz");
            builder.HasIndex(m => m.MergeId);
        });
        return modelBuilder;
    }

    // Sets PatientId from one patient to another on the rows of an entity's table that match the filter, and records each
    // moved row. Table and column names come from the EF model, never from input; the values are parameters.
    public static async Task<IReadOnlyList<Guid>> MoveAsync<TEntity>(
        DbContext db, Guid mergeId, Guid fromPatientId, Guid toPatientId, string filterColumn, Guid[] filterValues, DateTimeOffset now, CancellationToken ct)
        where TEntity : class
    {
        if (filterValues.Length == 0)
            return [];

        var table = TableOf<TEntity>(db);
#pragma warning disable EF1002
        var moved = await db.Database.SqlQueryRaw<Guid>(
            $"UPDATE {table} SET \"PatientId\" = {{0}} WHERE \"PatientId\" = {{1}} AND \"{filterColumn}\" = ANY({{2}}) RETURNING \"Id\" AS \"Value\"",
            toPatientId, fromPatientId, filterValues).ToListAsync(ct);
#pragma warning restore EF1002
        foreach (var id in moved)
            db.Set<PatientRecordMove>().Add(PatientRecordMove.Record(mergeId, typeof(TEntity).Name, id, fromPatientId, toPatientId, now));
        return moved;
    }

    // Moves back exactly the rows a merge moved (and only while they still belong to the target), marks the moves, and
    // leaves the undone marker for a merge message that has not been applied yet.
    public static async Task RevertAsync(
        DbContext db, Guid mergeId, Guid sourcePatientId, Guid targetPatientId, IReadOnlyCollection<Type> entityTypes, DateTimeOffset now, CancellationToken ct)
    {
        await LockMergeAsync(db, mergeId, ct);
        if (!await IsUndoneAsync(db, mergeId, ct))
            db.Set<PatientRecordMove>().Add(UndoneMarker(mergeId, sourcePatientId, targetPatientId, now));

        var moves = await db.Set<PatientRecordMove>().Where(m => m.MergeId == mergeId && m.RevertedAtUtc == null).ToListAsync(ct);
        foreach (var group in moves.GroupBy(m => m.EntityType))
        {
            var type = entityTypes.FirstOrDefault(t => t.Name == group.Key);
            if (type is null)
                continue;

            var table = TableOf(db, type);
            var first = group.First();
            var ids = group.Select(m => m.EntityId).ToArray();
#pragma warning disable EF1002
            await db.Database.ExecuteSqlRawAsync(
                $"UPDATE {table} SET \"PatientId\" = {{0}} WHERE \"PatientId\" = {{1}} AND \"Id\" = ANY({{2}})",
                [first.SourcePatientId, first.TargetPatientId, ids], ct);
#pragma warning restore EF1002
        }

        foreach (var move in moves)
            move.Revert(now);
    }

    private static string TableOf<TEntity>(DbContext db) => TableOf(db, typeof(TEntity));

    private static string TableOf(DbContext db, Type type)
    {
        var entity = db.Model.FindEntityType(type) ?? throw new InvalidOperationException($"{type.Name} is not mapped.");
        return $"\"{entity.GetSchema()}\".\"{entity.GetTableName()}\"";
    }
}
