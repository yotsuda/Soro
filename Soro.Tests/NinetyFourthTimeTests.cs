using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 94th trial (DESIGN.md §11.357): a product's setup logs, a file to each run. A mark found after another mark, in
/// another file, is said beside it in the answer; a subset is not said again as a column not shown of every table; a
/// sentence of every one of some rows is held by a claim of its own, not by one elsewhere in its paragraph, and "both"
/// is said as "every"; the overview of a table whose files' names say what each is gives the runs by it.
/// </summary>
public class NinetyFourthTimeTests
{
    // Two runs at once, Install's and Update's, each a file. Install fails a download at 02:39:40; Update ends one well at
    // 02:39:45, and Install itself at 02:39:50.
    static string Folder()
    {
        var dir = TestDirs.New();
        void Log(string name, params (int At, string Said)[] lines)
        {
            var sb = new StringBuilder();
            foreach (var (at, said) in lines)
                sb.Append(FormattableString.Invariant($"{new DateTime(2026, 10, 24, 2, 39, 0).AddSeconds(at):MM/dd/yyyy HH:mm:ss.fff} WebClient: {said}\r\n"));
            File.WriteAllText(Path.Combine(dir, name), sb.ToString());
        }
        Log("Install_1.log", (30, "using BITS"), (40, "!WARNING! Download error 'Ring'"), (50, "OnStopBinding(), hr=0x00000000"), (55, "!ERROR! Failed to copy"));
        Log("Update_1.log", (31, "using BITS"), (45, "OnStopBinding(), hr=0x00000000"), (56, "!ERROR! Failed to copy"));
        Log("StandaloneUpdate_1.log", (57, "using URLMon"), (58, "!ERROR! Failed to copy"));
        return dir;
    }

    const string Read = "table logs from \"*_*.log\"\n  filename \"{kind}_{番:int}.log\"\n  format \"{time:datetime MM/dd/yyyy HH:mm:ss.fff} {writer}: {message}\"\n"
        + "  level \"!ERROR!\" Error, \"!WARNING!\" Warn\n  col 元 = file()\n  subset 失敗 where message has \"Download error\"\n  subset 写せない where message has \"Failed to copy\"\n"
        + "mark lastFailure = last(失敗)\n";

    // r94: "8 s after the failure it came back" held a failure of Install's log against a line of Update's, two
    // downloads; the mark picked the first such line of any file, and nothing said so.
    [Fact]
    public void A_mark_found_after_another_in_another_file_is_said_beside_it()
    {
        var wb = new Workbook(Read + "mark 復帰 = first(logs where message has \"OnStopBinding\" after lastFailure)\n", Folder());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var said = TextReport.Render(wb).Split('\n').Single(l => l.StartsWith("mark 復帰 ", StringComparison.Ordinal));
        Assert.Contains("Update_1.log:2", said);
        Assert.Contains("of another file than lastFailure, Install_1.log, which it is after", said);
        Assert.Contains("Of the same file, `after lastFailure same 元`", said);
        // (Of the same file, as it says: nothing more. And one that says another file on purpose chose it.)
        foreach (var condition in new[] { "and 元 = lastFailure.元", "and 元 != lastFailure.元" })
        {
            var chosen = new Workbook(Read + $"mark 復帰 = first(logs where message has \"OnStopBinding\" {condition} after lastFailure)\n", Folder());
            Assert.DoesNotContain("another file", TextReport.Render(chosen));
        }
        // (Not of a mark found of itself, nor of one in the same file.)
        Assert.DoesNotContain("another file", TextReport.Render(new Workbook(Read + "mark 次 = first(logs where message has \"Failed\" after lastFailure)\n", Folder())));
    }

    // r94: "not shown: 版あり, エラー, 試行結果, …" under each of ten tables, the nine subsets each said as a table already.
    [Fact]
    public void A_subset_is_not_said_again_as_a_column_not_shown()
    {
        var said = TextReport.Render(new Workbook(Read.Replace("  col 元 = file()\n", "  col 元 = file()\n  hide 番\n"), Folder()));
        Assert.Contains("subset 失敗: 1 rows from logs", said);
        Assert.Contains("not shown: 番", said);
        Assert.DoesNotMatch(@"not shown: [^\n]*失敗", said);
        Assert.DoesNotMatch(@"not shown: [^\n]*写せない", said);
    }


    // r94: "of each StandaloneUpdate run" was asked of each file, `by 元`, though the files' names said the runs.
    [Fact]
    public void The_overview_of_files_whose_names_say_what_each_is_gives_the_runs()
    {
        var wb = new Workbook(Read, Folder());
        var said = wb.Query("logs overview");
        Assert.Contains("## The files, each a run (by kind, of their names)", said);
        Assert.Matches(@"Install\s+1\s", said);
        Assert.Contains("`pivot sessions from logs` with `rows 元, kind`", said);
        // (What it says to write holds.)
        var kept = new Workbook(Read + "pivot sessions from logs\n  rows 元, kind\n  col 写せない数 = count(where 写せない)\n"
            + "check 毎回 \"sessionsごとに写せない\" all(sessions where kind = \"StandaloneUpdate\", 写せない数 > 0)\n", Folder());
        Assert.DoesNotContain(kept.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("checks: 1 of 1 hold", TextReport.Render(kept));
        // (A table whose files' names say nothing: none.)
        Assert.DoesNotContain("## The files", new Workbook(Read.Replace("  filename \"{kind}_{番:int}.log\"\n", "").Replace("  hide 番\n", ""), Folder()).Query("logs overview"));
    }
}
