using System.Text;

namespace Soro.Tests;

/// <summary>What the 47th trial reported (Soro-Lab r47, DESIGN.md §11.252).</summary>
public class FortySeventhTimeTests
{
    const string Log = "2026-12-01 10:00:00 [INFO] [svc] [00-240eccd0741c172ce227ff10b5ef34d2-166c6541b1e611dc-01] Started \"svc\"\n"
        + "2026-12-01 10:00:06 [WARN] [svc] [-] slow\n"
        + "2026-12-01 10:05:00 [INFO] [svc] [-] Session ending: SystemShutdown\n"
        + "2026-12-01 10:05:01 [INFO] [svc] [00-99eccd0741c172ce227ff10b5ef34d2-166c6541b1e611dc-01] Application is shutting down...\n"
        + "2026-12-01 10:05:02 [INFO] [svc] [-] Hosting stopped\n";
    const string Other = "2026-12-01 10:04:00 [INFO] opened\n2026-12-01 10:04:30 [INFO] asked to stop\n2026-12-01 10:06:00 [INFO] closed\n";
    const string Book = "table app from \"app.log\"\n  format \"{time:datetime} [{level}] [{writer}] [{トレース}] {message}\"\n"
        + "table studio from \"studio.log\"\n  format \"{time:datetime} [{level}] {message}\"\n"
        + "mark 停止 = first(app where message has \"Session ending\")\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "studio.log"), Other, new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    static string Q(Workbook wb, string text) => wb.Embed(text).Replace("\r\n", "\n").Trim();

    [Fact]
    public void A_count_that_should_be_nought_says_where_its_first_row_is_and_what_it_says()
    {
        // ("Nothing of the service after it stopped" came to 22: the rows the service wrote as it stopped, after the
        // row marked. The count alone did not say so, and another question was asked to see one of them.)
        var wb = Calc("check \"停止の後に行はない\" count(app where writer = \"svc\" after 停止) = 0\n"
            + "check count(app where level = \"ERROR\") + count(app where level = \"WARN\") = 0\n"
            + "check count(app where level = \"ERROR\") = 0\n");
        var said = wb.Diagnostics.Where(d => d.Code == "SR401").Select(d => d.Message).ToList();
        Assert.Equal(2, said.Count);
        // (What the row says, not the longest of its texts: an id of a trace is longer, and says nothing.)
        Assert.Contains("after 停止) = 2, 停止 = app.log:3; the first at app.log:4 (Application is shutting down...), ", said[0]);
        // (And how long after the line marked it is, with how the end of what that line began is said: §11.275.)
        Assert.Contains(" after the line '停止' is: ", said[0]);
        Assert.EndsWith("(after first(RUNS at 停止), RUNS a pivot with `rows stretch = runs(time gap 10min)`)", said[0]);
        // (Of several counts added up, the first of the one that counted any.)
        Assert.EndsWith("; the first of `count(app where level = \"WARN\")` at app.log:2 (slow)", said[1]);
    }

    [Fact]
    public void A_heading_takes_a_quote_as_a_sentence_does()
    {
        // (A heading said "6 日以上戻らなかった" over a sentence that quoted the same length.)
        var wb = Calc("page findings\n  ## 6 日以上戻らなかった\n\n  ## {{ 停止.message }} の後\n");
        Assert.Matches(@"^A number is typed in the page 'findings' \(line \d+: `6`\)", Assert.Single(wb.Diagnostics, d => d.Code == "SR268").Message);
        Assert.Contains("## Session ending: SystemShutdown の後", CsvExport.Page(wb, wb.Decl.Pages[0]));
    }

    [Fact]
    public void A_quote_in_a_text_stands_between_backquotes_and_before_a_row_is_of_any_table()
    {
        var wb = Calc("mark 始まり = first(app where message starts `Started \"`)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("app.log:1", Q(wb, "{{ 始まり.at }}"));
        // (A row of one table, before a row of another: by the times of the two.)
        Assert.Equal("asked to stop", Q(wb, "{{ last(studio before 停止).message }}"));
    }
}
