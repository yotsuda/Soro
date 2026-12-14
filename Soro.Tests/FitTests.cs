using Soro.Charts;

namespace Soro.Tests;

/// <summary>
/// `fit NAME from TABLE`: the straight line nearest the rows of a table, read by its name (`NAME.slope`, `NAME.at(x)`,
/// `NAME.xAt(y)`), with the units of what it is made of; a line for each value of a column (`by`); what is said where
/// there is no line, and where one is asked beyond its points. Soro-Lab F0026, DESIGN.md §11.188.
/// </summary>
public class FitTests
{
    // Four points whose line is worked out by hand: slope 1.9, intercept 0; what is left over is 0.1, 0.2, -0.7, 0.4.
    const string Points = """
        table 点
          col x : m
          col y : s
          col w : number
          col 群 : text
          - 1, 2, 1, a
          - 2, 4, 1, a
          - 3, 5, 1, a
          - 4, 8, 1, a

        fit 線 from 点
          y y
          x x


        """;

    static Workbook Book(string text) => new(text, TestDirs.New());

    static Value V(Workbook wb, string name) => wb.Values.First(v => v.Name == name).Value;

    static void Near(double expected, Value v, string? unit = null)
    {
        var n = Assert.IsType<NumberValue>(v);
        Assert.Equal(expected, (double)n.N, 5);
        if (unit != null) Assert.Equal(unit, n.Unit.ToString());
    }

    static string Values(params string[] parts) => string.Concat(parts.Select((p, i) => $"value v{i} = {p}\n"));

    [Fact]
    public void The_line_nearest_the_points_with_the_units_of_what_it_is_made_of()
    {
        var wb = Book(Points + Values("線.slope", "線.intercept", "線.r", "線.r2", "線.n", "線.skipped", "線.slopeError", "線.interceptError", "線.at(3m)", "線.xAt(3.8s)", "線.xMin", "線.xMax"));
        Assert.Empty(wb.Diagnostics);
        Near(1.9, V(wb, "v0"), "s/m");
        Near(0, V(wb, "v1"), "s");
        Near(0.981156, V(wb, "v2"), "");
        Near(0.962667, V(wb, "v3"), "");
        Near(4, V(wb, "v4"));
        Near(0, V(wb, "v5"));
        Near(0.264575, V(wb, "v6"), "s/m");
        Near(0.724569, V(wb, "v7"), "s");
        Near(5.7, V(wb, "v8"), "s");
        Near(2, V(wb, "v9"), "m");
        Near(1, V(wb, "v10"), "m");
        Near(4, V(wb, "v11"), "m");
        var fit = Assert.Single(wb.Fits);
        Assert.Equal(("線", "点", "y", "x"), (fit.Name, fit.Source, fit.Y, fit.X));
        Assert.Equal("y = 1.9 s/m × x + 0 s (r = 0.9812, n = 4)", wb.Format(new FitValue("線", -1)));
    }

    [Fact]
    public void What_a_measurement_is_calculated_from_comes_out_in_its_unit()
    {
        // (A pendulum: the period squared against the length; g is 4π² over the slope, in m/s².)
        var wb = Book("table 測定\n  col L : m\n  col T : s\n  - 0.2, 0.8972\n  - 0.4, 1.2689\n  - 0.6, 1.5541\n  - 0.8, 1.7945\n\nfit 直線 from 測定\n  y T ^ 2\n  x L\n\nvalue g = 4 * pi() ^ 2 / 直線.slope\n");
        Assert.Empty(wb.Diagnostics);
        Assert.Equal("m/s²", ((NumberValue)V(wb, "g")).Unit.ToString());
        Assert.Equal(9.807, (double)((NumberValue)V(wb, "g")).N, 2);
    }

    [Fact]
    public void A_row_with_an_empty_cell_is_left_out_and_counted()
    {
        var wb = Book(Points.Replace("  - 4, 8, 1, a\n", "  - 4, 8, 1, a\n  - 5, , 1, a\n  - , 3, 1, a\n") + Values("線.slope", "線.n", "線.skipped") + "check 線.skipped = 0\n");
        Near(1.9, V(wb, "v0"));
        Near(4, V(wb, "v1"));
        Near(2, V(wb, "v2"));
        Assert.Contains("2 skipped", wb.Format(new FitValue("線", -1)));
        Assert.False(Assert.Single(wb.Checks).Passed);
    }

