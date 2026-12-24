namespace Soro.Tests;

/// <summary>
/// A pair's `where` is asked of its rows, as its columns are (DESIGN.md §11.439): `this` there is the row of the pair
/// (`after this`: after it ended), an aggregate that names no table goes over the rows of a run, and a column of the
/// pair that adds up the rows of another table is read by its name. And of any table: a `where` or a `sort` reads a
/// column of the table's own that goes over another table by its name.
/// </summary>
public class PairWhereTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    const string Read = """
        table logs from "*.log"
          format "{time:datetime} [{level:level}] {writer}: {message}"
          col file = file()
          subset failed where level >= "Error"
          subset ok where message = "done"

        """;

    // One outage that two files write of, of which one says that it was over half a minute after its last failure; and
    // one a day later of a single line, over a second after.
    static string Outages()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-01-01 10:00:00 [ERROR] Up: failed\n2026-01-01 10:01:00 [ERROR] Up: failed again\n2026-01-01 10:01:30 [INFO] Up: done\n2026-01-02 10:00:00 [ERROR] Up: failed\n2026-01-02 10:00:01 [INFO] Up: done\n");
        File.WriteAllText(Path.Combine(dir, "b.log"), "2026-01-01 10:00:02 [ERROR] In: failed\n2026-01-01 10:01:02 [FATAL] In: failed\n");
        return dir;
    }

    static string Cells(string answer) => string.Join(" | ", Lf(answer).Split('\n').Skip(2).Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith('('))
        .Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s{2,}", ",")).Select(l => System.Text.RegularExpressions.Regex.Replace(l, @",?[ab]\.log:\d+$", "")));

    static Workbook Book(string more)
    {
        var wb = new Workbook(Lf(Read) + Lf(more), Outages());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        return wb;
    }

    const string Runs = "pair runs from failed\n  by file\n  run began to ended gap 10min\n";

    [Theory]
    // (After it ended: a.log's first run ends at 10:01:00 and is over at 10:01:30. After the row that begins it, the
    // `done` of the day after would be within the day too, and both runs of a.log were kept.)
    [InlineData("  where any(ok after this within 1min same file)\n", "a.log,2026-01-01 10:00:00 | a.log,2026-01-02 10:00:00")]
    [InlineData("  col over = first(ok after this same file).time\n  where over - ended > 10s\n", "a.log,2026-01-01 10:00:00")]
    [InlineData("  col after = count(logs after this same file)\n  where after = 3\n", "a.log,2026-01-01 10:00:00")]
    [InlineData("  where count(logs after this same file) = 3\n", "a.log,2026-01-01 10:00:00")]
    // (Of a run, the rows of it.)
    [InlineData("  where count() > 1\n", "a.log,2026-01-01 10:00:00 | b.log,2026-01-01 10:00:02")]
    [InlineData("  col n = count()\n  where n > 1 and max(level) = \"Fatal\"\n", "b.log,2026-01-01 10:00:02")]
    [InlineData("  col n = count()\n  sort n, file desc\n", "a.log,2026-01-02 10:00:00 | b.log,2026-01-01 10:00:02 | a.log,2026-01-01 10:00:00")]
    // (What each row holds, as before.)
    [InlineData("  where ended - began > 30s\n", "a.log,2026-01-01 10:00:00 | b.log,2026-01-01 10:00:02")]
    [InlineData("  where file = \"b.log\"\n", "b.log,2026-01-01 10:00:02")]
    public void A_condition_of_a_pair_of_runs_is_asked_of_its_rows(string lines, string kept)
    {
        var wb = Book(Runs + lines);
        Assert.Equal(kept, Cells(wb.Query("runs show file, began")));
        // (As the same asked of the pair without the line.)
        if (lines.Contains("where") && !lines.Contains("col "))
            Assert.Equal(kept, Cells(Book(Runs).Query("runs show file, began where " + lines.Trim()["where ".Length..])));
    }

    [Fact]
    public void What_is_written_under_the_pair_is_of_the_rows_it_keeps()
    {
        var wb = Book(Runs + "  col n = count()\n  col files = countDistinct(file)\n  where n > 1\n  subset fatal where max(level) = \"Fatal\"\n  check n = 2\n\nvalue kept = count(runs)\nvalue worst = count(fatal)\n");
        Assert.EndsWith("=> 2", wb.Query("kept"));
        Assert.EndsWith("=> 1", wb.Query("worst"));
        Assert.Equal("a.log,2,1 | b.log,2,1", Cells(wb.Query("runs show file, n, files")));
        // A row of it is a row of a pair: what it lasted, the rows in it, the row it began with.
        Assert.Equal("2 | 2", Cells(wb.Query("runs show m = count(failed during this same file)")));
        Assert.Equal("Up | In", Cells(wb.Query("runs show began.writer")));
        Assert.EndsWith("=> true", wb.Query("all(runs, any(logs at this.began))"));
        // One table by the name written, and no other in what the book lists.
        Assert.Equal(["failed", "fatal", "logs", "ok", "runs"], wb.Tables.Select(t => t.Name).Order(StringComparer.Ordinal));
        XlsxExport.Write(wb, Path.Combine(TestDirs.New(), "b.xlsx"));
    }

    [Fact]
    public void Of_a_start_and_an_end()
    {
        const string jobs = "pair jobs from logs\n  by file\n  start began = message = \"failed\"\n  end ended = message = \"done\"\n";
        // (a.log: 10:00:00 to 10:01:30 with one line between, and the day after to a second later; b.log: begun and not ended.)
        Assert.Equal("a.log,2026-01-01 10:00:00", Cells(Book(jobs + "  col inside = count(logs during this same file)\n  col took = ended - began\n  where inside > 2 and took > 1min\n").Query("jobs show file, began")));
        Assert.Equal("a.log,2026-01-01 10:00:00", Cells(Book(jobs + "  where count(logs during this same file) > 2\n").Query("jobs show file, began")));
        Assert.Equal("b.log,2026-01-01 10:00:02 | b.log,2026-01-01 10:01:02", Cells(Book(jobs + "  where ended is empty\n").Query("jobs show file, began")));
        // (Before it began, and two lines of `where`.)
        Assert.Equal("a.log,2026-01-01 10:00:00", Cells(Book(jobs + "  where none(logs where level >= \"Error\" before this same file)\n  where ended is not empty\n").Query("jobs show file, began")));
    }

    [Fact]
    public void A_name_the_rows_have_not_is_said_at_the_line_by_the_pairs_name()
    {
        var wb = new Workbook(Lf(Read) + Runs + "  where level = \"Error\"\n", Outages());
        var said = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(9, said.Line);
        Assert.Contains("unknown name 'level' (columns of 'runs': file, began, ended;", said.Message);
        Assert.DoesNotContain("_whole", said.Message);
    }

    [Fact]
    public void A_table_chooses_by_a_column_of_its_own_that_goes_over_another_table()
    {
        var wb = Book("table late from failed\n  col after = count(logs after this same file)\n  col last = cumsum(1)\n  where after <= 2\n  sort after, time desc\n");
        Assert.Equal("b.log,0 | a.log,1 | b.log,1", Cells(wb.Query("late show file, after")));
        Assert.Equal(Cells(wb.Query("failed show file, n = count(logs after this same file) where count(logs after this same file) <= 2 sort n, time desc")), Cells(wb.Query("late show file, after")));
        // What goes over the table's own rows is said as it was: which rows those are is what `where` says.
        foreach (var own in new[] { "col n = count()\n  where n > 1", "col n = cumsum(1)\n  where n > 1", "col n = count(late)\n  where n > 1" })
            Assert.Contains(new Workbook(Lf(Read) + $"table late from failed\n  {own}\n", Outages()).Diagnostics, d => d.Code is "SR234" or "SR209" or "SR208" or "SR216");
    }
}
