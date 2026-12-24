namespace Soro.Tests;

/// <summary>
/// A row of a pair of runs is the rows of its run (DESIGN.md §11.435): an aggregate that names no table goes over them,
/// as under a pivot over the rows behind its row, and the row has what it is `by` and what the pair calculates, not the
/// columns of the row it began with.
/// </summary>
public class RunRowsTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    const string Read = """
        table logs from "*.log"
          format "{time:datetime} [{level:level}] {writer}: {message}"
          col file = file()
          subset failed where level >= "Error"
          subset ok where message = "done"

        """;

    const string Runs = "pair runs from failed\n  run began to ended gap 10min\n";

    // One outage that two files write of, two seconds apart, of which one says that it was over; and one a day later
    // that one of them writes of.
    static string Outages()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-01-01 10:00:00 [ERROR] Up: failed\n2026-01-01 10:01:00 [ERROR] Up: failed again\n2026-01-01 10:01:30 [INFO] Up: done\n2026-01-02 10:00:00 [ERROR] Up: failed\n2026-01-02 10:00:01 [INFO] Up: done\n");
        File.WriteAllText(Path.Combine(dir, "b.log"), "2026-01-01 10:00:02 [ERROR] In: failed\n2026-01-01 10:01:02 [FATAL] In: failed\n");
        return dir;
    }

    // The cells of the rows an answer lists, without where each row is written, which an answer adds last.
    static string Cells(string answer) => string.Join(" | ", Lf(answer).Split('\n').Skip(2).Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith('('))
        .Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s{2,}", ",")).Select(l => System.Text.RegularExpressions.Regex.Replace(l, @",?[ab]\.log:\d+$", "")));

    [Fact]
    public void An_aggregate_that_names_no_table_goes_over_the_rows_of_the_run()
    {
        var wb = new Workbook(Lf(Read) + Runs + "  col n = count()\n  col files = countDistinct(file)\n  col fatal = count(where level = \"Fatal\")\n  col worst = max(level)\n  col last = last(message)\n", Outages());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("4,2,1,Fatal,failed | 1,1,0,Error,failed", Cells(wb.Query("runs show n, files, fatal, worst, last")));
        // As the groups of a question of the same runs say it, and as the time of the run says it.
        Assert.StartsWith("1,4,2 | 2,1,1", Cells(wb.Query("failed show count(), countDistinct(file) by r = runs(time gap 10min)")));
        Assert.Equal("4 | 1", Cells(wb.Query("runs show m = count(failed during this)")));
        // In a question, in a condition, and where a claim goes over its rows.
        Assert.Equal("Up,4 | Up,1", Cells(wb.Query("runs show began.writer, m = count()")));
        Assert.Contains("=> 1", wb.Query("count(runs where count() > 1)"));
        Assert.Contains("=> false", wb.Query("all(runs, countDistinct(file) = 1)"));
        // A table named is the table, the pair too; what goes along the rows goes along the pair's.
        Assert.Contains("=> 2", wb.Query("count(runs)"));
        Assert.Equal("5 | 5", Cells(wb.Query("runs show m = count(failed)")));
        Assert.Equal("| 4", Cells(wb.Query("runs show before = prev(n)")).Trim());
        // A subset of the pair is rows of it: each its run.
        var some = new Workbook(Lf(Read) + Runs + "  col n = count()\n  subset long where n > 1\n", Outages());
        Assert.DoesNotContain(some.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 1", some.Query("count(long)"));
        Assert.Contains("=> true", some.Query("all(long, count() = 4 and countDistinct(file) = 2)"));
    }

    [Fact]
    public void Of_each_of_what_the_pair_is_by()
    {
        var wb = new Workbook(Lf(Read) + Runs.Replace("  run", "  by file\n  run") + "  col n = count()\n  col recovered = any(ok after this within 1min same file)\n", Outages());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // The rows of its own file alone, where another file's stand between them in time.
        Assert.Equal("a.log,2,true | b.log,2,false | a.log,1,true", Cells(wb.Query("runs show file, n, recovered")));
    }

    [Fact]
    public void The_row_has_what_a_group_has_and_the_row_it_began_with_is_named()
    {
        var wb = new Workbook(Lf(Read) + Runs, Outages());
        // The row that begins it, and the one that ends it, by their names.
        Assert.Equal("Up,In,a.log:1,b.log:2 | Up,Up,a.log:4,a.log:4", Cells(wb.Query("runs show a = began.writer, b = ended.writer, c = began.at, d = ended.at")));
        // No column of one of its rows by a name alone: said as any name nothing there is called by.
        Assert.Contains("'runs' has no column 'writer' (columns: began, ended)", wb.Query("runs show writer"));
        Assert.Contains("unknown name 'writer' (columns of 'runs': began, ended;", wb.Query("runs where writer = \"Up\""));
        Assert.Contains("unknown name 'file'", wb.Query("runs show r = any(ok after this same file)"));
        Assert.Contains("began, ended", string.Join(", ", wb.FindTable("runs")!.Columns.Select(c => c.Name)));
        Assert.DoesNotContain(wb.FindTable("runs")!.Columns, c => c.Name is "message" or "writer" or "file" or "level");
    }
}
