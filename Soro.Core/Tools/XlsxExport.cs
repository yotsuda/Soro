using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace Soro;

/// <summary>What an export wrote, and what it could not write as a formula.</summary>
public sealed record ExportResult(string Path, int Sheets, int Formulas, IReadOnlyList<string> Notes);

/// <summary>
/// Writes a calculated book as an Excel workbook that calculates the same things itself: formulas,
/// not their results.
///
/// Each table is a sheet holding an Excel table of the same name. Data is written as values, a
/// calculated column as a formula over the columns by name, a pivot as formulas that total its
/// source table for the row's keys, a `total` line as the table's total row. Each `value` is a
/// named cell on the sheet "values", and each `check` a cell on the sheet "checks" that is TRUE
/// when it holds.
///
/// Every formula cell also carries the result the book calculated, so the file reads the same in
/// a viewer that does not calculate; Excel calculates everything again when it opens the file.
/// A column whose formula has no plain Excel form is written as values, and the export says which.
///
/// The file is written here, without a library: a workbook is a zip of a few XML files.
/// </summary>
public static partial class XlsxExport
{
    public static ExportResult Write(Workbook wb, string path)
    {
        var notes = new List<string>();
        var names = new Names();
        var tableNames = wb.Tables.ToDictionary(t => t, t => names.Defined(t.Name));
        var valueNames = wb.Decl.Values.Select(v => v.Name).Distinct().ToDictionary(n => n, n => names.Defined(n));
        var formulas = new ExcelFormula(wb, t => tableNames[t], n => valueNames[n]);
        var styles = new Styles();
        var sheets = new List<(string Name, string Xml, string? TableXml)>();
        int formulaCount = 0, tableId = 0;

        // ---- a sheet for each table ----

        foreach (var t in wb.Tables)
        {
            if (t.Columns.Count == 0) { notes.Add($"'{t.Name}' has no columns (its file was not read): it is left out."); continue; }
            var sheet = new Sheet();
            var formats = t.Columns.Select(c => styles.For(Format(wb, t, c))).ToList();

            // What each column's cells are: a formula for every row, or values.
            var columnFormulas = new string?[t.Columns.Count];
            for (int c = 0; c < t.Columns.Count; c++)
            {
                var column = t.Columns[c];
                try
                {
                    if (column.Kind is ColumnKind.Computed or ColumnKind.Cell) columnFormulas[c] = Entered(formulas, formulas.ForColumn(t, column));
                    // A table made from another shows that one's columns: each cell is the cell of the same row there.
                    else if (column.Kind == ColumnKind.Linked && t.Decl.Joins.Count > 0)
                        throw new NotSupportedException("the table joins the rows of others (`join`), which a formula of a table cannot say");
                    else if (column.Kind == ColumnKind.Linked && t.Source != null && t.RowMap != null)
                        throw new NotSupportedException("the table takes some of the rows of another, or in another order (`where`, `sort`), which a formula of a table cannot say");
                    else if (column.Kind == ColumnKind.Linked && t.Source != null)
                        columnFormulas[c] = $"INDEX({tableNames[t.Source]}[{ExcelFormula.Name(column.LinkedTo!.Name)}],ROW()-ROW({tableNames[t]}[[#Headers],[{ExcelFormula.Name(column.Name)}]]))";
                }
                catch (NotSupportedException e)
                {
                    notes.Add($"'{t.Name}.{column.Name}' is written as values, not as a formula: {e.Message}.");
                }
            }

            sheet.Row(t.Columns.Select(c => Cell.Text(c.Name, Styles.Header)));
            for (int r = 0; r < t.RowCount; r++)
            {
                sheet.Row(t.Columns.Select((column, c) =>
                {
                    var value = wb.GetCell(t, r, column);
                    if (columnFormulas[c] != null) formulaCount++;
                    return Cell.Of(wb, value, formats[c], columnFormulas[c]);
                }));
            }
            // An Excel table has at least one row of data.
            if (t.RowCount == 0) sheet.Row(t.Columns.Select(_ => Cell.Blank));

            bool totals = t.Totals.Count > 0;
            if (totals)
            {
                sheet.Row(t.Columns.Select((column, c) =>
                {
                    if (t.Totals.TryGetValue(column.Name, out var total))
                    {
                        formulaCount++;
                        return Cell.Of(wb, total, styles.Bold(formats[c]), $"SUBTOTAL(109,{tableNames[t]}[{ExcelFormula.Name(column.Name)}])");
                    }
                    return c == 0 ? Cell.Text("total", Styles.Header) : Cell.Blank;
                }));
            }

            int dataRows = Math.Max(t.RowCount, 1);
            var widths = t.Columns.Select((column, c) => Math.Clamp(
                Enumerable.Range(0, Math.Min(t.RowCount, 100)).Select(r => TextReport.Width(wb.Format(wb.GetCell(t, r, column)))).Append(TextReport.Width(column.Name) + 2).Max() + 3, 8, 60)).ToList();
            var tableXml = TableXml(++tableId, tableNames[t], t, dataRows, totals);
            // A column the table does not show is there (formulas use it), hidden as a spreadsheet hides a column.
            var hidden = t.Shown.Count == t.Columns.Count ? null : t.Columns.Select((column, c) => (column, c)).Where(x => !t.Shown.Contains(x.column)).Select(x => x.c).ToHashSet();
            sheets.Add((names.Sheet(t.Name), sheet.Xml(widths, tablePart: true, freeze: true, hidden), tableXml));
        }

        // ---- values ----

        var defined = new List<(string Name, string Refers)>();
        if (wb.Decl.Values.Count > 0)
        {
            var sheet = new Sheet();
            var sheetName = names.Sheet("values");
            sheet.Row([Cell.Text("value", Styles.Header), Cell.Text("", Styles.Header), Cell.Text("as written in the book", Styles.Header)]);
            var seen = new HashSet<string>();
            foreach (var v in wb.Decl.Values.Where(v => seen.Add(v.Name)))
            {
                var value = wb.Values.First(x => x.Name == v.Name).Value;
                string? formula = null;
                try { formula = Entered(formulas, formulas.ForValue(v.Formula)); formulaCount++; }
                catch (NotSupportedException e) { notes.Add($"The value '{v.Name}' is written as a value, not as a formula: {e.Message}."); }
                defined.Add((valueNames[v.Name], $"'{sheetName.Replace("'", "''")}'!$B${sheet.Count + 1}"));
                sheet.Row([Cell.Text(v.Name), Cell.Of(wb, value, styles.For(Format(value, true)), formula), Cell.Text(v.Formula.Text)]);
            }
            sheets.Add((sheetName, sheet.Xml([24, 20, 48], tablePart: false, freeze: true), null));
        }

        // ---- checks ----

        if (wb.Checks.Count > 0)
        {
            var sheet = new Sheet();
            sheet.Row([Cell.Text("check", Styles.Header), Cell.Text("on", Styles.Header), Cell.Text("holds", Styles.Header), Cell.Text("", Styles.Header)]);
            foreach (var check in wb.Checks)
            {
                var table = check.Table == null ? null : wb.FindTable(check.Table);
                string? formula = null;
                try { formula = Entered(formulas, formulas.ForCheck(table, check.Decl.Formula)); formulaCount++; }
                catch (NotSupportedException e) { notes.Add($"The check {(check.Decl.Label is { } l ? $"\"{l}\" " : "")}`{check.Decl.Formula.Text}` is written as its result, not as a formula: {e.Message}."); }
                sheet.Row([
                    Cell.Text(check.Decl.Label ?? check.Decl.Formula.Text), Cell.Text(check.Table ?? ""),
                    check.NotEvaluated > 0 && formula == null ? Cell.Blank : Cell.Of(wb, BoolValue.Of(check.Passed), 0, formula),
                    Cell.Text(check.Decl.Warn ? "warn" : ""),
                ]);
            }
            sheets.Add((names.Sheet("checks"), sheet.Xml([48, 16, 10, 8], tablePart: false, freeze: true), null));
        }

        if (sheets.Count == 0) throw new InvalidOperationException("The book has nothing to export: no table was read.");
        Package(path, sheets, defined, styles);
        // What the workbook does not carry is said, not left out silently.
        if (wb.Views.Count + wb.Charts.Count > 0)
            notes.Add($"Views and charts are not written to the workbook ({string.Join(", ", wb.Views.Select(v => v.Name).Concat(wb.Charts.Select(c => c.Name)))}): their tables are, and Excel can lay them out and draw them from those.");
        return new ExportResult(System.IO.Path.GetFullPath(path), sheets.Count, formulaCount, notes);
    }

    // ---- how a column's cells are shown ----

    // The number format of a column, from its first value: a unit after the number, a percentage, a date.
    static string? Format(Workbook wb, TableData t, Column c)
    {
        Value? first = null;
        bool whole = true;
        for (int r = 0; r < Math.Min(t.RowCount, 200); r++)
        {
            var v = wb.GetCell(t, r, c);
            if (v is EmptyValue or ErrorValue) continue;
            first ??= v;
            if (v is NumberValue n && n.N != decimal.Truncate(n.N)) whole = false;
        }
        return first == null ? null : Format(first, whole);
    }

    static string? Format(Value v, bool whole) => v switch
    {
        NumberValue { Percent: true } => "0.0%",
        NumberValue n when !n.Unit.IsNone && !n.Unit.IsAny => (whole ? "#,##0" : "#,##0.0#") + $"\" {n.Unit.ToString().Replace("\"", "")}\"",
        NumberValue { Plain: true } => whole ? "0" : null,
        NumberValue => whole ? "#,##0" : null,
        DateValue => "yyyy-mm-dd",
        DateTimeValue => "yyyy-mm-dd hh:mm:ss",
        SpanValue => "[h]:mm:ss",
        _ => null,
    };

