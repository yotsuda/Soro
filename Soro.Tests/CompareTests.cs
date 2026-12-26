namespace Soro.Tests;

/// <summary>
/// `compare NAME from TABLE with TABLE on COLUMN`: the rows of two tables held against each other, each beside the one
/// row of the other that holds the same in the `on` columns, and the rows of either that have none. Its columns `state`
/// and `differs` say how they agree; it is a check of the book that they all do. DESIGN.md §11.248.
/// </summary>
public class CompareTests
{
    const string Invoices = "unit 円\ntable 請求\n  col 番号 : text\n  col 顧客 : text\n  col 金額 : 円\n  col 日付 : date\n  col 備考 : text\n"
        + "  - A-1, 山田, 1000, 2026-11-01, 初回\n  - A-2, 鈴木, 2500, 2026-11-02,\n  - A-3, 佐藤, 300, 2026-11-03,\n  - A-4, 山田, 1200, 2026-11-05,\n"
        + "  - A-5, 高橋, 800, 2026-11-06,\n  - A-5, 高橋, 800, 2026-11-06, 二重\n  - , 名無し, 50, 2026-11-07,\n\n";
    const string Payments = "table 入金\n  col 請求番号 : text\n  col 顧客 : text\n  col 入金額 : 円\n  col 日付 : date\n  col 備考 : text\n"
        + "  - A-1, 山田, 1000, 2026-11-10,\n  - A-2, 鈴木, 2400, 2026-11-12,\n  - A-3, 佐藤（株）, 300.4, 2026-11-30,\n  - A-5, 高橋, 800, 2026-11-15,\n  - A-9, 不明, 999, 2026-11-20,\n\n";
    const string Compare = "compare 照合 from 請求 with 入金 on 番号 = 請求番号\n  except 備考\n  same 金額 = 入金額 within 1円\n  same 日付 within 14d\n";

    static Workbook Book(string text) => new(text, TestDirs.New());

