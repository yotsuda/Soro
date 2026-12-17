using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// Three places where one thing was written two ways, or one word took its parts in another order than its like
/// (DESIGN.md §11.284): what an aggregate takes last comes after all that is said of its rows; the row of a table by a
/// column is `smallest` and `largest`; `around` says from so long before to so long after wherever it is written.
/// </summary>
public class OneWayOfWritingTests
{
    const string Log = "2026-12-01 10:00:00 [INFO] [svc] start\n"
        + "2026-12-01 10:00:05 [INFO] [js] start\n"
        + "2026-12-01 10:00:06 [INFO] [svc] heartbeat\n"
        + "2026-12-01 10:01:00 [WARN] [svc] heartbeat\n"
        + "2026-12-01 10:09:00 [INFO] [js] start\n"
        + "2026-12-01 10:30:00 [INFO] [svc] start\n";
    const string Book = "table app from app.log\n  format \"{時刻:datetime} [{重さ}] [{発信}] {内容}\"\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    static string Q(Workbook wb, string text) => wb.Embed(text).Replace("\r\n", "\n").Trim();

    static string Refused(string formula) => Assert.Throws<SyntaxException>(() => ExprParser.Parse(formula)).Message;

    [Fact]
    public void What_an_aggregate_takes_last_comes_after_all_that_is_said_of_its_rows()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,組,量,上限\n1,a,10,20\n2,a,30,20\n3,b,50,60\n4,b,70,60\n5,b,90,60\n");
        var wb = new Workbook("table t from t.csv\n  key id\n"
            + "  col 中 = percentile(量 by 組, 50%)\n"
            + "  col 上 = percentile(量 where 量 >= 30 by 組, 100%)\n"
            + "  col 皆 = all(t where 量 > 0 by 組, 量 <= this.上限)\n"
            + "  col 大 = largest(t where 量 > 0 by 組, 量).id\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("t")!;
        string Cell(int row, string col) => wb.Format(wb.GetCell(t, row, t.Find(col)!));
        Assert.Equal(["20", "70"], new[] { Cell(0, "中"), Cell(2, "中") });
        Assert.Equal(["30", "90"], new[] { Cell(0, "上"), Cell(4, "上") });
        // (Of each row's own group, held against that row's limit: 30 is over 20, and 90 over 60.)
        Assert.Equal(["false", "false"], new[] { Cell(0, "皆"), Cell(2, "皆") });
        Assert.Equal(["2", "5"], new[] { Cell(1, "大"), Cell(3, "大") });
        // (Which percentile stood before the clauses, alone of the three; the condition of `all` before `by`.)
        Assert.Contains("percentile(COLUMN where …, 95%)", Refused("percentile(ms, 95% where ok)"));
        Assert.Contains("percentile(COLUMN by …, 95%)", Refused("percentile(ms, 50% by a)"));
        Assert.Contains("all(TABLE where … by …, CONDITION)", Refused("all(t where a > 1, b > 2 by c)"));
        // (With nothing said of the rows, as ever.)
        Assert.IsType<CallExpr>(ExprParser.Parse("percentile(ms, 95%)").Root);
        Assert.IsType<CallExpr>(ExprParser.Parse("percentile(ms by a, b sort t last 3, 95%)").Root);
    }

