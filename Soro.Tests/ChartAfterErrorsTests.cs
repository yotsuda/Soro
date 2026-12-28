namespace Soro.Tests;

/// <summary>
/// A chart of `y *` whose table has no column of numbers because its columns are in error says nothing of its own
/// (DESIGN.md §11.534): `col amount = qty * price + qty` was SR302 at its line and, with it, "SR233 'monthly' has no
/// column of numbers for `y *` to draw" at the chart of a pivot of its sums; the second is what the first leaves.
/// </summary>
public class ChartAfterErrorsTests
{
    static Workbook Book(string amount, string total = "sum(amount)") => new($"""
        unit 円

        table items
          key id
          col id : int
          col qty : int
          col price : 円
          col amount = {amount}
          - 1, 2, 100
          - 2, 3, 200

        pivot byId from items
          rows id
          col total = {total}

        chart drawn from byId
          kind bar
          y *
        """, TestDirs.New());

    [Fact]
    public void A_chart_of_every_column_says_nothing_where_the_columns_are_in_error()
    {
        var wb = Book("qty * price + qty");
        _ = wb.Charts;
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR302");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR233");
        Assert.Empty(wb.Charts);
    }

    // The same chart of the same pivot, its column right: drawn. And of a pivot with no column of numbers and none in
    // error, it says so, as it did.
    [Fact]
    public void It_is_drawn_where_they_are_right_and_says_so_where_there_are_none()
    {
        var right = Book("qty * price");
        Assert.Single(right.Charts);
        Assert.DoesNotContain(right.Diagnostics, d => d.Severity == Severity.Error);

        var none = Book("qty * price", "first(amount) > 0円");
        _ = none.Charts;
        Assert.Contains(none.Diagnostics, d => d.Code == "SR233" && d.Message.Contains("no column of numbers for `y *`"));
    }
}
