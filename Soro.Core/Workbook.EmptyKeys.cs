using Soro.Syntax;

namespace Soro;

// A condition whose `by` asks with an empty key: `all(BITS検査, any(成功DL after this within 5s same 元, wc))`, wc a column
// `find` fills on the lines of another writer alone. `same wc` is "the wc of the row that asks", those rows have none, and
// the rows it is held against are the ones with none too: the claim came to false of 250 rows of 250 with nothing said.
// All of them being so, it was seen; of a few, it is a count or a ✗ that looks like any other. Told of what comes to
// true or false alone (the condition of `all` and `any`, of an aggregate, of a subset): in a column the row stands there
// to be seen. And of a column read by a pattern alone, whose empty cell is a row of another kind, as SR313 is. Silent
// once the condition says `wc is not empty`, or the key is `wc ?? "…"`. Soro-Lab r105, DESIGN.md §11.397. SR314.
public sealed partial class Workbook
{
    void SayEmptyKeys()
    {
        int told = 0;
        void Look(Formula? f, Statement at, string? under, int inner = 0)
        {
            if (f == null || !MayAskEmpty(f.Text)) return;
            foreach (var said in EmptyKeysIn(f, under))
                if (told++ < 6) lock (_said) _said.Add((at, inner, new Diagnostic("SR314", Severity.Warning, said, 0)));
        }
        foreach (var v in Decl.Values) Look(v.Formula, v.At, null);
        foreach (var c in Decl.Checks) Look(c.Formula, c.At, null);
        foreach (var d in Decl.Tables)
        {
            if (d.IsCompare || !_tables.ContainsKey(d.Name)) continue;
            foreach (var c in d.Cols.Where(c => c.For == null && c.ByPart == null && c.Formula != null)) Look(c.Formula, c.At, c.Subset ? d.Name : null);
            foreach (var c in d.Checks) Look(c.Formula, c.At, null);
            foreach (var m in d.Marks) if (!d.IsPivot) Look(m.Condition, m.At, d.Name);
        }
        foreach (var page in Decl.Pages)
            foreach (var (quoted, at, line) in QuotedIn(page, MayAskEmpty))
                foreach (var said in EmptyKeysBy(Question.AsRead(quoted)))
                    if (told++ < 6) lock (_said) _said.Add((at, line, new Diagnostic("SR314", Severity.Warning, said, 0)));
    }

    static bool MayAskEmpty(string text) => text.Contains("same ", StringComparison.Ordinal);

    // What is said of a question: of the rows it lists, or of a formula.
    IEnumerable<string> EmptyKeysBy(Question asked)
    {
        string question = asked.Text;
        if (!MayAskEmpty(question)) return [];
        try
        {
            if (asked.Rows is (var listed, _, { } keeps) && _tables.ContainsKey(listed)) return EmptyKeysIn(ExprParser.Parse(keeps), listed);
            return EmptyKeysIn(ExprParser.Parse(System.Text.RegularExpressions.Regex.Replace(question, "\\s+show(\\s+(\"[^\"]*\"|`(?:[^`]|``)*`))?\\s*$", "")), null);
        }
        catch (SyntaxException) { return []; }
    }

    // Of a formula, each condition of the rows of a table in it. (`under`: the formula is itself one, of that table.)
    List<string> EmptyKeysIn(Formula f, string? under)
    {
        var found = new List<string>();
        void Condition(Expr? where, string table)
        {
            if (where == null) return;
            var parts = Each(where).ToList();
            foreach (var part in parts)
                foreach (var asks in Asking(part))
                    // (Of the row that asks: not the K of another it names, `after this.終了 same K`. DESIGN.md §11.415.)
                    foreach (var key in asks.By.Where((_, b) => asks.ByOf?[b] == null))
                        if (EmptyKey(f, table, key, [.. parts.Where(p => !ReferenceEquals(p, part))]) is { } said && !found.Contains(said)) found.Add(said);
        }
        void Walk(Expr? e)
        {
            switch (e)
            {
                case UnaryExpr u: Walk(u.Operand); break;
                case MemberExpr m: Walk(m.Of); break;
                case BinaryExpr b: Walk(b.Left); Walk(b.Right); break;
                case CallExpr c:
                    foreach (var a in c.Args) Walk(a);
                    Walk(c.Arg);
                    Walk(c.Where);
                    if (c is { IsAggregate: true, IsWindow: false, By.Count: 0, Arg: PathExpr { Segs: [NameSeg named, ..] } } && _tables.ContainsKey(named.Name)) Condition(c.Where, named.Name);
                    break;
            }
        }
        if (under != null) Condition(f.Root, under);
        Walk(f.Root);
        return found;

        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and" } both ? Each(both.Left).Concat(Each(both.Right)) : [e];

        // The aggregates with a `same` that the row of the condition itself asks: not what one of them asks of its own rows.
        static IEnumerable<CallExpr> Asking(Expr? e) => e switch
        {
            UnaryExpr u => Asking(u.Operand),
            MemberExpr m => Asking(m.Of),
            BinaryExpr b => Asking(b.Left).Concat(Asking(b.Right)),
            CallExpr { IsAggregate: true, IsWindow: false, By.Count: > 0 } c => [c],
            CallExpr { IsAggregate: false } c => c.Args.SelectMany(Asking),
            _ => [],
        };
    }

    // How many of the rows a condition is asked of hold nothing in a key of its `same`. (`others`: the parts of the condition
    // beside the one that asks: a row they do not keep comes to the same whatever is asked of it.)
    string? EmptyKey(Formula f, string table, string key, List<Expr> others)
    {
        var t = _tables[table];
        if (RowsOf(t).Kind != RowKind.Plain || t.Find(key) == null || !ReadByPattern(t, new PathExpr([new NameSeg(key)], 0, 0)) || others.Any(SaysThis)) return null;
        string kept = string.Join(" and ", others.Select(o => f.Slice(o).Trim()));
        // (Kept with what it read, as SR313's counts are.)
        lock (_units)
        {
            _asked = true;
            return Made(new LeafKey("empty keys", (kept, key), table), new Green(kept, key, table), () =>
            {
                string said = BookParser.Said(key);
                // (The words of time come after the conditions, with no `and`.)
                long? Count(params string[] more)
                {
                    string where = string.Join(" and ", others.Where(o => !ExprParser.OfTime(o)).Select(o => f.Slice(o).Trim()).Concat(more).Select(c => $"({c})"));
                    string when = string.Concat(others.Where(ExprParser.OfTime).Select(o => " " + f.Slice(o).Trim()));
                    return Evaluate($"count({table}{(where.Length > 0 ? " where " + where : "")}{when})") is NumberValue { N: var n } ? (long)n : null;
                }
                if (Count() is not (> 0 and var all) || Count($"{said} is empty") is not (> 0 and var empty)) return null;
                return $"`same {said}` holds the rows against the {said} of the row that asks, and of the {all:#,0} rows of '{table}' that ask{(kept.Length > 0 ? $" (`{kept}`)" : "")}, {(empty == all ? "none has" : $"{empty:#,0} have no")} {said}: "
                    + $"such a row is alike only to rows with no {said} either, so what is asked of it is likely not what is meant. Ask it of the rows that have one, `{said} is not empty`, or leave `{said}` out of the `same`";
            });
        }
    }
}
