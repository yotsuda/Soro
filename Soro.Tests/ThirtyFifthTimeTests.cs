using System.Text;

namespace Soro.Tests;

/// <summary>What the 35th trial reported (Soro-Lab r35, DESIGN.md §11.163): a count typed in a page, and brackets after brackets.</summary>
public class ThirtyFifthTimeTests
{
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Trim())];
    static string Asked(Workbook wb, string book, string question) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    const string Updater =
        "[12/03/26 06:52:01.849][Updater:core][21624:18164][InstallApp returned][0x0][{8A69D345-D564-463c-AFF1-A69D9E530F96}][type:9][code: 2]\n" +
        "[12/03/26 06:52:01.851][Updater:core][21624:18164][Send response received][result [nested] here] and words\n" +
        "[12/03/26 06:52:02.001][Updater:ps][300:4][done]\n";

    const string Edge = "table edge from Updater.log\n  format \"[{時刻:datetime MM/dd/yy HH:mm:ss.fff}][{発信}][{スレッド}][{関数}]{内容}\"\n";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Updater.log"), Updater, new UTF8Encoding(false));
        return dir;
    }

    [Fact]
    public void What_the_nth_pair_of_brackets_of_a_text_holds()
    {
        // (`[time][writer][pid:tid][function][value][value]…`: the result code was a pattern, written three times.)
        string book = Edge + "  col 結果 = bracket(内容, 1)\n  col 種類 = bracket(内容, 3)\n  col 五 = bracket(内容, 5)\n";
        var wb = new Workbook(book, Dir());
        NoErrors(wb);
        // Empty where the text has fewer, and where it is empty; a pair inside another is part of what the outer holds.
        Assert.Equal(["0x0", "result [nested] here", ""], Column(wb, "edge", "結果"));
        Assert.Equal(["type:9", "", ""], Column(wb, "edge", "種類"));
        Assert.Equal(["", "", ""], Column(wb, "edge", "五"));
        Assert.Contains("=> 1", Asked(wb, book, "count(edge where 関数 = \"InstallApp returned\" and bracket(内容, 1) = \"0x0\")"));
        // How it is written is said; and that it counts from 1.
        Assert.Contains("bracket(TEXT, N)", Asked(wb, book, "edge show bracket(内容)"));
        Assert.Contains("bracket counts from 1", Asked(wb, book, "edge show bracket(内容, 0)"));
    }

    [Fact]
    public void What_the_guide_of_logs_now_says_of_claims_and_of_how_many_different()
    {
        // (They were there, and the guide a session reads did not say them: `show` was proposed again, a count typed.)
        string book = Edge + "check \"インストールはすべて 0x0\" count(edge where 関数 = \"InstallApp returned\" and bracket(内容, 1) != \"0x0\") = 0\n";
        var wb = new Workbook(book, Dir());
        NoErrors(wb);
        Assert.Equal("✓, 3 ✓ 行, 1 日", wb.Embed("{{ check \"インストールはすべて 0x0\" }}, {{ check count(edge) = 3 show }} 行, {{ countDistinct(edge.時刻.date) }} 日").Trim());
        Assert.Matches(@"Updater:core\s+1\n", Asked(wb, book, "edge show 日数 = countDistinct(時刻.date) by 発信") + "\n");
        Assert.Matches(@"=> .?21624:18164", Asked(wb, book, "only((edge where 発信 = \"Updater:core\").スレッド)"));
    }

    [Fact]
    public void The_draft_of_a_log_of_brackets_says_how_to_take_those_past_its_format()
    {
        var dir = Dir();
        var said = Inspector.Describe(Path.Combine(dir, "Updater.log")).Replace("\r\n", "\n");
        Assert.Contains("  format \"[{時刻:datetime MM/dd/yy HH:mm:ss.fff}][{タグ2}][{タグ3}]{内容}\"\n", said);
        Assert.Contains("  // the lines write 1 to 5 more [ ] after those the format reads, and they are in 内容: `bracket(内容, 1)` is what the first of them holds", said);
        Assert.Contains("What they hold: 1: InstallApp returned, Send response received, done; 2: 0x0, result [nested] here; 3:", said);
        // In the draft of a folder too, under its table.
        File.Copy(Path.Combine(dir, "Updater.log"), Path.Combine(dir, "Updater.log.bak"));
        var folder = Inspector.Describe(dir).Replace("\r\n", "\n");
        Assert.Contains("{内容}\"\n  // the lines write 1 to 5 more [ ] after those the format reads", folder);
        Assert.Contains("with no error", folder);
    }

    [Fact]
    public void A_count_typed_in_a_page_is_said()
    {
        const string page = "page 所見\n  ```md\n  # 12 月 13 日の所見\n  Canon は {{ count(edge) }} 行、2 回（2026-10-15 と 2026-11-17）。\n\n  updater は 5 回更新され、失敗は 93% だった。3 回目は `7 回` 待つ。版 1.3.315.17、0x00000005、MF644C、2 つの部品。\n  It was retried 3 times over 1,200 lines.\n  ```\n";
        var wb = new Workbook(Edge + page, Dir());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR268");
        Assert.Equal(Severity.Info, said.Severity);
        // (What is quoted, a number of a date, the n-th, what stands between backticks, a version, a code, a name: none of them.)
        Assert.StartsWith($"5 counts are typed in the page '所見' (lines {said.Line}, {said.Line + 2}, {said.Line + 3}: `2 回`, `5 回`, `93%`, `3 times`, …): typed, a number does not follow the data.", said.Message);
        Assert.Contains("{{ countDistinct(TABLE.時刻.date) }}", said.Message);
        // A page whose numbers are all quoted: nothing.
        Assert.DoesNotContain(new Workbook(Edge + "page 所見\n  ```md\n  {{ count(edge) }} 行、{{ countDistinct(edge.時刻.date) }} 日。第 2 章。\n  ```\n", Dir()).Diagnostics, d => d.Code == "SR268");
    }

    const string Sections =
        "table 節 from \"setupapi.dev*.log\"\n  begin \">>>  [{題}]\"\n  find \">>>  Section start {時刻:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n  find \"<<<  [Exit status: {状態:word}({コード})?\"\n  end \"<<<  [Exit status\"\n  col 元 = series()\n  sort 時刻\n";

    [Fact]
    public void An_overview_of_sections_says_on_how_many_days_and_a_pattern_of_several_ways_how_many_each_finds()
    {
        var dir = TestDirs.New();
        // Thirty sections on three days; the last of 60 lines of two kinds.
        var log = new StringBuilder();
        for (int i = 0; i < 30; i++)
            log.Append($">>>  [Install {i}]\n>>>  Section start 2026/11/{1 + i / 10 * 7:00} 02:29:{i:00}.140\n")
                .Append(i == 29 ? string.Concat(Enumerable.Range(0, 30).Select(n => $"     inf: Driver Node {n}\n!!!  inf: DeviceData refused {n}\n")) : "     dvs: done\n")
                .Append("<<<  [Exit status: SUCCESS]\n\n");
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.log"), log.ToString(), new UTF8Encoding(false));
        var wb = new Workbook(Sections, dir);
        NoErrors(wb);
        var over = Asked(wb, Sections, "節 overview");
        Assert.Contains("(Sections are written many at once: `days` is on how many days it wrote any", over);
        Assert.Matches(@"\n  table\s+rows\s+days\s+usual\s+silences", over);
        Assert.Matches(@"\n  節\s+30\s+3\s+", over);
        // (172 lines came for a pattern of three ways, one of them a common word: under what is shown, and over a screen.)
        var many = Asked(wb, Sections, "節 at setupapi.dev.log:146 lines \"(DeviceData|Driver Node|nothing)\"");
        Assert.Contains("60:\n", many);
        Assert.EndsWith("(of them, by the ways of the pattern: `DeviceData` 30, `Driver Node` 30, `nothing` 0)", many);
        Assert.DoesNotContain("by the ways", Asked(wb, Sections, "節 at setupapi.dev.log:146 lines \"(DeviceData|nothing)\""));
    }

    [Fact]
    public void The_draft_of_the_lines_of_sections_says_whose_its_columns_are()
    {
        var dir = TestDirs.New();
        var log = new StringBuilder("[Device Install Log]\n\n");
        for (int i = 0; i < 6; i++)
            log.Append($">>>  [Install {i}]\n>>>  Section start 2026/11/17 02:29:{i:00}.140\n     dvs: done\n!!!  inf: refused\n<<<  Section end 2026/11/17 02:30:{i:00}.140\n<<<  [Exit status: SUCCESS]\n\n");
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.log"), log.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.20260101.log"), log.ToString(), new UTF8Encoding(false));
        var said = Inspector.Describe(dir).Replace("\r\n", "\n");
        Assert.Contains("lines \"^!!!\"\n  pattern \"^!!!\\s*(?<内容>.*)$\"\n  // 内容 is the line's. Every other column is of the section the line is in: its 時刻 is when the section began, not when the line was written.\n  // What a line stands under, the nearest line above it in its section that a pattern finds: col 装置 = above(\"Device: (\\S+)\") (what the group holds)\n  sort 時刻\n", said);
        Assert.Contains("with no error", said);
    }
}
