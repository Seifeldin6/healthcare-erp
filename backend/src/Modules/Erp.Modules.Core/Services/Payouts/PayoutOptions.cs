using System.Globalization;

namespace Erp.Modules.Core.Services.Payouts;

// Bound from the "Payouts" section. Owner decisions (task 08): earnings are payable HoldDays after the consultation
// completes, the weekly run is Sunday 06:00 Cairo time, payouts below MinimumAmount stay in the balance, and a new or
// changed payout account waits AccountChangeHoldHours.
public sealed class PayoutOptions
{
    public const string SectionName = "Payouts";

    // Unset means on in Development (mock gateway) and off elsewhere until a real payout provider is registered.
    public bool? Enabled { get; set; }

    // Tests drive the weekly run themselves.
    public bool BackgroundEnabled { get; set; } = true;

    public int HoldDays { get; set; } = 3;

    public decimal MinimumAmount { get; set; } = 100m;

    public DayOfWeek WeeklyRunDay { get; set; } = DayOfWeek.Sunday;

    public string RunAtLocalTime { get; set; } = "06:00";

    public string TimeZone { get; set; } = "Africa/Cairo";

    public int AccountChangeHoldHours { get; set; } = 48;

    public int CheckIntervalMinutes { get; set; } = 15;

    // A payout still Processing after this many minutes lost its gateway call mid-way; its outcome is unknown.
    public int ProcessingTimeoutMinutes { get; set; } = 30;

    public string StatementIssuerName { get; set; } = "Healthcare ERP";

    public bool IsEnabled(bool isDevelopment) => Enabled ?? isDevelopment;

    public TimeOnly RunAt => TimeOnly.ParseExact(RunAtLocalTime, ["HH:mm", "H:mm", "HH:mm:ss"], CultureInfo.InvariantCulture);

    public TimeZoneInfo Zone => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

    // Startup check: a wrong time zone or time would otherwise fail only when the first run is due.
    public void Validate()
    {
        _ = RunAt;
        _ = Zone;
        if (HoldDays < 0 || MinimumAmount < 0 || AccountChangeHoldHours < 0 || CheckIntervalMinutes < 1 || ProcessingTimeoutMinutes < 1)
            throw new InvalidOperationException("Payouts settings must not be negative, and the check interval and processing timeout must be at least one minute.");
    }
}

// The weekly payout period: the run on WeeklyRunDay at RunAtLocalTime (local time zone) covers the local week that ended
// at midnight of the run day; its statements and payouts are keyed by that week's start.
public sealed record PayoutPeriod(DateTimeOffset WeekStartUtc, DateTimeOffset WeekEndUtc, DateTimeOffset RunAtUtc);

public static class PayoutSchedule
{
    // The latest scheduled run at or before now.
    public static PayoutPeriod Latest(DateTimeOffset now, PayoutOptions options)
    {
        var zone = options.Zone;
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var daysBack = ((int)local.DayOfWeek - (int)options.WeeklyRunDay + 7) % 7;
        var runDay = DateOnly.FromDateTime(local.DateTime).AddDays(-daysBack);
        var runAt = ToUtc(runDay.ToDateTime(options.RunAt), zone);
        if (runAt > now)
        {
            runDay = runDay.AddDays(-7);
            runAt = ToUtc(runDay.ToDateTime(options.RunAt), zone);
        }

        var weekEnd = ToUtc(runDay.ToDateTime(TimeOnly.MinValue), zone);
        var weekStart = ToUtc(runDay.AddDays(-7).ToDateTime(TimeOnly.MinValue), zone);
        return new PayoutPeriod(weekStart, weekEnd, runAt);
    }

    // The first scheduled run strictly after now (two hours of margin absorb a daylight-saving shift in between).
    public static PayoutPeriod Next(DateTimeOffset now, PayoutOptions options)
    {
        var latest = Latest(now, options);
        return Latest(latest.RunAtUtc.AddDays(7).AddHours(2), options);
    }

    private static DateTimeOffset ToUtc(DateTime local, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        // A local time skipped by a daylight-saving jump is moved forward by an hour.
        if (zone.IsInvalidTime(unspecified))
            unspecified = unspecified.AddHours(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(unspecified, zone), TimeSpan.Zero);
    }
}
