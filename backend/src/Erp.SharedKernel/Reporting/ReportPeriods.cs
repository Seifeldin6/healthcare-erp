namespace Erp.SharedKernel.Reporting;

// Local calendar arithmetic in the reporting time zone. Every result is a UTC instant at a local midnight.
public static class ReportPeriods
{
    public static (DateTimeOffset From, DateTimeOffset To) Resolve(RelativePeriod period, DateTimeOffset now, TimeZoneInfo zone)
    {
        var today = LocalDate(now, zone);
        var (from, to) = period switch
        {
            RelativePeriod.Today => (today, today.AddDays(1)),
            RelativePeriod.Yesterday => (today.AddDays(-1), today),
            RelativePeriod.Last7Days => (today.AddDays(-6), today.AddDays(1)),
            RelativePeriod.Last30Days => (today.AddDays(-29), today.AddDays(1)),
            RelativePeriod.ThisWeek => (WeekStart(today), WeekStart(today).AddDays(7)),
            RelativePeriod.LastWeek => (WeekStart(today).AddDays(-7), WeekStart(today)),
            RelativePeriod.ThisMonth => (MonthStart(today), MonthStart(today).AddMonths(1)),
            RelativePeriod.LastMonth => (MonthStart(today).AddMonths(-1), MonthStart(today)),
            _ => (new DateOnly(today.Year, 1, 1), new DateOnly(today.Year + 1, 1, 1))
        };
        return (StartOfDay(from, zone), StartOfDay(to, zone));
    }

    // Widens [from, to) to whole local days or calendar months.
    public static (DateTimeOffset From, DateTimeOffset To) Align(DateTimeOffset from, DateTimeOffset to, ReportPeriodAlignment alignment, TimeZoneInfo zone)
    {
        if (alignment == ReportPeriodAlignment.None)
            return (from.ToUniversalTime(), to.ToUniversalTime());

        var fromDate = LocalDate(from, zone);
        var toDate = LocalDate(to, zone);
        if (StartOfDay(toDate, zone) < to.ToUniversalTime())
            toDate = toDate.AddDays(1);

        if (alignment == ReportPeriodAlignment.Month)
        {
            fromDate = MonthStart(fromDate);
            if (toDate.Day != 1)
                toDate = MonthStart(toDate).AddMonths(1);
        }

        return (StartOfDay(fromDate, zone), StartOfDay(toDate, zone));
    }

    // The comparison range: the same length right before, or the same local dates one year earlier. Month-aligned ranges
    // move by whole months so the comparison is again whole months.
    public static (DateTimeOffset From, DateTimeOffset To) Shift(
        DateTimeOffset from, DateTimeOffset to, ReportCompareTo compareTo, ReportPeriodAlignment alignment, TimeZoneInfo zone)
    {
        if (compareTo == ReportCompareTo.SamePeriodLastYear)
            return (ShiftLocal(from, zone, d => d.AddYears(-1)), ShiftLocal(to, zone, d => d.AddYears(-1)));

        if (alignment == ReportPeriodAlignment.Month)
        {
            var fromDate = LocalDate(from, zone);
            var toDate = LocalDate(to, zone);
            var months = (toDate.Year - fromDate.Year) * 12 + toDate.Month - fromDate.Month;
            return (StartOfDay(fromDate.AddMonths(-months), zone), StartOfDay(fromDate, zone));
        }

        if (alignment == ReportPeriodAlignment.Day)
        {
            var fromDate = LocalDate(from, zone);
            var days = LocalDate(to, zone).DayNumber - fromDate.DayNumber;
            return (StartOfDay(fromDate.AddDays(-days), zone), StartOfDay(fromDate, zone));
        }

        var span = to - from;
        return (from - span, from);
    }

    public static DateOnly LocalDate(DateTimeOffset instant, TimeZoneInfo zone)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);

    public static DateTimeOffset StartOfDay(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        // A midnight skipped by a daylight-saving jump starts the day an hour later.
        if (zone.IsInvalidTime(local))
            local = local.AddHours(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }

    public static DateTimeOffset AtLocalTime(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
            local = local.AddHours(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }

    private static DateTimeOffset ShiftLocal(DateTimeOffset instant, TimeZoneInfo zone, Func<DateTime, DateTime> shift)
    {
        var local = DateTime.SpecifyKind(shift(TimeZoneInfo.ConvertTime(instant, zone).DateTime), DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
            local = local.AddHours(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }

    private static DateOnly WeekStart(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private static DateOnly MonthStart(DateOnly date) => new(date.Year, date.Month, 1);
}
