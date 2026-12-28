using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 138th reading found (Soro-Lab r138, DESIGN.md §11.525): `subset late where time >= last(pkgs).earliest - 1min`
/// under a table, with `pivot pkgs` made from another subset of that table, was refused: "'pkgs' is read while the tables
/// are made, before it is made: it reads, in turn, what reads it here". Nothing reads what reads it there: the pivot is
/// made from the rows that hold a package, which the late rows are not asked for. Each table made from the one table
/// waited for the pivot, as a column of that table reads it, the pivot for one of them, and the first in the book was
/// made all the same, the one that reads the pivot.
/// </summary>
public class OneHundredThirtyEighthTimeTests
{
    const string Log = """
        2026-12-01 10:00:00 init
        2026-12-01 10:00:01 opened pkg_aaa here
        2026-12-02 10:00:00 init
        2026-12-02 10:00:01 opened pkg_bbb here
        2026-12-03 10:00:00 init
        2026-12-03 10:00:05 init
        2026-12-03 10:00:06 opened pkg_bbb here

        """;

    const string Pivot = """

        pivot pkgs from pkgRows
          rows pkg
          col earliest = min(time)
          sort earliest

        """;

    static Workbook Book(string under)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), Log.Replace("\r\n", "\n"), new UTF8Encoding(false));
        string book = "table log from \"a.log\"\n  format \"{time:datetime} {message}\"\n  col pkg = find(message, \"pkg_{}\")\n" + under + Pivot;
        return new Workbook(book.Replace("\r\n", "\n"), dir);
    }

    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} {d.Message}"));

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ")[^1].Trim();

    [Fact]
    public void A_subset_reads_a_pivot_of_another_subset_of_its_table()
    {
        // (As it was written: under another subset, before the one the pivot is made from.)
        var wb = Book("  subset inits where message has \"init\"\n    subset late where time >= last(pkgs).earliest - 1min\n  subset pkgRows where pkg is not empty\n");
        Assert.Equal("", Said(wb));
        Assert.Equal("3", Answer(wb, "count(late)"));
        Assert.Equal("2", Answer(wb, "count(pkgs)"));
    }

    [Fact]
    public void So_does_a_subset_of_the_table_itself_and_a_column()
    {
        var wb = Book("  subset late where time >= last(pkgs).earliest\n  col since = time - first(pkgs).earliest\n  subset pkgRows where pkg is not empty\n");
        Assert.Equal("", Said(wb));
        Assert.Equal("4", Answer(wb, "count(late)"));
        Assert.Contains("2d", Answer(wb, "last(log).since"));
    }

    [Fact]
    public void A_ring_there_is_says_so_still()
    {
        // (The rows the pivot is made from are those after its own first: it reads what reads it.)
        var wb = Book("  subset pkgRows where pkg is not empty and time >= last(pkgs).earliest\n");
        Assert.Contains("SR215", Said(wb));
        Assert.Contains("'pkgs' is read while the tables are made, before it is made", Said(wb));
    }

    // The page of that reading: "… のはこの N 回だけで ✓、ほかは 1 日おきの報告の間。" The ✓ is of the two; of the other 94
    // rows nothing was held, and 28 of them were not a day apart. Told (SR322) of what is said of the rest after a claim.
    [Theory]
    [InlineData("長いのはこの {{ count(inits) }} 回だけで {{ check count(inits) = 4 }}、ほかは 1 日おきの報告の間。", "ほかは")]
    [InlineData("Only these {{ count(inits) }} are long {{ check count(inits) = 4 }}, the rest are a day apart.", "the rest")]
    [InlineData("init は {{ count(inits) }} 行で、残りは pkg の行。", "残りは")]
    [InlineData("長いのはこの {{ count(inits) }} 回だけで {{ check count(inits) = 4 }}、ほかは pkg の行 {{ check all(log where not inits, pkg is not empty) }}。", null)]
    [InlineData("ほかは pkg の行で、init は {{ count(inits) }} 行 {{ check count(inits) = 4 }}。", null)]
    [InlineData("init は {{ count(inits) }} 行すべてが朝 {{ check all(inits, time.hour = 10) }}、すべて 10 時台。", null)]
    [InlineData("init は {{ count(inits) }} 行 {{ check count(inits) = 4 }}。ほかに言うことは無い。", null)]
    // (The rest counted, or one of it named: what is quoted after the word holds it.)
    [InlineData("init は {{ count(inits) }} 行で、ほかの行は {{ count(log) - count(inits) }} 行だけ。", null)]
    [InlineData("init は {{ count(inits) }} 行 {{ check count(inits) = 4 }}、最古の残りは {{ first(log).at }}。", null)]
    public void What_is_said_of_the_rest_after_a_claim_is_told(string sentence, string? word)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), Log.Replace("\r\n", "\n"), new UTF8Encoding(false));
        var wb = new Workbook($"page findings\n  {sentence}\n\ntable log from \"a.log\"\n  format \"{{time:datetime}} {{message}}\"\n  col pkg = find(message, \"pkg_{{}}\")\n  subset inits where message has \"init\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        if (word == null) { Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR322"); return; }
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR322");
        Assert.Equal(Severity.Info, told.Severity);
        Assert.Contains($"the sentence says `{word}`", told.Message);
    }

    [Fact]
    public void The_book_edited_is_the_book_opened_anew()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), Log.Replace("\r\n", "\n"), new UTF8Encoding(false));
        string head = "table log from \"a.log\"\n  format \"{time:datetime} {message}\"\n  col pkg = find(message, \"pkg_{}\")\n";
        string tail = "  subset pkgRows where pkg is not empty\n" + Pivot.Replace("\r\n", "\n");
        string without = head + "  subset inits where message has \"init\"\n" + tail;
        string with = head + "  subset inits where message has \"init\"\n    subset late where time >= last(pkgs).earliest - 1min\n" + tail;
        string ring = head + "  subset inits where message has \"init\" and time >= last(pkgs).earliest\n" + tail.Replace("pkg is not empty", "pkg is not empty and count(inits) > 0");
        string path = Path.Combine(dir, "book.soro");
        static string Seen(string path) { var wb = BookCache.Get(path).Book; lock (wb) return Equivalence.Seen(wb); }
        foreach (var text in new[] { without, with, ring, with, without, with })
        {
            File.WriteAllText(path, text);
            Assert.Equal(Equivalence.Seen(new Workbook(text, dir)), Seen(path));
        }
    }
}
