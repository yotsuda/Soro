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

    /// <summary>A file over this many bytes, read from the disk by itself, is read in outline: its columns one by one, as asked for.</summary>
    public long OutlineOver { get; init; } = 16L << 20;

    readonly System.Runtime.CompilerServices.ConditionalWeakTable<CsvTree, CsvFile> _outlines = [];
    // For a file of rows of JSON: the CSV made of them that its tree was read from.
    readonly Dictionary<string, string> _rows = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The file a tree is the outline of, when it is one: what its fields hold is asked of the file.</summary>
    public CsvFile? OutlineOf(CsvTree tree) => _outlines.TryGetValue(tree, out var file) ? file : null;

    /// <summary>
    /// The records of a file: as an editor has them when it is open in one, else from the disk
    /// (read once, until the file changes). <paramref name="outline"/>: a large file may be given
    /// as an outline (see <see cref="OutlineOf"/>).
    /// </summary>
    /// <para><paramref name="together"/>: the files it is read with as one table (rows of JSON then have the columns of them all: see <see cref="JsonRows.Csv"/>).</para>
    /// <para><paramref name="rows"/>: the CSV made of the file by the one who asks (columns at fixed places: see <see cref="FixedRows"/>).</para>
    public CsvTree Tree(string path, bool outline = false, IReadOnlyList<string>? together = null, string? rows = null)
    {
        // Rows of JSON are read from the CSV made of them (about as large as the file), and always from the disk: a
        // grid of the file has nothing the disk has not, and it has the file's own columns, not those of all the files.
        string? data = rows ?? (JsonRows.Is(path) ? JsonRows.Csv(path, together) : null);
        if (data == null && open?.Invoke(path) is { } tree) return tree;
        var info = new FileInfo(path);
        outline &= info.Length > OutlineOver;
        // (Asked for the files of a table side by side: what is known is looked at and kept under a lock, read outside it.)
        (DateTime Written, long Length, CsvTree Tree) kept;
        lock (_disk)
        {
            if (_disk.TryGetValue(path, out kept) && kept.Written == info.LastWriteTimeUtc && kept.Length == info.Length && (OutlineOf(kept.Tree) != null) == outline
                && _rows.GetValueOrDefault(path) == data) return kept.Tree;
        }
        // As the grid reads it: its encoding and the sign between its fields are found from the file.
        CsvTree read;
        if (outline)
        {
            // A file that has only grown since it was read: what was read of it (its columns too) is kept.
            var file = data != null ? CsvFile.Open(data) : CsvFile.Open(path, before: kept.Tree == null ? null : OutlineOf(kept.Tree));
            read = file.Outline();
            _outlines.Add(read, file);
        }
        else read = CsvFile.ReadTree(data ?? path);
        lock (_disk)
        {
            _disk[path] = (info.LastWriteTimeUtc, info.Length, read);
            if (data != null) _rows[path] = data;
        }
        return read;
    }

    /// <summary>The text of a file as it is written (of an outlined file too: read from the disk for this).</summary>
    public string Text(string path)
    {
        string? rows;
        lock (_disk)
        {
            if (!_disk.TryGetValue(path, out var kept) || OutlineOf(kept.Tree) == null) rows = null;
            else rows = _rows.GetValueOrDefault(path) ?? path;
        }
        return rows != null ? CsvFile.ReadTree(rows).Text : Tree(path).Text;
    }
}

public sealed partial class Workbook
{
    /// <summary>What a cell of a CSV file reads as. A column nobody typed takes the one kind all its cells are, else text.</summary>
    [Flags]
    internal enum RawKind { Number = 1, Date = 2, Month = 4, Bool = 8, Text = 16, DateTime = 32, Span = 64 }

    // A length of time written with its unit (1200ms, 2.5s, 10min, 1.5h, 3d): what a log writes of how long a thing took.
    // (Not 1:30, which may as well be a time of day.)
    static bool IsSpanWord(string text) => text.Length > 1 && char.IsAsciiDigit(text[0]) && !char.IsAsciiDigit(text[^1]) && SpanWordRx().IsMatch(text);

