using System.Text;
using Soro.Syntax;

namespace Soro;

// The shape of the table: rows put in and taken out, columns put in and taken out, a column's name.
public sealed partial class CsvStore
{
    /// <summary>
    /// Puts empty rows in before a row (at the count of rows: after the last). Only while every
    /// row is shown in the file's order: under a filter or an order by a column there is no saying
    /// where "before this row" is in the file.
    /// </summary>
    public SheetChange InsertRows(int row, int count = 1)
    {
        if (_view != null)
            return SheetChange.Refuse("Rows are put in while every row is shown in the order of the file. Clear the filter and the sort first. Nothing was changed.");
        if (RecordCount == 0) return SheetChange.Refuse("The file has no header yet: there is nothing to put rows under.");
        row = Math.Clamp(row, 0, RowCount);
        count = Math.Clamp(count, 1, 100_000);
        // A row of empty cells: as many signs between fields as the columns need.
        var empty = new string(Delimiter, Math.Max(ColumnCount, 1) - 1) + LineBreak;
        Done([new Step(row + 1, count, Splice(row + 1, 0, [Written([.. Enumerable.Repeat(empty, count)])]))]);
        return new SheetChange(true, "", []);
    }

    /// <summary>
    /// Takes rows out: the rows shown from one to another (both included), wherever they are in
    /// the file. Under a filter this takes out the rows the filter shows, and leaves the others.
    /// </summary>
    public SheetChange DeleteRows(int firstRow, int lastRow)
    {
        firstRow = Math.Max(firstRow, 0);
        // From the end of the file to its start, so that taking one run out does not move the others.
        var runs = Runs(firstRow, lastRow - firstRow + 1).OrderBy(r => r.Row).ToList();
        if (runs.Count == 0) return SheetChange.Refuse("There is no row there to take out.");
        // All at once (SpliceAll); the steps from the end of the file to its start, as taking them out one by one would be.
        var removed = SpliceAll([.. runs.Select(r => (r.Row + 1, r.Count, new List<Piece>()))]);
        var steps = new List<Step>(runs.Count);
        for (int i = runs.Count - 1; i >= 0; i--) steps.Add(new Step(runs[i].Row + 1, 0, removed[i]));
        Done(steps);
        if (_view != null) _view = View(_filters);
        return new SheetChange(true, $"{runs.Sum(r => r.Count):N0} rows taken out.", []);
    }

    /// <summary>Gives a column its name (the header's cell). A column past the header's last gets the signs it lacks.</summary>
    public SheetChange RenameColumn(int column, string name)
    {
        if (RecordCount == 0 || column < 0) return SheetChange.Refuse("There is no such column.");
        if (Unwritable(name) is { } refused) return refused;
        // The header as the one row of a small sheet (under itself, as that sheet's header): typed into as a cell is.
        var head = Head().Text;
        var sheet = new CsvSheet(CsvTree.Parse(head + head, Delimiter));
        var change = sheet.SetCell(0, column, name);
        if (!change.Ok || change.Edits.Count == 0) return change;
        var after = sheet.Apply(change.Edits);
        var record = after.From(1).First().Text;
        _addedColumns = Math.Max(_addedColumns, after.MaxFieldCount);
        if (_columns is { } known) _columns = Math.Max(known, after.MaxFieldCount);
        Done([new Step(0, 1, Splice(0, 1, [Written([record])]))]);
        return new SheetChange(true, "", []);
    }

    // ---- what can be written in the file ----

    Encoding? _strict;

