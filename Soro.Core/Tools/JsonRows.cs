using System.Text;
using System.Text.Json;

namespace Soro;

/// <summary>
/// A file of JSON read as a table: each object of it is a row, and its keys are the columns. It is for reading:
/// nothing is written back to such a file.
///
/// Two forms are read. Lines, each with one object (JSON Lines; the log of a robot of UiPath, where the time and the
/// level stand before the object: what stands before the first `{` of a line is left out). And, in a file that ends
/// with .json, one array of objects (`[ {…}, {…} ]`).
///
/// The rows are set out as a CSV file in the temp folder, and everything that reads a CSV file reads that: the grid
/// with its filters and its sort, a book, an export. A key inside an object is a column named with both
/// (`activityInfo_name`: a name a book can write); an array is the text of its JSON. A line that holds no object is
/// kept in a column of its own (`_line`).
/// </summary>
public static class JsonRows
{
    /// <summary>How the name of a file that may hold rows of JSON ends.</summary>
    public static readonly IReadOnlyList<string> Endings = [".jsonl", ".ndjson", ".json", ".log"];

    public static bool Is(string path) => Endings.Any(end => path.EndsWith(end, StringComparison.OrdinalIgnoreCase));

    /// <summary>The file a table is read from: the file itself, or for rows of JSON the CSV made of them.</summary>
    public static string Data(string path) => Is(path) ? Csv(path) : path;

    /// <summary>Whether a line of text holds an object of JSON (after what may stand before it, as in a log).</summary>
    public static bool HoldsObject(string line)
    {
        int open = line.IndexOf('{');
        if (open < 0) return false;
        try { using var read = JsonDocument.Parse(line.AsMemory(open)); return read.RootElement.ValueKind == JsonValueKind.Object; }
        catch (JsonException) { return false; }
    }

    /// <summary>What is said when something would write to a file of JSON.</summary>
    public static string ReadOnly(string table) => $"The rows of '{table}' are read from a file of JSON, which Soro reads and does not write. Nothing was changed.";

    public const string ReadOnlyFile = "A file of JSON is shown as a table to be read: Soro does not write to it. Nothing was changed.";

    /// <summary>The column a line that holds no object is kept in.</summary>
    public const string LineColumn = "_line";

    const string Prefix = "soro-rows-";

    sealed record Made(string Csv, long Length, DateTime Written, string Columns);
    sealed record Seen(long Length, DateTime Written, string[] Keys);

    // What was made of a file: read by itself, and read together with others (two places, so that a grid of the file
    // and a book that reads it with others do not undo each other's).
    static readonly Dictionary<string, Made> Known = new(StringComparer.OrdinalIgnoreCase);
    // What was made of a file as it was before: something may still be reading it, so it is deleted one change later.
    static readonly Dictionary<string, string> Before = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, Seen> KeysOf = new(StringComparer.OrdinalIgnoreCase);

    static JsonRows() => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
    {
        lock (Known)
            foreach (var file in Known.Values.Select(m => m.Csv).Concat(Before.Values).ToList()) Delete(file);
    };

    static void Delete(string file)
    {
        try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// The rows of a file of JSON as a CSV file (UTF-8, commas, the keys as its first line). Made once for the file as
    /// it stands, and again when the file has changed. InvalidDataException when the file holds no object.
    /// <para>
    /// <paramref name="together"/>: the files it is read with as one table (`from logs/*.log`). Then each has the
    /// columns of them all, in the same order (the keys as they first come, file after file), so that their rows
    /// stand under the same names; a file gets the columns again when another of them has gained a key.
    /// </para>
    /// </summary>
    public static string Csv(string path, IReadOnlyList<string>? together = null)
    {
        path = Path.GetFullPath(path);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException($"No file at {path}.", path);
        lock (Known)
        {
            bool alone = together is not { Count: > 1 };
            var columns = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in alone ? [path] : together!.Select(Path.GetFullPath).Where(Is))
                foreach (var key in Keys(file))
                    if (seen.Add(key)) columns.Add(key);
            string place = alone ? path : path + "\n", said = string.Join("\n", columns);
            if (Known.TryGetValue(place, out var made) && made.Length == info.Length && made.Written == info.LastWriteTimeUtc && made.Columns == said && File.Exists(made.Csv)) return made.Csv;
            var csv = Path.Combine(Path.GetTempPath(), $"{Prefix}{Environment.ProcessId}-{Guid.NewGuid():N}.csv");
            try { Write(path, csv, columns); }
            catch { Delete(csv); throw; }
            if (Before.Remove(place, out var old)) Delete(old);
            if (made != null) Before[place] = made.Csv;
            Known[place] = new Made(csv, info.Length, info.LastWriteTimeUtc, said);
            return csv;
        }
    }

    /// <summary>Whether what <see cref="Csv"/> made of a file is still the file as it stands on the disk.</summary>
    public static bool IsCurrent(string path, string csv)
    {
        path = Path.GetFullPath(path);
        var info = new FileInfo(path);
        lock (Known) return Known.TryGetValue(path, out var made) && made.Csv == csv && info.Exists && made.Length == info.Length && made.Written == info.LastWriteTimeUtc;
    }

