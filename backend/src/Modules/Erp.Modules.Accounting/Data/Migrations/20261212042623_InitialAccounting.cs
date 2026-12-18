using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Erp.Modules.Accounting.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialAccounting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "accounting");

            migrationBuilder.CreateSequence(
                name: "sync_sequence",
                schema: "accounting");

            migrationBuilder.CreateTable(
                name: "billable_services",
                schema: "accounting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServiceType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    NameAr = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DoctorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    TaxCategory = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('accounting.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billable_services", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "charge_item_voids",
                schema: "accounting",
                columns: table => new
                {
                    ChargeItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceModule = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    VoidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    VoidedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_charge_item_voids", x => x.ChargeItemId);
                });

            migrationBuilder.CreateTable(
                name: "charge_items",
                schema: "accounting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractVersion = table.Column<int>(type: "integer", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    EncounterType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    EncounterId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServiceType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ServiceCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Description = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    SourceModule = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServiceUnitType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ServiceUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrderedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    PerformedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CaseSource = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    PayerId = table.Column<Guid>(type: "uuid", nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ListUnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    PriceSource = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    PriceListItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    PaymentMethod = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SettlementStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RenderedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    SourceEventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    VoidReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    VoidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    VoidedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_charge_items", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "accounting",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Handler = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ProcessedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inbox_messages", x => new { x.EventId, x.Handler });
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "accounting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    EventType = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Payload = table.Column<string>(type: "jsonb", nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    LockedUntilUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ProcessedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    DeadLetteredAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    LastError = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_messages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "patient_account_entries",
                schema: "accounting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    EncounterType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    EncounterId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ReceiptNumber = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_account_entries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "payers",
                schema: "accounting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    PayerType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "price_lists",
                schema: "accounting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PayerId = table.Column<Guid>(type: "uuid", nullable: true),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ArchivedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ArchivedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ArchiveReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('accounting.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_price_lists", x => x.Id);
                    table.ForeignKey(
                        name: "FK_price_lists_payers_PayerId",
                        column: x => x.PayerId,
                        principalSchema: "accounting",
                        principalTable: "payers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "price_list_items",
                schema: "accounting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PriceListId = table.Column<Guid>(type: "uuid", nullable: false),
                    BillableServiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ValidFromUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    ValidToUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangeReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('accounting.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_price_list_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_price_list_items_billable_services_BillableServiceId",
                        column: x => x.BillableServiceId,
                        principalSchema: "accounting",
                        principalTable: "billable_services",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_price_list_items_price_lists_PriceListId",
                        column: x => x.PriceListId,
                        principalSchema: "accounting",
                        principalTable: "price_lists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_billable_services_SyncTxId_SyncSeq",
                schema: "accounting",
                table: "billable_services",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_billable_services_TenantId_Code",
                schema: "accounting",
                table: "billable_services",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_billable_services_TenantId_ServiceType",
                schema: "accounting",
                table: "billable_services",
                columns: new[] { "TenantId", "ServiceType" });

            migrationBuilder.CreateIndex(
                name: "IX_charge_items_PatientId_EncounterType_EncounterId",
                schema: "accounting",
                table: "charge_items",
                columns: new[] { "PatientId", "EncounterType", "EncounterId" });

            migrationBuilder.CreateIndex(
                name: "IX_charge_items_TenantId_EncounterType_EncounterId",
                schema: "accounting",
                table: "charge_items",
                columns: new[] { "TenantId", "EncounterType", "EncounterId" });

            migrationBuilder.CreateIndex(
                name: "IX_charge_items_TenantId_PatientId_RenderedAtUtc",
                schema: "accounting",
                table: "charge_items",
                columns: new[] { "TenantId", "PatientId", "RenderedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_charge_items_TenantId_RenderedAtUtc",
                schema: "accounting",
                table: "charge_items",
                columns: new[] { "TenantId", "RenderedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_Sequence",
                schema: "accounting",
                table: "outbox_messages",
                column: "Sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_Status_NextAttemptAtUtc",
                schema: "accounting",
                table: "outbox_messages",
                columns: new[] { "Status", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_patient_account_entries_TenantId_EncounterType_EncounterId",
                schema: "accounting",
                table: "patient_account_entries",
                columns: new[] { "TenantId", "EncounterType", "EncounterId" });

            migrationBuilder.CreateIndex(
                name: "IX_payers_TenantId_Name",
                schema: "accounting",
                table: "payers",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_price_list_items_BillableServiceId",
                schema: "accounting",
                table: "price_list_items",
                column: "BillableServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_price_list_items_current",
                schema: "accounting",
                table: "price_list_items",
                columns: new[] { "PriceListId", "BillableServiceId" },
                unique: true,
                filter: "\"ValidToUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_price_list_items_PriceListId_BillableServiceId_ValidFromUtc",
                schema: "accounting",
                table: "price_list_items",
                columns: new[] { "PriceListId", "BillableServiceId", "ValidFromUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_price_list_items_SyncTxId_SyncSeq",
                schema: "accounting",
                table: "price_list_items",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_price_list_items_TenantId",
                schema: "accounting",
                table: "price_list_items",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_price_lists_PayerId",
                schema: "accounting",
                table: "price_lists",
                column: "PayerId");

            migrationBuilder.CreateIndex(
                name: "IX_price_lists_SyncTxId_SyncSeq",
                schema: "accounting",
                table: "price_lists",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_price_lists_TenantId_Kind_Status",
                schema: "accounting",
                table: "price_lists",
                columns: new[] { "TenantId", "Kind", "Status" });

            // One active default list per tenant, kind, payer and branch scope; NULL payer and branch compare equal here.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX "UX_price_lists_default_scope" ON "accounting"."price_lists"
                    ("TenantId", "Kind", COALESCE("PayerId", '00000000-0000-0000-0000-000000000000'::uuid), COALESCE("BranchId", '00000000-0000-0000-0000-000000000000'::uuid))
                    WHERE "IsDefault" AND "Status" = 'Active' AND NOT "IsDeleted";
                """);

            // The SQL is written out here, not taken from SyncTracking, so this migration never changes once applied.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION "accounting".erp_sync_track() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    NEW."SyncTxId" := pg_current_xact_id()::text::bigint;
                    NEW."SyncSeq" := nextval('accounting.sync_sequence');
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
                    $"CREATE TRIGGER trg_{table}_sync_track BEFORE INSERT OR UPDATE ON \"accounting\".\"{table}\" " +
                    "FOR EACH ROW EXECUTE FUNCTION \"accounting\".erp_sync_track();");
            }
        }

        private static readonly string[] SyncedTables = ["billable_services", "price_lists", "price_list_items"];

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in SyncedTables)
                migrationBuilder.Sql($"DROP TRIGGER IF EXISTS trg_{table}_sync_track ON \"accounting\".\"{table}\";");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS \"accounting\".erp_sync_track();");
            migrationBuilder.Sql("DROP INDEX IF EXISTS \"accounting\".\"UX_price_lists_default_scope\";");

            migrationBuilder.DropTable(
                name: "charge_item_voids",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "charge_items",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "patient_account_entries",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "price_list_items",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "billable_services",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "price_lists",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "payers",
                schema: "accounting");

            migrationBuilder.DropSequence(
                name: "sync_sequence",
                schema: "accounting");
        }
    }
}
