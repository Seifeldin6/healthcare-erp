using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class PatientIdentityProtectionFamiliesAndDisplays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_patients_NationalId",
                schema: "core",
                table: "patients");

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                schema: "core",
                table: "registered_devices",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Workstation");

            migrationBuilder.AlterColumn<string>(
                name: "NationalId",
                schema: "core",
                table: "patients",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AddColumn<byte[]>(
                name: "NationalIdCiphertext",
                schema: "core",
                table: "patients",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "NationalIdHash",
                schema: "core",
                table: "patients",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NationalIdKeyId",
                schema: "core",
                table: "patients",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NationalIdLast4",
                schema: "core",
                table: "patients",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Nationality",
                schema: "core",
                table: "patients",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "PassportNumberCiphertext",
                schema: "core",
                table: "patients",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "PassportNumberHash",
                schema: "core",
                table: "patients",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PassportNumberKeyId",
                schema: "core",
                table: "patients",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PassportNumberLast4",
                schema: "core",
                table: "patients",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "patient_guardianships",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GuardianPatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DependentPatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Relationship = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    VerifiedByDesk = table.Column<bool>(type: "boolean", nullable: false),
                    VerifiedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    VerifiedAtTenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    VerifiedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    EndedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    EndedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_guardianships", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_patients_legacy_national_id_pending",
                schema: "core",
                table: "patients",
                column: "NationalId",
                filter: "\"NationalId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_patients_NationalIdHash",
                schema: "core",
                table: "patients",
                column: "NationalIdHash",
                unique: true,
                filter: "\"NationalIdHash\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_patients_PassportNumberHash",
                schema: "core",
                table: "patients",
                column: "PassportNumberHash",
                unique: true,
                filter: "\"PassportNumberHash\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_patient_guardianships_DependentPatientId",
                schema: "core",
                table: "patient_guardianships",
                column: "DependentPatientId");

            migrationBuilder.CreateIndex(
                name: "IX_patient_guardianships_one_open_link",
                schema: "core",
                table: "patient_guardianships",
                columns: new[] { "GuardianPatientId", "DependentPatientId" },
                unique: true,
                filter: "\"EndedAtUtc\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "patient_guardianships",
                schema: "core");

            migrationBuilder.DropIndex(
                name: "IX_patients_legacy_national_id_pending",
                schema: "core",
                table: "patients");

            migrationBuilder.DropIndex(
                name: "IX_patients_NationalIdHash",
                schema: "core",
                table: "patients");

            migrationBuilder.DropIndex(
                name: "IX_patients_PassportNumberHash",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "Kind",
                schema: "core",
                table: "registered_devices");

            // Going back is lossy: the plaintext was replaced by ciphertext that SQL cannot decrypt, so rows without the
            // legacy value get a unique placeholder (decrypt them with the application before a downgrade if needed).
            migrationBuilder.Sql("""UPDATE core.patients SET "NationalId" = 'encrypted:' || "Id"::text WHERE "NationalId" IS NULL""");

            migrationBuilder.DropColumn(
                name: "NationalIdCiphertext",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "NationalIdHash",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "NationalIdKeyId",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "NationalIdLast4",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "Nationality",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "PassportNumberCiphertext",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "PassportNumberHash",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "PassportNumberKeyId",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "PassportNumberLast4",
                schema: "core",
                table: "patients");

            migrationBuilder.AlterColumn<string>(
                name: "NationalId",
                schema: "core",
                table: "patients",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_patients_NationalId",
                schema: "core",
                table: "patients",
                column: "NationalId",
                unique: true);
        }
    }
}
