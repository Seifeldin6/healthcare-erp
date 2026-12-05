using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase2BookingCancellationsAndSlotHolds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "HeldByPatientId",
                schema: "hospital_bookings",
                table: "schedule_slots",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HeldUntilUtc",
                schema: "hospital_bookings",
                table: "schedule_slots",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                schema: "hospital_bookings",
                table: "bookings",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CancelledAtUtc",
                schema: "hospital_bookings",
                table: "bookings",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancelledByUserId",
                schema: "hospital_bookings",
                table: "bookings",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HeldByPatientId",
                schema: "hospital_bookings",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "HeldUntilUtc",
                schema: "hospital_bookings",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "CancelledAtUtc",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "CancelledByUserId",
                schema: "hospital_bookings",
                table: "bookings");
        }
    }
}
