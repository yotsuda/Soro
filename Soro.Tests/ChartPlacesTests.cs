using System.Globalization;
using System.Text.RegularExpressions;
using Soro.Charts;

namespace Soro.Tests;

/// <summary>
/// Lines and points over a column of numbers are drawn where the numbers are (a calibration at 0, 0.5, 1, 2, 3, 4 was
/// drawn one beside the next, and its straight line bent at 1), `kind scatter` with a `line` through its points, and
/// what a chart says over itself, along its bottom and up its side. Soro-Lab F0020 and F0030, DESIGN.md §11.186.
/// </summary>
public class ChartPlacesTests
{
    const string Curve = """
        table 検量線
          col 濃度 : number
          col 吸光度 : number
          col 回帰線 = 0.0031 + 0.19775 * 濃度
          - 0, 0.002
          - 0.5, 0.101
          - 1, 0.203
          - 2, 0.399
          - 3, 0.598
          - 4, 0.793


        """;

    static Chart ChartOf(string lines, string table = Curve, string title = "")
    {
        var wb = new Workbook(table + $"chart 図{title} from 検量線\n" + lines, TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        return Assert.Single(wb.Charts);
    }

    // The middles of the points drawn, from the left.
    // (Of the plot, which is drawn moved under what stands over it: not the marks beside the names.)
    static List<(double X, double Y)> Points(string svg) => [.. Regex.Matches(svg[svg.IndexOf("<g transform", StringComparison.Ordinal)..], @"<circle cx=""([\d.]+)"" cy=""([\d.]+)""")
        .Select(m => (double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))).OrderBy(p => p.Item1)];

    [Theory]
    [InlineData("line")]
    [InlineData("area")]
    [InlineData("scatter")]
    public void Over_a_column_of_numbers_each_place_is_where_its_number_is(string kind)
    {
        var chart = ChartOf($"  kind {kind}\n  x 濃度\n  y 吸光度\n");
        Assert.Equal([0, 0.5, 1, 2, 3, 4], chart.Places!.Select(p => p!.Value));
        var points = Points(ChartPicture.Draw(chart).Svg);
        Assert.Equal(6, points.Count);
        // From 0 to 0.5 is half of from 1 to 2, and an eighth of the whole; the points of a straight line are on one.
        double whole = points[5].X - points[0].X;
        Assert.Equal(whole / 8, points[1].X - points[0].X, 0.2);
        Assert.Equal(whole / 4, points[3].X - points[2].X, 0.2);
        double slope = (points[5].Y - points[0].Y) / whole;
        foreach (var p in points) Assert.Equal(points[0].Y + slope * (p.X - points[0].X), p.Y, 2.0);
    }

    [Fact]
    public void Bars_and_names_stay_one_beside_the_next()
    {
        Assert.Null(ChartOf("  kind bar\n  x 濃度\n  y 吸光度\n").Places);
        Assert.Null(ChartOf("  kind line\n  y 吸光度\n", "table 検量線\n  key 月\n  col 月 : text\n  col 吸光度 : number\n  - 1月, 1\n  - 2月, 3\n\n").Places);
    }

    [Fact]
    public void A_scatter_draws_points_and_the_columns_named_as_a_line_through_them()
    {
        var chart = ChartOf("  kind scatter\n  x 濃度\n  y 吸光度\n  line 回帰線\n  xlabel \"濃度 / mg/L\"\n  ylabel \"吸光度\"\n", title: " \"検量線（鉄）\"");
        Assert.Equal(["吸光度", "回帰線"], chart.Series.Select(s => s.Name));
        Assert.Equal(["回帰線"], chart.Lined);
        var made = ChartPicture.Draw(chart);
        // Six points (of the one series), one path stroked (the line), no line through the points.
        Assert.Equal(6, Points(made.Svg).Count);
        Assert.Single(Regex.Matches(made.Svg, @"<path[^>]*fill=""none""[^>]*stroke="));
        foreach (var said in new[] { "検量線（鉄）", "濃度 / mg/L", ">吸光度<" }) Assert.Contains(said, made.Svg);
        // (The name of the chart gives way to what it says of itself.)
        Assert.DoesNotContain(">図<", made.Svg);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], made.Png.Take(4));
        if (Environment.GetEnvironmentVariable("SORO_CHART_OUT") is { Length: > 0 } dir) File.WriteAllBytes(Path.Combine(dir, "scatter.png"), made.Png);
    }

    [Fact]
    public void Many_numbers_along_the_bottom_are_read_off_steps_and_a_row_without_one_is_not_drawn()
    {
        var rows = string.Concat(Enumerable.Range(0, 30).Select(i => $"  - {(i == 7 ? "" : (i * 0.37).ToString(CultureInfo.InvariantCulture))}, {i * 2}\n"));
        var chart = ChartOf("  kind scatter\n  x 濃度\n  y 吸光度\n", "table 検量線\n  col 濃度 : number\n  col 吸光度 : number\n" + rows + "\n");
        Assert.Null(chart.Places![7]);
        var made = ChartPicture.Draw(chart);
        Assert.Equal(29, Points(made.Svg).Count);
        foreach (var step in new[] { ">0<", ">5<", ">10<" }) Assert.Contains(step, made.Svg);
        Assert.DoesNotContain(">0.37<", made.Svg);
    }

    [Theory]
    [InlineData("  kind line\n  y 吸光度\n  line 回帰線\n", "SR233", "is of a `kind scatter`")]
    [InlineData("  kind scatter\n  x 濃度\n  line 回帰線\n", "SR233", "names its points too")]
    [InlineData("  kind scatter\n  line\n", "SR110", "write: line COLUMN")]
    [InlineData("  xlabel\n", "SR110", "write: xlabel \"WHAT IT SAYS\"")]
    [InlineData("  title \"検量線\"\n", "SR110", "unknown keyword 'title' under chart")]
    [InlineData("  xlabel 濃度 / mg/L\n", "SR110", "write what it says in quotes: xlabel \"濃度 / mg/L\"")]
    public void What_cannot_be_drawn_is_said(string lines, string code, string says)
    {
        var wb = new Workbook(Curve + "chart 図 from 検量線\n" + lines, TestDirs.New());
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Message.Contains(says));
    }

    [Fact]
    public void A_scatter_over_names_is_points_one_beside_the_next()
    {
        var chart = ChartOf("  kind scatter\n  y 吸光度\n", "table 検量線\n  key 月\n  col 月 : text\n  col 吸光度 : number\n  - 1月, 1\n  - 2月, 3\n  - 3月, 2\n\n");
        Assert.Null(chart.Places);
        Assert.Equal(3, Points(ChartPicture.Draw(chart).Svg).Count);
    }
}
