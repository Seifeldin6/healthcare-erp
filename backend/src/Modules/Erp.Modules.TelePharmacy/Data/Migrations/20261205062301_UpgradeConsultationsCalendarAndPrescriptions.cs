using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.TelePharmacy.Data.Migrations
{
    /// <inheritdoc />
    public partial class UpgradeConsultationsCalendarAndPrescriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "herbal_prescriptions",
                schema: "telepharmacy");

            migrationBuilder.AddColumn<string>(
                name: "ConsultantType",
                schema: "telepharmacy",
                table: "pharmacist_profiles",
                type: "text",
                nullable: false,
                defaultValue: "Pharmacist");

            migrationBuilder.AddColumn<Guid>(
                name: "AvailabilitySlotId",
                schema: "telepharmacy",
                table: "consultations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ScheduledEndUtc",
                schema: "telepharmacy",
                table: "consultations",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ScheduledStartUtc",
                schema: "telepharmacy",
                table: "consultations",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "availability_slots",
                schema: "telepharmacy",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultantProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    EndAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    ConsultationId = table.Column<Guid>(type: "uuid", nullable: true),
                    HeldUntilUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_availability_slots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_availability_slots_pharmacist_profiles_ConsultantProfileId",
                        column: x => x.ConsultantProfileId,
                        principalSchema: "telepharmacy",
                        principalTable: "pharmacist_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prescriptions",
                schema: "telepharmacy",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultationId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    PharmacistProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionNumber = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ClinicalDiagnosisSummary = table.Column<string>(type: "text", nullable: true),
                    InteractionWarnings = table.Column<string>(type: "text", nullable: true),
                    DietaryAndLifestyleInstructions = table.Column<string>(type: "text", nullable: true),
                    DurationDays = table.Column<int>(type: "integer", nullable: false),
                    PdfDocumentUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    IssuedAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_prescriptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "prescription_items",
                schema: "telepharmacy",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemType = table.Column<string>(type: "text", nullable: false),
                    HerbId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Dosage = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Frequency = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Duration = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Instructions = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_prescription_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_prescription_items_herbs_catalog_HerbId",
                        column: x => x.HerbId,
                        principalSchema: "telepharmacy",
                        principalTable: "herbs_catalog",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_prescription_items_prescriptions_PrescriptionId",
                        column: x => x.PrescriptionId,
                        principalSchema: "telepharmacy",
                        principalTable: "prescriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_consultations_AvailabilitySlotId",
                schema: "telepharmacy",
                table: "consultations",
                column: "AvailabilitySlotId");

            migrationBuilder.CreateIndex(
                name: "IX_availability_slots_ConsultantProfileId_StartAtUtc_EndAtUtc",
                schema: "telepharmacy",
                table: "availability_slots",
                columns: new[] { "ConsultantProfileId", "StartAtUtc", "EndAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_availability_slots_ConsultationId",
                schema: "telepharmacy",
                table: "availability_slots",
                column: "ConsultationId");

            migrationBuilder.CreateIndex(
                name: "IX_availability_slots_Status_HeldUntilUtc",
                schema: "telepharmacy",
                table: "availability_slots",
                columns: new[] { "Status", "HeldUntilUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_prescription_items_HerbId",
                schema: "telepharmacy",
                table: "prescription_items",
                column: "HerbId");

            migrationBuilder.CreateIndex(
                name: "IX_prescription_items_PrescriptionId",
                schema: "telepharmacy",
                table: "prescription_items",
                column: "PrescriptionId");

            migrationBuilder.CreateIndex(
                name: "IX_prescriptions_ConsultationId",
                schema: "telepharmacy",
                table: "prescriptions",
                column: "ConsultationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_prescriptions_PatientId",
                schema: "telepharmacy",
                table: "prescriptions",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_prescriptions_PharmacistProfileId",
                schema: "telepharmacy",
                table: "prescriptions",
                column: "PharmacistProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_prescriptions_PrescriptionNumber",
                schema: "telepharmacy",
                table: "prescriptions",
                column: "PrescriptionNumber",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_consultations_availability_slots_AvailabilitySlotId",
                schema: "telepharmacy",
                table: "consultations",
                column: "AvailabilitySlotId",
                principalSchema: "telepharmacy",
                principalTable: "availability_slots",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_consultations_availability_slots_AvailabilitySlotId",
                schema: "telepharmacy",
                table: "consultations");

            migrationBuilder.DropTable(
                name: "availability_slots",
                schema: "telepharmacy");

            migrationBuilder.DropTable(
                name: "prescription_items",
                schema: "telepharmacy");

            migrationBuilder.DropTable(
                name: "prescriptions",
                schema: "telepharmacy");

            migrationBuilder.DropIndex(
                name: "IX_consultations_AvailabilitySlotId",
                schema: "telepharmacy",
                table: "consultations");

            migrationBuilder.DropColumn(
                name: "ConsultantType",
                schema: "telepharmacy",
                table: "pharmacist_profiles");

            migrationBuilder.DropColumn(
                name: "AvailabilitySlotId",
                schema: "telepharmacy",
                table: "consultations");

            migrationBuilder.DropColumn(
                name: "ScheduledEndUtc",
                schema: "telepharmacy",
                table: "consultations");

            migrationBuilder.DropColumn(
                name: "ScheduledStartUtc",
                schema: "telepharmacy",
                table: "consultations");

            migrationBuilder.CreateTable(
                name: "herbal_prescriptions",
                schema: "telepharmacy",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClinicalDiagnosisSummary = table.Column<string>(type: "text", nullable: true),
                    ConsultationId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DietaryAndLifestyleInstructions = table.Column<string>(type: "text", nullable: true),
                    DrugHerbInteractionWarnings = table.Column<string>(type: "text", nullable: true),
                    DurationDays = table.Column<int>(type: "integer", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    IssuedAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    PdfDocumentUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    PharmacistProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescribedHerbsJson = table.Column<string>(type: "jsonb", nullable: false),
                    PrescriptionNumber = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_herbal_prescriptions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_herbal_prescriptions_ConsultationId",
                schema: "telepharmacy",
                table: "herbal_prescriptions",
                column: "ConsultationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_herbal_prescriptions_PatientId",
                schema: "telepharmacy",
                table: "herbal_prescriptions",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_herbal_prescriptions_PharmacistProfileId",
                schema: "telepharmacy",
                table: "herbal_prescriptions",
                column: "PharmacistProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_herbal_prescriptions_PrescriptionNumber",
                schema: "telepharmacy",
                table: "herbal_prescriptions",
                column: "PrescriptionNumber",
                unique: true);
        }
    }
}
