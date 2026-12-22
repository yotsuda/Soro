using System.Runtime.CompilerServices;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// A CSV file that is edited where it lies: the file on the disk is not held in memory and not
/// changed, and what has been changed is kept beside it. The records are a list of pieces, each
/// either a run of records of the file or records that were written here; an edit takes some
/// records out of the list and puts others in. So a change costs what it changes, whatever the
/// size of the file; taking it back puts the old pieces in again; and saving writes the pieces out
/// in order (the file's own bytes for its runs) to a new file that then takes the old one's place.
///
/// What is done to cells is worked out by <see cref="CsvSheet"/> on a small sheet of the rows it
/// touches, so a paste here does to a file of gigabytes exactly what it does to a small one.
/// </summary>
public sealed partial class CsvStore
{
    /// <summary>A run of the file's records (Added null: Count records from From), or records written here.</summary>
    readonly record struct Piece(int From, int Count, string[]? Added, int Lines);

    /// <summary>
    /// What a change did, to do the opposite: at Start, Inserted records stand where Removed stood.
    /// Columns: for a change that put columns in or took them out, how many there were before it.
    /// </summary>
    sealed record Step(int Start, int Inserted, List<Piece> Removed, int? Columns = null);

    CsvFile _file;
    List<Piece> _pieces = [];
    int[] _recordsBefore = [0], _linesBefore = [0];
    // What can be taken back and made again: each a change as the reader made it, of one step or several.
    readonly Stack<List<Step>> _undo = new(), _redo = new();
    List<Step>? _group;
    int _addedColumns;
    int _savedAt;       // how many steps were done when the file was last the same as this (-1: at no step)

    /// <summary>The file this is about, and is saved to.</summary>
    public string Path { get; private set; }
    public string EncodingName => _file.EncodingName;

    /// <summary>What is known of the file on the disk. (For the tests.)</summary>
    internal CsvFile File_ => _file;

    /// <summary>Whether the last save worked out where the records of the new file are, and did not go over it. (For the tests.)</summary>
    internal bool WorkedOut { get; private set; }

    /// <summary>Whether this is only the start of a large file, shown while the whole of it is still being gone over (see <see cref="OpenHead"/>).</summary>
    public bool Partial => _file.Partial;

    /// <summary>The size of the file on the disk, in bytes.</summary>
    public long Size => _file.Length;

    /// <summary>What stands between two fields of the file.</summary>
    public char Delimiter => _file.Delimiter;

    public int RecordCount => _recordsBefore[^1];
    public int RowCount => Math.Max(RecordCount - 1, 0);
    public int ColumnCount => _columns ?? Math.Max(_file.ColumnCount, _addedColumns);
    int? _columns;      // how many columns there are since columns were put in or taken out (the file tells of before)

    /// <summary>
    /// Another number after every change of what the file holds here: typed, taken back, read again. No two versions of
    /// any grids have the same number: a version said of a grid that was closed is no version of the one opened after it.
    /// </summary>
    public int Version { get; private set; }

    static int s_versions;
    static int NextVersion() => Interlocked.Increment(ref s_versions);

    /// <summary>The version that holds what the file on the disk holds: when it was read, or last saved.</summary>
    public int DiskVersion { get; private set; }

    /// <summary>The whole of it as a tree, in memory, as it now stands (for a book, which calculates over every row).</summary>
    public CsvTree WholeTree()
    {
        var tree = CsvTree.Parse(Text(0, RecordCount), Delimiter);
        _trees.AddOrUpdate(tree, new StrongBox<int>(Version));
        return tree;
    }

    readonly ConditionalWeakTable<CsvTree, StrongBox<int>> _trees = new();

    /// <summary>The version a tree <see cref="WholeTree"/> handed out is of; null for any other tree.</summary>
    public int? VersionOf(CsvTree tree) => _trees.TryGetValue(tree, out var version) ? version.Value : null;

    // ---- following a row from version to version (DESIGN.md §11.45) ----
    //
    // A book reads the file at one version, and asks for a change of it later, when the file may have changed (in its
    // grid, or by a change asked before that the book has not read yet). Its rows are followed to where they are now.

    // How the records moved at each version, in the order it was done: at Start, Removed records went out and Inserted came in.
    readonly List<(int Version, int Start, int Removed, int Inserted)> _moves = [];
    int _followedFrom;              // the oldest version a row is followed from (before it the file was read anew, or the moves are let go)
    const int Followed = 256;       // how many moves are kept, the last ones

    void Moved(int start, int removed, int inserted)
    {
        _moves.Add((Version, start, removed, inserted));
        if (_moves.Count <= Followed * 2) return;
        // (Let go of a version's moves all together: a row read at it is followed from no version before the next.)
        int last = _moves[_moves.Count - Followed - 1].Version, old = 0;
        while (old < _moves.Count && _moves[old].Version <= last) old++;
        _moves.RemoveRange(0, old);
        _followedFrom = last;
    }

    // The records are others from here on: no row of before is followed.
    void Forgot()
    {
        _moves.Clear();
        _followedFrom = Version;
    }

    /// <summary>
    /// A row (from 0, under the header) of the file as it stood at a version, where it is now. A row rewritten where it
    /// stood (a cell typed, a column put in) is the same row; -1 when it is there no more (taken out, or written over by
    /// more or fewer rows), or the version is too old to tell. Version null: the file as it lies on the disk.
    /// </summary>
    public int RowNow(int row, int? version)
    {
        int from = version ?? DiskVersion;
        if (from > Version || from < _followedFrom || row < 0) return -1;
        int record = row + 1;
        foreach (var (at, start, removed, inserted) in _moves)
        {
            if (at <= from || record < start) continue;
            if (record >= start + removed) record += inserted - removed;
            else if (removed != inserted) return -1;
        }
        return record < RecordCount ? record - 1 : -1;
    }

    /// <summary>Said when a row a change is about is not to be found any more.</summary>
    public const string Gone = "The row was changed in the file's grid after the book read it (rows were put in or taken out there): nothing was changed. Do it again once the preview shows the file as it now is.";

    public bool CanUndo => _undo.Count > 0;

    /// <summary>How many changes can be taken back: one more after anything that changed the file.</summary>
    public int Changes => _undo.Count;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Whether this differs from the file on the disk.</summary>
    public bool IsChanged => _undo.Count != _savedAt;

