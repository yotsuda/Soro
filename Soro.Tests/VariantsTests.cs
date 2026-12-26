namespace Soro.Tests;

/// <summary>The book with other values: scenarios laid out side by side, and tests held to.</summary>
public class VariantsTests
{
    const string Model = """
        value 売上 = 1000万円
        value 原価率 = 60%
        value 固定費 = 200万円
        value 利益 = 売上 * (1 - 原価率) - 固定費
        unit 円

        """;

    [Fact]
    public void Scenarios_are_the_book_with_other_values_laid_out_side_by_side()
    {
        var dir = TestDirs.New();
        var wb = new Workbook(Model + "scenario 楽観\n  given 売上 = 1200万円\n  given 原価率 = 55%\n\nscenario 悲観\n  given 売上 = 800万円\n  given 原価率 = 70%\nunit 円\n", dir);
        Assert.Empty(Variants.All(wb));
        var compared = Variants.Compared(wb)!;
        Assert.Equal(["value", "as written", "楽観", "悲観"], compared.Columns);
        // The values that come out otherwise in one of them: those given, and what is calculated from them. Not 固定費.
        Assert.Equal(["売上|10,000,000 円|12,000,000 円|8,000,000 円", "原価率|60%|55%|70%", "利益|2,000,000 円|3,400,000 円|400,000 円"], compared.Rows.Select(r => string.Join("|", r)));
        // The book itself is as it was written.
        Assert.Equal("2,000,000 円", wb.Format(wb.Values.First(v => v.Name == "利益").Value));
        // In the report, and as a table of the preview.
        Assert.Contains("scenarios: 2 beside the book as written, 3 values that differ", TextReport.Render(wb, 10));
        var model = BookModel.Build(wb).Tables.Single(t => t.Name == Variants.Table);
        Assert.True(model.View);
        Assert.Equal(3, model.RowCount);
        // A book without scenarios has no such table.
        Assert.Null(Variants.Compared(new Workbook(Model, dir)));
    }

    [Fact]
    public void A_scenario_may_give_a_value_a_formula_and_one_that_cannot_be_calculated_is_said()
    {
        var dir = TestDirs.New();
        // A formula in place of a number: the fixed cost a tenth of the sales.
        var formula = new Workbook(Model + "scenario 比例\n  given 固定費 = 売上 * 0.1\n", dir);
        Assert.Equal("固定費|2,000,000 円|1,000,000 円", string.Join("|", Variants.Compared(formula)!.Rows[0]));
        // A name that is no value; a value given twice; no value at all; and one with which the book does not calculate.
        Assert.Contains(Variants.All(new Workbook(Model + "scenario x\n  given 人数 = 3\n", dir)), d => d.Code == "SR251" && d.Message.Contains("'人数' is not a value of the book"));
        Assert.Contains(Variants.All(new Workbook(Model + "scenario x\n  given 売上 = 1円\n  given 売上 = 2円\nunit 円\n", dir)), d => d.Code == "SR251" && d.Message.Contains("given twice"));
        Assert.Contains(Variants.All(new Workbook(Model + "scenario x\n", dir)), d => d.Code == "SR251" && d.Message.Contains("it gives no value"));
        var units = new Workbook(Model + "scenario x\n  given 売上 = 3個\nunit 個\n", dir);
        Assert.Contains(Variants.All(units), d => d.Code == "SR252" && d.Severity == Severity.Warning && d.Message.Contains("does not calculate"));
        Assert.Contains("#SR", Variants.Compared(units)!.Rows.Single(r => r[0] == "利益")[2]);
        // The name of the table is the scenarios' own.
        Assert.Contains(Variants.All(new Workbook(Model + "table scenarios\n  col a\n  - 1\n\nscenario x\n  given 売上 = 1円\nunit 円\n", dir)), d => d.Code == "SR203");
        // What is not written so is said by the line.
        Assert.Contains(new Workbook(Model + "scenario x\n  given 売上 1200万円\nunit 円\n", dir).Diagnostics, d => d.Code == "SR110" && d.Message.Contains("NAME = NUMBER"));
    }

    [Fact]
    public void A_test_says_what_the_book_must_come_to_with_given_values_whatever_its_own_are()
    {
        var dir = TestDirs.New();
        string tests = "test 通常の利益計算\n  given 売上 = 1000万円\n  given 原価率 = 60%\n  expect 利益 = 200万円\n\ntest 売上が無ければ固定費だけ損をする\n  given 売上 = 0円\n  expect 利益 = -200万円\nunit 円\n";
        var wb = new Workbook(Model + tests, dir);
        Assert.Equal([true, true], Variants.Tests(wb).Select(t => t.Passed));
        Assert.Empty(Variants.All(wb));
        Assert.Contains("tests: 2 of 2 pass", TextReport.Render(wb, 10));
        // The book's own values are other ones now: the tests still pass (they are about the formulas).
        var other = new Workbook(Model.Replace("value 売上 = 1000万円", "value 売上 = 5000万円") + tests, dir);
        Assert.Equal([true, true], Variants.Tests(other).Select(t => t.Passed));
        // A formula changed into one that calculates something else: the tests tell, at the line of what was expected.
        var broken = new Workbook(Model.Replace("売上 * (1 - 原価率) - 固定費", "売上 * 原価率 - 固定費") + tests, dir);
        Assert.Equal([false, true], Variants.Tests(broken).Select(t => t.Passed));
        var said = Assert.Single(Variants.All(broken), d => d.Code == "SR420");
        Assert.Equal((Severity.Error, Model.Split('\n').Length + 3), (said.Severity, said.Line));
        Assert.Contains("expected `利益 = 200万円`, but it is 4,000,000 円 = 2,000,000 円", said.Message);
        Assert.Contains("tests: 1 of 2 pass", TextReport.Render(broken, 10));
    }

