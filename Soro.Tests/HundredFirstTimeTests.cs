namespace Soro.Tests;

/// <summary>
/// The 101st trial (DESIGN.md §11.393): a product's setup logs. A table quoted within a sentence is said; a number alone
/// between the braces is a number typed; `1日おき` after a quote of how far apart; a number of a file's name is shown as
/// the name writes it; silences as long as one another are one line of the overview.
/// </summary>
public class HundredFirstTimeTests
{
    const string Read = "spans \"d日h時間m分s秒\"\n\ntable logs from \"*.log\"\n  filename \"{種類}_{pid:int}.log\"\n  format \"{時刻:datetime yyyy-MM-dd HH:mm:ss} {発信}: {内容}\"\n"
        + "\npivot 版別 from logs\n  rows 内容\n  col 最初 = min(時刻)\n";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Update_12524.log"), "2026-12-01 10:00:00 X: v1\n2026-12-02 10:00:00 X: v2\n2026-12-03 10:00:00 X: v3\n");
        return dir;
    }

    // (What a quote comes to is worked out when the page is shown: QuoteFindings.)
    static List<Diagnostic> Said(string page, string code)
    {
        var wb = new Workbook(Read + "\npage 所見\n  " + page + "\n", Dir());
        foreach (var text in wb.Decl.Pages.SelectMany(p => p.Texts)) wb.Embed(text.Text);
        return [.. wb.Diagnostics.Concat(wb.QuoteFindings()).Where(d => d.Code == code)];
    }

    [Theory]
    [InlineData("版は上がっている（{{ 版別 }} の v3）。")]
    [InlineData("{{ 版別 where 最初 is not empty }} のとおり。")]
    [InlineData("- 版: {{ logs show 時刻, 内容 }} と続く")]
    [InlineData("行は {{ logs show n = count(), m = max(時刻) }} である")]
    public void A_table_within_a_sentence_is_said(string page)
    {
        var said = Assert.Single(Said(page, "SR311"));
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.Contains(page.Contains("版別") ? "{{ count(版別) }}, {{ last(版別).内容 }}" : "{{ count(logs) }}, {{ last(logs).", said.Message);
    }

    [Theory]
    [InlineData("{{ 版別 }}")]
    [InlineData("版ごとの最初: {{ 版別 }}")]           // (the table comes under the sentence)
    [InlineData("{{ 版別 }} {{ check count(版別) = 3 }}")]
    [InlineData("版は {{ last(版別).内容 }} まで上がった。")]
    [InlineData("行は {{ logs show count() }} ある。")]
    [InlineData("版は `{{ last(版別).内容 }}` まで。")]
    public void A_table_on_its_own_and_a_value_in_a_sentence_are_not(string page) => Assert.Empty(Said(page, "SR311"));

    [Theory]
    [InlineData("`.odl`（各 {{ 21 }} 個中）", "SR268", "`{{ 21 }}`")]
    [InlineData("割合は {{ 93% }} だった", "SR268", "`{{ 93% }}`")]
    [InlineData("およそ {{ 2.5 }} と {{ -3 }}", "SR268", "`{{ 2.5 }}`, `{{ -3 }}`")]
    [InlineData("{{ 30s }} 待つ", "SR270", "`{{ 30s }}`")]
    [InlineData("{{ 30s }} の後、30 秒 待つ", "SR270", "`30 秒`, `{{ 30s }}`")]   // (it excuses no other)
    public void A_number_alone_between_the_braces_is_typed(string page, string code, string written)
    {
        var said = Assert.Single(Said(page, code)).Message;
        Assert.Contains(written, said);
        Assert.Contains("asks the book nothing", said);
        Assert.Empty(Said(page, code == "SR268" ? "SR270" : "SR268"));
    }

    [Theory]
    [InlineData("{{ \"21\" }} 個、{{ count(logs) }} 行、`{{ 21 }}`、\\{{ 21 }}")]
    [InlineData("{{ count(logs) + 1 }} 番、{{ 2026-12-01 }}")]
    public void What_asks_the_book_or_is_a_text_is_not(string page)
    {
        Assert.Empty(Said(page, "SR268"));
        Assert.Empty(Said(page, "SR270"));
    }

    [Theory]
    [InlineData("{{ logs show median(next(時刻) - 時刻) }}おきに動く", "every other day")]
    [InlineData("{{ (last(logs).時刻 - first(logs).時刻) }} おきに動く", "so many days")]
    [InlineData("{{ logs show median(next(時刻) - 時刻) }}ごとに動く", null)]
    [InlineData("{{ (last(logs).時刻 - first(logs).時刻) / 4 }}おきに動く", null)]   // (12 hours: the two are one)
    public void So_many_days_and_oki_are_said(string page, string? said)
    {
        var found = Said(page, "SR312");
        if (said == null) Assert.Empty(found);
        else Assert.Contains(said, Assert.Single(found).Message);
    }

    [Fact]
    public void A_number_of_a_files_name_is_shown_as_the_name_writes_it()
    {
        var wb = new Workbook(Read + "\npivot 実行 from logs\n  rows pid\n  col 数 = count() * 1000\n", Dir());
        Assert.Equal("12524", wb.Embed("{{ first(logs).pid }}").Trim());
        Assert.Contains("| 12524 | 3,000 |", wb.Embed("{{ 実行 }}"));
        Assert.Contains("12524", wb.Query("logs show count() by pid"));
        Assert.DoesNotContain("12,524", wb.Query("logs show count() by pid"));
        // A number still.
        Assert.Contains("=> 3", wb.Query("count(logs where pid = 12524)"));
        Assert.Contains("=> 3", wb.Query("count(logs where pid > 9000)"));
    }

    [Fact]
    public void Silences_as_long_as_one_another_are_one_line()
    {
        var dir = TestDirs.New();
        var sb = new System.Text.StringBuilder();
        var t = new DateTime(2026, 12, 1, 6, 0, 0);
        for (int run = 0; run < 8; run++)
        {
            for (int i = 0; i < 40; i++) sb.Append(System.FormattableString.Invariant($"{t.AddSeconds(i):yyyy-MM-dd HH:mm:ss} {(i % 2 == 0 ? "a" : "b")}: step\n"));
            t = t.AddHours(run == 5 ? 5 : 12).AddSeconds(run);
        }
        File.WriteAllText(Path.Combine(dir, "Update_1.log"), sb.ToString());
        string said = new Workbook("table logs from \"*.log\"\n  format \"{時刻:datetime yyyy-MM-dd HH:mm:ss} {発信}: {内容}\"\n", dir).Query("logs overview");
        string nobody = said[said.IndexOf("Nobody wrote (7 times", StringComparison.Ordinal)..];
        var lines = nobody.Split('\n');
        // (What is no rhythm first: DESIGN.md §11.396.)
        Assert.StartsWith("  4h 59min, from", lines[1]);
        Assert.StartsWith("  11h 59min, 6 times, each as long to a hundredth (a rhythm, more likely than a stop): the first from 2026-12-01 06:00:39", lines[2]);
    }
}
