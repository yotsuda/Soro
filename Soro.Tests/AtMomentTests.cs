using System.Text;

namespace Soro.Tests;

/// <summary>`at MOMENT`: the rows a time is in (DESIGN.md §11.260; asked for in Soro-Lab r51).</summary>
public class AtMomentTests
{
    // svc runs twice (10:00 to 10:02, 11:00 to 11:01). Job a from 10:30 to 10:31, b begins at 10:40 and does not end,
    // c from 10:50 to 10:55. A failure at 10:30:30, at 10:45 and at 11:00:30.
    const string Log = "2026-12-01 10:00:00 [INFO] [svc] up\n2026-12-01 10:01:00 [INFO] [svc] beat\n2026-12-01 10:02:00 [INFO] [svc] beat\n"
        + "2026-12-01 10:30:00 [INFO] [job] start a\n2026-12-01 10:30:30 [WARN] [js] Connect timed out\n2026-12-01 10:31:00 [INFO] [job] end a\n"
        + "2026-12-01 10:40:00 [INFO] [job] start b\n2026-12-01 10:45:00 [WARN] [js] Connect timed out\n"
        + "2026-12-01 10:50:00 [INFO] [job] start c\n2026-12-01 10:55:00 [INFO] [job] end c\n"
        + "2026-12-01 11:00:00 [INFO] [svc] up\n2026-12-01 11:00:30 [WARN] [js] Connect timed out\n2026-12-01 11:01:00 [INFO] [svc] beat\n";
    const string Book = "table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ}] [{発信}] {内容}\"\n  col 失敗 = 内容 has \"timed out\"\n";
    const string Pair = "pair ジョブ from app\n  start 開始 = 内容 starts \"start\"\n  end 終了 = 内容 starts \"end\"\n";
    const string Pivot = "pivot 稼働 from app\n  where 発信 = \"svc\"\n  rows 区間 = runs(時刻 gap 10min where 発信 = \"svc\")\n  col 開始 = min(時刻)\n  col 終了 = max(時刻)\n";

