using System.Collections.Concurrent;
using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    // ---- the names a formula reads, looked for before it is worked out (DESIGN.md §11.269) ----
    //
    // A name nothing is called by is a mistake of the formula, not of a row: it is so whatever the rows hold. Worked out
    // row by row, it was said only where a row came to read it: not of a table of no rows (`count(errors where levle =
    // "Fatal") = 0` held, of a day without errors), not where the other side of an `and` or an `or` had decided
    // (`level = "Error" and levle = "Fatal"`, of rows none of which is an Error), not in the branch of an `if` no row
    // took. A check held and a count was 0 for a name that was never read.
    //
    // So a formula is gone through once before it is worked out, each name looked for where it would be read: among the
    // columns of the rows read there, the values, tables and fits of the book. The rows an aggregate goes over are told
    // as Aggregate tells them (the table it names, the source of a pivot's row, the table of the row), and what follows
    // `after`, `before`, `during`, `around` and `at` is read where the formula stands, as MomentOf reads it. One name
    // unknown, and the formula comes to that error on every row, read or not.
    //
    // It says less than working out would, never more: where it cannot tell where a name is read (a function it does
    // not know the arguments of, a table not made yet), it says nothing, and the rows say what they say. What it looks
    // up is noted to the unit being made, found or not, as a cell's own lookups are: a column added, a value taken out,
    // makes the unit again.

    // What was found of a formula where no unit is being made (a question asked of a book calculated).
    readonly ConcurrentDictionary<(Expr Root, TableData? Table, TableData? Group, bool Pivot), object> _namesOf = new();
    static readonly object NamesKnown = new();

    /// <summary>What a formula comes to on a row (or at the margin): the name it reads that nothing is called by, else what it works out to.</summary>
    Value Worked(Formula f, Ctx ctx) => WrongName(f.Root, ctx) ?? Eval(f.Root, ctx);

    /// <summary>
    /// The error of a formula that reads a name nothing is called by, whatever row it is worked out for; null when
    /// there is none, or it cannot be told before the rows are read. Asked with the formula's root, where it stands.
    /// </summary>
    ErrorValue? WrongName(Expr root, Ctx ctx)
    {
        if (ctx.Outer != null) return null;
        var (table, group, pivot) = (ctx.Table, ctx.Group?.Source, ctx.Pivot != null);
        var making = _making;
        if (making != null) { if (making.Named(root, table, group, pivot, out var known)) return known; }
        else if (_namesOf.TryGetValue((root, table, group, pivot), out var found)) return found as ErrorValue;
        bool untold = false;
        // (A unit nobody has said, first: `450万園` is so whatever its names are. DESIGN.md §11.489.)
        var wrong = UnitWrong(root, ctx) ?? NameWrong(root, ctx, ref untold);
        // (A table not made yet: what reads it says so, or reads it when it is made. Nothing is kept of this.)
        if (untold) return null;
        if (making != null) making.Name(root, table, group, pivot, wrong);
        else _namesOf[(root, table, group, pivot)] = (object?)wrong ?? NamesKnown;
#if DEBUG
        // (Under test: the rows are asked all the same, and a name said to be unknown that a row reads is a mistake
        // of this. See Flagged.)
        if (wrong != null && NamesAgainstRows && (table == null || ctx.Row < table.RowCount)) Eval(root, ctx.Quiet());
#endif
        return wrong;
    }

#if DEBUG
    /// <summary>
    /// For the tests: a formula found to read an unknown name is worked out all the same, and a name said to be unknown
    /// that a row then reads as something throws. What goes through the formulas must never say more than the rows.
    /// </summary>
    internal static bool NamesAgainstRows;
    readonly ConcurrentDictionary<(Expr Said, TableData? Table), bool> _flagged = new();
    volatile bool _anyFlagged;

    void Flag(Expr e, Ctx s)
    {
        if (!NamesAgainstRows) return;
        _flagged[(e, s.Table)] = true;
        _anyFlagged = true;
    }

    void Flagged(Expr e, Ctx ctx, Value v)
    {
        if (_anyFlagged && v is not ErrorValue { Code: "SR201" or "SR206" or "SR207" or "SR208" or "SR215" or "SR216" or "SR305" } && _flagged.ContainsKey((e, ctx.Table)))
            throw new InvalidOperationException($"'{ctx.Formula.Slice(e)}' of `{ctx.Formula.Text}` was said to be a name nothing is called by, and a row of '{ctx.Table?.Name}' read it as {Kind(v)}");
    }
