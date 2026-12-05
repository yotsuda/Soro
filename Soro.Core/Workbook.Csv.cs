using System.Runtime.CompilerServices;
using System.Text;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// Where a book's CSV files are read from. A file open in an editor is given as the editor has it,
/// saved or not; any other is read from the disk, once for as long as it stays the same there.
/// Kept from one calculation of a book to the next, it hands back the same tree for a file that
/// did not change, and with the same tree come the cells already calculated from it.
/// </summary>
public sealed class BookSources(Func<string, CsvTree?>? open = null)
{
    readonly Dictionary<string, (DateTime Written, long Length, CsvTree Tree)> _disk = new(StringComparer.OrdinalIgnoreCase);

    public CsvTree Tree(string path)
    {
        if (open?.Invoke(path) is { } tree) return tree;
        var info = new FileInfo(path);
        if (_disk.TryGetValue(path, out var kept) && kept.Written == info.LastWriteTimeUtc && kept.Length == info.Length) return kept.Tree;
        // As the grid reads it: its encoding and the sign between its fields are found from the file.
        var read = CsvFile.ReadTree(path);
        _disk[path] = (info.LastWriteTimeUtc, info.Length, read);
        return read;
    }
}

public sealed partial class Workbook
{
    /// <summary>What a cell of a CSV file reads as. A column nobody typed takes the one kind all its cells are, else text.</summary>
    [Flags]
    internal enum RawKind { Number = 1, Date = 2, Month = 4, Bool = 8, Text = 16 }

    internal static RawKind KindOfRaw(string text) =>
        TryNumber(text, out _) && !(text.Length > 1 && text[0] == '0' && char.IsAsciiDigit(text[1])) ? RawKind.Number
        : TryDate(text, out _) ? RawKind.Date
        : TryMonth(text, out _) ? RawKind.Month
        : text is "true" or "false" ? RawKind.Bool
        : RawKind.Text;

    // A column of a CSV table: the text of each row's field, read from the record when asked.
    sealed class FieldColumn(TableData table, int position) : IReadOnlyList<string>
    {
        public int Field => position;
        public int Count => table.RowCount;
        public string this[int row] => table.Records[row].Field(position).Trim();
        public IEnumerator<string> GetEnumerator() => Enumerable.Range(0, Count).Select(r => this[r]).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // What is known of each chunk of each tree. A chunk dies with the last tree that holds it, and its entry with it.
    static readonly ConditionalWeakTable<GreenRecord[], ChunkCells> ChunkCache = new();

    static ChunkCells RowsOf(GreenRecord[] chunk, int width, bool header)
    {
        if (ChunkCache.TryGetValue(chunk, out var kept) && kept.Fits(width, header)) return kept;
        var rows = new List<GreenRecord>(chunk.Length);
        var wide = new List<int>();
        for (int i = header ? 1 : 0; i < chunk.Length; i++)
        {
            var record = chunk[i];
            if (record.IsBlank) continue;
            if (record.FieldCount > width) wide.Add(i); else rows.Add(record);
        }
        var made = new ChunkCells([.. rows], [.. wide], width, header);
        ChunkCache.AddOrUpdate(chunk, made);
        return made;
    }

