using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// What each row of a table is asked, written out again: an aggregate that reads the row that asks (`this.`), in two
// places that ask it of the rows of one table. `any(nvtopps where 起動行 around this.timeStamp within 窓)` was written in
// a check of `GPUエラー` and in a page's count of `ASSERT`, a mark of rows of `GPUエラー`, and nothing was said: SR283
// reads a condition that reads `this` as other rows where another row asks, and leaves it (Soro-Lab r77, DESIGN.md
// §11.328). A copy changed alone gives those rows another answer; a column of the table is its name, read by every
// place, and seen in the table, row by row. Where the table has a column that is that very formula, each place is told
// its name. SR294.
public sealed partial class Workbook
{
    void SayAskedAgain()
    {
        // (`Block`: the table whose lines it is among; null at the margin and in a page.)
        var written = new Dictionary<(string Table, string Asked), List<(Statement At, int Inner, TableDecl? Block)>>();
        var columns = new Dictionary<(string Table, string Asked), ColDecl>();
        // (The table whose rows a table made by a condition, a mark of rows, has: a column there is a column here too.)
        string Under(string table)
        {
            for (var made = _tables[table]; made.Decl is { SourceTable: { } from, IsPivot: false, IsPair: false, IsCompare: false, Joins.Count: 0 }
                && _tables.TryGetValue(from, out var source) && !ReferenceEquals(source, made); made = source)
                table = from;
            return table;
        }
        static string Plain(string text) => Regex.Replace(text, @"\s+", " ").Trim();
        // (What an aggregate goes over: the table it names, else the rows of the table it is written under.)
        // (A pivot or a compare as any table: `all(日別, count(logs where during this) >= 1)` is asked of each row of
        // the pivot. Left out, the same written of a table made from the pivot's rows was told, "of a row of '日別'",
        // and written of the pivot itself was not. DESIGN.md §11.469.)
        string? RowsOf(CallExpr c, string? under) =>
            c.Arg is PathExpr { Segs: [NameSeg named, ..] } && _tables.ContainsKey(named.Name) ? named.Name
            : c.Arg is null or PathExpr { Segs: [NameSeg] } ? under : null;
        // (`asking`: the table of the row `this` is, where the expression stands; null where no row asks.)
        void Walk(Expr? e, Formula f, string? asking, string? under, Statement at, int inner, TableDecl? block)
        {
            switch (e)
            {
                case UnaryExpr u: Walk(u.Operand, f, asking, under, at, inner, block); break;
                case MemberExpr m: Walk(m.Of, f, asking, under, at, inner, block); break;
                case BinaryExpr b: Walk(b.Left, f, asking, under, at, inner, block); Walk(b.Right, f, asking, under, at, inner, block); break;
                case PathExpr p: foreach (var seg in p.Segs) if (seg is IndexSeg ix) foreach (var k in ix.Keys) Walk(k, f, asking, under, at, inner, block); break;
                case CallExpr { IsAggregate: true } c:
                    if (asking != null && _tables.ContainsKey(asking) && ReadsAsking(c))
                    {
                        var key = (Under(asking), Plain(f.Slice(c)));
                        if (!written.TryGetValue(key, out var places)) written[key] = places = [];
                        places.Add((at, inner, block));
                        break;
                    }
                    var rows = RowsOf(c, under);
                    foreach (var a in c.Args) Walk(a, f, rows, under, at, inner, block);
                    if (c.Arg is not PathExpr { Segs: [NameSeg] }) Walk(c.Arg, f, rows, under, at, inner, block);
                    Walk(c.Where, f, rows, under, at, inner, block);
                    break;
                case CallExpr c:
                    foreach (var a in c.Args) Walk(a, f, asking, under, at, inner, block);
                    Walk(c.Arg, f, asking, under, at, inner, block);
                    break;
            }
        }
        foreach (var v in Decl.Values) Walk(v.Formula.Root, v.Formula, null, null, v.At, 0, null);
        foreach (var c in Decl.Checks) Walk(c.Formula.Root, c.Formula, null, null, c.At, 0, null);
        foreach (var d in Decl.Tables)
        {
            if (!_tables.ContainsKey(d.Name)) continue;
            string? own = d.IsPivot ? d.Where == null && d.Around == null ? d.SourceTable : null : d.Name;
            // (A column's formula is asked of each row of its table: one that is such an aggregate alone is its name.
            // Of a pivot too, whose row asks what is written under it: `col 件数 = count(logs where during this)`.)
            string? asks = d.Name;
            foreach (var c in d.Cols.Where(c => c.For == null && c.ByPart == null && c.Formula != null))
            {
                // (`any(…)` and `all(…)` are read as a count against nought, written as the call.)
                var call = c.Formula!.Root switch
                {
                    CallExpr { IsAggregate: true } alone => alone,
                    BinaryExpr { Left: CallExpr { IsAggregate: true } counted, Right: NumberLit { Value: 0 } } said when said.Start == counted.Start => counted,
                    _ => null,
                };
                if (call != null && ReadsAsking(call) && Plain(c.Formula.Slice(call)) == Plain(c.Formula.Text))
                {
                    columns.TryAdd((Under(d.Name), Plain(c.Formula.Text)), c);
                    continue;
                }
                Walk(c.Formula!.Root, c.Formula, asks, own, c.At, 0, d);
            }
            foreach (var c in d.Checks) Walk(c.Formula.Root, c.Formula, asks, own, c.At, 0, d);
        }
        foreach (var page in Decl.Pages)
            foreach (var text in page.Texts)
            {
                var lines = text.Text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    // (`after this`, `same 元`: the row that asks is read without a `this.` too.)
                    if (!lines[i].Contains("this", StringComparison.Ordinal) && !lines[i].Contains(" same ", StringComparison.Ordinal)) continue;
                    foreach (Match quote in Regex.Matches(lines[i], @"\{\{(.*?)\}\}"))
                    {
                        Formula f;
                        try { f = ExprParser.Parse(Regex.Replace(Regex.Replace(quote.Groups[1].Value.Trim(), @"^check\s+", ""), "\\s+show(\\s+(\"[^\"]*\"|`(?:[^`]|``)*`))?$", "")); }
                        catch (SyntaxException) { continue; }
                        Walk(f.Root, f, null, null, text.At, 1 + i, null);
                    }
                }
            }
        string Lines(IEnumerable<(Statement At, int Inner, TableDecl? Block)> of)
        {
            var at = of.Select(p => LineOf(p.At) + p.Inner).Distinct().Order().ToList();
            return $"{(at.Count == 1 ? "line" : "lines")} {string.Join(", ", at.Take(MostLinesSaid))}{(at.Count > MostLinesSaid ? $" and {at.Count - MostLinesSaid} more" : "")}";
        }
        int told = 0;
        foreach (var ((table, asked), places) in written.OrderBy(w => w.Value.Min(p => LineOf(p.At) + p.Inner)))
        {
            Diagnostic said;
            if (columns.TryGetValue((table, asked), out var column))
                said = new Diagnostic("SR294", Severity.Info, $"`{asked}` is written out ({Lines(places)}), and '{table}' has a column that is that very formula, "
                    + $"'{column.Name}' ({WrittenAt(column.At)}): say it by that name, of a row of '{table}'", 0);
            else
            {
                // (Not of copies that all stand among the lines of one table: those are read and changed together.)
                if (places.Count < 2 || places[0].Block is { } one && places.All(p => ReferenceEquals(p.Block, one))) continue;
                // (A condition, `any(…)`, is named as a `subset`: led by `col NAME = any(…)`, with the subset in brackets
                // after it, the column was written, and refused. Soro-Lab r124, DESIGN.md §11.426.)
                bool condition = Regex.IsMatch(asked, @"^(?:any|none|all)\s*\(");
                said = new Diagnostic("SR294", Severity.Info, $"`{asked}` is written out {places.Count} times ({Lines(places)}), each time of a row of '{table}': "
                    + "a copy changed alone gives those rows another answer. "
                    + (condition ? $"Name it under '{table}', a condition of its rows, `subset NAME where {asked}`, "
                        : $"Name it among the columns of '{table}', `col NAME = {asked}` (`hidden col` where it is not to be shown), ")
                    + $"and say `NAME` (`{table} where NAME`, `all({table} where …, NAME)`); "
                    + "the rows of a table made of its rows, a mark of them, have the column too", 0);
            }
            if (told++ >= 6) break;
            var first = places.MinBy(p => LineOf(p.At) + p.Inner);
            lock (_said) _said.Add((first.At, first.Inner, said));
        }
    }
}
