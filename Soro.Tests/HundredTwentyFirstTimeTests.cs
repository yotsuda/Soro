using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// The 121st trial (DESIGN.md §11.419): a name an aggregate goes over that is a column of the row and a table of the book
/// too, a text held against a column that no cell of it has (within an `or`, in the rows a question is about, under a
/// claim of every row), and an average of counts that are all one number.
/// </summary>
public class HundredTwentyFirstTimeTests
{
    // Two files alike: three warnings (two of them ten seconds apart), and four lines that say an end.
    static string Log(int day) => string.Concat(new[] { "10:00:00 W warn a", "10:00:05 I exiting hr=0", "10:00:10 W warn b", "10:00:20 I exiting hr=0", "12:00:00 W warn c", "12:00:30 I exiting hr=0", "13:00:00 I exiting hr=0" }
        .Select(line => $"2026-12-0{day} {line}\n"));

    const string Read = """
        table logs from "?.log"
          format "{時刻:datetime yyyy-MM-dd HH:mm:ss} {lv} {内容}"
          col 元 = file()
          subset 終了 where 内容 has "exiting"
          subset 警告 where lv = "W"

        """;

    static Workbook Book(string more = "", string before = "", bool second = true)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), Log(1));
        if (second) File.WriteAllText(Path.Combine(dir, "b.log"), Log(2));
        return new((before + Read + more).Replace("\r\n", "\n"), dir);
    }

    const string Pair = "pair 回 from 警告\n  run 開始 to 終了 gap 1min\n";

    [Theory]
    [InlineData("count(終了 during this)")]
    [InlineData("any(終了 after this within 1min)")]
    [InlineData("none(終了 after this within 1min)")]
    [InlineData("first(終了 after this).時刻")]
    [InlineData("last(終了 before this).時刻")]
    [InlineData("countDistinct(終了.元 during this)")]
    [InlineData("all(終了 during this, 内容 has \"hr=0\")")]
    public void A_name_that_is_a_column_of_the_row_and_a_table_is_refused_where_rows_are_named(string formula)
    {
        var said = Assert.Single(Book(Pair + $"  col x = {formula}\n").Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("SR203", said.Code);
        Assert.Contains("'終了' is both a column of '回', the row that ends each of them, and the subset '終了'", said.Message);
        Assert.Contains("could mean either; rename one", said.Message);
        // (A question of the pair's rows too.)
        Assert.Contains("could mean either", Book(Pair).Query($"回 show x = {formula}"));
    }

    [Fact]
    public void Each_is_read_where_only_one_can_be_meant()
    {
        // The column of the pair's own row, where no rows are named; the subset where no row asks, and under the log.
        var wb = Book(Pair + "  col 長さ = 終了 - 開始\n  col 終わりの行 = 終了.内容\n  col 件 = count(警告 during this)\n", "page 所見\n  {{ count(終了) }} 回、{{ countDistinct(終了.元) }} ファイル。\n\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("8 回、2 ファイル", wb.Embed(wb.Decl.Pages[0].Texts[0].Text));
        Assert.Contains("=> 8", wb.Query("count(終了)"));
        Assert.Contains("warn b", wb.Query("回 show 終わりの行"));
        // Renamed, the rows of the subset are counted within each row of the pair.
        var renamed = Book("pair 回 from 警告\n  run 開始 to 終わり gap 1min\n  col n = count(終了 during this)\n  col 続く = any(終了 after this within 1min)\n");
        Assert.DoesNotContain(renamed.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Matches(@"10:00:10\s+1\s+true", renamed.Query("回 show 開始, 終わり, n, 続く"));
        Assert.Matches(@"12:00:00\s+0\s+true", renamed.Query("回 show 開始, 終わり, n, 続く"));
    }

    [Fact]
    public void Under_the_table_of_that_name_the_name_is_its_column()
    {
        // A pivot named as what it groups by; a column that names the rows of the very table; a table alone where none is read.
        var wb = Book("pivot 元 from logs\n  rows 元\n  col n = count()\n  col k = count(元)\n  col m = countDistinct(元)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // Of another table's rows, the same name is either.
        var other = Book("pivot 元 from logs\n  rows 元\n  col n = count()\n\ntable 他 from logs\n  col a = count(元)\n");
        Assert.Contains("'元' is both a column of '他' and the pivot '元'", Assert.Single(other.Diagnostics, d => d.Severity == Severity.Error).Message);
        // (Where a table alone is nothing, the column is all that can be meant.)
        Assert.DoesNotContain(Book("pivot 元 from logs\n  rows 元\n  col n = count()\n\ntable 他 from logs\n  col a = max(元)\n").Diagnostics, d => d.Severity == Severity.Error);
    }

    [Theory]
    [InlineData("logs where 元 = \"c.log\" or lv = \"W\"")]
    [InlineData("logs around (logs where 元 = \"c.log\" or lv = \"W\") within 1 rows")]
    [InlineData("logs where lv = \"W\" and (元 = \"c.log\" or 元 = \"a.log\")")]
    public void A_text_no_cell_holds_is_said_within_an_or_and_of_the_rows_a_question_is_about(string question)
    {
        var answer = Book().Query(question);
        Assert.StartsWith("(no row of 'logs' has 元 = \"c.log\": it has \"a.log\", \"b.log\")", answer);
    }

    [Fact]
    public void A_claim_of_every_row_of_none_says_so()
    {
        var wb = Book("check all(警告 where 元 = \"c.log\", 内容 has \"warn\")\ncheck all(警告 where 元 = \"a.log\", 内容 has \"warn\")\ncheck none(logs where 元 = \"c.log\")\n",
            "page 所見\n  どれも警告 {{ check all(logs where 元 = \"c.log\", lv = \"W\") }}。どれも {{ check all(警告, lv = \"W\") }}。\n\n");
        var weak = Assert.Single(wb.Diagnostics, d => d.Code == "SR282").Message;
        Assert.Contains("it is of every row of `警告 where 元 = \"c.log\"`, and there is none: it holds of no row", weak);
        Assert.Contains("no row of '警告' has 元 = \"c.log\": it has \"a.log\", \"b.log\"", weak);
        Assert.Contains("どれも警告 ✓?。どれも ✓。", wb.Embed(wb.Decl.Pages[0].Texts[0].Text));
        Assert.Contains("it holds of no row", Assert.Single(wb.QuoteFindings(), d => d.Code == "SR282").Message);
    }

    [Fact]
    public void An_average_of_counts_that_are_all_one_number_is_told_how_each_is_said()
    {
        var wb = Book(before: "value 平均 = count(警告) / countDistinct(警告.元)\nvalue 重さごと = count(logs) / countDistinct(logs.lv)\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR319").Message;
        Assert.Contains("each of the 2 has as many, 3", said);
        Assert.Contains("`only(警告 show count() by 元)`", said);
        Assert.Contains("`check all(警告 by 元, count() = 3)`", said);
        // With a condition, in a question; and what it is told to write is so.
        var asked = wb.Query("count(logs where lv = \"I\") / countDistinct(logs.元 where lv = \"I\")");
        Assert.Contains("`only(logs show count() where lv = \"I\" by 元)`", asked);
        Assert.Contains("=> 4", wb.Query("only(logs show count() where lv = \"I\" by 元)"));
        Assert.Contains("=> true", wb.Query("all(logs where lv = \"I\" by 元, count() = 4)"));
        // Of groups that differ it is an average, and nothing is said (重さごと above: 6 and 8).
        Assert.DoesNotContain("on average", wb.Query("count(logs) / countDistinct(logs.lv)"));
    }

    [Fact]
    public void A_number_typed_is_told_of_the_count_within_one_of_a_pair_before_the_rest()
    {
        var wb = Book(Pair, "page 所見\n  BITS で 4 回失敗した。\n\n");
        var said = Assert.Single(wb.QuoteFindings().Concat(wb.Diagnostics), d => d.Code == "SR268").Message;
        int within = said.IndexOf("how many within one of them", StringComparison.Ordinal), each = said.IndexOf("how many each of some groups has", StringComparison.Ordinal), kinds = said.IndexOf("of how many kinds", StringComparison.Ordinal);
        Assert.True(within > 0 && within < each && each < kinds, said);
    }
}
