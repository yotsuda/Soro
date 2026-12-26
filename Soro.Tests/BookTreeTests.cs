using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// A book's text read into statements, each the same one in the next version when its text is: what is read of it is
/// not read again, and where it stands is the tree's (DESIGN.md §11). And a book made from the version before, which
/// calculates again only what reads what changed: nothing, when only its texts or its `mark at` lines did.
/// </summary>
public class BookTreeTests
{
    const string Book = """
        book "Costs"

        about
          # Costs of the month
          What was *spent*.

        value rate = 10%

        table items from "data.csv"
          about
            One row a purchase.
          key id
          col amount : 円
          col taxed = amount * (1 + rate)
          check amount > 0
          total amount

        mark at "data.csv:2"
        unit 円
        """;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "data.csv"), "id,kind,amount\na,tool,300\nb,server,1200\n", new UTF8Encoding(false));
        return dir;
    }

    [Fact]
    public void A_statement_whose_text_is_the_same_is_the_same_one_with_what_it_was_read_as()
    {
        var before = BookTree.Parse(Book);
        var after = BookTree.Parse("// a comment at the top\n\n" + Book.Replace("amount * (1 + rate)", "amount * (1 + rate) + 1"), before);
        var was = before.Book.Tables[0];
        var now = after.Book.Tables[0];
        // (Every line moved two down; one formula changed.)
        Assert.Same(was.At, now.At);
        Assert.Same(was.Cols[0], now.Cols[0]);
        Assert.NotSame(was.Cols[1], now.Cols[1]);
        Assert.Same(was.Checks[0], now.Checks[0]);
        Assert.Same(before.Book.Values[0], after.Book.Values[0]);
        Assert.Same(before.Book.Texts[0], after.Book.Texts[0]);
        // Where each stands is the tree's.
        Assert.Equal(before.LineOf(was.At) + 2, after.LineOf(now.At));
        Assert.Equal(before.LineOf(was.Cols[0].At) + 2, after.LineOf(now.Cols[0].At));
        Assert.Equal(0, after.LineOf(was.Cols[1].At));
    }

    [Fact]
    public void Two_lines_of_one_text_are_two_statements_of_a_tree()
    {
        var text = "table t\n  key k\n  - a\n  - a\n";
        var tree = BookTree.Parse(text, BookTree.Parse(text));
        var rows = tree.Book.Tables[0].Rows;
        Assert.NotSame(rows[0].At, rows[1].At);
        Assert.Equal([3, 4], rows.Select(r => tree.LineOf(r.At)));
    }

    [Fact]
    public void A_statement_let_go_and_written_again_is_the_one_it_was()
    {
        // (DESIGN.md §11.41: a formula changed and changed back is the column it was, not one read anew from the tree in between.)
        var first = BookTree.Parse(Book);
        var changed = BookTree.Parse(Book.Replace("amount * (1 + rate)", "amount * (2 + rate)"), first);
        var back = BookTree.Parse(Book, changed);
        Assert.NotSame(first.Book.Tables[0].Cols[1], changed.Book.Tables[0].Cols[1]);
        Assert.Same(first.Book.Tables[0].Cols[1], back.Book.Tables[0].Cols[1]);
        Assert.Equal(first.LineOf(first.Book.Tables[0].Cols[1].At), back.LineOf(back.Book.Tables[0].Cols[1].At));
    }

    [Fact]
    public void Lines_of_one_text_let_go_and_written_again_are_each_its_own_statement()
    {
        var text = "table t\n  key k\n  - a\n  - a\n";
        var first = BookTree.Parse(text);
        var back = BookTree.Parse(text, BookTree.Parse("table t\n  key k\n", first));
        var rows = back.Book.Tables[0].Rows;
        Assert.NotSame(rows[0].At, rows[1].At);
        Assert.Equal([3, 4], rows.Select(r => back.LineOf(r.At)));
        Assert.Equal(first.Book.Tables[0].Rows.Select(r => r.At).ToHashSet(), rows.Select(r => r.At).ToHashSet());
    }

    [Fact]
    public void A_statement_let_go_is_kept_only_a_while()
    {
        // (The last LetGo.Most of them: a burst of typing lets go a text at every letter.)
        var tree = BookTree.Parse("value x = 1\n");
        var gone = tree.Book.Values[0];
        tree = BookTree.Parse("value x = 2\n", tree);
        Assert.Same(gone, BookTree.Parse("value x = 1\n", tree).Book.Values[0]);
        for (int i = 0; i < LetGo.Most + 1; i++) tree = BookTree.Parse($"value x = {i + 3}\n", tree);
        Assert.NotSame(gone, BookTree.Parse("value x = 1\n", tree).Book.Values[0]);
    }

    [Fact]
    public void What_cannot_be_read_is_said_at_its_line_also_in_a_text()
    {
        var tree = BookTree.Parse("value x = 1\n\ntable t from \"data.csv\"\n  about\n    fine\n   fewer\n");
        var said = Assert.Single(tree.Diagnostics);
        Assert.Equal((6, "SR112"), (said.Line, said.Code));
        Assert.Contains("is indented 3 spaces: a text is indented two spaces further than its `about` line", said.Message);
    }

    [Theory]
    [InlineData("a word in a text", "What was *spent*.", "What was *spent* this month.")]
    [InlineData("a line in a text", "What was *spent*.", "What was *spent*.\nAnd more.\n")]
    [InlineData("a line in a table's text", "  One row a purchase.", "  One row a purchase.\n  Two lines now.")]
    [InlineData("a row marked", "mark at \"data.csv:2\"", "mark at \"data.csv:2\", \"data.csv:3\"")]
    [InlineData("a row marked at the top", "book \"Costs\"", "mark at \"data.csv:3\"\nbook \"Costs\"")]
    [InlineData("a check less", "  check amount > 0\n", "")]
    public void A_book_whose_text_changed_only_in_what_nothing_calculates_calculates_nothing_again(string what, string from, string to)
    {
        var dir = Dir();
        var before = new Workbook(Book, dir);
        var text = Book.Replace(from, to);
        var after = Equivalence.Next(before, text);
        Assert.Equal(text, after.Text);
        Assert.Empty(Equivalence.Remade(before, after));
        Equivalence.Same(new Workbook(text, dir), after, what);
    }

    [Theory]
    [InlineData("a formula", "amount * (1 + rate)", "amount * (2 + rate)", "CellsKey { Table = items, Column = taxed }")]
    [InlineData("a value", "rate = 10%", "rate = 8%", "ValueKey { Name = rate }")]
    // (A text put at the margin between a table and its lines: they are under the table no more.)
    [InlineData("a text between a table and its lines", "  key id", "about\n  now\n  key id", "RowsKey { Table = items }")]
    public void A_book_whose_text_changed_in_what_it_calculates_calculates_that_again(string what, string from, string to, string remade)
    {
        var dir = Dir();
        var before = new Workbook(Book, dir);
        var text = Book.Replace(from, to);
        var after = Equivalence.Next(before, text);
        Assert.Contains(remade, Equivalence.Remade(before, after));
        Equivalence.Same(new Workbook(text, dir), after, what);
    }

    [Fact]
    public void A_book_made_from_the_version_before_is_the_book_calculated_from_nothing()
    {
        var dir = Dir();
        var before = new Workbook(Book, dir);
        foreach (var text in new[] { "// top\n" + Book, Book.Replace("10%", "20%"), Book + "\n  col more = taxed * 2\n" })
            Equivalence.Same(new Workbook(text, dir), new Workbook(text, dir, previous: before), text[..20]);
    }
}
