using Soro.Syntax;

namespace Soro;

public enum TypeKind { Infer, Int, Number, Text, Date, Month, Bool, Percent, Unit, Ref, DateTime, TimeSpan }

/// <summary>
/// Of a column of times kept as numbers counted from 1970-01-01 00:00 UTC (`: datetime unixms`): the ticks of one of
/// what is counted, and the zone whose clock tells the moment (<paramref name="Local"/>: this machine's, with its
/// summer time). DESIGN.md §11.165.
/// </summary>
public sealed record UnixTime(long Unit, TimeSpan Offset, bool Local);

/// <summary>
/// Of a column of a file whose times or days are written another way than Soro reads one by itself
/// (`: datetime "M/d/yyyy h:mm:ss tt"`, `: date "dd.MM.yyyy"`): how, as a `format` says it after `datetime` and
/// `datetime()` takes it. Of a way that writes its zone (`zzz`), the zone whose clock tells the moment, when the
/// book says one (<paramref name="Offset"/>, or <paramref name="Local"/>: this machine's); none said: each time as
/// its own clock shows it. DESIGN.md §11.286.
/// </summary>
public sealed record WrittenTime(string How, TimeSpan? Offset, bool Local);

/// <summary>The declared type of a column: a basic type, a unit, or a table whose rows it names.</summary>
/// <param name="Level">Of a text: a log's level, read as level() writes one (`: level`).</param>
public sealed record ColType(TypeKind Kind, Unit? Unit = null, TableData? Table = null, UnixTime? Unix = null, WrittenTime? Written = null, bool Level = false)
{
    public static readonly ColType Infer = new(TypeKind.Infer);

    public override string ToString() => Kind switch
    {
        TypeKind.Text when Level => "level",
        TypeKind.Unit => Unit!.ToString(),
        TypeKind.Ref => Table!.Name,
        TypeKind.Percent => "%",
        _ => Kind.ToString().ToLowerInvariant(),
    };
}

/// <summary>
/// Data comes from a CSV or an inline row, Computed from a formula, Linked from the source table.
/// Cell is one of the columns a pivot spreads out: the `cell` formula over the rows behind it.
/// </summary>
public enum ColumnKind { Data, Computed, Linked, Cell }

public sealed class Column(string name, ColumnKind kind)
{
    public string Name => name;
    public ColumnKind Kind => kind;
    ColType _type = ColType.Infer;

    /// <summary>
    /// What its cells hold. Of a column that shows its source's and was given no type as it was made: the source's, as it
    /// is known now. (What a column of data nobody typed holds is found when its cells are first asked for, which may be
    /// after a table was made from its table: the column there was of no type in a book opened anew, and text or numbers
    /// in the same book made from the version before, where the source's cells were asked for first.)
    /// </summary>
    public ColType Type
    {
        get => _type.Kind == TypeKind.Infer && kind == ColumnKind.Linked && LinkedTo is { } source ? source.Type : _type;
        set => _type = value;
    }

    public ColDecl? Decl { get; set; }

    /// <summary>
    /// Of a column of a file whose numbers are codes, not amounts: shown without separating their thousands (an event's
    /// number of a log of Windows events is 6006, as Event Viewer shows it, not 6,006). Told by the one who made the file
    /// of what it read (<see cref="Evtx"/>), not guessed of a column's name. DESIGN.md §11.331.
    /// </summary>
    public bool Codes { get; set; }

    /// <summary>How many of its cells are being worked out now (on any thread): DESIGN.md §11.50.</summary>
    internal int Working;

    /// <summary>The text of each cell as written, for a data column. For a CSV file it is read from the record when asked, not copied.</summary>
    public IReadOnlyList<string>? Raw { get; set; }

    /// <summary>The column of the source table this one shows.</summary>
    public Column? LinkedTo { get; set; }
    /// <summary>
    /// Of a column of a pair that its source calculates for it (`開始`): the name it has in the source (`ジョブ_開始`,
    /// ColDecl.As), by which the pair's own `where` and `sort` say it, asked of the source's rows. The table finds the
    /// column by either. DESIGN.md §11.255.
    /// </summary>
    public string? There { get; set; }
    /// <summary>Of a column of times read from a file: the zones they are written in (`+09:00`, `Z`, "" for none), the first few. DESIGN.md §11.101.</summary>
    public string[]? Zones { get; set; }
    /// <summary>
    /// Of a column of times read from a file, in a table (or a book) that says its zone: the zone a time written with
    /// one of its own is moved to as its cell is read, so that every time of the table is by one clock (`Local`: this
    /// machine's, with its summer time as it was at that moment). Null: no zone is said, or none is written. DESIGN.md §11.178.
    /// </summary>
    internal ZoneMove? Into { get; set; }

