using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class PatientRegistryBrandingAndProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsDeskRegistered",
                schema: "core",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "PhotoFileId",
                schema: "core",
                table: "users",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MergedIntoPatientId",
                schema: "core",
                table: "patients",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RegisteredByTenantId",
                schema: "core",
                table: "patients",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "patient_file_counters",
                schema: "core",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastNumber = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_file_counters", x => x.TenantId);
                });

            migrationBuilder.CreateTable(
                name: "patient_file_numbers",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<long>(type: "bigint", nullable: false),
                    OpenedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    OpenedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_file_numbers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "patient_merges",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourcePatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetPatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    MergedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    MergedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    UndoneByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UndoneAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    UndoReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_merges", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "tenant_brandings",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LegalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Phone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    TaxRegistrationNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CommercialRegistrationNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    FooterText = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LogoFileId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_brandings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_patients_DateOfBirth",
                schema: "core",
                table: "patients",
                column: "DateOfBirth");

            migrationBuilder.CreateIndex(
                name: "IX_patients_MergedIntoPatientId",
                schema: "core",
                table: "patients",
                column: "MergedIntoPatientId",
                filter: "\"MergedIntoPatientId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_patient_file_numbers_PatientId",
                schema: "core",
                table: "patient_file_numbers",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_patient_file_numbers_TenantId_Number",
                schema: "core",
                table: "patient_file_numbers",
                columns: new[] { "TenantId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_patient_file_numbers_TenantId_PatientId",
                schema: "core",
                table: "patient_file_numbers",
                columns: new[] { "TenantId", "PatientId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_patient_merges_one_active_per_source",
                schema: "core",
                table: "patient_merges",
                column: "SourcePatientId",
                unique: true,
                filter: "\"UndoneAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_patient_merges_TenantId_MergedAtUtc",
                schema: "core",
                table: "patient_merges",
                columns: new[] { "TenantId", "MergedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_brandings_TenantId",
                schema: "core",
                table: "tenant_brandings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "patient_file_counters",
                schema: "core");

            migrationBuilder.DropTable(
                name: "patient_file_numbers",
                schema: "core");

            migrationBuilder.DropTable(
                name: "patient_merges",
                schema: "core");

            migrationBuilder.DropTable(
                name: "tenant_brandings",
                schema: "core");

            migrationBuilder.DropIndex(
                name: "IX_patients_DateOfBirth",
                schema: "core",
                table: "patients");

            migrationBuilder.DropIndex(
                name: "IX_patients_MergedIntoPatientId",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "IsDeskRegistered",
                schema: "core",
                table: "users");

            migrationBuilder.DropColumn(
                name: "PhotoFileId",
                schema: "core",
                table: "users");

            migrationBuilder.DropColumn(
                name: "MergedIntoPatientId",
                schema: "core",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "RegisteredByTenantId",
                schema: "core",
                table: "patients");
        }
    }
}
