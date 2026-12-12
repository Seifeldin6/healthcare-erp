using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Billing;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services.OwnerConsole;

// One tenant subscriber with everything the console filters, sorts and flags on, computed in SQL (member-init class so
// EF Core can filter and order on its properties). Usage is the sum of sign-ins, bookings, visits and consultations.
public sealed class TenantConsoleRow
{
    public Guid TenantId { get; init; }
    public Guid SubscriptionId { get; init; }
    public string Name { get; init; } = default!;
    public TenantType TenantType { get; init; }
    public bool IsActive { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public string PlanCode { get; init; } = default!;
    public string Status { get; init; } = default!;
    public DateTimeOffset? ExpiresAtUtc { get; init; }
    public DateTimeOffset? LastPaymentAtUtc { get; init; }
    public decimal? LastPaymentAmount { get; init; }
    public DateTimeOffset? LastActivityAtUtc { get; init; }
    public int OverdueModules { get; init; }
    public bool RenewalDue { get; init; }
    public int UsageLast30Days { get; init; }
    public int UsagePrevious30Days { get; init; }
}

public sealed record TenantHealth(
    bool AtRisk,
    IReadOnlyList<string> Flags,
    int OverdueModules,
    bool RenewalDue,
    int? DaysSinceLastActivity,
    decimal? UsageTrendPercent,
    int UsageLast30Days,
    int UsagePrevious30Days);

public static class HealthFlags
{
    public const string Overdue = "Overdue";
    public const string RenewalDue = "RenewalDue";
    public const string Inactive = "Inactive";
    public const string UsageDropping = "UsageDropping";
}

public sealed record TenantConsoleFilter(
    string? Status,
    string? Module,
    string? Plan,
    int? ExpiringWithinDays,
    bool? Overdue,
    int? InactiveDays,
    bool? AtRisk,
    string? Search);

public static class OwnerConsoleQueries
{
    public static IQueryable<TenantConsoleRow> Tenants(CoreDbContext db, DateTimeOffset now, int graceDays, OwnerConsoleOptions options)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var lastStart = today.AddDays(-30);
        var previousStart = today.AddDays(-60);
        var renewalHorizon = now.AddDays(options.RenewalDueDays);

        return from t in db.Tenants.AsNoTracking()
               join sub in db.TenantSubscriptions.AsNoTracking() on t.Id equals sub.TenantId
               join s in TenantSubscriptionQueries.Summaries(db, now, graceDays) on t.Id equals s.TenantId
               select new TenantConsoleRow
               {
                   TenantId = t.Id,
                   SubscriptionId = sub.Id,
                   Name = t.Name,
                   TenantType = t.TenantType,
                   IsActive = t.IsActive,
                   CreatedAtUtc = t.CreatedAtUtc,
                   PlanCode = s.PlanCode,
                   Status = s.Status,
                   ExpiresAtUtc = s.ExpiresAtUtc,
                   LastPaymentAtUtc = db.SubscriptionPayments
                       .Where(p => p.TenantId == t.Id && p.Status == SubscriptionPaymentStatus.Recorded)
                       .Max(p => (DateTimeOffset?)p.ReceivedAtUtc),
                   LastPaymentAmount = db.SubscriptionPayments
                       .Where(p => p.TenantId == t.Id && p.Status == SubscriptionPaymentStatus.Recorded)
                       .OrderByDescending(p => p.ReceivedAtUtc)
                       .ThenByDescending(p => p.CreatedAt)
                       .Select(p => (decimal?)p.AmountReceived)
                       .FirstOrDefault(),
                   LastActivityAtUtc = db.Users.Where(u => u.TenantId == t.Id).Max(u => u.LastSignInAtUtc),
                   OverdueModules = db.TenantSubscriptionModules.Count(m =>
                       m.TenantSubscriptionId == sub.Id &&
                       (m.State == SubscriptionModuleState.Active || m.State == SubscriptionModuleState.PastDue || m.State == SubscriptionModuleState.Expired) &&
                       m.PaidThroughUtc != null && m.PaidThroughUtc <= now),
                   RenewalDue = db.TenantSubscriptionModules.Any(m =>
                       m.TenantSubscriptionId == sub.Id &&
                       m.State == SubscriptionModuleState.Active &&
                       m.PaidThroughUtc > now && m.PaidThroughUtc <= renewalHorizon),
                   UsageLast30Days = db.TenantUsageDaily
                       .Where(u => u.TenantId == t.Id && u.UsageDate >= lastStart && u.UsageDate < today)
                       .Sum(u => u.SignIns + u.BookingsCreated + u.VisitsCompleted + u.ConsultationsCompleted),
                   UsagePrevious30Days = db.TenantUsageDaily
                       .Where(u => u.TenantId == t.Id && u.UsageDate >= previousStart && u.UsageDate < lastStart)
                       .Sum(u => u.SignIns + u.BookingsCreated + u.VisitsCompleted + u.ConsultationsCompleted)
               };
    }

