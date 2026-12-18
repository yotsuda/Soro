using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 65th trial (DESIGN.md §11.299): `starts` and `ends` look letter for letter, a number's start too; the days of the
/// week are a pivot's rows in the week's order, all seven with `every day`; a `first(…)` that finds the first row of the
/// oldest file a log written in turn keeps is told it is the first row left (SR288).
/// </summary>
public class SixtyFifthTimeTests
{
    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return dir;
    }

    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");

    [Fact]
    public void Starts_and_ends_look_letter_for_letter()
    {
        var dir = Dir(("app.log", "[2026-12-04 16:58:25] exit code -1073741819\n[2026-12-05 10:00:00] exit code -1073740771\n"
            + "[2026-12-05 11:00:00] exit code 1\n[2026-12-05 12:00:00] HTTP 503\n[2026-12-05 12:00:01] HTTP 5031\n"));
        var wb = new Workbook("table t from \"app.log\"\n  format \"[{時刻:datetime}] {内容}\"\n  col 終了コード = match(内容, \"exit code (-?\\d+)\")\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (The start of a number is the start of a number: the codes of a kind.)
        Assert.Contains("=> 2", Asked(wb, "count(t where 終了コード starts \"-1073\")"));
        Assert.Contains("=> 1", Asked(wb, "count(t where 終了コード ends \"819\")"));
        Assert.Contains("=> 2", Asked(wb, "count(t where 内容 starts \"HTTP 5\")"));
        // (`has` still takes a number as one of its own.)
        Assert.Contains("=> 0", Asked(wb, "count(t where 終了コード has \"1073\")"));
        Assert.Contains("=> 1", Asked(wb, "count(t where 内容 has \"HTTP 503\")"));
    }

    [Fact]
    public void The_days_of_the_week_are_rows_in_the_order_of_the_week()
    {
        // (Wed first in the file, then Mon, Sat.)
        var dir = Dir(("app.log", "[2026-12-02 08:00:00] fail\n[2026-12-07 08:00:00] fail\n[2026-12-12 08:00:00] fail\n[2026-12-09 08:00:00] fail\n"));
        string table = "table t from \"app.log\"\n  format \"[{時刻:datetime}] {内容}\"\n";
        var wb = new Workbook(table + "pivot 曜日別 from t\n  rows 曜日 = 時刻.weekday\n  col n = count()\n"
            + "pivot 毎日 from t\n  rows 曜日 = 時刻.weekday every day\n  col n = count()\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity >= Severity.Warning);
        static string Rows(string answer) => string.Join(" ", answer.Split('\n').Skip(2).Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", ":")).Where(l => l.Length > 0 && !l.StartsWith('(')));
        Assert.Equal("Mon:1 Wed:2 Sat:1", Rows(Asked(wb, "曜日別")));
        Assert.Equal("Mon:1 Tue:0 Wed:2 Thu:0 Fri:0 Sat:1 Sun:0", Rows(Asked(wb, "毎日")));
    }

    [Fact]
    public void A_first_row_of_the_oldest_file_kept_is_told()
    {
        var dir = Dir(
            ("stats.previous.log", "[2026-12-09 10:50:34] limited\n[2026-12-09 10:50:39] limited\n"),
            ("stats.log", "[2026-12-10 08:00:00] limited\n[2026-12-10 08:00:05] ok\n"),
            ("other.log", "[2026-12-09 09:00:00] started\n[2026-12-09 09:00:01] limited\n"));
        var wb = new Workbook("table 全体 from \"*.log\"\n  format \"[{時刻:datetime}] {内容}\"\n  sort 時刻\n"
            + "mark 制限最初 = first(全体 where 内容 = \"limited\" and file() != \"other.log\")\n"
            + "mark 起動 = first(全体 where 内容 = \"started\")\n"
            + "mark 今の最初 = first(全体 where 内容 = \"limited\" and file() = \"stats.log\")\n", dir);
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR288");
        Assert.Contains("'制限最初' is the first row of stats.previous.log, the oldest file kept of the log stats", told.Message);
        // (The first row of a log not turned over, of the file written now: as they began.)
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR288" && (d.Message.Contains("起動") || d.Message.Contains("今の最初")));
    }

    [Fact]
    public void Of_numbered_files_the_highest_is_the_oldest()
    {
        var dir = Dir(
            ("app.log.2", "[2026-12-08 10:00:00] limited\n"),
            ("app.log.1", "[2026-12-09 10:00:00] limited\n"),
            ("app.log", "[2026-12-10 10:00:00] limited\n"));
        string table = "table 全体 from \"app.log*\"\n  format \"[{時刻:datetime}] {内容}\"\n  sort 時刻\n";
        var oldest = new Workbook(table + "mark 最初 = first(全体 where 内容 = \"limited\")\n", dir);
        Assert.Contains(oldest.Diagnostics, d => d.Code == "SR288" && d.Message.Contains("app.log.2"));
        var between = new Workbook(table + "mark 最初 = first(全体 where file() = \"app.log.1\")\n", dir);
        Assert.DoesNotContain(between.Diagnostics, d => d.Code == "SR288");
    }
}
