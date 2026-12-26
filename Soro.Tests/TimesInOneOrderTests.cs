namespace Soro.Tests;

/// <summary>
/// A length of time and numbers in s, ms, min, h and d are put in one order, as `&lt;` holds one against another
/// (DESIGN.md §11.486): `min`, `max`, `rank`, `smallest`, `largest`, `sort`, and the conditions that find their rows by
/// the order of a column, which said "cannot compare" of what `&lt;` answered.
/// </summary>
public class TimesInOneOrderTests
{
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n").TrimEnd();

    // c: 2 min as a length of time, 60,000 ms, 3 min as a number: 120 s, 60 s, 180 s.
    const string Book = "table T\n  key id\n  col ms : ms\n  col 分 : min\n  col c = if(id = 1, 2min, if(id = 2, ms, 分))\n"
        + "  col 順 = rank(sort c)\n  col 逆 = rank(sort c desc)\n  col 窓 = cumsum(id sort c)\n"
        + "  col 行小 = min(ms, 分) = ms\n  col 行大 = max(ms, 分) = 分\n"
        + "  col 下 = count(T where c < this.c)\n  col 数下 = count(T where ms < this.分)\n  col 二 = count(T where c >= this.c and ms <= this.分)\n"
        + "  col 群 = min(c same ms) = 1min\n"
        + "  - 1, 60000, 1\n  - 2, 60000, 1\n  - 3, 1000, 3\n"
        + "\nvalue 最小 = min(T.c) = 1min\nvalue 最大 = max(T.c) = 180s\nvalue 先 = smallest(T, c).id\nvalue 後 = largest(T, c).id\nvalue 先の値 = first(T.id sort c)\n";

