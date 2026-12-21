using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 80th reading (Soro-Lab r80, DESIGN.md §11.333), by the development session itself, of the nvtopps log again: a
/// claim that nothing is before the first of those very rows, with the row written in place or its time held against
/// it, is said to hold whatever the data are; a window of a question under `where` that comes to nothing says why;
/// `context N` is the lines of the file about the line.
/// </summary>
public class EightiethTimeTests
{
    const string Log = """
        [10:00:00.000 2026/12/01]INFO: [svc]: nvtopps initialize
        [10:00:00.100 2026/12/01]ERROR: [jpac]: NvAPI_InitializeEx
        [10:05:00.000 2026/12/01]INFO: [svc]: nvtopps uninitialize
        [11:00:00.000 2026/12/01]INFO: [svc]: nvtopps initialize
        [11:00:00.100 2026/12/01]ERROR: [gpu]: Display Subsystem
        [12:00:00.000 2026/12/02]INFO: [svc]: nvtopps initialize
        [12:00:00.100 2026/12/02]ERROR: [gpu]: Display Subsystem

        """;

    const string Book = """
        table ログ from "nvtopps.log"
          format "[{時刻:datetime HH:mm:ss.fff yyyy/MM/dd}]{重さ:level} [{発信}]: {内容}"
          col GPU = 発信 = "gpu"

        pair 稼働 from ログ
          start 開始 = 内容 starts "nvtopps initialize"
          end 終了 = next
          col エラー = count(ログ where GPU during this)
          col 次 = next(開始)

        mark 始め = first(稼働 where エラー > 0)

        """;

    static Workbook Made(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "nvtopps.log"), Log.Replace("\r\n", "\n"), new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    static string Said(List<string> said, string label) => said.Single(m => m.StartsWith($"check \"{label}\"", StringComparison.Ordinal));

    // "No start before the first with GPU errors had GPU errors": a ✓ of nothing. Said of the mark (it was), and now also
    // of the first written in place and of the time held against it, of the mark or in place; not of `<=` (it holds of
    // the first itself), of another column, nor of the first of other rows.
    [Fact]
    public void A_claim_of_nothing_before_the_first_of_those_rows_is_said_however_the_row_is_written()
    {
        var wb = Made("""
            check "印" count(稼働 where エラー > 0 before 始め) = 0
            check "その場" count(稼働 where エラー > 0 before first(稼働 where エラー > 0)) = 0
            check "比べ" count(稼働 where エラー > 0 and 開始 < 始め.開始) = 0
            check "その場で比べ" count(稼働 where エラー > 0 and 開始 < first(稼働 where エラー > 0).開始) = 0
            check "逆向き" count(稼働 where エラー > 0 and first(稼働 where エラー > 0).開始 > 開始) = 0
            check "後ろ" count(稼働 where エラー > 0 and 開始 > last(稼働 where エラー > 0).開始) = 0
            check "以下" count(稼働 where エラー > 0 and 開始 <= 始め.開始) = 1
            check "別の行" count(稼働 where エラー > 0 and 開始 < first(稼働 where エラー = 0).開始) = 0
            check "別の列" count(稼働 where エラー > 0 and 次 < 始め.次) = 0

            """);
        var said = wb.Diagnostics.Where(d => d.Code == "SR275").Select(d => d.Message).ToList();
        foreach (var label in new[] { "印", "その場", "比べ", "その場で比べ", "逆向き", "後ろ" }) Said(said, label);
        Assert.Equal(6, said.Count);
        Assert.Contains("`first(稼働 where エラー > 0)` is the first row of '稼働' that `エラー > 0` keeps, so none of those rows is before it", Said(said, "その場"));
        Assert.Contains("(`開始 < 始め.開始` is `before` it, said by the time)", Said(said, "比べ"));
        Assert.Contains("is the last row of '稼働'", Said(said, "後ろ"));
        Assert.All(wb.Checks, c => Assert.True(c.Passed, c.Decl.Label));
    }

    // `稼働 show 開始, 次 = next(開始) where エラー = 0` keeps one row, whose next among the rows kept is none: the column
    // came back empty, and a page showed it so, with nothing said. Now the window says which rows it goes along under a
    // condition, or is refused (DESIGN.md §11.359): of all of them, the next start whatever its errors.
    [Fact]
    public void A_window_of_a_question_under_its_condition_says_which_rows()
    {
        var wb = Made("page p\n  {{ 稼働 show 開始, 次の起動 = next(開始) where エラー = 0 }}\n\n  {{ 稼働 show 開始, 次の起動 = next(開始) }}\n");
        string answer = wb.Query("稼働 show 開始, 次の起動 = next(開始) where エラー = 0");
        Assert.Contains("`next(開始)` reads rows of '稼働' other than its own, and the condition keeps some of them: say which it goes along. All of them, `next(稼働.開始)`; those the condition keeps, `next(開始 where エラー = 0)`", answer);
        // (Not of the table whole, nor where it is no window, nor where the window says its rows itself.)
        Assert.DoesNotContain("say which", wb.Query("稼働 show 開始, 次の起動 = next(開始)"));
        Assert.DoesNotContain("say which", wb.Query("稼働 show 開始, 次の起動 = next(開始 where エラー > 0) where エラー > 0"));
        Assert.DoesNotContain("say which", wb.Query("稼働 show 開始, 次の起動 = next(稼働.開始) where エラー = 0"));
        Assert.DoesNotContain("say which", wb.Query("稼働 show 開始, 次 where エラー = 0"));
        CsvExport.Page(wb, wb.Decl.Pages[0]);
        var said = Assert.Single(wb.QuoteFindings(), d => d.Code == "SR257");
        Assert.Contains("{{ 稼働 show 開始, 次の起動 = next(開始) where エラー = 0 }}", said.Message);
    }
    // `ログ at "nvtopps.log:4" context 1` of a row of one line gave that line alone, under a head of lines 3 to 5.
    [Fact]
    public void Context_is_the_lines_of_the_file_about_the_line()
    {
        var wb = Made();
        Assert.Equal("nvtopps.log:4, lines 3 to 5 of the file (the row is line 4, each with a *):\n"
            + "  3: [10:05:00.000 2026/12/01]INFO: [svc]: nvtopps uninitialize\n"
            + "* 4: [11:00:00.000 2026/12/01]INFO: [svc]: nvtopps initialize\n"
            + "  5: [11:00:00.100 2026/12/01]ERROR: [gpu]: Display Subsystem", wb.Query("ログ at \"nvtopps.log:4\" context 1").Replace("\r\n", "\n"));
        // (At the head of the file, from its first line; at its end, to its last.)
        Assert.StartsWith("nvtopps.log:1, lines 1 to 3 of the file", wb.Query("ログ at \"nvtopps.log:1\" context 2"));
        Assert.StartsWith("nvtopps.log:7, lines 5 to 7 of the file", wb.Query("ログ at \"nvtopps.log:7\" context 2"));
    }


}
