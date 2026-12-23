namespace Soro.Tests;

/// <summary>
/// The 111th trial (DESIGN.md §11.405): a question of groups reads as the pivot it is (a column of rows sorted by its
/// time, names read by one another, keys that run by steps); a `?` after what closes is `\?` when it is the letter; the
/// recovery of each is a row; "every day" is of every one; and a row picked twice on a line is written twice.
/// </summary>
public class HundredEleventhTimeTests
{
    // A fails first and is over last; B fails last and is over first.
    const string Read = """
        table 試行 from "log.csv"
          subset 失敗 where 種 = "失敗"
          subset 成功 where 種 = "成功"

        """;

    static string Folder()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), "時刻,元,種,値\n2026-01-01 10:00:00,A,失敗,1\n2026-01-01 10:00:01,B,失敗,2\n2026-01-01 10:00:02,B,失敗,2\n"
            + "2026-01-01 10:00:05,B,成功,3\n2026-01-01 10:00:07,A,成功,4\n2026-01-04 10:00:09,A,成功,5\n");
        return dir;
    }

    static string Lf(string text) => text.Replace("\r\n", "\n");

    static Workbook Book(string more = "") => new(Lf(Read) + Lf(more), Folder());

    static string Ask(Workbook wb, string question) => wb.Query(question).Split("=>")[^1].Trim().Split('\n')[0].Trim();

    static void NoErrors(Workbook wb) => Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);

    const string Over = "first(成功 same 元 after max(時刻))";

    [Fact]
    public void A_pivot_is_sorted_by_a_column_of_the_row_it_holds()
    {
        var wb = Book($"\npivot 回復 from 失敗\n  rows 元\n  col r = {Over}\n  sort r.時刻\n\npivot 逆 from 失敗\n  rows 元\n  col r = {Over}\n  sort r.時刻 desc\n\npivot 名前 from 失敗\n  rows 元\n  col r = {Over}\n  col t = r.時刻\n  sort r.時刻\n");
        NoErrors(wb);
        Assert.Equal("\"B\"", Ask(wb, "first(回復).元"));
        Assert.Equal("\"A\"", Ask(wb, "first(逆).元"));
        Assert.Equal("\"B\"", Ask(wb, "first(名前).元"));
        Assert.DoesNotContain("sort:", TextReport.Render(wb));
        Assert.Equal("\"B\"", Ask(wb, $"first(失敗 show r = {Over} by 元 sort r.時刻).元"));
    }

    [Fact]
    public void A_table_is_sorted_by_a_part_of_a_time()
    {
        var wb = Book("\ntable 日順 from 試行\n  sort 時刻.date desc, 値\n");
        NoErrors(wb);
        Assert.Equal("5", Ask(wb, "first(日順).値"));
        Assert.Equal("4", Ask(wb, "last(日順).値"));
        // What is wrong with it is said as of any formula.
        Assert.Contains(Book("\ntable 日順 from 試行\n  sort 時刻.dat\n").Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("not '.dat'"));
    }

    [Fact]
    public void A_column_a_file_names_in_two_parts_is_read_by_that_name()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "d.csv"), "http.status,v\n500,x\n200,y\n");
        var wb = new Workbook("table d from d.csv\n  sort http.status\n", dir);
        NoErrors(wb);
        Assert.Equal("\"y\"", Ask(wb, "first(d).v"));
        Assert.Equal("1", Ask(wb, "count(d where http.status = 500)"));
    }

    [Fact]
    public void A_joined_column_is_sorted_by_as_ever()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "id,名前\n1,x\n2,y\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "id,名前\n1,z\n2,a\n");
        var wb = new Workbook("table a from a.csv\n  key id\n\ntable b from b.csv\n  key id\n\ntable 両 from a\n  join b on id = id\n  sort b.名前\n", dir);
        NoErrors(wb);
        Assert.Equal("\"y\"", Ask(wb, "first(両).名前"));
    }

    [Fact]
    public void A_name_a_pivot_has_not_is_said_where_it_is_sorted_by()
    {
        Assert.Contains(Book("\npivot P from 失敗\n  rows 元\n  col n = count()\n  sort 件数\n").Diagnostics,
            d => d is { Code: "SR205", Severity: Severity.Error } && d.Message.Contains("'P' has no column '件数' to sort by"));
        // Of the columns `across` makes, one of a value that is not there today: no mistake of the book.
        Assert.Contains(Book("\npivot P from 試行\n  rows 元\n  across 種\n  cell count()\n  sort 中止 desc\n").Diagnostics, d => d is { Code: "SR205", Severity: Severity.Warning });
    }

    // `largest(失敗 show … by 元, r.時刻)` was SR213 in a question, and right in the book.
    [Fact]
    public void Groups_in_a_question_are_put_in_order_by_a_formula()
    {
        var wb = Book($"\nmark 回復 = largest(失敗 show r = {Over} by 元, r.時刻).r\n");
        NoErrors(wb);
        Assert.Contains("10:00:07", Ask(wb, "回復.時刻"));
        Assert.Contains("10:00:07", Ask(wb, $"largest(失敗 show r = {Over} by 元, r.時刻).r.時刻"));
        Assert.Contains("10:00:05", Ask(wb, $"smallest(失敗 show r = {Over} by 元, r.時刻 + 1s).r.時刻"));
        Assert.Equal("\"B\"", Ask(wb, "largest(失敗 show n = count() by 元, n * 2).元"));
        Assert.Equal("\"B\"", Ask(wb, "largest(失敗 show n = count() by 元 having n > 1, n * 2).元"));
        Assert.Equal("true", Ask(wb, "all(失敗, any(成功 after this same 元))"));
    }

    [Fact]
    public void What_is_shown_of_a_group_reads_the_names_shown()
    {
        var wb = Book();
        string said = wb.Query($"失敗 show 待ち = t - max(時刻), r = {Over}, t = r.時刻 by 元 sort t");
        Assert.DoesNotContain("SR", said);
        Assert.Matches(@"B\s+0:00:03\s", said);
        Assert.True(said.IndexOf("  B ", StringComparison.Ordinal) < said.IndexOf("  A ", StringComparison.Ordinal));
        // The pivot the answer ends with says the same.
        string pivot = Lf(said)[(Lf(said).IndexOf("In the book, as a pivot:\n", StringComparison.Ordinal) + "In the book, as a pivot:\n".Length)..];
        var kept = Book("\n" + string.Join("\n", pivot.Split('\n').Select(l => l.Length > 2 ? l[2..] : l)) + "\n");
        NoErrors(kept);
        Assert.Equal("\"B\"", Ask(kept, "first(失敗_by_元).元"));
        // Round in a ring: unknown, as a name that is not there; it is answered all the same.
        Assert.Contains("SR", wb.Query("失敗 show a = b + 1, b = a + 1 by 元"));
    }

    [Theory]
    [InlineData("count(試行 show n = count() by 日 = 時刻.date every day)", "4")]
    [InlineData("count(試行 show n = count() by 日 = 時刻.date every day having n = 0)", "2")]
    [InlineData("all(試行 show n = count() by 日 = 時刻.date every day, n > 0)", "false")]
    [InlineData("all(試行 show n = count() by 日 = 時刻.date, n > 0)", "true")]
    [InlineData("min(試行 show count() by 日 = 時刻.date every day)", "0")]
    public void Groups_run_by_steps_within_an_aggregate(string question, string answer) => Assert.Equal(answer, Ask(Book(), question));

    [Fact]
    public void Groups_run_by_steps_asked_alone_and_in_a_page()
    {
        var wb = Book("\npage 所見\n  {{ 試行 show n = count() by 日 = 時刻.date every day }}\n\n  毎日あった {{ check all(試行 show n = count() by 日 = 時刻.date every day, n > 0) }}。\n");
        string alone = wb.Query("試行 show n = count() by 日 = 時刻.date every day");
        Assert.Contains("4 groups, in the order of 日", alone);
        Assert.Matches(@"2026-01-02\s+0", alone);
        Assert.Contains("rows 日 = 時刻.date every day", alone);
        // Without `show`, by a name `show` gives, chosen, the largest, by a name for the pivot.
        Assert.Contains("4 groups", wb.Query("試行 by 日 = 時刻.date every day"));
        Assert.Contains("4 groups", wb.Query("試行 show 日 = 時刻.date, n = count() by 日 every day as 日別"));
        Assert.Contains("2 groups of 4", wb.Query("試行 show n = count() by 日 = 時刻.date every day having n = 0"));
        Assert.Matches(@"2026-01-01\s+5", wb.Query("試行 show n = count() by 日 = 時刻.date every day top 1"));
        Assert.Contains("SR241", wb.Query("試行 show n = count() by 元 every day"));
        string page = Lf(TextReport.Render(wb));
        Assert.Contains("2026-01-03", page);
        Assert.Contains("✗", page);
    }

    [Theory]
    [InlineData("find 内容 \"v/{版}\\?\"", "1.2")]
    [InlineData("find 内容 \"v/{版}\\?x=\"", "1.2")]
    [InlineData("find 内容 \"(ok)\\? v/{版}\\?\"", "1.2")]
    [InlineData("find 内容 \"?x={版:int}\"", "7")]
    [InlineData("col 版 = find(内容, \"v/{}\\?\")", "1.2")]
    public void A_question_mark_the_line_writes(string line, string answer)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-01-01 10:00:00 get (ok)? v/1.2?x=7\n2026-01-01 10:00:01 done\n");
        var wb = new Workbook($"table t from \"a.log\"\n  format \"{{時刻:datetime}} {{内容}}\"\n  {line}\n", dir);
        NoErrors(wb);
        Assert.Contains(answer, Ask(wb, "first(t).版"));
    }

    [Theory]
    [InlineData("format \"{時刻:datetime} {内容}\"\n  find 内容 \"v/{版}?\"", "`{版}\\?`")]
    [InlineData("format \"{時刻:datetime} {内容}\"\n  find 内容 \"v/{版}?x=\"", "`{版}\\?`")]
    [InlineData("format \"{時刻:datetime} {内容}\"\n  find 内容 \"(ok)? v/{版}\"", "`(ok)\\?`")]
    [InlineData("format \"{時刻:datetime} (ok)? {内容}\"", "`(ok)\\?`")]
    [InlineData("start \">>> {題}\"\n  end \"<<< [done]? \"", "`[done]\\?`")]
    public void One_after_what_closes_that_is_no_tag_is_said_with_what_to_write(string lines, string how)
    {
        var said = new Workbook($"table t from \"a.log\"\n  {lines}\n", TestDirs.New()).Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message).ToList();
        Assert.Contains(said, m => m.Contains(how));
    }

    [Theory]
    [InlineData("ready (y/n)? {x}", "ready (y/n)\\? {{x}}")]
    [InlineData("what? [a]", "what? [a]")]
    public void What_a_line_writes_is_put_into_a_format(string line, string format) => Assert.Equal(format, PatternRows.Written(line));

    [Fact]
    public void A_sentence_of_every_day_holds_a_claim()
    {
        var wb = Book("\npage 所見\n  失敗は毎日出て、合わせて {{ count(失敗) }} 件。\n");
        Assert.Contains("every day", Assert.Single(wb.Diagnostics, d => d.Code == "SR298").Message);
        Assert.DoesNotContain(Book("\npage 所見\n  毎日出ている {{ check all(試行 show n = count() by 日 = 時刻.date every day, n > 0) }}。\n").Diagnostics, d => d.Code == "SR298");
    }

    [Fact]
    public void A_row_picked_twice_on_a_line_is_written_twice()
    {
        var wb = Book("\npage 所見\n  最後は {{ last(試行 where 値 > 3).元 }}（{{ last(試行 where 値 > 3).時刻 }}）。\n");
        Assert.Contains("`mark NAME = last(試行 where 値 > 3)`", Assert.Single(wb.Diagnostics, d => d.Code == "SR287").Message);
        // Once, or the row's name already: nothing.
        Assert.DoesNotContain(Book("\npage 所見\n  最後は {{ last(試行 where 値 > 3).元 }}（{{ last(試行).時刻 }}、{{ last(試行).元 }}）。\n").Diagnostics, d => d.Code == "SR287");
    }
}
