using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// A file open in an editor is the table it is on the disk: what stands between its fields is told by its first lines
/// there too (DESIGN.md §11.270). Read with a comma whatever it was parted by, a file of semicolons was one column in
/// the book while it was open.
/// </summary>
public class OpenFileSignTests
{
    const string Semicolons = "id;amount\na;10\nb;20\n";

    [Fact]
    public void A_text_is_read_by_the_sign_its_first_lines_tell()
    {
        Assert.Equal(';', CsvTree.Read(Semicolons).Delimiter);
        Assert.Equal('\t', CsvTree.Read("id\tamount\na\t10\n").Delimiter);
        Assert.Equal(',', CsvTree.Read("id,amount\na,10\n").Delimiter);
        Assert.Equal('\t', CsvTree.Read("id\n", ".tsv").Delimiter);
        Assert.Equal(2, CsvTree.Read(Semicolons)[1].FieldCount);
    }

    [Fact]
    public void A_change_that_makes_the_first_lines_tell_another_sign_reads_the_text_by_it()
    {
        var commas = CsvTree.Read("id,amount\na,10\nb,20\n");
        // (One comma made a semicolon: the lines still tell a comma, and the tree is the one changed.)
        var one = commas.WithChange(1, 1, 1, 2, ";");
        Assert.Same(one, one.Reread());
        // (All of them: the text is a file of semicolons now.)
        var all = one.WithChange(0, 2, 0, 3, ";").WithChange(2, 1, 2, 2, ";").Reread();
        Assert.Equal(';', all.Delimiter);
        Assert.Equal(Semicolons, all.Text);
        Assert.Equal(2, all[2].FieldCount);
    }

    [Fact]
    public void A_book_reads_a_file_of_semicolons_open_in_an_editor_as_it_reads_it_from_the_disk()
    {
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "t.csv");
        File.WriteAllText(path, Semicolons, new UTF8Encoding(false));
        const string book = "table t from \"t.csv\"\n  key id\n  col amount : int\n\ncheck sum(t.amount) = 30\n";
        var closed = new Workbook(book, dir);
        var open = new Workbook(book, dir, new BookSources(file => string.Equals(Path.GetFullPath(file), path, StringComparison.OrdinalIgnoreCase) ? CsvTree.Read(Semicolons, ".csv") : null));
        foreach (var wb in new[] { closed, open })
        {
            Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
            Assert.True(Assert.Single(wb.Checks).Passed);
        }
    }

    // Random edits, number 573: a heading of tabs over a line of commas, a file of an odd length. From the disk, the last
    // byte of the part looked at was left out (a whole number of two-byte characters, of every encoding), and with it the
    // last line break: the last line was not counted, and the heading told tabs. Open in an editor, the whole text told
    // commas. One file, two tables.
    [Theory]
    [InlineData("at\tquery\ttook\terror\n2027-03-14 09:58:09.500,UPDATE payments,5000ms,lock wait timeout\n")]
    [InlineData("at\tquery\ttook\terror\n2027-03-14 09:58:09.500,UPDATE payments,5000ms,lock wait timeouts\n")]
    [InlineData("id;amount\na;10\nb;20\n")]
    public void A_file_is_read_by_the_same_sign_from_the_disk_and_open_in_an_editor(string text)
    {
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "d.csv");
        File.WriteAllText(path, text, new UTF8Encoding(false));
        const string book = "table d from \"d.csv\"\n";
        var closed = new Workbook(book, dir);
        var open = new Workbook(book, dir, new BookSources(file => string.Equals(Path.GetFullPath(file), path, StringComparison.OrdinalIgnoreCase) ? CsvTree.Read(text, ".csv") : null));
        Assert.Equal(closed.Query("d"), open.Query("d"));
        Assert.Equal(string.Join("\n", closed.Diagnostics.Select(d => d.Message)), string.Join("\n", open.Diagnostics.Select(d => d.Message)));
    }
}
