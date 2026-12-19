namespace Soro.Tests;

/// <summary>
/// `sort` takes a formula, as `by` does (DESIGN.md §11.341): a name is the formula of its column. Under a table, a
/// formula of a row; under a pivot, one of its group (`sort count() desc`); in a question that groups, one of each group
/// or of the names shown; in a question of rows, one of each row.
/// </summary>
public class SortByFormulaTests
{
    const string Book = """
        table t
          col 名前
          col 金額 : number
          - あ, 30
          - いいい, 10
          - いい, 20
          - あ, 5
          - いいい, 7
          - いいい, 1

        table 長い順 from t
          sort len(名前) desc, 金額

        pivot 件数順 from t
          rows 名前
          col 合計 = sum(金額)
          sort count() desc

        pivot 幅順 from t
          rows 名前
          col 最小 = min(金額)
          col 最大 = max(金額)
          sort 最大 - 最小 desc

        pivot 同じ式 from t
          rows 名前
          col n = count()
          sort count()
        """;

    static List<string> Column(Workbook wb, string table, string column)
    {
        var t = wb.FindTable(table)!;
        return [.. wb.Listed(t).Select(r => wb.Shown(t, r, t.Find(column)!))];
    }

    [Fact]
    public void A_sort_of_a_table_or_a_pivot_takes_a_formula()
    {
        var wb = new Workbook(Book, TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["いいい", "いいい", "いいい", "いい", "あ", "あ"], Column(wb, "長い順", "名前"));
        Assert.Equal(["1", "7", "10", "20", "5", "30"], Column(wb, "長い順", "金額"));
        Assert.Equal(["いいい", "あ", "いい"], Column(wb, "件数順", "名前"));
        Assert.Equal(["あ", "いいい", "いい"], Column(wb, "幅順", "名前"));
        // (The formula of a column the pivot has: that column, and no other is made.)
        var same = wb.FindTable("同じ式")!;
        Assert.DoesNotContain(same.Columns, c => c.Name.StartsWith(Syntax.BookParser.SortedBy, StringComparison.Ordinal));
        Assert.Equal(["いい", "あ", "いいい"], Column(wb, "同じ式", "名前"));
        // (What it works out is not shown.)
        Assert.DoesNotContain(wb.FindTable("件数順")!.Shown, c => c.Name.StartsWith(Syntax.BookParser.SortedBy, StringComparison.Ordinal));
    }

    [Fact]
    public void A_formula_a_sort_cannot_read_or_work_out_is_said_at_its_line()
    {
        var wb = new Workbook("table t\n  col a : number\n  - 1\n\ntable u from t\n  sort 未知 + 1\n", TestDirs.New());
        var wrong = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("未知", wrong.Message);
        Assert.Equal(6, wrong.Line);
        Assert.Contains(new Workbook("table t\n  col a : number\n  - 1\n\ntable u from t\n  sort a asc\n", TestDirs.New()).Diagnostics, d => d.Severity == Severity.Error);
    }

    [Fact]
    public void A_question_sorts_by_a_formula_of_each_group_or_each_row()
    {
        var wb = new Workbook(Book, TestDirs.New());
        static string Rows(string answer) => answer.Split("In the book")[0];
        Assert.Matches(@"(?s)いいい.*あ.*いい", Rows(wb.Query("t show 合計 = sum(金額) by 名前 sort count() desc")));
        Assert.Matches(@"(?s)あ.*いいい.*いい", Rows(wb.Query("t show 最小 = min(金額), 最大 = max(金額) by 名前 sort 最大 - 最小 desc")));
        // (The pivot the answer writes out sorts so too.)
        Assert.Contains("sort count() desc", wb.Query("t show 合計 = sum(金額) by 名前 sort count() desc"));
        Assert.Matches(@"(?s)いいい.*いい.*あ", wb.Query("t show 名前 sort len(名前) desc"));
        Assert.Contains("cannot sort by `未知`", wb.Query("t show n = count() by 名前 sort 未知"));
    }

    // Within an aggregate the order is of a column of its rows: a formula there is said so (it was "expected ')'").
    [Fact]
    public void A_formula_in_the_sort_of_an_aggregate_says_to_make_it_a_column()
    {
        var wb = new Workbook(Book, TestDirs.New());
        Assert.Contains("a formula is made a column first", wb.Query("last(t sort len(名前)).名前"));
        Assert.Contains("a formula is made a column first", wb.Query("cumsum(t.金額 sort len(名前))"));
    }
}
