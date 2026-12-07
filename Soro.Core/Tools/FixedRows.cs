using System.Text;

namespace Soro;

/// <summary>
/// A file whose columns stand at fixed places (a report of an older system, what a program prints in columns) read as
/// a table: the book says how wide each column is (`widths 8, 12, 20, 6`), and a line is cut there. It is for
/// reading: nothing is written back to such a file.
///
/// A width is counted as the text looks in a font of one width: a kana, a kanji or a full-width letter takes two
/// places. The last column takes what is left of the line. The first line names the columns, unless the book names
/// them (`names A, B, C`). Empty lines are left out, and lines that only rule the table off (----, ====).
///
/// As rows of JSON are (see <see cref="JsonRows"/>), the rows are set out as a CSV file in the temp folder, and
/// everything that reads a CSV file reads that.
/// </summary>
public static class FixedRows
{
    const string Prefix = "soro-rows-";      // (JsonRows sweeps what is left of these when a server starts)

    sealed record Made(string Csv, long Length, DateTime Written, string Shape);

    static readonly Dictionary<string, Made> Known = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, string> Before = new(StringComparer.OrdinalIgnoreCase);

    static FixedRows() => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
    {
        lock (Known)
            foreach (var file in Known.Values.Select(m => m.Csv).Concat(Before.Values).ToList()) Delete(file);
    };

    static void Delete(string file)
    {
        try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>What is said when something would write to such a file.</summary>
    public static string ReadOnly(string table) => $"The rows of '{table}' are read from a text file (by its columns at fixed places, or by a pattern), which Soro reads and does not write. Nothing was changed.";

    /// <summary>
    /// The rows of the file as a CSV file: made once for the file as it stands and the widths that are said, and again
    /// when either has changed. <paramref name="names"/>: the names of the columns, when the first line is not them.
    /// </summary>
    public static string Csv(string path, IReadOnlyList<int> widths, IReadOnlyList<string>? names = null)
    {
        path = Path.GetFullPath(path);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException($"No file at {path}.", path);
        string shape = string.Join(",", widths) + "|" + (names == null ? "" : string.Join("\n", names));
        // (What is known is looked at and kept under the lock; the disk is asked and the CSV written outside it, as the
        // files of a table are asked for side by side.)
        Made? made;
        lock (Known) Known.TryGetValue(path, out made);
        if (made != null && made.Length == info.Length && made.Written == info.LastWriteTimeUtc && made.Shape == shape && File.Exists(made.Csv)) return made.Csv;
        var csv = Path.Combine(Path.GetTempPath(), $"{Prefix}{Environment.ProcessId}-{Guid.NewGuid():N}.csv");
        try
        {
            using var stream = new FileStream(csv, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete, 1 << 20);
            using var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16) { NewLine = "\n" };
            void Line(IReadOnlyList<string> cells)
            {
                for (int c = 0; c < widths.Count; c++)
                {
                    if (c > 0) writer.Write(',');
                    var text = c < cells.Count ? cells[c] : "";
                    if (text.AsSpan().IndexOfAny(",\"\r\n") < 0) writer.Write(text);
                    else { writer.Write('"'); writer.Write(text.Replace("\"", "\"\"")); writer.Write('"'); }
                }
                writer.Write('\n');
            }
            if (names != null) Line(names);
            foreach (var line in Lines(path))
                if (!IsRule(line)) Line(Cut(line, widths));
        }
        catch { Delete(csv); throw; }
        lock (Known)
        {
            // (What was made of the file before may still be read: it is deleted one change later.)
            if (Before.Remove(path, out var old)) Delete(old);
            if (Known.TryGetValue(path, out var was)) Before[path] = was.Csv;
            Known[path] = new Made(csv, info.Length, info.LastWriteTimeUtc, shape);
        }
        return csv;
    }

    /// <summary>The places a character takes in a font of one width: two for kana, kanji and full-width forms.</summary>
    public static int Places(char c) => TextReport.Width(c.ToString());

