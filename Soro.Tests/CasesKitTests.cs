namespace Soro.Tests;

/// <summary>
/// The support cases with known answers, read a second time (Soro-Lab kits/cases, 2026-12-26; DESIGN.md §11.471): a key
/// some lines alone hold is shown of lines written KEY=value, which are read by a format; a day written its own way in
/// a format; `hour(time)` told how it is written.
/// </summary>
public class CasesKitTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    // 300 lines of one kind, six of them with a key at their end, and one line of another kind after the first 200.
    static string Server()
    {
        var dir = TestDirs.New();
        var at = new DateTime(2026, 12, 14, 0, 0, 8);
        var lines = Enumerable.Range(1, 300).Select(i =>
            i == 250 ? $"ts={at.AddSeconds(i):yyyy-MM-dd'T'HH:mm:ss.fff}Z level=warn event=backup.slow elapsed=1840s"
            : $"ts={at.AddSeconds(i):yyyy-MM-dd'T'HH:mm:ss.fff}Z level=info event=job.accepted job=J{3100400 + i} terminal=ST{i % 12 + 1:00}-T{i % 5 + 1} template=STD"
                + (i % 50 == 7 ? $" reprint_of=J{3100400 + i - 3}" : ""));
        File.WriteAllText(Path.Combine(dir, "server.log"), string.Join("\n", lines) + "\n");
        return dir;
    }

    [Fact]
    public void A_key_some_lines_alone_hold_is_shown_of_lines_written_as_keys_and_values()
    {
        string dir = Server();
        string said = Lf(Inspector.Describe(Path.Combine(dir, "server.log")));
        // The lines are read as they are written: the keys every line begins with, not those of the first lines alone
        // (line 250 has no `job=`, and a format with it would put that line on the row above).
        Assert.Contains("is a text whose lines are written KEY=value", said);
        Assert.Contains("  format \"ts={time:datetime} level={level:level} event={event} {message}\"\n", said);
        Assert.Contains("  // keys some lines alone hold, each a column by `find message \"KEY={NAME}\"`: job ×299, terminal ×299, template ×299, reprint_of ×6, elapsed ×1", said);
        Assert.Contains("time: datetime (2026-12-14 00:00:09)", said);
        // And every key, with how many lines hold it and where the first is.
        Assert.Contains("Keys written KEY=value (300 of all 300 lines hold one", said);
        Assert.Matches(@"\n +300  ts +line 1: ts=2026-12-14T00:00:09\.000Z\n", said);
        Assert.Matches(@"\n +6  reprint_of +line 7: reprint_of=J3100404\n", said);
        Assert.Matches(@"\n +1  elapsed +line 250: elapsed=1840s\n", said);

        // The start reads every line, and the key is a column by the `find` it names.
        var wb = new Workbook(Lf("""
            table server from "server.log"
              format "ts={time:datetime} level={level:level} event={event} {message}"
              find message "reprint_of={original}"

            """), dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("300", wb.Query("count(server)"));
        Assert.Contains("6", wb.Query("count(server where original is not empty)"));
        Assert.Contains("backup.slow", wb.Query("first(server where level = \"Warn\").event"));

        // The folder's book has the table, with the keys under it: it was a text "no way to read was found for".
        string folder = Lf(Inspector.Describe(dir));
        Assert.Contains("  format \"ts={time:datetime} level={level:level} event={event} {message}\"\n  // keys some lines alone hold", folder);
    }

    [Fact]
    public void Lines_that_hold_a_key_here_and_there_are_told_no_keys()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), string.Join("\n", Enumerable.Range(1, 40).Select(i => $"2026-12-14 10:00:{i:00} INFO step {i} done" + (i == 9 ? " retries=2" : ""))) + "\n");
        string said = Inspector.Describe(Path.Combine(dir, "app.log"));
        Assert.DoesNotContain("Keys written KEY=value", said);
        Assert.DoesNotContain("KEY=value", said);
    }

    [Fact]
    public void A_day_written_its_own_way_is_read_by_a_format_as_a_columns_type_reads_it()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "run-20261205.log"), "05.12.2026 22:00:01 start, due on 07/12/2026\n05.12.2026 22:10:00 end\n");
        File.WriteAllText(Path.Combine(dir, "run-20261206.log"), "06.12.2026 22:00:02 start\n");
        // In the name of a file, on a line, in what a `find` finds, in a group of a pattern, and by find().
        var wb = new Workbook(Lf("""
            table runs from "run-*.log"
              filename "run-{night:date yyyyMMdd}.log"
              format "{day:date dd.MM.yyyy} {clock:time} {message}"
              find message "due on {due:date dd/MM/yyyy}"
              col found = find(message, "due on {:date dd/MM/yyyy}")

            table again from "run-*.log"
              pattern "^(?<day:date dd.MM.yyyy>\S+) (?<message>.*)$"

            """), dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("2026-12-05", wb.Query("first(runs).night"));
        Assert.Contains("2026-12-06", wb.Query("last(runs).night"));
        Assert.Contains("2026-12-05", wb.Query("first(runs).day"));
        Assert.Contains("2026-12-07", wb.Query("first(runs).due"));
        Assert.Contains("2026-12-07", wb.Query("first(runs).found"));
        Assert.Contains("2026-12-06", wb.Query("last(again).day"));
        // They are days: one has its year, and days between two of them are counted.
        Assert.Contains("2026", wb.Query("first(runs).night.year"));
        Assert.Contains("2", wb.Query("first(runs).due - first(runs).day"));
        Assert.Contains("1", wb.Query("count(runs where night = day and day = 2026-12-06)"));

        // A way no day is written by is said where it is written.
        var wrong = new Workbook(Lf("table runs from \"run-*.log\"\n  format \"{day:date n} {message}\"\n"), dir);
        Assert.Contains(wrong.Diagnostics, d => d.Severity == Severity.Error);
    }

    [Fact]
    public void A_subset_by_the_name_of_a_column_is_told_so_once()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), "2026-12-14 10:00:01 item sku=A qty=1\n2026-12-14 10:00:02 sent items=1\n2026-12-14 10:00:03 item sku=B qty=2\n");
        var wb = new Workbook(Lf("""
            table st from "app.log"
              format "{time:datetime} {kind} {message}"
              find message "items={items:int}"
              subset items where kind = "item"

            """), dir);
        var said = wb.Diagnostics.Where(d => d.Severity == Severity.Error).ToList();
        Assert.Contains(said, d => d.Code == "SR204" && d.Message.Contains("'items' is a column of 'st' already (`find message \"items={items:int}\"`): a subset is named as a column is, and needs a name of its own (`subset itemsRows where …`)"));
        // (It was "a formula needs a new name", and of the subset's rows "`where items` must come to true or false".)
        Assert.DoesNotContain(said, d => d.Message.Contains("a formula"));
        Assert.DoesNotContain(said, d => d.Code == "SR233");
        // A formula by the name of a column is told as it was.
        var col = new Workbook(Lf("table st from \"app.log\"\n  format \"{time:datetime} {kind} {message}\"\n  col kind = upper(message)\n"), dir);
        Assert.Contains(col.Diagnostics, d => d.Code == "SR204" && d.Message.Contains("a formula needs a new name"));
    }

    [Fact]
    public void Several_questions_are_asked_at_once_with_a_semicolon_between_them()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), "2026-12-14 10:00:01 INFO one; two\n2026-12-14 11:30:00 WARN three\n2026-12-14 11:31:00 INFO four\n");
        var wb = new Workbook("table logs from \"app.log\"\n  format \"{time:datetime} {level:level} {message}\"\n", dir);
        string said = Lf(wb.Query("logs show n = count() by level; logs show time, message where level = \"Warn\"; count(logs where message has \"one; two\")"));
        // Each under what was asked, in the order asked; a `;` in quotes is of its text.
        int first = said.IndexOf("logs show n = count() by level — 2 groups", StringComparison.Ordinal), second = said.IndexOf("logs show time, message where level = \"Warn\"\n", StringComparison.Ordinal);
        Assert.True(first >= 0 && second > first, said);
        Assert.Contains("three", said[second..]);
        Assert.DoesNotContain("three", said[first..second]);
        Assert.Contains("count(logs where message has \"one; two\")\n  => 1", said);
        // One that cannot be read is said under itself, and the others are answered.
        string mixed = Lf(wb.Query("count(logs); logs sort time asc"));
        Assert.Contains("count(logs)\n  => 3", mixed);
        Assert.Contains("1 of the 2 asked is not answered", mixed);
        Assert.Contains("logs sort time asc\n  not answered: ", mixed);
        // Two with a comma between are told of the `;`.
        Assert.Contains("with a `;` between them", wb.Query("logs show time where level = \"Warn\", logs show message top 1"));
        // Before the files are read: refused when none of them reads, let through when one does.
        Assert.NotNull(Workbook.Unreadable("logs sort time asc; logs marked 5"));
        Assert.Null(Workbook.Unreadable("count(logs); logs sort time asc"));
    }

    [Fact]
    public void The_hour_of_a_time_written_as_a_function_is_told_how_it_is_written()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), "2026-12-14 10:00:01 one\n2026-12-14 11:30:00 two\n");
        const string book = "table logs from \"app.log\"\n  format \"{time:datetime} {message}\"\n";
        var wb = new Workbook(book + "  col h = hour(time)\n", dir);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR216" && d.Message.Contains("a time's hour is written after a point: time.hour (0 to 23); the hour it falls in, with its day, is floor(time, 1h)"));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Message.Contains("unknown function"));
        // To a question too, and both ways it names are read.
        var read = new Workbook(book, dir);
        Assert.Contains("a time's hour is written after a point: time.hour", read.Query("logs show n = count() by h = hour(time)"));
        Assert.Contains("a time's weekday is written after a point: time.weekday", read.Query("logs show n = count() by d = weekday(time)"));
        Assert.Contains("11", read.Query("last(logs).time.hour"));
        Assert.Contains("2026-12-14 11:00", read.Query("logs show n = count() by h = floor(time, 1h)"));
    }
}
