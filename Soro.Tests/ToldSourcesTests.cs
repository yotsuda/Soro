namespace Soro.Tests;

/// <summary>
/// What a pattern finds, kept while whoever keeps the sources tells of each change under its folder (DESIGN.md §11.17):
/// as an editor that watches the folders does. Not told, each calculation lists the folders again.
/// </summary>
public class ToldSourcesTests
{
    const string Book = "table runs from \"logs/**/*.csv\"\n";

    static string Folder()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "logs", "jan"));
        File.WriteAllText(Path.Combine(dir, "logs", "a.csv"), "n\n1\n2\n");
        File.WriteAllText(Path.Combine(dir, "logs", "jan", "b.csv"), "n\n3\n");
        return dir;
    }

    [Fact]
    public void Not_told_a_file_put_in_the_folder_is_found_at_the_next_calculation()
    {
        var dir = Folder();
        var sources = new BookSources();
        var before = new Workbook(Book, dir, sources);
        Assert.Equal(3, before.FindTable("runs")!.RowCount);
        File.WriteAllText(Path.Combine(dir, "logs", "jan", "c.csv"), "n\n4\n");
        Assert.Equal(4, new Workbook(Book, dir, sources, previous: before).FindTable("runs")!.RowCount);
    }

    [Fact]
    public void Told_what_a_pattern_found_is_kept_until_a_change_under_its_folder_is_told()
    {
        var dir = Folder();
        var sources = new BookSources { Told = true };
        var book = new Workbook(Book, dir, sources);
        Assert.Equal(3, book.FindTable("runs")!.RowCount);
        Assert.Equal([Path.Combine(dir, "logs")], book.ListedFolders);

        // A file put in, not told yet: the folders are not listed again.
        var added = Path.Combine(dir, "logs", "jan", "c.csv");
        File.WriteAllText(added, "n\n4\n");
        book = new Workbook(Book, dir, sources, previous: book);
        Assert.Equal(3, book.FindTable("runs")!.RowCount);

        // A change told somewhere else: still kept.
        sources.Changed([Path.Combine(dir, "elsewhere.csv")]);
        Assert.Equal(3, new Workbook(Book, dir, sources, previous: book).FindTable("runs")!.RowCount);

        // Told of the file (in a folder under the pattern's): found.
        sources.Changed([added]);
        book = new Workbook(Book, dir, sources, previous: book);
        Assert.Equal(4, book.FindTable("runs")!.RowCount);

        // A folder deleted, told as the folder above it: what was in it is gone.
        Directory.Delete(Path.Combine(dir, "logs", "jan"), true);
        sources.Changed([dir]);
        Assert.Equal(2, new Workbook(Book, dir, sources, previous: book).FindTable("runs")!.RowCount);

        // Anything may have changed (the window came back): listed again.
        File.WriteAllText(Path.Combine(dir, "logs", "d.csv"), "n\n5\n");
        sources.Changed(null);
        Assert.Equal(3, new Workbook(Book, dir, sources).FindTable("runs")!.RowCount);
    }
}
