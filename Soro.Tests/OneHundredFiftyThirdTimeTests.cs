namespace Soro.Tests;

/// <summary>
/// What the 153rd reading found (Soro-Lab r153, DESIGN.md §11.539): `{{ bootDone.at }}` of a subset of one row was told
/// the columns there are, and nothing of where a row is written being a row's (`first(bootDone).at`); and a length of
/// no time at all stood on a page as a clock writes it, "0:00:00 後", beside "32秒" of the same page.
/// </summary>
public class OneHundredFiftyThirdTimeTests
{
    const string Csv = "time,level,message\n2026-09-11 09:15:05,Error,copy failed\n2026-09-11 09:15:37,Error,copy failed\n2026-09-11 09:15:37,Info,boot code done\n2026-09-11 09:16:00,Info,next\n";

    const string Under = "  col time : datetime\n  subset failed where level = \"Error\"\n  subset done where message has \"boot code done\"\n";

    static Workbook Calc(string page = "", string book = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), Csv);
        return new Workbook($"{book}{page}table logs from \"log.csv\"\n{Under}", dir);
    }

    static string Ask(Workbook wb, string question) => wb.Query(question).Split("=>")[^1].Trim().Split('\n')[0].Trim();

    [Theory]
    [InlineData("done")]
    [InlineData("failed")]
    [InlineData("logs")]
    public void Where_a_row_is_written_asked_of_a_table_is_told_to_be_of_one_row(string table)
    {
        string told = $"'{table}' has no column 'at'";
        string how = $"`at` is where one row is written, and '{table}' is all its rows: of one, first({table}).at or last({table}).at; of each, `{table} show at` in a question or on a page";
        // In a question, and in what a page quotes.
        var asked = Calc().Query($"{table}.at");
        Assert.Contains(told, asked);
        Assert.Contains(how, asked);
        var page = Calc($"page findings\n  It is at {{{{ {table}.at }}}}.\n\n");
        Assert.Contains(how, TextReport.Render(page));

        // What it says, written.
        var wb = Calc($"page findings\n  It is at {{{{ first({table}).at }}}}, and {{{{ last({table}).at }}}}.\n\n  {{{{ {table} show at }}}}\n\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("log.csv:", Ask(wb, $"first({table}).at"));
        Assert.Contains("log.csv:", wb.Query($"{table} show at"));
    }

    [Fact]
    public void Another_name_a_table_has_not_is_told_as_before()
    {
        var asked = Calc().Query("done.place");
        Assert.Contains("'done' has no column 'place'", asked);
        Assert.DoesNotContain("is where one row is written", asked);
    }

    [Fact]
    public void No_time_at_all_is_said_on_a_page_in_the_words_of_the_book()
    {
        Assert.Equal("0s", Workbook.SpanSaid(TimeSpan.Zero));
        Assert.Equal("0秒", Workbook.SpanSaid(TimeSpan.Zero, ["日", "時間", "分", "秒"]));

        const string Page = "page findings\n  Done {{ first(done).time - last(failed).time }} after the last, {{ last(failed).time - first(failed).time }} after the first.\n\n  {{ logs show message, since = time - first(failed).time }}\n\n";
        var words = TextReport.Render(Calc(Page, "book\n  spans \"d日h時間m分s秒\"\n"));
        Assert.Contains("Done 0秒 after the last, 32秒 after the first.", words);
        Assert.Contains("| copy failed | 0秒 |", words);
        Assert.DoesNotContain("0:00:00", words[words.IndexOf("Done 0秒", StringComparison.Ordinal)..]);

        var plain = TextReport.Render(Calc(Page));
        Assert.Contains("Done 0s after the last, 32s after the first.", plain);
        Assert.Contains("| copy failed | 0s |", plain);

        // An answer is as a formula writes it, with how the page says it where the book has words for it.
        Assert.Equal("0:00:00 (on a page: 0秒)", Ask(Calc(book: "book\n  spans \"d日h時間m分s秒\"\n"), "first(done).time - last(failed).time"));
        Assert.Equal("0:00:00", Ask(Calc(), "first(done).time - last(failed).time"));
    }
}
