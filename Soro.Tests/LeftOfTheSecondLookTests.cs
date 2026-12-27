using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// What the second look at the grammar of 2026-12-27 saw and left (DESIGN.md §11.507), done (§11.508): a weighted
/// average takes and says what a plain one does, a `note` is said once of a thing, what is wrong within a statement
/// written over several lines is said on the line it stands on, a statement is found from a line that opens a bracket
/// of its own, and a number in whatever unit is one the formula writes.
/// </summary>
public class LeftOfTheSecondLookTests
{
    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => d.ToString()));

    static string V(Workbook wb, string name) => wb.Values.First(v => v.Name == name).Value is var v && v is ErrorValue e ? e.Code + ": " + e.Message : wb.Format(v);

    const string Rows = "unit 円\ntable t\n  key k\n  col 単価 : 円\n  col 数量 : int\n  col 率 = if(k = \"a\", 10%, 30%)\n  col 所要 = if(k = \"a\", 10min, 30min)\n  col 名 = \"x\"\n  - a, 100, 1\n  - b, 200, 3\n";

    [Fact]
    public void A_weighted_average_is_of_the_kind_a_plain_one_is_and_says_what_it_says()
    {
        // (In the values' unit, a percentage of percentages, a length of time of lengths; weighed by numbers or by
        // lengths of time.)
        var wb = new Workbook(Rows
            + "check avg(t.単価 weight t.数量) = 175円\ncheck avg(t.率 weight t.数量) = 25%\ncheck avg(t.所要 weight t.数量) = 25min\ncheck avg(t.単価 weight t.所要) = 175円\n"
            + "value plain = avg(t.名)\nvalue weighed = avg(t.名 weight t.数量)\n", TestDirs.New());
        Assert.Equal(2, wb.Diagnostics.Count);
        // (What it does not take, in the plain average's words: they are told in one place.)
        Assert.Contains("avg needs numbers, but 't.名' is text", V(wb, "plain"));
        Assert.Equal(V(wb, "plain"), V(wb, "weighed"));
    }

    [Fact]
    public void A_note_is_said_once_of_a_thing()
    {
        // (The second took the place of the first without a word; under a subset, of the table's own.)
        var wb = new Workbook("table t\n  key k\n  note \"a\"\n  note \"b\"\n  col 単価 : int\n    note \"c\"\n    note \"d\"\n  subset 高い where 単価 > 1\n    note \"e\"\n    note \"f\"\n  - a, 100\n"
            + "value x = 1\nscenario s\n  note \"g\"\n  note \"h\"\n  given x = 2\ntest u\n  note \"i\"\n  note \"j\"\n  given x = 2\n  expect x = 2\n"
            + "chart c from t\n  kind bar\n  y 単価\n  note \"k\"\n  note \"l\"\n", TestDirs.New());
        string said = Said(wb);
        foreach (var (of, first, line) in new[] { ("a table", "a", 4), ("a column", "c", 7), ("a subset", "e", 10), ("a scenario", "g", 15), ("a test", "i", 19), ("a chart", "k", 26) })
            Assert.Contains($"line {line}: {of} has one `note`, and the one above this says \"{first}\"", said);
        Assert.Equal(6, wb.Diagnostics.Count);
        Assert.Equal("a", wb.Decl.Tables.First(t => t.Name == "t").Note);
        Assert.Equal("e", wb.Decl.Tables.First(t => t.Subset).Note);
    }

    [Fact]
    public void What_is_wrong_within_a_statement_over_several_lines_is_said_where_it_stands()
    {
        // (At the statement's first line, by where the letters are in the statement on one line: the editor's mark was
        // under other letters of that line or, past its end, under the whole of it.)
        const string Book = "table t\n  key k\n  col a : int\n  - x, 1\nvalue v = sum(\n    t.a,   // the first\n    t.a +* 2)\nvalue w = sum(t.a +* 2)\n";
        var wb = new Workbook(Book, TestDirs.New());
        var lines = Book.Split('\n');
        var over = wb.Diagnostics.Single(d => d.Line == 7);
        Assert.Equal("*", lines[6][over.From..over.To]);
        Assert.Contains("line 7 col 10: unexpected '*'", over.ToString());
        // (On one line: as ever.)
        var one = wb.Diagnostics.Single(d => d.Line == 8);
        Assert.Equal("*", lines[7][one.From..one.To]);
        // On the statement's first line, of a statement that goes on: there.
        const string First = "value v = sum(t.a +* 2,\n    3)\n";
        var first = new Workbook(First, TestDirs.New()).Diagnostics.First();
        Assert.Equal((1, "*"), (first.Line, First.Split('\n')[0][first.From..first.To]));
    }

    [Fact]
    public void A_statement_is_found_from_a_line_under_one_that_opens_a_bracket_of_its_own()
    {
        // (The first line above that is less far in was where the statement began: `score >= 80, sum(`, with what the
        // `col` before it says unknown.)
        var lines = "table t\n  key k\n  col score : int\n  col grade = if(\n      score >= 80, sum(\n          sco\n  col twice = score * 2\n".Split('\n');
        Assert.Equal("  col grade = if(score >= 80, sum(sco", BookParser.WholeBefore(lines, 5, 13));
        Assert.Equal("  col grade = if(score", BookParser.WholeBefore(lines, 4, 11));
        // (A line under one that goes on from nothing: its own.)
        Assert.Equal("  col twice = sc", BookParser.WholeBefore(lines, 6, 16));
        var closed = "table t\n  key k\n  col a = sum(\n      b)\n    note \"x".Split('\n');
        Assert.Equal("    note \"x", BookParser.WholeBefore(closed, 4, 11));
    }

    [Fact]
    public void A_condition_on_a_line_a_statement_goes_on_over_is_made_a_subset()
    {
        // (Looked for line by line, the `count(` of a line the statement goes on over was found, but the subset's line
        // was put after the first line of a `col` written over several, into the middle of it.)
        const string Book = "table jobs\n  key id\n  col status : text\n  col seconds = if(\n      id > 0, 3,\n      5)\n  - 1, failed\n  - 2, ok\n"
            + "value bad = if(\n    count(jobs where status = \"failed\") > 0,   // any\n    sum(jobs.seconds where status = \"failed\"), 0)\n";
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "b.soro");
        var wb = new Workbook(Book, dir);
        Assert.Equal("", Said(wb));
        var lines = Book.Split('\n');
        var made = Refactor.SubsetOf(wb, path, Book, 9, lines[9].IndexOf("status", StringComparison.Ordinal))!;
        Assert.Equal("failed", made.Name);
        foreach (var e in made.Edits.OrderByDescending(e => e.Line).ThenByDescending(e => e.Start))
            lines[e.Line] = lines[e.Line][..e.Start] + e.Text + lines[e.Line][e.End..];
        string after = string.Join("\n", lines);
        Assert.Equal(Book.Replace("      5)\n", "      5)\n  subset failed where status = \"failed\"\n").Replace("count(jobs where status = \"failed\")", "count(failed)").Replace("jobs.seconds where status = \"failed\"", "jobs.seconds where failed"), after);
        Assert.Equal("  subset failed where status = \"failed\"", after.Split('\n')[made.NameLine]);
        var then = new Workbook(after, dir);
        Assert.Equal("", Said(then));
        Assert.Equal(V(wb, "bad"), V(then, "bad"));
        // (In its comment, and where no condition is: none.)
        Assert.Null(Refactor.SubsetOf(wb, path, Book, 9, Book.Split('\n')[9].IndexOf("any", StringComparison.Ordinal)));
        Assert.Null(Refactor.SubsetOf(wb, path, Book, 4, 8));
    }

    [Fact]
    public void A_number_in_a_unit_of_so_much_time_held_against_a_length_of_time_is_told_in()
    {
        // (`5コマ > 3h` was told `ms * 1ms`, which makes of 5 コマ five milliseconds.)
        var wb = new Workbook("unit コマ = 90min\nunit 円\nvalue a = 5コマ > 3h\nvalue b = (5コマ in min) > 3h\nvalue c = 5コマ + 1h\nvalue d = 5円 > 3h\n", TestDirs.New());
        Assert.Contains("with `in` (`(5コマ in min)`)", V(wb, "a"));
        Assert.Equal("true", V(wb, "b"));
        Assert.Contains("with `in` (`(5コマ in min)`)", V(wb, "c"));
        Assert.Contains("`ms * 1ms`", V(wb, "d"));
        // A length of time under the type of such a unit: what turns it into so many of them.
        var typed = new Workbook("unit コマ = 90min\nunit 円\nvalue a = 12h - 9h : コマ\nvalue b = (12h - 9h) in コマ : コマ\nvalue c = 12h - 9h : 円\n", TestDirs.New());
        Assert.Contains("is declared コマ, but its formula gives a length of time. A type checks a unit and does not change it: write (12h - 9h) in コマ", V(typed, "a"));
        Assert.Equal("2 コマ", V(typed, "b"));
        Assert.EndsWith("but its formula gives a length of time", V(typed, "c"));
    }

    [Fact]
    public void A_number_the_formula_writes_in_a_unit_is_not_one_the_label_types()
    {
        // (Only the units of time were taken for one: "合計は 300 円" over `total = 300円` typed 300 of the data.)
        var wb = new Workbook(Rows + "value total = sum(t.単価)\ncheck \"合計は 300 円\" total = 300円\ncheck \"平均は 150 円\" total = 300円\n", TestDirs.New());
        var typed = wb.Diagnostics.Where(d => d.Code == "SR290").ToList();
        Assert.Single(typed);
        Assert.Contains("types `150`", typed[0].Message);
    }
}
