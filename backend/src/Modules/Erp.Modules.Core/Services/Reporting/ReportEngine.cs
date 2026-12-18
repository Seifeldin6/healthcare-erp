using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Exceptions;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Reporting;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.Reporting;

// The saved and exported form of a report query (also the body of run). Absolute from/to, or a relativePeriod resolved
// at run time in Reporting:TimeZone.
public sealed record ReportQueryInput
{
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public RelativePeriod? RelativePeriod { get; init; }
    public Dictionary<string, string>? Filters { get; init; }
    public List<string>? GroupBy { get; init; }
    public List<string>? Measures { get; init; }
    public ReportCompareTo? CompareTo { get; init; }
    public string? SortBy { get; init; }
    public bool? SortDescending { get; init; }
}

public sealed record ReportColumn(string Key, string Label, string Kind, string? Definition);

public sealed record ReportRow(IReadOnlyList<string?> Keys, IReadOnlyList<string?> Labels, IReadOnlyList<decimal?> Values, IReadOnlyList<decimal?>? PreviousValues);

public sealed record ReportRunResponse(
    string ReportKey,
    string Title,
    string PrivacyClass,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    string TimeZone,
    string? CompareTo,
    DateTimeOffset? CompareFromUtc,
    DateTimeOffset? CompareToUtc,
    IReadOnlyList<ReportColumn> Dimensions,
    IReadOnlyList<ReportColumn> Measures,
    IReadOnlyList<decimal?> Totals,
    IReadOnlyList<decimal?>? PreviousTotals,
    bool TotalsCoverShownGroupsOnly,
    int? MinimumGroupSize,
    int SuppressedGroups,
    string Currency,
    DateTimeOffset GeneratedAtUtc,
    PagedResult<ReportRow> Rows);

public sealed record ReportDrillDownResponse(
    string ReportKey,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    IReadOnlyList<ReportDrillDownColumn> Columns,
    PagedResult<IReadOnlyList<object?>> Rows);

public static class ReportJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string Serialize(ReportQueryInput input) => JsonSerializer.Serialize(input, Options);

    public static ReportQueryInput Deserialize(string json) => JsonSerializer.Deserialize<ReportQueryInput>(json, Options) ?? new ReportQueryInput();
}

// One entry point for every report: catalog filtered by role and enabled modules, validation, scope injection, execution
// on the module's source, small-group suppression, period comparison, sorting, paging and audit. Saved reports, exports
// and schedules all run through here, so access is re-checked on every run.
public sealed class ReportEngine
{
    private const string NullKey = "\u0000";

    private readonly IReadOnlyList<IReportSource> _sources;
    private readonly ReportingOptions _options;
    private readonly ITenantModuleAccess _modules;
    private readonly CoreDbContext _db;
    private readonly PaymentOptions _payments;

    public ReportEngine(IEnumerable<IReportSource> sources, IOptions<ReportingOptions> options, ITenantModuleAccess modules, CoreDbContext db, PaymentOptions payments)
    {
        _sources = sources.ToList();
        _options = options.Value;
        _modules = modules;
        _db = db;
        _payments = payments;
    }

    public ReportingOptions Options => _options;

    public IEnumerable<ReportDefinition> Definitions => _sources.SelectMany(s => s.Definitions);

    public async Task<IReadOnlyList<ReportDefinition>> CatalogAsync(ReportCaller caller, CancellationToken ct)
    {
        var result = new List<ReportDefinition>();
        foreach (var definition in Definitions.Where(d => d.RoleScopes.ContainsKey(caller.Role)).OrderBy(d => d.Key, StringComparer.Ordinal))
        {
            if (await ModuleAccessAsync(caller, definition, ct) != ModuleAccess.NotEnabled)
                result.Add(definition);
        }

        return result;
    }

