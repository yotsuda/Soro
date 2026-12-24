using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 40th trial (DESIGN.md §11.169): a silence kept in the book, a book that was there written over, a count that
/// was none.
/// </summary>
public class FortiethTimeTests
{
    // A service that writes every 30 seconds, of two versions with six hours between them; a client that writes only
    // while the service is away; and a row of another writer. (As OverviewTests has it.)
    static string Log()
    {
        var sb = new StringBuilder();
        var at = new DateTime(2026, 12, 1, 10, 0, 0);
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.0.0] beat {i} ok\n");
        for (int i = 0; i < 30; i++) sb.Append($"{at.AddMinutes(25).AddSeconds(43 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Js] [1.0.0] System.TimeoutException: Connect timed out.\n");
        sb.Append($"{at.AddHours(1):yyyy-MM-dd HH:mm:ss} [ERROR] [Tool] [1.0.0] failed to load 'C:\\x\\a.dll'\n");
        for (int i = 0; i < 40; i++) sb.Append($"{at.AddHours(6).AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [INFO] [Svc] [1.1.0] beat {i} ok\n");
        return sb.ToString();
    }

    const string Book = "table app from \"app.log\"\n  format \"{time:datetime} [{level:level}] [{writer}] [{版}] {message}\"\n  sort time\n";

    static Workbook Calc(string more = "", string book = Book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log(), new UTF8Encoding(false));
        return new Workbook(book + more, dir);
    }

    static string Asked(Workbook wb, string question, string book = Book) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n");

    const string Silences = "pair silences from app\n  by writer\n  time time\n  gap 前 to 後 over usual\n  col 長さ = 後 - 前\n";

    // A silence of the overview ("from app.log:40 to app.log:72") had no name in the book: the row before it was
    // named by a version typed, which is another row when the log has grown.
    [Fact]
    public void The_silences_of_each_writer_are_rows_of_a_pair_of_a_gap()
    {
        var book = Book + Silences + "mark outage = largest(silences where writer = \"Svc\", 長さ)\n";
        var wb = Calc(book: book);
        Assert.Empty(wb.Diagnostics);
        // A row for each row after which its writer wrote nothing for long against how often it writes: what the
        // overview calls a silence, and no other (Js, every 43 seconds; Tool, of one row).
        Assert.Matches(@"silences: 1 of 1 rows\n\s+writer\s+前\s+後\s+長さ\s+at\n\s+Svc\s+2026-12-01 10:19:30\s+2026-12-01 16:00:00\s+5:40:30\s+app\.log:40", Asked(wb, "silences", book));
        // It is a row of a pair: what was written during it, the time it ended at, the row that ended it.
        Assert.Contains("=> 30", Asked(wb, "count(app where writer = \"Js\" during outage)", book));
        Assert.Contains("=> 2026-12-01 16:00:00", Asked(wb, "outage.後", book));
        Assert.Matches(@"2026-12-01 16:00:00\s+beat 0 ok\s+app\.log:72", Asked(wb, "app show time, message around outage.後 within 30s", book));
        // What it is worked out by is of the source, and not among the pair's columns.
        var report = TextReport.Render(wb, 3).Replace("\r\n", "\n");
        Assert.Contains("pair silences: 1 rows from app\n  not shown: time, level, 版, message\n", report);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR262");

        // A length written: every gap that long. The column of the row after, `後.COLUMN`. And without `by`, of the table.
        var written = Book + "pair 間 from app\n  by writer\n  gap 前 to 後 over 40s\n  col 次の版 = 後.版\n";
        var by = Calc(book: written);
        Assert.Empty(by.Diagnostics);
        Assert.Contains("間: 30 of 30 rows", Asked(by, "間", written));
        Assert.Matches(@"Svc\s+2026-12-01 10:19:30\s+2026-12-01 16:00:00\s+1\.1\.0", Asked(by, "間 where writer = \"Svc\"", written));
        // In the order of how long (a length of a day and more was put by its letters: `21:05:04` after `1d 09:14:39`).
        var lengths = Book + "table 長さ\n  key 名\n  col 長 : timespan\n  - a, 9h\n  - b, 30h\n  - c, 21h\n  - d, 10min\n  sort 長 desc\n";
        Assert.Matches(@"b\s+1d 06:00:00\s+c\s+21:00:00\s+a\s+9:00:00\s+d\s+0:10:00", Asked(Calc(book: lengths), "長さ", lengths));
        Assert.Matches(@"d\s+0:10:00\s+a\s+9:00:00\s+c\s+21:00:00\s+b\s+1d 06:00:00", Asked(Calc(book: lengths), "長さ sort 長", lengths));
        var whole = Book + "pair 間 from app\n  gap 前 to 後 over 1h\n";
        Assert.Matches(@"間: 1 of 1 rows\n.*\n\s+2026-12-01 11:00:00\s+2026-12-01 16:00:00", Asked(Calc(book: whole), "間", whole));

        // What is not a gap is said.
        static string Said(string under) => string.Join("\n", Calc(book: Book + "pair 間 from app\n" + under).Diagnostics.Select(d => d.Message));
        Assert.Contains("write: gap NAME to NAME over usual", Said("  gap 前 後\n"));
        Assert.Contains("or `gap` (each row and the next of its `by`), not both", Said("  start began = message has \"a\"\n  gap 前 to 後 over usual\n"));
        Assert.Contains("a pair of a `gap` has no `end`", Said("  gap 前 to 後 over usual\n  end ended = message has \"a\"\n"));
    }

    // `max(studio where …)`, written as `first(studio where …)` is, was answered "write max(TABLE.column)".
    [Fact]
    public void A_table_where_a_column_goes_is_answered_with_the_formula_meant()
    {
        var wb = Calc();
        var said = Asked(wb, "max(app where message has \"beat\").date");
        Assert.Contains("SR212", said);
        Assert.Contains("'max' is of a column, and 'app' is a table: write max(app.time where message has \"beat\") for the last of its times (its columns: time, level, writer, 版, message)", said);
        Assert.Contains("write sum(app.COLUMN) (its columns:", Asked(wb, "sum(app)"));
        // On a row of another table too, where the rows were that table's and the table's name a value that is none.
        var book = Book + "table 後 from app\n  where writer = \"Js\"\n  col 最後 = max(app where writer = \"Svc\")\n";
        Assert.Contains(Calc(book: book).Diagnostics, d => d.Code == "SR212" && d.Message.Contains("write max(app.time where writer = \"Svc\")"));
        // What was right is as it was.
        Assert.Contains("=> 2026-12-01", Asked(wb, "max(app.time where message has \"beat\").date"));
        Assert.Contains("=> 80", Asked(wb, "count(app where message has \"beat\")"));
    }

    // 「1 行もない」 beside the claim that holds it was said to be a count typed, three times in a page.
    [Fact]
    public void Not_one_is_no_number_typed()
    {
        static List<Diagnostic> Typed(string line) => [.. Calc(book: Book + $"page findings\n  {line}\n").Diagnostics.Where(d => d.Code == "SR268")];
        Assert.Empty(Typed("Tool の行は、Svc が動いていた間には 1 行もない: {{ check count(app where writer = \"Tool\" and time < 2026-12-01 10:19) = 0 }}。1件も、1 回も。"));
        Assert.Contains("`3`", Assert.Single(Typed("3 回も失敗した。")).Message);
    }

    // A session told to leave the books of before alone wrote its own where one of them stood, and was answered
    // "Written", as of a new book.
    [Fact]
    public void A_whole_text_is_not_put_in_the_place_of_a_book_that_was_not_read()
    {
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "book.soro");
        File.WriteAllText(path, "value a = 1\nvalue b = 2\n");
        var (written, said) = BookWriter.Propose(path, "value c = 3\n", null);
        Assert.False(written);
        Assert.StartsWith($"Not written: there is a book at {path} already (a book of 2 lines, written ", said);
        Assert.Contains("which this session has not read. To change it, read it (soro_readBook) and give `edits`; or write the new book at another path (" + Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + "-2.soro") + " is free). A whole text takes the place of such a book only when the user says so.", said);
        Assert.StartsWith("a book of 2 lines, written ", BookWriter.Unread(path));
        Assert.Equal("value a = 1\nvalue b = 2\n", File.ReadAllText(path));
        // Its edits are of a book that was read some way: they are not asked.
        Assert.True(BookWriter.Propose(path, null, [new TextEdit("value b = 2", "value b = 3")]).Written);
        // What this process wrote it may write again; and what it read (soro_readBook, a question asked of it).
        Assert.True(BookWriter.Propose(path, "value c = 3\n", null).Written);
        File.WriteAllText(path, "value a = 1\nvalue b = 2\nvalue d = 4\n");
        Assert.Contains("changed since this session read or wrote it", BookWriter.Propose(path, "value c = 3\n", null).Message);
        BookWriter.Saw(path);
        Assert.True(BookWriter.Propose(path, "value c = 3\n", null).Written);
        Assert.Null(BookWriter.Unread(path));
        // The user having said it may be (asked by the server: §11.422), it is written, with what it stands in the place of; and answered as a book made now.
        File.WriteAllText(path, "value a = 1\n\nvalue b = 2\nvalue d = 4\n");
        var (replaced, answer) = BookWriter.Propose(path, "value c = 3\n", null, replace: true);
        Assert.True(replaced);
        var keeping = System.Text.RegularExpressions.Regex.Match(answer, @"^Written: .*book\.soro .* It is in the place of a book of 4 lines, written [\d-]+ [\d:]+, which was not read: the user said it may be\. What it was is kept, for 30 days, at (.+\.soro)\.\n");
        Assert.True(keeping.Success, answer);
        // What stood there is kept, as it was, in Soro's own folder (Soro-Lab r124, DESIGN.md §11.426).
        Assert.Equal(BookWriter.KeptIn, Path.GetDirectoryName(keeping.Groups[1].Value));
        Assert.Equal("value a = 1\n\nvalue b = 2\nvalue d = 4\n", File.ReadAllText(keeping.Groups[1].Value));
        Assert.DoesNotContain("as it was", answer);
        Assert.Equal("value c = 3\n", File.ReadAllText(path));
    }

    [Fact]
    public void An_overview_gives_the_pair_that_keeps_its_silences_in_the_book()
    {
        var said = Asked(Calc(), "app overview");
        Assert.Contains("Kept in the book, these silences are rows", said);
        // What it gives is read as it stands, and holds the silences it listed.
        int from = said.IndexOf("pair silences from app\n", StringComparison.Ordinal);
        string pair = said[from..(said.IndexOf("Then the row before", StringComparison.Ordinal))];
        // (Where the row that ended each is written is `後.at`, of any row of it: a mark of its own, then a column, was written for it. r54, r57.)
        Assert.Equal("pair silences from app\n  by writer\n  time time\n  gap since to until over usual\n  col length = until - since\n", pair);
        var wb = Calc(book: Book + pair);
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(1, wb.FindTable("silences")!.RowCount);
        Assert.Contains("\"app.log:", Asked(wb, "first(silences).until.at", Book + pair));
        // A book that has them is not told again.
        Assert.DoesNotContain("these silences are rows", Asked(wb, "app overview", Book + pair));
    }
}
