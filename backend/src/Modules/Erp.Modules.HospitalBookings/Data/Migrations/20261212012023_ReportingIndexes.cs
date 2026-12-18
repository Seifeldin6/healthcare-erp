using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReportingIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_schedule_slots_HospitalCenterId_StartAtUtc",
                schema: "hospital_bookings",
                table: "schedule_slots",
                columns: new[] { "HospitalCenterId", "StartAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_clinical_visits_HospitalCenterId_CompletedAtUtc",
                schema: "hospital_bookings",
                table: "clinical_visits",
                columns: new[] { "HospitalCenterId", "CompletedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_bookings_CancelledAtUtc",
                schema: "hospital_bookings",
                table: "bookings",
                column: "CancelledAtUtc",
                filter: "\"CancelledAtUtc\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_bookings_HospitalCenterId_ScheduledStartUtc",
                schema: "hospital_bookings",
                table: "bookings",
                columns: new[] { "HospitalCenterId", "ScheduledStartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_bookings_PaidAtUtc",
                schema: "hospital_bookings",
                table: "bookings",
                column: "PaidAtUtc",
                filter: "\"PaidAtUtc\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_schedule_slots_HospitalCenterId_StartAtUtc",
                schema: "hospital_bookings",
                table: "schedule_slots");

            migrationBuilder.DropIndex(
                name: "IX_clinical_visits_HospitalCenterId_CompletedAtUtc",
                schema: "hospital_bookings",
                table: "clinical_visits");

            migrationBuilder.DropIndex(
                name: "IX_bookings_CancelledAtUtc",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropIndex(
                name: "IX_bookings_HospitalCenterId_ScheduledStartUtc",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropIndex(
                name: "IX_bookings_PaidAtUtc",
                schema: "hospital_bookings",
                table: "bookings");
        }
    }
}
