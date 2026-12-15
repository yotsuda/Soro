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

    // An object's keys over the rows that have it: how many rows, how many keys in them all, and which (up to Named).
    internal sealed class Shape
    {
        public int Seen { get; set; }
        public long Keys { get; set; }
        public HashSet<string> Names { get; set; } = new(StringComparer.Ordinal);
    }

    // What a file's rows have: the names of the columns in the order they first come, and the shape of each object
    // in them, by the name it is a column of (`message_usage`).
    sealed record Fields(string[] Keys, Dictionary<string, Shape> Objects);

    sealed record Seen(long Length, DateTime Written, Fields? Fields, string? Failed = null);

    // The keys of each file, as it stood when they were asked for: a file read with others is asked for the keys of all.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Seen> KeysOf = new(StringComparer.OrdinalIgnoreCase);

    // The names of an object kept, at most: enough to tell a record from a dictionary.
    const int Named = 256;

    /// <summary>
    /// An object is a dictionary, its keys data and not the names of columns, when the rows have more than this many
    /// keys of it in all, and each row few of them (fewer than a quarter): the ids of `wireToolInputs`, a key for each
    /// tool call, were 230,000 columns. Such an object is one column, the text of its JSON, as an array is.
    /// DESIGN.md §11.237.
    /// </summary>
    public const int MostKeysOfARecord = 64;

    /// <summary>
    /// The rows of a file of JSON as a CSV file (UTF-8, commas, the keys as its first line). Made once for the file as
    /// it stands (and kept: see MadeFiles), and again when the file has changed. InvalidDataException when the file
    /// holds no object.
    /// <para>
    /// <paramref name="together"/>: the files it is read with as one table (`from logs/*.log`). Then each has the
    /// columns of them all, in the same order (the keys as they first come, file after file), so that their rows
    /// stand under the same names; a file gets the columns again when another of them has gained a key. Whether an
    /// object is a dictionary is told by them all, so that it is one in each.
    /// </para>
    /// </summary>
    /// <para><paramref name="each"/>: the column of an array whose items are each a row (`each message_content`), the rest of
    /// the row with each; an item's keys are columns of its name (`message_content_type`), as of an object. A row whose
    /// array is empty, or that has none, is one row with it empty. DESIGN.md §11.240.</para>
    public static string Csv(string path, IReadOnlyList<string>? together = null, string? each = null)
    {
        path = Path.GetFullPath(path);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException($"No file at {path}.", path);
        var all = new List<Fields>();
        foreach (var file in together is not { Count: > 1 } ? [path] : together.Select(Path.GetFullPath).Where(Is))
        {
            // (Another file that cannot be read is said when it is read itself, once: not by each of the others, who then
            // were not read either. DESIGN.md §11.237.)
            try { all.Add(Keys(file, each)); }
            catch (InvalidDataException) when (!string.Equals(file, path, StringComparison.OrdinalIgnoreCase)) { }
        }
        // (Of files read together, worked out once for them all while none has changed: each of 428 files is asked.)
        Together? made = null;
        if (together is { Count: > 1 })
            lock (Worked)
                if (Worked.TryGetValue(together, out var before) && before.Each == each && before.Of.SequenceEqual(all, ReferenceEqualityComparer.Instance)) made = before;
        if (made == null)
        {
            var maps = Dictionaries(all);
            var columns = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in all.SelectMany(f => f.Keys))
            {
                var column = maps.FirstOrDefault(m => key == m || key.StartsWith(m + "_", StringComparison.Ordinal)) ?? key;
                if (seen.Add(column)) columns.Add(column);
            }
            if (each != null && !all.Any(f => f.Keys.Any(k => k == each || k.StartsWith(each + "_", StringComparison.Ordinal))))
                throw new InvalidDataException($"`each {each}`: the rows of {Path.GetFileName(path)}{(all.Count > 1 ? " and the files read with it" : "")} have no column {each} (the arrays of a row are columns as its keys are: `message_content`, for message.content)");
            made = new Together(all, columns, maps, each);
            if (together is { Count: > 1 }) lock (Worked) Worked.AddOrUpdate(together, made);
        }
        // (Its columns are what it is made as: read by itself and read with others, a file is made twice, each kept. And
        // `laid`: made with its Layout beside it, DESIGN.md §11.239.)
        return MadeFiles.Of(info, "json", "laid\n" + (each != null ? $"each {each}\n" : "") + string.Join("\n", made.Columns), ".csv", csv => Write(path, csv, made.Columns, made.Maps, each));
    }

    sealed record Together(List<Fields> Of, List<string> Columns, HashSet<string> Maps, string? Each);

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<string>, Together> Worked = new();

    // The objects that are dictionaries, of the files' rows together: none inside another.
    static HashSet<string> Dictionaries(List<Fields> files)
    {
        var shapes = new Dictionary<string, Shape>(StringComparer.Ordinal);
        foreach (var (name, shape) in files.SelectMany(f => f.Objects))
        {
            if (!shapes.TryGetValue(name, out var all)) shapes[name] = all = new Shape();
            all.Seen += shape.Seen;
            all.Keys += shape.Keys;
            foreach (var n in shape.Names) if (all.Names.Count < Named) all.Names.Add(n);
        }
        var maps = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, shape) in shapes.OrderBy(s => s.Key.Length))
            if (shape.Names.Count > MostKeysOfARecord && shape.Seen > 0 && shape.Names.Count > 4.0 * shape.Keys / shape.Seen
                && !maps.Any(m => name.StartsWith(m + "_", StringComparison.Ordinal)))
                maps.Add(name);
        return maps;
    }

    /// <summary>Whether what <see cref="Csv"/> made of a file is still the file as it stands on the disk.</summary>
    public static bool IsCurrent(string path, string csv) => MadeFiles.IsOf(Path.GetFullPath(path), csv);

    // The keys of a file, in the order they first come, and the shapes of its objects: gathered once for the file as it
    // stands (and kept, as JSON: a server that starts again does not read each file of a table through for them).
    static Fields Keys(string path, string? each)
    {
        var info = new FileInfo(path);
        // (Of the rows of each item of an array, the keys of the items: gathered and kept apart.)
        string kept_as = each == null ? path : $"{path}\0{each}";
        if (KeysOf.TryGetValue(kept_as, out var seen) && seen.Length == info.Length && seen.Written == info.LastWriteTimeUtc)
            return seen.Failed is { } why ? throw new InvalidDataException(why) : seen.Fields!;
        string kept;
        // (What could not be read is kept too: a text among 400 files of JSON was read through again for each of them.)
        try { kept = MadeFiles.Of(info, "fields", each ?? "", ".fields", Gather); }
        catch (InvalidDataException e) { KeysOf[kept_as] = new Seen(info.Length, info.LastWriteTimeUtc, null, e.Message); throw; }
        var fields = JsonSerializer.Deserialize<Fields>(File.ReadAllBytes(kept))!;
        KeysOf[kept_as] = new Seen(info.Length, info.LastWriteTimeUtc, fields);
        return fields;

        void Gather(string file)
        {
            var keys = new List<string>();
            var known = new HashSet<string>(StringComparer.Ordinal);
            var objects = new Dictionary<string, Shape>(StringComparer.Ordinal);
            int rows = 0;
            foreach (var (row, _) in Rows(path, null, objects, each))
            {
                rows++;
                foreach (var (name, _) in row)
                    if (known.Add(name)) keys.Add(name);
            }
            // (A file with no rows at all, empty or blank or `[]`, is a file of no rows: an empty session's log among 428 was
            // said to hold none 428 times, and the table had no rows. A text, every line of it no object, is not JSON.
            // DESIGN.md §11.237.)
            if (rows > 0 && keys.All(c => c == LineColumn))
                throw new InvalidDataException($"{Path.GetFileName(path)} holds no rows of JSON: Soro reads lines that each hold one object ({{\"key\": …}}), or in a .json file one array of objects.");
            File.WriteAllBytes(file, JsonSerializer.SerializeToUtf8Bytes(new Fields([.. keys], objects)));
        }
    }

    // The file is gone over twice: once for the keys (the columns: see Keys), once here to write the rows.
    static void Write(string path, string csv, List<string> columns, IReadOnlySet<string> maps, string? each)
    {
        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < columns.Count; c++) places[columns[c]] = c;

        using var stream = new FileStream(csv, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete, 1 << 20);
        using var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16) { NewLine = "\n" };
        var cells = new string?[columns.Count];
        // (The line of the CSV each row starts on, and the line of the file it was read from: a cell of several lines, a
        // stack trace, a message, takes lines of the CSV the file's line has not, and a blank line of the file is no row.
        // A row was said at db.jsonl:102 that was written on its line 53. DESIGN.md §11.239.)
        int csvLine = 0;
        var starts = new List<int>();
        var sources = new List<int>();
        bool same = true;
        void Line()
        {
            for (int c = 0; c < cells.Length; c++)
            {
                if (c > 0) writer.Write(',');
                Field(writer, cells[c]);
                if (cells[c] is { } text) csvLine += text.AsSpan().Count('\n');
            }
            writer.Write('\n');
            csvLine++;
        }
        for (int c = 0; c < cells.Length; c++) cells[c] = columns[c];
        Line();
        foreach (var (row, line) in Rows(path, maps, null, each))
        {
            Array.Clear(cells);
            // (A key that was not there when the keys were gathered, in a file written on meanwhile, waits for the next reading.)
            foreach (var (name, value) in row)
                if (places.TryGetValue(name, out int place)) cells[place] = value;
            starts.Add(csvLine);
            sources.Add(line);
            same &= csvLine == line && line == starts.Count;
            Line();
        }
        writer.Flush();
        // (Where they are the same, as of a file whose lines are each a row and whose cells keep to a line, nothing.)
        if (!same) File.WriteAllText(csv + MadeFiles.Beside, $"json\n{string.Join(',', sources)}\n{string.Join(',', starts)}\n");
    }

    /// <summary>
    /// The rows of a CSV made of a file of JSON, set out: the line of the file each row was read from (from 1; of an array
    /// in a .json file, its place in it), and the line of the CSV it starts on (from 0, the line of names 0). Of a CSV
    /// whose lines are the file's, none.
    /// </summary>
    public sealed record Layout(int[] Source, int[] Starts)
    {
        /// <summary>The line of the file the row that starts on that line of the CSV was read from; -1: no row starts there.</summary>
        public int Place(int csvLine) => Array.BinarySearch(Starts, csvLine) is >= 0 and var k ? Source[k] : -1;

        /// <summary>The row (from 0) read from that line of the file, the first of them; -1: none.</summary>
        public int Row(int place)
        {
            int k = Array.BinarySearch(Source, place);
            if (k < 0) return -1;
            while (k > 0 && Source[k - 1] == place) k--;
            return k;
        }

        /// <summary>The line of the CSV the row read from that line of the file starts on; -1: none.</summary>
        public int Line(int place) => Row(place) is >= 0 and var k ? Starts[k] : -1;
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Written, Layout? Layout)> Layouts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How the CSV made of a file of JSON was set out; null: it is none, or its lines are the file's.</summary>
    public static Layout? Laid(string csv)
    {
        if (!csv.StartsWith(MadeFiles.Root, StringComparison.OrdinalIgnoreCase)) return null;
        DateTime written;
        try { written = File.GetLastWriteTimeUtc(csv); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        if (Layouts.TryGetValue(csv, out var kept) && kept.Written == written) return kept.Layout;
        Layout? layout = null;
        try
        {
            if (File.Exists(csv + MadeFiles.Beside) && File.ReadAllLines(csv + MadeFiles.Beside) is ["json", var sources, var starts, ..])
                layout = new Layout(Numbers(sources), Numbers(starts));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { }
        Layouts[csv] = (written, layout);
        return layout;

        static int[] Numbers(string line) => line.Length == 0 ? [] : [.. line.Split(',').Select(s => int.Parse(s, System.Globalization.CultureInfo.InvariantCulture))];
    }

    /// <summary>The CSV a table read a file of JSON from, alone: of its own grid.</summary>
    public static Layout? LaidAlone(string path) => Is(path) && File.Exists(path) ? Laid(Csv(path)) : null;

    static void Field(TextWriter writer, string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (text.AsSpan().IndexOfAny(",\"\r\n") < 0 && text[0] != ' ' && text[^1] != ' ') { writer.Write(text); return; }
        writer.Write('"');
        writer.Write(text.Replace("\"", "\"\""));
        writer.Write('"');
    }

    // The rows of the file, each as the columns it has and what they hold. (The list is used again for every row.)
    // `maps`: the objects that are dictionaries, each a column of the text of its JSON. `objects`: the shape of each
    // object is told there as the rows are read.
    static IEnumerable<(List<(string Name, string Value)> Cells, int Line)> Rows(string path, IReadOnlySet<string>? maps, Dictionary<string, Shape>? objects, string? each = null)
    {
        var row = new List<(string, string)>();
        var item = new List<(string, string)>();
        int at = 0;
        // `each`: the row once for each item of the array in that column, the item in its place (DESIGN.md §11.240).
        IEnumerable<List<(string Name, string Value)>> Items(List<(string Name, string Value)> whole)
        {
            int place = each == null ? -1 : whole.FindIndex(c => c.Name == each);
            JsonDocument? array = null;
            if (place >= 0 && whole[place].Value.StartsWith('['))
                try { array = JsonDocument.Parse(whole[place].Value); } catch (JsonException) { }
            if (array == null || array.RootElement.GetArrayLength() == 0)
            {
                // (No array, or an empty one: the row as it is, its column empty.)
                if (place >= 0 && array != null) whole.RemoveAt(place);
                array?.Dispose();
                yield return whole;
                yield break;
            }
            using (array)
                foreach (var one in array.RootElement.EnumerateArray())
                {
                    item.Clear();
                    for (int c = 0; c < whole.Count; c++) if (c != place) item.Add(whole[c]);
                    switch (one.ValueKind)
                    {
                        case JsonValueKind.Object:
                            if (objects != null)
                            {
                                if (!objects.TryGetValue(each!, out var shape)) objects[each!] = shape = new Shape();
                                shape.Seen++;
                                foreach (var inner in one.EnumerateObject()) { shape.Keys++; if (shape.Names.Count < Named) shape.Names.Add(Name(inner.Name)); }
                            }
                            if (maps?.Contains(each!) == true) item.Add((each!, one.GetRawText()));
                            else Flatten(one, each + "_", item, maps, objects);
                            break;
                        case JsonValueKind.String: item.Add((each!, one.GetString() ?? "")); break;
                        case JsonValueKind.Null: break;
                        default: item.Add((each!, one.GetRawText())); break;
                    }
                    yield return item;
                }
        }
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan);
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && StartsWithArray(stream))
        {
            IEnumerable<JsonElement> items;
            try { items = JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(stream).ToBlockingEnumerable(); }
            catch (JsonException e) { throw Unreadable(path, e); }
            using var listed = items.GetEnumerator();
            while (true)
            {
                try { if (!listed.MoveNext()) break; }
                catch (JsonException e) { throw Unreadable(path, e); }
                row.Clear();
                if (listed.Current.ValueKind == JsonValueKind.Object) Flatten(listed.Current, "", row, maps, objects);
                else row.Add((LineColumn, listed.Current.GetRawText()));
                at++;
                foreach (var one in Items(row)) yield return (one, at);
            }
            yield break;
        }
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, 1 << 16);
        while (reader.ReadLine() is { } line)
        {
            at++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            row.Clear();
            int open = line.IndexOf('{');
            JsonDocument? read = null;
            if (open >= 0)
                try { read = JsonDocument.Parse(line.AsMemory(open)); }
                catch (JsonException) { }
            if (read == null) row.Add((LineColumn, line));
            else using (read) Flatten(read.RootElement, "", row, maps, objects);
            foreach (var one in Items(row)) yield return (one, at);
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

    static void Flatten(JsonElement element, string prefix, List<(string, string)> row, IReadOnlySet<string>? maps, Dictionary<string, Shape>? objects)
    {
        foreach (var member in element.EnumerateObject())
        {
            var name = prefix + Name(member.Name);
            switch (member.Value.ValueKind)
            {
                case JsonValueKind.Object when maps?.Contains(name) == true: row.Add((name, member.Value.GetRawText())); break;
                case JsonValueKind.Object:
                    if (objects != null)
                    {
                        if (!objects.TryGetValue(name, out var shape)) objects[name] = shape = new Shape();
                        shape.Seen++;
                        foreach (var inner in member.Value.EnumerateObject())
                        {
                            shape.Keys++;
                            if (shape.Names.Count < Named) shape.Names.Add(Name(inner.Name));
                        }
                    }
                    Flatten(member.Value, name + "_", row, maps, objects);
                    break;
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
