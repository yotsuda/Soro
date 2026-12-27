namespace Soro.Tests;

/// <summary>
/// What the type after a value's formula comes to is of the value as its lines are: `value r = 0.5 : 月次` is no type
/// while a table goes by 月次, and a number in 月次 once the name is a unit's. The value of the version before was taken
/// by its lines alone, which are the same in both. DESIGN.md §11.511.
/// </summary>
public class TypeOfAValueTests
{
    const string Rate = "\nvalue r = 0.5 : 月次\nvalue twice = r * 2\n";

    [Theory]
    // The name is a table's, then a unit's; and the other way.
    [InlineData("table 月次\n  key k\n  - a\n", "unit 月次\n\ntable 月別\n  key k\n  - a\n")]
    [InlineData("unit 月次\n\ntable 月別\n  key k\n  - a\n", "table 月次\n  key k\n  - a\n")]
    // A unit said, then not; and one of another kind.
    [InlineData("unit 月次\n", "")]
    [InlineData("", "unit 月次\n")]
    [InlineData("unit 月次 = 12回\nunit 回\n", "unit 月次\n")]
    public void The_value_made_from_the_version_before_is_the_one_made_anew(string before, string after)
    {
        var dir = TestDirs.New();
        var first = new Workbook(before + Rate, dir);
        Assert.Equal(Equivalence.Seen(new Workbook(after + Rate, dir)), Equivalence.Seen(new Workbook(after + Rate, dir, null, default, first)));
    }
}
