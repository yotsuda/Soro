using System.IO.Compression;
using System.Text;

namespace Soro.Tests;

/// <summary>
/// Files read as they were sent: a zip as a folder, a .gz as the file it holds, each unpacked once beside the made files
/// and named by where it is in the archive (DESIGN.md §11.224).
/// </summary>
[Collection("made files")]      // (Not beside MadeFilesTests: see there.)
public class PackedTests
{
    static void Zip(string path, params (string Name, string Text)[] entries)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            using var to = zip.CreateEntry(name).Open();
            to.Write(Encoding.UTF8.GetBytes(text));
        }
    }

    static void Gz(string path, string text)
    {
        using var to = new GZipStream(File.Create(path), CompressionLevel.Fastest);
        to.Write(Encoding.UTF8.GetBytes(text));
    }

    static string Errors(Workbook wb) => string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => $"{d.Code}: {d.Message}"));

    static List<string> Column(Workbook wb, string table, string column)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Shown(t, r, t.Find(column)!))];
    }

    [Fact]
    public void A_zip_is_read_as_a_folder_and_its_rows_are_named_by_their_place_in_it()
    {
        var dir = TestDirs.New();
        Zip(Path.Combine(dir, "case.zip"), ("logs/a.csv", "id,n\na1,1\na2,2\n"), ("logs/sub/b.csv", "id,n\nb1,3\n"), ("readme.txt", "hello"));
        var wb = new Workbook("table t from \"case.zip/logs/**/*.csv\"\n  key id\n  col f = file()\n  col p = path()\nvalue total = sum(t.n)\n", dir);
        Assert.Equal("", Errors(wb));
        Assert.Equal(3, wb.FindTable("t")!.RowCount);
        Assert.Equal("6", wb.Shown(wb.Values.First(v => v.Name == "total").Value, "total"));
        Assert.Equal(["a.csv", "a.csv", "b.csv"], Column(wb, "t", "f"));
        Assert.Equal(Path.Combine(dir, "case.zip", "logs", "sub", "b.csv"), Column(wb, "t", "p")[2]);
        Assert.Equal("case.zip/logs/**/*.csv (2 files)", wb.FindTable("t")!.Origin);
        Assert.Equal("a.csv:3", wb.PlaceName(wb.FindTable("t")!, 1));
        // (Only what the pattern names is unpacked.)
        Assert.Empty(Directory.GetFiles(MadeFiles.Root, "readme.txt", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_file_of_the_same_name_in_two_zips_is_named_by_its_zip()
    {
        var dir = TestDirs.New();
        Zip(Path.Combine(dir, "monday.zip"), ("app.csv", "n\n1\n"));
        Zip(Path.Combine(dir, "tuesday.zip"), ("app.csv", "n\n2\n"));
        var wb = new Workbook("table t from \"*.zip/app.csv\"\n", dir);
        Assert.Equal("", Errors(wb));
        var t = wb.FindTable("t")!;
        // In the order of the zips' names, each row by its zip.
        Assert.Equal(["monday.zip/app.csv:2", "tuesday.zip/app.csv:2"], Enumerable.Range(0, t.RowCount).Select(r => wb.PlaceName(t, r)));
        // A place said so names the row.
        var marked = new Workbook("table t from \"*.zip/app.csv\"\nmark at \"tuesday.zip/app.csv:2\"\n", dir);
        Assert.DoesNotContain(marked.Diagnostics, d => d.Severity != Severity.Info);
        Assert.Equal([("tuesday.zip/app.csv", 2)], marked.MarkedAtMargin().Select(m => (Path.GetFileName(Path.GetDirectoryName(Packed.Shown(m.File)))! + "/" + Path.GetFileName(m.File), m.Line)));
    }

    [Fact]
    public void A_gz_is_read_as_what_it_holds_beside_files_that_are_not_packed()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), "2026-12-01 10:00:00 INFO start\n");
        Gz(Path.Combine(dir, "app.1.log.gz"), "2026-11-30 09:00:00 WARN slow\n2026-11-30 09:00:05 INFO done\n");
        var book = "table t from \"app*.log*\"\n  pattern \"^(?<時刻>\\S+ \\S+) (?<重さ>\\S+) (?<内容>.*)$\"\n  col f = file()\n  col s = series()\n  col e = ext()\n";
        var wb = new Workbook(book, dir);
        Assert.Equal("", Errors(wb));
        Assert.Equal(3, wb.FindTable("t")!.RowCount);
        var files = Column(wb, "t", "f");
        Assert.Equal(2, files.Count(f => f == "app.1.log.gz"));
        // What it holds is a log of app, as the one written now is.
        Assert.All(Column(wb, "t", "s"), s => Assert.Equal("app", s));
        Assert.All(Column(wb, "t", "e"), e => Assert.Equal("log", e));
        var t = wb.FindTable("t")!;
        var places = Enumerable.Range(0, t.RowCount).Select(r => wb.PlaceName(t, r)).ToList();
        Assert.Contains("app.1.log.gz:2", places);
    }

    [Fact]
    public void A_path_into_a_zip_named_whole_is_read_and_a_zip_that_changes_is_read_again()
    {
        var dir = TestDirs.New();
        var zip = Path.Combine(dir, "case.zip");
        Zip(zip, ("data/a.csv", "n\n1\n2\n"));
        const string Book = "table t from \"case.zip/data/a.csv\"\n";
        var sources = new BookSources { Racy = TimeSpan.Zero };
        var first = new Workbook(Book, dir, sources);
        Assert.Equal("", Errors(first));
        Assert.Equal(2, first.FindTable("t")!.RowCount);
        Assert.Equal("case.zip/data/a.csv", first.FindTable("t")!.Origin);
        var inputs = BookInputs.Of(first);
        Assert.True(inputs.Unchanged());

        File.Delete(zip);
        Zip(zip, ("data/a.csv", "n\n1\n2\n3\n"));
        File.SetLastWriteTimeUtc(zip, DateTime.UtcNow.AddMinutes(1));
        Assert.False(inputs.Unchanged());
        Assert.Equal(3, new Workbook(Book, dir, sources, previous: first).FindTable("t")!.RowCount);
    }

    [Fact]
    public void Told_a_zip_that_changed_it_is_read_again_and_its_folder_is_watched()
    {
        var dir = TestDirs.New();
        var zip = Path.Combine(dir, "case.zip");
        Zip(zip, ("logs/a.csv", "n\n1\n"));
        const string Book = "table t from \"case.zip/logs/*.csv\"\n";
        var sources = new BookSources { Told = true, Racy = TimeSpan.Zero };
        var book = new Workbook(Book, dir, sources);
        Assert.Equal(1, book.FindTable("t")!.RowCount);
        // What is watched is the folder the zip is in: a change to the zip is told there.
        Assert.Equal([dir], book.ListedFolders);

        File.Delete(zip);
        Zip(zip, ("logs/a.csv", "n\n1\n2\n"), ("logs/b.csv", "n\n3\n"));
        File.SetLastWriteTimeUtc(zip, DateTime.UtcNow.AddMinutes(1));
        // Not told: what was found is kept.
        book = new Workbook(Book, dir, sources, previous: book);
        Assert.Equal(1, book.FindTable("t")!.RowCount);
        // Told of the zip: read again.
        sources.Changed([zip]);
        Assert.Equal(3, new Workbook(Book, dir, sources, previous: book).FindTable("t")!.RowCount);
    }

    [Fact]
    public void A_zip_that_cannot_be_read_is_said()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "case.zip"), "not a zip at all, only text that is long enough to look at");
        var wb = new Workbook("table t from \"case.zip/*.csv\"\n", dir);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR223" && d.Message.StartsWith("case.zip cannot be read as a zip"));
    }

    [Fact]
    public void An_entry_named_outside_the_zip_is_not_unpacked()
    {
        var dir = TestDirs.New();
        Zip(Path.Combine(dir, "evil.zip"), ("../../outside.csv", "n\n1\n"), ("ok.csv", "n\n2\n"));
        var wb = new Workbook("table t from \"evil.zip/**/*.csv\"\n", dir);
        Assert.Equal(1, wb.FindTable("t")!.RowCount);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(MadeFiles.Root)!, "outside.csv", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_file_read_out_of_a_zip_is_not_written_into()
    {
        var dir = TestDirs.New();
        var zip = Path.Combine(dir, "case.zip");
        Zip(zip, ("a.csv", "id,n\nr1,1\n"));
        var bytes = File.ReadAllBytes(zip);
        var (written, said) = RowEditor.Apply("table t from \"case.zip/a.csv\"\n  key id\n", dir, "t", [new RowOp("set", "r1", "n", "5")]);
        Assert.False(written);
        Assert.Contains("read out of an archive", said);
        Assert.Equal(bytes, File.ReadAllBytes(zip));
    }

    [Fact]
    public void Inspected_a_zip_is_a_folder_and_a_gz_the_file_it_holds_each_by_the_names_the_archive_gives()
    {
        var dir = TestDirs.New();
        var log = string.Concat(Enumerable.Range(0, 40).Select(i => $"2026-12-01 10:{i:00}:00 INFO step {i} done\n"));
        Zip(Path.Combine(dir, "case.zip"), ("logs/app.log", log), ("logs/other.log", log), ("data/runs.csv", "id,n\na,1\nb,2\n"));
        var folder = Inspector.Describe(Path.Combine(dir, "case.zip"));
        Assert.DoesNotContain("unpacked-", folder);
        Assert.Contains("case.zip", folder);
        // The book it starts reads the zip: as it is written there, its tables have their rows.
        var start = folder.IndexOf("folder \"", StringComparison.Ordinal);
        Assert.True(start >= 0, folder);
        Assert.Contains($"folder \"{Path.Combine(dir, "case.zip").Replace('\\', '/')}\"", folder);

        var one = Inspector.Describe(Path.Combine(dir, "case.zip", "data", "runs.csv"));
        Assert.StartsWith("runs.csv: 2 rows", one);
        Assert.Contains("from \"case.zip/data/runs.csv\"", one);

        Gz(Path.Combine(dir, "app.1.log.gz"), log);
        var gz = Inspector.Describe(Path.Combine(dir, "app.1.log.gz"));
        Assert.DoesNotContain("unpacked-", gz);
        Assert.Contains("app.1.log.gz", gz);
    }

    [Fact]
    public void A_folder_unpacked_is_swept_when_unused_for_a_month()
    {
        var dir = TestDirs.New();
        Zip(Path.Combine(dir, "case.zip"), ("a.csv", "n\n1\n"));
        var read = new Workbook("table t from \"case.zip/a.csv\"\n", dir).FindTable("t")!;
        Assert.Equal(1, read.RowCount);
        var folder = Path.GetDirectoryName(read.Files[0])!;
        Assert.StartsWith("unpacked-", Path.GetFileName(folder));
        File.SetLastAccessTimeUtc(folder + ".from", DateTime.UtcNow.AddDays(-40));
        MadeFiles.Sweep();
        Assert.False(Directory.Exists(folder));
        // Read again, it is unpacked again.
        MadeFiles.Forget();
        Assert.Equal(1, new Workbook("table t from \"case.zip/a.csv\"\n", dir).FindTable("t")!.RowCount);
    }
}