    /// <summary>
    /// The zone the times of a column are told in (<paramref name="Offset"/>; <paramref name="Local"/>: this machine's,
    /// with its summer time), and, when those written without a zone are of another (the table says one, the book
    /// another), which: <paramref name="Unzoned"/>.
    /// </summary>
    internal readonly record struct ZoneMove(TimeSpan Offset, bool Local, TimeSpan? Unzoned, bool UnzonedLocal);

    /// <summary>
    /// For a column of a table with `join`: where each of its cells is, the row of a table and the column there. More
    /// than one for a column both tables are joined on by one name: the first that has a row (-1: none) is the cell.
    /// </summary>
    internal List<(TableData Table, int[] Rows, Column Column)>? Joined { get; set; }
    /// <summary>Of a column of times of a table of several sources written in zones of their own: how far each source's times are moved, to stand in the table's zone (null: none is). DESIGN.md §11.149.</summary>
    internal TimeSpan[]? Shifts { get; set; }

    /// <summary>For a column that came by a `join`: the name its table was joined under and its name there, so that a formula reads it as 顧客.名前.</summary>
    public string? Alias { get; set; }
    public string? OfName { get; set; }

    /// <summary>For a column a question shows by a formula (`T show n = len(内容)`): the formula.</summary>
    internal Formula? Shows { get; set; }

    /// <summary>For a pivot's cell column: which of the spread values it is (from 0); -1 for any other column.</summary>
    public int CellIndex { get; set; } = -1;

    /// <summary>Its cells, by type (see CellStore): which are worked out, which are being worked out, and what they hold.</summary>
    internal CellStore Cells = CellStore.Nothing;

    /// <summary>The unit of its cells (DESIGN.md §11.3): taken from the version of the book before, or made now.</summary>
    internal Calc? Calc;
}

/// <summary>
/// The rows a table takes from one chunk of a CSV file's tree: <see cref="FirstRow"/> is the table's
/// row of the first of them, <see cref="FirstRecord"/> the position in the file of the chunk's first record.
/// <see cref="Outlined"/>: of a large file, the file, whose text stays on the disk (the records of the chunk are its
/// outline): what their fields hold is asked of it (DESIGN.md §11.61).
/// </summary>
internal sealed record Segment(string File, CsvTree Tree, GreenRecord[] Chunk, int FirstRecord, ChunkCells Cells, int FirstRow, CsvFile? Outlined = null);

/// <summary>
/// What is known of one chunk of a CSV file's tree from its text alone, kept with the chunk: which of its records are
/// rows, and what kinds of text its columns hold. A chunk never changes, and an edit of the file leaves all but one or
/// two chunks as they were. (What is worked out of its cells, the cells themselves too, is kept by the units of the
/// book, chunk by chunk: DESIGN.md §11.3, §11.5.)
/// </summary>
internal sealed class ChunkCells(GreenRecord[] rows, int[] wide, int width, bool skipsHeader)
{
    /// <summary>The records that are rows: not the header, not blank, not wider than the header.</summary>
    public GreenRecord[] Rows => rows;

    /// <summary>The positions in the chunk of records with more fields than the header has columns.</summary>
    public int[] Wide => wide;

    /// <summary>What the rows were picked for: the number of columns, and whether the chunk's first record is the header.</summary>
    public bool Fits(int columns, bool header) => width == columns && skipsHeader == header;

    /// <summary>
    /// The kinds of text a column of the file holds here (bits of <see cref="Workbook.RawKind"/>), by its position: read
    /// until it is text whatever the rest holds, so all of them only for a column of one kind.
    /// </summary>
    public Dictionary<int, int> Kinds { get; } = new();
}

/// <summary>
/// The values of one column in one chunk: each different one once, in the order they first appear
/// (<see cref="Distinct"/>: the text of the cell for a column of the data, the value for a calculated
/// one), a row that holds each (<see cref="FirstRow"/>, from 0 in the chunk), and for every row
/// which of them it holds (<see cref="Local"/>).
/// </summary>
internal sealed record ChunkKeys(object[] Distinct, int[] FirstRow, int[] Local);

