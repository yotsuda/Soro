using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the code review of 0.3.1 found (Soro-Lab reviews/20261216-v0.3.1, DESIGN.md §11.267): the ways that find rows
/// without asking each of them against the rows a part of the condition cannot be said of, cumsum over a first number
/// of any unit, the first and the last of a pivot's rows at a time, a pair whose end is a cell that failed, and
/// `this.` in what is read where the formula stands.
/// </summary>
public class ReviewOf031Tests
{
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];

    [Fact]
    public void The_book_of_the_review_says_the_mistake_whichever_part_is_written_first()
    {
        // (The row asking holds a 種別 that failed; the one row of 明細 not under 100 has no 金額: what cannot be said
        // beside what failed is the failure. It was 0, and no row.)
        var wb = new Workbook("table 明細\n  key id\n  col 金額 : number\n  col 種別 : number\n  - 1, , 1\n  - 2, 50, 1\n  - 3, 80, 2\n"
            + "table q\n  key n\n  col 元\n  col 種別 = number(元)\n"
            + "  col 件数 = count(明細 where 金額 > 100 and 種別 = this.種別)\n  col 件数_逆 = count(明細 where 種別 = this.種別 and 金額 > 100)\n"
            + "  col 最初 = first(明細 where 金額 > 100 and 種別 = this.種別).id\n  - 1, 1\n  - 2, x\n", TestDirs.New());
        Assert.Equal(["0", "#SR303"], Column(wb, "q", "件数"));
        Assert.Equal(["0", "#SR303"], Column(wb, "q", "件数_逆"));
        Assert.Equal(["", "#SR303"], Column(wb, "q", "最初"));
    }

    [Fact]
    public void Rows_a_part_cannot_be_said_of_are_asked_where_another_part_may_fail_on_them()
    {
        // 240 rows with amounts and groups that are empty or no numbers, asked by rows whose own group and bound are
        // empty or no numbers too: each column that finds its rows without asking each against the same condition
        // written so that every row is asked (`… or false`, the same on every row).
        const int N = 240;
        var csv = new StringBuilder("id,時刻,金額,組,目\n");
        var start = new DateTime(2027, 1, 1);
        for (int i = 0; i < N; i++)
        {
            // (Few cells that are no numbers, and a group that is none only beside an amount that is small: a row
            // every row that asks would say the mistake of leaves no answer but that one.)
            string amount = i % 7 == 3 ? "" : i is 5 or 131 ? "x" : (i * 13 % 200).ToString();
            string group = i % 11 == 4 ? "" : i % 7 != 3 && i * 13 % 200 < 12 ? "x" : (i * 3 % 5).ToString();
            csv.Append($"r{i},{start.AddMinutes(i * 37 % N):yyyy-MM-dd HH:mm:ss},{amount},{group},{i * 7 % 5}\n");
        }
        var asking = new StringBuilder("n,時刻,組,下限\n");
        for (int i = 0; i < 60; i++)
        {
            string group = i % 5 == 1 ? "x" : i % 9 == 2 ? "" : (i % 5).ToString();
            string least = i % 6 == 4 ? "x" : i % 10 == 3 ? "" : (i * 17 % 150).ToString();
            asking.Append($"{i},{start.AddMinutes(i * 4):yyyy-MM-dd HH:mm:ss},{group},{least}\n");
        }
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "q.csv"), asking.ToString(), new UTF8Encoding(false));
        (string Name, string Fast, string Each)[] conditions =
        [
            ("同じ", "金額 > 100 and 組 = this.組", "(金額 > 100 and 組 = this.組) or false"),
            ("逆", "組 = this.組 and 金額 > 100", "(組 = this.組 and 金額 > 100) or false"),
            ("上", "目 > 2 and 金額 > this.下限", "(目 > 2 and 金額 > this.下限) or false"),
            ("両方", "金額 > this.下限 and 組 = this.組", "(金額 > this.下限 and 組 = this.組) or false"),
            ("三つ", "目 > 2 and 金額 > this.下限 and 組 = this.組", "(目 > 2 and 金額 > this.下限 and 組 = this.組) or false"),
            ("後", "金額 > 100 and 組 = this.組 after this.時刻", "(金額 > 100 and 組 = this.組 and 時刻 > this.時刻) or false"),
            ("近く", "金額 > 100 and 組 + this.組 > 3 around this.時刻 within 20min", "(金額 > 100 and 組 + this.組 > 3 and 時刻 >= this.時刻 - 20min and 時刻 <= this.時刻 + 20min) or false"),
            ("その時", "金額 > 100 and 組 + this.組 > 3 at this.時刻", "(金額 > 100 and 組 + this.組 > 3 and 時刻 = this.時刻) or false"),
            // (No amount is over 1000: the rows that may fail are those without an amount alone.)
            ("無", "金額 > 1000 and 組 = this.組", "(金額 > 1000 and 組 = this.組) or false"),
            ("無上", "金額 > this.下限 + 1000 and 組 = this.組", "(金額 > this.下限 + 1000 and 組 = this.組) or false"),
            ("無後", "金額 > 1000 and 組 = this.組 after this.時刻", "(金額 > 1000 and 組 = this.組 and 時刻 > this.時刻) or false"),
            ("無近く", "金額 > 1000 and 組 + this.組 > 3 around this.時刻 within 20min", "(金額 > 1000 and 組 + this.組 > 3 and 時刻 >= this.時刻 - 20min and 時刻 <= this.時刻 + 20min) or false"),
            ("無その時", "金額 > 1000 and 組 + this.組 > 3 at this.時刻", "(金額 > 1000 and 組 + this.組 > 3 and 時刻 = this.時刻) or false"),
        ];
        var book = new StringBuilder("table t from \"t.csv\"\n  key id\n  col 時刻 : datetime\n  col 金額 : int\n  col 組 : int\n  col 目 : int\n"
            + "table q from \"q.csv\"\n  key n\n  col 時刻 : datetime\n  col 組 : int\n  col 下限 : int\n");
        foreach (var (name, fast, each) in conditions)
            foreach (var (how, said) in new[] { ("", fast), ("_each", each) })
                book.Append($"  col {name}数{how} = count(t where {said})\n  col {name}初{how} = first(t where {said}).id\n  col {name}終{how} = last(t where {said}).id\n");
        var wb = new Workbook(book.ToString(), dir);
        var (apart, alike) = (new List<string>(), new List<string>());
        foreach (var (name, _, _) in conditions)
            foreach (string of in new[] { "数", "初", "終" })
            {
                var (found, each) = (Column(wb, "q", name + of), Column(wb, "q", name + of + "_each"));
                for (int r = 0; r < found.Length; r++)
                    if (each[r] != found[r]) { apart.Add($"{name}{of}, row {r}: found '{found[r]}', each row asked '{each[r]}'"); break; }
                // (Some of each: rows that say a mistake, and rows that say something.)
                if (!(found.Any(v => v.StartsWith('#')) && found.Any(v => !v.StartsWith('#')))) alike.Add($"{name}{of}: {string.Join(" ", found)}");
            }
        Assert.True(apart.Count == 0, string.Join("\n", apart));
        Assert.True(alike.Count == 0, string.Join("\n", alike));
    }

    [Fact]
    public void Cumsum_holds_each_number_against_the_first_that_says_a_unit()
    {
        // (The first, the sum of no rows, is 0 of any unit: 1円 and 1ドル after it were added to 2円.)
        var wb = new Workbook("table 空表\n  key k\n  col x = 1\ntable t\n  key k\n  col v = if(k = 1, sum(空表.x), if(k = 2, 1円, 1ドル))\n  col c = cumsum(v)\n  - 1\n  - 2\n  - 3\nunit 円\nunit ドル\n", TestDirs.New());
        Assert.Equal(["0 円", "1 円", "#SR302"], Column(wb, "t", "c"));
    }

    [Fact]
    public void The_first_of_a_pivots_rows_at_a_time_is_the_first_as_the_pivot_lists_them()
    {
        // Groups that overlap in time, listed by how many rows they have, the most first; `比` fails where a group
        // has three rows. Against the same condition asked of each row in the order the pivot lists them.
        var csv = new StringBuilder("id,時刻,組\n");
        var start = new DateTime(2027, 1, 1);
        int[] sizes = [5, 3, 7, 2, 3, 6, 4, 3, 8, 1];
        int id = 0;
        for (int g = 0; g < sizes.Length; g++)
            for (int i = 0; i < sizes[g]; i++) csv.Append($"r{id++},{start.AddMinutes(g * 3 + i * 10):yyyy-MM-dd HH:mm:ss},g{g}\n");
        var asking = new StringBuilder("n,時刻\n");
        for (int i = 0; i < 30; i++) asking.Append($"{i},{start.AddMinutes(i * 3):yyyy-MM-dd HH:mm:ss}\n");
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "q.csv"), asking.ToString(), new UTF8Encoding(false));
        var all = new List<string>();
        foreach (string order in new[] { "  sort 数 desc\n", "  sort 数\n", "  sort 数 desc\n  top 6\n", "" })
        {
            var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col 時刻 : datetime\n"
                + "pivot p from t\n  rows 組\n  col 数 = count()\n  col 始 = min(時刻)\n  col 終 = max(時刻)\n  col 比 = 1 / (数 - 3)\n" + order
                + "table q from \"q.csv\"\n  key n\n  col 時刻 : datetime\n"
                + "  col 初 = first(p where 比 > 0 at this.時刻).組\n  col 初_each = first(p where (比 > 0 and 始 <= this.時刻 and 終 >= this.時刻) or false).組\n"
                + "  col 終 = last(p where 比 > 0 at this.時刻).組\n  col 終_each = last(p where (比 > 0 and 始 <= this.時刻 and 終 >= this.時刻) or false).組\n", dir);
            foreach (string of in new[] { "初", "終" })
            {
                var (found, each) = (Column(wb, "q", of), Column(wb, "q", of + "_each"));
                for (int r = 0; r < found.Length; r++) Assert.True(each[r] == found[r], $"{order.Trim()}: {of}, row {r}: found {found[r]}, each row asked {each[r]}");
                all.AddRange(found);
            }
        }
        // (Some of each: rows that say the mistake, and rows that say a group.)
        Assert.Contains(all, v => v.StartsWith('#'));
        Assert.Contains(all, v => v.StartsWith('g'));
    }

    [Fact]
    public void A_row_of_a_pair_whose_end_failed_says_so_and_is_not_one_still_going_on()
    {
        // Job b ends on a line whose time is no time: the cell of its end fails. It was taken as one that did not end,
        // and every moment until c began was `at` it.
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), "時刻,何,名\n2027-01-01 10:00:00,start,a\n2027-01-01 10:05:00,end,a\n2027-01-01 10:10:00,start,b\nx,end,b\n"
            + "2027-01-01 10:30:00,start,c\n2027-01-01 10:40:00,end,c\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "q.csv"), "n,時刻\n1,2027-01-01 10:02:00\n2,2027-01-01 10:20:00\n3,2027-01-01 10:35:00\n4,2027-01-01 10:50:00\n", new UTF8Encoding(false));
        var wb = new Workbook("table log from \"log.csv\"\n  col 時刻 : datetime\n"
            + "pair ジョブ from log\n  start 開始 = 何 = \"start\"\n  end 終了 = 何 = \"end\"\n  by 名\n"
            + "table q from \"q.csv\"\n  key n\n  col 時刻 : datetime\n"
            + "  col 中 = count(ジョブ at this.時刻)\n  col 済みの中 = count(ジョブ where 終了 is not empty at this.時刻)\n  col どれ = first(ジョブ at this.時刻).名\n"
            + "  col 間 = count(log during first(ジョブ where 名 = \"b\"))\n", dir);
        var ends = Column(wb, "ジョブ", "終了");
        Assert.StartsWith("#", ends[1]);
        // (The mistake, on every row that asks: `at` cannot be said of b whatever the moment. A job that ended before
        // is found first, and is the answer of `first`.)
        Assert.All(Column(wb, "q", "中"), v => Assert.StartsWith("#", v));
        Assert.All(Column(wb, "q", "済みの中"), v => Assert.StartsWith("#", v));
        Assert.Equal("a", Cell(wb, "q", 0, "どれ"));
        Assert.StartsWith("#", Cell(wb, "q", 1, "どれ"));
        Assert.StartsWith("#", Cell(wb, "q", 2, "どれ"));
        Assert.All(Column(wb, "q", "間"), v => Assert.StartsWith("#", v));
    }

    // (Between the brackets of an aggregate the row that asks is `this` wherever it is written: in the condition, and
    // in what is read once, the time the rows are after, how long `within` is, which percentile. A name alone there
    // was a column of the row that asks, beside `where 組 = this.組` in the same brackets, and `this.` there was
    // refused: DESIGN.md §11.267 E, turned around in §11.276.)
    [Theory]
    [InlineData("count(t where 組 = this.組 after 時刻)", "時刻")]
    [InlineData("count(t where 組 = this.組 before this.時刻 within 幅)", "幅")]
    [InlineData("count(t at 時刻)", "時刻")]
    [InlineData("count(t around 時刻 within 1min)", "時刻")]
    [InlineData("percentile(t.数, 率)", "率")]
    public void A_column_of_the_row_that_asks_is_not_its_name_alone_in_what_an_aggregate_reads_once(string formula, string column)
    {
        var wb = new Workbook("table t\n  key id\n  col 時刻 : datetime\n  col 組\n  col 数 : int\n  col 幅 : timespan\n  col 率 : %\n"
            + $"  col x = {formula}\n  - 1, 2027-01-01 10:00:00, a, 1, 1min, 50%\n", TestDirs.New());
        var said = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains($"'{column}' is a column of 't', whose row asks: of that row, write this.{column}", said.Message);
    }

    [Fact]
    public void What_an_aggregate_reads_once_reads_the_row_that_asks_by_this()
    {
        var wb = new Workbook("table t\n  key id\n  col 時刻 : datetime\n  col 組\n  col 数 : int\n  col 幅 : timespan\n  col 率 : %\n"
            + "  col 後 = count(t where 組 = this.組 after this.時刻)\n"
            + "  col 近く = count(t around this.時刻 within this.幅)\n"
            + "  col その時 = count(t at this.時刻)\n"
            + "  col この行 = count(t at this)\n"
            + "  col 行の後 = count(t after this)\n"
            + "  col 分位 = percentile(t.数, this.率)\n"
            + "  - 1, 2027-01-01 10:00:00, a, 10, 1min, 0%\n  - 2, 2027-01-01 10:01:00, b, 20, 2min, 50%\n"
            + "  - 3, 2027-01-01 10:02:00, a, 30, 1min, 100%\n  - 4, 2027-01-01 10:03:00, b, 40, 1min, 50%\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["1", "1", "0", "0"], Column(wb, "t", "後"));
        Assert.Equal(["2", "4", "3", "2"], Column(wb, "t", "近く"));
        Assert.Equal(["1", "1", "1", "1"], Column(wb, "t", "その時"));
        Assert.Equal(["1", "1", "1", "1"], Column(wb, "t", "この行"));
        Assert.Equal(["3", "2", "1", "0"], Column(wb, "t", "行の後"));
        Assert.Equal(["10", "25", "40", "25"], Column(wb, "t", "分位"));
    }

    [Fact]
    public void How_many_rows_last_takes_is_the_same_for_every_row()
    {
        // (A window is made once for all the rows that ask: `last` takes a number written or a value of the book.)
        string Said(string n) => Assert.Single(new Workbook("value 窓 = 2\ntable t\n  key id\n  col 数 : int\n  col 幅 : int\n"
            + $"  col x = avg(数 sort id last {n})\n  - 1, 1, 2\n  - 2, 3, 2\n", TestDirs.New()).Diagnostics, d => d.Severity == Severity.Error).Message;
        Assert.Contains("`last` takes how many rows, the same for every row", Said("幅"));
        Assert.Contains("`this.` is not read in avg(…)", Said("this.幅"));
        var wb = new Workbook("value 窓 = 2\ntable t\n  key id\n  col 数 : int\n  col x = avg(数 sort id last 窓)\n  - 1, 1\n  - 2, 3\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["", "2"], Column(wb, "t", "x"));
    }

    [Fact]
    public void This_in_an_aggregate_that_says_the_time_is_of_the_row_the_formula_stands_on()
    {
        // (`after first(t where 組 = this.組).時刻`: the aggregate after `after` reads its own rows, and `this.` there
        // is the row that asks it, where the formula stands.)
        var wb = new Workbook("table t\n  key id\n  col 時刻 : datetime\n  col 組\n"
            + "  col 後 = count(t after first(t where 組 = this.組).時刻)\n"
            + "  - 1, 2027-01-01 10:00:00, a\n  - 2, 2027-01-01 10:01:00, b\n  - 3, 2027-01-01 10:02:00, a\n  - 4, 2027-01-01 10:03:00, b\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["3", "2", "3", "2"], Column(wb, "t", "後"));
    }
    [Fact]
    public void Changed_is_of_the_rows_its_where_keeps_this_row_too_and_within_each_by()
    {
        // (Row 3 holds no version: no change, and not what the next is held against. Row 6 is not of the rows the
        // condition keeps: no change among them, where it was held against the last of them. Row 8 is the first of c.)
        var wb = new Workbook("table t\n  key id\n  col 組\n  col 版\n  col 可\n"
            + "  col 変 = changed(版 by 組)\n  col 可の変 = changed(版 where 可 = \"y\" by 組)\n  col 通し = changed(版)\n"
            + "  - 1, a, 1, y\n  - 2, b, 1, y\n  - 3, a, , y\n  - 4, a, 2, y\n  - 5, b, 1, y\n  - 6, b, 2, n\n  - 7, b, 2, y\n  - 8, c, 9, y\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["false", "false", "false", "true", "false", "true", "false", "false"], Column(wb, "t", "変"));
        Assert.Equal(["false", "false", "false", "true", "false", "false", "true", "false"], Column(wb, "t", "可の変"));
        Assert.Equal(["false", "false", "false", "true", "true", "true", "false", "true"], Column(wb, "t", "通し"));
    }

    [Fact]
    public void The_largest_and_the_smallest_leave_out_the_rows_with_no_value_and_say_a_cell_that_failed()
    {
        var wb = new Workbook("table t\n  key id\n  col 組\n  col 量 : int\n"
            + "  - 1, a, \n  - 2, a, 5\n  - 3, a, 9\n  - 4, a, 9\n  - 5, a, 5\n  - 6, a, \n  - 7, b, \n  - 8, c, 3\n  - 9, c, x\n"
            + "table q\n  key 組\n  col 大 = largest(t where 組 = this.組, 量).id\n  col 小 = smallest(t where 組 = this.組, 量).id\n  - a\n  - b\n  - c\n  - d\n", TestDirs.New());
        // (Of several alike, the smallest is the first of them and the largest the last, as `first` and `last` by a
        // column are. A group whose rows hold no value, and one with no rows, have no such row. A cell that is no
        // number is said.)
        Assert.Equal(["4", "", "#SR320", ""], Column(wb, "q", "大"));
        Assert.Equal(["2", "", "#SR320", ""], Column(wb, "q", "小"));
    }
    [Fact]
    public void A_calendar_read_before_its_table_is_made_is_said_of_that_cell_and_not_kept()
    {
        // (The pivot above makes 工程 first, and its 終了 reads the calendar while 休み, which has a `where`, is not
        // made: said of 終了. 開始は営業日 is asked for after, and reads the calendar as it is. The first answer was
        // kept as the calendar, and every cell after said it: random edits, number 226.)
        var wb = new Workbook("pivot p from 工程\n  rows 終了\n  col n = count()\n"
            + "book\n  holidays 休み\ntable 休み\n  key 日付\n  col 日付 : date\n  where 日付 is not empty\n  - 2027-01-01\n"
            + "table 工程\n  key 作業\n  col 開始 : date\n  col 日数 : int\n  col 終了 = workday(開始, 日数 - 1)\n  col 開始は営業日 = isWorkday(開始)\n"
            + "  - a, 2026-12-31, 2\n  - b, 2027-01-01, 1\n", TestDirs.New());
        Assert.All(Column(wb, "工程", "終了"), v => Assert.Equal("#SR215", v));
        Assert.Equal(["true", "false"], Column(wb, "工程", "開始は営業日"));
    }
}