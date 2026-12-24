namespace Soro.Tests;

/// <summary>
/// The 102nd trial (DESIGN.md §11.394): a product's setup logs. A claim asked and not so says of which rows; a text that
/// is no place says how one is written; a line's place is a moment of a pivot and a pair; one number in hex written two
/// ways is said; a row of a subset is the row of its table; the rhythm of a writer in bursts is a column of its silences.
/// </summary>
public class HundredSecondTimeTests
{
    const string Read = "table logs from \"*.log\"\n  format \"{time:datetime yyyy-MM-dd HH:mm:ss} {writer}: {message}\"\n  find message \"hr={hr:hex}\"\n"
        + "  subset 失敗 where message has \"bad\"\n\nmark 印 = first(失敗)\n\npair silences from logs\n  by writer\n  time time\n  gap 前 to 後 over 10min\n  col 長さ = 後 - 前\n"
        + "\npivot active from logs\n  rows writer\n  col n = count()\n";

    static Workbook Book(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Update_1.log"),
            "2026-12-01 10:00:00 X: start hr=0x00000000\n2026-12-01 10:00:01 Y: start hr=0x8007000E\n2026-12-01 11:00:00 X: woke\n2026-12-01 11:00:05 X: bad hr=0x80070005\n2026-12-01 11:00:06 X: bad again\n");
        File.WriteAllText(Path.Combine(dir, "Update_2.log"), "2026-12-01 12:00:00 Y: bad hr=0x0\n2026-12-01 12:00:01 Z: end\n");
        return new Workbook(Read + more, dir);
    }

    [Fact]
    public void A_claim_asked_that_is_not_so_says_of_which_rows()
    {
        var wb = Book();
        var all = wb.Query("all(失敗, message has \"again\")");
        Assert.Contains("=> false\n  (not so of 2 rows, the first at Update_1.log:4 (bad hr=0x80070005); all of them, each with those beside it as `logs around (…) within 3 rows`: 失敗 where not (message has \"again\"))", all);
        Assert.StartsWith("失敗: 2 of 3 rows", wb.Query("失敗 where not (message has \"again\")"));
        Assert.Contains("=> false\n  (the first at Update_1.log:4 (bad hr=0x80070005))", wb.Query("count(失敗) = 0"));
        Assert.EndsWith("=> true", wb.Query("all(失敗, message has \"bad\")"));
        Assert.EndsWith("=> false", wb.Query("count(失敗) = 2"));
    }

    [Fact]
    public void A_text_that_is_no_place_says_how_one_is_written()
    {
        var wb = Book();
        var one = wb.Query("logs at \"Update_1\"");
        Assert.Contains("a place is a file and its line, \"Update_1.log:1\". One file the book reads has \"Update_1\" in the name; its rows: `logs where file() = \"Update_1.log\"`", one);
        Assert.StartsWith("logs: 5 of 7 rows", wb.Query("logs where file() = \"Update_1.log\""));
        Assert.Contains("2 files the book reads have \"Update\" in the name; the rows of the first: `logs where", wb.Query("count(logs after \"Update\")"));
        Assert.Contains("no file the book reads has \"Agent\" in its name", wb.Query("logs around \"Agent\" within 5s"));
        Assert.Contains("the rows of the first: `logs where", wb.Query("count(logs during \"Update\" to 印)"));
        Assert.Equal("the book reads no file 'Agent.log'", wb.Query("logs at \"Agent.log:3\""));
        // (A pivot reads no file: the table that does.)
        Assert.Contains("its rows: `logs where", wb.Query("active at \"Update_1\""));
    }

    [Fact]
    public void The_place_of_a_line_is_a_moment_of_a_pivot_and_of_a_pair()
    {
        var wb = Book();
        // (10:00:01: X was writing from 10:00:00 to 11:00:06, Y from 10:00:01 to 12:00:00; Z not yet.)
        Assert.StartsWith("active: 2 of 3 rows", wb.Query("active at \"Update_1.log:2\""));
        Assert.Contains("=> 4", wb.Query("first(active at \"Update_1.log:2\").n"));
        Assert.StartsWith("silences: 1 of 2 rows", wb.Query("silences at \"Update_1.log:2\""));
        Assert.Contains("the row whole", wb.Query("logs at \"Update_1.log:2\""));
        Assert.Contains("error SR310: no row of 'active' is at Update_1.log:99", wb.Query("count(active at \"Update_1.log:99\")"));
    }

    [Theory]
    [InlineData("count(logs where hr != 5)", "`hr != 0x5`")]
    [InlineData("count(logs where hr >= 2147483648)", "`hr >= 0x80000000`")]
    [InlineData("count(logs where 5 = hr)", "`0x5 = hr`")]
    [InlineData("count(logs where hr = 1 + 1)", "`hex(hr) = 1 + 1`")]
    public void A_code_in_hex_is_compared_as_a_number(string asked, string write)
    {
        var said = Book().Query(asked);
        Assert.Contains("error SR303", said);
        Assert.Contains(write, said);
    }

    [Fact]
    public void The_number_of_a_code_is_a_number()
    {
        var wb = Book();
        Assert.EndsWith("=> 1", wb.Query("count(logs where hr = 0x80070005)"));
        Assert.EndsWith("=> 2", wb.Query("count(logs where hex(hr) = 0)"));
        Assert.EndsWith("=> 0", wb.Query("count(logs where hr = 0x80070006)"));
    }

    [Fact]
    public void A_row_of_a_subset_is_the_row_of_its_table()
    {
        var wb = Book("\ntable 後半 from logs\n  where time > 2026-12-01 11:00:00\n\ntable all from logs as a, logs as b\n");
        Assert.EndsWith("=> true", wb.Query("印 = first(logs where message has \"bad\")"));
        Assert.EndsWith("=> true", wb.Query("first(後半) = 印"));
        Assert.EndsWith("=> false", wb.Query("last(後半) = 印"));
        // (`後`, the row that ended a silence, held against a mark of a subset.)
        Assert.EndsWith("=> 1", wb.Query("count(silences where 後 = last(失敗))"));
        Assert.EndsWith("=> 0", wb.Query("count(silences where 後 = 印)"));
        Assert.Contains("cannot compare a row of 'active' with a row of 'logs'", wb.Query("first(active) = first(logs)"));
        Assert.Contains("cannot compare a row of 'silences' with a row of 'logs'", wb.Query("first(silences) = first(logs)"));
    }

    [Fact]
    public void A_row_of_a_table_of_several_sources_is_the_row_of_its_source()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "t,x\n2026-12-01 10:00:00,1\n2026-12-01 10:00:02,2\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "t,x\n2026-12-01 10:00:01,1\n");
        File.WriteAllText(Path.Combine(dir, "c.csv"), "t,x\n2026-12-01 10:00:01,1\n");
        var wb = new Workbook("table a from \"a.csv\"\ntable b from \"b.csv\"\ntable c from \"c.csv\"\ntable all from a, b\n", dir);
        Assert.EndsWith("=> true", wb.Query("first(all where x = 2) = last(a)"));
        Assert.EndsWith("=> false", wb.Query("first(all where x = 2) = first(b)"));
        Assert.Contains("cannot compare", wb.Query("first(all) = first(c)"));
    }

    [Fact]
    public void The_last_silence_before_a_row_is_asked_without_a_length()
    {
        var wb = Book();
        Assert.Contains("=> 1:00:00", wb.Query("last(silences where writer = 印.writer before 印).長さ"));
        // (One the row itself ended is before it too.)
        Assert.Contains("=> 1:59:59", wb.Query("last(silences where writer = \"Y\" before last(失敗)).長さ"));
    }

    [Fact]
    public void The_overview_writes_the_rhythm_of_a_writer_in_bursts()
    {
        var dir = TestDirs.New();
        var lines = new System.Text.StringBuilder();
        var from = new DateTime(2026, 12, 1);
        for (int burst = 0; burst < 10; burst++)   // (nine waits, eight of twelve hours)
            for (int i = 0; i < 5; i++) lines.Append($"{from.AddHours(burst < 9 ? 12 * burst : 12 * burst + 40):yyyy-MM-dd HH:mm:ss} {(i == 4 ? "Y" : "X")}: line {i} of the burst {burst} is written\n");
        File.WriteAllText(Path.Combine(dir, "a.log"), lines.ToString());
        const string read = "table logs from \"a.log\"\n  format \"{time:datetime yyyy-MM-dd HH:mm:ss} {writer}: {message}\"\n";
        var told = new Workbook(read, dir).Query("logs overview").Replace("\r\n", "\n");
        Assert.Contains("bursts 12h apart", told);
        int at = told.IndexOf("pair silences from logs", StringComparison.Ordinal);
        string pair = told[at..told.IndexOf("Then the row", at, StringComparison.Ordinal)];
        Assert.Contains("  col typical = median(length same writer)\n", pair);
        // (What it writes is read as it stands, and the one stop among nine waits is found.)
        var wb = new Workbook(read + "\n" + pair, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.StartsWith("silences: 1 of 9 rows", wb.Query("silences where length > typical * 2"));
    }
}
