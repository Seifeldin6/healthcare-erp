using System.Globalization;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Services.Billing;
using Erp.Modules.Core.Services.OwnerConsole;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Reporting;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.Reporting;

// Core's report sources: the platform owner's reports of tasks 10 to 12 (subscription revenue, churn, usage, commission,
// payouts) and the task 13 branch activity report. Platform reports carry tenant and consultant business data and counts
// only, never patient data (owner decision V-09).
public sealed class CoreReportSource : SqlReportSource<CoreDbContext>
{
    public const string SubscriptionRevenue = "platform.subscription-revenue";
    public const string Churn = "platform.churn";
    public const string TenantUsage = "platform.tenant-usage";
    public const string Commission = "platform.commission";
    public const string Payouts = "platform.payouts";
    public const string BranchActivity = "tenant.branch-activity";

    private readonly IBranchDirectory _branches;
    private readonly BillingOptions _billing;
    private readonly OwnerConsoleOptions _console;

    public CoreReportSource(
        IReportingDbContextFactory<CoreDbContext> factory,
        IBranchDirectory branches,
        IOptions<BillingOptions> billing,
        IOptions<OwnerConsoleOptions> console)
        : base(factory)
    {
        _branches = branches;
        _billing = billing.Value;
        _console = console.Value;
    }

    protected override IReadOnlyList<SqlReportSpec> Specs => All;

    public override IReadOnlyList<ReportDefinition> Definitions => [.. All.Select(s => s.Definition), ChurnDefinition];

    public override async Task<ReportData> RunAsync(ResolvedReportQuery query, int maxGroups, CancellationToken ct)
    {
        if (query.Definition.Key == Churn)
            return await RunChurnAsync(query, ct);

        var data = await base.RunAsync(query, maxGroups, ct);
        var branchIndex = query.GroupBy.ToList().IndexOf("branch");
        if (query.Definition.Key != BranchActivity || branchIndex < 0 || query.TenantId is not { } tenantId)
            return data;

        // Branch names live in HospitalBookings; they are read through IBranchDirectory, never by joining its tables.
        var names = (await _branches.ListBranchesAsync(tenantId, ct)).ToDictionary(b => b.Id.ToString(), b => b.Name);
        var rows = data.Rows.Select(r =>
        {
            if (!r.Grouped[branchIndex])
                return r;
            var labels = r.Labels.ToArray();
            labels[branchIndex] = r.Keys[branchIndex] is { } key ? names.GetValueOrDefault(key) : "No branch selected";
            return r with { Labels = labels };
        }).ToList();
        return data with { Rows = rows };
    }

    private static readonly IReadOnlyDictionary<string, ReportScope> PlatformOwner =
        new Dictionary<string, ReportScope> { [Roles.SuperAdmin] = ReportScope.Platform };

    private static readonly ReportDefinition ChurnDefinition = new()
    {
        Key = Churn,
        Module = ModuleNames.Core,
        Title = "Tenant churn",
        Description = "Logo and revenue churn per calendar month: tenants subscribed at the start of the month, tenants whose access ended in "
                      + "the month and was not renewed within Console:ChurnAfterDays, and their monthly income.",
        RoleScopes = PlatformOwner,
        PrivacyClass = ReportPrivacyClass.Financial,
        Dimensions = [new ReportDimensionInfo(ReportTimeGrains.Month, "Month", true)],
        Measures =
        [
            new("subscribedAtStart", "Subscribed at start", ReportValueKind.Count, false, null),
            new("churned", "Churned", ReportValueKind.Count, true, null),
            new("logoChurnRatePercent", "Logo churn %", ReportValueKind.Percent, false, "Churned divided by subscribed at start."),
            new("monthlyIncomeAtStart", "Monthly income at start", ReportValueKind.Money, false, null),
            new("churnedMonthlyIncome", "Churned monthly income", ReportValueKind.Money, true, null),
            new("revenueChurnRatePercent", "Revenue churn %", ReportValueKind.Percent, false, "Churned monthly income divided by monthly income at start.")
        ],
        Filters = [],
        DefaultGroupBy = [ReportTimeGrains.Month],
        DefaultMeasures = ["subscribedAtStart", "churned", "logoChurnRatePercent", "monthlyIncomeAtStart", "churnedMonthlyIncome", "revenueChurnRatePercent"],
        RequiredDimensions = [ReportTimeGrains.Month],
        MaxDimensions = 1,
        MaxRangeDays = 366,
        Alignment = ReportPeriodAlignment.Month,
        SupportsComparison = false,
        SupportsDrillDown = false,
        DateBasis = "Calendar months in Reporting:TimeZone."
    };

