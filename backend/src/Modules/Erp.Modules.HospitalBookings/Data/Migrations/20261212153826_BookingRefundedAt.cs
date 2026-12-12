using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class BookingRefundedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RefundedAtUtc",
                schema: "hospital_bookings",
                table: "bookings",
                type: "timestamptz",
                nullable: true);

            // Desk refunds already carry their time; a gateway refund completed before this column existed stays unknown.
            migrationBuilder.Sql("""UPDATE hospital_bookings.bookings SET "RefundedAtUtc" = "DeskRefundedAtUtc" WHERE "DeskRefundedAtUtc" IS NOT NULL AND "RefundedAtUtc" IS NULL""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RefundedAtUtc",
                schema: "hospital_bookings",
                table: "bookings");
        }
    }
}
