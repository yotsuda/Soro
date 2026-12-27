using System.Text;

namespace Soro.Tests;

/// <summary>
/// A log of Windows events (`.evtx`) read as the table it holds (DESIGN.md §11.324). The logs here are made of bytes, as
/// Windows writes them: a header, a chunk, records of binary XML with a template written in the first and used again in
/// the next. (A log of a real machine holds its name and its users' SIDs: none is kept with the tests. The reader was held
/// against Get-WinEvent on five real logs, every column of every event: §11.324.)
/// </summary>
public class EvtxTests
{
    // The bytes of a chunk, written from its start, so that a place in it is where a name or a template is.
    sealed class Bytes
    {
        public readonly List<byte> B = [];
        public int At => B.Count;
        public void U8(int v) => B.Add((byte)v);
        public void U16(int v) { B.Add((byte)v); B.Add((byte)(v >> 8)); }
        public void U32(long v) { for (int i = 0; i < 4; i++) B.Add((byte)(v >> (8 * i))); }
        public void U64(long v) { for (int i = 0; i < 8; i++) B.Add((byte)(v >> (8 * i))); }
        public void Utf16(string s) => B.AddRange(Encoding.Unicode.GetBytes(s));
        public void Set32(int at, long v) { for (int i = 0; i < 4; i++) B[at + i] = (byte)(v >> (8 * i)); }

        // A name where it is first used: its offset is where the offset ends.
        public void Name(string name) { U32(At + 4); U32(0); U16(0); U16(name.Length); Utf16(name); U16(0); }
        public void Open(string name, bool attributes = false) { U8(attributes ? 0x41 : 0x01); U16(0xFFFF); U32(0); Name(name); if (attributes) U32(0); }
        public void Attribute(string name) { U8(0x06); Name(name); }
        public void Text(string s) { U8(0x05); U8(0x01); U16(s.Length); Utf16(s); }
        public void Sub(int index, int type, bool optional = false) { U8(optional ? 0x0E : 0x0D); U16(index); U8(type); }
        public void Leaf(string name, int index, int type, bool optional = false) { Open(name); U8(0x02); Sub(index, type, optional); U8(0x04); }
    }

    // The template every record here uses: an event's System, its EventData (a named value and a list of texts), and its
    // UserData, a value of binary XML.
    static void Template(Bytes c)
    {
        c.U8(0x0F); c.U8(1); c.U8(1); c.U8(0);
        c.Open("Event"); c.U8(0x02);
        c.Open("System"); c.U8(0x02);
        c.Open("Provider", attributes: true); c.Attribute("Name"); c.Sub(0, 0x01); c.U8(0x03);
        c.Leaf("EventID", 1, 0x06);
        c.Leaf("Level", 2, 0x04);
        c.Open("TimeCreated", attributes: true); c.Attribute("SystemTime"); c.Sub(3, 0x11); c.U8(0x03);
        c.Leaf("EventRecordID", 4, 0x0A);
        c.Open("Channel"); c.U8(0x02); c.Text("System"); c.U8(0x04);
        c.Leaf("Computer", 5, 0x01, optional: true);
        c.Open("Execution", attributes: true); c.Attribute("ProcessID"); c.Sub(9, 0x08); c.U8(0x03);
        c.U8(0x04);
        c.Open("EventData"); c.U8(0x02);
        c.Open("Data", attributes: true); c.Attribute("Name"); c.Text("param1"); c.U8(0x02); c.Sub(6, 0x01); c.U8(0x04);
        c.Open("Data", attributes: true); c.Attribute("Name"); c.Text("ProcessID"); c.U8(0x02); c.Sub(9, 0x08); c.U8(0x04);
        c.Leaf("Data", 7, 0x81);
        c.U8(0x04);
        c.Open("UserData"); c.U8(0x02); c.Sub(8, 0x21, optional: true); c.U8(0x04);
        c.U8(0x04);
        c.U8(0x00);
    }

