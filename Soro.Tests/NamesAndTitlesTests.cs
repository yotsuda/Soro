using Soro;
using Xunit;

namespace Soro.Tests;

/// <summary>
/// A test, a scenario and a page are asked for by a name and shown by words: `test NAME "WORDS"`, `scenario NAME
/// "LABEL"`, `page NAME "TITLE"`; and a page says on its line what is written out with it, `attach sources,
/// evidence`. DESIGN.md §11.491.
/// </summary>
public class NamesAndTitlesTests
{
    static string Errors(Workbook wb) => string.Join("\n", Variants.All(wb).Where(d => d.Severity == Severity.Error).Select(d => d.Message));

    const string Values = "value sales = 1000\nvalue rate = 0.6\nvalue profit = sales * (1 - rate)\n\n";

    [Fact]
    public void A_test_is_asked_for_by_its_name_and_shown_by_its_words()
    {
        var wb = new Workbook(Values + "test plan \"the profit as planned\"\n  given sales = 2000\n  expect profit = 800\n\ntest bare\n  expect profit = 400\n", TestDirs.New());
        Assert.Equal("", Errors(wb));
        Assert.Equal([("plan", "the profit as planned", "the profit as planned"), ("bare", null, "bare")], wb.Decl.Tests.Select(t => (t.Name, t.Title, t.Shown)));
        // (The book as the test has it, by the name: the words may be put right and it is the same test.)
        Assert.Contains("=> 800", Variants.BookOf(wb, "plan").Book!.Explain("profit"));
        Assert.Contains("it has: plan, bare", Variants.BookOf(wb, "the profit as planned").Wrong);
        var report = TextReport.Render(wb, 5);
        Assert.Contains("✓ the profit as planned", report);
        Assert.Contains("✓ bare", report);
        // (One that fails is said by its name, which a line of the book has.)
        var failing = new Workbook(Values + "test plan \"the profit as planned\"\n  expect profit = 1\n", TestDirs.New());
        Assert.Contains("test 'plan' fails: expected `profit = 1`", Errors(failing));
    }

    [Theory]
    [InlineData("test the profit as planned\n", "a test has a name, and what it tests in quotes after it: test NAME \"the profit as planned\"")]
    [InlineData("test \"the profit\"\n", "a test has a name: test NAME, or test NAME \"WORDS\" (what it tests)")]
    [InlineData("test 2rows \"two rows\"\n", "'2rows' is not a name")]
    [InlineData("test plan \"the profit\" again\n", "test plan \"the profit again\"")]
    [InlineData("test plan \"the profit\n", "the quotes of the words are not closed")]
    [InlineData("test plan \"\"\n", "the quotes after the name hold what it tests")]
    [InlineData("scenario good times\n", "after a scenario's name stands its label in quotes, and nothing more: scenario good \"times\"")]
    [InlineData("scenario\n", "a scenario has a name: scenario NAME, or scenario NAME \"LABEL\" (what its column is headed)")]
    [InlineData("scenario good\n  given sales = 1\ntest good\n  expect profit = 1\n", "'good' is the name of a scenario already")]
    [InlineData("test t\n  expect profit = 400\ntest t\n  expect profit = 400\n", "'t' is the name of a test already")]
    public void A_head_that_is_not_written_so_is_said_with_how_it_is(string lines, string says) =>
        Assert.Contains(says, string.Join("\n", new Workbook(Values + lines, TestDirs.New()).Diagnostics.Select(d => d.Message)));

    [Fact]
    public void A_scenario_is_headed_by_its_label_and_asked_for_by_its_name()
    {
        var wb = new Workbook(Values + "scenario good \"sales up 20%\"\n  given sales = 1200\n\nscenario bad\n  given sales = 800\n", TestDirs.New());
        Assert.Equal("", Errors(wb));
        Assert.Equal(["value", "as written", "sales up 20%", "bad"], Variants.Compared(wb)!.Columns);
        Assert.Contains("=> 480", Variants.BookOf(wb, "good").Book!.Explain("profit"));
    }

    const string Page = "table items\n  key id\n  col price : int\n  - a, 100\n  - b, 250\n\nmark dear = first(items where price > 200)\n\n";

