using Soro.Syntax;

namespace Soro;

/// <summary>
/// A piece of what a book calculates (DESIGN.md §11.3): the rows of a table, the cells of one of its columns, a value, the
/// index of a table's keys, a check, the totals of a table, what a text quotes. It is made of some of the book's
/// statements (its green) and of the other units it reads, which it notes as it reads them. A book is given the version
/// before it; a unit of that version that has the same green, and every one of whose reads is, in this version, the very
/// unit it read, is this version's unit too: what it came to and what it said are taken as they are.
/// </summary>
internal sealed class Calc(object key, object green)
{
    /// <summary>Which unit of the book it is, in every version: a record of names (a table's and a column's).</summary>
    public object Key => key;

    /// <summary>What of the book's text it is made from, compared with <see cref="object.Equals(object?)"/>.</summary>
    public object Green => green;

    /// <summary>
    /// The units it read, each once: with true when it read them only at its own row (a cell of a column reading cells of
    /// its row). A column of a table that reads files, whose reads are all of its row, keeps its cells for the chunks of
    /// the files that stayed, when it cannot be kept whole.
    /// </summary>
    public readonly Dictionary<Calc, bool> Reads = [];

    /// <summary>
    /// Of a part of a calculation kept (Workbook.Remember): how it is made, when it was made while a column of times
    /// was being found and met what is so only meanwhile. It is made again when next asked for. Null: as it is.
    /// </summary>
    public Func<object?>? Again;

    /// <summary>What it said as it was made, each at its statement: said again when it is taken.</summary>
    public readonly List<(Statement? At, int Inner, Diagnostic Said)> Said = [];

    /// <summary>What it came to.</summary>
    public object? Made;

    /// <summary>Made to the end (the cells of a column: all of them). A unit given up halfway is not taken.</summary>
    public bool Done;

    /// <summary>It read something no unit stands for (a table of no name, made to look at another): it is not taken again.</summary>
    public bool Loose;

    /// <summary>
    /// It read which line of its file a row of a file's table stands on, at its own row (`line()`): its rows' lines, not
    /// only the rows. Its cells of a chunk that stayed are those of the version before only where the chunk starts on the
    /// same line of the same file (DESIGN.md §11.21).
    /// </summary>
    public bool Lines;

    /// <summary>
    /// The columns of a file's table whose cells it read at its own rows (DESIGN.md §11.9), each with the unit of the
    /// column read: not among its reads, as another version makes their units again while the blocks of their cells
    /// stay. Of the cells of a column, which block each of its blocks read is that of the same chunk in the column read
    /// (of whichever version it is taken from, DESIGN.md §11.41). Of what is known of a chunk, until it is made: then
    /// <see cref="BlocksRead"/>. Null: none.
    /// </summary>
    public List<(CellsKey Column, Calc Unit)>? CellsRead;

    /// <summary>
    /// Of what is known of a chunk, once it is made: the block of the chunk's cells of each column it read at its rows.
    /// (Not the units of the columns: the chunk's unit is kept over versions, and so would their cells be.) Null: none.
    /// </summary>
    public List<(CellsKey Column, object Block)>? BlocksRead;

    /// <summary>
    /// Of the cells of a column of a file's table: what is known of a chunk (its unit) that they read at their rows there,
    /// by the chunk (DESIGN.md §11.49). Not the kind: another chunk changes that. Null: none.
    /// </summary>
    public Dictionary<ChunkCells, List<(ChunkKey Key, Calc Unit)>>? ChunksRead;

    /// <summary>
    /// Of the cells of a column of a file's table: what came to the rows of a chunk from outside it, by the chunk, each with
    /// what it is (what of a window over the chunks); told again in another version and compared as a value (§11.49).
    /// </summary>
    public Dictionary<ChunkCells, List<(object What, Value Value)>>? Carried;

    public void ReadChunk(ChunkCells chunk, ChunkKey key, Calc unit)
    {
        ChunksRead ??= new(ReferenceEqualityComparer.Instance);
        if (!ChunksRead.TryGetValue(chunk, out var read)) ChunksRead[chunk] = read = [];
        foreach (var (known, _) in read) if (known.Equals(key)) return;
        read.Add((key, unit));
    }

    /// <summary>
    /// Of the cells of a column of a file's table: what each window took at the first of its rows of a chunk, for the
    /// others there (Workbook.WindowTook, DESIGN.md §11.59). Null: none.
    /// </summary>
    public object? Windows;

    public void Carry(ChunkCells chunk, object what, Value value)
    {
        Carried ??= new(ReferenceEqualityComparer.Instance);
        if (!Carried.TryGetValue(chunk, out var carried)) Carried[chunk] = carried = [];
        foreach (var (known, _) in carried) if (known.Equals(what)) return;
        carried.Add((what, value));
    }

    // (Read cell after cell: a column is one unit in a version, so one key, told by being the same one.)
    public void ReadCells(CellsKey column, Calc unit)
    {
        CellsRead ??= [];
        foreach (var (known, _) in CellsRead) if (ReferenceEquals(known, column)) return;
        CellsRead.Add((column, unit));
    }

    // What it found of the book's names, the last few times (see Workbook.Missed): asked for every cell of a column, of
    // the same few names. Each by being the same table and the same text of a name.
    object?[]? _found;
    int _foundNext;

    public bool Found(object scope, string name)
    {
        if (_found is not { } found) return false;
        for (int i = 0; i < found.Length; i += 2)
            if (ReferenceEquals(found[i], scope) && ReferenceEquals(found[i + 1], name)) return true;
        return false;
    }

    public void Find(object scope, string name)
    {
        var found = _found ??= new object?[8];
        (found[_foundNext], found[_foundNext + 1]) = (scope, name);
        _foundNext = (_foundNext + 2) % found.Length;
    }

    // What was found of the names a formula reads, before it is worked out (Workbook.WrongName), the last few: asked
    // for every cell of a column, of the same formula. By the formula's root and where it stands; with what the names
    // were looked up among noted to this unit when it was found.
    (object Root, object? Table, object? Group, bool Pivot, ErrorValue? Wrong)[]? _names;
    int _namesNext;

    public bool Named(object root, object? table, object? group, bool pivot, out ErrorValue? wrong)
    {
        if (_names is { } names)
            foreach (var n in names)
                if (ReferenceEquals(n.Root, root) && ReferenceEquals(n.Table, table) && ReferenceEquals(n.Group, group) && n.Pivot == pivot) { wrong = n.Wrong; return true; }
        wrong = null;
        return false;
    }

    public void Name(object root, object? table, object? group, bool pivot, ErrorValue? wrong)
    {
        var names = _names ??= new (object, object?, object?, bool, ErrorValue?)[4];
        names[_namesNext] = (root, table, group, pivot, wrong);
        _namesNext = (_namesNext + 1) % names.Length;
    }

    Calc? _last;
    bool _lastRow;

    public void Read(Calc unit, bool row)
    {
        if (ReferenceEquals(unit, this) || ReferenceEquals(unit, _last) && (row || !_lastRow)) return;
        (_last, _lastRow) = (unit, row);
        if (Reads.TryGetValue(unit, out bool only)) { if (only && !row) Reads[unit] = false; }
        else Reads[unit] = row;
    }

    public override string ToString() => $"{key}";
}

/// <summary>Which unit: the cells of a column of a table (by the table's key: its name, or the name of a table of its own the book makes).</summary>
internal sealed record CellsKey(string Table, string Column)
{
    // (Looked up for each block of cells a chunk's unit read, when the units of a kind are carried: worked out once.)
    readonly int _hash = HashCode.Combine(Table, Column);

    public override int GetHashCode() => _hash;

    public bool Equals(CellsKey? other) => ReferenceEquals(this, other) || other is not null && _hash == other._hash && Table == other.Table && Column == other.Column;
}

/// <summary>Which unit: the rows of a table.</summary>
internal sealed record RowsKey(string Table);

/// <summary>Which unit: a `value`.</summary>
internal sealed record ValueKey(string Name);

/// <summary>Which unit: the index of a table's rows by their keys.</summary>
internal sealed record IndexKey(string Table);

/// <summary>Which unit: one nothing reads (a check, a table's totals, what a text quotes).</summary>
internal sealed record LeafKey(string Kind, object Of, string? Table = null);

/// <summary>
/// Which unit: what is known of one chunk of a file's table (DESIGN.md §11.5), <see cref="What"/> a value that says what
/// (the keys of its rows, a column added up, …). The chunk is the same one as long as it stays in the file's tree.
/// </summary>
internal sealed record ChunkKey(string Table, object What, ChunkCells Chunk)
{
    // (Looked up tens of thousands of times a version, by a `what` of several texts: its hash is worked out once.)
    readonly int _hash = HashCode.Combine(Table, What, Chunk);

    // (The kind it is of, by which the chunks of one kind are held together: its hash worked out once too.)
    readonly KindKey _kind = new(Table, What);

    internal KindKey Kind => _kind;

    public override int GetHashCode() => _hash;

    public bool Equals(ChunkKey? other) =>
        ReferenceEquals(this, other) || other is not null && _hash == other._hash && ReferenceEquals(Chunk, other.Chunk)
        && Table == other.Table && Equals(What, other.What);
}

/// <summary>
/// Which unit: what is known of all the chunks of a file's table of one kind (DESIGN.md §11.19), as what reads them
/// together (a pivot, a table of the rows a condition keeps, a quote) reads it: the same when the kind was taken whole.
/// </summary>
internal sealed record KindKey(string Table, object What)
{
    readonly int _hash = HashCode.Combine(Table, What);

    public override int GetHashCode() => _hash;

    public bool Equals(KindKey? other) =>
        ReferenceEquals(this, other) || other is not null && _hash == other._hash && Table == other.Table && Equals(What, other.What);
}

/// <summary>
/// Which unit: something a unit found of the book as it was made that none of the units it read says. That a table has
/// no column of a name (so the name was a value's, a table's, or nobody's); that the book has no value, or no table, of
/// a name; which columns a table has, shows, or is keyed by; which tables and values the book has (a finding lists
/// them). It is read as any unit is, and is this version's for as long as what it says still holds
/// (<see cref="Workbook.Holds"/>): a name that comes to be a column's makes what looked for it, and found a value or
/// nothing, be made again. (A column that used a name nothing had said "unknown name" after a value of that name was
/// written; a formula typed halfway and finished left "unknown name" on every column that read its column.)
/// </summary>
internal sealed class FactKey
{
    public const string NoColumn = "no column", HasColumn = "has column", NoTable = "no table", NoValue = "no value", HasTable = "has table", HasValue = "has value", NoFit = "no fit", HasFit = "has fit", MadeFirst = "made first",
        Columns = "columns", Shown = "shown", Keys = "keys", Tables = "tables", Values = "values", Calendar = "calendar", UnitsSaid = "units", Times = "times", Pair = "pair", MadeOf = "made of", Made = "made", FileNames = "file names", Clock = "clock";

    public FactKey(string kind, string of, string said)
    {
        (Kind, Of, Said) = (kind, of, said);
        Unit = new Calc(this, "") { Done = true };
    }

    /// <summary>What kind of thing was found, of which table (by its key; "" of the book), and what: a name, or names.</summary>
    public string Kind { get; }
    public string Of { get; }
    public string Said { get; }

    /// <summary>The unit that stands for it among what a unit read.</summary>
    public Calc Unit { get; }

