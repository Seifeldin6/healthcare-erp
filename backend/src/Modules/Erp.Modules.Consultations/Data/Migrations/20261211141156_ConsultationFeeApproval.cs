using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Consultations.Data.Migrations
{
    /// <inheritdoc />
    public partial class ConsultationFeeApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FeeApprovedAtUtc",
                schema: "consultations",
                table: "consultations",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RequestedFeeAmount",
                schema: "consultations",
                table: "consultations",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.Sql("""UPDATE consultations.consultations SET "RequestedFeeAmount" = "AgreedFeeAmount";""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FeeApprovedAtUtc",
                schema: "consultations",
                table: "consultations");

            migrationBuilder.DropColumn(
                name: "RequestedFeeAmount",
                schema: "consultations",
                table: "consultations");
        }
    }
}