    static Workbook Calc(string book, string? log = null)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), log ?? Log, new UTF8Encoding(false));
        return new Workbook(book, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];
    static string[] Times(params string?[] ofDay) => [.. ofDay.Select(t => t == null ? "" : "2026-12-01 " + t)];

    [Fact]
    public void The_row_of_a_pair_a_time_is_in_is_the_one_that_was_going_on_then()
    {
        // (From its start to its end, both of it; one that did not end, until the next began.)
        var wb = Calc(Book + "  col 中 = first(ジョブ at this.時刻).開始\n  col 済みの中 = count(ジョブ where 終了 is not empty at this.時刻)\n" + Pair);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(Times(null, null, null, "10:30:00", "10:30:00", "10:30:00", "10:40:00", "10:40:00", "10:50:00", "10:50:00", null, null, null), Column(wb, "app", "中"));
        Assert.Equal(["0", "0", "0", "1", "1", "1", "0", "0", "1", "1", "0", "0", "0"], Column(wb, "app", "済みの中"));
        Assert.Contains("=> 1", Asked(wb, "count(ジョブ at 2026-12-01 10:45:00)"));
        Assert.Contains("=> 0", Asked(wb, "count(ジョブ at 2026-12-01 10:35:00)"));
        Assert.Contains("=> 0", Asked(wb, "count(ジョブ at 2026-12-01 10:56:00)"));
        // (By a row: at its time.)
        Assert.Contains("2026-12-01 10:40:00", Asked(wb, "first(ジョブ at first(app where 失敗 after 2026-12-01 10:31:00)).開始"));
    }

    [Fact]
    public void The_last_of_a_pair_that_did_not_end_is_at_every_time_after_it_began()
    {
        var wb = Calc(Book + Pair, Log + "2026-12-01 12:00:00 [INFO] [job] start d\n2026-12-01 13:00:00 [INFO] [svc] beat\n");
        Assert.Contains("2026-12-01 12:00:00", Asked(wb, "first(ジョブ at 2026-12-01 13:00:00).開始"));
        Assert.Contains("=> 0", Asked(wb, "count(ジョブ at 2026-12-01 11:59:59)"));
    }

    [Fact]
    public void The_row_of_a_pivot_a_time_is_in_is_the_one_whose_rows_are_about_it()
    {
        var wb = Calc(Book + "  col 走 = count(稼働 at this.時刻)\n" + Pivot
            + "mark 三度目 = last(app where 失敗)\nvalue 当時 = first(稼働 at 三度目).開始\nvalue その間 = count(app during first(稼働 at 三度目))\n"
            + "table 当時の稼働 from 稼働\n  where at 三度目\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["1", "1", "1", "0", "0", "0", "0", "0", "0", "0", "1", "1", "1"], Column(wb, "app", "走"));
        Assert.Contains("2026-12-01 11:00:00", Asked(wb, "当時"));
        Assert.Contains("=> 3", Asked(wb, "その間"));
        Assert.Equal(["2026-12-01 11:00:00"], Column(wb, "当時の稼働", "開始"));
        // (Its two ends are of it; between two of them, none.)
        Assert.Contains("=> 1", Asked(wb, "count(稼働 at 2026-12-01 10:02:00)"));
        Assert.Contains("=> 0", Asked(wb, "count(稼働 at 2026-12-01 10:30:30)"));
    }

    [Fact]
    public void A_row_of_any_other_table_is_at_its_own_time()
    {
        var wb = Calc(Book);
        Assert.Contains("=> 1", Asked(wb, "count(app at 2026-12-01 10:30:30)"));
        Assert.Contains("=> 0", Asked(wb, "count(app at 2026-12-01 10:30:31)"));
        Assert.Contains("Connect timed out", Asked(wb, "first(app where 失敗 at 2026-12-01 10:45:00).内容"));
    }

    [Fact]
    public void A_question_takes_it_as_a_condition_and_a_place_is_still_the_row_written_there()
    {
        var wb = Calc(Book + Pair + Pivot);
        var run = Asked(wb, "稼働 at 2026-12-01 11:00:30");
        Assert.Contains("2026-12-01 11:00:00", run);
        Assert.DoesNotContain("2026-12-01 10:00:00", run);
        var job = Asked(wb, "ジョブ show 開始 where 終了 is empty at 2026-12-01 10:45:00");
        Assert.Contains("2026-12-01 10:40:00", job);
        Assert.Contains("start a", Asked(wb, "app at \"app.log:4\""));
        // (`at` alone is still where a row is written.)
        Assert.Contains("app.log:5", Asked(wb, "app show at where 失敗 top 1"));
        Assert.Contains("=> 1", Asked(wb, "count(app where at = \"app.log:5\")"));
    }

    [Fact]
    public void What_it_cannot_take_is_said()
    {
        var wb = Calc(Book + Pair);
        Assert.Contains("`at` takes a time, or a row of a table with times", Asked(wb, "count(ジョブ at \"昼\")"));
        Assert.Contains("no `within` after it", Asked(wb, "count(ジョブ at 2026-12-01 10:45:00 within 1min)"));
        // (A moment that is none is said of every row that asks, also of one that no row of the pair is of by what else
        // the condition says: it was said only where a row got as far as the `at`, and each row went over all the others.)
        var text = Calc(Book + "  col 昼 = \"昼\"\n  col 中 = count(ジョブ where 発信 = this.発信 at this.昼)\n" + Pair);
        Assert.Equal(13, text.Diagnostics.Where(d => d.Severity == Severity.Error && d.Message.Contains("`at` takes a time")).Sum(d => int.Parse(System.Text.RegularExpressions.Regex.Match(d.Message, @"\[(\d+) rows").Groups[1].Value)));
        var none = new Workbook("table t\n  col a : number\n  - 1\nvalue n = count(t at 2026-12-01)\n", TestDirs.New());
        Assert.Contains("'t' has no column of times to tell `at` by", Assert.Single(none.Diagnostics, d => d.Severity == Severity.Error).Message);
    }

    [Fact]
    public void Found_by_where_the_time_falls_it_is_what_each_row_asked_says()
    {
        // Jobs of four writers that overlap, some not ended: against the rows
        // counted one by one from the pair's own cells.
        var random = new Random(260);
        var at = new DateTime(2026, 12, 1, 0, 0, 0);
        var lines = new List<string>();
        for (int i = 0; i < 400; i++)
        {
            at = at.AddSeconds(random.Next(0, 40));
            string who = "w" + random.Next(4);
            lines.Add($"{at:yyyy-MM-dd HH:mm:ss} [INFO] [{who}] {(random.Next(3) switch { 0 => "start", 1 => "end", _ => "beat" })}");
        }
        var wb = Calc(Book + "  col 中 = count(ジョブ at this.時刻)\n  col 自分の = count(ジョブ where 発信 = this.発信 at this.時刻)\n  col 済み = count(ジョブ where 終了 is not empty at this.時刻)\n"
            + "  col 最初 = first(ジョブ at this.時刻).開始\n  col 最後 = last(ジョブ where 発信 = this.発信 at this.時刻).開始\n  col 遅い = largest(ジョブ at this.時刻, 開始).開始\n"
            + "pair ジョブ from app\n  by 発信\n  start 開始 = 内容 = \"start\"\n  end 終了 = 内容 = \"end\"\n", string.Join("\n", lines) + "\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var jobs = wb.FindTable("ジョブ")!;
        Assert.True(jobs.RowCount > 50);
        var (began, ended, who2) = (Column(wb, "ジョブ", "開始"), Column(wb, "ジョブ", "終了"), Column(wb, "ジョブ", "発信"));
        var starts = began.Where(b => b.Length > 0).Order(StringComparer.Ordinal).ToArray();
        // (One that did not end: until the next of its writer begins, and with none, the next of the pair. §11.292.)
        string? Next(int job) => Enumerable.Range(0, began.Length).Where(j => who2[j] == who2[job] && string.CompareOrdinal(began[j], began[job]) > 0).Select(j => began[j]).Order(StringComparer.Ordinal).FirstOrDefault()
            ?? starts.FirstOrDefault(s => string.CompareOrdinal(s, began[job]) > 0);
        bool In(int job, string time) => began[job].Length > 0 && string.CompareOrdinal(began[job], time) <= 0
            && (ended[job].Length > 0 ? string.CompareOrdinal(time, ended[job]) <= 0 : Next(job) is not { } next || string.CompareOrdinal(time, next) < 0);
        var (times, writers) = (Column(wb, "app", "時刻"), Column(wb, "app", "発信"));
        for (int r = 0; r < times.Length; r++)
        {
            var of = Enumerable.Range(0, jobs.RowCount).Where(j => In(j, times[r])).ToList();
            var own = of.Where(j => who2[j] == writers[r]).ToList();
            Assert.Equal(of.Count.ToString(), Cell(wb, "app", r, "中"));
            Assert.Equal(own.Count.ToString(), Cell(wb, "app", r, "自分の"));
            Assert.Equal(of.Count(j => ended[j].Length > 0).ToString(), Cell(wb, "app", r, "済み"));
            Assert.Equal(of.Count == 0 ? "" : began[of[0]], Cell(wb, "app", r, "最初"));
            Assert.Equal(own.Count == 0 ? "" : began[own[^1]], Cell(wb, "app", r, "最後"));
            // (With `sort`, each row of the pair is asked: the same rows.)
            Assert.Equal(of.Count == 0 ? "" : of.Max(j => began[j]), Cell(wb, "app", r, "遅い"));
        }
    }
}
