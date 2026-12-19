namespace Soro.Tests;

/// <summary>
/// The 76th trial (DESIGN.md §11.327): a whole column of a table of one row is told `only`; a `match` that is words, one
/// part and words is told the `find` that says it (SR293); `5 種`, `4 通り` are counts typed; a book of a chart is read
/// with no rows; and a question about a moment cut by `rows` says so.
/// </summary>
public class SeventySixthTimeTests
{
    const string Log = """
        [10:00:00.000 2026/12/01]INFO: [svc]: nvtopps initialize
        [10:00:00.100 2026/12/01]INFO: [svc]: loaded C:\Windows\System32\DriverStore\FileRepository\nvdd.inf_amd64_1\nvapi64.dll
        [10:00:00.200 2026/12/01]ERROR: [jpac]: NvAPI_InitializeEx
        [10:00:00.300 2026/12/01]ERROR: [jpac]: NvAPI_InitializeEx
        [10:00:00.400 2026/12/01]ERROR: [jpac]: NvAPI_InitializeEx

        """;

    const string Book = """
        table ログ from "nvtopps.log"
          format "[{時刻:datetime HH:mm:ss.fff yyyy/MM/dd}]{重さ:level} [{発信}]: {内容}"

        table BSOD from "bsod.csv"

        """;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "nvtopps.log"), Log.Replace("\r\n", "\n"));
        File.WriteAllText(Path.Combine(dir, "bsod.csv"), "id,time\n1,2026-09-11 09:29:30\n");
        return dir;
    }

    // r76: `{{ BSOD.time }}` of a table of one row was told `first(BSOD).time`, and `first` reads on when a second row
    // comes; what was meant was the one value.
    [Fact]
    public void A_whole_column_of_a_table_of_one_row_is_told_only()
    {
        var wb = new Workbook(Book + "value t = BSOD.time\nvalue u = only(BSOD.time)\n", Dir());
        var t = Assert.IsType<ErrorValue>(wb.Values.First(v => v.Name == "t").Value);
        Assert.Contains("only(BSOD.time)", t.Message);
        Assert.IsType<DateTimeValue>(wb.Values.First(v => v.Name == "u").Value);
        // Of more rows, as before: an aggregate.
        var dir = Dir();
        File.AppendAllText(Path.Combine(dir, "bsod.csv"), "2,2026-09-12 09:29:30\n");
        var two = Assert.IsType<ErrorValue>(new Workbook(Book + "value t = BSOD.time\n", dir).Values.First(v => v.Name == "t").Value);
        Assert.DoesNotContain("only(", two.Message);
    }

    [Fact]
    public void A_match_of_words_one_part_and_words_is_told_the_find_that_says_it()
    {
        const string first = "value d = first(ログ where ドライバ is not empty).ドライバ\n";
        var wb = new Workbook(Book.Replace("{内容}\"\n", "{内容}\"\n  col ドライバ = match(内容, \"FileRepository\\\\([^\\\\]+)\\\\\")\n") + first, Dir());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR293");
        Assert.Contains("find(内容, \"FileRepository\\{ドライバ}\\\")", said.Message);
        // What it says takes the same, and is told nothing.
        var found = new Workbook(Book.Replace("{内容}\"\n", "{内容}\"\n  col ドライバ = find(内容, \"FileRepository\\{ドライバ}\\\")\n") + first, Dir());
        Assert.DoesNotContain(found.Diagnostics, d => d.Code == "SR293");
        Assert.Equal("nvdd.inf_amd64_1", Assert.IsType<TextValue>(wb.Values.First(v => v.Name == "d").Value).S);
        Assert.Equal("nvdd.inf_amd64_1", Assert.IsType<TextValue>(found.Values.First(v => v.Name == "d").Value).S);
    }

    [Theory]
    [InlineData(@"FileRepository\\([^\\]+)\\", "x", @"FileRepository\{x}\")]
    [InlineData(@"took (.+?) ms", "x", "took {x} ms")]
    [InlineData(@"code=([^,]+),", "x", "code={x},")]
    [InlineData(@"exit code (-?\d+)", "x", null)]      // a class of digits: no find
    [InlineData(@"^start (.+?) end", "x", null)]       // an anchor
    [InlineData(@"took (.+?)", "x", null)]             // nothing after the part
    [InlineData(@"a ([^,]+);", "x", null)]             // not read up to the sign after it
    [InlineData(@"(.+?) end", "x", null)]              // nothing before it
    [InlineData(@"a (b)(c) d", "x", null)]             // two groups
    [InlineData(@"a {x} ([^ ]+) b", "y", null)]        // a brace, which a format reads
    public void What_find_says_a_regular_expression_as(string rx, string name, string? format) =>
        Assert.Equal(format, Workbook.AsFind(rx, name));

    [Fact]
    public void Kinds_and_ways_typed_are_counts_typed()
    {
        var wb = new Workbook(Book + "page p\n  失敗 5 種（A・B・C・D・E）と 3 通り。\n", Dir());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR268");
        Assert.Contains("`5 種`", said.Message);
        Assert.Contains("`3 通り`", said.Message);
        Assert.Contains("countDistinct((TABLE where …).COLUMN)", said.Message);
    }

    // r76: `soro_readBook` with `rows: 0`, to see whether a book was read, threw "'1' cannot be greater than 0" on a chart.
    [Fact]
    public void A_book_of_a_chart_is_read_with_no_rows()
    {
        var wb = new Workbook(Book + "pivot 発信別 from ログ\n  rows 発信\n  col 件数 = count()\n\nchart 図 from 発信別\n  kind bar\n  y 件数\n", Dir());
        var said = TextReport.Render(wb, 0);
        Assert.Contains("chart 図: bar", said);
        Assert.Contains("columns: 発信, 件数", said);
    }

    // r76: 94 rows about one moment, cut at the `rows` asked, were said "those of the moments after it are not shown;
    // ask fewer moments", which did not say that more `rows` would give them.
    [Fact]
    public void Rows_cut_about_one_moment_are_said_to_be_cut_by_rows()
    {
        var wb = new Workbook(Book, Dir());
        var said = wb.Query("ログ around 2026-12-01 10:00:00 within 1s", 2);
        Assert.Contains("`rows` gives 2 of the 5 rows", said);
        Assert.Contains("ask with more `rows`", said);
        Assert.DoesNotContain("fewer moments", said);
    }
}
