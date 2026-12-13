using System.Collections.Concurrent;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Soro;

/// <summary>
/// Some lines of a text file by their numbers, read where they lie: the lines of one row of a log, whole, when what a
/// row keeps of them was cut (PatternRows.MostCarried) and a search goes past the cut. A row keeps 500 characters of
/// the lines under it so that a log is not held in memory whole; what is looked for past them is in the file, and is
/// read from it there and then, for that row alone (DESIGN.md §11.134: four sessions running were told "not looked
/// through" before most of their answers, and read past it).
///
/// Where every sixteenth line of a file starts is found once, by its line feeds, for the file as it stands (its length
/// and the time it was written), and kept. A file is held open for as long as it is asked, and a moment after: opening
/// one for each row is slow (§11.119). It is opened so that others may write, rename and delete it meanwhile.
/// </summary>
static class WholeLines
{
    const int Step = 16;

    sealed record Index(long Length, DateTime Written, long[] Starts, Encoding Encoding);

    static readonly ConcurrentDictionary<string, Index?> Indexes = new(StringComparer.OrdinalIgnoreCase);

    sealed class Open(SafeFileHandle handle)
    {
        public SafeFileHandle Handle => handle;
        public int Users;
        public long Used;
    }

    static readonly Dictionary<string, Open> Opened = new(StringComparer.OrdinalIgnoreCase);
    static Timer? _closing;

    /// <summary>The time a file not asked any more stays open.</summary>
    static readonly TimeSpan Idle = TimeSpan.FromSeconds(2);

    /// <summary>The most bytes read for one row: a row of more lines than that is searched as far.</summary>
    const int MostBytes = 8 << 20;

    // Where the lines of the file start, every Step of them. Null: a file whose line feeds are not told by their byte
    // alone (UTF-16), which is searched as its rows keep it.
    static Index? IndexOf(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) return null;
        if (Indexes.TryGetValue(path, out var known) && known != null && known.Length == info.Length && known.Written == info.LastWriteTimeUtc) return known;
        Index? made = null;
        try
        {
            var (encoding, mark) = PatternRows.EncodingOf(path);
            // (Any way of writing in which the byte of a line feed is a line feed and nothing else: UTF-8, the single
            // bytes, and Shift_JIS and its like, whose second bytes are never that one. Not UTF-16 or UTF-32. Shift_JIS
            // was left out with them, and a row of a Japanese Windows' log was searched as far as it is kept, 500
            // characters, without a word: 25 failures of 55 were not counted. DESIGN.md §11.154.)
            if (encoding.CodePage is not (1200 or 1201 or 12000 or 12001))
            {
                var starts = new List<long> { mark };
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
                stream.Position = mark;
                var buffer = new byte[1 << 20];
                long at = mark, line = 0;
                int two = TwoBytes(encoding);
                bool taken = false;   // (the first byte of the next buffer is the second of two)
                for (int n; (n = stream.Read(buffer)) > 0; at += n)
                {
                    int i = taken ? 1 : 0;
                    taken = false;
                    while (i < n)
                    {
                        int feed = Feed(buffer, i, n, two, out bool open);
                        if (feed < 0) { taken = open; break; }
                        if (++line % Step == 0) starts.Add(at + feed + 1);
                        i = feed + 1;
                    }
                }
                made = new Index(info.Length, info.LastWriteTimeUtc, [.. starts], encoding);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Indexes[path] = made;
        return made;
    }

    // An encoding of two bytes a character (Shift_JIS: 1; the others, a first byte of 0x81 to 0xFE: 2), else 0. In
    // these a first byte takes the byte after it, whatever it is: a character cut short at the end of a line takes
    // the line feed, and the two lines are one, as the file is read through (see PatternRows.Cuts). The lines are
    // counted here as they are there. DESIGN.md §11.154.
    static int TwoBytes(Encoding encoding) => encoding.CodePage switch { 932 => 1, 936 or 949 or 950 or 54936 or 51949 or 51936 or 20936 => 2, _ => 0 };

    static bool First(byte b, int two) => two == 1 ? b is >= 0x81 and <= 0x9F or >= 0xE0 and <= 0xFC : two == 2 && b is >= 0x81 and <= 0xFE;

    // The next line feed in bytes[from..to] that is one; -1 when there is none (`open`: the last byte is a first of two).
    static int Feed(byte[] bytes, int from, int to, int two, out bool open)
    {
        open = false;
        if (two == 0) return Array.IndexOf(bytes, (byte)'\n', from, to - from);
        for (int i = from; i < to; i++)
        {
            if (bytes[i] == (byte)'\n') return i;
            if (First(bytes[i], two)) { if (++i >= to) open = true; }
        }
        return -1;
    }

    /// <summary>Whether the lines of a file can be read so: not when it is gone, or written in UTF-16 or UTF-32.</summary>
    public static bool Readable(string path) => IndexOf(path) != null;

    static Open Borrow(string path)
    {
        lock (Opened)
        {
            if (!Opened.TryGetValue(path, out var open))
                Opened[path] = open = new Open(File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.RandomAccess));
            open.Users++;
            _closing ??= new Timer(_ => Close(), null, Idle, Idle);
            return open;
        }
    }

