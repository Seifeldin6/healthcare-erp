using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase1SubscriptionsAndAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "SubscriptionEndsAtUtc",
                schema: "core",
                table: "tenants",
                newName: "SubscriptionExpiresAtUtc");

            migrationBuilder.AddColumn<string>(
                name: "SubscriptionStatus",
                schema: "core",
                table: "tenants",
                type: "text",
                nullable: false,
                defaultValue: "Pending");

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                schema: "core",
                table: "audit_logs",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SubscriptionStatus",
                schema: "core",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "Reason",
                schema: "core",
                table: "audit_logs");

            migrationBuilder.RenameColumn(
                name: "SubscriptionExpiresAtUtc",
                schema: "core",
                table: "tenants",
                newName: "SubscriptionEndsAtUtc");
        }
    }
}
