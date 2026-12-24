using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// `same K` asked by a row of a pair that is of more than one K. `pair downloadEpisodes from downloadFailed`, `run began
// to ended gap 10min`, and under it `col recovered = first(downloaded after this within 2min same file)`: a failure was
// written by two processes into two files in the same minutes, the run began in one file and ended in the other, and
// `same file` kept the rows of the file it began in. Whether the download of the other file recovered was never looked
// at, and `check all(downloadEpisodes, recovered is not empty)` was a ✓ (Soro-Lab r129). A row of a pair has the
// columns of the row that begins it, so `same K` there is that row's K: right where every row of the pair is of one K
// (`by K`, or the data has it so), and where it is not, a claim of the part is read as one of the whole. Told by the
// data alone, where some row of the pair is of more than one: of a run, the rows it is made of; of a start and an end,
// the two rows. Not of `end … = next` nor of a `gap`, whose other end is the next row, not a part of this one; not of
// a K the pair is `by`, nor of a column of the pair's own; not of `same K` after a row named (`after this.ended same
// K`: of that row). DESIGN.md §11.434. SR326.
public sealed partial class Workbook
{
    static bool MaySaySame(string text) => text.Contains(" same ", StringComparison.Ordinal);

    // The pair whose rows a table's rows are: a pair, a subset of one, a table that keeps rows of one.
    TableDecl? PairBehind(string? name)
    {
        for (int depth = 0; name != null && depth < 8; depth++)
        {
            if (Decl.Tables.FirstOrDefault(d => d.Name == name) is not { } d) return null;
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
            if (key.StartsWith(BookParser.KeyedBy, StringComparison.Ordinal) || pair.PairBy.Contains(key) || pair.Cols.Any(col => col.Name == key && col.For == null)
                || pair.PairEndsAtNext || pair.PairGap != null || pair.SourceTable is not { } from || !_tables.TryGetValue(from, out var source) || source.Find(key) == null
                || !_tables.TryGetValue(pair.Name, out var t) || !t.Built || t.RowCount is 0 or > 100_000) return null;
            string k = BookParser.Said(key), written = Regex.Replace(f.Slice(c), @"\s+", " ").Trim(), ends, apart, how;
            if (pair.PairRun is var (began, ended, _, _))
            {
                ends = ended;
                apart = $"countDistinct({from}.{k} during this{(pair.PairBy.Count > 0 ? " same " + string.Join(", ", pair.PairBy.Select(BookParser.Said)) : "")}) > 1";
                how = $"the rows of '{from}' it is made of hold more than one {k}";
            }
            else if (pair is { PairStart: var (start, _, _), PairEnd: var (end, _, _) })
            {
                ends = end;
                apart = $"{end} is not empty and {start}.{k} != {end}.{k}";
                how = $"the row that ends it holds another {k} than the row that begins it";
            }
            else return null;
            lock (_units)
            {
                _asked = true;
                return Made(new LeafKey("same of one end", (written, key), pair.Name), new Green(written, key, pair.Name), () =>
                {
                    if (Evaluate($"count({pair.Name} where {apart})") is not NumberValue { N: > 0 and var n } || Evaluate($"count({pair.Name})") is not NumberValue { N: var all }
                        || Evaluate($"first({pair.Name} where {apart})") is not RowValue first) return null;
                    string by = string.Join(", ", pair.PairBy.Select(BookParser.Said).Append(k));
                    return $"`same {k}` in `{written}` is of the row that asks, a row of '{pair.Name}', and a row of a pair has the {k} of the row that begins it: "
                        + $"on {n:#,0} of its {all:#,0} rows {how} (the first, the row at {PlaceName(t, first.Row) ?? RowLabel(t, first.Row)}). "
                        + $"There the rows of that one {k} are kept, and nothing is asked of the others. "
                        + $"A row for each {k}: `by {by}` under `pair {pair.Name}`. Of the row that ends it: `where {k} = this.{ends}.{k}` in place of `same {k}`";
                });
            }
        }
    }

    // Of a question: of the rows of a pair it lists (what it shows, what it keeps them by), or of a formula.
    IEnumerable<string> SameOfOneEndBy(string question)
    {
        if (!MaySaySame(question)) return [];
        var told = new List<string>();
        void Of(string? part, TableDecl? asker)
        {
            if (string.IsNullOrWhiteSpace(part)) return;
            try { told.AddRange(SameOfOneEnd(ExprParser.Parse(part.Trim()), asker)); }
            catch (SyntaxException) { }
        }
        if (RowParts(SortTop(question).Asked) is var (listed, show, condition) && _tables.ContainsKey(listed))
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
                Tell(SameOfOneEndBy(quoted), at, line);
    }
}
