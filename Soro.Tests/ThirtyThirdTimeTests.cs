using System.Text;

namespace Soro.Tests;

/// <summary>What the 33rd trial reported (Soro-Lab r33, DESIGN.md §11.159): four questions to a conclusion, and what the lines of a section stand under.</summary>
public class ThirtyThirdTimeTests
{
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Trim())];
    static string Asked(Workbook wb, string book, string question) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    // Two sections. The second is of two devices, each under a line that names it; a line of `!!!` under the first, two
    // under the second.
    const string Log =
        "[Device Install Log]\n\n" +
        ">>>  [Delete Device - usb\\1]\n>>>  Section start 2026/10/15 10:00:00.000\n     dvs: gone\n<<<  [Exit status: SUCCESS]\n\n" +
        ">>>  [Install Driver Updates]\n>>>  Section start 2026/11/17 02:29:45.140\n" +
        "     inf:      {Update Device: ROOT\\CANON\\0000}\n     inf:           Service = StillCam\n!!!  inf:           Failed to open key\n     inf:      {Update Device: exit(0x00000000)}\n" +
        "     inf:      {Update Device: USB\\VID_0BDA\\1}\n     inf:           Service = usbhub\n!    inf:           old schema\n!!!  dvi:           Device not started\n!!!  inf:           Failed to open key\n" +
        "<<<  [Exit status: FAILURE(0x00000005)]\n\n";

    const string Sections =
        "table 節 from \"setupapi.dev*.log\"\n  start \">>>  [{題}]\"\n  find \">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n  find \"<<<  [Exit status: {状態:word}({code})?\"\n  end \"<<<  [Exit status\"\n"
        + "  level \"^!!!\" Error\n  col 元 = series()\n  sort time\n";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.log"), Log, new UTF8Encoding(false));
        return dir;
    }

    [Fact]
    public void The_lines_of_a_table_of_sections_have_its_columns_and_what_they_stand_under()
    {
        var dir = Dir();
        string book = Sections + "table 印行 from 節 lines \"^!!!\"\n  format \"!!!  {writer}: {message}\"\n  col 装置 = above(\"\\{Update Device: ([^}]+)\\}\")\n  col 上 = above(\"Service = (\\w+)\")\n  col 無 = above(\"no such line\")\n  sort time\n";
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        // (Its own columns, of the line; and every column of the section the line is in, without a line for each.)
        Assert.Equal(["inf", "dvi", "inf"], Column(wb, "印行", "writer"));
        Assert.Equal(["Failed to open key", "Device not started", "Failed to open key"], Column(wb, "印行", "message"));
        Assert.All(Column(wb, "印行", "題"), t => Assert.Equal("Install Driver Updates", t));
        Assert.All(Column(wb, "印行", "状態"), s => Assert.Equal("FAILURE", s));
        Assert.All(Column(wb, "印行", "code"), s => Assert.Equal("0x00000005", s));
        Assert.All(Column(wb, "印行", "元"), s => Assert.Equal("setupapi.dev", s));
        Assert.All(Column(wb, "印行", "level"), s => Assert.Equal("Error", s));
        // The nearest line above that the pattern finds, within the section: the device each line is of.
        Assert.Equal(["ROOT\\CANON\\0000", "USB\\VID_0BDA\\1", "USB\\VID_0BDA\\1"], Column(wb, "印行", "装置"));
        Assert.Equal(["StillCam", "usbhub", "usbhub"], Column(wb, "印行", "上"));
        Assert.All(Column(wb, "印行", "無"), s => Assert.Equal("", s));
        // (No further up than its section: the first section has no such line, and none of another is taken for it.)
        string first = Sections + "table 行 from 節 lines \"dvs: gone\"\n  col 装置 = above(\"\\[(Device Install Log)\\]\")\n";
        Assert.Equal([""], Column(new Workbook(first, dir), "行", "装置"));
        // What it is of is said, where it is of none.
        string Wrong(string under) => string.Join("\n", new Workbook(Sections + under, dir).Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));
        Assert.Contains("'無い' is no table of the book", Wrong("table 行 from 無い lines \"^!\"\n"));
        Assert.Contains("the pattern of `lines` cannot be read", Wrong("table 行 from 節 lines \"^(!\"\n"));
        Assert.Contains("reads no text file by a `start`, `format` or `pattern`", Wrong("table 表 from 節\ntable 行 from 表 lines \"^!\"\n"));
    }

    [Fact]
    public void A_question_groups_by_a_name_its_show_gives()
    {
        var dir = Dir();
        string book = Sections + "table 印行 from 節 lines \"^!!!\"\n  format \"!!!  {writer}: {message}\"\n";
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        // (As `sort` and `having` read the names `show` gives. It was "no column '日' to group by".)
        var by = Asked(wb, book, "節 show 日 = time.date, n = count() by 日");
        Assert.Matches(@"2026-10-15\s+1\n\s+2026-11-17\s+1", by);
        Assert.Equal(Asked(wb, book, "節 show n = count() by 日 = time.date"), by);
        Assert.Matches(@"inf\s+2", Asked(wb, book, "印行 show 誰 = writer, n = count() where message has \"key\" by 誰"));
        // A name that is neither is said as before.
        Assert.Contains("has no column '無い'", Asked(wb, book, "節 show n = count() by 無い"));
    }

    [Fact]
    public void The_lines_about_a_line_and_how_many_each_way_of_a_pattern_finds()
    {
        var dir = TestDirs.New();
        // (A section long enough for more lines than are shown.)
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.log"), ">>>  [Install Driver Updates]\n>>>  Section start 2026/11/17 02:29:45.140\n"
            + string.Concat(Enumerable.Range(0, 400).Select(i => $"     inf:      {{Configure {i}}}\n{(i % 100 == 7 ? "!!!  inf: DeviceData refused\n" : "")}"))
            + "<<<  [Exit status: SUCCESS]\n", new UTF8Encoding(false));
        var wb = new Workbook(Sections, dir);
        NoErrors(wb);
        // `context 2`: the lines of the file about the line asked, each with its line, those of its row with a *.
        Assert.Equal("setupapi.dev.log:11, lines 9 to 13 of the file (the row is lines 1 to 407, each with a *):\n"
            + "* 9:      inf:      {Configure 6}\n* 10:      inf:      {Configure 7}\n* 11: !!!  inf: DeviceData refused\n* 12:      inf:      {Configure 8}\n* 13:      inf:      {Configure 9}",
            Asked(wb, Sections, "節 at \"setupapi.dev.log:11\" context 2"));
        // A pattern of several ways that finds more than are shown: how many each way finds.
        var many = Asked(wb, Sections, "節 at \"setupapi.dev.log:1\" lines \"(DeviceData|inf:\\s+\\{|nothing)\"");
        Assert.Contains("404, the first 300:", many);
        Assert.EndsWith("(of them, by the ways of the pattern: `DeviceData` 4, `inf:\\s+\\{` 400, `nothing` 0)", many);
        // Of few, or of one way, nothing more is said.
        Assert.DoesNotContain("by the ways", Asked(wb, Sections, "節 at \"setupapi.dev.log:1\" lines \"(DeviceData|nothing)\""));
    }
}
