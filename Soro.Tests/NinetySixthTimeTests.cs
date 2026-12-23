using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 96th trial (DESIGN.md §11.359): a `where` outside a formula (of a question, of a pivot) chooses rows and changes
/// none the formula reads. A window or an aggregate naming no table there says which rows it reads, all of them by the
/// table's name, those kept by a `where` of its own, or is refused; the same formula is the same wherever it stands.
/// And `code` is run by its whole path, which VS Code's `code.cmd` needs to find itself.
/// </summary>
public class NinetySixthTimeTests
{
    // Two files: Chk writes after a BITS line, and once after another Chk line.
    static string Folder()
    {
        var dir = TestDirs.New();
        void Log(string name, params (int At, string Who, string Said)[] lines)
        {
            var sb = new StringBuilder();
            foreach (var (at, who, said) in lines)
                sb.Append(FormattableString.Invariant($"{new DateTime(2026, 10, 24, 2, 0, 0).AddMinutes(at):MM/dd/yyyy HH:mm:ss.fff} {who}: {said}\r\n"));
            File.WriteAllText(Path.Combine(dir, name), sb.ToString());
        }
        Log("Update_1.log", (0, "WebClient", "using BITS"), (1, "Chk", "failed"), (2, "WebClient", "using BITS"), (3, "Chk", "failed"), (4, "Chk", "failed"));
        Log("Update_2.log", (60, "WebClient", "using BITS"), (61, "Chk", "failed"), (90, "Chk", "failed"));
        return dir;
    }

    const string Read = "table logs from \"*_*.log\"\n  format \"{時刻:datetime MM/dd/yyyy HH:mm:ss.fff} {発信}: {内容}\"\n  col 元 = file()\n";

    // r96 (and r90): the line before each Chk line, asked under `where 発信 = "Chk"`, went along the Chk lines alone and
    // said most of them followed a Chk line. Both readings were meant in some book (§11.113 the runs of the rows kept),
    // and each read the other way looked right: now the formula says which, or the question is refused.
    [Fact]
    public void A_window_under_a_where_says_which_rows_it_goes_along()
    {
        var wb = new Workbook(Read, Folder());
        var refused = wb.Query("logs show n = count() where 発信 = \"Chk\" by 直前 = prev(内容 by 元)");
        Assert.Contains("`prev(内容 by 元)` reads rows of 'logs' other than its own, and the condition keeps some of them", refused);
        Assert.Contains("All of them, `prev(logs.内容 by 元)`", refused);
        Assert.Contains("those the condition keeps, `prev(内容 where 発信 = \"Chk\" by 元)`", refused);
        Assert.Contains("`subset NAME where 発信 = \"Chk\"` under 'logs'", refused);
        // (By the table's name, the line before in its file: a BITS line 3 times, a Chk line once; the first line of
        // Update_2.log's second Chk is Chk too.)
        var all = wb.Query("logs show n = count() where 発信 = \"Chk\" by 直前 = prev(logs.内容 by 元)");
        Assert.Matches(@"using BITS\s+3", all);
        Assert.Matches(@"failed\s+2", all);
        // (Those kept, said so: each Chk line but the first of a file follows a Chk line.)
        var kept = wb.Query("logs show n = count() where 発信 = \"Chk\" by 直前 = prev(内容 where 発信 = \"Chk\" by 元)");
        Assert.Matches(@"failed\s+3", kept);
        // (A subset asked of is its own rows: the same as those kept.)
        var subset = new Workbook(Read + "  subset Chk where 発信 = \"Chk\"\n", Folder());
        Assert.Matches(@"failed\s+3", subset.Query("Chk show n = count() by 直前 = prev(内容 by 元)"));
        // (The same of a row listed, and of an aggregate that asks about its row and names no table.)
        Assert.Contains("All of them, `next(logs.時刻)`", wb.Query("logs show 時刻, 後 = next(時刻) where 発信 = \"Chk\""));
        Assert.Contains("All of them, `count(logs same 元)`", wb.Query("logs show 時刻, n = count(same 元) where 発信 = \"Chk\""));
        Assert.Contains("those the condition keeps, `last(内容 where 発信 = \"Chk\" before this.時刻)`", wb.Query("logs show 時刻, 前 = last(内容 before this.時刻) where 発信 = \"Chk\""));
        Assert.Matches(@"02:01:00\S*\s+5\s", wb.Query("logs show 時刻, n = count(logs same 元) where 発信 = \"Chk\" top 1"));
        // (Runs, read as formulas of `prev`, are said as written.)
        Assert.Contains("All of them, `runs(logs.時刻 gap 10min)`; those the condition keeps, `runs(時刻 gap 10min where 発信 = \"Chk\")`",
            wb.Query("logs show n = count() where 発信 = \"Chk\" by 区間 = runs(時刻 gap 10min)"));
        // (Without a `where`, nothing to say: the rows of the table.)
        Assert.Matches(@"using BITS\s+3", wb.Query("logs show n = count() by 直前 = prev(内容 by 元)"));
        // (Of the rows together, an aggregate is of those the condition keeps, as SQL's: not refused.)
        Assert.StartsWith("logs: 5 of 8 rows; of them together:", wb.Query("logs show n = count() where 発信 = \"Chk\""));
    }

