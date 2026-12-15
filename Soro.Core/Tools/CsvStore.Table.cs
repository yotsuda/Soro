using Soro.Syntax;

namespace Soro;

/// <summary>
/// One change a book's table asks of the CSV file it reads (made in the book's preview): a cell, a row added or
/// taken out, a column added, renamed or taken out. Columns are named by their place in the file; rows by their place
/// (from 0, under the header) in the file as the book read it, which may be older than the file now: the grid follows
/// them to where they are now (DESIGN.md §11.45).
/// </summary>
public sealed record TableOp(string File, string Kind)
{
    public const string Set = "set", Append = "append", DeleteRows = "deleteRows", AddColumn = "addColumn", RenameColumn = "renameColumn", DeleteColumn = "deleteColumn";

    /// <summary>The row, and for rows taken out the last of them.</summary>
    public int Row { get; init; }
    public int Last { get; init; }

    /// <summary>The version of the file's grid the book read the rows in (<see cref="CsvStore.Version"/>); null: the file as it lies on the disk.</summary>
    public int? Read { get; init; }

    /// <summary>The tree the book read the file as: the server tells the grid's version by it. Not sent on.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public Syntax.CsvTree? Of { get; init; }

    public int Field { get; init; }
    public string Value { get; init; } = "";
    public string[] Fields { get; init; } = [];
}

// What a book's table changes in the file, from the book's preview. The file is this grid's: the change is made here,
// so that the grid shows it, VS Code marks the file as changed, and Undo and Save are the file's own.
public sealed partial class CsvStore
{
    string Quoted(string field) =>
        field.IndexOfAny([Delimiter, '"', '\n', '\r']) >= 0 ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;

    /// <summary>
    /// Makes the changes, as one step that Undo takes back (changes of one kind: cells and rows together, or one
    /// change of a column). The rows are those of the file, whatever this grid filters or sorts.
    /// </summary>
    public SheetChange Table(IReadOnlyList<TableOp> ops)
    {
        if (ReadOnly) return SheetChange.Refuse("The file is shown to be read: nothing is changed in it.");
        if (ops.Count == 0) return new SheetChange(true, "", []);
        foreach (var op in ops)
            foreach (var text in op.Fields.Prepend(op.Value))
                if (Unwritable(text) is { } refused) return refused;
        // A column: every record is written anew (see Reshape), one change by itself.
        if (ops[0].Kind is TableOp.AddColumn or TableOp.RenameColumn or TableOp.DeleteColumn)
        {
            var op = ops[0];
            if (op.Kind == TableOp.RenameColumn) return RenameColumn(op.Field, op.Value);
            if (op.Kind == TableOp.DeleteColumn) return DeleteColumns(op.Field, op.Field);
            // (A file with nothing in it: the name is its first line.)
            if (RecordCount == 0)
            {
                _addedColumns = Math.Max(_addedColumns, 1);
                Done([new Step(0, 1, Splice(0, 0, [Written([Quoted(op.Value) + "\n"])]))]);
                if (_view != null) _view = View(_filters);
                return new SheetChange(true, "", []);
            }
            return InsertColumn(ColumnCount, op.Value);
        }

        // The rows where they are now, before anything is changed: what is changed here is no change the book has read.
        // Rows taken out go from the end of the file to its start (so that taking some out does not move the others).
        var now = new Dictionary<TableOp, (int Row, int Last)>();
        foreach (var op in ops.Where(o => o.Kind is TableOp.Set or TableOp.DeleteRows))
        {
            // (Asked here and not through the server: the tree the book read tells the version.)
            int? read = op.Read ?? (op.Of is { } of ? VersionOf(of) : null);
            int row = RowNow(op.Row, read), last = op.Kind == TableOp.Set ? row : RowNow(op.Last, read);
            if (row < 0 || last < 0 || last - row != (op.Kind == TableOp.Set ? 0 : op.Last - op.Row))
                return SheetChange.Refuse(Gone);
            now[op] = (row, last);
        }
        // (Two that take out the same rows, or rows that overlap, take each row out once: the rows taken out, as runs.)
        var gone = new SortedSet<int>();
        foreach (var op in ops.Where(o => o.Kind == TableOp.DeleteRows))
            for (int r = now[op].Row; r <= now[op].Last; r++) gone.Add(r);
        var cut = new List<(int First, int Last)>();
        foreach (int r in gone)
            if (cut.Count > 0 && cut[^1].Last == r - 1) cut[^1] = (cut[^1].First, r);
            else cut.Add((r, r));
        cut.Reverse();
        var rest = ops.Where(o => o.Kind != TableOp.DeleteRows).ToList();
        var result = Together(() =>
        {
            var said = new SheetChange(true, "", []);
            foreach (var op in rest)
            {
                if (op.Kind == TableOp.Set)
                    said = Change(now[op].Row, 1, s => s.SetCell(0, op.Field, op.Value));
                else if (op.Kind == TableOp.Append)
                {
                    if (RecordCount == 0) return SheetChange.Refuse("The file has no header yet: name a column first.");
                    var record = string.Join(Delimiter, op.Fields.Select(Quoted)) + LineBreak;
                    _addedColumns = Math.Max(_addedColumns, op.Fields.Length);
                    _group!.Add(new Step(RecordCount, 1, Splice(RecordCount, 0, [Written([record])])));
                }
                else return SheetChange.Refuse($"'{op.Kind}' is not a change of a table.");
                if (!said.Ok) return said;
            }
            // (All in one pass over the pieces: rows here and there under a filter, taken out one run at a time, went over
            // every piece for each run. 2nd code review, M11; DESIGN.md §11.210. The steps from the end, as before.)
            var runs = cut.AsEnumerable().Reverse().Select(c => (Start: c.First + 1, Remove: c.Last - c.First + 1, Insert: new List<Piece>())).ToList();
            var removed = runs.Count > 0 ? SpliceAll(runs) : [];
            for (int i = runs.Count - 1; i >= 0; i--) _group!.Add(new Step(runs[i].Start, 0, removed[i]));
            return said;
        });
        if (_view != null) _view = View(_filters);
        return result;
    }
}
