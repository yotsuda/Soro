using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 71st trial (DESIGN.md §11.315): an overview of a table of several sources keeps its claim of one source's own
/// table (`pivot 稼働 from app where 発信 = …`, not `from 全体 where 元 = "app" and …`), and an aggregate written as
/// largest is (`max(T where C, COLUMN)`) is told how it is written.
/// </summary>
public class SeventyFirstTimeTests
{
    const string Tables = "table app from \"app.log\"\n  format \"{time:datetime} [{level:level}] [{writer}] [{版}] {message}\"\n  sort time\n\n"
        + "table other from \"other.log\"\n  format \"{time:datetime} [{level:level}] [{writer}] [{版}] {message}\"\n\n";

    static string Logs()
    {
        var sb = new StringBuilder();
        var at = new DateTime(2026, 12, 1, 10, 0, 0);
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.0.0] beat {i} ok\n");
        for (int i = 0; i < 200; i++) sb.Append($"{at.AddMinutes(25).AddSeconds(43 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Js] [1.0.0] System.TimeoutException: Connect timed out.\n");
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddHours(6).AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.1.0] beat {40 + i} ok\n");
        sb.Append($"{at.AddHours(6).AddMinutes(5):yyyy-MM-dd HH:mm:ss} [INFO] [Js] [1.0.0] connected\n");
        for (int i = 0; i < 200; i++) sb.Append($"{at.AddHours(6).AddMinutes(30).AddSeconds(43 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Js] [1.0.0] System.TimeoutException: Connect timed out.\n");
        return sb.ToString();
    }

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Logs(), new UTF8Encoding(false));
        var at = new DateTime(2026, 12, 1, 10, 1, 0);
        File.WriteAllText(Path.Combine(dir, "other.log"), string.Concat(Enumerable.Range(0, 5).Select(i => $"{at.AddSeconds(i):yyyy-MM-dd HH:mm:ss} [INFO] [Other] [2.0.0] hello {i}\n")), new UTF8Encoding(false));
        return dir;
    }

    static string Claim(string said)
    {
        var lines = said.Replace("\r\n", "\n").Split('\n');
        int from = Array.FindIndex(lines, l => l.StartsWith("pivot active from ")), to = Array.FindIndex(lines, l => l.StartsWith("check sum(active.meanwhile) = 0"));
        Assert.True(from > 0 && to > from, said);
        return string.Join("\n", lines[from..(to + 1)]);
    }

    // r71's book had `pivot … from 全体 where 元 = "robot" and 発信 = …` from the overview beside its own `from robot where
    // 発信 = …`: the same rows, two ways.
    [Fact]
    public void An_overview_of_several_sources_keeps_its_claim_of_the_source_s_own_table()
    {
        var dir = Dir();
        string union = "table all from app, other\n  col 元 = source()\n  sort time\n";
        var wb = new Workbook(Tables + union, dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        string block = Claim((wb.Query("all overview") ?? "").Replace("\r\n", "\n"));
        Assert.StartsWith("pivot active from app\n  where writer = \"Svc\"\n  rows runs(time gap usual where writer = \"Svc\")\n", block);
        Assert.Contains("count(app where writer = \"Js\" and shape(firstLine(message)) = \"System.TimeoutException: Connect timed out.\" during this)", block);
        Assert.DoesNotContain("元", block);
        var kept = new Workbook(Tables + union + "\n" + block + "\n", dir);
        Assert.Empty(kept.Diagnostics.Where(d => d.Severity != Severity.Info));
        Assert.Equal(2, kept.FindTable("active")!.RowCount);
        Assert.True(Assert.Single(kept.Checks).Passed);

        // What the table of them all makes of 内容 for app is not app's own 内容: said of the table of them all, as before.
        string mapped = "table all from app, other\n  col 元 = source()\n  col message\n    of app = firstLine(message)\n  sort time\n";
        var other = new Workbook(Tables + mapped, dir);
        Assert.Empty(other.Diagnostics.Where(d => d.Severity == Severity.Error));
        string theirs = Claim((other.Query("all overview") ?? "").Replace("\r\n", "\n"));
        Assert.StartsWith("pivot active from all\n  where 元 = \"app\" and writer = \"Svc\"\n", theirs);
    }

    // r71: "`largest(T where C, 列)` read best; may `max(T where C, 列)` be said too?" It is one way, the column first.
    [Fact]
    public void An_aggregate_written_as_largest_is_says_how_it_is_written()
    {
        var max = Assert.Throws<Soro.Syntax.SyntaxException>(() => Soro.Syntax.ExprParser.Parse("countDistinct(studio where 不通, time.date)"));
        Assert.Contains("countDistinct(studio.time.date where …)", max.Message);
        var count = Assert.Throws<Soro.Syntax.SyntaxException>(() => Soro.Syntax.ExprParser.Parse("count(studio where 不通, time)"));
        Assert.Contains("count(studio where …)", count.Message);
        // As they are written, they read.
        Soro.Syntax.ExprParser.Parse("max(studio.time where 不通)");
        Soro.Syntax.ExprParser.Parse("largest(silences where 不通, 長さ)");
        Soro.Syntax.ExprParser.Parse("percentile(ms where 不通, 95%)");
    }
}
