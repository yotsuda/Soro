using System.Text;

namespace Soro.Tests;

/// <summary>
/// `TABLE overview`: what a log is looked at for first, in one answer (DESIGN.md §11.145): who wrote and when, how
/// often each writes and where it was silent for long against that, how grave, the commonest kinds of row.
/// </summary>
public class OverviewTests
{
    // A service that writes every 30 seconds, of two versions with six hours between them; a client that writes only
    // while the service is away; and a few rows of another writer.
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

    const string Book = "table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ:level}] [{発信}] [{版}] {内容}\"\n  sort 時刻\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log(), new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    // (As the MCP server asks: the question is checked before the book is read, and its names against the book.)
    static string Asked(Workbook wb, string question, string book = Book) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n");

    [Fact]
    public void An_overview_says_who_wrote_how_often_and_where_each_was_silent()
    {
        var said = Asked(Calc(), "app overview");
        Assert.StartsWith("app: 111 rows from 2026-12-01 10:00:00 to 2026-12-01 16:19:30 (6h 20min), by 時刻.", said);
        // Who wrote, and when: by the columns of a few values, each version of each writer a row.
        Assert.Contains("## Who wrote, and when (by 発信, 版)", said);
        Assert.Matches(@"Svc\s+1\.1\.0\s+2026-12-01 16:00:00\s+2026-12-01 16:19:30\s+40\n", said);
        // How often, of a writer whatever its version: the service writes every 30 seconds, and was silent once, from its
        // last row of one version to its first of the next, with where the two rows are written.
        Assert.Matches(@"\n  Svc\s+80\s+30s\s+1\s+5h 41min\s+to the end\n", said);
        Assert.Matches(@"\n  Js\s+30\s+43s\s+0\s+43s\s+2026-12-01 10:45:47 \(5h 34min before the end\)\n", said);
        Assert.Contains("  Svc: 5h 41min (usual 30s), from 2026-12-01 10:19:30 at app.log:40 to 2026-12-01 16:00:00 at app.log:72", said);
        // (A writer of too few rows has no usual time: it is among who wrote, and not here.)
        Assert.DoesNotMatch(@"\n  Tool\s+1\s", said);
        // How grave, with the word that the levels are the writer's; and the commonest kinds, by the shape of the first line.
        Assert.Contains("## How grave (by 重さ): the levels are what the writer chose", said);
        Assert.Matches(@"Svc\s+beat <n> ok\s+80\n", said);
        Assert.Matches(@"Js\s+System\.TimeoutException: Connect timed out\.\s+30\n", said);
        Assert.Contains("failed to load '<path>'", said);
        Assert.Contains("Next: the rows about a silence or a change, `app around TIME within 30s`", said);
        // The parts are questions as they would be asked, without what they give to copy into the book.
        Assert.DoesNotContain("In the book", said);
    }

    [Fact]
    public void An_overview_is_of_a_table_of_rows_at_moments_and_shows_nothing_a_table_masks()
    {
        var wb = Calc("  mask 内容\npivot p from app\n  rows 発信\n  col n = count()\ntable 数 \n  col a : int\n  - 1\n");
        var masked = Asked(wb, "app overview");
        Assert.DoesNotContain("beat", masked);
        Assert.DoesNotContain("commonest kinds", masked);
        Assert.Contains("## How often each writes", masked);
        Assert.Contains("'p' is a pivot, a summary already", Asked(wb, "p overview"));
        Assert.Contains("'数' has no column of times", Asked(wb, "数 overview"));
    }
}