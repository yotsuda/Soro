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
            if (encoding is UTF8Encoding || encoding.IsSingleByte)
            {
                var starts = new List<long> { mark };
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
                stream.Position = mark;
                var buffer = new byte[1 << 20];
                long at = mark, line = 0;
                for (int n; (n = stream.Read(buffer)) > 0; at += n)
                    for (int i = 0; (i = Array.IndexOf(buffer, (byte)'\n', i, n - i)) >= 0; i++)
                        if (++line % Step == 0) starts.Add(at + i + 1);
                made = new Index(info.Length, info.LastWriteTimeUtc, [.. starts], encoding);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Indexes[path] = made;
        return made;
    }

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
            int held = 0, seen = 0, lineStart = 0;
            bool end = false;
            while (lines.Count < count)
            {
                int feed = held > seen ? Array.IndexOf(buffer, (byte)'\n', seen, held - seen) : -1;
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
