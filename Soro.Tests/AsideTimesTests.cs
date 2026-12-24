using System.Text;

namespace Soro.Tests;

/// <summary>
/// A large file, read in outline, leaves aside as text the columns the book does not name (DESIGN.md 10.8). What the
/// books it uses name is named (`use "reading.soro"`), and a unit that asked for a table's column of times is made again
/// when what that column is chosen by changes: a column named in the next version, or by a question. Random edits,
/// number 697; DESIGN.md §11.367.
/// </summary>
public class AsideTimesTests
{
    // (A file is read in outline over so many bytes: of these, every file.)
    static BookSources Outline() => new(null) { OutlineOver = 200 };

    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => d.ToString()));

    [Fact]
    public void The_columns_a_used_book_names_are_named()
    {
        var dir = TestDirs.New();
        var log = new StringBuilder();
        for (int i = 0; i < 12; i++) log.Append($"2027-04-12 14:20:{i:00}.500 [INFO] [t{i % 3}] req=c{i / 2} {(i % 2 == 0 ? "start" : "end")}\n");
        File.WriteAllText(Path.Combine(dir, "app.log"), log.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "reading.soro"), "table app from \"app.log\"\n  format \"{time:datetime} [{level}] [{thread}] {message}\"\n", new UTF8Encoding(false));
        // (The case's book names no column of the log: `time` was left aside as text, and the row was no time.)
        var wb = new Workbook("use \"reading.soro\"\n\nvalue n = count(app after first(app))\n", dir, Outline());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var app = wb.FindTable("app")!;
        Assert.Equal(TypeKind.DateTime, app.Find("time")!.Type.Kind);
        Assert.Contains("=> 11", wb.Query("n"));
    }

    static string Big()
    {
        var dir = TestDirs.New();
        var lines = new StringBuilder("ts,msg\n");
        for (int i = 0; i < 20; i++) lines.Append($"2027-01-01 10:{i:00}:00,{(i % 2 == 0 ? "start" : "end")}\n");
        File.WriteAllText(Path.Combine(dir, "big.csv"), lines.ToString());
        return dir;
    }

    // (`ts` is not named: left aside, the table has no column of times, and `around last(app)` cannot be told.)
    const string Book = "table app from \"big.csv\"\n\ntable t_1 from app\n  where msg = \"start\" around last(app) within 10min\n\nvalue n = count(t_1)\n";

    [Theory]
    [InlineData("// ts\n")]
    [InlineData("value x = count(app where ts is not empty)\n")]
    public void A_column_of_times_named_in_the_next_version_is_one_there(string more)
    {
        var dir = Big();
        var shared = Outline();
        var one = new Workbook(Book, dir, shared);
        Assert.Contains(one.Diagnostics, d => d.Code == "SR233");
        var two = new Workbook(Book + more, dir, shared, default, one);
        var anew = new Workbook(Book + more, dir, Outline());
        Assert.Contains("=> 5", anew.Query("n"));
        Assert.Equal(Said(anew) + anew.Query("n"), Said(two) + two.Query("n"));
    }

    [Fact]
    public void A_column_of_times_a_question_names_is_one_for_it()
    {
        var wb = new Workbook(Book, Big(), Outline());
        Assert.Contains("=> 25", wb.Query("count(t_1) + count(app where ts is not empty)"));
    }
}
