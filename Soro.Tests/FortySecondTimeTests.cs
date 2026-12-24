using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 42nd trial (DESIGN.md §11.171): what is added up of a pivot by two columns is of the rows it is listed with,
/// one thing alone shown in a page is said in its sentence, a mark with the name of a column is told of.
/// </summary>
public class FortySecondTimeTests
{
    const string Log = "2026-12-01 10:00:00 [INFO] job a start\n2026-12-01 10:00:06 [WARN] slow\n2026-12-01 10:00:18 [INFO] job a end\n"
        + "2026-12-01 10:05:00 [INFO] job b start\n2026-12-01 10:05:01 [ERROR] failed\n2026-12-01 10:10:24 [INFO] job c start\n2026-12-01 10:10:30 [INFO] job c end\n"
        + "2026-12-01 10:15:00 [INFO] job d start\n2026-12-01 10:20:00 [ERROR] late\n";
    // (INFO runs four times, ERROR twice, WARN once: seven of the twelve combinations have rows.)
    const string Book = "table app from \"app.log\"\n  format \"{time:datetime} [{level}] {message}\"\n"
        + "pivot active from app\n  rows level, stretch = runs(time gap 1min)\n  col began = min(time)\n  col ended = max(time)\n  col n = count()\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();
    static string Is(Workbook wb, string question) => Asked(wb, question).Split("=> ")[^1];
    static string Q(Workbook wb, string text) => wb.Embed(text).Replace("\r\n", "\n").Trim();

