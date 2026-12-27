using System.Text;
using Soro.Mcp;

namespace Soro.Tests;

/// <summary>
/// What the 21st session that used Soro on a log found (DESIGN.md §11.131): a page of findings still had numbers typed
/// by hand, for the trouble of quoting them; and what was said at every answer was read past.
/// </summary>
public class TwentyFirstTimeTests
{
    const string Robot =
        "2026-12-01 10:00:00 => [INFO] [Svc] [25.9.0] start\n"
        + "2026-12-01 10:00:10 => [INFO] [Svc] [25.9.0] beat Duration:00:00:01\n"
        + "2026-12-01 10:00:20 => [INFO] [Js] [1.0] Connect timed out\n"
        + "2026-12-01 10:00:30 => [ERROR] [Svc] [25.9.0] beat Duration:00:00:03\n"
        + "2026-12-01 12:00:00 => [INFO] [Svc] [25.9.0] start\n"
        + "2026-12-01 12:00:10 => [WARN] [Svc] [25.10.0] beat Duration:00:00:02\n"
        + "2026-12-01 12:00:20 => [INFO] [Js] [1.0] Connect timed out\n"
        + "2026-12-01 12:05:34.075 => [INFO] [Svc] [25.10.0] stop\n";

    const string Book = "table robot from \"Robot.log\"\n  format \"{time:datetime} => [{level:level}] [{writer}] [{版}] {message}\"\n";

