using System.Text;
using Soro.Syntax;

namespace Soro;

/// <summary>A change to a document: the text from one position to another (lines and UTF-16 characters from 0) becomes Text.</summary>
public sealed record RangeEdit(int StartLine, int StartCharacter, int EndLine, int EndCharacter, string Text);

/// <summary>What something done in the grid comes to: the edits for the editor to make in the CSV file, and what to tell the reader.</summary>
public sealed record SheetChange(bool Ok, string Message, IReadOnlyList<RangeEdit> Edits)
{
    public static SheetChange Refuse(string why) => new(false, why, []);
}

/// <summary>
/// A CSV file as a sheet: the first record names the columns, every record after it is a row
/// (row 0 is the first after the header). It reads only the rows it is asked for, and turns what
/// is done to a block of cells (a paste from a spreadsheet, a cut) into edits of the file's text.
/// It changes nothing itself: the editor makes the edits, so they can be undone there.
/// </summary>
public sealed class CsvSheet(CsvTree tree)
{
    public CsvTree Tree => tree;

    public int RowCount => Math.Max(tree.RecordCount - 1, 0);

    /// <summary>The most fields a record has. A row longer than the header has cells under columns without a name.</summary>
    public int ColumnCount => tree.MaxFieldCount;

    public IReadOnlyList<string> Header
    {
        get
        {
            if (tree.RecordCount == 0) return [];
            var head = tree[0];
            return [.. Enumerable.Range(0, ColumnCount).Select(i => i < head.FieldCount && !head.IsBlank ? head.Field(i).Trim() : "")];
        }
    }

    // ---- reading ----

    /// <summary>Some rows as the grid shows them: each with the line of the file it is on (from 1) and its cells.</summary>
    public List<(int Line, string[] Cells)> Window(int from, int count)
    {
        var rows = new List<(int, string[])>();
        from = Math.Clamp(from, 0, RowCount);
        int line = tree.LineOf(from + 1);
        foreach (var record in tree.From(from + 1).Take(Math.Max(count, 0)))
        {
            var cells = new string[record.IsBlank ? 0 : record.FieldCount];
            for (int i = 0; i < cells.Length; i++) cells[i] = record.Field(i);
            rows.Add((line + 1, cells));
            line += Math.Max(record.Newlines, 1);
        }
        return rows;
    }

    /// <summary>
    /// What each column holds, from its first rows: number, date, month or text. Enough to line
    /// numbers up on the right and to write a pasted number or date the way the column has them.
    /// </summary>
    public ColType[] ColumnTypes(int sample = 500)
    {
        var counts = new Dictionary<string, int>[ColumnCount];
        for (int i = 0; i < counts.Length; i++) counts[i] = [];
        foreach (var record in tree.From(1).Take(sample))
        {
            if (record.IsBlank) continue;
            for (int i = 0; i < record.FieldCount && i < counts.Length; i++)
            {
                var value = record.Field(i).Trim();
                if (value.Length == 0) continue;
                var kind = Inspector.KindOf(value);
                counts[i][kind] = counts[i].GetValueOrDefault(kind) + 1;
            }
        }
        return [.. counts.Select(c =>
        {
            int all = c.Values.Sum();
            // A column is of a kind when nearly all of what it holds is: one "n/a" does not make numbers text.
            var top = c.OrderByDescending(k => k.Value).FirstOrDefault();
            if (all == 0 || top.Value < all * 0.9) return new ColType(TypeKind.Text);
            return new ColType(top.Key switch { "number" => TypeKind.Number, "date" => TypeKind.Date, "yearMonth" => TypeKind.Month, _ => TypeKind.Text });
        })];
    }

