using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class RefundApprovalCodeTargets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_refund_approval_codes_PaymentId_ExpiresAtUtc",
                schema: "core",
                table: "refund_approval_codes");

            migrationBuilder.RenameColumn(
                name: "PaymentId",
                schema: "core",
                table: "refund_approval_codes",
                newName: "TargetId");

            migrationBuilder.AddColumn<decimal>(
                name: "Amount",
                schema: "core",
                table: "refund_approval_codes",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetType",
                schema: "core",
                table: "refund_approval_codes",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Payment");

            // Codes issued before this change were all bound to a gateway payment; new rows always name their target.
            migrationBuilder.Sql("ALTER TABLE core.refund_approval_codes ALTER COLUMN \"TargetType\" DROP DEFAULT;");

            migrationBuilder.CreateIndex(
                name: "IX_refund_approval_codes_TargetType_TargetId_ExpiresAtUtc",
                schema: "core",
                table: "refund_approval_codes",
                columns: new[] { "TargetType", "TargetId", "ExpiresAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_refund_approval_codes_TargetType_TargetId_ExpiresAtUtc",
                schema: "core",
                table: "refund_approval_codes");

            migrationBuilder.DropColumn(
                name: "Amount",
                schema: "core",
                table: "refund_approval_codes");

            migrationBuilder.DropColumn(
                name: "TargetType",
                schema: "core",
                table: "refund_approval_codes");

            migrationBuilder.RenameColumn(
                name: "TargetId",
                schema: "core",
                table: "refund_approval_codes",
                newName: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_refund_approval_codes_PaymentId_ExpiresAtUtc",
                schema: "core",
                table: "refund_approval_codes",
                columns: new[] { "PaymentId", "ExpiresAtUtc" });
        }
    }
}
