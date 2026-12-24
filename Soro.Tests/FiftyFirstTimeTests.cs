using System.Text;

namespace Soro.Tests;

/// <summary>What the 51st trial reported (Soro-Lab r51, DESIGN.md §11.259).</summary>
public class FiftyFirstTimeTests
{
    const string Log = "2026-12-01 10:00:00 [INFO] [svc] [200] Started\n"
        + "2026-12-01 10:00:05 [WARN] [svc] [] The server connection was terminated\n"
        + "2026-12-01 10:01:00 [INFO] [svc] [503] heartbeat\n"
        + "2026-12-02 09:00:00 [WARN] [svc] [] The server connection was terminated\n"
        + "2026-12-02 09:00:09 [INFO] [svc] [200] heartbeat\n";
    const string Book = "table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ}] [{発信}] [{状態}] {内容}\"\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    static string Q(Workbook wb, string text) => wb.Embed(text).Replace("\r\n", "\n").Trim();

    [Fact]
    public void The_rows_a_condition_keeps_have_a_name_and_are_marked_and_are_no_tab()
    {
        // (A subset since §11.349: it was a mark at the margin, `mark 切断 = app where …`, starred.)
        var wb = Calc("  subset 切断 where 内容 has \"connection was terminated\"\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (Asked as any table is: how many, the first, on how many days.)
        Assert.Equal("2", Q(wb, "{{ count(切断) }}"));
        Assert.Equal("app.log:2", Q(wb, "{{ first(切断).at }}"));
        Assert.Equal("2", Q(wb, "{{ countDistinct(切断.時刻.date) }}"));
        Assert.Equal("1", Q(wb, "{{ count(app where 内容 has \"heartbeat\" after first(切断) before last(切断)) }}"));
        // (It stars none, and it is no tab beside its table; starred, `mark where 切断`.)
        var app = wb.FindTable("app")!;
        Assert.Equal([false, false, false, false, false], Enumerable.Range(0, app.RowCount).Select(r => wb.IsMarked(app, r)));
        Assert.Equal(["app"], BookModel.Build(wb).Tables.Select(t => t.Name));
        Assert.Contains("subset 切断: 2 rows from app", TextReport.Render(wb, 3));
        var starred = Calc("  subset 切断 where 内容 has \"connection was terminated\"\n  mark where 切断\n");
        Assert.Equal([false, true, false, true, false], Enumerable.Range(0, app.RowCount).Select(r => starred.IsMarked(starred.FindTable("app")!, r)));
        // (The margin's mark of rows is refused, with the line under the table.)
        Assert.Contains(Calc("mark 切断 = app where 内容 has \"terminated\"\n").Diagnostics, d => d.Message.Contains("`subset 切断 where 内容 has \"terminated\"` under 'app'"));
    }

    [Fact]
    public void What_an_empty_cell_leaves_unsaid_is_decided_by_the_other_side()
    {
        var wb = Calc("  col 番 = number(状態)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (`or`: the other side true decides. The rows that write no status were left out whole.)
        Assert.Equal("3", Q(wb, "{{ count(app where 番 >= 400 or 重さ = \"WARN\") }}"));
        Assert.Equal("3", Q(wb, "{{ count(app where 重さ = \"WARN\" or 番 >= 400) }}"));
        // (`and`: the other side false decides, and unsaid with true is unsaid: not chosen.)
        Assert.Equal("1", Q(wb, "{{ count(app where 番 >= 400 and 重さ = \"INFO\") }}"));
        Assert.Equal("3", Q(wb, "{{ count(app where not (番 >= 400 and 重さ = \"WARN\")) }}"));
        // (Unsaid on both sides is unsaid still, and a check says the empty cell.)
        Assert.Equal("1", Q(wb, "{{ count(app where 番 >= 400 or 番 < 100) }}"));
    }

    [Fact]
    public void A_row_asked_for_twice_and_a_time_typed_in_a_mark_are_told()
    {
        var wb = Calc("  col 前の内容 = last(app before this.時刻).内容\n  col 前の重さ = last(app before this.時刻).重さ\n  col 次 = first(app after this.時刻).内容\n"
            + "mark 二日目 = first(app where 時刻 > 2026-12-02 00:00:00)\nmark 初 = first(app)\n");
        var twice = Assert.Single(wb.Diagnostics, d => d.Code == "SR278");
        Assert.Contains("'前の内容', '前の重さ' of 'app' each ask for the same row, `last(app before this.時刻)`", twice.Message);
        var typed = Assert.Single(wb.Diagnostics, d => d.Code == "SR279");
        Assert.Contains("the mark '二日目' is found by a time typed (`2026-12-02 00:00:00`)", typed.Message);
    }
}
