using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Soro;

/// <summary>
/// A page written out as a Word document (.docx): its headings Word's headings, its tables Word's tables, each chart it
/// quotes a picture in it, so that who gets it goes on in Word (a report handed in as Word, a template's styles laid
/// over it). Made here, from the page's Markdown as Markdig reads it: a .docx is a zip of XML, as a workbook is, and
/// nothing of the machine is asked (no Word, no browser). Roadmap A5, DESIGN.md §11.251.
/// </summary>
public static class PageDocx
{
    /// <summary>The bytes of the document: <paramref name="markdown"/> (the page as it is written out, what it quotes put
    /// in), each chart line of it the picture <paramref name="painter"/> draws, in its place. A chart it cannot draw stays its line.</summary>
    public static byte[] Of(Workbook book, string title, string markdown, TabExport.Painter? painter, Regex chartLine)
    {
        var pictures = new List<(string Name, byte[] Png)>();
        string mark = PageHtml.Mark(markdown);
        if (painter != null)
            markdown = chartLine.Replace(markdown, m =>
            {
                string name = Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1");
                if (book.Charts.FirstOrDefault(c => c.Name == name) is not { } chart || painter(chart) is not var (png, _)) return m.Value;
                pictures.Add((name, png));
                return $"{mark}{pictures.Count - 1}{mark}";
            });
        var maker = new Maker(markdown, pictures, mark);
        maker.Blocks(Markdown.Parse(markdown, PageHtml.Pipeline), new Place());

        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Part(string name, string xml) => Bytes(name, new UTF8Encoding(false).GetBytes(xml));
            void Bytes(string name, byte[] bytes)
            {
                // (The same page is the same file, whenever it is written: an entry says no time of its own.)
                var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var to = entry.Open();
                to.Write(bytes);
            }
            const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
            Part("[Content_Types].xml", Head + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"png\" ContentType=\"image/png\"/>"
                + "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>"
                + "<Override PartName=\"/word/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml\"/>"
                + "<Override PartName=\"/word/numbering.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.numbering+xml\"/>"
                + "<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>"
                + "</Types>");
            Part("_rels/.rels", Head + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>"
                + "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>"
                + "</Relationships>");
            Part("docProps/core.xml", Head + "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">"
                + $"<dc:title>{Text(title)}</dc:title></cp:coreProperties>");
            Part("word/document.xml", Head + $"<w:document {Spaces}><w:body>{maker.Body}"
                // (A4, 20 mm round it.)
                + "<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"1134\" w:right=\"1134\" w:bottom=\"1134\" w:left=\"1134\" w:header=\"567\" w:footer=\"567\" w:gutter=\"0\"/></w:sectPr>"
                + "</w:body></w:document>");
            Part("word/styles.xml", Head + Styles);
            Part("word/numbering.xml", Head + maker.Numbering());
            Part("word/_rels/document.xml.rels", Head + maker.Relations());
            for (int i = 0; i < pictures.Count; i++) Bytes($"word/media/chart{i + 1}.png", pictures[i].Png);
        }
        return stream.ToArray();
    }

    const string Spaces = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
        + "xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
        + "xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"";

    // (As wide as the text is between the margins, in twips; and a twip in the units of a picture.)
    const int TextWidth = 11906 - 2 * 1134, PerTwip = 635, PerPixel = 9525;
    // (The room between the side of a cell of a table and its letters.)
    const int CellSide = 110;
    // (The size of the page's letters, in half points: 10.5 pt. And the smaller sizes a table too wide for the page is
    // set in, the largest that fits: see Widths.)
    const int Letters = 21;
    static readonly int[] Smaller = [19, 17, 15];

    // The page's look in Word: the fonts and sizes of the page as HTML (PageHtml), in styles of Word's own names, so that
    // a template's Heading 1 or Word's table of contents takes them.
    static readonly string Styles = "<w:styles xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">"
        + "<w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii=\"Segoe UI\" w:hAnsi=\"Segoe UI\" w:eastAsia=\"Yu Gothic\" w:cs=\"Segoe UI\"/><w:color w:val=\"1B1B1B\"/><w:sz w:val=\"21\"/><w:szCs w:val=\"21\"/></w:rPr></w:rPrDefault>"
        + "<w:pPrDefault><w:pPr><w:spacing w:after=\"140\" w:line=\"320\" w:lineRule=\"auto\"/></w:pPr></w:pPrDefault></w:docDefaults>"
        + "<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/><w:qFormat/></w:style>"
        + Heading(1, 34, 360, "") + Heading(2, 27, 320, "<w:pBdr><w:bottom w:val=\"single\" w:sz=\"6\" w:space=\"3\" w:color=\"CCCCCC\"/></w:pBdr>") + Heading(3, 23, 280, "") + Heading(4, 21, 240, "")
        + "<w:style w:type=\"paragraph\" w:styleId=\"Code\"><w:name w:val=\"Code\"/><w:basedOn w:val=\"Normal\"/><w:qFormat/><w:pPr><w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"F4F4F4\"/><w:spacing w:after=\"0\" w:line=\"260\" w:lineRule=\"auto\"/></w:pPr>"
        + "<w:rPr><w:rFonts w:ascii=\"Consolas\" w:hAnsi=\"Consolas\" w:eastAsia=\"MS Gothic\" w:cs=\"Consolas\"/><w:sz w:val=\"19\"/><w:szCs w:val=\"19\"/></w:rPr></w:style>"
        + "<w:style w:type=\"paragraph\" w:styleId=\"Cell\"><w:name w:val=\"Table Cell\"/><w:basedOn w:val=\"Normal\"/><w:pPr><w:spacing w:before=\"30\" w:after=\"30\" w:line=\"280\" w:lineRule=\"auto\"/></w:pPr></w:style>"
        + "</w:styles>";

    static string Heading(int level, int size, int before, string more) =>
        $"<w:style w:type=\"paragraph\" w:styleId=\"Heading{level}\"><w:name w:val=\"heading {level}\"/><w:basedOn w:val=\"Normal\"/><w:next w:val=\"Normal\"/><w:qFormat/>"
        + $"<w:pPr><w:keepNext/><w:keepLines/>{more}<w:spacing w:before=\"{before}\" w:after=\"120\" w:line=\"280\" w:lineRule=\"auto\"/><w:outlineLvl w:val=\"{level - 1}\"/></w:pPr>"
        + $"<w:rPr><w:b/><w:bCs/><w:sz w:val=\"{size}\"/><w:szCs w:val=\"{size}\"/></w:rPr></w:style>";

    /// <summary>A text as XML holds it: its marks named, and what XML cannot hold (a control character) left out.</summary>
    static string Text(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        foreach (char ch in text)
            switch (ch)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                default: if (ch >= ' ' || ch is '\t' or '\n') sb.Append(ch); break;
            }
        return sb.ToString();
    }

    // How a run is written: what the marks round it say.
    readonly record struct Look(bool Bold = false, bool Italic = false, bool Strike = false, bool Code = false, bool Link = false, bool Marked = false, bool Under = false, int Raised = 0);

    // Where a block stands: how deep in quotes, in which list and how deep (0: in none; and whether it is the line the item's mark
    // stands before), in a cell of a table (to which side, and in its heading).
    readonly record struct Place(int Quote = 0, int Depth = 0, int List = 0, bool Marked = false, bool Cell = false, string? Side = null, bool Head = false);

    sealed class Maker(string markdown, List<(string Name, byte[] Png)> pictures, string mark)
    {
        readonly StringBuilder _body = new();
        readonly List<string> _links = [];
        // (A list of numbers begins where it says, each its own: the numbering of one is not carried on by the next.)
        // (A list of numbers begins where it says, each its own: the numbering of one is not carried on by the next. With
        // the level its items stand at: a list in an item is at a deeper one, and begins there. 2026-12-18 code review, D.)
        readonly List<(int From, int Level)> _starts = [];
        char _last = ' ';
        // (The size of the letters of the table being written, in half points, where it is smaller than the page's:
        // see Widths. 0: the page's.)
        int _size;

        public string Body => _body.ToString();

        public string Numbering()
        {
            var sb = new StringBuilder("<w:numbering xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">");
            foreach (bool numbers in new[] { false, true })
            {
                sb.Append($"<w:abstractNum w:abstractNumId=\"{(numbers ? 1 : 0)}\"><w:multiLevelType w:val=\"hybridMultilevel\"/>");
                for (int level = 0; level < 9; level++)
                    sb.Append($"<w:lvl w:ilvl=\"{level}\"><w:start w:val=\"1\"/><w:numFmt w:val=\"{(numbers ? "decimal" : "bullet")}\"/>")
                      .Append($"<w:lvlText w:val=\"{(numbers ? $"%{level + 1}." : "•◦▪"[level % 3].ToString())}\"/><w:lvlJc w:val=\"left\"/>")
                      .Append($"<w:pPr><w:ind w:left=\"{(level + 1) * Step}\" w:hanging=\"{Step}\"/></w:pPr></w:lvl>");
                sb.Append("</w:abstractNum>");
            }
            sb.Append("<w:num w:numId=\"1\"><w:abstractNumId w:val=\"0\"/></w:num>");
            for (int i = 0; i < _starts.Count; i++)
            {
                sb.Append($"<w:num w:numId=\"{i + 2}\"><w:abstractNumId w:val=\"1\"/>");
                for (int level = 0; level < 9; level++) sb.Append($"<w:lvlOverride w:ilvl=\"{level}\"><w:startOverride w:val=\"{(level == _starts[i].Level ? _starts[i].From : 1)}\"/></w:lvlOverride>");
                sb.Append("</w:num>");
            }
            return sb.Append("</w:numbering>").ToString();
        }

        public string Relations()
        {
            var sb = new StringBuilder("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>"
                + "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/numbering\" Target=\"numbering.xml\"/>");
            for (int i = 0; i < pictures.Count; i++)
                sb.Append($"<Relationship Id=\"rPic{i + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"media/chart{i + 1}.png\"/>");
            for (int i = 0; i < _links.Count; i++)
                sb.Append($"<Relationship Id=\"rLink{i + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink\" Target=\"{Text(_links[i])}\" TargetMode=\"External\"/>");
            return sb.Append("</Relationships>").ToString();
        }

        // A step of a list or a quote inward, in twips.
        const int Step = 420;

        // ---- blocks ----

        public void Blocks(ContainerBlock blocks, Place at)
        {
            foreach (var block in blocks) Block(block, at);
        }

        void Block(Block block, Place at)
        {
            switch (block)
            {
                case HeadingBlock heading:
                    Paragraph(Runs(heading.Inline, new Look()), at, at.Cell ? null : $"Heading{Math.Clamp(heading.Level, 1, 4)}");
                    break;
                case ParagraphBlock paragraph:
                    if (paragraph.Inline?.FirstChild is LiteralInline only && only.NextSibling == null
                        && Regex.Match(only.Content.ToString(), $@"^{mark}(\d+){mark}$") is { Success: true } chart && int.Parse(chart.Groups[1].Value) < pictures.Count)
                        Picture(int.Parse(chart.Groups[1].Value), at);
                    else Paragraph(Runs(paragraph.Inline, new Look(Bold: at.Head)), at);
                    break;
                case ListBlock list:
                {
                    int number = 1;
                    if (list.IsOrdered) { _starts.Add((int.TryParse(list.OrderedStart, out int from) ? from : 1, Math.Min(at.Depth, 8))); number = _starts.Count + 1; }
                    foreach (var item in list)
                    {
                        if (item is not ListItemBlock lines) { Block(item, at); continue; }
                        var inItem = at with { Depth = Math.Min(at.Depth + 1, 9), List = number, Marked = true };
                        // (The mark stands before a line of text: an item that begins with something else gets an empty one.)
                        if (lines.Count == 0 || lines[0] is not ParagraphBlock) { Paragraph("", inItem); inItem = inItem with { Marked = false }; }
                        foreach (var inner in lines) { Block(inner, inItem); inItem = inItem with { Marked = false }; }
                    }
                    break;
                }
                case QuoteBlock quote:
                    Blocks(quote, at with { Quote = at.Quote + 1 });
                    break;
                case CodeBlock code:
                    for (int i = 0; i < code.Lines.Count; i++) Paragraph(Run(code.Lines.Lines[i].Slice.ToString(), new Look()), at, "Code");
                    Paragraph("", at with { Marked = false }, null, "<w:spacing w:after=\"0\" w:line=\"120\" w:lineRule=\"exact\"/>");
                    break;
                case ThematicBreakBlock:
                    Paragraph("", at with { Marked = false }, null, null, "<w:pBdr><w:bottom w:val=\"single\" w:sz=\"6\" w:space=\"1\" w:color=\"BBBBBB\"/></w:pBdr>");
                    break;
                case Table table:
                    TableOf(table, at);
                    break;
                case FootnoteGroup notes:
                    Paragraph("", at, null, null, "<w:pBdr><w:bottom w:val=\"single\" w:sz=\"6\" w:space=\"1\" w:color=\"BBBBBB\"/></w:pBdr>");
                    foreach (var note in notes.OfType<Footnote>().OrderBy(n => n.Order))
                    {
                        bool first = true;
                        foreach (var inner in note)
                        {
                            // (Its number before its first line, as the text raises it.)
                            if (first && inner is ParagraphBlock said) Paragraph(Run(note.Order + " ", new Look(Raised: 1)) + Runs(said.Inline, new Look()), at);
                            else Block(inner, at);
                            first = false;
                        }
                    }
                    break;
                case LinkReferenceDefinitionGroup:
                    break;
                case ContainerBlock inside:
                    Blocks(inside, at);
                    break;
                case LeafBlock leaf:
                    if (leaf.Inline != null) Paragraph(Runs(leaf.Inline, new Look()), at);
                    else for (int i = 0; i < leaf.Lines.Count; i++) Paragraph(Run(leaf.Lines.Lines[i].Slice.ToString(), new Look()), at);
                    break;
            }
        }

        void Paragraph(string runs, Place at, string? style = null, string? spacing = null, string? border = null, bool keep = false)
        {
            _body.Append("<w:p>");
            var how = new StringBuilder();
            if ((style ?? (at.Cell ? "Cell" : null)) is { } named) how.Append($"<w:pStyle w:val=\"{named}\"/>");
            if (keep) how.Append("<w:keepNext/>");
            if (at.Depth > 0 && at.Marked) how.Append($"<w:numPr><w:ilvl w:val=\"{at.Depth - 1}\"/><w:numId w:val=\"{at.List}\"/></w:numPr>");
            // (A quote: a line down its left, as the page has it.)
            if (border != null) how.Append(border);
            else if (at.Quote > 0 && !at.Cell) how.Append("<w:pBdr><w:left w:val=\"single\" w:sz=\"18\" w:space=\"8\" w:color=\"CCCCCC\"/></w:pBdr>");
            // (The lines of a list stand closer than paragraphs do.)
            how.Append(spacing ?? (at.Depth > 0 && style == null && !at.Cell ? "<w:spacing w:after=\"60\"/>" : null));
            int left = at.Cell ? 0 : at.Quote * Step + at.Depth * Step;
            if (left > 0) how.Append($"<w:ind w:left=\"{left}\"{(at.Depth > 0 && at.Marked ? $" w:hanging=\"{Step}\"" : "")}/>");
            if (at.Side != null) how.Append($"<w:jc w:val=\"{at.Side}\"/>");
            if (how.Length > 0) _body.Append("<w:pPr>").Append(how).Append("</w:pPr>");
            _body.Append(runs).Append("</w:p>");
        }

        // A chart of the page: its picture, as wide as it is and no wider than the text.
        void Picture(int n, Place at)
        {
            var (name, png) = pictures[n];
            // (A PNG says how many dots wide and high it is at its 16th byte.)
            long wide = png.Length > 24 ? (uint)(png[16] << 24 | png[17] << 16 | png[18] << 8 | png[19]) : 640, high = png.Length > 24 ? (uint)(png[20] << 24 | png[21] << 16 | png[22] << 8 | png[23]) : 400;
            long room = (long)(TextWidth - at.Quote * Step - at.Depth * Step) * PerTwip, cx = wide * PerPixel, cy = high * PerPixel;
            if (cx > room) (cx, cy) = (room, cy * room / cx);
            string drawn = $"<w:r><w:drawing><wp:inline distT=\"0\" distB=\"0\" distL=\"0\" distR=\"0\"><wp:extent cx=\"{cx}\" cy=\"{cy}\"/><wp:docPr id=\"{n + 1}\" name=\"{Text(name)}\" descr=\"{Text(name)}\"/>"
                + "<wp:cNvGraphicFramePr><a:graphicFrameLocks noChangeAspect=\"1\"/></wp:cNvGraphicFramePr><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/picture\">"
                + $"<pic:pic><pic:nvPicPr><pic:cNvPr id=\"{n + 1}\" name=\"chart{n + 1}.png\"/><pic:cNvPicPr/></pic:nvPicPr><pic:blipFill><a:blip r:embed=\"rPic{n + 1}\"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill>"
                + $"<pic:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"{cx}\" cy=\"{cy}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></pic:spPr></pic:pic>"
                + "</a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";
            // (With the numbers under it: a picture at the foot of a page and its table on the next read as two things.)
            Paragraph(drawn, at with { Marked = false }, keep: true);
        }

        void TableOf(Table table, Place at)
        {
            int columns = Math.Max(1, table.OfType<TableRow>().Select(r => r.OfType<TableCell>().Sum(c => Math.Max(1, c.ColumnSpan))).DefaultIfEmpty(1).Max());
            int left = at.Quote * Step + at.Depth * Step;
            // (The widths, where the table is too wide for Word to be left to them: see Widths. Null: Word's own.)
            var fit = Widths(table, columns, TextWidth - left);
            var widths = fit?.Widths;
            // (In smaller letters, where the table fits the page in no other way: every run of its cells says the size.)
            _size = fit is { Size: < Letters } small ? small.Size : 0;
            _body.Append(widths != null ? $"<w:tbl><w:tblPr><w:tblW w:w=\"{widths.Sum()}\" w:type=\"dxa\"/>" : "<w:tbl><w:tblPr><w:tblW w:w=\"0\" w:type=\"auto\"/>");
            if (left > 0) _body.Append($"<w:tblInd w:w=\"{left}\" w:type=\"dxa\"/>");
            _body.Append("<w:tblBorders>");
            foreach (string side in new[] { "top", "left", "bottom", "right", "insideH", "insideV" }) _body.Append($"<w:{side} w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"BBBBBB\"/>");
            _body.Append($"</w:tblBorders><w:tblLayout w:type=\"{(widths != null ? "fixed" : "autofit")}\"/><w:tblCellMar><w:left w:w=\"{CellSide}\" w:type=\"dxa\"/><w:right w:w=\"{CellSide}\" w:type=\"dxa\"/></w:tblCellMar></w:tblPr><w:tblGrid>");
            for (int i = 0; i < columns; i++) _body.Append($"<w:gridCol w:w=\"{widths?[i] ?? (TextWidth - left) / columns}\"/>");
            _body.Append("</w:tblGrid>");
            foreach (var row in table.OfType<TableRow>())
            {
                _body.Append("<w:tr><w:trPr><w:cantSplit/>").Append(row.IsHeader ? "<w:tblHeader/>" : "").Append("</w:trPr>");
                int column = 0;
                void Cell(TableCell? cell)
                {
                    int span = Math.Max(1, cell?.ColumnSpan ?? 1);
                    _body.Append(widths != null ? $"<w:tc><w:tcPr><w:tcW w:w=\"{widths.Skip(column).Take(span).Sum()}\" w:type=\"dxa\"/>" : "<w:tc><w:tcPr><w:tcW w:w=\"0\" w:type=\"auto\"/>").Append(span > 1 ? $"<w:gridSpan w:val=\"{span}\"/>" : "")
                         .Append(row.IsHeader ? "<w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"F2F2F2\"/>" : "")
                         // (A cell of one thing, a date, a place, is not broken over two lines: Word breaks after a hyphen as a
                         // browser does. As the HTML of the page: PageHtml.OneThing, DESIGN.md §11.477.)
                         .Append(cell != null && PageHtml.OneThingSaid(Said(cell)) ? "<w:noWrap/>" : "")
                         .Append("</w:tcPr>");
                    string? side = column < table.ColumnDefinitions.Count ? table.ColumnDefinitions[column].Alignment switch { TableColumnAlign.Right => "right", TableColumnAlign.Center => "center", _ => null } : null;
                    var inCell = new Place(Cell: true, Side: side, Head: row.IsHeader);
                    int before = _body.Length;
                    if (cell != null) Blocks(cell, inCell);
                    // (A cell holds a paragraph at least, and ends with one.)
                    if (_body.Length == before) Paragraph("", inCell);
                    _body.Append("</w:tc>");
                    column += span;
                }
                foreach (var cell in row.OfType<TableCell>()) Cell(cell);
                while (column < columns) Cell(null);
                _body.Append("</w:tr>");
            }
            _body.Append("</w:tbl>");
            _size = 0;
            // (A little room under it, as the page has; and two tables with nothing between them are one to Word.)
            Paragraph("", at with { Marked = false, Cell = false, Side = null }, null, "<w:spacing w:after=\"0\" w:line=\"140\" w:lineRule=\"exact\"/>");
        }

        // ---- how wide the columns of a table are ----
        //
        // Word lays a table out itself (autofit), and where the table fits the page that is right: a cell of one thing
        // (`noWrap`) stays on one line. Where it does not fit, Word narrows every column, and breaks a date in two,
        // `2026-12-` over `19`, whatever `noWrap` says (seen in Word 16, of a table of seven columns). There the
        // widths are set here (a fixed layout): a column is as wide as its widest cell of one thing and its longest
        // word, and what is left of the page goes to the columns of sentences, by how much each wants. How wide a
        // letter is, is said by its kind (WideOf): no font is read. A table that has no such widths in the page's
        // letters (its dates and its longest words are wider together than the page) is set in smaller ones, the
        // largest of 9.5, 8.5 and 7.5 pt that it fits in: small letters are read, a date in two halves is read wrong.
        // Null: Word's own layout, of a table that fits, and of one that fits in none of those sizes.
        // DESIGN.md §11.480.

        /// <summary>The letters of a cell as they are read, the code in it with them.</summary>
        static string Said(TableCell cell) => string.Concat(cell.Descendants().Select(d => d switch { LiteralInline said => said.Content.ToString(), CodeInline code => code.Content, _ => "" }));

        static (int[] Widths, int Size)? Widths(Table table, int columns, int room)
        {
            // Of each column: its widest cell of one thing, its longest word in a cell of words, and its widest cell
            // written on one line.
            int[] one = new int[columns], word = new int[columns], want = new int[columns];
            foreach (var row in table.OfType<TableRow>())
            {
                int column = 0;
                foreach (var cell in row.OfType<TableCell>())
                {
                    int span = Math.Max(1, cell.ColumnSpan);
                    // (A cell over several columns asks nothing of any one of them.)
                    if (span == 1 && column < columns)
                    {
                        var letters = new List<(char Ch, bool Code)>();
                        foreach (var d in cell.Descendants())
                            if (d is LiteralInline said) letters.AddRange(said.Content.ToString().Select(ch => (ch, false)));
                            else if (d is CodeInline code) letters.AddRange(code.Content.Select(ch => (ch, true)));
                        int whole = 0, longest = 0, run = 0;
                        for (int i = 0; i < letters.Count; i++)
                        {
                            var (ch, isCode) = letters[i];
                            int w = WideOf(ch, isCode, row.IsHeader);
                            whole += w;
                            // (A line is broken at a blank, after a hyphen, and before and after a letter of a script
                            // written without blanks.)
                            bool apart = ch >= '⺀' && !(ch >= '｡' && ch <= 'ﾟ');
                            if (char.IsWhiteSpace(ch)) run = 0;
                            else
                            {
                                run = apart ? w : run + w;
                                longest = Math.Max(longest, run);
                                if (apart || ch == '-') run = 0;
                            }
                        }
                        want[column] = Math.Max(want[column], whole);
                        if (PageHtml.OneThingSaid(string.Concat(letters.Select(l => l.Ch)))) one[column] = Math.Max(one[column], whole);
                        else word[column] = Math.Max(word[column], longest);
                    }
                    column += span;
                }
            }
            // A cell as wide as its letters at a size, with the room at its sides and its borders, and a little over
            // (the letters are not measured).
            static int Around(int twips, int size) => (int)((long)twips * size / Letters * 26 / 25) + 2 * CellSide + 30;
            if (want.Sum(w => Around(w, Letters)) <= room) return null;
            // (First with room for a sentence in its column, eight letters of kanji or some sixteen of an alphabet to a
            // line where it has as many: a size at which a sentence stands a word to a line, seven lines beside one, is
            // no better read than a smaller one. Then, where no size has that room, without it.)
            foreach (int room1 in (int[])[8 * Letters * 10, 0])
            foreach (int size in (int[])[Letters, .. Smaller])
            {
                var least = one.Zip(word, Math.Max).Select((w, c) => Math.Max(Around(Math.Max(w, Math.Min(want[c], room1)), size), 2 * CellSide + 240)).ToArray();
                int rest = room - least.Sum();
                if (rest < 0) continue;
                // What is left, to the columns that want more than their least, by how much more each wants: none
                // wider than it wants.
                var wanted = want.Select(w => Around(w, size)).ToArray();
                long more = wanted.Zip(least, (w, l) => (long)Math.Max(0, w - l)).Sum();
                return ([.. least.Select((l, c) => l + (more > 0 ? (int)Math.Min(Math.Max(0, wanted[c] - l), Math.Max(0, wanted[c] - l) * (long)rest / more) : 0))], size);
            }
            return null;
        }

        /// <summary>
        /// How wide a letter is set, in twips: in the letters of the page (Segoe UI and Yu Gothic at 10.5 pt; bold in a
        /// heading row), or as code (Consolas, at the same size). By the kind of the letter, a little on the wide side: a
        /// column a little too wide costs a sentence a few letters of its line, one too narrow breaks a date.
        /// </summary>
        static int WideOf(char ch, bool code, bool bold)
        {
            int em = code ? (ch >= '⺀' ? 1000 : 550)
                : ch >= '｡' && ch <= 'ﾟ' ? 500
                : ch >= '⺀' ? 1000
                : char.IsDigit(ch) ? 540
                : ch == ' ' ? 275
                : ch is '.' or ',' or ':' or ';' or '\'' or '!' or '|' or 'i' or 'j' or 'l' or 'I' ? 260
                : ch is 'f' or 't' or 'r' or '-' or '(' or ')' or '[' or ']' or '/' or '\\' or '"' or '*' or '_' ? 400
                : ch is 'm' or 'w' or 'M' or 'W' or '@' or '%' ? 900
                : char.IsUpper(ch) ? 700
                : char.IsLower(ch) ? 580
                : 700;
            return em * (Letters * 10) / 1000 * (bold ? 108 : 100) / 100;
        }

        // ---- what a line holds ----

        string Runs(ContainerInline? inlines, Look look)
        {
            var sb = new StringBuilder();
            _last = ' ';
            if (inlines != null) Into(sb, inlines, look);
            return sb.ToString();
        }

        void Into(StringBuilder sb, ContainerInline inlines, Look look)
        {
            foreach (var inline in inlines)
                switch (inline)
                {
                    case LiteralInline literal:
                        sb.Append(Run(literal.Content.ToString(), look));
                        break;
                    case LineBreakInline broken:
                        if (broken.IsHard) sb.Append("<w:r><w:br/></w:r>");
                        // (A line of the text ended: a blank between words; between two letters of a writing that puts none
                        // between its words, 日本語, nothing.)
                        else if (!(Wide(_last) && Following(broken) is { } next && Wide(next))) sb.Append(Run(" ", look));
                        break;
                    case CodeInline code:
                        sb.Append(Run(code.Content, look with { Code = true }));
                        break;
                    case EmphasisInline marked:
                        Into(sb, marked, (marked.DelimiterChar, marked.DelimiterCount) switch
                        {
                            ('*' or '_', 1) => look with { Italic = true },
                            ('*' or '_', _) => look with { Bold = true },
                            ('~', 1) => look with { Raised = -1 },
                            ('~', _) => look with { Strike = true },
                            ('^', _) => look with { Raised = 1 },
                            ('+', _) => look with { Under = true },
                            ('=', _) => look with { Marked = true },
                            _ => look,
                        });
                        break;
                    case FootnoteLink note:
                        if (!note.IsBackLink) sb.Append(Run(note.Footnote.Order.ToString(), look with { Raised = 1 }));
                        break;
                    case TaskList task:
                        sb.Append(Run(task.Checked ? "☑" : "☐", look));
                        break;
                    case LinkInline { IsImage: true } picture:
                        // (A picture the text points at is not fetched, as in the page's HTML: what it is called, in its place.)
                        Into(sb, picture, look with { Italic = true });
                        break;
                    case LinkInline link:
                        Linked(sb, link.Url, look, (to, how) => Into(to, link, how));
                        break;
                    case AutolinkInline address:
                        Linked(sb, (address.IsEmail ? "mailto:" : "") + address.Url, look, (to, how) => to.Append(Run(address.Url, how)));
                        break;
                    case HtmlEntityInline entity:
                        sb.Append(Run(entity.Transcoded.ToString(), look));
                        break;
                    case ContainerInline inside:
                        Into(sb, inside, look);
                        break;
                    default:
                        // (What this does not know how to set: as the page's text writes it.)
                        if (inline.Span.Start >= 0 && inline.Span.End < markdown.Length && inline.Span.Length > 0) sb.Append(Run(markdown.Substring(inline.Span.Start, inline.Span.Length), look));
                        break;
                }
        }

        // A link Word follows: to an address of the web or of mail. Any other (a file beside the page, a place in it) is its words.
        void Linked(StringBuilder sb, string? url, Look look, Action<StringBuilder, Look> words)
        {
            if (url == null || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "mailto")) { words(sb, look); return; }
            _links.Add(url);
            sb.Append($"<w:hyperlink r:id=\"rLink{_links.Count}\" w:history=\"1\">");
            words(sb, look with { Link = true });
            sb.Append("</w:hyperlink>");
        }

        static bool Wide(char ch) => ch >= '⺀' && !(ch >= '가' && ch <= '힣');

        static char? Following(Inline inline)
        {
            for (var next = inline.NextSibling; next != null; next = next is ContainerInline inside ? inside.FirstChild : null)
                if (next is LiteralInline { Content.Length: > 0 } literal) return literal.Content.CurrentChar;
            return null;
        }

        string Run(string text, Look look)
        {
            if (text.Length == 0) return "";
            _last = text[^1];
            var how = new StringBuilder();
            if (look.Code) how.Append("<w:rFonts w:ascii=\"Consolas\" w:hAnsi=\"Consolas\" w:eastAsia=\"MS Gothic\" w:cs=\"Consolas\"/>");
            if (look.Bold) how.Append("<w:b/><w:bCs/>");
            if (look.Italic) how.Append("<w:i/><w:iCs/>");
            if (look.Strike) how.Append("<w:strike/>");
            if (look.Link) how.Append("<w:color w:val=\"0563C1\"/>");
            if (_size > 0) how.Append($"<w:sz w:val=\"{_size}\"/><w:szCs w:val=\"{_size}\"/>");
            if (look.Marked) how.Append("<w:highlight w:val=\"yellow\"/>");
            if (look.Link || look.Under) how.Append("<w:u w:val=\"single\"/>");
            if (look.Code) how.Append("<w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"F4F4F4\"/>");
            if (look.Raised != 0) how.Append($"<w:vertAlign w:val=\"{(look.Raised > 0 ? "superscript" : "subscript")}\"/>");
            var sb = new StringBuilder("<w:r>");
            if (how.Length > 0) sb.Append("<w:rPr>").Append(how).Append("</w:rPr>");
            // (A line's end inside a run is a break, a tab a tab; blanks at its ends are kept.)
            int from = 0;
            for (int i = 0; i <= text.Length; i++)
            {
                if (i < text.Length && text[i] is not ('\n' or '\t')) continue;
                if (i > from) sb.Append("<w:t xml:space=\"preserve\">").Append(Text(text[from..i])).Append("</w:t>");
                if (i < text.Length) sb.Append(text[i] == '\n' ? "<w:br/>" : "<w:tab/>");
                from = i + 1;
            }
            return sb.Append("</w:r>").ToString();
        }
    }
}
