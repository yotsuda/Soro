using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 56th trial (DESIGN.md §11.288): whether a cell holds nothing is asked with `is` (`A is empty`, `A is not
/// empty`), a page is among the first tabs wherever it is written, a name nothing is called by is told the name that
/// was meant, and runs a question gave no name are `run`.
/// </summary>
public class FiftySixthTimeTests
{
    static Workbook Calc(string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"),
            "2026-12-01 10:00:00 [Job] start 1\n2026-12-01 10:00:10 [Job] end 1\n2026-12-01 10:01:00 [Job] start 2\n"
            + "2026-12-01 16:00:00 [Job] start 3\n2026-12-01 16:00:10 [Job] end 3\n", new UTF8Encoding(false));
        return new Workbook("table app from app.log\n  format \"{時刻:datetime} [{発信}] {動作} {番号}\"\n"
            + "pair ジョブ from app\n  by 番号\n  time 時刻\n  start 開始 = 動作 = \"start\"\n  end 終了 = 動作 = \"end\"\n" + book, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n");

    // `col 未完 = 終了 = empty` read as one thing given to two names. Whether a cell holds nothing is asked with a word
    // of its own, and `=` beside `empty` is told so; `empty` is still the value of no cell.
    [Fact]
    public void Whether_a_cell_holds_nothing_is_asked_with_is()
    {
        var wb = Calc("  col 未完 = 終了 is empty\n  col 済み = 終了 is not empty\n  col 所要 = if(終了 is empty, empty, 終了 - 開始)\n"
            + "check count(ジョブ where 未完) = 1\ncheck count(ジョブ where 済み) = 2\ncheck count(ジョブ where 終了 is empty or 番号 = 1) = 2\n"
            + "check count(ジョブ where not 終了 is empty) = 2\ncheck count(ジョブ where 所要 is empty) = 1\n");
        Assert.Empty(wb.Diagnostics);
        Assert.All(wb.Checks, c => Assert.True(c.Passed));
        Assert.StartsWith("ジョブ: 1 of 3 rows", Asked(wb, "ジョブ where 終了 is empty"));
        // `=` and `!=` beside `empty`, on either side, are told how it is asked.
        Assert.Contains("whether a cell holds nothing is asked with `is`: 終了 is empty", Asked(wb, "count(ジョブ where 終了 = empty)"));
        Assert.Contains("whether a cell holds nothing is asked with `is`: first(ジョブ).終了 is not empty", Asked(wb, "count(ジョブ where first(ジョブ).終了 != empty)"));
        Assert.Contains("asked with `is`: 終了 is empty", Asked(wb, "count(ジョブ where empty = 終了)"));
        Assert.Contains("asked with `is`", Assert.Single(Calc("  col 未完 = 終了 = empty\n").Diagnostics, d => d.Severity == Severity.Error).Message);
        // `is` is of `empty` alone: what a thing equals is `=`.
        Assert.Contains("`is` asks whether a cell holds nothing", Asked(wb, "count(ジョブ where 番号 is 1)"));
        Assert.Contains("`is` asks whether a cell holds nothing", Asked(wb, "count(ジョブ where 番号 is not 1)"));
        Assert.Contains("write `A is empty`", Asked(wb, "count(ジョブ where 終了 is null)"));
        Assert.Contains("write `A is not empty`", Asked(wb, "count(ジョブ where 終了 is not null)"));
    }

    // `{{ check Studio与起動 }}` of `check Studioと起動 "…" …`: every value and table of the book was listed, and no check.
    [Fact]
    public void A_name_nothing_is_called_by_is_told_the_name_that_was_meant()
    {
        var wb = Calc("value 窓の長さ = 1min\ncheck 終わる \"始まったものは終わる\" count(ジョブ where 終了 is empty) = 1\n"
            + "page 所見\n  ```md\n  {{ check 終わろ }} {{ 窓の長き }} {{ count(ジョブ where 終丁 is empty) }} {{ first(ジョブ).開姶 }} {{ count(ジョフ) }}\n  ```\n");
        CsvExport.Page(wb, wb.Decl.Pages[0]);
        string said = string.Join("\n", wb.QuoteFindings().Select(d => d.Message));
        Assert.Contains("the book has no check named '終わろ': did you mean '終わる'?", said);
        Assert.Contains("unknown name '窓の長き': did you mean '窓の長さ'?", said);
        Assert.Contains("unknown name '終丁': did you mean '終了'?", said);
        Assert.Contains("has no column '開姶': did you mean '開始'?", said);
        Assert.Contains("unknown name 'ジョフ': did you mean 'ジョブ'?", said);
        // Upper and lower case are one letter; a name far from every other is told none.
        Assert.Contains("unknown name 'APP': did you mean 'app'?", Asked(wb, "count(APP)"));
        Assert.DoesNotContain("did you mean", Asked(wb, "count(まったく別の名前)"));
        Assert.Equal(": did you mean 'level'?", Workbook.Meant("levle", ["level", "message", "at"]));
        Assert.Equal(": did you mean 'ab' or 'ac'?", Workbook.Meant("aa", ["ab", "ac", "xyz"]));
        Assert.Equal("", Workbook.Meant("a", ["b", "c"]));
        Assert.Equal("", Workbook.Meant("level", ["level"]));
    }

    // A page written after four marks of rows (`mark NAME = TABLE where …`, no tabs of their own) was told to be moved
    // before "4 tables". A page is among the first tabs wherever it stands: there is nothing to tell.
    [Fact]
    public void A_page_is_told_nothing_of_where_it_is_written()
    {
        var wb = Calc("mark 未完 = ジョブ where 終了 is empty\npage 所見\n  ```md\n  {{ count(未完) }}\n  ```\n");
        Assert.Null(wb.PageAdvice());
        Assert.Contains("No page yet", Calc("")!.PageAdvice());
    }

    // The runs a question gave no name headed its answer `runs_時刻_gap_usual`, and the key a pivot's `rows` gave no
    // name was among its columns not shown, `_2`.
    [Fact]
    public void Runs_without_a_name_are_no_column_to_read()
    {
        var wb = Calc("pivot 稼働 from app\n  rows 発信, runs(時刻 gap 1h)\n  col 開始 = min(時刻)\n  col 件数 = count()\n");
        Assert.Empty(wb.Diagnostics);
        string said = Asked(wb, "app show 件数 = count() by 発信, runs(時刻 gap 1h)");
        Assert.Contains("run", said);
        Assert.DoesNotContain("runs_", said);
        Assert.Contains("pivot app_by_発信_run from app", said);
        Assert.Contains("rows 発信, runs(時刻 gap 1h)", said);
        Assert.DoesNotContain("_2", TextReport.Render(wb));
        Assert.DoesNotContain("_2", GridEditor.Hidden(wb.FindTable("稼働")!));
    }

    // `first(… sort 開始 desc)` was told `largest`, and what was written in the end was `last(… before …)`: of a table in
    // that order as it stands, the natural way.
    [Fact]
    public void A_first_turned_around_is_told_the_last_of_a_table_in_its_order()
    {
        var wb = Calc("");
        string said = Asked(wb, "first(ジョブ where 終了 is empty sort 開始 desc).開始");
        Assert.Contains("largest(TABLE where …, 開始)", said);
        Assert.Contains("the latest row is last(TABLE where …)", said);
    }
}
