using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class SlotFeePriceListSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FeePriceListItemId",
                schema: "hospital_bookings",
                table: "schedule_slots",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FeeServiceCode",
                schema: "hospital_bookings",
                table: "schedule_slots",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FeeServiceName",
                schema: "hospital_bookings",
                table: "schedule_slots",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FeePriceListItemId",
                schema: "hospital_bookings",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "FeeServiceCode",
                schema: "hospital_bookings",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "FeeServiceName",
                schema: "hospital_bookings",
                table: "schedule_slots");
        }
    }
}