/// <summary>
/// Numbers added up for one group, and times put in order (their first and last: `min(日時)`, `max(日時)`).
/// <see cref="Dirty"/>: something in it is neither a plain number of the one unit nor a time, so the rows must be gone
/// through one by one.
/// </summary>
internal struct GroupTotal
{
    public bool Dirty, Percent, Plain;   // (Plain: every number a plain one, a year: what min and max of them are)
    public decimal Sum, Min, Max;
    public int Count, Rows, Times;
    public DateTime First, Last;
    public Unit? Unit;

    public void Add(DateTime t)
    {
        (First, Last) = Times == 0 ? (t, t) : (t < First ? t : First, t > Last ? t : Last);
        Times++;
    }

    public void Add(NumberValue n)
    {
        if (Count > 0 && !Soro.Unit.Compatible(Unit!, n.Unit)) { Dirty = true; return; }
        (Min, Max) = Count == 0 ? (n.N, n.N) : (Math.Min(Min, n.N), Math.Max(Max, n.N));
        Percent = Count == 0 ? n.Percent : Percent && n.Percent;
        Plain = Count == 0 ? n.Plain : Plain && n.Plain;
        Unit = Count == 0 ? n.Unit : Soro.Unit.Pick(Unit!, n.Unit);
        try { Sum += n.N; } catch (OverflowException) { Dirty = true; return; }     // (said row by row)
        Count++;
    }

    public void Add(in GroupTotal other)
    {
        Rows += other.Rows;
        Dirty |= other.Dirty;
        if (other.Times > 0)
        {
            (First, Last) = Times == 0 ? (other.First, other.Last) : (other.First < First ? other.First : First, other.Last > Last ? other.Last : Last);
            Times += other.Times;
        }
        if (other.Count == 0) return;
        if (Count > 0 && !Soro.Unit.Compatible(Unit!, other.Unit!)) { Dirty = true; return; }
        (Min, Max) = Count == 0 ? (other.Min, other.Max) : (Math.Min(Min, other.Min), Math.Max(Max, other.Max));
        Percent = Count == 0 ? other.Percent : Percent && other.Percent;
        Plain = Count == 0 ? other.Plain : Plain && other.Plain;
        Unit = Count == 0 ? other.Unit : Soro.Unit.Pick(Unit!, other.Unit!);
        try { Sum += other.Sum; } catch (OverflowException) { Dirty = true; return; }
        Count += other.Count;
    }
}

/// <summary>
/// The numbers of one column in one chunk. <paramref name="Clean"/>: every cell is a number, all of
/// one unit; when it is not, nothing here is used and the cells are gone through one by one.
/// </summary>
internal sealed record Subtotal(bool Clean, decimal Sum, int Count, decimal Min, decimal Max, Unit Unit, bool Percent, bool Plain = false);

/// <summary>
/// Of the table between a `compare` and its two tables: the two, the row of each that stands in each of its rows (-1:
/// none), and what is held against what (a column of the one, a column of the other, by the name it is said to differ
/// under; with a condition, they may be so far apart). DESIGN.md §11.248.
/// </summary>
public sealed record Compared(TableData Left, TableData Right, string LeftName, string RightName, int[] LeftRows, int[] RightRows,
    IReadOnlyList<(string Name, Column Left, Column Right, Syntax.Formula? Near)> Held, IReadOnlyList<string> LeftOnly, IReadOnlyList<string> RightOnly, IReadOnlyList<string> Except);

/// <summary>
/// What a row of a table is: found once for a table, where it is first asked (Workbook.RowsOf), and read from there by
/// whatever asks. It was asked of the table's flags and by walking to what it is made from, each place for itself, and
/// a table whose shape was changed (a pair with a `where`, a table made from a pivot) was told differently from place
/// to place. DESIGN.md §11.468.
/// </summary>
/// <param name="Pair">The pair its rows are rows of: itself, or the one it is made from, by the names the book says (`table 未完 from ジョブ`). Null: none.</param>
/// <param name="Pivot">The pivot its rows are rows of: itself, or the one it takes its rows from (`table 多い from 日別`), each the time from the first of the rows behind it to the last. Null: none, or the pivot could not be made.</param>
/// <param name="RunBehind">Of a pair of runs, a subset of one, or the rows of one its `where` keeps: the table whose rows the runs are made of. Each row is its run, a group of rows there. Null: any other table.</param>
/// <param name="Written">The pair the table is, as the book wrote it: itself, or, of a pair with a `where`, the pair with every row. Null: no pair.</param>
/// <param name="Kind">What the table's own rows are made of: rows of their own, the groups of a pivot, the rows of two tables held against each other.</param>
internal sealed record RowsAre(TableData? Pair, TableData? Pivot, TableData? RunBehind, TableData? Written, RowKind Kind)
{
    /// <summary>
    /// Whether a row is a time from one moment to another, not one moment: a row of a pair or of a pivot, and of a table
    /// that takes its rows from one. What is asked `after` such a row is after it ended, and it is no line of a file.
    /// </summary>
    public bool Spans => Pivot != null || Pair != null;

