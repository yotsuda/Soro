namespace Soro.Tests;

/// <summary>
/// A column typed as a table (`col 役割 : 単価表`): a cell of it is a row of that table, so a table made by reading it (a
/// pivot by it) waits for that table to be made. 単価表 waited for the pivot (a column of it reads the pivot); the pivot
/// did not wait for 単価表, was made first, and said of the rows it grouped that 単価表 had no key (SR211): of 3 rows in
/// the book opened anew, of 4 in the one edited from two keys. Random edits 520; DESIGN.md §11.351.
/// </summary>
public class UnmadeRefTests
{
    const string Book = """
        table 単価表
          key 役割
          col 単価 : 円/人日
          - 設計, 80000
          - 実装, 70000
          where 役割 = "実装"
          col f_2 = first(役割別 where 工数 is not empty).工数

        table 明細 from "items.csv"
          key 品目
          col 役割 : 単価表
          col 工数 : 人日
          col 特価 : 円/人日
          col 単価 = 特価 ?? 役割.単価
          col 金額 = 工数 * 単価

        pivot 役割別 from 明細
          rows 役割
          col 工数 = sum(工数)
          col 金額 = sum(金額)
        unit 人日
        unit 円

        """;

    static string Work()
    {
        var work = TestDirs.New();
        File.WriteAllText(Path.Combine(work, "items.csv"), "品目,役割,工数,特価\n設計,設計,12,\n実装,実装,30,\n移行,実装,5,90000\n");
        return work;
    }

    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} {d.Message}"));

    [Fact]
    public void A_pivot_by_a_column_typed_as_a_table_waits_for_that_table()
    {
        var wb = new Workbook(Book.Replace("\r\n", "\n"), Work());
        var said = Said(wb);
        Assert.DoesNotContain("SR211", said);
        Assert.DoesNotContain("SR215", said);
        // ('設計' is not among the rows the `where` of 単価表 keeps: that, and only that row.)
        Assert.Contains("'設計' is not in '単価表'", said);
        Assert.Equal("70,000 円/人日", wb.Query("明細[\"実装\"].単価").Split("=> ")[^1].Trim());
        Assert.Equal(2, wb.FindTable("役割別")!.RowCount);
    }

    // (A ring there is: the `where` of 単価表 reads the pivot, which reads 単価表 by the type. 単価表, first in the book,
    // is made first; what its `where` read of the pivot is said so, not as a table without a key.)
    [Fact]
    public void A_table_typed_column_read_in_a_ring_says_so()
    {
        var ring = Book.Replace("\r\n", "\n").Replace("where 役割 = \"実装\"", "where count(役割別) > 0");
        var said = Said(new Workbook(ring, Work()));
        Assert.DoesNotContain("SR211", said);
        Assert.Contains("'役割別' is read while the tables are made, before it is made", said);
    }

    // (A table a ring of tables made from each other keeps from being made, as a type: said so, not as a table without a
    // key; and as it was once the ring is undone.)
    [Fact]
    public void A_type_of_a_table_in_a_ring_says_the_ring()
    {
        var work = Work();
        const string ring = "table 甲 from 乙\n  key 役割\n\ntable 乙 from 甲\n  key 役割\n\ntable 明細 from \"items.csv\"\n  key 品目\n  col 役割 : 甲\n";
        string undone = ring.Replace("table 甲 from 乙\n  key 役割\n", "table 甲\n  key 役割\n  - 設計\n  - 実装\n");
        var said = Said(new Workbook(ring, work));
        Assert.DoesNotContain("SR211", said);
        Assert.Contains("'甲' is not made: it is made from a table that is made from it", said);
        Assert.DoesNotContain("is not made", Said(new Workbook(undone, work)));
        string path = Path.Combine(work, "book.soro");
        static string Seen(string path) { var wb = BookCache.Get(path).Book; lock (wb) return Equivalence.Seen(wb); }
        foreach (var text in new[] { ring, undone, ring })
        {
            File.WriteAllText(path, text);
            Assert.Equal(Equivalence.Seen(new Workbook(text, work)), Seen(path));
        }
    }

    [Fact]
    public void The_book_edited_from_two_keys_is_the_book_opened_anew()
    {
        var work = Work();
        string path = Path.Combine(work, "book.soro");
        string one = Book.Replace("\r\n", "\n");
        string two = one.Replace("  col f_2 =", "  key 役割\n  col f_2 =");
        Assert.NotEqual(one, two);
        static string Seen(string path) { var wb = BookCache.Get(path).Book; lock (wb) return Equivalence.Seen(wb); }
        foreach (var text in new[] { one, two, one })
        {
            File.WriteAllText(path, text);
            Assert.Equal(Equivalence.Seen(new Workbook(text, work)), Seen(path));
        }
    }
}
