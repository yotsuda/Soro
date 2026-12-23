namespace Soro.Tests;

/// <summary>
/// The 114th trial (DESIGN.md §11.410): the number of a section is no number typed; a date typed in a page; the rows about
/// a condition where nothing is marked, and `show` written last; an `old` that is nearly in the book. And the numbers of a
/// page read by their figures alone, in every language (§11.411).
/// </summary>
public class HundredFourteenthTimeTests
{
    const string Read = """
        table logs from "*.log"
          format "{時刻:datetime} {重さ} {内容}"
          col 元 = file()
          subset 失敗 where 重さ = "Error"
          subset 回復 where 内容 has "recovered"

        """;

    const string Log = "2026-10-24 10:00:00 Info begin\n2026-10-24 10:00:01 Error failed\n2026-10-24 10:00:02 Info recovered\n2026-10-24 10:00:03 Info end\n";

    static string Lf(string text) => text.Replace("\r\n", "\n");

    static Workbook Book(string page = "", string read = Read)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), Log);
        return new(Lf(page) + Lf(read), dir);
    }

    static List<string> Said(Workbook wb, string code) => [.. wb.Diagnostics.Where(d => d.Code == code).Select(d => d.Message)];

    const string Claim = "{{ check all(失敗, any(回復 after this same 元)) }}";

    [Theory]
    // The number of a section of the page, as it is written there or several together, in any language.
    [InlineData("どれも 2. の再試行で直った。", null)]
    [InlineData("Every one is of 2. below.", null)]
    [InlineData("どれも下の 2〜3 のどれか。", null)]
    [InlineData("Each is of 2, 3 or none; see 2–3.", null)]
    // A number that is of no section, or alone, is typed.
    [InlineData("Every failure is one of 7.", "`7`)")]
    [InlineData("下の 2〜7 のどれか。", "`2`, `7`)")]
    [InlineData("気にかけるのは 2 だけ。", "`2`)")]
    public void The_number_of_a_section_is_no_number_typed(string sentence, string? typed)
    {
        var said = Said(Book($"page 所見\n  1. {sentence}\n\n  2. **Retries** {{{{ count(回復) }}}}\n\n  3. **Rest**\n\n"), "SR268");
        if (typed == null) Assert.Empty(said);
        else Assert.Contains(typed, Assert.Single(said));
    }

    // By its figures alone: a name, a version, a place in a file, a case's number, HTML.
    [Theory]
    [InlineData("Case 0412, v2, 1.2.3, app.cpp:1268, KB5031455, 0x80070005, x86_64, 200/404, <b style=\"margin: 20px\">so</b>.")]
    [InlineData("一度も無い。1 行も無い。0 件。")]
    public void What_is_no_number_is_not_said(string sentence) => Assert.Empty(Said(Book($"page 所見\n  {sentence}\n\n"), "SR268"));

    [Theory]
    [InlineData("同じ日（2026-10-24 と 2026/12/23）", "2 dates are", "`2026-10-24`, `2026/12/23`")]
    [InlineData("## 2026-10-24 の失敗", "A date is", "`2026-10-24`")]
    [InlineData("On 2026-10-24, at 10:00:01.", "2 dates and times of day are", "`10:00:01`, `2026-10-24`")]
    // (A date with its time is that time.)
    [InlineData("At 2026-10-24 10:00:01.", "A time of day is", "`10:00:01`")]
    public void A_date_typed_is_said(string sentence, string many, string written)
    {
        var said = Assert.Single(Said(Book($"page 所見\n  {sentence}\n\n"), "SR260"));
        Assert.Contains(many, said);
        Assert.Contains(written, said);
    }

    [Theory]
    [InlineData("版が出たのは {{ \"2026-10-01\" }}。")]
    [InlineData("`2026-10-24` と Update_2026-10-24_022853.log と 1.2026-10-24")]
    [InlineData("2026-10-24 の行は {{ count(logs where 時刻.date = 2026-10-24) }}。")]
    [InlineData("比は 2026-99-24。{{ only(失敗.時刻.date) }}")]
    public void Not_one_that_is_quoted_a_name_or_asked_by(string sentence) =>
        Assert.Empty(Said(Book($"page 所見\n  {sentence}\n\n"), "SR260"));

    static string Asked(string said, string start) => System.Text.RegularExpressions.Regex.Matches(said, "`([^`]+)`").Select(m => m.Groups[1].Value).Last(q => q.StartsWith(start, StringComparison.Ordinal));

    [Fact]
    public void Rows_of_a_condition_need_no_mark()
    {
        var wb = Book();
        var said = wb.Query("logs where 重さ = \"Error\" marked within 1 rows");
        Assert.Contains("marks no rows", said);
        // As it says.
        Assert.Equal("logs around (logs where 重さ = \"Error\") within 1 rows", Asked(said, "logs around"));
        Assert.Contains("3 rows within 1 rows of 1 row", wb.Query(Asked(said, "logs around")));
        Assert.Contains("around (logs where CONDITION) within 5 rows", wb.Query("logs marked"));
        Assert.Contains("around (logs where CONDITION) within 2s", wb.Embed("{{ logs marked within 2s }}"));
    }

    [Theory]
    [InlineData("logs around 2026-10-24 10:00:01 within 1s show 時刻, 内容", "logs show 時刻, 内容 … around 2026-10-24 10:00:01 within 1s")]
    [InlineData("logs around first(失敗) within 1 rows show 内容", "logs show 内容 … around first(失敗) within 1 rows")]
    [InlineData("logs marked within 1 rows show 内容", "logs show 内容 … marked within 1 rows")]
    public void What_to_show_comes_first(string asked, string told)
    {
        var said = Book(read: Read + "  mark where 失敗\n").Query(asked);
        Assert.Contains($"`{told}`", said);
        Assert.DoesNotContain("unexpected", said);
        Assert.Contains("recovered", Book(read: Read + "  mark where 失敗\n").Query(told.Replace(" …", "")));
    }

    [Fact]
    public void Of_many_columns_that_show_chooses_them_is_said()
    {
        string wide = Read.Replace("  col 元", "  col a = 1\n  col b = 2\n  col c = 3\n  col d = 4\n  col 元");
        Assert.Contains("`logs show 時刻, 重さ, 内容, at … around first(失敗) within 1s`", Book(read: wide).Query("logs around first(失敗) within 1s"));
        Assert.Contains("(all 8 columns", Book(read: wide).Query("logs around first(失敗) within 1 rows"));
        Assert.DoesNotContain("(all 8 columns", Book(read: wide).Query("logs show 内容 around first(失敗) within 1s"));
        Assert.DoesNotContain(" columns; of some", Book().Query("logs around first(失敗) within 1s"));
    }

    [Theory]
    [InlineData("  subset 未完 where not any(回復 after this same 元))\n", "any(回復 after this same 元)` (line 6): after that `old` has `)`, and the book nothing.")]
    [InlineData("  sabset 未完 where not any(回復 after this same 元)", "(line 6): before that `old` has `sa`, and the book `  su`.")]
    [InlineData("nothing of the kind is here", "source.")]
    public void An_old_that_is_nearly_there_says_where_it_parts(string old, string told)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), Log);
        string path = Path.Combine(dir, "book.soro");
        File.WriteAllText(path, Lf(Read).TrimEnd('\n') + "\n  subset 未完 where not any(回復 after this same 元)\n");
        Assert.EndsWith(told, BookWriter.Propose(path, null, [new TextEdit(old, "x")]).Message.TrimEnd());
    }
}
