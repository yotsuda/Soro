using System.Text;

namespace Soro.Tests;

/// <summary>What the 49th trial reported (Soro-Lab r49, DESIGN.md §11.256).</summary>
public class FortyNinthTimeTests
{
    const string Log = "2026-12-01 10:00:00 [INFO] [svc] up\n2026-12-01 10:01:00 [INFO] [svc] beat\n2026-12-02 10:30:30 [WARN] [js] Connect timed out\n"
        + "2026-12-03 11:00:00 [INFO] [svc] up\n2026-12-03 11:00:30 [WARN] [js] Connect timed out\n2026-12-03 11:01:00 [INFO] [svc] beat\n";
    const string Book = "table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ}] [{発信}] {内容}\"\n  col 失敗 = 内容 has \"timed out\"\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    [Fact]
    public void What_follows_the_column_of_rows_a_condition_keeps_is_read_as_after_any_column()
    {
        var wb = Calc();
        Assert.EndsWith("=> 2", Asked(wb, "countDistinct(app.時刻.date where 失敗)"));
        Assert.EndsWith("=> 2026-12-03", Asked(wb, "max(app.時刻.date where 失敗)"));
        // (In brackets it is refused, and the way it is written said, what follows the column with it: DESIGN.md §11.363.)
        Assert.Contains("countDistinct(app.時刻.date where 失敗)", Asked(wb, "countDistinct((app where 失敗).時刻.date)"));
    }

    [Fact]
    public void A_claim_that_nothing_is_after_the_last_of_those_very_rows_is_said_to_hold_whatever_the_data()
    {
        // ("The service wrote nothing after it stopped", with the mark the last row the service wrote: a ✓, of nothing.)
        var wb = Calc("mark 停止後 = last(app where 発信 = \"svc\")\nmark 最初 = first(app where 失敗)\nmark 再開 = first(app where 内容 = \"up\" after 最初)\n"
            + "check \"空\" count(app where 発信 = \"svc\" after 停止後) = 0\n"
            + "check \"前も空\" not any(app where 失敗 and 重さ = \"WARN\" before 最初)\n"
            + "check \"中身あり\" count(app where 発信 = \"js\" after 停止後) = 0\n"
            + "warn \"別の印\" count(app where 発信 = \"svc\" after 再開) = 0\n"
            + "page p\n  ない {{ check count(app where 発信 = \"svc\" after 停止後) = 0 }}\n");
        var said = wb.Diagnostics.Where(d => d.Code == "SR275").Select(d => d.Message).ToList();
        Assert.Equal(2, said.Count);
        Assert.Contains("check \"空\"", said[0]);
        Assert.Contains("holds whatever the data are: '停止後' is the last row of 'app' that `発信 = \"svc\"` keeps, so none of those rows is after it", said[0]);
        Assert.Contains("'最初' is the first row of 'app' that `失敗` keeps, so none of those rows is before it", said[1]);
        // In a page too, as a finding of its quotes.
        Assert.DoesNotContain("✗", CsvExport.Page(wb, wb.Decl.Pages[0]));
        // (It holds whatever the data are: its sign is not a ✓.)
        Assert.Contains("ない –", wb.Embed("ない {{ check count(app where 発信 = \"svc\" after 停止後) = 0 }}"));
        Assert.Equal(Telling.Nothing, wb.Checks.Single(c => c.Decl.Label == "空").Tells);
        Assert.Contains("a text claims what holds whatever the data are", Assert.Single(wb.QuoteFindings(), d => d.Code == "SR275").Message);
    }

    [Fact]
    public void How_many_a_list_under_the_line_has_is_no_number_typed()
    {
        static IEnumerable<Diagnostic> Of(string page) => Calc("page p\n  " + page.Replace("\n", "\n  ") + "\n").Diagnostics.Where(d => d.Code == "SR268");
        Assert.Empty(Of("続いているのは次の 3 つ。\n\n- a\n- b\n  - その下\n- c\n\nThe next 2:\n\n1. x\n2. y"));
        // Another number than it has: typed.
        Assert.Contains("(line 5: `2`)", Assert.Single(Of("続いているのは次の 2 つ。\n\n- a\n- b\n- c")).Message);
    }

    [Fact]
    public void A_formula_without_a_name_in_rows_parts_the_rows_and_is_no_column()
    {
        var wb = Calc("pivot 稼働 from app\n  where 発信 = \"svc\"\n  rows 発信, runs(時刻 gap 10min where 発信 = \"svc\")\n  col 開始 = min(時刻)\n  col 件 = count()\n  col 間の失敗 = count(app where 失敗 during this)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("稼働")!;
        Assert.Equal(2, t.RowCount);
        Assert.Equal(["発信", "開始", "件", "間の失敗"], t.Shown.Select(c => c.Name));
        Assert.Equal(["0", "1"], Enumerable.Range(0, 2).Select(r => wb.Format(wb.GetCell(t, r, t.Find("間の失敗")!)).Trim()));
    }
}
