using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Soro.Tests;

/// <summary>
/// A page written out as a Word document (roadmap A5, DESIGN.md §11.251): made here from the page's Markdown, a zip of
/// XML with its charts as pictures in it. Held here by what the file holds; that Word opens it without repair and how
/// it looks was seen in Word itself (tools/Check-Docx.ps1).
/// </summary>
public class PageAsDocxTests
{
    public const string Book = """
        table t
          key 月
          col 月 : text
          col n : int
          - 1月, 3
          - 2月, 5

        chart 推移 from t
          kind bar
          y *

        page 報告
          # 報告

          合計は **{{ sum(t.n) }}** で、*斜体*、~~消した~~、`code & <tag>`、H~2~O、x^2^、
          続きの行。[Soro](https://github.com/yotsuda/soro) と [隣のファイル](other.md) と ![絵](https://example.com/a.png)。<script>alert(1)</script>

          {{ 推移 }}

          {{ t }}

          ## リスト

          - 一つ目
          - 二つ目
            - 中の項目
            - [x] 済んだこと
          - 三つ目

            項目の中の段落。

          5. 五番から
          6. 六番

          > 引用の文。
          >
          > - 引用の中の項目

          ~~~
          a < b && c
            indented	tab
          ~~~

          | 左 | 中 | 右 |
          |:---|:---:|---:|
          | a | b | 1 |
          | **太い** | `x` | 22 |

          ---

          脚注のある文[^1]。

          [^1]: 脚注の中身。
        """;

