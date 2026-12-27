using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    // `round(金額, 10)` of a column of whole 円: ten places after the point, which changes none of them, where the nearest
    // ten was meant. The number after the comma is places as Excel's ROUND has it, and a step is a number of the unit
    // (`round(金額, 10円)`); `round(金額, 100)` is refused for being more places than there are, and 1 to 20 went through
    // without a word, the column a copy of the one it was to round. Said, of a column whose `round(X, N)` changes none
    // of its rows: where N is 10 or more (so many places are of no number that is rounded), or the values are whole
    // numbers (which no place after the point changes). A `round` that changes a row is what it says. One of a value
    // at the margin is one number, which may be whole by chance: said of 10 places or more alone.
    // Each a unit, as BeyondFits: the formula gone through once more, until a row is changed. DESIGN.md §11.498.

    // While a formula is gone through again: each `round(X, N)` of a written N that was worked out, with whether it
    // changed its number and whether that was whole (Scalar notes them).
    [ThreadStatic] static List<(CallExpr Call, NumberValue Of, bool Changed)>? t_rounded;

    // The `round(X, N)` of a formula that may be said: N written, a whole number of places from 1 up; not within an
    // aggregate, whose rows are not the rows of the formula.
    static List<CallExpr> RoundsToPlaces(Expr root)
    {
        var found = new List<CallExpr>();
        root.Any(e =>
        {
            if (e is CallExpr { Name: "round", IsAggregate: false, Args: [_, NumberLit { Percent: false, Unit.IsNone: true, Value: >= 1 and <= 20 } places] } round
                && places.Value == decimal.Truncate(places.Value)) found.Add(round);
            return false;
        }, Expr.OutsideAggregates);
        return found;
    }

    void RoundsNothing()
    {
        // What is said of a `round` that changed nothing, by what it was written with and one of the numbers it was given.
        string Said(Formula f, CallExpr round, NumberValue one, string where)
        {
            string of = f.Slice(round.Args[0]).Trim(), places = Plain(((NumberLit)round.Args[1]).Value);
            bool united = !one.Unit.IsNone && !one.Unit.IsAny;
            string step = united ? $"a number of its unit: round({of}, {places}{one.Unit})" : $"round({(round.Args[0] is PathExpr or CallExpr ? of : $"({of})")} / {places}) * {places}";
            return $"`{f.Slice(round).Trim()}` changes {where}: the number after the comma is how many places after the point are kept ({places} of them). To the nearest {places}, {step}";
        }
        foreach (var t in Tables)
            foreach (var c in t.Columns)
            {
                if (c.Kind is ColumnKind.Data or ColumnKind.Linked || c.Decl is not { Formula: { } formula, ByPart: null } || IsAside(t, c) || IsThrough(c)) continue;
                if (RoundsToPlaces(formula.Root) is not { Count: > 0 } rounds) continue;
                Made<object?>(new LeafKey("rounds nothing", c.Name, t.Key), new Green(c.Decl.At, formula.Text), () =>
                {
                    Note(t.Rows);
                    // Those not yet known to do something, each with one of its numbers and how many rows it was worked out on.
                    var open = rounds.ToDictionary(r => r, _ => ((NumberValue?)null, 0), (IEqualityComparer<CallExpr>)ReferenceEqualityComparer.Instance);
                    for (int r = 0; r < t.RowCount && open.Count > 0; r++)
                    {
                        if ((r & 4095) == 0) Alive();
                        if (c.Kind == ColumnKind.Cell && Beyond(t, r, c.CellIndex)) continue;
                        var seen = t_rounded = [];
                        try { Eval(formula.Root, RowCtx(t, r, formula, null, c)); }
                        finally { t_rounded = null; }
                        foreach (var (call, of, changed) in seen)
                        {
                            if (!open.TryGetValue(call, out var so)) continue;
                            // (It does something: a row changed, or, of fewer than 10 places, a number they could change.)
                            if (changed || ((NumberLit)call.Args[1]).Value < 10 && of.N != decimal.Truncate(of.N)) open.Remove(call);
                            else open[call] = (so.Item1 ?? of, so.Item2 + 1);
                        }
                    }
                    foreach (var round in rounds)
                        if (open.TryGetValue(round, out var so) && so.Item1 is { } one)
                            Say(new Diagnostic("SR328", Severity.Warning, $"'{t.Name}.{c.Name}': {Said(formula, round, one, so.Item2 == 1 ? "nothing on its row" : $"none of its {so.Item2:#,0} rows")}", 0, t.Name, c.Name), c.Decl.At);
                    return null;
                });
            }
        foreach (var slot in _values.Values)
        {
            var d = slot.Decl;
            if (RoundsToPlaces(d.Formula.Root).Where(r => ((NumberLit)r.Args[1]).Value >= 10).ToList() is not { Count: > 0 } rounds) continue;
            Made<object?>(new LeafKey("rounds nothing", d.Name), new Green(d), () =>
            {
                var seen = t_rounded = [];
                try { Eval(d.Formula.Root, new Ctx(null, 0, null, d.Formula, null)); }
                finally { t_rounded = null; }
                foreach (var round in rounds)
                    if (seen.Where(s => ReferenceEquals(s.Call, round)).ToList() is { Count: > 0 } of && of.All(s => !s.Changed))
                        Say(new Diagnostic("SR328", Severity.Warning, $"value '{d.Name}': {Said(d.Formula, round, of[0].Of, "nothing")}", 0), d.At);
                return null;
            });
        }
    }
}
