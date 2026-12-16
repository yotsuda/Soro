using System.Text;

namespace Soro.Tests;

/// <summary>
/// A name nothing is called by is said of the formula, whatever its rows hold (DESIGN.md §11.269): of a table of no
/// rows, where the other side of an `and` or an `or` decided on every row, in the branch of an `if` no row took. A
/// check held and a count was 0 for a name that was never read.
/// </summary>
public class NamesTests
{
    static Workbook Book(string text, params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, csv) in files) File.WriteAllText(Path.Combine(dir, name), csv, new UTF8Encoding(false));
        return new Workbook(text, dir);
    }

    const string Log = "時刻,level,本文\n2026-12-01 10:00:00,Info,start\n2026-12-01 10:00:05,Info,done\n";
    const string Tables = "table log from \"log.csv\"\n  col 時刻 : datetime\n\ntable errors from log\n  where level = \"Error\"\n\n";

    static string[] Errors(Workbook wb) => [.. wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => $"{d.Code} {d.Message}")];

    [Theory]
    // (A table of no rows.)
    [InlineData("count(errors where levle = \"Fatal\") = 0", "levle")]
    [InlineData("sum(errors.nosuch) = 0", "nosuch")]
    [InlineData("all(errors, 本文 has \"x\" and nosuch = 1)", "nosuch")]
    // (The other side decides on every row, written first or last.)
    [InlineData("count(log where level = \"Error\" and levle = \"Fatal\") = 0", "levle")]
    [InlineData("count(log where levle = \"Fatal\" and level = \"Error\") = 0", "levle")]
    [InlineData("count(log where level = \"Info\" or levle = \"Fatal\") = 2", "levle")]
    // (A branch no row takes; what an empty cell is taken for where none is empty.)
    [InlineData("count(log where if(level = \"Info\", true, nosuch = 1)) = 2", "nosuch")]
    [InlineData("count(log where (level ?? nosuch) = \"Info\") = 2", "nosuch")]
    // (What an aggregate inside reads, and what is read where the formula stands.)
    [InlineData("count(log where level = \"Error\" and count(errors where levle = this.level) > 0) = 0", "levle")]
    [InlineData("count(errors after nosuch) = 0", "nosuch")]
    [InlineData("count(errors where level = \"x\" by nosuch) = 0", "nosuch")]
    [InlineData("first(errors where levle = \"x\") = empty", "levle")]
    [InlineData("largest(errors where level = \"x\", nosuch) = empty", "nosuch")]
    // (A function there is none of, where no row comes to it.)
    [InlineData("count(log where if(level = \"Info\", true, nosuchfn(本文) = 1)) = 2", "nosuchfn")]
    [InlineData("count(errors where lenn(本文) > 3) = 0", "lenn")]
    public void A_check_that_reads_an_unknown_name_does_not_hold(string check, string name)
    {
        var wb = Book(Tables + $"check {check}\n", ("log.csv", Log));
        var result = Assert.Single(wb.Checks);
        Assert.False(result.Passed);
        Assert.Contains(Errors(wb), e => e[..5] is "SR201" or "SR213" or "SR216" && e.Contains($"'{name}'"));
    }

    [Theory]
    [InlineData("count(errors where level = \"Fatal\") = 0")]
    [InlineData("count(log where level = \"Error\" and 本文 has \"x\") = 0")]
    [InlineData("count(log where if(level = \"Info\", true, 本文 = \"x\")) = 2")]
    [InlineData("count(log after 境) = 2")]
    [InlineData("count(log where level = \"Info\" and count(errors where level = this.level) = 0) = 2")]
    public void A_check_that_reads_names_there_are_holds_as_ever(string check)
    {
        var wb = Book(Tables + "value 境 = 2026-12-01 09:00:00\n" + $"check {check}\n", ("log.csv", Log));
        Assert.Empty(Errors(wb));
        Assert.True(Assert.Single(wb.Checks).Passed);
    }

    [Fact]
    public void A_column_of_a_table_of_no_rows_says_the_name_it_reads_that_nothing_is_called_by()
    {
        var wb = Book(Tables.TrimEnd() + "\n  col 長い = lenght > 3\n  col 短い = len(本文) < 3\n", ("log.csv", Log));
        var said = Assert.Single(Errors(wb));
        Assert.StartsWith("SR201 unknown name 'lenght'", said);
        Assert.Equal(0, wb.FindTable("errors")!.RowCount);
    }

    [Fact]
    public void A_column_says_it_on_every_row_whichever_side_decides_there()
    {
        var wb = Book("table log from \"log.csv\"\n  col 重い = level = \"Info\" or levle = \"Error\"\n  col 枝 = if(level = \"Info\", 1, nosuch)\n", ("log.csv", Log));
        var log = wb.FindTable("log")!;
        foreach (var column in new[] { "重い", "枝" })
            for (int r = 0; r < log.RowCount; r++)
                Assert.Equal("#SR201", wb.Format(wb.GetCell(log, r, log.Find(column)!)).Trim());
        // (One finding for each column, of all its rows.)
        Assert.Equal(2, Errors(wb).Length);
        Assert.All(Errors(wb), e => Assert.Contains("[2 rows", e));
    }

    [Fact]
    public void A_value_a_question_and_a_fit_say_it_too()
    {
        var wb = Book(Tables + "value n = count(errors where levle = \"x\")\n\nfit 線 from errors\n  y len(本文)\n  x nosuch\n", ("log.csv", Log));
        Assert.Contains(Errors(wb), e => e.Contains("value 'n'") && e.Contains("'levle'"));
        Assert.Contains(Errors(wb), e => e.Contains("`x nosuch`"));
        Assert.IsType<ErrorValue>(wb.Evaluate("count(errors where levle = \"x\")"));
        Assert.IsType<NumberValue>(wb.Evaluate("count(errors where level = \"x\")"));
        Assert.Contains("unknown name 'levle'", wb.Query("errors where levle = \"x\""));
    }

    [Fact]
    public void A_name_that_comes_to_be_there_and_goes_again_is_followed()
    {
        // (What was looked up is noted, found or not: the check is made again when the column comes and when it goes,
        // with no row read for either.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), Log, new UTF8Encoding(false));
        string without = Tables + "check count(errors where 重さ = 1) = 0\n";
        string with = without.Replace("table log from \"log.csv\"\n", "table log from \"log.csv\"\n  col 重さ = 1\n");
        var first = new Workbook(without, dir);
        Assert.False(Assert.Single(first.Checks).Passed);
        var second = new Workbook(with, dir, previous: first);
        Assert.Empty(Errors(second));
        Assert.True(Assert.Single(second.Checks).Passed);
        var third = new Workbook(without, dir, previous: second);
        Assert.False(Assert.Single(third.Checks).Passed);
        Assert.Equal(Errors(first), Errors(third));
    }
}
