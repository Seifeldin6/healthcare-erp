using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Erp.SharedKernel.Reporting;

// KeySql and LabelSql are row-level expressions over the spec's FROM clause; LabelSql defaults to the key.
public sealed record SqlDimension(string Key, string Label, string KeySql, string? LabelSql = null);

// AggregateSql aggregates the inner columns (SqlColumn aliases), for example COUNT(*) FILTER (WHERE status = 'NoShow').
public sealed record SqlMeasure(string Key, string Label, ReportValueKind Kind, string AggregateSql, bool Additive = true, string? Definition = null);

// PredicateSql uses {0} for the bound value, for example b."Status" = {0}.
public sealed record SqlFilter(string Key, string Label, ReportFilterType Type, string PredicateSql, IReadOnlyList<string>? Choices = null);

public sealed record SqlColumn(string Alias, string Sql);

public sealed record SqlDrillColumn(string Key, string Label, string Sql);

// A declarative report: metadata for the catalog plus the SQL fragments the executor combines. Every fragment is a
// constant written in code; values from the request (range, scope, filters, group keys) are always bound parameters.
public sealed class SqlReportSpec
{
    private ReportDefinition? _definition;

    public required string Key { get; init; }
    public required string Module { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required IReadOnlyDictionary<string, ReportScope> RoleScopes { get; init; }
    public ReportPrivacyClass PrivacyClass { get; init; } = ReportPrivacyClass.Operational;
    public required string DateBasis { get; init; }
    public int MaxRangeDays { get; init; } = 366;
    public ReportPeriodAlignment Alignment { get; init; } = ReportPeriodAlignment.None;
    public IReadOnlyList<string> TimeGrains { get; init; } = ReportTimeGrains.All;
    public required IReadOnlyList<SqlDimension> Dimensions { get; init; }
    public required IReadOnlyList<SqlMeasure> Measures { get; init; }
    public IReadOnlyList<SqlFilter> Filters { get; init; } = [];
    public IReadOnlyList<string> DefaultGroupBy { get; init; } = [];
    public IReadOnlyList<string>? DefaultMeasures { get; init; }
    public IReadOnlyList<string> RequiredDimensions { get; init; } = [];
    public int MaxDimensions { get; init; } = 3;
    public bool SupportsComparison { get; init; } = true;
    public IReadOnlyList<SqlDrillColumn> DrillDown { get; init; } = [];

    public required string FromSql { get; init; }
    public string? WhereSql { get; init; }
    public required string TimestampSql { get; init; }
    public string? TenantSql { get; init; }
    public string? DoctorSql { get; init; }
    public string? PatientSql { get; init; }
    public IReadOnlyList<SqlColumn> Columns { get; init; } = [];

    public ReportDefinition Definition => _definition ??= new ReportDefinition
    {
        Key = Key,
        Module = Module,
        Title = Title,
        Description = Description,
        RoleScopes = RoleScopes,
        PrivacyClass = PrivacyClass,
        Dimensions = Dimensions.Select(d => new ReportDimensionInfo(d.Key, d.Label, false))
            .Concat(TimeGrains.Select(g => new ReportDimensionInfo(g, TimeGrainLabel(g), true)))
            .ToList(),
        Measures = Measures.Select(m => new ReportMeasureInfo(m.Key, m.Label, m.Kind, m.Additive, m.Definition)).ToList(),
        Filters = Filters.Select(f => new ReportFilterInfo(f.Key, f.Label, f.Type, f.Choices)).ToList(),
        DefaultGroupBy = DefaultGroupBy,
        DefaultMeasures = DefaultMeasures ?? Measures.Select(m => m.Key).ToList(),
        RequiredDimensions = RequiredDimensions,
        MaxDimensions = MaxDimensions,
        MaxRangeDays = MaxRangeDays,
        Alignment = Alignment,
        SupportsComparison = SupportsComparison,
        SupportsDrillDown = DrillDown.Count > 0,
        DateBasis = DateBasis
    };

    private static string TimeGrainLabel(string grain) => grain switch
    {
        ReportTimeGrains.Hour => "Hour",
        ReportTimeGrains.Day => "Day",
        ReportTimeGrains.Week => "Week (starting Monday)",
        _ => "Month"
    };
}

// Builds and runs the grouped query of a SqlReportSpec:
//   SELECT keys, labels, GROUPING flags, aggregates FROM (row-level projection WHERE range, scope, filters) x
//   GROUP BY GROUPING SETS (finest, [margins], total)
// in one read-only transaction on the reporting connection. Time buckets are computed in the reporting time zone.
public static class SqlReportExecutor
{
    public static async Task<ReportData> RunAsync(DbContext db, SqlReportSpec spec, ResolvedReportQuery query, int maxGroups, CancellationToken ct)
    {
        var parameters = new List<NpgsqlParameter>();
        var inner = BuildInnerSelect(spec, query, parameters, includeDimensions: true);
        var dims = query.GroupBy.Count;

        var sql = new StringBuilder("SELECT ");
        var select = new List<string>();
        for (var i = 0; i < dims; i++)
        {
            select.Add($"x.k{i}");
            select.Add($"MAX(x.l{i}) AS l{i}");
            select.Add($"GROUPING(x.k{i}) AS g{i}");
        }

        foreach (var key in query.Measures)
            select.Add($"({Measure(spec, key).AggregateSql}) AS m_{key}");
        select.Add(query.IncludePatients && spec.PatientSql is not null ? "COUNT(DISTINCT x.__patient) AS __patients" : "NULL::bigint AS __patients");

        sql.Append(string.Join(", ", select));
        sql.Append(" FROM (").Append(inner).Append(") x");
        if (dims > 0)
        {
            sql.Append(" GROUP BY GROUPING SETS (");
            sql.Append(string.Join(", ", GroupingSets(dims, query.IncludeMargins).Select(set => "(" + string.Join(", ", set.Select(i => $"x.k{i}")) + ")")));
            sql.Append(") ORDER BY ");
            sql.Append(string.Join(" + ", Enumerable.Range(0, dims).Select(i => $"GROUPING(x.k{i})")));
            sql.Append(" DESC");
            // Every margin row (at most 2^dims sets of maxGroups rows each, far fewer in practice) comes before the finest rows.
            var limit = (long)maxGroups * (1 << dims) + 1;
            sql.Append(" LIMIT ").Append(limit.ToString(CultureInfo.InvariantCulture));
        }

        var rows = new List<ReportDataRow>();
        await ExecuteAsync(db, sql.ToString(), parameters, async reader =>
        {
            while (await reader.ReadAsync(ct))
            {
                var keys = new string?[dims];
                var labels = new string?[dims];
                var grouped = new bool[dims];
                for (var i = 0; i < dims; i++)
                {
                    keys[i] = reader.IsDBNull(i * 3) ? null : reader.GetString(i * 3);
                    labels[i] = reader.IsDBNull(i * 3 + 1) ? null : reader.GetString(i * 3 + 1);
                    grouped[i] = Convert.ToInt32(reader.GetValue(i * 3 + 2), CultureInfo.InvariantCulture) == 0;
                    if (!grouped[i])
                    {
                        keys[i] = null;
                        labels[i] = null;
                    }
                }

                var offset = dims * 3;
                var values = new decimal?[query.Measures.Count];
                for (var m = 0; m < values.Length; m++)
                    values[m] = reader.IsDBNull(offset + m) ? null : Convert.ToDecimal(reader.GetValue(offset + m), CultureInfo.InvariantCulture);
                var patientsOrdinal = offset + values.Length;
                int? patients = reader.IsDBNull(patientsOrdinal) ? null : Convert.ToInt32(reader.GetValue(patientsOrdinal), CultureInfo.InvariantCulture);
                rows.Add(new ReportDataRow(keys, labels, grouped, values, patients));
            }
        }, ct);

        var finest = rows.Count(r => r.IsFinest);
        if (dims == 0)
            return new ReportData(rows, false);
        return new ReportData(rows, finest > maxGroups);
    }

