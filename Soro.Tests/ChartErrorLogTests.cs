using System.Globalization;
using System.Text.RegularExpressions;
using Soro.Charts;

namespace Soro.Tests;

/// <summary>
/// `error COLUMN, …`: how far each value of `y` may be off, a bar through it; `xlog`, `ylog`: an axis in powers of ten.
/// Roadmap A3, DESIGN.md §11.243.
/// </summary>
public class ChartErrorLogTests
{
    const string Grams = """
        table 測定
          col 濃度 : number
          col 吸光度 : number
          col 誤差 : number
          col 組 : text
          - 1, 0.20, 0.02, A
          - 10, 0.41, 0.03, A
          - 100, 0.62, 0.05, B
          - 1000, 0.80, 0.04, B


        """;

    static Workbook BookOf(string lines, string table = Grams) => new(table + "chart 図 from 測定\n" + lines, TestDirs.New());

    static Chart ChartOf(string lines, string table = Grams)
    {
        var wb = BookOf(lines, table);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        return Assert.Single(wb.Charts);
    }

    static string Plot(Chart c) { var svg = ChartPicture.Draw(c).Svg; return svg[svg.IndexOf("<g transform", StringComparison.Ordinal)..]; }

    [Theory]
    [InlineData("scatter")]
    [InlineData("line")]
    [InlineData("bar")]
    public void Each_value_has_a_bar_as_far_as_it_may_be_off(string kind)
    {
        var chart = ChartOf($"  kind {kind}\n  x 濃度\n  y 吸光度\n  error 誤差\n");
        Assert.Equal([0.02, 0.03, 0.05, 0.04], Assert.Single(chart.Errors!)!.Select(e => e!.Value));
        // A stroke up through each point, with a stroke across each end: three pieces a bar.
        var bars = Regex.Matches(Plot(chart), @"d=""M([\d.]+),([\d.]+)L\1,([\d.]+)M");
        Assert.Equal(4, bars.Count);
    }

    [Fact]
    public void By_a_column_its_error_too()
    {
        var chart = ChartOf("  kind scatter\n  x 濃度\n  y 吸光度\n  by 組\n  error 誤差\n");
        Assert.Equal(2, chart.Errors!.Count);
        Assert.Equal([0.02, 0.03, null, null], chart.Errors[0]!);
    }

    [Fact]
    public void What_error_cannot_be_is_said()
    {
        Assert.Contains(BookOf("  kind pie\n  y 吸光度\n  error 誤差\n").Diagnostics, d => d.Code == "SR233" && d.Message.Contains("`error` is of"));
        Assert.Contains(BookOf("  kind scatter\n  x 濃度\n  y 吸光度, 誤差\n  error 誤差\n").Diagnostics, d => d.Code == "SR233" && d.Message.Contains("`error` names 1"));
        var cm = new Workbook(Grams.Replace("col 誤差 : number", "col 誤差 : cm") + "chart 図 from 測定\n  kind scatter\n  x 濃度\n  y 吸光度\n  error 誤差\n", TestDirs.New());
        Assert.Contains(cm.Diagnostics, d => d.Code == "SR233" && d.Message.Contains("is in cm"));
    }

