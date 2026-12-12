using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class TenantHistoryApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "patient_tenant_history_approvals",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    GrantedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    GrantedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    RevokedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_tenant_history_approvals", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_patient_tenant_history_approvals_TenantId",
                schema: "core",
                table: "patient_tenant_history_approvals",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_patient_tenant_history_approvals_active",
                schema: "core",
                table: "patient_tenant_history_approvals",
                columns: new[] { "PatientId", "TenantId" },
                unique: true,
                filter: "\"RevokedAtUtc\" IS NULL");

            // Grandfathering (task 26 decision): a tenant where the patient already had a file before this rule keeps its
            // cross-tenant view; the patient can revoke it in the app.
            migrationBuilder.Sql("""
                INSERT INTO core.patient_tenant_history_approvals
                    ("Id", "PatientId", "TenantId", "Source", "GrantedAtUtc", "GrantedByUserId", "RevokedAtUtc", "RevokedByUserId",
                     "CreatedAt", "UpdatedAt", "CreatedBy", "UpdatedBy", "IsDeleted", "DeletedAt")
                SELECT gen_random_uuid(), f."PatientId", f."TenantId", 'Grandfathered', now(), NULL, NULL, NULL,
                       now(), now(), 'migration', NULL, false, NULL
                FROM core.patient_file_numbers f
                WHERE NOT f."IsDeleted"
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "patient_tenant_history_approvals",
                schema: "core");
        }
    }
}
