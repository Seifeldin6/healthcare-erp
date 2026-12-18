using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Consultations.Data.Migrations
{
    /// <inheritdoc />
    public partial class ConsultationRejectedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RejectedAtUtc",
                schema: "consultations",
                table: "consultations",
                type: "timestamp with time zone",
                nullable: true);

            // Existing rejections: the last write is the best available rejection time.
            migrationBuilder.Sql("""UPDATE consultations.consultations SET "RejectedAtUtc" = "UpdatedAt" WHERE "Status" = 'Rejected' AND "RejectedAtUtc" IS NULL;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RejectedAtUtc",
                schema: "consultations",
                table: "consultations");
        }
    }
}
