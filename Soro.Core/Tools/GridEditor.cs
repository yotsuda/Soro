using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

/// <summary>A change to one line of a file: the characters from Start to End (from 0) become Text. A line past the last one adds lines.</summary>
public sealed record LineEdit(string File, int Line, int Start, int End, string Text);

/// <summary>What a change in the grid comes to: the edits to make in the CSV files, and what to tell the reader.</summary>
/// <summary>Whole lines taken out of a file (from 0, both ends meant): rows deleted.</summary>
public sealed record LineCut(string File, int First, int Last);

public sealed record GridChange(bool Ok, string Message, IReadOnlyList<LineEdit> Edits)
{
    /// <summary>The lines to take out, besides the edits (never on a line an edit is on).</summary>
    public IReadOnlyList<LineCut> Cuts { get; init; } = [];

    /// <summary>
    /// What the edits and the cuts of the CSV files come to, said as changes of a table (see <see cref="TableOp"/>): a
    /// file that is open in its own grid is changed so, there, in place of the edits of its text.
    /// </summary>
    public IReadOnlyList<TableOp> Ops { get; init; } = [];
    public static GridChange Refuse(string why) => new(false, why, []);
}

/// <summary>
/// Turns what is done to a block of cells in the grid (a paste from Excel, a cut) into edits of the
/// CSV files. It writes nothing itself: the editor makes the edits, so they can be undone there.
///
/// A paste may cover calculated columns, as a block copied from a spreadsheet usually does. Those
/// cells are not written: they are compared with what the book calculates from the pasted data,
/// and the cells that differ are reported. Pasting a sheet is then also a check of the book against it.
/// </summary>
public static partial class GridEditor
{
    // ---- a statement written over several lines ----

    // A change of a book, made as everything here makes one: of a text in which each statement is on one line (the end
    // of its line is the end of the statement). Of a book that writes a statement over several lines (a bracket open at
    // the end of a line: DESIGN.md §11.493), it is made of the book with each statement on one line, and then said of
    // the book as it is written (SeveralLines). Every change of a book's text that is made here goes through this.
    static GridChange AsWritten(string bookPath, string bookText, Func<string, GridChange> change) =>
        SeveralLines.Of(bookText) is { } several ? several.Back(bookPath, change(several.Text)) : change(bookText);

    // ---- the clipboard ----

