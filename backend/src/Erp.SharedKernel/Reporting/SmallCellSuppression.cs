namespace Erp.SharedKernel.Reporting;

// Disclosure control for patient aggregates (research analytics, clinical aggregates).
//
// Primary suppression hides every cell that covers fewer than k distinct patients. Complementary (secondary) suppression
// then makes sure no hidden cell can be computed by subtraction: a "line" is a set of cells whose values add up to a
// published margin (the total, a row total, a column total), and no line may contain exactly one hidden member. When it
// does, the visible non-margin member with the fewest patients is hidden too, until nothing changes.
//
// Margins are what a coarser query would show, so they cannot be hidden here as complements (the coarser query would show
// them anyway); their hidden state is the one the coarser query computes, passed in as preHidden.
public static class SmallCellSuppression
{
    public const string Total = "*";

    // Hidden members of a one-dimensional table (cells plus the grand total, which is a margin).
    public static HashSet<string> OneDimension(IReadOnlyDictionary<string, int> cellPatients, int totalPatients, int k)
    {
        var patients = new Dictionary<string, int>(cellPatients) { [Total] = totalPatients };
        var preHidden = totalPatients < k ? new HashSet<string> { Total } : new HashSet<string>();
        var line = cellPatients.Keys.Append(Total).ToList();
        return Apply(patients, [line], new HashSet<string> { Total }, preHidden, k);
    }

    // Hidden cells of a two-dimensional table, keyed (row, column). Row and column margins are hidden exactly as the
    // one-dimensional table of that dimension would hide them; the result lists hidden inner cells only.
    public static HashSet<(string Row, string Column)> TwoDimensions(
        IReadOnlyDictionary<(string Row, string Column), int> cellPatients,
        IReadOnlyDictionary<string, int> rowPatients,
        IReadOnlyDictionary<string, int> columnPatients,
        int totalPatients,
        int k)
    {
        var hiddenRows = OneDimension(rowPatients, totalPatients, k);
        var hiddenColumns = OneDimension(columnPatients, totalPatients, k);

        static string Cell((string Row, string Column) key) => "c\u001f" + key.Row + "\u001f" + key.Column;
        static string RowMargin(string row) => "r\u001f" + row;
        static string ColumnMargin(string column) => "k\u001f" + column;

        var patients = new Dictionary<string, int>();
        foreach (var (key, value) in cellPatients)
            patients[Cell(key)] = value;
        foreach (var (row, value) in rowPatients)
            patients[RowMargin(row)] = value;
        foreach (var (column, value) in columnPatients)
            patients[ColumnMargin(column)] = value;

        var margins = new HashSet<string>(rowPatients.Keys.Select(RowMargin).Concat(columnPatients.Keys.Select(ColumnMargin)));
        var preHidden = new HashSet<string>(
            hiddenRows.Where(r => r != Total).Select(RowMargin).Concat(hiddenColumns.Where(c => c != Total).Select(ColumnMargin)));

        var lines = new List<IReadOnlyList<string>>();
        foreach (var row in rowPatients.Keys)
            lines.Add(cellPatients.Keys.Where(c => c.Row == row).Select(Cell).Append(RowMargin(row)).ToList());
        foreach (var column in columnPatients.Keys)
            lines.Add(cellPatients.Keys.Where(c => c.Column == column).Select(Cell).Append(ColumnMargin(column)).ToList());

        var hidden = Apply(patients, lines, margins, preHidden, k);
        return cellPatients.Keys.Where(c => hidden.Contains(Cell(c))).ToHashSet();
    }

    public static HashSet<string> Apply(
        IReadOnlyDictionary<string, int> patients,
        IReadOnlyList<IReadOnlyList<string>> lines,
        IReadOnlySet<string> margins,
        IReadOnlySet<string> preHidden,
        int k)
    {
        var hidden = new HashSet<string>(preHidden);
        foreach (var (key, value) in patients)
        {
            if (!margins.Contains(key) && value < k)
                hidden.Add(key);
        }

        bool changed;
        do
        {
            changed = false;
            foreach (var line in lines)
            {
                if (line.Count(hidden.Contains) != 1)
                    continue;

                var complement = line
                    .Where(key => !hidden.Contains(key) && !margins.Contains(key))
                    .OrderBy(key => patients.GetValueOrDefault(key))
                    .ThenBy(key => key, StringComparer.Ordinal)
                    .FirstOrDefault();
                if (complement is null)
                    continue;

                hidden.Add(complement);
                changed = true;
            }
        }
        while (changed);

        return hidden;
    }
}