    internal static RawKind KindOfRaw(string text) =>
        TryNumber(text, out _) && !(text.Length > 1 && text[0] == '0' && char.IsAsciiDigit(text[1])) ? RawKind.Number
        : TryDate(text, out _) ? RawKind.Date
        : TryMonth(text, out _) ? RawKind.Month
        : TryDateTime(text, out _) ? RawKind.DateTime
        : text is "true" or "false" ? RawKind.Bool
        : IsSpanWord(text) ? RawKind.Span
        : RawKind.Text;

    // A column of a CSV table: the text of each row's field, read from the record when asked.
    sealed class FieldColumn(TableData table, int position) : IReadOnlyList<string>
    {
        public int Field => position;
        public int Count => table.RowCount;
        // Of a large file the records are an outline: what a field holds is asked of the file, by the record's place in it.
        public string this[int row] => table.Outlined is { } file
            ? (table.Aside.Contains(position) ? file.Cell(table.RecordOf![row], position) : file.Column(position)[table.RecordOf![row]]).Trim()
            : table.Records[row].Field(position).Trim();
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

    // The CSV made of a text file the table reads in a way of its own (columns at fixed places, a pattern); null: none.
    static string? TextRows(TableData t, string file, Action<long, long>? along = null, CancellationToken stop = default) =>
        t.Decl.Widths is { } widths ? FixedRows.Csv(file, widths, t.Decl.ColumnNames) : t.Decl.Pattern is { } pattern ? PatternRows.Csv(file, pattern, t.Decl.Lines, along, stop) : null;

