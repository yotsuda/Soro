using System.Text;

namespace Soro.Tests;

/// <summary>
/// Where a table is narrowed, it is those rows: in an aggregate of a group (a row of a pivot, a group of a question) a
/// window is of the rows of the group, and what a question shows is of the rows its `where` keeps (DESIGN.md §11.124:
/// what the 17th session that used Soro on a log found: an answer that looked right, and was of other rows).
/// </summary>
public class GroupRowsTests
{
    // Two writers: A writes at 0:00:00 and 1:00:00, B fills the hour between its lines with its own.
    const string Beats = "時刻,発信\n2026-12-01 00:00:00,A\n2026-12-01 00:00:10,B\n2026-12-01 00:00:20,B\n2026-12-01 01:00:00,A\n2026-12-01 01:00:10,B\n";

    static Workbook Calc(string book = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), Beats, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "b.csv"), "時刻\n2026-12-01 00:00:05\n2026-12-01 00:30:00\n", new UTF8Encoding(false));
        return new Workbook("table t from \"a.csv\"\n  col 時 = 時刻.hour\ntable u from \"b.csv\"\n" + book, dir);
    }

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();

    [Fact]
    public void A_window_in_what_a_question_adds_up_is_of_the_rows_of_the_group()
    {
        var wb = Calc();
        // (It was 0:00:10, the time to B's next line: the hour A was silent, the one thing asked for, was not seen.)
        Assert.Matches(@"A\s+1:00:00", Asked(wb, "t show 最長 = max(next(時刻) - 時刻) where 発信 = \"A\" by 発信"));
        // Without a condition too: the rows of each group, not those of the others between them.
        var each = Asked(wb, "t show 最長 = max(next(時刻) - 時刻), 数 = max(cumsum(1)) by 発信 sort 発信");
        Assert.Matches(@"A\s+1:00:00\s+2\n", each);
        Assert.Matches(@"B\s+0:59:50\s+3\n", each);
        // A key that is a formula of the row groups them as well: the last line of the hour has none after it there.
        var hours = Asked(wb, "t show 最長 = max(next(時刻) - 時刻) by h = 時刻.hour sort h");
        Assert.Matches(@"0\s+0:00:10\n", hours);
        Assert.Matches(@"1\s+0:00:10\n", hours);
        // The window's own `by` is among the rows of the group: B's next line within the hour.
        Assert.Matches(@"0\s+0:00:10\n", Asked(wb, "t show 最長 = max(next(時刻 by 発信) - 時刻) by h = 時刻.hour sort h"));
        // A table named is the whole of it, in a group as anywhere.
        Assert.Matches(@"A\s+5\n", Asked(wb, "t show 全 = max(count(t where t.時刻 >= 時刻)) where 発信 = \"A\" by 発信"));
    }

    [Fact]
    public void A_window_in_what_a_pivot_adds_up_is_of_the_rows_behind_its_row()
    {
        var wb = Calc("""
            pivot p from t
              where 発信 = "A"
              rows 発信
              col 最長 = max(next(時刻) - 時刻)
            pivot q from t
              rows 発信
              col 最長 = max(next(時刻) - 時刻)
              col 数 = max(cumsum(1))
              col 回 = max(runs(時刻 gap 30s))
              col 前 = 最長 - prev(最長)
              col 末 = count(where 時刻 >= max(時刻))
              col 全末 = count(where 時刻 >= 全体の末)
            value 全体の末 = max(t.時刻)
            pivot c from t
              rows 発信
              across 時
              cell max(next(時刻) - 時刻)
            """);
        NoErrors(wb);
        Assert.Equal("1:00:00", Cell(wb, "p", 0, "最長"));
        // What the question's answer gives as a pivot says what the question said.
        Assert.Equal(["1:00:00", "0:59:50"], new[] { Cell(wb, "q", 0, "最長"), Cell(wb, "q", 1, "最長") });
        Assert.Equal(["2", "3"], new[] { Cell(wb, "q", 0, "数"), Cell(wb, "q", 1, "数") });
        Assert.Equal(["2", "2"], new[] { Cell(wb, "q", 0, "回"), Cell(wb, "q", 1, "回") });
        // A window of the pivot's own column is of the pivot's rows, as it was.
        Assert.Equal("-0:00:10", Cell(wb, "q", 1, "前"));
        // An aggregate within one, without a table's name, is of the group as the one it is in: each writer's last line.
        // That of the whole table is said outside it, by the table's name: the last line of all is B's.
        Assert.Equal(["1", "1"], new[] { Cell(wb, "q", 0, "末"), Cell(wb, "q", 1, "末") });
        Assert.Equal(["0", "1"], new[] { Cell(wb, "q", 0, "全末"), Cell(wb, "q", 1, "全末") });
        // (Excel is given no formula that would say another thing: over a whole column it would be of every row.)
        var notes = XlsxExport.Write(wb, Path.Combine(TestDirs.New(), "book.xlsx")).Notes;
        Assert.Contains(notes, n => n.Contains("'q.末'") && n.Contains("written as values"));
        Assert.DoesNotContain(notes, n => n.Contains("'q.全末'") && n.Contains("within another"));
        // The columns spread out share the rows of one group: the line of hour 0 is followed by that of hour 1.
        Assert.Equal(["1:00:00", ""], new[] { Cell(wb, "c", 0, "0"), Cell(wb, "c", 0, "1") });
        Assert.Equal("0:59:50", Cell(wb, "c", 1, "0"));
    }

    [Fact]
    public void What_a_question_shows_is_of_the_rows_its_condition_keeps_and_what_adds_them_up_alone_is_said_once()
    {
        var wb = Calc();
        // (Every row of B was listed, each with the count and the first time of the whole table.)
        var once = Asked(wb, "t show 最初 = min(時刻), 数 = count() where 発信 = \"B\"");
        Assert.StartsWith("t: 3 of 5 rows; of them together:", once);
        Assert.Matches(@"2026-12-01 00:00:10\s+3$", once);
        Assert.Equal(3, once.Split('\n').Length);
        // (`next` was of B's rows and `median` of all the table's: half the answers were empty, and the middle was no gap of B.)
        Assert.EndsWith("0:30:00", Asked(wb, "t show 中 = median(next(時刻) - 時刻) where 発信 = \"B\""));
        Assert.StartsWith("t: 5 of 5 rows; of them together:", Asked(wb, "t show count()"));
        Assert.EndsWith("5", Asked(wb, "t show count()"));
        // Beside a column of the row, the rows are listed, and what reads other rows says which (DESIGN.md §11.359): the
        // condition alone is refused, as it was meant both ways.
        Assert.Contains("`count()` reads rows of 't' other than its own", Asked(wb, "t show 時刻, 数 = count() where 発信 = \"B\""));
        var listed = Asked(wb, "t show 時刻, 数 = count(where 発信 = \"B\"), 次 = next(時刻 where 発信 = \"B\") - 時刻, 割 = 時 / max(時 + 1 where 発信 = \"B\") where 発信 = \"B\" sort 時刻 desc top 2");
        Assert.StartsWith("t: 2 of 3 rows the question keeps (`top 2`), of 5", listed);
        Assert.Matches(@"2026-12-01 00:00:20\s+3\s+0:59:50\s+0\s", listed);
        Assert.Matches(@"2026-12-01 01:00:10\s+3\s+0.5\s", listed);
        // In a text of the book: a table of one row.
        var quoted = wb.Embed("{{ t show 数 = count(), 最後 = max(時刻) where 発信 = \"B\" }}").Replace("\r\n", "\n");
        Assert.Contains("| 3 | 2026-12-01 01:00:10 |", quoted);
        Assert.Equal(3, quoted.Split('\n').Count(l => l.StartsWith('|')));
        // What reads the row is of the row: a count by the row's own writer, a table named that reads it.
        Assert.StartsWith("t: 3 of 5 rows\n", Asked(wb, "t show n = count(t same 発信) where 発信 = \"B\""));
        Assert.StartsWith("u: 2 of 2 rows\n", Asked(wb, "u show n = count(t where t.時刻 > this.時刻)"));
    }

    [Fact]
    public void A_where_in_brackets_is_the_formulas_it_stands_in()
    {
        var wb = Calc("  col 後 = count(t where t.時刻 > this.時刻)\n");
        NoErrors(wb);
        Assert.Equal(["4", "2"], new[] { Cell(wb, "u", 0, "後"), Cell(wb, "u", 1, "後") });
        // (cannot read the condition: unexpected ')'.)
        foreach (var question in new[]
        {
            "u show 時刻, n = count(t where t.時刻 > this.時刻)",
            "u show 時刻, n = count(t where t.時刻 > this.時刻) where 時刻 < 2026-12-01 00:10:00",
            "u where 時刻 < 2026-12-01 00:10:00 show 時刻, n = count(t where t.時刻 > this.時刻)",
            "u show 時刻, n = count(t where t.時刻 > this.時刻) around 2026-12-01 00:00:00 within 1min",
        })
        {
            Assert.Null(Workbook.Unreadable(question));
            Assert.Matches(@"2026-12-01 00:00:05\s+4", Asked(wb, question));
        }
        Assert.Contains("1 of 2 rows", Asked(wb, "u show 時刻, n = count(t where t.時刻 > this.時刻) where 時刻 < 2026-12-01 00:10:00"));
        Assert.Contains("cannot read the condition", Asked(wb, "u show 時刻 where (時刻 <"));
    }

    [Fact]
    public void The_rows_about_a_moment_are_counted_by_a_column()
    {
        var wb = Calc();
        foreach (var question in new[]
        {
            "t show count() by 発信 around 2026-12-01 00:00:10 within 15s",
            "t show count() around 2026-12-01 00:00:10 within 15s by 発信",
        })
        {
            Assert.Null(Workbook.Unreadable(question));
            var counted = Asked(wb, question);
            Assert.Contains("— 2 groups", counted);
            Assert.Matches(@"B\s+2\n", counted);
            Assert.Matches(@"A\s+1\n", counted);
            // (What the answer gives to copy is of the same rows: a table with the `around`, and a pivot of it. The times
            // were written out as a `where` before: DESIGN.md §11.143.)
            Assert.Contains("  pivot t_by_発信 from t\n    where around 2026-12-01 00:00:10 within 15s\n", counted);
        }
        // (And that, written in the book, counts the same.)
        var book = Calc("pivot p from t\n  where around 2026-12-01 00:00:10 within 15s\n  rows 発信\n  col n = count()\n");
        NoErrors(book);
        Assert.Equal(["1", "2"], new[] { Cell(book, "p", 0, "n"), Cell(book, "p", 1, "n") });
        var kept = Asked(wb, "t where 発信 = \"B\" show n = count() around 2026-12-01 00:00:10, 2026-12-01 01:00:00 before 15s after 15s by 時 sort 時");
        Assert.Matches(@"0\s+2\n", kept);
        Assert.Matches(@"1\s+1\n", kept);
        // What adds up the rows about a moment, alone: once, of those rows.
        var once = Asked(wb, "t show count(), 最後 = max(時刻) around 2026-12-01 00:00:10 within 15s");
        Assert.Contains("3 rows within 15s of 1 moments, by 時刻; of them together:", once);
        Assert.Matches(@"3\s+2026-12-01 00:00:20$", once);
        Assert.Contains("after `around`, the moments and a length of time", Asked(wb, "t show count() by 発信 around 2026-12-01 00:00:10"));
        Assert.NotNull(Workbook.Unreadable("t show count() by 発信 around 2026-12-01 00:00:10 within"));
    }

    [Fact]
    public void A_whole_text_over_a_book_gives_the_rows_of_the_tables_it_changed()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), Beats, new UTF8Encoding(false));
        var path = Path.Combine(dir, "a.soro");
        const string book = "table t from \"a.csv\"\npivot p from t\n  rows 発信\n  col n = count()\n";
        // The first: every table with its rows.
        var first = BookWriter.Propose(path, book + "page 所見\n  {{ count(t) }} 行\n", null);
        Assert.True(first.Written);
        Assert.Contains("2026-12-01 00:00:10", first.Message);
        // (A second version that added a finding to the page gave the rows of every table again.)
        var page = BookWriter.Propose(path, book + "page 所見\n  {{ count(t) }} 行、A は {{ count(t where 発信 = \"A\") }} 行\n", null);
        Assert.True(page.Written);
        Assert.Contains("No table changed from the book as it was", page.Message);
        Assert.DoesNotContain("2026-12-01 00:00:10", page.Message);
        Assert.Contains("5 行、A は 2 行", page.Message);
        // One that changes a table gives that one, and those made from it, with their rows.
        var table = BookWriter.Propose(path, book.Replace("col n = count()", "col n = count()\n  col 最後 = max(時刻)") + "page 所見\n  x\n", null);
        Assert.Contains("The tables this text changed, and those made from them, are given with their rows (p)", table.Message);
        Assert.Contains("2026-12-01 01:00:10", table.Message);
    }

    [Fact]
    public void A_code_keeps_its_digits_in_a_shape()
    {
        // (`NU1801: Unable to load…` came to `NU9: …`: the code could not be read, nor found by it.)
        Assert.Equal("NU1801: Unable to load the service index", Workbook.Shape("NU1801: Unable to load the service index"));
        Assert.Equal("error CS0246 at line <n>, SR255: cut in <n> rows", Workbook.Shape("error CS0246 at line 12, SR255: cut in 26893 rows"));
        Assert.Equal("(MSB3277) IDE0051", Workbook.Shape("(MSB3277) IDE0051"));
        // What is no code is as it was: an id after a name, a long run after capitals, a time, the parts of a name.
        Assert.Equal("Client<n> KB<n> abc<n>def AB<n>cd", Workbook.Shape("Client27858262 KB5031455 abc1234def AB1234cd"));
        Assert.Equal("<n>-<n>-<n>T<n>:<n>:<n> Win32 x64 Robot0 retry <n> of <n>", Workbook.Shape("2026-12-03T14:05:09 Win32 x64 Robot0 retry 3 of 5"));
    }

    [Fact]
    public void A_text_whose_length_is_said_is_shown_so_long()
    {
        var dir = TestDirs.New();
        string body = string.Concat(Enumerable.Range(0, 30).Select(i => $"part{i:00}-x "));     // 270 letters
        File.WriteAllText(Path.Combine(dir, "a.csv"), $"k,内容\n1,{body}\n2,{body}\n", new UTF8Encoding(false));
        var wb = new Workbook("table t from \"a.csv\"\npivot p from t\n  rows 型 = left(内容, 200)\n  col n = count()\n", dir);
        // (`left(内容, 300)` was cut at 120 places, with `…`, though it asked for 300.)
        Assert.Contains(body.TrimEnd(), Asked(wb, "t show k, left(内容, 300)"));
        Assert.Contains(body[..200], Asked(wb, "t show n = count() by 型 = left(内容, 200)"));
        Assert.Contains(body[..200], TextReport.Render(wb, 5));
        // Any other cell is cut at 120 places where its row has no room for it whole (two of them, 540 places), and
        // shown whole where it has (DESIGN.md §11.432).
        Assert.DoesNotContain(body[..200], Asked(wb, "t show k, 内容, again = 内容 + \"\""));
        Assert.Contains(body.TrimEnd(), Asked(wb, "t show k, 内容"));
        Assert.Contains(body[..200], wb.Embed("{{ t show left(内容, 200) }}"));
    }
}
