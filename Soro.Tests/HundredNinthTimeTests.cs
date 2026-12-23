namespace Soro.Tests;

/// <summary>
/// The 109th trial (DESIGN.md §11.403): a product's setup logs again. `only(X) = min(X)` is told as a claim of nothing;
/// an `all` that fails for the line written under the row in its very millisecond says the words that take it; a question
/// of rows after another is told as one; and a kind left out of what is left without a name is told.
/// </summary>
public class HundredNinthTimeTests
{
    // Each fail has its cause within the second: of 1 the line above it, of 2 and 3 the line under it (of its very time).
    static string Folder(string tail = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), ("""
            2026-12-01 10:00:00.100 Chk cause
            2026-12-01 10:00:00.200 Chk fail 1
            2026-12-01 10:05:00.300 Dl fail 2
            2026-12-01 10:05:00.300 Chk cause
            2026-12-01 10:09:00.300 Dl fail 3
            2026-12-01 10:09:00.300 Chk cause
            2026-12-01 10:20:00.000 Dl other
            """ + "\n" + tail).Replace("\r\n", "\n"));
        return dir;
    }

    const string Read = """
        table logs from "*.log"
          format "{時刻:datetime} {発信} {内容}"
          col 元 = file()
          subset 失敗 where 内容 has "fail"
          subset 原因 where 内容 has "cause"

        """;

    static Workbook Book(string more = "", string tail = "") => new(Read.Replace("\r\n", "\n") + more.Replace("\r\n", "\n"), Folder(tail));

    // (What a page quotes is worked out when the page is asked for.)
    static IReadOnlyList<Diagnostic> OfPage(Workbook wb)
    {
        wb.Claims();
        return wb.QuoteFindings();
    }

    [Theory]
    [InlineData("only(失敗.時刻.date) = min(失敗.時刻).date", "check countDistinct(失敗.時刻.date) = 1")]
    [InlineData("max(失敗.時刻.date) = only(失敗.時刻.date)", "check countDistinct(失敗.時刻.date) = 1")]
    [InlineData("only(logs.元 where 発信 = \"Dl\") = last(logs.元 where 発信 = \"Dl\")", "check countDistinct(logs.元 where 発信 = \"Dl\") = 1")]
    public void Only_held_against_the_least_of_the_same_is_no_claim(string claim, string instead)
    {
        var wb = Book($"\ncheck {claim}\n");
        Assert.Contains(instead, Assert.Single(wb.Diagnostics, d => d.Code == "SR275").Message);
        Assert.Contains(instead, Assert.Single(OfPage(Book($"\npage 所見\n  一日だけ {{{{ check {claim} }}}}。\n")), d => d.Code == "SR275").Message);
        Assert.Contains("a claim of nothing, SR275", wb.Query(claim));
        // What it says to write is a claim, and holds.
        Assert.DoesNotContain(Book($"\n{instead}\n").Diagnostics, d => d.Code is "SR275" or "SR401" || d.Severity == Severity.Error);
    }

    [Theory]
    [InlineData("only(失敗.時刻.date) = min(logs.時刻).date")]
    [InlineData("only(logs.元 where 発信 = \"Dl\") = min(logs.元)")]
    [InlineData("only(失敗.元) = \"a.log\"")]
    [InlineData("min(失敗.時刻).date = max(失敗.時刻).date")]
    public void Only_held_against_something_else_is_a_claim(string claim) =>
        Assert.DoesNotContain(Book($"\ncheck {claim}\n").Diagnostics, d => d.Code == "SR275");

    [Fact]
    public void A_line_of_the_very_time_under_the_row_is_said_with_the_words_that_take_it()
    {
        const string Claim = "all(失敗, any(原因 before this within 1s same 元))", Wider = "around this before 1s";
        var wb = Book($"\ncheck {Claim}\n");
        string check = Assert.Single(wb.Diagnostics, d => d.Code == "SR401").Message, page = Assert.Single(OfPage(Book($"\npage 所見\n  直前に原因 {{{{ check {Claim} }}}}。\n")), d => d.Code == "SR264").Message;
        foreach (var said in new[] { check, page, wb.Query(Claim) })
        {
            Assert.Contains("not so of 2 rows", said);
            Assert.Contains("each of them has such a row at its very time", said);
            Assert.Contains($"`{Wider}`", said);
        }
        Assert.Contains("=> true", wb.Query(Claim.Replace("before this within 1s", Wider)));
        // With the condition written in place, and `after`, whose line is above.
        Assert.Contains($"`{Wider}`", wb.Query("all(失敗, any(logs where 内容 has \"cause\" before this within 1s))"));
        Assert.Contains("`around this after 1s`", wb.Query("all(原因, any(失敗 after this within 1s same 元))"));
    }

    [Fact]
    public void Of_some_of_them_it_says_how_many_and_of_none_nothing()
    {
        Assert.Contains("2 of them have such a row", Book(tail: "2026-12-01 11:00:00.000 Dl fail 4\n").Query("all(失敗, any(原因 before this within 1s same 元))"));
        // No such row at that time; the row itself, which `around` would take; and a claim that holds.
        Assert.DoesNotContain("very time", Book().Query("all(失敗, any(logs where 内容 has \"nothing\" before this within 1s))"));
        Assert.DoesNotContain("very time", Book().Query("all(失敗, any(失敗 before this within 1s))"));
        Assert.DoesNotContain("very time", Book().Query("all(失敗, any(logs where 内容 has \"fail\" before this within 1s))"));
        Assert.DoesNotContain("very time", Book().Query("all(失敗, any(logs before this within 1s))"));
        Assert.DoesNotContain("very time", Book().Query("all(失敗, any(原因 before this within 10min))"));
    }

    [Theory]
    [InlineData("logs show 時刻, 元, 内容 where 発信 = \"Chk\" top 3, logs around first(失敗) before 3s after 1s", "'logs around first(失敗) before 3s after 1s' is a second question of rows")]
    [InlineData("logs show 時刻, 内容 where 発信 = \"Chk\", 失敗 where 発信 = \"Dl\"", "'失敗 where 発信 = \"Dl\"' is a second question of rows")]
    [InlineData("count(logs), logs show 時刻 top 2, 失敗 by 発信", "'失敗 by 発信' is a second question of rows")]
    [InlineData("logs where 発信 = \"Chk\", count(失敗)", "(`count(失敗), logs where 発信 = \"Chk\"`)")]
    [InlineData("logs show 時刻 top 2, count(失敗)", "(`count(失敗), logs show 時刻 top 2`)")]
    public void What_follows_a_question_that_has_ended_is_told_as_another(string asked, string said)
    {
        Assert.Contains(said, Book().Query(asked));
        // (Before the book is asked, nothing else is said of it.)
        Assert.Null(Workbook.Unreadable(asked));
        Assert.Null(Workbook.UnknownNames(Read, asked));
    }

    [Theory]
    [InlineData("logs where 発信 = \"Chk\" show 時刻, 失敗")]
    [InlineData("logs show count() where 発信 = \"Chk\" by 元, 失敗")]
    [InlineData("logs show 時刻 where 発信 = \"Chk\" sort 発信, 時刻 desc top 2")]
    [InlineData("count(logs), logs show 時刻, 失敗 where 発信 = \"Dl\" top 1")]
    public void A_comma_of_the_question_is_its_own(string asked)
    {
        string said = Book().Query(asked);
        Assert.DoesNotContain("second question", said);
        Assert.DoesNotContain("cannot", said);
        Assert.Contains("logs", said);
    }

    [Theory]
    [InlineData("not (失敗 or 原因) and 発信 != \"Dl\"", "`subset NAME where 発信 = \"Dl\"`")]
    [InlineData("not (失敗 or 原因 or 発信 = \"Dl\")", "`subset NAME where 発信 = \"Dl\"`")]
    [InlineData("not 失敗 and not 原因 and 内容 not has \"other\"", "`subset NAME where 内容 has \"other\"`")]
    public void A_kind_taken_out_without_a_name_is_told(string left, string name)
    {
        var said = Assert.Single(Book($"  subset 残り where {left}\n").Diagnostics, d => d.Code == "SR315");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains(name, said.Message);
        Assert.Contains("`not (失敗 or 原因 or NAME)`", said.Message);
    }

    [Theory]
    [InlineData("  subset 他 where 発信 = \"Dl\"\n  subset 残り where not (失敗 or 原因 or 他)\n")]
    [InlineData("  subset 残り where 時刻 > 2026-12-01 10:01:00 and 内容 is not empty and not (失敗 or 原因)\n")]
    [InlineData("  subset 残り where not 失敗 and 発信 != \"Dl\"\n")]
    [InlineData("  col 他 = 発信 = \"Dl\"\n  subset 残り where not (失敗 or 原因 or 他)\n")]
    public void Kinds_all_named_and_rows_only_narrowed_are_not(string subsets) =>
        Assert.DoesNotContain(Book(subsets).Diagnostics, d => d.Code == "SR315");
}