    public override string ToString() => $"{Kind} {Of}: {Said.Replace('\u001f', ',')}";
}

/// <summary>A green of several parts, the same when each part is (<see cref="object.Equals(object?, object?)"/>; a statement or a declaration by being the same one).</summary>
internal sealed class Green(params object?[] parts) : IEquatable<Green>
{
    public bool Equals(Green? other)
    {
        if (other == null || other.Parts.Length != parts.Length) return false;
        for (int i = 0; i < parts.Length; i++) if (!Equals(parts[i], other.Parts[i])) return false;
        return true;
    }

    public object?[] Parts => parts;
    public override bool Equals(object? obj) => Equals(obj as Green);
    public override int GetHashCode() => parts.Length;
}

public sealed partial class Workbook
{
    // ---- the units of a version of the book (DESIGN.md §11.3) ----

    // Those of the version before, by their keys (until this one is made; what a text quotes looks there later too): and
    // of each, after it, those of the versions before that one handed on (given up, or not shown), newest first. Which
    // is this version's is told where it is taken, by what it is made of and what it read (DESIGN.md §11.41).
    IReadOnlyDictionary<object, Calc[]>? _before;
    // Of the version before: its own units, until this one is made; then those of them this one did not take (made again,
    // or none of its key): handed on to the next with this one's, one version further. A line changed and changed back
    // takes what it was, after the book between was shown (DESIGN.md §11.42). Its kinds of chunks the same.
    IReadOnlyDictionary<object, Calc>? _replaced;
    IReadOnlyDictionary<KindKey, ChunkKind>? _kindsReplaced;
    readonly Dictionary<object, Calc> _units = [];
    // Whether a quote, the marked rows of a table or a look was asked of this version (under _units' lock): a version
    // shown. What it held of the one before and did not ask for then is let go; that of a version never shown is
    // handed on to the next (DESIGN.md §11.32, §11.34).
    bool _asked;

    // Of a unit being looked at: what it reads is not looked at as it (a unit that reads itself, by a way round, is made anew).
    static readonly Calc Settling = new("settling", "");

    // The unit being made, and for the cells of a column, the table and the row: what is read is noted to it. It is of
    // the thread that makes it (a book is read by several at once once it is made, and what a text quotes is made then:
    // what another reads meanwhile is none of its reads), and of this book (another may be made on the thread meanwhile).
    [ThreadStatic] static Workbook? t_book;
    [ThreadStatic] static Calc? t_unit;
    [ThreadStatic] static TableData? t_table;
    [ThreadStatic] static int t_row;

    Calc? _making => ReferenceEquals(t_book, this) ? t_unit : null;
    TableData? _makingTable => ReferenceEquals(t_book, this) ? t_table : null;
    int _makingRow => t_row;

    readonly record struct Making(Workbook? Book, Calc? Calc, TableData? Table, int Row);

    Making Enter(Calc unit, TableData? table, int row)
    {
        var before = new Making(t_book, t_unit, t_table, t_row);
        if (t_beside is { } beside) unit = beside.For(unit);
        (t_book, t_unit, t_table, t_row) = (this, unit, table, row);
        return before;
    }

    static void Leave(Making before) => (t_book, t_unit, t_table, t_row) = (before.Book, before.Calc, before.Table, before.Row);

    // ---- the cells of a column worked out side by side (DESIGN.md §11.6) ----

    // Of a thread that works out cells of a column beside others: the table and the row it may work out cells of, and
    // for each unit it notes reads to, a stand-in of its own (the record of a unit's reads is not written by two at
    // once). The stand-ins' reads are put into the units when the threads are done.
    sealed class Beside(TableData table)
    {
        public TableData Table => table;
        public int Row = -1;
        public readonly Dictionary<Calc, Calc> StandIns = new(ReferenceEqualityComparer.Instance);

        public Calc For(Calc unit)
        {
            if (!StandIns.TryGetValue(unit, out var stand)) StandIns[unit] = stand = new Calc(unit.Key, unit.Green);
            return stand;
        }
    }

    [ThreadStatic] static Beside? t_beside;

    // What a cell worked out beside others may not do: make a unit, or settle one, or say something (in the order the
    // threads come to it), or work out a cell of another row. The cell is given up there, and worked out after, alone.
    sealed class NotBeside(string what) : Exception(what);

    static void Alone(string what)
    {
        if (t_beside != null) throw new NotBeside(what);
    }

    // The tables of the calculation by their keys: those of the book by their names, and those it makes of its own
    // (a source of a table of several, the rows a pivot's `where` keeps, a table between) by names of their own.
    readonly Dictionary<string, TableData> _keyed = [];

    void Keyed(TableData t, string key)
    {
        t.Key = key;
        t.Book = this;
        _keyed[key] = t;
    }

    /// <summary>The unit made now, or taken from the version before: noted as read by the one being made.</summary>
    void Note(Calc? unit, bool row = false)
    {
        if (_making is not { } making) return;
        if (unit == null || ReferenceEquals(unit, Settling)) making.Loose = true;
        else making.Read(unit, row);
    }

    // A cell read: its column's unit, at the row being made or not.
    void Note(TableData t, int row, Column c)
    {
        if (_making is not { } making) return;
        bool own = ReferenceEquals(t, _makingTable) && row == _makingRow;
        // (Another row of the same chunk of a file's table: its cells are of the same block, which is what is compared.
        // A window over the chunks reads there what comes next: DESIGN.md §11.49.)
        bool chunk = !own && row >= 0 && _makingRow >= 0 && ReferenceEquals(t, _makingTable) && t.Segments.Count > 0 && SameChunk(t, row, _makingRow);
        // (A column linked to its source's keeps no cells: what is read is the source's column, at the row the rows of
        // each table between say. At the reader's own row when this is: they are its rows, wherever they stand there.)
        for (; IsThrough(c) && t.Source != null && c.LinkedTo != null; (t, c) = (t.Source, c.LinkedTo)) Note(t.Rows, own);
        var unit = Settle(t, c);
        if (unit == null) { making.Loose = true; return; }
        // (At its own row, of a file's table: the column's cells there, which are of a block, not the column's unit,
        // which another version makes again while the block stays: DESIGN.md §11.9.)
        if ((own || chunk) && t.Segments.Count > 0) making.ReadCells((CellsKey)unit.Key, unit);
        else making.Read(unit, own);
    }

#if DEBUG
    /// <summary>
    /// For looking for reads nobody noted (DESIGN.md §11.442, §11.444, §11.449): with the environment's SORO_UNNOTED_OUT
    /// naming a file, each cell read by <see cref="GetCell"/> while a unit is being made, whose column's unit is none
    /// of what that unit has noted (itself, or by way of what it noted), is counted by who read it, and the counts are
    /// written there when the process ends. Such a unit is taken by the next version though the column changed. A read
    /// noted after the cell is read (the note following the loop) shows here too: each is to be looked at.
    /// </summary>
    internal static readonly string? UnnotedOut = Hooked(Environment.GetEnvironmentVariable("SORO_UNNOTED_OUT"));
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> s_unnoted = new();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Calc, HashSet<object>> s_unnotedSeen = [];

    static string? Hooked(string? file)
    {
        if (file is not { Length: > 0 }) return null;
        // (Of several processes at once, tools/Run-RandomEdits.ps1: a file each, `unnoted-{pid}.txt`.)
        file = file.Replace("{pid}", Environment.ProcessId.ToString());
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            // (Looked at again once all is made: a read noted after the cell was read, by the end of the loop, is noted.)
            foreach (var (making, unit, site) in s_unnotedThen)
                if (!NotedBy(making, unit)) s_unnoted.AddOrUpdate(site, 1, (_, n) => n + 1);
            File.WriteAllLines(file, s_unnoted.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Value}\t{kv.Key}"));
        };
        return file;
    }

    static readonly System.Collections.Concurrent.ConcurrentBag<(Calc Making, Calc Unit, string Site)> s_unnotedThen = [];

    // Whether a unit noted another, itself or by way of what it noted: that one is made again when the other is, and so is this.
    static bool NotedBy(Calc making, Calc unit)
    {
        var reached = new HashSet<Calc>(ReferenceEqualityComparer.Instance);
        var next = new Stack<Calc>();
        next.Push(making);
        while (next.Count > 0)
        {
            var at = next.Pop();
            if (!reached.Add(at)) continue;
            if (ReferenceEquals(at, unit)) return true;
            foreach (var read in at.Reads.Keys.ToArray()) next.Push(read);
            if (at.CellsRead != null) foreach (var (key, read) in at.CellsRead.ToArray()) { if (Equals(key, unit.Key)) return true; next.Push(read); }
            if (at.ChunksRead != null) foreach (var chunks in at.ChunksRead.Values.ToArray()) foreach (var (_, read) in chunks.ToArray()) next.Push(read);
        }
        return false;
    }

    // The column whose cells are read now for no answer of their own, on this thread: worked out whole before they are
    // read (AllCells: what reads them after notes them then), or looked at to find which column holds the table's
    // times (TimeColumnFound: what asked notes which column it is, NoteTimes).
    [ThreadStatic] static Column? t_notToNote;

    void Unnoted(TableData t, Column c)
    {
        // (Or the column of its source that one is linked to.)
        for (var not = t_notToNote; not != null; not = not.LinkedTo) if (ReferenceEquals(c, not)) return;
        if (_making is not { Loose: false } making) return;
        for (; IsThrough(c) && t.Source != null && c.LinkedTo != null; (t, c) = (t.Source, c.LinkedTo)) ;
        if (IsAside(t, c) || c.Calc is not { } unit || ReferenceEquals(unit, Settling) || Equals(unit.Key, making.Key)) return;
        lock (s_unnotedSeen)
        {
            var seen = s_unnotedSeen.GetOrCreateValue(making);
            if (seen.Contains(unit)) return;
            if (NotedBy(making, unit)) return;
            seen.Add(unit);
        }
        var frames = new System.Diagnostics.StackTrace(2, false).GetFrames().Select(f => f.GetMethod()).Where(m => m != null)
            .Select(m => $"{m!.DeclaringType?.Name}.{m.Name}").Where(n => !n.Contains("System.") && !n.StartsWith("Enumerable", StringComparison.Ordinal) && !n.Contains("Iterator")).Take(7);
        s_unnotedThen.Add((making, unit, $"{making.Key.GetType().Name} {(making.Key is LeafKey leaf ? leaf.Kind : making.Key is string s ? s : "")}\t{string.Join(" < ", frames)}"));
    }
