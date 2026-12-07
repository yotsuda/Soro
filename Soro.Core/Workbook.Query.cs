using System.Text;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    [GeneratedRegex(@"^\s*([\p{L}_][\p{L}\p{Nd}_]*)\s*(?::\s*([^:]*?))?\s*(?:\bwhere\s+(.+))?$")]
    private static partial Regex RowsQuery();

    /// <summary>
    /// Answers a question without changing the book. `TABLE` or `TABLE where CONDITION` lists rows
    /// (`TABLE: COLUMN, COLUMN` with or without a condition: those columns of them, in that order);
    /// anything else is an expression, as in a `value` line: `sum(明細.金額 where 役割 = "実装")`.
    /// </summary>
    /// <para><paramref name="places"/>: rows are listed with where each is written (`db.csv:3`, as `mark at` names it). A list of marked rows always is.</para>
    public string Query(string text, int maxRows = 50, bool places = false)
    {
        // `TABLE marked`, `TABLE marked 5`: the rows the table marks (`mark` under it), alone or each with so many rows
        // before and after it, in the table's order.
        if (System.Text.RegularExpressions.Regex.Match(text.Trim(), @"^(\S+)\s+marked(?:\s+(\d+))?$") is { Success: true } asked && FindTable(asked.Groups[1].Value) is { } marking)
        {
            if (!HasMarks(marking)) return $"'{marking.Name}' marks no rows: write `mark CONDITION` or `mark at FILE:LINE` under it.";
            int around = asked.Groups[2].Success ? int.Parse(asked.Groups[2].Value) : 0;
            var about = About(marking, [.. Enumerable.Range(0, marking.RowCount)], around);
            var marked = MarkedRows(marking).ToHashSet();
            var told = new StringBuilder();
            told.AppendLine($"{marking.Name}: {marked.Count} of {marking.RowCount} rows are marked" + (around > 0 ? $"; shown with {around} rows before and after each ({about.Count} rows; * marks the marked ones)" : ""));
            if (about.Count > 0)
            {
                var grid = new StringBuilder();
                TextReport.Grid(grid, this, marking, [.. about.Take(maxRows)], about.Count, totals: false, null, places: true);
                // (With rows about them: which are the marked ones is said before each line.)
                var lines = grid.ToString().Replace("\r\n", "\n").TrimEnd().Split('\n');
                for (int i = 0; i < lines.Length; i++)
                    told.AppendLine(around == 0 ? lines[i] : (i >= 1 && i - 1 < Math.Min(about.Count, maxRows) && marked.Contains(about[i - 1]) ? "*" : " ") + lines[i]);
            }
            return told.ToString().TrimEnd();
        }
        if (RowsOf(text, out var said) is var (t, rows, only))
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{t.Name}: {rows.Count} of {t.RowCount} rows");
            if (rows.Count > 0) TextReport.Grid(sb, this, t, [.. rows.Take(maxRows)], rows.Count, totals: false, only, places);
            return sb.ToString().TrimEnd();
        }
        if (said != null) return said;

        Formula formula;
        try { formula = ExprParser.Parse(text); }
        catch (SyntaxException ex) { return $"cannot read '{text}': {ex.Message}"; }

        var trace = new List<(string Text, Value Value)>();
        var result = Eval(formula.Root, new Ctx(null, 0, null, formula, trace));
        var answer = new StringBuilder();
        answer.AppendLine(formula.Text);
        foreach (var (name, value) in trace)
            if (name != formula.Text) answer.AppendLine($"  {name} = {Shown(value)}");
        answer.Append($"  => {Result(result)}");
        return answer.ToString();
    }

    /// <summary>What a formula comes to, asked of the book as a `value` line would be (an error value when it cannot be read or calculated).</summary>
    public Value Evaluate(string text)
    {
        Formula formula;
        try { formula = ExprParser.Parse(text); }
        catch (SyntaxException ex) { return new ErrorValue("SR110", $"cannot read '{text}': {ex.Message}"); }
        return Eval(formula.Root, new Ctx(null, 0, null, formula, null));
    }

    // The rows a question lists (`TABLE`, `TABLE where CONDITION`); null when it is no question of rows, or cannot be
    // answered (then `said` is why).
    // `Columns`: the columns asked for after the table's name (`TABLE: A, B`), null when none were (then all of them).
    (TableData Table, List<int> Rows, List<Column>? Columns)? RowsOf(string text, out string? said)
    {
        said = null;
        var m = RowsQuery().Match(text);
        if (!m.Success) return null;
        if (!_tables.TryGetValue(m.Groups[1].Value, out var t))
        {
            // (With columns after it, it can only be a table that was meant.)
            if (m.Groups[2].Success) said = $"unknown table '{m.Groups[1].Value}' (tables: {string.Join(", ", _tables.Keys)})";
            return null;
        }
        List<Column>? only = null;
        if (m.Groups[2].Success)
        {
            only = [];
            foreach (var name in m.Groups[2].Value.Split(',').Select(n => n.Trim()))
            {
                if (name.Length == 0) { said = $"a column is missing after `{t.Name}:`: write `{t.Name}: A, B`"; return null; }
                if (t.Find(name) is not { } column) { said = $"'{t.Name}' has no column '{name}' (columns: {ColumnNames(t)})"; return null; }
                if (!only.Contains(column)) only.Add(column);
            }
        }
        var rows = new List<int>();
        if (!m.Groups[3].Success) rows.AddRange(Enumerable.Range(0, t.RowCount));
        else
        {
            Formula where;
            try { where = ExprParser.Parse(m.Groups[3].Value); }
            catch (SyntaxException ex) { said = $"cannot read the condition: {ex.Message}"; return null; }
            for (int r = 0; r < t.RowCount; r++)
            {
                var v = Chooses(Eval(where.Root, RowCtx(t, r, where, null)));
                if (v is ErrorValue e) { said = $"row {Quote(RowLabel(t, r))}: error {e.Code}: {e.Message}"; return null; }
                if (v is not BoolValue b) { said = $"the condition must come to true or false, but it is {Kind(v)}"; return null; }
                if (b.B) rows.Add(r);
            }
        }
        return (t, rows, only);
    }

    // ---- what a text quotes of the book ----

    /// <summary>The most rows a text shows of a table it quotes: more would bury the text. (How many more there are is said.)</summary>
    public const int MaxQuotedRows = 20;

    /// <summary>
    /// A text of the book (Markdown) with what it quotes put in: `{{ sum(明細.金額) }}` is the value, as the book shows
    /// it; `{{ 明細 where 金額 > 100万円 }}` (or `{{ 明細 }}`) is those rows as a table, the columns the table shows
    /// (`{{ 明細: 品目, 金額 where … }}`: those columns, in that order), at most <see cref="MaxQuotedRows"/> rows of them. What cannot be answered is said in its place. Not in code: between
    /// backticks, and in a block between lines of ~~~, the braces stay as they are written.
    /// </summary>
    public string Embed(string markdown)
    {
        if (!markdown.Contains("{{", StringComparison.Ordinal)) return markdown;
        var result = new StringBuilder();
        bool block = false;
        foreach (var line in markdown.Split('\n'))
        {
            if (result.Length > 0) result.Append('\n');
            // (A block of code in the text: between lines of ~~~, or of ``` in a text opened with four backticks.)
            if (line.TrimStart().StartsWith("~~~", StringComparison.Ordinal) || line.TrimStart().StartsWith("```", StringComparison.Ordinal)) { block = !block; result.Append(line); continue; }
            if (block) { result.Append(line); continue; }
            for (int i = 0; i < line.Length;)
            {
                if (line[i] == '`')
                {
                    // A span of code: to the same number of backticks again.
                    int ticks = i;
                    while (ticks < line.Length && line[ticks] == '`') ticks++;
                    int close = line.IndexOf(new string('`', ticks - i), ticks, StringComparison.Ordinal);
                    int end = close < 0 ? line.Length : close + (ticks - i);
                    result.Append(line, i, end - i);
                    i = end;
                }
                else if (line[i] == '{' && i + 1 < line.Length && line[i + 1] == '{' && line.IndexOf("}}", i + 2, StringComparison.Ordinal) is >= 0 and var closing)
                {
                    result.Append(Quoted(line[(i + 2)..closing].Trim()));
                    i = closing + 2;
                }
                else result.Append(line[i++]);
            }
        }
        // (A table stands apart from what is around it: no more empty lines than that takes.)
        return Regex.Replace(result.ToString(), @"\n{3,}", "\n\n").Trim('\n');
    }

    // What stands in a text for `{{ question }}`.
    string Quoted(string question)
    {
        static string Plain(string text) => Regex.Replace(text.Replace('\n', ' ').Replace("\r", ""), @"[\\`*_\[\]<|]", @"\$0");
        string Failed(string why) => $"⚠ `{{{{ {question.Replace('`', '\'')} }}}}`: {Plain(why)}";
        if (question.Length == 0) return Failed("nothing is asked: write a table, a table with its columns (`TABLE: A, B`) or with `where`, or an expression");
        if (RowsOf(question, out var said) is var (t, rows, only))
        {
            if (rows.Count == 0) return $"\n\n*{Plain(t.Name)}: no rows*\n\n";
            var columns = only ?? t.Shown;
            // Numbers stand at the right, as they do in the grid: told by the first cell of the column that holds something.
            bool Right(Column c) => rows.Take(50).Select(r => GetCell(t, r, c)).FirstOrDefault(v => v is not EmptyValue) is NumberValue;
            var table = new StringBuilder("\n\n");
            table.Append("| ").AppendJoin(" | ", columns.Select(c => Plain(c.Name))).Append(" |\n");
            table.Append('|').AppendJoin('|', columns.Select(c => Right(c) ? "---:" : "---")).Append("|\n");
            foreach (int r in rows.Take(MaxQuotedRows))
                table.Append("| ").AppendJoin(" | ", columns.Select(c => GetCell(t, r, c) is var v && v is ErrorValue e ? $"#{e.Code}" : Plain(Format(v)))).Append(" |\n");
            if (rows.Count > MaxQuotedRows) table.Append($"\n*… {rows.Count - MaxQuotedRows:N0} more rows of {rows.Count:N0}*\n");
            return table.Append('\n').ToString();
        }
        if (said != null) return Failed(said);

        Formula formula;
        try { formula = ExprParser.Parse(question); }
        catch (SyntaxException ex) { return Failed(ex.Message); }
        var value = Eval(formula.Root, new Ctx(null, 0, null, formula, null));
        return value is ErrorValue error ? Failed($"error {error.Code}: {error.Message}") : Plain(Format(value));
    }
}
