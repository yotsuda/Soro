namespace Soro.Tests;

/// <summary>
/// The 117th trial (DESIGN.md §11.415): `same` after a time of a row is of that row; what an aggregate gathers of groups is
/// what `show` says, a key too; and a pair `by K` that counts its own rows by the time alone is told.
/// </summary>
public class HundredSeventeenthTimeTests
{
    const string Read = """
        table logs from "*.log"
          format "{時刻:datetime} {内容}"
          col 元 = file()
          find 内容 "wc={wc}"
          find 内容 "step={段}"
          subset 失敗 where 内容 has "timed out"
          subset 成功 where 内容 has "connected"

        pair 回 from 失敗
          by wc
          run 開始 to 終了 gap 10min
        """;

    // Two that fail in the same seconds, A four times and B three, and C alone; each begins at one step and ends at another.
    const string A = "2026-10-01 10:00:01 timed out wc=A step=1\n2026-10-01 10:00:03 timed out wc=A step=2\n2026-10-01 10:00:05 timed out wc=A step=2\n2026-10-01 10:00:07 timed out wc=A step=3\n2026-10-01 10:00:09 connected wc=A step=1\n2026-10-01 10:00:10 connected wc=A step=3\n"
        + "2026-10-02 10:00:01 timed out wc=C step=1\n2026-10-02 10:00:02 timed out wc=C step=1\n2026-10-02 10:00:03 timed out wc=C step=1\n2026-10-02 10:00:06 connected wc=C step=1\n";
    const string B = "2026-10-01 10:00:02 timed out wc=B step=1\n2026-10-01 10:00:04 timed out wc=B step=1\n2026-10-01 10:00:06 timed out wc=B step=1\n2026-10-01 10:00:08 connected wc=B step=1\n";

