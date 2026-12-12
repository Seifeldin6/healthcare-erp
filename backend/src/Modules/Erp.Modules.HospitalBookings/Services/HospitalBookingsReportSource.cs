using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Reporting;

namespace Erp.Modules.HospitalBookings.Services;

// Report catalog of the HospitalBookings module. Tenant scope is the HospitalAccessGuard rule written in SQL: the center's
// TenantId must equal the caller's tenant. Drill-down rows never carry patient identifiers or clinical fields; a client
// opens the booking through the bookings endpoints, which apply their own access rules.
//
// Money measures (cash basis, platform currency): gross is the booking fees received (dated by PaidAtUtc), refunds are
// completed refunds (online gateway or at the desk, dated by the cancellation that triggered them, since a booking keeps
// no separate refund time), net = gross - discount - refunds. Discount and tax are zero until price lists and the
// Accounting module exist: a walk-in fee override is stored as the charged fee itself.
public sealed class HospitalBookingsReportSource : SqlReportSource<HospitalBookingsDbContext>
{
    public const string Bookings = "hospital.bookings";
    public const string WalkIns = "hospital.walk-ins";
    public const string NoShows = "hospital.no-shows";
    public const string Refunds = "hospital.refunds";
    public const string Revenue = "hospital.revenue";
    public const string TopServices = "hospital.top-services";
    public const string TopDiagnoses = "hospital.top-diagnoses";
    public const string SlotUtilization = "hospital.slot-utilization";
    public const string WaitTime = "hospital.wait-time";
    public const string MyPatients = "hospital.my-patients";
    public const string Research = "hospital.research";
    public const string CashDrawer = "hospital.cash-drawer";
    public const string Feedback = "hospital.feedback";

    public HospitalBookingsReportSource(IReportingDbContextFactory<HospitalBookingsDbContext> factory)
        : base(factory)
    {
    }

    protected override IReadOnlyList<SqlReportSpec> Specs => All;

    private static readonly IReadOnlyDictionary<string, ReportScope> FrontDesk =
        new Dictionary<string, ReportScope> { [Roles.TenantAdmin] = ReportScope.Tenant, [Roles.Reception] = ReportScope.Tenant };

    private static readonly IReadOnlyDictionary<string, ReportScope> Management =
        new Dictionary<string, ReportScope> { [Roles.TenantAdmin] = ReportScope.Tenant };

    private static readonly IReadOnlyDictionary<string, ReportScope> ManagementAndOwnDoctor =
        new Dictionary<string, ReportScope> { [Roles.TenantAdmin] = ReportScope.Tenant, [Roles.Doctor] = ReportScope.DoctorSelf };

    private static readonly IReadOnlyDictionary<string, ReportScope> DoctorOnly =
        new Dictionary<string, ReportScope> { [Roles.Doctor] = ReportScope.DoctorSelf };

    private static readonly IReadOnlyDictionary<string, ReportScope> ResearchRoles = new Dictionary<string, ReportScope>
    {
        [Roles.SuperAdmin] = ReportScope.Platform,
        [Roles.TenantAdmin] = ReportScope.Tenant,
        [Roles.Doctor] = ReportScope.Tenant
    };

    private const string BookingsFrom = """
        hospital_bookings.bookings b
        JOIN hospital_bookings.hospital_centers h ON h."Id" = b."HospitalCenterId"
        LEFT JOIN hospital_bookings.departments d ON d."Id" = b."DepartmentId"
        """;

    private const string VisitsFrom = """
        hospital_bookings.clinical_visits v
        JOIN hospital_bookings.hospital_centers h ON h."Id" = v."HospitalCenterId"
        LEFT JOIN hospital_bookings.departments d ON d."Id" = v."DepartmentId"
        """;

    private static IReadOnlyList<string> Names<TEnum>() where TEnum : struct, Enum => Enum.GetNames<TEnum>();

    private static readonly IReadOnlyList<SqlDimension> BookingDimensions =
    [
        new("branch", "Branch", "b.\"HospitalCenterId\"", "h.\"Name\""),
        new("department", "Department", "b.\"DepartmentId\"", "d.\"Name\""),
        new("doctor", "Doctor", "b.\"DoctorUserId\"", "b.\"DoctorName\""),
        new("specialty", "Service (specialty)", "b.\"Specialty\""),
        new("status", "Booking status", "b.\"Status\""),
        new("bookingType", "Booking type", "b.\"BookingType\""),
        new("paymentMethod", "Payment method", "b.\"PaymentMethod\"")
    ];

