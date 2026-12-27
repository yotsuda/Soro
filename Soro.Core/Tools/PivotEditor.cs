using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

/// <summary>A column of the table a pivot is made from, to choose from: its name, and whether it holds numbers.</summary>
public sealed record PivotColumn(string Name, bool Number);

/// <summary>
/// What a pivot is made of, as its lines of the book say it: the columns down (<paramref name="Rows"/>), the
/// column across (<paramref name="Cols"/>), and what is calculated (<paramref name="Function"/> of
/// <paramref name="Column"/>; both null when the formula is more than one function of one column, which
/// is then left as it is written: <paramref name="Formula"/>). <paramref name="Columns"/>: the
/// columns of the table it is made from. <paramref name="Own"/>: of a pivot without `cell` that calculates several values
/// in `col` lines of its own (`col lines = count()`, `col longest = max(took)`), the names of its columns: it has no one
/// value to choose.
/// </summary>
public sealed record PivotFields(string Source, IReadOnlyList<PivotColumn> Columns, IReadOnlyList<string> Rows, string? Cols, string? Function, string? Column, string Formula, IReadOnlyList<string>? Own = null);

/// <summary>Lines of the book to put in the place of others (from <paramref name="StartLine"/>, from 0, up to <paramref name="EndLine"/>, not with it).</summary>
public sealed record BookEdit(bool Ok, string Message, int StartLine, int EndLine, string Text)
{
    public static BookEdit Refuse(string why) => new(false, why, 0, 0, "");

    /// <summary>Other lines of the book changed with these, each as an edit of its own (none of them overlaps another).</summary>
    public List<BookEdit> Also { get; } = [];
}

/// <summary>
/// A pivot put together otherwise from the preview: other columns down, another across, another
/// thing calculated. The book stays what says it: what is chosen is written into the pivot's
/// `rows`, `across` and `cell` lines, and the pivot is what those lines say.
/// </summary>
public static partial class PivotEditor
{
    /// <summary>What a pivot can calculate of a column, in the order a spreadsheet offers them.</summary>
    public static readonly IReadOnlyList<string> Functions = ["sum", "count", "avg", "max", "min", "product", "countNumbers", "stdev", "stdevp", "var", "varp"];

    // One function of one column: sum(金額), with what an empty cell counts as (sum(金額 ?? 0円)) or without the empty ones (avg(金額 where 金額 is not empty)).
    [GeneratedRegex(@"^(sum|count|avg|max|min|product|countNumbers|stdevp|stdev|varp|var)\(\s*(?:([\p{L}_][\p{L}\p{N}_]*)\s*(?:\?\?\s*[^()]+|\s+where\s+\2\s+is\s+not\s+empty)?)?\s*\)$")]
    private static partial Regex Simple();

    [GeneratedRegex(@"^(\s*(?:hidden\s+)?col\s+[\p{L}_][\p{L}\p{N}_]*\s*=\s*)(.*?)(\s*(?::\s*\S+)?\s*)$")]
    private static partial Regex ColLine();

    static TableData? PivotOf(Workbook wb, string table) => wb.FindTable(table) is { Decl.IsPivot: true } t ? t : null;

    // The table with a name that a pivot is made from (a pivot with `where` has a table without one between).
    static TableData? SourceOf(Workbook wb, TableData pivot) => pivot.Decl.SourceTable is { } name ? wb.FindTable(name) : null;

    // What the pivot calculates, as one line says it: the `cell` line, or without it the one `col` that is one function of
    // one column (`col share = total / sum(…)` beside it is a formula of its own). With several such, it calculates several
    // things, none of them its value: nothing (see Several). (The first was taken once: of `lines = count()`, `longest =
    // max(took)`, the bar showed "Values: Count" and a list of columns with nothing chosen.)
    static string FormulaOf(TableData pivot) =>
        pivot.Decl.Cell?.Formula?.Text ?? (Values(pivot) is [var one] ? one.Formula!.Text : "");

    // The `col` lines of a pivot that are one function of one column.
    static List<ColDecl> Values(TableData pivot) => [.. pivot.Decl.Cols.Where(c => c.Formula != null && !BookParser.Worked(c.Name) && Simple().IsMatch(c.Formula.Text.Trim()))];

