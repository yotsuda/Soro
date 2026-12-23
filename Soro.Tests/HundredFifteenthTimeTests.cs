namespace Soro.Tests;

/// <summary>
/// The 115th trial (DESIGN.md §11.412): a number a formula is written with lets by the same number of its own sentence, not
/// of the whole page; a code in hex is compared with 0; a claim of so long after a row, not so, says how far the farthest is.
/// </summary>
public class HundredFifteenthTimeTests
{
    const string Read = """
        value 窓 = 2min

        table logs from "*.log"
          format "{時刻:datetime} {重さ} {内容}"
          find 内容 "hr={hr:hex}"
          col 元 = file()
          subset 失敗 where 重さ = "Error"
          subset 回復 where 内容 has "recovered"

        """;

    // Three failures: 65 seconds and 145 seconds before the file recovers, and one of another file, which never does.
    const string A = "2026-10-24 10:00:00 Info begin hr=0x00000000\n2026-10-24 10:01:00 Error failed hr=0x80070005\n2026-10-24 10:02:20 Error failed hr=80070002\n2026-10-24 10:03:25 Info recovered hr=0\n2026-10-24 10:09:00 Info end\n";
    const string B = "2026-10-24 11:00:00 Error failed hr=0x1\n";

    static string Lf(string text) => text.Replace("\r\n", "\n");

    static Workbook Book(string page = "", string more = "", bool two = false)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), A);
        if (two) File.WriteAllText(Path.Combine(dir, "b.log"), B);
        return new(Lf(page) + Lf(Read) + Lf(more), dir);
    }

    static List<string> Said(Workbook wb, string code) => [.. wb.Diagnostics.Where(d => d.Code == code).Select(d => d.Message)];

    [Theory]
    // Of its own sentence, on whichever line of it.
    [InlineData("前後 30 秒に {{ count(logs around first(失敗) within 30s) }} 行。", null)]
    [InlineData("前後 30 秒に\n  {{ count(logs around first(失敗) within 30s) }} 行。", null)]
    // Of a table beside its paragraph, over it or under it.
    [InlineData("前後 30 秒の行。どれも同じファイル。\n\n  {{ logs around first(失敗) within 30s }}", null)]
    [InlineData("## 前後 30 秒\n\n  {{ logs around first(失敗) within 30s }}", null)]
    [InlineData("{{ logs around first(失敗) within 30s }}\n\n  The 30 seconds about it.", null)]
    // Not of another sentence, of another paragraph, or of a table further off.
    [InlineData("種類は 3 つある。{{ count(logs) * 3 }} 行。", "`3`)")]
    [InlineData("There are 3 kinds. {{ count(logs) * 3 }} rows.", "`3`)")]
    [InlineData("種類は 3 つある。\n\n  別の文の式：{{ count(logs) * 3 }}。", "`3`)")]
    [InlineData("前後 30 秒の行。\n\n  別の段落。\n\n  {{ logs around first(失敗) within 30s }}", "`30`)")]
    public void A_number_of_a_formula_lets_by_the_same_of_its_own_sentence(string page, string? typed)
    {
        var said = Said(Book($"page 所見\n  {page}\n\n"), "SR268");
        if (typed == null) Assert.Empty(said);
        else Assert.Contains(typed, Assert.Single(said));
    }

    [Theory]
    [InlineData("2026-10-24 の行は {{ count(logs where 時刻.date = 2026-10-24) }}。", false)]
    [InlineData("2026-10-24 に起きた。行は {{ count(logs where 時刻.date = 2026-10-24) }}。", true)]
    public void So_is_a_day(string page, bool said) => Assert.Equal(said, Said(Book($"page 所見\n  {page}\n\n"), "SR260").Count > 0);

    [Theory]
    [InlineData("count(logs where hr != 0)")]
    [InlineData("count(logs where hr = 0)")]
    [InlineData("count(logs where 0 = hr)")]
    [InlineData("count(logs where hr > 0)")]
    [InlineData("count(logs where hr is not empty and hr != 0)")]
    [InlineData("count(logs where hr in (0, 0x80070005))")]
    [InlineData("count(logs where hr not in (0, 0x80070005))")]
    [InlineData("count(logs where hr = 0 same 元)", "count(logs where hr = 0x0 same 元)")]
    public void Nought_is_one_number_in_hex_and_otherwise(string asked, string? inHex = null)
    {
        inHex ??= System.Text.RegularExpressions.Regex.Replace(asked, @"\b0(?!x)", "0x0");
        string more = asked.Contains(" same ") ? $"  col a = {asked}\n  col b = {inHex}\n" : "";
        var wb = Book(more: more);
        if (more.Length > 0) Assert.EndsWith("=> 0", wb.Query("count(logs where a != b)"));
        else
        {
            string Answer(string q) => wb.Query(q).Split("=> ")[^1];
            Assert.Matches(@"^\d+$", Answer(asked));
            Assert.Equal(Answer(inHex), Answer(asked));
        }
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
    }

    [Fact]
    public void Of_the_codes_written_each_way()
    {
        var wb = Book();
        Assert.EndsWith("=> 2", wb.Query("count(logs where hr = 0)"));   // (0x00000000 and 0)
        Assert.EndsWith("=> 2", wb.Query("count(logs where hr is not empty and hr != 0)"));   // (0x80070005 and 80070002)
        // Any other number says nothing of how the code is read.
        Assert.Contains("compared with a number written so", wb.Query("count(logs where hr = 80070002)"));
        // A text that writes no number is held against none.
        Assert.Contains("cannot compare", wb.Query("count(logs where 内容 = 0)"));
    }

    [Theory]
    [InlineData("all(失敗, any(回復 after this within 窓 same 元))", false, "; the nearest is 0:02:25 after it")]
    [InlineData("all(失敗, any(回復 after this within 窓 same 元))", true, "; without `within 窓`, 1 of them has one and 1 has none, the farthest 0:02:25 after its row (a.log:2)")]
    [InlineData("all(失敗, any(回復 after this within 1min same 元))", false, "; without `within 1min`, each of them has one, the farthest 0:02:25 after its row (a.log:2)")]
    [InlineData("all(失敗, any(logs where 内容 has \"begin\" before this within 1min))", false, "; the nearest is 0:02:20 before it")]
    [InlineData("all(失敗, any(回復 around this within 1min same 元))", false, "the farthest 0:02:25 from its row (a.log:2)")]
    [InlineData("all(失敗, any(logs where 内容 has \"nothing\" after this within 1min))", false, "; none of them has one without `within 1min` either")]
    public void A_claim_not_so_of_a_length_says_the_length(string claim, bool two, string told)
    {
        var wb = Book($"page 所見\n  {{{{ check {claim} }}}}\n\n", two: two);
        wb.Embed($"{{{{ check {claim} }}}}");
        Assert.Contains(told, wb.QuoteFindings().First(d => d.Code == "SR264").Message);
        // (And of a check of the book.)
        Assert.Contains(told, string.Join("\n", Said(Book(more: $"\ncheck 回復する {claim}\n", two: two), "SR401")));
    }

    // Of what a pair ended: from its end.
    [Fact]
    public void After_a_row_of_a_pair_is_after_its_end()
    {
        var wb = Book(more: "\npair 回 from 失敗\n  run 開始 to 終了 gap 10min\n\ncheck 回復する all(回, any(回復 after this within 1min))\n");
        Assert.Contains("; the nearest is 0:01:05 after it", Assert.Single(Said(wb, "SR401")));
    }
}
