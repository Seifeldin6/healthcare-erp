namespace Erp.Modules.Core.Services.OwnerConsole;

public sealed class OwnerConsoleOptions
{
    public const string SectionName = "Console";

    // A tenant has churned when its last module became read-only (expired or removed) and was not renewed within this.
    public int ChurnAfterDays { get; set; } = 30;

    // Synchronous exports refuse more rows than this with 400 EXPORT_TOO_LARGE.
    public int MaxExportRows { get; set; } = 10_000;

    // AtRisk: usage of the last 30 days changed by this percent or less against the 30 days before (default -30 %) ...
    public int AtRiskTrendPercent { get; set; } = -30;

    // ... or no sign-in for this many days, or an overdue module.
    public int AtRiskInactiveDays { get; set; } = 14;

    // A module whose paid period ends within this many days is flagged RenewalDue.
    public int RenewalDueDays { get; set; } = 30;

    public int UsageSnapshotIntervalMinutes { get; set; } = 60;

    // Days computed on the first snapshot run (and the furthest back a later run catches up).
    public int UsageBackfillDays { get; set; } = 60;
}
