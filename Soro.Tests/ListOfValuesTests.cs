namespace Soro.Tests;

/// <summary>
/// `list(版)` and `listDistinct(file)`: the values the rows hold in one cell, a comma between: every one, or each once.
/// In the order of the rows, or of a column (`sort`). DESIGN.md §11.499.
/// </summary>
public class ListOfValuesTests
{
    const string Runs = "unit 円\ntable r\n  key 番\n  col 機\n  col 版 : text\n  col 秒 : s\n  col 額 : 円\n"
        + "  - 1, a, 2.1, 30, 1200\n  - 2, b, 2.0, 10, 800\n  - 3, a, 2.1, 20,\n  - 4, a, , 5, 1500\n  - 5, b, 2.2, 40, 800\n";

    static Workbook Book(string more) => new(Runs + more, TestDirs.New());

    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}"));

    static string V(Workbook wb, string name) => wb.Values.First(v => v.Name == name).Value is var v && v is ErrorValue e ? e.Code + ": " + e.Message : wb.Format(v);

    static List<string> Column(Workbook wb, string table, string column)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Shown(t, r, t.Find(column)!))];
    }

    [Fact]
    public void The_values_are_said_one_after_another_each_once_where_asked_so_and_an_empty_cell_is_none()
    {
        var wb = Book("value 全部 = list(r.版)\nvalue 別々 = listDistinct(r.版)\nvalue 絞って = listDistinct(r.版 where 機 = \"b\")\nvalue 無し = list(r.版 where 機 = \"z\")\n"
            + "value 額 = list(r.額)\nvalue 式 = listDistinct(upper(r.機) where 版 is not empty)\n");
        Assert.Equal("", Said(wb));
        Assert.Equal("2.1, 2.0, 2.1, 2.2", V(wb, "全部"));
        Assert.Equal("2.1, 2.0, 2.2", V(wb, "別々"));
        Assert.Equal("2.0, 2.2", V(wb, "絞って"));
        Assert.Equal("", V(wb, "無し"));
        // (Each as it is shown: a number with its unit.)
        Assert.Equal("1,200 円, 800 円, 1,500 円, 800 円", V(wb, "額"));
        Assert.Equal("A, B", V(wb, "式"));
        Assert.Contains("2.1, 2.0, 2.2", wb.Query("listDistinct(r.版)"));
    }

    [Fact]
    public void They_go_in_the_order_of_a_column_where_one_is_said()
    {
        var wb = Book("value 速い順 = list(r.番 sort 秒)\nvalue 遅い順 = list(r.番 sort 秒 desc)\nvalue 版順 = listDistinct(r.版 sort 版)\n");
        Assert.Equal("", Said(wb));
        Assert.Equal("4, 2, 3, 1, 5", V(wb, "速い順"));
        Assert.Equal("5, 1, 3, 2, 4", V(wb, "遅い順"));
        // (A row with nothing to be put in order by has no place in it.)
        Assert.Equal("2.0, 2.1, 2.2", V(wb, "版順"));
        // A row whose cell to go by is empty is said last, as a table's `sort` lists it, whichever way the order runs:
        // it was left out, and the list said fewer than the rows hold without a word.
        var some = Book("value 安い順 = list(r.番 sort 額)\nvalue 高い順 = list(r.番 sort 額 desc)\nvalue 最初 = first(r.番 sort 額)\n");
        Assert.Equal("", Said(some));
        Assert.Equal("2, 5, 1, 4, 3", V(some, "安い順"));
        Assert.Equal("4, 1, 2, 5, 3", V(some, "高い順"));
        Assert.Equal("2", V(some, "最初"));
        Assert.Contains("has no column '無い' to sort by", V(Book("value v = list(r.版 sort 無い)\n"), "v"));
    }

    [Fact]
    public void A_pivot_and_the_rows_alike_a_row_have_theirs()
    {
        var wb = Book("  col 同じ機の版 = listDistinct(版 same 機)\npivot 機別 from r\n  rows 機\n  col 版 = listDistinct(版)\n  col 番 = list(番 sort 秒 desc)\n  col 件 = count()\n");
        Assert.Equal("", Said(wb));
        Assert.Equal(["2.1", "2.0, 2.2", "2.1", "2.1", "2.0, 2.2"], Column(wb, "r", "同じ機の版"));
        Assert.Equal(["2.1", "2.0, 2.2"], Column(wb, "機別", "版"));
        Assert.Equal(["1, 3, 4", "5, 2"], Column(wb, "機別", "番"));
        // Over the groups of a table, as any aggregate: the most versions of any 機.
        Assert.Contains("2.0, 2.2", wb.Query("r show listDistinct(版) by 機"));
    }

    [Fact]
    public void Excel_has_it_as_the_value_and_a_window_of_rows_is_not_listed()
    {
        var wb = Book("  col 同じ機の版 = listDistinct(版 same 機)\n");
        Assert.Equal("", Said(wb));
        var told = XlsxExport.Write(wb, Path.Combine(TestDirs.New(), "r.xlsx")).Notes;
        Assert.Contains(told, t => t.Contains("同じ機の版"));
        Assert.Contains("list(…) lists the values of all its rows", Book("  col v = list(版 sort 秒 last 2)\n").Diagnostics.Select(d => d.Message).First());
    }

    [Fact]
    public void What_it_says_follows_the_rows_from_one_version_to_the_next()
    {
        var dir = TestDirs.New();
        const string book = "table r from \"r.csv\"\n  key 番\n  col 版 : text\n  col 同じ機の版 = listDistinct(版 same 機)\nvalue 別々 = listDistinct(r.版 sort 版)\n";
        File.WriteAllText(Path.Combine(dir, "r.csv"), "番,機,版\n1,a,2.1\n2,b,2.0\n3,a,2.1\n");
        var first = new Workbook(book, dir);
        Assert.Equal("2.0, 2.1", V(first, "別々"));
        File.WriteAllText(Path.Combine(dir, "r.csv"), "番,機,版\n1,a,2.1\n2,b,2.0\n3,a,2.3\n4,b,1.9\n");
        var next = new Workbook(book, dir, previous: first);
        var anew = new Workbook(book, dir);
        Assert.Equal(V(anew, "別々"), V(next, "別々"));
        Assert.Equal("1.9, 2.0, 2.1, 2.3", V(next, "別々"));
        Assert.Equal(Column(anew, "r", "同じ機の版"), Column(next, "r", "同じ機の版"));
        Assert.Equal(["2.1, 2.3", "2.0, 1.9", "2.1, 2.3", "2.0, 1.9"], Column(next, "r", "同じ機の版"));
    }
}
