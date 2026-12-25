using System.Collections.Concurrent;

namespace Soro;

/// <summary>
/// The cells of a column (DESIGN.md §11.7): for each row, a byte that says what it holds, and for what it holds, an
/// array of that kind, made the first time one is kept. A text is its string, a number its decimal (its unit and how it
/// is shown are in the byte), a day and a time of it a long, and empty, true and false the byte alone; what is not
/// one of those (an error, a row, a month, a length of time) the value itself. A cell is made into a value each time it
/// is read: the value dies young, where one kept for each cell lived on, and the collector copied every one of them.
/// <para>
/// In blocks, one for each chunk of the files a table reads (DESIGN.md §11.8), else one: a version of the book takes
/// the block of a chunk that stayed as it is, from the version before, and makes only the others. A block taken is one
/// whose every cell is worked out, and nothing is written to it again.
/// </para>
/// <para>
/// Cells of different rows are written side by side (§11.6): what a cell holds is written before the byte that says
/// so, and an array is made once, by whoever comes first.
/// </para>
/// </summary>
internal sealed class CellStore
{
    // What a row holds.
    // (Empty of a row that is not there, and of what lies between a row and one that is not: what a formula left so is
    // read from its cell as it was calculated, and what is calculated of it is empty as in one formula. DESIGN.md §11.464.)
    const byte None = 0, Busy = 1, Empty = 2, Text = 3, Day = 4, Time = 5, False = 6, True = 7, Other = 8, NoRow = 9, NoStep = 10, Number = 16;

    /// <summary>
    /// How the rows of a table are cut into blocks: where each begins, and the count last; of a file's table, the chunk
    /// each is of. Of a version's table, for all its columns.
    /// </summary>
    internal sealed class Layout
    {
        // (For every so many rows, the block the first of them is in: a row is found from there in a step or two.)
        const int Shift = 9;
        readonly int[] _starts, _hint;
        Dictionary<ChunkCells, int>? _byChunk;

        Layout(int[] starts, ChunkCells[]? chunks)
        {
            _starts = starts;
            Chunks = chunks;
            int count = starts[^1];
            _hint = new int[(count >> Shift) + 1];
            for (int k = 0, b = 0; k < _hint.Length; k++)
            {
                while (b < starts.Length - 2 && (k << Shift) >= starts[b + 1]) b++;
                _hint[k] = b;
            }
        }

        public static Layout One(int count) => new([0, count], null);

        /// <summary>A block for each chunk of a file's table; one, when the chunks are not all its rows.</summary>
        public static Layout Of(List<Segment> segments, int count)
        {
            var starts = new int[segments.Count + 1];
            for (int i = 0; i < segments.Count; i++)
            {
                if (segments[i].FirstRow != (i == 0 ? 0 : starts[i - 1] + segments[i - 1].Cells.Rows.Length)) return One(count);
                starts[i] = segments[i].FirstRow;
            }
            starts[^1] = segments.Count == 0 ? 0 : segments[^1].FirstRow + segments[^1].Cells.Rows.Length;
            return starts[^1] == count ? new(starts, [.. segments.Select(s => s.Cells)]) : One(count);
        }

        public int Count => _starts[^1];
        public int Blocks => _starts.Length - 1;
        public int Start(int block) => _starts[block];
        public int End(int block) => _starts[block + 1];

        /// <summary>Of a file's table: the chunk each block is of.</summary>
        public ChunkCells[]? Chunks { get; }

        /// <summary>The block of a chunk; -1: none.</summary>
        public int BlockOf(ChunkCells chunk)
        {
            if (Chunks == null) return -1;
            var by = Volatile.Read(ref _byChunk);
            if (by == null)
            {
                by = new Dictionary<ChunkCells, int>(Chunks.Length, ReferenceEqualityComparer.Instance);
                for (int i = 0; i < Chunks.Length; i++) by.TryAdd(Chunks[i], i);
                Volatile.Write(ref _byChunk, by);
            }
            return by.GetValueOrDefault(chunk, -1);
        }

        public int Find(int row, out int at)
        {
            if (_starts.Length == 2) { at = row; return 0; }
            int b = _hint[row >> Shift];
            while (row >= _starts[b + 1]) b++;
            at = row - _starts[b];
            return b;
        }
    }

    // The cells of one block.
    sealed class Block(int count)
    {
        public readonly byte[] Kinds = new byte[count];
        public object?[]? Refs;         // a text's string; a value of another kind
        public decimal[]? Numbers;
        public long[]? Longs;           // a day's number; a time's ticks and kind
        public int[]? Failed;           // the rows (in it) that failed there, once every cell is worked out

        public bool Whole => !Kinds.AsSpan().ContainsAnyInRange(None, Busy);

        public T[] Lane<T>(ref T[]? lane) => Volatile.Read(ref lane) ?? Interlocked.CompareExchange(ref lane, new T[Kinds.Length], null) ?? lane!;
    }

    readonly Layout _layout;
    // (A block is made when a cell of it is first written: a store whose column is taken whole from the version before,
    // or whose blocks are, makes none of its own.)
    readonly Block?[] _blocks;

