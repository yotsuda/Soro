namespace Soro.Tests;

/// <summary>
/// The 118th trial (DESIGN.md §11.416): a claim of so many rows from a row, not so, says how many it takes, and that the row
/// is on the other side; what follows from a line that cannot be read is not said again; a name nothing is called by is said
/// in a page as in a check; a question of a value no row has says so.
/// </summary>
public class HundredEighteenthTimeTests
{
    const string Read = """
        table logs from "*.log"
          format "{時刻:datetime} {重さ} {内容}"
          col 元 = file()
          subset 失敗 where 重さ = "Error"
          subset 回復 where 内容 has "recovered"

        """;

    const string A = "2026-10-24 10:00:00 Info begin Client/1.2?x\n2026-10-24 10:01:00 Error failed\n2026-10-24 10:02:20 Error failed\n2026-10-24 10:03:25 Info recovered\n2026-10-24 10:09:00 Info end\n";
    const string B = "2026-10-24 11:00:00 Error failed\n";

    static string Lf(string text) => text.Replace("\r\n", "\n");

    static Workbook Book(string page = "", string more = "", bool two = false, string read = Read)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), A);
        if (two) File.WriteAllText(Path.Combine(dir, "b.log"), B);
        return new(Lf(page) + Lf(read) + Lf(more), dir);
    }

    [Theory]
    [InlineData("all(失敗, any(回復 after this within 1 rows same 元))", false, "; the nearest is 2 rows after it")]
    [InlineData("all(失敗, any(回復 after this within 1 rows same 元))", true, "; without `within 1 rows`, 1 of them has one and 1 has none, the farthest 2 rows after its row (a.log:2)")]
    [InlineData("all(失敗, any(回復 before this within 2 rows same 元))", false, "; none of them has one without `within 2 rows` either; after it, each of them has one, the farthest 2 rows (a.log:2) (`around this` looks on both sides)")]
    [InlineData("all(失敗, any(回復 before this within 1min same 元))", false, "; none of them has one without `within 1min` either; after it, each of them has one, the farthest 0:02:25 (a.log:2) (`around this` looks on both sides)")]
    [InlineData("all(失敗, any(logs where 内容 has \"end\" around this within 1 rows same 元))", false, "; without `within 1 rows`, each of them has one, the farthest 3 rows from its row (a.log:2)")]
    // Of a pair, from its last row.
    [InlineData("all(回, any(logs where 内容 has \"end\" after this within 1 rows))", false, "; the nearest is 2 rows after it")]
    public void A_claim_not_so_of_so_many_rows_says_how_many(string claim, bool two, string told)
    {
        var wb = Book(two: two, more: "\npair 回 from 失敗\n  run 開始 to 終了 gap 10min\n");
        Assert.Contains(told, wb.Query(claim));
    }

    // Where only some have one on the other side, or it is further off there, that side is not said.
    [Theory]
    [InlineData("all(失敗, any(回復 before this within 1 rows same 元))", true)]
    [InlineData("all(失敗, any(logs where 重さ = \"Info\" after this within 1 rows same 元))", false)]
    public void The_other_side_is_said_where_it_would_do(string claim, bool two) =>
        Assert.Equal(!two, Book(two: two).Query(claim).Contains("looks on both sides"));

    [Theory]
    [InlineData("  find 内容 \"Client/{版}\\?\"\n", "SR110", "max(len(logs.版))")]
    [InlineData("  col 版 = find(内容, \"Client/{}?\"))\n", "SR111", "first(失敗).版")]
    [InlineData("  subset 版 where 内容 hass \"Client\"\n", "SR111", "check any(版 before first(失敗))")]
    public void What_follows_from_a_line_that_cannot_be_read_is_not_said(string line, string code, string quoted)
    {
        string page = "page 所見\n  {{ count(logs where 版 is not empty) }} {{ 版別 show 版 }} {{ " + quoted + " }}\n\n";
        var wb = Book(page, "\npivot 版別 from logs\n  where 版 is not empty\n  rows 版\n  col 最初 = min(時刻)\n", read: Read.TrimEnd() + "\n" + line);
        foreach (var text in wb.Decl.Pages.SelectMany(p => p.Texts)) wb.Embed(text.Text);
        Assert.Equal(code, Assert.Single(wb.Diagnostics.Concat(wb.QuoteFindings()), d => d.Severity == Severity.Error || d.Code == "SR257").Code);
        // (Another name that is not there is said all the same.)
        Assert.Contains(Book(more: "\ncheck count(logs where 番 = 1) = 0\n", read: Read.TrimEnd() + "\n" + line).Diagnostics, d => d.Message.Contains("'番'"));
    }

    // No row is so near, and the name was never read: false, and `not any(…)` a ✓.
    [Fact]
    public void A_name_nothing_is_called_by_is_said_in_a_page_and_a_question()
    {
        const string claim = "all(失敗, not any(無い名 before this within 1 rows same 元))";
        var wb = Book($"page 所見\n  {{{{ check {claim} }}}}\n\n");
        wb.Embed($"{{{{ check {claim} }}}}");
        Assert.Contains("unknown name '無い名'", Assert.Single(wb.QuoteFindings()).Message);
        Assert.Contains("unknown name '無い名'", wb.Query("失敗 show 時刻, any(無い名 before this within 1 rows same 元)"));
        Assert.Contains("unknown name '無い名'", wb.Query("失敗 show count() by 前 = any(無い名 before this within 1 rows same 元)"));
        Assert.Contains("unknown name '無い名'", wb.Query("失敗 show n = count(where any(無い名 before this within 1 rows)) by 元"));
        Assert.Contains("unknown name '無い名'", wb.Query("count(無い名)"));
        // (A column's name, where no row asks, is told as before.)
        Assert.Contains("has no table here", wb.Query("max(時刻)"));
    }

    [Theory]
    [InlineData("logs where 元 = \"b.log\"", "(no row of 'logs' has 元 = \"b.log\": it has \"a.log\")")]
    [InlineData("count(logs where 重さ = \"Fatal\")", "(no row of 'logs' has 重さ = \"Fatal\": it has \"Info\", \"Error\")")]
    [InlineData("logs show count() where 重さ = \"Eror\" by 元", "(no row of 'logs' has 重さ = \"Eror\"")]
    [InlineData("logs where 重さ = \"Eror\" around 失敗 within 1 rows", "(no row of 'logs' has 重さ = \"Eror\"")]
    [InlineData("logs where 重さ = \"Error\" and 内容 has \"nothing\"", null)]
    // (Within an `or` too, from §11.419: the side that is of no row went unseen behind the rows of the other.)
    [InlineData("logs where 重さ = \"Eror\" or 重さ = \"Error\"", "(no row of 'logs' has 重さ = \"Eror\"")]
    public void A_value_no_row_has_is_said_before_the_answer(string question, string? said)
    {
        string answer = Book().Query(question);
        if (said == null) Assert.DoesNotContain("no row of 'logs' has", answer);
        else Assert.Contains(said, answer);
    }

    // Of many values, those near the one written; none of a column that is masked.
    [Fact]
    public void Of_many_values_the_near_ones()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "名\n" + string.Concat(Enumerable.Range(0, 20).Select(i => $"Update_{i * 7919 % 1000:000}_{i * 104729 % 100000:00000}\n")) + "WebClient\n");
        var wb = new Workbook("table t from \"t.csv\"\n", dir);
        Assert.Contains("near it is \"WebClient\")", wb.Query("t where 名 = \"Web\""));
        Assert.Contains("near it is \"Update_919_04729\")", wb.Query("t where 名 = \"Update_919_04792\""));
        var masked = new Workbook("table t from \"t.csv\"\n  mask 名\n", dir).Query("t where 名 = \"Web\"");
        Assert.DoesNotContain("WebClient", masked);
    }

    // What was going on at a row of another kind: `at`, which a word asked for is told.
    [Fact]
    public void A_row_within_one_of_a_pair_is_said_with_at()
    {
        var wb = Book(more: "\npair 処理 from logs\n  by 元\n  start 開始 = 内容 has \"begin\"\n  end 終了 = 内容 has \"end\"\n", two: true);
        Assert.Contains("=> false", wb.Query("all(失敗, any(処理 at this same 元))"));
        Assert.Contains("=> 2", wb.Query("count(失敗 where any(処理 where 開始.内容 has \"begin\" at this same 元))"));
        Assert.Contains("are `at` it: any(TABLE at this same COLUMN)", wb.Query("all(失敗, any(処理 containing this same 元))"));
    }
}
