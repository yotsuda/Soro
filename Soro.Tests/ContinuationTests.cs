using Soro;
using Soro.Syntax;
using Xunit;

namespace Soro.Tests;

/// <summary>
/// A line that ends with a bracket open goes on over the lines under it that are indented further, as far as the one
/// that closes it: one statement. DESIGN.md §11.493.
/// </summary>
public class ContinuationTests
{
    static string Errors(Workbook wb) => string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => $"{d.Line}: {d.Message}"));

    static string Cell(Workbook wb, string table, int row, string column)
    {
        var t = wb.FindTable(table)!;
        return wb.Format(wb.GetCell(t, row, t.Find(column)!)).Trim();
    }

    const string Table = "table scores\n  key who\n  col score : int\n  - a, 85\n  - b, 65\n  - c, 40\n";

    [Fact]
    public void A_formula_written_over_lines_is_the_formula_written_on_one()
    {
        string over = Table + """
              col grade = if(
                  score >= 80, "A",    // the best
                  // a line of words alone, among them
                  score >= 60, "B",
                  "C")
              col twice = score * 2

            value best = max(
              scores.score)
            check count(scores where grade in (
                "A", "B")) = 2
            pivot byGrade from scores
              rows grade
              col n = count(
                where score > 0)
            """;
        string one = Table + "  col grade = if(score >= 80, \"A\", score >= 60, \"B\", \"C\")\n  col twice = score * 2\n\nvalue best = max(scores.score)\ncheck count(scores where grade in (\"A\", \"B\")) = 2\npivot byGrade from scores\n  rows grade\n  col n = count(where score > 0)\n";
        var (wb, plain) = (new Workbook(over.Replace("\r\n", "\n"), TestDirs.New()), new Workbook(one, TestDirs.New()));
        Assert.Equal("", Errors(wb));
        Assert.Equal(["A", "B", "C"], Enumerable.Range(0, 3).Select(r => Cell(wb, "scores", r, "grade")));
        Assert.Equal(TextReport.Render(plain, 5).Replace("\r\n", "\n").Split('\n').Where(l => !l.StartsWith("book", StringComparison.Ordinal)), TextReport.Render(wb, 5).Replace("\r\n", "\n").Split('\n').Where(l => !l.StartsWith("book", StringComparison.Ordinal)));
        // (As it is read: one line, a blank between its lines, no comment.)
        Assert.Equal("if(score >= 80, \"A\", score >= 60, \"B\", \"C\")", wb.FindTable("scores")!.Find("grade")!.Decl!.Formula!.Text.Trim());
        // (Where each stands: its first line; and so many lines more.)
        var grade = wb.FindTable("scores")!.Find("grade")!.Decl!.At;
        Assert.Equal((7, 4), (wb.LineOf(grade), wb.Tree.MoreLines(grade)));
        Assert.Equal((12, 0), (wb.LineOf(wb.FindTable("scores")!.Find("twice")!.Decl!.At), wb.Tree.MoreLines(wb.FindTable("scores")!.Find("twice")!.Decl!.At)));
    }

    [Fact]
    public void What_is_not_closed_or_not_further_in_is_no_line_gone_on_with()
    {
        // (Not further in: the next line is its own, and the bracket is said to be open.)
        var flat = new Workbook(Table + "  col grade = if(\n  score >= 80, \"A\", \"B\")\n", TestDirs.New());
        Assert.Contains(flat.Diagnostics, d => d.Severity == Severity.Error && d.Line == 7);
        // (A blank line ends it.)
        var blank = new Workbook(Table + "  col grade = if(\n\n      score >= 80, \"A\", \"B\")\n", TestDirs.New());
        Assert.Contains(blank.Diagnostics, d => d.Severity == Severity.Error && d.Line == 7);
        // (No bracket open: an operator at the end of a line does not go on.)
        var plus = new Workbook(Table + "  col more = score +\n      1\n", TestDirs.New());
        Assert.Contains(plus.Diagnostics, d => d.Severity == Severity.Error && d.Line == 7);
        // (Never closed: one finding, at its first line; what stands after is read as ever.)
        var open = new Workbook(Table + "  col grade = if(\n      score >= 80, \"A\",\n      \"B\"\n  col twice = score * 2\n", TestDirs.New());
        Assert.Single(open.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(7, open.Diagnostics.Single(d => d.Severity == Severity.Error).Line);
        Assert.NotNull(open.FindTable("scores")!.Find("twice"));
        // (A bracket in a text is no bracket; a text under `about` is none of the book.)
        var quoted = new Workbook(Table + "  col said = \"(\"\n  col twice = score * 2\n  about\n    (a text, with a bracket open\n\n    and more\n", TestDirs.New());
        Assert.Equal("", Errors(quoted));
        Assert.Equal("(", Cell(quoted, "scores", 0, "said"));
    }

    [Fact]
    public void A_book_made_from_the_one_before_is_the_book_read_anew()
    {
        var dir = TestDirs.New();
        string Book(string last) => Table + "  col grade = if(\n      score >= 80, \"A\",\n      " + last + ")\n  col twice = score * 2\n";
        var before = new Workbook(Book("\"B\""), dir);
        var next = new Workbook(Book("score >= 60, \"B\", \"C\""), dir, previous: before);
        var anew = new Workbook(Book("score >= 60, \"B\", \"C\""), dir);
        Assert.Equal(TextReport.Render(anew, 5), TextReport.Render(next, 5));
        Assert.Equal(["A", "B", "C"], Enumerable.Range(0, 3).Select(r => Cell(next, "scores", r, "grade")));
        // (The lines of the statement moved apart, its words the same: the same statement, where it stands now.)
        var moved = new Workbook(Table + "  col twice = score * 2\n  col grade = if(score >= 80, \"A\",\n      score >= 60, \"B\", \"C\")\n", dir, previous: next);
        Assert.Equal("", Errors(moved));
        var at = moved.FindTable("scores")!.Find("grade")!.Decl!.At;
        Assert.Equal((8, 1), (moved.LineOf(at), moved.Tree.MoreLines(at)));
    }

    [Fact]
    public void A_scenario_gives_a_value_written_over_lines_another_number_and_keeps_its_type()
    {
        string book = "unit 円\nvalue price = (\n    100円\n    + 20円) : 円\nvalue total = price * 2\n\nscenario dear\n  given price = 500円\n";
        var wb = new Workbook(book, TestDirs.New());
        Assert.Equal("", string.Join("\n", Variants.All(wb).Where(d => d.Severity == Severity.Error).Select(d => d.Message)));
        Assert.Equal("total|240 円|1,000 円", string.Join("|", Variants.Compared(wb)!.Rows.Single(r => r[0] == "total")));
        // (The book as the scenario has it: the value on one line, its type with it, the lines after where they stood.)
        var inScenario = Variants.BookOf(wb, "dear").Book!;
        Assert.Equal("value price = 500円 : 円", inScenario.Text.Replace("\r\n", "\n").Split('\n')[1]);
        Assert.Equal(5, inScenario.LineOf(inScenario.Decl.Values.Single(v => v.Name == "total").At));
    }

    [Fact]
    public void An_edit_of_a_part_of_a_statement_over_lines_is_refused_and_one_beside_it_is_made()
    {
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "book.soro");
        var wb = new Workbook(Table + "  col grade = if(\n      score >= 80, \"A\",\n      \"B\")\n  col twice = score * 2\n", dir);
        GridChange Edit(int line, int start, int end, string text) => new(true, "", [new LineEdit(path, line, start, end, text)]);
        // (Lines from 0: the statement is lines 6 to 8.)
        Assert.Contains("Line 7 of the book is written over 3 lines (its bracket is closed on line 9)", GridEditor.OverSeveralLines(wb, path, Edit(6, 18, 18, " : text")));
        Assert.NotNull(GridEditor.OverSeveralLines(wb, path, Edit(7, 0, 0, "  places twice 2\n")));
        Assert.NotNull(GridEditor.OverSeveralLines(wb, path, new GridChange(true, "", []) { Cuts = [new LineCut(path, 6, 6)] }));
        // (A line put before it, a line after its last, the statement taken out whole, a line of another file: made.)
        Assert.Null(GridEditor.OverSeveralLines(wb, path, Edit(6, 0, 0, "  col before = 1\n")));
        Assert.Null(GridEditor.OverSeveralLines(wb, path, Edit(9, 0, 0, "  col after = 1\n")));
        Assert.Null(GridEditor.OverSeveralLines(wb, path, new GridChange(true, "", []) { Cuts = [new LineCut(path, 6, 8)] }));
        Assert.Null(GridEditor.OverSeveralLines(wb, path, new GridChange(true, "", [new LineEdit(Path.Combine(dir, "scores.csv"), 7, 0, 1, "x")])));
    }

    [Fact]
    public void What_is_asked_at_a_place_is_asked_of_the_statement_so_far()
    {
        var lines = (Table + "  col grade = if(\n      score >= 80, \"A\",   // best\n      sco\n  col twice = score * 2\n").Split('\n');
        Assert.Equal("  col grade = if(score >= 80, \"A\", sco", BookParser.WholeBefore(lines, 8, 9));
        // (A line of its own: as far as the place.)
        Assert.Equal("  col twice = sc", BookParser.WholeBefore(lines, 9, 16));
        Assert.Equal("  col gra", BookParser.WholeBefore(lines, 6, 9));
        Assert.Equal("  - a,", BookParser.WholeBefore(lines, 3, 6));
    }
}