    public CellStore(int count) : this(Layout.One(count)) { }

    public CellStore(Layout layout)
    {
        _layout = layout;
        _blocks = new Block?[layout.Blocks];
    }

    public static readonly CellStore Nothing = new(0);

    /// <summary>The cells of a column whose values are known all at once (the keys of a pivot's groups).</summary>
    public static CellStore Of(IReadOnlyList<Value> values)
    {
        var store = new CellStore(values.Count);
        for (int r = 0; r < values.Count; r++) store.Set(r, values[r]);
        return store;
    }

    public int Count => _layout.Count;

    // What the cell of a row holds, and its block (none yet: it holds nothing).
    byte Kind(int row, out Block? block, out int at)
    {
        block = Volatile.Read(ref _blocks[_layout.Find(row, out at)]);
        return block == null ? None : Volatile.Read(ref block.Kinds[at]);
    }

    // The block of a row, to write in: made by whoever comes first.
    Block Writing(int row, out int at)
    {
        int b = _layout.Find(row, out at);
        return Volatile.Read(ref _blocks[b])
            ?? Interlocked.CompareExchange(ref _blocks[b], new Block(_layout.End(b) - _layout.Start(b)), null)
            ?? _blocks[b]!;
    }

    /// <summary>Whether the cell holds its value.</summary>
    public bool Has(int row) => Kind(row, out _, out _) > Busy;

    /// <summary>Whether the cell is being worked out (a formula that reads it reads itself).</summary>
    public bool IsBusy(int row) => Kind(row, out _, out _) == Busy;

    /// <summary>The value of the cell; null until it holds one.</summary>
    public Value? this[int row]
    {
        get
        {
            byte kind = Kind(row, out var block, out int at);
            if (kind <= Busy) return null;
            return kind switch
            {
                Empty => EmptyValue.Instance,
                NoRow => EmptyValue.NoRow,
                NoStep => EmptyValue.NoStep,
                Text => new TextValue((string)block!.Refs![at]!),
                Day => new DateValue(DateOnly.FromDayNumber((int)block!.Longs![at])),
                Time => new DateTimeValue(new DateTime(block!.Longs![at] & TicksMask, (DateTimeKind)((ulong)block.Longs[at] >> 62))),
                False => BoolValue.False,
                True => BoolValue.True,
                Other => (Value)block!.Refs![at]!,
                _ => Shapes.Value(block!.Numbers![at], kind - Number),
            };
        }
    }

    /// <summary>The error that started in the cell (not one read from another cell), if it holds one.</summary>
    public ErrorValue? FailedAt(int row) =>
        Kind(row, out var block, out int at) == Other && block!.Refs![at] is ErrorValue { Propagated: false } failed ? failed : null;

    /// <summary>The cell is being worked out.</summary>
    public void Begin(int row) => Volatile.Write(ref Writing(row, out int at).Kinds[at], Busy);

    /// <summary>The cell was not worked out after all (given up, or not to be kept).</summary>
    public void Abandon(int row)
    {
        if (Kind(row, out var block, out int at) != None) Volatile.Write(ref block!.Kinds[at], None);
    }

    public void Set(int row, Value v)
    {
        var block = Writing(row, out int at);
        byte kind;
        switch (v)
        {
            case EmptyValue e: kind = ReferenceEquals(e, EmptyValue.Instance) ? Empty : e == EmptyValue.NoStep ? NoStep : NoRow; break;
            case TextValue t: block.Lane(ref block.Refs)[at] = t.S; kind = Text; break;
            case DateValue d: block.Lane(ref block.Longs)[at] = d.D.DayNumber; kind = Day; break;
            case DateTimeValue t: block.Lane(ref block.Longs)[at] = t.T.Ticks | (long)t.T.Kind << 62; kind = Time; break;
            case BoolValue b: kind = b.B ? True : False; break;
            case NumberValue n when Shapes.Of(n) is int shape:
                block.Lane(ref block.Numbers)[at] = n.N;
                kind = (byte)(Number + shape);
                break;
            default: block.Lane(ref block.Refs)[at] = v; kind = Other; break;
        }
        Volatile.Write(ref block.Kinds[at], kind);
    }

    /// <summary>
    /// The cells of the chunks that stayed, from the store of the version before (of a file's table): the block of each
    /// that <paramref name="stays"/> says may be, when every cell of it is worked out there. Whether any was.
    /// </summary>
    public bool Take(CellStore before, Func<ChunkCells, bool> stays)
    {
        if (_layout.Chunks is not { } chunks) return false;
        for (int b = 0; b < chunks.Length; b++)
        {
            int was = before._layout.BlockOf(chunks[b]);
            if (was < 0 || before._blocks[was] is not { Whole: true } block || !stays(chunks[b])) continue;
            _blocks[b] = block;
            (_taken ??= new bool[_blocks.Length])[b] = true;
        }
        return _taken != null;
    }

