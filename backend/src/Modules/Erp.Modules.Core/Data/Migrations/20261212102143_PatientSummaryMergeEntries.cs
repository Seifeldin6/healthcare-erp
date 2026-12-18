using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class PatientSummaryMergeEntries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "patient_summary_merge_entries",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MergeId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetPatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    ListName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ElementJson = table.Column<string>(type: "text", nullable: false),
                    AddedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    RevertedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_summary_merge_entries", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_patient_summary_merge_entries_MergeId",
                schema: "core",
                table: "patient_summary_merge_entries",
                column: "MergeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "patient_summary_merge_entries",
                schema: "core");
        }
    }
}
