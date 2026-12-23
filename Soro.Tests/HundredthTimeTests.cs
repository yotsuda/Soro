using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// The 100th trial (DESIGN.md §11.390): a product's setup logs. A question with `this`, or of another table in its
/// condition, is not refused before the book is asked; a claim that fails says the question that lists its rows; a check
/// is given a name without a label; a length a page types is that of the check it says by name.
/// </summary>
public class HundredthTimeTests
{
    const string Read = "table logs from \"*.log\"\n  format \"{時刻:datetime yyyy-MM-dd HH:mm:ss.fff} {発信}: {内容}\"\n  col 元 = file()\n  subset 検査 where 発信 = \"X\"\n";
    const string Pivoted = "\npivot 実行 from logs\n  rows 元\n  col 最初 = min(時刻)\n  col 拒否数 = count(where 内容 = \"denied\")\n";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-12-01 10:00:00.000 X: check\n2026-12-01 10:00:00.500 Y: done\n2026-12-01 10:01:00.000 X: check\n2026-12-01 10:02:00.000 X: check\n");
        File.WriteAllText(Path.Combine(dir, "b.log"), "2026-12-01 10:03:00.000 X: check\n2026-12-01 10:03:00.200 Y: done\n2026-12-01 10:03:00.300 Y: denied\n");
        return dir;
    }

    // r100: "'BITS確認' has no column 'this'", of a question whose formula a check of the book said and held.
    [Theory]
    [InlineData("検査 show 時刻, at where not any(logs where 内容 = \"done\" before this within 1s same 元)")]
    [InlineData("logs where any(logs where 内容 = \"done\" after this.時刻 within 1s same 元)")]
    [InlineData("logs where any(実行 where 拒否数 > 0)")]
    [InlineData("logs where any(実行 where 最初 = this.時刻 and 元 = this.元)")]
    [InlineData("logs show count() by 元 where any(実行 where 拒否数 > 0)")]
    [InlineData("logs where 時刻 > max(実行.最初)")]
    public void A_name_is_of_the_rows_it_is_read_of(string question) => Assert.Null(Workbook.UnknownNames(Read + Pivoted, question));

    [Theory]
    [InlineData("logs where any(検査 where 謎 = 1)", "'検査' has no column '謎'")]
    [InlineData("検査 where any(logs where 時刻 > this.謎)", "'検査' has no column '謎'")]
    [InlineData("logs where 拒否数 > 0", "'拒否数' is a column of '実行', made of 'logs': ask of it")]
    [InlineData("logs show max(謎) by 元", "'logs' has no column '謎'")]
    public void A_name_those_rows_have_not_is_said_before_the_files_are_read(string question, string said) =>
        Assert.Contains(said, Workbook.UnknownNames(Read + Pivoted, question));

    static string Failed(string formula) =>
        Assert.Single(new Workbook(Read + "mark 印 = first(logs)\ncheck " + formula + "\n", Dir()).Diagnostics, d => d.Code == "SR401").Message;

    [Theory]
    [InlineData("all(検査, any(logs where 内容 = \"done\" after this within 1s same 元))", 2)]
    [InlineData("all(logs where 発信 = \"X\", 内容 = \"done\")", 4)]
    [InlineData("all(logs where 発信 = \"X\" or 発信 = \"Y\", 内容 = \"done\" or 内容 = \"denied\")", 4)]
    [InlineData("all(logs where 発信 = \"X\" after 印, 内容 = \"done\")", 3)]
    [InlineData("all(logs after 印, 内容 = \"done\")", 4)]
    public void A_claim_that_fails_says_the_question_that_lists_its_rows(string formula, int rows)
    {
        string said = Failed(formula);
        // (Each with the rows beside it: that question in the brackets. DESIGN.md §11.409.)
        const string All = "; all of them, each with those beside it as `logs around (…) within 3 rows`: ";
        string question = said[(said.IndexOf(All, StringComparison.Ordinal) + All.Length)..];
        Assert.StartsWith($"{(formula.StartsWith("all(検査") ? "検査" : "logs")} where not (", question);
        var wb = new Workbook(Read + "mark 印 = first(logs)\n", Dir());
        Assert.Null(Workbook.Unreadable(question));
        Assert.Null(Workbook.UnknownNames(Read + "mark 印 = first(logs)\n", question));
        Assert.Equal($"{rows}", wb.Query($"count({question})").Split("=> ")[^1].Split('\n')[0].Trim());
    }

    // One row is said already, by where it is.
    [Fact]
    public void Of_one_row_no_question_is_said() => Assert.DoesNotContain("all of them", Failed("all(logs, 内容 != \"denied\")"));

    [Fact]
    public void A_check_has_a_name_without_a_label()
    {
        var wb = new Workbook(Read + "check 拒否は一度 count(logs where 内容 = \"denied\") = 1\ncheck 必ず済む all(検査, 内容 = \"done\")\nwarn 無し not any(logs where 内容 = \"zzz\")\n", Dir());
        Assert.Equal(["拒否は一度", "必ず済む", "無し"], wb.Checks.Select(c => c.Decl.Name));
        Assert.All(wb.Checks, c => Assert.Null(c.Decl.Label));
        Assert.Equal("✓", wb.Embed("{{ check 拒否は一度 }}").Trim());
        Assert.Equal("拒否は一度 ✓", wb.Embed("{{ check 拒否は一度 show label }}").Trim());
        Assert.StartsWith("check 必ず済む (`all(検査, 内容 = \"done\")`) does not hold", Assert.Single(wb.Diagnostics, d => d.Code == "SR401").Message);
        // Written in the page, it is told where it goes.
        Assert.Contains("a line of the book, at the margin: check 新しい count(logs) = 1", wb.Embed("{{ check 新しい count(logs) = 1 }}"));
    }

    // What reads as a formula is one, as it was.
    [Theory]
    [InlineData("n - 1 = 0")]
    [InlineData("n in (1, 2)")]
    [InlineData("n is not empty")]
    [InlineData("n = 1 and n < 2")]
    [InlineData("not any(logs where 内容 = \"zzz\")")]
    [InlineData("n")]
    public void A_formula_is_no_name(string formula) => Assert.Null(BookParser.NameAlone(formula));

    // `check 売上 合計 > 3`, an operator left out, would hold by the name of a value.
    [Theory]
    [InlineData("value 売上 = 1\nvalue 合計 = 5\ncheck 売上 合計 > 3\n", "is a value")]
    [InlineData("table t\n  key 名\n  col 名 : text\n  col 額 : int\n  - a, 1\n  check 額 1 = 1\n", "is a column of 't'")]
    [InlineData("table t\n  key 名\n  col 名 : text\n  - a\ncheck t count(t) = 1\n", "is a table")]
    public void A_name_of_the_book_is_no_name_of_a_check_alone(string book, string said)
    {
        var wb = new Workbook(book, TestDirs.New());
        Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Error && d.Code == "SR111" && d.Message.Contains(said) && d.Message.Contains("\"LABEL\""));
    }

    // The window of a check the page says by its name is the page's, as one written in the page is (§11.279).
    [Fact]
    public void A_length_of_the_check_a_page_says_is_not_said_to_be_typed()
    {
        static IEnumerable<Diagnostic> Of(string window, string page) =>
            new Workbook(Read + $"check 直後 all(実行, any(logs where 内容 = \"done\" around this.最初 within {window} same 元))\n" + Pivoted + "\npage 所見\n  " + page + "\n", Dir()).Diagnostics.Where(d => d.Code == "SR270");
        Assert.Empty(Of("1s", "どれも 1 秒以内に済む {{ check 直後 }}。"));
        // The check says another length now, or the page does not say the check.
        Assert.Single(Of("2s", "どれも 1 秒以内に済む {{ check 直後 }}。"));
        Assert.Single(Of("1s", "どれも 1 秒以内に済む。"));
    }
}