    /// <summary>A line cut into columns of these widths (the last takes what is left), each without the blanks around it.</summary>
    public static string[] Cut(string line, IReadOnlyList<int> widths)
    {
        var cells = new string[widths.Count];
        int at = 0;
        for (int c = 0; c < widths.Count; c++)
        {
            int start = at, room = widths[c];
            if (c == widths.Count - 1) at = line.Length;
            else
                // (A wide character that would stand across the end of a column belongs to the column it starts in.)
                while (at < line.Length && room > 0) room -= Places(line[at++]);
            cells[c] = line[start..at].Trim();
        }
        return cells;
    }

    // A line that only rules the table off: nothing but -, =, +, | and blanks (and at least three of them).
    static bool IsRule(string line)
    {
        int marks = 0;
        foreach (char c in line)
        {
            if (c is '-' or '=' or '+' or '|' or '─' or '━' or '┼' or '│') marks++;
            else if (!char.IsWhiteSpace(c)) return false;
        }
        return marks >= 3;
    }

    // The lines of the file that hold something, in its own encoding (found as a CSV file's is).
    static IEnumerable<string> Lines(string path, int most = int.MaxValue)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan);
        var head = new byte[(int)Math.Min(stream.Length, 1 << 20)];
        int read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        var encoding = CsvFile.EncodingOfText(head.AsSpan(0, read));
        stream.Position = 0;
        using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: true, 1 << 16);
        while (most > 0 && reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            most--;
            // (A tab is one place here: a file of columns at fixed places is written with blanks.)
            yield return line.TrimEnd();
        }
    }

    /// <summary>
    /// What a reader is shown to say where the columns are: the first lines of the file, the widths Soro would choose
    /// (a column starts where, in every line, blanks end), and whether the file looks like one of columns at fixed
    /// places at all (hardly a line of it has a comma, a tab, a semicolon or a bar between fields).
    /// </summary>
    public static (bool Fixed, string[] Lines, int[] Widths) Guess(string path, int lines = 60)
    {
        var all = Lines(path, 400).ToList();
        var shown = all.Take(lines).ToArray();
        if (all.Count == 0) return (false, shown, []);
        int separated = all.Count(l => l.IndexOfAny([',', '\t', ';']) >= 0 || l.Count(c => c == '|') >= 2 && !IsRule(l));
        var rows = all.Where(l => !IsRule(l)).ToList();
        if (rows.Count == 0) return (false, shown, []);

        // For every place of the line: whether some line has something there.
        int width = rows.Max(TextReport.Width);
        var taken = new bool[width];
        foreach (var row in rows)
        {
            int place = 0;
            foreach (char c in row)
            {
                int n = Places(c);
                if (!char.IsWhiteSpace(c)) for (int k = 0; k < n && place + k < width; k++) taken[place + k] = true;
                place += n;
            }
        }
        var starts = new List<int> { 0 };
        // A line that rules the names off in pieces (------  ----  --------) says where the columns are: each piece is one.
        var ruled = all.Take(20).FirstOrDefault(l => IsRule(l) && l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2);
        if (ruled != null)
        {
            for (int p = 1; p < ruled.Length; p++)
                if (ruled[p] != ' ' && ruled[p - 1] == ' ') starts.Add(p);
            if (ruled[0] == ' ' && starts.Count > 1) starts.RemoveAt(1);
        }
        else
        {
            // Else a column starts where something stands after a place that is blank in every line.
            for (int p = 1; p < width; p++)
                if (taken[p] && !taken[p - 1]) starts.Add(p);
            if (!taken[0] && starts.Count > 1) starts.RemoveAt(1);      // (blanks before the first column are its own)
        }
        var widths = new int[starts.Count];
        for (int i = 0; i < starts.Count; i++) widths[i] = (i + 1 < starts.Count ? starts[i + 1] : width) - starts[i];
        bool isFixed = separated * 4 < all.Count && starts.Count >= 2;
        return (isFixed, shown, widths);
    }
}
