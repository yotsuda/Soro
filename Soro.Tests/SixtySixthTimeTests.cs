using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 66th trial (DESIGN.md §11.300): `after ROW` and `before ROW` of a line of a log leave out the lines of its very
/// time, and that is said (SR289); an end that comes alone, where a column pairs it with a start before it, names that
/// column (SR262, `by PID`); an aggregate of an aggregate of the same rows, `max(count())`, is refused.
/// </summary>
public class SixtySixthTimeTests
{
    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return dir;
    }

    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");

    const string Log = "[2026-11-18 08:15:57] ok\n[2026-11-18 08:15:58] fail first\n[2026-11-18 08:15:58] fail\n[2026-11-18 08:15:58] fail\n"
        + "[2026-11-18 08:15:59] fail\n[2026-11-18 08:16:30] fail\n[2026-11-18 09:00:00] fail\n";
    const string Table = "table t from \"app.log\"\n  format \"[{時刻:datetime}] {内容}\"\n";

    // (Since DESIGN.md §11.363 the lines of its own file of that second are after it or before it by their lines; those
    // of other files are left out and told.)
    const string Other = "[2026-11-18 08:15:58] fail elsewhere\n[2026-11-18 08:15:58] ok elsewhere\n";
    const string Tables = "table t from \"*.log\"\n  format \"[{時刻:datetime}] {内容}\"\n";

    [Fact]
    public void The_lines_of_the_very_second_after_leaves_out_are_told()
    {
        var dir = Dir(("app.log", Log), ("other.log", Other));
        var wb = new Workbook(Tables + "mark 最初 = first(t where 内容 has \"fail\" and 内容 != \"fail elsewhere\")\n"
            + "value 後 = count(t where 内容 has \"fail\" after 最初 within 30min)\n"
            + "value 前 = count(t where 内容 = \"ok\" before 最初)\n"
            + "page p\n  {{ check count(t where 内容 has \"fail\" after 最初 within 30min) = 4 }}\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (The two lines of 08:15:58 below the mark in its file are after it; the one of the other file is neither.)
        var told = wb.Diagnostics.Where(d => d.Code == "SR289").ToList();
        Assert.Equal(2, told.Count);
        Assert.All(told, d => Assert.Contains("leaves out 1 row of 't' that `内容 has \"fail\"` keeps, written in other files at the very time of '最初' (2026-11-18 08:15:58)", d.Message));
        Assert.All(told, d => Assert.Contains("`around 最初 before 0s after 30min`", d.Message));
        // (What it says is so: counted in, it is there, with the line of the mark itself.)
        Assert.Contains("=> 4", Asked(wb, "count(t where 内容 has \"fail\" after 最初 within 30min)"));
        Assert.Contains("=> 6", Asked(wb, "count(t where 内容 has \"fail\" around 最初 before 0s after 30min)"));
        // (Asked, the answer says it too.)
        Assert.Contains("leaves out 1 row", Asked(wb, "count(t where 内容 has \"fail\" after 最初 within 30min)"));
        // (Nothing of a condition no line of another file of that second holds.)
        Assert.Contains("=> 1", Asked(wb, "count(t where 内容 = \"ok\" before 最初)"));
        Assert.DoesNotContain("leaves out", Asked(wb, "count(t where 内容 = \"ok\" before 最初)"));
    }

    [Fact]
    public void Of_one_file_the_lines_of_the_second_are_told_by_their_lines()
    {
        var wb = new Workbook(Table + "mark 最初 = first(t where 内容 has \"fail\")\nvalue 後 = count(t where 内容 has \"fail\" after 最初)\n", Dir(("app.log", Log)));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR289");
        Assert.Contains("=> 5", Asked(wb, "後"));
        Assert.Contains("=> 3", Asked(wb, "count(t where (内容 has \"fail\") at 最初)"));
        // (Of its time, the moment: the lines of later seconds alone.)
        Assert.Contains("=> 3", Asked(wb, "count(t where 内容 has \"fail\" after 最初.時刻)"));
    }

    [Fact]
    public void Without_a_window_the_lines_of_other_files_of_the_second_are_at_the_row()
    {
        var dir = Dir(("app.log", Log), ("other.log", Other));
        var wb = new Workbook(Tables + "mark 最初 = first(t where 内容 = \"fail first\")\nvalue 後 = count(t where 内容 has \"fail\" after 最初)\n", dir);
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR289");
        Assert.Contains("they are `at 最初`: `count(t where (内容 has \"fail\") at 最初)` counts them", told.Message);
        Assert.Contains("=> 4", Asked(wb, "count(t where (内容 has \"fail\") at 最初)"));
    }

    [Fact]
    public void An_end_alone_names_the_column_that_pairs_it()
    {
        // (One launch begins three processes and ends three, each by its id.)
        var dir = Dir(("game.log",
            "[2026-10-01 09:00:00] adding PID 100 game.exe\n[2026-10-01 09:00:00] adding PID 101 crash.exe --attach 100\n[2026-10-01 09:00:05] adding PID 102 schtasks\n"
            + "[2026-10-01 10:00:00] no longer tracking PID 101, exit code 0\n[2026-10-01 10:00:00] no longer tracking PID 100, exit code -1073741819\n[2026-10-01 10:00:00] no longer tracking PID 102, exit code 1\n"));
        string table = "table t from \"game.log\"\n  format \"[{時刻:datetime}] {内容}\"\n  col PID = match(内容, \"PID (\\d+)\")\n  col 終了コード = match(内容, \"exit code (-?\\d+)\")\n";
        string pair = "pair プロセス from t\n  start 開始 = 内容 has \"adding PID\"\n  end 終了 = 内容 has \"no longer tracking\"\n";
        var alone = new Workbook(table + pair, dir);
        var told = Assert.Single(alone.Diagnostics, d => d.Code == "SR262");
        Assert.Contains("`by PID` under the pair takes each end to its own start", told.Message);
        // (With it: a row for each, and each its own end's exit code.)
        var paired = new Workbook(table + pair + "  by PID\n  col コード = 終了.終了コード\n", dir);
        Assert.DoesNotContain(paired.Diagnostics, d => d.Code == "SR262" || d.Severity == Severity.Error);
        Assert.Contains("=> \"-1073741819\"", Asked(paired, "first(プロセス where PID = \"100\").コード"));
        Assert.Contains("=> 3", Asked(paired, "count(プロセス where 終了 is not empty)"));
    }

    [Fact]
    public void An_end_alone_that_no_column_pairs_is_told_as_before()
    {
        var dir = Dir(("app.log", "[2026-10-01 09:00:00] stop\n[2026-10-01 09:00:05] start\n[2026-10-01 10:00:00] stop\n"));
        var wb = new Workbook("table t from \"app.log\"\n  format \"[{時刻:datetime}] {内容}\"\npair 稼働 from t\n  start 開始 = 内容 = \"start\"\n  end 終了 = 内容 = \"stop\"\n", dir);
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR262");
        Assert.Contains("the file begins after it began", told.Message);
    }

    [Fact]
    public void An_aggregate_of_an_aggregate_of_the_same_rows_is_refused()
    {
        var dir = Dir(("app.log", Log));
        var wb = new Workbook(Table + "pivot 日別 from t\n  rows 日 = 時刻.date\n  col n = count()\n  col 最大 = max(count())\n"
            + "pivot 秒別 from t\n  rows 秒 = floor(時刻, 1s)\n  col n = count()\n"
            + "value 秒間最大 = max(秒別.n)\n", dir);
        var refused = Assert.Single(wb.Diagnostics, d => d.Code == "SR216");
        Assert.Contains("`count()` in max(…) is of all the rows max goes over", refused.Message);
        Assert.Contains("=> 3", Asked(wb, "秒間最大"));
        // (In a question too.)
        Assert.Contains("#SR216", Asked(wb, "t show n = count(), m = max(count()) by 日 = 時刻.date"));
    }
}
