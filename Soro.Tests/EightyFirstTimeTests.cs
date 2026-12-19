namespace Soro.Tests;

/// <summary>
/// The 81st trial (DESIGN.md §11.334): the end of a pair whose rows last until the next begins has a name
/// (`end 終了 = next`), as every end has; a typed gap of days (`5 日あいて`) is said; an empty key of a pivot is said
/// `(empty)` in a list of its rows.
/// </summary>
public class EightyFirstTimeTests
{
    const string Rows = "時刻,発信,内容\n"
        + "2026-12-01 10:00:00,svc,nvtopps initialize\n"
        + "2026-12-01 10:00:05,svc,work\n"
        + "2026-12-01 11:00:00,svc,nvtopps initialize\n"
        + "2026-12-01 11:00:05,svc,work\n"
        + "2026-12-01 11:30:00,svc,work\n";

    const string Book = """
        table ログ from log.csv
          col 時刻 : datetime

        pair 起動 from ログ
          start 開始 = 内容 starts "nvtopps initialize"
          end 終了 = next
          col 行数 = count(ログ during this)
          col 長さ = 終了 - 開始
          col 次の行 = 終了.at

        """;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), Rows);
        return dir;
    }

    static string[] Column(Workbook wb, string table, string column)
    {
        var t = wb.Tables.First(x => x.Name == table);
        var c = t.Columns.First(x => x.Name == column);
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, c)))];
    }

    // r81: `end next` had no name for its end; how long the run that stopped early lasted could not be said, and the
    // pair was written again with an end of its own.
    [Fact]
    public void The_end_of_a_pair_that_lasts_until_the_next_begins_is_the_row_that_begins_the_next()
    {
        var wb = new Workbook(Book, Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["2026-12-01 11:00:00", ""], Column(wb, "起動", "終了"));
        Assert.Equal(["1:00:00", ""], Column(wb, "起動", "長さ"));
        Assert.Equal(["log.csv:4", ""], Column(wb, "起動", "次の行"));
        // The row that begins the next is in the next, not in both: 2 and 3, not 3 and 3.
        Assert.Equal(["2", "3"], Column(wb, "起動", "行数"));
        // Shown as any end is.
        Assert.Contains("終了", wb.Tables.First(t => t.Name == "起動").Shown.Select(c => c.Name));
    }

    // One way of writing it: `end next` without a name is what any end without one is, and says the way with a name.
    [Fact]
    public void An_end_without_a_name_is_told_the_way_with_one()
    {
        var wb = new Workbook(Book.Replace("end 終了 = next", "end next").Replace("  col 長さ = 終了 - 開始\n", "").Replace("  col 次の行 = 終了.at\n", ""), Dir());
        var wrong = Assert.Single(wb.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("end NAME = CONDITION"));
        Assert.Contains("`end 終了 = next`", wrong.Message);
    }

    // r81: "5 日あいて" was typed in a page and nothing said it.
    [Fact]
    public void A_gap_of_days_typed_in_a_page_is_said()
    {
        var wb = new Workbook(Book + "page 所見\n  更新から 5 日あいて別の失敗。3 日おきに書く。12 月 5 日あいていた店。\n", Dir());
        var said = wb.Diagnostics.Where(d => d.Code == "SR270").Select(d => d.Message).ToList();
        Assert.Contains(said, m => m.Contains("`5 日あいて`") || m.Contains("5 日あ"));
        Assert.Contains(said, m => m.Contains("3 日おき"));
        // A day of a month is not a length.
        Assert.DoesNotContain(said, m => m.Contains("月 5 日"));
    }

    // r81: the row of the runs that read no package stood blank under the one above it, as if it went on that one.
    [Fact]
    public void An_empty_key_of_a_pivot_is_said_in_a_list_of_its_rows()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,種類\n1,a\n2,\n3,a\n");
        var wb = new Workbook("table t from t.csv\npivot 種類別 from t\n  rows 種類\n  col 数 = count()\n"
            + "page 所見\n  {{ 種類別 }}\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("(empty)", wb.Query("種類別"));
        Assert.Contains("| (empty) |", CsvExport.Page(wb, wb.Decl.Pages[0]));
        // The cell itself is empty: a formula reads it so.
        Assert.Equal(["a", ""], Column(wb, "種類別", "種類"));
    }
}