#endif

    // A table whose columns are not known for what they will be: not made yet, or a pivot that could not be made (what
    // was wrong with it is said; its columns' formulas are of rows it does not have).
    static bool Unsure(TableData t) => !t.Built || t.Decl.IsPivot && t.Groups == null;

    // Whether nothing can be told of a table's names, noted to the unit being made either way. That nothing can: its
    // rows (not made yet, it is read when it is made; a pivot that could not be made has others once it can). That
    // something can, of a pivot: that it was made (FactKey.Made). What the names of a formula were told by while the
    // pivot stood was taken from the version before after the pivot could be made no more, the table it is made from
    // gone: a column of a table of no rows went on saying "has no column '佐藤'" of what its aggregate over the pivot
    // reads, where the book opened anew tells nothing before the rows, and of no rows says nothing. No cell had been
    // read: the table that asks had no row. Random edits, number 1590.
    bool UnsureNoted(TableData t)
    {
        if (Unsure(t)) { Note(t.Rows); return true; }
        if (t.Decl.IsPivot) NoteMade(t);
        return false;
    }

    // A column of a table by its name, noted found or not (a cell that finds one reads it, and so notes it; this reads
    // none). Of a table not made yet, nothing can be told.
    Column? Named(TableData t, string name, ref bool untold)
    {
        // (That nothing could be told is so of this table as it is now: its rows are noted, or, of none, the unit is not
        // kept. A pivot that could not be made, made in the next version, was not looked at again: the column that read
        // `粗利 - 販管費` went on saying nothing of '販管費', where the book opened anew said it was the source's. §11.302.)
        if (UnsureNoted(t)) untold = true;
        var column = t.Find(name);
        if (column != null) HasColumn(t, name);
        return column;
    }

    ErrorValue? NameWrong(Expr? e, Ctx s, ref bool untold)
    {
        if (e == null || untold) return null;
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack()) { untold = true; return null; }
        switch (e)
        {
            case PathExpr p: return PathWrong(p, s, ref untold);
            case UnaryExpr u: return NameWrong(u.Operand, s, ref untold);
            case MemberExpr m: return NameWrong(m.Of, s, ref untold);
            case BinaryExpr b: return NameWrong(b.Left, s, ref untold) ?? NameWrong(b.Right, s, ref untold);
            case CallExpr { IsAggregate: true } c: return EitherWrong(c, s.Plain(), true, ref untold) ?? AggregateWrong(c, s.Plain(), ref untold);
            case CallExpr c: return ScalarWrong(c, s, ref untold);
            default: return null;
        }
    }

    // The name an aggregate goes over, where it is a column of the row there and a table of the book too: `count(終了
    // during this)` under a pair whose end is 終了, beside `subset 終了` of the log. A name is a column of the row before
    // it is a table, so the pair's own end was counted, 1 on every row, and `any(終了 after this within 1min)` was false
    // of every row with a 終了 seconds after it; in a page, where no row asks, the same letters were the subset. Neither
    // said a word. Where both could be meant, the name alone as rows (`count(X …)`, `any(X …)`, `first(X …)`) and a
    // column after the name of a row (`X.元` of an end of a pair, of a column that names the rows of another table), it
    // is refused, and one of the two is renamed. Not under the table of that name, where the name alone is its column
    // (`pivot 元`, `rows 元`, `count(元)`), nor of a column that names the rows of that very table (`顧客.地域` of `顧客 :
    // 顧客`), nor where a table alone is nothing (`sum(X)`). Said alike before the rows are read (`noted`) and by a row.
    // Soro-Lab r121, DESIGN.md §11.419.
    ErrorValue? EitherWrong(CallExpr c, Ctx s, bool noted, ref bool untold)
    {
        if (c.IsWindow || c.Arg is not PathExpr { Segs: [NameSeg { Name: var head }, ..] segs } || !_tables.TryGetValue(head, out var table) || ReferenceEquals(s.Table, table)) return null;
        bool alone = segs.Count == 1;
        if (alone ? c.Name is not ("count" or "first" or "last") : segs[1] is not NameSeg) return null;
        return EitherIn(s.Table, c, s, table, alone, noted, ref untold) ?? EitherIn(s.Table?.Source, c, s, table, alone, noted, ref untold)
            ?? EitherIn(s.Group?.Source, c, s, table, alone, noted, ref untold);
    }

    ErrorValue? EitherIn(TableData? here, CallExpr c, Ctx s, TableData table, bool alone, bool noted, ref bool untold)
    {
        if (here == null || ReferenceEquals(here, table)) return null;
        var column = noted ? Named(here, table.Name, ref untold) : here.Find(table.Name);
        if (untold || column == null || !Valued(column)) return null;
        bool end = column.There != null;
        if (!alone && !end && !(column.Type is { Kind: TypeKind.Ref, Table: { } to } && !ReferenceEquals(to, table))) return null;
        string kind = table.Decl.Subset ? "subset" : table.Decl.IsPivot ? "pivot" : table.Decl.SaidAsPair ? "pair" : "table";
        var pair = end ? PairOf(here)?.Decl ?? here.Decl : null;
        string what = pair == null ? "" : table.Name == (pair.PairRun?.Start ?? pair.PairGap?.Start ?? pair.PairStart?.Name) ? ", the row each of them begins with," : ", the row that ends each of them,";
        return Err("SR203", $"'{table.Name}' is both a column of '{here.Name}'{what} and the {kind} '{table.Name}', and `{System.Text.RegularExpressions.Regex.Replace(s.Formula.Slice(c), @"\s+", " ").Trim()}` could mean either; rename one"
            + (pair != null ? $" (the pair's, on the line that names it: {WrittenAt(pair.PairStart?.At ?? pair.At)})" : ""));
    }

    // A name with what follows it, as EvalPath reads it: a column of the row, a column that came by a join, a value, a
    // source of the row's table, a table (and its column), a fit; else nothing.
    ErrorValue? PathWrong(PathExpr p, Ctx s, ref bool untold)
    {
        var head = ((NameSeg)p.Segs[0]).Name;
        // (What stands between [ ] is read where the path stands; not of a table that has no key, or not so many: that
        // is said first, of every row, and the keys are not read. `targets[region]` in a pivot's column, with the key
        // of targets gone, is "has no key", not "'region' is a column of the pivot's source".)
        bool keysUnread = p.Segs.Count > 1 && p.Segs[1] is IndexSeg given && (s.Table == null || Named(s.Table, head, ref untold) == null) && !_values.ContainsKey(head)
            // (KeysOf: that the table has no key, or so many, is noted to what is made. Read without it, a column that
            // said the mistake of what stands between the [ ] went on saying it after the table's key was taken away,
            // where the book opened anew says the table has no key. Under test the rows are asked all the same and
            // note it, so only a build without the watch showed it: the CI, in Release.)
            && _tables.TryGetValue(head, out var keyed) && keyed.Built && KeysOf(keyed).Count is var keys && (keys == 0 || given.Keys.Count != keys);
        if (!keysUnread)
            foreach (var seg in p.Segs)
                if (seg is IndexSeg index)
                    foreach (var key in index.Keys)
                        if (NameWrong(key, s, ref untold) is { } inKey) return inKey;

        if (head == This && (s.Asking || p.Segs.Count > 1 || s.Table == null || Named(s.Table, This, ref untold) == null))
        {
            // (As OfAsking says it: no row asks, or the row that asks has no such column. Neither reads a cell.)
            // (In what an aggregate reads once, the row that asks is where it is read, and `this` alone is that row.)
            var from = s.Asking ? s : s.Outer;
            int first = 1;
            while (first < p.Segs.Count && p.Segs[first] is NameSeg { Name: This } && from != null) (from, first) = (from.Outer, first + 1);
            if (p.Segs.Count == first) { if (s.Asking && from?.Table != null) return null; Flag(p, s); return OfAsking(p, s) as ErrorValue; }
            if (p.Segs[first] is not NameSeg { Name: var asked }) return null;
            if (from?.Table is { } asking && (asked == "at" || Named(asking, asked, ref untold) != null
                || p.Segs.Count > first + 1 && p.Segs[first + 1] is NameSeg joined1 && Joined(asking, asked, joined1.Name) != null)) return null;
            if (untold) return null;
            Flag(p, s);
            return OfAsking(p, s) as ErrorValue;
        }

        if (!s.Asking && s.Table != null && Named(s.Table, head, ref untold) != null) return null;

        bool within = false;
        if (p.Segs.Count > 1 && p.Segs[1] is NameSeg joined)
        {
            if (_tables.TryGetValue(head, out var whole))
                for (var c = s; c != null && !within; c = c.Outer) within = c.Table == whole;
            // (Which columns came by a join is read too: `prev(all.time by took)` of a table joined to 'all' was told
            // nothing while the join stood, and went on so after the join failed and the column was gone, where the
            // book opened anew said 'all' has no column 'time'. Random edits 495, DESIGN.md §11.350.)
            for (var c = within ? null : s; c != null; c = c.Outer)
            {
                if (c.Table is not { } looked) continue;
                Listed(FactKey.Columns, looked);
                foreach (var x in looked.Columns)
                    if (x.Alias == head && x.OfName == joined.Name || NamedInTwo(x, head, joined.Name)) return null;
            }
        }

        if (_values.ContainsKey(head)) return null;
        // (A source of a table of several, by its name: which row is of which is the rows'. Not gone into.)
        if (!within && p.Segs.Count > 1 && p.Segs[1] is NameSeg && IsPartHere(head, s)) return null;

        if (_tables.TryGetValue(head, out var table))
        {
            if (!table.Built) { untold = true; Note(table.Rows); return null; }
            // (A table alone, where a value is read: no cell, whatever the rows hold.)
            if (p.Segs.Count < 2) { Flag(p, s); return TableAlone(table, s); }
            if (p.Segs[1] is not NameSeg { Name: var name }) return null;
            if (Named(table, name, ref untold) is { } whole)
            {
                // (A column of a table no row of which is being read here, by the row the formula stands on or by an
                // aggregate around it: the whole column, which is no value.)
                if (untold || within) return null;
                Flag(p, s);
                return WholeColumn(head, name, table, whole, s);
            }
            if (untold) return null;
            if (p.Segs.Count > 2 && p.Segs[2] is NameSeg && HasPart(table, name)) return null;
            Flag(p, s);
            return Err("SR201", $"'{head}' has no column '{name}'{MeantOf(table, name)} (columns: {ColumnNames(table, name)}){OfPlace(name)}{OfOneRow(head, name)}{InOthers(table, name)}");
        }
        if (_fits.ContainsKey(head)) return null;

        // (A column of the source of a pivot's row, which an aggregate reads: of several rows, on every row of the pivot.)
        if (!s.Asking && s.Table is { Groups: not null, Source: { } source } && Named(source, head, ref untold) != null)
        {
            if (untold) return null;
            Flag(p, s);
            return OfSeveralRows(head, source, s.Table);
        }
        if (!s.Asking && head == "at" && p.Segs.Count == 1 && s.Table != null) return null;
        // (What UnknownName says there follows the columns of the row that asks: looked for, so that it is noted.)
        if (s.Asking && s.Table != null) Named(s.Table, head, ref untold);
        if (untold) return null;
        Flag(p, s);
        return UnknownName(head, s);
    }

