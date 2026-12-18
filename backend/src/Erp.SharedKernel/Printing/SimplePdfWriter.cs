using System.Globalization;
using System.Text;

namespace Erp.SharedKernel.Printing;

// Renders a PrintableDocument as a text-only A4 PDF using the built-in Helvetica fonts, so no font files, native
// libraries or paid licenses are needed. Only Latin-1 text is drawn (other characters print as '?'): documents in other
// scripts, such as Arabic, are rendered by the client from the structured JSON.
public static class SimplePdfWriter
{
    private const int PageWidth = 595;
    private const int PageHeight = 842;
    private const int Margin = 50;
    private const int LineHeight = 14;
    private const int WrapColumns = 88;

    public const string ContentType = "application/pdf";

    public static byte[] Render(PrintableDocument document)
    {
        var lines = BuildLines(document);
        var linesPerPage = (PageHeight - 2 * Margin) / LineHeight;
        var pages = lines.Chunk(linesPerPage).ToList();
        if (pages.Count == 0)
            pages.Add([]);

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            string.Empty,
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"
        };

        var pageRefs = new List<string>();
        foreach (var page in pages)
        {
            var content = new StringBuilder();
            var y = PageHeight - Margin;
            foreach (var line in page)
            {
                content.Append(CultureInfo.InvariantCulture, $"BT /{(line.Bold ? "F2" : "F1")} {line.Size} Tf {Margin} {y} Td ({Escape(line.Text)}) Tj ET\n");
                y -= LineHeight;
            }

            var streamObjectNumber = objects.Count + 2;
            var pageObjectNumber = objects.Count + 1;
            pageRefs.Add($"{pageObjectNumber} 0 R");
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth} {PageHeight}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {streamObjectNumber} 0 R >>");
            objects.Add($"<< /Length {content.Length} >>\nstream\n{content}endstream");
        }

        objects[1] = $"<< /Type /Pages /Kids [{string.Join(' ', pageRefs)}] /Count {pageRefs.Count} >>";

        var output = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Length);
            output.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xrefOffset = output.Length;
        output.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            output.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        output.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");

        return Encoding.Latin1.GetBytes(output.ToString());
    }

    private sealed record PdfLine(string Text, bool Bold, int Size);

    private static List<PdfLine> BuildLines(PrintableDocument document)
    {
        var lines = new List<PdfLine> { new(document.OrganizationName, true, 14) };
        if (!string.IsNullOrWhiteSpace(document.OrganizationAddress))
            lines.Add(new PdfLine(document.OrganizationAddress, false, 10));
        if (!string.IsNullOrWhiteSpace(document.OrganizationPhone))
            lines.Add(new PdfLine(document.OrganizationPhone, false, 10));
        if (!string.IsNullOrWhiteSpace(document.Letterhead?.TaxRegistrationNumber))
            lines.Add(new PdfLine($"Tax reg. no: {document.Letterhead.TaxRegistrationNumber}", false, 9));
        if (!string.IsNullOrWhiteSpace(document.Letterhead?.CommercialRegistrationNumber))
            lines.Add(new PdfLine($"Commercial reg. no: {document.Letterhead.CommercialRegistrationNumber}", false, 9));

        lines.Add(new PdfLine(string.Empty, false, 10));
        lines.Add(new PdfLine(document.Title, true, 14));
        lines.Add(new PdfLine($"No: {document.DocumentNumber}", false, 10));
        lines.Add(new PdfLine($"Issued: {document.IssuedAtUtc.UtcDateTime:yyyy-MM-dd HH:mm} UTC", false, 10));

        foreach (var section in document.Sections)
        {
            lines.Add(new PdfLine(string.Empty, false, 10));
            if (!string.IsNullOrWhiteSpace(section.Heading))
                lines.Add(new PdfLine(section.Heading, true, 12));

            foreach (var field in section.Fields)
            {
                var wrapped = PrintableDocumentBuilder.Wrap($"{field.Label}: {field.Value}", WrapColumns).ToList();
                lines.AddRange(wrapped.Select(l => new PdfLine(l, false, 10)));
            }
        }

        if (!string.IsNullOrWhiteSpace(document.FooterText))
        {
            lines.Add(new PdfLine(string.Empty, false, 10));
            lines.AddRange(PrintableDocumentBuilder.Wrap(document.FooterText, WrapColumns).Select(l => new PdfLine(l, false, 9)));
        }

        return lines;
    }

    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is '\\' or '(' or ')')
                builder.Append('\\').Append(c);
            else if (c is >= ' ' and <= '~' or >= ' ' and <= 'ÿ')
                builder.Append(c);
            else
                builder.Append('?');
        }

        return builder.ToString();
    }
}