    // A pivot without `cell` that calculates several values in `col` lines of its own.
    static bool Several(TableData pivot) => pivot.Decl.Cell == null && Values(pivot).Count > 1;

    public static PivotFields? Fields(Workbook wb, string table)
    {
        if (PivotOf(wb, table) is not { } pivot || SourceOf(wb, pivot) is not { } source) return null;
        int sample = Math.Min(source.RowCount, 200);
        // (What this pivot has the source calculate for its `rows`, by the names the pivot writes; not another's.)
        var columns = source.Columns.Where(c => c.Decl?.For == null || c.Decl is { As: not null } made && made.For == pivot.Name).Select(c => new PivotColumn(c.Decl is { For: not null, As: { } written } ? written : c.Name,
            Enumerable.Range(0, sample).Select(r => wb.GetCell(source, r, c)).FirstOrDefault(v => v is not EmptyValue) is NumberValue)).ToList();
        var formula = FormulaOf(pivot).Trim();
        var simple = Simple().Match(formula);
        return new PivotFields(source.Name, columns, pivot.Decl.PivotRows, pivot.Decl.PivotCols,
            simple.Success ? simple.Groups[1].Value : null, simple.Success && simple.Groups[2].Success ? simple.Groups[2].Value : null, formula,
            Several(pivot) ? [.. pivot.Decl.Cols.Where(c => c.Formula != null && !BookParser.Worked(c.Name)).Select(c => c.Name)] : null);
    }

    // `sum(金額)`, with what an empty cell counts as when the column has empty cells: `sum(金額 ?? 0円)`.
    static string Formula(Workbook wb, TableData source, string function, string? column)
    {
        if (column == null) return "count()";
        // How many there are, or how many numbers: an empty cell is not counted, and is no mistake.
        if (function is "count" or "countNumbers") return $"{function}({column})";
        var c = source.Find(column)!;
        NumberValue? first = null;
        bool empty = false;
        for (int r = 0; r < source.RowCount && !(empty && first != null); r++)
        {
            var v = wb.GetCell(source, r, c);
            if (v is EmptyValue) empty = true;
            else first ??= v as NumberValue;
        }
        var zero = first == null || first.Percent ? "0" : "0" + first.Unit;
        // An empty cell adds nothing to a sum; of anything else (an average, a deviation) it is no part, and is left out.
        return !empty ? $"{function}({column})" : function == "sum" ? $"sum({column} ?? {zero})" : $"{function}({column} where {column} is not empty)";
    }

