using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Consultations.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase1ConsultantRefactorAndSubscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ConsultantType",
                schema: "consultations",
                table: "consultant_profiles");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SubscriptionExpiresAtUtc",
                schema: "consultations",
                table: "consultant_profiles",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubscriptionStatus",
                schema: "consultations",
                table: "consultant_profiles",
                type: "text",
                nullable: false,
                defaultValue: "Pending");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SubscriptionExpiresAtUtc",
                schema: "consultations",
                table: "consultant_profiles");

            migrationBuilder.DropColumn(
                name: "SubscriptionStatus",
                schema: "consultations",
                table: "consultant_profiles");

            migrationBuilder.AddColumn<string>(
                name: "ConsultantType",
                schema: "consultations",
                table: "consultant_profiles",
                type: "text",
                nullable: false,
                defaultValue: "Pharmacist");
        }
    }
}
