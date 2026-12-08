using System.Collections.Concurrent;

namespace Soro;

/// <summary>
/// The cells of a column (DESIGN.md §11.7): for each row, a byte that says what it holds, and for what it holds, an
/// array of that kind, made the first time one is kept. A text is its string, a number its decimal (its unit and how it
/// is shown are in the byte), a day and a time of it a long, and empty, true and false the byte alone; what is not
/// one of those (an error, a row, a month, a length of time) the value itself. A cell is made into a value each time it
/// is read: the value dies young, where one kept for each cell lived on, and the collector copied every one of them.
/// <para>
/// Cells of different rows are written side by side (§11.6): what a cell holds is written before the byte that says
/// so, and an array is made once, by whoever comes first.
/// </para>
/// </summary>
internal sealed class CellStore
{
    // What a row holds.
    const byte None = 0, Busy = 1, Empty = 2, Text = 3, Day = 4, Time = 5, False = 6, True = 7, Other = 8, Number = 16;

    readonly byte[] _kinds;
    object?[]? _refs;        // a text's string; a value of another kind
    decimal[]? _numbers;
    long[]? _longs;          // a day's number; a time's ticks and kind

    public CellStore(int count) => _kinds = new byte[count];

    public static readonly CellStore Nothing = new(0);

    /// <summary>The cells of a column whose values are known all at once (the keys of a pivot's groups).</summary>
    public static CellStore Of(IReadOnlyList<Value> values)
    {
        var store = new CellStore(values.Count);
        for (int r = 0; r < values.Count; r++) store.Set(r, values[r]);
        return store;
    }

    public int Count => _kinds.Length;

    /// <summary>Whether the cell holds its value.</summary>
    public bool Has(int row) => Volatile.Read(ref _kinds[row]) > Busy;

    /// <summary>Whether the cell is being worked out (a formula that reads it reads itself).</summary>
    public bool IsBusy(int row) => Volatile.Read(ref _kinds[row]) == Busy;

    /// <summary>The value of the cell; null until it holds one.</summary>
    public Value? this[int row]
    {
        get
        {
            byte kind = Volatile.Read(ref _kinds[row]);
            return kind switch
            {
                None or Busy => null,
                Empty => EmptyValue.Instance,
                Text => new TextValue((string)_refs![row]!),
                Day => new DateValue(DateOnly.FromDayNumber((int)_longs![row])),
                Time => new DateTimeValue(new DateTime(_longs![row] & TicksMask, (DateTimeKind)((ulong)_longs[row] >> 62))),
                False => Falsehood,
                True => Truth,
                Other => (Value)_refs![row]!,
                _ => Shapes.Value(_numbers![row], kind - Number),
            };
        }
    }

    /// <summary>The error that started in the cell (not one read from another cell), if it holds one.</summary>
    public ErrorValue? FailedAt(int row) =>
        Volatile.Read(ref _kinds[row]) == Other && _refs![row] is ErrorValue { Propagated: false } failed ? failed : null;

    /// <summary>The cell is being worked out.</summary>
    public void Begin(int row) => Volatile.Write(ref _kinds[row], Busy);

    /// <summary>The cell was not worked out after all (given up, or not to be kept).</summary>
    public void Abandon(int row) => Volatile.Write(ref _kinds[row], None);

    public void Set(int row, Value v)
    {
        byte kind;
        switch (v)
        {
            case EmptyValue: kind = Empty; break;
            case TextValue t: Lane(ref _refs)[row] = t.S; kind = Text; break;
            case DateValue d: Lane(ref _longs)[row] = d.D.DayNumber; kind = Day; break;
            case DateTimeValue t: Lane(ref _longs)[row] = t.T.Ticks | (long)t.T.Kind << 62; kind = Time; break;
            case BoolValue b: kind = b.B ? True : False; break;
            case NumberValue n when Shapes.Of(n) is int shape:
                Lane(ref _numbers)[row] = n.N;
                kind = (byte)(Number + shape);
                break;
            default: Lane(ref _refs)[row] = v; kind = Other; break;
        }
        Volatile.Write(ref _kinds[row], kind);
    }

    /// <summary>The cells of <paramref name="count"/> rows of another store (of the version before), from its row <paramref name="from"/> to this one's <paramref name="to"/>.</summary>
    public void CopyFrom(CellStore other, int from, int to, int count)
    {
        if (other._refs != null) Array.Copy(other._refs, from, Lane(ref _refs), to, count);
        if (other._numbers != null) Array.Copy(other._numbers, from, Lane(ref _numbers), to, count);
        if (other._longs != null) Array.Copy(other._longs, from, Lane(ref _longs), to, count);
        Array.Copy(other._kinds, from, _kinds, to, count);
    }

    const long TicksMask = (1L << 62) - 1;
    static readonly BoolValue Truth = new(true), Falsehood = new(false);

    T[] Lane<T>(ref T[]? lane) => Volatile.Read(ref lane) ?? Interlocked.CompareExchange(ref lane, new T[_kinds.Length], null) ?? lane!;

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