    [Fact]
    public void Lengths_of_time_and_numbers_of_time_are_put_in_one_order()
    {
        var wb = new Workbook(Book, TestDirs.New());
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join(" | ", wb.Diagnostics.Take(6).Select(d => d.ToString())));
        Assert.Equal(["2", "1", "3"], Column(wb, "T", "順"));
        Assert.Equal(["2", "3", "1"], Column(wb, "T", "逆"));
        Assert.Equal(["3", "2", "6"], Column(wb, "T", "窓"));
        Assert.Equal(["true", "true", "true"], Column(wb, "T", "行小"));
        Assert.Equal(["true", "true", "true"], Column(wb, "T", "行大"));
        Assert.Equal(["1", "0", "2"], Column(wb, "T", "下"));
        Assert.Equal(["1", "1", "3"], Column(wb, "T", "数下"));
        Assert.Equal(["2", "3", "1"], Column(wb, "T", "二"));
        Assert.Equal(["true", "true", "false"], Column(wb, "T", "群"));
        Assert.EndsWith("=> true", Asked(wb, "最小"));
        Assert.EndsWith("=> true", Asked(wb, "最大"));
        Assert.EndsWith("=> 2", Asked(wb, "先"));
        Assert.EndsWith("=> 3", Asked(wb, "後"));
        Assert.EndsWith("=> 2", Asked(wb, "先の値"));
    }

    // (The rows found by the order of the column are those each row finds with `<`: asked of every row by a condition
    // that reads more of the row that asks than its formula says, `or false`, which takes the way row by row.)
    [Fact]
    public void The_rows_found_by_the_order_of_a_column_are_those_each_row_finds()
    {
        var wb = new Workbook(Book.Replace("col 下 = count(T where c < this.c)", "col 下 = count(T where c < this.c)\n  col 下行 = count(T where c < this.c or this.id < 0)")
            .Replace("col 数下 = count(T where ms < this.分)", "col 数下 = count(T where ms < this.分)\n  col 数下行 = count(T where ms < this.分 or this.id < 0)"), TestDirs.New());
        Assert.Equal(Column(wb, "T", "下"), Column(wb, "T", "下行"));
        Assert.Equal(Column(wb, "T", "数下"), Column(wb, "T", "数下行"));
    }

    // A length of time and a number of time are the same to `=` as they are to what tells values apart: by their
    // seconds, with nothing rounded (a third of a second was the same as 0.3333333 s to `=`, a tick of 100 ns, and
    // another group to a pivot).
    [Fact]
    public void A_length_of_time_is_the_same_as_a_number_of_time_by_its_seconds()
    {
        var wb = new Workbook("table T\n  key id\n  col s : s\n  col 長 = 0.3333333s\n  col 等 = 長 = s\n  col 同 = count(T where s = this.長)\n  - 1, 0.3333333\n  - 2, 0.33333333333\n", TestDirs.New());
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join(" | ", wb.Diagnostics.Take(6).Select(d => d.ToString())));
        Assert.Equal(["true", "false"], Column(wb, "T", "等"));
        Assert.Equal(["1", "1"], Column(wb, "T", "同"));
    }

    // The sum of no lengths of time is a nought of no unit yet: no time at all, beside a length of time. It was "cannot
    // compare a plain number with a length of time", of a check that holds until the day there is nothing to add up;
    // the same sum of a column in ms was held against `5min`, and `same` had that nought one with a length of no time.
    [Fact]
    public void The_sum_of_no_lengths_of_time_is_no_time_at_all()
    {
        var wb = new Workbook("table T\n  key id\n  col took : timespan\n  col 無 = sum(T.took where id > 99)\n  col 上 = count(T where took > this.無)\n  col 上行 = count(T where took > this.無 or this.id < 0)\n"
            + "  col e = if(id = 1, 無, took)\n  col 順 = rank(sort e)\n  col 窓 = cumsum(id sort e)\n  col 下 = count(T where e < this.took)\n  col 同 = count(T same e)\n"
            + "  - 1, 90s\n  - 2, 1min\n  - 3, 0s\n"
            + "\nvalue 比 = sum(T.took where id > 99) < 5min\nvalue 等 = sum(T.took where id > 99) = 0s\nvalue 足 = sum(T.took where id > 99) + 1min = 1min\n"
            + "value 引 = 1min - sum(T.took where id > 99) = 1min\nvalue 日 = 2027-01-01 + sum(T.took where id > 99) = 2027-01-01\nvalue 最小 = min(T.e) = 0s\n", TestDirs.New());
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join(" | ", wb.Diagnostics.Take(6).Select(d => d.ToString())));
        Assert.Equal(["2", "2", "2"], Column(wb, "T", "上"));
        Assert.Equal(Column(wb, "T", "上"), Column(wb, "T", "上行"));
        Assert.Equal(["1", "3", "1"], Column(wb, "T", "順"));
        Assert.Equal(["1", "6", "4"], Column(wb, "T", "窓"));
        Assert.Equal(["3", "2", "0"], Column(wb, "T", "下"));
        Assert.Equal(["2", "1", "2"], Column(wb, "T", "同"));
        foreach (string name in new[] { "比", "等", "足", "引", "日", "最小" }) Assert.EndsWith("=> true", Asked(wb, name));
    }

    // The least and the most of the values of a row are one of them as it is, as of the cells of a column: a length
    // of time stays one beside a number in s (it came back a number in s). And lengths of time added up with the sum
    // of no lengths are a length of time.
    [Fact]
    public void The_least_of_a_row_is_one_of_its_values_as_it_is()
    {
        var wb = new Workbook("table T\n  key id\n  col took : timespan\n  col 上限 : s\n  col 大 = max(took, 上限)\n  col 小 = min(took, 上限)\n"
            + "  col 無 = sum(T.took where id > 99)\n  col 計 = sum(took, 無)\n  col 均 = avg(took, 無)\n  col 混 = sum(took, 上限)\n"
            + "  - 1, 90s, 60\n  - 2, 30s, 60\n", TestDirs.New());
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join(" | ", wb.Diagnostics.Take(6).Select(d => d.ToString())));
        var t = wb.FindTable("T")!;
        Assert.IsType<SpanValue>(wb.GetCell(t, 0, t.Find("大")!));
        Assert.IsType<NumberValue>(wb.GetCell(t, 1, t.Find("大")!));
        Assert.IsType<NumberValue>(wb.GetCell(t, 0, t.Find("小")!));
        Assert.IsType<SpanValue>(wb.GetCell(t, 1, t.Find("小")!));
        Assert.Equal(Column(wb, "T", "took"), Column(wb, "T", "計"));
        Assert.Equal(TimeSpan.FromSeconds(45), ((SpanValue)wb.GetCell(t, 0, t.Find("均")!)).S);
        Assert.Equal(150m, ((NumberValue)wb.GetCell(t, 0, t.Find("混")!)).N);
    }

    // The `sort` of a table and of a pivot puts them in the same order: it went by the numbers as written, 60,000 ms
    // over 3 min, and `top 1` kept another row than `largest` names; a length of time beside a number went by their
    // letters. (Code review of 2026-12-27, 1.)
    [Fact]
    public void The_sort_of_a_table_puts_times_in_the_order_largest_does()
    {
        // (c: 60,000 ms, 3 min, a length of 90 s, 0.5 min: 60, 180, 90 and 30 seconds.)
        var wb = new Workbook("table t\n  key id\n  col ms : ms\n  col 分 : min\n  col c = if(id = 1, ms, if(id = 3, 90s, 分))\n  - 1, 60000, 0\n  - 2, 0, 3\n  - 3, 0, 0\n  - 4, 0, 0.5\n"
            + "\ntable 上 from t\n  sort c desc\n  top 1\n\ntable 順 from t\n  sort c\n"
            + "\npivot p from t\n  rows c\n  col n = count()\n  sort c desc\n\nvalue 最大 = largest(t, c).id\n", TestDirs.New());
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join(" | ", wb.Diagnostics.Take(6).Select(d => d.ToString())));
        Assert.EndsWith("=> 2", Asked(wb, "最大"));
        Assert.Equal(["2"], Column(wb, "上", "id"));
        Assert.Equal(["4", "1", "3", "2"], Column(wb, "順", "id"));
        // (The rows of the pivot as they are shown: the order its `sort` gives them.)
        string shown = Asked(wb, "p");
        int[] at = [.. new[] { "3 min", "0:01:30", "60,000 ms", "0.5 min" }.Select(c => shown.IndexOf(c, StringComparison.Ordinal))];
        Assert.True(at[0] >= 0 && at[0] < at[1] && at[1] < at[2] && at[2] < at[3], shown);
    }

    // The cells of a column added up, lengths of time and the sum of no rows among them: a length of time, as the
    // values of a row added up are (it said the sum needs numbers). (Code review of 2026-12-27.)
    [Fact]
    public void Lengths_of_time_are_added_up_with_the_sum_of_no_rows_among_them()
    {
        var wb = new Workbook("table T\n  key id\n  col took : timespan\n  col 無 = sum(T.took where id > 99)\n  col e = if(id = 1, 無, took)\n  col 累 = cumsum(e)\n"
            + "  - 1, 90s\n  - 2, 1min\n  - 3, 30s\n\nvalue 計 = sum(T.e) = 90s\nvalue 均 = avg(T.e) = 30s\n", TestDirs.New());
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join(" | ", wb.Diagnostics.Take(6).Select(d => d.ToString())));
        Assert.EndsWith("=> true", Asked(wb, "計"));
        Assert.EndsWith("=> true", Asked(wb, "均"));
        var t = wb.FindTable("T")!;
        Assert.Equal(TimeSpan.FromSeconds(90), ((SpanValue)wb.GetCell(t, 2, t.Find("累")!)).S);
    }

    // A number of days past what a number holds as seconds is no length of time to hold against another: it is its
    // own number still (the same as itself, in order with numbers in d), and beside a length of time or a number in
    // another unit of time it is said, never taken for the same or for less.
    [Fact]
    public void A_number_of_time_too_large_to_be_seconds_is_said_and_not_taken_for_another()
    {
        var wb = new Workbook("table T\n  key id\n  col big : d\n  col 自 = count(T same big)\n  col 上 = big > 1min\n  col 等 = big = 1min\n  col 順 = rank(sort big)\n"
            + "  - 1, 70000000000000000000000000000\n  - 2, 1\n", TestDirs.New());
        var t = wb.FindTable("T")!;
        Assert.Equal(["1", "1"], Column(wb, "T", "自"));
        Assert.Equal(["2", "1"], Column(wb, "T", "順"));
        Assert.True(wb.GetCell(t, 0, t.Find("上")!) is ErrorValue { Code: "SR303" }, Cell(wb, "T", 0, "上"));
        Assert.True(wb.GetCell(t, 0, t.Find("等")!) is ErrorValue { Code: "SR303" }, Cell(wb, "T", 0, "等"));
        Assert.Equal("true", Cell(wb, "T", 1, "上"));
    }

    // To Excel: what picks the least of a length of time and a number, or of numbers in two units, is written as
    // values (Excel holds days for the one and the number for the other).
    [Fact]
    public void What_is_put_in_order_of_two_kinds_of_time_is_written_to_Excel_as_values()
    {
        var dir = TestDirs.New();
        var wb = new Workbook(Book, dir);
        var result = XlsxExport.Write(wb, Path.Combine(dir, "b.xlsx"));
        string notes = string.Join("\n", result.Notes);
        Assert.True(result.Notes.Any(n => n.Contains("'T.行小'") && n.Contains("numbers in two units of time")), notes);
        Assert.True(result.Notes.Any(n => n.Contains("'T.群'") && n.Contains("the least of them")), notes);
    }
}
