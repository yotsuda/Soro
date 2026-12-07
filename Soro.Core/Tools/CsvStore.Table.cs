using Soro.Syntax;

namespace Soro;

/// <summary>
/// One change a book's table asks of the CSV file it reads (made in the book's preview): a cell, a row added or
/// taken out, a column added, renamed or taken out. Rows are named by the line of the file they are written on
/// (from 0, as the book read it), columns by their place in the file.
/// </summary>
public sealed record TableOp(string File, string Kind)
{
    public const string Set = "set", Append = "append", DeleteLines = "deleteLines", AddColumn = "addColumn", RenameColumn = "renameColumn", DeleteColumn = "deleteColumn";

    public int Line { get; init; }
    public int Last { get; init; }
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

        // Rows taken out, from the end of the file to its start (so that taking some out does not move the others).
        var cut = ops.Where(o => o.Kind == TableOp.DeleteLines).OrderByDescending(o => o.Line).ToList();
        var rest = ops.Where(o => o.Kind != TableOp.DeleteLines).ToList();
        var result = Together(() =>
        {
            var said = new SheetChange(true, "", []);
            foreach (var op in rest)
            {
                if (op.Kind == TableOp.Set)
                {
                    int row = RowAtLine(op.Line);
                    if (row < 0) return SheetChange.Refuse("The row is not in the file any more. Nothing more was changed.");
                    said = Change(row, 1, s => s.SetCell(0, op.Field, op.Value));
                }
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
            foreach (var op in cut)
            {
                int first = RowAtLine(op.Line), last = RowAtLine(op.Last);
                if (first < 0 || last < first) return SheetChange.Refuse("The rows are not in the file any more. Nothing more was changed.");
                _group!.Add(new Step(first + 1, 0, Splice(first + 1, last - first + 1, [])));
            }
            return said;
        });
        if (_view != null) _view = View(_filters);
        return result;
    }
}
