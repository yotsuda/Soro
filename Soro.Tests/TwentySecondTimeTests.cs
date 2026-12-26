using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 22nd session that used Soro on a log found (DESIGN.md §11.133): no question was refused, and three things
/// came to another answer than was meant without a word (the first row of a table of files written over the same
/// hours; the first error after a job, however long after; the days of a question in the order of their counts).
/// </summary>
public class TwentySecondTimeTests
{
    const string Format = "  format \"{時刻:datetime} => [{重さ:level}] [{発信}] [{版}] {内容}\"\n";

    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return dir;
    }

    const string Robot =
        "2026-12-01 10:00:00 => [INFO] [Svc] [25.9.0] start\n"
        + "2026-12-01 10:00:10 => [INFO] [Svc] [25.9.0] beat Duration:00:00:01 trace 14290ms\n"
        + "2026-12-01 10:00:20 => [INFO] [Js] [1.0] Connect timed out\n"
        + "2026-12-01 10:00:30 => [ERROR] [Svc] [25.9.0] Unsuccessful HTTP response 429 return from POST https://x/api/12345\n"
        + "2026-12-02 12:00:00 => [INFO] [Svc] [25.9.0] start\n"
        + "2026-12-02 12:00:10 => [WARN] [Svc] [25.10.0] Status code: 503 for id 77\n"
        + "2026-12-03 12:00:20 => [INFO] [Js] [1.0] Connect timed out\n"
        + "2026-12-03 12:05:34.250 => [INFO] [Svc] [25.10.0] stop\n";

    static Workbook Calc(string more = "") => new("table robot from \"Robot.log\"\n" + Format + more, Dir(("Robot.log", Robot)));
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();

    // ---- what came to another answer without a word ----

    [Fact]
    public void Files_written_over_the_same_hours_are_said_not_to_be_in_the_order_of_time()
    {
        // Two files of one day, each in its own order: read one after the other, the second begins before the first ended.
        var dir = Dir(("d_App.log", "2026-12-01 10:00:00 => [INFO] [A] [1] a1\n2026-12-01 10:10:00 => [INFO] [A] [1] a2\n"),
            ("d_App.Project.log", "2026-12-01 10:05:00 => [INFO] [P] [1] p1\n2026-12-01 10:15:00 => [INFO] [P] [1] p2\n"));
        // (Files named one by one: they are read in the order the book writes them in. Those a pattern finds are put
        // together by time, and there is nothing to say: DESIGN.md §11.139, §11.152.)
        const string book = "table app from \"d_App.log\", \"d_App.Project.log\"\n" + Format;
        var wb = new Workbook(book, dir);
        // (`first(studio where 時刻 >= 2026-12-10)` gave a row of 14:15:20, where one of 14:13:41 was: the sentence beside it said "just after".)
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR261");
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.Contains("the rows of 'app' are not in the order of their times: 1 row is earlier than the row before it (at d_App.Project.log:1, after d_App.log:2): its 2 files are read one after another, and some were written over the same hours.", said.Message);
        Assert.Contains("write `sort 時刻` under the table", said.Message);
        Assert.Contains("=> \"a2\"", Asked(wb, "first(app where 時刻 > 2026-12-01 10:02:00).内容"));
        // As it says: in the order of time, and nothing more to say.
        var sorted = new Workbook(book + "  sort 時刻\n", dir);
        Assert.DoesNotContain(sorted.Diagnostics, d => d.Code == "SR261");
        Assert.Contains("=> \"p1\"", Asked(sorted, "first(app where 時刻 > 2026-12-01 10:02:00).内容"));
        // But a column of the sorted table that goes by the row before or after is calculated in the order of the
        // files (DESIGN.md §11.47): beside rows shown in the order of time, `next` was of the next line of the file,
        // and the warning went away with the `sort` it asked for. Said, with where such a column goes by the order shown.
        var beside = new Workbook(book + "  sort 時刻\n  col 次 = next(内容)\n", dir);
        Assert.Equal("a2", beside.Format(beside.GetCell(beside.FindTable("app")!, 0, beside.FindTable("app")!.Find("次")!)));
        var still = Assert.Single(beside.Diagnostics, d => d.Code == "SR261");
        Assert.Contains("The table is sorted, but its column '次' is calculated in the order of the files", still.Message);
        Assert.Contains("write it in a table made from this one, `table NAME from app`", still.Message);
        var made = new Workbook(book + "  sort 時刻\ntable 順 from app\n  col 次 = next(内容)\n", dir);
        Assert.DoesNotContain(made.Diagnostics, d => d.Code == "SR261");
        Assert.Equal("p1", made.Format(made.GetCell(made.FindTable("順")!, 0, made.FindTable("順")!.Find("次")!)));
        // Files written one after another, and a file whose own lines are not in order (two threads): as their writer wrote them.
        Assert.DoesNotContain(new Workbook(book, Dir(("d_App.log", "2026-12-01 10:00:00 => [INFO] [A] [1] a1\n"), ("d_App.2.log", "2026-12-01 10:05:00 => [INFO] [P] [1] p1\n"))).Diagnostics, d => d.Code == "SR261");
        Assert.DoesNotContain(new Workbook(book, Dir(("d_App.log", "2026-12-01 10:00:01 => [INFO] [A] [1] a1\n2026-12-01 10:00:00 => [INFO] [A] [1] a2\n"))).Diagnostics, d => d.Code == "SR261");
    }

    [Fact]
    public void The_first_row_after_another_within_a_while_and_a_column_that_holds_the_row()
    {
        var wb = Calc("table 始まり from robot\n  where 内容 = \"start\"\n  col 次 = first(robot where 重さ >= \"Warn\" after this.時刻 within 20s)\n  col 次まで = 次.時刻 - 時刻\n  col 場所 = 次.at\n  col 前 = last(robot where 内容 has \"Connect\" before this.時刻 within 1h).at\nmark 警告 = first(robot where 重さ = \"Warn\")\n");
        NoErrors(wb);
        // (The first error after a job was one of sixteen minutes later, of nothing to do with it.)
        Assert.Equal(["", "Robot.log:6"], [Cell(wb, "始まり", 0, "場所"), Cell(wb, "始まり", 1, "場所")]);
        Assert.Equal(["", "0:00:10"], [Cell(wb, "始まり", 0, "次まで"), Cell(wb, "始まり", 1, "次まで")]);
        Assert.Equal(["", ""], [Cell(wb, "始まり", 0, "前"), Cell(wb, "始まり", 1, "前")]);
        Assert.Contains("=> \"Robot.log:4\"", Asked(wb, "first(robot where 重さ >= \"Warn\" after 2026-12-01 10:00:00 within 40s).at"));
        Assert.Contains("`within` takes a length of time", Asked(wb, "first(robot after 2026-12-01 10:00:00 within 3).at"));
        // (The row was looked for three times, for its time, its text and its place: a column holds it, and says where it is.)
        Assert.Equal(["", "Robot.log:6"], [Cell(wb, "始まり", 0, "次"), Cell(wb, "始まり", 1, "次")]);
        Assert.Contains("mark 警告 = Robot.log:6 of robot\n", TextReport.Render(wb).Replace("\r\n", "\n"));
        // No row found is no row: empty, equal to empty, and how long until it is empty too, straight or through a column
        // or a value that holds it. (A difference, not a sum: that begins somewhere, and where is said.)
        Assert.Contains("=> true", Asked(wb, "first(robot where 重さ = \"Fatal\") is empty"));
        Assert.Contains("=> empty", Asked(wb, "first(robot where 重さ = \"Fatal\").時刻 - 警告.時刻"));
        var none = Calc("value 致命 = first(robot where 重さ = \"Fatal\")\nvalue まで = 致命.時刻 - 2026-12-01 10:00:00\n");
        Assert.DoesNotContain(none.Diagnostics, d => d.Code == "SR301");
        // A cell of the data that names a row and is empty is an empty cell: said, as ever.
        var named = new Workbook("table 役割\n  key 名\n  col 単価 : int\n  - 設計, 100\ntable 明細\n  col 品\n  col 役 : 役割\n  col 差 = 役.単価 - 10\n  - a, 設計\n  - b, \n", TestDirs.New());
        Assert.Contains(named.Diagnostics, d => d.Code == "SR301" && d.Message.Contains("役.単価"));
    }

    [Fact]
    public void Groups_by_a_day_are_listed_in_the_order_of_the_days()
    {
        var wb = Calc();
        // (12-01 has 4 rows, 12-02 and 12-03 two each: by how many, the days of a page stood out of their order.)
        var days = Asked(wb, "robot show n = count() by 日 = 時刻.date");
        Assert.StartsWith("robot show n = count() by 日 = 時刻.date — 3 groups, in the order of 日\n", days);
        Assert.Matches(@"2026-12-01\s+4\n\s+2026-12-02\s+2\n\s+2026-12-03\s+2\n", days);
        Assert.Contains("    sort 日\n", days + "\n");
        Assert.Equal("| 日 | n |\n|---|---:|\n| 2026-12-01 | 4 |\n| 2026-12-02 | 2 |\n| 2026-12-03 | 2 |", wb.Embed("{{ robot show n = count() by 日 = 時刻.date }}").Replace("\r\n", "\n"));
        // Runs of rows, as they came; with `top`, the largest are asked for; another key first, by how many as before.
        Assert.Contains("in the order of 区間", Asked(wb, "robot show n = count() by 区間 = runs(時刻 gap 1h)"));
        Assert.Contains("the 1 with the largest n", Asked(wb, "robot show n = count() by 日 = 時刻.date top 1"));
        Assert.Contains("the largest n first", Asked(wb, "robot show n = count() by 発信, 日 = 時刻.date"));
    }

    // ---- what is read with less trouble ----

    // (It was said before the answer of a question, §11.133, and read past; in a book's mark it was said nowhere. Now a
    // number at an end of what is looked for is found whole: Soro-Lab r54, DESIGN.md §11.280.)
    [Fact]
    public void Digits_looked_for_are_a_number_of_their_own_not_the_middle_of_a_longer_one()
    {
        var wb = Calc();
        // (`has any ("429", "WebSocketException", …)`: 182 rows, most of them a 429 inside an id or a time.)
        string anywhere = Asked(wb, "count(robot where 内容 has any (\"429\", \"timed out\"))");
        Assert.DoesNotContain("within a longer number", anywhere);
        Assert.Equal(Asked(wb, "count(robot where 内容 has word \"429\" or 内容 has \"timed out\")").Split("=> ")[^1], anywhere.Split("=> ")[^1]);
        Assert.Contains("=> 2", Asked(wb, "count(robot where 内容 has word any (\"429\", \"503\"))"));
        // The digits anywhere, when that is meant, are a pattern's.
        Assert.Contains("=> 4", Asked(wb, "count(robot where match(内容, \"429|timed out\") is not empty)"));
    }

    [Theory]
    [InlineData("Duration 14290ms", "429", false)]
    [InlineData("took 00:00:00.4291234", "429", false)]
    [InlineData("HTTP response 429", "429", true)]
    [InlineData("status=429;", "429", true)]
    [InlineData("HTTP429", "429", false)]
    [InlineData("trace 12d3885f553cf44d2bbdeb1c429c9f3c", "429", false)]
    [InlineData("took 429ms", "429", false)]
    [InlineData("took 429ms", "429ms", true)]
    [InlineData("エラー429が発生", "429", true)]
    [InlineData("hr=0x80070005", "80070005", true)]
    [InlineData("id 10x80070005", "80070005", false)]
    [InlineData("status_429", "429", true)]
    [InlineData("win-x64 build", "x64", true)]
    [InlineData("x64bit", "x64", true)]
    [InlineData("Win32Exception", "Win32", true)]
    [InlineData("password=hunter2secret", "hunter2", true)]
    [InlineData("Win32Exception", "32", false)]
    [InlineData("took 1429ms", "429ms", false)]
    [InlineData("v25.10.19 started", "v25.10.1", false)]
    [InlineData("v25.10.1 started", "v25.10.1", true)]
    [InlineData("error 5 of 12", "error 5", true)]
    [InlineData("error 50 of 12", "error 5", false)]
    [InlineData("port 8080 and 80", "80", true)]
    [InlineData("abc", "", true)]
    public void A_number_at_an_end_of_what_is_looked_for_is_found_whole(string text, string part, bool found) =>
        Assert.Equal(found, Workbook.HasText(text, part));

    [Fact]
    public void The_shape_of_a_text_keeps_the_status_an_answer_of_HTTP_came_with()
    {
        // (`Unsuccessful HTTP response 429 return…` came to `response 9`, and a table of errors did not say which.)
        Assert.Equal("Unsuccessful HTTP response 429 return from POST https://x/api/<n>", Workbook.Shape("Unsuccessful HTTP response 429 return from POST https://x/api/12345"));
        Assert.Equal("Status code: 503 for id <n>", Workbook.Shape("Status code: 503 for id 77"));
        Assert.Equal("status=200 in <n>ms, HTTP 404, code <n>, Status:<n> rows", Workbook.Shape("status=200 in 41ms, HTTP 404, code 12, Status:1234 rows"));
        Assert.Equal("took <n> ms, <n> responses", Workbook.Shape("took 429 ms, 3 responses"));
    }

    [Fact]
    public void A_table_a_text_quotes_says_times_and_lengths_as_its_sentences_do()
    {
        var wb = Calc("book\n  times \"MM-dd HH:mm\"\ntable 始まり from robot\n  where 内容 = \"start\"\n  col 終了まで = last(robot).時刻 - 時刻\n");
        NoErrors(wb);
        // (A sentence said `19s` and `12-11 10:58:14`, the table under it `0:00:18.867` and `2026-12-11 10:58:14.211`.)
        Assert.Equal("| 時刻 | 終了まで |\n|---|---|\n| 12-01 10:00 | 2d 2h |\n| 12-02 12:00 | 1d |", wb.Embed("{{ 始まり show 時刻, 終了まで }}").Replace("\r\n", "\n"));
        Assert.Contains("| 12-01 10:00 | 12-03 12:05 | 2d 2h |", wb.Embed("{{ robot show 最初 = min(時刻), 最後 = max(時刻), 間 = max(時刻) - min(時刻) }}"));
        Assert.Contains("| Svc | 12-03 12:05 |", wb.Embed("{{ robot show 最後 = max(時刻) by 発信 }}"));
        // A question is answered as ever: to the thousandth.
        Assert.Contains("2026-12-03 12:05:34.250", Asked(wb, "robot show 最後 = max(時刻) by 発信"));
    }

    // ---- how much a written book is answered with ----

    [Fact]
    public void A_book_changed_names_the_tables_that_are_as_before_and_a_wide_table_of_files_is_given_by_its_columns()
    {
        string wide = string.Join(",", Enumerable.Range(1, 14).Select(i => $"c{i}")) + "\n" + string.Join(",", Enumerable.Range(1, 14)) + "\n";
        var dir = Dir(("Robot.log", Robot), ("wide.csv", wide));
        string path = Path.Combine(dir, "book.soro");
        var first = BookWriter.Propose(path, "table robot from \"Robot.log\"\n" + Format + "table w from \"wide.csv\"\npivot p from robot\n  rows 発信\n  col n = count()\npage 所見\n  {{ count(robot) }} rows\n", null);
        Assert.True(first.Written, first.Message);
        // (Three rows of twenty-three columns side by side are read by nobody.)
        Assert.Contains("table w: 1 rows from wide.csv\n  columns: c1, c2,", first.Message.Replace("\r\n", "\n"));
        Assert.DoesNotMatch(@"table w: 1 rows from wide\.csv\n\s+c1\s+c2", first.Message.Replace("\r\n", "\n"));
        // (A word changed in a page came back with sixty lines: every table, by its columns.)
        var word = BookWriter.Propose(path, null, [new TextEdit("{{ count(robot) }} rows", "{{ count(robot) }} lines")]);
        string said = word.Message.Replace("\r\n", "\n");
        Assert.Contains("No table changed: they are named, not given again (soro_readBook gives them).", said);
        Assert.Contains("\n3 tables as before (soro_readBook gives them): robot, w, p\n", said);
        Assert.DoesNotContain("table robot", said);
        Assert.DoesNotContain("columns:", said);
        Assert.Contains("  | 8 lines", said);
        // One changed: that one with its rows, the others named.
        var pivot = BookWriter.Propose(path, null, [new TextEdit("  col n = count()", "  col n = count()\n  col 最後 = max(時刻)")]).Message.Replace("\r\n", "\n");
        Assert.Contains("\n2 tables as before (soro_readBook gives them): robot, w\n", pivot);
        Assert.Contains("pivot p: 2 rows from robot", pivot);
    }
}