    static readonly DateTime When = new(2026, 12, 14, 2, 29, 11, DateTimeKind.Utc);

    // A record of one event; the template written in it (`defined` null) or used from where it was written.
    static int Record(Bytes c, long number, string provider, int id, int level, string? computer, string param1, string[] list, string? reason, int? defined)
    {
        int start = c.At;
        c.U32(0x00002a2a); c.U32(0); c.U64(number); c.U64(When.ToFileTimeUtc());
        c.U8(0x0F); c.U8(1); c.U8(1); c.U8(0);
        c.U8(0x0C); c.U8(1); c.U32(1);
        int definition;
        if (defined is { } at) { definition = at; c.U32(at); }
        else
        {
            definition = c.At + 4;
            c.U32(definition);
            c.U32(0); c.B.AddRange(new byte[16]); int size = c.At; c.U32(0);
            int data = c.At;
            Template(c);
            c.Set32(size, c.At - data);
        }
        // The values, each its size and type, then one after another.
        var values = new List<(byte[] Bytes, int Type)>
        {
            (Encoding.Unicode.GetBytes(provider + "\0garbage after the end"), 0x01),
            (BitConverter.GetBytes((ushort)id), 0x06),
            ([(byte)level], 0x04),
            (BitConverter.GetBytes(When.AddSeconds(number).ToFileTimeUtc()), 0x11),
            (BitConverter.GetBytes(number), 0x0A),
            (computer == null ? [] : Encoding.Unicode.GetBytes(computer + "\0"), computer == null ? 0x00 : 0x01),
            (Encoding.Unicode.GetBytes(param1 + "\0"), 0x01),
            (Encoding.Unicode.GetBytes(string.Concat(list.Select(l => l + "\0"))), 0x81),
            ([], 0x00),
            (BitConverter.GetBytes((uint)4321), 0x08),
        };
        c.U32(values.Count);
        int descriptors = c.At;
        foreach (var (bytes, type) in values) { c.U16(bytes.Length); c.U8(type); c.U8(0); }
        for (int i = 0; i < values.Count; i++)
        {
            if (i == 8 && reason != null)
            {
                // UserData's value: an element of binary XML, written where it stands.
                int from = c.At;
                c.U8(0x0F); c.U8(1); c.U8(1); c.U8(0);
                c.Open("Restart"); c.U8(0x02);
                c.Open("Reason"); c.U8(0x02); c.Text(reason); c.U8(0x04);
                c.U8(0x04);
                c.U8(0x00);
                int length = c.At - from;
                c.B[descriptors + 4 * i] = (byte)length; c.B[descriptors + 4 * i + 1] = (byte)(length >> 8); c.B[descriptors + 4 * i + 2] = 0x21;
                continue;
            }
            c.B.AddRange(values[i].Bytes);
        }
        c.U32(0);
        int whole = c.At - start + 0;
        c.Set32(start + 4, whole);
        c.Set32(c.At - 4, whole);
        return definition;
    }

