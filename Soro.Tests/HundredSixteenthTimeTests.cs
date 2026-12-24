namespace Soro.Tests;

/// <summary>
/// The 116th trial (DESIGN.md §11.413): two counts of one table's rows held equal say which rows are of the one and not of
/// the other; and what the trial asked for that was there already, as the handbook now has it.
/// </summary>
public class HundredSixteenthTimeTests
{
    const string Read = """
        table logs from "*.log"
          format "{時刻:datetime} {発信} {内容}"
          find 内容 "Client/{版}?"
          col 元 = file()
          subset 開始 where 内容 has "using"
          subset 一時 where 内容 has "temporary"
          subset 関連 where 開始 or 一時
          subset 検査 where 発信 = "Chk"
            subset 記録 where any(関連 around this within 1 rows same 元)
            others 残り

        pivot 版別 from logs
          where 版 is not empty
          rows 版
          col 最初 = min(時刻)
          sort 最初

        """;

    // Three lines of Chk: beside a line of BITS (over it, under it), and one alone.
    const string A = "2026-10-24 10:00:00 Dl using BITS\n2026-10-24 10:00:01 Chk failed\n2026-10-24 10:00:02 Net Client/9.2?x\n2026-10-24 10:00:03 Net idle\n2026-10-24 10:00:04 Chk failed\n2026-10-24 10:00:05 Dl temporary file\n2026-10-24 10:01:00 Net Waiting 10 seconds\n2026-10-24 10:01:10 Net Client/10.1?x\n2026-10-24 10:01:20 Chk alone\n2026-10-24 10:01:30 Net idle\n";

