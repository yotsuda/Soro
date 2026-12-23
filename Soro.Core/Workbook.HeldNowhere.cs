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

    IEnumerable<string> HeldNowhereBy(string question)
    {
        if (!question.Contains('=') || !(question.Contains('"') || question.Contains('`'))) return [];
        if (AroundParts(question) is { Where: { } about } near && _tables.ContainsKey(near.Table)) return HeldNowhere(near.Table, about) is { } one ? [one] : [];
        if (MarkedParts(question) is { Where: { } starred } marked && _tables.ContainsKey(marked.Table)) return HeldNowhere(marked.Table, starred) is { } one ? [one] : [];
        return OfConditions(question, HeldNowhere);
    }

    // Of one condition over the rows of a table: the first of its parts, joined by `and`, that no row can hold for the text
    // it is held against. Null: none.
    string? HeldNowhere(string table, string condition)
    {
        if (!condition.Contains('=') || !_tables.TryGetValue(table, out var t) || t.RowCount == 0 || t.Decl.IsCompare) return null;
        foreach (var word in new[] { " same ", " by ", " sort ", " last " })
            if (TopLevel(condition + " ", word) is >= 0 and var cut) condition = condition[..cut];
        Formula f;
        try { f = ExprParser.Parse(condition.Trim()); }
        catch (SyntaxException) { return null; }
        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and" } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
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
