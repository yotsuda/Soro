using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 86th trial (DESIGN.md §11.340): a product's setup logs, a file to each run. An end of a pair held against a row
/// is that row (`沈黙 where 後 = 失敗`: the silence a row ends); a name a row does not have, of a pair made of its rows,
/// says the pair; `prev` and `next` without `by` in a question of a table of many files say where they cross a file;
/// the n-th typed in a page is a count typed (SR268).
/// </summary>
public class EightySixthTimeTests
{
    // Two runs, a file each, the second begun while the first still writes. In each, Setup writes every 5 s, and is
    // quiet for 2 min before the line that fails.
    static string Folder()
    {
        var dir = TestDirs.New();
        var start = new DateTime(2026, 10, 24, 2, 39, 30);
        for (int run = 0; run < 2; run++)
        {
            var t = start.AddSeconds(run * 30);
            var sb = new StringBuilder();
            for (int i = 0; i < 12; i++)
            {
                if (i == 8) t = t.AddMinutes(2);
                string said = i == 0 ? "using BITS" : i == 8 ? "Download error 'x'" : $"step {i}";
                sb.Append(FormattableString.Invariant($"{t:MM/dd/yyyy HH:mm:ss.fff} Setup{run}: {said}\r\n"));
                t = t.AddSeconds(5);
            }
            File.WriteAllText(Path.Combine(dir, $"Update_{run}.log"), sb.ToString());
        }
        return dir;
    }

    const string Read = "table logs from \"Update_*.log\"\n  format \"{時刻:datetime MM/dd/yyyy HH:mm:ss.fff} {発信}: {内容}\"\n  col 元 = stem()\n"
        + "pair 沈黙 from logs\n  by 発信\n  time 時刻\n  gap 前 to 後 over 1min\n  col 長さ = 後 - 前\n"
        + "mark 失敗 = first(logs where 内容 has \"Download error\")\nmark 最初 = first(logs)\n";

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ")[^1].Trim();

    // r86: "the silence just before the failure" was written as the longest silence, another one; `後 = 失敗` was
    // "cannot compare a date and time with a row".
    [Fact]
    public void An_end_of_a_pair_held_against_a_row_is_that_row()
    {
        var wb = new Workbook(Read + "value 直前の沈黙 = first(沈黙 where 後 = 失敗).長さ\nvalue 終わらせた数 = count(沈黙 where 後 = 失敗)\nvalue ほか = count(沈黙 where 後 != 失敗)\n", Folder());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("1", Answer(wb, "終わらせた数"));
        Assert.Equal(Answer(wb, "125s"), Answer(wb, "直前の沈黙"));
        Assert.Equal("1", Answer(wb, "ほか"));
        // (The end that begins it, against the row before the silence; a row that ends none: none.)
        Assert.Equal("1", Answer(wb, "count(沈黙 where 前 = last(logs where 発信 = 失敗.発信 before 失敗))"));
        Assert.Equal("0", Answer(wb, "count(沈黙 where 後 = 最初)"));
        // (Of a row named, `first(沈黙).後`.)
        Assert.Equal("true", Answer(wb, "first(沈黙).後 = 失敗"));
        // (A time that is no end of a pair, against a row: as before.)
        Assert.Contains("cannot compare", wb.Query("first(logs).時刻 = 失敗"));
        // (To Excel as a value: a formula held the end's time against the row's place, and came to 0.)
        var target = Path.Combine(TestDirs.New(), "x.xlsx");
        var result = XlsxExport.Write(wb, target);
        Assert.Contains(result.Notes, n => n.Contains("'終わらせた数'") && n.Contains("an end of a pair held against a row is that row"));
    }

    // r86: `最初のDL失敗.前` of a row of the log said the log's columns, and nothing of the pair whose end `前` is.
    [Fact]
    public void A_name_of_a_pair_made_of_the_rows_says_the_pair()
    {
        var wb = new Workbook(Read + "mark 試し = first(logs where 内容 has \"step\" after 失敗.前)\n", Folder());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR201").Message;
        Assert.Contains("'前' is an end of the rows of the pair '沈黙', made of the rows of 'logs'", said);
        Assert.Contains("first(沈黙 where 後 = ROW)", said);
        Assert.Contains("'長さ' is a column of the pair '沈黙'", new Workbook(Read + "value x = 失敗.長さ\n", Folder()).Diagnostics.Single(d => d.Code == "SR201").Message);
    }

    // r86: `prev(内容)` of a log of many files took, at the first row of a file, the last row of another, and nothing
    // said so.
    [Fact]
    public void A_window_without_by_in_a_question_of_many_files_says_where_it_crosses_a_file()
    {
        var wb = new Workbook(Read, Folder());
        var said = wb.Query("count(logs where 内容 has \"step 1\" and prev(内容) has \"BITS\")");
        Assert.Contains("`prev(内容)` goes along the rows of 'logs' in its order, its 2 files together: the row before is of another file at", said);
        Assert.Contains("The row before in the same file: prev(内容 by 元)", said);
        Assert.Contains("the last row of each file but the last", wb.Query("logs show next(内容) top 1"));
        // (With `by`: nothing said. Of one file: nothing.)
        Assert.DoesNotContain("goes along", wb.Query("count(logs where prev(内容 by 元) has \"BITS\")"));
        var one = new Workbook(Read.Replace("Update_*.log", "Update_0.log"), Folder());
        Assert.DoesNotContain("goes along", one.Query("count(logs where prev(内容) has \"BITS\")"));
    }

    // r86: "5 回目に" was typed, and not said.
    [Fact]
    public void The_nth_typed_in_a_page_is_a_count_typed()
    {
        var wb = new Workbook(Read + "page 所見\n  5 回目に回復し、2 度目の失敗は無い。3 番目に多い。120 行目。2 つの設定。\n", Folder());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR268").Message;
        Assert.Contains("`5 回目`, `2 度目`, `3 番目`)", said);
        Assert.Contains("count(TABLE where … before 印) + 1", said);
    }
}
