using Soro.Syntax;

namespace Soro;

/// <summary>
/// One tab of a book written out by itself, beside the book (`BOOK-TAB.md`, `BOOK-TAB.csv`) or where it is said: a page
/// as Markdown, what its texts quote put in as the preview shows it; a table or a view as a CSV file of its values.
/// The same for the preview's Export button, `soro export --tab` and soro_export. (A page was copied out of an answer
/// by hand to be sent on, the `| ` before its lines taken off, and changed on the way. Soro-Lab F0009.)
/// </summary>
public static class TabExport
{
    /// <summary>
    /// What came of it. <paramref name="Path"/>: where it was written (null: not written). <paramref name="Exists"/>: a
    /// file is there that Soro did not write as it is, and it was not said to write over it. <paramref name="Error"/>:
    /// why else not. Of a page: its <paramref name="Markdown"/> as written, and what it quotes that was not answered or
    /// does not hold (<paramref name="Findings"/>). Of a table or a view: how many <paramref name="Rows"/>.
    /// </summary>
    public sealed record Written(string? Path, bool Page = false, int? Rows = null, string? Markdown = null, IReadOnlyList<Diagnostic>? Findings = null, string? Exists = null, string? Error = null)
    {
        /// <summary>Of a page: the pictures of the charts it quotes, written beside it (`PAGE.files/CHART.png`, and `.svg`).</summary>
        public IReadOnlyList<string> Pictures { get; init; } = [];

        /// <summary>Of a page: each chart it quotes that was drawn, by its name, and its PNG (in the order the page quotes them).</summary>
        public IReadOnlyList<(string Chart, string Png)> Charts { get; init; } = [];
    }

    /// <summary>A chart as a picture: its PNG, and its SVG. What draws one is handed over (Soro.Charts): the core draws nothing.</summary>
    /// <summary>Null: no picture could be made here (the library that draws is not for this machine): the chart is then its numbers alone, as it reads anywhere.</summary>
    public delegate (byte[] Png, string Svg)? Painter(Chart chart);

    // The line that says a chart, in a page with what it quotes put in (Workbook.ChartCaption): the name as Markdown has it.
    static readonly System.Text.RegularExpressions.Regex ChartLine = new(@"^\*\*chart: (.+?)\*\* \([^\n]*\)[ \t]*$", System.Text.RegularExpressions.RegexOptions.Multiline);

    /// <summary>The name of a chart as the name of a file: without what a file's name cannot hold.</summary>
    static string FileName(string chart) => System.Text.RegularExpressions.Regex.Replace(chart, @"[\\/:*?""<>|\s]+", "-");

    /// <summary>The ends a page may be written as: Markdown, one HTML file, a PDF, a Word document.</summary>
    public static readonly string[] PageKinds = [".md", ".html", ".htm", ".pdf", ".docx"];

    /// <summary>".html", ".pdf" or ".docx" when a page written to <paramref name="path"/> is HTML, a PDF or a Word document; null when it is Markdown.</summary>
    static string? AsHtml(string path) => System.IO.Path.GetExtension(path).ToLowerInvariant() switch { ".html" or ".htm" => ".html", ".pdf" => ".pdf", ".docx" => ".docx", _ => null };

    /// <summary>The tabs there are to write out: the tables, the views, the pages.</summary>
    public static string[] Tabs(Workbook book) =>
        [.. book.Tables.Select(t => t.Name).Concat(Variants.Views(book).Select(v => v.Name)).Concat(book.Decl.Pages.Select(g => g.Name))];

    /// <summary>The pages of a book, by their names.</summary>
    public static string[] Pages(Workbook book) => [.. book.Decl.Pages.Select(g => g.Name)];

