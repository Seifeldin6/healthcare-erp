using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class BookingCareAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "booking_care_assignments",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    NurseUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    UnassignedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UnassignedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_booking_care_assignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_booking_care_assignments_bookings_BookingId",
                        column: x => x.BookingId,
                        principalSchema: "hospital_bookings",
                        principalTable: "bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_booking_care_assignments_BookingId",
                schema: "hospital_bookings",
                table: "booking_care_assignments",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_booking_care_assignments_NurseUserId_BookingId",
                schema: "hospital_bookings",
                table: "booking_care_assignments",
                columns: new[] { "NurseUserId", "BookingId" });

            migrationBuilder.CreateIndex(
                name: "IX_booking_care_assignments_one_open_per_nurse",
                schema: "hospital_bookings",
                table: "booking_care_assignments",
                columns: new[] { "BookingId", "NurseUserId" },
                unique: true,
                filter: "\"UnassignedAtUtc\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "booking_care_assignments",
                schema: "hospital_bookings");
        }
    }
}
