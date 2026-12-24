using System.Text;

namespace Soro.Tests;

/// <summary>What the 27th trial reported (Soro-Lab r27, DESIGN.md §11.153): Windows' setup log, a million lines written in columns.</summary>
public class TwentySeventhTimeTests
{
    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return dir;
    }

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Trim())];
    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    // The level in 21 characters, who wrote in 6: blank on some lines, a tag beside the level on others, and a line that
    // ends with who wrote, all it says in the lines under it.
    const string Setup =
        "2026-09-11 09:11:28, Info                  MOUPG  SetupHost::Initialize\n" +
        "2026-09-11 09:11:28, Info                         CSetupLangIniLoader::Initialize: done\n" +
        "2026-09-11 09:16:11, Info       [0x0601c2] IBS    InstallWindows:Setup Phase = 4\n" +
        "2026-09-11 09:20:00, Error                 CSI    Failed to get hash\n" +
        "2026-09-11 09:33:40, Info                  CSI    \n" +
        "  (843)  Install:  tlc: one\n" +
        "  (844)  Uninstall:  tlc: two\n" +
        "2026-09-11 09:33:41, Warning               SP     done\n";

    [Fact]
    public void A_format_reads_columns_of_a_width_blank_on_some_lines()
    {
        var dir = Dir(("setupact.log", Setup));
        var wb = new Workbook("table act from \"setupact.log\"\n  format \"{time:datetime}, {level:level 21} {writer:6} {message}\"\n", dir);
        NoErrors(wb);
        Assert.Equal(["MOUPG", "", "IBS", "CSI", "CSI", "SP"], Column(wb, "act", "writer"));
        Assert.Equal(["Info", "Info", "Info", "Error", "Info", "Warn"], Column(wb, "act", "level"));
        Assert.Equal("CSetupLangIniLoader::Initialize: done", Column(wb, "act", "message")[1]);
        Assert.Equal("InstallWindows:Setup Phase = 4", Column(wb, "act", "message")[2]);
        Assert.StartsWith("(843)", Column(wb, "act", "message")[4]);
        // The room whole, to keep what else it holds: level() reads its first word.
        var kept = new Workbook("table act from \"setupact.log\"\n  format \"{time:datetime}, {levelText:21} {writer:6} {message}\"\n  col level = level(levelText)\n  col tag = match(levelText, \"\\[(.*)\\]\")\n", dir);
        NoErrors(kept);
        Assert.Equal(["Info", "Info", "Info", "Error", "Info", "Warn"], Column(kept, "act", "level"));
        Assert.Equal("0x0601c2", Column(kept, "act", "tag")[2]);
        // What looks at the file says the format so.
        Assert.Equal("{time:datetime}, {level:level 21} {writer:6} {message}", PatternRows.Guessed(WrittenLong(dir)).Format);
    }

    // The same lines many times over (a guess is made of more than a handful).
    static string WrittenLong(string dir)
    {
        string path = Path.Combine(dir, "long.log");
        File.WriteAllText(path, string.Concat(Enumerable.Repeat(Setup, 12)), new UTF8Encoding(false));
        return path;
    }

    [Fact]
    public void A_question_mark_after_a_column_no_bracket_holds_is_said()
    {
        var dir = Dir(("setupact.log", Setup));
        var wb = new Workbook("table act from \"setupact.log\"\n  format \"{time:datetime}, {level:level} {writer:word}? {message}\"\n", dir);
        // (The letter, which no line writes there: said of the format that reads none. DESIGN.md §11.418.)
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR256").Message;
        Assert.Contains("The `?` after `{writer:word}` is a letter the line writes", said);
        Assert.Contains("`[{writer:word}]?`", said);
        Assert.Contains("`{writer:6}`", said);
    }

    [Fact]
    public void A_group_of_a_pattern_says_its_level_and_its_time()
    {
        var dir = Dir(("a.log", "12/13/2026 10:00:00 WARNING one\n12/13/2026 10:00:01 I two\n"));
        var wb = new Workbook("table a from \"a.log\"\n  pattern \"^(?<time:datetime MM/dd/yyyy HH:mm:ss>\\S+ \\S+) (?<level:level>\\w+) (?<message>.*)$\"\n", dir);
        NoErrors(wb);
        Assert.Equal(["Warn", "Info"], Column(wb, "a", "level"));
        Assert.Equal("2026-12-13 10:00:01", Column(wb, "a", "time")[1]);
        var other = new Workbook("table a from \"a.log\"\n  pattern \"^(?<time>\\S+ \\S+) (?<n:int>\\w+) (?<message>.*)$\"\n", dir);
        Assert.Contains("'int' is not said of a group of a pattern", Assert.Single(other.Diagnostics, d => d.Severity == Severity.Error).Message);
    }

    [Fact]
    public void A_row_whose_own_line_says_nothing_is_read_whole_from_its_file()
    {
        // (`CSI` and all it says under it, past what a row keeps: it was not found again, and said to be gone.)
        var under = string.Concat(Enumerable.Range(0, 30).Select(i => $"  ({i})  Install:  tlc: [dual_{i}.inf, version 10.0.26100.1, arch amd64]\n"));
        var dir = Dir(("setupact.log", "2026-09-11 09:33:40, Info                  CSI    \n" + under + "2026-09-11 09:33:41, Info                  SP     done\n"));
        var wb = new Workbook("table act from \"setupact.log\"\n  format \"{time:datetime}, {level:level 21} {writer:6} {message}\"\n", dir);
        NoErrors(wb);
        var answer = Asked(wb, "count(act where message has \"dual_29.inf\")");
        Assert.Contains("=> 1", answer);
        Assert.DoesNotContain("Not looked through", answer);
    }

    [Fact]
    public void The_conditions_of_first_are_written_in_either_order_and_a_mark_may_be_named_as_a_column_is()
    {
        var dir = Dir(("setupact.log", Setup));
        const string table = "table act from \"setupact.log\"\n  format \"{time:datetime}, {level:level 21} {writer:6} {message}\"\n";
        var wb = new Workbook("mark began = first(act)\nmark 後 = first(act after began where writer = \"CSI\")\nmark 前 = first(act where writer = \"CSI\" after began)\n"
            + "pivot active from act\n  rows writer\n  col began = min(time)\n  col ended = max(time)\n  col 長さ = ended - began\n" + table, dir);
        NoErrors(wb);
        Assert.Contains("setupact.log:4", Asked(wb, "後.at"));
        Assert.Contains("setupact.log:4", Asked(wb, "前.at"));
        // The mark is told as it is written.
        Assert.Contains("mark began = setupact.log:1 of act", TextReport.Render(wb).Replace("\r\n", "\n"));
        // With more after it, the name could be either: said still.
        var either = new Workbook("mark began = first(act)\npivot active from act\n  rows writer\n  col began = min(time)\n  col 後 = count(where time > began.time)\n" + table, dir);
        Assert.Contains(either.Diagnostics, d => d.Code == "SR203");
        // And the order that is still one says all of it.
        var order = new Workbook("mark x = first(act sort time where writer = \"CSI\")\n" + table, dir);
        Assert.Contains("the conditions come first (where …, after …, before …", string.Join("\n", order.Diagnostics.Select(d => d.Message)));
    }

    [Fact]
    public void What_a_page_claims_is_counted_with_the_checks()
    {
        var dir = Dir(("setupact.log", Setup));
        var wb = new Workbook("page findings\n  Errors: {{ count(act where level = \"Error\") }} {{ check count(act where level = \"Error\") = 1 }} and {{ check count(act) = 0 }}\n\n"
            + "table act from \"setupact.log\"\n  format \"{time:datetime}, {level:level 21} {writer:6} {message}\"\n", dir);
        var said = TextReport.Render(wb).Replace("\r\n", "\n");
        Assert.Contains("checks: 0 of 0 hold; claims of the texts ({{ check … }}): 1 of 2 hold", said);
    }

    [Fact]
    public void A_folder_is_looked_at_past_a_file_that_cannot_be_opened_and_a_copy_of_another_is_left_out()
    {
        var all = string.Concat(Enumerable.Range(0, 40).Select(i => $"2026-09-11 09:{i:00}:00, {(i % 4 == 0 ? "Error" : "Info "),-21} {"CBS",-6} line {i}\n"));
        var errors = string.Concat(all.Split('\n').Where(l => l.Contains(", Error")).Select(l => l + "\n"));
        var dir = Dir(("setupact.log", all), ("setuperr.log", errors), ("locked.log", all));
        using (new FileStream(Path.Combine(dir, "locked.log"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var said = Inspector.Describe(dir).Replace("\r\n", "\n");
            Assert.Contains("Could not be opened (1): locked.log (", said);
            Assert.Contains("setuperr.log holds lines of setupact.log over again", said);
            Assert.Contains("table setupact from \"setupact.log\"", said);
            Assert.DoesNotContain("setuperr", said[said.IndexOf("```soro", StringComparison.Ordinal)..]);
        }
    }
}
