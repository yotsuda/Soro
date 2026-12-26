namespace Soro.Tests;

/// <summary>
/// The 103rd trial (DESIGN.md §11.395): a product's setup logs again. A `find` reads a level and a time as a `format`
/// does; a code is compared with a number written in hex; that a cell is filled is no condition to name; a draft reads
/// the code beside the mark; the overview has the rows at Warn and above apart; an answer to a book written gives a
/// subset in a line; a name in a page is not full of `\_`.
/// </summary>
public class HundredThirdTimeTests
{
    const string Lines = "12/01/2026 10:00:00.000 Web: start of 12/24/2026 hr=0x00000000\n12/01/2026 10:00:01.000 Web: !ERROR! (0x80070005) copy of app_1 failed\n"
        + "12/01/2026 10:00:02.000 Web: !WARNING! (0x8020006F) slow copy of app_2\n12/01/2026 10:00:03.000 Web: !ERROR! (0x80070005) copy of app_3 failed\n"
        + "12/01/2026 10:00:04.000 Web: !ERROR! without a code\n12/01/2026 10:00:05.000 Web: ver=7 at 1764583200 hr=0x0\n12/01/2026 10:00:06.000 Web: !WARNING! (0x8020006F) slow copy of app_4\n";

    const string Read = "table logs from \"*.log\"\n  format \"{time:datetime MM/dd/yyyy HH:mm:ss.fff} {writer}: {message}\"\n";