    // Folds in the task 11 churn computation (OwnerConsoleQueries) with months cut in the reporting time zone.
    private async Task<ReportData> RunChurnAsync(ResolvedReportQuery query, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(query.TimeZone);
        var starts = new List<DateTimeOffset>();
        var ends = new List<DateTimeOffset>();
        var labels = new List<string>();
        for (var month = ReportPeriods.LocalDate(query.FromUtc, zone); ReportPeriods.StartOfDay(month, zone) < query.ToUtc; month = month.AddMonths(1))
        {
            starts.Add(ReportPeriods.StartOfDay(month, zone));
            ends.Add(ReportPeriods.StartOfDay(month.AddMonths(1), zone));
            labels.Add(month.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        }

        await using var db = CreateDbContext();
        var sqlRows = await OwnerConsoleQueries.ChurnByMonthAsync(db, starts, ends, DateTimeOffset.UtcNow, _billing.GraceDays, _console.ChurnAfterDays, ct);

        var rows = new List<ReportDataRow>();
        for (var i = 0; i < sqlRows.Count; i++)
        {
            var r = sqlRows[i];
            var all = new Dictionary<string, decimal?>
            {
                ["subscribedAtStart"] = r.SubscribedAtStart,
                ["churned"] = r.Churned,
                ["logoChurnRatePercent"] = r.SubscribedAtStart > 0 ? decimal.Round(r.Churned * 100m / r.SubscribedAtStart, 1) : null,
                ["monthlyIncomeAtStart"] = r.MonthlyIncomeAtStart,
                ["churnedMonthlyIncome"] = r.ChurnedMonthlyIncome,
                ["revenueChurnRatePercent"] = r.MonthlyIncomeAtStart > 0 ? decimal.Round(r.ChurnedMonthlyIncome * 100m / r.MonthlyIncomeAtStart, 1) : null
            };
            rows.Add(new ReportDataRow([labels[i]], [labels[i]], [true], query.Measures.Select(m => all[m]).ToList(), null));
        }

        var totals = new Dictionary<string, decimal?>
        {
            ["churned"] = sqlRows.Sum(r => r.Churned),
            ["churnedMonthlyIncome"] = sqlRows.Sum(r => r.ChurnedMonthlyIncome)
        };
        rows.Add(new ReportDataRow([null], [null], [false], query.Measures.Select(m => totals.GetValueOrDefault(m)).ToList(), null));
        return new ReportData(rows, false);
    }

    private static readonly IReadOnlyList<SqlReportSpec> All =
    [
        new SqlReportSpec
        {
            Key = SubscriptionRevenue,
            Module = ModuleNames.Core,
            Title = "Subscription revenue",
            Description = "Recorded subscription payments (cash basis) by month, tenant, module, billing period or payment method: list price (gross), "
                          + "discount, tax and the agreed amount received (net). Voided payments are excluded.",
            RoleScopes = PlatformOwner,
            PrivacyClass = ReportPrivacyClass.Financial,
            DateBasis = "Time the payment was received.",
            TimeGrains = [ReportTimeGrains.Day, ReportTimeGrains.Week, ReportTimeGrains.Month],
            Dimensions =
            [
                new("tenant", "Tenant", "p.\"TenantId\"", "t.\"Name\""),
                new("module", "Module", "l.\"ModuleName\""),
                new("billingPeriod", "Billing period", "l.\"BillingPeriod\""),
                new("paymentMethod", "Payment method", "p.\"Method\""),
                new("tenantType", "Tenant type", "t.\"TenantType\"")
            ],
            Measures =
            [
                new("payments", "Payments", ReportValueKind.Count, "COUNT(DISTINCT payment_id)", Additive: false),
                new("gross", "Gross (list price)", ReportValueKind.Money, "COALESCE(SUM(list_amount), 0)"),
                new("discount", "Discount", ReportValueKind.Money, "COALESCE(SUM(discount_amount), 0)"),
                new("tax", "Tax", ReportValueKind.Money, "0::numeric", Definition: "Always zero until the Accounting module exists."),
                new("net", "Net (agreed amount received)", ReportValueKind.Money, "COALESCE(SUM(agreed_amount), 0)")
            ],
            Filters =
            [
                new("tenantId", "Tenant", ReportFilterType.Guid, "p.\"TenantId\" = {0}"),
                new("module", "Module", ReportFilterType.Text, "l.\"ModuleName\" = {0}")
            ],
            DefaultGroupBy = [ReportTimeGrains.Month],
            DrillDown =
            [
                new("paymentId", "Payment id", "p.\"Id\""),
                new("receivedAtUtc", "Received (UTC)", "p.\"ReceivedAtUtc\""),
                new("tenant", "Tenant", "t.\"Name\""),
                new("module", "Module", "l.\"ModuleName\""),
                new("billingPeriod", "Billing period", "l.\"BillingPeriod\""),
                new("periods", "Periods", "l.\"PeriodsCount\""),
                new("listAmount", "List amount", "l.\"ListAmount\""),
                new("discountAmount", "Discount", "l.\"DiscountAmount\""),
                new("agreedAmount", "Agreed amount", "l.\"AgreedAmount\""),
                new("paymentMethod", "Payment method", "p.\"Method\"")
            ],
            FromSql = """
                core.subscription_payment_lines l
                JOIN core.subscription_payments p ON p."Id" = l."SubscriptionPaymentId"
                JOIN core.tenants t ON t."Id" = p."TenantId"
                """,
            WhereSql = "p.\"Status\" = 'Recorded' AND NOT p.\"IsDeleted\" AND NOT l.\"IsDeleted\"",
            TimestampSql = "p.\"ReceivedAtUtc\"",
            TenantSql = "p.\"TenantId\"",
            Columns =
            [
                new("payment_id", "p.\"Id\""),
                new("list_amount", "l.\"ListAmount\""),
                new("discount_amount", "l.\"DiscountAmount\""),
                new("agreed_amount", "l.\"AgreedAmount\"")
            ]
        },

        new SqlReportSpec
        {
            Key = TenantUsage,
            Module = ModuleNames.Core,
            Title = "Usage per tenant",
            Description = "Daily usage snapshot totals per tenant: sign-ins, bookings created, visits and consultations completed, peak active staff "
                          + "and storage. Counts only, with no patient, doctor or clinical dimension.",
            RoleScopes = PlatformOwner,
            DateBasis = "Snapshot day (the snapshot counts whole UTC days).",
            TimeGrains = [ReportTimeGrains.Day, ReportTimeGrains.Week, ReportTimeGrains.Month],
            Dimensions = [new("tenant", "Tenant", "u.\"TenantId\"", "t.\"Name\"")],
            Measures =
            [
                new("signIns", "Sign-ins", ReportValueKind.Count, "COALESCE(SUM(sign_ins), 0)"),
                new("bookingsCreated", "Bookings created", ReportValueKind.Count, "COALESCE(SUM(bookings_created), 0)"),
                new("visitsCompleted", "Visits completed", ReportValueKind.Count, "COALESCE(SUM(visits_completed), 0)"),
                new("consultationsCompleted", "Consultations completed", ReportValueKind.Count, "COALESCE(SUM(consultations_completed), 0)"),
                new("peakActiveStaff", "Peak active staff", ReportValueKind.Count, "COALESCE(MAX(active_staff), 0)", Additive: false),
                new("peakStorageBytes", "Peak storage (bytes)", ReportValueKind.Bytes, "COALESCE(MAX(storage_bytes), 0)", Additive: false)
            ],
            Filters = [new("tenantId", "Tenant", ReportFilterType.Guid, "u.\"TenantId\" = {0}")],
            DefaultGroupBy = [ReportTimeGrains.Month],
            FromSql = "core.tenant_usage_daily u JOIN core.tenants t ON t.\"Id\" = u.\"TenantId\"",
            TimestampSql = "(u.\"UsageDate\"::timestamp AT TIME ZONE 'UTC')",
            TenantSql = "u.\"TenantId\"",
            Columns =
            [
                new("sign_ins", "u.\"SignIns\""),
                new("bookings_created", "u.\"BookingsCreated\""),
                new("visits_completed", "u.\"VisitsCompleted\""),
                new("consultations_completed", "u.\"ConsultationsCompleted\""),
                new("active_staff", "u.\"ActiveStaffUsers\""),
                new("storage_bytes", "u.\"StorageBytes\"")
            ]
        },

        new SqlReportSpec
        {
            Key = Commission,
            Module = ModuleNames.Core,
            Title = "Commission revenue",
            Description = "Consultation earnings, refunds and the platform commission from the consultant ledger, by month or consultant.",
            RoleScopes = PlatformOwner,
            PrivacyClass = ReportPrivacyClass.Financial,
            DateBasis = "Time the ledger entry was written.",
            TimeGrains = [ReportTimeGrains.Day, ReportTimeGrains.Week, ReportTimeGrains.Month],
            Dimensions = [new("consultant", "Consultant", "e.\"ConsultantUserId\"", "u.\"FullName\"")],
            Measures =
            [
                new("consultations", "Consultations paid", ReportValueKind.Count, "COUNT(*) FILTER (WHERE entry_type = 'Earning')"),
                new("gross", "Gross earnings", ReportValueKind.Money, "COALESCE(SUM(amount) FILTER (WHERE entry_type = 'Earning'), 0)"),
                new("refunds", "Refunds", ReportValueKind.Money, "-COALESCE(SUM(amount) FILTER (WHERE entry_type = 'RefundReversal'), 0)"),
                new("commission", "Commission (net of reversals)", ReportValueKind.Money,
                    "-COALESCE(SUM(amount) FILTER (WHERE entry_type IN ('Commission', 'CommissionReversal')), 0)")
            ],
            Filters = [new("consultantUserId", "Consultant", ReportFilterType.Guid, "e.\"ConsultantUserId\" = {0}")],
            DefaultGroupBy = [ReportTimeGrains.Month],
            FromSql = "core.consultant_ledger_entries e JOIN core.users u ON u.\"Id\" = e.\"ConsultantUserId\"",
            WhereSql = "e.\"EntryType\" IN ('Earning', 'Commission', 'CommissionReversal', 'RefundReversal')",
            TimestampSql = "e.\"CreatedAt\"",
            Columns = [new("entry_type", "e.\"EntryType\""), new("amount", "e.\"Amount\"")]
        },

        new SqlReportSpec
        {
            Key = Payouts,
            Module = ModuleNames.Core,
            Title = "Consultant payouts",
            Description = "Weekly consultant payouts by status, method, consultant or time.",
            RoleScopes = PlatformOwner,
            PrivacyClass = ReportPrivacyClass.Financial,
            DateBasis = "Time the payout was claimed.",
            TimeGrains = [ReportTimeGrains.Day, ReportTimeGrains.Week, ReportTimeGrains.Month],
            Dimensions =
            [
                new("status", "Payout status", "p.\"Status\""),
                new("method", "Payout method", "p.\"Method\""),
                new("consultant", "Consultant", "p.\"ConsultantUserId\"", "u.\"FullName\"")
            ],
            Measures =
            [
                new("payouts", "Payouts", ReportValueKind.Count, "COUNT(*)"),
                new("amount", "Amount", ReportValueKind.Money, "COALESCE(SUM(amount), 0)")
            ],
            DefaultGroupBy = ["status"],
            FromSql = "core.consultant_payouts p JOIN core.users u ON u.\"Id\" = p.\"ConsultantUserId\"",
            TimestampSql = "p.\"CreatedAt\"",
            Columns = [new("amount", "p.\"Amount\"")]
        },

        new SqlReportSpec
        {
            Key = BranchActivity,
            Module = ModuleNames.Core,
            Title = "Branch activity",
            Description = "Staff sessions per branch: sessions, staff signed in, open sessions and signed-in hours (open sessions count up to now).",
            RoleScopes = new Dictionary<string, ReportScope> { [Roles.TenantAdmin] = ReportScope.Tenant },
            DateBasis = "Sign-in time of the session.",
            Dimensions =
            [
                new("branch", "Branch", "s.\"BranchId\""),
                new("staff", "Staff member", "s.\"UserId\"", "u.\"FullName\""),
                new("role", "Role", "u.\"Role\""),
                new("branchSource", "Branch source", "s.\"BranchSource\"")
            ],
            Measures =
            [
                new("sessions", "Sessions", ReportValueKind.Count, "COUNT(*)"),
                new("staffSignedIn", "Staff signed in", ReportValueKind.Count, "COUNT(DISTINCT user_id)", Additive: false),
                new("openSessions", "Open sessions", ReportValueKind.Count, "COUNT(*) FILTER (WHERE signed_out IS NULL)"),
                new("signedInHours", "Signed-in hours", ReportValueKind.Hours, "ROUND(COALESCE(SUM(seconds), 0)::numeric / 3600.0, 2)")
            ],
            Filters =
            [
                new("branchId", "Branch", ReportFilterType.Guid, "s.\"BranchId\" = {0}"),
                new("userId", "Staff member", ReportFilterType.Guid, "s.\"UserId\" = {0}")
            ],
            DefaultGroupBy = ["branch", "staff"],
            DrillDown =
            [
                new("sessionId", "Session id", "s.\"Id\""),
                new("staff", "Staff member", "u.\"FullName\""),
                new("role", "Role", "u.\"Role\""),
                new("branchId", "Branch id", "s.\"BranchId\""),
                new("signedInAtUtc", "Signed in (UTC)", "s.\"SignedInAtUtc\""),
                new("signedOutAtUtc", "Signed out (UTC)", "s.\"SignedOutAtUtc\""),
                new("endReason", "End reason", "s.\"EndReason\"")
            ],
            FromSql = "core.branch_sessions s JOIN core.users u ON u.\"Id\" = s.\"UserId\"",
            WhereSql = "NOT s.\"IsDeleted\"",
            TimestampSql = "s.\"SignedInAtUtc\"",
            TenantSql = "s.\"TenantId\"",
            Columns =
            [
                new("user_id", "s.\"UserId\""),
                new("signed_out", "s.\"SignedOutAtUtc\""),
                new("seconds", "GREATEST(EXTRACT(EPOCH FROM (COALESCE(s.\"SignedOutAtUtc\", now()) - s.\"SignedInAtUtc\")), 0)")
            ]
        }
    ];
}
