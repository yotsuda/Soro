namespace Soro.Tests;

/// <summary>
/// A table that reads another while it is made (its `where`, a column a pivot groups by) is made after that one, in
/// whatever order the book writes them; one that cannot be (each reads the other) says so instead of reading no rows.
/// </summary>
public class BuildOrderTests
{
    static Workbook Book(string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "sales.csv"), "店舗ID,金額\nA,600\nA,600\nB,100\n");
        File.WriteAllText(Path.Combine(dir, "stores.csv"), "店舗ID,名前\nA,本店\nB,支店\n");
        return new Workbook(book, dir);
    }

    [Fact]
    public void A_where_that_reads_a_pivot_written_after_the_table_it_reads_sees_its_rows()
    {
        var wb = Book("""
            table 売上 from "sales.csv"
            pivot 店舗別 from 売上
              rows 店舗ID
              col 合計 = sum(金額)
            table 店舗 from "stores.csv"
              key 店舗ID
              where 店舗別[店舗ID].合計 > 1000
            """);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var t = wb.FindTable("店舗")!;
        Assert.Equal(1, t.RowCount);
        Assert.Equal(new TextValue("本店"), wb.GetCell(t, 0, t.Find("名前")!));
    }

    [Fact]
    public void A_table_made_from_another_whose_where_reads_a_table_written_below_it_sees_its_rows()
    {
        var wb = Book("""
            table 売上 from "sales.csv"
            table 大口 from 売上
              where 金額 >= 店舗[店舗ID].下限
            table 店舗 from "stores.csv"
              key 店舗ID
              col 下限 = 500
            """);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        Assert.Equal(2, wb.FindTable("大口")!.RowCount);
    }

    [Fact]
    public void Two_tables_that_each_read_the_other_while_they_are_made_say_so()
    {
        var wb = Book("""
            table 売上 from "sales.csv"
              col 名前 = 店舗[店舗ID].名前
            pivot 店舗別 from 売上
              rows 名前
              col 合計 = sum(金額)
            table 店舗 from "stores.csv"
              key 店舗ID
              where count(店舗別) > 0
            """);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR215" && d.Message.Contains("before it is made"));
    }
}
