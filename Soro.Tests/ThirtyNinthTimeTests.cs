using System.Text;

namespace Soro.Tests;

/// <summary>What the 39th trial reported (Soro-Lab r39, DESIGN.md §11.167).</summary>
public class ThirtyNinthTimeTests
{
    // a: begun and ended. b: not ended, c begins after it. d: not ended, the last.
    const string Log = "2026-12-01 10:00:00 [INFO] job a start\n2026-12-01 10:00:06 [WARN] slow\n2026-12-01 10:00:18 [INFO] job a end\n"
        + "2026-12-01 10:05:00 [INFO] job b start\n2026-12-01 10:05:01 [ERROR] failed\n2026-12-01 10:10:24 [INFO] job c start\n2026-12-01 10:10:30 [INFO] job c end\n"
        + "2026-12-01 10:15:00 [INFO] job d start\n2026-12-01 10:20:00 [ERROR] late\n";
    const string Book = "table app from app.log\n  format \"{時刻:datetime} [{重さ}] {内容}\"\n  col 名 = match(内容, \"job (\\w)\")\n"
        + "pair ジョブ from app\n  by 名\n  start 開始 = 内容 ends \"start\"\n  end 終了 = 内容 ends \"end\"\n  col 所要 = 終了 - 開始\n";

    static Workbook Calc(string more = "", string before = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return new Workbook(before + Book + more, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();
    static string Q(Workbook wb, string text) => wb.Embed(text).Replace("\r\n", "\n").Trim();
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];
    static void NoMistake(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => d.Message)));

    [Fact]
    public void During_a_row_of_a_pair_is_to_its_end_and_of_one_not_ended_until_the_next_begins()
    {
        // (A job that did not end was looked about `within 4min`, a guess: "until the next began" was a column and a
        // formula to write, and of the last of them `before` nothing found nothing.)
        var wb = Calc("  col 間のエラー = count(app where 重さ = \"ERROR\" during this)\n  col 間の行 = count(app during this)\n"
            + "table 終わらない from ジョブ\n  where 終了 is empty\n  col 最後 = last(app during this).内容\n"
            + "mark 未完 = first(ジョブ where 終了 is empty)\n");
        NoMistake(wb);
        // To its end, both rows among them; not ended: until the next begins (c), and with none after it, no end (d).
        Assert.Equal(["0", "1", "0", "1"], Column(wb, "ジョブ", "間のエラー"));
        Assert.Equal(["3", "2", "2", "2"], Column(wb, "ジョブ", "間の行"));
        Assert.Equal(["failed", "late"], Column(wb, "終わらない", "最後"));
        // By a row named: a value, a row found where it is asked.
        Assert.Equal("failed", Q(wb, "{{ last(app where 重さ != \"INFO\" during 未完).内容 }}"));
        Assert.Equal("slow", Q(wb, "{{ last(app where 重さ != \"INFO\" during first(ジョブ)).内容 }}"));
        Assert.Contains("=> 1", Asked(wb, "count(app where 重さ = \"ERROR\" during last(ジョブ))"));
        Assert.Contains("=> 1", Asked(wb, "count(app during 未完 where 重さ = \"ERROR\")"));
        // A row not found: no rows, as `after` nothing.
        Assert.Contains("=> 0", Asked(wb, "count(app during first(ジョブ where 名 = \"z\"))"));
    }

    [Fact]
    public void What_during_takes_is_said_and_before_nothing_stays_nothing()
    {
        var wb = Calc("  col 次の開始 = next(開始)\n  col 次のエラー = first(app where 重さ = \"ERROR\" after this.開始 before this.次の開始).内容\n");
        NoMistake(wb);
        // (`before` a row not found finds none: the last row of all would be told of a mark that is not there.)
        Assert.Equal(["", "failed", "", ""], Column(wb, "ジョブ", "次のエラー"));
        Assert.Contains("`during` takes a row of a pair", Asked(wb, "count(app during first(app))"));
        Assert.Contains("a row of 'app', which is no pair", Asked(wb, "count(app during first(app))"));
        Assert.Contains("`during` takes a row of a pair", Asked(wb, "count(app during 2026-12-01 10:05:00)"));
        Assert.Contains("no `within` after it", Asked(wb, "count(app during first(ジョブ) within 2min)"));
    }

    [Fact]
    public void Every_one_and_not_one_are_said_by_all_and_any()
    {
        // ("Both times it started just after Studio was opened" stood on a page with no check: it was a count
        // against nought to put together. DESIGN.md §11.168.)
        var wb = Calc("check 速い \"終わったジョブはどれも 10 秒以内\" all(ジョブ where 終了 is not empty, 所要 < 10s)\n");
        string Is(string asked) => Asked(wb, asked).Split("=> ")[^1];
        Assert.Equal("true", Is("any(app where 重さ = \"ERROR\")"));
        Assert.Equal("false", Is("any(app where 重さ = \"FATAL\")"));
        Assert.Equal("true", Is("not any(app where 重さ = \"FATAL\")"));
        Assert.Equal("true", Is("all(ジョブ where 終了 is not empty, 所要 < 1min)"));
        Assert.Equal("false", Is("all(ジョブ, 終了 is not empty)"));
        // One in the other, of each row: what did not end had an error while it ran; not within two minutes of its start.
        Assert.Equal("true", Is("all(ジョブ where 終了 is empty, any(app where 重さ = \"ERROR\" during this))"));
        Assert.Equal("false", Is("all(ジョブ, any(app where 重さ = \"ERROR\" during this))"));
        Assert.Equal("false", Is("all(ジョブ where 終了 is empty, any(app where 重さ = \"ERROR\" after this.開始 within 2min))"));
        // An `or` before the comma is its own: nothing said of `and` and `or` together.
        var either = Asked(wb, "all(app where 重さ = \"WARN\" or 重さ = \"ERROR\", 内容 is not empty)");
        Assert.EndsWith("=> true", either);
        Assert.DoesNotContain("SR237", either);
        // `has any (…)` is what it was.
        Assert.Equal("2", Is("count(app where 内容 has any (\"slow\", \"late\"))"));
        // A check that does not hold says so (a took 18 seconds).
        // And of how many rows, and where the first is: what the count against nought did not say.
        Assert.EndsWith("does not hold: not so of 1 row, the first at app.log:1", Assert.Single(wb.Diagnostics, d => d.Code == "SR401").Message);
        Assert.Equal("✗ (not so of 1 row, the first at app.log:1)", Q(wb, "{{ check 速い }}"));
        Assert.Equal("✗ (not so of 2 rows, the first at app.log:4)", Q(wb, "{{ check all(ジョブ, 終了 is not empty) }}"));
        Assert.Equal("✓", Q(wb, "{{ check all(ジョブ where 終了 is not empty, 所要 < 1min) }}"));
        Assert.Equal("✗ (any(app where 重さ = \"FATAL\") is false)", Q(wb, "{{ check any(app where 重さ = \"FATAL\") = true }}"));
        Assert.Contains("write all(TABLE where …, CONDITION)", Asked(wb, "all(ジョブ where 終了 is empty)"));
        Assert.Contains("write any(TABLE where …)", Asked(wb, "any()"));
    }

    [Fact]
    public void Of_several_moments_rows_alike_one_after_another_are_given_once_with_how_many()
    {
        // (The first of four moments was twenty rows of one warning, a DLL's name apart, and nothing else of it seen.)
        var dir = TestDirs.New();
        var log = new StringBuilder("2026-12-01 10:00:00 [INFO] begin 1\n");
        for (int i = 0; i < 20; i++) log.Append($"2026-12-01 10:00:01 [WARN] Could not load 'C:\\lib\\dep{i}.dll'\n");
        log.Append("2026-12-01 10:00:02 [ERROR] the one to see\n2026-12-01 11:00:00 [INFO] begin 2\n2026-12-01 11:00:01 [INFO] fine\n");
        File.WriteAllText(Path.Combine(dir, "app.log"), log.ToString(), new UTF8Encoding(false));
        var wb = new Workbook("table app from app.log\n  format \"{時刻:datetime} [{重さ}] {内容}\"\n", dir);
        var said = wb.Query("app around 2026-12-01 10:00:00, 2026-12-01 11:00:00 within 5s", 20).Replace("\r\n", "\n");
        Assert.Contains("rows alike one after another as one", said);
        Assert.Contains("the one to see", said);
        Assert.Contains("dep0.dll", said);
        Assert.DoesNotContain("dep1.dll", said);
        Assert.Contains("(rows alike, one after another, are given by their first: app.log:2 ×20 (Could not load 'C:\\lib\\dep0.dll'))", said);
        // Of a moment whose rows are all given, each as it is.
        var few = wb.Query("app around 2026-12-01 11:00:00, 2026-12-01 12:00:00 within 5s", 20);
        Assert.DoesNotContain("alike", few);
        Assert.Contains("fine", few);
    }

    [Fact]
    public void A_row_of_a_pair_and_of_a_table_made_from_it_is_named_by_its_place_and_told_so()
    {
        // ("A table made from a pair has no key" was reported: its rows are named by where they are written, as the
        // pair's are. What refused `未完[1]` offered a `key`, which a pair does not take, and another log's place.)
        var wb = Calc("table 終わらない from ジョブ\n  where 終了 is empty\n");
        NoMistake(wb);
        Assert.Contains("=> 2026-12-01 10:05:00", Asked(wb, "終わらない[\"app.log:4\"].開始"));
        foreach (var asked in new[] { "終わらない[1].開始", "ジョブ[\"b\"].開始" })
        {
            var said = Asked(wb, asked);
            Assert.Contains("SR211", said);
            Assert.DoesNotContain("add `key`", said);
            Assert.Contains(asked.StartsWith('終') ? "終わらない[\"app.log:4\"]" : "ジョブ[\"app.log:1\"]", said);
        }
        Assert.Contains("add `key` under table app", Asked(wb, "app[1].内容"));
    }
}
