using System.Collections.Concurrent;
using System.IO.Enumeration;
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
    readonly Dictionary<string, (DateTime Written, long Length, CsvTree Tree, DateTime ReadAt)> _disk = new(Workbook.PathComparer);

    /// <summary>
    /// How close to when a file was read a time of writing is too close to tell by (as git's "racy" files): a file written
    /// so late may have been written again in the same tick of the file system's clock, with the same length, after it
    /// was read (FAT keeps times to 2 seconds). Read again the next time, whatever its size and time say (DESIGN.md §11.221).
    /// </summary>
    /// <remarks>Of every reader made from now on. (The tests, which write a file and read it in the same millisecond, set none.)</remarks>
    public static TimeSpan RacyAll { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>The window of <see cref="RacyAll"/>, of this reader.</summary>
    public TimeSpan Racy { get; init; } = RacyAll;

    /// <summary>Whether a file written at that time may have changed since it was read then, though its length and time say not.</summary>
    public static bool TooLate(DateTime written, DateTime readAt, TimeSpan racy) => racy > TimeSpan.Zero && written >= readAt - racy;

    /// <summary>A file over this many bytes, read from the disk by itself, is read in outline: its columns one by one, as asked for.</summary>
    public long OutlineOver { get; init; } = 16L << 20;

    readonly System.Runtime.CompilerServices.ConditionalWeakTable<CsvTree, CsvFile> _outlines = [];
    // For a file of rows of JSON: the CSV made of them that its tree was read from.
    readonly Dictionary<string, string> _rows = new(Workbook.PathComparer);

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
        // (Of rows made of the file, the CSV they were made into is the file as it stands: a file that changes is made into
        // another. Its length is asked only to know whether to read it in outline.)
        // (In outline or whole by what is read: of rows made of the file, the CSV they were made into.)
        var info = data != null ? null : new FileInfo(path);
        outline = outline && (data != null ? new FileInfo(data).Length : info!.Length) > OutlineOver;
        // (Asked for the files of a table side by side: what is known is looked at and kept under a lock, read outside it.)
        (DateTime Written, long Length, CsvTree Tree, DateTime ReadAt) kept;
        lock (_disk)
        {
            if (_disk.TryGetValue(path, out kept) && _rows.GetValueOrDefault(path) == data && (OutlineOf(kept.Tree) != null) == outline
                && (data != null || kept.Written == info!.LastWriteTimeUtc && kept.Length == info.Length && !TooLate(kept.Written, kept.ReadAt, Racy))) return kept.Tree;
        }
        var readAt = DateTime.UtcNow;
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
            _disk[path] = (info?.LastWriteTimeUtc ?? default, info?.Length ?? -1, read, readAt);
            if (data != null) _rows[path] = data; else _rows.Remove(path);
        }
        return read;
    }

    readonly Dictionary<string, (DateTime Written, long Length, string[]? Head)> _heads = new(Workbook.PathComparer);

    /// <summary>
    /// The names on a file's first line (null: none), as an editor has it when it is open in one, else read from the
    /// start of the file on the disk, once until it changes: what a table of several files asks of each before it reads
    /// any (<see cref="ColumnsByName"/>).
    /// </summary>
    /// <summary>The records of a file as an editor has it; null: it is open in none.</summary>
    internal CsvTree? Opened(string path) => open?.Invoke(path);

    internal string[]? Head(FileInfo info)
    {
        if (open?.Invoke(info.FullName) is { } tree) return ColumnsByName.Head(tree);
        lock (_heads) if (_heads.TryGetValue(info.FullName, out var kept) && kept.Written == info.LastWriteTimeUtc && kept.Length == info.Length) return kept.Head;
        var head = ColumnsByName.Head(info.FullName);
        lock (_heads) _heads[info.FullName] = (info.LastWriteTimeUtc, info.Length, head);
        return head;
    }

    /// <summary>
    /// The texts of books open in an editor, by their whole paths (null: not open there): a book that uses one (`use "…"`)
    /// reads it as it stands there, saved or not. DESIGN.md §11.232.
    /// </summary>
    public Func<string, string?>? OpenBooks { get => _openBooks; init => _openBooks = value; }
    Func<string, string?>? _openBooks;

    /// <summary>The text of a book another uses: as an editor has it, else the disk's. Throws what reading a file throws.</summary>
    public string BookText(string path) => OpenBooks?.Invoke(path) ?? File.ReadAllText(path);

    /// <summary>
    /// These sources, every file read as they read it (what they read is theirs too, and what is read by these), with
    /// the texts of some books from elsewhere: <paramref name="books"/>, null there for the text these give.
    /// </summary>
    public BookSources WithBooks(Func<string, string?> books)
    {
        var copy = (BookSources)MemberwiseClone();
        var mine = OpenBooks;
        copy._openBooks = path => books(path) ?? mine?.Invoke(path);
        return copy;
    }

    /// <summary>Sources with the records of files from elsewhere (<paramref name="open"/>; null there: the disk's): the books used read as these read them.</summary>
    public BookSources Over(Func<string, CsvTree?> open) => new(open) { OpenBooks = OpenBooks };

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

    /// <summary>
    /// Whether whoever keeps these sources tells of every change to the files under the folders the patterns of a book
    /// list (<see cref="Changed"/>), as an editor that watches them does: then what a pattern found is kept until a change
    /// under its folder is told, and a calculation does not list the folders again (DESIGN.md §11.17). Else each one does.
    /// </summary>
    public bool Told { get; init; }

    readonly Dictionary<string, (string Folder, FileInfo[] Files)> _found = new(Workbook.PathComparer);
    // (Counted up at each change told: a listing that was going on while one was told is not kept.)
    long _changes;

    // The files a pattern finds (`list`), kept while nothing under its folder is told to have changed. None found: not kept
    // (a folder not there yet is not watched).
    internal FileInfo[] Found(string pattern, string folder, Func<FileInfo[]> list)
    {
        if (!Told) return list();
        long changes;
        lock (_found)
        {
            if (_found.TryGetValue(pattern, out var kept)) return kept.Files;
            changes = _changes;
        }
        var files = list();
        lock (_found) if (_changes == changes && files.Length > 0) _found[pattern] = (folder, files);
        return files;
    }

    /// <summary>
    /// Told that files or folders changed (written, made, deleted, renamed): what the patterns found in the folders they
    /// are in, or in folders under them, is listed again. Null: anything may have changed.
    /// </summary>
    public void Changed(IEnumerable<string>? paths)
    {
        lock (_found)
        {
            _changes++;
            if (paths == null) { _found.Clear(); return; }
            foreach (var path in paths)
            {
                var full = Path.GetFullPath(path);
                foreach (var (pattern, (folder, _)) in _found.ToArray())
                    if (Within(full, folder) || Within(folder, full)) _found.Remove(pattern);
            }
        }
    }

    // Whether a path is a folder or that folder, or is in it or under it.
    static bool Within(string path, string folder) =>
        path.StartsWith(folder, Workbook.PathComparison)
        && (path.Length == folder.Length || folder[^1] is '\\' or '/' || path[folder.Length] is '\\' or '/');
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
        // (A table may read some of its files in outline and the others whole: the row's chunk says which.)
        public string this[int row]
        {
            get
            {
                if (table.RecordOf is not { } records) return table.RecordAt(row).Field(position).Trim();
                var layout = table.CellLayout;
                int block = layout.Find(row, out int at);
                if (table.Segments[block].Outlined is not { } file) return layout.Chunks![block].Rows[at].Field(position).Trim();
                return (table.Aside.Contains(position) ? file.Cell(records[row], position) : file.Column(position)[records[row]]).Trim();
            }
        }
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

    // The columns of all the files of a table whose first lines name other columns, in the order they are first named,
    // and (in the table's ByName) the files that name others than those, each read from a copy with them: when every
    // column some file has not is one the table says may not be there, `col NAME?`. Null: the files name the same, or the
    // table reads them some other way (a text by a format, rows of JSON, `names`), or a column is not said so: then
    // they are held against the first, and what differs is said (SR221).
    string[]? ColumnsOfAll(TableData t, string[] files, Func<string, FileInfo> listed)
    {
        var d = t.Decl;
        t.ByName.Clear();
        if (files.Length < 2 || d.ReadsText || d.ColumnNames != null || d.Range != null || d.Each != null || d.Lines != null || !files.All(ColumnsByName.Is)) return null;
        var heads = files.Select(f => _sources.Head(listed(f))).ToArray();
        if (heads.FirstOrDefault(h => h != null) is not { } first || heads.All(h => h == null || h.AsSpan().SequenceEqual(first))) return null;
        // (A name twice on one line is said as it is: SR223.)
        if (heads.Any(h => h != null && h.Distinct().Count() != h.Length)) return null;
        var all = new List<string>();
        var known = new HashSet<string>();
        foreach (var head in heads) foreach (var name in head ?? []) if (known.Add(name)) all.Add(name);
        if (NotInAll(t, all, heads).Count > 0) return null;
        for (int i = 0; i < files.Length; i++) if (heads[i] is { } head && !head.AsSpan().SequenceEqual(all.ToArray())) t.ByName.Add(files[i]);
        return [.. all];
    }

    // The columns some of the files have not, that the table does not say may not be there (`col NAME?`).
    static List<string> NotInAll(TableData t, IEnumerable<string> columns, IEnumerable<string[]?> heads)
    {
        var maybe = t.Decl.Cols.Where(c => c.Maybe).Select(c => c.Written ?? c.Name).ToHashSet();
        return [.. columns.Where(name => !maybe.Contains(name) && heads.Any(h => h != null && !h.Contains(name)))];
    }

    // SR221: what a file's columns are against those of the files before it. Of a few, both whole; of many, what one has
    // and the other has not (two logs of events, 473 columns, were a finding of 9,000 letters). DESIGN.md §11.331.
    internal static string ColumnsApart(string name, string[] head, string[] before)
    {
        if (head.Length + before.Length <= 24) return $"'{name}' has the columns ({string.Join(", ", head)}), but the files before it have ({string.Join(", ", before)})";
        static string Some(List<string> names) => string.Join(", ", names.Take(8)) + (names.Count > 8 ? $", … and {names.Count - 8} more" : "");
        var more = head.Except(before).ToList();
        var fewer = before.Except(head).ToList();
        var said = new List<string>();
        if (more.Count > 0) said.Add($"{more.Count} that they have not ({Some(more)})");
        if (fewer.Count > 0) said.Add($"not {fewer.Count} of theirs ({Some(fewer)})");
        if (said.Count == 0) said.Add("the same ones in another order");
        return $"'{name}' has {head.Length} columns, the files before it {before.Length}: it has {string.Join(", and ", said)}";
    }

    // The file made of a file of a table, noted with the table: what was read of its lines is kept beside it.
    static string? MadeOf(TableData t, string file, string? made)
    {
        if (made != null) t.Made[file] = made;
        return made;
    }

    // Of rows of JSON the table read as they are (no `pattern`), the CSV they were made into: where each row was read
    // from is kept beside it (DESIGN.md §11.239). (Made already, by the tree: asked again, it is found.)
    static void OfJson(TableData t, string file, string[] files)
    {
        if (!t.Made.ContainsKey(file) && JsonRows.Is(file)) t.Made[file] = JsonRows.Csv(file, files);
    }

    // The CSV made of a text file the table reads in a way of its own (columns at fixed places, a pattern, the cells of a
    // sheet `range` says); null: none.
    static string? TextRows(TableData t, FileInfo file, Action<long, long>? along = null, CancellationToken stop = default) =>
        t.Decl.EachFile ? FilesEach.Csv(file)
        : t.Decl.Range is { } range ? Sheets.Csv(file.FullName, range)
        : t.Decl.ColumnNames == null && Sheets.Laid(file.FullName)?.Titled(Packed.Shown(file.FullName) is var shown ? $"{Path.GetFileName(Path.GetDirectoryName(shown))}/{Path.GetFileName(shown)}" : "") is { } titled ? throw new InvalidDataException(titled)
        : t.Decl.Widths is { } widths ? FixedRows.Csv(file, widths, t.Decl.ColumnNames) : t.Decl.Pattern is { } pattern ? PatternRows.Csv(file, pattern, t.Decl.Lines, along, stop, t.Decl.Rest, DatedOf(t, file), [.. t.Decl.Levels, .. t.Decl.Stamps, .. t.Decl.Sections])
        // (`each`: a row of each item of an array of the rows of JSON. DESIGN.md §11.240.)
        : t.Decl.Each is { } each ? (JsonRows.Is(file.FullName) ? JsonRows.Csv(file.FullName, t.Files, each, t.Decl.Lines) : throw new InvalidDataException($"`each {each}` makes a row of each item of an array in rows of JSON: {file.Name} holds none (CSV, a text, a sheet)"))
        // (`lines` of rows of JSON: those lines alone. DESIGN.md §11.392.)
        : t.Decl.Lines is { } only ? (JsonRows.Is(file.FullName) ? JsonRows.Csv(file.FullName, t.Files, null, only)
            : throw new InvalidDataException($"`lines` chooses the lines of a log (read by a `format`, a `pattern` or a `start`) or of rows of JSON: the rows of {file.Name} are chosen by a condition under the table, `where …`"))
        // (Logs of Windows events read together: each with the columns of them all. DESIGN.md §11.331.)
        : Evtx.Together(file.FullName, t.Files);

    // A file of a database (SQLite, LiteDB: its first bytes say so, "SQLite", "LiteDB" or "LiteDB 4"; null: none), read as
    // a folder of its tables (DESIGN.md §11.317. Read as CSV, it came out a table of binary: §11.105). Asked of a file once
    // for as long as it stays the same: a book is read again at every edit, and a table of 609 files opened each of them for it.
    internal static string? Database(FileInfo file)
    {
        if (!file.Exists || file.Length < 16) return null;
        if (_databases.TryGetValue(file.FullName, out var known) && known.Length == file.Length && known.Written == file.LastWriteTimeUtc) return known.Kind;
        Span<byte> head = stackalloc byte[64];
        // (A file that may not be opened is no database Soro reads, and is not kept as none: it may be opened later. Asked
        // of a file a table names, this threw, and a table of the files themselves, `each file`, which opens none, was
        // refused with the words of the exception; of a file a pattern finds, the folder's listing ended there with
        // nothing said, GlobFiles. Soro-Lab r143, DESIGN.md §11.530.)
        try { using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1); stream.ReadAtLeast(head, 64, throwOnEndOfStream: false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        // (LiteDB writes its name into its first page: a `.db` of it was read as a text of columns at fixed places. LiteDB 5
        // writes it 32 bytes in, LiteDB 4 25: Soro reads only the first. DESIGN.md §11.317.)
        var kind = head[..16].SequenceEqual("SQLite format 3\0"u8) ? "SQLite" : head.IndexOf("** This is a LiteDB file **"u8) is var at and >= 0 ? (at == 25 ? "LiteDB 4" : "LiteDB") : null;
        // (Kept for as long as the process runs, which may be long, and over every file looked at: a few at a time.)
        if (_databases.Count >= MostDatabasesKnown) _databases.Clear();
        _databases[file.FullName] = (file.Length, file.LastWriteTimeUtc, kind);
        return kind;
    }
    const int MostDatabasesKnown = 10_000;
    static readonly ConcurrentDictionary<string, (long Length, DateTime Written, string? Kind)> _databases = new(PathComparer);

    /// <summary>
    /// How the paths of files are told apart: as the file system of the machine does. Windows and macOS find a file by its
    /// name whatever the case of its letters; Linux has `Data.csv` and `data.csv` side by side, two files (DESIGN.md §11.221).
    /// </summary>
    public static StringComparer PathComparer => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <inheritdoc cref="PathComparer"/>
    public static StringComparison PathComparison => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    // The day of the times of a file `day` gives (null: none, or the name of the file and its folder say no day).
    static PatternRows.Dated? DatedOf(TableData t, FileInfo file) =>
        t.Decl.Day is not { } day || t.Decl.Clocks.Length == 0 ? null
        : (day == "fileDate()" ? DayOf(Packed.Shown(file.FullName)) : DateOnly.ParseExact(day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)) is { } on ? new PatternRows.Dated(on, t.Decl.Clocks) : null;

    /// <summary>
    /// The files a pattern names: `*` and `?` within a name, `**` for any folders below (`Logs/**/*.log`: the logs in
    /// Logs and in every folder under it). Which folder a row is from: `folder()`, `folderPath()`.
    /// </summary>
    public static string[] Glob(string full, bool whole = false) => [.. GlobFiles(full, whole).Select(f => f.FullName)];

    // The folder a pattern lists, and the folders under it (the part before the first `*` or `?`); null: not a pattern.
    // (A path into an archive, `case.zip/logs/Robot.log` or `app.1.log.gz`, is listed as a pattern is: the folder is the
    // archive's, where it is written again. DESIGN.md §11.224.)
    internal static string? FolderOf(string full)
    {
        var parts = full.Replace('\\', '/').Split('/');
        int first = Array.FindIndex(parts, p => p.Contains('*') || p.Contains('?'));
        if (first < 0) return Packed.Into(full) is { } packed ? packed.Archive.DirectoryName : null;
        var root = string.Join(Path.DirectorySeparatorChar, parts[..first]);
        if (Packed.Into(root) is { } into) return into.Archive.DirectoryName;
        return root.Length == 0 || root.EndsWith(':') ? root + Path.DirectorySeparatorChar : root;
    }

    /// <summary>Whether a path is read as a pattern is: it has `*` or `?`, or it goes into an archive.</summary>
    public static bool ReadAsPattern(string full) => full.Contains('*') || full.Contains('?') || Packed.Into(full) != null;

    /// <summary>
    /// A file a folder listed, with its size and time as they are now; false: it is gone since. On Windows a folder's
    /// listing has the size and the time a file had when it was last closed: of a log its writer holds open they are
    /// those of hours ago, 0 bytes of one written anew since the program started. A table read such a file up to that
    /// length (none of its lines, or not the last of them), and a folder looked at called it empty and left it out of the
    /// book. So each file listed is asked itself. (Elsewhere the listing asks each file as it is.) Soro-Lab r132,
    /// DESIGN.md §11.517.
    /// </summary>
    internal static bool AsItIs(FileInfo listed)
    {
        if (OperatingSystem.IsWindows()) listed.Refresh();
        return listed.Exists;
    }

    // The files a pattern names, as the folders list them, each with its size and time as they are (AsItIs): the largest
    // of a table's files is read first, and each is read up to the length it has.
    // (`whole`: the files themselves, `each file`: a database or a `.gz` is one file, not the tables or the log it holds.)
    internal static FileInfo[] GlobFiles(string full, bool whole = false)
    {
        var parts = full.Replace('\\', '/').Split('/');
        int first = Array.FindIndex(parts, p => p.Contains('*') || p.Contains('?'));
        if (whole && first < 0 && File.Exists(full)) return [new FileInfo(full)];
        // (Into an archive before any pattern: what it holds, as the rest of the path names it.)
        if (Packed.Into(first < 0 ? full : string.Join(Path.DirectorySeparatorChar, parts[..first])) is { } into)
            return Packed.Files(into.Archive, [.. into.Inside, .. first < 0 ? [] : parts[first..]], whole);
        if (first < 0) return File.Exists(full) ? [new FileInfo(full)] : [];
        var root = string.Join(Path.DirectorySeparatorChar, parts[..first]);
        if (root.Length == 0 || root.EndsWith(':')) root += Path.DirectorySeparatorChar;
        var found = new List<FileInfo>();
        // Each folder is listed once, its files and its folders together (a book asks at every version: 57 folders, each
        // asked whether it is there, for its files, and for its folders, was half of a version that changed nothing). A
        // name is matched as the listing of a folder by a pattern matches it.
        void Walk(DirectoryInfo dir, int i)
        {
            try
            {
                if (parts[i] == "**" && i == parts.Length - 1) { foreach (var f in dir.GetFiles("*", SearchOption.AllDirectories)) Add(f); return; }
                Take(dir.GetFileSystemInfos(), i);
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { }
        }
        void Take(FileSystemInfo[] listed, int i)
        {
            var part = parts[i];
            bool last = i == parts.Length - 1;
            if (part == "**")
            {
                // (Any folders below: none, so the next part is said of this folder; or one more.)
                if (last) { foreach (var e in listed) if (e is FileInfo f) Add(f); else if (e is DirectoryInfo sub) Walk(sub, i); return; }
                Take(listed, i + 1);
                foreach (var e in listed) if (e is DirectoryInfo sub) Walk(sub, i);
                return;
            }
            var expression = FileSystemName.TranslateWin32Expression(part);
            foreach (var e in listed)
            {
                if (!FileSystemName.MatchesWin32Expression(expression, e.Name, ignoreCase: !OperatingSystem.IsLinux())) continue;
                if (last) { if (e is FileInfo f) Add(f); }
                else if (e is DirectoryInfo sub) Walk(sub, i + 1);
                // (A zip the pattern goes on into, `logs/*.zip/**/*.log`: as a folder.)
                // (A workbook too, as a folder of its sheets: `提出/*/成績.xlsx/課題1`.)
                // (And a database, as a folder of its tables: `cases/*/state.db/jobs`. DESIGN.md §11.317.)
                else if (e is FileInfo zip && AsItIs(zip) && (Packed.IsZip(zip.Name) || Sheets.Is(zip.Name) && !Sheets.IsOwner(zip.Name) || Databases.Is(zip))) found.AddRange(Packed.Files(zip, parts[(i + 1)..], whole));
            }
        }
        // (A .gz is what it holds: `*.log*` finds `app.1.log.gz`, and reads `app.1.log`. A workbook is its one sheet, a
        // database its one table.)
        void Add(FileInfo f)
        {
            if (!AsItIs(f)) return;
            if (whole) { found.Add(f); return; }
            // (Not what Excel writes beside a workbook it has open, `~$成績.xlsx`: no workbook.)
            if (Sheets.Is(f.Name)) { if (!Sheets.IsOwner(f.Name)) found.AddRange(Packed.Files(f, [])); }
            else if (Databases.Is(f)) found.AddRange(Packed.Files(f, []));
            else found.Add(Packed.IsGz(f.Name) ? Packed.Gz(f) : Evtx.Is(f.Name) ? Evtx.Table(f) : f);
        }
        Walk(new DirectoryInfo(root), first);
        return [.. found.DistinctBy(f => f.FullName, PathComparer)];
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

    /// <summary>The bytes of a table's files past which <see cref="SampleFiles"/> reads some of them: under it, all are read (32 MB; null: that).</summary>
    public static readonly AsyncLocal<long?> SampleAbove = new();

    /// <summary>Of a book made with <see cref="SampleFiles"/>: the tables that read fewer files than they name (`raw: 3 of 609 files`); empty when none.</summary>
    public List<string> Sampled { get; } = [];

    readonly HashSet<string> _listedFolders = new(PathComparer);

    /// <summary>
    /// The folders the book's patterns list, with the folders under them: what is to be watched for the book to be told
    /// of a file made, written or deleted there (<see cref="BookSources.Changed"/>).
    /// </summary>
    public IReadOnlyCollection<string> ListedFolders { get { lock (_listedFolders) return [.. _listedFolders]; } }

    /// <summary>
    /// What a table read from its files, as it was when it was read: each file's size and time of writing (as its folder
    /// listed it, or as it was asked when named), and the files each of its patterns (a full path) found, in order. Part of
    /// what its rows came to (<see cref="FileRows"/>): a table whose rows are taken from the version before read what that
    /// version read, so what a book read is known without asking the disk again (<see cref="BookInputs"/>).
    /// </summary>
    internal sealed record ReadFiles(IReadOnlyList<(string File, long Length, DateTime Written)> Files, IReadOnlyList<(string Pattern, string[] Found, bool Whole)> Listings);

    // The patterns and the names of files (full paths) that found no file: the tables of them have no rows, and a file that
    // comes there later is a change.
    readonly HashSet<string> _foundNothing = new(PathComparer);

    /// <summary>What the book read, as it was when it was read: of each table that reads files, and the patterns that found none.</summary>
    internal (IEnumerable<ReadFiles> Tables, IReadOnlyCollection<string> FoundNothing) WhatWasRead
    {
        get
        {
            lock (_foundNothing)
                // (Of every table with a unit: the sources of a table of several too, which are not among the book's tables.)
                return (_keyed.Values.Select(t => t.Rows?.Made).OfType<FileRows>().Select(r => r.Read).ToList(), [.. _foundNothing]);
        }
    }

    void LoadCsv(TableData t)
    {
        // (How its lines are read was written and could not be read: said there. The file is not read as fields then.)
        if (t.Decl.Unread) return;
        if (t.Decl.Rest is { } rest && (t.Decl.Pattern == null || PatternRows.Names(t.Decl.Pattern).Contains(rest)))
        {
            Error("SR229", t.Decl.Pattern == null ? $"`rest {rest}` is of a text read by a pattern: write `pattern` under '{t.Name}' too"
                : $"'{rest}' is a group of the pattern already: `rest` names another column, the one the lines under a row go into", t.Decl.At, t.Name);
            return;
        }
        // (`each file` reads nothing the files hold: a line that says how they are read says something else is meant.)
        if (t.Decl.EachFile && (t.Decl.Pattern != null ? "format` or `pattern" : t.Decl.Widths != null ? "widths" : t.Decl.Range != null ? "range" : t.Decl.ColumnNames != null ? "names" : t.Decl.Lines != null ? "lines" : t.Decl.Rest != null ? "rest" : null) is { } reads)
        {
            Error("SR229", $"`each file` makes a row of each file of '{t.Name}' (its columns {string.Join(", ", FilesEach.Columns)}) and reads nothing the files hold, and `{reads}` says how they are read: one of the two. For both, a table of each", t.Decl.At, t.Name);
            return;
        }
        // (`lines` of a file that is not read line by line was read past, with nothing said, and every row was there.
        // Of a file that turns out to be such a one: TextRows. Soro-Lab c02, DESIGN.md §11.392.)
        if (t.Decl.Lines != null && t.Decl.Pattern == null && (t.Decl.Widths != null || t.Decl.Range != null))
        {
            Error("SR229", $"`lines` chooses the lines of a log (read by a `format`, a `pattern` or a `start`) or of rows of JSON: the rows of '{t.Name}', cut by {(t.Decl.Widths != null ? "`widths`" : "`range`")}, are chosen by a condition under it, `where …`", t.Decl.At, t.Name);
            return;
        }
        var from = FilesOf(t.Decl, t.Name);
        if (from.Wrong is var (code, message)) Error(code, message, t.Decl.At, t.Name);
        if (from.Sampled is { } some) Sampled.Add(some);
        if (from.Origin is { } none) { t.Origin = none; WithoutFiles(t); return; }
        if (from.Wrong != null) return;
        LoadFiles(t, from);
    }

    /// <summary>
    /// What the `from` of a table that reads files finds: the parts written, the files it reads in their order (some of
    /// them, of a book made with <see cref="SampleFiles"/>), each as its folder listed it, and what each pattern found.
    /// <see cref="Wrong"/>: what is to be said of it at the table (a file that is not there, an archive that cannot be
    /// read); <see cref="Origin"/>: it reads no file, and this is where its rows are from.
    /// </summary>
    sealed record FilesFound(string[] Parts, string[] Files, Dictionary<string, FileInfo> Listed, List<(string Pattern, string[] Found, bool Whole)> Listings)
    {
        public (string Code, string Message)? Wrong { get; init; }
        public string? Origin { get; init; }
        public string? Sampled { get; init; }
    }

    // What each `from` found, by what was asked: found once a book. Before any table is made, all of them are (AllFiles):
    // the name a file is said by, `file()` and the place of a row, is by all the files the book reads (two of one name
    // are said with their folders), and a table made before another would say it without the other's. DESIGN.md §11.524.
    readonly Dictionary<string, FilesFound> _filesOf = [];

    FilesFound FilesOf(TableDecl d, string name)
    {
        string key = string.Join('\u001f', [name, d.SourceFile, d.EachFile ? "each" : "", d.MayBeAbsent ? "?" : "", d.Pattern ?? "", d.Written ?? "", d.Home ?? "", .. d.Except]);
        lock (_filesOf) if (_filesOf.TryGetValue(key, out var known)) return known;
        var found = Find(d, name);
        lock (_filesOf) return _filesOf.TryGetValue(key, out var other) ? other : _filesOf[key] = found;
    }

    // Whether a table that names files reads them at all: not when how its lines are read could not be read, or is said
    // twice over (what LoadCsv says of it).
    static bool ReadsFiles(TableDecl d) => d.SourceFile != null && !d.Unread;

    /// <summary>
    /// Finds the files of every table of the book that reads files, before any table is made, and with them the name each
    /// file is said by (<see cref="FileName"/>): the same whichever table is made first.
    /// </summary>
    void FindAllFiles()
    {
        var all = new List<string>();
        var seen = new HashSet<string>(PathComparer);
        foreach (var d in Decl.Tables.Concat(Decl.TablesAsked))
        {
            if (ReadsFiles(d) && d.Parts.Count == 0) foreach (var f in FilesOf(d, d.Name).Files) if (seen.Add(f)) all.Add(f);
            // (The files a table of several sources names: each read as a table of its own, Union.)
            foreach (var p in d.Parts.Where(p => p.IsFile))
                foreach (var f in FilesOf(PartOf(p), p.Alias).Files) if (seen.Add(f)) all.Add(f);
        }
        _allFiles = all;
        // (What the names are by: the files that share a name, and the folder the book's files are in. All a cell that
        // asked a file's name read of the others.)
        _namesSaid = FilesDir + "\u001f" + string.Join('\u001f', all.GroupBy(f => Path.GetFileName(Packed.Shown(f)), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).SelectMany(g => g).Select(FullPath).Order(StringComparer.Ordinal));
        _namesFact = Fact(FactKey.FileNames, "", _namesSaid);
    }

    // A file among the sources of a table of several, as a table of its own.
    static TableDecl PartOf(PartDecl p)
    {
        var part = new TableDecl(p.Alias, p.At) { SourceFile = p.Source };
        part.Shape.Add(p.At);
        return part;
    }

    FilesFound Find(TableDecl d, string name)
    {
        var pattern = Expanded(d.SourceFile!);
        // One file, a pattern (`*.csv`), or several of either with commas between (`A.csv, B.csv`): read one after
        // another as one table, in the order they are written (the files of a pattern by their names). A file that is
        // named twice is read once. (A file whose own name has a comma in it is found as it is written.)
        var parts = File.Exists(Path.GetFullPath(Path.Combine(FilesDir, pattern))) ? [pattern] : pattern.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
        var found = new List<string>();
        var seen = new HashSet<string>(PathComparer);
        bool emptied = false;
        // (The files a pattern found, as the folder listed them, with their sizes and times: the largest are read first, and
        // what a file is made into is named by its size and time without asking each file again.)
        var listed = new Dictionary<string, FileInfo>(PathComparer);
        FileInfo Listed(string file) => listed.TryGetValue(file, out var info) ? info : new FileInfo(file);
        var listings = new List<(string Pattern, string[] Found, bool Whole)>();
        foreach (var part in parts)
        {
            var full = Path.GetFullPath(Path.Combine(FilesDir, part));
            string[] of;
            if (ReadAsPattern(full))
            {
                var folder = FolderOf(full)!;
                lock (_listedFolders) _listedFolders.Add(folder);
                FileInfo[] infos;
                try { infos = FoundBy(d, full, folder); }
                catch (InvalidDataException e)
                {
                    // (An archive that cannot be read: said, as a file that cannot be. It is listed again when it changes.)
                    return new(parts, [], listed, listings) { Wrong = ("SR223", e.Message) };
                }
                foreach (var f in infos) listed[f.FullName] = f;
                of = [.. infos.Select(f => f.FullName)];
                // (But those the table leaves out, `except "cef_log*"`: by their names, as they are known: in the archive.)
                if (d.Except.Count > 0)
                {
                    try { of = LeftAfter(d, folder, of, [name]); }
                    catch (InvalidDataException e)
                    {
                        // (Of no rows, with the columns its lines name: what reads them says nothing more of it.)
                        return new(parts, [], listed, listings) { Wrong = (e.Message.StartsWith('\'') ? "SR201" : "SR223", e.Message), Origin = $"{string.Join(", ", parts)} (no file)" };
                    }
                }
                Array.Sort(of, StringComparer.Ordinal);
                listings.Add((full, of, d.EachFile));
                // (Read in the order of the names they are known by: of several zips, the folder each is unpacked into is
                // named by a hash.)
                if (of.Any(Packed.IsUnpacked)) of = [.. of.OrderBy(Packed.Shown, StringComparer.Ordinal)];
                // (The files of a log by the times they begin, when each writes its day: a log written in turn, `Robot.log`,
                // `Robot0.log`, `Robot1.log`, by its names was 12-08, 12-01, then the latest, and `first()` of it said
                // 12-08 and `last()` 12-01. DESIGN.md §11.110.)
                if (d.Pattern is { } reading && of.Length > 1 && of.Select(f => PatternRows.FirstTime(Listed(f), reading)).ToArray() is var begins && begins.All(b => b != null))
                    of = [.. of.Select((f, i) => (f, i)).OrderBy(x => begins[x.i]).Select(x => x.f)];
            }
            else of = File.Exists(full) ? [full] : [];
            if (of.Length == 0)
            {
                // (A file named whole that is not there, as a pattern that finds none: once it is there, what the book read
                // has changed. A server that keeps the book went on saying "no file matches" of a file written since.)
                lock (_foundNothing) _foundNothing.Add(full);
                // (`table helm? from …`: files that may not be there are none, and that is nothing to say.)
                if (d.MayBeAbsent) continue;
                // (Of a book used: as it writes it, and where its path led.)
                return new(parts, [], listed, listings)
                {
                    Wrong = ("SR222", (d.Written is { } written ? $"no file matches '{written}' of {Path.GetFileName(d.Home)} (looked for {full.Replace('\\', '/')})"
                        : $"no file matches '{part}' (looked in {FilesDir})")
                        + $"; where a folder may well hold no such file (a kind of log a customer did not send), the table says so by a `?` after its name, `table {name}? from …`, and is one of no rows then"),
                    Origin = $"{string.Join(", ", parts)} (no file)",
                };
            }
            // (A collection of a database that holds no document is no file of rows: no rows, and no columns but those the
            // table's lines name, as of files that are not there. DESIGN.md §11.317.)
            foreach (var file in of) if (seen.Add(file)) { if (Databases.Holds(file) && Listed(file).Length == 0) emptied = true; else found.Add(file); }
        }
        if (found.Count == 0) return new(parts, [], listed, listings) { Origin = $"{string.Join(", ", parts)} ({(emptied ? "no rows" : "no file")})" };
        string[] files = [.. found];
        string? sampled = null;
        // (Files that are few bytes all told are read whole all the same: 0.5 MB of logs read 5 of 12 files, and the
        // numbers the book showed were not those its questions answered with. DESIGN.md §11.102.)
        if (!d.EachFile && SampleFiles.Value is int sample && files.Length > sample && files.Sum(f => Listed(f).Length) > (SampleAbove.Value ?? 32L << 20))
        {
            // Some of each kind: the largest file, then one from each folder in turn (the names alone would take the first
            // folder's, which may be the smallest), in the order of the files.
            var sizes = files.ToDictionary(f => f, f => Listed(f).Length);
            var chosen = new List<string> { files.MaxBy(f => sizes[f])! };
            foreach (var folder in files.GroupBy(f => Path.GetDirectoryName(f)).OrderByDescending(g => g.Sum(f => sizes[f])))
            {
                if (chosen.Count >= sample) break;
                if (!folder.Any(chosen.Contains)) chosen.Add(folder.First());
            }
            foreach (var f in files) { if (chosen.Count >= sample) break; if (!chosen.Contains(f)) chosen.Add(f); }
            sampled = ($"{name}: {sample} of {files.Length:#,0} files ({chosen.Sum(f => sizes[f]) / 1048576.0:#,0.#} of {sizes.Values.Sum() / 1048576.0:#,0.#} MB: the largest, and one of each of the largest folders)");
            files = [.. files.Where(chosen.Contains)];
        }
        return new(parts, files, listed, listings) { Sampled = sampled };
    }

    // Reads the files a table's `from` found: their trees, and the rows of them.
    void LoadFiles(TableData t, FilesFound from)
    {
        var (parts, files, listed, listings) = from;
        FileInfo Listed(string file) => listed.TryGetValue(file, out var info) ? info : new FileInfo(file);
        // (Files named by a pattern: the pattern, and how many. A file outside the book's folder by its whole path, as a
        // pattern is: not a long ../../, DESIGN.md §11.101.)
        // (Of a book used, its files as that book writes them, and whose: `prices.csv (of shop.soro)`. DESIGN.md §11.232.)
        t.Origin = t.Decl.Written is { } asWritten && t.Decl.Home is { } home
            ? (parts.Any(p => p.Contains('*') || p.Contains('?')) || files.Length > 3 ? $"{asWritten} ({files.Length:#,0} files, of {Path.GetFileName(home)})" : $"{asWritten} (of {Path.GetFileName(home)})")
            : parts.Any(p => p.Contains('*') || p.Contains('?')) || files.Length > 3
            ? $"{string.Join(", ", parts)} ({files.Length:#,0} files)"
            : string.Join(", ", files.Select(Packed.Shown).Select(f => Path.GetRelativePath(FilesDir, f) is var near && !near.StartsWith("..") && !Path.IsPathRooted(near) ? near.Replace('\\', '/') : f.Replace('\\', '/')));
        var told = Progress.Value;
        t.Files.AddRange(files);

        // The trees of the files, as they are now, each asked for once: a large file is read in outline, its columns as
        // they are asked for, the others whole; several side by side (what was read of a file that stayed is kept, so
        // that a version of the book whose files stayed asks only whether they did).
        // Columns at fixed places (`widths`): the file is cut there, whatever its name ends with. A text read by a pattern
        // (`pattern`): each line by it.
        // Files whose first lines name other columns are read by the names: each of them from a copy with the columns of
        // them all (ColumnsByName; DESIGN.md §11.515). Asked of their first lines alone, before any is read.
        var columns = ColumnsOfAll(t, files, Listed);
        string? Rows(string file, Action<long, long>? along) =>
            columns != null && t.ByName.Contains(file) ? ColumnsByName.Csv(Listed(file), columns) : TextRows(t, Listed(file), along, _stop);
        // (Open in an editor, such a file is read as the editor has it, its records put in the table's order here.)
        CsvTree Read(string file, Action<long, long>? along) =>
            columns != null && t.ByName.Contains(file) && _sources.Opened(file) is { } open ? ColumnsByName.Tree(open, columns)
            : _sources.Tree(file, outline: true, together: files, rows: MadeOf(t, file, Rows(file, along)));
        var trees = new CsvTree?[files.Length];
        var unread = new Exception?[files.Length];
        if (files.Length == 1)
        {
            var name = Path.GetFileName(files[0]);
            var along = told == null ? null : (Action<long, long>)((at, of) =>
                told((int)(at * 1000 / Math.Max(of, 1)), 1000, $"{t.Name}: reading {name} ({at / 1048576.0:#,0} of {of / 1048576.0:#,0} MB)"));
            try { trees[0] = Read(files[0], along); OfJson(t, files[0], files); }
            catch (InvalidDataException e) { unread[0] = e; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && Unopened(files[0]) != null) { unread[0] = e; }
        }
        else
        {
            int done = 0;
            told?.Invoke(0, files.Length, $"{t.Name}: reading {files.Length:#,0} files");
            // A large file is told as it is read, and given up there when the book is: one of 2.6 GB took 80 seconds
            // without a word, was given up for it, and went on to its end all the same.
            Action<long, long>? Along(string file) => told == null ? null : (at, of) =>
                told(Volatile.Read(ref done), files.Length, $"{t.Name}: reading {Path.GetFileName(file)} ({at / 1048576.0:#,0} of {of / 1048576.0:#,0} MB; {Volatile.Read(ref done):#,0} of {files.Length:#,0} files read)");
            // The largest first, each taken as a reader is free: taken in the order of their names, a file of 2.6 GB among
            // 609 was begun late and read alone for 35 seconds after the rest were done.
            var order = Enumerable.Range(0, files.Length).OrderByDescending(i => listed.GetValueOrDefault(files[i])?.Length ?? 0).ToArray();
            try
            {
                Parallel.ForEach(Partitioner.Create(order, EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2), CancellationToken = _stop }, i =>
                {
                    try { trees[i] = Read(files[i], Along(files[i])); OfJson(t, files[i], files); }
                    catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { unread[i] = e; }
                    int now = Interlocked.Increment(ref done);
                    told?.Invoke(now, files.Length, $"{t.Name}: read {now:#,0} of {files.Length:#,0} files ({Path.GetFileName(files[i])})");
                });
            }
            catch (AggregateException e) when (e.InnerExceptions.All(x => x is OperationCanceledException)) { }
            _stop.ThrowIfCancellationRequested();
        }
        // (What could not be read is said in the order of the files.)
        // A text that holds no rows of JSON (a log written as text, with no `pattern`): once for the table, with how it is
        // read, not once for each of its files (13 of them came out, with the SR205 they made, DESIGN.md §11.102).
        var text = Enumerable.Range(0, files.Length).Where(i => unread[i] is InvalidDataException && t.Decl.Pattern == null
            && Path.GetExtension(files[i]).Equals(".log", StringComparison.OrdinalIgnoreCase)).ToList();
        if (text.Count > 0)
            Error("SR223", $"{(text.Count == 1 ? Path.GetFileName(files[text[0]]) : $"{text.Count} of the files ({Path.GetFileName(files[text[0]])}, …)")} {(text.Count == 1 ? "is" : "are")} a log written as text, not rows of JSON: "
                + (t.PartAlias != null || t.Decl.Parts.Count > 0
                    ? $"read {(text.Count == 1 ? "it" : "them")} in a table of {(text.Count == 1 ? "its" : "their")} own with `pattern` under it (soro_inspectFile gives one), and name that table among the sources: from {t.Name}, …"
                    : "write `pattern` under the table, its named groups the columns (soro_inspectFile gives one)"), t.Decl.At, t.Name);
        // A file that may not be opened (one only an administrator reads, one a program holds for itself): said at the
        // table, with what to do, and the rest of its files are read. (It ended the book with the words of the exception,
        // "Access to the path '…' is denied.", and no line to look at. Soro-Lab r143, DESIGN.md §11.530.)
        var closed = new int[files.Length].Select((_, i) => unread[i] is IOException or UnauthorizedAccessException ? Unopened(files[i]) : null).ToArray();
        foreach (var why in closed.OfType<string>().Distinct())
        {
            var those = Enumerable.Range(0, files.Length).Where(i => closed[i] == why).Select(i => Path.GetFileName(Packed.Shown(files[i]))).ToList();
            bool one = those.Count == 1;
            Error("SR223", $"{(one ? those[0] : $"{those.Count:#,0} of the files ({those[0]}, …)")} could not be opened ({why}): none of {(one ? "its" : "their")} rows are in '{t.Name}'. "
                + (why == Denied ? $"To read {(one ? "it" : "them")}, run as one who may (an administrator), or copy {(one ? "it" : "them")} out; to" : "To")
                + $" go on without {(one ? "it" : "them")}, "
                + (parts.Any(p => p.Contains('*') || p.Contains('?')) ? $"`except {string.Join(", ", those.Take(6).Select(Lexer.Literal))}{(those.Count > 6 ? ", …" : "")}` after the files of `from`" : $"leave {(one ? "it" : "them")} out of `from`")
                + $", and say in the page that {(one ? "it was" : "they were")} not read; how many such files there are, a table of them with `each file` under it says, which opens none", t.Decl.At, t.Name);
        }
        // (The same said of several files, once: `each` of a column none of 428 has. DESIGN.md §11.240.)
        var said = new HashSet<string>();
        for (int i = 0; i < unread.Length; i++)
            if (closed[i] != null) { }
            else if (unread[i] is InvalidDataException && !text.Contains(i)) { if (said.Add(unread[i]!.Message)) Error("SR223", unread[i]!.Message, t.Decl.At, t.Name); }
            else if (unread[i] is { } e && e is not InvalidDataException) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e);
            // (A file read as one line, its header alone, may be one whose lines end in CR alone: said, not read so without a
            // word. Only such a file is looked at again.)
            else if (trees[i] is { RecordCount: <= 1 } && CsvFile.EndsLinesWithCrAlone(files[i])) Error("SR223", CsvFile.CrAlone(files[i]), t.Decl.At, t.Name);
        // A file whose name is not written as `filename` says: the columns of its name are empty on its rows, which is said
        // (once, with how many and the first), not left to be found as empty cells. DESIGN.md §11.336.
        if (t.Decl.FileName is { } nameSays && files.Length > 0)
        {
            var whole = new System.Text.RegularExpressions.Regex(PatternRows.FileNamed(nameSays)[0].Pattern, System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
            var apart = files.Select(f => Path.GetFileName(Packed.Shown(f))).Where(n => !whole.IsMatch(n)).ToList();
            if (apart.Count > 0)
                Say(new Diagnostic("SR296", Severity.Warning, $"{(apart.Count == 1 ? $"the name of {apart[0]} is" : $"the names of {apart.Count:#,0} of its {files.Length:#,0} files ({apart[0]}, …) are")} not written as `filename \"{nameSays}\"` says: the columns of the name are empty on {(apart.Count == 1 ? "its" : "their")} rows", 0, t.Name, null), t.Decl.FileNameAt ?? t.Decl.At);
        }

        // The rows: those of the version before, when the table says the same of them and its files are the same trees.
        var green = new Green([.. t.Decl.Shape, .. files, .. trees]);
        // (What it read, as it was, is part of what they come to: taken, they are of what the version before read.)
        t.Rows = Kept(new RowsKey(t.Key!), green) ?? Make(new RowsKey(t.Key!), green, () => FileRowsOf(t, files, trees, new ReadFiles(
            // (One that could not be opened, as of no length it can have: it is tried again whenever the book is asked for,
            // for who may open it, and who holds it, changes with nothing written to it.)
            [.. files.Select((f, i) => (File: f, Info: Listed(f), Closed: closed[i] != null)).Where(f => f.Info.Exists).Select(f => (f.File, f.Closed ? -1 : f.Info.Length, f.Info.LastWriteTimeUtc))], listings)));
        var rows = (FileRows)t.Rows.Made!;
        if (rows.Header == null) return;
        t.RowCount = rows.Count;
        t.Segments = rows.Segments;
        t.RecordOf = rows.RecordOf;
        // `col 長さ from "長さ(cm)"`: the file's column by the name the book gives it (DESIGN.md §11.185).
        var named = t.Decl.Cols.Where(c => c.Written != null).ToList();
        foreach (var c in named)
        {
            if (!rows.Header.Contains(c.Written!))
                Error("SR205", $"'{t.Name}' reads no column written \"{c.Written}\" in its file (its first line names: {string.Join(", ", rows.Header.Select(h => $"\"{h}\""))})", c.At, t.Name, c.Name);
            else if (rows.Header.Contains(c.Name) && c.Name != c.Written && !named.Any(o => o.Written == c.Name))
                Error("SR223", $"'{c.Name}' is a column of the file already: \"{c.Written}\" needs another name", c.At, t.Name, c.Name);
        }
        bool events = t.Files.Count > 0 && t.Files.All(f => Evtx.Is(Packed.Shown(f)));
        for (int k = 0; k < rows.Header.Length; k++)
        {
            string name = named.FirstOrDefault(c => c.Written == rows.Header[k])?.Name ?? rows.Header[k];
            if (t.Columns.Any(c => c.Name == name)) name = rows.Header[k];
            t.Columns.Add(new Column(name, ColumnKind.Data) { Raw = new FieldColumn(t, k), Codes = events && Evtx.IsCode(rows.Header[k]) });
            // A column of a large file that the book does not speak of is left aside: not read whole, not checked
            // cell by cell, and what kind of value it holds is told by its first rows. (A name that is part of
            // another word in the book counts as spoken of: too many columns read is slow, too few would be wrong.)
            // (One a question named is spoken of as well: see Wider. And the books this one uses speak for it: `use
            // "reading.soro"`, where the table and its `format` are, left a log's `{time:datetime}` aside as text in a
            // case's book that named no column of it, and every time it read was none. Random edits, number 697;
            // DESIGN.md §11.367.)
            if (t.Outlined && !Spoken(rows.Header[k]) && _spoken?.Contains(rows.Header[k]) != true) t.Aside.Add(k);
        }
    }

    // Why a file cannot be opened to be read, as one that reads it opens it; null: it can (what went wrong reading it is
    // something else, and is thrown as it is).
    internal static string? Unopened(string file)
    {
        try { using var opened = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1); return null; }
        catch (UnauthorizedAccessException) { return Denied; }
        catch (IOException e) { return e is FileNotFoundException or DirectoryNotFoundException ? "gone" : "in use, or not to be opened"; }
    }
    internal const string Denied = "access denied";

    // Whether the book, or a book it uses, says the name (be it part of another word).
    bool Spoken(string name) =>
        Text.Contains(name, StringComparison.Ordinal) || _tree.Used.Values.Any(u => u.Text.Contains(name, StringComparison.Ordinal));

    // A table whose files are none: of no rows, with the columns its own lines name, which is all that is known of them
    // without a file: those a `format` or a `pattern` reads (and `rest`), those of `names`, and each column written
    // without a formula (`col timeStamp : datetime`, `col 長さ from "長さ(cm)"`: a column of the file by what the book
    // says of it). What reads them is of no rows, and is no mistake; a name none of these lines says is unknown, as of
    // any table. (It had no column at all, and every formula that read one was an error of its own: `内容` of a table
    // with a `format` that names it was "unknown name". DESIGN.md §11.283.)
    // The files a pattern found, without those the table leaves out: `except "cef_log*"`, by their names or patterns (as
    // they are known: in the archive), and `except cef`, the files another table of the book reads, whatever they come
    // to be: found as that table finds them, its own `except` and all. `asking`: the tables on the way here (two that
    // leave each other out leave nothing out of the second). What is wrong, a name that is no table that reads files,
    // is thrown, the name first in quotes. DESIGN.md §11.149, §11.296.
    string[] LeftAfter(TableDecl d, string folder, string[] of, HashSet<string> asking)
    {
        var names = d.Except.Where(e => !e.StartsWith(TableDecl.ExceptTable, StringComparison.Ordinal)).ToList();
        if (names.Count > 0)
        {
            var left = names.Select(e => new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(e.Replace('\\', '/')).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToList();
            of = [.. of.Where(f => Packed.Shown(f) is var shown && !left.Any(rx => rx.IsMatch(Path.GetFileName(shown)) || rx.IsMatch(Path.GetRelativePath(folder, shown).Replace('\\', '/'))))];
        }
        foreach (var table in d.Except.Where(e => e.StartsWith(TableDecl.ExceptTable, StringComparison.Ordinal)).Select(e => e[TableDecl.ExceptTable.Length..]))
        {
            var other = Decl.Tables.FirstOrDefault(x => x.Name == table);
            if (other?.SourceFile is not { } theirs || theirs.StartsWith('\u0001'))
                throw new InvalidDataException($"'{table}' after `except` is {(other == null ? "no table of the book" : "a table that reads no files")}: a name alone there is a table that reads files, whose files are left out (tables: {string.Join(", ", Decl.Tables.Where(x => x.SourceFile is { } f && !f.StartsWith('\u0001') && x.Name != d.Name).Select(x => x.Name))}); a file is named in quotes, except \"{table}.log\"");
            if (!asking.Add(table)) continue;
            var read = new HashSet<string>(PathComparer);
            string pattern = Expanded(theirs);
            foreach (var part in File.Exists(Path.GetFullPath(Path.Combine(FilesDir, pattern))) ? [pattern] : pattern.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray())
            {
                var full = Path.GetFullPath(Path.Combine(FilesDir, part));
                if (!ReadAsPattern(full)) { read.Add(full); continue; }
                var within = FolderOf(full)!;
                lock (_listedFolders) _listedFolders.Add(within);
                string[] found = [.. FoundBy(other, full, within).Select(f => f.FullName)];
                read.UnionWith(other.Except.Count > 0 ? LeftAfter(other, within, found, asking) : found);
            }
            asking.Remove(table);
            of = [.. of.Where(f => !read.Contains(f))];
        }
        return of;
    }

    // The files a pattern of a table finds: those it reads, or, `each file`, the files themselves (kept apart).
    FileInfo[] FoundBy(TableDecl d, string full, string folder) =>
        _sources.Found(d.EachFile ? full + "\u0001file" : full, folder, () => GlobFiles(full, d.EachFile));

    void WithoutFiles(TableData t)
    {
        var names = new List<string>();
        void Named(string name) { if (!names.Contains(name)) names.Add(name); }
        if (t.Decl.EachFile) foreach (var name in FilesEach.Columns) Named(name);
        else if (t.Decl.ColumnNames != null) foreach (var name in t.Decl.ColumnNames) Named(name);
        else if (t.Decl.Pattern is { } pattern)
        {
            foreach (var name in PatternRows.Names(pattern)) Named(name);
            if (t.Decl.Rest is { } rest) Named(rest);
        }
        foreach (var c in t.Decl.Cols) if (c.Formula == null) Named(c.Name);
        for (int k = 0; k < names.Count; k++)
            if (!t.Columns.Any(c => c.Name == names[k])) t.Columns.Add(new Column(names[k], ColumnKind.Data) { Raw = new FieldColumn(t, k) });
    }

    /// <summary>
    /// The rows of a table that reads files, as they were read from the files' trees: the unit of its rows comes to this.
    /// <see cref="Header"/> null: the files have no columns (an empty file, files of other columns), as was said. The
    /// record of a row is in its chunk (DESIGN.md §11.8: not an array of them all, made again for each version).
    /// </summary>
    internal sealed record FileRows(int Count, List<Segment> Segments, string[]? Header, int[]? RecordOf, ReadFiles Read);

    FileRows FileRowsOf(TableData t, string[] files, CsvTree?[] trees, ReadFiles read)
    {
        var told = Progress.Value;
        bool named0 = t.Decl.ColumnNames != null || t.Decl.ReadsText;
        string[]? header = null;
        int count = 0, apart = 0;
        var segments = new List<Segment>();
        // Where each row is in its file, when a file is read in outline: the rows are the records RowsOf took (not the
        // header, not blank, not too wide), counted in each file from its first record.
        bool outlines = trees.Any(tree => tree != null && _sources.OutlineOf(tree) != null);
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
                if (twice != null) { Error("SR223", $"'{name}' has two columns named '{twice.Key}'", t.Decl.At, t.Name); return new FileRows(0, [], null, null, read); }
                header = head;
            }
            else if (!header.SequenceEqual(head))
            {
                // (Said once, with the way out: files are read by the names of their columns when each column not all of
                // them have is said to be one that may not be there. DESIGN.md §11.515.)
                var unsaid = apart == 0 && !named ? NotInAll(t, head.Union(header), [head, header]) : [];
                apart += unsaid.Count;
                Error("SR221", ColumnsApart(name, head, header) + (unsaid.Count > 0 ? $". A column not all the files have is said so under the table, `col {unsaid[0]}?`{(unsaid.Count > 1 ? $" (and {string.Join(", ", unsaid.Skip(1).Take(7))}{(unsaid.Count > 8 ? ", …" : "")})" : "")}: the files are then read by the names of their columns" : ""), t.Decl.At, t.Name);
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
                segments.Add(new Segment(file, tree, chunk, firstRecord, cells, count, outlined));
                count += cells.Rows.Length;
                if (outlines)
                {
                    for (int r = c == 0 && !named ? 1 : 0; r < chunk.Length; r++)
                        if (!chunk[r].IsBlank && chunk[r].FieldCount <= header.Length) places.Add(firstRecord + r);
                }
                firstRecord += chunk.Length;
            }
        }
        if (header == null) return new FileRows(0, [], null, null, read);
        return new FileRows(count, segments, header, outlines ? [.. places] : null, read);
    }

    // Which of the segments of a table that reads files a row of it is in (it has some).
    internal static int SegmentAt(TableData t, int row)
    {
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
        return at;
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
        var segment = segments[SegmentAt(t, row)];
        var (records, lines) = RowsOf(segment);
        int within = row - segment.FirstRow;
        if (within < 0 || within >= records.Length) return (segment.File, row, 0);
        if (!FirstRows.TryGetValue(t, out var firsts))
        {
            firsts = new Dictionary<string, int>(PathComparer);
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

    // Gives the columns nobody typed their types: by the kinds of text each chunk holds of them.
    void PrepareCsv(TableData t)
    {
        if (t.Segments.Count == 0) return;
        var untyped = t.Columns.Where(c => c.Raw is FieldColumn && c.Type.Kind == TypeKind.Infer).ToList();
        // A column of a large file that the book does not speak of is text: to know more, every row would have to be
        // read. (To calculate with it, the book names it: `col NAME : number`, or uses it in a formula.)
        foreach (var c in untyped.Where(c => t.Aside.Contains(((FieldColumn)c.Raw!).Field))) c.Type = new ColType(TypeKind.Text);
        untyped.RemoveAll(c => t.Aside.Contains(((FieldColumn)c.Raw!).Field));
        // (The columns the book says are times: their zones are looked for as those of the columns it found to be times
        // are. `col timestamp : datetime` over times written with Z stood beside times of +09:00 by its clock, nine hours
        // off, and nothing was said: only a column without a type was looked at.)
        var timed = t.Columns.Where(c => c.Raw is FieldColumn of && c.Type is { Kind: TypeKind.DateTime, Unix: null, Written: null } && !t.Aside.Contains(of.Field)).ToList();
        int[] fields = [.. untyped.Concat(timed).Select(c => ((FieldColumn)c.Raw!).Field)];
        // (The chunks side by side, each knowing its own: 1.46 million rows of 609 logs took 3.2 seconds read one chunk
        // after another.) A file read in outline knows it of all its rows (its chunks are an outline, without text).
        if (fields.Length > 0)
            Parallel.ForEach(t.Segments.Where(s => s.Outlined == null).Select(s => s.Cells).Distinct(ReferenceEqualityComparer.Instance).Cast<ChunkCells>(),
                new ParallelOptions { CancellationToken = _stop }, cells => { foreach (int field in fields) KindsOf(cells, field); });
        // The rows of each file read in outline: its segments are one after another.
        var outlined = new List<(CsvFile File, int From, int To)>();
        foreach (var s in t.Segments)
        {
            if (s.Outlined is not { } file) continue;
            if (outlined.Count > 0 && ReferenceEquals(outlined[^1].File, file)) outlined[^1] = outlined[^1] with { To = s.FirstRow + s.Cells.Rows.Length };
            else outlined.Add((file, s.FirstRow, s.FirstRow + s.Cells.Rows.Length));
        }

        var empty = new List<Column>();
        foreach (var c in untyped)
        {
            int field = ((FieldColumn)c.Raw!).Field, mask = 0;
            foreach (var (file, from, to) in outlined) mask |= KindsOf(t.RecordOf!, from, to, file, field);
            foreach (var s in t.Segments) if (s.Outlined == null) mask |= KindsOf(s.Cells, field);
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
            // A column the `format` reads that no row holds anything in (`[{操作}]? [{x}]?` copied from a log of other lines):
            // the line read not as was meant, or a part no line writes. Said; the last column of a log whose message is in
            // `rest` is empty as it should be. DESIGN.md §11.109.
            if (mask == 0 && t.Decl.Pattern != null && t.RowCount > 0 && !(t.Decl.Rest != null && PatternRows.Names(t.Decl.Pattern) is [.., var last] && last == c.Name))
                empty.Add(c);
            // Times written in more than one zone (+09:00 and Z, or some with one and some without): the zone is left out
            // of a datetime (DESIGN.md §11.101), so they would sort as their clocks say, not as the moments they are.
            if (c.Type.Kind == TypeKind.DateTime) Zoned(c, field);
        }
        foreach (var c in timed)
        {
            int field = ((FieldColumn)c.Raw!).Field;
            foreach (var (file, from, to) in outlined) KindsOf(t.RecordOf!, from, to, file, field);
            Zoned(c, field);
        }
        // The times the names of the files say (`filename "{開始:datetime yyyy-MM-dd_HHmmss}_….log"`) are written by what
        // writes the lines, by the same clock: where the table says its zone and the book another, they are moved as the
        // times of the lines are. (A log of UTC told by the clock of +09:00: each line stood nine hours after the start
        // its own file's name gave, and `時刻 - 開始` was nine hours long without a word. Soro-Lab r123, DESIGN.md §11.425.)
        // (`written`, the clock the files are written by; `zone`, the one they are told by: DESIGN.md §11.490.)
        Column.ZoneMove? Moved() => (t.Decl.WrittenBy, Decl.Zone ?? t.Decl.Zone) is ({ } written, { } told) && (written != told || t.Decl.WrittenByLocal != ZoneIsLocal(t.Decl)) && OffsetOfZone(told) is { } into && OffsetOfZone(written) is { } from
            ? new Column.ZoneMove(into, ZoneIsLocal(t.Decl), from, t.Decl.WrittenByLocal) : null;
        if (t.Decl.FileNameAt is { } nameSaid)
            foreach (var c in t.Columns.Where(c => c.Decl is { Formula: not null } of && ReferenceEquals(of.At, nameSaid)))
                c.Into = Moved();
        // (And a time a column's type says how it is written, `col 時刻 : datetime "yyyy/MM/dd HH:mm:ss"`, with no zone in
        // it: of the table's clock as the times a `format` reads are, and moved as they are. It stayed where it was
        // written, nine hours from the column beside it. Known since §11.425; code review of 2026-12-24, 7.)
        foreach (var c in t.Columns.Where(c => c.Raw is FieldColumn && c.Type is { Kind: TypeKind.DateTime, Written: { How: var how } } && !how.Contains('z')))
            c.Into = Moved();
        void Zoned(Column c, int field)
        {
            {
                var zones = new HashSet<string>();
                foreach (var (file, _, _) in outlined) zones.UnionWith(ZonesOf(file, field));
                foreach (var s in t.Segments) if (s.Outlined == null) zones.UnionWith(ZonesOf(s.Cells, field));
                // (Those written without a zone are of the zone the table says, or the book: `zone +09:00`.)
                // (And those written with another are moved to it, each as its cell is read: every time of the table
                // is then by the one clock, and stands rightly beside the times of every other table of the book. A log
                // in `Z` beside one in `+09:00` was nine hours from it wherever the two tables were held against each
                // other, `after`, `before`, a difference, without a word. DESIGN.md §11.178.)
                // (`written` under a table says what its times written without one are of; the book's `zone`, by which
                // clock every time of the book is told. A table written by another than the book tells by: its times
                // are moved too. No `zone` said: they are told as written, and of the clock `written` says.)
                c.Into = null;
                bool untold = false;
                string? told = Decl.Zone ?? t.Decl.Zone, written = t.Decl.WrittenBy ?? told;
                if (told == null && written != null)
                {
                    // (And times that write a zone among them, with no clock said to tell them by: which of the two
                    // clocks the column is of is not to be guessed. DESIGN.md §11.490.)
                    if (zones.Remove("")) zones.Add(written);
                    if (zones.All(z => OffsetWritten(z) == OffsetOfZone(written))) { zones.Clear(); zones.Add(written); }
                    else untold = true;
                    if (untold)
                        Say(new Diagnostic("SR228", Severity.Error, $"'{c.Name}' holds times that write their zone ({string.Join(", ", zones.Where(z => OffsetWritten(z) != OffsetOfZone(written)).Order())}), and '{t.Name}' says `written {(t.Decl.WrittenByLocal ? "local" : written)}` for those that write none: by which clock they are all told is not said. Say it under `book`: zone {written} (every time of the book is then told by that clock, each moved to it as it is read)", 0, t.Name, c.Name), t.Decl.At);
                }
                if (told != null)
                {
                    bool none = zones.Remove("");
                    bool toldLocal = ZoneIsLocal(t.Decl), writtenLocal = t.Decl.WrittenBy != null ? t.Decl.WrittenByLocal : toldLocal;
                    if (OffsetOfZone(told) is { } into && zones.All(z => OffsetWritten(z) != null))
                    {
                        TimeSpan? unzoned = none && (written != told || writtenLocal != toldLocal) ? OffsetOfZone(written!) : null;
                        if (unzoned != null || zones.Any(z => toldLocal || OffsetWritten(z) != into)) c.Into = new Column.ZoneMove(into, toldLocal, unzoned, writtenLocal);
                        zones.Clear();
                        zones.Add(told);
                    }
                    else if (none) zones.Add(written!);
                }
                c.Zones = [.. zones];
                if (zones.Count > 1 && !untold)
                    Say(new Diagnostic("SR228", Severity.Warning, $"'{c.Name}' holds times written in more than one zone ({string.Join(", ", zones.Order().Select(z => ZoneSaid(z, t.Decl)))}): a time is read as its clock shows it, without its zone, so these do not sort as the moments they are. Say the zone to tell them in, under `book`: zone +09:00 (those written without one are of it, and those written with another are moved to it; a file written by another clock says so under its table, written +00:00)", 0, t.Name, c.Name), t.Decl.At);
            }
        }
        // A log of Windows events of which records could not be read (one copied while it was written ends so): its events
        // are the rows, those not read are not, and so many is said. DESIGN.md §11.324.
        foreach (var file in t.Files)
        {
            if (!Evtx.Is(Packed.Shown(file)) || !File.Exists(file + Evtx.Skipped)) continue;
            string count;
            try { count = File.ReadAllText(file + Evtx.Skipped).Trim(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            Say(new Diagnostic("SR291", Severity.Warning, $"{count} {(count == "1" ? "record" : "records")} of {Path.GetFileName(Packed.Shown(file))} could not be read, and are no rows of '{t.Name}' (a log copied while it was written ends so: saved again by Event Viewer, or by `wevtutil epl`, it is whole)", 0, t.Name), t.Decl.At);
        }
        // A format that reads no line of the file: every line is then a row of its own, whole in the last column, and each
        // column before it is empty on every row. Said once, as what it is, with a line to hold against the format, and
        // the book is not one that can be read (75,242 lines came so, the book was written, and four findings said one
        // column each was empty. DESIGN.md §11.127). Told by the columns before the last: a pattern of one column has none.
        // (Told of the records, not of the columns found empty: a column the book gives a type is not among those.)
        if (ReadsNone(t) is { } unread)
        {
            string line = TextReport.OneLine(unread, 200);
            string whole = PatternRows.Names(t.Decl.Pattern!, t.Decl.Rest)[^1];
            Say(new Diagnostic("SR256", Severity.Error, $"the format (or pattern) of '{t.Name}' reads none of its {t.RowCount:#,0} lines: each stands as a row of its own, whole in '{whole}'. The first: `{line}`. Every line is read the same way, from its start: what is written between the columns is on the line as it is written, a blank where the line has one. soro_inspectFile gives a format that reads the file{(t.Decl.Format is { } format ? PatternRows.LetterAfterAColumn(format) : "")}", 0, t.Name), t.Decl.At);
            return;
        }
        foreach (var c in empty)
            Say(new Diagnostic("SR239", Severity.Info, $"'{c.Name}' is empty on every row of '{t.Name}': the format (or pattern) finds nothing there. A part no line writes (leave it out), or the line read not as meant (look at a line against it)", 0, t.Name, c.Name), t.Decl.At);
    }

    // The zones the times of a field are written in (`+09:00`, `Z`; "" for none), the first few: seen as the kinds are,
    // in the same reading of the rows (a column of times is read whole for its kind: every row is of the one kind), and
    // kept with the file and with the chunk, as the kinds are. (Asked only of a column of times.)
    static readonly ConditionalWeakTable<object, ConcurrentDictionary<int, string[]>> _zones = new();
    static string[] ZonesOf(object fileOrChunk, int field) => _zones.TryGetValue(fileOrChunk, out var of) && of.TryGetValue(field, out var zones) ? zones : [];

    // The zone a time is written in at its end, as `(?:Z|[+-]\d{2}(?::?\d{2})?)$` finds it (after its day and time,
    // past the 10th character): `+09:00`, `+0900`, `+09`, `Z`; empty for none.
    static ReadOnlySpan<char> ZoneOf(ReadOnlySpan<char> text)
    {
        int n = text.Length;
        int at = n >= 6 && IsSign(text[n - 6]) && Digits(text.Slice(n - 5, 2)) && text[n - 3] == ':' && Digits(text[(n - 2)..]) ? n - 6
            : n >= 5 && IsSign(text[n - 5]) && Digits(text[(n - 4)..]) ? n - 5
            : n >= 3 && IsSign(text[n - 3]) && Digits(text[(n - 2)..]) ? n - 3
            : n >= 1 && text[n - 1] == 'Z' ? n - 1
            : n >= 3 && text[^3..] is "UTC" or "GMT" ? n - 3
            : -1;
        return at > 10 ? text[at..] : [];

        static bool IsSign(char c) => c is '+' or '-';
        // (`\d`: any digit, as the regular expression reads one.)
        static bool Digits(ReadOnlySpan<char> part)
        {
            foreach (char c in part) if (!char.IsDigit(c)) return false;
            return true;
        }
    }

    // How far from UTC a zone written at the end of a time is: `Z`, `UTC`, `GMT`, `+09:00`, `+0900`, `+09`. Null: none of those.
    internal static TimeSpan? OffsetWritten(ReadOnlySpan<char> zone)
    {
        if (zone is "Z" or "UTC" or "GMT") return TimeSpan.Zero;
        if (zone.Length < 3 || zone[0] is not ('+' or '-') || !int.TryParse(zone.Slice(1, 2), out int hours)) return null;
        int minutes = 0;
        if (zone.Length > 3 && !int.TryParse(zone[(zone[3] == ':' ? 4 : 3)..], out minutes)) return null;
        var offset = new TimeSpan(hours, minutes, 0);
        return zone[0] == '-' ? -offset : offset;
    }

    // A time read as its clock shows it (`at`, of the text `raw`), told by the clock of the zone the table says: moved
    // by how far the zone it is written with is from that. One written with no zone is of the table's already.
    static DateTime InZone(string raw, DateTime at, Column.ZoneMove into)
    {
        long utc;
        if (OffsetWritten(ZoneOf(raw.AsSpan().Trim())) is { } written) utc = at.Ticks - written.Ticks;
        else if (into.Unzoned is not { } of) return at;
        else if (!into.UnzonedLocal) utc = at.Ticks - of.Ticks;
        else
        {
            // (By this machine's clock: with its summer time as it was then. An hour that clock skipped is told by the offset of now.)
            try { utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(at, DateTimeKind.Unspecified), TimeZoneInfo.Local).Ticks; }
            catch (ArgumentException) { utc = at.Ticks - of.Ticks; }
        }
        if (utc < DateTime.MinValue.Ticks + TimeSpan.TicksPerDay || utc > DateTime.MaxValue.Ticks - TimeSpan.TicksPerDay) return at;
        return into.Local ? DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(new DateTime(utc, DateTimeKind.Utc), TimeZoneInfo.Local), DateTimeKind.Unspecified)
            : new DateTime(utc + into.Offset.Ticks);
    }

    // (Each zone once, the first three: a few strings for a column, not one for each row.)
    static void SeeZone(List<string> seen, ReadOnlySpan<char> text)
    {
        if (seen.Count >= 3) return;
        var zone = ZoneOf(text);
        foreach (var s in seen) if (zone.SequenceEqual(s)) return;
        seen.Add(zone.ToString());
    }

    // Of a large file: the kinds of value a column holds, in every row (the rows from to to, by their records). (Of a
    // column the book speaks of: it is read whole anyway. A column left aside is not asked: it is text, see PrepareCsv.)
    // Kept with the file.
    static int KindsOf(int[] records, int from, int to, CsvFile file, int field) => file.Kinds.GetOrAdd(field, _ =>
    {
        int mask = 0;
        var zones = new List<string>();
        var column = file.Column(field);
        for (int row = from; row < to; row++)
        {
            var text = column[records[row]].Trim();
            if (text.Length == 0) continue;
            var kind = KindOfRaw(text);
            mask |= (int)kind;
            if (kind == RawKind.DateTime) SeeZone(zones, text);
        }
        // (Before the kinds are kept: whoever finds them finds the zones.)
        _zones.GetOrCreateValue(file)[field] = [.. zones];
        return mask;
    });

    // The kinds of text a chunk holds of a field: read until the column is text, whatever the other rows and chunks hold
    // (a text, or two kinds), as the type is all that is asked of them. (A message is text at its first row.)
    static int KindsOf(ChunkCells cells, int field)
    {
        lock (cells.Kinds) if (cells.Kinds.TryGetValue(field, out int known)) return known;
        int mask = 0;
        var zones = new List<string>();
        foreach (var record in cells.Rows)
        {
            var text = record.Field(field).Trim();
            if (text.Length == 0) continue;
            var kind = KindOfRaw(text);
            mask |= (int)kind;
            if ((mask & (int)RawKind.Text) != 0 || (mask & (mask - 1)) != 0) break;
            if (kind == RawKind.DateTime) SeeZone(zones, text);
        }
        _zones.GetOrCreateValue(cells)[field] = [.. zones];
        lock (cells.Kinds) return cells.Kinds[field] = mask;
    }
}