#if !DEBUG
    static void Flag(Expr e, Ctx s) { }
#endif

    // An aggregate, as Eval takes it: the row of a table (`first(T where …)`, RowOf), or what is worked out over rows
    // (Aggregate). What it works on and its condition are read on the rows it goes over; `by`, how many `last`, which
    // percentile, where the formula stands.
    ErrorValue? AggregateWrong(CallExpr c, Ctx s, ref bool untold)
    {
        TableData? source;
        bool row = false;
        var arg = c.Arg;
        // (A name that is a table, and here a column too, is the column; but a subset's hidden column is no value, and its
        // name is the subset's rows at the head of an aggregate, as Eval reads it (`Valued`). On a row of the very table the
        // subset is of, `any(失敗 same 元)` was read here as that column, a count of true and false, and refused. Soro-Lab r92.)
        if (c.Name is "first" or "last" && (c.Arg == null
            || c.Arg is PathExpr { Segs: [NameSeg rowOf] } && _tables.ContainsKey(rowOf.Name) && (s.Table == null || !Valued(Named(s.Table, rowOf.Name, ref untold)))
                && (s.Table?.Source is not { } under || !Valued(Named(under, rowOf.Name, ref untold))) && (s.Group?.Source is not { } grouped || !Valued(Named(grouped, rowOf.Name, ref untold)))))
        {
            // (RowOf.)
            if (c.Arg is not PathExpr { Segs: [NameSeg named] } || !_tables.TryGetValue(named.Name, out source)) return null;
            if (RowBySort(c, source) is { } bySort) return bySort;
            (row, arg) = (true, null);
        }
        else
        {
            // (Aggregate.)
            if (c.IsWindow)
            {
                // (How many rows `last` takes, said of the row asking: a mistake on every row, said where no row reads
                // it too. `true or avg(金額 sort k last this.金額) > 0` went by with nothing said. Code review of 2026-12-17.)
                if (s.Table == null) return null;
                if (ReadsAsking(c))
                    return WindowReadsAsking(c, s.Formula.Slice(c));
                if (c.Last != null && !SameForEveryRow(c.Last))
                    return Err("SR303", $"`last` takes how many rows, the same for every row: a number written (`last 3`) or a value of the book, not '{s.Formula.Slice(c.Last)}'");
                // (On a row of a subset, of the table its column is said of: AlongNamed.)
                if (OnlyTakes(s.Table) && QualifiedHere(c, s, ref untold) is { Built: true } along && !ReferenceEquals(along, s.Table) && RowIn(along, s.Table, -1) == -1)
                    s = new Ctx(along, -1, s.Outer, s.Formula, null) { Asking = s.Asking };
                source = s.Table;
            }
            else if (c is { Name: "count", Arg: PathExpr { Segs: [NameSeg counted] } } && _tables.TryGetValue(counted.Name, out var whole) && (s.Table == null || !Valued(Named(s.Table, counted.Name, ref untold))))
                (source, arg) = (whole, null);
            else if (c.Name is not ("first" or "last") && c.Arg is PathExpr { Segs: [NameSeg tabled] } && _tables.TryGetValue(tabled.Name, out _) && (s.Table == null || !Valued(Named(s.Table, tabled.Name, ref untold))))
                return null;
            else if (QualifiedHere(c, s, ref untold) is { } qualified) source = qualified;
            else if (s.Pivot != null) source = s.Table!.Source;
            else if (s.Group is { } asked) source = asked.Source;
            // (On a row of a pair of runs: the rows of its run. RunRows.)
            else source = RunSource(s.Table) ?? s.Table;
        }
        if (untold || source == null) return null;
        if (UnsureNoted(source)) { untold = true; return null; }
        // (An aggregate of an aggregate of the very rows it goes over, `max(count())` of a group: the inner one is the
        // same on every row, and the outer comes to it again. `秒間最大 = max(count())` by the day gave the day's count
        // and said nothing. Soro-Lab r66, DESIGN.md §11.300.)
        if (!c.IsWindow && (s.Pivot != null ? s.Table?.Source : s.Group?.Source) is { } groupsOf && SubsetOfGroupsWrong(c, groupsOf) is { } allOfIt) return allOfIt;
        if (GroupsCountedWrong(c, s.Table) is { } ofAll) return ofAll;
        if (!row && SameRowsWrong(c, s.Formula, source) is { } again) return again;
        if (!row && arg != null && TruthCountedWrong(c, s.Formula, source) is { } truth) return truth;
        if (!row && PlaceOrderedWrong(c, s.Formula, source) is { } placed) return placed;

        var inner = s.Inner(source, -1);
        if (NameWrong(arg, inner, ref untold) is { } inArg) return inArg;
        if (NameWrong(c.Where, inner, ref untold) is { } inWhere) return inWhere;
        // (Which percentile, how many rows: read once, the row that asks `this` there.)
        var once = s.Asked();
        foreach (var a in c.Args)
            if (NameWrong(a, once, ref untold) is { } inArgs) return inArgs;
        // (How many rows `last` takes is a number written or a value of the book: what else stands there is the rows' to say.)
        if (c.Last != null && SameForEveryRow(c.Last) && NameWrong(c.Last, once, ref untold) is { } inLast) return inLast;
        // (Of a window, what its rows are put in order by: a mistake on every row, said where no row reads it too.
        // `true or cumsum(金額 sort 未知列)` went by with nothing said. Code review of 2026-12-17.)
        if (c.IsWindow)
        {
            if (c.Sort != null && Named(source, c.Sort, ref untold) == null && !untold)
                return Err("SR213", $"'{source.Name}' has no column '{SortSaid(c.Sort)}' to sort by (columns: {ColumnNames(source)})");
            return null;
        }
        // (`same`: a column of the rows gone over, held against what the row that asks holds by that name. ByHere.)
        for (int b = 0; b < c.By.Count; b++)
        {
            var by = c.By[b];
            if (Named(source, by, ref untold) == null) return untold ? null : Err("SR213", $"'{source.Name}' has no column '{Syntax.BookParser.Said(by)}' to match by (columns: {ColumnNames(source)})");
            if (s.Table == null && s.Group == null && s.Pivot == null) return ByUnasked(by, source);
            if ((c.ByOf?[b] is PathExpr whose ? PathWrong(whose, s.Asked(), ref untold) : PathWrong(new PathExpr([new NameSeg(by)], 0, 0), s, ref untold)) is { } here) return here;
        }
        if (row && c.Sort != null && Named(source, c.Sort, ref untold) == null && !untold)
            return Err("SR213", $"'{source.Name}' has no column '{SortSaid(c.Sort)}' to sort by (columns: {ColumnNames(source)})");
        return null;
    }

    // Within what an aggregate works on: an aggregate that goes over the same rows and comes to the same on each of
    // them (no table of its own, no `by`, nothing of the row that asks). Null: none.
    // (Said alike by Eval's Aggregate and by AggregateWrong.)
    // (`over`: the table it goes over. Not where each of its rows is a group, a pivot's or a run's: an aggregate that
    // names no table is of that row's group there, another on each. `sum(PIVOT.n * if(count() > 3, 1, 0))`. §11.443.)
    ErrorValue? SameRowsWrong(CallExpr c, Formula f, TableData? over) =>
        c.IsWindow || OfTheSameRows(c.Arg) is not { } again || RowsAreGroups(over) ? null
        : Err("SR216", $"`{f.Slice(again)}` in {c.Name}(…) is of all the rows {c.Name} goes over, the same on each of them, and {c.Name} of it comes to it again: an aggregate is not taken of an aggregate of the same rows. "
            + "Of smaller groups (each second, each id), make them rows first: a pivot with `rows second = floor(time, 1s)` and `col n = count()`, then `max(PIVOT.n)`; in a question, `… show n = count() by second = floor(time, 1s) sort n desc top 1`");

    // `count(重さ = "Error")`, `count(エラー)` of a column of true and false: count(x) is how many rows hold a value of x,
    // and true and false are both values, so it came to every row (769 where 45 were meant) with nothing said. The rows
    // where it holds are `count(where …)`: one way to say it, so the other is refused, not read as it. Said alike by
    // Eval's Aggregate and by AggregateWrong; the column, where the table the aggregate goes over is known (`source`).
    // Soro-Lab r84, DESIGN.md §11.338.
    // `min(at)`, `max(at)`: the place of a row is its file and line as a text, and the least of them is the first in
    // the order of letters (`…log:1000` before `…log:991`, one file before another by its name), not the first row.
    // The first and the last rows the aggregate goes over, in the order of the table, are `first(at)` and `last(at)`:
    // one way to say it, so the other is refused, not read as it. Soro-Lab r87, DESIGN.md §11.343.
    ErrorValue? PlaceOrderedWrong(CallExpr c, Formula f, TableData? source)
    {
        if (c is not { Name: "min" or "max", IsWindow: false, Arg: PathExpr p } || source == null) return null;
        bool place = p.Segs switch
        {
            [NameSeg { Name: "at" }] => true,
            [NameSeg of, NameSeg { Name: "at" }] => of.Name == source.Name,
            _ => false,
        };
        bool untold = false;
        if (!place || Named(source, "at", ref untold) != null || untold) return null;
        string said = f.Slice(p);
        string other = c.Name == "min" ? "first" : "last";
        return Err("SR216", $"{c.Name}({said}) is the {(c.Name == "min" ? "least" : "greatest")} of the places as texts, in the order of their letters (…log:1000 before …log:991, one file before another by its name), not the {other} row: the place of the {other} row it goes over, in the order of '{source.Name}', is {other}({said})");
    }

    // `count(エラー)` in a pivot of logs, or a question by groups of it, of a subset of logs: the subset's rows are all of
    // them, and each group was given the same count of the whole with nothing said. Of each group's rows the subset is a
    // condition, `count(where エラー)`; all of them, the table named, `count(logs where エラー)`: each way says which, and
    // the one that does not is refused. (It was SR216 too while the name was a column of true and false: §11.338.)
    // DESIGN.md §11.349.
    // (With a condition, `count(エラー where 種 = "a")` is the subset as a table, its rows where it holds, as
    // `count(logs where …)` is and `sum(エラー.id where …)` was: only the name alone is refused. It was refused with a
    // condition too, and the way it was told to write left the condition out; of `sum(エラー)` it said
    // `sum(logs where エラー)`, which sums no column. Code review 2026-12-21, low; DESIGN.md §11.355.)
    ErrorValue? SubsetOfGroupsWrong(CallExpr c, TableData grouped)
    {
        if (c.Where != null || c.Arg is not PathExpr { Segs: [NameSeg { Name: var name }] } || !_tables.TryGetValue(name, out var subset)
            || subset.Decl is not { Subset: true, SourceTable: { } of } || of != grouped.Name) return null;
        var (each, all) = c.Name == "count"
            ? ($"count(where {name})", $"count({of} where {name})")
            : ($"{c.Name}(COLUMN where {name})", $"{c.Name}({name}.COLUMN)");
        return Err("SR216", $"'{name}' is the rows of a subset of '{of}', all of them, not those of each group: of each group's rows, {each}; of all of them, {all}");
    }

    // `all(単独, count(拒否 by 元) = 2)`, `col n = count(failed by file)` under a table that has a file: how many groups
    // there are is the same whatever row asks, and a row that has the keys itself meant its own, which is `same`. It was
    // answered, the number of files on every row, where the rows of each row's file were meant: eleven books of the
    // readings wrote `by` so (Soro-Lab r92 to r111), refused until the groups of an aggregate were given this shape.
    // Where no row asks, or the row has no such column, it is the number of groups. Said alike by Eval and by
    // AggregateWrong. DESIGN.md §11.437.
    ErrorValue? GroupsCountedWrong(CallExpr c, TableData? asker)
    {
        if (asker == null || c is not { Name: "count", Where: null, Arg: PathExpr { Segs: [NameSeg { Name: var name }] } } || !_tables.TryGetValue(name, out var groups)
            || groups.Decl is not { Asked: true, IsPivot: true, SourceTable: { } of, PivotRows: { Count: > 0 } keys } || !keys.All(k => asker.Find(k) != null)) return null;
        string by = string.Join(", ", keys.Select(Syntax.BookParser.Said));
        return Err("SR216", $"count({name}) is how many groups there are, one of each {by} of '{of}', the same whatever row asks, and the row that asks, of '{asker.Name}', has a {by} of its own: "
            + $"the rows of '{of}' alike it are `same`, count({of} … same {by}); how many groups there are, said once as a value of the book (`value NAME = count({name})`)");
    }

    ErrorValue? TruthCountedWrong(CallExpr c, Formula f, TableData? source)
    {
        if (c is not { Name: "count", IsWindow: false, Arg: { } arg }) return null;
        string said = f.Slice(arg);
        if (Truth(arg))
        {
            // (Of a table's column, `count(logs.重さ = "Error")`: the table's rows where it holds, `count(logs where 重さ = "Error")`.)
            string? table = FirstPath(arg) is { Segs: [NameSeg of, NameSeg, ..] } && _tables.ContainsKey(of.Name) ? of.Name : null;
            string rows = table == null ? $"where {said}" : $"{table} where {said.Replace(table + ".", "")}";
            return Err("SR216", $"count({said}) counts the rows where `{said}` is true and where it is false alike: the rows where it holds are count({rows})");
        }
        bool untold = false;
        string? counted = arg switch
        {
            PathExpr { Segs: [NameSeg alone] } => alone.Name,
            PathExpr { Segs: [NameSeg of, NameSeg its] } when source != null && of.Name == source.Name => its.Name,
            _ => null,
        };
        if (source != null && counted != null && Named(source, counted, ref untold) is { } column
            && (column.Type.Kind == TypeKind.Bool || column.Decl?.Formula is { } made && Truth(made.Root)))
            return Err("SR216", $"'{counted}' is true or false on every row, and count({said}) counts them all: the rows where it is true are count({(arg is PathExpr { Segs.Count: 2 } ? source.Name + " " : "")}where {counted})");
        return null;
    }

    static PathExpr? FirstPath(Expr e) => e switch
    {
        PathExpr p => p,
        UnaryExpr u => FirstPath(u.Operand),
        BinaryExpr b => FirstPath(b.Left) ?? FirstPath(b.Right),
        MemberExpr m => FirstPath(m.Of),
        CallExpr { IsAggregate: false } c => c.Args.Select(FirstPath).FirstOrDefault(p => p != null),
        _ => null,
    };

    // Whether what an expression comes to is true or false by its form: a comparison, `and`, `or`, `not`, `has`, `in`.
    internal static bool Truth(Expr e) => e switch
    {
        BoolLit => true,
        UnaryExpr { Op: "not" } => true,
        BinaryExpr { Op: "=" or "!=" or "<" or "<=" or ">" or ">=" or "and" or "or" or "has" or "starts" or "ends" or "has word" } => true,
        CallExpr { Name: "lineHas" or "isWorkday", IsAggregate: false } => true,
        _ => false,
    };

    CallExpr? OfTheSameRows(Expr? e) => e switch
    {
        CallExpr { IsAggregate: true, IsWindow: false, Name: not ("first" or "last"), By.Count: 0 } c
            when (c.Arg == null || c.Arg is PathExpr { Segs: [NameSeg head, ..] } p && !_tables.ContainsKey(head.Name) && head.Name != This && !SaysThis(p))
                && (c.Where == null || !SaysThis(c.Where)) && c.Args.Count == 0 => c,
        CallExpr { IsAggregate: true } => null,
        CallExpr c => c.Args.Select(OfTheSameRows).FirstOrDefault(found => found != null),
        UnaryExpr u => OfTheSameRows(u.Operand),
        BinaryExpr b => OfTheSameRows(b.Left) ?? OfTheSameRows(b.Right),
        MemberExpr m => OfTheSameRows(m.Of),
        _ => null,
    };

    // The table an aggregate names with one of its columns, as QualifiedTable finds it (by the same reading: see TableNamedIn).
    TableData? QualifiedHere(CallExpr call, Ctx s, ref bool untold)
    {
        var here = new TablesHere(this, s, true);
        var named = TableOf(call, ref here, GroupsOf(s));
        untold |= here.Untold;
        return named;
    }

    // The functions whose arguments are each worked out where the function stands, whatever they come to.
    static readonly HashSet<string> OfTheRow = ["if", "abs", "round", "floor", "ceil", "mod", "sqrt", "exp", "ln", "log10", "ended", "lineHas", ".at", ".xAt", ".xAtError", ".inRange", ExprParser.Weighted];

    // The functions Scalar knows by their names (those it takes by their shape, the words of time, `in` and the values
    // side by side, are told before). Made when first asked for: of lists of other files of this class.
    static HashSet<string>? _scalars;
    static HashSet<string> Scalars => _scalars ??=
    [
        .. PlaceFunctions, .. TextFunctions, "formula", "lineHas", "rowOf", "above", "if", "agree", "compared", "differing", ExprParser.RowsBegan, ExprParser.Weighted, "ended", "abs", "round", "floor", "ceil", "mod",
        "workday", "workdays", "isWorkday", "sqrt", "pi", "exp", "ln", "log10", "asof", "month", "year", "day", "hour", "minute", "second", "weekday", "week", "yearMonth", ".at", ".xAt", ".xAtError", ".inRange",
    ];

    // A function that is no aggregate, as Scalar takes it. Of one whose arguments are not known to be read where it
    // stands, nothing is said.
    ErrorValue? ScalarWrong(CallExpr c, Ctx s, ref bool untold)
    {
        // (`after X`, `before X within W`, `around X within W`, `during ROW`, `at MOMENT`: of the rows read here, and X
        // read where the formula stands, by the row that asks or at the margin. AfterOrBefore, During, At.)
        if (c.Name is "after" or "before" && c.Args.Count is 1 or 2 || c.Name == "around" && c.Args.Count is 2 or 3
            || c.Name == "during" && c.Args.Count is 1 or 2 || c.Name == "at" && c.Args.Count == 1 || c.Name == ExprParser.RowsFrom)
        {
            var on = s;
            while (on != null && on.Table == null) on = on.Outer;
            if (on == null) return null;
            // (Read as the rows read it: the row that asks is `this`, a name alone a name of the book. Ctx.Asking.)
            var outer = (on.Outer ?? new Ctx(null, 0, null, s.Formula, null)).Asked();
            // (Several moments, `around A, B within 1s`: each.)
            foreach (var a in c.Args.SelectMany(a => a is CallExpr { Name: ExprParser.Moments } several ? several.Args : [a]))
            {
                // (The rows of a table as moments, `around 落ち`, `around 終わらない.開始`: no one value, and meant so.)
                if (c.Name is "around" or ExprParser.RowsFrom && (a is CallExpr { Name: ExprParser.RowsKept } || ManyMoments(a, on.Table!) != null)) continue;
                if (NameWrong(a, outer, ref untold) is { } inMoment)
                    return c.Name == ExprParser.RowsFrom || !ReferenceEquals(a, c.Args[0]) && !(c.Args[0] is CallExpr { Name: ExprParser.Moments } several && several.Args.Contains(a)) ? inMoment : (ErrorValue)OfTheRowsAsked(inMoment, a, on.Table, outer, c.Name);
            }
            return null;
        }
        if (c.Name == "in" && c.Args is [var of, TextLit]) return NameWrong(of, s, ref untold);
        bool across = c.Args.Count >= 2 && ExprParser.AcrossTheRow.Contains(c.Name);
        // (A function there is none of: so on every row, as Scalar says it where a row comes to it.)
        if (!across && !Scalars.Contains(c.Name))
        {
            Flag(c, s);
            return NoFunction(c, s);
        }
        if (!(across || OfTheRow.Contains(c.Name) || TextFunctions.Contains(c.Name))) return null;
        foreach (var a in c.Args)
            if (NameWrong(a, s, ref untold) is { } inArgs) return inArgs;
        return null;
    }
}
