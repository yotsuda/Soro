using Soro;
using Xunit;

namespace Soro.Tests;

/// <summary>
/// `col NAME?` under a table that reads files: the file's column of that name, empty where the file has none (as
/// under a table of several sources, for a source that has none). DESIGN.md §11.492.
/// </summary>
public class MaybeOfAFileTests
{
    static string Errors(Workbook wb) => string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));

    static string Cell(Workbook wb, string table, int row, string column)
    {
        var t = wb.FindTable(table)!;
        return wb.Format(wb.GetCell(t, row, t.Find(column)!)).Trim();
    }

    const string Book = "table orders from \"orders.csv\"\n  key id\n  col discount? : int\n  col net = price - (discount ?? 0)\n";

    [Fact]
    public void A_column_the_file_has_not_is_a_column_of_nothing_and_the_files_own_when_it_has_it()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "orders.csv"), "id,price\na,100\nb,250\n");
        var without = new Workbook(Book, dir);
        Assert.Equal("", Errors(without));
        Assert.Equal(["", ""], Enumerable.Range(0, 2).Select(r => Cell(without, "orders", r, "discount")));
        Assert.Equal(["100", "250"], Enumerable.Range(0, 2).Select(r => Cell(without, "orders", r, "net")));
        Assert.Equal("=> 2", without.Query("count(orders where discount is empty)").Replace("\r\n", "\n").Split('\n')[^1].Trim());
        // (The file of another version has it: the same book reads it, by the type said.)
        File.WriteAllText(Path.Combine(dir, "orders.csv"), "id,price,discount\na,100,10\nb,250,\n");
        var with = new Workbook(Book, dir);
        Assert.Equal("", Errors(with));
        Assert.Equal(["10", ""], Enumerable.Range(0, 2).Select(r => Cell(with, "orders", r, "discount")));
        Assert.Equal(["90", "250"], Enumerable.Range(0, 2).Select(r => Cell(with, "orders", r, "net")));
        // (From the book made before, the file changed under it: the same as read anew.)
        var again = new Workbook(Book, dir, previous: without);
        Assert.Equal(["90", "250"], Enumerable.Range(0, 2).Select(r => Cell(again, "orders", r, "net")));
    }

    [Fact]
    public void Without_the_mark_a_column_the_file_has_not_is_said_with_the_mark_to_write()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "orders.csv"), "id,price\na,100\n");
        var said = Assert.Single(new Workbook("table orders from \"orders.csv\"\n  col discount : int\n", dir).Diagnostics, d => d.Code == "SR205");
        Assert.Contains("a column the file may not have, empty then: col discount?", said.Message);
    }

    [Theory]
    [InlineData("table t\n  key id\n  col extra?\n  - a\n", "`col extra?` is a column the data may not have: of a table that reads files")]
    [InlineData("table orders from \"orders.csv\"\ntable late from orders\n  col extra?\n", "`col extra?` is a column the data may not have")]
    [InlineData("table orders from \"orders.csv\"\n  col extra? = price * 2\n", "it has no formula (a column a formula makes: col extra = price * 2)")]
    public void Where_the_mark_cannot_stand_is_said(string book, string says)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "orders.csv"), "id,price\na,100\n");
        Assert.Contains(says, Errors(new Workbook(book, dir)));
    }
}
