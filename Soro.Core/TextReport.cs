using System.Text;

namespace Soro;

/// <summary>The whole book as text: each table with its first rows and totals, then the checks and the findings.</summary>
public static class TextReport
{
    public static string Render(Workbook wb, int maxRows = 20)
    {
        var sb = new StringBuilder();
        if (wb.Decl.Title != null) sb.AppendLine($"book {wb.Decl.Title}");

        var values = wb.Values.ToList();
        if (values.Count > 0)
        {
            sb.AppendLine();
            foreach (var (name, value) in values) sb.AppendLine($"value {name} = {wb.Format(value)}");
        }

        foreach (var t in wb.Tables)
        {
            sb.AppendLine();
            var key = t.Keys.Count > 0 ? $", key {string.Join(", ", t.Keys.Select(k => k.Name))}" : "";
            sb.AppendLine($"{(t.Decl.IsPivot ? "pivot" : "table")} {t.Name}: {t.RowCount} rows from {(t.Origin.Length > 0 ? t.Origin : "nothing")}{key}");
            if (t.Columns.Count > 0) Grid(sb, wb, t, [.. Enumerable.Range(0, Math.Min(t.RowCount, maxRows))], t.RowCount, totals: true);
        }

        sb.AppendLine();
        sb.Append(Findings(wb));
        return sb.ToString();
    }

    /// <summary>How the checks came out, and every finding.</summary>
    public static string Findings(Workbook wb)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"checks: {wb.Checks.Count(c => c.Passed)} of {wb.Checks.Count} hold");
        if (wb.Diagnostics.Count > 0)
        {
            sb.AppendLine();
            foreach (var d in wb.Diagnostics) sb.AppendLine(d.ToString());
        }
        return sb.ToString();
    }

    /// <summary>Some rows of a table as aligned columns; <paramref name="of"/> is how many rows they were taken from.</summary>
    public static void Grid(StringBuilder sb, Workbook wb, TableData t, IReadOnlyList<int> rows, int of, bool totals)
    {
        var lines = new List<string[]> { t.Columns.Select(c => c.Name).ToArray() };
        foreach (int r in rows)
            lines.Add(t.Columns.Select(c => wb.Format(wb.GetCell(t, r, c))).ToArray());

        string? more = of > rows.Count ? $"  … {of - rows.Count} more rows" : null;
        totals = totals && t.Totals.Count > 0;
        int totalLine = -1;
        if (totals)
        {
            totalLine = lines.Count;
            lines.Add(t.Columns.Select((c, i) => t.Totals.TryGetValue(c.Name, out var v) ? wb.Format(v) : i == 0 ? "total" : "").ToArray());
        }

        // Numbers line up on the right, everything else on the left.
        var right = t.Columns.Select(c => rows.Select(r => wb.GetCell(t, r, c)).FirstOrDefault(v => v is not EmptyValue) is NumberValue).ToArray();
        var widths = Enumerable.Range(0, t.Columns.Count).Select(i => lines.Max(l => Width(l[i]))).ToArray();

        for (int l = 0; l < lines.Count; l++)
        {
            if (l == totalLine && more != null) sb.AppendLine(more);
            var line = new StringBuilder("  ");
            for (int i = 0; i < widths.Length; i++)
            {
                var cell = lines[l][i];
                var pad = new string(' ', widths[i] - Width(cell));
                line.Append(right[i] ? pad + cell : cell + pad);
                if (i < widths.Length - 1) line.Append("  ");
            }
            sb.AppendLine(line.ToString().TrimEnd());
        }
        if (totalLine < 0 && more != null) sb.AppendLine(more);
    }

    /// <summary>Columns a string takes in a terminal: kana, kanji and full-width forms take two.</summary>
    public static int Width(string s)
    {
        int width = 0;
        foreach (char c in s)
            width += c is (>= 'ᄀ' and <= 'ᅟ') or (>= '⺀' and <= '꓏') or (>= '가' and <= '힣')
                or (>= '豈' and <= '﫿') or (>= '︰' and <= '﹏') or (>= '＀' and <= '｠') or (>= '￠' and <= '￦') ? 2 : 1;
        return width;
    }
}
