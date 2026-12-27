using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 135th reading found (Soro-Lab r135, DESIGN.md §11.520): a pair of `gap … over usual` of a check that runs
/// every hour kept no row (long was twenty hours), the mark of its longest "finds no row", and what `usual` came to was
/// learnt from an overview asked beside it.
/// </summary>
public class OneHundredThirtyFifthTimeTests
{
    // Rows an hour apart, of each writer, the one after `skipped` left out: a time of two hours between two of them.
    static string Rows(int count, int skipped = -1, params string[] writers)
    {
        if (writers.Length == 0) writers = ["a"];
        var text = new StringBuilder("table t\n  key id\n  col time : datetime\n  col w : text\n");
        var from = new DateTime(2026, 11, 17);
        int id = 0;
        foreach (var w in writers)
            for (int i = 0; i < count; i++)
                if (i != skipped) text.Append($"  - {++id}, {from.AddHours(i):yyyy-MM-dd HH:mm:ss}, {w}\n");
        return text.ToString();
    }

    static Workbook Book(string rows, string over, string by = "") =>
        new(rows + $"\npair gaps from t\n{by}  time time\n  gap since to until over {over}\n  col length = until - since\n\nmark longest = largest(gaps, length)\n", TestDirs.New());

    [Fact]
    public void A_pair_over_usual_that_keeps_no_row_says_what_usual_came_to()
    {
        var wb = Book(Rows(30, skipped: 12), "usual");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR254").Message;
        Assert.StartsWith("'longest' finds no row: the mark marks nothing. 'gaps' has no row: no time between two rows of 't' is `over usual`: 1h passes between them as a rule (the median), long is twenty times that, 20h, and the longest is 2h, after ", said);
        Assert.Contains("Where less than that is long, a length says so: `gap since to until over 90min` (or a value of the book, `value limit = 90min` and `over limit`, which a page can quote)", said);
        // (Before the answer of a question that names the pair, and on its line among the tables.)
        Assert.Contains("('gaps' has no row: no time between two rows of 't' is `over usual`: 1h passes", wb.Query("gaps"));
        Assert.Contains("('gaps' has no row: no time between two rows of 't' is `over usual`", wb.Query("count(gaps)"));
        Assert.Contains("  (no time between two rows of 't' is `over usual`: 1h passes", TextReport.Render(wb, 3));
        // (As it says: the one time of two hours, and nothing more said.)
        var written = Book(Rows(30, skipped: 12), "90min");
        Assert.DoesNotContain(written.Diagnostics, d => d.Code == "SR254");
        Assert.Contains("=> 1", written.Query("count(gaps)"));
        Assert.DoesNotContain("over usual", written.Query("gaps"));
    }

    // Too few rows to have a usual time: said so, not by a time no row is long against.
    [Fact]
    public void Of_too_few_rows_it_says_so()
    {
        var said = Assert.Single(Book(Rows(8, skipped: 3), "usual").Diagnostics, d => d.Code == "SR254").Message;
        Assert.Contains("'gaps' has no row: `over usual` of the 7 rows of 't': too few to have a usual time between them (it is told by 20 or more), so nothing is long against it. Say how long is long: `gap since to until over 1h`", said);
        var each = Assert.Single(Book(Rows(8, -1, "a", "b"), "usual", "  by w\n").Diagnostics, d => d.Code == "SR254").Message;
        Assert.Contains("`over usual` of the 16 rows of 't', each w apart: too few to have a usual time between them (it is told by 20 or more of one w)", each);
    }

    // Each `by` apart: the usual time is that of the writer the longest is of. Where none stands out, no length is guessed.
    [Fact]
    public void Of_each_writer_apart_and_of_rows_none_of_which_stands_out()
    {
        var said = Assert.Single(Book(Rows(30, 12, "a", "b"), "usual", "  by w\n").Diagnostics, d => d.Code == "SR254").Message;
        Assert.Contains("no time between two rows of 't', each w apart, is `over usual`: 1h passes between them as a rule (the median, of the w of the longest), long is twenty times that, 20h, and the longest is 2h, after ", said);
        var even = Assert.Single(Book(Rows(30), "usual").Diagnostics, d => d.Code == "SR254").Message;
        Assert.Contains("the longest is 1h, after ", even);
        Assert.Contains("None stands out. A length says what is long: `gap since to until over 10min`", even);
    }

    // A pair that keeps rows, and one of a length written, are told nothing; the rows of an empty pair a `where` keeps, the same as it.
    [Fact]
    public void Nothing_is_said_of_a_pair_with_rows_nor_of_a_length_written()
    {
        var rows = new StringBuilder(Rows(30));
        rows.Append("  - 31, 2026-11-25 00:00:00, a\n");
        var kept = Book(rows.ToString(), "usual");
        Assert.DoesNotContain(kept.Diagnostics, d => d.Code == "SR254");
        Assert.DoesNotContain("over usual", kept.Query("gaps"));
        var none = Assert.Single(Book(Rows(30), "3h").Diagnostics, d => d.Code == "SR254").Message;
        Assert.Equal("'longest' finds no row: the mark marks nothing", none);
    }
}
