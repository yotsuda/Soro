using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// What a formula cannot hold is said of its line, and the book goes on: a number too large, a day that is none, a formula
/// nested too deep. And what is cut from a formula is said as it is written, its parentheses with it.
/// </summary>
public class FormulaEdgeTests
{
    static Workbook Book(string text) => new(text, TestDirs.New());

    [Fact]
    public void An_expression_in_parentheses_is_cut_from_its_formula_with_them()
    {
        var f = ExprParser.Parse("(a + b) * 0.3");
        Assert.Equal("(a + b) * 0.3", f.Slice(f.Root));
        Assert.Equal("(a + b)", f.Slice(((BinaryExpr)f.Root).Left));
        var g = ExprParser.Parse("x >= (a + b) * 0.3");
        Assert.Equal("(a + b) * 0.3", g.Slice(((BinaryExpr)g.Root).Right));
    }

    [Fact]
    public void A_test_that_expects_a_formula_in_parentheses_reads_it_whole()
    {
        var wb = Book("""
            value 売上 = 100
            value 原価 = 60
            test "粗利率"
              expect (売上 - 原価) / 売上 = 40%
            """);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
    }

    [Fact]
    public void A_product_too_large_for_a_number_is_an_error_of_its_cell_and_the_book_goes_on()
    {
        var wb = Book("""
            table 板
              col 幅
              col 高さ
              col 面積 = 幅 * 高さ
              - 1000000000000000, 1000000000000000
              - 2, 3
            value 合計 = sum(板.幅)
            """);
        var t = wb.FindTable("板")!;
        Assert.IsType<ErrorValue>(wb.GetCell(t, 0, t.Find("面積")!));
        Assert.Equal(new NumberValue(6, Unit.None), wb.GetCell(t, 1, t.Find("面積")!));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR303" && d.Message.Contains("too large"));
    }

    [Fact]
    public void A_sum_too_large_for_a_number_is_an_error()
    {
        var wb = Book("""
            table 大
              col n
              - 70000000000000000000000000000
              - 70000000000000000000000000000
            value 合計 = sum(大.n)
            """);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR303" && d.Message.Contains("too large"));
    }

