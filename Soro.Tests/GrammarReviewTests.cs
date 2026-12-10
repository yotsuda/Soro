using Soro.Syntax;

namespace Soro.Tests;

/// <summary>The grammar made one (DESIGN.md §11.91 and after): each word that said a thing otherwise, refused with how to write it now.</summary>
public class GrammarReviewTests
{
    static string Refusal(string book)
    {
        var said = new List<Diagnostic>();
        BookParser.Parse(book, said);
        return Assert.Single(said, d => d.Severity == Severity.Error).Message;
    }

    [Fact]
    public void A_pivot_spreads_a_column_across_as_a_view_does_and_cols_is_told_so()
    {
        var wb = new Workbook("table t\n  key id\n  col kind : text\n  col n : int\n  - a, x, 1\n  - b, y, 2\n\npivot p from t\n  rows kind\n  across id\n  cell sum(n)\n", Path.GetTempPath());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.NotNull(wb.FindTable("p")!.Find("a"));
        Assert.Equal("a pivot spreads a column across, as a view does: across id",
            Refusal("table t\n  key id\n\npivot p from t\n  rows kind\n  cols id\n  cell count()\n"));
        Assert.Contains("belongs under pivot or view", Refusal("table t\n  key id\n  across id\n"));
    }

    [Fact]
    public void A_length_of_time_is_made_from_a_text_by_the_name_of_its_type_and_span_is_told_so()
    {
        var wb = new Workbook("value a = 1\n", Path.GetTempPath());
        Assert.Contains("=> 0:00:02.500", wb.Query("timespan(\"2.5s\")"));
        Assert.Contains("by the name of its type: timespan(\"2.5s\")", wb.Query("span(\"2.5s\")"));
    }
}