    // A pivot's `where` is the same: of `rows 区間 = runs(時刻 gap 10min)` it once made the runs of the rows kept (§11.112).
    [Fact]
    public void A_window_of_a_pivot_under_its_where_says_which_rows()
    {
        var wb = new Workbook(Read + "pivot 区間別 from logs\n  where 発信 = \"Chk\"\n  rows 区間 = runs(時刻 gap 10min)\n  col n = count()\n", Folder());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR110");
        Assert.Contains("those the condition keeps, `runs(時刻 gap 10min where 発信 = \"Chk\")`", said.Message);
        // (Said of the rows kept: the runs of Chk's rows, 2 of them, an hour apart.)
        var kept = new Workbook(Read + "pivot 区間別 from logs\n  where 発信 = \"Chk\"\n  rows 区間 = runs(時刻 gap 10min where 発信 = \"Chk\")\n  col n = count()\n", Folder());
        Assert.DoesNotContain(kept.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("3", kept.Embed("{{ count(区間別) }}").Trim());
        // (Of a subset, its own rows.)
        var subset = new Workbook(Read + "  subset Chk where 発信 = \"Chk\"\npivot 区間別 from Chk\n  rows 区間 = runs(時刻 gap 10min)\n  col n = count()\n", Folder());
        Assert.DoesNotContain(subset.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("3", subset.Embed("{{ count(区間別) }}").Trim());
        // (Beside another key, a window is of each of its groups, as an aggregate of a group is: §11.114, not refused.)
        var beside = new Workbook(Read + "pivot 区間別 from logs\n  rows 発信, 区間 = runs(時刻 gap 10min)\n  col n = count()\n", Folder());
        Assert.DoesNotContain(beside.Diagnostics, d => d.Severity == Severity.Error);
    }

    // r96: `code` from the user's folder ended with 9009, `"C:\Users\…\..\Code.exe"` not found: cmd.exe runs a .cmd named
    // in quotes and found on PATH with `%~dp0` its own folder of start. Run by its whole path.
    [Fact]
    public void Code_is_run_by_its_whole_path()
    {
        var dir = TestDirs.New();
        bool windows = OperatingSystem.IsWindows();
        string file = Path.Combine(dir, "fakecode" + (windows ? ".cmd" : ""));
        File.WriteAllText(file, "x");
        string path = TestDirs.New() + Path.PathSeparator + dir;
        Assert.Equal(file, Soro.Mcp.BookTools.OnPath("fakecode", path), ignoreCase: true);
        Assert.Equal("no-such-command-here", Soro.Mcp.BookTools.OnPath("no-such-command-here", path));
        Assert.Equal(file, Soro.Mcp.BookTools.OnPath(file, path));
    }
}
