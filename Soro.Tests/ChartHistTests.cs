using System.Globalization;
using System.Text.RegularExpressions;
using Soro.Charts;

namespace Soro.Tests;

/// <summary>
/// `kind hist`: how many rows have a value of `y` in each bin of one width (`bins`), the bins side by side from the
/// least value to the most, a bin of none a bin of 0. Roadmap A4, DESIGN.md §11.242.
/// </summary>
public class ChartHistTests
{
    const string Periods = """
        table 振り子
          col 周期 : s
          col 組 : text
          - 1.21, A
          - 1.24, A
          - 1.26, B
          - 1.27, A
          - 1.38, B
          - 1.40, B


        """;

    static Workbook BookOf(string lines, string table = Periods) => new(table + "chart 分布 from 振り子\n  kind hist\n" + lines, TestDirs.New());

    static Chart ChartOf(string lines, string table = Periods)
    {
        var wb = BookOf(lines, table);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        return Assert.Single(wb.Charts);
    }

    [Fact]
    public void Each_bin_counts_its_rows_and_a_bin_of_none_is_0()
    {
        var chart = ChartOf("  y 周期\n  bins 0.05s\n");
        Assert.Equal(["1.2–1.25", "1.25–1.3", "1.3–1.35", "1.35–1.4", "1.4–1.45"], chart.Categories);
        Assert.Equal([2, 2, 0, 1, 1], Assert.Single(chart.Series).Values.Select(v => v!.Value));
        Assert.Equal(["1.2", "1.25", "1.3", "1.35", "1.4", "1.45"], chart.EdgeNames!);
        // The unit is said once, by the axis.
        Assert.Equal("周期 / s", chart.XLabel);
    }

    [Fact]
    public void A_width_in_another_unit_of_time_is_turned_to_the_values_unit()
    {
        var chart = ChartOf("  y 周期\n  bins 50ms\n");
        Assert.Equal(5, chart.Categories.Count);
    }

    [Fact]
    public void A_width_in_a_unit_the_values_are_not_in_is_said()
    {
        var wb = BookOf("  y 周期\n  bins 5cm\n");
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR233" && d.Message.Contains("bins 5cm"));
    }

    [Fact]
    public void Lengths_of_time_are_counted_in_seconds()
    {
        var chart = ChartOf("  y took\n  bins 100ms\n", "table 振り子\n  col took : timespan\n  - 0:00:00.050\n  - 0:00:00.120\n  - 0:00:00.180\n  - 0:00:00.330\n\n");
        Assert.Equal([1, 2, 0, 1], chart.Series[0].Values.Select(v => v!.Value));
        Assert.Equal("took / s", chart.XLabel);
    }

    [Fact]
    public void Without_bins_a_width_is_found()
    {
        var chart = ChartOf("  y 周期\n");
        Assert.InRange(chart.Categories.Count, 3, 10);
        Assert.Equal(6, chart.Series[0].Values.Sum(v => v!.Value));
    }

    [Fact]
    public void By_a_column_a_set_of_bars_of_each()
    {
        var chart = ChartOf("  y 周期\n  by 組\n  bins 0.1s\n");
        Assert.Equal(["A", "B"], chart.Series.Select(s => s.Name));
        Assert.Equal([3, 0, 0], chart.Series[0].Values.Select(v => v!.Value));
        Assert.Equal([1, 1, 1], chart.Series[1].Values.Select(v => v!.Value));
    }

    [Fact]
    public void Xmin_begins_the_bins_there()
    {
        var chart = ChartOf("  y 周期\n  bins 0.5s\n  xmin 0\n");
        Assert.Equal(["0–0.5", "0.5–1", "1–1.5"], chart.Categories);
    }

    [Fact]
    public void What_a_histogram_cannot_be_is_said()
    {
        Assert.Contains(BookOf("  y 組\n").Diagnostics, d => d.Code == "SR233" && d.Message.Contains("counts numbers"));
        Assert.Contains(BookOf("  y 周期\n  x 組\n").Diagnostics, d => d.Code == "SR233" && d.Message.Contains("no `x`"));
        Assert.Contains(BookOf("  y 周期\n  bins 0.0001s\n").Diagnostics, d => d.Code == "SR233" && d.Message.Contains("at most 500"));
        // (A unit right after its number, as a number is written anywhere: one with a blank between is told so.)
        Assert.Contains(BookOf("  y 周期\n  bins 0.05 s\n").Diagnostics, d => d.Code == "SR110" && d.Message.Contains("a unit stands right after its number, as in a formula: bins 0.05s"));
        var bar = new Workbook(Periods + "chart 分布 from 振り子\n  kind bar\n  y 周期\n  bins 0.1s\n", TestDirs.New());
        Assert.Contains(bar.Diagnostics, d => d.Code == "SR233" && d.Message.Contains("`bins` is of a `kind hist`"));
        Assert.Contains(new Workbook(Periods + "chart 分布 from 振り子\n  kind hist\n  bins 0\n", TestDirs.New()).Diagnostics, d => d.Code == "SR110" || d.Message.Contains("bins WIDTH"));
    }

    // For the preview's test page (editors/vscode/test/book-harness.html?book=data/hist-book.json), as the language
    // server hands the book over, when SORO_CHART_OUT names a folder.
    [Fact]
    public void The_book_for_the_preview()
    {
        if (Environment.GetEnvironmentVariable("SORO_CHART_OUT") is not { Length: > 0 } dir) return;
        var wb = BookOf("  y 周期\n  by 組\n  bins 0.05s\n");
        var json = System.Text.Json.JsonSerializer.Serialize(BookModel.Build(wb), new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
        File.WriteAllText(Path.Combine(dir, "hist-book.json"), json);
    }

    [Fact]
    public void The_bars_touch_and_the_edges_are_named_between_them()
    {
        var made = ChartPicture.Draw(ChartOf("  y 周期\n  bins 0.05s\n"));
        var plot = made.Svg[made.Svg.IndexOf("<g transform", StringComparison.Ordinal)..];
        // Four bars (the bin of none is not drawn), each as wide as the step from one to the next, but for a hairline.
        var bars = Regex.Matches(plot, @"<path d=""M([\d.]+),[\d.]+V[\d.]+[^""]*H([\d.]+)").Select(m => (double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))).OrderBy(b => b.Item1).ToList();
        Assert.Equal(4, bars.Count);
        double band = bars[1].Item1 - bars[0].Item1;
        Assert.Equal(band - 1, bars[0].Item2 - bars[0].Item1, 0.5);
        foreach (var edge in new[] { ">1.2<", ">1.45<" }) Assert.Contains(edge, made.Svg);
        // (Counts up the side: whole steps, not 0.5, 1.5.)
        Assert.DoesNotContain(">0.5<", made.Svg);
        if (Environment.GetEnvironmentVariable("SORO_CHART_OUT") is { Length: > 0 } dir) File.WriteAllBytes(Path.Combine(dir, "hist.png"), made.Png);
    }
}
