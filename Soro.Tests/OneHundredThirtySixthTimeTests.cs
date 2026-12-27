using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 136th reading found (Soro-Lab r136, DESIGN.md §11.521): a file of rows of JSON looked at said a cell that
/// seems to hold a key "the first: line 1523", and the book that read it named the row history.jsonl:1522. The lines
/// were counted as of a CSV file, whose line of names is 1, of every file looked at.
/// </summary>
public class OneHundredThirtySixthTimeTests
{
    static readonly string Jwt = "eyJhbGciOiJSUzI1NiJ9." + new string('A', 300) + "." + new string('B', 100);

    // The line the book names the row that holds the key by: what the file looked at has to say.
    static int Named(string dir, string file)
    {
        var wb = new Workbook($"table t from \"{file}\"\n  mask secrets\n", dir);
        var at = wb.Query("t where secret(display) is not empty show at");
        var place = System.Text.RegularExpressions.Regex.Match(at, System.Text.RegularExpressions.Regex.Escape(file) + @":(\d+)");
        Assert.True(place.Success, at);
        return int.Parse(place.Groups[1].Value);
    }

    [Fact]
    public void A_row_of_JSON_looked_at_is_said_by_the_line_the_book_names_it_by()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "h.jsonl"), "{\"display\":\"one\",\"n\":1}\n{\"display\":\"two\",\"n\":2}\n{\"display\":\"" + Jwt + "\",\"n\":3}\n{\"display\":\"four\",\"n\":4}\n", new UTF8Encoding(false));
        Assert.Equal(3, Named(dir, "h.jsonl"));
        Assert.Contains("(the first: line 3)", Inspector.Describe(Path.Combine(dir, "h.jsonl")));
    }

    [Fact]
    public void So_is_one_after_a_blank_line_and_a_cell_of_two_lines()
    {
        var dir = TestDirs.New();
        // (Rows of JSON: a blank line is no row, and a text of two lines takes two lines of the CSV made of it.)
        File.WriteAllText(Path.Combine(dir, "h.jsonl"), "{\"display\":\"one\\nmore\",\"n\":1}\n\n{\"display\":\"two\",\"n\":2}\n{\"display\":\"" + Jwt + "\",\"n\":3}\n", new UTF8Encoding(false));
        Assert.Equal(4, Named(dir, "h.jsonl"));
        Assert.Contains("(the first: line 4)", Inspector.Describe(Path.Combine(dir, "h.jsonl")));
        // (A CSV file: its line of names is 1, and a cell in quotes that runs over two lines takes them.)
        File.WriteAllText(Path.Combine(dir, "h.csv"), "n,display\n1,\"one\nmore\"\n2,two\n3," + Jwt + "\n", new UTF8Encoding(false));
        Assert.Equal(5, Named(dir, "h.csv"));
        Assert.Contains("(the first: line 5)", Inspector.Describe(Path.Combine(dir, "h.csv")));
    }

    // (Looked at after §11.522, and found as they should be: a text read by a format, a pattern or sections names a row
    // by the line it begins on, whatever empty lines and lines that go on a row stand above it. Kept as a check.)
    [Fact]
    public void A_row_of_a_text_read_by_a_pattern_is_named_by_the_line_of_the_file_it_begins_on()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"),
            "header that is no row\n" +
            "\n" +
            "[2026-12-01 10:00:00] one\n" +
            "  continued\n" +
            "\n" +
            "[2026-12-01 10:00:01] two\n" +
            "\n" +
            "\n" +
            "[2026-12-01 10:00:02] three\r\n" +
            "[2026-12-01 10:00:03] four\n", new UTF8Encoding(false));
        string Places(string book)
        {
            var wb = new Workbook(book, dir);
            return string.Join(" | ", wb.Tables.Where(t => t.Decl.SourceFile != null || t.Decl.LinesOf != null).Select(t => t.Name + ": " + string.Join(" ", Enumerable.Range(0, t.RowCount).Select(r => wb.PlaceName(t, r)))))
                + " // " + string.Join("; ", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));
        }
        File.WriteAllText(Path.Combine(dir, "sec.log"), "top\n\n>>> start a\n  x: 1\n\n  y: 2\n<<< end\n\n>>> start b\n  x: 3\n<<< end\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "plain.txt"), "alpha\n\nbeta\n\n\ngamma\n", new UTF8Encoding(false));
        Assert.Equal("logs: app.log:1 app.log:3 app.log:6 app.log:9 app.log:10 // ", Places("table logs from \"app.log\"\n  format \"[{time:datetime}] {message}\"\n"));
        Assert.Equal("logs: app.log:1 app.log:3 app.log:6 app.log:9 app.log:10 // ", Places("table logs from \"app.log\"\n  pattern \"^\\[(?<time>[^\\]]+)\\] (?<message>.*)$\"\n"));
        Assert.Equal("s: sec.log:3 sec.log:9 | l: sec.log:4 sec.log:6 sec.log:10 // ", Places("table s from \"sec.log\"\n  start \">>> start {name}\"\n  end \"<<< end\"\ntable l from s lines \"^\\s+(?<k>\\w+): (?<v>\\d+)\"\n"));
        Assert.Equal("p: plain.txt:1 plain.txt:3 plain.txt:6 // ", Places("table p from \"plain.txt\"\n  pattern \"^(?<w>\\w+)$\"\n"));
        // (And the file looked at says the same lines.)
        var said = Inspector.Describe(Path.Combine(dir, "app.log"));
        Assert.Contains("line 6: [2026-12-01 10:00:01] two", said);
        Assert.Contains("line 9: [2026-12-01 10:00:02] three", said);
    }

    // (DESIGN.md §11.522: the book named the rows stock.txt:2, :3 and :4, the lines of the CSV made of the file, where
    // they stand on lines 3, 5 and 6: after the line that rules the names off, and after an empty one.)
    [Fact]
    public void A_row_of_columns_at_fixed_places_is_named_by_its_line_of_the_file()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "stock.txt"),
            "品番    品名                  倉庫      数量      単価  入庫日\r\n" +
            "------  --------------------  ----  ------  --------  ----------\r\n" +
            "A-1001  ボールペン 黒         東京      1200        80  2026-11-04\r\n" +
            "\r\n" +
            "B-2001  コピー用紙 A4 500枚   東京        85       420  2026-11-15\r\n" +
            "C-3001  トナー, K             福岡        12            2026-10-28\r\n", new UTF8Encoding(false));
        var wb = new Workbook("table stock from \"stock.txt\"\n  widths 8, 22, 6, 8, 10, 12\n", dir);
        var t = wb.FindTable("stock")!;
        Assert.Equal(["stock.txt:3", "stock.txt:5", "stock.txt:6"], Enumerable.Range(0, t.RowCount).Select(r => wb.PlaceName(t, r)));
        var said = Inspector.Describe(Path.Combine(dir, "stock.txt"));
        Assert.True(said.Contains("単価: number, 1 empty (line 6)"), said);
        // (A place names its row: the line of the file, and a line that is no row names none.)
        var marked = new Workbook("table stock from \"stock.txt\"\n  widths 8, 22, 6, 8, 10, 12\nmark last = first(stock where 品番 = \"C-3001\")\nmark at \"stock.txt:6\"\n", dir);
        Assert.DoesNotContain(marked.Diagnostics, d => d.Severity != Severity.Info);
        Assert.Contains("C-3001", marked.Query("stock where at = last.at show 品番"));
        Assert.Contains(new Workbook("table stock from \"stock.txt\"\n  widths 8, 22, 6, 8, 10, 12\nmark at \"stock.txt:4\"\n", dir).Diagnostics, d => d.Severity != Severity.Info);
        // (The lines a page is written out with as its evidence are those of the file: the row marked, the two above it.)
        var paged = new Workbook("table stock from \"stock.txt\"\n  widths 8, 22, 6, 8, 10, 12\n  mark where 単価 is empty\n\npage p\n  {{ count(stock) }} 行。\n", dir);
        var page = CsvExport.Page(paged, paged.Decl.Pages[0], evidence: true);
        Assert.True(page.Contains("stock.txt:6") && System.Text.RegularExpressions.Regex.IsMatch(page, @">\s*6\b.*C-3001") && System.Text.RegularExpressions.Regex.IsMatch(page, @"\b5\b.*B-2001"), page);
        // (Named by the book, the first line a row: the lines of the file as they stand, and nothing written beside.)
        File.WriteAllText(Path.Combine(dir, "codes.dat"), "0001TOKYO     open\n\n0002OSAKA     closed\n", new UTF8Encoding(false));
        var named = new Workbook("table shops from \"codes.dat\"\n  widths 4, 10, 6\n  names code, city, note\n  col code : text\n", dir);
        var shops = named.FindTable("shops")!;
        Assert.Equal(["codes.dat:1", "codes.dat:3"], Enumerable.Range(0, shops.RowCount).Select(r => named.PlaceName(shops, r)));
    }
}