    /// <summary>
    /// Once every cell is worked out (of a column made again, its formula changed): the block of each chunk whose cells
    /// came to what they were in the version before is that block itself (DESIGN.md §11.18). What read the block there
    /// reads the same block here, and is taken as it was. How many were.
    /// </summary>
    public int Backdate(CellStore before)
    {
        if (_layout.Chunks is not { } chunks) return 0;
        // (Side by side: the cells of 1.46 million rows compared on one thread were a tenth of a version.)
        var found = new Block?[chunks.Length];
        Parallel.For(0, chunks.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, b =>
        {
            if (_taken?[b] == true || Volatile.Read(ref _blocks[b]) is not { Whole: true } now) return;
            int was = before._layout.BlockOf(chunks[b]);
            if (was >= 0 && before._blocks[was] is { Whole: true } block && Same(now, block)) found[b] = block;
        });
        int same = 0;
        for (int b = 0; b < chunks.Length; b++)
        {
            if (found[b] is not { } block) continue;
            Volatile.Write(ref _blocks[b], block);
            (_taken ??= new bool[_blocks.Length])[b] = true;
            same++;
        }
        return same;
    }

    // Whether two blocks hold the same cells: the same kinds, and the same of each (a number with the same digits after the
    // point too: 1.0 is not shown as 1.00). A value of another kind is the same when it says it is.
    static bool Same(Block a, Block b)
    {
        if (!a.Kinds.AsSpan().SequenceEqual(b.Kinds)) return false;
        for (int i = 0; i < a.Kinds.Length; i++)
        {
            bool same = a.Kinds[i] switch
            {
                Text => string.Equals((string)a.Refs![i]!, (string)b.Refs![i]!, StringComparison.Ordinal),
                Other => Equals(a.Refs![i], b.Refs![i]),
                Day or Time => a.Longs![i] == b.Longs![i],
                >= Number => a.Numbers![i] == b.Numbers![i] && a.Numbers[i].Scale == b.Numbers[i].Scale,
                _ => true,
            };
            if (!same) return false;
        }
        return true;
    }

    /// <summary>The block of a chunk's cells (of a file's table), as a thing to tell one from another by; null: none.</summary>
    public object? BlockOf(ChunkCells chunk) => _layout.BlockOf(chunk) is >= 0 and var b ? Volatile.Read(ref _blocks[b]) : null;

    // Which blocks were taken from the version before (null: none).
    bool[]? _taken;

    /// <summary>Whether the cell of a row is of a block taken from the version before.</summary>
    public bool Taken(int row) => _taken?[_layout.Find(row, out _)] == true;

    /// <summary>The rows of the blocks not taken from the version before: those whose cells are to be worked out here.</summary>
    public IEnumerable<(int From, int To)> Made()
    {
        for (int b = 0; b < _blocks.Length; b++)
            if (_taken?[b] != true) yield return (_layout.Start(b), _layout.End(b));
    }

    /// <summary>The rows whose cells failed there (an error that started in them), in order.</summary>
    public int[] Failed()
    {
        var failed = new List<int>();
        for (int b = 0; b < _blocks.Length; b++)
        {
            // (A block not made holds no cell, so none that failed.)
            if (_blocks[b] is not { } block) continue;
            var of = block.Failed;
            if (of == null)
            {
                var list = new List<int>();
                for (int i = 0; i < block.Kinds.Length; i++)
                    if (Volatile.Read(ref block.Kinds[i]) == Other && block.Refs![i] is ErrorValue { Propagated: false }) list.Add(i);
                of = [.. list];
                // (Kept with the block once each of its cells is: a version that takes the block takes them too.)
                if (block.Whole) block.Failed = of;
            }
            int start = _layout.Start(b);
            foreach (int i in of) failed.Add(start + i);
        }
        return [.. failed];
    }

    const long TicksMask = (1L << 62) - 1;

    // A number's unit and how it is shown, by a number of the process (so that the cells of one version are those of
    // the next as they are). (Units are few; past so many, a number is kept as the value it is.)
    static class Shapes
    {
        const int Most = 256 - Number;
        static readonly ConcurrentDictionary<(Unit Unit, bool Percent, bool Plain), int> Numbered = new() { [(Unit.None, false, false)] = 0 };
        static (Unit Unit, bool Percent, bool Plain)[] _all = [(Unit.None, false, false)];
        static readonly Lock Adding = new();

        public static int? Of(NumberValue n)
        {
            if (ReferenceEquals(n.Unit, Unit.None) && !n.Percent && !n.Plain) return 0;
            var shape = (n.Unit, n.Percent, n.Plain);
            if (Numbered.TryGetValue(shape, out int known)) return known;
            lock (Adding)
            {
                if (Numbered.TryGetValue(shape, out known)) return known;
                if (_all.Length >= Most) return null;
                Volatile.Write(ref _all, [.. _all, shape]);
                Numbered[shape] = _all.Length - 1;
                return _all.Length - 1;
            }
        }

        public static NumberValue Value(decimal n, int shape)
        {
            var (unit, percent, plain) = Volatile.Read(ref _all)[shape];
            return new NumberValue(n, unit, percent, plain);
        }
    }
}
