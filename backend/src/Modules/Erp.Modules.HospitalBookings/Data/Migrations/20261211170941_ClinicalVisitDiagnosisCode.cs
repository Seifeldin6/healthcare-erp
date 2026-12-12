using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class ClinicalVisitDiagnosisCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DiagnosisCode",
                schema: "hospital_bookings",
                table: "clinical_visits",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_clinical_visits_DiagnosisCode",
                schema: "hospital_bookings",
                table: "clinical_visits",
                column: "DiagnosisCode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_clinical_visits_DiagnosisCode",
                schema: "hospital_bookings",
                table: "clinical_visits");

            migrationBuilder.DropColumn(
                name: "DiagnosisCode",
                schema: "hospital_bookings",
                table: "clinical_visits");
        }
    }
}
