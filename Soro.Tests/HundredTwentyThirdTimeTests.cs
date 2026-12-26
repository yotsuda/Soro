using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 123rd trial (DESIGN.md §11.425): the clock a log that writes no zone is written by, told by its files; the times
/// the names of the files say are moved with those of the lines; the kinds of row at Warn and above that are written
/// together; the rows that name no id among the rows of one; an empty line asked for; rows quoted under an item of a list.
/// </summary>
public class HundredTwentyThirdTimeTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    const string Read = """
        table logs from "app_*.log"
          filename "app_{began:datetime yyyyMMdd_HHmmss}.log"
          format "{time:datetime} [{level:level}] {message}"
          col 元 = file()

        """;

    // Two files, each last written (by the file's own time, which is of UTC) at its last line's time less `clock`.
    static string Two(TimeSpan clock)
    {
        var dir = TestDirs.New();
        void Put(string name, DateTime first)
        {
            var lines = Enumerable.Range(0, 6).Select(i => $"{first.AddMinutes(i):yyyy-MM-dd HH:mm:ss.fff} [INFO] step {i} of the day");
            string path = Path.Combine(dir, name);
            File.WriteAllText(path, string.Join("\n", lines) + "\n");
            File.SetLastWriteTimeUtc(path, first.AddMinutes(5) - clock);
        }
        Put("app_20260301_100000.log", new DateTime(2026, 3, 1, 10, 0, 0));
        Put("app_20260302_075500.log", new DateTime(2026, 3, 2, 7, 55, 0));
        return dir;
    }

    [Fact]
    public void An_overview_says_the_clock_the_files_tell_where_the_book_reads_by_another()
    {
        var wb = new Workbook("book\n  zone +09:00\n" + Lf(Read), Two(TimeSpan.Zero));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        string said = wb.Query("logs overview");
        Assert.Contains("Its times say no zone, and are of UTC, it seems (the last row of each of its 2 files is of the moment the file was last written, by that clock)", said);
        Assert.Contains("`written +00:00` under `table logs`", said);

        // Said under the table: nothing more to say, and every time is told by the clock of the book, the names' too.
        var told = new Workbook("book\n  zone +09:00\n" + Lf(Read) + "  written +00:00\n", Two(TimeSpan.Zero));
        Assert.DoesNotContain(told.Diagnostics, d => d.Severity == Severity.Error);
        Assert.DoesNotContain("it seems", told.Query("logs overview"));
        Assert.Contains("2026-03-02 17:00:00", told.Query("max(logs.time)"));
        Assert.Contains("2026-03-01 19:00:00", told.Query("first(logs).began"));
        Assert.Contains("0:00:00", told.Query("first(logs).time - first(logs).began"));
    }

    [Fact]
    public void A_book_that_says_no_zone_is_told_a_clock_that_is_not_the_machines()
    {
        var clock = new TimeSpan(5, 45, 0);
        if (TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 3, 2, 2, 15, 0, DateTimeKind.Utc)) == clock) return;
        string said = new Workbook(Lf(Read), Two(clock)).Query("logs overview");
        Assert.Contains("are of +05:45, it seems", said);
        Assert.Contains("`zone local` under `book`", said);
    }

    [Fact]
    public void Files_whose_times_are_of_another_day_tell_no_clock()
    {
        var dir = Two(TimeSpan.Zero);
        foreach (var f in Directory.GetFiles(dir)) File.SetLastWriteTimeUtc(f, new DateTime(2026, 6, 1, 3, 4, 5));
        Assert.DoesNotContain("it seems", new Workbook(Lf(Read), dir).Query("logs overview"));
        // (Four of five agree; three of five do not.)
        string[] files = [.. Enumerable.Range(0, 5).Select(i => Path.Combine(dir, $"f{i}.txt"))];
        var last = new DateTime(2026, 3, 1, 12, 0, 0);
        for (int i = 0; i < 5; i++) { File.WriteAllText(files[i], "x"); File.SetLastWriteTimeUtc(files[i], i < 4 ? last.AddHours(-2) : last.AddMinutes(-7)); }
        Assert.Equal(TimeSpan.FromHours(2), Workbook.ClockOfFiles(files.Select(f => (f, last.Ticks)))?.Clock);
        File.SetLastWriteTimeUtc(files[3], last.AddMinutes(-7));
        Assert.Null(Workbook.ClockOfFiles(files.Select(f => (f, last.Ticks))));
    }

    const string Plain = """
        table logs from "*.log"
          format "{time:datetime} [{level:level}] {message}"
          col 元 = file()

        """;

    [Fact]
    public void The_kinds_written_together_are_said_as_the_times_they_were()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        for (int k = 0; k < 4; k++)
        {
            sb.Append($"2026-01-01 10:0{k}:00.000 [ERROR] Leaving Alpha() with code 5\n");
            sb.Append($"2026-01-01 10:0{k}:00.001 [ERROR] Leaving Beta() with code 5\n");
            sb.Append($"2026-01-01 10:0{k}:00.001 [ERROR] Leaving Gamma() with code 5\n");
            sb.Append($"2026-01-01 10:0{k}:30.000 [INFO] tick {k}\n");
            sb.Append($"2026-01-01 10:0{k}:40.000 [ERROR] Disk nearly full\n");
        }
        File.WriteAllText(Path.Combine(dir, "a.log"), sb.ToString());
        var wb = new Workbook(Lf(Plain), dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        string said = wb.Query("logs overview");
        Assert.Contains("Written together, one thing each time it happens", said);
        Assert.Contains("12 rows of 3 kinds, 4 times", said);
        Assert.DoesNotContain("Disk nearly full (4);", said);
        // (As it says to count them.)
        var counted = new Workbook(Lf(Plain) + "  subset 抜け where message has \"Leaving\"\n\npair 回 from 抜け\n  run began to ended gap 10ms\n", dir);
        Assert.Contains("=> 4", counted.Query("count(回)"));
    }

    [Fact]
    public void The_rows_that_name_no_id_among_the_rows_of_one_are_said_with_the_column_that_gives_it()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        for (int i = 0; i < 25; i++)
        {
            string at = $"2026-01-01 10:{i:00}:00", id = $"0000ABCD{i:X2}";
            sb.Append($"{at}.000 [INFO] Req({id}): start\n{at}.001 [INFO] Req({id}): step one\n{at}.002 [ERROR] boom failed with 7\n{at}.003 [INFO] Req({id}): done\n");
        }
        File.WriteAllText(Path.Combine(dir, "a.log"), sb.ToString());
        string said = new Workbook(Lf(Plain), dir).Query("logs overview");
        Assert.Contains("25 rows name none and stand among the rows of one of them (boom failed with <n> (25))", said);
        const string column = "col owner = id ?? last(id before this same 元)";
        Assert.Contains($"`{column}`", said);
        var wb = new Workbook(Lf(Plain) + "  find message \"Req({id:hex})\"\n  " + column + "\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 25", wb.Query("count(logs where level = \"Error\" and any(logs where owner = this.owner and message has \"done\"))"));
        Assert.Contains("=> 0", wb.Query("count(logs where owner is empty)"));
    }

    // (Random edits, number 1580: the row at a place, asked under a table with a `where`, was the number of the row read.)
    [Fact]
    public void The_place_of_the_row_that_asks_under_a_table_with_a_where_names_a_row_it_keeps()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), "n,t\n1,2026-01-01 10:00:00\n2,2026-01-01 10:01:00\n3,2026-01-01 10:02:00\n4,2026-01-01 10:03:00\n");
        var wb = new Workbook("table items from \"items.csv\"\n  where n != 1\n  col t : datetime\n  col later = count(items after this.at)\n  col next = first(items where n > 0 after this.at).n\n  col near = count(items where n > 0 around this.at within 90s)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 2", wb.Query("first(items).later"));
        Assert.Contains("=> 0", wb.Query("last(items).later"));
        Assert.Contains("=> 3", wb.Query("first(items).next"));
        Assert.Contains("=> 2", wb.Query("last(items).near"));
    }

    [Fact]
    public void An_empty_line_after_a_row_is_said_to_be_empty()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-01-01 10:00:00.000 [INFO] one\n\n2026-01-01 10:00:01.000 [INFO] two\n");
        var wb = new Workbook(Lf(Plain), dir);
        Assert.StartsWith("a.log:1, the row whole (1 lines; line 2 is empty, after the row that begins at line 1):", wb.Query("logs at \"a.log:2\""));
    }

    [Fact]
    public void Rows_quoted_under_an_item_of_a_list_leave_no_line_of_blanks()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-01-01 10:00:00.000 [INFO] one\n2026-01-01 10:00:01.000 [INFO] two\n");
        var wb = new Workbook(Lf(Plain), dir);
        string page = wb.Embed("1. the rows\n\n   {{ logs show message }}\n\n2. the next\n");
        Assert.Contains("| message |", page);
        Assert.DoesNotContain(page.Split('\n'), l => l.Length > 0 && l.Trim().Length == 0);
    }
}
