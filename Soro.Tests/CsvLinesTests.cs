using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// A line of a CSV file is split into its fields by the rules the file is read by, wherever Soro writes into it: a quote
/// opens a quoted field only at the start of a field (DESIGN.md §11.217). The grid wrote by another reading, where a
/// quote anywhere opened one, and by commas whatever the file's sign: a cell of a line with inches in it, or of a file
/// of semicolons, was written past the end of its line.
/// </summary>
public class CsvLinesTests
{
    [Fact]
    public void A_quote_inside_a_field_is_a_character_as_the_file_is_read()
    {
        Assert.Equal(3, Csv.FieldCount("5\",6\",x"));
        Assert.Equal((6, 7), Csv.FieldSpan("5\",6\",x", 2));
        Assert.False(Csv.RunsOver("5\",x"));
        Assert.True(Csv.RunsOver("a,\"b, c"));
        Assert.Equal(0, Csv.FieldCount(""));
        Assert.Equal((5, 6), Csv.FieldSpan("a;\"\";b", 2, ';'));
        // And as the tree reads them: the same fields, the same values.
        foreach (var line in new[] { "5\",6\",x", "a,\"x, y\",\"say \"\"hi\"\"\"", "\"a\"b,c", "a,,\"\"" })
        {
            var record = CsvTree.Parse(line)[0];
            Assert.Equal(record.FieldCount, Csv.FieldCount(line));
            for (int i = 0; i < record.FieldCount; i++) Assert.Equal(record.Span(i), Csv.FieldSpan(line, i));
        }
    }

    [Fact]
    public void A_row_written_in_a_book_may_have_blanks_before_a_quote()
    {
        Assert.Equal([" a", "x, y", " b"], Csv.Parse(" a, \"x, y\", b")[0]);
        // A quote inside a field is a character there too.
        Assert.Equal([" 5\"", " 6\""], Csv.Parse(" 5\", 6\"")[0]);
        Assert.Equal(2, Csv.FieldCount(" 5\", 6\"", row: true));
    }

    static string Dir(string file, string text)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, file), text, new UTF8Encoding(false));
        return dir;
    }

    static string Set(string dir, string book, string column, string value)
    {
        var path = Path.Combine(dir, "book.soro");
        File.WriteAllText(path, book, new UTF8Encoding(false));
        var wb = new Workbook(book, dir);
        var t = wb.FindTable("t")!;
        var change = GridEditor.Set(wb, path, book, t, 0, column, value);
        Assert.True(change.Ok, change.Message);
        var applied = GridEditor.Apply(wb, change.Edits);
        return Assert.Single(applied).Value;
    }

    [Fact]
    public void A_cell_of_a_line_with_inches_in_it_is_written_into_its_own_place()
    {
        var dir = Dir("pipes.csv", "a,b,c\n5\",6\",x\n");
        Assert.Equal("a,b,c\n5\",6\",y\n", Set(dir, "table t from \"pipes.csv\"\n", "c", "y"));
    }

    [Fact]
    public void A_cell_of_a_file_of_semicolons_is_written_between_its_semicolons()
    {
        var dir = Dir("items.csv", "a;b;c\n1;2;3\n");
        Assert.Equal("a;b;c\n1;2;\"4,5\"\n", Set(dir, "table t from \"items.csv\"\n", "c", "4,5"));
        Assert.Equal("a;b;c\n1;\"x;y\";3\n", Set(dir, "table t from \"items.csv\"\n", "b", "x;y"));
    }

    [Fact]
    public void A_cell_of_a_row_written_in_the_book_is_written_into_its_own_place()
    {
        var dir = TestDirs.New();
        Assert.Equal("table t\n  col a\n  col b\n  col c\n  - 5\", 6\", y\n", Set(dir, "table t\n  col a\n  col b\n  col c\n  - 5\", 6\", x\n", "c", "y"));
    }
}
