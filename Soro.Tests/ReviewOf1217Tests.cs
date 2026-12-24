using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the code review of 2026-12-17 found (Soro-Lab reviews/20261217-b136496, DESIGN.md §11.292): the next of a
/// pair's row by its `by`, and what follows it in the review.
/// </summary>
public class ReviewOf1217Tests
{
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];

    static Workbook Calc(string log, string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), log, new UTF8Encoding(false));
        return new Workbook(book, dir);
    }

    const string Format = "table app from \"app.log\"\n  format \"{時刻:datetime} [{発信}] {内容}\"\n";

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    // A column of the row that ends a row of a pair, asked by a question where the book writes none of it: the row is
    // looked for, and is the one the book's own column of it is read from, for every row of the pair.
    [Fact]
    public void The_row_that_ends_one_is_the_same_asked_or_written()
    {
        var random = new Random(1217);
        var at = new DateTime(2026, 12, 1);
        var lines = new StringBuilder();
        for (int i = 0; i < 400; i++)
        {
            at = at.AddSeconds(random.Next(0, 40));
            lines.Append($"{at:yyyy-MM-dd HH:mm:ss} [w{random.Next(4)}] r{i} {(random.Next(3) switch { 0 => "start", 1 => "end", _ => "beat" })}\n");
        }
        var wb = Calc(lines.ToString(), "table app from \"app.log\"\n  format \"{時刻:datetime} [{発信}] {id} {内容}\"\n  col id2 = id\n"
            + "pair ジョブ from app\n  time 時刻\n  by 発信\n  start 開始 = 内容 = \"start\"\n  end 終了 = 内容 = \"end\"\n  col 終わりの行 = 終了.id\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        string ended = Asked(wb, "count(ジョブ where 終了 is not empty)");
        Assert.True(int.Parse(ended[(ended.LastIndexOf(' ') + 1)..]) > 20, ended);
        Assert.EndsWith(ended[ended.LastIndexOf("=>")..], Asked(wb, "count(ジョブ where 終了 is not empty and 終了.id2 = 終わりの行)"));
        Assert.EndsWith("=> 0", Asked(wb, "count(ジョブ where 終了 is empty and 終了.id2 is not empty)"));
    }

    // Two writers that say when they start: A at 10:00, B at 10:01, A again at 11:00. The first of A was over at
    // 10:01, when B began.
    [Fact]
    public void A_row_of_end_next_lasts_until_the_next_of_its_by_begins()
    {
        var wb = Calc("2026-12-01 10:00:00 [A] start\n2026-12-01 10:00:30 [A] work\n2026-12-01 10:01:00 [B] start\n"
            + "2026-12-01 10:02:00 [A] work\n2026-12-01 11:00:00 [A] start\n2026-12-01 11:30:00 [B] work\n",
            Format + "  col 起動の行 = first(起動 where 発信 = this.発信 at this.時刻).at\n"
            + "pair 起動 from app\n  time 時刻\n  by 発信\n  start 開始 = 内容 = \"start\"\n  end 終了 = next\n"
            + "  col 自分 = count(app where 発信 = this.発信 during this)\n  col 全部 = count(app during this)\n"
            + "  col 次まで = count(app during this to next)\n  col 後 = count(app after this)\n");
        // (After a row that has no end, nothing can be said: a mistake, not 0. §11.323.)
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error && !d.Message.Contains("has not ended"));
        // (Every line of a writer is of one of its starts, and of one alone. The last of each has no end.)
        Assert.Equal(["3", "2", "1"], Column(wb, "起動", "自分"));
        Assert.Equal(["4", "4", "2"], Column(wb, "起動", "全部"));
        Assert.Equal(["4", "4", "2"], Column(wb, "起動", "次まで"));
        Assert.Equal(["2", "#SR303", "#SR303"], Column(wb, "起動", "後"));
        Assert.Equal(["app.log:1", "app.log:1", "app.log:3", "app.log:1", "app.log:5", "app.log:3"], Column(wb, "app", "起動の行"));
    }

    // Two of one writer that begin at the same time: neither is the next of the other. Both last until the one that
    // begins later, and a line between is of both; the two that begin together last, at the end, have no end.
    [Fact]
    public void Rows_of_end_next_that_begin_together_last_until_the_one_that_begins_later()
    {
        var wb = Calc("2026-12-01 10:00:00 [A] start\n2026-12-01 10:00:00 [A] start\n2026-12-01 10:00:30 [A] work\n2026-12-01 10:01:00 [B] start\n"
            + "2026-12-01 11:00:00 [A] start\n2026-12-01 11:30:00 [A] work\n2026-12-01 12:00:00 [B] start\n2026-12-01 12:00:00 [B] start\n2026-12-01 12:30:00 [B] work\n",
            Format + "  col 起動の数 = count(起動 where 発信 = this.発信 at this.時刻)\n"
            + "pair 起動 from app\n  time 時刻\n  by 発信\n  start 開始 = 内容 = \"start\"\n  end 終了 = next\n"
            + "  col 自分 = count(app where 発信 = this.発信 during this)\n  col 次まで = count(app where 発信 = this.発信 during this to next)\n"
            + "  col 後 = count(app where 発信 = this.発信 after this)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error && !d.Message.Contains("has not ended"));
        // (The rows of the pair: A, A, B, A, B, B. Of A's two at 10:00, each has both starts and the work; of B's two
        // at 12:00, each both starts and the work, with nothing after.)
        Assert.Equal(["3", "3", "1", "2", "3", "3"], Column(wb, "起動", "自分"));
        Assert.Equal(Column(wb, "起動", "自分"), Column(wb, "起動", "次まで"));
        Assert.Equal(["2", "2", "3", "#SR303", "#SR303", "#SR303"], Column(wb, "起動", "後"));
        Assert.Equal(["2", "2", "2", "1", "1", "1", "2", "2", "2"], Column(wb, "app", "起動の数"));
    }

    // A pair that says what ends one: the row that did not end is the one whose `by` began another before it ended, and
    // it lasts until that one begins. Of a `by` that begins nothing more (a job by its id), until the next of the pair.
    [Fact]
    public void A_row_that_did_not_end_lasts_until_the_next_of_its_by_or_else_of_the_pair()
    {
        const string pair = "pair ジョブ from app\n  time 時刻\n  by 発信\n  start 開始 = 内容 = \"start\"\n  end 終了 = 内容 = \"stop\"\n"
            + "  col 行数 = count(app during this)\n  col 次まで = count(app during this to next)\n";
        var writers = Calc("2026-12-01 10:00:00 [A] start\n2026-12-01 10:01:00 [B] start\n2026-12-01 10:05:00 [B] stop\n"
            + "2026-12-01 11:00:00 [A] start\n2026-12-01 11:10:00 [A] stop\n2026-12-01 11:20:00 [B] start\n", Format + pair);
        Assert.DoesNotContain(writers.Diagnostics, d => d.Severity == Severity.Error);
        // (A, not ended: until A begins again at 11:00, three lines. B, ended at 10:05: two, and four until B begins
        // again. A, ended: two, and as many until the next of the pair, A beginning nothing more. B, not ended, the
        // last of all: no end.)
        Assert.Equal(["3", "2", "2", "1"], Column(writers, "ジョブ", "行数"));
        Assert.Equal(["3", "4", "2", "1"], Column(writers, "ジョブ", "次まで"));
        var ids = Calc("2026-12-01 10:00:00 [J1] start\n2026-12-01 10:05:00 [J1] work\n2026-12-01 10:10:00 [J2] start\n"
            + "2026-12-01 10:15:00 [J1] late\n2026-12-01 10:20:00 [J2] stop\n", Format + pair);
        Assert.Equal(["2", "3"], Column(ids, "ジョブ", "行数"));
    }

    // Claims of a case that sent no log of the application (`table app? from …`), each a ✓ before: one written under
    // that table, asked of no row; one of the table of all the logs, kept to that source; one of two tables, and one
    // through a column that counts the rows of the table that is not there, which hold of less than they say.
    [Fact]
    public void A_claim_that_leans_on_a_log_that_is_not_there_is_no_plain_tick()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "Logs"));
        File.WriteAllText(Path.Combine(dir, "Logs", "svc.log"), "2026-12-01 10:00:00 [INFO] up\n2026-12-01 10:00:30 [ERROR] down\n", new UTF8Encoding(false));
        const string book = "folder logs \"Logs\"\n"
            + "table app? from logs \"app*.log\"\n  format \"{時刻:datetime} [{重さ:level}] {内容}\"\n  col 失敗 = 内容 has \"failed\"\n"
            + "  check \"下\" count(svc where 重さ = \"Fatal\") = 0\n"
            + "table svc from logs \"svc.log\"\n  format \"{時刻:datetime} [{重さ:level}] {内容}\"\n"
            + "table 全体 from app, svc\n  col 元 = source()\n  sort 時刻\n"
            + "pivot 稼働 from svc\n  rows 日 = 時刻.date\n  col アプリ失敗 = count(app where 失敗 during this)\n"
            + "check \"絞る\" count(全体 where 元 = \"app\" and 内容 has \"x\") = 0\n"
            + "check \"両方\" count(svc where 重さ = \"Fatal\") + count(app where 失敗) = 0\n"
            + "check \"列ごし\" all(稼働, アプリ失敗 = 0)\n"
            + "check \"ある\" count(svc where 重さ = \"Fatal\") = 0\n"
            + "check \"全部\" count(全体 where 内容 has \"x\") = 0\n"
            + "page 所見\n  {{ check count(svc where 重さ = \"Fatal\") + count(app where 失敗) = 0 }} {{ check count(全体 where 元 = \"app\") = 0 }} {{ check count(svc where 重さ = \"Fatal\") = 0 }}\n";
        var wb = new Workbook(book, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity is Severity.Error or Severity.Warning);
        Telling Of(string label) => wb.Checks.Single(c => c.Decl.Label == label && c.Passed).Tells;
        Assert.Equal(Telling.Nothing, Of("下"));
        Assert.Equal(Telling.Nothing, Of("絞る"));
        Assert.Equal(Telling.Less, Of("両方"));
        Assert.Equal(Telling.Less, Of("列ごし"));
        Assert.Equal(Telling.All, Of("ある"));
        Assert.Equal(Telling.All, Of("全部"));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR284" && d.Message.Contains("is asked of each row of 'app', of which this folder holds no file"));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR282" && d.Message.Contains("it is of 'svc', 'app', and this folder holds no file of 'app'"));
        Assert.Equal("✓? – ✓", wb.Embedded(wb.Decl.Pages[0].Texts[0].Text).Text.Trim());
        // (Counted with their signs, as the checks are: they were three that hold.)
        Assert.Contains("claims of the texts ({{ check … }}): 3 of 3 hold (1 of them ✓?: see SR282) (1 of them –: see SR275, SR284)", TextReport.Findings(wb));
        // With the log there, they are claims as any.
        File.WriteAllText(Path.Combine(dir, "Logs", "app.log"), "2026-12-01 10:00:10 [INFO] fine\n", new UTF8Encoding(false));
        var there = new Workbook(book, dir);
        Assert.All(there.Checks, c => Assert.Equal((true, Telling.All), (c.Passed, c.Tells)));
    }

    // The first row of all, its time a cell that failed, was the first of a run: no row is before it, and the mistake
    // was taken up by the `or`. A row without a time is of no run, the first row and the last as any other.
    [Fact]
    public void A_row_whose_time_is_none_is_not_where_a_run_begins_or_ends()
    {
        var dir = TestDirs.New();
        const string book = "table t from \"t.csv\"\n  key id\n  col 時刻 : datetime\n  col 始 = runStart(時刻 gap 5min)\n  col 終 = runEnd(時刻 gap 5min)\n";
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,時刻\n1,x\n2,2027-01-01 10:00:00\n3,2027-01-01 10:01:00\n4,2027-01-01 12:00:00\n5,x\n", new UTF8Encoding(false));
        var failed = new Workbook(book, dir);
        Assert.Equal(["#SR320", "#SR320", "false", "true", "#SR320"], Column(failed, "t", "始"));
        Assert.Equal(["#SR320", "false", "true", "#SR320", "#SR320"], Column(failed, "t", "終"));
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,時刻\n1,\n2,2027-01-01 10:00:00\n3,2027-01-01 10:01:00\n4,2027-01-01 12:00:00\n5,\n", new UTF8Encoding(false));
        var none = new Workbook(book, dir);
        Assert.Equal(["#SR301", "true", "false", "true", "#SR301"], Column(none, "t", "始"));
        Assert.Equal(["#SR301", "false", "true", "true", "#SR301"], Column(none, "t", "終"));
    }


    // What is a mistake on every row is said where no row reads it: the column a window is put in order by, the row
    // asking read in a window, and how many rows `last` takes. Behind `true or …` they went by with nothing said.
    [Fact]
    public void A_window_that_no_row_reads_says_what_is_wrong_with_its_order()
    {
        var wb = new Workbook("table t\n  key k\n  col 金額 : number\n  col a = true or cumsum(金額 sort 未知列) > 0\n  col b = true or avg(金額 sort k last this.金額) > 0\n"
            + "  col c = true or cumsum(金額 sort k) > 0\n  col d = true or avg(金額 sort k last 金額) > 0\n  - 1, 10\n  - 2, 20\n", TestDirs.New());
        Assert.Equal(["#SR213", "#SR213"], Column(wb, "t", "a"));
        // (Of the row asking by `this.`: what a window says of any `this.`. A column by its name alone: no number of rows.)
        Assert.Equal(["#SR216", "#SR216"], Column(wb, "t", "b"));
        Assert.Equal(["#SR303", "#SR303"], Column(wb, "t", "d"));
        Assert.Equal(["true", "true"], Column(wb, "t", "c"));
    }

    // Two things of the asking row held against the rows, one empty and one a cell that failed: beside what cannot be
    // said, the mistake is the answer, whichever is written first. With the empty one first it was no row.
    [Fact]
    public void An_empty_bound_does_not_hide_a_bound_that_failed_after_it()
    {
        (string Name, string Where)[] conditions =
        [
            ("空が先", "金額 > this.空 and 金額 < this.壊"), ("壊が先", "金額 < this.壊 and 金額 > this.空"),
            ("二列", "金額 > this.空 and 数 < this.壊"), ("二列_逆", "数 < this.壊 and 金額 > this.空"),
            ("等しい", "種別 = this.種別 and 金額 > this.空 and 数 < this.壊"),
        ];
        var book = new StringBuilder("table 明細\n  key id\n  col 金額 : number\n  col 数 : number\n  col 種別\n  - 1, 50, 1, a\n  - 2, 80, 2, a\n  - 3, , 3, b\n"
            + "table q\n  key n\n  col 元\n  col 空 : number\n  col 種別\n  col 壊 = number(元)\n");
        foreach (var (name, where) in conditions)
            book.Append($"  col {name} = count(明細 where {where})\n  col {name}_each = count(明細 where ({where}) or false)\n  col {name}初 = first(明細 where {where}).id\n");
        // (The first row asks with both; the second with an empty one and a mistake; the third with a number and a mistake.)
        book.Append("  - 1, 100, 10, a\n  - 2, x, , a\n  - 3, x, 10, a\n");
        var wb = new Workbook(book.ToString(), TestDirs.New());
        foreach (var (name, _) in conditions)
        {
            Assert.Equal(Column(wb, "q", name + "_each"), Column(wb, "q", name));
            Assert.Equal("#SR303", Column(wb, "q", name)[1]);
            Assert.Equal("#SR303", Column(wb, "q", name + "初")[1]);
            Assert.DoesNotContain("#", Column(wb, "q", name)[0]);
        }
    }

    static string Said(Workbook wb, string table, int row, string column) =>
        wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!) is ErrorValue e ? $"#{e.Code}: {e.Message}" : Cell(wb, table, row, column);

    // An empty bound with no mistake beside it is as it was: no row is past what is not there, and nothing is wrong.
    // And where it is the rows looked at that fail (a part of the condition that reads the row alone), what is said
    // is what the first row to fail says, as when every row is asked in turn: the count, the first row and the last.
    [Fact]
    public void An_empty_bound_alone_is_no_row_and_a_row_that_fails_says_what_it_says_asked_in_turn()
    {
        (string Name, string Where)[] conditions =
        [
            ("間", "金額 > this.下 and 金額 < this.上"), ("間_逆", "金額 < this.上 and 金額 > this.下"),
            ("二列", "金額 > this.下 and 数 < this.上"), ("等しい", "種別 = this.種別 and 金額 > this.下 and 数 < this.上"),
            ("読", "金額 > this.下 and 読 > 0"), ("読が先", "読 > 0 and 金額 > this.下"),
            ("間と読", "金額 > this.下 and 金額 < this.上 and 読 > 0"), ("二列と読", "金額 > this.下 and 数 < this.上 and 読 > 0"),
            ("等しいと読", "種別 = this.種別 and 金額 > this.下 and 読 > 0"),
        ];
        // (Of the rows looked at, the second and the third have a `文` that is no number, each its own: `読` fails on them,
        // and says which.)
        var book = new StringBuilder("table 明細\n  key id\n  col 金額 : number\n  col 数 : number\n  col 種別\n  col 文\n  col 読 = number(文)\n"
            + "  - 1, 50, 1, a, 5\n  - 2, 80, 2, a, x\n  - 3, 60, 3, a, y\n  - 4, 90, 4, b, 7\n  - 5, , 5, b, 8\n"
            + "table q\n  key n\n  col 下 : number\n  col 上 : number\n  col 種別\n");
        foreach (var (name, where) in conditions)
            foreach (var (how, said) in new[] { ("", where), ("_each", $"({where}) or false") })
                book.Append($"  col {name}数{how} = count(明細 where {said})\n  col {name}初{how} = first(明細 where {said}).id\n  col {name}終{how} = last(明細 where {said}).id\n");
        // (The first three ask with a bound that is empty, or both; the others with numbers: all the rows, the two that
        // fail alone, the one that fails first and a row that does not, and none.)
        book.Append("  - 1, , 100, a\n  - 2, 10, , a\n  - 3, , , a\n  - 4, 10, 100, a\n  - 5, 55, 85, a\n  - 6, 70, 100, a\n  - 7, 95, 100, b\n");
        var wb = new Workbook(book.ToString(), TestDirs.New());
        int askers = wb.FindTable("q")!.RowCount;
        var apart = new List<string>();
        foreach (var (name, _) in conditions)
            foreach (string of in new[] { "数", "初", "終" })
                for (int r = 0; r < askers; r++)
                {
                    var (found, each) = (Said(wb, "q", r, name + of), Said(wb, "q", r, name + of + "_each"));
                    if (found != each) apart.Add($"{name}{of}, asker {r + 1}: found '{found}', each row asked '{each}'");
                }
        Assert.True(apart.Count == 0, string.Join("\n", apart));
        // An empty bound, and nothing that fails: no row, and no mistake.
        foreach (string name in new[] { "間", "間_逆", "二列", "等しい" })
        {
            Assert.Equal(["0", "0", "0"], Column(wb, "q", name + "数")[..3]);
            Assert.DoesNotContain(Column(wb, "q", name + "初").Concat(Column(wb, "q", name + "終")), v => v.StartsWith('#'));
        }
        // The rows that fail: the one that comes first says it for the count and the first row, the last one for the last.
        var (x, y) = (Said(wb, "明細", 1, "読"), Said(wb, "明細", 2, "読"));
        Assert.StartsWith("#", x);
        Assert.StartsWith("#", y);
        Assert.NotEqual(x, y);
        Assert.Equal("1", Said(wb, "q", 3, "読初"));
        Assert.Equal("4", Said(wb, "q", 3, "読終"));
        foreach (string name in new[] { "読", "読が先", "間と読", "二列と読", "等しいと読" })
        {
            Assert.StartsWith("#", Said(wb, "q", 4, name + "数"));
            Assert.Equal(x, Said(wb, "q", 4, name + "初"));
        }
        // (Between 55 and 85, or of the kind `a` past 55, the rows are those two alone.)
        Assert.Equal(y, Said(wb, "q", 4, "間と読終"));
        Assert.Equal(y, Said(wb, "q", 4, "等しいと読終"));
        Assert.Equal("4", Said(wb, "q", 4, "読終"));
        Assert.Equal("0", Said(wb, "q", 6, "読数"));
    }

    // Rows whose time is a cell that failed (and rows with none): what a condition that says a time comes to, found by
    // the times in order, against the same condition written so that every row is asked. A row whose time failed was
    // a row with no time, after nothing and before nothing, and an error written on it was counted by nobody.
    [Fact]
    public void A_row_whose_time_failed_says_so_where_a_time_is_asked_of_it()
    {
        const int N = 120;
        var csv = new StringBuilder("id,時刻,内容,組\n");
        var start = new DateTime(2027, 1, 1);
        for (int i = 0; i < N; i++)
        {
            // (A time that is none on two rows of group 1, one of them an error; no time on every eleventh row.)
            string time = i is 40 or 77 ? "x" : i % 11 == 5 ? "" : start.AddMinutes(i * 7 % N).ToString("yyyy-MM-dd HH:mm:ss");
            csv.Append($"r{i},{time},{(i == 40 || i % 4 == 0 ? "error" : "ok")},{(i is 40 or 77 ? 1 : i % 3)}\n");
        }
        var asking = new StringBuilder("n,時刻,組\n");
        for (int i = 0; i < 30; i++) asking.Append($"{i},{start.AddMinutes(i * 4):yyyy-MM-dd HH:mm:ss},{i % 3}\n");
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "q.csv"), asking.ToString(), new UTF8Encoding(false));
        (string Name, string Fast, string Each)[] conditions =
        [
            ("後", "内容 = \"error\" after this.時刻", "(内容 = \"error\" and 時刻 > this.時刻) or false"),
            ("前", "内容 = \"error\" before this.時刻", "(内容 = \"error\" and 時刻 < this.時刻) or false"),
            ("近く", "内容 = \"error\" around this.時刻 within 20min", "(内容 = \"error\" and 時刻 >= this.時刻 - 20min and 時刻 <= this.時刻 + 20min) or false"),
            ("組後", "組 = this.組 after this.時刻", "(組 = this.組 and 時刻 > this.時刻) or false"),
            ("組前", "内容 = \"error\" and 組 = this.組 before this.時刻 within 1h", "(内容 = \"error\" and 組 = this.組 and 時刻 < this.時刻 and 時刻 >= this.時刻 - 1h) or false"),
            ("その時", "組 = this.組 at this.時刻", "(組 = this.組 and 時刻 = this.時刻) or false"),
        ];
        var book = new StringBuilder("table t from \"t.csv\"\n  key id\n  col 時刻 : datetime\n  col 組 : int\n"
            + "table q from \"q.csv\"\n  key n\n  col 時刻 : datetime\n  col 組 : int\n");
        foreach (var (name, fast, each) in conditions)
            foreach (var (how, said) in new[] { ("", fast), ("_each", each) })
                book.Append($"  col {name}数{how} = count(t where {said})\n  col {name}初{how} = first(t where {said}).id\n  col {name}終{how} = last(t where {said}).id\n");
        var wb = new Workbook(book.ToString(), dir);
        var apart = new List<string>();
        foreach (var (name, _, _) in conditions)
            foreach (string of in new[] { "数", "初", "終" })
            {
                var (found, each) = (Column(wb, "q", name + of), Column(wb, "q", name + of + "_each"));
                for (int r = 0; r < found.Length; r++)
                    if (each[r] != found[r]) { apart.Add($"{name}{of}, row {r}: found '{found[r]}', each row asked '{each[r]}'"); break; }
            }
        Assert.True(apart.Count == 0, string.Join("\n", apart));
        // (The error on a row whose time failed: every count of the errors after a time says the mistake. Held against
        // the group as well, the rows of the other groups say a number.)
        Assert.All(Column(wb, "q", "後数"), v => Assert.StartsWith("#", v));
        Assert.Contains(Column(wb, "q", "組後数"), v => v.StartsWith('#'));
        Assert.Contains(Column(wb, "q", "組後数"), v => !v.StartsWith('#'));
    }

    // A row of a pivot lasts from the first of its rows to the last: with a time that failed among them, that is not
    // known. It was a row with no time, and nothing was `during` it.
    [Fact]
    public void A_row_of_a_pivot_with_a_time_that_failed_among_its_rows_says_so()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,時刻,組\n1,2027-01-01 10:00:00,a\n2,x,a\n3,2027-01-01 10:10:00,a\n4,2027-01-01 11:00:00,b\n5,2027-01-01 11:05:00,b\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "u.csv"), "id,時刻\n1,2027-01-01 10:05:00\n2,2027-01-01 11:00:00\n3,2027-01-01 11:05:00\n", new UTF8Encoding(false));
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col 時刻 : datetime\ntable u from \"u.csv\"\n  key id\n  col 時刻 : datetime\n"
            + "pivot p from t\n  rows 組\n  col 行数 = count(u during this)\n", dir);
        string[] counted = Column(wb, "p", "行数");
        Assert.StartsWith("#", counted[0]);
        Assert.Equal("2", counted[1]);
    }

    // Whether a row begins one could not be told of one row (its 数 is no number): how long the others lasted is then
    // not known, and is not said as if that row began none.
    [Fact]
    public void The_next_of_a_pair_is_not_known_where_a_start_could_not_be_told()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "時刻,内容,数\n2026-12-01 10:00:00,start,1\n2026-12-01 10:01:00,work,1\n"
            + "2026-12-01 10:02:00,start,x\n2026-12-01 10:03:00,work,1\n2026-12-01 10:04:00,start,1\n2026-12-01 10:05:00,stop,1\n", new UTF8Encoding(false));
        var wb = new Workbook("table t from \"t.csv\"\n  col 時刻 : datetime\n  col 数 : int\n"
            + "pair 起動 from t\n  time 時刻\n  start 開始 = 内容 = \"start\" and 数 > 0\n  end 終了 = 内容 = \"stop\"\n  col 行数 = count(t during this)\n", dir);
        // (Which row ends which is told by the rows that begin or end one, and that row may be either: the row begun
        // before it does not say how long it lasted. The one begun after it does: it ends by the stop after it, whatever
        // that row was (code review of 2026-12-21, low). The row itself is left out of the pair, and said.)
        Assert.Equal(["#SR320", "2"], Column(wb, "起動", "行数"));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR233");
        var next = new Workbook("table t from \"t.csv\"\n  col 時刻 : datetime\n  col 数 : int\n"
            + "pair 起動 from t\n  time 時刻\n  start 開始 = 内容 = \"start\" and 数 > 0\n  end 終了 = next\n  col 行数 = count(t during this)\n", dir);
        Assert.Equal(["#SR320", "2"], Column(next, "起動", "行数"));
    }
}
