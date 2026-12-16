namespace Soro.Tests;

/// <summary>
/// How many digits a column or a value is shown with, `places` and `sig`, and a number with its uncertainty,
/// `{{ g ± gの誤差 }}` (DESIGN.md §11.202, Soro-Lab F0029): shown so, calculated as they are.
/// </summary>
public class DigitsTests
{
    const string Book = """
        table 振り子
          key L
          col L : m
          col T : s
          - 0.2, 0.9
          - 0.7, 1.674
          - 1.0, 2.0135
          places T 3, L 2

        table 試料
          key 名
          col 名 : text
          col 濃度 : mg/L
          - A, 52.14
          - B, 5.2149
          - C, 0.034951
          - D, 9.996
          sig 濃度 3

        value g = 9.79361m/s2
        value gの誤差 = 0.03482m/s2
        value 合計T = sum(振り子.T)
        sig g 4

        page p
          ```md
          g = {{ g }}、g = {{ g ± gの誤差 }}、比 = {{ 0.5 ± 0.0123 }}、零 = {{ 2.50 ± 0 }}
          ```
        """;

    static Workbook Wb() => new(Book, TestDirs.New());

    static List<string> Column(Workbook wb, string table, string column)
    {
        var t = wb.Tables.First(x => x.Name == table);
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Shown(t, r, t.Find(column)!))];
    }

    [Fact]
    public void A_column_is_shown_with_its_places_or_its_significant_figures()
    {
        var wb = Wb();
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["0.900 s", "1.674 s", "2.014 s"], Column(wb, "振り子", "T"));
        Assert.Equal(["0.20 m", "0.70 m", "1.00 m"], Column(wb, "振り子", "L"));
        // (9.996 to three: 10.0, its places counted from the number rounded.)
        Assert.Equal(["52.1 mg/L", "5.21 mg/L", "0.0350 mg/L", "10.0 mg/L"], Column(wb, "試料", "濃度"));
        // (Calculated as it is: the sum of what the file holds, not of what is shown.)
        Assert.Equal("4.5875 s", wb.Format(wb.Values.First(v => v.Name == "合計T").Value));
    }

    [Fact]
    public void A_value_is_shown_with_its_digits_and_a_page_says_a_number_with_its_uncertainty()
    {
        var wb = Wb();
        Assert.Equal("9.794 m/s²", wb.Shown(wb.Values.First(v => v.Name == "g").Value, "g"));
        Assert.Equal("g = 9.794 m/s²、g = 9.794 ± 0.035 m/s²、比 = 0.500 ± 0.012、零 = 2.50 ± 0", wb.Embed(wb.Decl.Pages[0].Texts[0].Text));
    }

    [Theory]
    [InlineData(9.79361, 0.03482, "9.794 ± 0.035")]
    [InlineData(9.87, 0.23, "9.87 ± 0.23")]
    [InlineData(1234.5, 56, "1,235 ± 56")]
    [InlineData(1234.5, 0.96, "1,234.50 ± 0.96")]
    [InlineData(0.000140, 0.0000123, "0.000140 ± 0.000012")]
    [InlineData(102.4, 15.5, "102 ± 16")]
    public void The_uncertainty_has_two_significant_figures_and_the_number_its_places(double value, double error, string said)
    {
        var (both, wrong) = Workbook.PlusMinus(new NumberValue(Workbook.OfDouble(value), Unit.None), new NumberValue(Workbook.OfDouble(error), Unit.None));
        Assert.Null(wrong);
        Assert.Equal(said, both);
    }

    [Fact]
    public void What_cannot_be_shown_so_is_said()
    {
        var wb = new Workbook(Book.Replace("sig 濃度 3", "sig 濃さ 3").Replace("places T 3, L 2", "places T 3, L 2\n  sig T 2").Replace("sig g 4", "sig h 4"), TestDirs.New());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR274" && d.Message.Contains("'試料' has no column '濃さ'"));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR274" && d.Message.Contains("the book has no value 'h'"));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("how 'T' is shown is said once"));
        Assert.Contains(new Workbook("value a = 1\nsig a 0\n", TestDirs.New()).Diagnostics, d => d.Code == "SR110" && d.Message.Contains("N from 1 to 15"));
        var units = new Workbook("value a = 1m\nvalue b = 1s\n\npage p\n  ```md\n  {{ a ± b }}\n  ```\n", TestDirs.New());
        Assert.Contains("⚠", units.Embed(units.Decl.Pages[0].Texts[0].Text));
    }
}
