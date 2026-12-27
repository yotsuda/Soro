namespace Soro.Tests;

/// <summary>
/// What the 133rd reading found (Soro-Lab r133, DESIGN.md §11.518): kinds beside an `others` of which four pairs held
/// the same rows, one pair named and the others a number, so that the book was read a second time for the last.
/// </summary>
public class OneHundredThirtyThirdTimeTests
{
    const string Rows = "table t\n  key id\n  col source : text\n  col message : text\n  - 1, cef, pixel\n  - 2, cef, pixel\n  - 3, cef, other\n  - 4, js, warning\n  - 5, js, lost\n  - 6, ui, idle\n";

    static Workbook Book(string under) => new(Rows + under, TestDirs.New());

    // Three pairs: each is said with its rows, and each later kind's line with every kind it is not.
    [Fact]
    public void Every_pair_of_kinds_that_hold_the_same_rows_is_said_with_its_line()
    {
        var wb = Book("  subset pixel where message = \"pixel\"\n  subset cef where source = \"cef\"\n  subset low where id <= 1\n  subset js where source = \"js\"\n  subset lost where message = \"lost\" or id = 2\n  others rest\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR329").Message;
        Assert.Contains("'pixel' and 'cef' both hold 2 rows of 't'", said);
        Assert.Contains(", as do 'pixel' and 'low' (1", said);
        Assert.Contains("'pixel' and 'lost' (1", said);
        Assert.Contains("'js' and 'lost' (1", said);
        Assert.DoesNotContain("more pair", said);
        Assert.Contains("their counts add up to 5 more than the rows they hold", said);
        Assert.Contains("the later of two says so: `subset cef where … and not pixel`, `subset low where … and not pixel`, `subset lost where … and not pixel and not js`;", said);
        // (As it says, in one go: each row of the first kind that held it, and the counts are the rows.)
        var apart = Book("  subset pixel where message = \"pixel\"\n  subset cef where source = \"cef\" and not pixel\n  subset low where id <= 1 and not pixel\n  subset js where source = \"js\"\n  subset lost where (message = \"lost\" or id = 2) and not pixel and not js\n  others rest\n");
        Assert.DoesNotContain(apart.Diagnostics, d => d.Code == "SR329");
        Assert.Contains("=> 6", apart.Query("count(pixel) + count(cef) + count(low) + count(js) + count(lost) + count(rest)"));
    }
}
