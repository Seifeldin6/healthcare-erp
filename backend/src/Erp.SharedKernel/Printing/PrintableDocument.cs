namespace Erp.SharedKernel.Printing;

public sealed record PrintField(string Label, string Value);

public sealed record PrintSection(string? Heading, IReadOnlyList<PrintField> Fields);

// One monospaced line of a thermal printout. Align is "left", "center" or "right".
public sealed record ThermalLine(string Text, string Align, bool Bold);

// A printable document as structured data: clients render it themselves (any layout, any language, thermal or A4), or
// download the same content as a server-rendered PDF. ThermalLines is the ready-to-print receipt layout for
// ThermalColumns characters per line (80 mm paper is usually 48, 58 mm paper 32).
public sealed record PrintableDocument(
    string DocumentType,
    string DocumentNumber,
    string Title,
    DateTimeOffset IssuedAtUtc,
    string OrganizationName,
    string? OrganizationAddress,
    string? OrganizationPhone,
    IReadOnlyList<PrintSection> Sections,
    string? FooterText,
    int ThermalColumns,
    IReadOnlyList<ThermalLine> ThermalLines,
    PrintLetterhead? Letterhead = null);

// The tenant's letterhead details beyond name, address and phone. The logo link is short-lived and is not part of the
// server PDF (text only until the HTML-to-PDF renderer exists).
public sealed record PrintLetterhead(
    string? LegalName,
    string? Email,
    string? TaxRegistrationNumber,
    string? CommercialRegistrationNumber,
    Guid? LogoFileId,
    string? LogoUrl,
    DateTimeOffset? LogoUrlExpiresAtUtc);

public static class PrintableDocumentBuilder
{
    public const int DefaultThermalColumns = 48;
    public const int MinThermalColumns = 24;
    public const int MaxThermalColumns = 64;

    public static int ClampColumns(int? requested)
        => Math.Clamp(requested ?? DefaultThermalColumns, MinThermalColumns, MaxThermalColumns);

    public static PrintableDocument Create(
        string documentType,
        string documentNumber,
        string title,
        DateTimeOffset issuedAtUtc,
        string organizationName,
        string? organizationAddress,
        string? organizationPhone,
        IReadOnlyList<PrintSection> sections,
        string? footerText,
        int thermalColumns,
        PrintLetterhead? letterhead = null)
    {
        var lines = new List<ThermalLine>();
        var separator = new string('-', thermalColumns);

        foreach (var line in Wrap(organizationName, thermalColumns))
            lines.Add(new ThermalLine(line, "center", true));
        if (!string.IsNullOrWhiteSpace(letterhead?.LegalName) && letterhead.LegalName != organizationName)
            lines.AddRange(Wrap(letterhead.LegalName, thermalColumns).Select(l => new ThermalLine(l, "center", false)));
        if (!string.IsNullOrWhiteSpace(organizationAddress))
            lines.AddRange(Wrap(organizationAddress, thermalColumns).Select(l => new ThermalLine(l, "center", false)));
        if (!string.IsNullOrWhiteSpace(organizationPhone))
            lines.Add(new ThermalLine(organizationPhone, "center", false));
        if (!string.IsNullOrWhiteSpace(letterhead?.TaxRegistrationNumber))
            lines.AddRange(Wrap($"Tax reg. no: {letterhead.TaxRegistrationNumber}", thermalColumns).Select(l => new ThermalLine(l, "center", false)));
        if (!string.IsNullOrWhiteSpace(letterhead?.CommercialRegistrationNumber))
            lines.AddRange(Wrap($"Commercial reg. no: {letterhead.CommercialRegistrationNumber}", thermalColumns).Select(l => new ThermalLine(l, "center", false)));

        lines.Add(new ThermalLine(separator, "left", false));
        lines.AddRange(Wrap(title, thermalColumns).Select(l => new ThermalLine(l, "center", true)));
        lines.Add(new ThermalLine($"No: {documentNumber}", "center", false));
        lines.Add(new ThermalLine(issuedAtUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'"), "center", false));
        lines.Add(new ThermalLine(separator, "left", false));

        foreach (var section in sections)
        {
            if (!string.IsNullOrWhiteSpace(section.Heading))
                lines.AddRange(Wrap(section.Heading, thermalColumns).Select(l => new ThermalLine(l, "left", true)));

            foreach (var field in section.Fields)
                AddField(lines, field, thermalColumns);

            lines.Add(new ThermalLine(separator, "left", false));
        }

        if (!string.IsNullOrWhiteSpace(footerText))
            lines.AddRange(Wrap(footerText, thermalColumns).Select(l => new ThermalLine(l, "center", false)));

        return new PrintableDocument(
            documentType, documentNumber, title, issuedAtUtc, organizationName, organizationAddress, organizationPhone,
            sections, footerText, thermalColumns, lines, letterhead);
    }

    private static void AddField(List<ThermalLine> lines, PrintField field, int columns)
    {
        var label = field.Label;
        var value = field.Value;
        if (label.Length + value.Length + 1 <= columns && !value.Contains('\n'))
        {
            lines.Add(new ThermalLine(label + new string(' ', columns - label.Length - value.Length) + value, "left", false));
            return;
        }

        lines.AddRange(Wrap(label, columns).Select(l => new ThermalLine(l, "left", true)));
        lines.AddRange(Wrap(value, columns - 2).Select(l => new ThermalLine("  " + l, "left", false)));
    }

    public static IEnumerable<string> Wrap(string text, int width)
    {
        foreach (var paragraph in text.Replace("\r", string.Empty).Split('\n'))
        {
            var current = string.Empty;
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var piece = word;
                while (piece.Length > width)
                {
                    if (current.Length > 0)
                    {
                        yield return current;
                        current = string.Empty;
                    }

                    yield return piece[..width];
                    piece = piece[width..];
                }

                if (current.Length == 0)
                    current = piece;
                else if (current.Length + 1 + piece.Length <= width)
                    current += " " + piece;
                else
                {
                    yield return current;
                    current = piece;
                }
            }

            yield return current;
        }
    }
}
