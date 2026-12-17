using System.Text;

namespace Soro.Tests;

/// <summary>What the 34th trial reported (Soro-Lab r34, DESIGN.md §11.160): the month of any year, and a claim with what it came to.</summary>
public class ThirtyFourthTimeTests
{
    static string Asked(Workbook wb, string book, string question) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    const string Book = "table t from t.csv\n  col 失敗 = 状態 = \"FAILURE\"\n";

    static string Dir(string rows)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "時刻,状態\n" + rows, new UTF8Encoding(false));
        return dir;
    }

    [Fact]
    public void A_month_of_any_year_is_said_where_the_rows_are_of_more_than_one()
    {
        // (April of 2024 and April of 2026 were one group, and nothing said so.)
        var wb = new Workbook(Book, Dir("2024-04-01 07:00:00,SUCCESS\n2026-04-02 08:00:00,FAILURE\n2026-09-11 09:00:00,FAILURE\n"));
        var said = Asked(wb, Book, "t show n = count() by 月 = 時刻.month");
        Assert.Contains("(`時刻.month` is the month of any year: the rows of 't' are of 2024 to 2026, and the same month of each is one group. By the month of a year: `by 月 = 時刻.yearMonth`)", said);
        Assert.Matches(@"\n\s+4\s+2\n", said);
        Assert.DoesNotContain("of any year", Asked(wb, Book, "t show n = count() by 月 = 時刻.yearMonth"));
        // The day of any month, alike.
        Assert.Contains("(`時刻.day` is the day of any month: the rows of 't' are of 2024-04 to 2026-09", Asked(wb, Book, "t show n = count() by 時刻.day"));
        // Rows of one year: nothing to say.
        var one = new Workbook(Book, Dir("2026-04-01 07:00:00,SUCCESS\n2026-04-02 08:00:00,FAILURE\n2026-09-11 09:00:00,FAILURE\n"));
        Assert.DoesNotContain("of any year", Asked(one, Book, "t show n = count() by 月 = 時刻.month"));
        Assert.Contains("of any month", Asked(one, Book, "t show n = count() by 日 = 時刻.day"));
        var month = new Workbook(Book, Dir("2026-04-01 07:00:00,SUCCESS\n2026-04-02 08:00:00,FAILURE\n"));
        Assert.DoesNotContain("of any month", Asked(month, Book, "t show n = count() by 日 = 時刻.day"));
    }

    [Fact]
    public void A_claim_is_shown_with_what_it_came_to_and_a_condition_named_once_is_read_by_all_that_ask()
    {
        var wb = new Workbook(Book, Dir("2026-04-01 07:00:00,SUCCESS\n2026-04-02 08:00:00,FAILURE\n2026-09-11 09:00:00,FAILURE\n"));
        // (`0 件 ✓`: the number and the claim of it were written apart, the formula twice.)
        Assert.Equal("Later: 0 ✓. All: 3 ✗.", wb.Embed("Later: {{ check count(t where 失敗 and 時刻 > 2026-12-01) = 0 show }}. All: {{ check count(t) = 0 show }}.").Trim());
        // Without `show`, as before: the sign, and what it came to where it does not hold.
        Assert.Equal("✓ and ✗ (count(t) is 3)", wb.Embed("{{ check count(t) = 3 }} and {{ check count(t) = 0 }}").Trim());
        // A condition that is a column: the first, the last and how many of its rows, the condition written once.
        Assert.Contains("=> 2", Asked(wb, Book, "count(t where 失敗)"));
        Assert.Contains("2026-04-02", Asked(wb, Book, "first(t where 失敗).時刻"));
        Assert.Contains("2026-09-11", Asked(wb, Book, "last(t where 失敗).時刻"));
        Assert.Contains("=> 1", Asked(wb, Book, "count(t where not 失敗)"));
    }

    [Fact]
    public void A_text_quotes_a_chart_as_its_name_and_the_numbers_it_draws()
    {
        // (DESIGN.md §11.162: a table was quoted in a page, and a chart was "unknown name".)
        const string book = "page 所見\n  ```md\n  Failures by day:\n\n  {{ 日別の失敗 }}\n\n  and `{{ 日別の失敗 }}`\n  ```\n\n"
            + "pivot 日別 from t\n  rows 日 = 時刻.date\n  col 件数 = count()\n  col 失敗数 = count(where 失敗)\n\nchart 日別の失敗 from 日別\n  kind bar\n  y 件数, 失敗数\n\n" + Book;
        var wb = new Workbook(book, Dir(string.Concat(Enumerable.Range(1, 25).Select(d => $"2026-04-{d:00} 07:00:00,{(d % 5 == 0 ? "FAILURE" : "SUCCESS")}\n"))));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var shown = wb.Embed("Failures by day:\n\n{{ 日別の失敗 }}\n").Replace("\r\n", "\n");
        // The line that names it (what the preview knows the chart by, and draws in its place), then its numbers, as many
        // as of a table quoted, and how many more there are.
        Assert.Contains($"\n\n**{Workbook.ChartCaption}日別の失敗** (bar)\n\n| 日 | 件数 | 失敗数 |\n|---|---:|---:|\n| 2026-04-01 | 1 | 0 |\n", shown);
        Assert.Contains("| 2026-04-05 | 1 | 1 |\n", shown);
        // (Of more places than are shown: those of the largest numbers, in their order, and what the rest are. The first twenty
        // of five hundred days were twenty days of nothing, and the one high day was not among them.)
        // (Along days, what is left out is a line where it stands, with what its days come to: DESIGN.md §11.294.)
        Assert.Contains("| 2026-04-19 | 1 | 0 |\n| 2026-04-20 … 2026-04-25 (6) | 1 | ≤ 1 |\n", shown);
        Assert.Contains("\n*… 19 of 25 日 (2026-04-01 to 2026-04-25), the largest; where ", shown);
        Assert.Contains(" stands, so many are left out, none of them over 1*", shown);
        Assert.DoesNotContain("| 2026-04-21 |", shown);
        // Not between backticks: said, as of a table.
        Assert.Contains("a chart does not go between backticks", wb.Embed("`{{ 日別の失敗 }}`"));
    }

    [Fact]
    public void A_chart_of_many_places_is_read_by_its_largest()
    {
        // (Fifty-one days, two of them high: the first twenty would be twenty days of nothing.)
        var days = Enumerable.Range(0, 60).Select(i => new DateTime(2026, 4, 1).AddDays(i)).ToList();
        string rows = string.Concat(days.SelectMany((d, i) => Enumerable.Repeat($"{d:yyyy-MM-dd} 07:00:00,{(i == 45 ? "FAILURE" : "SUCCESS")}\n", i == 45 ? 30 : i == 50 ? 7 : i % 10 == 0 ? 1 : 0)));
        const string book = "pivot 日別 from t\n  rows 日 = 時刻.date every day\n  col 件数 = count()\n\nchart 日別の件数 from 日別\n  kind bar\n  y 件数\n\n" + Book;
        var wb = new Workbook(book, Dir(rows));
        var c = Assert.Single(wb.Charts);
        Assert.Equal(51, c.Categories.Count);
        var (places, said) = Workbook.ChartRead(c, 20);
        // (Along days: the days of something, and a line for each stretch of nothing between them. §11.294.)
        Assert.Equal([0, 10, 20, 30, 40, 45, 50], places);
        Assert.Equal("7 of 51 日 (2026-04-01 to 2026-05-21), the largest; where `…` stands, so many are left out, all of them 0", said);
        // In a text, and where the book is read.
        var shown = wb.Embed("{{ 日別の件数 }}").Replace("\r\n", "\n");
        Assert.Contains("| 2026-05-16 | 30 |\n", shown);
        Assert.Contains("| 2026-05-21 | 7 |\n", shown);
        Assert.Contains("| 2026-05-12 … 2026-05-15 (4) | 0 |\n| 2026-05-16 | 30 |\n", shown);
        Assert.Contains("*… 7 of 51 日 (2026-04-01 to 2026-05-21), the largest; where ", shown);
        var read = TextReport.Render(wb, 20).Replace("\r\n", "\n");
        Assert.Matches(@"2026-05-16\s+30\n", read);
        Assert.Contains("\n  … 7 of 51 日 (2026-04-01 to 2026-05-21), the largest; where `…` stands, so many are left out, all of them 0\n", read);
        // Of few, all of them and nothing more.
        Assert.Null(Workbook.ChartRead(c, 51).Said);
    }

    [Fact]
    public void A_chart_cut_before_its_largest_number_says_so()
    {
        // (987 days, the first 500 drawn: all but one of them nothing, and the day of 1,117 not drawn. "The first 500 are
        // drawn" was all that was said, as a thing to know and no more.)
        const string book = "pivot 日別 from t\n  rows 日 = 時刻.date every day\n  col 件数 = count()\n\nchart 日別の件数 from 日別\n  kind bar\n  y 件数\n\n" + Book;
        var late = new Workbook(book, Dir("2024-01-01 07:00:00,SUCCESS\n" + string.Concat(Enumerable.Repeat("2026-01-10 07:00:00,FAILURE\n", 9))));
        var said = Assert.Single(late.Diagnostics, d => d.Code == "SR901");
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.Contains("has 741 places along the bottom: the first 500 are drawn (2024-01-01 to 2025-05-14). The largest number of the chart is among the 241 not drawn: 9 at 2026-01-10, and none of those drawn is over 1.", said.Message);
        Assert.Contains("a `where` of the pivot", said.Message);
        // Where what is left out is the lesser: a thing to know, with how much it is.
        var early = new Workbook(book, Dir(string.Concat(Enumerable.Repeat("2024-01-01 07:00:00,FAILURE\n", 9)) + "2026-01-10 07:00:00,SUCCESS\n"));
        var known = Assert.Single(early.Diagnostics, d => d.Code == "SR901");
        Assert.Equal(Severity.Info, known.Severity);
        Assert.Contains("None of the 241 not drawn is over 1 (the largest drawn is 9)", known.Message);
    }
}
