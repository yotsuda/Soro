namespace Soro.Tests;

/// <summary>
/// `floor(時刻, 5min)`: a time cut to the start of its slot, a length or a number to the multiple of its step; and the rows
/// of a pivot by such slots, a slot nothing was written in a row of 0 (`every 5min`). DESIGN.md §11.225.
/// </summary>
public class FloorTests
{
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n").Split('\n')[^1].Trim();

    static Workbook Log(string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"),
            "time,level,took\n2026-12-01 10:01:30,Error,120ms\n2026-12-01 10:04:59,Info,340ms\n2026-12-01 10:05:00,Error,90ms\n2026-12-01 10:21:10,Error,1200ms\n2026-12-02 00:00:01,Info,10ms\n");
        return new Workbook("table log from \"log.csv\"\n  col time : datetime\n  col took : timespan\n" + book, dir);
    }

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => d.ToString())));

    [Fact]
    public void A_time_is_cut_to_the_start_of_its_slot_counted_from_its_midnight()
    {
        var wb = Log("");
        NoErrors(wb);
        Assert.Equal("=> 2026-12-01 10:05:00", Asked(wb, "floor(2026-12-01T10:07:42, 5min)"));
        Assert.Equal("=> 2026-12-01 10:00:00", Asked(wb, "floor(2026-12-01T10:59:59, 1h)"));
        Assert.Equal("=> 2026-12-01 06:00:00", Asked(wb, "floor(2026-12-01T10:07:42, 6h)"));
        // A step in seconds is a length (§11.187).
        Assert.Equal("=> 2026-12-01 10:05:00", Asked(wb, "floor(2026-12-01T10:07:42, 300s)"));
        // A length that a day is no whole number of has no slots that start at each midnight: said, with what to write.
        Assert.Contains("a length that a day is a whole number of", wb.Query("floor(2026-12-01T10:07:42, 7min)"));
        Assert.Contains("a step shorter than a day", wb.Query("floor(2026-12-01T10:07:42, 2d)"));
    }

    // A day and longer is a date, a week, a month (`時刻.date every day`): `floor(時刻, 1d) every 1d` was the same rows
    // written a second way, as times at midnight. DESIGN.md §11.322.
    [Fact]
    public void A_day_is_cut_by_its_date_not_by_a_step_of_a_day()
    {
        var wb = Log("");
        foreach (var step in new[] { "1d", "24h", "1440min", "7d" })
            Assert.Contains("2026-12-01T10:07:42.date", wb.Query($"floor(2026-12-01T10:07:42, {step})"));
        Assert.Contains("a step shorter than a day", wb.Query("ceil(2026-12-01T10:07:42, 1d)"));
        Assert.Equal("=> 2026-12-01 12:00:00", Asked(wb, "floor(2026-12-01T13:07:42, 12h)"));
        // A length of a day is still a length: lengths are cut by it.
        Assert.Equal("=> 2d 00:00:00", Asked(wb, "floor(2d + 5h, 1d)"));

        // `every 1d` of days: said with the word, as `.date` cuts them.
        var dates = Log("pivot 日別 from log\n  rows 日 = time.date every 1d\n  col n = count()\n");
        var said = dates.Diagnostics.Single(d => d.Code == "SR241").Message;
        Assert.Contains("every day", said);
        Assert.DoesNotContain("floor", said);
        // Of times, a step of a day or longer is no step: the same word.
        Assert.Contains("every day", Log("pivot 日別 from log\n  rows 日 = time every 1d\n  col n = count()\n").Diagnostics.Single(d => d.Code == "SR241").Message);
        NoErrors(Log("pivot 日別 from log\n  rows 日 = time.date every day\n  col n = count()\n"));
    }

    [Fact]
    public void A_length_and_a_number_are_cut_to_a_multiple_of_the_step()
    {
        var wb = Log("table m\n  key k\n  col 長さ : cm\n  - a, 37\n");
        NoErrors(wb);
        Assert.Equal("=> 0:00:01", Asked(wb, "floor(max(log.took), 500ms)"));
        Assert.Equal("=> 0.2", Asked(wb, "floor(0.3, 0.1) - 0.1"));
        Assert.Equal("=> -3", Asked(wb, "floor(-2.5)"));
        Assert.Equal("=> 30 cm", Asked(wb, "floor(m[\"a\"].長さ, 10cm)"));
        // A step of the kind in another unit: as so many of the number's.
        Assert.Equal("=> 0 cm", Asked(wb, "floor(m[\"a\"].長さ, 1m)"));
        Assert.Contains("SR302", wb.Query("floor(m[\"a\"].長さ, 1kg)"));
    }

    [Fact]
    public void A_pivot_runs_its_rows_by_slots_of_a_length_a_slot_with_no_row_a_row_of_0()
    {
        var wb = Log("pivot 五分 from log\n  rows stretch = floor(time, 5min) every 5min\n  col n = count()\n  col 誤り = count(where level = \"Error\")\n");
        NoErrors(wb);
        var p = wb.FindTable("五分")!;
        var slots = Enumerable.Range(0, p.RowCount).Select(r => wb.Shown(p, r, p.Find("stretch")!)).ToList();
        // From 10:00 on the first day to midnight past it: every slot, 10:10 and 10:15 with nothing in them too.
        Assert.Equal("2026-12-01 10:00:00", slots[0]);
        Assert.Equal("2026-12-01 10:10:00", slots[2]);
        Assert.Equal("2026-12-02 00:00:00", slots[^1]);
        Assert.Equal(1 + (24 * 60 - 10 * 60) / 5, slots.Count);
        var counts = Enumerable.Range(0, 5).Select(r => wb.Shown(p, r, p.Find("n")!)).ToList();
        Assert.Equal(["2", "1", "0", "0", "1"], counts);
        Assert.Equal("1", wb.Shown(p, 1, p.Find("誤り")!));
        // A question groups by it as well: the slots that have rows.
        var asked = wb.Query("log show count() by stretch = floor(time, 5min) sort stretch");
        Assert.Contains("2026-12-01 10:05:00", asked);
        Assert.DoesNotContain("2026-12-01 10:10:00", asked);
    }

    [Fact]
    public void Lengths_run_by_their_step_too()
    {
        var wb = Log("pivot 分布 from log\n  rows 幅 = floor(took, 100ms) every 100ms\n  col n = count()\n");
        NoErrors(wb);
        var p = wb.FindTable("分布")!;
        Assert.Equal(13, p.RowCount); // 0ms to 1200ms, by 100ms
        Assert.Equal("1", wb.Shown(p, 3, p.Find("n")!)); // 300ms: 340ms
        Assert.Equal("0", wb.Shown(p, 5, p.Find("n")!));
    }

    [Fact]
    public void Times_not_cut_to_the_step_are_said_with_how_to_cut_them()
    {
        var wb = Log("pivot 五分 from log\n  rows stretch = time every 5min\n  col n = count()\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR241");
        Assert.Contains("rows stretch = floor(time, 5min) every 5min", said.Message);
        var days = Log("pivot 日 from log\n  rows stretch = time.date every 5min\n  col n = count()\n");
        Assert.Contains("floor(time, 5min)", Assert.Single(days.Diagnostics, d => d.Code == "SR241").Message);
    }

    // `ceil` up to a step, `round` to the nearest of a step (a step of a unit or a length; a plain number is the digits,
    // as before). DESIGN.md §11.246.
    [Fact]
    public void Ceil_goes_up_to_a_step_and_round_to_the_nearest_of_one()
    {
        var wb = Log("table m\n  key k\n  col 金額 : 円\n  col 数量 : 個\n  col 長さ : cm\n  - a, 1250, 25, 37\n  - b, -1250, 24, 35\nunit 円\nunit 個\n");
        NoErrors(wb);
        Assert.Equal("=> 1,300 円", Asked(wb, "round(m[\"a\"].金額, 100円)"));      // halves away from zero
        Assert.Equal("=> -1,300 円", Asked(wb, "round(m[\"b\"].金額, 100円)"));
        Assert.Equal("=> 1,500 円", Asked(wb, "round(m[\"a\"].金額, 500円)"));      // 2.5 steps: away from zero
        Assert.Equal("=> 36 個", Asked(wb, "ceil(m[\"a\"].数量, 12個)"));          // boxes of twelve
        Assert.Equal("=> 24 個", Asked(wb, "ceil(m[\"b\"].数量, 12個)"));          // a multiple stays
        Assert.Equal("=> -1,200 円", Asked(wb, "ceil(m[\"b\"].金額, 100円)"));
        Assert.Equal("=> 100 cm", Asked(wb, "ceil(m[\"a\"].長さ, 1m)"));           // a step of another unit of the kind
        Assert.Equal("=> 40 cm", Asked(wb, "round(m[\"b\"].長さ, 10cm)"));
        Assert.Equal("=> 3", Asked(wb, "ceil(2.1)"));
        Assert.Equal("=> -2", Asked(wb, "ceil(-2.5)"));
        // Times and lengths: to the end of the slot, to the nearest slot.
        Assert.Equal("=> 2026-12-01 10:10:00", Asked(wb, "ceil(2026-12-01T10:07:42, 5min)"));
        Assert.Equal("=> 2026-12-01 10:05:00", Asked(wb, "ceil(2026-12-01T10:05:00, 5min)"));
        Assert.Equal("=> 2026-12-01 10:10:00", Asked(wb, "round(2026-12-01T10:07:30, 5min)"));
        Assert.Equal("=> 2026-12-01 10:05:00", Asked(wb, "round(2026-12-01T10:07:29, 5min)"));
        Assert.Equal("=> 0:00:00.400", Asked(wb, "round(350ms, 100ms)"));
        // A plain number is the digits, as before; the digits of Excel's hundreds are said as the step.
        Assert.Equal("=> 1.24", Asked(wb, "round(1.235, 2)"));
        Assert.Contains("round(m[\"a\"].金額, 100円)", wb.Query("round(m[\"a\"].金額, -2)"));
        Assert.Contains("SR302", wb.Query("ceil(m[\"a\"].金額, 1kg)"));
    }
}
