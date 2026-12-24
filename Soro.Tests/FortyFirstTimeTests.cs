using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 41st trial (DESIGN.md §11.170): the rows between two rows asked by their names, a place where a moment is
/// asked, the time of a row of a pair until the next begins, a length of time typed in a page.
/// </summary>
public class FortyFirstTimeTests
{
    // (As FortiethTimeTests has it: Svc on lines 1 to 40 and 72 to 111, Js on 41 to 70, Tool on 71.)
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
        + "mark 最初のJs = first(app where writer = \"Js\")\nmark 道具 = first(app where writer = \"Tool\")\n"
        + "pair silences from app\n  by writer\n  time time\n  gap 前 to 後 over usual\n  col 長さ = 後 - 前\nmark outage = first(silences where writer = \"Svc\")\n";

    static Workbook Calc(string more = "", string book = Book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log(), new UTF8Encoding(false));
        return new Workbook(book + more, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n");

    // `robot show 時刻, 内容 after 再起動 before 起動失敗` was "unexpected 'after'", and the times of the two rows were
    // copied from an answer into the condition.
    [Fact]
    public void The_rows_of_a_question_are_said_after_and_before_a_row_as_those_of_an_aggregate_are()
    {
        var wb = Calc();
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity != Severity.Info));
        // After one row and before another (neither among them): with columns, with a condition, in either order.
        Assert.StartsWith("app: 29 of 111 rows\n", Asked(wb, "app show time, writer after 最初のJs before 道具"));
        Assert.StartsWith("app: 29 of 111 rows\n", Asked(wb, "app after 最初のJs before 道具"));
        Assert.StartsWith("app: 29 of 111 rows\n", Asked(wb, "app before 道具 where writer = \"Js\" after 最初のJs show time"));
        Assert.StartsWith("app: 1 of 111 rows\n", Asked(wb, "app where writer = \"Js\" after 最初のJs within 1min"));
        Assert.StartsWith("app: 2 of 40 rows the question keeps (`top 2`), of 111\n", Asked(wb, "app after 道具 sort time top 2"));
        // The same rows as the aggregate's.
        Assert.Contains("=> 29", Asked(wb, "count(app after 最初のJs before 道具)"));
        // Of a question that groups, and of the rows about a moment.
        Assert.Matches(@"Svc\s+40", Asked(wb, "app show count() after 道具 by writer"));
        Assert.DoesNotContain("`where` after `by`", Asked(wb, "app show count() after 道具 by writer"));
        Assert.StartsWith("app where after 最初のJs: 1 rows within 30s of 1 moments", Asked(wb, "app after 最初のJs around 道具.time within 30s"));
        // As the question is read, so a `where` is written, of a question and under a table of the book: at its end.
        Assert.StartsWith("app: 29 of 111 rows\n", Asked(wb, "app where writer = \"Js\" after 最初のJs before 道具"));
        Assert.Contains("    where writer != \"Svc\" during outage\n", Asked(wb, "app show count() where writer != \"Svc\" during outage by writer"));
        // (Looked at before the book is read, as the MCP server does: a mark is no column that is missing.)
        Assert.Null(Workbook.UnknownNames(Book, "app where writer = \"Js\" after 最初のJs before 道具"));
        Assert.Null(Workbook.UnknownNames(Book, "app where writer = \"Js\" after \"app.log:40\""));
        Assert.Contains("no column '発進'", Workbook.UnknownNames(Book, "app where 発進 = \"Js\" after 最初のJs"));
        var kept = Calc("table 後 from app\n  where writer = \"Js\" after 最初のJs\ntable 間 from app\n  where after 最初のJs before 道具\n");
        Assert.Empty(kept.Diagnostics.Where(d => d.Severity != Severity.Info));
        Assert.Equal(29, kept.FindTable("後")!.RowCount);
        Assert.Equal(29, kept.FindTable("間")!.RowCount);
        // During a row of a pair; and until the next of the pair begins (here there is none: to the end).
        // (A silence is between its two lines, neither of them in it: the 31 rows of the others. DESIGN.md §11.275.)
        Assert.StartsWith("app: 31 of 111 rows\n", Asked(wb, "app during outage"));
        Assert.StartsWith("app: 31 of 111 rows\n", Asked(wb, "app where writer != \"Svc\" during outage"));
        Assert.StartsWith("app: 71 of 111 rows\n", Asked(wb, "app during outage to next"));
        Assert.Contains("=> 71", Asked(wb, "count(app during outage to next)"));
        Assert.Contains("`during ROW to OTHER` (from the one to the other, both of it)", Asked(wb, "count(app after outage to 道具)"));
        // In a page.
        var page = wb.Embed("{{ count(app after 最初のJs before 道具) }} 行: {{ app show writer after 最初のJs before 道具 top 1 }}");
        Assert.DoesNotContain("⚠", page);
        Assert.StartsWith("29 行", page);
    }

    // A column called `before` or `after` is a column still.
    [Fact]
    public void A_column_called_before_is_no_clause()
    {
        const string book = "table t\n  key k\n  col before : number\n  col after : number\n  - a, 1, 2\n  - b, 3, 2\n";
        var wb = new Workbook(book, TestDirs.New());
        Assert.StartsWith("t: 1 of 2 rows\n", Asked(wb, "t where before < after"));
        Assert.StartsWith("t: 1 of 2 rows\n", Asked(wb, "t show before, after where after > before"));
        Assert.StartsWith("t: 1 of 2 rows\n", Asked(wb, "t where after - before > 0"));
        Assert.StartsWith("t: 2 of 2 rows\n", Asked(wb, "t show after sort before desc"));
    }

    // The overview said a silence was "from … at app.log:40 to … at app.log:72", and `around app.log:40` was
    // "unexpected character ':'": the time beside the place was copied by hand. A place is a text, in quotes, in a
    // question as in a formula (DESIGN.md §11.321); bare, it is told so.
    [Fact]
    public void A_place_is_taken_where_a_moment_is_asked()
    {
        var wb = Calc();
        Assert.Contains("a place is written in quotes, as a text: \"app.log:71\"", Asked(wb, "app around app.log:71 within 30s"));
        Assert.StartsWith("app: 1 rows within 30s of 1 moments", Asked(wb, "app around \"app.log:71\" within 30s"));
        Assert.StartsWith("app: 2 rows within 20s of 2 moments", Asked(wb, "app around \"app.log:71\", 2026-12-01 16:00:00 within 20s"));
        Assert.StartsWith("app: 40 of 111 rows\n", Asked(wb, "app after \"app.log:71\""));
        Assert.StartsWith("app: 31 of 111 rows\n", Asked(wb, "app after \"app.log:40\" before \"app.log:72\""));
        Assert.Contains("=> 30", Asked(wb, "count(app where writer = \"Js\" after \"app.log:40\")"));
        // A place of no row is said; a time of day is a time.
        Assert.Contains("no row of 'app' is at app.log:999", Asked(wb, "app around \"app.log:999\" within 30s"));
        Assert.Contains("no row of 'app' is at app.log:999", Asked(wb, "app after \"app.log:999\""));
    }

    // `[{操作}]? [{要求ID}]?` named tags by their place, of tags that say what they are (`robot-request-id=…`); and a
    // draft of logs some of which write their zone left the zone for its reader to add.
    [Fact]
    public void A_tag_is_read_by_what_it_begins_with_and_a_draft_says_the_zone_of_logs_that_write_none()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.log"),
            "2026-12-01 10:00:00 [INFO] [Svc] [req=0001] [Op.Run] did 1\n2026-12-01 10:00:01 [INFO] [Svc] [Op.Run] did 2\n2026-12-01 10:00:02 [INFO] [Svc] did 3\n", new UTF8Encoding(false));
        const string book = "table t from \"t.log\"\n  format \"{time:datetime} [{level:level}] [{writer}] [req={要求}]? [{操作}]? {message}\"\n";
        var wb = new Workbook(book, dir);
        Assert.Empty(wb.Diagnostics);
        Assert.Matches(@"0001\s+Op\.Run\s+did 1\s+t\.log:1\n\s+Op\.Run\s+did 2\s+t\.log:2\n\s+did 3\s+t\.log:3", Asked(wb, "t show 要求, 操作, message"));

        // A folder: one log writes its zone and a tag of a key on some lines, the other neither.
        var logs = TestDirs.New();
        var svc = new StringBuilder();
        for (int i = 0; i < 30; i++) svc.Append($"2026-12-01T10:00:{i:00}.0000000+09:00 => [INFO] [Svc]{(i % 2 == 0 ? $" [Op.Run] [req={i:x4}]" : "")} did {i}\n");
        File.WriteAllText(Path.Combine(logs, "Svc.log"), svc.ToString(), new UTF8Encoding(false));
        var app = new StringBuilder();
        for (int i = 0; i < 30; i++) app.Append($"2026-12-01 10:01:{i:00} [INFO] started {i}\n");
        File.WriteAllText(Path.Combine(logs, "app.txt"), app.ToString(), new UTF8Encoding(false));
        var said = Inspector.Describe(logs).Replace("\r\n", "\n");
        Assert.Contains("[{writer}] [{tag2}]? [req={req}]? {message}\"", said);
        // (Which of them writes it; the files were written now, and their lines say another day: nothing tells the clock of the others. §11.296.)
        Assert.Matches(@"\ntable all from [^\n]+\n  zone \+09:00\n  // '\w+' writes the zone of its times \(\+09:00\) and the others none: those are taken to be of the same clock, which nothing here tells", said);
        Assert.DoesNotContain("col req?", said);
        Assert.Contains("with no error", said);
    }

    // "Studio を開いた 21 秒後" was 46 seconds: the counts and the times of the page were said, and its lengths were not.
    [Fact]
    public void A_length_of_time_typed_in_a_page_is_said()
    {
        static List<Diagnostic> Typed(string line) => [.. Calc($"page findings\n  {line}\n").Diagnostics.Where(d => d.Code == "SR268")];
        var said = Assert.Single(Typed("Studio を開いた 21 秒後に起動し、約 5 分止まり、約40秒ごとに書く。19s 後、2 hours。"));
        Assert.Equal(Severity.Info, said.Severity);
        Assert.StartsWith("5 numbers are typed in the page 'findings'", said.Message);
        Assert.Contains("`21`, `5`, `40`, `19s`, `2`)", said.Message);
        Assert.Contains("{{ later.time - earlier.time }}", said.Message);
        // Quoted, between backticks, a time of day, a name: none.
        Assert.Empty(Typed("{{ outage.後 - outage.time }} 後。`30 秒` で時間切れ。10:56:00 に。Robot5s。"));
        // The number a formula of the page is written with, told to its reader: what was asked, not what was found.
        // Of that number alone; another beside it is said. (§11.279.)
        Assert.Empty(Typed("再開の前後 30 秒の行は {{ count(app around outage.後 within 30s) }} 行。"));
        Assert.Contains(": `45`)", Assert.Single(Typed("前後 30 秒、その 45 秒後。{{ count(app around outage.後 within 30s) }}")).Message);
        Assert.Single(Typed("前後 30 秒。{{ \"30s\" }} {{ x30s }}"));
    }
}
