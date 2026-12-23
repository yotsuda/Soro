namespace Soro.Tests;

/// <summary>
/// The 108th trial (DESIGN.md §11.400): a product's setup logs again. Keys more than one stand in brackets before `of ROW`;
/// a row alike to the last of some rows says those rows are of several; a window in a question of groups is told the
/// question of the rows; a value kept for the lines after it takes those of its very time; and SR268 says what is of the
/// numbers typed alone.
/// </summary>
public class HundredEighthTimeTests
{
    // Two files; the last failure is b.log's, made good at :05, and wc 2 of a.log is made good after it, at :09.
    static string Folder()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), """
            2026-12-01 10:00:00 start 版=1
            2026-12-01 10:00:00 the same second
            2026-12-01 10:00:01 fail W(1)
            2026-12-01 10:00:02 fail W(2)
            2026-12-01 10:00:03 done W(1)
            2026-12-01 10:00:09 done W(2)
            """.Replace("\r\n", "\n") + "\n");
        File.WriteAllText(Path.Combine(dir, "b.log"), """
            2026-12-01 10:00:01 start 版=2
            2026-12-01 10:00:03 fail W(1)
            2026-12-01 10:00:05 done W(1)
            """.Replace("\r\n", "\n") + "\n");
        return dir;
    }

    const string Read = """
        table logs from "*.log"
          format "{時刻:datetime} {内容}"
          col 元 = file()
          find 内容 "版={版}"
          find 内容 "W({wc})"
          subset 失敗 where 内容 has "fail"
          subset 成功 where 内容 has "done"

        """;

    static Workbook Book(string more = "") => new(Read.Replace("\r\n", "\n") + more.Replace("\r\n", "\n"), Folder());

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ", 2)[^1].Trim();

    [Theory]
    [InlineData("count(logs by 元, wc of 印)", "`by (元, wc) of 印`")]
    [InlineData("first(成功 after last(失敗) by 元, wc of last(失敗))", "`by (元, wc) of last(失敗)`")]
    [InlineData("all(成功 by 元, wc of 印, wc is not empty)", "`by (元, wc) of 印`")]
    [InlineData("count(logs by (元, wc))", "without them, `by 元, wc`")]
    [InlineData("count(logs by 元 of 印, wc)", "by (A, B) of ROW")]
    public void Keys_more_than_one_stand_in_brackets_before_of(string asked, string said) =>
        Assert.Contains(said, Book("\nmark 印 = last(失敗)\n").Query(asked));

    [Fact]
    public void Keys_in_brackets_are_all_of_the_row_named()
    {
        var wb = Book("\nmark 印 = last(失敗)\n");
        Assert.Equal("2", Answer(wb, "count(logs by (元, wc) of 印)"));
        Assert.Equal("true", Answer(wb, "all(成功 by (元, wc) of 印, 時刻 > 印.時刻)"));
        // (One key in brackets is a formula as any.)
        Assert.Equal("3", Answer(wb, "count(logs by (元) of 印)"));
        Assert.Equal("true", Answer(wb, "count(logs by (wc ?? \"-\") of 印) > 0"));
    }

    [Fact]
    public void A_row_alike_to_the_last_of_several_says_so_and_what_is_of_each()
    {
        const string One = "first(成功 after last(失敗) by (元, wc) of last(失敗))", Each = "largest(失敗 show r = first(成功 after max(時刻) by 元, wc) by 元, wc, r.時刻).r";
        var wb = Book($"\nmark 回復 = {One}\n");
        string book = TextReport.Render(wb);
        Assert.Contains("those rows are of 2 元 and 2 wc", book);
        Assert.Contains($"`{Each}`", book);
        Assert.Contains("those rows are of 2 元 and 2 wc", wb.Query($"{One}.時刻"));
        // What it says to write is so.
        Assert.Contains("10:00:05", Answer(wb, $"{One}.時刻"));
        Assert.Contains("10:00:09", Answer(wb, Each + ".時刻"));
        Assert.Contains("`check all(失敗, any(成功 after this by 元, wc))`", book);
        Assert.Equal("true", Answer(wb, "all(失敗, any(成功 after this by 元, wc))"));
        // Under a condition, that condition too.
        string some = wb.Query("first(成功 after last(失敗 where 元 = \"a.log\") by (元, wc) of last(失敗 where 元 = \"a.log\"))");
        Assert.Contains("are of 2 wc:", some);
        Assert.Contains("`largest(失敗 show r = first(成功 after max(時刻) by 元, wc) where 元 = \"a.log\" by 元, wc, r.時刻).r`; that each has one: `check all(失敗 where 元 = \"a.log\", any(成功 after this by 元, wc))`", some);
        // A row chosen by a name, and rows that are of one: nothing.
        Assert.DoesNotContain("goes by one row", TextReport.Render(Book("\nvalue 最後 = last(失敗)\nmark 回復 = first(成功 after 最後 by (元, wc) of 最後)\n")));
        Assert.DoesNotContain("goes by one row", wb.Query("first(成功 after last(失敗 where 元 = \"b.log\") by (元, wc) of last(失敗 where 元 = \"b.log\"))"));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
    }

    [Fact]
    public void A_window_in_a_question_of_groups_is_told_the_question_of_the_rows()
    {
        var wb = Book();
        const string Rows = "失敗 show wc, prev(logs.内容 by 元) where 時刻.hour = 10";
        string said = wb.Query("失敗 show prev(logs.内容 by 元), count() where 時刻.hour = 10 by wc");
        Assert.StartsWith("cannot group so: `prev(logs.内容 by 元)` is of each row", said);
        Assert.EndsWith(Rows, said);
        Assert.StartsWith("失敗: 3 of 3 rows", wb.Query(Rows));
        // (Within an aggregate it is of the group's rows, as ever.)
        Assert.Contains("2 groups", wb.Query("logs show n = countn(prev(内容 by 元)) by 元"));
    }

    [Fact]
    public void A_value_kept_for_the_lines_after_it_takes_those_of_its_very_time()
    {
        var wb = Book();
        Assert.Equal("0", Answer(wb, "count(logs where (版 ?? last(logs.版 before this by 元)) is empty)"));
        Assert.Equal("1", Answer(wb, "count(logs where (版 ?? last(logs.版 before this.時刻 by 元)) is empty)"));
    }

    [Fact]
    public void Is_not_a_value_says_the_two_ways()
    {
        Assert.Contains("`A is not empty and A != x`", Book().Query("count(logs where wc is not \"1\")"));
        Assert.Contains("said with `=`", Book().Query("count(logs where wc is \"1\")"));
    }

    [Theory]
    [InlineData("失敗は 3 行。", null)]
    [InlineData("5 回目で成功した。", "attempt #{試行:int}")]
    [InlineData("失敗は 4 種類。", "How many sections the page itself has")]
    [InlineData("読んでいないファイルは 21 個。", "How many files the book does not read")]
    [InlineData("10 回まで試す。", "value 上限 = ")]
    public void A_count_typed_is_told_what_is_of_its_kind(string sentence, string? own)
    {
        string[] all = ["attempt #{試行:int}", "How many sections the page itself has", "How many files the book does not read", "value 上限 = "];
        string said = Book($"\npage 所見\n  {sentence}\n").Diagnostics.Single(d => d.Code == "SR268").Message;
        Assert.Contains("value 境 = 2", said);
        foreach (var one in all)
            if (one == own) Assert.Contains(one, said);
            else Assert.DoesNotContain(one, said);
    }
}
