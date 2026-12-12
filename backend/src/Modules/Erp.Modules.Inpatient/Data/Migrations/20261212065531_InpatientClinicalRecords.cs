using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Inpatient.Data.Migrations
{
    /// <inheritdoc />
    public partial class InpatientClinicalRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EarlyWarningExclusionReason",
                schema: "inpatient",
                table: "admissions",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "clinical_notes",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Text = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorRole = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedOnDeviceAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    CorrectsRecordId = table.Column<Guid>(type: "uuid", nullable: true),
                    CorrectionKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    CorrectionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_clinical_notes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_clinical_notes_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "handover_sessions",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    WardId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ShiftCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    OutgoingNurseUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceivingNurseUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    GivenAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    AcknowledgedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    AcknowledgmentNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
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
                    table.PrimaryKey("PK_handover_sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_handover_sessions_wards_WardId",
                        column: x => x.WardId,
                        principalSchema: "inpatient",
                        principalTable: "wards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "medication_orders",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DrugName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    DrugCatalogCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DoseAmount = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    DoseUnit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Route = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ScheduleType = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    TimesOfDayCsv = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    IntervalHours = table.Column<int>(type: "integer", nullable: true),
                    PrnMinIntervalMinutes = table.Column<int>(type: "integer", nullable: true),
                    PrnMaxDosesPer24Hours = table.Column<int>(type: "integer", nullable: true),
                    StartAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    EndAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    Instructions = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    IsHighAlert = table.Column<bool>(type: "boolean", nullable: false),
                    IsTimeCritical = table.Column<bool>(type: "boolean", nullable: false),
                    PriceListCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ReplacesOrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrderedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DiscontinuedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    DiscontinuedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DiscontinueReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("PK_medication_orders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_medication_orders_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "procedure_records",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ServiceCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    PerformedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PerformedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorRole = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedOnDeviceAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    CorrectsRecordId = table.Column<Guid>(type: "uuid", nullable: true),
                    CorrectionKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    CorrectionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_procedure_records", x => x.Id);
                    table.ForeignKey(
                        name: "FK_procedure_records_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "vital_signs",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RespirationRate = table.Column<int>(type: "integer", nullable: true),
                    SpO2 = table.Column<int>(type: "integer", nullable: true),
                    SpO2Scale = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    OnOxygen = table.Column<bool>(type: "boolean", nullable: true),
                    OxygenFlowLitresPerMinute = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    OxygenDevice = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SystolicPressure = table.Column<int>(type: "integer", nullable: true),
                    DiastolicPressure = table.Column<int>(type: "integer", nullable: true),
                    Pulse = table.Column<int>(type: "integer", nullable: true),
                    Consciousness = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    TemperatureCelsius = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    PainScore = table.Column<int>(type: "integer", nullable: true),
                    BloodGlucose = table.Column<decimal>(type: "numeric(6,1)", precision: 6, scale: 1, nullable: true),
                    WeightKg = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    TakenAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    EarlyWarningScore = table.Column<int>(type: "integer", nullable: true),
                    EarlyWarningBand = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    AnySingleParameterThree = table.Column<bool>(type: "boolean", nullable: true),
                    ScoringScheme = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    PolicyVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    NotScoredReason = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorRole = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedOnDeviceAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    CorrectsRecordId = table.Column<Guid>(type: "uuid", nullable: true),
                    CorrectionKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    CorrectionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vital_signs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_vital_signs_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ward_tasks",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    WardId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Details = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    DueAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ShiftCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    CompletedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CancelledAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    CancelledByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("PK_ward_tasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ward_tasks_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "handover_entries",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HandoverSessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Situation = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Background = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Assessment = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Recommendation = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_handover_entries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_handover_entries_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_handover_entries_handover_sessions_HandoverSessionId",
                        column: x => x.HandoverSessionId,
                        principalSchema: "inpatient",
                        principalTable: "handover_sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "medication_administrations",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicationOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    DoseId = table.Column<Guid>(type: "uuid", nullable: true),
                    ScheduledForUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OutcomeReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    AmountGiven = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    Unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Route = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Site = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AdministeredAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    PatientIdScanned = table.Column<bool>(type: "boolean", nullable: false),
                    MedicationScanned = table.Column<bool>(type: "boolean", nullable: false),
                    WitnessUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedOffline = table.Column<bool>(type: "boolean", nullable: false),
                    PossibleDuplicate = table.Column<bool>(type: "boolean", nullable: false),
                    DuplicateAcknowledged = table.Column<bool>(type: "boolean", nullable: false),
                    DuplicateReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorRole = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedOnDeviceAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    CorrectsRecordId = table.Column<Guid>(type: "uuid", nullable: true),
                    CorrectionKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    CorrectionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_medication_administrations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_medication_administrations_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_medication_administrations_medication_orders_MedicationOrde~",
                        column: x => x.MedicationOrderId,
                        principalSchema: "inpatient",
                        principalTable: "medication_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "consumable_usages",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ServiceCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    ProcedureRecordId = table.Column<Guid>(type: "uuid", nullable: true),
                    UsedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    SyncSeq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('inpatient.sync_sequence')"),
                    SyncTxId = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorRole = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedOnDeviceAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    CorrectsRecordId = table.Column<Guid>(type: "uuid", nullable: true),
                    CorrectionKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    CorrectionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consumable_usages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_consumable_usages_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_consumable_usages_procedure_records_ProcedureRecordId",
                        column: x => x.ProcedureRecordId,
                        principalSchema: "inpatient",
                        principalTable: "procedure_records",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "early_warning_alerts",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    WardId = table.Column<Guid>(type: "uuid", nullable: false),
                    VitalSignsRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Band = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Score = table.Column<int>(type: "integer", nullable: false),
                    OpenedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    AcknowledgedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    AcknowledgedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResponseNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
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
                    table.PrimaryKey("PK_early_warning_alerts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_early_warning_alerts_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_early_warning_alerts_vital_signs_VitalSignsRecordId",
                        column: x => x.VitalSignsRecordId,
                        principalSchema: "inpatient",
                        principalTable: "vital_signs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "medication_safety_flags",
                schema: "inpatient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicationOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdministrationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    RaisedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    ReviewedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewOutcome = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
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
                    table.PrimaryKey("PK_medication_safety_flags", x => x.Id);
                    table.ForeignKey(
                        name: "FK_medication_safety_flags_admissions_AdmissionId",
                        column: x => x.AdmissionId,
                        principalSchema: "inpatient",
                        principalTable: "admissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_medication_safety_flags_medication_administrations_Administ~",
                        column: x => x.AdministrationId,
                        principalSchema: "inpatient",
                        principalTable: "medication_administrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_clinical_notes_AdmissionId_CreatedAt",
                schema: "inpatient",
                table: "clinical_notes",
                columns: new[] { "AdmissionId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_clinical_notes_CorrectsRecordId",
                schema: "inpatient",
                table: "clinical_notes",
                column: "CorrectsRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_clinical_notes_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "clinical_notes",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_clinical_notes_TenantId",
                schema: "inpatient",
                table: "clinical_notes",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_consumable_usages_AdmissionId_UsedAtUtc",
                schema: "inpatient",
                table: "consumable_usages",
                columns: new[] { "AdmissionId", "UsedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_consumable_usages_CorrectsRecordId",
                schema: "inpatient",
                table: "consumable_usages",
                column: "CorrectsRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_consumable_usages_ProcedureRecordId",
                schema: "inpatient",
                table: "consumable_usages",
                column: "ProcedureRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_consumable_usages_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "consumable_usages",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_consumable_usages_TenantId",
                schema: "inpatient",
                table: "consumable_usages",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_early_warning_alerts_AdmissionId_OpenedAtUtc",
                schema: "inpatient",
                table: "early_warning_alerts",
                columns: new[] { "AdmissionId", "OpenedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_early_warning_alerts_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "early_warning_alerts",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_early_warning_alerts_TenantId_WardId_AcknowledgedAtUtc",
                schema: "inpatient",
                table: "early_warning_alerts",
                columns: new[] { "TenantId", "WardId", "AcknowledgedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_early_warning_alerts_VitalSignsRecordId",
                schema: "inpatient",
                table: "early_warning_alerts",
                column: "VitalSignsRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_handover_entries_AdmissionId",
                schema: "inpatient",
                table: "handover_entries",
                column: "AdmissionId");

            migrationBuilder.CreateIndex(
                name: "IX_handover_entries_HandoverSessionId",
                schema: "inpatient",
                table: "handover_entries",
                column: "HandoverSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_handover_sessions_ReceivingNurseUserId_Status",
                schema: "inpatient",
                table: "handover_sessions",
                columns: new[] { "ReceivingNurseUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_handover_sessions_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "handover_sessions",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_handover_sessions_TenantId_WardId_ShiftDate",
                schema: "inpatient",
                table: "handover_sessions",
                columns: new[] { "TenantId", "WardId", "ShiftDate" });

            migrationBuilder.CreateIndex(
                name: "IX_handover_sessions_WardId",
                schema: "inpatient",
                table: "handover_sessions",
                column: "WardId");

            migrationBuilder.CreateIndex(
                name: "IX_medication_administrations_AdmissionId",
                schema: "inpatient",
                table: "medication_administrations",
                column: "AdmissionId");

            migrationBuilder.CreateIndex(
                name: "IX_medication_administrations_CorrectsRecordId",
                schema: "inpatient",
                table: "medication_administrations",
                column: "CorrectsRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_medication_administrations_DoseId",
                schema: "inpatient",
                table: "medication_administrations",
                column: "DoseId");

            migrationBuilder.CreateIndex(
                name: "IX_medication_administrations_MedicationOrderId_AdministeredAt~",
                schema: "inpatient",
                table: "medication_administrations",
                columns: new[] { "MedicationOrderId", "AdministeredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_medication_administrations_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "medication_administrations",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_medication_administrations_TenantId",
                schema: "inpatient",
                table: "medication_administrations",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_medication_orders_AdmissionId_Status",
                schema: "inpatient",
                table: "medication_orders",
                columns: new[] { "AdmissionId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_medication_orders_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "medication_orders",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_medication_orders_TenantId",
                schema: "inpatient",
                table: "medication_orders",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_medication_safety_flags_AdministrationId",
                schema: "inpatient",
                table: "medication_safety_flags",
                column: "AdministrationId");

            migrationBuilder.CreateIndex(
                name: "IX_medication_safety_flags_AdmissionId_ReviewedAtUtc",
                schema: "inpatient",
                table: "medication_safety_flags",
                columns: new[] { "AdmissionId", "ReviewedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_medication_safety_flags_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "medication_safety_flags",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_medication_safety_flags_TenantId",
                schema: "inpatient",
                table: "medication_safety_flags",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_procedure_records_AdmissionId_PerformedAtUtc",
                schema: "inpatient",
                table: "procedure_records",
                columns: new[] { "AdmissionId", "PerformedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_procedure_records_CorrectsRecordId",
                schema: "inpatient",
                table: "procedure_records",
                column: "CorrectsRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_procedure_records_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "procedure_records",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_procedure_records_TenantId",
                schema: "inpatient",
                table: "procedure_records",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_vital_signs_AdmissionId_TakenAtUtc",
                schema: "inpatient",
                table: "vital_signs",
                columns: new[] { "AdmissionId", "TakenAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_vital_signs_CorrectsRecordId",
                schema: "inpatient",
                table: "vital_signs",
                column: "CorrectsRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_vital_signs_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "vital_signs",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_vital_signs_TenantId",
                schema: "inpatient",
                table: "vital_signs",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ward_tasks_AdmissionId_Status",
                schema: "inpatient",
                table: "ward_tasks",
                columns: new[] { "AdmissionId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ward_tasks_SyncTxId_SyncSeq",
                schema: "inpatient",
                table: "ward_tasks",
                columns: new[] { "SyncTxId", "SyncSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_ward_tasks_TenantId_WardId_Status_DueAtUtc",
                schema: "inpatient",
                table: "ward_tasks",
                columns: new[] { "TenantId", "WardId", "Status", "DueAtUtc" });

            // The SQL is written out here so this migration never changes once applied. The sync function was created by
            // InitialInpatient.
            foreach (var table in SyncedTables)
            {
                migrationBuilder.Sql(
                    $"CREATE TRIGGER trg_{table}_sync_track BEFORE INSERT OR UPDATE ON \"inpatient\".\"{table}\" " +
                    "FOR EACH ROW EXECUTE FUNCTION \"inpatient\".erp_sync_track();");
            }

            // Clinical events are append-only: a correction is a new record, never an UPDATE or DELETE.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION "inpatient".erp_clinical_append_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'inpatient clinical records are append-only (%)', TG_TABLE_NAME;
                END;
                $$;
                """);
            foreach (var table in AppendOnlyTables)
            {
                migrationBuilder.Sql(
                    $"CREATE TRIGGER trg_{table}_append_only BEFORE UPDATE OR DELETE ON \"inpatient\".\"{table}\" " +
                    "FOR EACH ROW EXECUTE FUNCTION \"inpatient\".erp_clinical_append_only();");
            }
        }

        private static readonly string[] SyncedTables =
        [
            "vital_signs", "early_warning_alerts", "medication_orders", "medication_administrations", "medication_safety_flags",
            "clinical_notes", "handover_sessions", "procedure_records", "consumable_usages", "ward_tasks"
        ];

        private static readonly string[] AppendOnlyTables =
            ["vital_signs", "medication_administrations", "clinical_notes", "procedure_records", "consumable_usages"];

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in AppendOnlyTables)
                migrationBuilder.Sql($"DROP TRIGGER IF EXISTS trg_{table}_append_only ON \"inpatient\".\"{table}\";");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS \"inpatient\".erp_clinical_append_only();");
            foreach (var table in SyncedTables)
                migrationBuilder.Sql($"DROP TRIGGER IF EXISTS trg_{table}_sync_track ON \"inpatient\".\"{table}\";");

            migrationBuilder.DropTable(
                name: "clinical_notes",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "consumable_usages",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "early_warning_alerts",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "handover_entries",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "medication_safety_flags",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "ward_tasks",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "procedure_records",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "vital_signs",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "handover_sessions",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "medication_administrations",
                schema: "inpatient");

            migrationBuilder.DropTable(
                name: "medication_orders",
                schema: "inpatient");

            migrationBuilder.DropColumn(
                name: "EarlyWarningExclusionReason",
                schema: "inpatient",
                table: "admissions");
        }
    }
}
