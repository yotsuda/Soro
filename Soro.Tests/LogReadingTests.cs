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

    const string Robot = "table robot from Robot.log\n  pattern \"^(?<時刻>\\S+) => \\[(?<重さ>\\w+)\\] (?<内容>.*)$\"\n\n";
    const string Uia = "table uia from x_UIAutomation.log\n  pattern \"^\\[(?<時刻>[^\\]]+)\\]\\[(?<level>\\w+)\\] - (?<内容>.*)$\"\n\n";

    [Fact]
    public void A_column_of_a_source_that_fails_on_every_row_is_said_once_with_the_source()
    {
        var wb = new Workbook(Robot + Uia + "table 全体 from robot as robot, uia as uia\n  col 日時\n    robot = datetime(left(時刻, 19), \"yyyy-MM-ddTHH:mm:ss\")\n    uia = 時刻\n", Logs());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR303");
        Assert.Equal(("全体", "日時"), (said.Table, said.Column));
        Assert.StartsWith("robot = datetime(left(時刻, 19)", said.Message);
        Assert.Contains("left needs a text, but '時刻' is a date and time", said.Message);
        Assert.EndsWith("[3 rows of robot, first 1]", said.Message);
    }

    [Fact]
    public void A_log_whose_lines_start_with_an_ISO_time_is_a_log_with_its_columns_read_as_what_they_are()
    {
        var dir = Logs();
        var robot = Inspector.Describe(Path.Combine(dir, "Robot.log"));
        Assert.StartsWith("Robot.log is a text, not rows: its lines begin with a time", robot);
        Assert.Contains("=>\\s*\\[?(?<重さ>", robot);
        Assert.Contains("// read so, its columns are: 時刻: datetime (2026-12-08 18:06:01.475), 重さ: text, 内容: text", robot);
        var uia = Inspector.Describe(Path.Combine(dir, "x_UIAutomation.log"));
        Assert.StartsWith("x_UIAutomation.log is a text, not rows", uia);
        Assert.Contains("時刻: datetime (2026-11-11 16:35:40.591), 重さ: text, 内容: text", uia);
        // And in the book: what each group is read as, under the table.
        Assert.Contains("  read as: 時刻 datetime, 重さ text, 内容 text", TextReport.Render(new Workbook(Robot, dir)));
    }

    [Fact]
    public void A_cell_of_many_lines_is_its_first_in_a_grid_and_whole_below_a_row_alone()
    {
        var wb = new Workbook(Robot, Logs());
        var report = TextReport.Render(wb);
        Assert.Contains("world (+2 lines)", report);
        Assert.DoesNotContain("at Foo.Baz()", report);
        var one = wb.Query("robot where 重さ = \"WARN\"");
        Assert.Contains("world (+2 lines)", one);
        Assert.Contains("  内容, whole:\n    world\n       at Foo.Bar()\n       at Foo.Baz()", one.Replace("\r\n", "\n"));
        Assert.Equal(new string('x', TextReport.MostCellWidth - 1) + "…", TextReport.OneLine(new string('x', 500)));
        // No rows asked for: the columns on a line.
        Assert.Contains("table robot: 3 rows from Robot.log\n  read as: 時刻 datetime, 重さ text, 内容 text\n  columns: 時刻, 重さ, 内容\n", TextReport.Render(wb, 0).Replace("\r\n", "\n"));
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
        const string book = "table 全体 from robot as robot, uia as uia\n  col 重さ = upper(重さ)\n    uia = upper(level)\n";
        var wb = new Workbook(Robot + Uia + book, Logs());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("全体")!;
        Assert.Equal(["INFO", "WARN", "INFORMATION", "INFO", "ERROR"], Enumerable.Range(0, 5).Select(r => wb.Format(wb.GetCell(t, r, t.Find("重さ")!))));
        // Without a line under it: the formula reads the column of each source (the table's would be itself).
        var two = new Workbook(Robot + Robot.Replace("table robot from Robot.log", "table robot2 from Robot.log") + "table 全体 from robot as a, robot2 as b\n  col 重さ = lower(重さ)\n", Logs());
        Assert.DoesNotContain(two.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("info", two.Format(two.GetCell(two.FindTable("全体")!, 3, two.FindTable("全体")!.Find("重さ")!)));
        // file() and line() of such a table are those of the row it came from.
        var at = new Workbook(Robot + Uia + "table 全体 from robot as robot, uia as uia\n  col f = file()\n  col n = line()\n", Logs());
        var all = at.FindTable("全体")!;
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
        Assert.Contains("`folder` is said once", string.Join("\n", new Workbook("folder a\nfolder b\n", dir).Diagnostics.Select(d => d.Message)));
    }

    [Fact]
    public void How_many_different_values_a_column_holds_is_countDistinct()
    {
        var wb = new Workbook(Robot, Logs());
        Assert.Contains("=> 3", wb.Query("countDistinct(robot.重さ)"));
        Assert.Contains("=> 1", wb.Query("countDistinct(robot.重さ where 内容 has \"o\" and 重さ != \"WARN\")"));
        var t = new Workbook("table t\n  key k\n  col d : date\n  - a, 2027-01-01\n  - b, 2027-01-01\n  - c, 2027-01-02\n  - d\n\nvalue days = countDistinct(t.d)\n", TestDirs.New());
        Assert.Equal("2", t.Format(t.Values.Single().Value));
        Assert.Equal("SUMPRODUCT((t[d]<>\"\")/COUNTIF(t[d],t[d]&\"\"))", new ExcelFormula(t, x => x.Name, v => v).ForValue(t.Decl.Values.Single().Formula));
        Assert.Matches(@"a\.log\s+2|Robot\.log\s+3", wb.Query("robot show n = countDistinct(重さ) by f = file()"));
    }

    [Fact]
    public void Times_written_in_more_than_one_zone_are_told()
    {
        var dir = Logs();
        File.WriteAllText(Path.Combine(dir, "mixed.log"), "2026-12-08T09:00:00Z => [INFO] a\n2026-12-08T18:00:01+09:00 => [INFO] b\n");
        var mixed = new Workbook(Robot.Replace("Robot.log", "mixed.log"), dir);
        Assert.Contains(mixed.Diagnostics, d => d.Code == "SR228" && d.Severity == Severity.Warning && d.Message.Contains("(+09:00, Z)"));
        // Each source in its own zone, together in a table: told there.
        var union = new Workbook(Robot + Uia + "table 全体 from robot as robot, uia as uia\n  col 日時\n    robot = 時刻\n    uia = 時刻\n", dir);
        // (Of the column the table says, and of the one both have by that name.)
        Assert.Equal(["日時", "時刻"], union.Diagnostics.Where(d => d.Code == "SR228").Select(d => d.Column!).Order(StringComparer.Ordinal));
        var said = union.Diagnostics.First(d => d.Code == "SR228" && d.Column == "日時");
        Assert.Equal("全体", said.Table);
        Assert.Contains("robot +09:00, uia none", said.Message);
        Assert.DoesNotContain(new Workbook(Robot, dir).Diagnostics, d => d.Code == "SR228");
    }
}
