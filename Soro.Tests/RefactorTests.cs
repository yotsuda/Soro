using System.Text;

namespace Soro.Tests;

/// <summary>Where a name is said, and a condition made a subset of its table (DESIGN.md §11.484).</summary>
public class RefactorTests
{
    const string Csv = "id,status,seconds\nJ1,done,12\nJ2,failed,52\nJ3,done,45\nJ4,failed,8\nJ5,done,130\n";

    const string Book = """
        table jobs from "jobs.csv"
          key id
          col seconds : int
          subset slow where seconds > 40

        value lost = count(jobs where status = "failed")
        value lostTime = sum(jobs.seconds where status =  "failed")
        value slowOnes = count(jobs where seconds > 40)
        value long = largest(jobs where seconds > 100, seconds).id

        page p
          Lost: {{ count(jobs where status = "failed") }} of {{ count(jobs) }}; the word where status = "failed" stays.
        """;

    static (Workbook Book, string Dir) Calc(string text = Book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "jobs.csv"), Csv, new UTF8Encoding(false));
        var wb = new Workbook(text, dir);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        return (wb, dir);
    }

    static string Made(string text, IEnumerable<LineEdit> edits)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        foreach (var e in edits.OrderByDescending(e => e.Start)) lines[e.Line] = lines[e.Line][..e.Start] + e.Text + lines[e.Line][e.End..];
        return string.Join("\n", lines);
    }

    static string ValuesOf(Workbook wb) => string.Join(", ", wb.Values.Select(v => $"{v.Name}={wb.Shown(v.Value, v.Name)}"));

    static (int Line, int Character) At(string text, string onLine, string word)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        int line = Array.FindIndex(lines, l => l.Contains(onLine));
        return (line, lines[line].IndexOf(word, lines[line].IndexOf(onLine, StringComparison.Ordinal), StringComparison.Ordinal) + 1);
    }

    [Fact]
    public void A_condition_written_in_several_places_is_made_a_subset_and_said_by_its_name_in_all_of_them()
    {
        var (wb, dir) = Calc();
        string text = Book.Replace("\r\n", "\n");
        var (line, character) = At(text, "value lost =", "status");
        var made = Refactor.SubsetOf(wb, "b.soro", text, line, character);
        Assert.NotNull(made);
        // (Named by the text the condition holds a column against, where that is a name and free.)
        Assert.Equal(("failed", false, "Make it a subset of 'jobs': subset failed where … (in 3 places)"), (made.Name, made.MadeUp, made.Title));
        string after = Made(text, made.Edits);
        Assert.Equal("""
            table jobs from "jobs.csv"
              key id
              col seconds : int
              subset slow where seconds > 40
              subset failed where status = "failed"

            value lost = count(failed)
            value lostTime = sum(jobs.seconds where failed)
            value slowOnes = count(jobs where seconds > 40)
            value long = largest(jobs where seconds > 100, seconds).id

            page p
              Lost: {{ count(failed) }} of {{ count(jobs) }}; the word where status = "failed" stays.
            """.Replace("\r\n", "\n"), after);
        // The book says the same as before, and what its page shows is the same.
        var now = new Workbook(after, dir);
        Assert.True(now.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", now.Diagnostics.Select(d => d.Message)));
        Assert.Equal(ValuesOf(wb), ValuesOf(now));
        Assert.Equal(wb.Embedded(wb.Decl.Pages[0].Texts[0].Text).Text, now.Embedded(now.Decl.Pages[0].Texts[0].Text).Text);
        // (Where the new name stands, for it to be renamed there: the line under the last subset.)
        Assert.Equal((4, "  subset ".Length), (made.NameLine, made.NameStart));
        // From the same condition in the page's quote: the same.
        var (inPage, ch) = At(text, "Lost: {{ count(jobs where", "status");
        Assert.Equal(after, Made(text, Refactor.SubsetOf(wb, "b.soro", text, inPage, ch)!.Edits));
    }

    [Fact]
    public void A_condition_a_subset_says_already_is_said_by_that_subset_and_one_with_no_name_to_take_gets_one_made_up()
    {
        var (wb, dir) = Calc();
        string text = Book.Replace("\r\n", "\n");
        var (line, character) = At(text, "value slowOnes", "seconds");
        var said = Refactor.SubsetOf(wb, "b.soro", text, line, character)!;
        Assert.Equal(("slow", false, "Say it by the subset 'slow' of 'jobs' (here)"), (said.Name, said.MadeUp, said.Title));
        Assert.Equal(text.Replace("count(jobs where seconds > 40)", "count(slow)"), Made(text, said.Edits));
        // No text to take a name from: `subset1`, to be renamed at once.
        var (longLine, at) = At(text, "value long", "seconds > 100");
        var made = Refactor.SubsetOf(wb, "b.soro", text, longLine, at)!;
        Assert.Equal(("subset1", true), (made.Name, made.MadeUp));
        string after = Made(text, made.Edits);
        Assert.Contains("  subset slow where seconds > 40\n  subset subset1 where seconds > 100\n", after);
        Assert.Contains("value long = largest(subset1, seconds).id", after);
        Assert.Equal(ValuesOf(wb), ValuesOf(new Workbook(after, dir)));
    }

    [Fact]
    public void Nothing_is_offered_where_the_place_is_in_no_condition_of_an_aggregate()
    {
        var (wb, _) = Calc();
        string text = Book.Replace("\r\n", "\n");
        // On the aggregate's name, on a subset's own line, in the words of a text, on a condition that is a subset already.
        foreach (var (onLine, word) in new[] { ("value lost =", "count"), ("subset slow", "seconds"), ("the word where status", "status"), ("{{ count(jobs) }}", "jobs") })
        {
            var (line, character) = At(text, onLine, word);
            Assert.Null(Refactor.SubsetOf(wb, "b.soro", text, line, character));
        }
    }

    [Fact]
    public void A_condition_written_out_that_a_subset_says_has_a_fix_that_says_it_by_the_subset()
    {
        // (SR283 on `col bad = count(where status = "failed")` of a pivot, beside `subset failed where status =
        // "failed"`: the user asked for its quick fix, 2026-12-26.)
        const string book = """
            table jobs from "jobs.csv"
              key id
              col seconds : int
              subset failed where status = "failed"

            value lost = count(jobs where status = "failed")

            pivot byStatus from jobs
              rows status
              col bad = count(where status = "failed")
              col time = sum(seconds)

            page p
              Lost: {{ count(jobs where status = "failed") }}.
            """;
        var (wb, dir) = Calc(book);
        var lines = book.Replace("\r\n", "\n").Split('\n');
        var found = Assert.Single(wb.Diagnostics, d => d.Code == "SR283");
        Assert.Equal(6, found.Line);
        Assert.Equal(["Say it by its name: where failed", "Say it by its name on all 3 lines: where failed"], found.Fixes.Select(f => f.Title));
        string Fixed(Fix fix)
        {
            var made = (string[])lines.Clone();
            foreach (var p in QuickFixes.Locate(lines, found.Line, fix)!.OrderByDescending(p => p.Start)) made[p.Line] = made[p.Line][..p.Start] + p.Text + made[p.Line][p.End..];
            return string.Join("\n", made);
        }
        // On its line alone; and on every line that writes it out: the value, the pivot's column, the page's quote.
        Assert.Equal(string.Join("\n", lines).Replace("value lost = count(jobs where status = \"failed\")", "value lost = count(jobs where failed)"), Fixed(found.Fixes[0]));
        string all = Fixed(found.Fixes[1]);
        Assert.Equal(string.Join("\n", lines).Replace("jobs where status = \"failed\"", "jobs where failed").Replace("count(where status = \"failed\")", "count(where failed)"), all);
        // The book fixed says the same, and nothing more of it.
        var now = new Workbook(all, dir);
        Assert.DoesNotContain(now.Diagnostics, d => d.Code == "SR283" || d.Severity == Severity.Error);
        Assert.Equal(ValuesOf(wb), ValuesOf(now));
        Assert.Equal(wb.Query("byStatus"), now.Query("byStatus"));
    }

    [Fact]
    public void Where_a_name_is_said_is_every_place_F2_would_change()
    {
        var (wb, _) = Calc();
        string text = Book.Replace("\r\n", "\n");
        var lines = text.Split('\n');
        string Said(string onLine, string word)
        {
            var (line, character) = At(text, onLine, word);
            return string.Join(" ", Refactor.Said(wb, text, line, character).Select(m => $"{m.Line + 1}:{lines[m.Line][m.Start..m.End]}"));
        }
        // A column: its line, and the formulas that read it (of the table's rows), from any of them.
        Assert.Equal("3:seconds 4:seconds 7:seconds 8:seconds 9:seconds 9:seconds", Said("col seconds", "seconds"));
        Assert.Equal(Said("col seconds", "seconds"), Said("value slowOnes", "seconds"));
        // A table, a value: the line that says it and the places that name it; not what stands in quotes.
        Assert.Equal("1:jobs 6:jobs 7:jobs 8:jobs 9:jobs 12:jobs 12:jobs", Said("table jobs", "jobs"));
        Assert.Equal("6:lost", Said("value lost", "lost"));
        // (A word of the language, a word of a text: none.)
        Assert.Equal("", Said("value lost", "value"));
        Assert.Equal("", Said("the word where", "word"));
    }
}
