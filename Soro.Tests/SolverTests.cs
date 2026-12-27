namespace Soro.Tests;

/// <summary>`solve`: values of a book found so that conditions hold, and something is as large or as small as it can be.</summary>
public class SolverTests
{
    const string Plan = """
        value 設計工数 = 10人日
        value 実装工数 = 20人日 // the larger part
        value 試験工数 = 5人日
        value 総費用 = 設計工数 * 10万円/人日 + 実装工数 * 8万円/人日 + 試験工数 * 6万円/人日
        value 利益 = 設計工数 * 3万円/人日 + 実装工数 * 5万円/人日 + 試験工数 * 2万円/人日

        solve 配分
          vary 設計工数, 実装工数, 試験工数
          maximize 利益
          subject to 総費用 <= 450万円
          subject to 設計工数 >= 10人日
          subject to 試験工数 >= 実装工数 * 0.3
          subject to 実装工数 <= 30人日
        unit 人日
        unit 円

        """;

    static string Value(Workbook wb, string name) => wb.Format(wb.Values.First(v => v.Name == name).Value);

    [Fact]
    public void What_is_linear_is_solved_to_the_best_there_is_and_written_into_the_lines_of_the_values()
    {
        var dir = TestDirs.New();
        var before = new Workbook(Plan, dir);
        Assert.DoesNotContain(before.Diagnostics, d => d.Severity == Severity.Error);
        // As the book stands: the conditions hold or not, and what the objective comes to. Nothing is solved by calculating.
        var state = Assert.Single(Solver.States(before));
        Assert.Equal("1,400,000 円", state.Objective);
        Assert.Equal([true, true, false, true], state.Conditions.Select(c => c.Holds));

        var result = Solver.Solve(Plan, dir);
        Assert.Equal("optimal", result.Status);
        // 実装 is worth the most for what it costs, and is held at 30; 試験 must be 9 for it, and is worth more than 設計
        // for what is left of the 450: 設計 stays at its least, 試験 takes the rest.
        Assert.Equal(["設計工数: 10人日 -> 10人日", "実装工数: 20人日 -> 30人日", "試験工数: 5人日 -> 18.333333333人日"], result.Values.Select(v => $"{v.Name}: {v.Was} -> {v.Now}"));
        Assert.True(result.After!.Holds);
        // The book with the numbers written in: the lines of the values alone, what stands after a number kept.
        Assert.Contains("value 実装工数 = 30人日 // the larger part\n", result.Text);
        Assert.Contains("value 試験工数 = 18.333333333人日\n", result.Text);     // (the fewest digits with which the book shows what it shows with them all: the cost 4,500,000 円)
        var after = new Workbook(result.Text!, dir);
        Assert.DoesNotContain(after.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("2,166,666.6667 円", Value(after, "利益"));
        // Solved again, there is nothing to change.
        Assert.Equal("as it was", Solver.Solve(result.Text!, dir).Status);
        // As small as it can be: the other way.
        var least = Solver.Solve(Plan.Replace("maximize 利益", "minimize 総費用").Replace("subject to 実装工数 <= 30人日\n", "subject to 実装工数 >= 5人日\n"), dir);
        Assert.Equal("optimal", least.Status);
        Assert.Equal(["10人日", "5人日", "1.5人日"], least.Values.Select(v => v.Now));
    }

    [Fact]
    public void One_value_is_found_that_makes_an_equation_hold_linear_or_not()
    {
        var dir = TestDirs.New();
        // What price makes the profit nothing.
        var even = Solver.Solve("value 単価 = 100円\nvalue 数量 = 50\nvalue 利益 = 単価 * 数量 - 8000円\n\nsolve 損益分岐\n  vary 単価\n  subject to 利益 = 0円\nunit 円\n", dir);
        Assert.Equal(("found", "160円"), (even.Status, even.Values.Single().Now));
        // A number that cannot be written out (2,900,000 / 35): written with the digits that tell, and what it leaves over
        // (a tenth of a yen of millions) is not the condition failing. The book says so too, as it stands.
        string odd = "value 単価 = 12万円\nvalue 売上 = 35 * 単価\nvalue 費用 = 290万円\nvalue 利益 = 売上 - 費用\n\nsolve 損益分岐\n  vary 単価\n  subject to 利益 = 0円\nunit 円\n";
        var cut = Solver.Solve(odd, dir);
        Assert.Equal(("found", "82857.1428571429円"), (cut.Status, cut.Values.Single().Now));
        Assert.True(Solver.States(new Workbook(cut.Text!, dir)).Single().Holds);
        Assert.False(Solver.States(new Workbook(odd, dir)).Single().Holds);
        // Not linear in the value (it is multiplied with itself): found by halving. A rate, written as a rate.
        var rate = Solver.Solve("value 利率 = 5%\nvalue 終価 = 100 * (1 + 利率) * (1 + 利率)\n\nsolve 利回り\n  vary 利率\n  subject to 終価 = 121\n", dir);
        Assert.Equal(("found", "10%"), (rate.Status, rate.Values.Single().Now));
        Assert.Contains("not linear", rate.Message);
        Assert.Contains("value 利率 = 10%\n", rate.Text);
    }

    [Fact]
    public void Values_that_are_whole_numbers_are_found_whole()
    {
        var dir = TestDirs.New();
        // Without `: int` the best is a = 3, b = 1.5 (21); with whole numbers it is a = 4, b = 0 (20): not the first rounded.
        string book = "value a = 0\nvalue b = 0\n\nsolve s\n  vary a : int, b : int\n  maximize 5 * a + 4 * b\n  subject to 6 * a + 4 * b <= 24\n  subject to a + 2 * b <= 6\n  subject to a >= 0\n  subject to b >= 0\n";
        var loose = Solver.Solve(book.Replace(" : int", ""), dir);
        Assert.Equal(("optimal", "3, 1.5"), (loose.Status, string.Join(", ", loose.Values.Select(v => v.Now))));
        var whole = Solver.Solve(book, dir);
        Assert.Equal(("optimal", "4, 0"), (whole.Status, string.Join(", ", whole.Values.Select(v => v.Now))));
        Assert.Contains("with whole numbers", whole.Message);
        // One whole, one not: the whole one is whole, the other takes what is left.
        var mixed = Solver.Solve(book.Replace("a : int, b : int", "a, b : int"), dir);
        Assert.Equal(("optimal", "3.333333, 1"), (mixed.Status, string.Join(", ", mixed.Values.Select(v => v.Now))));
        // People: as few as do the work. And no whole number that meets an equation is said.
        var people = Solver.Solve("value 人数 = 1人\nvalue 月数 = 20\n\nsolve 体制\n  vary 人数 : int\n  minimize 人数\n  subject to 人数 * 月数 >= 47人\nunit 人\n", dir);
        Assert.Equal(("optimal", "3人"), (people.Status, people.Values.Single().Now));
        Assert.Equal("infeasible", Solver.Solve("value a = 1\n\nsolve s\n  vary a : int\n  subject to 3 * a = 7\n", dir).Status);
        Assert.Contains(new Workbook("value a = 1\n\nsolve s\n  vary a : number\n", dir).Diagnostics, f => f.Message.Contains("only `: int` may stand"));
    }

    [Theory]
    [InlineData("value a = 1\n\nsolve s\n  vary a\n  subject to a >= 10\n  subject to a <= 5\n", "infeasible", "no values meet all the conditions")]
    [InlineData("value a = 1\n\nsolve s\n  vary a\n  maximize a\n  subject to a >= 0\n", "unbounded", "can be made as large as wished")]
    [InlineData("value a = 1\nvalue b = 1\n\nsolve s\n  vary a, b\n  maximize a * b\n  subject to a + b <= 10\n", "not linear", "is not linear in the values varied")]
    [InlineData("value a = 1\nvalue b = a * 2\n\nsolve s\n  vary b\n  subject to b = 4\n", "wrong", "'b' is calculated")]
    [InlineData("value a = 1\n\nsolve s\n  vary c\n  subject to a = 4\n", "wrong", "'c' is not a value of the book")]
    [InlineData("value a = 1円\n\nsolve s\n  vary a\n  subject to a = 4個\nunit 円\nunit 個\n", "wrong", "does not compare two numbers")]
    [InlineData("value a = 1\n\nsolve s\n  vary a\n", "wrong", "it asks for nothing")]
    [InlineData("value a = 1\n", "wrong", "the book has no `solve` block")]
    public void What_cannot_be_solved_is_said_and_nothing_is_written(string book, string status, string says)
    {
        var result = Solver.Solve(book, TestDirs.New());
        Assert.Equal(status, result.Status);
        Assert.Contains(says, result.Message);
        Assert.Null(result.Text);
        Assert.False(result.Solved);
    }

    [Theory]
    [InlineData("solve s\n  vary a\n  subject to a + 1\n", "a condition compares two things")]
    [InlineData("solve s\n  vary a\n  maximize a\n  minimize a\n", "write `maximize` or `minimize` once")]
    [InlineData("solve s\n  vary a\n  subject\n", "write `subject to`")]
    [InlineData("solve s\n  vary a\n  subject to\n    a >= 1\n", "`subject to` says its condition on its own line")]
    [InlineData("solve s\n  vary a\n  subject to\n    a >= 1\n    a <= 5\n", "unknown keyword 'a' under solve")]
    [InlineData("solve s\n  change a\n", "unknown keyword 'change' under solve")]
    public void A_solve_that_is_not_written_so_is_said(string solve, string says)
    {
        var wb = new Workbook("value a = 1\n\n" + solve, TestDirs.New());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR110" && d.Message.Contains(says));
    }

    [Fact]
    public void Values_of_a_table_are_solved_through_what_the_book_calculates_from_them()
    {
        // The rate that brings the cost of the rows to a budget: the values varied reach the answer through a table.
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "work.csv"), "task,days\ndesign,10\nbuild,25\ntest,8\n");
        string book = "value 単価 = 5万円\n\ntable work from \"work.csv\"\n  key task\n  col cost = days * 単価\n  total cost\n\nsolve 予算内\n  vary 単価\n  subject to sum(work.cost) = 430万円\nunit 円\n";
        var result = Solver.Solve(book, dir);
        Assert.Equal(("found", "100000円"), (result.Status, result.Values.Single().Now));
        Assert.Equal("4,300,000 円", new Workbook(result.Text!, dir).Query("sum(work.cost)").Split("=> ")[^1]);
        // Named, when the book has more than one; and one that is not there is said.
        Assert.Equal("found", Solver.Solve(book, dir, "予算内").Status);
        Assert.Contains("the book has no solve 'x'", Solver.Solve(book, dir, "x").Message);
    }

    // The number found took the place of the value's first line alone: `value 単価 = (` became `value 単価 = 10万円`, and
    // the `5万円) : 円` under it stood on, a line the book cannot read (DESIGN.md §11.509).
    [Fact]
    public void A_value_written_over_several_lines_is_written_on_one_with_what_was_found()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "work.csv"), "task,days\ndesign,10\nbuild,25\ntest,8\n");
        string book = "unit 円\nvalue 単価 = (\n    5万円) : 円 // a day\nvalue 上限 = 430万円\n\ntable work from \"work.csv\"\n  key task\n  col cost = days * 単価\n\nsolve 予算内\n  vary 単価\n  subject to sum(work.cost) = 上限\n";
        Assert.DoesNotContain(new Workbook(book, dir).Diagnostics, d => d.Severity == Severity.Error);
        var result = Solver.Solve(book, dir);
        var found = result.Values.Single();
        Assert.Equal(("found", "100000円", 2, 1), (result.Status, found.Now, found.Line, found.More));
        // Its type and its note stay, the line it went on over is gone, and the lines after it are as they were.
        Assert.Equal("value 単価 = 100000円 : 円 // a day", found.Written);
        Assert.StartsWith("unit 円\nvalue 単価 = 100000円 : 円 // a day\nvalue 上限 = 430万円\n\ntable work", result.Text);
        var after = new Workbook(result.Text!, dir);
        Assert.DoesNotContain(after.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("4,300,000 円", after.Query("sum(work.cost)").Split("=> ")[^1]);
        Assert.Equal("as it was", Solver.Solve(result.Text!, dir).Status);
    }
}
