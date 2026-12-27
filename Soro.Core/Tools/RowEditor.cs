using Soro.Syntax;

namespace Soro;

/// <summary>
/// One change to the rows of a table that reads a CSV file.
/// `set` puts <see cref="Value"/> in <see cref="Column"/> of <see cref="Row"/>; `delete` removes
/// <see cref="Row"/>; `add` appends a row made of <see cref="Values"/> (column to text).
/// A row is named by its key (`設計`, or `2027-01, 外注費` for a key of two columns); in a table
/// without a key, by its position: `#3` is the third row of data.
/// </summary>
public sealed record RowOp(string Op, string? Row = null, string? Column = null, string? Value = null, Dictionary<string, string>? Values = null);

/// <summary>
/// Changes the data of a book: the cells of the CSV files, never the book. All the changes of a
/// call are written or none are, and a change that would leave the table unreadable is taken back.
/// </summary>
public static class RowEditor
{
    /// <summary>For tests: another program writing a file after it was opened here and before it is saved.</summary>
    [ThreadStatic] internal static Action<string>? BeforeSaving;

    /// <param name="refused">Asked of each file before any is written: why it may not be (then nothing is written), or null.</param>
    public static (bool Written, string Message) Apply(string bookPath, string tableName, IReadOnlyList<RowOp> ops, Func<string, string?>? refused = null, CancellationToken cancel = default)
    {
        var full = Path.GetFullPath(bookPath);
        return Apply(File.ReadAllText(full), Path.GetDirectoryName(full)!, tableName, ops, refused, cancel);
    }

