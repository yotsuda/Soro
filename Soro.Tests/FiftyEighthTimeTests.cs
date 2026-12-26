using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 58th trial (DESIGN.md §11.290): a pair whose rows last until the next begins (`end 終了 = next`), the tags of a draft
/// named by what they are where some lines leave one empty, and the times over the rows about several moments in a
/// page as the book says its times.
/// </summary>
public class FiftyEighthTimeTests
{
    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n");

    // An application that writes its version when it starts: three starts, the second 5 s after the first (a restart
    // no silence tells from the run before it), and a line before the first start.
    const string Starts = "2026-12-01 09:59:00 [App] left over\n"
        + "2026-12-01 10:00:00 [App] version 1.0\n2026-12-01 10:00:01 [App] no license\n2026-12-01 10:00:02 [App] ready\n"
        + "2026-12-01 10:00:05 [App] version 1.0\n2026-12-01 10:00:06 [App] ready\n"
        + "2026-12-01 12:00:00 [App] version 1.1\n2026-12-01 12:00:01 [App] no license\n";

    const string StartsBook = "table app from \"app.log\"\n  format \"{time:datetime} [{writer}] {message}\"\n"
        + "pair 起動 from app\n  time time\n  start began = message starts \"version\"\n  end ended = next\n"
        + "  col 行数 = count(app during this)\n  col 無免許 = count(app where message has \"no license\" during this)\n";

    static Workbook Calc(string log, string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), log, new UTF8Encoding(false));
        return new Workbook(book, dir);
    }

    // "It is written each time the application starts" had no start to be held to but runs cut by silence, which were
    // 29 where the log wrote its start 14 times. The rows that say a start begin a row each, and each lasts until the
    // next: every row from the first start on is of one of them, and of one alone.
    [Fact]
    public void A_pair_that_ends_at_the_next_start_has_a_row_for_each_start()
    {
        var wb = Calc(Starts, StartsBook
            + "check count(起動) = 3\n"
            + "check sum(起動.行数) = count(app after first(app where message starts \"version\")) + 1\n"
            + "check first(起動).行数 = 3\ncheck last(起動).行数 = 2\n"
            + "check \"each start says it has no license\" all(起動, 無免許 > 0)\n");
        // (The one mistake is the claim that does not hold, and it says the start that has none.)
        Assert.Contains("the first at app.log:5", Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error).Message);
        Assert.Equal([true, true, true, true, false], wb.Checks.Select(c => c.Passed));
        // The start a time is in; the column of the end nobody named is not shown, nor said.
        Assert.Contains("app.log:5", Asked(wb, "first(起動 at last(app where message = \"ready\")).at"));
        string rows = Asked(wb, "起動");
        Assert.Contains("began", rows);
        Assert.DoesNotContain("_0", rows);
        Assert.DoesNotContain("_0", TextReport.Render(wb));
        // Without what ends it, a pair is told both ways; `end 終了 = next` goes with no `gap`.
        var none = Calc(Starts, StartsBook.Replace("  end ended = next\n", ""));
        Assert.Contains("or `end ended = next` where no row ends one", Assert.Single(none.Diagnostics, d => d.Code == "SR110").Message);
        Assert.Contains(Calc(Starts, StartsBook + "  gap 前 to 後 over usual\n").Diagnostics, d => d.Code == "SR110" && d.Message.Contains("not both"));
    }

    // 84 lines of 6,583 wrote `[]` where the others wrote `[robot-request-id=…]`, and the place was named タグ5; the
    // tag after it, a traceparent on every line, タグ6.
    [Fact]
    public void A_draft_names_a_tag_by_what_it_is_where_some_lines_leave_it_empty()
    {
        var dir = TestDirs.New();
        var log = new StringBuilder();
        for (int i = 0; i < 40; i++)
            log.Append($"2026-12-01T10:00:{i:00}.0000000+09:00 => [INFO] [Svc] [Svc] [1.2.3.0]"
                + (i % 2 == 0 ? $" [Op.Run] [{(i % 10 == 0 ? "" : $"robot-request-id={i:x8}")}] [00-{i:x32}-{i:x16}-01]" : "") + $" did {i}\n");
        File.WriteAllText(Path.Combine(dir, "Robot.log"), log.ToString(), new UTF8Encoding(false));
        var said = Inspector.Describe(dir).Replace("\r\n", "\n");
        Assert.Contains("[{version}] [{tag4}]? [robot-request-id={robot_request_id}]? [{traceparent}]? {message}\"", said);
        Assert.Contains("tag2: Svc (the same as the first tag on 100% of the lines)", said);
        Assert.Contains("with no error", said);
    }

    // The sentences and the tables of a page said their times to the second, as `times` has them, and the time over
    // the rows about each of several moments to the millisecond.
    [Fact]
    public void The_time_over_the_rows_about_a_moment_is_said_as_the_book_says_its_times()
    {
        var wb = Calc(Starts.Replace(":00 [App] version", ":00.531 [App] version"),
            "book\n  times \"yyyy-MM-dd HH:mm:ss\"\ntable app from \"app.log\"\n  format \"{time:datetime} [{writer}] {message}\"\n"
            + "page findings\n  {{ app show message around (app where message starts \"version\").time within 1s }}\n");
        string page = CsvExport.Page(wb, wb.Decl.Pages[0]);
        Assert.Contains("**2026-12-01 10:00:00**", page);
        Assert.DoesNotContain(".531", page);
    }
}
