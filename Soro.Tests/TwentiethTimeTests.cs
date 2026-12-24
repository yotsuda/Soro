using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 20th session that used Soro on a log found (DESIGN.md §11.130): what was said too often to be read (the
/// same sentence at every line that searches a cut text, a page whole after an edit of three lines; those are with the
/// tests of what they change), and what a page of findings could not say without a number written by hand.
/// </summary>
public class TwentiethTimeTests
{
    const string Robot =
        "2026-12-01 10:00:00 => [INFO] [Svc] [25.9.0] start\n"
        + "2026-12-01 10:00:10 => [INFO] [Svc] [25.9.0] beat Duration:00:00:01\n"
        + "2026-12-01 10:00:20 => [INFO] [Js] [1.0] Connect timed out\n"
        + "2026-12-01 10:00:30 => [ERROR] [Svc] [25.9.0] beat Duration:00:00:03\n"
        + "2026-12-01 12:00:00 => [INFO] [Svc] [25.9.0] start\n"
        + "2026-12-01 12:00:10 => [WARN] [Svc] [25.10.0] beat Duration:00:00:02\n"
        + "2026-12-01 12:00:20 => [INFO] [Js] [1.0] Connect timed out\n"
        + "2026-12-01 12:00:30.041 => [INFO] [Svc] [25.10.0] stop\n";

    const string Book = "table robot from \"Robot.log\"\n  format \"{時刻:datetime} => [{重さ:level}] [{発信}] [{版}] {内容}\"\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Robot.log"), Robot, new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();

    [Fact]
    public void Where_a_row_is_written_is_a_column_wherever_columns_are_named()
    {
        var wb = Calc();
        // (A list of rows had it, a row gave it as `.at`, and `show … at` in a text was refused as no column.)
        Assert.Equal("| 時刻 | at |\n|---|---|\n| 2026-12-01 10:00:20 | Robot.log:3 |\n| 2026-12-01 12:00:20 | Robot.log:7 |", wb.Embed("{{ robot show 時刻, at where 発信 = \"Js\" }}").Replace("\r\n", "\n"));
        // In a list of rows it stands where it is asked for, once.
        Assert.Matches(@"^robot: 2 of 8 rows\n\s+at\s+時刻\n\s+Robot\.log:3\s+2026-12-01 10:00:20\n\s+Robot\.log:7\s+2026-12-01 12:00:20$", Asked(wb, "robot show at, 時刻 where 発信 = \"Js\""));
        Assert.Matches(@"時刻\s+at\n\s+2026-12-01 10:00:20\s+Robot\.log:3\n", Asked(wb, "robot show 時刻, at where 発信 = \"Js\""));
        // A column of that name is the column.
        var own = new Workbook("table t\n  col at\n  col n : int\n  - here, 1\n", TestDirs.New());
        Assert.Matches(@"n\s+at\n\s+1\s+here", Asked(own, "t show n, at"));
    }

    [Fact]
    public void The_first_row_after_a_time_is_said_with_a_condition_on_the_time()
    {
        // ("19 seconds after the job with no end" was written by hand: `first(… after ROW)` was asked for. It is said so.)
        var wb = Calc("pivot 発信別 from robot\n  rows 発信\n  col 開始 = min(時刻)\n  col 終わりまで = first(robot where 内容 = \"stop\" and 時刻 > this.開始).時刻 - 開始\n  col 直前 = last(robot where 重さ = \"Error\" and 時刻 < this.開始).時刻\n"
            + "mark 警告 = first(robot where 重さ = \"Warn\")\nvalue 警告の後 = first(robot where 発信 = \"Js\" and 時刻 > 警告.時刻).時刻 - 警告.時刻\n");
        NoErrors(wb);
        Assert.Equal(["2:00:30.041", "2:00:10.041"], [Cell(wb, "発信別", 0, "終わりまで"), Cell(wb, "発信別", 1, "終わりまで")]);
        Assert.Equal(["", ""], [Cell(wb, "発信別", 0, "直前"), Cell(wb, "発信別", 1, "直前")]);
        Assert.Equal("10s after", wb.Embed("{{ 警告の後 }} after"));
    }

    [Fact]
    public void A_length_of_time_under_a_second_is_written_in_milliseconds_in_a_sentence()
    {
        var wb = Calc("value 短い = max(robot.時刻) - 2026-12-01 12:00:30\nvalue 長い = max(robot.時刻) - 2026-12-01 12:00:20\n");
        Assert.Equal("took 41ms", wb.Embed("took {{ 短い }}"));
        Assert.Equal("took 10s", wb.Embed("took {{ 長い }}"));
        // In a table a text quotes, the same (DESIGN.md §11.133).
        Assert.Contains("| 41ms |", wb.Embed("{{ robot show d = 時刻 - 2026-12-01 12:00:30 where 内容 = \"stop\" }}"));
    }
}