    /// <summary>The same for a book that is open in an editor: its text as it stands there, and its folder.</summary>
    public static (bool Written, string Message) Apply(string bookText, string baseDir, string tableName, IReadOnlyList<RowOp> ops, Func<string, string?>? refused = null, CancellationToken cancel = default)
    {
        var wb = new Workbook(bookText, baseDir);
        var t = wb.FindTable(tableName)?.Own;       // (its rows are changed in the table that reads its file: §11.47)
        if (t == null) return (false, $"No table '{tableName}' in the book (tables: {string.Join(", ", wb.Tables.Select(x => x.Name))}).");
        if (t.Source != null) return (false, $"'{t.Name}' is made from '{t.Source.Name}': change the rows there.");
        if (t.Decl.SourceFile == null) return (false, $"The rows of '{t.Name}' are written in the book: change them there.");
        if (t.Decl.ReadsText) return (false, FixedRows.ReadOnly(t.Decl));
        if (t.Decl.ColumnNames != null) return (false, $"The columns of '{t.Name}' are named by the book (`names`), not by the first line of its file: its rows are changed in the file itself, or in the grid. Nothing was changed.");
        if (t.Files.Any(JsonRows.Is)) return (false, JsonRows.ReadOnly(t.Name));

        var unreadable = wb.Diagnostics.Where(d => d.Table == t.Name && d.Code is "SR210" or "SR221" or "SR222" or "SR223").ToList();
        if (unreadable.Count > 0) return (false, $"'{t.Name}' does not load cleanly; this comes first:\n{string.Join("\n", unreadable)}");
        if (ops.Count == 0) return (false, "No changes were given.");

        // The files are changed as the grid changes them (CsvStore): read in their own encoding and delimiter, quoted as
        // the book reads them, and each written to a new file beside it that then takes its place.
        var fields = t.Columns.Where(c => c.Raw != null).ToList();
        var changes = new Dictionary<string, List<TableOp>>(Workbook.PathComparer);
        void Add(TableOp op) => (changes.TryGetValue(op.File, out var l) ? l : changes[op.File] = []).Add(op);

        // Every change is found before any is made, so a row keeps its name while the others move.
        for (int i = 0; i < ops.Count; i++)
        {
            var op = ops[i];
            string Refuse(string why) => $"Nothing was written. Change {i + 1} ({op.Op}): {why}";

            // (Written back from an answer, which shows the sign where the cell holds a secret.)
            if ((op.Values?.Values.AsEnumerable() ?? []).Append(op.Value ?? "").Select(wb.Hides).FirstOrDefault(no => no != null) is { } masked) return (false, Refuse(masked));

            switch (op.Op)
            {
                case "set" or "delete":
                {
                    int row = Locate(wb, t, op.Row, out var problem);
                    if (row < 0) return (false, Refuse(problem));
                    var (file, _, line) = wb.Place(t, row);
                    int record = wb.TreeRead(file) is { } tree ? tree.RecordAtLine(line).Record - 1 : line - 1;
                    if (op.Op == "delete") { Add(new TableOp(file, TableOp.DeleteRows) { Row = record, Last = record }); break; }

                    var column = op.Column == null ? null : t.Find(op.Column);
                    if (column == null) return (false, Refuse($"'{t.Name}' has no column '{op.Column}' (columns: {string.Join(", ", t.Columns.Select(c => c.Name))})."));
                    if (column.Raw == null)
                        return (false, Refuse($"'{column.Name}' is calculated ({wb.WrittenAt(column.Decl?.At)}): change its formula, or the columns it uses."));
                    // (A file read by the names of its columns has them at other places than the table: §11.515. A row of it is deleted all the same.)
                    if (t.ByName.Contains(file)) return (false, Refuse(ColumnsByName.ReadOnly(t.Name, file)));
                    Add(new TableOp(file, TableOp.Set) { Row = record, Field = fields.IndexOf(column), Value = op.Value ?? "" });
                    break;
                }

                case "add":
                {
                    if (t.Files.Count != 1) return (false, Refuse($"'{t.Name}' reads {t.Files.Count} files, and a new row needs to know which: this is not supported yet."));
                    var values = op.Values ?? new Dictionary<string, string>();
                    var unknown = values.Keys.Where(k => !fields.Any(c => c.Name == k)).ToList();
                    if (unknown.Count > 0)
                        return (false, Refuse($"{Path.GetFileName(t.Files[0])} has no column {string.Join(", ", unknown)} (columns: {string.Join(", ", fields.Select(c => c.Name))}). A calculated column is not given a value."));
                    Add(new TableOp(t.Files[0], TableOp.Append) { Fields = [.. fields.Select(c => values.GetValueOrDefault(c.Name, ""))] });
                    break;
                }

                default:
                    return (false, Refuse("the change must be `set`, `add` or `delete`."));
            }
        }

        // (The files are where the book's `from` says, which may be anywhere: the one who calls says where not.)
        if (refused != null && changes.Keys.Select(refused).FirstOrDefault(why => why != null) is { } elsewhere) return (false, elsewhere);
        // (A file read out of an archive is a copy: written, it would be lost, and the archive stays as it was. §11.224.)
        if (changes.Keys.FirstOrDefault(Packed.IsUnpacked) is { } packed)
            return (false, $"Nothing was written: {Packed.NotWritten(packed)}");

        cancel.ThrowIfCancellationRequested();       // (given up while the book was calculated: nothing is written)
        // Each file as it was, read just before it is opened; put back only where this call wrote it: a save refused because
        // another program wrote the file since (CsvStore.Save) leaves that program's writing as it is.
        var before = new Dictionary<string, byte[]>(Workbook.PathComparer);
        var saved = new Dictionary<string, byte[]>(Workbook.PathComparer);
        var stores = new List<(string File, CsvStore Store)>();
        try
        {
            foreach (var (file, fileOps) in changes)
            {
                before[file] = File.ReadAllBytes(file);
                var store = CsvStore.Open(file);
                stores.Add((file, store));
                var made = store.Table(fileOps);
                if (!made.Ok) return (false, $"Nothing was written: {made.Message}");
            }
            foreach (var (file, store) in stores)
            {
                BeforeSaving?.Invoke(file);
                store.Save();
                saved[file] = before[file];
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            PutBack(saved);
            return (false, $"Nothing was written: {e.Message}");
        }
        finally
        {
            foreach (var (_, store) in stores) store.Close();
        }

        var after = new Workbook(bookText, baseDir, previous: wb);
        var broken = after.Diagnostics.Where(d => d.Table == t.Name && d.Code is "SR210" or "SR223").ToList();
        if (broken.Count > 0)
        {
            PutBack(before);
            return (false, $"Nothing was written: the table would not load any more.\n{string.Join("\n", broken)}");
        }

        var files = string.Join(", ", changes.Keys.Select(Path.GetFileName));
        return (true, $"{ops.Count} change(s) written to {files}. The book now:\n\n{TextReport.Findings(after)}");
    }

    // The files as they were, each written beside itself and then put in its place, as a save writes it.
    static void PutBack(Dictionary<string, byte[]> before)
    {
        foreach (var (file, bytes) in before) PutInPlace.Write(file, stream => stream.Write(bytes));
    }

    static int Locate(Workbook wb, TableData t, string? name, out string problem)
    {
        problem = "";
        if (string.IsNullOrWhiteSpace(name))
        {
            problem = "it names no row.";
            return -1;
        }

        if (t.Keys.Count == 0)
        {
            if (int.TryParse(name.TrimStart('#'), out int n) && n >= 1 && n <= t.RowCount) return n - 1;
            problem = $"'{t.Name}' has no key, so a row is named by its position, #1 to #{t.RowCount}; '{name}' is not one. (Give the table a `key` to name rows by what they hold.)";
            return -1;
        }

        var parts = name.Split(',').Select(p => p.Trim()).ToArray();
        int row = parts.Length == t.Keys.Count ? wb.FindRow(t, Workbook.KeyJoined(parts)) : -1;
        if (row < 0) problem = $"no row '{name}' in '{t.Name}' (key: {string.Join(", ", t.Keys.Select(k => k.Name))}).";
        return row;
    }
}
