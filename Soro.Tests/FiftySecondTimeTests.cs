using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 52nd trial (DESIGN.md §11.275): a row of a pair or of a pivot is a time, half-open, and `before` it, `during`
/// it and `after` it share out the times; a silence is between its two lines; the conditions go on with `and` after
/// a time; two times of one row held against where `during` says it.
/// </summary>
public class FiftySecondTimeTests
{
    // (As FortyFirstTimeTests has it: Svc on lines 1 to 40 and 72 to 111, Js on 41 to 70, Tool on 71.)
    static string Log()
    {
        var sb = new StringBuilder();
        var at = new DateTime(2026, 12, 1, 10, 0, 0);
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.0.0] beat {i} ok\n");
        for (int i = 0; i < 30; i++) sb.Append($"{at.AddMinutes(25).AddSeconds(43 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Js] [1.0.0] System.TimeoutException: Connect timed out.\n");
        sb.Append($"{at.AddHours(1):yyyy-MM-dd HH:mm:ss} [ERROR] [Tool] [1.0.0] failed to load 'C:\\x\\a.dll'\n");
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddHours(6).AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.1.0] beat {i} ok\n");
        return sb.ToString();
    }

    const string Book = "table app from \"app.log\"\n  format \"{time:datetime} [{level:level}] [{writer}] [{版}] {message}\"\n  sort time\n"
        + "mark 停止 = first(app where message = \"beat 38 ok\")\nmark 道具 = first(app where writer = \"Tool\")\n"
        + "pair silences from app\n  by writer\n  time time\n  gap 前 to 後 over usual\n  col 長さ = 後 - 前\nmark outage = first(silences where writer = \"Svc\")\n"
        + "pivot active from app\n  where writer = \"Svc\"\n  rows stretch = runs(time gap 10min where writer = \"Svc\")\n  col n = count()\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log(), new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n");

    // "Nothing of the service after it stopped" was said `after` the line where it began to stop, and counted the rest
    // of its stopping (r47, r52). After the run that line is in, it counts none of them.
    [Fact]
    public void Before_a_row_of_a_pair_or_a_pivot_during_it_and_after_it_share_out_the_rows()
    {
        var wb = Calc();
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity != Severity.Info));
        // A run of a pivot: from its first line to its last, both of it.
        Assert.Contains("=> 0", Asked(wb, "count(app before first(active at 停止))"));
        Assert.Contains("=> 40", Asked(wb, "count(app during first(active at 停止))"));
        Assert.Contains("=> 71", Asked(wb, "count(app after first(active at 停止))"));
        // (After the line marked, the line after it is counted; after the run it is in, the next run alone.)
        Assert.Contains("=> 41", Asked(wb, "count(app where writer = \"Svc\" after 停止)"));
        Assert.Contains("=> 40", Asked(wb, "count(app where writer = \"Svc\" after first(active at 停止))"));
        Assert.Contains("=> 40", Asked(wb, "count(app where writer = \"Svc\" before last(active))"));
        // A silence: between its two lines, neither of them in it; the line that ended it is the first after it.
        Assert.Contains("=> 40", Asked(wb, "count(app before outage)"));
        Assert.Contains("=> 31", Asked(wb, "count(app during outage)"));
        Assert.Contains("=> 40", Asked(wb, "count(app after outage)"));
        Assert.Contains("=> 0", Asked(wb, "count(app where writer = \"Svc\" during outage)"));
        Assert.Contains("\"app.log:72\"", Asked(wb, "first(app after outage).at"));
        Assert.Contains("\"app.log:40\"", Asked(wb, "last(app before outage).at"));
        // (Since it fell silent, by the time.)
        Assert.Contains("=> 71", Asked(wb, "count(app after outage.前)"));
        // A moment is in the silence between the lines, and not at either of them.
        Assert.Contains("=> 1", Asked(wb, "count(silences where writer = \"Svc\" at 道具)"));
        Assert.Contains("=> 0", Asked(wb, "count(silences where writer = \"Svc\" at outage.前)"));
        Assert.Contains("=> 0", Asked(wb, "count(silences where writer = \"Svc\" at outage.後)"));
        // The same in the columns of a table (the ways that find rows by their times) as asked of each row.
        var cols = Calc("table 道具表 from app\n  where writer = \"Tool\"\n  col 前 = count(app before outage)\n  col 中 = count(app where writer != \"x\" during outage)\n  col 後 = count(app where writer = \"Svc\" or false after first(active at 停止))\n");
        Assert.Empty(cols.Diagnostics.Where(d => d.Severity != Severity.Info));
        Assert.Matches(@"=> 40\b", Asked(cols, "first(道具表).前"));
        Assert.Matches(@"=> 31\b", Asked(cols, "first(道具表).中"));
        Assert.Matches(@"=> 40\b", Asked(cols, "first(道具表).後"));
    }

    // `after 停止 within 1h and 内容 has "Started"` was "`within` takes a length of time, but '1h and 内容 has …' is none".
    [Fact]
    public void The_conditions_go_on_with_and_after_a_time()
    {
        var wb = Calc();
        Assert.Contains("=> 1", Asked(wb, "count(app where writer = \"Svc\" after 停止 within 1h and message has \"beat\")"));
        Assert.Contains("=> 30", Asked(wb, "count(app where writer = \"Js\" after 停止 and message has \"Connect\" before 道具)"));
        Assert.Contains("=> 30", Asked(wb, "count(app after 停止 and writer = \"Js\" and before 道具)"));
        // (What the time is worked out of is read as far as the next word of the condition.)
        Assert.Contains("=> 2", Asked(wb, "count(app after 停止.time - 30s within 30s * 2 and writer = \"Svc\")"));
        // (Of a question, and of a `where` under a table.)
        Assert.StartsWith("app: 1 of 111 rows\n", Asked(wb, "app where writer = \"Svc\" after 停止 within 1h and message has \"beat\""));
        var kept = Calc("table 後 from app\n  where after 停止 within 1h and writer = \"Svc\"\n");
        Assert.Equal(1, kept.FindTable("後")!.RowCount);
        // An `or` there could be read two ways, and is said.
        Assert.Contains("`or` after `after …` could be read two ways", Asked(wb, "count(app where writer = \"Svc\" after 停止 or writer = \"Js\")"));
    }

    // `時刻 > 途絶.前 and 時刻 < 途絶.後`, where `during 途絶` says it: said, in a check, a column and a page.
    [Fact]
    public void Two_times_of_one_row_held_against_are_said_where_during_says_the_same()
    {
        var wb = Calc("check count(app where message has \"beat\" and time > outage.前 and time < outage.後) = 0\n"
            + "page findings\n  心拍は {{ check count(app where writer = \"Svc\" and time > outage.前 and time < outage.後) = 0 }}\n");
        var said = wb.Diagnostics.Concat(wb.QuoteFindings()).Where(d => d.Code == "SR280").Select(d => d.Message).ToList();
        Assert.Equal(2, said.Count);
        Assert.All(said, s => Assert.Contains("`time > outage.前 and time < outage.後` is `during outage`", s));
        // Not where the two are not what `during` takes: a silence with its two lines, a mark of a line.
        var other = Calc("check count(app where message has \"x\" and time >= outage.前 and time <= outage.後) = 0\n"
            + "check count(app where message has \"x\" and time > 停止.time and time < 道具.time) = 0\n");
        Assert.DoesNotContain(other.Diagnostics, d => d.Code == "SR280");
    }

    // "Connect timed out", thousands of rows, were all of the time the service wrote nothing: an overview says so.
    [Fact]
    public void An_overview_says_what_was_written_only_while_another_was_silent()
    {
        var sb = new StringBuilder();
        var at = new DateTime(2026, 12, 1, 10, 0, 0);
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.0.0] beat {i} ok\n");
        for (int i = 0; i < 200; i++) sb.Append($"{at.AddMinutes(25).AddSeconds(43 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Js] [1.0.0] System.TimeoutException: Connect timed out.\n");
        // (What each line says, of more values than a writer has: its number goes on.)
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddHours(6).AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.1.0] beat {40 + i} ok\n");
        // (One line of another kind of the same writer while the service wrote: of the kind, not of the writer.)
        sb.Append($"{at.AddHours(6).AddMinutes(5):yyyy-MM-dd HH:mm:ss} [INFO] [Js] [1.0.0] connected\n");
        for (int i = 0; i < 200; i++) sb.Append($"{at.AddHours(6).AddMinutes(30).AddSeconds(43 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Js] [1.0.0] System.TimeoutException: Connect timed out.\n");
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), sb.ToString(), new UTF8Encoding(false));
        var wb = new Workbook("table app from \"app.log\"\n  format \"{time:datetime} [{level:level}] [{writer}] [{版}] {message}\"\n  sort time\n", dir);
        string said = Asked(wb, "app overview");
        Assert.Contains("Written only while another was silent", said);
        Assert.Contains("`System.TimeoutException: Connect timed out.` (Js), 400 rows: none while Svc was writing", said);
        // And how it is kept in the book, to paste as it stands: the names and the gap filled in (no `…`, no `SPAN`),
        // read with no finding, the claim holding. (§11.278.)
        var lines = said.Replace("\r\n", "\n").Split('\n');
        int from = Array.FindIndex(lines, l => l.StartsWith("pivot active from app")), to = Array.FindIndex(lines, l => l.StartsWith("check sum(active.meanwhile) = 0"));
        Assert.True(from > 0 && to > from, said);
        string block = string.Join("\n", lines[from..(to + 1)]);
        // (Its runs by the measure the overview counts a silence by, `gap usual`: no length to round or to guess. r54.)
        Assert.Contains("  where writer = \"Svc\"\n  rows runs(time gap usual where writer = \"Svc\")\n", block);
        // (And what anyone wrote during the longest silence, as a question to send, by the two places.)
        Assert.Contains("What was written meanwhile, of the longest: `app after \"app.log:40\" before \"app.log:241\"`", said);
        Assert.Contains("count(app where writer = \"Js\" and shape(firstLine(message)) = \"System.TimeoutException: Connect timed out.\" during this)", block);
        Assert.DoesNotContain("…", block);
        var kept = new Workbook("table app from \"app.log\"\n  format \"{time:datetime} [{level:level}] [{writer}] [{版}] {message}\"\n  sort time\n\n" + block + "\n", dir);
        Assert.Empty(kept.Diagnostics.Where(d => d.Severity != Severity.Info));
        Assert.Equal(2, kept.FindTable("active")!.RowCount);
        Assert.True(Assert.Single(kept.Checks).Passed);
        // Not where some of them were written while it wrote.
        File.AppendAllText(Path.Combine(dir, "app.log"), $"{at.AddHours(6).AddMinutes(6):yyyy-MM-dd HH:mm:ss} [INFO] [Js] [1.0.0] System.TimeoutException: Connect timed out.\n");
        Assert.DoesNotContain("Written only while", Asked(new Workbook("table app from \"app.log\"\n  format \"{time:datetime} [{level:level}] [{writer}] [{版}] {message}\"\n  sort time\n", dir), "app overview"));
    }

    // `around ジョブ where 終了 is empty).開始`, the bracket that opens left out, said "unexpected 'where'".
    [Fact]
    public void A_bracket_left_out_before_the_rows_a_condition_keeps_is_said()
    {
        var wb = Calc();
        Assert.Contains("a bracket is closed that none opens", Asked(wb, "app around silences where writer = \"Svc\").前 within 5s"));
        Assert.Contains("around (silences where writer = \"Svc\").前", Asked(wb, "app around silences where writer = \"Svc\").前 within 5s"));
    }
}
