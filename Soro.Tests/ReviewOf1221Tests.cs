namespace Soro.Tests;

/// <summary>
/// What the code review of 2026-12-21 found (Soro-Lab reviews/20261221-7db4112, DESIGN.md §11.355).
/// </summary>
public class ReviewOf1221Tests
{
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];

    const string Logs = "table logs\n  key id\n  col 時刻 : datetime\n  col kind : number\n  col msg : text\n"
        + "  - 1, 2027-01-01 10:00:00, 1, x\n  - 2, 2027-01-01 11:00:00, 1, x\n  - 3, 2027-01-01 12:00:00, 1, y\n  - 4, 2027-01-01 12:30:00, 2, x\n";

    // 1. What the rest of a condition keeps is the rest's, not the condition's: a row whose cell failed found the rows by
    // the column equal and the time, and kept the rest beside them (`msg = "x"`); the next, by the column equal alone,
    // took that for its own rest, the time with it, and counted the row before the time.
    [Fact]
    public void What_one_way_found_of_a_condition_is_not_taken_for_another_ways()
    {
        const string Asked = "count(logs where kind = this.kind and msg = \"x\" after 2027-01-01 10:30:00)";
        var both = new Workbook(Logs + "table q\n  key id\n  col kind : number\n  col n = " + Asked + "\n  - 1, abc\n  - 2, 1\n  - 3, 2\n", TestDirs.New());
        var alone = new Workbook(Logs + "table q\n  key id\n  col kind : number\n  col n = " + Asked + "\n  - 2, 1\n  - 3, 2\n", TestDirs.New());
        Assert.Equal(["1", "1"], Column(alone, "q", "n"));
        Assert.Equal(["1", "1"], Column(both, "q", "n")[1..]);
        Assert.StartsWith("#", Column(both, "q", "n")[0]);
    }

    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n").TrimEnd();

    // 2. What groups values, or tells them apart, tells apart what `=` does: the text "1" and the number 1 are two
    // values, and two lines of a fit `by` them (their points were put on one line, as both are written 1).
    [Fact]
    public void A_text_and_a_number_written_alike_are_two_values_wherever_they_are_grouped()
    {
        var wb = new Workbook("table 点\n  key id\n  col x : number\n  col y : number\n  col g = if(id <= 3, \"1\", 1)\n"
            + "  - 1, 1, 1\n  - 2, 2, 2\n  - 3, 3, 3\n  - 4, 1, 10\n  - 5, 2, 20\n  - 6, 3, 30\n"
            + "fit 線 from 点\n  y y\n  x x\n  by g\n"
            + "value 文字 = 線[\"1\"].slope\nvalue 数 = 線[1].slope\nvalue 種類 = countDistinct(点.g)\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("1", wb.Format(wb.Values.First(v => v.Name == "文字").Value).Trim());
        Assert.Equal("10", wb.Format(wb.Values.First(v => v.Name == "数").Value).Trim());
        Assert.Equal("2", wb.Format(wb.Values.First(v => v.Name == "種類").Value).Trim());
        // (A question's groups, the same way: two of them.)
        Assert.Contains("2 groups", Asked(wb, "点 show count() by g"));
    }

    // 2. A key of two columns whose text holds the letter the parts are joined by is still its own key: ("a\u001fb", "c")
    // and ("a", "b\u001fc") were one, and the table said its key was there twice.
    [Fact]
    public void A_key_of_two_columns_is_one_key_whatever_letters_its_texts_hold()
    {
        var wb = new Workbook("table t\n  key a, b\n  col a : text\n  col b : text\n  col n : number\n"
            + "  - \"x\u001fy\", z, 1\n  - x, \"y\u001fz\", 2\n"
            + "value 前 = t[\"x\u001fy\", \"z\"].n\nvalue 後 = t[\"x\", \"y\u001fz\"].n\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR210");
        Assert.Equal("1", wb.Format(wb.Values.First(v => v.Name == "前").Value).Trim());
        Assert.Equal("2", wb.Format(wb.Values.First(v => v.Name == "後").Value).Trim());
    }

    // 3. The type written after a formula checks what it gives, of any kind: a text under a unit, a number under a day,
    // a time under a day, a row of another table under a table. A day under `: datetime` is that day at its start.
    [Fact]
    public void The_type_of_a_calculated_column_checks_what_its_formula_gives_of_any_kind()
    {
        var wb = new Workbook("table 他\n  key id\n  - a\n"
            + "table 表\n  key id\n  col 時刻 : datetime\n"
            + "  col 文字 = \"foo\" : m\n  col 数 = 1 : date\n  col 日時 = 2027-01-01 : datetime\n  col 日 = 時刻 : date\n"
            + "  col 行 = 他[\"a\"] : 表\n  col 真 = true : text\n  col 合う日 = 時刻.date : date\n  col 合う行 = 他[\"a\"] : 他\n"
            + "  - x, 2027-01-02 10:00:00\n", TestDirs.New());
        Assert.StartsWith("#SR302", Cell(wb, "表", 0, "文字"));
        Assert.StartsWith("#SR302", Cell(wb, "表", 0, "数"));
        Assert.StartsWith("#SR302", Cell(wb, "表", 0, "日"));
        Assert.StartsWith("#SR302", Cell(wb, "表", 0, "行"));
        Assert.StartsWith("#SR302", Cell(wb, "表", 0, "真"));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR302" && d.Message.Contains(".date"));
        Assert.IsType<DateTimeValue>(wb.GetCell(wb.FindTable("表")!, 0, wb.FindTable("表")!.Find("日時")!));
        Assert.Equal("2027-01-02", Cell(wb, "表", 0, "合う日"));
        Assert.Equal("a", Cell(wb, "表", 0, "合う行"));
    }

    // 7. A bound that cannot be held against the cells (a text against numbers) is each row's mistake, beside an empty
    // one too, whichever is written first: with the empty one first, it was no row, with nothing said.
    [Fact]
    public void A_bound_that_cannot_be_compared_is_said_beside_an_empty_one_written_first()
    {
        var wb = new Workbook("table t\n  key id\n  col 金額 : number\n  col 分類 : text\n  - 1, 10, a\n  - 2, 20, a\n"
            + "table q\n  key id\n  col 空 : number\n  col 名前 : text\n"
            + "  col 前 = count(t where 金額 > this.空 and 金額 > this.名前)\n  col 後 = count(t where 金額 > this.名前 and 金額 > this.空)\n"
            + "  col 群 = count(t where 分類 = \"a\" and 金額 > this.空 and 金額 > this.名前)\n"
            + "  - 1, , x\n", TestDirs.New());
        Assert.StartsWith("#", Cell(wb, "q", 0, "後"));
        Assert.Equal(Cell(wb, "q", 0, "後"), Cell(wb, "q", 0, "前"));
        Assert.StartsWith("#", Cell(wb, "q", 0, "群"));
    }

    // 8. The moments of `around` are times: a column of texts named as them was no moment at all, and a count about them
    // 0, with nothing said. A condition of the moments that is neither true nor false is said too.
    [Fact]
    public void The_moments_of_around_are_times_and_a_column_of_another_kind_is_said()
    {
        var wb = new Workbook("table logs\n  key id\n  col 時刻 : datetime\n  col 内容 : text\n  col 数 : number\n"
            + "  - 1, 2027-01-01 10:00:00, 落ちた, 1\n  - 2, 2027-01-01 10:00:01, ok, 2\n"
            + "  subset 落ち where 内容 = \"落ちた\"\n"
            + "  col 近い = count(logs where 数 > 0 around 落ち.内容 within 1s)\n  col 時で = count(logs where 数 > 0 around 落ち.時刻 within 1s)\n"
            + "  col 数で = count(logs where 数 > 0 around (logs where 数).時刻 within 1s)\n", TestDirs.New());
        Assert.StartsWith("#SR303", Cell(wb, "logs", 0, "近い"));
        Assert.Equal(["2", "2"], Column(wb, "logs", "時で"));
        Assert.StartsWith("#SR303", Cell(wb, "logs", 0, "数で"));
    }

    // 13. A row of a pivot is written nowhere: `at` of it is refused wherever it is asked, not only alone in a column
    // of the pivot (it was empty with nothing said: `this.at`, `.at` of a row, a question's `show at`, a table made
    // from the pivot).
    [Fact]
    public void Where_a_row_of_a_pivot_is_written_is_refused_wherever_it_is_asked()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "logs.csv"), "kind,n\na,1\nb,2\na,3\n");
        var wb = new Workbook("table logs from \"logs.csv\"\n"
            + "pivot 種類別 from logs\n  rows kind\n  col 件数 = count()\n  col 自分 = count(logs where this.at is empty)\n"
            + "table 写し from 種類別\n  col 場所 = at\n"
            + "value 最初 = first(種類別).at\nvalue 元 = first(logs).at\n", dir);
        Assert.StartsWith("#SR208", Cell(wb, "種類別", 0, "自分"));
        Assert.StartsWith("#SR208", Cell(wb, "写し", 0, "場所"));
        Assert.StartsWith("#SR208", wb.Format(wb.Values.First(v => v.Name == "最初").Value));
        Assert.Equal("logs.csv:2", wb.Format(wb.Values.First(v => v.Name == "元").Value).Trim());
        Assert.Contains("SR208", Asked(wb, "種類別 show kind, at"));
    }

    // 9. A claim of a table of several kept to a source whose files are not there, however the condition keeps it
    // (`!=`, `in`, `not in`, `or`), or of a table, a pivot or a subset whose own `where` keeps it so: it holds of no
    // rows, and says nothing of the case (`–`). They were a ✓.
    [Fact]
    public void A_claim_kept_to_a_log_that_is_not_there_by_any_way_of_saying_so_says_nothing()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "Logs"));
        File.WriteAllText(Path.Combine(dir, "Logs", "svc.log"), "2026-12-01 10:00:00 [INFO] up\n2026-12-01 10:00:30 [ERROR] down\n");
        const string Reading = "folder logs \"Logs\"\n"
            + "table app? from logs \"app*.log\"\n  format \"{時刻:datetime} [{重さ:level}] {内容}\"\n"
            + "table svc from logs \"svc.log\"\n  format \"{時刻:datetime} [{重さ:level}] {内容}\"\n"
            + "table 全体 from app, svc\n  col 元 = source()\n  sort 時刻\n  subset 部分 where 元 = \"app\"\n"
            + "table 甲 from 全体\n  where 元 != \"svc\"\n"
            + "pivot 乙 from 全体\n  where not (元 in (\"svc\"))\n  rows 重さ\n  col 件数 = count()\n";
        var wb = new Workbook(Reading
            + "check \"ne\" count(全体 where 元 != \"svc\") = 0\n"
            + "check \"in\" count(全体 where 元 in (\"app\")) = 0\n"
            + "check \"or\" count(全体 where 元 = \"app\" or 元 = \"nothing\") = 0\n"
            + "check \"表\" count(甲) = 0\n"
            + "check \"ピボット\" sum(乙.件数) = 0\n"
            + "check \"subset\" count(部分) = 0\n"
            + "check \"ある\" count(全体 where 元 = \"svc\") = 2\n"
            + "check \"辿れない\" count(全体 where 元 = first(svc where 内容 = \"nothing\").内容 ?? \"app\") = 0\n"
            + "check \"全部\" count(全体 where 内容 has \"x\") = 0\n", dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        foreach (var label in new[] { "ne", "in", "or", "表", "ピボット", "subset" })
            Assert.Equal((label, Telling.Nothing), (label, wb.Checks.Single(c => c.Decl.Label == label).Tells));
        Assert.Equal(Telling.All, wb.Checks.Single(c => c.Decl.Label == "ある").Tells);
        // (Kept to some sources in a way not followed, an aggregate within, where one of them is not there: `✓?`, not a
        // plain ✓. Of all of them, with nothing said of which, a ✓ as ever: it holds of the rows there are. §11.292 E.)
        Assert.Equal(Telling.All, wb.Checks.Single(c => c.Decl.Label == "全部").Tells);
        Assert.Equal(Telling.Less, wb.Checks.Single(c => c.Decl.Label == "辿れない").Tells);
    }

    // 11. How often the rows are written (`gap usual`) is of the times there are: one row whose time failed made every
    // row of the log a mistake, and is now its own (and its next's, whose gap is from it).
    [Fact]
    public void A_time_that_failed_is_its_own_mistake_and_not_the_rhythm_of_all()
    {
        var dir = TestDirs.New();
        var lines = new System.Text.StringBuilder("時刻,内容\n");
        var at = new DateTime(2027, 1, 1, 10, 0, 0);
        for (int i = 0; i < 30; i++)
        {
            at = at.AddSeconds(i == 15 ? 600 : 10);
            lines.Append(i == 5 ? "bad" : at.ToString("yyyy-MM-dd HH:mm:ss")).Append(",x\n");
        }
        File.WriteAllText(Path.Combine(dir, "log.csv"), lines.ToString());
        var wb = new Workbook("table log from \"log.csv\"\n  col 時刻 : datetime\n  col 始 = runStart(時刻 gap usual)\n", dir);
        var starts = Column(wb, "log", "始");
        Assert.Equal("true", starts[15]);
        Assert.Equal("false", starts[20]);
        Assert.True(starts.Count(s => s.StartsWith('#')) <= 2, string.Join(" ", starts));
    }

    // Low: a deviation of a large offset and small changes is of the changes (the mean as a double lost them).
    [Fact]
    public void A_deviation_of_large_numbers_that_change_a_little_is_of_the_changes()
    {
        var wb = new Workbook("table t\n  col x : number\n  - 1000000000000001\n  - 1000000000000002\n  - 1000000000000003\n"
            + "value s = stdev(t.x)\nvalue v = varp(t.x)\n", TestDirs.New());
        Assert.Equal("1", wb.Format(wb.Values.First(v => v.Name == "s").Value).Trim());
        Assert.StartsWith("0.666", wb.Format(wb.Values.First(v => v.Name == "v").Value).Trim());
    }

    // Low: the error of an x read off a weighted line says the same of weights ten times as large.
    [Fact]
    public void The_error_of_an_x_read_off_a_weighted_line_is_the_same_whatever_the_weights_are_counted_in()
    {
        string Book(int times) => "table 点\n  col x : number\n  col y : number\n  col w : number\n"
            + $"  - 1, 2.1, {1 * times}\n  - 2, 3.9, {2 * times}\n  - 3, 6.2, {1 * times}\n  - 4, 7.8, {3 * times}\n"
            + "fit 線 from 点\n  y y\n  x x\n  weight w\nvalue e = 線.xAtError(5, 2)\n";
        string Error(int times) => new Workbook(Book(times), TestDirs.New()).Values.First(v => v.Name == "e").Value is NumberValue n ? n.N.ToString("0.000000") : "?";
        Assert.NotEqual("?", Error(1));
        Assert.Equal(Error(1), Error(10));
    }

    // Low: only the drive's colon of a Windows path is put back; a name with `%3A` in it stays its own.
    [Fact]
    public void A_path_with_the_letters_of_an_escaped_colon_is_its_own()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal(@"c:\books\a%3Ab.soro", Soro.Lsp.Server.PathOf("file:///c%3A/books/a%253Ab.soro"), ignoreCase: true);
        Assert.Equal(@"c:\books\x.soro", Soro.Lsp.Server.PathOf("file:///c%3A/books/x.soro"), ignoreCase: true);
    }

    // 12. A row whose own time is of another kind than a time (a text where the column of times was calculated) is
    // said by a time's word, not passed over: an empty one alone is a row with no time.
    [Fact]
    public void A_time_of_another_kind_is_said_and_an_empty_one_is_no_time()
    {
        const string Rows = "  - 1, 1\n  - 2, 2\n  - 3, 3\n";
        var said = new Workbook("table t\n  key id\n  col n : number\n  col 時刻 = if(n = 1, 2027-01-01 10:00:00, n = 2, empty, \"x\")\n  time 時刻\n"
            + "  col 後 = count(t where n > 0 after 2027-01-01 09:00:00)\n" + Rows, TestDirs.New());
        Assert.All(Column(said, "t", "後"), v => Assert.StartsWith("#SR303", v));
        var empty = new Workbook("table t\n  key id\n  col n : number\n  col 時刻 = if(n = 1, 2027-01-01 10:00:00, empty)\n  time 時刻\n"
            + "  col 後 = count(t where n > 0 after 2027-01-01 09:00:00)\n" + Rows, TestDirs.New());
        Assert.Equal(["1", "1", "1"], Column(empty, "t", "後"));
    }

    // Low: the row at the end of the runs, with no row beside it, says of a value that is no time what every other row
    // says of one (a mistake), not "the first of a run".
    [Fact]
    public void The_row_at_the_end_of_the_runs_says_a_value_that_is_no_time_as_the_others_do()
    {
        var wb = new Workbook("table t\n  key id\n  col n : number\n  col 時刻 = if(n = 2, 2027-01-01 10:00:00, n = 3, 2027-01-01 10:10:00, \"x\")\n"
            + "  col 始 = runStart(時刻 gap 5min)\n  col 終 = runEnd(時刻 gap 5min)\n  - 1, 1\n  - 2, 2\n  - 3, 3\n  - 4, 4\n", TestDirs.New());
        var starts = Column(wb, "t", "始");
        var ends = Column(wb, "t", "終");
        Assert.StartsWith("#", starts[0]);
        Assert.StartsWith("#", ends[3]);
        Assert.Equal("true", starts[2]);
        Assert.Equal("true", ends[1]);
    }

    // Low: a row whose `by` cannot be told (its cell a mistake) leaves the rows of the pair it may end with the mistake,
    // not every row of the pair: the rows of the other writer ended before it are known.
    [Fact]
    public void A_row_of_a_pair_whose_by_failed_is_its_own_and_not_every_rows_mistake()
    {
        var wb = new Workbook("table app\n  key id\n  col 元 : number\n  col 時刻 : datetime\n  col 動作 : text\n"
            + "  - 1, 1, 2027-01-01 10:00:00, start\n  - 2, 1, 2027-01-01 10:01:00, end\n"
            + "  - 3, 2, 2027-01-01 10:02:00, start\n  - 4, x, 2027-01-01 10:03:00, end\n"
            + "  - 5, 1, 2027-01-01 10:04:00, start\n  - 6, 1, 2027-01-01 10:05:00, end\n"
            + "pair ジョブ from app\n  by 元\n  time 時刻\n  start 開始 = 動作 = \"start\"\n  end 終了 = 動作 = \"end\"\n"
            + "  col 長さ = 終了 - 開始\n  col 終わり = 終了.id\n", TestDirs.New());
        var lengths = Column(wb, "ジョブ", "長さ");
        var ids = Column(wb, "ジョブ", "終わり");
        Assert.Equal(3, lengths.Length);
        Assert.Equal("0:01:00", lengths[0]);
        Assert.Equal("0:01:00", lengths[2]);
        Assert.StartsWith("#", lengths[1]);
        Assert.Equal("2", ids[0]);
        Assert.Equal("6", ids[2]);
        Assert.StartsWith("#", ids[1]);
    }

    // Low, the same of the windows: a row whose `by` or `where` cannot be told is a mistake of the rows whose answer it
    // may stand in (between them and their answer; of cumsum, before them), not of every row; of a file's table too.
    [Fact]
    public void A_window_says_a_row_it_cannot_tell_only_where_it_may_stand_in_the_answer()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "n,g,v\n1,a,1\n2,b,2\n3,a,3\n4,x,4\n5,b,5\n6,a,6\n");
        var wb = new Workbook("table t from \"t.csv\"\n  key n\n  col g : text\n  col v : number\n"
            + "  col gg = if(g = \"x\", 1 / 0, g)\n"
            + "  col 前 = prev(v by gg)\n  col 次 = next(v by gg)\n  col 累 = cumsum(v by gg)\n"
            + "  col 次大 = next(v where if(n = 2, 1 / 0, v) > 0)\n  col w = 7 - n\n  col 次順 = next(n by gg sort w)\n", dir);
        Assert.Equal(["", "", "1", "#", "#", "#"], Column(wb, "t", "前").Select(Short).ToArray());
        Assert.Equal(["3", "#", "#", "#", "", ""], Column(wb, "t", "次").Select(Short).ToArray());
        Assert.Equal(["1", "2", "4", "#", "#", "#"], Column(wb, "t", "累").Select(Short).ToArray());
        Assert.Equal(["#", "3", "4", "5", "6", ""], Column(wb, "t", "次大").Select(Short).ToArray());
        // (In the order of a column, the row of no group stands by its value there: w 3, between a's 1 and 4, b's 2 and 5.)
        Assert.Equal(["", "", "1", "#", "#", "#"], Column(wb, "t", "次順").Select(Short).ToArray());
        static string Short(string s) => s.StartsWith('#') ? "#" : s;
    }

    // Low: the rows of a pivot by numbers are in the order of the numbers though one is empty; the empty one after them.
    [Fact]
    public void The_rows_of_a_pivot_by_numbers_are_in_order_with_an_empty_one_after_them()
    {
        var wb = new Workbook("table t\n  key id\n  col n : number\n  - 1, 3\n  - 2,\n  - 3, 1\n  - 4, 2\n"
            + "pivot p from t\n  rows n\n  col 数 = count()\n", TestDirs.New());
        Assert.Equal(["1", "2", "3", ""], Column(wb, "p", "n"));
    }

    // Low, of a pair whose end is the next to begin: a row that begins one, of a `by` that failed, is a mistake of the
    // rows it may end alone.
    [Fact]
    public void A_pair_ended_by_the_next_says_a_row_of_no_known_by_only_where_it_may_end_one()
    {
        var wb = new Workbook("table app\n  key id\n  col 元 : number\n  col 時刻 : datetime\n"
            + "  - 1, 1, 2027-01-01 10:00:00\n  - 2, 2, 2027-01-01 10:01:00\n  - 3, 1, 2027-01-01 10:02:00\n"
            + "  - 4, x, 2027-01-01 10:03:00\n  - 5, 2, 2027-01-01 10:04:00\n  - 6, 1, 2027-01-01 10:05:00\n"
            + "pair 稼働 from app\n  by 元\n  time 時刻\n  start 開始 = true\n  end 終了 = next\n  col 終わり = 終了.id\n", TestDirs.New());
        var ids = Column(wb, "稼働", "終わり");
        Assert.Equal("3", ids[0]);
        Assert.StartsWith("#", ids[1]);
        Assert.StartsWith("#", ids[2]);
        Assert.Equal("", ids[4]);
    }

    // Low: a side of `and`, `or`, `not` that by its form is no true or false is refused where the formula is read, on
    // either side. `kind = 9 and 5` came to false on every row (the left decided), with nothing said, where `5 and
    // kind = 9` was SR303 on every row.
    [Theory]
    [InlineData("kind = 9 and 5", "'and' needs true/false, but '5' is a number")]
    [InlineData("5 and kind = 9", "'and' needs true/false, but '5' is a number")]
    [InlineData("kind = 1 or \"y\"", "'or' needs true/false, but '\"y\"' is a text")]
    [InlineData("kind = 9 and kind + 1", "'and' needs true/false, but 'kind + 1' is worked out with `+`")]
    [InlineData("not -kind", "'not' needs true/false, but '-kind' is worked out with `-`")]
    public void A_side_of_and_or_not_that_is_no_truth_by_its_form_is_refused_whichever_side(string condition, string said)
    {
        var wb = new Workbook(Logs + $"value n = count(logs where {condition})\n", TestDirs.New());
        var wrong = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("SR111", wrong.Code);
        Assert.Contains(said, wrong.Message);
        // (A question the same: not answered.)
        Assert.Contains(said, Asked(wb, $"logs where {condition}"));
    }

    // What only the row tells is still the row's: a column of numbers beside `and` is SR303 where it is asked.
    [Fact]
    public void A_column_of_numbers_beside_and_is_still_said_by_the_row()
    {
        var wb = new Workbook(Logs + "value n = count(logs where kind = 2 and kind)\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR111");
        Assert.StartsWith("#", wb.Format(wb.Values.First(v => v.Name == "n").Value).Trim());
    }

    // Low: of a pivot of a subset's table, only the subset's name alone is refused (whose rows, the group's or all?);
    // with a condition it is the subset as a table, as `count(logs where …)` is. And the ways it tells to write are
    // ways that can be written: of sum, `sum(エラー.COLUMN)`, not `sum(logs where エラー)`, which sums no column.
    [Fact]
    public void A_subset_named_in_a_pivot_is_refused_alone_and_read_as_a_table_with_a_condition()
    {
        var wb = new Workbook("table logs\n  key id\n  col 種 : text\n  col msg : text\n"
            + "  - 1, a, x\n  - 2, a, ERROR y\n  - 3, b, ERROR z\n  - 4, b, w\n  subset エラー where msg has \"ERROR\"\n"
            + "pivot 種別 from logs\n  rows 種\n  col n = count(エラー)\n  col s = sum(エラー)\n"
            + "  col 条件 = count(エラー where 種 = \"a\")\n  col 各 = count(where エラー)\n", TestDirs.New());
        Assert.Equal(["1", "1"], Column(wb, "種別", "条件"));
        Assert.Equal(["1", "1"], Column(wb, "種別", "各"));
        var said = wb.Diagnostics.Where(d => d.Code == "SR216").Select(d => d.Message).ToList();
        Assert.Equal(2, said.Count);
        Assert.Contains(said, m => m.Contains("of all of them, count(logs where エラー)"));
        Assert.Contains(said, m => m.Contains("of each group's rows, sum(COLUMN where エラー); of all of them, sum(エラー.COLUMN)"));
    }
}