    [Fact]
    public void A_page_says_its_title_and_what_is_written_out_with_it()
    {
        var dir = TestDirs.New();
        string book = Page + "page findings \"What we found\" attach sources, evidence\n  The sum is {{ sum(items.price) }}.\n\npage plain\n  Nothing more.\n";
        var wb = new Workbook(book, dir);
        Assert.Equal("", Errors(wb));
        Assert.Equal([("findings", "What we found", true, true), ("plain", null, false, false)], wb.Decl.Pages.Select(p => (p.Name, p.Title, p.Sources, p.Evidence)));
        // (The preview's tab: by its title, asked for by its name.)
        Assert.Equal([("findings", "What we found"), ("plain", null)], BookModel.Build(wb).Pages!.Select(p => (p.Name, p.Title)));
        // (Written out, whoever does it and whatever is asked for: with what the page says.)
        string path = Path.Combine(dir, "book.soro");
        var written = TabExport.Write(wb, path, "findings");
        Assert.Null(written.Error);
        Assert.Contains("The sum is 350[^1].", written.Markdown);
        Assert.Contains("## Evidence", written.Markdown);
        var other = TabExport.Write(wb, path, "plain");
        Assert.DoesNotContain("## Evidence", other.Markdown);
        // (For this once, asked for: beside what the page says.)
        Assert.Contains("## Evidence", TabExport.Write(wb, path, "plain", overwrite: true, evidence: true).Markdown);
        // (As HTML: called by its title.)
        var html = TabExport.Write(wb, path, "findings", Path.Combine(dir, "out.html"));
        Assert.Null(html.Error);
        Assert.Contains("<title>What we found</title>", File.ReadAllText(Path.Combine(dir, "out.html")));
        // (One of the two alone, and a title alone.)
        var one = new Workbook(Page + "page a attach evidence\n  x\npage b \"B\"\n  y\n", dir);
        Assert.Equal([(false, true, null), (false, false, "B")], one.Decl.Pages.Select(p => (p.Sources, p.Evidence, p.Title)));
    }

    [Theory]
    [InlineData("page findings our findings\n  x\n", "after a page's name stands its title in quotes: page findings \"our findings\"")]
    [InlineData("page findings attach\n  x\n", "page NAME attach sources, evidence")]
    [InlineData("page findings attach charts\n  x\n", "page NAME attach sources, evidence")]
    [InlineData("page findings attach sources, sources\n  x\n", "page NAME attach sources, evidence")]
    [InlineData("page findings \"\" attach sources\n  x\n", "the quotes after the name hold what its tab is called")]
    public void A_page_head_that_is_not_written_so_is_said(string lines, string says) =>
        Assert.Contains(says, string.Join("\n", new Workbook(Page + lines, TestDirs.New()).Diagnostics.Select(d => d.Message)));

    [Fact]
    public void A_pie_says_what_is_below_nothing_and_has_no_slice()
    {
        const string table = "table parts\n  key part\n  col n : int\n  - a, 5\n  - b, -2\n  - c, 0\n  - d, -1\n\n";
        var wb = new Workbook(table + "chart whole from parts\n  kind pie\n  y n\n", TestDirs.New());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR233");
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.Contains("the pie 'whole' has no slice for what is below 0: 2 of 'n' (b: -2, …)", said.Message);
        Assert.Single(wb.Charts);
        // (A part of 0 is a part of nothing: no word of it. Nothing over 0 at all is said.)
        Assert.DoesNotContain(new Workbook("table parts\n  key part\n  col n : int\n  - a, 5\n  - c, 0\n\nchart whole from parts\n  kind pie\n  y n\n", TestDirs.New()).Diagnostics, d => d.Code == "SR233");
        Assert.Contains(new Workbook("table parts\n  key part\n  col n : int\n  - a, 0\n  - c, 0\n\nchart whole from parts\n  kind pie\n  y n\n", TestDirs.New()).Diagnostics, d => d.Code == "SR233" && d.Message.Contains("has nothing to draw"));
        // (Bars show what is below 0: nothing to say.)
        Assert.DoesNotContain(new Workbook(table + "chart whole from parts\n  kind bar\n  y n\n", TestDirs.New()).Diagnostics, d => d.Code == "SR233");
    }

    [Fact]
    public void A_page_with_a_title_is_edited_by_its_name()
    {
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "book.soro");
        Assert.True(BookWriter.Propose(path, Page + "page findings \"What we found\" attach evidence\n  # Findings\n\n  ## 1. First\n\n  One.\n", null).Written);
        var (written, message) = BookWriter.Propose(path, null, [new TextEdit("", "## 1. First\n\nOne, and {{ count(items) }} items.", Block: "page findings ## 1.")]);
        Assert.True(written, message);
        Assert.Contains("page findings \"What we found\" attach evidence\n  # Findings\n\n  ## 1. First\n\n  One, and {{ count(items) }} items.", File.ReadAllText(path).Replace("\r\n", "\n"));
    }
}