    public static IQueryable<TenantConsoleRow> Filter(
        IQueryable<TenantConsoleRow> rows, CoreDbContext db, TenantConsoleFilter filter, DateTimeOffset now, OwnerConsoleOptions options)
    {
        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            var status = Enum.Parse<SubscriptionStatus>(filter.Status, ignoreCase: true).ToString();
            rows = rows.Where(r => r.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(filter.Module))
        {
            var module = ModuleCatalog.Find(filter.Module)!.Name;
            rows = rows.Where(r => db.TenantSubscriptionModules.Any(m =>
                m.TenantSubscriptionId == r.SubscriptionId && m.ModuleName == module && m.State != SubscriptionModuleState.Removed));
        }

        if (!string.IsNullOrWhiteSpace(filter.Plan))
        {
            var plan = filter.Plan.Trim().ToLower();
            rows = rows.Where(r => r.PlanCode.ToLower() == plan);
        }

        if (filter.ExpiringWithinDays is { } days)
        {
            var horizon = now.AddDays(days);
            rows = rows.Where(r => db.TenantSubscriptionModules.Any(m =>
                m.TenantSubscriptionId == r.SubscriptionId &&
                m.State == SubscriptionModuleState.Active &&
                m.PaidThroughUtc > now && m.PaidThroughUtc <= horizon));
        }

        if (filter.Overdue is { } overdue)
            rows = overdue ? rows.Where(r => r.OverdueModules > 0) : rows.Where(r => r.OverdueModules == 0);

        if (filter.InactiveDays is { } inactiveDays)
        {
            var cutoff = now.AddDays(-inactiveDays);
            rows = rows.Where(r => (r.LastActivityAtUtc ?? r.CreatedAtUtc) < cutoff);
        }

        if (filter.AtRisk is { } atRisk)
        {
            var inactiveCutoff = now.AddDays(-options.AtRiskInactiveDays);
            var factor = 100 + options.AtRiskTrendPercent;
            rows = atRisk
                ? rows.Where(r => r.OverdueModules > 0 ||
                                  (r.LastActivityAtUtc ?? r.CreatedAtUtc) < inactiveCutoff ||
                                  (r.UsagePrevious30Days > 0 && r.UsageLast30Days * 100 <= r.UsagePrevious30Days * factor))
                : rows.Where(r => !(r.OverdueModules > 0 ||
                                    (r.LastActivityAtUtc ?? r.CreatedAtUtc) < inactiveCutoff ||
                                    (r.UsagePrevious30Days > 0 && r.UsageLast30Days * 100 <= r.UsagePrevious30Days * factor)));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = LikePattern(filter.Search);
            rows = rows.Where(r => EF.Functions.ILike(r.Name, pattern) ||
                                   db.TenantContacts.Any(c => c.TenantId == r.TenantId &&
                                                              (EF.Functions.ILike(c.Name, pattern) ||
                                                               EF.Functions.ILike(c.Email!, pattern) ||
                                                               EF.Functions.ILike(c.Phone!, pattern))));
        }

        return rows;
    }

