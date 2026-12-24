namespace Soro.Tests;

/// <summary>
/// The 78th reading (DESIGN.md §11.329), by the development session itself, of the same log and database as r73 to r77:
/// `at` shown before a clause of time is the column of places; a question whose parts are out of order says the order;
/// a window where no row asks says what is meant. (The zone of the margin and the times counted from 1970, found the
/// same day: EditsOfEachKindTests; `8007007e` as `<hex>`: GrammarReviewTests.)
/// </summary>
public class SeventyEighthTimeTests
{
    const string Log = """
        [10:00:00.000 2026/12/01]INFO: [svc]: nvtopps initialize
        [10:00:00.100 2026/12/01]ERROR: [jpac]: NvAPI_InitializeEx
        [10:05:00.000 2026/12/01]INFO: [svc]: nvtopps uninitialize
        [11:00:00.000 2026/12/01]INFO: [svc]: nvtopps initialize
        [11:00:00.100 2026/12/01]ERROR: [jpac]: NvAPI_InitializeEx
        [12:00:00.000 2026/12/02]INFO: [svc]: nvtopps initialize

        """;

    const string Book = """
        table ログ from "nvtopps.log"
          format "[{時刻:datetime HH:mm:ss.fff yyyy/MM/dd}]{重さ:level} [{発信}]: {内容}"

        pair 稼働 from ログ
          start 開始 = 内容 starts "nvtopps initialize"
          end 終了 = 内容 starts "nvtopps uninitialize"

        """;

    static Workbook Made()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "nvtopps.log"), Log.Replace("\r\n", "\n"));
        return new Workbook(Book, dir);
    }

    // `ログ show at, 時刻 during A to B` was answered; `ログ show 時刻, 内容, at during A to B` was refused as "unexpected
    // 'nvtopps.log:1'": the `during` after `at` was read as a name.
    [Fact]
    public void At_shown_before_a_clause_of_time_is_the_column_of_places()
    {
        var wb = Made();
        foreach (var (asked, row) in new[] { ("ログ show 時刻, 内容, at during \"nvtopps.log:2\" to \"nvtopps.log:4\"", "nvtopps.log:4"),
                     ("ログ show at during \"nvtopps.log:2\" to \"nvtopps.log:4\"", "nvtopps.log:4"), ("ログ show 内容, at after \"nvtopps.log:4\"", "nvtopps.log:5") })
        {
            string answer = wb.Query(asked);
            Assert.DoesNotContain("unexpected", answer);
            Assert.Contains(row, answer);
            Assert.DoesNotContain("nvtopps.log:1 ", answer);
        }
        Assert.Contains("3 of 6 rows", wb.Query("ログ show 時刻, 内容, at during \"nvtopps.log:2\" to \"nvtopps.log:4\""));
    }

    // `… where 重さ >= "Warn" top 1 by 発信` said "unexpected 'top'" alone.
    [Fact]
    public void A_question_out_of_order_says_the_order()
    {
        string answer = Made().Query("ログ show n = count() where 重さ >= \"Warn\" top 1 by 発信");
        Assert.Contains("unexpected 'top'", answer);
        Assert.Contains("where … by … having … sort … top N", answer);
        // A condition wrong otherwise is not told the order.
        Assert.DoesNotContain("top N", Made().Query("ログ where 重さ >= >= 1"));
    }

    // A table of a database of 54 columns, its `show` written: every answer named the 48 left out.
    [Fact]
    public void The_columns_a_tables_own_show_leaves_out_are_named_a_few()
    {
        var dir = TestDirs.New();
        // (Names of no number at their end: a family of `c1` … `c30` is folded to one name.)
        var names = Enumerable.Range(0, 30).Select(i => $"{(char)('a' + i % 26)}{(char)('a' + i / 26)}x").ToList();
        File.WriteAllText(Path.Combine(dir, "wide.csv"), string.Join(",", names) + "\n" + string.Join(",", names.Select((_, i) => i)) + "\n");
        string report(string book) => TextReport.Render(new Workbook(book, dir), 3);
        string chosen = report("table w from \"wide.csv\"\n  show aax, bax\n");
        Assert.Contains("not shown: cax, dax, eax, fax, gax, hax, iax, jax, … and 20 more", chosen);
        // Without a `show`, a `hide` of a few: as before, each named.
        Assert.Contains("not shown: cax, dax", report("table w from \"wide.csv\"\n  hide cax, dax\n"));
    }

    // `{{ next(稼働.開始 where 開始 = 中断.開始) }}` in a page was told to write next(TABLE.column), which it had.
    [Fact]
    public void A_window_where_no_row_asks_says_what_is_meant()
    {
        var wb = Made();
        string answer = wb.Query("next(稼働.開始 where 開始 = first(稼働).開始)");
        Assert.DoesNotContain("write next(TABLE.column)", answer);
        Assert.Contains("first(TABLE after ROW)", answer);
        // What it points to answers.
        Assert.Contains("2026-12-01 11:00:00", wb.Query("first(稼働 after first(稼働).開始).開始"));
    }
}
