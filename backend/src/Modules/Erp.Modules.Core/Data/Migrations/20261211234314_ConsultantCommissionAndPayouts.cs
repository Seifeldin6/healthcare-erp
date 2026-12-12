using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class ConsultantCommissionAndPayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "consultant_commission_rates",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultantUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    EffectiveFromUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    SetByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consultant_commission_rates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_consultant_commission_rates_users_ConsultantUserId",
                        column: x => x.ConsultantUserId,
                        principalSchema: "core",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "consultant_payout_accounts",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultantUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    HolderName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    BankName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EncryptedDetails = table.Column<byte[]>(type: "bytea", nullable: false),
                    KeyId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MaskedSuffix = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    ChangedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consultant_payout_accounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_consultant_payout_accounts_users_ConsultantUserId",
                        column: x => x.ConsultantUserId,
                        principalSchema: "core",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "consultant_payout_holds",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultantUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    PlacedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlacedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    ReleasedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ReleasedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReleaseReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consultant_payout_holds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_consultant_payout_holds_users_ConsultantUserId",
                        column: x => x.ConsultantUserId,
                        principalSchema: "core",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "consultant_payout_runs",
                schema: "core",
                columns: table => new
                {
                    PeriodStartUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    PeriodEndUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    PayoutsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    StatementsCreated = table.Column<int>(type: "integer", nullable: false),
                    PayoutsCreated = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consultant_payout_runs", x => x.PeriodStartUtc);
                });

            migrationBuilder.CreateTable(
                name: "consultant_payouts",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultantUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodStartUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    PeriodEndUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AccountMaskedSuffix = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    GatewayProvider = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    GatewayPayoutId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    FailureCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ProcessingStartedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    PaidAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    FailedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ResolvedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResolutionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consultant_payouts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_consultant_payouts_users_ConsultantUserId",
                        column: x => x.ConsultantUserId,
                        principalSchema: "core",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "consultant_ledger_entries",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultantUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CommissionPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ConsultationId = table.Column<Guid>(type: "uuid", nullable: true),
                    PayoutId = table.Column<Guid>(type: "uuid", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AvailableAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consultant_ledger_entries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_consultant_ledger_entries_consultant_payouts_PayoutId",
                        column: x => x.PayoutId,
                        principalSchema: "core",
                        principalTable: "consultant_payouts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_consultant_ledger_entries_payments_PaymentId",
                        column: x => x.PaymentId,
                        principalSchema: "core",
                        principalTable: "payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_consultant_ledger_entries_users_ConsultantUserId",
                        column: x => x.ConsultantUserId,
                        principalSchema: "core",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "consultant_statements",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultantUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    WeekStartUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    WeekEndUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    ConsultationsPaid = table.Column<int>(type: "integer", nullable: false),
                    Gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Commission = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Refunds = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Adjustments = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    PayoutId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consultant_statements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_consultant_statements_consultant_payouts_PayoutId",
                        column: x => x.PayoutId,
                        principalSchema: "core",
                        principalTable: "consultant_payouts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_consultant_statements_users_ConsultantUserId",
                        column: x => x.ConsultantUserId,
                        principalSchema: "core",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_consultant_commission_rates_ConsultantUserId_EffectiveFromU~",
                schema: "core",
                table: "consultant_commission_rates",
                columns: new[] { "ConsultantUserId", "EffectiveFromUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_consultant_ledger_entries_ConsultantUserId_CreatedAt",
                schema: "core",
                table: "consultant_ledger_entries",
                columns: new[] { "ConsultantUserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_consultant_ledger_entries_ConsultantUserId_State",
                schema: "core",
                table: "consultant_ledger_entries",
                columns: new[] { "ConsultantUserId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_consultant_ledger_entries_EntryType_CreatedAt",
                schema: "core",
                table: "consultant_ledger_entries",
                columns: new[] { "EntryType", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_consultant_ledger_entries_State_AvailableAtUtc",
                schema: "core",
                table: "consultant_ledger_entries",
                columns: new[] { "State", "AvailableAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_consultant_ledger_payment_entry",
                schema: "core",
                table: "consultant_ledger_entries",
                columns: new[] { "PaymentId", "EntryType" },
                unique: true,
                filter: "\"PaymentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_consultant_ledger_payout_entry",
                schema: "core",
                table: "consultant_ledger_entries",
                columns: new[] { "PayoutId", "EntryType" },
                unique: true,
                filter: "\"PayoutId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_consultant_payout_accounts_ConsultantUserId",
                schema: "core",
                table: "consultant_payout_accounts",
                column: "ConsultantUserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_consultant_payout_holds_open",
                schema: "core",
                table: "consultant_payout_holds",
                column: "ConsultantUserId",
                unique: true,
                filter: "\"ReleasedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_consultant_payouts_ConsultantUserId_PeriodStartUtc",
                schema: "core",
                table: "consultant_payouts",
                columns: new[] { "ConsultantUserId", "PeriodStartUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_consultant_payouts_Status_CreatedAt",
                schema: "core",
                table: "consultant_payouts",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_consultant_statements_ConsultantUserId_WeekStartUtc",
                schema: "core",
                table: "consultant_statements",
                columns: new[] { "ConsultantUserId", "WeekStartUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_consultant_statements_PayoutId",
                schema: "core",
                table: "consultant_statements",
                column: "PayoutId");

            // The ledger is append-only: no row is ever deleted, and an update may only move a Pending entry to Available
            // and set when it becomes available. Amounts, types and references never change.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION core.erp_consultant_ledger_append_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'consultant ledger entries are append-only';
                    END IF;
                    IF NEW."Id" IS DISTINCT FROM OLD."Id"
                        OR NEW."ConsultantUserId" IS DISTINCT FROM OLD."ConsultantUserId"
                        OR NEW."EntryType" IS DISTINCT FROM OLD."EntryType"
                        OR NEW."Amount" IS DISTINCT FROM OLD."Amount"
                        OR NEW."CommissionPercent" IS DISTINCT FROM OLD."CommissionPercent"
                        OR NEW."PaymentId" IS DISTINCT FROM OLD."PaymentId"
                        OR NEW."ConsultationId" IS DISTINCT FROM OLD."ConsultationId"
                        OR NEW."PayoutId" IS DISTINCT FROM OLD."PayoutId"
                        OR NEW."CreatedByUserId" IS DISTINCT FROM OLD."CreatedByUserId"
                        OR NEW."Reason" IS DISTINCT FROM OLD."Reason"
                        OR NEW."CreatedAt" IS DISTINCT FROM OLD."CreatedAt"
                        OR NEW."IsDeleted" IS DISTINCT FROM OLD."IsDeleted"
                        OR (OLD."State" = 'Available' AND NEW."State" <> 'Available')
                        OR (OLD."State" = 'Available' AND NEW."AvailableAtUtc" IS DISTINCT FROM OLD."AvailableAtUtc") THEN
                        RAISE EXCEPTION 'consultant ledger entries are append-only; only a pending entry may become available';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER erp_consultant_ledger_append_only
                BEFORE UPDATE OR DELETE ON core.consultant_ledger_entries
                FOR EACH ROW EXECUTE FUNCTION core.erp_consultant_ledger_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS erp_consultant_ledger_append_only ON core.consultant_ledger_entries;
                DROP FUNCTION IF EXISTS core.erp_consultant_ledger_append_only();
                """);

            migrationBuilder.DropTable(
                name: "consultant_commission_rates",
                schema: "core");

            migrationBuilder.DropTable(
                name: "consultant_ledger_entries",
                schema: "core");

            migrationBuilder.DropTable(
                name: "consultant_payout_accounts",
                schema: "core");

            migrationBuilder.DropTable(
                name: "consultant_payout_holds",
                schema: "core");

            migrationBuilder.DropTable(
                name: "consultant_payout_runs",
                schema: "core");

            migrationBuilder.DropTable(
                name: "consultant_statements",
                schema: "core");

            migrationBuilder.DropTable(
                name: "consultant_payouts",
                schema: "core");
        }
    }
}
