using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Consultations.Data.Migrations
{
    /// <inheritdoc />
    public partial class ConsoleUsageIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_consultations_CompletedAtUtc_ConsultantProfileId",
                schema: "consultations",
                table: "consultations",
                columns: new[] { "CompletedAtUtc", "ConsultantProfileId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_consultations_CompletedAtUtc_ConsultantProfileId",
                schema: "consultations",
                table: "consultations");
        }
    }
}
