using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase2RefundsAndPaymentConsistency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ManualReviewReason",
                schema: "core",
                table: "payments",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RefundApprovedByUserId",
                schema: "core",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundReason",
                schema: "core",
                table: "payments",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundReferenceId",
                schema: "core",
                table: "payments",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RefundedAtUtc",
                schema: "core",
                table: "payments",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "core",
                table: "payments",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "IX_payments_ReferenceModule_ReferenceEntityId",
                schema: "core",
                table: "payments",
                columns: new[] { "ReferenceModule", "ReferenceEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_payments_Status",
                schema: "core",
                table: "payments",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_ReferenceModule_ReferenceEntityId",
                schema: "core",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_Status",
                schema: "core",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "ManualReviewReason",
                schema: "core",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "RefundApprovedByUserId",
                schema: "core",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "RefundReason",
                schema: "core",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "RefundReferenceId",
                schema: "core",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "RefundedAtUtc",
                schema: "core",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "core",
                table: "payments");
        }
    }
}