    [Theory]
    [InlineData("test 何も期待しない\n  given 売上 = 1円\nunit 円\n", "SR253", "it expects nothing")]
    [InlineData("test 無い値\n  given 人数 = 1\n  expect 利益 = 0円\nunit 円\n", "SR253", "'人数' is not a value of the book")]
    [InlineData("test 単位が違う\n  expect 利益 = 3個\nunit 個\n", "SR253", "`expect 利益 = 3個` cannot be told")]
    [InlineData("test 真偽でない\n  expect 利益\n", "SR253", "what is expected comes to true or false")]
    public void A_test_that_cannot_be_made_is_said(string test, string code, string says) =>
        Assert.Contains(Variants.All(new Workbook(Model + test, TestDirs.New())), d => d.Code == code && d.Severity == Severity.Error && d.Message.Contains(says));

    // A line each, as every line of a book: `given` and `expect` are no heads with their lines further in (they were, and
    // a scenario's values had no word at all: DESIGN.md §11.286). Each line written the old way is told how it is written.
    [Theory]
    [InlineData("test\n", "a test has a name: test NAME, or test NAME \"WORDS\"")]
    [InlineData("test t\n  売上 = 1円\nunit 円\n", "under a test, a line each: `given …`")]
    [InlineData("test t\n  given\n    売上 = 1円\n  expect 利益 = 0円\nunit 円\n", "`given` says what is given on its own line")]
    [InlineData("test t\n  given 売上 = 1円\n  expect\n    利益 = 0円\nunit 円\n", "`expect` says what must hold on its own line")]
    [InlineData("scenario s\n  売上 = 1円\nunit 円\n", "under a scenario, each thing it gives is a line `given …`")]
    [InlineData("scenario s\n  expect 利益 = 0円\nunit 円\n", "under a scenario, each thing it gives is a line `given …`")]
    [InlineData("scenario s\n  work show task, days\n    - a, 1\n", "under a scenario, each thing it gives is a line `given …`")]
    public void A_test_that_is_not_written_so_is_said(string test, string says) =>
        Assert.Contains(new Workbook(Model + test, TestDirs.New()).Diagnostics, d => d.Code == "SR110" && d.Message.Contains(says));

    // What a test expects is any condition, as a check says one: of texts, of rows, each way of comparing as written.
    // (Two numbers alone were compared, and `<` as `<=`: a test that expected less passed on the same.)
    [Theory]
    [InlineData("expect 判定 = \"黒字\"", true)]
    [InlineData("expect 判定 = \"赤字\"", false)]
    [InlineData("expect 利益 < 200万円", false)]
    [InlineData("expect 利益 <= 200万円", true)]
    [InlineData("expect 利益 > 200万円", false)]
    [InlineData("expect 利益 != 200万円", false)]
    [InlineData("expect 利益 != 100万円", true)]
    [InlineData("expect not (利益 < 0円)", true)]
    [InlineData("expect 利益 > 0円 and 判定 = \"黒字\"", true)]
    public void A_test_expects_any_condition(string expect, bool passes)
    {
        var wb = new Workbook(Model + "value 判定 = if(利益 >= 0円, \"黒字\", \"赤字\")\n\ntest t\n  given 売上 = 1000万円\n  given 原価率 = 60%\n  " + expect + "\n", TestDirs.New());
        var test = Assert.Single(Variants.Tests(wb));
        Assert.Null(test.Wrong);
        Assert.Equal(passes, test.Passed);
    }

