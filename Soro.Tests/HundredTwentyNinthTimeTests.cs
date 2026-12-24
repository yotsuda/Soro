namespace Soro.Tests;

/// <summary>
/// The 129th trial (DESIGN.md §11.434): `same K` asked by a row of a pair that is of more than one K is told (SR326);
/// the overview's rows that name no id say what is so in the sentence that begins them (HundredTwentyEighthTimeTests).
/// </summary>
public class HundredTwentyNinthTimeTests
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
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-01-01 10:00:00 [ERROR] Up: failed\n2026-01-01 10:01:00 [ERROR] Up: failed\n2026-01-01 10:01:30 [INFO] Up: done\n2026-01-02 10:00:00 [ERROR] Up: failed\n2026-01-02 10:00:01 [INFO] Up: done\n");
        File.WriteAllText(Path.Combine(dir, "b.log"), "2026-01-01 10:00:02 [ERROR] In: failed\n2026-01-01 10:01:02 [ERROR] In: failed\n");
        return dir;
    }

    [Fact]
    public void The_same_K_of_a_run_of_rows_of_two_K_is_told()
    {
        var wb = new Workbook(Lf(Read) + Runs + "  col recovered = first(ok after this within 2min same file)\n", Outages());
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR326");
        Assert.Equal(Severity.Warning, told.Severity);
        Assert.StartsWith("`same file` in `first(ok after this within 2min same file)` is of the row that asks, a row of 'runs', and a row of a pair has the file of the row that begins it: "
            + "on 1 of its 2 rows the rows of 'failed' it is made of hold more than one file (the first, the row at a.log:1).", told.Message);
        Assert.EndsWith("A row for each file: `by file` under `pair runs`. Of the row that ends it: `where file = this.ended.file` in place of `same file`", told.Message);
        // As it says: a row for each file, and nothing to tell; b.log's has no end said.
        var each = new Workbook(Lf(Read) + Runs.Replace("  run", "  by file\n  run") + "  col recovered = first(ok after this within 2min same file)\n", Outages());
        Assert.DoesNotContain(each.Diagnostics, d => d.Code == "SR326");
        Assert.Contains("1", each.Query("count(runs where recovered is empty)"));
        // And of the row that ends it, by its name.
        var ended = new Workbook(Lf(Read) + Runs + "  col recovered = first(ok where file = this.ended.file after this within 2min)\n", Outages());
        Assert.DoesNotContain(ended.Diagnostics, d => d.Code == "SR326");
        Assert.Contains("1", ended.Query("count(runs where recovered is empty)"));
    }

    [Fact]
    public void Not_of_a_row_named_nor_of_runs_that_are_each_of_one_K()
    {
        // The row named before it: its K, as written.
        var named = new Workbook(Lf(Read) + Runs + "  col recovered = first(ok after this.ended within 2min same file)\n", Outages());
        Assert.DoesNotContain(named.Diagnostics, d => d.Code == "SR326");
        // Runs each of one file (a gap that keeps the two files' rows apart is none here: one file alone).
        var dir = Outages();
        File.Delete(Path.Combine(dir, "b.log"));
        var one = new Workbook(Lf(Read) + Runs + "  col recovered = first(ok after this within 2min same file)\n", dir);
        Assert.DoesNotContain(one.Diagnostics, d => d.Code == "SR326");
        // A column of the pair's own by that name is the pair's.
        var own = new Workbook(Lf(Read) + Runs + "  col writer = ended.writer\n  col n = count(failed during this same writer)\n", Outages());
        Assert.DoesNotContain(own.Diagnostics, d => d.Code == "SR326");
    }

    [Fact]
    public void Of_a_start_and_an_end_in_two_files_and_where_a_page_or_a_question_asks()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-01-01 10:00:00 [INFO] Up: start\n2026-01-01 10:00:05 [INFO] Up: working\n");
        File.WriteAllText(Path.Combine(dir, "b.log"), "2026-01-01 10:00:09 [INFO] In: working\n2026-01-01 10:00:10 [INFO] In: stop\n");
        var jobs = new Workbook(Lf(Read) + "pair jobs from logs\n  start began = message = \"start\"\n  end ended = message = \"stop\"\n  col n = count(logs during this same file)\n", dir);
        var told = Assert.Single(jobs.Diagnostics, d => d.Code == "SR326");
        Assert.Contains("on 1 of its 1 rows the row that ends it holds another file than the row that begins it (the first, the row at a.log:1)", told.Message);
        Assert.EndsWith("`where file = this.ended.file` in place of `same file`", told.Message);

        // In a page, of the rows of the pair a claim goes over; and before the answer of a question.
        var page = new Workbook(Lf(Read) + Runs + "\npage findings\n  Each was over {{ check all(runs, any(ok after this within 2min same file)) }}.\n", Outages());
        Assert.Contains(page.Diagnostics, d => d.Code == "SR326" && d.Message.StartsWith("`same file` in `any(ok after this within 2min same file)` is of the row that asks, a row of 'runs'"));
        var wb = new Workbook(Lf(Read) + Runs, Outages());
        Assert.StartsWith("(SR326: `same file` in `first(ok after this within 2min same file)`", wb.Query("runs show began, r = first(ok after this within 2min same file).at"));
        Assert.StartsWith("(SR326: ", wb.Query("all(runs, any(ok after this within 2min same file))"));
        // Not where the rows that ask are no pair's.
        Assert.DoesNotContain("SR326", wb.Query("all(failed, any(ok after this within 2min same file))"));
    }
}
