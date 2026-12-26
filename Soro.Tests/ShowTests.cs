namespace Soro.Tests;

/// <summary>A view lays a table out across one of its key columns; a chart is columns of a table as bars or lines.</summary>
public class ShowTests
{
    const string Book = """
        table 月次
          key 月, 科目
          col 予算 : 円
          col 実績 : 円
          col 差 = 実績 - 予算
          - 2027-02, 外注費, 500000, 450000
          - 2027-01, 外注費, 500000, 540000
          - 2027-01, 通信費, 30000, 28600
          - 2027-03, 通信費, 30000,

        pivot 科目別 from 月次
          rows 科目
          col 実績計 = sum(実績 ?? 0円)
          col 予算計 = sum(予算)
        unit 円

        """;

    static Workbook Calc(string more) => new(Book + more, ".");
    // (The book with its lines ended by \n alone, whatever the file of this test was checked out with: a line is put
    // into it by its text. On a Windows runner the file comes with \r\n, and the line was not found.)
    static string Lines => Book.Replace("\r\n", "\n");

    [Fact]
    public void A_view_puts_the_values_of_a_key_column_across_and_some_columns_under_each()
    {
        var wb = Calc("view 月別 from 月次\n  across 月\n  show 実績, 差\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error && !d.Message.Contains("empty"));
        var view = Assert.Single(wb.Views);
        // The months in order of time (not as they come); the rows by what is left of the key, as they come.
        Assert.Equal(["科目", "2027-01 実績", "2027-01 差", "2027-02 実績", "2027-02 差", "2027-03 実績", "2027-03 差"], view.Columns);
        Assert.Equal(1, view.KeyColumns);
        Assert.Equal([false, true, true, true, true, true, true], view.Right);
        Assert.Equal(["外注費", "540,000 円", "40,000 円", "450,000 円", "-50,000 円", "", ""], view.Rows[0]);
        // A month the row has nothing for is empty; a cell that is empty in the table is empty here.
        Assert.Equal("28,600 円", view.Rows[1][1]);
        Assert.Equal(("", ""), (view.Rows[1][3], view.Rows[1][4]));
        Assert.Equal("", view.Rows[1][5]);

        // One column shown: the value across is the whole name.
        var one = Assert.Single(Calc("view 予算表 from 月次\n  across 科目\n  show 予算\n").Views);
        Assert.Equal(["月", "外注費", "通信費"], one.Columns);
        Assert.Equal(3, one.Rows.Count);
    }

    [Fact]
    public void A_chart_is_columns_of_a_table_over_its_rows_or_split_by_a_column()
    {
        var wb = Calc("chart 科目ごと from 科目別\n  kind bar\n  y 実績計, 予算計\n\nchart 推移 from 月次\n  kind line\n  y 実績\n  by 科目\n");
        Assert.Equal(2, wb.Charts.Count);

        // Over the rows: the key along the bottom, a series for each column.
        var bars = wb.Charts[0];
        Assert.Equal(("bar", "科目", "円"), (bars.Kind, bars.X, bars.Unit));
        Assert.Equal(["外注費", "通信費"], bars.Categories);
        Assert.Equal(["実績計", "予算計"], bars.Series.Select(s => s.Name));
        Assert.Equal([990000, 28600], bars.Series[0].Values);
        Assert.Equal([1000000, 60000], bars.Series[1].Values);

        // Split by a column: what is left of the key along the bottom, a series for each of its values; no number where there is none.
        var lines = wb.Charts[1];
        Assert.Equal(("line", "月"), (lines.Kind, lines.X));
        Assert.Equal(["2027-02", "2027-01", "2027-03"], lines.Categories);
        Assert.Equal(["外注費", "通信費"], lines.Series.Select(s => s.Name));
        Assert.Equal([450000, 540000, null], lines.Series[0].Values);
        Assert.Equal([null, 28600, null], lines.Series[1].Values);

        // In the report, a chart is its numbers: what a reader of the picture sees, in words.
        var report = TextReport.Render(wb);
        Assert.Contains("chart 科目ごと: bar, 2 series over 2 科目 from 科目別 (円)", report);
        Assert.Contains("chart 推移: line, 2 series over 3 月 from 月次 (円)", report);
        // And the model for the screen carries both.
        var model = BookModel.Build(wb);
        Assert.Equal(["科目ごと", "推移"], model.Charts.Select(c => c.Name));
    }

    [Theory]
    [InlineData("view 月別 from 月次\n  show 実績\n", "SR110", "needs `across")]
    [InlineData("view 月別 from 月次\n  across 予算\n  show 実績\n", "SR230", "is not one of two or more key columns")]
    [InlineData("view 月別 from 科目別\n  across 科目\n  show 実績計\n", "SR230", "is not one of two or more key columns")]
    [InlineData("view 月別 from 月次\n  across 月\n  show 売上\n", "SR201", "unknown column '売上'")]
    [InlineData("view 月別 from どこか\n  across 月\n  show 実績\n", "SR201", "unknown table 'どこか'")]
    [InlineData("view 月次 from 月次\n  across 月\n  show 実績\n", "SR203", "used twice")]
    [InlineData("chart 図 from 月次\n  kind pie\n  y 実績, 予算\n", "SR233", "a pie is of one column")]
    [InlineData("chart 図 from 月次\n  kind pie\n  y 実績\n  by 科目\n", "SR233", "and no `by`")]
    [InlineData("chart 図 from 月次\n  kind line\n  y 実績, 予算\n  by 科目\n", "SR231", "draws one column")]
    [InlineData("view 月別 月次\n", "SR110", "write: view NAME from TABLE")]
    public void What_cannot_be_shown_is_said_with_what_to_write(string more, string code, string says)
    {
        var wb = Calc(more);
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Message.Contains(says));
        Assert.Empty(wb.Views);
        Assert.Empty(wb.Charts);
    }