    // A log of three events: the first writes the template, the others use it; written in the chunk out of order.
    // (`restart`: with the event whose UserData holds `Reason`; without it, a log of other columns.)
    static string Log(string dir, string name = "System.evtx", bool restart = true)
    {
        var c = new Bytes();
        c.B.AddRange(Encoding.ASCII.GetBytes("ElfChnk\0"));
        c.B.AddRange(new byte[0x200 - 8]);
        int defined = Record(c, 12, "Service Control Manager", 7036, 4, "PC1", "Windows Update", ["running", "stopped"], null, null);
        if (restart) Record(c, 10, "User32", 1074, 4, null, "C:\\Windows\\system32\\shutdown.exe", ["one"], "restart", defined);
        Record(c, 11, "Microsoft-Windows-Kernel-Power", 41, 1, "PC1", "", [], null, defined);
        c.Set32(0x30, c.At);
        var chunk = new byte[0x10000];
        c.B.CopyTo(chunk);
        var header = new byte[4096];
        Encoding.ASCII.GetBytes("ElfFile\0").CopyTo(header, 0);
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, [.. header, .. chunk]);
        return path;
    }

    static List<Dictionary<string, string>> Read(string path)
    {
        using var file = File.OpenRead(path);
        var (events, skipped) = Evtx.Read(file, Path.GetFileName(path));
        Assert.Equal(0, skipped);
        return events;
    }

    [Fact]
    public void An_event_is_a_row_of_the_columns_Get_WinEvent_names_and_what_it_holds_by_name()
    {
        var events = Read(Log(TestDirs.New()));
        // (In the order of their numbers, not as the chunk has them.)
        Assert.Equal(["10", "11", "12"], events.Select(e => e["RecordId"]));
        var first = events[2];
        Assert.Equal("Service Control Manager", first["ProviderName"]);   // up to its NUL, not what is after it
        Assert.Equal("7036", first["Id"]);
        Assert.Equal("Info", first["Level"]);
        Assert.Equal("2026-12-14T02:29:23.0000000Z", first["TimeCreated"]);
        Assert.Equal("System", first["LogName"]);
        Assert.Equal("PC1", first["MachineName"]);
        Assert.Equal("4321", first["ProcessId"]);
        Assert.Equal("Windows Update", first["param1"]);
        // A value whose name a column of Get-WinEvent's has, case aside: Data_ of it.
        Assert.Equal("4321", first["Data_ProcessID"]);
        // A list of texts in one `<Data>`: one value each, as Windows writes them (Data1, Data2).
        Assert.Equal("running", first["Data1"]);
        Assert.Equal("stopped", first["Data2"]);
        // An optional value of nothing: no column; Critical is Fatal; UserData by its innermost names.
        Assert.False(events[0].ContainsKey("MachineName"));
        Assert.Equal("Fatal", events[1]["Level"]);
        Assert.Equal("restart", events[0]["Reason"]);
        Assert.False(events[1].ContainsKey("param1"));
    }

    [Fact]
    public void A_book_reads_a_log_by_its_name_and_names_a_row_by_the_events_number()
    {
        var dir = TestDirs.New();
        Log(dir);
        var wb = new Workbook("book\n  zone +09:00\n\ntable sys from \"System.evtx\"\n  col TimeCreated : datetime\n\nvalue 致命 = count(sys where Level >= \"Error\")\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var sys = wb.FindTable("sys")!;
        Assert.Equal(3, sys.RowCount);
        Assert.Equal("1", wb.Format(wb.Values.First(v => v.Name == "致命").Value));
        Assert.Equal("System.evtx:11", wb.PlaceName(sys, 1));
        Assert.Equal("2026-12-14 11:29:21", wb.Shown(sys, 0, sys.Find("TimeCreated")!));
        // The row at a place: its cells that hold something.
        var row = wb.Query("sys at \"System.evtx:10\"");
        Assert.Contains("System.evtx:10, a row of 'sys':", row);
        Assert.Contains("ProviderName: User32", row);
        Assert.Contains("Reason: restart", row);
        Assert.DoesNotContain("MachineName", row);
    }

    [Fact]
    public void Logs_are_read_by_a_pattern_and_out_of_a_zip()
    {
        var dir = TestDirs.New();
        Log(dir);
        Log(dir, "Application.evtx");
        var both = new Workbook("table t from \"*.evtx\"\n", dir);
        Assert.DoesNotContain(both.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(6, both.FindTable("t")!.RowCount);
        var zipped = TestDirs.New();
        using (var zip = System.IO.Compression.ZipFile.Open(Path.Combine(zipped, "case.zip"), System.IO.Compression.ZipArchiveMode.Create))
            System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, Path.Combine(dir, "System.evtx"), "logs/System.evtx");
        var wb = new Workbook("table t from \"case.zip/logs/System.evtx\"\n", zipped);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("t")!;
        Assert.Equal(3, t.RowCount);
        Assert.EndsWith("System.evtx:10", wb.PlaceName(t, 0));
        Assert.Contains("from \"case.zip/logs/System.evtx\"", Inspector.Describe(Path.Combine(zipped, "case.zip", "logs", "System.evtx")));
    }

    [Fact]
    public void Logs_of_other_columns_are_one_table_of_the_columns_of_them_all()
    {
        // (System and Application read by one pattern were refused, SR221: each log's table had its own columns.)
        var dir = TestDirs.New();
        Log(dir);
        Log(dir, "Application.evtx", restart: false);
        var wb = new Workbook("table t from \"*.evtx\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("t")!;
        Assert.Equal(5, t.RowCount);
        var places = Enumerable.Range(0, 5).Select(r => wb.PlaceName(t, r)).ToList();
        // (A pattern's files put together by time.)
        Assert.Equal(["System.evtx:10", "Application.evtx:11", "System.evtx:11", "Application.evtx:12", "System.evtx:12"], places);
        int restart = places.IndexOf("System.evtx:10"), other = places.IndexOf("Application.evtx:12");
        Assert.Equal("restart", wb.Shown(t, restart, t.Find("Reason")!));
        Assert.Equal("", wb.Shown(t, other, t.Find("Reason")!));
        Assert.Equal("running", wb.Shown(t, other, t.Find("Data1")!));
        Assert.Contains("Reason: restart", wb.Query("t at \"System.evtx:10\""));
        // An event's number is a code: 7036, as Event Viewer shows it, in a cell and grouped by in a question.
        Assert.Equal("7036", wb.Shown(t, other, t.Find("Id")!));
        Assert.Contains("  7036", wb.Query("t show n = count() by Id"));
        Assert.DoesNotContain("7,036", wb.Query("t show n = count() by Id"));

        // In a folder: one table of them, read by the pattern, with how its times are kept.
        var folder = Inspector.Describe(dir).Replace("\r\n", "\n");
        Assert.Contains(" from \"*.evtx\"\n  col TimeCreated : datetime\n  // TimeCreated is in UTC", folder);
        Assert.DoesNotContain("no time Soro knows", folder);
    }

    [Fact]
    public void An_overview_of_events_is_by_the_log_and_the_kinds_of_event()
    {
        var dir = TestDirs.New();
        Log(dir);
        Log(dir, "Application.evtx", restart: false);
        var said = new Workbook("table t from \"*.evtx\"\n", dir).Query("t overview").Replace("\r\n", "\n");
        Assert.Contains("## The commonest kinds of event (by ProviderName and Id", said);
        Assert.Matches(@"Service Control Manager +7036 ", said);
        Assert.Contains("## The commonest kinds of event at Warn and above", said);
        Assert.DoesNotContain("UserId", said);
        Assert.DoesNotContain("shape(firstLine", said);
        Assert.Contains("`t where ProviderName = \"…\" and Id = …`", said);
    }

    [Fact]
    public void Files_of_other_columns_are_said_by_what_differs()
    {
        // (Of a few, both whole; of many, what one has that the other has not.)
        Assert.Equal("'b.csv' has the columns (a, c), but the files before it have (a, b)", Workbook.ColumnsApart("b.csv", ["a", "c"], ["a", "b"]));
        string[] before = [.. Enumerable.Range(1, 30).Select(i => $"c{i}")];
        string[] head = [.. before.Take(28), "x", "y"];
        Assert.Equal("'b.csv' has 30 columns, the files before it 30: it has 2 that they have not (x, y), and not 2 of theirs (c29, c30)", Workbook.ColumnsApart("b.csv", head, before));
    }

    [Fact]
    public void Files_of_other_columns_under_one_pattern_are_read_by_the_names_of_their_columns()
    {
        // (One version of an export writes a column, the next one more, a third its columns in another order: read by the
        // names when each column not all of them have is `col NAME?`. A file that names others than the table is read from
        // a copy with the table's columns, its lines where they are. DESIGN.md §11.515.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "v1.csv"), "id,qty,discount\na,1,5\n\"b\nb\",2,\n");
        File.WriteAllText(Path.Combine(dir, "v2.csv"), "id,qty\nc,3\n\nd,4\n");
        File.WriteAllText(Path.Combine(dir, "v3.csv"), "note,qty,id\n\"x, \"\"y\"\"\",5,e\n");
        const string book = "table t from \"v*.csv\"\n  key id\n  col qty : int\n  col discount? : int\n  col note?\n";
        var wb = new Workbook(book, dir);
        Assert.False(wb.HasErrors, string.Join("\n", wb.Diagnostics));
        Assert.Equal("15", wb.Query("sum(t.qty)").Split("=> ")[^1].Trim());
        Assert.Equal("5", wb.Query("sum(t.discount where discount is not empty)").Split("=> ")[^1].Trim());
        Assert.Equal("`x, \"y\"`", wb.Query("t[\"e\"].note").Split("=> ")[^1].Trim());
        // (A row is named by its line of the file itself: past a cell of two lines, and an empty line.)
        var places = wb.Query("t show id, at");
        Assert.Contains("v1.csv:3", places);
        Assert.Contains("v2.csv:4", places);
        Assert.Contains("v3.csv:2", places);
        // (None of the three names all four columns in the table's order: a cell of none is written from the book. A file
        // that does, beside one that does not, is written as ever: below.)
        var t = wb.Tables.First(x => x.Name == "t");
        Assert.Equal(["v1.csv", "v2.csv", "v3.csv"], t.ByName.Select(Path.GetFileName).Order());
        var (ok, why) = RowEditor.Apply(book, dir, "t", [new RowOp("set", "c", "qty", "9")]);
        Assert.False(ok);
        Assert.Contains("'v2.csv' names other columns than the table 't' has of all its files", why);
        var two = TestDirs.New();
        File.WriteAllText(Path.Combine(two, "v1.csv"), "id,qty,discount\na,1,5\n");
        File.WriteAllText(Path.Combine(two, "v2.csv"), "id,qty\nc,3\n");
        const string both = "table t from \"v*.csv\"\n  key id\n  col discount? : int\n";
        Assert.Equal(["v2.csv"], new Workbook(both, two).Tables.First(x => x.Name == "t").ByName.Select(Path.GetFileName));
        Assert.True(RowEditor.Apply(both, two, "t", [new RowOp("set", "a", "discount", "7")]).Written);
        Assert.False(RowEditor.Apply(both, two, "t", [new RowOp("set", "c", "qty", "9")]).Written);
        Assert.True(RowEditor.Apply(both, two, "t", [new RowOp("delete", "c")]).Written);
        Assert.Equal("id,qty,discount\na,1,7\n", File.ReadAllText(Path.Combine(two, "v1.csv")));
        Assert.Equal("id,qty\n", File.ReadAllText(Path.Combine(two, "v2.csv")));
        // (Open in an editor, such a file is read as the editor has it: its names and its cells both. The copy of the
        // disk's file under the editor's names read 0 rows here. Random edits, number 2064.)
        var typed = Soro.Syntax.CsvTree.Parse("qty,id\n8,c\n");
        var open = new Workbook(both, two, new BookSources(path => Path.GetFileName(path) == "v2.csv" ? typed : null));
        Assert.Equal("9", open.Query("sum(t.qty)").Split("=> ")[^1].Trim());

        // From the version before, a file written again: as read anew.
        var sources = new BookSources { Racy = TimeSpan.Zero };
        var before = new Workbook(book, dir, sources);
        Assert.Equal("15", before.Query("sum(t.qty)").Split("=> ")[^1].Trim());
        File.WriteAllText(Path.Combine(dir, "v2.csv"), "id,qty\nc,3\n\nd,4\nf,100\n");
        var after = new Workbook(book, dir, sources, previous: before);
        Assert.Equal("115", after.Query("sum(t.qty)").Split("=> ")[^1].Trim());
        Assert.Equal(new Workbook(book, dir).Query("t show *"), after.Query("t show *"));
        File.WriteAllText(Path.Combine(dir, "v2.csv"), "id,qty\nc,3\n\nd,4\n");

        // Without the `?`, as before, and the first that differs says what to write.
        var unsaid = new Workbook("table t from \"v*.csv\"\n  col discount? : int\n", dir);
        var said = unsaid.Diagnostics.Where(d => d.Code == "SR221").Select(d => d.Message).ToList();
        Assert.Equal(2, said.Count);
        Assert.EndsWith("A column not all the files have is said so under the table, `col note?`: the files are then read by the names of their columns", said[1]);
        Assert.DoesNotContain("read by the names", said[0]);
    }

    [Fact]
    public void Inspect_says_the_kinds_of_event_and_a_start()
    {
        var dir = TestDirs.New();
        var said = Inspector.Describe(Log(dir));
        Assert.StartsWith("System.evtx: a log of Windows events, 3 events, from 2026-12-14T02:29:21.0000000Z to 2026-12-14T02:29:23.0000000Z.", said);
        Assert.Contains("Levels: Info 2, Fatal 1", said);
        Assert.Contains("Service Control Manager 7036 ×1 (Info): param1, Data_ProcessID, Data1, Data2", said);
        Assert.Contains("table <name> from \"System.evtx\"\n  col TimeCreated : datetime", said.Replace("\r\n", "\n"));
        // In a folder: a kind of file of its own, read as a table.
        var folder = Inspector.Describe(dir);
        Assert.DoesNotContain("no text", folder);
        Assert.Contains("System.evtx", folder);
    }

    [Fact]
    public void A_file_that_is_no_log_and_a_log_with_a_broken_record_are_said()
    {
        var dir = TestDirs.New();
        var none = Path.Combine(dir, "x.evtx");
        File.WriteAllText(none, "not a log");
        var wb = new Workbook("table t from \"x.evtx\"\n", dir);
        Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("no log of Windows events"));
        // A record cut short (as a log copied while it was written): left out and counted; the others read.
        var path = Log(dir, "cut.evtx");
        var bytes = File.ReadAllBytes(path);
        int second = 4096 + 0x200 + BitConverter.ToInt32(bytes, 4096 + 0x200 + 4);
        bytes[second + 28] = 0x7F;   // in the binary XML of the second record, for its template: a token that is none
        File.WriteAllBytes(path, bytes);
        using var file = File.OpenRead(path);
        var (events, skipped) = Evtx.Read(file, "cut.evtx");
        Assert.Equal(1, skipped);
        Assert.Equal(["11", "12"], events.Select(e => e["RecordId"]));
        // A book that reads it is told so.
        var cut = new Workbook("table t from \"cut.evtx\"\n", dir);
        Assert.Equal(2, cut.FindTable("t")!.RowCount);
        Assert.Contains(cut.Diagnostics, d => d.Code == "SR291" && d.Message.StartsWith("1 record of cut.evtx could not be read"));
    }

    [Fact]
    public void A_log_of_no_events_is_a_table_of_no_rows()
    {
        var dir = TestDirs.New();
        var header = new byte[4096];
        Encoding.ASCII.GetBytes("ElfFile\0").CopyTo(header, 0);
        File.WriteAllBytes(Path.Combine(dir, "Empty.evtx"), header);
        var wb = new Workbook("table t from \"Empty.evtx\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(0, wb.FindTable("t")!.RowCount);
        Assert.NotNull(wb.FindTable("t")!.Find("TimeCreated"));
    }
}
