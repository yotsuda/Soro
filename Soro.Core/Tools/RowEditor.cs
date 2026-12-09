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
    public static (bool Written, string Message) Apply(string bookPath, string tableName, IReadOnlyList<RowOp> ops)
    {
        var full = Path.GetFullPath(bookPath);
        return Apply(File.ReadAllText(full), Path.GetDirectoryName(full)!, tableName, ops);
    }

    /// <summary>The same for a book that is open in an editor: its text as it stands there, and its folder.</summary>
    public static (bool Written, string Message) Apply(string bookText, string baseDir, string tableName, IReadOnlyList<RowOp> ops)
    {
        var wb = new Workbook(bookText, baseDir);
        var t = wb.FindTable(tableName)?.Own;       // (its rows are changed in the table that reads its file: §11.47)
        if (t == null) return (false, $"No table '{tableName}' in the book (tables: {string.Join(", ", wb.Tables.Select(x => x.Name))}).");
        if (t.Source != null) return (false, $"'{t.Name}' is made from '{t.Source.Name}': change the rows there.");
        if (t.Decl.SourceFile == null) return (false, $"The rows of '{t.Name}' are written in the book: change them there.");
        if (t.Decl.ReadsText) return (false, FixedRows.ReadOnly(t.Name));
        if (t.Decl.ColumnNames != null) return (false, $"The columns of '{t.Name}' are named by the book (`names`), not by the first line of its file: its rows are changed in the file itself, or in the grid. Nothing was changed.");
        if (t.Files.Any(JsonRows.Is)) return (false, JsonRows.ReadOnly(t.Name));

        var unreadable = wb.Diagnostics.Where(d => d.Table == t.Name && d.Code is "SR210" or "SR221" or "SR222" or "SR223").ToList();
        if (unreadable.Count > 0) return (false, $"'{t.Name}' does not load cleanly; this comes first:\n{string.Join("\n", unreadable)}");
        if (ops.Count == 0) return (false, "No changes were given.");

        var docs = new Dictionary<string, CsvDocument>();
        CsvDocument Doc(string file) => docs.TryGetValue(file, out var d) ? d : docs[file] = new CsvDocument(file);

        // Every change is found before any is made, so a row keeps its name while the others move.
        var actions = new List<Action>();
        for (int i = 0; i < ops.Count; i++)
        {
            var op = ops[i];
            string Refuse(string why) => $"Nothing was written. Change {i + 1} ({op.Op}): {why}";

            switch (op.Op)
            {
                case "set" or "delete":
                {
                    int row = Locate(wb, t, op.Row, out var problem);
                    if (row < 0) return (false, Refuse(problem));
                    var (file, index, _) = wb.Place(t, row);
                    var doc = Doc(file);
                    var target = doc.RowAt(index);
                    if (op.Op == "delete") { actions.Add(() => doc.Remove(target)); break; }

                    var column = op.Column == null ? null : t.Find(op.Column);
                    if (column == null) return (false, Refuse($"'{t.Name}' has no column '{op.Column}' (columns: {string.Join(", ", t.Columns.Select(c => c.Name))})."));
                    if (column.Raw == null)
                        return (false, Refuse($"'{column.Name}' is calculated (line {wb.LineOf(column.Decl?.At)} of the book): change its formula, or the columns it uses."));
                    int at = Array.IndexOf(doc.Header, column.Name);
                    var value = op.Value ?? "";
                    actions.Add(() => doc.Set(target, at, value));
                    break;
                }

                case "add":
                {
                    if (t.Files.Count != 1) return (false, Refuse($"'{t.Name}' reads {t.Files.Count} files, and a new row needs to know which: this is not supported yet."));
                    var doc = Doc(t.Files[0]);
                    var values = op.Values ?? new Dictionary<string, string>();
                    var unknown = values.Keys.Where(k => !doc.Header.Contains(k)).ToList();
                    if (unknown.Count > 0)
                        return (false, Refuse($"{t.Files[0]} has no column {string.Join(", ", unknown)} (columns: {string.Join(", ", doc.Header)}). A calculated column is not given a value."));
                    string[] fields = [.. doc.Header.Select(h => values.GetValueOrDefault(h, ""))];
                    actions.Add(() => doc.Add(fields));
                    break;
                }

                default:
                    return (false, Refuse("the change must be `set`, `add` or `delete`."));
            }
        }

        var before = docs.Keys.ToDictionary(f => f, File.ReadAllBytes);
        foreach (var action in actions) action();
        foreach (var doc in docs.Values) doc.Save();

        var after = new Workbook(bookText, baseDir, previous: wb);
        var broken = after.Diagnostics.Where(d => d.Table == t.Name && d.Code is "SR210" or "SR223").ToList();
        if (broken.Count > 0)
        {
            foreach (var (file, bytes) in before) File.WriteAllBytes(file, bytes);
            return (false, $"Nothing was written: the table would not load any more.\n{string.Join("\n", broken)}");
        }

        var files = string.Join(", ", docs.Keys.Select(Path.GetFileName));
        return (true, $"{ops.Count} change(s) written to {files}. The book now:\n\n{TextReport.Findings(after)}");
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
        int row = parts.Length == t.Keys.Count ? wb.FindRow(t, string.Join('\u001f', parts)) : -1;
        if (row < 0) problem = $"no row '{name}' in '{t.Name}' (key: {string.Join(", ", t.Keys.Select(k => k.Name))}).";
        return row;
    }
}
