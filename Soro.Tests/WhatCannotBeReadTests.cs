namespace Soro.Tests;

/// <summary>What cannot be read is said by what it is, and a formula at the place its reading stopped (DESIGN.md §11.223).</summary>
public class WhatCannotBeReadTests
{
    static Diagnostic Error(string book) => Assert.Single(new Workbook(book, TestDirs.New()).Diagnostics, d => d.Severity == Severity.Error);

    // (Where the finding stands on its line: the text from From to To.)
    static string Marked(string book, Diagnostic d) => book.Replace("\r\n", "\n").Split('\n')[d.Line - 1][d.From..d.To];

    [Theory]
    [InlineData("value a = 1 +\n", "+")]                       // (Ends too early: the last letter of the formula.)
    [InlineData("value a = (1 + 2\n", "2")]
    [InlineData("value a = 1 2\n", "2")]
    [InlineData("value a = 1 ; 2\n", ";")]
    [InlineData("value a = \"open\n", "\"open")]
    [InlineData("value a = 2027-02-30\n", "2027-02-30")]
    [InlineData("table t\n  key a\n  col b = a a\n  - x\n", "a")]
    public void A_formula_that_cannot_be_read_is_SR111_at_the_place_it_stopped(string book, string marked)
    {
        var d = Error(book);
        Assert.Equal("SR111", d.Code);
        Assert.True(d.From >= 0, d.ToString());
        Assert.Equal(marked, Marked(book, d));
        Assert.Contains($"line {d.Line} col {d.From + 1}", d.ToString());
    }

    [Fact]
    public void The_place_is_of_the_formula_on_the_line_not_a_same_letter_before_it()
    {
        const string book = "table t\n  key a\n  col b = a a\n  - x\n";
        var d = Error(book);
        Assert.Equal(12, d.From);   // (`  col b = a a`: the second `a` after `=`, not the name of the column.)
    }

    [Fact]
    public void A_formula_wrong_as_a_whole_is_SR111_of_the_whole_line()
    {
        var d = Error("value a = 1 && 2\n");
        Assert.Equal("SR111", d.Code);
        Assert.Contains("write `and`", d.Message);
    }

    [Fact]
    public void The_words_of_a_line_with_no_one_word_wrong_are_SR110_of_the_whole_line()
    {
        var d = Error("table t\n  key a\n  top many\n  - x\n");
        Assert.Equal(("SR110", -1, -1), (d.Code, d.From, d.To));
        Assert.DoesNotContain(" col ", d.ToString());
    }

    [Theory]
    [InlineData("table t\n  key 長さ(cm)\n", "長さ(cm)")]
    [InlineData("table t\n  key a\n  col b : int\n  show b, 2y\n  - x, 1\nunit y\n", "2y")]
    [InlineData("table t\n  key a\n  sort a sideways\n  - x\n", "a sideways")]
    [InlineData("table t\n  key a\n  size 3\n  - x\n", "size")]
    [InlineData("tabel t\n", "tabel")]
    public void A_word_of_the_line_said_wrong_is_SR110_at_that_word(string book, string marked)
    {
        var d = Error(book);
        Assert.Equal("SR110", d.Code);
        Assert.True(d.From >= 0, d.ToString());
        Assert.Equal(marked, Marked(book, d));
    }

    [Fact]
    public void A_keyword_is_placed_at_itself_though_it_is_written_again_after()
    {
        const string book = "table t\n  key a\n  size size\n  - x\n";
        var d = Error(book);
        Assert.Equal((2, 6), (d.From, d.To));
    }

    [Fact]
    public void A_text_is_SR112()
    {
        Assert.Equal("SR112", Error("about\n").Code);
        Assert.Equal("SR112", Error("book \"b\"\n  about\n    words\n").Code);
    }

    [Fact]
    public void A_statement_read_again_says_the_same_place()
    {
        // (A line the next version keeps is not read again: what was wrong with it is said of it as before.)
        var dir = TestDirs.New();
        var wb = new Workbook("value a = 1 +\nvalue b = 2\n", dir);
        var again = new Workbook("value a = 1 +\nvalue b = 3\n", dir, previous: wb);
        var d = Assert.Single(again.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(("SR111", 12), (d.Code, d.From));
    }

    [Fact]
    public void The_model_gives_the_place_from_one()
    {
        var wb = new Workbook("value a = 1 +\n", TestDirs.New());
        var f = Assert.Single(BookModel.Build(wb, 5).Findings, f => f.Severity == "error");
        Assert.Equal((13, 14), (f.Col, f.EndCol));
    }
}
