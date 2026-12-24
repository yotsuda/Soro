using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 82nd trial (DESIGN.md §11.336): a product's setup logs, a file a run, in UTF-16 with no mark before it. They are
/// read; the draft reads who wrote each line before its colon; the overview says the time between files apart from the
/// silences; what a file's name says is read by `filename`; a count of files typed in a page is said; a folder whose
/// only tables are of a database gives its draft.
/// </summary>
public class EightySecondTimeTests
{
    static readonly string[] Writers = ["WebClient", "UpdateDownloader", "Chk", "Setup"];

    // Twelve runs twelve hours apart, a file each, forty lines of four writers in each.
    static string Folder(Encoding encoding)
    {
        var dir = TestDirs.New();
        var start = new DateTime(2026, 12, 1, 5, 50, 28);
        for (int run = 0; run < 12; run++)
        {
            var t = start.AddHours(12 * run).AddMinutes(run % 3);
            var sb = new StringBuilder();
            for (int i = 0; i < 40; i++)
            {
                string said = i == 20 ? "!ERROR! (0x80070005) failed to save settings" : $"step {i} of run {run} took {(run * 977 + i * 131) % 1000} ms result hr=0x00000000";
                sb.Append(System.FormattableString.Invariant($"{t:MM/dd/yyyy HH:mm:ss.fff} {Writers[i % 4]}: {said}\r\n"));
                t = t.AddMilliseconds(700 + 37 * i);
            }
            File.WriteAllBytes(Path.Combine(dir, $"StandaloneUpdate_{start.AddHours(12 * run):yyyy-MM-dd_HHmmss}_{50000 + run}-{40000 + run}.log"), encoding.GetBytes(sb.ToString()));
        }
        return dir;
    }

    static readonly Encoding Unmarked = new UnicodeEncoding(bigEndian: false, byteOrderMark: false);

    const string Read = "table all from \"*_*.log\"\n  format \"{time:datetime MM/dd/yyyy HH:mm:ss.fff} {writer}: {message}\"\n";

