using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// The 60th trial (DESIGN.md §11.294): a comparison after a comparison is told how it is written, one of several
/// things asked that cannot be read is told by itself, the rows of a mark show what their table shows, a page that
/// lists the rows of a condition written elsewhere is told (SR283), a chart read as numbers says where it leaves a
/// stretch out, the rows about several moments share out what one of them leaves, and a condition of the rows by the
/// rows beside them is no `having`.
/// </summary>
public class SixtiethTimeTests
{
    static Workbook Calc(string log, string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), log, new UTF8Encoding(false));
        return new Workbook(book, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n");

    // Svc beats every 30 s through two stretches six hours apart; a client fails three times, far apart.
    static string Log()
    {
        var sb = new StringBuilder();
        var at = new DateTime(2026, 12, 1, 10, 0, 0);
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] beat {i} ok\n");
        sb.Append($"{at.AddMinutes(3).AddSeconds(1):yyyy-MM-dd HH:mm:ss} [WARN] [Client] response 429 from the hub\n");
        sb.Append($"{at.AddHours(3):yyyy-MM-dd HH:mm:ss} [WARN] [Client] response 429 from the hub\n");
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddHours(6).AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] beat {i} ok\n");
        sb.Append($"{at.AddHours(6).AddMinutes(5).AddSeconds(1):yyyy-MM-dd HH:mm:ss} [WARN] [Client] response 429 from the hub\n");
        return sb.ToString();
    }

    const string App = "table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ:level}] [{発信}] {内容}\"\n  subset 心拍 where 内容 has \"beat\"\n  subset 過多か where 内容 has \"response 429\"\n  sort 時刻\n";

    // `内容 has "timeout" = false` was "unexpected '='": the place, and no way on. What was meant is said as Soro
    // writes it, in the words that were written.
    [Fact]
    public void A_comparison_after_a_comparison_is_told_how_it_is_written()
    {
        static string Why(string formula) => Assert.Throws<SyntaxException>(() => ExprParser.Parse(formula)).Message;
        Assert.Contains("that a condition does not hold is said with `not`: write `内容 not has \"Connect timed out\"`", Why("元 = \"robot\" and 内容 has \"Connect timed out\" = false"));
        Assert.Contains("write `内容 not has any (\"a\", \"b\")`", Why("内容 has any (\"a\", \"b\") != true"));
        Assert.Contains("write `内容 has \"a\"`", Why("内容 not has \"a\" = false"));
        Assert.Contains("write `終了 is not empty`", Why("終了 is empty = false"));
        Assert.Contains("write `重さ not in (\"Info\", \"Debug\")`", Why("重さ in (\"Info\", \"Debug\") = false"));
        Assert.Contains("write `not (件数 > 3)`", Why("件数 > 3 = false"));
        Assert.Contains("a condition is true or false as it stands: write `重さ = \"Error\"` alone, with no `= true` after it", Why("重さ = \"Error\" = true"));
        Assert.Contains("one comparison at a time (`0s < 所要` is true or false already): a value between two is `A > 1 and A < 5`", Why("0s < 所要 < 10s"));
        // What reads as it did: a comparison in brackets held against another, `not` before one, the two written with `and`.
        ExprParser.Parse("(内容 has \"a\") = (内容 has \"b\")");
        ExprParser.Parse("not 内容 has \"a\" and 内容 not has \"b\" and 0s < 所要 and 所要 < 10s");
        // Of several things asked, the one that cannot be read, by itself, under itself: the others are answered. (It was
        // refused whole, for the first of them: three badly written among nine were three calls more. DESIGN.md §11.467.)
        // None of them read: refused before the files are read.
        var wb = Calc(Log(), App);
        const string notSo = "count(app where 内容 has \"beat\" = false)";
        const string why = "that a condition does not hold is said with `not`: write `内容 not has \"beat\"`";
        Assert.Null(Workbook.Unreadable($"count(app), {notSo}"));
        var two = Asked(wb, $"count(app), {notSo}, count(app where 内容 = 内容)");
        Assert.StartsWith("(2 of the 3 asked are not answered, as said under each; the rest are.)\n\ncount(app)\n  => 83", two);
        Assert.Contains($"\n\n{notSo}\n  not answered: cannot read '{notSo}': {why}\n\n", two);
        Assert.Contains("count(app where 内容 = 内容)\n  not answered: cannot read 'count(app where 内容 = 内容)': `内容 = 内容` holds a thing against itself", two);
        Assert.Contains(why, Workbook.Unreadable($"{notSo}, count(app where 内容 = 内容)"));
        Assert.Null(Workbook.Unreadable($"{notSo}, app show 内容"));
        Assert.Contains($"{notSo}\n  not answered: cannot read", Asked(wb, $"{notSo}, app show 内容"));
        Assert.Contains("=> 3", Asked(wb, "count(app), count(app where 内容 not has \"beat\")"));
    }

    // The rows of a mark have no line to say `hide` on: they show what their table shows, as a table made from it
    // does. And a page that lists the rows of a condition a mark is found by is told the mark's name.
    [Fact]
    public void The_rows_of_a_mark_show_what_their_table_shows_and_a_page_that_lists_them_again_is_told()
    {
        const string page = "page 所見\n  {{ app show 時刻, 内容 where 内容 has \"response 429\" and 重さ = \"Warn\" }}\n";
        var wb = Calc(Log(), page + App + "  subset 過多 where 内容 has \"response 429\" and 重さ = \"Warn\"\ntable 遅い from app\n  where 過多か\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        string listed = wb.Embed("{{ 過多 }}");
        Assert.Contains("| 時刻 | 重さ | 発信 | 内容 |", listed);
        Assert.DoesNotContain("心拍", listed);
        Assert.DoesNotContain("心拍", wb.Embed("{{ 遅い }}"));
        // (A hidden column is read by its name all the same, and shown where it is asked for.)
        Assert.Contains("| 時刻 | 過多か |", wb.Embed("{{ 過多 show 時刻, 過多か }}"));
        Assert.Equal("3", wb.Embed("{{ count(過多 where 過多か) }}").Trim());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR283" && d.Message.Contains("has a column that is"));
        // (And 過多 says what 過多か says and more: by that name there. DESIGN.md §11.396.)
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR283" && d.Message.Contains("is written out as a part of a condition (line 8), and '過多か' (line 6)"));
        // (A subset since §11.349: its column is the condition, and its rows are said by its name.)
        Assert.Contains("`app where 内容 has \"response 429\" and 重さ = \"Warn\"` is written out (line 2), and 'app' has a column that is that very condition, '過多' (line 8)", said.Message);
        Assert.Contains("or the rows themselves, `count(過多)`, `first(過多)`, in a page `{{ 過多 show A, B }}`", said.Message);
        // Listed by the mark's name: nothing to tell.
        var named = Calc(Log(), "page 所見\n  {{ 過多 show 時刻, 内容 }}\n" + App + "  subset 過多 where 内容 has \"response 429\" and 重さ = \"Warn\"\n");
        Assert.DoesNotContain(named.Diagnostics, d => d.Code == "SR283" && d.Message.Contains("has a column that is"));
    }

    // Twenty of thirty-two days were listed, the largest, and the day after one was thirteen days later: that the days
    // between were nothing stood in a note under the table. Along days, what is left out is a line where it stands.
    [Fact]
    public void A_chart_along_days_read_as_numbers_says_where_it_leaves_days_out()
    {
        var sb = new StringBuilder();
        var day = new DateTime(2026, 11, 1, 9, 0, 0);
        // (Thirty-five days: the first two of one row, then fifteen of nothing, then eighteen of 2 to 19 rows.)
        for (int d = 0; d < 35; d++)
            for (int n = d < 2 ? 1 : d < 17 ? 0 : d - 15; n > 0; n--) sb.Append($"{day.AddDays(d).AddMinutes(n):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] beat {n} ok\n");
        var wb = Calc(sb.ToString(), App + "pivot 日別 from app\n  rows 日 = 時刻.date every day\n  col 件数 = count()\nchart 日別の件数 from 日別\n  kind bar\n  y 件数\n");
        var c = Assert.Single(wb.Charts);
        Assert.True(c.Run);
        Assert.Equal(35, c.Categories.Count);
        // The twenty days of something and one line for the fifteen of nothing: no day of nothing is a "largest".
        var (lines, said) = Workbook.ChartLines(c, 21, n => n.ToString("0"));
        Assert.Equal(21, lines.Count);
        Assert.Equal(["2026-11-03 … 2026-11-17 (15)", "0"], lines[2]);
        Assert.Equal(["2026-12-05", "19"], lines[^1]);
        Assert.Equal("20 of 35 日 (2026-11-01 to 2026-12-05), the largest; where `…` stands, so many are left out, all of them 0", said);
        // One line fewer to give them in: a day of one row goes into the stretch, which says the most a day of it has.
        Assert.Contains("| 2026-11-01 | 1 |\n| 2026-11-02 … 2026-11-17 (16) | ≤ 1 |\n| 2026-11-18 | 2 |", wb.Embed("{{ 日別の件数 }}").Replace("\r\n", "\n"));
        // Of few enough, all of them and no such line; along names, the largest alone, as before.
        Assert.Null(Workbook.ChartLines(c, 35, n => n.ToString("0")).Said);
        var byName = Calc(Log(), App + "pivot 発信別 from app\n  rows 内容\n  col 件数 = count()\nchart 内容別 from 発信別\n  kind bar\n  y 件数\n");
        var names = Assert.Single(byName.Charts);
        Assert.False(names.Run);
        Assert.DoesNotContain(Workbook.ChartLines(names, 20, n => n.ToString("0")).Lines, l => l[0].Contains('…'));
    }

    // Of three moments and `rows` 30, one had one row, and the others were cut at ten each: what one leaves goes to
    // the others.
    [Fact]
    public void The_rows_about_several_moments_share_out_what_a_moment_of_few_rows_leaves()
    {
        var wb = Calc(Log(), App);
        string told = Asked(wb, "app show 時刻, 内容 around 2026-12-01 10:10:00, 2026-12-01 13:00:00 before 10min after 10min");
        Assert.Contains("― 2026-12-01 13:00:00: 1 rows", told);
        // (41 rows about the first, 1 about the second, `rows` 50: all 42 are given, and nothing is said of a cut.)
        Assert.DoesNotContain("more rows", told);
        Assert.DoesNotContain("cut short", told);
        string few = wb.Query("app show 時刻, 内容 around 2026-12-01 10:10:00, 2026-12-01 13:00:00 before 10min after 10min", 20).Replace("\r\n", "\n");
        Assert.Contains("(`rows` is shared among the moments, what one of few rows leaves going to the others: 1 of them cut short", few);
    }

    // "The kinds of line each came up at": a condition of the rows by the rows beside them, after `by`, was taken for
    // a condition of the groups (SQL's HAVING), for the adding up `gap usual` is made of.
    [Fact]
    public void A_condition_of_the_rows_by_the_rows_beside_them_is_no_having()
    {
        var wb = Calc(Log(), App);
        string told = Asked(wb, "app show count() by 発信, 型 = shape(内容) where runStart(時刻 gap usual by 発信)");
        Assert.Contains("Svc", told);
        Assert.DoesNotContain("having", told.Split('\n')[1]);
        Assert.Contains("2", told);
        Assert.DoesNotContain("cannot", Asked(wb, "app show count() by 発信 where changed(重さ)"));
        // What adds up the rows of a group is still told to be `having`.
        Assert.Contains("is of the groups, and a `where` is of the rows", Asked(wb, "app show count() by 発信 where count() > 1"));
    }
}
