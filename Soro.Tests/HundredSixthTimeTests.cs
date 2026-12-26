using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 106th trial (DESIGN.md §11.398): a product's setup logs again. A code in hex is compared as a number, never as a
/// text in quotes; what looks for "" is refused; a row a question finds after a mark, in another file, is said; and a
/// draft reads the codes the lines name (`hr=0x80070005`).
/// </summary>
public class HundredSixthTimeTests
{
    // Install fails at :01 and is made good at :09; Update writes a success at :05.
    static string Folder()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Install_1.log"), """
            2026-12-01 10:00:01 Web: result hr=0x80070005 bad
            2026-12-01 10:00:02 Web: idle
            2026-12-01 10:00:09 Web: result hr=0x00000000
            """.Replace("\r\n", "\n") + "\n");
        File.WriteAllText(Path.Combine(dir, "Update_1.log"), """
            2026-12-01 10:00:05 Web: result hr=0x00000000
            """.Replace("\r\n", "\n") + "\n");
        return dir;
    }

    const string Read = """
        table logs from "*.log"
          format "{time:datetime} {writer}: {message}"
          col 元 = file()
          col hr = find(message, "hr={:hex}")

        mark 失敗 = first(logs where hr = 0x80070005)

        """;

    static Workbook Book(string more = "") => new(Read.Replace("\r\n", "\n") + more.Replace("\r\n", "\n"), Folder());

    [Theory]
    [InlineData("count(logs where hr = \"0x00000000\")", "without quotes: hr = 0x00000000 (")]   // (as every line writes it: it held, by chance)
    [InlineData("count(logs where hr != \"0x0\")", "without quotes: hr != 0x0 (")]
    [InlineData("count(logs where hr >= \"0x80000000\")", "without quotes: hr >= 0x80000000 (")]
    [InlineData("count(logs where \"0x80070005\" = hr)", "without quotes: 0x80070005 = hr (")]
    [InlineData("count(logs where hr in (\"0x0\", \"none\", 0x5))", "without quotes: hr in (0x0, \"none\", 0x5) (")]
    [InlineData("count(logs where hr not in (\"0x0\"))", "without quotes: hr not in (0x0) (")]
    public void A_code_in_quotes_is_refused_with_the_number_to_write(string asked, string write)
    {
        var said = Book().Query(asked);
        Assert.Contains(write, said);
        Assert.DoesNotContain("=> ", said);
    }

    [Fact]
    public void What_is_no_code_in_hex_is_a_text()
    {
        var wb = Book();
        Assert.EndsWith("=> 0", wb.Query("count(logs where hr = \"0x\")"));
        Assert.EndsWith("=> 0", wb.Query("count(logs where hr = \"0xZZ\")"));
        // (Longer than a code: a digest, which is no number here.)
        Assert.EndsWith("=> 0", wb.Query("count(logs where hr = \"0x00112233445566778899\")"));
        // (Looked for in the text of a line, it is letters.)
        Assert.EndsWith("=> 1", wb.Query("count(logs where message has \"0x80070005\")"));
    }

    [Fact]
    public void A_value_that_is_a_code_as_a_text_is_told_where_the_digits_differ()
    {
        var wb = Book("value 対象 = \"0x0\"\nvalue 同じ = \"0x80070005\"\n");
        Assert.Contains("one number written in hex two ways", wb.Query("count(logs where hr = 対象)"));
        Assert.Contains("`value 対象 = 0x0`", wb.Query("count(logs where hr = 対象)"));
        Assert.EndsWith("=> 1", wb.Query("count(logs where hr = 同じ)"));
        Assert.EndsWith("=> 2", Book("value 対象 = 0x0\n").Query("count(logs where hex(hr) = 対象)"));
    }

    [Theory]
    [InlineData("message has \"\"", "has")]
    [InlineData("message not has \"\"", "has")]
    [InlineData("message has any (\"bad\", \"\")", "has")]
    [InlineData("message has all (\"\", \"bad\")", "has")]
    [InlineData("message has word \"\"", "has word")]
    [InlineData("message starts \"\"", "starts")]
    [InlineData("message ends \"\"", "ends")]
    [InlineData("message line has \"\"", "line has")]
    [InlineData("message has empty", "has")]
    public void What_looks_for_nothing_is_refused(string condition, string op)
    {
        var said = Book().Query($"count(logs where {condition})");
        Assert.Contains($"`{op}` looks for a text, and \"\" is in every text there is", said);
        Assert.Contains("message is not empty", said);
        Assert.Contains(Book($"value n = count(logs where {condition})\n").Diagnostics, d => d.Code == "SR111");
    }

    [Theory]
    [InlineData("has")]
    [InlineData("starts")]
    [InlineData("line has")]
    public void Nor_what_comes_to_nothing(string op)
    {
        Assert.Contains("SR303", Book("value 語 = left(\"abc\", 0)\n").Query($"count(logs where message {op} 語)"));
        Assert.EndsWith("=> 4", Book("value 語 = \"\"\n").Query($"count(logs where 語 is empty or message {op} 語)"));
    }

    [Theory]
    [InlineData("first(logs where hr = 0x0 after 失敗)")]
    [InlineData("first(logs where hr = 0x0 after 失敗).time - 失敗.time")]
    public void A_row_found_after_a_mark_in_another_file_is_said_in_the_answer(string asked)
    {
        var said = Book().Query(asked);
        Assert.Contains("(`first(logs where hr = 0x0 after 失敗)` is of another file than 失敗, Install_1.log, which it is after", said);
        Assert.Contains("Of the same file, `after 失敗 same 元`", said);
    }

    [Theory]
    [InlineData("first(logs where hr = 0x0 after 失敗 same 元)")]     // (what it says to write)
    [InlineData("first(logs where hr = 0x0 after 失敗 same writer)")]   // (chosen by another thing of that row)
    [InlineData("first(logs where message has \"idle\" after 失敗)")]          // (of the same file as it is)
    [InlineData("count(logs where hr = 0x0 after 失敗)")]
    public void And_not_where_it_chose_or_is_of_the_same_file(string asked) => Assert.DoesNotContain("another file", Book().Query(asked));

    // (`内訳["Web", 0x80070005]` was not found as "Web, 2147942405".)
    [Fact]
    public void A_key_that_is_a_code_is_written_as_its_cell_is()
    {
        var wb = Book("pivot 内訳 from logs\n  rows writer, hr\n  col n = count()\n");
        Assert.EndsWith("=> 1", wb.Query("内訳[\"Web\", \"0x80070005\"].n"));
        var said = wb.Query("内訳[\"Web\", 0x80070005].n");
        Assert.Contains("a code in quotes: 内訳[\"Web\", \"0x80070005\"]", said);
        Assert.Contains("`first(内訳 where hr = 0x…)`", said);
    }

    static string Draft(Func<int, string> line, string name = "app.log")
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        for (int i = 0; i < 100; i++) sb.Append(FormattableString.Invariant($"2026-12-01 10:{i / 60:00}:{i % 60:00} Web: {line(i)}\n"));
        File.WriteAllText(Path.Combine(dir, name), sb.ToString());
        return Inspector.Describe(Path.Combine(dir, name));
    }

    [Fact]
    public void A_draft_reads_the_code_the_lines_name()
    {
        var said = Draft(i => i % 3 == 0 ? $"done, result hr=0x{(i % 2 == 0 ? "00000000" : "80070005")} at step {i}" : $"step {i}");
        Assert.Contains("  find message \" hr={hr:hex}\"", said);
        Assert.Contains("{hr:hex}", Draft(i => i % 5 == 0 ? "parsed hr=0" : $"parsed hr=0x{i % 3:x8}"));   // (one digit is the same number in hex)
        // (An address: another each time. A number not in hex: `code=12` beside `code=0x5`. A few lines: no column.)
        Assert.DoesNotContain("  find message", Draft(i => $"made obj=0x7ffe{i:x4}00 of {i}"));
        Assert.DoesNotContain("  find message", Draft(i => i % 2 == 0 ? "ended code=0x5" : "ended code=12"));
        Assert.DoesNotContain("  find message", Draft(i => i < 5 ? "ended code=0x5" : $"step {i}"));
    }

    [Fact]
    public void A_draft_with_a_code_is_a_book_that_reads_it()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        for (int i = 0; i < 100; i++) sb.Append(FormattableString.Invariant($"2026-12-01 10:{i / 60:00}:{i % 60:00} Web: result hr=0x{i % 2:x8}\n"));
        File.WriteAllText(Path.Combine(dir, "app.log"), sb.ToString());
        var said = Inspector.Describe(Path.Combine(dir, "app.log"));
        var find = said.Split('\n').Single(l => l.StartsWith("  find message", StringComparison.Ordinal));
        var wb = new Workbook($"table logs from \"app.log\"\n  format \"{{time:datetime}} {{writer}}: {{message}}\"\n{find}\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.EndsWith("=> 50", wb.Query("count(logs where hr = 0x1)"));
    }
}
