using System.Text;

namespace Soro.Tests;

/// <summary>The rows the number a quote of a page came to is of: pressed in the preview, they open under it (DESIGN.md §11.475).</summary>
public class RowsOfQuoteTests
{
    const string Csv = "id,kind,amount\na,tool,300\nb,server,1200\nc,tool,700\nd,tool,50\n";

    const string Book = """
        table m from "data.csv"
          key id
          subset big where amount > 500

        value tools = count(m where kind = "tool")
        mark firstBig = first(big)

        pivot byKind from m
          rows kind
          col total = sum(amount)

        page p
          Big ones: {{ count(big) }} of {{ count(m) }}, a share of {{ count(big) / count(m) }}.

          {{ m where amount > 500 }}
        """;

    static Workbook Calc()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "data.csv"), Csv, new UTF8Encoding(false));
        var wb = new Workbook(Book, dir);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        return wb;
    }

    static string? Told(Workbook wb, string quote) =>
        wb.RowsOfQuote(quote) is var (table, rows, said) ? $"{table.Name} [{string.Join(",", rows)}] {said}" : null;

    [Fact]
    public void The_rows_an_aggregate_went_over_are_those_its_condition_keeps()
    {
        var wb = Calc();
        Assert.Equal("m [1,2] count(m where amount > 500)", Told(wb, "count(m where amount > 500)"));
        Assert.Equal("m [0,2,3] sum(m.amount where kind = \"tool\")", Told(wb, "sum(m.amount where kind = \"tool\")"));
        Assert.Equal("m [0,1,2,3] count(m)", Told(wb, "count(m)"));
        // (Of a pivot's rows as of any table's.)
        Assert.Equal("byKind [1] count(byKind where total > 1100)", Told(wb, "count(byKind where total > 1100)"));
    }

    [Fact]
    public void A_subsets_rows_are_told_as_rows_of_its_table()
    {
        var wb = Calc();
        Assert.Equal("m [1,2] count(big)", Told(wb, "count(big)"));
        Assert.Equal("m [2] count(big where kind = \"tool\")", Told(wb, "count(big where kind = \"tool\")"));
    }

    [Fact]
    public void A_value_and_a_mark_are_told_by_what_they_are_worked_out_of()
    {
        var wb = Calc();
        Assert.Equal("m [0,2,3] count(m where kind = \"tool\")", Told(wb, "tools"));
        Assert.Equal("m [1] first(big)", Told(wb, "firstBig.amount"));
        Assert.Equal("m [1] first(big)", Told(wb, "first(big).id"));
    }

    [Fact]
    public void A_claim_is_told_by_the_side_that_counts()
    {
        var wb = Calc();
        Assert.Equal("m [] count(m where amount > 5000)", Told(wb, "check count(m where amount > 5000) = 0"));
        Assert.Equal("m [1,2] count(big)", Told(wb, "check count(big) >= 2 show \"enough\""));
    }

    [Fact]
    public void What_is_of_no_one_set_of_rows_is_not_told()
    {
        var wb = Calc();
        Assert.Null(Told(wb, "count(big) / count(m)"));
        Assert.Null(Told(wb, "m where amount > 500"));
        Assert.Null(Told(wb, "1 + 2"));
        Assert.Null(Told(wb, "count(nothing)"));
    }

    [Fact]
    public void A_text_says_which_of_its_quotes_have_rows_to_tell()
    {
        var wb = Calc();
        var spans = wb.SpansOf(wb.Decl.Pages.Single().Texts.Single().Text)!;
        // count(big), count(m): 2. The share (two aggregates) and the rows quoted: 1.
        Assert.Equal([2, 2, 1, 1], spans.Select(s => s[7]));
    }
}
