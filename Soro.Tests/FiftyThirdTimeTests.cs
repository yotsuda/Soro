using System.Text;

namespace Soro.Tests;

/// <summary>What the 53rd trial reported (Soro-Lab r53, DESIGN.md §11.276).</summary>
public class FiftyThirdTimeTests
{
    // svc runs twice (10:00 to 10:02, 11:00 to 11:01); a job begins at 10:30 and ends at 10:31; a failure at 10:30:30 and at 11:00:30.
    const string Log = "2026-12-01 10:00:00 [INFO] [svc] up\n2026-12-01 10:01:00 [INFO] [svc] beat\n2026-12-01 10:02:00 [INFO] [svc] beat\n"
        + "2026-12-01 10:30:00 [INFO] [job] start a\n2026-12-01 10:30:30 [WARN] [js] Connect timed out\n2026-12-01 10:31:00 [INFO] [job] end a\n"
        + "2026-12-01 11:00:00 [INFO] [svc] up\n2026-12-01 11:00:30 [WARN] [js] Connect timed out\n2026-12-01 11:01:00 [INFO] [svc] beat\n";
    const string App = "table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ}] [{発信}] {内容}\"\n  col 失敗 = 内容 has \"timed out\"\n";
    const string Jobs = "pair ジョブ from app\n  start 開始 = 内容 starts \"start\"\n  end 終了 = 内容 starts \"end\"\n";
    const string Runs = "pivot 稼働 from app\n  where 発信 = \"svc\"\n  rows 区間 = runs(時刻 gap 10min where 発信 = \"svc\")\n  col 開始 = min(時刻)\n  col 終了 = max(時刻)\n";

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
        // (A table's name with a column is the column of the table: of the row gone over where that is its own, and no
        // row that asks. `稼働.開始` read the nearest row of 稼働, the one gone over or the one asking by the same letters.)
        var named = Calc(App + Runs + "  col 前 = count(app where 時刻 < 稼働.開始)\n  col 自分 = count(稼働 where 稼働.開始 <= this.開始)\n  col 二つ外 = count(app where 発信 = \"svc\" and count(稼働 where 開始 <= this.時刻 and 開始 >= this.this.開始) > 0)\n");
        Assert.Contains("'稼働.開始' names the table '稼働', not the row of it that asks: that row is `this`, and its column this.開始", Wrong(named, "稼働", "前"));
        Assert.Equal(["1", "2"], Column(named, "稼働", "自分"));
        Assert.Equal(["5", "2"], Column(named, "稼働", "二つ外"));
        Assert.Contains("the row 2 out is `this.this`, and its column this.this.開始", Asked(named, "count(稼働 where count(app where count(app where 時刻 > 稼働.開始) > 0) > 0)"));
        // (A mark and a value of the book are their names alone, there as anywhere.)
        var marked = Calc(App + Runs + "mark 再起動 = last(app where 内容 = \"up\")\n");
        Assert.Contains("=> 2", Asked(marked, "count(app after 再起動)"));
        Assert.Contains("=> 1", Asked(marked, "count(稼働 where count(app where 失敗 during this) > 0 at 再起動)"));
    }

    [Fact]
    public void What_a_column_comes_to_is_not_kept_from_while_a_column_of_times_was_looked_for()
    {
        // (f_1 asks `after` of a table with no times; to find a column of times the cells of f_2 are looked at, which
        // read f_1, being worked out: "depends on itself", so only meanwhile. The cell is not kept, and what the whole
        // column f_1 came to for it was: f_2 said SR305 in a book opened anew, and what f_1 says in one made from the
        // one before, where f_1 was there already. Random edits, number 288; DESIGN.md §11.277.)
        var wb = new Workbook("table t\n  key id\n  col a\n  col f_1 = first(t where a is not empty after this.a).a\n  col f_2 = sum(f_1)\n  - 1, x\n  - 2, y\n", TestDirs.New());
        Assert.Equal("SR216", Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error).Code);
        var t = wb.FindTable("t")!;
        Assert.Equal("#SR216", wb.Format(wb.GetCell(t, 0, t.Find("f_2")!)));
    }

    [Fact]
    public void A_column_looked_at_by_around_for_the_times_is_not_kept_unmade()
    {
        // (`around` of t_1's `where` looks for 全体's column of times; 時刻 begins with no time, so the cells of the
        // others are looked at, and f_5 reads t_1, not made yet. `around` asked for the column itself, not through
        // TimeOf, so the cell was kept "SR215 read before it is made" in a book opened anew, and 0 in one made from the
        // one before. Random edits, number 664.)
        var wb = new Workbook("table 全体\n  col 時刻\n  col ファイル\n  sort 時刻\n  col f_5 = sum(t_1.ファイル)\n  - 0, a\n  - 2027-01-05 10:00:00, b\n\n"
            + "table t_1 from 全体\n  where ファイル is not empty around (全体 where ファイル is not empty).時刻 within 1h\n", TestDirs.New());
        Assert.Equal("SR233", Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error).Code);
        var t = wb.FindTable("全体")!;
        Assert.Equal(["0", "0"], Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find("f_5")!))));
    }
}
