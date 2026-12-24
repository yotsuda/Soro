using System.IO.Compression;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// The 119th trial (DESIGN.md §11.417): a row for each of the files themselves (`each file`), several files each in quotes of
/// its own, a cell explained by what its row is, the two ends of a pair's row, and what `in` a table is written with.
/// </summary>
public class HundredNineteenthTimeTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    static string Folder()
    {
        var dir = TestDirs.New();
        File.WriteAllBytes(Path.Combine(dir, "a.bin"), [1, 2, 0, 0, 5]);
        File.WriteAllBytes(Path.Combine(dir, "b,c.bin"), new byte[60]);
        File.WriteAllText(Path.Combine(dir, "d.dat"), "");
        return dir;
    }

    [Fact]
    public void Each_file_is_a_row_of_what_the_folder_says_of_it()
    {
        var wb = new Workbook(Lf("""
            page findings
              読めないのは {{ count(未読) }} 個、{{ sum(未読.size) }} バイト。

            table 未読 from "*.bin", "*.dat"
              each file
              col 種 = ext()
              mark where size > 10
            table 無? from "*.none"
              each file
            check count(無) = 0
            """), Folder());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("読めないのは 3 個、65 バイト。", wb.Embed(wb.Decl.Pages[0].Texts[0].Text));
        Assert.Contains("b,c.bin:1", wb.Query("未読 show at, file, 種 where size > 10"));
        // The row whole, and the evidence of it, are its cells: what the file holds is not read as text.
        var whole = wb.Query("未読 at \"a.bin:1\"");
        Assert.Contains("size: 5", whole);
        Assert.DoesNotContain('\u0001', whole);
        Assert.Equal("無: 0 of 0 rows", wb.Query("無 show size").Trim());
    }

    // Where the files are is what such a table is looked at for: said with it, in an answer and over its grid (DESIGN.md §11.424).
    [Fact]
    public void A_table_of_files_says_the_folder_they_are_in()
    {
        var dir = Folder();
        Directory.CreateDirectory(Path.Combine(dir, "old", "deep"));
        File.WriteAllText(Path.Combine(dir, "old", "e.dat"), "x");
        File.WriteAllText(Path.Combine(dir, "old", "deep", "f.dat"), "x");
        File.WriteAllText(Path.Combine(dir, "rows.csv"), "n\n1\n");
        var wb = new Workbook(Lf("""
            table 未読 from "*.bin"
              each file
            table 古い from "old/**/*.dat"
              each file
            table 無? from "*.none"
              each file
            table 数 from "rows.csv"
            table 大 from 未読
              where size > 10
            """), dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var report = TextReport.Render(wb);
        Assert.Contains($"table 未読: 2 rows from *.bin (2 files), a row a file (nothing of what it holds is read), in {dir}", report);
        Assert.Contains($"a row a file (nothing of what it holds is read), in 2 folders under {Path.Combine(dir, "old")}", report);
        Assert.Contains("table 無: 0 rows from *.none (no file), a row a file (nothing of what it holds is read)\n", Lf(report));
        Assert.DoesNotContain("table 数: 1 rows from rows.csv,", report);

        var tables = BookModel.Build(wb).Tables.ToDictionary(t => t.Name);
        Assert.Equal((true, dir, 1), (tables["未読"].EachFile, tables["未読"].Folder, tables["未読"].Folders));
        Assert.Equal((true, Path.Combine(dir, "old"), 2), (tables["古い"].EachFile, tables["古い"].Folder, tables["古い"].Folders));
        Assert.Equal((true, null, 0), (tables["無"].EachFile, tables["無"].Folder, tables["無"].Folders));
        // Any table that reads files has the folder (for the line over it, when the mouse is there); one made from another, none of its own.
        Assert.Equal((false, dir), (tables["数"].EachFile, tables["数"].Folder));
        Assert.Null(tables["大"].Folder);

        // Within an archive, the archive in the path; on two drives, none they share.
        Assert.Null(FilesEach.Folder([]));
        if (OperatingSystem.IsWindows())
        {
            Assert.Null(FilesEach.Folder([@"C:\a\x.bin", @"D:\a\y.bin"]));
            Assert.Equal((@"C:\", 2), FilesEach.Folder([@"C:\a\x.bin", @"C:\b\y.bin"]));
        }
    }

    // For the preview's test page (editors/vscode/test/book-harness.html?book=data/files-book.json), when SORO_CHART_OUT names a folder.
    [Fact]
    public void The_book_for_the_preview()
    {
        if (Environment.GetEnvironmentVariable("SORO_CHART_OUT") is not { Length: > 0 } to) return;
        var dir = Folder();
        Directory.CreateDirectory(Path.Combine(dir, "old"));
        File.WriteAllText(Path.Combine(dir, "old", "e.dat"), "x");
        var wb = new Workbook("table 未読 from \"*.bin\"\n  each file\ntable 古い from \"**/*.dat\"\n  each file\n", dir);
        var json = System.Text.Json.JsonSerializer.Serialize(BookModel.Build(wb), new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
        File.WriteAllText(Path.Combine(to, "files-book.json"), json);
    }

    [Fact]
    public void A_file_that_would_be_unpacked_is_one_file()
    {
        var dir = TestDirs.New();
        using (var gz = new GZipStream(File.Create(Path.Combine(dir, "a.log.gz")), CompressionLevel.Fastest)) gz.Write("x\ny\n"u8);
        using (var zip = ZipFile.Open(Path.Combine(dir, "case.zip"), ZipArchiveMode.Create))
            foreach (var name in new[] { "in/a.bin", "in/b.log.gz" })
                using (var one = zip.CreateEntry(name).Open()) one.Write([1, 2, 3]);
        var wb = new Workbook("table t from \"*.gz\"\n  each file\ntable z from \"case.zip/in/*\"\n  each file\ntable one from \"a.log.gz\"\n  each file\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.EndsWith("\"a.log.gz\"", wb.Query("only(t.file)").TrimEnd());
        Assert.EndsWith("\"a.log.gz\"", wb.Query("only(one.file)").TrimEnd());
        var inside = wb.Query("z show file, size");
        Assert.Contains("a.bin", inside);
        Assert.Contains("b.log.gz", inside);
    }

    [Theory]
    [InlineData("  format \"{time:datetime} {message}\"\n", "`format` or `pattern`")]
    [InlineData("  widths 3, 4\n", "`widths`")]
    [InlineData("  names a, b\n", "`names`")]
    public void Each_file_reads_nothing_of_them(string line, string said) =>
        Assert.Contains(new Workbook("table t from \"*.bin\"\n  each file\n" + line, Folder()).Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains(said));

    [Fact]
    public void An_array_called_file_is_in_quotes()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "r.jsonl"), "{\"id\":1,\"file\":[{\"n\":1},{\"n\":2}]}\n{\"id\":2,\"file\":[{\"n\":3}]}\n");
        Assert.Contains("=> 3", new Workbook("table t from \"r.jsonl\"\n  each \"file\"\n", dir).Query("count(t)"));
        Assert.Contains("=> 1", new Workbook("table t from \"r.jsonl\"\n  each file\n", dir).Query("count(t)"));
    }

    [Fact]
    public void Several_files_are_each_in_quotes_of_its_own()
    {
        var dir = TestDirs.New();
        foreach (var name in new[] { "a b.csv", "c.csv" }) File.WriteAllText(Path.Combine(dir, name), "x\n1\n");
        Assert.Contains("=> 2", new Workbook("table t from \"a b.csv\", \"c.csv\"\n", dir).Query("count(t)"));
        Assert.Contains("a file in quotes", Assert.Single(new Workbook("table t from \"a b.csv\", c.csv\n", dir).Diagnostics).Message);
        Assert.Contains("from \"a b.csv\", \"c.csv\"", Assert.Single(new Workbook("table t from \"a b.csv, c.csv\"\n", dir).Diagnostics).Message);
    }

    [Fact]
    public void A_file_that_comes_or_grows_is_read_again()
    {
        var dir = Folder();
        var path = Path.Combine(dir, "b.soro");
        const string text = "table 未読 from \"*.bin\"\n  each file\n";
        File.WriteAllText(path, text);
        string Asked() { var wb = BookCache.Get(path).Book; lock (wb) return wb.Query("sum(未読.size)"); }
        Assert.Contains("=> 65", Asked());
        File.WriteAllBytes(Path.Combine(dir, "e.bin"), new byte[7]);
        Assert.Contains("=> 72", Asked());
        File.WriteAllBytes(Path.Combine(dir, "e.bin"), new byte[9]);
        Assert.Contains("=> 74", Asked());
        File.Delete(Path.Combine(dir, "e.bin"));
        Assert.Contains("=> 65", Asked());
        var now = BookCache.Get(path).Book;
        var change = GridEditor.Set(now, path, text, now.FindTable("未読")!, 0, "size", "4");
        Assert.Contains("lists and does not write", change.Message);
    }

    [Fact]
    public void The_line_put_in_and_taken_out_is_the_book_opened_anew()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "r.jsonl"), "{\"id\":1,\"file\":[{\"n\":1},{\"n\":2}]}\n{\"id\":2,\"file\":[{\"n\":3}]}\n");
        var wb = new Workbook("table t from \"*.jsonl\"\ncheck count(t) > 0\n", dir);
        foreach (var each in new[] { "  each file\n", "  each \"file\"\n", "", "  each file\n" })
        {
            string text = $"table t from \"*.jsonl\"\n{each}check count(t) > 0\n";
            wb = wb.With(text, new Dictionary<string, string>());
            Assert.Equal(Equivalence.Seen(new Workbook(text, dir)), Equivalence.Seen(wb));
        }
    }

    const string Log = """
        table logs from "*.log"
          format "{time:datetime} {level} {id} {message}"
          subset 失敗 where level = "Error"
          subset 成功 where message has "ok"
        pair 回 from 失敗
          run began to ended gap 10min
          col 回復 = first(成功 after this).message
        mark 印 = last(失敗)

        """;

    static Workbook Logs()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-01-01 10:01:00 Error w1 fail\n2026-01-01 10:02:00 Info w1 ok between\n2026-01-01 10:03:00 Error w1 fail\n2026-01-01 10:04:00 Info w2 ok late\n");
        return new(Lf(Log), dir);
    }

    // `after this` was taken for after the first of its rows: the row was named by that one alone.
    [Fact]
    public void The_row_of_a_pair_is_explained_from_its_start_to_its_end()
    {
        var said = Logs().Explain("first(回).回復");
        Assert.Contains("this = a.log:1 to a.log:3 (`before this` is before the first of them, `after this` after the last", said);
        Assert.Contains("=> \"ok late\"", said);
    }

    [Theory]
    [InlineData("印.message", "of 'logs', row 3")]
    [InlineData("first(回).無", "has no column '無'")]
    [InlineData("first(回 where 回復 = \"x\").回復", "no row is `first(回 where 回復 = \"x\")`")]
    public void A_cell_is_named_by_what_its_row_is(string cell, string said) => Assert.Contains(said, Logs().Explain(cell));

    [Theory]
    [InlineData("logs where id in 失敗.id", "any(失敗 same id)")]
    [InlineData("logs where id not in 失敗.id", "none(失敗 same id)")]
    [InlineData("logs where id in 失敗", "any(失敗 same id)")]
    [InlineData("logs where id in (失敗.id)", "any(失敗 same id)")]
    [InlineData("logs where id in 回.番", "any(回 where 番 = this.id)")]
    [InlineData("logs where same id as 失敗", "where any(失敗 same id)")]
    [InlineData("回 show m = max(失敗 during this by id, count())", "`rows episode = first(episodes at this.time).began.at, file`")]
    public void One_who_asks_so_is_told_how_it_is_written(string question, string told) => Assert.Contains(told, Logs().Query(question));

    [Fact]
    public void What_is_told_is_so()
    {
        Assert.Contains("logs: 3 of 4 rows", Logs().Query("logs where any(失敗 same id)"));
        Assert.Contains("logs: 1 of 4 rows", Logs().Query("logs where not any(失敗 same id)"));
    }
}