    [Fact]
    public void Through_the_origin_no_intercept_is_found()
    {
        var wb = Book(Points.Replace("  x x\n", "  x x\n  through origin\n") + Values("線.slope", "線.intercept", "線.slopeError", "線.interceptError", "線.at(0m)"));
        Assert.Empty(wb.Diagnostics);
        Near(1.9, V(wb, "v0"), "s/m");
        Near(0, V(wb, "v1"), "s");
        // (One number found, so one row fewer is left over: the root of 0.7 / 3 / 30.)
        Near(0.0881917, V(wb, "v2"));
        Near(0, V(wb, "v3"));
        Near(0, V(wb, "v4"));
        Assert.Equal("y = 1.9 s/m × x (r = 0.9812, n = 4)", wb.Format(new FitValue("線", -1)));
    }

    [Fact]
    public void Only_the_rows_a_where_keeps_and_each_by_its_weight()
    {
        // (Without the third point the others lie on a line but for the last: 2, 4, 8 at 1, 2, 4 is y = 2x exactly.)
        var kept = Book(Points.Replace("  x x\n", "  x x\n  where x != 3m\n") + Values("線.slope", "線.intercept", "線.r", "線.n"));
        Near(2, V(kept, "v0"));
        Near(0, V(kept, "v1"));
        Near(1, V(kept, "v2"));
        Near(3, V(kept, "v3"));
        // (The same weight on every row is no weight: the line and its errors are those of the rows counted alike.)
        var alike = Book(Points.Replace("  x x\n", "  x x\n  weight w * 7\n") + Values("線.slope", "線.slopeError", "線.interceptError"));
        Near(1.9, V(alike, "v0"));
        Near(0.264575, V(alike, "v1"));
        Near(0.724569, V(alike, "v2"));
        // (A row that counts a thousand times pulls the line to itself: through 3, 5 and the middle of the rest.)
        var heavy = Book(Points.Replace("- 3, 5, 1, a", "- 3, 5, 1000000, a") + Values("線.at(3m)").Replace("線", "重") + "fit 重 from 点\n  y y\n  x x\n  weight w\n");
        Near(5, V(heavy, "v0"));
        var none = Book(Points.Replace("- 3, 5, 1, a", "- 3, 5, 0, a").Replace("  x x\n", "  x x\n  weight w\n"));
        Assert.Contains(none.Diagnostics, d => d.Code == "SR304" && d.Message.Contains("a weight is more than 0"));
    }

    const string Two = """
        table 点
          col 装置 : text
          col x : number
          col y : number
          - A, 1, 2
          - A, 2, 4
          - A, 3, 6
          - B, 1, 3
          - B, 2, 6
          - B, 4, 12
          - C, 1, 1

        fit 別 from 点
          y y
          x x
          by 装置

        table 試料
          col 装置 : text
          col y : number
          col x = 別[装置].xAt(y)
          - A, 5
          - B, 6


        """;

    [Fact]
    public void A_line_for_each_value_of_a_column()
    {
        var wb = Book(Two + Values("別[\"A\"].slope", "別[\"B\"].slope", "別[\"B\"].n", "別[\"C\"].slope", "別[\"D\"].slope", "別.slope"));
        Near(2, V(wb, "v0"));
        Near(3, V(wb, "v1"));
        Near(3, V(wb, "v2"));
        Assert.Equal("SR308", Assert.IsType<ErrorValue>(V(wb, "v3")).Code);
        Assert.Equal("SR310", Assert.IsType<ErrorValue>(V(wb, "v4")).Code);
        Assert.Contains("say which, 別[<装置>].slope", Assert.IsType<ErrorValue>(V(wb, "v5")).Message);
        // (The value of the row's own column says which line: a sample read off the line of its own instrument.)
        var samples = wb.FindTable("試料")!;
        Near(2.5, wb.GetCell(samples, 0, samples.Find("x")!));
        Near(2, wb.GetCell(samples, 1, samples.Find("x")!));
        // (The values there is no line for are said together, once; what reads one of them is told why.)
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR308");
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.Contains("no line for 1 of the 3 values of 装置: C: one row has both", said.Message);
        Assert.Equal(3, Assert.Single(wb.Fits).Lines.Count);
    }