    // The keys of a file, in the order they first come: gathered once for the file as it stands.
    static string[] Keys(string path)
    {
        var info = new FileInfo(path);
        if (KeysOf.TryGetValue(path, out var seen) && seen.Length == info.Length && seen.Written == info.LastWriteTimeUtc) return seen.Keys;
        var keys = new List<string>();
        var known = new HashSet<string>(StringComparer.Ordinal);
        int rows = 0;
        foreach (var row in Rows(path))
        {
            rows++;
            foreach (var (name, _) in row)
                if (known.Add(name)) keys.Add(name);
        }
        if (rows == 0 || keys.All(c => c == LineColumn))
            throw new InvalidDataException($"{Path.GetFileName(path)} holds no rows of JSON: Soro reads lines that each hold one object ({{\"key\": …}}), or in a .json file one array of objects.");
        KeysOf[path] = new Seen(info.Length, info.LastWriteTimeUtc, [.. keys]);
        return [.. keys];
    }

    /// <summary>
    /// Deletes what processes that are no more left in the temp folder (each about as large as the file it was made
    /// of). Called when a server starts. Answers with how many were deleted.
    /// </summary>
    public static int SweepLeftovers()
    {
        int deleted = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(Path.GetTempPath(), Prefix + "*.csv"))
            {
                var parts = Path.GetFileNameWithoutExtension(file)[Prefix.Length..].Split('-');
                if (parts.Length != 2 || !int.TryParse(parts[0], out int process) || process == Environment.ProcessId) continue;
                bool gone;
                try { using var owner = System.Diagnostics.Process.GetProcessById(process); gone = owner.HasExited; }
                catch (ArgumentException) { gone = true; }
                catch (InvalidOperationException) { gone = true; }
                if (!gone) continue;
                try { File.Delete(file); deleted++; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return deleted;
    }

    // The file is gone over twice: once for the keys (the columns: see Keys), once here to write the rows.
    static void Write(string path, string csv, List<string> columns)
    {
        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < columns.Count; c++) places[columns[c]] = c;

        using var stream = new FileStream(csv, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete, 1 << 20);
        using var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16) { NewLine = "\n" };
        var cells = new string?[columns.Count];
        void Line()
        {
            for (int c = 0; c < cells.Length; c++)
            {
                if (c > 0) writer.Write(',');
                Field(writer, cells[c]);
            }
            writer.Write('\n');
        }
        for (int c = 0; c < cells.Length; c++) cells[c] = columns[c];
        Line();
        foreach (var row in Rows(path))
        {
            Array.Clear(cells);
            // (A key that was not there when the keys were gathered, in a file written on meanwhile, waits for the next reading.)
            foreach (var (name, value) in row)
                if (places.TryGetValue(name, out int place)) cells[place] = value;
            Line();
        }
    }

    static void Field(TextWriter writer, string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (text.AsSpan().IndexOfAny(",\"\r\n") < 0 && text[0] != ' ' && text[^1] != ' ') { writer.Write(text); return; }
        writer.Write('"');
        writer.Write(text.Replace("\"", "\"\""));
        writer.Write('"');
    }

    // The rows of the file, each as the columns it has and what they hold. (The list is used again for every row.)
    static IEnumerable<List<(string Name, string Value)>> Rows(string path)
    {
        var row = new List<(string, string)>();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan);
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && StartsWithArray(stream))
        {
            IEnumerable<JsonElement> items;
            try { items = JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(stream).ToBlockingEnumerable(); }
            catch (JsonException e) { throw Unreadable(path, e); }
            using var each = items.GetEnumerator();
            while (true)
            {
                try { if (!each.MoveNext()) break; }
                catch (JsonException e) { throw Unreadable(path, e); }
                row.Clear();
                if (each.Current.ValueKind == JsonValueKind.Object) Flatten(each.Current, "", row);
                else row.Add((LineColumn, each.Current.GetRawText()));
                yield return row;
            }
            yield break;
        }
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, 1 << 16);
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            row.Clear();
            int open = line.IndexOf('{');
            JsonDocument? read = null;
            if (open >= 0)
                try { read = JsonDocument.Parse(line.AsMemory(open)); }
                catch (JsonException) { }
            if (read == null) row.Add((LineColumn, line));
            else using (read) Flatten(read.RootElement, "", row);
            yield return row;
        }
    }

    static InvalidDataException Unreadable(string path, JsonException e) =>
        new($"{Path.GetFileName(path)} cannot be read as JSON: {e.Message}");

    static bool StartsWithArray(FileStream stream)
    {
        int b;
        long at = 0;
        // (A mark of the byte order, and blanks, may stand before it.)
        while ((b = stream.ReadByte()) >= 0 && at++ < 4096 && b is 0xEF or 0xBB or 0xBF or ' ' or '\t' or '\r' or '\n') { }
        stream.Position = 0;
        return b == '[';
    }

    static void Flatten(JsonElement element, string prefix, List<(string, string)> row)
    {
        foreach (var member in element.EnumerateObject())
        {
            var name = prefix + Name(member.Name);
            switch (member.Value.ValueKind)
            {
                case JsonValueKind.Object: Flatten(member.Value, name + "_", row); break;
                case JsonValueKind.String: row.Add((name, member.Value.GetString() ?? "")); break;
                case JsonValueKind.Null: row.Add((name, "")); break;
                case JsonValueKind.True: row.Add((name, "true")); break;
                case JsonValueKind.False: row.Add((name, "false")); break;
                default: row.Add((name, member.Value.GetRawText())); break;
            }
        }
    }

    // A key as the name of a column: what a book cannot write in a name becomes `_`.
    static string Name(string key)
    {
        if (key.Length == 0) return "_";
        if (Syntax.Lexer.IsName(key)) return key;
        var name = new StringBuilder(key.Length + 1);
        foreach (char c in key) name.Append(Syntax.Lexer.IsNameChar(c) ? c : '_');
        if (!Syntax.Lexer.IsNameStart(name[0])) name.Insert(0, '_');
        return name.ToString();
    }
}