    void LoadCsv(TableData t)
    {
        var pattern = t.Decl.SourceFile!;
        var full = Path.GetFullPath(Path.Combine(BaseDir, pattern));
        string[] files;
        if (pattern.Contains('*'))
        {
            var dir = Path.GetDirectoryName(full)!;
            files = Directory.Exists(dir) ? Directory.GetFiles(dir, Path.GetFileName(full)) : [];
            Array.Sort(files, StringComparer.Ordinal);
        }
        else files = File.Exists(full) ? [full] : [];

        if (files.Length == 0)
        {
            Error("DC222", $"no file matches '{pattern}' (looked in {BaseDir})", t.Decl.Line, t.Name);
            return;
        }
        t.Origin = string.Join(", ", files.Select(f => Path.GetRelativePath(BaseDir, f).Replace('\\', '/')));
        t.Files.AddRange(files);

        string[]? header = null;
        var records = new List<GreenRecord>();
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            var tree = _sources.Tree(file);
            if (tree.RecordCount == 0 || tree[0].IsBlank) { Error("DC223", $"'{name}' is empty, or starts with an empty line: its first line must name the columns", t.Decl.Line, t.Name); continue; }

            var first = tree[0];
            var head = Enumerable.Range(0, first.FieldCount).Select(i => first.Field(i).Trim()).ToArray();
            if (header == null)
            {
                var twice = head.GroupBy(h => h).FirstOrDefault(g => g.Count() > 1);
                if (twice != null) { Error("DC223", $"'{name}' has two columns named '{twice.Key}'", t.Decl.Line, t.Name); return; }
                header = head;
            }
            else if (!header.SequenceEqual(head))
            {
                Error("DC221", $"'{name}' has the columns ({string.Join(", ", head)}), but the files before it have ({string.Join(", ", header)})", t.Decl.Line, t.Name);
                continue;
            }

            // Chunk by chunk: which records are rows is known for every chunk an edit did not touch.
            int firstRecord = 0;
            for (int c = 0; c < tree.Chunks.Count; c++)
            {
                var chunk = tree.Chunks[c];
                var cells = RowsOf(chunk, header.Length, header: c == 0);
                foreach (int w in cells.Wide)
                    Error("DC223", $"'{name}' line {tree.LineOf(firstRecord + w) + 1} has {chunk[w].FieldCount} fields, but there are {header.Length} columns", t.Decl.Line, t.Name);
                t.Segments.Add(new Segment(file, tree, chunk, firstRecord, cells, records.Count));
                records.AddRange(cells.Rows);
                firstRecord += chunk.Length;
            }
        }
        if (header == null) return;

        t.Records = [.. records];
        t.RowCount = records.Count;
        for (int k = 0; k < header.Length; k++) t.Columns.Add(new Column(header[k], ColumnKind.Data) { Raw = new FieldColumn(t, k) });
    }

    /// <summary>
    /// Where a row is written: its file, its position among the file's rows (from 0, below the
    /// header) and the line it starts on (from 0). For a row written in the book, the file is ""
    /// and the line is the book's.
    /// </summary>
    internal (string File, int Index, int Line) Place(TableData t, int row)
    {
        if (t.Segments.Count == 0) return ("", row, row < t.InlineLines.Count ? t.InlineLines[row] : 0);
        var segment = t.Segments.FirstOrDefault(s => row >= s.FirstRow && row < s.FirstRow + s.Cells.Rows.Length) ?? t.Segments[0];
        int record = segment.FirstRecord + Array.IndexOf(segment.Chunk, t.Records[row]);
        int firstOfFile = t.Segments.First(s => s.File == segment.File).FirstRow;
        return (segment.File, row - firstOfFile, segment.Tree.LineOf(record));
    }

    /// <summary>The column of a table that shows a field of its CSV file (the field's position, from 0), or -1.</summary>
    public int ColumnOfField(TableData t, int field)
    {
        for (int i = 0; i < t.Columns.Count; i++)
        {
            var c = t.Columns[i];
            while (c.Kind == ColumnKind.Linked && c.LinkedTo != null) c = c.LinkedTo;
            if (c.Raw is FieldColumn f && f.Field == field) return i;
        }
        return -1;
    }

    // ---- cells kept from the calculation before ----

    readonly List<(TableData Table, int Row, Column Column, ErrorValue Error)> _keptErrors = [];

    // Gives the columns nobody typed their types, then puts back every cell that was calculated
    // before from a chunk that is still in the file. After an edit that is all but a chunk or two.
    void PrepareCsv(TableData t)
    {
        if (t.Segments.Count == 0) return;
        var data = t.Columns.Where(c => c.Raw is FieldColumn).ToList();

        foreach (var c in data.Where(c => c.Type.Kind == TypeKind.Infer))
        {
            int field = ((FieldColumn)c.Raw!).Field, mask = 0;
            foreach (var s in t.Segments) mask |= KindsOf(s.Cells, field);
            c.Type = new ColType((RawKind)mask switch
            {
                RawKind.Number => TypeKind.Number,
                RawKind.Date => TypeKind.Date,
                RawKind.Month => TypeKind.Month,
                RawKind.Bool => TypeKind.Bool,
                _ => TypeKind.Text,
            });
        }

        // Where each column is in the file is part of it: a header renamed or moved must not bring back another column's cells.
        var types = string.Join("|", data.Select(c => $"{c.Name}@{((FieldColumn)c.Raw!).Field}:{c.Type.Kind}:{c.Type}"));
        foreach (var c in t.Columns)
        {
            c.Signature = Signature(t, c, types);
            if (c.Signature == null) continue;
            foreach (var s in t.Segments)
            {
                if (!s.Cells.Columns.TryGetValue(c.Name, out var kept) || kept.Signature != c.Signature) continue;
                Array.Copy(kept.Values, 0, c.Cells, s.FirstRow, kept.Values.Length);
                if (!kept.Failed) continue;
                for (int i = 0; i < kept.Values.Length; i++)
                    if (kept.Values[i] is ErrorValue { Propagated: false } e) _keptErrors.Add((t, s.FirstRow + i, c, e));
            }
        }
    }

