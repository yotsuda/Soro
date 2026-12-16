using Soro.Syntax;

namespace Soro;

// A name read as a column nobody wrote. A pair and a pivot put columns into the table they are made from (the times a
// pair's rows begin and end, what a pivot's `rows` calculate): not shown there, but columns of it by their names. In
// `count(TABLE where … NAME …)` a name is a column of TABLE first, and of the row that asks only where TABLE has none
// of it: so `count(実行 where timeStamp < 開始)` in a column of a table with a `開始` of its own counted against the
// `開始` that `pair ジョブ from 実行` had put into 実行, empty on nearly every row, and came to 0 where 64 was right,
// with nothing said. Whoever writes a pair later changes what such a formula elsewhere means. (Soro-Lab r48,
// DESIGN.md §11.254.) Said where it is so, with the way to say either: the name with its table before it.
public sealed partial class Workbook
{
    void SayShadowed()
    {
        foreach (var decl in Decl.Tables)
        {
            if (FindTable(decl.Name) is not { } asking) continue;
            foreach (var col in decl.Cols)
            {
                if (col.Formula is not { } formula || decl.ForPivots.Any(p => ReferenceEquals(p.Col, col))) continue;
                var said = new HashSet<(string Table, string Name)>();
                Look(formula.Root);

                void Look(Expr? e)
                {
                    switch (e)
                    {
                        case UnaryExpr u: Look(u.Operand); break;
                        case BinaryExpr b: Look(b.Left); Look(b.Right); break;
                        case MemberExpr m: Look(m.Of); break;
                        case PathExpr p:
                            foreach (var seg in p.Segs.OfType<IndexSeg>()) foreach (var key in seg.Keys) Look(key);
                            break;
                        case CallExpr c:
                            foreach (var a in c.Args) Look(a);
                            Look(c.Last);
                            // (The rows of another table, kept by a condition: the names in it are that table's first.)
                            if (c.IsAggregate && c.Where != null && c.Arg is PathExpr { Segs: [NameSeg of, ..] } && of.Name != decl.Name
                                && _tables.TryGetValue(of.Name, out var looked) && asking.Lookup(of.Name) == null)
                                Names(c.Where, looked, c);
                            else { Look(c.Arg); Look(c.Where); }
                            break;
                    }
                }

                // The names a condition says alone (`開始`, `開始.date`; not `実行.開始`), but in a count of other rows within it.
                void Names(Expr? e, TableData looked, CallExpr within)
                {
                    switch (e)
                    {
                        case UnaryExpr u: Names(u.Operand, looked, within); break;
                        case BinaryExpr b: Names(b.Left, looked, within); Names(b.Right, looked, within); break;
                        case MemberExpr m: Names(m.Of, looked, within); break;
                        case CallExpr c when c.IsAggregate && c.Arg is PathExpr { Segs: [NameSeg other, ..] } && _tables.ContainsKey(other.Name): Look(c); break;
                        case CallExpr c:
                            foreach (var a in c.Args) Names(a, looked, within);
                            Names(c.Arg, looked, within); Names(c.Where, looked, within); Names(c.Last, looked, within);
                            break;
                        case PathExpr { Segs: [NameSeg name, ..] }:
                            if (looked.Lookup(name.Name) is { Decl: { } made } && looked.Decl.ForPivots.FirstOrDefault(p => ReferenceEquals(p.Col, made)).Pivot is { } maker
                                && asking.Lookup(name.Name) != null && said.Add((looked.Name, name.Name)))
                            {
                                string kind = _tables.TryGetValue(maker, out var by) && by.Decl.IsPair ? "pair" : "pivot";
                                Say(new Diagnostic("SR275", Severity.Warning,
                                    $"`{name.Name}` in `{Short(formula.Slice(within))}` (the column '{col.Name}') is read as a column of '{looked.Name}': the one `{kind} {maker}` puts there (not shown), not the `{name.Name}` of this row of '{decl.Name}'. Among the rows of '{looked.Name}' a name is a column of '{looked.Name}' first. For this row's, write `{decl.Name}.{name.Name}`; for the other, `{looked.Name}.{name.Name}`", 0, decl.Name), col.At);
                            }
                            break;
                    }
                }
            }
        }

        static string Short(string text) => text.Length > 80 ? text[..80] + "…" : text;
    }
}
