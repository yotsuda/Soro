using System.Collections.Concurrent;
using Soro.Syntax;

namespace Soro;

// Cells of the file left out of every calculation, with why (`exclude 記録2 where 長さ = 70 "数え間違い"` under a table,
// DESIGN.md §11.201). The data is as it is: a cell left out reads as empty wherever it is read (GetCell, the one gate
// every cell of a table goes through, so no way of calculating sees it otherwise), and is shown struck through, with
// its value, where the table is shown. The lines are of the table's shape: a change of them reads the table again.
public sealed partial class Workbook
{
    // Of each column a table leaves cells out of: which rows (null while they are being found).
    readonly ConcurrentDictionary<Column, bool[]?> _excluded = new();

    /// <summary>Whether this cell of the file is left out by an `exclude` of its table.</summary>
    internal bool IsExcluded(TableData t, int row, Column c) =>
        c.Kind == ColumnKind.Data && t.Decl.Excludes.Count > 0 && ExcludedRows(t, c) is { } left && row < left.Length && left[row];

    // The same, as a cell is read: what decides it (the columns its conditions read) is read too, so that what reads the
    // cell is worked out again when those change, as when the cell does.
    bool LeftOut(TableData t, int row, Column c)
    {
        if (ExcludedRows(t, c) is not { } left) return false;
        // (The whole of each: a condition may read other rows, `長さ = max(長さ)`.)
        foreach (var read in _decidedBy.GetOrAdd(c, _ => [.. t.Decl.Excludes.Where(e => e.Columns.Contains(c.Name)).SelectMany(e => Names(e.Condition.Root)).Distinct().Select(t.Find).OfType<Column>()]))
            Note(t, read);
        return row < left.Length && left[row];
    }

    readonly ConcurrentDictionary<Column, Column[]> _decidedBy = new();

    readonly object _excluding = new();

    bool[]? ExcludedRows(TableData t, Column c)
    {
        if (_excluded.TryGetValue(c, out var known)) return known;
        var of = t.Decl.Excludes.Where(e => e.Columns.Contains(c.Name)).ToList();
        if (of.Count == 0) { _excluded.TryAdd(c, null); return null; }
        // Found once, whole, by one thread: the condition is asked of every row, which a calculation of rows side by
        // side may not do (it is done again one row after another). The condition reads only columns of the file that
        // leave nothing out (ExcludeWrong), so finding them asks for no cell of a column being found.
        Alone($"finding the cells '{t.Name}' leaves out of '{c.Name}'");
        lock (_excluding)
        {
            if (_excluded.TryGetValue(c, out known)) return known;
            var left = new bool[t.RowCount];
            foreach (var e in of.Where(e => ExcludeWrong(t, e) == null))
                for (int r = 0; r < left.Length; r++)
                    if (!left[r] && Eval(e.Condition.Root, new Ctx(t, r, null, e.Condition, null)) is BoolValue { B: true }) left[r] = true;
            _excluded[c] = left;
            return left;
        }
    }

    // What is wrong with an `exclude`, or null: the columns it leaves cells out of are of the file, and its condition
    // reads columns of the file that leave nothing out (a calculated column, or one left out, would read what it is
    // deciding).
    string? ExcludeWrong(TableData t, ExcludeDecl e)
    {
        foreach (var name in e.Columns)
            if (t.Find(name) is not { } column) return $"'{t.Name}' has no column '{name}' (columns: {ColumnNames(t)})";
            else if (column.Kind != ColumnKind.Data) return $"'{name}' is calculated: `exclude` leaves out cells of the file (a measurement as it was written). A calculated cell is made empty in its formula, if(CONDITION, empty, …)";
        // (Of its own row: what other rows come to, `長さ = max(長さ)`, would be read again for each part of the file.)
        if (Aggregate(e.Condition.Root) != null) return $"the condition `{e.Condition.Text}` adds up rows: say the rows to leave out by what each holds (長さ = 70cm, 日付 = 2027-01-31)";
        var targets = t.Decl.Excludes.SelectMany(x => x.Columns).ToHashSet();
        foreach (var name in Names(e.Condition.Root).Distinct())
            if (t.Find(name) is { } read && (read.Kind != ColumnKind.Data || targets.Contains(name)))
                return read.Kind != ColumnKind.Data
                    ? $"the condition reads '{name}', which is calculated: say the rows by the columns of the file (a key, a length, a date)"
                    : $"the condition reads '{name}', which has cells left out itself: say the rows by columns that leave nothing out";
        return null;
    }

    // Each `exclude`: what is wrong with it, or how many cells it leaves out, which, and why. Said, as what the book does
    // not use is a thing the reader is to know.
    void SayExcluded()
    {
        foreach (var t in Tables.Where(t => t.Decl.Excludes.Count > 0))
            foreach (var e in t.Decl.Excludes)
            {
                if (ExcludeWrong(t, e) is { } wrong) { Error("SR273", $"exclude: {wrong}", e.At, t.Name); continue; }
                var cells = new List<string>();
                foreach (var name in e.Columns)
                {
                    var c = t.Find(name)!;
                    if (ExcludedRows(t, c) is not { } left) continue;
                    for (int r = 0; r < left.Length; r++)
                        if (left[r] && Eval(e.Condition.Root, new Ctx(t, r, null, e.Condition, null)) is BoolValue { B: true })
                            cells.Add($"{name} of {PlaceName(t, r) ?? $"row {r + 1}"} ({Format(ParseData(c.Raw![r], c)).Trim()})");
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
