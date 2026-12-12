namespace Erp.Modules.Core.Services.Billing;

// The platform default of a tenant's API request rate (RateLimiting:TenantRequestsPerMinute); a plan may override it.
public sealed class ApiRateLimitOptions
{
    public const string SectionName = "RateLimiting";

    public int TenantRequestsPerMinute { get; set; } = 3000;
}

public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    // Owner decision (task 08): new activity stays allowed for this many days after a module's paid period ends.
    public int GraceDays { get; set; } = 7;

    // Renewal reminders before PaidThroughUtc, each sent once per paid period; empty means 30, 7 and 1 days.
    public int[] ReminderDays { get; set; } = [];

    public int LifecycleIntervalMinutes { get; set; } = 60;

    public int AccessCacheSeconds { get; set; } = 60;

    public IReadOnlyList<int> EffectiveReminderDays()
        => (ReminderDays.Length == 0 ? [30, 7, 1] : ReminderDays).Where(d => d > 0).Distinct().OrderByDescending(d => d).ToList();
}
