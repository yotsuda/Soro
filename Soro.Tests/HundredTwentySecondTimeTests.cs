using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// The 122nd trial (DESIGN.md §11.423): a column that asks for a row and is given none on any row, how long the rows a
/// window of so many rows missed are away, the row nearest before one, and an aggregate of an aggregate with `by`.
/// </summary>
public class HundredTwentySecondTimeTests
{
    // Two files alike: three warnings (two of them ten seconds apart), and four lines that say an end.
    static string Log(int day) => string.Concat(new[] { "10:00:00 W warn a", "10:00:05 I exiting hr=0", "10:00:10 W warn b", "10:00:20 I exiting hr=0", "12:00:00 W warn c", "12:00:30 I exiting hr=0", "13:00:00 I exiting hr=0" }
        .Select(line => $"2026-12-0{day} {line}\n"));

    const string Read = """
        table logs from "?.log"
          format "{時刻:datetime yyyy-MM-dd HH:mm:ss} {lv} {内容}"
          col 元 = file()
          subset 終了 where 内容 has "exiting"
          subset 警告 where lv = "W"
          subset 無 where 内容 has "nothing says this"

        """;

    static Workbook Book(string more = "", string before = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), Log(1));
        File.WriteAllText(Path.Combine(dir, "b.log"), Log(2));
        return new((before + Read + more).Replace("\r\n", "\n"), dir);
    }

    const string Pair = "pair 回 from 警告\n  by 元\n  run 開始 to 終わり gap 1min\n";

    [Fact]
    public void A_column_that_asks_for_a_row_and_finds_none_on_any_row_is_told()
    {
        var wb = Book(Pair + "  col 回復 = first(終了 after this within 1s same 元).時刻\n  col 行 = last(無 before this)\n  col 次 = first(終了 after this within 1min same 元)\n  col 次の時刻 = 次.時刻\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var said = wb.Diagnostics.Where(d => d.Code == "SR321").Select(d => d.Message).ToList();
        Assert.Equal(2, said.Count);
        Assert.Contains("'回復' is empty on each of the 4 rows of '回': `first(終了 after this within 1s same 元)` finds no row for any of them, of the 8 of '終了'", said[0]);
        Assert.Contains("`回 top 3`, `終了 top 3`", said[0]);
        Assert.Contains("'行' is empty on each of the 4 rows of '回': `last(無 before this)` finds no row for any of them, and '無' has no row at all", said[1]);
        // One row that finds one, and the column is as it should be; a table of no rows has no row to be empty on.
        Assert.DoesNotContain(Book("table 後 from 警告\n  col 前 = last(終了 before this same 元).時刻\n\ntable 空 from 無\n  col 前 = last(終了 before this).時刻\n").Diagnostics, d => d.Code == "SR321");
    }

    [Fact]
    public void Rows_a_window_of_so_many_rows_missed_are_told_in_time_too()
    {
        // The last line of each file: the one above it is an end too, and the warning two rows up is half an hour before.
        var answer = Book().Query("all(終了, any(警告 before this within 1 rows same 元))");
        Assert.Contains("not so of 2 rows", answer);
        Assert.Contains("without `within 1 rows`, each of them has one, the farthest 2 rows before its row (a.log:7), in time 1:00:00", answer);
        // One row alone.
        Assert.Contains("the nearest is 2 rows before it, 1:00:00 in time", Book().Query("all(終了 where 元 = \"a.log\", any(警告 before this within 1 rows same 元))"));
        // A window of time says the time, once.
        Assert.DoesNotContain("in time", Book().Query("all(終了, any(警告 before this within 1min same 元))"));
    }

    [Theory]
    [InlineData("nearest")]
    [InlineData("closest")]
    [InlineData("previous")]
    public void The_row_nearest_before_a_row_is_the_last_before_it(string name)
    {
        var wb = Book();
        Assert.Contains($"unknown function '{name}': the row nearest before a row is last(TABLE before this), the one nearest after it first(TABLE after this)", wb.Query($"警告 show x = {name}(終了 before this same 元).時刻"));
        // What it says to write: the end before each warning, and how long before.
        Assert.Matches(@"10:00:10\s+0:00:05", wb.Query("警告 show 時刻, 前 = 時刻 - last(終了 before this same 元).時刻 where 元 = \"a.log\""));
    }

    [Fact]
    public void A_quote_stands_against_the_letters_after_it()
    {
        // (As Japanese is written; the handbook's examples all had a blank, and whether one was needed was a guess.)
        var wb = Book(before: "value 窓 = 5min\nspans \"d日h時間m分s秒\"\n\npage 所見\n  警告は{{ count(警告) }}行、{{ 窓 }}以内に終わる{{ check all(警告, any(終了 after this within 窓 same 元)) }}。\n\n");
        Assert.DoesNotContain(wb.Diagnostics.Concat(wb.QuoteFindings()), d => d.Severity != Severity.Info);
        Assert.Contains("警告は6行、5分以内に終わる✓。", wb.Embed(wb.Decl.Pages[0].Texts[0].Text));
    }

    [Fact]
    public void An_aggregate_of_an_aggregate_with_by_is_told_as_the_question_of_groups_it_is()
    {
        var wb = Book();
        Assert.Contains("over the groups, only(logs show countDistinct(lv) by 元)", wb.Query("only(countDistinct(logs.lv) by 元)"));
        Assert.Contains("=> 2", wb.Query("only(logs show countDistinct(lv) by 元)"));
        Assert.Contains("over the groups, max(logs show count() where lv = \"W\" by 元), only(…)", wb.Query("max(count(logs where lv = \"W\") by 元)"));
        Assert.Contains("=> 3", wb.Query("max(logs show count() where lv = \"W\" by 元)"));
        // (Of a table or a column alone, as before.)
        Assert.Contains("over the groups, only(logs show count() by 元), max(…)", wb.Query("count(logs by 元)"));
    }
}
