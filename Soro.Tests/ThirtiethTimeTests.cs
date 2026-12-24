using System.Text;

namespace Soro.Tests;

/// <summary>What the 30th trial reported (Soro-Lab r30, DESIGN.md §11.156): the same log of sections, read from the draft of its folder.</summary>
public class ThirtiethTimeTests
{
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Trim())];
    static string Asked(Workbook wb, string book, string question) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    static string Section(string title, string status, string inside = "") =>
        $">>>  [{title}]\n>>>  Section start 2026/09/11 10:25:40.800\n     dvs: checking\n{inside}<<<  Section end 2026/09/11 10:25:41.826\n<<<  [Exit status: {status}]\n\n";

    // Sections of a log written in turn, its day in the names of the older files; only one of the files has a failure
    // with its code, and only one a line of `!!!`.
    static string Folder()
    {
        var dir = TestDirs.New();
        void Put(string name, string text) => File.WriteAllText(Path.Combine(dir, name), "[Device Install Log]\n\n" + text, new UTF8Encoding(false));
        Put("setupapi.dev.20260911_102534.log", string.Concat(Enumerable.Range(0, 5).Select(i => Section($"Device Install (DiInstallDriver) - pci\\ven_8086&dev_7d{i}7", "SUCCESS"))));
        Put("setupapi.dev.log", string.Concat(Enumerable.Range(0, 5).Select(i => Section($"Delete Device - usb\\{i}", i == 2 ? "FAILURE(0x00000103)" : "SUCCESS"))));
        Put("setupapi.app.log", string.Concat(Enumerable.Range(0, 5).Select(i => Section($"Build Driver List - x{i}", "SUCCESS",
            i == 1 ? "     dvi:   DEV_7D67 is fine\n!!!  dvi:   DEV_1111: CM_PROB_FAILED_START\n!!!  dvi: again\n!!!  dvi: three\n!!!  dvi: four\n" : i == 3 ? "     dvi:   DEV_7D67: CM_PROB_FAILED_START\n" : ""))));
        return dir;
    }

    [Fact]
    public void The_draft_of_a_folder_of_sections_is_one_table_with_what_any_of_its_files_shows()
    {
        var dir = Folder();
        var said = Inspector.Describe(dir).Replace("\r\n", "\n");
        // (A code only some files write, a mark only some lines begin with: three tables of one way of writing, the
        // largest without its codes.)
        Assert.Contains("1 kind(s) a table reads", said.Split('\n')[0]);
        string book = said[(said.IndexOf("```soro\n", StringComparison.Ordinal) + 8)..said.LastIndexOf("```", StringComparison.Ordinal)];
        Assert.Contains("  find \"<<<  [Exit status: {state:word}({code})?\"\n", book);
        Assert.Contains("  col series = series()\n", book);
        Assert.Contains("  col marks = matchCount(message, \"^!!!\")", book);
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        var t = wb.Tables.First(x => x.Decl.Sections.Length > 0);
        Assert.Equal(15, t.RowCount);
        // A log written in turn is one writer; the code is read where a file writes it; the lines of a mark are counted.
        Assert.Equal(["setupapi.app", "setupapi.dev"], Column(wb, t.Name, "series").Distinct().Order());
        Assert.Equal("0x00000103", Assert.Single(Column(wb, t.Name, "code"), c => c.Length > 0));
        Assert.Equal(["4"], Column(wb, t.Name, "marks").Where(n => n != "0"));
    }

    [Fact]
    public void One_line_of_a_section_holds_all_that_is_asked_or_the_section_does()
    {
        var dir = Folder();
        const string book = "table 節 from \"setupapi.app.log\"\n  start \">>>  [{題}]\"\n  end \"<<<  [Exit status\"\n";
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        // (Two sections name the device and the failure; in one of them, on lines of their own.)
        Assert.Contains("=> 2", Asked(wb, book, "count(節 where message has all (\"DEV_7D67\", \"CM_PROB_FAILED_START\"))"));
        Assert.Contains("=> 1", Asked(wb, book, "count(節 where message line has all (\"DEV_7D67\", \"CM_PROB_FAILED_START\"))"));
        Assert.Contains("x3", Asked(wb, book, "first(節 where message line has all (\"dev_7d67\", \"cm_prob_failed_start\")).題"));
        Assert.Contains("=> 4", Asked(wb, book, "count(節 where message not line has all (\"DEV_7D67\", \"CM_PROB_FAILED_START\"))"));
        // With one text, or any of several: a line holds it, as the text does.
        Assert.Contains("=> 2", Asked(wb, book, "count(節 where message line has \"CM_PROB_FAILED_START\")"));
        Assert.Contains("=> 2", Asked(wb, book, "count(節 where message line has any (\"DEV_1111\", \"7D67: CM\"))"));
    }

    [Fact]
    public void The_lines_of_a_section_are_its_content_as_the_rows_of_other_logs_have_one()
    {
        var dir = Folder();
        File.WriteAllText(Path.Combine(dir, "app.log"), "2026-09-11 10:25:40 [INFO] started\n2026-09-11 10:25:42 [ERROR] failed\n");
        // (A table of them all needs no line to say which column is which.)
        const string book = "table 節 from \"setupapi.app.log\"\n  start \">>>  [{題}]\"\n  find \">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n  end \"<<<  [Exit status\"\n"
            + "table app from \"app.log\"\n  format \"{time:datetime} [{level:level}] {message}\"\n"
            + "table all from 節, app\n  col 元 = source()\n  col time\n  col message\n  sort time\n";
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        Assert.Equal(7, wb.FindTable("all")!.RowCount);
        Assert.Contains("=> 3", Asked(wb, book, "count(all where message has \"failed\")"));
        // Where the line a section begins with names a column so, its lines are in 本文.
        var named = new Workbook("table 節 from \"setupapi.app.log\"\n  start \">>>  [{message}]\"\n", dir);
        Assert.NotNull(named.FindTable("節")!.Find("body"));
    }

    [Fact]
    public void A_log_written_in_turn_is_one_series_and_an_id_in_hex_is_one_thing_in_a_shape()
    {
        Assert.Equal("setupapi.dev", Workbook.SeriesOf("setupapi.dev.20260911_102534"));
        Assert.Equal("setupapi.dev", Workbook.SeriesOf("setupapi.dev"));
        Assert.Equal("Robot", Workbook.SeriesOf("Robot0"));
        Assert.Equal("Execution", Workbook.SeriesOf("2026-12-01_Execution"));
        Assert.Equal("app", Workbook.SeriesOf("app.2026-12-01"));
        Assert.Equal("2026-12-01", Workbook.SeriesOf("2026-12-01"));
        // (`pci\ven_9&dev_<n>d<n>` was half an id.)
        Assert.Equal("pci\\ven_<n>&dev_<hex>", Workbook.Shape("pci\\ven_8086&dev_7d67"));
        Assert.Equal("USB\\VID_<hex>&PID_<n>", Workbook.Shape("USB\\VID_0BDA&PID_5411"));
        // (What is no id after a `_` is as it was.)
        Assert.Equal("Client<n> KB<n> abc<n>def", Workbook.Shape("Client27858262 KB5031455 abc1234def"));
    }

    [Fact]
    public void An_overview_of_tables_of_sections_put_together_is_of_sections()
    {
        var dir = Folder();
        const string one = "  start \">>>  [{題}]\"\n  find \">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n  find \"<<<  [Exit status: {状態:word}({code})?\"\n  end \"<<<  [Exit status\"\n";
        string book = "table a from \"setupapi.app.log\"\n" + one + "table d from \"setupapi.dev*.log\"\n" + one + "table all from a, d\n  col 元 = source()\n  col time\n  col 題\n  col 状態\n  col message\n  sort time\n";
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        var said = Asked(wb, book, "all overview");
        Assert.Contains("## The commonest kinds of section (by 題, as far as its ` - `)", said);
        Assert.DoesNotContain("by 状態", said);
    }
}
