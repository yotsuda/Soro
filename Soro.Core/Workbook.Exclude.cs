using System.Collections.Concurrent;
using Soro.Syntax;

namespace Soro;

// Cells of the file left out of every calculation, with why (`exclude 記録2 where 長さ = 70 "数え間違い"` under a table,
// DESIGN.md §11.201). The data is as it is: a cell left out reads as empty wherever it is read (GetCell, the one gate
// every cell of a table goes through, so no way of calculating sees it otherwise), and is shown struck through, with
// its value, where the table is shown. The lines are of the table's shape: a change of them reads the table again.
public sealed partial class Workbook
{
    // Of each column a table leaves cells out of: which rows, with what was read to tell (null: it leaves none out).
    readonly ConcurrentDictionary<Column, Calc?> _excluded = new();

    /// <summary>Whether this cell of the file is left out by an `exclude` of its table.</summary>
    internal bool IsExcluded(TableData t, int row, Column c) =>
        c.Kind == ColumnKind.Data && t.Decl.Excludes.Count > 0 && LeftOut(t, row, c);

    // The same, as a cell is read: what decides it (the whole of the columns its conditions read, and the values of the
    // book) is read too, so that what reads the cell is worked out again when those change, as when the cell does. (The
    // columns alone were noted: `exclude v where n > limit`, and a sum of v stayed what it was when `value limit` was
    // changed. DESIGN.md §11.374.)
    // (While the table's column of times is being found, a cell is read as it is written: which column holds times is
    // told by what the file holds, and a condition that asks for a time, `exclude v where after 2027-01-02 "…"`, asked
    // for the column that was being found by reading the cells it leaves out: it was told there is none, and said so
    // of every row. What is worked out meanwhile of such a cell is not kept. DESIGN.md §11.446.)
    bool LeftOut(TableData t, int row, Column c)
    {
        if (t_findingTime is { Count: > 0 } finding && finding.Contains(t))
        {
            if (LeavesOut(t, c) != null) t_foundMeanwhile++;
            return false;
        }
        return ExcludedRows(t, c) is { } left && row < left.Length && left[row];
    }

    // The lines that leave cells out of a column, as they are written; null: none.
    static string? LeavesOut(TableData t, Column c) => t.Decl.Excludes.Count == 0 ? null
        : string.Join("\u001f", t.Decl.Excludes.Where(e => e.Columns.Contains(c.Name)).Select(e => e.Condition.Text)) is { Length: > 0 } said ? said : null;

    // What was read to tell which cells of a column are left out is what its cells are made of too: noted to its unit once
    // they are worked out, so that the next version takes them only where the same are left out.
    void ReadToLeaveOut(Column c, Calc unit)
    {
        if (!_excluded.TryGetValue(c, out var told) || told == null) return;
        foreach (var read in told.Reads.Keys) unit.Read(read, false);
        if (told.Loose) unit.Loose = true;
    }

    readonly object _excluding = new();

    bool[]? ExcludedRows(TableData t, Column c)
    {
        if (_excluded.TryGetValue(c, out var known))
        {
            if (known != null) Recall(known);
            return (bool[]?)known?.Made;
        }
        var of = t.Decl.Excludes.Where(e => e.Columns.Contains(c.Name)).ToList();
        if (of.Count == 0) { _excluded.TryAdd(c, null); return null; }
        // Found once, whole, by one thread: the condition is asked of every row, which a calculation of rows side by
        // side may not do (it is done again one row after another). The condition reads only columns of the file that
        // leave nothing out (ExcludeWrong), so finding them asks for no cell of a column being found.
        Alone($"finding the cells '{t.Name}' leaves out of '{c.Name}'");
        lock (_excluding)
        {
            if (!_excluded.TryGetValue(c, out known)) _excluded[c] = known = Remember(() => RowsLeftOut(t, of));
            else if (known != null) Recall(known);
            return (bool[]?)known?.Made;
        }
    }

    bool[] RowsLeftOut(TableData t, List<ExcludeDecl> of)
    {
        var left = new bool[t.RowCount];
        foreach (var e in of.Where(e => ExcludeWrong(t, e) == null))
        {
            // (A row the condition cannot be told for is not left out, and is said: an `exclude` that fails on its
            // rows left nothing out without a word, or with "no row is so". An empty cell that leaves it unsaid
            // is a row that is not so, as for a `where`.)
            (int First, int Count, string Why) untold = (-1, 0, "");
            for (int r = 0; r < left.Length; r++)
            {
                if (left[r]) continue;
                var v = Chooses(Eval(e.Condition.Root, new Ctx(t, r, null, e.Condition, null)));
                if (v is BoolValue b) { left[r] = b.B; continue; }
                if (untold.Count++ == 0) (untold.First, untold.Why) = (r, v is ErrorValue failed ? failed.Message : $"it is {Kind(v)}, and a condition is true or false");
            }
            if (untold.Count > 0) _excludeUntold.TryAdd(e, untold);
        }
        return left;
    }

    // Of an `exclude` whose condition could not be told for some rows: the first of them, how many, and why.
    readonly ConcurrentDictionary<ExcludeDecl, (int First, int Count, string Why)> _excludeUntold = new(ReferenceEqualityComparer.Instance);

