using System.Text;

namespace Soro.Tests;

/// <summary>What the 32nd trial reported (Soro-Lab r32, DESIGN.md §11.158): sections a `start` did not read were gone without a word.</summary>
public class ThirtySecondTimeTests
{
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Trim())];
    static string Asked(Workbook wb, string book, string question) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    // Six sections: four of a kind of two words and what it is of, one of a kind of one word, one with no ` - ` at all.
    static string Dir()
    {
        var dir = TestDirs.New();
        string[] titles = ["Delete Device - usb\\1", "Delete Device - usb\\2", "Device Install (Hardware initiated) - pci\\3", "SetupVerifyInfFile - C:\\x.inf", "Delete Device - usb\\4", "Uninstall Driver Updates"];
        string[] ended = ["SUCCESS", "FAILURE(0x00000103)", "FAILURE(0xe0000201)", "SUCCESS(REBOOT_REQUIRED)", "FAILURE(0x5)", "SUCCESS"];
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.log"), "[Device Install Log]\n\n" + string.Concat(titles.Select((t, i) =>
            $">>>  [{t}]\n>>>  Section start 2026/09/11 10:0{i}:00.000\n     dvs: checking\n<<<  [Exit status: {ended[i]}]\n\n")), new UTF8Encoding(false));
        return dir;
    }

    const string Rest = "  find \">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n  find \"<<<  [Exit status: {状態:word}({code})?\"\n  end \"<<<  [Exit status\"\n";

    [Fact]
    public void A_section_its_begin_does_not_read_is_said_and_a_column_runs_to_a_mark_between_blanks()
    {
        var dir = Dir();
        // (`{種類}` ran to the next blank: `Delete` of `Delete Device - …`, and the line was no row. 126 sections of 130
        // were gone, with no finding.) To the ` - `, blanks and all.
        var wb = new Workbook("table s from \"setupapi.dev.log\"\n  start \">>>  [{kind} - {対象}]\"\n" + Rest, dir);
        NoErrors(wb);
        Assert.Equal(["Delete Device", "Delete Device", "Device Install (Hardware initiated)", "SetupVerifyInfFile", "Delete Device"], Column(wb, "s", "kind"));
        Assert.Equal("usb\\1", Column(wb, "s", "対象")[0]);
        // The one that writes no ` - ` is no row: said, with where it is.
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR259");
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.Contains("1 line of the files of 's' begins as a section does, and is not read by its `start` (at setupapi.dev.log:28)", said.Message);
        Assert.Contains("`col kind = leftOf(title, \" - \")`", said.Message);
        // A `start` that reads every one of them says nothing; one that reads none says them all.
        Assert.DoesNotContain(new Workbook("table s from \"setupapi.dev.log\"\n  start \">>>  [{題}]\"\n" + Rest, dir).Diagnostics, d => d.Code == "SR259");
        var none = new Workbook("table s from \"setupapi.dev.log\"\n  start \">>>  [{kind} = {対象}]\"\n" + Rest, dir);
        Assert.Contains("6 lines of the files of 's' begin as a section does", Assert.Single(none.Diagnostics, d => d.Code == "SR259").Message);
    }

    [Fact]
    public void A_code_written_in_hex_is_a_number_where_it_is_compared()
    {
        var dir = Dir();
        const string book = "table s from \"setupapi.dev.log\"\n  start \">>>  [{題}]\"\n" + Rest + "  col 数 = hex(code)\n";
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        // (As it is written, a text: what is looked for in the log. `コード = "0x00000103"`, its eight digits, was the
        // one way to ask for it.)
        Assert.Equal(["", "0x00000103", "0xe0000201", "REBOOT_REQUIRED", "0x5", ""], Column(wb, "s", "code"));
        Assert.Equal(["", "259", "3,758,096,897", "", "5", ""], Column(wb, "s", "数"));
        Assert.Contains("=> 1", Asked(wb, book, "count(s where hex(code) = 0x103)"));
        Assert.Contains("=> 1", Asked(wb, book, "count(s where hex(code) >= 0xe0000000)"));
        Assert.Contains("=> 2", Asked(wb, book, "count(s where hex(code) < 0x1000)"));
        Assert.Contains("=> 259", Asked(wb, book, "hex(\"103h\")"));
        Assert.Contains("=> 17", Asked(wb, book, "0x10 + 1"));
        Assert.Contains("is no number in hex", Asked(wb, book, "0x1g"));
        // A column of a format read as one: as it is written.
        File.WriteAllText(Path.Combine(dir, "c.log"), "2026-09-11 10:00:00 0x00000103 failed\n2026-09-11 10:00:01 5h done\n");
        var typed = new Workbook("table c from \"c.log\"\n  format \"{time:datetime} {code:hex} {message}\"\n", dir);
        NoErrors(typed);
        Assert.Equal(["0x00000103", "5h"], Column(typed, "c", "code"));
    }
}
