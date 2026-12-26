using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 55th trial (DESIGN.md §11.281): the time after a row of a pair was over until its next begins (`after ROW to
/// next`), a claim that holds of any row where a start may be meant (SR282), a name for the pivot a question's answer
/// ends with (`as NAME`), and the same rows asked for by a condition written out again (SR283).
/// </summary>
public class FiftyFifthTimeTests
{
    static Workbook Calc(string log, string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), log, new UTF8Encoding(false));
        return new Workbook(book, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n");

    // Job 1 runs from 10:00:00 to 10:00:10, job 2 begins at 10:01:00 and does not end, job 3 runs from 10:02:00 to
    // 10:02:10. A timeout is written while job 1 runs, after it ended, while job 2 runs, and after job 3.
    const string Jobs = "2026-12-01 10:00:00 [Job] start 1\n2026-12-01 10:00:05 [Studio] timeout 0\n2026-12-01 10:00:10 [Job] end 1\n"
        + "2026-12-01 10:00:20 [Studio] timeout 0\n2026-12-01 10:01:00 [Job] start 2\n2026-12-01 10:01:30 [Studio] timeout 0\n"
        + "2026-12-01 10:02:00 [Job] start 3\n2026-12-01 10:02:10 [Job] end 3\n2026-12-01 10:02:30 [Studio] timeout 0\n";

    const string JobsBook = "table app from \"app.log\"\n  format \"{時刻:datetime} [{発信}] {動作} {番号}\"\n"
        + "pair ジョブ from app\n  by 番号\n  time 時刻\n  start 開始 = 動作 = \"start\"\n  end 終了 = 動作 = \"end\"\n"
        + "  col 中 = count(app where 動作 = \"timeout\" during this)\n"
        + "  col 後 = count(app where 動作 = \"timeout\" after this to next)\n"
        + "  col 通し = count(app where 動作 = \"timeout\" during this to next)\n";

    // "A timeout while the job ran" and "a timeout after it had ended, before the next" stood in one column, `during
    // this to next`: the time until the next begins is the row's own time and then the rest, and the rest has its words.
    [Fact]
    public void After_a_row_of_a_pair_until_its_next_begins()
    {
        var wb = Calc(Jobs, JobsBook
            + "check all(ジョブ, 中 + 後 = 通し)\n"
            + "check first(ジョブ where 番号 = 1).中 = 1\ncheck first(ジョブ where 番号 = 1).後 = 1\n"
            // (One that did not end lasts until the next begins: nothing is after it and before the next.)
            + "check first(ジョブ where 番号 = 2).中 = 1\ncheck first(ジョブ where 番号 = 2).後 = 0\n"
            // (The last: with no next, all that came after it.)
            + "check first(ジョブ where 番号 = 3).中 = 0\ncheck first(ジョブ where 番号 = 3).後 = 1\n");
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity != Severity.Info));
        Assert.All(wb.Checks, c => Assert.True(c.Passed));
        // In a question, of a row by a name.
        Assert.Contains("app.log:4", Asked(wb, "app show 動作, at where 動作 = \"timeout\" after first(ジョブ where 番号 = 1) to next"));
        Assert.Contains("1 of 9 rows", Asked(wb, "app show 動作, at where 動作 = \"timeout\" after first(ジョブ where 番号 = 1) to next"));
        // What is left out, and what does not go with it, is said with how it is written.
        Assert.Contains("after `after ROW to`, `next`", Asked(wb, "count(app after first(ジョブ) to 終了)"));
        Assert.Contains("no `within` in it", Asked(wb, "count(app after first(ジョブ) within 1min to next)"));
    }

    // Svc beats every 30 s from 10:00:00 and again from 16:00:00; Studio comes up 20 s before each (and writes one
    // more line a minute after its second start).
    static string Beats()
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

    const string BeatsBook = "table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ:level}] [{発信}] [{版}] {内容}\"\n  sort 時刻\n"
        + "pivot 起動 from app\n  where 発信 = \"Studio\"\n  rows runs(時刻 gap 10min where 発信 = \"Studio\")\n  col 開始 = min(時刻)\n";

    // "The service came up within a minute of each start of Studio" was checked as "some line of the service is
    // within the minute", which holds wherever the service was writing at all, and got its ✓: twice, the handbook's
    // word on this very claim read both times. Said, where the rows looked among come closer than the while.
    [Fact]
    public void A_claim_that_holds_of_any_row_where_a_start_may_be_meant_is_told()
    {
        const string weak = "all(起動, any(app where 発信 = \"Svc\" after this.開始 within 1min))";
        var wb = Calc(Beats(), BeatsBook + $"check {weak}\n");
        Assert.True(Assert.Single(wb.Checks).Passed);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR282");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("`any(app where 発信 = \"Svc\" after this.開始 within 1min)` holds wherever those rows of 'app' were being written at all: they come 30s apart as a rule, closer than the 1min it looks within", said.Message);
        Assert.Contains("`and runStart(時刻 gap usual)`", said.Message);
        // In a page, of the claim there.
        var page = Calc(Beats(), BeatsBook + $"page 所見\n  Studio の起動のあと 1 分以内にサービスが上がる {{{{ check {weak} }}}}。\n");
        // (Its sign is not the ✓ of a claim borne out, while that is said: beside a ✓ the finding was passed over. r57.)
        Assert.Equal(Telling.Less, wb.Checks[0].Tells);
        Assert.Contains("サービスが上がる ✓?。", page.Embed($"サービスが上がる {{{{ check {weak} }}}}。"));
        Assert.DoesNotContain("✓", CsvExport.Page(page, page.Decl.Pages[0]));
        Assert.StartsWith("a text's claim may say less than its sentence: `any(app where", Assert.Single(page.QuoteFindings(), d => d.Code == "SR282").Message);
        // By its name, the sign of the book's check.
        var named = Calc(Beats(), BeatsBook + $"check 起動 \"起動の直後\" {weak}\npage 所見\n  上がる {{{{ check 起動 }}}}。\n");
        Assert.Contains("上がる ✓?。", named.Embed("上がる {{ check 起動 }}。"));
        // (For a reader, no sign at all, as of one that holds.)
        Assert.Contains("上がる。", named.EmbedForReaders("上がる {{ check 起動 }}。"));
        // With the start said, and of a line named by its words, the rows are far apart: nothing to tell.
        foreach (var strong in new[] { "発信 = \"Svc\" and runStart(時刻 gap usual by 発信)", "内容 has \"beat 0 ok\"" })
        {
            var so = Calc(Beats(), BeatsBook + $"check all(起動, any(app where {strong} after this.開始 within 1min))\n");
            Assert.True(Assert.Single(so.Checks).Passed);
            Assert.Equal(Telling.All, so.Checks[0].Tells);
            Assert.DoesNotContain(so.Diagnostics, d => d.Code == "SR282");
        }
        // Nor of a while shorter than they are apart, nor of a time that is neither end of the row that asks.
        Assert.DoesNotContain(Calc(Beats(), BeatsBook + "check all(起動, any(app where 発信 = \"Svc\" after this.開始 within 25s))\n").Diagnostics, d => d.Code == "SR282");
        Assert.DoesNotContain(Calc(Beats(), BeatsBook + "check all(起動, any(app where 発信 = \"Svc\" after this.開始 + 5min within 1min))\n").Diagnostics, d => d.Code == "SR282");
        // One that does not hold is said as that alone.
        Assert.DoesNotContain(Calc(Beats(), BeatsBook + "check all(起動, any(app where 発信 = \"Svc\" before this.開始 within 1min))\n").Diagnostics, d => d.Code == "SR282");
    }

    // The pivot an answer ends with was named of its table and keys, and named again by hand in the book.
    [Fact]
    public void A_question_names_the_pivot_its_answer_ends_with()
    {
        var wb = Calc(Beats(), BeatsBook);
        string answer = Asked(wb, "app show 最初 = min(時刻), 件数 = count() by 発信, runs(時刻 gap usual) sort 最初 as 走り");
        Assert.Contains("In the book, as a pivot:\n  pivot 走り from app\n    rows 発信, runs(時刻 gap usual)\n    col 最初 = min(時刻)\n    col 件数 = count()\n    sort 最初", answer);
        // As it stands, it is read.
        string pivot = string.Join("\n", answer[(answer.IndexOf("  pivot 走り", StringComparison.Ordinal))..].Split('\n').Select(l => l[2..])) + "\n";
        var with = Calc(Beats(), BeatsBook + pivot);
        Assert.Empty(with.Diagnostics.Where(d => d.Severity != Severity.Info));
        Assert.Contains("走り: 3 of 3 rows", Asked(with, "走り"));
        // Without a name, as it was; a name the book has, and none, are said.
        Assert.Contains("  pivot app_by_発信 from app", Asked(wb, "app show count() by 発信"));
        Assert.Contains("the book has a '起動' already", Asked(wb, "app show count() by 発信 as 起動"));
        Assert.Contains("after `as`, the name the pivot is to have in the book", Asked(wb, "app show count() by 発信 as"));
    }

    // One condition was written out for a count and again for the days it was on; a copy changed alone is two numbers
    // of one sentence about different rows.
    [Fact]
    public void The_same_rows_asked_for_again_by_a_condition_written_out_are_told()
    {
        var wb = Calc(Beats(), BeatsBook + "page 所見\n  ライセンスの行は {{ count(app where 内容 has all (\"no\", \"license\")) }} 行、"
            + "{{ countDistinct(app.時刻.date where 内容 has all (\"no\", \"license\")) }} 日。\n\n  最初は {{ first(app where 内容 has all (\"no\", \"license\") after first(起動)).at }}。\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR283");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("`app where 内容 has all (\"no\", \"license\")` is written out 3 times (lines 9, 11)", said.Message);
        Assert.Contains("`subset NAME where 内容 has all (\"no\", \"license\")`, and say `app where NAME`", said.Message);
        // Named, it is written once. And a condition of a pivot's rows written twice is told as a table's (DESIGN.md §11.469).
        var named = Calc(Beats(), "table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ:level}] [{発信}] [{版}] {内容}\"\n  sort 時刻\n  col 無免許 = 内容 has all (\"no\", \"license\")\n"
            + "pivot 起動 from app\n  where 発信 = \"Studio\"\n  rows runs(時刻 gap 10min where 発信 = \"Studio\")\n  col 開始 = min(時刻)\n"
            + "page 所見\n  {{ count(app where 無免許) }} 行、{{ countDistinct(app.時刻.date where 無免許) }} 日。{{ count(起動 where 開始 > 2026-12-01) }} と {{ count(起動 where 開始 > 2026-12-01) }}。\n");
        Assert.Contains("`起動 where 開始 > 2026-12-01` is written out 2 times (line 10): a copy changed alone asks for other rows. Name the rows under '起動', `subset NAME where 開始 > 2026-12-01`",
            Assert.Single(named.Diagnostics, d => d.Code == "SR283").Message);
    }
}
