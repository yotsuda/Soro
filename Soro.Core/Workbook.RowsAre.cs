namespace Soro;

// What a row of a table is, found in one place. A table is written as a table, a pivot, a pair or a compare, and that is
// one thing (what a reader is told it is: TableDecl); what its rows are is another, and it does not end at the table: a
// subset of a pair of runs has runs for rows, a pair with a `where` is two tables, a table made from a pivot has the
// pivot's rows. Each place that asked walked to what the table is made from by itself, and stopped where it thought to.
// DESIGN.md §11.468.
public sealed partial class Workbook
{
    // What a row of a table is. Found when first asked, and kept by the table (which forgets it when it is given
    // another source, other groups or another run: TableData.RowsKnown).
    internal RowsAre RowsOf(TableData t)
    {
        var known = t.RowsKnown;
        if (known == null) t.RowsKnown = known = RowsLookedAt(t);
#if DEBUG
        // (What is kept is what would be found now: a table it is made from was not changed after it was asked.)
        else if (RowsLookedAt(t) is var now && now != known)
            throw new InvalidOperationException($"what a row of '{t.Name}' is was kept ({known}) and is no longer so ({now})");
#endif
        return known;
    }

    // The one place that walks from a table to what it is made from, to say what its rows are.
    RowsAre RowsLookedAt(TableData t)
    {
        // The pair, by the names the book says: through whatever is made from it.
        TableData? pair = null;
        var of = t;
        for (int depth = 0; of != null && depth < 32; depth++, of = of.Decl.SourceTable is { } from && from != of.Name && _tables.TryGetValue(from, out var under) ? under : null)
            if (of.Decl is { IsPair: true, PairStart: not null, PairEnd: not null }) { pair = of; break; }

        // The pivot, by what the rows are taken from: not through a pair or a compare, nor a pivot that could not be made.
        TableData? pivot = null;
        of = t;
        for (int depth = 0; of != null && depth < 32; depth++, of = of.Source)
        {
            if (of.Groups != null) { pivot = of; break; }
            if (of.Decl.IsPivot || of.Decl.IsPair || of.Decl.IsCompare) break;
        }

        // The rows the runs of a pair are made of: from the pair, a subset of it, or the rows of it a `where` keeps.
        var runs = t;
        while (runs is { RunsOf: null, Source: { } rowsOf } && (runs.Decl.Subset || runs.Decl.RowsOfPair)) runs = rowsOf;
        var behind = runs is { RunsOf: not null, Source: { } source } ? source : null;

        // The pair as the book wrote it: of a pair with a `where`, the one with every row, which says what begins and ends.
        var written = t.Decl.IsPair ? (t.Decl.KeptAs == null ? t : null)
            : t.Decl.RowsOfPair && t.Decl.SourceTable is { } whole && _tables.TryGetValue(whole, out var every) && every.Decl.IsPair ? every : null;

        return new RowsAre(pair, pivot, behind, written, t.Groups != null ? RowKind.Groups : t.Decl.IsCompare ? RowKind.Compared : RowKind.Plain);
    }

    // A row of a table as the table under all it is made from has it: that table and the row there, each table on the
    // way taking the row from the next. It ends at a pivot (a row of one is of no one row under it), and where the row
    // is of no row under it (one a `full join` added: the row is then outside the table it ends at).
    static (TableData Table, int Row) RowUnder(TableData t, int row)
    {
        while (!t.Decl.IsPivot && t.Source != null && row >= 0 && row < t.RowCount)
        {
            row = t.SourceRow(row);
            t = t.Source;
        }
        return (t, row);
    }

    // The pair a table is, or is made from (`table 未完 from ジョブ`): its rows are rows of the pair.
    TableData? PairOf(TableData? of) => of == null ? null : RowsOf(of).Pair;

    // The pivot a table is, or takes its rows from (`table 多い from 日別`, with a `where`, a `sort`, columns of its own;
    // a table made from that one): its rows are rows of the pivot, each the time from the first of the rows it is made
    // of to the last, as the rows of a table made from a pair are the pair's (PairOf). They were moments, the time the
    // row began: `count(X where at 印)` was the rows begun at that very time where the pivot's are those it falls in,
    // `during X["b"]` was refused and `after X["b"]` was after it began. DESIGN.md §11.465.
    TableData? GroupsOf(TableData? of) => of == null ? null : RowsOf(of).Pivot;

    // The table whose rows the runs of a pair are made of, where a table is such a pair; null: any other table.
    // (A subset of the pair is rows of it: each its run. And the rows of a pair its `where` keeps: TableDecl.RowsOfPair.)
    TableData? RunSource(TableData? t) => t == null ? null : RowsOf(t).RunBehind;

    /// <summary>
    /// The pair a table of the book is, as the book wrote it: itself, or, of a pair with a `where`, the pair with every
    /// row that its rows are kept of (TableDecl.RowsOfPair), which has what the pair says of itself (what begins and
    /// ends a row, its `by`, its run). Null: no pair. What is said of a pair is said of both: it was asked of
    /// `Decl.IsPair` alone, and a pair lost what is said of it when a `where` was written under it (the rows that end
    /// what nothing began, SR262; a count by the time alone, SR318; how many runs by the time alone).
    /// </summary>
    public TableData? PairWritten(TableData t) => RowsOf(t).Written;
}