    [Fact]
    public void The_row_of_a_table_by_a_column_is_the_smallest_or_the_largest_and_no_first_by_a_sort()
    {
        var wb = Calc("  col 次まで = next(時刻 by 発信) - 時刻\n"
            + "mark 長 = last(app where 発信 = \"svc\" sort 次まで)\n"
            + "pivot 発信別 from app\n  rows 発信\n  col 重 = last(重さ sort 時刻)\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("takes no `sort`"));
        Assert.Contains("largest(app where …, 次まで)", said.Message);
        // (The value of a group by another column's order is no row of a table, and is written as it was.)
        Assert.Equal("INFO", Q(wb, "{{ 発信別[\"svc\"].重 }}"));
        Assert.Contains("smallest(app where …, 次まで)", Q(wb, "{{ first(app sort 次まで).at }}"));
        // (Of several things asked with commas between them, the one that cannot be read is told what it was to be: of
        // the whole it was "unexpected ','".)
        Assert.Contains("cannot read 'percentile(app.次まで, 50% where 発信 = \"svc\")': in percentile(…) what is said of the rows comes before the comma",
            wb.Query("count(app), percentile(app.次まで, 50% where 発信 = \"svc\")"));
        Assert.Equal("app.log:4", Q(wb, "{{ largest(app where 発信 = \"svc\", 次まで).at }}"));
    }

    [Fact]
    public void Around_says_so_long_before_and_so_long_after_within_an_aggregate_as_a_question_does()
    {
        var wb = Calc("  col 近く = count(app around this.時刻 before 6s after 1min)\n"
            + "  col 同じ = count(app where 時刻 >= this.時刻 - 6s and 時刻 <= this.時刻 + 1min)\n"
            + "  col 前だけ = count(app around this.時刻 before 6s)\n"
            + "  col 後だけ = count(app where 発信 = \"js\" around this.時刻 after 10min and 重さ = \"INFO\")\n"
            + "mark 警告 = first(app where 重さ = \"WARN\")\n"
            + "check all(app, 近く = 同じ)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("app")!;
        string Cell(int row, string col) => wb.Format(wb.GetCell(t, row, t.Find(col)!));
        // (Both ends are of it, and the row's own time: 10:00:00, :05, :06 and 10:01:00 about the first, a minute after it
        // to the tick; the same four about :06, with :00 six seconds before it; the row of 10:01:00 alone about itself.)
        Assert.Equal(["4", "4", "1"], new[] { Cell(0, "近く"), Cell(2, "近く"), Cell(3, "近く") });
        Assert.Equal(["1", "3", "1"], new[] { Cell(0, "前だけ"), Cell(2, "前だけ"), Cell(3, "前だけ") });
        Assert.Equal(["2", "2", "1"], new[] { Cell(0, "後だけ"), Cell(1, "後だけ"), Cell(4, "後だけ") });
        // (About a row, by its time; in a question as in the book.)
        Assert.Equal("5", Q(wb, "{{ count(app around 警告 before 1min after 9min) }}"));
        Assert.Contains("not both", Refused("count(t around this.x before 2s within 3s)"));
        Assert.Contains("around this.時刻 before 2s after 5min", Refused("count(t around this.x)"));
        // (At the end of a table's `where` it is no condition: the table has a line for it, and is told so.)
        var line = Calc("table 近い from app\n  where 重さ = \"WARN\" around first(app) within 10s\n");
        Assert.Contains(line.Diagnostics, d => d.Code == "SR111" && d.Message.Contains("a line of its own under a table"));
    }

    // What starts is `start` wherever it is said: the rows of a pair, the row of a run (`runStart`), and the line a
    // section of a log starts with, which was `begin` (DESIGN.md §11.285).
    [Fact]
    public void A_section_of_a_log_starts_with_a_line_as_a_pair_starts_with_a_row()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "setup.log"), ">>>  [Install - a]\n  line one\n<<<  [Exit status: SUCCESS]\n>>>  [Delete - b]\n!!! bad\n<<<  [Exit status: FAILURE]\n", new UTF8Encoding(false));
        const string head = "table 節 from setup.log\n";
        var wb = new Workbook(head + "  start \">>>  [{題}]\"\n  end \"<<<  [Exit status\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(2, wb.FindTable("節")!.RowCount);
        // (The word it was is no word of a table, and the words there are say which is.)
        var old = Assert.Single(new Workbook(head + "  begin \">>>  [{題}]\"\n", dir).Diagnostics, d => d.Code == "SR110");
        Assert.Contains("unknown keyword 'begin' under table", old.Message);
        Assert.Contains("around, start, find, end, level", old.Message);
        // (Written as a pair's, under a table that reads a file: told how each is written. Under a table of the book it
        // is a pair's alone.)
        Assert.Contains(new Workbook(head + "  start 開始 = 題 has \"Install\"\n", dir).Diagnostics, d => d.Message.Contains("write the line a section starts with in quotes") && d.Message.Contains("pair NAME from TABLE"));
        Assert.Contains(new Workbook(head + "  start \">>>  [{題}]\"\ntable 写し from 節\n  start \">>>\"\n", dir).Diagnostics, d => d.Message.Contains("'start' belongs under pair"));
    }

    [Fact]
    public void An_order_is_said_as_it_goes_or_turned_around_and_never_as_asc()
    {
        // (`sort A asc` was read as `sort A` under a table and in a question, and refused in an aggregate.)
        var wb = Calc("  sort 時刻 asc\n");
        Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("`asc` is not written"));
        var book = Calc();
        Assert.Contains("`asc` is not written", book.Query("app show 時刻, 内容 sort 時刻 asc"));
        Assert.Contains("`asc` is not written", book.Query("app show n = count() by 発信 sort n asc"));
        Assert.Contains("no `asc`", Refused("rank(by a sort b asc)"));
        Assert.IsType<CallExpr>(ExprParser.Parse("rank(by a sort b desc)").Root);
        Assert.DoesNotContain("not written", book.Query("app show n = count() by 発信 sort n desc"));
    }
}