    [Theory]
    [InlineData("value x = 2027-０４")]                          // digits typed full width
    [InlineData("value x = 1234567890123456789012345678901")]   // more digits than a number holds
    [InlineData("value x = 20000000d")]                        // more years than a time holds
    [InlineData("value x = 2027-02-30")]                       // no day of the calendar
    [InlineData("value x = 2027-13-01")]
    public void What_a_formula_cannot_hold_is_an_error_of_its_line(string line)
    {
        var wb = Book(line + "\nvalue y = 1");
        Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Error && d.Line == 1);
        Assert.Equal(new NumberValue(1, Unit.None), wb.Evaluate("y"));
    }

    [Fact]
    public void A_formula_nested_too_deep_or_too_long_is_said_so_and_does_not_end_the_process()
    {
        var deep = Assert.Throws<SyntaxException>(() => ExprParser.Parse(new string('(', 5000) + "1" + new string(')', 5000)));
        Assert.Contains("nested too deeply", deep.Message);
        Assert.Throws<SyntaxException>(() => ExprParser.Parse(string.Concat(Enumerable.Repeat("not ", 5000)) + "true"));
        Assert.Throws<SyntaxException>(() => ExprParser.Parse(string.Concat(Enumerable.Repeat("- ", 5000)) + "1"));
        var lengthy = Assert.Throws<SyntaxException>(() => ExprParser.Parse(string.Join(" + ", Enumerable.Repeat("1", 100_000))));
        Assert.Contains("too long", lengthy.Message);
    }

    [Fact]
    public void A_formula_as_deep_and_as_long_as_is_let_is_calculated_on_a_small_stack()
    {
        // (A thread of the pool has a stack of 1 MB: the limits leave room for the calculation on one.)
        Value? got = null;
        var thread = new Thread(() =>
        {
            var wb = Book($"value a = {new string('(', 99)}1{new string(')', 99)} + {string.Join(" + ", Enumerable.Repeat("1", 499))}");
            got = wb.Evaluate("a");
        }, 1 << 20);
        thread.Start();
        thread.Join();
        Assert.Equal(new NumberValue(500, Unit.None), got);
    }

    [Fact]
    public void Two_times_a_ten_thousandth_of_a_second_apart_are_two_keys()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), "時刻,内容\n2027-01-31 10:24:19.0931,a\n2027-01-31 10:24:19.0937,b\n");
        var wb = new Workbook("""
            table ログ from log.csv
              key 時刻
            value 何通り = countDistinct(ログ.時刻)
            """, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR210");
        Assert.Equal(new NumberValue(2, Unit.None), wb.Evaluate("何通り"));
        var t = wb.FindTable("ログ")!;
        Assert.Equal("2027-01-31 10:24:19.093", wb.Format(wb.GetCell(t, 1, t.Find("時刻")!)));     // shown to the thousandth
    }


    [Fact]
    public void A_formula_of_a_column_declared_int_that_gives_no_whole_number_is_an_error()
    {
        var wb = Book("""
            table 班
              col 合計
              col 人数 = 合計 / 3 : int
              - 10
              - 9
            """);
        var t = wb.FindTable("班")!;
        Assert.Equal("SR320", Assert.IsType<ErrorValue>(wb.GetCell(t, 0, t.Find("人数")!)).Code);
        Assert.Equal(new NumberValue(3, Unit.None), wb.GetCell(t, 1, t.Find("人数")!));
    }


    [Fact]
    public void The_most_of_years_is_a_year_whether_the_chunks_of_a_file_or_its_rows_are_gone_through()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "s.csv"), "日付,金額\n2026-03-01,100\n2027-05-01,200\n");
        var wb = new Workbook("""
            table 売上 from s.csv
              col 年 = 日付.year
            value 最大 = max(売上.年)
            value 行ごと = max(売上.年 where 金額 > 0)
            """, dir);
        Assert.Equal("2027", wb.Format(wb.Evaluate("最大")));       // added up by the file's chunks
        Assert.Equal("2027", wb.Format(wb.Evaluate("行ごと")));     // row by row
    }


    [Fact]
    public void A_sum_by_a_column_of_days_and_times_mixed_or_with_a_failed_cell_is_looked_up_not_searched_for_on_every_row()
    {
        const int Rows = 6000;
        var dir = TestDirs.New();
        // 日: a day on even rows, the same day at midnight as a time on odd ones (Equal has them the same).
        File.WriteAllText(Path.Combine(dir, "log.csv"), "日,量\n" + string.Concat(Enumerable.Range(0, Rows).Select(i => $"{(i % 2 == 0 ? $"2027-01-{i % 3 + 1:00}" : $"2027-01-{i % 3 + 1:00} 00:00:00")},1\n")));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var wb = new Workbook("""
            table ログ from log.csv
              col 日 : text
              col 時 = if(日 has ":", datetime(日), date(日))
              col 同じ日 = sum(ログ.量 by 時)
              col 壊れ = if(量 = 1 and 日 = "2027-01-02", 1 / 0, 量)
              col 壊れた日 = sum(ログ.量 by 壊れ)
            """, dir);
        var t = wb.FindTable("ログ")!;
        // Each day's rows, a day or a time at its midnight: a third of them.
        Assert.Equal(new NumberValue(Rows / 3, Unit.None), wb.GetCell(t, 0, t.Find("同じ日")!));
        Assert.Equal(new NumberValue(Rows / 3, Unit.None), wb.GetCell(t, Rows - 1, t.Find("同じ日")!));
        // A cell of the column matched by failed: every row says so, as the search row by row says it.
        Assert.Equal("SR304", Assert.IsType<ErrorValue>(wb.GetCell(t, 0, t.Find("壊れた日")!)).Code);
        for (int r = 0; r < Rows; r++) { wb.GetCell(t, r, t.Find("同じ日")!); wb.GetCell(t, r, t.Find("壊れた日")!); }
        // (Looked up: the rows times the rows, searched, took minutes.)
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 20);
    }


    [Theory]
    [InlineData("1,200", true, 1200)]
    [InlineData("1,200,000.5", true, 1200000.5)]
    [InlineData("-12,345", true, -12345)]
    [InlineData("1,5", false, 0)]
    [InlineData("12,34,567", false, 0)]
    [InlineData("1200", true, 1200)]
    public void A_comma_in_a_number_puts_its_digits_in_threes_and_nothing_else(string text, bool read, decimal value)
    {
        Assert.Equal(read, Workbook.TryNumber(text, out var n));
        if (read) Assert.Equal(value, n);
    }
}
