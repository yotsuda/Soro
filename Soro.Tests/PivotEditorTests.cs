using System.Text;

namespace Soro.Tests;

/// <summary>A pivot put together otherwise from its preview: the book's lines are written anew, and the book they make calculates.</summary>
public class PivotEditorTests
{
    const string Csv = "day,region,owner,amount,cost\n2027-01-05,east,x,300,100\n2027-01-08,west,y,1200,\n2027-02-01,east,y,500,200\n2027-02-10,west,x,700,300\n";

    const string Book = """
        // sales
        table data from sales.csv
          col month = month(day)

        pivot summary from data
          rows region
          cols month
          cell sum(amount)
          col total = sum(amount)
          col share = total / sum(data.amount) : %
          total cell, total
          note by region

        check sum(summary.total) = sum(data.amount)
        value n = count(data.day)

        """;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "sales.csv"), Csv, new UTF8Encoding(false));
        return dir;
    }

    // The book after the pivot was set so: the edits made in its text, and the book they give calculated.
    static (string Text, Workbook Book) After(IReadOnlyList<string> rows, string? cols, string? function, string? column, string book = Book)
    {
        var dir = Dir();
        var edit = PivotEditor.Set(new Workbook(book, dir), book, "summary", rows, cols, function, column);
        Assert.True(edit.Ok, edit.Message);
        var lines = book.Replace("\r\n", "\n").Split('\n').ToList();
        // From the last to the first: the lines before an edit stay where they are.
        foreach (var e in edit.Also.Append(edit).OrderByDescending(e => e.StartLine))
        {
            lines.RemoveRange(e.StartLine, e.EndLine - e.StartLine);
            lines.InsertRange(e.StartLine, e.Text.Length == 0 ? [] : e.Text.TrimEnd('\n').Split('\n'));
        }
        var text = string.Join("\n", lines);
        var wb = new Workbook(text, dir);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), text + "\n" + string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        return (text, wb);
    }

    static string Pivot(string text) => string.Join("\n", text.Split('\n').SkipWhile(l => !l.StartsWith("pivot")).TakeWhile(l => l.Length > 0));

    [Fact]
    public void What_a_pivot_is_made_of_is_read_from_its_lines()
    {
        var fields = PivotEditor.Fields(new Workbook(Book, Dir()), "summary")!;
        Assert.Equal(("data", "region", "month", "sum", "amount"), (fields.Source, string.Join(",", fields.Rows), fields.Cols, fields.Function, fields.Column));
        // Every column of the table it is made from can be chosen, a calculated one too; which hold numbers is said.
        Assert.Equal(["day", "region", "owner", "amount:n", "cost:n", "month"], fields.Columns.Select(c => c.Name + (c.Number ? ":n" : "")));
        Assert.Null(PivotEditor.Fields(new Workbook(Book, Dir()), "data"));
    }

    [Fact]
    public void Other_columns_down_and_another_across_are_written_into_its_lines_and_the_rest_stays()
    {
        var (text, wb) = After(["owner", "region"], "month", null, null);
        Assert.Equal("pivot summary from data\n  rows owner, region\n  cols month\n  cell sum(amount)\n  col total = sum(amount)\n  col share = total / sum(data.amount) : %\n  total cell, total\n  note by region", Pivot(text));
        Assert.Equal(4, wb.FindTable("summary")!.RowCount);
        // The lines around the pivot are as they were.
        Assert.StartsWith("// sales\ntable data from sales.csv\n  col month = month(day)\n\npivot summary", text);
        Assert.EndsWith("\n\ncheck sum(summary.total) = sum(data.amount)\nvalue n = count(data.day)\n", text);

        // Another column across.
        Assert.Contains("  rows region\n  cols owner\n  cell sum(amount)", After(["region"], "owner", null, null).Text);
    }

    [Fact]
    public void Another_thing_calculated_is_said_by_the_cell_the_columns_that_said_the_same_and_the_check()
    {
        // A sum of another column: `cost` has an empty cell, which the formula says counts as nothing.
        var (text, wb) = After(["region"], "month", "sum", "cost");
        Assert.Equal("pivot summary from data\n  rows region\n  cols month\n  cell sum(cost ?? 0)\n  col total = sum(cost ?? 0)\n  col share = total / sum(data.amount) : %\n  total cell, total\n  note by region", Pivot(text));
        Assert.Contains("\ncheck sum(summary.total) = sum(data.cost ?? 0)\n", text);
        Assert.EndsWith("=> 600", wb.Query("sum(summary.total)"));

        // An average: the check that the pivot's total is the table's no longer says a true thing, and is taken out.
        var (average, _) = After(["region"], "month", "avg", "amount");
        Assert.Contains("  cell avg(amount)\n  col total = avg(amount)", average);
        Assert.DoesNotContain("check sum(summary.total)", average);
        Assert.Contains("value n = count(data.day)", average);

        // The number of rows needs no column.
        Assert.Contains("  cell count()\n  col total = count()", After(["region"], "month", "count", null).Text);
    }

    [Fact]
    public void Without_a_column_across_the_cell_goes_and_one_column_says_what_is_calculated()
    {
        var (text, wb) = After(["region"], null, null, null);
        Assert.Equal("pivot summary from data\n  rows region\n  col total = sum(amount)\n  col share = total / sum(data.amount) : %\n  total total\n  note by region", Pivot(text));
        Assert.Equal(3, wb.FindTable("summary")!.Columns.Count);

        // And back: a column across again, with the cell that says the same as the column did.
        var (back, _) = After(["region"], "owner", null, null, text);
        Assert.Contains("  rows region\n  cols owner\n  cell sum(amount)\n  col total = sum(amount)", back);

        // A pivot with nothing but its rows gets a column that says what is calculated.
        const string bare = "table data from sales.csv\n\npivot summary from data\n  rows region\n  cols owner\n  cell sum(amount)\n";
        Assert.Contains("pivot summary from data\n  rows region\n  col total = max(amount)", After(["region"], null, "max", "amount", bare).Text);
    }

    [Theory]
    [InlineData("", null, "needs a column for its rows")]
    [InlineData("region,region", null, "down the rows once")]
    [InlineData("region", "region", "down the rows already")]
    [InlineData("nothing", null, "has no column 'nothing'")]
    public void What_cannot_be_made_is_said(string rows, string? cols, string says)
    {
        var edit = PivotEditor.Set(new Workbook(Book, Dir()), Book, "summary", rows.Length == 0 ? [] : rows.Split(','), cols, null, null);
        Assert.False(edit.Ok);
        Assert.Contains(says, edit.Message);
    }
}