    /// <summary>
    /// The pivot's lines of the book, written anew for other columns down, another across (null: none)
    /// and another thing calculated (<paramref name="function"/> null: as it is written). Other lines
    /// of the pivot stay; a `col` that says the same as what was calculated says the new thing too.
    /// </summary>
    public static BookEdit Set(Workbook wb, string bookText, string table, IReadOnlyList<string> rows, string? cols, string? function, string? column)
    {
        if (PivotOf(wb, table) is not { } pivot || SourceOf(wb, pivot) is not { } source) return BookEdit.Refuse($"'{table}' is not a pivot of this book.");
        if (GridEditor.Elsewhere(wb, pivot) is { } elsewhere) return BookEdit.Refuse(elsewhere);
        if (rows.Count == 0) return BookEdit.Refuse("A pivot needs a column for its rows.");
        if (rows.Distinct().Count() != rows.Count) return BookEdit.Refuse("A column is down the rows once.");
        if (cols != null && rows.Contains(cols)) return BookEdit.Refuse($"'{cols}' is down the rows already: across goes another column.");
        foreach (var name in rows.Concat(cols == null ? [] : [cols]).Concat(column == null ? [] : [column]))
            if (source.Find(name) == null) return BookEdit.Refuse($"'{source.Name}' has no column '{name}'.");
        if (function != null && !Functions.Contains(function)) return BookEdit.Refuse($"'{function}' is not one of {string.Join(", ", Functions)}.");
        if (function != null && function != "count" && column == null) return BookEdit.Refuse($"{function} needs a column.");

        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        int start = wb.LineOf(pivot.Decl.At) - 1, end = start + 1;
        while (end < lines.Length && (lines[end].Length == 0 || char.IsWhiteSpace(lines[end][0]))) end++;
        while (end > start + 1 && lines[end - 1].Trim().Length == 0) end--;       // the empty lines after the pivot are not its own
        // (Each statement on one line: a `col` written over several, `col 率 = if(` and the rest under it, was found by
        // its first line, which is no formula, and a second column was added for what it calculates.)
        var block = SeveralLines.Of(bookText)?.Joined(start, end) ?? lines[start..end].ToList();
        var indent = block.Skip(1).Select(l => l[..(l.Length - l.TrimStart().Length)]).FirstOrDefault(i => i.Length > 0) ?? "  ";
        int Find(string keyword) => block.FindIndex(1, l => Regex.IsMatch(l, $@"^\s+{keyword}(\s|$)"));

        var before = FormulaOf(pivot).Trim();
        var now = function == null ? before : Formula(wb, source, function, column);
        // (A pivot of several `col` lines of its own, its rows changed: those columns say what it calculates, and none is
        // added. Given `across`, its cells count the rows.)
        bool own = function == null && cols == null && Several(pivot);
        if (now.Length == 0 && !own) now = "count()";

        // rows
        int at = Find("rows");
        var rowsLine = $"{indent}rows {string.Join(", ", rows)}";
        if (at >= 0) block[at] = rowsLine; else block.Insert(at = 1, rowsLine);

        // across and cell: both, or neither
        int colsAt = Find("across"), cellAt = Find("cell");
        if (cols != null)
        {
            if (colsAt >= 0) block[colsAt] = $"{indent}across {cols}"; else block.Insert(colsAt = Find("rows") + 1, $"{indent}across {cols}");
            cellAt = Find("cell");
            if (cellAt >= 0) block[cellAt] = $"{indent}cell {now}"; else block.Insert(Find("across") + 1, $"{indent}cell {now}");
        }
        else
        {
            foreach (var keyword in new[] { "cell", "across" }) if (Find(keyword) is >= 0 and var gone) block.RemoveAt(gone);
            // `total cell, 計`: there are no cells across any more.
            if (Find("total") is >= 0 and var totalAt)
            {
                var names = block[totalAt].Trim()[5..].Split(',').Select(n => n.Trim()).Where(n => n.Length > 0 && n != "cell").ToList();
                if (names.Count == 0) block.RemoveAt(totalAt); else block[totalAt] = $"{indent}total {string.Join(", ", names)}";
            }
        }

        // A `col` that says what was calculated says what is calculated now; without `across`, one column must say it.
        bool said = false;
        for (int i = 1; i < block.Count; i++)
        {
            var col = ColLine().Match(block[i]);
            if (!col.Success) continue;
            if (before.Length > 0 && col.Groups[2].Value.Trim() == before) block[i] = col.Groups[1].Value + now + col.Groups[3].Value;
            said |= ColLine().Match(block[i]).Groups[2].Value.Trim() == now;
        }
        if (cols == null && !said && !own)
        {
            var taken = source.Columns.Select(c => c.Name).Concat(pivot.Decl.Cols.Select(c => c.Name)).ToHashSet();
            var name = "total";
            for (int n = 2; taken.Contains(name); n++) name = "total" + n;
            block.Insert(Find("rows") + 1, $"{indent}col {name} = {now}");
        }

        // The `total` line adds a column up. Sums and counts add up to the sum and the count of all; the largest of
        // each row, an average, a deviation do not (and a cell that has no rows behind it is empty, which is not zero:
        // the total would be a mistake). So what is calculated is in the totals when it adds up, and out when it does not.
        static bool AddsUp(string formula) => Simple().Match(formula) is { Success: true } m && m.Groups[1].Value is "sum" or "count" or "countNumbers";
        if (now != before)
        {
            var saying = block.Skip(1).Select(l => ColLine().Match(l)).Where(c => c.Success && c.Groups[2].Value.Trim() == now)
                .Select(c => Regex.Match(c.Groups[1].Value, @"col\s+([\p{L}_][\p{L}\p{N}_]*)").Groups[1].Value).ToList();
            if (cols != null) saying.Insert(0, "cell");
            int totalAt = Find("total");
            var totals = totalAt < 0 ? [] : block[totalAt].Trim()[5..].Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
            if (!AddsUp(now)) totals.RemoveAll(saying.Contains);
            else if (before.Length > 0 && !AddsUp(before)) totals.InsertRange(0, saying.Where(n => !totals.Contains(n)));
            if (totalAt >= 0 && totals.Count == 0) block.RemoveAt(totalAt);
            else if (totalAt >= 0) block[totalAt] = $"{indent}total {string.Join(", ", totals)}";
            else if (totals.Count > 0) block.Add($"{indent}total {string.Join(", ", totals)}");
        }

        var edit = new BookEdit(true, "", start, end, string.Join("\n", block) + "\n");

        // The check Soro writes with a pivot it makes (the pivot's total is the table's) is of what was calculated: it
        // follows a sum of another column, and is taken out when the pivot no longer adds up (an average has no such total).
        if (before.Length > 0 && now != before)
        {
            string Whole(string formula) => Simple().Match(formula) is { Success: true } m && m.Groups[2].Success ? formula.Replace(m.Groups[2].Value, $"{source.Name}.{m.Groups[2].Value}") : "";
            var was = Whole(before);
            for (int i = 0; was.Length > 0 && i < lines.Length; i++)
            {
                if (i >= start && i < end) continue;
                var check = Regex.Match(lines[i], $@"^check\s+sum\({Regex.Escape(table)}\.[\p{{L}}_][\p{{L}}\p{{N}}_]*\)\s*=\s*(.+?)\s*$");
                if (!check.Success || check.Groups[1].Value != was) continue;
                edit.Also.Add(now.StartsWith("sum(", StringComparison.Ordinal)
                    ? new BookEdit(true, "", i, i + 1, lines[i][..check.Groups[1].Index] + Whole(now) + "\n")
                    : new BookEdit(true, $"The check on line {i + 1} (the pivot's total is the table's) was of a sum: it is taken out.", i, i + 1, ""));
            }
        }
        return edit;
    }
}

