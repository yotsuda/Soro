using System.Text;

namespace Soro.Tests;

/// <summary>
/// Logs written otherwise than the ones Soro was tried on (DESIGN.md §11.148): a mark after the time, a time written its
/// own way, a level with no time. Asked whether the tool had become one of a single product's logs, it had: what tells
/// how a line is read knew three ways lines begin.
/// </summary>
public class OtherLogsTests
{
    static string File_(string name, string text)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return Path.Combine(dir, name);
    }

    // The table the description of a file gives, read: its format line, and the book of it.
    static (string Format, Workbook Book) Read(string path)
    {
        var said = Inspector.Describe(path).Replace("\r\n", "\n");
        var format = said.Split('\n').FirstOrDefault(l => l.StartsWith("  format ", StringComparison.Ordinal)) ?? said;
        var wb = new Workbook($"table t from \"{Path.GetFileName(path)}\"\n{format}\n", Path.GetDirectoryName(path)!);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), format + "\n" + string.Join("\n", wb.Diagnostics.Select(d => d.Message)));
        return (format.Trim(), wb);
    }

    static string Cell(Workbook wb, int row, string column) => wb.Format(wb.GetCell(wb.FindTable("t")!, row, wb.FindTable("t")!.Find(column)!));

    [Fact]
    public void A_mark_after_the_time_and_a_level_without_brackets()
    {
        // (As Windows' servicing logs are written.)
        var (format, wb) = Read(File_("dism.log", "2026-09-11 09:32:15, Info                  DISM   PID=2196 Scratch directory set\n2026-09-11 09:32:16, Warning               DISM   Failed to archive\n  continuing\n2026-09-11 09:32:17, Error                 CBS    gone\n"));
        Assert.Equal("format \"{time:datetime}, {level:level} {message}\"", format);
        Assert.Equal(3, wb.FindTable("t")!.RowCount);
        Assert.Equal(("2026-09-11 09:32:16", "Warn"), (Cell(wb, 1, "time"), Cell(wb, 1, "level")));
        Assert.StartsWith("DISM   Failed to archive", Cell(wb, 1, "message"));
    }

    [Fact]
    public void A_time_written_its_own_way_is_read_by_how_it_is_written()
    {
        // The month before the day, and thousandths after a colon.
        var (format, wb) = Read(File_("NetSetup.LOG", "09/11/2026 09:16:23:842 NetpDoDomainJoin\n09/11/2026 09:16:23:850 \tOS Version: 10.0\n09/12/2026 10:00:00:001 done\n"));
        Assert.Equal("format \"{time:datetime MM/dd/yyyy HH:mm:ss:fff} {message}\"", format);
        Assert.Equal(["2026-09-11 09:16:23.842", "2026-09-11 09:16:23.850", "2026-09-12 10:00:00.001"], Enumerable.Range(0, 3).Select(r => Cell(wb, r, "time")));
        Assert.Contains("=> 0:00:00.008", wb.Query("t[\"NetSetup.LOG:2\"].time - first(t).time"));
        // The day before the month, told by a day over 12; a level in brackets after it.
        var (day, dayFirst) = Read(File_("app.log", "25/12/2026 10:00:00 [INFO] a\n26/12/2026 10:00:01 [ERROR] b\n"));
        Assert.Equal("format \"{time:datetime dd/MM/yyyy HH:mm:ss} [{level:level}] {message}\"", day);
        Assert.Equal(("2026-12-26 10:00:01", "Error", "b"), (Cell(dayFirst, 1, "time"), Cell(dayFirst, 1, "level"), Cell(dayFirst, 1, "message")));
        // A syslog's: no year. Of the year the file was written in.
        var path = File_("messages", "Dec 12 10:00:00 host sshd[123]: Accepted\nDec 13 10:00:05 host sshd[123]: Closed\nDec  3 09:00:00 host cron[9]: ran\n");
        File.SetLastWriteTime(path, new DateTime(2026, 12, 20));
        var (sys, syslog) = Read(path);
        Assert.Equal("format \"{time:datetime MMM d HH:mm:ss} {message}\"", sys);
        Assert.Equal(["2026-12-12 10:00:00", "2026-12-13 10:00:05", "2026-12-03 09:00:00"], Enumerable.Range(0, 3).Select(r => Cell(syslog, r, "time")));
        Assert.Equal("host sshd[123]: Closed", Cell(syslog, 1, "message"));
        // By hand, any way a time is written, with its zone; a way that is none is said.
        var web = File_("access.log", "[13/Dec/2026:10:00:00 +0900] GET /a 200\n[13/Dec/2026:10:00:02 +0900] GET /b 500\n");
        var book = new Workbook("table t from \"access.log\"\n  format \"[{time:datetime dd/MMM/yyyy:HH:mm:ss zzz}] {方式} {道} {状態:int}\"\n", Path.GetDirectoryName(web)!);
        Assert.True(book.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", book.Diagnostics.Select(d => d.Message)));
        Assert.Equal(("2026-12-13 10:00:02", "500"), (Cell(book, 1, "time"), Cell(book, 1, "状態")));
        Assert.Contains(new Workbook("table t from \"access.log\"\n  format \"{time:datetime %Q} {message}\"\n", Path.GetDirectoryName(web)!).Diagnostics, d => d.Severity == Severity.Error);
    }

    [Fact]
    public void A_level_with_no_time_is_read_and_said_to_have_none()
    {
        // (As a package manager's log is written: a number, a level of its own words, what it says.)
        var path = File_("debug-0.log", "0 verbose cli node npm\n1 info using npm@11\n2 info using node@v24\n3 silly config load\n4 verbose title npm ci\n5 error code E404\n6 info ok\n7 http fetch GET 200\n");
        var said = Inspector.Describe(path);
        Assert.Contains("the lines have no time", said);
        var (format, wb) = Read(path);
        Assert.Equal("format \"{num:int} {level:level} {message}\"", format);
        Assert.Equal(8, wb.FindTable("t")!.RowCount);
        Assert.Equal(("5", "Error", "code E404"), (Cell(wb, 5, "num"), Cell(wb, 5, "level"), Cell(wb, 5, "message")));
        // A text that is no log is none still.
        Assert.DoesNotContain("  format ", Inspector.Describe(File_("notes.txt", "Shopping list\nmilk and eggs\nbread\nCall the bank about the card\n")));
    }

    [Fact]
    public void A_year_of_two_figures_and_tags_in_brackets_straight_after_the_time()
    {
        // (As a browser's updater writes: the time in brackets, then who and which thread, then what it says, all in brackets.)
        var path = File_("Updater.log", "[12/03/26 06:52:01.849][Updater:core][21624:18164][Config::Load][not managed]\n[12/03/26 06:52:01.851][Updater:core][21624:18164][Policy::set][Group Policy]\n[12/03/26 06:52:02.001][Updater:ps][300:4][done]\n");
        var (format, wb) = Read(path);
        Assert.Equal("format \"[{time:datetime MM/dd/yy HH:mm:ss.fff}][{tag2}][{tag3}]{message}\"", format);
        Assert.Equal(("2026-12-03 06:52:01.851", "Updater:core", "21624:18164", "[Policy::set][Group Policy]"), (Cell(wb, 1, "time"), Cell(wb, 1, "tag2"), Cell(wb, 1, "tag3"), Cell(wb, 1, "message")));
        // The same file under the name it is kept by when a new one is begun: a log, not rows of fields.
        File.Copy(path, path + ".bak");
        Assert.Contains("  format \"[{time:datetime MM/dd/yy HH:mm:ss.fff}]", Inspector.Describe(path + ".bak"));
        // A file of fields that begins with a time is a file of fields.
        Assert.DoesNotContain("  format ", Inspector.Describe(File_("rows.csv", "when,what,n\n2026-12-01 10:00:00, a, 1\n2026-12-01 10:00:01, b, 2\n")));
    }

    [Fact]
    public void A_folder_is_looked_at_for_its_data_and_its_logs_not_for_what_stands_beside_them()
    {
        // (A folder of 1,598 files, eight of them logs, came back as 736 kinds of table: every `.inf` one.)
        var dir = TestDirs.New();
        for (int i = 0; i < 30; i++) File.WriteAllText(Path.Combine(dir, $"driver{i}x.inf"), "[Version]\nSignature=\"$WINDOWS NT$\"\nClass=System\n");
        File.WriteAllText(Path.Combine(dir, "settings.ini"), "[a]\nb=1\n");
        File.WriteAllText(Path.Combine(dir, "app.log"), "[12/03/26 06:52:01.849][Updater:core][1:2][a]\n[12/03/26 06:52:02.849][Updater:core][1:2][b]\n");
        File.WriteAllText(Path.Combine(dir, "app.log.bak"), "[12/02/26 06:52:01.849][Updater:core][1:2][c]\n[12/02/26 06:52:02.849][Updater:core][1:2][d]\n");
        // A log whose lines begin with no time: named, and no table of the book.
        File.WriteAllText(Path.Combine(dir, "setup.log"), "[Device Install Log]\n     OS Version = 10.0\n>>>  Section start 2026/11/17 02:29:59.937\n     sto: Image State = Specialized\n     sto: done\n");
        var said = Inspector.Describe(dir).Replace("\r\n", "\n");
        Assert.Contains("34 files", said.Split('\n')[0]);
        Assert.Contains("1 kind(s) a table reads", said.Split('\n')[0]);
        Assert.Contains("  app: 2 files", said);
        Assert.Contains("(app.log*)", said);
        Assert.Contains("Not looked at (31), by their endings no data and no log: .inf ×30, .ini ×1.", said);
        Assert.Contains("left out of the book (1): setup.log.", said);
        Assert.Contains("with no error", said);
        Assert.Contains("table app from \"app.log*\"\n  format \"[{time:datetime MM/dd/yy HH:mm:ss.fff}][{tag2}][{tag3}]{message}\"\n", said);
    }
}