namespace Soro.Tests;

/// <summary>
/// The 113th trial (DESIGN.md §11.409): how far is said in rows as in time, `after this within 1 rows`, wherever `within`
/// stands; the rows of a condition by `(TABLE where …)`; and what the findings of a page say of `直後`, of a count within
/// a pair, and of a text cut out.
/// </summary>
public class HundredThirteenthTimeTests
{
    // Two files whose lines are written in turns within one second: the line after another is not told by time.
    const string Read = """
        table 記録 from "*.log"
          format "{時刻:datetime} {重さ} {内容}"
          col 元 = file()
          subset 失敗 where 重さ = "Error"
          subset 回復 where 内容 has "recovered"

        """;

    const string A = "2026-01-01 10:00:00 Info begin\n2026-01-01 10:00:00 Error a1 failed\n2026-01-01 10:00:00 Info a1 recovered\n2026-01-01 10:00:00 Info work\n"
        + "2026-01-01 10:00:00 Error a2 failed\n  at Some.Place()\n2026-01-01 10:00:00 Info between\n2026-01-01 10:00:00 Info a2 recovered\n";
    const string B = "2026-01-01 10:00:00 Error b1 failed\n2026-01-01 10:00:00 Info end\n";

    static string Lf(string text) => text.Replace("\r\n", "\n");