    // ---- names ----

    [GeneratedRegex(@"^([A-Za-z]{1,3}[0-9]+|[Rr][0-9]*[Cc][0-9]*|[RrCc])$")]
    private static partial Regex LooksLikeACell();

    // Names Excel accepts, each used once: for tables and named cells (letters, digits, _ and .; not
    // a cell's address), and for sheets (31 characters, none of : \ / ? * [ ]).
    sealed class Names
    {
        readonly HashSet<string> _defined = new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _sheets = new(StringComparer.OrdinalIgnoreCase);

        public string Defined(string name)
        {
            var clean = new string([.. name.Select(ch => char.IsLetterOrDigit(ch) || ch is '_' or '.' ? ch : '_')]);
            if (clean.Length == 0 || char.IsDigit(clean[0]) || LooksLikeACell().IsMatch(clean)) clean = "_" + clean;
            return Unique(clean, _defined, 255);
        }

        public string Sheet(string name)
        {
            var clean = new string([.. name.Select(ch => ch is ':' or '\\' or '/' or '?' or '*' or '[' or ']' ? '_' : ch)]).Trim('\'');
            return Unique(clean.Length == 0 ? "sheet" : clean, _sheets, 31);
        }

        static string Unique(string name, HashSet<string> used, int max)
        {
            if (name.Length > max) name = name[..max];
            var unique = name;
            for (int n = 2; !used.Add(unique); n++)
            {
                var tail = "_" + n;
                unique = name[..Math.Min(name.Length, max - tail.Length)] + tail;
            }
            return unique;
        }
    }

