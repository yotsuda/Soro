using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Soro;

/// <summary>
/// A log of Windows events (`.evtx`, what Event Viewer saves and `wevtutil epl` writes) read as the table it holds, as a
/// `.gz` is read as the file it holds (DESIGN.md §11.324): `from "System.evtx"`, `from "logs/*.evtx"`. Read here, of its
/// bytes, on any machine: what Windows itself would read it with (EventLogReader) runs on Windows alone, and puts the
/// message of an event together of the programs installed on the machine that reads it, so that one book read on two
/// machines said two things. What an event holds is said instead, each value a column of its own by its name.
///
/// A row an event, in the order of their numbers (`EventRecordID`, a row's place: `System.evtx:12345`); the columns those
/// Get-WinEvent names (TimeCreated, Id, Level, ProviderName, LogName, MachineName, RecordId, ProcessId, ThreadId, UserId,
/// Task, Opcode, Keywords, Version, Qualifiers, ActivityId, RelatedActivityId), then the values of EventData by their
/// names (`param1`, `TargetUserName`; one without a name `Data1`, `Data2`, …; one whose name is taken `Data_ProcessId`), and
/// of UserData by the names of its innermost elements. It is written once into the folder it is unpacked into
/// (<see cref="Packed"/>), as a CSV with the places beside it, as a table of a database is.
///
/// The format: a header of 4,096 bytes, then chunks of 64 KiB, each of records whose events are written in binary XML
/// with templates the chunk keeps. A chunk or a record that cannot be read is left out, and so said (a log copied while it
/// was written ends in one).
/// </summary>
public static class Evtx
{
    /// <summary>Whether a file is read as a log of Windows events, by its name.</summary>
    public static bool Is(string name) => name.EndsWith(".evtx", StringComparison.OrdinalIgnoreCase);

    /// <summary>Of a log not written whole: how many records could not be read, beside the file it was written to.</summary>
    internal const string Skipped = ".skipped";

    const int ChunkSize = 0x10000;
    // (By their names, case aside: `ProcessID` of an event's data is the column `ProcessId` would be, and a table's two
    // columns of one name but for its case are one name to a person, and to Excel.)
    static bool IsNamed(string name) => Named.Contains(name, StringComparer.OrdinalIgnoreCase);
    /// <summary>Whether a column of the table a log is read as holds numbers that are codes, not amounts (an event's number, its record's, a process's).</summary>
    internal static bool IsCode(string column) => column is "Id" or "RecordId" or "ProcessId" or "ThreadId" or "Task" or "Opcode" or "Version" or "Qualifiers";

    static readonly string[] Named =["TimeCreated", "Id", "Level", "ProviderName", "LogName", "MachineName", "RecordId", "ProcessId", "ThreadId", "UserId", "Task", "Opcode", "Keywords", "Version", "Qualifiers", "ActivityId", "RelatedActivityId"];

    /// <summary>The table a log holds, written once. InvalidDataException: it is no log of Windows events.</summary>
    public static FileInfo Table(FileInfo evtx)
    {
        var target = Path.Combine(Packed.Unpacked(evtx), Path.GetFileNameWithoutExtension(evtx.Name) + ".csv");
        Packed.Unpack(target, -1, temp => Write(evtx, temp, target, null));
        return new FileInfo(target);
    }

