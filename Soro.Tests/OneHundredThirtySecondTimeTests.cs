using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 132nd reading found (Soro-Lab r132, DESIGN.md §11.517): a log its writer holds open, which its folder
/// listed with no length (called empty, left out of the book, and read up to no line); kinds beside an `others` that
/// hold the same rows; and some rows of a table written as a value.
/// </summary>
public class OneHundredThirtySecondTimeTests
{
    const string Lines = "[2026-12-27 05:21:28] one\n[2026-12-27 05:21:29] two\n[2026-12-27 05:21:30] three\n";

    // A log written and not closed: on Windows its folder lists it with the length it had when it was made, none. The
    // table reads the lines it has, and the folder looked at does not call it empty.
    [Fact]
    public void A_log_its_writer_holds_open_is_read_to_the_length_it_has()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "closed.log"), "[2026-12-26 10:00:00] before\n", new UTF8Encoding(false));
        using var writer = new FileStream(Path.Combine(dir, "open.log"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        writer.Write(Encoding.UTF8.GetBytes(Lines));
        writer.Flush();
        var wb = new Workbook("table logs from \"*.log\"\n  format \"[{time:datetime}] {message}\"\n", dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        Assert.Contains("=> 4", wb.Query("count(logs)"));
        var folder = Inspector.Describe(dir);
        Assert.DoesNotContain("(empty)", folder);
        Assert.DoesNotContain("Not read", folder);
        // (Written on, it is read on: by the length it has then.)
        writer.Write(Encoding.UTF8.GetBytes("[2026-12-27 05:21:31] four\n"));
        writer.Flush();
        Assert.Contains("=> 5", new Workbook("table logs from \"*.log\"\n  format \"[{time:datetime}] {message}\"\n", dir).Query("count(logs)"));
    }

    const string Rows = "table t\n  key id\n  col source : text\n  col message : text\n  - 1, cef, pixel\n  - 2, cef, pixel\n  - 3, cef, other\n  - 4, js, warning\n  - 5, js, lost\n";

    static Workbook Book(string under) => new(Rows + under, TestDirs.New());

    // `subset cefOther where source = "cef"` beside `subset pixel where source = "cef" and …`, and an `others` after
    // them: the two hold two rows both, and the counts of the kinds are two more than the rows.
    [Fact]
    public void Kinds_beside_an_others_that_hold_the_same_rows_are_told()
    {
        var wb = Book("  subset pixel where source = \"cef\" and message = \"pixel\"\n  subset js where source = \"js\" and message = \"warning\"\n  subset cefOther where source = \"cef\"\n  others rest\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR329");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("'pixel' and 'cefOther' both hold 2 rows of 't'", said.Message);
        Assert.Contains("their counts add up to 2 more than the rows they hold", said.Message);
        Assert.Contains("`subset cefOther where … and not pixel`", said.Message);
        // (As it says: each row of one kind, and nothing to say.)
        var apart = Book("  subset pixel where source = \"cef\" and message = \"pixel\"\n  subset js where source = \"js\" and message = \"warning\"\n  subset cefOther where source = \"cef\" and not pixel\n  others rest\n");
        Assert.DoesNotContain(apart.Diagnostics, d => d.Code == "SR329");
        Assert.Contains("=> 1", apart.Query("count(cefOther)"));
        Assert.Contains("=> 1", apart.Query("count(rest)"));
    }

    // (Further in, under a subset: of its rows. Without an `others` they are conditions by a name, and may hold the same row.)
    [Fact]
    public void Kinds_further_in_are_told_of_the_subset_they_are_under_and_subsets_without_others_are_not()
    {
        var under = Book("  subset cef where source = \"cef\"\n    subset pixel where message = \"pixel\"\n    subset all3 where id <= 3\n    others rest\n");
        Assert.Contains("'pixel' and 'all3' both hold 2 rows of 'cef'", Assert.Single(under.Diagnostics, d => d.Code == "SR329").Message);
        Assert.DoesNotContain(Book("  subset pixel where message = \"pixel\"\n  subset cef where source = \"cef\"\n").Diagnostics, d => d.Code == "SR329");
    }

    // `value late = t where …`: rows, written as a value: the subset, as it is written under the table.
    [Fact]
    public void Rows_of_a_table_written_as_a_value_are_told_the_subset()
    {
        var said = Assert.Single(new Workbook(Rows + "\nvalue cefs = t where source = \"cef\"\n", TestDirs.New()).Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("a line under 't' (a table's, a pair's, a pivot's), `subset cefs where source = \"cef\"`", said.Message);
        Assert.Contains("value cefs = count(t where source = \"cef\")", said.Message);
        Assert.Contains("=> 3", new Workbook(Rows + "\nvalue cefs = count(t where source = \"cef\")\n", TestDirs.New()).Query("cefs"));
    }
}
