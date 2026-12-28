using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 139th reading found (Soro-Lab r139, DESIGN.md §11.526): `all(updateChecks, any(noApplicable before this
/// within 1s same file))`, of a pair of runs with no `by`, was "unknown name 'file'" with the pair's three columns and
/// "`file()` says it of each row: a column of it, `col file = file()` under the table", of a table whose rows are of no
/// one file; what makes the column the pair's is `by file` under it. And `days(b - a) + 1` was "unknown function 'days'"
/// with every function listed, none of them the answer: a length over a day, `(b - a) / 1d`.
/// </summary>
public class OneHundredThirtyNinthTimeTests
{
    const string Log = """
        2026-12-01 10:00:00.000 a none
        2026-12-01 10:00:00.001 a failed
        2026-12-01 10:00:00.002 a failed
        2026-12-02 10:00:00.000 b none
        2026-12-02 10:00:00.001 b failed
        2026-12-04 10:00:00.000 b other

        """;

    static Workbook Book(string by)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), Log.Replace("\r\n", "\n"), new UTF8Encoding(false));
        string book = "table log from \"a.log\"\n  format \"{time:datetime} {kind} {message}\"\n  subset failed where message = \"failed\"\n  subset none where message = \"none\"\n\n"
            + "pair checks from failed\n" + by + "  run began to ended gap 10ms\n  col n = count()\n";
        return new Workbook(book.Replace("\r\n", "\n"), dir);
    }

    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} {d.Message}"));

    const string Asked = "all(checks, any(none before this within 1s same kind))";

    [Fact]
    public void A_column_of_the_rows_a_pair_is_made_of_is_the_pairs_by_its_by()
    {
        var wb = Book("");
        Assert.Equal("", Said(wb));
        string answer = wb.Query(Asked);
        Assert.Contains("unknown name 'kind'", answer);
        Assert.Contains("'kind' is a column of 'failed', the rows the pair 'checks' is made of", answer);
        Assert.Contains("the line `by kind` under the pair", answer);
        // (Not what is said of a table that reads files.)
        Assert.DoesNotContain("under the table", answer);
    }

    [Fact]
    public void And_with_the_line_it_names_the_question_is_answered()
    {
        var wb = Book("  by kind\n");
        Assert.Equal("", Said(wb));
        Assert.Equal("2", wb.Query("count(checks)").Split("=> ")[^1].Trim());
        Assert.DoesNotContain("unknown name", wb.Query(Asked));
    }

    [Fact]
    public void A_name_neither_has_is_said_as_before()
    {
        string answer = Book("").Query("all(checks, any(none before this within 1s same nothing))");
        Assert.DoesNotContain("under the pair", answer);
    }

    [Theory]
    [InlineData("days(max(log.time).date - min(log.time).date) + 1")]
    [InlineData("hours(max(log.time) - min(log.time))")]
    [InlineData("datediff(max(log.time), min(log.time))")]
    public void How_many_days_a_length_is_is_said_of_a_function_of_another_language(string asked)
    {
        var wb = Book("");
        string answer = wb.Query(asked);
        Assert.Contains("(b - a) / 1d", answer);
        Assert.DoesNotContain("(functions:", answer);
        // (And what it names is answered: three days from the first to the last, four with both ends.)
        Assert.Equal("4", wb.Query("int((max(log.time).date - min(log.time).date) / 1d) + 1").Split("=> ")[^1].Trim());
    }
}
