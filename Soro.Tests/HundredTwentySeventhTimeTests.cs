using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 127th trial (DESIGN.md §11.432): a pair of runs `by K` whose rows the time alone would make fewer runs of says so
/// on its line; a blank between what a page quotes and the letters beside it, both written without blanks, is told
/// (SR325); a row of few columns shows its cells past the most places of a cell, while the row has room.
/// </summary>
public class HundredTwentySeventhTimeTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    const string Read = """
        book
          spans "d日h時間m分s秒"
        value 窓 = 2min

        table logs from "*.log"
          format "{time:datetime} [{level:level}] {writer}: {message}"
          col 元 = file()
          subset 失敗 where level >= "Error"

        """;

    // One outage that two files write of, two seconds apart, and one a day later that one of them writes of.
    static string Outages()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-01-01 10:00:00 [ERROR] Up: failed\n2026-01-01 10:01:00 [ERROR] Up: failed\n2026-01-02 10:00:00 [ERROR] Up: failed\n" + $"2026-01-02 10:00:01 [INFO] Up: {new string('x', 200)} the end\n");
        File.WriteAllText(Path.Combine(dir, "b.log"), "2026-01-01 10:00:02 [ERROR] In: failed\n2026-01-01 10:01:02 [ERROR] In: failed\n");
        return dir;
    }

    [Fact]
    public void Runs_of_each_K_that_the_time_alone_makes_fewer_of_say_so()
    {
        var wb = new Workbook(Lf(Read) + "pair 回 from 失敗\n  by 元\n  run began to ended gap 10min\n", Outages());
        Assert.Empty(wb.Diagnostics);
        Assert.Contains("pair 回: 3 rows from 失敗; by the time alone, without `by 元`, 2 runs: rows of different 元 are within `gap 10min` of one another (the first, the one that begins 2026-01-01 10:00:02)",
            TextReport.Render(wb, 5));
        // As it says.
        var alone = new Workbook(Lf(Read) + "pair 回 from 失敗\n  run began to ended gap 10min\n", Outages());
        Assert.Contains("pair 回: 2 rows from 失敗\n", Lf(TextReport.Render(alone, 5)));
        // Runs of each K that are apart: nothing is said. (A gap by a value of the book.)
        var apart = new Workbook(Lf(Read) + "pair 回 from 失敗\n  by 元\n  run began to ended gap 1s\n", Outages());
        Assert.Contains("pair 回: 5 rows from 失敗\n", Lf(TextReport.Render(apart, 5)));
        var named = new Workbook(Lf(Read) + "pair 回 from 失敗\n  by 元\n  run began to ended gap 窓\n", Outages());
        Assert.Contains("pair 回: 3 rows from 失敗; by the time alone, without `by 元`, 2 runs: rows of different 元 are within `gap 窓` of one another", TextReport.Render(named, 5));
    }

    [Fact]
    public void The_blank_between_what_is_quoted_and_letters_written_without_blanks_is_not_written()
    {
        string page = "page 所見\n  どれも {{ 窓 }} 以内に続く。{{ count(失敗) }} 行ある。最後は {{ last(失敗).writer }} が書いた。\n  {{ 窓 }}以内。書き手 {{ last(失敗).writer }} の行。\n  窓は {{ 窓 }} である。\n  担当は {{ 名 }} さん、{{ 名 }}  様、`{{ 名 }} 様`\n\nvalue 名 = \"山田\"\n";
        var wb = new Workbook(Lf(Read) + page, Outages());
        // A length said in kanji and a name in kanji stand against the kana and kanji beside them; a number before a
        // word, a name of other letters, and a number after a word are as they are written. Two blanks are meant, and
        // what stands as code is as it is.
        Assert.Equal("どれも 2分以内に続く。5 行ある。最後は Up が書いた。\n2分以内。書き手 Up の行。\n窓は 2分である。\n担当は山田さん、山田  様、`山田 様`",
            Lf(wb.Embedded(wb.Decl.Pages[0].Texts[0].Text).Text).Trim());
        Assert.Empty(wb.QuoteFindings());
        // Said in other letters, the blank stays.
        var plain = new Workbook(Lf(Read).Replace("book\n  spans \"d日h時間m分s秒\"\n", "") + "page 所見\n  どれも {{ 窓 }} 以内に続く。\n", Outages());
        Assert.Equal("どれも 2min 以内に続く。", plain.Embedded(plain.Decl.Pages[0].Texts[0].Text).Text.Trim());
    }

    [Fact]
    public void A_row_of_few_columns_shows_its_cells_while_the_row_has_room()
    {
        string dir = Outages();
        var wb = new Workbook(Lf(Read), dir);
        // Two columns: the message whole, 208 places of it.
        Assert.Contains(new string('x', 200) + " the end", wb.Query("logs show time, message where level = \"Info\""));
        // Past the row: cut, with the sign of it.
        // (Two rows: of one row alone, what is cut is given whole under it.)
        File.AppendAllText(Path.Combine(dir, "b.log"), $"2026-01-03 10:00:00 [INFO] In: {new string('y', 500)}\n2026-01-03 10:00:01 [INFO] In: short\n");
        var longer = new Workbook(Lf(Read), dir);
        string cut = longer.Query("logs show time, message where writer = \"In\" and level = \"Info\"");
        Assert.Contains(new string('y', 250), cut);
        Assert.DoesNotContain(new string('y', 320), cut);
        Assert.Contains("…", cut);
        // The one who asks says how wide: as said.
        TextReport.CellWidth.Value = 60;
        try { Assert.DoesNotContain(new string('y', 70), longer.Query("logs show time, message where writer = \"In\" and level = \"Info\"")); }
        finally { TextReport.CellWidth.Value = null; }
    }
}