#endif

    // Whether two rows of a file's table are of one chunk (one block of its cells).
    static bool SameChunk(TableData t, int a, int b)
    {
        var layout = t.CellLayout;
        return layout.Chunks != null && a < layout.Count && b < layout.Count && layout.Find(a, out _) == layout.Find(b, out _);
    }

    // The unit of a key in the version before, when it is this version's too: its green the same, and all it read the
    // same units here. What it said is said again.
    Calc? Kept(object key, object green)
    {
        if (t_beside != null) Alone($"taking {key} from the version before");
        if (_before == null || !_before.TryGetValue(key, out var olds)) return null;
        foreach (var old in olds)
        {
            if (!old.Done || old.Loose || !old.Green.Equals(green)) continue;
            _units[key] = Settling;
            bool same = true;
            try
            {
                foreach (var read in old.Reads.Keys)
                    if (!ReferenceEquals(Current(read.Key), read)) { same = false; break; }
                // (A column read at its own rows: the same when its unit is the very one read there.)
                if (same && old.CellsRead != null)
                    foreach (var (column, read) in old.CellsRead)
                        if (!ReferenceEquals(Current(column), read)) { same = false; break; }
                if (same && !ChunkReadsSame(old, null)) same = false;
                // (Made or taken meanwhile, by a way round: looking at what it read works out columns ahead (Settled), and
                // a cell of one may ask for this very unit. That one is it, and has said what it says: another made here
                // would say it twice. Random edits, number 1045; DESIGN.md §11.373.)
                if (_units.TryGetValue(key, out var there) && there.Done && !ReferenceEquals(there, Settling)) return there;
            }
            finally { if (_units.TryGetValue(key, out var there) && ReferenceEquals(there, Settling)) _units.Remove(key); }
            if (!same) continue;
            _units[key] = old;
            lock (_said) foreach (var said in old.Said) _said.Add(said);
            return old;
        }
        return null;
    }

    // This version's unit of a key, taken or made (nothing is calculated for it that this version would not calculate):
    // null when there is none yet (a table not made yet) or it is being looked at.
    // (Asked to see whether what a unit of the version before read is the same, before the unit itself is asked for:
    // ahead, as Settled is. A value or a fit made for it reads what it reads now, while the tables may still be being
    // made, where the book opened anew makes it when it is asked for: `value spanned = count(spans)`, read by a column
    // of the table the pair `spans` is made from, said SR215 after an edit. One that meets a table not made yet is not
    // made here (NotAhead), and there is none yet: what read it is not taken, and reads it when it is made.
    // DESIGN.md §11.265.)
    Calc? Current(object key)
    {
        Interlocked.Increment(ref _ahead);
        try { return CurrentOf(key); }
        catch (NotMadeYet) { return null; }
        finally { Interlocked.Decrement(ref _ahead); }
    }

    Calc? CurrentOf(object key)
    {
        switch (key)
        {
            case CellsKey k:
                return TableOf(k.Table) is { } t && t.Lookup(k.Column) is { } c ? Settle(t, c) : null;
            case RowsKey k:
                return TableOf(k.Table)?.Rows;
            case ValueKey k:
                return _values.TryGetValue(k.Name, out var slot) ? Settle(slot) : null;
            case FitKey k:
                return _fits.Quietly(k.Name) is { } fit ? Settle(fit) : null;
            case IndexKey k:
                return TableOf(k.Table) is { } keyed && keyed.Keys.Count > 0 ? IndexOf(keyed) : null;
            case ChunkKey k:
                // (Of a chunk the table still has: the one made now, or the one before when it can be taken.)
                if (_units.TryGetValue(k, out var made)) return ReferenceEquals(made, Settling) ? null : made;
                return ChunkNow(k) ?? (TableOf(k.Table) is { } of && of.HasChunk(k.Chunk) ? KeptChunk(k) : null);
            case KindKey k:
                // (The kind this version has; else the one before, when it can be taken whole: DESIGN.md §11.19.)
                lock (_kinds) if (_kinds.TryGetValue(k, out var kind)) return kind.Unit;
                if (!TakeKind(k)) return null;
                lock (_kinds) return _kinds.TryGetValue(k, out var taken) ? taken.Unit : null;
            case FactKey k:
                return Holds(k) ? k.Unit : null;
            default:
                return _units.GetValueOrDefault(key) is { } unit && !ReferenceEquals(unit, Settling) ? unit : null;
        }
    }

    TableData? TableOf(string key) => _keyed.TryGetValue(key, out var t) && t.Rows != null ? t : null;

    // ---- what a unit found of the book's names (FactKey) ----

    // The facts noted in this version, each once (what is taken from the version before brings its own).
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string Kind, string Of, string Said), FactKey> _facts = new();

    Calc Fact(string kind, string of, string said) => _facts.GetOrAdd((kind, of, said), static k => new FactKey(k.Kind, k.Of, k.Said)).Unit;

    // Whether what a unit found then is so now.
    internal bool Holds(FactKey fact) => fact.Kind switch
    {
        FactKey.NoColumn => _keyed.TryGetValue(fact.Of, out var t) && t.Lookup(fact.Said) == null,
        FactKey.HasColumn => _keyed.TryGetValue(fact.Of, out var t) && t.Lookup(fact.Said) != null,
        FactKey.NoTable => !_tables.Has(fact.Said),
        FactKey.NoValue => !_values.Has(fact.Said),
        FactKey.HasTable => _tables.Has(fact.Said),
        FactKey.HasValue => _values.Has(fact.Said),
        FactKey.NoFit => !_fits.Has(fact.Said),
        FactKey.MadeFirst => MadeFirstSaid() == fact.Said,
        FactKey.HasFit => _fits.Has(fact.Said),
        FactKey.Columns => _keyed.TryGetValue(fact.Of, out var t) && ColumnsSaid(t) == fact.Said,
        FactKey.Shown => _keyed.TryGetValue(fact.Of, out var t) && ShownSaid(t) == fact.Said,
        FactKey.Keys => _keyed.TryGetValue(fact.Of, out var t) && KeysSaid(t) == fact.Said,
        FactKey.Tables => string.Join('\u001f', NamedTables) == fact.Said,
        FactKey.Values => string.Join('\u001f', _values.Keys) == fact.Said,
        FactKey.Calendar => CalendarSaid() == fact.Said,
        FactKey.UnitsSaid => UnitsSaid() == fact.Said,
        FactKey.Times => _keyed.TryGetValue(fact.Of, out var t) && TimesSaid(t) == fact.Said,
        FactKey.Pair => _keyed.TryGetValue(fact.Of, out var t) && PairSaid(t.Decl) == fact.Said,
        FactKey.MadeOf => MadeOfSaid(fact.Of) == fact.Said,
        FactKey.Made => _keyed.TryGetValue(fact.Of, out var t) && !Unsure(t),
        FactKey.FileNames => _namesSaid == fact.Said,
        FactKey.Clock => fact.Of.Length == 0 ? ClockSaid(null) == fact.Said : _keyed.TryGetValue(fact.Of, out var t) && ClockSaid(t.Decl) == fact.Said,
        _ => false,
    };

    // (Each with whether it is one a finding lists, TableData.Sayable: a column written by the name of one a pivot has
    // the table calculate for it, `col p_7_月?` beside the pivot's `p_7_月`, is one name more to a finding that lists
    // the columns, and the names of all the columns were as they had been: the finding of the version before was taken,
    // without it. Random edits, number 1988; DESIGN.md §11.502.)
    static string ColumnsSaid(TableData t)
    {
        var said = t.Sayable.ToHashSet();
        return string.Join('\u001f', t.Columns.Select(c => said.Contains(c) ? c.Name : "\u0001" + c.Name));
    }
    static string ShownSaid(TableData t) => string.Join('\u001f', t.Shown.Select(c => c.Name));
    static string KeysSaid(TableData t) => string.Join('\u001f', t.Keys.Select(c => c.Name));

    // The table the units know, of a table made to look at one (no key of its own: a reader's look, the rows a
    // question narrows to): the one under it. Null: none (a table that is being made, whose names are what it is made of).
    TableData? KnownTable(TableData t)
    {
        while (t.Key == null && t.Source != null) t = t.Source;
        // (Told by the table itself, not looked up among the book's: asked by the threads that work cells out side by side.)
        return t.Key != null && ReferenceEquals(t.Book, this) ? t : null;
    }

    /// <summary>A name looked for among the columns of a table and not found there (<see cref="TableData.Find"/>): noted to the unit being made, by whichever book is making one on this thread.</summary>
    internal static void NoColumn(TableData t, string name)
    {
        // (Asked for every cell of a column that reads a value or a table: whether it was noted already is asked first.)
        if (t_unit is not { } making || making.Found(t, name) || t_book is not { } book) return;
        making.Find(t, name);
        // (Of a table made to look at another: that the table under it has none either. When that one has it, the name
        // was left out by whoever made the look, which is a part of what the unit is made from.)
        if (book.KnownTable(t) is { } known && (ReferenceEquals(known, t) || known.Lookup(name) == null))
            making.Read(book.Fact(FactKey.NoColumn, known.Key!, name), false);
    }

    /// <summary>
    /// A name looked for among the columns of a table of no rows, and found: noted to the unit being made. (Of a table
    /// with rows, what finds a column reads its cells, and so its unit, which is gone when the column is. Of no rows no
    /// cell is read: the totals of a pivot of no rows said nothing of a column taken out of it, where a book opened anew
    /// said the table had no such column to total.)
    /// </summary>
    internal static void HasColumn(TableData t, string name)
    {
        if (t_unit is not { } making || making.Found(t, name) || t_book is not { } book) return;
        making.Find(t, name);
        if (book.KnownTable(t) is { } known && known.Lookup(name) != null)
            making.Read(book.Fact(FactKey.HasColumn, known.Key!, name), false);
    }

    static readonly object TablesScope = new(), ValuesScope = new(), FitsScope = new(), TimesScope = new(), PairScope = new(), MadeOfScope = new(), MadeScope = new();

    // What the column of times of a table is chosen by (TimeColumnFound): the column it is put in order by, the one a
    // pair says, and its columns: of each, its name, whether it is left aside, and of a column of its files the type, of
    // another its formula. No cell is read: a unit that asked for the column is made again when one of these changes.
    // (Of a large file, a column of times the book does not name is left aside as text: no column of times. Named in the
    // next version, or by a question that widens the book (Wider), it is one, and `around last(app)` of a table made
    // from it was taken from the version before: "no column of times", where the book opened anew told the rows.
    // Random edits, number 697; DESIGN.md §11.367.)
    // (Once a table, of this version: asked by every unit that asks for its column of times.)
    string TimesSaid(TableData t) => _timesSaid.GetValue(t, TimesSaidNow);

    readonly System.Runtime.CompilerServices.ConditionalWeakTable<TableData, string> _timesSaid = new();

    string TimesSaidNow(TableData t)
    {
        var parts = new List<string> { t.Decl.Sort is [var (first, _), ..] ? first : "", t.Decl.PairStart?.Name ?? t.Decl.PairTime ?? "", TimeSaidOf(t) ?? "" };
        foreach (var c in t.Columns)
        {
            if (c.Kind == ColumnKind.Data && c.Type.Kind == TypeKind.Infer && c.Raw != null) c.Type = InferType(c.Raw);
            parts.Add(c.Raw is FieldColumn ? $"{c.Name}:{c.Type.Kind}:{(IsAside(t, c) ? "aside" : "")}" : $"{c.Name}={c.Decl?.Formula?.Text}");
        }
        return string.Join('\u001f', parts);
    }

    // What tells which row ends each of a pair, and how long it lasts: its `by`, whether it ends at the next to begin,
    // its `gap`, what begins and ends one, the column of its times. (EndRow, the next to begin and LastingOf read the
    // cells of the `by` columns, which says nothing when `by` is taken out: they read nothing more, and what they made
    // of `by shop` was taken from the version before, where the book opened anew ended each at the next of any shop.
    // Random edits, number 812; DESIGN.md §11.368.)
    static string PairSaid(Syntax.TableDecl d) => string.Join('\u001f',
        string.Join(',', d.PairBy), d.PairEndsAtNext, d.PairGap?.ToString(), d.PairRun?.ToString(), d.PairStart?.Name, d.PairStart?.When.Text,
        d.PairEnd?.Name, d.PairEnd?.When.Text, d.PairTime, d.PairTimeRead);

    // That the unit being made read what a pair's rows end and last by: noted once a unit (PairSaid).
    void NotePair(TableData pair)
    {
        if (t_unit is not { } making || !ReferenceEquals(t_book, this) || KnownTable(pair) is not { Key: { } key } known || making.Found(PairScope, key)) return;
        making.Find(PairScope, key);
        making.Read(Fact(FactKey.Pair, key, PairSaid(known.Decl)), false);
    }

    // What the book writes of the tables made of the rows of one (MadeOf tells by it): of each, its name, whether it is a
    // pair or a pivot, the ends of a pair, the columns written under it and the rows of a pivot. (The columns a pivot was
    // made with were noted, §11.350: `col 原価 : 円` moved under a pivot that had no `rows`, and so no columns either
    // way, left "'原価' is a column of the pivot" out of the message of a unit taken from the version before, where the
    // book opened anew said it. Random edits, number 866; DESIGN.md §11.370.)
    string MadeOfSaid(string of) => string.Join('\u001e', Decl.Tables.Where(d => d.SourceTable == of).Select(d =>
        $"{d.Name}\u001f{d.IsPair}\u001f{d.IsPivot}\u001f{d.PairStart?.Name}\u001f{d.PairEnd?.Name}\u001f{string.Join(',', d.Cols.Select(c => c.Name))}\u001f{string.Join(',', d.PivotRows)}"));

    // That the unit being made told a name by the tables made of a table's rows: noted once a unit (MadeOfSaid).
    void NoteMadeOf(string of)
    {
        if (t_unit is not { } making || !ReferenceEquals(t_book, this) || making.Found(MadeOfScope, of)) return;
        making.Find(MadeOfScope, of);
        making.Read(Fact(FactKey.MadeOf, of, MadeOfSaid(of)), false);
    }

    // That the unit being made was told the names of a formula by a pivot that was made: noted once a unit (UnsureNoted).
    void NoteMade(TableData pivot)
    {
        if (t_unit is not { } making || !ReferenceEquals(t_book, this) || KnownTable(pivot) is not { Key: { } key } known || !ReferenceEquals(known, pivot) || making.Found(MadeScope, key)) return;
        making.Find(MadeScope, key);
        making.Read(Fact(FactKey.Made, key, ""), false);
    }

    // That the unit being made asked for the column of times of a table: noted once a unit (TimesSaid).
    void NoteTimes(TableData t)
    {
        if (t_unit is not { } making || !ReferenceEquals(t_book, this) || KnownTable(t) is not { Key: { } key } known || making.Found(TimesScope, key)) return;
        making.Find(TimesScope, key);
        making.Read(Fact(FactKey.Times, key, TimesSaid(known)), false);
    }

    // A name looked for among the tables of the book, or its values: found or not, noted to the unit being made. (Found,
    // too: what says only that a name is a table's, and reads none of its rows, is made again when the table is gone.)
    void LookedUp(object scope, string name, bool found)
    {
        if (t_unit is not { } making || making.Found(scope, name) || !ReferenceEquals(t_book, this)) return;
        making.Find(scope, name);
        var (has, none) = ReferenceEquals(scope, TablesScope) ? (FactKey.HasTable, FactKey.NoTable)
            : ReferenceEquals(scope, FitsScope) ? (FactKey.HasFit, FactKey.NoFit) : (FactKey.HasValue, FactKey.NoValue);
        making.Read(Fact(found ? has : none, "", name), false);
    }

    /// <summary>
    /// The tables of a book, or its values, by their names: a name looked for and not found is noted to the unit being
    /// made (a table or a value written later makes the unit again); and one only asked whether it is there, or
    /// (<paramref name="found"/>) any that is found, found too: taken out, it makes the unit again.
    /// </summary>
    sealed class ByName<T>(Workbook book, object scope, bool found) : Dictionary<string, T>
    {
        public new bool TryGetValue(string name, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T value)
        {
            // (A value found is read there and then: its unit is noted by what reads it, and is gone when the name is. A
            // table found may not be read at all, where a key it is asked by fails first: that it was found is noted.)
            bool there = base.TryGetValue(name, out value);
            if (!there || found) book.LookedUp(scope, name, there);
            return there;
        }

        public new bool ContainsKey(string name)
        {
            bool there = base.ContainsKey(name);
            book.LookedUp(scope, name, there);
            return there;
        }

        public T? GetValueOrDefault(string name) => TryGetValue(name, out var value) ? value : default;

        /// <summary>Whether there is one of the name: asked by the book itself, noted to nobody.</summary>
        public bool Has(string name) => base.ContainsKey(name);

        /// <summary>The one of the name, or none: asked by the book itself, noted to nobody.</summary>
        public T? Quietly(string name) => base.TryGetValue(name, out var value) ? value : default;
    }

    // What a unit says or shows lists these (the columns of a table in a finding, the columns a table quoted whole
    // shows, the key a row is named by): noted to the unit being made.
    void Listed(string kind, TableData t)
    {
        if (_making is not { } making || making.Found(t, kind)) return;
        making.Find(t, kind);
        if (KnownTable(t) is not { } known) return;
        making.Read(Fact(kind, known.Key!, kind switch { FactKey.Columns => ColumnsSaid(known), FactKey.Shown => ShownSaid(known), _ => KeysSaid(known) }), false);
    }

    /// <summary>The names of a table's columns, as a finding lists them.</summary>
    /// Of a table of many columns (rows of JSON: 401 of them, some thousands of letters in every finding), those whose
    /// names are nearest the one asked for, the first few, and how many there are.
    string ColumnNames(TableData t, string? wanted = null)
    {
        Listed(FactKey.Columns, t);
        const int all = 40, first = 12, alike = 5;
        // (Not those a pair or a pivot has it calculate for it: names nobody writes, ColDecl.As.)
        var written = t.Sayable.ToList();
        if (written.Count <= all) return string.Join(", ", written.Select(c => c.Name));
        var names = written.Select(c => c.Name).ToList();
        List<string> near = wanted == null ? [] : [.. names.Select((n, i) => (n, i, far: Far(wanted, n))).Where(x => x.far >= 0).OrderBy(x => x.far).ThenBy(x => x.i).Take(alike).Select(x => x.n)];
        return (near.Count > 0 ? $"like '{wanted}': {string.Join(", ", near)}; " : "")
            + $"the first of {names.Count:#,0}: {string.Join(", ", names.Where(n => !near.Contains(n)).Take(first))}, …";
    }

    // How far a name is from the one asked for: 0 when one holds the other, else the letters to change, up to a third of
    // them (two at least); -1: not alike.
    static int Far(string wanted, string name)
    {
        if (wanted.Length == 0 || name.Length == 0) return -1;
        if (name.Contains(wanted, StringComparison.OrdinalIgnoreCase) || wanted.Contains(name, StringComparison.OrdinalIgnoreCase)) return 0;
        int most = Math.Max(2, wanted.Length / 3);
        if (Math.Abs(wanted.Length - name.Length) > most) return -1;
        var row = new int[name.Length + 1];
        for (int j = 0; j <= name.Length; j++) row[j] = j;
        for (int i = 1; i <= wanted.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= name.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (char.ToLowerInvariant(wanted[i - 1]) == char.ToLowerInvariant(name[j - 1]) ? 0 : 1));
                diagonal = above;
            }
        }
        return row[name.Length] <= most ? row[name.Length] : -1;
    }

    // The name that was meant, said straight after one nothing is called by: the known names a letter apart from it (two,
    // of a name of five letters or more; upper and lower case alike), the nearest of them. `Studio与起動` was written for
    // `Studioと起動`, a wrong key of the keyboard's dictionary, and the finding listed every name of the book, the right
    // one among them unmarked. "": none is so near. DESIGN.md §11.288.
    string MeantOf(TableData t, string wanted)
    {
        Listed(FactKey.Columns, t);
        return Meant(wanted, t.Sayable.Select(c => c.Name));
    }

    internal static string Meant(string wanted, IEnumerable<string?> known)
    {
        int most = wanted.Length >= 5 ? 2 : 1, best = most + 1;
        var near = new List<string>();
        foreach (var name in known)
        {
            if (name == null || name == wanted || Math.Abs(name.Length - wanted.Length) > most || near.Contains(name)) continue;
            var row = new int[name.Length + 1];
            for (int j = 0; j <= name.Length; j++) row[j] = j;
            for (int i = 1; i <= wanted.Length; i++)
            {
                int diagonal = row[0];
                row[0] = i;
                for (int j = 1; j <= name.Length; j++)
                {
                    int above = row[j];
                    row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (char.ToLowerInvariant(wanted[i - 1]) == char.ToLowerInvariant(name[j - 1]) ? 0 : 1));
                    diagonal = above;
                }
            }
            int far = row[name.Length];
            // (A name of one or two letters is near every other such name.)
            if (far > most || far >= Math.Max(wanted.Length, name.Length)) continue;
            if (far < best) { best = far; near.Clear(); }
            if (far == best) near.Add(name);
        }
        return near.Count is 0 or > 3 ? "" : $": did you mean {string.Join(" or ", near.Select(n => $"'{n}'"))}?";
    }

    /// <summary>
    /// Said after a name a table does not have, where a function of a row is named so (`all.file`, `where file = …`):
    /// the function, and the column of it. It was the columns there are, and the guide's own `countDistinct(all.file)`
    /// was written of a table without the column. Soro-Lab r131.
    /// </summary>
    static string OfPlace(string name) => PlaceFunctions.Contains(name) ? $"; `{name}()` says it of each row: a column of it, `col {name} = {name}()` under the table" : "";

    /// <summary>
    /// Said after `TABLE.at`, of a table with no column `at`: where a row is written is a row's, and the table is all of
    /// them. `{{ bootDone.at }}` of a subset of one row was the columns there are, and nothing of `first(bootDone).at`;
    /// the reader gave the row a name by a mark to say it. Soro-Lab r153, DESIGN.md §11.539.
    /// </summary>
    static string OfOneRow(string head, string name) => name == "at"
        ? $"; `at` is where one row is written, and '{head}' is all its rows: of one, first({head}).at or last({head}).at; of each, `{head} show at` in a question or on a page"
        : "";

    /// <summary>Said after a name a table does not have: its sources that have it (with how to read it here), else the other tables that do.</summary>
    string Elsewhere(TableData here, string name) => OfSources(here, name) is { Length: > 0 } ofSources ? ofSources : MadeOf(here, name) ?? InOthers(here, name);

    // Said after a name a table does not have, where a pair or a pivot made of its rows has it: of a row of `logs`,
    // `最初の失敗.前` was "'logs' has no column '前'", the columns of logs, and nothing of the pair of silences whose end
    // `前` is; the session took another way. By what the book writes (the names of the pair's ends and the columns
    // written under it), not by what is worked out. Null: none. Soro-Lab r86, DESIGN.md §11.340.
    string? MadeOf(TableData here, string name)
    {
        NoteMadeOf(here.Name);
        foreach (var d in Decl.Tables)
        {
            // (A pair with a `where` too: what it is made of is said by the pair with every row. PairWritten.)
            var pair = PairWritten(d);
            if ((pair ?? d).SourceTable != here.Name) continue;
            if (pair is { PairStart: var (start, _, _), PairEnd: var (end, _, _) })
            {
                if (name == start || name == end)
                    return $"; '{name}' is an end of the rows of the pair '{d.Name}', made of the rows of '{here.Name}': a row of '{here.Name}' has no end. The row of '{d.Name}' that a row ends, first({d.Name} where {end} = ROW); that it begins, first({d.Name} where {start} = ROW); those its time is in, {d.Name} at ROW";
                if (d.Cols.Any(c => c.Name == name))
                    return $"; '{name}' is a column of the pair '{d.Name}', made of the rows of '{here.Name}': of the row of it that a row ends, first({d.Name} where {end} = ROW).{name}; of those its time is in, {d.Name} at ROW";
            }
            else if (d.IsPivot && (d.Cols.Any(c => c.Name == name) || d.PivotRows.Contains(name)))
                return $"; '{name}' is a column of the pivot '{d.Name}', made of the rows of '{here.Name}', not of a row of '{here.Name}'";
        }
        return null;
    }

    /// <summary>Said after a name a table does not have: the other tables that have a column of that name.</summary>
    // The tables made first, before any formula is worked out (of a file, or written in the book), by their names: which
    // they are is noted by what lists them, so that a table that comes to be made later (a `where` written under it) makes
    // it again. Random edits, runs 98 and 102.
    static bool IsMadeFirst(TableData t) => t.Decl.SourceTable == null && t.Decl.Parts.Count == 0 && !Chooses(t);
    string MadeFirstSaid() => string.Join('\u001f', _tables.Values.Where(t => !t.Decl.Asked && IsMadeFirst(t)).Select(t => t.Name));

    string InOthers(TableData? here, string name)
    {
        if (_making is { } noting) noting.Read(Fact(FactKey.MadeFirst, "", MadeFirstSaid()), false);
        _ = TableNames();
        var having = new List<string>();
        foreach (var other in _tables.Values)
        {
            // (Of the tables made first, before any formula is worked out: those of a file or written in the book. Which
            // of the others were made when a cell said it hung on the order the cells were worked out in, and a book
            // changed said "of '商品表'" where the same book opened anew said "of '商品表', '商品別'". Random edits, run 96.
            // The column of a table made from another is that one's, which is among these.)
            if (other == here || other.Decl.Asked || !other.Built || !IsMadeFirst(other)) continue;
            Listed(FactKey.Columns, other);
            if (other.Columns.Any(c => c.Name == name)) having.Add($"'{other.Name}'");
        }
        return having.Count == 0 ? "" : $"; '{name}' is a column of {string.Join(", ", having.Take(4))}{(having.Count > 4 ? $" and {having.Count - 4} more" : "")}";
    }

    // The names of the tables the book writes (not of those made of a question within a formula, whose name nobody can write).
    IEnumerable<string> NamedTables => _tables.Values.Where(t => !t.Decl.Asked).Select(t => t.Name);

    /// <summary>The names of the book's tables, as a finding lists them.</summary>
    string TableNames()
    {
        if (_making is { } making) making.Read(Fact(FactKey.Tables, "", string.Join('\u001f', NamedTables)), false);
        return string.Join(", ", NamedTables);
    }

    /// <summary>The names of the book's values, as a finding lists them.</summary>
    string ValueNames()
    {
        if (_making is { } making) making.Read(Fact(FactKey.Values, "", string.Join('\u001f', _values.Keys)), false);
        return string.Join(", ", _values.Keys);
    }

    /// <summary>The columns a table is keyed by, where what is made says how its rows are named (or that they cannot be).</summary>
    List<Column> KeysOf(TableData t)
    {
        Listed(FactKey.Keys, t);
        return t.Keys;
    }

    /// <summary>The columns a table shows, where what is made shows them all (a table quoted whole).</summary>
    IReadOnlyList<Column> ShownOf(TableData t)
    {
        Listed(FactKey.Shown, t);
        return t.Shown;
    }

    // A unit made now: what is read meanwhile is noted to it, and what is said.
    Calc Make(object key, object green, Func<object?> make)
    {
        if (t_beside != null) Alone($"making {key}");
        var unit = new Calc(key, green);
        _units[key] = unit;
        var before = Enter(unit, null, -1);
        try { unit.Made = make(); }
        // (Worked out ahead, and met a table not made yet: not made here. See NotAhead.)
        catch (NotMadeYet) { if (_units.TryGetValue(key, out var there) && ReferenceEquals(there, unit)) _units.Remove(key); Unsay(unit, 0); throw; }
        finally { Leave(before); }
        unit.Done = true;
        return unit;
    }

    // What a unit said from there on, taken back: it was working something out ahead that is not kept (NotAhead), and
    // says it when that is worked out.
    void Unsay(Calc unit, int from)
    {
        if (unit.Said.Count <= from) return;
        lock (_said)
        {
            for (int i = unit.Said.Count - 1; i >= from; i--) _said.Remove(unit.Said[i]);
            unit.Said.RemoveRange(from, unit.Said.Count - from);
        }
    }

    // The unit of a key, taken from the version before or made now; noted as read.
    T Made<T>(object key, object green, Func<T> make)
    {
        if (_units.TryGetValue(key, out var known) && !ReferenceEquals(known, Settling)) { Note(known); return (T)known.Made!; }
        var unit = Kept(key, green) ?? Make(key, green, () => make());
        Note(unit);
        return (T)unit.Made!;
    }

    // A unit that what it reads says all of, and that is quick to work out again (the rows of a table made from another
    // that keeps them all, as they are): the one before when it read the same units, else one now that reads these.
    Calc Stand(object key, object green, IEnumerable<Calc?> reads)
    {
        if (t_beside != null) Alone($"making {key}");
        if (Kept(key, green) is { } kept) return kept;
        var unit = new Calc(key, green);
        foreach (var read in reads)
            if (read == null) unit.Loose = true; else unit.Read(read, false);
        unit.Done = true;
        _units[key] = unit;
        return unit;
    }

