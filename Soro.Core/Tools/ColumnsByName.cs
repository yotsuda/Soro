using System.Text;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// Files one table reads together whose first lines name other columns (one version of a program writes a column, the
/// next one more; an export with its columns in another order): read by the names of their columns. A table of files
/// reads a column by its place in the line, for every cell, so a file that names other columns than the table has is
/// read from a copy of it with the table's columns, in the table's order: a column it has not is empty there. The rest
/// of a line stays as it is written, and on the line it is written on, so a row is named by its place in the file
/// itself (`v2.csv:3`). Such a file is read and not written from the book. DESIGN.md §11.515.
/// </summary>
public static class ColumnsByName
{
    /// <summary>The endings of the files read so: CSV as the guide names it, and a text of it.</summary>
    static readonly string[] Endings = [".csv", ".tsv", ".tab", ".txt"];

    /// <summary>Whether a file is one that may be read so, by its name.</summary>
    public static bool Is(string path) => Endings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>What a change of a cell of such a file is answered with.</summary>
    public static string ReadOnly(string table, string file) =>
        $"'{Path.GetFileName(Packed.Shown(file))}' names other columns than the table '{table}' has of all its files, and is read by their names: Soro does not write to it from the book. Change the cell in the file itself, or in its grid. Nothing was changed.";

    /// <summary>The names on the first line of a file's records; null: it has none (no line, or an empty one).</summary>
    public static string[]? Head(CsvTree tree) =>
        tree.RecordCount > 0 && tree[0] is { IsBlank: false } first ? [.. Enumerable.Range(0, first.FieldCount).Select(i => first.Field(i).Trim())] : null;

    /// <summary>The same of a file on the disk, of which only the start is read.</summary>
    public static string[]? Head(string path)
    {
        try
        {
            var file = CsvFile.Open(path, head: 1 << 16);
            return file.RecordCount == 0 ? null : Head(file.Rows(0, 0).Sheet.Tree);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
    }

    /// <summary>
    /// The copy of a file with these columns, in this order: each line of the file on its own line, its fields as they
    /// are written (quotes and all), an empty one for a column the file has not. Fields past the file's own names stay
    /// past these, so a line too long is still one.
    /// </summary>
    public static string Csv(FileInfo file, IReadOnlyList<string> columns) =>
        MadeFiles.Of(file, "columns", string.Join('\u001f', columns), Is(file.Name) ? Path.GetExtension(file.Name).ToLowerInvariant() : ".csv", made =>
        {
            using var stream = new FileStream(made, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
            using var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16);
            Write(CsvFile.ReadTree(file.FullName), columns, writer);
        });

    /// <summary>
    /// The same of a file as an editor has it, not yet as the disk does: its records with these columns, made once for
    /// each tree the editor hands over. (The copy of the disk's file beside the editor's first line read the names of one
    /// and the cells of the other: random edits, number 2064.) Every record is made anew, so what is worked out of the
    /// file's rows is worked out again at each keystroke in it: the price of a file open while it names other columns.
    /// </summary>
    public static CsvTree Tree(CsvTree open, IReadOnlyList<string> columns)
    {
        string how = string.Join('\u001f', columns);
        lock (Made)
        {
            if (Made.TryGetValue(open, out var kept) && kept.How == how) return kept.Tree;
            var text = new StringWriter();
            Write(open, columns, text);
            var tree = CsvTree.Parse(text.ToString(), open.Delimiter);
            Made.AddOrUpdate(open, new Kept(how, tree));
            return tree;
        }
    }

    sealed record Kept(string How, CsvTree Tree);
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CsvTree, Kept> Made = new();

    static void Write(CsvTree tree, IReadOnlyList<string> columns, TextWriter writer)
    {
        char between = tree.Delimiter;
        var head = Head(tree) ?? [];
        int[] from = [.. columns.Select(c => Array.IndexOf(head, c))];
        for (int r = 0; r < tree.RecordCount; r++)
        {
            var record = tree[r];
            if (record.IsBlank) { writer.Write(record.Text); continue; }
            for (int k = 0; k < from.Length; k++)
            {
                if (k > 0) writer.Write(between);
                if (r == 0) writer.Write(Quoted(columns[k], between));
                else if (from[k] >= 0 && from[k] < record.FieldCount && record.Span(from[k]) is var (start, end)) writer.Write(record.Text.AsSpan(start, end - start));
            }
            for (int extra = head.Length; r > 0 && extra < record.FieldCount; extra++)
            {
                var (start, end) = record.Span(extra);
                writer.Write(between);
                writer.Write(record.Text.AsSpan(start, end - start));
            }
            writer.Write(record.Text.AsSpan(record.ContentLength));
        }
    }

    static string Quoted(string name, char between) =>
        name.Contains(between) || name.Contains('"') || name.Contains('\n') || name.Contains('\r') ? $"\"{name.Replace("\"", "\"\"")}\"" : name;
}
