using Soro.Mcp;

namespace Soro.Tests;

/// <summary>
/// The 105th trial (DESIGN.md §11.397): a product's setup logs again. `by 元 of 印` is the rows of the same 元 as the row
/// named; a window of a table named goes along that table's rows on a row of its subset; `{}` in `show` is where the
/// number goes; a run of digits in a shape is `<n>`; a place that begins no row says the row above; and a key of `by`
/// that the rows that ask hold nothing in is told (SR314).
/// </summary>
public class HundredFifthTimeTests
{
    // Two files, two writers each; `Chk` has no wc. The failure in a.log at :04 is made good in a.log at :08, and by
    // another wc of a.log at :06, and by b.log at :05.
    static string Folder()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), """
            2026-12-01 10:00:01 Web: W(A1) begin
            2026-12-01 10:00:02 Web: using BITS
            2026-12-01 10:00:03 Chk: failed 1
              and more of it
            2026-12-01 10:00:04 Web: W(A1) error
            2026-12-01 10:00:06 Web: W(A2) done 120
            2026-12-01 10:00:08 Web: W(A1) done 7
            """.Replace("\r\n", "\n") + "\n");
        File.WriteAllText(Path.Combine(dir, "b.log"), """
            2026-12-01 10:00:02 Web: idle
            2026-12-01 10:00:03 Chk: failed 2
            2026-12-01 10:00:05 Web: W(A1) done 9
            """.Replace("\r\n", "\n") + "\n");
        return dir;
    }

    const string Read = """
        table logs from "*.log"
          format "{時刻:datetime} {発信}: {内容}"
          col 元 = file()
          col wc = find(内容, "W({})")
          subset 検査 where 発信 = "Chk"
          subset 失敗 where 内容 has "error"
          subset 成功 where 内容 has "done"

        mark 印 = last(失敗)

        """;

    static Workbook Book(string more = "") => new(Read.Replace("\r\n", "\n") + more.Replace("\r\n", "\n"), Folder());

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ", 2)[^1].Trim();

    [Theory]
    [InlineData("first(成功 after 印 same 元, wc).時刻", "first(成功 where 元 = 印.元 and wc = 印.wc after 印).時刻", "10:00:08")]
    [InlineData("first(成功 after 印 same 元).時刻", "first(成功 where 元 = 印.元 after 印).時刻", "10:00:06")]
    [InlineData("first(成功 after last(失敗) same 元, wc).時刻", "first(成功 where 元 = last(失敗).元 and wc = last(失敗).wc after last(失敗)).時刻", "10:00:08")]
    [InlineData("count(logs before 印 same 元)", "count(logs where 元 = 印.元 before 印)", "")]
    [InlineData("count(logs where 発信 = \"Web\" or 発信 = \"Chk\" around 印 within 1h same 元)", "count(logs where (発信 = \"Web\" or 発信 = \"Chk\") and 元 = 印.元)", "6")]
    [InlineData("count(logs around 印 within 1h same left(内容, 4))", "count(logs where left(内容, 4) = left(印.内容, 4) around 印 within 1h)", "4")]
    [InlineData("all(成功 after 印 same 元, 内容 has \"done\")", "all(成功 where 元 = 印.元, 内容 has \"done\")", "true")]
    [InlineData("largest(logs after 印 same 元, 時刻).内容", "largest(logs where 元 = 印.元, 時刻).内容", "done 7")]
    public void By_of_a_row_is_the_rows_alike_to_the_row_named(string asked, string byHand, string holds)
    {
        var wb = Book();
        Assert.Contains(holds, Answer(wb, asked));
        Assert.Equal(Answer(wb, byHand), Answer(wb, asked));
        // In the book as in a question.
        Assert.DoesNotContain(Book($"\nvalue v = {asked}\n").Diagnostics, d => d.Severity == Severity.Error);
    }

    [Theory]
    [InlineData("count(logs same 元)", "straight after a row, it is of that row")]
    [InlineData("count(logs by 元 of 印)", "`after ROW same 元`")]
    [InlineData("count(logs after 印.時刻 + 1min same 元)", "here is a time")]
    [InlineData("count(logs around (失敗 where 元 is not empty).時刻 within 1min same 元)", "here are several")]
    [InlineData("logs show x = prev(内容 same 元)", "prev(… by 元 …)")]
    [InlineData("logs show x = changed(内容 same 元)", "changed(… by 元 …)")]
    [InlineData("count(logs where 無い = 印.無い)", "無い")]
    public void By_of_a_row_is_refused_where_it_says_nothing(string asked, string said) => Assert.Contains(said, Book().Query(asked));

    [Fact]
    public void A_window_of_a_table_named_goes_along_its_rows_on_a_row_of_a_subset()
    {
        var wb = Book();
        Assert.Equal("1", Answer(wb, "count(logs where 発信 = \"Chk\" and prev(logs.内容 by 元) has \"BITS\")"));
        Assert.Equal("1", Answer(wb, "count(検査 where prev(logs.内容 by 元) has \"BITS\")"));
        Assert.StartsWith("false", Answer(wb, "all(検査, prev(logs.内容 by 元) has \"BITS\")"));
        Assert.Equal("true", Answer(wb, "all(検査, prev(logs.内容 by 元) has \"BITS\" or prev(logs.内容 by 元) = \"idle\")"));
        // Of the subset's own rows as before: each is the first of its file.
        Assert.Equal("2", Answer(wb, "count(検査 where prev(内容 by 元) is empty)"));
        // The column alone is no window, and says how this row's is written.
        Assert.Contains("of this row, `内容`", wb.Query("all(検査, logs.内容 has \"failed\")"));
    }

    [Theory]
    [InlineData("show \"件\"", "0 件 ✓")]
    [InlineData("show \"（残り {} 件）\"", "（残り 0 件）✓")]
    [InlineData("show", "0 ✓")]
    public void The_number_of_a_claim_goes_where_the_braces_are(string show, string said)
    {
        var wb = Book();
        Assert.Equal(said, wb.Embed($"{{{{ check count(logs where 内容 has \"zzz\") = 0 {show} }}}}").Trim());
    }

    [Fact]
    public void A_shape_marks_its_digits_so_that_they_are_not_a_number()
    {
        Assert.Equal("failed <n>", Workbook.Shape("failed 12"));
        Assert.Equal(Workbook.Shape("failed 12"), Workbook.Shape(Workbook.Shape("failed 12")));
        Assert.Equal("2", Answer(Book(), "count(logs where shape(内容) has \"failed <n>\")"));
    }

    [Fact]
    public void A_place_that_begins_no_row_says_the_row_above()
    {
        string said = Book().Query("logs after \"a.log:4\"");
        Assert.Contains("the row above that line is at a.log:3", said);
    }

    [Theory]
    [InlineData("all(検査, any(成功 after this within 5s same 元, wc))", "of the 2 rows of '検査' that ask, none has wc")]
    [InlineData("検査 where any(成功 after this same wc)", "none has wc")]
    [InlineData("count(logs where any(成功 after this same wc))", "of the 9 rows of 'logs' that ask, 4 have no wc")]
    public void A_key_the_rows_that_ask_hold_nothing_in_is_told(string asked, string said) => Assert.Contains(said, Book().Query(asked));

    [Theory]
    [InlineData("all(検査, any(成功 after this within 5s same 元))")]
    [InlineData("count(logs where wc is not empty and any(成功 after this same wc))")]
    [InlineData("count(失敗 where any(成功 after this same 元, wc))")]
    [InlineData("count(logs where any(成功 after this same wc ?? \"\"))")]
    [InlineData("first(成功 after 印 same 元, wc)")]
    public void A_key_that_is_there_is_not_told(string asked) => Assert.DoesNotContain("holds the rows against", Book().Query(asked));

    [Fact]
    public void The_book_is_told_of_the_empty_key_once()
    {
        var wb = Book("\ncheck 直った all(検査, any(成功 after this same 元, wc))\n");
        Assert.Single(wb.Diagnostics, d => d.Code == "SR314");
        Assert.DoesNotContain(Book("\ncheck 直った all(検査, any(成功 after this same 元))\n").Diagnostics, d => d.Code == "SR314");
    }
}