    /// <summary>
    /// The files a pattern names: `*` and `?` within a name, `**` for any folders below (`Logs/**/*.log`: the logs in
    /// Logs and in every folder under it). Which folder a row is from: `folder()`, `folderPath()`.
    /// </summary>
    internal static string[] Glob(string full)
    {
        var parts = full.Replace('\\', '/').Split('/');
        int first = Array.FindIndex(parts, p => p.Contains('*') || p.Contains('?'));
        if (first < 0) return File.Exists(full) ? [full] : [];
        var root = string.Join(Path.DirectorySeparatorChar, parts[..first]);
        if (root.Length == 0 || root.EndsWith(':')) root += Path.DirectorySeparatorChar;
        var found = new List<string>();
        void Walk(string dir, int i)
        {
            if (!Directory.Exists(dir)) return;
            var part = parts[i];
            bool last = i == parts.Length - 1;
            try
            {
                if (part == "**")
                {
                    if (last) { found.AddRange(Directory.GetFiles(dir, "*", SearchOption.AllDirectories)); return; }
                    Walk(dir, i + 1);
                    foreach (var sub in Directory.GetDirectories(dir)) Walk(sub, i);
                }
                else if (last) found.AddRange(Directory.GetFiles(dir, part));
                else foreach (var sub in Directory.GetDirectories(dir, part)) Walk(sub, i + 1);
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { }
        }
        Walk(root, first);
        return [.. found.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Told how reading the files goes (done, of how many, what): for whoever waits on a book of many files (an MCP
    /// client is sent it as progress). Set around making a book; null: nobody is told.
    /// </summary>
    public static readonly AsyncLocal<Action<int, int, string>?> Progress = new();

    /// <summary>
    /// Read only the first so many files of a table that reads more: to check a book of hundreds of files on a few
    /// before reading them all. Null: every file. What was left out is said in <see cref="Sampled"/>.
    /// </summary>
    public static readonly AsyncLocal<int?> SampleFiles = new();

    /// <summary>Of a book made with <see cref="SampleFiles"/>: the tables that read fewer files than they name (`raw: 3 of 609 files`); empty when none.</summary>
    public List<string> Sampled { get; } = [];

    void LoadCsv(TableData t)
    {
        var pattern = t.Decl.SourceFile!;
        // One file, a pattern (`*.csv`), or several of either with commas between (`A.csv, B.csv`): read one after
        // another as one table, in the order they are written (the files of a pattern by their names). A file that is
        // named twice is read once. (A file whose own name has a comma in it is found as it is written.)
        var parts = File.Exists(Path.GetFullPath(Path.Combine(BaseDir, pattern))) ? [pattern] : pattern.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
        var found = new List<string>();
        foreach (var part in parts)
        {
            var full = Path.GetFullPath(Path.Combine(BaseDir, part));
            string[] of;
            if (part.Contains('*') || part.Contains('?'))
            {
                of = Glob(full);
                Array.Sort(of, StringComparer.Ordinal);
            }
            else of = File.Exists(full) ? [full] : [];
            if (of.Length == 0)
            {
                Error("SR222", $"no file matches '{part}' (looked in {BaseDir})", t.Decl.At, t.Name);
                return;
            }
            foreach (var file in of) if (!found.Contains(file, StringComparer.OrdinalIgnoreCase)) found.Add(file);
        }
        string[] files = [.. found];
        if (SampleFiles.Value is int sample && files.Length > sample)
        {
            // Some of each kind: the largest file, then one from each folder in turn (the names alone would take the first
            // folder's, which may be the smallest), in the order of the files.
            var sizes = files.ToDictionary(f => f, f => new FileInfo(f).Length);
            var chosen = new List<string> { files.MaxBy(f => sizes[f])! };
            foreach (var folder in files.GroupBy(f => Path.GetDirectoryName(f)).OrderByDescending(g => g.Sum(f => sizes[f])))
            {
                if (chosen.Count >= sample) break;
                if (!folder.Any(chosen.Contains)) chosen.Add(folder.First());
            }
            foreach (var f in files) { if (chosen.Count >= sample) break; if (!chosen.Contains(f)) chosen.Add(f); }
            Sampled.Add($"{t.Name}: {sample} of {files.Length:#,0} files ({chosen.Sum(f => sizes[f]) / 1048576.0:#,0.#} of {sizes.Values.Sum() / 1048576.0:#,0.#} MB: the largest, and one of each of the largest folders)");
            files = [.. files.Where(chosen.Contains)];
        }
        // (Files named by a pattern: the pattern, and how many. A path far from the book would be a long ../../.)
        t.Origin = parts.Any(p => p.Contains('*') || p.Contains('?')) || files.Length > 3
            ? $"{string.Join(", ", parts)} ({files.Length:#,0} files)"
            : string.Join(", ", files.Select(f => Path.GetRelativePath(BaseDir, f).Replace('\\', '/')));
        var told = Progress.Value;
        t.Files.AddRange(files);

        // The trees of the files, as they are now, each asked for once: one large file is read in outline, its columns as
        // they are asked for; several are read whole, side by side (what was read of a file that stayed is kept, so that
        // a version of the book whose files stayed asks only whether they did).
        // Columns at fixed places (`widths`): the file is cut there, whatever its name ends with. A text read by a pattern
        // (`pattern`): each line by it.
        var trees = new CsvTree?[files.Length];
        var unread = new Exception?[files.Length];
        if (files.Length == 1)
        {
            var name = Path.GetFileName(files[0]);
            var along = told == null ? null : (Action<long, long>)((at, of) =>
                told((int)(at * 1000 / Math.Max(of, 1)), 1000, $"{t.Name}: reading {name} ({at / 1048576.0:#,0} of {of / 1048576.0:#,0} MB)"));
            try { trees[0] = _sources.Tree(files[0], outline: true, together: files, rows: TextRows(t, files[0], along, _stop)); }
            catch (InvalidDataException e) { unread[0] = e; }
        }
        else
        {
            int done = 0;
            told?.Invoke(0, files.Length, $"{t.Name}: reading {files.Length:#,0} files");
            // A large file is told as it is read, and given up there when the book is: one of 2.6 GB took 80 seconds
            // without a word, was given up for it, and went on to its end all the same.
            Action<long, long>? Along(string file) => told == null ? null : (at, of) =>
                told(Volatile.Read(ref done), files.Length, $"{t.Name}: reading {Path.GetFileName(file)} ({at / 1048576.0:#,0} of {of / 1048576.0:#,0} MB; {Volatile.Read(ref done):#,0} of {files.Length:#,0} files read)");
            try
            {
                Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2), CancellationToken = _stop }, i =>
                {
                    try { trees[i] = _sources.Tree(files[i], together: files, rows: TextRows(t, files[i], Along(files[i]), _stop)); }
                    catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { unread[i] = e; }
                    int now = Interlocked.Increment(ref done);
                    told?.Invoke(now, files.Length, $"{t.Name}: read {now:#,0} of {files.Length:#,0} files ({Path.GetFileName(files[i])})");
                });
            }
            catch (AggregateException e) when (e.InnerExceptions.All(x => x is OperationCanceledException)) { }
            _stop.ThrowIfCancellationRequested();
        }
        // (What could not be read is said in the order of the files.)
        foreach (var e in unread)
            if (e is InvalidDataException) Error("SR223", e.Message, t.Decl.At, t.Name);
            else if (e != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e);

        // The rows: those of the version before, when the table says the same of them and its files are the same trees.
        var green = new Green([.. t.Decl.Shape, .. files, .. trees]);
        t.Rows = Kept(new RowsKey(t.Key!), green) ?? Make(new RowsKey(t.Key!), green, () => FileRowsOf(t, files, trees));
        var rows = (FileRows)t.Rows.Made!;
        if (rows.Header == null) return;
        t.Records = rows.Records;
        t.RowCount = rows.Records.Length;
        t.Segments = rows.Segments;
        t.Outlined = rows.Outlined;
        t.RecordOf = rows.RecordOf;
        for (int k = 0; k < rows.Header.Length; k++)
        {
            t.Columns.Add(new Column(rows.Header[k], ColumnKind.Data) { Raw = new FieldColumn(t, k) });
            // A column of a large file that the book does not speak of is left aside: not read whole, not checked
            // cell by cell, and what kind of value it holds is told by its first rows. (A name that is part of
            // another word in the book counts as spoken of: too many columns read is slow, too few would be wrong.)
            if (t.Outlined != null && !Text.Contains(rows.Header[k], StringComparison.Ordinal)) t.Aside.Add(k);
        }
    }

    /// <summary>
    /// The rows of a table that reads files, as they were read from the files' trees: the unit of its rows comes to this.
    /// <see cref="Header"/> null: the files have no columns (an empty file, files of other columns), as was said.
    /// </summary>
    internal sealed record FileRows(GreenRecord[] Records, List<Segment> Segments, string[]? Header, CsvFile? Outlined, int[]? RecordOf);

    FileRows FileRowsOf(TableData t, string[] files, CsvTree?[] trees)
    {
        var told = Progress.Value;
        bool named0 = t.Decl.ColumnNames != null || t.Decl.ReadsText;
        string[]? header = null;
        var records = new List<GreenRecord>();
        var segments = new List<Segment>();
        var places = new List<int>();
        for (int i = 0; i < files.Length; i++)
        {
            var file = files[i];
            var name = Path.GetFileName(file);
            if (files.Length > 1) told?.Invoke(i, files.Length, $"{t.Name}: putting together {name} ({i + 1:#,0} of {files.Length:#,0} files)");
            if (trees[i] is not { } tree) continue;
            var outlined = _sources.OutlineOf(tree);
            // A file with nothing in it at all is a table not begun yet (one made from the preview, by its name): it has
            // no columns, which is said, and is no error. Its first line is typed there.
            if (tree.RecordCount == 0 && files.Length == 1 && !named0)
            {
                Say(new Diagnostic("SR226", Severity.Warning, $"'{name}' is empty: the table has no columns yet. Name them in its first line (in the preview: the + beside the columns)", 0, t.Name), t.Decl.At);
                continue;
            }
            if (tree.RecordCount == 0 || tree[0].IsBlank) { Error("SR223", $"'{name}' is empty, or starts with an empty line: its first line must name the columns", t.Decl.At, t.Name); continue; }

            // `names A, B, C`: the book names the columns, and the first line of the file is a row as any other. (For a
            // text of columns at fixed places the names are written into what is made of it: there the first line is them.)
            bool named = t.Decl.ColumnNames != null && t.Decl.Widths == null;
            var first = tree[0];
            var head = named ? t.Decl.ColumnNames!.ToArray() : Enumerable.Range(0, first.FieldCount).Select(i => first.Field(i).Trim()).ToArray();
            if (header == null)
            {
                var twice = head.GroupBy(h => h).FirstOrDefault(g => g.Count() > 1);
                if (twice != null) { Error("SR223", $"'{name}' has two columns named '{twice.Key}'", t.Decl.At, t.Name); return new FileRows([], [], null, null, null); }
                header = head;
            }
            else if (!header.SequenceEqual(head))
            {
                Error("SR221", $"'{name}' has the columns ({string.Join(", ", head)}), but the files before it have ({string.Join(", ", header)})", t.Decl.At, t.Name);
                continue;
            }

            // Chunk by chunk: which records are rows is known for every chunk an edit did not touch.
            int firstRecord = 0;
            for (int c = 0; c < tree.Chunks.Count; c++)
            {
                _stop.ThrowIfCancellationRequested();
                var chunk = tree.Chunks[c];
                var cells = RowsOf(chunk, header.Length, header: c == 0 && !named);
                foreach (int w in cells.Wide)
                    Error("SR223", $"'{name}' line {tree.LineOf(firstRecord + w) + 1} has {chunk[w].FieldCount} fields, but there are {header.Length} columns", t.Decl.At, t.Name);
                segments.Add(new Segment(file, tree, chunk, firstRecord, cells, records.Count));
                records.AddRange(cells.Rows);
                if (outlined != null)
                {
                    // Where each row is in the file: the rows are the records RowsOf took (not the header, not blank, not too wide).
                    for (int r = c == 0 && !named ? 1 : 0; r < chunk.Length; r++)
                        if (!chunk[r].IsBlank && chunk[r].FieldCount <= header.Length) places.Add(firstRecord + r);
                }
                firstRecord += chunk.Length;
            }
        }
        if (header == null) return new FileRows([], [], null, null, null);
        var large = files.Length == 1 && trees[0] is { } one ? _sources.OutlineOf(one) : null;
        return new FileRows([.. records], segments, header, large, large == null ? null : [.. places]);
    }

    /// <summary>
    /// Where a row is written: its file, its position among the file's rows (from 0, below the
    /// header) and the line it starts on (from 0). For a row written in the book, the file is ""
    /// and the line is the book's.
    /// </summary>
    internal (string File, int Index, int Line) Place(TableData t, int row)
    {
        if (t.Segments.Count == 0) return ("", row, row < t.InlineRows.Count ? LineOf(t.InlineRows[row]) - 1 : 0);
        // The segment by halves (`file()`, `line()` are asked of every row of a log of millions: each answer is quick),
        // then the row's record and line, worked out once for the segment.
        var segments = t.Segments;
        int lo = 0, hi = segments.Count - 1, at = 0;
        while (lo <= hi)
        {
            int mid = (lo + hi) >>> 1;
            if (segments[mid].FirstRow <= row) { at = mid; lo = mid + 1; } else hi = mid - 1;
        }
        while (at > 0 && row >= segments[at].FirstRow + segments[at].Cells.Rows.Length) at++;
        while (at > 0 && segments[at].Cells.Rows.Length == 0) at--;
        if (at >= segments.Count) at = segments.Count - 1;
        var segment = segments[at];
        var (records, lines) = RowsOf(segment);
        int within = row - segment.FirstRow;
        if (within < 0 || within >= records.Length) return (segment.File, row, 0);
        if (!FirstRows.TryGetValue(t, out var firsts))
        {
            firsts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in segments) firsts.TryAdd(s.File, s.FirstRow);
            FirstRows.AddOrUpdate(t, firsts);
        }
        return (segment.File, row - firsts[segment.File], lines[within]);
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TableData, Dictionary<string, int>> FirstRows = new();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Segment, Tuple<int[], int[]>> SegmentRows = new();

    // For each row of a segment: its record's place in the file, and the line it starts on.
    static (int[] Records, int[] Lines) RowsOf(Segment s)
    {
        if (SegmentRows.TryGetValue(s, out var known)) return (known.Item1, known.Item2);
        var rows = s.Cells.Rows;
        var records = new int[rows.Length];
        var lines = new int[rows.Length];
        int line = s.Tree.LineOf(s.FirstRecord), j = 0;
        for (int i = 0; i < s.Chunk.Length && j < rows.Length; i++)
        {
            if (ReferenceEquals(s.Chunk[i], rows[j])) { records[j] = s.FirstRecord + i; lines[j] = line; j++; }
            line += s.Chunk[i].Newlines;
        }
        SegmentRows.AddOrUpdate(s, Tuple.Create(records, lines));
        return (records, lines);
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

    // ---- the columns of a file's table ----

    // Gives the columns nobody typed their types, and each column whose cells read only their own row what it is
    // calculated as: what is worked out of it chunk by chunk (subtotals, the values a pivot groups by) is kept with the
    // chunks, for the chunks of the files that stayed.
    void PrepareCsv(TableData t)
    {
        if (t.Segments.Count == 0) return;
        var data = t.Columns.Where(c => c.Raw is FieldColumn).ToList();

        foreach (var c in data.Where(c => c.Type.Kind == TypeKind.Infer))
        {
            int field = ((FieldColumn)c.Raw!).Field, mask = 0;
            // A column of a large file that the book does not speak of is text: to know more, every row would have
            // to be read. (To calculate with it, the book names it: `col NAME : number`, or uses it in a formula.)
            if (t.Aside.Contains(field)) { c.Type = new ColType(TypeKind.Text); continue; }
            if (t.Outlined is { } file) mask = KindsOf(t, file, field);
            else foreach (var s in t.Segments) mask |= KindsOf(s.Cells, field);
            c.Type = new ColType((RawKind)mask switch
            {
                RawKind.Number => TypeKind.Number,
                RawKind.Date => TypeKind.Date,
                RawKind.Month => TypeKind.Month,
                RawKind.DateTime => TypeKind.DateTime,
                RawKind.Bool => TypeKind.Bool,
                RawKind.Span => TypeKind.TimeSpan,
                _ => TypeKind.Text,
            });
        }

        // Where each column is in the file is part of it: a header renamed or moved must not bring back another column's cells.
        var types = string.Join("|", data.Select(c => $"{c.Name}@{((FieldColumn)c.Raw!).Field}:{c.Type.Kind}:{c.Type}"));
        foreach (var c in t.Columns)
            c.Signature = c.Raw is FieldColumn aside && t.Aside.Contains(aside.Field) ? null : Signature(t, c, types);
    }

    // Of a large file: the kinds of value a column holds, in every row. (Of a column the book speaks of:
    // it is read whole anyway. A column left aside is not asked: it is text, see PrepareCsv.) Kept with the file.
    static int KindsOf(TableData t, CsvFile file, int field) => file.Kinds.GetOrAdd(field, _ =>
    {
        int mask = 0;
        var column = file.Column(field);
        foreach (int record in t.RecordOf!)
            if (column[record].AsSpan().Trim().Length > 0) mask |= (int)KindOfRaw(column[record].Trim());
        return mask;
    });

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

    // What a column's cells depend on besides their own row's text, as text: two calculations with
    // the same signature give the same cell for the same record. Null: the cell depends on other
    // rows or other tables (an aggregate, a lookup), so what is worked out of it is not kept with the chunks.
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
            // (Where a row is written, file() and line(), is not of the row's own cells: a row may stand on another line
            // while its cells are what they were.)
            case CallExpr c:
                return !c.IsAggregate && !PlaceFunctions.Contains(c.Name) && c.Args.All(a => OwnRow(a, t, reads, busy));
            // A part of a date (日付.month) is of the row as the date is.
            case PathExpr { Segs: [NameSeg of, NameSeg part] } when DateParts.Contains(part.Name) && t?.Find(of.Name) is { Type.Kind: not TypeKind.Ref }:
                return OwnRow(new PathExpr([of], 0, 0), t, reads, busy);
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
