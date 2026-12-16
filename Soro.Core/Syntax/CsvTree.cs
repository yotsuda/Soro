using System.Text;

namespace Soro.Syntax;

/// <summary>
/// One record of a CSV file: its text exactly as written, line break included. It is immutable and
/// knows nothing of where it stands in the file, so a tree made after an edit holds the very same
/// record for every line the edit did not touch (the green node of a red-green tree).
/// </summary>
public sealed class GreenRecord
{
    (int Start, int End)[]? _spans;

    internal GreenRecord(string text, int newlines, int fieldCount, char delimiter = ',')
    {
        Delimiter = delimiter;
        Text = text;
        Newlines = newlines;
        FieldCount = fieldCount;
    }

    /// <summary>The record as written, with its line break (the last record of a file may have none).</summary>
    public string Text { get; }

    /// <summary>Line breaks in <see cref="Text"/>: 1, more when a quoted field runs over lines, 0 for a last record without one.</summary>
    public int Newlines { get; }

    public int FieldCount { get; }

    /// <summary>What stands between two fields: a comma, or a tab, a semicolon, a bar.</summary>
    public char Delimiter { get; }

    /// <summary>The length of the record without its line break.</summary>
    public int ContentLength => Text.Length - (Text.EndsWith("\r\n", StringComparison.Ordinal) ? 2 : Text.EndsWith('\n') ? 1 : 0);

    /// <summary>A line with nothing on it.</summary>
    public bool IsBlank => ContentLength == 0;

    /// <summary>Where each field stands in <see cref="Text"/>, quotes included; found the first time it is asked for.</summary>
    public (int Start, int End) Span(int field)
    {
        _spans ??= CsvTree.Spans(Text, ContentLength, FieldCount, Delimiter);
        return field < _spans.Length ? _spans[field] : (ContentLength, ContentLength);
    }

    /// <summary>The value of a field: without its quotes, "" read as ". A field the record does not have is empty.</summary>
    public string Field(int field)
    {
        var (start, end) = Span(field);
        if (end - start >= 2 && Text[start] == '"' && Text[end - 1] == '"')
            return Text[(start + 1)..(end - 1)].Replace("\"\"", "\"");
        return Text[start..end];
    }
}

/// <summary>
/// A CSV file as a list of records, built to be changed: <see cref="WithChange"/> reads again only
/// the records an edit touches and shares all the others with the tree before, so a keystroke in a
/// file of a million lines costs about as much as in a file of ten.
///
/// A quote opens a quoted field only at the start of a field; inside one, "" is a quote and a
/// single " closes it. A quote anywhere else is a plain character, so a stray one does not swallow
/// the rest of the file. A blank line is a record with no fields' worth of text: it is in the file,
/// so it is in the tree.
/// </summary>
public sealed class CsvTree
{
    const int ChunkSize = 1024;

    readonly GreenRecord[][] _chunks;
    readonly int[] _recordsBefore;   // records in the chunks before each chunk
    readonly int[] _linesBefore;     // line breaks in the chunks before each chunk

    // The line breaks in a chunk, counted once: a chunk never changes, and most of a new tree's chunks are old ones.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GreenRecord[], object> ChunkLines = new();

    // Making a tree costs the number of chunks (a thousandth of the records), not the number of records.
    CsvTree(GreenRecord[][] chunks, char delimiter)
    {
        Delimiter = delimiter;
        _chunks = chunks;
        _recordsBefore = new int[chunks.Length + 1];
        _linesBefore = new int[chunks.Length + 1];
        for (int i = 0; i < chunks.Length; i++)
        {
            int lines = (int)ChunkLines.GetValue(chunks[i], static chunk =>
            {
                int n = 0;
                foreach (var r in chunk) n += r.Newlines;
                return n;
            });
            _recordsBefore[i + 1] = _recordsBefore[i] + chunks[i].Length;
            _linesBefore[i + 1] = _linesBefore[i] + lines;
        }
    }

    /// <summary>What stands between two fields of a record.</summary>
    public char Delimiter { get; }

    /// <summary>A tree of records made elsewhere (the outline of a large file, whose text stays on the disk).</summary>
    internal static CsvTree Of(List<GreenRecord> records, char delimiter) => new(Chunk(records), delimiter);

