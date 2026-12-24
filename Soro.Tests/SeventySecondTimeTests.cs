namespace Soro.Tests;

/// <summary>
/// The 72nd trial (DESIGN.md §11.316): a window in what an aggregate works on (`median(next(t.時刻) - t.時刻 where 失敗)`)
/// goes along the rows the aggregate counts, as it does in a pivot and in a question; and a column of `hidden col` is not
/// shown, a `hide` of a name no column has said at its line.
/// </summary>
public class SeventySecondTimeTests
{
    // a at 0s, 20s, 3min 20s; b at 10s, 1min 20s.
    const string Rows = "時刻,種類\n2026-12-01 10:00:00,a\n2026-12-01 10:00:10,b\n2026-12-01 10:00:20,a\n2026-12-01 10:01:20,b\n2026-12-01 10:03:20,a\n";

    const string Book = """
        table t from "t.csv"
          col 時刻 : datetime
          subset a where 種類 = "a"
          col 次の同じ種類まで = max(next(時刻) - 時刻 same 種類)

        value 間のa = max(next(t.時刻) - t.時刻 where a)
        value 間のaの中央 = median(next(t.時刻) - t.時刻 where a)
        value 全部 = max(next(t.時刻) - t.時刻)
        value 種類ごとa = first(p where 種類 = "a").間
        value 種類ごとb = first(p where 種類 = "b").間

        table u from "t.csv"
          col 時刻 : datetime
          col 次まで = next(時刻) - 時刻

        pivot p from t
          rows 種類
          col 間 = max(next(時刻) - 時刻 where 時刻 > 2026-12-01 10:00:05)

        """;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), Rows);
        return dir;
    }

    static string V(Workbook wb, string name) => wb.Format(wb.Values.First(v => v.Name == name).Value);

    // r72 wrote `{{ robot show median(next(時刻) - 時刻) where 接続失敗 }}` in its page beside `count(robot where …)`: the
    // aggregate's own form went along every row of the table, and came to the time to the next line of any kind.
    [Fact]
    public void A_window_in_an_aggregate_goes_along_the_rows_it_counts()
    {
        var wb = new Workbook(Book, Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // Between one a and the next a (20 s, 3 min), not to the next row (10 s, 1 min).
        Assert.Equal(wb.Format(new SpanValue(TimeSpan.FromMinutes(3))), V(wb, "間のa"));
        Assert.Equal(wb.Format(new SpanValue(TimeSpan.FromSeconds(100))), V(wb, "間のaの中央"));
        // Along every row: a column of the table, then the aggregate of it.
        Assert.Equal(wb.Format(new SpanValue(TimeSpan.FromMinutes(2))), V(wb, "全部"));
        // The same as the question says.
        Assert.Contains(wb.Format(new SpanValue(TimeSpan.FromMinutes(3))), wb.Query("t show m = max(next(時刻) - 時刻) where a") ?? "");
        // `by`: of the rows of the same 種類.
        var t = wb.FindTable("t")!;
        Assert.Equal(wb.Format(new SpanValue(TimeSpan.FromMinutes(3))), wb.Format(wb.GetCell(t, 0, t.Find("次の同じ種類まで")!)));
        Assert.Equal(wb.Format(new SpanValue(TimeSpan.FromSeconds(70))), wb.Format(wb.GetCell(t, 1, t.Find("次の同じ種類まで")!)));
        // In a pivot, of the rows of the group its `where` keeps: a from 20 s on (3 min), b from 10 s on (70 s).
        Assert.Equal(wb.Format(new SpanValue(TimeSpan.FromMinutes(3))), V(wb, "種類ごとa"));
        Assert.Equal(wb.Format(new SpanValue(TimeSpan.FromSeconds(70))), V(wb, "種類ごとb"));
    }

    [Fact]
    public void A_column_of_hidden_col_is_not_shown_and_a_hide_of_no_column_is_said_at_its_line()
    {
        string book = "table t from \"t.csv\"\n  subset a where 種類 = \"a\"\n  subset b where 種類 = \"b\"\n";
        var wb = new Workbook(book, Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity != Severity.Info);
        Assert.Equal(["時刻", "種類"], wb.FindTable("t")!.Shown.Select(c => c.Name));
        // A name no column has: said at the line that says it.
        var wrong = new Workbook(book.Replace("  subset b where 種類 = \"b\"\n", "  hide x\n"), Dir());
        var said = Assert.Single(wrong.Diagnostics, d => d.Code == "SR205");
        Assert.Equal(3, said.Line);
    }

    // r72: an `old` copied from the middle of a line, without the two blanks before it, was "not in the book".
    [Fact]
    public void An_old_not_in_the_book_says_where_it_nearly_is()
    {
        string path = Path.Combine(Dir(), "b.soro");
        File.WriteAllText(path, "table t from \"t.csv\"\n  col a = 種類 = \"a\"\n  hide a\n");
        string blanks = BookWriter.Propose(path, null, [new TextEdit("col a = 種類 = \"a\"\nhide a", "x")]).Message;
        Assert.Contains("It is at line 2 with other blanks at the start or end of its lines", blanks);
        string parted = BookWriter.Propose(path, null, [new TextEdit("  col a = 種類 = \"a\"\n  hide b", "x")]).Message;
        Assert.Contains("Its first line is at line 2; its line 2 is not the book's line 3 (`  hide a`)", parted);
    }
}
