using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class ConsoleUsageIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_clinical_visits_CompletedAtUtc",
                schema: "hospital_bookings",
                table: "clinical_visits",
                column: "CompletedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_bookings_BookedAtUtc",
                schema: "hospital_bookings",
                table: "bookings",
                column: "BookedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_clinical_visits_CompletedAtUtc",
                schema: "hospital_bookings",
                table: "clinical_visits");

            migrationBuilder.DropIndex(
                name: "IX_bookings_BookedAtUtc",
                schema: "hospital_bookings",
                table: "bookings");
        }
    }
}