    [Theory]
    [InlineData("fit f from 点\n  y y\n", "SR110", "a fit needs `y` and `x` under it")]
    [InlineData("fit f from 無い\n  y y\n  x x\n", "SR201", "unknown table '無い'")]
    [InlineData("fit f from 点\n  y y\n  x x\n  by 無い\n", "SR201", "unknown column '無い'")]
    [InlineData("fit f from 点\n  y y\n  x x\n  where x = 1m\n", "SR308", "one row has both `x x` and `y y`: a line is of two points or more")]
    [InlineData("fit f from 点\n  y y\n  x x\n  where x > 9m\n", "SR308", "no row has both")]
    [InlineData("fit f from 点\n  y y\n  x w\n", "SR308", "`x w` is 1 on every row (4 of them)")]
    [InlineData("fit f from 点\n  y 群\n  x x\n", "SR303", "`y 群` is text row 1: a fit is of numbers")]
    [InlineData("fit f from 点\n  y if(x > 2m, y, x)\n  x x\n", "SR302", "one line is of one unit")]
    [InlineData("fit f from 点\n  y y\n  x x, w\n", "SR110", "a fit is a straight line against one `x`")]
    [InlineData("fit f from 点\n  y y\n  x x\n  through\n", "SR110", "write: through origin")]
    [InlineData("fit f from 点\n  y y\n  x x\n  kind line\n", "SR110", "unknown keyword 'kind' under fit (y, x, where, weight, through origin, by, note)")]
    [InlineData("fit 点 from 点\n  y y\n  x x\n", "SR203", "'点' names both a fit and a table")]
    [InlineData("fit 線 from 点\n  y y\n  x x\n", "SR202", "fit '線' is defined twice")]
    [InlineData("value v = 線.at(5)\n", "SR302", "線.at(…) takes a number in m (the fit's x, x), but '5' is a plain number")]
    [InlineData("value v = 線.xAt(5m)\n", "SR302", "線.xAt(…) takes a number in s (the fit's y, y)")]
    [InlineData("value v = 線.gradient\n", "SR209", "a fit has .slope, .intercept, .r, .r2, .n, .skipped, .slopeError, .interceptError, .xMin, .xMax, and .at(X)")]
    [InlineData("value v = 線[\"a\"].slope\n", "SR209", "'線' is one line, of all its rows")]
    [InlineData("value v = 線.slope(2)\n", "SR110", "'.slope(…)' is not something a name calculates")]
    [InlineData("value v = 線 + 1\n", "SR303", "the fit '線'")]
    public void What_is_no_line_is_said(string lines, string code, string says)
    {
        var wb = Book(Points + lines);
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Message.Contains(says));
    }

    // What a calibration is read for: the error of an x read off the line (of the spread of y, over the measurements
    // its mean is of, and of the line itself), and whether an x is among the points. Worked by hand: s = √(0.7 / 2),
    // ȳ = 4.75, Sxx = 5. Soro-Lab F0043.
    [Fact]
    public void The_error_of_an_x_read_off_the_line_and_whether_one_is_among_the_points()
    {
        var wb = Book(Points + Values("線.xAtError(3.8s)", "線.xAtError(3.8s, 3)", "線.inRange(2.5m)", "線.inRange(5m)", "線.inRange(線.xAt(9s))"));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Near(0.355019, V(wb, "v0"), "m");
        Near(0.247797, V(wb, "v1"), "m");
        Assert.Equal(BoolValue.True, V(wb, "v2"));
        Assert.Equal(BoolValue.False, V(wb, "v3"));
        Assert.Equal(BoolValue.False, V(wb, "v4"));
        // (Of two points nothing is left over to tell the spread: empty, as the slope's error is.)
        Assert.IsType<EmptyValue>(V(Book(Points.Replace("  x x\n", "  x x\n  where x <= 2m\n") + Values("線.xAtError(3s)")), "v0"));
        // (How many measurements is a whole number from 1; what is not is said.)
        Assert.Contains(Book(Points + Values("線.xAtError(3s, 0.5)")).Diagnostics, d => d.Code == "SR303" && d.Message.Contains("a whole number from 1"));
        Assert.Contains(Book(Points + Values("線.xAtError(3s, 2, 1)")).Diagnostics, d => d.Code == "SR110" && d.Message.Contains("NAME.xAtError(Y, M)"));
    }

    // A column of cm declared m: not changed into m (a declared unit is checked), but the factor to write is said, where the
    // prefixes say it. Soro-Lab F0040.
    [Theory]
    [InlineData("col 長さ : cm", "col L = 長さ : m", "write the factor, 長さ / 1cm * 0.01m")]
    [InlineData("col 長さ : mg", "col L = 長さ * 2 : g", "write the factor, (長さ * 2) / 1mg * 0.001g")]
    [InlineData("col 長さ : min", "col L = 長さ : s", "write the factor, 長さ / 1min * 60s")]
    [InlineData("col 長さ : km", "col L = 長さ : m", "write the factor, 長さ / 1km * 1000m")]
    [InlineData("col 長さ : 円", "col L = 長さ : 人日", "")]
    public void A_unit_declared_that_is_another_says_the_factor_to_write(string data, string column, string says)
    {
        var wb = Book($"table t\n  {data}\n  {column}\n  - 20\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR302");
        if (says.Length > 0) Assert.Contains(says, said.Message);
        else Assert.DoesNotContain("factor", said.Message);
        // (What it says to write is what is meant.)
        if (says.Length > 0 && !says.Contains("* 2"))
        {
            var written = Book($"table t\n  {data}\n  {column.Split('=')[0]}= {says[(says.IndexOf(", ") + 2)..]}{column[column.LastIndexOf(" :")..]}\n  - 20\n");
            Assert.DoesNotContain(written.Diagnostics, d => d.Severity == Severity.Error);
        }
    }

    [Fact]
    public void Two_points_have_a_line_and_no_error_to_tell()
    {
        var wb = Book(Points.Replace("  x x\n", "  x x\n  where x <= 2m\n") + Values("線.slope", "線.slopeError", "線.interceptError", "線.r") + "check 線.slopeError < 1s/m\n");
        Near(2, V(wb, "v0"));
        Assert.IsType<EmptyValue>(V(wb, "v1"));
        Assert.IsType<EmptyValue>(V(wb, "v2"));
        Near(1, V(wb, "v3"));
        // (What is not known is empty, and an empty cell is not zero: a claim about it is not held.)
        Assert.False(Assert.Single(wb.Checks).Passed);
    }

    [Fact]
    public void Asked_beyond_its_points_a_fit_is_said_to_be()
    {
        var wb = Book(Points + "table 試料\n  key 名\n  col 名 : text\n  col 秒 : s\n  col 長さ = 線.xAt(秒)\n  - 内, 4\n  - 外, 12\n  - もっと外, 20\n\nvalue 先 = 線.at(10m)\nvalue 中 = 線.at(2.5m)\n");
        var said = wb.Diagnostics.Where(d => d.Code == "SR309").ToList();
        Assert.Equal(2, said.Count);
        Assert.All(said, d => Assert.Equal(Severity.Warning, d.Severity));
        Assert.Contains(said, d => d.Message.StartsWith("'試料.長さ' asks a fit beyond its points on 2 of 3 rows: row '外' it asks at 6.3158 m, where the fit '線' is made of x from 1 m to 4 m."));
        Assert.Contains(said, d => d.Message.StartsWith("value '先' asks a fit beyond its points: it asks at 10 m"));
        // (The numbers are given all the same: the line is what was asked for.)
        Near(19, V(wb, "先"));
        // (Through the origin, the origin is one of its points.)
        var origin = Book(Points.Replace("  x x\n", "  x x\n  through origin\n") + "value 手前 = 線.at(0.5m)\nvalue 先 = 線.at(4.5m)\n");
        Assert.Contains("value '先'", Assert.Single(origin.Diagnostics, d => d.Code == "SR309").Message);
    }

    [Fact]
    public void A_scatter_draws_the_line_of_a_fit_through_its_points()
    {
        var wb = Book(Points + "chart 図 from 点\n  kind scatter\n  x x\n  y y\n  fit 線\n");
        Assert.Empty(wb.Diagnostics);
        var chart = Assert.Single(wb.Charts);
        Assert.Equal(["y", "線"], chart.Series.Select(s => s.Name));
        Assert.Equal(["線"], chart.Lined);
        Assert.Equal([1.9, 3.8, 5.7, 7.6], chart.Series[1].Values.Select(v => Math.Round(v!.Value, 6)));
        Assert.Contains("<path", ChartPicture.Draw(chart).Svg);
        // (A line for each value of the column the chart is split by.)
        var each = Book(Two + "chart 図 from 点\n  kind scatter\n  x x\n  y y\n  by 装置\n  fit 別\n");
        var split = Assert.Single(each.Charts);
        Assert.Equal(["A", "B", "C", "A (別)", "B (別)", "C (別)"], split.Series.Select(s => s.Name));
        Assert.Equal(["A (別)", "B (別)", "C (別)"], split.Lined);
        Assert.Equal([2, 4, 6, 8], split.Series[3].Values.Select(v => Math.Round(v!.Value, 6)));
        Assert.All(split.Series[5].Values, v => Assert.Null(v));
    }

    [Theory]
    [InlineData("  kind scatter\n  x x\n  y y\n  fit 無い\n", "SR201", "unknown fit '無い' under the chart '図' (fits: 線)")]
    [InlineData("  kind line\n  x x\n  y y\n  fit 線\n", "SR233", "`fit 線` is of a `kind scatter` over a column of numbers")]
    [InlineData("  kind scatter\n  x w\n  y y\n  fit 線\n", "SR233", "the fit '線' is of `x x` of '点', and the chart is over 'w' of '点'")]
    [InlineData("  kind scatter\n  x x\n  y y\n  fit\n", "SR110", "write: fit NAME")]
    public void A_line_that_cannot_be_drawn_is_said(string lines, string code, string says)
    {
        var wb = Book(Points + "chart 図 from 点\n" + lines);
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Message.Contains(says));
    }

    [Fact]
    public void A_fit_is_told_as_its_line_where_the_book_is_read_and_quoted()
    {
        var wb = Book(Points + "page 結果\n  ```md\n  線は {{ 線 }}、傾きは {{ 線.slope }}。\n  {{ check 線.r > 0.9 }}\n  ```\n");
        Assert.Empty(wb.Diagnostics);
        string read = TextReport.Render(wb);
        Assert.Contains("fit 線 from 点: y = 1.9 s/m × x + 0 s (r = 0.9812, n = 4)", read);
        Assert.Contains("  slope 1.9 s/m ± 0.2646 s/m, intercept 0 s ± 0.7246 s, x from 1 m to 4 m", read);
        Assert.Contains("線は y = 1.9 s/m × x + 0 s (r = 0.9812, n = 4)、傾きは 1.9 s/m。", read);
    }

    [Fact]
    public void A_fit_follows_the_rows_it_is_made_of_and_stays_when_they_do()
    {
        string book = Points + "value 傾き = 線.slope\nvalue 別のこと = 1\nchart 図 from 点\n  kind scatter\n  x x\n  y y\n  fit 線\n  title \"前\"\n";
        var dir = TestDirs.New();
        var before = new Workbook(book, dir);
        // (Another line of the book changed: the fit is the one made before, and so is what reads it.)
        var same = new Workbook(book.Replace("別のこと = 1", "別のこと = 2"), dir, previous: before);
        Assert.Same(before.Fits[0], same.Fits[0]);
        Assert.Same(before.Charts[0], same.Charts[0]);
        // (A row changed: the fit is made again, and the value and the chart that read it with it.)
        string changed = book.Replace("- 4, 8, 1, a", "- 4, 11, 1, a");
        var after = new Workbook(changed, dir, previous: same);
        var anew = new Workbook(changed, dir);
        Near(2.8, V(after, "傾き"));
        Assert.Equal(V(anew, "傾き"), V(after, "傾き"));
        Assert.Equal(anew.Charts[0].Series[1].Values, after.Charts[0].Series[1].Values);
        // (A line under the fit changed: made again. One taken out: the name is nobody's, and is said.)
        var origin = new Workbook(changed.Replace("  x x\n\n", "  x x\n  through origin\n\n"), dir, previous: after);
        Assert.Equal(0m, ((NumberValue)new Workbook(changed.Replace("  x x\n\n", "  x x\n  through origin\n\n") + "value 切片 = 線.intercept\n", dir, previous: origin).Values.Last().Value).N);
        var gone = new Workbook(changed.Replace("fit 線 from 点\n  y y\n  x x\n", ""), dir, previous: after);
        Assert.Contains(gone.Diagnostics, d => d.Code == "SR201" && d.Message.Contains("unknown name '線'"));
        var back = new Workbook(changed, dir, previous: gone);
        Assert.DoesNotContain(back.Diagnostics, d => d.Severity == Severity.Error);
        Near(2.8, V(back, "傾き"));
        // (What a chart says over itself is of what it is made from: a title changed is a chart made again.)
        var titled = new Workbook(changed.Replace("title \"前\"", "title \"後\""), dir, previous: back);
        Assert.Equal("後", titled.Charts[0].Title);
    }
}