    // ---- cells and sheets ----

    // Before a formula that must be entered as an array formula.
    const char ArrayMark = '\u0001';

    static string Entered(ExcelFormula formulas, string formula) => formulas.AsArray ? ArrayMark + formula : formula;

    readonly record struct Cell(string? Type, string? Value, int Style, string? Formula)
    {
        public static readonly Cell Blank = new(null, null, 0, null);
        public static Cell Text(string text, int style = 0) => new("inlineStr", text, style, null);

        // A value of the book as a cell: a date as Excel's day number, a month as its text, a row as its key.
        public static Cell Of(Workbook wb, Value v, int style, string? formula)
        {
            var (type, value) = v switch
            {
                NumberValue n => ((string?)null, n.N.ToString(CultureInfo.InvariantCulture)),
                DateValue d => (null, (d.D.DayNumber - new DateOnly(1899, 12, 30).DayNumber).ToString(CultureInfo.InvariantCulture)),
                // (A day and a time: the day number, and the part of the day that has gone by.)
                DateTimeValue t => (null, (t.T - new DateTime(1899, 12, 30)).TotalDays.ToString("R", CultureInfo.InvariantCulture)),
                SpanValue span => (null, span.S.TotalDays.ToString("R", CultureInfo.InvariantCulture)),
                BoolValue b => ("b", b.B ? "1" : "0"),
                EmptyValue or ErrorValue => (null, (string?)null),
                _ => ("inlineStr", wb.KeyText(v)),
            };
            // The result of a formula that is text is written beside the formula, not as the cell's own text.
            if (formula != null && type == "inlineStr") type = "str";
            return new Cell(type, value, style, formula);
        }
    }

