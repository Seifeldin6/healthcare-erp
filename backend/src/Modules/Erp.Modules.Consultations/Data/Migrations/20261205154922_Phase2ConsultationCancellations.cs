using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Consultations.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase2ConsultationCancellations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                schema: "consultations",
                table: "consultations",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CancelledAtUtc",
                schema: "consultations",
                table: "consultations",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancelledByUserId",
                schema: "consultations",
                table: "consultations",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancellationReason",
                schema: "consultations",
                table: "consultations");

            migrationBuilder.DropColumn(
                name: "CancelledAtUtc",
                schema: "consultations",
                table: "consultations");

            migrationBuilder.DropColumn(
                name: "CancelledByUserId",
                schema: "consultations",
                table: "consultations");
        }
    }
}
