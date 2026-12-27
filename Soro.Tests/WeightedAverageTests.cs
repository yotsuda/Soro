namespace Soro.Tests;

/// <summary>
/// `avg(単価 weight 数量)`: an average with each row counted for as much as its weight. Of the kind its values are; the
/// weights of one kind, none under nought; a value or a weight that is empty is said. DESIGN.md §11.495.
/// </summary>
public class WeightedAverageTests
{
    // (Σ 単価 × 数量 = 100 + 600 + 800 + 0 = 1,500 over 6: 250. Of x, 700 over 4: 175; of y, 800 over 2: 400.)
    const string Sold = "unit 円\nunit 個\ntable s\n  key 品目\n  col 区分\n  col 単価 : 円\n  col 数量 : 個\n  col 所要 : timespan\n  col 率 : %\n"
        + "  - A, x, 100, 1, 0:00:12, 10%\n  - B, x, 200, 3, 0:00:30, 20%\n  - C, y, 400, 2, 0:00:21, 40%\n  - D, y, 500, 0, 0:00:40, 70%\n";

    static Workbook Book(string more, string table = Sold) => new(table + more, TestDirs.New());

    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}"));

    static string V(Workbook wb, string name) => wb.Values.First(v => v.Name == name).Value is var v && v is ErrorValue e ? e.Code + ": " + e.Message : wb.Format(v);

    static List<string> Column(Workbook wb, string table, string column)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Shown(t, r, t.Find(column)!))];
    }

    [Fact]
    public void Each_row_counts_for_as_much_as_its_weight_and_the_average_is_of_the_kind_of_its_values()
    {
        var wb = Book("value 加重 = avg(s.単価 weight s.数量)\nvalue 手で = sum(s.単価 * s.数量) / sum(s.数量)\nvalue 並 = avg(s.単価)\n"
            + "value 率の = avg(s.率 weight s.数量)\nvalue 時間の = avg(s.所要 weight s.数量)\nvalue 時間で = avg(s.単価 weight s.所要)\n"
            + "value 式で = avg(s.単価 * 2 weight s.数量 + 0個)\nvalue 絞って = avg(s.単価 weight s.数量 where 区分 = \"x\")\n");
        Assert.Equal("", Said(wb));
        Assert.Equal("250 円", V(wb, "加重"));
        Assert.Equal(V(wb, "手で"), V(wb, "加重"));
        Assert.Equal("300 円", V(wb, "並"));
        // (10% + 3 × 20% + 2 × 40% over 6: a percentage, as its values are.)
        Assert.Equal("25%", V(wb, "率の"));
        // (12 + 90 + 42 seconds over 6: a length of time.)
        Assert.Equal(wb.Format(new SpanValue(TimeSpan.FromSeconds(24))), V(wb, "時間の"));
        // (Weighed by lengths of time, the average over the time: 1,200 + 6,000 + 8,400 + 20,000 over 103 seconds.)
        Assert.Equal(wb.Format(new NumberValue(35600m / 103, Unit.Of("円"))), V(wb, "時間で"));
        Assert.Equal("500 円", V(wb, "式で"));
        Assert.Equal("175 円", V(wb, "絞って"));
        Assert.Contains("250 円", wb.Query("avg(s.単価 weight s.数量)"));
    }

    [Fact]
    public void It_is_asked_on_the_rows_of_a_table_of_those_alike_each_of_a_pivot_and_of_the_last_rows()
    {
        var wb = Book("  col 区分の = avg(単価 weight 数量 same 区分)\n  col 全体の = avg(単価 weight 数量)\n  col 直近 = avg(単価 weight 数量 sort 品目 last 2)\n"
            + "pivot 区分別 from s\n  rows 区分\n  col 平均 = avg(単価 weight 数量)\n  col 高い = avg(単価 weight 数量 where 単価 >= 200円)\n");
        Assert.Equal("", Said(wb));
        Assert.Equal(["175 円", "175 円", "400 円", "400 円"], Column(wb, "s", "区分の"));
        Assert.Equal(["250 円", "250 円", "250 円", "250 円"], Column(wb, "s", "全体の"));
        // (A and B: 700 over 4. B and C: 1,400 over 5. C and D: 800 over 2.)
        Assert.Equal(["", "175 円", "280 円", "400 円"], Column(wb, "s", "直近"));
        Assert.Equal(["175 円", "400 円"], Column(wb, "区分別", "平均"));
        Assert.Equal(["200 円", "400 円"], Column(wb, "区分別", "高い"));
    }

    [Fact]
    public void With_nothing_weighed_it_is_empty_and_a_row_of_no_weight_counts_for_nothing()
    {
        var wb = Book("value 無し = avg(s.単価 weight s.数量 where 区分 = \"z\")\nvalue 零 = avg(s.単価 weight s.数量 where 品目 = \"D\")\nvalue 零と = avg(s.単価 weight s.数量 where 区分 = \"y\")\n");
        Assert.Equal("", Said(wb));
        Assert.Equal("", V(wb, "無し"));
        Assert.Equal("", V(wb, "零"));
        Assert.Equal("400 円", V(wb, "零と"));
    }

    [Fact]
    public void A_value_or_a_weight_that_is_empty_and_a_weight_that_is_none_are_said()
    {
        const string holes = "table s\n  key 品目\n  col 単価\n  col 数量\n  col 名\n  - A, 100, 1, a\n  - B, , 3, b\n  - C, 400, , c\n  - D, 500, -2, d\n";
        var wb = Book("value 値が空 = avg(s.単価 weight s.数量)\nvalue 重みが空 = avg(s.単価 weight s.数量 where 単価 is not empty)\n"
            + "value 負 = avg(s.単価 weight s.数量 where 単価 is not empty and 数量 is not empty)\nvalue 文字 = avg(s.単価 weight s.名 where 単価 is not empty)\n"
            + "value 埋めて = avg(s.単価 ?? 0 weight s.数量 ?? 0 where (数量 ?? 0) >= 0)\n", holes);
        Assert.Contains("SR306: 1 of the 4 values of 's.単価' are empty (the first is row 'B' of 's')", V(wb, "値が空"));
        Assert.Contains("SR306: 1 of the 3 weights 's.数量' are empty (the first is row 'C' of 's'), and an empty cell is not zero: fill them in, write 's.数量 ?? 0' for those rows to count for nothing", V(wb, "重みが空"));
        Assert.Contains("SR303: a weight is 0 or more, and 's.数量' is -2 (row 'D' of 's')", V(wb, "負"));
        Assert.Contains("SR303: a weight is a number or a length of time, but 's.名' is text", V(wb, "文字"));
        // (100 × 1 + 0 × 3 + 400 × 0 over 4.)
        Assert.Equal("25", V(wb, "埋めて"));

        var mixed = Book("value v = avg(s.単価 weight if(s.区分 = \"x\", s.数量, s.所要))\nvalue u = avg(s.単価 weight if(s.区分 = \"x\", s.数量, s.単価))\n");
        Assert.Contains("SR302: the weights of an average are of one kind", V(mixed, "v"));
        Assert.Contains("SR302: the weights of an average are of one kind", V(mixed, "u"));
    }

    [Fact]
    public void What_cannot_be_weighed_is_said_with_how_it_is_written()
    {
        string First(string line) => Book(line).Diagnostics.Select(d => d.Message).First();
        Assert.Contains("`weight` says how much each row counts in an average, avg(s.単価 weight COLUMN): sum(…) takes none", First("value v = sum(s.単価 weight s.数量)\n"));
        Assert.Contains("after `weight`, what each row counts for, a column or a formula of the row: avg(s.単価 weight qty)", First("value v = avg(s.単価 weight)\n"));
        Assert.Contains("after `weight`, what each row counts for", First("value v = avg(s.単価 weight where 区分 = \"x\")\n"));
        Assert.Contains("an average has one weight", First("value v = avg(s.単価 weight s.数量 weight s.率)\n"));
        Assert.Contains("avg(A, B, …) is of the values written, on the row", First("  col v = avg(単価 weight 数量, 単価)\n"));
        Assert.Contains("there is no function weighted(…): how much each row counts in an average is written after what is averaged: avg(price weight qty)", First("  col v = weighted(単価, 数量)\n"));
        // (A column called `weight` is a column, wherever a name stands.)
        var named = Book("value v = avg(t.weight weight t.weight)\nvalue u = avg(t.weight)\n", "table t\n  key k\n  col weight\n  - a, 1\n  - b, 3\n");
        Assert.Equal("", Said(named));
        Assert.Equal("2.5", V(named, "v"));
        Assert.Equal("2", V(named, "u"));
    }

    [Fact]
    public void Excel_has_it_as_a_formula_of_two_columns_and_as_a_value_of_formulas()
    {
        var wb = Book("  col 区分の = avg(単価 weight 数量 same 区分)\n  col 全体の = avg(単価 weight 数量)\n  col 倍の = avg(単価 * 2 weight 数量)\n");
        Assert.Equal("", Said(wb));
        var path = Path.Combine(TestDirs.New(), "s.xlsx");
        var told = XlsxExport.Write(wb, path).Notes;
        Assert.Contains(told, t => t.Contains("倍の") && t.Contains("an average weighted by, or of, a formula"));
        Assert.DoesNotContain(told, t => t.Contains("区分の") || t.Contains("全体の"));
    }

    [Fact]
    public void What_it_comes_to_follows_its_values_and_its_weights_from_one_version_to_the_next()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "s.csv"), "品目,区分,単価,数量\nA,x,100,1\nB,x,200,3\nC,y,400,2\nD,y,500,0\n");
        const string book = "table s from \"s.csv\"\n  key 品目\n  col 区分の = avg(単価 weight 数量 same 区分)\nvalue 加重 = avg(s.単価 weight s.数量)\n";
        var wb = new Workbook(book, dir);
        Assert.Equal("", Said(wb));
        Assert.Equal("250", V(wb, "加重"));
        // (A weight changed in the file: the book made from the one before says what one opened anew does.)
        File.WriteAllText(Path.Combine(dir, "s.csv"), "品目,区分,単価,数量\nA,x,100,1\nB,x,200,3\nC,y,400,2\nD,y,500,6\n");
        var next = new Workbook(book, dir, previous: wb);
        var anew = new Workbook(book, dir);
        Assert.Equal(V(anew, "加重"), V(next, "加重"));
        Assert.Equal("375", V(next, "加重"));
        Assert.Equal(Column(anew, "s", "区分の"), Column(next, "s", "区分の"));
        Assert.Equal(["175", "175", "475", "475"], Column(next, "s", "区分の"));
    }
}
