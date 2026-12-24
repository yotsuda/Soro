namespace Soro.Tests;

/// <summary>
/// The 77th trial (DESIGN.md §11.328): a condition of a pair's own column, of a name the row that begins has too, is no
/// copy of the source's (SR283); what each row of a table is asked, written out twice, is told a column (SR294); and a
/// quote of a page that cannot be answered says what went wrong in its sentence, the rest in the finding.
/// </summary>
public class SeventySeventhTimeTests
{
    const string Log = """
        [10:00:00.000 2026/12/01]INFO: [svc]: nvtopps initialize
        [10:00:00.100 2026/12/01]INFO: [svc]: loaded nvdd.inf_amd64_aaa
        [10:00:05.000 2026/12/01]ERROR: [jpac]: failed
        [11:00:00.000 2026/12/01]INFO: [svc]: nvtopps initialize
        [11:00:00.100 2026/12/01]INFO: [svc]: loaded nvdd.inf_amd64_bbb
        [12:00:00.000 2026/12/01]INFO: [svc]: nvtopps initialize

        """;

    const string Book = """
        table ログ from "nvtopps.log"
          format "[{時刻:datetime HH:mm:ss.fff yyyy/MM/dd}]{重さ:level} [{発信}]: {内容}"
          find 内容 "loaded nvdd.inf_amd64_{ドライバ}"
          subset ドライバ行 where ドライバ is not empty
          subset 起動行 where 内容 starts "nvtopps initialize"

        pair 起動 from ログ
          start 開始 = 起動行
          end 終了 = next
          col ドライバ = first(ログ where ドライバ行 during this).ドライバ

        table 異常 from "errors.csv"
          col t : datetime

        """;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "nvtopps.log"), Log.Replace("\r\n", "\n"));
        File.WriteAllText(Path.Combine(dir, "errors.csv"), "kind,t\nBoot,2026-12-01 10:00:03\nASSERT,2026-12-01 10:00:02\nASSERT,2026-12-01 13:00:00\n");
        return dir;
    }

    // r77: `起動 where ドライバ is not empty`, of the pair's own `ドライバ`, was told a copy of `ログ where ドライバ is not empty`,
    // and to say `起動 where ドライバ行`: the column of the row that began, empty, and no row.
    [Fact]
    public void A_condition_of_a_pairs_own_column_is_no_copy_of_the_sources()
    {
        var wb = new Workbook(Book + "value n = count(起動 where ドライバ is not empty)\n", Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR283");
        Assert.Equal(2m, Assert.IsType<NumberValue>(wb.Values.First(v => v.Name == "n").Value).N);
        // Of the source's column, as before: told its name.
        var source = new Workbook(Book + "value n = count(ログ where ドライバ is not empty)\n", Dir());
        Assert.Contains("ドライバ行", Assert.Single(source.Diagnostics, d => d.Code == "SR283").Message);
    }

    const string Asked = "any(ログ where 起動行 around this.t within 10s)";

    // r77: the same `any(… this.timeStamp …)` in a check of the table and a page's count of a mark of its rows, and
    // nothing was said.
    [Fact]
    public void What_each_row_is_asked_written_out_twice_is_told_a_column()
    {
        string twice = Book.Replace("  col t : datetime\n", "  col t : datetime\n  subset ASSERT where kind = \"ASSERT\"\n")
            + $"check 起動時 \"Boot は起動の時\" all(異常 where kind = \"Boot\", {Asked})\n"
            + $"value 離れ = count(ASSERT where not {Asked})\n";
        var wb = new Workbook(twice, Dir());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR294");
        Assert.Contains($"subset NAME where {Asked}", said.Message);
        Assert.Contains("'異常'", said.Message);
        Assert.Equal(1m, Assert.IsType<NumberValue>(wb.Values.First(v => v.Name == "離れ").Value).N);
        // With the column, each place is told its name; said by it, nothing, and the same answers.
        string column = twice.Replace("  col t : datetime\n", $"  col t : datetime\n  col 起動時刻 = {Asked}\n");
        Assert.Contains("'起動時刻'", Assert.Single(new Workbook(column, Dir()).Diagnostics, d => d.Code == "SR294").Message);
        var named = new Workbook(column.Replace($", {Asked})", ", 起動時刻)").Replace($"not {Asked}", "not 起動時刻"), Dir());
        Assert.DoesNotContain(named.Diagnostics, d => d.Code == "SR294");
        Assert.Equal(1m, Assert.IsType<NumberValue>(named.Values.First(v => v.Name == "離れ").Value).N);
        Assert.True(Assert.Single(named.Checks).Passed);
        // Once: not told.
        Assert.DoesNotContain(new Workbook(Book + $"value 離れ = count(異常 where not {Asked})\n", Dir()).Diagnostics, d => d.Code == "SR294");
    }

    // r77: a name not there in a quote of a page put the list of every value and table inside the sentence.
    [Fact]
    public void A_quote_that_cannot_be_answered_says_what_went_wrong_and_the_finding_the_rest()
    {
        var wb = new Workbook(Book + "page 所見\n  ドライバは {{ 最初のドライバ }} だった。\n", Dir());
        string page = wb.Embed(wb.Decl.Pages[0].Texts[0].Text);
        Assert.Contains("⚠ `{{ 最初のドライバ }}`: error SR201: unknown name '最初のドライバ'", page);
        Assert.Contains("(the finding of the line lists the names)", page);
        Assert.DoesNotContain("tables:", page);
        Assert.Contains("tables:", Assert.Single(Variants.All(wb), d => d.Code == "SR257").Message);
    }
}
