namespace Soro.Tests;

/// <summary>
/// What the code review of 2026-12-22 found (Soro-Lab reviews/20261222-423c935, DESIGN.md §11.380).
/// </summary>
public class ReviewOf1222Tests
{
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n").TrimEnd();

    // 1. An empty cell and the text "" are one group of `same`, whichever way finds the rows (they were two of its first
    // column, §11.52, and one by `=`: one everywhere since the code review of 2026-12-24, DESIGN.md §11.430).
    [Fact]
    public void An_empty_cell_and_the_empty_text_are_one_group_of_same_whatever_the_condition()
    {
        var wb = new Workbook("table logs\n  key id\n  col 時刻 : datetime\n  col 種 : text\n  col 内容 : text\n"
            + "  col 元 = if(種 = \"a\", \"\", if(種 = \"b\", empty, \"x\"))\n"
            + "  col 近い = count(logs where 内容 = \"done\" after this within 5s same 元)\n"
            + "  col 全部 = count(logs where 内容 = \"done\" same 元)\n"
            + "  - 1, 2027-01-01 10:00:00, a, check\n  - 2, 2027-01-01 10:00:01, b, done\n  - 3, 2027-01-01 10:00:02, a, other\n  - 4, 2027-01-01 10:00:03, a, other\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("1", Cell(wb, "logs", 0, "全部"));
        Assert.Equal("1", Cell(wb, "logs", 0, "近い"));
    }

    // 1, the ways that go row by row: a cell of the second column that failed, and a table narrowed to some of its rows.
    [Fact]
    public void An_empty_cell_and_the_empty_text_are_one_group_where_the_rows_are_searched_too()
    {
        const string Rows = "  - 1, a, 1\n  - 2, b, 1\n  - 3, a, 1\n  - 4, c, x\n";
        string Book(string col) => "table t\n  key id\n  col 種 : text\n  col 数 : number\n  col 元 = if(種 = \"a\", \"\", if(種 = \"b\", empty, \"x\"))\n" + col + Rows;
        var several = new Workbook(Book("  col 件 = count(t.id same 元, 数)\n"), TestDirs.New());
        Assert.Equal(["3", "3", "3"], Column(several, "t", "件")[..3]);
        var narrowed = new Workbook(Book("  subset 組 where id <= 3\n  col 前 = prev(id by 元)\n"), TestDirs.New());
        Assert.Equal(["", "1", "2"], Column(narrowed, "t", "前")[..3]);
        string listed = Asked(narrowed, "t where id <= 3 show id, \"同じ\" = count(t.id same 元, 数)");
        Assert.Contains("\n 3 3", System.Text.RegularExpressions.Regex.Replace(listed, @" +", " "));
        Assert.Contains("\n 2 3", System.Text.RegularExpressions.Regex.Replace(listed, @" +", " "));
    }

    // Found beside 1: the rows a condition of time finds are of the whole table; asked of the rows behind a row of a
    // pivot, those of `by` among all of them were counted, other rows of the pivot's among them.
    [Fact]
    public void By_with_a_condition_of_time_in_a_pivot_is_of_the_rows_behind_its_row()
    {
        var wb = new Workbook("table logs\n  key id\n  col 時刻 : datetime\n  col 種 : text\n  col 元 : text\n"
            + "  - 1, 2027-01-01 10:00:00, a, x\n  - 2, 2027-01-01 10:00:01, a, x\n  - 3, 2027-01-01 10:00:02, a, x\n"
            + "  - 4, 2027-01-01 10:00:03, b, x\n  - 5, 2027-01-01 10:00:04, b, x\n"
            + "pivot p from logs\n  rows 種, 元\n  col 後 = count(where id > 0 same 元 after 2027-01-01 10:00:01)\n  col 後も = count(where 時刻 > 2027-01-01 10:00:01 same 元)\n", TestDirs.New());
        Assert.Equal(Column(wb, "p", "後も"), Column(wb, "p", "後"));
    }

    // 2. Numbers of two units are no group of a pair's rows: the row that ends one was found by the number alone, and the
    // row of `1 s` ended the one of `1 m`.
    [Fact]
    public void The_row_that_ends_a_row_of_a_pair_is_not_found_by_the_number_without_its_unit()
    {
        var wb = new Workbook("table app\n  key id\n  col 時刻 : datetime\n  col 内容 : text\n  col 鍵 = if(内容 = \"start\", 1m, 1s)\n"
            + "  - 1, 2027-01-01 10:00:00, start\n  - 2, 2027-01-01 10:00:05, end\n"
            + "pair ジョブ from app\n  by 鍵\n  time 時刻\n  start 開始 = 内容 = \"start\"\n  end 終了 = 内容 = \"end\"\n", TestDirs.New());
        Assert.StartsWith("#", Cell(wb, "ジョブ", 0, "終了"));
        Assert.Contains("SR303", Asked(wb, "ジョブ show 終了.id"));
    }

    // 2. Nor by texts that come to the same when put together: ("x␟ty", "z") and ("x", "y␟tz").
    [Fact]
    public void The_groups_of_two_columns_are_told_apart_whatever_letters_their_texts_hold()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.csv"), "id,時刻,内容,A,B\n1,2027-01-01 10:00:00,start,x\u001fty,z\n2,2027-01-01 10:00:05,end,x,y\u001ftz\n3,2027-01-01 10:00:07,end,x\u001fty,z\n");
        var wb = new Workbook("table app from \"app.csv\"\n  key id\n  col 時刻 : datetime\n  col 次 = next(id by A, B)\n"
            + "pair ジョブ from app\n  by A, B\n  time 時刻\n  start 開始 = 内容 = \"start\"\n  end 終了 = 内容 = \"end\"\n  col 終わり = 終了.id\n", dir);
        Assert.Equal(["3", "", ""], Column(wb, "app", "次"));
        Assert.Equal(["3"], Column(wb, "ジョブ", "終わり"));
        Assert.Contains("end 3 ", System.Text.RegularExpressions.Regex.Replace(Asked(wb, "ジョブ show 終了.内容, 終了.id"), @" +", " "));
    }

