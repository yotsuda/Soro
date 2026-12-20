namespace Soro.Tests;

/// <summary>
/// The 91st trial (DESIGN.md §11.348): a product's setup logs. An aggregate of a row under a question's `where` that asks
/// about that row, of the table asked, goes over the rows kept, and the answer says so, as of a `prev`; a name a question
/// gives a formula that a column of the table has too is said; a `?` that ends a `find`'s format is a letter; a question of
/// rows among formulas after commas is said to be asked alone.
/// </summary>
public class NinetyFirstTimeTests
{
    const string Lines = "table logs\n  col 時刻 : datetime\n  col 元 : text\n  col 種類 : text\n  col 内容 : text\n  col 版 : text\n"
        + "  - 2026-10-13 10:00:00, \"a\", \"Install\", \"start\", \"1.0\"\n"
        + "  - 2026-10-13 10:00:01, \"a\", \"Install\", \"GET /ODSP_Sync_Client/1.1?x=1\", \"1.1\"\n"
        + "  - 2026-10-17 10:00:00, \"b\", \"Update\", \"GET /ODSP_Sync_Client/1.2?x=1\", \"1.2\"\n"
        + "  - 2026-10-17 10:00:01, \"b\", \"Update\", \"done\", \"1.2\"\n";

    // r91: `last(版 before this.時刻)` under `where changed(版)` left the first row empty, the version before it being on a
    // row the condition did not keep, and nothing was said.
    [Fact]
    public void An_aggregate_asking_about_its_row_under_a_condition_is_said_to_go_over_the_rows_kept()
    {
        var wb = new Workbook(Lines, TestDirs.New());
        var said = wb.Query("logs show 時刻, 前版 = last(版 before this.時刻) where changed(版)");
        Assert.Contains("`last(版 before this.時刻)` goes over the 2 rows the condition keeps, not all of 'logs'", said);
        Assert.Contains("over all of them, `last(logs.版 before this.時刻)`", said);
        Assert.Contains("to say it goes over the rows kept, `last(版 where changed(版) before this.時刻)`", said);
        // (Each way says what it was told it says.)
        Assert.Matches(@"10:00:01\s+1\.0", wb.Query("logs show 時刻, 前版 = last(logs.版 before this.時刻) where changed(版)"));
        Assert.DoesNotContain("goes over", wb.Query("logs show 時刻, 前版 = last(logs.版 before this.時刻) where changed(版)"));
        Assert.DoesNotContain("goes over", wb.Query("logs show 時刻, 前版 = last(版 where changed(版) before this.時刻) where changed(版)"));
        // (Of `by`, and of no column: the table put in.)
        Assert.Contains("`count(logs by 元)`", wb.Query("logs show 時刻, n = count(by 元) where 内容 = \"done\""));
        // (An aggregate of the rows kept together asks about no row, and is not told; nor anything without a condition.)
        Assert.DoesNotContain("goes over", wb.Query("logs show n = count() where changed(版)"));
        Assert.DoesNotContain("goes over", wb.Query("logs show 時刻, 前版 = last(版 before this.時刻)"));
    }

    // r91: `by 種類 = match(内容, "…")` of a table whose `filename` made 種類; a `where 種類 = …` beside it reads the column.
    [Fact]
    public void A_name_a_question_gives_that_a_column_has_is_said()
    {
        var wb = new Workbook(Lines, TestDirs.New());
        Assert.Contains("'種類' is a column of 'logs' too: here it is `upper(内容)`, and the condition reads the column",
            wb.Query("logs show n = count() where 種類 = \"Update\" by 種類 = upper(内容)"));
        Assert.Contains("'種類' is a column of 'logs' too: here it is `upper(内容)`; another name",
            wb.Query("logs show 時刻, 種類 = upper(内容)"));
        // (The column itself, or of it: the same thing said otherwise.)
        Assert.DoesNotContain("is a column of 'logs' too", wb.Query("logs show n = count() by 種類 = upper(種類)"));
        Assert.DoesNotContain("is a column of 'logs' too", wb.Query("logs show n = count() by 種類"));
    }

    // r91: `find(内容, "ODSP_Sync_Client/{}?")` was refused as a column some lines leave out: the `?` of a URL.
    [Fact]
    public void A_question_mark_that_ends_a_find_is_a_letter()
    {
        var wb = new Workbook(Lines + "  col v = find(内容, \"ODSP_Sync_Client/{}?\")\n", TestDirs.New());
        Assert.EndsWith("=> 2", wb.Query("count(logs where v is not empty)"));
        Assert.EndsWith("=> \"1.1\"", wb.Query("first(logs where v is not empty).v"));
        Assert.EndsWith("=> \"1.2\"", wb.Query("last(logs where v is not empty).v"));
        // (In a format of a whole line, still said: there a `?` is a column some lines leave out, written where no bracket is.)
        var refused = new Workbook("table t from \"x.log\"\n  format \"{発信}? {内容}\"\n", TestDirs.New());
        Assert.Contains(refused.Diagnostics, d => d.Message.Contains("a `?` goes after a bracket"));
    }

    // r91: `count(…), logs show …` was "unexpected 'show'".
    [Fact]
    public void A_question_of_rows_among_formulas_is_said_to_be_asked_alone()
    {
        var wb = new Workbook(Lines, TestDirs.New());
        Assert.Contains("'logs show 時刻 where changed(版)' is a question of the rows of 'logs', which is asked alone",
            wb.Query("count(logs), logs show 時刻 where changed(版)"));
    }
}