    /// <summary>
    /// Whether a row is a group of rows of another table: a pivot's, a run's (and of a subset of a pair of runs, or the
    /// rows of one its `where` keeps). An aggregate that names no table is of that group on such a row, wherever the row is read.
    /// </summary>
    public bool Groups => Kind == RowKind.Groups || RunBehind != null;
}

/// <summary>What the rows of a table are made of (<see cref="RowsAre.Kind"/>).</summary>
internal enum RowKind
{
    /// <summary>Rows of its own, or of the table it is made from: each has its cells, and a condition written of them is read on each.</summary>
    Plain,
    /// <summary>A pivot that was made: each row stands for the rows of its source behind it.</summary>
    Groups,
    /// <summary>A compare: each row is a row of one table beside the row of the other that goes with it, or one of either alone.</summary>
    Compared,
}

public sealed class TableData(TableDecl decl)
{
    public string Name => Decl.Name;
    public TableDecl Decl => decl;

    /// <summary>Of the table between a `compare` and its two tables: what is held against what. Null: of any other table.</summary>
    public Compared? Compared { get; internal set; }
    /// <summary>Whether it is the table between a `compare` and its two tables (its <see cref="Compared"/> null: the two could not be put beside each other).</summary>
    public bool Compares { get; internal set; }
    public List<Column> Columns { get; } = [];
    public List<Column> Keys { get; } = [];
    public int RowCount { get; internal set; }

    /// <summary>
    /// The columns shown, in the order they are shown: all of them, unless the table says which
    /// (`show A, B`). A column that is not shown is still a column: formulas, pivots and checks use it.
    /// </summary>
    /// (Never one the book works out for itself, `sort: …`, `by: …`, `time: began`: whoever lists a table's columns to
    /// a reader lists these, and none of them has to know of those. A compare of two pivots showed `time: began` of each,
    /// and a `show *` took it. BookParser.Worked.)
    public IReadOnlyList<Column> Shown => _visible ?? Unworked();

    /// <summary>The columns the table says it shows (`show`, `hide`, what the table it is made from shows); null: all of them.</summary>
    internal List<Column>? Visible
    {
        get => _visible;
        set => _visible = value != null && value.Exists(WorkedOut) ? [.. value.Where(c => !WorkedOut(c))] : value;
    }
    List<Column>? _visible;

    static bool WorkedOut(Column c) => Syntax.BookParser.Worked(c.Name);

    // All the columns but those the book works out for itself: the list itself where there is none (as of most tables).
    Tuple<int, IReadOnlyList<Column>>? _unworked;
    IReadOnlyList<Column> Unworked()
    {
        var known = _unworked;
        if (known == null || known.Item1 != Columns.Count)
            _unworked = known = Tuple.Create(Columns.Count, Columns.Exists(WorkedOut) ? [.. Columns.Where(c => !WorkedOut(c))] : (IReadOnlyList<Column>)Columns);
        return known.Item2;
    }

    /// <summary>
    /// For a table made from another with `where` or `sort`: the row of that table each of its rows is
    /// (null: the same rows, in the same order).
    /// </summary>
    internal int[]? RowMap { get; set; }

    /// <summary>The row of the table this one is made from that a row of this one is.</summary>
    public int SourceRow(int row) => RowMap == null ? row : RowMap[row];

    // (Whether its rows are some of the source's, each once, in their order: 0 not yet looked at, 1 so, -1 not.)
    int _inOrder;

    /// <summary>Whether its rows are some of its source's, each once, in the order they are there.</summary>
    internal bool InSourceOrder
    {
        get
        {
            if (_inOrder == 0)
            {
                bool so = true;
                if (RowMap is { } map)
                    for (int i = 0; i < map.Length && so; i++) so = map[i] >= (i == 0 ? 0 : map[i - 1] + 1);
                _inOrder = so ? 1 : -1;
            }
            return _inOrder > 0;
        }
    }

