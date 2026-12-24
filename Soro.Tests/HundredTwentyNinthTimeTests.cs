namespace Soro.Tests;

/// <summary>
/// The 129th trial (DESIGN.md §11.434, §11.435): `same K` asked by a row of a pair whose two ends are of different K
/// is told (SR326); a row of a pair of runs is the rows of its run (RunRowsTests); the overview's rows that name no id
/// say what is so in the sentence that begins them (HundredTwentyEighthTimeTests).
/// </summary>
public class HundredTwentyNinthTimeTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    const string Read = """
        table logs from "*.log"
          format "{time:datetime} [{level:level}] {writer}: {message}"
          col file = file()
          subset working where message = "working"

        pair jobs from logs
          start began = message = "start"
          end ended = message = "stop"

        """;

    // A job that starts in one file and stops in the other; `both`: and one that does both in the first.
    static string Jobs(bool both = true, bool across = true)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), (both ? "2026-01-01 09:00:00 [INFO] Up: start\n2026-01-01 09:00:05 [INFO] Up: working\n2026-01-01 09:00:09 [INFO] Up: stop\n" : "")
            + (across ? "2026-01-01 10:00:00 [INFO] Up: start\n2026-01-01 10:00:05 [INFO] Up: working\n" : ""));
        File.WriteAllText(Path.Combine(dir, "b.log"), across ? "2026-01-01 10:00:09 [INFO] In: working\n2026-01-01 10:00:10 [INFO] In: stop\n2026-01-01 10:00:11 [INFO] In: working\n" : "2026-01-01 08:00:00 [INFO] In: working\n");
        return dir;
    }

    [Fact]
    public void The_same_K_of_a_row_that_begins_in_one_K_and_ends_in_another_is_told()
    {
        var wb = new Workbook(Lf(Read) + "  col next = first(working after this same file).at\n", Jobs());
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR326");
        Assert.Equal(Severity.Warning, told.Severity);
        Assert.StartsWith("`same file` in `first(working after this same file)` is of the row that asks, a row of 'jobs', and a row of a pair has the file of the row that begins it: "
            + "on 1 of its 2 rows the row that ends it holds another file (the first, the row at a.log:4).", told.Message);
        Assert.EndsWith("of that one, `where file = this.ended.file` in place of `same file`", told.Message);
        // As it says: the row written after it ended, in the file it ended in.
        var ended = new Workbook(Lf(Read) + "  col next = first(working where file = this.ended.file after this).at\n", Jobs());
        Assert.DoesNotContain(ended.Diagnostics, d => d.Code == "SR326");
        Assert.Contains("b.log:3", ended.Query("jobs show next where began > 2026-01-01 09:30"));
    }

    [Fact]
    public void Not_of_a_row_named_nor_of_rows_that_begin_and_end_in_one_K()
    {
        // The row named before it: its K, as written.
        var named = new Workbook(Lf(Read) + "  col next = first(working after this.ended same file).at\n", Jobs());
        Assert.DoesNotContain(named.Diagnostics, d => d.Code == "SR326");
        // Each begins and ends in one file.
        var one = new Workbook(Lf(Read) + "  col next = first(working after this same file).at\n", Jobs(across: false));
        Assert.DoesNotContain(one.Diagnostics, d => d.Code == "SR326");
        // `by file`: a row is of one file, and one that ends in another has no end.
        var each = new Workbook(Lf(Read).Replace("  start", "  by file\n  start") + "  col next = first(working after this same file).at\n", Jobs());
        Assert.DoesNotContain(each.Diagnostics, d => d.Code == "SR326");
        // A column of the pair's own by that name is the pair's.
        var own = new Workbook(Lf(Read) + "  col writer = ended.writer\n  col n = count(logs during this same writer)\n", Jobs());
        Assert.DoesNotContain(own.Diagnostics, d => d.Code == "SR326");
    }

    [Fact]
    public void Where_a_page_or_a_question_asks()
    {
        var page = new Workbook(Lf(Read) + "\npage findings\n  Each went on {{ check all(jobs, any(working after this same file)) }}.\n", Jobs());
        Assert.Contains(page.Diagnostics, d => d.Code == "SR326" && d.Message.StartsWith("`same file` in `any(working after this same file)` is of the row that asks, a row of 'jobs'"));
        var wb = new Workbook(Lf(Read), Jobs());
        Assert.StartsWith("(SR326: `same file` in `first(working after this same file)`", wb.Query("jobs show began, r = first(working after this same file).at"));
        Assert.StartsWith("(SR326: ", wb.Query("all(jobs, any(working after this same file))"));
        // Not where the rows that ask are no pair's.
        Assert.DoesNotContain("SR326", wb.Query("all(working, any(logs after this same file))"));
    }
}
