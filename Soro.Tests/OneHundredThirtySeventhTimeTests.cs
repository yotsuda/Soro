using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 137th reading found (Soro-Lab r137, DESIGN.md §11.523): `find(message, "Cubase Pro Features{_}|Exp: {}")`
/// was empty on all 19 rows, with nothing said. A column that runs to what is written after it ran to the first letter
/// of that, `|`, and the text has a `|` before `|Exp:`. And what a line says to its end was not to be had by a find:
/// `{}` is a word, `Tuesday` of `Exp: Tuesday Tue Dec 29 14:22:21 2026`.
/// </summary>
public class OneHundredThirtySeventhTimeTests
{
    const string Line = "Cubase Pro Features  Versioned  |10   |1ab5d7b3|Exp: Tuesday Tue Dec 29 14:22:21 2026";

    static string Asked(string formula)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-12-01 10:00:00 Consumed|Package: Cubase Pro 16\n  " + Line + "\n  after it\n", new UTF8Encoding(false));
        var wb = new Workbook("table t from \"a.log\"\n  format \"{time:datetime} {message}\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        return wb.Query($"t show x = {formula}");
    }

    [Fact]
    public void A_column_runs_to_the_text_written_after_it_not_to_its_first_letter()
    {
        // (The text between has a `|` of its own, and begins with blanks: read over, as far as `|Exp:`.)
        Assert.Contains("Tuesday", Asked("find(message, \"Cubase Pro Features{_}|Exp: {}\")"));
        Assert.DoesNotContain("Tue Dec", Asked("find(message, \"Cubase Pro Features{_}|Exp: {}\")"));
        // (What is taken too: up to the `|Exp:`, not to the first `|`.)
        Assert.Contains("Versioned  |10   |1ab5d7b3", Asked("find(message, \"Features {}|Exp:\")"));
    }

    [Fact]
    public void A_text_last_in_a_find_is_to_the_end_of_the_line()
    {
        var all = Asked("find(message, \"|Exp: {:text}\")");
        Assert.Contains("Tuesday Tue Dec 29 14:22:21 2026", all);
        // (Of its line, not of the lines under it.)
        Assert.DoesNotContain("after it", all);
        Assert.Contains("Tuesday Tue Dec 29 14:22:21 2026", Asked("find(message, \"Features{_}|Exp: {:text}\")"));
    }

    [Fact]
    public void So_does_a_column_of_a_format()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-12-01 10:00:00 a=b=>c\n2026-12-01 10:00:01 k=>v\n", new UTF8Encoding(false));
        var wb = new Workbook("table t from \"a.log\"\n  format \"{time:datetime} {key}=>{value}\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR259");
        var rows = wb.Query("t show key, value");
        Assert.Contains("a=b", rows);
        Assert.Contains("=> 2", wb.Query("count(t)"));
    }
}
