namespace Soro.Tests;

/// <summary>
/// `長さ in m`: a number of one unit as so many of another of its kind; and an aggregate given two values or more, of
/// those values of the row, `avg(一回目, 二回目, 三回目)`, what is empty left out. Soro-Lab F0040 and F0027, DESIGN.md §11.190.
/// </summary>
public class UnitsAndRowsTests
{
    static Workbook Book(string text) => new(text, TestDirs.New());

    static Value V(Workbook wb, string name) => wb.Values.First(v => v.Name == name).Value;

    static void Is(decimal n, string unit, Value v)
    {
        var number = Assert.IsType<NumberValue>(v);
        Assert.Equal(n, number.N);
        Assert.Equal(unit, number.Unit.ToString());
    }

    [Theory]
    [InlineData("20cm in m", 0.2, "m")]
    [InlineData("1500ms in s", 1.5, "s")]
    [InlineData("1.5h in min", 90, "min")]
    [InlineData("(2026-01-01 11:15 - 2026-01-01 10:00) in min", 75, "min")]
    [InlineData("3mg/L in g/L", 0.003, "g/L")]
    [InlineData("20cm * 20cm in m²", 0.04, "m²")]
    [InlineData("500mL in L", 0.5, "L")]
    [InlineData("4kPa in Pa", 4000, "Pa")]
    [InlineData("300円 in 円", 300, "円")]
    [InlineData("2 * 30cm in m", 0.6, "m")]
    public void A_number_of_a_unit_as_another_of_its_kind(string formula, double n, string unit)
    {
        var wb = Book($"value v = {formula}\nunit 円\n");
        Assert.Empty(wb.Diagnostics);
        Is(Workbook.OfDouble(n), unit, V(wb, "v"));
    }

    // A number worked out in binary comes back to the 15 digits it tells, by Soro's own rounding: the runtime's cast
    // gives 0.2 on .NET 10 and 0.2000000000000000111… on .NET 11, where the tests of the CI run (DESIGN.md §11.250).
    [Theory]
    [InlineData(0.2, "0.2")]
    [InlineData(0.1 + 0.2, "0.3")]
    [InlineData(0.003, "0.003")]
    [InlineData(1.0 / 3, "0.333333333333333")]
    [InlineData(-2.5, "-2.5")]
    [InlineData(123456789012345, "123456789012345")]
    [InlineData(1234567890123456789.0, "1234567890123460000")]
    [InlineData(1.5e-20, "0.000000000000000000015")]
    [InlineData(0, "0")]
    public void A_number_worked_out_in_binary_is_a_number_of_15_digits_on_any_runtime(double d, string written)
    {
        Assert.Equal(written, Workbook.OfDouble(d).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Throws<OverflowException>(() => Workbook.OfDouble(1e30));
        Assert.Throws<OverflowException>(() => Workbook.OfDouble(double.NaN));
        var wb = Book("value 根 = sqrt(0.04)\nvalue 三乗根 = 8 ^ (1 / 3)\ncheck 根 = 0.2\n");
        Assert.Empty(wb.Diagnostics);
        Is(0.2m, "", V(wb, "根"));
        Is(2m, "", V(wb, "三乗根"));
    }

    [Theory]
    [InlineData("value v = 2 in m", "SR302", "a plain number, so it is in no unit")]
    [InlineData("value v = 20cm in s", "SR302", "which is not of the kind of s")]
    [InlineData("value v = 300円 in ドル\nunit 円\nunit ドル", "SR302", "the book does not say how many ドル that is: '円' is a unit of its own kind")]
    [InlineData("value v = 300円 in ドル\nunit 円", "SR201", "unknown unit 'ドル' in 'ドル'")]
    [InlineData("value v = \"a\" in m", "SR303", "turns a number of a unit into another")]
    [InlineData("value v = 20cm in m >= 0.2m", "", "")]
    public void What_cannot_be_turned_is_said(string line, string code, string says)
    {
        var wb = Book(line + "\n");
        if (code.Length == 0) { Assert.Empty(wb.Diagnostics); Assert.Equal(BoolValue.True, V(wb, "v")); return; }
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Message.Contains(says));
    }

    [Fact]
    public void In_is_still_a_list_and_a_name()
    {
        // (`in (…)` is any of them, as ever; a column named `in` is a column.)
        var wb = Book("table t\n  col in : number\n  col 種類 : text\n  col a = 種類 in (\"x\", \"y\")\n  col b = in + 1\n  - 1, x\n");
        Assert.Empty(wb.Diagnostics);
        var t = wb.FindTable("t")!;
        Assert.Equal(BoolValue.True, wb.GetCell(t, 0, t.Find("a")!));
        Is(2, "", wb.GetCell(t, 0, t.Find("b")!));
    }

    const string Three = """
        table 測定
          col 一 : s
          col 二 : s
          col 三 : s
          col 平均 = avg(一, 二, 三)
          col 回数 = countNumbers(一, 二, 三)
          col 中 = median(一, 二, 三)
          col 大 = max(一, 二, 三)
          col 小 = min(一, 二, 三)
          col 和 = sum(一, 二, 三)
          col 偏差 = stdev(一, 二, 三)
          - 9, 9.5, 10
          - 19, 18,
          - , ,


        """;

    [Fact]
    public void An_aggregate_of_values_of_the_row_leaves_out_what_is_empty()
    {
        var wb = Book(Three);
        Assert.Empty(wb.Diagnostics);
        var t = wb.FindTable("測定")!;
        Value Cell(int row, string c) => wb.GetCell(t, row, t.Find(c)!);
        Is(9.5m, "s", Cell(0, "平均"));
        Is(3, "", Cell(0, "回数"));
        Is(9.5m, "s", Cell(0, "中"));
        Is(10, "s", Cell(0, "大"));
        Is(9, "s", Cell(0, "小"));
        Is(28.5m, "s", Cell(0, "和"));
        Assert.Equal(0.5, (double)((NumberValue)Cell(0, "偏差")).N, 10);
        // (Two there: of those two.)
        Is(18.5m, "s", Cell(1, "平均"));
        Is(2, "", Cell(1, "回数"));
        // (None there: empty, and none counted.)
        Assert.IsType<EmptyValue>(Cell(2, "平均"));
        Assert.IsType<EmptyValue>(Cell(2, "和"));
        Is(0, "", Cell(2, "回数"));
        // (A spread of one value is none.)
        var one = Book(Three.Replace("- 9, 9.5, 10", "- 9, , "));
        var ot = one.FindTable("測定")!;
        Assert.IsType<EmptyValue>(one.GetCell(ot, 0, ot.Find("偏差")!));
    }

    [Theory]
    [InlineData("value v = avg(1m, 2s)", "SR302", "avg cannot mix a number in m and a number in s")]
    [InlineData("value v = avg(1, 2 where true)", "SR111", "no `where` after them")]
    public void What_an_aggregate_of_the_row_cannot_take_is_said(string line, string code, string says)
    {
        var wb = Book(line + "\n");
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Message.Contains(says));
    }

    [Fact]
    public void One_value_is_still_an_aggregate_over_the_rows()
    {
        var wb = Book(Three + "value 全部 = avg(測定.一 where 一 is not empty)\nvalue 速さ = 2km/h in m/s\n");
        Assert.Equal(0.5555555555555556, (double)((NumberValue)V(wb, "速さ")).N, 12);
        Is(14, "s", V(wb, "全部"));
    }
}