    sealed class Sheet
    {
        readonly StringBuilder _rows = new();
        int _columns;
        public int Count { get; private set; }

        public void Row(IEnumerable<Cell> cells)
        {
            Count++;
            _rows.Append($"<row r=\"{Count}\">");
            int c = 0;
            foreach (var cell in cells)
            {
                c++;
                if (cell.Type == null && cell.Value == null && cell.Formula == null && cell.Style == 0) continue;
                _rows.Append($"<c r=\"{ColumnName(c)}{Count}\"");
                if (cell.Style != 0) _rows.Append($" s=\"{cell.Style}\"");
                if (cell.Type != null) _rows.Append($" t=\"{cell.Type}\"");
                _rows.Append('>');
                if (cell.Formula is { } formula)
                {
                    // An array formula says so, and which cells it fills: its own.
                    bool array = formula.StartsWith(ArrayMark);
                    _rows.Append(array ? $"<f t=\"array\" ref=\"{ColumnName(c)}{Count}\">" : "<f>").Append(SecurityElement.Escape(array ? formula[1..] : formula)).Append("</f>");
                }
                if (cell.Value != null)
                    _rows.Append(cell.Type == "inlineStr"
                        ? $"<is><t xml:space=\"preserve\">{SecurityElement.Escape(cell.Value)}</t></is>"
                        : $"<v>{SecurityElement.Escape(cell.Value)}</v>");
                _rows.Append("</c>");
            }
            _columns = Math.Max(_columns, c);
            _rows.Append("</row>");
        }

        public string Xml(IReadOnlyList<int> widths, bool tablePart, bool freeze, IReadOnlySet<int>? hidden = null)
        {
            var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
            if (freeze) sb.Append("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
            sb.Append("<cols>");
            for (int i = 0; i < widths.Count; i++) sb.Append($"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{widths[i]}\" customWidth=\"1\"{(hidden?.Contains(i) == true ? " hidden=\"1\"" : "")}/>");
            sb.Append("</cols><sheetData>").Append(_rows).Append("</sheetData>");
            if (tablePart) sb.Append("<tableParts count=\"1\"><tablePart r:id=\"rId1\"/></tableParts>");
            return sb.Append("</worksheet>").ToString();
        }
    }

    /// <summary>A1, B1, … Z1, AA1: the letters of a column counted from 1.</summary>
    internal static string ColumnName(int column)
    {
        var name = "";
        for (; column > 0; column = (column - 1) / 26) name = (char)('A' + (column - 1) % 26) + name;
        return name;
    }

    static string TableXml(int id, string name, TableData t, int dataRows, bool totals)
    {
        string last = ColumnName(t.Columns.Count);
        int end = 1 + dataRows + (totals ? 1 : 0);
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append($"<table xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" id=\"{id}\" name=\"{SecurityElement.Escape(name)}\" displayName=\"{SecurityElement.Escape(name)}\" ref=\"A1:{last}{end}\"");
        sb.Append(totals ? " totalsRowCount=\"1\">" : " totalsRowShown=\"0\">");
        sb.Append($"<autoFilter ref=\"A1:{last}{1 + dataRows}\"/><tableColumns count=\"{t.Columns.Count}\">");
        for (int c = 0; c < t.Columns.Count; c++)
        {
            var column = t.Columns[c];
            sb.Append($"<tableColumn id=\"{c + 1}\" name=\"{SecurityElement.Escape(column.Name)}\"");
            if (totals && t.Totals.ContainsKey(column.Name)) sb.Append(" totalsRowFunction=\"sum\"");
            else if (totals && c == 0) sb.Append(" totalsRowLabel=\"total\"");
            sb.Append("/>");
        }
        return sb.Append("</tableColumns><tableStyleInfo name=\"TableStyleLight9\" showFirstColumn=\"0\" showLastColumn=\"0\" showRowStripes=\"1\" showColumnStripes=\"0\"/></table>").ToString();
    }

    // ---- styles ----

