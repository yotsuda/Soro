using System.Buffers;
using System.Text;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// A CSV file read where it lies, for a file too large to hold: the editor does not hand a file
/// over 50 MB to an extension, and a tree of every record of a file of gigabytes would not fit.
/// Opening it goes over the file once and keeps, for each record, where it starts (8 bytes) and
/// the line it is on (4 bytes); the rows that are asked for are then read from the disk. It is for
/// reading: nothing here changes the file.
///
/// The records are found by the rules of <see cref="CsvTree"/> (a quote opens a quoted field only
/// at the start of a field), on the bytes: in UTF-8 and in Shift_JIS a comma, a quote and a line
/// break are never part of another character, and UTF-16 is gone over two bytes at a time.
/// </summary>
public sealed partial class CsvFile
{
    readonly List<long> _starts = [];    // where each record starts, and after the last, where the records end
    readonly List<int> _lines = [];      // the line (from 0) each record starts on; empty when _plain
    // Every record is one line (no cell has a line break in it), as in nearly every file: then a record's line is its
    // place, and the lines are not kept (4 bytes a row).
    bool _plain;

    // When the file has been gone over: what was noted of it is kept in no more room than it takes.
    void Pack()
    {
        int records = _starts.Count - 1;
        if (records > 0 && _lines.Count == records && _lines[^1] == records - 1)
        {
            _plain = true;
            _lines.Clear();
        }
        _lines.TrimExcess();
        _starts.TrimExcess();
        _fields.TrimExcess();
    }
    readonly List<byte> _fields = [];    // how many fields each record has (255: see _manyFields; 0: a blank line)
    readonly Dictionary<int, int> _manyFields = [];
    readonly long _length;

    /// <summary>The size of the file, in bytes.</summary>
    internal long Length => _length;
    /// <summary>When the file was last written, as it was when it was gone over.</summary>
    internal DateTime Written => _written;
    readonly DateTime _written;
    int _lineEnd;                        // the line after the last line with a record on it
    string? _head;
    Encoding _encoding = Encoding.UTF8;

    /// <summary>What stands between two fields: a comma, a tab, a semicolon or a bar.</summary>
    public char Delimiter { get; private set; } = ',';

