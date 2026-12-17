using System.Text;

namespace Soro.Tests;

/// <summary>
/// A name nothing is called by is said of the formula, whatever its rows hold (DESIGN.md §11.269): of a table of no
/// rows, where the other side of an `and` or an `or` decided on every row, in the branch of an `if` no row took. A
/// check held and a count was 0 for a name that was never read.
/// </summary>
public class NamesTests
{
    static Workbook Book(string text, params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, csv) in files) File.WriteAllText(Path.Combine(dir, name), csv, new UTF8Encoding(false));
        return new Workbook(text, dir);
    }

    const string Log = "時刻,level,本文\n2026-12-01 10:00:00,Info,start\n2026-12-01 10:00:05,Info,done\n";
    const string Tables = "table log from \"log.csv\"\n  col 時刻 : datetime\n\ntable errors from log\n  where level = \"Error\"\n\n";

    static string[] Errors(Workbook wb) => [.. wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => $"{d.Code} {d.Message}")];

    [Theory]
    // (A table of no rows.)
    [InlineData("count(errors where levle = \"Fatal\") = 0", "levle")]
    [InlineData("sum(errors.nosuch) = 0", "nosuch")]
    [InlineData("all(errors, 本文 has \"x\" and nosuch = 1)", "nosuch")]
    // (The other side decides on every row, written first or last.)
    [InlineData("count(log where level = \"Error\" and levle = \"Fatal\") = 0", "levle")]
    [InlineData("count(log where levle = \"Fatal\" and level = \"Error\") = 0", "levle")]
    [InlineData("count(log where level = \"Info\" or levle = \"Fatal\") = 2", "levle")]
    // (A branch no row takes; what an empty cell is taken for where none is empty.)
    [InlineData("count(log where if(level = \"Info\", true, nosuch = 1)) = 2", "nosuch")]
    [InlineData("count(log where (level ?? nosuch) = \"Info\") = 2", "nosuch")]
    // (What an aggregate inside reads, and what is read where the formula stands.)
    [InlineData("count(log where level = \"Error\" and count(errors where levle = this.level) > 0) = 0", "levle")]
    [InlineData("count(errors after nosuch) = 0", "nosuch")]
    [InlineData("count(errors where level = \"x\" by nosuch) = 0", "nosuch")]
    [InlineData("first(errors where levle = \"x\") is empty", "levle")]
    [InlineData("largest(errors where level = \"x\", nosuch) is empty", "nosuch")]
    // (A function there is none of, where no row comes to it.)
    [InlineData("count(log where if(level = \"Info\", true, nosuchfn(本文) = 1)) = 2", "nosuchfn")]
    [InlineData("count(errors where lenn(本文) > 3) = 0", "lenn")]
    public void A_check_that_reads_an_unknown_name_does_not_hold(string check, string name)
    {
        var wb = Book(Tables + $"check {check}\n", ("log.csv", Log));
        var result = Assert.Single(wb.Checks);
        Assert.False(result.Passed);
        Assert.Contains(Errors(wb), e => e[..5] is "SR201" or "SR213" or "SR216" && e.Contains($"'{name}'"));
    }

    [Theory]
    [InlineData("count(errors where level = \"Fatal\") = 0")]
    [InlineData("count(log where level = \"Error\" and 本文 has \"x\") = 0")]
    [InlineData("count(log where if(level = \"Info\", true, 本文 = \"x\")) = 2")]
    [InlineData("count(log after 境) = 2")]
    [InlineData("count(log where level = \"Info\" and count(errors where level = this.level) = 0) = 2")]
    public void A_check_that_reads_names_there_are_holds_as_ever(string check)
    {
        var wb = Book(Tables + "value 境 = 2026-12-01 09:00:00\n" + $"check {check}\n", ("log.csv", Log));
        Assert.Empty(Errors(wb));
        Assert.True(Assert.Single(wb.Checks).Passed);
    }

    [Fact]
    public void A_column_of_a_table_of_no_rows_says_the_name_it_reads_that_nothing_is_called_by()
    {
        var wb = Book(Tables.TrimEnd() + "\n  col 長い = lenght > 3\n  col 短い = len(本文) < 3\n", ("log.csv", Log));
        var said = Assert.Single(Errors(wb));
        Assert.StartsWith("SR201 unknown name 'lenght'", said);
        Assert.Equal(0, wb.FindTable("errors")!.RowCount);
    }

    [Fact]
    public void A_column_says_it_on_every_row_whichever_side_decides_there()
    {
        var wb = Book("table log from \"log.csv\"\n  col 重い = level = \"Info\" or levle = \"Error\"\n  col 枝 = if(level = \"Info\", 1, nosuch)\n", ("log.csv", Log));
        var log = wb.FindTable("log")!;
        foreach (var column in new[] { "重い", "枝" })
            for (int r = 0; r < log.RowCount; r++)
                Assert.Equal("#SR201", wb.Format(wb.GetCell(log, r, log.Find(column)!)).Trim());
        // (One finding for each column, of all its rows.)
        Assert.Equal(2, Errors(wb).Length);
        Assert.All(Errors(wb), e => Assert.Contains("[2 rows", e));
    }

    [Fact]
    public void A_value_a_question_and_a_fit_say_it_too()
    {
        var wb = Book(Tables + "value n = count(errors where levle = \"x\")\n\nfit 線 from errors\n  y len(本文)\n  x nosuch\n", ("log.csv", Log));
        Assert.Contains(Errors(wb), e => e.Contains("value 'n'") && e.Contains("'levle'"));
        Assert.Contains(Errors(wb), e => e.Contains("`x nosuch`"));
        Assert.IsType<ErrorValue>(wb.Evaluate("count(errors where levle = \"x\")"));
        Assert.IsType<NumberValue>(wb.Evaluate("count(errors where level = \"x\")"));
        Assert.Contains("unknown name 'levle'", wb.Query("errors where levle = \"x\""));
    }

    // ---- what §11.269 left to the rows (DESIGN.md §11.271) ----

    const string Lengths = "id,班,長さ,メモ\n1,A,3,ok\n2,A,70,ok\n3,B,5,ok\n";

    [Theory]
    // (No row is so, and it was a warning that said so. Then: the other side of an `or` decides, and rows were left out.)
    [InlineData("nosuch = 70")]
    [InlineData("長さ2 = 70 or 班 = \"A\"")]
    [InlineData("if(班 != \"Z\", false, nosuch = 1)")]
    public void An_exclude_that_reads_an_unknown_name_leaves_nothing_out_and_says_the_name(string condition)
    {
        var wb = Book($"table 記録 from \"記録.csv\"\n  exclude 長さ where {condition} \"数え間違い\"\n\nvalue 計 = sum(記録.長さ)\n", ("記録.csv", Lengths));
        var said = Assert.Single(Errors(wb));
        Assert.StartsWith("SR201 exclude: unknown name '", said);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR273");
        Assert.Equal("78", wb.Format(wb.Evaluate("計")).Trim());
    }

    [Fact]
    public void An_exclude_says_the_rows_its_condition_cannot_be_told_for()
    {
        // (`メモ > 3` fails on every row; `長さ > 4 and メモ > 3` on the rows over 4, and the one of 3 is not so.)
        var all = Book("table 記録 from \"記録.csv\"\n  exclude 長さ where メモ > 3 \"x\"\n", ("記録.csv", Lengths));
        var said = Assert.Single(all.Diagnostics, d => d.Code == "SR273");
        Assert.Equal(Severity.Error, said.Severity);
        Assert.Contains("cannot be told for 3 of the 3 rows of '記録'", said.Message);
        Assert.Contains("Nothing is left out there", said.Message);

        var some = Book("table 記録 from \"記録.csv\"\n  exclude 長さ where 班 = \"B\" or メモ > 3 \"x\"\n\nvalue 計 = sum(記録.長さ)\n", ("記録.csv", Lengths));
        Assert.Contains(some.Diagnostics, d => d.Code == "SR273" && d.Severity == Severity.Error && d.Message.Contains("cannot be told for 2 of the 3 rows"));
        Assert.Contains(some.Diagnostics, d => d.Code == "SR273" && d.Severity == Severity.Info && d.Message.StartsWith("1 cell is left out"));
        Assert.Equal("73", some.Format(some.Evaluate("計")).Trim());

        // (An empty cell leaves it unsaid: the row is not so, as for a `where`, and nothing is said of it.)
        var empty = Book("table 記録 from \"記録.csv\"\n  exclude 長さ where 重さ > 4 \"x\"\n", ("記録.csv", "id,長さ,重さ\n1,3,\n2,70,5\n"));
        Assert.Empty(Errors(empty));
        Assert.Contains(empty.Diagnostics, d => d.Code == "SR273" && d.Severity == Severity.Info);
    }

    [Theory]
    [InlineData("table fatal from errors\n  where levle = \"Fatal\"\n", "fatal")]
    [InlineData("pivot 種別 from errors\n  where levle = \"Fatal\"\n  rows level\n  col 件数 = count()\n", "種別")]
    [InlineData("mark 致命 = errors where levle = \"Fatal\"\n", "致命")]
    public void A_where_over_a_source_of_no_rows_says_the_name_it_reads_that_nothing_is_called_by(string made, string name)
    {
        var wb = Book(Tables + made, ("log.csv", Log));
        var said = Assert.Single(Errors(wb));
        Assert.StartsWith("SR233 `where levle = \"Fatal\"` cannot be told for any row of 'errors' (it has none now): unknown name 'levle'", said);
        Assert.Equal(name, Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error).Table);
        // (And nothing of a condition whose names there are.)
        Assert.Empty(Errors(Book(Tables + made.Replace("levle", "level"), ("log.csv", Log))));
    }

    [Fact]
    public void The_rows_of_a_mark_say_what_is_wrong_with_their_condition_once()
    {
        // (It was said of the table the mark is, and again as a mark under its source, with how to write a mark of
        // one row: `mark levle = log["FILE:LINE"]`.)
        var wb = Book("table log from \"log.csv\"\n\nmark 致命 = log where levle = \"Fatal\"\n", ("log.csv", Log));
        var said = Assert.Single(Errors(wb));
        Assert.StartsWith("SR233 `where levle = \"Fatal\"` cannot be told for 2 of the 2 rows of 'log'", said);
    }

    [Fact]
    public void What_a_column_is_in_a_source_of_no_rows_says_the_name_it_reads()
    {
        var wb = Book("table log from \"log.csv\"\n\ntable other from \"other.csv\"\n\ntable 全体 from log, other\n  col 種 = empty\n    of log = level\n    of other = levle\n",
            ("log.csv", Log), ("other.csv", "時刻,level,本文\n"));
        var said = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.StartsWith("of other = levle: unknown name 'levle'", said.Message);
        Assert.Equal(("全体", "種"), (said.Table, said.Column));
        Assert.Equal(2, wb.FindTable("全体")!.RowCount);
    }

    [Theory]
    // (A table where a value is read, a column of a table no row of which is read there: in a branch no row takes,
    // and over a table of no rows.)
    [InlineData("count(log where if(level = \"Info\", true, log = 1)) = 2", "SR206")]
    [InlineData("count(errors where log = 1) = 0", "SR206")]
    [InlineData("count(log where level = \"Error\" and 本文 = errors.本文) = 0", "SR207")]
    [InlineData("count(errors where 本文 = log.本文) = 0", "SR207")]
    public void A_table_or_a_whole_column_where_a_value_is_read_is_said_of_the_formula(string check, string code)
    {
        var wb = Book(Tables + $"check {check}\n", ("log.csv", Log));
        Assert.False(Assert.Single(wb.Checks).Passed);
        Assert.StartsWith(code, Assert.Single(Errors(wb)));
    }

    [Fact]
    public void A_column_of_the_rows_a_pivots_row_stands_for_is_said_in_a_branch_no_row_takes_and_of_a_pivot_of_no_rows()
    {
        string pivot = "pivot 種別 from {0}\n  rows level\n  col 件数 = count()\n  col 文 = if(件数 > 0, 1, 本文)\n";
        foreach (var source in new[] { "log", "errors" })
        {
            var wb = Book(Tables + string.Format(pivot, source), ("log.csv", Log));
            Assert.StartsWith($"SR208 '本文' is a column of '{source}', and each row of '種別' stands for several of its rows", Assert.Single(Errors(wb)));
        }
        // (Read by an aggregate, it is the rows': nothing is said.)
        Assert.Empty(Errors(Book(Tables + "pivot 種別 from log\n  rows level\n  col 文 = if(count() > 0, first(本文), max(log.本文))\n", ("log.csv", Log))));
    }

    [Fact]
    public void A_name_that_comes_to_be_there_and_goes_again_is_followed()
    {
        // (What was looked up is noted, found or not: the check is made again when the column comes and when it goes,
        // with no row read for either.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), Log, new UTF8Encoding(false));
        string without = Tables + "check count(errors where 重さ = 1) = 0\n";
        string with = without.Replace("table log from \"log.csv\"\n", "table log from \"log.csv\"\n  col 重さ = 1\n");
        var first = new Workbook(without, dir);
        Assert.False(Assert.Single(first.Checks).Passed);
        var second = new Workbook(with, dir, previous: first);
        Assert.Empty(Errors(second));
        Assert.True(Assert.Single(second.Checks).Passed);
        var third = new Workbook(without, dir, previous: second);
        Assert.False(Assert.Single(third.Checks).Passed);
        Assert.Equal(Errors(first), Errors(third));
    }
}
