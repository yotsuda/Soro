using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 141st reading found (Soro-Lab r141, DESIGN.md §11.528): the subsets of a table of several sources written
/// before its columns, and `of execution = timeStamp` under `col time` four lines below the last of them, was "further
/// in than the subset 'heartbeatOk' stand the subsets of its rows: `of` is of the table", and with it "'all' has no
/// column 'time'": the line was read as under the last subset however many lines of the table stood between them. A line
/// is under the line above it that stands less far in.
/// </summary>
public class OneHundredFortyFirstTimeTests
{
    static string Folder()
    {
        string dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "ts,msg\n2026-12-01 10:00:00,x\n2026-12-01 10:00:02,y\n2026-12-01 10:00:04,x\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "b.csv"), "time,msg\n2026-12-01 10:00:01,x\n2026-12-01 10:00:03,z\n", new UTF8Encoding(false));
        return dir;
    }

    const string Sources = "table a from \"a.csv\"\n  col ts : datetime\n\ntable b from \"b.csv\"\n  col time : datetime\n\ntable all from a, b\n";
    const string Subsets = "  subset bad where msg = \"x\"\n    subset early where time < 2026-12-01 10:00:02\n    others late\n  subset good where msg != \"x\"\n";
    const string Columns = "  col time\n    of a = ts\n  col msg\n  sort time\n";

    static Workbook Book(string under) => new((Sources + under).Replace("\r\n", "\n"), Folder());

    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Where(d => d.Severity != Severity.Info).Select(d => $"{d.Code} {d.Message}"));

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Replace("\r\n", "\n").Split("=> ", 2)[^1].Split('\n')[0].Trim();

    [Fact]
    public void A_line_under_a_column_after_the_subsets_is_the_columns()
    {
        var before = Book(Subsets + Columns);
        var after = Book(Columns + Subsets);
        Assert.Equal("", Said(before));
        Assert.Equal("", Said(after));
        foreach (var asked in new[] { "count(bad)", "count(early)", "count(late)", "count(good)", "first(late).time", "last(all).time" })
            Assert.Equal((asked, Answer(after, asked)), (asked, Answer(before, asked)));
        Assert.Equal("3", Answer(before, "count(bad)"));
        Assert.Equal("2", Answer(before, "count(early)"));
    }

    [Fact]
    public void And_a_subset_after_such_a_column_is_beside_those_before_it()
    {
        // (`others` leaves what all of them keep, those above the column too.)
        var wb = Book("  subset bad where msg = \"x\"\n" + Columns + "  subset odd where msg = \"z\"\n  others rest\n");
        Assert.Equal("", Said(wb));
        Assert.Equal("1", Answer(wb, "count(rest)"));
    }

    [Theory]
    // Straight under the subset, as before.
    [InlineData("  col time\n    of a = ts\n  subset bad where msg = \"x\"\n    col twice = msg\n", "`col` is of the table, as far in as 'bad'")]
    [InlineData("  col time\n  subset bad where msg = \"x\"\n    of a = ts\n", "`of` is of the table, as far in as 'bad'")]
    // Beside a subset of a subset: under the outer one.
    [InlineData("  col time\n    of a = ts\n  subset bad where msg = \"x\"\n    subset early where time < 2026-12-01 10:00:02\n    col twice = msg\n", "`col` is of the table, as far in as 'bad'")]
    // Under a column that is itself under a subset.
    [InlineData("  subset bad where msg = \"x\"\n    col time\n      of a = ts\n", "`col` is of the table, as far in as 'bad'")]
    public void What_stands_under_a_subset_is_said_as_it_was(string under, string said) => Assert.Contains(said, Said(Book(under)));
}
