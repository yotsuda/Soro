namespace Soro.Tests;

/// <summary>
/// A `round(X, N)` that changes none of its rows is said (SR328): N is places after the point, and where the nearest N
/// was meant, the step is a number of the unit. DESIGN.md §11.498.
/// </summary>
public class RoundsNothingTests
{
    const string Sales = "unit 円\ntable s\n  key 品目\n  col 金額 : 円\n  col 点\n  col 比\n  - A, 1234, 12, 0.123456\n  - B, 5678, 17, 0.5\n  - C, 9012, 23, 0.25\n";

    static Workbook Book(string more) => new(Sales + more, TestDirs.New());

    static List<string> Told(Workbook wb) => [.. wb.Diagnostics.Where(d => d.Code == "SR328").Select(d => d.Message)];

    [Fact]
    public void Places_that_change_no_whole_number_are_said_with_the_step_that_was_meant()
    {
        var wb = Book("  col 丸め = round(金額, 10)\n  col 五 = round(点, 5)\n  col 足して = round(金額 + 1円, 2) + 0円\n");
        Assert.Equal(
        [
            "'s.丸め': `round(金額, 10)` changes none of its 3 rows: the number after the comma is how many places after the point are kept (10 of them). To the nearest 10, a number of its unit: round(金額, 10円)",
            "'s.五': `round(点, 5)` changes none of its 3 rows: the number after the comma is how many places after the point are kept (5 of them). To the nearest 5, round(点 / 5) * 5",
            "'s.足して': `round(金額 + 1円, 2)` changes none of its 3 rows: the number after the comma is how many places after the point are kept (2 of them). To the nearest 2, a number of its unit: round(金額 + 1円, 2円)",
        ], Told(wb));
        Assert.All(wb.Diagnostics.Where(d => d.Code == "SR328"), d => Assert.Equal(Severity.Warning, d.Severity));
        // The step, as it says: the nearest ten.
        var stepped = Book("  col 丸め = round(金額, 10円)\n  col 五 = round(点 / 5) * 5\n");
        Assert.Empty(stepped.Diagnostics);
        var t = stepped.FindTable("s")!;
        Assert.Equal(["1,230 円", "5,680 円", "9,010 円"], Enumerable.Range(0, 3).Select(r => stepped.Shown(t, r, t.Find("丸め")!)));
        Assert.Equal(["10", "15", "25"], Enumerable.Range(0, 3).Select(r => stepped.Shown(t, r, t.Find("五")!)));
    }

    [Fact]
    public void A_round_that_changes_a_row_or_could_is_what_it_says()
    {
        // 比 has places to cut (one row is changed); numbers that are not whole, of fewer than ten places, could be.
        Assert.Empty(Told(Book("  col 二桁 = round(比, 2)\n  col 六桁 = round(比, 6)\n  col 零 = round(金額 / 3)\n  col 桁なし = round(金額, 0)\n")));
        // Ten places or more that change nothing are said of any numbers; where they change one, not.
        Assert.Single(Told(Book("  col 十二 = round(比, 12)\n")));
        Assert.Empty(Told(Book("  col 十二 = round(比 / 3, 12)\n")));
        // Within an aggregate the rows are its own: not looked at.
        Assert.Empty(Told(Book("  col 合計 = sum(round(金額, 10))\n")));
    }

    [Fact]
    public void A_value_at_the_margin_is_said_of_ten_places_or_more_alone()
    {
        var wb = Book("value 合計 = round(sum(s.金額), 10)\nvalue 平均 = round(avg(s.点), 1)\n");
        Assert.Equal(["value '合計': `round(sum(s.金額), 10)` changes nothing: the number after the comma is how many places after the point are kept (10 of them). To the nearest 10, a number of its unit: round(sum(s.金額), 10円)"], Told(wb));
    }

    [Fact]
    public void It_is_said_again_or_not_as_the_rows_change_from_one_version_to_the_next()
    {
        var dir = TestDirs.New();
        const string book = "table s from \"s.csv\"\n  key 品目\n  col 丸め = round(点, 5)\n";
        File.WriteAllText(Path.Combine(dir, "s.csv"), "品目,点\nA,12\nB,17\n");
        var first = new Workbook(book, dir);
        Assert.Single(Told(first));
        // A number that is not whole comes: five places could change it, and nothing is said. Gone again, it is said.
        File.WriteAllText(Path.Combine(dir, "s.csv"), "品目,点\nA,12\nB,17.5\n");
        var second = new Workbook(book, dir, previous: first);
        Assert.Equal(Told(new Workbook(book, dir)), Told(second));
        Assert.Empty(Told(second));
        File.WriteAllText(Path.Combine(dir, "s.csv"), "品目,点\nA,12\nB,17\nC,3\n");
        var third = new Workbook(book, dir, previous: second);
        Assert.Equal(Told(new Workbook(book, dir)), Told(third));
        Assert.Contains("none of its 3 rows", Assert.Single(Told(third)));
    }
}