    /// <summary>
    /// Of a log read with others as one table (`from "*.evtx"`), the table it holds with the columns of them all, in one
    /// order: as rows of JSON are (<see cref="JsonRows.Csv"/>). Logs of other events have other columns: System and
    /// Application, read together, were refused as files of other columns (SR221). Null: it has those columns already,
    /// or <paramref name="csv"/> is no table of a log of events.
    /// </summary>
    /// <param name="csv">The table one log was written into (<see cref="Table"/>).</param>
    /// <param name="files">Those of the table it is read with.</param>
    internal static string? Together(string csv, IReadOnlyList<string> files)
    {
        if (files.Count < 2 || !Is(Packed.Shown(csv))) return null;
        var heads = files.Where(f => Is(Packed.Shown(f))).Select(f => Sheets.Laid(f)?.Names ?? []).ToList();
        if (heads.Count < 2) return null;
        // (As one log's are: those every event has first, in their order, then the others as they are first met, log after log.)
        var names = new List<string>(Named.Where(n => heads.Any(h => h.Contains(n, StringComparer.OrdinalIgnoreCase))));
        var seen = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        foreach (var head in heads)
            foreach (var name in head)
                if (!IsNamed(name) && seen.Add(name)) names.Add(name);
        if ((Sheets.Laid(csv)?.Names ?? []).SequenceEqual(names, StringComparer.OrdinalIgnoreCase)) return null;
        var evtx = new FileInfo(Packed.Shown(csv));
        return MadeFiles.Of(evtx, "evtx", "together\n" + string.Join("\n", names), ".csv", made => Write(evtx, made, null, names));
    }

    // ---- reading ----

