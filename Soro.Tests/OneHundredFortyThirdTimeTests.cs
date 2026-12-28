using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 143rd trial (Soro-Lab r143, DESIGN.md §11.530): a folder of Windows' setup held logs only an administrator
/// reads. soro_inspectFile named them ("Could not be opened (5)"), and the table of them the reader wrote to count them
/// by, `each file` under it, was refused with the words of an exception and no line: a file a table names was opened to
/// see whether it is a database. A table of the files themselves opens none; a table that reads a file it may not open
/// says so at its line, with what to do, and reads the rest; and a folder's answer says how such files are counted.
/// </summary>
public class OneHundredFortyThirdTimeTests
{
    static string Line(int i) => $"2026-09-11 09:{i:00}:00 INFO line {i}\n";

    static string Logs()
    {
        var dir = TestDirs.New();
        foreach (var name in new[] { "a.log", "b.log", "c.log" })
            File.WriteAllText(Path.Combine(dir, name), string.Concat(Enumerable.Range(0, 5).Select(Line)), new UTF8Encoding(false));
        return dir;
    }

    // As a file another program holds for itself: none else opens it. (What a file only an administrator reads does to
    // one who is none, on every system the tests run on.)
    static FileStream Closed(string dir, string name) => new(Path.Combine(dir, name), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    [Fact]
    public void Files_that_cannot_be_opened_are_rows_of_a_table_of_the_files_themselves()
    {
        var dir = Logs();
        using var held = Closed(dir, "b.log");
        // Named whole, as the reader wrote it, and found by a pattern.
        var wb = new Workbook("table unopened from \"b.log\"\n  each file\n\ntable every from \"*.log\"\n  each file\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 1", wb.Query("count(unopened)"));
        Assert.Contains("=> 3", wb.Query("count(every)"));
        Assert.Contains($"=> {new FileInfo(Path.Combine(dir, "b.log")).Length}", wb.Query("sum(unopened.size)"));
    }

    [Fact]
    public void A_table_says_which_of_its_files_could_not_be_opened_and_reads_the_rest()
    {
        var dir = Logs();
        const string format = "  format \"{time:datetime} {level} {message}\"\n";
        using (Closed(dir, "b.log"))
        {
            // (The file after it by name is read: the listing of the folder ended at the one that could not be opened.)
            var wb = new Workbook("table logs from \"*.log\"\n" + format, dir);
            var told = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
            Assert.Equal(("SR223", 1), (told.Code, told.Line));
            Assert.Equal("b.log could not be opened (in use, or not to be opened): none of its rows are in 'logs'. To go on without it, `except \"b.log\"` after the files of `from`, "
                + "and say in the page that it was not read; how many such files there are, a table of them with `each file` under it says, which opens none", told.Message);
            Assert.Contains("=> 10", wb.Query("count(logs)"));
            // What it says to write, as written.
            var without = new Workbook("table logs from \"*.log\" except \"b.log\"\n" + format + "\ntable unopened from \"b.log\"\n  each file\n", dir);
            Assert.DoesNotContain(without.Diagnostics, d => d.Severity == Severity.Error);
            Assert.Contains("=> 10", without.Query("count(logs)"));
            // Named alone: said the same, of a table of no rows.
            var alone = new Workbook("table logs from \"b.log\"\n" + format, dir);
            var one = Assert.Single(alone.Diagnostics, d => d.Severity == Severity.Error);
            Assert.Contains("b.log could not be opened (in use, or not to be opened): none of its rows are in 'logs'. To go on without it, leave it out of `from`", one.Message);
            // And it is tried again when the book is asked for: nothing is written to a file that comes to be opened.
            Assert.False(BookInputs.Of(wb).Unchanged());
        }
        // Once it can be opened, all of it is there.
        var after = new Workbook("table logs from \"*.log\"\n" + format, dir);
        Assert.DoesNotContain(after.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 15", after.Query("count(logs)"));
    }

    [Fact]
    public void A_folder_says_how_the_files_that_could_not_be_opened_are_counted()
    {
        var dir = Logs();
        using var held = Closed(dir, "b.log");
        string said = Inspector.Describe(dir).Replace("\r\n", "\n");
        string line = Assert.Single(said.Split('\n'), l => l.StartsWith("Could not be opened (1): b.log (", StringComparison.Ordinal));
        Assert.Contains("How many they are is said in a page by a table of the files themselves, which opens none: `table unopened from \"b.log\"` with `each file` under it (its columns file, size, modified): {{ count(unopened) }}.", line);
    }
}
