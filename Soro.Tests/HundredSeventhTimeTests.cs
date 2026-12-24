using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 107th trial (DESIGN.md §11.399): a product's setup logs again. A question of groups stands within an aggregate, with
/// no pivot made for one sentence; formulas and a question of rows are asked together; a silence that is its writer's
/// rhythm is said; what a question shows of a group may ask as the group's row.
/// </summary>
public class HundredSeventhTimeTests
{
    // Two downloads, each failing 4 times in its own file, each made good after.
    static string Folder()
    {
        var dir = TestDirs.New();
        void Log(string name, string what, int from)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 4; i++) sb.Append($"2026-12-01 10:0{i}:{from:00} Web: failed '{what}'\n");
            sb.Append($"2026-12-01 10:05:{from:00} Web: done '{what}'\n");
            File.WriteAllText(Path.Combine(dir, name), sb.ToString());
        }
        Log("Install_1.log", "Ring", 2);
        Log("Update_1.log", "Xml", 1);
        return dir;
    }

    const string Read = "table logs from \"*.log\"\n  format \"{time:datetime} {writer}: {message}\"\n  col 元 = file()\n  sort time\n  subset 失敗 where message starts \"failed\"\n\n";

    static Workbook Book(string more = "") => new(Read + more.Replace("\r\n", "\n"), Folder());

    [Theory]
    [InlineData("only(失敗 show count() by 名 = match(message, \"'(.+)'\"))", "4")]
    [InlineData("only(失敗 show count() by 元)", "4")]
    [InlineData("max(logs show n = count() by 元)", "5")]
    [InlineData("sum(logs show count() where message has \"done\" by 元)", "2")]
    [InlineData("count(logs show n = count() by time = time.minute having n > 1)", "5")]
    [InlineData("all(logs show n = count() by 元, n = 5)", "true")]
    [InlineData("any(logs show n = count() by 元 having n > 5)", "false")]
    [InlineData("largest(logs show 最後 = max(time) by 元, 最後).元", "\"Install_1.log\"")]
    [InlineData("first(logs show 最後 = max(time) by 元 sort 最後).元", "\"Update_1.log\"")]
    [InlineData("max(失敗 show first(logs where message starts \"done\" same 元 after max(time)).time by 元)", "2026-12-01 10:05:02")]
    [InlineData("max(失敗 show count() by 元) + only(logs show count() by 元)", "9")]
    // (A key that is a formula, and a condition that says its name: the condition is read by the name the key goes by
    // among the rows, which was made of the question's words, and the book could not be opened. Random edits, number 1582.)
    [InlineData("sum(logs show count() where 分 >= 1 by 分 = time.minute)", "8")]
    public void An_aggregate_goes_over_the_groups_of_a_question(string formula, string comes)
    {
        Assert.EndsWith("=> " + comes, Book().Query(formula));
        // (In the book too, as a value; and no table more, in it or in what it says of its tables.)
        var wb = Book($"value v = {formula}\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.EndsWith("=> " + comes, wb.Query("v"));
        Assert.Equal(["logs", "失敗"], wb.Tables.Select(t => t.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("show", wb.Query("無い where 元 = \"a\""));
    }

    [Theory]
    [InlineData("page findings\n  それぞれ {{ only(失敗 show count() by 元) }} 回。\n")]
    [InlineData("page findings\n  {{ check all(失敗 show n = count() by 元, n = 4) }}\n")]
    [InlineData("check 同じ all(失敗 show n = count() by 元, n = 4)\n")]
    [InlineData("table 一つ\n  col a : int\n  col b = a + only(失敗 show count() by 元)\n  - 1\n")]
    [InlineData("pivot 数 from logs\n  rows writer\n  col 率 = count() / max(失敗 show count() by 元)\n")]
    public void Wherever_a_formula_stands(string more)
    {
        var wb = Book(more);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity != Severity.Info));
        // (And in a workbook, which calculates by a sheet of the groups.)
        XlsxExport.Write(wb, Path.Combine(TestDirs.New(), "b.xlsx"));
    }

    [Fact]
    public void Groups_that_differ_are_said_with_the_formula_that_asks()
    {
        var wb = Book("value v = only(logs show count() by 種 = left(message, 1))\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("SR307", said.Code);
        Assert.Equal(7, said.Line);
    }

    [Theory]
    [InlineData("max(logs show count())", "says them with `by`")]
    [InlineData("max(logs show count(), min(time) by 元)", "`show` says 2")]
    [InlineData("max(logs show count() where time > this.time by 元)", "the same whatever row asks")]
    [InlineData("max(logs show count() by 無い)", "SR205")]
    [InlineData("max(無い show count() by 元)", "SR201")]
    [InlineData("max(logs show count() by 頭 = left(無い, 2))", "SR201")]
    [InlineData("any(logs show n = count() by 元, n > 5)", "any(logs show n = count() by 元 having n > 5)")]
    [InlineData("count(logs show n = count() by 元, n = 5)", "count(logs show n = count() by 元 having n = 5)")]
    [InlineData("first(logs show n = count() by 元)", "said with `sort`")]
    [InlineData("rank(logs show n = count() by 元)", "goes along the rows")]
    [InlineData("only(count(失敗 by 名 = match(message, \"x\")))", "only(失敗 show count() by 名 = …)")]
    [InlineData("only(count(失敗 by 元))", "only(失敗 show count() by 元)")]
    [InlineData("count(失敗 by 元)", "only(失敗 show count() by 元), max(…)")]
    public void What_makes_no_groups_is_said_with_what_does(string asked, string said) => Assert.Contains(said, Book().Query(asked));

    [Fact]
    public void Formulas_and_then_a_question_of_rows_are_each_answered()
    {
        var wb = Book();
        var said = wb.Query("count(失敗), max(失敗.time), logs col 分 = time.minute show time, 分 where message has \"done\"").ReplaceLineEndings("\n");
        Assert.Contains("count(失敗)\n  => 8", said);
        Assert.Contains("=> 2026-12-01 10:03:02", said);
        Assert.Contains("logs: 2 of 10 rows", said);
        Assert.Contains("2 groups", wb.Query("count(失敗), 失敗 show count(), min(time) by 元"));
        Assert.Contains("is a second question of rows", wb.Query("logs show time, 失敗 show time"));
        Assert.Contains("is a second question of rows", wb.Query("count(logs), logs show time, 失敗 show time"));
        // (What the tools look at before the book is read.)
        Assert.Null(Workbook.Unreadable("count(失敗), logs show time, 元 where message has \"done\""));
        Assert.NotNull(Workbook.Unreadable("count(失敗), logs show time where message has"));
        Assert.Contains("無い", Workbook.UnknownNames(Read, "count(失敗), logs show time where 無い = 1")!);
        Assert.Null(Workbook.UnknownNames(Read, "logs show time where all(logs show n = count() by 元, n > 2) and 元 = \"Install_1.log\""));
    }

    [Fact]
    public void What_a_question_shows_of_a_group_asks_as_the_row_of_its_keys()
    {
        var said = Book().Query("失敗 show 次 = first(logs where message starts \"done\" same 元 after max(time)).time, 率 = count() / count(logs where 元 = this.元) by 元");
        Assert.Matches(@"Install_1\.log\s+2026-12-01 10:05:02\s+0\.8", said);
        Assert.Matches(@"Update_1\.log\s+2026-12-01 10:05:01\s+0\.8", said);
    }

    // A column calculated in a table that reads a file and orders or chooses its rows failed on every row, and nothing said
    // so: "checks: 0 of 0 hold", and no error.
    [Theory]
    [InlineData("  sort a\n", "2 rows, first")]
    [InlineData("  where a > 1\n", "row '")]
    [InlineData("  top 1\n", "row '")]
    [InlineData("", "2 rows, first")]
    public void What_fails_in_a_table_that_orders_or_chooses_its_rows_is_said(string choose, string rows)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "x.csv"), "a,d\n1,2026-01-01\n2,x\n");
        var wb = new Workbook($"table t from \"x.csv\"\n  col b = a + 無い\n{choose}\npivot p from t\n  rows k = 他 > 5\n  col n = count()\n", dir);
        Assert.Equal(["t.b", "t.p_k"], wb.Diagnostics.Where(d => d.Severity == Severity.Error && d.Message.Contains(rows)).Select(d => $"{d.Table}.{d.Column}").Order(StringComparer.Ordinal));
        // (A cell of the file that is no date: only where the table has its row.)
        var typed = new Workbook($"table t from \"x.csv\"\n  col d : date\n{choose}", dir);
        Assert.Equal(choose.Contains("top") ? 0 : 1, typed.Diagnostics.Count(d => d.Severity == Severity.Error));
        foreach (var (table, row, column, _) in typed.DataErrors) Assert.Equal(2, typed.Locate(table, row, column).Line);
        Assert.Equal(choose.Contains("top") ? 0 : 1, typed.DataErrors.Count);
    }

    // Six rows a second apart every hour, and once six hours of nothing.
    static Workbook Bursts(string more)
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        var at = new DateTime(2026, 12, 1);
        for (int i = 0; i < 20; i++)
        {
            for (int s = 0; s < 6; s++) sb.Append(at.AddSeconds(s).ToString("yyyy-MM-dd HH:mm:ss")).Append(" Web: ").Append(i).Append('\n');
            at = at.AddHours(i == 9 ? 6 : 1);
        }
        File.WriteAllText(Path.Combine(dir, "a.log"), sb.ToString());
        return new("table logs from \"a.log\"\n  format \"{time:datetime} {writer}: {message}\"\n\npair silences from logs\n  by writer\n  gap 前 to 後 over 10min\n  col 長さ = 後 - 前\n\n" + more, dir);
    }

    [Fact]
    public void A_silence_that_is_its_writers_rhythm_is_said()
    {
        const string Note = "a silence as long as Web is silent as a rule";
        var wb = Bursts("mark 直前 = last(silences)\nmark outage = largest(silences, 長さ)\n\npage findings\n  {{ last(silences).長さ }} 黙っていた。いちばん長いのは {{ largest(silences, 長さ).長さ }}。\n");
        var lines = TextReport.Render(wb).Split('\n');
        Assert.Contains(Note, lines.Single(l => l.StartsWith("mark 直前 ", StringComparison.Ordinal)));
        Assert.DoesNotContain(Note, lines.Single(l => l.StartsWith("mark outage ", StringComparison.Ordinal)));
        Assert.Single(lines, l => l.StartsWith("  (`last(silences)` is " + Note, StringComparison.Ordinal));
        Assert.Contains(Note, wb.Query("last(silences).長さ"));
        Assert.DoesNotContain(Note, wb.Query("largest(silences, 長さ).長さ"));
        Assert.DoesNotContain(Note, wb.Query("max(silences.長さ)"));
        // (What it says to write is read, and holds what is no rhythm.)
        var kept = Bursts("");
        Assert.Contains("`col typical = median(後 - 前 same writer)`", kept.Query("last(silences)"));
        Assert.EndsWith("=> 1", new Workbook(kept.Text.Replace("  col 長さ = 後 - 前\n", "  col typical = median(後 - 前 same writer)\n"), kept.BaseDir).Query("count(silences where 後 - 前 > typical * 2)"));
    }

    [Fact]
    public void Of_a_formula_of_a_row_stands_after_by()
        => Assert.Contains("=> \"Install_1.log\"\n", Book().Query("first(logs where message starts \"done\" after last(失敗) same 元).元"));
}