    // Sort keys: name (default), createdAt, expiry, lastActivity, lastPayment; a leading '-' sorts descending.
    public static IQueryable<TenantConsoleRow> Sort(IQueryable<TenantConsoleRow> rows, string? sort)
    {
        var (key, descending) = ParseSort(sort, "name");
        IOrderedQueryable<TenantConsoleRow> ordered = key switch
        {
            "createdat" => descending ? rows.OrderByDescending(r => r.CreatedAtUtc) : rows.OrderBy(r => r.CreatedAtUtc),
            "expiry" => descending
                ? rows.OrderBy(r => r.ExpiresAtUtc == null).ThenByDescending(r => r.ExpiresAtUtc)
                : rows.OrderBy(r => r.ExpiresAtUtc == null).ThenBy(r => r.ExpiresAtUtc),
            "lastactivity" => descending
                ? rows.OrderBy(r => r.LastActivityAtUtc == null).ThenByDescending(r => r.LastActivityAtUtc)
                : rows.OrderBy(r => r.LastActivityAtUtc == null).ThenBy(r => r.LastActivityAtUtc),
            "lastpayment" => descending
                ? rows.OrderBy(r => r.LastPaymentAtUtc == null).ThenByDescending(r => r.LastPaymentAtUtc)
                : rows.OrderBy(r => r.LastPaymentAtUtc == null).ThenBy(r => r.LastPaymentAtUtc),
            _ => descending ? rows.OrderByDescending(r => r.Name) : rows.OrderBy(r => r.Name)
        };

        return ordered.ThenBy(r => r.TenantId);
    }

