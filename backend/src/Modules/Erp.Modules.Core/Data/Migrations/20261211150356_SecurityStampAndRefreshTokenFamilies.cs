using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class SecurityStampAndRefreshTokenFamilies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SecurityStamp",
                schema: "core",
                table: "users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "FamilyId",
                schema: "core",
                table: "refresh_tokens",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "ReplacedByTokenId",
                schema: "core",
                table: "refresh_tokens",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_refresh_tokens_FamilyId",
                schema: "core",
                table: "refresh_tokens",
                column: "FamilyId");

            // Existing users get their own random stamp, existing refresh tokens become single-token families, and the
            // placeholder defaults used to add the columns are dropped so new rows always get values from the application.
            migrationBuilder.Sql("""UPDATE core.users SET "SecurityStamp" = replace(gen_random_uuid()::text, '-', '');""");
            migrationBuilder.Sql("""UPDATE core.refresh_tokens SET "FamilyId" = "Id";""");
            migrationBuilder.Sql("""ALTER TABLE core.users ALTER COLUMN "SecurityStamp" DROP DEFAULT;""");
            migrationBuilder.Sql("""ALTER TABLE core.refresh_tokens ALTER COLUMN "FamilyId" DROP DEFAULT;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_refresh_tokens_FamilyId",
                schema: "core",
                table: "refresh_tokens");

            migrationBuilder.DropColumn(
                name: "SecurityStamp",
                schema: "core",
                table: "users");

            migrationBuilder.DropColumn(
                name: "FamilyId",
                schema: "core",
                table: "refresh_tokens");

            migrationBuilder.DropColumn(
                name: "ReplacedByTokenId",
                schema: "core",
                table: "refresh_tokens");
        }
    }
}