    static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    static (Dictionary<string, byte[]> Parts, XDocument Document) Open(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var parts = zip.Entries.ToDictionary(e => e.FullName, e => { using var s = e.Open(); using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); });
        // (Every part of XML is XML that reads.)
        foreach (var (name, bytes) in parts)
            if (name.EndsWith(".xml") || name.EndsWith(".rels")) XDocument.Parse(System.Text.Encoding.UTF8.GetString(bytes));
        return (parts, XDocument.Parse(System.Text.Encoding.UTF8.GetString(parts["word/document.xml"])));
    }

    static string TextOf(XElement e) => string.Concat(e.Descendants(W + "t").Select(t => t.Value));

    [Fact]
    public void A_page_as_a_Word_document_holds_its_headings_tables_lists_and_charts()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "b.soro");
        // (A PNG of 400 by 200 dots, as far as its head says.)
        byte[] png = new byte[32];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0x01, 0x90, 0, 0, 0, 0xC8 }.CopyTo(png, 0);
        var written = TabExport.Write(new Workbook(Book, dir), book, "報告", Path.Combine(dir, "報告.docx"), painter: _ => (png, "<svg/>"));
        Assert.Null(written.Error);
        Assert.True(written.Page);
        Assert.Empty(written.Pictures);
        Assert.Equal(Path.Combine(dir, "報告.docx"), written.Path);
        Assert.False(Directory.Exists(Path.Combine(dir, "報告.files")));

        var (parts, doc) = Open(written.Path!);
        Assert.Equal(["[Content_Types].xml", "_rels/.rels", "docProps/core.xml", "word/_rels/document.xml.rels", "word/document.xml", "word/media/chart1.png", "word/numbering.xml", "word/styles.xml"], parts.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(png, parts["word/media/chart1.png"]);
        var body = doc.Root!.Element(W + "body")!;
        var paragraphs = body.Elements(W + "p").ToList();
        string Style(XElement p) => p.Element(W + "pPr")?.Element(W + "pStyle")?.Attribute(W + "val")?.Value ?? "";

        // Headings in Word's own styles.
        Assert.Equal(["Heading1:報告", "Heading2:リスト"], paragraphs.Where(p => Style(p).StartsWith("Heading")).Select(p => $"{Style(p)}:{TextOf(p)}"));

        // What the text quotes is put in; its marks are the run's look; raw HTML is text.
        var first = paragraphs[1];
        Assert.Equal("合計は 8 で、斜体、消した、code & <tag>、H2O、x2、続きの行。Soro と 隣のファイル と 絵。<script>alert(1)</script>", TextOf(first));
        XElement RunOf(string text) => first.Descendants(W + "r").First(r => TextOf(r) == text);
        Assert.NotNull(RunOf("8").Element(W + "rPr")!.Element(W + "b"));
        Assert.NotNull(RunOf("斜体").Element(W + "rPr")!.Element(W + "i"));
        Assert.NotNull(RunOf("消した").Element(W + "rPr")!.Element(W + "strike"));
        Assert.Equal("Consolas", RunOf("code & <tag>").Element(W + "rPr")!.Element(W + "rFonts")!.Attribute(W + "ascii")!.Value);
        Assert.Equal("subscript", RunOf("2").Element(W + "rPr")!.Element(W + "vertAlign")!.Attribute(W + "val")!.Value);
        // (A line of the text that ends between two letters of Japanese puts no blank between them.)
        Assert.Contains("、続きの行", TextOf(first));

        // A link to the web is one Word follows; one to a file beside the page is its words; a picture pointed at is not fetched.
        string rels = System.Text.Encoding.UTF8.GetString(parts["word/_rels/document.xml.rels"]);
        Assert.Contains("Target=\"https://github.com/yotsuda/soro\" TargetMode=\"External\"", rels);
        Assert.DoesNotContain("other.md", rels);
        Assert.DoesNotContain("example.com", rels);
        Assert.Equal("Soro", TextOf(Assert.Single(first.Elements(W + "hyperlink"))));

        // The chart, a picture in the document, as wide as it is (400 dots).
        var drawing = Assert.Single(doc.Descendants(W + "drawing"));
        Assert.Contains("cx=\"3810000\" cy=\"1905000\"", drawing.ToString(SaveOptions.DisableFormatting));
        Assert.Contains("rPic1", drawing.ToString());
        Assert.Contains("Target=\"media/chart1.png\"", rels);
        // (Its line is gone; its numbers stay under it.)
        Assert.DoesNotContain("chart: 推移", TextOf(body));

        // Tables: the chart's numbers, the table quoted, and the one written in the text, to the sides it says.
        var tables = body.Elements(W + "tbl").ToList();
        Assert.Equal(3, tables.Count);
        var own = tables[2];
        Assert.Equal(["左|中|右", "a|b|1", "太い|x|22"], own.Elements(W + "tr").Select(r => string.Join("|", r.Elements(W + "tc").Select(TextOf))));
        Assert.NotNull(own.Elements(W + "tr").First().Element(W + "trPr")!.Element(W + "tblHeader"));
        Assert.Equal(["", "center", "right"], own.Elements(W + "tr").ElementAt(1).Elements(W + "tc").Select(c => c.Element(W + "p")!.Element(W + "pPr")!.Element(W + "jc")?.Attribute(W + "val")!.Value ?? ""));

        // Lists: marks by Word's numbering, an item in an item a level in, a list of numbers from where it says.
        (string Id, string Level) Num(XElement p) => p.Element(W + "pPr")?.Element(W + "numPr") is { } n ? (n.Element(W + "numId")!.Attribute(W + "val")!.Value, n.Element(W + "ilvl")!.Attribute(W + "val")!.Value) : ("", "");
        var items = paragraphs.Where(p => Num(p).Id != "").Select(p => $"{Num(p).Id}/{Num(p).Level}:{TextOf(p)}").ToList();
        Assert.Equal(["1/0:一つ目", "1/0:二つ目", "1/1:中の項目", "1/1:☑ 済んだこと", "1/0:三つ目", "2/0:五番から", "2/0:六番", "1/0:引用の中の項目"], items);
        string numbering = System.Text.Encoding.UTF8.GetString(parts["word/numbering.xml"]);
        Assert.Contains("<w:num w:numId=\"2\"><w:abstractNumId w:val=\"1\"/><w:lvlOverride w:ilvl=\"0\"><w:startOverride w:val=\"5\"/>", numbering);
        // (A paragraph of an item under its first line: in with it, without a mark.)
        var inItem = paragraphs.Single(p => TextOf(p) == "項目の中の段落。");
        Assert.Equal(("", "420"), (Num(inItem).Id, inItem.Element(W + "pPr")!.Element(W + "ind")!.Attribute(W + "left")!.Value));

        // A quote has a line down its left; code is in its style, a line a paragraph, blanks and marks as written.
        Assert.NotNull(paragraphs.Single(p => TextOf(p) == "引用の文。").Element(W + "pPr")!.Element(W + "pBdr")!.Element(W + "left"));
        var code = paragraphs.Where(p => Style(p) == "Code").ToList();
        Assert.Equal(["a < b && c", "  indentedtab"], code.Select(TextOf));
        Assert.NotNull(code[1].Descendants(W + "tab").SingleOrDefault());

        // The footnote: its number raised in the text, and its words at the end under a line.
        Assert.Equal("脚注のある文1。", TextOf(paragraphs.Single(p => TextOf(p).StartsWith("脚注のある文"))));
        Assert.Equal("1 脚注の中身。", TextOf(paragraphs.Last(p => TextOf(p).Length > 0)));

        // The same page is the same file, byte for byte; and written again over what Soro wrote.
        var again = TabExport.Write(new Workbook(Book, dir), book, "報告", Path.Combine(dir, "again.docx"), painter: _ => (png, "<svg/>"));
        Assert.Equal(File.ReadAllBytes(written.Path!), File.ReadAllBytes(again.Path!));
        Assert.Null(TabExport.Write(new Workbook(Book, dir), book, "報告", written.Path, painter: _ => (png, "<svg/>")).Exists);
    }

    [Fact]
    public void A_chart_that_cannot_be_drawn_stays_its_line_and_its_numbers()
    {
        var dir = TestDirs.New();
        var written = TabExport.Write(new Workbook(Book, dir), Path.Combine(dir, "b.soro"), "報告", Path.Combine(dir, "報告.docx"), painter: _ => null);
        var (parts, doc) = Open(written.Path!);
        Assert.Contains("chart: 推移", TextOf(doc.Root!));
        Assert.Empty(doc.Descendants(W + "drawing"));
        Assert.DoesNotContain(parts.Keys, k => k.StartsWith("word/media/"));
    }

    [Fact]
    public void A_cell_of_one_thing_is_not_broken_over_two_lines_in_Word_either()
    {
        // (Word breaks after a hyphen as a browser does: `2026-12-` over `19`. DESIGN.md §11.477.)
        var dir = TestDirs.New();
        const string book = """
            page p
              | day | file | note |
              |---|---|---|
              | 2026-12-19 | `ingest-20261220.log:634` | the job ended before it began |
            """;
        var written = TabExport.Write(new Workbook(book, dir), Path.Combine(dir, "b.soro"), "p", Path.Combine(dir, "p.docx"));
        Assert.Null(written.Error);
        var (_, doc) = Open(written.Path!);
        var cells = doc.Descendants(W + "tc").ToList();
        Assert.Equal(["day", "file", "note", "2026-12-19", "ingest-20261220.log:634"], cells.Where(c => c.Element(W + "tcPr")!.Element(W + "noWrap") != null).Select(TextOf));
        Assert.Equal("the job ended before it began", TextOf(cells[^1]));
        // (After the shade of a cell of the first row, where Word reads it.)
        Assert.Equal(["tcW", "shd", "noWrap"], cells[0].Element(W + "tcPr")!.Elements().Select(e => e.Name.LocalName));
        // (A table that fits the page is laid out by Word.)
        Assert.Equal("autofit", doc.Descendants(W + "tblLayout").Single().Attribute(W + "type")!.Value);
    }

    [Fact]
    public void The_columns_of_a_table_too_wide_for_the_page_are_as_wide_as_what_is_not_broken_and_the_sentences_take_the_rest()
    {
        // (Word narrows every column of a table that does not fit, and breaks a date whatever `noWrap` says: seen in
        // Word 16, of seven columns. The widths are set here then. DESIGN.md §11.480.)
        var dir = TestDirs.New();
        const string book = """
            page p
              | day | at | file | queue | took | note | what was done |
              |---|---|---|---|---:|---|---|
              | 2026-12-19 | 2026-12-19 14:02:11 | `ingest-20261220.log:634` | operations-east | 1,200 ms | the job ended before it began, and the next one waited for it | restarted by hand after the queue was drained |
              | 2026-12-20 | 2026-12-20 09:15:40 | `ingest-20261220.log:1201` | operations-west | 85 ms | nothing to say | nothing |
            """;
        var written = TabExport.Write(new Workbook(book, dir), Path.Combine(dir, "b.soro"), "p", Path.Combine(dir, "p.docx"));
        Assert.Null(written.Error);
        var (_, doc) = Open(written.Path!);
        Assert.Equal("fixed", doc.Descendants(W + "tblLayout").Single().Attribute(W + "type")!.Value);
        var grid = doc.Descendants(W + "gridCol").Select(g => int.Parse(g.Attribute(W + "w")!.Value)).ToList();
        // As wide as the page between its margins at most, and each cell as wide as its column.
        Assert.Equal(7, grid.Count);
        Assert.InRange(grid.Sum(), 9000, 11906 - 2 * 1134);
        Assert.Equal(grid.Sum().ToString(), doc.Descendants(W + "tblW").Single().Attribute(W + "w")!.Value);
        Assert.Equal(grid, doc.Descendants(W + "tr").Last().Elements(W + "tc").Select(c => int.Parse(c.Element(W + "tcPr")!.Element(W + "tcW")!.Attribute(W + "w")!.Value)));
        // In the page's letters the dates, the place and the longest words are wider together than the page: the table
        // is set in smaller ones, every run of it saying the size (in half points).
        int size = doc.Descendants(W + "tbl").Single().Descendants(W + "r").Select(r => r.Element(W + "rPr")?.Element(W + "sz")?.Attribute(W + "val")?.Value).Distinct().Single() is { } said ? int.Parse(said) : 21;
        Assert.InRange(size, 15, 19);
        // A date of ten letters is 1,073 twips wide at 10.5 pt (eight digits and two hyphens of Segoe UI), a date and
        // a time 1,915, the place as code 2,772: each column holds its own at that size, with the room at its sides.
        string widths = $"{string.Join(" ", grid)} at {size / 2.0} pt";
        Assert.True(grid[0] >= 1073 * size / 21 + 220 && grid[1] >= 1915 * size / 21 + 220 && grid[2] >= 2772 * size / 21 + 220, widths);
        // (The queue, words joined by a hyphen, is broken after it: no wider than its longer part asks, less than a date.)
        Assert.True(grid[3] < grid[0] + 200 && grid[5] > 600 && grid[6] > 600, widths);
        // (Nothing in a paragraph of the document outside the table says a size.)
        Assert.Empty(doc.Root!.Element(W + "body")!.Elements(W + "p").SelectMany(p => p.Descendants(W + "sz")));
    }

    [Fact]
    public void A_table_a_little_too_wide_keeps_the_letters_of_the_page_and_its_sentences_have_what_its_dates_leave()
    {
        var dir = TestDirs.New();
        const string book = """
            page p
              | day | at | note |
              |---|---|---|
              | 2026-12-19 | 2026-12-19 14:02:11 | the job ended before it began, and the next one waited for it until the queue was drained by hand, which took the whole of the morning |
            """;
        var written = TabExport.Write(new Workbook(book, dir), Path.Combine(dir, "b.soro"), "p", Path.Combine(dir, "p.docx"));
        var (_, doc) = Open(written.Path!);
        Assert.Equal("fixed", doc.Descendants(W + "tblLayout").Single().Attribute(W + "type")!.Value);
        Assert.Empty(doc.Descendants(W + "sz"));
        var grid = doc.Descendants(W + "gridCol").Select(g => int.Parse(g.Attribute(W + "w")!.Value)).ToList();
        // The whole of the page between its margins, and the sentence has all that the two dates leave.
        Assert.InRange(grid.Sum(), 11906 - 2 * 1134 - 3, 11906 - 2 * 1134);
        Assert.True(grid[0] is >= 1293 and < 1500 && grid[1] is >= 2135 and < 2400 && grid[2] > 5500, string.Join(" ", grid));
    }

    [Fact]
    public void Every_element_of_a_paragraph_and_a_run_is_in_the_order_Word_reads()
    {
        // (Word opens a paragraph whose properties are out of the order of its schema, mostly; a stricter reader does not.)
        var dir = TestDirs.New();
        var written = TabExport.Write(new Workbook(Book, dir), Path.Combine(dir, "b.soro"), "報告", Path.Combine(dir, "報告.docx"), sources: true, evidence: true);
        var (_, doc) = Open(written.Path!);
        string[] ofParagraph = ["pStyle", "keepNext", "keepLines", "numPr", "pBdr", "shd", "spacing", "ind", "jc", "outlineLvl"];
        string[] ofRun = ["rFonts", "b", "bCs", "i", "iCs", "strike", "color", "sz", "szCs", "highlight", "u", "shd", "vertAlign"];
        foreach (var (name, order) in new[] { ("pPr", ofParagraph), ("rPr", ofRun) })
            foreach (var how in doc.Descendants(W + name))
            {
                var at = how.Elements().Select(e => Array.IndexOf(order, e.Name.LocalName)).ToList();
                Assert.DoesNotContain(-1, at);
                Assert.Equal(at.Order(), at);
            }
        // (No text holds what XML cannot.)
        Assert.DoesNotMatch(new Regex(@"[\x00-\x08\x0B\x0C\x0E-\x1F]"), doc.ToString());
    }

    [Fact]
    public void A_Word_document_is_of_a_page_and_charts_are_not_attached_to_it()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "b.soro");
        Assert.Contains("written as CSV", TabExport.Write(new Workbook(Book, dir), book, "t", Path.Combine(dir, "t.docx"), sources: true).Error);
        Assert.Contains("HTML, PDF and Word draw them in the page", TabExport.Write(new Workbook(Book, dir), book, "報告", Path.Combine(dir, "報告.docx"), attachCharts: true).Error);
        Assert.Contains(".docx", TabExport.PageKinds);
    }
}