    /// <summary>The widest a column's cells are in the first rows, in character cells (kana and kanji take two), header included.</summary>
    public int[] ColumnWidths(int sample = 200)
    {
        var widths = new int[ColumnCount];
        foreach (var record in tree.From(0).Take(sample + 1))
        {
            if (record.IsBlank) continue;
            for (int i = 0; i < record.FieldCount && i < widths.Length; i++)
            {
                var value = record.Field(i);
                int line = value.IndexOf('\n');
                widths[i] = Math.Max(widths[i], TextReport.Width(line < 0 ? value : value[..line]));
            }
        }
        return widths;
    }

    // ---- places ----

    // A place in a record's text as the editor counts it: the record starts on `line`.
    static (int Line, int Character) At(GreenRecord record, int line, int offset)
    {
        if (record.Newlines <= 1) return (line, offset);
        int start = 0;
        for (int next; (next = record.Text.IndexOf('\n', start)) >= 0 && next < offset; start = next + 1) line++;
        return (line, offset - start);
    }

    /// <summary>Where a cell is written: its field, quotes included. A cell the row does not reach is at the row's end. Null for a row that is not there.</summary>
    public RangeEdit? Locate(int row, int column)
    {
        if (row < 0 || row >= RowCount) return null;
        var record = tree[row + 1];
        int line = tree.LineOf(row + 1);
        var (start, end) = record.Span(column);
        var (sl, sc) = At(record, line, start);
        var (el, ec) = At(record, line, end);
        return new RangeEdit(sl, sc, el, ec, "");
    }

    /// <summary>The row written on a line of the file (from 0), or -1 for the header and for no row.</summary>
    public int RowAtLine(int line)
    {
        var (record, _) = tree.RecordAtLine(line);
        return record >= 1 && record < tree.RecordCount ? record - 1 : -1;
    }

    /// <summary>
    /// The cell a place in the file is in (a line and a character, both from 0, as an editor's
    /// cursor has them): the row, and the field the character is in or right after. Row -1 for the
    /// header and for no row; the field is still told for the header.
    /// </summary>
    public (int Row, int Column) CellAt(int line, int character)
    {
        var (index, startLine) = tree.RecordAtLine(line);
        if (index >= tree.RecordCount) return (-1, -1);
        var record = tree[index];
        int offset = 0;
        for (int l = startLine; l < line; l++) offset = record.Text.IndexOf('\n', offset) + 1;
        offset = Math.Min(offset + Math.Max(character, 0), record.ContentLength);

        int column = 0;
        if (!record.IsBlank)
            for (column = 0; column < record.FieldCount - 1; column++)
                if (offset <= record.Span(column).End) break;
        return (index >= 1 ? index - 1 : -1, column);
    }

    // ---- what is wrong with the file itself ----

    /// <summary>
    /// What a look at the file alone finds, each with where it is: a column without a name or with
    /// a name used twice, and rows with more fields than the header has columns. At most
    /// <paramref name="max"/> rows are named, however many there are.
    /// </summary>
    public List<(RangeEdit Place, string Message)> Problems(int max = 100)
    {
        var problems = new List<(RangeEdit, string)>();
        if (tree.RecordCount == 0) return problems;
        var head = tree[0];
        if (head.IsBlank)
        {
            problems.Add((new RangeEdit(0, 0, 0, 0, ""), "The first line is empty: it must name the columns."));
            return problems;
        }

        RangeEdit Field(GreenRecord record, int line, int from, int to)
        {
            var (sl, sc) = At(record, line, from);
            var (el, ec) = At(record, line, to);
            return new RangeEdit(sl, sc, el, ec, "");
        }

        var names = new Dictionary<string, int>();
        for (int i = 0; i < head.FieldCount; i++)
        {
            var name = head.Field(i).Trim();
            var (start, end) = head.Span(i);
            if (name.Length == 0) problems.Add((Field(head, 0, start, end), $"Column {i + 1} has no name."));
            else if (!names.TryAdd(name, i)) problems.Add((Field(head, 0, start, end), $"The name '{name}' is used twice (columns {names[name] + 1} and {i + 1})."));
        }

        int width = head.FieldCount;
        foreach (int index in tree.RecordsWiderThan(width).Take(max))
        {
            var record = tree[index];
            // From the comma that starts the first field too many, to the end of the row.
            int from = Math.Max(record.Span(width).Start - 1, 0);
            problems.Add((Field(record, tree.LineOf(index), from, record.ContentLength),
                $"This row has {record.FieldCount} fields, but the header names {width} columns. A comma inside a value needs quotes around the value."));
        }
        return problems;
    }