    static Workbook Book(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), A);
        return new((Read + more).Replace("\r\n", "\n"), dir);
    }

    static string Asked(string question)
    {
        var wb = Book();
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        return wb.Query(question);
    }

    const string Fewer = "1 of the 3 rows of `logs where 発信 = \"Chk\"` is not of `記録`, the first at a.log:9 (alone) (logs where (発信 = \"Chk\") and not 記録). The claim of each row: all(logs where 発信 = \"Chk\", 記録)";

    [Fact]
    public void Two_counts_not_equal_say_which_rows()
    {
        const string claim = "count(記録) = count(logs where 発信 = \"Chk\")";
        Assert.Contains(Fewer, Asked(claim));
        Assert.Contains(Fewer, Assert.Single(Book($"\ncheck {claim}\n").Diagnostics, d => d.Code == "SR401").Message);
        // (The page before the table, as a book has it.)
        var wb = Book($"\npage 所見\n  {{{{ check {claim} }}}}\n");
        wb.Embed($"{{{{ check {claim} }}}}");
        Assert.Contains("count(記録) is 2; " + Fewer, wb.QuoteFindings().First(d => d.Code == "SR264").Message);
        // (The question it gives lists them, and the claim it gives says the same row.)
        Assert.EndsWith("=> 1", Asked("count(logs where (発信 = \"Chk\") and not 記録)"));
        Assert.Contains("a.log:9", Asked("all(logs where 発信 = \"Chk\", 記録)"));
    }

    // As many, and not the same: two lines beside BITS, and two lines of Chk that say failed or alone after 10:00:02.
    [Fact]
    public void Two_counts_equal_of_other_rows_say_less()
    {
        const string claim = "count(記録) = count(検査 where 時刻 > 2026-10-24 10:00:02)";
        string told = Asked(claim);
        Assert.Contains("=> true", told);
        Assert.Contains("the two sides count as many rows, not the same ones: 1 of the 2 rows of `記録` is not of `検査 where 時刻 > 2026-10-24 10:00:02`, the first at a.log:2", told);
        Assert.Contains("; 1 of the 2 rows of `検査 where 時刻 > 2026-10-24 10:00:02` is not of `記録`, the first at a.log:9", told);
        Assert.Contains("not the same ones", Assert.Single(Book($"\ncheck {claim}\n").Diagnostics, d => d.Code == "SR282").Message);
        var wb = Book();
        Assert.EndsWith("✓?", wb.Embed($"{{{{ check {claim} }}}}"));
    }

    [Theory]
    // The same rows, said two ways; as many of two kinds that share none; every row; along a window; more than a count.
    [InlineData("count(検査) = count(logs where 発信 = \"Chk\")")]
    [InlineData("count(開始) = count(一時)")]
    [InlineData("count(開始) = count(検査)")]
    [InlineData("count(logs) = count(logs)")]
    [InlineData("count(logs where 発信 != prev(発信)) = count(検査)")]
    [InlineData("count(記録) + 1 = count(検査)")]
    [InlineData("count(版別) = count(開始) + 1")]
    [InlineData("count(版別) = count(記録)")]
    public void Of_other_claims_nothing_is_said(string claim)
    {
        string told = Asked(claim);
        Assert.DoesNotContain("The claim of each row", told);
        Assert.DoesNotContain("SR282", string.Join(" ", Book($"\ncheck {claim}\n").Diagnostics.Select(d => d.Code)));
    }

    // What adds up the rows, of the marked ones as of those about a row: it was of the whole table, on each marked row.
    [Theory]
    [InlineData("印 show count() marked", "3", "3")]
    [InlineData("印 show n = count(), 初 = min(時刻) marked", "3  2026-10-24 10:00:01", "| 3 | 2026-10-24 10:00:01 |")]
    [InlineData("印 show count() marked within 1 rows", "9", "9")]
    [InlineData("印 show count() marked within 10s", "9", "9")]
    [InlineData("印 show count() where 内容 has \"failed\" marked", "2", "2")]
    [InlineData("印 show count() where 発信 = \"Net\" marked within 1 rows", "4", "4")]
    public void An_aggregate_of_the_marked_rows(string asked, string answer, string onPage)
    {
        // (One value stands in the sentence as it is; two are a table.)
        var wb = Book("\ntable 印 from logs\n  mark where 発信 = \"Chk\"\n");
        Assert.EndsWith(answer, wb.Query(asked));
        Assert.Contains(onPage, wb.Embed($"{{{{ {asked} }}}}"));
    }


    // Asked for as if it were not there: the handbook says each now, and SR268 the number in the sentence.
    [Theory]
    [InlineData("count(検査 where any(関連 around this within 1 rows same 元))", "=> 2")]
    [InlineData("find(first(logs where 内容 has \"Waiting\").内容, \"Waiting {:int} seconds\")", "=> 10")]
    [InlineData("last(版別).版", "=> \"10.1\"")]
    [InlineData("last(版別).最初", "=> 2026-10-24 10:01:10")]
    public void What_was_there_already(string asked, string answer) => Assert.EndsWith(answer, Asked(asked));

    // What is added up of a subset's rows in a condition on them is found once, as of any table: the rows times the rows
    // times the rows, 3,000 of them would take the better part of an hour. (Random edits, number 1529.)
    [Fact]
    public void What_a_subset_comes_to_in_a_condition_on_its_own_rows_is_found_once()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,n\n" + string.Concat(Enumerable.Range(0, 3000).Select(i => $"r{i},{i % 10}\n")));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col n : int\n  subset s where n < 9\n\ntable u from s\n  col 多 = count(s where n = max(s.n))\n  col 全 = count(t where n = max(t.n))\n\nvalue 多い = max(u.多)\nvalue 全部 = max(u.全)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.EndsWith("=> 300", wb.Query("多い").Trim());
        Assert.EndsWith("=> 300", wb.Query("全部").Trim());
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"took {clock.Elapsed.TotalSeconds:0.0} s");
    }

    // So is a window told from the row of a table by its own rows, `first(t)`, beside the rows of another: its rows were
    // made again for every row it was asked of. (Random edits, number 1531.) One told from the row that asks is not.
    [Fact]
    public void A_window_about_the_first_row_of_a_table_is_found_once()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,n\n" + string.Concat(Enumerable.Range(0, 5000).Select(i => $"r{i},{i}\n")));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col n : int\n  subset s where n >= 2500\n  col 前 = count(t where n < 9 after first(t where n = this.n) within 2 rows)\n\n"
            + "value 近い = count(t where n >= 0 around s, first(t) before 1 rows after 2 rows)\nvalue 頭 = count(t where n >= 0 after first(t where n > 9) within 3 rows)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.EndsWith("=> 2,504", wb.Query("近い").Trim());
        Assert.EndsWith("=> 3", wb.Query("頭").Trim());
        // (Of r0 to r8: the two after each, those under 9.)
        Assert.EndsWith("=> 15", wb.Query("sum(t.前)").Trim());
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"took {clock.Elapsed.TotalSeconds:0.0} s");
    }

    // A condition no way finds the rows of is asked of the rows its `=` leaves alone: the same answers, and the same
    // mistakes, as asked of every row (`(… or 1 = 2)`: no such part, to the search). A key that is empty, one that
    // failed, one no row has; a mistake beside it, a mistake only on a row it leaves out.
    [Theory]
    [InlineData("n + this.n > 6")]
    [InlineData("m + this.n > 6")]
    [InlineData("n + this.n > 6 and m > 0")]
    [InlineData("good and n + this.n > 6")]
    [InlineData("n and n + this.n > 6")]
    [InlineData("text has this.k and n != this.n")]
    [InlineData("not (n + this.n > 6)")]
    [InlineData("missing > this.n + n")]
    public void A_condition_is_asked_only_of_the_rows_its_equality_leaves(string rest)
    {
        // (`m` holds a text on some rows, `k` an empty cell and, by `key`, a mistake.)
        const string rows = "id,k,n,m,text\na,x,1,1,x y\nb,y,2,bad,y\nc,x,3,3,x\nd,,4,4,z\ne,z,5,bad,zz\nf,x,6,6,none\ng,,7,7,\nh,w,8,,w\n";
        foreach (string made in new[] { "k", "if(n = 5, 1 / 0, k)" })
        {
            var dir = TestDirs.New();
            File.WriteAllText(Path.Combine(dir, "t.csv"), rows);
            string Where(string equal) => $"\n  col 数{(equal.StartsWith('(') ? "全" : "")} = count(where {rest} and {equal})\n  col 後{(equal.StartsWith('(') ? "全" : "")} = count(where {equal} and {rest})"
                + $"\n  col 初{(equal.StartsWith('(') ? "全" : "")} = first(t where {rest} and {equal}).id\n  col 末{(equal.StartsWith('(') ? "全" : "")} = last(t where {equal} and {rest}).id\n  col 大{(equal.StartsWith('(') ? "全" : "")} = largest(t where {rest} and {equal}, n).id";
            var wb = new Workbook($"table t from \"t.csv\"\n  key id\n  col n : int\n  col m : int\n  col good = n > 1\n  col key = {made}{Where("key = this.key")}{Where("(key = this.key or 1 = 2)")}\n", dir);
            var t = wb.FindTable("t")!;
            foreach (string of in new[] { "数", "後", "初", "末", "大" })
                for (int r = 0; r < t.RowCount; r++)
                {
                    string Of(string name) => wb.GetCell(t, r, t.Find(name)!) is ErrorValue e ? e.Code : wb.Format(wb.GetCell(t, r, t.Find(name)!));
                    Assert.True(Of(of) == Of(of + "全"), $"{made}, {of} of row {r}: {Of(of)}, asked of every row {Of(of + "全")}");
                }
        }
    }

    [Fact]
    public void A_condition_with_an_equality_does_not_go_over_every_row_for_every_row_that_asks()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,k,n\n" + string.Concat(Enumerable.Range(0, 8000).Select(i => $"r{i},k{i % 4000},{i}\n")));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col n : int\n  col 数 = count(t where n + this.n > 0 and k = this.k)\n\nvalue 計 = sum(t.数)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (Two rows of each k; all but r0 with itself are over nought.)
        Assert.EndsWith("=> 15,999", wb.Query("計").Trim());
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"took {clock.Elapsed.TotalSeconds:0.0} s");
    }
}