    private static readonly IReadOnlyList<SqlFilter> BookingFilters =
    [
        new("branchId", "Branch", ReportFilterType.Guid, "b.\"HospitalCenterId\" = {0}"),
        new("departmentId", "Department", ReportFilterType.Guid, "b.\"DepartmentId\" = {0}"),
        new("doctorUserId", "Doctor", ReportFilterType.Guid, "b.\"DoctorUserId\" = {0}"),
        new("status", "Booking status", ReportFilterType.Choice, "b.\"Status\" = {0}", Names<BookingStatus>()),
        new("bookingType", "Booking type", ReportFilterType.Choice, "b.\"BookingType\" = {0}", Names<BookingType>()),
        new("paymentMethod", "Payment method", ReportFilterType.Choice, "b.\"PaymentMethod\" = {0}", Names<BookingPaymentMethod>())
    ];

    private static readonly IReadOnlyList<SqlColumn> BookingColumns =
    [
        new("patient_id", "b.\"PatientId\""),
        new("status", "b.\"Status\""),
        new("booking_type", "b.\"BookingType\""),
        new("payment_status", "b.\"PaymentStatus\""),
        new("paid_amount", "b.\"PaidAmount\"")
    ];

    private static readonly IReadOnlyList<SqlMeasure> BookingMeasures =
    [
        new("bookings", "Bookings", ReportValueKind.Count, "COUNT(*)"),
        new("patients", "Distinct patients", ReportValueKind.Count, "COUNT(DISTINCT patient_id)", Additive: false),
        new("completed", "Completed", ReportValueKind.Count, "COUNT(*) FILTER (WHERE status = 'Completed')"),
        new("cancelled", "Cancelled", ReportValueKind.Count, "COUNT(*) FILTER (WHERE status = 'Cancelled')"),
        new("noShows", "No-shows", ReportValueKind.Count, "COUNT(*) FILTER (WHERE status = 'NoShow')"),
        new("walkIns", "Walk-ins", ReportValueKind.Count, "COUNT(*) FILTER (WHERE booking_type = 'WalkIn')"),
        new("online", "Online bookings", ReportValueKind.Count, "COUNT(*) FILTER (WHERE booking_type = 'Online')"),
        new("noShowRatePercent", "No-show rate %", ReportValueKind.Percent,
            "ROUND(100.0 * COUNT(*) FILTER (WHERE status = 'NoShow') / NULLIF(COUNT(*) FILTER (WHERE status IN ('CheckedIn', 'Completed', 'NoShow')), 0), 1)",
            Additive: false, Definition: "No-shows divided by bookings whose patient was expected (checked in, completed or no-show).")
    ];

    private static readonly IReadOnlyList<SqlDrillColumn> BookingDrillDown =
    [
        new("bookingId", "Booking id", "b.\"Id\""),
        new("bookingNumber", "Booking number", "b.\"BookingNumber\""),
        new("scheduledStartUtc", "Scheduled start (UTC)", "b.\"ScheduledStartUtc\""),
        new("branch", "Branch", "h.\"Name\""),
        new("department", "Department", "d.\"Name\""),
        new("doctor", "Doctor", "b.\"DoctorName\""),
        new("status", "Status", "b.\"Status\""),
        new("bookingType", "Booking type", "b.\"BookingType\""),
        new("paymentMethod", "Payment method", "b.\"PaymentMethod\""),
        new("paymentStatus", "Payment status", "b.\"PaymentStatus\""),
        new("paidAmount", "Fee", "b.\"PaidAmount\""),
        new("queueNumber", "Queue number", "b.\"QueueNumber\"")
    ];

    private static SqlReportSpec BookingSpec(string key, string title, string description, string? fixedWhere, IReadOnlyList<string> defaultGroupBy) => new()
    {
        Key = key,
        Module = ModuleNames.HospitalBookings,
        Title = title,
        Description = description,
        RoleScopes = FrontDesk,
        DateBasis = "Scheduled start of the booking.",
        Dimensions = BookingDimensions,
        Measures = BookingMeasures,
        Filters = BookingFilters,
        DefaultGroupBy = defaultGroupBy,
        DefaultMeasures = ["bookings", "patients", "completed", "cancelled", "noShows"],
        DrillDown = BookingDrillDown,
        FromSql = BookingsFrom,
        WhereSql = "NOT b.\"IsDeleted\"" + (fixedWhere is null ? string.Empty : " AND " + fixedWhere),
        TimestampSql = "b.\"ScheduledStartUtc\"",
        TenantSql = "h.\"TenantId\"",
        DoctorSql = "b.\"DoctorUserId\"",
        PatientSql = "b.\"PatientId\"",
        Columns = BookingColumns
    };