    // r82: 45 logs in UTF-16 with no mark were "no text (a binary file)", with the files that truly were, and the answer
    // said to leave them out.
    [Fact]
    public void Logs_in_utf16_with_no_mark_before_them_are_text()
    {
        var dir = Folder(Unmarked);
        // Files of bytes beside them, of their own ending, said by it with how many.
        File.WriteAllBytes(Path.Combine(dir, "Install-1.odl"), [.. Enumerable.Range(0, 512).Select(i => (byte)(i % 256))]);
        File.WriteAllBytes(Path.Combine(dir, "Install-2.odl"), [.. Enumerable.Range(1, 255).Select(i => (byte)i), 0, 9]);
        var folder = Inspector.Describe(dir);
        Assert.Contains("1 kind(s) a table reads", folder);
        Assert.Contains("Not read (2): .odl ×2 (binary, no text, as Install-", folder);
        var one = Inspector.Describe(Directory.GetFiles(dir, "*.log")[0]);
        Assert.DoesNotContain("no text", one);
        Assert.Contains("utf-16", one);
        var wb = new Workbook(Read, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(480, wb.Tables.First(t => t.Name == "all").RowCount);
    }

    // r82: the kinds of lines said `9/9/9 9:9:9.9 WebClient:`, and the format read the writer into 内容.
    [Fact]
    public void The_draft_reads_who_wrote_a_line_before_its_colon()
    {
        var dir = Folder(Encoding.UTF8);
        Assert.Contains("format \"{time:datetime MM/dd/yyyy HH:mm:ss.fff} {writer}: {message}\"", Inspector.Describe(dir));
        // Not of a log whose lines begin with any word and a colon: a sentence, a level.
        var other = TestDirs.New();
        File.WriteAllText(Path.Combine(other, "app.log"), string.Concat(Enumerable.Range(0, 30).Select(i => $"2026-12-01 10:00:{i:00} {(i % 2 == 0 ? $"Note{i}" : "Error")}: something {i}\n")));
        Assert.DoesNotContain("{writer}", Inspector.Describe(other));
    }

    // r82: of a task that writes a file each run, the time between runs was 275 silences of a writer and "nobody wrote"
    // 306 times, and twelve hours before a failure were taken for a sleep: the usual time between two runs.
    [Fact]
    public void The_overview_says_the_time_between_files_apart_from_the_silences()
    {
        var wb = new Workbook(Read, Folder(Encoding.UTF8));
        var said = wb.Query("all overview");
        Assert.Contains("Between files (11 times; 12 files)", said);
        Assert.Contains("The usual time between files 12h", said);
        Assert.DoesNotContain("Nobody wrote", said);
        Assert.Contains("WebClient         120   5s     0 ", said);
    }

    // r82: `col 種類 = leftOf(stem(), "_")`, and the process was a `match` more.
    [Fact]
    public void What_a_files_name_says_is_read_by_filename()
    {
        var dir = Folder(Encoding.UTF8);
        File.WriteAllText(Path.Combine(dir, "Update_odd.log"), "12/01/2026 05:50:28.000 Chk: odd one\n");
        var wb = new Workbook(Read + "  filename \"{kind}_{日:date}_{_}_{pid:int}-{tid}.log\"\n  col sessions = stem()\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.Tables.First(x => x.Name == "all");
        string Cell(int row, string column) => wb.Format(wb.GetCell(t, row, t.Columns.First(c => c.Name == column)));
        int first = Enumerable.Range(0, t.RowCount).First(r => Cell(r, "sessions").EndsWith("50003-40003", StringComparison.Ordinal));
        Assert.Equal("StandaloneUpdate", Cell(first, "kind"));
        Assert.Equal("2026-12-02", Cell(first, "日"));
        Assert.IsType<NumberValue>(wb.GetCell(t, first, t.Columns.First(c => c.Name == "pid")));
        Assert.Equal("40003", Cell(first, "tid"));
        // The file whose name is not so: its columns are empty, and said once.
        int odd = Enumerable.Range(0, t.RowCount).First(r => Cell(r, "sessions") == "Update_odd");
        Assert.Equal("", Cell(odd, "kind"));
        var warned = Assert.Single(wb.Diagnostics, d => d.Code == "SR296");
        Assert.Contains("Update_odd.log", warned.Message);
        Assert.Equal(Severity.Warning, warned.Severity);
        // As a question asks by them.
        Assert.Contains("12 groups", wb.Query("all show count() by pid where kind = \"StandaloneUpdate\""));
    }

    [Theory]
    [InlineData("filename \"{x}\"", null)]
    [InlineData("filename \"{t:time}.log\"", "{t:datetime yyyy-MM-dd_HHmmss}")]
    [InlineData("filename \"no column\"", "a column in braces")]
    public void A_filename_says_what_is_wrong_with_it(string line, string? said)
    {
        var dir = Folder(Encoding.UTF8);
        var wb = new Workbook(Read + "  " + line + "\n", dir);
        if (said == null) Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        else Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains(said));
        // Of a table of no files: said where it is written.
        var inline = new Workbook("table t\n  key a\n  filename \"{x}.log\"\n  row 1\n", dir);
        Assert.Contains(inline.Diagnostics, d => d.Message.Contains("`filename` reads what the name of each file says"));
    }

    // r82: `15 本を超えると` of the files a log keeps was passed over.
    [Fact]
    public void A_count_of_files_or_people_typed_in_a_page_is_said()
    {
        var wb = new Workbook(Read + "page findings\n  ログは 15 本残る。担当は 3 人。失敗は 2 度。2 度目の失敗。1 本も無い。2 本目。\n", Folder(Encoding.UTF8));
        var said = wb.Diagnostics.Where(d => d.Code == "SR268").Select(d => d.Message).ToList();
        var counts = Assert.Single(said);
        Assert.Contains("5 numbers are typed", counts);
        Assert.Contains("`15`, `3`, `2`, `2`, `2`)", counts);
    }

    // r82: a folder of logs Soro took for bytes and one database: the answer said its tables were "in the draft", and gave
    // no draft.
    [Fact]
    public void A_folder_whose_only_tables_are_of_a_database_gives_its_draft()
    {
        var dir = TestDirs.New();
        string db = Path.Combine(dir, "cache.otc");
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TABLE events (at TEXT, what TEXT); "
                + string.Concat(Enumerable.Range(0, 30).Select(i => $"INSERT INTO events VALUES ('2026-12-01 10:{i:00}:00', 'e{i}'); "));
            cmd.ExecuteNonQuery();
        }
        var said = Inspector.Describe(dir);
        Assert.Contains("in the draft (cache.otc/events: 30 rows; at, what)", said);
        Assert.Contains("table events from \"cache.otc/events\"", said);
    }
}
