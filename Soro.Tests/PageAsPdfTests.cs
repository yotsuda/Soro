namespace Soro.Tests;

/// <summary>
/// A page written out as one HTML file, or a PDF printed from it by a browser of the machine (Soro-Lab F0031, DESIGN.md
/// §11.204): a student hands in a PDF, and turned the Markdown into one by hand, through a template and Edge.
/// </summary>
public class PageAsPdfTests
{
    const string Book = """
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

          合計は {{ sum(t.n) }}。<script>alert(1)</script>

          {{ 推移 }}

          {{ t }}
        """;

    [Fact]
    public void A_page_as_HTML_is_one_file_with_its_charts_drawn_in_it_and_no_HTML_of_its_own_text()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "b.soro");
        TabExport.Painter painter = _ => ([1, 2, 3], "<?xml version=\"1.0\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\"><text>drawn</text></svg>");
        var written = TabExport.Write(new Workbook(Book, dir), book, "報告", Path.Combine(dir, "報告.html"), painter: painter);
        Assert.Null(written.Error);
        Assert.True(written.Page);
        Assert.Empty(written.Pictures);
        string html = File.ReadAllText(written.Path!);
        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("<title>報告</title>", html);
        Assert.Contains("<h1", html);
        Assert.Contains("合計は 8", html);
        // The chart is drawn in its place, its SVG in the file (no picture beside it), without the XML declaration.
        Assert.Contains("<figure role=\"img\" aria-label=\"推移\"><svg", html);
        Assert.Contains("<text>drawn</text>", html);
        Assert.DoesNotContain("<?xml", html);
        Assert.DoesNotContain("SOROCHART", html);
        Assert.False(Directory.Exists(Path.Combine(dir, "報告.files")));
        // A table quoted is a table; HTML written in the page's text is text.
        Assert.Contains("<table>", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        // (Written again over itself: it is Soro's.)
        Assert.Null(TabExport.Write(new Workbook(Book, dir), book, "報告", Path.Combine(dir, "報告.html"), painter: painter).Error);
    }

    [Fact]
    public void A_cell_of_one_thing_is_not_broken_over_two_lines_and_a_cell_of_words_is()
    {
        // (A browser breaks after a hyphen: `2026-12-` over `19` in a narrow column. DESIGN.md §11.477.)
        string markdown = "| day | at | file | took | note |\n|---|---|---|--:|---|\n| 2026-12-19 | 2026-12-19 14:02:11 | `ingest-20261220.log:634` | 1,200 ms | the job ended before it began |\n";
        string html = PageHtml.Of(new Workbook("value a = 1", TestDirs.New()), "p", markdown, null, new System.Text.RegularExpressions.Regex("^$"));
        Assert.Contains("<td class=\"one\">2026-12-19</td>", html);
        Assert.Contains("<td class=\"one\">2026-12-19 14:02:11</td>", html);
        Assert.Contains("<td class=\"one\"><code>ingest-20261220.log:634</code></td>", html);
        Assert.Contains("<td class=\"one\" style=\"text-align: right;\">1,200 ms</td>", html);
        Assert.Contains("<td>the job ended before it began</td>", html);
        Assert.Contains(".one { white-space: nowrap; }", html);
        // (A name of words joined by hyphens is broken as words are; a code is not. And on paper a line of code that is
        // too long goes on below: nothing scrolls there.)
        Assert.Equal([true, false, false, false, false, true], new[] { "a&amp;b", "", "two words", new string('x', 41), "operations-east", "INV-2026-000123" }.Select(PageHtml.OneThing));
        Assert.Contains("pre { white-space: pre-wrap; overflow-wrap: anywhere; }", html);
    }

    [Fact]
    public void A_chart_that_cannot_be_drawn_stays_its_line()
    {
        var dir = TestDirs.New();
        var written = TabExport.Write(new Workbook(Book, dir), Path.Combine(dir, "b.soro"), "報告", Path.Combine(dir, "報告.html"), painter: _ => null);
        string html = File.ReadAllText(written.Path!);
        Assert.Contains("chart: 推移", html);
        Assert.DoesNotContain("<figure", html);
    }

    [Fact]
    public void A_page_as_PDF_is_printed_by_a_browser_of_the_machine_or_said_why_not()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "b.soro");
        if (PageHtml.Browser() == null) return;      // (A machine without Edge, Chrome or Chromium.)
        var (pdf, error) = PageHtml.Print(PageHtml.Of(new Workbook(Book, dir), "報告", "# 報告\n\n合計は 8。\n", null, new System.Text.RegularExpressions.Regex("^$")));
        Assert.True(error == null, error);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf!, 0, 4));

        var written = TabExport.Write(new Workbook(Book, dir), book, "報告", Path.Combine(dir, "報告.pdf"));
        Assert.Null(written.Error);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(written.Path!), 0, 4));
        // (What it was printed from is not left behind.)
        Assert.False(File.Exists(Path.Combine(dir, "報告.html")));
    }

    [Fact]
    public void A_page_printed_to_PDF_fetches_nothing_its_text_points_at()
    {
        // (A picture written in a page's text, at an address that listens: the browser that prints is not to ask it. A page
        // that went out would tell the address it was printed, and what it is named. DESIGN.md §11.227.)
        if (PageHtml.Browser() == null) return;
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            var dir = TestDirs.New();
            string markdown = $"# 報告\n\n![図](http://127.0.0.1:{port}/seen.png)\n\n<img src=\"http://127.0.0.1:{port}/raw.png\">\n";
            string html = PageHtml.Of(new Workbook(Book, dir), "報告", markdown, null, new System.Text.RegularExpressions.Regex("^$"));
            Assert.Contains("Content-Security-Policy", html);
            var (pdf, error) = PageHtml.Print(html);
            Assert.True(error == null, error);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf!, 0, 4));
            Assert.False(listener.Pending(), "the browser that printed the page asked the address in its text");
        }
        finally { listener.Stop(); }
    }

    [Fact]
    public void Only_a_page_is_written_as_HTML_or_PDF()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "b.soro");
        File.WriteAllText(book, Book);
        Assert.Contains("the output must be a .csv file", Soro.Mcp.BookTools.ExportTab(book, "t", Path.Combine(dir, "t.pdf"), false));
        Assert.Contains("as one HTML file", Soro.Mcp.BookTools.ExportTab(book, "報告", Path.Combine(dir, "報告.html"), false));
        Assert.Contains("must be an .md file (Markdown), .html (one HTML file), .pdf or .docx (a Word document)", Soro.Mcp.BookTools.ExportTab(book, "報告", Path.Combine(dir, "報告.txt"), false));
    }
}