    /// <summary>Where a tab is written when no place is said: beside the book, `BOOK-TAB.md` of a page, `BOOK-TAB.csv` of a table or a view.</summary>
    public static string PathOf(Workbook book, string bookPath, string tab) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(bookPath)) ?? ".", $"{Path.GetFileNameWithoutExtension(bookPath)}-{tab}.{(book.Decl.Pages.Any(g => g.Name == tab) ? "md" : "csv")}");

    /// <summary>
    /// <paramref name="painter"/>: of a page, each chart it quotes is written as a picture beside it, in the folder
    /// `PAGE.files` (PNG, and SVG), and the page shows it there, `![NAME](PAGE.files/NAME.png)`, over its numbers (which
    /// stay: for one who cannot see the picture), in the place of the line that says it is a chart. Without it, a
    /// chart is that line and its numbers.
    /// <paramref name="attachCharts"/>: the pictures are written the same, but the page keeps the line that says each chart
    /// (`**chart: NAME** (bar, 円)`) and links no picture: for where the pictures go beside the text, as files attached to
    /// a message (a chat shows a link to a picture on this machine as its path). Of a page as Markdown only.
    /// <paramref name="sources"/>: of a page, each number it quotes has a footnote that says what it was worked out from
    /// (DESIGN.md §11.230). <paramref name="evidence"/>: of a page, after it the rows it rests on, as their files have
    /// them (DESIGN.md §11.231).
    /// <paramref name="refused"/>: why a file may not be written where it is said (null: it may), as soro-mcp keeps to the
    /// folders its client works in: asked of the file and of each picture beside it, before anything is written.
    /// </summary>
    public static Written Write(Workbook book, string bookPath, string tab, string? output = null, bool overwrite = false, bool guardFormulas = false, Painter? painter = null, bool attachCharts = false, bool sources = false, bool evidence = false, Func<string, string?>? refused = null)
    {
        var table = book.FindTable(tab);
        var view = table == null ? Variants.Views(book).FirstOrDefault(v => v.Name == tab) : null;
        var page = table == null && view == null ? book.Decl.Pages.FirstOrDefault(g => g.Name == tab) : null;
        if (table == null && view == null && page == null) return new Written(null, Error: $"The book has no table, view or page '{tab}'.");
        var path = Path.GetFullPath(output is { Length: > 0 } ? output : PathOf(book, bookPath, tab));
        // (What the page says is written out with it, `page NAME attach sources, evidence`, whoever writes it out; what
        // is asked for here, for this once, beside it. DESIGN.md §11.491.)
        sources |= page?.Sources == true;
        evidence |= page?.Evidence == true;
        if ((sources || evidence) && page == null) return new Written(null, Error: $"'{tab}' is a {(table != null ? "table" : "view")}, written as CSV: {(sources ? "footnotes of sources are" : "the evidence is")} of a page.");
        if (attachCharts && (page == null || AsHtml(path) != null))
            return new Written(null, Error: page == null ? $"'{tab}' is a {(table != null ? "table" : "view")}, written as CSV: it has no charts to attach." : "Charts are attached to a page written as Markdown (.md): HTML, PDF and Word draw them in the page.");
        try
        {
            // Never over a file the book reads: that would be its data written over with what was made of it.
            // (Nor over the book, nor a book it uses; by where each is on the disk: Exported.OfTheBook.)
            if (Exported.OfTheBook(book, bookPath, path) is { } its) return new Written(null, Error: its);
            // (And as what it is: a page as Markdown, HTML, PDF or Word, a table as CSV. Asked here, of every way out: the
            // editor's asked for no ending, and a page went where a file of any kind was.)
            if (!(page != null ? PageKinds : [".csv"]).Any(kind => path.EndsWith(kind, StringComparison.OrdinalIgnoreCase)))
                return new Written(null, Error: $"'{tab}' is a {(page != null ? "page: the output must be an .md, .html, .pdf or .docx file" : "table: the output must be a .csv file")}, not {Path.GetFileName(path)}.");
            if (refused?.Invoke(path) is { } outside) return new Written(null, Error: outside);
            if (!overwrite && !Exported.MayWrite(path)) return new Written(null, Exists: path);
            // (What the page quotes that is said in its place, a `⚠` or a `✗` among its lines: told with the page, to
            // the one who sends it on.)
            List<Diagnostic> Findings()
            {
                var lines = page!.Texts.Select(t => (From: book.LineOf(t.At) + 1, To: book.LineOf(t.At) + 1 + t.Text.Count(ch => ch == '\n'))).ToList();
                return [.. book.QuoteFindings().Where(d => d.Severity != Severity.Info && lines.Any(l => d.Line >= l.From && d.Line <= l.To))];
            }
            // A page as HTML (its charts drawn in it), or as PDF (that HTML printed by a browser of the machine): by what the
            // output is named. (Soro-Lab F0031, DESIGN.md §11.204.)
            if (page != null && AsHtml(path) is { } made)
            {
                string markdown = CsvExport.Page(book, page, sources, evidence);
                // (Or as a Word document, made here: its charts pictures in it. DESIGN.md §11.251.)
                if (made == ".docx")
                {
                    byte[] docx = PageDocx.Of(book, page.Shown, markdown, painter, ChartLine);
                    Exported.Write(path, stream => stream.Write(docx));
                    return new Written(path, Page: true, Markdown: markdown, Findings: Findings());
                }
                string html = PageHtml.Of(book, page.Shown, markdown, painter, ChartLine);
                if (made == ".pdf")
                {
                    var (pdf, error) = PageHtml.Print(html);
                    if (pdf == null) return new Written(null, Error: error);
                    Exported.Write(path, stream => stream.Write(pdf));
                }
                else Exported.Write(path, stream => stream.Write(new System.Text.UTF8Encoding(false).GetBytes(html)));
                return new Written(path, Page: true, Markdown: markdown, Findings: Findings());
            }
            if (page != null)
            {
                string markdown = CsvExport.Page(book, page, sources, evidence);
                var pictures = new List<string>();
                var charts = new List<(string, string)>();
                string folder = System.IO.Path.ChangeExtension(path, null) + ".files", said = System.IO.Path.GetFileName(folder);
                if (painter != null)
                {
                    var quoted = ChartLine.Matches(markdown).Select(m => System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1")).Distinct()
                        .Select(name => book.Charts.FirstOrDefault(c => c.Name == name)).OfType<Chart>().ToList();
                    // (Asked before anything is written: a picture there that is not Soro's stops the page too.)
                    // (And where each would be on the disk: a folder of pictures that is a link led them out of the folders
                    // the page itself had to be in. Code review of 2026-12-22, 5.)
                    foreach (var chart in quoted)
                        foreach (var kind in new[] { ".png", ".svg" })
                        {
                            string picture = System.IO.Path.Combine(folder, FileName(chart.Name) + kind);
                            // (Nor a picture over a file the book reads, whoever says it may be written over: as the page
                            // itself. Code review of 2026-12-26.)
                            if (Exported.OfTheBook(book, bookPath, picture) is { } read) return new Written(null, Error: read);
                            if (refused?.Invoke(picture) is { } elsewhere) return new Written(null, Error: elsewhere);
                            if (!overwrite && !Exported.MayWrite(picture)) return new Written(null, Exists: picture);
                        }
                    if (quoted.Count > 0) Directory.CreateDirectory(folder);
                    foreach (var chart in quoted)
                    {
                        if (painter(chart) is not var (png, svg)) continue;
                        string file = System.IO.Path.Combine(folder, FileName(chart.Name));
                        Exported.Write(file + ".png", stream => stream.Write(png));
                        Exported.Write(file + ".svg", stream => stream.Write(new System.Text.UTF8Encoding(false).GetBytes(svg)));
                        pictures.Add(file + ".png");
                        pictures.Add(file + ".svg");
                        charts.Add((chart.Name, file + ".png"));
                        if (attachCharts) continue;
                        // (Where the page says the chart, `**chart: NAME** (bar, 円)`: the picture in the place of that line, which
                        // says what the picture shows itself, its name, its unit and what its colors are; the numbers stay
                        // under it. A path with a blank in it, in angle brackets. Soro-Lab F0018.)
                        string link = $"{said}/{FileName(chart.Name)}.png";
                        if (link.Contains(' ')) link = $"<{link}>";
                        markdown = ChartLine.Replace(markdown, m => System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1") == chart.Name ? $"![{m.Groups[1].Value}]({link})" : m.Value);
                    }
                }
                Exported.Write(path, stream => { using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), leaveOpen: true); writer.Write(markdown); });
                // The pictures of charts the page quotes no more, as Soro wrote them: taken away once the page is written,
                // and the folder when nothing is left in it. (A chart taken out of the book left its old picture, a
                // calibration line bent at 1.0, beside the page. Soro-Lab F0038.) A file changed since, or not Soro's,
                // stays; what cannot be taken away now stays too, and the page is not failed for it. Nor is anything taken
                // away where nothing may be written.
                if (painter != null && Directory.Exists(folder) && refused?.Invoke(folder) == null)
                    try
                    {
                        foreach (var old in Directory.EnumerateFiles(folder).Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)).ToList())
                            // (No file the book reads is taken away either, whatever the record of what was written here
                            // says of it: as none is written over. Code review of 2026-12-27.)
                            if (!pictures.Contains(old, Workbook.PathComparer) && Exported.Ours(old) && Exported.OfTheBook(book, bookPath, old) == null) File.Delete(old);
                        if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                return new Written(path, Page: true, Markdown: markdown, Findings: Findings()) { Pictures = pictures, Charts = charts };
            }
            int rows = table != null ? CsvExport.Write(book, table, path, guardFormulas) : CsvExport.Write(view!, path, guardFormulas);
            return new Written(path, Rows: rows);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new Written(null, Error: e.Message);
        }
    }
}
