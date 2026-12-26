namespace Soro.Tests;

/// <summary>
/// What a report of measurements needs of a formula (DESIGN.md §11.184): the root and the power with their units, pi,
/// the logarithms; small numbers and numbers beside a round one shown as they are; a root found by `solve` close by.
/// </summary>
public class MeasuredDataTests
{
    static string Of(string formula, string before = "") => new Workbook(before + $"value x = {formula}\nunit 円\nunit 個\nunit 回\n", TestDirs.New()) is var wb && wb.Values.First(v => v.Name == "x").Value is var v
        ? v is ErrorValue e ? e.Code + ": " + e.Message : wb.Format(v) : "";

    [Theory]
    [InlineData("sqrt(6.25)", "2.5")]
    [InlineData("sqrt(0)", "0")]
    [InlineData("sqrt(2) * sqrt(2)", "2")]
    [InlineData("sqrt(4m * 9m)", "6 m")]                    // the root of m2 is m
    [InlineData("sqrt(9m/回 * 1m/回) * 2回", "6 m")]
    [InlineData("2 ^ 10", "1,024")]
    [InlineData("2 ^ -2", "0.25")]
    [InlineData("-2 ^ 2", "-4")]                             // as on paper: -(2 ^ 2)
    [InlineData("(-2) ^ 2", "4")]
    [InlineData("2 ^ 3 ^ 2", "512")]                         // from the right
    [InlineData("2 * 3 ^ 2", "18")]
    [InlineData("9 ^ 0.5", "3")]
    [InlineData("3m ^ 2", "9 m²")]
    [InlineData("(4m * 4m) ^ 0.5", "4 m")]
    [InlineData("8 ^ (1 / 3)", "2")]
    [InlineData("4 * pi() * pi() / 4.031033", "9.7936")]
    [InlineData("round(exp(1), 6)", "2.7183")]
    [InlineData("ln(exp(2))", "2")]
    [InlineData("log10(1000)", "3")]
    [InlineData("0 - log10(0.1)", "1")]
    public void A_root_a_power_pi_and_the_logarithms(string formula, string expected) => Assert.Equal(expected, Of(formula));

    [Theory]
    [InlineData("sqrt(0 - 4)", "SR304", "has no square root")]
    [InlineData("sqrt(4円)", "SR302", "a root halves each unit")]
    [InlineData("3m ^ 0.5", "SR302", "has no unit")]
    [InlineData("2 ^ 3個", "SR302", "raised to a plain number")]
    [InlineData("0 ^ -1", "SR304", "zero has no power below nothing")]
    [InlineData("(0 - 8) ^ 0.5", "SR304", "less than nothing")]
    [InlineData("ln(0)", "SR304", "has no logarithm")]
    [InlineData("log10(5m)", "SR302", "takes a plain number")]
    [InlineData("pi(3)", "SR", "pi(): 3.14159")]
    [InlineData("sqrt(\"a\")", "SR303", "sqrt needs a number")]
    public void What_has_no_root_or_power_is_said(string formula, string code, string says)
    {
        string got = Of(formula);
        Assert.StartsWith(code, got);
        Assert.Contains(says, got);
    }

