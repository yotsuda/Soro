using System.Globalization;
using System.Text;

namespace Soro.Tests;

/// <summary>
/// `after`, `before` and `within` in a column: each row asks of the rows of a table after or before its own time. They
/// are found among the rows in the order of their times, put so once (DESIGN.md §11.174), and are the rows that asking
/// every row would keep: held here against rows counted one by one, of a table whose times are in no order, with times
/// that are the same and cells that are empty.
/// </summary>
public class RowsInTimeTests
{
    sealed record Row(string Id, DateTime? At, string Kind, int N);

    static List<Row> Rows(int count, bool inOrder)
    {
        var start = new DateTime(2027, 1, 1);
        var rows = new List<Row>();
        for (int i = 0; i < count; i++)
        {
            // (Every seventh at the time of the row before it; every thirteenth with no time; out of order, by a step that goes back and forth.)
            int at = inOrder ? i - (i % 7 == 6 ? 1 : 0) : i * 37 % count - (i % 7 == 6 ? 1 : 0);
            rows.Add(new Row("r" + i, i % 13 == 12 ? null : start.AddSeconds(at * 20), "abc"[i * 5 % 3].ToString(), i % 11));
        }
        return rows;
    }

    static string Csv(List<Row> rows) => "id,at,kind,n\n" + string.Concat(rows.Select(r =>
        $"{r.Id},{r.At?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)},{r.Kind},{r.N}\n"));

    const string Book = """
        value limit = 2027-01-01 00:40:00

        table t from "t.csv"
          col n : int
          col nextB = first(t where kind = "b" after this.at).id
          col lastB = last(t where kind = "b" before this.at).id
          col soon = first(t after this.at within 1min).id
          col later = count(t after this.at)
          col near = count(t after this.at within 1min)
          col justBefore = count(t before this.at within 30s)
          col between = count(t where kind = "a" after this.at before limit)
          col added = sum(n after this.at within 2min)
          col most = max(t.n where n > 3 before this.at within 5min)
          col about = count(t around this.at within 1min)
          col aboutB = any(t where kind = "b" around this.at within 20s)
          col firstAbout = first(t around this.at within 1min).id
          col aboutSoon = count(t around this.at within 2min after this.at)

        table asks
          col when : datetime
          col mine : text
          col about = count(t around this.when within 10min)
          col others = count(t where kind != this.mine around this.when within 10min)
          col firstOther = first(t where kind != this.mine and n + len(this.mine) > 3 around this.when within 10min).id
          col lastOther = last(t where kind != this.mine after this.when within 10min).id
          col after = count(t after this.when)
          col first = first(t where kind = "c" after this.when within 10min).id
          col grace : timespan
          col lastIn = last(t after 2027-01-01 00:00:00 within this.grace).id
          col countIn = count(t after 2027-01-01 00:00:00 within this.grace)
          col countInA = count(t where kind = "a" after 2027-01-01 00:00:00 within this.grace)
          - 2027-01-01 00:00:00, a, 1min
          - 2027-01-01 00:33:20, b, 20min
          - 2030-01-01 00:00:00, c, 5min
        """;