    static string[] Cells(Workbook wb, string table, string column)
    {
        var t = wb.FindTable(table)!;
        var c = t.Find(column)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Shown(t, r, c))];
    }

    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code}: {d.Message}"));

    [Fact]
    public void Each_row_goes_with_one_row_of_the_other_and_says_how_the_two_agree()
    {
        var wb = Book(Invoices + Payments + Compare);
        // (The second A-5 finds the one payment taken; the row without a number goes with none; A-9 is of no invoice.)
        Assert.Equal(["same", "differs", "differs", "only in 請求", "same", "only in 請求", "only in 請求", "only in 入金"], Cells(wb, "照合", "state"));
        // (Within a yen and within fourteen days are the same; the note is left out. In the order of the first table's columns.)
        Assert.Equal(["", "金額", "顧客, 日付", "", "", "", "", ""], Cells(wb, "照合", "differs"));
        // What is held against another stands beside it; the two tell first.
        Assert.Equal(["state", "differs", "番号", "請求番号", "顧客", "入金.顧客", "金額", "入金額", "日付", "入金.日付", "備考", "入金.備考"], wb.FindTable("照合")!.Shown.Select(c => c.Name));
        // It is a check of the book, and says how they agree, not a count.
        var check = Assert.Single(wb.Diagnostics);
        Assert.Equal("SR401", check.Code);
        Assert.Contains("\"請求 and 入金 agree\"", check.Message);
        Assert.Contains("2 the same, 2 differ (顧客 1, 金額 1, 日付 1), 3 only in 請求, 1 only in 入金", check.Message);
        var report = TextReport.Render(wb);
        Assert.Contains("compare 照合: 8 rows from 請求 with 入金", report);
        Assert.Contains("paired by 番号 = 請求番号; held against each other: 顧客, 金額 = 入金額 within 1円, 日付 within 14d; not: 備考 (`except`)", report);
    }

    [Fact]
    public void Tables_that_agree_are_a_check_that_holds()
    {
        const string a = "table 昨日\n  key id\n  col 数量 : 個\n  - a, 3\n  - b, 5\n\nunit 個\n";
        var wb = Book(a + a.Replace("昨日", "今日") + "compare 差分 from 昨日 with 今日 on id\n");
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(["same", "same"], Cells(wb, "差分", "state"));
        Assert.Contains("checks: 1 of 1 hold", TextReport.Render(wb));
        Assert.Contains("2 the same", TextReport.Render(wb));
    }

    [Fact]
    public void Where_says_which_rows_are_listed_and_every_row_is_still_held_against_its_other()
    {
        const string yesterday = "table 昨日\n  key id\n  col 名前 : text\n  col 数量 : 個\n  - a, りんご, 3\n  - b, みかん, 5\n  - c, ぶどう, 1\n\nunit 個\n";
        const string today = "table 今日\n  key id\n  col 名前 : text\n  col 数量 : 個\n  col 産地 : text\n  - a, りんご, 3, 青森\n  - b, みかん, 6, 愛媛\n  - d, もも, 2, 山梨\n\nunit 個\n";
        // (A `where` that hides every row that differs: the check is of the rows as they are paired, and does not hold.)
        var hidden = Book(yesterday + today + "compare 差分 from 昨日 with 今日 on id\n  where state = \"same\"\n");
        Assert.Equal(["same"], Cells(hidden, "差分", "state"));
        Assert.Contains("1 the same, 1 differ (数量 1), 1 only in 昨日, 1 only in 今日", Assert.Single(hidden.Diagnostics).Message);

        // What one row is less the other is empty where there is one row, and no mistake.
        var wb = Book(yesterday + today + "compare 差分 from 昨日 with 今日 on id\n  col 増減 = 今日.数量 - 数量\n  where state != \"same\"\n  sort id\n\npivot 内訳 from 差分\n  rows state\n  col 件数 = count()\n");
        Assert.Equal("SR401", Assert.Single(wb.Diagnostics).Code);
        Assert.Equal(["b", "c", "d"], Cells(wb, "差分", "id"));
        Assert.Equal(["1 個", "", ""], Cells(wb, "差分", "増減"));
        Assert.Equal(["differs", "only in 昨日", "only in 今日"], Cells(wb, "内訳", "state"));
        Assert.Contains("of 今日 alone: 産地", TextReport.Render(wb));
        Assert.Contains("=> 1", wb.Query("count(差分 where differs has \"数量\")"));
    }

    // The `where` of a compare is asked of every row of the two as they are paired, as the `where` of a table made
    // from it is: the row that asks is one of them (`after this`), the compare's own name is all of them, and it
    // ends with `around` as any `where` does. (The row that asks was looked for among the rows being chosen, "no
    // table with times" on every row; the name was "read while the tables are made"; `around` was refused. DESIGN.md §11.450.)
    [Fact]
    public void The_where_of_a_compare_is_asked_of_its_rows_as_that_of_a_table_made_from_it()
    {
        const string sent = "table 送信\n  key id\n  col 時刻 : datetime\n  col 宛先 : text\n  - a, 2026-12-01 10:00:00, 東\n  - b, 2026-12-01 10:00:10, 西\n  - c, 2026-12-01 10:00:20, 東\n  - d, 2026-12-01 11:00:00, 西\n\n";
        const string got = "table 受信\n  key id\n  col 時刻 : datetime\n  col 宛先 : text\n  - a, 2026-12-01 10:00:00, 東\n  - b, 2026-12-01 10:00:10, 北\n  - c, 2026-12-01 10:00:20, 東\n  - d, 2026-12-01 11:00:00, 西\n\n";
        foreach (var (where, ids) in new (string, string[])[]
        {
            ("any(送信 where 宛先 = \"西\" after this)", ["a", "b", "c"]),
            ("count(X same 宛先) > 1 and state = \"same\"", ["a", "c", "d"]),
            ("X.宛先 = \"西\"", ["b", "d"]),
            ("around 2026-12-01T10:00:10 within 15s", ["a", "b", "c"]),
            ("state = \"same\" around first(X where state = \"differs\").時刻 within 15s", ["a", "c"]),
        })
        {
            var own = Book(sent + got + $"compare X from 送信 with 受信 on id\n  where {where}\n");
            var made = Book(sent + got + $"compare 全 from 送信 with 受信 on id\n\ntable X from 全\n  where {where.Replace("X", "全")}\n");
            Assert.True(own.Diagnostics.All(d => d.Code == "SR401"), $"{where}: {Said(own)}");
            Assert.Equal(ids, Cells(own, "X", "id"));
            Assert.Equal(ids, Cells(made, "X", "id"));
            // (And every row is still held against its other, whichever are listed.)
            Assert.Contains("3 the same, 1 differ (宛先 1)", Assert.Single(own.Diagnostics).Message);
            Assert.DoesNotContain("_whole", Said(own) + TextReport.Render(own));
        }
        // What cannot be told of a row is said by the compare's name.
        var untold = Book(sent + got + "compare X from 送信 with 受信 on id\n  where 宛先 > avg(X.nonesuch)\n");
        Assert.Contains("'X'", Said(untold));
        Assert.DoesNotContain("_whole", Said(untold));
    }

    [Fact]
    public void Rows_that_hold_the_same_are_paired_in_their_order_one_with_one()
    {
        // Two payments of one sum on one day and three entries: two pairs, and one entry alone.
        const string bank = "table 銀行\n  col 日 : date\n  col 額 : 円\n  col 摘要 : text\n  - 2026-12-01, 1000, a\n  - 2026-12-01, 1000, b\n  - 2026-12-02, 500, c\n\nunit 円\n";
        const string ledger = "table 帳簿\n  col 日 : date\n  col 額 : 円\n  col 科目 : text\n  - 2026-12-01, 1000, 売上\n  - 2026-12-02, 500, 売上\n  - 2026-12-01, 1000, 売上\n  - 2026-12-01, 1000, 雑収入\n\nunit 円\n";
        var wb = Book(bank + ledger + "compare 突合 from 銀行 with 帳簿 on 日, 額\n");
        Assert.Equal(["same", "same", "same", "only in 帳簿"], Cells(wb, "突合", "state"));
        Assert.Equal(["a", "b", "c", ""], Cells(wb, "突合", "摘要"));
        Assert.Equal(["売上", "売上", "売上", "雑収入"], Cells(wb, "突合", "科目"));
        // (The columns they are paired by are there once, and hold the row's of whichever table has one.)
        Assert.Equal(["2026-12-01", "2026-12-01", "2026-12-02", "2026-12-01"], Cells(wb, "突合", "日"));
        Assert.Contains("no column held against another", TextReport.Render(wb));
    }

    [Fact]
    public void What_cannot_be_compared_is_said()
    {
        string With(string compare) => Said(Book(Invoices + Payments + compare));
        Assert.Contains("a compare says what the rows of the two are paired by", With("compare 照合 from 請求 with 入金\n"));
        Assert.Contains("write: compare NAME from TABLE with TABLE on COLUMN", With("compare 照合 from 請求\n"));
        Assert.Contains("unknown table '入出金' to join", With("compare 照合 from 請求 with 入出金 on 番号\n"));
        Assert.Contains("'入金' has no column '番号' to join on", With("compare 照合 from 請求 with 入金 on 番号\n"));
        Assert.Contains("'担当' is not a column of both '請求' and '入金'", With(Compare + "  except 担当\n"));
        Assert.Contains("'入金' has no column '金額' to hold '金額' against", With("compare 照合 from 請求 with 入金 on 番号 = 請求番号\n  same 金額 within 1円\nunit 円\n"));
        Assert.Contains("the rows are paired by '番号'", With("compare 照合 from 請求 with 入金 on 番号 = 請求番号\n  same 番号 = 顧客\n"));
        Assert.Contains("says nothing more", With("compare 照合 from 請求 with 入金 on 番号 = 請求番号\n  same 顧客\n"));
        Assert.Contains("does not stand under compare", With(Compare + "  key 番号\n"));
        Assert.Contains("'except' belongs under compare", With("table 写し from 請求\n  except 備考\n"));
        Assert.Contains("read by two names", With("compare 照合 from 請求 with 請求 on 番号\n"));
        // (A number in yen against a text: not "differs" on every row, but what to write.)
        Assert.Contains("cannot compare a number in 円 with text: '金額' of '請求' and '顧客' of '入金'", With("compare 照合 from 請求 with 入金 on 番号 = 請求番号\n  except 備考, 顧客, 日付\n  same 金額 = 顧客\n"));
        // (A column of the two tables named as one of the two a compare makes.)
        Assert.Contains("a compare makes the columns `state` and `differs` itself",
            Said(Book("table a\n  key id\n  col state : text\n  - 1, x\n\ntable b\n  key id\n  col state : text\n  - 1, x\n\ncompare c from a with b on id\n")));
    }

    [Fact]
    public void How_a_row_came_to_differ_is_said_with_the_two_values_and_what_a_table_masks_stays_masked()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "id,name,amount\n1,x,10\n2,y,20\n3,w,5\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "id,name,amount\n1,x,10\n2,z,25\n");
        const string book = "table a from \"a.csv\"\n\ntable b from \"b.csv\"\n\ncompare c from a with b on id\n  col more = b.amount - amount\n";
        var wb = new Workbook(book, dir);
        // A row of a compare is named by where it is written (it has no key: what pairs its rows may be there twice).
        var how = wb.Explain("c[\"a.csv:3\"].differs").Replace("\r\n", "\n");
        Assert.Contains("name = \"y\"\n", how);
        Assert.Contains("b.name = \"z\"\n", how);
        Assert.Contains("amount = 20\n", how);
        Assert.Contains("b.amount = 25\n", how);
        Assert.Contains("=> \"name, amount\"", how);
        Assert.Contains("differs = \"name, amount\"", wb.Explain("c[\"a.csv:3\"].state"));
        Assert.Contains("=> empty", wb.Explain("c[\"a.csv:4\"].more"));
        Assert.Equal(["0", "5", ""], Cells(wb, "c", "more"));

        var masked = new Workbook(book.Replace("table b from \"b.csv\"\n", "table b from \"b.csv\"\n  mask name\n"), dir);
        Assert.Equal(["‹masked›", "‹masked›", ""], Cells(masked, "c", "b.name"));
        // (A column masked in one of the tables is masked by its name in what is made of them, the other's of that name too: as of a `join`.)
        Assert.Equal(["‹masked›", "‹masked›", "‹masked›"], Cells(masked, "c", "name"));
        var hidden = masked.Explain("c[\"a.csv:3\"].differs");
        Assert.DoesNotContain("\"z\"", hidden);
        Assert.Contains("b.name = ‹masked›", hidden);
        Assert.Contains("amount = 20", hidden);
        Assert.Contains("=> \"name, amount\"", hidden);
    }

    [Fact]
    public void A_compare_edited_is_the_compare_opened_anew()
    {
        var dir = TestDirs.New();
        var steps = new[]
        {
            Invoices + Payments + Compare,
            Invoices + Payments + Compare.Replace("within 1円", "within 0円"),
            Invoices + Payments + Compare.Replace("  except 備考\n", ""),
            Invoices + Payments.Replace("A-2, 鈴木, 2400", "A-2, 鈴木, 2500") + Compare,
            Invoices.Replace("  - A-4, 山田, 1200, 2026-11-05,\n", "") + Payments + Compare,
            Invoices + Payments.Replace("  - A-9, 不明, 999, 2026-11-20,\n", "  - A-9, 不明, 999, 2026-11-20,\n  - A-5, 高橋, 800, 2026-11-16,\n") + Compare,
            Invoices + Payments + Compare + "  where state != \"same\"\n  col 差 = 入金額 - 金額\n",
            Invoices + Payments + Compare.Replace("on 番号 = 請求番号", "on 番号 = 請求番号, 顧客"),
            Invoices + Payments.Replace("  col 備考 : text\n", "  col 備考 : text\n  col 税 = 入金額 * 0.1\n") + Compare,
        };
        var before = new Workbook(steps[0], dir);
        foreach (var text in steps.Skip(1))
        {
            var after = new Workbook(text, dir, previous: before);
            Equivalence.Same(new Workbook(text, dir), after, text);
            before = after;
        }
    }

    [Fact]
    public void The_sample_of_invoices_and_payments_says_what_does_not_agree()
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "samples"))) dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("samples");
        dir = Path.Combine(dir, "samples", "reconcile");
        var wb = new Workbook(File.ReadAllText(Path.Combine(dir, "reconcile.soro")), dir);
        Assert.Equal("SR401", Assert.Single(wb.Diagnostics).Code);
        Assert.Contains("5 the same, 3 differ (顧客 1, 金額 2), 2 only in 請求, 1 only in 請求別入金", wb.Diagnostics[0].Message);
        Assert.Equal(["INV-1004", "INV-1007", "INV-1008", "INV-1009", "INV-1010", "INV-0998"], Cells(wb, "合わない", "請求番号"));
        Assert.Equal(["-5,000 円", "0 円", "", "", "417,500 円", ""], Cells(wb, "合わない", "差"));
    }
}
