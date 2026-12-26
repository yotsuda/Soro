using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// `count(BITS注記 where last(id before this same 元) = 所属)` came to 0, of 254 rows that all had it so: where a row of the
// subset BITS注記 is read, an aggregate that names no table goes over the rows of BITS注記 (the table asked is the table,
// DESIGN.md §11.359), not one of which has an `id`; the id of the line before in its file is `last(logs.id before this
// same 元)`. Nothing was wrong to say, and a nought that could be believed came back: in a page, `{{ check count(…) = 0
// }}` of it is a ✓ of nothing. An aggregate or a window over the rows of a subset, of a column that is empty on every
// one of them and is not empty in the table the subset is of, comes to nothing whatever row asks: told where it is
// written, with the formula of all the rows. Of subsets of no more than a hundred thousand rows (each cell of the
// column is read, to the first that holds something). Soro-Lab r125, DESIGN.md §11.428. SR323.
public sealed partial class Workbook
{
    // What is said of a formula, one for each such aggregate (two at most). `under`: the table whose rows are read where
    // the formula stands, null where no row is.
    internal IEnumerable<string> EmptyAmong(Formula f, TableData? under)
    {
        var told = new List<string>();
        Walk(f.Root, under);
        return told;

        void Walk(Expr? e, TableData? rows)
        {
            switch (e)
            {
                case UnaryExpr u: Walk(u.Operand, rows); break;
                case MemberExpr m: Walk(m.Of, rows); break;
                case BinaryExpr b: Walk(b.Left, rows); Walk(b.Right, rows); break;
                case PathExpr p:
                    foreach (var seg in p.Segs) if (seg is IndexSeg ix) foreach (var k in ix.Keys) Walk(k, rows);
                    break;
                case CallExpr { IsAggregate: true } c:
                    var over = rows;
                    Column? read = null;
                    bool named = false;
                    if (c.Arg is PathExpr { Segs: [NameSeg head, ..] segs } && !Valued(rows?.Find(head.Name)) && _tables.TryGetValue(head.Name, out var t))
                    {
                        (over, named) = (t, true);
                        if (segs is [_, NameSeg column]) read = t.Find(column.Name);
                    }
                    else if (c.Arg is PathExpr { Segs: [NameSeg only] }) read = rows?.Find(only.Name);
                    // (Or a formula of one column of those rows, `last(id ?? empty …)`, `max(id + 0)`: what it reads there is
                    // as empty, and two letters more left the nought unsaid again. Code review of 2026-12-24, 8.)
                    // (Of several columns too, `max(id ?? other)`, when each is as empty; and of a subset named within the
                    // formula, `last(注記.id ?? empty)`, which was said written `max(注記.id)` and unsaid with `?? empty` after
                    // it. Code review of 2026-12-26.)
                    bool formed = false;
                    List<Column> reads = read != null ? [read] : [];
                    if (read == null && !named && c.Arg is not (null or PathExpr) && ColumnsRead(c.Arg).Distinct().ToList() is { Count: > 0 } all && all.All(r => r.Name.Length > 0))
                    {
                        var of = all.Select(r => r.Table).Distinct().ToList() is [var one] ? one : "";
                        var from = of == null ? rows : of.Length > 0 && !Valued(rows?.Find(of)) && _tables.TryGetValue(of, out var said) ? said : null;
                        if (from != null && all.Select(r => from.Find(r.Name)).ToList() is var found && found.All(column => column != null))
                            (over, named, reads, formed) = (from, of != null, found!, true);
                    }
                    // (Not how many of a subset named have one, `count(注記.id) = 0`: none is a number, and may be the claim.)
                    if (told.Count < 2 && reads.Count > 0 && reads.All(Valued) && !(named && c.Name is "count" or "countDistinct") && over is { Decl.Subset: true, Built: true, RowCount: > 0 and <= 100_000 } && Said(c, over, reads, named, formed) is { } it) told.Add(it);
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

        // The columns a formula reads of the row it stands on, by their names alone: not those of an aggregate within it,
        // whose rows are its own.
        // (`Table`: the table a column is named with, `注記.id`; null: by its name alone. A name of no letters: something
        // else is read, of which nothing is said.)
        static IEnumerable<(string? Table, string Name)> ColumnsRead(Expr? e) => e switch
        {
            PathExpr { Segs: [NameSeg { Name: var name }] } when name != This => [(null, name)],
            PathExpr { Segs: [NameSeg { Name: var table }, NameSeg { Name: var name }] } when table != This => [(table, name)],
            PathExpr => [(null, "")],
            UnaryExpr u => ColumnsRead(u.Operand),
            BinaryExpr b => ColumnsRead(b.Left).Concat(ColumnsRead(b.Right)),
            MemberExpr m => ColumnsRead(m.Of),
            CallExpr { IsAggregate: true } => [(null, "")],
            CallExpr call => call.Args.SelectMany(ColumnsRead).Concat(ColumnsRead(call.Arg)),
            _ => [],
        };

        string? Said(CallExpr c, TableData over, List<Column> reads, bool named, bool formed)
        {
            Note(over.Rows);
            foreach (var column in reads)
                for (int row = 0; row < over.RowCount; row++) if (Read(over, row, column) is not EmptyValue) return null;
            var read = reads[0];
            var whole = CountedAlong(over);
            if (ReferenceEquals(whole, over) || !whole.Built) return null;
            var theirs = reads.Select(column => whole.Find(column.Name)).ToList();
            if (theirs.Any(column => column == null)) return null;
            Note(whole.Rows);
            int have = 0;
            for (int row = 0; row < whole.RowCount; row++) if (theirs.Any(column => Read(whole, row, column!) is not EmptyValue)) have++;
            // (Empty in the whole table too: a column nothing is in, which is said of the column.)
            if (have == 0) return null;
            string written = f.Slice(c), call = Regex.Replace(written, @"\s+", " ").Trim();
            int at = c.Arg!.Start - c.Start;
            string? all = formed ? null : !named ? AggregateOfAll(written, c, whole.Name)
                : at >= 0 && at + over.Name.Length <= written.Length ? written[..at] + whole.Name + written[(at + over.Name.Length)..] : null;
            string columns = reads.Count == 1 ? $"'{read.Name}' is" : string.Join(", ", reads.Take(reads.Count - 1).Select(column => $"'{column.Name}'")) + $" and '{reads[^1].Name}' are";
            return $"`{call}` goes over the rows of '{over.Name}'{(named ? "" : ", whose row is read where it stands")}, and {columns} empty on "
                + (over.RowCount == 1 ? "its one row" : over.RowCount == 2 ? "both of them" : $"each of the {over.RowCount:#,0}")
                + $": {(formed ? "what it is made of there is empty" : "it comes to nothing")}, whatever row asks. '{whole.Name}', which '{over.Name}' is rows of, has {(reads.Count == 1 ? "one" : "some")} on {have:#,0} {(have == 1 ? "row" : "rows")}"
                + (all != null ? $": over all of its rows, `{Regex.Replace(all, @"\s+", " ").Trim()}`"
                    : formed ? $": over all of its rows, the {(reads.Count == 1 ? "column" : "columns")} by the table's name, {string.Join(", ", reads.Select(column => $"`{whole.Name}.{column.Name}`"))}" : "");
        }
    }

    // Of a question of the rows of a subset, `SUBSET where …`, `SUBSET show NAME = …`: its condition and what it shows,
    // read on the rows of the subset.
    IEnumerable<string> EmptyAmongAsked(TableData t, Question asked)
    {
        if (!t.Decl.Subset || asked.Rows is not var (_, show, condition)) return [];
        var told = new List<string>();
        void Of(string? part)
        {
            if (string.IsNullOrWhiteSpace(part)) return;
            try { told.AddRange(EmptyAmong(ExprParser.Parse(part), t)); }
            catch (SyntaxException) { }
        }
        Of(condition);
        if (show != null) foreach (var part in TopLevelParts(show)) Of(Regex.Replace(part.Trim(), @"^[\p{L}_][\p{L}\p{Nd}_]*\s*=(?!=)\s*", ""));
        return told.Distinct().Take(2);
    }

    // Where a book writes such an aggregate: a value, a check, a column, a column of a pivot of a subset's rows, a quote
    // of a page.
    void SayEmptyAmong()
    {
        int told = 0;
        void Tell(Formula f, TableData? under, Statement at, int inner)
        {
            foreach (var note in EmptyAmong(f, under))
                if (told++ < 6) lock (_said) _said.Add((at, inner, new Diagnostic("SR323", Severity.Warning, note, 0)));
        }
        foreach (var v in Decl.Values) Tell(v.Formula, null, v.At, 0);
        foreach (var c in Decl.Checks) Tell(c.Formula, null, c.At, 0);
        foreach (var d in Decl.Tables)
        {
            if (d.IsCompare || !_tables.TryGetValue(d.Name, out var t) || !t.Built) continue;
            // (A pivot's columns are of the rows behind each of its rows: those of the table it is made from.)
            var rows = !d.IsPivot ? t : d.SourceTable != null && _tables.TryGetValue(d.SourceTable, out var from) ? from : null;
            foreach (var c in d.Cols.Where(c => c.For == null && c.ByPart == null && c.Formula != null)) Tell(c.Formula!, rows, c.At, 0);
            foreach (var c in d.Checks) Tell(c.Formula, rows, c.At, 0);
            // (And the rows a mark is of, `mark where …` under a table, and those a table keeps of another, `where …`: conditions read on
            // rows as any. Code review of 2026-12-24, 8.)
            foreach (var m in d.Marks) if (m.Condition is { } starred && !d.IsPivot) Tell(starred, t, m.At, 0);
            if (d is { Where: { } keeps, SourceTable: { } of, Subset: false } && d.Joins.Count == 0 && _tables.TryGetValue(of, out var kept)) Tell(keeps, kept, d.WhereAt ?? d.At, 0);
        }
        foreach (var page in Decl.Pages)
            foreach (var text in page.Texts)
            {
                bool block = false;
                var lines = text.Text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].TrimStart().StartsWith("~~~", StringComparison.Ordinal) || lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal)) { block = !block; continue; }
                    if (block || !lines[i].Contains("{{", StringComparison.Ordinal)) continue;
                    foreach (Match quote in Regex.Matches(lines[i], @"\{\{(.*?)\}\}"))
                    {
                        Formula f;
                        try { f = ExprParser.Parse(Regex.Replace(Regex.Replace(quote.Groups[1].Value.Trim(), @"^check\s+", ""), "\\s+show(\\s+(\"[^\"]*\"|`(?:[^`]|``)*`))?$", "")); }
                        catch (SyntaxException) { continue; }
                        Tell(f, null, text.At, 1 + i);
                    }
                }
            }
    }
}
