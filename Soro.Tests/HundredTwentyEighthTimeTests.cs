using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 128th trial (DESIGN.md §11.433): a claim is asked as a page says it, `check NAME` and `check EXPRESSION`; `top`
/// after `around` and `marked` is told the same by the check before the book is read as by the question, with what is
/// written in its place; the overview says of how many rows the id it lends is sure, and the one named next of the
/// rest; `next(COLUMN after this …)` is told `first(COLUMN after this …)`.
/// </summary>
public class HundredTwentyEighthTimeTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    const string Read = """
        table logs from "*.log"
          format "{time:datetime} {writer}: {message}"
          find message "WebClient({id:hex})"
          col file = file()
          subset failed where writer = "Chk"
          subset done where message has "done"

        """;

    // Thirty downloads, each of three rows that name it, and an error of each that names none: between the rows of its
    // download, but of every tenth, where the error is written before the row that begins it (after the end of the one before).
    static string Downloads(int everyNth = 10)
    {
        var dir = TestDirs.New();
        var log = new StringBuilder();
        var at = new DateTime(2026, 1, 1, 10, 0, 0);
        for (int i = 0; i < 30; i++)
        {
            string id = $"{0x1E5F6B00 + i * 16:X16}";
            string Row(string writer, string message) => $"{at = at.AddSeconds(1):yyyy-MM-dd HH:mm:ss} {writer}: {message}\n";
            bool first = everyNth > 0 && i % everyNth == 0;
            if (first) log.Append(Row("Chk", "!ERROR! (0x80004005) failed"));
            log.Append(Row("WebClient", $"WebClient({id}): start"));
            if (!first) log.Append(Row("Chk", "!ERROR! (0x80004005) failed"));
            log.Append(Row("WebClient", $"WebClient({id}): step {i}"));
            log.Append(Row("WebClient", $"WebClient({id}): done"));
        }
        File.WriteAllText(Path.Combine(dir, "a.log"), log.ToString());
        return dir;
    }

    [Fact]
    public void A_claim_is_asked_as_a_page_says_it()
    {
        string margin = "check followed \"each failure is followed by a done\" all(failed, any(done after this within 2s))\ncheck some count(failed) > 0\n";
        var wb = new Workbook(Lf(Read) + margin, Downloads());
        // By its name: its line, its sign, and what the finding says of it, the rows and the question that lists them.
        string named = Lf(wb.Query("check followed"));
        Assert.StartsWith("check followed\n  check followed \"each failure is followed by a done\" all(failed, any(done after this within 2s))   (line ", named);
        Assert.Contains("\n  => ✗ (3 rows)\n  (not so of 3 rows, the first at a.log:1", named);
        Assert.Contains("failed where not (any(done after this within 2s))", named);
        Assert.Equal("check some\n  check some count(failed) > 0   (line 8)\n  => ✓", Lf(wb.Query("check some")));
        // Written out, with what `show` puts beside the sign.
        Assert.Equal("check none(failed where id is not empty)\n  => ✓", Lf(wb.Query("check none(failed where id is not empty)")));
        Assert.Equal("check count(failed) = 30 show \"{} rows\"\n  => 30 rows ✓", Lf(wb.Query("check count(failed) = 30 show \"{} rows\"")));
        Assert.Contains("=> ✗ (30)", wb.Query("check count(failed) = 0"));
        // Among several, each asked.
        string several = Lf(wb.Query("check some, count(failed), check none(done where writer = \"Chk\")"));
        Assert.Contains("check some\n  check some count(failed) > 0", several);
        Assert.Contains("count(failed)\n  => 30", several);
        Assert.Contains("check none(done where writer = \"Chk\")\n  => ✓", several);
        // What is no claim, and a name that is no check's: as a page is told.
        var unanswered = new System.Runtime.CompilerServices.StrongBox<bool>();
        Workbook.NotAnswered.Value = unanswered;
        try
        {
            Assert.Equal("the book has no check named 'folowed': did you mean 'followed'?", wb.Query("check folowed"));
            Assert.True(unanswered.Value);
            Assert.StartsWith("a claim comes to true or false, and `count(failed)` is a plain number", wb.Query("check count(failed)"));
        }
        finally { Workbook.NotAnswered.Value = null; }
        // The check before the book is read lets it through.
        Assert.Null(Workbook.Unreadable("check followed"));
        Assert.Null(Workbook.Unreadable("check all(failed, any(done after this within 2s))"));
    }

    [Fact]
    public void Top_after_around_and_marked_is_told_alike_before_the_book_is_read_and_after()
    {
        var wb = new Workbook(Lf(Read) + "\n", Downloads());
        string asked = "logs show time, message around (logs where writer = \"Chk\") within 12 rows top 1";
        string said = wb.Query(asked);
        Assert.StartsWith("`top` is not read after `around`: the rows about each of the moments are given, all of them, in the table's order", said);
        Assert.Contains("About one of them: `logs show time, message around first(logs where writer = \"Chk\") within 12 rows`", said);
        Assert.Equal(said, Workbook.Unreadable(asked));
        // (With the condition of the rows looked among, before or after the window.)
        foreach (var narrowed in new[] { "logs where writer != \"Chk\" around failed within 2 rows top 1", "logs around failed within 2 rows where writer != \"Chk\" top 1" })
        {
            Assert.Contains("About one of them: `logs where writer != \"Chk\" around first(failed) within 2 rows`", wb.Query(narrowed));
            Assert.Equal(wb.Query(narrowed), Workbook.Unreadable(narrowed));
        }
        // As it says.
        Assert.Contains("within 12 rows of 1 row", wb.Query("logs show time, message around first(logs where writer = \"Chk\") within 12 rows"));
        // Moments that are no rows of a table; `sort`; after `marked`.
        Assert.Contains("About fewer of them: fewer moments named", Workbook.Unreadable("logs around 2026-01-01 10:00:05 within 2s top 1"));
        Assert.StartsWith("`sort` is not read after `around`", Workbook.Unreadable("logs around failed within 2 rows sort time")!);
        Assert.Contains("About one of them: `logs around first(failed) within 2 rows`", Workbook.Unreadable("logs around failed within 2 rows sort time"));
        var marking = new Workbook(Lf(Read) + "  mark where writer = \"Chk\"\n", Downloads());
        foreach (var marked in new[] { "logs marked top 3", "logs show time marked within 2 rows top 3" })
        {
            Assert.StartsWith("`top` is not read after `marked`: the rows about each of the marked rows are given, all of them", marking.Query(marked));
            Assert.Equal(marking.Query(marked), Workbook.Unreadable(marked));
        }
        // What was read is read: the rows marked, a window after them.
        Assert.DoesNotContain("is not read", marking.Query("logs marked within 1 rows"));
    }

    [Fact]
    public void The_overview_says_of_how_many_rows_the_id_it_lends_is_sure()
    {
        string book = Lf(Read).Replace("  find message \"WebClient({id:hex})\"\n", "");
        string said = new Workbook(book, Downloads()).Query("logs overview");
        Assert.Contains("\n  Which one each is of, taken to be the one named last before it in its file", said);
        Assert.Contains("`col owner = id ?? if(writer = \"Chk\", last(id before this same file), empty)`", said);
        // (The counts in the sentence that begins it, and each thing to write on a line of its own. Soro-Lab r129.)
        Assert.Contains("\n30 rows name none and stand among the rows of one of them (", said);
        Assert.Contains("): 27 between two rows of one, and of it; 3 where one ended and another begun, and which of the two such a row is of is a guess.\n", said);
        Assert.Contains("\n  Of the 3 guessed, the one named next is `first(id after this same file)`.", said);
        Assert.Contains("\n  What became of the one a row is of is then asked by the column (`any(logs where … same owner)`)", said);
        string rows = "logs show time, message around (logs where writer = \"Chk\" and last(id before this same file) != first(id after this same file)) within 3 rows";
        Assert.Contains($"`{rows}`", said);
        // The question it gives is read, once the book has the column: the rows of the two downloads about each.
        string about = new Workbook(Lf(Read), Downloads()).Query(rows);
        Assert.Contains("within 3 rows of 3 rows", about);
        // Each between the rows of one: no other to be of.
        string sure = new Workbook(book, Downloads(everyNth: 0)).Query("logs overview");
        Assert.Contains("): each between two rows of one, which it is of: there is no other for it to be of.\n", sure);
        Assert.DoesNotContain("is a guess", sure);
        Assert.DoesNotContain("guessed", sure);
    }

    [Fact]
    public void The_value_written_next_after_a_row_is_first_of_the_column_after_it()
    {
        var wb = new Workbook(Lf(Read) + "  col following = next(id after this within 5s same file)\n  col leading = prev(id before this same file)\n  col near = first(id after this within 5s same file)\n", Downloads());
        var said = wb.Diagnostics.Select(d => d.Message).ToList();
        Assert.Contains(said, m => m.Contains("next(…) goes along the rows in the table's order, the row right after each (`next(COLUMN by KEY)`), and reads no time about `this`. The value written first after a row is `first(id after this within 5s same file)`"));
        Assert.Contains(said, m => m.Contains("prev(…) goes along the rows in the table's order, the row right before each") && m.Contains("the one last before it `last(id before this same file)`"));
        // As it says: of an error written before the row that begins its download, the download.
        Assert.Contains("000000001E5F6B00", wb.Query("first(logs).near"));
    }
}