    CsvStore(CsvFile file, string path)
    {
        _file = file;
        Path = path;
        Reset();
    }

    /// <summary>
    /// Opens a file. With <paramref name="backup"/>: as it was when the editor last closed with
    /// changes not saved; the text is the backup's, the file is still <paramref name="path"/>,
    /// and it counts as changed.
    /// </summary>
    public static CsvStore Open(string path, string? backup = null, Action<long>? read = null)
    {
        // What a save that was cut off (the process was killed while it wrote) left beside the file: nobody's any more.
        // (Not one of a process still running: another window may be saving the file right now.)
        PutInPlace.Sweep(path);
        // Rows of JSON: read from the CSV made of them, and only read.
        if (JsonRows.Is(path)) return new CsvStore(CsvFile.Open(JsonRows.Csv(path), progress: read), System.IO.Path.GetFullPath(path)) { ReadOnly = true, OfJson = true };
        if (backup == null)
        {
            var opened = new CsvStore(CsvFile.Open(path, progress: read), System.IO.Path.GetFullPath(path));
            // (Lines ended by CR alone: the file is one line here, and the reader is told why.)
            if (opened.RecordCount <= 1 && CsvFile.EndsLinesWithCrAlone(path)) opened.Notice = CsvFile.CrAlone(null);
            return opened;
        }
        // A backup that holds only what was changed (see SaveChanges): the file is read where it lies, and the changes are put on it.
        if (IsChanges(backup)) return OpenChanges(path, backup);
        // The backup is the editor's to delete when it likes; what is read from must stay, so it is a copy of our own.
        // It is named after this process, so that one left behind (the process was killed) is known to be nobody's.
        var kept = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{KeptPrefix}{Environment.ProcessId}-{Guid.NewGuid():N}.csv");
        File.Copy(backup, kept);
        lock (KeptNow) KeptNow.Add(kept);
        return new CsvStore(CsvFile.Open(kept), System.IO.Path.GetFullPath(path)) { _kept = kept, _savedAt = -1 };
    }

    string? _kept;

    /// <summary>The copy of its own this store reads from, when it was opened with a backup that is the whole file; else null.</summary>
    internal string? CopyReadFrom => _kept;

    /// <summary>Whether the file is only read: rows of JSON (see <see cref="JsonRows"/>). Nothing is typed into it and it is not saved.</summary>
    public bool ReadOnly { get; private init; }

    /// <summary>
    /// Whether the rows are of a file of JSON: what is read is the CSV made of them, whose first line (the keys) is not in
    /// the file. A line of that CSV is one more than the line of the file the row is on (each object on a line of its own).
    /// </summary>
    public bool OfJson { get; private init; }

    const string KeptPrefix = "soro-restored-";
    static readonly HashSet<string> KeptNow = [];

    // The copies this process still reads from are deleted when it ends, however it was not told to close them
    // (the editor's window was closed). A process that is killed cannot: see SweepLeftovers.
    static CsvStore() => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
    {
        string[] mine;
        lock (KeptNow) mine = [.. KeptNow];
        foreach (var file in mine) try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    };

