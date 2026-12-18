using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Erp.Modules.Inpatient.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialInpatient : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "inpatient");

            migrationBuilder.CreateSequence(
                name: "sync_sequence",
                schema: "inpatient");

            migrationBuilder.CreateTable(
                name: "admission_counters",
                schema: "inpatient",
                columns: table => new
                {
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastNumber = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admission_counters", x => x.BranchId);
                });

            migrationBuilder.CreateTable(
                name: "admission_requests",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceBookingId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedByRole = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    AttendingDoctorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RequestedWardType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    RequestedRoomTypeId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExpectedAdmissionDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpectedLengthOfStayDays = table.Column<int>(type: "integer", nullable: true),
                    PayerId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClinicalReason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ProvisionalDiagnosisCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReservedBedId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admission_requests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "admissions",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceBookingId = table.Column<Guid>(type: "uuid", nullable: true),
                    AdmissionSequence = table.Column<long>(type: "bigint", nullable: false),
                    AdmissionNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AttendingDoctorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrentBedId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrentWardId = table.Column<Guid>(type: "uuid", nullable: false),
                    PayerId = table.Column<Guid>(type: "uuid", nullable: true),
                    AdmissionType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AdmittedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    AdmittedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExpectedDischargeDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DischargeType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    DischargeOrderedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    DischargeOrderedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DischargedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    DischargedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    SummaryPending = table.Column<bool>(type: "boolean", nullable: false),
                    CancelReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CancelledAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admissions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "deposit_receipt_counters",
                schema: "inpatient",
                columns: table => new
                {
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastNumber = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_deposit_receipt_counters", x => x.BranchId);
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "inpatient",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Handler = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ProcessedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inbox_messages", x => new { x.EventId, x.Handler });
                });

            migrationBuilder.CreateTable(
                name: "inpatient_settings",
                schema: "inpatient",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CensusLocalTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    MinimumChargedDays = table.Column<int>(type: "integer", nullable: false),
                    RequireElectiveDeposit = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inpatient_settings", x => x.TenantId);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    EventType = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Payload = table.Column<string>(type: "jsonb", nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    LockedUntilUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ProcessedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    DeadLetteredAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    LastError = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_messages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "room_types",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ElectiveDepositAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_room_types", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "wards",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    WardType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    GenderPolicy = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wards", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "admission_care_team",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AddedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    AddedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RemovedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    RemovedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admission_care_team", x => x.Id);
                    table.ForeignKey(
                        name: "FK_admission_care_team_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "admission_deposit_refunds",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CashDrawerShiftId = table.Column<Guid>(type: "uuid", nullable: true),
                    RefundedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RefundedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admission_deposit_refunds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_admission_deposit_refunds_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "admission_deposits",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReceiptSequence = table.Column<long>(type: "bigint", nullable: false),
                    ReceiptNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ProvisionalReceiptReference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CashDrawerShiftId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceivedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceivedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admission_deposits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_admission_deposits_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "admission_history",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorRole = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    FromBedId = table.Column<Guid>(type: "uuid", nullable: true),
                    ToBedId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admission_history", x => x.Id);
                    table.ForeignKey(
                        name: "FK_admission_history_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "discharge_summaries",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    PrimaryDiagnosisCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SecondaryDiagnosisCodesJson = table.Column<string>(type: "jsonb", nullable: false),
                    Summary = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    DischargeMedicationsJson = table.Column<string>(type: "jsonb", nullable: false),
                    FollowUpInstructions = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    AuthorDoctorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_discharge_summaries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_discharge_summaries_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stay_charge_days",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    StayDate = table.Column<DateOnly>(type: "date", nullable: false),
                    RoomTypeCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    BedId = table.Column<Guid>(type: "uuid", nullable: false),
                    WardId = table.Column<Guid>(type: "uuid", nullable: false),
                    CensusAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    IsMinimumDay = table.Column<bool>(type: "boolean", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    PriceSource = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PriceListItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    VoidedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stay_charge_days", x => x.Id);
                    table.ForeignKey(
                        name: "FK_stay_charge_days_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rooms",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    WardId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rooms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_rooms_room_types_RoomTypeId",
                        column: x => x.RoomTypeId,
                        principalSchema: "inpatient",
                        principalTable: "room_types",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rooms_wards_WardId",
                        column: x => x.WardId,
                        principalSchema: "inpatient",
                        principalTable: "wards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "beds",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    Label = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    StatusChangedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    ReservedForRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReservedUntilUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    CurrentAdmissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_beds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_beds_rooms_RoomId",
                        column: x => x.RoomId,
                        principalSchema: "inpatient",
                        principalTable: "rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bed_status_history",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BedId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ToStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bed_status_history", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bed_status_history_beds_BedId",
                        column: x => x.BedId,
                        principalSchema: "inpatient",
                        principalTable: "beds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bed_stays",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    BedId = table.Column<Guid>(type: "uuid", nullable: false),
                    WardId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomTypeCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    EndedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    TransferReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bed_stays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bed_stays_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bed_stays_beds_BedId",
                        column: x => x.BedId,
                        principalSchema: "inpatient",
                        principalTable: "beds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_admission_care_team_AdmissionId_UserId",
                schema: "inpatient",
                table: "admission_care_team",
                columns: new[] { "AdmissionId", "UserId" },
                unique: true,
                filter: "\"RemovedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_admission_care_team_UserId",
                schema: "inpatient",
                table: "admission_care_team",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_admission_deposit_refunds_AdmissionId",
                schema: "inpatient",
                table: "admission_deposit_refunds",
                column: "AdmissionId");

            migrationBuilder.CreateIndex(
                name: "IX_admission_deposit_refunds_CashDrawerShiftId",
                schema: "inpatient",
                table: "admission_deposit_refunds",
                column: "CashDrawerShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_admission_deposit_refunds_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "admission_deposit_refunds",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_admission_deposit_refunds_TenantId",
                schema: "inpatient",
                table: "admission_deposit_refunds",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_admission_deposits_AdmissionId",
                schema: "inpatient",
                table: "admission_deposits",
                column: "AdmissionId");

            migrationBuilder.CreateIndex(
                name: "IX_admission_deposits_BranchId_ReceiptSequence",
                schema: "inpatient",
                table: "admission_deposits",
                columns: new[] { "BranchId", "ReceiptSequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_admission_deposits_CashDrawerShiftId",
                schema: "inpatient",
                table: "admission_deposits",
                column: "CashDrawerShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_admission_deposits_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "admission_deposits",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_admission_deposits_TenantId",
                schema: "inpatient",
                table: "admission_deposits",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_admission_history_AdmissionId_OccurredAtUtc",
                schema: "inpatient",
                table: "admission_history",
                columns: new[] { "AdmissionId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_admission_requests_PatientId",
                schema: "inpatient",
                table: "admission_requests",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_admission_requests_Status_ExpiresAtUtc",
                schema: "inpatient",
                table: "admission_requests",
                columns: new[] { "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_admission_requests_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "admission_requests",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_admission_requests_TenantId_Status",
                schema: "inpatient",
                table: "admission_requests",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_admissions_BranchId_AdmissionSequence",
                schema: "inpatient",
                table: "admissions",
                columns: new[] { "BranchId", "AdmissionSequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_admissions_CurrentWardId_Status",
                schema: "inpatient",
                table: "admissions",
                columns: new[] { "CurrentWardId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_admissions_PatientId",
                schema: "inpatient",
                table: "admissions",
                column: "PatientId");

            migrationBuilder.CreateIndex(
                name: "IX_admissions_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "admissions",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_admissions_TenantId_Status",
                schema: "inpatient",
                table: "admissions",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UX_admissions_open_patient",
                schema: "inpatient",
                table: "admissions",
                columns: new[] { "TenantId", "PatientId" },
                unique: true,
                filter: "\"Status\" IN ('Admitted', 'DischargeOrdered')");

            migrationBuilder.CreateIndex(
                name: "IX_bed_status_history_BedId_ChangedAtUtc",
                schema: "inpatient",
                table: "bed_status_history",
                columns: new[] { "BedId", "ChangedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_bed_stays_AdmissionId",
                schema: "inpatient",
                table: "bed_stays",
                column: "AdmissionId");

            migrationBuilder.CreateIndex(
                name: "IX_bed_stays_BedId_StartedAtUtc",
                schema: "inpatient",
                table: "bed_stays",
                columns: new[] { "BedId", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_bed_stays_open_bed",
                schema: "inpatient",
                table: "bed_stays",
                column: "BedId",
                unique: true,
                filter: "\"EndedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_beds_RoomId_Label",
                schema: "inpatient",
                table: "beds",
                columns: new[] { "RoomId", "Label" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_beds_Status_ReservedUntilUtc",
                schema: "inpatient",
                table: "beds",
                columns: new[] { "Status", "ReservedUntilUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_beds_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "beds",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_beds_TenantId_Status",
                schema: "inpatient",
                table: "beds",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_discharge_summaries_AdmissionId_Version",
                schema: "inpatient",
                table: "discharge_summaries",
                columns: new[] { "AdmissionId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_Sequence",
                schema: "inpatient",
                table: "outbox_messages",
                column: "Sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_Status_NextAttemptAtUtc",
                schema: "inpatient",
                table: "outbox_messages",
                columns: new[] { "Status", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_room_types_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "room_types",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_room_types_TenantId_Code",
                schema: "inpatient",
                table: "room_types",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rooms_RoomTypeId",
                schema: "inpatient",
                table: "rooms",
                column: "RoomTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_rooms_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "rooms",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_rooms_TenantId",
                schema: "inpatient",
                table: "rooms",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_rooms_WardId_Code",
                schema: "inpatient",
                table: "rooms",
                columns: new[] { "WardId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stay_charge_days_AdmissionId_StayDate",
                schema: "inpatient",
                table: "stay_charge_days",
                columns: new[] { "AdmissionId", "StayDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stay_charge_days_TenantId_StayDate",
                schema: "inpatient",
                table: "stay_charge_days",
                columns: new[] { "TenantId", "StayDate" });

            migrationBuilder.CreateIndex(
                name: "IX_wards_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "wards",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_wards_TenantId_BranchId_Code",
                schema: "inpatient",
                table: "wards",
                columns: new[] { "TenantId", "BranchId", "Code" },
                unique: true);

            // The SQL is written out here, not taken from SyncTracking, so this migration never changes once applied.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION "inpatient".erp_sync_track() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    NEW."SyncTxId" := pg_current_xact_id()::text::bigint;
                    NEW."SyncSeq" := nextval('inpatient.sync_sequence');
                    IF TG_OP = 'UPDATE' AND NEW."UpdatedAt" IS NOT DISTINCT FROM OLD."UpdatedAt" THEN
                        NEW."UpdatedAt" := now();
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                """);
            foreach (var table in SyncedTables)
            {
                migrationBuilder.Sql(
                    $"CREATE TRIGGER trg_{table}_sync_track BEFORE INSERT OR UPDATE ON \"inpatient\".\"{table}\" " +
                    "FOR EACH ROW EXECUTE FUNCTION \"inpatient\".erp_sync_track();");
            }
        }

        private static readonly string[] SyncedTables =
            ["room_types", "wards", "rooms", "beds", "admission_requests", "admissions", "admission_deposits", "admission_deposit_refunds"];

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in SyncedTables)
                migrationBuilder.Sql($"DROP TRIGGER IF EXISTS trg_{table}_sync_track ON \"inpatient\".\"{table}\";");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS \"inpatient\".erp_sync_track();");

            migrationBuilder.DropTable(
                name: "admission_care_team",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "admission_counters",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "admission_deposit_refunds",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "admission_deposits",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "admission_history",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "admission_requests",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "bed_status_history",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "bed_stays",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "deposit_receipt_counters",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "discharge_summaries",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "inpatient_settings",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "stay_charge_days",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "beds",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "admissions",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "rooms",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "room_types",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "wards",
                schema: "inpatient");

            migrationBuilder.DropSequence(
                name: "sync_sequence",
                schema: "inpatient");
        }
    }
}