    static Workbook Book(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), A);
        File.WriteAllText(Path.Combine(dir, "b.log"), B);
        return new((Read + "\n" + more).Replace("\r\n", "\n"), dir);
    }

    static string Asked(string question, string more = "")
    {
        var wb = Book(more);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        return wb.Query(question);
    }

    // (Without what is said before the answer: `same 段` asked by a run that goes through several steps is that of the
    // step it began at, and SR326 says so. DESIGN.md §11.434.)
    static string Column(string formula) =>
        string.Join(" ", Asked($"回 show x = {formula}").Replace("\r\n", "\n").Split('\n').SkipWhile(l => l.StartsWith('(')).Skip(2).Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => l.Split(' ')[0]));

    [Theory]
    [InlineData("first(成功 after this.終了 same wc).at", "a.log:5 b.log:4 a.log:10")]
    [InlineData("first(成功 after this.終了.時刻 same wc).at", "a.log:5 b.log:4 a.log:10")]
    [InlineData("first(成功 after this.終了.時刻 within 5min same wc).at", "a.log:5 b.log:4 a.log:10")]
    [InlineData("first(成功 after this.開始.時刻 same wc).at", "a.log:5 b.log:4 a.log:10")]
    // Of the row that is named: the step the run ended at, and the one it began at.
    [InlineData("first(成功 after this.終了 same wc, 段).at", "a.log:6 b.log:4 a.log:10")]
    [InlineData("first(成功 after this.終了.時刻 same wc, 段).at", "a.log:6 b.log:4 a.log:10")]
    [InlineData("first(成功 after this.開始 same wc, 段).at", "a.log:5 b.log:4 a.log:10")]
    [InlineData("first(成功 after this same wc, 段).at", "a.log:5 b.log:4 a.log:10")]
    [InlineData("count(成功 after this.終了 same 段)", "1 3 1")]
    // By a formula, of that row.
    [InlineData("first(成功 after this.終了 same find(内容, \"wc={}\"), find(内容, \"step={}\")).at", "a.log:6 b.log:4 a.log:10")]
    [InlineData("first(成功 after this.終了.時刻 same find(内容, \"wc={}\")).at", "a.log:5 b.log:4 a.log:10")]
    // The row that asks, and the row it names, each by its own key.
    [InlineData("count(成功 same wc after this.終了 same wc)", "2 1 1")]
    [InlineData("count(成功 same 段 after this.終了 same 段)", "0 3 1")]
    public void Same_after_an_end_is_of_that_row(string formula, string comes) => Assert.Equal(comes, Column(formula));

    [Fact]
    public void Same_after_a_time_of_a_row_is_of_that_row()
    {
        Assert.EndsWith("=> \"b.log:4\"", Asked("first(成功 after 印.時刻 same wc).at", "mark 印 = first(失敗 where wc = \"B\")\n"));
        Assert.EndsWith("=> \"b.log:4\"", Asked("first(成功 after first(失敗 where wc = \"B\").時刻 same wc).at"));
        Assert.EndsWith("=> \"a.log:10\"", Asked("first(成功 after last(回).終了.時刻 same wc).at"));
        // (A value that is a time and no row's.)
        Assert.Contains("`same wc` is of the row named before it, and here is a date and time", Asked("first(成功 after 時 same wc).at", "value 時 = 2026-10-01 10:00:00\n"));
    }

    [Theory]
    [InlineData("only(回 show n by n)", "=> 4")]
    [InlineData("only(回 where wc = \"A\" show n by n)", "=> 4")]
    [InlineData("max(回 show n by n)", "=> 4")]
    [InlineData("sum(回 show n by n)", "=> 7")]
    [InlineData("max(回 show wc by wc)", "=> \"C\"")]
    [InlineData("max(回 show count() by n)", "=> 2")]
    [InlineData("count(回 show n by n)", "=> 2")]
    [InlineData("max(回 show n, count() by n)", "=> 2")]
    public void An_aggregate_gathers_what_show_says(string question, string comes)
    {
        // (`only`: of A alone, whose four are one value.)
        string more = question.StartsWith("only", StringComparison.Ordinal) ? "  where wc = \"A\"\n" : "";
        Assert.EndsWith(comes, Asked(question.Replace("回 where wc = \"A\" show", "回 show"), more + "  col n = count(失敗 during this same wc)\n"));
    }

    [Fact]
    public void Two_keys_shown_are_two_things() =>
        Assert.Contains("gathers one thing of each group, and `show` says 2", Book().Query("only(回 show wc, 開始 by wc, 開始)"));

    static Diagnostic? Told(string col) => Book($"  col x = {col}\n").Diagnostics.SingleOrDefault(d => d.Code == "SR318");

    [Fact]
    public void A_pair_that_counts_its_rows_by_the_time_alone_is_told()
    {
        Assert.Equal("`count(失敗 during this)` goes by the time alone, over the rows of every wc, where '回' is `by wc`: on 2 of its 3 rows it comes to another answer than over the row's own (the first, the row at a.log:1). "
            + "Of the row's own: `count(失敗 during this same wc)`. Of the others: `失敗 where wc != this.wc`", Told("count(失敗 during this)")!.Message);
        Assert.Contains("`all(失敗 during this same wc, 段 = \"1\")`", Told("all(失敗 during this, 段 = \"1\")")!.Message);
        Assert.Contains("`any(失敗 after this within 5min same wc)`", Told("any(失敗 after this within 5min)")!.Message);
        // (B's run ends at 06, and A writes at 07.)
        Assert.NotNull(Told("count(失敗 after this within 1s) + 0"));
    }

    [Theory]
    // The row's own; the others; the whole table; a condition of its own; another table; no rows of another in the time.
    [InlineData("count(失敗 during this same wc)")]
    [InlineData("count(失敗 where wc != this.wc during this)")]
    [InlineData("count(logs where 失敗 during this)")]
    [InlineData("count(失敗 where 段 = \"1\" during this)")]
    [InlineData("first(成功 after this).at")]
    [InlineData("count(失敗)")]
    public void Of_what_says_whose_nothing_is_told(string col) => Assert.Null(Told(col));

    [Fact]
    public void A_question_of_the_pair_and_a_page_that_quotes_it_are_told_too()
    {
        const string said = "(`count(失敗 during this)` goes by the time alone, over the rows of every wc";
        Assert.StartsWith(said, Asked("回 show wc, n = count(失敗 during this) where wc != \"C\" sort wc"));
        Assert.DoesNotContain("by the time alone", Asked("回 show wc, n = count(失敗 during this same wc)"));
        Assert.DoesNotContain("by the time alone", Asked("失敗 show wc, n = count(失敗 after this within 5s)"));
        Assert.Single(Book("\npage p\n  {{ 回 show wc, count(失敗 during this) }}\n").Diagnostics, d => d.Code == "SR318");
    }

    [Fact]
    public void It_goes_as_the_rows_do()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), A);
        string text = (Read + "\n  col x = count(失敗 during this)\n").Replace("\r\n", "\n");
        Assert.DoesNotContain(new Workbook(text, dir).Diagnostics, d => d.Code == "SR318");
        File.WriteAllText(Path.Combine(dir, "b.log"), B);
        Assert.Contains(new Workbook(text, dir).Diagnostics, d => d.Code == "SR318");
        Assert.DoesNotContain(new Workbook(text.Replace("  by wc\n", ""), dir).Diagnostics, d => d.Code == "SR318");
    }
}
