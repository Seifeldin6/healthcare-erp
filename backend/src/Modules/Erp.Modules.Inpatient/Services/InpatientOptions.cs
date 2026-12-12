namespace Erp.Modules.Inpatient.Services;

public sealed class InpatientOptions
{
    public const string SectionName = "Inpatient";

    // Local time zone of the census day, shift dates and "expected discharges today".
    public string TimeZone { get; set; } = "Africa/Cairo";

    public int AdmissionFromVisitHours { get; set; } = 24;
    public int BedReservationMinutes { get; set; } = 240;
    public int AdmissionRequestExpiryHours { get; set; } = 72;
    public int AdmissionCancelWindowHours { get; set; } = 24;
    public int ShiftAccessGraceMinutes { get; set; } = 60;

    // Medication administration record: a dose is Due from DoseEarlyMinutes before to DoseLateMinutes after its time
    // (TimeCriticalDoseLateMinutes for time-critical orders) and Overdue afterwards.
    public int DoseEarlyMinutes { get; set; } = 30;
    public int DoseLateMinutes { get; set; } = 60;
    public int TimeCriticalDoseLateMinutes { get; set; } = 30;

    // While the band does not rise, no new early warning alert opens for this long after the last one.
    public int EwsRenotifyMinutes { get; set; } = 60;

    // Clinical charts stay readable by the admission's clinicians for this long after discharge.
    public int ChartAccessDaysAfterDischarge { get; set; } = 30;

    // Days after a discharge during which a late census run still catches up stay days of that admission.
    public int CensusCatchUpDays { get; set; } = 7;
    public int CensusPollMinutes { get; set; } = 15;
    public int ExpiryPollSeconds { get; set; } = 60;
    public bool BackgroundEnabled { get; set; } = true;

    public TimeZoneInfo ResolveTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}

public static class LocalTime
{
    public static DateOnly Today(TimeZoneInfo zone, DateTimeOffset now)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);

    // The UTC instant of a local date and time in the zone.
    public static DateTimeOffset ToUtc(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }
}
