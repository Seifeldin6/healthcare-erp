using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlaintextNationalIdDropAndLegalNotices : Migration
    {
        // The plaintext column can only be dropped once the startup backfill of the previous releases encrypted every
        // number into the protected columns (that needs the field key, so it cannot run here). A database that still holds
        // plaintext stops the migration instead of losing the numbers: run the previous release once, then upgrade.
        public static string GuardSql(string schema, string table) => $$"""
            DO $guard$
            BEGIN
                IF EXISTS (SELECT 1 FROM "{{schema}}"."{{table}}" WHERE "NationalId" IS NOT NULL) THEN
                    RAISE EXCEPTION 'core.patients still holds plaintext national ids; run the previous release once so its startup backfill encrypts them, then upgrade.';
                END IF;
            END
            $guard$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(GuardSql("core", "patients"));

            // Versions published before notices existed are not announced again.
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NotificationsCompletedAtUtc",
                schema: "core",
                table: "legal_document_versions",
                type: "timestamp with time zone",
                nullable: true);
            migrationBuilder.Sql("""UPDATE core.legal_document_versions SET "NotificationsCompletedAtUtc" = "PublishedAtUtc" WHERE "PublishedAtUtc" IS NOT NULL""");

            migrationBuilder.DropIndex(
                name: "IX_patients_legacy_national_id_pending",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "NationalId",
                schema: "core",
                table: "patients");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NotificationsCompletedAtUtc",
                schema: "core",
                table: "legal_document_versions");

            migrationBuilder.AddColumn<string>(
                name: "NationalId",
                schema: "core",
                table: "patients",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_patients_legacy_national_id_pending",
                schema: "core",
                table: "patients",
                column: "NationalId",
                filter: "\"NationalId\" IS NOT NULL");
        }
    }
}
