using System.Text;

namespace Soro.Tests;

/// <summary>A pivot laid out as an outline stays one when it is filtered in its preview: rows are left out, and what stands over them is of the rows shown.</summary>
public class OutlineFilterTests
{
    const string Sales = "region,product,kind,amount\nEast,pen,new,100\nEast,pen,old,50\nEast,ink,new,300\nWest,pen,new,20\nWest,cap,old,7\nNorth,ink,old,1000\n";

    const string Book = """
        table sales from "sales.csv"
          col amount : USD
        pivot byPlace from sales
          rows region, product
          across kind
          cell sum(amount)
          col all = sum(amount)
          col share = sum(amount) / sum(sales.amount)
          total cell, all
        unit USD
        """;

    static (Workbook Book, TableData Pivot) Calc()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "sales.csv"), Sales, new UTF8Encoding(false));
        var wb = new Workbook(Book, dir);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        return (wb, wb.FindTable("byPlace")!);
    }

    static string Row(Workbook wb, TableData t, int r) => string.Join("|", t.Shown.Select(c => wb.Format(wb.GetCell(t, r, c))));

    [Fact]
    public void Rows_the_filter_does_not_hold_for_are_left_out_and_what_stands_over_the_rest_is_of_them()
    {
        var (wb, pivot) = Calc();
        Assert.Equal([3, 3], wb.Levels(pivot));                 // three regions, three products: nine rows, some of nothing
        int all = pivot.Shown.ToList().FindIndex(c => c.Name == "all");

        // The products that sold for 100 USD or more.
        var look = wb.Outline(pivot, [new ColumnFilter(all, ">=100", null)])!;
        var shown = Enumerable.Range(0, pivot.RowCount).Except(look.Hidden).Select(r => Row(wb, pivot, r)).ToList();
        Assert.Equal(["East|pen|100 USD|50 USD|150 USD|0.1016", "East|ink|300 USD|0 USD|300 USD|0.2031", "North|ink|0 USD|1,000 USD|1,000 USD|0.67705"], shown);
        // The totals: of the rows shown (West's 27 USD are not in them).
        Assert.Equal("1,450 USD", wb.Format(look.Totals["all"]));
        Assert.Equal("400 USD", wb.Format(look.Totals["new"]));

        // A region: what the rows shown under it come to. East keeps both its products; North its one.
        var whole = wb.Coarser(pivot, 1)!;
        string Over(int r) => wb.CoarserShown(pivot, 1, look, r) is var (t, at) ? string.Join("|", new[] { "region", "new", "old", "all" }.Select(n => wb.Format(wb.GetCell(t, at, t.Find(n)!)))) : "(nothing shown under it)";
        var regions = Enumerable.Range(0, whole.RowCount).ToDictionary(r => wb.Format(wb.GetCell(whole, r, whole.Columns[0])), Over);
        Assert.Equal("East|400 USD|50 USD|450 USD", regions["East"]);
        Assert.Equal("North|0 USD|1,000 USD|1,000 USD", regions["North"]);
        Assert.Equal("(nothing shown under it)", regions["West"]);

        // Filtered by a name: East's pen and West's pen; a region is then its pens only.
        var pens = wb.Outline(pivot, [new ColumnFilter(1, "=pen", null)])!;
        Assert.Equal(["East|pen|100 USD|50 USD|150 USD|0.1016", "West|pen|20 USD|0 USD|20 USD|0.01354"], Enumerable.Range(0, pivot.RowCount).Except(pens.Hidden).Select(r => Row(wb, pivot, r)));
        Assert.Equal("170 USD", wb.Format(pens.Totals["all"]));
        var east = wb.CoarserShown(pivot, 1, pens, Enumerable.Range(0, whole.RowCount).First(r => wb.Format(wb.GetCell(whole, r, whole.Columns[0])) == "East"))!.Value;
        Assert.Equal("150 USD", wb.Format(wb.GetCell(east.Over, east.Row, east.Over.Find("all")!)));
    }

    // (A reader put the name of the file, of 93,000 different values, into the columns of a pivot in its preview: the
    // server worked on it for minutes, and no book was calculated meanwhile.)
    [Fact]
    public void A_column_of_very_many_values_is_not_spread_into_columns()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "files.csv"), "file,kind,lines\n" + string.Concat(Enumerable.Range(0, 60_000).Select(i => $"f{i}.txt,k{i % 3},{i % 97}\n")));
        var started = System.Diagnostics.Stopwatch.StartNew();
        var wb = new Workbook("table files from \"files.csv\"\npivot byKind from files\n  rows kind\n  across file\n  cell sum(lines)\n", dir);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR224" && d.Message.Contains("would have 60,000 columns") && d.Message.Contains("Put it in `rows`"));
        // (Alone it takes half a second; beside the other tests, up to 12. What it guards against took minutes.)
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(30), $"it took {started.Elapsed.TotalSeconds:N1} s to say so");
        // As many as can be read are spread.
        var few = new Workbook("table files from \"files.csv\"\npivot byLines from files\n  rows kind\n  across lines\n  cell count()\n", dir);
        Assert.DoesNotContain(few.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(1 + 97, few.FindTable("byLines")!.Sayable.Count());
    }

    [Fact]
    public void The_screen_is_given_the_outline_with_the_rows_left_out()
    {
        var (wb, pivot) = Calc();
        int all = pivot.Shown.ToList().FindIndex(c => c.Name == "all");
        var filter = new TableFilter(pivot.RowCount, [new ColumnFilter(all, ">=100", null)], null, false);
        var look = wb.Outline(pivot, filter.Filters)!;
        var model = BookModel.Build(wb, outlined: t => t == pivot ? (look, filter) : null).Tables.Single(t => t.Name == "byPlace");
        Assert.True(model.Pivot);
        Assert.Equal([3, 3], model.Levels);
        Assert.Equal(9, model.RowCount);
        Assert.Equal(6, model.Hollow!.Length);
        Assert.Same(filter, model.Filter);
        Assert.Equal("1,450 USD", model.Totals![model.Columns.FindIndex(c => c.Name == "all")]);
        // A pivot of one `rows` column is no outline: filtered, it is some of its rows, as any table.
        Assert.Null(wb.Outline(wb.FindTable("sales")!, []));
    }
}
