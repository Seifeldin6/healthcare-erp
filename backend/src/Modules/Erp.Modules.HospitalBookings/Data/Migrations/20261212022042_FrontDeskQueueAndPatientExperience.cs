using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class FrontDeskQueueAndPatientExperience : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AttendanceConfirmedAtUtc",
                schema: "hospital_bookings",
                table: "bookings",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CalledInAtUtc",
                schema: "hospital_bookings",
                table: "bookings",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CashDrawerShiftId",
                schema: "hospital_bookings",
                table: "bookings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeskRefundedAtUtc",
                schema: "hospital_bookings",
                table: "bookings",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FollowUpOfBookingId",
                schema: "hospital_bookings",
                table: "bookings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsFreeFollowUp",
                schema: "hospital_bookings",
                table: "bookings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastCalledAtUtc",
                schema: "hospital_bookings",
                table: "bookings",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProvisionalReceiptReference",
                schema: "hospital_bookings",
                table: "bookings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptNumber",
                schema: "hospital_bookings",
                table: "bookings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ReceiptSequence",
                schema: "hospital_bookings",
                table: "bookings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RefundCashDrawerShiftId",
                schema: "hospital_bookings",
                table: "bookings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReminderSentAtUtc",
                schema: "hospital_bookings",
                table: "bookings",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cash_drawer_shifts",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalCenterId = table.Column<Guid>(type: "uuid", nullable: false),
                    CashierUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OpeningBalance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    OpenedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    OpenedOnDeviceAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ClosedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CashCollected = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    CashRefunded = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    NonCashCollected = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    ExpectedCash = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    CountedCash = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Variance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    ClosingNotes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('hospital_bookings.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cash_drawer_shifts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_cash_drawer_shifts_hospital_centers_HospitalCenterId",
                        column: x => x.HospitalCenterId,
                        principalSchema: "hospital_bookings",
                        principalTable: "hospital_centers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "doctor_follow_up_policies",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    FreeFollowUpDays = table.Column<int>(type: "integer", nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_doctor_follow_up_policies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "doctor_working_hours",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalCenterId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    DayOfWeek = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    StartLocalTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    EndLocalTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_doctor_working_hours", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "patient_merge_moves",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MergeId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntityType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    EntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourcePatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetPatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    MovedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    RevertedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_merge_moves", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "receipt_counters",
                schema: "hospital_bookings",
                columns: table => new
                {
                    HospitalCenterId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastNumber = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipt_counters", x => x.HospitalCenterId);
                });

            migrationBuilder.CreateTable(
                name: "schedule_blocks",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalCenterId = table.Column<Guid>(type: "uuid", nullable: true),
                    DoctorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    StartUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    EndUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_schedule_blocks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "visit_feedback",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalCenterId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Rating = table.Column<int>(type: "integer", nullable: false),
                    Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_visit_feedback", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "waitlist_entries",
                schema: "hospital_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalCenterId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreferredDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OfferedSlotId = table.Column<Guid>(type: "uuid", nullable: true),
                    OfferedBookingId = table.Column<Guid>(type: "uuid", nullable: true),
                    OfferedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    OfferExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_waitlist_entries", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bookings_CashDrawerShiftId",
                schema: "hospital_bookings",
                table: "bookings",
                column: "CashDrawerShiftId",
                filter: "\"CashDrawerShiftId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_bookings_HospitalCenterId_ReceiptSequence",
                schema: "hospital_bookings",
                table: "bookings",
                columns: new[] { "HospitalCenterId", "ReceiptSequence" },
                unique: true,
                filter: "\"ReceiptSequence\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_bookings_one_free_follow_up_per_visit",
                schema: "hospital_bookings",
                table: "bookings",
                column: "FollowUpOfBookingId",
                unique: true,
                filter: "\"FollowUpOfBookingId\" IS NOT NULL AND \"Status\" <> 'Cancelled' AND NOT \"IsDeleted\"");

            migrationBuilder.CreateIndex(
                name: "IX_bookings_RefundCashDrawerShiftId",
                schema: "hospital_bookings",
                table: "bookings",
                column: "RefundCashDrawerShiftId",
                filter: "\"RefundCashDrawerShiftId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_bookings_reminder_due",
                schema: "hospital_bookings",
                table: "bookings",
                column: "ScheduledStartUtc",
                filter: "\"ReminderSentAtUtc\" IS NULL AND \"Status\" = 'Confirmed'");

            migrationBuilder.CreateIndex(
                name: "IX_cash_drawer_shifts_HospitalCenterId_ClosedAtUtc",
                schema: "hospital_bookings",
                table: "cash_drawer_shifts",
                columns: new[] { "HospitalCenterId", "ClosedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_cash_drawer_shifts_one_open_per_cashier",
                schema: "hospital_bookings",
                table: "cash_drawer_shifts",
                columns: new[] { "CashierUserId", "HospitalCenterId" },
                unique: true,
                filter: "\"Status\" = 'Open' AND NOT \"IsDeleted\"");

            migrationBuilder.CreateIndex(
                name: "IX_cash_drawer_shifts_SyncTxId_SyncSeq",
                schema: "hospital_bookings",
                table: "cash_drawer_shifts",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_cash_drawer_shifts_TenantId_OpenedAtUtc",
                schema: "hospital_bookings",
                table: "cash_drawer_shifts",
                columns: new[] { "TenantId", "OpenedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_doctor_follow_up_policies_TenantId_DoctorUserId",
                schema: "hospital_bookings",
                table: "doctor_follow_up_policies",
                columns: new[] { "TenantId", "DoctorUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_doctor_working_hours_DoctorUserId_HospitalCenterId",
                schema: "hospital_bookings",
                table: "doctor_working_hours",
                columns: new[] { "DoctorUserId", "HospitalCenterId" });

            migrationBuilder.CreateIndex(
                name: "IX_patient_merge_moves_MergeId",
                schema: "hospital_bookings",
                table: "patient_merge_moves",
                column: "MergeId");

            migrationBuilder.CreateIndex(
                name: "IX_schedule_blocks_DoctorUserId_StartUtc",
                schema: "hospital_bookings",
                table: "schedule_blocks",
                columns: new[] { "DoctorUserId", "StartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_schedule_blocks_TenantId_StartUtc_EndUtc",
                schema: "hospital_bookings",
                table: "schedule_blocks",
                columns: new[] { "TenantId", "StartUtc", "EndUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_visit_feedback_BookingId",
                schema: "hospital_bookings",
                table: "visit_feedback",
                column: "BookingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_visit_feedback_TenantId_SubmittedAtUtc",
                schema: "hospital_bookings",
                table: "visit_feedback",
                columns: new[] { "TenantId", "SubmittedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_waitlist_entries_DoctorUserId_HospitalCenterId_PreferredDat~",
                schema: "hospital_bookings",
                table: "waitlist_entries",
                columns: new[] { "DoctorUserId", "HospitalCenterId", "PreferredDate", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_waitlist_entries_OfferedBookingId",
                schema: "hospital_bookings",
                table: "waitlist_entries",
                column: "OfferedBookingId",
                filter: "\"OfferedBookingId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_waitlist_entries_one_active_per_patient_day",
                schema: "hospital_bookings",
                table: "waitlist_entries",
                columns: new[] { "PatientId", "DoctorUserId", "HospitalCenterId", "PreferredDate" },
                unique: true,
                filter: "\"Status\" IN ('Waiting', 'Offered') AND NOT \"IsDeleted\"");

            // Cash drawer shifts reach offline devices through a change feed; the trigger function exists since
            // OfflineSyncTracking.
            migrationBuilder.Sql(
                "CREATE TRIGGER trg_cash_drawer_shifts_sync_track BEFORE INSERT OR UPDATE ON \"hospital_bookings\".\"cash_drawer_shifts\" " +
                "FOR EACH ROW EXECUTE FUNCTION \"hospital_bookings\".erp_sync_track();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_cash_drawer_shifts_sync_track ON \"hospital_bookings\".\"cash_drawer_shifts\";");

            migrationBuilder.DropTable(
                name: "cash_drawer_shifts",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "doctor_follow_up_policies",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "doctor_working_hours",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "patient_merge_moves",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "receipt_counters",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "schedule_blocks",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "visit_feedback",
                schema: "hospital_bookings");

            migrationBuilder.DropTable(
                name: "waitlist_entries",
                schema: "hospital_bookings");

            migrationBuilder.DropIndex(
                name: "IX_bookings_CashDrawerShiftId",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropIndex(
                name: "IX_bookings_HospitalCenterId_ReceiptSequence",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropIndex(
                name: "IX_bookings_one_free_follow_up_per_visit",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropIndex(
                name: "IX_bookings_RefundCashDrawerShiftId",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropIndex(
                name: "IX_bookings_reminder_due",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "AttendanceConfirmedAtUtc",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "CalledInAtUtc",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "CashDrawerShiftId",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "DeskRefundedAtUtc",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "FollowUpOfBookingId",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "IsFreeFollowUp",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "LastCalledAtUtc",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "ProvisionalReceiptReference",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "ReceiptNumber",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "ReceiptSequence",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "RefundCashDrawerShiftId",
                schema: "hospital_bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "ReminderSentAtUtc",
                schema: "hospital_bookings",
                table: "bookings");
        }
    }
}
