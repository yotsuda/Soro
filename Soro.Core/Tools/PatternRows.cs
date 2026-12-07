using System.Text;
using System.Text.RegularExpressions;

namespace Soro;

/// <summary>
/// A text file each line of which is read by a regular expression (a log written as text: `2027-01-05 10:00:01
/// [ERROR] connection lost`): the book says the pattern (`pattern "(?&lt;時刻&gt;\S+ \S+) \[(?&lt;重さ&gt;\w+)\] (?&lt;内容&gt;.*)"`),
/// and its named groups are the columns, in their order. A line the pattern does not find goes on the row above,
/// in its last column (the lines of a stack trace under the line that says the error); one before the first row
/// is a row of its own, in the last column. Empty lines between rows are left out.
///
/// As for rows of JSON and columns at fixed places, the rows are set out as a CSV file in the temp folder, with a
/// line of names over them, and everything that reads a CSV file reads that. A row stands on the line of the CSV
/// file that its first line of the text has (the lines that go on it are inside its last cell): so the line of a
/// row is its line in the text. For reading: nothing is written back to such a file.
/// </summary>
public static class PatternRows
{
    const string Prefix = "soro-rows-";      // (JsonRows sweeps what is left of these when a server starts)

    sealed record Made(string Csv, long Length, DateTime Written, string Pattern, string? Lines);

    static readonly Dictionary<string, Made> Known = new(StringComparer.OrdinalIgnoreCase);

    static PatternRows() => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
    {
        lock (Known)
            foreach (var made in Known.Values.ToList()) Delete(made.Csv);
    };

