using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

/// <summary>A change to one line of a file: the characters from Start to End (from 0) become Text. A line past the last one adds lines.</summary>
public sealed record LineEdit(string File, int Line, int Start, int End, string Text);

/// <summary>What a change in the grid comes to: the edits to make in the CSV files, and what to tell the reader.</summary>
public sealed record GridChange(bool Ok, string Message, IReadOnlyList<LineEdit> Edits)
{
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
            case TypeKind.Date or TypeKind.Month:
            {
                var s = text.Normalize(NormalizationForm.FormKC);
                var m = JapaneseDate().Match(s);
                if (m.Success) s = m.Groups[3].Success ? $"{m.Groups[1].Value}/{m.Groups[2].Value}/{m.Groups[3].Value}" : $"{m.Groups[1].Value}/{m.Groups[2].Value}";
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

    static string Quote(string field) =>
        field.IndexOfAny([',', '"', '\n', '\r']) >= 0 || field != field.Trim() ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;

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
        int first = t.Columns.FindIndex(c => c.Name == columnName);
        if (first < 0 || row < 0) return GridChange.Refuse("The place to paste at is not in the table any more.");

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
                else differ.Add($"{after.RowLabel(table, r)}: pasted {text.Trim()}, calculated {(value is ErrorValue e ? $"error {e.Code}" : after.Format(value))}");
            }
            message.Append($"\n'{group.Key}' is calculated, so it was not written: {agree} of {agree + differ.Count} pasted values agree with the book.");
            if (differ.Count > 0) message.Append($" Different: {string.Join("; ", differ.Take(5))}{(differ.Count > 5 ? $"; and {differ.Count - 5} more" : "")}.");
        }
        return new GridChange(true, message.ToString(), built.Edits);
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
        : null;

    /// <summary>Whether the cells of a table's data are typed in the preview: not a pivot, not read only, not a file that is only read.</summary>
    public static bool Typed(Workbook wb, TableData t)
    {
        if (t.Decl.IsPivot) return false;
        for (var held = t; held != null; held = held.Source)
            if (ReadOnly(wb, held) != null || held.Decl.Widths != null || held.Files.Any(JsonRows.Is)) return false;
        return true;
    }

    /// <summary>
    /// The value typed into one cell of a table, as the reader looks at it (filtered or sorted too: the cell is found by
    /// its row). A cell of the data is written where it is kept: in its CSV file, or, for a row written in the book, on
    /// that row's line of the book (<paramref name="bookPath"/>, <paramref name="bookText"/>). What is typed is
    /// written as the column reads it (1,200 円 as 1200).
    /// </summary>
    public static GridChange Set(Workbook wb, string bookPath, string bookText, TableData t, int row, string columnName, string value)
    {
        if (t.Decl.IsPivot) return GridChange.Refuse($"'{t.Name}' is a pivot: it is calculated. Change the table it is made from ('{t.Source?.Name}').");
        if (t.Find(columnName) is not { } column || row < 0 || row > t.RowCount) return GridChange.Refuse("The cell is not in the table any more.");
        if (!IsData(column)) return GridChange.Refuse($"'{column.Name}' is calculated: its formula is in the book.");
        string written = Normalize(value, TypeOf(wb, t, column));
        // The row under the last: a new row, with this one cell. Of a table written in the book, a new `- ` line.
        if (row == t.RowCount && t.Decl.SourceFile == null && t.Source == null)
        {
            if (ReadOnly(wb, t) is { } held) return GridChange.Refuse(held);
            var own = t.Columns.Where(c => c.Raw != null).ToList();
            var all = bookText.Replace("\r\n", "\n").Split('\n');
            int after = Under(all, t);
            string indent = t.Decl.Rows.Count > 0 && t.Decl.Rows[^1].Line - 1 < all.Length ? all[t.Decl.Rows[^1].Line - 1][..all[t.Decl.Rows[^1].Line - 1].IndexOf('-')] : "  ";
            string line = indent + "- " + string.Join(", ", own.Select(c => ReferenceEquals(c, Origin(column)) ? Quote(written) : "")).TrimEnd();
            return new GridChange(true, "", [new LineEdit(bookPath, after, all[after].Length, all[after].Length, "\n" + line)]);
        }
        if (wb.Home(t, row, column) is var (home, homeRow, origin) && home.Decl.SourceFile == null && home.Source == null && homeRow < home.Decl.Rows.Count)
        {
            // A row written in the book: `  - a, b, c`. The field is written where it stands, the blanks before it kept.
            if (ReadOnly(wb, home) is { } why) return GridChange.Refuse(why);
            int line = home.Decl.Rows[homeRow].Line - 1;
            var lines = bookText.Replace("\r\n", "\n").Split('\n');
            if (line >= lines.Length) return GridChange.Refuse("The row is not in the book any more.");
            string text = lines[line];
            int dash = text.IndexOf('-');
            int from = dash + 1;
            string rest = text[from..];
            int field = home.Columns.Where(c => c.Raw != null).ToList().IndexOf(origin);
            int count = Csv.Parse(rest) is [var parsed, ..] ? parsed.Length : 0;
            if (field < 0) return GridChange.Refuse("The cell is not in the table any more.");
            if (field < count)
            {
                var (start, end) = Csv.FieldSpan(rest, field);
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

    // ---- a column, a table: what a spreadsheet makes by typing a name ----

    // The last line of a table's block in the book (from 0): the lines under its head that are set in from the margin.
    static int Under(string[] lines, TableData t)
    {
        int last = t.Decl.Line - 1;
        for (int i = last + 1; i < lines.Length && (lines[i].Length == 0 || char.IsWhiteSpace(lines[i][0])); i++)
            if (lines[i].Trim().Length > 0) last = i;
        return last;
    }

    /// <summary>
    /// A column added to a table from its preview, by what was typed over the place for a new one. A name: a column
    /// of the data, written into the first line of the table's CSV file (for a table written in the book: a `col`
    /// line). `NAME = FORMULA`: a calculated column, a `col` line of the book.
    /// </summary>
    public static GridChange AddColumn(Workbook wb, string bookPath, string bookText, TableData t, string typed)
    {
        typed = typed.Trim();
        if (typed.Length == 0) return GridChange.Refuse("");
        if (t.Decl.IsPivot) return GridChange.Refuse($"'{t.Name}' is a pivot: what it calculates is chosen over it, or written in the book.");
        if (ReadOnly(wb, t) is { } held) return GridChange.Refuse(held);
        int eq = typed.IndexOf('=');
        string name = (eq < 0 ? typed : typed[..eq]).Trim();
        if (t.Find(name) != null) return GridChange.Refuse($"'{t.Name}' has a column '{name}' already.");
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        // Under the last line that says a column of the table (its head, when none does).
        // (A table that says none: over its first row when it is written in the book, else under its last line.)
        var said = t.Columns.Where(c => c.Decl != null && c.Decl.Line > t.Decl.Line).Select(c => c.Decl!.Line - 1).ToList();
        int after = said.Count > 0 ? said.Max() : t.Decl.Rows.Count > 0 ? t.Decl.Rows[0].Line - 2 : Under(lines, t);
        LineEdit Col(string says) => new(bookPath, after, lines[after].Length, lines[after].Length, "\n  " + says);

        if (eq >= 0)
        {
            string formula = typed[(eq + 1)..].Trim();
            if (!Lexer.IsName(name) || formula.Length == 0) return GridChange.Refuse("A calculated column is typed as NAME = FORMULA (金額 = 数量 * 単価).");
            return new GridChange(true, "", [Col($"col {name} = {formula}")]);
        }
        if (t.Source != null) return GridChange.Refuse($"'{t.Name}' is made from '{t.Source.Name}': a column of the data is added there. Here, type NAME = FORMULA for a calculated one.");
        if (t.Decl.SourceFile == null)
        {
            if (!Lexer.IsName(name)) return GridChange.Refuse($"'{name}' cannot be the name of a column of a table written in the book: letters and digits, no blanks.");
            return new GridChange(true, "", [Col($"col {name}")]);
        }
        if (t.Files.Count != 1) return GridChange.Refuse($"'{t.Name}' reads {t.Files.Count} files: add the column in the files.");
        if (t.Decl.Widths != null) return GridChange.Refuse(FixedRows.ReadOnly(t.Name));
        if (JsonRows.Is(t.Files[0])) return GridChange.Refuse(JsonRows.ReadOnly(t.Name));
        if (t.Decl.ColumnNames != null) return GridChange.Refuse($"The book names the columns of '{t.Name}' (`names`): add the name there.");
        var file = wb.ReadFile(t.Files[0]).Replace("\r\n", "\n").Split('\n');
        char between = Path.GetExtension(t.Files[0]).ToLowerInvariant() is ".tsv" or ".tab" ? '\t' : ',';
        var edits = new List<LineEdit> { new(t.Files[0], 0, file[0].Length, file[0].Length, (file[0].Length == 0 ? "" : between.ToString()) + Quote(name)) };
        // A table that says which columns it shows (`show a, b`) shows the new one too.
        if (t.Decl.Show.Count > 0 && t.Decl.ShowLine > 0 && Lexer.IsName(name))
            edits.Add(new LineEdit(bookPath, t.Decl.ShowLine - 1, lines[t.Decl.ShowLine - 1].TrimEnd().Length, lines[t.Decl.ShowLine - 1].Length, ", " + name));
        return new GridChange(true, "", edits);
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
        if (wb.FindTable(name) != null || d.Views.Any(v => v.Name == name) || d.Charts.Any(c => c.Name == name) || d.Pages.Any(p => p.Name == name) || d.Values.Any(v => v.Name == name))
            return (GridChange.Refuse($"The book has a '{name}' already."), null);
        string file = Path.Combine(wb.BaseDir, name + ".csv");
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        int last = lines.Length - 1;
        while (last > 0 && lines[last].Trim().Length == 0) last--;
        string says = (lines[last].Trim().Length == 0 ? "" : "\n\n") + $"table {name} from {name}.csv";
        return (new GridChange(true, "", [new LineEdit(bookPath, last, lines[last].Length, lines[last].Length, says)]), File.Exists(file) ? null : file);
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
                if (home.Decl.Widths != null) return GridChange.Refuse(FixedRows.ReadOnly(home.Name));
                if (JsonRows.Is(file)) return GridChange.Refuse(JsonRows.ReadOnly(home.Name));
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
                if (data.Decl.Widths != null) return GridChange.Refuse(FixedRows.ReadOnly(data.Name));
                if (data.Files.Any(JsonRows.Is)) return GridChange.Refuse(JsonRows.ReadOnly(data.Name));
                cells[field] = value;
            }
        }

        var edits = new List<LineEdit>();
        var texts = new Dictionary<string, string[]>();
        string[] Lines(string file) => texts.TryGetValue(file, out var l) ? l : texts[file] = wb.ReadFile(file).Replace("\r\n", "\n").Split('\n');

        foreach (var ((file, line), fields) in lines)
        {
            var text = Lines(file)[line];
            if (text.Count(ch => ch == '"') % 2 != 0)
                return GridChange.Refuse($"Line {line + 1} of {Path.GetFileName(file)} holds a cell that runs over several lines: change that row in the file itself.");
            int count = Csv.Parse(text) is [var parsed, ..] ? parsed.Length : 0;

            // A short line gets the commas it lacks, then the fields past its end, in one edit.
            var past = fields.Where(f => f.Key >= count).ToList();
            foreach (var (field, value) in fields.Where(f => f.Key < count))
            {
                var (start, end) = Csv.FieldSpan(text, field);
                edits.Add(new LineEdit(file, line, start, end, Quote(value)));
            }
            if (past.Count > 0)
            {
                var tail = new StringBuilder();
                for (int f = count; f <= past[^1].Key; f++)
                    tail.Append(f == 0 ? "" : ",").Append(fields.TryGetValue(f, out var v) ? Quote(v) : "");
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
            var text = string.Concat(added.Values.Select(cells => "\n" + string.Join(",", cells.Select(Quote))));
            edits.Add(new LineEdit(file, Math.Max(last, 0), last < 0 ? 0 : all[last].Length, last < 0 ? 0 : all[last].Length, last < 0 ? text[1..] : text));
        }
        return new GridChange(true, "", edits);
    }

    /// <summary>The files as they will be once the edits are made: full path to the new text.</summary>
    public static Dictionary<string, string> Apply(Workbook wb, IReadOnlyList<LineEdit> edits)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in edits.GroupBy(e => e.File, StringComparer.OrdinalIgnoreCase))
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