    /// <summary>A record that stands for one on the disk: its fields are there to be counted, and empty.</summary>
    internal static GreenRecord Outline(string text, int newlines, int fields, char delimiter) => new(text, newlines, fields, delimiter);

    public static CsvTree Parse(string text, char delimiter = ',')
    {
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        return new CsvTree(Chunk(Lex(text, delimiter, out _)), delimiter);
    }

    // As much of a text as tells what stands between its fields (what CsvFile reads of a file's start for it).
    const int Sample = 1 << 18;

    /// <summary>
    /// The tree of a text as a file of that ending is read from the disk: what stands between its fields is told by its
    /// first lines (<see cref="CsvFile.DelimiterOf"/>). For a file open in an editor: it is the same table open or
    /// closed. (Read with a comma whatever it was parted by, a file of semicolons came to one column in the book the
    /// moment it was opened in an editor. Random edits, number 234; DESIGN.md §11.270.)
    /// </summary>
    public static CsvTree Read(string text, string extension = "")
    {
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        return Parse(text, CsvFile.DelimiterOf(text.Length > Sample ? text[..Sample] : text, extension));
    }

    /// <summary>
    /// After a change (<see cref="WithChange"/>): this tree, or, when its first lines now tell another sign between the
    /// fields, the tree of the same text read by that one, as the file written so is read.
    /// </summary>
    public CsvTree Reread(string extension = "")
    {
        var head = new System.Text.StringBuilder();
        int lines = 0;
        foreach (var record in From(0))
        {
            head.Append(record.Text);
            lines += Math.Max(record.Newlines, 1);
            if (lines > 200 || head.Length >= Sample) break;
        }
        if (head.Length > Sample) head.Length = Sample;
        char told = CsvFile.DelimiterOf(head.ToString(), extension);
        return told == Delimiter ? this : Parse(Text, told);
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GreenRecord[], object> ChunkFields = new();
    int _maxFields = -1;

    /// <summary>The most fields any record has: the number of columns a grid needs. Counted chunk by chunk, each chunk once.</summary>
    public int MaxFieldCount
    {
        get
        {
            if (_maxFields >= 0) return _maxFields;
            int max = 0;
            foreach (var chunk in _chunks)
                max = Math.Max(max, (int)ChunkFields.GetValue(chunk, static c => c.Length == 0 ? 0 : c.Max(r => r.IsBlank ? 0 : r.FieldCount)));
            return _maxFields = max;
        }
    }

    /// <summary>The positions of the records with more fields than a number, in order: chunks that have none are passed over whole.</summary>
    public IEnumerable<int> RecordsWiderThan(int fields)
    {
        _ = MaxFieldCount;      // counts each chunk once
        for (int c = 0; c < _chunks.Length; c++)
        {
            if (!ChunkFields.TryGetValue(_chunks[c], out var max) || (int)max <= fields) continue;
            for (int i = 0; i < _chunks[c].Length; i++)
                if (!_chunks[c][i].IsBlank && _chunks[c][i].FieldCount > fields) yield return _recordsBefore[c] + i;
        }
    }

    /// <summary>The records in the pieces the tree keeps them in. A piece is the same array in every tree an edit did not touch it in.</summary>
    internal IReadOnlyList<GreenRecord[]> Chunks => _chunks;

    public int RecordCount => _recordsBefore[^1];

    /// <summary>Line breaks in the whole file.</summary>
    public int Newlines => _linesBefore[^1];

    public GreenRecord this[int record]
    {
        get
        {
            int c = ChunkOf(_recordsBefore, record);
            return _chunks[c][record - _recordsBefore[c]];
        }
    }

    /// <summary>The records from one position on, without looking each up from the top.</summary>
    public IEnumerable<GreenRecord> From(int record)
    {
        if (record >= RecordCount) yield break;
        int c = ChunkOf(_recordsBefore, record);
        for (int i = record - _recordsBefore[c]; c < _chunks.Length; c++, i = 0)
            for (; i < _chunks[c].Length; i++) yield return _chunks[c][i];
    }

    /// <summary>The line (from 0) a record starts on.</summary>
    public int LineOf(int record)
    {
        if (record >= RecordCount) return Newlines;
        int c = ChunkOf(_recordsBefore, record);
        int line = _linesBefore[c];
        for (int i = 0; i < record - _recordsBefore[c]; i++) line += _chunks[c][i].Newlines;
        return line;
    }

    // Whether the last record has not ended: no line break at its end, or a quote in it that is not closed. Found once.
    int _lastOpen = -1;
    bool LastIsOpen
    {
        get
        {
            if (_lastOpen < 0)
            {
                Lex(this[RecordCount - 1].Text, Delimiter, out bool closed);
                _lastOpen = closed ? 0 : 1;
            }
            return _lastOpen > 0;
        }
    }

    /// <summary>The record a line (from 0) belongs to, and the line that record starts on. Past the last record: <see cref="RecordCount"/>.</summary>
    public (int Record, int StartLine) RecordAtLine(int line)
    {
        if (line >= Newlines)
        {
            // The last record may have no line break: the line after the last break is its line. Or a quote of it is not
            // closed, and what is typed after its last line break is still of it (a row typed after a file that ends in an
            // open quote was a row of its own, where the file read anew takes it into the quote).
            if (RecordCount > 0 && line == Newlines && LastIsOpen) return (RecordCount - 1, Newlines - this[RecordCount - 1].Newlines);
            return (RecordCount, Newlines);
        }
        int c = ChunkOf(_linesBefore, line);
        int start = _linesBefore[c];
        for (int i = 0; i < _chunks[c].Length; i++)
        {
            int next = start + _chunks[c][i].Newlines;
            if (line < next) return (_recordsBefore[c] + i, start);
            start = next;
        }
        return (RecordCount, Newlines);
    }

    // The last chunk whose count before it is not past the position.
    static int ChunkOf(int[] before, int position)
    {
        int lo = 0, hi = before.Length - 2;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (before[mid] <= position) lo = mid; else hi = mid - 1;
        }
        return Math.Max(lo, 0);
    }

