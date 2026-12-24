using System.Text;

namespace Soro.Tests;

/// <summary>What the 28th trial reported (Soro-Lab r28, DESIGN.md §11.154): Windows' device install log, written in sections, in Shift_JIS.</summary>
public class TwentyEighthTimeTests
{
    static readonly Encoding Sjis = CodePagesEncodingProvider.Instance.GetEncoding(932)!;

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Trim())];
    static string Asked(Workbook wb, string book, string question) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    // A section of more lines than a row keeps, with Japanese in it; how it ended is on its last line.
    static string Section(string title, string status, int lines = 30) =>
        $">>>  [{title}]\n>>>  Section start 2026/09/11 10:25:40.800\n"
        + string.Concat(Enumerable.Range(0, lines).Select(i => $"     dvs: ドライバー パッケージを確認しています、{i} 行目の長い説明の文\n"))
        + "!!!  dvs: 一つ目の誤り\n!!!  dvs: 二つ目の誤り\n"
        + $"<<<  Section end 2026/09/11 10:25:41.826\n<<<  [Exit status: {status}]\n\n";

    const string Head = "[Device Install Log]\n     OS Version = 10.0.26300\n\n[BeginLog]\n\n[Boot Session: 2026/09/11 10:13:26.500]\n\n";

    const string Book =
        "table 節 from \"*.log\"\n  start \">>>  [{題}]\"\n  find \">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n  find \"<<<  Section end {ended:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n"
        + "  find \"<<<  [Exit status: {状態:word}\"\n  find \"<<<  [Exit status: {_}({endedcode})\"\n  end \"<<<  [Exit status\"\n"
        + "  col 元 = stem()\n  col kind = leftOf(題, \" - \")\n  col 対象 = rightOf(題, \" - \")\n  col 誤り数 = matchCount(message, \"^!!!\")\n  col 誤り = matchAll(message, \"^!!!\\s+\\w+:\\s+(.*)$\")\n  col 長さ = len(message)\n";

    [Fact]
    public void A_row_of_a_file_in_Shift_JIS_is_read_whole_and_one_of_UTF16_is_said()
    {
        // (The same text in two ways of writing: a column of `match` past what a row keeps was empty in one, without a word.)
        var dir = TestDirs.New();
        string text = Head + Section("Install - A", "FAILURE(0x00000103)") + Section("Install - B", "SUCCESS");
        File.WriteAllText(Path.Combine(dir, "sjis.log"), text, Sjis);
        File.WriteAllText(Path.Combine(dir, "utf8.log"), text, new UTF8Encoding(false));
        var wb = new Workbook(Book, dir);
        NoErrors(wb);
        Assert.Equal(["FAILURE", "SUCCESS", "FAILURE", "SUCCESS"], Column(wb, "節", "状態"));
        Assert.Equal(Column(wb, "節", "長さ")[0], Column(wb, "節", "長さ")[2]);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code is "SR265" or "SR266");
        // A character cut short at the end of a line takes the line feed with it, as the file is read: the lines after
        // it are found all the same.
        var cut = new List<byte>(Sjis.GetBytes(">>>  [短い]\n  途中"));
        cut.Add(0x83);
        cut.AddRange(Sjis.GetBytes("\n  次\n" + Section("Install - C", "FAILURE(0x00000005)")));
        var broken = TestDirs.New();
        File.WriteAllBytes(Path.Combine(broken, "a.log"), [.. cut]);
        var after = new Workbook(Book, broken);
        Assert.Equal(["", "FAILURE"], Column(after, "節", "状態"));
        // UTF-16: its lines are not found by their bytes, and that is said, not passed over.
        var wide = TestDirs.New();
        File.WriteAllText(Path.Combine(wide, "a.log"), text, Encoding.Unicode);
        var said = Assert.Single(new Workbook(Book, wide).Diagnostics, d => d.Code == "SR265");
        Assert.Contains("cannot be read again where a row is searched (a.log: written in UTF-16", said.Message);
        Assert.Contains("save the file as UTF-8", said.Message);
    }

    [Fact]
    public void A_log_written_in_sections_is_read_a_section_a_row()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.log"), Head + Section("Device Install (DiInstallDriver) - C:\\x\\npu.inf", "FAILURE(0x00000103)")
            + "[Boot Session: 2026/09/12 08:00:00.000]\n\n" + Section("Uninstall Driver Updates", "SUCCESS", 2), new UTF8Encoding(false));
        var wb = new Workbook(Book, dir);
        NoErrors(wb);
        // The lines before the first section are no rows; a section is a row, its columns found in its lines.
        Assert.Equal(2, wb.FindTable("節")!.RowCount);
        Assert.Equal(["Device Install (DiInstallDriver) - C:\\x\\npu.inf", "Uninstall Driver Updates"], Column(wb, "節", "題"));
        Assert.Equal(["2026-09-11 10:25:40.800", "2026-09-11 10:25:40.800"], Column(wb, "節", "time"));
        Assert.Equal(["2026-09-11 10:25:41.826", "2026-09-11 10:25:41.826"], Column(wb, "節", "ended"));
        Assert.Equal(["FAILURE", "SUCCESS"], Column(wb, "節", "状態"));
        Assert.Equal(["0x00000103", ""], Column(wb, "節", "endedcode"));
        Assert.Equal(["Device Install (DiInstallDriver)", "Uninstall Driver Updates"], Column(wb, "節", "kind"));
        Assert.Equal(["C:\\x\\npu.inf", ""], Column(wb, "節", "対象"));
        Assert.Equal(["2", "2"], Column(wb, "節", "誤り数"));
        Assert.Equal("一つ目の誤り\n二つ目の誤り", wb.Format(wb.GetCell(wb.FindTable("節")!, 0, wb.FindTable("節")!.Find("誤り")!)));
        // What follows the line a section ends with is of no section: not in what is kept, nor in the row read whole.
        Assert.Contains("=> 0", Asked(wb, Book, "count(節 where message has \"Boot Session\")"));
        // Where a row is written, in a condition as it is shown.
        Assert.Matches(@"FAILURE\s+setupapi\.dev\.log:8$", Asked(wb, Book, "節 show 状態, at where at = \"setupapi.dev.log:8\""));
        // What looks at the file says it so, and a folder of such files is a book.
        var more = TestDirs.New();
        File.WriteAllText(Path.Combine(more, "setupapi.dev.log"), Head + string.Concat(Enumerable.Range(0, 5).Select(i => Section($"Install - {i}", i == 2 ? "FAILURE(0x00000005)" : "SUCCESS", 3))), new UTF8Encoding(false));
        var told = Inspector.Describe(Path.Combine(more, "setupapi.dev.log")).Replace("\r\n", "\n");
        Assert.Contains("is a text written in sections", told);
        Assert.Contains("  start \">>>  [{title}]\"\n  find \">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n  find \"<<<  Section end {ended:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n  find \"<<<  [Exit status: {state:word}({code})?\"\n  end \"<<<  [Exit status\"", told);
    }

    [Fact]
    public void What_is_not_written_so_is_said_with_what_to_write()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), Head + Section("A", "SUCCESS", 1), new UTF8Encoding(false));
        string Wrong(string under) => string.Join("\n", new Workbook("table 節 from \"a.log\"\n" + under, dir).Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));
        Assert.Contains("`encoding` is not written: how a file is written is told from the file", Wrong("  start \">>>  [{題}]\"\n  encoding 932\n"));
        Assert.Contains("`end` says where a section ends: it goes with `start`", Wrong("  format \">>>  [{題}]\"\n  end \"<<<\"\n"));
        Assert.Contains("a `find` names what it finds, a column in braces", Wrong("  start \">>>  [{題}]\"\n  find \"Section start\"\n"));
        Assert.Contains("'題' is a column of '節' already", Wrong("  start \">>>  [{題}]\"\n  find \"Section start {題}\"\n"));
    }

    [Fact]
    public void A_column_empty_in_all_of_one_file_and_filled_in_the_others_is_said()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), string.Concat(Enumerable.Range(10, 20).Select(i => $"2026-12-13 10:00:{i} [INFO] code={i} done\n")));
        File.WriteAllText(Path.Combine(dir, "b.log"), string.Concat(Enumerable.Range(10, 20).Select(i => $"2026-12-13 11:00:{i} [INFO] kode:{i} done\n")));
        var wb = new Workbook("table t from \"*.log\"\n  format \"{time:datetime} [{level:level}] {message}\"\n  col code = match(message, \"code=(\\d+)\")\n  col 長さ = len(message)\n", dir);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR266");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("'code' is empty on every row of b.log (20 rows), and filled on 20 of the 20 rows of the other files of 't'", said.Message);
    }
}