    /// <summary>Of a table whose rows are some of its source's in their order: the row a row of the source is (-1: none).</summary>
    internal int RowOf(int sourceRow) => RowMap == null ? sourceRow : Array.BinarySearch(RowMap, sourceRow) is >= 0 and var at ? at : -1;

    /// <summary>
    /// Whether the rows are those of its source that <see cref="KeptBy"/> keeps (all of them when it is null), in any
    /// order: chosen by `where` and `sort` alone, not by `top`, a `join` or a column of its own (DESIGN.md §11.48). What
    /// does not hang on the order of the rows is then worked out in the chunks of the file's table under it (see
    /// Workbook.OverFile), chunk by chunk (§11.10).
    /// </summary>
    internal bool Keeps { get; set; }
    internal Syntax.Formula? KeptBy { get; set; }

    /// <summary>Of a table over a file's table (Workbook.OverFile): for each row of that one, the row here (-1: none). Made when asked for.</summary>
    internal int[]? FromFile;

    /// <summary>Where the rows come from, for the report: file names or the source table.</summary>
    public string Origin { get; internal set; } = "";

    public TableData? Source { get => _source; internal set { _source = value; RowsKnown = null; } }
    TableData? _source;

    /// <summary>
    /// What a row of the table is, once found (Workbook.RowsOf, the one place that finds it and the one that reads this);
    /// null: not looked at yet, or the table has been given another source, other groups or another run since.
    /// </summary>
    internal RowsAre? RowsKnown;

    /// <summary>
    /// Of a pair of runs (and the table its `where` is asked in): the pair. Each of its rows is the rows of its run in
    /// <see cref="Source"/>, which an aggregate that names no table goes over (Workbook.RunRows). Null: any other table.
    /// </summary>
    internal Syntax.TableDecl? RunsOf { get => _runsOf; set { _runsOf = value; RowsKnown = null; } }
    Syntax.TableDecl? _runsOf;

    /// <summary>
    /// The table without a name that a table's `where` and `sort` are asked in (Workbook.OwnColumns): the rows of
    /// <see cref="Source"/>, each at its place there, with the columns the table calculates for them. It has the
    /// table's name, and a row of it is a row of its source: named so where it asks as a row (`after this`).
    /// </summary>
    internal bool Among { get; set; }

    /// <summary>
    /// Of a table that reads a file (or has rows in the book) and chooses some of them (`where`, `sort`, `top`): the table
    /// without a name that reads them, with its columns, which this one is made from (DESIGN.md §11.47). A column, a row
    /// or a cell of its data is changed there. Null for any other table.
    /// </summary>
    public TableData? Reads { get; internal set; }

    /// <summary>The table whose rows are those of its file, one for one: itself, or the one it <see cref="Reads"/>.</summary>
    public TableData Own => Reads ?? this;

    /// <summary>For one of the sources of a table that has several (`from "web.log" as web, …`): the name it has there.</summary>
    internal string? PartAlias { get; set; }

    /// <summary>For a pivot: which rows of the source table stand behind each of its rows and cells.</summary>
    internal Workbook.PivotGroups? Groups { get => _groups; set { _groups = value; RowsKnown = null; } }
    Workbook.PivotGroups? _groups;

    public Dictionary<string, Value> Totals { get; } = new();

    /// <summary>The CSV files a table reads.</summary>
    internal List<string> Files = [];
    /// <summary>The files the table reads its rows from (none: its rows are written in the book, or it is made from another table).</summary>
    public IReadOnlyList<string> FilesRead => Files;

    /// <summary>Of a table that reads text files in a way of its own (a pattern, widths): for each file, the CSV file made of it.</summary>
    internal System.Collections.Concurrent.ConcurrentDictionary<string, string> Made { get; } = new(Workbook.PathComparer);

    /// <summary>
    /// Of a table of several files: those that name other columns than the table has of them all, each read from a copy
    /// with the table's columns (<see cref="ColumnsByName"/>): a cell of one is not written from the book.
    /// </summary>
    internal HashSet<string> ByName { get; } = new(Workbook.PathComparer);

    /// <summary>For a table that reads CSV files: the pieces of the files' trees the rows come from, in order.</summary>
    internal List<Segment> Segments = [];

    /// <summary>For a table that reads CSV files: the record of a row, in its chunk.</summary>
    internal GreenRecord RecordAt(int row)
    {
        var layout = CellLayout;
        int block = layout.Find(row, out int at);
        return layout.Chunks![block].Rows[at];
    }

    CellStore.Layout? _layout;

