using System.Text;

namespace Soro.Tests;

/// <summary>
/// The rows of a table that reads several files written over the same hours, in the order of time (DESIGN.md §11.139):
/// made, and not the default until its speed is measured (<see cref="Workbook.InTime"/>).
/// </summary>
public class InTimeTests
{
    const string Format = "  format \"{時刻:datetime} [{重さ}] {内容}\"\n";

    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return dir;
    }

    // Two files of one day, each in its own order, the second begun before the first ended; in the first, a line a
    // second earlier than the one before it (two threads), and a line with no time of its own under a row.
    static string Two() => Dir(
        ("d_App.log", "2026-12-01 10:00:00 [INFO] a1\n2026-12-01 10:10:01 [INFO] a2\n2026-12-01 10:10:00 [INFO] a3\n  under a3\n2026-12-01 10:30:00 [INFO] a4\n"),
        ("d_App.Project.log", "2026-12-01 10:05:00 [INFO] p1\n2026-12-01 10:15:00 [ERROR] p2\n"));

    static Workbook InTime(string book, string dir)
    {
        Workbook.InTime.Value = true;
        try { return new Workbook(book, dir); }
        finally { Workbook.InTime.Value = false; }
    }

    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n").TrimEnd();
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));

    [Fact]
    public void Files_written_over_the_same_hours_are_put_together_by_time_each_in_its_own_order()
    {
        var dir = Two();
        const string book = "table app from \"d_App*.log\"\n" + Format + "  col 次 = next(内容)\n  col 差 = next(時刻) - 時刻\n  col 大 = upper(内容)\n  col 次大 = upper(次 ?? \"\")\n";
        var wb = InTime(book, dir);
        NoErrors(wb);
        // By time; within a file as it was written (a3, a second before a2, stays after it); nothing to warn of.
        Assert.Equal(["a1", "p1", "a2", "a3", "p2", "a4"], Column(wb, "app", "内容").Select(c => c.Split('\n')[0]));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR261");
        // What goes by the row before and after goes by this order, and what is calculated of it; the rest as ever.
        Assert.Equal(["p1", "a2", "a3", "p2", "a4", ""], Column(wb, "app", "次").Select(c => c.Split('\n')[0]));
        Assert.Equal("0:05:00", Cell(wb, "app", 0, "差"));
        Assert.Equal(["P1", "A2", "A3", "P2", "A4", ""], Column(wb, "app", "次大").Select(c => c.Split('\n')[0]));
        Assert.Equal("A1", Cell(wb, "app", 0, "大"));
        // What looks through the table, and where each row is written.
        Assert.Contains("=> \"p1\"", Asked(wb, "first(app where 時刻 > 2026-12-01 10:02:00).内容"));
        Assert.Matches(@"p2\s+d_App\.Project\.log:2$", Asked(wb, "app show 内容, at where 重さ = \"ERROR\""));
        Assert.Contains("under a3", Asked(wb, "app at d_App.log:3"));
        // The columns stand where the book says them.
        Assert.Equal(["時刻", "重さ", "内容", "次", "差", "大", "次大"], wb.FindTable("app")!.Columns.Select(c => c.Name));
        // Off (the default, until its speed is measured): one file after another, and said.
        var off = new Workbook(book, dir);
        Assert.Equal(["a1", "a2", "a3", "a4", "p1", "p2"], Column(off, "app", "内容").Select(c => c.Split('\n')[0]));
        Assert.Contains(off.Diagnostics, d => d.Code == "SR261");
    }

    [Fact]
    public void What_is_made_of_such_a_table_and_what_chooses_from_it_go_by_its_order()
    {
        var dir = Two();
        // `where` and `sort` under the table itself; a pivot of its runs; a pair; a table of several sources.
        var wb = InTime("table app from \"d_App*.log\"\n" + Format + "  where 内容 != \"a4\"\n  col 次 = next(内容)\n"
            + "pivot 区間 from app\n  rows 区 = runs(時刻 gap 6min)\n  col 件数 = count()\n"
            + "pair 対 from app\n  start 開始 = 内容 starts \"a1\"\n  end 終了 = 内容 starts \"p\"\n  col 所要 = 終了 - 開始\n"
            + "table 全体 from app, app as 別\n  col 内容\n  col 時刻\n", dir);
        NoErrors(wb);
        Assert.Equal(["a1", "p1", "a2", "a3", "p2"], Column(wb, "app", "内容").Select(c => c.Split('\n')[0]));
        Assert.Equal(["p1", "a2", "a3", "p2", "a4"], Column(wb, "app", "次").Select(c => c.Split('\n')[0]));
        Assert.Equal(["5"], Column(wb, "区間", "件数"));
        Assert.Equal(["0:05:00"], Column(wb, "対", "所要"));
        Assert.Equal(10, wb.FindTable("全体")!.RowCount);
        // Files written one after another, and one file alone: as they were, a table that reads its files.
        var apart = InTime("table app from \"d_App*.log\"\n" + Format, Dir(("d_App.log", "2026-12-01 10:00:00 [INFO] a1\n"), ("d_App.2.log", "2026-12-01 10:05:00 [INFO] p1\n")));
        Assert.Null(apart.FindTable("app")!.Reads);
        Assert.Equal(["a1", "p1"], Column(apart, "app", "内容"));
        // Files named one by one: in the order the book names them, as it says (and SR261 says what that comes to).
        var named = InTime("table app from d_App.Project.log, d_App.log\n" + Format, dir);
        Assert.Equal(["p1", "p2", "a1", "a2", "a3", "a4"], Column(named, "app", "内容").Select(c => c.Split('\n')[0]));
    }

    [Fact]
    public void What_is_typed_into_a_row_goes_to_its_line_of_its_file()
    {
        // CSV files of events, a file each writer: the rows by time, and a cell typed there written where the row is.
        var dir = Dir(("e_1.csv", "when,what\n2026-12-01 10:00:00,a1\n2026-12-01 10:10:00,a2\n"), ("e_2.csv", "when,what\n2026-12-01 10:05:00,p1\n"));
        const string book = "table ev from \"e_*.csv\"\n  col 次 = next(what)\n";
        var wb = InTime(book, dir);
        NoErrors(wb);
        Assert.Equal(["a1", "p1", "a2"], Column(wb, "ev", "what"));
        Assert.Equal(["p1", "a2", ""], Column(wb, "ev", "次"));
        var change = GridEditor.Set(wb, Path.Combine(dir, "book.soro"), book, wb.FindTable("ev")!, 1, "what", "P");
        Assert.True(change.Ok, change.Message);
        var edit = Assert.Single(change.Edits);
        Assert.Equal(("e_2.csv", 1, "P"), (Path.GetFileName(edit.File), edit.Line, edit.Text));
        // A column that goes by the rows before and after is calculated: not typed into.
        Assert.False(GridEditor.Set(wb, Path.Combine(dir, "book.soro"), book, wb.FindTable("ev")!, 1, "次", "x").Ok);
    }

    [Fact]
    public void A_book_read_again_after_a_file_grew_is_in_the_order_of_time_as_one_read_anew()
    {
        var dir = Two();
        const string book = "table app from \"d_App*.log\"\n" + Format + "  col 次 = next(内容)\n";
        var first = InTime(book, dir);
        Assert.Equal(6, first.FindTable("app")!.RowCount);
        File.AppendAllText(Path.Combine(dir, "d_App.Project.log"), "2026-12-01 10:20:00 [INFO] p3\n");
        Workbook.InTime.Value = true;
        Workbook again;
        try { again = new Workbook(book, dir, previous: first); } finally { Workbook.InTime.Value = false; }
        Assert.Equal(["a1", "p1", "a2", "a3", "p2", "p3", "a4"], Column(again, "app", "内容").Select(c => c.Split('\n')[0]));
        Assert.Equal(["p1", "a2", "a3", "p2", "p3", "a4", ""], Column(again, "app", "次").Select(c => c.Split('\n')[0]));
    }
}