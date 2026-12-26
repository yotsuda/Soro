using System.Text;

namespace Soro.Tests;

/// <summary>A book reads its CSV files as the grid does: whatever their encoding and the sign between their fields.</summary>
public class BookSourceTests
{
    static Workbook Book(string dataName, string data, Encoding encoding)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, dataName), data, encoding);
        var book = Path.Combine(dir, "book.soro");
        File.WriteAllText(book, $"table 売上 from \"{dataName}\"\n  key 品目\n  col 金額 : 円\n\ncheck sum(売上.金額) = 600円\ncheck 売上[\"みかん, 大\"].金額 = 200円\nunit 円\n");
        return Workbook.Load(book);
    }

    static void Holds(Workbook wb)
    {
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(2, wb.Checks.Count);
        Assert.All(wb.Checks, c => Assert.True(c.Passed));
    }

    [Fact]
    public void UTF8_with_commas() =>
        Holds(Book("data.csv", "品目,金額\nりんご,100\n\"みかん, 大\",200\nぶどう,300\n", new UTF8Encoding(false)));

    // What Windows calls "Unicode", and what Excel writes as "Unicode text": UTF-16, tabs between the fields.
    [Fact]
    public void UTF16_with_tabs() =>
        Holds(Book("data.tsv", "品目\t金額\r\nりんご\t100\r\nみかん, 大\t200\r\nぶどう\t300\r\n", new UnicodeEncoding(false, true)));

    [Fact]
    public void Shift_JIS_with_semicolons()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Holds(Book("data.csv", "品目;金額\nりんご;100\nみかん, 大;200\nぶどう;300\n", Encoding.GetEncoding(932)));
    }
}
