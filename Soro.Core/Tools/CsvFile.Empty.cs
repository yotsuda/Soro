using System.Numerics;

namespace Soro;

// Which cells of a large file are empty, for Ctrl and an arrow (DESIGN.md §11.385): found in one pass over the file, of
// every column at once, on all the processors. A bit for each record, and only of the columns that have an empty cell.
// The file does not change, so what is found holds as long as it does: what is typed in the grid stands beside it.
public sealed partial class CsvFile
{
    // Of so many columns that the bits would be more than this, one is found at a time and the last is kept.
    const long MostEmptyBytes = 128L << 20;

    ulong[]?[]? _empty;                     // by column; null for a column with no empty cell
    (int Column, ulong[]? Bits)? _emptyOne;

    bool AllFit => (long)ColumnCount * (RecordCount / 8 + 8) <= MostEmptyBytes;

    /// <summary>Whether it is known which cells are empty: of a column, or of every one.</summary>
    public bool KnowsEmpty(int? column = null) => _empty != null || column is { } c && _emptyOne?.Column == c;

    /// <summary>Finds which cells are empty, of every column, unless they are too many to keep: then of each when it is asked for.</summary>
    internal void FindEmpty()
    {
        if (_empty == null && AllFit) _empty = FindEmpty(null);
    }

    ulong[]? EmptyOf(int column)
    {
        FindEmpty();
        if (_empty != null) return _empty[column];
        if (_emptyOne is not { } one || one.Column != column) _emptyOne = one = (column, FindEmpty(column)[column]);
        return one.Bits;
    }

    /// <summary>Whether a cell is empty as the grid shows it: nothing written, or nothing in quotes, or the record ends before it.</summary>
    public bool IsEmpty(int record, int column) =>
        column >= ColumnCount || EmptyOf(column) is { } bits && (bits[record >> 6] >> (record & 63) & 1) != 0;

    /// <summary>The first record from one on to another (both looked at; up or down) whose cell is empty, or is not; -1 when there is none.</summary>
    internal int SeekEmpty(int from, int to, int column, bool empty)
    {
        if (column >= ColumnCount) return empty ? from : -1;
        if (EmptyOf(column) is not { } bits) return empty ? -1 : from;
        ulong turn = empty ? 0 : ulong.MaxValue;
        if (from <= to)
        {
            ulong word = (bits[from >> 6] ^ turn) & ulong.MaxValue << (from & 63);
            for (int w = from >> 6; ; word = bits[w] ^ turn)
            {
                if (word != 0) return (w << 6) + BitOperations.TrailingZeroCount(word) is var at && at <= to ? at : -1;
                if (++w > to >> 6) return -1;
            }
        }
        else
        {
            ulong word = (bits[from >> 6] ^ turn) & ulong.MaxValue >> (63 - (from & 63));
            for (int w = from >> 6; ; word = bits[w] ^ turn)
            {
                if (word != 0) return (w << 6) + 63 - BitOperations.LeadingZeroCount(word) is var at && at >= to ? at : -1;
                if (--w < to >> 6) return -1;
            }
        }
    }

    ulong[]?[] FindEmpty(int? only)
    {
        using var open = Held();
        int columns = ColumnCount;
        var found = new ulong[]?[columns];
        var parts = Parts();
        Parallel.For(0, parts.Count, i => Read(parts[i].From, parts[i].To, text =>
        {
            int record = parts[i].From;
            for (int pos = 0; pos < text.Length; record++)
            {
                int field = 0;
                for (bool last = false; !last; field++)
                {
                    bool empty = NextField(text, ref pos, Delimiter, out last);
                    if (empty && (only == null || only == field)) Mark(field, record);
                }
                for (; field < columns; field++) if (only == null || only == field) Mark(field, record);
            }
        }));
        return found;

        // (Two parts may meet within one word.)
        void Mark(int column, int record)
        {
            var bits = Volatile.Read(ref found[column]);
            if (bits == null)
            {
                var made = new ulong[(RecordCount >> 6) + 1];
                bits = Interlocked.CompareExchange(ref found[column], made, null) ?? made;
            }
            Interlocked.Or(ref bits[record >> 6], 1UL << (record & 63));
        }
    }

    // Goes over one field, from where it starts to where the next does. Answers whether it is empty; `last`: the record ends with it.
    static bool NextField(ReadOnlySpan<char> text, ref int pos, char delimiter, out bool last)
    {
        int start = pos, n = text.Length;
        if (pos < n && text[pos] == '"')
        {
            for (pos++; pos < n; pos++)
            {
                if (text[pos] != '"') continue;
                if (pos + 1 < n && text[pos + 1] == '"') { pos++; continue; }
                pos++;
                break;
            }
        }
        int rest = pos < n ? text[pos..].IndexOfAny(delimiter, '\n') : -1;
        int end = rest < 0 ? n : pos + rest;
        last = end >= n || text[end] == '\n';
        pos = Math.Min(end + 1, n);
        if (last && end > start && text[end - 1] == '\r') end--;
        return end == start || end - start == 2 && text[start] == '"' && text[end - 1] == '"';
    }

    /// <summary>Whether a cell of a record, as it is written, is empty.</summary>
    internal static bool IsEmptyIn(ReadOnlySpan<char> record, int column, char delimiter)
    {
        int pos = 0;
        for (int field = 0; ; field++)
        {
            bool empty = NextField(record, ref pos, delimiter, out bool last);
            if (field == column) return empty;
            if (last) return true;
        }
    }
}