    [Fact]
    public void Scenarios_and_tests_go_through_what_the_book_calculates_from_its_files()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "work.csv"), "task,days\ndesign,10\nbuild,25\ntest,8\n");
        string book = "value 単価 = 5万円\n\ntable work from \"work.csv\"\n  key task\n  col cost = days * 単価\n\nvalue 総額 = sum(work.cost)\n\nscenario 値上げ\n  given 単価 = 6万円\n\ntest 十万円 \"単価が 10 万円なら 430 万円\"\n  given 単価 = 10万円\n  expect 総額 = 430万円\nunit 円\n";
        var wb = new Workbook(book, dir);
        Assert.Equal("総額|2,150,000 円|2,580,000 円", string.Join("|", Variants.Compared(wb)!.Rows.Single(r => r[0] == "総額")));
        Assert.True(Variants.Tests(wb).Single().Passed);
    }

    const string Rows = """
        value 単価 = 5万円/人日

        table work from "work.csv"
          key task
          col days : 人日
          col cost = days * 単価

        table rates
          key grade
          col rate : 円
          - a, 50000
          - b, 70000

        value 総額 = sum(work.cost)
        value 最高 = max(rates.rate)
        unit 人日
        unit 円

        """;

    static string RowsDir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "work.csv"), "task,days,who\ndesign,10,a\nbuild,25,b\ntest,8,a\n");
        return dir;
    }

    [Fact]
    public void A_test_and_a_scenario_give_a_table_its_rows_so_that_the_formulas_of_its_columns_are_tested()
    {
        var dir = RowsDir();
        string more = "scenario 小さな仕事\n  given work show task, days\n    - design, 2\n    - build, 3\n\n"
            + "test 二十人日 \"20 人日で 100 万円\"\n  given work show days, task\n      - 5, design\n      - 10, build\n      - 5, test\n  expect 総額 = 100万円\n\n"
            + "test 本に書いた表にも\n  given rates show grade, rate\n      - x, 90000\n  expect 最高 = 90000円\nunit 円\n";
        var wb = new Workbook(Rows + more, dir);
        Assert.Empty(Variants.All(wb));
        // The table has the rows given and no others (in whatever order its columns were named; the one not named, empty).
        Assert.Equal([true, true], Variants.Tests(wb).Select(t => t.Passed));
        Assert.Equal("総額|2,150,000 円|250,000 円", string.Join("|", Variants.Compared(wb)!.Rows.Single(r => r[0] == "総額")));
        // The book as written, and the file on the disk, are as they were.
        Assert.Equal(3, wb.FindTable("work")!.RowCount);
        Assert.Equal("task,days,who\ndesign,10,a\nbuild,25,b\ntest,8,a\n", File.ReadAllText(Path.Combine(dir, "work.csv")));
        // Asked of the book as the scenario has it: its rows, and how a value came out there.
        var (inScenario, _) = Variants.BookOf(wb, "小さな仕事");
        Assert.Contains("work: 2 of 2 rows", inScenario!.Query("work"));
        Assert.Contains("=> 250,000 円", inScenario.Explain("総額"));
        var (inTest, _) = Variants.BookOf(wb, "二十人日");
        Assert.Contains("=> 1,000,000 円", inTest!.Explain("総額"));
        Assert.Contains("the book has no scenario or test 'x' (it has: 小さな仕事, 二十人日, 本に書いた表にも)", Variants.BookOf(wb, "x").Wrong);
    }

    [Fact]
    public void A_test_that_fails_says_how_what_it_expected_came_out()
    {
        var wb = new Workbook(Rows + "test 見込み \"150 万円のはず\"\n  given work show task, days\n      - design, 10\n      - build, 10\n  expect 総額 = 150万円\nunit 円\n", RowsDir());
        var report = TextReport.Render(wb, 5);
        Assert.Contains("expected 総額 = 150万円, but it is 1,000,000 円 = 1,500,000 円", report);
        // (With the test's rows: the sum of two rows, not of the file's three.)
        Assert.Contains("        総額 = sum(work.cost)", report);
        Assert.Contains("        => 1,000,000 円", report);
    }

    [Theory]
    [InlineData("  given nothing show a\n    - 1\n", "'nothing' is not a table of the book")]
    [InlineData("  given work show task, hours\n    - a, 1\n", "'work' has no column 'hours'")]
    [InlineData("  given work show task, cost\n    - a, 1\n", "'work' has no column 'cost'")]          // (a column that is calculated is not given)
    [InlineData("  given work show task, days\n    - a\n", "has 1 fields for 2 columns")]
    public void Rows_that_cannot_be_given_are_said(string given, string says) =>
        Assert.Contains(Variants.All(new Workbook(Rows + "pivot byTask from work\n  rows task\n  col all = sum(cost)\n\ntest t\n" + given + "  expect 総額 = 0円\n", RowsDir())), d => d.Code == "SR253" && d.Message.Contains(says));

    [Fact]
    public void Rows_are_given_to_the_table_another_is_made_from_and_a_row_stands_under_its_table()
    {
        var made = new Workbook(Rows + "pivot byTask from work\n  rows task\n  col all = sum(cost)\n\ntest t\n  given byTask show task\n      - a\n  expect 総額 = 0円\nunit 円\n", RowsDir());
        Assert.Contains(Variants.All(made), d => d.Code == "SR253" && d.Message.Contains("give the rows to the table it is made from"));
        Assert.Contains(new Workbook(Rows + "test t\n  - a, 1\n  expect 総額 = 0円\nunit 円\n", RowsDir()).Diagnostics, d => d.Code == "SR110" && d.Message.Contains("stands under the table it is of"));
    }
}
