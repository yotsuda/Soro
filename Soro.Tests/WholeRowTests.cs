using System.Text;

namespace Soro.Tests;

/// <summary>
/// A cell of a log that was cut is searched whole, from its file (DESIGN.md §11.134): what a row keeps of the lines under
/// it is 500 characters, and what is looked for past them was not found, with a note that it was not looked for.
/// </summary>
public class WholeRowTests
{
    const string Book = "table robot from \"Robot.log\"\n  format \"{時刻:datetime} => [{重さ:level}] [{発信}] [{版}] {内容}\"\n";

    static string Dir(string log)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Robot.log"), log, new UTF8Encoding(false));
        return dir;
    }

    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");

    // A row with more under it than a row keeps (what is looked for stands past the cut), one whose message is on the
    // line under its time and is itself the long line, and a short one.
    static readonly string Log =
        "2026-12-01 10:00:00 => [INFO] [Svc] [1.0] head of the first\n" + new string('a', 400) + "\n" + new string('b', 400) + " needle\n   at the End()\n"
        + "2026-12-01 10:00:10 => [INFO] [Svc] [1.0]\n" + new string('c', 700) + " needle of the second\n\n"
        + "2026-12-01 10:00:20 => [INFO] [Js] [1.0] short\n";

    [Fact]
    public void What_stands_past_the_cut_is_found_by_what_searches_the_column_itself()
    {
        var wb = new Workbook(Book + "  col 当 = 内容 has \"needle\"\n  col 例外 = exception(内容)\ntable 全 from robot\n  where 内容 has \"needle\"\npivot 別 from robot\n  rows 発信\n  col n = count(where 内容 has \"needle\")\n", Dir(Log));
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error));
        // (`count(robot where 内容 has "…")` was 0, of a text the file holds: with a note that it was not looked for,
        // before nine answers of thirteen, which was read past.)
        foreach (var asked in new[] { "count(robot where 内容 has \"needle\")", "count(robot where 内容 has word \"needle\")", "count(robot where not (内容 not has \"needle\"))", "count(robot where 当)", "count(全)",
            "count(robot where match(内容, \"(needle)\") is not empty)", "count(全 where 内容 has \"NEEDLE\")", "count(robot where robot.内容 has \"needle\")" })
        {
            var said = Asked(wb, asked);
            Assert.DoesNotContain("Not looked through", said);
            Assert.Contains("=> 2", said);
        }
        Assert.Matches(@"Svc\s+2\n\s+Js\s+0", Asked(wb, "別 show 発信, n") + "\n");
        // To its end, and all of it: the end of the last line under a row, how long it is, what a pattern finds in it.
        Assert.Contains("=> 1", Asked(wb, "count(robot where 内容 ends \"at the End()\")"));
        Assert.Contains("=> 1", Asked(wb, "count(robot where 内容 ends \"needle of the second\")"));
        Assert.Matches(@"=> 8\d\d\b", Asked(wb, "max(len(robot.内容))"));
        Assert.Contains("=> \"the End()\"", Asked(wb, "right(first(robot).内容, 9)"));
        Assert.Contains("=> \"of the second\"", Asked(wb, "match(robot[\"Robot.log:5\"].内容, \"needle (of the \\w+)\")"));
        // The first line of a row, when it is itself the long one.
        Assert.Contains("=> 1", Asked(wb, "count(robot where firstLine(内容) has \"needle of the second\")"));
        Assert.DoesNotContain("Not looked through", Asked(wb, "robot show count() by 型 = len(firstLine(内容))"));
        // The cell is shown as it is kept, and says so; a row whole is asked for by its place, as before.
        Assert.Contains("… cut at 500 characters", Asked(wb, "robot show 内容 top 1"));
        Assert.Contains("needle", Asked(wb, "robot at \"Robot.log:1\""));
        // Nothing is said of it in the book either, but that cells are cut (SR255).
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR258");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR255");
        // A column that hands the cell on as it is (`内容 ?? …`, as a table of several logs says its `内容`): the
        // cell's own text, read whole, and nothing said.
        var handed = new Workbook(Book + "  col 文 = 内容 ?? \"none\"\n  col 別 = if(発信 = \"Svc\", 内容, empty)\n  col 小 = lower(文)\n", Dir(Log));
        Assert.Equal("count(robot where 文 has \"needle\")\n  => 2", Asked(handed, "count(robot where 文 has \"needle\")"));
        Assert.Equal("count(robot where 別 has \"needle\")\n  => 2", Asked(handed, "count(robot where 別 has \"needle\")"));
        Assert.DoesNotContain(handed.Diagnostics, d => d.Code == "SR258");
        // (What is made of what was handed on is made of the cell as it is kept, as ever.)
        Assert.Contains("Not looked through", Asked(handed, "count(robot where 小 has \"needle\")"));
    }

    [Fact]
    public void A_text_made_of_a_cell_as_it_is_kept_is_said_not_to_be_looked_through()
    {
        var wb = new Workbook(Book + "  col 小 = lower(内容)\n  col 型 = shape(内容)\ntable 後 from robot\n  where 小 has \"needle\"\n", Dir(Log));
        const string note = "(Not looked through: what stands past the 500 characters a row keeps of the lines under it, in 2 rows of robot (robot at \"Robot.log:1\" gives the first whole): the text searched is made of the cell as it is kept. Searched itself, `内容 has …` or match(内容, …), a cell is read whole from its file.)\n";
        // (`lower(内容)`, `shape(内容)`, `body(内容)` are texts of their own, made of the 500 characters: not the file's.)
        foreach (var asked in new[] { "count(robot where lower(内容) has \"needle\")", "count(robot where 小 has \"needle\")", "count(robot where 型 has \"needle\")", "count(robot where body(内容) has \"needle\")", "robot show count() by 小長 = len(小)" })
            Assert.StartsWith(note, Asked(wb, asked));
        // And at the line of the book that searches so, once.
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR258");
        Assert.StartsWith("A line of the book searches a text that is cut, and what it comes to may miss rows: line 6 (the rows of '後'). Not looked through:", said.Message);
    }

    [Fact]
    public void A_row_is_read_whole_through_a_table_of_several_sources_with_lines_left_out_and_from_another_book()
    {
        var dir = Dir(Log);
        File.WriteAllText(Path.Combine(dir, "Other.log"), "2026-12-01 09:00:00 => [INFO] [Ui] [2.0] other\n" + new string('d', 600) + "\nfar needle\n", new UTF8Encoding(false));
        string book = Book + "  rest 本文\ntable other from \"Other.log\"\n  format \"{時刻:datetime} => [{重さ:level}] [{発信}] [{版}] {内容}\"\n  lines \"^(2026|d|far)\"\ntable 全 from robot, other\n  col 文\n    of robot = 本文\n    of other = 内容\n  sort 時刻\n";
        var wb = new Workbook(book, dir);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics));
        // (The lines under a row in a column of their own, `rest`; a source of several; a table whose `lines` leaves lines out.)
        Assert.Contains("=> 3", Asked(wb, "count(全 where 文 has \"needle\")"));
        Assert.Contains("=> 2", Asked(wb, "count(robot where 本文 has \"needle\")"));
        Assert.Contains("=> 1", Asked(wb, "count(other where 内容 ends \"far needle\")"));
        // Another book over the same files, and the same book read again: each reads the rows whole.
        Assert.Contains("=> 3", Asked(new Workbook(book, dir), "count(全 where 文 has \"needle\")"));
        // A log written on since: the rows that were there are where they were.
        File.AppendAllText(Path.Combine(dir, "Robot.log"), "2026-12-01 10:01:00 => [INFO] [Js] [1.0] later\n");
        Assert.Contains("=> 2", Asked(wb, "count(robot where 本文 has \"needle\")"));
        // The file gone: searched as far as a row keeps, and said.
        WholeLines.CloseAll();
        File.Delete(Path.Combine(dir, "Other.log"));
        var gone = Asked(wb, "count(other where 内容 has \"far needle\")");
        Assert.StartsWith("(Not looked through: a row that was cut could not be read whole from its file (a file gone or written anew since the book was read", gone);
        Assert.Contains("=> 0", gone);
    }
}