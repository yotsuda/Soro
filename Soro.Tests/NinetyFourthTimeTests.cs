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

    const string Read = "table logs from \"*_*.log\"\n  filename \"{種類}_{番:int}.log\"\n  format \"{時刻:datetime MM/dd/yyyy HH:mm:ss.fff} {発信}: {内容}\"\n"
        + "  level \"!ERROR!\" Error, \"!WARNING!\" Warn\n  col 元 = file()\n  subset 失敗 where 内容 has \"Download error\"\n  subset 写せない where 内容 has \"Failed to copy\"\n"
        + "mark 最後の失敗 = last(失敗)\n";

    // r94: "8 s after the failure it came back" held a failure of Install's log against a line of Update's, two
    // downloads; the mark picked the first such line of any file, and nothing said so.
    [Fact]
    public void A_mark_found_after_another_in_another_file_is_said_beside_it()
    {
        var wb = new Workbook(Read + "mark 復帰 = first(logs where 内容 has \"OnStopBinding\" after 最後の失敗)\n", Folder());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var said = TextReport.Render(wb).Split('\n').Single(l => l.StartsWith("mark 復帰 ", StringComparison.Ordinal));
        Assert.Contains("Update_1.log:2", said);
        Assert.Contains("of another file than 最後の失敗, Install_1.log, which it is after", said);
        Assert.Contains("Of the same file, `after 最後の失敗 same 元`", said);
        // (Of the same file, as it says: nothing more. And one that says another file on purpose chose it.)
        foreach (var condition in new[] { "and 元 = 最後の失敗.元", "and 元 != 最後の失敗.元" })
        {
            var chosen = new Workbook(Read + $"mark 復帰 = first(logs where 内容 has \"OnStopBinding\" {condition} after 最後の失敗)\n", Folder());
            Assert.DoesNotContain("another file", TextReport.Render(chosen));
        }
        // (Not of a mark found of itself, nor of one in the same file.)
        Assert.DoesNotContain("another file", TextReport.Render(new Workbook(Read + "mark 次 = first(logs where 内容 has \"Failed\" after 最後の失敗)\n", Folder())));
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

    // r94: "どちらも … 成功した。" went by: a claim of the next sentence, in its paragraph, was taken for its, and "both"
    // was no word of every one.
    [Fact]
    public void A_sentence_of_every_one_is_held_by_a_claim_of_its_own()
    {
        static IEnumerable<Diagnostic> Of(string page) => new Workbook(Read + "\npage 所見\n" + page, Folder()).Diagnostics.Where(d => d.Code == "SR298");
        var said = Assert.Single(Of("  どちらも {{ count(写せない) }} 行のどれかで成功した。この日のほかに失敗はない {{ check count(失敗) = 1 }}。\n"));
        Assert.Contains("どちらも", said.Message);
        Assert.Contains("no claim stands in it", said.Message);
        Assert.Contains("of that sentence", said.Message);
        Assert.Single(Of("  どの行にも {{ count(写せない) }} 件の名がある。\n"));
        Assert.Single(Of("  Both runs wrote {{ count(写せない) }} lines.\n"));
        // (A claim in the sentence, or right after it, alone: held. Across a line too.)
        Assert.Empty(Of("  どちらも {{ count(写せない) }} 行で出る {{ check count(写せない) = 3 }}。\n"));
        Assert.Empty(Of("  どちらも {{ count(写せない) }} 行で出る。{{ check count(写せない) = 3 }}\n"));
        Assert.Empty(Of("  どちらも {{ count(写せない) }} 行で出る\n  {{ check count(写せない) = 3 }}。\n"));
        // (A list's items are sentences of their own: a claim in one holds no other.)
        Assert.Single(Of("  - すべて {{ count(写せない) }} 行で出る。\n  - 失敗は {{ count(失敗) }} 行 {{ check count(失敗) = 1 }}。\n"));
    }

    // r94: "of each StandaloneUpdate run" was asked of each file, `by 元`, though the files' names said the runs.
    [Fact]
    public void The_overview_of_files_whose_names_say_what_each_is_gives_the_runs()
    {
        var wb = new Workbook(Read, Folder());
        var said = wb.Query("logs overview");
        Assert.Contains("## The files, each a run (by 種類, of their names)", said);
        Assert.Matches(@"Install\s+1\s", said);
        Assert.Contains("`pivot 実行 from logs` with `rows 元, 種類`", said);
        // (What it says to write holds.)
        var kept = new Workbook(Read + "pivot 実行 from logs\n  rows 元, 種類\n  col 写せない数 = count(where 写せない)\n"
            + "check 毎回 \"実行ごとに写せない\" all(実行 where 種類 = \"StandaloneUpdate\", 写せない数 > 0)\n", Folder());
        Assert.DoesNotContain(kept.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("checks: 1 of 1 hold", TextReport.Render(kept));
        // (A table whose files' names say nothing: none.)
        Assert.DoesNotContain("## The files", new Workbook(Read.Replace("  filename \"{種類}_{番:int}.log\"\n", "").Replace("  hide 番\n", ""), Folder()).Query("logs overview"));
    }
}