    static string Folder()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Setup_2026-12-01_1.log"), Lines);
        return dir;
    }

    static Workbook Book(string more = "", string margin = "") => new(margin + Read + more, Folder());

    [Fact]
    public void A_find_reads_a_level_as_a_format_does()
    {
        var wb = Book("  find message \"!{level:level}! ({code:hex})\"\n");
        Assert.EndsWith("=> 4", wb.Query("count(logs where level >= \"Warn\")"));
        Assert.EndsWith("=> 2", wb.Query("count(logs where level = \"Error\")"));
        // (A mark without a code is not written so: empty, not Info.)
        Assert.EndsWith("=> 3", wb.Query("count(logs where level is empty)"));
        // (With the brackets some lines leave out, the mark alone is read.)
        Assert.EndsWith("=> 3", Book("  find message \"!{level:level}! ({code:hex})?\"\n").Query("count(logs where level = \"Error\")"));
        Assert.EndsWith("=> \"Warn\"", wb.Query("find(\"!WARNING! x\", \"!{:level}!\")"));
    }

    [Fact]
    public void A_find_reads_a_time_written_its_own_way()
    {
        var wb = Book("  find message \"start of {日:datetime MM/dd/yyyy}\"\n  find message \"at {いつ:datetime unix}\"\n", "book\n  zone +09:00\n");
        Assert.EndsWith("=> 23", wb.Query("(first(logs.日) - first(logs.time).date).days"));
        Assert.EndsWith("=> true", wb.Query("first(logs.いつ) = datetime(\"1764583200\", \"unix\")"));
    }

    [Theory]
    [InlineData("count(logs where hr = 0x0)", "2")]
    [InlineData("count(logs where hr != 0x0)", "5")]   // (an empty cell is not that number, as of any `!=`)
    [InlineData("count(logs where 0x0 = hr)", "2")]
    [InlineData("count(logs where code = 0x80070005)", "2")]
    [InlineData("count(logs where code >= 0x80200000)", "2")]
    [InlineData("count(logs where code in (0x80070005, 0x8020006f))", "4")]
    [InlineData("count(logs where code not in (0x80070005, 0x1))", "5")]
    [InlineData("count(logs where hex(code) = 0x80070005)", "2")]
    [InlineData("count(logs where 版 = 0x7)", "1")]
    [InlineData("0x10 = 16", "true")]
    public void A_code_is_compared_with_a_number_written_in_hex(string asked, string answer)
        => Assert.EndsWith("=> " + answer, Book("  find message \"hr={hr:hex}\"\n  find message \"! ({code:hex})\"\n  find message \"ver={版:int}\"\n").Query(asked));

    [Fact]
    public void That_a_cell_is_filled_is_no_condition_to_name()
    {
        const string twice = "  find message \"ver={{版}}\"\n{0}\nvalue 初 = first(logs where {1}).time\n\npage findings\n  {{{{ count(logs where {1}) }}}} 行。{{{{ last(logs where {1}).time }}}}\n";
        List<string> Said(string under, string where)
        {
            var wb = Book(string.Format(twice, under, where));
            Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
            return [.. wb.Diagnostics.Where(d => d.Code == "SR283").Select(d => d.Message)];
        }
        Assert.Empty(Said("", "版 is not empty"));
        Assert.Empty(Said("", "版 is empty"));
        Assert.Single(Said("", "版 is not empty and writer = \"Web\""));
        // (Where the rows have a name already, it is said.)
        Assert.Contains("版あり", Assert.Single(Said("  subset 版あり where 版 is not empty\n", "版 is not empty")));
    }

    [Fact]
    public void The_first_and_last_of_a_column_pass_over_its_empty_cells()
    {
        var wb = Book("  find message \"copy of {品}\"\n");
        Assert.EndsWith("=> \"app_1\"", wb.Query("first(logs.品)"));
        Assert.EndsWith("=> \"app_4\"", wb.Query("last(logs.品)"));
    }

    [Fact]
    public void A_draft_reads_the_code_beside_the_mark()
    {
        var dir = Folder();
        const string line = "  find message \"! ({code:hex})\"";
        foreach (var said in new[] { Inspector.Describe(dir), Inspector.Describe(Directory.GetFiles(dir)[0]) })
        {
            Assert.Contains("  level \"!ERROR!\" Error, \"!WARNING!\" Warn", said);
            Assert.Equal(2, said.Split(line).Length);
        }
        // (Marks with no code beside them.)
        File.WriteAllText(Path.Combine(dir, "Setup_2026-12-01_1.log"), Lines.Replace("(0x", "(").Replace("hr=0x", "hr="));
        Assert.DoesNotContain("find message", Inspector.Describe(dir));
    }

    [Fact]
    public void The_overview_has_the_rows_at_Warn_and_above_apart()
    {
        const string head = "## The commonest kinds of row at Warn and above";
        Assert.Contains(head, Book("  level \"!ERROR!\" Error, \"!WARNING!\" Warn\n").Query("logs overview"));
        Assert.DoesNotContain(head, Book("  level \"!FATAL!\" Fatal\n").Query("logs overview"));
        Assert.DoesNotContain(head, Book().Query("logs overview"));
    }

    [Fact]
    public void A_subset_of_a_book_written_is_said_in_a_line()
    {
        var dir = Folder();
        var (written, said) = BookWriter.Propose(Path.Combine(dir, "a.soro"), Read + "  subset 失敗 where message has \"!ERROR!\"\n  subset 無し where message has \"nowhere\"\n", null);
        Assert.True(written, said);
        said = said.Replace("\r\n", "\n");
        Assert.Contains("subset 失敗: 3 rows from logs\n  the first at Setup_2026-12-01_1.log:2 (!ERROR! (0x80070005) copy of app_1 failed)\n", said);
        Assert.Contains("subset 無し: 0 rows from logs\n", said);
    }

    [Fact]
    public void A_name_in_a_page_is_as_it_is_written()
    {
        var wb = Book();
        Assert.Equal("Setup_2026-12-01_1.log:1", wb.Embed("{{ first(logs).at }}"));
        // (Where a `_` would mean something, and the other signs.)
        Assert.Equal(@"\_a\_ b_c \*d\*", wb.Embed("{{ \"_a_ b_c *d*\" }}"));
    }

    [Fact]
    public void A_column_of_numbers_against_hex_is_a_formula_in_a_workbook()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "n.csv"), "id,n,c\n1,16,0x10\n2,17,0x11\n");
        var wb = new Workbook("table t from \"n.csv\"\n  key id\n  col 数 = (n = 0x10)\n  col 符 = (c = 0x10)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.EndsWith("=> 1", wb.Query("count(t where 数 and 符)"));
        var t = wb.FindTable("t")!;
        var formulas = Exported(wb, dir);
        Assert.Contains("=16", formulas);
        Assert.NotNull(t);
    }

    static string Exported(Workbook wb, string dir)
    {
        var path = Path.Combine(dir, "out.xlsx");
        XlsxExport.Write(wb, path);
        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        return string.Concat(zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal)).Select(e => { using var r = new StreamReader(e.Open()); return r.ReadToEnd(); }));
    }
}