    static int KindsOf(ChunkCells cells, int field)
    {
        if (cells.Kinds.TryGetValue(field, out int mask)) return mask;
        foreach (var record in cells.Rows)
        {
            var text = record.Field(field).Trim();
            if (text.Length > 0) mask |= (int)KindOfRaw(text);
        }
        return cells.Kinds[field] = mask;
    }

    // After everything is calculated: the cells of each chunk that had none kept are kept with it.
    void KeepCsv(TableData t)
    {
        foreach (var c in t.Columns.Where(c => c.Signature != null))
        {
            foreach (var s in t.Segments)
            {
                if (s.Cells.Columns.TryGetValue(c.Name, out var kept) && kept.Signature == c.Signature) continue;
                var values = new Value?[s.Cells.Rows.Length];
                Array.Copy(c.Cells, s.FirstRow, values, 0, values.Length);
                s.Cells.Columns[c.Name] = (c.Signature!, values, Array.Exists(values, v => v is ErrorValue));
            }
        }
    }

    // What a column's cells depend on besides their own row's text, as text: two calculations with
    // the same signature give the same cell for the same record. Null: the cell depends on other
    // rows or other tables (an aggregate, a lookup), so it is calculated every time.
    string? Signature(TableData t, Column c, string types)
    {
        if (c.Raw is FieldColumn field) return c.Type.Kind == TypeKind.Ref ? null : $"data@{field.Field}:{c.Type.Kind}:{c.Type}";
        if (c.Kind != ColumnKind.Computed || c.Decl?.Formula == null) return null;
        var reads = new StringBuilder();
        if (!OwnRow(c.Decl.Formula.Root, t, reads, [c.Name])) return null;
        return $"calc:{c.Decl.Formula.Text}:{c.Decl.TypeText}:{types}:{reads}";
    }

    // Whether an expression reads only its own row: columns of the data, columns calculated the
    // same way, and values that are constants. What it reads through names is written to `reads`.
    bool OwnRow(Expr e, TableData? t, StringBuilder reads, HashSet<string> busy)
    {
        switch (e)
        {
            case NumberLit or TextLit or DateLit or MonthLit or BoolLit or EmptyLit:
                return true;
            case UnaryExpr u:
                return OwnRow(u.Operand, t, reads, busy);
            case BinaryExpr b:
                return OwnRow(b.Left, t, reads, busy) && OwnRow(b.Right, t, reads, busy);
            case CallExpr c:
                return !c.IsAggregate && c.Args.All(a => OwnRow(a, t, reads, busy));
            case PathExpr { Segs: [NameSeg name] }:
            {
                if (t?.Find(name.Name) is { } column)
                {
                    if (column.Raw is FieldColumn) return column.Type.Kind != TypeKind.Ref;
                    if (column.Kind != ColumnKind.Computed || column.Decl?.Formula == null || !busy.Add(name.Name)) return false;
                    reads.Append($"{name.Name}={column.Decl.Formula.Text}:{column.Decl.TypeText};");
                    bool own = OwnRow(column.Decl.Formula.Root, t, reads, busy);
                    busy.Remove(name.Name);
                    return own;
                }
                if (_values.TryGetValue(name.Name, out var slot) && busy.Add("value " + name.Name))
                {
                    // A value counts when it is a constant: it reads no table (so no column either).
                    reads.Append($"{name.Name}={slot.Decl.Formula.Text};");
                    bool constant = OwnRow(slot.Decl.Formula.Root, null, reads, busy);
                    busy.Remove("value " + name.Name);
                    return constant;
                }
                return false;
            }
            default:
                return false;
        }
    }
}