    /// <summary>The events of a log, each its columns by name, in the order of their numbers; and how many records could not be read.</summary>
    internal static (List<Dictionary<string, string>> Events, int Skipped) Read(Stream file, string name)
    {
        var header = new byte[4096];
        if (file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < 8 || Encoding.ASCII.GetString(header, 0, 8) != "ElfFile\0")
            throw new InvalidDataException($"{name} is no log of Windows events (it does not begin as an .evtx does)");
        var events = new List<(long Number, Dictionary<string, string> Columns)>();
        int skipped = 0;
        var chunk = new byte[ChunkSize];
        // (Every chunk the file holds, not those its header counts: a log saved while it was written counts fewer.)
        while (file.ReadAtLeast(chunk, ChunkSize, throwOnEndOfStream: false) == ChunkSize)
        {
            if (Encoding.ASCII.GetString(chunk, 0, 8) != "ElfChnk\0") continue;
            var reader = new Chunk(chunk);
            int free = (int)BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(0x30));
            if (free is < 0x200 or > ChunkSize) free = ChunkSize;
            int at = 0x200;
            while (at + 24 <= free)
            {
                if (BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(at)) != 0x00002a2a) break;
                int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(at + 4));
                if (size < 28 || at + size > ChunkSize) { skipped++; break; }
                long number = (long)BinaryPrimitives.ReadUInt64LittleEndian(chunk.AsSpan(at + 8));
                long written = (long)BinaryPrimitives.ReadUInt64LittleEndian(chunk.AsSpan(at + 16));
                try
                {
                    int pos = at + 24;
                    var nodes = reader.Fragment(ref pos, at + size - 4);
                    var columns = Columns(reader.Made(nodes, []), number, written);
                    events.Add((number, columns));
                }
                catch (Exception e) when (e is InvalidDataException or ArgumentOutOfRangeException or IndexOutOfRangeException or ArgumentException) { skipped++; }
                at += size;
            }
        }
        // (A record kept in two chunks, as a log that wrapped around may: once.)
        var ordered = events.GroupBy(e => e.Number).Select(g => g.First()).OrderBy(e => e.Number).Select(e => e.Columns).ToList();
        return (ordered, skipped);
    }

    // What an event says, as the columns of its row.
    static Dictionary<string, string> Columns(List<Node> made, long number, long written)
    {
        var columns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var root = made.OfType<Element>().FirstOrDefault(e => e.Name == "Event") ?? throw new InvalidDataException("no Event");
        if (root.Child("System") is { } system)
        {
            void Put(string column, string? value) { if (!string.IsNullOrEmpty(value)) columns[column] = value; }
            Put("TimeCreated", system.Child("TimeCreated")?.Attribute("SystemTime"));
            Put("Id", system.Child("EventID")?.Text());
            Put("Level", system.Child("Level")?.Text() is { } level ? LevelName(level) : null);
            Put("ProviderName", system.Child("Provider")?.Attribute("Name"));
            Put("LogName", system.Child("Channel")?.Text());
            Put("MachineName", system.Child("Computer")?.Text());
            Put("RecordId", system.Child("EventRecordID")?.Text());
            Put("ProcessId", system.Child("Execution")?.Attribute("ProcessID"));
            Put("ThreadId", system.Child("Execution")?.Attribute("ThreadID"));
            Put("UserId", system.Child("Security")?.Attribute("UserID"));
            Put("Task", system.Child("Task")?.Text());
            Put("Opcode", system.Child("Opcode")?.Text());
            Put("Keywords", system.Child("Keywords")?.Text());
            Put("Version", system.Child("Version")?.Text());
            Put("Qualifiers", system.Child("EventID")?.Attribute("Qualifiers"));
            Put("ActivityId", system.Child("Correlation")?.Attribute("ActivityID"));
            Put("RelatedActivityId", system.Child("Correlation")?.Attribute("RelatedActivityID"));
        }
        // (When the event does not say its time or number, the record does.)
        if (!columns.ContainsKey("TimeCreated") && written > 0) columns["TimeCreated"] = Time(written);
        if (!columns.ContainsKey("RecordId")) columns["RecordId"] = number.ToString(CultureInfo.InvariantCulture);
        void Data(string name, string value)
        {
            // (Nothing, or spaces alone: as the XML of the event is read, no value.)
            if (value.Trim().Length == 0) return;
            string column = IsNamed(name) ? "Data_" + name : name;
            // (Two of one name in one event: the second Data_2, as a table's columns of one name are told apart.)
            for (int n = 2; columns.ContainsKey(column); n++) column = $"{(IsNamed(name) ? "Data_" + name : name)}_{n}";
            columns[column] = value;
        }
        if (root.Child("EventData") is { } data)
        {
            int unnamed = 0;
            foreach (var item in data.Children.OfType<Element>())
            {
                if (item.Name == "Data") Data(item.Attribute("Name") is { Length: > 0 } dataName ? dataName : $"Data{++unnamed}", item.Text());
                else Leaves(item, Data);
            }
        }
        if (root.Child("UserData") is { } user)
            foreach (var item in user.Children.OfType<Element>()) Leaves(item, Data);
        return columns;

        // The innermost elements, each by its name.
        static void Leaves(Element e, Action<string, string> data)
        {
            var inner = e.Children.OfType<Element>().ToList();
            if (inner.Count == 0) { data(e.Name, e.Text()); return; }
            foreach (var child in inner) Leaves(child, data);
        }
    }

    // A level as `level()` writes the levels of every log, so that `where Level >= "Warn"` is said of these as of any:
    // Critical is Fatal, Warning Warn, Information (and 0, "LogAlways", which Event Viewer shows so) Info, Verbose Trace.
    static string LevelName(string level) => level switch
    {
        "0" or "4" => "Info",
        "1" => "Fatal",
        "2" => "Error",
        "3" => "Warn",
        "5" => "Trace",
        _ => level,
    };

    internal static string Time(long fileTime) =>
        fileTime is >= 0 and < 2650467743999999999 ? DateTime.FromFileTimeUtc(fileTime).ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture) : "";

    // ---- writing ----

    // `target`: where it will stand, to write beside it how many records could not be read (null: that is the log's own
    // table's to say). `columns`: those of the logs it is read with (null: its own).
    static void Write(FileInfo evtx, string csv, string? target, IReadOnlyList<string>? columns)
    {
        List<Dictionary<string, string>> events;
        int skipped;
        using (var file = new FileStream(evtx.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
            (events, skipped) = Read(file, evtx.Name);
        // The columns: those of every event first, then the others in the order they are first met.
        // (A log of no events: a table of no rows, its columns those every event has.)
        var names = new List<string>(columns ?? (events.Count == 0 ? Named : Named.Where(n => events.Any(e => e.ContainsKey(n)))));
        var seen = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        if (columns == null)
            foreach (var e in events)
                foreach (var key in e.Keys)
                    if (!IsNamed(key) && seen.Add(key)) names.Add(key);
        var places = new List<int>();
        bool placed = true, broken = false;
        var starts = new List<int> { 0 };
        int line = 1;
        using (var stream = new FileStream(csv, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete, 1 << 20))
        using (var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16) { NewLine = "\n" })
        {
            for (int c = 0; c < names.Count; c++)
            {
                if (c > 0) writer.Write(',');
                Sheets.Field(writer, names[c]);
            }
            writer.Write('\n');
            foreach (var e in events)
            {
                if (placed)
                {
                    if (e.TryGetValue("RecordId", out var id) && long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out long n) && n is >= 1 and <= int.MaxValue && (places.Count == 0 || n > places[^1])) places.Add((int)n);
                    else placed = false;
                }
                starts.Add(line);
                for (int c = 0; c < names.Count; c++)
                {
                    if (c > 0) writer.Write(',');
                    if (e.TryGetValue(names[c], out var value) && Cell(value) is { Length: > 0 } text)
                    {
                        Sheets.Field(writer, text);
                        foreach (char ch in text) if (ch == '\n') { line++; broken = true; }
                    }
                }
                writer.Write('\n');
                line++;
            }
        }
        // (Laid as a table of a database is: its line of names place 0, its rows by their numbers.)
        var beside = new StringBuilder("table 0 1 0 0 - -\n");
        beside.Append(broken ? string.Join(",", starts) : "").Append('\n');
        beside.Append(string.Join('\t', names)).Append('\n');
        beside.Append(placed ? string.Join(",", places) : "").Append('\n');
        File.WriteAllText(csv + MadeFiles.Beside, beside.ToString());
                // (Beside the file where it will stand, not the one written now: that is moved there, and this is read beside it.)
        if (target == null) return;
        if (skipped > 0) File.WriteAllText(target + Skipped, skipped.ToString(CultureInfo.InvariantCulture));
        else File.Delete(target + Skipped);
    }

    // A value as a cell holds it: without the NULs it ends with, any other control character but a tab and a break of a
    // line as U+FFFD (as a text of a database: §11.318).
    static string Cell(string s)
    {
        s = s.TrimEnd('\0');
        static bool Odd(char c) => c < ' ' && c is not ('\t' or '\n' or '\r');
        return !s.Any(Odd) ? s : string.Concat(s.Select(c => Odd(c) ? '�' : c));
    }

    // ---- binary XML ----

    internal abstract class Node;

    internal sealed class Element(string name) : Node
    {
        public string Name { get; } = name;
        public List<(string Name, List<Node> Value)> Attributes { get; } = [];
        public List<Node> Children { get; } = [];

        public Element? Child(string name) => Children.OfType<Element>().FirstOrDefault(c => c.Name == name);
        public string? Attribute(string name) => Attributes.FirstOrDefault(a => a.Name == name) is { Value: { } value } ? Joined(value) : null;
        public string Text() => Joined(Children);
        static string Joined(List<Node> nodes) => string.Concat(nodes.OfType<Value>().Select(v => v.Text));
    }

    internal sealed class Value(string text) : Node { public string Text { get; } = text; }

    // Of a template: where a value of the record goes (`Optional`: left out when it holds nothing).
    sealed class Substitution(int index, bool optional) : Node
    {
        public int Index { get; } = index;
        public bool Optional { get; } = optional;
    }

    // A template in a record: the template (its nodes) and the values put into it, each where it is in the chunk.
    sealed class Instance(List<Node> template, List<(int At, int Size, byte Type)> values) : Node
    {
        public List<Node> Template { get; } = template;
        public List<(int At, int Size, byte Type)> Values { get; } = values;
    }

    sealed class Chunk(byte[] bytes)
    {
        readonly Dictionary<int, List<Node>> _templates = [];
        readonly Dictionary<int, string> _names = [];

        int U8(int at) => bytes[at];
        int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at));
        int I32(int at) => checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at)));

        // A name: written where it is first used (its offset is where the offset ends), else at the offset it gives.
        string Name(ref int pos)
        {
            int at = I32(pos);
            pos += 4;
            if (at == pos) { var name = NameAt(at, out int length); pos += length; return name; }
            return NameAt(at, out _);
        }

        string NameAt(int at, out int length)
        {
            int count = U16(at + 6);
            length = 10 + 2 * count;
            if (at < 0 || at + length > bytes.Length) throw new InvalidDataException("a name out of the chunk");
            if (_names.TryGetValue(at, out var known)) return known;
            return _names[at] = Encoding.Unicode.GetString(bytes, at + 8, 2 * count);
        }

        /// <summary>The nodes of a fragment, from <paramref name="pos"/> up to its end (or <paramref name="end"/>).</summary>
        public List<Node> Fragment(ref int pos, int end)
        {
            var nodes = new List<Node>();
            while (pos < end)
            {
                int token = U8(pos);
                switch (token & 0xBF)
                {
                    case 0x00: pos++; return nodes;
                    case 0x0F: pos += 4; break;
                    case 0x01: nodes.Add(Open(ref pos)); break;
                    case 0x0C: nodes.Add(TemplateInstance(ref pos)); break;
                    default: if (Content(ref pos) is { } node) nodes.Add(node); else throw new InvalidDataException($"token 0x{token:X2} out of place"); break;
                }
            }
            return nodes;
        }

        // A value, a substitution, a reference or a section of text; null: none of them is here.
        Node? Content(ref int pos)
        {
            int token = U8(pos);
            switch (token & 0xBF)
            {
                case 0x05:
                {
                    int type = U8(pos + 1);
                    if (type != 0x01) throw new InvalidDataException($"a value of the type 0x{type:X2} in the XML");
                    int count = U16(pos + 2);
                    var text = Encoding.Unicode.GetString(bytes, pos + 4, 2 * count);
                    pos += 4 + 2 * count;
                    return new Value(text);
                }
                case 0x07:
                {
                    int count = U16(pos + 1);
                    var text = Encoding.Unicode.GetString(bytes, pos + 3, 2 * count);
                    pos += 3 + 2 * count;
                    return new Value(text);
                }
                case 0x08: { int c = U16(pos + 1); pos += 3; return new Value(char.ConvertFromUtf32(c)); }
                case 0x09:
                {
                    pos++;
                    var name = Name(ref pos);
                    return new Value(name switch { "amp" => "&", "lt" => "<", "gt" => ">", "quot" => "\"", "apos" => "'", _ => $"&{name};" });
                }
                case 0x0D or 0x0E:
                {
                    int index = U16(pos + 1);
                    pos += 4;
                    return new Substitution(index, (token & 0xBF) == 0x0E);
                }
                case 0x0A: { pos++; Name(ref pos); return new Value(""); }
                case 0x0B: { int count = U16(pos + 1); pos += 3 + 2 * count; return new Value(""); }
                default: return null;
            }
        }

        // An element, from its opening token to its end.
        Element Open(ref int pos)
        {
            bool attributes = (U8(pos) & 0x40) != 0;
            pos += 1 + 2 + 4;   // the token, its dependency, the size of its data
            var element = new Element(Name(ref pos));
            if (attributes) pos += 4;
            while ((U8(pos) & 0xBF) == 0x06)
            {
                pos++;
                var name = Name(ref pos);
                var value = new List<Node>();
                while (Content(ref pos) is { } part) value.Add(part);
                element.Attributes.Add((name, value));
            }
            int close = U8(pos++);
            if (close == 0x03) return element;
            if (close != 0x02) throw new InvalidDataException($"an element '{element.Name}' not closed (0x{close:X2})");
            while (true)
            {
                int token = U8(pos);
                if (token == 0x04) { pos++; return element; }
                if ((token & 0xBF) == 0x01) element.Children.Add(Open(ref pos));
                else if ((token & 0xBF) == 0x0C) element.Children.Add(TemplateInstance(ref pos));
                else if (Content(ref pos) is { } node) element.Children.Add(node);
                else throw new InvalidDataException($"token 0x{token:X2} in the element '{element.Name}'");
            }
        }

        // A template and its values: the template written here (where it is first used) or where it gives; then the
        // number of values, the size and type of each, and the values one after another.
        Instance TemplateInstance(ref int pos)
        {
            int definition = I32(pos + 6);
            pos += 10;
            List<Node> template;
            if (definition == pos)
            {
                int size = I32(pos + 20);
                int data = pos + 24;
                template = Template(definition);
                pos = data + size;
            }
            else template = Template(definition);
            int count = I32(pos);
            pos += 4;
            var values = new List<(int At, int Size, byte Type)>(count);
            int at = pos + 4 * count;
            for (int i = 0; i < count; i++)
            {
                int size = U16(pos + 4 * i);
                values.Add((at, size, bytes[pos + 4 * i + 2]));
                at += size;
            }
            if (at > bytes.Length) throw new InvalidDataException("values out of the chunk");
            pos = at;
            return new Instance(template, values);
        }

        List<Node> Template(int at)
        {
            if (_templates.TryGetValue(at, out var known)) return known;
            int size = I32(at + 20);
            int pos = at + 24;
            var nodes = Fragment(ref pos, at + 24 + size);
            return _templates[at] = nodes;
        }

        /// <summary>The nodes with every template made: each substitution replaced by its value (a value of binary XML,
        /// by its nodes, made too).</summary>
        public List<Node> Made(List<Node> nodes, List<(int At, int Size, byte Type)> values)
        {
            var made = new List<Node>(nodes.Count);
            foreach (var node in nodes)
            {
                switch (node)
                {
                    case Instance instance: made.AddRange(Made(instance.Template, instance.Values)); break;
                    case Substitution s:
                        if (s.Index >= values.Count) break;
                        var (at, size, type) = values[s.Index];
                        if (type == 0x21)
                        {
                            int pos = at;
                            made.AddRange(Made(Fragment(ref pos, at + size), []));
                        }
                        else if (Text(at, size, type) is var text && (text is { Length: > 0 } || !s.Optional)) made.Add(new Value(text ?? ""));
                        break;
                    // (An element that holds an array alone is one element of each of its items, as Windows writes it:
                    // the EventLog's `<Data>%1</Data>` of a list of texts is `<Data>a</Data><Data>b</Data>`.)
                    case Element { Children: [Substitution { Index: var i }] } e when i < values.Count && (values[i].Type & 0x80) != 0 && values[i].Type != 0x21:
                    {
                        foreach (var item in Items(values[i].At, values[i].Size, values[i].Type))
                        {
                            var copy = new Element(e.Name);
                            foreach (var (name, value) in e.Attributes) copy.Attributes.Add((name, Made(value, values)));
                            copy.Children.Add(new Value(item));
                            made.Add(copy);
                        }
                        break;
                    }
                    case Element e:
                    {
                        var copy = new Element(e.Name);
                        foreach (var (name, value) in e.Attributes) copy.Attributes.Add((name, Made(value, values)));
                        copy.Children.AddRange(Made(e.Children, values));
                        made.Add(copy);
                        break;
                    }
                    default: made.Add(node); break;
                }
            }
            return made;
        }

        // A value as text, by its type (an array, `type | 0x80`: its items with ", " between them).
        string? Text(int at, int size, byte type)
        {
            if (size == 0 || type == 0x00) return null;
            var span = bytes.AsSpan(at, size);
            if ((type & 0x80) != 0) return string.Join(", ", Items(at, size, type));
            var c = CultureInfo.InvariantCulture;
            return type switch
            {
                // (A text ends at its first NUL, as Windows reads it: what is after it in the value is what was in the buffer.)
                0x01 => UpToNul(Encoding.Unicode.GetString(span)),
                0x02 => UpToNul(Encoding.Latin1.GetString(span)),
                0x03 => ((sbyte)span[0]).ToString(c),
                0x04 => span[0].ToString(c),
                0x05 => BinaryPrimitives.ReadInt16LittleEndian(span).ToString(c),
                0x06 => BinaryPrimitives.ReadUInt16LittleEndian(span).ToString(c),
                0x07 => BinaryPrimitives.ReadInt32LittleEndian(span).ToString(c),
                0x08 => BinaryPrimitives.ReadUInt32LittleEndian(span).ToString(c),
                0x09 => BinaryPrimitives.ReadInt64LittleEndian(span).ToString(c),
                0x0A => BinaryPrimitives.ReadUInt64LittleEndian(span).ToString(c),
                0x0B => BinaryPrimitives.ReadSingleLittleEndian(span).ToString("R", c),
                0x0C => BinaryPrimitives.ReadDoubleLittleEndian(span).ToString("R", c),
                0x0D => BinaryPrimitives.ReadUInt32LittleEndian(span) != 0 ? "true" : "false",
                0x0E => Convert.ToHexString(span),
                0x0F when size == 16 => new Guid(span).ToString("B").ToUpperInvariant(),
                0x10 => "0x" + (size == 8 ? BinaryPrimitives.ReadUInt64LittleEndian(span).ToString("x16", c) : BinaryPrimitives.ReadUInt32LittleEndian(span).ToString("x8", c)),
                0x11 => Time(BinaryPrimitives.ReadInt64LittleEndian(span)),
                0x12 when size >= 16 => SystemTime(span),
                0x13 => Sid(span),
                0x14 => "0x" + BinaryPrimitives.ReadUInt32LittleEndian(span).ToString("x", c),
                0x15 => "0x" + BinaryPrimitives.ReadUInt64LittleEndian(span).ToString("x", c),
                _ => Convert.ToHexString(span),
            };
        }

        // The items of an array (`type | 0x80`): texts end each with a NUL, other values are of their type's size.
        List<string> Items(int at, int size, byte type)
        {
            int of = type & 0x7F;
            if (size == 0) return [];
            var span = bytes.AsSpan(at, size);
            if (of == 0x01) return [.. Encoding.Unicode.GetString(span).TrimEnd('\0').Split('\0')];
            if (of == 0x02) return [.. Encoding.Latin1.GetString(span).TrimEnd('\0').Split('\0')];
            int each = Size((byte)of);
            if (each <= 0) return [Convert.ToHexString(span)];
            var items = new List<string>();
            for (int i = 0; i + each <= size; i += each) items.Add(Text(at + i, each, (byte)of) ?? "");
            return items;
        }

        static string UpToNul(string s) => s.IndexOf('\0') is >= 0 and var nul ? s[..nul] : s;

        static int Size(byte type) => type switch
        {
            0x03 or 0x04 => 1,
            0x05 or 0x06 => 2,
            0x07 or 0x08 or 0x0B or 0x0D or 0x14 => 4,
            0x09 or 0x0A or 0x0C or 0x11 or 0x15 => 8,
            0x0F or 0x12 => 16,
            _ => 0,
        };

        static string SystemTime(ReadOnlySpan<byte> s)
        {
            var p = new int[8];
            for (int i = 0; i < 8; i++) p[i] = BinaryPrimitives.ReadUInt16LittleEndian(s[(2 * i)..]);
            try { return new DateTime(p[0], p[1], p[3], p[4], p[5], p[6], p[7], DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture); }
            catch (ArgumentOutOfRangeException) { return ""; }
        }

        // A security identifier as Windows writes it: S-1-5-21-…
        static string Sid(ReadOnlySpan<byte> s)
        {
            if (s.Length < 8) return Convert.ToHexString(s);
            int count = s[1];
            long authority = 0;
            for (int i = 2; i < 8; i++) authority = (authority << 8) | s[i];
            var sb = new StringBuilder($"S-{s[0]}-{authority}");
            for (int i = 0; i < count && 8 + 4 * i + 4 <= s.Length; i++) sb.Append('-').Append(BinaryPrimitives.ReadUInt32LittleEndian(s[(8 + 4 * i)..]));
            return sb.ToString();
        }
    }
}
