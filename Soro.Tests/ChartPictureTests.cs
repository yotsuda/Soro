using Soro.Charts;

namespace Soro.Tests;

/// <summary>
/// A chart as a picture, drawn without a preview (Soro.Charts, DESIGN.md §11.179): every kind, in every set of colors
/// and every style, comes to a PNG and an SVG of the size said, with its name, its marks and what its colors name.
/// </summary>
public class ChartPictureTests
{
    static Workbook Book(string kind, string more = "") => new($"""
        table 売上
          key 月
          col 月 : text
          col 東京 : 円
          col 大阪 : 円
          - 1月, 120, 80
          - 2月, 150, 60
          - 3月, 90, 110
          - 4月, 0, -20

        chart 月別 from 売上
          kind {kind}
        {(more.Contains("  y ") ? "" : "  y *")}
        {more}
        unit 円
        """, TestDirs.New());

    static (int Width, int Height) SizeOf(byte[] png) =>
        ((png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19], (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23]);

    [Theory]
    [InlineData("bar")]
    [InlineData("barh")]
    [InlineData("stack")]
    [InlineData("line")]
    [InlineData("area")]
    public void Each_kind_of_chart_is_drawn_as_a_png_and_an_svg(string kind)
    {
        var wb = Book(kind);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var made = ChartPicture.Draw(Assert.Single(wb.Charts));
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], made.Png.Take(4));
        // (Two dots for each one of the screen.)
        Assert.Equal((made.Width * 2, made.Height * 2), SizeOf(made.Png));
        Assert.True(made.Width >= 720 && made.Height >= 300, $"{made.Width} x {made.Height}");
        // (Its name, what its colors name, and the names along it, as letters in the SVG.)
        Assert.Contains("<svg", made.Svg);
        foreach (var said in new[] { "月別", "東京", "大阪", "1月" }) Assert.Contains(said, made.Svg);
        // (Something is drawn in the first color of the series, and it is not the ground alone.)
        Assert.Contains("257DE0", made.Svg, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_pie_is_drawn_with_every_part_its_number_and_its_share_beside_it()
    {
        var wb = Book("pie", "  y 東京");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var made = ChartPicture.Draw(Assert.Single(wb.Charts));
        Assert.Equal((made.Width * 2, made.Height * 2), SizeOf(made.Png));
        // (What is nothing is no part: three parts of 360, and their sum.)
        foreach (var said in new[] { "1月", "120 円", "33.3%", "41.7%", "25%", "Σ", "360 円", "100%" }) Assert.Contains(said, made.Svg);
        Assert.DoesNotContain("4月", made.Svg);
    }

    [Fact]
    public void Every_set_of_colors_and_every_style_draws()
    {
        foreach (var colors in Syntax.ChartLooks.Colors)
            foreach (var style in Syntax.ChartLooks.Styles)
                foreach (var kind in new[] { "bar", "line", "pie" })
                {
                    var wb = Book(kind, $"  colors {colors}\n  style {style}" + (kind == "pie" ? "\n  y 東京" : ""));
                    Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
                    var made = ChartPicture.Draw(Assert.Single(wb.Charts));
                    Assert.True(made.Png.Length > 1000, $"{colors} {style} {kind}: {made.Png.Length} bytes");
                }
    }

    const string Pendulum = """
        table 振り子
          key L
          col L : m
          col T2 : s2
          - 0.2, 0.81
          - 0.4, 1.62
          - 0.6, 2.43
          - 0.8, 3.24

        fit 直線 from 振り子
          y T2
          x L

        chart 図 from 振り子
          kind scatter
          x L
          y T2
          fit 直線
        """;

    [Fact]
    public void Xmin_ymin_and_legend_begin_the_axes_and_name_what_is_drawn()
    {
        var wb = new Workbook(Pendulum + "\n  xmin 0\n  ymin 0\n  legend \"測定値\", \"最小二乗直線\"\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var c = Assert.Single(wb.Charts);
        Assert.Equal(["測定値", "最小二乗直線"], c.Series.Select(s => s.Name));
        Assert.Equal(["最小二乗直線"], c.Lined);
        Assert.Equal((0.0, 0.0), (c.XMin, c.YMin));
        var made = ChartPicture.Draw(c);
        foreach (var said in new[] { "測定値", "最小二乗直線" }) Assert.Contains(said, made.Svg);
        Assert.DoesNotContain(">直線<", made.Svg);
        // (Along the bottom, 0 is marked: without `xmin`, the marks are the lengths there are, from 0.2.)
        var plain = ChartPicture.Draw(Assert.Single(new Workbook(Pendulum, TestDirs.New()).Charts));
        Assert.Contains("text-anchor=\"middle\">0<", made.Svg);
        Assert.DoesNotContain("text-anchor=\"middle\">0<", plain.Svg);
    }

    [Fact]
    public void The_line_of_a_fit_goes_on_dashed_past_its_points_to_the_ends_of_the_bottom()
    {
        // (`xmin 0`: from 0, the line of T2 = 4.05 L through the origin. Without it, the bottom ends at the points.)
        var wb = new Workbook(Pendulum + "\n  xmin 0\n  ymin 0\n  legend \"測定値\", \"最小二乗直線\"\n", TestDirs.New());
        var c = Assert.Single(wb.Charts);
        Assert.Equal(["最小二乗直線"], c.Straight);
        Assert.Contains("stroke-dasharray", ChartPicture.Draw(c).Svg);
        Assert.DoesNotContain("stroke-dasharray", ChartPicture.Draw(Assert.Single(new Workbook(Pendulum, TestDirs.New()).Charts)).Svg);

        var piece = Assert.Single(ChartPicture.Beyond([(0.2, 0.81), (0.8, 3.24)], 0, 0.8, 0, 4));
        Assert.Equal(0, piece.X1, 9);
        Assert.Equal(0, piece.Y1, 9);
        Assert.Equal(0.2, piece.X2, 9);
        // Past the side, the line stops where it meets it; both ends; a level line outside the side, none.
        Assert.Equal(0.25, Assert.Single(ChartPicture.Beyond([(0.5, 1), (1, 2)], 0, 1, 0.5, 2)).X1, 9);
        Assert.Equal(2, ChartPicture.Beyond([(1, 1), (2, 2)], 0, 3, -10, 10).Count);
        Assert.Empty(ChartPicture.Beyond([(1, 5), (2, 5)], 0, 3, 0, 4));
        Assert.Empty(ChartPicture.Beyond([(1, 1), (2, 2)], 1, 2, 0, 4));
    }

    [Theory]
    [InlineData("  legend \"one\"\n", "`legend` names 1 and the chart '図' draws 2")]
    [InlineData("  legend one, two\n", "write: legend \"NAME\"")]
    [InlineData("  xmin zero\n", "write: xmin NUMBER")]
    public void A_legend_or_an_axis_written_otherwise_is_said(string line, string says)
    {
        var wb = new Workbook(Pendulum + "\n" + line, TestDirs.New());
        Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains(says));
    }

    [Fact]
    public void Many_rows_and_none_and_numbers_of_millions_are_drawn_too()
    {
        var rows = string.Concat(Enumerable.Range(0, 120).Select(i => $"  - r{i}, {i * 123456}\n"));
        foreach (var kind in new[] { "bar", "barh", "line" })
        {
            var wb = new Workbook($"table t\n  key id\n  col id : text\n  col n : int\n{rows}\nchart c from t\n  kind {kind}\n  y n\n", TestDirs.New());
            var made = ChartPicture.Draw(Assert.Single(wb.Charts));
            // (Bars lying: all of them, as high as they need. Numbers of millions in few letters up the side.)
            if (kind == "barh") Assert.True(made.Height > 120 * 20, $"{made.Height}");
            Assert.Contains("M</text>", made.Svg);
        }
        var none = new Workbook("table t\n  key id\n  col id : text\n  col n : int\nchart c from t\n  kind bar\n  y n\n", TestDirs.New());
        if (none.Charts.Count == 1) Assert.True(ChartPicture.Draw(none.Charts[0]).Png.Length > 100);
    }
}
