using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Soro;

/// <summary>
/// A workbook of Excel (`.xlsx`, `.xlsm`) read as a folder of its sheets: `from "成績.xlsx/課題1"`, `from "提出/*/成績.xlsx/課題1"`
/// (DESIGN.md §11.228). It is for reading: nothing is written back to a workbook.
///
/// A sheet is set out as a CSV file in the folder its workbook is unpacked into (<see cref="Packed"/>), and everything that
/// reads a CSV file reads that. Its first line is the first row of the sheet that holds anything (or the first of the
/// cells the book says, `range B3:F40`), its columns those from the leftmost cell that holds anything to the rightmost;
/// each row of the sheet under it is one record, an empty row an empty line. So a row is named by the row of the sheet it
/// is (`成績.xlsx/課題1:7`): what is written beside the CSV (<see cref="Laid"/>) says which row of the sheet each line is.
///
/// A cell is what Excel shows of it, as Soro reads it: a number as Excel keeps it to 15 digits, a date or a time by the
/// format of the cell (`2027-01-31`, `2027-01-31 10:24:00`, `1:30:00`), a percentage with its `%`, TRUE and FALSE as
/// `true` and `false`, an error as Excel writes it (`#DIV/0!`). A formula is its value as Excel last calculated it; a
/// formula no program calculated is written as itself (`=SUM(B2:B9)`), so that it is no number.
/// </summary>
public static partial class Sheets
{
    /// <summary>Whether a file is a workbook of Excel, read as a folder of its sheets.</summary>
    public static bool Is(string name) =>
        name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".xlsm", StringComparison.OrdinalIgnoreCase);

    /// <summary>What Excel writes beside a workbook it has open (`~$成績.xlsx`): who has it open, no workbook.</summary>
    public static bool IsOwner(string name) => name.StartsWith("~$", StringComparison.Ordinal);

    /// <summary>The cells of a sheet the book reads (`range B3:F40`, from 1); an open end (`range B3`): to the last that holds anything.</summary>
    public sealed record Range(int Top, int Left, int Bottom, int Right)
    {
        public override string ToString() => Bottom == int.MaxValue ? Cell(Top, Left) : $"{Cell(Top, Left)}:{Cell(Bottom, Right)}";
    }

    /// <summary>The cells `range` says (`B3`, `B3:F40`); null: it says none.</summary>
    public static Range? ReadRange(string said)
    {
        var parts = said.Trim().Split(':');
        if (parts.Length is < 1 or > 2 || ReadCell(parts[0]) is not var (top, left)) return null;
        if (parts.Length == 1) return new Range(top, left, int.MaxValue, int.MaxValue);
        if (ReadCell(parts[1]) is not var (bottom, right) || bottom < top || right < left) return null;
        return new Range(top, left, bottom, right);
    }

    /// <summary>A cell as Excel names it (`B3`, `$B$3`): its row and its column, from 1.</summary>
    public static (int Row, int Column)? ReadCell(string said)
    {
        said = said.Trim().Replace("$", "");
        int at = 0, column = 0;
        while (at < said.Length && char.IsAsciiLetter(said[at]))
        {
            column = column * 26 + (char.ToUpperInvariant(said[at++]) - 'A' + 1);
            if (column > 16384) return null;
        }
        if (at == 0 || at == said.Length) return null;
        return int.TryParse(said.AsSpan(at), NumberStyles.None, CultureInfo.InvariantCulture, out int row) && row is >= 1 and <= 1048576 ? (row, column) : null;
    }

    /// <summary>The letters of a column (1: A, 27: AA).</summary>
    public static string Letters(int column)
    {
        var name = new StringBuilder();
        for (; column > 0; column = (column - 1) / 26) name.Insert(0, (char)('A' + (column - 1) % 26));
        return name.ToString();
    }

    static string Cell(int row, int column) => Letters(column) + row.ToString(CultureInfo.InvariantCulture);

    /// <summary>What is said when something would write to a sheet.</summary>
    public const string ReadOnly = "A sheet of a workbook of Excel is read as a table: Soro does not write to it. Nothing was changed.";

    // ---- the files of a workbook ----

    /// <summary>
    /// The sheets of a workbook a path into it names, each set out as a CSV file in <paramref name="folder"/> (made when first
    /// named). <paramref name="rest"/>: what follows the workbook in the path, a sheet's name or a pattern of names (`*`); none
    /// names its one sheet. InvalidDataException: it cannot be read as a workbook, or names no sheet it has.
    /// </summary>
    internal static FileInfo[] Files(FileInfo workbook, string[] rest, string folder)
    {
        if (rest.Length > 1) return [];
        var book = SheetsOf(workbook);
        string[] names = [.. book.Sheets.Select(s => s.Name)];
        List<(string Name, string Part)> named;
        if (rest.Length == 0)
        {
            if (book.Sheets.Count != 1)
                throw new InvalidDataException($"{workbook.Name} has {book.Sheets.Count} sheets ({Listed(names)}): name the one to read, \"{workbook.Name}/{names.FirstOrDefault()}\"");
            named = book.Sheets;
        }
        else
        {
            var expression = System.IO.Enumeration.FileSystemName.TranslateWin32Expression(rest[0]);
            named = [.. book.Sheets.Where(s => System.IO.Enumeration.FileSystemName.MatchesWin32Expression(expression, s.Name, ignoreCase: true))];
            if (named.Count == 0 && rest[0].IndexOfAny(['*', '?']) < 0)
                throw new InvalidDataException($"{workbook.Name} has no sheet '{rest[0]}': its sheets are {Listed(names)}");
        }
        var found = new List<FileInfo>();
        foreach (var (name, part) in named)
        {
            var target = Path.Combine(folder, Escape(name) + ".csv");
            Packed.Unpack(target, -1, temp => Write(workbook, Open(workbook), part, null, temp));
            found.Add(new FileInfo(target));
        }
        return [.. found];
    }

    static string Listed(IEnumerable<string> names) => string.Join(", ", names.Take(12)) + (names.Count() > 12 ? ", …" : "");

    /// <summary>
    /// The cells of a sheet the book says (`range B3:F40`) as a CSV file: made once for the workbook as it stands, and kept
    /// (MadeFiles). <paramref name="sheet"/>: the CSV the sheet was set out as (whose workbook and name <see cref="Packed.Shown"/> gives).
    /// </summary>
    public static string Csv(string sheet, Range range)
    {
        var shown = Packed.Shown(sheet);
        if (shown == sheet || Path.GetDirectoryName(shown) is not { } path || !Is(path))
            throw new InvalidDataException($"`range` says which cells of a sheet of Excel are read: {Path.GetFileName(sheet)} is no sheet (from \"BOOK.xlsx/SHEET\")");
        var name = Path.GetFileName(shown);
        var workbook = new FileInfo(path);
        return MadeFiles.Of(workbook, "sheet", name + "\n" + range, ".csv", csv =>
        {
            var book = Open(workbook);
            var part = book.Sheets.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)).Part
                ?? throw new InvalidDataException($"{workbook.Name} has no sheet '{name}'");
            Write(workbook, book, part, range, csv);
        });
    }

    // A sheet's name as the name of a file: what a file's name cannot hold, and `%`, as `%` and its code.
    internal static string Escape(string name)
    {
        var escaped = new StringBuilder(name.Length);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            bool end = i == name.Length - 1 && c is '.' or ' ';
            if (c is '%' or '"' or '<' or '>' or '|' or < ' ' || end) escaped.Append('%').Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
            else escaped.Append(c);
        }
        return escaped.ToString();
    }

    /// <summary>The sheet's name a file it was set out as is named by (`課題1` of `課題1.csv`).</summary>
    internal static string Unescape(string file)
    {
        if (file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) file = file[..^4];
        if (!file.Contains('%')) return file;
        var name = new StringBuilder(file.Length);
        for (int i = 0; i < file.Length; i++)
            if (file[i] == '%' && i + 2 < file.Length &&int.TryParse(file.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code)) { name.Append((char)code); i += 2; }
            else name.Append(file[i]);
        return name.ToString();
    }

    // ---- where its rows are ----

    /// <summary>
    /// How a sheet was laid out as a CSV file: the row and the column of the sheet its first line is of, and, when a cell
    /// holds a line break (so that a record takes more lines than one), the line each record starts on.
    /// </summary>
    public sealed record Layout(int Top, int Left, int[]? Starts, int Uncalculated, int Errors, string? TableAt, string? TableEnd)
    {
        /// <summary>
        /// The `range` that reads the table of the sheet without what stands over and under it (a title, a row of totals:
        /// rows that name fewer than half of its columns); null: the sheet as it is.
        /// </summary>
        public string? Suggested => TableAt == null && TableEnd == null ? null : (TableAt ?? Cell(Top, Left)) + (TableEnd != null ? ":" + TableEnd : "");

        /// <summary>
        /// What is wrong with reading the sheet from its first row, when that row looks like a title over the table (it names
        /// fewer than half of the columns under it): where the table may start instead. Null: nothing.
        /// </summary>
        public string? Titled(string sheet) => TableAt == null ? null
            : $"row {Top} of {sheet} names fewer than half of the columns under it: it looks like a title over the table, not its line of names. Say where the table is, its line of names first: `range {Suggested}` under the table (or `range {Cell(Top, Left)}`, to read the sheet from that row)";
        /// <summary>The names of its columns, as its first line has them (a cell that held nothing: the letters of its column).</summary>
        public string[] Names { get; init; } = [];

        internal Lazy<Dictionary<(int, int), string>>? Formulas { get; init; }

        /// <summary>
        /// The formula of a cell (without its `=`) of a row of the sheet, in a column of the CSV (from 0: its first is the
        /// column <see cref="Left"/> of the sheet); null: the cell holds no formula, what is in it was typed (or nothing is).
        /// </summary>
        public string? FormulaAt(int row, int field) =>
            Formulas?.Value.TryGetValue((row, Left + field), out var formula) == true ? formula : null;

        /// <summary>Whether it is of a sheet of Excel; else of a table of a database (<see cref="Databases"/>), which has no formulas.</summary>
        public bool Sheet { get; init; } = true;

        /// <summary>
        /// Of a table of a database, the place of each of its rows under the line of names, in order: its `rowid` (DESIGN.md
        /// §11.317). Null: the rows are counted from <see cref="Top"/> (the line of names is Top, the first row Top + 1).
        /// </summary>
        public int[]? Places { get; init; }

        /// <summary>The row of the sheet a record that starts on a line of the CSV (from 0) is; -1: no record starts there.</summary>
        public int Row(int line)
        {
            int k = line;
            if (Starts != null) { k = Array.BinarySearch(Starts, line); if (k < 0) return -1; }
            return Places == null || k == 0 ? Top + k : k - 1 < Places.Length ? Places[k - 1] : -1;
        }

        /// <summary>The line of the CSV (from 0) a row of the sheet starts on; -1: it is not among them.</summary>
        public int Line(int row)
        {
            int k = row - Top;
            if (Places != null && k != 0) k = Array.BinarySearch(Places, row) is >= 0 and var at ? at + 1 : -1;
            if (k < 0) return -1;
            if (Starts == null) return k;
            return k < Starts.Length ? Starts[k] : -1;
        }
    }

    static readonly ConcurrentDictionary<string, Layout?> Layouts = new(Workbook.PathComparer);

    /// <summary>How the CSV file at a path was laid out of a sheet, or of a table of a database; null: it is none made of either.</summary>
    public static Layout? Laid(string csv)
    {
        if (!csv.StartsWith(MadeFiles.Root, Workbook.PathComparison)) return null;
        return Layouts.GetOrAdd(csv, static csv =>
        {
            try
            {
                var lines = File.ReadAllLines(csv + MadeFiles.Beside);
                var head = lines.Length > 0 ? lines[0].Split(' ') : [];
                // (Of a table of a database: `table`, and the places of its rows on the fourth line. DESIGN.md §11.317.)
                if (head is not [var kind and ("sheet" or "table"), var top, var left, var uncalculated, var errors, var title, var end]) return null;
                if (kind == "table")
                    return new Layout(int.Parse(top, CultureInfo.InvariantCulture), int.Parse(left, CultureInfo.InvariantCulture),
                        lines.Length > 1 && lines[1].Length > 0 ? [.. lines[1].Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture))] : null, 0, 0, null, null)
                    {
                        Sheet = false,
                        Names = lines.Length > 2 ? lines[2].Split('\t') : [],
                        Places = lines.Length > 3 && lines[3].Length > 0 ? [.. lines[3].Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture))] : null,
                    };
                int[]? starts = lines.Length > 1 && lines[1].Length > 0 ? [.. lines[1].Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture))] : null;
                return new Layout(int.Parse(top, CultureInfo.InvariantCulture), int.Parse(left, CultureInfo.InvariantCulture), starts,
                    int.Parse(uncalculated, CultureInfo.InvariantCulture), int.Parse(errors, CultureInfo.InvariantCulture), title == "-" ? null : title, end == "-" ? null : end)
                {
                    Names = lines.Length > 2 ? lines[2].Split('\t') : [],
                    Formulas = new Lazy<Dictionary<(int, int), string>>(() =>
                    {
                        var all = new Dictionary<(int, int), string>();
                        foreach (var line in lines.Skip(3))
                            if (line.Split('\t', 3) is [var r, var c, var f] && int.TryParse(r, CultureInfo.InvariantCulture, out int row) && int.TryParse(c, CultureInfo.InvariantCulture, out int column))
                                all[(row, column)] = f;
                        return all;
                    }),
                };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { return null; }
        });
    }

    // ---- reading a workbook ----

    enum Shown { Plain, Date, Time, DateTime, Span, Percent }

    sealed record Book(List<(string Name, string Part)> Sheets, bool Date1904, string[] Strings, Shown[] Styles);

    sealed record SheetList(long Length, DateTime Written, List<(string Name, string Part)> Sheets, bool Date1904);

    // The sheets of each workbook as it stood when they were asked for: a book lists its files at every version.
    static readonly ConcurrentDictionary<string, SheetList> ListedOf = new(Workbook.PathComparer);

    // The sheets of a workbook, by their names, and the part of the workbook each is.
    static SheetList SheetsOf(FileInfo workbook)
    {
        long length;
        DateTime written;
        lock (workbook) { workbook.Refresh(); length = workbook.Length; written = workbook.LastWriteTimeUtc; }
        if (ListedOf.TryGetValue(workbook.FullName, out var known) && known.Length == length && known.Written == written) return known;
        try
        {
            using var zip = ZipFile.OpenRead(workbook.FullName);
            var listed = List(zip, workbook.Name) with { Length = length, Written = written };
            if (ListedOf.Count >= 1000) ListedOf.Clear();
            return ListedOf[workbook.FullName] = listed;
        }
        catch (Exception e) when (e is InvalidDataException or XmlException && e.Message is var why)
        {
            throw new InvalidDataException(why.StartsWith(workbook.Name, StringComparison.Ordinal) ? why : $"{workbook.Name} cannot be read as a workbook of Excel: {why}", e);
        }
    }

    static Book Open(FileInfo workbook)
    {
        try
        {
            using var zip = ZipFile.OpenRead(workbook.FullName);
            var listed = List(zip, workbook.Name);
            string[] strings = zip.GetEntry("xl/sharedStrings.xml") is { } shared ? [.. Elements(shared, "si", Text)] : [];
            return new Book(listed.Sheets, listed.Date1904, strings, zip.GetEntry("xl/styles.xml") is { } styles ? Styles(styles) : []);
        }
        catch (Exception e) when (e is InvalidDataException or XmlException && e.Message is var why)
        {
            throw new InvalidDataException(why.StartsWith(workbook.Name, StringComparison.Ordinal) ? why : $"{workbook.Name} cannot be read as a workbook of Excel: {why}", e);
        }
    }

    static SheetList List(ZipArchive zip, string name)
    {
        {
            var main = zip.GetEntry("xl/workbook.xml") ?? throw new InvalidDataException($"{name} cannot be read as a workbook of Excel: it holds no xl/workbook.xml");
            var targets = new Dictionary<string, string>(StringComparer.Ordinal);
            if (zip.GetEntry("xl/_rels/workbook.xml.rels") is { } rels)
                foreach (var (id, target) in Elements(rels, "Relationship", r => { var one = (r.GetAttribute("Id") ?? "", r.GetAttribute("Target") ?? ""); r.Read(); return one; }))
                    targets[id] = target.StartsWith('/') ? target[1..] : "xl/" + target;
            bool date1904 = false;
            var sheets = new List<(string, string)>();
            using (var reader = Reader(main))
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element) continue;
                    if (reader.LocalName == "workbookPr") date1904 = reader.GetAttribute("date1904") is "1" or "true";
                    else if (reader.LocalName == "sheet")
                    {
                        var id = reader.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships") ?? "";
                        // (A sheet of a chart, or of a dialog, holds no cells.)
                        if (reader.GetAttribute("name") is { } sheet && targets.TryGetValue(id, out var part) && part.Contains("/worksheets/", StringComparison.OrdinalIgnoreCase))
                            sheets.Add((sheet, part));
                    }
                }
            return new SheetList(0, default, sheets, date1904);
        }
    }

    static XmlReader Reader(ZipArchiveEntry entry) =>
        XmlReader.Create(entry.Open(), new XmlReaderSettings { IgnoreWhitespace = false, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = true });

    // Each element of a name in a part, as what is made of it (the reader stands on the element, and is moved past its start).
    static IEnumerable<T> Elements<T>(ZipArchiveEntry entry, string name, Func<XmlReader, T> make)
    {
        using var reader = Reader(entry);
        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == name) yield return make(reader);
            else reader.Read();
        }
    }

    // The text an element holds (a shared string, a string of a cell): of its runs too, without the reading of its kanji
    // (`rPh`: what Excel keeps of how a Japanese text was typed). The reader is left after the element.
    static string Text(XmlReader reader)
    {
        if (reader.IsEmptyElement) { reader.Read(); return ""; }
        var text = new StringBuilder();
        int depth = reader.Depth;
        reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName is "rPh" or "phoneticPr") { reader.Skip(); continue; }
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "t") { text.Append(reader.ReadElementContentAsString()); continue; }
            reader.Read();
        }
        if (reader.NodeType == XmlNodeType.EndElement) reader.Read();
        return text.ToString();
    }

    // How each style of a cell shows a number: by the format it has (built in, or written in the workbook).
    static Shown[] Styles(ZipArchiveEntry entry)
    {
        var formats = new Dictionary<int, string>();
        var styles = new List<Shown>();
        using var reader = Reader(entry);
        bool cellStyles = false;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "cellXfs") cellStyles = false;
            if (reader.NodeType != XmlNodeType.Element) continue;
            if (reader.LocalName == "numFmt" && int.TryParse(reader.GetAttribute("numFmtId"), CultureInfo.InvariantCulture, out int id))
                formats[id] = reader.GetAttribute("formatCode") ?? "";
            else if (reader.LocalName == "cellXfs") cellStyles = !reader.IsEmptyElement;
            else if (cellStyles && reader.LocalName == "xf")
            {
                int format = int.TryParse(reader.GetAttribute("numFmtId"), CultureInfo.InvariantCulture, out int f) ? f : 0;
                styles.Add(formats.TryGetValue(format, out var code) ? OfFormat(code) : BuiltIn(format));
            }
        }
        return [.. styles];
    }

    // The formats Excel has without writing them: of dates and times, and of percentages. (27 to 36 and 50 to 58 are dates
    // and times in Japanese, Chinese and Korean Excel; 32, 33 the times of them.)
    static Shown BuiltIn(int id) => id switch
    {
        9 or 10 => Shown.Percent,
        14 or 15 or 16 or 17 => Shown.Date,
        18 or 19 or 20 or 21 or 45 or 47 or 32 or 33 => Shown.Time,
        22 => Shown.DateTime,
        46 => Shown.Span,
        >= 27 and <= 36 or >= 50 and <= 58 => Shown.Date,
        _ => Shown.Plain,
    };

    /// <summary>How a number is shown by a format of Excel's (`yyyy/m/d`, `h:mm`, `[h]:mm:ss`, `0.0%`): of its first part.</summary>
    static Shown OfFormat(string code)
    {
        var plain = new StringBuilder();
        bool span = false;
        for (int i = 0; i < code.Length; i++)
        {
            char c = code[i];
            if (c == ';') break;
            if (c == '"') { int end = code.IndexOf('"', i + 1); i = end < 0 ? code.Length : end; continue; }
            if (c is '\\' or '_' or '*') { i++; continue; }
            if (c == '[')
            {
                int end = code.IndexOf(']', i + 1);
                var inside = end < 0 ? "" : code[(i + 1)..end].ToLowerInvariant();
                if (inside.Length > 0 && inside.All(ch => ch is 'h' or 'm' or 's')) span = true;
                i = end < 0 ? code.Length : end;
                continue;
            }
            plain.Append(char.ToLowerInvariant(c));
        }
        var said = plain.ToString().Replace("general", "");
        if (span) return Shown.Span;
        bool time = said.Contains('h') || said.Contains('s') || said.Contains("am/pm") || said.Contains("a/p");
        bool date = said.Contains('y') || said.Contains('d') || said.Contains('g') || Era(said) || !time && said.Contains('m');
        if (date && time) return Shown.DateTime;
        if (date) return Shown.Date;
        if (time) return Shown.Time;
        return said.Contains('%') ? Shown.Percent : Shown.Plain;

        // (`e` is the year of an era, `ge.m.d`; not the `E+` of a number written with its power of ten.)
        static bool Era(string said)
        {
            for (int i = 0; i < said.Length; i++)
                if (said[i] == 'e' && (i + 1 >= said.Length || said[i + 1] is not ('+' or '-'))) return true;
            return false;
        }
    }

    // ---- setting a sheet out ----

    // The cells of a sheet that hold anything, row by row: of each row, the columns (in their order). What they hold is put
    // aside in a file as the sheet is read, and read again from it: what is held grows with the rows, not with what their
    // cells hold (Excel's sheet has a million rows).
    sealed record Row(int Number, int[] Columns);

    static void Write(FileInfo workbook, Book book, string part, Range? range, string csv)
    {
        var rows = new List<Row>();
        // (Which cells are errors or formulas no program calculated: counted of the cells read.)
        var marked = new List<(int Row, int Column, char Kind)>();
        var shared = new Dictionary<string, (int, int, string)>(StringComparer.Ordinal);
        // What the cells hold, and their formulas, in the order the sheet has them: a kind (0 what it shows, 1 its formula),
        // its row, its column, the text.
        var aside = MadeFiles.Temp(csv) + ".cells.tmp";
        try
        {
            using (var cellsOut = new BinaryWriter(new FileStream(aside, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20), Encoding.UTF8))
            {
                try
                {
                    using var zip = ZipFile.OpenRead(workbook.FullName);
                    var entry = zip.GetEntry(part) ?? throw new InvalidDataException($"{workbook.Name} holds no {part}");
                    using var reader = Reader(entry);
                    int rowNumber = 0, column = 0;
                    var columns = new List<int>();
                    void Done()
                    {
                        if (rowNumber > 0) rows.Add(new Row(rowNumber, [.. columns]));
                        columns.Clear();
                    }
                    while (reader.Read())
                    {
                        if (reader.NodeType != XmlNodeType.Element) continue;
                        if (reader.LocalName == "row")
                        {
                            Done();
                            int was = rowNumber;
                            rowNumber = int.TryParse(reader.GetAttribute("r"), CultureInfo.InvariantCulture, out int r) ? r : rowNumber + 1;
                            if (rowNumber <= was) throw new InvalidDataException($"{workbook.Name}: the rows of the sheet are not in order (row {rowNumber} after row {was}), as Excel writes them");
                            column = 0;
                        }
                        else if (reader.LocalName == "c" && rowNumber > 0)
                        {
                            column = reader.GetAttribute("r") is { } at && ReadCell(at) is var (_, c) ? c : column + 1;
                            var (text, kind, formula) = CellText(reader, book, rowNumber, column, shared);
                            if (kind is 'u' or 'e') marked.Add((rowNumber, column, kind));
                            if (formula != null) { cellsOut.Write((byte)1); cellsOut.Write(rowNumber); cellsOut.Write(column); cellsOut.Write(formula); }
                            // (A break of a line inside a cell is one \n: a line of the CSV, which the rows' places count.)
                            if (text.Contains('\r')) text = text.Replace("\r\n", "\n").Replace('\r', '\n');
                            if (text.Length > 0) { cellsOut.Write((byte)0); cellsOut.Write(rowNumber); cellsOut.Write(column); cellsOut.Write(text); columns.Add(column); }
                        }
                    }
                    Done();
                }
                catch (XmlException e) { throw new InvalidDataException($"{workbook.Name} cannot be read as a workbook of Excel: {e.Message}", e); }
            }
            Lay(rows, marked, range, aside, csv);
        }
        finally
        {
            try { File.Delete(aside); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    // The CSV of the cells read, and what is written beside it, of the rows and the cells put aside.
    static void Lay(List<Row> rows, List<(int Row, int Column, char Kind)> marked, Range? range, string aside, string csv)
    {
        // Which cells: those the book says, or from the first row and the leftmost column that hold anything to the last.
        bool Inside(int column) => range == null || column >= range.Left && column <= range.Right;
        bool Within(Row row) => range == null || row.Number >= range.Top && row.Number <= range.Bottom;
        var held = rows.Where(r => Within(r) && r.Columns.Any(Inside)).ToList();
        int top = range?.Top ?? (held.Count > 0 ? held[0].Number : 1);
        int left = range?.Left ?? (held.Count > 0 ? held.Min(r => r.Columns.Where(Inside).Min()) : 1);
        int right = range is { Right: < int.MaxValue } ? range.Right : held.Count > 0 ? held.Max(r => r.Columns.Where(Inside).Max()) : left;
        int bottom = range is { Bottom: < int.MaxValue } ? range.Bottom : held.Count > 0 ? held[^1].Number : top;
        bool Read(int row, int column) => row >= top && row <= bottom && column >= left && column <= right;

        // A first row that names few of the columns under it (a title over the table, `物理実験 第3回` in A1) is no line of names:
        // read so, the table would quietly be of other columns. Where a row names at least half of them, the table may start.
        // (And rows under the table that name few of them, a row of totals, are said by soro_inspectFile: TableEnd.)
        string title = "-", end = "-";
        if (range == null && right > left)
        {
            int width = right - left + 1;
            int Filled(Row row) => row.Columns.Count(c => c >= left && c <= right);
            if (held.Count > 0 && held[0].Number == top && Filled(held[0]) * 2 < width)
                foreach (var row in held)
                    if (row.Number > top && Filled(row) * 2 >= width)
                    {
                        title = Cell(row.Number, row.Columns.Where(c => c >= left).Min());
                        break;
                    }
            if (held.LastOrDefault(r => Filled(r) * 2 >= width) is { } full && full.Number > top && full.Number < bottom)
                end = Cell(full.Number, right);
        }

        var starts = new List<int>();
        string[] names = [];
        bool broken = false;
        int line = 0;
        var formulas = new StringBuilder();
        using (var cellsIn = new BinaryReader(new FileStream(aside, FileMode.Open, FileAccess.Read, FileShare.None, 1 << 20, FileOptions.SequentialScan), Encoding.UTF8))
        using (var stream = new FileStream(csv, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete, 1 << 20))
        using (var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16) { NewLine = "\n" })
        {
            var texts = new string?[right - left + 1];
            long length = cellsIn.BaseStream.Length;
            // (The next cell put aside, read one ahead: a row is all those of its number.)
            (byte Kind, int Row, int Column, string Text)? next = null;
            void Ahead() => next = cellsIn.BaseStream.Position < length ? (cellsIn.ReadByte(), cellsIn.ReadInt32(), cellsIn.ReadInt32(), cellsIn.ReadString()) : null;
            Ahead();
            for (int number = top; number <= bottom; number++)
            {
                Array.Clear(texts);
                bool any = false;
                while (next is { } cell && cell.Row <= number)
                {
                    if (cell.Row == number && cell.Column >= left && cell.Column <= right)
                    {
                        if (cell.Kind == 0) { texts[cell.Column - left] = cell.Text; any = true; }
                        else formulas.Append(CultureInfo.InvariantCulture, $"{cell.Row}\t{cell.Column}\t{OneLine(cell.Text)}\n");
                    }
                    Ahead();
                }
                // (A cell of the first line that holds nothing names its column by its letters.)
                if (number == top)
                {
                    for (int c = 0; c < texts.Length; c++)
                        if (string.IsNullOrEmpty(texts[c])) { texts[c] = Letters(left + c); any = true; }
                    names = [.. texts.Select(t => t!)];
                }
                starts.Add(line);
                if (any)
                    for (int c = 0; c < texts.Length; c++)
                    {
                        if (c > 0) writer.Write(',');
                        if (texts[c] is { } text)
                        {
                            Field(writer, text);
                            foreach (char ch in text) if (ch == '\n') { line++; broken = true; }
                        }
                    }
                writer.Write('\n');
                line++;
            }
        }
        int uncalculated = marked.Count(m => m.Kind == 'u' && Read(m.Row, m.Column)), errors = marked.Count(m => m.Kind == 'e' && Read(m.Row, m.Column));
        // What is written beside it: how it was laid out (Laid), the names of its columns, and the formula of each cell read
        // that has one (FormulaAt: its row, its column, and the formula on one line).
        var beside = new StringBuilder($"sheet {top} {left} {uncalculated} {errors} {title} {end}\n{(broken ? string.Join(",", starts) : "")}\n");
        beside.Append(string.Join('\t', names.Select(OneLine))).Append('\n').Append(formulas);
        File.WriteAllText(csv + MadeFiles.Beside, beside.ToString());

        static string OneLine(string text) => text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
    }


    internal static void Field(TextWriter writer, string text)
    {
        // (A break of a line inside a cell is written as one \n: a line of the CSV, which the rows' places count.)
        if (text.Contains('\r')) text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        if (text.AsSpan().IndexOfAny(",\"\n") < 0 && text[0] != ' ' && text[^1] != ' ') { writer.Write(text); return; }
        writer.Write('"');
        writer.Write(text.Replace("\"", "\"\""));
        writer.Write('"');
    }

    // What a cell shows, and its kind ('e' an error, 'u' a formula no program calculated), and its formula (without its `=`;
    // null: none). The reader stands on the cell, and is left inside it, or after it. A formula Excel keeps once for many
    // cells (filled down: `<f t="shared" si="0" ref="D4:D9">D3*2</f>`, then `<f t="shared" si="0"/>`) is the first cell's,
    // its references moved as far as the cell is from it (`D4*2` in the next row).
    static (string Text, char Kind, string? Formula) CellText(XmlReader reader, Book book, int row, int column, Dictionary<string, (int Row, int Column, string Formula)> shared)
    {
        var type = reader.GetAttribute("t") ?? "n";
        int style = int.TryParse(reader.GetAttribute("s"), CultureInfo.InvariantCulture, out int s) ? s : 0;
        if (reader.IsEmptyElement) return ("", ' ', null);
        string? value = null, formula = null, inline = null;
        int depth = reader.Depth;
        reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                switch (reader.LocalName)
                {
                    case "v": value = reader.ReadElementContentAsString(); continue;
                    case "f":
                    {
                        string? kind = reader.GetAttribute("t"), si = reader.GetAttribute("si");
                        formula = reader.ReadElementContentAsString();
                        if (kind == "shared" && si != null)
                        {
                            if (formula.Length > 0) shared[si] = (row, column, formula);
                            else if (shared.TryGetValue(si, out var first)) formula = Moved(first.Formula, row - first.Row, column - first.Column);
                        }
                        continue;
                    }
                    case "is": inline = Text(reader); continue;
                }
            }
            reader.Read();
        }
        if (formula is { Length: 0 }) formula = null;
        var (text, said) = Showing(type, value, inline, formula, style, book);
        return (text, said, formula);
    }

    static (string Text, char Kind) Showing(string type, string? value, string? inline, string? formula, int style, Book book)
    {
        if (type == "inlineStr") return (inline ?? "", ' ');
        if (value == null)
            return formula != null ? ("=" + formula, 'u') : ("", ' ');
        switch (type)
        {
            case "s": return (int.TryParse(value, CultureInfo.InvariantCulture, out int k) && k >= 0 && k < book.Strings.Length ? book.Strings[k] : "", ' ');
            case "str": return (value, ' ');
            case "b": return (value is "1" or "true" ? "true" : "false", ' ');
            case "e": return (value, 'e');
            case "d": return (value.EndsWith("T00:00:00", StringComparison.Ordinal) ? value[..^9] : value.Replace('T', ' '), ' ');
        }
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) return (value, ' ');
        return (Number(number, style < book.Styles.Length ? book.Styles[style] : Shown.Plain, book.Date1904), ' ');
    }

    /// <summary>
    /// A formula with its references moved so many rows and columns, as Excel moves them when it fills a formula down or
    /// across: `D3*2` one row down is `D4*2`; what is fixed by `$` stays (`$D$3`). Not in a text in quotes, not a name of a
    /// function (`LOG10(`), not a part of a longer name.
    /// </summary>
    internal static string Moved(string formula, int rows, int columns)
    {
        if (rows == 0 && columns == 0) return formula;
        var moved = new StringBuilder(formula.Length + 8);
        int at = 0;
        while (at < formula.Length)
        {
            int quote = formula.IndexOf('"', at);
            int end = quote < 0 ? formula.Length : quote;
            moved.Append(Reference().Replace(formula[at..end], m =>
            {
                int column = 0;
                foreach (char c in m.Groups[2].Value.ToUpperInvariant()) column = column * 26 + (c - 'A' + 1);
                int row = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
                if (m.Groups[1].Value.Length == 0) column += columns;
                if (m.Groups[3].Value.Length == 0) row += rows;
                // (Moved off the sheet: Excel writes #REF!.)
                if (column < 1 || row < 1) return "#REF!";
                return m.Groups[1].Value + Letters(column) + m.Groups[3].Value + row.ToString(CultureInfo.InvariantCulture);
            }));
            if (quote < 0) break;
            int close = formula.IndexOf('"', quote + 1);
            while (close >= 0 && close + 1 < formula.Length && formula[close + 1] == '"') close = formula.IndexOf('"', close + 2);
            end = close < 0 ? formula.Length : close + 1;
            moved.Append(formula, quote, end - quote);
            at = end;
        }
        return moved.ToString();
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<![A-Za-z0-9_.$])(\$?)([A-Za-z]{1,3})(\$?)([0-9]{1,7})(?![A-Za-z0-9_(])")]
    private static partial System.Text.RegularExpressions.Regex Reference();

    // A number as its format shows it: a date, a time, a length of time, a percentage, or the number to 15 digits.
    static string Number(double number, Shown shown, bool date1904)
    {
        switch (shown)
        {
            case Shown.Percent: return Decimal(number * 100) + "%";
            case Shown.Span: return Span(number);
            case Shown.Time when number is >= 0 and < 1: return Span(number);
            case Shown.Date or Shown.Time or Shown.DateTime when Moment(number, date1904) is { } at:
                return shown == Shown.Date && at.TimeOfDay == TimeSpan.Zero ? at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : at.ToString(at.Millisecond == 0 ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        }
        return Decimal(number);
    }

    // The number to the 15 digits Excel keeps and shows (0.1 + 0.2 is 0.3, as Excel shows it).
    static string Decimal(double number)
    {
        if (number == 0) return "0";
        if (Math.Abs(number) is var size && (size >= 7.9e27 || size < 1e-15)) return number.ToString("R", CultureInfo.InvariantCulture);
        return Workbook.OfDouble(number).ToString("0.############################", CultureInfo.InvariantCulture);
    }

    // The day a serial number of Excel is (1 is 1900-01-01; Excel counts a 1900-02-29 that was not, so a day before
    // 1900-03-01 is one less), to the millisecond. Null: none.
    static DateTime? Moment(double serial, bool date1904)
    {
        if (serial < 0 || serial >= 2958466) return null;
        var start = date1904 ? new DateTime(1904, 1, 1) : serial < 61 ? new DateTime(1899, 12, 31) : new DateTime(1899, 12, 30);
        long ms = (long)Math.Round(serial * 86_400_000d);
        return start.AddMilliseconds(ms);
    }

    // A length of time as Soro reads one (`1:30:00`, `3d 04:00:00`), from a number of days.
    static string Span(double days)
    {
        var span = TimeSpan.FromMilliseconds(Math.Round(Math.Abs(days) * 86_400_000d));
        var text = span.Days > 0 ? $"{span.Days}d {span.Hours:00}:{span.Minutes:00}:{span.Seconds:00}" : $"{span.Hours}:{span.Minutes:00}:{span.Seconds:00}";
        if (span.Milliseconds > 0) text += "." + span.Milliseconds.ToString("000", CultureInfo.InvariantCulture);
        return days < 0 ? "-" + text : text;
    }
}