    [Fact]
    public void A_chart_of_a_sorted_pivot_draws_its_rows_in_the_order_the_pivot_lists_them()
    {
        // (Its bars stood in the order of its groups, while its grid listed them largest first.)
        var wb = Calc("pivot 大きい順 from 月次\n  rows 科目\n  col 実績計 = sum(実績 ?? 0円)\n  sort 実績計\n\n"
            + "chart 順 from 大きい順\n  kind bar\n  y 実績計\n\npivot 上位 from 月次\n  rows 科目\n  col 実績計 = sum(実績 ?? 0円)\n  sort 実績計 desc\n  top 1\n\n"
            + "chart 一つ from 上位\n  kind pie\n  y 実績計\n");
        Assert.Equal(["通信費", "外注費"], wb.Charts[0].Categories);
        Assert.Equal([28600, 990000], wb.Charts[0].Series[0].Values);
        // `top`: only what the pivot lists.
        Assert.Equal(["外注費"], wb.Charts[1].Categories);
    }

    [Fact]
    public void A_chart_says_its_columns_or_every_one_of_numbers_and_a_kind_alone_is_said_as_two_lines()
    {
        // (`y *`: as a pivot of counts is drawn whole; its keys go along the bottom. Said, not what is left when
        // nothing is: DESIGN.md §11.491, and §11.114 before it.)
        var wb = Calc("chart 図 from 月次\n  kind bar\n  y *\n");
        var chart = Assert.Single(wb.Charts);
        Assert.Contains("実績", chart.Series.Select(s => s.Name));
        Assert.DoesNotContain(chart.Series, s => s.Name is "月" or "科目");
        // (Neither said: refused, with the columns there are to name.)
        var bare = Calc("chart 図 from 月次\n");
        Assert.Empty(bare.Charts);
        Assert.Contains(bare.Diagnostics, d => d.Code == "SR233" && d.Severity == Severity.Error && d.Message.Contains("the chart '図' says what it draws, on a line under it: `kind bar` (or barh, stack, hist, line, area, scatter, pie)"));
        Assert.Contains(bare.Diagnostics, d => d.Code == "SR233" && d.Message.Contains("the chart '図' names the columns it draws, on a line under it: `y ") && d.Message.Contains("実績") && d.Message.Contains("or `y *`, every column of numbers it shows"));
        Assert.Contains(Calc("chart 図 from 月次\n  kind bar\n  y *, 実績\n").Diagnostics, d => d.Message.Contains("`y *` stands alone"));
        Assert.Contains(Calc("chart 図 from 月次\n  kind bar\n  bar 実績\n").Diagnostics, d => d.Code == "SR110" && d.Message.Contains("the kind and the columns are two lines under a chart: `kind bar`, then `y 実績`"));
    }