    // Cell formats, each number format once. 0 is the plain cell, 1 the bold one for headers.
    sealed class Styles
    {
        public const int Header = 1;
        readonly List<(string? Format, bool Bold)> _formats = [(null, false), (null, true)];

        public int For(string? format) => Index(format, false);
        public int Bold(int style) => Index(_formats[style].Format, true);

        int Index(string? format, bool bold)
        {
            int at = _formats.IndexOf((format, bold));
            if (at >= 0) return at;
            _formats.Add((format, bold));
            return _formats.Count - 1;
        }

        public string Xml()
        {
            var custom = _formats.Select(f => f.Format).Where(f => f != null).Distinct().ToList();
            var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            if (custom.Count > 0)
            {
                sb.Append($"<numFmts count=\"{custom.Count}\">");
                for (int i = 0; i < custom.Count; i++) sb.Append($"<numFmt numFmtId=\"{164 + i}\" formatCode=\"{SecurityElement.Escape(custom[i])}\"/>");
                sb.Append("</numFmts>");
            }
            sb.Append("<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Yu Gothic\"/></font><font><b/><sz val=\"11\"/><name val=\"Yu Gothic\"/></font></fonts>");
            sb.Append("<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>");
            sb.Append("<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>");
            sb.Append("<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>");
            sb.Append($"<cellXfs count=\"{_formats.Count}\">");
            foreach (var (format, bold) in _formats)
            {
                int id = format == null ? 0 : 164 + custom.IndexOf(format);
                sb.Append($"<xf numFmtId=\"{id}\" fontId=\"{(bold ? 1 : 0)}\" fillId=\"0\" borderId=\"0\" xfId=\"0\"{(format == null ? "" : " applyNumberFormat=\"1\"")}{(bold ? " applyFont=\"1\"" : "")}/>");
            }
            return sb.Append("</cellXfs></styleSheet>").ToString();
        }
    }

    // ---- the file ----

    static void Package(string path, List<(string Name, string Xml, string? TableXml)> sheets, List<(string Name, string Refers)> defined, Styles styles)
    {
        const string head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";
        const string rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
        if (directory != null) Directory.CreateDirectory(directory);

        using var file = new FileStream(path, FileMode.Create);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        void Part(string name, string xml)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
            writer.Write(xml);
        }

        var types = new StringBuilder(head + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
        types.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>");
        types.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
        types.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");

        var book = new StringBuilder(head + $"<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"{rel}\"><sheets>");
        var rels = new StringBuilder(head + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");

        int tables = 0;
        for (int i = 0; i < sheets.Count; i++)
        {
            var (name, xml, tableXml) = sheets[i];
            int n = i + 1;
            Part($"xl/worksheets/sheet{n}.xml", xml);
            types.Append($"<Override PartName=\"/xl/worksheets/sheet{n}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            book.Append($"<sheet name=\"{SecurityElement.Escape(name)}\" sheetId=\"{n}\" r:id=\"rId{n}\"/>");
            rels.Append($"<Relationship Id=\"rId{n}\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet{n}.xml\"/>");
            if (tableXml == null) continue;

            tables++;
            Part($"xl/tables/table{tables}.xml", tableXml);
            Part($"xl/worksheets/_rels/sheet{n}.xml.rels", head + $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/table\" Target=\"../tables/table{tables}.xml\"/></Relationships>");
            types.Append($"<Override PartName=\"/xl/tables/table{tables}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml\"/>");
        }

        book.Append("</sheets>");
        if (defined.Count > 0)
        {
            book.Append("<definedNames>");
            foreach (var (name, refers) in defined) book.Append($"<definedName name=\"{SecurityElement.Escape(name)}\">{SecurityElement.Escape(refers)}</definedName>");
            book.Append("</definedNames>");
        }
        // Excel calculates every formula when it opens the file: what the book calculated is only what a viewer shows.
        book.Append("<calcPr fullCalcOnLoad=\"1\"/></workbook>");
        rels.Append($"<Relationship Id=\"rId{sheets.Count + 1}\" Type=\"{rel}/styles\" Target=\"styles.xml\"/></Relationships>");

        Part("[Content_Types].xml", types.Append("</Types>").ToString());
        Part("_rels/.rels", head + $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Part("xl/workbook.xml", book.ToString());
        Part("xl/_rels/workbook.xml.rels", rels.ToString());
        Part("xl/styles.xml", styles.Xml());
    }
}