    // ---- copy ----

    /// <summary>A block of cells as a spreadsheet takes it: tabs between cells, a line for each row. Rows and columns from 0, both ends included.</summary>
    public string Copy(int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        var sb = new StringBuilder();
        firstRow = Math.Max(firstRow, 0);
        foreach (var record in tree.From(firstRow + 1).Take(Math.Max(lastRow - firstRow + 1, 0)))
        {
            for (int c = firstColumn; c <= lastColumn; c++)
            {
                if (c > firstColumn) sb.Append('\t');
                var value = record.IsBlank ? "" : record.Field(c);
                sb.Append(value.IndexOfAny(['\t', '\n', '\r', '"']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value);
            }
            sb.Append("\r\n");
        }
        return sb.ToString();
    }

    // ---- paste and clear ----

    // A value as it is written in the file: in quotes when it holds what would end the field or the record, or blanks at its ends.
    string Quote(string field) =>
        field.IndexOfAny([tree.Delimiter, '"', '\n', '\r']) >= 0 || field != field.Trim() ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;

    string LineBreak => tree.RecordCount > 0 && tree[0].Text.EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    // The edits that give some fields of a row new values. Fields past the row's last get the commas the row lacks, in one edit.
    void Set(int row, SortedDictionary<int, string> fields, List<RangeEdit> edits)
    {
        var record = tree[row + 1];
        int line = tree.LineOf(row + 1);
        int count = record.IsBlank ? 0 : record.FieldCount;
        foreach (var (field, value) in fields)
        {
            if (field >= count) break;
            if (record.Field(field) == value) continue;
            var (start, end) = record.Span(field);
            var (sl, sc) = At(record, line, start);
            var (el, ec) = At(record, line, end);
            edits.Add(new RangeEdit(sl, sc, el, ec, Quote(value)));
        }
        int last = fields.Keys.Last();
        if (last < count || fields.Where(f => f.Key >= count).All(f => f.Value.Length == 0)) return;
        var tail = new StringBuilder();
        for (int f = count; f <= last; f++)
            tail.Append(f == 0 ? "" : tree.Delimiter.ToString()).Append(fields.TryGetValue(f, out var v) ? Quote(v) : "");
        var (tl, tc) = At(record, line, record.ContentLength);
        edits.Add(new RangeEdit(tl, tc, tl, tc, tail.ToString()));
    }

    /// <summary>
    /// Pastes a block with its top left cell at a row and a column (from 0). A single copied cell
    /// fills the selection. Numbers and dates are written the way a CSV file holds them (1,200 as
    /// 1200, 2027/1/5 as 2027-01-05) when the column holds numbers or dates. Rows past the last are
    /// added at the end of the file. <paramref name="types"/>: what the columns hold, when something
    /// knows better than a look at the first rows (a book that declares them).
    /// </summary>
    public SheetChange Paste(int row, int column, string clipboard, int selectedRows = 1, int selectedColumns = 1, IReadOnlyList<ColType>? types = null)
    {
        var block = GridEditor.ParseClipboard(clipboard);
        if (block.Count == 0) return SheetChange.Refuse("There is no text to paste.");
        if (block.Count == 1 && block[0].Length == 1 && (selectedRows > 1 || selectedColumns > 1))
            block = [.. Enumerable.Range(0, selectedRows).Select(_ => Enumerable.Repeat(block[0][0], selectedColumns).ToArray())];

        int width = block.Max(r => r.Length);
        int columns = Math.Max(ColumnCount, 1);
        if (row < 0 || column < 0 || row > RowCount) return SheetChange.Refuse("The place to paste at is not in the file any more.");
        if (column + width > columns)
            return SheetChange.Refuse($"The block is {width} columns wide, but from this column only {columns - column} are left. Nothing was changed.");

        types ??= ColumnTypes();
        var edits = new List<RangeEdit>();
        var added = new List<string>();
        int written = 0;
        for (int i = 0; i < block.Count; i++)
        {
            var fields = new SortedDictionary<int, string>();
            for (int j = 0; j < block[i].Length; j++)
                fields[column + j] = GridEditor.Normalize(block[i][j], column + j < types.Count ? types[column + j] : new ColType(TypeKind.Text));
            written += fields.Count;

            if (row + i < RowCount) Set(row + i, fields, edits);
            else added.Add(string.Join(tree.Delimiter, Enumerable.Range(0, columns).Select(f => fields.TryGetValue(f, out var v) ? Quote(v) : "")));
        }

        if (added.Count > 0) Append(added, edits);

        var message = $"Pasted {block.Count} × {width}: {written} cells written" + (added.Count > 0 ? $", {added.Count} rows added." : ".");
        return new SheetChange(true, message, edits);
    }

    /// <summary>
    /// Gives one cell a value, as it was typed: quoted when it needs quotes, nothing else done to it. A cell of the row
    /// under the last (at the count of rows) adds that row at the end of the file.
    /// </summary>
    public SheetChange SetCell(int row, int column, string value)
    {
        if (row < 0 || row > RowCount || column < 0) return SheetChange.Refuse("The cell is not in the file any more.");
        var edits = new List<RangeEdit>();
        if (row < RowCount) Set(row, new SortedDictionary<int, string> { [column] = value }, edits);
        else if (value.Length > 0) Append([string.Join(tree.Delimiter, Enumerable.Range(0, Math.Max(ColumnCount, column + 1)).Select(f => f == column ? Quote(value) : ""))], edits);
        return new SheetChange(true, "", edits);
    }

    // The edit that writes records after the last; the file's last line break stays the last.
    void Append(List<string> added, List<RangeEdit> edits)
    {
        var last = tree.RecordCount == 0 ? null : tree[tree.RecordCount - 1];
        var br = LineBreak;
        if (last == null || last.Newlines > 0 && last.Text.EndsWith('\n'))
            edits.Add(new RangeEdit(tree.Newlines, 0, tree.Newlines, 0, string.Concat(added.Select(a => a + br))));
        else
        {
            var (line, character) = At(last, tree.LineOf(tree.RecordCount - 1), last.Text.Length);
            edits.Add(new RangeEdit(line, character, line, character, string.Concat(added.Select(a => br + a))));
        }
    }

    /// <summary>Empties a block of cells (a cut, or Delete). Rows and columns from 0, both ends included.</summary>
    public SheetChange Clear(int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        var edits = new List<RangeEdit>();
        for (int row = Math.Max(firstRow, 0); row <= lastRow && row < RowCount; row++)
        {
            var fields = new SortedDictionary<int, string>();
            for (int c = Math.Max(firstColumn, 0); c <= lastColumn; c++) fields[c] = "";
            if (fields.Count > 0) Set(row, fields, edits);
        }
        return new SheetChange(true, "", edits);
    }

    /// <summary>The tree once edits are made (each against this tree, as an editor applies a set of edits at once).</summary>
    public CsvTree Apply(IReadOnlyList<RangeEdit> edits)
    {
        var result = tree;
        // From the end of the file to its start, so an edit does not move the ones before it.
        foreach (var e in edits.OrderByDescending(e => e.StartLine).ThenByDescending(e => e.StartCharacter))
            result = result.WithChange(e.StartLine, e.StartCharacter, e.EndLine, e.EndCharacter, e.Text);
        return result;
    }
}