    /// <summary>
    /// What stands between the fields of a text, by its first lines: of comma, tab, semicolon and
    /// bar, the one that is on the most lines the same number of times (and at least once), not
    /// counting what is in quotes. A tab is preferred for a file named .tsv or .tab; a comma when
    /// nothing tells.
    /// </summary>
    public static char DelimiterOf(string sample, string extension = "")
    {
        char[] candidates = [',', '\t', ';', '|'];
        var perLine = new List<int[]>();
        var counts = new int[candidates.Length];
        bool quoted = false, any = false;
        for (int i = 0; i < sample.Length && perLine.Count < 200; i++)
        {
            char c = sample[i];
            if (c == '"') { quoted = !quoted; any = true; }        // "" inside quotes flips twice: still inside
            else if (quoted) continue;
            else if (c == '\n') { if (any) perLine.Add(counts); counts = new int[candidates.Length]; any = false; }
            else if (c != '\r') { any = true; int at = Array.IndexOf(candidates, c); if (at >= 0) counts[at]++; }
        }
        // The last line of the sample is whole only when it is the file's last.
        if (any && perLine.Count == 0) perLine.Add(counts);

        bool tabs = extension.Equals(".tsv", StringComparison.OrdinalIgnoreCase) || extension.Equals(".tab", StringComparison.OrdinalIgnoreCase);
        int best = -1;
        double bestScore = 0;
        for (int k = 0; k < candidates.Length; k++)
        {
            // The count most lines share, and how many lines share it.
            var mode = perLine.Select(line => line[k]).Where(n => n > 0).GroupBy(n => n).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).FirstOrDefault();
            if (mode == null) continue;
            double score = (double)mode.Count() / perLine.Count + (tabs && candidates[k] == '\t' ? 1 : 0) + (candidates[k] == ',' ? 0.001 : 0);
            if (score > bestScore) (best, bestScore) = (k, score);
        }
        return best < 0 ? (tabs ? '\t' : ',') : candidates[best];
    }

    /// <summary>How the file's text is written: UTF-8, UTF-16, or the system's own (Shift_JIS on a Japanese Windows).</summary>
    public string EncodingName => _encoding.WebName;

    /// <summary>
    /// How a file is written, from its start: by its mark when it has one (UTF-8, UTF-16 either
    /// way); without one, UTF-16 when every other byte is zero (text that is mostly ASCII), UTF-8
    /// when it reads as UTF-8, and else the system's own encoding. The second: the bytes the mark takes.
    /// In all of them a comma, a quote and a line break are what they look like, so records are found the same way.
    /// </summary>
    /// <summary>The encoding of a text, found from its start as a CSV file's is.</summary>
    internal static Encoding EncodingOfText(ReadOnlySpan<byte> head) => Detect(head).Item1;

    /// <summary>The encoding of a text, and how many bytes of a mark of it stand at its start.</summary>
    internal static (Encoding Encoding, int Mark) EncodingAndMark(ReadOnlySpan<byte> head) => Detect(head);

    static (Encoding, int Skip) Detect(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF) return (Encoding.UTF8, 3);
        if (head.Length >= 2 && head[0] == 0xFF && head[1] == 0xFE) return (Encoding.Unicode, 2);
        if (head.Length >= 2 && head[0] == 0xFE && head[1] == 0xFF) return (Encoding.BigEndianUnicode, 2);

        var sample = head[..Math.Min(head.Length & ~1, 1 << 16)];
        int even = 0, odd = 0;
        for (int i = 0; i < sample.Length; i++) if (sample[i] == 0) { if ((i & 1) == 0) even++; else odd++; }
        if (odd > sample.Length / 8 && even < odd / 8) return (Encoding.Unicode, 0);
        if (even > sample.Length / 8 && odd < even / 8) return (Encoding.BigEndianUnicode, 0);

        // The sample may end in the middle of a character: it is read up to the last character that is surely whole.
        // (The bytes after a character's first all look like 10xxxxxx; the first of several like 11xxxxxx.)
        int end = head.Length;
        while (end > 0 && (head[end - 1] & 0xC0) == 0x80) end--;
        if (end > 0 && head[end - 1] >= 0xC0) end--; else end = head.Length;

        // UTF-8 when nearly all of what is not ASCII reads as UTF-8. Not "all": a log may hold a few
        // broken bytes, and they must not turn the whole file into another encoding. Text in
        // Shift_JIS read as UTF-8 breaks at almost every character, so the two are far apart.
        // (What breaks is bytes that do not read, not the character that stands for them: a log of what a program sent
        // held its binary bodies as that character, written in UTF-8, on every other line. Counted as broken, it made
        // 32 logs of 609 Shift_JIS, their Japanese unreadable, and three times as long to read.)
        int other = 0, broken = 0;
        for (var rest = head[..end]; ;)
        {
            int at = rest.IndexOfAnyInRange((byte)0x80, (byte)0xFF);
            if (at < 0) break;
            rest = rest[at..];
            if (System.Text.Rune.DecodeFromUtf8(rest, out _, out int used) == System.Buffers.OperationStatus.Done) other++; else broken++;
            rest = rest[used..];
        }
        // (Twice as many that read as that do not, not ten times: a log of little that is not ASCII, with the title of a
        // window cut in the middle of a character, was one broken byte among five characters, and was read whole as
        // Shift_JIS, its Japanese unreadable. Text in Shift_JIS has next to none that reads as UTF-8. DESIGN.md §11.151.)
        if (broken * 2 <= other || broken == 0) return (Encoding.UTF8, 0);

        // Neither UTF-16 nor UTF-8: an older encoding, which only the look of the text can tell. A
        // detector that knows how each language's text looks is asked (UTF.Unknown, from Mozilla's).
        // Its answer is taken when it is fairly sure and names an encoding whose text can be gone
        // over as bytes (see Encodings); else the system's own encoding, as before.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try
        {
            var guess = UtfUnknown.CharsetDetector.DetectFromBytes(head[..Math.Min(head.Length, 1 << 20)].ToArray()).Detected;
            if (guess is { Confidence: >= 0.6f, Encoding: { } found })
            {
                // By code page: the detector's names are not always the names used here.
                var safe = Encodings.Skip(3).Select(EncodingOf).FirstOrDefault(e => e.CodePage == found.CodePage);
                if (safe != null) return (safe, 0);
            }
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or InvalidOperationException) { /* no answer: the system's own */ }
        return (Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage is > 0 and var page ? page : 932), 0);
    }

    public string Path { get; }

    /// <summary>The most fields a record has.</summary>
    public int ColumnCount { get; private set; }

    public int RecordCount => _starts.Count - 1;

    public int RowCount => Math.Max(RecordCount - 1, 0);

    CsvFile(string path, FileInfo info)
    {
        Path = path;
        _length = info.Length;
        _written = info.LastWriteTimeUtc;
    }

    static FileStream Read(string path, int buffer) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, buffer, FileOptions.SequentialScan);

    /// <summary>The encodings a reader can say a file is in, by name: those whose text can be gone over as bytes.</summary>
    public static readonly IReadOnlyList<string> Encodings = ["utf-8", "utf-16le", "utf-16be", "shift_jis", "euc-jp", "gb18030", "big5", "euc-kr", "windows-1252"];

    /// <summary>The encoding of a name from <see cref="Encodings"/>; ArgumentException for another.</summary>
    public static Encoding EncodingOf(string name)
    {
        var known = Encodings.FirstOrDefault(e => e.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"'{name}' is not an encoding Soro reads. It reads: {string.Join(", ", Encodings)}.");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return known switch { "utf-8" => Encoding.UTF8, "utf-16le" => Encoding.Unicode, "utf-16be" => Encoding.BigEndianUnicode, _ => Encoding.GetEncoding(known) };
    }

    /// <summary>
    /// Opens a file. Its encoding and what stands between its fields are found from its start,
    /// unless they are given: a reader who sees garbled text or one wide column says what they are.
    /// </summary>
    /// <para>
    /// <paramref name="before"/>: the same file as it was gone over last. When the file has only
    /// grown since (a log that is written on at its end), what was found is kept and only the new
    /// end is gone over (<see cref="Extended"/>); else the file is gone over whole, as without it.
    /// </para>
    /// <para>
    /// <paramref name="head"/>: only the start of the file is gone over, this many bytes of it (see <see cref="Partial"/>).
    /// <paramref name="progress"/> is told how far the going over has come, in bytes, now and then.
    /// </para>
    /// <summary>Said of a file whose lines end in CR alone (<see cref="EndsLinesWithCrAlone"/>).</summary>
    public static string CrAlone(string? path) =>
        $"{(path == null ? "The file" : System.IO.Path.GetFileName(path))} ends its lines with CR alone (as Excel for Mac's \"CSV (Macintosh)\" writes them): Soro reads lines ended by LF or CRLF, and reads this file as one line. Save it as \"CSV UTF-8\" (or with LF or CRLF), and it is read.";

    /// <summary>
    /// Whether a file ends its lines with CR alone, as old Macs wrote: CR in its start, and no LF. Such a file is read as
    /// one line (a line ends at LF): said, not read so without a word.
    /// </summary>
    public static bool EndsLinesWithCrAlone(string path)
    {
        try
        {
            using var stream = Read(path, 1);
            Span<byte> head = stackalloc byte[1 << 16];
            int read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            var span = head[..read];
            return span.Contains((byte)'\r') && !span.Contains((byte)'\n');
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public static CsvFile Open(string path, Encoding? encoding = null, char? separator = null, CsvFile? before = null, long head = long.MaxValue, Action<long>? progress = null)
    {
        bool cut = false;
        var file = new CsvFile(path, new FileInfo(path)) { _said = (encoding?.CodePage, separator) };
        using var stream = Read(path, 1);
        // No larger than the file: a book of a folder of logs opens hundreds of small ones (4 MB for each was 2.4 GB).
        // (Lent by the pool, and given back when the file is gone over: a table of many files opens many. DESIGN.md §11.59.)
        var buffer = ArrayPool<byte>.Shared.Rent((int)Math.Clamp(stream.Length, 1, 1 << 22));
        long at = 0, start = 0;
        int line = 0, startLine = 0, commas = 0;
        bool quoted = false, closing = false, fieldStart = true, any = false, first = true;

        void End(long next)
        {
            file._starts.Add(start);
            file._lines.Add(startLine);
            // How many fields the record has: a byte for nearly all of them, and a note of the few that have more.
            int fields = any ? commas + 1 : 0;
            if (fields >= 255) file._manyFields[file._fields.Count] = fields;
            file._fields.Add((byte)Math.Min(fields, 255));
            if (any) file.ColumnCount = Math.Max(file.ColumnCount, commas + 1);
            start = next; startLine = line; commas = 0; fieldStart = true; any = false;
        }

        int delimiter = ',', page = 0;
        bool second = false;        // the next byte is the second of a two-byte character
        int step = 1, low = 0;      // UTF-16: two bytes a character, the low one first or second
        if (before != null && before.StillStarts(stream, file))
        {
            // Every record but the last is as it was. The last is gone over again: without a line break
            // after it, it may have been written on.
            int kept = before.RecordCount - 1;
            file._starts.AddRange(before._starts.Take(kept));
            file._lines.AddRange(Enumerable.Range(0, kept).Select(before.LineOf));
            file._fields.AddRange(before._fields.Take(kept));
            foreach (var (record, fields) in before._manyFields) if (record < kept) file._manyFields[record] = fields;
            file.ColumnCount = before.ColumnCount;
            file._encoding = before._encoding;
            delimiter = file.Delimiter = before.Delimiter;
            if (file._encoding is UnicodeEncoding) { step = 2; low = file._encoding.CodePage == 1200 ? 0 : 1; }
            page = file._encoding.CodePage;
            at = start = before._starts[kept];
            line = startLine = before.LineOf(kept);
            stream.Position = at;
            first = false;
            file.Extended = true;
            file.Keep(before, kept);
        }
        else stream.Position = 0;       // looking at what the file starts with has moved it
        for (int read; (read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)) > 0;)
        {
            int i = 0;
            if (first)
            {
                first = false;
                // The encoding is found from the file's start, unless the reader has said what it is; its mark, if it has one, is passed over.
                (file._encoding, i) = encoding == null ? Detect(buffer.AsSpan(0, read))
                    : (encoding, encoding.GetPreamble() is { Length: > 0 } mark && buffer.AsSpan(0, read).StartsWith(mark) ? mark.Length : 0);
                start = i;
                // What stands between the fields is told by the file's first lines (and by a name that ends in .tsv or .tab).
                int end = Math.Min(read, i + (1 << 18));
                // (A whole number of characters of two bytes, of UTF-16 alone. Of every encoding, the last byte of a file of
                // an odd length was left out, its last line break: that line was not whole, not counted, and the sign was
                // told by the lines before it. A file whose last line was parted by commas under a heading of tabs was read
                // by tabs from the disk and by commas open in an editor. Random edits, number 573.)
                var sample = file._encoding.GetString(buffer, i, file._encoding is UnicodeEncoding ? (end - i) & ~1 : end - i);
                delimiter = file.Delimiter = separator ?? DelimiterOf(sample, System.IO.Path.GetExtension(path));
                if (file._encoding is UnicodeEncoding) { step = 2; low = file._encoding.CodePage == 1200 ? 0 : 1; }
                page = file._encoding.CodePage;
            }
            for (; i + step <= read; i += step)
            {
                // A character past ASCII is like any letter here: only , " CR and LF matter.
                int b = step == 1 ? buffer[i] : buffer[i + 1 - low] != 0 ? 'x' : buffer[i + low];
                // In Shift_JIS and its like (two bytes a character), the second byte can be the byte of | or \ or a
                // letter: it is part of the character, not a sign. (In UTF-8 no byte of a character is ASCII.)
                if (second) { second = false; continue; }
                if (b >= 0x81 && (page == 932 ? b <= 0x9F || b >= 0xE0 && b <= 0xFC : page is 936 or 949 or 950 or 54936 && b <= 0xFE)) second = true;
                if (quoted)
                {
                    if (closing)
                    {
                        closing = false;
                        if (b == '"') continue;             // "" inside quotes: a quote
                        quoted = false;                     // the quote before closed the field: this byte is read below
                    }
                    else
                    {
                        if (b == (byte)'"') closing = true;
                        else if (b == (byte)'\n') line++;
                        continue;
                    }
                }
                if (b == delimiter) { commas++; fieldStart = true; any = true; continue; }
                switch (b)
                {
                    case (byte)'\n': line++; End(at + i + step); break;
                    case (byte)'"': if (fieldStart) quoted = true; fieldStart = false; any = true; break;
                    case (byte)'\r': break;
                    default: fieldStart = false; any = true; break;
                }
            }
            at += read;
            progress?.Invoke(at);
            // Only the start was asked for: the records that end in it are all there is, for now.
            if (at >= head && at < file._length) { cut = true; break; }
        }
        ArrayPool<byte>.Shared.Return(buffer);
        if (cut)
        {
            file._lineEnd = startLine;
            file._starts.Add(start);
            file.Partial = true;
            file.Pack();
            return file;
        }
        file._lineEnd = at > start ? line + 1 : line;
        file.EndsOpen = at > start;
        if (at > start) End(at);
        file._starts.Add(at);
        // What the file is known by, when it is next looked at. Not of a file that was written while it was gone over.
        if (at == file._length && at >= StartBytes)
        {
            file._print = Print(stream, at);
            if (!file.IsCurrent()) file._print = null;
        }
        file.Pack();
        return file;
    }

    /// <summary>
    /// Whether this is only the start of the file: the records that end within the bytes that were asked for. What is
    /// shown while the whole file is still being gone over; it is not written from, and not kept.
    /// </summary>
    public bool Partial { get; private set; }

    /// <summary>
    /// A file as it is after it was saved, worked out and not gone over: it was written from runs of the records of
    /// <paramref name="old"/> and from records written anew, which stand, as they were written, in <paramref name="added"/>
    /// (gone over alone: they are few). <paramref name="pieces"/> says in what order: a run of the old file's records
    /// (From, Count), or the next Count of the added ones. Null when what is worked out is not what the file is
    /// (its length is another): then the file is to be gone over.
    /// </summary>
    internal static CsvFile? Saved(string path, CsvFile old, CsvFile added, IReadOnlyList<(bool Added, int From, int Count)> pieces, int lineBreak)
    {
        if (old.RecordCount == 0 || old.Partial || added.RecordCount != pieces.Where(p => p.Added).Sum(p => p.Count)) return null;
        var file = new CsvFile(path, new FileInfo(path)) { _said = old._said, _encoding = old._encoding, Delimiter = old.Delimiter };
        // The mark before the first record, if the file has one, is written as it was.
        long at = old._starts[0];
        int line = 0, next = 0, columns = 0;
        bool open = false;
        for (int p = 0; p < pieces.Count; p++)
        {
            var (isAdded, from, count) = pieces[p];
            var source = isAdded ? added : old;
            if (isAdded) from = next;
            if (count == 0) continue;
            for (int r = from; r < from + count; r++)
            {
                file._starts.Add(at + source._starts[r] - source._starts[from]);
                file._lines.Add(line + source.LineOf(r) - source.LineOf(from));
                int fields = source._fields[r];
                if (fields == 255 && source._manyFields.TryGetValue(r, out int many)) { file._manyFields[file._fields.Count] = many; columns = Math.Max(columns, many); }
                else columns = Math.Max(columns, fields);
                file._fields.Add((byte)fields);
            }
            at += source._starts[from + count] - source._starts[from];
            line += source.LineOf(from + count) - source.LineOf(from);
            // Whether the piece ends without a line break: the last record of a file that had none after it.
            open = from + count == source.RecordCount && source.EndsOpen;
            if (isAdded) next += count;
            // (Written from the old file, such a record got a line break when other records came after it.)
            else if (open && p < pieces.Count - 1) { at += lineBreak; open = false; }
        }
        if (at != file._length) return null;
        file._starts.Add(at);
        file._lineEnd = line;
        file.EndsOpen = open;
        file.ColumnCount = columns;
        if (at >= StartBytes)
        {
            using var stream = Read(path, 1);
            file._print = Print(stream, at);
            if (!file.IsCurrent()) file._print = null;
        }
        file.Pack();
        return file;
    }

    /// <summary>Whether all that was noted of two files is the same: where each record starts, on which line, with how many fields. (For the tests.)</summary>
    internal string? Differs(CsvFile other)
    {
        if (RecordCount != other.RecordCount) return $"records {RecordCount} / {other.RecordCount}";
        if (ColumnCount != other.ColumnCount) return $"columns {ColumnCount} / {other.ColumnCount}";
        if (_lineEnd != other._lineEnd) return $"lines {_lineEnd} / {other._lineEnd}";
        if (EndsOpen != other.EndsOpen) return $"ends open {EndsOpen} / {other.EndsOpen}";
        if (Delimiter != other.Delimiter || _encoding.CodePage != other._encoding.CodePage) return "the sign between fields, or the encoding";
        if ((_print == null) != (other._print == null) || _print != null && !_print.AsSpan().SequenceEqual(other._print)) return "the mark of the file's bytes";
        for (int r = 0; r <= RecordCount; r++)
        {
            if (_starts[r] != other._starts[r]) return $"record {r} starts at {_starts[r]} / {other._starts[r]}";
            if (LineOf(r) != other.LineOf(r)) return $"record {r} is on line {LineOf(r)} / {other.LineOf(r)}";
            if (r < RecordCount && (_fields[r] != other._fields[r] || _manyFields.GetValueOrDefault(r) != other._manyFields.GetValueOrDefault(r))) return $"record {r} has {_fields[r]} / {other._fields[r]} fields";
        }
        return null;
    }

    /// <summary>Whether only the end of the file was gone over: the rest was kept from when it was gone over before.</summary>
    public bool Extended { get; private set; }

    (int? Page, char? Separator) _said;     // what the reader said the file is, when it was opened
    byte[]? _print;                         // see Print; null for a small file
    const int StartBytes = 1 << 22;               // the encoding is found from this much of the file's start

    // Whether a file that has grown still starts with all this one held: then only its new end is to be gone over.
    // A small file is gone over whole (its encoding may be found otherwise from more of it, and it costs nothing).
    bool StillStarts(FileStream stream, CsvFile now) =>
        _print != null && RecordCount >= 2 && now._length > _length && now._said == _said
        && Print(stream, _length).AsSpan().SequenceEqual(_print);

    // A mark of what a file's first bytes hold: of its whole start, and of pieces all along it to its end.
    // Bytes put in or taken out anywhere move every piece after them, and the mark is another. (Bytes
    // written over others between two pieces, with the end written on at the same time, are not seen:
    // no program that writes on at the end of a file does that.)
    static byte[] Print(FileStream stream, long length)
    {
        const int piece = 4096, pieces = 64;
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        var buffer = new byte[StartBytes];
        void Take(long from, int count)
        {
            stream.Position = from;
            hash.AppendData(buffer, 0, stream.ReadAtLeast(buffer.AsSpan(0, count), count, throwOnEndOfStream: false));
        }
        Take(0, (int)Math.Min(StartBytes, length));
        for (int k = 1; k <= pieces; k++) Take(Math.Max(length / pieces * k - piece, 0), (int)Math.Min(piece, length));
        return hash.GetHashAndReset();
    }

    /// <summary>The whole file as a tree, in memory: for a book, which calculates over every row of it.</summary>
    public static CsvTree ReadTree(string path)
    {
        var file = Open(path);
        return CsvTree.Parse(file.RecordCount == 0 ? "" : file.Text(0, file.RecordCount), file.Delimiter);
    }

    /// <summary>Whether the file on the disk is still the one that was gone over.</summary>
    public bool IsCurrent()
    {
        var info = new FileInfo(Path);
        return info.Exists && info.Length == _length && info.LastWriteTimeUtc == _written;
    }

    /// <summary>
    /// Whether the file holds bytes that are no character of its encoding (a log may hold a few, and still be read as
    /// UTF-8): read, each is the character that stands for any such; written anew as text, the bytes would be lost.
    /// </summary>
    public bool HasBrokenBytes()
    {
        var strict = Encoding.GetEncoding(_encoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        var decoder = strict.GetDecoder();
        using var stream = Read(Path, 1 << 20);
        var bytes = new byte[1 << 20];
        var chars = new char[strict.GetMaxCharCount(bytes.Length)];
        // (The mark at the start, of UTF-8 or UTF-16, is no character of the text.)
        var mark = _encoding.GetPreamble();
        int read = stream.ReadAtLeast(bytes, mark.Length, throwOnEndOfStream: false);
        int skip = read >= mark.Length && mark.Length > 0 && bytes.AsSpan(0, mark.Length).SequenceEqual(mark) ? mark.Length : 0;
        try
        {
            for (bool first = true; ; first = false)
            {
                if (!first) read = stream.Read(bytes);
                bool last = read == 0;
                decoder.GetChars(bytes, first ? skip : 0, first ? read - skip : read, chars, 0, last);
                if (last) return false;
            }
        }
        catch (DecoderFallbackException) { return true; }
    }

    /// <summary>Whether the file on the disk was written to since, but only at its end: all that was gone over is still there as it was (a log written on).</summary>
    public bool OnlyGrew()
    {
        if (_print == null) return false;
        try
        {
            using var stream = Read(Path, 1);
            return stream.Length > _length && Print(stream, _length).AsSpan().SequenceEqual(_print);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The row written on a line of the file (from 0), or -1 for the header and for a line past the end.</summary>
    public int RowAtLine(int line)
    {
        if (line < 0 || line >= _lineEnd) return -1;
        int at = _plain ? (line < RecordCount ? line : ~RecordCount) : _lines.BinarySearch(line);
        return (at < 0 ? ~at - 1 : at) - 1;     // not found: the record that starts before the line, whose quoted field runs over it
    }

    internal Encoding Encoding => _encoding;

    /// <summary>Whether the last record has no line break after it.</summary>
    internal bool EndsOpen { get; private set; }

    /// <summary>The line (from 0) a record starts on; for the count of records, the line after the last.</summary>
    internal int LineOf(int record) => record >= RecordCount ? _lineEnd : _plain ? record : _lines[record];

    /// <summary>The bytes of some records (and, from 0 with <paramref name="mark"/>, the mark before them), as they are in the file.</summary>
    internal void CopyTo(Stream target, int fromRecord, int toRecord, bool mark = false)
    {
        long start = mark ? 0 : _starts[fromRecord], left = _starts[toRecord] - start;
        if (left <= 0) return;
        using var held = Held();
        var buffer = new byte[(int)Math.Min(left, 1 << 22)];
        while (left > 0)
        {
            var some = buffer.AsSpan(0, (int)Math.Min(left, buffer.Length));
            ReadAt(start, some);
            target.Write(some);
            start += some.Length;
            left -= some.Length;
        }
    }

    /// <summary>How many bytes some records take in the file (records from 0, the header among them).</summary>
    internal long RecordBytes(int from, int count) =>
        _starts[Math.Clamp(from + count, 0, RecordCount)] - _starts[Math.Clamp(from, 0, RecordCount)];

    /// <summary>How many bytes some rows take in the file.</summary>
    public long Bytes(int from, int count)
    {
        from = Math.Clamp(from, 0, RowCount);
        return _starts[Math.Min(from + 1 + Math.Max(count, 0), RecordCount)] - _starts[Math.Min(from + 1, RecordCount)];
    }

    Encoding? _strict;

    /// <summary>
    /// Whether some records hold bytes that are no character of the file's encoding (see HasBrokenBytes): written anew
    /// as text, those bytes would be lost. 2nd code review, M10; DESIGN.md §11.209.
    /// </summary>
    internal bool Broken(int fromRecord, int toRecord)
    {
        long start = _starts[fromRecord];
        var bytes = new byte[checked((int)(_starts[toRecord] - start))];
        if (bytes.Length == 0) return false;
        ReadAt(start, bytes);
        _strict ??= Encoding.GetEncoding(_encoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        try { _strict.GetCharCount(bytes); return false; }
        catch (DecoderFallbackException) { return true; }
    }

    internal string Text(int fromRecord, int toRecord)
    {
        long start = _starts[fromRecord];
        var bytes = new byte[checked((int)(_starts[toRecord] - start))];
        if (bytes.Length == 0) return "";
        ReadAt(start, bytes);
        return _encoding.GetString(bytes);
    }

    // ---- the file held open ----

    readonly object _holding = new();
    Microsoft.Win32.SafeHandles.SafeFileHandle? _handle;
    int _holders;

    /// <summary>How many times the file was opened to read a piece of it (what the tests count).</summary>
    internal int Opened { get; private set; }

    /// <summary>
    /// The file kept open until this is disposed, for what reads it in many pieces (rows here and there, a file cut up by
    /// changes): opening it costs far more than reading a row (2.6 ms against 0.003 where it was
    /// measured), and opened for each of the 15,000 pieces of a file it took most of a minute (DESIGN.md §11.119). It is
    /// opened at the first thing read, and let go when the last who holds it is done: another program, or a save, may
    /// put a new file in its place.
    /// </summary>
    internal IDisposable Held()
    {
        lock (_holding) _holders++;
        return new Holder(this);
    }

    sealed class Holder(CsvFile file) : IDisposable
    {
        CsvFile? _file = file;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _file, null) is not { } file) return;
            lock (file._holding)
            {
                if (--file._holders > 0) return;
                file._handle?.Dispose();
                file._handle = null;
            }
        }
    }

    // Some bytes of the file, all of them. (May be asked by several threads at once.)
    void ReadAt(long at, Span<byte> into)
    {
        using var held = Held();
        Microsoft.Win32.SafeHandles.SafeFileHandle handle;
        lock (_holding)
        {
            if (_handle == null)
            {
                _handle = File.OpenHandle(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                Opened++;
            }
            handle = _handle;
        }
        while (into.Length > 0)
        {
            int read = RandomAccess.Read(handle, into, at);
            if (read <= 0) throw new EndOfStreamException($"{Path} is shorter than it was.");
            at += read;
            into = into[read..];
        }
    }

    // The header, ending in a line break, so rows can follow it.
    string Head
    {
        get
        {
            if (_head != null) return _head;
            var head = RecordCount == 0 ? "" : Text(0, 1);
            return _head = head.EndsWith('\n') || head.Length == 0 ? head : head + "\n";
        }
    }

    /// <summary>
    /// Some rows (from 0), read from the disk, as a small sheet of their own under the file's
    /// header: its row 0 is row <paramref name="from"/> of the file. A line of that sheet plus
    /// LineShift is the line of the file.
    /// </summary>
    public (CsvSheet Sheet, int LineShift) Rows(int from, int count)
    {
        from = Math.Clamp(from, 0, RowCount);
        count = Math.Clamp(count, 0, RowCount - from);
        var sheet = new CsvSheet(CsvTree.Parse(count > 0 ? Head + Text(from + 1, from + 1 + count) : Head, Delimiter));
        int headLines = RecordCount > 1 ? LineOf(1) : 1;
        return (sheet, (count > 0 ? LineOf(from + 1) : headLines) - headLines);
    }
}
