namespace Soro.Tests;

/// <summary>
/// The groups of a column that points to a table are every row of that table: a row taken out of it is a group
/// gone, even when the source has no rows and so reads no cell that points there. (Random edits, run 133 of
/// estimate.soro: the groups of the version before were kept, one of them a row no more there.)
/// </summary>
public class GroupsOfAPointingColumnTests
{
    const string Book = """
        value 税率 = 10%
        value 予算 = 450万円

        table 単価表
          key 役割
          col 単価 : 円/人日
          - 設計, 80000
          - 実装, 70000
          - 試験, 60000

        table 明細 from "items.csv"
          key 品目
          col 役割 : 単価表
          col 工数 : 人日
          col 特価 : 円/人日
          col 単価 = 特価 ?? 役割.単価
          col 金額 = 工数 * 単価
          total 工数, 金額

        pivot 役割別 from 明細
          rows 役割
          col 工数 = sum(工数)
          col 金額 = sum(金額)
          col 割合 = 金額 / sum(明細.金額) : %

        check 明細["設計"].金額 = 96万円
        check sum(明細.金額) * (1 + 税率) <= 予算

        chart 役割別の金額 from 役割別
          kind bar
          y 金額
        unit 円
        unit 人日
        """;

    [Fact]
    public void A_row_taken_out_of_a_table_of_kinds_read_by_a_table_of_no_rows()
    {
        var dir = TestDirs.New();
        string csv = Path.Combine(dir, "items.csv");
        File.WriteAllText(csv, "品目,役割,工数,特価\n設計,設計,12,\n実装,実装,30,\n結合試験,試験,8,\n移行,実装,5,90000\n");
        // (As an editor has it: the preview made first, its chart naming the groups.)
        static string Seen(Workbook wb) { BookModel.Build(wb); return Equivalence.Seen(wb); }
        var sources = new BookSources(null);
        var first = new Workbook(Book, dir, sources, default, null);
        Seen(first);
        File.WriteAllText(csv, "品目,役割,工数,特価\n");
        File.SetLastWriteTimeUtc(csv, DateTime.UtcNow.AddSeconds(5));
        var second = new Workbook(Book, dir, sources, default, first);
        Assert.Equal(Seen(new Workbook(Book, dir)), Seen(second));
        string then = Book.Replace("  - 実装, 70000", "//~  - 実装, 70000");
        Assert.Equal(Seen(new Workbook(then, dir)), Seen(new Workbook(then, dir, sources, default, second)));
    }
}