    // 2. A pair by a column whose cells are rows of a table: the row that ends one is found as its time is.
    [Fact]
    public void A_pair_by_rows_of_a_table_knows_the_row_that_ends_one()
    {
        var wb = new Workbook("table 機\n  key 名\n  - m1\n  - m2\n"
            + "table app\n  key id\n  col 時刻 : datetime\n  col 内容 : text\n  col 機械 : 機\n"
            + "  - 1, 2027-01-01 10:00:00, start, m1\n  - 2, 2027-01-01 10:00:05, end, m2\n  - 3, 2027-01-01 10:00:07, end, m1\n"
            + "pair ジョブ from app\n  by 機械\n  time 時刻\n  start 開始 = 内容 = \"start\"\n  end 終了 = 内容 = \"end\"\n", TestDirs.New());
        Assert.Contains("10:00:07", Cell(wb, "ジョブ", 0, "終了"));
        Assert.DoesNotContain("SR303", Asked(wb, "ジョブ show 開始, 終了.id"));
    }

    // 4. A unit, `: int` and `: number` written after a formula say how the number is shown: 50% under `: m` is 0.5 m.
    [Fact]
    public void A_percentage_under_a_type_that_is_none_is_shown_as_the_type_says()
    {
        var wb = new Workbook("table t\n  key id\n  col 長さ = 50% : m\n  col 数 = 100% : int\n  col 比 = 50% : number\n  col 率 = 50% : %\n  - 1\n", TestDirs.New());
        Assert.Equal("1", Cell(wb, "t", 0, "数"));
        Assert.Equal("0.5", Cell(wb, "t", 0, "比"));
        Assert.Equal("50%", Cell(wb, "t", 0, "率"));
    }
}