    public static async Task<ReportDrillDownData> DrillDownAsync(
        DbContext db, SqlReportSpec spec, ResolvedReportQuery query, IReadOnlyList<string?> groupKeys, int pageNumber, int pageSize, CancellationToken ct)
    {
        var parameters = new List<NpgsqlParameter>();
        var where = BuildWhere(spec, query, parameters);
        for (var i = 0; i < query.GroupBy.Count; i++)
        {
            var expression = KeyExpression(spec, query.GroupBy[i], parameters, query.TimeZone);
            if (groupKeys[i] is null)
            {
                where.Add($"({expression}) IS NULL");
            }
            else
            {
                var name = Add(parameters, $"gk{i}", NpgsqlDbType.Text, groupKeys[i]!);
                where.Add($"({expression}) = {name}");
            }
        }

        var from = $" FROM {spec.FromSql} WHERE {string.Join(" AND ", where)}";
        var countSql = "SELECT COUNT(*)" + from;
        var skip = (long)(pageNumber - 1) * pageSize;
        var pageSql = "SELECT " + string.Join(", ", spec.DrillDown.Select((c, i) => $"({c.Sql}) AS c{i}")) + from +
                      $" ORDER BY ({spec.TimestampSql}) DESC LIMIT {pageSize.ToString(CultureInfo.InvariantCulture)} OFFSET {skip.ToString(CultureInfo.InvariantCulture)}";

        var total = 0;
        var rows = new List<IReadOnlyList<object?>>();
        await ExecuteAsync(db, countSql, parameters, async reader =>
        {
            if (await reader.ReadAsync(ct))
                total = Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture);
        }, ct, pageSql, async reader =>
        {
            while (await reader.ReadAsync(ct))
            {
                var row = new object?[spec.DrillDown.Count];
                for (var c = 0; c < row.Length; c++)
                    row[c] = reader.IsDBNull(c) ? null : Normalize(reader.GetValue(c));
                rows.Add(row);
            }
        });

