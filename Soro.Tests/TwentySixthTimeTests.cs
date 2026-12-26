using System.Text;

namespace Soro.Tests;

/// <summary>What the 26th trial reported (Soro-Lab r26, DESIGN.md §11.149): the first of logs that were not UiPath's, fifty-two files of four ways of writing.</summary>
public class TwentySixthTimeTests
{
    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return dir;
    }

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)))];

    const string Overlay = "Sun Dec 13 06:50:37 2026 UTC - Current process: javaw.exe\nSun Dec 13 06:50:39 2026 UTC - hooked\n";
    const string Game = "[2026-12-13 15:50:38] adding PID 1\n[2026-12-13 15:50:40] no longer tracking PID 1, exit code 1\n";
    const string Browser = "[376:262:1213/155038.444:WARNING:chrome_main.cc(748)] This is Chrome\n  more of it\n[376:262:1213/155038.546:VERBOSE1:video.cc(91)] throttling\n[376:262:1213/155039.000:ERROR:update.cc(265)] Failed opening key\n";

    [Fact]
    public void A_time_written_its_own_way_has_its_zone_after_it_and_a_format_that_cannot_be_read_is_one_finding()
    {
        var dir = Dir(("overlay.txt", Overlay));
        // (Refused, with the words that say to write it so.)
        var wb = new Workbook("table ov from \"overlay.txt\"\n  format \"{_} {time:datetime MMM d HH:mm:ss yyyy} - {message}\"\n", dir);
        NoErrors(wb);
        Assert.Equal(["2026-12-13 06:50:37", "2026-12-13 06:50:39"], Column(wb, "ov", "time"));
        Assert.Equal("Current process: javaw.exe", Column(wb, "ov", "message")[0]);
        // A format that cannot be read: said, once. (The file was read as fields then, a finding for each line of it.)
        var bad = new Workbook("table ov from \"overlay.txt\"\n  format \"{time:datetime} {time:int} {message}\"\n", dir);
        var said = Assert.Single(bad.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("SR110", said.Code);
        Assert.Equal(0, bad.FindTable("ov")!.RowCount);
    }

    [Fact]
    public void Sources_written_in_zones_of_their_own_are_put_in_one_zone_when_each_is_known()
    {
        var dir = Dir(("overlay.txt", Overlay), ("game.txt", Game));
        const string tables = "table ov from \"overlay.txt\"\n  format \"{_} {time:datetime MMM d HH:mm:ss yyyy} - {message}\"\ntable gp from \"game.txt\"\n  written +09:00\n  format \"[{time:datetime}] {message}\"\n";
        // (Two logs of one machine, one in UTC: put together by `+ 9h` written by hand, and told to say a zone they had said.)
        var wb = new Workbook(tables + "table all from ov, gp\n  zone +09:00\n  col 元 = source()\n  col time\n  col message\n  sort time\n", dir);
        NoErrors(wb);
        // (Of the table of both, nothing to say: its times are in one zone. Of the two tables by themselves, held against
        // each other they are nine hours apart, and the book says no zone: said once, with the zone a table of it says.)
        Assert.Contains("under `book`: zone +09:00", Assert.Single(wb.Diagnostics, d => d.Code == "SR228").Message);
        Assert.DoesNotContain(new Workbook("book\n  zone +09:00\n" + tables, dir).Diagnostics, d => d.Code == "SR228");
        Assert.Equal(["ov", "gp", "ov", "gp"], Column(wb, "all", "元"));
        Assert.Equal(["2026-12-13 15:50:37", "2026-12-13 15:50:38", "2026-12-13 15:50:39", "2026-12-13 15:50:40"], Column(wb, "all", "time"));
        // Where each is read, its time is as it is written.
        Assert.Equal("2026-12-13 06:50:37", Column(wb, "ov", "time")[0]);
        // Without a zone of its own, the table's is that of its first source.
        var first = new Workbook(tables + "table all from ov, gp\n  col 元 = source()\n  col time\n  sort time\n", dir);
        Assert.Equal(["2026-12-13 06:50:37", "2026-12-13 06:50:38", "2026-12-13 06:50:39", "2026-12-13 06:50:40"], Column(first, "all", "time"));
        // A source whose zone is not known is not moved, and is told, as before.
        var unknown = new Workbook(tables.Replace("  written +09:00\n", "") + "table all from ov, gp\n  col time\n  sort time\n", dir);
        Assert.Contains(unknown.Diagnostics, d => d.Code == "SR228");
        Assert.Equal("2026-12-13 06:50:37", Column(unknown, "all", "time")[0]);
    }

    [Fact]
    public void All_the_files_a_pattern_finds_but_for_some_are_one_table()
    {
        var dir = Dir(("a_log.txt", "[2026-12-13 10:00:00] a1\n"), ("b_log.txt", "[2026-12-13 10:00:01] b1\n"), ("cef_log.txt", Browser), ("cef_log.previous.txt", Browser), ("run.txt", "x\n"));
        // (Forty-five tables of one format were written, a file each, and their names put in a row for the table of them all.)
        var wb = new Workbook("table logs from \"*.txt\" except \"cef_log*\", \"run.txt\"\n  format \"[{time:datetime}] {message}\"\n  col 元 = stem()\n", dir);
        NoErrors(wb);
        Assert.Equal(["a_log", "b_log"], Column(wb, "logs", "元"));
        // What `except` lacks is said with how it is written.
        string Said(string head) => string.Join(" | ", new Workbook(head + "\n  format \"[{time:datetime}] {message}\"\n", dir).Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));
        Assert.Contains("`except` leaves out some of the files a pattern finds", Said("table logs from \"a_log.txt\" except \"b*\""));
        Assert.Contains("after `except`, the files left out", Said("table logs from \"*.txt\" except \"\""));
    }

    [Fact]
    public void A_folder_of_many_names_written_alike_is_one_table_and_what_is_not_read_is_no_table()
    {
        var files = Enumerable.Range(0, 8).Select(i => ($"part{(char)('a' + i)}_log.txt", $"[2026-12-13 10:00:0{i}] line of {i}\n[2026-12-13 10:01:0{i}] another\n"))
            .Append(("cef_log.txt", Browser)).Append(("cef_log.previous.txt", Browser)).Append(("overlay_r.txt", Overlay)).Append(("overlay_ui.txt", Overlay))
            // (Half its lines begin with a level, the others with any word: no level is read of it.)
            .Append(("ui.txt", "[2026-12-13 10:00:00] Client version: 1\n[2026-12-13 10:00:01] Warning: stalled\n[2026-12-13 10:00:02] Warning: stalled\n[2026-12-13 10:00:03] Startup done\n")).ToArray();
        var said = Inspector.Describe(Dir(files)).Replace("\r\n", "\n");
        Assert.Contains("3 kind(s) a table reads", said.Split('\n')[0]);
        Assert.Contains("with no error", said);
        // One table of the nine written alike, by what their names have alike or by their ending and what is left out.
        // (What another table of the draft reads, by that table's name: whatever files it comes to read. §11.296.)
        Assert.Matches("table \\w+ from \"\\*\\.txt\" except (cef, overlay|overlay, cef)\n  format \"\\[\\{time:datetime\\}\\] \\{message\\}\"\n", said);
        // A browser's log, and a time with the day of the week before it and its zone after: read by their formats.
        Assert.Contains("table cef from \"cef_log*.txt\"\n  format \"[{pid}:{tid}:{time:datetime MMdd/HHmmss.fff}:{level}:{writer}] {message}\"\n", said);
        Assert.Contains("table overlay from \"overlay_*.txt\"\n  format \"{time:datetime ddd MMM d HH:mm:ss yyyy} - {message}\"\n", said);
        // The table of them all: which file of the many, a column some have not as one line, a level made of a word.
        Assert.Contains("  col source = source()\n    ", said);
        // (By the log it is of: `.previous` of the same, one writer. §11.297.)
        Assert.Contains(" = series()\n", said);
        Assert.Contains("  col level?\n    of cef = level(level)\n", said);
        Assert.DoesNotContain(" is empty", said);
    }

    [Fact]
    public void A_book_of_files_is_told_of_its_page_when_it_is_written()
    {
        // (A book of tables alone left what was found in a conversation that ends.)
        var dir = Dir(("game.txt", Game));
        const string table = "table gp from \"game.txt\"\n  format \"[{time:datetime}] {message}\"\n";
        const string page = "page findings\n  Rows: {{ count(gp) }}\n";
        var none = BookWriter.Propose(Path.Combine(dir, "a.soro"), table, null);
        Assert.Contains("No page yet. Before you reply with what you found, write it as a `page` of the book (the first tab of its preview, wherever in the book it is written)", none.Message);
        // (A page is among the first tabs wherever it is written: one written after its tables is told nothing. §11.288.)
        var late = BookWriter.Propose(Path.Combine(dir, "b.soro"), table + page, null);
        Assert.DoesNotContain("The page", late.Message);
        Assert.DoesNotContain("No page", late.Message);
        var first = BookWriter.Propose(Path.Combine(dir, "c.soro"), page + table, null);
        Assert.DoesNotContain("page", first.Message.Split("\n\n").FirstOrDefault(p => p.StartsWith("The page", StringComparison.Ordinal) || p.StartsWith("No page", StringComparison.Ordinal)) ?? "");
        // A book of no file is not told.
        Assert.DoesNotContain("No page yet", BookWriter.Propose(Path.Combine(dir, "d.soro"), "value a = 1\n", null).Message);
    }

    [Fact]
    public void A_few_broken_bytes_do_not_make_a_file_another_encoding_and_an_aggregate_takes_rows_in_brackets()
    {
        // (The title of a window cut in the middle of a character: one broken byte among five characters of Japanese, and
        // the whole log was read as Shift_JIS.)
        var dir = TestDirs.New();
        var cut = Encoding.UTF8.GetBytes("[2026-12-13 10:00:00] Tab 'Steam パ");
        var bytes = cut[..^1].Concat(Encoding.UTF8.GetBytes("': slow\n[2026-12-13 10:00:01] endedしました\n[2026-12-13 10:00:02] plain\n")).ToArray();
        File.WriteAllBytes(Path.Combine(dir, "web.txt"), bytes);
        var wb = new Workbook("table w from \"web.txt\"\n  format \"[{time:datetime}] {message}\"\n  col 語 = match(message, \"^(\\S+)\")\npivot 語別 from w\n  rows 頭 = left(message, 3)\n  where 頭 != \"pla\"\n  col n = count()\n", dir);
        NoErrors(wb);
        Assert.Equal("endedしました", Column(wb, "w", "message")[1]);
        Assert.Contains("=> 1", wb.Query("count(w where message has \"Steam\")"));
        // An aggregate of the rows a condition keeps: its own `where`, after the column. In brackets, as `around` takes its
        // moments, it was read the same until DESIGN.md §11.363, and is refused with the way it is written.
        Assert.Contains("=> 2026-12-13 10:00:01", wb.Query("min(w.time where message has \"ended\")"));
        Assert.Contains("min(w.time where message has \"ended\")", wb.Query("min((w where message has \"ended\").time)"));
        Assert.Contains("=> 1", wb.Query("count(w.time where 語 != \"plain\" and message has \"slow\")"));
        Assert.Contains("min(w where message has \"ended\")", wb.Query("min((w where message has \"ended\"))"));
        // What a pivot's `rows` names with a formula is read by its `where`: the formula is written once.
        Assert.Equal(2, wb.FindTable("語別")!.RowCount);
    }

    [Fact]
    public void A_time_written_with_a_zone_is_moved_to_the_zone_the_book_or_the_table_says()
    {
        // (One line with `Z` and one with no zone: with a zone said, the one is moved to it and the other is of it.
        // It was "more than one zone", and stayed so whatever was said. DESIGN.md §11.178.)
        var dir = Dir(("b.log", "2026-12-13T10:00:00Z [INFO] b\n2026-12-13 10:00:01 [INFO] c\n"));
        var wb = new Workbook("book\n  zone local\ntable b from \"b.log\"\n  format \"{time:datetime} [{level}] {message}\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR228");
        var here = TimeZoneInfo.ConvertTimeFromUtc(new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc), TimeZoneInfo.Local);
        Assert.Equal([Workbook.DateTimeText(here), "2026-12-13 10:00:01"], Column(wb, "b", "time"));
        var under = new Workbook("book\n  zone +03:00\ntable b from \"b.log\"\n  format \"{time:datetime} [{level}] {message}\"\n", dir);
        Assert.DoesNotContain(under.Diagnostics, d => d.Code == "SR228");
        Assert.Equal(["2026-12-13 13:00:00", "2026-12-13 10:00:01"], Column(under, "b", "time"));
        // (Written by another clock than the book tells by: those without a zone are moved too.)
        var written = new Workbook("book\n  zone +03:00\ntable b from \"b.log\"\n  written +01:00\n  format \"{time:datetime} [{level}] {message}\"\n", dir);
        Assert.Equal(["2026-12-13 13:00:00", "2026-12-13 12:00:01"], Column(written, "b", "time"));
        // (`written` alone, beside a time that writes its zone: by which clock they are told is not said.)
        var alone = new Workbook("table b from \"b.log\"\n  written +03:00\n  format \"{time:datetime} [{level}] {message}\"\n", dir);
        Assert.Contains(alone.Diagnostics, d => d.Code == "SR228" && d.Severity == Severity.Error && d.Message.Contains("Say it under `book`: zone +03:00"));
        // (No zone said: as each clock shows it, and said.)
        var none = new Workbook("table b from \"b.log\"\n  format \"{time:datetime} [{level}] {message}\"\n", dir);
        Assert.Contains("those written with another are moved to it", Assert.Single(none.Diagnostics, d => d.Code == "SR228").Message);
        Assert.Equal(["2026-12-13 10:00:00", "2026-12-13 10:00:01"], Column(none, "b", "time"));
    }
}