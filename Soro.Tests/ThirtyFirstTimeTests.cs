using System.Text;

namespace Soro.Tests;

/// <summary>What the 31st trial reported (Soro-Lab r31, DESIGN.md §11.157): the lines inside the sections of a log, asked for as rows for the third time.</summary>
public class ThirtyFirstTimeTests
{
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Trim())];
    static string Asked(Workbook wb, string book, string question) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    // Five sections a minute apart, the n-th taking n seconds; the second holds two lines of `!!!` and one of `!`, and
    // ends well; the fourth fails.
    static string Sections() => string.Concat(Enumerable.Range(1, 5).Select(i =>
        $">>>  [{(i == 3 ? "Cleanup Handler" : "Device Install")} - C:\\drv\\pack{i}\\dev{i}.inf]\n>>>  Section start 2026/09/11 10:0{i}:00.000\n     dvs: checking\n"
        + (i == 2 ? "!!!  dvi: Device not started: CM_PROB_FAILED_START\n!    inf: old schema\n!!!  inf: Failed to open key\n" : "")
        + $"<<<  Section end 2026/09/11 10:0{i}:0{i}.000\n<<<  [Exit status: {(i == 4 ? "FAILURE(0x00000103)" : "SUCCESS")}]\n\n"));

    const string Book =
        "table 節 from \"setupapi.dev.log\"\n  start \">>>  [{題}]\"\n  find \">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n  find \"<<<  Section end {ended:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n"
        + "  find \"<<<  [Exit status: {状態:word}({code})?\"\n  end \"<<<  [Exit status\"\n  level \"^!!!\" Error, \"^!\\s\" Warn\n  col took = ended - time\n  col 名 = rightOfLast(題, \"\\\")\n  col 道 = leftOfLast(題, \"\\\")\n  sort time\n";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.log"), "[Device Install Log]\n\n" + Sections(), new UTF8Encoding(false));
        return dir;
    }

    [Fact]
    public void The_lines_inside_sections_are_rows_each_with_the_section_it_is_in()
    {
        var dir = Dir();
        string book = Book + "table 印行 from \"setupapi.dev.log\"\n  lines \"^!!!\"\n  format \"!!!  {writer}: {body}\"\n  col 題 = rowOf(節).題\n  col time = rowOf(節).time\n  col 状態 = rowOf(節).状態\n  sort time\n";
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        Assert.Equal(["dvi", "inf"], Column(wb, "印行", "writer"));
        Assert.Equal(["Device not started: CM_PROB_FAILED_START", "Failed to open key"], Column(wb, "印行", "body"));
        Assert.All(Column(wb, "印行", "題"), t => Assert.Equal("Device Install - C:\\drv\\pack2\\dev2.inf", t));
        Assert.All(Column(wb, "印行", "time"), t => Assert.Equal("2026-09-11 10:02:00", t));
        Assert.All(Column(wb, "印行", "状態"), s => Assert.Equal("SUCCESS", s));
        // Where the line is written, and where its section begins.
        Assert.Matches(@"setupapi\.dev\.log:12\s+setupapi\.dev\.log:9$", Asked(wb, book, "印行 show at, 節 = rowOf(節).at where body has \"CM_PROB\""));
        // Of what is no table, or of a row of no file, it is said.
        Assert.Contains("rowOf(TABLE)", Asked(wb, book, "印行 show x = rowOf(body).題 top 1"));
    }

    [Fact]
    public void A_section_is_as_grave_as_the_lines_it_holds()
    {
        var dir = Dir();
        var wb = new Workbook(Book, dir);
        NoErrors(wb);
        // (The second ends well with lines of `!!!` in it; the fourth fails with none.)
        Assert.Equal(["Info", "Error", "Info", "Info", "Info"], Column(wb, "節", "level"));
        Assert.Contains("=> 1", Asked(wb, Book, "count(節 where level = \"Error\" and 状態 = \"SUCCESS\")"));
        string Wrong(string under) => string.Join("\n", new Workbook(Book.Replace("  level \"^!!!\" Error, \"^!\\s\" Warn\n", under), dir).Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));
        Assert.Contains("'Bad' is no level", Wrong("  level \"^!!!\" Bad\n"));
        Assert.Contains("write each pattern in quotes with the level", Wrong("  level ^!!! Error\n"));
        Assert.Contains("'level' is a column of '節' already", Wrong("  level \"^!!!\" Error\n  col level = \"x\"\n"));
    }

    [Fact]
    public void Any_aggregate_takes_after_and_before_and_first_takes_the_most_by_a_column()
    {
        var dir = Dir();
        string book = "mark 印 = first(節 where 題 starts \"Cleanup\")\n" + Book;
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        // (What `first` took, `count` refused.)
        Assert.Contains("=> 2", Asked(wb, book, "count(節 where 題 starts \"Device\" after 印)"));
        Assert.Contains("=> 1", Asked(wb, book, "count(節 where 題 starts \"Device\" after 印 within 90s)"));
        Assert.Contains("=> 2", Asked(wb, book, "count(節 before 印)"));
        Assert.Contains("=> 0:00:09", Asked(wb, book, "sum(節.took after 印)"));
        // The row of the most, or the least, by a column: named by what it is.
        Assert.Contains("10:05:00", Asked(wb, book, "largest(節 where 題 starts \"Device\", took).time"));
        Assert.Contains("10:01:00", Asked(wb, book, "smallest(節 where 題 starts \"Device\", took).time"));
        Assert.Contains("10:05:00", Asked(wb, book, "largest(節, took).time"));
        Assert.Contains("10:01:00", Asked(wb, book, "smallest(節, took).time"));
        Assert.Contains("'sort' belongs to", Asked(wb, book, "max(節.took sort time desc)"));
        Assert.Contains("has no column 'x' to sort by", Asked(wb, book, "smallest(節, x).time"));
    }

    [Fact]
    public void The_end_of_a_path_and_a_backslash_that_is_one()
    {
        var dir = Dir();
        var wb = new Workbook(Book, dir);
        NoErrors(wb);
        Assert.Equal("dev1.inf", Column(wb, "節", "名")[0]);
        Assert.Equal("Device Install - C:\\drv\\pack1", Column(wb, "節", "道")[0]);
        // (A part of a path between two `\`: written right, with the `\` a pattern doubles. It was told it was not.)
        var path = Asked(wb, Book, "count(節 where match(題, \"- ([^\\\\]+\\\\[^\\\\]+)\") is not empty)");
        Assert.Contains("=> 5", path);
        Assert.DoesNotContain("the pattern writes", path);
        // (`C:\\drv`: a `\` and then d, which is there.)
        Assert.DoesNotContain("the pattern writes", Asked(wb, Book, "count(節 where match(題, \"C:\\\\drv\") is not empty)"));
        // (`\\w`, which finds nothing: told.)
        Assert.StartsWith("(the pattern writes `\\\\w`", Asked(wb, Book, "count(節 where match(題, \"Device \\\\w+\") is not empty)"));
    }

    [Fact]
    public void The_draft_of_sections_has_the_lines_of_their_marks_as_a_table()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.log"), "[Device Install Log]\n\n" + string.Concat(Enumerable.Repeat(Sections(), 3)), new UTF8Encoding(false));
        var said = Inspector.Describe(dir).Replace("\r\n", "\n");
        string book = said[(said.IndexOf("```soro\n", StringComparison.Ordinal) + 8)..said.LastIndexOf("```", StringComparison.Ordinal)];
        Assert.Contains("  col marks = matchCount(message, \"^!!!\")", book);
        // (Between its pattern and its sort, two remarks: whose its columns are, and `above`. §11.163.)
        Assert.Matches("table setupapi_dev_lines from setupapi_dev lines \"\\^!!!\"\n  pattern \"\\^!!!\\\\s\\*\\(\\?<message>\\.\\*\\)\\$\"\n(  //[^\n]*\n){2}  sort time\n", book);
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        Assert.Equal(6, wb.FindTable("setupapi_dev_lines")!.RowCount);
        Assert.All(Column(wb, "setupapi_dev_lines", "title"), t => Assert.EndsWith("dev2.inf", t));
    }
}
