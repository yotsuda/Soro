using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// `same K` asked by a row of a pair whose two ends are of different K. A row of a pair of a `start` and an `end` has the
// columns of the row that begins it, so `same K` there is that row's K: right where the row that ends it has the same
// (`by K`, or the data has it so), and where it does not, what is asked after it ended (`first(T after this same
// file)`) is asked of the file it began in, and a claim of the part is read as one of the whole. Told by the data alone,
// where on some row of the pair the two differ. Not of `end … = next` nor of a `gap`, whose other end is the next row,
// not a part of this one; not of a K the pair is `by`, nor of a column of the pair's own; not of `same K` after a row
// named (`after this.ended same K`: of that row). (A row of a pair of runs has no column but what it is `by` and what
// it calculates: there `same K` of another K is no name. Workbook.RunRows.) Soro-Lab r129, DESIGN.md §11.434. SR326.
public sealed partial class Workbook
{
    static bool MaySaySame(string text) => text.Contains(" same ", StringComparison.Ordinal);

    // The pair whose rows a table's rows are: a pair, a subset of one, a table that keeps rows of one.
    TableDecl? PairBehind(string? name)
    {
        for (int depth = 0; name != null && depth < 8; depth++)
        {
            if (Decl.Tables.FirstOrDefault(d => d.Name == name) is not { } d) return null;
            // (The pair as the book wrote it: of one with a `where`, the pair with every row, which says what begins and
            // ends a row. It was looked for by `IsPair` among the tables written, where a pair with a `where` is none, and
            // nothing was said of one. DESIGN.md §11.468.)
            if (PairWritten(d) is { } pair) return pair;
            if (d.IsPair) return d;
            if (d.IsPivot || d.IsCompare || d.Joins.Count > 0) return null;
            name = d.SourceTable;
        }
        return null;
    }

    // What is said of a formula. `asker`: the pair whose row is the one that asks where the formula stands, null where
    // none is.
    internal List<string> SameOfOneEnd(Formula f, TableDecl? asker)
    {
        var told = new List<string>();
        if (!MaySaySame(f.Text)) return told;
        Walk(f.Root, asker);
        return told;

        void Walk(Expr? e, TableDecl? rows)
        {
            switch (e)
            {
                case UnaryExpr u: Walk(u.Operand, rows); break;
                case MemberExpr m: Walk(m.Of, rows); break;
                case BinaryExpr b: Walk(b.Left, rows); Walk(b.Right, rows); break;
                case CallExpr { IsAggregate: true } c:
                    if (rows != null && !c.IsWindow)
                        for (int b = 0; b < c.By.Count && told.Count < 2; b++)
                            if (c.ByOf?[b] == null && Said(c, c.By[b], rows) is { } said && !told.Contains(said)) told.Add(said);
                    // (Within it, the row that asks is one of the rows it goes over.)
                    var over = c.Arg is PathExpr { Segs: [NameSeg head, ..] } && _tables.ContainsKey(head.Name) ? PairBehind(head.Name) : c.Arg is null or PathExpr ? rows : null;
                    foreach (var a in c.Args) Walk(a, over);
                    if (c.Arg is not PathExpr) Walk(c.Arg, over);
                    Walk(c.Where, over);
                    break;
                case CallExpr c:
                    foreach (var a in c.Args) Walk(a, rows);
                    Walk(c.Arg, rows);
                    break;
            }
        }

        string? Said(CallExpr c, string key, TableDecl pair)
        {
            // (Of a pair with a `where`: its name, its rows and the columns written under it are those of the rows kept.)
            var rows = pair.KeptAs is { } kept && Decl.Tables.FirstOrDefault(d => d.Name == kept) is { } written0 ? written0 : pair;
            if (key.StartsWith(BookParser.KeyedBy, StringComparison.Ordinal) || pair.PairBy.Contains(key) || pair.Cols.Concat(rows.Cols).Any(col => col.Name == key && col.For == null)
                || pair.PairEndsAtNext || pair.PairGap != null || pair.PairRun != null || pair is not { PairStart: var (start, _, _), PairEnd: var (end, _, _) }
                || pair.SourceTable is not { } from || !_tables.TryGetValue(from, out var source) || source.Find(key) == null
                || !_tables.TryGetValue(rows.Name, out var t) || !t.Built || t.RowCount is 0 or > 100_000) return null;
            string k = BookParser.Said(key), written = Regex.Replace(f.Slice(c), @"\s+", " ").Trim();
            string apart = $"{end} is not empty and {start}.{k} != {end}.{k}";
            lock (_units)
            {
                _asked = true;
                return Made(new LeafKey("same of one end", (written, key), rows.Name), new Green(written, key, rows.Name), () =>
                {
                    if (Evaluate($"count({rows.Name} where {apart})") is not NumberValue { N: > 0 and var n } || Evaluate($"count({rows.Name})") is not NumberValue { N: var all }
                        || Evaluate($"first({rows.Name} where {apart})") is not RowValue first) return null;
                    return $"`same {k}` in `{written}` is of the row that asks, a row of '{rows.Name}', and a row of a pair has the {k} of the row that begins it: "
                        + $"on {n:#,0} of its {all:#,0} rows the row that ends it holds another {k} (the first, the row at {PlaceName(t, first.Row) ?? RowLabel(t, first.Row)}). "
                        + $"There the rows of the {k} it began in are kept, and nothing is asked of the one it ended in: of that one, `where {k} = this.{end}.{k}` in place of `same {k}`";
                });
            }
        }
    }

