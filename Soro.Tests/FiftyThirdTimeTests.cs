using System.Text;

namespace Soro.Tests;

/// <summary>What the 53rd trial reported (Soro-Lab r53, DESIGN.md §11.276).</summary>
public class FiftyThirdTimeTests
{
    // svc runs twice (10:00 to 10:02, 11:00 to 11:01); a job begins at 10:30 and ends at 10:31; a failure at 10:30:30 and at 11:00:30.
    const string Log = "2026-12-01 10:00:00 [INFO] [svc] up\n2026-12-01 10:01:00 [INFO] [svc] beat\n2026-12-01 10:02:00 [INFO] [svc] beat\n"
        + "2026-12-01 10:30:00 [INFO] [job] start a\n2026-12-01 10:30:30 [WARN] [js] Connect timed out\n2026-12-01 10:31:00 [INFO] [job] end a\n"
        + "2026-12-01 11:00:00 [INFO] [svc] up\n2026-12-01 11:00:30 [WARN] [js] Connect timed out\n2026-12-01 11:01:00 [INFO] [svc] beat\n";
    const string App = "table app from app.log\n  format \"{時刻:datetime} [{重さ}] [{発信}] {内容}\"\n  col 失敗 = 内容 has \"timed out\"\n";
    const string Jobs = "pair ジョブ from app\n  start 開始 = 内容 starts \"start\"\n  end 終了 = 内容 starts \"end\"\n";
    const string Runs = "pivot 稼働 from app\n  where 発信 = \"svc\"\n  rows 区間 = runs(時刻 gap 10min)\n  col 開始 = min(時刻)\n  col 終了 = max(時刻)\n";

    static Workbook Calc(string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return new Workbook(book, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];
    static string Wrong(Workbook wb, string table, string column) => Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error && d.Table == table && d.Column == column).Message;

    [Fact]
    public void The_row_that_asks_is_this_and_the_name_of_its_table_is_the_table()
    {
        // (`count(robot where 接続失敗 during サービス稼働)` in a column of サービス稼働 was this row of it: read without the
        // handbook, "during all of them", what the name is in `{{ サービス稼働 }}` on the same book's page.)
        var wb = Calc(App + Jobs + "  col 間 = count(app during this)\n  col 次まで = count(app during this to next)\n  col 名で = count(app during ジョブ)\n"
            + Runs + "  col 間 = count(app during this)\n  col 間の失敗 = count(app where 失敗 during this)\n  col 名で = count(app during 稼働)\n  col 列で = count(app after 開始)\n  col 後 = count(app after this)\n");
        Assert.Equal(["3"], Column(wb, "ジョブ", "間"));
        Assert.Equal(["6"], Column(wb, "ジョブ", "次まで"));
        Assert.Equal(["3", "3"], Column(wb, "稼働", "間"));
        Assert.Equal(["0", "1"], Column(wb, "稼働", "間の失敗"));
        Assert.Equal(["6", "0"], Column(wb, "稼働", "後"));
        Assert.Equal(3, wb.Diagnostics.Count(d => d.Severity == Severity.Error));
        Assert.Contains("'ジョブ' is the table, every row of it: the row of it that asks is `this` (during this, after this; a column of it, this.COLUMN)", Wrong(wb, "ジョブ", "名で"));
        Assert.Contains("'稼働' is the table, every row of it: the row of it that asks is `this`", Wrong(wb, "稼働", "名で"));
        Assert.Contains("'開始' is a column of '稼働', whose row asks: of that row, write this.開始", Wrong(wb, "稼働", "列で"));
    }

    [Fact]
    public void Within_all_the_row_of_the_table_gone_over_is_this_to_what_is_asked_of_another()
    {
        // (`all(サービス稼働, any(全体 where 元 in (…) before 開始 within 窓))`: 元 of the one table and 開始 of the other,
        // both by their names alone in one pair of brackets.)
        var wb = Calc(App + Runs + "value 窓 = 1h\n");
        Assert.Contains("=> true", Asked(wb, "all(稼働, any(app where 発信 = \"js\" after this.開始 within 窓))"));
        Assert.Contains("=> false", Asked(wb, "all(稼働, any(app where 発信 = \"js\" after this.開始 within 窓 / 2))"));
        Assert.Contains("'開始' is a column of '稼働', whose row asks: of that row, write this.開始", Asked(wb, "all(稼働, any(app where 発信 = \"js\" after 開始 within 窓))"));
        // (A mark and a value of the book are their names alone, there as anywhere.)
        var marked = Calc(App + Runs + "mark 再起動 = last(app where 内容 = \"up\")\n");
        Assert.Contains("=> 2", Asked(marked, "count(app after 再起動)"));
        Assert.Contains("=> 1", Asked(marked, "count(稼働 where count(app where 失敗 during this) > 0 at 再起動)"));
    }
}
