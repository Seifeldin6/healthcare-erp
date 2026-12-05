using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Consultations.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "consultations");

            migrationBuilder.CreateTable(
                name: "chat_messages",
                schema: "consultations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ChatRoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    SenderUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SenderRole = table.Column<string>(type: "text", nullable: false),
                    MessageType = table.Column<string>(type: "text", nullable: false),
                    MessageContent = table.Column<string>(type: "text", nullable: true),
                    AttachmentUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    IsRead = table.Column<bool>(type: "boolean", nullable: false),
                    SentAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chat_messages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "chat_rooms",
                schema: "consultations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultationId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsReadOnly = table.Column<bool>(type: "boolean", nullable: false),
                    OpenedAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chat_rooms", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "consultant_profiles",
                schema: "consultations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    ConsultantType = table.Column<string>(type: "text", nullable: false, defaultValue: "Pharmacist"),
                    SyndicateLicenseNumber = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    LicenseDocumentUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    VerificationStatus = table.Column<string>(type: "text", nullable: false),
                    Specialization = table.Column<string>(type: "text", nullable: false),
                    Bio = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    ConsultationFee = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    IsAvailableForRequests = table.Column<bool>(type: "boolean", nullable: false),
                    VerifiedAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consultant_profiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "herbs_catalog",
                schema: "consultations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ScientificName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    ArabicCommonName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    EnglishCommonName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ActiveIngredients = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    ContraindicationsJson = table.Column<string>(type: "jsonb", nullable: false),
                    StandardPreparationForms = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    IsApprovedForPrescription = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_herbs_catalog", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "prescriptions",
                schema: "consultations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultationId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultantProfileId = table.Column<Guid>(type: "uuid", nullable: false),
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
                name: "video_sessions",
                schema: "consultations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultationId = table.Column<Guid>(type: "uuid", nullable: false),
                    TriggeredByConsultantUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderType = table.Column<string>(type: "text", nullable: false),
                    ExternalRoomName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    SessionStatus = table.Column<string>(type: "text", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    EndedAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    DurationSeconds = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_video_sessions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "availability_slots",
                schema: "consultations",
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
                        name: "FK_availability_slots_consultant_profiles_ConsultantProfileId",
                        column: x => x.ConsultantProfileId,
                        principalSchema: "consultations",
                        principalTable: "consultant_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prescription_items",
                schema: "consultations",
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
                        principalSchema: "consultations",
                        principalTable: "herbs_catalog",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_prescription_items_prescriptions_PrescriptionId",
                        column: x => x.PrescriptionId,
                        principalSchema: "consultations",
                        principalTable: "prescriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "consultations",
                schema: "consultations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsultantProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    AvailabilitySlotId = table.Column<Guid>(type: "uuid", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    AgreedFeeAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ChiefComplaintAndSymptoms = table.Column<string>(type: "text", nullable: false),
                    ClinicalSummaryConsentGranted = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    RejectionReason = table.Column<string>(type: "text", nullable: true),
                    ScheduledStartUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ScheduledEndUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    AcceptedAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consultations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_consultations_availability_slots_AvailabilitySlotId",
                        column: x => x.AvailabilitySlotId,
                        principalSchema: "consultations",
                        principalTable: "availability_slots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_availability_slots_ConsultantProfileId_StartAtUtc_EndAtUtc",
                schema: "consultations",
                table: "availability_slots",
                columns: new[] { "ConsultantProfileId", "StartAtUtc", "EndAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_availability_slots_ConsultationId",
                schema: "consultations",
                table: "availability_slots",
                column: "ConsultationId");

            migrationBuilder.CreateIndex(
                name: "IX_availability_slots_Status_HeldUntilUtc",
                schema: "consultations",
                table: "availability_slots",
                columns: new[] { "Status", "HeldUntilUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_chat_messages_ChatRoomId",
                schema: "consultations",
                table: "chat_messages",
                column: "ChatRoomId");

            migrationBuilder.CreateIndex(
                name: "IX_chat_messages_SenderUserId",
                schema: "consultations",
                table: "chat_messages",
                column: "SenderUserId");

            migrationBuilder.CreateIndex(
                name: "IX_chat_rooms_ConsultationId",
                schema: "consultations",
                table: "chat_rooms",
                column: "ConsultationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_consultant_profiles_SyndicateLicenseNumber",
                schema: "consultations",
                table: "consultant_profiles",
                column: "SyndicateLicenseNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_consultant_profiles_TenantId",
                schema: "consultations",
                table: "consultant_profiles",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_consultant_profiles_UserId",
                schema: "consultations",
                table: "consultant_profiles",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_consultations_AvailabilitySlotId",
                schema: "consultations",
                table: "consultations",
                column: "AvailabilitySlotId");

            migrationBuilder.CreateIndex(
                name: "IX_consultations_ConsultantProfileId",
                schema: "consultations",
                table: "consultations",
                column: "ConsultantProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_consultations_PatientId",
                schema: "consultations",
                table: "consultations",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_consultations_TenantId",
                schema: "consultations",
                table: "consultations",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_herbs_catalog_ScientificName",
                schema: "consultations",
                table: "herbs_catalog",
                column: "ScientificName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_prescription_items_HerbId",
                schema: "consultations",
                table: "prescription_items",
                column: "HerbId");

            migrationBuilder.CreateIndex(
                name: "IX_prescription_items_PrescriptionId",
                schema: "consultations",
                table: "prescription_items",
                column: "PrescriptionId");

            migrationBuilder.CreateIndex(
                name: "IX_prescriptions_ConsultantProfileId",
                schema: "consultations",
                table: "prescriptions",
                column: "ConsultantProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_prescriptions_ConsultationId",
                schema: "consultations",
                table: "prescriptions",
                column: "ConsultationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_prescriptions_PatientId",
                schema: "consultations",
                table: "prescriptions",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_prescriptions_PrescriptionNumber",
                schema: "consultations",
                table: "prescriptions",
                column: "PrescriptionNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_video_sessions_ConsultationId",
                schema: "consultations",
                table: "video_sessions",
                column: "ConsultationId");

            migrationBuilder.CreateIndex(
                name: "IX_video_sessions_TriggeredByConsultantUserId",
                schema: "consultations",
                table: "video_sessions",
                column: "TriggeredByConsultantUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "chat_messages",
                schema: "consultations");

            migrationBuilder.DropTable(
                name: "chat_rooms",
                schema: "consultations");

            migrationBuilder.DropTable(
                name: "consultations",
                schema: "consultations");

            migrationBuilder.DropTable(
                name: "prescription_items",
                schema: "consultations");

            migrationBuilder.DropTable(
                name: "video_sessions",
                schema: "consultations");

            migrationBuilder.DropTable(
                name: "availability_slots",
                schema: "consultations");

            migrationBuilder.DropTable(
                name: "herbs_catalog",
                schema: "consultations");

            migrationBuilder.DropTable(
                name: "prescriptions",
                schema: "consultations");

            migrationBuilder.DropTable(
                name: "consultant_profiles",
                schema: "consultations");
        }
    }
}
