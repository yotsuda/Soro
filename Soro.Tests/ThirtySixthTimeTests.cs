using System.Text;
using System.Text.RegularExpressions;

namespace Soro.Tests;

/// <summary>What the 36th trial reported (Soro-Lab r36, DESIGN.md §11.164): the row of this row's id, and a sign between a number and its unit.</summary>
public class ThirtySixthTimeTests
{
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Trim())];
    static string Asked(Workbook wb, string book, string question) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    const string Updater =
        "[12/03/26 06:52:00.100][Updater:core][1:1][Installing][display name: Microsoft Edge][app id: {56EB18F8-AAAA}]\n" +
        "[12/03/26 06:52:00.200][Updater:core][1:1][Installing][display name: WebView2][app id: {F3017226-BBBB}]\n" +
        "[12/03/26 06:52:01.000][Updater:core][1:1][Purge version][{F3017226-BBBB}][1.2.3]\n" +
        "[12/03/26 06:52:02.000][Updater:core][1:1][Purge version][{56EB18F8-AAAA}][4.5.6]\n" +
        "[12/03/26 06:52:03.000][Updater:core][1:1][Purge version][{00000000-CCCC}][7.8.9]\n" +
        "[12/04/26 06:52:00.100][Updater:core][1:1][Installing][display name: Edge again][app id: {56EB18F8-AAAA}]\n";

    const string Edge =
        "table edge from \"Updater.log\"\n  format \"[{time:datetime MM/dd/yy HH:mm:ss.fff}][{writer}][{thread}][{関数}]{message}\"\n" +
        "  col アプリID = match(message, \"\\{([0-9A-F-]+)\\}\")\n  col 表示名 = match(message, \"display name: ([^\\]]+)\")\n";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Updater.log"), Updater, new UTF8Encoding(false));
        return dir;
    }

    [Fact]
    public void The_row_of_another_line_that_holds_what_this_row_holds()
    {
        // (The name of an app is on the line that installs it, its id on every line: the names of four ids were written
        // by hand, in an `if` four deep, for want of a way to say "of this row's id".)
        string book = Edge + "  col アプリ = first(edge where 関数 = \"Installing\" same アプリID).表示名\n  col 最後 = last(edge where 関数 = \"Installing\" same アプリID).表示名\n"
            + "table 更新 from edge\n  where 関数 = \"Purge version\"\n  col 名 = first(edge where 関数 = \"Installing\" same アプリID).表示名\n  col 前 = last(edge where 関数 = \"Installing\" before this.time same アプリID).表示名\n";
        var wb = new Workbook(book, Dir());
        NoErrors(wb);
        // On a row of the same table, and of a table made of it; none of that id: empty.
        Assert.Equal(["Microsoft Edge", "WebView2", "WebView2", "Microsoft Edge", "", "Microsoft Edge"], Column(wb, "edge", "アプリ"));
        Assert.Equal(["Edge again", "WebView2", "WebView2", "Edge again", "", "Edge again"], Column(wb, "edge", "最後"));
        Assert.Equal(["WebView2", "Microsoft Edge", ""], Column(wb, "更新", "名"));
        // (With a condition of the row asking beside it: looked for on each row, among those of its id.)
        Assert.Equal(["WebView2", "Microsoft Edge", ""], Column(wb, "更新", "前"));
    }

    [Fact]
    public void A_name_held_against_itself_is_refused_with_the_by_that_was_meant()
    {
        // (Both are the row looked at: true of every row, and the first row was the answer on all of them, with nothing said.)
        var wb = new Workbook(Edge + "  col アプリ = first(edge where 関数 = \"Installing\" and アプリID = アプリID).表示名\n", Dir());
        var said = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("`アプリID = アプリID` holds a thing against itself", said.Message);
        Assert.Contains("first(TABLE where … same アプリID)", said.Message);
        // A question alike.
        string book = Edge;
        Assert.Contains("holds a thing against itself", Asked(new Workbook(book, Dir()), book, "count(edge where time = time)"));
    }

    [Fact]
    public void What_a_claim_came_to_with_its_unit_before_the_sign()
    {
        var wb = new Workbook(Edge, Dir());
        NoErrors(wb);
        // (`{{ check … show }} 件` was `0 ✓ 件`.)
        Assert.Equal("6 行 ✓, 6 ✓, 6 rows ✗", wb.Embed("{{ check count(edge) = 6 show \"行\" }}, {{ check count(edge) = 6 show }}, {{ check count(edge) = 0 show \"rows\" }}").Trim());
        // A column of times quoted whole: its ends are what was meant.
        Assert.Contains("min(edge.time) and max(edge.time)", wb.Embed("{{ edge.time }}"));
    }

    [Fact]
    public void The_draft_of_a_folder_says_the_brackets_once_and_what_stands_above_the_marked_lines()
    {
        var dir = Dir();
        File.Copy(Path.Combine(dir, "Updater.log"), Path.Combine(dir, "Updater.log.bak"));
        var folder = Inspector.Describe(dir).Replace("\r\n", "\n");
        Assert.Single(Regex.Matches(folder, Regex.Escape("more [ ] after those the format reads")));

        dir = TestDirs.New();
        var log = new StringBuilder("[Device Install Log]\n\n");
        for (int i = 0; i < 6; i++)
            log.Append($">>>  [Install {i}]\n>>>  Section start 2026/11/17 02:29:{i:00}.140\n     ndv: INF path: C:\\drv\\a{i}.inf\n{(i < 3 ? "     dvs:      Flags: 0x00000000\n" : "")}     dvs: done\n!!!  inf: Refused: no\n<<<  Section end 2026/11/17 02:30:{i:00}.140\n<<<  [Exit status: SUCCESS]\n\n");
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.log"), log.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.20260101.log"), log.ToString(), new UTF8Encoding(false));
        var said = Inspector.Describe(dir).Replace("\r\n", "\n");
        // (Of the lines of this log, not `Device: (\S+)` of none of them; the marked lines themselves are no labels.)
        Assert.Contains("col upper = above(\"INF path: (.*)\") (what the group holds). Above these lines, in their sections, stand: `INF path:` (over ", said);
        Assert.Matches(@"`INF path:` \(over (\d+) of \1, as C:\\drv\\a5\.inf\)\n", said);
        // (Nor one that says the same over every line: it tells no line from another.)
        Assert.DoesNotContain("`Flags:`", said);
        Assert.DoesNotContain("`Refused:`", said);
        Assert.Contains("with no error", said);
    }
}
