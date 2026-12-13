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
}
