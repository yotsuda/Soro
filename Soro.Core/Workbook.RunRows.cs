using Soro.Syntax;

namespace Soro;

// A row of a pair of runs is its run: the rows of its source that are close in time, from the first to the last (of its
// `by`). It was made as a row of a `start` and an `end` is, the row that begins it with the time it ended beside it, and
// so `count()` under it counted the rows of the pair, `countDistinct(file)` the files their first rows are in, and a
// name alone read the first row's cell: how many rows a run has was `count(SOURCE during this same K)`, written out,
// while the same runs as the groups of a question (`by r = runs(time gap 10min)`) said it with `count()`. Two
// processes wrote of one outage into two files, and `same file` on the run's row kept the file of its first row
// (Soro-Lab r117, r127, r129). An aggregate that names no table goes over the rows of the run, as under a pivot it
// goes over the rows behind the pivot's row; and the row has the columns a group has, what it is `by` and what the
// pair calculates, not those of one of its rows (that row is `began`: `began.message`). DESIGN.md §11.435.
public sealed partial class Workbook
{
    // The table whose rows the runs of a pair are made of, where a table is such a pair; null: any other table.
    // (A subset of the pair is rows of it: each its run.)
    static TableData? RunSource(TableData? t)
    {
        // (And the rows of a pair its `where` keeps: TableDecl.RowsOfPair.)
        while (t is { RunsOf: null, Source: { } of } && (t.Decl.Subset || t.Decl.RowsOfPair)) t = of;
        return t is { RunsOf: not null, Source: { } source } ? source : null;
    }

    static bool OfRuns(TableDecl d) => d is { IsPair: true, PairRunOf: not null };

    // Whether each row of a table is a group of rows of another: a pivot's, a run's. An aggregate that names no table
    // is of that group on such a row, wherever the row is read.
    static bool RowsAreGroups(TableData? t) => t != null && (t.Groups != null || RunSource(t) != null);

    // What goes over the rows alike a row in what the pair is `by` and the run it is in: one for a pair, as the rows of
    // its groups are looked up by it.
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<TableDecl, CallExpr> _runsAlike = new();

    // The rows of the run a row of a pair of runs is. An error: what was wrong (a cell of its `by` failed).
    Value? RunRows(TableData pair, int row, TableData source, Formula formula, out RowSet run)
    {
        run = new RowSet(source, NoRows);
        while (pair is { RunsOf: null, Source: { } of }) (pair, row) = (of, pair.SourceRow(row));
        var decl = pair.RunsOf!;
        if (source.Find(decl.PairRunOf!) == null) return Err("SR209", $"the rows '{pair.Name}' is made from cannot be read");
        var alike = _runsAlike.GetValue(decl, static d => new CallExpr("count", true, [], null, null, [.. d.PairBy, d.PairRunOf!], null, 0, 0));
        IReadOnlyList<int> rows = new AllRows(source.RowCount);
        Note(source.Rows);
        if (MatchedBy(alike, new Ctx(source, pair.SourceRow(row), null, formula, null), source, ref rows, out _) is { } wrong) return wrong;
        run = new RowSet(source, rows);
        return null;
    }
}