    static void Delete(string file)
    {
        try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static Regex Compiled(string pattern) => new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    // (For reading every line of a large file: compiled, once for a pattern.)
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Regex> Fast = new();
    static Regex Reading(string pattern) => Fast.GetOrAdd(pattern, p => new Regex(p, RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromSeconds(1)));

    /// <summary>
    /// The most of what goes on one row from the lines under it (a stack trace, the body of an answer): more is left
    /// out, and said. A log of answers whose bodies all went on their rows was as large in memory as on the disk.
    /// </summary>
    public const int MostCarried = 500;

    /// <summary>The names of the columns a pattern makes: its named groups, in their order.</summary>
    public static string[] Names(string pattern) => [.. Compiled(pattern).GetGroupNames().Where(n => !int.TryParse(n, out _))];

    /// <summary>The pattern, when it is one a table can be read by; else what is wrong, as a SyntaxException.</summary>
    public static string Check(string pattern)
    {
        Regex rx;
        try { rx = Compiled(pattern); }
        catch (ArgumentException e) { throw new Syntax.SyntaxException($"the pattern cannot be read: {e.Message}"); }
        var names = rx.GetGroupNames().Where(n => !int.TryParse(n, out _)).ToList();
        if (names.Count == 0) throw new Syntax.SyntaxException("name the parts of a line that are columns: (?<時刻>…), (?<内容>…)");
        if (names.FirstOrDefault(n => !Syntax.Lexer.IsName(n)) is { } odd) throw new Syntax.SyntaxException($"'{odd}' cannot be the name of a column: letters, digits and _");
        return pattern;
    }

    /// <summary>The rows of the file as a CSV file: made once for the file as it stands and the pattern, and again when either has changed.</summary>
    public static string Csv(string path, string pattern, string? lines = null, Action<long, long>? along = null, CancellationToken stop = default)
    {
        path = Path.GetFullPath(path);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException($"No file at {path}.", path);
        Made? made;
        lock (Known) Known.TryGetValue(path, out made);
        // (The disk is asked outside the lock: the files of a table are asked for side by side, and on a disk far away each
        // question takes a while.)
        if (made != null && made.Length == info.Length && made.Written == info.LastWriteTimeUtc && made.Pattern == pattern && made.Lines == lines && File.Exists(made.Csv)) return made.Csv;
        // (Made outside the lock: the files of a table are made side by side.)
        {
            var rx = Reading(pattern);
            var only = lines == null ? null : Reading(lines);
            var names = Names(pattern);
            var csv = Path.Combine(Path.GetTempPath(), $"{Prefix}{Environment.ProcessId}-{Guid.NewGuid():N}.csv");
            try
            {
                using (var stream = new FileStream(csv, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete, 1 << 20))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16) { NewLine = "\n" })
                {
                    void Write(IReadOnlyList<string> cells)
                    {
                        for (int c = 0; c < cells.Count; c++)
                        {
                            if (c > 0) writer.Write(',');
                            var text = cells[c];
                            if (text.AsSpan().IndexOfAny(",\"\r\n") < 0) writer.Write(text);
                            else { writer.Write('"'); writer.Write(text.Replace("\"", "\"\"")); writer.Write('"'); }
                        }
                        writer.Write('\n');
                    }
                    Write(names);
                    string[]? row = null;
                    var carried = new StringBuilder();   // what goes on the row's last column, from the lines under it
                    int left = 0;                        // lines under it left out (past MostCarried)
                    int blanks = 0;                 // empty lines met since the last line of the row: on it if a line goes on it, else between rows
                    void Close()
                    {
                        if (row != null)
                        {
                            // (The lines not read under a row are kept as line breaks inside its last cell, not as empty
                            // records: a line each would be a record each, as many as the lines of the file, held in memory.
                            // The cell is read trimmed, and the rows after it keep their lines.)
                            carried.Append('\n', blanks);
                            blanks = 0;
                            if (carried.Length > 0 || left > 0) row[^1] += carried.ToString() + (left > 0 ? $"… {left:#,0} more lines left out" : "");      // (on a line left out: no line is added)
                            Write(row);
                        }
                        row = null;
                        carried.Clear();
                        left = 0;
                        for (; blanks > 0; blanks--) writer.Write('\n');
                    }
                    foreach (var line in Lines(path, along, stop))
                    {
                        // (A line `lines` does not find is as an empty one: it is not read, and the rows keep their lines.)
                        bool wanted = true;
                        if (only != null) { try { wanted = only.IsMatch(line); } catch (RegexMatchTimeoutException) { wanted = false; } }
                        if (!wanted || line.Trim().Length == 0) { if (row != null) blanks++; else writer.Write('\n'); continue; }
                        Match m;
                        try { m = rx.Match(line); } catch (RegexMatchTimeoutException) { m = Match.Empty; }
                        if (m.Success)
                        {
                            Close();
                            row = [.. names.Select(n => m.Groups[n].Value.Trim())];
                        }
                        else if (row != null)
                        {
                            // (The lines a row keeps are counted as before, so that the rows after it keep their lines.)
                            if (carried.Length + line.Length <= MostCarried) carried.Append('\n', blanks + 1).Append(line);
                            else { carried.Append('\n', blanks + 1); left++; }
                            blanks = 0;
                        }
                        else
                        {
                            // (Before the first row: a row of its own, the line in its last column.)
                            var alone = new string[names.Length];
                            Array.Fill(alone, "");
                            alone[^1] = line;
                            Write(alone);
                        }
                    }
                    Close();
                }
            }
            catch { Delete(csv); throw; }
            lock (Known)
            {
                if (Known.TryGetValue(path, out var before) && before.Csv != csv) Delete(before.Csv);
                Known[path] = new Made(csv, info.Length, info.LastWriteTimeUtc, pattern, lines);
            }
            return csv;
        }
    }

    /// <summary>
    /// Whether a file looks like a log written as text: most of its first lines (that are not empty) start with a time,
    /// and few of those have an object of JSON straight after the time and a level (as a robot's log has).
    /// </summary>
    public static bool LooksLikeTextLog(string path)
    {
        int seen = 0, timed = 0, robot = 0;
        foreach (var line in Lines(path))
        {
            if (line.Trim().Length == 0) continue;
            if (++seen > 2000) break;
            var m = Stamp.Match(line);
            if (!m.Success) continue;
            timed++;
            var after = line[m.Length..].TrimStart();
            if (after.StartsWith('{') || after.Split(' ', 2) is [_, var more] && more.TrimStart().StartsWith('{')) robot++;
        }
        return seen > 0 && timed * 10 >= seen * 3 && robot * 2 < timed;
    }

    /// <summary>Every line of the file, in its own encoding (for the kinds of lines a log has).</summary>
    public static IEnumerable<string> AllLines(string path) => Lines(path);

    // Every line of the file (the empty ones too: a row keeps its line), in its own encoding. Every so many lines, how
    // far into the file it has got (bytes read, of how many) is told, and whether to stop is asked.
    static IEnumerable<string> Lines(string path, Action<long, long>? along = null, CancellationToken stop = default)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan);
        var head = new byte[(int)Math.Min(stream.Length, 1 << 20)];
        int read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        var encoding = CsvFile.EncodingOfText(head.AsSpan(0, read));
        stream.Position = 0;
        using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: true, 1 << 16);
        long length = stream.Length;
        for (int n = 1; reader.ReadLine() is { } line; n++)
        {
            if ((n & 0x3FFF) == 0)
            {
                stop.ThrowIfCancellationRequested();
                along?.Invoke(stream.Position, length);
            }
            yield return line.TrimEnd();
        }
    }

    // A time at the start of a line, as logs write it, and a level in brackets after it.
    static readonly Regex Stamp = new(@"^\[?((?:\d{4}-\d{2}-\d{2}[ T])?\d{2}:\d{2}(?::\d{2}(?:[.,]\d{1,7})?)?)\]?\s+(\[?(?:TRACE|DEBUG|INFO|NOTICE|WARN|WARNING|ERROR|FATAL|CRITICAL)\]?)?", RegexOptions.IgnoreCase);

    /// <summary>
    /// For a text file that is no table as it stands (no commas, no tabs, no rows of JSON): its first lines, and a
    /// pattern to start from when its lines begin with a time (and a level). Null: it does not look like a log.
    /// </summary>
    public static (string[] Lines, string? Pattern) Guess(string path)
    {
        var lines = Lines(path).Where(l => l.Trim().Length > 0).Take(8).ToArray();
        // (Of a log whose lines with a time stand among many without, such as bodies of answers: the lines with a time.)
        var sample = Lines(path).Where(l => l.Trim().Length > 0).Take(2000).ToList();
        var timedLines = sample.Where(l => Stamp.IsMatch(l)).Take(8).ToArray();
        if (timedLines.Length == 0) return (lines, null);
        if (lines.Count(l => Stamp.IsMatch(l)) * 2 < lines.Length) lines = timedLines;
        int timed = lines.Count(l => Stamp.IsMatch(l));
        bool level = lines.Count(l => Stamp.Match(l) is { Success: true } m && m.Groups[2].Success) * 2 >= timed;
        // (A time without a day: the day is then in the name of the file or its folder, `stem()`, `folder()`.)
        bool dated = lines.Any(l => Regex.IsMatch(l, @"^\[?\d{4}-\d{2}-\d{2}"));
        string time = dated ? @"(?<時刻>\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}:\d{2}(?:[.,]\d+)?)" : @"(?<時刻>\d{2}:\d{2}:\d{2}(?:[.,]\d+)?)";
        bool bracketed = lines.Any(l => l.StartsWith('['));
        string start = bracketed ? @"^\[" + time + @"\]" : "^" + time;
        return (lines, level ? start + @"\s+\[?(?<重さ>[A-Za-z]+)\]?\s+(?<内容>.*)$" : start + @"\s+(?<内容>.*)$");
    }
}
