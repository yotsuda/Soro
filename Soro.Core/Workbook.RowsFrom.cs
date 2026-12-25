using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    // ---- so many rows from a row: `after this within 3 rows`, `around (logs where …) within 3 rows` (DESIGN.md §11.409) ----

    // How far is said in rows, where `within 2s` says it in time: "straight after it" of a log is the next line, and of a
    // log of many lines a second no length of time says so. Told by the row of a table, counted along that table in its own
    // order; of a subset, along the table it is a subset of, as `after this within 3 rows and 失敗` of that table asks (a
    // subset is a condition of its rows, and what else is asked of the rows found chooses among them alike). With `same K`
    // straight after, along the rows alike it in K, as `next(… by K)` goes.

    /// <summary>A stretch of rows from one row: the window it is counted along, and the first and the last place in it.</summary>
    readonly record struct Stretch(WindowRows Along, int First, int Last);

    /// <summary>
    /// The rows so many from some rows: of the table they are counted along, each stretch, and the rows they are told from.
    /// <c>Kept</c>: whether each row of that table is one of them, where it is the same whatever row asks (else null, and the
    /// stretches, of one row or a few, tell). <c>Wrong</c>: what is wrong instead.
    /// </summary>
    sealed record NearRows(TableData Along, Stretch[] Stretches, int[] From, bool[]? Kept, Value? Wrong)
    {
        public bool Has(int row)
        {
            if (row < 0) return false;
            if (Kept != null) return Kept[row];
            foreach (var s in Stretches) if (s.Along.At(row) is >= 0 and var at && at >= s.First && at <= s.Last) return true;
            return false;
        }

        // In the order of the table.
        public List<int> Rows()
        {
            var rows = new List<int>();
            foreach (var s in Stretches) for (int i = s.First; i <= s.Last; i++) rows.Add(s.Along.Order[i]);
            rows.Sort();
            if (Stretches.Length > 1) rows = [.. rows.Distinct()];
            return rows;
        }
    }

    readonly Dictionary<(CallExpr, TableData), Calc> _rowsNear = [];

    // The window a `same` after the row makes, as `next(… by K)` goes: one for the keys, so the rows are put in their groups
    // once for all the conditions that say them.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CallExpr> AlongKeys = new(StringComparer.Ordinal);

    /// <summary>Whether a condition says so many rows from one of the rows it is asked of (not of those of an aggregate within it).</summary>
    static bool SaysRowsFrom(Expr? e) => e?.Any(static x => x is CallExpr { IsAggregate: false, Name: ExprParser.RowsFrom }, Expr.OutsideAggregates) == true;

    // The table whose rows are counted: of a subset, the one it is a subset of.
    static TableData CountedAlong(TableData t)
    {
        while (t is { Decl.Subset: true, Source: { } of }) t = of;
        return t;
    }

    // The row of the table counted along that a row of a table (it, or a subset of it) is.
    int RowAlong(TableData t, int row, TableData along)
    {
        while (!ReferenceEquals(t, along)) { Note(t.Rows); (t, row) = (t.Source!, t.SourceRow(row)); }
        return row;
    }

    // Whether the rows so many from what is named are the same whatever row asks (`ctx`; null: only by what is written in
    // it or a value of the book. The rows about a `first(…)` are few, and a condition is asked of those alone: RowsBeside).
    bool SameRowsForAll(CallExpr c, TableData t, Ctx? ctx) =>
        RowsNamed(c).All(m => (ctx != null ? SameWhoeverAsks(m, ctx) : SameForEveryRow(m)) || ManyMoments(m, t) != null) && c.Args.Skip(1).All(SameForEveryRow);

    static IReadOnlyList<Expr> RowsNamed(CallExpr c) => c.Args[0] is CallExpr { Name: ExprParser.Moments } several ? several.Args : [c.Args[0]];

    // `after ROW within 3 rows` of the row a condition is asked of.
    Value SoManyRowsFrom(CallExpr c, Ctx ctx)
    {
        var on = ctx;
        while (on != null && on.Table == null) on = on.Outer;
        if (on?.Table is not { } t) return Err("SR216", $"`{c.Side}` is said of the rows of a table: any(TABLE where … {c.Side} ROW within 3 rows)");
        var near = RowsNear(c, t, on.Outer ?? new Ctx(null, 0, null, ctx.Formula, null));
        return near.Wrong ?? BoolValue.Of(near.Has(RowAlong(t, on.Row, near.Along)));
    }

    // The rows of a table a condition with such a part may keep, of a row or two that asks: those rows alone are then asked
    // the whole of it. Asked of every row of the table, each row that asks went over the table. Null: no such part, one that
    // is the same whatever row asks (found once, as any condition of the rows themselves is), or something wrong with it.
    List<int>? RowsBeside(Expr? where, Ctx ctx, TableData t)
    {
        if (where is BinaryExpr { Op: "and" } both)
        {
            var (left, right) = (RowsBeside(both.Left, ctx, t), RowsBeside(both.Right, ctx, t));
            return left == null ? right : right == null ? left : [.. left.Where(new HashSet<int>(right).Contains)];
        }
        if (where is not CallExpr { Name: ExprParser.RowsFrom } c || SameRowsForAll(c, t, null)) return null;
        var near = RowsNear(c, t, ctx);
        if (near.Wrong != null) return null;
        var rows = near.Rows();
        if (ReferenceEquals(near.Along, t)) return rows;
        var here = RowsHere(t, near.Along);
        var kept = new List<int>();
        foreach (int r in rows) if (here[r] >= 0) kept.Add(here[r]);
        kept.Sort();
        return kept;
    }

    // For each row of a table another takes its rows from (through others, one after another), the row there it is; -1: none.
    int[] RowsHere(TableData t, TableData from)
    {
        Calc? known;
        lock (_rowsHere) _rowsHere.TryGetValue((t, from), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                var here = new int[from.RowCount];
                Array.Fill(here, -1);
                Note(t.Rows);
                Note(from.Rows);
                for (int r = t.RowCount - 1; r >= 0; r--)
                    if (RowIn(from, t, r) is >= 0 and var there) here[there] = r;
                return here;
            });
            lock (_rowsHere) _rowsHere[(t, from)] = known;
        }
        else Recall(known);
        return (int[])known.Made!;
    }
    readonly Dictionary<(TableData, TableData), Calc> _rowsHere = [];

    // What a part of a condition says so, read where the formula stands (`outer`, the row that asks being `this`).
    NearRows RowsNear(CallExpr c, TableData t, Ctx outer)
    {
        var along = CountedAlong(t);
        if (!SameRowsForAll(c, t, outer)) return Told(false);
        Calc? known;
        lock (_rowsNear) _rowsNear.TryGetValue((c, t), out known);
        if (known == null)
        {
            known = Remember(() => Told(true));
            lock (_rowsNear) _rowsNear[(c, t)] = known;
        }
        else Recall(known);
        return (NearRows)known.Made!;

        NearRows Told(bool forAll)
        {
            NearRows Wrong(Value wrong) => new(along, [], [], null, wrong);
            var asked = outer.Asked();
            if (RowCountOf(c.Args[1], c, asked, out var bad) is not int before || RowCountOf(c.Args[2], c, asked, out bad) is not int after) return Wrong(bad!);
            var from = new List<(int Row, bool Itself)>();
            foreach (var part in RowsNamed(c))
                if (RowsToldFrom(part, c, t, along, outer, from) is { } wrong) return Wrong(wrong);
            return RowsAbout(along, from, before, after, c.Side!, c.By, outer, forAll);
        }
    }

    // How many rows a part says: a whole number, of no unit.
    int? RowCountOf(Expr e, CallExpr c, Ctx asked, out Value? wrong)
    {
        wrong = null;
        var v = Eval(e, asked);
        if (v is NumberValue { Percent: false } n && (n.Unit.IsNone || n.Unit.IsAny) && n.N >= 0 && n.N == decimal.Truncate(n.N) && n.N <= int.MaxValue / 2) return (int)n.N;
        wrong = v is ErrorValue ? v : Err("SR303", $"how many rows is a whole number: `{c.Side} … within 3 rows`, and '{asked.Formula.Slice(e)}' is {(v is NumberValue ? Format(v) : Kind(v))}");
        return null;
    }

    // The rows of the table counted along that a part names, put to `into` (`Itself`: the row is the first of those after
    // it, or before it, as what is told from ends before it: the next of a pair whose rows last until it). What is wrong; null: nothing.
    Value? RowsToldFrom(Expr part, CallExpr c, TableData t, TableData along, Ctx outer, List<(int, bool)> into)
    {
        string said = outer.Formula.Slice(part).Trim();
        if (ManyMoments(part, t) is var (rows, column, kept))
        {
            if (column != null)
                return Err("SR303", $"`{said}` is times, and `within … rows` counts from rows: name the rows, {c.Side} {(kept == null ? rows.Name : $"({rows.Name} where …)")} within 3 rows; about times, a length of time, `around {said} within 30s`");
            if (c.Side != "around")
                return Err("SR303", $"`{c.Side}` is of one row, and `{said}` is the rows of '{rows.Name}': so many rows {c.Side} each of them, with the rows themselves, `around {said} {c.Side} 3 rows`");
            Note(rows.Rows);
            foreach (int r in Listed(rows))
            {
                Alive();
                if (kept != null)
                {
                    var holds = Chooses(Eval(kept, RowCtx(rows, r, outer.Formula, null)));
                    if (holds is not BoolValue b)
                        return holds is ErrorValue failed ? Err(failed.Code, $"`where {outer.Formula.Slice(kept)}` of `{c.Side}` cannot be told for the row {Quote(RowLabel(rows, r))} of '{rows.Name}': {failed.Message}")
                            : Err("SR303", $"`where {outer.Formula.Slice(kept)}` of `{c.Side}` is {Kind(holds)} for the row {Quote(RowLabel(rows, r))} of '{rows.Name}': a condition is true or false");
                    if (!b.B) continue;
                }
                if (Placed(rows, r) is { } wrong) return wrong;
            }
            return null;
        }
        // (The rows of a table there is none of: said as of `around` in time.)
        if (part is CallExpr { Name: ExprParser.RowsKept }) { MomentTimes(part, t, outer, out var none); return none; }
        var than = Eval(part, outer.Asked());
        if (than is ErrorValue) return than;
        if (than is EmptyValue) return null;
        if (than is TextValue { S: var place } && PlaceSaid().IsMatch(place))
        {
            if (LineAt(along, place, out var nowhere) is not { } there) return Err("SR310", nowhere!);
            than = there;
        }
        if (than is not RowValue row)
            return Err("SR303", $"`within … rows` counts from a row, and '{said}' is {Kind(than)}: a row by its name (`this`, a mark), first(TABLE where …), or its place, \"FILE:LINE\"; from a time, a length of time (`{c.Side} {said} within 30s`)" + NoPlace(t, than));
        return Placed(Of(row), row.Row);

        // The row, as the table counted along has it.
        Value? Placed(TableData of, int at)
        {
            var (its, its2) = (of, at);
            bool itself = false;
            // (A row of a pair is from the row it began with to the one that ended it: before the first, after the last, as
            // `before` and `after` it in time are. What lasts until the next begins is over at that row, which is the first
            // after it; a silence lies between its two rows.)
            // (Not where the rows counted are that pair's too, a subset of it named among its rows, `count(長い after
            // first(長い) within 2 rows)`: the row is one of them, as it stands. It was taken to the row that ended it, a
            // row of the log, "no row of 'jobs', whose rows are counted". DESIGN.md §11.469.)
            if (!ReferenceEquals(of, along) && PairOf(of) is { } pair && !ReferenceEquals(PairOf(along), pair) && pair.Source is { } source)
            {
                while (!ReferenceEquals(its, source))
                {
                    Note(its.Rows);
                    if (its.Source is not { } under) return NotOfIt(of, at);
                    (its, its2) = (under, its.SourceRow(its2));
                }
                itself = pair.Decl.PairGap != null || c.Side == "after" && pair.Decl.PairEndsAtNext;
                if (c.Side == "after")
                {
                    int ended = EndRow(pair, source, its2, out var untold, out var outside);
                    if (untold != null) return untold;
                    if (outside is { } left) return EndedOutside(pair, source, left);
                    if (ended < 0) return Err("SR303", $"'{said}' has not ended: no row is after it. From the row it began with, `after {said}.at within 3 rows`");
                    its2 = ended;
                }
            }
            else if (!ReferenceEquals(of, along) && PivotUnder(of, at) != null)
                return Err("SR303", $"'{said}' is a row of the pivot '{of.Name}', which stands for several rows of '{along.Name}': which of them the rows are counted from is said by its place, of the first `col firstRow = first(at)` under the pivot, then `{c.Side} {said}.firstRow within 3 rows`");
            if (ReferenceEquals(its, along)) { into.Add((its2, itself)); return null; }
            if (RowIn(along, its, its2) is >= 0 and var below) { into.Add((below, itself)); return null; }
            for (var under = along; OnlyTakes(under); )
            {
                under = under.Source!;
                if (!ReferenceEquals(under, its)) continue;
                if (RowsHere(along, its)[its2] is < 0) return NotOfIt(its, its2);
                into.Add((RowsHere(along, its)[its2], itself));
                return null;
            }
            // (Of another table that reads the file.)
            if (PlaceName(its, its2) is { } written && RowAt(along, written).Row is >= 0 and var same) { into.Add((same, itself)); return null; }
            return NotOfIt(its, its2);
        }

        ErrorValue NotOfIt(TableData of, int at) =>
            Err("SR303", $"{(PlaceName(of, at) is { } place ? $"the row at {place}" : $"the row {Quote(RowLabel(of, at))}")} of '{of.Name}' is no row of '{along.Name}', whose rows are counted: ask of a table that has it ({(of.Decl.Subset ? CountedAlong(of).Name : of.Name)}), or by a length of time (`within 30s`)");
    }

    // The rows about some rows of a table, so many before and after each, along it or along those alike each in `by`.
    NearRows RowsAbout(TableData along, IReadOnlyList<(int Row, bool Itself)> from, int before, int after, string side, IReadOnlyList<string> by, Ctx outer, bool forAll)
    {
        NearRows Wrong(Value wrong) => new(along, [], [], null, wrong);
        Note(along.Rows);
        var call = AlongKeys.GetOrAdd(string.Join('\u001f', by), _ => new CallExpr("next", true, [], null, null, by, null, 0, 0));
        var columns = new Column[by.Count];
        for (int b = 0; b < columns.Length; b++)
        {
            if (along.Find(by[b]) is not { } column) return Wrong(Err("SR213", $"'{along.Name}' has no column '{BookParser.Said(by[b])}' to match by (columns: {ColumnNames(along)})"));
            columns[b] = column;
        }
        // (Of many, by the window each is in, in its order: stretches that meet are one.)
        var places = new Dictionary<WindowRows, List<(int At, bool Itself)>>(ReferenceEqualityComparer.Instance);
        foreach (var (row, itself) in from)
        {
            var here = new Value[columns.Length];
            for (int b = 0; b < here.Length; b++) if ((here[b] = Read(along, row, columns[b])) is ErrorValue failed) return Wrong(failed);
            var (window, wrong) = Window(call, outer.Quiet(), along, here, GroupText(here), null);
            if (window == null) return Wrong(wrong!);
            if (window.At(row) is not (>= 0 and var at)) continue;
            if (!places.TryGetValue(window, out var its)) places[window] = its = [];
            its.Add((at, itself));
        }
        var stretches = new List<Stretch>();
        foreach (var (window, its) in places)
        {
            its.Sort((a, b) => a.At.CompareTo(b.At));
            foreach (var (at, itself) in its)
            {
                long first = side == "after" ? at + (itself ? 0 : 1) : (long)at - before + (side == "before" && itself ? 1 : 0);
                long last = side == "before" ? at - (itself ? 0 : 1) : (long)at + after - (side == "after" && itself ? 1 : 0);
                var (low, high) = ((int)Math.Max(first, 0), (int)Math.Min(last, window.Order.Length - 1));
                if (high < low) continue;
                // (A row whose key failed may be one of them: which rows those are is not known.)
                if (window.Between(low - 1, high + 1) is { } untold) return Wrong(untold);
                if (stretches.Count > 0 && ReferenceEquals(stretches[^1].Along, window) && low <= stretches[^1].Last + 1) stretches[^1] = stretches[^1] with { Last = Math.Max(high, stretches[^1].Last) };
                else stretches.Add(new Stretch(window, low, high));
            }
        }
        bool[]? kept = null;
        if (forAll)
        {
            kept = new bool[along.RowCount];
            foreach (var s in stretches) for (int i = s.First; i <= s.Last; i++) kept[s.Along.Order[i]] = true;
        }
        return new NearRows(along, [.. stretches], [.. from.Select(f => f.Row).Distinct().Order()], kept, null);
    }

    /// <summary>What a question finds so many rows about some rows: the rows of its table, and those they are about.</summary>
    /// <c>Of</c>: how many those are, those that are no rows of a subset asked of among them.
    sealed record RowsFound(List<int> Rows, HashSet<int> From, int Of);

    // The rows of a table so many from the rows an `around` names (its Root); null, with what is wrong in `said`.
    RowsFound? RowsFoundBy(TableData t, Formula around, out string? said)
    {
        var c = (CallExpr)around.Root;
        return Found(t, RowsNear(c, t, new Ctx(null, 0, null, around, null)), out said);
    }

    RowsFound? Found(TableData t, NearRows near, out string? said)
    {
        said = (near.Wrong as ErrorValue)?.Message;
        if (near.Wrong != null) return null;
        var from = near.From.ToHashSet();
        return new RowsFound([.. Listed(t).Where(r => near.Has(RowAlong(t, r, near.Along)))], [.. Enumerable.Range(0, t.RowCount).Where(r => from.Contains(RowAlong(t, r, near.Along)))], near.From.Length);
    }

    // `TABLE marked within 5 rows`: the same about the rows the table marks. The window as written, read as `around` reads
    // it; null where it is of time (or cannot be read, which the reading of it in time says).
    static Formula? InRowsAbout(string window) => InRowsAbout("this", window);

    static Formula? InRowsAbout(string moments, string window)
    {
        try { return ExprParser.Around($"around {moments.Trim()} {window.Trim()}") is { Root: CallExpr { Name: ExprParser.RowsFrom } } f ? f : null; }
        catch (SyntaxException) { return null; }
    }

    RowsFound? RowsMarked(TableData t, Formula window, out string? said)
    {
        var c = (CallExpr)window.Root;
        var outer = new Ctx(null, 0, null, window, null);
        said = null;
        if (RowCountOf(c.Args[1], c, outer.Asked(), out var bad) is not int before || RowCountOf(c.Args[2], c, outer.Asked(), out bad) is not int after) { said = (bad as ErrorValue)?.Message; return null; }
        var along = CountedAlong(t);
        return Found(t, RowsAbout(along, [.. MarkedRows(t).Select(r => (RowAlong(t, r, along), false))], before, after, "around", c.By, outer, true), out said);
    }
}
