namespace Soro.Tests;

/// <summary>
/// A column typed as a table (`col 役割 : 単価表`) read while that table is being made: 単価表's `where` chooses its rows,
/// a column of 単価表 reads a pivot of 明細, and 明細's 単価 reads `役割.単価`. The table has no keys yet then; it is a
/// table read before it is made (SR215), as anywhere else, not one without a key (SR211, said of the rows read then and
/// of none read after: the book opened anew said 3 rows, the one edited from two keys said 4). Random edits 520.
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

        table 明細 from items.csv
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

        """;

    static string Work()
    {
        var work = TestDirs.New();
        File.WriteAllText(Path.Combine(work, "items.csv"), "品目,役割,工数,特価\n設計,設計,12,\n実装,実装,30,\n移行,実装,5,90000\n");
        return work;
    }

    [Fact]
    public void A_table_typed_column_read_while_its_table_is_made_says_so()
    {
        var wb = new Workbook(Book.Replace("\r\n", "\n"), Work());
        var said = string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} {d.Message}"));
        Assert.DoesNotContain("SR211", said);
        Assert.Contains("SR215", said);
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
