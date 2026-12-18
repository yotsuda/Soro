using System.IO.Compression;

namespace Soro.Tests;

/// <summary>
/// What the code review of 2026-12-18 found (Soro-Lab reviews/20261218-d6ca7db): a new book written only as a new file
/// (B, DESIGN.md §11.309), a folder's draft in the order of its paths (C, §11.310), and a list of numbers in a list item
/// beginning where it says in Word (D, §11.311). What `mask` keeps out of what is written out (A, §11.308) is in MaskTests.
/// </summary>
public class ReviewOf20261218Tests
{
    [Fact]
    public void A_new_book_is_written_only_where_nothing_is()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "case.soro");
        Assert.True(BookWriter.WriteNew(path, "book case\r\n\r\nvalue a = 1\r\n"));
        Assert.Equal("book case\n\nvalue a = 1\n", File.ReadAllText(path));
        // (What came to be there meanwhile, another program's, another window's: not written over, and nothing left beside it.)
        File.WriteAllText(path, "theirs");
        Assert.False(BookWriter.WriteNew(path, "book mine\n"));
        Assert.Equal("theirs", File.ReadAllText(path));
        Assert.Equal(["case.soro"], Directory.GetFiles(dir).Select(Path.GetFileName));
        // (A folder of the name is taken too.)
        Directory.CreateDirectory(Path.Combine(dir, "logs.soro"));
        Assert.False(BookWriter.WriteNew(Path.Combine(dir, "logs.soro"), "book logs\n"));
    }

    [Fact]
    public void A_folders_draft_is_in_the_order_of_its_paths_not_as_the_disk_lists_them()
    {
        var dir = TestDirs.New();
        // (Two kinds of file, whose names a listing that ignores capitals puts the other way round: `a…` before `B…`.)
        File.WriteAllText(Path.Combine(dir, "a_jobs.csv"), "job,took\nx,1\n");
        File.WriteAllText(Path.Combine(dir, "B_app.log"), "2027-03-14 09:58:02.114 [INFO] start\n2027-03-14 09:58:03.020 [WARN] slow\n");
        var said = Inspector.Describe(dir);
        Assert.True(said.IndexOf("B_app.log", StringComparison.Ordinal) < said.IndexOf("a_jobs.csv", StringComparison.Ordinal), said);
        Assert.Equal(said, Inspector.Describe(dir));
    }

    [Fact]
    public void A_list_of_numbers_in_an_item_begins_where_it_says_in_Word()
    {
        var dir = TestDirs.New();
        const string book = "page p\n  ```md\n  - an item\n\n    5. five\n    6. six\n\n  7. seven\n  ```\n";
        var written = TabExport.Write(new Workbook(book, dir), Path.Combine(dir, "b.soro"), "p", Path.Combine(dir, "p.docx"));
        Assert.Null(written.Error);
        using var zip = ZipFile.OpenRead(written.Path!);
        using var reader = new StreamReader(zip.GetEntry("word/numbering.xml")!.Open());
        var numbering = reader.ReadToEnd();
        // (The list in the item stands a level in: it begins at 5 there. The one at the margin begins at 7, at its own.)
        Assert.Contains("<w:num w:numId=\"2\"><w:abstractNumId w:val=\"1\"/><w:lvlOverride w:ilvl=\"0\"><w:startOverride w:val=\"1\"/></w:lvlOverride><w:lvlOverride w:ilvl=\"1\"><w:startOverride w:val=\"5\"/>", numbering);
        Assert.Contains("<w:num w:numId=\"3\"><w:abstractNumId w:val=\"1\"/><w:lvlOverride w:ilvl=\"0\"><w:startOverride w:val=\"7\"/>", numbering);
    }
}
