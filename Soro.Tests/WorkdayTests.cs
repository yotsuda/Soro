namespace Soro.Tests;

/// <summary>
/// Working days: `workday(日付, 3)`, `workdays(開始, 終了)` and `isWorkday(時刻)`, by the book's one calendar, `weekend`
/// (Saturday and Sunday when it is not said) and the dates of the table `holidays` names. No holiday is guessed.
/// DESIGN.md §11.247.
/// </summary>
public class WorkdayTests
{
    const string Holidays = "table 祝日\n  key 日付\n  col 日付 : date\n  col 名前\n  - 2027-01-01, 元日\n  - 2027-01-11, 成人の日\n  - 2027-01-09, 土曜の休み\n";

    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n").Split('\n')[^1].Trim();

    static Workbook Book(string margin, string rest = "") => new(margin + "\n" + Holidays + rest, TestDirs.New());

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => d.ToString())));

    [Fact]
    public void Working_days_go_past_the_weekend_and_the_holidays()
    {
        var wb = Book("book\n  holidays 祝日");
        NoErrors(wb);
        // Wednesday 30 December: Thursday, (1 January off), Monday 4, Tuesday 5. The date itself is not counted.
        Assert.Equal("=> 2027-01-05", Asked(wb, "workday(2026-12-30, 3)"));
        Assert.Equal("=> 2027-01-07", Asked(wb, "workday(2027-01-12, -2)"));     // back past Monday 11, a holiday
        Assert.Equal("=> 2027-01-08", Asked(wb, "workday(2027-01-08, 0)"));
        // Both days counted: three weeks of five, less 1 and 11 January (the 9th is a Saturday already).
        Assert.Equal("=> 13", Asked(wb, "workdays(2026-12-28, 2027-01-15)"));
        Assert.Equal("=> -13", Asked(wb, "workdays(2027-01-15, 2026-12-28)"));
        Assert.Equal("=> 1", Asked(wb, "workdays(2027-01-12, 2027-01-12)"));
        Assert.Equal("=> false", Asked(wb, "isWorkday(2027-01-11)"));
        Assert.Equal("=> true", Asked(wb, "isWorkday(2027-01-12T09:00)"));      // a time: of its day
        // Over years, by the week (not day by day): 2027 has 261 weekdays, less the two holidays on weekdays.
        Assert.Equal("=> 259", Asked(wb, "workdays(2027-01-01, 2027-12-31) + 0"));
    }

    [Fact]
    public void Without_holidays_only_the_weekend_is_off_and_the_weekend_may_be_other_days()
    {
        var plain = Book("");
        NoErrors(plain);
        Assert.Equal("=> 2027-01-01", Asked(plain, "workday(2026-12-30, 2)"));   // no holiday guessed
        var gulf = Book("book\n  holidays 祝日\n  weekend Fri, Sat");
        NoErrors(gulf);
        Assert.Equal("=> true", Asked(gulf, "isWorkday(2027-01-10)"));          // a Sunday works
        Assert.Equal("=> false", Asked(gulf, "isWorkday(2027-01-08)"));
        Assert.Equal("=> 2027-01-13", Asked(gulf, "workday(2027-01-07, 3)"));   // Thu → Sun 10, (Mon 11 off), Tue 12, Wed 13
        Assert.Equal("=> 2027-01-02", Asked(Book("book\n  weekend none"), "workday(2027-01-01, 1)"));
    }

    [Fact]
    public void What_cannot_be_a_calendar_is_said()
    {
        Assert.Contains("unknown table '休み' of `holidays`", Book("book\n  holidays 休み").Query("workday(2027-01-04, 1)"));
        Assert.Contains("weekend Sat, Sun", Book("book\n  weekend saturday").Diagnostics.First().Message);
        Assert.Contains("a week of no working days", Book("book\n  weekend Mon, Tue, Wed, Thu, Fri, Sat, Sun").Diagnostics.First().Message);
        Assert.Contains("workday counts whole working days", Book("").Query("workday(2027-01-04, 1.5)"));
        Assert.Contains("needs a date", Book("").Query("isWorkday(\"x\")"));
    }

    [Fact]
    public void A_cell_of_working_days_is_worked_out_again_when_the_calendar_or_its_holidays_change()
    {
        var dir = TestDirs.New();
        // (Rows written in the book: a file's table is worked out chunk by chunk, and was made again here without the calendar noted.)
        // (The calendar at the end: a line put before the tables moves them, and they are made again for that alone.)
        string Text(string margin, string days) =>
            "table 作業\n  key 作業\n  col 開始 : date\n  col 日数 : int\n  col 終わる日 = workday(開始, 日数)\n  - 設計, 2026-12-30, 3\n  - 試験, 2027-01-08, 1\n\ntable 祝日\n  key 日付\n  col 日付 : date\n" + days + "\n" + margin + "\n";
        var steps = new[]
        {
            Text("book\n  holidays 祝日", "  - 2027-01-01\n"),
            Text("book\n  holidays 祝日\n  weekend Fri, Sat", "  - 2027-01-01\n"),
            Text("book\n  holidays 祝日\n  weekend Fri, Sat", "  - 2027-01-01\n  - 2027-01-10\n"),
            Text("", "  - 2027-01-01\n  - 2027-01-10\n"),
        };
        var before = new Workbook(steps[0], dir);
        foreach (var text in steps.Skip(1))
        {
            var after = new Workbook(text, dir, previous: before);
            Equivalence.Same(new Workbook(text, dir), after, text);
            before = after;
        }
    }
}