    [Fact]
    public void A_line_that_cannot_be_read_is_said_and_the_rest_of_the_chart_stands()
    {
        var wb = Calc("chart 図 from 月次\n  kind bar\n  y 実績\n  size 予算\n");
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("unknown keyword 'size'"));
        Assert.Equal("bar", Assert.Single(wb.Charts).Kind);
    }

    [Fact]
    public void A_chart_of_more_rows_than_can_be_told_apart_draws_the_first_and_says_so()
    {
        var rows = string.Concat(Enumerable.Range(0, 800).Select(i => $"  - k{i}, {i}\n"));
        var wb = new Workbook("table 多い\n  key 名前\n  col 数 : int\n" + rows + "\nchart 図 from 多い\n  kind bar\n  y 数\n", ".");
        Assert.Equal(Workbook.MostCategories, Assert.Single(wb.Charts).Categories.Count);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR901" && d.Message.Contains("800"));
    }

    [Theory]
    [InlineData("show 月, 実績", "月, 実績")]
    [InlineData("show 実*, 月", "実績, 月")]                               // a pattern: every column whose name is like it, as the table has them
    [InlineData("show *績, 予*", "実績, 予算")]
    [InlineData("show 科目, *", "科目, 月, 予算, 実績, 差")]                // * alone: all the others
    [InlineData("show *, 月", "科目, 予算, 実績, 差, 月")]                  // a column named by its name keeps the place of its name
    [InlineData("show 差, *, 科目", "差, 月, 予算, 実績, 科目")]
    [InlineData("hide 予*", "月, 科目, 実績, 差")]                           // the others, as the table has them
    [InlineData("hide 予*, *績", "月, 科目, 差")]
    [InlineData("show 差, *\n  hide 月*, 予*", "差, 科目, 実績")]            // both: what is hidden is taken from what would be shown
    public void A_table_shows_the_columns_named_and_those_like_a_pattern(string line, string shown)
    {
        var wb = new Workbook(Lines.Replace("  col 差 = 実績 - 予算\n", "  col 差 = 実績 - 予算\n  " + line + "\n"), ".");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code is "SR205" or "SR110");
        Assert.Equal(shown, string.Join(", ", wb.FindTable("月次")!.Shown.Select(c => c.Name)));
        // Every column is still there to calculate with.
        Assert.Equal(5, wb.FindTable("月次")!.Columns.Count);
    }

    // A column with a line of its own is not shown by that line, `hidden col`; `hide` by its name is refused, as is
    // `show` of one that line hides (DESIGN.md §11.335).
    [Fact]
    public void A_column_of_the_book_is_not_shown_by_its_own_line()
    {
        var wb = new Workbook(Lines.Replace("  col 予算 : 円\n", "  hidden col 予算 : 円\n"), ".");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code is "SR205" or "SR110");
        Assert.Equal("月, 科目, 実績, 差", string.Join(", ", wb.FindTable("月次")!.Shown.Select(c => c.Name)));
        Assert.Equal(5, wb.FindTable("月次")!.Columns.Count);
        var named = new Workbook(Lines.Replace("  col 差 = 実績 - 予算\n", "  col 差 = 実績 - 予算\n  hide 予算\n"), ".");
        Assert.Contains(named.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("`hidden col 予算 …` in place of `col 予算 …`"));
        var shown = new Workbook(Lines.Replace("  col 予算 : 円\n", "  hidden col 予算 : 円\n").Replace("  col 差 = 実績 - 予算\n", "  col 差 = 実績 - 予算\n  show 月, 予算\n"), ".");
        Assert.Contains(shown.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("is named in `show`"));
        Assert.Contains(new Workbook(Lines.Replace("  col 差 = 実績 - 予算\n", "  col 差 = 実績 - 予算\n  hide 差 = 1\n"), ".").Diagnostics,
            d => d.Code == "SR110" && d.Message.Contains("`hidden col 差 = 1`"));
    }

    [Fact]
    public void A_pattern_that_no_column_is_like_is_said()
    {
        var wb = new Workbook(Lines.Replace("  col 差 = 実績 - 予算\n", "  col 差 = 実績 - 予算\n  show 月, 売*\n"), ".");
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR205" && d.Message.Contains("no column of '月次' has a name like '売*'"));
        Assert.Equal(["月"], wb.FindTable("月次")!.Shown.Select(c => c.Name));
        // To hide what is not there is a mistake too; to hide every column is to show none, which is not done.
        var hidden = new Workbook(Lines.Replace("  col 差 = 実績 - 予算\n", "  col 差 = 実績 - 予算\n  hide 売上, 月\n"), ".");
        Assert.Contains(hidden.Diagnostics, d => d.Code == "SR205" && d.Message.Contains("'月次' has no column '売上' to hide"));
        Assert.Equal(["科目", "予算", "実績", "差"], hidden.FindTable("月次")!.Shown.Select(c => c.Name));
        var none = new Workbook(Lines.Replace("  col 差 = 実績 - 予算\n", "  col 差 = 実績 - 予算\n  hide *\n"), ".");
        Assert.Contains(none.Diagnostics, d => d.Code == "SR205" && d.Message.Contains("shows no column"));
        Assert.Equal(5, none.FindTable("月次")!.Shown.Count);
    }
}
