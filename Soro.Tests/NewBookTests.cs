using System.IO.Compression;
using System.Text;

namespace Soro.Tests;

/// <summary>
/// A book to start from written without an AI (`soro new`, New Book on a folder): the folder's draft, what it reads named
/// from where the book is, and a folder's workbooks, zips and gzipped logs said as Soro reads them (DESIGN.md §11.233).
/// </summary>
public class NewBookTests
{
    const string Log = "2027-03-14 09:58:02.114 [INFO] [t1] start\n2027-03-14 09:58:03.020 [WARN] [t2] slow\n2027-03-14 09:58:04.100 [ERROR] [t1] failed\n";
    const string Older = "2027-03-13 10:00:00.000 [INFO] [t1] start\n2027-03-13 10:00:01.000 [INFO] [t2] done\n";

    static string Errors(Workbook wb) => string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => $"{d.Code}: {d.Message}"));

    [Fact]
    public void A_folder_is_a_book_beside_it_that_names_it_from_there_and_reads_its_gzipped_logs_too()
    {
        var dir = TestDirs.New();
        var logs = Directory.CreateDirectory(Path.Combine(dir, "case", "logs")).FullName;
        File.WriteAllText(Path.Combine(logs, "app.log"), Log);
        using (var to = new GZipStream(File.Create(Path.Combine(logs, "app.log.1.gz")), CompressionLevel.Fastest)) to.Write(Encoding.UTF8.GetBytes(Older));
        File.WriteAllText(Path.Combine(logs, "db.csv"), "at,took\n2027-03-14 09:58:03.100,3.7s\n");
        var book = Path.Combine(dir, "case", "logs.soro");

        var (text, said) = Inspector.NewBook(logs, book);
        Assert.NotNull(text);
        Assert.StartsWith("book \"logs\"\n", text);
        // (Named from the book, not from the machine it was made on: the book goes on reading the folder beside it.)
        Assert.Contains("folder \"logs\"\n", text);
        Assert.DoesNotContain(dir.Replace('\\', '/'), text);
        Assert.Contains("table app from \"app.log*\"", text);
        // (Said to one at a command line: the commands of soro, not the tools of the MCP server.)
        Assert.Contains("soro query BOOK.soro", said);
        Assert.DoesNotContain("soro_proposeBook", said);

        File.WriteAllText(book, text);
        var wb = Workbook.Load(book);
        Assert.Equal("", Errors(wb));
        Assert.Equal(5, wb.FindTable("app")!.RowCount);
        Assert.Equal(6, wb.FindTable("all")!.RowCount);
    }

    [Fact]
    public void A_workbook_and_a_zip_in_the_folder_are_said_as_they_are_read_and_are_in_no_table()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log);
        using (var zip = ZipFile.Open(Path.Combine(dir, "more.zip"), ZipArchiveMode.Create))
        using (var to = zip.CreateEntry("other.log").Open()) to.Write(Encoding.UTF8.GetBytes(Older));
        // (A workbook is a zip of its parts: its name is what tells it, as Soro reads it.)
        using (var zip = ZipFile.Open(Path.Combine(dir, "report.xlsx"), ZipArchiveMode.Create))
        using (var to = zip.CreateEntry("[Content_Types].xml").Open()) to.Write(Encoding.UTF8.GetBytes("<Types/>"));

        string said = Inspector.Describe(dir);
        Assert.Contains("Workbooks of Excel, in no table below (1): report.xlsx", said);
        Assert.Contains("soro_inspectFile on report.xlsx says its sheets", said);
        Assert.Contains("Zip archives, in no table below (1): more.zip", said);
        Assert.DoesNotContain("no text", said);
        Assert.DoesNotContain("from \"more.zip", said);
        Assert.DoesNotContain("from \"report.xlsx", said.Split("```soro")[1]);
    }

    [Fact]
    public void One_file_is_a_book_of_the_table_that_reads_it()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "data"));
        File.WriteAllText(Path.Combine(dir, "data", "sales-2027.csv"), "day,amount\n2027-01-01,10\n2027-01-02,20\n");
        var book = Path.Combine(dir, "sales.soro");
        var (text, _) = Inspector.NewBook(Path.Combine(dir, "data", "sales-2027.csv"), book);
        Assert.NotNull(text);
        Assert.Contains("table sales from \"data/sales-2027.csv\"", text);
        File.WriteAllText(book, text);
        var wb = Workbook.Load(book);
        Assert.Equal("", Errors(wb));
        Assert.Equal(2, wb.FindTable("sales")!.RowCount);
    }

    [Fact]
    public void A_folder_with_nothing_a_table_reads_is_no_book()
    {
        var dir = TestDirs.New();
        File.WriteAllBytes(Path.Combine(dir, "blob.bin"), [0, 1, 2, 3, 0, 0]);
        var (text, said) = Inspector.NewBook(dir, Path.Combine(dir, "x.soro"));
        Assert.Null(text);
        Assert.Contains("blob.bin", said);
    }
}
