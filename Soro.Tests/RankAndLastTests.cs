namespace Soro.Tests;

/// <summary>
/// `rank(by 部門 sort 売上 desc)`: where a row stands in the order of a column among the rows of its group, the same value at
/// the same place; and `avg(売上 by 部門 sort 月 last 3)`: an aggregate of this row and the rows before it, so many in all
/// (a moving average), empty where there are fewer. DESIGN.md §11.244.
/// </summary>
public class RankAndLastTests
{
    const string Data = "部門,月,売上\nA,2027-01,100\nA,2027-02,300\nA,2027-03,200\nA,2027-04,300\nB,2027-01,50\nB,2027-02,\nB,2027-03,70\n";

    static Workbook Sales(string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "s.csv"), Data);
        return new Workbook("table s from s.csv\n" + book, dir);
    }

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => d.ToString())));

    static List<string> Column(Workbook wb, string table, string column)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Shown(t, r, t.Find(column)!))];
    }

    [Fact]
    public void A_row_stands_where_its_value_comes_among_those_of_its_group_the_same_value_at_the_same_place()
    {
        var wb = Sales("  col 順位 = rank(by 部門 sort 売上 desc)\n  col 小さい順 = rank(sort 売上)\n  col 二百以上 = rank(where 売上 >= 200 sort 売上 desc)\n");
        NoErrors(wb);
        // A: 300 and 300 are both first, then 200 third (not second), 100 fourth. B's empty cell has no place.
        Assert.Equal(["4", "1", "3", "1", "2", "", "1"], Column(wb, "s", "順位"));
        Assert.Equal(["3", "5", "4", "5", "1", "", "2"], Column(wb, "s", "小さい順"));
        // Among the rows that count: a row that does not count still has its place among them.
        Assert.Equal(["4", "1", "3", "1", "4", "", "4"], Column(wb, "s", "二百以上"));
    }

    [Fact]
    public void A_pivot_ranks_its_own_rows()
    {
        var wb = Sales("pivot 部門別 from s\n  rows 部門\n  col 合計 = sum(売上 ?? 0)\n  col 順位 = rank(sort 合計 desc)\n");
        NoErrors(wb);
        Assert.Equal(["1", "2"], Column(wb, "部門別", "順位"));
    }

    [Fact]
    public void An_aggregate_of_the_last_rows_is_of_this_row_and_those_before_it_empty_where_there_are_fewer()
    {
        var wb = Sales("  col 移動 = avg(売上 where 売上 != empty by 部門 sort 月 last 2)\n  col 三つ = sum(売上 ?? 0 last 3)\n  col 最大 = max(売上 by 部門 sort 月 desc last 2)\n");
        // (`desc` belongs to rank, first and last: refused under an aggregate.)
        Assert.Contains(wb.Diagnostics, d => d.Message.Contains("is said of first(…), last(…) and rank(…)"));
        wb = Sales("  col 移動 = avg(売上 where 売上 != empty by 部門 sort 月 last 2)\n  col 三つ = sum(売上 ?? 0 last 3)\n  col 件数 = count(by 部門 last 2)\n");
        NoErrors(wb);
        Assert.Equal(["", "200", "250", "250", "", "", "60"], Column(wb, "s", "移動"));
        // In the order of the table, of every row: the first two have fewer than three before them.
        Assert.Equal(["", "", "600", "800", "550", "350", "120"], Column(wb, "s", "三つ"));
        Assert.Equal(["", "2", "2", "2", "", "2", "2"], Column(wb, "s", "件数"));
        // A question asks it as well, of the rows it keeps.
        Assert.Contains("250", wb.Query("s show 月, avg(売上 sort 月 last 2) where 部門 = \"A\""));
    }

    [Fact]
    public void Excel_has_a_rank_as_a_formula_and_the_last_rows_as_values()
    {
        var wb = Sales("  col 順位 = rank(by 部門 sort 売上 desc)\n  col 移動 = avg(売上 where 売上 != empty by 部門 sort 月 last 2)\n");
        NoErrors(wb);
        var path = Path.Combine(TestDirs.New(), "s.xlsx");
        var told = XlsxExport.Write(wb, path).Notes;
        Assert.Contains(told, t => t.Contains("移動") && t.Contains("follows the order of the rows"));
        Assert.DoesNotContain(told, t => t.Contains("順位"));
    }

    [Fact]
    public void Values_that_cannot_be_put_in_one_order_are_said_on_every_row_that_asks()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "m.csv"), "名前\na\nb\nc\n");
        var wb = new Workbook("table m from m.csv\n  col 値 = if(名前 = \"b\", \"x\", 1)\n  col 順位 = rank(sort 値)\n  col 合計 = sum(名前)\n", dir);
        var said = wb.Diagnostics.Select(d => d.ToString()).ToList();
        Assert.Contains(said, d => d.Contains("cannot rank by '値'") && d.Contains("3 rows, first 'm.csv:2'"));
        // A whole column's aggregate that fails: on every row, the first in the table's order named, whichever asked first
        // (DESIGN.md §11.245: it named the row the calculation came to first).
        Assert.Contains(said, d => d.Contains("sum needs numbers") && d.Contains("3 rows, first 'm.csv:2'"));
    }

    [Fact]
    public void What_cannot_be_ranked_or_windowed_is_said_with_how_to_write_it()
    {
        Assert.Contains("rank goes by an order: rank(by … sort 売上 desc)", Sales("  col r = rank(売上)\n").Diagnostics.Select(d => d.Message).First());
        Assert.Contains("rank needs the order it ranks by", Sales("  col r = rank(by 部門)\n").Diagnostics.Select(d => d.Message).First());
        Assert.Contains("has no window of so many rows", Sales("  col r = cumsum(売上 last 3)\n").Diagnostics.Select(d => d.Message).First());
        Assert.Contains("a whole number of 1 or more", Sales("  col r = sum(売上 ?? 0 last 0)\n").Diagnostics.Select(d => d.Message).First());
        Assert.Contains("the clauses go in this order: where, by, sort, last", Sales("  col r = sum(売上 ?? 0 last 2 by 部門)\n").Diagnostics.Select(d => d.Message).First());
    }
}
