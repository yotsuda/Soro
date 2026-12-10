using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// A check can be called by what it says (`check "合計がファイルと合う" sum(…) = sum(…)`, DESIGN.md §11.88): the label is
/// a string before the formula, with no mark between, and it is what the check is called where it is shown.
/// </summary>
public class CheckLabelTests
{
    static CheckDecl Only(string line)
    {
        var wb = new Workbook("value x = 5\nvalue s = \"a\"\n" + line + "\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code.StartsWith("SR1", StringComparison.Ordinal));
        return wb.Decl.Checks.Single();
    }

    [Fact]
    public void A_string_the_formula_does_not_go_on_from_is_the_label()
    {
        var c = Only("check \"x is under ten\" x < 10");
        Assert.Equal(("x is under ten", "x < 10"), (c.Label, c.Formula.Text.Trim()));
        // With warn at the end, a formula that begins with a name, a call, `(`, `not` or a number.
        Assert.Equal("ピボットの合計が合う", Only("check \"ピボットの合計が合う\" x = 5 warn").Label);
        Assert.True(Only("check \"warned\" x = 5 warn").Warn);
        Assert.Equal(("in parentheses", "(x + 1) < 10"), (Only("check \"in parentheses\" (x + 1) < 10").Label, Only("check \"in parentheses\" (x + 1) < 10").Formula.Text.Trim()));
        Assert.Equal("called", Only("check \"called\" abs(x) = 5").Label);
        Assert.Equal("negated", Only("check \"negated\" not x = 4").Label);
        Assert.Equal("a number first", Only("check \"a number first\" 5 = x").Label);
        Assert.Equal("a string first", Only("check \"a string first\" \"a\" = s").Label);
    }

    [Fact]
    public void A_string_the_formula_goes_on_from_is_the_formula_as_it_always_was()
    {
        // `"a" = s`: a comparison of the string; and with `and`, the same. No label.
        var c = Only("check \"a\" = s");
        Assert.Null(c.Label);
        Assert.Equal("\"a\" = s", c.Formula.Text.Trim());
        Assert.Null(Only("check \"a\" = s and x = 5").Label);
        Assert.Null(Only("check x < 10").Label);
    }

    [Fact]
    public void An_empty_label_is_refused()
    {
        var wb = new Workbook("value x = 5\ncheck \"  \" x < 10\n", TestDirs.New());
        Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("label"));
    }

    [Fact]
    public void A_check_that_does_not_hold_is_called_by_its_label_with_its_formula_after_it()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "k,n\na,1\nb,-2\n");
        var wb = new Workbook("value x = 5\ncheck \"x is small\" x < 3\n\ntable t from t.csv\n  key k\n  col n : int\n  check \"no negative counts\" n >= 0 warn\n", dir);
        var book = wb.Diagnostics.Single(d => d.Code == "SR401");
        Assert.StartsWith("check \"x is small\" (`x < 3`) does not hold", book.Message);
        var rows = wb.Diagnostics.Single(d => d.Code == "SR402");
        Assert.StartsWith("check \"no negative counts\" (`n >= 0`) does not hold for 1 of 2 rows", rows.Message);
        // The model the preview is drawn from carries it.
        var model = BookModel.Build(wb);
        Assert.Equal(["x is small", "no negative counts"], model.Checks.Select(c => c.Label).OrderBy(l => l == "no negative counts").ToArray());
    }
}
