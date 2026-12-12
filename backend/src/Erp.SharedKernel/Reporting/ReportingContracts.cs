namespace Erp.SharedKernel.Reporting;

// Who may run a report and on which data: the caller's tenant, the calling doctor's own rows, or the whole platform.
public enum ReportScope
{
    Tenant,
    DoctorSelf,
    Platform
}

// Research and ClinicalAggregate reports cover patients: groups smaller than Reporting:MinimumGroupSize distinct patients
// are suppressed, with complementary suppression so a hidden group cannot be derived from what is shown.
public enum ReportPrivacyClass
{
    Operational,
    Financial,
    ClinicalAggregate,
    Research
}

public enum ReportCompareTo
{
    PreviousPeriod,
    SamePeriodLastYear
}

// How the requested range is widened before running: Day and Month snap to whole local days or calendar months in
// Reporting:TimeZone, so two overlapping ranges can never differ by a few seconds.
public enum ReportPeriodAlignment
{
    None,
    Day,
    Month
}

public enum ReportValueKind
{
    Count,
    Money,
    Percent,
    Minutes,
    Hours,
    Bytes,

    // An average of 1-to-5 ratings, shown with two decimals.
    Rating
}

public enum ReportFilterType
{
    Guid,
    Text,
    Choice
}

// Relative ranges are resolved at run time in Reporting:TimeZone, so saved and scheduled reports roll forward. Weeks start
// on Monday (ISO).
public enum RelativePeriod
{
    Today,
    Yesterday,
    Last7Days,
    Last30Days,
    ThisWeek,
    LastWeek,
    ThisMonth,
    LastMonth,
    ThisYear
}

public static class ReportTimeGrains
{
    public const string Hour = "hour";
    public const string Day = "day";
    public const string Week = "week";
    public const string Month = "month";

    public static readonly IReadOnlyList<string> All = [Hour, Day, Week, Month];

    public static bool IsTimeGrain(string key) => All.Contains(key, StringComparer.Ordinal);
}

public sealed record ReportDimensionInfo(string Key, string Label, bool IsTime);

// Additive measures can be summed across groups (counts, money); the others (distinct patients, rates, averages) cannot.
public sealed record ReportMeasureInfo(string Key, string Label, ReportValueKind Kind, bool Additive, string? Definition);

public sealed record ReportFilterInfo(string Key, string Label, ReportFilterType Type, IReadOnlyList<string>? Choices);

public sealed record ReportDefinition
{
    public required string Key { get; init; }
    public required string Module { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required IReadOnlyDictionary<string, ReportScope> RoleScopes { get; init; }
    public required ReportPrivacyClass PrivacyClass { get; init; }
    public required IReadOnlyList<ReportDimensionInfo> Dimensions { get; init; }
    public required IReadOnlyList<ReportMeasureInfo> Measures { get; init; }
    public required IReadOnlyList<ReportFilterInfo> Filters { get; init; }
    public required IReadOnlyList<string> DefaultGroupBy { get; init; }
    public required IReadOnlyList<string> DefaultMeasures { get; init; }
    public required IReadOnlyList<string> RequiredDimensions { get; init; }
    public required int MaxDimensions { get; init; }
    public required int MaxRangeDays { get; init; }
    public required ReportPeriodAlignment Alignment { get; init; }
    public required bool SupportsComparison { get; init; }
    public required bool SupportsDrillDown { get; init; }
    public required string DateBasis { get; init; }

    public bool IsSuppressed => PrivacyClass is ReportPrivacyClass.Research or ReportPrivacyClass.ClinicalAggregate;
}

public sealed record ReportCaller(Guid UserId, string Role, Guid? TenantId);

// A validated query with the scope injected by the engine: sources never decide scope themselves. TenantId null means
// every tenant (platform scope); DoctorUserId limits rows to that doctor.
public sealed record ResolvedReportQuery(
    ReportDefinition Definition,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    string TimeZone,
    IReadOnlyList<string> GroupBy,
    IReadOnlyList<string> Measures,
    IReadOnlyDictionary<string, string> Filters,
    Guid? TenantId,
    Guid? DoctorUserId,
    bool IncludeMargins,
    bool IncludePatients);

// One aggregated row. Grouped[i] is false when the row is a margin over GroupBy[i] (all false: the grand total).
public sealed record ReportDataRow(
    IReadOnlyList<string?> Keys,
    IReadOnlyList<string?> Labels,
    IReadOnlyList<bool> Grouped,
    IReadOnlyList<decimal?> Values,
    int? Patients)
{
    public bool IsTotal => Grouped.All(g => !g);

    public bool IsFinest => Grouped.All(g => g);
}

// Truncated: more finest groups exist than the engine asked for.
public sealed record ReportData(IReadOnlyList<ReportDataRow> Rows, bool Truncated);

public sealed record ReportDrillDownColumn(string Key, string Label);

public sealed record ReportDrillDownData(IReadOnlyList<ReportDrillDownColumn> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, int TotalCount);

// Implemented by each module on its own DbContext (created through IReportingDbContextFactory). A source never reads
// another module's tables; it aggregates in SQL and returns grouped rows only.
public interface IReportSource
{
    IReadOnlyList<ReportDefinition> Definitions { get; }

    Task<ReportData> RunAsync(ResolvedReportQuery query, int maxGroups, CancellationToken ct);

    Task<ReportDrillDownData> DrillDownAsync(
        ResolvedReportQuery query,
        IReadOnlyList<string?> groupKeys,
        int pageNumber,
        int pageSize,
        CancellationToken ct);
}

public sealed class ReportingOptions
{
    public const string SectionName = "Reporting";

    public string TimeZone { get; set; } = "Africa/Cairo";
    public int CommandTimeoutSeconds { get; set; } = 60;
    public int MinimumGroupSize { get; set; } = 5;
    public int MaxGroups { get; set; } = 5000;
    public int MaxExportRows { get; set; } = 50000;
    public int MaxPdfRows { get; set; } = 2000;
    public int ExportRetentionDays { get; set; } = 7;
    public int DownloadLinkMinutes { get; set; } = 5;
    public bool BackgroundEnabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 10;
    public int ExportLeaseMinutes { get; set; } = 10;
    public int MaxExportAttempts { get; set; } = 3;
    public int ExportsPerPass { get; set; } = 5;
    public int SchedulesPerPass { get; set; } = 20;

    public TimeZoneInfo Zone => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
}
