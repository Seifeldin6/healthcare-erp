using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Consultations.Data.Migrations
{
    /// <inheritdoc />
    public partial class ConsultationRefundTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RefundReferenceId",
                schema: "consultations",
                table: "consultations",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RefundedAtUtc",
                schema: "consultations",
                table: "consultations",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RefundReferenceId",
                schema: "consultations",
                table: "consultations");

            migrationBuilder.DropColumn(
                name: "RefundedAtUtc",
                schema: "consultations",
                table: "consultations");
        }
    }
}
