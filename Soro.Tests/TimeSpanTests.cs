using System.Text;

namespace Soro.Tests;

/// <summary>What lies between two days or two times is a length of time: a type of its own, calculated with.</summary>
public class TimeSpanTests
{
    const string Jobs = "id,received,started,ended,limit\n1,2027-01-29,2027-01-31 09:00:00,2027-01-31 10:30:00,2:00:00\n2,2027-01-30,2027-01-31 23:50:00,2027-02-01 00:05:30.5,0:10\n3,2027-01-31,2027-01-31 08:00:00,2027-02-03 12:00:00,90min\n";

    static Workbook Calc(string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "jobs.csv"), Jobs, new UTF8Encoding(false));
        return new Workbook("table jobs from jobs.csv\n  key id\n  col limit : timespan\n" + book, dir);
    }

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));

    static List<string> Column(Workbook wb, string column)
    {
        var t = wb.FindTable("jobs")!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find(column)!)))];
    }

    [Fact]
    public void One_time_less_another_and_one_day_less_another_are_lengths_of_time()
    {
        var wb = Calc("""
              col took = ended - started
              col waited = started.date - received
              col late = took > limit
              col minutes = took.minutes
              col days = waited.days

            value all = sum(jobs.took)
            value mean = avg(jobs.took)
            value longest = max(jobs.took)
            value ratio = max(jobs.took) / min(jobs.took)
            """);
        NoErrors(wb);
        Assert.Equal(["1:30:00", "0:15:30.500", "3d 04:00:00"], Column(wb, "took"));
        Assert.Equal(["2d 00:00:00", "1d 00:00:00", "0:00:00"], Column(wb, "waited"));
        // The cells of a column said to be lengths of time are read as they are shown, and as a formula writes them.
        Assert.Equal(["2:00:00", "0:10:00", "1:30:00"], Column(wb, "limit"));
        Assert.Equal(["false", "true", "true"], Column(wb, "late"));
        Assert.Equal(["90", "15.5083", "4,560"], Column(wb, "minutes"));
        Assert.Equal(["2", "1", "0"], Column(wb, "days"));
        var values = wb.Values.ToDictionary(v => v.Name, v => wb.Format(v.Value));
        Assert.Equal("3d 05:45:30.500", values["all"]);
        Assert.Equal("1d 01:55:10.167", values["mean"]);      // (the nearest thousandth: a third of 3d 05:45:30.500 is …10.1666)
        Assert.Equal("3d 04:00:00", values["longest"]);
        Assert.StartsWith("294.", values["ratio"]);
    }

    [Fact]
    public void A_length_of_time_is_written_in_a_formula_and_moves_a_day_and_a_time()
    {
        var wb = Calc("""
              col due = received + 3d
              col soon = received + 36h
              col before = started - 90min
              col twice = (ended - started) * 2
              col half = (ended - started) / 2
              col slow = ended - started > 10min and ended - started < 1.5h + 1s
              col back = -(ended - started)
              col quick = ended - started < 1h and 0.5s + 0.5s = 1s
              col thousandths = ended - started
              col ms = thousandths.milliseconds
            """);
        NoErrors(wb);
        // A day and whole days is a day; with a part of a day it is a time.
        Assert.Equal(["2027-02-01", "2027-02-02", "2027-02-03"], Column(wb, "due"));
        Assert.Equal(["2027-01-30 12:00:00", "2027-01-31 12:00:00", "2027-02-01 12:00:00"], Column(wb, "soon"));
        Assert.Equal(["2027-01-31 07:30:00", "2027-01-31 22:20:00", "2027-01-31 06:30:00"], Column(wb, "before"));
        Assert.Equal(["3:00:00", "0:31:01", "6d 08:00:00"], Column(wb, "twice"));
        Assert.Equal(["0:45:00", "0:07:45.250", "1d 14:00:00"], Column(wb, "half"));
        Assert.Equal(["true", "true", "false"], Column(wb, "slow"));
        Assert.Equal(["-1:30:00", "-0:15:30.500", "-3d 04:00:00"], Column(wb, "back"));
        Assert.Equal(["false", "true", "false"], Column(wb, "quick"));
        Assert.Equal(["5,400,000", "930,500", "273,600,000"], Column(wb, "ms"));
    }

    [Theory]
    [InlineData("  col x = ended - started > 60", "SR303")]                // a length of time is not a number: 60s, or .seconds > 60
    [InlineData("  col x = (ended - started) + 5", "SR303")]
    [InlineData("  col x = received + started", "SR303")]
    [InlineData("  col y = ended - started\n  col x = y.minute", "SR209")]  // .minutes: all of it
    [InlineData("  col x = (ended - started).minute", "SR209")]             // after a bracket as after a name
    [InlineData("  col x : min", "SR218")]                                  // how a length is written in a formula, not a unit
    public void What_cannot_be_done_with_it_is_said(string line, string code)
    {
        var wb = Calc(line + "\n");
        var failed = wb.FindTable("jobs")!.Find("x") is { Kind: ColumnKind.Computed } ? Column(wb, "x").Where(c => c.StartsWith('#')).Select(c => c[1..]) : [];
        Assert.Contains(code, wb.Diagnostics.Select(d => d.Code).Concat(failed));
    }

    [Theory]
    [InlineData("1:30:00", "1:30:00")]
    [InlineData("0:10", "0:10:00")]
    [InlineData("3d 04:00:00", "3d 04:00:00")]
    [InlineData("3.04:00:00", "3d 04:00:00")]
    [InlineData("36:00:00", "1d 12:00:00")]
    [InlineData("-0:00:07.25", "-0:00:07.250")]
    [InlineData("90s", "0:01:30")]
    [InlineData("1.5h", "1:30:00")]
    [InlineData("0.25s", "0:00:00.250")]
    [InlineData("10:75", null)]
    [InlineData("ten", null)]
    public void It_is_read_as_it_is_shown_and_as_a_formula_writes_it(string text, string? shown) =>
        Assert.Equal(shown, Workbook.TrySpan(text, out var span) ? Workbook.SpanText(span) : null);
}