    [Theory]
    [InlineData(300, true)]
    [InlineData(300, false)]
    [InlineData(2500, false)]
    public void Rows_after_and_before_a_rows_time_are_those_asking_every_row_keeps(int count, bool inOrder)
    {
        var rows = Rows(count, inOrder);
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), Csv(rows));
        var wb = new Workbook(Book, dir);
        // (Which rows are after a time that is not there is not known: a count of them is a mistake, not 0. DESIGN.md §11.392.)
        Assert.All(wb.Diagnostics.Where(d => d.Severity == Severity.Error), d => Assert.Equal("SR306", d.Code));
        var t = wb.FindTable("t")!;
        string Cell(TableData table, int r, string column) => wb.Format(wb.GetCell(table, r, table.Find(column)!)).Trim();
        string[] counted = ["later", "near", "justBefore", "between", "added", "about", "aboutB", "aboutSoon"];
        var limit = new DateTime(2027, 1, 1, 0, 40, 0);
        static string Number(IEnumerable<Row> of) => of.Count().ToString("#,##0", CultureInfo.InvariantCulture);

        for (int i = 0; i < rows.Count; i++)
        {
            var at = rows[i].At;
            if (at == null) foreach (var column in counted) Assert.Equal("SR306", Assert.IsType<ErrorValue>(wb.GetCell(t, i, t.Find(column)!)).Code);
            void Counts(string column, string expected) { if (at != null) Assert.Equal(expected, Cell(t, i, column)); }
            // (A row with no time is after nothing and before nothing, and asks of none.)
            IEnumerable<Row> After(TimeSpan? within = null) => at == null ? [] : rows.Where(r => r.At > at && (within == null || r.At <= at + within));
            IEnumerable<Row> Before(TimeSpan? within = null) => at == null ? [] : rows.Where(r => r.At < at && (within == null || r.At >= at - within));
            Assert.Equal(After().FirstOrDefault(r => r.Kind == "b")?.Id ?? "", Cell(t, i, "nextB"));
            Assert.Equal(Before().LastOrDefault(r => r.Kind == "b")?.Id ?? "", Cell(t, i, "lastB"));
            Assert.Equal(After(TimeSpan.FromMinutes(1)).FirstOrDefault()?.Id ?? "", Cell(t, i, "soon"));
            Counts("later", Number(After()));
            Counts("near", Number(After(TimeSpan.FromMinutes(1))));
            Counts("justBefore", Number(Before(TimeSpan.FromSeconds(30))));
            Counts("between", Number(After().Where(r => r.Kind == "a" && r.At < limit)));
            Counts("added", After(TimeSpan.FromMinutes(2)).Sum(r => r.N).ToString("#,##0", CultureInfo.InvariantCulture));
            var over = Before(TimeSpan.FromMinutes(5)).Where(r => r.N > 3).ToList();
            Assert.Equal(over.Count == 0 ? "" : over.Max(r => r.N).ToString(), Cell(t, i, "most"));
            // (`around … within`: on either side of it and at it, so the row itself and those of its very time.)
            IEnumerable<Row> About(TimeSpan within) => at == null ? [] : rows.Where(r => r.At >= at - within && r.At <= at + within);
            Counts("about", Number(About(TimeSpan.FromMinutes(1))));
            Counts("aboutB", About(TimeSpan.FromSeconds(20)).Any(r => r.Kind == "b") ? "true" : "false");
            Assert.Equal(About(TimeSpan.FromMinutes(1)).FirstOrDefault()?.Id ?? "", Cell(t, i, "firstAbout"));
            Counts("aboutSoon", Number(After(TimeSpan.FromMinutes(2))));
        }

        // Asked from another table, by a column of the row that asks.
        var asks = wb.FindTable("asks")!;
        DateTime[] whens = [new(2027, 1, 1), new(2027, 1, 1, 0, 33, 20), new(2030, 1, 1)];
        for (int i = 0; i < whens.Length; i++)
        {
            Assert.Equal(Number(rows.Where(r => r.At > whens[i])), Cell(asks, i, "after"));
            Assert.Equal(Number(rows.Where(r => r.At >= whens[i].AddMinutes(-10) && r.At <= whens[i].AddMinutes(10))), Cell(asks, i, "about"));
            // (And what else the condition holds against the row that asks: the rows of the time, each asked it.)
            string mine = "abc"[i].ToString();
            var about = rows.Where(r => r.At >= whens[i].AddMinutes(-10) && r.At <= whens[i].AddMinutes(10)).ToList();
            Assert.Equal(Number(about.Where(r => r.Kind != mine)), Cell(asks, i, "others"));
            Assert.Equal(about.FirstOrDefault(r => r.Kind != mine && r.N + 1 > 3)?.Id ?? "", Cell(asks, i, "firstOther"));
            Assert.Equal(rows.LastOrDefault(r => r.Kind != mine && r.At > whens[i] && r.At <= whens[i].AddMinutes(10))?.Id ?? "", Cell(asks, i, "lastOther"));
            Assert.Equal(rows.FirstOrDefault(r => r.Kind == "c" && r.At > whens[i] && r.At <= whens[i].AddMinutes(10))?.Id ?? "", Cell(asks, i, "first"));
            // (`within` a column of the row that asks: a length of its own for each row, not the first row's for all. 2nd code review, E.)
            var start = new DateTime(2027, 1, 1);
            var grace = new[] { TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(5) }[i];
            var graced = rows.Where(r => r.At > start && r.At <= start + grace).ToList();
            Assert.Equal(graced.LastOrDefault()?.Id ?? "", Cell(asks, i, "lastIn"));
            Assert.Equal(Number(graced), Cell(asks, i, "countIn"));
            Assert.Equal(Number(graced.Where(r => r.Kind == "a")), Cell(asks, i, "countInA"));
        }
    }

    // `after at` where the table has no column `at`: `at` is the place of the row that asks (`t.csv:12`), and a place is
    // the row written there, as `this` is (of its very time, the rows below it in its file: DESIGN.md §11.363). Found as a
    // time is, not by asking every row where it is: 5,000 rows whose column of times was renamed did not end (run 160 of
    // the random edits; DESIGN.md §11.249).
    [Fact]
    public void Rows_after_the_place_of_the_row_asking_are_those_after_that_row()
    {
        var rows = Rows(6000, false);
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), Csv(rows).Replace("id,at,kind,n", "id,when,kind,n"));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var wb = new Workbook("""
            table t from "t.csv"
              col n : int
              col nextB = first(t where kind = "b" after this.at).id
              col nextB2 = first(t where kind = "b" after this).id
              col justBefore = count(t before this.at within 30s)
              col justBefore2 = count(t before this within 30s)
              col added = sum(n after this.at within 2min)
              col added2 = sum(n after this within 2min)
              col about = count(t around this.at within 1min)
              col about2 = count(t around this.when within 1min)
            """, dir);
        var t = wb.FindTable("t")!;
        string Cell(int r, string column) => wb.Format(wb.GetCell(t, r, t.Find(column)!)).Trim();
        for (int i = 0; i < rows.Count; i++)
        {
            // (A row with no time, named by its place, is no moment: said, as a mark of such a row is.)
            if (rows[i].At == null) { Assert.IsType<ErrorValue>(wb.GetCell(t, i, t.Find("nextB")!)); continue; }
            foreach (string column in new[] { "nextB", "justBefore", "added", "about" }) Assert.Equal(Cell(i, column + "2"), Cell(i, column));
        }
        Assert.Equal("t.csv:2", wb.PlaceName(t, 0));
        // (Rows × rows took minutes; this takes well under a second.)
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"took {clock.Elapsed.TotalSeconds:0.0} s");
    }

    // `count(t.id where kind = mine)` in a column of another table: the rows whose column holds what the row asking
    // holds, looked up in the index of the column. The rows asking every row keeps.
    [Fact]
    public void Rows_whose_column_equals_what_the_row_asking_holds_are_those_asking_every_row_keeps()
    {
        var rows = Rows(900, false);
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), Csv(rows));
        var asking = Enumerable.Range(0, 400).Select(i => (Mine: "abcx"[i % 4].ToString(), Num: i % 13, Blank: "")).ToList();
        File.WriteAllText(Path.Combine(dir, "asks.csv"), "mine,num,blank\n" + string.Concat(asking.Select(a => $"{a.Mine},{a.Num},{a.Blank}\n")));
        var wb = new Workbook("""
            table t from "t.csv"
              col n : int

            table asks from "asks.csv"
              col num : int
              col count = count(t.id where kind = this.mine)
              col turned = count(t.id where this.mine = kind)
              col added = sum(t.n where kind = this.mine and n > 3)
              col first = first(t where kind = this.mine).id
              col last = last(t where n = this.num and kind = "a").id
              col none = count(t.id where kind = this.blank)
              col wrong = count(t.id where n = this.mine)
            """, dir);
        var asks = wb.FindTable("asks")!;
        string Cell(int r, string column) => wb.Format(wb.GetCell(asks, r, asks.Find(column)!)).Trim();
        for (int i = 0; i < asking.Count; i++)
        {
            var (mine, num, _) = asking[i];
            Assert.Equal(rows.Count(r => r.Kind == mine).ToString("#,##0", CultureInfo.InvariantCulture), Cell(i, "count"));
            Assert.Equal(Cell(i, "count"), Cell(i, "turned"));
            Assert.Equal(rows.Where(r => r.Kind == mine && r.N > 3).Sum(r => r.N).ToString("#,##0", CultureInfo.InvariantCulture), Cell(i, "added"));
            Assert.Equal(rows.FirstOrDefault(r => r.Kind == mine)?.Id ?? "", Cell(i, "first"));
            Assert.Equal(rows.LastOrDefault(r => r.N == num && r.Kind == "a")?.Id ?? "", Cell(i, "last"));
            Assert.Equal("0", Cell(i, "none"));
            // (A number held against a text: said, as each row says it.)
            Assert.IsType<ErrorValue>(wb.GetCell(asks, i, asks.Find("wrong")!));
        }
    }

    // `count(t.id where n > num)` in a column of another table: the rows whose column is over (under, between) what the
    // row asking holds, found among the rows in the order of the column. The rows asking every row keeps.
    [Fact]
    public void Rows_whose_column_is_over_or_under_what_the_row_asking_holds_are_those_asking_every_row_keeps()
    {
        var rows = Rows(900, false);
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), Csv(rows));
        var start = new DateTime(2027, 1, 1);
        var asking = Enumerable.Range(0, 300).Select(i => (Num: i % 14 - 1, When: start.AddSeconds(i * 61))).ToList();
        File.WriteAllText(Path.Combine(dir, "asks.csv"), "num,when,blank\n" + string.Concat(asking.Select(a => $"{a.Num},{a.When:yyyy-MM-dd HH:mm:ss},\n")));
        var wb = new Workbook("""
            table t from "t.csv"
              col n : int

            table asks from "asks.csv"
              col num : int
              col top = num + 3
              col over = count(t.id where n > this.num)
              col atLeast = count(t.id where n >= this.num)
              col turned = count(t.id where this.num > n)
              col between = count(t.id where n > this.num and n <= this.top)
              col ofA = sum(t.n where n < this.num and kind = "a")
              col first = first(t where n > this.num).id
              col last = last(t where n <= this.num).id
              col later = count(t.id where at > this.when)
              col none = count(t.id where n > this.blank)
              col wrong = count(t.id where kind > this.num)
            """, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error && d.Column != "wrong");
        var asks = wb.FindTable("asks")!;
        string Cell(int r, string column) => wb.Format(wb.GetCell(asks, r, asks.Find(column)!)).Trim();
        static string Number(int n) => n.ToString("#,##0", CultureInfo.InvariantCulture);
        for (int i = 0; i < asking.Count; i++)
        {
            var (num, when) = asking[i];
            Assert.Equal(Number(rows.Count(r => r.N > num)), Cell(i, "over"));
            Assert.Equal(Number(rows.Count(r => r.N >= num)), Cell(i, "atLeast"));
            Assert.Equal(Number(rows.Count(r => num > r.N)), Cell(i, "turned"));
            Assert.Equal(Number(rows.Count(r => r.N > num && r.N <= num + 3)), Cell(i, "between"));
            Assert.Equal(Number(rows.Where(r => r.N < num && r.Kind == "a").Sum(r => r.N)), Cell(i, "ofA"));
            Assert.Equal(rows.FirstOrDefault(r => r.N > num)?.Id ?? "", Cell(i, "first"));
            Assert.Equal(rows.LastOrDefault(r => r.N <= num)?.Id ?? "", Cell(i, "last"));
            Assert.Equal(Number(rows.Count(r => r.At > when)), Cell(i, "later"));
            Assert.Equal("0", Cell(i, "none"));
            Assert.IsType<ErrorValue>(wb.GetCell(asks, i, asks.Find("wrong")!));
        }
    }

    // What is asked of the rows found so (how many, what a column of them adds up to, its least and most, the first and
    // the last of them), and rows held against the row asking in two ways or more: each beside the same thing written so
    // that every row is asked (one more condition, of the row asking, that always holds and is told by no index). The
    // two must say the same on every row. Times in order and out of it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_is_found_among_the_rows_in_order_is_what_asking_every_row_gives(bool inOrder)
    {
        var rows = Rows(700, inOrder);
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), Csv(rows));
        var start = new DateTime(2027, 1, 1);
        File.WriteAllText(Path.Combine(dir, "asks.csv"), "num,when,mine\n" + string.Concat(Enumerable.Range(0, 260).Select(i => $"{i % 14 - 1},{start.AddSeconds(i * 53):yyyy-MM-dd HH:mm:ss},{"abcx"[i % 4]}\n")));
        // (What is asked, where its conditions go, and the conditions; `after` and `before` stand after them.)
        (string Asked, string Where, string InTime)[] cases =
        [
            ("sum(t.n", "", "after this.when"), ("avg(t.n", "", "before this.when within 10min"), ("max(t.n", "", "after this.when within 5min"), ("min(t.n", "", "before this.when"),
            ("count(t.id", "", "after this.when"), ("count(t.at", "n > 2", "before this.when"), ("sum(t.n", "kind = \"a\"", "after this.when before limit"),
            ("sum(t.n", "n > this.num", ""), ("avg(t.n", "n <= this.num", ""), ("max(t.at", "n > this.num", ""), ("min(t.n", "n >= this.num", ""), ("count(t.at", "n > this.num", ""),
            ("count(t.id", "kind = this.mine and n > this.num", ""), ("sum(t.n", "kind = this.mine and n >= this.num and n < this.top", ""), ("count(t.id", "n > this.num and at > this.when", ""),
            ("count(t.id", "kind = this.mine", "after this.when within 30min"), ("max(t.n", "n > this.num", "after this.when"), ("count(t.id", "kind = this.mine and n = this.num", ""),
            // (A formula of the rows, added up: worked out for each row once.)
            ("sum(t.n * price", "", "after this.when within 10min"), ("max(t.n + price", "n > this.num", ""), ("avg(t.n * 2", "kind = this.mine and n > this.num", ""), ("count(t.n * 2", "", "before this.when"),
            ("min(t.price - t.n", "", "after this.when"),
            ("count(t.id", "", "around this.when within 5min"), ("sum(t.n", "kind = this.mine", "around this.when within 30min"), ("max(t.n", "n > this.num", "around this.when within 10min"),
            ("count(where", "price > avg(price)", ""),
        ];
        var book = new System.Text.StringBuilder("value limit = 2027-01-01 02:00:00\n\ntable t from \"t.csv\"\n  col n : int\n  col price = n * 3\n\ntable asks from \"asks.csv\"\n  col num : int\n  col top = num + 4\n");
        for (int i = 0; i < cases.Length; i++)
        {
            var (asked, where, inTime) = cases[i];
            if (asked == "count(where") { book.Append($"  col f{i} = count(t.id where {where})\n  col s{i} = count(t.id where {where} and this.num + 0 = this.num)\n"); continue; }
            string fast = (where.Length > 0 ? " where " + where : "") + (inTime.Length > 0 ? " " + inTime : "");
            string slow = " where " + (where.Length > 0 ? where + " and " : "") + "this.num + 0 = this.num" + (inTime.Length > 0 ? " " + inTime : "");
            book.Append($"  col f{i} = {asked}{fast})\n  col s{i} = {asked}{slow})\n");
        }
        book.Append("  col r1 = first(t where kind = this.mine and n > this.num).id\n  col q1 = first(t where kind = this.mine and n > this.num and this.num + 0 = this.num).id\n");
        book.Append("  col r2 = last(t where n > this.num after this.when).id\n  col q2 = last(t where n > this.num and this.num + 0 = this.num after this.when).id\n");
        var wb = new Workbook(book.ToString(), dir);
        var asks = wb.FindTable("asks")!;
        string Cell(int r, string column) => wb.Format(wb.GetCell(asks, r, asks.Find(column)!));
        for (int r = 0; r < asks.RowCount; r++)
        {
            for (int i = 0; i < cases.Length; i++) Assert.True(Cell(r, "s" + i) == Cell(r, "f" + i), $"row {r}, {cases[i]}: asked of every row {Cell(r, "s" + i)}, found {Cell(r, "f" + i)}");
            Assert.Equal(Cell(r, "q1"), Cell(r, "r1"));
            Assert.Equal(Cell(r, "q2"), Cell(r, "r2"));
        }
        // (And they say something: not an error on every row.)
        for (int i = 0; i < cases.Length; i++)
            Assert.Contains(Enumerable.Range(0, asks.RowCount), r => wb.GetCell(asks, r, asks.Find("f" + i)!) is not ErrorValue);
    }

    [Fact]
    public void A_table_with_no_column_of_times_says_so_of_a_column_that_asks_after_a_row()
    {
        // The column of times is found by reading cells, and the cell of a column that asks `after` asks for it in
        // turn: as deep as the rows looked at, until every such cell said its formulas were too deep.
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,day,n\n" + string.Concat(Enumerable.Range(0, 3000).Select(i => $"r{i},2027-01-{1 + i % 28:00},{i % 7}\n")));
        var wb = new Workbook("table t from \"t.csv\"\n  col next = first(t where n > 3 after this.day).id\n  col through = next\n  col earlier = count(t before this.day)\n", dir);
        var t = wb.FindTable("t")!;
        for (int r = 0; r < t.RowCount; r += 97)
            foreach (var column in new[] { "next", "earlier" })
                Assert.Equal("SR216", Assert.IsType<ErrorValue>(wb.GetCell(t, r, t.Find(column)!)).Code);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Message.Contains("too deep"));
    }

    [Fact]
    public void The_book_of_many_rows_that_edits_at_random_are_made_to_says_nothing_wrong()
    {
        var desk = new RandomEditTests.Desk("(many rows)", "disk");
        var wb = new Workbook(desk.Book, desk.Dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.ToString()));
    }

    [Fact]
    public void What_the_rest_of_the_condition_says_of_a_row_is_said_as_before()
    {
        // A condition that fails on a row (text held against a number) is an error, as when each row was asked; and one
        // that reads the row that asks is asked of each row.
        var rows = Rows(200, false);
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), Csv(rows));
        var wb = new Workbook("""
            table t from "t.csv"
              col n : int
              col wrong = count(t where kind > 3 after this.at)
              col own = count(t where n > n after at)
            """, dir);
        var t = wb.FindTable("t")!;
        Assert.IsType<ErrorValue>(wb.GetCell(t, 0, t.Find("wrong")!));
    }
}
