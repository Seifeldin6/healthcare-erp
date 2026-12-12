using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class PaymentIntegrityIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_ReferenceModule_ReferenceEntityId",
                schema: "core",
                table: "payments");

            migrationBuilder.CreateIndex(
                name: "UX_payments_active_reference",
                schema: "core",
                table: "payments",
                columns: new[] { "ReferenceModule", "ReferenceEntityId" },
                unique: true,
                filter: "\"Status\" <> 'Failed' AND \"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "UX_payments_gateway_transaction",
                schema: "core",
                table: "payments",
                columns: new[] { "GatewayProvider", "GatewayTransactionId" },
                unique: true,
                filter: "\"GatewayTransactionId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_payments_active_reference",
                schema: "core",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "UX_payments_gateway_transaction",
                schema: "core",
                table: "payments");

            migrationBuilder.CreateIndex(
                name: "IX_payments_ReferenceModule_ReferenceEntityId",
                schema: "core",
                table: "payments",
                columns: new[] { "ReferenceModule", "ReferenceEntityId" });
        }
    }
}