    // Known key, a role the report allows, a tenant for tenant-scoped callers, and the report's module subscribed.
    public async Task<ReportDefinition> AuthorizeAsync(ReportCaller caller, string reportKey, CancellationToken ct)
    {
        var definition = Definitions.FirstOrDefault(d => string.Equals(d.Key, reportKey, StringComparison.Ordinal))
            ?? throw new DomainException("REPORT_NOT_FOUND", "The report does not exist.", 404);

        if (!definition.RoleScopes.TryGetValue(caller.Role, out var scope))
            throw new DomainException("FORBIDDEN", "Your role cannot run this report.", 403);

        if (scope != ReportScope.Platform && caller.TenantId is null)
            throw new DomainException("FORBIDDEN", "Tenant context is missing for this account.", 403);

        if (await ModuleAccessAsync(caller, definition, ct) == ModuleAccess.NotEnabled)
            throw new DomainException(ModuleGate.ModuleNotEnabledCode, $"The tenant has not subscribed to the {definition.Module} module.", 403);

        return definition;
    }

    public ResolvedReportQuery Resolve(ReportCaller caller, ReportDefinition definition, ReportQueryInput input, DateTimeOffset now)
    {
        var zone = _options.Zone;
        DateTimeOffset from;
        DateTimeOffset to;
        if (input.RelativePeriod is { } relative)
        {
            (from, to) = ReportPeriods.Resolve(relative, now, zone);
        }
        else
        {
            if (input.From is null || input.To is null || input.To <= input.From)
                throw RangeError(definition);
            from = input.From.Value.ToUniversalTime();
            to = input.To.Value.ToUniversalTime();
        }

        if ((to - from).TotalDays > definition.MaxRangeDays)
            throw RangeError(definition);
        (from, to) = ReportPeriods.Align(from, to, definition.Alignment, zone);

        var groupBy = input.GroupBy is null ? definition.DefaultGroupBy.ToList() : input.GroupBy.Select(g => g.Trim()).ToList();
        if (groupBy.Distinct(StringComparer.Ordinal).Count() != groupBy.Count)
            throw QueryError("groupBy lists a dimension twice.");
        if (groupBy.Count > definition.MaxDimensions)
            throw QueryError($"groupBy takes at most {definition.MaxDimensions} dimensions for this report.");
        var unknownDimension = groupBy.FirstOrDefault(g => definition.Dimensions.All(d => d.Key != g));
        if (unknownDimension is not null)
            throw QueryError($"'{unknownDimension}' is not a dimension of this report.");
        if (groupBy.Count(ReportTimeGrains.IsTimeGrain) > 1)
            throw QueryError("groupBy takes at most one time grain.");
        var missing = definition.RequiredDimensions.FirstOrDefault(r => !groupBy.Contains(r));
        if (missing is not null)
            throw QueryError($"groupBy must include '{missing}' for this report.");

        var measures = input.Measures is null || input.Measures.Count == 0 ? definition.DefaultMeasures.ToList() : input.Measures.Select(m => m.Trim()).ToList();
        if (measures.Distinct(StringComparer.Ordinal).Count() != measures.Count)
            throw QueryError("measures lists a measure twice.");
        var unknownMeasure = measures.FirstOrDefault(m => definition.Measures.All(d => d.Key != m));
        if (unknownMeasure is not null)
            throw QueryError($"'{unknownMeasure}' is not a measure of this report.");

        var filters = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, raw) in input.Filters ?? [])
        {
            var filter = definition.Filters.FirstOrDefault(f => f.Key == key)
                ?? throw QueryError($"'{key}' is not a filter of this report.");
            var value = raw?.Trim() ?? string.Empty;
            var valid = filter.Type switch
            {
                ReportFilterType.Guid => Guid.TryParse(value, out var id) && id != Guid.Empty,
                ReportFilterType.Choice => filter.Choices!.Contains(value, StringComparer.Ordinal),
                _ => value.Length is > 0 and <= 200
            };
            if (!valid)
                throw QueryError($"The value of filter '{key}' is not valid.");
            filters[key] = value;
        }

        if (input.CompareTo.HasValue)
        {
            if (!definition.SupportsComparison)
                throw QueryError("This report does not support period comparison.");
            if (groupBy.Any(ReportTimeGrains.IsTimeGrain))
                throw QueryError("compareTo cannot be combined with a time dimension; group by the other dimensions to compare periods.");
        }

        if (input.SortBy is { } sortBy && !groupBy.Contains(sortBy) && !measures.Contains(sortBy))
            throw QueryError("sortBy must be one of the grouped dimensions or selected measures.");

        var scope = definition.RoleScopes[caller.Role];
        return new ResolvedReportQuery(
            definition,
            from,
            to,
            _options.TimeZone,
            groupBy,
            measures,
            filters,
            scope == ReportScope.Platform ? null : caller.TenantId,
            scope == ReportScope.DoctorSelf ? caller.UserId : null,
            definition.PrivacyClass == ReportPrivacyClass.Research,
            definition.IsSuppressed);
    }

    public async Task<ReportRunResponse> RunAsync(
        ReportCaller caller, ResolvedReportQuery query, ReportQueryInput input, int pageNumber, int pageSize, int? maxRows, CancellationToken ct)
    {
        var definition = query.Definition;
        var source = SourceOf(definition);
        var current = await ShapeAsync(source, query, ct);

        Shaped? previous = null;
        DateTimeOffset? compareFrom = null;
        DateTimeOffset? compareTo = null;
        if (input.CompareTo is { } compare)
        {
            (compareFrom, compareTo) = ReportPeriods.Shift(query.FromUtc, query.ToUtc, compare, definition.Alignment, _options.Zone);
            previous = await ShapeAsync(source, query with { FromUtc = compareFrom.Value, ToUtc = compareTo.Value }, ct);
        }

        var kinds = query.Measures.Select(m => definition.Measures.First(d => d.Key == m).Kind).ToList();
        var previousByKey = previous?.Rows.ToDictionary(r => KeyOf(r.Keys), r => r.Values);
        var rows = current.Rows
            .Select(r => new ReportRow(
                r.Keys,
                r.Labels,
                Round(r.Values, kinds),
                previousByKey is null ? null : Round(previousByKey.GetValueOrDefault(KeyOf(r.Keys)) ?? new decimal?[kinds.Count], kinds)))
            .ToList();

        rows = Sort(rows, query, input).ToList();
        if (maxRows is { } max && rows.Count > max)
            throw new DomainException("EXPORT_TOO_LARGE", $"The report has {rows.Count} rows; at most {max} can be exported. Narrow the query.", 400);

        var page = maxRows.HasValue
            ? PagedResult<ReportRow>.Create(rows, rows.Count, 1, Math.Max(1, rows.Count))
            : PagedResult<ReportRow>.Create(rows.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList(), rows.Count, pageNumber, pageSize);

        if (definition.PrivacyClass == ReportPrivacyClass.ClinicalAggregate)
        {
            _db.AuditLogs.Add(AuditLog.Create(
                caller.UserId,
                caller.TenantId,
                definition.Module,
                "Report",
                definition.Key,
                AuditActionType.ReadClinicalAggregateReport,
                null,
                JsonSerializer.Serialize(new
                {
                    query.FromUtc,
                    query.ToUtc,
                    query.GroupBy,
                    query.Measures,
                    Scope = query.DoctorUserId.HasValue ? nameof(ReportScope.DoctorSelf) : nameof(ReportScope.Tenant),
                    GroupsShown = rows.Count,
                    current.SuppressedGroups,
                    Export = maxRows.HasValue
                }),
                null));
            await _db.SaveChangesAsync(ct);
        }

        return new ReportRunResponse(
            definition.Key,
            definition.Title,
            definition.PrivacyClass.ToString(),
            query.FromUtc,
            query.ToUtc,
            query.TimeZone,
            input.CompareTo?.ToString(),
            compareFrom,
            compareTo,
            query.GroupBy.Select(g => Column(definition.Dimensions.First(d => d.Key == g))).ToList(),
            query.Measures.Select(m => Column(definition.Measures.First(d => d.Key == m))).ToList(),
            Round(current.Totals, kinds),
            previous is null ? null : Round(previous.Totals, kinds),
            current.TotalsCoverShownGroupsOnly,
            definition.IsSuppressed ? _options.MinimumGroupSize : null,
            current.SuppressedGroups,
            _payments.Currency,
            DateTimeOffset.UtcNow,
            page);
    }

    public async Task<ReportDrillDownResponse> DrillDownAsync(ResolvedReportQuery query, IReadOnlyList<string?>? groupKeys, int pageNumber, int pageSize, CancellationToken ct)
    {
        var definition = query.Definition;
        if (!definition.SupportsDrillDown || definition.IsSuppressed)
            throw QueryError("This report has no drill-down: it shows aggregates only.");

        var keys = groupKeys ?? [];
        if (keys.Count != query.GroupBy.Count)
            throw QueryError("groupKeys must give one key (or null) per groupBy dimension, in the same order.");

        var data = await SourceOf(definition).DrillDownAsync(query, keys, pageNumber, pageSize, ct);
        return new ReportDrillDownResponse(
            definition.Key,
            query.FromUtc,
            query.ToUtc,
            data.Columns,
            PagedResult<IReadOnlyList<object?>>.Create(data.Rows, data.TotalCount, pageNumber, pageSize));
    }

    private sealed record ShapedRow(IReadOnlyList<string?> Keys, IReadOnlyList<string?> Labels, IReadOnlyList<decimal?> Values);

    private sealed record Shaped(IReadOnlyList<ShapedRow> Rows, IReadOnlyList<decimal?> Totals, int SuppressedGroups, bool TotalsCoverShownGroupsOnly);

    private async Task<Shaped> ShapeAsync(IReportSource source, ResolvedReportQuery query, CancellationToken ct)
    {
        var data = await source.RunAsync(query, _options.MaxGroups, ct);
        if (data.Truncated)
            throw QueryError($"The report has more than {_options.MaxGroups} groups. Narrow the range, filters or dimensions.");

        var measureCount = query.Measures.Count;
        var total = data.Rows.FirstOrDefault(r => r.IsTotal);
        var finest = query.GroupBy.Count == 0 ? [] : data.Rows.Where(r => r.IsFinest).ToList();

        return query.Definition.PrivacyClass switch
        {
            ReportPrivacyClass.Research => await SuppressResearchByMonthAsync(source, query, SuppressResearch(query, data, finest, total, measureCount), measureCount, ct),
            ReportPrivacyClass.ClinicalAggregate => await SuppressClinicalAggregateAsync(source, query, finest, measureCount, ct),
            _ => new Shaped(
                finest.Select(r => new ShapedRow(r.Keys, r.Labels, r.Values)).ToList(),
                total?.Values ?? new decimal?[measureCount],
                0,
                false)
        };
    }

    // Research: k distinct patients per cell, complementary suppression against the margins a coarser query would publish,
    // and the true total shown only when it is itself large enough.
    private Shaped SuppressResearch(ResolvedReportQuery query, ReportData data, List<ReportDataRow> finest, ReportDataRow? total, int measureCount)
    {
        var k = _options.MinimumGroupSize;
        var totalPatients = total?.Patients ?? 0;
        var totals = totalPatients >= k && total is not null ? total.Values : new decimal?[measureCount];

        HashSet<ReportDataRow> visible;
        if (query.GroupBy.Count == 1)
        {
            var hidden = SmallCellSuppression.OneDimension(finest.ToDictionary(r => Encode(r.Keys[0]), r => r.Patients ?? 0), totalPatients, k);
            visible = finest.Where(r => !hidden.Contains(Encode(r.Keys[0]))).ToHashSet();
        }
        else if (query.GroupBy.Count == 2)
        {
            var rowMargins = data.Rows.Where(r => r.Grouped[0] && !r.Grouped[1]).ToDictionary(r => Encode(r.Keys[0]), r => r.Patients ?? 0);
            var columnMargins = data.Rows.Where(r => !r.Grouped[0] && r.Grouped[1]).ToDictionary(r => Encode(r.Keys[1]), r => r.Patients ?? 0);
            var hidden = SmallCellSuppression.TwoDimensions(
                finest.ToDictionary(r => (Encode(r.Keys[0]), Encode(r.Keys[1])), r => r.Patients ?? 0),
                rowMargins,
                columnMargins,
                totalPatients,
                k);
            visible = finest.Where(r => !hidden.Contains((Encode(r.Keys[0]), Encode(r.Keys[1])))).ToHashSet();
        }
        else
        {
            visible = [];
        }

        return new Shaped(
            finest.Where(visible.Contains).Select(r => new ShapedRow(r.Keys, r.Labels, r.Values)).ToList(),
            totals,
            finest.Count - visible.Count,
            false);
    }

    // Research reports are month-aligned. Two ranges that differ by whole months could still be subtracted to reveal one
    // small month, so a group is shown only when every month in the range is empty or covers at least k distinct patients
    // for that group, and the total only when every month of the range is empty or at least k overall and no group was
    // hidden for a small month (otherwise the total minus the shown groups would give the hidden group's range count).
    private async Task<Shaped> SuppressResearchByMonthAsync(IReportSource source, ResolvedReportQuery query, Shaped shaped, int measureCount, CancellationToken ct)
    {
        var k = _options.MinimumGroupSize;
        var nonTime = Enumerable.Range(0, query.GroupBy.Count).Where(i => !ReportTimeGrains.IsTimeGrain(query.GroupBy[i])).ToList();
        string GroupKey(IReadOnlyList<string?> keys) => string.Join("\u001f", nonTime.Select(i => Encode(keys[i])));
        static bool Small(ReportDataRow r, int k) => r.Patients is > 0 && r.Patients < k;

        var baseGroupBy = query.GroupBy.Where(g => !ReportTimeGrains.IsTimeGrain(g)).ToList();
        var monthly = (await source.RunAsync(
            query with { GroupBy = [.. baseGroupBy, ReportTimeGrains.Month], IncludeMargins = false },
            _options.MaxGroups * 13,
            ct)).Rows.Where(r => r.IsFinest).ToList();
        var smallGroups = baseGroupBy.Count == 0 ? [] : monthly.Where(r => Small(r, k)).Select(r => GroupKey(r.Keys)).ToHashSet();

        var overallMonths = baseGroupBy.Count == 0
            ? monthly
            : (await source.RunAsync(query with { GroupBy = [ReportTimeGrains.Month], IncludeMargins = false }, _options.MaxGroups * 13, ct)).Rows.Where(r => r.IsFinest).ToList();
        var anySmallMonth = overallMonths.Any(r => Small(r, k));

        var shown = shaped.Rows.Where(r => !smallGroups.Contains(GroupKey(r.Keys))).ToList();
        var hiddenForMonths = shaped.Rows.Count - shown.Count;
        var totals = anySmallMonth || hiddenForMonths > 0 ? new decimal?[measureCount] : shaped.Totals;
        return new Shaped(shown, totals, shaped.SuppressedGroups + hiddenForMonths, shaped.TotalsCoverShownGroupsOnly);
    }

    // Clinical aggregates (month-aligned): a group is shown only when it covers at least k distinct patients and every month
    // inside the range is either empty or itself at least k for that group, so no combination of periods, comparisons or
    // totals can isolate a small month. Totals add up the shown groups only; there is no drill-down.
    private async Task<Shaped> SuppressClinicalAggregateAsync(
        IReportSource source, ResolvedReportQuery query, List<ReportDataRow> finest, int measureCount, CancellationToken ct)
    {
        var k = _options.MinimumGroupSize;
        var nonTime = Enumerable.Range(0, query.GroupBy.Count).Where(i => !ReportTimeGrains.IsTimeGrain(query.GroupBy[i])).ToList();
        string GroupKey(IReadOnlyList<string?> keys, IReadOnlyList<int> positions) => string.Join("\u001f", positions.Select(i => Encode(keys[i])));

        var monthly = query.GroupBy.Contains(ReportTimeGrains.Month)
            ? finest
            : (await source.RunAsync(
                query with { GroupBy = [.. query.GroupBy, ReportTimeGrains.Month], IncludeMargins = false },
                _options.MaxGroups * 13,
                ct)).Rows.Where(r => r.IsFinest).ToList();

        // The month query appends month after the requested dimensions, so the non-time positions are the same in both.
        var smallGroups = monthly
            .Where(r => r.Patients is > 0 && r.Patients < k)
            .Select(r => GroupKey(r.Keys, nonTime))
            .ToHashSet();

        var shown = finest.Where(r => (r.Patients ?? 0) >= k && !smallGroups.Contains(GroupKey(r.Keys, nonTime))).ToList();
        var additive = query.Measures.Select(m => query.Definition.Measures.First(d => d.Key == m).Additive).ToList();
        var totals = Enumerable.Range(0, measureCount)
            .Select(i => additive[i] ? shown.Sum(r => r.Values[i] ?? 0m) : (decimal?)null)
            .ToList();

        return new Shaped(shown.Select(r => new ShapedRow(r.Keys, r.Labels, r.Values)).ToList(), totals, finest.Count - shown.Count, true);
    }

    private static IEnumerable<ReportRow> Sort(List<ReportRow> rows, ResolvedReportQuery query, ReportQueryInput input)
    {
        var sortBy = input.SortBy;
        var descending = input.SortDescending;
        if (sortBy is null)
        {
            var timeIndex = query.GroupBy.ToList().FindIndex(ReportTimeGrains.IsTimeGrain);
            if (timeIndex >= 0 || query.Measures.Count == 0)
            {
                return rows.OrderBy(r => string.Join("\u001f", r.Keys.Select(k => k ?? string.Empty)), StringComparer.Ordinal);
            }

            sortBy = query.Measures[0];
            descending ??= true;
        }

        var dimension = query.GroupBy.ToList().IndexOf(sortBy);
        if (dimension >= 0)
        {
            Func<ReportRow, string> byDimension = r => r.Labels[dimension] ?? r.Keys[dimension] ?? string.Empty;
            return descending == true
                ? rows.OrderByDescending(byDimension, StringComparer.OrdinalIgnoreCase)
                : rows.OrderBy(byDimension, StringComparer.OrdinalIgnoreCase);
        }

        var measure = query.Measures.ToList().IndexOf(sortBy);
        Func<ReportRow, decimal> byMeasure = r => r.Values[measure] ?? decimal.MinValue;
        var ordered = descending == false ? rows.OrderBy(byMeasure) : rows.OrderByDescending(byMeasure);
        return ordered.ThenBy(r => string.Join("\u001f", r.Labels.Select(l => l ?? string.Empty)), StringComparer.OrdinalIgnoreCase);
    }

    private async Task<ModuleAccess> ModuleAccessAsync(ReportCaller caller, ReportDefinition definition, CancellationToken ct)
    {
        if (definition.Module == ModuleNames.Core || caller.TenantId is not { } tenantId)
            return ModuleAccess.Enabled;
        if (definition.RoleScopes.TryGetValue(caller.Role, out var scope) && scope == ReportScope.Platform)
            return ModuleAccess.Enabled;
        return await _modules.GetAccessAsync(tenantId, definition.Module, ct);
    }

    private IReportSource SourceOf(ReportDefinition definition)
        => _sources.First(s => s.Definitions.Any(d => d.Key == definition.Key));

    private static ReportColumn Column(ReportDimensionInfo dimension) => new(dimension.Key, dimension.Label, dimension.IsTime ? "time" : "dimension", null);

    private static ReportColumn Column(ReportMeasureInfo measure) => new(measure.Key, measure.Label, measure.Kind.ToString(), measure.Definition);

    private static IReadOnlyList<decimal?> Round(IReadOnlyList<decimal?> values, IReadOnlyList<ReportValueKind> kinds)
        => values.Select((v, i) => v is null ? null : (decimal?)decimal.Round(v.Value, kinds[i] switch
        {
            ReportValueKind.Money or ReportValueKind.Hours or ReportValueKind.Rating => 2,
            ReportValueKind.Percent or ReportValueKind.Minutes => 1,
            _ => 0
        }, MidpointRounding.AwayFromZero)).ToList();

    private static string KeyOf(IReadOnlyList<string?> keys) => string.Join("\u001f", keys.Select(Encode));

    private static string Encode(string? key) => key ?? NullKey;

    private static DomainException RangeError(ReportDefinition definition)
        => new("INVALID_DATE_RANGE",
            $"Give from and to (to after from) or a relativePeriod; the range is at most {definition.MaxRangeDays.ToString(CultureInfo.InvariantCulture)} days.",
            400);

    private static DomainException QueryError(string message) => new("REPORT_QUERY_INVALID", message, 400);
}