    /// <summary>
    /// Deletes the copies of backups that processes which are no more left in the temp folder (each as large as the
    /// file it was a copy of). Called when a server starts. A copy without a process in its name is of a version
    /// before they were named so: deleted when it is a day old. Answers with how many were deleted.
    /// </summary>
    public static int SweepLeftovers()
    {
        int deleted = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(System.IO.Path.GetTempPath(), KeptPrefix + "*.csv"))
            {
                var parts = System.IO.Path.GetFileNameWithoutExtension(file)[KeptPrefix.Length..].Split('-');
                bool gone;
                if (parts.Length == 2 && int.TryParse(parts[0], out int process))
                {
                    if (process == Environment.ProcessId) continue;
                    try { using var owner = System.Diagnostics.Process.GetProcessById(process); gone = owner.HasExited; }
                    catch (ArgumentException) { gone = true; }
                    catch (InvalidOperationException) { gone = true; }
                }
                // (By when it was made: a copy keeps the time its backup was written.)
                else gone = File.GetCreationTimeUtc(file) < DateTime.UtcNow.AddDays(-1);
                if (!gone) continue;
                try { File.Delete(file); deleted++; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return deleted;
    }

    /// <summary>
    /// The start of a large file, to be shown while the whole of it is still being gone over: the rows that end
    /// within its first <paramref name="bytes"/>. Null when that holds no row (then there is nothing to show yet).
    /// It is read from only: nothing is typed into it, and it is let go when the whole file is there.
    /// </summary>
    public static CsvStore? OpenHead(string path, long bytes = 1 << 22)
    {
        if (JsonRows.Is(path)) return null;      // (rows of JSON are set out whole before any is shown)
        var file = CsvFile.Open(path, head: bytes);
        return file.Partial && file.RecordCount >= 2 ? new CsvStore(file, System.IO.Path.GetFullPath(path)) : null;
    }

    // The copy of a backup is not read from any more.
    void Forget()
    {
        if (_kept == null) return;
        try { File.Delete(_kept); } catch (IOException) { /* it is in the temp folder: swept when a server next starts */ }
        lock (KeptNow) KeptNow.Remove(_kept);
        _kept = null;
    }

    // What the reader has said the file is, when what was found from the file was wrong: kept for every reading of it.
    System.Text.Encoding? _saidEncoding;
    char? _saidDelimiter;

    CsvFile Read(string path) => CsvFile.Open(path, _saidEncoding, _saidDelimiter);

    /// <summary>Whether the reader has said the encoding, and the sign between fields (else they are found from the file).</summary>
    public (bool Encoding, bool Delimiter) Said => (_saidEncoding != null, _saidDelimiter != null);

    /// <summary>
    /// Reads the file again as being in an encoding and with a sign between its fields; null for
    /// either: found from the file. Only for a file without changes: what was typed was typed
    /// into the text as it was read. ArgumentException for an encoding that is not read.
    /// </summary>
    public SheetChange ReadAs(string? encoding, char? delimiter)
    {
        if (IsChanged || _kept != null)
            return SheetChange.Refuse("The file has changes that are not saved. Save it or let them go first: the file is then read again in the other way.");
        var asked = encoding == null ? null : CsvFile.EncodingOf(encoding);
        (_saidEncoding, _saidDelimiter) = (asked, delimiter);
        Revert();
        return new SheetChange(true, "", []);
    }

    /// <summary>Lets go of every change: the file as it is on the disk.</summary>
    public void Revert()
    {
        _file = Read(JsonRows.Data(Path));
        Reset();
        Forget();
    }

    /// <summary>
    /// When the file was changed on the disk by something else and nothing is changed here: the
    /// file as it now is. True when it was read again. (With changes here, they stay, and a save is
    /// refused: see <see cref="Changed"/>.)
    /// </summary>
    public bool Reload()
    {
        if (ReadOnly)
        {
            if (!File.Exists(Path) || JsonRows.IsCurrent(Path, _file.Path)) return false;
            _file = CsvFile.Open(JsonRows.Csv(Path));
            Reset();
            return true;
        }
        if (IsChanged || _kept != null || _file.IsCurrent() || !File.Exists(Path)) return false;
        // A file that has only grown is not gone over again from its start: what was found of it is kept.
        _file = CsvFile.Open(Path, _saidEncoding, _saidDelimiter, _file);
        Reset();
        Forget();
        return true;
    }

    /// <summary>Whether the file on the disk was written by something else after it was read here (see <see cref="Changed"/>).</summary>
    public bool Stale => !ReadOnly && !_file.IsCurrent();

    /// <summary>Whether the file on the disk was written on since, at its end only (a log): what was read is there still.</summary>
    public bool OnlyGrew => Stale && _file.OnlyGrew();

    /// <summary>Done with: nothing of it is kept on the disk.</summary>
    public void Close() => Forget();

    /// <summary>How many lines the header takes (one, unless a name in it runs over lines): the first row is on the line after them.</summary>
    public int HeaderLines => RecordCount > 0 ? LineOf(1) : 0;

    /// <summary>The row written on a line (from 0), or -1 for the header and for a line past the end.</summary>
    public int RowAtLine(int line)
    {
        if (line < 0 || line >= _linesBefore[^1]) return -1;
        int p = Array.BinarySearch(_linesBefore, 0, _pieces.Count, line);
        if (p < 0) p = ~p - 1;
        var piece = _pieces[p];
        int within = line - _linesBefore[p], record = _recordsBefore[p];
        if (piece.Added == null) return record + _file.RowAtLine(_file.LineOf(piece.From) + within) + 1 - piece.From - 1;
        for (int i = 0, at = 0; i < piece.Added.Length; i++)
        {
            at += Math.Max(piece.Added[i].AsSpan().Count('\n'), 1);
            if (within < at) return record + i - 1;
        }
        return -1;
    }

    void Reset()
    {
        Version = NextVersion();
        DiskVersion = Version;
        Forgot();
        _pieces = _file.RecordCount > 0 ? [Run(0, _file.RecordCount)] : [];
        _undo.Clear();
        _redo.Clear();
        _savedAt = 0;
        _addedColumns = 0;
        _columns = null;
        Count();
        if (_view != null) _view = View(_filters);
    }

    Piece Run(int from, int count) => new(from, count, null, _file.LineOf(from + count) - _file.LineOf(from));

    static Piece Written(string[] records)
    {
        int lines = 0;
        foreach (var r in records) lines += Math.Max(r.AsSpan().Count('\n'), 1);
        return new Piece(0, records.Length, records, lines);
    }

    // Runs of the file that follow one another become one again (after a change is taken back), and the sums are made anew.
    void Count(bool join = true)
    {
        for (int i = _pieces.Count - 1; join && i > 0; i--)
        {
            var (a, b) = (_pieces[i - 1], _pieces[i]);
            if (a.Added != null || b.Added != null || a.From + a.Count != b.From) continue;
            _pieces[i - 1] = Run(a.From, a.Count + b.Count);
            _pieces.RemoveAt(i);
        }
        _recordsBefore = new int[_pieces.Count + 1];
        _linesBefore = new int[_pieces.Count + 1];
        for (int i = 0; i < _pieces.Count; i++)
        {
            _recordsBefore[i + 1] = _recordsBefore[i] + _pieces[i].Count;
            _linesBefore[i + 1] = _linesBefore[i] + _pieces[i].Lines;
        }
    }

    // The piece a record is in (for the count of records: one past the last piece).
    int PieceOf(int record)
    {
        int at = Array.BinarySearch(_recordsBefore, 0, _pieces.Count, record);
        return at >= 0 ? at : ~at - 1;
    }

    // Cuts the piece a record is in so that the record starts a piece; answers with that piece's place.
    int CutAt(int record)
    {
        if (record >= RecordCount) return _pieces.Count;
        int p = PieceOf(record), offset = record - _recordsBefore[p];
        if (offset == 0) return p;
        var piece = _pieces[p];
        _pieces[p] = piece.Added == null ? Run(piece.From, offset) : Written(piece.Added[..offset]);
        _pieces.Insert(p + 1, piece.Added == null ? Run(piece.From + offset, piece.Count - offset) : Written(piece.Added[offset..]));
        Count(join: false);     // the cut must stay until the change is made
        return p + 1;
    }

    // The one way the list changes: `remove` records from `start` go out, the pieces come in. Answers with what went out.
    List<Piece> Splice(int start, int remove, List<Piece> insert)
    {
        int first = CutAt(start), last = CutAt(start + remove);
        var removed = _pieces.GetRange(first, last - first);
        _pieces.RemoveRange(first, last - first);
        _pieces.InsertRange(first, insert);
        Count();
        return removed;         // (pieces of their own: joining makes new ones and leaves these as they are)
    }

    // Several changes at once, of records that do not overlap (ascending by start, in the records as they are now): one
    // pass over the pieces, not one for each, which for rows here and there under a filter (a hundred thousand of them)
    // was a hundred thousand passes, each over pieces that grew with every one. Answers with what each took out.
    List<List<Piece>> SpliceAll(IReadOnlyList<(int Start, int Remove, List<Piece> Insert)> cuts)
    {
        var pieces = new List<Piece>(_pieces.Count + cuts.Count * 2);
        var removed = new List<List<Piece>>(cuts.Count);
        int p = 0, at = 0;      // the piece the next record is in, and that record
        void Take(int to, List<Piece> into)
        {
            while (at < to && p < _pieces.Count)
            {
                var piece = _pieces[p];
                int off = at - _recordsBefore[p], n = Math.Min(piece.Count - off, to - at);
                into.Add(off == 0 && n == piece.Count ? piece
                    : piece.Added == null ? Run(piece.From + off, n) : Written(piece.Added[off..(off + n)]));
                at += n;
                if (off + n == piece.Count) p++;
            }
        }
        foreach (var (start, remove, insert) in cuts)
        {
            Take(start, pieces);
            var gone = new List<Piece>();
            Take(start + remove, gone);
            removed.Add(gone);
            pieces.AddRange(insert);
        }
        Take(RecordCount, pieces);
        _pieces = pieces;
        Count();
        return removed;
    }

    // ---- reading ----

    string LineBreak => _file.RecordCount > 0 && _file.Text(0, 1).EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    // The text of some records. A record that has no line break after it gets one unless it is the last of all.
    string Text(int from, int count)
    {
        using var open = _file.Held();
        var sb = new System.Text.StringBuilder();
        int to = Math.Min(from + count, RecordCount);
        // (A file with nothing in it has no piece to start at.)
        if (to <= from) return "";
        for (int p = PieceOf(from); p < _pieces.Count && _recordsBefore[p] < to; p++)
        {
            var piece = _pieces[p];
            int a = Math.Max(from - _recordsBefore[p], 0), b = Math.Min(to - _recordsBefore[p], piece.Count);
            if (piece.Added != null) for (int i = a; i < b; i++) Whole(sb.Append(piece.Added[i]), _recordsBefore[p] + i);
            else Whole(sb.Append(_file.Text(piece.From + a, piece.From + b)), _recordsBefore[p] + b - 1);
        }
        return sb.ToString();

        void Whole(System.Text.StringBuilder text, int record)
        {
            if (record < RecordCount - 1 && (text.Length == 0 || text[^1] != '\n')) text.Append(LineBreak);
        }
    }

    // Whether some records, as the file holds them, have bytes that are no character of its encoding (what was typed or
    // pasted has none). DESIGN.md §11.209.
    bool Broken(int from, int count)
    {
        int to = Math.Min(from + count, RecordCount);
        if (to <= from) return false;
        for (int p = PieceOf(from); p < _pieces.Count && _recordsBefore[p] < to; p++)
        {
            var piece = _pieces[p];
            if (piece.Added != null) continue;
            int a = Math.Max(from - _recordsBefore[p], 0), b = Math.Min(to - _recordsBefore[p], piece.Count);
            if (_file.Broken(piece.From + a, piece.From + b)) return true;
        }
        return false;
    }

    /// <summary>The line (from 0) a record starts on.</summary>
    int LineOf(int record)
    {
        if (record >= RecordCount) return _linesBefore[^1];
        int p = PieceOf(record), offset = record - _recordsBefore[p];
        var piece = _pieces[p];
        if (piece.Added == null) return _linesBefore[p] + _file.LineOf(piece.From + offset) - _file.LineOf(piece.From);
        int line = _linesBefore[p];
        for (int i = 0; i < offset; i++) line += Math.Max(piece.Added[i].AsSpan().Count('\n'), 1);
        return line;
    }

    // The header ending in a line break, and how many lines it takes.
    (string Text, int Lines) Head()
    {
        if (RecordCount == 0) return ("", 1);
        var head = Text(0, 1);
        return (head.EndsWith('\n') ? head : head + "\n", LineOf(1));
    }

    /// <summary>
    /// Some rows (from 0) as a small sheet of their own under the header: its row 0 is row
    /// <paramref name="from"/>. A line of that sheet plus LineShift is the line of the whole.
    /// </summary>
    public (CsvSheet Sheet, int LineShift) Rows(int from, int count)
    {
        using var open = _file.Held();
        from = Math.Clamp(from, 0, RowCount);
        count = Math.Clamp(count, 0, RowCount - from);
        var (head, headLines) = Head();
        var sheet = new CsvSheet(CsvTree.Parse(count > 0 ? head + Text(from + 1, count) : head, _file.Delimiter));
        return (sheet, (count > 0 ? LineOf(from + 1) : headLines) - headLines);
    }

    // ---- changing ----

    // Does something to some rows of the file: on a small sheet of them, whose records then take their place.
    SheetChange Change(int from, int count, Func<CsvSheet, SheetChange> edit)
    {
        from = Math.Clamp(from, 0, RowCount);
        count = Math.Clamp(count, 0, RowCount - from);
        var sheet = Rows(from, count).Sheet;
        var change = edit(sheet);
        if (!change.Ok || change.Edits.Count == 0) return change;

        var after = sheet.Apply(change.Edits);
        var records = after.From(1).Select(r => r.Text).ToArray();
        _addedColumns = Math.Max(_addedColumns, after.MaxFieldCount);

        // Only the records that changed are written anew (as text): the others stay the bytes they are, and a record that
        // changes may not have bytes that are no character (a log may hold a few), which would be lost. The rows came and
        // went: all of them are written anew. 2nd code review, M10; DESIGN.md §11.209.
        string Refused(int row) => $"Row {row + 1} holds bytes that are no character in {EncodingName}: changed, it is written anew, and they would be lost. Nothing was changed.";
        if (records.Length == count)
        {
            var before = sheet.Tree.From(1).Select(r => r.Text).ToArray();
            var runs = new List<(int At, int Count)>();
            for (int i = 0; i < count; i++)
            {
                if (before[i] == records[i]) continue;
                if (runs.Count > 0 && runs[^1].At + runs[^1].Count == i) runs[^1] = (runs[^1].At, runs[^1].Count + 1);
                else runs.Add((i, 1));
            }
            foreach (var (at, n) in runs)
                if (Broken(from + 1 + at, n))
                    for (int i = at; i < at + n; i++)
                        if (Broken(from + 1 + i, 1)) return SheetChange.Refuse(Refused(from + i));
            if (runs.Count == 0) return new SheetChange(true, change.Message, []);
            var cuts = runs.Select(run => (Start: from + 1 + run.At, Remove: run.Count, Insert: new List<Piece> { Written(records[run.At..(run.At + run.Count)]) })).ToList();
            if (_deferred != null) { _deferred.AddRange(cuts); return new SheetChange(true, change.Message, []); }
            // (In one pass; the steps from the end of the file to its start, as they would be made one by one.)
            var removed = SpliceAll(cuts);
            var made = Enumerable.Range(0, cuts.Count).Reverse().Select(i => new Step(cuts[i].Start, cuts[i].Remove, removed[i])).ToList();
            if (_group != null) _group.AddRange(made); else Done(made);
            return new SheetChange(true, change.Message, []);
        }
        // (Rows came or went: the rows before and after them that are the same stay as they are; those between are written.)
        var was = sheet.Tree.From(1).Select(r => r.Text).ToArray();
        int head = 0, tail = 0;
        while (head < count && head < records.Length && was[head] == records[head]) head++;
        while (tail < count - head && tail < records.Length - head && was[count - 1 - tail] == records[records.Length - 1 - tail]) tail++;
        if (Broken(from + 1 + head, count - head - tail))
            for (int i = head; i < count - tail; i++)
                if (Broken(from + 1 + i, 1)) return SheetChange.Refuse(Refused(from + i));
        return Replace(from + head, count - head - tail, records[head..(records.Length - tail)], change.Message);
    }

    // Some rows given in place of others (their count may be another).
    SheetChange Replace(int from, int count, string[] records, string message)
    {
        List<Piece> made = records.Length > 0 ? [Written(records)] : [];
        // (Made with others in one pass, at the end: see Batched.)
        if (_deferred != null) { _deferred.Add((from + 1, count, made)); return new SheetChange(true, message, []); }
        var step = new Step(from + 1, records.Length, Splice(from + 1, count, made));
        if (_group != null) _group.Add(step); else Done([step]);
        // Rows came or went: which rows the filter shows is found again.
        if (records.Length != count && _view != null) _view = View(_filters);
        return new SheetChange(true, message, []);
    }

    void Done(List<Step> steps)
    {
        Version = NextVersion();
        foreach (var step in steps) Moved(step.Start, Records(step.Removed), step.Inserted);
        // A change made after one was taken back starts from here: what was taken back cannot come again.
        if (_savedAt > _undo.Count) _savedAt = -1;
        _redo.Clear();
        _undo.Push(steps);
    }

    List<(int Start, int Remove, List<Piece> Insert)>? _deferred;

    // Changes of rows here and there that do not overlap and keep their counts (a block cleared or a value pasted under a
    // filter), made as one: each worked out from the rows as they are, all made at the end in one pass (SpliceAll), and
    // taken back as one. Refused part way: none is made.
    SheetChange Batched(Func<SheetChange> changes)
    {
        using var open = _file.Held();
        _deferred = [];
        try
        {
            var result = changes();
            if (!result.Ok || _deferred.Count == 0) return result;
            var cuts = _deferred.OrderBy(c => c.Start).ToList();
            var removed = SpliceAll(cuts);
            // (The steps from the end of the file to its start, as they would be made one by one.)
            var steps = new List<Step>(cuts.Count);
            for (int i = cuts.Count - 1; i >= 0; i--) steps.Add(new Step(cuts[i].Start, Records(cuts[i].Insert), removed[i]));
            Done(steps);
            if (_view != null && cuts.Any(c => c.Remove != Records(c.Insert))) _view = View(_filters);
            return result;
        }
        finally { _deferred = null; }
    }

    // Several changes that the reader made as one: taken back as one.
    SheetChange Together(Func<SheetChange> changes)
    {
        using var open = _file.Held();
        _group = [];
        try
        {
            var result = changes();
            if (_group.Count == 0) return result;
            if (result.Ok) { Done(_group); return result; }
            // Refused part way: what was made before the refusal is taken back too, so that nothing is changed, as the
            // refusal says; and what could be made again, and where the file was saved, are as they were.
            var (savedAt, redo) = (_savedAt, _redo.Reverse().ToList());
            Done(_group);
            Back(_undo, _redo);
            _redo.Clear();
            foreach (var steps in redo) _redo.Push(steps);
            _savedAt = savedAt;
            return result;
        }
        finally { _group = null; }
    }

    // The rows shown from `from`, as runs of rows that follow one another in the file.
    IEnumerable<(int Row, int Count)> Runs(int from, int count)
    {
        from = Math.Max(from, 0);
        int to = Math.Min(from + count, ShownCount);
        if (_view == null) { if (to > from) yield return (from, to - from); yield break; }
        for (int i = from; i < to;)
        {
            int start = i;
            while (i + 1 < to && _view[i + 1] == _view[i] + 1) i++;
            i++;
            yield return (_view[start], i - start);
        }
    }

    /// <summary>
    /// Gives one cell a value, as typed. Rows here and below are the rows shown (all of them, without a filter). The row
    /// under the last, while every row is shown in the file's order, is a new row: the cell typed adds it.
    /// </summary>
    public SheetChange SetCell(int row, int column, string value)
    {
        if (Unwritable(value) is { } refused) return refused;
        if (row >= 0 && row < ShownCount) return Change(Actual(row), 1, s => s.SetCell(0, column, value));
        if (row != ShownCount || _view != null) return SheetChange.Refuse("The cell is not in the file any more.");
        if (RecordCount == 0) return SheetChange.Refuse("The file has no header yet: there is nothing to put rows under.");
        // (Written after the last row, which may lack its line break: that row is part of the change, as in Paste.)
        int before = row > 0 ? 1 : 0;
        return Change(row - before, before, s => s.SetCell(before, column, value));
    }

    /// <summary>Pastes a block with its top left cell at a row and a column: see <see cref="CsvSheet.Paste"/>.</summary>
    public SheetChange Paste(int row, int column, string clipboard, int selectedRows = 1, int selectedColumns = 1)
    {
        if (row < 0 || row > ShownCount) return SheetChange.Refuse("The place to paste at is not in the file any more.");
        if (Unwritable(clipboard) is { } refused) return refused;
        var block = GridEditor.ParseClipboard(clipboard);
        bool one = block.Count == 1 && block[0].Length == 1;
        int rows = one ? Math.Max(selectedRows, 1) : block.Count;
        // What a column holds is told by the file's first rows, not by the rows pasted over.
        var types = Rows(0, 500).Sheet.ColumnTypes();

        if (_view == null)
        {
            // Rows added at the end are written after the last row, which may lack its line break: it is part of the change.
            int before = row == RowCount && row > 0 ? 1 : 0;
            return Change(row - before, rows + before, s => s.Paste(before, column, clipboard, selectedRows, selectedColumns, types));
        }
        // With a filter: one value fills the cells shown; a block needs rows that follow one another in the file.
        if (one)
            return Batched(() =>
            {
                var result = new SheetChange(true, "", []);
                foreach (var (at, count) in Runs(row, rows).ToList())
                {
                    result = Change(at, count, s => s.Paste(0, column, clipboard, count, selectedColumns, types));
                    if (!result.Ok) break;
                }
                return result;
            });
        var runs = Runs(row, rows).ToList();
        if (row + rows > ShownCount || runs.Count != 1)
            return SheetChange.Refuse("With the filter on, the rows to paste over are not next to each other in the file. Clear the filter to paste a block here. Nothing was changed.");
        return Change(runs[0].Row, rows, s => s.Paste(0, column, clipboard, selectedRows, selectedColumns, types));
    }

    /// <summary>Empties a block of cells.</summary>
    public SheetChange Clear(int firstRow, int firstColumn, int lastRow, int lastColumn) => Batched(() =>
    {
        firstRow = Math.Max(firstRow, 0);
        foreach (var (at, count) in Runs(firstRow, lastRow - firstRow + 1).ToList())
            Change(at, count, s => s.Clear(0, firstColumn, count - 1, lastColumn));
        return new SheetChange(true, "", []);
    });

    /// <summary>A block of cells as a spreadsheet takes it.</summary>
    public string Copy(int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        using var open = _file.Held();
        var sb = new System.Text.StringBuilder();
        firstRow = Math.Max(firstRow, 0);
        foreach (var (at, count) in Runs(firstRow, lastRow - firstRow + 1))
            sb.Append(Rows(at, count).Sheet.Copy(0, firstColumn, count - 1, lastColumn));
        return sb.ToString();
    }

    static int Records(List<Piece> pieces) => pieces.Sum(p => p.Count);

    /// <summary>Takes the last change back. False when there is none.</summary>
    public bool Undo() => Back(_undo, _redo);

    /// <summary>Makes the change that was last taken back again.</summary>
    public bool Redo() => Back(_redo, _undo);

    bool Back(Stack<List<Step>> from, Stack<List<Step>> to)
    {
        if (!from.TryPop(out var steps)) return false;
        Version = NextVersion();
        if (BackAll(steps) is { } all)
        {
            to.Push(all.Opposite);
            if (all.Resized && _view != null) _view = View(_filters);
            return true;
        }
        var opposite = new List<Step>();
        bool resized = false;
        // The last step first; the opposite steps are kept in the order they were made, to be taken back the same way.
        for (int i = steps.Count - 1; i >= 0; i--)
        {
            var step = steps[i];
            int back = Records(step.Removed);
            resized |= back != step.Inserted;
            int? columns = step.Columns == null ? null : ColumnCount;
            opposite.Add(new Step(step.Start, back, Splice(step.Start, step.Inserted, step.Removed), columns));
            Moved(step.Start, step.Inserted, back);
            if (step.Columns is { } before)
            {
                // The columns are others now: a filter or an order by a column's place would be about another column.
                _columns = before;
                (_filters, _sort, _view) = ([], null, null);
            }
        }
        to.Push(opposite);
        if (resized && _view != null) _view = View(_filters);
        return true;
    }

    // A change of many steps (rows taken out here and there, cells cleared under a filter) taken back in one pass
    // (SpliceAll), when its steps can be: none of columns, and taken back in an order whose starts only go up or only go
    // down. Each step's start holds where the steps taken back before it are back and those after it are not: here, where
    // all of them still are, a step stands further on by what those taken back before it and before it in the file
    // changed. Null: taken back one by one (Back).
    (List<Step> Opposite, bool Resized)? BackAll(List<Step> steps)
    {
        if (steps.Count < 2 || steps.Any(s => s.Columns != null)) return null;
        var order = Enumerable.Range(0, steps.Count).Select(i => steps[steps.Count - 1 - i]).ToList();     // the last step first
        bool up = order[1].Start > order[0].Start;
        for (int i = 1; i < order.Count; i++)
            if (up ? order[i].Start < order[i - 1].Start + Records(order[i - 1].Removed) : order[i].Start + order[i].Inserted > order[i - 1].Start)
                return null;
        var cuts = new List<(int Start, int Remove, List<Piece> Insert)>(order.Count);
        int shift = 0;
        foreach (var step in order)
        {
            cuts.Add((step.Start + (up ? shift : 0), step.Inserted, step.Removed));
            shift += step.Inserted - Records(step.Removed);
        }
        var removed = SpliceAll(up ? cuts : [.. Enumerable.Reverse(cuts)]);
        if (!up) removed.Reverse();
        var opposite = new List<Step>(order.Count);
        bool resized = false;
        for (int i = 0; i < order.Count; i++)
        {
            var step = order[i];
            int back = Records(step.Removed);
            resized |= back != step.Inserted;
            opposite.Add(new Step(step.Start, back, removed[i]));
            Moved(step.Start, step.Inserted, back);
        }
        return (opposite, resized);
    }


    // ---- saving ----

    /// <summary>
    /// Writes the file as it now stands: to a new file beside it, which then takes its place (or
    /// to <paramref name="path"/>, which becomes the file this is about). The file's own records
    /// are copied as bytes; what was written here is written in the file's encoding. What was done
    /// can still be taken back after a save.
    /// </summary>
    /// <para><paramref name="progress"/> is told, now and then, how many bytes of the work are done and how many there are (the file is written, then gone over again where it now lies).</para>
    /// <para><paramref name="overOthers"/>: the reader said to write over what another program wrote on at the end of the
    /// file meanwhile (a log): what it wrote is lost. Of a file written over otherwise, nothing can be saved over it.</para>
    public void Save(string? path = null, Action<long, long>? progress = null, bool overOthers = false)
    {
        if (!(overOthers && path == null && OnlyGrew)) StillThere(System.IO.Path.GetFullPath(path ?? Path));
        // What can be taken back and made again outlasts the file it was made on only as text, read from it now: the
        // nearest changes, as many as come to so much of the file; those before them cannot be taken back after the save.
        // (All of them, after every row of a large file was taken out, were more text than memory holds, and the file
        // could not be saved.)
        var undo = Outlasting(_undo, out int undoLost);
        var redo = Outlasting(_redo, out int redoLost);
        SaveNote = undoLost + redoLost == 0 ? null
            : $"Saved. {undoLost + redoLost} change(s) before the last ones cannot be taken back or made again any more: what they would put back is more of the file than is kept ({KeepAtMost >> 20} MB).";
        var target = System.IO.Path.GetFullPath(path ?? Path);
        long size = 0;
        long about = _file.Length;       // the file as it was: about as much is written
        // What was written here is little, as a rule: then where the records of the new file are is worked out from where
        // they were, and the file is not gone over again (for a large file that is half the time of a save, and on a slow
        // disk more). The records written here are written to a small file of their own as well, to be gone over alone.
        long typed = 0;
        foreach (var piece in _pieces) if (piece.Added != null) foreach (var record in piece.Added) typed += record.Length;
        string? aside = _file.RecordCount > 0 && typed <= 16 << 20
            ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{KeptPrefix}{Environment.ProcessId}-{Guid.NewGuid():N}.csv") : null;
        var shape = _pieces.Select(p => (p.Added != null, p.From, p.Count)).ToList();
        CsvFile? known = null;
        try
        {
            if (aside != null) lock (KeptNow) KeptNow.Add(aside);
            int lineBreak = Write(target, progress == null ? null : written => progress(size = written, aside == null ? Math.Max(about, written) * 2 : Math.Max(about, written)), aside);
            if (aside != null) known = CsvFile.Saved(target, _file, CsvFile.Open(aside, _file.Encoding, _file.Delimiter), shape, lineBreak);
        }
        finally
        {
            if (aside != null)
            {
                try { File.Delete(aside); } catch (IOException) { /* swept when a server next starts */ }
                lock (KeptNow) KeptNow.Remove(aside);
            }
        }
        Path = target;

        // The new file is the file now, and all of it one run. (Gone over, when it could not be worked out.)
        WorkedOut = known != null;
        bool empties = _file.KnowsEmpty();
        _file = known ?? CsvFile.Open(target, _saidEncoding, _saidDelimiter, progress: progress == null ? null : read => progress(size + read, size * 2));
        _pieces = _file.RecordCount > 0 ? [Run(0, _file.RecordCount)] : [];
        Count();
        _undo.Clear();
        _redo.Clear();
        foreach (var step in undo) _undo.Push(step);
        foreach (var step in redo) _redo.Push(step);
        _savedAt = _undo.Count;
        DiskVersion = Version;
        // The file tells how many columns there are again.
        (_columns, _addedColumns) = (null, 0);
        Forget();
        if (empties) _file.FindEmpty();
    }

    // ---- what was changed, alone ----
    //
    // An editor keeps what is not saved somewhere of its own, a moment after every change, so that it is there again
    // after a crash. Written whole, that is the whole file once more for every cell typed: seconds, and gigabytes, for a
    // large file. So for a large file only what was changed is written: which runs of the file's records stand in what
    // order, and the records that were written here. It is put back onto the file as it lies; when the file is another
    // by then (written by something else meanwhile), it cannot be, and that is said.

    static ReadOnlySpan<byte> ChangesMark => "SORO-CHANGES-1\n"u8;

    static bool IsChanges(string path)
    {
        Span<byte> start = stackalloc byte[ChangesMark.Length];
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && start.SequenceEqual(ChangesMark);
    }

    /// <summary>Said once to the reader when the file was opened, if there is something to say (changes that could not be put back).</summary>
    public string? Notice { get; private set; }

    /// <summary>Writes what was changed here, and not the file: a backup that takes no longer than what was typed (see <see cref="Open"/>).</summary>
    public void SaveChanges(string path)
    {
        var target = System.IO.Path.GetFullPath(path);
        var temp = PutInPlace.Beside(target);
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8))
            {
                w.Write(ChangesMark);
                // The file the changes are of: put back only onto that very file.
                w.Write(_file.Length);
                w.Write(_file.Written.Ticks);
                w.Write(_file.RecordCount);
                w.Write(_columns ?? -1);
                w.Write(_addedColumns);
                w.Write(_pieces.Count);
                foreach (var piece in _pieces)
                {
                    w.Write(piece.Added != null);
                    if (piece.Added == null) { w.Write(piece.From); w.Write(piece.Count); continue; }
                    w.Write(piece.Added.Length);
                    foreach (var record in piece.Added) w.Write(record);
                }
                w.Flush();
                stream.Flush(true);
            }
            PutInPlace.Of(temp, target);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    static CsvStore OpenChanges(string path, string backup)
    {
        var store = new CsvStore(CsvFile.Open(path), System.IO.Path.GetFullPath(path));
        var file = store._file;
        try
        {
            using var stream = new FileStream(backup, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
            using var r = new BinaryReader(stream, System.Text.Encoding.UTF8);
            r.ReadBytes(ChangesMark.Length);
            long length = r.ReadInt64(), written = r.ReadInt64();
            int records = r.ReadInt32(), columns = r.ReadInt32(), addedColumns = r.ReadInt32(), count = r.ReadInt32();
            if (length != file.Length || written != file.Written.Ticks || records != file.RecordCount) throw new InvalidDataException();
            // (A backup cut off or written over by something else says counts that are none: it is not read past them.)
            long left = stream.Length - stream.Position;
            if (count < 0 || count > left) throw new InvalidDataException();
            var pieces = new List<Piece>(count);
            for (int i = 0; i < count; i++)
            {
                if (r.ReadBoolean())
                {
                    int many = r.ReadInt32();
                    if (many < 0 || many > stream.Length - stream.Position) throw new InvalidDataException();
                    var added = new string[many];
                    for (int k = 0; k < added.Length; k++) added[k] = r.ReadString();
                    pieces.Add(Written(added));
                }
                else
                {
                    int from = r.ReadInt32(), run = r.ReadInt32();
                    // (Not `from + run >`: of a broken backup, the two added past the largest int and came out small.)
                    if (from < 0 || run < 0 || run > file.RecordCount - from) throw new InvalidDataException();
                    pieces.Add(store.Run(from, run));
                }
            }
            store._pieces = pieces;
            (store._columns, store._addedColumns) = (columns < 0 ? null : columns, addedColumns);
            store.Count(join: false);
            // What it holds is not what the file holds: it counts as changed, with nothing to take back.
            store._savedAt = -1;
            store.Version = NextVersion();
            store.Forgot();         // (and the disk's version is one no row is followed from: it holds other rows)
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or FormatException or OverflowException or ArgumentOutOfRangeException or System.Text.DecoderFallbackException)
        {
            store.Notice = "The file was written by something else after it was last open here with changes that were not saved: those changes could not be put back onto it. If it was this editor that was saving it, the file holds them; if not, they are lost. The file is shown as it now is.";
        }
        return store;
    }

    /// <summary>Writes the file as it now stands somewhere else (a backup, a copy) and stays what it is.</summary>
    public void SaveCopy(string path)
    {
        var target = System.IO.Path.GetFullPath(path);
        if (string.Equals(target, _file.Path, Workbook.PathComparison)) throw new IOException("A copy cannot be written over the file that is being read.");
        StillThere(target);
        Write(target);
    }

    /// <summary>Said when the file was written by something else after it was read here, and so it is not saved.</summary>
    public const string Changed = "The file was changed on the disk by another program after it was opened here: nothing was written, as what is written would be pieces of the two. Revert it to see what the other wrote (copy the rows you changed first, to paste them again); if the other only wrote on at its end, it can be saved under another name.";

    /// <summary>
    /// The rows written here (typed, pasted, changed), in the order of the file, as CSV text: what is left of the changes
    /// when the file was written over by another and they cannot be saved (see Changed), to be pasted again into the file
    /// as it now is. Null when there are none, or more than <paramref name="most"/> characters. DESIGN.md §11.211.
    /// </summary>
    public string? Typed(int most)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var piece in _pieces)
            if (piece.Added != null)
                foreach (var record in piece.Added)
                {
                    sb.Append(record);
                    // (The file is another now: its line breaks are not read from it.)
                    if (!record.EndsWith('\n')) sb.Append('\n');
                    if (sb.Length > most) return null;
                }
        return sb.Length == 0 ? null : sb.ToString();
    }

    // The records nobody changed are copied from the file where they were when it was read: written over meanwhile by
    // something else, it no longer holds them there, and what would be written is pieces of the two. Written on only at
    // its end (a log), they are still there; but saved over itself, what was written on would be lost.
    void StillThere(string target)
    {
        if (!_file.IsCurrent() && (string.Equals(target, Path, Workbook.PathComparison) || !_file.OnlyGrew()))
            throw new IOException(Changed);
    }

    // Answers with how many bytes a line break takes in the file. side: a file the records written here are written to as well, as they are written.
    int Write(string target, Action<long>? written = null, string? aside = null)
    {
        // (Written beside the target and deleted below whatever happens; one left by a process that was killed while it
        // saved is swept by the next save of the file, or when the file is next opened.)
        var temp = PutInPlace.Beside(target);
        var encoding = _file.Encoding;
        var lineBreak = encoding.GetBytes(LineBreak);
        try
        {
            // (Let go before the new file takes its place, below.)
            using (_file.Held())
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
            using (var apart = aside == null ? null : new FileStream(aside, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            {
                PutInPlace.Alike(temp, target);
                Stream output = written == null ? file : new Counted(file, written);
                _file.CopyTo(output, 0, 0, mark: true);
                for (int p = 0; p < _pieces.Count; p++)
                {
                    var piece = _pieces[p];
                    bool last = p == _pieces.Count - 1;
                    if (piece.Added == null)
                    {
                        _file.CopyTo(output, piece.From, piece.From + piece.Count);
                        // The file's last record, when it has no line break and is not the last any more, gets one.
                        if (!last && _file.EndsOpen && piece.From + piece.Count == _file.RecordCount) output.Write(lineBreak);
                    }
                    else
                    {
                        for (int i = 0; i < piece.Added.Length; i++)
                        {
                            var bytes = encoding.GetBytes(piece.Added[i]);
                            bool broken = !(last && i == piece.Added.Length - 1) && !piece.Added[i].EndsWith('\n');
                            output.Write(bytes);
                            if (broken) output.Write(lineBreak);
                            apart?.Write(bytes);
                            if (broken) apart?.Write(lineBreak);
                        }
                    }
                }
                output.Flush();
                file.Flush(true);
            }
            PutInPlace.Of(temp, target);
            return lineBreak.Length;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    // What is written through it is counted, and told every few megabytes: how far a save has come.
    sealed class Counted(Stream inner, Action<long> written) : Stream
    {
        long _count, _told;

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            inner.Write(buffer);
            _count += buffer.Length;
            if (_count - _told < 8 << 20) return;
            _told = _count;
            written(_count);
        }

        public override void Flush() { inner.Flush(); written(_count); }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _count;
        public override long Position { get => _count; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>Said after a save when changes before the last ones could not be kept to be taken back (see Save); else null.</summary>
    public string? SaveNote { get; private set; }

    /// <summary>How much of the file (bytes) is kept, at a save, for the changes before it to be taken back. (Settable: the tests.)</summary>
    internal long KeepAtMost { get; set; } = 64L << 20;

    // The changes of a stack, oldest first, kept to outlast the file (Kept), the nearest first as long as what they put
    // back comes to no more than KeepAtMost bytes of the file; and how many are let go.
    List<List<Step>> Outlasting(Stack<List<Step>> stack, out int lost)
    {
        using var open = _file.Held();
        var kept = new List<List<Step>>();
        long bytes = 0;
        lost = 0;
        foreach (var steps in stack)       // (the nearest first)
        {
            foreach (var step in steps)
                foreach (var p in step.Removed)
                    if (p.Added == null) bytes += _file.RecordBytes(p.From, p.Count);
            if (bytes > KeepAtMost) { lost = stack.Count - kept.Count; break; }
            kept.Add([.. steps.Select(Kept)]);
        }
        kept.Reverse();
        return kept;
    }

    // A step as it must be to outlast the file it was made on: the records it would put back are read from that file
    // now, while it is there to read: each run at once, not a record at a time.
    Step Kept(Step step) => step with { Removed = [.. step.Removed.Select(Kept)] };

    Piece Kept(Piece p)
    {
        if (p.Added != null || p.Count == 0) return p;
        var records = CsvTree.Parse(_file.Text(p.From, p.From + p.Count), Delimiter).From(0).Select(r => r.Text).ToArray();
        // (Parsed as the file was gone over, they are as many; should they not be, read one by one as before.)
        return Written(records.Length == p.Count ? records : [.. Enumerable.Range(p.From, p.Count).Select(r => _file.Text(r, r + 1))]);
    }
}