#if DEBUG
    /// <summary>
    /// For the tests: a part of a calculation kept (Remember) that is made again within its own making, by the same
    /// lines, more than <see cref="MemosDeepest"/> deep, throws. It is put where it is kept only once it is made, so one
    /// asked for meanwhile is made again from the beginning; where each of its rows leads to another such asking it
    /// goes as deep as the rows, until the stack is nearly out, and how many cells then say "too deep" is by how deep
    /// the book was asked from (EndRow: random edits, number 1553; DESIGN.md §11.427). Tables made one from another
    /// ask the same lines each for its own, a few deep.
    /// </summary>
    internal static bool MemosDeep;
    internal const int MemosDeepest = 8;
    [ThreadStatic] static Dictionary<System.Reflection.MethodInfo, int>? t_memosWithin;

    static int Deeper(System.Reflection.MethodInfo made, int by)
    {
        var within = t_memosWithin ??= [];
        int deep = within.GetValueOrDefault(made) + by;
        if (deep <= 0) within.Remove(made); else within[made] = deep;
        if (by > 0 && deep > MemosDeepest)
        {
            within.Remove(made);
            throw new InvalidOperationException($"a part of a calculation kept is made within itself {deep} deep ({made.DeclaringType?.Name}.{made.Name}): asked for while it is being made, it is to say so, or to be told another way");
        }
        return deep;
    }
