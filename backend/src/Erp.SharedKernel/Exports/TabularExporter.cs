using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Erp.SharedKernel.Exports;

public enum TabularFormat
{
    Csv,
    Xlsx
}

// Cells are string, numeric, bool, DateTimeOffset or DateOnly values; null is an empty cell. Dates are written as ISO
// 8601 text (UTC) so every client and locale reads them the same way.
public sealed record TabularTable(string Name, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows);

public interface ITabularExporter
{
    Task WriteCsvAsync(TabularTable table, Stream stream, CancellationToken ct = default);

    Task WriteXlsxAsync(TabularTable table, Stream stream, CancellationToken ct = default);
}

public static class TabularFormats
{
    public static bool TryParse(string? value, out TabularFormat format)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "csv":
                format = TabularFormat.Csv;
                return true;
            case "xlsx":
                format = TabularFormat.Xlsx;
                return true;
            default:
                format = default;
                return false;
        }
    }

    public static string ContentType(TabularFormat format) => format == TabularFormat.Csv
        ? "text/csv; charset=utf-8"
        : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static string Extension(TabularFormat format) => format == TabularFormat.Csv ? "csv" : "xlsx";
}

// CSV (RFC 4180, UTF-8 with BOM so spreadsheet tools read Arabic text) and a minimal in-house XLSX writer (one sheet,
// inline strings, no formulas), so no third-party spreadsheet license is involved.
public sealed class TabularExporter : ITabularExporter
{
    private const int MaxCellTextLength = 32_767;