    /// <summary>How the cells of its columns are cut into blocks: one for each chunk of a file's table, else one.</summary>
    internal CellStore.Layout CellLayout
    {
        get
        {
            if (_layout == null || _layout.Count != RowCount) _layout = Segments.Count > 0 ? CellStore.Layout.Of(Segments, RowCount) : CellStore.Layout.One(RowCount);
            return _layout;
        }
    }

    HashSet<ChunkCells>? _chunks;

    /// <summary>Whether one of the chunks its rows come from is this one.</summary>
    internal bool HasChunk(ChunkCells chunk)
    {
        var chunks = Volatile.Read(ref _chunks);
        if (chunks == null || chunks.Count != Segments.Count) Volatile.Write(ref _chunks, chunks = new HashSet<ChunkCells>(Segments.Select(s => s.Cells), ReferenceEqualityComparer.Instance));
        return chunks.Contains(chunk);
    }

    /// <summary>
    /// For a table that reads a large file (one of its files or more: see <see cref="Segment.Outlined"/>): for each row,
    /// the place of its record in its file; and the fields the book does not speak of, which are left aside (read from
    /// the disk a screen at a time). Null and empty when every file is read whole.
    /// </summary>
    internal int[]? RecordOf;
    /// <summary>Whether a file of the table is read in outline (see <see cref="RecordOf"/>).</summary>
    internal bool Outlined => RecordOf != null;
    internal HashSet<int> Aside = [];

    /// <summary>For a table written in the book: the statement of each row.</summary>
    internal List<Statement> InlineRows = [];

    internal bool Built;

    // Not made, as it stands in a ring of tables made from each other (SR215 at its line): Built with no rows.
    internal bool InRing;

    // What the rows of a pivot are put in order by: its `sort`, without what is calculated along that very order
    // (SR234, said at its line). Null until the pivot is made: its `sort` as it is written.
    internal List<(string Name, bool Descending)>? SortBy;

    /// <summary>
    /// What the units of the calculation know the table by: its name, or, for a table the book makes of its own (a source
    /// of a table of several, the rows a pivot's `where` keeps, a table between), a name of its own. Null: a table made to
    /// look at another after the book is calculated.
    /// </summary>
    internal string? Key;

    /// <summary>The book whose units know the table by its <see cref="Key"/>.</summary>
    internal Workbook? Book;

    /// <summary>The unit of its rows: what its cells, and whatever counts its rows, read.</summary>
    internal Calc? Rows;

    /// <summary>The unit of the index of its rows by their keys, once a key is looked up.</summary>
    internal Calc? Index;

    // A formula looks a column up by name for every cell it calculates: by a table, made again when a column is added.
    // (Put in its place once it is whole, with how many columns it is of: a table looked at in the preview is asked by two
    // threads at once, and one that came while it was being filled was told that a column is not there. DESIGN.md §11.391.)
    Tuple<int, Dictionary<string, Column>>? _byName;

    /// <summary>
    /// The column of a name, as a formula or a line of the book looks for it. Found none, that is noted to the unit of
    /// the calculation being made (Workbook.NoColumn): the name is then a value's or a table's or nobody's, until the
    /// table has a column of it.
    /// </summary>
    public Column? Find(string name)
    {
        var column = Lookup(name);
        if (column == null) Workbook.NoColumn(this, name);
        else if (RowCount == 0) Workbook.HasColumn(this, name);
        return column;
    }

    /// <summary>
    /// The columns one may write by their names: all but those a pair or a pivot has the table calculate for it, which go
    /// by names nobody writes (ColDecl.As). For what lists a table's columns to choose from.
    /// </summary>
    // (Nor what a `sort` works out, `sort: len(名前)`: no name the book writes. DESIGN.md §11.341.)
    public IEnumerable<Column> Sayable => Columns.Where(c => (c.Decl?.For == null || c.There != null) && !Syntax.BookParser.Worked(c.Name));

    /// <summary>The column of a name, looked up by the calculation itself: noted to nobody.</summary>
    internal Column? Lookup(string name)
    {
        var known = _byName;
        if (known == null || known.Item1 != Columns.Count)
        {
            var names = new Dictionary<string, Column>(Columns.Count);
            foreach (var c in Columns) names.TryAdd(c.Name, c);
            foreach (var c in Columns) if (c.There != null) names.TryAdd(c.There, c);
            _byName = known = Tuple.Create(Columns.Count, names);
        }
        return known.Item2.GetValueOrDefault(name);
    }
}
