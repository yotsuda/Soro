namespace Soro.Tests;

/// <summary>
/// The 89th trial (DESIGN.md §11.345): a product's setup logs. A check written whole in a page is told the two lines it
/// is; a column of the rows among what a grouped question shows is said once, with first(…); `at` of a pivot is where a
/// row of its source is written, and refused for first(at); an empty side of `and`, `or` is an error the other side
/// decides where it can, whichever side it stands on, and says `?? false` where it is the answer.
/// </summary>
public class EightyNinthTimeTests
{
    // Attempts of two writers, in time: Update fails twice and comes back, Install fails once and comes back.
    const string Attempts = "table 試行\n  col 時刻 : datetime\n  col 種類 : text\n  col 結果 : text\n  col 失敗 = 結果 != \"ok\"\n"
        + "  - 2026-10-24 02:30:00, \"Update\", \"ok\"\n"
        + "  - 2026-10-24 02:31:00, \"Install\", \"ok\"\n"
        + "  - 2026-10-24 02:35:00, \"Update\", \"bad\"\n"
        + "  - 2026-10-24 02:36:00, \"Install\", \"bad\"\n"
        + "  - 2026-10-24 02:37:00, \"Update\", \"bad\"\n"
        + "  - 2026-10-24 02:41:00, \"Update\", \"ok\"\n"
        + "  - 2026-10-24 02:42:00, \"Install\", \"ok\"\n";

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ")[^1].Trim();

    // r89: `{{ check 失敗は一日 "…" EXPRESSION }}` was told "unexpected '…'" of its label.
    [Fact]
    public void A_check_written_whole_in_a_page_is_told_the_line_of_the_book_and_its_name()
    {
        var wb = new Workbook(Attempts, TestDirs.New());
        var said = wb.Embed("{{ check 少ない \"失敗は 3 回\" count(試行 where 失敗) = 3 }}");
        Assert.Contains("check 少ない \"失敗は 3 回\" count(試行 where 失敗) = 3", said);
        Assert.Contains("{{ check 少ない show label }}", said);
        Assert.Contains("{{ check count(試行 where 失敗) = 3 }}", said);
        // (A name the book has a check of already: its name alone.)
        var again = new Workbook(Attempts + "check 少ない \"失敗は 3 回まで\" count(試行 where 失敗) <= 3\n", TestDirs.New());
        Assert.Contains("the book has the check '少ない' already", again.Embed("{{ check 少ない \"x\" 1 = 1 }}"));
    }

    // r89: `logs show 時刻, 種類, 内容, at where … by 型` was "unknown name '時刻'" in every cell, of a column the table has.
    [Fact]
    public void A_column_of_the_rows_shown_by_groups_is_said_with_first()
    {
        var wb = new Workbook(Attempts, TestDirs.New());
        var said = wb.Query("試行 show 時刻, n = count() where 失敗 by 種類");
        Assert.Contains("'時刻' is a column of the rows, one in each, and each group has many", said);
        Assert.Contains("first(時刻)", said);
        Assert.Contains("試行 show 時刻 where 失敗", said);
        Assert.DoesNotContain("unknown name", said);
        Assert.Contains("first(at)", wb.Query("試行 show at, n = count() by 種類"));
        // (Of a group, the first: as it is.)
        Assert.Contains("2026-10-24 02:35:00", wb.Query("試行 show first(時刻) where 失敗 by 種類"));
    }

    // r89 (found trying it): `col 場所 = at` of a pivot was empty without a word.
    [Fact]
    public void Where_a_row_of_a_pivot_is_written_is_refused_for_first_at()
    {
        var wb = new Workbook(Attempts + "pivot 各 from 試行\n  rows 種類\n  col 場所 = at\n", TestDirs.New());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR208").Message;
        Assert.Contains("first(at)", said);
    }

    // r89: each recovery, as rows by a name (a subset), `試行 where 結果 = "ok" and prev(失敗 by 種類)`: the first row of each
    // writer has no row before it, and is not kept, as no row is whose condition an empty cell leaves untold (§11.407);
    // but `and` was an error on the left whatever the right said, and on the right only where the left did not decide.
    [Fact]
    public void An_empty_side_of_and_and_or_is_decided_by_the_other_side_on_either_side()
    {
        var wb = new Workbook(Attempts + "  subset 復旧 where 結果 = \"ok\" and (prev(失敗 by 種類) ?? false)\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("2", Answer(wb, "count(復旧)"));
        // (Where the other side decides, either way round.)
        Assert.Equal("1", Answer(wb, "count(試行 where 失敗 and prev(失敗 by 種類))"));
        Assert.Equal("1", Answer(wb, "count(試行 where prev(失敗 by 種類) and 失敗)"));
        // (Where it does not, either way round: untold, and the row is not kept.)
        Assert.Equal(Answer(wb, "count(試行 where (prev(失敗 by 種類) ?? false) or 失敗)"), Answer(wb, "count(試行 where prev(失敗 by 種類) or 失敗)"));
        Assert.Equal(Answer(wb, "count(試行 where 失敗 or prev(失敗 by 種類))"), Answer(wb, "count(試行 where prev(失敗 by 種類) or 失敗)"));
        Assert.Equal(Answer(wb, "count(試行 where not (prev(失敗 by 種類) ?? true))"), Answer(wb, "count(試行 where not prev(失敗 by 種類))"));
        var untold = new Workbook(Attempts + "  subset 復旧 where 結果 = \"ok\" and prev(失敗 by 種類)\n", TestDirs.New());
        Assert.DoesNotContain(untold.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("2", Answer(untold, "count(復旧)"));
        // (A column is a value, and what an empty one counts as is for the book to say.)
        Assert.Contains(new Workbook(Attempts + "  col 復 = 結果 = \"ok\" and prev(失敗 by 種類)\n", TestDirs.New()).Diagnostics, d => d.Message.Contains("write 'prev(失敗 by 種類) ?? false'"));
    }
}
