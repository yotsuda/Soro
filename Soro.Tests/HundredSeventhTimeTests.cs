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
    [InlineData("only(失敗 by 名 = match(message, \"'(.+)'\"), count())", "4")]
    [InlineData("only(失敗 by 元, count())", "4")]
    [InlineData("max(logs by 元, count())", "5")]
    [InlineData("sum(logs where message has \"done\" by 元, count())", "2")]
    [InlineData("count(失敗 by 元)", "2")]
    [InlineData("count(logs by time = time.minute having count() > 1)", "5")]
    [InlineData("all(logs by 元, count() = 5)", "true")]
    [InlineData("any(logs by 元 having count() > 5)", "false")]
    [InlineData("largest(logs by 元, max(time)).元", "\"Install_1.log\"")]
    [InlineData("max(失敗 by 元, first(logs where message starts \"done\" same 元 after max(time)).time)", "2026-12-01 10:05:02")]
    [InlineData("max(失敗 by 元, count()) + only(logs by 元, count())", "9")]
    [InlineData("sum(logs by 元 having count(where message has \"done\") > 0, count())", "10")]
    // (A key that is a formula, and a condition that says its name: the condition is read by the name the key goes by
    // among the rows, which was made of the question's words, and the book could not be opened. Random edits, number 1582.)
    [InlineData("sum(logs where 分 >= 1 by 分 = time.minute, count())", "8")]
    public void An_aggregate_goes_over_the_groups_of_a_table(string formula, string comes)
    {
        Assert.EndsWith("=> " + comes, Book().Query(formula));
        // (In the book too, as a value; and no table more, in it or in what it says of its tables.)
        var wb = Book($"value v = {formula}\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.EndsWith("=> " + comes, wb.Query("v"));
        Assert.Equal(["logs", "失敗"], wb.Tables.Select(t => t.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("count()", wb.Query("無い where 元 = \"a\""));
    }

    [Theory]
    [InlineData("page findings\n  それぞれ {{ only(失敗 by 元, count()) }} 回。\n")]
    [InlineData("page findings\n  {{ check all(失敗 by 元, count() = 4) }}\n")]
    [InlineData("check 同じ all(失敗 by 元, count() = 4)\n")]
    [InlineData("table 一つ\n  col a : int\n  col b = a + only(失敗 by 元, count())\n  - 1\n")]
    [InlineData("pivot 数 from logs\n  rows writer\n  col 率 = count() / max(失敗 by 元, count())\n")]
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
        var wb = Book("value v = only(logs by 種 = left(message, 1), count())\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("SR307", said.Code);
        Assert.Equal(7, said.Line);
    }

    [Theory]
    [InlineData("max(logs by 元)", "over the groups of a table, the table first and what is asked of each group after the keys, only(logs by 元, count()), max(…)")]
    [InlineData("max(logs where time > this.time by 元, count())", "the same whatever row asks")]
    [InlineData("max(logs by 無い, count())", "SR205")]
    [InlineData("max(無い by 元, count())", "SR201")]
    [InlineData("max(logs by 頭 = left(無い, 2), count())", "SR201")]
    [InlineData("any(logs by 元, count() > 5)", "any(logs by 元 having count() > 5)")]
    [InlineData("count(logs by 元, count() = 5)", "count(logs by 元 having count() = 5)")]
    [InlineData("first(logs by 元)", "groups have no order for first(…) to go by: the group with the most rows is largest(logs by 元, count())")]
    [InlineData("only(count(失敗 by 名 = match(message, \"x\")))", "of what each group comes to, only(失敗 by 名 = match(message, \"x\"), count())")]
    [InlineData("only(count(失敗 by 元))", "`count(失敗 by 元)` is how many groups there are, one number, and only(…) of it comes to that number: of what each group comes to, only(失敗 by 元, count())")]
    // (Whether there is a group is whether there is a row: `by` for `same`, answered ✓ of every row. DESIGN.md §11.437.)
    [InlineData("any(失敗 by 元)", "whether there is one is whether there is a row, any(失敗 …): of the rows alike the row that asks, `same`, any(失敗 … same 元); of the groups, the condition that keeps them, any(失敗 by 元 having count() > 1)")]
    [InlineData("none(logs where message has \"done\" by 元, writer)", "none(logs … same 元, writer)")]
    [InlineData("all(logs, any(失敗 by 元))", "any(失敗 … same 元)")]
    public void What_makes_no_groups_is_said_with_what_does(string asked, string said) => Assert.Contains(said, Book().Query(asked));

    // How many groups there are, asked by a row that has the keys itself: its own were meant. Where no row asks, or the
    // row has no such column, the number of groups. DESIGN.md §11.437.
    [Fact]
    public void How_many_groups_is_not_asked_by_a_row_that_has_their_key()
    {
        const string said = "count(失敗 by 元) is how many groups there are, one of each 元 of '失敗', the same whatever row asks, and the row that asks, of 'logs', has a 元 of its own: the rows of '失敗' alike it are `same`, count(失敗 … same 元)";
        var wb = Book("check 四つ all(logs, count(失敗 by 元) = 4)\ntable 名\n  col 名 : text\n  col 群 = count(失敗 by 元)\n  - a\nvalue 群の数 = count(失敗 by 元)\n");
        var wrong = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("SR216", wrong.Code);
        Assert.Contains(said, wrong.Message);
        Assert.Contains(said, wb.Query("logs show 元, count(失敗 by 元)"));
        Assert.Contains(said, wb.Query("all(logs, count(失敗 by 元) = 4)"));
        Assert.EndsWith("=> true", wb.Query("all(logs, count(失敗 same 元) = 4)"));
        // (A row with no 元, a value, a condition of the groups: the groups.)
        Assert.EndsWith("=> 2", wb.Query("群の数"));
        Assert.EndsWith("=> 2", wb.Query("only(名.群)"));
        Assert.EndsWith("=> true", wb.Query("all(logs, count(失敗 by 元 having count() > 3) = 2)"));
    }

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
        // (One of them that cannot be read is told under itself, and the others are answered; refused before the book
        // is read when none of them reads. DESIGN.md §11.467.)
        Assert.Null(Workbook.Unreadable("count(失敗), logs show time where message has"));
        var half = wb.Query("count(失敗), logs show time where message has").ReplaceLineEndings("\n");
        Assert.StartsWith("(1 of the 2 asked is not answered, as said under it; the rest are.)\n\ncount(失敗)\n  => 8\n\nlogs show time where message has\n  not answered: cannot read the condition", half);
        Assert.NotNull(Workbook.Unreadable("count(失敗 where), logs show time where message has"));
        Assert.Contains("無い", Workbook.UnknownNames(Read, "count(失敗), logs show time where 無い = 1")!);
        Assert.Null(Workbook.UnknownNames(Read, "logs show time where all(logs by 元, count() > 2) and 元 = \"Install_1.log\""));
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
