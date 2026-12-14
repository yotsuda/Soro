namespace Soro.Tests;

/// <summary>
/// The small things the trials of measurements found (Soro-Lab F0038, r44 and r45): a `warn` counted apart from the
/// checks, the picture of a chart taken out of the page taken away, every solve solved when none is named, a function
/// of another language said what to write instead and the functions there are said once, a mark that reads a column
/// that cannot be calculated not said again, a claim that holds written out without its ✓, the claims counted when
/// no page was asked for, the advice of no page for one who stops to ask, and several values asked at once.
/// </summary>
public class SmallThingsOfMeasuringTests
{
    [Fact]
    public void A_warn_is_counted_apart_from_the_checks()
    {
        var wb = new Workbook("value a = 1\ncheck a = 1\ncheck \"two\" a = 2\nwarn \"big\" a > 5\nwarn a < 5\n", TestDirs.New());
        var said = TextReport.Findings(wb);
        Assert.Contains("checks: 1 of 2 hold; warns: 1 of 2 hold", said);
        // (No warn: as it was.)
        Assert.Contains("checks: 1 of 1 hold\n", TextReport.Findings(new Workbook("value a = 1\ncheck a = 1\n", TestDirs.New())).ReplaceLineEndings("\n"));
    }

    const string Charted = """
        table t
          key 月
          col 月 : text
          col n : int
          - 1月, 3
          - 2月, 5

        chart 一つ目 from t
        chart 二つ目 from t

        page 報告
          ```md
          {{ 一つ目 }}

          {{ 二つ目 }}
          ```
        """;

