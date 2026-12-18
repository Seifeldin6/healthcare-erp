using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class DependentWeightOnPatientRecord : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "WeightRecordedAtUtc",
                schema: "core",
                table: "patients",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WeightRecordedByUserId",
                schema: "core",
                table: "patients",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WeightRecordedAtUtc",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "WeightRecordedByUserId",
                schema: "core",
                table: "patients");
        }
    }
}