    private static readonly IReadOnlyList<SqlReportSpec> All =
    [
        BookingSpec(Bookings, "Bookings",
            "Bookings by status, type, department, doctor or time (use relativePeriod Today for today's bookings), with the no-show rate.",
            null, ["status"]),
        BookingSpec(WalkIns, "Walk-ins", "Walk-in bookings registered at the desk.", "b.\"BookingType\" = 'WalkIn'", ["department"]),
        BookingSpec(NoShows, "No-shows", "Bookings marked as no-show.", "b.\"Status\" = 'NoShow'", ["doctor"]),

        new SqlReportSpec
        {
            Key = Refunds,
            Module = ModuleNames.HospitalBookings,
            Title = "Refunds",
            Description = "Refunds at the desk and online: completed refunds (count and amount) and refunds still waiting for approval or the gateway.",
            RoleScopes = FrontDesk,
            PrivacyClass = ReportPrivacyClass.Financial,
            DateBasis = "Cancellation time of the booking (a refund always follows the cancellation that triggered it).",
            Dimensions =
            [
                new("branch", "Branch", "b.\"HospitalCenterId\"", "h.\"Name\""),
                new("department", "Department", "b.\"DepartmentId\"", "d.\"Name\""),
                new("doctor", "Doctor", "b.\"DoctorUserId\"", "b.\"DoctorName\""),
                new("paymentMethod", "Payment method", "b.\"PaymentMethod\""),
                new("refundChannel", "Refund channel", "CASE WHEN b.\"PaymentMethod\" = 'OnlineGateway' THEN 'Online' ELSE 'Desk' END"),
                new("refundState", "Refund state", "CASE WHEN b.\"PaymentStatus\" = 'RefundPending' THEN 'Pending' ELSE 'Completed' END")
            ],
            Measures =
            [
                new("refunds", "Completed refunds", ReportValueKind.Count, "COUNT(*) FILTER (WHERE payment_status <> 'RefundPending')"),
                new("refundedAmount", "Refunded amount", ReportValueKind.Money, "COALESCE(SUM(paid_amount) FILTER (WHERE payment_status <> 'RefundPending'), 0)"),
                new("pendingRefunds", "Pending refunds", ReportValueKind.Count, "COUNT(*) FILTER (WHERE payment_status = 'RefundPending')"),
                new("pendingAmount", "Pending amount", ReportValueKind.Money, "COALESCE(SUM(paid_amount) FILTER (WHERE payment_status = 'RefundPending'), 0)")
            ],
            Filters =
            [
                new("branchId", "Branch", ReportFilterType.Guid, "b.\"HospitalCenterId\" = {0}"),
                new("departmentId", "Department", ReportFilterType.Guid, "b.\"DepartmentId\" = {0}"),
                new("paymentMethod", "Payment method", ReportFilterType.Choice, "b.\"PaymentMethod\" = {0}", Names<BookingPaymentMethod>())
            ],
            DefaultGroupBy = ["refundChannel"],
            DrillDown = BookingDrillDown,
            FromSql = BookingsFrom,
            WhereSql = "NOT b.\"IsDeleted\" AND b.\"PaidAtUtc\" IS NOT NULL AND b.\"CancelledAtUtc\" IS NOT NULL AND b.\"PaymentStatus\" IN ('RefundPending', 'Refunded', 'RefundedAtDesk')",
            TimestampSql = "b.\"CancelledAtUtc\"",
            TenantSql = "h.\"TenantId\"",
            DoctorSql = "b.\"DoctorUserId\"",
            Columns = [new("payment_status", "b.\"PaymentStatus\""), new("paid_amount", "b.\"PaidAmount\"")]
        },

        new SqlReportSpec
        {
            Key = Revenue,
            Module = ModuleNames.HospitalBookings,
            Title = "Revenue",
            Description = "Booking revenue (cash basis) by any dimension: gross fees received, discount, tax, refunds and net.",
            RoleScopes = Management,
            PrivacyClass = ReportPrivacyClass.Financial,
            DateBasis = "Payment time for fees received; cancellation time for refunds.",
            Dimensions =
            [
                new("branch", "Branch", "m.\"HospitalCenterId\"", "h.\"Name\""),
                new("department", "Department", "m.\"DepartmentId\"", "d.\"Name\""),
                new("doctor", "Doctor", "m.\"DoctorUserId\"", "m.\"DoctorName\""),
                new("specialty", "Service (specialty)", "m.\"Specialty\""),
                new("paymentMethod", "Payment method", "m.\"PaymentMethod\""),
                new("bookingType", "Booking type", "m.\"BookingType\"")
            ],
            Measures =
            [
                new("payments", "Payments", ReportValueKind.Count, "COALESCE(SUM(is_payment), 0)"),
                new("gross", "Gross", ReportValueKind.Money, "COALESCE(SUM(gross), 0)", Definition: "Booking fees received."),
                new("discount", "Discount", ReportValueKind.Money, "0::numeric", Definition: "Always zero until price lists exist."),
                new("tax", "Tax", ReportValueKind.Money, "0::numeric", Definition: "Always zero until the Accounting module exists."),
                new("refunds", "Refunds", ReportValueKind.Money, "COALESCE(SUM(refunded), 0)", Definition: "Completed refunds."),
                new("net", "Net", ReportValueKind.Money, "COALESCE(SUM(gross), 0) - COALESCE(SUM(refunded), 0)", Definition: "Gross minus discount minus refunds.")
            ],
            Filters =
            [
                new("branchId", "Branch", ReportFilterType.Guid, "m.\"HospitalCenterId\" = {0}"),
                new("departmentId", "Department", ReportFilterType.Guid, "m.\"DepartmentId\" = {0}"),
                new("doctorUserId", "Doctor", ReportFilterType.Guid, "m.\"DoctorUserId\" = {0}"),
                new("paymentMethod", "Payment method", ReportFilterType.Choice, "m.\"PaymentMethod\" = {0}", Names<BookingPaymentMethod>()),
                new("bookingType", "Booking type", ReportFilterType.Choice, "m.\"BookingType\" = {0}", Names<BookingType>())
            ],
            DefaultGroupBy = ["month"],
            DrillDown =
            [
                new("bookingId", "Booking id", "m.\"Id\""),
                new("bookingNumber", "Booking number", "m.\"BookingNumber\""),
                new("movement", "Movement", "m.movement"),
                new("atUtc", "Time (UTC)", "m.at"),
                new("amount", "Amount", "m.gross + m.refunded"),
                new("branch", "Branch", "h.\"Name\""),
                new("department", "Department", "d.\"Name\""),
                new("doctor", "Doctor", "m.\"DoctorName\""),
                new("paymentMethod", "Payment method", "m.\"PaymentMethod\"")
            ],
            FromSql = """
                (SELECT b."Id", b."BookingNumber", b."HospitalCenterId", b."DepartmentId", b."DoctorUserId", b."DoctorName", b."Specialty",
                        b."PaymentMethod", b."BookingType", b."PaidAtUtc" AS at, b."PaidAmount" AS gross, 0::numeric AS refunded,
                        1 AS is_payment, 'Payment' AS movement
                   FROM hospital_bookings.bookings b
                  WHERE NOT b."IsDeleted" AND b."PaidAtUtc" IS NOT NULL AND b."PaymentStatus" <> 'Pending'
                 UNION ALL
                 SELECT b."Id", b."BookingNumber", b."HospitalCenterId", b."DepartmentId", b."DoctorUserId", b."DoctorName", b."Specialty",
                        b."PaymentMethod", b."BookingType", b."CancelledAtUtc" AS at, 0::numeric AS gross, b."PaidAmount" AS refunded,
                        0 AS is_payment, 'Refund' AS movement
                   FROM hospital_bookings.bookings b
                  WHERE NOT b."IsDeleted" AND b."PaidAtUtc" IS NOT NULL AND b."CancelledAtUtc" IS NOT NULL
                    AND b."PaymentStatus" IN ('Refunded', 'RefundedAtDesk')) m
                JOIN hospital_bookings.hospital_centers h ON h."Id" = m."HospitalCenterId"
                LEFT JOIN hospital_bookings.departments d ON d."Id" = m."DepartmentId"
                """,
            TimestampSql = "m.at",
            TenantSql = "h.\"TenantId\"",
            DoctorSql = "m.\"DoctorUserId\"",
            Columns = [new("gross", "m.gross"), new("refunded", "m.refunded"), new("is_payment", "m.is_payment")]
        },

        new SqlReportSpec
        {
            Key = TopServices,
            Module = ModuleNames.HospitalBookings,
            Title = "Top services",
            Description = "Completed visits and fees per service (specialty), department or doctor, largest first.",
            RoleScopes = Management,
            DateBasis = "Scheduled start of the completed booking.",
            Dimensions = BookingDimensions.Where(d => d.Key is "branch" or "department" or "doctor" or "specialty").ToList(),
            Measures =
            [
                new("completedVisits", "Completed visits", ReportValueKind.Count, "COUNT(*)"),
                new("patients", "Distinct patients", ReportValueKind.Count, "COUNT(DISTINCT patient_id)", Additive: false),
                new("fees", "Fees collected", ReportValueKind.Money, "COALESCE(SUM(paid_amount) FILTER (WHERE payment_status = 'Paid'), 0)")
            ],
            Filters = BookingFilters.Where(f => f.Key is "branchId" or "departmentId" or "doctorUserId" or "bookingType").ToList(),
            DefaultGroupBy = ["specialty"],
            DrillDown = BookingDrillDown,
            FromSql = BookingsFrom,
            WhereSql = "NOT b.\"IsDeleted\" AND b.\"Status\" = 'Completed'",
            TimestampSql = "b.\"ScheduledStartUtc\"",
            TenantSql = "h.\"TenantId\"",
            DoctorSql = "b.\"DoctorUserId\"",
            Columns = BookingColumns
        },

        new SqlReportSpec
        {
            Key = TopDiagnoses,
            Module = ModuleNames.HospitalBookings,
            Title = "Top diagnoses",
            Description = "Completed visits per ICD-10 code. Groups under the minimum number of distinct patients are hidden, a code is hidden for a "
                          + "period when any month in it is hidden, totals cover the shown groups only, no patient rows are returned, and every read is audited.",
            RoleScopes = ManagementAndOwnDoctor,
            PrivacyClass = ReportPrivacyClass.ClinicalAggregate,
            DateBasis = "Completion time of the visit; the range is widened to whole calendar months.",
            Alignment = ReportPeriodAlignment.Month,
            TimeGrains = [ReportTimeGrains.Month],
            Dimensions = [new("diagnosisCode", "ICD-10 code", "v.\"DiagnosisCode\"")],
            Measures =
            [
                new("visits", "Completed visits", ReportValueKind.Count, "COUNT(*)"),
                new("patients", "Distinct patients", ReportValueKind.Count, "COUNT(DISTINCT patient_id)", Additive: false)
            ],
            DefaultGroupBy = ["diagnosisCode"],
            RequiredDimensions = ["diagnosisCode"],
            MaxDimensions = 2,
            FromSql = "hospital_bookings.clinical_visits v JOIN hospital_bookings.hospital_centers h ON h.\"Id\" = v.\"HospitalCenterId\"",
            WhereSql = "NOT v.\"IsDeleted\" AND v.\"IsCompleted\" AND v.\"DiagnosisCode\" IS NOT NULL",
            TimestampSql = "v.\"CompletedAtUtc\"",
            TenantSql = "h.\"TenantId\"",
            DoctorSql = "v.\"DoctorUserId\"",
            PatientSql = "v.\"PatientId\"",
            Columns = [new("patient_id", "v.\"PatientId\"")]
        },

        new SqlReportSpec
        {
            Key = SlotUtilization,
            Module = ModuleNames.HospitalBookings,
            Title = "Schedule utilization and slot fill rate",
            Description = "Slots published, booked, held and still available, the fill rate, and slots whose booking was completed.",
            RoleScopes = ManagementAndOwnDoctor,
            DateBasis = "Slot start time; slot states are the current ones.",
            Dimensions =
            [
                new("branch", "Branch", "s.\"HospitalCenterId\"", "h.\"Name\""),
                new("department", "Department", "s.\"DepartmentId\"", "d.\"Name\""),
                new("doctor", "Doctor", "s.\"DoctorUserId\"", "s.\"DoctorName\""),
                new("specialty", "Service (specialty)", "s.\"Specialty\"")
            ],
            Measures =
            [
                new("slots", "Slots published", ReportValueKind.Count, "COUNT(*)"),
                new("booked", "Booked", ReportValueKind.Count, "COUNT(*) FILTER (WHERE status = 'Booked')"),
                new("held", "Held (awaiting payment)", ReportValueKind.Count, "COUNT(*) FILTER (WHERE status = 'Held')"),
                new("available", "Available", ReportValueKind.Count, "COUNT(*) FILTER (WHERE status = 'Available')"),
                new("completed", "Completed visits", ReportValueKind.Count, "COUNT(*) FILTER (WHERE completed)"),
                new("fillRatePercent", "Fill rate %", ReportValueKind.Percent,
                    "ROUND(100.0 * COUNT(*) FILTER (WHERE status = 'Booked') / NULLIF(COUNT(*), 0), 1)",
                    Additive: false, Definition: "Booked slots divided by published slots.")
            ],
            Filters =
            [
                new("branchId", "Branch", ReportFilterType.Guid, "s.\"HospitalCenterId\" = {0}"),
                new("departmentId", "Department", ReportFilterType.Guid, "s.\"DepartmentId\" = {0}"),
                new("doctorUserId", "Doctor", ReportFilterType.Guid, "s.\"DoctorUserId\" = {0}")
            ],
            DefaultGroupBy = ["doctor"],
            DrillDown =
            [
                new("slotId", "Slot id", "s.\"Id\""),
                new("startAtUtc", "Start (UTC)", "s.\"StartAtUtc\""),
                new("endAtUtc", "End (UTC)", "s.\"EndAtUtc\""),
                new("branch", "Branch", "h.\"Name\""),
                new("department", "Department", "d.\"Name\""),
                new("doctor", "Doctor", "s.\"DoctorName\""),
                new("status", "Status", "s.\"Status\""),
                new("fee", "Fee", "s.\"ConsultationFee\"")
            ],
            FromSql = """
                hospital_bookings.schedule_slots s
                JOIN hospital_bookings.hospital_centers h ON h."Id" = s."HospitalCenterId"
                LEFT JOIN hospital_bookings.departments d ON d."Id" = s."DepartmentId"
                """,
            WhereSql = "NOT s.\"IsDeleted\"",
            TimestampSql = "s.\"StartAtUtc\"",
            TenantSql = "h.\"TenantId\"",
            DoctorSql = "s.\"DoctorUserId\"",
            Columns =
            [
                new("status", "s.\"Status\""),
                new("completed", "EXISTS (SELECT 1 FROM hospital_bookings.bookings cb WHERE cb.\"ScheduleSlotId\" = s.\"Id\" AND NOT cb.\"IsDeleted\" AND cb.\"Status\" = 'Completed')")
            ]
        },

        new SqlReportSpec
        {
            Key = WaitTime,
            Module = ModuleNames.HospitalBookings,
            Title = "Average wait time",
            Description = "Minutes from the patient's arrival (check-in or walk-in registration) to the first call-in from the queue. Visits "
                          + "whose patient was never called in through the queue (and visits from before call-in existed) use the time the visit was recorded.",
            RoleScopes = Management,
            DateBasis = "Time the visit was recorded.",
            Dimensions =
            [
                new("branch", "Branch", "v.\"HospitalCenterId\"", "h.\"Name\""),
                new("department", "Department", "v.\"DepartmentId\"", "d.\"Name\""),
                new("doctor", "Doctor", "v.\"DoctorUserId\"", "v.\"DoctorName\""),
                new("bookingType", "Booking type", "b.\"BookingType\"")
            ],
            Measures =
            [
                new("visits", "Visits", ReportValueKind.Count, "COUNT(*)"),
                new("calledIn", "Called in from the queue", ReportValueKind.Count, "COUNT(*) FILTER (WHERE called_in)",
                    Definition: "Visits whose wait ends at the recorded call-in; the others end at the visit record."),
                new("averageWaitMinutes", "Average wait (minutes)", ReportValueKind.Minutes, "ROUND(AVG(wait_minutes)::numeric, 1)", Additive: false),
                new("maxWaitMinutes", "Longest wait (minutes)", ReportValueKind.Minutes, "ROUND(MAX(wait_minutes)::numeric, 1)", Additive: false)
            ],
            Filters =
            [
                new("branchId", "Branch", ReportFilterType.Guid, "v.\"HospitalCenterId\" = {0}"),
                new("departmentId", "Department", ReportFilterType.Guid, "v.\"DepartmentId\" = {0}"),
                new("doctorUserId", "Doctor", ReportFilterType.Guid, "v.\"DoctorUserId\" = {0}")
            ],
            DefaultGroupBy = ["department"],
            FromSql = """
                hospital_bookings.clinical_visits v
                JOIN hospital_bookings.bookings b ON b."Id" = v."BookingId"
                JOIN hospital_bookings.hospital_centers h ON h."Id" = v."HospitalCenterId"
                LEFT JOIN hospital_bookings.departments d ON d."Id" = v."DepartmentId"
                """,
            WhereSql = "NOT v.\"IsDeleted\" AND v.\"IsCompleted\" AND b.\"ArrivedAtUtc\" IS NOT NULL AND COALESCE(b.\"CalledInAtUtc\", v.\"VisitedAtUtc\") >= b.\"ArrivedAtUtc\"",
            TimestampSql = "v.\"VisitedAtUtc\"",
            TenantSql = "h.\"TenantId\"",
            DoctorSql = "v.\"DoctorUserId\"",
            Columns =
            [
                new("wait_minutes", "EXTRACT(EPOCH FROM (COALESCE(b.\"CalledInAtUtc\", v.\"VisitedAtUtc\") - b.\"ArrivedAtUtc\")) / 60.0"),
                new("called_in", "b.\"CalledInAtUtc\" IS NOT NULL")
            ]
        },

        new SqlReportSpec
        {
            Key = CashDrawer,
            Module = ModuleNames.HospitalBookings,
            Title = "Cash drawer closings",
            Description = "Closed reception cash drawer shifts: opening balance, cash and other collections, desk refunds, expected and counted cash, and the variance.",
            RoleScopes = Management,
            PrivacyClass = ReportPrivacyClass.Financial,
            DateBasis = "Closing time of the shift.",
            Dimensions =
            [
                new("branch", "Branch", "s.\"HospitalCenterId\"", "h.\"Name\""),
                new("cashier", "Cashier", "s.\"CashierUserId\"")
            ],
            Measures =
            [
                new("shifts", "Shifts", ReportValueKind.Count, "COUNT(*)"),
                new("openingBalance", "Opening balance", ReportValueKind.Money, "COALESCE(SUM(opening), 0)"),
                new("cashCollected", "Cash collected", ReportValueKind.Money, "COALESCE(SUM(cash_collected), 0)"),
                new("nonCashCollected", "Card and POS collected", ReportValueKind.Money, "COALESCE(SUM(non_cash), 0)"),
                new("cashRefunded", "Cash refunded at the desk", ReportValueKind.Money, "COALESCE(SUM(cash_refunded), 0)"),
                new("expectedCash", "Expected cash", ReportValueKind.Money, "COALESCE(SUM(expected), 0)"),
                new("countedCash", "Counted cash", ReportValueKind.Money, "COALESCE(SUM(counted), 0)"),
                new("variance", "Variance", ReportValueKind.Money, "COALESCE(SUM(variance), 0)", Definition: "Counted minus expected cash; negative means cash is missing."),
                new("shiftsWithVariance", "Shifts with a variance", ReportValueKind.Count, "COUNT(*) FILTER (WHERE variance <> 0)")
            ],
            Filters =
            [
                new("branchId", "Branch", ReportFilterType.Guid, "s.\"HospitalCenterId\" = {0}"),
                new("cashierUserId", "Cashier", ReportFilterType.Guid, "s.\"CashierUserId\" = {0}")
            ],
            DefaultGroupBy = ["day"],
            DrillDown =
            [
                new("shiftId", "Shift id", "s.\"Id\""),
                new("branch", "Branch", "h.\"Name\""),
                new("cashierUserId", "Cashier", "s.\"CashierUserId\""),
                new("openedAtUtc", "Opened (UTC)", "s.\"OpenedAtUtc\""),
                new("closedAtUtc", "Closed (UTC)", "s.\"ClosedAtUtc\""),
                new("expectedCash", "Expected cash", "s.\"ExpectedCash\""),
                new("countedCash", "Counted cash", "s.\"CountedCash\""),
                new("variance", "Variance", "s.\"Variance\"")
            ],
            FromSql = "hospital_bookings.cash_drawer_shifts s JOIN hospital_bookings.hospital_centers h ON h.\"Id\" = s.\"HospitalCenterId\"",
            WhereSql = "NOT s.\"IsDeleted\" AND s.\"Status\" = 'Closed'",
            TimestampSql = "s.\"ClosedAtUtc\"",
            TenantSql = "s.\"TenantId\"",
            Columns =
            [
                new("opening", "s.\"OpeningBalance\""),
                new("cash_collected", "s.\"CashCollected\""),
                new("non_cash", "s.\"NonCashCollected\""),
                new("cash_refunded", "s.\"CashRefunded\""),
                new("expected", "s.\"ExpectedCash\""),
                new("counted", "s.\"CountedCash\""),
                new("variance", "s.\"Variance\"")
            ]
        },

        new SqlReportSpec
        {
            Key = Feedback,
            Module = ModuleNames.HospitalBookings,
            Title = "Patient feedback",
            Description = "Post-visit ratings (1 to 5) by branch, department or doctor. Comments are read in the feedback list, never in reports; no patient identity.",
            RoleScopes = ManagementAndOwnDoctor,
            DateBasis = "Time the feedback was submitted.",
            Dimensions =
            [
                new("branch", "Branch", "f.\"HospitalCenterId\"", "h.\"Name\""),
                new("department", "Department", "f.\"DepartmentId\"", "d.\"Name\""),
                new("doctor", "Doctor", "f.\"DoctorUserId\"", "f.\"DoctorName\"")
            ],
            Measures =
            [
                new("responses", "Responses", ReportValueKind.Count, "COUNT(*)"),
                new("averageRating", "Average rating", ReportValueKind.Rating, "ROUND(AVG(rating)::numeric, 2)", Additive: false),
                new("lowRatings", "Ratings of 1 or 2", ReportValueKind.Count, "COUNT(*) FILTER (WHERE rating <= 2)")
            ],
            Filters =
            [
                new("branchId", "Branch", ReportFilterType.Guid, "f.\"HospitalCenterId\" = {0}"),
                new("departmentId", "Department", ReportFilterType.Guid, "f.\"DepartmentId\" = {0}"),
                new("doctorUserId", "Doctor", ReportFilterType.Guid, "f.\"DoctorUserId\" = {0}")
            ],
            DefaultGroupBy = ["doctor"],
            FromSql = """
                hospital_bookings.visit_feedback f
                JOIN hospital_bookings.hospital_centers h ON h."Id" = f."HospitalCenterId"
                LEFT JOIN hospital_bookings.departments d ON d."Id" = f."DepartmentId"
                """,
            WhereSql = "NOT f.\"IsDeleted\"",
            TimestampSql = "f.\"SubmittedAtUtc\"",
            TenantSql = "f.\"TenantId\"",
            DoctorSql = "f.\"DoctorUserId\"",
            Columns = [new("rating", "f.\"Rating\"")]
        },

        new SqlReportSpec
        {
            Key = MyPatients,
            Module = ModuleNames.HospitalBookings,
            Title = "My patients",
            Description = "The calling doctor's completed visits and distinct patients, by day or any other grain.",
            RoleScopes = DoctorOnly,
            DateBasis = "Completion time of the visit.",
            Dimensions =
            [
                new("branch", "Branch", "v.\"HospitalCenterId\"", "h.\"Name\""),
                new("department", "Department", "v.\"DepartmentId\"", "d.\"Name\"")
            ],
            Measures =
            [
                new("visits", "Completed visits", ReportValueKind.Count, "COUNT(*)"),
                new("patients", "Distinct patients", ReportValueKind.Count, "COUNT(DISTINCT patient_id)", Additive: false)
            ],
            DefaultGroupBy = ["day"],
            DrillDown =
            [
                new("visitId", "Visit id", "v.\"Id\""),
                new("bookingId", "Booking id", "v.\"BookingId\""),
                new("completedAtUtc", "Completed (UTC)", "v.\"CompletedAtUtc\""),
                new("branch", "Branch", "h.\"Name\""),
                new("department", "Department", "d.\"Name\"")
            ],
            FromSql = VisitsFrom,
            WhereSql = "NOT v.\"IsDeleted\" AND v.\"IsCompleted\"",
            TimestampSql = "v.\"CompletedAtUtc\"",
            TenantSql = "h.\"TenantId\"",
            DoctorSql = "v.\"DoctorUserId\"",
            Columns = [new("patient_id", "v.\"PatientId\"")]
        },

        new SqlReportSpec
        {
            Key = Research,
            Module = ModuleNames.HospitalBookings,
            Title = "Research analytics",
            Description = "De-identified booking counts by specialty, booking type, status or month. No revenue; groups under the minimum "
                          + "number of distinct patients are hidden with complementary suppression, a group with any small month is hidden, "
                          + "and the range is widened to whole months.",
            RoleScopes = ResearchRoles,
            PrivacyClass = ReportPrivacyClass.Research,
            DateBasis = "Scheduled start of the booking; the range is widened to whole local months.",
            Alignment = ReportPeriodAlignment.Month,
            TimeGrains = [ReportTimeGrains.Month],
            Dimensions = BookingDimensions.Where(d => d.Key is "specialty" or "status" or "bookingType").ToList(),
            Measures =
            [
                new("bookings", "Bookings", ReportValueKind.Count, "COUNT(*)"),
                new("patients", "Distinct patients", ReportValueKind.Count, "COUNT(DISTINCT patient_id)", Additive: false)
            ],
            DefaultGroupBy = ["specialty"],
            MaxDimensions = 2,
            FromSql = BookingsFrom,
            WhereSql = "NOT b.\"IsDeleted\"",
            TimestampSql = "b.\"ScheduledStartUtc\"",
            TenantSql = "h.\"TenantId\"",
            PatientSql = "b.\"PatientId\"",
            Columns = [new("patient_id", "b.\"PatientId\"")]
        }
    ];
}
