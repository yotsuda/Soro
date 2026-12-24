using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 126th trial (DESIGN.md §11.429): a claim of every row of a pair, `any(… during this)`, that fails says how many of
/// them have such a row just outside, how far, and the words that take it; a number a column is, held as a text that not
/// every row writes it as, is told (SR324), in a book and in an answer, of each of several formulas asked at once; a
/// draft does not name the time of a file's name as a pair names its beginning; the number of a line after a row of a
/// pair, as the handbook writes it.
/// </summary>
public class HundredTwentySixthTimeTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    const string Read = """
        table logs from "*.log"
          format "{time:datetime} [{level:level}] {writer}: {message}"
          find message "hr={hr:hex}"
          find message "attempt #{attempts:int} "
          col 元 = file()
          subset 理由 where message has "no update"
          subset 試み where attempts is not empty
          subset 失敗 where level >= "Error"

        pair 回 from 失敗
          by 元
          run began to ended gap 1s

        """;

    // Six times, an hour apart: the line that says why a millisecond before the two errors (not the last time), then a
    // result written `hr=0x00000000` or `hr=0`, a code, and an attempt of a number.
    static string Checks()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        for (int i = 0; i < 6; i++)
        {
            string at = $"2026-01-01 {10 + i}:00";
            if (i < 5) sb.Append($"{at}:00.000 [INFO] Up: no update found\n");
            sb.Append($"{at}:00.001 [ERROR] Up: leaving A\n{at}:00.002 [ERROR] Up: leaving B\n");
            sb.Append($"{at}:10.000 [INFO] Net: result hr={(i % 2 == 0 ? "0x00000000" : "0")}, done\n{at}:11.000 [INFO] Net: tried hr=0x80070005\n{at}:12.000 [INFO] Net: attempt #{i * 3 + 1} done\n");
        }
        File.WriteAllText(Path.Combine(dir, "a.log"), sb.ToString());
        return dir;
    }

    [Fact]
    public void A_claim_of_what_is_during_each_of_a_pair_says_what_is_just_outside_it()
    {
        var wb = new Workbook(Lf(Read) + "\ncheck 理由を書く all(回, any(理由 during this))\ncheck 同じファイルで all(回, any(理由 during this same 元))\ncheck 回の中 all(回, any(失敗 during this))\n", Checks());
        var told = wb.Diagnostics.Where(d => d.Code == "SR401").Select(d => d.Message).ToList();
        Assert.Equal(2, told.Count);
        Assert.Contains("not so of 6 rows", told[0]);
        Assert.Contains("; just outside it, nearer to it than to another of '回', 5 of them have one and 1 has none, the farthest 0:00:00.001 before it began (a.log:2): "
            + "`around this within 1ms` takes so much on either side of it", told[0]);
        Assert.Contains("`around this within 1ms same 元` takes so much", told[1]);
        // As it says.
        Assert.Contains("=> 5", wb.Query("count(回 where any(理由 around this within 1ms))"));
        // One of them alone, and one with none near: the line of the time before is nearer to that time's.
        var one = new Workbook(Lf(Read) + "\ncheck 最初 all(回 where began < 2026-01-01 10:30, any(理由 during this))\ncheck 最後 all(回 where began > 2026-01-01 14:30, any(理由 during this))\n", Checks());
        var checks = one.Diagnostics.Where(d => d.Message.Contains("not so of 1 row")).Select(d => d.Message).ToList();
        Assert.Contains(checks, m => m.Contains("; there is one just outside it, 0:00:00.001 before it began: `around this within 1ms` takes so much on either side of it"));
        Assert.Contains(checks, m => m.Contains("; nor is there one just outside it, nearer to it than to another of '回'"));
    }

    [Fact]
    public void A_number_held_as_a_text_that_not_every_row_writes_it_as_is_told()
    {
        var wb = new Workbook(Lf(Read), Checks());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR324");
        // Written two ways: the text finds one of them.
        string some = wb.Query("count(logs where message has \"hr=0x0\")");
        Assert.Contains("=> 3", some);
        Assert.Contains("(`message has \"hr=0x0\"` holds as a text a number that 'hr' is of each row, and the rows are not the same: with `hr = 0` in its place, the condition "
            + "keeps 3 rows that this one leaves out (one of them writes `hr=0`), of 'logs'. ", some);
        Assert.Contains("=> 6", wb.Query("count(logs where hr = 0)"));
        // Its `not`, the words beside the number, and a question of rows.
        Assert.Contains("with `hr != 0` in its place, the condition leaves out 3 rows that this one keeps", wb.Query("count(logs where message not has \"hr=0x0\" and hr is not empty)"));
        Assert.Contains("with `hr = 0 and message has \"result \"` in its place, the condition keeps 3 rows", wb.Query("logs where message has \"result hr=0x00000000\" show count()"));
        // Of each of several asked at once.
        Assert.Contains("with `hr = 0` in its place", wb.Query("count(logs), count(logs where message has \"hr=0x0\")"));
        // The same rows either way, a text that begins numbers none of which is it, a text of no number: nothing.
        foreach (var same in new[] { "count(logs where message has \"hr=0x80070005\")", "count(logs where message has \"hr=0x8\")", "count(logs where message has \"hr=\")", "count(logs where message has \"attempt #1\")", "count(logs where hr = 0)" })
            Assert.DoesNotContain("holds as a text", wb.Query(same));
        // In a book, where it is written.
        var book = new Workbook(Lf(Read).Replace("  subset 理由", "  subset 成功 where message has \"hr=0x0\"\n  subset 理由"), Checks());
        var told = Assert.Single(book.Diagnostics, d => d.Code == "SR324");
        Assert.Equal(Severity.Warning, told.Severity);
        Assert.Contains("with `hr = 0` in its place", told.Message);
    }

    [Fact]
    public void A_draft_names_the_time_of_a_files_name_as_no_end_of_a_pair_is_named()
    {
        Assert.Equal("{kind}_{fileTime:datetime yyyy-MM-dd_HHmmss}_{num:int}-{num2:int}.log",
            Inspector.FileNameShape(["Install_2026-10-09_143624_24036-40064.log", "Update_2026-10-10_010203_1-2.log"]));
    }

    [Fact]
    public void The_number_of_a_line_after_each_of_a_pair_is_a_column_of_it()
    {
        var wb = new Workbook(Lf(Read) + "  col attempts = find(first(試み after this).message, \"attempt #{:int} \")\n\nvalue 最大 = max(回.attempts)\n", Checks());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 16", wb.Query("最大"));
    }
}
