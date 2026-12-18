using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 59th trial (DESIGN.md §11.291): a claim that may say less than its sentence is told where its inner part is
/// a column (SR282), a condition written out again is told wherever in the book the copies stand and by the name of
/// the column that is it (SR283), a mark that stars most of its table (SR285), one row counted as if it were rows,
/// and a page of which no line changed.
/// </summary>
public class FiftyNinthTimeTests
{
    static Workbook Calc(string log, string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), log, new UTF8Encoding(false));
        return new Workbook(book, dir);
    }

    // Svc beats every 30 s from 10:00:00 and again from 16:00:00; Studio comes up 20 s before each (and writes one
    // more line a minute after its second start).
    static string Beats()
    {
        var sb = new StringBuilder();
        var at = new DateTime(2026, 12, 1, 10, 0, 0);
        sb.Append($"{at.AddSeconds(-20):yyyy-MM-dd HH:mm:ss} [INFO] [Studio] [1.0.0] window shown\n");
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.0.0] beat {i} ok\n");
        sb.Append($"{at.AddHours(6).AddSeconds(-20):yyyy-MM-dd HH:mm:ss} [INFO] [Studio] [1.0.0] window shown\n");
        sb.Append($"{at.AddHours(6).AddSeconds(50):yyyy-MM-dd HH:mm:ss} [ERROR] [Studio] [1.0.0] no license\n");
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddHours(6).AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.1.0] beat {i} ok\n");
        return sb.ToString();
    }

    const string App = "table app from app.log\n  format \"{時刻:datetime} [{重さ:level}] [{発信}] [{版}] {内容}\"\n  sort 時刻\n";
    const string Starts = "pivot 起動 from app\n  where 発信 = \"Studio\"\n  rows runs(時刻 gap 10min)\n  col 開始 = min(時刻)\n";

    // The handbook has a long claim written with its inner part a column of the rows it is of. Written so, the weaker
    // claim ("some line of the service within the minute", for "the service came up then") was told nothing, and
    // got its ✓: the finding looked at what the check itself wrote, and that was a name.
    [Fact]
    public void A_claim_whose_inner_part_is_a_column_is_told_as_one_written_out()
    {
        const string weak = "  col 直後 = any(app where 発信 = \"Svc\" after this.開始 within 1min)\n";
        var wb = Calc(Beats(), App + Starts + weak + "check 上がる \"Studio の起動の直後にサービスが上がる\" all(起動, 直後)\n");
        Assert.True(Assert.Single(wb.Checks).Passed);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR282");
        Assert.Contains("`any(app where 発信 = \"Svc\" after this.開始 within 1min)` (the column '直後' of '起動') holds wherever those rows of 'app' were being written at all: they come 30s apart as a rule", said.Message);
        Assert.Equal(Telling.Less, wb.Checks[0].Tells);
        // In a page, of the claim there; and of a check under the table, of each of its rows.
        var page = Calc(Beats(), App + Starts + weak + "page 所見\n  ```md\n  上がる {{ check all(起動, 直後) }}。\n  ```\n");
        Assert.Contains("上がる ✓?。", page.Embed("上がる {{ check all(起動, 直後) }}。"));
        Assert.Single(Calc(Beats(), App + Starts + weak + "  check 直後\n").Diagnostics, d => d.Code == "SR282");
        // A column of a column of it.
        var deeper = Calc(Beats(), App + Starts + weak + "  col 良い = 直後 and 開始 > 2026-01-01\ncheck all(起動, 良い)\n");
        Assert.Contains("(the column '良い' of '起動')", Assert.Single(deeper.Diagnostics, d => d.Code == "SR282").Message);
        // With the start said in the column, the rows looked among are far apart: nothing to tell.
        var strong = Calc(Beats(), App + Starts + "  col 直後 = any(app where 発信 = \"Svc\" and runStart(時刻 gap usual by 発信) after this.開始 within 1min)\ncheck all(起動, 直後)\n");
        Assert.True(Assert.Single(strong.Checks).Passed);
        Assert.Equal(Telling.All, strong.Checks[0].Tells);
        Assert.DoesNotContain(strong.Diagnostics, d => d.Code == "SR282");
    }

    // A mark and a column of a pivot held one condition; a pivot's column wrote out what the table had a column for;
    // a page wrote out what a mark was found by. Each copy stands far from the other, and one changed alone is other
    // rows: told wherever they stand, and by the name there is.
    [Fact]
    public void A_condition_written_out_again_anywhere_in_the_book_is_told()
    {
        const string daily = "pivot 日別 from app\n  rows 日 = 時刻.date\n  col 無免許 = count(where 内容 has \"no license\")\n";
        // A mark of the rows and a column of a pivot of the table.
        var wb = Calc(Beats(), App + daily + "mark 無免許行 = app where 内容 has \"no license\"\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR283");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("`app where 内容 has \"no license\"` is written out 2 times (lines 6, 7): a copy changed alone asks for other rows. '無免許行' (line 7) is those rows", said.Message);
        Assert.Contains("`col NAME = 内容 has \"no license\"` and `hide NAME` on the line under it (not shown, still read), and say `app where NAME`; in a pivot of 'app', `where NAME` under it, `count(where NAME)`", said.Message);
        // The table has a column that is the condition: its name is said, of one copy too.
        var named = Calc(Beats(), App + "  col 免許なし = 内容 has \"no license\"\n" + daily);
        said = Assert.Single(named.Diagnostics, d => d.Code == "SR283");
        Assert.Contains("is written out (line 7), and 'app' has a column that is that very condition, '免許なし' (line 4): say it by that name, `app where 免許なし`; in a pivot of 'app', `count(where 免許なし)`", said.Message);
        Assert.DoesNotContain(Calc(Beats(), App + "  col 免許なし = 内容 has \"no license\"\npivot 日別 from app\n  rows 日 = 時刻.date\n  col 無免許 = count(where 免許なし)\n").Diagnostics, d => d.Code == "SR283");
        // What finds a mark's row, and a page: `this` inside an aggregate of the condition is the row looked at.
        const string found = "内容 has \"license\" and count(app where 発信 = \"Svc\" at this.時刻) = 0";
        var page = Calc(Beats(), App + $"mark 最初 = first(app where {found})\npage 所見\n  ```md\n  {{{{ count(app where {found}) }}}} 回。\n  ```\n");
        Assert.Contains("is written out 2 times (lines 4, 7)", Assert.Single(page.Diagnostics, d => d.Code == "SR283").Message);
        // Not of the columns of one pivot over the same rows, which are read and changed together; nor of a
        // condition that reads the row that asks, other rows for each.
        Assert.DoesNotContain(Calc(Beats(), App + "pivot 日別 from app\n  rows 日 = 時刻.date\n  col 数 = count(where 発信 = \"Svc\")\n  col 最後 = max(時刻 where 発信 = \"Svc\")\n").Diagnostics, d => d.Code == "SR283");
        Assert.DoesNotContain(Calc(Beats(), App + Starts + "  col 後 = count(app where 時刻 > this.開始)\n  col 後の最初 = min(app.時刻 where 時刻 > this.開始)\ncheck count(app where 時刻 > first(起動).開始) > 0\n").Diagnostics, d => d.Code == "SR283");
        // Nor of a pivot that keeps some of its source's rows: its `count(where C)` is of those.
        Assert.DoesNotContain(Calc(Beats(), App + "pivot 日別 from app\n  where 発信 = \"Studio\"\n  rows 日 = 時刻.date\n  col 無免許 = count(where 内容 has \"no license\")\nmark 無免許行 = app where 内容 has \"no license\"\n").Diagnostics, d => d.Code == "SR283");
    }

    // A mark was written for the name alone, to say `count(接続失敗行)`, and starred four rows in five of its table.
    [Fact]
    public void A_mark_that_stars_most_of_its_table_is_told()
    {
        var wb = Calc(Beats(), App + "  col 心拍 = 内容 starts \"beat\"\nmark 心拍行 = app where 心拍\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR285");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("the mark '心拍行' stars 80 of the 83 rows of 'app'", said.Message);
        Assert.Contains("'心拍' is one, and `count(app where 心拍)`, `first(app where 心拍)` say these rows with no mark", said.Message);
        // Of a condition written out, the column to write.
        Assert.Contains("`col NAME = 発信 = \"Svc\"` under 'app'", Assert.Single(Calc(Beats(), App + "mark 心拍行 = app where 発信 = \"Svc\"\n").Diagnostics, d => d.Code == "SR285").Message);
        // A few rows to look at: what a mark is for.
        Assert.DoesNotContain(Calc(Beats(), App + "mark 起動行 = app where 発信 = \"Studio\"\n").Diagnostics, d => d.Code == "SR285");
    }

    // `count(MARK)` of a mark that is one row was "unknown name", with a table of a name near it offered and the
    // name itself in the list of values that followed.
    [Fact]
    public void One_row_counted_is_said_as_what_it_is()
    {
        var wb = Calc(Beats(), App + "mark 無免許の行 = first(app where 内容 has \"no license\")\nmark 無免許行 = app where 内容 has \"no license\"\n");
        string answer = (Workbook.Unreadable("count(無免許の行)") ?? wb.Query("count(無免許の行)")).Replace("\r\n", "\n");
        Assert.Contains("SR212: '無免許の行' is one row of 'app', and 'count' is of the rows of a table", answer);
        Assert.Contains("`mark NAME = app where CONDITION`, then count(NAME)", answer);
        Assert.Contains("=> 1", wb.Query("count(無免許行)"));
    }

    // A sample went on writing `end.level` after the end of a pair came to be said by its name (`ended.level`), and
    // nothing looked. No sample that is given out has a mistake of any kind: a line or a formula that cannot be read
    // (what a way of writing taken away leaves behind), a name its book does not have, a cell that failed. The one
    // mistake a sample is there to show is a check that does not hold (SR401: the runs too few in `bench`, the two
    // lists that do not agree in `reconcile`), and whether each of those holds is the samples' own tests' to say.
    [Theory]
    [MemberData(nameof(Equivalence.Shipped), MemberType = typeof(Equivalence))]
    public void No_sample_has_a_mistake_but_a_check_it_shows_not_to_hold(string path)
    {
        var wb = Workbook.Load(path);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error && d.Code != "SR401").Select(d => $"{d.Code} line {d.Line}: {d.Message}"));
    }

    // (That the look sees it: the sample as it was, `end.level` where the end is named `ended`, and a line of a way
    // of writing that is no more.)
    [Fact]
    public void A_sample_written_the_old_way_is_seen()
    {
        string path = Equivalence.Shipped().Select(s => (string)s[0]).Single(p => p.Replace('\\', '/').EndsWith("samples/support/reading.soro"));
        string text = File.ReadAllText(path);
        Assert.Contains("ended.level", text);
        var named = new Workbook(text.Replace("ended.level", "end.level"), Path.GetDirectoryName(path)!);
        Assert.Contains(named.Diagnostics, d => d.Severity == Severity.Error && d.Code != "SR401");
        var line = new Workbook(text + "\nscenario 旧\n  x = 1\n", Path.GetDirectoryName(path)!);
        Assert.Contains(line.Diagnostics, d => d.Severity == Severity.Error && d.Code is "SR110" or "SR111");
    }

    // An edit changed a column of a pivot a page quotes, and no line of the page: "lines were taken out" was said of
    // the page, of which none was.
    [Fact]
    public void A_page_of_which_no_line_changed_is_not_said_to_have_lost_lines()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Beats(), new UTF8Encoding(false));
        string path = Path.Combine(dir, "book.soro");
        Assert.True(BookWriter.Propose(path, "page 所見\n  ```md\n  起動: {{ 起動 }}\n\n  終わり。\n  ```\n" + App + Starts, null).Written);
        var (written, message) = BookWriter.Propose(path, null, [new TextEdit("  col 開始 = min(時刻)", "  col 開始 = min(時刻)\n  col 終了 = max(時刻)")], brief: true);
        Assert.True(written, message);
        Assert.DoesNotContain("lines were taken out", message);
        Assert.DoesNotContain("page 所見", message);
        // One a line was taken from is said so; one given a line, with the line.
        (written, message) = BookWriter.Propose(path, null, [new TextEdit("\n  終わり。", "")], brief: true);
        Assert.True(written, message);
        Assert.Contains("page 所見: lines were taken out", message);
        (written, message) = BookWriter.Propose(path, null, [new TextEdit("  起動: {{ 起動 }}", "  起動: {{ 起動 }}\n\n  新しい行。")], brief: true);
        Assert.True(written, message);
        Assert.Contains("page 所見: the lines that are new", message);
        Assert.Contains("新しい行。", message);
    }
}
