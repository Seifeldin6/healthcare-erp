using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class LegalDocumentsAndPatientConsents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "legal_documents",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Audience = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_legal_documents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "legal_document_versions",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalDocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNumber = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TitleAr = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    TitleEn = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    BodyAr = table.Column<string>(type: "text", nullable: false),
                    BodyEn = table.Column<string>(type: "text", nullable: false),
                    ContentSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IsPlaceholder = table.Column<bool>(type: "boolean", nullable: false),
                    RequiresReacceptance = table.Column<bool>(type: "boolean", nullable: false),
                    EffectiveAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    PublishedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    PublicationReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RetiredAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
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
                    table.PrimaryKey("PK_legal_document_versions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_legal_document_versions_legal_documents_LegalDocumentId",
                        column: x => x.LegalDocumentId,
                        principalSchema: "core",
                        principalTable: "legal_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "legal_acceptances",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcceptedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ClientInfo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Locale = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_legal_acceptances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_legal_acceptances_legal_document_versions_DocumentVersionId",
                        column: x => x.DocumentVersionId,
                        principalSchema: "core",
                        principalTable: "legal_document_versions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_legal_acceptances_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "core",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "patient_consents",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConsentType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DocumentVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RecordedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAtTenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    SignedFormFileId = table.Column<Guid>(type: "uuid", nullable: true),
                    PaperReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    GrantedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    WithdrawnAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    WithdrawnByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    WithdrawalMethod = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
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
                    table.PrimaryKey("PK_patient_consents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_patient_consents_legal_document_versions_DocumentVersionId",
                        column: x => x.DocumentVersionId,
                        principalSchema: "core",
                        principalTable: "legal_document_versions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_patient_consents_patients_PatientId",
                        column: x => x.PatientId,
                        principalSchema: "core",
                        principalTable: "patients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_legal_acceptances_DocumentVersionId",
                schema: "core",
                table: "legal_acceptances",
                column: "DocumentVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_legal_acceptances_UserId_DocumentVersionId",
                schema: "core",
                table: "legal_acceptances",
                columns: new[] { "UserId", "DocumentVersionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_legal_document_versions_LegalDocumentId_VersionNumber",
                schema: "core",
                table: "legal_document_versions",
                columns: new[] { "LegalDocumentId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_legal_document_versions_one_published",
                schema: "core",
                table: "legal_document_versions",
                column: "LegalDocumentId",
                unique: true,
                filter: "\"Status\" = 'Published'");

            migrationBuilder.CreateIndex(
                name: "IX_legal_documents_DocumentType_Audience",
                schema: "core",
                table: "legal_documents",
                columns: new[] { "DocumentType", "Audience" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_patient_consents_DocumentVersionId",
                schema: "core",
                table: "patient_consents",
                column: "DocumentVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_patient_consents_one_active",
                schema: "core",
                table: "patient_consents",
                columns: new[] { "PatientId", "ConsentType" },
                unique: true,
                filter: "\"WithdrawnAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_patient_consents_PatientId_ConsentType_GrantedAtUtc",
                schema: "core",
                table: "patient_consents",
                columns: new[] { "PatientId", "ConsentType", "GrantedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "legal_acceptances",
                schema: "core");

            migrationBuilder.DropTable(
                name: "patient_consents",
                schema: "core");

            migrationBuilder.DropTable(
                name: "legal_document_versions",
                schema: "core");

            migrationBuilder.DropTable(
                name: "legal_documents",
                schema: "core");
        }
    }
}
