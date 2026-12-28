using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 142nd trial (DESIGN.md §11.529): a text looked for with `has` that ends in a number finds that number on its own,
/// and `has "exit code -1073"`, meant for the codes that begin so, found no row with nothing said. Where such a text
/// finds no row of its table and rows write it within a longer number or name, that is told (SR331), in a book and
/// before an answer: how many rows, the first of them, what it writes, and how to say what was meant.
/// </summary>
public class OneHundredFortySecondTimeTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    const string Read = """
        table logs from "*.log"
          format "[{time:datetime}] {message}"
          subset ended where message has "exit code"

        """;

    static string Games()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        string[] codes = ["0", "-1073741819", "1", "1073807364", "-1073741819", "0", "-1073740771", "0"];
        for (int i = 0; i < codes.Length; i++)
        {
            sb.Append($"[2026-12-01 10:{i:00}:00] Game process added : AppID 39019{i} \"game.exe\", PID {1000 + i}\n");
            sb.Append($"[2026-12-01 10:{i:00}:30] Game process removed: PID {1000 + i} exit code {codes[i]}, took 1429ms\n");
        }
        File.WriteAllText(Path.Combine(dir, "gameprocess.log"), sb.ToString());
        return dir;
    }

    [Fact]
    public void A_number_looked_for_that_finds_no_row_and_goes_on_in_the_rows_is_told_in_a_book()
    {
        var wb = new Workbook(Lf(Read) + "  subset crashed where message has \"exit code -1073\"\n", Games());
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR331");
        Assert.Equal(Severity.Warning, told.Severity);
        Assert.Contains("`message has \"exit code -1073\"` finds no row of 'logs': a number looked for is found as a number of its own, and "
            + "the 3 rows that write this text write it within a longer number or name (the first at gameprocess.log:4: `exit code -1073741819`). "
            + "The digits wherever they stand: `match(message, \"exit code -1073\") is not empty`; "
            + "the number read whole, to hold against another: `find(message, \"exit code {:int}\")`", told.Message);
        // Both of what it says to write, as written.
        Assert.Contains("=> 3", wb.Query("count(logs where match(message, \"exit code -1073\") is not empty)"));
        Assert.Contains("=> 3", wb.Query("count(logs where find(message, \"exit code {:int}\") < 0)"));
        // Said once, of the subset and of a page that counts the same; and again by the version after.
        string page = "page found\n  Crashes: {{ count(logs where message has \"exit code -1073\") }}.\n\n";
        var both = new Workbook(page + Lf(Read) + "  subset crashed where message has \"exit code -1073\"\n", Games());
        Assert.Single(both.Diagnostics, d => d.Code == "SR331");
        var after = both.With(page + Lf(Read) + "  subset crashed where message has \"exit code -1073\"\n  subset clean where message has \"exit code 0\"\n", new Dictionary<string, string>());
        Assert.Single(after.Diagnostics, d => d.Code == "SR331");
    }

    [Fact]
    public void It_is_told_before_an_answer_too_whatever_stands_beside_it()
    {
        var wb = new Workbook(Lf(Read), Games());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR331");
        string none = wb.Query("count(logs where message has \"exit code -1073\")");
        Assert.Contains("=> 0", none);
        Assert.Contains("(`message has \"exit code -1073\"` finds no row of 'logs'", none);
        Assert.Contains("finds no row of 'logs'", wb.Query("logs where message has \"exit code -1073\""));
        Assert.Contains("finds no row of 'logs'", wb.Query("count(logs where message not has \"exit code -1073\")"));
        Assert.Contains("`message has \"exit code -1073\"` finds no row", wb.Query("count(logs where message has any (\"crash\", \"exit code -1073\"))"));
        // A number that begins what is looked for, within a longer one: no column to read it into.
        string unit = wb.Query("count(logs where message has \"429ms\")");
        Assert.Contains("the 8 rows that write this text write it within a longer number or name (the first at gameprocess.log:2: `1429ms`). The digits wherever they stand: `match(message, \"429ms\") is not empty`", unit);
        Assert.DoesNotContain("find(", unit);
        // One row: said of it.
        Assert.Contains("the one row that writes this text writes it within a longer number or name (at gameprocess.log:14: `exit code -1073740771`)", wb.Query("count(logs where message has \"exit code -107374077\")"));
    }

    [Fact]
    public void Nothing_is_told_where_the_number_is_found_or_no_row_writes_it()
    {
        var wb = new Workbook(Lf(Read) + "  subset one where message has \"exit code 1\"\n  subset other where message has \"exit code 77\"\n", Games());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR331");
        // Found on its own (the longer ones are other numbers), written nowhere, no number at an end, the number whole.
        foreach (var asked in new[] { "count(logs where message has \"exit code 1\")", "count(logs where message has \"exit code 77\")", "count(logs where message has \"exit code\")",
            "count(logs where message has \"exit code -1073741819\")", "count(logs where message has \"PID 1003\")" })
            Assert.DoesNotContain("finds no row", wb.Query(asked));
        Assert.Contains("=> 1", wb.Query("count(logs where message has \"exit code 1\")"));
    }
}
