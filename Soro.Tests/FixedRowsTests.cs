using System.Text;

namespace Soro.Tests;

/// <summary>A file whose columns stand at fixed places, read as a table by the widths its book says.</summary>
public class FixedRowsTests
{
    // (As a report prints it: names, a line that rules them off, numbers at the right; a kanji takes two places.)
    const string Stock =
        "品番    品名                  倉庫      数量      単価  入庫日\r\n" +
        "------  --------------------  ----  ------  --------  ----------\r\n" +
        "A-1001  ボールペン 黒         東京      1200        80  2026-11-04\r\n" +
        "\r\n" +
        "B-2001  コピー用紙 A4 500枚   東京        85       420  2026-11-15\r\n" +
        "C-3001  トナー, K             福岡        12      9800  2026-10-28\r\n";

    static string Write(string name, string text, Encoding? encoding = null)
    {
        var path = Path.Combine(TestDirs.New(), name);
        File.WriteAllText(path, text, encoding ?? new UTF8Encoding(false));
        return path;
    }

    static List<string> Rows(Workbook wb, string table)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => string.Join("|", t.Columns.Select(c => wb.Format(wb.GetCell(t, r, c)))))];
    }

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));

    [Fact]
    public void A_line_is_cut_where_the_book_says_and_the_first_line_names_the_columns()
    {
        var path = Write("stock.txt", Stock);
        var wb = new Workbook("table stock from \"stock.txt\"\n  widths 8, 22, 6, 8, 10, 12\n  key 品番\n  col 金額 = 数量 * 単価\n", Path.GetDirectoryName(path)!);
        NoErrors(wb);
        Assert.Equal("品番 品名 倉庫 数量 単価 入庫日 金額", string.Join(" ", wb.FindTable("stock")!.Columns.Select(c => c.Name)));
        // The blanks around a cell are not part of it; an empty line and the line that rules the names off are no rows;
        // numbers and dates are found as in a CSV file; a comma in a cell is the cell's.
        Assert.Equal(["A-1001|ボールペン 黒|東京|1,200|80|2026-11-04|96,000", "B-2001|コピー用紙 A4 500枚|東京|85|420|2026-11-15|35,700", "C-3001|トナー, K|福岡|12|9,800|2026-10-28|117,600"], Rows(wb, "stock"));
        // Nothing is written to such a file.
        var (written, message) = RowEditor.Apply("table stock from \"stock.txt\"\n  widths 8, 22, 6, 8, 10, 12\n  key 品番\n", Path.GetDirectoryName(path)!, "stock", [new RowOp("delete", "A-1001")]);
        Assert.False(written);
        Assert.Contains("columns at fixed places", message);
        Assert.Equal(Stock, File.ReadAllText(path));
    }

    [Fact]
    public void The_columns_are_named_by_the_book_when_the_file_does_not_name_them_and_the_last_takes_what_is_left()
    {
        var path = Write("codes.dat", "0001TOKYO     open since 1998\n0002OSAKA     closed\n");
        var wb = new Workbook("table shops from \"codes.dat\"\n  widths 4, 10, 4\n  names code, city, note\n  col code : text\n", Path.GetDirectoryName(path)!);
        NoErrors(wb);
        Assert.Equal(["0001|TOKYO|open since 1998", "0002|OSAKA|closed"], Rows(wb, "shops"));
    }

    [Fact]
    public void A_CSV_file_without_a_line_of_names_is_named_by_the_book_too()
    {
        var path = Write("sales.csv", "1,apple,300\n2,pear,1200\n3,fig,150\n");
        var wb = new Workbook("table sales from \"sales.csv\"\n  names id, item, amount\n  key id\n  col amount : 円\n  total amount\nunit 円\n", Path.GetDirectoryName(path)!);
        NoErrors(wb);
        // The first line is a row as any other.
        Assert.Equal(["1|apple|300 円", "2|pear|1,200 円", "3|fig|150 円"], Rows(wb, "sales"));
        Assert.Equal("1,650 円", wb.Format(wb.FindTable("sales")!.Totals["amount"]));
        // A cell of it is found in the file on the line it is written on (the first row on the first line).
        Assert.Equal(0, wb.RowPlace(wb.FindTable("sales")!, 0)!.Value.Line);
        // A line with more fields than there are names is said, with its line.
        var wide = new Workbook("table sales from \"sales.csv\"\n  names id, item\n", Path.GetDirectoryName(path)!);
        Assert.Contains(wide.Diagnostics, d => d.Code == "SR223" && d.Message.Contains("line 1 has 3 fields, but there are 2 columns"));
    }

    [Fact]
    public void A_file_in_Shift_JIS_is_read_as_one_in_UTF_8_is()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var path = Write("stock.txt", Stock, Encoding.GetEncoding(932));
        var wb = new Workbook("table stock from \"stock.txt\"\n  widths 8, 22, 6, 8, 10, 12\n", Path.GetDirectoryName(path)!);
        NoErrors(wb);
        Assert.StartsWith("A-1001|ボールペン 黒|東京|", Rows(wb, "stock")[0]);
    }

    [Fact]
    public void The_widths_are_found_from_where_blanks_end_in_every_line()
    {
        var (isFixed, lines, widths) = FixedRows.Guess(Write("stock.txt", Stock));
        Assert.True(isFixed);
        Assert.Equal(5, lines.Length);
        Assert.Equal([8, 22, 6, 8, 10, 12], widths);         // (from the line that rules the names off, piece by piece)
        // Without such a line: a column starts where, in every line, blanks end.
        var plain = FixedRows.Guess(Write("plain.txt", "id    name        qty\n1     apple        12\n20    pear          3\n300   fig         140\n"));
        Assert.True(plain.Fixed);
        Assert.Equal([6, 12, 3], plain.Widths);
        // A file with commas between its fields is not one of columns at fixed places.
        Assert.False(FixedRows.Guess(Write("data.csv", "id,name\n1,apple\n2,pear\n")).Fixed);
    }

    [Fact]
    public void A_table_is_written_as_a_CSV_file_of_its_values()
    {
        var path = Write("stock.txt", Stock);
        var wb = new Workbook("table stock from \"stock.txt\"\n  widths 8, 22, 6, 8, 10, 12\n  col 数量 : 個\n  col 単価 : 円/個\n  col 金額 = 数量 * 単価\n  col 割合 = 0.25 : %\n  show 品番, 品名, 数量, 金額, 割合, 入庫日\nunit 個\nunit 円\n", Path.GetDirectoryName(path)!);
        NoErrors(wb);
        var target = Path.Combine(Path.GetDirectoryName(path)!, "out.csv");
        Assert.Equal(3, CsvExport.Write(wb, wb.FindTable("stock")!, target));
        // The columns the table shows; a number without its unit or its commas, a date as it is, a cell with a comma
        // between quotes; the mark that tells Excel it is UTF-8.
        var bytes = File.ReadAllBytes(target);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes.Take(3));
        Assert.Equal("品番,品名,数量,金額,割合,入庫日\r\nA-1001,ボールペン 黒,1200,96000,0.25,2026-11-04\r\nB-2001,コピー用紙 A4 500枚,85,35700,0.25,2026-11-15\r\nC-3001,\"トナー, K\",12,117600,0.25,2026-10-28\r\n",
            Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
        // And it reads back as a table of the same values.
        var back = new Workbook("table out from \"out.csv\"\n", Path.GetDirectoryName(path)!);
        Assert.Equal("C-3001|トナー, K|12|117,600|0.25|2026-10-28", Rows(back, "out")[2]);
    }

    [Theory]
    [InlineData("table t\n  widths 4, 5\n", "under `table NAME from FILE`")]
    [InlineData("table t from \"a.txt\"\n  widths 4, x\n", "write: widths 8, 12, 20")]
    [InlineData("table t from \"a.txt\"\n  widths 4, 0\n", "write: widths 8, 12, 20")]
    [InlineData("table t from \"a.txt\"\n  widths 4\n  widths 5\n", "once")]
    public void Widths_that_are_not_written_so_are_said(string book, string says)
    {
        var wb = new Workbook(book, TestDirs.New());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR110" && d.Message.Contains(says));
    }

    [Theory]
    [InlineData("AB漢字CD", "AB|漢字|CD")]
    [InlineData("AB漢", "AB|漢|")]
    [InlineData("A", "A||")]
    [InlineData("AB 漢字CDEF", "AB|漢字|CDEF")]     // a wide letter across the end of a column belongs to the column it starts in
    public void A_wide_letter_takes_two_places(string line, string cut) =>
        Assert.Equal(cut, string.Join("|", FixedRows.Cut(line, [2, 4, 2])));
}