#endif

    // A part of a calculation kept for whatever asks the same again (an index of a column, the order of a window): made
    // with what it reads noted to it, and that noted to each unit that asks (Recall). It is of this version alone.
    Calc Remember(Func<object?> make)
    {
        Alone("keeping a part of a calculation (an index, the order of a window)");
        var memo = new Calc("memo", "");
        int meanwhile = t_foundMeanwhile;
        var before = Enter(memo, null, -1);
#if DEBUG
        int within = MemosDeep ? Deeper(make.Method, 1) : 0;
#endif
        try { memo.Made = make(); }
        catch (NotMadeYet) { Unsay(memo, 0); throw; }
        finally
        {
            Leave(before);
#if DEBUG
            if (within > 0) Deeper(make.Method, -1);
#endif
        }
        memo.Done = true;
        // (Made while a column of times is being found, of what is so only meanwhile, "there is none yet", "the cell
        // depends on itself": a cell worked out so is not kept (GetCell), and this was, by whoever asked for it. What
        // a whole column comes to, `col f_2 = sum(f_1)` beside `col f_1 = first(t where … after this.a).a` in a table
        // with no times, kept "f_1 depends on itself" for good when f_1 was asked for first, and said what f_1 says
        // when it was not: by the order of the cells, another in a book opened anew than in one made from the one
        // before. Random edits, number 288; DESIGN.md §11.277.)
        if (t_foundMeanwhile != meanwhile && FindingTime) memo.Again = make;
        Recall(memo);
        return memo;
    }

    void Recall(Calc memo)
    {
        // (Asked for again once the column is found: made again, and it is what it is by then.)
        if (memo.Again is { } make && !FindingTime)
        {
            memo.Again = null;
            var before = Enter(memo, null, -1);
            try { memo.Made = make(); }
            catch (NotMadeYet) { memo.Again = make; throw; }
            finally { Leave(before); }
        }
        // (Asked for again while it is still being found: what asks is of what is so only meanwhile too, and is not kept.)
        else if (memo.Again != null) t_foundMeanwhile++;
        if (_making is not { } making) return;
        foreach (var read in memo.Reads.Keys) making.Read(read, false);
        if (memo.Loose) making.Loose = true;
    }

    /// <summary>A whole column read (an aggregate over it, an index of it): its unit noted, not at the row being made.</summary>
    void Note(TableData t, Column c) => Note(t, -1, c);

    // ---- what is known of a chunk (DESIGN.md §11.5) ----

    // What is known of one chunk of a file's table: the unit of the version before when the chunk stayed and so did what
    // it read, else made now. What it reads at the chunk's rows (as At says) is read only at its own row. Of a table of no
    // unit (made to look at another), only made.
    T OfChunk<T>(TableData t, Segment s, object what, Func<T> make)
    {
        if (t.Key == null || t.Rows == null) { if (t_beside != null) Alone($"working out what is known of a chunk of {t.Name}"); return make(); }
        var key = new ChunkKey(t.Key, WhatOf(t, what), s.Cells);
        // (The columns it read before, made again now, worked out first: outside the lock of the units, so side by side.)
        if (!Monitor.IsEntered(_units)) SettledFor(key.Kind);
        // (Beside others whose thread holds the lock: not waited for. See ChunksBesides.)
        if (t_beside != null && _unitsHeldBeside && !Monitor.IsEntered(_units)) Alone($"reading {key} while the units are held");
        // (Under the lock of the units: asked for after the book is made too, by a view of a pivot of the file's table.)
        lock (_units)
        {
            // (Asked for by a way round while it is looked at: worked out, as nothing that reads it is to be taken.)
            if (_units.TryGetValue(key, out var unit) && ReferenceEquals(unit, Settling)) { if (t_beside != null) Alone($"working out {key}"); Note(null); return make(); }
            unit ??= ChunkNow(key);
            if (unit == null && t_beside != null) Alone($"making {key}");
            if (unit == null && (unit = KeptChunk(key)) == null)
            {
                unit = Make(key, "", () => make());
                Blocks(unit, s.Cells);
                ToKind(key, unit);
            }
            // (Read by another of the same chunk: as its own rows. By another chunk's: as it is. By whatever puts the chunks
            // together: the kind, read whole, so that it is taken in one look when the kind is: DESIGN.md §11.19.)
            if (_making?.Key is ChunkKey of) Note(unit, row: ReferenceEquals(of.Chunk, s.Cells) && of.Table == t.Key);
            // (By a cell of the table at a row of the chunk: the chunk's unit, for its cells there, DESIGN.md §11.49.)
            else if (_making is { Key: CellsKey } cell && ReferenceEquals(_makingTable, t) && _makingRow >= s.FirstRow && _makingRow < s.FirstRow + s.Cells.Rows.Length)
                cell.ReadChunk(s.Cells, key, unit);
            else Note(KindHolding(key, unit) ?? unit);
            return (T)unit.Made!;
        }
    }

    // What is known of a table's chunks, as their units are kept by it. (Of a table that leaves cells out, `exclude`: what it
    // leaves out is of what is known, and a chunk known before under other lines is not taken. Its conditions read their own
    // row only: DESIGN.md §11.201.)
    static object WhatOf(TableData t, object what) => t.Decl.Excludes.Count == 0 ? what
        : (what, string.Join("\u001f", t.Decl.Excludes.Select(e => $"{string.Join(",", e.Columns)} where {e.Condition.Text}")));

    // What is known of the chunks of a file's table, worked out side by side for those neither made yet nor taken from the
    // version before (DESIGN.md §11.13): what OfChunk with the same `what` and `make` would make, each a unit of its own,
    // made by one thread, that reads only what is made already. One that would do more (make or settle a unit, say
    // something, work out a cell) is given up there, before it changes anything, and made alone when it is asked for.
    void ChunksBeside<T>(TableData t, object what, Func<Segment, T> make)
    {
        if (t.Key == null || t.Rows == null || t.Segments.Count < 2 || t_beside != null) return;
        var wanted = new List<(Segment Segment, ChunkKey Key)>();
        lock (_units)
            foreach (var s in t.Segments)
            {
                var key = new ChunkKey(t.Key, WhatOf(t, what), s.Cells);
                if (!_units.ContainsKey(key) && ChunkNow(key) == null && KeptChunk(key) == null) wanted.Add((s, key));
            }
        if (wanted.Count < 2) return;
        // (The units of the table's columns are settled first: a chunk reads the cells of its rows, and settling is making.)
        foreach (var c in t.Columns) if (!IsAside(t, c) && !IsThrough(c)) Settle(t, c);
        var made = new Calc?[wanted.Count];
        // (A cell of the row a chunk is at may be worked out, as beside others in a column: what it reads is noted to
        // stand-ins, put into the units when all are done, of the chunks given up too, whose cells stay worked out.)
        var besides = new Beside[wanted.Count];
        // (Asked for under the lock of the units, as what a text quotes is: a thread beside does not wait for it.)
        bool held = Monitor.IsEntered(_units);
        if (held) _unitsHeldBeside = true;
        try
        {
            Parallel.For(0, wanted.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2), CancellationToken = _stop }, i =>
            {
                var unit = new Calc(wanted[i].Key, "");
                var was = new Making(t_book, t_unit, t_table, t_row);
                (t_book, t_unit, t_table, t_row, t_beside) = (this, unit, null, -1, besides[i] = new Beside(t));
                try
                {
                    unit.Made = make(wanted[i].Segment);
                    unit.Done = true;
                    made[i] = unit;
                }
                catch (NotBeside) { }
                finally
                {
                    t_beside = null;
                    Leave(was);
                }
            });
        }
        catch (AggregateException e) when (e.InnerExceptions.All(x => x is OperationCanceledException)) { throw new OperationCanceledException(_stop); }
        catch (AggregateException e) when (e.InnerExceptions.Count == 1) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e.InnerExceptions[0]); }
        finally { if (held) _unitsHeldBeside = false; }
        foreach (var beside in besides) if (beside != null) Merge(beside);
        lock (_units)
            for (int i = 0; i < made.Length; i++)
                if (made[i] is { } unit && !_units.ContainsKey(wanted[i].Key) && ChunkNow(wanted[i].Key) == null) { Blocks(unit, wanted[i].Segment.Cells); ToKind(wanted[i].Key, unit); }
        lock (ChunksBesides) ChunksBesides.Add((t.Name, what, made.Count(u => u != null), wanted.Count));
    }

    // Whether chunks are worked out side by side by a thread that holds the lock of the units.
    volatile bool _unitsHeldBeside;

    /// <summary>What was known of chunks worked out side by side: of which table, what, how many made so of how many wanted.</summary>
    internal List<(string Table, object What, int Made, int Of)> ChunksBesides { get; } = [];

    // The unit of a chunk in the version before, when each unit it read is this version's too, and each block of cells
    // it read at its rows is the one this version's column holds for the chunk (taken from there, as it was): then it is
    // taken as it is (DESIGN.md §11.9). What it read is of this version, so the versions are not held in a chain.
    Calc? KeptChunk(ChunkKey key)
    {
        var olds = ChunksBefore(key);
        if (olds.Count == 0) return null;
        // (Of a kind of chunk whose units were all taken at once: DESIGN.md §11.16.)
        if (TakeKind(key.Kind) && ChunkNow(key) is { } taken && olds.Contains(taken)) return taken;
        // (Of a kind carried: what stayed of it is in this version's kind; the rest is made.)
        lock (_kinds) if (_kindsCarried.Contains(key.Kind)) return ChunkNow(key) is { } carried && olds.Contains(carried) ? carried : null;
        foreach (var old in olds)
        {
            Interlocked.Increment(ref _chunksLookedAt);
            _units[key] = Settling;
            bool same = true;
            try
            {
                foreach (var read in old.Reads.Keys)
                    if (!ReferenceEquals(Current(read.Key), read)) { same = false; break; }
                if (same && old.BlocksRead != null)
                    foreach (var (column, block) in old.BlocksRead)
                        if (!ReferenceEquals(BlockNow(column, key.Chunk), block)) { same = false; break; }
            }
            finally { _units.Remove(key); }
            if (!same) continue;
            lock (_said) foreach (var said in old.Said) _said.Add(said);
            ToKind(key, old);
            return old;
        }
        return null;
    }

    // ---- the chunks of one kind, taken at once (DESIGN.md §11.16) ----

    // What is known of the chunks of a table of one kind (`what`), as one version has it: the unit of each chunk (they are
    // held here, not among the version's units), what they read and said, the units of the columns whose blocks they read
    // at their rows, and the table's rows they are of. As a green node of a tree that did not change: when all it read is
    // the same, it is taken as it is, the units under it with it, without looking at each (DESIGN.md §11.16, §11.19).
    sealed class ChunkKind(KindKey key, Calc rows)
    {
        public readonly KindKey Key = key;
        public readonly Calc Rows = rows;
        // (What reads the chunks together reads this: another with each copy, so a kind that is not taken whole is read anew.)
        public readonly Calc Unit = new(key, "") { Done = true };
        public readonly Dictionary<ChunkCells, Calc> Chunks = [];
        public readonly HashSet<Calc> Reads = [];
        public readonly Dictionary<CellsKey, Calc?> Columns = [];
        public readonly List<(Statement? At, int Inner, Diagnostic Said)> Said = [];
        public bool Loose;
        // (Handed on to the next version: not changed after, by either. Set and read under the lock of the version's kinds.)
        public bool Shared;

        public ChunkKind Copy()
        {
            var copy = new ChunkKind(Key, Rows) { Loose = Loose };
            foreach (var (chunk, unit) in Chunks) copy.Chunks[chunk] = unit;
            copy.Reads.UnionWith(Reads);
            foreach (var (column, unit) in Columns) copy.Columns[column] = unit;
            copy.Said.AddRange(Said);
            return copy;
        }
    }

    // The unit of a chunk this version has (made or taken), or the version before had; null: none.
    Calc? ChunkNow(ChunkKey key)
    {
        lock (_kinds) return _kinds.TryGetValue(key.Kind, out var kind) && kind.Chunks.TryGetValue(key.Chunk, out var unit) ? unit : null;
    }

    // The unit of the kind that holds a chunk's unit in this version; null: none holds it.
    Calc? KindHolding(ChunkKey key, Calc unit)
    {
        lock (_kinds)
            return _kinds.TryGetValue(key.Kind, out var kind) && kind.Chunks.TryGetValue(key.Chunk, out var held) && ReferenceEquals(held, unit) ? kind.Unit : null;
    }

    // The units of a chunk of the versions before that may be taken (made to the end, of nothing loose), newest first.
    List<Calc> ChunksBefore(ChunkKey key)
    {
        var olds = new List<Calc>();
        if (_kindsBefore?.GetValueOrDefault(key.Kind) is { } kinds)
            foreach (var kind in kinds)
                if (kind.Chunks.TryGetValue(key.Chunk, out var unit) && unit is { Done: true, Loose: false } && !olds.Contains(unit)) olds.Add(unit);
        return olds;
    }

    readonly Dictionary<KindKey, ChunkKind> _kinds = [];
    // (Of the version before, and of those it was handed: newest first, as the units, DESIGN.md §11.41.)
    Dictionary<KindKey, ChunkKind[]>? _kindsBefore;
    readonly HashSet<KindKey> _kindsLookedAt = [];

    // A unit of a chunk made or taken now, put in its kind (a kind taken from the version before is copied first); kept
    // among the version's units when the table has no kind (no rows).
    void ToKind(ChunkKey key, Calc unit)
    {
        if (TableOf(key.Table) is not { } t) { _units[key] = unit; return; }
        if (_units.TryGetValue(key, out var there) && (ReferenceEquals(there, unit) || ReferenceEquals(there, Settling))) _units.Remove(key);
        var at = key.Kind;
        lock (_kinds)
        {
            if (!_kinds.TryGetValue(at, out var kind) || !ReferenceEquals(kind.Rows, t.Rows)) _kinds[at] = kind = new ChunkKind(key.Kind, t.Rows!);
            else if (kind.Shared) _kinds[at] = kind = kind.Copy();
            kind.Chunks[key.Chunk] = unit;
            kind.Said.AddRange(unit.Said);
            if (!unit.Done || unit.Loose) kind.Loose = true;
            // (A chunk of another kind read, as the totals of a chunk read its keys: that kind, which is taken whole or not.)
            foreach (var read in unit.Reads.Keys)
                kind.Reads.Add(read.Key is ChunkKey of && _kinds.TryGetValue(of.Kind, out var other) && !ReferenceEquals(other, kind)
                    && other.Chunks.TryGetValue(of.Chunk, out var held) && ReferenceEquals(held, read) ? other.Unit : read);
            if (unit.BlocksRead != null)
                foreach (var (column, _) in unit.BlocksRead)
                    if (!kind.Columns.ContainsKey(column))
                        kind.Columns[column] = TableOf(column.Table)?.Lookup(column.Column)?.Calc is { } c && !ReferenceEquals(c, Settling) ? c : null;
        }
    }

    // The first time a chunk of a kind is asked for: the kind of the version before taken whole, when the table's rows,
    // each unit read and each column read at the rows are this version's too. When what is not is only the rows, the
    // columns or other kinds (a file grew, a cell was typed), the chunks that stayed are carried into this version's kind
    // at once (Carry), and false. Else false: each chunk is looked at.
    bool TakeKind(KindKey at)
    {
        ChunkKind[]? kinds;
        lock (_kinds)
            if (_kindsBefore == null || !_kindsLookedAt.Add(at) || _kinds.ContainsKey(at) || !_kindsBefore.TryGetValue(at, out kinds))
                return false;
        if (TableOf(at.Table) is not { } t) return false;
        // (The columns they read, made again now, worked out first: their blocks are compared, DESIGN.md §11.50.)
        SettledFor(at);
        // (Of the kinds of the versions before, newest first: the first that can be taken whole; else the first whose
        // chunks that stayed can be carried, DESIGN.md §11.41.)
        ChunkKind? carried = null;
        foreach (var kind in kinds)
        {
            if (kind.Loose) continue;
            bool whole = ReferenceEquals(t.Rows, kind.Rows), other = false;
            // (Another kind read: taken or carried first, so that its chunks are there to be looked at.)
            foreach (var read in kind.Reads)
            {
                if (ReferenceEquals(Current(read.Key), read)) continue;
                if (read.Key is not KindKey) { other = true; break; }
                whole = false;
            }
            if (!other)
                foreach (var (column, unit) in kind.Columns)
                {
                    if (unit == null) { other = true; break; }
                    if (!ReferenceEquals(Current(column), unit)) whole = false;
                }
            if (other) continue;
            if (!whole) { carried ??= kind; continue; }
            lock (_kinds)
            {
                if (_kinds.ContainsKey(at)) return false;
                _kinds[at] = kind;
            }
            // (The units under it come with it: none is looked at, or copied.)
            lock (_said) _said.AddRange(kind.Said);
            Interlocked.Increment(ref _kindsTaken);
            return true;
        }
        if (carried != null) Carry(t, at, carried);
        return false;
    }

    // The chunks of a kind of the version before that stayed, carried into this version's kind at once (DESIGN.md §11.22):
    // each of a chunk the table still has, whose units of other kinds it read are those this version has for the chunk,
    // and whose blocks of cells it read are the blocks here. (What else the kind read was found the same by TakeKind.) Under
    // one lock, by looking up, as KeptChunk would find them one by one; the other chunks are made.
    void Carry(TableData t, KindKey at, ChunkKind before)
    {
        var stores = new Dictionary<CellsKey, CellStore?>();
        foreach (var (column, _) in before.Columns) stores[column] = TableOf(column.Table)?.Lookup(column.Column)?.Cells;
        var said = new List<(Statement? At, int Inner, Diagnostic Said)>();
        int looked = 0;
        lock (_kinds)
        {
            if (_kinds.ContainsKey(at)) return;
            var kind = new ChunkKind(before.Key, t.Rows!);
            kind.Chunks.EnsureCapacity(before.Chunks.Count);
            // What a unit that stays puts among what the kind reads, found as it is looked at: a chunk of another kind as
            // that kind, which is taken whole or not; anything else as it is.
            var reads = new List<Calc>();
            bool Stays(Calc unit, ChunkCells chunk)
            {
                reads.Clear();
                foreach (var read in unit.Reads.Keys)
                    switch (read.Key)
                    {
                        case ChunkKey of:
                            bool own = of.Kind.Equals(at);
                            var holding = own ? kind : _kinds.GetValueOrDefault(of.Kind);
                            if (holding == null || !holding.Chunks.TryGetValue(of.Chunk, out var now) || !ReferenceEquals(now, read)) return false;
                            reads.Add(own ? read : holding.Unit);
                            break;
                        case KindKey of:
                            if (!_kinds.TryGetValue(of, out var other) || !ReferenceEquals(other.Unit, read)) return false;
                            reads.Add(read);
                            break;
                        default:
                            reads.Add(read);
                            break;
                    }
                foreach (var (column, block) in unit.BlocksRead ?? [])
                    if (stores.GetValueOrDefault(column) is not { } cells || !ReferenceEquals(cells.BlockOf(chunk), block)) return false;
                return true;
            }
            foreach (var (chunk, unit) in before.Chunks)
            {
                if (!t.HasChunk(chunk) || !unit.Done || unit.Loose) continue;
                looked++;
                if (!Stays(unit, chunk)) continue;
                kind.Chunks[chunk] = unit;
                if (unit.Said.Count > 0)
                {
                    kind.Said.AddRange(unit.Said);
                    said.AddRange(unit.Said);
                }
                foreach (var read in reads) kind.Reads.Add(read);
                foreach (var (column, _) in unit.BlocksRead ?? [])
                    if (!kind.Columns.ContainsKey(column))
                        kind.Columns[column] = TableOf(column.Table)?.Lookup(column.Column)?.Calc is { } c && !ReferenceEquals(c, Settling) ? c : null;
            }
            _kinds[at] = kind;
            _kindsCarried.Add(at);
        }
        lock (_said) _said.AddRange(said);
        Interlocked.Add(ref _chunksLookedAt, looked);
        Interlocked.Increment(ref _kindsCarriedCount);
    }

    readonly HashSet<KindKey> _kindsCarried = [];
    int _kindsTaken, _chunksLookedAt, _kindsCarriedCount;

    /// <summary>
    /// How many kinds of chunks were taken whole from the version before, how many chunks were looked at (one by one, or
    /// in a kind carried), and how many kinds were carried (their chunks that stayed, at once).
    /// </summary>
    internal (int KindsTaken, int ChunksLookedAt, int KindsCarried) ChunksTaken => (_kindsTaken, _chunksLookedAt, _kindsCarriedCount);

    // A column whose blocks are to be compared, made again in this version: its cells worked out first, so that the blocks
    // that came to what they were are those of the version before when they are compared (DESIGN.md §11.50). Not while one
    // of its cells is being worked out (a book whose columns read each other), nor beside others.
    void Settled(CellsKey column)
    {
        if (t_beside != null || TableOf(column.Table) is not { } t || t.Lookup(column.Column) is not { } c || Volatile.Read(ref c.Working) > 0) return;
        // (Once a version: after the first, its cells are all there, and the blocks of the version before it came back to
        // are taken. Asked again, AllCells would compare the blocks that changed once more.)
        lock (_columnsSettled) if (!_columnsSettled.Add(c)) return;
        if (Settle(t, c) is not { Done: false }) return;
        Interlocked.Increment(ref _ahead);
        try { AllCells(t, c); }
        catch (NotMadeYet) { }
        finally { Interlocked.Decrement(ref _ahead); }
    }

    // A column worked out ahead (Settled) is worked out earlier than the book opened anew would: while the tables are
    // made, where that book works its cells out when they are asked for, after. A cell that reads a table not made yet
    // would say so (SR215) there and be kept, where it says nothing here: `col spanOf = first(spans at at).began` of the
    // table a pair `spans` is made from, read at its rows by a column of the version before, said of all its rows that
    // 'spans' is read before it is made. (Random edits, number 201; DESIGN.md §11.263.) So what is worked out ahead stops
    // at a table not made yet, before anything of it is kept: the cell is not, nor what was being made for it (GetCell,
    // Make, Settle and Kept leave nothing behind), and the column's other cells are worked out when they are asked for.
    sealed class NotMadeYet : Exception;
    int _ahead;

    void NotAhead()
    {
        if (Volatile.Read(ref _ahead) == 0) return;
        // (Beside others: given up there, and met again by the thread that works the column out, alone.)
        if (t_beside != null) Alone("reading a table that is not made yet");
        throw new NotMadeYet();
    }

    readonly HashSet<Column> _columnsSettled = new(ReferenceEqualityComparer.Instance);

    readonly HashSet<KindKey> _kindsSettled = [];

    // Before what is known of a chunk of a kind is taken or made: the columns the kind read in the versions before,
    // worked out first (once a version for a kind).
    void SettledFor(KindKey kind)
    {
        if (t_beside != null || _kindsBefore?.GetValueOrDefault(kind) is not { } befores) return;
        lock (_kindsSettled) if (!_kindsSettled.Add(kind)) return;
        var columns = new List<CellsKey>();
        foreach (var before in befores) foreach (var (column, _) in before.Columns) if (!columns.Contains(column)) columns.Add(column);
        foreach (var column in columns) Settled(column);
    }

    // The block of a chunk's cells a column holds in this version (settled first: it may take the block from the one
    // before); null when it has none.
    object? BlockNow(CellsKey column, ChunkCells chunk) =>
        Current(column) != null && TableOf(column.Table)?.Lookup(column.Column) is { } c ? c.Cells.BlockOf(chunk) : null;

    // Once what is known of a chunk is made: the blocks it read, of the columns it read at its rows. One it read whose
    // cells have no block there (none is kept) makes it a unit not to be taken again.
    void Blocks(Calc unit, ChunkCells chunk)
    {
        if (unit.CellsRead is not { } columns) return;
        unit.CellsRead = null;
        var blocks = new List<(CellsKey Column, object Block)>(columns.Count);
        foreach (var (column, _) in columns)
        {
            if ((TableOf(column.Table)?.Lookup(column.Column) is { } c ? c.Cells.BlockOf(chunk) : null) is not { } block) { unit.Loose = true; return; }
            blocks.Add((column, block));
        }
        unit.BlocksRead = blocks;
    }

    // The unit being made reads at this row of the table as at its own (one of a chunk, going through the chunk's rows).
    void At(TableData t, int row)
    {
        if (!ReferenceEquals(t_book, this)) return;
        (t_table, t_row) = (t, row);
        // (Of a chunk worked out beside others: its cells at this row may be worked out here.)
        if (t_beside is { } beside && ReferenceEquals(beside.Table, t)) beside.Row = row;
    }

    // ---- the cells of a column ----

    // What the cells of a column came to, and which rows of them failed there (an error that started in them, not one
    // read from another cell): found when the book is calculated, said by column. The rows they are of: for the cells
    // of a column of a file's table, which chunks of the files.
    internal sealed record Cells(CellStore Values, int[] Failed, Calc Rows);

    // What the cells of a column are made from: its kind and declaration, its type, and where its cells come from.
    // (Of the type, the zone a time counted from 1970 or written with its zone is told by, which the margin may say: its
    // name alone, `datetime`, is the same when `zone` changes. A database's times stayed UTC after `zone local` was
    // added at the margin. DESIGN.md §11.329.)
    // (Of a column that an `exclude` leaves cells out of, the lines that say so: its cells there are none, and what read
    // them read them. A line written, and `v * 2` of the version before was taken with v as it had been.
    // DESIGN.md §11.374.)
    static Green GreenOf(TableData t, Column c) => new(
        c.Kind, c.Decl, c.Decl?.Formula, c.Type.Kind, c.Type.ToString(), c.Type.Unix, c.Type.Written, c.CellIndex,
        c.Raw is FieldColumn field ? field.Field : -1, IsAside(t, c), c.Into?.ToString(),
        c.Kind == ColumnKind.Data ? LeavesOut(t, c) : null, c.LinkedTo?.Name, c.Joined == null ? null : new Green([.. c.Joined.Select((p, i) => (object?)$"{p.Table.Key}.{p.Column.Name}{(c.Shifts is { } s && s[i] != TimeSpan.Zero ? " " + s[i] : "")}")]));

    // The unit of the cells of a column: the one before, when it can be taken whole (its cells are put in); else one
    // made now, row by row as its cells are asked for, that takes the cells before of the chunks of its files that stayed
    // when that can be. Null for a column of a table that has no key (made to look at another, after the book).
    Calc? Settle(TableData t, Column c)
    {
        if (c.Calc != null) return ReferenceEquals(c.Calc, Settling) ? null : c.Calc;
        // (A column linked to its source's has no cells, and no unit: what reads it reads the source's.)
        if (IsThrough(c)) return null;
        if (t_beside != null) Alone($"settling the column {t.Name}.{c.Name}");
        if (t.Key == null || t.Rows == null) return null;
        // (What a column of data nobody typed holds is part of what its cells are made from: known before they are taken.)
        if (c.Kind == ColumnKind.Data && c.Type.Kind == TypeKind.Infer && c.Raw != null) c.Type = InferType(c.Raw);
        var key = new CellsKey(t.Key, c.Name);
        var green = GreenOf(t, c);
        c.Calc = Settling;
        Calc? kept;
        try { kept = Kept(key, green); }
        catch (NotMadeYet) { c.Calc = null; throw; }
        if (kept != null)
        {
            // (A column left aside keeps no cells: each is read from the file when it is asked for.)
            if (kept.Made is Cells { Values: var values } && values.Count == t.RowCount) c.Cells = values;
            c.Calc = kept;
            return kept;
        }
        var unit = new Calc(key, green);
        unit.Read(t.Rows, row: true);
        _units[key] = unit;
        c.Calc = unit;
        Stayed(t, c, unit);
        return unit;
    }

    // Of a column of a file's table that cannot be taken whole: the block of each chunk that stayed, when the unit before
    // read its rows only at its own row (not `line()`, not an aggregate over them), every other unit it read is the same
    // here, and each column it read at its own rows holds the same block for the chunk here as there (DESIGN.md §11.9).
    void Stayed(TableData t, Column c, Calc unit)
    {
        // (Of a version given up halfway, a column made only in part: its blocks whose cells are all worked out, DESIGN.md
        // §11.39. Of the units of the versions before, the newest that takes any.)
        if (t.Segments.Count == 0 || _before?.GetValueOrDefault(unit.Key) is not { } olds) return;
        foreach (var old in olds)
            if (old is { Loose: false, Made: Cells { Rows.Made: FileRows } before } && old.Green.Equals(unit.Green) && Stayed(t, c, unit, old, before)) return;
    }

    bool Stayed(TableData t, Column c, Calc unit, Calc old, Cells before)
    {
        var reads = new List<Calc>();
        foreach (var (read, row) in old.Reads)
        {
            if (ReferenceEquals(read, before.Rows)) { if (!row) return false; continue; }
            var now = Current(read.Key);
            if (!ReferenceEquals(now, read)) return false;
            reads.Add(now);
        }
        // The columns it read at its rows: their cells there, and here (settled: they may take blocks of their own).
        var columns = new List<(CellsKey Key, Calc Now, CellStore Was, CellStore Here)>();
        foreach (var (column, read) in old.CellsRead ?? [])
        {
            // (Made again now: worked out first, its blocks that came to what they were those of the version before.)
            Settled(column);
            if (read.Made is not Cells { Values: var was } || Current(column) is not { } now
                || TableOf(column.Table)?.Lookup(column.Column) is not { } here) return false;
            columns.Add((column, now, was, here.Cells));
        }
        // Of one that read the lines its rows stand on (`line()`): where each chunk started in its file, there and here.
        Dictionary<ChunkCells, (string? File, int Line)>? startedThere = null, startsHere = null;
        if (old.Lines)
        {
            if (before.Rows.Made is not FileRows there) return false;
            startedThere = StartsOf(there.Segments);
            startsHere = StartsOf(t.Segments);
        }
        // The blocks of the chunks that stayed, as they are. (A chunk is the same rows when what was made of it is: with
        // another header, it is made again.)
        var taken = new List<ChunkCells>();
        if (!c.Cells.Take(before.Values, chunk =>
        {
            foreach (var (_, _, was, here) in columns)
                if (here.BlockOf(chunk) is not { } block || !ReferenceEquals(was.BlockOf(chunk), block)) return false;
            if (startedThere != null && !(startedThere.TryGetValue(chunk, out var there) && startsHere!.TryGetValue(chunk, out var at)
                && there.File != null && there.Line == at.Line && string.Equals(there.File, at.File, StringComparison.Ordinal))) return false;
            if (!ChunkReadsSame(old, chunk)) return false;
            taken.Add(chunk);
            return true;
        })) return false;
        foreach (var read in reads) unit.Read(read, false);
        foreach (var (key, now, _, _) in columns) unit.ReadCells(key, now);
        if (old.Lines) unit.Lines = true;
        // (What the cells of the chunks taken read of their chunks, and what came to them from outside: theirs here too.)
        foreach (var chunk in taken)
        {
            if (old.ChunksRead?.GetValueOrDefault(chunk) is { } read) foreach (var (key, of) in read) unit.ReadChunk(chunk, key, of);
            if (old.Carried?.GetValueOrDefault(chunk) is { } carried) foreach (var (what, value) in carried) unit.Carry(chunk, what, value);
        }
        return true;
    }

    // What the cells of a column read of the chunks of their file's table (DESIGN.md §11.49), of one chunk or of all: each
    // unit of a chunk the very one here, and each value that came from outside a chunk the same when it is told again.
    bool ChunkReadsSame(Calc old, ChunkCells? only)
    {
        IEnumerable<KeyValuePair<ChunkCells, List<T>>> Of<T>(Dictionary<ChunkCells, List<T>> all) =>
            only == null ? all : all.TryGetValue(only, out var one) ? [new(only, one)] : [];
        if (old.ChunksRead != null)
            foreach (var (_, read) in Of(old.ChunksRead))
                foreach (var (key, unit) in read)
                    if (!ReferenceEquals(Current(key), unit)) return false;
        if (old.Carried == null) return true;
        if (old.Key is not CellsKey { Table: var name } || TableOf(name) is not { } t) return false;
        foreach (var (chunk, carried) in Of(old.Carried))
            foreach (var (what, value) in carried)
                if (CarriedNow(t, what, chunk) is not { } now || !SameValue(value, now)) return false;
        return true;
    }

    // Whether two values are the same as the cells that hold them would be (DESIGN.md §11.18): a number with the same
    // digits after the point too.
    static bool SameValue(Value a, Value b) =>
        a is NumberValue x && b is NumberValue y ? x == y && x.N.Scale == y.N.Scale : Equals(a, b);

    // Where each chunk of a file's table starts: its file, and the line of its first record there. (Of a chunk that is in
    // two places, no file: it is not told where it is.)
    static Dictionary<ChunkCells, (string? File, int Line)> StartsOf(IReadOnlyList<Segment> segments)
    {
        var starts = new Dictionary<ChunkCells, (string?, int)>(segments.Count, ReferenceEqualityComparer.Instance);
        foreach (var s in segments)
            if (!starts.TryAdd(s.Cells, (s.File, s.Tree.LineOf(s.FirstRecord)))) starts[s.Cells] = (null, -1);
        return starts;
    }

    // Of a version given up halfway (DESIGN.md §11.39): each column made only in part keeps its cells with its unit, which
    // is not done. The next version takes the blocks of it whose cells are all worked out (Stayed), never the column whole
    // (Kept). (Typed on while a heavy column was calculated, each letter began it again from nothing: 20 letters in 3.2
    // seconds, and the preview did not change until a second and more after the last.)
    void GaveUp()
    {
        foreach (var t in _keyed.Values)
            if (t.Rows != null)
                foreach (var c in t.Columns)
                    if (c.Calc is { Done: false, Made: null } unit && !ReferenceEquals(unit, Settling) && !IsAside(t, c) && c.Cells is { } cells)
                    {
                        ReadToLeaveOut(c, unit);
                        unit.Made = new Cells(cells, cells.Failed(), t.Rows);
                    }
    }

    // After the book is calculated: every column made now holds its cells, and which of them failed.
    void Finish(TableData t, Column c)
    {
        if (c.Calc is not { Done: false } unit || ReferenceEquals(unit, Settling)) return;
        unit.Done = true;
        if (IsAside(t, c)) return;
        ReadToLeaveOut(c, unit);
        // (Of a block taken from the version before, the rows that failed there are kept with it.)
        unit.Made = new Cells(c.Cells, c.Cells.Failed(), t.Rows!);
    }

    // ---- values ----

    Calc? Settle(ValueSlot slot)
    {
        if (slot.Calc != null) return ReferenceEquals(slot.Calc, Settling) ? null : slot.Calc;
        if (t_beside != null) Alone($"settling the value {slot.Decl.Name}");
        var key = new ValueKey(slot.Decl.Name);
        // (With the type its lines come to: `: 月次` is none while a table goes by the name, SR218, and a unit once the
        // table is renamed. By the same lines the value of the version before was taken, held to no type. §11.511.)
        var green = new Green(slot.Decl, slot.Type?.Kind, slot.Type?.ToString());
        slot.Calc = Settling;
        Calc unit;
        try
        {
            if (Kept(key, green) is { } kept)
            {
                slot.Value = (Value)kept.Made!;
                return slot.Calc = kept;
            }
            slot.Busy = true;
            unit = Make(key, green, () =>
            {
                var v = Worked(slot.Decl.Formula, new Ctx(null, 0, null, slot.Decl.Formula, null));
                // (`value` gives a name to what a formula comes to, a row as well; `mark` names a row and stars it, of whatever
                // table it is: as `subset` names the rows of a condition and `mark where` stars them. A `value` was refused a
                // row (§11.276, when which of the two was written went by the kind of its table), and a row named only to
                // find another by was starred as if the reader were to look at it. Soro-Lab r104, DESIGN.md §11.396.)
                if (slot.Decl.OfMark && v is not (RowValue or EmptyValue or ErrorValue))
                    v = Err("SR281", $"is {Kind(v)}, not a row: a mark names a row, mark {slot.Decl.Name} = first(TABLE where …), TABLE[key] or TABLE[\"FILE:LINE\"]; what is no row is `value {slot.Decl.Name} = …`, and the rows a condition holds for are named under their table, `subset {slot.Decl.Name} where CONDITION`");
                // (`value g = … : m/s²`: what it comes to is held to the type after its formula, as a column's cell is.)
                if (slot.Type is { Kind: not TypeKind.Infer } type && v is not ErrorValue) v = Typed(v, type, slot.Decl.Name, false, slot.Decl.Formula.Text);
                if (v is ErrorValue { Propagated: false } e) Error(e.Code, $"{(slot.Decl.OfMark ? "mark" : "value")} '{slot.Decl.Name}'{(e.Code == "SR281" ? " " : ": ")}{e.Message}", slot.Decl.At);
                return v;
            });
        }
        // (Worked out ahead, and met a table not made yet: not made here, and asked for again after. See NotAhead.)
        catch (NotMadeYet) { slot.Calc = null; throw; }
        finally { slot.Busy = false; }
        slot.Value = (Value)unit.Made!;
        return slot.Calc = unit;
    }

    // ---- what a book gives the next version ----

    /// <summary>The units of this version, for the next to take what it can (null while it is made).</summary>
    internal IReadOnlyDictionary<object, Calc> Units
    {
        // (The units of the chunks are held by their kinds: put in with the others, for a test or a measure to look at.)
        get
        {
            var all = new Dictionary<object, Calc>();
            lock (_units) foreach (var (key, unit) in _units) if (!ReferenceEquals(unit, Settling)) all[key] = unit;
            lock (_kinds) foreach (var kind in _kinds.Values) foreach (var unit in kind.Chunks.Values) all[unit.Key] = unit;
            return all;
        }
    }
}
