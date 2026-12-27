using System.Text;

namespace Soro.Tests;

/// <summary>
/// `file()` says a file as its place does (DESIGN.md §11.524): by its name alone, or, when the book reads another file
/// of that name, with as many of its folders as tell the two apart. Two machines' `Robot.log` were one file to `by file`,
/// `same file` and `countDistinct(file)` (73 files counted as 72: Soro-Lab r137). The name is by all the files the book
/// reads, whichever table reads them and whichever is made first.
/// </summary>
public class FileNamesTests
{
    static string Folder()
    {
        var dir = TestDirs.New();
        foreach (var (folder, rows) in new[] { ("s1", "1,a\n2,b\n"), ("s2", "3,c\n") })
        {
            Directory.CreateDirectory(Path.Combine(dir, folder));
            File.WriteAllText(Path.Combine(dir, folder, "Robot.csv"), "n,word\n" + rows, new UTF8Encoding(false));
        }
        File.WriteAllText(Path.Combine(dir, "s1", "Only.csv"), "n,word\n9,z\n", new UTF8Encoding(false));
        return dir;
    }

    static Workbook Sound(string text, string dir, Workbook? previous = null, BookSources? sources = null)
    {
        var wb = new Workbook(text, dir, sources, previous: previous);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        return wb;
    }

    [Fact]
    public void Two_files_of_one_name_are_two_and_said_with_their_folders()
    {
        var wb = Sound("table all from \"*/*.csv\"\n  col file = file()\n  col place = at\n", Folder());
        Assert.Contains("=> 3", wb.Query("countDistinct(all.file)"));
        var rows = wb.Query("all show n, file, place");
        Assert.Contains("s1/Robot.csv", rows);
        Assert.Contains("s2/Robot.csv", rows);
        // (A name no other file has: alone, as before.)
        Assert.Contains("Only.csv", rows);
        Assert.DoesNotContain("s1/Only.csv", rows);
        // (The place is the file and its line.)
        Assert.Contains("s2/Robot.csv:2", rows);
        Assert.Contains("=> 4", wb.Query("count(all where text(place) = file + \":\" + text(line()))"));
        // (Each file by itself: the rows of the two machines are not one run.)
        Assert.Contains("=> 2", wb.Query("count(all where file = \"s1/Robot.csv\")"));
    }

    [Fact]
    public void The_name_alone_compared_with_is_said_to_find_none_of_them()
    {
        var wb = new Workbook("table all from \"*/*.csv\"\n  col file = file()\n  subset robots where file = \"Robot.csv\"\n  subset only where file = \"Only.csv\"\n"
            + "value begun = count(all where file() starts \"Rob\")\n", Folder());
        var said = wb.Diagnostics.Where(d => d.Code == "SR330").Select(d => d.Message).ToList();
        Assert.Equal(2, said.Count);
        Assert.Contains(said, s => s.Contains("`file = \"Robot.csv\"` finds no row of the 2 files named Robot.csv") && s.Contains("\"s1/Robot.csv\", \"s2/Robot.csv\"") && s.Contains("`file ends \"/Robot.csv\"`"));
        Assert.Contains(said, s => s.Contains("`stem() starts \"Rob\"`"));
        // (As it says: none by the name alone, both by what it gives.)
        Assert.Contains("=> 0", wb.Query("count(all where file = \"Robot.csv\")"));
        Assert.Contains("=> 3", wb.Query("count(all where file ends \"/Robot.csv\")"));
        Assert.Contains("=> 3", wb.Query("count(all where stem() starts \"Rob\")"));
    }

    [Fact]
    public void The_name_is_by_all_the_files_of_the_book_whichever_table_reads_them()
    {
        // (The first is made before the second is read; the third chooses its rows, and is made after; the fourth takes its
        // file as one of two sources.)
        var wb = Sound("table a from \"s1/Robot.csv\"\n  col file = file()\n"
            + "table b from \"s2/Robot.csv\"\n  col file = file()\n"
            + "table c from \"s1/Robot.csv\"\n  col file = file()\n  where n > 1\n"
            + "table d from \"s2/Robot.csv\" as two, \"s1/Only.csv\" as only\n  col file = file()\n", Folder());
        Assert.Contains("s1/Robot.csv", wb.Query("a show file"));
        Assert.Contains("s2/Robot.csv", wb.Query("b show file"));
        Assert.Contains("s1/Robot.csv", wb.Query("c show file"));
        var d = wb.Query("d show file");
        Assert.Contains("s2/Robot.csv", d);
        Assert.DoesNotContain("s1/Only.csv", d);
    }

    [Fact]
    public void Files_that_may_not_be_there_are_none_under_a_table_that_chooses_rows_too()
    {
        // (The table under a `where` finds its files as the table itself would: `?` and all.)
        var wb = Sound("table helm? from \"none/*.csv\"\n  col n : number\n  where n > 1\n", Folder());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR222");
        Assert.Contains("=> 0", wb.Query("count(helm)"));
    }

    [Fact]
    public void A_table_that_comes_to_read_a_file_of_the_same_name_changes_what_the_first_says()
    {
        var dir = Folder();
        const string one = "table a from \"s1/Robot.csv\"\n  col file = file()\n  col place = at\n  col both = file + \" \" + text(place)\npivot p from a\n  rows file\n  col rows = count()\n";
        string two = one + "table b from \"s2/Robot.csv\"\n";
        var first = Sound(one, dir);
        Assert.DoesNotContain("s1/", first.Query("a show file, place"));
        // (From the version before, as read anew: its cells of `file()` are made again.)
        var second = Sound(two, dir, first);
        Equivalence.Same(Sound(two, dir), second, "a second file of the name");
        Assert.Contains("s1/Robot.csv", second.Query("p show file, rows"));
        // (And back.)
        Equivalence.Same(Sound(one, dir), Sound(one, dir, second), "the second file gone");
    }

    [Fact]
    public void A_file_of_the_same_name_written_since_changes_it_too()
    {
        // (The book as it was, and a file that came to be in a folder another table lists: what the first table says of its
        // own file, which did not change, is by the names of them all. The fact its cells read: FactKey.FileNames.)
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "s1"));
        Directory.CreateDirectory(Path.Combine(dir, "s2"));
        File.WriteAllText(Path.Combine(dir, "s1", "Robot.csv"), "n,word\n1,a\n2,b\n", new UTF8Encoding(false));
        const string book = "table a from \"s1/Robot.csv\"\n  col file = file()\n  col place = at\n  col both = file + \" \" + text(place)\npivot p from a\n  rows file\n  col rows = count()\n"
            + "table b? from \"s2/*.csv\"\n  col n : number\n";
        // (Read by the same readers, as an editor's book is: what the version before read of a file that stayed is kept.)
        var sources = new BookSources { Racy = TimeSpan.Zero };
        var first = Sound(book, dir, null, sources);
        Assert.DoesNotContain("s1/", first.Query("a show file, both"));
        File.WriteAllText(Path.Combine(dir, "s2", "Robot.csv"), "n,word\n3,c\n", new UTF8Encoding(false));
        var second = Sound(book, dir, first, sources);
        Equivalence.Same(Sound(book, dir), second, "a file of the name written since");
        Assert.Contains("s1/Robot.csv s1/Robot.csv:2", second.Query("a show both"));
        Assert.Contains("s1/Robot.csv", second.Query("p show file, rows"));
        File.Delete(Path.Combine(dir, "s2", "Robot.csv"));
        Equivalence.Same(Sound(book, dir), Sound(book, dir, second, sources), "and deleted");
    }
}
