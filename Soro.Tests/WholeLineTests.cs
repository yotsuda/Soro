using Soro.Syntax;

namespace Soro.Tests;

/// <summary>A line under a table that cannot be read is no part of the book: not the names on it up to the one that is wrong (DESIGN.md §11.222).</summary>
public class WholeLineTests
{
    static (BookDecl Book, List<Diagnostic> Said) Read(string text)
    {
        var said = new List<Diagnostic>();
        return (BookParser.Parse(text, said), said);
    }

    static TableDecl Table(BookDecl book, string name) => book.Tables.Single(t => t.Name == name);

    [Fact]
    public void A_sort_a_mask_a_hide_and_a_show_that_cannot_be_read_take_none_of_their_names()
    {
        var (book, said) = Read("table t\n  key a\n  col b : int\n  sort a, b sideways\n  mask a, \n  hide a, 1x\n  show b, 2y\n  - x, 1\nunit x\nunit y\n");
        Assert.Equal(4, said.Count(d => d.Severity == Severity.Error));
        var t = Table(book, "t");
        Assert.Empty(t.Sort);
        Assert.Null(t.SortAt);
        Assert.Empty(t.Masked);
        Assert.Empty(t.Hide);
        Assert.Empty(t.Show);
    }

    [Fact]
    public void A_mask_of_secrets_and_a_name_that_is_wrong_masks_nothing()
    {
        var (book, said) = Read("table t\n  key a\n  mask secrets, 1x\n  - x\nunit x\n");
        Assert.Single(said, d => d.Severity == Severity.Error);
        Assert.False(Table(book, "t").MaskSecrets);
    }

    [Fact]
    public void Rows_of_a_pivot_that_cannot_be_read_add_no_row_and_no_column_to_the_source()
    {
        var (book, said) = Read("table t\n  key a\n  col n : int\n  - x, 1\n\npivot p from t\n  rows d = a every day, 1x\n  col c = count()\nunit x\n");
        Assert.Single(said, d => d.Severity == Severity.Error);
        var p = Table(book, "p");
        Assert.Empty(p.PivotRows);
        Assert.Empty(p.PivotRowsMade);
        Assert.Empty(p.PivotEvery);
        Assert.DoesNotContain(Table(book, "t").Cols, c => c.Name == "d");
    }

    [Fact]
    public void Places_said_twice_on_one_line_take_neither()
    {
        var (book, said) = Read("table t\n  key a\n  col n : number\n  places n 2, n 3\n  - x, 1\n");
        Assert.Contains(said, d => d.Message.Contains("is said once"));
        Assert.Empty(Table(book, "t").Digits);
    }

    [Fact]
    public void A_vary_that_cannot_be_read_varies_nothing()
    {
        var (book, said) = Read("value a = 1\nvalue b = 2\n\nsolve s\n  vary a, b : real\n  minimize a + b\nunit real\n");
        Assert.Contains(said, d => d.Message.Contains("only `: int`"));
        Assert.Empty(book.Solves.Single().Vary);
    }
}
