using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 136th reading found (Soro-Lab r136, DESIGN.md §11.521): a file of rows of JSON looked at said a cell that
/// seems to hold a key "the first: line 1523", and the book that read it named the row history.jsonl:1522. The lines
/// were counted as of a CSV file, whose line of names is 1, of every file looked at.
/// </summary>
public class OneHundredThirtySixthTimeTests
{
    static readonly string Jwt = "eyJhbGciOiJSUzI1NiJ9." + new string('A', 300) + "." + new string('B', 100);

    // The line the book names the row that holds the key by: what the file looked at has to say.
    static int Named(string dir, string file)
    {
        var wb = new Workbook($"table t from \"{file}\"\n  mask secrets\n", dir);
        var at = wb.Query("t where secret(display) is not empty show at");
        var place = System.Text.RegularExpressions.Regex.Match(at, System.Text.RegularExpressions.Regex.Escape(file) + @":(\d+)");
        Assert.True(place.Success, at);
        return int.Parse(place.Groups[1].Value);
    }

    [Fact]
    public void A_row_of_JSON_looked_at_is_said_by_the_line_the_book_names_it_by()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "h.jsonl"), "{\"display\":\"one\",\"n\":1}\n{\"display\":\"two\",\"n\":2}\n{\"display\":\"" + Jwt + "\",\"n\":3}\n{\"display\":\"four\",\"n\":4}\n", new UTF8Encoding(false));
        Assert.Equal(3, Named(dir, "h.jsonl"));
        Assert.Contains("(the first: line 3)", Inspector.Describe(Path.Combine(dir, "h.jsonl")));
    }

    [Fact]
    public void So_is_one_after_a_blank_line_and_a_cell_of_two_lines()
    {
        var dir = TestDirs.New();
        // (Rows of JSON: a blank line is no row, and a text of two lines takes two lines of the CSV made of it.)
        File.WriteAllText(Path.Combine(dir, "h.jsonl"), "{\"display\":\"one\\nmore\",\"n\":1}\n\n{\"display\":\"two\",\"n\":2}\n{\"display\":\"" + Jwt + "\",\"n\":3}\n", new UTF8Encoding(false));
        Assert.Equal(4, Named(dir, "h.jsonl"));
        Assert.Contains("(the first: line 4)", Inspector.Describe(Path.Combine(dir, "h.jsonl")));
        // (A CSV file: its line of names is 1, and a cell in quotes that runs over two lines takes them.)
        File.WriteAllText(Path.Combine(dir, "h.csv"), "n,display\n1,\"one\nmore\"\n2,two\n3," + Jwt + "\n", new UTF8Encoding(false));
        Assert.Equal(5, Named(dir, "h.csv"));
        Assert.Contains("(the first: line 5)", Inspector.Describe(Path.Combine(dir, "h.csv")));
    }
}
