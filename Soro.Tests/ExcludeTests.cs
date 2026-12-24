namespace Soro.Tests;

/// <summary>
/// `exclude COLUMN where CONDITION "WHY"` under a table (DESIGN.md §11.201, Soro-Lab F0028): cells of the file left out
/// of every calculation, the data as it is; said, shown struck through, used again by a scenario's `exclude none`; and
/// a book worked out from the one before comes to what one worked out afresh does, whatever of it changed.
/// </summary>
public class ExcludeTests
{
    const string Pendulum = "長さ,一回目,二回目,三回目\n20,9.00,8.96,9.04\n60,15.59,15.61,15.58\n70,16.74,15.13,16.74\n80,17.87,18.01,17.91\n";

    const string Book = """
        table 振り子 from "振り子.csv"
          col 長さ : cm
          col 一回目 : s
          col 二回目 : s
          col 三回目 : s
          key 長さ
          exclude 二回目 where 長さ = 70cm "ほかの 2 回より短い。数え間違い"
          col 平均 = avg(一回目, 二回目, 三回目)

        value 二回目の平均 = avg(振り子.二回目)
        value 二回目の数 = count(振り子.二回目)

        pivot 区分 from 振り子
          rows 大きい = 長さ > 50cm
          col 平均二 = avg(二回目)

        scenario 除かない場合
          exclude none

        """;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "振り子.csv"), Pendulum);
        return dir;
    }

    static string V(Workbook wb, string name) => wb.Format(wb.Values.First(v => v.Name == name).Value);

    [Fact]
    public void A_cell_left_out_is_in_no_calculation_and_is_said_with_why()
    {
        var wb = new Workbook(Book, Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (Three of four: 8.96, 15.61, 18.01. Not an empty cell to be said, SR306: left out as the user said.)
        Assert.Equal("14.1933 s", V(wb, "二回目の平均"));
        Assert.Equal("3", V(wb, "二回目の数"));
        var t = wb.Tables.First(x => x.Name == "振り子");
        int row = Enumerable.Range(0, t.RowCount).First(r => wb.Format(wb.GetCell(t, r, t.Find("長さ")!)) == "70 cm");
        Assert.Equal("16.74 s", wb.Format(wb.GetCell(t, row, t.Find("平均")!)));
        Assert.IsType<EmptyValue>(wb.GetCell(t, row, t.Find("二回目")!));
        // (Shown struck through, with what the file holds.)
        Assert.Equal("~~15.13 s~~", wb.Shown(t, row, t.Find("二回目")!));
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR273");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("1 cell is left out of every calculation: 二回目 of 振り子.csv:4 (15.13 s). Why: ほかの 2 回より短い。数え間違い", said.Message);
        // (A pivot: of its group, the others.)
        var pivot = wb.Tables.First(x => x.Name == "区分");
        Assert.Contains(Enumerable.Range(0, pivot.RowCount), r => wb.Format(wb.GetCell(pivot, r, pivot.Find("平均二")!)) == "16.81 s");
    }

    [Fact]
    public void A_scenario_with_exclude_none_uses_them_again()
    {
        var wb = new Workbook(Book, Dir());
        var compared = Variants.Compared(wb)!;
        Assert.Contains(compared.Plain, r => r[0] == "二回目の平均" && r[1] == "14.1933 s" && r[2] == "14.4275 s");
        Assert.DoesNotContain(Variants.All(wb), d => d.Code is "SR251" or "SR252");
    }

    [Theory]
    [InlineData("  exclude 平均 where 長さ = 70cm \"x\"\n", "'平均' is calculated")]
    [InlineData("  exclude 二回目 where 平均 > 16s \"x\"\n", "the condition reads '平均', which is calculated")]
    [InlineData("  exclude 三回目 where 二回目 > 16s \"x\"\n", "which has cells left out itself")]
    [InlineData("  exclude 三回目 where 長さ = max(長さ) \"x\"\n", "adds up rows")]
    public void An_exclude_that_cannot_be_is_said(string line, string says)
    {
        var wb = new Workbook(Book.Replace("  col 平均 =", line + "  col 平均 ="), Dir());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR273" && d.Severity == Severity.Error && d.Message.Contains(says));
    }

    [Theory]
    [InlineData("  exclude 二回目 where 長さ = 70cm\n")]
    [InlineData("  exclude 二回目 \"なぜ\"\n")]
    public void An_exclude_without_why_or_where_is_refused(string line)
    {
        var wb = new Workbook(Book.Replace("  col 平均 =", line + "  col 平均 ="), Dir());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("exclude COLUMN, … where CONDITION \"WHY\""));
    }

    [Fact]
    public void An_exclude_that_leaves_nothing_out_is_a_warning()
    {
        var wb = new Workbook(Book.Replace("長さ = 70cm", "長さ = 75cm"), Dir());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR273" && d.Severity == Severity.Warning && d.Message.Contains("nothing is left out"));
    }

    // Many rows, in many chunks: what is known of a chunk is taken from the version before only as it should be.
    static string Long()
    {
        var sb = new System.Text.StringBuilder("id,len,v\n");
        for (int i = 0; i < 6000; i++) sb.Append($"{i},{i % 50},{i % 7}\n");
        return sb.ToString();
    }

    const string Big = "table t from \"t.csv\"\n  key id\n  EXCLUDE\n  col w = v * 2\n\nvalue s = sum(t.v)\nvalue n = count(t.v)\nvalue m = max(t.w)\n\ntable some from t\n  where v > 3\n\npivot p from t\n  rows len\n  col s = sum(v)\n";

    [Theory]
    [InlineData("", "exclude v where len = 7 \"x\"")]
    [InlineData("exclude v where len = 7 \"x\"", "")]
    [InlineData("exclude v where len = 7 \"x\"", "exclude v where len = 8 \"x\"")]
    [InlineData("exclude v where len = 7 \"x\"", "exclude v, w where len = 7 \"x\"")]
    public void A_book_worked_out_from_the_one_before_is_as_one_worked_out_afresh(string before, string after)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), Long());
        string Of(string line) => Big.Replace("  EXCLUDE\n", line.Length == 0 ? "" : "  " + line + "\n");
        var old = new Workbook(Of(before), dir);
        _ = old.Values.ToList();
        Equivalence.Same(new Workbook(Of(after), dir), new Workbook(Of(after), dir, previous: old), $"{before} → {after}");
    }

    [Fact]
    public void A_change_of_the_column_the_condition_reads_is_seen_by_what_reads_the_cells_left_out()
    {
        var dir = TestDirs.New();
        string file = Path.Combine(dir, "t.csv");
        File.WriteAllText(file, Long());
        string book = Big.Replace("  EXCLUDE\n", "  exclude v where len = 7 \"x\"\n");
        var old = new Workbook(book, dir);
        _ = old.Values.ToList();
        // (Row 7's len, 7, made 9: its v is used again; v itself is as it was.)
        File.WriteAllText(file, Long().Replace("\n7,7,0\n", "\n7,9,0\n").Replace("\n57,7,1\n", "\n57,9,1\n"));
        Equivalence.Same(new Workbook(book, dir), new Workbook(book, dir, previous: old), "len of a row left out changed");
    }
}