    // Of a question: of the rows of a pair it lists (what it shows, what it keeps them by), or of a formula.
    IEnumerable<string> SameOfOneEndBy(Question asked)
    {
        string question = asked.Text;
        if (!MaySaySame(question)) return [];
        var told = new List<string>();
        void Of(string? part, TableDecl? asker)
        {
            if (string.IsNullOrWhiteSpace(part)) return;
            try { told.AddRange(SameOfOneEnd(ExprParser.Parse(part.Trim()), asker)); }
            catch (SyntaxException) { }
        }
        if (asked.Rows is var (listed, show, condition) && _tables.ContainsKey(listed))
        {
            if (PairBehind(listed) is not { } pair) return [];
            Of(condition, pair);
            if (show != null) foreach (var part in TopLevelParts(show)) Of(Regex.Replace(part.Trim(), @"^[\p{L}_][\p{L}\p{Nd}_]*\s*=(?!=)\s*", ""), pair);
        }
        else Of(Regex.Replace(question, "\\s+show(\\s+(\"[^\"]*\"|`(?:[^`]|``)*`))?\\s*$", ""), null);
        return told.Distinct().Take(2);
    }

    // Where a book writes one: a column or a check under a pair (or a table of its rows), a value, a check, a quote of a page.
    void SaySameOfOneEnd()
    {
        int told = 0;
        void Tell(IEnumerable<string> notes, Statement at, int inner)
        {
            foreach (var note in notes)
                if (told++ < 6) lock (_said) _said.Add((at, inner, new Diagnostic("SR326", Severity.Warning, note, 0)));
        }
        foreach (var v in Decl.Values) Tell(SameOfOneEnd(v.Formula, null), v.At, 0);
        foreach (var c in Decl.Checks) Tell(SameOfOneEnd(c.Formula, null), c.At, 0);
        foreach (var d in Decl.Tables)
        {
            if (d.IsCompare || d.IsPivot || !_tables.TryGetValue(d.Name, out var t) || !t.Built) continue;
            var pair = PairBehind(d.Name);
            foreach (var c in d.Cols.Where(c => c.For == null && c.ByPart == null && c.Formula != null)) Tell(SameOfOneEnd(c.Formula!, pair), c.At, 0);
            foreach (var c in d.Checks) Tell(SameOfOneEnd(c.Formula, pair), c.At, 0);
        }
        foreach (var page in Decl.Pages)
            foreach (var (quoted, at, line) in QuotedIn(page, MaySaySame))
                Tell(SameOfOneEndBy(Question.AsRead(quoted)), at, line);
    }
}
