using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// `this.列`: the row that asks, in what an aggregate reads of the rows it goes over; a name alone there is a column of
/// those rows or a name of the book, and no more a column of the row that asks (DESIGN.md §11.257).
/// </summary>
public class ThisRowTests
{
    const string Book = """
        value 下限 = 2

        table 売上
          key 番
          col 金額 : int
          - 1, 10
          - 2, 30
          - 3, 20
          col 累計 = sum(金額 where 番 <= this.番)
          col 以下 = count(where 金額 <= this.金額)

        table 明細
          col 日 : date
          col 量 : int
          - 2027-01-10, 1
          - 2027-01-20, 2
          - 2027-03-15, 5

        table 月別
          key 名
          col 日 : date
          col 予算 : int
          - a, 2027-01-05, 2
          - b, 2027-03-07, 9
          col 実績 = sum(明細.量 where 日.month = this.日.month)
          col 超え = count(明細 where 量 > this.予算)
          col 値 = count(明細 where 量 >= 下限)
          col 入れ子 = count(明細 where count(売上 where 番 = this.量) > 0)
          col 外 = count(明細 where count(売上 where 番 = this.量 and 金額 > 月別.予算 * 4) > 0)
          col 最初 = first(明細 where 量 > this.予算).量
          col 段 = first(売上 where 番 <= this.予算 sort 番 desc).金額

        pivot 月 from 明細
          rows 月 = 日.month
          col 平均 = avg(量)
          col 平均超 = count(where 量 > this.平均)

        """;

    static Workbook Calc(string more = "") => new(Book + more, TestDirs.New());
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];
    static string Wrong(Workbook wb, string table, string column) => Assert.IsType<ErrorValue>(wb.GetCell(wb.FindTable(table)!, 0, wb.FindTable(table)!.Find(column)!)).Message;
    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    [Fact]
    public void A_column_of_the_row_that_asks_is_said_with_this()
    {
        var wb = Calc();
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.ToString()));
        // Of the rows of the table the formula stands in, held against the row it stands on: what no name alone could say.
        Assert.Equal(["10", "40", "60"], Column(wb, "売上", "累計"));
        Assert.Equal(["1", "3", "2"], Column(wb, "売上", "以下"));
        // Of another table's rows; with what follows a column after it.
        Assert.Equal(["3", "5"], Column(wb, "月別", "実績"));
        Assert.Equal(["1", "0"], Column(wb, "月別", "超え"));
        Assert.Equal(["5", ""], Column(wb, "月別", "最初"));
        Assert.Equal(["30", "20"], Column(wb, "月別", "段"));
        // A value of the book is a name alone, as ever.
        Assert.Equal(["2", "2"], Column(wb, "月別", "値"));
        // Of an aggregate within another, the row that asks is the one the outer goes over; a row further out is said
        // by its table's name.
        Assert.Equal(["2", "2"], Column(wb, "月別", "入れ子"));
        Assert.Equal(["2", "0"], Column(wb, "月別", "外"));
        // A pivot's row asks what is counted of the rows behind it.
        Assert.Equal(["1", "0"], Column(wb, "月", "平均超"));
    }

    [Fact]
    public void A_name_alone_is_not_read_of_the_row_that_asks()
    {
        var wb = Calc("table 誤 from 月別\n  col 裸 = count(明細 where 量 > 予算)\n  col 外で = this.予算 + 1\n  col 無い = count(明細 where 量 > this.無)\n  col 窓 = cumsum(予算 where 予算 <= this.予算)\n"
            + "value 余白 = count(明細 where 量 > this.量)\n");
        // (Read so, the answer changed when 明細 came to have a column of the name, with nothing said.)
        string bare = Wrong(wb, "誤", "裸");
        Assert.Contains("unknown name '予算'", bare);
        Assert.Contains("write this.予算", bare);
        // Where no aggregate reads other rows, the row's own column is its name alone: not written two ways.
        Assert.Contains("its column is the name alone, `予算`", Wrong(wb, "誤", "外で"));
        Assert.Contains("'誤', whose row asks, has no column '無'", Wrong(wb, "誤", "無い"));
        Assert.Contains("no row asks here", Assert.IsType<ErrorValue>(wb.Evaluate("余白")).Message);
        // Along a window the rows that count are found once for all that ask: nothing of the row asking is read there.
        Assert.Contains("is not read in cumsum(…)", Wrong(wb, "誤", "窓"));
        // A thing held against itself is told both ways to say what was meant.
        var same = Assert.Throws<SyntaxException>(() => ExprParser.Parse("count(明細 where 量 = 量)"));
        Assert.Contains("by 量", same.Message);
        Assert.Contains("this.量", same.Message);
    }

    [Fact]
    public void A_question_and_a_workbook_of_Excel_read_it_the_same()
    {
        var wb = Calc();
        string answer = Asked(wb, "月別 col n = count(明細 where 量 > this.予算) show 名, n");
        Assert.DoesNotContain("error", answer);
        Assert.Matches(@"a\s+\|?\s*1", answer);
        var t = wb.FindTable("月別")!;
        var excel = new ExcelFormula(wb, x => x.Name, v => v);
        Assert.Contains("月別[[#This Row],[予算]]", excel.ForColumn(t, t.Find("超え")!));
        var sales = wb.FindTable("売上")!;
        Assert.Contains("売上[[#This Row],[番]]", excel.ForColumn(sales, sales.Find("累計")!));
    }
}