    static void Return(Open open)
    {
        lock (Opened) { open.Users--; open.Used = Environment.TickCount64; }
    }

    static void Close()
    {
        lock (Opened)
        {
            long now = Environment.TickCount64;
            foreach (var (path, open) in Opened.Where(o => o.Value.Users == 0 && now - o.Value.Used >= Idle.TotalMilliseconds).ToList())
            {
                open.Handle.Dispose();
                Opened.Remove(path);
            }
            if (Opened.Count == 0) { _closing?.Dispose(); _closing = null; }
        }
    }

    /// <summary>Closes every file held open, now. (A test deletes its folder; nothing is being asked then.)</summary>
    internal static void CloseAll()
    {
        lock (Opened)
        {
            foreach (var open in Opened.Values) open.Handle.Dispose();
            Opened.Clear();
        }
    }

    /// <summary>
    /// The lines of a file from one (from 0) on, so many, each without the blanks at its end; fewer when the file ends
    /// before. Null when they cannot be read so (the file is gone, or its lines are not told by their bytes).
    /// </summary>
    public static string[]? Read(string path, long first, int count)
    {
        if (count <= 0 || first < 0 || IndexOf(path) is not { } index || first / Step >= index.Starts.Length) return null;
        Open? open = null;
        try
        {
            open = Borrow(path);
            long from = index.Starts[first / Step];
            int skip = (int)(first % Step);
            var lines = new List<string>(count);
            var buffer = new byte[Math.Min(MostBytes, Math.Max(1 << 14, count * 256))];
            int held = 0, seen = 0, lineStart = 0, two = TwoBytes(index.Encoding);
            bool end = false;
            while (lines.Count < count)
            {
                // (Of two bytes a character: looked for from the start of the line, where no character is half read.)
                int feed = held > seen ? Feed(buffer, two == 0 ? seen : lineStart, held, two, out _) : -1;
                if (feed < 0)
                {
                    if (end)
                    {
                        // (The last line of the file, without a line feed.)
                        if (held > lineStart && skip == 0) lines.Add(Line(buffer, lineStart, held - lineStart, index.Encoding));
                        break;
                    }
                    seen = held;
                    if (held == buffer.Length)
                    {
                        // (What is done with is let go; a line longer than the room: more room, to the most.)
                        if (lineStart > 0) { Array.Copy(buffer, lineStart, buffer, 0, held - lineStart); held -= lineStart; seen -= lineStart; from += lineStart; lineStart = 0; }
                        else if (buffer.Length < MostBytes) Array.Resize(ref buffer, Math.Min(MostBytes, buffer.Length * 2));
                        else break;
                    }
                    int n = RandomAccess.Read(open.Handle, buffer.AsSpan(held), from + held);
                    if (n == 0) end = true;
                    held += n;
                    continue;
                }
                if (skip > 0) skip--;
                else lines.Add(Line(buffer, lineStart, feed - lineStart, index.Encoding));
                lineStart = seen = feed + 1;
            }
            return [.. lines];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException) { return null; }
        finally { if (open != null) Return(open); }
    }

    static string Line(byte[] bytes, int at, int length, Encoding encoding) => encoding.GetString(bytes, at, length).TrimEnd();
}
