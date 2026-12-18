using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class NormalizedUserEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_users_Email",
                schema: "core",
                table: "users");

            migrationBuilder.AddColumn<string>(
                name: "NormalizedEmail",
                schema: "core",
                table: "users",
                type: "character varying(320)",
                maxLength: 320,
                nullable: false,
                defaultValue: "");

            // Existing rows get the same normalization as User.NormalizeEmail; accounts that differ only by letter case
            // make the unique index below fail and must be merged by hand before this migration is applied.
            migrationBuilder.Sql("UPDATE core.users SET \"NormalizedEmail\" = lower(btrim(\"Email\"));");

            migrationBuilder.CreateIndex(
                name: "IX_users_NormalizedEmail",
                schema: "core",
                table: "users",
                column: "NormalizedEmail",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_users_NormalizedEmail",
                schema: "core",
                table: "users");

            migrationBuilder.DropColumn(
                name: "NormalizedEmail",
                schema: "core",
                table: "users");

            migrationBuilder.CreateIndex(
                name: "IX_users_Email",
                schema: "core",
                table: "users",
                column: "Email",
                unique: true);
        }
    }
}
