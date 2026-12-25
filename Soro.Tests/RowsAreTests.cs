namespace Soro.Tests;

/// <summary>
/// What a row of a table is, is one thing wherever it is asked: a table whose shape was changed (a pair with a `where`,
/// which is read as two tables) is told what the table it was is told. DESIGN.md §11.468.
/// </summary>
public class RowsAreTests
{
    const string Read = "table logs from \"*.log\"\n  format \"{time:datetime yyyy-MM-dd HH:mm:ss} {writer}: {message}\"\n  find message \"drv={drv}\"\n  col known = drv is not empty\n";
    const string Jobs = "\npair jobs from logs\n  by writer\n  start began = message has \"start\"\n  end ended = message has \"end\"\n  col took = ended - began\n";
    const string Kept = "  where took > 0s\n";

    static Workbook Book(string more)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"),
            "2026-12-01 10:00:00 X: start drv=a\n2026-12-01 10:00:01 Y: start\n2026-12-01 10:00:05 X: load drv=b\n2026-12-01 10:00:10 X: end\n2026-12-01 10:00:30 Y: end\n2026-12-01 10:01:00 Z: start drv=c\n2026-12-01 10:01:01 Z: end\n");
        return new Workbook(Read + more, dir);
    }

    static string Found(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} {d.Message}"));

    // A pair calculates a column by the name of one its source has (the row that begins has that one, `began.drv`). With
    // a `where` under the pair it was "already a column" (SR204): the rows kept took the source's from the pair with
    // every row, under which no column is written.
    [Fact]
    public void A_pair_with_a_where_has_a_column_of_its_own_by_a_name_of_its_source()
    {
        const string own = "  col drv = last(logs where known during this).drv\n";
        const string asked = "jobs show writer, drv, began.drv";
        var plain = Book(Jobs + own);
        var kept = Book(Jobs + own + Kept);
        Assert.Equal("", Found(plain));
        Assert.Equal("", Found(kept));
        Assert.Contains("b", plain.Query(asked));
        Assert.Equal(plain.Query(asked), kept.Query(asked));
    }

    // A condition of the pair's rows that names such a column is no copy of the same letters on the source's rows: it
    // was told as one (SR283, "say it by that name, `jobs where known`") of a pair with a `where`.
    [Fact]
    public void A_condition_on_a_column_of_its_own_is_no_copy_of_the_source_s_under_a_where_either()
    {
        const string own = "  col drv = last(logs where known during this).drv\n";
        const string claim = "\ncheck count(jobs where drv is not empty) >= 0\n";
        var plain = Found(Book(Jobs + own + claim));
        var kept = Found(Book(Jobs + own + Kept + claim));
        Assert.DoesNotContain("SR283", plain);
        Assert.Equal(plain, kept);
    }

    // A row of a pair of runs is a run, no row of its source: a condition on what it is `by` keeps runs, and the same
    // letters on the source keep rows. They were told as one condition written twice (SR283), with "`eps where NAME`
    // (its rows are of 'logs')" for a subset under the source, which is no name under a pair of runs. Of a pair of a
    // start and an end, whose row is the row that begins it, it is said as it was.
    [Fact]
    public void A_condition_of_runs_is_no_copy_of_the_same_on_the_rows_they_are_made_of()
    {
        const string runs = "\npair eps from logs\n  by writer\n  run began to ended gap 10s\n  col n = count()\n";
        static string Two(string pair) => $"\nvalue a = count({pair} where writer = \"X\")\n\ncheck a >= 0\n\nvalue b = count(logs where writer = \"X\")\n\ncheck b >= 0\n";
        var ofRuns = Book(runs + Two("eps"));
        Assert.Equal("", Found(ofRuns));
        Assert.Contains("=> 1", ofRuns.Query("a"));
        Assert.Contains("=> 3", ofRuns.Query("b"));
        Assert.Contains("`jobs where NAME` (its rows are of 'logs')", Found(Book(Jobs + Two("jobs"))));
        Assert.Equal("", Found(Book("  subset xs where writer = \"X\"\n" + Jobs + "\nvalue a = count(jobs where xs)\n")));
    }

    // Of a claim that is not so, how its rows are seen among the lines beside them is said of rows that are lines, not
    // of a pair's: it was said of a pair with a `where`.
    [Fact]
    public void A_claim_not_so_of_a_pair_says_the_same_with_a_where_under_it()
    {
        const string claim = "all(jobs, took < 5s)";
        var plain = Book(Jobs).Query(claim);
        Assert.Contains("not so of 2 rows", plain);
        Assert.DoesNotContain("beside it", plain);
        Assert.Equal(plain, Book(Jobs + Kept).Query(claim));
    }
}
