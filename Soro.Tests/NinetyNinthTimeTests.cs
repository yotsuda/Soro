using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 99th trial (DESIGN.md §11.363): a product's setup logs, a file to each run. `after this` of a table read from
/// several files read the time of another row (a row is named by the table's name, and the files' table that works out
/// the columns had its rows in another order). Of the very time of a line it is after or before, the rows of its own file
/// are told by their lines. `(T where C).COLUMN` within an aggregate is refused for its own `where`. A claim that fails
/// says how many beside the sentence, and the rest in the finding.
/// </summary>
public class NinetyNinthTimeTests
{
    static string Logs(params (string Name, (string At, string Said)[] Lines)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, lines) in files)
            File.WriteAllText(Path.Combine(dir, name), string.Concat(lines.Select(l => $"2026-12-01 10:00:{l.At} {l.Said}\r\n")));
        return dir;
    }

    const string Read = "table logs from \"*.log\"\n  format \"{時刻:datetime yyyy-MM-dd HH:mm:ss.fff} {発信}: {内容}\"\n  col 元 = file()\n";

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ")[^1].Trim().Split('\n')[0].Trim();

    // Two files over the same seconds: the table's rows in the order of their times, the files' table in theirs.
    static string Apart() => Logs(
        ("a.log", [("00.000", "X: check"), ("01.000", "Y: done"), ("10.000", "X: check"), ("20.000", "X: check"), ("21.000", "Y: done")]),
        ("b.log", [("00.000", "X: check"), ("02.000", "Y: done"), ("30.000", "X: check"), ("31.000", "Y: done")]));

    // r99: `subset 窓 where … any(logs where … after this within 5s same 元)` kept 4 rows of 244; the question with the same
    // formula, and `after this.時刻`, 244.
    [Fact]
    public void After_this_of_a_table_of_several_files_is_after_that_row()
    {
        var wb = new Workbook(Read
            + "  col 行 = any(logs where 内容 = \"done\" after this within 5s same 元)\n"
            + "  col 時 = any(logs where 内容 = \"done\" after this.時刻 within 5s same 元)\n"
            + "  col 次 = first(logs where 内容 = \"done\" after this).at\n"
            + "  subset 窓 where 内容 = \"check\" and any(logs where 内容 = \"done\" after this within 5s same 元)\n", Apart());
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        Assert.Equal("4", Answer(wb, "count(logs where 行)"));
        Assert.Equal("0", Answer(wb, "count(logs where 行 != 時)"));
        Assert.Equal("4", Answer(wb, "count(窓)"));
        Assert.Equal("4", Answer(wb, "count(logs where 内容 = \"check\" and any(logs where 内容 = \"done\" after this within 5s same 元))"));
        Assert.Equal("\"a.log:5\"", Answer(wb, "logs[\"a.log:3\"].次"));
        Assert.Equal("\"a.log:2\"", Answer(wb, "logs[\"b.log:1\"].次"));
        Assert.Equal("\"b.log:2\"", Answer(wb, "logs[\"a.log:2\"].次"));
    }

    // Three lines of a.log written in one millisecond, and two of b.log in it too.
    static string Tied() => Logs(
        ("a.log", [("00.418", "X: hresult = 0"), ("00.418", "X: copy failed"), ("00.418", "X: after it"), ("05.000", "X: hresult = 0"), ("05.500", "X: copy failed")]),
        ("b.log", [("00.418", "Y: hresult = 0"), ("00.418", "Y: other")]));

    // r99: `before this within 1s` left out the line just before, of the same millisecond, and the claim failed of 9 rows
    // of 30; `around this.時刻 before 1s after 0s` takes the lines after it too.
    [Fact]
    public void Of_the_very_time_of_a_line_the_lines_of_its_file_are_before_or_after_it()
    {
        var wb = new Workbook(Read
            + "  col 直前 = any(logs where 内容 = \"hresult = 0\" before this within 1s same 元)\n"
            + "  col 直前件 = count(logs where 内容 = \"hresult = 0\" before this within 1s)\n"
            + "  col 後 = count(logs after this)\n"
            + "  col 後同じ = count(logs where 元 = this.元 after this)\n"
            + "  col 次 = first(logs after this).at\n"
            + "  col 前 = last(logs before this).at\n"
            + "mark 失敗 = first(logs where 内容 = \"copy failed\")\n", Tied());
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        Assert.Equal("true", Answer(wb, "all(logs where 内容 = \"copy failed\", 直前)"));
        Assert.Equal("1", Answer(wb, "logs[\"a.log:2\"].直前件"));
        Assert.Equal("1", Answer(wb, "logs[\"b.log:2\"].直前件"));
        Assert.Equal("false", Answer(wb, "logs[\"a.log:1\"].直前"));
        // After the first line of a.log: its two lines of that millisecond and the two later; not b.log's of it.
        Assert.Equal("4", Answer(wb, "logs[\"a.log:1\"].後"));
        Assert.Equal("4", Answer(wb, "logs[\"a.log:1\"].後同じ"));
        Assert.Equal("3", Answer(wb, "logs[\"b.log:1\"].後"));
        Assert.Equal("0", Answer(wb, "logs[\"b.log:2\"].後同じ"));
        Assert.Equal("\"a.log:3\"", Answer(wb, "logs[\"a.log:2\"].次"));
        Assert.Equal("\"a.log:2\"", Answer(wb, "logs[\"a.log:3\"].前"));
        Assert.Equal("\"a.log:4\"", Answer(wb, "logs[\"b.log:2\"].次"));
        // Of a mark, the same; `at` is every row of its time.
        Assert.Equal("3", Answer(wb, "count(logs after 失敗)"));
        Assert.Equal("1", Answer(wb, "count(logs before 失敗)"));
        Assert.Equal("5", Answer(wb, "count(logs at 失敗)"));
        // Of a time, `after this.時刻`: later than it, every file alike.
        Assert.Equal("2", Answer(wb, "count(logs after 失敗.時刻)"));
        // SR289: what is left out is of the other file alone.
        var asked = wb.Query("count(logs where 内容 = \"hresult = 0\" before 失敗 within 1s)");
        Assert.Contains("=> 1", asked);
        Assert.Contains("leaves out 1 row of 'logs'", asked);
        Assert.Contains("written in other files at the very time of '失敗'", asked);
    }

    // `any(logs where … before this within 1s same 元)`, as the guide writes it, went over the rows of the file for each row
    // that asked: 16,000 rows took 8 seconds. Found by the time over the whole table, and the rows of its file kept of
    // those: the same answers as the condition says it with `元 = this.元`, of one column and of two, and of the rows of
    // the same second.
    [Fact]
    public void By_a_column_with_a_time_is_found_by_the_time_and_the_same_answers()
    {
        var dir = TestDirs.New();
        string[] said = ["X: check", "Y: done", "V: fail", "X: hresult = 0", "W: other"];
        for (int f = 0; f < 3; f++)
            File.WriteAllText(Path.Combine(dir, $"f{f}.log"), string.Concat(Enumerable.Range(0, 300).Select(i =>
                $"{new DateTime(2027, 1, 1).AddSeconds(i / 4):yyyy-MM-dd HH:mm:ss.fff} {said[(i * 3 + f) % 5]}\n")));
        var wb = new Workbook("table logs from \"*.log\"\n  format \"{時刻:datetime yyyy-MM-dd HH:mm:ss.fff} {発信}: {内容}\"\n  col 元 = file()\n"
            + "  col a1 = any(logs where 発信 = \"X\" before this within 1s same 元)\n"
            + "  col a2 = any(logs where 発信 = \"X\" and 元 = this.元 before this within 1s)\n"
            + "  col b1 = count(logs where 発信 = \"Y\" after this within 2s same 元, 発信)\n"
            + "  col b2 = count(logs where 発信 = \"Y\" and 元 = this.元 and 発信 = this.発信 after this within 2s)\n"
            + "  col c1 = count(logs where 内容 has \"o\" after this.時刻 within 1s same 元)\n"
            + "  col c2 = count(logs where 内容 has \"o\" and 元 = this.元 after this.時刻 within 1s)\n", dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        foreach (var (one, other) in new[] { ("a1", "a2"), ("b1", "b2"), ("c1", "c2") })
            Assert.Equal("0", Answer(wb, $"count(logs where {one} != {other})"));
        Assert.NotEqual("0", Answer(wb, "count(logs where a1)"));
        Assert.NotEqual("0", Answer(wb, "sum(logs.b1)"));
    }

    // r99: `only((実行 where 種類 = "StandaloneUpdate").コピー失敗)` and `only(実行.コピー失敗 where …)` both read, and which to
    // write was left in doubt.
    [Fact]
    public void Within_an_aggregate_the_condition_is_written_after_the_column()
    {
        var wb = new Workbook(Read + "value 種類数 = countDistinct((logs where 発信 = \"X\").内容)\n", Tied());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR111");
        Assert.Contains("countDistinct(logs.内容 where 発信 = \"X\")", said.Message);
        var written = new Workbook(Read + "value 種類数 = countDistinct(logs.内容 where 発信 = \"X\")\n", Tied());
        Assert.Empty(written.Diagnostics.Where(d => d.Severity == Severity.Error));
        Assert.Equal("3", Answer(written, "種類数"));
        // `around` takes the rows a condition keeps so still: no aggregate there has a `where` of its own.
        Assert.Equal("5", Answer(written, "count(logs around (logs where 発信 = \"Y\").時刻 within 1s)"));
    }

    // r99: "✗ (not so of 15 rows, the first at …)" stood in the middle of a Japanese sentence.
    [Fact]
    public void A_claim_that_fails_says_how_many_beside_it_and_the_rest_in_the_finding()
    {
        var wb = new Workbook("page 所見\n  どれも済んだ {{ check all(logs, 内容 = \"done\") }}。数は {{ check count(logs where 内容 = \"check\") = 0 }}。\n\n" + Read, Apart());
        Assert.Equal("どれも済んだ ✗ (5 rows)。数は ✗ (5)。", wb.Embed("どれも済んだ {{ check all(logs, 内容 = \"done\") }}。数は {{ check count(logs where 内容 = \"check\") = 0 }}。").Trim());
        var findings = wb.QuoteFindings().Where(d => d.Code == "SR264").Select(d => d.Message).ToList();
        Assert.Contains(findings, m => m.Contains("not so of 5 rows, the first at a.log:1"));
        Assert.Contains(findings, m => m.Contains("count(logs where 内容 = \"check\") is 5; the first at a.log:1"));
    }
}