/// <summary>The shade of a table's stripes chosen from its preview: written into the table's `stripes` line of the book.</summary>
public static class StripesEditor
{
    /// <summary>
    /// The table's lines with its `stripes` line saying <paramref name="shade"/> (one of
    /// <see cref="TableDecl.Shades"/>), or without the line (null: as the reader's setting says).
    /// </summary>
    public static BookEdit Set(Workbook wb, string bookText, string table, string? shade)
    {
        // A table's or a view's: both are blocks of the book with lines under them. (A chart has no rows of its own to shade.)
        var t = wb.FindTable(table);
        var view = t == null ? wb.Decl.Views.FirstOrDefault(v => v.Name == table) : null;
        if (t == null && view == null) return BookEdit.Refuse($"'{table}' is not a table or a view of this book: stripes are theirs.");
        if (GridEditor.Elsewhere(wb, t?.Decl.At ?? view!.At, $"'{table}'") is { } elsewhere) return BookEdit.Refuse(elsewhere);
        if (t?.Decl.IsPivot == true) return BookEdit.Refuse("A pivot has no stripes: its bands are its groups.");
        if (shade != null && !TableDecl.Shades.Contains(shade)) return BookEdit.Refuse($"'{shade}' is not one of {string.Join(", ", TableDecl.Shades)}.");

        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        int start = wb.LineOf(t?.Decl.At ?? view!.At) - 1, end = start + 1;
        while (end < lines.Length && (lines[end].Length == 0 || char.IsWhiteSpace(lines[end][0]))) end++;
        while (end > start + 1 && lines[end - 1].Trim().Length == 0) end--;
        var block = lines[start..end].ToList();
        var indent = block.Skip(1).Select(l => l[..(l.Length - l.TrimStart().Length)]).FirstOrDefault(i => i.Length > 0) ?? "  ";
        int at = block.FindIndex(1, l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\s+stripes(\s|$)"));
        if (shade == null)
        {
            if (at < 0) return new BookEdit(true, "", start, start, "");        // it says nothing of stripes already
            block.RemoveAt(at);
        }
        else if (at >= 0) block[at] = $"{indent}stripes {shade}";
        else
        {
            // Among the lines that say what the table is: before its rows, when it holds its own (`- a, b`).
            int rows = block.FindIndex(1, l => l.TrimStart().StartsWith("- ", StringComparison.Ordinal));
            block.Insert(rows < 0 ? block.Count : rows, $"{indent}stripes {shade}");
        }
        return new BookEdit(true, "", start, end, string.Join("\n", block) + "\n");
    }
}
