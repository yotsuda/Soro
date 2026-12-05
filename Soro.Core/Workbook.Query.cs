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
        var m = RowsQuery().Match(text);
        if (m.Success && _tables.TryGetValue(m.Groups[1].Value, out var t))
        {
            var rows = new List<int>();
            if (!m.Groups[2].Success) rows.AddRange(Enumerable.Range(0, t.RowCount));
            else
            {
                Formula where;
                try { where = ExprParser.Parse(m.Groups[2].Value); }
                catch (SyntaxException ex) { return $"cannot read the condition: {ex.Message}"; }
                for (int r = 0; r < t.RowCount; r++)
                {
                    var v = Eval(where.Root, RowCtx(t, r, where, null));
                    if (v is ErrorValue e) return $"row {Quote(RowLabel(t, r))}: error {e.Code}: {e.Message}";
                    if (v is not BoolValue b) return $"the condition must come to true or false, but it is {Kind(v)}";
                    if (b.B) rows.Add(r);
                }
            }
            var sb = new StringBuilder();
            sb.AppendLine($"{t.Name}: {rows.Count} of {t.RowCount} rows");
            if (rows.Count > 0) TextReport.Grid(sb, this, t, [.. rows.Take(maxRows)], rows.Count, totals: false);
            return sb.ToString().TrimEnd();
        }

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
}
