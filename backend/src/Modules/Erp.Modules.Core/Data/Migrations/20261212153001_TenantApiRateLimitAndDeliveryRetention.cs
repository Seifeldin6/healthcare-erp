using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class TenantApiRateLimitAndDeliveryRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ApiRequestsPerMinute",
                schema: "core",
                table: "tenant_plans",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_deliveries_retention",
                schema: "core",
                table: "notification_deliveries",
                column: "UpdatedAt",
                filter: "\"Status\" IN ('Sent', 'Failed', 'Skipped')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_notification_deliveries_retention",
                schema: "core",
                table: "notification_deliveries");

            migrationBuilder.DropColumn(
                name: "ApiRequestsPerMinute",
                schema: "core",
                table: "tenant_plans");
        }
    }
}