    public async Task WriteCsvAsync(TabularTable table, Stream stream, CancellationToken ct = default)
    {
        var builder = new StringBuilder();
        AppendCsvRow(builder, table.Columns.Cast<object?>().ToList());
        foreach (var row in table.Rows)
            AppendCsvRow(builder, row);

        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(builder.ToString()))
            .ToArray();
        await stream.WriteAsync(bytes, ct);
    }

    public async Task WriteXlsxAsync(TabularTable table, Stream stream, CancellationToken ct = default)
    {
        // ZipArchive writes synchronously, which the response stream refuses; the file is built in memory first (exports
        // are capped by the caller).
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, "[Content_Types].xml", ContentTypesXml);
            WriteEntry(zip, "_rels/.rels", RootRelsXml);
            WriteEntry(zip, "xl/_rels/workbook.xml.rels", WorkbookRelsXml);
            WriteEntry(zip, "xl/styles.xml", StylesXml);
            WriteXmlEntry(zip, "xl/workbook.xml", writer => WriteWorkbook(writer, SheetName(table.Name)));
            WriteXmlEntry(zip, "xl/worksheets/sheet1.xml", writer => WriteSheet(writer, table));
        }

        buffer.Position = 0;
        await buffer.CopyToAsync(stream, ct);
    }

    // Formula injection: a text cell that a spreadsheet would evaluate (=, +, -, @, tab or carriage return first) is
    // prefixed with an apostrophe. Numbers are written as numbers and never escaped.
    public static string EscapeCsvText(string value)
    {
        var text = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;
        return text.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + text.Replace("\"", "\"\"") + "\"" : text;
    }

    private static void AppendCsvRow(StringBuilder builder, IReadOnlyList<object?> cells)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0)
                builder.Append(',');
            builder.Append(cells[i] switch
            {
                null => string.Empty,
                string s => EscapeCsvText(s),
                bool b => b ? "true" : "false",
                DateTimeOffset d => FormatDate(d),
                DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                IFormattable f when IsNumber(cells[i]) => f.ToString(null, CultureInfo.InvariantCulture),
                var other => EscapeCsvText(Convert.ToString(other, CultureInfo.InvariantCulture) ?? string.Empty)
            });
        }

        builder.Append("\r\n");
    }

    private static void WriteSheet(XmlWriter writer, TabularTable table)
    {
        writer.WriteStartElement("worksheet", SpreadsheetNs);
        writer.WriteStartElement("sheetData", SpreadsheetNs);
        WriteRow(writer, 1, table.Columns.Cast<object?>().ToList(), header: true);
        for (var r = 0; r < table.Rows.Count; r++)
            WriteRow(writer, r + 2, table.Rows[r], header: false);
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteRow(XmlWriter writer, int rowNumber, IReadOnlyList<object?> cells, bool header)
    {
        writer.WriteStartElement("row", SpreadsheetNs);
        writer.WriteAttributeString("r", rowNumber.ToString(CultureInfo.InvariantCulture));
        for (var c = 0; c < cells.Count; c++)
        {
            var value = cells[c];
            if (value is null)
                continue;

            writer.WriteStartElement("c", SpreadsheetNs);
            writer.WriteAttributeString("r", ColumnName(c) + rowNumber.ToString(CultureInfo.InvariantCulture));
            if (header)
                writer.WriteAttributeString("s", "1");

            if (value is bool b)
            {
                writer.WriteAttributeString("t", "b");
                writer.WriteElementString("v", SpreadsheetNs, b ? "1" : "0");
            }
            else if (IsNumber(value))
            {
                writer.WriteElementString("v", SpreadsheetNs, ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture));
            }
            else
            {
                var text = value switch
                {
                    DateTimeOffset d => FormatDate(d),
                    DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
                };
                writer.WriteAttributeString("t", "inlineStr");
                writer.WriteStartElement("is", SpreadsheetNs);
                writer.WriteStartElement("t", SpreadsheetNs);
                writer.WriteAttributeString("xml", "space", null, "preserve");
                writer.WriteString(CleanText(text));
                writer.WriteEndElement();
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void WriteWorkbook(XmlWriter writer, string sheetName)
    {
        writer.WriteStartElement("workbook", SpreadsheetNs);
        writer.WriteAttributeString("xmlns", "r", null, RelationshipNs);
        writer.WriteStartElement("sheets", SpreadsheetNs);
        writer.WriteStartElement("sheet", SpreadsheetNs);
        writer.WriteAttributeString("name", sheetName);
        writer.WriteAttributeString("sheetId", "1");
        writer.WriteAttributeString("id", RelationshipNs, "rId1");
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteXmlEntry(ZipArchive zip, string name, Action<XmlWriter> write)
    {
        using var entry = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
        using var writer = XmlWriter.Create(entry, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        writer.WriteStartDocument(standalone: true);
        write(writer);
        writer.WriteEndDocument();
    }

    private static void WriteEntry(ZipArchive zip, string name, string content)
    {
        using var entry = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
        var bytes = new UTF8Encoding(false).GetBytes(content);
        entry.Write(bytes, 0, bytes.Length);
    }

    private static bool IsNumber(object? value)
        => value is byte or short or int or long or decimal or double or float or uint or ulong or ushort;

    private static string FormatDate(DateTimeOffset value)
        => value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    // XML 1.0 has no representation for most control characters; they are dropped, and text is cut to Excel's cell limit.
    private static string CleanText(string text)
    {
        var builder = new StringBuilder(Math.Min(text.Length, MaxCellTextLength));
        foreach (var ch in text)
        {
            if (builder.Length >= MaxCellTextLength)
                break;
            if (ch is '\t' or '\n' or '\r' || (ch >= 0x20 && ch != 0xFFFE && ch != 0xFFFF))
                builder.Append(ch);
        }

        return builder.ToString();
    }

    private static string SheetName(string name)
    {
        var cleaned = new string(name.Where(ch => ch is not ('[' or ']' or ':' or '*' or '?' or '/' or '\\')).ToArray()).Trim();
        if (cleaned.Length == 0)
            cleaned = "Sheet1";
        return cleaned.Length <= 31 ? cleaned : cleaned[..31];
    }

    private static string ColumnName(int index)
    {
        var name = string.Empty;
        for (var n = index + 1; n > 0; n = (n - 1) / 26)
            name = (char)('A' + (n - 1) % 26) + name;
        return name;
    }

    private const string SpreadsheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelationshipNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string ContentTypesXml =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>""";

    private const string RootRelsXml =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private const string WorkbookRelsXml =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""";

    // Style 0 is the default; style 1 (bold) is the header row.
    private const string StylesXml =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";
}