    [Fact]
    public void An_empty_cell_under_a_root_is_empty_not_nothing()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,v\n1,9\n2,\n");
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col r = sqrt(v ?? 16)\n  col p = (v ?? 2) ^ 2\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.Tables.First(x => x.Name == "t");
        Assert.Equal(["3", "4"], Enumerable.Range(0, 2).Select(r => wb.Format(wb.GetCell(t, r, t.Find("r")!))));
        Assert.Equal(["81", "4"], Enumerable.Range(0, 2).Select(r => wb.Format(wb.GetCell(t, r, t.Find("p")!))));
    }

    [Fact]
    public void A_variance_is_in_the_unit_squared_and_its_root_in_the_unit()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,L,y\n1,0.2,0.81\n2,0.4,1.62\n3,0.6,2.41\n");
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n  col L : m\n  col Ly = L * y\n\nvalue v = var(t.L)\nvalue s = sqrt(var(t.L))\nvalue 共分散 = (sum(t.Ly) - count(t) * avg(t.L) * avg(t.y)) / (count(t) - 1)\nvalue r = 共分散 / sqrt(var(t.L) * var(t.y))\ncheck s = stdev(t.L)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        string Of(string name) => wb.Format(wb.Values.First(x => x.Name == name).Value);
        Assert.Equal("0.04 m²", Of("v"));
        Assert.Equal("0.2 m", Of("s"));
        Assert.Equal("0.99997", Of("r"));           // a plain number: m over m
    }

    [Fact]
    public void They_are_formulas_of_Excel_too()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,v\n1,9\n2,16\n");
        string book = "table t from \"t.csv\"\n  key id\n  col r = sqrt(v) * pi()\n  col p = v ^ 2 + exp(ln(v)) + log10(v)\n";
        string path = Path.Combine(dir, "b.soro");
        File.WriteAllText(path, book);
        var result = XlsxExport.Write(new Workbook(book, dir), Path.Combine(dir, "b.xlsx"));
        Assert.DoesNotContain(result.Notes, n => n.Contains("is written as values"));
        using var zip = System.IO.Compression.ZipFile.OpenRead(Path.Combine(dir, "b.xlsx"));
        using var sheet = new StreamReader(zip.Entries.First(e => e.FullName.StartsWith("xl/worksheets/")).Open());
        string xml = sheet.ReadToEnd();
        foreach (string f in new[] { "SQRT(", "PI()", "^2", "EXP(", "LN(", "LOG10(" }) Assert.Contains(f, xml);
    }

    [Theory]
    [InlineData("0.00014", "0.00014")]                       // four digits that tell, not 0.0001
    [InlineData("0.0000877", "0.0000877")]
    [InlineData("0.009364827", "0.009365")]
    [InlineData("0.9999557", "0.99996")]                     // not 1: the digit cut was a zero
    [InlineData("0.9999929", "0.99999")]
    [InlineData("4.031033", "4.03103")]
    [InlineData("1 / 3", "0.3333")]                          // as before
    [InlineData("2 / 3 * 3", "2")]                           // what a division leaves is not shown
    [InlineData("1234567.891", "1,234,567.891")]
    [InlineData("0.5000001", "0.5000001")]
    [InlineData("0.50000001", "0.5")]                        // seven digits that tell, no more
    [InlineData("4499999.99997", "4,500,000")]
    [InlineData("12.5", "12.5")]
    public void A_number_is_shown_so_that_four_digits_do_not_say_another(string formula, string expected) => Assert.Equal(expected, Of(formula));

    [Fact]
    public void A_check_that_does_not_hold_shows_two_numbers_that_differ_and_an_explanation_what_to_calculate_from()
    {
        var dir = TestDirs.New();
        var wb = new Workbook("value 円周率 = 3.14159265358979\nvalue 傾き = 4.031033\nvalue g = 4 * 円周率 * 円周率 / 傾き\nvalue u = 0.01\nvalue 分散 = 0.0000877\ncheck \"root\" u * u = 分散\n", dir);
        string explained = wb.Explain("g");
        Assert.Contains("円周率 = 3.141592654", explained);
        Assert.Contains("傾き = 4.031033", explained);
        Assert.Contains("=> 9.79362", explained);
        var check = Assert.Single(wb.Diagnostics, d => d.Code == "SR401");
        Assert.Contains("分散 = 0.0000877", check.Message);
        Assert.Contains("u = 0.01", check.Message);
    }

    [Fact]
    public void A_cell_of_a_table_that_leaves_rows_out_is_explained_with_its_formula()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "長さ(cm),1回目(s)\n70,16.74\n90,19.17\n");
        var wb = new Workbook("table 振り子 from \"t.csv\"\n  names 長さcm, t1\n  where line() > 1\n  key 長さcm\n  col T = number(t1) / 10\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        string explained = wb.Explain("振り子[\"70\"].T");
        Assert.Contains("= number(t1) / 10", explained);
        Assert.Contains("=> 1.674", explained);
    }

    [Theory]
    [InlineData("0.01")]      // beside the root: a first step of 1 went over it, and "infeasible" was said
    [InlineData("1")]
    [InlineData("250")]
    public void A_root_is_found_by_solve_from_close_by_and_from_far_and_written_with_the_digits_it_has(string start)
    {
        var dir = TestDirs.New();
        string book = $"value 分散 = 0.0000877\nvalue u = {start}\n\nsolve 根\n  vary u\n  subject to u * u = 分散\n  subject to u >= 0\n";
        var result = Solver.Solve(book, dir);
        Assert.Equal("found", result.Status);
        // 0.00936482781…: with seven digits that tell, not the four that held "to a ten-millionth of 1".
        Assert.StartsWith("0.0093648", Assert.Single(result.Values).Now);
    }

    [Fact]
    public void Where_solve_finds_no_value_it_does_not_say_that_there_is_none()
    {
        var result = Solver.Solve("value u = 1\n\nsolve s\n  vary u\n  subject to u * u = 0 - 4\n", TestDirs.New());
        Assert.Equal("not found", result.Status);
        Assert.Contains("it may have none", result.Message);
    }
}
