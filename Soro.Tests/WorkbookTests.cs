using Soro.Syntax;

namespace Soro.Tests;

public class WorkbookTests
{
    static Workbook Book(string text, params (string Name, string Csv)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, csv) in files) File.WriteAllText(Path.Combine(dir, name), csv);
        return new Workbook(text, dir);
    }

    static Workbook Sample(string path)
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "samples"))) dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("samples");
        return Workbook.Load(Path.Combine(dir, "samples", path));
    }

    static Value Cell(Workbook wb, string table, int row, string column)
    {
        var t = wb.FindTable(table)!;
        return wb.GetCell(t, row, t.Find(column)!);
    }

    static decimal Number(Workbook wb, string table, int row, string column) => ((NumberValue)Cell(wb, table, row, column)).N;

    static string[] Codes(Workbook wb) => [.. wb.Diagnostics.Where(d => d.Severity != Severity.Info).Select(d => d.Code)];

    [Fact]
    public void A_cell_worked_out_while_the_column_of_times_is_looked_for_does_not_keep_that_its_table_was_not_made()
    {
        // (Random edits, run 372: `at` no time, so the column of times is looked for among the formulas; that worked out row
        // 0 of `nextDear` while items was being made (sorted by its own column), and "read before it is made" (SR215) was
        // kept on that row alone, where the other rows say there is no column of times. DESIGN.md §11.302.)
        var wb = Book("about\n\ntable items from \"items.csv\"\n  col nextDear = first(items where dear after this.at).id\n  col soonSum = sum(qty after this.at within 2h)\n  sort soonSum desc\n",
            ("items.csv", "id,at,qty,dear\n1,2027-01-01 10:00,1,true\n2,abc,2,false\n3,2027-01-01 11:00,3,true\n"));
        var t = wb.FindTable("items")!;
        Assert.All(Enumerable.Range(0, t.RowCount), r => Assert.Equal("SR216", Assert.IsType<ErrorValue>(wb.GetCell(t, r, t.Find("nextDear")!)).Code));
    }

    [Fact]
    public void A_column_a_pair_has_its_source_calculate_is_no_key()
    {
        // (Random edits, run 363: `key spans_ended_alone`, a name the pair gives what it has items calculate, was taken; a
        // table made from items does not carry that column, and its key came to a column of none, which the findings of a
        // page read: the book threw. DESIGN.md §11.302.)
        var wb = Book("table items from \"items.csv\"\n  key spans_ended_alone\n\npair spans from items\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n\ntable late from items\n  where qty > 0\n\npage p\n  It took 3 cm.\n",
            ("items.csv", "id,at,qty\n1,2027-01-01 10:00,0\n2,2027-01-01 10:01,5\n3,2027-01-01 10:02,5\n"));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR205" && d.Message.Contains("'spans_ended_alone' to be its key"));
        Assert.Empty(wb.FindTable("items")!.Keys);
        Assert.Empty(wb.FindTable("late")!.Keys);
    }

    // ---- the samples ----

    [Fact]
    public void Estimate_calculates_and_its_checks_hold()
    {
        var wb = Sample("estimate/estimate.soro");
        Assert.Empty(Codes(wb));
        Assert.Equal(new NumberValue(960_000, Unit.Of("円")), Cell(wb, "明細", 0, "金額"));
        Assert.Equal(450_000, Number(wb, "明細", 3, "金額"));          // 特価 wins over the table's rate
        Assert.Equal(3_990_000, ((NumberValue)wb.FindTable("明細")!.Totals["金額"]).N);
        Assert.Equal(2_550_000, Number(wb, "役割別", 1, "金額"));
        Assert.True(((NumberValue)Cell(wb, "役割別", 1, "割合")).Percent);
        Assert.All(wb.Checks, c => Assert.True(c.Passed));
    }

    [Fact]
    public void Budget_keeps_the_row_with_no_transactions_and_runs_a_total_by_account()
    {
        var wb = Sample("budget/budget.soro");
        Assert.Empty(Codes(wb));
        Assert.Equal(new NumberValue(0, Unit.Of("円")), Cell(wb, "月次", 3, "実績"));
        Assert.Equal(990_000, Number(wb, "月次", 2, "累計"));
        Assert.Equal(28_600, Number(wb, "月次", 3, "累計"));
        Assert.Equal(-41_400, ((NumberValue)wb.FindTable("月次")!.Totals["差"]).N);
    }

    [Fact]
    public void Bench_reports_the_two_checks_that_do_not_hold()
    {
        var wb = Sample("bench/bench.soro");
        Assert.Equal(["SR401", "SR402"], Codes(wb));
        Assert.Equal(96.5m / 89m, Number(wb, "比較", 1, "比"));
        Assert.Contains("一覧 (回数 = 4)", wb.Diagnostics.First(d => d.Code == "SR401").Message);
        Assert.True(wb.HasErrors);
    }

    // ---- reading ----

    [Theory]
    [InlineData("400万円", 4_000_000, "円")]
    [InlineData("4_000_000円", 4_000_000, "円")]
    [InlineData("80000円/人日", 80_000, "円/人日")]
    [InlineData("1.5", 1.5, "")]
    [InlineData("2億", 200_000_000, "")]
    public void Numbers_carry_their_unit(string text, double value, string unit)
    {
        var token = Lexer.Tokenize(text)[0];
        Assert.Equal((decimal)value, token.Number);
        Assert.Equal(unit, token.Unit!.ToString());
    }

    [Fact]
    public void Percent_dates_and_months_are_literals()
    {
        var tokens = Lexer.Tokenize("10% 2027-01-31 2027-01");
        Assert.Equal(0.1m, tokens[0].Number);
        Assert.True(tokens[0].Percent);
        Assert.Equal(Tok.Date, tokens[1].Kind);
        Assert.Equal(Tok.Month, tokens[2].Kind);
    }

    [Fact]
    public void Csv_reads_quotes_and_commas_inside_them()
    {
        var rows = Csv.Parse("a,b\r\n\"x, y\",\"say \"\"hi\"\"\"\n");
        Assert.Equal(["x, y", "say \"hi\""], rows[1]);
    }

    [Fact]
    public void Csv_ends_a_line_at_a_CR_alone_as_old_Macs_wrote_but_keeps_one_in_quotes()
    {
        var rows = Csv.ParseLines("a,b\rc,d\r\"e\rf\",g\r");
        Assert.Equal([["a", "b"], ["c", "d"], ["e\rf", "g"]], rows.Select(r => r.Fields));
        Assert.Equal([0, 1, 2], rows.Select(r => r.Line));
    }

    [Fact]
    public void A_line_that_cannot_be_read_is_reported_and_the_rest_still_calculates()
    {
        var wb = Book("""
            table t
              col a : 円
              col b = a *
              col c = a * 2
              - 100
            unit 円
            """);
        Assert.Equal(["SR111"], Codes(wb));
        Assert.Equal(200, Number(wb, "t", 0, "c"));
    }

    [Fact]
    public void A_block_that_cannot_be_read_is_one_finding_and_its_lines_do_not_join_the_table_above()
    {
        var wb = Book("""
            table t
              col a : 円
              - 100
            tabel u
              col b = a * 2
            unit 円
            """);
        Assert.Equal(["SR110"], Codes(wb));
        Assert.Null(wb.FindTable("t")!.Find("b"));
    }

    // ---- mistakes that must not pass silently ----

    [Fact]
    public void Adding_different_units_is_one_error_for_the_column()
    {
        var wb = Book("""
            table t
              col a : 円
              col b : 人日
              col c = a + b
              - 100, 2
              - 200, 3
            unit 円
            unit 人日
            """);
        var d = Assert.Single(wb.Diagnostics);
        Assert.Equal("SR302", d.Code);
        Assert.Contains("2 rows", d.Message);
    }

    [Fact]
    public void An_empty_cell_is_not_zero_until_the_formula_says_so()
    {
        var wb = Book("""
            table t
              key id
              col a : 円
              col strict = a * 2
              col lenient = (a ?? 0円) * 2
              - x, 100
              - y,
            unit 円
            """);
        Assert.Equal(["SR301"], Codes(wb));
        Assert.Contains("'y'", wb.Diagnostics[0].Message);
        Assert.Equal(0, Number(wb, "t", 1, "lenient"));
    }

    [Fact]
    public void Sum_refuses_empty_cells_and_names_the_two_ways_out()
    {
        var wb = Book("""
            table t
              col a : 円
              - 100
              - ""
            value all = sum(t.a)
            value some = sum(t.a where a is not empty)
            unit 円
            """);
        Assert.Equal(["SR306"], Codes(wb));
        Assert.Equal(100, ((NumberValue)wb.Values.First(v => v.Name == "some").Value).N);
    }

    [Fact]
    public void A_name_that_is_not_in_the_other_table_is_an_error_not_a_blank()
    {
        var wb = Book("""
            table rates
              key role
              col rate : 円
              - dev, 100
            table work
              col role : rates
              col cost = role.rate * 2
              - dev
              - ops
            unit 円
            """);
        Assert.Equal(["SR310"], Codes(wb));
        Assert.Equal(200, Number(wb, "work", 0, "cost"));
        Assert.IsType<ErrorValue>(Cell(wb, "work", 1, "cost"));
    }

    [Fact]
    public void A_key_that_repeats_is_reported()
    {
        var wb = Book("""
            table t
              key id
              col a
              - x, 1
              - x, 2
            """);
        Assert.Equal(["SR210"], Codes(wb));
    }

    [Fact]
    public void A_table_of_some_rows_of_another_finds_its_rows_by_the_keys_it_took()
    {
        // Kept in their order, found through the source's keys (DESIGN.md §11.8); put in another order, by its own.
        var wb = Book("""
            table t
              key id
              col a
              - x, 1
              - y, 2
              - z, 3

            table big from t
              where a >= 2

            table down from t
              sort a desc

            table use
              col who : big
              col whom : down
              - y, x
              - x, z
            """);
        Assert.Equal(["SR310"], Codes(wb));
        Assert.Equal(new RowValue("big", 0), Cell(wb, "use", 0, "who"));
        Assert.Equal(new RowValue("down", 2), Cell(wb, "use", 0, "whom"));
        Assert.IsType<ErrorValue>(Cell(wb, "use", 1, "who"));
        Assert.Equal(new RowValue("down", 0), Cell(wb, "use", 1, "whom"));

        // A key the source says twice is said of the table that keeps both rows too.
        var twice = Book("""
            table t
              key id
              col a
              - x, 1
              - x, 2
              - z, 3

            table big from t
              where a < 3
            """);
        Assert.Equal(["SR210", "SR210"], Codes(twice));
    }

    [Fact]
    public void Columns_that_depend_on_each_other_are_reported()
    {
        var wb = Book("""
            table t
              col n
              col a = b + n
              col b = a + n
              - 1
            """);
        Assert.Contains("SR305", Codes(wb));
    }

    [Fact]
    public void A_column_named_like_a_value_is_said_where_a_formula_could_mean_either()
    {
        Assert.Empty(Codes(Book("""
            value rate = 10%
            table t
              col rate
              - 1
            """)));
        Assert.Equal(["SR203"], Codes(Book("""
            value rate = 10%
            table t
              col rate
              col twice = rate * 2
              - 1
            """)));
    }

    [Fact]
    public void An_unknown_name_lists_what_exists()
    {
        var wb = Book("""
            table t
              col price : 円
              col total = prise * 2
              - 100
            unit 円
            """);
        var d = Assert.Single(wb.Diagnostics);
        Assert.Equal("SR201", d.Code);
        Assert.Contains("columns of 't': price, total", d.Message);
    }

    [Fact]
    public void A_pivot_needs_an_aggregate_to_reach_the_rows_behind_it()
    {
        var wb = Book("""
            table sales
              col shop
              col amount : 円
              - a, 100
              - a, 50
              - b, 70
            pivot byShop from sales
              rows shop
              col total = sum(amount)
              col wrong = amount
            unit 円
            """);
        Assert.Equal(["SR208"], Codes(wb));
        Assert.Equal(150, Number(wb, "byShop", 0, "total"));
    }

    // ---- pivot ----

    const string Sales = """
        table shops
          key shop
          col area
          - north, N
          - south, S
          - west, W
        table sales
          col month : yearMonth
          col shop : shops
          col kind
          col amount : 円
          - 2027-02, north, food, 40
          - 2027-01, north, food, 100
          - 2027-01, north, drink, 30
          - 2027-01, south, food, 70
        unit 円

        """;

    [Fact]
    public void A_pivot_has_a_row_for_every_combination_even_one_with_no_data()
    {
        var wb = Book(Sales + """
            pivot p from sales
              rows month, kind
              col total = sum(amount)
            """);
        Assert.Empty(Codes(wb));
        var p = wb.FindTable("p")!;
        Assert.Equal(4, p.RowCount);                                      // 2 months × 2 kinds
        Assert.Equal(["2027-01, food", "2027-01, drink", "2027-02, food", "2027-02, drink"], Enumerable.Range(0, 4).Select(r => wb.RowLabel(p, r)));
        Assert.Equal(new NumberValue(0, Unit.Of("円")), Cell(wb, "p", 3, "total"));
    }

    [Fact]
    public void Rows_and_columns_typed_as_a_table_take_all_of_its_rows_in_its_order()
    {
        var wb = Book(Sales + """
            pivot p from sales
              rows shop
              across month
              cell sum(amount)
              col all = sum(amount)
              total cell, all
            """);
        Assert.Empty(Codes(wb));
        var p = wb.FindTable("p")!;
        Assert.Equal(["shop", "2027-01", "2027-02", "all"], p.Sayable.Select(c => c.Name));   // months in order, though February comes first in the data
        Assert.Equal(["north", "south", "west"], Enumerable.Range(0, 3).Select(r => wb.RowLabel(p, r)));
        Assert.Equal(130, Number(wb, "p", 0, "2027-01"));
        Assert.Equal(0, Number(wb, "p", 2, "all"));                        // west sold nothing and still has its row
        Assert.Equal(200, ((NumberValue)p.Totals["2027-01"]).N);
        Assert.Equal(240, ((NumberValue)p.Totals["all"]).N);
    }

    [Fact]
    public void Spread_columns_are_names_a_formula_can_use()
    {
        var wb = Book(Sales + """
            pivot p from sales
              rows month
              across kind
              cell sum(amount)
              col share = drink / (food + drink) : %
            """);
        Assert.Empty(Codes(wb));
        Assert.Equal(30m / 200m, Number(wb, "p", 0, "share"));
        Assert.Equal(0, Number(wb, "p", 1, "drink"));
        Assert.Contains("over the 2 rows of 'sales' where kind is food", wb.Explain("p[2027-01].food"));
    }

    [Fact]
    public void Cols_without_cell_says_what_is_missing()
    {
        var wb = Book(Sales + """
            pivot p from sales
              rows month
              across kind
            """);
        Assert.Equal(["SR225"], Codes(wb));
    }

    [Fact]
    public void The_profit_and_loss_sample_keeps_the_column_nothing_was_booked_to()
    {
        var wb = Sample("pl/pl.soro");
        Assert.Empty(Codes(wb));
        Assert.Equal(new NumberValue(0, Unit.Of("円")), Cell(wb, "損益", 1, "販管費"));
        Assert.Equal(680_000, Number(wb, "損益", 1, "営業利益"));
        Assert.Equal(4_520_000, ((NumberValue)wb.FindTable("科目別")!.Totals["計"]).N);
    }

    [Fact]
    public void A_declared_unit_checks_the_formula()
    {
        var wb = Book("""
            table t
              col hours : hr
              col rate : 円/hr
              col cost = hours * rate : 円
              col wrong = hours * rate : hr
              - 2, 1000
            unit hr
            unit 円
            """);
        Assert.Equal(["SR302"], Codes(wb));
        Assert.Equal(new NumberValue(2000, Unit.Of("円")), Cell(wb, "t", 0, "cost"));
    }

    // ---- matching rows of another table ----

    [Fact]
    public void By_matches_a_row_of_a_table_with_its_key_and_adds_up_only_those_rows()
    {
        var wb = Book("""
            table rates
              key role
              col rate : 円
              - dev, 100
              - ops, 200
              - idle, 50
            table work
              col role : rates
              col month : yearMonth
              col hours : hr
              - dev, 2027-01, 2
              - dev, 2027-02, 3
              - ops, 2027-01, 1
            table byRole from rates
              col hours = sum(work.hours same role)
              col january = sum(work.hours where month = 2027-01 same role)
              col eitherOrder = sum(work.hours same role where month = 2027-01)
            table plan
              key role, month
              col planned : hr
              col done = sum(work.hours same role, month)
              - dev, 2027-02, 4
              - ops, 2027-02, 1
            unit 円
            unit hr
            """);
        // What is said of the rows stands in either order, each one condition more.
        Assert.Empty(wb.Diagnostics);
        Assert.Equal([2m, 1m, 0m], Enumerable.Range(0, 3).Select(r => Number(wb, "byRole", r, "eitherOrder")));
        Assert.Equal([5m, 1m, 0m], Enumerable.Range(0, 3).Select(r => Number(wb, "byRole", r, "hours")));
        Assert.Equal([2m, 1m, 0m], Enumerable.Range(0, 3).Select(r => Number(wb, "byRole", r, "january")));
        Assert.Equal([3m, 0m], Enumerable.Range(0, 2).Select(r => Number(wb, "plan", r, "done")));
        Assert.Equal(new NumberValue(0, Unit.Of("hr")), Cell(wb, "byRole", 2, "hours"));
    }

    [Fact]
    public void By_over_columns_that_cannot_be_compared_is_still_an_error()
    {
        var wb = Book("""
            table a
              col k : yearMonth
              col v
              - 2027-01, 1
            table b
              col k : text
              col s = sum(a.v same k)
              - x
            """);
        Assert.Equal(["SR303"], Codes(wb));
    }

    [Fact]
    public void By_between_two_large_tables_looks_the_rows_up()
    {
        // Twenty thousand rows asking twenty thousand rows: searched row by row, that is four hundred million comparisons.
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "orders.csv"), "id,customer\n" + string.Concat(Enumerable.Range(0, 20_000).Select(i => $"o{i},c{i % 5000}\n")));
        File.WriteAllText(Path.Combine(dir, "lines.csv"), "id,amount\n" + string.Concat(Enumerable.Range(0, 20_000).Select(i => $"o{i % 10_000},{i}\n")));
        var wb = new Workbook("""
            table lines from "lines.csv"
              col amount : 円
            table orders from "orders.csv"
              key id
              col amount = sum(lines.amount same id)
            unit 円
            """, dir);
        Assert.Empty(Codes(wb));
        Assert.Equal(7 + 10_007, Number(wb, "orders", 7, "amount"));
        Assert.Equal(0, Number(wb, "orders", 15_000, "amount"));
    }

    // ---- order ----

    [Fact]
    public void Prev_makes_a_running_balance()
    {
        var wb = Book("""
            table ledger
              col amount : 円
              col balance = (prev(balance) ?? 0円) + amount
              - 100
              - -30
              - 5
            unit 円
            """);
        Assert.Empty(Codes(wb));
        Assert.Equal([100m, 70m, 75m], Enumerable.Range(0, 3).Select(r => Number(wb, "ledger", r, "balance")));
    }

    [Fact]
    public void Explain_shows_the_formula_with_the_values_it_used()
    {
        var wb = Sample("estimate/estimate.soro");
        var text = wb.Explain("明細[\"移行\"].金額");
        // (The line of the formula, not its text: a declaration holds its statement, and its line is asked of the book.)
        Assert.Contains("明細[\"移行\"].金額 = 工数 * 単価   (line 24)", text);
        Assert.Contains("単価 = 90,000 円/人日", text);
        Assert.EndsWith("=> 450,000 円", text);
    }
}
