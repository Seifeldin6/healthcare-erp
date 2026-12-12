using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class RetireGrandfatheredHistoryApprovals : Migration
    {
        public const string MigrationMarker = "migration:retire-grandfathered";

        // A file at a tenant (walk-in, desk registration) no longer grants cross-tenant history. Every active Grandfathered
        // approval is closed by the platform (RevokedByUserId stays empty) and audited. Tenants the patient booked online are
        // approved again as SelfBooked rows by HospitalBookings' backfill event, in whichever order the two run; App and
        // SelfBooked rows are untouched.
        public const string Sql = $"""
                WITH retired AS (
                    UPDATE core.patient_tenant_history_approvals
                    SET "RevokedAtUtc" = now(), "UpdatedAt" = now(), "UpdatedBy" = '{MigrationMarker}'
                    WHERE "Source" = 'Grandfathered' AND "RevokedAtUtc" IS NULL AND NOT "IsDeleted"
                    RETURNING "Id", "PatientId", "TenantId"
                )
                INSERT INTO core.audit_logs
                    ("Id", "UserId", "TenantId", "ModuleName", "EntityName", "EntityId", "ActionType", "Reason", "OldValuesJson",
                     "NewValuesJson", "OccurredAtUtc", "CreatedAt", "UpdatedAt", "CreatedBy", "UpdatedBy", "IsDeleted", "DeletedAt")
                SELECT gen_random_uuid(), NULL, r."TenantId", 'Core', 'PatientTenantHistoryApproval', r."Id"::text, 'RevokeTenantHistoryAccess',
                       'Grandfathered access retired: only an online booking or an approval in the app grants cross-tenant history.',
                       NULL, jsonb_build_object('PatientId', r."PatientId", 'TenantId', r."TenantId", 'Source', 'Grandfathered'),
                       now(), now(), now(), 'migration', NULL, false, NULL
                FROM retired r;
                """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Sql);
        }

        // Reopens only the rows this migration closed, where the patient has no other active approval of the tenant.
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                UPDATE core.patient_tenant_history_approvals a
                SET "RevokedAtUtc" = NULL, "UpdatedAt" = now(), "UpdatedBy" = NULL
                WHERE a."UpdatedBy" = '{MigrationMarker}' AND a."Source" = 'Grandfathered' AND a."RevokedByUserId" IS NULL
                  AND NOT EXISTS (
                      SELECT 1 FROM core.patient_tenant_history_approvals o
                      WHERE o."PatientId" = a."PatientId" AND o."TenantId" = a."TenantId" AND o."RevokedAtUtc" IS NULL);
                """);
        }
    }
}
