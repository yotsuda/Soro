using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 124th trial (DESIGN.md §11.426): a column written before a word of time is told what the word is of; the id a row
/// without one is of is given to the rows of the writers that write among them, and to no other; a condition asked twice
/// is named as a subset; a sentence that says "every" beside a quote and holds nothing to the data is told; the last
/// value among a group's rows that a condition holds for.
/// </summary>
public class HundredTwentyFourthTimeTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    const string Read = """
        table logs from "*.log"
          format "{time:datetime} [{level:level}] {writer}: {message}"
          col 元 = file()

        """;

    static string Requests()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        for (int i = 0; i < 25; i++)
        {
            string at = $"2026-01-01 10:{i:00}:00", id = $"0000ABCD{i:X2}";
            sb.Append($"{at}.000 [INFO] Net: Req({id}): start\n{at}.001 [INFO] Net: Req({id}): step one\n{at}.002 [ERROR] Chk: boom failed with 7\n{at}.003 [INFO] Net: Req({id}): done\n");
            // (Of another writer, after one request is over and before the next: of none.)
            sb.Append($"{at}.500 [ERROR] Disk: no room left for {i}\n");
        }
        File.WriteAllText(Path.Combine(dir, "a.log"), sb.ToString());
        return dir;
    }

    [Fact]
    public void The_id_of_the_one_before_is_given_to_the_rows_of_the_writer_that_writes_among_them()
    {
        var dir = Requests();
        string said = new Workbook(Lf(Read), dir).Query("logs overview");
        Assert.Contains("Rows that name none stand among the rows of one of them (25 rows: boom failed with <n> (25))", said);
        const string column = "col owner = id ?? if(writer = \"Chk\", last(id before this same 元), empty)";
        Assert.Contains($"`{column}`. (Of the rows Chk writes, which stand so: a row of another writer between them is of none.)", said);
        Assert.Contains("(`any(logs where … same owner)`)", said);
        Assert.Contains("its columns say what became of each (`col tries = count(where …)`, `col result = last(COLUMN where …)`), and a row of logs reads them of its own, `per_Req[元, id].result`", said);

        var wb = new Workbook(Lf(Read) + "  find message \"Req({id:hex})\"\n  " + column + "\n\npivot Req別 from logs\n  where owner is not empty\n  rows 元, owner\n  col 回数 = count(where message has \"step\")\n  col 結果 = last(message where message has \"done\")\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // The rows of the other writer take no id; those of Chk, the one they stand among.
        Assert.Contains("=> 25", wb.Query("count(logs where owner is empty)"));
        Assert.Contains("=> 25", wb.Query("count(logs where writer = \"Chk\" and any(logs where message has \"done\" same owner))"));
        Assert.Contains("=> 25", wb.Query("count(logs where writer = \"Chk\" and Req別[元, owner].回数 = 1)"));
        Assert.Contains("=> true", wb.Query("all(Req別, 結果 has \"done\")"));
    }

    [Fact]
    public void The_last_row_of_a_group_that_a_condition_holds_for_is_said_as_the_value_of_a_column()
    {
        var wb = new Workbook(Lf(Read) + "  find message \"Req({id:hex})\"\n\npivot Req別 from logs\n  where id is not empty\n  rows id\n  col 結果 = last(where message has \"done\").message\n", Requests());
        Assert.Contains(wb.Diagnostics, d => d.Message.Contains("`last(where message has \"done\")` names no table, and of the rows of a group no row is asked for: the last value of a column among those the condition holds for, last(COLUMN where message has \"done\")"));
    }

    [Fact]
    public void A_column_before_a_word_of_time_is_told_what_the_word_is_of()
    {
        var wb = new Workbook(Lf(Read) + "  subset 失敗 where level = \"Error\"\n", Requests());
        const string window = "during 2026-01-01 10:03:00 to 2026-01-01 10:04:59";
        Assert.Contains("=> 10", wb.Query($"count(logs {window})"));
        Assert.Contains("=> 4", wb.Query($"count(logs where 失敗 {window})"));
        Assert.Contains("=> 115", wb.Query($"count(logs where not ({window}))"));
        string wrong = wb.Query($"count(logs where time {window})");
        Assert.Contains("SR303: `time during …`: `during` is said of the rows, by the time of their table, and takes no column before it: `TABLE during …`, `TABLE where CONDITION during …`, `where not (during …)` for the rows it leaves out.", wrong);
        Assert.DoesNotContain("'and' needs", wrong);
        Assert.Contains("`time after …`: `after` is said of the rows", wb.Query("count(logs where writer = \"Net\" and time after 2026-01-01 10:03:00)"));
        // What is true or false before it is a condition as ever; and what is neither, with no word of time after it, is said as it was.
        Assert.Contains("'and' needs true/false, but 'time' is a date and time", wb.Query("count(logs where time and 失敗)"));

        // Written out by hand: the word for it, as it is written, of the table's own time alone.
        string hint = wb.Query("count(logs where time >= 2026-01-01 10:03:00 and time <= 2026-01-01 10:04:59)");
        Assert.Contains("is `during 2026-01-01 10:03:00 to 2026-01-01 10:04:59`, both of it, said of the rows with no column before it, `TABLE during … to …`, `TABLE where CONDITION during … to …`", hint);
        Assert.Contains("=> 10", hint);
        var other = new Workbook(Lf(Read) + "  col 前 = prev(time)\n", Requests());
        Assert.DoesNotContain("is `during", other.Query("count(logs where 前 >= 2026-01-01 10:03:00 and 前 <= 2026-01-01 10:04:59)"));
    }

    [Fact]
    public void A_condition_asked_in_two_places_is_named_as_a_subset_and_a_number_as_a_column()
    {
        const string page = "page findings\n  失敗は {{ count(失敗) }} 行 {{ check all(失敗, any(済み after this within 1s same 元)) }}。\n\n  Chk の行も {{ check all(logs where writer = \"Chk\", any(済み after this within 1s same 元)) }}。\n\n";
        var wb = new Workbook(page + Lf(Read) + "  subset 失敗 where level = \"Error\" and writer = \"Chk\"\n  subset 済み where message has \"done\"\n", Requests());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var again = Assert.Single(wb.Diagnostics, d => d.Code == "SR294");
        Assert.Contains("Name it under 'logs', a condition of its rows, `subset NAME where any(済み after this within 1s same 元)`, and say `NAME`", again.Message);
        Assert.DoesNotContain("col NAME", again.Message);

        const string counted = "page findings\n  多い行は {{ count(logs where count(済み before this same 元) > 20) }} 行。\n\n  少ない行は {{ count(logs where count(済み before this same 元) < 3) }} 行。\n\n";
        var number = Assert.Single(new Workbook(counted + Lf(Read) + "  subset 済み where message has \"done\"\n", Requests()).Diagnostics, d => d.Code == "SR294");
        Assert.Contains("Name it among the columns of 'logs', `col NAME = count(済み before this same 元)` (`hidden col` where it is not to be shown), and say `NAME`", number.Message);
    }

    [Theory]
    [InlineData("失敗の {{ count(失敗) }} 行すべてが Chk のもの。", "すべて")]
    [InlineData("失敗は {{ count(失敗) }} 行で、どの行にも done が続く。", "どの行にも")]
    [InlineData("Every one of the {{ count(失敗) }} failures is of Chk.", "Every")]
    [InlineData("失敗の {{ count(失敗) }} 行すべてが Chk のもの {{ check all(失敗, writer = \"Chk\") }}。", null)]
    [InlineData("失敗の {{ count(失敗) }} 行すべてが Chk のもの。{{ check all(失敗, writer = \"Chk\") }}", null)]
    [InlineData("失敗は {{ count(失敗) }} 行で、ほぼすべてが Chk のもの。", null)]
    [InlineData("失敗はすべて Chk のもの。", null)]
    [InlineData("各ファイルとも {{ only(logs show count() by 元) }} 行すべて読んだ。", null)]
    public void A_sentence_that_says_every_beside_a_quote_and_holds_nothing_to_the_data_is_told(string sentence, string? word)
    {
        var wb = new Workbook($"page findings\n  {sentence}\n\n" + Lf(Read) + "  subset 失敗 where level = \"Error\"\n", Requests());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        if (word == null) { Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR322"); return; }
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR322");
        Assert.Equal(Severity.Info, told.Severity);
        Assert.Equal(2, told.Line);
        Assert.Contains($"The page 'findings' (line 2): the sentence says `{word}` beside what it quotes, and nothing holds it to the data", told.Message);
        Assert.Contains("`{{ check all(TABLE where …, CONDITION) }}` (of every row), `{{ check none(TABLE where …) }}` (of not one)", told.Message);
    }
}