    /// <summary>The whole text. It costs the size of the file: for tests and for readers that want it all.</summary>
    public string Text
    {
        get
        {
            var sb = new StringBuilder();
            foreach (var chunk in _chunks)
                foreach (var r in chunk) sb.Append(r.Text);
            return sb.ToString();
        }
    }

    // ---- changing ----

    /// <summary>
    /// The tree after the text from one position to another (lines and UTF-16 characters from 0, as
    /// an editor counts them) is replaced by <paramref name="text"/>. Records before the change and
    /// after it are the same objects as in this tree.
    /// </summary>
    public CsvTree WithChange(int startLine, int startCharacter, int endLine, int endCharacter, string text)
    {
        var (first, firstOffset) = Position(startLine, startCharacter);
        var (last, lastOffset) = Position(endLine, endCharacter);
        if (last < first || (last == first && lastOffset < firstOffset)) (last, lastOffset) = (first, firstOffset);

        var buffer = new StringBuilder();
        if (first < RecordCount) buffer.Append(this[first].Text, 0, firstOffset);
        buffer.Append(text);
        int next = last;                                    // the first old record not yet in the buffer
        if (last < RecordCount)
        {
            buffer.Append(this[last].Text, lastOffset, this[last].Text.Length - lastOffset);
            next = last + 1;
        }

        // Read records from the buffer. One that ends exactly where the buffer ends, with its line
        // break, ends where an old record ended: from there on the old records read as before, and
        // are kept. One that is still open at the end of the buffer (a quote not yet closed) takes
        // in more old records, twice as many each time, until it closes or the file ends.
        List<GreenRecord> fresh;
        for (int take = 1; ; take *= 2)
        {
            fresh = Lex(buffer.ToString(), Delimiter, out bool closed);
            if (closed || next >= RecordCount) break;
            foreach (var r in From(next).Take(take)) buffer.Append(r.Text);
            next = Math.Min(next + take, RecordCount);
        }

        return Splice(Math.Min(first, RecordCount), next - Math.Min(first, RecordCount), fresh);
    }

    // The record a position is in and how far into the record's text it is.
    (int Record, int Offset) Position(int line, int character)
    {
        var (record, startLine) = RecordAtLine(Math.Max(line, 0));
        if (record >= RecordCount) return (RecordCount, 0);
        var text = this[record].Text;
        int offset = 0;
        for (int l = startLine; l < line; l++) offset = text.IndexOf('\n', offset) + 1;
        int end = text.IndexOf('\n', offset);
        if (end < 0) end = text.Length;
        else if (end > offset && text[end - 1] == '\r') end--;
        return (record, Math.Min(offset + Math.Max(character, 0), end));
    }

