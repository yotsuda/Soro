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
        // (Never closed: one finding, where the reading of it stopped, the end of its last line, DESIGN.md §11.508;
        // what stands after is read as ever.)
        var open = new Workbook(Table + "  col grade = if(\n      score >= 80, \"A\",\n      \"B\"\n  col twice = score * 2\n", TestDirs.New());
        Assert.Single(open.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(9, open.Diagnostics.Single(d => d.Severity == Severity.Error).Line);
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

    // A book whose statements stand over several lines, with comments among them: the last `col` of its table, and the
    // last line of the book.
    const string Over = """
        table scores
          key who
          col pts : int
          col twice = pts * 2
          col grade = if(       // how good
              pts >= 80, "A",   // the highest
              pts >= 60, "B",
              "C")
          - a, 85
          - b, 65
          - c, 40

        value best = max(
          scores.pts)   // of all
        """;

    // A change made in a book's text: its edits, then the lines it takes out.
    static string Made(string text, string path, GridChange change)
    {
        Assert.True(change.Ok, change.Message);
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        foreach (var e in change.Edits.Where(e => e.File == path).OrderByDescending(e => e.Line).ThenByDescending(e => e.Start))
            lines[e.Line] = lines[e.Line][..e.Start] + e.Text + lines[e.Line][e.End..];
        foreach (var c in change.Cuts.Where(c => c.File == path).OrderByDescending(c => c.First)) lines.RemoveRange(c.First, c.Last - c.First + 1);
        return string.Join("\n", lines);
    }

    static (Workbook Book, string Text, string Path, TableData Scores) OpenOver(string? text = null)
    {
        var dir = TestDirs.New();
        text = (text ?? Over).Replace("\r\n", "\n");
        var wb = new Workbook(text, dir);
        return (wb, text, Path.Combine(dir, "book.soro"), wb.FindTable("scores")!);
    }

    [Fact]
    public void A_book_with_each_statement_on_one_line_is_the_same_book_line_by_line()
    {
        var (wb, text, _, _) = OpenOver();
        var flat = SeveralLines.Of(text)!;
        var lines = flat.Text.Split('\n');
        Assert.Equal(text.Split('\n').Length, lines.Length);
        Assert.Equal("  col grade = if(pts >= 80, \"A\", pts >= 60, \"B\", \"C\")", lines[4]);
        Assert.Equal(["      //", "      //", "      //"], lines[5..8]);
        Assert.Equal("value best = max(scores.pts)", lines[12]);
        var one = new Workbook(flat.Text, TestDirs.New());
        Assert.Equal("", Errors(one));
        Assert.Equal(TextReport.Render(wb, 5), TextReport.Render(one, 5));
        Assert.Equal(wb.Tree.Statements.Select(wb.LineOf), one.Tree.Statements.Select(one.LineOf));
        // (Nothing over several lines: no other text.)
        Assert.Null(SeveralLines.Of(flat.Text));
        Assert.Null(SeveralLines.Of(Table));
    }

    [Fact]
    public void A_change_of_a_statement_over_lines_is_made_where_its_letters_stand()
    {
        var (wb, text, path, scores) = OpenOver();
        // A column renamed: each name where it stands, on whichever line of the statement; the lines and their comments stay.
        string renamed = Made(text, path, GridEditor.Rename(wb, path, text, scores, "pts", "points"));
        Assert.Equal(text.Replace("pts", "points"), renamed);
        Assert.Equal("", Errors(new Workbook(renamed, TestDirs.New())));
        // A name of the book renamed, on the first line of its statement.
        Assert.Equal(text.Replace("best", "top"), Made(text, path, GridEditor.RenameName(wb, path, text, "best", "top")));
        // A column hidden: the word before its `col`.
        Assert.Equal(text.Replace("  col grade", "  hidden col grade"), Made(text, path, GridEditor.Hide(wb, path, text, scores, "grade")));
    }

    [Fact]
    public void Where_a_name_is_said_is_found_on_every_line_of_a_statement_and_from_every_line_of_it()
    {
        var (wb, text, path, scores) = OpenOver();
        var lines = text.Split('\n');
        // (What a renaming changes: the same places.)
        var renamed = GridEditor.Rename(wb, path, text, scores, "pts", "points").Edits.Select(e => (e.Line, e.Start, e.End)).Order().ToList();
        Assert.Equal(5, renamed.Count);
        // Asked on the line that says the column, on a line a statement goes on over, and on the last line of the book.
        foreach (int line in new[] { 2, 5, 6, 13 })
            Assert.Equal(renamed, Refactor.Said(wb, text, line, lines[line].IndexOf("pts", StringComparison.Ordinal) + 1).Order());
        // A name of the book, said on a line its statement goes on over.
        var (book, over, _, _) = OpenOver("table scores\n  key who\n  col pts : int\n  - a, 85\n\nvalue most = 90\nvalue left = max(\n  most - 5,   // nearly\n  most / 2)\n");
        Assert.Equal([(5, 6, 10), (7, 2, 6), (8, 2, 6)], Refactor.Said(book, over, 8, 3).Order());
        // The name at a place (F2): where it stands on its own line; none in a comment.
        Assert.Equal((8, 2, 6, "most"), Refactor.NameAt(book, over, 8, 3) is { } named ? (named.Line, named.Start, named.End, named.Word) : default);
        Assert.Equal((5, 6, 9, "pts"), Refactor.NameAt(wb, text, 5, 7) is { } column ? (column.Line, column.Start, column.End, column.Word) : default);
        Assert.Null(Refactor.NameAt(book, over, 7, 16));
        Assert.Empty(Refactor.Said(wb, text, 4, lines[4].Length - 1));
    }

    [Fact]
    public void A_line_put_after_a_statement_over_lines_is_put_after_its_last_and_one_taken_out_goes_whole()
    {
        var (wb, text, path, scores) = OpenOver();
        // A column added: under the table's last `col`, which ends three lines further down, behind nothing of it.
        string added = Made(text, path, GridEditor.AddColumn(wb, path, text, scores, "more = pts + 1"));
        Assert.Equal(text.Replace("      \"C\")\n", "      \"C\")\n  col more = pts + 1\n"), added);
        Assert.Equal("", Errors(new Workbook(added, TestDirs.New())));
        // A table added: after the last line of the book, behind the comment there.
        string table = Made(text, path, GridEditor.NewTable(wb, path, text, "others").Change);
        Assert.Equal(text + "\n\ntable others from \"others.csv\"", table);
        // A column deleted: its statement with all its lines.
        string deleted = Made(text, path, GridEditor.DeleteColumn(wb, path, text, scores, "grade"));
        Assert.Equal(text.Replace("  col grade = if(       // how good\n      pts >= 80, \"A\",   // the highest\n      pts >= 60, \"B\",\n      \"C\")\n", ""), deleted);
    }

    [Fact]
    public void An_edit_over_more_than_one_line_of_a_statement_writes_those_lines_anew()
    {
        var (_, text, path, _) = OpenOver();
        var flat = SeveralLines.Of(text)!;
        string line = flat.Text.Split('\n')[4];
        GridChange Edit(int start, int end, string with) => flat.Back(path, new GridChange(true, "", [new LineEdit(path, 4, start, end, with)]));
        // From a letter of its second line to one of its third: what is before on the one and after on the other stays,
        // the first line with its comment too; the comment between them goes with what is written over.
        var over = Edit(line.IndexOf("pts >= 80", StringComparison.Ordinal), line.IndexOf(", \"B\"", StringComparison.Ordinal), "x");
        Assert.Equal(text.Replace("      pts >= 80, \"A\",   // the highest\n      pts >= 60, \"B\",\n", "      x, \"B\",\n"), Made(text, path, over));
        // The whole of it: one line, and the comment of its last line after it.
        var whole = flat.Back(path, new GridChange(true, "", [new LineEdit(path, 12, 0, "value best = max(scores.pts)".Length, "value best = 1"), new LineEdit(path, 12, 0, 0, "unit 点\n")]));
        Assert.EndsWith("\nunit 点\nvalue best = 1   // of all", Made(text, path, whole));
        // A line of another file, and a line of no statement over several, are as they were.
        var beside = new GridChange(true, "", [new LineEdit(path, 1, 6, 9, "name"), new LineEdit(path + ".csv", 5, 0, 1, "x")]);
        Assert.Equal(beside.Edits, flat.Back(path, beside).Edits);
    }

    [Fact]
    public void Each_change_of_the_preview_is_the_change_of_the_book_with_each_statement_on_one_line()
    {
        var (wb, text, path, scores) = OpenOver();
        string one = SeveralLines.Of(text)!.Text;
        var plain = new Workbook(one, Path.GetDirectoryName(path)!);
        var changes = new (string What, Func<Workbook, string, TableData, GridChange> Of)[]
        {
            ("type", (b, t, s) => GridEditor.SetType(b, path, t, s, "pts", "number")),
            ("unit", (b, t, s) => GridEditor.SetType(b, path, t, s, "pts", "点")),
            ("move", (b, t, s) => GridEditor.Move(b, path, t, s, "grade", -1)),
            ("hide", (b, t, s) => GridEditor.Hide(b, path, t, s, "twice")),
            ("hide the last", (b, t, s) => GridEditor.Hide(b, path, t, s, "grade")),
            ("cell", (b, t, s) => GridEditor.Set(b, path, t, s, 0, "pts", "90")),
            ("row", (b, t, s) => GridEditor.Set(b, path, t, s, 3, "who", "d")),
            ("rows", (b, t, s) => GridEditor.DeleteRows(b, path, t, s, 1, 1)),
            ("rename", (b, t, s) => GridEditor.Rename(b, path, t, s, "twice", "double")),
            ("rename over lines", (b, t, s) => GridEditor.Rename(b, path, t, s, "pts", "points")),
            ("name", (b, t, s) => GridEditor.RenameName(b, path, t, "scores", "results")),
            ("column", (b, t, s) => GridEditor.AddColumn(b, path, t, s, "note")),
            ("formula", (b, t, s) => GridEditor.AddColumn(b, path, t, s, "more = pts + 1")),
            ("delete", (b, t, s) => GridEditor.DeleteColumn(b, path, t, s, "grade")),
            ("mark", (b, t, s) => GridEditor.Mark(b, path, t, s, s, 0)),
            ("table", (b, t, s) => GridEditor.NewTable(b, path, t, "others").Change),
        };
        foreach (var (what, of) in changes)
        {
            string made = Made(text, path, of(wb, text, scores));
            string onOne = Made(one, path, of(plain, one, plain.FindTable("scores")!));
            // (But for the lines that hold a comment alone, where the lines of a statement were: a line put after the
            // statement is under them in the one, under the statement's line in the other.)
            static string Read(string book) => string.Join("\n", book.Split('\n').Where(l => l.Trim() != "//"));
            Assert.True(Read(SeveralLines.Of(made)?.Text ?? made) == Read(onOne), $"{what}:\n{made}\n-- on one line:\n{onOne}");
            // (And read as that one is: what it finds wrong, a new row without its `pts`, on the same lines.)
            string dir = TestDirs.New();
            Assert.Equal(Errors(new Workbook(onOne, dir)), Errors(new Workbook(made, dir)));
            // (And what is not changed is as it is written: over its lines, with its comments.)
            if (what != "delete") Assert.Contains("(       // how", made);
        }
    }

    [Fact]
    public void A_part_of_a_statement_whose_bracket_is_not_closed_is_not_changed()
    {
        var (wb, text, path, scores) = OpenOver(Table + "  col grade = if(\n      score >= 80, \"A\",\n      \"B\"\n  col twice = score * 2\n");
        // (Left as it is written in the text that is changed; an edit of a line of it is refused.)
        var flat = SeveralLines.Of(text)!;
        Assert.Equal(text, flat.Text);
        var hidden = flat.Back(path, new GridChange(true, "", [new LineEdit(path, 6, 2, 2, "hidden ")]));
        Assert.False(hidden.Ok);
        Assert.False(flat.Back(path, new GridChange(true, "", []) { Cuts = [new LineCut(path, 6, 6)] }).Ok);
        Assert.True(flat.Back(path, new GridChange(true, "", []) { Cuts = [new LineCut(path, 6, 8)] }).Ok);
        Assert.Contains("Line 7 of the book is written over 3 lines (its bracket is not closed)", hidden.Message);
        // (What is beside it is changed as ever.)
        Assert.Contains("  hidden col twice = score * 2", Made(text, path, GridEditor.Hide(wb, path, text, scores, "twice")));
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
