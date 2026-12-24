using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 125th trial (DESIGN.md §11.428): an aggregate over the rows of a subset, of a column empty on every one of them,
/// is told (SR323), in an answer and in a book; a column asked of a subset reads the subset's rows, as `show` of it
/// does, and is written under the subset's table; of several things asked, one that goes unanswered leaves the others
/// answers; a place a question shows itself is not listed again; how many numbered sections a page goes on to is no
/// number typed; the id of the row before, by the value itself.
/// </summary>
public class HundredTwentyFifthTimeTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    const string Read = """
        table logs from "*.log"
          format "{時刻:datetime} [{重さ:level}] {発信}: {内容}"
          find 内容 "Req({id:hex})"
          col 元 = file()
          col 所属 = id ?? if(発信 = "Chk", last(id before this same 元), empty)
          subset 注記 where 発信 = "Chk"
          subset 完了 where 内容 has "done"

        """;

    static string Requests()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        for (int i = 0; i < 25; i++)
        {
            string at = $"2026-01-01 10:{i:00}:00", id = $"0000ABCD{i:X2}";
            sb.Append($"{at}.000 [INFO] Net: Req({id}): start\n{at}.001 [INFO] Net: Req({id}): step one\n{at}.002 [ERROR] Chk: boom failed with 7\n{at}.003 [INFO] Net: Req({id}): done\n");
        }
        File.WriteAllText(Path.Combine(dir, "a.log"), sb.ToString());
        return dir;
    }

    [Fact]
    public void An_aggregate_over_a_subset_of_a_column_empty_on_each_of_its_rows_is_told()
    {
        var wb = new Workbook(Lf(Read), Requests());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR323");
        // The rows of 注記 are read, and none of them has an id: nought, and why.
        string none = wb.Query("count(注記 where last(id before this same 元) = 所属)");
        Assert.Contains("=> 0", none);
        Assert.Contains("(SR323: `last(id before this same 元)` goes over the rows of '注記', whose row is read where it stands, and 'id' is empty on each of the 25: it comes to nothing, whatever row asks. "
            + "'logs', which '注記' is rows of, has one on 75 rows: over all of its rows, `last(logs.id before this same 元)`)", none);
        // As it says.
        string all = wb.Query("count(注記 where last(logs.id before this same 元) = 所属)");
        Assert.Contains("=> 25", all);
        Assert.DoesNotContain("SR323", all);
        // The subset named, and a question of its rows.
        Assert.Contains("(SR323: `max(注記.id)` goes over the rows of '注記', and 'id' is empty on each of the 25", wb.Query("max(注記.id)"));
        Assert.Contains("(SR323: `last(id before this same 元)` goes over the rows of '注記', whose row is read where it stands", wb.Query("注記 where last(id before this same 元) = 所属 show count()"));
        // A column that some of them have, a table that is no subset, a subset with the column: nothing.
        Assert.DoesNotContain("SR323", wb.Query("count(注記 where last(所属 before this same 元) = 所属)"));
        Assert.DoesNotContain("SR323", wb.Query("count(logs where last(id before this same 元) = 所属)"));
        Assert.DoesNotContain("SR323", wb.Query("max(完了.id)"));
        // How many of a subset named have one: none is a number.
        Assert.DoesNotContain("SR323", wb.Query("count(注記.id) = 0"));
    }

    [Fact]
    public void It_is_told_in_a_book_where_it_is_written()
    {
        var wb = new Workbook(Lf(Read) + "\ncheck count(注記 where last(id before this same 元) != 所属) = 0\n\npage 所見\n  どれも直前の id のもの {{ check all(注記, last(id before this same 元) = 所属) }}。\n", Requests());
        var told = wb.Diagnostics.Where(d => d.Code == "SR323").ToList();
        Assert.Equal(2, told.Count);
        Assert.All(told, d => Assert.Equal(Severity.Warning, d.Severity));
        Assert.All(told, d => Assert.Contains("over all of its rows, `last(logs.id before this same 元)`", d.Message));
        // A pivot of the subset's rows: its columns are of them.
        var pivot = new Workbook(Lf(Read) + "\npivot 注記別 from 注記\n  rows 元\n  col 最後 = last(id)\n", Requests());
        Assert.Contains(pivot.Diagnostics, d => d.Code == "SR323" && d.Message.Contains("`last(id)` goes over the rows of '注記'"));
    }

    [Fact]
    public void A_column_asked_of_a_subset_reads_the_rows_of_the_subset()
    {
        var wb = new Workbook(Lf(Read), Requests());
        // As `show` of it does.
        Assert.Contains("25", wb.Query("注記 show n = count() top 1"));
        string asked = Lf(wb.Query("注記 col n = count(), 完 = count(完了 same 元) show n, 完 top 1"));
        Assert.Matches(@"\n\s+25\s+25\b", asked);
        Assert.Contains("In the book, under `table logs`, which '注記' is rows of:\n  col n = count(注記)\n  col 完 = count(完了 same 元)", asked);
        // The table named is the table.
        Assert.Matches(@"\n\s+100\b", Lf(wb.Query("注記 col n = count(logs) show n top 1")));
        // What it comes to on each row, with what is said of it.
        string empty = wb.Query("注記 col 前 = last(id before this same 元), 同じ = 前 = 所属 show count() by 同じ");
        Assert.Contains("SR323, col 前 = last(注記.id before this same 元):", empty);
        // A window goes along the rows of the table its column is of: which, is said.
        string window = wb.Query("注記 col 前 = prev(内容 by 元) show 前 top 1");
        Assert.Equal("`prev(内容 by 元)` reads rows other than its own, and a column is of 'logs', which '注記' is rows of: say which rows it goes along. "
            + "All of 'logs', `prev(logs.内容 by 元)`; those of '注記' alone, in `show`: `注記 show NAME = prev(内容 by 元)`", window);
        Assert.Contains("Net", wb.Query("注記 col 前 = prev(logs.発信 by 元) show 前 top 1"));
        // The other subsets of the table stand as they did, a line added after one of them or not.
        Assert.Contains("=> 25", new Workbook(Lf(Read), Requests()).Query("count(完了)"));
    }

    [Fact]
    public void Of_several_asked_one_unanswered_leaves_the_others_answers()
    {
        var wb = new Workbook(Lf(Read), Requests());
        var unanswered = new System.Runtime.CompilerServices.StrongBox<bool>();
        Workbook.NotAnswered.Value = unanswered;
        try
        {
            string some = Lf(wb.Query("count(logs), count(無い表), count(注記)"));
            Assert.False(unanswered.Value);
            Assert.StartsWith("(1 of the 3 asked is not answered, as said under it; the rest are.)\n\ncount(logs)\n  => 100\n\ncount(無い表)\n  => error SR201: unknown name '無い表'", some);
            Assert.EndsWith("count(注記)\n  => 25", some);
            string none = wb.Query("count(無い表), 無い値");
            Assert.True(unanswered.Value);
            Assert.DoesNotContain("asked is not answered", none);
        }
        finally { Workbook.NotAnswered.Value = null; }
    }

    [Fact]
    public void A_place_a_question_shows_is_not_listed_again()
    {
        var wb = new Workbook(Lf(Read) + "\npair 回 from 注記\n  run 開始 to 終了 gap 10s\n", Requests());
        string shown = wb.Query("回 show 開始, 開始.at top 1");
        Assert.Contains("開始.at", shown);
        Assert.DoesNotMatch(@"開始\.at\s+at\b", shown);
        // Without one, as ever.
        Assert.Matches(@"開始\s+at\b", wb.Query("回 show 開始 top 1"));
    }

    [Theory]
    [InlineData("下の 4 種類に分けきれる。", false)]
    [InlineData("下の 3 種類に分けきれる。", true)]
    public void How_many_numbered_sections_a_page_goes_on_to_is_not_a_number_typed(string sentence, bool typed)
    {
        var wb = new Workbook(Lf(Read) + $"\npage 所見\n  # 所見\n\n  {{{{ count(logs) }}}} 行。{sentence}\n\n  ## 1. 一\n\n  {{{{ count(注記) }}}} 行。\n\n  ## 2. 二\n\n  なし。\n\n  ## 3. 三\n\n  なし。\n\n  ## 4. 四\n\n  ここで 4 行と書けば、打った数。\n", Requests());
        var said = wb.Diagnostics.Where(d => d.Code == "SR268").ToList();
        // (After the first of them, a number is a number: the last line is told either way.)
        Assert.Single(said);
        Assert.Equal(typed, said[0].Message.Contains("`3`"));
        Assert.Contains("`4`", said[0].Message);
    }

    [Fact]
    public void The_id_of_the_row_before_is_the_value_itself()
    {
        var wb = new Workbook(Lf(Read), Requests());
        Assert.Contains("=> 0", wb.Query("count(logs where 所属 is empty)"));
        // The same as the row asked for, on every row.
        Assert.Contains("=> 0", wb.Query("count(logs where last(id before this same 元) != last(logs where id is not empty before this same 元).id)"));
    }
}