    public static (string Key, bool Descending) ParseSort(string? sort, string defaultKey)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return (defaultKey, false);
        var value = sort.Trim();
        var descending = value.StartsWith('-');
        return (value.TrimStart('-', '+').ToLowerInvariant(), descending);
    }

    // The same rule as the AtRisk filter, applied to a loaded row.
    public static TenantHealth Health(TenantConsoleRow row, DateTimeOffset now, OwnerConsoleOptions options)
    {
        var lastActivity = row.LastActivityAtUtc ?? row.CreatedAtUtc;
        var inactive = lastActivity < now.AddDays(-options.AtRiskInactiveDays);
        var dropping = row.UsagePrevious30Days > 0 && row.UsageLast30Days * 100 <= row.UsagePrevious30Days * (100 + options.AtRiskTrendPercent);
        decimal? trend = row.UsagePrevious30Days > 0
            ? decimal.Round((row.UsageLast30Days - row.UsagePrevious30Days) * 100m / row.UsagePrevious30Days, 1)
            : null;

        var flags = new List<string>();
        if (row.OverdueModules > 0)
            flags.Add(HealthFlags.Overdue);
        if (row.RenewalDue)
            flags.Add(HealthFlags.RenewalDue);
        if (inactive)
            flags.Add(HealthFlags.Inactive);
        if (dropping)
            flags.Add(HealthFlags.UsageDropping);

        return new TenantHealth(
            row.OverdueModules > 0 || inactive || dropping,
            flags,
            row.OverdueModules,
            row.RenewalDue,
            row.LastActivityAtUtc is { } at ? (int)Math.Floor((now - at).TotalDays) : null,
            trend,
            row.UsageLast30Days,
            row.UsagePrevious30Days);
    }

    public static string LikePattern(string search)
        => "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    public sealed class ChurnSqlRow
    {
        public DateTimeOffset MonthStart { get; init; }
        public int SubscribedAtStart { get; init; }
        public decimal MonthlyIncomeAtStart { get; init; }
        public int Churned { get; init; }
        public decimal ChurnedMonthlyIncome { get; init; }
    }

    // Churn from the current module rows (the subscription keeps no state history): a tenant's access ends when its last
    // activated module became read-only (paid-through plus the grace period, or removal); it has churned in the month of
    // that end once ChurnAfterDays have passed without renewal. Subscribed at the start of a month: first activation
    // before it and access ending on or after it. Income is each module's agreed monthly price (yearly / 12). Suspended
    // subscriptions are an owner action, not churn, and are left out.
    public static Task<List<ChurnSqlRow>> ChurnByMonthAsync(
        CoreDbContext db, IReadOnlyList<DateTimeOffset> monthStarts, DateTimeOffset now, int graceDays, int churnAfterDays, CancellationToken ct)
        => ChurnByMonthAsync(db, monthStarts, monthStarts.Select(m => m.ToUniversalTime().AddMonths(1)).ToList(), now, graceDays, churnAfterDays, ct);

    // Months with explicit ends, so the reporting engine can cut months in Reporting:TimeZone.
    public static Task<List<ChurnSqlRow>> ChurnByMonthAsync(
        CoreDbContext db, IReadOnlyList<DateTimeOffset> monthStarts, IReadOnlyList<DateTimeOffset> monthEnds, DateTimeOffset now, int graceDays, int churnAfterDays, CancellationToken ct)
    {
        var starts = monthStarts.Select(m => m.ToUniversalTime()).ToArray();
        var ends = monthEnds.Select(m => m.ToUniversalTime()).ToArray();
        var churnCutoff = now.ToUniversalTime().AddDays(-churnAfterDays);

        return db.Database.SqlQuery<ChurnSqlRow>($"""
            WITH module_ends AS (
                SELECT s."TenantId" AS tenant_id,
                       m."ActivatedAtUtc" AS activated_at,
                       CASE
                           WHEN m."State" = 'Removed' THEN COALESCE(m."RemovedAtUtc", m."UpdatedAt")
                           WHEN m."PaidThroughUtc" IS NULL AND m."IsLegacyOpenEnded" AND m."State" IN ('Active', 'PastDue') THEN 'infinity'::timestamptz
                           WHEN m."PaidThroughUtc" IS NULL THEN m."ActivatedAtUtc"
                           ELSE m."PaidThroughUtc" + {graceDays} * interval '1 day'
                       END AS access_end,
                       CASE
                           WHEN m."AgreedPrice" IS NULL THEN 0
                           WHEN m."BillingPeriod" = 'Yearly' THEN m."AgreedPrice" / 12
                           ELSE m."AgreedPrice"
                       END AS monthly
                FROM core.tenant_subscription_modules m
                JOIN core.tenant_subscriptions s ON s."Id" = m."TenantSubscriptionId"
                JOIN core.tenants t ON t."Id" = s."TenantId"
                WHERE m."ActivatedAtUtc" IS NOT NULL AND NOT s."IsSuspended" AND NOT t."IsDeleted"
            ),
            tenant_life AS (
                SELECT tenant_id, MIN(activated_at) AS started_at, MAX(access_end) AS access_end, SUM(monthly) AS monthly
                FROM module_ends
                GROUP BY tenant_id
            )
            SELECT mo.month_start AS "MonthStart",
                   (COUNT(tl.tenant_id) FILTER (WHERE tl.started_at < mo.month_start AND tl.access_end >= mo.month_start))::int AS "SubscribedAtStart",
                   COALESCE(SUM(tl.monthly) FILTER (WHERE tl.started_at < mo.month_start AND tl.access_end >= mo.month_start), 0)::numeric(18,2) AS "MonthlyIncomeAtStart",
                   (COUNT(tl.tenant_id) FILTER (WHERE tl.access_end >= mo.month_start AND tl.access_end < mo.month_end AND tl.access_end <= {churnCutoff}))::int AS "Churned",
                   COALESCE(SUM(tl.monthly) FILTER (WHERE tl.access_end >= mo.month_start AND tl.access_end < mo.month_end AND tl.access_end <= {churnCutoff}), 0)::numeric(18,2) AS "ChurnedMonthlyIncome"
            FROM unnest({starts}, {ends}) AS mo(month_start, month_end)
            LEFT JOIN tenant_life tl ON TRUE
            GROUP BY mo.month_start
            ORDER BY mo.month_start
            """).ToListAsync(ct);
    }
}
