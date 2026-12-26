using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// A question that holds a column against a text no cell of it has, `logs where 元 = "StandaloneUpdate_…_41021-33460.log"` with
// two figures of the name turned about: "0 of 16,761 rows" was read as "it did not happen", which of a log is the worst it
// can be read as. Said before the answer, with the values it has where they are few, else those near the one written. In a
// question only: a book that claims `count(logs where 重さ = "Fatal") = 0` means it, and has nothing to be told. Soro-Lab
// r118, DESIGN.md §11.416.
public sealed partial class Workbook
{
    const int FewValues = 8, MostValuesLooked = 5_000;

    IEnumerable<string> HeldNowhereBy(Question asked)
    {
        string question = asked.Text;
        if (!question.Contains('=') || !(question.Contains('"') || question.Contains('`'))) return [];
        if (asked.About is { } near && _tables.ContainsKey(near.Table))
        {
            var said = new List<string>();
            if (near.Where is { } about && HeldNowhere(near.Table, about) is { } first) said.Add(first);
            // (The rows it is about, `around (logs where 元 = "…" or …) within 3 rows`: the condition that names them.)
            if (near.Moments.Trim() is { Length: > 2 } set && set[0] == '(' && set[^1] == ')' && RowParts(set[1..^1]) is var (of, _, kept) && kept != null
                && HeldNowhere(of, kept) is { } other) said.Add(other);
            if (near.Where != null || said.Count > 0) return said;
        }
        if (asked.Marked is { Where: { } starred } marked && _tables.ContainsKey(marked.Table)) return HeldNowhere(marked.Table, starred) is { } one ? [one] : [];
        return OfConditions(asked, HeldNowhere);
    }

    // A claim of every one of some rows, `all(logs where 元 = "…", 内容 has "hr=0")`, where there is none of them: it holds
    // of no row, and the ✓ beside "each of them ended well" says nothing of the log. With a name of a file written from
    // memory, a figure wrong, the claim held and read as borne out. Said as a claim that may say less than it is meant to
    // (SR282, `✓?`), with the text no cell holds where that is why. Not of `none(…)` and `count(…) = 0`, which say that
    // there is none. Null of anything else. Soro-Lab r121, DESIGN.md §11.419.
    string? EveryOfNone(Formula f)
    {
        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and" } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
        foreach (var part in Each(f.Root))
        {
            if (part is not BinaryExpr { Op: "=", Right: NumberLit { Value: 0 }, Left: CallExpr { Name: "count", IsAggregate: true, IsWindow: false, By.Count: 0, OfTable: null, Arg: PathExpr { Segs: [NameSeg named] }, Where: { } where } count }
                || !_tables.TryGetValue(named.Name, out var table) || !table.Built) continue;
            var (kept, fails) = where is BinaryExpr { Op: "and", Right: UnaryExpr { OfAll: true } not } both ? (both.Left, not) : (null, where as UnaryExpr);
            if (fails is not { OfAll: true }) continue;
            if (Eval(count with { Where = kept }, new Ctx(null, 0, null, f, null)) is not NumberValue { N: 0 }) continue;
            string rows = kept == null ? "" : Regex.Replace(f.Slice(kept), @"\s+", " ").Trim();
            string of = rows.Length == 0 ? named.Name : Regex.IsMatch(rows, @"^(?:after|before|during|at|around|same)\b") ? $"{named.Name} {rows}" : $"{named.Name} where {rows}";
            return $"it is of every row of `{of}`, and there is none: it holds of no row"
                + (rows.Length > 0 && HeldNowhere(named.Name, rows) is { } nowhere ? $" ({nowhere})" : "");
        }
        return null;
    }

    // Of one condition over the rows of a table: the first of its parts, joined by `and` or `or`, that no row can hold for
    // the text it is held against. Null: none. (Within an `or` too: `元 = "…_10140-36424.log" or 発信 = "X"` answered with
    // the rows of the other side, and the name written from memory, of no file, went unseen. Soro-Lab r121.)
    string? HeldNowhere(string table, string condition)
    {
        if (!condition.Contains('=') || !_tables.TryGetValue(table, out var t) || t.RowCount == 0 || t.Decl.IsCompare) return null;
        foreach (var word in new[] { " same ", " by ", " sort ", " last " })
            if (TopLevel(condition + " ", word) is >= 0 and var cut) condition = condition[..cut];
        Formula f;
        try { f = ExprParser.Parse(condition.Trim()); }
        catch (SyntaxException) { return null; }
        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and" or "or" } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
        foreach (var part in Each(f.Root))
        {
            if (part is not BinaryExpr { Op: "=", Left: PathExpr { Segs: [NameSeg named] }, Right: TextLit { Value: { Length: > 0 } wanted } } || t.Find(named.Name) is not { } column) continue;
            if (Evaluate($"count({table} where {BookParser.Said(named.Name)} = {Lexer.Literal(wanted)})") is not NumberValue { N: 0 }) continue;
            // (Not of the values of a column that is masked: they are shown nowhere.)
            if (Masks(t, column) || GivesMasked(t, column)) return $"no row of '{table}' has {f.Slice(part).Trim()}";
            var there = new HashSet<string>(StringComparer.Ordinal);
            for (int r = 0; r < t.RowCount && there.Count < MostValuesLooked; r++)
            {
                Alive();
                if (Read(t, r, column) is not (EmptyValue or ErrorValue) and var cell && Format(cell) is { Length: > 0 and <= 200 } value) there.Add(value);
            }
            string has = "";
            if (there.Count == 0) has = ": it is empty on every row";
            else if (there.Count <= FewValues && there.Sum(v => v.Length) <= 200) has = $": it has {string.Join(", ", there.Select(v => $"\"{v}\""))}";
            else if (wanted.Length <= 200)
            {
                // (One that holds it, or that it holds, is what was meant as readily as one a few letters apart.)
                var close = there.Select(v => (Value: v, Held: v.Contains(wanted, StringComparison.OrdinalIgnoreCase) || v.Length > 2 && wanted.Contains(v, StringComparison.OrdinalIgnoreCase), Apart: QuickFixes.Apart(wanted, v)))
                    .Where(v => v.Held || v.Apart <= Math.Max(1, wanted.Length / 4)).OrderBy(v => v.Held ? 0 : 1).ThenBy(v => v.Apart).ThenBy(v => v.Value, StringComparer.Ordinal).Take(3).ToList();
                // (Of names that are all alike but for a few figures, the ones as near as the nearest, or nearly.)
                close.RemoveAll(v => !v.Held && v.Apart > Math.Max(2, close[0].Apart * 2));
                if (close.Count > 0) has = $"; near it {(close.Count == 1 ? "is" : "are")} {string.Join(", ", close.Select(v => $"\"{v.Value}\""))}";
            }
            return $"no row of '{table}' has {f.Slice(part).Trim()}{has}";
        }
        return null;
    }
}
