using System.Globalization;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Exceptions;
using Erp.SharedKernel.Exports;
using Erp.SharedKernel.Printing;
using Erp.SharedKernel.Reporting;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.Reporting;

public sealed record RenderedReport(byte[] Bytes, string ContentType, string Extension);

// CSV and XLSX through the shared ITabularExporter (formula-injection safe), PDF through the dependency-free Latin-1
// writer: Arabic labels print as '?' in the server PDF until the self-hosted HTML-to-PDF provider exists (owner decision).
public sealed class ReportFileRenderer
{
    private readonly ITabularExporter _exporter;
    private readonly ReportingOptions _options;

    public ReportFileRenderer(ITabularExporter exporter, IOptions<ReportingOptions> options)
    {
        _exporter = exporter;
        _options = options.Value;
    }

    public async Task<RenderedReport> RenderAsync(ReportRunResponse report, ReportFormat format, string organizationName, string documentNumber, CancellationToken ct)
    {
        if (format == ReportFormat.Pdf)
            return new RenderedReport(SimplePdfWriter.Render(BuildDocument(report, organizationName, documentNumber)), SimplePdfWriter.ContentType, "pdf");

        var table = BuildTable(report);
        using var buffer = new MemoryStream();
        var tabular = format == ReportFormat.Xlsx ? TabularFormat.Xlsx : TabularFormat.Csv;
        if (tabular == TabularFormat.Xlsx)
            await _exporter.WriteXlsxAsync(table, buffer, ct);
        else
            await _exporter.WriteCsvAsync(table, buffer, ct);
        return new RenderedReport(buffer.ToArray(), TabularFormats.ContentType(tabular), TabularFormats.Extension(tabular));
    }

    public static TabularTable BuildTable(ReportRunResponse report)
    {
        var compare = report.PreviousTotals is not null;
        var columns = report.Dimensions.Select(d => d.Label)
            .Concat(report.Measures.Select(m => m.Label))
            .Concat(compare ? report.Measures.Select(m => $"{m.Label} (previous period)") : [])
            .ToList();

        var rows = new List<IReadOnlyList<object?>>();
        foreach (var row in report.Rows.Items)
        {
            var cells = new List<object?>();
            cells.AddRange(row.Labels.Select((label, i) => (object?)(label ?? row.Keys[i])));
            cells.AddRange(row.Values.Cast<object?>());
            if (compare)
                cells.AddRange((row.PreviousValues ?? []).Cast<object?>());
            rows.Add(cells);
        }

        var total = new List<object?>();
        total.AddRange(report.Dimensions.Select((_, i) => (object?)(i == 0 ? "Total" : null)));
        total.AddRange(report.Totals.Cast<object?>());
        if (compare)
            total.AddRange(report.PreviousTotals!.Cast<object?>());
        if (report.Dimensions.Count == 0)
            total.Insert(0, "Total");
        rows.Add(total);

        return new TabularTable(report.Title, report.Dimensions.Count == 0 ? ["", .. columns] : columns, rows);
    }

    private PrintableDocument BuildDocument(ReportRunResponse report, string organizationName, string documentNumber)
    {
        if (report.Rows.Items.Count > _options.MaxPdfRows)
            throw new DomainException("EXPORT_TOO_LARGE", $"A PDF export holds at most {_options.MaxPdfRows} rows; use CSV or Excel.", 400);

        var query = new List<PrintField>
        {
            new("Period", $"{Format(report.FromUtc)} to {Format(report.ToUtc)} (UTC; days cut in {report.TimeZone})"),
            new("Grouped by", report.Dimensions.Count == 0 ? "-" : string.Join(", ", report.Dimensions.Select(d => d.Label))),
            new("Currency", report.Currency)
        };
        if (report.CompareTo is not null)
            query.Add(new PrintField("Compared with", $"{report.CompareTo}: {Format(report.CompareFromUtc!.Value)} to {Format(report.CompareToUtc!.Value)}"));

        var totals = report.Measures.Select((m, i) => new PrintField(m.Label, Value(report.Totals[i], report.PreviousTotals?[i]))).ToList();
        var rows = report.Rows.Items
            .Select(r => new PrintField(
                r.Labels.Count == 0 ? "-" : string.Join(" / ", r.Labels.Select((l, i) => l ?? r.Keys[i] ?? "(none)")),
                string.Join("; ", report.Measures.Select((m, i) => $"{m.Label}: {Value(r.Values[i], r.PreviousValues?[i])}"))))
            .ToList();

        var sections = new List<PrintSection>
        {
            new("Query", query),
            new(report.TotalsCoverShownGroupsOnly ? "Totals (shown groups only)" : "Totals", totals),
            new("Rows", rows)
        };

        var footer = report.MinimumGroupSize is { } k
            ? $"Groups covering fewer than {k} distinct patients are hidden ({report.SuppressedGroups} hidden). Generated {Format(report.GeneratedAtUtc)} UTC."
            : $"Generated {Format(report.GeneratedAtUtc)} UTC.";

        return PrintableDocumentBuilder.Create(
            "REPORT", documentNumber, report.Title, report.GeneratedAtUtc, organizationName, null, null, sections, footer,
            PrintableDocumentBuilder.DefaultThermalColumns);
    }

    private static string Value(decimal? value, decimal? previous)
    {
        var text = value?.ToString(CultureInfo.InvariantCulture) ?? "-";
        return previous is null ? text : $"{text} (previous {previous.Value.ToString(CultureInfo.InvariantCulture)})";
    }

    private static string Format(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
