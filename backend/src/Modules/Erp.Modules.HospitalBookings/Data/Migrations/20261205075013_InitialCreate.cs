using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "hospital_bookings");

            migrationBuilder.CreateTable(
                name: "hospital_centers",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CenterType = table.Column<string>(type: "text", nullable: false),
                    Address = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    Phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    AllowReceptionRescheduleOrSwap = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hospital_centers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "departments",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalCenterId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Specialty = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RoomNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_departments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_departments_hospital_centers_HospitalCenterId",
                        column: x => x.HospitalCenterId,
                        principalSchema: "hospital_bookings",
                        principalTable: "hospital_centers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "schedule_slots",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalCenterId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Specialty = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    StartAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    EndAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    ConsultationFee = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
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
                    table.PrimaryKey("PK_schedule_slots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_schedule_slots_departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalSchema: "hospital_bookings",
                        principalTable: "departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_schedule_slots_hospital_centers_HospitalCenterId",
                        column: x => x.HospitalCenterId,
                        principalSchema: "hospital_bookings",
                        principalTable: "hospital_centers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "bookings",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    HospitalCenterId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScheduleSlotId = table.Column<Guid>(type: "uuid", nullable: true),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Specialty = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    BookingType = table.Column<string>(type: "text", nullable: false),
                    Priority = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    PaymentMethod = table.Column<string>(type: "text", nullable: false),
                    PaymentStatus = table.Column<string>(type: "text", nullable: false),
                    PaidAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    PaidAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ScheduledStartUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    ScheduledEndUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    BookedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    ArrivedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    QueueNumber = table.Column<int>(type: "integer", nullable: false),
                    ReferralSourceType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ReferralReferenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReferralNotes = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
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
                    table.PrimaryKey("PK_bookings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bookings_departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalSchema: "hospital_bookings",
                        principalTable: "departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bookings_hospital_centers_HospitalCenterId",
                        column: x => x.HospitalCenterId,
                        principalSchema: "hospital_bookings",
                        principalTable: "hospital_centers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bookings_schedule_slots_ScheduleSlotId",
                        column: x => x.ScheduleSlotId,
                        principalSchema: "hospital_bookings",
                        principalTable: "schedule_slots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "booking_histories",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActionType = table.Column<string>(type: "text", nullable: false),
                    PerformedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PerformedByRole = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PreviousSlotId = table.Column<Guid>(type: "uuid", nullable: true),
                    NewSlotId = table.Column<Guid>(type: "uuid", nullable: true),
                    PreviousStartUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    NewStartUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    SwappedWithBookingId = table.Column<Guid>(type: "uuid", nullable: true),
                    Notes = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_booking_histories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_booking_histories_bookings_BookingId",
                        column: x => x.BookingId,
                        principalSchema: "hospital_bookings",
                        principalTable: "bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "booking_notifications",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    NotificationType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Message = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    IsRead = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_booking_notifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_booking_notifications_bookings_BookingId",
                        column: x => x.BookingId,
                        principalSchema: "hospital_bookings",
                        principalTable: "bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "clinical_visits",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalCenterId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Specialty = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ChiefComplaint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Diagnosis = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    ClinicalNotes = table.Column<string>(type: "text", nullable: true),
                    VitalsJson = table.Column<string>(type: "jsonb", nullable: true),
                    VisitedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    IsCompleted = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_clinical_visits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_clinical_visits_bookings_BookingId",
                        column: x => x.BookingId,
                        principalSchema: "hospital_bookings",
                        principalTable: "bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "visit_prescriptions",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClinicalVisitId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionNumber = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    DiagnosisSummary = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    GeneralInstructions = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    FollowUpDateUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    IssuedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_visit_prescriptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_visit_prescriptions_clinical_visits_ClinicalVisitId",
                        column: x => x.ClinicalVisitId,
                        principalSchema: "hospital_bookings",
                        principalTable: "clinical_visits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "visit_prescription_items",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VisitPrescriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicationName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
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
                    table.PrimaryKey("PK_visit_prescription_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_visit_prescription_items_visit_prescriptions_VisitPrescript~",
                        column: x => x.VisitPrescriptionId,
                        principalSchema: "hospital_bookings",
                        principalTable: "visit_prescriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_booking_histories_BookingId",
                schema: "hospital_bookings",
                table: "booking_histories",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_booking_notifications_BookingId",
                schema: "hospital_bookings",
                table: "booking_notifications",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_booking_notifications_PatientId",
                schema: "hospital_bookings",
                table: "booking_notifications",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_bookings_BookingNumber",
                schema: "hospital_bookings",
                table: "bookings",
                column: "BookingNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bookings_DepartmentId",
                schema: "hospital_bookings",
                table: "bookings",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_bookings_DoctorUserId_ScheduledStartUtc",
                schema: "hospital_bookings",
                table: "bookings",
                columns: new[] { "DoctorUserId", "ScheduledStartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_bookings_HospitalCenterId_Status_ScheduledStartUtc",
                schema: "hospital_bookings",
                table: "bookings",
                columns: new[] { "HospitalCenterId", "Status", "ScheduledStartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_bookings_PatientId",
                schema: "hospital_bookings",
                table: "bookings",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_bookings_ScheduleSlotId",
                schema: "hospital_bookings",
                table: "bookings",
                column: "ScheduleSlotId");

            migrationBuilder.CreateIndex(
                name: "IX_clinical_visits_BookingId",
                schema: "hospital_bookings",
                table: "clinical_visits",
                column: "BookingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_clinical_visits_DoctorUserId",
                schema: "hospital_bookings",
                table: "clinical_visits",
                column: "DoctorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_clinical_visits_PatientId",
                schema: "hospital_bookings",
                table: "clinical_visits",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_clinical_visits_Specialty",
                schema: "hospital_bookings",
                table: "clinical_visits",
                column: "Specialty");

            migrationBuilder.CreateIndex(
                name: "IX_departments_HospitalCenterId",
                schema: "hospital_bookings",
                table: "departments",
                column: "HospitalCenterId");

            migrationBuilder.CreateIndex(
                name: "IX_departments_Specialty",
                schema: "hospital_bookings",
                table: "departments",
                column: "Specialty");

            migrationBuilder.CreateIndex(
                name: "IX_hospital_centers_TenantId",
                schema: "hospital_bookings",
                table: "hospital_centers",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_schedule_slots_DepartmentId",
                schema: "hospital_bookings",
                table: "schedule_slots",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_schedule_slots_DoctorUserId_StartAtUtc_EndAtUtc",
                schema: "hospital_bookings",
                table: "schedule_slots",
                columns: new[] { "DoctorUserId", "StartAtUtc", "EndAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_schedule_slots_HospitalCenterId_DepartmentId_StartAtUtc",
                schema: "hospital_bookings",
                table: "schedule_slots",
                columns: new[] { "HospitalCenterId", "DepartmentId", "StartAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_schedule_slots_Status",
                schema: "hospital_bookings",
                table: "schedule_slots",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_visit_prescription_items_VisitPrescriptionId",
                schema: "hospital_bookings",
                table: "visit_prescription_items",
                column: "VisitPrescriptionId");

            migrationBuilder.CreateIndex(
                name: "IX_visit_prescriptions_ClinicalVisitId",
                schema: "hospital_bookings",
                table: "visit_prescriptions",
                column: "ClinicalVisitId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_visit_prescriptions_PatientId",
                schema: "hospital_bookings",
                table: "visit_prescriptions",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_visit_prescriptions_PrescriptionNumber",
                schema: "hospital_bookings",
                table: "visit_prescriptions",
                column: "PrescriptionNumber",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "booking_histories",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "booking_notifications",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "visit_prescription_items",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "visit_prescriptions",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "clinical_visits",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "bookings",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "schedule_slots",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "departments",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "hospital_centers",
                schema: "hospital_bookings");
        }
    }
}
