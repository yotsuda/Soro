using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 54th trial (DESIGN.md §11.280): the first and the last row of a run as a condition of the rows (`runStart`,
/// `runEnd`), and runs cut where the rows are long apart against how often they are written (`gap usual`), by the
/// measure an overview counts a silence by and a pair's `gap … over usual` keeps them by.
/// </summary>
public class FiftyFourthTimeTests
{
    // Svc beats every 30 s on lines 1 to 40, is silent for six hours, and beats again on lines 43 to 82; Studio comes
    // up twice, 20 s before each of Svc's runs (lines 41 and 42 are its second start and a line a minute after it).
    static string Log()
    {
        var sb = new StringBuilder();
        var at = new DateTime(2026, 12, 1, 10, 0, 0);
        sb.Append($"{at.AddSeconds(-20):yyyy-MM-dd HH:mm:ss} [INFO] [Studio] [1.0.0] window shown\n");
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.0.0] beat {i} ok\n");
        sb.Append($"{at.AddHours(6).AddSeconds(-20):yyyy-MM-dd HH:mm:ss} [INFO] [Studio] [1.0.0] window shown\n");
        sb.Append($"{at.AddHours(6).AddSeconds(50):yyyy-MM-dd HH:mm:ss} [ERROR] [Studio] [1.0.0] no license\n");
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddHours(6).AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.1.0] beat {i} ok\n");
        return sb.ToString();
    }

    const string Book = "table app from \"app.log\"\n  format \"{time:datetime} [{level:level}] [{writer}] [{版}] {message}\"\n  sort time\n"
        + "pair silences from app\n  by writer\n  time time\n  gap 前 to 後 over usual\n"
        + "pivot active from app\n  where writer = \"Svc\"\n  rows runs(time gap usual where writer = \"Svc\")\n  col began = min(time)\n  col ended = max(time)\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log(), new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n");

    // "Each start of the service is within a minute of a start of Studio" was checked as "of some line of Studio": the
    // line a minute after Studio came up, an error of its licence, was as good as its start. The first row of a run
    // is said as a condition.
    [Fact]
    public void The_first_and_the_last_row_of_a_run_are_conditions_of_the_rows()
    {
        var wb = Calc("check all(active, any(app where writer = \"Studio\" and runStart(time gap 10min by writer) before this.began within 1min))\n");
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity != Severity.Info));
        Assert.True(Assert.Single(wb.Checks).Passed);
        // The rows a run begins at, of each writer: Studio's two, Svc's two; and those it ends at.
        Assert.Contains("=> 4", Asked(wb, "count(app where runStart(time gap 10min by writer))"));
        Assert.Contains("\"app.log:1\"", Asked(wb, "first(app where writer = \"Studio\" and runStart(time gap 10min by writer)).at"));
        Assert.Contains("\"app.log:42\"", Asked(wb, "last(app where writer = \"Studio\" and runStart(time gap 10min by writer)).at"));
        Assert.Contains("\"app.log:41\"", Asked(wb, "first(app where writer = \"Svc\" and runEnd(time gap 10min by writer)).at"));
        // (Of the rows a `where` of its own keeps: the runs of those rows alone.)
        Assert.Contains("=> 2", Asked(wb, "count(app where runStart(time gap 10min where writer = \"Svc\"))"));
        // The same rows as the runs of `runs` begin and end at.
        var more = Calc("table 走り from app\n  where writer = \"Svc\"\n  col stretch = runs(time gap 10min)\n  col 始まり = runStart(time gap 10min)\n  col 終わり = runEnd(time gap 10min)\n"
            + "check count(走り where 始まり) = max(走り.stretch)\ncheck count(走り where 終わり) = max(走り.stretch)\ncheck count(走り where 始まり and prev(stretch) = stretch) = 0\n");
        Assert.Empty(more.Diagnostics.Where(d => d.Severity != Severity.Info));
        Assert.All(more.Checks, c => Assert.True(c.Passed));
        // What is left out is said with how it is written.
        Assert.Contains("write runStart(time gap 5min)", Asked(wb, "count(app where runStart(time))"));
    }

    // `runs(時刻 gap 1h)` of a heartbeat of thirty seconds was a guess; a pair's `gap … over usual` and an overview had
    // the measure. The runs by it are what lies between the silences by it.
    [Fact]
    public void Runs_are_cut_where_the_rows_are_long_apart_against_how_often_they_are_written()
    {
        var wb = Calc("check count(active) = count(silences where writer = \"Svc\") + 1\n"
            + "check first(active).ended = first(silences where writer = \"Svc\").前\ncheck last(active).began = first(silences where writer = \"Svc\").後\n"
            + "check count(app where writer = \"Svc\" and runEnd(time gap usual by writer) and next(time by writer) is not empty) = count(silences where writer = \"Svc\")\n");
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity != Severity.Info));
        Assert.Equal(2, wb.FindTable("active")!.RowCount);
        Assert.All(wb.Checks, c => Assert.True(c.Passed));
        // Of a writer of too few rows to have a usual time, one run: as it has no silence.
        Assert.Contains("=> 1", Asked(wb, "count(app where writer = \"Studio\" and runStart(time gap usual by writer))"));
        // A value called `usual` is itself in brackets; the word after `gap` is the measure.
        Assert.Contains("=> 4", Asked(Calc("value usual = 10min\n"), "count(app where runStart(time gap (usual) by writer))"));
    }
}
