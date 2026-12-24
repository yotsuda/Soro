using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// The 120th trial (DESIGN.md §11.418): `none(TABLE where …)`, the `?` after a column of a format, the items of a list with a
/// table between them, and what went up over time, in the overview.
/// </summary>
public class HundredTwentiethTimeTests
{
    // Forty lines a minute apart; the version goes up at the 20th.
    static readonly string Log = string.Concat(Enumerable.Range(1, 40).Select(i =>
        $"2026-01-01 10:{i:00}:00 get http://x/Client/{(i < 20 ? "26.9.1.10" : "26.10.300.4")}?os=1 from 10.0.0.{(i % 2) + 1} r\n"));

    const string Read = """
        table logs from "a.log"
          format "{time:datetime} {message}"
          col 版 = find(message, "Client/{}?")
          subset 旧 where 版 = "26.9.1.10"
          subset 無し where message has "zzz"

        pivot 版別 from logs
          rows 版
          col 件 = count()
          col 静か = none(where message has "zzz")

        """;

    static Workbook Book(string before = "", string read = Read, string? log = null)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), log ?? Log);
        return new((before + read).Replace("\r\n", "\n"), dir);
    }

    [Theory]
    [InlineData("none(無し)", "true")]
    [InlineData("none(旧)", "false")]
    [InlineData("none(logs where 版 = \"9\")", "true")]
    [InlineData("none(無し after first(logs) within 5min)", "true")]
    [InlineData("none(旧 after last(旧))", "true")]
    [InlineData("all(旧, none(無し around this within 3 rows))", "true")]
    [InlineData("all(logs by 版, none(where message has \"zzz\"))", "true")]
    [InlineData("all(版別, 静か)", "true")]
    [InlineData("none(logs show n = count() by 版 having n > 21)", "true")]
    [InlineData("none(logs show n = count() by 版 having n > 20)", "false")]
    [InlineData("not none(旧)", "true")]
    public void None_is_that_there_is_no_such_row(string question, string answer)
    {
        var wb = Book();
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> " + answer, wb.Query(question));
    }

    [Fact]
    public void One_that_does_not_hold_says_how_many_there_are_and_where_the_first_is()
    {
        var wb = Book("page findings\n  古い版は無い {{ check none(旧) }}。\n\n", Read + "check none(logs where 版 starts \"26.10\")\n");
        Assert.Contains("✗ (19 rows)", wb.Embed(wb.Decl.Pages[0].Texts[0].Text));
        Assert.Contains("there are 19 rows, the first at a.log:1", Assert.Single(wb.QuoteFindings(), d => d.Code == "SR264").Message);
        var failed = Assert.Single(wb.Diagnostics, d => d.Code == "SR401").Message;
        Assert.Contains("there are 21 rows, the first at a.log:20", failed);
        Assert.Contains("all of them: logs where 版 starts \"26.10\"", failed);
    }

    [Theory]
    [InlineData("none(logs, 版 = \"x\")", "none(logs where CONDITION)")]
    [InlineData("any(logs, 版 = \"x\")", "any(logs where CONDITION)")]
    [InlineData("none()", "write none(TABLE where …)")]
    public void A_condition_after_a_comma_is_said_with_where_it_goes(string question, string said) =>
        Assert.Contains(said, Book().Query(question));

    // One who means a column that some lines leave out is told where the format, or the find, reads nothing.
    [Fact]
    public void A_question_mark_after_a_column_is_said_where_nothing_is_read()
    {
        const string told = "is a letter the line writes";
        Assert.Contains(told, Assert.Single(Book(read: "table t from \"a.log\"\n  format \"{time:datetime} {writer}? {message}\"\n", log: Log.Replace("?", " ")).Diagnostics, d => d.Code == "SR256").Message);
        Assert.Contains(told, Assert.Single(Book(read: "table t from \"a.log\"\n  format \"{time:datetime} {message}\"\n  find message \"get{無}? http\"\n").Diagnostics, d => d.Code == "SR267").Message);
        Assert.DoesNotContain(told, Assert.Single(Book(read: "table t from \"a.log\"\n  format \"{time:datetime} [{writer}] {message}\"\n").Diagnostics, d => d.Code == "SR256").Message);
    }

    [Fact]
    public void A_table_or_a_paragraph_between_two_items_ends_no_list()
    {
        string Page(string count, string mark2, string mark3) =>
            $"page findings\n  unsortedの {count} kind:\n\n  {mark2} **甲**\n\n  {{{{ 版別 show 版 }}}}\n\n  {mark3} **乙**\n\n";
        bool Typed(string page) => Book(page).QuoteFindings().Concat(Book(page).Diagnostics).Any(d => d.Code == "SR268");
        Assert.False(Typed(Page("2", "1.", "2.")));
        Assert.False(Typed(Page("2", "-", "-")));
        Assert.True(Typed(Page("3", "1.", "2.")));
        // A numbered list goes on past a paragraph, as far as its numbers do; `1.` again is another list.
        Assert.False(Typed("page findings\n  unsortedの 2 kind:\n\n  1. 甲\n\n  甲の話。\n\n  2. 乙\n\n"));
        Assert.True(Typed("page findings\n  unsortedの 2 kind:\n\n  1. 甲\n\n  甲の話。\n\n  1. 乙\n\n"));
    }

    [Fact]
    public void What_went_up_over_time_is_in_the_overview_with_the_question_that_lists_it()
    {
        const string bare = "table logs from \"a.log\"\n  format \"{time:datetime} {message}\"\n";
        var wb = Book(read: bare);
        var overview = wb.Query("logs overview");
        Assert.Contains("## What went up over time", overview);
        Assert.Contains("2 values on 40 rows, 26.9.1.10 (from 2026-01-01 10:01", overview);
        // (The address, which comes and goes, is not one.)
        Assert.DoesNotContain("10.0.0", overview.Split("What went up")[1].Split("\n\n")[0].Replace("26.10.300", ""));
        var question = System.Text.RegularExpressions.Regex.Match(overview, "`(logs show earliest = .*? sort earliest)`").Groups[1].Value;
        var listed = wb.Query(question);
        Assert.Matches(@"26\.9\.1\.10\s.*19", listed);
        Assert.Matches(@"26\.10\.300\.4\s.*21", listed);
        // None of a day written with points, nor of a value that comes again.
        Assert.DoesNotContain("What went up", Book(read: bare, log: string.Concat(Enumerable.Range(1, 40).Select(i => $"2026-01-01 10:{i:00}:00 on {(i < 20 ? 1 : 2)}.1.2026 v{(i % 2) + 1}.0.0 x\n"))).Query("logs overview"));
    }
}
