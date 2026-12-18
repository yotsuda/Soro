using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 69th trial (DESIGN.md §11.313): a question's condition that names a column only a table of several sources made
/// of the table asked has is told how to ask it there, and SR283's way to name a condition says its `hide` line.
/// </summary>
public class SixtyNinthTimeTests
{
    static Workbook Calc(string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), "2026-12-01 10:00:00 [Svc] beat\n2026-12-01 10:00:30 [Svc] fail\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "jobs.csv"), "at,level,message\n2026-12-01 10:00:10,Warn,slow\n2026-12-01 10:00:20,Info,done\n", new UTF8Encoding(false));
        return new Workbook(book, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n");

    const string Book = "table app from app.log\n  format \"{時刻:datetime} [{発信}] {内容}\"\n"
        + "table jobs from jobs.csv\n  col at : datetime\n"
        + "table 全体 from app, jobs\n  col 元 = source()\n  col 時刻\n    of jobs = at\n  col 重さ\n    of jobs = level(level)\n    of app = level(\"Info\")\n";

    // r69 asked `execution show … where 重さ != "Info"`, 重さ a column of 全体 alone, and was told only the tables that
    // have a column of that name: not which reads execution, nor how to ask its rows there.
    [Fact]
    public void A_condition_on_a_column_of_the_table_of_several_is_told_how_to_ask_it_there()
    {
        var wb = Calc(Book);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var said = Asked(wb, "jobs show message where 重さ != \"Info\"");
        Assert.Contains("'重さ' is a column of '全体', which has the rows of 'jobs': ask `全体 where 元 = \"jobs\" and 重さ != \"Info\"`", said);
        // Asked so, it answers.
        Assert.Contains("10:00:10", Asked(wb, "全体 show 時刻 where 元 = \"jobs\" and 重さ != \"Info\""));
        // A condition of `or`: in brackets.
        Assert.Contains("and (重さ = \"Warn\" or message = \"x\")`", Asked(wb, "jobs where 重さ = \"Warn\" or message = \"x\""));
        // No column of `source()`: the table is named, as before.
        var plain = Calc(Book.Replace("  col 元 = source()\n", ""));
        Assert.Contains("'重さ' is a column of '全体', made of 'jobs': ask of it", Asked(plain, "jobs where 重さ != \"Info\""));
    }

    [Fact]
    public void A_condition_named_as_SR283_says_is_hidden_as_it_says()
    {
        var wb = Calc("table app from app.log\n  format \"{時刻:datetime} [{発信}] {内容}\"\n"
            + "value a = count(app where 発信 = \"Svc\" and 内容 has \"fail\")\n\nvalue b = first(app where 発信 = \"Svc\" and 内容 has \"fail\").時刻\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR283");
        Assert.Contains("`col NAME = 発信 = \"Svc\" and 内容 has \"fail\"` and `hide NAME` on the line under it (not shown, still read), and say `app where NAME`", said.Message);
    }
}