    static string Dir(string log = Robot)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Robot.log"), log, new UTF8Encoding(false));
        return dir;
    }

    static Workbook Calc(string more = "", string? dir = null) => new(Book + more, dir ?? Dir());
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();

    // ---- what came next ----

    [Fact]
    public void The_first_row_after_a_row_or_a_time_and_the_last_before_it()
    {
        // (As `… and 時刻 > 印.時刻` it was long enough that the row was looked for by eye, and its line typed.)
        var wb = Calc("mark 警告 = first(robot where level = \"Warn\")\nvalue 終わりまで = first(robot where message = \"stop\" after 警告).time - 警告.time\n"
            + "pivot writer別 from robot\n  rows writer\n  col began = min(time)\n  col 次の誤り = first(robot where level >= \"Warn\" after this.began).time - began\n  col 前 = last(robot before this.began).at\n");
        NoErrors(wb);
        Assert.Contains("=> 0:05:24.075", Asked(wb, "終わりまで"));
        Assert.Contains("=> \"Robot.log:7\"", Asked(wb, "first(robot after 警告).at"));
        Assert.Contains("=> \"Robot.log:4\"", Asked(wb, "last(robot where level = \"Error\" before 警告).at"));
        Assert.Contains("=> empty", Asked(wb, "first(robot where level = \"Fatal\" after 警告).at"));
        // After a time, of a column of the pivot the formula stands in; the row itself is not after itself.
        Assert.Equal(["0:00:30", "0:00:10"], [Cell(wb, "writer別", 0, "次の誤り"), Cell(wb, "writer別", 1, "次の誤り")]);
        Assert.Equal(["", "Robot.log:2"], [Cell(wb, "writer別", 0, "前"), Cell(wb, "writer別", 1, "前")]);
        // Both, and what it is not said of.
        Assert.Contains("=> \"Robot.log:5\"", Asked(wb, "first(robot where message = \"start\" after 2026-12-01 10:00:05 before 警告).at"));
        Assert.Contains("takes a row of a table with times, or a time", Asked(wb, "first(robot after 3).at"));
        Assert.Contains("has no column of times to tell `after` by", Asked(new Workbook("table t\n  col a\n  - x\nvalue v = first(t after 2026-12-01 10:00:05).a\n", TestDirs.New()), "v"));
    }

    // ---- what is begun and ended ----

    const string Jobs =
        "{\"timeStamp\":\"2026-12-01T10:00:00\",\"level\":\"Information\",\"message\":\"p started\",\"jobId\":\"a\",\"initiatedBy\":\"Studio\"}\n"
        + "{\"timeStamp\":\"2026-12-01T10:00:01\",\"level\":\"Information\",\"message\":\"working\",\"jobId\":\"a\"}\n"
        + "{\"timeStamp\":\"2026-12-01T10:00:03\",\"level\":\"Information\",\"message\":\"p ended\",\"jobId\":\"a\",\"totalSeconds\":3}\n"
        + "{\"timeStamp\":\"2026-12-01T10:01:00\",\"level\":\"Information\",\"message\":\"p started\",\"jobId\":\"b\",\"initiatedBy\":\"Studio\"}\n"
        + "{\"timeStamp\":\"2026-12-01T10:02:00\",\"level\":\"Information\",\"message\":\"p started\",\"jobId\":\"c\",\"initiatedBy\":\"Studio\"}\n"
        + "{\"timeStamp\":\"2026-12-01T10:02:07\",\"level\":\"Error\",\"message\":\"p ended\",\"jobId\":\"c\",\"totalSeconds\":7}\n";

    [Fact]
    public void What_a_log_begins_and_ends_is_said_with_the_lines_that_pair_them_and_they_do()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "run.jsonl"), Jobs, new UTF8Encoding(false));
        // (Three sessions running wrote a pivot by the id with a count of its ends, and a table of those with none; then
        // typed the times of those into `around` by hand. Now a block of its own, `pair`, given to copy as a `format`
        // is. DESIGN.md §11.132, §11.135.)
        var said = Inspector.Describe(Path.Combine(dir, "run.jsonl")).Replace("\r\n", "\n");
        Assert.Contains("Its rows begin and end something: a row with initiatedBy begins, a row with totalSeconds ends, and jobId joins the two (3 begun in this file, 1 of them not ended).", said);
        const string pair = "  by jobId\n  time timeStamp\n  start began = initiatedBy is not empty\n  end ended = totalSeconds is not empty\n  col took = ended - began\n";
        Assert.Contains("pair <begun> from <name>\n" + pair, said);
        // As it says: each beginning with its end and how long it took; what is not ended; and what came next, of each.
        var wb = new Workbook("table sessions from \"run.jsonl\"\npair ジョブ from sessions\n" + pair + "  col 次の誤り = first(sessions where level = \"Error\" after this.timeStamp).jobId\n  col 前 = last(sessions where initiatedBy is not empty before this.timeStamp).jobId\n", dir);
        NoErrors(wb);
        Assert.Equal(["0:00:03", "", "0:00:07"], Enumerable.Range(0, 3).Select(r => Cell(wb, "ジョブ", r, "took")));
        Assert.Matches(@"^ジョブ: 1 of 3 rows\n.*\n\s+b\s+2026-12-01 10:01:00", Asked(wb, "ジョブ show jobId, began where ended is empty"));
        // (What a row is after is its own time, though the rows looked through have a column of that name too: found
        // once for all of them, every row was told the same.)
        Assert.Equal(["c", "c", "c"], Enumerable.Range(0, 3).Select(r => Cell(wb, "ジョブ", r, "次の誤り")));
        Assert.Equal(["", "a", "b"], Enumerable.Range(0, 3).Select(r => Cell(wb, "ジョブ", r, "前")));
        Assert.Contains("2 rows within 10s of 1 moments", Asked(wb, "sessions where jobId = \"c\" around 2026-12-01 10:02:00 within 10s"));
        Assert.Contains("of 3 moments", Asked(wb, "sessions around ジョブ.timeStamp within 10s"));
        // The same of a log written as text, as the guide writes it: an id read from the line, used again by a later pair.
        var app = Dir("2026-12-01 10:00:00 => [INFO] [Svc] [1.0] start req=a\n2026-12-01 10:00:05 => [INFO] [Svc] [1.0] end req=a\n2026-12-01 10:01:00 => [INFO] [Svc] [1.0] start req=b\n"
            + "2026-12-01 10:02:00 => [INFO] [Svc] [1.0] start req=a\n2026-12-01 10:02:09 => [INFO] [Svc] [1.0] end req=a\n");
        var text = Calc("  col 要求 = match(message, \"req=(\\w+)\")\n  col ended = if(message has \"start\", next(time where message has \"end\" by 要求), empty)\ntable 要求ごと from robot\n  where message has \"start\"\n  col took = if(ended is empty, empty, ended - time)\n", app);
        NoErrors(text);
        Assert.Equal(["0:00:05", "", "0:00:09"], Enumerable.Range(0, 3).Select(r => Cell(text, "要求ごと", r, "took")));
        Assert.Matches(@"0:00:09\s+Robot\.log:4$", Asked(text, "要求ごと show 要求, took, at sort took desc top 1"));
        // No pair, nothing said: a log none of whose columns only some rows fill, and one whose ends come before their beginnings.
        File.WriteAllText(Path.Combine(dir, "plain.jsonl"), Jobs.Replace(",\"initiatedBy\":\"Studio\"", "").Replace(",\"totalSeconds\":3", "").Replace(",\"totalSeconds\":7", ""), new UTF8Encoding(false));
        Assert.DoesNotContain("begin and end", Inspector.Describe(Path.Combine(dir, "plain.jsonl")));
        File.WriteAllText(Path.Combine(dir, "odd.jsonl"), string.Join("\n", Jobs.TrimEnd('\n').Split('\n').Reverse()) + "\n", new UTF8Encoding(false));
        Assert.DoesNotContain("begin and end", Inspector.Describe(Path.Combine(dir, "odd.jsonl")));
    }

    // ---- what a text says of a time and of a length of time ----

    [Fact]
    public void A_length_of_time_quoted_alone_is_said_by_its_two_largest_parts_and_a_time_as_the_book_says()
    {
        foreach (var (ticks, said) in new[] { ("0:00:00.041", "41ms"), ("0:00:31.378", "31s"), ("0:00:59.6", "1min"), ("0:05:24.075", "5min 24s"), ("2:05:10", "2h 5min"), ("23:59:40", "1d"), ("6.13:56:10", "6d 14h"), ("-0:05:24", "-5min 24s") })
            Assert.Equal(said, Workbook.SpanSaid(TimeSpan.Parse(ticks, System.Globalization.CultureInfo.InvariantCulture)));
        var wb = Calc("mark 警告 = first(robot where level = \"Warn\")\nvalue 終わりまで = first(robot where message = \"stop\" after 警告).time - 警告.time\n");
        // (`0:05:24.075` in every sentence of a page of twenty quotes: left so, or typed by hand instead.)
        Assert.Equal("stopped 5min 24s later, at 2026-12-01 12:05:34.075", wb.Embed("stopped {{ 終わりまで }} later, at {{ last(robot).time }}"));
        Assert.Equal("exactly 0:05:24.075", wb.Embed("exactly {{ text(終わりまで, \"h\\:mm\\:ss\\.fff\") }}"));
        // How the book writes its times, said once at the margin; `text` says another for one quote. In a table, as ever.
        var timed = Calc("book\n  times \"MM-dd HH:mm:ss\"\nmark 警告 = first(robot where level = \"Warn\")\n");
        NoErrors(timed);
        Assert.Equal("at 12-01 12:00:10 (12:00)", timed.Embed("at {{ 警告.time }} ({{ text(警告.time, \"HH:mm\") }})"));
        Assert.Contains("| 12-01 12:00:10 |", timed.Embed("{{ robot show time where level = \"Warn\" }}"));
        Assert.Contains(Calc("book\n  times \"MM-dd\"\n  times \"HH\"\n").Diagnostics, d => d.Message.Contains("`times` is said once"));
        Assert.Contains(Calc("book\n  times MM-dd\n").Diagnostics, d => d.Message.Contains("times \"MM-dd HH:mm:ss\""));
    }

    [Fact]
    public void A_time_of_day_typed_in_a_page_is_said()
    {
        var wb = Calc("mark 警告 = first(robot where level = \"Warn\")\npage findings\n  # 12-01 のfindings\n  The warning came at {{ 警告.time }} (`12:00:10`), 30 秒 after 10:56:00.\n\n  It went on until 12:05:34 and 12:05:40.\n");
        // (Five numbers and times typed in a page, of three sessions each: the quote was more trouble than the number.)
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR260");
        Assert.Equal((Severity.Info, 6), (said.Severity, said.Line));
        Assert.StartsWith("3 times of day are typed in the page 'findings' (lines 6, 8: `10:56:00`, `12:05:34`, `12:05:40`): typed, a time does not follow the data.", said.Message);
        Assert.DoesNotContain(Calc("page findings\n  At {{ last(robot).time }}, 3 rows of 1:30.\n").Diagnostics, d => d.Code == "SR260");
    }

    // ---- every day, of each column across ----

    [Fact]
    public void A_day_before_the_first_row_of_a_column_across_is_empty_not_nothing()
    {
        var dir = Dir("2026-12-01 10:00:00 => [INFO] [Svc] [1.0] a\n2026-12-03 10:00:00 => [INFO] [Svc] [1.0] b\n2026-12-03 11:00:00 => [INFO] [Js] [1.0] c\n2026-12-05 11:00:00 => [INFO] [Js] [1.0] d\n");
        var wb = Calc("pivot 日別 from robot\n  rows 日 = time.date every day\n  across writer\n  cell count()\npivot 数 from robot\n  rows 日 = time.date every day\n  col n = count()\n", dir);
        NoErrors(wb);
        // (Js stood at 0 on the days before its log began: "nothing happened", of days nothing is known of. Asked three times.)
        Assert.Equal(["1", "0", "1", "", ""], Enumerable.Range(0, 5).Select(r => Cell(wb, "日別", r, "Svc")));
        Assert.Equal(["", "", "1", "0", "1"], Enumerable.Range(0, 5).Select(r => Cell(wb, "日別", r, "Js")));
        // What is not spread across is as it was: a day without a row is a row of 0.
        Assert.Equal(["1", "0", "2", "0", "1"], Enumerable.Range(0, 5).Select(r => Cell(wb, "数", r, "n")));
        // Written out to Excel as values: a formula says 0 there.
        var excel = new ExcelFormula(wb, x => x.Name, v => v);
        Assert.Throws<NotSupportedException>(() => excel.ForColumn(wb.FindTable("日別")!, wb.FindTable("日別")!.Find("Js")!));
    }

    // ---- what a question says, and how much ----

    [Fact]
    public void A_where_after_by_is_of_the_rows_and_is_said_to_be_read_so()
    {
        var wb = Calc();
        // (Refused, for what it could mean; the groups have `having` now.)
        var after = Asked(wb, "robot show n = count() by writer where level = \"Info\" sort writer");
        Assert.StartsWith("(`where` after `by` is read as a condition of the rows, as before it; a condition of the groups is `having`.)\n", after);
        Assert.EndsWith(Asked(wb, "robot show n = count() where level = \"Info\" by writer sort writer"), after);
        Assert.Matches(@"Js\s+2\n\s+Svc\s+4\n", after);
        // With one before it too, and before `having`; after `having` it is said where it goes.
        Assert.Matches(@"25\.9\.0\s+3\n", Asked(wb, "robot show n = count() where writer = \"Svc\" by 版 where level = \"Info\" having n > 1"));
        Assert.Contains("a `where` is of the rows, and stands before `having`", Asked(wb, "robot show n = count() by writer having n > 1 where level = \"Info\""));
        Assert.Null(Workbook.Unreadable("robot show n = count() by writer where level = \"Info\" having n > 1 sort n"));
    }

    [Fact]
    public void What_is_not_looked_through_is_said_shortly_with_how_to_search_first_lines()
    {
        var dir = Dir("2026-12-01 10:00:00 => [INFO] [Svc] [1.0] head\n" + new string('a', 400) + "\n" + new string('b', 400) + " needle\n");
        File.WriteAllText(Path.Combine(dir, "Other.log"), "2026-12-01 09:00:00 => [INFO] [Ui] [2.0] head\n" + new string('c', 700) + " needle\n", new UTF8Encoding(false));
        var wb = Calc("table other from \"Other.log\"\n  format \"{time:datetime} => [{level:level}] [{writer}] [{版}] {message}\"\ntable 全 from robot, other\n  sort time\n", dir);
        // (Four lines before nine answers of thirteen: each table with where a row of it is read whole.)
        var said = Asked(wb, "count(全 where lower(message) has \"needle\")").Split('\n')[0];
        Assert.Equal("(Not looked through: what stands past the 500 characters a row keeps of the lines under it, in 1 row of robot (robot at \"Robot.log:1\" gives it whole), 1 row of other: the text searched is made of the cell as it is kept. Searched itself, `message has …` or match(message, …), a cell is read whole from its file.)", said);
        Assert.DoesNotContain("Not looked through", Asked(wb, "count(全 where firstLine(message) has \"head\")"));
        // The column searched itself: read whole, found, and nothing to say (DESIGN.md §11.134).
        Assert.Equal("count(全 where message has \"needle\")\n  => 2", Asked(wb, "count(全 where message has \"needle\")"));
    }

    // ---- the tools ----

    [Fact]
    public void A_book_written_is_answered_with_a_few_rows_of_its_files_and_as_many_as_asked_of_what_it_makes()
    {
        var dir = Dir();
        var written = BookWriter.Propose(Path.Combine(dir, "book.soro"), Book + "table 後 from robot\n  where writer = \"Svc\"\npivot 別 from robot\n  rows time\n  col n = count()\n", null, rows: 8);
        Assert.True(written.Written, written.Message);
        string said = written.Message.Replace("\r\n", "\n");
        // (A pivot asked to twelve rows came with twelve lines of each log under it.)
        Assert.Matches(@"table robot: 8 rows from Robot\.log\n(?:.*\n){5}  … 5 more rows\n", said);
        Assert.Matches(@"table 後: 6 rows from robot\n(?:.*\n){4}  … 3 more rows\n", said);
        Assert.DoesNotMatch(@"pivot 別: 8 rows from robot\n(?:.*\n){1,9}  … \d+ more rows", said);
    }

    [Fact]
    public void The_guide_to_tasks_is_read_one_task_at_a_time_and_where_a_book_may_be_written_is_said_with_the_file()
    {
        var all = BookTools.ReadGuide("tasks").Replace("\r\n", "\n");
        var logs = BookTools.ReadGuide("tasks:logs").Replace("\r\n", "\n");
        // (A session that read logs read through budgets and estimates for it.)
        Assert.True(logs.Length < all.Length);
        // (Of logs in three, each one answer: whole it was 55 KB, and went to a file read in pieces, Soro-Lab r48; and the
        // first is short, what a first book needs: r112, DESIGN.md §11.408. Every line is in one of them, and in one only.)
        var (second, later) = (BookTools.ReadGuide("tasks:logs2").Replace("\r\n", "\n"), BookTools.ReadGuide("tasks:logs3").Replace("\r\n", "\n"));
        string[][] parts = [["## Always", "## Logs: what happened", "do not read the others first", "### Where to write"], ["### 1. A table", "### 2. One table", "### 3. Questions"],
            ["### 4. Marks", "### 6. Leave a book", "## Logs: lines that took long", "## Logs: what went wrong for others", "## Presenting what you found"]];
        string[] three = [logs, second, later];
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                foreach (var heading in parts[i])
                    if (i == j) Assert.Contains(heading, three[j]);
                    else Assert.DoesNotContain(heading, three[j]);
        foreach (var part in three) Assert.DoesNotContain("## Budget", part);
        // (The bounds are in letters, and were set when the names of the examples were Japanese: an English name is more letters
        // and no more to read, `message` for 内容. Raised by what the names added, DESIGN.md §11.431: 14,000, 30,000 and 36,000.)
        Assert.True(logs.Length < 15_000 && second.Length < 32_000 && later.Length < 38_500, $"tasks:logs is {logs.Length} characters, tasks:logs2 {second.Length}, tasks:logs3 {later.Length}");
        foreach (var left in new[] { "## Budget", "## An estimate", "## Putting data right" }) Assert.DoesNotContain(left, logs);
        Assert.Contains("## Budget", BookTools.ReadGuide("tasks:budget"));
        Assert.Contains("There is no task 'nothing' in the guide: the tasks are logs, measure, budget, estimate, data, presenting, handing", BookTools.ReadGuide("tasks:nothing"));
        var measure = BookTools.ReadGuide("tasks:measure");
        Assert.Contains("## Measurements", measure);
        Assert.DoesNotContain("## Logs:", measure);

        // The guide to writing is read in two parts, each one answer (`write` whole, 79 KB, went to a file read in pieces):
        // what only logs need is `write:logs`; `write` keeps every heading, so 3.2 is still found where 3.1 ends.

        var write = BookTools.ReadGuide().Replace("\r\n", "\n");
        var ofLogs = BookTools.ReadGuide("write:logs").Replace("\r\n", "\n");
        // (64,000 while the names of its examples were Japanese: see the bounds of the tasks above.)
        // (68,000: by what the grammar took on since, a unit said first, the lines under `book`, a page's title and what
        // is written out with it. DESIGN.md §11.489 to §11.491. The next that is added moves a section out: 6.1.)
        // (64,000 again: 6.1 went to `write:measure`, 7 and 8 to `write:whatif`. §11.500, §11.509.)
        Assert.True(write.Length < 64_000, $"write is {write.Length} characters");
        foreach (var heading in new[] { "### 3.2 ", "### 3.3 ", "### 3.6 ", "### 3.7 ", "### 3.9 ", "### 3.11 " })
        {
            Assert.Contains(heading, write);
            Assert.Contains(heading, ofLogs);
        }
        Assert.Contains("In the part `write:logs`", write);
        Assert.DoesNotContain("pair jobs from sessions", write);
        Assert.Contains("pair jobs from sessions", ofLogs);
        Assert.DoesNotContain("## 4. Types", ofLogs);
        Assert.Contains("### 3.10 `compare`", write);
        Assert.Contains("compare reconciled from invoices with payments", write);
        Assert.Contains("## 9. What Soro refuses to guess", write);
        // `solve`, `scenario` and `test` are a part of their own: `write` keeps the two headings, and its table of the
        // lines says where they are.
        var whatIf = BookTools.ReadGuide("write:whatif").Replace("\r\n", "\n");
        foreach (var heading in new[] { "## 7. Solve", "## 8. Scenarios and tests" })
        {
            Assert.Contains(heading, write);
            Assert.Contains(heading, whatIf);
        }
        Assert.Contains("## 7. Solve\n\nIn the part `write:whatif` (with 7 and 8: what estimates and plans need).", write);
        Assert.Contains("sections 7 and 8 are in `write:whatif`", write);
        Assert.Contains("section 7, the part `write:whatif`", write);
        Assert.DoesNotContain("subject to totalCost", write);
        Assert.DoesNotContain("expect grandTotal", write);
        Assert.Contains("subject to totalCost <= 450万円", whatIf);
        Assert.Contains("expect grandTotal = 100万円", whatIf);
        Assert.DoesNotContain("## 9. What", whatIf);
        Assert.DoesNotContain("### 6.1 ", whatIf);
        Assert.Contains("the part `write:whatif`", BookTools.ReadGuide("tasks:estimate"));
        Assert.StartsWith("There is no part 'write:nothing'", BookTools.ReadGuide("write:nothing"));
    }
}