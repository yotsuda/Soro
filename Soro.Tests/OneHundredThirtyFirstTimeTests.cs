using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 131st reading found (Soro-Lab r131, DESIGN.md §11.516): a line of a table written at the margin, one of
/// two values chosen as other languages write it, a pivot said to have no `rows` beside the `rows` that could not be
/// read, and the file of a row asked of a table without such a column.
/// </summary>
public class OneHundredThirtyFirstTimeTests
{
    const string Table = "table t\n  key id\n  col kind : text\n  - 1, a\n  - 2, b\n";

    static List<Diagnostic> Errors(string book) => [.. new Workbook(book, TestDirs.New()).Diagnostics.Where(d => d.Severity == Severity.Error)];

    // `subset bad from t where …` at the margin, as a table made of another is written: where it goes is said, with
    // the line as it is written there.
    [Fact]
    public void A_subset_at_the_margin_is_told_the_table_it_goes_under()
    {
        var said = Assert.Single(Errors(Table + "\nsubset bad from t where kind = \"b\"\n"));
        Assert.Equal("SR110", said.Code);
        Assert.Contains("`subset` is a line of a table, a pivot, a pair or a compare, and stands under it, two spaces in", said.Message);
        Assert.Contains("under 't',\n  subset bad where kind = \"b\"", said.Message);
        // (Written there, it is read.)
        Assert.Empty(Errors(Table + "  subset bad where kind = \"b\"\n"));
    }

    // (Another line of a table, and one of a pivot alone; a word of none is unknown as it was.)
    [Theory]
    [InlineData("col n = 1", "`col` is a line of a table, a pivot, a pair or a compare")]
    [InlineData("rows kind", "`rows` is a line of a pivot, and stands under it")]
    [InlineData("hidden col n = 1", "`hidden` is a line of a table")]
    [InlineData("frobnicate x", "unknown keyword 'frobnicate' (at the left edge: book, table")]
    public void A_line_of_a_table_at_the_margin_is_told_so(string line, string says) =>
        Assert.Contains(says, Assert.Single(Errors(Table + "\n" + line + "\n")).Message);

    // `rows k = kind = "a" ? "a" : "x"`: the `?` is said with what chooses between two values, once: the pivot is not
    // said to need the `rows` it has.
    [Fact]
    public void One_of_two_values_written_with_a_question_mark_is_told_if_and_the_pivot_is_not_said_to_lack_rows()
    {
        var said = Assert.Single(Errors(Table + "\npivot kinds from t\n  rows k = kind = \"a\" ? \"a\" : \"x\"\n  col n = count()\n"));
        Assert.Equal("SR111", said.Code);
        Assert.Contains("unexpected character '?': one of two values by a condition is if(CONDITION, A, B)", said.Message);
        // (As it says, it is read; and a pivot with no `rows` line is still said to need one.)
        Assert.Empty(Errors(Table + "\npivot kinds from t\n  rows k = if(kind = \"a\", \"a\", \"x\")\n  col n = count()\n"));
        Assert.Equal("SR225", Assert.Single(Errors(Table + "\npivot kinds from t\n  col n = count()\n")).Code);
    }

    // `countDistinct(t.file)` of a table with no column `file`: the function that says it, and the column of it.
    [Fact]
    public void The_file_of_a_row_asked_as_a_column_is_told_the_function()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "id,message\n1,x\n2,y\n", new UTF8Encoding(false));
        var wb = new Workbook("table t from \"a.csv\"\n  key id\n", dir);
        Assert.Contains("`file()` says it of each row: a column of it, `col file = file()` under the table", wb.Query("countDistinct(t.file)"));
        Assert.Contains("`col file = file()`", wb.Query("count(t where file = \"a.csv\")"));
        // (Another name: the columns there are, as it was.)
        Assert.DoesNotContain("says it of each row", wb.Query("countDistinct(t.kind)"));
        Assert.Contains("=> 1", new Workbook("table t from \"a.csv\"\n  key id\n  col file = file()\n", dir).Query("countDistinct(t.file)"));
    }
}
