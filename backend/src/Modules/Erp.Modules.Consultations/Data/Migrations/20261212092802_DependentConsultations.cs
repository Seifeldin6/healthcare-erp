using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Consultations.Data.Migrations
{
    /// <inheritdoc />
    public partial class DependentConsultations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ActingGuardianPatientId",
                schema: "consultations",
                table: "consultations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ActingGuardianUserId",
                schema: "consultations",
                table: "consultations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DependentWeightKg",
                schema: "consultations",
                table: "consultations",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DependentWeightRecordedAtUtc",
                schema: "consultations",
                table: "consultations",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_consultations_ActingGuardianPatientId",
                schema: "consultations",
                table: "consultations",
                column: "ActingGuardianPatientId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_consultations_ActingGuardianPatientId",
                schema: "consultations",
                table: "consultations");

            migrationBuilder.DropColumn(
                name: "ActingGuardianPatientId",
                schema: "consultations",
                table: "consultations");

            migrationBuilder.DropColumn(
                name: "ActingGuardianUserId",
                schema: "consultations",
                table: "consultations");

            migrationBuilder.DropColumn(
                name: "DependentWeightKg",
                schema: "consultations",
                table: "consultations");

            migrationBuilder.DropColumn(
                name: "DependentWeightRecordedAtUtc",
                schema: "consultations",
                table: "consultations");
        }
    }
}
