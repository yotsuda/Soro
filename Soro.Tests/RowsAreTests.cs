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

    // What is made from a pair (a table of some of its rows with a column of its own, a subset, a pivot) and what is
    // asked of those (their columns, keys and rows; the rows of the log during one and after one; the row that began
    // it; an overview) is the same with a `where` under the pair that keeps every row: of a pair of a start and an end,
    // of runs, of silences.
    [Theory]
    [InlineData("  start began = message has \"start\"\n  end ended = message has \"end\"\n")]
    [InlineData("  run began to ended gap 10s\n")]
    [InlineData("  time time\n  gap began to ended over 5s\n")]
    public void What_is_made_from_a_pair_is_the_same_with_a_where_under_the_pair(string ends)
    {
        string pair = "\npair jobs from logs\n  by writer\n" + ends + "  col took = ended - began\n";
        const string keeps = "  where took >= 0s\n";
        const string made = "\ntable slow from jobs\n  where took > 5s\n  col twice = took * 2\n\npivot per from jobs\n  rows writer\n  col n = count()\n  col longest = max(took)\n";
        const string under = "  subset long where took > 5s\n";
        static string Told(Workbook wb) => System.Text.RegularExpressions.Regex.Replace(Found(wb), @"line \d+", "line N") + "\n"
            + string.Join("\n", new[] { "jobs", "slow", "per", "long" }.Select(n => wb.FindTable(n) is { } t ? $"{n}: {string.Join(", ", t.Shown.Select(c => c.Name))} | keys {string.Join(", ", t.Keys.Select(k => k.Name))} | {t.RowCount}" : $"{n}: none"))
            + "\n" + string.Join("\n", new[] { "slow", "per", "long show writer, took", "count(logs where during first(slow))", "count(logs where after first(long))", "jobs where took > 5s show writer, began.message, took", "first(slow).began.message", "slow overview" }.Select(q => wb.Query(q)));
        var plain = Told(Book(pair + under + made));
        Assert.Contains("slow: writer, began, ended, took, twice", plain);
        Assert.Equal(plain, Told(Book(pair + keeps + under + made)));
    }

    // What is said of a formula and of a condition written out again (SR294, SR283), and of a count by the time alone
    // (SR318), is said the same of a pair with a `where`: of the pair's column that is that formula, of a subset of the
    // pair, by the pair's name.
    [Fact]
    public void What_is_written_again_of_a_pair_s_rows_is_told_the_same_with_a_where_under_it()
    {
        const string col = "  col busy = count(logs where during this)\n";
        const string again = "  subset long where took > 5s\n\ncheck all(jobs, count(logs where during this) >= 0)\n\ncheck all(long, count(logs where during this) >= 1)\n\nvalue most = max(jobs.busy)\n"
            + "\ncheck count(jobs where count(logs where after this) > 100) = 0\n\ncheck count(long where count(logs where after this) > 100) = 0\n";
        static string Told(Workbook wb) => System.Text.RegularExpressions.Regex.Replace(Found(wb), @"lines? [\d, ]+\d", "line N");
        var plain = Told(Book(Jobs + col + again));
        Assert.Contains("SR294 `count(logs where during this)` is written out (line N), and 'jobs' has a column that is that very formula, 'busy'", plain);
        Assert.Contains("`long where NAME` (its rows are of 'jobs')", plain);
        Assert.Contains("SR318", plain);
        Assert.Equal(plain, Told(Book(Jobs + col + Kept + again)));
    }

    // `same K` asked by a row of a pair whose two ends are of different K is told (SR326): where a column or a check
    // of the pair, or of a subset of it, writes it, and where a question asks it. Of a pair with a `where` nothing was
    // said: the pair was looked for by its flag among the tables written, and such a pair is two tables, neither of
    // them that. And what is written again of the rows of a pair of runs is told the same with a `where` under it.
    [Fact]
    public void Same_of_one_end_is_told_of_a_pair_with_a_where()
    {
        const string loose = "\npair jobs from logs\n  start began = message has \"start\"\n  end ended = message has \"end\"\n  col took = ended - began\n";
        const string same = "  col later = count(logs after this same writer)\n  subset long where took > 5s\n\ncheck count(long where count(logs after this same writer) > 100) = 0\n";
        const string asked = "jobs where count(logs after this same writer) > 0";
        var plain = Book(loose + same);
        var kept = Book(loose + Kept + same);
        Assert.Equal(2, plain.Diagnostics.Count(d => d.Code == "SR326"));
        Assert.Equal(2, kept.Diagnostics.Count(d => d.Code == "SR326"));
        Assert.Contains("a row of 'jobs', and a row of a pair has the writer of the row that begins it: on 1 of its 2 rows", Found(kept));
        Assert.Contains("(SR326: ", plain.Query(asked));
        Assert.Contains("(SR326: ", kept.Query(asked));
        Assert.DoesNotContain("_whole", Found(kept) + kept.Query(asked));

        const string runs = "\npair jobs from logs\n  by writer\n  run began to ended gap 10s\n  col took = ended - began\n  col busy = count(logs where during this)\n";
        const string again = "  subset long where took > 5s\n\ncheck all(jobs, count(logs where during this) >= 0)\n\ncheck all(long, count(logs where during this) >= 1)\n"
            + "\ncheck count(jobs where count(logs where after this) > 100) = 0\n\ncheck count(long where count(logs where after this) > 100) = 0\n";
        static string Told(Workbook wb) => System.Text.RegularExpressions.Regex.Replace(Found(wb), @"lines? [\d, ]+\d", "line N") + "\n" + wb.Query("jobs");
        var ofRuns = Told(Book(runs + again));
        Assert.Contains("SR294", ofRuns);
        Assert.Equal(ofRuns, Told(Book(runs + "  where took >= 0s\n" + again)));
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
        // (Nor of a table made from a pair, whose rows are the pair's; of the lines of the log it is said.)
        var made = Book(Jobs + "\ntable slow from jobs\n  where took > 0s\n");
        Assert.Contains("not so of 2 rows", made.Query("all(slow, took < 5s)"));
        Assert.DoesNotContain("beside it", made.Query("all(slow, took < 5s)"));
        Assert.Contains("each with those beside it as `logs around (…) within 3 rows`", made.Query("all(logs, message has \"start\")"));
    }
}