    static Workbook Book(string more = "", string page = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), A);
        File.WriteAllText(Path.Combine(dir, "b.log"), B);
        return new(Lf(page) + Lf(Read) + Lf(more), dir);
    }

    static string Ask(Workbook wb, string question) => wb.Query(question).Split("=>")[^1].Trim().Split('\n')[0].Trim();

    static string At(Workbook wb, string rows)
    {
        var said = Lf(wb.Query(rows.Contains(" show ") ? rows : "記録 show at" + rows["記録".Length..]));
        return string.Join(" ", said.Split('\n').Skip(2).Select(l => l.Trim().Replace("* ", "*").Replace(" ", "")).TakeWhile(l => l.Length > 0 && !l.StartsWith('(')));
    }

    static void NoErrors(Workbook wb) => Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);

    [Fact]
    public void How_far_is_said_in_rows()
    {
        var wb = Book("  col 次で回復 = any(回復 after this within 1 rows same 元)\n  col 近く = count(記録 around this within 1 rows)\n");
        NoErrors(wb);
        // a1 is followed by its recovery, a2 has a line between (and one more under it that is no row).
        Assert.Equal("1", Ask(wb, "count(失敗 where 次で回復)"));
        Assert.Equal("2", Ask(wb, "count(失敗 where any(回復 after this within 2 rows same 元))"));
        Assert.Equal("false", Ask(wb, "all(失敗, any(回復 after this within 1 rows same 元))"));
        // (Itself, and one on each side: two at each end of the table.)
        Assert.Equal("2", Ask(wb, "first(記録).近く"));
        Assert.Equal("3", Ask(wb, "max(記録.近く)"));
        Assert.Equal("a.log:3 a.log:4", At(wb, "記録 after \"a.log:2\" within 2 rows"));
        Assert.Equal("a.log:1", At(wb, "記録 before \"a.log:2\" within 5 rows"));
        Assert.Equal("*a.log:5 a.log:7", At(wb, "記録 around \"a.log:5\" after 1 rows"));
        Assert.Equal("a.log:1 *a.log:2 a.log:3 a.log:4", At(wb, "記録 around first(失敗) before 3 rows after 2 rows"));
    }

    [Fact]
    public void A_count_of_rows_that_goes_on_into_another_file_is_told()
    {
        Assert.Contains("within 1 rows same 元`", Book().Query("count(失敗 where any(回復 after this within 1 rows))"));
        Assert.DoesNotContain("another file", Book().Query("count(失敗 where any(回復 after this within 1 rows same 元))"));
    }

    [Fact]
    public void How_many_may_be_a_value_and_is_whole()
    {
        var wb = Book("\nvalue 幅 = 2\n");
        Assert.Equal("a.log:3 a.log:4", At(wb, "記録 after \"a.log:2\" within 幅 rows"));
        Assert.Contains("whole number", wb.Query("記録 around first(失敗) within 1.5 rows"));
        Assert.Contains("both sides", wb.Query("記録 around first(失敗) before 1 rows after 2s"));
    }

    [Fact]
    public void The_rows_are_those_of_the_table_a_subset_is_of()
    {
        var wb = Book();
        // (The failure next to the first is three rows on: none within one row of it.)
        Assert.Equal("1", Ask(wb, "count(失敗 around first(失敗) within 1 rows)"));
        Assert.Equal("2", Ask(wb, "count(失敗 around first(失敗) within 3 rows)"));
        Assert.Equal("0", Ask(wb, "count(記録 where 失敗 after first(失敗) within 1 rows)"));
    }

    [Fact]
    public void The_rows_of_a_condition_are_what_they_are_about()
    {
        var wb = Book("\ntable 前後 from 記録\n  where around (記録 where 重さ = \"Error\") within 1 rows same 元\n");
        NoErrors(wb);
        const string Rows = "a.log:1 *a.log:2 a.log:3 a.log:4 *a.log:5 a.log:7 *b.log:1 b.log:2";
        Assert.Equal(Rows, At(wb, "記録 around 失敗 within 1 rows same 元"));
        Assert.Equal(Rows, At(wb, "記録 around (記録 where 重さ = \"Error\") within 1 rows same 元"));
        Assert.Equal("8", Ask(wb, "count(前後)"));
        Assert.Equal("8", Ask(wb, "count(記録 around 失敗 within 1 rows same 元)"));
        // Without `same`, the last row of a.log is beside the first of b.log.
        Assert.Equal("9", Ask(wb, "count(記録 around 失敗 within 1 rows)"));
        // And in time, the rows of a condition are their times.
        Assert.Equal("9", Ask(wb, "count(記録 around (記録 where 重さ = \"Error\") within 1s)"));
    }

    [Fact]
    public void The_marked_rows_are_shown_so()
    {
        var wb = Book("  mark where 失敗\n");
        NoErrors(wb);
        Assert.Equal("a.log:1 *a.log:2 a.log:3 a.log:4 *a.log:5 a.log:7 *b.log:1 b.log:2", At(wb, "記録 marked within 1 rows same 元"));
        // (What a `where` leaves out is counted, and not shown.)
        Assert.Equal("a.log:1 a.log:3 a.log:4 a.log:7 b.log:2", At(wb, "記録 show at where not 失敗 marked within 1 rows same 元"));
        Assert.Contains("記録 marked within 5 rows", wb.Query("記録 marked 5"));
        Assert.Contains("within 5 rows", Workbook.Unreadable("記録 marked 5"));
        Assert.Null(Workbook.Unreadable("記録 marked within 5 rows"));
        Assert.Null(Workbook.Unreadable("記録 around (記録 where 重さ = \"Error\") within 5 rows same 元"));
    }

    [Fact]
    public void A_page_quotes_them_with_a_star()
    {
        var wb = Book(page: "page 所見\n  {{ 記録 show 内容 around first(失敗) within 1 rows }}\n\n");
        NoErrors(wb);
        Assert.Contains("| ★ | a1 failed |", Lf(wb.Embed("{{ 記録 show 内容 around first(失敗) within 1 rows }}")));
    }

    [Fact]
    public void Rows_are_not_counted_from_a_time()
    {
        var wb = Book("\npair 回 from 失敗\n  run 開始 to 終了 gap 10min\n");
        Assert.Contains("within 30s", wb.Query("count(記録 around 失敗.時刻 within 3 rows)"));
        Assert.Contains("within 30s", wb.Query("count(記録 after 2026-01-01 10:00:00 within 3 rows)"));
        Assert.Contains("is of one row", wb.Query("count(記録 after 失敗 within 3 rows)"));
        // Of a row of a pair, the rows after its last and before its first.
        Assert.Equal("b.log:2", At(wb, "記録 after first(回) within 3 rows"));
        Assert.Equal("a.log:1", At(wb, "記録 before first(回) within 3 rows"));
    }

    static List<string> Said(Workbook wb, string code) => [.. wb.Diagnostics.Where(d => d.Code == code).Select(d => d.Message)];

    [Theory]
    [InlineData("失敗の直後に回復している {{ check all(失敗, any(回復 after this within 窓)) }}。", true)]
    [InlineData("失敗の直後に回復している。{{ check all(失敗, any(回復 after this within 5min)) }}", true)]
    [InlineData("It recovers right after {{ check all(失敗, any(回復 after this within 窓)) }}.", true)]
    [InlineData("失敗の直後（{{ 窓 }} 以内）に回復している {{ check all(失敗, any(回復 after this within 窓)) }}。", false)]
    [InlineData("失敗の直後に回復している {{ check all(失敗, any(回復 after this within 15 rows)) }}。", false)]
    [InlineData("失敗の直後に回復している {{ check all(失敗, any(回復 after this within 1s)) }}。", false)]
    [InlineData("失敗のあと回復している {{ check all(失敗, any(回復 after this within 窓)) }}。", false)]
    public void Straight_after_is_not_a_long_window(string sentence, bool told)
    {
        var wb = Book("\nvalue 窓 = 5min\n", $"page 所見\n  {sentence}\n\n");
        Assert.Equal(told, Said(wb, "SR317").Count == 1);
    }

    [Fact]
    public void A_count_and_a_length_typed_are_said_of_the_pair_there_is()
    {
        const string Page = "page 所見\n  1 回に 3 回試し、35 秒かかった。\n\n";
        var wb = Book("\npair 回 from 失敗\n  run 開始 to 終了 gap 10min\n", Page);
        Assert.Contains("`col 試行 = count(記録 where … during this)`", Assert.Single(Said(wb, "SR268")));
        Assert.Contains("`col 長さ = 終了 - 開始`", Assert.Single(Said(wb, "SR270")));
        Assert.DoesNotContain("試行 = count", Assert.Single(Said(Book("", Page), "SR268")));
    }

    [Fact]
    public void What_cuts_a_text_out_is_said_by_find()
    {
        var wb = Book();
        foreach (var name in new[] { "between", "extract", "substring", "split" })
            Assert.Contains("find(TEXT, \"from {} to\")", wb.Query($"{name}(\"a\", \"b\", \"c\")"));
    }

    [Fact]
    public void A_subset_a_run_is_of_hides_what_its_table_hides()
    {
        var wb = Book("\npair 回 from 失敗\n  run 開始 to 終了 gap 10min\n  col 件数 = count(失敗 during this)\n");
        NoErrors(wb);
        Assert.Equal(wb.FindTable("回復")!.Shown.Select(c => c.Name), wb.FindTable("失敗")!.Shown.Select(c => c.Name));
    }

    [Fact]
    public void A_claim_not_so_says_how_its_rows_are_seen_where_they_stand()
    {
        var said = Book().Query("all(失敗, any(回復 after this within 1 rows same 元))");
        var question = System.Text.RegularExpressions.Regex.Match(said, @"`記録 around \(…\) within 3 rows`: (失敗 where not \(.*\))\)").Groups[1].Value;
        Assert.Equal("a.log:3 a.log:4 *a.log:5 a.log:7 a.log:8 *b.log:1 b.log:2", At(Book(), $"記録 around ({question}) within 2 rows"));
        Assert.Contains("`TABLE around", Book().Query("記録 where line() >= 2 and line() <= 5"));
    }
}
