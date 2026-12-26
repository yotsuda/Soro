using System.Globalization;
using System.Text.RegularExpressions;
using Soro.Charts;

namespace Soro.Tests;

/// <summary>
/// Lines, areas and points over days, times and months are drawn where each is in time: a day missing from a log is a
/// gap, not the next day. Bars stay one beside the next. The bottom is marked in steps of time. DESIGN.md §11.241.
/// </summary>
public class ChartTimeTests
{
    static Workbook BookOf(string rows, string type, string lines) =>
        new($"table 日々\n  key 日\n  col 日 : {type}\n  col 件数 : number\n{rows}\nchart 図 from 日々\n{lines}\nunit hole", TestDirs.New());

    static Chart ChartOf(string rows, string type, string lines)
    {
        var wb = BookOf(rows, type, lines);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        return Assert.Single(wb.Charts);
    }

    // The middles of the points drawn, from the left (of the plot: not the marks beside the names).
    static List<double> Xs(string svg) => [.. Regex.Matches(svg[svg.IndexOf("<g transform", StringComparison.Ordinal)..], @"<circle cx=""([\d.]+)""")
        .Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).Order()];

    const string Days = "  - 2026-12-01, 3\n  - 2026-12-02, 5\n  - 2026-12-03, 4\n  - 2026-12-05, 6\n";

    [Theory]
    [InlineData("line")]
    [InlineData("area")]
    [InlineData("scatter")]
    public void A_day_left_out_is_a_gap(string kind)
    {
        var chart = ChartOf(Days, "date", $"  kind {kind}\n  y 件数\n");
        Assert.Equal("day", chart.Time);
        var first = new DateOnly(2026, 12, 1).DayNumber;
        Assert.Equal([first, first + 1, first + 2, first + 4], chart.Places!.Select(p => p!.Value));
        var xs = Xs(ChartPicture.Draw(chart).Svg);
        Assert.Equal(4, xs.Count);
        Assert.Equal(2 * (xs[1] - xs[0]), xs[3] - xs[2], 0.2);
        // (Its names are the days, as before: no `xlabel` of its own.)
        Assert.Equal("2026-12-05", chart.Categories[3]);
        Assert.Null(chart.XLabel);
    }

    [Fact]
    public void Times_are_where_they_are_in_the_day()
    {
        var chart = ChartOf("  - 2026-12-01 09:00, 1\n  - 2026-12-01 09:30, 2\n  - 2026-12-01 11:30, 3\n", "datetime", "  kind line\n  y 件数\n");
        Assert.Equal("day", chart.Time);
        var p = chart.Places!.Select(v => v!.Value).ToList();
        Assert.Equal(4 * (p[1] - p[0]), p[2] - p[1], 6);
    }

    [Fact]
    public void Months_are_where_they_are_in_the_year()
    {
        var wb = new Workbook("table 日々\n  col 日 : date\n  col 件数 : number\n  col 月 = 日.yearMonth\n  - 2026-01-15, 1\n  - 2026-02-15, 2\n  - 2026-06-15, 3\n\n"
            + "pivot 月々 from 日々\n  rows 月\n  col 計 = sum(件数)\n\nchart 図 from 月々\n  kind line\n  y 計\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var chart = Assert.Single(wb.Charts);
        Assert.Equal("month", chart.Time);
        Assert.Equal([2026 * 12, 2026 * 12 + 1, 2026 * 12 + 5], chart.Places!.Select(v => v!.Value));
    }

    [Fact]
    public void Bars_over_days_stay_one_beside_the_next()
    {
        var chart = ChartOf(Days, "date", "  kind bar\n  y 件数\n");
        Assert.Null(chart.Places);
        Assert.Null(chart.Time);
    }

    [Fact]
    public void Xmin_is_not_of_days()
    {
        var wb = BookOf(Days, "date", "  kind line\n  y 件数\n  xmin 0\n");
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR233" && d.Message.Contains("in time"));
    }

    [Fact]
    public void Many_days_are_marked_in_steps_of_time()
    {
        // Sixty days, every other one: the bottom is marked by weeks or months, not by every fifth row.
        var start = new DateOnly(2026, 11, 2);
        string rows = string.Concat(Enumerable.Range(0, 30).Select(i => $"  - {start.AddDays(2 * i):yyyy-MM-dd}, {i}\n"));
        var chart = ChartOf(rows, "date", "  kind line\n  y 件数\n");
        var svg = ChartPicture.Draw(chart).Svg;
        var steps = ChartPicture.TimeTicks(chart.Places!.Min()!.Value, chart.Places!.Max()!.Value, "day");
        Assert.InRange(steps.Count, 3, 10);
        foreach (var (_, name) in steps.Take(1)) Assert.Contains($">{name}<", svg);
    }

    // For the preview's test page (editors/vscode/test/book-harness.html?book=…): the book of sixty days with ten left out,
    // as the language server hands it over, when SORO_CHART_OUT names a folder.
    [Fact]
    public void The_book_for_the_preview()
    {
        if (Environment.GetEnvironmentVariable("SORO_CHART_OUT") is not { Length: > 0 } dir) return;
        var start = new DateOnly(2026, 10, 1);
        string rows = string.Concat(Enumerable.Range(0, 75).Where(i => i is < 30 or >= 40).Select(i => $"  - {start.AddDays(i):yyyy-MM-dd}, {i % 7 * 3 + 5}\n"));
        var wb = BookOf(rows, "date", "  kind line\n  y 件数\n");
        var json = System.Text.Json.JsonSerializer.Serialize(BookModel.Build(wb), new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
        File.WriteAllText(Path.Combine(dir, "dates-book.json"), json);
    }

    [Theory]
    // Thirty days: by the week, from Mondays (0001-01-01 was a Monday).
    [InlineData("2026-11-01", "2026-12-01", "day", "11-02,11-09,11-16,11-23,11-30")]
    // Six hours of a day: by two hours.
    [InlineData("2026-12-01T09:10", "2026-12-01T15:00", "day", "10:00,12:00,14:00")]
    // Two years of days: by the quarter or half year, as months.
    [InlineData("2025-01-01", "2026-12-31", "day", "2025-01,2025-07,2026-01,2026-07")]
    // Forty months: by the year.
    [InlineData("2024-01", "2027-04", "month", "2024,2025,2026,2027")]
    public void Steps_of_time(string from, string to, string time, string expected)
    {
        double Place(string s) => time == "month"
            ? int.Parse(s[..4], CultureInfo.InvariantCulture) * 12 + int.Parse(s[5..], CultureInfo.InvariantCulture) - 1
            : DateTime.Parse(s, CultureInfo.InvariantCulture).Ticks / (double)TimeSpan.TicksPerDay;
        var steps = ChartPicture.TimeTicks(Place(from), Place(to), time);
        Assert.Equal(expected, string.Join(",", steps.Select(s => s.Name)));
    }
}