        return new ReportDrillDownData(spec.DrillDown.Select(c => new ReportDrillDownColumn(c.Key, c.Label)).ToList(), rows, total);
    }

    private static object Normalize(object value) => value switch
    {
        DateTime d => new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)),
        _ => value
    };

    private static string BuildInnerSelect(SqlReportSpec spec, ResolvedReportQuery query, List<NpgsqlParameter> parameters, bool includeDimensions)
    {
        var select = new List<string>();
        if (includeDimensions)
        {
            for (var i = 0; i < query.GroupBy.Count; i++)
            {
                var key = query.GroupBy[i];
                var keyExpression = KeyExpression(spec, key, parameters, query.TimeZone);
                var labelExpression = ReportTimeGrains.IsTimeGrain(key)
                    ? keyExpression
                    : $"({Dimension(spec, key).LabelSql ?? Dimension(spec, key).KeySql})::text";
                select.Add($"({keyExpression}) AS k{i}");
                select.Add($"({labelExpression}) AS l{i}");
            }
        }

        foreach (var column in spec.Columns)
            select.Add($"({column.Sql}) AS {column.Alias}");
        if (query.IncludePatients && spec.PatientSql is not null)
            select.Add($"({spec.PatientSql}) AS __patient");
        if (select.Count == 0)
            select.Add("1 AS __one");

        return "SELECT " + string.Join(", ", select) + " FROM " + spec.FromSql + " WHERE " + string.Join(" AND ", BuildWhere(spec, query, parameters));
    }

    private static List<string> BuildWhere(SqlReportSpec spec, ResolvedReportQuery query, List<NpgsqlParameter> parameters)
    {
        var from = Add(parameters, "from", NpgsqlDbType.TimestampTz, query.FromUtc.ToUniversalTime());
        var to = Add(parameters, "to", NpgsqlDbType.TimestampTz, query.ToUtc.ToUniversalTime());
        var where = new List<string> { $"({spec.TimestampSql}) >= {from}", $"({spec.TimestampSql}) < {to}" };
        if (!string.IsNullOrWhiteSpace(spec.WhereSql))
            where.Add($"({spec.WhereSql})");

        if (query.TenantId is { } tenantId)
        {
            if (spec.TenantSql is null)
                throw new InvalidOperationException($"Report '{spec.Key}' has no tenant column and cannot run in a tenant scope.");
            where.Add($"({spec.TenantSql}) = {Add(parameters, "tenant", NpgsqlDbType.Uuid, tenantId)}");
        }

        if (query.DoctorUserId is { } doctorId)
        {
            if (spec.DoctorSql is null)
                throw new InvalidOperationException($"Report '{spec.Key}' has no doctor column and cannot run in a doctor scope.");
            where.Add($"({spec.DoctorSql}) = {Add(parameters, "doctor", NpgsqlDbType.Uuid, doctorId)}");
        }

        var index = 0;
        foreach (var (key, value) in query.Filters.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            var filter = spec.Filters.Single(f => f.Key == key);
            var name = filter.Type == ReportFilterType.Guid
                ? Add(parameters, $"f{index}", NpgsqlDbType.Uuid, Guid.Parse(value))
                : Add(parameters, $"f{index}", NpgsqlDbType.Text, value);
            where.Add("(" + filter.PredicateSql.Replace("{0}", name, StringComparison.Ordinal) + ")");
            index++;
        }

        return where;
    }

    private static string KeyExpression(SqlReportSpec spec, string key, List<NpgsqlParameter> parameters, string timeZone)
    {
        if (!ReportTimeGrains.IsTimeGrain(key))
            return $"({Dimension(spec, key).KeySql})::text";

        var tz = parameters.Any(p => p.ParameterName == "tz") ? "@tz" : Add(parameters, "tz", NpgsqlDbType.Text, timeZone);
        var format = key switch
        {
            ReportTimeGrains.Hour => "YYYY-MM-DD\"T\"HH24:00",
            ReportTimeGrains.Month => "YYYY-MM",
            _ => "YYYY-MM-DD"
        };
        return $"to_char(date_trunc('{key}', ({spec.TimestampSql}) AT TIME ZONE {tz}), '{format}')";
    }

    private static string Add(List<NpgsqlParameter> parameters, string name, NpgsqlDbType type, object value)
    {
        parameters.Add(new NpgsqlParameter(name, type) { Value = value });
        return "@" + name;
    }

    private static IEnumerable<int[]> GroupingSets(int dims, bool margins)
    {
        if (!margins)
        {
            yield return Enumerable.Range(0, dims).ToArray();
            yield return [];
            yield break;
        }

        for (var mask = (1 << dims) - 1; mask >= 0; mask--)
            yield return Enumerable.Range(0, dims).Where(i => (mask & (1 << i)) != 0).ToArray();
    }

    private static SqlDimension Dimension(SqlReportSpec spec, string key)
        => spec.Dimensions.FirstOrDefault(d => d.Key == key) ?? throw new InvalidOperationException($"Unknown dimension '{key}' for report '{spec.Key}'.");

    private static SqlMeasure Measure(SqlReportSpec spec, string key)
        => spec.Measures.FirstOrDefault(m => m.Key == key) ?? throw new InvalidOperationException($"Unknown measure '{key}' for report '{spec.Key}'.");

    private static async Task ExecuteAsync(
        DbContext db,
        string sql,
        List<NpgsqlParameter> parameters,
        Func<DbDataReader, Task> read,
        CancellationToken ct,
        string? secondSql = null,
        Func<DbDataReader, Task>? secondRead = null)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
            await connection.OpenAsync(ct);

        try
        {
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            await using (var readOnly = connection.CreateCommand())
            {
                readOnly.Transaction = transaction;
                readOnly.CommandText = "SET TRANSACTION READ ONLY";
                await readOnly.ExecuteNonQueryAsync(ct);
            }

            await RunCommandAsync(connection, transaction, db, sql, parameters, read, ct);
            if (secondSql is not null && secondRead is not null)
                await RunCommandAsync(connection, transaction, db, secondSql, parameters, secondRead, ct);

            await transaction.CommitAsync(ct);
        }
        finally
        {
            if (opened)
                await connection.CloseAsync();
        }
    }

    private static async Task RunCommandAsync(
        DbConnection connection, DbTransaction transaction, DbContext db, string sql, List<NpgsqlParameter> parameters, Func<DbDataReader, Task> read, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        if (db.Database.GetCommandTimeout() is { } timeout)
            command.CommandTimeout = timeout;
        foreach (var parameter in parameters)
            command.Parameters.Add(parameter.Clone());
        await using var reader = await command.ExecuteReaderAsync(ct);
        await read(reader);
    }
}
