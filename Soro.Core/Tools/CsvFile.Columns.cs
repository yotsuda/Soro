using System.Collections.Concurrent;
using Soro.Syntax;

namespace Soro;

// A large file for a book. A book calculates over every row, but not over every column: of a file
// of forty columns it may add up two. So the text stays on the disk; the book gets an outline of
// the file (which records there are, how many fields each has, what line each is on) and reads a
// column whole, once, when a formula asks for it. A cell of another column, shown in the grid or
// explained, is read from the disk with the rows around it.
public sealed partial class CsvFile
{
    /// <summary>How many fields a record has (0 for a blank line).</summary>
    internal int FieldsOf(int record) => _fields[record] == 255 ? _manyFields[record] : _fields[record];

    /// <summary>
    /// The file as a tree without its text: the header as it is written, and for every other
    /// record one that has its fields to count and its lines, all of them empty. What the fields
    /// hold is asked of <see cref="Column"/> and <see cref="Cell"/>.
    /// </summary>
    public CsvTree Outline()
    {
        var records = new List<GreenRecord>(RecordCount);
        if (RecordCount > 0) records.Add(CsvTree.Parse(Text(0, 1), Delimiter).From(0).First());
        // Records with the same number of fields share one text: a row costs its record, not its characters.
        var texts = new Dictionary<int, string>();
        for (int r = 1; r < RecordCount; r++)
        {
            int fields = FieldsOf(r);
            if (!texts.TryGetValue(fields, out var text)) texts[fields] = text = new string(Delimiter, Math.Max(fields - 1, 0)) + "\n";
            records.Add(CsvTree.Outline(text, LineOf(r + 1) - LineOf(r), Math.Max(fields, 1), Delimiter));
        }
        return CsvTree.Of(records, Delimiter);
    }

    readonly ConcurrentDictionary<int, Lazy<string[]>> _columns = new();

    /// <summary>
    /// What one column holds in every record (by the record's place; the header's name is first):
    /// read from the disk once, on all the processors, and kept. A record that does not reach the
    /// column has "".
    /// </summary>
    public string[] Column(int field) => _columns.GetOrAdd(field, f => new Lazy<string[]>(() => ReadColumn(f))).Value;

    // The columns read whole from the file as it was, when only its end is new: what they held is kept,
    // and only the new records are read when one is asked for again.
    void Keep(CsvFile before, int kept)
    {
        foreach (var (field, column) in before._columns)
        {
            if (!column.IsValueCreated) continue;
            var was = column.Value;
            _columns[field] = new Lazy<string[]>(() =>
            {
                var all = new string[RecordCount];
                Array.Copy(was, all, kept);
                var parts = Parts(kept);
                Parallel.For(0, parts.Count, p => Read(parts[p].From, parts[p].To, text => Pick(text, field, Delimiter, all, parts[p].From)));
                return all;
            });
        }
    }

    /// <summary>Whether a column has been read whole.</summary>
    internal bool HasColumn(int field) => _columns.TryGetValue(field, out var column) && column.IsValueCreated;

    string[] ReadColumn(int field)
    {
        var all = new string[RecordCount];
        var parts = Parts();
        Parallel.For(0, parts.Count, p => Read(parts[p].From, parts[p].To, text => Pick(text, field, Delimiter, all, parts[p].From)));
        return all;
    }

    /// <summary>What is done with the text of some records, while it is there: it is in a buffer that is used again.</summary>
    internal delegate void Reader(ReadOnlySpan<char> text);

    /// <summary>
    /// The records in parts to read one after another or side by side: of about two megabytes
    /// each, so that going over a file of gigabytes holds a few megabytes at a time for each processor.
    /// </summary>
    internal List<(int From, int To)> Parts(int first = 0, int end = int.MaxValue)
    {
        const long Most = 2 << 20;
        end = Math.Min(end, RecordCount);
        var parts = new List<(int, int)>();
        for (int from = first; from < end; )
        {
            // The last record that starts within the size, by a search among where the records start; one record at least.
            int to = _starts.BinarySearch(from, end - from + 1, _starts[from] + Most, null);
            to = Math.Clamp(to < 0 ? ~to - 1 : to, from + 1, end);
            parts.Add((from, to));
            from = to;
        }
        return parts;
    }

    /// <summary>
    /// Reads some records and hands their text over, in buffers taken from a pool and given back:
    /// reading a whole file this way leaves nothing behind to be cleaned up.
    /// </summary>
    internal void Read(int fromRecord, int toRecord, Reader reader)
    {
        long start = _starts[fromRecord];
        int length = checked((int)(_starts[toRecord] - start));
        if (length == 0) { reader(default); return; }
        var bytes = System.Buffers.ArrayPool<byte>.Shared.Rent(length);
        var chars = System.Buffers.ArrayPool<char>.Shared.Rent(_encoding.GetMaxCharCount(length));
        try
        {
            using (var stream = Read(Path, 4096))
            {
                stream.Seek(start, SeekOrigin.Begin);
                stream.ReadExactly(bytes, 0, length);
            }
            int count = _encoding.GetChars(bytes, 0, length, chars, 0);
            reader(chars.AsSpan(0, count));
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(bytes);
            System.Buffers.ArrayPool<char>.Shared.Return(chars);
        }
    }

    // Goes over records written one after another and notes what one field of each holds, without its quotes.
    static void Pick(ReadOnlySpan<char> text, int field, char delimiter, string[] into, int record)
    {
        int pos = 0, n = text.Length;
        while (pos < n)
        {
            string value = "";
            for (int at = 0; ; at++)
            {
                int start = pos;
                bool quoted = pos < n && text[pos] == '"';
                if (quoted)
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
                bool last = end >= n || text[end] == '\n';
                if (at == field)
                {
                    var raw = text[start..end];
                    if (last && raw.Length > 0 && raw[^1] == '\r') raw = raw[..^1];
                    value = raw.Length >= 2 && raw[0] == '"' && raw[^1] == '"' ? raw[1..^1].ToString().Replace("\"\"", "\"") : raw.ToString();
                }
                pos = Math.Min(end + 1, n);
                if (last) break;
            }
            if (record < into.Length) into[record] = value;
            record++;
        }
    }

    // The rows last read for single cells: a grid shows a screen of rows at a time, of every column.
    (int From, List<(int Line, string[] Cells)> Rows)? _window;
    readonly Lock _windowLock = new();

    /// <summary>
    /// One cell, by its record and its field: from the column when that has been read whole, else
    /// from the disk, with the two hundred records around it kept for the next cells asked for.
    /// </summary>
    public string Cell(int record, int field)
    {
        if (record < 1 || record >= RecordCount) return record == 0 && RecordCount > 0 ? Column(field)[0] : "";
        if (HasColumn(field)) return Column(field)[record];
        lock (_windowLock)
        {
            const int Most = 256;
            if (_window is not { } window || record - 1 < window.From || record - 1 >= window.From + window.Rows.Count)
            {
                int from = (record - 1) / Most * Most;
                _window = window = (from, Rows(from, Most).Sheet.Window(0, Most));
            }
            var cells = window.Rows[record - 1 - window.From].Cells;
            return field < cells.Length ? cells[field] : "";
        }
    }

    /// <summary>What is known of a column and worth keeping with the file: the kinds of value it holds.</summary>
    internal ConcurrentDictionary<int, int> Kinds { get; } = new();
}
