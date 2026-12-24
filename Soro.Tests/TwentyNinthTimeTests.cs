using System.Text;

namespace Soro.Tests;

/// <summary>What the 29th trial reported (Soro-Lab r29, DESIGN.md §11.155): the first to read a log of sections by `start` and `find`.</summary>
public class TwentyNinthTimeTests
{
    static readonly Encoding Sjis = CodePagesEncodingProvider.Instance.GetEncoding(932)!;

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Trim())];
    static string Asked(Workbook wb, string book, string question) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    static string Section(string title, string status, int lines) =>
        $">>>  [{title}]\n>>>  Section start 2026/09/11 10:25:40.800\n"
        + string.Concat(Enumerable.Range(0, lines).Select(i => $"     dvs: ドライバー パッケージを確認しています、{i} 行目の長い説明の文\n"))
        + "!!!  dvs:      一つ目の誤り\n!!!  dvs: 二つ目の誤り\n"
        + $"<<<  Section end 2026/09/11 10:25:41.826\n<<<  [Exit status: {status}]\n\n";

    const string Book =
        "table 節 from \"*.log\"\n  start \">>>  [{題}]\"\n  find \">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n"
        + "  find \"<<<  [Exit status: {状態:word}({code})?\"\n  end \"<<<  [Exit status\"\n  col 元 = stem()\n";

    static string Logs(Encoding encoding, int lines = 3)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.log"), "[Device Install Log]\n\n" + Section("Device Install (DiInstallDriver) - C:\\x\\a.inf", "FAILURE(0x00000103)", lines)
            + Section("Device Install (DiInstallDriver) - C:\\x\\b.inf", "SUCCESS", 2) + Section("Delete Device - usb\\1", "SUCCESS", 2), encoding);
        File.WriteAllText(Path.Combine(dir, "setupapi.app.log"), Section("Build Driver List - x", "SUCCESS", 2) + Section("Build Driver List - y", "FAILURE(0xe0000201)", 2), encoding);
        return dir;
    }

    [Fact]
    public void A_row_whole_is_read_as_its_file_is_written_and_a_long_one_by_its_lines()
    {
        var dir = Logs(Sjis, 1200);
        var wb = new Workbook(Book, dir);
        NoErrors(wb);
        // (In Shift_JIS: the row whole was shown as UTF-8, its Japanese broken, beside cells that were right.)
        var whole = Asked(wb, Book, "節 at \"setupapi.app.log:1\"");
        Assert.Contains("ドライバー パッケージを確認しています、0 行目", whole);
        // A long one: as much as is read at once, how many more, and how to ask for them.
        var long1 = Asked(wb, Book, "節 at \"setupapi.dev.log:3\"");
        Assert.StartsWith("setupapi.dev.log:3, the row whole (1206 lines):", long1);
        Assert.True(long1.Length < Workbook.MostWholeCharacters + 600);
        Assert.Matches(@"… [\d,]+ more lines, to line 1208\. Of a row so long: the lines written some way, `節 at ""setupapi\.dev\.log:3"" lines ""\^!!!""`", long1);
        // The lines a pattern finds, each with its line of the file; and a part, by the lines of the file.
        Assert.Equal("setupapi.dev.log:3, a row of 1,206 lines (to line 1208): the lines written `^!!!`, 2:\n  1205: !!!  dvs:      一つ目の誤り\n  1206: !!!  dvs: 二つ目の誤り",
            Asked(wb, Book, "節 at \"setupapi.dev.log:3\" lines \"^!!!\""));
        Assert.Equal("setupapi.dev.log:3, a row of 1,206 lines (to line 1208): lines 1207 to 1500, 2:\n  1207: <<<  Section end 2026/09/11 10:25:41.826\n  1208: <<<  [Exit status: FAILURE(0x00000103)]",
            Asked(wb, Book, "節 at \"setupapi.dev.log:3\" lines 1207 to 1500"));
        Assert.Contains("none of the lines written `^zzz`", Asked(wb, Book, "節 at \"setupapi.dev.log:3\" lines \"^zzz\""));
    }

    [Fact]
    public void A_pattern_that_finds_nothing_on_any_row_is_said_and_a_backslash_written_twice_named()
    {
        var dir = Logs(new UTF8Encoding(false));
        // (As JSON has it: `\\w`. The column was empty on every row, and nothing said so.)
        string book = Book + "  col c = match(message, \"Exit status: \\\\w+\\\\((0x[0-9a-f]+)\\\\)\")\n  col 誤り = matchCount(message, \"^zzz\")\n  col 有り = matchCount(message, \"^!!!\")\n";
        var wb = new Workbook(book, dir);
        var said = wb.Diagnostics.Where(d => d.Code == "SR267").ToList();
        Assert.Equal(2, said.Count);
        Assert.Equal(Severity.Warning, said[0].Severity);
        Assert.Contains("'c' finds nothing on any of the 5 rows of '節'", said[0].Message);
        Assert.Contains("The pattern writes `\\\\w`, which looks for the character `\\` and then `w`: for `\\w`, write one `\\`", said[0].Message);
        // (How many, none: told, for a log may have none.)
        Assert.Equal(Severity.Info, said[1].Severity);
        Assert.Contains("comes to 0 on every one", said[1].Message);
        // A question that writes it is told before its answer.
        Assert.StartsWith("(the pattern writes `\\\\w`", Asked(wb, book, "count(節 where match(message, \"status: \\\\w+\") is not empty)"));
        Assert.DoesNotContain("the pattern writes", Asked(wb, book, "count(節 where match(message, \"status: \\w+\") is not empty)"));
    }

    [Fact]
    public void A_find_reads_what_some_lines_write_in_brackets_and_the_file_is_described_so()
    {
        var dir = Logs(new UTF8Encoding(false));
        var wb = new Workbook(Book, dir);
        NoErrors(wb);
        Assert.Equal(["SUCCESS", "FAILURE", "FAILURE", "SUCCESS", "SUCCESS"], Column(wb, "節", "状態"));
        Assert.Equal(["", "0xe0000201", "0x00000103", "", ""], Column(wb, "節", "code"));
        Assert.Contains("  find \"<<<  [Exit status: {state:word}({code})?\"\n", Inspector.Describe(Path.Combine(dir, "setupapi.dev.log")).Replace("\r\n", "\n"));
    }

    [Fact]
    public void An_overview_of_sections_is_by_their_file_and_their_titles()
    {
        var dir = TestDirs.New();
        // (Sections enough for a rhythm, of two files.)
        foreach (var name in new[] { "a", "b" })
            File.WriteAllText(Path.Combine(dir, $"setupapi.{name}.log"), string.Concat(Enumerable.Range(0, 30).Select(i =>
                $">>>  [{(i % 3 == 0 ? "Delete Device" : "Device Install (DiInstallDriver)")} - dev{i}]\n>>>  Section start 2026/09/11 10:{i:00}:{(name == "a" ? "00" : "30")}.000\n     x\n<<<  [Exit status: {(i == 7 ? "FAILURE(0x1)" : "SUCCESS")}]\n")), new UTF8Encoding(false));
        var wb = new Workbook(Book, dir);
        NoErrors(wb);
        var said = Asked(wb, Book, "節 overview");
        Assert.Contains("## Who wrote, and when (by 元)", said);
        Assert.Contains("## The commonest kinds of section (by 題, as far as its ` - `)", said);
        Assert.Matches(@"Device Install \(DiInstallDriver\)\s+40\n", said);
        Assert.Matches(@"Delete Device\s+20\n", said);
    }

    [Fact]
    public void A_shape_has_one_blank_where_a_text_has_many()
    {
        var dir = Logs(new UTF8Encoding(false));
        string book = Book + "  col 型 = shape(match(message, \"^!!!\\s+(.*)$\"))\n  col 形 = shape(\"  dvi:      Device  12\tnot started  \")\n";
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        Assert.Equal("dvi: Device <n> not started", Column(wb, "節", "形")[0]);
        Assert.Equal("dvs: 一つ目の誤り", Column(wb, "節", "型")[0]);
    }

    [Fact]
    public void A_page_added_to_a_book_goes_before_its_tables()
    {
        var dir = Logs(new UTF8Encoding(false));
        string path = Path.Combine(dir, "b.soro");
        Assert.True(BookWriter.Propose(path, "mark 初 = first(節)\n\n" + Book, null).Written);
        Assert.True(BookWriter.Propose(path, null, [new TextEdit("", "page findings\n  {{ count(節) }} sections.")]).Written);
        var text = File.ReadAllText(path).Replace("\r\n", "\n");
        Assert.True(text.IndexOf("page findings", StringComparison.Ordinal) < text.IndexOf("table 節", StringComparison.Ordinal));
        Assert.True(text.IndexOf("mark 初", StringComparison.Ordinal) < text.IndexOf("page findings", StringComparison.Ordinal));
        // A table added goes to the end, as before.
        Assert.True(BookWriter.Propose(path, null, [new TextEdit("", "table 失敗 from 節\n  where 状態 = \"FAILURE\"")]).Written);
        Assert.EndsWith("table 失敗 from 節\n  where 状態 = \"FAILURE\"\n", File.ReadAllText(path).Replace("\r\n", "\n"));
    }
}
