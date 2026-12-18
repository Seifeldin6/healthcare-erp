using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlatformOwnerConsole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastSignInAtUtc",
                schema: "core",
                table: "users",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "subscriber_notes",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SubscriberType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SubscriberId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Body = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscriber_notes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_subscriber_notes_users_AuthorUserId",
                        column: x => x.AuthorUserId,
                        principalSchema: "core",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tenant_contacts",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    IsPrimary = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_contacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tenant_contacts_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tenant_usage_daily",
                schema: "core",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UsageDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ActiveStaffUsers = table.Column<int>(type: "integer", nullable: false),
                    SignIns = table.Column<int>(type: "integer", nullable: false),
                    BookingsCreated = table.Column<int>(type: "integer", nullable: false),
                    VisitsCompleted = table.Column<int>(type: "integer", nullable: false),
                    ConsultationsCompleted = table.Column<int>(type: "integer", nullable: false),
                    StorageBytes = table.Column<long>(type: "bigint", nullable: false),
                    ComputedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_usage_daily", x => new { x.TenantId, x.UsageDate });
                    table.ForeignKey(
                        name: "FK_tenant_usage_daily_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_users_TenantId_LastSignInAtUtc",
                schema: "core",
                table: "users",
                columns: new[] { "TenantId", "LastSignInAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_refresh_tokens_CreatedAtUtc",
                schema: "core",
                table: "refresh_tokens",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_subscriber_notes_AuthorUserId",
                schema: "core",
                table: "subscriber_notes",
                column: "AuthorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_subscriber_notes_SubscriberType_SubscriberId_CreatedAt",
                schema: "core",
                table: "subscriber_notes",
                columns: new[] { "SubscriberType", "SubscriberId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_contacts_TenantId",
                schema: "core",
                table: "tenant_contacts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_tenant_contacts_one_primary",
                schema: "core",
                table: "tenant_contacts",
                column: "TenantId",
                unique: true,
                filter: "\"IsPrimary\" AND NOT \"IsDeleted\"");

            migrationBuilder.CreateIndex(
                name: "IX_tenant_usage_daily_UsageDate",
                schema: "core",
                table: "tenant_usage_daily",
                column: "UsageDate");

            // Existing users get their last sign-in from the newest refresh token (every sign-in and refresh creates one),
            // so tenants active before this release are not flagged inactive.
            migrationBuilder.Sql("""
                UPDATE core.users u
                SET "LastSignInAtUtc" = t.last_at
                FROM (SELECT "UserId", MAX("CreatedAtUtc") AS last_at FROM core.refresh_tokens GROUP BY "UserId") t
                WHERE t."UserId" = u."Id";
                """);

            // Internal notes are append-only: a correction is a new note.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION core.erp_subscriber_notes_append_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'subscriber notes are append-only';
                END;
                $$;

                CREATE TRIGGER erp_subscriber_notes_append_only
                BEFORE UPDATE OR DELETE ON core.subscriber_notes
                FOR EACH ROW EXECUTE FUNCTION core.erp_subscriber_notes_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS erp_subscriber_notes_append_only ON core.subscriber_notes;
                DROP FUNCTION IF EXISTS core.erp_subscriber_notes_append_only();
                """);

            migrationBuilder.DropTable(
                name: "subscriber_notes",
                schema: "core");

            migrationBuilder.DropTable(
                name: "tenant_contacts",
                schema: "core");

            migrationBuilder.DropTable(
                name: "tenant_usage_daily",
                schema: "core");

            migrationBuilder.DropIndex(
                name: "IX_users_TenantId_LastSignInAtUtc",
                schema: "core",
                table: "users");

            migrationBuilder.DropIndex(
                name: "IX_refresh_tokens_CreatedAtUtc",
                schema: "core",
                table: "refresh_tokens");

            migrationBuilder.DropColumn(
                name: "LastSignInAtUtc",
                schema: "core",
                table: "users");
        }
    }
}
