using Soro.Syntax;

namespace Soro.Tests;

/// <summary>What a session that read the logs of a machine with a book asked for, the second time (DESIGN.md §11.101).</summary>
public class LogReadingTests
{
    // Three logs: a robot's (ISO 8601 with an offset, an arrow before the level), one in brackets, one without a zone.
    static string Logs()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Robot.log"), "2026-12-08T18:06:01.4753299+09:00 => [INFO] hello\n2026-12-08T18:06:02.4753299+09:00 => [WARN] world\n   at Foo.Bar()\n   at Foo.Baz()\n2026-12-08T18:06:03.1+09:00 => [Information] again\n");
        File.WriteAllText(Path.Combine(dir, "x_UIAutomation.log"), "[2026-11-11T16:35:40.591][Info] - start\n[2026-11-11T16:35:41.591][Error] - bad\n");
        return dir;
    }

    const string Robot = "table robot from \"Robot.log\"\n  pattern \"^(?<time>\\S+) => \\[(?<level>\\w+)\\] (?<message>.*)$\"\n\n";
    const string Uia = "table uia from \"x_UIAutomation.log\"\n  pattern \"^\\[(?<time>[^\\]]+)\\]\\[(?<level>\\w+)\\] - (?<message>.*)$\"\n\n";

    [Fact]
    public void A_column_of_a_source_that_fails_on_every_row_is_said_once_with_the_source()
    {
        var wb = new Workbook(Robot + Uia + "table all from robot as robot, uia as uia\n  col 日時\n    of robot = datetime(left(time, 19), \"yyyy-MM-ddTHH:mm:ss\")\n    of uia = time\n", Logs());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR303");
        Assert.Equal(("all", "日時"), (said.Table, said.Column));
        Assert.StartsWith("of robot = datetime(left(time, 19)", said.Message);
        Assert.Contains("left needs a text, but 'time' is a date and time", said.Message);
        Assert.EndsWith("[3 rows of robot, first 'Robot.log:1']", said.Message);
    }

    [Fact]
    public void A_log_whose_lines_start_with_an_ISO_time_is_a_log_with_its_columns_read_as_what_they_are()
    {
        var dir = Logs();
        var robot = Inspector.Describe(Path.Combine(dir, "Robot.log"));
        Assert.StartsWith("Robot.log is a text, not rows: its lines begin with a time", robot);
        Assert.Contains("  format \"{time:datetime} => [{level:level}] {message}\"", robot);
        Assert.Contains("// read so, its columns are: time: datetime (2026-12-08 18:06:01.475), level: text, message: text", robot);
        var uia = Inspector.Describe(Path.Combine(dir, "x_UIAutomation.log"));
        Assert.StartsWith("x_UIAutomation.log is a text, not rows", uia);
        Assert.Contains("time: datetime (2026-11-11 16:35:40.591), level: text, message: text", uia);
        // And in the book: what each group is read as, under the table.
        Assert.Contains("  read as: time datetime, level text, message text", TextReport.Render(new Workbook(Robot, dir)));
    }

    [Fact]
    public void A_cell_of_many_lines_is_its_first_in_a_grid_and_whole_below_a_row_alone()
    {
        var wb = new Workbook(Robot, Logs());
        var report = TextReport.Render(wb);
        Assert.Contains("world (+2 lines)", report);
        Assert.DoesNotContain("at Foo.Baz()", report);
        var one = wb.Query("robot where level = \"WARN\"");
        Assert.Contains("world (+2 lines)", one);
        Assert.Contains("  message, whole:\n    world\n       at Foo.Bar()\n       at Foo.Baz()", one.Replace("\r\n", "\n"));
        Assert.Equal(new string('x', TextReport.MostCellWidth - 1) + "…", TextReport.OneLine(new string('x', 500)));
        // No rows asked for: the columns on a line.
        Assert.Contains("table robot: 3 rows from Robot.log\n  read as: time datetime, level text, message text\n  columns: time, level, message\n", TextReport.Render(wb, 0).Replace("\r\n", "\n"));
    }

    [Fact]
    public void A_file_outside_the_books_folder_is_named_by_its_whole_path()
    {
        var dir = Logs();
        var book = TestDirs.New();
        var wb = new Workbook($"table robot from \"{Path.Combine(dir, "Robot.log").Replace('\\', '/')}\"\n", book);
        Assert.Equal(Path.Combine(dir, "Robot.log").Replace('\\', '/'), wb.FindTable("robot")!.Origin);
    }

    [Fact]
    public void A_column_of_several_sources_says_one_formula_and_under_it_only_the_sources_it_differs_in()
    {
        const string book = "table all from robot as robot, uia as uia\n  col level = upper(level)\n    of uia = upper(level)\n";
        var wb = new Workbook(Robot + Uia + book, Logs());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("all")!;
        Assert.Equal(["INFO", "WARN", "INFORMATION", "INFO", "ERROR"], Enumerable.Range(0, 5).Select(r => wb.Format(wb.GetCell(t, r, t.Find("level")!))));
        // Without a line under it: the formula reads the column of each source (the table's would be itself).
        var two = new Workbook(Robot + Robot.Replace("table robot from \"Robot.log\"", "table robot2 from \"Robot.log\"") + "table all from robot as a, robot2 as b\n  col level = lower(level)\n", Logs());
        Assert.DoesNotContain(two.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("info", two.Format(two.GetCell(two.FindTable("all")!, 3, two.FindTable("all")!.Find("level")!)));
        // file() and line() of such a table are those of the row it came from.
        var at = new Workbook(Robot + Uia + "table all from robot as robot, uia as uia\n  col f = file()\n  col n = line()\n", Logs());
        var all = at.FindTable("all")!;
        Assert.Equal(("x_UIAutomation.log", "2"), (at.Format(at.GetCell(all, 4, all.Find("f")!)), at.Format(at.GetCell(all, 4, all.Find("n")!))));
    }

    [Fact]
    public void The_files_a_book_names_are_found_in_its_folder_line()
    {
        var dir = Logs();
        var wb = new Workbook($"folder \"{dir.Replace('\\', '/')}\"\n\n" + Robot, TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(3, wb.FindTable("robot")!.RowCount);
        Assert.Equal("Robot.log", wb.FindTable("robot")!.Origin);
        // Another folder, and the book is made again from the version before: its files are found there.
        var other = TestDirs.New();
        File.WriteAllText(Path.Combine(other, "Robot.log"), "2026-12-09T10:00:00+09:00 => [INFO] only\n");
        var after = new Workbook($"folder \"{other.Replace('\\', '/')}\"\n\n" + Robot, wb.BaseDir, previous: wb);
        Assert.Equal(1, after.FindTable("robot")!.RowCount);
        Assert.Contains("`folder` is said once", string.Join("\n", new Workbook("folder \"a\"\nfolder \"b\"\n", dir).Diagnostics.Select(d => d.Message)));
        // In quotes, as the folder of a name is: one written bare is told how (a name whose quotes were forgotten was a folder "logs C:/logs").
        Assert.Contains("write the folder in quotes: folder \"logs C:/logs\" (one of several by a name before it: folder logs \"C:/logs\")", string.Join("\n", new Workbook("folder logs C:/logs\n", dir).Diagnostics.Select(d => d.Message)));
    }

    [Fact]
    public void How_many_different_values_a_column_holds_is_countDistinct()
    {
        var wb = new Workbook(Robot, Logs());
        Assert.Contains("=> 3", wb.Query("countDistinct(robot.level)"));
        Assert.Contains("=> 1", wb.Query("countDistinct(robot.level where message has \"o\" and level != \"WARN\")"));
        var t = new Workbook("table t\n  key k\n  col d : date\n  - a, 2027-01-01\n  - b, 2027-01-01\n  - c, 2027-01-02\n  - d\n\nvalue days = countDistinct(t.d)\n", TestDirs.New());
        Assert.Equal("2", t.Format(t.Values.Single().Value));
        Assert.Equal("SUMPRODUCT((t[d]<>\"\")/COUNTIF(t[d],t[d]&\"\"))", new ExcelFormula(t, x => x.Name, v => v).ForValue(t.Decl.Values.Single().Formula));
        Assert.Matches(@"a\.log\s+2|Robot\.log\s+3", wb.Query("robot show n = countDistinct(level) by f = file()"));
    }

    [Fact]
    public void Times_written_in_more_than_one_zone_are_told()
    {
        var dir = Logs();
        File.WriteAllText(Path.Combine(dir, "mixed.log"), "2026-12-08T09:00:00Z => [INFO] a\n2026-12-08T18:00:01+09:00 => [INFO] b\n");
        var mixed = new Workbook(Robot.Replace("Robot.log", "mixed.log"), dir);
        Assert.Contains(mixed.Diagnostics, d => d.Code == "SR228" && d.Severity == Severity.Warning && d.Message.Contains("(+09:00, Z)"));
        // Each source in its own zone, together in a table: told there.
        var union = new Workbook(Robot + Uia + "table all from robot as robot, uia as uia\n  col 日時\n    of robot = time\n    of uia = time\n", dir);
        // (Of the column the table says, and of the one both have by that name.)
        Assert.Equal(["time", "日時"], union.Diagnostics.Where(d => d.Code == "SR228").Select(d => d.Column!).Order(StringComparer.Ordinal));
        var said = union.Diagnostics.First(d => d.Code == "SR228" && d.Column == "日時");
        Assert.Equal("all", said.Table);
        Assert.Contains("robot +09:00, uia none", said.Message);
        Assert.DoesNotContain(new Workbook(Robot, dir).Diagnostics, d => d.Code == "SR228");
    }

    // ---- the third time (DESIGN.md §11.102) ----

    // A robot's log as it is written: the line with the time holds only tags, the message is on the line under it.
    static string RobotBelow()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Robot.log"),
            "2026-12-03T11:35:04.2+09:00 => [INFO] [UiPath.Service.UserHost] [25.10.19.0]\nRequestUri:https://x/HeartbeatV2 Status:OK\n"
            + "2026-12-03T11:35:48.7+09:00 => [ERROR] [UiPath.Service.UserHost] [Orchestrator.SignalR.HubConnection] [25.10.19.0]\nSystem.TimeoutException: Connect timed out\n   at Foo.Bar()\n\n\n"
            + "2026-12-03T11:36:00.0+09:00 => [INFO] [X] [1.0]\nStarted\n");
        File.WriteAllText(Path.Combine(dir, "Studio.log"), "2026-12-03 11:00:00.1 Error NU1301 fail\n2026-12-03 11:00:01.1 Info ok\n");
        return dir;
    }

    const string RobotRest = "table r from \"Robot.log\"\n  rest body\n  pattern \"^(?<time>\\S+) => \\[(?<level>\\w+)\\] (?<message>.*)$\"\n";
    const string Studio = "table s from \"Studio.log\"\n  pattern \"^(?<time>\\S+ \\S+) (?<level>\\w+) (?<message>.*)$\"\n";

    [Fact]
    public void A_log_whose_message_is_under_its_time_is_started_without_lines_and_with_rest()
    {
        var said = Inspector.Describe(Path.Combine(RobotBelow(), "Robot.log"));
        Assert.Contains("  rest body\n", said.Replace("\r\n", "\n"));
        Assert.DoesNotContain("\n  lines \"", said.Replace("\r\n", "\n"));
        Assert.Contains("the message of most lines is on the line after them", said);
        // `lines` is said as a choice, with what it leaves out.
        Assert.Contains("Only when they are no part of a row", said);
    }

    [Fact]
    public void Rest_puts_the_lines_under_a_row_in_a_column_of_their_own()
    {
        var dir = RobotBelow();
        var wb = new Workbook(RobotRest, dir);
        var r = wb.FindTable("r")!;
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(3, r.RowCount);
        string Cell(int row, string col) => wb.Format(wb.GetCell(r, row, r.Find(col)!));
        Assert.Equal("[UiPath.Service.UserHost] [Orchestrator.SignalR.HubConnection] [25.10.19.0]", Cell(1, "message"));
        Assert.Equal("System.TimeoutException: Connect timed out\n   at Foo.Bar()", Cell(1, "body").TrimEnd());
        Assert.Equal("Started", Cell(2, "body").Trim());
        Assert.StartsWith("r: 1 of 3 rows", wb.Query("r where body has \"timed out\""));
        // A row stands on its own line yet.
        var lined = new Workbook(RobotRest + "  col 行 = line()\n", dir);
        Assert.Equal("8", lined.Format(lined.GetCell(lined.FindTable("r")!, 2, lined.FindTable("r")!.Find("行")!)));
        // Without a pattern, or of a group's name: said.
        Assert.Contains(new Workbook("table r from \"Robot.log\"\n  rest message\n  pattern \"^(?<time>\\S+) (?<message>.*)$\"\n", dir).Diagnostics, d => d.Code == "SR229" && d.Message.Contains("a group of the pattern already"));
    }

    [Fact]
    public void A_line_of_tags_alone_is_shown_with_the_line_under_it_and_a_whole_cell_without_its_empty_lines()
    {
        var dir = RobotBelow();
        var wb = new Workbook("table r from \"Robot.log\"\n  pattern \"^(?<time>\\S+) => \\[(?<level>\\w+)\\] (?<message>.*)$\"\n", dir);
        var report = TextReport.Render(wb, 5);
        Assert.Contains("[UiPath.Service.UserHost] [Orchestrator.SignalR.HubConnection] [25.10.19.0] ⏎ System.TimeoutException: Connect timed out (+1 lines)", report);
        var one = wb.Query("r where level = \"ERROR\"");
        Assert.EndsWith("    System.TimeoutException: Connect timed out\n       at Foo.Bar()", one.Replace("\r\n", "\n"));
        Assert.DoesNotContain("at Foo.Bar()\n    \n", one.Replace("\r\n", "\n"));
        Assert.DoesNotContain("\n\n\n", one.Replace("\r\n", "\n"));
    }

    [Fact]
    public void Tables_are_sources_by_their_own_names_and_a_text_log_named_as_one_is_said_once_with_what_to_do()
    {
        var dir = RobotBelow();
        var wb = new Workbook(RobotRest + Studio + "table u from r, s\n  col time\n  col level\n", dir);
        Assert.Equal(5, wb.FindTable("u")!.RowCount);
        Assert.Contains("table u: 5 rows from r, s", TextReport.Render(wb, 1));
        var bad = new Workbook("table u from \"Robot.log\" as r, \"Studio.log\" as s\n  col time\n", dir);
        Assert.Equal(2, bad.Diagnostics.Count(d => d.Code == "SR223"));
        Assert.All(bad.Diagnostics.Where(d => d.Code == "SR223"), d => Assert.Contains("a log written as text, not rows of JSON", d.Message));
        Assert.DoesNotContain(bad.Diagnostics, d => d.Code == "SR205");
    }

    [Fact]
    public void A_zone_says_what_the_times_without_one_are_of()
    {
        var dir = RobotBelow();
        string union = "table u from r, s\n  col time\n";
        var warned = Assert.Single(new Workbook(RobotRest + Studio + union, dir).Diagnostics, d => d.Code == "SR228");
        Assert.Contains("written +09:00 under the table that reads their file", warned.Message);
        Assert.DoesNotContain(new Workbook(RobotRest + Studio + "  written +09:00\n" + union, dir).Diagnostics, d => d.Code == "SR228");
        Assert.DoesNotContain(new Workbook("book\n  zone +09:00\n" + RobotRest + Studio + union, dir).Diagnostics, d => d.Code == "SR228");
        Assert.DoesNotContain(new Workbook(RobotRest + Studio + union + "  zone +09:00\n", dir).Diagnostics, d => d.Code == "SR228");
        // Of another zone than those written with one, each known: the times are put in one zone, and nothing is to say
        // (it was said yet, with the advice to say a zone. DESIGN.md §11.149).
        // (Of the table of both. The two tables by themselves are of two zones, and the book says none: that is said.)
        Assert.Contains("under `book`: zone Z", Assert.Single(new Workbook(RobotRest + Studio + "  written Z\n" + union, dir).Diagnostics, d => d.Code == "SR228").Message);
        Assert.Contains(new Workbook("book\n  zone 9時\n" + RobotRest, dir).Diagnostics, d => d.Message.Contains("zone +09:00"));
    }

    [Fact]
    public void A_pivot_groups_by_a_formula_as_a_question_does_and_show_takes_formulas()
    {
        var dir = RobotBelow();
        var wb = new Workbook(RobotRest + Studio + "table u from r, s\n  col time\n  col level\n  col message\npivot 日別 from u\n  rows 日 = time.date, level\n  col n = count()\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Matches(@"2026-12-03\s+ERROR\s+1", TextReport.Render(wb, 20));
        var across = new Workbook(RobotRest + "pivot 時別 from r\n  rows level\n  across 分 = text(time, \"HH:mm\")\n  cell count()\n", dir);
        Assert.DoesNotContain(across.Diagnostics, d => d.Severity == Severity.Error);
        Assert.NotNull(across.FindTable("時別")!.Find("11:35"));
        // `show` with a formula, a comma inside it, and one named.
        // (ERROR of the robot and Error of Studio are one level written two ways: compared as one, by level(). DESIGN.md §11.114.)
        Assert.Contains("\"ERROR\" and \"Error\" are one level written two ways", wb.Query("u show level where level = \"Error\""));
        var shown = wb.Query("u show level, left(message, 10), n = len(message) where level(level) = \"Error\" and message has \"NU1301\"");
        Assert.Matches(@"level\s+message\s+n\s+at", shown);      // (headed by the column it cuts: DESIGN.md §11.140)
        Assert.Matches(@"Error\s+NU1301 fai\s+11", shown);
        Assert.Contains("error", wb.Query("u show level, left(無い, 3)"));
    }

    [Fact]
    public void A_column_of_a_tables_name_is_the_column_in_a_formula_of_a_row()
    {
        var dir = RobotBelow();
        const string pivots = "pivot n from r\n  rows level\n  col n = count()\npivot 別 from r\n  rows level\n  col n = count()\n";
        Assert.DoesNotContain(new Workbook(RobotRest + pivots, dir).Diagnostics, d => d.Code == "SR203");
        // In a formula of a row the name is the column: a table alone means nothing there (DESIGN.md §11.106).
        var both = new Workbook(RobotRest + pivots + "  col 倍 = n * 2\n", dir);
        Assert.Empty(both.Diagnostics);
        var t = both.FindTable("別")!;
        Assert.Equal(both.Format(both.GetCell(t, 0, t.Find("n")!)) is var n ? (int.Parse(n) * 2).ToString() : "", both.Format(both.GetCell(t, 0, t.Find("倍")!)));
        // A pivot named as the column it groups by, with that column in its `where`.
        Assert.Empty(new Workbook(RobotRest + "table j from r\n  col ジョブ = level\npivot ジョブ from j\n  where ジョブ is not empty\n  rows ジョブ\n  col n = count()\n", dir).Diagnostics);
    }

    [Fact]
    public void Shape_makes_hex_and_what_a_url_asks_one_and_else_says_where_the_others_are()
    {
        Assert.Equal("E_FAIL <hex> at /api/x?…", Workbook.Shape("E_FAIL 0x80004005 at /api/x?a=1&b=2"));
        var dir = RobotBelow();
        var said = new Workbook(RobotRest + Studio + "table u from r, s\n  col level\n    of r = level\n    else = \"INF\"\n", dir).Diagnostics;
        Assert.Contains(said, d => d.Message.Contains("the formula on its own line: col level = \"INF\""));
    }

    [Fact]
    public void A_place_is_named_by_as_much_of_its_path_as_tells_it_and_one_that_names_two_files_is_said()
    {
        var dir = TestDirs.New();
        foreach (var folder in new[] { "a", "b" })
        {
            Directory.CreateDirectory(Path.Combine(dir, folder, "internal"));
            File.WriteAllText(Path.Combine(dir, folder, "internal", "Robot.log"), $"2026-12-03 11:00:00 Info {folder}1\n2026-12-03 11:00:01 Info {folder}2\n");
        }
        const string t = "table t from \"**/Robot.log\"\n  pattern \"^(?<time>\\S+ \\S+) (?<level>\\w+) (?<message>.*)$\"\n";
        var wb = new Workbook("mark at \"b/internal/Robot.log:2\"\n" + t, dir);
        var marked = Assert.Single(wb.Query("t marked").Split('\n'), l => l.StartsWith('★'));
        Assert.Contains("b2", marked);
        Assert.Contains("b/internal/Robot.log:2", marked);
        Assert.Equal("a/internal/Robot.log", wb.FileName(Path.Combine(dir, "a", "internal", "Robot.log")));
        var two = new Workbook("mark at \"Robot.log:2\"\n" + t, dir);
        Assert.Contains(two.Diagnostics, d => d.Code == "SR235" && d.Message.Contains("names 2 files"));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR235");
    }

    [Fact]
    public void A_file_outside_the_books_folder_that_no_end_of_its_path_tells_is_named_by_its_whole_path()
    {
        var dir = TestDirs.New();
        var book = Path.Combine(dir, "book");
        Directory.CreateDirectory(book);
        foreach (var at in new[] { dir, book }) File.WriteAllText(Path.Combine(at, "Robot.log"), $"2026-12-03 11:00:00 Info {(at == dir ? "out" : "in")}1\n2026-12-03 11:00:01 Info x\n");
        const string pattern = "  pattern \"^(?<time>\\S+ \\S+) (?<level>\\w+) (?<message>.*)$\"\n";
        const string tables = "table a from \"Robot.log\"\n" + pattern + "table b from \"../Robot.log\"\n" + pattern;
        var outside = Path.Combine(dir, "Robot.log");
        var name = new Workbook(tables, book).FileName(outside);
        Assert.DoesNotContain("..", name);
        // (The name it gives is one a `mark at` line names the file by.)
        var marked = Assert.Single(new Workbook($"mark at \"{name}:1\"\n" + tables, book).Query("b marked").Split('\n'), l => l.StartsWith('★'));
        Assert.Contains("out1", marked);
    }

    // ---- what was left of the third time (DESIGN.md §11.103) ----

    [Fact]
    public void Level_says_a_level_however_a_log_writes_it_and_in_Excel_too()
    {
        var wb = new Workbook("table t\n  key k\n  col l : text\n  - a, INF\n  - b, Information\n  - c, warning\n  - d, ERR\n  - e, FTL\n  - f, dbg\n  - g, VRB\n  - h, odd \n  col n = level(l)\n", TestDirs.New());
        var t = wb.FindTable("t")!;
        Assert.Equal(["Info", "Info", "Warn", "Error", "Fatal", "Debug", "Trace", "odd"], Enumerable.Range(0, 8).Select(r => wb.Format(wb.GetCell(t, r, t.Find("n")!))));
        var excel = new ExcelFormula(wb, x => x.Name, v => v).ForColumn(t, t.Find("n")!);
        Assert.StartsWith("IFERROR(LOOKUP(2,1/(TRIM(t[[#This Row],[l]])={\"T\",\"TRC\",", excel);
        Assert.EndsWith(",\"Fatal\"}),TRIM(t[[#This Row],[l]]))", excel);
        // (The text twice, not once for each of the 27 spellings: a formula of its own in it stays short.)
        Assert.Equal(2, excel.Split("t[[#This Row],[l]]").Length - 1);
    }

    [Fact]
    public void A_row_with_its_stack_under_it_is_taken_apart_by_firstLine_body_and_exception()
    {
        var dir = RobotBelow();
        var wb = new Workbook("table r from \"Robot.log\"\n  pattern \"^(?<time>\\S+) => \\[(?<level>\\w+)\\] (?<message>.*)$\"\n  col 頭 = firstLine(message)\n  col 下 = body(message)\n  col 例外 = exception(message)\n", dir);
        var r = wb.FindTable("r")!;
        string Cell(int row, string col) => wb.Format(wb.GetCell(r, row, r.Find(col)!));
        Assert.Equal("[UiPath.Service.UserHost] [Orchestrator.SignalR.HubConnection] [25.10.19.0]", Cell(1, "頭"));
        Assert.Equal("System.TimeoutException: Connect timed out\n   at Foo.Bar()", Cell(1, "下"));
        Assert.Equal("System.TimeoutException: Connect timed out", Cell(1, "例外"));
        Assert.Equal("", Cell(0, "例外"));
        Assert.Equal("Started", Cell(2, "下"));
        var t = new Workbook("table t\n  key k\n  col s : text\n  - a, x\n  col f = firstLine(s)\n  col b = body(s)\n", TestDirs.New());
        var excel = new ExcelFormula(t, x => x.Name, v => v);
        Assert.Equal("TRIM(IFERROR(LEFT(t[[#This Row],[s]],FIND(CHAR(10),t[[#This Row],[s]])-1),t[[#This Row],[s]]))", excel.ForColumn(t.FindTable("t")!, t.FindTable("t")!.Find("f")!));
        Assert.Equal("IFERROR(MID(t[[#This Row],[s]],FIND(CHAR(10),t[[#This Row],[s]])+1,LEN(t[[#This Row],[s]])),\"\")", excel.ForColumn(t.FindTable("t")!, t.FindTable("t")!.Find("b")!));
    }

    [Fact]
    public void Shape_keeps_what_its_pattern_finds_and_a_zone_may_be_this_machines()
    {
        Assert.Equal("Status:404 after <n>ms, Status:500 after <n>ms", Workbook.Shape("Status:404 after 12ms, Status:500 after 7ms", new System.Text.RegularExpressions.Regex(@"Status:\d+")));
        var wb = new Workbook("table t\n  key k\n  col s : text\n  - a, Status:404 in 12ms\n  col n = shape(s, \"Status:\\d+\")\n", TestDirs.New());
        Assert.Equal("Status:404 in <n>ms", wb.Format(wb.GetCell(wb.FindTable("t")!, 0, wb.FindTable("t")!.Find("n")!)));
        var dir = RobotBelow();
        bool Warned(string zone) => new Workbook(RobotRest + Studio + $"  written {zone}\ntable u from r, s\n  col time\n", dir).Diagnostics.Any(d => d.Code == "SR228");
        // (The robot writes +09:00. In `u` the two zones are both known, and the times are moved to stand in one: nothing
        // to warn of there, since DESIGN.md §11.149. But the book says no zone, and `r` and `s` are two tables whose
        // clocks are apart when the other's zone is another: a row of the one held against the rows of the other is
        // hours off, and that is said (§11.178). So `local` is quiet on a machine of +09:00, and said on one of another
        // zone: the machines of the CI are in UTC, where this test asked for no warning and was red.)
        Assert.False(Warned("+09:00"));
        Assert.True(Warned("+00:00"));
        Assert.Equal(TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 3, 11, 0, 0)) != TimeSpan.FromHours(9), Warned("local"));
        // A source with no zone said beside one that writes its own: still told.
        Assert.Contains(new Workbook(RobotRest + Studio + "table u from r, s\n  col time\n", dir).Diagnostics, d => d.Code == "SR228");
    }

    // ---- the fourth time (DESIGN.md §11.104) ----

    [Fact]
    public void A_format_says_a_line_as_it_is_written_and_inspectFile_starts_with_one()
    {
        Assert.Equal(@"^(?<time>(?>\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}(?::\d{2}(?:[.,]\d+)?)?(?:[ \t](?:Z(?![A-Za-z0-9_:])|(?:UTC|GMT)(?![A-Za-z0-9_]))|(?:Z|UTC|GMT)(?![A-Za-z0-9_])|[ \t]?[+-]\d{2}:?\d{2}(?![\d:.]))?))\s+=>\s+\[(?<level>[^\]]*)]\s*(?<message>.*)$",
            PatternRows.FromFormat("{time:datetime} => [{level}] {message}"));
        Assert.Equal(@"^(?<n>[+-]?\d+),(?<s>\S+)\s+(?<t>.*?)\s+end\s*$", PatternRows.FromFormat("{n:int},{s} {t:text} end"));
        var dir = RobotBelow();
        var wb = new Workbook("table r from \"Robot.log\"\n  rest body\n  format \"{time:datetime} => [{level}] {message}\"\n", dir);
        Assert.Empty(wb.Diagnostics);
        var r = wb.FindTable("r")!;
        Assert.Equal(3, r.RowCount);
        Assert.Equal("ERROR", wb.Format(wb.GetCell(r, 1, r.Find("level")!)));
        Assert.Contains("read as: time datetime", TextReport.Render(wb, 1));
        // What cannot be read is said; one of `format` and `pattern`.
        Assert.Contains(new Workbook("table r from \"Robot.log\"\n  format \"{time:when} {message}\"\n", dir).Diagnostics, d => d.Message.Contains("'when' is no type of a format"));
        Assert.Contains(new Workbook("table r from \"Robot.log\"\n  format \"{time} {message}\"\n  pattern \"(?<a>.*)\"\n", dir).Diagnostics, d => d.Message.Contains("one `format` or `pattern`"));
        // The name in braces is where the column is named: renamed there.
        Assert.Equal([(11, 15), (28, 32)], PatternRows.NameSpans("  format \"{time:datetime} [{time}]\"", "time"));
        // (Its lines write two or three tags: the first, who wrote the line, is a column. DESIGN.md §11.105.)
        Assert.Contains("  format \"{time:datetime} => [{level:level}] [{writer}] {message}\"", Inspector.Describe(Path.Combine(dir, "Robot.log")));
        Assert.Contains("  format \"{time} {level:level} {message}\"".Replace("{time}", "{time:datetime}"), Inspector.Describe(Path.Combine(dir, "Studio.log")));
    }

    [Fact]
    public void One_formula_for_several_sources_on_one_line()
    {
        var dir = RobotBelow();
        var wb = new Workbook(RobotRest + Studio + "table u from r, s\n  col time\n  col message\n    of r, s = body ?? message\n", dir);
        Assert.Contains(wb.Diagnostics, d => d.Message.Contains("body"));    // s has no 本文
        var both = new Workbook(RobotRest + RobotRest.Replace("table r ", "table q ") + "table u from r, q\n  col time\n  col message\n    of r, q = body ?? message\n", dir);
        Assert.Empty(both.Diagnostics);
        var u = both.FindTable("u")!;
        Assert.Equal("Started", both.Format(both.GetCell(u, 2, u.Find("message")!)).Trim());
        Assert.Contains(new Workbook(RobotRest + Studio + "table u from r, s\n  col message\n    of r, x = message\n", dir).Diagnostics, d => d.Message.Contains("'x' is no source of 'u'"));
        // A row with no line under it: its 本文 is empty, so `??` takes 内容.
        File.WriteAllText(Path.Combine(dir, "Robot.log"), "2026-12-03T11:00:00+09:00 => [INFO] alone\n2026-12-03T11:00:01+09:00 => [INFO] head\nbody\n");
        var alone = new Workbook(RobotRest + "  col 何 = body ?? message\n", dir);
        var t = alone.FindTable("r")!;
        Assert.Equal(["alone", "body"], Enumerable.Range(0, 2).Select(i => alone.Format(alone.GetCell(t, i, t.Find("何")!)).Trim()));
    }

    [Fact]
    public void The_report_shows_what_show_shows_and_a_line_has_no_separator()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "big.log"), string.Concat(Enumerable.Range(0, 1200).Select(i => $"2026-12-03 11:00:00 Info line {i}\n")));
        var wb = new Workbook("table t from \"big.log\"\n  format \"{time:datetime} {level} {message}\"\n  col 行 = line()\n  show time, 行\n", dir);
        var report = TextReport.Render(wb, 3);
        Assert.Contains("not shown: level, message", report);
        Assert.DoesNotContain("line 0", report);
        Assert.Contains("1200", wb.Query("t where 行 = 1200"));
        Assert.DoesNotContain("1,200", wb.Query("t where 行 = 1200"));
    }

    // ---- the fifth time (DESIGN.md §11.105) ----

    static string Helm()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Helm.log"),
            "2026-12-02 15:08:30.860 +09:00 [Information] [UiPath.Studio.Helm] Helm 26.10.1\n"
            + "2026-12-02 15:08:30.867 +09:00 [Information] [UiPath.Studio.Helm] Startup: OS=Windows\n"
            + "2026-12-02 15:08:49.915 +09:00 [Error] [UiPath.Studio.Helm] [Trace:UiPath.Studio.Helm] OpenProject failed\n"
            + " ---> System.IO.FileNotFoundException: Could not find file\n");
        File.WriteAllText(Path.Combine(dir, "2026-11-12_UiPath.Studio.log"),
            "23:59:58.1000 => [Info] [UiPath.Studio] [4] Saving\n23:59:59.9000 => [Error] [UiPath.Studio] [4] Failed\n00:00:01.2000 => [Info] [UiPath.Studio] [7] Saved\n");
        return dir;
    }

    [Fact]
    public void A_format_reads_every_line_alike_and_a_column_in_brackets_runs_to_its_bracket()
    {
        // The time takes its offset only when written straight after it, and never gives it back: a line whose message
        // has brackets in it is read as the others are (the third line was read a column off, without a word).
        var dir = Helm();
        var wb = new Workbook("table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\n", dir);
        var h = wb.FindTable("h")!;
        Assert.Equal(["Information", "Information", "Error"], Enumerable.Range(0, 3).Select(r => wb.Format(wb.GetCell(h, r, h.Find("level")!))));
        Assert.Equal("2026-12-02 15:08:49.915", wb.Format(wb.GetCell(h, 2, h.Find("time")!)));
        Assert.Equal(@"^\[(?<a>[^\]]*)]\s*(?<b>.*)$", PatternRows.FromFormat("[{a}] {b}"));
        Assert.Equal(@"^(?<a>[^,]+),(?<b>.*)$", PatternRows.FromFormat("{a},{b}"));
        // soro_inspectFile says the offset written a blank after the time as the time's zone, and the tags each line
        // writes as many of. Read so, the two are one column: the time with its zone (DESIGN.md §11.107).
        // (The third line writes a second tag, `[Trace:UiPath.Studio.Helm]`, the others none: read where it is written, and
        // said, DESIGN.md §11.108.)
        var inspected = Inspector.Describe(Path.Combine(dir, "Helm.log"));
        Assert.Contains("  format \"{time:datetime} [{level:level}] [{writer}] [{tag2}]? {message}\"", inspected);
        Assert.Contains("the lines write 1 to 2 [tags] after the level", inspected);
        var zoned = new Workbook("table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\n", dir);
        var hz = zoned.FindTable("h")!;
        Assert.Empty(zoned.Diagnostics);
        Assert.Equal(Enumerable.Range(0, 3).Select(r => wb.Format(wb.GetCell(h, r, h.Find("time")!))), Enumerable.Range(0, 3).Select(r => zoned.Format(zoned.GetCell(hz, r, hz.Find("time")!))));
        Assert.Equal(["+09:00"], hz.Find("time")!.Zones);
        Assert.Equal(["Information", "Information", "Error"], Enumerable.Range(0, 3).Select(r => zoned.Format(zoned.GetCell(hz, r, hz.Find("level")!))));
        Assert.Contains("  format \"{time:time} => [{level:level}] [{writer}] [{thread}] {message}\"", Inspector.Describe(Path.Combine(dir, "2026-11-12_UiPath.Studio.log")));
    }

    [Fact]
    public void What_level_makes_no_level_of_is_said_with_how_many_and_where()
    {
        var dir = Helm();
        // (Read a column off on purpose: the level is the tag after it.)
        var wb = new Workbook("table h from \"Helm.log\"\n  format \"{time:datetime} [{x}] [{level}] {message}\"\ntable u from h\n  col 段 = level(level)\n", dir);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR236");
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.Contains("made no level of 3 rows ('UiPath.Studio.Helm' 3; the first at Helm.log:1)", said.Message);
        Assert.DoesNotContain(new Workbook("table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] {message}\"\ntable u from h\n  col 段 = level(level)\n", dir).Diagnostics, d => d.Code == "SR236");
    }

    [Fact]
    public void And_and_or_without_parentheses_are_said_with_how_they_are_read()
    {
        var dir = Helm();
        const string table = "table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\n";
        var wb = new Workbook(table + "table e from h\n  where level = \"Error\" or level = \"Warn\" and writer = \"x\"\n", dir);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR237");
        Assert.Contains("read as level = \"Error\" or (level = \"Warn\" and writer = \"x\")", said.Message);
        foreach (var meant in new[] { "(level = \"Error\" or level = \"Warn\") and writer = \"x\"", "level = \"Error\" or (level = \"Warn\" and writer = \"x\")", "(level = \"Error\" and writer = \"x\") or level = \"Warn\"", "level = \"Error\" or level = \"Warn\"" })
            Assert.DoesNotContain(new Workbook(table + $"table e from h\n  where {meant}\n", dir).Diagnostics, d => d.Code == "SR237");
        Assert.Contains("read as level = \"Error\" or (level = \"Warn\" and writer = \"x\")", wb.Query("h where level = \"Error\" or level = \"Warn\" and writer = \"x\""));
        Assert.DoesNotContain("parentheses", wb.Query("h where (level = \"Error\" or level = \"Warn\") and writer = \"x\""));
    }

    [Fact]
    public void A_column_a_pivot_calculates_in_its_source_is_not_shown_there()
    {
        var dir = Helm();
        var wb = new Workbook("table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\npivot p from h\n  rows 型 = shape(message)\n  col n = count()\n", dir);
        Assert.Empty(wb.Diagnostics);
        Assert.DoesNotContain(wb.FindTable("h")!.Shown, c => c.Name == "型");
        Assert.DoesNotContain("型", TextReport.Render(wb, 3).Split("pivot p")[0]);
        Assert.Equal(3, wb.FindTable("p")!.RowCount);
    }

    [Fact]
    public void Marked_rows_are_shown_with_those_of_so_long_about_them()
    {
        var dir = Helm();
        var wb = new Workbook("table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\n  mark where level = \"Error\"\n", dir);
        var near = wb.Query("h marked within 30s");
        Assert.Contains("1 of 3 rows are marked; shown with the rows within 30s of each, by time (3 rows", near);
        var close = wb.Query("h marked within 5s");
        Assert.Contains("(1 rows", close);
        Assert.Contains("a length of time: `within 30s`", wb.Query("h marked within soon"));
    }

    [Fact]
    public void A_day_makes_the_times_of_a_day_times_with_their_day_and_midnight_passes()
    {
        var dir = Helm();
        var wb = new Workbook("table s from \"*_UiPath.Studio.log\"\n  day fileDate()\n  format \"{time:time} => [{level}] [{writer}] [{thread}] {message}\"\n", dir);
        Assert.Empty(wb.Diagnostics);
        var s = wb.FindTable("s")!;
        Assert.Equal([new DateTime(2026, 11, 12, 23, 59, 58, 100), new DateTime(2026, 11, 12, 23, 59, 59, 900), new DateTime(2026, 11, 13, 0, 0, 1, 200)],
            Enumerable.Range(0, 3).Select(r => ((DateTimeValue)wb.GetCell(s, r, s.Find("time")!)).T));
        Assert.Equal("2026-11-12", Assert.IsType<DateTimeValue>(new Workbook("table s from \"*_UiPath.Studio.log\"\n  day 2026-11-12\n  format \"{time:time} => [{level}] {message}\"\n", dir) is var fixedDay ? fixedDay.GetCell(fixedDay.FindTable("s")!, 0, fixedDay.FindTable("s")!.Find("time")!) : null).T.ToString("yyyy-MM-dd"));
        Assert.Contains(new Workbook("table s from \"*_UiPath.Studio.log\"\n  day fileDate()\n  format \"{time} => [{level}] {message}\"\n", dir).Diagnostics, d => d.Message.Contains("`day` gives a day to the times a format reads as {NAME:time}"));
        Assert.Contains(new Workbook("table s from \"*_UiPath.Studio.log\"\n  day yesterday\n  format \"{time:time} {message}\"\n", dir).Diagnostics, d => d.Message.Contains("day fileDate()"));
    }

    [Fact]
    public void A_table_named_alone_is_counted_by_its_rows()
    {
        var dir = Helm();
        var wb = new Workbook("table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\ntable e from h\n  where level = \"Error\"\n\nvalue all = count(h)\nvalue errors = count(h where level = \"Error\")\nvalue kept = count(e)\n", dir);
        // (The condition of `e` written out again is told, with the name there is for those rows: SR283.)
        Assert.Contains("'e' (line 3) is those rows", Assert.Single(wb.Diagnostics).Message);
        Assert.Equal(["3", "1", "1"], new[] { "all", "errors", "kept" }.Select(v => wb.Embed("{{ " + v + " }}")));
        Assert.Equal("1", wb.Embed("{{ count(h where message has \"OpenProject\") }}"));
        // In Excel too: the rows of the table.
        var excel = new ExcelFormula(wb, x => x.Name, v => v);
        Assert.Equal("ROWS(h[])", excel.ForValue(wb.Decl.Values.Single(v => v.Name == "all").Formula));
        Assert.Equal("SUMPRODUCT(((h[level]=\"Error\"))*1)", excel.ForValue(wb.Decl.Values.Single(v => v.Name == "errors").Formula));
    }

    [Fact]
    public void A_question_by_groups_is_given_as_the_pivot_that_keeps_it()
    {
        var dir = Helm();
        const string table = "table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\n";
        var wb = new Workbook(table, dir);
        var answer = wb.Query("h show count() where writer has \"Helm\" by level").Replace("\r\n", "\n");
        Assert.Contains("In the book, as a pivot:\n  pivot h_by_level from h\n    where writer has \"Helm\"\n    rows level\n    col count = count()\n    sort count desc", answer);
        // Written into the book, it is that.
        var pivot = string.Join("\n", answer[answer.IndexOf("  pivot ")..].Split('\n').Select(l => l.Length >= 2 ? l[2..] : l));
        var kept = new Workbook(table + pivot + "\n", dir);
        Assert.Empty(kept.Diagnostics);
        var p = kept.FindTable("h_by_level")!;
        Assert.Equal(["Information 2", "Error 1"], Enumerable.Range(0, p.RowCount).Select(r => $"{kept.Format(kept.GetCell(p, r, p.Columns[0]))} {kept.Format(kept.GetCell(p, r, p.Columns[1]))}"));
    }

    [Fact]
    public void Asof_is_when_the_files_were_last_written_and_a_database_is_said_to_be_one()
    {
        var dir = Helm();
        var when = new DateTime(2026, 12, 11, 10, 44, 0);
        File.SetLastWriteTime(Path.Combine(dir, "Helm.log"), when);
        var wb = new Workbook("table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\n", dir);
        Assert.Equal(when, Assert.IsType<DateTimeValue>(wb.Evaluate("asof()")).T);
        File.WriteAllBytes(Path.Combine(dir, "x.db"), [.. "SQLite format 3\0"u8.ToArray(), .. new byte[100]]);
        var said = Assert.Single(new Workbook("table x from \"x.db\"\n", dir).Diagnostics, d => d.Code == "SR223");
        Assert.Contains("x.db cannot be read as a database of SQLite", said.Message);
    }

    // ---- the sixth time (DESIGN.md §11.106) ----

    const string HelmAndStudio = "table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\n"
        + "table s from \"*_UiPath.Studio.log\"\n  day fileDate()\n  format \"{time:time} => [{level}] [{writer}] [{thread}] {message}\"\n"
        + "table u from h, s\n  col time\n  col level = level(level)\n  col message\n  sort time\n";

    [Fact]
    public void A_sources_column_in_a_row_of_several_sources_is_its_value_or_empty()
    {
        var dir = Helm();
        var wb = new Workbook("book\n  zone +09:00\n" + HelmAndStudio + "  col 差 = h.writer\n", dir);
        Assert.Empty(wb.Diagnostics);
        var u = wb.FindTable("u")!;
        Assert.Equal(["", "", "", "UiPath.Studio.Helm", "UiPath.Studio.Helm", "UiPath.Studio.Helm"], Enumerable.Range(0, u.RowCount).Select(r => wb.Format(wb.GetCell(u, r, u.Find("差")!))).Order());
        var grouped = wb.Query("u show count() by s.thread").Replace("\r\n", "\n");
        Assert.Contains("3 groups", grouped);
        // (The pivot it gives is one the book reads.)
        var pivot = grouped[(grouped.IndexOf("In the book, as a pivot:\n") + "In the book, as a pivot:\n".Length)..];
        Assert.Contains("rows thread = s.thread", pivot);
        var kept = new Workbook("book\n  zone +09:00\n" + HelmAndStudio + "\n" + string.Join("\n", pivot.Split('\n').Select(l => l[2..])) + "\n", dir);
        Assert.Empty(kept.Diagnostics);
        Assert.Equal(3, kept.FindTable("u_by_thread")!.RowCount);
        // (Inside an aggregate over the source itself, the name is that table's rows, as before.)
        Assert.Equal("3", wb.Embed("{{ count(h.writer where level is not empty) }}"));
    }

    [Fact]
    public void Not_has_says_a_text_does_not_hold_another()
    {
        var dir = Helm();
        var wb = new Workbook(HelmAndStudio, dir);
        Assert.Equal("2", wb.Embed("{{ count(h where message not has \"OpenProject\") }}"));
        Assert.Contains("write `not has`", wb.Query("h where message !has \"OpenProject\""));
    }

    [Fact]
    public void Around_shows_the_rows_of_so_long_about_times_without_a_mark()
    {
        var dir = Helm();
        var wb = new Workbook(HelmAndStudio + "table e from u\n  where level = \"Error\"\n", dir);
        Assert.Contains("u: 1 rows within 1s of 1 moments, by time", wb.Query("u around 2026-12-02 15:08:49.5 within 1s"));
        // Each row of a column of another table is a moment: the errors of every source, with what came about them.
        var about = wb.Query("u around e.time within 2s");
        // (Helm's error alone; Studio's with the line 1.8s before it and the one 1.3s after it, over midnight.)
        Assert.Contains("u: 4 rows within 2s of 2 moments", about);
        Assert.Contains("unknown name 'soon'", wb.Query("u around soon within 2s"));
    }

    [Fact]
    public void A_row_is_given_whole_as_the_file_has_it()
    {
        var dir = Helm();
        var wb = new Workbook(HelmAndStudio, dir);
        var whole = wb.Query("u at \"Helm.log:3\"").Replace("\r\n", "\n");
        Assert.Equal("Helm.log:3, the row whole (2 lines):\n  2026-12-02 15:08:49.915 +09:00 [Error] [UiPath.Studio.Helm] [Trace:UiPath.Studio.Helm] OpenProject failed\n   ---> System.IO.FileNotFoundException: Could not find file", whole);
        Assert.Contains("the book reads no file 'Nope.log'", wb.Query("u at \"Nope.log:3\""));
        // A line under the row's first: the row from its first line.
        Assert.StartsWith("Helm.log:3, the row whole (2 lines; line 4 is within the row that begins at line 3):", wb.Query("u at \"Helm.log:4\""));
        Assert.Contains("has no line 99", wb.Query("u at \"Helm.log:99\""));
    }

    [Fact]
    public void An_edit_is_answered_with_the_tables_it_changed_and_the_others_by_their_columns()
    {
        var dir = Helm();
        var path = Path.Combine(dir, "logs.soro");
        Assert.True(BookWriter.Propose(path, HelmAndStudio + "\npage findings\n  {{ count(u) }} rows\n", null).Written);
        var (written, message) = BookWriter.Propose(path, null, [new TextEdit("  {{ count(u) }} rows", "  {{ count(u) }} lines")]);
        Assert.True(written);
        Assert.Contains("No table changed: they are named, not given again", message);
        Assert.Contains("3 tables as before (soro_readBook gives them): h, s, u", message);
        Assert.DoesNotContain("columns:", message);
        Assert.DoesNotContain("Startup", message);
        Assert.Contains("6 lines", message);
        var (_, changed) = BookWriter.Propose(path, null, [new TextEdit("  col message\n", "  col message\n  col 長さ = len(message)\n")]);
        Assert.Contains("given with their rows (u)", changed);
        // (A line far under the table's own line.)
        var (_, last) = BookWriter.Propose(path, null, [new TextEdit("  sort time\n", "  sort time desc\n")]);
        Assert.Contains("given with their rows (u)", last);
        Assert.Contains("Startup", changed);
        // A line every table may read (the zone of the times): all are given with their rows. A value no table says, and
        // the text of a page, change none (§11.126: a name changes the tables that say it).
        var (_, valued) = BookWriter.Propose(path, null, [new TextEdit("page findings\n", "value few = 2\n\npage findings\n")]);
        Assert.Contains("No table changed", valued);
        var (_, zoned) = BookWriter.Propose(path, null, [new TextEdit("page findings\n", "book\n  zone +09:00\n\npage findings\n")]);
        Assert.Contains("given with their rows (h, s, u)", zoned);
        var (_, paged) = BookWriter.Propose(path, null, [new TextEdit("  {{ count(u) }} lines", "  {{ count(u) }} rows")]);
        Assert.Contains("No table changed", paged);
    }

    // ---- the seventh time (DESIGN.md §11.107) ----

    [Fact]
    public void A_sources_column_in_an_aggregate_over_the_rows_of_several_sources_is_of_each_row()
    {
        var dir = Helm();
        var wb = new Workbook(HelmAndStudio, dir);
        // By the source's column, of each group: as the source itself has it (not the whole of the table s in each).
        var mixed = wb.Query("u show n = count(s.message), m = max(len(s.message)) by s.thread");
        var own = wb.Query("s show n = count(message), m = max(len(message)) by thread");
        string Rows(string answer) => string.Join("\n", answer.Replace("\r\n", "\n").Split('\n').Skip(2).TakeWhile(l => !l.StartsWith("In the book")).Select(l => l.Trim()).Where(l => l.Length > 0 && !char.IsWhiteSpace(l[0])).Order());
        Assert.Equal("4  2  6\n7  1  5", Rows(own));
        // (And the group of the rows of other sources, where the column is empty: none.)
        Assert.Equal("0\n4  2  6\n7  1  5", Rows(mixed));
        // `全体.実行.x`: the source's column of each row of the table of several sources.
        Assert.Equal(wb.Embed("{{ max(len(s.message)) }}"), wb.Embed("{{ max(len(u.s.message)) }}"));
        Assert.Equal("3", wb.Embed("{{ count(u.s.message) }}"));
    }

    [Fact]
    public void The_questions_that_are_no_formula_pass_the_check_before_the_book_is_read()
    {
        var dir = Helm();
        var path = Path.Combine(dir, "logs.soro");
        File.WriteAllText(path, HelmAndStudio + "  mark where level = \"Error\"\n");
        Assert.Contains("rows within 1s of 1 moments", Soro.Mcp.BookTools.Query(path, "u around 2026-12-02 15:08:49.5 within 1s"));
        Assert.Contains("the row whole", Soro.Mcp.BookTools.Query(path, "u at \"Helm.log:3\""));
        Assert.Contains("shown with the rows within 2s", Soro.Mcp.BookTools.Query(path, "u marked within 2s"));
        Assert.Contains("cannot read", Soro.Mcp.BookTools.Query(path, "u around 2026-12-02 15:08:49.5 within 1s +"));
        // (The window not alike on both sides passes the check too, DESIGN.md §11.108.)
        Assert.Contains("rows before 1s after 1s of 1 moments", Soro.Mcp.BookTools.Query(path, "u around 2026-12-02 15:08:49.5 before 1s after 1s"));
        Assert.Contains("shown with the rows after 2s of each", Soro.Mcp.BookTools.Query(path, "u marked after 2s"));
        Assert.Contains("cannot read the length", Soro.Mcp.BookTools.Query(path, "u marked before 1s +"));
    }

    [Fact]
    public void A_text_with_a_quote_in_it_stands_between_backquotes()
    {
        // One way for each text: with a quote in it, backquotes, the quote as it is written (DESIGN.md §11.301).
        Assert.Equal("Started \"C:\\x.dll\"", ((TextLit)ExprParser.Parse("`Started \"C:\\x.dll\"`").Root).Value);
        Assert.Equal("", ((TextLit)ExprParser.Parse("\"\"").Root).Value);
        Assert.Equal("a`b\"", ((TextLit)ExprParser.Parse("`a``b\"`").Root).Value);
        // (A quote written twice, as it was: said, with the text between backquotes.)
        var twice = Assert.Throws<SyntaxException>(() => ExprParser.Parse("message has \"Started \"\"C:\\x.dll\"\"\""));
        Assert.Contains("`Started \"C:\\x.dll\"`", twice.Message);
        // (Backquotes of a text with no quote in it: the quotes.)
        Assert.Contains("stands between quotes: \"Started\"", Assert.Throws<SyntaxException>(() => ExprParser.Parse("message has `Started`")).Message);
        // (`\"` as other languages write it: said how it is written here.)
        var said = Assert.Throws<SyntaxException>(() => ExprParser.Parse("message has \"Started \\\"\""));
        Assert.Contains("between backquotes", said.Message);
        var dir = Helm();
        var wb = new Workbook(HelmAndStudio, dir);
        Assert.Equal("0", wb.Embed("{{ count(u where message has `\"`) }}"));
    }

    [Fact]
    public void Starts_ends_and_has_of_several_say_where_a_text_is_and_which_of_many()
    {
        var dir = Helm();
        var wb = new Workbook(HelmAndStudio, dir);
        Assert.Equal(wb.Embed("{{ count(u where left(lower(message), 6) = \"[trace\") }}"), wb.Embed("{{ count(u where message starts \"[Trace\") }}"));
        Assert.Equal("1", wb.Embed("{{ count(u where message starts \"[Trace\") }}"));
        // (Large and small letters alike, as `has`: Studio's `Failed` ends so.)
        Assert.Equal(wb.Embed("{{ count(u where right(lower(message), 6) = \"failed\") }}"), wb.Embed("{{ count(u where message ends \"failed\") }}"));
        // Any of several, as `in` is; `not has (…)`: none of them.
        Assert.Equal(wb.Embed("{{ count(u where message has \"OpenProject\" or message has \"Startup\") }}"), wb.Embed("{{ count(u where message has any (\"OpenProject\", \"Startup\")) }}"));
        Assert.Equal(wb.Embed("{{ count(u where not (message has \"OpenProject\" or message has \"Startup\")) }}"), wb.Embed("{{ count(u where message not has any (\"OpenProject\", \"Startup\")) }}"));
        // (Parentheses that are no list stay a text: `has ("Open" + "Project")`.)
        Assert.Equal(wb.Embed("{{ count(u where message has \"OpenProject\") }}"), wb.Embed("{{ count(u where message has (\"Open\" + \"Project\")) }}"));
        var t = new Workbook("table t\n  key k\n  col a : text\n  - a, xy\n  col s = a starts \"x\"\n", TestDirs.New());
        Assert.Equal("(LEFT(t[[#This Row],[a]],LEN(\"x\"))=\"x\")", new ExcelFormula(t, x => x.Name, v => v).ForColumn(t.FindTable("t")!, t.FindTable("t")!.Find("s")!));
    }

    [Fact]
    public void A_pivots_where_on_what_it_comes_to_says_how_to_keep_the_groups()
    {
        var dir = Helm();
        var wb = new Workbook(HelmAndStudio + "pivot writer別 from u\n  rows level\n  col n = count()\n  where n > 1\n", dir);
        var d = Assert.Single(wb.Diagnostics, d => d.Code == "SR233");
        Assert.Contains("a table of the pivot, `table unsorted from writer別` with `where n > 1` under it", d.Message);
    }

    [Fact]
    public void A_pivots_rows_may_be_named_as_the_column_they_are_made_of()
    {
        var dir = Helm();
        var wb = new Workbook("book\n  zone +09:00\n" + HelmAndStudio + "pivot 文 from u\n  rows message = firstLine(message)\n  col n = count()\n", dir);
        Assert.Empty(wb.Diagnostics);
        var p = wb.FindTable("文")!;
        Assert.Equal("message", p.Columns[0].Name);
        Assert.Contains(Enumerable.Range(0, p.RowCount), r => wb.Format(wb.GetCell(p, r, p.Columns[0])).EndsWith("OpenProject failed"));
        // (Not shown in its source, which keeps its own 内容.)
        Assert.DoesNotContain("message (pivot 文)", string.Join(",", wb.FindTable("u")!.Shown.Select(c => c.Name)));
    }

    [Fact]
    public void First_and_last_name_a_row_whose_columns_and_place_a_finding_quotes()
    {
        var dir = Helm();
        var wb = new Workbook(HelmAndStudio, dir);
        Assert.Equal("Helm.log:3", wb.Embed("{{ first(h where level = \"Error\").at }}"));
        Assert.Equal("Error", wb.Embed("{{ last(u where message has \"OpenProject\").level }}"));
        Assert.Equal(wb.Embed("{{ max(u.time) - min(u.time) }}"), wb.Embed("{{ last(u).time - first(u).time }}"));
        // None: empty.
        Assert.Equal("", wb.Embed("{{ first(u where message has \"nothing like it\").time }}"));
        // (A column: the first value of the rows, where there is a table. §11.126. Here there is none, and both are said.)
        Assert.Contains("'first' has no table here: write first(TABLE.column) for a value, first(TABLE where CONDITION) for a row", wb.Embed("{{ first(message) }}"));
        Assert.Equal(wb.Embed("{{ first(u).message }}"), wb.Embed("{{ first(u.message) }}"));
    }

    [Fact]
    public void First_in_a_column_is_the_same_row_for_all_when_it_reads_its_own_table_and_each_rows_when_it_reads_the_row()
    {
        var wb = new Workbook("table u\n  key k\n  col v : int\n  - a, 1\n  - b, 5\n  - c, 9\n"
            + "table t\n  key a\n  col n : int\n  - x, 0\n  - y, 4\n  - z, 7\n  col 同じ = first(u where v > 2).k\n  col 越え = first(u where v > this.n).k\n  col 最後 = last(u).k\n", TestDirs.New());
        Assert.Empty(wb.Diagnostics);
        var t = wb.FindTable("t")!;
        string[] Of(string c) => [.. Enumerable.Range(0, 3).Select(r => wb.Format(wb.GetCell(t, r, t.Find(c)!)))];
        Assert.Equal(["b", "b", "b"], Of("同じ"));
        Assert.Equal(["a", "b", "c"], Of("越え"));
        Assert.Equal(["c", "c", "c"], Of("最後"));
    }

    [Fact]
    public void An_edit_without_old_adds_at_the_end_of_the_book()
    {
        var dir = Helm();
        var path = Path.Combine(dir, "logs.soro");
        Assert.True(BookWriter.Propose(path, HelmAndStudio, null).Written);
        var (written, message) = BookWriter.Propose(path, null, [new TextEdit("", "pivot level別 from u\n  rows level\n  col n = count()\n")]);
        Assert.True(written, message);
        Assert.EndsWith("  sort time\n\npivot level別 from u\n  rows level\n  col n = count()\n", File.ReadAllText(path));
    }

    // (`shape` and `match` kept their compiled patterns in one place by the pattern alone: whichever asked first on a
    // thread made it for both, so `$` was the end of every line in `match` or not, by which came first.)
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Shape_and_match_read_the_same_pattern_each_their_own_way(bool shapeFirst)
    {
        var wb = new Workbook("value a = 1\n", TestDirs.New());
        // (A pattern of this test's own: none other on the thread has asked it.)
        var pattern = $"(\\d+)ms$(?#{Guid.NewGuid():N})";
        string Asked(string function) => wb.Query($"{function}(\"req=c end 4100ms\n   at Pay.Run()\", \"{pattern}\")").Split("=> ")[^1].Trim();
        string matched, shaped;
        if (shapeFirst) { shaped = Asked("shape"); matched = Asked("match"); }
        else { matched = Asked("match"); shaped = Asked("shape"); }
        Assert.Equal("\"4100\"", matched);
        // (`$` the end of the text alone: nothing at the end of the first line is kept from shaping.)
        Assert.Contains("<n>ms", shaped);
    }

    // ---- the eighth time (DESIGN.md §11.108) ----

    // A robot's log whose lines write three [tags] after the level, or six; the sixth of them is `[]`.
    static string Tagged(int few = 10)
    {
        var dir = TestDirs.New();
        var lines = new System.Text.StringBuilder();
        for (int i = 0; i < few; i++) lines.Append($"2026-12-08T18:06:{i:00}+09:00 => [INFO] [UiPath.RobotJS.UserHost] [UiPath.RobotJS.UserHost] [25.10.20.0] Started {i}\n");
        lines.Append("2026-12-10T14:14:35+09:00 => [INFO] [UiPath.Service.UserHost] [UiPath.Service.UserHost] [25.10.20.0] [RobotService.ConnectOrchestrator] [] [00-80e1] Connect timed out\n");
        File.WriteAllText(Path.Combine(dir, "Robot.log"), lines.ToString());
        return dir;
    }

    [Fact]
    public void A_tag_some_lines_write_is_read_where_they_write_it_and_empty_where_they_do_not()
    {
        var wb = new Workbook("table r from \"Robot.log\"\n  format \"{time:datetime} => [{level}] [{writer}] [{カテゴリ}] [{版}] [{操作}]? [{x}]? [{trace}]? {message}\"\n", Tagged(2));
        // (`[{x}]?` no line of these writes: said, the one finding. Round 9.)
        Assert.Equal("x", Assert.Single(wb.Diagnostics).Column);
        var r = wb.FindTable("r")!;
        Assert.Equal(3, r.RowCount);
        Assert.Equal("", wb.Format(wb.GetCell(r, 0, r.Find("操作")!)));
        Assert.Equal("Started 0", wb.Format(wb.GetCell(r, 0, r.Find("message")!)));
        Assert.Equal("RobotService.ConnectOrchestrator", wb.Format(wb.GetCell(r, 2, r.Find("操作")!)));
        Assert.Equal("00-80e1", wb.Format(wb.GetCell(r, 2, r.Find("trace")!)));
        Assert.Equal("Connect timed out", wb.Format(wb.GetCell(r, 2, r.Find("message")!)));
    }

    [Fact]
    public void Inspect_counts_the_tags_of_every_line_and_reads_those_some_lines_write()
    {
        // (The line with six comes after the first eight: counted over the first eight, the format would read three, and
        // the line with six would put its extra tags in 内容 without a word.)
        var said = Inspector.Describe(Path.Combine(Tagged(), "Robot.log"));
        Assert.Contains("the lines write 3 to 6 [tags] after the level (3: 10 lines, 6: 1 lines", said);
        Assert.Contains("  format \"{time:datetime} => [{level:level}] [{writer}] [{tag2}] [{version}] [{tag4}]? [{tag5}]? [{tag6}]? {message}\"", said);
    }

    [Fact]
    public void Has_word_finds_a_number_only_as_a_word_of_its_own()
    {
        var wb = new Workbook("table t\n  key k\n  col message\n  - a, HTTP response 429\n  - b, Duration 14290ms\n  - c, code=429;\n  - d, x429\n", ".");
        Assert.Empty(wb.Diagnostics);
        Assert.Equal("2", wb.Format(wb.Evaluate("count(t where message has word \"429\")")));
        // (`has` too finds a number as one of its own, not in 14290 nor in x429: DESIGN.md §11.280.)
        Assert.Equal("2", wb.Format(wb.Evaluate("count(t where message has \"429\")")));
        Assert.Equal("1", wb.Format(wb.Evaluate("count(t where message has word any (\"response\", \"nothing\"))")));
        Assert.Equal("2", wb.Format(wb.Evaluate("count(t where message not has word \"429\")")));
    }

    [Fact]
    public void Around_takes_so_long_before_and_so_long_after()
    {
        var dir = Helm();
        var wb = new Workbook("table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\n  mark where level = \"Error\"\n", dir);
        // (The times: 15:08:30.860, 15:08:30.867, 15:08:49.915.)
        Assert.Contains("h: 1 rows before 1s after 30s of 1 moments", wb.Query("h around 2026-12-02 15:08:49 before 1s after 30s"));
        Assert.Contains("h: 2 rows before 20s of 1 moments", wb.Query("h around 2026-12-02 15:08:49 before 20s"));
        Assert.Contains("h: 2 rows after 1s of 1 moments", wb.Query("h around 2026-12-02 15:08:30 after 1s"));
        Assert.Contains("(1 rows", wb.Query("h marked after 30s"));
        Assert.Contains("(3 rows", wb.Query("h marked before 30s"));
        Assert.Contains("or `before 10s after 3min`", wb.Query("h around 2026-12-02 15:08:49 before soon"));
    }

    // A book held open by something else for a moment (a virus scanner, an indexer) is written when it is let go, not
    // refused (DESIGN.md §11.122).
    [Fact]
    public async Task A_book_something_else_holds_for_a_moment_is_written()
    {
        var path = Path.Combine(TestDirs.New(), "b.soro");
        File.WriteAllText(path, "value a = 1\n");
        BookWriter.Saw(path);
        var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        // (Let go by a thread of its own: by the pool's, with every other test running beside it, it was let go later
        // than the second the writing waits, once in a whole run. 2026-12-27.)
        var letGo = new Thread(() => { Thread.Sleep(200); held.Dispose(); }) { IsBackground = true };
        letGo.Start();
        var (written, message) = BookWriter.Propose(path, "value a = 2\n", null);
        letGo.Join();
        await Task.CompletedTask;
        Assert.True(written, message);
        Assert.Equal("value a = 2\n", File.ReadAllText(path));
    }

    [Fact]
    public void Each_old_of_the_edits_is_found_in_the_book_as_it_stands()
    {
        var dir = Helm();
        var path = Path.Combine(dir, "b.soro");
        Assert.True(BookWriter.Propose(path, HelmAndStudio, null).Written);
        // (The first adds a table with a `sort 時刻` of its own; the second changes the one the book has.)
        var (written, message) = BookWriter.Propose(path, null, [
            new TextEdit("", "table v from u\n  sort time\n"),
            new TextEdit("  sort time\n", "  sort time desc\n")]);
        Assert.True(written, message);
        var text = File.ReadAllText(path);
        Assert.Contains("table u from h, s\n  col time\n  col level = level(level)\n  col message\n  sort time desc\n", text);
        Assert.EndsWith("table v from u\n  sort time\n", text);
        var (twice, said) = BookWriter.Propose(path, null, [new TextEdit("  col message\n", "  col body\n"), new TextEdit("message\n  sort", "message\n\n  sort")]);
        Assert.False(twice);
        Assert.Contains("Edits 1 and 2 change the same text of the book", said);
    }

    [Fact]
    public void Whole_paths_of_one_folder_written_again_and_again_are_told_to_be_a_folder()
    {
        var dir = Helm();
        var at = dir.Replace('\\', '/');
        var wb = new Workbook($"table a from \"{at}/Helm.log\"\n  format \"{{time:datetime}} {{tz}} [{{level}}] [{{writer}}] {{message}}\"\n"
            + $"table b from \"{at}/Helm.log\"\n  format \"{{time:datetime}} {{tz}} [{{level}}] [{{writer}}] {{message}}\"\n"
            + $"table c from \"{at}/*_UiPath.Studio.log\"\n  day fileDate()\n  format \"{{time:time}} => [{{level}}] [{{writer}}] [{{thread}}] {{message}}\"\n", ".");
        // (Said when the book is written, not at each reading of it: Round 9.)
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR238");
        // (A folder in the user's own is written with the variable of it, for the book to be read on another's PC: Round 13.)
        // (Linux and macOS have no LOCALAPPDATA: there the folder is written as it is.)
        var local = Environment.GetEnvironmentVariable("LOCALAPPDATA")?.Replace('\\', '/').TrimEnd('/');
        var folder = local is { Length: > 0 } && at.StartsWith(local + "/", StringComparison.OrdinalIgnoreCase) ? "%LOCALAPPDATA%" + at[local.Length..] : at;
        Assert.Contains($"3 paths begin with \"{folder}\": write `folder \"{folder}\"` once", wb.OneFolder());
    }

    [Fact]
    public void A_question_grouped_by_a_sources_column_names_it_by_the_column()
    {
        var wb = new Workbook(HelmAndStudio, Helm());
        var answer = wb.Query("u show count() by h.writer");
        Assert.Contains("rows writer = h.writer", answer);
        Assert.DoesNotContain("h_writer", answer);
    }

    // ---- the ninth time (DESIGN.md §11.109) ----

    const string HelmBook = "table h from \"Helm.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\n  mark where level = \"Error\"\n";

    [Fact]
    public void Where_narrows_the_table_around_and_marked_look_in()
    {
        var wb = new Workbook(HelmBook, Helm());
        Assert.Contains("h: 3 rows after 30s of 1 moments", wb.Query("h around 2026-12-02 15:08:30 after 30s"));
        var narrowed = wb.Query("h where level = \"Information\" around 2026-12-02 15:08:30 after 30s");
        Assert.Contains("h where level = \"Information\": 2 rows after 30s of 1 moments", narrowed);
        Assert.DoesNotContain("OpenProject", narrowed);
        // (`where` after the window: the same question, either order. DESIGN.md §11.360.)
        Assert.Equal(narrowed, wb.Query("h around 2026-12-02 15:08:30 after 30s where level = \"Information\""));
        Assert.Contains("(2 rows", wb.Query("h where level != \"Error\" marked before 30s"));
        Assert.Equal(wb.Query("h where level != \"Error\" marked before 30s"), wb.Query("h marked before 30s where level != \"Error\""));
        Assert.Contains("cannot", wb.Query("h where level = = around 2026-12-02 15:08:30 after 30s"));
    }

    [Fact]
    public void The_where_forms_pass_the_check_before_the_book_is_read()
    {
        var dir = Helm();
        var path = Path.Combine(dir, "b.soro");
        Assert.True(BookWriter.Propose(path, HelmBook, null).Written);
        Assert.Contains("2 rows after 30s", Soro.Mcp.BookTools.Query(path, "h where level = \"Information\" around 2026-12-02 15:08:30 after 30s"));
        Assert.Contains("2 rows after 30s", Soro.Mcp.BookTools.Query(path, "h around 2026-12-02 15:08:30 after 30s where level = \"Information\""));
        // (Without the last line, how long it took: "answered in 0.02 s" against "0.00 s".)
        static string Rows(string said) => System.Text.RegularExpressions.Regex.Replace(said, @"\n\((?:answered|calculated) in [^\n]*$", "");
        Assert.Equal(Rows(Soro.Mcp.BookTools.Query(path, "h where level = \"Information\" marked within 2s")), Rows(Soro.Mcp.BookTools.Query(path, "h marked within 2s where level = \"Information\"")));
    }

    [Fact]
    public void The_rows_of_several_moments_are_shown_under_each()
    {
        var wb = new Workbook(HelmBook, Helm());
        var answer = wb.Query("h around 2026-12-02 15:08:30.860, 2026-12-02 15:08:49.915, 2026-12-02 15:08:49.915 within 1s");
        Assert.Contains("of 2 moments", answer);
        Assert.Contains("― 2026-12-02 15:08:30.86: 2 rows", answer.Replace("15:08:30.860", "15:08:30.86"));
        Assert.Contains(": 1 rows", answer);
    }

    [Fact]
    public void A_row_of_a_file_is_named_by_its_place()
    {
        var wb = new Workbook(HelmBook + "value 失敗 = h[\"Helm.log:3\"].message\nvalue 無 = h[\"Helm.log:99\"].message\n", Helm());
        Assert.StartsWith("[Trace:UiPath.Studio.Helm] OpenProject failed", wb.Format(wb.Evaluate("失敗")));
        Assert.Contains("no row of 'h' is at Helm.log:99", Assert.IsType<ErrorValue>(wb.Evaluate("無")).Message);
        Assert.StartsWith("h row 3, level is data from Helm.log", wb.Explain("h[\"Helm.log:3\"].level"));
    }

    [Fact]
    public void A_pivot_every_day_has_a_row_for_a_day_no_row_has()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-12-01 10:00:00 Info one\n2026-12-01 11:00:00 Info two\n2026-12-04 10:00:00 Info three\n");
        var wb = new Workbook("table t from \"a.log\"\n  format \"{time:datetime} {level} {message}\"\npivot 日毎 from t\n  rows 日 = time.date every day\n  col n = count()\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var p = wb.FindTable("日毎")!;
        Assert.Equal(4, p.RowCount);
        Assert.Equal(["2", "0", "0", "1"], Enumerable.Range(0, 4).Select(r => wb.Format(wb.GetCell(p, r, p.Find("n")!)).Trim()));
        var wrong = new Workbook("table t from \"a.log\"\n  format \"{time:datetime} {level} {message}\"\npivot level毎 from t\n  rows level every day\n  col n = count()\n", dir);
        Assert.Contains(wrong.Diagnostics, d => d.Code == "SR241");
    }

    [Fact]
    public void A_column_the_format_reads_that_no_row_holds_is_said()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-12-01 10:00:00 [Info] one\n2026-12-01 11:00:00 [Info] two\n");
        var wb = new Workbook("table t from \"a.log\"\n  format \"{time:datetime} [{level}] [{操作}]? {message}\"\n", dir);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR239");
        Assert.Equal("操作", said.Column);
    }

    [Fact]
    public void Inspect_says_why_a_database_cannot_be_read_and_a_log_written_in_turn_begins_where_the_file_does()
    {
        var dir = TestDirs.New();
        File.WriteAllBytes(Path.Combine(dir, "x.db"), [.. "SQLite format 3\0"u8.ToArray(), .. new byte[64]]);
        Assert.Contains("x.db cannot be read as a database of SQLite", Inspector.Describe(Path.Combine(dir, "x.db")));
        File.WriteAllText(Path.Combine(dir, "Robot.log"), "2026-12-01 10:00:00 [Info] one\n2026-12-01 11:00:00 [Info] two\n");
        File.WriteAllText(Path.Combine(dir, "Robot1.log"), "2026-11-30 10:00:00 [Info] zero\n");
        Assert.Contains("written in turn with Robot1.log", Inspector.Describe(Path.Combine(dir, "Robot.log")));
    }

    // ---- the tenth time (DESIGN.md §11.110) ----

    [Fact]
    public void The_files_of_a_log_written_in_turn_are_read_in_the_order_of_their_times()
    {
        var dir = TestDirs.New();
        // (By their names: Robot.log, Robot0.log, Robot1.log. By their times: Robot1, Robot0, Robot.)
        File.WriteAllText(Path.Combine(dir, "Robot.log"), "2026-12-08T10:00:00+09:00 => [INFO] latest\n");
        File.WriteAllText(Path.Combine(dir, "Robot0.log"), "2026-12-01T10:00:00+09:00 => [INFO] middle\n");
        File.WriteAllText(Path.Combine(dir, "Robot1.log"), "2026-11-25T10:00:00+09:00 => [INFO] oldest\n");
        var wb = new Workbook("table r from \"Robot*.log\"\n  format \"{time:datetime} => [{level}] {message}\"\n", dir);
        Assert.Equal("\"Robot1.log:1\"", wb.Query("first(r).at").Split("=> ")[^1].Trim());
        Assert.Equal("latest", wb.Format(wb.Evaluate("last(r).message")));
        // (Files named one by one: in the order written.)
        var named = new Workbook("table r from \"Robot.log\", \"Robot1.log\"\n  format \"{time:datetime} => [{level}] {message}\"\n", dir);
        Assert.Equal("latest", named.Format(named.Evaluate("first(r).message")));
    }

    [Fact]
    public void Inspect_counts_the_tags_over_the_whole_file_and_leaves_the_message_in_its_last_column()
    {
        var dir = TestDirs.New();
        var lines = new System.Text.StringBuilder();
        for (int i = 0; i < 2500; i++) lines.Append($"2026-12-08T18:06:{i % 60:00}+09:00 => [INFO] [UiPath.RobotJS.UserHost] [UiPath.RobotJS.UserHost] [25.10.20.0]\nSystem.TimeoutException: Connect timed out.\n");
        lines.Append("2026-12-10T14:14:35+09:00 => [INFO] [UiPath.Service.UserHost] [UiPath.Service.UserHost] [25.10.20.0] [RobotService.ConnectOrchestrator] [] [00-80e1]\nConnected\n");
        File.WriteAllText(Path.Combine(dir, "Robot.log"), lines.ToString());
        var said = Inspector.Describe(Path.Combine(dir, "Robot.log"));
        // (The line of six stands after the first 2,000: counted all the same.)
        Assert.Contains("[{version}] [{tag4}]? [{tag5}]? [{tag6}]? {message}", said);
        Assert.DoesNotContain("rest body", said);
        Assert.Contains("it is message, for the format reads every [tag]", said);
        var wb = new Workbook("table r from \"Robot.log\"\n  format \"{time:datetime} => [{level}] [{writer}] [{tag2}] [{版}] [{tag4}]? [{tag5}]? [{tag6}]? {message}\"\n", dir);
        Assert.Equal("2,500", wb.Format(wb.Evaluate("count(r where message = \"System.TimeoutException: Connect timed out.\")")));
    }

    [Fact]
    public void A_kind_written_as_a_keyword_under_a_chart_is_said_as_its_two_lines()
    {
        var wb = new Workbook("table t\n  key k\n  col n : number\n  - a, 1\nchart c from t\n  line n, m\n", ".");
        Assert.Contains(wb.Diagnostics, d => d.Message.Contains("`kind line`, then `y n, m`"));
    }

    [Fact]
    public void A_quote_between_backticks_is_its_value_as_code()
    {
        var wb = new Workbook(HelmBook, Helm());
        Assert.Equal("at `Helm.log:3`", wb.Embed("at `{{ last(h).at }}`"));
        Assert.Equal("`{{ x }}` and {{ y }}", wb.Embed("`\\{{ x }}` and \\{{ y }}"));
        Assert.Contains("does not go between backticks", wb.Embed("`{{ h }}`"));
        Assert.Equal("~~~\n{{ count(h) }}\n~~~", wb.Embed("~~~\n{{ count(h) }}\n~~~"));
    }

    [Fact]
    public void A_cell_of_many_lines_in_a_quoted_table_is_its_first_line()
    {
        var wb = new Workbook(HelmBook, Helm());
        var table = wb.Embed("{{ h show message where level = \"Error\" }}");
        Assert.Contains("OpenProject failed (+1 lines)", table);
        Assert.DoesNotContain("FileNotFoundException", table);
    }

    [Fact]
    public void An_edit_of_a_block_writes_the_whole_of_it_anew()
    {
        var dir = Helm();
        var path = Path.Combine(dir, "b.soro");
        Assert.True(BookWriter.Propose(path, HelmBook + "\npage findings\n  An old line with \"quotes\" and \\ in it.\n\ntable e from h\n  where level = \"Error\"\n", null).Written);
        var (written, message) = BookWriter.Propose(path, null, [new TextEdit("", "page findings\n  新しいfindings: {{ count(e) }} 件", Block: "page findings")]);
        Assert.True(written, message);
        var text = File.ReadAllText(path);
        Assert.Contains("page findings\n  新しいfindings: {{ count(e) }} 件\n\ntable e from h\n", text);
        Assert.DoesNotContain("An old line", text);
        // (Taken out; a block that is not there, said.)
        Assert.True(BookWriter.Propose(path, null, [new TextEdit("", "", Block: "page findings")]).Written);
        Assert.DoesNotContain("page findings", File.ReadAllText(path));
        Assert.Contains("no block of the book starts `page 無い`", BookWriter.Propose(path, null, [new TextEdit("", "x", Block: "page 無い")]).Message);
    }

    [Fact]
    public void A_time_in_a_calculated_column_is_not_taken_for_its_type()
    {
        var wb = new Workbook("table t\n  key k\n  col time : datetime\n  col a = if(time < 2026-12-02 15:08:38, \"前\", time < 2026-12-04T00:17:31, \"中\", \"後\")\n  col b = (time - 2026-12-02 00:00).hours : number\n  - x, 2026-12-02 10:00:00\n  - y, 2026-12-03 10:00:00\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("t")!;
        Assert.Equal(["前", "中"], Enumerable.Range(0, 2).Select(r => wb.Format(wb.GetCell(t, r, t.Find("a")!)).Trim()));
        Assert.Equal("10", wb.Format(wb.GetCell(t, 0, t.Find("b")!)).Trim());
    }

    [Fact]
    public void What_a_column_that_cannot_be_read_takes_from_it_is_not_said_again()
    {
        var wb = new Workbook("table t\n  key k\n  col n : number\n  col stretch = if(n < 1, \"a\" \"b\")\n  col m = stretch\n  - x, 1\npivot p from t\n  rows stretch\n  col c = count()\ncheck sum(t.stretch) = 0\n", TestDirs.New());
        var errors = wb.Diagnostics.Where(d => d.Severity == Severity.Error).ToList();
        Assert.Equal("SR111", Assert.Single(errors).Code);
    }

    [Fact]
    public void Runs_numbers_the_rows_by_the_silences_between_them()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-12-01 10:00:00 A one\n2026-12-01 10:01:00 B one\n2026-12-01 10:02:00 A two\n2026-12-01 11:00:00 A three\n2026-12-01 11:03:00 B two\n");
        var wb = new Workbook("table t from \"a.log\"\n  format \"{time:datetime} {writer} {message}\"\n  col 塊 = runs(time gap 10min)\n  col 各 = runs(time gap 30min by writer)\npivot active from t\n  where writer = \"A\"\n  rows stretch = runs(time gap 5min where writer = \"A\")\n  col began = min(time)\n  col ended = max(time)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("t")!;
        Assert.Equal(["1", "1", "1", "2", "2"], Enumerable.Range(0, 5).Select(r => wb.Format(wb.GetCell(t, r, t.Find("塊")!)).Trim()));
        Assert.Equal(["1", "1", "1", "2", "2"], Enumerable.Range(0, 5).Select(r => wb.Format(wb.GetCell(t, r, t.Find("各")!)).Trim()));
        Assert.Equal(2, wb.FindTable("active")!.RowCount);
        Assert.Contains("write runs(time gap 5min)", new Workbook("table t from \"a.log\"\n  format \"{time:datetime} {writer} {message}\"\n  col 塊 = runs(time)\n", dir).Diagnostics.First(d => d.Code == "SR111").Message);
    }

    [Fact]
    public void A_row_named_by_its_place_with_its_folder_is_a_mark_with_its_columns()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "internal"));
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-12-01 10:00:00 Info outer\n");
        File.WriteAllText(Path.Combine(dir, "internal", "a.log"), "2026-12-01 09:00:00 Info stop\n2026-12-01 09:05:00 Info start\n");
        var wb = new Workbook("table t from \"a.log\", \"internal/a.log\"\n  format \"{time:datetime} {level} {message}\"\nmark 停止 = t[\"internal/a.log:1\"]\nmark 起動 = t[\"internal/a.log:2\"]\nvalue 間 = 起動.time - 停止.time\nmark 二つ = t[\"a.log:1\"]\n", dir);
        Assert.Equal("stop", wb.Format(wb.Evaluate("停止.message")).Trim());
        Assert.Equal("0:05:00", wb.Format(wb.Evaluate("間")).Trim());
        Assert.Contains("names 2 files", Assert.IsType<ErrorValue>(wb.Evaluate("二つ")).Message);
    }

    // A log of two writers, the one (Svc) silent while the other (Js) goes on, in a folder with a blank in its name.
    static string TwoWriters()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "My Logs"));
        File.WriteAllText(Path.Combine(dir, "My Logs", "a.log"), "2026-12-01 10:00:00 Info Svc heartbeat\n2026-12-01 10:01:00 Info Svc heartbeat\n2026-12-01 10:02:00 Warn Js 429 Too Many Requests\n2026-12-01 10:02:00 Error Js 429 Too Many Requests\n2026-12-01 10:30:00 Info Js Connect timed out\n2026-12-01 10:31:00 Info Js Connect timed out\n2026-12-01 11:00:00 Info Svc heartbeat\n2026-12-01 11:01:00 Fatal Svc crashed\n2026-12-01 11:20:00 Info Js Connect timed out\n");
        return dir;
    }
    const string TwoWritersBook = "table t from \"My Logs/a.log\"\n  format \"{time:datetime} {level} {writer} {message}\"\n";

    [Fact]
    public void Show_goes_with_around_and_marked_and_the_rows_of_each_mark_come_under_it()
    {
        var wb = new Workbook(TwoWritersBook + "mark at \"My Logs/a.log:3\", \"a.log:8\"\n", TwoWriters());
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var around = wb.Query("t show time, message where writer = \"Js\" around 2026-12-01 10:02:00, 2026-12-01 11:20:00 within 1min");
        Assert.Contains("― 2026-12-01 11:20:00: 1 rows", around);
        Assert.DoesNotContain("level", around);
        var marked = wb.Query("t show time, level marked within 1min");
        Assert.Contains("― 2026-12-01 10:02:00: 3 rows", marked);
        Assert.Contains("― 2026-12-01 11:01:00: 2 rows", marked);
        Assert.Contains("★  2026-12-01 11:01:00  Fatal", marked);
        Assert.DoesNotContain("message", marked);
    }

    [Fact]
    public void Each_where_line_keeps_fewer_rows()
    {
        var wb = new Workbook(TwoWritersBook + "table 注意 from t\n  where level = \"Error\" or message has \"crashed\"\n  where not (message has \"429\")\n", TwoWriters());
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var t = wb.FindTable("注意")!;
        Assert.Equal(1, t.RowCount);
        Assert.Equal("crashed", wb.Format(wb.GetCell(t, 0, t.Find("message")!)).Trim());
    }

    [Fact]
    public void A_window_of_a_pivot_s_rows_says_the_rows_of_its_where()
    {
        // (A pivot's `where` reaches no window: under it one says its rows, or is refused. DESIGN.md §11.359.)
        Assert.Contains("those the condition keeps, `runs(time gap 5min where writer = \"Svc\")`", new Workbook(TwoWritersBook + "pivot active from t\n  where writer = \"Svc\"\n  rows stretch = runs(time gap 5min)\n  col began = min(time)\n", TwoWriters()).Diagnostics.Single(d => d.Code == "SR110").Message);
        var wb = new Workbook(TwoWritersBook + "pivot active from t\n  where writer = \"Svc\"\n  rows stretch = runs(time gap 5min where writer = \"Svc\")\n  col began = min(time)\n  col ended = max(time)\ntable 停止 from active\n  col 長さ = began - (prev(ended) ?? began)\ntable タイムアウト from t\n  where message has \"timed out\"\ncheck count(タイムアウト where count(active where began <= this.time and this.time <= ended) > 0) = 0\nvalue 間 = text(active[2].began - active[1].ended, \"h時間m分\")\n", TwoWriters());
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var p = wb.FindTable("active")!;
        Assert.Equal(["1", "2"], Enumerable.Range(0, p.RowCount).Select(r => wb.Format(wb.GetCell(p, r, p.Find("stretch")!)).Trim()));
        Assert.Equal("0時間59分", wb.Format(wb.Evaluate("間")).Trim('"', ' '));
        var stop = wb.FindTable("停止")!;
        Assert.Equal("0:59:00", wb.Format(wb.GetCell(stop, 1, stop.Find("長さ")!)).Trim());
    }

    [Fact]
    public void Levels_are_compared_by_how_grave_they_are()
    {
        // (By their letters "Error" and "Fatal" came before "Warn"; it was refused then, and `in (…)` written each time:
        // four times in one book. DESIGN.md §11.112, §11.130.)
        var wb = new Workbook(TwoWritersBook + "  col 重 = level(level)\nvalue 上 = count(t where 重 in (\"Warn\", \"Error\", \"Fatal\"))\nvalue 以上 = count(t where 重 >= \"Warn\")\nvalue 未満 = count(t where 重 < \"Warn\")\nvalue 最大 = max(t.重)\n", TwoWriters());
        Assert.Equal("3", wb.Format(wb.Evaluate("上")).Trim());
        Assert.Equal("3", wb.Format(wb.Evaluate("以上")).Trim());
        Assert.Equal(wb.FindTable("t")!.RowCount - 3, ((NumberValue)wb.Evaluate("未満")).N);
        Assert.Equal("Fatal", wb.Format(wb.Evaluate("最大")).Trim('"'));
        // A level as the log writes it, not as `level()` does: said, not compared by its letters.
        Assert.Contains("\"Warn\", not \"WARNING\"", Assert.IsType<ErrorValue>(wb.Evaluate("count(t where 重 >= \"WARNING\")")).Message);
        // Listed in that order: by a pivot, across one, and by `sort`.
        var across = wb.Query("t show count() by 重");
        var listed = new Workbook(TwoWritersBook + "  col 重 = level(level)\npivot p from t\n  rows writer\n  across 重\n  cell count()\ntable s from t\n  sort 重 desc\n", TwoWriters());
        var names = listed.FindTable("p")!.Columns.Where(c => c.Kind == ColumnKind.Cell).Select(c => c.Name).ToList();
        Assert.Equal(names.OrderBy(n => Array.IndexOf(new[] { "Trace", "Debug", "Info", "Warn", "Error", "Fatal" }, n)), names);
        Assert.Equal("Fatal", listed.Format(listed.GetCell(listed.FindTable("s")!, 0, listed.FindTable("s")!.Find("重")!)).Trim());
        // Written out to Excel, which compares letters: as values.
        var book = new Workbook(TwoWritersBook + "  col 重 = level(level)\n  col 重い = 重 >= \"Warn\"\n", TwoWriters());
        Assert.Throws<NotSupportedException>(() => new ExcelFormula(book, x => x.Name, v => v).ForColumn(book.FindTable("t")!, book.FindTable("t")!.Find("重い")!));
    }

    [Fact]
    public void Edits_after_a_whole_text_that_was_refused_are_told_it_was_not_written()
    {
        var dir = TwoWriters();
        var path = Path.Combine(dir, "a.soro");
        Assert.True(BookWriter.Propose(path, TwoWritersBook, null).Written);
        Assert.False(BookWriter.Propose(path, TwoWritersBook + "table 注意 from t\n  where (message has\n", null).Written);
        var (written, message) = BookWriter.Propose(path, null, [new TextEdit("", "table 注意 from t\n  where level = \"Error\"\n", Block: "table 注意")]);
        Assert.False(written);
        Assert.Contains("was refused, so it was not written", message);
    }

    [Fact]
    public void The_where_of_a_question_reaches_no_window_of_its_keys_and_shows()
    {
        var wb = new Workbook(TwoWritersBook, TwoWriters());
        Assert.Contains("say which it goes along", wb.Query("t show began = min(time) where writer = \"Svc\" by stretch = runs(time gap 5min)"));
        var grouped = wb.Query("t show began = min(time), ended = max(time) where writer = \"Svc\" by stretch = runs(time gap 5min where writer = \"Svc\") sort began");
        Assert.Contains("— 2 groups", grouped);
        Assert.Contains("    rows stretch = runs(time gap 5min where writer = \"Svc\")\n", grouped.Replace("\r\n", "\n"));
        var listed = wb.Query("t show time, n = runs(time gap 5min where writer = \"Svc\") where writer = \"Svc\"");
        Assert.Contains("2026-12-01 11:01:00  2", listed);
    }

    [Fact]
    public void The_run_before_in_a_pivot_says_how_long_it_was_down()
    {
        var wb = new Workbook(TwoWritersBook + "pivot active from t\n  where writer = \"Svc\"\n  rows stretch = runs(time gap 5min where writer = \"Svc\")\n  col began = min(time)\n  col ended = max(time)\n  col 止まった = prev(ended)\n  col 止まっていた = began - prev(ended)\n", TwoWriters());
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var p = wb.FindTable("active")!;
        Assert.Equal("2026-12-01 10:01:00", wb.Format(wb.GetCell(p, 1, p.Find("止まった")!)).Trim());
        Assert.Equal("0:59:00", wb.Format(wb.GetCell(p, 1, p.Find("止まっていた")!)).Trim());
        // (Before the first run, none: not 0:00:00.)
        Assert.Equal("", wb.Format(wb.GetCell(p, 0, p.Find("止まっていた")!)).Trim());
    }

    // `next(時刻) - 時刻` on the last row: nothing lies between it and a row that is not there. (It was SR301, and one such
    // row failed whatever was asked of the column; `?? 時刻` made a silence of 0 s of it. DESIGN.md §11.123.)
    [Fact]
    public void What_lies_between_a_row_and_one_that_is_not_there_is_empty()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "at,thr,n\n2026-12-01 10:00:00,a,100\n2026-12-01 10:00:10,b,110\n2026-12-01 10:00:40,a,99\n");
        string Column(Workbook wb, string name) => string.Join("|", Enumerable.Range(0, 3).Select(r => wb.GetCell(wb.FindTable("t")!, r, wb.FindTable("t")!.Find(name)!) is ErrorValue e ? e.Code : wb.Format(wb.GetCell(wb.FindTable("t")!, r, wb.FindTable("t")!.Find(name)!)).Trim()));
        var wb = new Workbook("table t from \"a.csv\"\n  col 次まで = next(at) - at\n  col 前から = at - prev(at by thr)\n  col 両側 = next(at) - prev(at)\n  col 秒 = (next(at) - at).seconds\n  col 分 = (next(at) - at) / 1min\n  col 伸び = round(n / prev(n) - 1, 2) : %\n  col 逆 = -(next(n) - n)\n  col 零 = (next(at) - at) ?? 0s\n"
            + "value 中央 = median(t.次まで)\nvalue 直接 = median(next(t.at) - t.at)\nvalue 最短 = min(t.次まで)\nvalue 平均 = avg(t.次まで where t.次まで is not empty)\n", dir);
        Assert.Equal("0:00:10|0:00:30|", Column(wb, "次まで"));
        Assert.Equal("||0:00:40", Column(wb, "前から"));
        Assert.Equal("|0:00:40|", Column(wb, "両側"));
        Assert.Equal("10|30|", Column(wb, "秒"));
        Assert.Equal("|10%|-10%", Column(wb, "伸び"));
        Assert.Equal("-10|11|", Column(wb, "逆"));
        Assert.Equal("0:00:10|0:00:30|0:00:00", Column(wb, "零"));
        Assert.Equal(("0:00:20", "0:00:10", "0:00:20"), (wb.Format(wb.Evaluate("中央")), wb.Format(wb.Evaluate("最短")), wb.Format(wb.Evaluate("平均"))));

        // What is not of the two rows is said as it was: a sum that begins nowhere, a cell that is empty, a row that is there
        // with an empty cell, a comparison. What reads the cell of such a difference reads what the formula left there, and
        // is empty as the two are in one formula (it was a mistake, "an empty cell is not zero": DESIGN.md §11.464).
        File.WriteAllText(Path.Combine(dir, "b.csv"), "at,n\n2026-12-01 10:00:00,1\n,2\n2026-12-01 10:00:40,3\n");
        var strict = new Workbook("table t from \"b.csv\"\n  col 次まで = next(at) - at\n  col 残 = prev(残) + n\n  col 長い = next(n) - n > 1\n  col 差 = next(n) - n\n  col 倍 = 差 * 2\n", dir);
        Assert.Equal("SR301|SR301|", Column(strict, "次まで"));
        Assert.StartsWith("SR301", Column(strict, "残"));
        Assert.Equal("false|false|SR301", Column(strict, "長い"));
        Assert.Equal("2|2|", Column(strict, "倍"));
        Assert.Contains(strict.Diagnostics, d => d.Message.Contains("'prev(残)' is empty") && d.Message.Contains("?? <value>"));
    }

    // What is empty for a row that is not there is that in its cell: a column that reads the cell calculates what one
    // formula of the two calculates. `col took = ended - began` and then `took / 1min`, in the pair or in a table made
    // from it, was "an empty cell is not zero" on every row nothing ended, where `(ended - began) / 1min` is empty;
    // `col 前 = prev(at)` and `at - 前` the same on the first row. What is said of an empty cell as ever: a comparison, a
    // sum that begins nowhere, `sum` and `avg` over the column. DESIGN.md §11.464.
    [Fact]
    public void What_a_column_is_empty_of_is_read_from_its_cell_as_from_the_formula()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "at,job,what,n\n2026-12-01 10:00:00,j1,start,1\n2026-12-01 10:02:00,j1,end,2\n2026-12-01 10:03:00,j2,start,4\n");
        const string book = """
            table t from "a.csv"
              time at
              col 前 = prev(at)
              col 間 = at - 前
              col 間秒 = 間 / 1s
              col 一式 = (at - prev(at)) / 1s
              col 次 = next(n)
              col 和 = 次 + n

            pair jobs from t
              start began = what = "start"
              end ended = what = "end"
              by job
              col took = ended - began
              col mins = took / 1min
              col one = (ended - began) / 1min
              col twice = mins * 2
              col secs = took.seconds + 1
              col long = took > 1min
              col or0 = mins ?? 0

            table slow from jobs
              col hours = round(took / 1h, 2)
              col more = twice + 1

            value longest = max(jobs.ended - jobs.began)
            value all = sum(jobs.mins)
            value some = sum(jobs.mins where mins is not empty)
            value none = count(jobs where mins is empty)

            """;
        var wb = new Workbook(book, dir);
        string Column(string table, string name) => string.Join("|", Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(name)!) is ErrorValue e ? e.Code : wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(name)!)).Trim()));
        Assert.Equal("|120|60", Column("t", "間秒"));
        Assert.Equal(Column("t", "一式"), Column("t", "間秒"));
        Assert.Equal("3|6|SR301", Column("t", "和"));
        Assert.Equal("2|", Column("jobs", "mins"));
        Assert.Equal(Column("jobs", "one"), Column("jobs", "mins"));
        Assert.Equal("4|", Column("jobs", "twice"));
        Assert.Equal("121|", Column("jobs", "secs"));
        Assert.Equal("true|SR301", Column("jobs", "long"));
        Assert.Equal("2|0", Column("jobs", "or0"));
        Assert.Equal("0.03|", Column("slow", "hours"));
        Assert.Equal("5|", Column("slow", "more"));
        Assert.Equal("0:02:00", wb.Format(wb.Evaluate("longest")));
        Assert.True(wb.Evaluate("all") is ErrorValue { Code: "SR306" });
        Assert.Equal(("2", "1"), (wb.Format(wb.Evaluate("some")), wb.Format(wb.Evaluate("none"))));
        // (A row comes that ends the second: the cells that were empty of it are worked out again, as a book opened anew has them.)
        string path = Path.Combine(dir, "b.soro");
        File.WriteAllText(path, book);
        static string Seen(string p) { var kept = BookCache.Get(p).Book; lock (kept) return Equivalence.Seen(kept); }
        Assert.Equal(Equivalence.Seen(new Workbook(book, dir)), Seen(path));
        File.AppendAllText(Path.Combine(dir, "a.csv"), "2026-12-01 10:04:30,j2,end,8\n");
        Assert.Equal(Equivalence.Seen(new Workbook(book, dir)), Seen(path));
        Assert.Contains("1.5", Seen(path));
    }

    // A table that takes its rows from a pivot has the rows of the pivot, each the time from the first of the rows it is
    // made of to the last, as a table made from a pair has the pair's: whatever is said of a time says the same of the
    // two. They were moments, when each began: `at` a mark was the rows begun at that very time (1 where the pivot has
    // 2), `during` a row of it was refused, `after` one was after it began, and `at` and `around` one took a moment the
    // pivot's row refuses to be. DESIGN.md §11.465.
    [Fact]
    public void A_table_made_from_a_pivot_has_the_rows_of_the_pivot_whatever_is_said_of_their_time()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,kind,n,at\n1,a,3,2026-12-01 10:00:00\n2,b,1,2026-12-01 10:01:00\n3,a,2,2026-12-01 10:02:00\n4,b,5,2026-12-01 10:03:00\n5,a,2,2026-12-01 10:04:00\n6,c,4,2026-12-01 10:05:00\n");
        var wb = new Workbook("""
            table t from "t.csv"
              key id
              time at

            mark m = first(t where id = 2)

            pivot p from t
              rows kind
              col last = max(at)
              col first = min(at)
              col n = count()

            table x from p

            table y from p
              where n > 1
              sort n desc
              col span = last - first

            table z from y
              where kind = "b"

            """, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (The answer alone: not what is said under it of rows of the very time of the mark.)
        string Says(string question) => System.Text.RegularExpressions.Regex.Replace(wb.Query(question), @"^.*=> ", "", System.Text.RegularExpressions.RegexOptions.Singleline).Split('\n')[0].Trim();
        // What is asked of a row of the pivot, of the same row of each table made from it: the answer of the pivot (a
        // refusal: that it is refused), and what it is.
        (string Asked, string Answer)[] of =
        [
            ("count(t where after {0}[\"b\"])", "2"), ("count(t where before {0}[\"b\"])", "1"), ("count(t where during {0}[\"b\"])", "3"),
            ("count(t where during {0}[\"a\"] to {0}[\"b\"])", "4"), ("count(t where at {0}[\"b\"])", "refused"), ("count(t where around {0}[\"b\"] within 1min)", "refused"),
            ("count(t where around {0} within 1min)", "refused"), ("count(t where during {0}[\"b\"] to next)", "refused"),
            ("count({0} where at m)", "2"), ("first({0} at m).kind", "\"a\""), ("count({0} where after m)", "1"), ("count({0} where before m)", "1"),
            ("count({0} where around m within 1min)", "2"), ("count({0} where during m to next)", "1"),
        ];
        foreach (var (asked, answer) in of)
            foreach (string table in new[] { "p", "x" })
            {
                string said = Says(string.Format(asked, table));
                Assert.Equal((asked, table, answer), (asked, table, said.Contains("SR303") || said.Contains("error") ? "refused" : said));
            }
        // (Of what a `where` and a `sort` keep of them, the rows kept: `y` has those of "a" and "b", `z` the one of "b".)
        Assert.Equal(("3", "2", "\"a\""), (Says("count(t where during y[\"b\"])"), Says("count(y where at m)"), Says("first(y at m).kind")));
        Assert.Equal(("3", "1", "2"), (Says("count(t where during z[\"b\"])"), Says("count(z where at m)"), Says("count(t where after first(z))")));
        Assert.Contains("'x', whose rows are those of the pivot 'p'", wb.Query("count(t where at x[\"b\"])"));

        // (A row comes that makes a row of the pivot last longer: what was asked of the table made from it is worked out
        // again, as a book opened anew has it.)
        string book = """
            table t from "t.csv"
              key id
              time at
              col running = count(x where at this)

            mark m = first(t where id = 2)

            pivot p from t
              rows kind
              col n = count()

            table x from p
              where n > 1

            value held = count(x where at m)
            value within = count(t where during x["b"])
            value later = count(t where after x["b"])

            """;
        string path = Path.Combine(dir, "b.soro");
        File.WriteAllText(path, book);
        static string Seen(string p) { var kept = BookCache.Get(p).Book; lock (kept) return Equivalence.Seen(kept); }
        Assert.Equal(Equivalence.Seen(new Workbook(book, dir)), Seen(path));
        File.AppendAllText(Path.Combine(dir, "t.csv"), "7,b,1,2026-12-01 10:06:00\n8,c,1,2026-12-01 10:07:00\n");
        string anew = Equivalence.Seen(new Workbook(book, dir));
        Assert.Equal(anew, Seen(path));
        var grown = new Workbook(book, dir);
        Assert.Equal(("2", "6", "1"), (grown.Format(grown.Evaluate("held")), grown.Format(grown.Evaluate("within")), grown.Format(grown.Evaluate("later"))));
    }

    [Fact]
    public void A_place_that_marks_no_row_is_said()
    {
        var wb = new Workbook(TwoWritersBook + "mark at \"a.log:3\", \"a.log:99\", \"b.log:1\"\n", TwoWriters());
        var said = wb.Diagnostics.Where(d => d.Code == "SR254").Select(d => d.Message).ToList();
        Assert.Equal(2, said.Count);
        Assert.Contains(said, m => m.Contains("no row begins at line 99 of a.log"));
        Assert.Contains(said, m => m.Contains("'b.log' names no file"));
    }

    [Fact]
    public void A_folder_is_written_with_a_variable_of_the_environment_and_its_rows_left_out_are_said_apart()
    {
        var dir = TwoWriters();
        Environment.SetEnvironmentVariable("SORO_TEST_LOGS_" + Path.GetFileName(dir), dir);
        var wb = new Workbook($"folder \"%SORO_TEST_LOGS_{Path.GetFileName(dir)}%/My Logs\"\ntable t from \"a.log\"\n  format \"{{time:datetime}} {{level}} {{writer}} {{message}}\"\npivot 組 from t\n  rows writer, level\n  col n = count()\n  sort writer\n", Path.Combine(dir, "elsewhere"));
        Assert.Equal(9, wb.FindTable("t")!.RowCount);
        var report = TextReport.Render(wb, 5);
        Assert.DoesNotContain("combinations", report);
        Assert.DoesNotContain("as `sort` and `top` say", report);
        Assert.Null(wb.OneFolder());
    }
    [Fact]
    public void Show_and_where_are_either_way_round_before_by()
    {
        var wb = new Workbook(TwoWritersBook, TwoWriters());
        string Same(string q) => wb.Query(q).Replace("\r\n", "\n");
        Assert.Equal(Same("t show time, message where writer = \"Js\" sort time desc top 2"), Same("t where writer = \"Js\" show time, message sort time desc top 2"));
        Assert.Equal(Same("t show count() where writer = \"Js\" by level sort level"), Same("t where writer = \"Js\" show count() by level sort level"));
        Assert.Equal(Same("t show time where writer = \"Js\" around 2026-12-01 10:02:00 within 1min"), Same("t where writer = \"Js\" show time around 2026-12-01 10:02:00 within 1min"));
        // (A text with the words in it is not moved: they are in quotes.)
        Assert.Contains("0 of 9 rows", Same("t show time where message = \"a where b show c\""));
        Assert.Contains("of the groups it is `having`", Same("t show count() by writer where count() > 1"));
    }
    [Fact]
    public void A_window_beside_other_keys_counts_the_rows_of_each_of_their_groups()
    {
        // (DESIGN.md §11.114: the runs of each writer, not of every row, where one's lines filled the other's silences.)
        var wb = new Workbook(TwoWritersBook + "pivot active from t\n  rows writer, stretch = runs(time gap 5min)\n  col began = min(time)\n  col ended = max(time)\n  col 止まっていた = began - (prev(ended by writer) ?? began)\n  sort began\n", TwoWriters());
        // (A combination no row stands behind, Svc's third run, which it never had, fails nowhere that is said.)
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var p = wb.FindTable("active")!;
        var svc = Enumerable.Range(0, p.RowCount).Where(r => wb.Format(wb.GetCell(p, r, p.Find("writer")!)) == "Svc" && wb.GetCell(p, r, p.Find("began")!) is not EmptyValue).ToList();
        Assert.Equal(["1", "2"], svc.Select(r => wb.Format(wb.GetCell(p, r, p.Find("stretch")!)).Trim()));
        Assert.Equal("0:59:00", wb.Format(wb.GetCell(p, svc[1], p.Find("止まっていた")!)).Trim());
        var asked = wb.Query("t show began = min(time), n = count() by writer, stretch = runs(time gap 5min) sort began").Replace("\r\n", "\n");
        Assert.Matches(@"Svc\s+2\s+2026-12-01 11:00:00\s+2", asked);
        Assert.Matches(@"Js\s+3\s+2026-12-01 11:20:00\s+1", asked);
        // (The runs of every row, split by writer: a column of the table, which is of all its rows.)
        var whole = new Workbook(TwoWritersBook + "  col 全stretch = runs(time gap 5min)\n", TwoWriters());
        Assert.Matches(@"Svc\s+3\s+2026-12-01 11:00:00", whole.Query("t show began = min(time) by writer, 全stretch sort began"));
        // (A key that is no column, beside a window: said, with how a column of it is made.)
        Assert.Contains("is no column to count them by", wb.Query("t show count() by 日 = time.date, stretch = runs(time gap 5min)"));
    }

    [Fact]
    public void A_window_beside_two_keys_looks_for_the_rows_of_a_group_once_not_on_every_row()
    {
        // (DESIGN.md §11.118: the rows of the first key were gone through again for each row, to match the second.)
        const int Rows = 16_000;
        var dir = TestDirs.New();
        // A silence of an hour in the middle. A cell of 版 that is empty, and one of 割 that failed, in the rows of Svc only.
        File.WriteAllText(Path.Combine(dir, "a.csv"), "time,writer,版,量\n" + string.Concat(Enumerable.Range(0, Rows).Select(i =>
            $"{new DateTime(2026, 12, 1).AddSeconds(i + (i < Rows / 2 ? 0 : 3600)):yyyy-MM-dd HH:mm:ss},{(i % 8 == 0 ? "Svc" : "Js")},{(i == 8 ? "" : i % 4 < 2 ? "1" : "2")},1\n")));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var wb = new Workbook("table t from \"a.csv\"\n  col 版 : text\n  col 割 = if(版 is empty, 1 / 0, 1)\n  col 同じ = sum(t.量 same writer, 版)\n  col 同じ割 = sum(t.量 same writer, 割)\n", dir);
        var asked = wb.Query("t show n = count(), 終わり = max(time) by writer, 版, stretch = runs(time gap 10min) sort writer").Replace("\r\n", "\n");
        Assert.Matches(@"Js\s+1\s+1\s+3,000\s", asked);
        Assert.Matches(@"Js\s+1\s+2\s+3,000\s", asked);
        Assert.Matches(@"Js\s+2\s+1\s+4,000\s", asked);
        Assert.Matches(@"Js\s+2\s+2\s+4,000\s", asked);
        Assert.Matches(@"Svc\s+1\s+1\s+999\s", asked);
        var t = wb.FindTable("t")!;
        for (int r = 0; r < Rows; r++) wb.GetCell(t, r, t.Find("同じ")!);
        Assert.Equal("6,000", wb.Format(wb.GetCell(t, 1, t.Find("同じ")!)).Trim());
        Assert.Equal("8,000", wb.Format(wb.GetCell(t, 2, t.Find("同じ")!)).Trim());
        Assert.Equal("1,999", wb.Format(wb.GetCell(t, 0, t.Find("同じ")!)).Trim());
        // (The cell that failed is none of the rows of Js: it stops those of Svc only.)
        Assert.Equal("14,000", wb.Format(wb.GetCell(t, 1, t.Find("同じ割")!)).Trim());
        Assert.IsType<ErrorValue>(wb.GetCell(t, 0, t.Find("同じ割")!));
        // (A second by itself, twenty among all the tests at once; the rows times the rows took three minutes by itself.)
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 90);
    }

    [Fact]
    public void What_a_group_comes_to_is_kept_only_where_no_row_that_asks_changes_it()
    {
        // (DESIGN.md §11.118: 100 rows of each 組, 量 from 1 to 100; more than are added up again on every row.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "組,区,量\n" + string.Concat(Enumerable.Range(0, 200).Select(i => $"{(i % 2 == 0 ? "甲" : "乙")},x,{i / 2 + 1}\n")));
        File.WriteAllText(Path.Combine(dir, "b.csv"), "番,組,区,上限\n1,甲,x,10\n2,甲,x,20\n3,乙,x,10\n4,丙,x,10\n");
        var wb = new Workbook("table t from \"a.csv\"\ntable u from \"b.csv\"\n  key 番\n  col 全 = sum(t.量 same 組, 区)\n  col 大 = count(t.量 where 量 > 90 same 組)\n  col 下 = sum(t.量 where 量 <= this.上限 same 組, 区)\n  col 率 = percentile(t.量 same 組, 50%)\n", dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error && d.Code is not ("SR303" or "SR304")));
        var u = wb.FindTable("u")!;
        string[] Cells(string column) => [.. Enumerable.Range(0, 3).Select(r => wb.Format(wb.GetCell(u, r, u.Find(column)!)).Trim())];
        Assert.Equal(["5,050", "5,050", "5,050"], Cells("全"));
        Assert.Equal(["10", "10", "10"], Cells("大"));
        Assert.Equal(["55", "210", "55"], Cells("下"));
        Assert.Equal("0", wb.Format(wb.GetCell(u, 3, u.Find("全")!)).Trim());
    }

    [Fact]
    public void What_a_question_waited_for_another_is_said_apart_from_what_it_took()
    {
        var dir = TwoWriters();
        var path = Path.Combine(dir, "a.soro");
        File.WriteAllText(path, TwoWritersBook);
        Assert.DoesNotContain("waited", Soro.Mcp.BookTools.Query(path, "count(t)"));
        var (book, _) = BookCache.Get(path);
        using var held = new ManualResetEventSlim();
        var other = new Thread(() => { lock (book) { held.Set(); Thread.Sleep(1500); } });
        other.Start();
        held.Wait();
        var answer = Soro.Mcp.BookTools.Query(path, "count(t)");
        other.Join();
        var said = System.Text.RegularExpressions.Regex.Match(answer, @"\(answered in ([\d.]+) s from .*\) \(and waited ([\d.]+) s before that");
        Assert.True(said.Success, answer);
        double Seconds(int g) => double.Parse(said.Groups[g].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(Seconds(2), 0.5, 60);
        Assert.True(Seconds(1) < Seconds(2), answer);
    }

    [Fact]
    public void A_level_is_read_as_level_writes_it_and_one_level_written_two_ways_is_said()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-12-01 10:00:00 [INFO] up\n2026-12-01 10:01:00 [WARN] slow\n2026-12-01 10:02:00 [ERROR] down\n");
        var raw = new Workbook("table t from \"a.log\"\n  format \"{time:datetime} [{level}] {message}\"\n", dir);
        Assert.Contains("\"INFO\" and \"Info\" are one level written two ways", raw.Query("count(t where level != \"Info\")"));
        Assert.Contains("(a format reads it so, {level:level}; a column of a file, typed `col level : level`)", raw.Query("count(t where level != \"Info\")"));
        // (A cell that is no column by its name has none to put there: `{t["x"].level:level}` was said. DESIGN.md §11.514.)
        Assert.Contains("compare level(first(t).level) with \"Info\" (a format reads it so, {NAME:level};", raw.Query("first(t).level = \"Info\""));
        Assert.Equal("2", raw.Query("count(t where level != \"INFO\")").Split("=> ")[^1].Trim());
        var read = new Workbook("table t from \"a.log\"\n  format \"{time:datetime} [{level:level}] {message}\"\n", dir);
        Assert.Equal("2", read.Query("count(t where level in (\"Warn\", \"Error\"))").Split("=> ")[^1].Trim());
        Assert.Equal("Warn", read.Format(read.GetCell(read.FindTable("t")!, 1, read.FindTable("t")!.Find("level")!)));
        Assert.Contains("[{level:level}]", Inspector.Describe(Path.Combine(dir, "a.log")));
    }

    [Fact]
    public void Inspect_says_which_kind_of_row_a_column_some_rows_fill_is_of()
    {
        var dir = TestDirs.New();
        var log = Path.Combine(dir, "x_Execution.log");
        File.WriteAllText(log, "{\"message\":\"P1 のsessionsがbeganされました。\",\"jobId\":\"a\",\"by\":\"Studio\"}\n{\"message\":\"P1 のsessionsがendedしました。\",\"jobId\":\"a\",\"secs\":3}\n{\"message\":\"P2 のsessionsがbeganされました。\",\"jobId\":\"b\",\"by\":\"Studio\"}\n{\"message\":\"P2 のsessionsがendedしました。\",\"jobId\":\"b\",\"secs\":2}\n");
        var said = Inspector.Describe(log);
        Assert.Contains("filled on the rows whose message is like \"P1 のsessionsがendedしました。\" or \"P2 のsessionsがendedしました。\" (2 of 4), and on no other: those rows are `where secs is not empty`", said);
        Assert.Contains("`where by is not empty`", said);
    }

    [Fact]
    public void A_row_is_named_by_a_mark_and_quoted_by_its_name_and_starred()
    {
        // (DESIGN.md §11.115: one line for the row a finding rests on, the page's and the preview's.)
        var wb = new Workbook(TwoWritersBook + "mark 落ちた = first(t where level = \"Fatal\")\nmark 無い = first(t where message has \"zzz\")\nmark 数 = count(t)\n", TwoWriters());
        Assert.Equal("2026-12-01 11:01:00", wb.Query("落ちた.time").Split("=> ")[^1].Trim());
        Assert.Contains("a.log:8", wb.Query("落ちた.at"));
        var t = wb.FindTable("t")!;
        Assert.True(wb.IsNamed(t, 7));
        Assert.Equal(1, Enumerable.Range(0, t.RowCount).Count(r => wb.IsNamed(t, r)));
        // Its name, for the grid to show by the row's number (DESIGN.md §3.47); no other row has one.
        Assert.Equal(["落ちた"], wb.MarkNames(t, 7));
        Assert.Empty(wb.MarkNames(t, 6));
        // The line that bookmarks it, for a press on its ★ to go to; a `mark at` of the same row comes after the name's.
        Assert.Equal(["mark 落ちた = first(t where level = \"Fatal\")"], wb.MarksNaming(t, 7).Select(m => m.At.Text.Trim()));
        Assert.Empty(wb.MarksNaming(t, 6));
        var both = new Workbook(TwoWritersBook + "mark at \"a.log:8\", \"a.log:2\"\nmark 落ちた = first(t where level = \"Fatal\")\n", TwoWriters());
        var looked = both.FindTable("t")!;
        Assert.Equal(["mark 落ちた = first(t where level = \"Fatal\")", "mark at \"a.log:8\", \"a.log:2\""], both.MarksNaming(looked, 7).Select(m => m.At.Text.Trim()));
        Assert.Equal(["mark at \"a.log:8\", \"a.log:2\""], Enumerable.Range(0, looked.RowCount).Where(r => r != 7).SelectMany(r => both.MarksNaming(looked, r)).Select(m => m.At.Text.Trim()));
        var said = wb.Diagnostics.Where(d => d.Code == "SR254").Select(d => d.Message).ToList();
        Assert.Contains(said, m => m.Contains("'無い' finds no row"));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR281" && d.Message.Contains("mark '数' is a plain number, not a row: a mark names a row"));
        Assert.Contains("mark 落ちた = a.log:8 of t", TextReport.Render(wb, 0));
    }

    [Fact]
    public void A_column_some_sources_have_is_said_with_how_it_is_named()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "x,ver\n1,v1\n2,v2\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "x\n3\n");
        var wb = new Workbook("table u from \"a.csv\" as a, \"b.csv\" as b\n  col x\n", dir);
        Assert.Contains("'ver' is a column of a: `a.ver` here", wb.Query("u show count() by ver"));
        Assert.Contains("'ver' is a column of a: `a.ver` here", wb.Query("count(u where ver = \"v1\")"));
        Assert.Contains("v2", wb.Query("u show x, a.ver"));
    }

    [Fact]
    public void What_a_column_is_read_as_is_of_the_cells_that_hold_something_wherever_they_are()
    {
        // (A tag only the later lines write was said "empty", and taken for one the format never reads. §11.115.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), string.Concat(Enumerable.Range(0, 30).Select(i => $"2026-12-01 10:{i:00}:00 [INFO] [Svc] beat\n")) + "2026-12-01 11:00:00 [INFO] [Svc] [Http] call\n");
        var wb = new Workbook("table t from \"a.log\"\n  format \"{time:datetime} [{level:level}] [{writer}] [{tag}]? {message}\"\n", dir);
        var report = TextReport.Render(wb, 5);
        Assert.Contains("tag text (from row 31)", report);
        Assert.DoesNotContain("tag empty", report);
    }

    [Fact]
    public void An_edit_that_changes_no_table_names_the_pages_it_left_as_they_were()
    {
        var dir = Helm();
        var path = Path.Combine(dir, "logs.soro");
        Assert.True(BookWriter.Propose(path, HelmAndStudio + "\npage findings\n  {{ count(u) }} rows\n\npage 次\n  to do\n", null).Written);
        var (written, message) = BookWriter.Propose(path, null, [new TextEdit("  to do", "  to do soon")]);
        Assert.True(written);
        Assert.Contains("page findings: as it was (soro_readBook gives it)", message);
        Assert.Contains("to do soon", message);
        var (_, changed) = BookWriter.Propose(path, null, [new TextEdit("  col message\n", "  col message\n  col 長さ = len(message)\n")]);
        // (A table changed: what a page quotes may be other now, and it is given again.)
        Assert.DoesNotContain("page findings: as it was", changed);
    }
}