    [Fact]
    public void Along_powers_of_ten_1_10_100_1000_are_as_far_apart()
    {
        var chart = ChartOf("  kind scatter\n  x 濃度\n  y 吸光度\n  xlog\n");
        Assert.True(chart.XLog);
        var xs = Regex.Matches(Plot(chart), @"<circle cx=""([\d.]+)""").Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).Order().ToList();
        Assert.Equal(4, xs.Count);
        Assert.Equal(xs[1] - xs[0], xs[2] - xs[1], 0.2);
        Assert.Equal(xs[2] - xs[1], xs[3] - xs[2], 0.2);
        var svg = ChartPicture.Draw(chart).Svg;
        foreach (var mark in new[] { ">1<", ">10<", ">100<", ">1,000<" }) Assert.Contains(mark, svg);
    }

    [Fact]
    public void Up_a_side_in_powers_of_ten_0_is_not_drawn_and_is_said()
    {
        var wb = BookOf("  kind line\n  x 濃度\n  y 濃度2\n  ylog\n", Grams.Replace("col 組 : text", "col 組 : text\n  col 濃度2 = 濃度 - 1"));
        var chart = Assert.Single(wb.Charts);
        Assert.True(chart.YLog);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR233" && d.Severity == Severity.Warning && d.Message.Contains("1 value of 濃度2"));
        Assert.Equal(3, Regex.Matches(Plot(chart), "<circle").Count);
    }

    [Fact]
    public void What_a_log_axis_cannot_be_is_said()
    {
        Assert.Contains(BookOf("  kind bar\n  y 吸光度\n  ylog\n").Diagnostics, d => d.Code == "SR233" && d.Message.Contains("`ylog` is of"));
        Assert.Contains(BookOf("  kind line\n  x 組\n  y 吸光度\n  xlog\n").Diagnostics, d => d.Code == "SR233" && d.Message.Contains("`xlog` is of a chart along a column of numbers"));
        Assert.Contains(BookOf("  kind line\n  x 濃度\n  y 吸光度\n  ylog\n  ymin 0\n").Diagnostics, d => d.Code == "SR233" && d.Message.Contains("ymin 0.1"));
    }

    [Theory]
    [InlineData(0.3, 2000, "0.1,1,10,100,1000,10000")]
    [InlineData(2, 9, "2,3,4,5,6,7,8,9")]
    [InlineData(1.5, 4.2, "1,2,3,4,5")]
    [InlineData(1e-6, 1e12, "1E-06,0.001,1,1000,1000000,1000000000,1000000000000")]
    public void Marks_in_powers_of_ten(double low, double high, string expected) =>
        Assert.Equal(expected, string.Join(",", ChartPicture.LogTicks(low, high).Select(v => v.ToString(CultureInfo.InvariantCulture))));

    // For the preview's test page (editors/vscode/test/book-harness.html?book=data/error-book.json), as the language
    // server hands the book over, when SORO_CHART_OUT names a folder.
    [Fact]
    public void The_book_for_the_preview()
    {
        if (Environment.GetEnvironmentVariable("SORO_CHART_OUT") is not { Length: > 0 } dir) return;
        var wb = new Workbook(Grams + "fit 線 from 測定\n  y 吸光度\n  x 濃度\n\nchart 誤差 from 測定\n  kind scatter\n  x 濃度\n  y 吸光度\n  error 誤差\n  fit 線\n  xlog\n\n"
            + "chart 棒 from 測定\n  kind bar\n  y 吸光度\n  error 誤差\n", TestDirs.New());
        var json = System.Text.Json.JsonSerializer.Serialize(BookModel.Build(wb), new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
        File.WriteAllText(Path.Combine(dir, "error-book.json"), json);
    }

    [Fact]
    public void A_fit_on_axes_in_powers_of_ten_is_drawn_in_short_steps()
    {
        var wb = new Workbook(Grams + "fit 線 from 測定\n  y 吸光度\n  x 濃度\n\nchart 図 from 測定\n  kind scatter\n  x 濃度\n  y 吸光度\n  fit 線\n  xlog\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var made = ChartPicture.Draw(Assert.Single(wb.Charts));
        // (A straight line of the numbers, on a bottom in powers of ten: a curve, many steps of it.)
        Assert.Matches(@"d=""M[\d.]+,[\d.]+(L[\d.]+,[\d.]+){40,}""", made.Svg);
        if (Environment.GetEnvironmentVariable("SORO_CHART_OUT") is { Length: > 0 } dir) File.WriteAllBytes(Path.Combine(dir, "xlog.png"), made.Png);
    }
}