    // What is wrong with an `exclude`, or null: the columns it leaves cells out of are of the file, and its condition
    // reads columns of the file that leave nothing out (a calculated column, or one left out, would read what it is
    // deciding), and no name that nothing is called by (so on every row, whichever side of an `or` decides there:
    // `exclude 長さ where 長さ2 = 70 or 班 = "A"` left out the rows of A and said nothing of 長さ2. See WrongName).
    (string Code, string Message)? ExcludeWrong(TableData t, ExcludeDecl e)
    {
        foreach (var name in e.Columns)
            if (t.Find(name) is not { } column) return ("SR273", $"'{t.Name}' has no column '{name}' (columns: {ColumnNames(t)})");
            else if (column.Kind != ColumnKind.Data) return ("SR273", $"'{name}' is calculated: `exclude` leaves out cells of the file (a measurement as it was written). A calculated cell is made empty in its formula, if(CONDITION, empty, …)");
        // (Of its own row: what other rows come to, `長さ = max(長さ)`, would be read again for each part of the file.)
        if (Aggregate(e.Condition.Root) != null) return ("SR273", $"the condition `{e.Condition.Text}` adds up rows: say the rows to leave out by what each holds (length = 70cm, day = 2027-01-31)");
        var targets = t.Decl.Excludes.SelectMany(x => x.Columns).ToHashSet();
        foreach (var name in Names(e.Condition.Root).Distinct())
            if (t.Find(name) is { } read && (read.Kind != ColumnKind.Data || targets.Contains(name)))
                return ("SR273", read.Kind != ColumnKind.Data
                    ? $"the condition reads '{name}', which is calculated: say the rows by the columns of the file (a key, a length, a date)"
                    : $"the condition reads '{name}', which has cells left out itself: say the rows by columns that leave nothing out");
        // (By the time of each row, `after 2027-01-02`: the table's column of times is read, with no name written. One
        // that leaves cells out, its own among them, would be read to tell which. DESIGN.md §11.446.)
        if (TimeWord(e.Condition.Root) && TimeOf(t) is { } time && targets.Contains(time.Name))
            return ("SR273", $"the condition tells the rows by their time, '{time.Name}', which has cells left out itself: say the rows by columns that leave nothing out");
        // (After the others: what is left reads columns of the file that leave nothing out, and no cell is read for this.)
        if (WrongName(e.Condition.Root, new Ctx(t, 0, null, e.Condition, null)) is { } unknown) return (unknown.Code, unknown.Message);
        return null;
    }

    // Whether a condition is said with a word of time of the row itself (`after …`, `at …`, `around … within …`).
    static bool TimeWord(Expr e) => e switch
    {
        CallExpr c when ExprParser.OfTime(c) => true,
        CallExpr { IsAggregate: true } => false,
        CallExpr c => c.Args.Any(TimeWord),
        UnaryExpr u => TimeWord(u.Operand),
        MemberExpr m => TimeWord(m.Of),
        BinaryExpr b => TimeWord(b.Left) || TimeWord(b.Right),
        _ => false,
    };

    // Each `exclude`: what is wrong with it, or how many cells it leaves out, which, and why. Said, as what the book does
    // not use is a thing the reader is to know.
    void SayExcluded()
    {
        foreach (var t in Tables.Where(t => t.Decl.Excludes.Count > 0))
            foreach (var e in t.Decl.Excludes)
            {
                if (ExcludeWrong(t, e) is var (code, wrong)) { Error(code, $"exclude: {wrong}", e.At, t.Name); continue; }
                var cells = new List<string>();
                foreach (var name in e.Columns)
                {
                    var c = t.Find(name)!;
                    if (ExcludedRows(t, c) is not { } left) continue;
                    for (int r = 0; r < left.Length; r++)
                        if (left[r] && Eval(e.Condition.Root, new Ctx(t, r, null, e.Condition, null)) is BoolValue { B: true })
                            cells.Add($"{name} of {PlaceName(t, r) ?? $"row {r + 1}"} ({Format(ParseData(c.Raw![r], c)).Trim()})");
                }
                if (_excludeUntold.TryGetValue(e, out var untold))
                {
                    string which = untold.Count > 1
                        ? $"{untold.Count:#,0} of the {t.RowCount:#,0} rows of '{t.Name}' (the first: {Quote(RowLabel(t, untold.First))})"
                        : $"the row {Quote(RowLabel(t, untold.First))} of '{t.Name}'";
                    Error("SR273", $"exclude: `{e.Condition.Text}` cannot be told for {which}: {untold.Why}. Nothing is left out there", e.At, t.Name);
                    // (Not "no row is so" beside it: of the rows it could not be told for, that is not known.)
                    if (cells.Count == 0) continue;
                }
                Say(cells.Count == 0
                    ? new Diagnostic("SR273", Severity.Warning, $"exclude {string.Join(", ", e.Columns)} where {e.Condition.Text}: no row of '{t.Name}' is so, and nothing is left out", 0, t.Name)
                    : new Diagnostic("SR273", Severity.Info, $"{(cells.Count == 1 ? "1 cell is" : $"{cells.Count} cells are")} left out of every calculation: {string.Join(", ", cells.Take(8))}{(cells.Count > 8 ? ", …" : "")}. Why: {e.Reason}", 0, t.Name), e.At);
            }
    }

    /// <summary>A cell left out, as it is shown: its value struck through (`~~15.13~~`), with nothing calculated of it.</summary>
    internal string? ShownExcluded(TableData t, int row, Column c) =>
        IsExcluded(t, row, c) && c.Raw is { } raw ? $"~~{Format(ParseData(raw[row], c)).Trim()}~~" : null;
}