    [Fact]
    public void The_picture_of_a_chart_the_page_quotes_no_more_is_taken_away()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "b.soro");
        TabExport.Painter painter = _ => ([1, 2, 3], "<svg/>");
        var first = TabExport.Write(new Workbook(Charted, dir), book, "報告", painter: painter);
        Assert.Null(first.Error);
        string folder = Path.ChangeExtension(first.Path!, null) + ".files";
        Assert.True(File.Exists(Path.Combine(folder, "二つ目.png")));
        // (A picture there that Soro did not write stays.)
        File.WriteAllText(Path.Combine(folder, "mine.png"), "mine");

        var second = TabExport.Write(new Workbook(Charted.Replace("\n  \n  {{ 二つ目 }}", "").Replace("\n\n  {{ 二つ目 }}", ""), dir), book, "報告", painter: painter);
        Assert.Null(second.Error);
        Assert.True(File.Exists(Path.Combine(folder, "一つ目.png")));
        Assert.False(File.Exists(Path.Combine(folder, "二つ目.png")));
        Assert.False(File.Exists(Path.Combine(folder, "二つ目.svg")));
        Assert.True(File.Exists(Path.Combine(folder, "mine.png")));

        // (No chart quoted at all, and nothing else there: the folder goes too.)
        File.Delete(Path.Combine(folder, "mine.png"));
        var third = TabExport.Write(new Workbook(Charted.Replace("{{ 一つ目 }}", "none").Replace("{{ 二つ目 }}", "none"), dir), book, "報告", painter: painter);
        Assert.Null(third.Error);
        Assert.False(Directory.Exists(folder));
    }

    const string TwoSolves = "value a = 1\nvalue b = 1\n\nsolve s1\n  vary a\n  subject to\n    a * 3 = 6\n\nsolve s2\n  vary b\n  subject to\n    b + a = 10\n";

    [Fact]
    public void A_book_of_two_solves_asked_without_a_name_solves_both_in_turn()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "s.soro");
        File.WriteAllText(book, TwoSolves);
        var (result, report) = Solver.SolveFile(book);
        Assert.True(result.Solved, report);
        Assert.Contains("The book has 2 solves", report);
        // (The second on the book as the first left it: a is 2, so b is 8.)
        string written = File.ReadAllText(book);
        Assert.Contains("value a = 2", written);
        Assert.Contains("value b = 8", written);
        Assert.Contains("The book is written with these values.", report);

        // (Two that vary one value: refused, the names said.)
        File.WriteAllText(book, TwoSolves.Replace("vary b", "vary a"));
        var (shared, said) = Solver.SolveFile(book);
        Assert.Equal("wrong", shared.Status);
        Assert.Contains("both vary a", said);
        Assert.Contains("value b = 1", File.ReadAllText(book));
    }

    [Fact]
    public void A_later_solve_that_undoes_an_earlier_one_is_said()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "s.soro");
        // (s2 varies b, and s1's condition reads b: what s1 found does not hold after s2.)
        File.WriteAllText(book, "value a = 1\nvalue b = 1\n\nsolve s1\n  vary a\n  subject to\n    a + b = 4\n\nsolve s2\n  vary b\n  subject to\n    b * 2 = 10\n");
        var (_, report) = Solver.SolveFile(book, write: false);
        Assert.Contains("! solve s1 does not hold any more", report);
        Assert.Contains("Not written (asked to show only)", report);
    }

    [Theory]
    [InlineData("power(2, 3)", "a power is written a ^ b")]
    [InlineData("log(100)", "log10(x)")]
    [InlineData("average(1, 2)", "avg(")]
    [InlineData("countif(1)", "count(TABLE where CONDITION)")]
    [InlineData("slope(1, 2)", "fit NAME from TABLE")]
    [InlineData("sqtr(4)", "did you mean sqrt?")]
    public void A_function_that_is_not_one_says_what_to_write(string formula, string says)
    {
        var wb = new Workbook($"value x = {formula}\n", TestDirs.New());
        var finding = Assert.Single(wb.Diagnostics, d => d.Code == "SR216");
        Assert.Contains(says, finding.Message);
    }

    [Fact]
    public void The_functions_there_are_are_said_once_in_an_answer()
    {
        var wb = new Workbook("value x = sqx(1)\nvalue y = sqx(2)\nvalue z = sqx(3)\n", TestDirs.New());
        var said = TextReport.Findings(wb);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(said, "functions: if, round"));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(said, @"\(functions: as above\)"));
        // (Of another language's function: what to write, and no fix to a name near it, `lower` for `power`.)
        var power = Assert.Single(new Workbook("value x = power(2, 3)\n", TestDirs.New()).Diagnostics, d => d.Code == "SR216");
        Assert.DoesNotContain(power.Fixes, f => f.Title.Contains("lower"));
    }

    [Fact]
    public void A_mark_that_reads_a_column_that_cannot_be_calculated_leaves_it_to_the_column()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "p.csv"), "長さ,t1,t2\n20,a,b\n30,c,d\n");
        var wb = new Workbook("table 振り子 from p.csv\n  col 差12 = abs(t1 - t2)\n  mark 差12 > 1\n", dir);
        var errors = wb.Diagnostics.Where(d => d.Severity == Severity.Error).ToList();
        var one = Assert.Single(errors);
        Assert.Equal(2, one.Line);
        Assert.Equal("差12", one.Column);
    }

    [Fact]
    public void A_claim_that_holds_is_written_out_without_its_mark()
    {
        var wb = new Workbook("value a = 3\n\npage 報告\n  ```md\n  a is small {{ check a < 5 }} and it is {{ check a = 3 show }}; not {{ check a > 5 }}.\n  ```\n", TestDirs.New());
        var page = wb.Decl.Pages[0];
        // (The preview keeps them.)
        Assert.Contains("✓", wb.Embed(page.Texts[0].Text));
        string written = CsvExport.Page(wb, page);
        Assert.DoesNotContain("✓", written);
        Assert.Contains("a is small and it is 3;", written);
        Assert.Contains("✗", written);
        // (What does not hold is among the findings still.)
        Assert.Contains(wb.QuoteFindings(), d => d.Code == "SR264");
    }

    [Fact]
    public void The_claims_of_a_page_are_counted_when_no_page_was_asked_for()
    {
        var wb = new Workbook("value a = 3\n\npage 報告\n  ```md\n  {{ check a < 5 }} {{ check a > 5 }}\n  ```\n", TestDirs.New());
        Assert.Equal((1, 2), wb.Claims());
    }

    [Fact]
    public void Several_values_are_asked_with_commas_between_them()
    {
        var wb = new Workbook("value a = 2.5\nvalue b = a * 3\n", TestDirs.New());
        string said = wb.Query("a, text(b, \"0.000\")");
        Assert.Contains("=> 2.5", said);
        Assert.Contains("=> \"7.500\"", said);
        Assert.Null(Workbook.Unreadable("a, text(b, \"0.000\")"));
        // (Digits on both sides of a comma are no list: a number written with a comma, which a formula does not read.)
        Assert.StartsWith("cannot read", wb.Query("1,000 * 2"));
        Assert.NotNull(Workbook.Unreadable("1,000 * 2"));
    }
}
