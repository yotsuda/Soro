using System.Text;

namespace Soro.Tests;

/// <summary>A pivot put together otherwise from its preview: the book's lines are written anew, and the book they make calculates.</summary>
public class PivotEditorTests
{
    const string Csv = "day,region,owner,amount,cost\n2027-01-05,east,x,300,100\n2027-01-08,west,y,1200,\n2027-02-01,east,y,500,200\n2027-02-10,west,x,700,300\n";

    const string Book = """
        // sales
        table data from "sales.csv"
          col month = day.yearMonth

        pivot summary from data
          rows region
          across month
          cell sum(amount)
          col total = sum(amount)
          col share = total / sum(data.amount) : %
          total cell, total
          note "by region"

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

    const string Several = "table data from \"sales.csv\"\n\npivot summary from data\n  rows region\n  col lines = count()\n  col most = max(amount)\n";

    [Fact]
    public void A_pivot_of_several_columns_of_its_own_has_no_one_value_to_choose()
    {
        // (Its first `col` was taken for its value once: "Values: Count", and a list of columns with nothing chosen.)
        var fields = PivotEditor.Fields(new Workbook(Several, Dir()), "summary")!;
        Assert.Null(fields.Function);
        Assert.Equal(["lines", "most"], fields.Own);
        // Its rows changed, those columns stay what it calculates: none is added.
        Assert.Equal("pivot summary from data\n  rows owner\n  col lines = count()\n  col most = max(amount)", Pivot(After(["owner"], null, null, null, Several).Text));
        // Given a column across, its cells count the rows.
        Assert.Contains("  rows region\n  across owner\n  cell count()\n", After(["region"], "owner", null, null, Several).Text);
    }

    [Fact]
    public void A_pivot_that_counts_its_rows_says_count_of_no_column()
    {
        var fields = PivotEditor.Fields(new Workbook("table data from \"sales.csv\"\n\npivot summary from data\n  rows region\n  col lines = count()\n", Dir()), "summary")!;
        Assert.Equal(("count", null, null), (fields.Function, fields.Column, fields.Own));
    }

    [Fact]
    public void Other_columns_down_and_another_across_are_written_into_its_lines_and_the_rest_stays()
    {
        var (text, wb) = After(["owner", "region"], "month", null, null);
        Assert.Equal("pivot summary from data\n  rows owner, region\n  across month\n  cell sum(amount)\n  col total = sum(amount)\n  col share = total / sum(data.amount) : %\n  total cell, total\n  note \"by region\"", Pivot(text));
        Assert.Equal(4, wb.FindTable("summary")!.RowCount);
        // The lines around the pivot are as they were.
        Assert.StartsWith("// sales\ntable data from \"sales.csv\"\n  col month = day.yearMonth\n\npivot summary", text);
        Assert.EndsWith("\n\ncheck sum(summary.total) = sum(data.amount)\nvalue n = count(data.day)\n", text);

        // Another column across.
        Assert.Contains("  rows region\n  across owner\n  cell sum(amount)", After(["region"], "owner", null, null).Text);
    }

    [Fact]
    public void Another_thing_calculated_is_said_by_the_cell_the_columns_that_said_the_same_and_the_check()
    {
        // A sum of another column: `cost` has an empty cell, which the formula says counts as nothing.
        var (text, wb) = After(["region"], "month", "sum", "cost");
        Assert.Equal("pivot summary from data\n  rows region\n  across month\n  cell sum(cost ?? 0)\n  col total = sum(cost ?? 0)\n  col share = total / sum(data.amount) : %\n  total cell, total\n  note \"by region\"", Pivot(text));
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
        Assert.Equal("pivot summary from data\n  rows region\n  col total = sum(amount)\n  col share = total / sum(data.amount) : %\n  total total\n  note \"by region\"", Pivot(text));
        Assert.Equal(3, wb.FindTable("summary")!.Sayable.Count());

        // And back: a column across again, with the cell that says the same as the column did.
        var (back, _) = After(["region"], "owner", null, null, text);
        Assert.Contains("  rows region\n  across owner\n  cell sum(amount)\n  col total = sum(amount)", back);

        // A pivot with nothing but its rows gets a column that says what is calculated.
        const string bare = "table data from \"sales.csv\"\n\npivot summary from data\n  rows region\n  across owner\n  cell sum(amount)\n";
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

    [Fact]
    public void What_a_pivot_calculates_is_one_of_those_a_spreadsheet_offers_in_its_order()
    {
        Assert.Equal(["sum", "count", "avg", "max", "min", "product", "countNumbers", "stdev", "stdevp", "var", "varp"], PivotEditor.Functions);
        // amount: 300, 1200, 500, 700 (east: 300, 500; west: 1200, 700). cost: 100, (empty), 200, 300.
        string Cells(string function, string column)
        {
            var (text, wb) = After(["region"], null, function, column, "table data from \"sales.csv\"\n\npivot summary from data\n  rows region\n  col v = sum(amount)\n");
            var t = wb.FindTable("summary")!;
            return text.Split('\n').Single(l => l.StartsWith("  col v")).Trim()[8..] + " -> " + string.Join(" | ", Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find("v")!))));
        }
        Assert.Equal("sum(amount) -> 800 | 1,900", Cells("sum", "amount"));
        Assert.Equal("count(owner) -> 2 | 2", Cells("count", "owner"));                  // how many there are: of any column
        Assert.Equal("avg(amount) -> 400 | 950", Cells("avg", "amount"));
        Assert.Equal("max(amount) -> 500 | 1,200", Cells("max", "amount"));
        Assert.Equal("min(amount) -> 300 | 700", Cells("min", "amount"));
        Assert.Equal("product(amount) -> 150,000 | 840,000", Cells("product", "amount"));
        Assert.Equal("countNumbers(cost) -> 2 | 1", Cells("countNumbers", "cost"));                  // the empty cell is not a number, and is no mistake
        Assert.Equal("count(cost) -> 2 | 1", Cells("count", "cost"));
        // Of a sample (divided by one less) and of all there is: east 300, 500 → 20,000 and 10,000; their roots.
        Assert.Equal("var(amount) -> 20,000 | 125,000", Cells("var", "amount"));
        Assert.Equal("varp(amount) -> 10,000 | 62,500", Cells("varp", "amount"));
        Assert.Equal("stdev(amount) -> 141.4214 | 353.5534", Cells("stdev", "amount"));
        Assert.Equal("stdevp(amount) -> 100 | 250", Cells("stdevp", "amount"));
        // A column with an empty cell: the empty one adds nothing to a sum, and is no part of anything else.
        Assert.Equal("sum(cost ?? 0) -> 300 | 300", Cells("sum", "cost"));
        Assert.Equal("avg(cost where cost is not empty) -> 150 | 300", Cells("avg", "cost"));
        // A deviation of a sample of one number is none.
        Assert.Equal("stdev(cost where cost is not empty) -> 70.7107 | ", Cells("stdev", "cost"));

        // And each is read back from the line as what it is.
        var fields = PivotEditor.Fields(new Workbook("table data from \"sales.csv\"\n\npivot summary from data\n  rows region\n  col v = stdevp(cost where cost is not empty)\n", Dir()), "summary")!;
        Assert.Equal(("stdevp", "cost"), (fields.Function, fields.Column));
    }

    [Fact]
    public void What_does_not_add_up_is_taken_out_of_the_totals_and_put_back_when_it_does()
    {
        // region × month has a combination no row is of when a row is taken away: its largest is empty, and a total of it would be a mistake.
        var dir = Dir();
        File.WriteAllText(Path.Combine(dir, "sales.csv"), Csv.Replace("2027-02-10,west,x,700,300\n", ""));
        string Apply(string book, string function)
        {
            var edit = PivotEditor.Set(new Workbook(book, dir), book, "summary", ["region"], "month", function, "amount");
            var lines = book.Split('\n').ToList();
            foreach (var e in edit.Also.Append(edit).OrderByDescending(e => e.StartLine))
            {
                lines.RemoveRange(e.StartLine, e.EndLine - e.StartLine);
                lines.InsertRange(e.StartLine, e.Text.Length == 0 ? [] : e.Text.TrimEnd('\n').Split('\n'));
            }
            var text = string.Join("\n", lines);
            var wb = new Workbook(text, dir);
            Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), text + "\n" + string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
            return text;
        }
        // The largest: out of the totals (the other column that is totalled stays; with none left, the line goes).
        var largest = Apply(Book.Replace("\r\n", "\n").Replace("  total cell, total\n", "  total cell, total, share\n"), "max");
        Assert.Contains("  cell max(amount)\n  col total = max(amount)\n  col share = total / sum(data.amount) : %\n  total share\n", largest);
        Assert.DoesNotContain("\n  total", Apply(Book.Replace("\r\n", "\n"), "avg").Split("pivot")[1].Split("note")[0]);
        // A sum again: back in the totals.
        Assert.Contains("  cell sum(amount)\n  col total = sum(amount)\n  col share = total / sum(data.amount) : %\n  total cell, total, share\n", Apply(largest, "sum"));
    }

    [Fact]
    public void The_shade_of_a_tables_stripes_is_a_line_of_the_book()
    {
        const string book = "table data from \"sales.csv\"\n  col amount : int\n\ntable own\n  key id\n  - a\n  - b\n\npivot summary from data\n  rows region\n  col n = count()\n";
        var dir = Dir();
        string Apply(string text, string table, string? shade)
        {
            var edit = StripesEditor.Set(new Workbook(text, dir), text, table, shade);
            Assert.True(edit.Ok, edit.Message);
            var lines = text.Split('\n').ToList();
            lines.RemoveRange(edit.StartLine, edit.EndLine - edit.StartLine);
            lines.InsertRange(edit.StartLine, edit.Text.Length == 0 ? [] : edit.Text.TrimEnd('\n').Split('\n'));
            var now = string.Join("\n", lines);
            var wb = new Workbook(now, dir);
            Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), now + "\n" + string.Join("\n", wb.Diagnostics.Select(d => d.Message)));
            // What the book says is what its preview is given.
            Assert.Equal(shade, BookModel.Build(wb).Tables.Single(t => t.Name == table).Stripes);
            return now;
        }
        // Written at the end of the table's lines; in a table that holds its own rows, before them.
        var blue = Apply(book, "data", "blue");
        Assert.StartsWith("table data from \"sales.csv\"\n  col amount : int\n  stripes blue\n\ntable own", blue);
        Assert.Contains("table own\n  key id\n  stripes off\n  - a\n  - b\n", Apply(book, "own", "off"));
        // Chosen again: the line says the other shade. Taken away: the line goes, and the table is as the reader's setting says.
        var green = Apply(blue, "data", "green");
        Assert.StartsWith("table data from \"sales.csv\"\n  col amount : int\n  stripes green\n\ntable own", green);
        Assert.Equal(book, Apply(green, "data", null));
        Assert.Equal(book, Apply(book, "data", null));

        // A view has stripes as a table has: the line is written under the view, and its preview is given the shade.
        const string viewed = "table m\n  key month, kind\n  col amount : int\n  - 2027-01, a, 1\n  - 2027-02, a, 2\n\nview wide from m\n  across month\n  show amount\n\nchart drawn from m\n  kind bar\n  y amount\n";
        var violet = Apply(viewed, "wide", "violet");
        Assert.Contains("view wide from m\n  across month\n  show amount\n  stripes violet\n\nchart drawn", violet);
        Assert.Equal(viewed, Apply(violet, "wide", null));
        Assert.Contains("is not a table or a view", StripesEditor.Set(new Workbook(viewed, dir), viewed, "drawn", "blue").Message);
        Assert.Contains(new Workbook(viewed.Replace("  show amount\n", "  show amount\n  stripes pink\n"), dir).Diagnostics, d => d.Message.Contains("'pink' is not a shade of stripes"));

        // A pivot has none, and what is no shade is said.
        Assert.Contains("pivot has no stripes", StripesEditor.Set(new Workbook(book, dir), book, "summary", "blue").Message);
        Assert.Contains("'red' is not one of", StripesEditor.Set(new Workbook(book, dir), book, "data", "red").Message);
        Assert.Contains(new Workbook(book.Replace("  col amount : int\n", "  stripes red\n"), dir).Diagnostics, d => d.Message.Contains("'red' is not a shade of stripes"));
        Assert.Contains(new Workbook(book + "  stripes blue\n", dir).Diagnostics, d => d.Message.Contains("a pivot has no stripes"));
    }
}
