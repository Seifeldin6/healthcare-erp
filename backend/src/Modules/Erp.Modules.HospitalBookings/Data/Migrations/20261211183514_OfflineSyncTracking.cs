using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class OfflineSyncTracking : Migration
    {
        private static readonly string[] SyncedTables =
            ["hospital_centers", "departments", "schedule_slots", "bookings", "clinical_visits", "visit_prescriptions"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "sync_sequence",
                schema: "hospital_bookings");

            migrationBuilder.AddColumn<long>(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "visit_prescriptions",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('hospital_bookings.sync_sequence')");

            migrationBuilder.AddColumn<long>(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "visit_prescriptions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "schedule_slots",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('hospital_bookings.sync_sequence')");

            migrationBuilder.AddColumn<long>(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "schedule_slots",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "hospital_centers",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('hospital_bookings.sync_sequence')");

            migrationBuilder.AddColumn<long>(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "hospital_centers",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "departments",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('hospital_bookings.sync_sequence')");

            migrationBuilder.AddColumn<long>(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "departments",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "clinical_visits",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('hospital_bookings.sync_sequence')");

            migrationBuilder.AddColumn<long>(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "clinical_visits",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "bookings",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('hospital_bookings.sync_sequence')");

            migrationBuilder.AddColumn<long>(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "bookings",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateIndex(
                name: "IX_visit_prescriptions_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "visit_prescriptions",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_schedule_slots_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "schedule_slots",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_hospital_centers_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "hospital_centers",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_departments_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "departments",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_clinical_visits_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "clinical_visits",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_bookings_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "bookings",
                columns: new[] { "SyncTxId", "SyncSeq" });

            // The SQL is written out here, not taken from SyncTracking, so this applied migration never changes.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION "hospital_bookings".erp_sync_track() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    NEW."SyncTxId" := pg_current_xact_id()::text::bigint;
                    NEW."SyncSeq" := nextval('hospital_bookings.sync_sequence');
                    IF TG_OP = 'UPDATE' AND NEW."UpdatedAt" IS NOT DISTINCT FROM OLD."UpdatedAt" THEN
                        NEW."UpdatedAt" := now();
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                """);
            foreach (var table in SyncedTables)
            {
                migrationBuilder.Sql(
                    $"CREATE TRIGGER trg_{table}_sync_track BEFORE INSERT OR UPDATE ON \"hospital_bookings\".\"{table}\" " +
                    "FOR EACH ROW EXECUTE FUNCTION \"hospital_bookings\".erp_sync_track();");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in SyncedTables)
                migrationBuilder.Sql($"DROP TRIGGER IF EXISTS trg_{table}_sync_track ON \"hospital_bookings\".\"{table}\";");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS \"hospital_bookings\".erp_sync_track();");

            migrationBuilder.DropIndex(
                name: "IX_visit_prescriptions_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "visit_prescriptions");

            migrationBuilder.DropIndex(
                name: "IX_schedule_slots_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "schedule_slots");

            migrationBuilder.DropIndex(
                name: "IX_hospital_centers_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "hospital_centers");

            migrationBuilder.DropIndex(
                name: "IX_departments_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "departments");

            migrationBuilder.DropIndex(
                name: "IX_clinical_visits_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "clinical_visits");

            migrationBuilder.DropIndex(
                name: "IX_bookings_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "visit_prescriptions");

            migrationBuilder.DropColumn(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "visit_prescriptions");

            migrationBuilder.DropColumn(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "hospital_centers");

            migrationBuilder.DropColumn(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "hospital_centers");

            migrationBuilder.DropColumn(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "clinical_visits");

            migrationBuilder.DropColumn(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "clinical_visits");

            migrationBuilder.DropColumn(
                name: "SyncSeq",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "SyncTxId",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropSequence(
                name: "sync_sequence",
                schema: "hospital_bookings");
        }
    }
}