    /// <summary>
    /// Refused, when the text has a character the file's encoding cannot write (an emoji, 𠮷, in a file of Shift_JIS):
    /// saved, it would be a '?', and the character lost without a word (DESIGN.md §10.7). Null: it can be written.
    /// </summary>
    SheetChange? Unwritable(string? text)
    {
        if (string.IsNullOrEmpty(text) || ReadOnly) return null;
        // (Of the encoding the file is read in now: read again in another, what it can write is that one's. 2nd code review, G.)
        if (_strict?.CodePage != _file.Encoding.CodePage)
            _strict = Encoding.GetEncoding(_file.Encoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        try
        {
            _strict.GetByteCount(text);
            return null;
        }
        catch (EncoderFallbackException e)
        {
            var what = e.CharUnknownHigh != '\0' ? new string([e.CharUnknownHigh, e.CharUnknownLow]) : e.CharUnknown.ToString();
            return SheetChange.Refuse($"'{what}' cannot be written in this file's encoding ({EncodingName}): nothing was changed.");
        }
    }

    // ---- columns ----
    //
    // A column is in every record: to put one in or take one out is to write every record anew.
    // That is done in memory, so it is for files that fit there; for a larger one it is refused.

    const long MostToReshape = 256L << 20;

    // Writes every record anew, as one change that can be taken back. `columns`: how many columns there are after it.
    SheetChange Reshape(Func<GreenRecord, int, string> rewrite, int columns)
    {
        using var open = _file.Held();
        if (_file.Length > MostToReshape)
            return SheetChange.Refuse($"Putting a column in or taking one out writes every row anew, in memory. This file ({_file.Length / 1_000_000:N0} MB) is larger than the {MostToReshape / (1 << 20)} MB that is done for. Nothing was changed.");
        // (Every row written anew is written as text: bytes of the file that are no character of its encoding, which a
        // log may hold a few of, would be written as the character that stands for them, and be lost.)
        if (_file.HasBrokenBytes())
            return SheetChange.Refuse($"The file holds bytes that are no character in {EncodingName}: putting a column in or taking one out writes every row anew, and they would be lost. Nothing was changed.");
        var all = new string[RecordCount];
        const int Most = 4096;
        for (int from = 0; from < RecordCount; from += Most)
        {
            int at = from;
            foreach (var record in CsvTree.Parse(Text(from, Most), Delimiter).From(0)) { all[at] = rewrite(record, at); at++; }
        }
        int before = ColumnCount;
        var removed = Splice(0, RecordCount, all.Length > 0 ? [Written(all)] : []);
        Done([new Step(0, all.Length, removed, before)]);
        _columns = columns;
        // The columns are others now: a filter or an order by a column's place would be about another column.
        (_filters, _sort, _view) = ([], null, null);
        return new SheetChange(true, "", []);
    }

    /// <summary>
    /// Puts an empty column in before a column (at the count of columns: after the last), with a
    /// name for it in the header. A row that does not reach that column stays as short as it is.
    /// </summary>
    public SheetChange InsertColumn(int column, string name = "")
    {
        if (RecordCount == 0) return SheetChange.Refuse("The file has no header yet.");
        if (Unwritable(name) is { } refused) return refused;
        column = Math.Clamp(column, 0, ColumnCount);
        var sign = Delimiter.ToString();
        var quoted = name.IndexOfAny([Delimiter, '"', '\n', '\r']) >= 0 ? "\"" + name.Replace("\"", "\"\"") + "\"" : name;
        return Reshape((record, index) =>
        {
            int fields = record.IsBlank ? 0 : record.FieldCount;
            var cell = index == 0 ? quoted : "";
            if (column < fields)
            {
                int at = record.Span(column).Start;
                return record.Text[..at] + cell + sign + record.Text[at..];
            }
            // Past the record's last field: only the header is made longer, to carry the name.
            if (index != 0) return record.Text;
            var tail = string.Concat(Enumerable.Repeat(sign, column - fields + (fields > 0 ? 1 : 0)));
            return record.Text[..record.ContentLength] + (fields == 0 && column == 0 ? "" : tail) + cell + record.Text[record.ContentLength..];
        }, ColumnCount + 1);
    }

    /// <summary>Takes columns out, from one to another (both included): their cells and their names.</summary>
    public SheetChange DeleteColumns(int first, int last)
    {
        first = Math.Max(first, 0);
        last = Math.Min(last, ColumnCount - 1);
        if (RecordCount == 0 || last < first) return SheetChange.Refuse("There is no such column.");
        return Reshape((record, _) =>
        {
            int fields = record.IsBlank ? 0 : record.FieldCount;
            if (first >= fields) return record.Text;
            int end = Math.Min(last, fields - 1);
            // With the sign that stood between it and a neighbor: the one before, or for the first column the one after.
            int from = first == 0 ? 0 : record.Span(first).Start - 1;
            int to = first == 0 && end + 1 < fields ? record.Span(end + 1).Start : record.Span(end).End;
            return record.Text[..from] + record.Text[to..];
        }, ColumnCount - (last - first + 1));
    }
}