    CsvTree Splice(int start, int remove, List<GreenRecord> insert)
    {
        if (_chunks.Length == 0) return new CsvTree(Chunk(insert), Delimiter);
        int firstChunk = start >= RecordCount ? _chunks.Length - 1 : ChunkOf(_recordsBefore, start);
        int end = start + remove;
        int lastChunk = end >= RecordCount ? _chunks.Length - 1 : ChunkOf(_recordsBefore, Math.Max(end - 1, start));
        lastChunk = Math.Max(lastChunk, firstChunk);

        // The chunks the change falls in become new chunks; all the others are shared as they are.
        var middle = new List<GreenRecord>();
        middle.AddRange(_chunks[firstChunk][..(start - _recordsBefore[firstChunk])]);
        middle.AddRange(insert);
        middle.AddRange(_chunks[lastChunk][(end - _recordsBefore[lastChunk])..]);

        // What is left of a chunk after a large deletion joins its neighbor, so chunks do not crumble.
        if (middle.Count < ChunkSize / 4 && lastChunk + 1 < _chunks.Length) middle.AddRange(_chunks[++lastChunk]);
        else if (middle.Count < ChunkSize / 4 && firstChunk > 0) middle.InsertRange(0, _chunks[--firstChunk]);

        var chunks = new List<GreenRecord[]>(_chunks.Length + 2);
        chunks.AddRange(_chunks[..firstChunk]);
        chunks.AddRange(Chunk(middle));
        chunks.AddRange(_chunks[(lastChunk + 1)..]);
        return new CsvTree([.. chunks], Delimiter);
    }

    // In pieces of even size, none over twice ChunkSize: a record added to a full chunk grows it, and only a doubled chunk splits.
    static GreenRecord[][] Chunk(List<GreenRecord> records)
    {
        if (records.Count == 0) return [];
        if (records.Count <= 2 * ChunkSize) return [[.. records]];
        int pieces = (records.Count + ChunkSize - 1) / ChunkSize;
        var chunks = new GreenRecord[pieces][];
        for (int p = 0; p < pieces; p++)
        {
            int from = (int)((long)records.Count * p / pieces), to = (int)((long)records.Count * (p + 1) / pieces);
            chunks[p] = records.GetRange(from, to - from).ToArray();
        }
        return chunks;
    }

    // ---- reading ----

    // The records of a text. `closed`: the last one ended with its line break (or the text is empty),
    // so whatever follows it starts a record of its own.
    static List<GreenRecord> Lex(string s, char delimiter, out bool closed)
    {
        var records = new List<GreenRecord>();
        int start = 0, fields = 1, newlines = 0;
        bool quoted = false, fieldStart = true;
        closed = true;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (quoted)
            {
                if (c == '\n') newlines++;
                else if (c == '"')
                {
                    if (i + 1 < s.Length && s[i + 1] == '"') i++;
                    else quoted = false;
                }
                continue;
            }
            if (c == '\n')
            {
                records.Add(new GreenRecord(s[start..(i + 1)], newlines + 1, fields, delimiter));
                start = i + 1;
                fields = 1;
                newlines = 0;
                fieldStart = true;
            }
            else if (c == delimiter) { fields++; fieldStart = true; }
            else if (c == '"' && fieldStart) { quoted = true; fieldStart = false; }
            else if (c != '\r') fieldStart = false;
        }
        if (start < s.Length)
        {
            records.Add(new GreenRecord(s[start..], newlines, fields, delimiter));
            closed = false;
        }
        return records;
    }

    // Where the fields of a record stand, by the same rules as Lex.
    internal static (int Start, int End)[] Spans(string s, int length, int count, char delimiter)
    {
        var spans = new (int, int)[count];
        int field = 0, start = 0;
        bool quoted = false, fieldStart = true;
        for (int i = 0; i < length; i++)
        {
            char c = s[i];
            if (quoted)
            {
                if (c != '"') continue;
                if (i + 1 < length && s[i + 1] == '"') i++;
                else quoted = false;
            }
            else if (c == delimiter)
            {
                if (field < count) spans[field] = (start, i);
                field++;
                start = i + 1;
                fieldStart = true;
            }
            else if (c == '"' && fieldStart) { quoted = true; fieldStart = false; }
            else fieldStart = false;
        }
        if (field < count) spans[field] = (start, length);
        return spans;
    }
}
