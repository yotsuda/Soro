using System.Text;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    [GeneratedRegex(@"^\s*([\p{L}_][\p{L}\p{Nd}_]*)\s*(?:\bwhere\s+(.+))?$")]
    private static partial Regex RowsQuery();

    /// <summary>
    /// Answers a question without changing the book. `TABLE` or `TABLE where CONDITION` lists rows;
    /// anything else is an expression, as in a `value` line: `sum(明細.金額 where 役割 = "実装")`.
    /// </summary>
    public string Query(string text, int maxRows = 50)
    {
        if (RowsOf(text, out var said) is var (t, rows))
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{t.Name}: {rows.Count} of {t.RowCount} rows");
            if (rows.Count > 0) TextReport.Grid(sb, this, t, [.. rows.Take(maxRows)], rows.Count, totals: false);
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

    // The rows a question lists (`TABLE`, `TABLE where CONDITION`); null when it is no question of rows, or cannot be
    // answered (then `said` is why).
    (TableData Table, List<int> Rows)? RowsOf(string text, out string? said)
    {
        said = null;
        var m = RowsQuery().Match(text);
        if (!m.Success || !_tables.TryGetValue(m.Groups[1].Value, out var t)) return null;
        var rows = new List<int>();
        if (!m.Groups[2].Success) rows.AddRange(Enumerable.Range(0, t.RowCount));
        else
        {
            Formula where;
            try { where = ExprParser.Parse(m.Groups[2].Value); }
            catch (SyntaxException ex) { said = $"cannot read the condition: {ex.Message}"; return null; }
            for (int r = 0; r < t.RowCount; r++)
            {
                var v = Eval(where.Root, RowCtx(t, r, where, null));
                if (v is ErrorValue e) { said = $"row {Quote(RowLabel(t, r))}: error {e.Code}: {e.Message}"; return null; }
                if (v is not BoolValue b) { said = $"the condition must come to true or false, but it is {Kind(v)}"; return null; }
                if (b.B) rows.Add(r);
            }
        }
        return (t, rows);
    }

    // ---- what a text quotes of the book ----

    /// <summary>The most rows a text shows of a table it quotes: more would bury the text. (How many more there are is said.)</summary>
    public const int MaxQuotedRows = 20;

    /// <summary>
    /// A text of the book (Markdown) with what it quotes put in: `{{ sum(明細.金額) }}` is the value, as the book shows
    /// it; `{{ 明細 where 金額 > 100万円 }}` (or `{{ 明細 }}`) is those rows as a table, the columns the table shows, at
    /// most <see cref="MaxQuotedRows"/> of them. What cannot be answered is said in its place. Not in code: between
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
        if (question.Length == 0) return Failed("nothing is asked: write a table, a table with `where`, or an expression");
        if (RowsOf(question, out var said) is var (t, rows))
        {
            if (rows.Count == 0) return $"\n\n*{Plain(t.Name)}: no rows*\n\n";
            var columns = t.Shown;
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
