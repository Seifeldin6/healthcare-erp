using Erp.SharedKernel.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.SharedKernel.Sync;

// Change-feed bookkeeping maintained by the database, not by application code: a trigger stamps every insert and update
// (including ExecuteUpdate and raw SQL) with the writing transaction id and a sequence number, and fills UpdatedAt with
// the server time when the statement did not set it. Feeds page by (transaction id, sequence) and only return rows of
// transactions older than the oldest still running one, so a transaction that commits late is never skipped.
public static class SyncTracking
{
    public const string TransactionIdProperty = "SyncTxId";
    public const string SequenceProperty = "SyncSeq";
    public const string SequenceName = "sync_sequence";
    public const string TriggerFunctionName = "erp_sync_track";

    public static ModelBuilder HasSyncSequence(this ModelBuilder modelBuilder, string schema)
    {
        modelBuilder.HasSequence<long>(SequenceName, schema);
        return modelBuilder;
    }

    public static EntityTypeBuilder<TEntity> IsSyncTracked<TEntity>(this EntityTypeBuilder<TEntity> builder, string schema)
        where TEntity : BaseEntity
    {
        builder.Property<long>(TransactionIdProperty)
            .HasDefaultValue(0L)
            .ValueGeneratedOnAddOrUpdate();
        builder.Property<long>(SequenceProperty)
            .HasDefaultValueSql($"nextval('{schema}.{SequenceName}')")
            .ValueGeneratedOnAddOrUpdate();
        builder.HasIndex(TransactionIdProperty, SequenceProperty);
        return builder;
    }

    public static string CreateTriggerFunctionSql(string schema) => $$"""
        CREATE OR REPLACE FUNCTION "{{schema}}".{{TriggerFunctionName}}() RETURNS trigger LANGUAGE plpgsql AS $fn$
        BEGIN
            NEW."{{TransactionIdProperty}}" := pg_current_xact_id()::text::bigint;
            NEW."{{SequenceProperty}}" := nextval('{{schema}}.{{SequenceName}}');
            IF TG_OP = 'UPDATE' AND NEW."UpdatedAt" IS NOT DISTINCT FROM OLD."UpdatedAt" THEN
                NEW."UpdatedAt" := now();
            END IF;
            RETURN NEW;
        END;
        $fn$;
        """;

    public static string DropTriggerFunctionSql(string schema)
        => $"DROP FUNCTION IF EXISTS \"{schema}\".{TriggerFunctionName}();";

    public static string CreateTriggerSql(string schema, string table)
        => $"CREATE TRIGGER trg_{table}_sync_track BEFORE INSERT OR UPDATE ON \"{schema}\".\"{table}\" " +
           $"FOR EACH ROW EXECUTE FUNCTION \"{schema}\".{TriggerFunctionName}();";

    public static string DropTriggerSql(string schema, string table)
        => $"DROP TRIGGER IF EXISTS trg_{table}_sync_track ON \"{schema}\".\"{table}\";";
}
