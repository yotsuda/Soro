using System.Text;
using Soro.Mcp;

namespace Soro.Tests;

[Collection("write guard")]     // (Not beside ReviewOf1226Tests: see there.)
public class ToolTests
{
    const string ItemsBook = """
        unit 円
        table items from "items.csv"
          key id
          col price : 円
          col twice = price * 2
        """;

    const string ItemsCsv = "id,price,note\r\na,100,\"x, y\"\r\nb,200,plain\r\n";

    static string Folder(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text);
        return dir;
    }

    static (string Book, string Csv) Items()
    {
        var dir = Folder(("book.soro", ItemsBook), ("items.csv", ItemsCsv));
        return (Path.Combine(dir, "book.soro"), Path.Combine(dir, "items.csv"));
    }

    static string SamplePath(string path)
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "samples"))) dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("samples");
        return Path.Combine(dir, "samples", path);
    }

    [Fact]
    public void A_book_just_written_answers_the_next_question_without_being_calculated_again()
    {
        // (Soro-Lab F0017: a book of logs took 15 seconds to write, and 15 more for the first question after.)
        var (book, csv) = Items();
        // (The books kept are two, for every test that runs beside this one: more of them here, so that none of those
        // puts this one out between its being written and its being asked.)
        BookCache.Most = Math.Max(BookCache.Most, 200);
        var (written, _) = BookWriter.Propose(book, ItemsBook + "\n  col thrice = price * 3\n", null, replace: true);
        Assert.True(written);
        Assert.Contains("from the book as calculated", BookTools.Query(book, "count(items)"));
        // (An edit of it is made from the book kept, and kept in its turn.)
        Assert.True(BookWriter.Propose(book, null, [new TextEdit("price * 3", "price * 4")]).Written);
        string asked = BookTools.Query(book, "sum(items.thrice)");
        Assert.Contains("1,200 円", asked);
        Assert.Contains("from the book as calculated", asked);
        // (A file it reads changed since: calculated again, as ever.)
        File.AppendAllText(csv, "c,300,more\r\n");
        asked = BookTools.Query(book, "sum(items.thrice)");
        Assert.Contains("2,400 円", asked);
        Assert.DoesNotContain("from the book as calculated", asked);
        // (A proposal that is refused leaves the book kept as it was.)
        Assert.False(BookWriter.Propose(book, null, [new TextEdit("price * 4", "nothing * 4")]).Written);
        Assert.Contains("2,400 円", BookTools.Query(book, "sum(items.thrice)"));
    }

    // ---- one tab written alone ----

    [Fact]
    public void A_page_is_written_as_Markdown_with_what_it_quotes_put_in_and_given_back_as_written()
    {
        // (Soro-Lab F0009: a page was copied out of an answer by hand, to be sent to someone without Soro.)
        var dir = Folder(("book.soro", ItemsBook + """

            chart 値段 from items
              kind bar
              y price

            page findings
              ## 値段

              合わせて **{{ sum(items.price) }}**、{{ check count(items) = 2 show "件" }}。

              {{ items show id, price }}

              {{ 値段 }}

              {{ sum(items.nothing) }}
            """), ("items.csv", ItemsCsv));
        string book = Path.Combine(dir, "book.soro");
        string said = BookTools.ExportTab(book, "findings", null, false);
        string file = Path.Combine(dir, "book-findings.md");
        Assert.StartsWith($"Written: {file}", said);
        string written = File.ReadAllText(file);
        // (A claim that holds, without its ✓ for the reader: DESIGN.md §11.195.)
        Assert.Contains("合わせて **300 円**、2 件。", written);
        Assert.Contains("| id | price |", written);

        Assert.DoesNotContain("{{ sum(items.price)", written);
        // (The answer ends with the page as it was written, and says what in it was not answered.)
        Assert.EndsWith(written, said);
        // (The chart it quotes: a picture beside the page, shown over its numbers. DESIGN.md §11.179.)
        Assert.Contains("![値段](book-findings.files/値段.png)\n\n| id | price |", written);
        Assert.DoesNotContain("**chart: 値段**", written);
        string picture = Path.Combine(dir, "book-findings.files", "値段.png");
        Assert.Contains(picture, said);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], File.ReadAllBytes(picture).Take(4));
        Assert.Contains("<svg", File.ReadAllText(Path.ChangeExtension(picture, ".svg")));
        Assert.Contains("SR257", said);
        // (An .md alone is the page, when there is one; a table is a CSV file, and neither is written as the other.)
        string other = Path.Combine(dir, "sent.md");
        Assert.StartsWith($"Written: {other}", BookTools.ExportTab(book, null, other, false));
        Assert.Equal(written.Replace("book-findings.files/", "sent.files/"), File.ReadAllText(other));
        Assert.Contains("2 rows of 'items'", BookTools.ExportTab(book, "items", null, false));
        Assert.Equal("id,price,note,twice", File.ReadLines(Path.Combine(dir, "book-items.csv")).First().TrimStart('﻿'));
        Assert.Contains("the output must be an .md file", BookTools.ExportTab(book, "findings", Path.Combine(dir, "x.csv"), false));
        Assert.Contains("the output must be a .csv file", BookTools.ExportTab(book, "items", Path.Combine(dir, "x.md"), false));
        Assert.Contains("It has: items, findings", BookTools.ExportTab(book, "nothing", null, false));
        // (Not over a file that is not Soro's, nor over one the book reads.)
        File.WriteAllText(other, "mine");
        Assert.Contains("Ask the user", BookTools.ExportTab(book, "findings", other, false));
        Assert.Equal("mine", File.ReadAllText(other));
        Assert.Contains("a file the book reads", BookTools.ExportTab(book, "items", Path.Combine(dir, "items.csv"), true));
    }

    // ---- inspect ----

    [Fact]
    public void Inspect_says_what_each_column_holds_and_names_the_cells_that_do_not_fit()
    {
        var rows = string.Concat(Enumerable.Range(1, 12).Select(i => $"r{i},{(i == 2 ? "N/A" : (i * 10).ToString())},2027-01-{i:00},\n"));
        var dir = Folder(("data.csv", "id,amount,when,memo\n" + rows));
        var text = Inspector.Describe(Path.Combine(dir, "data.csv"));

        Assert.Contains("data.csv: 12 rows, 4 columns", text);
        Assert.Contains("id: text, all different", text);
        Assert.Contains("amount: number", text);
        Assert.Contains("1 cells are not number: 'N/A' (line 3)", text);
        Assert.Contains("whole numbers from 10 to 120", text);
        Assert.Contains("memo: text, 12 empty", text);
        Assert.Contains("  key id", text);
        Assert.Contains("  col when : date", text);
    }

    [Fact]
    public void A_log_that_says_what_it_says_on_the_line_under_the_time_is_read_by_its_time_though_those_lines_begin_with_a_bracket()
    {
        // (A robot's log. Soro-Lab F0002: the times were looked for in brackets, `^\[(?<時刻>…`, which no line has.)
        var log = string.Concat(Enumerable.Range(0, 12).Select(i =>
            $"2026-11-27T11:12:{i + 10}.2395822+09:00 => [{(i == 5 ? "ERROR" : "INFO")}] [UiPath.Service.UserHost] [{i % 3 + 1}] [24.10.15.0]\n[Robot] step {i} of the job\n"));
        var dir = Folder(("UserMode-Robot.log", log));
        var said = Inspector.Describe(Path.Combine(dir, "UserMode-Robot.log"));
        Assert.Contains("format \"{time:datetime} => [{level:level}]", said);
        Assert.DoesNotContain("^\\[(?<time>", said);
        Assert.DoesNotContain("no time Soro knows", Inspector.Describe(dir));
    }

    // ---- query ----

    [Fact]
    public void Query_lists_the_rows_a_condition_keeps()
    {
        var text = Workbook.Load(SamplePath("estimate/estimate.soro")).Query("明細 where 金額 > 100万円");
        Assert.StartsWith("明細: 1 of 4 rows", text);
        Assert.Contains("2,100,000 円", text);
        Assert.DoesNotContain("960,000 円", text);
    }

    [Fact]
    public void Query_answers_an_expression_with_the_values_it_used()
    {
        var wb = Workbook.Load(SamplePath("estimate/estimate.soro"));
        Assert.EndsWith("=> 2,550,000 円", wb.Query("sum(明細.金額 where 役割 = \"実装\")"));
        var text = wb.Query("予算 - sum(明細.金額)");
        Assert.Contains("予算 = 4,500,000 円", text);
        Assert.EndsWith("=> 510,000 円", text);
    }

    [Fact]
    public void A_row_can_be_looked_up_with_the_values_of_this_row()
    {
        var dir = Folder();
        var wb = new Workbook("""
            table plan
              key month, account
              col budget : 円
              - 2027-01, rent, 100
              - 2027-02, rent, 120
            table spent
              col month : yearMonth
              col account
              col paid : 円
              col left = plan[month, account].budget - paid
              - 2027-02, rent, 90
            unit 円
            """, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("spent")!;
        Assert.Equal(new NumberValue(30, Unit.Of("円")), wb.GetCell(t, 0, t.Find("left")!));
    }

    [Fact]
    public void A_file_is_looked_at_as_the_book_reads_it_its_encoding_and_delimiter_found_and_a_large_one_in_part()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var dir = TestDirs.New();
        var sjis = Path.Combine(dir, "売上.tsv");
        // (Long enough to be told by its look: a short one is read in the system's own encoding, which is Japanese on a
        // Japanese machine alone.)
        File.WriteAllBytes(sjis, Encoding.GetEncoding(932).GetBytes("店舗\t金額\t説明\n東京都\t1200\t日本の首都であり、政治と経済の中心となっている都市です\n大阪府\t800\t西日本で最も大きな都市で、商業の町として知られています\n北海道\t500\t日本の北にある広い島で、冬は雪がたくさん降ります\n"));
        var said = Inspector.Describe(sjis);
        Assert.StartsWith("売上.tsv: 3 rows, 3 columns", said);
        Assert.Contains("店舗: text", said);
        Assert.Contains("金額: number", said);

        var large = Path.Combine(dir, "large.csv");
        File.WriteAllText(large, "n\n" + string.Concat(Enumerable.Range(0, 30_000).Select(i => $"{i}\n")));
        Assert.StartsWith("large.csv: 30,000 rows, 1 columns (what follows is of the first 20,000)", Inspector.Describe(large));
    }


    [Fact]
    public void A_book_written_with_CRLF_stays_CRLF_when_it_is_edited_or_proposed_again()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "book.soro");
        File.WriteAllText(path, "value a = 1\r\nvalue b = 2\r\n");
        Assert.True(BookWriter.Propose(path, null, [new TextEdit("value b = 2", "value b = 3\nvalue c = 4")]).Written);
        Assert.Equal("value a = 1\r\nvalue b = 3\r\nvalue c = 4\r\n", File.ReadAllText(path));
        Assert.True(BookWriter.Propose(path, "value a = 5\nvalue b = 6\n", null).Written);
        Assert.Equal("value a = 5\r\nvalue b = 6\r\n", File.ReadAllText(path));
        Assert.Equal(["book.soro"], Directory.GetFiles(dir).Select(Path.GetFileName));
    }


    [Fact]
    public void A_file_is_in_a_folder_by_where_it_is_and_not_by_how_its_path_begins()
    {
        var root = Path.Combine(TestDirs.New(), "work");
        static bool In(string path, string folder) => WriteGuard.Under(WriteGuard.WhereItIs(Path.GetFullPath(path)), WriteGuard.WhereItIs(Path.GetFullPath(folder)));
        Assert.True(In(Path.Combine(root, "book.xlsx"), root));
        Assert.True(In(Path.Combine(root, "sub", "book.soro"), root + Path.DirectorySeparatorChar));
        Assert.False(In(Path.Combine(root + "-other", "book.xlsx"), root));     // (not a folder whose name starts so)
        Assert.False(In(Path.Combine(root, "..", "elsewhere.xlsx"), root));
        // (A folder named in other letters is the same folder where the file system says so, and another one on Linux:
        // `/work` does not hold `/WORK/book.xlsx` there. §11.221.)
        Assert.Equal(!OperatingSystem.IsLinux(), In(Path.Combine(root.ToUpperInvariant(), "book.xlsx"), root));
    }

    // A folder among the client's that is a link to elsewhere: by the letters of the path, `work/link/book.soro` is
    // in the client's folder, and it was written where the link leads.
    [Fact]
    public void A_file_reached_through_a_link_is_where_the_link_leads()
    {
        var dir = TestDirs.New();
        var (root, elsewhere) = (Path.Combine(dir, "work"), Path.Combine(dir, "elsewhere"));
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        Directory.CreateDirectory(elsewhere);
        string link = Path.Combine(root, "link"), back = Path.Combine(elsewhere, "back");
        Linked(link, elsewhere);
        Linked(back, Path.Combine(root, "sub"));
        static bool In(string path, string folder) => WriteGuard.Under(WriteGuard.WhereItIs(path), WriteGuard.WhereItIs(folder));
        Assert.False(In(Path.Combine(link, "book.soro"), root));
        Assert.Equal(Path.Combine(WriteGuard.WhereItIs(elsewhere), "book.soro"), WriteGuard.WhereItIs(Path.Combine(link, "book.soro")));
        Assert.False(In(Path.Combine(link, "new", "deeper", "book.soro"), root));
        // (A link that leads back in is in; and a folder that is itself a link holds what is there.)
        Assert.True(In(Path.Combine(link, "back", "book.soro"), root));
        Assert.True(In(Path.Combine(elsewhere, "book.soro"), link));
        Assert.True(In(Path.Combine(link, "book.soro"), link));
        // A file that is there, reached through a link in the book's folder: another's, where it is.
        WriteGuard.Forget();
        File.WriteAllText(Path.Combine(elsewhere, "theirs.csv"), "x\n");
        var said = new WriteGuard(Path.Combine(root, "book.soro"), null, false).Refuses(Path.Combine(link, "theirs.csv"));
        Assert.Contains("through a link", said);
    }

    // A link to a folder: a symbolic link, or on Windows, where making one takes a right not everyone has, a junction.
    static void Linked(string link, string target)
    {
        try { Directory.CreateSymbolicLink(link, target); return; }
        catch (Exception e) when (OperatingSystem.IsWindows() && e is IOException or UnauthorizedAccessException) { }
        using var made = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{link}\" \"{target}\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        made.WaitForExit();
        Assert.True(Directory.Exists(link), made.StandardError.ReadToEnd());
    }

    [Fact]
    public void A_file_written_again_with_the_same_length_and_time_just_after_it_was_read_is_read_again()
    {
        // (As a tool that writes a file twice in the same tick of the clock, or a file system that keeps times to 2
        // seconds: the length and the time say nothing changed. DESIGN.md §11.221.)
        // (A reader of its own, with the window of a reader outside the tests: theirs have none, TestDirs.)
        var dir = Folder(("book.soro", ItemsBook), ("items.csv", ItemsCsv));
        string csv = Path.Combine(dir, "items.csv");
        var sources = new BookSources { Racy = TimeSpan.FromSeconds(2) };
        var before = sources.Tree(csv);
        var time = File.GetLastWriteTimeUtc(csv);
        File.WriteAllText(csv, ItemsCsv.Replace("a,100,", "a,900,"));
        File.SetLastWriteTimeUtc(csv, time);
        Assert.Equal(ItemsCsv.Length, new FileInfo(csv).Length);
        var after = sources.Tree(csv);
        Assert.NotSame(before, after);
        Assert.Contains("a,900,", after.Text);

        // Written long before it was read, the file is taken by its length and time, and not read to tell.
        File.SetLastWriteTimeUtc(csv, DateTime.UtcNow.AddMinutes(-5));
        var old = sources.Tree(csv);
        Assert.Same(old, sources.Tree(csv));

        // What a book read is not taken as it was either, written so close to when it was known.
        var now = DateTime.UtcNow;
        Assert.True(BookSources.TooLate(now.AddSeconds(-1), now, TimeSpan.FromSeconds(2)));
        Assert.False(BookSources.TooLate(now.AddSeconds(-3), now, TimeSpan.FromSeconds(2)));
        Assert.False(BookSources.TooLate(now, now, TimeSpan.Zero));
    }

    [Fact]
    public async Task A_call_that_did_not_do_what_it_was_asked_is_marked_an_error_and_says_why()
    {
        var dir = Folder(("book.soro", ItemsBook), ("items.csv", ItemsCsv));
        string book = Path.Combine(dir, "book.soro");
        Task<string> Now(Func<string> call) => Task.FromResult(call());

        // An answer is no error, even one that finds nothing.
        var (said, failed) = await BookTools.Marked(() => Now(() => BookTools.Query(book, "count(items)")));
        Assert.False(failed);
        Assert.Contains("2", said);
        Assert.False((await BookTools.Marked(() => Now(() => BookTools.Query(book, "items where price > 1000000円")))).Failed);

        // No book there, a question that cannot be read, a page that is not there, a folder it may not write in:
        // the reason, and the call marked.
        (said, failed) = await BookTools.Marked(() => Now(() => BookTools.Query(Path.Combine(dir, "none.soro"), "count(items)")));
        Assert.True(failed);
        Assert.StartsWith("No book at", said);
        Assert.True((await BookTools.Marked(() => Now(() => BookTools.Query(book, "count(items")))).Failed);
        // A table the book does not have: said so, with those it has (it was "unexpected 'overview'", and no error).
        (said, failed) = await BookTools.Marked(() => Now(() => BookTools.Query(book, "all overview")));
        Assert.True(failed);
        Assert.StartsWith("unknown table 'all' (tables: items)\n", said);
        Assert.Contains("; there is 'items'", (await BookTools.Marked(() => Now(() => BookTools.Query(book, "Items where price > 1")))).Answer);
        Assert.False((await BookTools.Marked(() => Now(() => BookTools.Query(book, "items where price > 1円")))).Failed);
        // A question that could not be answered as the book stands, its reason the answer (§11.235); one that finds
        // nothing, or comes to an error of the data, is an answer.
        foreach (var unanswered in new[] { "items show nosuch", "items sort nosuch", "items show count() by nosuch", "items overview",
                     "items marked", "items at nosuch.csv:3", "items where price > 1", "count(nosuch)", "items show count() by note having price > 1" })
        {
            (said, failed) = await BookTools.Marked(() => Now(() => BookTools.Query(book, unanswered)));
            Assert.True(failed, $"{unanswered}: {said}");
        }
        // (Refused, a `where` after `by` that is of the groups is not said to be read as one of the rows first.)
        Assert.DoesNotContain("is read as a condition of the rows", (await BookTools.Marked(() => Now(() => BookTools.Query(book, "items show count() by note where count() > 1")))).Answer);
        foreach (var answered in new[] { "items", "items where price > 1000000円", "items show count() by note", "sum(items.price)", "items show twice sort twice desc", "items show n = count() by note having n > 5", "items show count() by note having count() > 1" })
        {
            (said, failed) = await BookTools.Marked(() => Now(() => BookTools.Query(book, answered)));
            Assert.False(failed, $"{answered}: {said}");
        }
        // A cell explained is an answer; one that could not be (a table, row, column or value not there, a cell not
        // named as one) says why and is marked, as a question is.
        foreach (var answered in new[] { "items[\"a\"].twice", "items[\"b\"].price" })
        {
            (said, failed) = await BookTools.Marked(() => Now(() => BookTools.Explain(book, answered)));
            Assert.False(failed, $"{answered}: {said}");
        }
        foreach (var unanswered in new[] { "items[\"zz\"].twice", "items[\"a\"].nosuch", "all[\"a\"].twice", "nosuch", "items", "items[\"a\"", "1 + 2" })
        {
            (said, failed) = await BookTools.Marked(() => Now(() => BookTools.Explain(book, unanswered)));
            Assert.True(failed, $"{unanswered}: {said}");
        }
        Assert.StartsWith("unknown table 'all' (tables: items)", (await BookTools.Marked(() => Now(() => BookTools.Explain(book, "all[\"a\"].twice")))).Answer);
        Assert.Contains("; there is 'items'", (await BookTools.Marked(() => Now(() => BookTools.Explain(book, "Items[\"a\"].twice")))).Answer);
        Assert.True((await BookTools.Marked(() => Now(() => BookTools.ExportTab(book, "nothing", null, false)))).Failed);
    }


    // ---- changing rows ----

    [Fact]
    public void Setting_a_cell_changes_that_line_and_no_other()
    {
        var (book, csv) = Items();
        var (written, message) = RowEditor.Apply(book, "items", [new RowOp("set", "b", "price", "250")]);
        Assert.True(written, message);
        Assert.Equal("id,price,note\r\na,100,\"x, y\"\r\nb,250,plain\r\n", File.ReadAllText(csv));
    }

    [Fact]
    public void Rows_are_added_and_deleted_together()
    {
        var (book, csv) = Items();
        var (written, message) = RowEditor.Apply(book, "items",
        [
            new RowOp("delete", "a"),
            new RowOp("add", Values: new() { ["id"] = "c", ["price"] = "5" }),
            new RowOp("set", "b", "note", "said \"hi\""),
        ]);
        Assert.True(written, message);
        Assert.Equal("id,price,note\r\nb,200,\"said \"\"hi\"\"\"\r\nc,5,\r\n", File.ReadAllText(csv));
    }

    [Fact]
    public void Rows_are_changed_in_the_file_as_the_book_reads_it_its_encoding_delimiter_and_quotes_kept()
    {
        // A '"' inside a field opens no quote, a quoted field nobody touched stays as it was written.
        var dir = Folder(("book.soro", ItemsBook), ("items.csv", "id,price,note\r\npipe,5,5\" wide\r\na,100,He said \"hi\"\r\nb,200,\"x, y\"\r\n"));
        var (book, csv) = (Path.Combine(dir, "book.soro"), Path.Combine(dir, "items.csv"));
        Assert.True(RowEditor.Apply(book, "items", [new RowOp("delete", "pipe"), new RowOp("set", "b", "price", "250")]) is (true, _));
        Assert.Equal("id,price,note\r\na,100,He said \"hi\"\r\nb,250,\"x, y\"\r\n", File.ReadAllText(csv));

        // Shift_JIS stays Shift_JIS; a tab-separated file stays one.
        var sjis = System.Text.Encoding.GetEncoding(932);
        File.WriteAllBytes(csv, sjis.GetBytes("id\tprice\tnote\r\nりんご\t100\t赤い\r\nみかん\t80\t黄色\r\n"));
        var (written, message) = RowEditor.Apply(book, "items", [new RowOp("set", "みかん", "price", "90")]);
        Assert.True(written, message);
        Assert.Equal("id\tprice\tnote\r\nりんご\t100\t赤い\r\nみかん\t90\t黄色\r\n", sjis.GetString(File.ReadAllBytes(csv)));
    }

    [Fact]
    public void A_row_deleted_twice_is_deleted_once_and_the_next_row_stays()
    {
        var (book, csv) = Items();
        var (written, message) = RowEditor.Apply(book, "items", [new RowOp("delete", "a"), new RowOp("delete", "a")]);
        Assert.True(written, message);
        Assert.Equal("id,price,note\r\nb,200,plain\r\n", File.ReadAllText(csv));
    }

    [Fact]
    public void A_save_refused_because_another_program_wrote_the_file_leaves_what_it_wrote()
    {
        var (book, csv) = Items();
        const string theirs = "id,price,note\r\na,100,\"x, y\"\r\nb,200,plain\r\nc,300,written by another program\r\n";
        RowEditor.BeforeSaving = file => File.WriteAllText(file, theirs);
        try
        {
            var (written, message) = RowEditor.Apply(book, "items", [new RowOp("set", "b", "price", "250")]);
            Assert.False(written);
            Assert.Contains("changed on the disk by another program", message);
            Assert.Equal(theirs, File.ReadAllText(csv));
        }
        finally { RowEditor.BeforeSaving = null; }
    }

    [Fact]
    public void A_change_that_repeats_a_key_writes_nothing()
    {
        var (book, csv) = Items();
        var (written, message) = RowEditor.Apply(book, "items", [new RowOp("set", "b", "price", "1"), new RowOp("add", Values: new() { ["id"] = "a" })]);
        Assert.False(written);
        Assert.Contains("SR210", message);
        Assert.Equal(ItemsCsv, File.ReadAllText(csv));
    }

    [Fact]
    public void A_calculated_column_and_an_unknown_row_are_refused_with_the_reason()
    {
        var (book, csv) = Items();
        Assert.Contains("is calculated (line 5", RowEditor.Apply(book, "items", [new RowOp("set", "a", "twice", "1")]).Message);
        Assert.Contains("no row 'z'", RowEditor.Apply(book, "items", [new RowOp("set", "z", "price", "1")]).Message);
        Assert.Equal(ItemsCsv, File.ReadAllText(csv));
    }

    [Fact]
    public void Rows_of_a_file_the_caller_refuses_are_not_changed_and_the_reason_is_said()
    {
        // (The book's `from` names a file outside its folder: another's, until the user says it may be changed.)
        WriteGuard.Forget();
        var outside = Folder(("items.csv", ItemsCsv));
        var csv = Path.Combine(outside, "items.csv");
        var work = Folder(("book.soro", ItemsBook.Replace("items.csv", csv.Replace('\\', '/'))));
        var book = Path.Combine(work, "book.soro");
        var guard = new WriteGuard(book, null, canAsk: true);
        var (written, message) = RowEditor.Apply(book, "items", [new RowOp("set", "b", "price", "250")], guard.Refuses);
        Assert.False(written);
        Assert.Contains("outside the folder of the book", message);
        Assert.Equal(ItemsCsv, File.ReadAllText(csv));
        Assert.Equal([csv], guard.Asking);
        // (Within the client's folders: not asked. And once the user said yes.)
        Assert.True(RowEditor.Apply(book, "items", [new RowOp("set", "b", "price", "250")], new WriteGuard(book, [outside], false).Refuses).Written);
        guard.Grant();
        Assert.True(RowEditor.Apply(book, "items", [new RowOp("set", "b", "price", "260")], guard.Refuses).Written);
        WriteGuard.Forget();
        // A file beside the book is the book's.
        var (beside, _) = Items();
        Assert.True(RowEditor.Apply(beside, "items", [new RowOp("set", "b", "price", "250")], new WriteGuard(beside, null, false).Refuses).Written);
    }

    // ---- writing the book ----

    [Fact]
    public void A_book_that_cannot_be_read_is_not_written()
    {
        var (book, _) = Items();
        BookWriter.Saw(book);
        var (written, message) = BookWriter.Propose(book, ItemsBook + "\n  col more = prise * 2\n  col x = (\n", null);
        Assert.False(written);
        Assert.Contains("SR111", message);
        Assert.Equal(ItemsBook, File.ReadAllText(book));
    }

    [Fact]
    public void A_book_whose_check_fails_is_written_and_the_failure_reported()
    {
        var (book, _) = Items();
        BookWriter.Saw(book);
        var (written, message) = BookWriter.Propose(book, ItemsBook + "\ncheck sum(items.price) <= 250円\nunit 円\n", null);
        Assert.True(written, message);
        Assert.Contains("SR401", message);
        Assert.Contains("sum(items.price) = 300 円", message);
    }

    [Fact]
    public void Edits_change_the_book_as_it_stands_and_must_match_once()
    {
        var (book, _) = Items();
        var (written, message) = BookWriter.Propose(book, null, [new TextEdit("price * 2", "price * 3")]);
        Assert.True(written, message);
        Assert.Contains("col twice = price * 3", File.ReadAllText(book));
        Assert.Contains("600 円", message);

        Assert.Contains("is not in the book", BookWriter.Propose(book, null, [new TextEdit("price * 9", "x")]).Message);
        Assert.Contains("occurs 2 times",BookWriter.Propose(book, null, [new TextEdit("price", "cost")]).Message);
    }

    // ---- the server ----

    [Fact]
    public void The_guide_is_built_into_the_server_and_its_example_is_a_book_that_calculates()
    {
        var guide = BookTools.ReadGuide().Replace("\r\n", "\n");
        Assert.Contains("## 5. Pivot", guide);

        // The guide's first example must stay true: write it beside the sample's data and calculate it.
        int start = guide.IndexOf("```\n", StringComparison.Ordinal) + 4;
        var example = guide[start..guide.IndexOf("```", start, StringComparison.Ordinal)];
        // (The data of the sample, by the names the guide's example reads it by: the guide writes English names. DESIGN.md §11.431.)
        var dir = Folder(("items.csv", "item,role,effort,specialPrice\ndesign,design,12,\nbuild,build,30,\nintegration test,testing,8,\nmigration,build,5,90000\n"));
        var wb = new Workbook(example, dir);
        Assert.Empty(wb.Diagnostics);
        Assert.All(wb.Checks, c => Assert.True(c.Passed));
    }

    // Every piece of a book the guides show can be read as the book is: a piece written in a way since refused (a
    // grammar made one) was found only by the first example, the one that calculates. A piece of the lines under a
    // table is read under one; pieces set side by side (a view, a chart and another beside it) are read one by one.
    // What a piece names that it does not hold (a table, a file) is not looked at: only what cannot be read (SR110,
    // SR111, SR112). Code review of 2026-12-21, 18.
    [Theory]
    [InlineData("GUIDE_FOR_LLM.md")]
    [InlineData("TASKS_FOR_LLM.md")]
    public void Every_piece_of_a_book_the_guides_show_can_be_read(string guide)
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "docs"))) dir = Path.GetDirectoryName(dir)!;
        var lines = File.ReadAllLines(Path.Combine(dir, "docs", guide));
        string[] heads = ["table", "pivot", "pair", "compare", "view", "chart", "fit", "value", "folder", "zone", "page", "about", "scenario", "test", "use", "solve", "holidays", "weekend", "book", "note", "times", "spans", "colors", "style", "//"];
        var wrong = new List<string>();
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal)) continue;
            string fence = lines[i].Trim();
            int start = i + 1, end = start;
            while (end < lines.Length && lines[end].Trim() != fence) end++;
            // (A line that only says more is left out, `…`.)
            var piece = lines[start..end].Where(l => l.Trim() != "…").ToList();
            i = end;
            // (Side by side: the pieces of each line, by where they stand as the eye sees them (a Japanese letter is two
            // wide), each with the piece whose head begins on the first line at or before it.)
            static int Wide(string s) => s.Sum(c => c >= '⺀' ? 2 : 1);
            List<(int At, string Text)> Parts(string line) =>
                [.. System.Text.RegularExpressions.Regex.Matches(line, @"\S+(?: {1,3}\S+)*").Select(m => (Wide(line[..m.Index]), m.Value))];
            var heading = Parts(piece.FirstOrDefault() ?? "");
            var columns = new List<List<string>>();
            if (heading.Count < 2 || !heading.Skip(1).All(p => heads.Any(h => p.Text.StartsWith(h + " ", StringComparison.Ordinal)))) columns.Add(piece);
            else
            {
                foreach (var _ in heading) columns.Add([]);
                foreach (var line in piece)
                {
                    var parts = Parts(line);
                    for (int k = 0; k < heading.Count; k++)
                    {
                        int from = heading[k].At, to = k + 1 < heading.Count ? heading[k + 1].At : int.MaxValue;
                        var mine = parts.Where(p => p.At >= from && p.At < to).ToList();
                        columns[k].Add(mine.Count == 0 ? "" : new string(' ', mine[0].At - from) + string.Join(" ", mine.Select(p => p.Text)));
                    }
                }
            }
            foreach (var column in columns)
            {
                int indent = column.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
                var text = column.Select(l => l.Length >= indent ? l[indent..] : l.TrimStart()).ToList();
                bool Head(string l) => heads.Any(h => l.StartsWith(h + " ", StringComparison.Ordinal) || l == h);
                string first = text.FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "";
                if (first.Length == 0) continue;
                // (Lines of a table first, then a head of their own: those under a table, the rest as written.)
                var book = new List<string>();
                if (!Head(first)) book.Add("table 例");
                bool under = !Head(first);
                foreach (var l in text)
                {
                    if (Head(l)) under = false;
                    book.Add(under ? "  " + l : l);
                }
                var wb = new Workbook(string.Join("\n", book) + "\n", TestDirs.New());
                // (What cannot be read, a way of writing since refused among it: not what a table the piece does not hold
                // is, nor what the rows of one not there are.)
                foreach (var d in wb.Diagnostics.Where(d => d.Code is "SR110" or "SR111" or "SR112" && !d.Message.Contains("is no table of the book") && !d.Message.Contains("before the first row")
                    && !d.Message.Contains("a pair holds the times of its rows")))
                    wrong.Add($"{guide}:{start + 1}: {d.Code} {d.Message}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    // Each tool is the method it is meant to be, one that answers: soro_readBook was once `Tell` (its attributes over a
    // helper put in between them and ReadBook), and answered nothing at all.
    [Fact]
    public void Each_tool_is_a_method_that_answers()
    {
        var tools = typeof(BookTools).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Select(m => (Method: m, Tool: m.GetCustomAttributes(typeof(ModelContextProtocol.Server.McpServerToolAttribute), false).Cast<ModelContextProtocol.Server.McpServerToolAttribute>().FirstOrDefault()))
            .Where(x => x.Tool != null).ToList();
        Assert.NotEmpty(tools);
        Assert.All(tools, x => Assert.True(x.Method.IsPublic && x.Method.ReturnType != typeof(void), $"{x.Tool!.Name} is {x.Method.Name}, which answers nothing"));
        Assert.Equal("ReadBook", tools.Single(x => x.Tool!.Name == "soro_readBook").Method.Name);
    }
    [Fact]
    public void ReadBook_returns_the_tables_the_findings_and_the_source()
    {
        var text = BookTools.ReadBook(SamplePath("bench/bench.soro"));
        Assert.Contains("pivot 比較: 2 rows", text);
        Assert.Contains("SR401", text);
        Assert.Contains("```soro\n", text);
    }

    // The roots of a client are one more way a file is the user's to have written, where they are folders of this machine:
    // none of them, or none named, and what is asked of a file is the same as of a client with no roots (DESIGN.md §11.421).
    // (They were all that kept a file from being written, and a client that named none wrote anywhere: §11.380.)
    [Fact]
    public void Roots_that_are_no_folders_of_this_machine_are_none()
    {
        var root = TestDirs.New();
        Assert.Equal([root], WriteGuard.FoldersOf([new Uri(root).AbsoluteUri, "vscode-vfs://github/a/b"])!);
        Assert.Null(WriteGuard.FoldersOf(["vscode-vfs://github/a/b"]));
        Assert.Null(WriteGuard.FoldersOf([]));
    }

    // What a tool may write, with no roots at all (DESIGN.md §11.421): a new file anywhere, a file Soro wrote as it wrote
    // it anywhere, a file in the book's folder; any other file that is there, only when the user says so.
    [Fact]
    public void A_file_that_is_there_outside_the_books_folder_is_the_users_to_say()
    {
        WriteGuard.Forget();
        var dir = Folder(("book.soro", "value a = 1\n"), ("data.csv", "x\n1\n"));
        string book = Path.Combine(dir, "book.soro"), elsewhere = Folder(("theirs.csv", "x\n1\n"));
        string theirs = Path.Combine(elsewhere, "theirs.csv"), ours = Path.Combine(elsewhere, "ours.md");
        var guard = new WriteGuard(book, null, canAsk: false);
        Assert.Null(guard.Refuses(Path.Combine(elsewhere, "new.xlsx")));              // made new, anywhere
        Assert.Null(guard.Refuses(Path.Combine(elsewhere, "deeper", "new.xlsx")));
        Assert.Null(guard.Refuses(Path.Combine(dir, "data.csv")));                    // the book's folder
        Exported.Write(ours, stream => stream.WriteByte(1));
        Assert.Null(guard.Refuses(ours));                                             // Soro's own, as it wrote it
        Assert.Empty(guard.Asking);
        // Another's file: not written, and the answer says which, why, and what makes it writable.
        var said = guard.Refuses(theirs);
        // (Where the temporary folder is reached through a link, as on macOS, the answer says where the file is too.)
        string where = WriteGuard.WhereItIs(theirs) is var real && real != theirs ? $"{theirs} (which is {real}, through a link)" : theirs;
        Assert.StartsWith($"Not written: {where} is there already, outside the folder of the book ({dir})", said);
        Assert.Contains("this client gives Soro no way to ask them", said);
        Assert.Contains("What makes it writable: the file in the book's folder", said);
        Assert.Equal([theirs], guard.Asking);
        // Soro's own, changed since: another's now.
        File.WriteAllText(ours, "changed by hand, and longer");
        Assert.NotNull(guard.Refuses(ours));
        // Within the folders the client works in, nothing is asked.
        Assert.Null(new WriteGuard(book, [elsewhere], false).Refuses(theirs));
        // The user asked, and saying yes: that folder is written to from then on, and no other.
        var asking = new WriteGuard(book, null, canAsk: true);
        Assert.Contains("they have not been asked about this file", asking.Refuses(theirs));
        Assert.Contains(theirs, asking.Question("soro_editRows"));
        asking.Grant();
        Assert.Null(asking.Refuses(theirs));
        Assert.Null(new WriteGuard(book, null, false).Refuses(ours));
        Assert.NotNull(new WriteGuard(book, null, false).Refuses(Path.Combine(Folder(("other.csv", "x\n")), "other.csv")));
        WriteGuard.Forget();
        Assert.NotNull(new WriteGuard(book, null, false).Refuses(theirs));
    }

    // The folder of a page's pictures a link out of the book's folder (code review of 2026-12-22, 5): a picture is
    // where the link leads, and there it is as any file: Soro's own is written over, another's is the user's to say,
    // and nothing is taken away out there without it.
    [Fact]
    public void The_pictures_of_a_page_through_a_link_are_files_where_the_link_leads()
    {
        WriteGuard.Forget();
        const string text = "table items from \"items.csv\"\n  key id\n\nchart 値段 from items\n  kind bar\n  y price\n\npage findings\n  {{ 値段 }}\n";
        var dir = Folder(("book.soro", text), ("items.csv", ItemsCsv));
        string book = Path.Combine(dir, "book.soro"), elsewhere = TestDirs.New();
        Func<string, string?> refused = new WriteGuard(book, null, false).Refuses;
        Assert.StartsWith("Written:", BookTools.ExportTab(book, "findings", null, false, refused: refused));
        string files = Path.Combine(dir, "book-findings.files");
        Directory.Move(files, Path.Combine(elsewhere, "pictures"));
        string outside = Path.Combine(elsewhere, "pictures", "値段.png");
        Linked(files, Path.Combine(elsewhere, "pictures"));
        // (The picture out there, made otherwise: not Soro's.)
        File.WriteAllText(outside, "another's picture");
        var before = File.GetLastWriteTimeUtc(outside);
        string said = BookTools.ExportTab(book, "findings", null, true, refused: refused);
        Assert.StartsWith("Not written:", said);
        Assert.Contains("through a link", said);
        Assert.Equal(before, File.GetLastWriteTimeUtc(outside));
        // The chart taken out of the page: the page is written, and nothing is taken away out there.
        Exported.Write(Path.Combine(files, "古い.png"), stream => stream.WriteByte(1));
        File.WriteAllText(book, text.Replace("{{ 値段 }}", "body"));
        Assert.StartsWith("Written:", BookTools.ExportTab(book, "findings", null, true, refused: refused));
        Assert.True(File.Exists(Path.Combine(elsewhere, "pictures", "古い.png")));
    }

    // Code review of 2026-12-22, 12: a file saved was a new one, open to whoever its folder says.
    [Fact]
    public void A_file_saved_is_still_only_for_those_it_was_for()
    {
        var dir = Folder(("items.csv", ItemsCsv));
        string csv = Path.Combine(dir, "items.csv");
        string Rights()
        {
            if (!OperatingSystem.IsWindows()) return File.GetUnixFileMode(csv).ToString();
            var had = new FileInfo(csv).GetAccessControl(System.Security.AccessControl.AccessControlSections.Access);
            return had.GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.Access);
        }
        if (OperatingSystem.IsWindows())
        {
            var own = new System.Security.AccessControl.FileSecurity();
            own.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            own.AddAccessRule(new(System.Security.Principal.WindowsIdentity.GetCurrent().User!, System.Security.AccessControl.FileSystemRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
            new FileInfo(csv).SetAccessControl(own);
        }
        else File.SetUnixFileMode(csv, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        string before = Rights();
        var store = CsvStore.Open(csv);
        Assert.True(store.Table([new TableOp(csv, TableOp.Set) { Row = 0, Field = 1, Value = "777" }]).Ok);
        store.Save();
        store.Close();
        Assert.Contains("777", File.ReadAllText(csv));
        Assert.Equal(before, Rights());
    }

    // Code review of 2026-12-22, 6: `Data.csv` and `data.csv` are two files on Linux, and the change of one went to the other.
    [Fact]
    public void Two_files_whose_names_differ_only_in_capitals_are_two_where_the_system_says_so()
    {
        if (!OperatingSystem.IsLinux()) return;
        var dir = Folder(("Data.csv", "id,v\na,1\n"), ("data.csv", "id,v\nb,2\n"));
        var (done, message) = RowEditor.Apply("table t from \"*.csv\"\n  key id\n  col v : int\n", dir, "t", [new RowOp("set", "a", "v", "5"), new RowOp("set", "b", "v", "6")]);
        Assert.True(done, message);
        Assert.Equal("id,v\na,5\n", File.ReadAllText(Path.Combine(dir, "Data.csv")));
        Assert.Equal("id,v\nb,6\n", File.ReadAllText(Path.Combine(dir, "data.csv")));
    }
}