    // `all(稼働 where 発信 = "…", count(全体 before 開始) > 0)` was false where every row shown had such rows: the
    // pivot's combinations of no rows, which begin at no time, were gone over too, and nothing before no time is none.
    [Fact]
    public void What_is_added_up_of_a_pivot_by_two_columns_is_of_the_combinations_that_have_rows()
    {
        var wb = Calc("check 始まる \"どのstretchにも始まりがある\" all(active, began is not empty)\nvalue 行数 = count(active)\n");
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity != Severity.Info));
        Assert.StartsWith("active: 7 of 7 rows", Asked(wb, "active show level, stretch"));
        Assert.Equal("7", Is(wb, "count(active)"));
        Assert.Equal("7", Is(wb, "行数"));
        Assert.Equal("7", Is(wb, "count(active.n)"));
        Assert.Equal("9", Is(wb, "sum(active.n)"));
        Assert.Equal("1", Is(wb, "min(active.n)"));
        Assert.Equal("0", Is(wb, "count(active where n = 0)"));
        // One in another, reading the row around it: only the first of all has nothing before it.
        Assert.Equal("1", Is(wb, "count(active where count(app before this.began) <= 0)"));
        Assert.Equal("6", Is(wb, "count(active where count(app before this.began) > 0)"));
        Assert.Equal("true", Is(wb, "all(active where level = \"ERROR\", any(app where level = \"INFO\" before this.began within 10min))"));
        Assert.StartsWith("false\n  (not so of 1 row, ", Is(wb, "all(active where level = \"ERROR\", any(app where level = \"INFO\" before this.began within 1min))"));
        Assert.Equal("true", Is(wb, "all(active, began is not empty)"));
        Assert.Equal("false", Is(wb, "any(active where began is empty)"));
        Assert.Equal("✓", Q(wb, "{{ check 始まる }}"));
        // By its key, a combination of no rows is still asked: nought, as a pivot's cell of none is.
        Assert.Equal("0", Is(wb, "active[\"WARN\", 2].n"));
    }

    // `table 写し from 稼働` showed the twelve, five rows of nothing among them; a pivot of the pivot counted them.
    [Fact]
    public void A_table_and_a_pivot_made_from_such_a_pivot_have_the_rows_it_is_listed_with()
    {
        var wb = Calc("table 写し from active\n  col 倍 = n * 2\ntable 多い from active\n  where n >= 0\n  sort n desc\n"
            + "pivot level別 from active\n  rows level\n  col stretch数 = count()\n  col 最初 = min(began)\n");
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity != Severity.Info));
        Assert.Equal(7, wb.FindTable("写し")!.RowCount);
        Assert.Equal(7, wb.FindTable("多い")!.RowCount);
        Assert.Equal("18", Is(wb, "sum(写し.倍)"));
        Assert.Equal("4", Is(wb, "level別[\"INFO\"].stretch数"));
        Assert.Equal("1", Is(wb, "level別[\"WARN\"].stretch数"));
        Assert.Equal("2", Is(wb, "level別[\"ERROR\"].stretch数"));
        // A pivot whose combinations all have rows: every row, as it was.
        var full = Calc("pivot 全部 from app\n  rows level, message\n  where level = \"WARN\"\n  col n = count()\ntable 全部の写し from 全部\n");
        Assert.Equal(1, full.FindTable("全部の写し")!.RowCount);
        Assert.Null(full.FindTable("全部の写し")!.RowMap);
    }

    // "about {{ robot show median(next(時刻) - 時刻) where 接続失敗 }} apart", as the guide writes it, came as a table of
    // one cell in the middle of the sentence.
    [Fact]
    public void One_thing_shown_of_rows_together_is_said_in_the_sentence()
    {
        var wb = Calc();
        Assert.Equal("INFO は 5min おきに始まる", Q(wb, "INFO は {{ app show median(next(time) - time) where message ends \"start\" }} おきに始まる"));
        Assert.Equal("全部で 9 行", Q(wb, "全部で {{ app show count() }} 行"));
        Assert.Equal("全部で `9` 行", Q(wb, "全部で `{{ app show count() }}` 行"));
        // Two of them are a table, as they were.
        Assert.Contains("| ---: |", Q(wb, "{{ app show n = count(), 最後 = max(time) }}").Replace("|---:|", "| ---: |"));
    }

    [Fact]
    public void A_mark_with_the_name_of_a_column_is_told_which_is_read_where()
    {
        var wb = Calc("mark ended = last(app where message ends \"end\")\nmark 遅れ = first(app where message = \"late\")\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR271");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("the mark 'ended' has the name of a column of 'active'", said.Message);
        // Each is read where it stands, as before.
        Assert.Equal("2026-12-01 10:10:30", Is(wb, "ended.time"));
        Assert.Equal("7", Is(wb, "count(active where ended is not empty)"));
        Assert.Equal("2", Is(wb, "count(app after ended)"));
    }

    [Fact]
    public void What_was_written_between_single_quotes_is_said_between_double_ones()
    {
        var wb = Calc();
        Assert.Contains("text is written in double quotes: \"app.log:3\"", Asked(wb, "app['app.log:3'].time"));
        Assert.Contains("text is written in double quotes: \"401\"", Asked(wb, "count(app where message = 'x)"));
    }

    // "within 1 分 ✓" beside a check of `<= 1min` was a length typed by hand, and was blurred to "just after".
    [Fact]
    public void What_a_check_holds_something_to_is_a_value_quoted_in_the_page()
    {
        var wb = Calc("value 窓 = 1min\ncheck 近い \"警告は始まりの近く\" all(app where level = \"WARN\", time - last(app where message ends \"start\" before this.time).time <= 窓)\n"
            + "page findings\n  警告は始まりから {{ 窓 }} 以内 {{ check 近い }}\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR268");
        Assert.Equal("警告は始まりから 1min 以内 ✓", Q(wb, "警告は始まりから {{ 窓 }} 以内 {{ check 近い }}"));
        var typed = Calc("page findings\n  警告は始まりから 5 分以内\n");
        Assert.Contains("a value of the book, `value limit = 2`, and {{ limit }}", Assert.Single(typed.Diagnostics, d => d.Code == "SR268").Message);
    }
}
