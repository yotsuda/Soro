using Soro;
using Xunit;

namespace Soro.Tests;

/// <summary>
/// A file is always in quotes, and a name alone is a table of the book: `from "items.csv"`, `from items`,
/// `mark at "items.csv:2"`. Which of the two a source is is read off the line, not off an ending. DESIGN.md §11.441.
/// </summary>
public class QuotedFilesTests
{
    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), "id,n\na,1\nb,2\n");
        File.WriteAllText(Path.Combine(dir, "items"), "id,n\nc,3\n");
        return dir;
    }

    [Theory]
    [InlineData("table t from items.csv\n")]
    [InlineData("table t from *.csv\n")]
    [InlineData("table t from sub dir/items.csv\n")]
    [InlineData("table t from \"items.csv\", items.csv\n")]
    [InlineData("table t from items.csv as a, \"items\" as b\n")]
    public void A_file_without_quotes_is_no_source(string book)
    {
        var said = Assert.Single(new Workbook(book, Dir()).Diagnostics);
        Assert.Equal("SR110", said.Code);
        Assert.Contains("a table by its name or a file in quotes", said.Message);
    }

    [Fact]
    public void A_name_alone_is_a_table_and_the_same_name_in_quotes_a_file()
    {
        var dir = Dir();
        // In quotes: the file of that name, whatever its ending or with none.
        var file = new Workbook("table t from \"items\"\n  names id, n\n", dir);
        Assert.DoesNotContain(file.Diagnostics, d => d.Severity == Severity.Error);
        // Alone: a table of the book, and none is called so.
        var none = Assert.Single(new Workbook("table t from items\n", dir).Diagnostics);
        Assert.Equal("SR201", none.Code);
        Assert.Contains("a file is written in quotes: from \"items.csv\"", none.Message);
        // The two beside each other: the table `items` and the file "items.csv".
        var both = new Workbook("table items from \"items.csv\"\ntable t from items\n  where n > 1\n", dir);
        Assert.Empty(both.Diagnostics);
        Assert.Equal(1, both.FindTable("t")!.RowCount);
    }

    [Fact]
    public void A_place_is_in_quotes_at_the_margin_and_is_no_key_under_a_table()
    {
        var dir = Dir();
        const string book = "table t from \"items.csv\"\n";
        Assert.Empty(new Workbook(book + "mark at \"items.csv:2\", \"items.csv:3\"\n", dir).Diagnostics);
        Assert.Contains(new Workbook(book + "mark at items.csv:2\n", dir).Diagnostics, d => d.Code == "SR110" && d.Message.Contains("each place in quotes"));
        Assert.Contains(new Workbook(book + "mark at \"items.csv:2\", items.csv:3\n", dir).Diagnostics, d => d.Code == "SR110" && d.Message.Contains("each place in quotes"));
        // Under a table a text in quotes is a key: a place there is said to be the margin's, with or without a key.
        Assert.Contains(new Workbook(book + "  mark at \"items.csv:2\"\n", dir).Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("it is marked at the margin of the book"));
        Assert.Contains(new Workbook(book + "  key id\n  mark at \"items.csv:2\"\n", dir).Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("it is marked at the margin of the book"));
        Assert.Empty(new Workbook(book + "  key id\n  mark at \"a\"\n", dir).Diagnostics);
    }
}