    /// <summary>The cells of a block as a spreadsheet copies it: tabs between cells, a line for each row, quotes around a cell with a line break in it.</summary>
    public static List<string[]> ParseClipboard(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == '\t') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n') { row.Add(cell.ToString()); cell.Clear(); rows.Add([.. row]); row.Clear(); }
            else if (c != '\r') cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add([.. row]); }
        return rows;
    }

    [GeneratedRegex(@"^(\d{4})年(\d{1,2})月(?:(\d{1,2})日)?$")]
    private static partial Regex JapaneseDate();

    // A number as a spreadsheet shows it: 1,200 / ¥1,200 / (1,200) / ▲1,200 / 12.5% / 1,200円.
    static bool TryShownNumber(string text, string unit, out decimal number, out bool percent, out int decimals)
    {
        var s = text.Normalize(NormalizationForm.FormKC).Trim();
        bool negative = false;
        if (s.Length > 2 && s[0] == '(' && s[^1] == ')') { negative = true; s = s[1..^1]; }
        if (s.Length > 1 && s[0] is '▲' or '△' or '−') { negative = true; s = s[1..]; }
        s = s.Replace(",", "").Replace(" ", "").Replace(" ", "").TrimStart('¥', '$', '€', '£', '\\');
        if (unit.Length > 0 && s.EndsWith(unit, StringComparison.Ordinal)) s = s[..^unit.Length];
        percent = s.EndsWith('%');
        if (percent) s = s[..^1];
        decimals = s.Contains('.') ? s.Length - s.IndexOf('.') - 1 : 0;
        bool ok = decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number);
        if (negative) number = -number;
        return ok;
    }

    static string Plain(decimal n) => n.ToString("0.############################", CultureInfo.InvariantCulture);

    /// <summary>
    /// A pasted cell as the CSV file should hold it for a column of this type: a number without its
    /// commas and currency sign, a date as 2027-01-31. What cannot be read as the type is kept as
    /// it came, so that it shows as an error on its cell instead of vanishing.
    /// </summary>
    public static string Normalize(string pasted, ColType type)
    {
        var text = pasted.Trim();
        if (text.Length == 0) return "";
        switch (type.Kind)
        {
            case TypeKind.Int or TypeKind.Number or TypeKind.Unit:
                if (!TryShownNumber(text, type.Unit?.ToString() ?? "", out var n, out bool percent, out _)) return text;
                return Plain(percent ? n / 100 : n);
            case TypeKind.Percent:
                return TryShownNumber(text, "", out var p, out bool isPercent, out _) ? Plain(p) + (isPercent ? "%" : "") : text;
            // (A column that writes its times its own way, `: datetime "M/d/yyyy h:mm:ss tt"`: what is typed that way is
            // kept, and a time typed as Soro writes one is written the column's way. DESIGN.md §11.286.)
            case TypeKind.DateTime when type.Written is { How: var how } && !how.Contains('z'):
                if (!ReferenceEquals(PatternRows.Stamped(text, how, default), text)) return text;
                return Workbook.TryDateTime(text, out var at) ? at.ToString(how, CultureInfo.InvariantCulture) : text;
            case TypeKind.Date or TypeKind.Month:
            {
                var s = text.Normalize(NormalizationForm.FormKC);
                var m = JapaneseDate().Match(s);
                if (m.Success) s = m.Groups[3].Success ? $"{m.Groups[1].Value}/{m.Groups[2].Value}/{m.Groups[3].Value}" : $"{m.Groups[1].Value}/{m.Groups[2].Value}";
                if (type is { Kind: TypeKind.Date, Written.How: var dayHow })
                    return DateOnly.TryParseExact(text, dayHow, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out _) ? text
                        : Workbook.TryDate(s, out var written) ? written.ToString(dayHow, CultureInfo.InvariantCulture) : text;
                if (type.Kind == TypeKind.Date && Workbook.TryDate(s, out var d)) return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (type.Kind == TypeKind.Month && Workbook.TryMonth(s, out var month)) return $"{month.Year:0000}-{month.Month:00}";
                // A whole date pasted into a column of months: its month.
                if (type.Kind == TypeKind.Month && Workbook.TryDate(s, out var day)) return $"{day.Year:0000}-{day.Month:00}";
                return text;
            }
            default:
                return text;
        }
    }

    static string Quote(string field, char between = ',') =>
        field.IndexOfAny([',', between, '"', '\n', '\r']) >= 0 || field != field.Trim() ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;

    // ---- paste ----

    /// <summary>
    /// Pastes a block with its top left cell at a row (from 0) and a column of a table.
    /// <paramref name="selectedRows"/> and <paramref name="selectedColumns"/>: the size of the
    /// selection; a single pasted cell fills it. Rows past the table's last are added to its file.
    /// </summary>
    public static GridChange Paste(Workbook wb, string bookText, string tableName, int row, string columnName, string clipboard, int selectedRows = 1, int selectedColumns = 1)
    {
        var t = wb.FindTable(tableName);
        if (t == null) return GridChange.Refuse($"No table '{tableName}'.");
        if (t.Decl.IsPivot) return GridChange.Refuse($"'{t.Name}' is a pivot: it is calculated. Paste into the table it is made from ('{t.Source?.Name}').");
        if (MadeFrom(wb, t) is { } made) return GridChange.Refuse(made);
        int first = t.Columns.FindIndex(c => c.Name == columnName);
        if (first < 0 || row < 0) return GridChange.Refuse("The place to paste at is not in the table any more.");

        if (wb.Hides(clipboard) is { } masked) return GridChange.Refuse(masked);
        var block = ParseClipboard(clipboard);
        if (block.Count == 0) return GridChange.Refuse("There is no text to paste.");
        if (block.Count == 1 && block[0].Length == 1 && (selectedRows > 1 || selectedColumns > 1))
            block = [.. Enumerable.Range(0, selectedRows).Select(_ => Enumerable.Repeat(block[0][0], selectedColumns).ToArray())];

        int width = block.Max(r => r.Length);
        if (first + width > t.Columns.Count)
            return GridChange.Refuse($"The block is {width} columns wide, but from '{columnName}' only {t.Columns.Count - first} columns are left ({string.Join(", ", t.Columns.Skip(first).Select(c => c.Name))}). Nothing was changed.");

        var sets = new Dictionary<(int Row, Column Column), string>();
        var pastedOverCalculated = new List<(int Row, Column Column, string Text)>();
        for (int i = 0; i < block.Count; i++)
        {
            for (int j = 0; j < block[i].Length; j++)
            {
                var column = t.Columns[first + j];
                if (IsData(column)) sets[(row + i, column)] = Normalize(block[i][j], TypeOf(wb, t, column));
                else if (block[i][j].Trim().Length > 0) pastedOverCalculated.Add((row + i, column, block[i][j]));
            }
        }
        if (sets.Count == 0)
            return GridChange.Refuse($"Every column the block covers is calculated ({string.Join(", ", t.Columns.Skip(first).Take(width).Select(c => c.Name))}): there is nothing to write. Change the data they are calculated from.");

        var built = Build(wb, t, sets);
        if (!built.Ok) return built;

        // What the book makes of the pasted data, to compare the calculated columns with the block.
        var after = wb.With(bookText, Apply(wb, built.Edits));
        var table = after.FindTable(t.Name)!;
        int added = Math.Max(0, table.RowCount - t.RowCount);
        var message = new StringBuilder($"Pasted {block.Count} × {width} into '{t.Name}' at '{columnName}'");
        message.Append(added > 0 ? $": {sets.Count} cells written, {added} rows added." : $": {sets.Count} cells written.");

        foreach (var group in pastedOverCalculated.GroupBy(p => p.Column.Name))
        {
            var column = table.Find(group.Key);
            int agree = 0;
            var differ = new List<string>();
            foreach (var (r, _, text) in group)
            {
                if (column == null || r >= table.RowCount) continue;
                var value = after.GetCell(table, r, column);
                if (Agrees(after, text, value)) agree++;
                else differ.Add($"{after.LabelShown(table, r)}: pasted {text.Trim()}, calculated {(value is ErrorValue e ? $"error {e.Code}" : after.Shown(table, value, column))}");
            }
            message.Append($"\n'{group.Key}' is calculated, so it was not written: {agree} of {agree + differ.Count} pasted values agree with the book.");
            if (differ.Count > 0) message.Append($" Different: {string.Join("; ", differ.Take(5))}{(differ.Count > 5 ? $"; and {differ.Count - 5} more" : "")}.");
        }
        return built with { Message = message.ToString() };
    }

    // A pasted value agrees with a calculated one when they are equal to the digits the paste shows.
    static bool Agrees(Workbook wb, string pasted, Value value)
    {
        if (value is NumberValue n && TryShownNumber(pasted, n.Unit.ToString(), out var p, out bool percent, out int decimals))
        {
            if (percent) { p /= 100; decimals += 2; }
            return Math.Round(n.N, Math.Min(decimals, 28), MidpointRounding.AwayFromZero) == p;
        }
        return pasted.Trim() == wb.Format(value) || pasted.Trim() == wb.KeyText(value);
    }

    // ---- clear ----

    /// <summary>Empties the cells of the data in a block (a cut, or Delete). Calculated cells in it are left: they follow the data.</summary>
    public static GridChange Clear(Workbook wb, string tableName, int firstRow, int lastRow, IReadOnlyList<string> columns)
    {
        var t = wb.FindTable(tableName);
        if (t == null) return GridChange.Refuse($"No table '{tableName}'.");
        if (t.Decl.IsPivot) return GridChange.Refuse($"'{t.Name}' is a pivot: it is calculated, so there is nothing in it to cut.");
        if (MadeFrom(wb, t) is { } made) return GridChange.Refuse(made);

        var sets = new Dictionary<(int Row, Column Column), string>();
        foreach (var name in columns)
        {
            if (t.Find(name) is not { } column || !IsData(column)) continue;
            for (int r = Math.Max(firstRow, 0); r <= lastRow && r < t.RowCount; r++) sets[(r, column)] = "";
        }
        if (sets.Count == 0) return GridChange.Refuse("The selected cells are all calculated: there is nothing to empty.");
        var built = Build(wb, t, sets);
        return built.Ok ? built with { Message = "" } : built;
    }

    // ---- one cell typed ----

    /// <summary>Why a table is not changed from the preview, when the book says so (`readonly`); null: it may be.</summary>
    public static string? ReadOnly(Workbook wb, TableData t) =>
        t.Decl.ReadOnly ? $"'{t.Name}' is read only: the book says `readonly` under it. Take the line away to change its cells here."
        : wb.Decl.ReadOnly ? "The book is read only: it says `readonly`. Take the line away to change the cells of its tables here."
        // (Rows written in a book used are that book's lines.)
        : t.Decl.SourceFile == null && t.Source == null && !t.Decl.IsPivot && Elsewhere(wb, t) is { } shared ? shared
        : null;

    /// <summary>
    /// Why a table is not put together otherwise from the preview of this book: it is written in a book this one uses
    /// (`use "…"`), and every book that uses that one would change with it (DESIGN.md §11.232). Null: it is this book's.
    /// The cells of its files are typed as any table's: they are the data, not the book.
    /// </summary>
    public static string? Elsewhere(Workbook wb, TableData t) => Elsewhere(wb, wb.FindTable(t.Name)?.Decl.At ?? t.Decl.At, $"'{t.Name}'");

    /// <summary>Why a line of a book used is not written from here (null: it is of this book), said of <paramref name="what"/>.</summary>
    public static string? Elsewhere(Workbook wb, Syntax.Statement? at, string what) =>
        wb.Tree.UsedAt(at) is var (_, path, line)
            ? $"{what} is written in {Path.GetFileName(path)} (line {line}), which this book uses: change it there, and every book that uses it changes with it."
            : null;

    // Whether a line is of this book (not of one it uses): what the preview writes over or takes out.
    static bool Own(Workbook wb, Syntax.Statement at) => wb.Tree.UsedAt(at) == null;

    /// <summary>
    /// Why the cells of a table are not changed from its preview because it is made from another table (DESIGN.md §11.62):
    /// they are that table's, and a change there would be seen in every table made from it. Null: the table reads its
    /// file itself (with a `where` or a `sort` of its own too), or has its rows in the book. Said of the book's table, not
    /// of the reader's filtered or sorted look at it.
    /// </summary>
    public static string? MadeFrom(Workbook wb, TableData t)
    {
        var table = wb.FindTable(t.Name) ?? t;
        if (table.Own is not { Source: { } source } own || own.Decl.IsPivot) return null;
        // (By the name the book gives it: a table on the way between them has the name of the one made.)
        string from = table.Decl.SourceTable ?? source.Name;
        return $"'{t.Name}' is made from '{from}': its values are changed there, in '{from}' or its file.";
    }

    /// <summary>Whether the cells of a table's data are typed in the preview: not a pivot, not made from another table, not read only, not a file that is only read.</summary>
    public static bool Typed(Workbook wb, TableData t)
    {
        // (A table of several sources is looked at, for now: its cells are those of other tables.)
        if (t.Decl.IsPivot || t.Decl.Parts.Count > 0 || MadeFrom(wb, t) != null) return false;
        for (var held = t; held != null; held = held.Source)
            if (ReadOnly(wb, held) != null || held.Decl.ReadsText || held.Files.Any(JsonRows.Is) || held.Outlined) return false;
        return true;
    }

    /// <summary>
    /// The value typed into one cell of a table, as the reader looks at it (filtered or sorted too: the cell is found by
    /// its row). A cell of the data is written where it is kept: in its CSV file, or, for a row written in the book, on
    /// that row's line of the book (<paramref name="bookPath"/>, <paramref name="bookText"/>). What is typed is written as
    /// it is typed, as the grid of the file writes it (DESIGN.md §11.62): what the column cannot read, the book says.
    /// </summary>
    public static GridChange Set(Workbook wb, string bookPath, string bookText, TableData t, int row, string columnName, string value) =>
        AsWritten(bookPath, bookText, text => SetIn(wb, bookPath, text, t, row, columnName, value));

    static GridChange SetIn(Workbook wb, string bookPath, string bookText, TableData t, int row, string columnName, string value)
    {
        if (t.Decl.IsPivot) return GridChange.Refuse($"'{t.Name}' is a pivot: it is calculated. Change the table it is made from ('{t.Source?.Name}').");
        if (t.Find(columnName) is not { } column || row < 0 || row > t.RowCount) return GridChange.Refuse("The cell is not in the table any more.");
        if (!IsData(column)) return GridChange.Refuse($"'{column.Name}' is calculated: its formula is in the book.");
        if (MadeFrom(wb, t) is { } made) return GridChange.Refuse(made);
        if (wb.Hides(value) is { } masked) return GridChange.Refuse(masked);
        string written = value;
        // The row under the last: a new row, with this one cell. Of a table written in the book, a new `- ` line.
        if (row == t.RowCount && t.Decl.SourceFile == null && t.Source == null)
        {
            if (ReadOnly(wb, t) is { } held) return GridChange.Refuse(held);
            var own = t.Columns.Where(c => c.Raw != null).ToList();
            var all = bookText.Replace("\r\n", "\n").Split('\n');
            int after = Under(wb, all, t);
            string indent = t.Decl.Rows.Count > 0 && wb.LineOf(t.Decl.Rows[^1].At) - 1 < all.Length ? all[wb.LineOf(t.Decl.Rows[^1].At) - 1][..all[wb.LineOf(t.Decl.Rows[^1].At) - 1].IndexOf('-')] : "  ";
            string line = indent + "- " + string.Join(", ", own.Select(c => ReferenceEquals(c, Origin(column)) ? Quote(written) : "")).TrimEnd();
            return new GridChange(true, "", [new LineEdit(bookPath, after, all[after].Length, all[after].Length, "\n" + line)]);
        }
        if (wb.Home(t, row, column) is var (home, homeRow, origin) && home.Decl.SourceFile == null && home.Source == null && homeRow < home.Decl.Rows.Count)
        {
            // A row written in the book: `  - a, b, c`. The field is written where it stands, the blanks before it kept.
            if (ReadOnly(wb, home) is { } why) return GridChange.Refuse(why);
            int line = wb.LineOf(home.Decl.Rows[homeRow].At) - 1;
            var lines = bookText.Replace("\r\n", "\n").Split('\n');
            if (line >= lines.Length) return GridChange.Refuse("The row is not in the book any more.");
            string text = lines[line];
            int dash = text.IndexOf('-');
            int from = dash + 1;
            string rest = text[from..];
            int field = home.Columns.Where(c => c.Raw != null).ToList().IndexOf(origin);
            int count = Csv.FieldCount(rest, row: true);
            if (field < 0) return GridChange.Refuse("The cell is not in the table any more.");
            if (field < count)
            {
                var (start, end) = Csv.FieldSpan(rest, field, row: true);
                while (start < end && rest[start] == ' ') start++;
                return new GridChange(true, "", [new LineEdit(bookPath, line, from + start, from + end, Quote(written))]);
            }
            var tail = new StringBuilder();
            for (int f = count; f <= field; f++) tail.Append(f == 0 ? " " : ", ").Append(f == field ? Quote(written) : "");
            return new GridChange(true, "", [new LineEdit(bookPath, line, text.Length, text.Length, tail.ToString())]);
        }
        var built = Build(wb, t, new Dictionary<(int Row, Column Column), string> { [(row, column)] = written });
        return built.Ok ? built with { Message = "" } : built;
    }

    /// <summary>
    /// The value typed into a cell of a row the preview showed, said by the row's place in its file as the book read it
    /// (at a version of the file's grid: <paramref name="read"/>, null for the file on the disk), not by its place among
    /// the rows shown: the book calculated again since may have filtered and sorted the rows again, and put another row
    /// there (DESIGN.md §11.45). Of a table that reads the file itself; written as it is typed, as <see cref="Set"/> writes it.
    /// </summary>
    public static GridChange SetAt(Workbook wb, TableData t, string file, int fileRow, int? read, string columnName, string value)
    {
        t = t.Own;      // (of a table that chooses some rows of its file: the table that reads it, §11.47)
        if (t.Decl.IsPivot || t.Source != null || t.Decl.SourceFile == null) return GridChange.Refuse("The cell is not in a file the table reads.");
        if (t.Find(columnName) is not { } column) return GridChange.Refuse("The cell is not in the table any more.");
        if (!IsData(column)) return GridChange.Refuse($"'{column.Name}' is calculated: its formula is in the book.");
        if (ReadOnly(wb, t) is { } held) return GridChange.Refuse(held);
        if (wb.Hides(value) is { } masked) return GridChange.Refuse(masked);
        int field = t.Columns.Where(c => c.Raw != null).ToList().IndexOf(column);
        if (field < 0 || !t.Files.Contains(file, Workbook.PathComparer)) return GridChange.Refuse("The cell is not in the table any more.");
        string written = value;
        return new GridChange(true, "", []) { Ops = [new TableOp(file, TableOp.Set) { Row = fileRow, Read = read, Field = field, Value = written }] };
    }

    // ---- a column, a table: what a spreadsheet makes by typing a name ----

    // The last line of a table's block in the book (from 0): the lines under its head that are set in from the margin.
    static int Under(Workbook wb, string[] lines, TableData t)
    {
        int last = wb.LineOf(t.Decl.At) - 1;
        for (int i = last + 1; i < lines.Length && (lines[i].Length == 0 || char.IsWhiteSpace(lines[i][0])); i++)
            if (lines[i].Trim().Length > 0) last = i;
        return last;
    }

    /// <summary>
    /// A column added to a table from its preview, by what was typed over the place for a new one. A name: a column
    /// of the data, written into the first line of the table's CSV file (for a table written in the book: a `col`
    /// line). `NAME = FORMULA`: a calculated column, a `col` line of the book.
    /// </summary>
    public static GridChange AddColumn(Workbook wb, string bookPath, string bookText, TableData t, string typed) =>
        AsWritten(bookPath, bookText, text => AddColumnIn(wb, bookPath, text, t, typed));

    static GridChange AddColumnIn(Workbook wb, string bookPath, string bookText, TableData t, string typed)
    {
        if (Elsewhere(wb, t) is { } elsewhere) return GridChange.Refuse(elsewhere);
        t = t.Own;      // (of a table that chooses some rows of its file: the table that reads it, §11.47)
        typed = typed.Trim();
        if (typed.Length == 0) return GridChange.Refuse("");
        if (t.Decl.IsPivot) return GridChange.Refuse($"'{t.Name}' is a pivot: what it calculates is chosen over it, or written in the book.");
        if (ReadOnly(wb, t) is { } held) return GridChange.Refuse(held);
        int eq = typed.IndexOf('=');
        // `NAME : TYPE`: a column of the data with its type said, as a `col` line says it.
        string? type = null;
        if (eq < 0 && typed.IndexOf(':') is > 0 and var colon) (typed, type) = (typed[..colon].Trim(), typed[(colon + 1)..].Trim());
        string name = (eq < 0 ? typed : typed[..eq]).Trim();
        if (type is { Length: > 0 } && !Lexer.IsName(name)) return GridChange.Refuse($"'{name}' cannot be given a type: the book names a column by letters and digits, no blanks.");
        if (t.Find(name) != null) return GridChange.Refuse($"'{t.Name}' has a column '{name}' already.");
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        // Under the last line that says a column of the table (its head, when none does).
        // (A table that says none: over its first row when it is written in the book, else under its last line.)
        var said = t.Columns.Where(c => c.Decl != null && wb.LineOf(c.Decl.At) > wb.LineOf(t.Decl.At)).Select(c => wb.LineOf(c.Decl!.At) - 1).ToList();
        int after = said.Count > 0 ? said.Max() : t.Decl.Rows.Count > 0 ? wb.LineOf(t.Decl.Rows[0].At) - 2 : Under(wb, lines, t);
        LineEdit Col(string says) => new(bookPath, after, lines[after].Length, lines[after].Length, "\n  " + says);

        if (eq >= 0)
        {
            string formula = typed[(eq + 1)..].Trim();
            if (!Lexer.IsName(name) || formula.Length == 0) return GridChange.Refuse("A calculated column is typed as NAME = FORMULA (amount = qty * price).");
            return new GridChange(true, "", [Col($"col {name} = {formula}")]);
        }
        if (t.Source != null) return GridChange.Refuse($"'{t.Name}' is made from '{t.Source.Name}': a column of the data is added there. Here, type NAME = FORMULA for a calculated one.");
        if (t.Decl.SourceFile == null)
        {
            if (!Lexer.IsName(name)) return GridChange.Refuse($"'{name}' cannot be the name of a column of a table written in the book: letters and digits, no blanks.");
            return new GridChange(true, "", [Col(type is { Length: > 0 } ? $"col {name} : {type}" : $"col {name}")]);
        }
        if (t.Files.Count != 1) return GridChange.Refuse($"'{t.Name}' reads {t.Files.Count} files: add the column in the files.");
        if (t.Decl.ReadsText) return GridChange.Refuse(FixedRows.ReadOnly(t.Decl));
        if (JsonRows.Is(t.Files[0])) return GridChange.Refuse(JsonRows.ReadOnly(t.Name));
        if (t.Decl.ColumnNames != null) return GridChange.Refuse($"The book names the columns of '{t.Name}' (`names`): add the name there.");
        var file = wb.ReadFile(t.Files[0]).Replace("\r\n", "\n").Split('\n');
        char between = Path.GetExtension(t.Files[0]).ToLowerInvariant() is ".tsv" or ".tab" ? '\t' : ',';
        var edits = new List<LineEdit> { new(t.Files[0], 0, file[0].Length, file[0].Length, (file[0].Length == 0 ? "" : between.ToString()) + Quote(name)) };
        // A table that says which columns it shows (`show a, b`) shows the new one too.
        if (t.Decl.Show.Count > 0 && wb.LineOf(t.Decl.ShowAt) > 0 && Lexer.IsName(name))
            edits.Add(new LineEdit(bookPath, wb.LineOf(t.Decl.ShowAt) - 1, lines[wb.LineOf(t.Decl.ShowAt) - 1].TrimEnd().Length, lines[wb.LineOf(t.Decl.ShowAt) - 1].Length, ", " + name));
        if (type is { Length: > 0 }) edits.Add(Col($"col {name} : {type}"));
        return new GridChange(true, "", edits) { Ops = [new TableOp(t.Files[0], TableOp.AddColumn) { Value = name }] };
    }

    // The line under which a line about a column of a table is put: its last `col` line; with none, over its first
    // row when it is written in the book, else its last line.
    static int ColumnsEnd(Workbook wb, string[] lines, TableData t)
    {
        var said = t.Columns.Where(c => c.Decl != null && wb.LineOf(c.Decl.At) > wb.LineOf(t.Decl.At)).Select(c => wb.LineOf(c.Decl!.At) - 1).ToList();
        return said.Count > 0 ? said.Max() : t.Decl.Rows.Count > 0 ? wb.LineOf(t.Decl.Rows[0].At) - 2 : Under(wb, lines, t);
    }

    static readonly Regex ColLine = new(@"^(?<head>\s*(?:hidden\s+)?col\s+[\p{L}_][\p{L}\p{N}_]*\??)\s*(?::\s*(?<type>[^=]*?))?\s*(?<note>//.*)?$");

    /// <summary>
    /// The type of a column of the data, said from the preview: the column's `col` line is written anew (`col 単価 : 円`),
    /// or one is added. An empty type takes the type away. What the type is, the book says when it reads the line.
    /// </summary>
    public static GridChange SetType(Workbook wb, string bookPath, string bookText, TableData t, string columnName, string type) =>
        AsWritten(bookPath, bookText, text => SetTypeIn(wb, bookPath, text, t, columnName, type));

    static GridChange SetTypeIn(Workbook wb, string bookPath, string bookText, TableData t, string columnName, string type)
    {
        if (Elsewhere(wb, t) is { } elsewhere) return GridChange.Refuse(elsewhere);
        t = t.Own;      // (of a table that chooses some rows of its file: the table that reads it, §11.47)
        type = type.Trim();
        if (t.Find(columnName) is not { } column) return GridChange.Refuse("The column is not in the table any more.");
        if (t.Decl.IsPivot || t.Source != null) return GridChange.Refuse($"The type of '{column.Name}' is said where its data is: in '{(t.Source ?? t).Name}'.");
        if (!IsData(column)) return GridChange.Refuse($"'{column.Name}' is calculated: its type comes from its formula (write `: TYPE` after it in the book to say another).");
        if (!Lexer.IsName(column.Name)) return GridChange.Refuse($"'{column.Name}' cannot be given a type: the book names a column by letters and digits, no blanks.");
        if (ReadOnly(wb, t) is { } held) return GridChange.Refuse(held);
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        // A unit the book does not say yet is said with the type, on a line of its own over the table (`unit 円`): the
        // one who gives a column a unit in the preview says that unit. What another language calls a type is not made
        // a unit of that name: it is refused, with the type of Soro it is. DESIGN.md §11.489.
        var units = new List<LineEdit>();
        if (type.Length > 0 && !Workbook.IsTypeWord(type) && wb.FindTable(type) == null && Unit.TryParse(type, out var written))
        {
            if (written.Single is { } alone && wb.Unsaid(written) == alone && Workbook.TypeMeant(alone) is { } meant)
                return GridChange.Refuse($"'{alone}' is not a type: {meant}.");
            int over = wb.LineOf(t.Decl.At) - 1;
            foreach (var name in written.Parts.Select(p => p.Name).Where(n => !Workbook.UnitKnown(n) && !wb.Decl.Units.ContainsKey(n)).Distinct())
                if (over >= 0 && over < lines.Length) units.Add(new LineEdit(bookPath, over, 0, 0, $"unit {name}\n"));
        }
        if (column.Decl is { } decl && wb.LineOf(decl.At) > wb.LineOf(t.Decl.At) && wb.LineOf(decl.At) - 1 < lines.Length && ColLine.Match(lines[wb.LineOf(decl.At) - 1]) is { Success: true } m)
        {
            string says = m.Groups["head"].Value + (type.Length > 0 ? " : " + type : "") + (m.Groups["note"].Success ? "   " + m.Groups["note"].Value : "");
            return new GridChange(true, "", [.. units, new LineEdit(bookPath, wb.LineOf(decl.At) - 1, 0, lines[wb.LineOf(decl.At) - 1].Length, says)]);
        }
        if (type.Length == 0) return GridChange.Refuse("");
        int after = ColumnsEnd(wb, lines, t);
        return new GridChange(true, "", [.. units, new LineEdit(bookPath, after, lines[after].Length, lines[after].Length, $"\n  col {column.Name} : {type}")]);
    }

    /// <summary>A column not shown any more, from the preview: named in the table's `hide` line (taken out of its `show` line, when it has one).</summary>
    public static GridChange Hide(Workbook wb, string bookPath, string bookText, TableData t, string columnName) =>
        AsWritten(bookPath, bookText, text => HideIn(wb, bookPath, text, t, columnName));

    static GridChange HideIn(Workbook wb, string bookPath, string bookText, TableData t, string columnName)
    {
        if (Elsewhere(wb, t) is { } elsewhere) return GridChange.Refuse(elsewhere);
        if (t.Find(columnName) is not { } column) return GridChange.Refuse("The column is not in the table any more.");
        if (!Lexer.IsName(column.Name)) return GridChange.Refuse($"'{column.Name}' cannot be named in the book (letters and digits, no blanks): it cannot be hidden by its name.");
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        if (t.Decl.Show.Count > 0 && wb.LineOf(t.Decl.ShowAt) > 0)
        {
            if (!t.Decl.Show.Contains(column.Name)) return GridChange.Refuse($"'{t.Name}' says what it shows by a pattern (`show`): change that line in the book.");
            string line = lines[wb.LineOf(t.Decl.ShowAt) - 1];
            int at = line.IndexOf("show", StringComparison.Ordinal) + 4;
            var left = t.Decl.Show.Where(n => n != column.Name).ToList();
            if (left.Count == 0) return GridChange.Refuse($"'{column.Name}' is the only column '{t.Name}' shows.");
            return new GridChange(true, "", [new LineEdit(bookPath, wb.LineOf(t.Decl.ShowAt) - 1, at, line.Length, " " + string.Join(", ", left))]);
        }
        // (A column the book makes: `hidden` before its `col`. DESIGN.md §11.335.)
        if (OwnLine(wb, lines, t, column) is { } own)
        {
            int at = lines[own].IndexOf("col", StringComparison.Ordinal);
            return new GridChange(true, "", [new LineEdit(bookPath, own, at, at, "hidden ")]);
        }
        if (wb.LineOf(t.Decl.HideAt) > 0)
        {
            string line = lines[wb.LineOf(t.Decl.HideAt) - 1];
            return new GridChange(true, "", [new LineEdit(bookPath, wb.LineOf(t.Decl.HideAt) - 1, line.TrimEnd().Length, line.Length, ", " + column.Name)]);
        }
        int after = ColumnsEnd(wb, lines, t);
        return new GridChange(true, "", [new LineEdit(bookPath, after, lines[after].Length, lines[after].Length, $"\n  hide {column.Name}")]);
    }

    /// <summary>
    /// Rows of a table deleted from the preview (as the reader looks at it: filtered or sorted too): their lines are
    /// taken out of the CSV file, or out of the book for rows written there.
    /// </summary>
    public static GridChange DeleteRows(Workbook wb, string bookPath, string bookText, TableData t, int firstRow, int lastRow) =>
        AsWritten(bookPath, bookText, text => DeleteRowsIn(wb, bookPath, text, t, firstRow, lastRow));

    static GridChange DeleteRowsIn(Workbook wb, string bookPath, string bookText, TableData t, int firstRow, int lastRow)
    {
        if (t.Decl.IsPivot) return GridChange.Refuse($"'{t.Name}' is a pivot: it is calculated. Delete rows of the table it is made from ('{t.Source?.Name}').");
        firstRow = Math.Max(firstRow, 0);
        lastRow = Math.Min(lastRow, t.RowCount - 1);
        if (lastRow < firstRow) return GridChange.Refuse("");
        var data = t;
        while (data.Source != null) { if (data.Decl.Joins.Count > 0) return GridChange.Refuse($"'{t.Name}' is joined from other tables: delete the row in the table it belongs to."); data = data.Source; }
        if (data.Decl.Joins.Count > 0) return GridChange.Refuse($"'{t.Name}' is joined from other tables: delete the row in the table it belongs to.");
        for (var held = t; held != null; held = held.Source) if (ReadOnly(wb, held) is { } why) return GridChange.Refuse(why);
        if (data.Decl.ReadsText) return GridChange.Refuse(FixedRows.ReadOnly(data.Decl));
        if (data.Files.Any(JsonRows.Is)) return GridChange.Refuse(JsonRows.ReadOnly(data.Name));
        var first = t.Columns.FirstOrDefault(IsData);
        var gone = new SortedSet<(string File, int Line)>();
        var texts = new Dictionary<string, string[]>();
        for (int r = firstRow; r <= lastRow; r++)
        {
            if (wb.RowPlace(t, r) is { } place)
            {
                if (!texts.TryGetValue(place.File, out var all)) texts[place.File] = all = wb.ReadFile(place.File).Replace("\r\n", "\n").Split('\n');
                if (place.Line >= all.Length || all[place.Line].Count(ch => ch == '"') % 2 != 0)
                    return GridChange.Refuse($"Line {place.Line + 1} of {Path.GetFileName(place.File)} holds a cell that runs over several lines: delete that row in the file itself.");
                gone.Add(place);
            }
            else if (first != null && wb.Home(t, r, first) is var (home, homeRow, _) && home.Decl.SourceFile == null && homeRow < home.Decl.Rows.Count)
                gone.Add((bookPath, wb.LineOf(home.Decl.Rows[homeRow].At) - 1));
            else return GridChange.Refuse("There is no line behind a row that is selected: nothing was deleted.");
        }
        // Lines side by side are taken out as one.
        var cuts = new List<LineCut>();
        foreach (var (file, line) in gone)
            if (cuts.Count > 0 && cuts[^1].File == file && cuts[^1].Last == line - 1) cuts[^1] = cuts[^1] with { Last = line };
            else cuts.Add(new LineCut(file, line, line));
        return new GridChange(true, "", []) { Cuts = cuts, Ops = [.. cuts.Where(c => c.File != bookPath).Select(c => Read(wb, new TableOp(c.File, TableOp.DeleteRows), c.First, c.Last))] };
    }

    // A change of rows of a file, said as the book read the file: the rows of the lines (from 0) in the tree it read,
    // and that tree, by which the file's grid is told which version of it that was (DESIGN.md §11.45).
    static TableOp Read(Workbook wb, TableOp op, int line, int last)
    {
        if (wb.TreeRead(op.File) is not { } tree) return op with { Row = line - 1, Last = last - 1 };
        return op with { Row = tree.RecordAtLine(line).Record - 1, Last = tree.RecordAtLine(last).Record - 1, Of = tree };
    }

    static string NamedByFile(TableData t, Column column, string name) =>
        $"'{column.Name}' is the name the file of '{t.Name}' gives, and Soro does not write that file. Nothing was renamed: the book can name it anew, col {name} from \"{column.Name}\"";

    // Where the book names a column of a table: each word of it that is this column (Names.At), in the quotes of its texts
    // too, `{{ sum(明細.金額) }}`. Each a line (from 0) and where the name stands on it. DESIGN.md §11.402.
    internal static List<(int Line, int Start, int End, bool Both)> Mentions(Workbook wb, string bookText, TableData t, Column column)
    {
        var found = new List<(int Line, int Start, int End, bool Both)>();
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        if (Names.Of(wb, lines, t.Decl, column.Name) is not { } target) return found;
        // (A subset is a column of its table and a table: `where 失敗`, `count(失敗)`.)
        bool subset = column.Decl?.Subset == true;
        var inText = Syntax.BookParser.InText(lines);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i], trimmed = line.TrimStart();
            if (!line.Contains(column.Name, StringComparison.Ordinal)) continue;
            bool text = inText[i];
            if (!text && (trimmed.StartsWith("note ", StringComparison.Ordinal) || trimmed.StartsWith("- ", StringComparison.Ordinal))) continue;
            // (`filename "{種類}_{pid:int}.log"`, `find 内容 "hr={hr:hex}"`: a name in braces, in quotes.)
            if (!text && System.Text.RegularExpressions.Regex.IsMatch(trimmed, @"^(?:filename|find)\s"))
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(line, $@"(?<=\{{){System.Text.RegularExpressions.Regex.Escape(column.Name)}(?=[:}}])"))
                    if (Names.At(wb, lines, i, m.Index) is { } made && made.Place == target.Place && ReferenceEquals(made.Of, target.Of)) found.Add((i, m.Index, m.Index + m.Length, false));
            // (The word a line begins with is the grammar's, whatever a column is called.)
            for (int at = text ? 0 : line.Length - trimmed.Length + trimmed.TakeWhile(Lexer.IsNameChar).Count(); at < line.Length;)
            {
                char ch = line[at];
                if (!text && Lexer.IsTextMark(ch)) { at = Lexer.ReadText(line, at).End; continue; }
                if (!text && ch == '/' && at + 1 < line.Length && line[at + 1] == '/') break;
                if (!Lexer.IsNameChar(ch)) { at++; continue; }
                int start = at;
                while (at < line.Length && Lexer.IsNameChar(line[at])) at++;
                if (line[start..at] != column.Name || Names.At(wb, lines, i, start) is not { Guessed: false } named) continue;
                if (named.Place == target.Place && (ReferenceEquals(named.Of, target.Of) || subset && named.Of == null)) found.Add((i, start, at, named.Both != null));
                else if (named.Both is { } both && both.Place == target.Place && ReferenceEquals(both.Of, target.Of)) found.Add((i, start, at, true));
            }
        }
        return found;
    }

    /// <summary>
    /// A column renamed from the preview: in the first line of its CSV file (a column of the data), and in the book
    /// wherever the book names it (<see cref="Mentions"/>), what its texts quote too (`{{ sum(明細.金額) }}`). The words of a
    /// text, notes and what stands in quotes are left.
    /// </summary>
    public static GridChange Rename(Workbook wb, string bookPath, string bookText, TableData t, string columnName, string name) =>
        AsWritten(bookPath, bookText, text => RenameIn(wb, bookPath, text, t, columnName, name));

    static GridChange RenameIn(Workbook wb, string bookPath, string bookText, TableData t, string columnName, string name)
    {
        if (Elsewhere(wb, t) is { } elsewhere) return GridChange.Refuse(elsewhere);
        t = t.Own;      // (of a table that chooses some rows of its file: the table that reads it, §11.47)
        name = name.Trim();
        if (t.Find(columnName) is not { } column) return GridChange.Refuse("The column is not in the table any more.");
        if (name.Length == 0 || name == column.Name) return GridChange.Refuse("");
        // (A table made of several: a column its `col` line says, with a line for each source, is its own; one every
        // source has by that name is theirs, DESIGN.md §11.97.)
        bool said = t.Decl.Parts.Count > 0 && t.Decl.Cols.Any(c => c.Name == column.Name);
        if (t.Decl.Parts.Count > 0 && !said && column.Kind == ColumnKind.Linked)
            return GridChange.Refuse($"'{column.Name}' is the column of that name of each source of '{t.Name}': rename it in each, or say it with a `col` line and a line for each source under it (`of SOURCE = FORMULA`).");
        // (`col 版?` is the column of that name of the sources that have one.)
        if (t.Decl.Cols.Any(c => c.Name == column.Name && c.Maybe))
            return GridChange.Refuse(t.Decl.Parts.Count > 0 ? $"'{column.Name}' is the column of that name of the sources of '{t.Name}' that have one: rename it in those." : $"'{column.Name}' is the file's column of that name when it has one (`col {column.Name}?`): rename it in the file and on that line.");
        // (A pivot's own columns are its `col` lines and what its `rows` calculate, a pair's what its `start` and `end` name;
        // the others are of the table it is made from.)
        var d = t.Decl;
        bool makes = d.PivotRowsMade.Any(c => (c.As ?? c.Name) == column.Name) || d.PairStart?.Name == column.Name || d.PairEnd?.Name == column.Name || d.PairGap is { } gap && (gap.Start == column.Name || gap.End == column.Name) || d.PairRun is { } run && (run.Start == column.Name || run.End == column.Name);
        if (!makes && (d.IsPivot && !d.Cols.Any(c => c.Name == column.Name) || column.Kind == ColumnKind.Linked && !said))
            return GridChange.Refuse($"'{column.Name}' is a column of '{(t.Source ?? t).Name}': rename it there.");
        if (!Lexer.IsName(name)) return GridChange.Refuse($"'{name}' cannot be the name of a column the book names: letters and digits, no blanks.");
        if (t.Find(name) != null) return GridChange.Refuse($"'{t.Name}' has a column '{name}' already.");
        if (ReadOnly(wb, t) is { } held) return GridChange.Refuse(held);

        var edits = new List<LineEdit>();
        TableOp? renamed = null;
        // A column of a text read by a pattern: its name is the pattern's, in the book (the file has no line of names).
        if (IsData(column) && t.Decl.Pattern != null && PatternRows.Names(t.Decl.Pattern, t.Decl.Rest).Contains(column.Name))
        {
            var lines = bookText.Replace("\r\n", "\n").Split('\n');
            int head = wb.LineOf(t.Decl.At) - 1, written = -1;
            for (int l = head; l < lines.Length && (l == head || lines[l].Length == 0 || char.IsWhiteSpace(lines[l][0])); l++)
                if (lines[l].TrimStart().StartsWith("pattern ", StringComparison.Ordinal) || lines[l].TrimStart().StartsWith("format ", StringComparison.Ordinal)) { written = l; break; }
            if (written < 0 || PatternRows.NameSpans(lines[written], column.Name) is not { Count: > 0 } spans)
                return GridChange.Refuse($"'{column.Name}' is named in the pattern of '{t.Name}' in a way this cannot find: rename it in the pattern.");
            edits.AddRange(spans.Select(s => new LineEdit(bookPath, written, s.From, s.To, name)));
        }
        // (`col 長さ from "長さ(cm)"`: the file's own name for it stays.)
        else if (IsData(column) && t.Decl.SourceFile != null && column.Decl?.Written == null)
        {
            if (t.Files.Count != 1) return GridChange.Refuse($"'{t.Name}' reads {t.Files.Count} files: rename the column in the files.");
            if (t.Decl.ReadsText) return GridChange.Refuse(FixedRows.ReadOnly(t.Decl));
            if (JsonRows.Is(t.Files[0])) return GridChange.Refuse(JsonRows.ReadOnly(t.Name));
            // (What is read out of a database, a workbook, an archive is no file to write in.)
            if (Packed.Shown(t.Files[0]) != t.Files[0]) return GridChange.Refuse(NamedByFile(t, column, name));
            if (t.Decl.ColumnNames == null)
            {
                string head = wb.ReadFile(t.Files[0]).Replace("\r\n", "\n").Split('\n')[0];
                char between = Path.GetExtension(t.Files[0]).ToLowerInvariant() is ".tsv" or ".tab" ? '\t' : ',';
                int field = t.Columns.Where(c => c.Raw != null).ToList().IndexOf(column);
                if (between != ',' || field < 0 || Csv.RunsOver(head)) return GridChange.Refuse($"The first line of {Path.GetFileName(t.Files[0])} is not one this can rename a column in: rename it in the file.");
                var (start, end) = Csv.FieldSpan(head, field);
                edits.Add(new LineEdit(t.Files[0], 0, start, end, Quote(name)));
                renamed = new TableOp(t.Files[0], TableOp.RenameColumn) { Field = field, Value = name };
            }
        }

        // (A column of a file this does not write, a database: its name is the file's.)
        if (edits.Count == 0 && t.Decl.SourceFile != null && column.Decl is { Written: null } typed && t.Decl.ColumnNames?.Contains(column.Name) != true
            && System.Text.RegularExpressions.Regex.IsMatch(typed.At.Text, @"^\s*(?:hidden\s+)?col\s+[\p{L}\p{Nd}_]+\s*(?::|$)"))
            return GridChange.Refuse(NamedByFile(t, column, name));
        var named = Mentions(wb, bookText, t, column);
        // (A name two tables are matched by: renamed in one of them, the line would match by a name the other has not.)
        if (named.Where(m => m.Both).Select(m => m.Line + 1).Distinct().ToList() is { Count: > 0 } matches)
            return GridChange.Refuse($"Two tables are matched by the name '{column.Name}', which is a column of both (line {string.Join(", ", matches.Take(5))}{(matches.Count > 5 ? ", …" : "")}): renamed in '{t.Name}' alone they would not match. Nothing was renamed: change the name in both, in the book.");
        // (Beside a column of the same name of a table joined, `名前` and `商品.名前`: which is said with its table's name goes by both.)
        if (wb.Tables.FirstOrDefault(x => x.Decl.Joins.Count > 0 && x.Columns.Any(c => c.Name.EndsWith("." + column.Name, StringComparison.Ordinal)) && Names.Of(wb, bookText.Replace("\r\n", "\n").Split('\n'), x.Decl, column.Name) != null
                && (x.Source == t || x.Decl.SourceTable == t.Name || x.Decl.Joins.Any(j => j.Table == t.Name))) is { } together)
            return GridChange.Refuse($"'{together.Name}' puts together two tables that both have '{column.Name}', and tells them apart by the table's name: renamed in '{t.Name}' alone, the other would be said without it. Nothing was renamed: change it in the book.");
        // (`level "^!!!" Error` makes 重さ, a compare makes `state`: no line says the name, and none could say another.)
        if (edits.Count == 0 && Names.Of(wb, bookText.Replace("\r\n", "\n").Split('\n'), t.Decl, column.Name) is { } made && named.All(m => m.Line != made.Place.Line - 1))
            return GridChange.Refuse($"'{column.Name}' is a name Soro gives (line {made.Place.Line} makes it and does not say it): it cannot be another. A column of your own can hold the same: col {name} = {column.Name}");
        edits.AddRange(named.Select(m => new LineEdit(bookPath, m.Line, m.Start, m.End, name)));
        return new GridChange(true, "", edits) { Ops = renamed == null ? [] : [renamed] };
    }


    /// <summary>The most lines of a file a column is deleted from here: past it, the file is changed as a file (its own grid).</summary>
    public const int DeleteColumnLines = 200_000;

    /// <summary>
    /// A column deleted from the preview. A column of the data: its field is taken out of every line of the CSV file
    /// (for a table written in the book: out of every row's line), with its `col` line. A calculated column: its `col`
    /// line. Refused while the book still names the column somewhere: deleting it would leave those lines wrong.
    /// </summary>
    public static GridChange DeleteColumn(Workbook wb, string bookPath, string bookText, TableData t, string columnName) =>
        AsWritten(bookPath, bookText, text => DeleteColumnIn(wb, bookPath, text, t, columnName));

    static GridChange DeleteColumnIn(Workbook wb, string bookPath, string bookText, TableData t, string columnName)
    {
        if (Elsewhere(wb, t) is { } elsewhere) return GridChange.Refuse(elsewhere);
        t = t.Own;      // (of a table that chooses some rows of its file: the table that reads it, §11.47)
        if (t.Find(columnName) is not { } column) return GridChange.Refuse("The column is not in the table any more.");
        if (t.Decl.IsPivot || column.Kind == ColumnKind.Linked) return GridChange.Refuse($"'{column.Name}' is a column of '{(t.Source ?? t).Name}': delete it there (here it can be hidden).");
        if (t.Keys.Contains(column)) return GridChange.Refuse($"'{column.Name}' is the key of '{t.Name}': its rows are named by it.");
        if (ReadOnly(wb, t) is { } held) return GridChange.Refuse(held);
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        int own = column.Decl is { } decl && wb.LineOf(decl.At) > wb.LineOf(t.Decl.At) ? wb.LineOf(decl.At) - 1 : -1;
        // (Its place among the columns shown or hidden is no use of it: it is taken out of those lines with it.)
        int showAt = wb.LineOf(t.Decl.ShowAt) - 1;
        // (Every `hide` line that says it: one under each column, or one for several.)
        var hides = t.Decl.HideLines.Where(h => h.Names.Contains(column.Name)).Select(h => (At: wb.LineOf(h.At) - 1, h.Names)).Where(h => h.At >= 0).ToList();
        var used = Mentions(wb, bookText, t, column).Where(m => m.Line != own && m.Line != showAt && hides.All(h => h.At != m.Line)).Select(m => m.Line + 1).Distinct().ToList();
        if (used.Count > 0)
            return GridChange.Refuse($"'{column.Name}' is used in the book (line {string.Join(", ", used.Take(5))}{(used.Count > 5 ? ", …" : "")}): take it out of there first. Nothing was deleted.");

        var cuts = new List<LineCut>();
        var edits = new List<LineEdit>();
        if (own >= 0) cuts.Add(new LineCut(bookPath, own, own));
        foreach (var (at, word, names) in hides.Select(h => (h.At, "hide", h.Names)).Prepend((showAt, "show", t.Decl.Show)))
        {
            if (at < 0 || !names.Contains(column.Name)) continue;
            var left = names.Where(n => n != column.Name).ToList();
            if (left.Count == 0) cuts.Add(new LineCut(bookPath, at, at));
            else edits.Add(new LineEdit(bookPath, at, lines[at].IndexOf(word, StringComparison.Ordinal) + 4, lines[at].Length, " " + string.Join(", ", left)));
        }
        if (!IsData(column)) return new GridChange(true, "", edits) { Cuts = cuts };

        // The field, with the comma before it (after it, for the first), on every line that has it.
        int field = t.Columns.Where(c => c.Raw != null).ToList().IndexOf(column);
        string? Without(string file, int line, string text, int from, char between, bool row)
        {
            string rest = text[from..];
            if (Csv.RunsOver(rest, between, row)) return $"Line {line + 1} of {Path.GetFileName(file)} holds a cell that runs over several lines: delete the column in the file itself.";
            int count = Csv.FieldCount(rest, between, row);
            if (field >= count || rest.Trim().Length == 0) return null;
            var (start, end) = Csv.FieldSpan(rest, field, between, row);
            while (field == 0 && start < end && rest[start] == ' ') start++;      // (the blank after the `-` of a row in the book stays)
            if (field > 0) start = rest.LastIndexOf(between, start - 1 < 0 ? 0 : start - 1) is >= 0 and var comma ? comma : start;
            else if (count > 1) { end = rest.IndexOf(between, end) is >= 0 and var comma ? comma + 1 : end; while (end < rest.Length && rest[end] == ' ') end++; }
            edits.Add(new LineEdit(file, line, from + start, from + end, ""));
            return null;
        }
        if (t.Decl.SourceFile == null)
        {
            foreach (var row in t.Decl.Rows)
            {
                int at = wb.LineOf(row.At);
                int dash = lines[at - 1].IndexOf('-');
                if (Without(bookPath, at - 1, lines[at - 1], dash + 1, ',', row: true) is { } why) return GridChange.Refuse(why);
            }
            return new GridChange(true, "", edits) { Cuts = cuts };
        }
        if (t.Files.Count != 1) return GridChange.Refuse($"'{t.Name}' reads {t.Files.Count} files: delete the column in the files.");
        if (t.Decl.ReadsText) return GridChange.Refuse(FixedRows.ReadOnly(t.Decl));
        if (JsonRows.Is(t.Files[0])) return GridChange.Refuse(JsonRows.ReadOnly(t.Name));
        if (Packed.Shown(t.Files[0]) != t.Files[0]) return GridChange.Refuse($"'{column.Name}' is a column of a file Soro reads and does not write: hide it here (`hide {column.Name}`). Nothing was deleted.");
        if (t.Decl.ColumnNames != null) return GridChange.Refuse($"The book names the columns of '{t.Name}' (`names`): take the name out there, and the column out of the file.");
        char sign = Path.GetExtension(t.Files[0]).ToLowerInvariant() is ".tsv" or ".tab" ? '\t' : ',';
        if (sign != ',') return GridChange.Refuse($"{Path.GetFileName(t.Files[0])} is not a file of commas: delete the column in the file itself.");
        var all = wb.ReadFile(t.Files[0]).Replace("\r\n", "\n").Split('\n');
        if (all.Length > DeleteColumnLines) return GridChange.Refuse($"{Path.GetFileName(t.Files[0])} has {all.Length:N0} lines: delete the column in the file's own grid (the button over the preview opens it).");
        for (int i = 0; i < all.Length; i++)
            if (Without(t.Files[0], i, all[i], 0, ',', row: false) is { } why) return GridChange.Refuse(why);
        return new GridChange(true, "", edits) { Cuts = cuts, Ops = [new TableOp(t.Files[0], TableOp.DeleteColumn) { Field = field }] };
    }

    /// <summary>
    /// A column moved one place to the left or the right among those the table shows, from the preview: the table's
    /// `show` line says the columns in their new order (the file is as it was: the order is the book's).
    /// </summary>
    public static GridChange Move(Workbook wb, string bookPath, string bookText, TableData t, string columnName, int by) =>
        AsWritten(bookPath, bookText, text => MoveIn(wb, bookPath, text, t, columnName, by));

    static GridChange MoveIn(Workbook wb, string bookPath, string bookText, TableData t, string columnName, int by)
    {
        if (Elsewhere(wb, t) is { } elsewhere) return GridChange.Refuse(elsewhere);
        if (t.Decl.IsPivot) return GridChange.Refuse($"'{t.Name}' is a pivot: its columns are in the order of what it is made of.");
        var shown = t.Shown.Select(c => c.Name).ToList();
        int at = shown.IndexOf(columnName), to = at + Math.Sign(by);
        if (at < 0) return GridChange.Refuse("The column is not in the table any more.");
        if (to < 0 || to >= shown.Count) return GridChange.Refuse("");
        if (shown.FirstOrDefault(n => !Lexer.IsName(n)) is { } odd) return GridChange.Refuse($"'{odd}' cannot be named in the book (letters and digits, no blanks): the order of the columns cannot be said with it.");
        (shown[at], shown[to]) = (shown[to], shown[at]);
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        string says = "show " + string.Join(", ", shown);
        if (wb.LineOf(t.Decl.ShowAt) > 0)
        {
            string line = lines[wb.LineOf(t.Decl.ShowAt) - 1];
            return new GridChange(true, "", [new LineEdit(bookPath, wb.LineOf(t.Decl.ShowAt) - 1, line.Length - line.TrimStart().Length, line.Length, says)]);
        }
        int after = ColumnsEnd(wb, lines, t);
        return new GridChange(true, "", [new LineEdit(bookPath, after, lines[after].Length, lines[after].Length, "\n  " + says)]);
    }

    /// <summary>The columns of a table that it does not show: each can be shown again from the preview.</summary>
    /// <remarks>Not what a pair or a pivot made from the table has it calculate (`jobs_s`): of no line, and no column to
    /// show (the preview offered it among the hidden columns. DESIGN.md §11.457).</remarks>
    public static List<string> Hidden(TableData t) => [.. t.Columns.Where(c => !t.Shown.Contains(c) && !Unnamed(t, c) && !Sorting(c) && c is not { Decl.For: not null, There: null }).Select(c => c.Name)];

    /// <summary>A column a `sort` works out, `sort: len(名前)`: what the rows are put in order by, no column the book names (DESIGN.md §11.341).</summary>
    public static bool Sorting(Column c) => Syntax.BookParser.Worked(c.Name);

    /// <summary>A key of a pivot's rows that the book gave no name (`rows 版, runs(時刻 gap usual)`): it parts the rows and is no column to see, to show or to name.</summary>
    public static bool Unnamed(TableData t, Column c) => t.Decl.IsPivot && NoName(c.Name) && t.Decl.PivotRows.Contains(c.Name);

    /// <summary>The name the book gives a key of a pivot's rows written without one: `_2`, the second of its keys.</summary>
    public static bool NoName(string name) => name.Length > 1 && name[0] == '_' && name.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;

    // The line of the book that makes a column of this table (`col` or `hidden col` under it), by its index; null of a
    // column the book does not make there (of a file, of a pair, a pivot, the table it is made from).
    static int? OwnLine(Workbook wb, string[] lines, TableData t, Column column) =>
        column.Decl is { } decl && t.Decl.Cols.Contains(decl) && wb.LineOf(decl.At) > wb.LineOf(t.Decl.At) && wb.LineOf(decl.At) - 1 < lines.Length
            && Regex.IsMatch(lines[wb.LineOf(decl.At) - 1], @"^\s*(?:hidden\s+)?col\s")
            ? wb.LineOf(decl.At) - 1 : null;

    /// <summary>A hidden column shown again, from the preview: taken out of the table's `hide` line (added to its `show` line, when it has one).</summary>
    public static GridChange Unhide(Workbook wb, string bookPath, string bookText, TableData t, string columnName) =>
        AsWritten(bookPath, bookText, text => UnhideIn(wb, bookPath, text, t, columnName));

    static GridChange UnhideIn(Workbook wb, string bookPath, string bookText, TableData t, string columnName)
    {
        if (Elsewhere(wb, t) is { } elsewhere) return GridChange.Refuse(elsewhere);
        if (t.Find(columnName) is not { } column || t.Shown.Contains(column)) return GridChange.Refuse("");
        // (What a `sort` works out, `sort: count()`: no line of its own to show it by. DESIGN.md §11.341.)
        if (columnName.StartsWith(Syntax.BookParser.SortedBy, StringComparison.Ordinal))
            return GridChange.Refuse($"'{columnName}' is what '{t.Name}' is sorted by, worked out for the `sort` line and not shown: to show it, write it as a column, `col NAME = {columnName[Syntax.BookParser.SortedBy.Length..]}`, and sort by that name.");
        // (What a `by` of an aggregate works out, `by: find(…)`, likewise. DESIGN.md §11.356.)
        if (columnName.StartsWith(Syntax.BookParser.KeyedBy, StringComparison.Ordinal))
            return GridChange.Refuse($"'{columnName}' is what an aggregate of '{t.Name}' matches rows by, worked out for its `same` and not shown: to show it, write it as a column, `col NAME = {Syntax.BookParser.Said(columnName)}`, and match by that name.");
        // (Whether a row is one of a subset's: a name of rows, which is no column to show. DESIGN.md §11.349.)
        // (Of a table made from the subset's, its copy of it too, which has no declaration of its own. Soro-Lab r92.)
        if (Workbook.OfSubset(column))
        {
            var declared = column;
            while (declared.Decl == null && declared.LinkedTo is { } to) declared = to;
            return GridChange.Refuse($"'{columnName}' is a subset, the rows its condition keeps, and not a column to show: to see true and false on each row, a column of the same condition, `col NAME = {declared.Decl?.Formula?.Text.Trim()}`; its rows, `{columnName} show …` in a question.");
        }
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        var shownAgain = new List<LineEdit>();
        // (A column of `hidden col`: the word taken off its line, and named in the `show` too where there is one.)
        if (column.Decl is { Hidden: true } && OwnLine(wb, lines, t, column) is { } own && Regex.Match(lines[own], @"hidden\s+") is { Success: true } word)
            shownAgain.Add(new LineEdit(bookPath, own, word.Index, word.Index + word.Length, ""));
        if (t.Decl.Show.Count > 0 && wb.LineOf(t.Decl.ShowAt) > 0)
        {
            string line = lines[wb.LineOf(t.Decl.ShowAt) - 1];
            shownAgain.Add(new LineEdit(bookPath, wb.LineOf(t.Decl.ShowAt) - 1, line.TrimEnd().Length, line.Length, ", " + column.Name));
        }
        if (shownAgain.Count > 0) return new GridChange(true, "", shownAgain);
        // (Out of every `hide` line that says it: one under each column, or one for several.)
        var hides = t.Decl.HideLines.Where(h => h.Names.Contains(column.Name) && wb.LineOf(h.At) > 0).ToList();
        if (hides.Count > 0)
        {
            var cuts = new List<LineCut>();
            var edits = new List<LineEdit>();
            foreach (var (said, names) in hides)
            {
                int n = wb.LineOf(said) - 1;
                var left = names.Where(name => name != column.Name).ToList();
                if (left.Count == 0) { cuts.Add(new LineCut(bookPath, n, n)); continue; }
                string line = lines[n];
                edits.Add(new LineEdit(bookPath, n, line.IndexOf("hide", StringComparison.Ordinal) + 4, line.Length, " " + string.Join(", ", left)));
            }
            return new GridChange(true, "", edits) { Cuts = cuts };
        }
        // (No line of the table hides it: the table does not show it of itself. One made from another, or with rows joined
        // to it, shows what those show; a pair what it is by, its two times and its own columns. A `show` of its own says
        // what it shows now, and this one after them. It was refused as hidden "by a pattern", of a table with neither a
        // `hide` nor a `show`. DESIGN.md §11.461.)
        if (t.Decl.Show.Count == 0 && t.Decl.HideLines.Count == 0 && wb.LineOf(t.Decl.At) > 0)
        {
            var shown = t.Shown.Select(c => c.Name).Append(column.Name).ToList();
            if (shown.FirstOrDefault(n => !Lexer.IsName(n)) is { } odd)
                return GridChange.Refuse($"'{t.Name}' shows '{odd}', which cannot be named in the book (letters and digits, no blanks): write what it shows in a `show` line under it, `show *` for every column.");
            int after = ColumnsEnd(wb, lines, t);
            return new GridChange(true, "", [new LineEdit(bookPath, after, lines[after].Length, lines[after].Length, "\n  show " + string.Join(", ", shown))]);
        }
        return GridChange.Refuse($"'{t.Name}' hides '{column.Name}' by a pattern: change its `hide` or `show` line in the book.");
    }

    /// <summary>
    /// A row bookmarked from the preview, or its bookmark taken away. A row of a file is named at the margin of the
    /// book (`mark at "db.csv:3"`): it is that row in every table that reads the file. A row of no file is named by
    /// its key, under its table. A row that a condition marks is named too, apart from it (DESIGN.md §11.71): taken away,
    /// the name goes, and the condition still marks it.
    /// </summary>
    public static GridChange Mark(Workbook wb, string bookPath, string bookText, TableData named, TableData looked, int row) =>
        AsWritten(bookPath, bookText, text => MarkIn(wb, bookPath, text, named, looked, row));

    static GridChange MarkIn(Workbook wb, string bookPath, string bookText, TableData named, TableData looked, int row)
    {
        if (named.Decl.IsPivot) return GridChange.Refuse($"'{named.Name}' is a pivot: its rows stand for many. Mark rows of the table it is made from.");
        if (row < 0 || row >= looked.RowCount || wb.MarkName(looked, row) is not { } name)
            return GridChange.Refuse("This row cannot be named in the book (it is of no file and has no key): mark it by a condition (`mark where CONDITION` under the table).");
        // A row a named mark marks (`mark 失敗 = 全体["Robot.log:120"]`): its bookmark taken away, the line goes, the name
        // with it; and a `mark at` that names it too is taken out. Where the book reads the name (a formula, a text's
        // `{{ 失敗.at }}`), the name stays and the star goes: the line is a `value`, which names a row and stars none.
        // DESIGN.md §11.396.
        if (!name.StartsWith('"') && wb.NamedMarksAt(name) is { Count: > 0 } byName)
        {
            if (byName.Select(m => Elsewhere(wb, m.At, $"The mark '{m.Row}'")).FirstOrDefault(e => e != null) is { } theirs) return GridChange.Refuse(theirs);
            var read = new List<Syntax.MarkDecl>();
            foreach (var m in byName)
            {
                // (Where the book says the name: as a renaming would find it.)
                var said = RenamedMark(wb, bookPath, bookText, m, m.Row + "_");
                int own = wb.LineOf(m.At) - 1;
                if (!said.Ok) return GridChange.Refuse($"'{m.Row}' is the name of this row, and of a column too: take the bookmark away in the book (line {own + 1}).");
                if (said.Edits.Any(e => e.Line != own)) read.Add(m);
            }
            var lines = bookText.Replace("\r\n", "\n").Split('\n');
            var (edits, cuts) = TakeOut(wb, bookPath, lines, [named], name) ?? (new List<LineEdit>(), new List<LineCut>());
            foreach (var m in byName)
            {
                int own = wb.LineOf(m.At) - 1;
                if (!read.Contains(m)) { cuts.Add(new LineCut(bookPath, own, own)); continue; }
                int word = lines[own].IndexOf("mark", StringComparison.Ordinal);
                edits.Add(new LineEdit(bookPath, own, word, word + "mark".Length, "value"));
            }
            static string Names(IEnumerable<Syntax.MarkDecl> of) => string.Join(", ", of.Select(m => $"'{m.Row}'"));
            var gone = byName.Except(read).ToList();
            return new GridChange(true, "The bookmark is taken away"
                + (gone.Count > 0 ? $", and its name with it ({Names(gone)})" : "")
                + (read.Count > 0 ? $"; {Names(read)}, which the book reads, still names the row (`value`)" : "") + ".", edits) { Cuts = cuts };
        }
        return Named(wb, bookPath, bookText, name.StartsWith('"') ? named : null, [named], name);
    }

    /// <summary>
    /// A row bookmarked from the preview with a name (DESIGN.md §11.115): `mark NAME = TABLE["FILE:LINE"]` at the
    /// margin of the book, a value that a text quotes (`{{ NAME.COLUMN }}`) and a ★ on the row. The row is named by its
    /// file and line, as `at` names it; one a `mark at` names already is taken out of that line (one mark, with its name).
    /// </summary>
    public static GridChange MarkNamed(Workbook wb, string bookPath, string bookText, TableData named, TableData looked, int row, string name) =>
        AsWritten(bookPath, bookText, text => MarkNamedIn(wb, bookPath, text, named, looked, row, name));

    static GridChange MarkNamedIn(Workbook wb, string bookPath, string bookText, TableData named, TableData looked, int row, string name)
    {
        name = name.Trim();
        if (name.Length == 0) return GridChange.Refuse("");
        if (named.Decl.IsPivot) return GridChange.Refuse($"'{named.Name}' is a pivot: its rows stand for many. Mark rows of the table it is made from.");
        if (!Lexer.IsName(name)) return GridChange.Refuse($"'{name}' cannot be the name of a mark: letters and digits, no blanks (a text quotes it: {{{{ {name}.COLUMN }}}}).");
        var d = wb.Decl;
        if (wb.FindTable(name) != null || d.Views.Any(v => v.Name == name) || d.Charts.Any(c => c.Name == name) || d.Pages.Any(p => p.Name == name) || d.Values.Any(v => v.Name == name) || d.Marks.Any(m => m.Row == name))
            return GridChange.Refuse($"The book has a '{name}' already.");
        if (row < 0 || row >= looked.RowCount || wb.PlaceName(looked, row) is not { } place)
            return GridChange.Refuse($"This row is of no file: give it a name in the book, mark {name} = first({named.Name} where …).");
        // Named already: renamed (DESIGN.md §3.48).
        if (wb.NamedMarksAt(place) is [var already, ..])
            return already.Row == name ? GridChange.Refuse("") : Elsewhere(wb, already.At, $"The mark '{already.Row}'") is { } theirs ? GridChange.Refuse(theirs) : RenamedMark(wb, bookPath, bookText, already, name);
        string says = $"mark {name} = {named.Name}[{Lexer.Literal(place.Replace('\\', '/'))}]";
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        // Named by a `mark at` at the margin already: in place of that name, on that line (under the others it names).
        var holding = wb.BookMarks.FirstOrDefault(m => m.Named.Any(a => SameName(a, place)) && Own(wb, m.At));
        if (holding != null)
        {
            int at = wb.LineOf(holding.At) - 1;
            var left = holding.Named.Where(a => !SameName(a, place)).ToList();
            return new GridChange(true, "", [new LineEdit(bookPath, at, 0, lines[at].Length, (left.Count == 0 ? "" : "mark at " + string.Join(", ", left.Select(Spelled)) + "\n") + says)]);
        }
        // Under the last mark at the margin, where the marks made from the preview are together; else at the end of the
        // book, under an empty line.
        if (wb.BookMarks.Count > 0 && wb.BookMarks.Max(m => wb.LineOf(m.At)) is var line && line > 0 && line <= lines.Length)
            // (Of this book's: a mark of a book used has no line here, 0.)
            return new GridChange(true, "", [new LineEdit(bookPath, line - 1, lines[line - 1].Length, lines[line - 1].Length, "\n" + says)]);
        int last = lines.Length;
        while (last > 0 && lines[last - 1].Trim().Length == 0) last--;
        if (last == 0) return new GridChange(true, "", [new LineEdit(bookPath, 0, 0, lines[0].Length, says)]);
        return new GridChange(true, "", [new LineEdit(bookPath, last - 1, lines[last - 1].Length, lines[last - 1].Length, "\n\n" + says)]);
    }

    /// <summary>
    /// A named mark renamed from the preview (DESIGN.md §3.48): its `mark` line, and every place the book says the name, in
    /// a formula (not in a comment, nor in a text in quotes) and in the `{{ … }}` of a text, so that what quoted it quotes it
    /// still. Refused when a column of a table has the old name too: which of the two a place means is not guessed.
    /// </summary>
    static GridChange RenamedMark(Workbook wb, string bookPath, string bookText, MarkDecl mark, string name)
    {
        string old = mark.Row!;
        if (wb.Tables.FirstOrDefault(t => t.Find(old) != null) is { } with)
            return GridChange.Refuse($"'{with.Name}' has a column '{old}' too: rename the bookmark in the book ({wb.WrittenAt(mark.At)}).");
        int markAt = wb.LineOf(mark.At) - 1;
        var edits = NameSaid(bookPath, bookText, old, name);
        if (!edits.Any(e => e.Line == markAt))
            return GridChange.Refuse($"The bookmark '{old}' could not be found on its line ({markAt + 1}): rename it in the book.");
        int elsewhere = edits.Count - edits.Count(e => e.Line == markAt);
        return new GridChange(true, elsewhere == 0 ? $"Renamed '{old}' to '{name}'." : $"Renamed '{old}' to '{name}', and where the book says it ({elsewhere}).", edits);
    }

    /// <summary>
    /// A name of the book renamed (soro_proposeBook's `rename`): a value, a mark, a named check, a table (a pivot, a pair,
    /// a view), a chart or a fit; on the line that says it, and every place the book says the name, as a mark is renamed
    /// from the preview (<see cref="RenamedMark"/>). Refused where which of two a place means would be guessed: a column of
    /// a table has the name too; or the name is a table's that a table of several sources reads, whose `source()` says it
    /// in quotes. And where the new name is not free. (Renaming by copying `old` with `all` changed `窓` in `復帰の窓`
    /// as well, or had to be checked by hand for it. Soro-Lab r69, r70, DESIGN.md §11.314.)
    /// </summary>
    public static GridChange RenameName(Workbook wb, string bookPath, string bookText, string old, string name) =>
        AsWritten(bookPath, bookText, text => RenameNameIn(wb, bookPath, text, old, name));

    static GridChange RenameNameIn(Workbook wb, string bookPath, string bookText, string old, string name)
    {
        old = old.Trim(); name = name.Trim();
        if (old == name) return GridChange.Refuse($"'{old}' is the name already.");
        if (!Lexer.IsName(name)) return GridChange.Refuse($"'{name}' is not a name: letters (of any language), digits and _, not starting with a digit.");
        var d = wb.Decl;
        var at = SaidAt(wb, old);
        if (at == null)
            return GridChange.Refuse(wb.Tables.Any(t => t.Find(old) != null)
                ? $"'{old}' is a column: `rename` is of the names of the book (a value, a mark, a check, a table, a chart). Rename a column with `old` and `new`."
                : $"The book says no value, mark, check, table, chart or fit '{old}'.");
        if (Elsewhere(wb, at, $"'{old}'") is { } theirs) return GridChange.Refuse(theirs);
        if (wb.Tables.FirstOrDefault(t => t.Find(old) != null && t.Name != old) is { } with)
            return GridChange.Refuse($"'{with.Name}' has a column '{old}' too, and which of the two a place means is not guessed: rename one of them with `old` and `new`.");
        if (d.Tables.FirstOrDefault(t => t.Parts.Any(p => p.Source == old)) is { } several)
            return GridChange.Refuse($"'{several.Name}' reads '{old}' among its sources, and `source()` says it in quotes (`file = \"{old}\"`), which is not renamed: rename it with `old` and `new`, and those too.");
        bool taken = d.Values.Any(v => v.Name == name) || d.Marks.Concat(d.Tables.SelectMany(t => t.Marks)).Any(m => m.Row == name)
            || d.Checks.Concat(d.Tables.SelectMany(t => t.Checks)).Any(c => c.Name == name) || d.Tables.Any(t => t.Name == name)
            || d.Views.Any(v => v.Name == name) || d.Charts.Any(c => c.Name == name) || d.Fits.Any(f => f.Name == name)
            || wb.Tables.Any(t => t.Find(name) != null);
        if (taken) return GridChange.Refuse($"'{name}' is a name of the book already: choose another.");
        int line = wb.LineOf(at) - 1;
        var edits = NameSaid(bookPath, bookText, old, name);
        if (!edits.Any(e => e.Line == line)) return GridChange.Refuse($"'{old}' could not be found on its line ({line + 1}): rename it with `old` and `new`.");
        int elsewhere = edits.Count(e => e.Line != line);
        return new GridChange(true, elsewhere == 0 ? $"Renamed '{old}' to '{name}'." : $"Renamed '{old}' to '{name}', and where the book says it ({elsewhere}).", edits);
    }

    /// <summary>
    /// The line that says a name of the book, of those <see cref="RenameName"/> renames: a value, a mark, a named check,
    /// a table (a pivot, a pair, a view), a chart or a fit. Null: the book says no such name. (Of a book it uses too:
    /// that line is not of this book, <see cref="Workbook.LineOf"/> 0.)
    /// </summary>
    public static Syntax.Statement? SaidAt(Workbook wb, string name)
    {
        var d = wb.Decl;
        return d.Values.FirstOrDefault(v => v.Name == name)?.At
            ?? d.Marks.Concat(d.Tables.SelectMany(t => t.Marks)).FirstOrDefault(m => m.Row == name)?.At
            ?? d.Checks.Concat(d.Tables.SelectMany(t => t.Checks)).FirstOrDefault(c => c.Name == name)?.At
            ?? d.Tables.FirstOrDefault(t => t.Name == name)?.At
            ?? d.Views.FirstOrDefault(v => v.Name == name)?.At
            ?? d.Charts.FirstOrDefault(c => c.Name == name)?.At
            ?? d.Fits.FirstOrDefault(f => f.Name == name)?.At;
    }

    // Every place a book's text says a name of the book: in a formula (not in a comment, nor in a text in quotes, nor after
    // a dot, where a name is a column's), and in the `{{ … }}` of a text. Each becomes the new name.
    internal static List<LineEdit> NameSaid(string bookPath, string bookText, string old, string name)
    {
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        var edits = new List<LineEdit>();
        var inText = Syntax.BookParser.InText(lines);
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            // (A line of a text: its `about` line, or `page NAME`, is read as a line of the book.)
            bool fenced = inText[i] && !Syntax.BookParser.IsText(line);
            // (The parts of the line that can say the name: in a text, what is between `{{` and `}}`; else the line up to
            // its comment, outside quotes.)
            var parts = new List<(int From, int To)>();
            if (fenced)
                for (int open = line.IndexOf("{{", StringComparison.Ordinal); open >= 0; open = line.IndexOf("{{", open + 2, StringComparison.Ordinal))
                {
                    int close = line.IndexOf("}}", open + 2, StringComparison.Ordinal);
                    if (close < 0) break;
                    parts.Add((open + 2, close));
                }
            else
            {
                int comment = Syntax.BookParser.IndexOutsideQuotes(line, "//");
                parts.Add((0, comment < 0 ? line.Length : comment));
            }
            foreach (var (from, to) in parts)
            {
                char quoted = '\0';
                for (int k = from; k < to; k++)
                {
                    if (Lexer.Step(ref quoted, line[k])) continue;
                    if (string.CompareOrdinal(line, k, old, 0, old.Length) != 0 || k + old.Length > to) continue;
                    if (k > 0 && (IsWord(line[k - 1]) || line[k - 1] == '.') || k + old.Length < line.Length && IsWord(line[k + old.Length])) continue;
                    // (On the mark's own line, the name after `mark`; a name that the row it marks is written by is no other.)
                    edits.Add(new LineEdit(bookPath, i, k, k + old.Length, name));
                    k += old.Length - 1;
                }
            }
        }
        return edits;
    }
    static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';

    // Whether a name in a `mark at` line names this row (a place as `at` says it, or a key in quotes).
    static bool SameName(string written, string name) => string.Equals(written.Replace('\\', '/'), name.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);
    // (A place is written in quotes, as `from` writes a file: the book reads it without them. A key is kept in the quotes it has.)
    static string Spelled(string one) => one.StartsWith('"') ? one : "\"" + one.Replace("\"", "\"\"") + "\"";

    /// <summary>
    /// A row of a CSV file bookmarked from the file's own grid, or its bookmark taken away: by the file and the line
    /// (from 1), at the margin of a book that reads the file.
    /// </summary>
    public static GridChange MarkFile(Workbook wb, string bookPath, string bookText, string file, int line) =>
        AsWritten(bookPath, bookText, text => MarkFileIn(wb, bookPath, text, file, line));

    static GridChange MarkFileIn(Workbook wb, string bookPath, string bookText, string file, int line)
    {
        if (!wb.DataFiles.Contains(file, Workbook.PathComparer)) return GridChange.Refuse($"The book does not read {Path.GetFileName(file)}.");
        // (A name under a table is taken out too: every table's lines are looked through.)
        // (Rows of JSON: the first row is the first line of the file, though its grid counts a line of names over it.)
        // (Of a sheet of Excel, its row of the sheet.)
        string name = $"{wb.FileName(file)}:{Workbook.PlaceOfGridLine(file, line)}";
        return Named(wb, bookPath, bookText, null, [], name);
    }

    // A row named in a `mark at` line, or its name taken out of the line that has it (the book's, or a table's).
    // `under`: the table a new name is written under (null: at the margin of the book). `among`: the tables whose
    // lines are looked through besides the book's.
    static GridChange Named(Workbook wb, string bookPath, string bookText, TableData? under, IReadOnlyList<TableData> among, string name)
    {
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        if (TakeOut(wb, bookPath, lines, among, name) is var (edits, cuts)) return new GridChange(true, "", edits) { Cuts = cuts };
        // (Marked by a book used: its mark is that book's.)
        if (wb.BookMarks.Concat(among.SelectMany(wb.MarksUnder)).FirstOrDefault(m => m.Named.Any(a => SameName(a, name))) is { } theirs)
            return GridChange.Refuse(Elsewhere(wb, theirs.At, "The mark of this row") ?? "");
        return NameAnew(wb, bookPath, lines, under, name);
    }

    // Marked by its name: the name is taken out of the line that has it (a row of a file: a line at the margin; a row by
    // its key: a line of its table, `among`). A line it was the only name of goes with it. Null: no line names it.
    static (List<LineEdit> Edits, List<LineCut> Cuts)? TakeOut(Workbook wb, string bookPath, string[] lines, IReadOnlyList<TableData> among, string name)
    {
        var naming = wb.BookMarks.Concat(among.SelectMany(wb.MarksUnder)).Where(m => m.Named.Any(a => SameName(a, name)) && Own(wb, m.At)).ToList();
        if (naming.Count > 0)
        {
            var edits = new List<LineEdit>();
            var cuts = new List<LineCut>();
            foreach (var holds in naming)
            {
                var left = holds.Named.Where(a => !SameName(a, name)).ToList();
                string line = lines[wb.LineOf(holds.At) - 1];
                // (A line at the margin goes with the empty line put there with it: the one over it at the end of the book,
                // where nothing under it moves; else the one under it, when it stands alone between empty lines or at the top.)
                int first = wb.LineOf(holds.At) - 1, end = wb.LineOf(holds.At) - 1;
                bool margin = left.Count == 0 && wb.BookMarks.Contains(holds);
                if (margin && lines.Skip(end + 1).All(l => l.Trim().Length == 0) && first > 0 && lines[first - 1].Trim().Length == 0) first--;
                else if (margin && end + 1 < lines.Length && lines[end + 1].Trim().Length == 0 && (end == 0 || lines[end - 1].Trim().Length == 0)) end++;
                if (left.Count == 0) cuts.Add(new LineCut(bookPath, first, end));
                else edits.Add(new LineEdit(bookPath, wb.LineOf(holds.At) - 1, line.IndexOf("at", line.IndexOf("mark", StringComparison.Ordinal) + 4, StringComparison.Ordinal) + 2, line.Length, " " + string.Join(", ", left.Select(Spelled))));
            }
            return (edits, cuts);
        }
        return null;
    }

    static GridChange NameAnew(Workbook wb, string bookPath, string[] lines, TableData? under, string name)
    {
        // Named anew: on the last line that names rows there (the book's margin, or the table), while that line is not long.
        var there = (under == null ? wb.BookMarks : wb.MarksUnder(under)).Where(m => m.Named.Count > 0 && Own(wb, m.At)).ToList();
        if (there.Count > 0 && lines[wb.LineOf(there[^1].At) - 1].TrimEnd().Length + name.Length < 110)
        {
            var end = there[^1];
            return new GridChange(true, "", [new LineEdit(bookPath, wb.LineOf(end.At) - 1, lines[wb.LineOf(end.At) - 1].TrimEnd().Length, lines[wb.LineOf(end.At) - 1].Length, ", " + Spelled(name))]);
        }
        if (under != null)
        {
            int at = there.Count > 0 ? wb.LineOf(there[^1].At) - 1 : Under(wb, lines, under);
            return new GridChange(true, "", [new LineEdit(bookPath, at, lines[at].Length, lines[at].Length, "\n  mark at " + Spelled(name))]);
        }
        // At the margin, at the end of the book, under an empty line: where a reader finds the marks made from the
        // preview together. (The book takes it without being calculated again: Workbook.Take.)
        int last = lines.Length;
        while (last > 0 && lines[last - 1].Trim().Length == 0) last--;
        if (last == 0) return new GridChange(true, "", [new LineEdit(bookPath, 0, 0, lines[0].Length, "mark at " + Spelled(name))]);
        return new GridChange(true, "", [new LineEdit(bookPath, last - 1, lines[last - 1].Length, lines[last - 1].Length, "\n\nmark at " + Spelled(name))]);
    }

    /// <summary>
    /// A table made from the preview of a book, by its name: a line of the book that reads `NAME.csv` beside it. The
    /// file is made empty when it is not there (<c>Create</c>): its columns are then typed into the table.
    /// </summary>
    public static (GridChange Change, string? Create) NewTable(Workbook wb, string bookPath, string bookText, string name)
    {
        name = name.Trim();
        if (name.Length == 0) return (GridChange.Refuse(""), null);
        if (!Lexer.IsName(name)) return (GridChange.Refuse($"'{name}' cannot be the name of a table: letters and digits, no blanks (it is written in formulas)."), null);
        var d = wb.Decl;
        if (wb.FindTable(name) != null || d.Views.Any(v => v.Name == name) || d.Charts.Any(c => c.Name == name) || d.Pages.Any(p => p.Name == name) || d.Values.Any(v => v.Name == name) || d.Marks.Any(m => m.Row == name))
            return (GridChange.Refuse($"The book has a '{name}' already."), null);
        string file = Path.Combine(wb.FilesDir, name + ".csv");
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        int last = lines.Length - 1;
        while (last > 0 && lines[last].Trim().Length == 0) last--;
        string says = (lines[last].Trim().Length == 0 ? "" : "\n\n") + $"table {name} from \"{name}.csv\"";
        // (After the last line of the book as it is written: of a statement over several lines, its last.)
        return (AsWritten(bookPath, bookText, text =>
        {
            int end = text.Replace("\r\n", "\n").Split('\n')[last].Length;
            return new GridChange(true, "", [new LineEdit(bookPath, last, end, end, says)]);
        }), File.Exists(file) ? null : file);
    }

    // ---- from cells to edits ----

    static Column Origin(Column c) => c.Kind == ColumnKind.Linked && c.LinkedTo != null ? Origin(c.LinkedTo) : c;
    // The table a column came from by a `join`, when it did.
    static string? JoinedFrom(Column c) => c.Joined is { } parts ? parts[^1].Table.Name : c.Kind == ColumnKind.Linked && c.LinkedTo != null ? JoinedFrom(c.LinkedTo) : null;
    static bool IsData(Column c) => Origin(c).Raw != null;

    // The type the cells of a column are read as; a column nobody typed has taken one from its cells.
    static ColType TypeOf(Workbook wb, TableData t, Column c)
    {
        var origin = Origin(c);
        if (origin.Type.Kind == TypeKind.Infer && t.RowCount > 0) wb.GetCell(t, 0, c);
        return origin.Type;
    }

    static GridChange Build(Workbook wb, TableData t, Dictionary<(int Row, Column Column), string> sets)
    {
        var data = t;
        bool joins = false;
        while (data.Source != null) { joins |= data.Decl.Joins.Count > 0; data = data.Source; }
        for (var held = t; held != null; held = held.Source) if (ReadOnly(wb, held) is { } why) return GridChange.Refuse(why);
        if (data.Decl.SourceFile == null && !joins)
            return GridChange.Refuse($"The rows of '{data.Name}' are written in the book, not in a CSV file: change them there.");
        var header = data.Columns.Where(c => c.Raw != null).ToList();

        // Cells of rows the table has: their fields, line by line.
        var lines = new Dictionary<(string File, int Line), SortedDictionary<int, string>>();
        var added = new SortedDictionary<int, string[]>();
        foreach (var ((row, column), value) in sets)
        {
            int field = header.IndexOf(Origin(column));
            if (row < t.RowCount)
            {
                // The cell is written where its table keeps it: with a `join`, in the file of the table the column came from.
                if (wb.Home(t, row, column) is not var (home, _, origin))
                    return GridChange.Refuse($"There is no row of '{JoinedFrom(column) ?? data.Name}' behind this cell of '{t.Name}' (the join found none): add the row there. Nothing was changed.");
                if (ReadOnly(wb, home) is { } held) return GridChange.Refuse(held);
                var (file, line, _) = wb.Locate(t, row, column);
                if (file == null) return GridChange.Refuse($"The rows of '{home.Name}' are written in the book, not in a CSV file: change them there.");
                if (home.Decl.ReadsText) return GridChange.Refuse(FixedRows.ReadOnly(home.Decl));
                if (JsonRows.Is(file)) return GridChange.Refuse(JsonRows.ReadOnly(home.Name));
                // (A file read by the names of its columns has them at other places than the table: §11.515.)
                if (home.ByName.Contains(file)) return GridChange.Refuse(ColumnsByName.ReadOnly(home.Name, file));
                if (!lines.TryGetValue((file, line), out var fields)) lines[(file, line)] = fields = [];
                fields[home.Columns.Where(c => c.Raw != null).ToList().IndexOf(origin)] = value;
            }
            else if (joins)
            {
                return GridChange.Refuse($"'{t.Name}' is joined from other tables: a new row is added in the table it belongs to ('{data.Name}' or one joined to it). Nothing was changed.");
            }
            else
            {
                if (!added.TryGetValue(row, out var cells)) added[row] = cells = [.. Enumerable.Repeat("", header.Count)];
                if (data.Decl.ReadsText) return GridChange.Refuse(FixedRows.ReadOnly(data.Decl));
                if (data.Files.Any(JsonRows.Is)) return GridChange.Refuse(JsonRows.ReadOnly(data.Name));
                if (data.Files.Count > 0 && data.ByName.Contains(data.Files[0])) return GridChange.Refuse(ColumnsByName.ReadOnly(data.Name, data.Files[0]));
                cells[field] = value;
            }
        }

        var edits = new List<LineEdit>();
        var texts = new Dictionary<string, string[]>();
        string[] Lines(string file) => texts.TryGetValue(file, out var l) ? l : texts[file] = wb.ReadFile(file).Replace("\r\n", "\n").Split('\n');

        foreach (var ((file, line), fields) in lines)
        {
            var text = Lines(file)[line];
            // (By the sign the book read the file with, a tab or a semicolon too: read as commas, a cell of a file of
            // semicolons was written past the end of its line. DESIGN.md §11.217.)
            char between = wb.Sources.Tree(file, outline: true).Delimiter;
            if (Csv.RunsOver(text, between))
                return GridChange.Refuse($"Line {line + 1} of {Path.GetFileName(file)} holds a cell that runs over several lines: change that row in the file itself.");
            int count = Csv.FieldCount(text, between);

            // A short line gets the commas it lacks, then the fields past its end, in one edit.
            var past = fields.Where(f => f.Key >= count).ToList();
            foreach (var (field, value) in fields.Where(f => f.Key < count))
            {
                var (start, end) = Csv.FieldSpan(text, field, between);
                edits.Add(new LineEdit(file, line, start, end, Quote(value, between)));
            }
            if (past.Count > 0)
            {
                var tail = new StringBuilder();
                for (int f = count; f <= past[^1].Key; f++)
                    tail.Append(f == 0 ? "" : between.ToString()).Append(fields.TryGetValue(f, out var v) ? Quote(v, between) : "");
                edits.Add(new LineEdit(file, line, text.Length, text.Length, tail.ToString()));
            }
        }

        if (added.Count > 0)
        {
            if (data.Files.Count != 1)
                return GridChange.Refuse($"The block runs past the last row of '{t.Name}', and '{data.Name}' reads {data.Files.Count} files: a new row needs to know which. Paste within the rows it has.");
            if (added.Keys.First() != t.RowCount || added.Keys.Last() != t.RowCount + added.Count - 1)
                return GridChange.Refuse("New rows must follow the last row without a gap.");
            var file = data.Files[0];
            var all = Lines(file);
            // After the last line with something on it; the file's last line break stays the last.
            int last = all.Length - 1;
            while (last >= 0 && all[last].Length == 0) last--;
            char sign = wb.Sources.Tree(file, outline: true).Delimiter;
            var text = string.Concat(added.Values.Select(cells => "\n" + string.Join(sign, cells.Select(c => Quote(c, sign)))));
            edits.Add(new LineEdit(file, Math.Max(last, 0), last < 0 ? 0 : all[last].Length, last < 0 ? 0 : all[last].Length, last < 0 ? text[1..] : text));
        }
        var ops = lines.SelectMany(l => l.Value.Select(f => Read(wb, new TableOp(l.Key.File, TableOp.Set) { Field = f.Key, Value = f.Value }, l.Key.Line, l.Key.Line)))
            .Concat(added.Values.Select(cells => new TableOp(data.Files[0], TableOp.Append) { Fields = cells })).ToList();
        return new GridChange(true, "", edits) { Ops = ops };
    }

    /// <summary>The files as they will be once the edits are made: full path to the new text.</summary>
    public static Dictionary<string, string> Apply(Workbook wb, IReadOnlyList<LineEdit> edits)
    {
        var result = new Dictionary<string, string>(Workbook.PathComparer);
        foreach (var file in edits.GroupBy(e => e.File, Workbook.PathComparer))
        {
            var original = wb.ReadFile(file.Key);
            var newline = original.Contains("\r\n") ? "\r\n" : "\n";
            var lines = original.Replace("\r\n", "\n").Split('\n');
            // From the end of each line to its start, so an edit does not move the ones before it.
            foreach (var edit in file.OrderByDescending(e => e.Line).ThenByDescending(e => e.Start))
                lines[edit.Line] = lines[edit.Line][..edit.Start] + edit.Text + lines[edit.Line][edit.End..];
            result[file.Key] = string.Join("\n", lines).Replace("\n", newline);
        }
        return result;
    }
}
