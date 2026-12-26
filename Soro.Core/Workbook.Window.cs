using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    // ---- prev and next over the chunks of a file's table (DESIGN.md §11.49) ----
    //
    // `next(x where 条件 by g)` on a row is `x` on the first row after it of the same g for which 条件 holds. When that row
    // is in the row's chunk, the answer is of the chunk alone; when not, it came from outside the chunk: the first such row
    // of a chunk after it (of `prev`, the last of one before). What came from outside is told again in another version and
    // compared as a value, so that the cells of a chunk that stayed are those of the version before.

    // What a chunk knows for the windows of one `by` and one `where`: the group of each row (none without `by`), of each
    // group the rows that count, from 0 in the chunk, in order, and the kinds of value each column of `by` holds there.
    // Untold: a row whose group cannot be said here (a cell that failed, a row of a table), or whose condition is neither
    // true nor false (then the windows are worked out over the whole table, as they were).
    // With `sort` (DESIGN.md §11.57): the key of each row, the rows that count in the order of the keys (a key the same, in
    // the order of the rows, as the window sorts them), and of each group all its rows in that order.
    sealed record WindowChunk(string[]? Groups, Dictionary<string, int[]> Counting, string[] Kinds, bool Untold,
        Value[]? Keys = null, Dictionary<string, int[]>? Ordered = null);

    static readonly WindowChunk UntoldChunk = new(null, [], [], true);

    // A row in the order of a window with `sort`: its key, then where it is in the table; and the chunk it is of. (Keys
    // that can be compared: the index has seen to it.)
    readonly record struct Edge(Value Key, int Row, int Chunk = -1)
    {
        public static int Compare(Edge a, Edge b) => Before(a.Key, a.Row, b.Key, b.Row);
    }

    // Where the answer on a row of a window with `sort` is: a row (from 0) of a chunk, and where it is in this version's
    // table; none, no chunk. (Compared as Answers says.)
    readonly record struct AnswerPlace(ChunkCells? Chunk, int I, int Row);

    // Of a chunk whose rows of some group are not apart from other chunks', where the answer on each of its rows is (a
    // row of a group that is apart: unset, as it is said otherwise), and the answer, where it is of another chunk (of
    // this one, worked out by the cell, which reads it). Carried as a value: the same, place by place and answer by answer.
    sealed record Answers(AnswerPlace[] Of, Value?[] Came) : Value
    {
        // (Of the same chunk: an answer of another chunk the same when it is the same value, wherever it is now; one of this
        // chunk, the same row of it; none, none.)
        public bool Equals(Answers? other)
        {
            if (other is null || Of.Length != other.Of.Length) return false;
            for (int i = 0; i < Of.Length; i++)
            {
                if (Came[i] is { } a) { if (other.Came[i] is not { } b || !SameValue(a, b)) return false; }
                else if (other.Came[i] != null || (Of[i].Chunk == null) != (other.Of[i].Chunk == null) || Of[i].I != other.Of[i].I) return false;
            }
            return true;
        }
        public override int GetHashCode() => Of.Length;
    }

    static int Before(Value a, int ra, Value b, int rb) => Order(a, b) is int o && o != 0 ? o : ra.CompareTo(rb);

    // How many edges, in order, come before one (or are it, too); of those from lo on, all of those before lo do.
    static int Under(Edge[] edges, Edge e, bool orIt, int lo = 0)
    {
        int hi = edges.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1, o = Edge.Compare(edges[mid], e);
            if (o < 0 || orIt && o == 0) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    // The kind of a key a window may sort by over the chunks; null, one it does not: empty, failed, true or false. (Kinds
    // that cannot all be compared with one another are said by the index, KindsMatch, as Order compares them.)
    static string? SortKind(Value v) => v switch
    {
        TextValue => "text",
        DateValue or DateTimeValue => "moment",
        // (A length of time and a number in s, ms, min, h or d are put in one order, by their seconds: Order.)
        SpanValue => "span of time",
        MonthValue => "month",
        NumberValue n => n.Unit.IsAny ? "number" : SecondsOf(n) != null ? "number of time" : $"number in {n.Unit}",
        _ => null,
    };

    // Whether the kinds of the keys a window sorts by can all be put in one order, as Order holds one against another:
    // the same kind, a length of time with numbers of time, and either with a nought of no unit yet ("number").
    static bool SortKindsMatch(HashSet<string> kinds) =>
        kinds.All(k => k == "number" || k.EndsWith(" of time", StringComparison.Ordinal)) || KindsMatch(kinds);

    // What came to a chunk from outside it, for a window (the call is the same one in a version that keeps the column's
    // formula):
    //   Chunks   whether the window was worked out over the chunks (no group)
    //   Beyond   for a group, the row that counts of another chunk next to them
    // and with `sort` (DESIGN.md §11.57):
    //   Apart    for a group, whether no row that counts of another chunk comes among them
    //   Across   of the groups that are not (no group), where the answer on each row is: its value is read from its cell,
    //            as a cell reads another's
    enum Came { Chunks, Beyond, Apart, Across }

    sealed class WindowCarry(CallExpr call, Formula formula, string? group, Came came = Came.Chunks)
    {
        public CallExpr Call => call;
        public Formula Formula => formula;
        public string? Group => group;
        public Came What => came;
        public override bool Equals(object? other) =>
            other is WindowCarry w && ReferenceEquals(w.Call, call) && w.Group == group && w.What == came;
        public override int GetHashCode() => HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(call), group, came);
    }

    // Of a version, for one window over a file's table: what each chunk knows, of each group the chunks that have rows
    // that count (in order), and what came from outside each chunk for a group, told once.
    // With `sort`: of each group, the first and the last row that counts of each chunk that has one, each in order; of a
    // chunk and a group, whether it is apart from the others; of a group that is not, all its rows that count, in order;
    // and of a chunk, where the answers on its rows of such groups are. Each told once.
    // What the index of the version before put in order and found (DESIGN.md §11.58): of a chunk the same in this version,
    // as it is of the chunks alone, it is taken where nothing that moved comes near it.
    sealed class WindowIndex(WindowChunk[] chunks, Dictionary<string, List<int>> having, Dictionary<string, (Edge[] Firsts, Edge[] Lasts)>? ends,
        int[] at, ChunkCells[] cells, WindowIndex? before = null)
    {
        public WindowChunk[] Chunks => chunks;
        public Dictionary<string, List<int>> Having => having;
        public Dictionary<string, (Edge[] Firsts, Edge[] Lasts)>? Ends => ends;
        public readonly Dictionary<(int Chunk, string Group), Value> Beyond = [];
        public readonly Dictionary<(int Chunk, string Group), bool> Apart = [];
        public readonly Dictionary<string, Edge[]> All = [];
        public readonly Dictionary<int, AnswerPlace[]> Places = [];
        public readonly Dictionary<int, Answers> Across = [];
        // Of each group put in order, the rows that count that moved since the version before, in order: those of a chunk
        // that is not the same, as they were there and as they are here.
        public readonly Dictionary<string, Edge[]> Moved = [];
        // (What it held, not the index itself: that would hold the one before it, and so on.)
        public readonly WindowWas? Was = before?.Held();

        WindowWas Held() { lock (Beyond) return new(chunks, at, cells, new(All), new(Apart), new(Places)); }

        // Whether a chunk is the same one as in the version before: the same unit, the same cells, at the same rows.
        public bool Same(int k) =>
            Was is { } was && k < was.Chunks.Length && k < chunks.Length && ReferenceEquals(was.Chunks[k], chunks[k]) && ReferenceEquals(was.Cells[k], cells[k]) && was.At[k] == at[k];

        // Whether every chunk is the same one as in the version before.
        public bool AllSame => Was is { } was && was.Chunks.Length == chunks.Length && Enumerable.Range(0, chunks.Length).All(Same);
    }

    sealed record WindowWas(WindowChunk[] Chunks, int[] At, ChunkCells[] Cells, Dictionary<string, Edge[]> All,
        Dictionary<(int Chunk, string Group), bool> Apart, Dictionary<int, AnswerPlace[]> Places);

    readonly Dictionary<(TableData Table, CallExpr Call), WindowIndex?> _windowIndexes = [];

    // The indexes of windows with `sort` of the version before, by the table's name and the call (the same one in a version
    // that keeps the column's formula); and those it was handed, of a window it made none of (a version given up). What
    // the index puts in order is of its chunks alone: when they are the same, it is taken, not put in order again.
    Dictionary<(string Table, CallExpr Call), WindowIndex>? _windowsBefore;

    static Dictionary<(string Table, CallExpr Call), WindowIndex> WindowsHanded(Workbook previous)
    {
        var handed = previous._windowsBefore == null ? new Dictionary<(string, CallExpr), WindowIndex>() : new(previous._windowsBefore);
        lock (previous._windowIndexes)
            foreach (var ((t, call), index) in previous._windowIndexes)
                if (index?.Ends != null) handed[(t.Name, call)] = index;
        return handed;
    }
    readonly HashSet<(TableData Table, CallExpr Call)> _windowsIndexed = [];

    // A window that may be worked out over the chunks: prev or next, in the order of the rows or of a column (`sort`), over
    // a file's table whose chunks are its blocks.
    static bool OverChunks(CallExpr call, TableData t) =>
        call is { Name: "prev" or "next", Arg: not null, Desc: false }
        && t is { Key: not null, Rows: not null, Segments.Count: > 0 } && t.CellLayout.Chunks != null
        && AllFound(call.By, t) && (call.Sort == null || t.Find(call.Sort) != null);

    // (Asked at every row of a window's cells: without a closure. DESIGN.md §11.59.)
    static bool AllFound(IReadOnlyList<string> names, TableData t)
    {
        foreach (var name in names) if (t.Find(name) == null) return false;
        return true;
    }

    // The group a value of a column of `by` puts a row in, and the kind of value it is; null, one it does not say here.
    // As Aggregate matches them (DESIGN.md §11.52): the first column by its index (Matching), where an empty cell is not
    // the empty text; the others row by row (Equal), where it is. A number by its amount, whatever its digits after the
    // point; a date by the moment it starts, as a date and time is. Kinds that cannot be matched with one another are
    // said by the index (KindsMatch), as Aggregate would say them. (A text without the letter the columns are joined by,
    // Escaped: ("a␟tb", "c") and ("a", "b␟tc") were one group. Code review of 2026-12-22, 2.)
    static (string Group, string? Kind)? GroupOf(Value v) => v switch
    {
        EmptyValue or TextValue { S.Length: 0 } => ("e", null),
        TextValue text => ("t" + Escaped(text.S), "text"),
        NumberValue n => ("n" + Amount(InSeconds(n).N), MatchKind(n, n)),
        DateValue or DateTimeValue => ("T" + Moment(v)!.Value.Ticks, "moment"),
        MonthValue m => ($"m{m.Year}-{m.Month}", "month"),
        SpanValue s => ("n" + Amount(Seconds(s).N), MatchKind(s, s)),
        BoolValue b => (b.B ? "b1" : "b0", "bool"),
        _ => null,
    };

    // A number's amount as text, the same for 2 and 2.00.
    static string Amount(decimal n)
    {
        var s = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (s.Contains('.')) s = s.TrimEnd('0').TrimEnd('.');
        return s == "-0" ? "0" : s;
    }

    // Whether the kinds a column of `by` holds can all be matched with one another, as Matching asks of an index: the same
    // kind, or numbers of one unit with numbers of none. (Then Equal, row by row, matches them too, and says nothing wrong.)
    static bool KindsMatch(HashSet<string> kinds) =>
        kinds.Count <= 1 || kinds.Count == 2 && kinds.Contains("number") && kinds.All(k => k.StartsWith("number", StringComparison.Ordinal));

    // The cell of a window on the row of a cell being worked out, over the chunks; null when it cannot be (worked out as
    // it always was).
    Value? WindowByChunks(CallExpr call, Ctx ctx)
    {
        if (ctx.Table is not { } t || ctx.Pivot != null) return null;
        if (_making is not { Key: CellsKey } making || !ReferenceEquals(_makingTable, t) || _makingRow != ctx.Row) return null;
        // (What the unit took at the first of its rows of this chunk; or, at the first, taken now. DESIGN.md §11.59.)
        if (WindowTook.Of(making, call, ctx.Row) is not { } took)
        {
            if (!OverChunks(call, t)) return null;
            // (Beside others, as a cell of a column worked out side by side: once the index is made, by the block of the column
            // worked out alone first. What a cell reads and what came to it are noted to its stand-in, and merged: DESIGN.md §11.54.)
            if (t_beside != null) lock (_windowIndexes) if (!_windowIndexes.ContainsKey((t, call))) Alone("making the index of a window over the chunks of a file's table");
            if (WindowIndexOf(t, call, ctx.Formula) is not { } index) return null;
            int at = t.CellLayout.Find(ctx.Row, out _);
            var segment = t.Segments[at];
            took = new WindowTook(call, index, at, segment, WindowChunkOf(t, segment, call, ctx.Formula));
            WindowTook.Keep(making, took);
            making.Carry(segment.Cells, new WindowCarry(call, ctx.Formula, null), BoolValue.True);
        }
        // (Which rows the table has: those of this chunk, and what came from outside it, said below.)
        Note(t.Rows, row: true);
        var (s, k, chunk) = (took.Segment, took.K, took.Known);
        int i = ctx.Row - s.FirstRow;
        string group = chunk.Groups?[i] ?? "";
        if (call.Sort != null)
        {
            // (In the order of the keys, the rows of another chunk may come among those of this one: then the answer is
            // looked for among all the rows of the group, and where it is, carried for the chunk; its value is read from
            // there, as a cell reads another's. DESIGN.md §11.57.)
            if (!took.Carried.TryGetValue((group, Came.Apart), out var apartly))
                apartly = took.Carry(making, ctx.Formula, group, Came.Apart, BoolValue.Of(Apart(t, took.Index, k, group)!.Value));
            if (apartly is BoolValue { B: false })
            {
                if (!took.Carried.TryGetValue((null, Came.Across), out var across))
                    across = took.Carry(making, ctx.Formula, null, Came.Across, AcrossOf(t, took.Index, call, ctx.Formula, k));
                var answers = (Answers)across;
                var place = answers.Of[i];
                return place.Chunk == null ? EmptyValue.NoRow : answers.Came[i] ?? Eval(call.Arg!, ctx.Inner(t, place.Row));
            }
            var keys = chunk.Keys!;
            if (chunk.Counting.TryGetValue(group, out var sorted))
            {
                // Where this row comes among those that count: the first not before it.
                int lo = 0, hi = sorted.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi) >> 1;
                    if (Before(keys[sorted[mid]], sorted[mid], keys[i], i) < 0) lo = mid + 1; else hi = mid;
                }
                int j = call.Name == "next" ? (lo < sorted.Length && sorted[lo] == i ? lo + 1 : lo) : lo - 1;
                if (j >= 0 && j < sorted.Length) return Eval(call.Arg!, ctx.Inner(t, s.FirstRow + sorted[j]));
            }
        }
        else if (chunk.Counting.TryGetValue(group, out var rows))
        {
            // The rows that count by their place in the chunk: the last before this row, the first after it.
            int found = Array.BinarySearch(rows, i);
            int j = call.Name == "next" ? (found >= 0 ? found + 1 : ~found) : (found >= 0 ? found - 1 : ~found - 1);
            if (j >= 0 && j < rows.Length) return Eval(call.Arg!, ctx.Inner(t, s.FirstRow + rows[j]));
        }
        if (took.Carried.TryGetValue((group, Came.Beyond), out var beyond)) return beyond;
        return took.Carry(making, ctx.Formula, group, Came.Beyond, Beyond(t, took.Index, call, ctx.Formula, k, group));
    }

    // What the cells of a column (a unit) took for a window at the first of their rows of a chunk, for the others there
    // (DESIGN.md §11.59): the version's index, what the chunk knows, and what came to it from outside, each carried once.
    // All are the same at every row of the chunk in a version: the index and the chunk's unit are one a version, and of
    // what is carried, the first value stays. One for each window of the unit, of the chunk it was asked at last.
    sealed class WindowTook(CallExpr call, WindowIndex index, int k, Segment segment, WindowChunk known)
    {
        public WindowIndex Index => index;
        public int K => k;
        public Segment Segment => segment;
        public WindowChunk Known => known;
        public readonly Dictionary<(string? Group, Came What), Value> Carried = [];

        public static WindowTook? Of(Calc making, CallExpr call, int row)
        {
            if (making.Windows is List<WindowTook> took)
                foreach (var w in took)
                    if (ReferenceEquals(w.Call, call)) return row >= w.Segment.FirstRow && row < w.Segment.FirstRow + w.Segment.Cells.Rows.Length ? w : null;
            return null;
        }

        public static void Keep(Calc making, WindowTook now)
        {
            var took = (List<WindowTook>)(making.Windows ??= new List<WindowTook>());
            took.RemoveAll(w => ReferenceEquals(w.Call, now.Call));
            took.Add(now);
        }

        CallExpr Call => call;

        public Value Carry(Calc making, Formula formula, string? group, Came what, Value value)
        {
            making.Carry(segment.Cells, new WindowCarry(call, formula, group, what), value);
            return Carried[(group, what)] = value;
        }
    }

    // What a chunk knows for a window: a unit of the chunk, which the windows of the same `by` and `where` share.
    WindowChunk WindowChunkOf(TableData t, Segment s, CallExpr call, Formula formula)
    {
        var by = call.By.Select(name => t.Find(name)!).ToArray();
        var sort = call.Sort == null ? null : t.Find(call.Sort)!;
        string what = string.Join(",", call.By) + (call.Sort == null ? "" : " sort " + call.Sort);
        return OfChunk(t, s, ("window", what, call.Where == null ? "" : formula.Words(call.Where)), () =>
        {
            int count = s.Cells.Rows.Length;
            var groups = by.Length == 0 ? null : new string[count];
            var counting = new Dictionary<string, List<int>>();
            var kinds = new HashSet<(int By, string Kind)>();
            var keys = sort == null ? null : new Value[count];
            for (int i = 0; i < count; i++)
            {
                int row = s.FirstRow + i;
                At(t, row);
                string group = "";
                for (int b = 0; b < by.Length; b++)
                {
                    if (GroupOf(Read(t, row, by[b])) is not { } of) return UntoldChunk;
                    if (of.Kind != null) kinds.Add((b, of.Kind));
                    group = b == 0 ? of.Group : group + "\u001f" + of.Group;
                }
                if (groups != null) groups[i] = group;
                if (keys != null)
                {
                    var key = Read(t, row, sort!);
                    if (SortKind(key) is not { } kind) return UntoldChunk;
                    kinds.Add((-1, kind));
                    keys[i] = key;
                }
                if (call.Where != null)
                {
                    if (Chooses(Eval(call.Where, RowCtx(t, row, formula, null))) is not BoolValue b) return UntoldChunk;
                    if (!b.B) continue;
                }
                if (!counting.TryGetValue(group, out var list)) counting[group] = list = [];
                list.Add(i);
            }
            Dictionary<string, int[]>? ordered = null;
            if (keys != null)
            {
                // (Keys that cannot all be compared here: Order cannot put them in order.)
                if (!SortKindsMatch([.. kinds.Where(k => k.By < 0).Select(k => k.Kind)])) return UntoldChunk;
                int InOrder(int a, int b) => Before(keys[a], a, keys[b], b);
                foreach (var list in counting.Values) list.Sort(InOrder);
                var all = new Dictionary<string, List<int>>();
                for (int i = 0; i < count; i++)
                {
                    string group = groups?[i] ?? "";
                    if (!all.TryGetValue(group, out var list)) all[group] = list = [];
                    list.Add(i);
                }
                ordered = [];
                foreach (var (group, list) in all)
                {
                    list.Sort(InOrder);
                    ordered[group] = [.. list];
                }
            }
            return new WindowChunk(groups, counting.ToDictionary(p => p.Key, p => p.Value.ToArray()), [.. kinds.Select(k => (k.By < 0 ? "s:" : $"{k.By}:") + k.Kind).Order(StringComparer.Ordinal)], false, keys, ordered);
        });
    }

    // Of this version, what every chunk knows for a window, put together; null when the window is not to be worked out
    // over the chunks (a chunk untold, one in two places, or the window asked for while its index is made). What it reads
    // is noted to none: what came from outside a chunk is noted as a value, by the cells it came to.
    WindowIndex? WindowIndexOf(TableData t, CallExpr call, Formula formula)
    {
        var at = (t, call);
        lock (_windowIndexes)
        {
            if (_windowIndexes.TryGetValue(at, out var known)) return known;
            if (!_windowsIndexed.Add(at)) return null;
        }
        // (The column it answers with, worked out first, side by side, when that cannot read a cell being worked out: a cell
        // of a window beside others reads it at other rows, which it may not work out, DESIGN.md §11.55.)
        if (call.Arg is PathExpr { Segs: [NameSeg answer] } && t.Find(answer.Name) is { } column && Free(t, column, [])) AllCells(t, column);
        WindowIndex? index = null;
        if (OverChunks(call, t) && t.CellLayout.Chunks is { } blocks && new HashSet<ChunkCells>(blocks, ReferenceEqualityComparer.Instance).Count == blocks.Length)
        {
            var was = Enter(new Calc("window index", ""), null, -1);
            try
            {
                var chunks = new WindowChunk[t.Segments.Count];
                var having = new Dictionary<string, List<int>>();
                bool told = true;
                for (int k = 0; k < chunks.Length && told; k++)
                {
                    chunks[k] = WindowChunkOf(t, t.Segments[k], call, formula);
                    if (chunks[k].Untold) { told = false; break; }
                    foreach (var group in chunks[k].Counting.Keys)
                    {
                        if (!having.TryGetValue(group, out var list)) having[group] = list = [];
                        list.Add(k);
                    }
                }
                // (Kinds of value in a column of `by` that cannot be matched with one another: Aggregate says so.)
                for (int b = 0; b < call.By.Count && told; b++)
                {
                    string of = $"{b}:";
                    told = KindsMatch([.. chunks.SelectMany(c => c.Kinds).Where(k => k.StartsWith(of, StringComparison.Ordinal)).Select(k => k[of.Length..])]);
                }
                // (Keys of kinds that cannot all be compared: over the whole table, where what Order compares is said.)
                if (told && call.Sort != null)
                    told = SortKindsMatch([.. chunks.SelectMany(c => c.Kinds).Where(k => k.StartsWith("s:", StringComparison.Ordinal)).Select(k => k[2..])]);
                Dictionary<string, (Edge[] Firsts, Edge[] Lasts)>? ends = null;
                if (told && call.Sort != null)
                {
                    ends = [];
                    foreach (var (group, list) in having)
                    {
                        var (firsts, lasts) = (new Edge[list.Count], new Edge[list.Count]);
                        for (int j = 0; j < list.Count; j++)
                        {
                            var (chunk, first) = (chunks[list[j]], t.Segments[list[j]].FirstRow);
                            var rows = chunk.Counting[group];
                            firsts[j] = new Edge(chunk.Keys![rows[0]], first + rows[0]);
                            lasts[j] = new Edge(chunk.Keys![rows[^1]], first + rows[^1]);
                        }
                        Array.Sort(firsts, Edge.Compare);
                        Array.Sort(lasts, Edge.Compare);
                        ends[group] = (firsts, lasts);
                    }
                }
                if (told) index = new WindowIndex(chunks, having, ends, [.. t.Segments.Select(s => s.FirstRow)], [.. t.Segments.Select(s => s.Cells)],
                    call.Sort == null ? null : _windowsBefore?.GetValueOrDefault((t.Name, call)));
            }
            finally { Leave(was); }
        }
        lock (_windowIndexes) _windowIndexes[at] = index;
        return index;
    }

    // Whether all the cells of a column can be worked out now without reading one that is being worked out: what it reads,
    // all the way down, is columns of its own table, none of which is being worked out (only those hold a cell being
    // worked out). False where that cannot be told here: another table (a linked column, a path through a key), a name
    // that is not a column (a value of the book), an expression it does not know.
    static bool Free(TableData t, Column c, HashSet<Column> seen)
    {
        if (!seen.Add(c)) return true;
        if (Volatile.Read(ref c.Working) > 0) return false;
        return c.Kind switch
        {
            ColumnKind.Data => true,
            ColumnKind.Computed => c.Decl?.Formula is { } f && Free(t, f.Root, seen),
            _ => false,
        };
    }

    static bool Free(TableData t, Expr e, HashSet<Column> seen) => e switch
    {
        NumberLit or TextLit or DateLit or DateTimeLit or SpanLit or MonthLit or BoolLit or EmptyLit => true,
        UnaryExpr u => Free(t, u.Operand, seen),
        MemberExpr m => Free(t, m.Of, seen),
        BinaryExpr b => Free(t, b.Left, seen) && Free(t, b.Right, seen),
        PathExpr { Segs: [NameSeg name] } => t.Find(name.Name) is { } c && Free(t, c, seen),
        CallExpr call => call.Args.All(a => Free(t, a, seen)) && (call.Arg == null || Free(t, call.Arg, seen)) && (call.Where == null || Free(t, call.Where, seen))
            && (call.Last == null || Free(t, call.Last, seen)) && call.By.Concat(call.Sort == null ? [] : [call.Sort]).All(name => t.Find(name) is { } c && Free(t, c, seen)),
        _ => false,
    };

    // What comes to a chunk from outside it for a group: `x` on the first row that counts of a chunk after it (of `prev`,
    // the last of one before); empty when there is none. Told once a version.
    Value Beyond(TableData t, WindowIndex index, CallExpr call, Formula formula, int k, string group)
    {
        lock (index.Beyond) if (index.Beyond.TryGetValue((k, group), out var known)) return known;
        int row = -1;
        if (call.Sort != null)
        {
            // In the order of the keys: of the other chunks, the last row that counts before this chunk's of the group
            // (of next, the first after them). Of a chunk apart, they all come before them or after.
            if (index.Ends!.TryGetValue(group, out var ends) && Ends(t, index, k, group) is { } here)
            {
                int before = Under(ends.Lasts, here.First, false), after = ends.Firsts.Length - Under(ends.Firsts, here.Last, true);
                row = call.Name == "next" ? (after > 0 ? ends.Firsts[^after].Row : -1) : (before > 0 ? ends.Lasts[before - 1].Row : -1);
            }
        }
        else if (index.Having.TryGetValue(group, out var having))
        {
            int found = having.BinarySearch(k);
            int j = call.Name == "next" ? (found >= 0 ? found + 1 : ~found) : (found >= 0 ? found - 1 : ~found - 1);
            if (j >= 0 && j < having.Count)
            {
                var rows = index.Chunks[having[j]].Counting[group];
                row = t.Segments[having[j]].FirstRow + (call.Name == "next" ? rows[0] : rows[^1]);
            }
        }
        Value value = EmptyValue.NoRow;
        if (row >= 0)
        {
            var was = Enter(new Calc("window beyond", ""), null, -1);
            try { value = AnswerAt(t, call, formula, row); }
            finally { Leave(was); }
        }
        lock (index.Beyond) index.Beyond[(k, group)] = value;
        return value;
    }

    // The first and the last row of a group of a chunk, in the order of a window with `sort`; null: the chunk has none.
    static (Edge First, Edge Last)? Ends(TableData t, WindowIndex index, int k, string group)
    {
        var chunk = index.Chunks[k];
        if (chunk.Ordered is not { } ordered || !ordered.TryGetValue(group, out var rows)) return null;
        int at = t.Segments[k].FirstRow;
        return (new Edge(chunk.Keys![rows[0]], at + rows[0]), new Edge(chunk.Keys![rows[^1]], at + rows[^1]));
    }

    // Of a window with `sort`, whether no row that counts of another chunk comes among a chunk's rows of a group: the
    // other chunks of the group whose rows all come before them, and those whose rows all come after, are all the other
    // chunks of the group. (By their first and last rows: rows that come about them need not come among them. Then, it
    // is worked out over the whole table.) Null: the chunk has no rows of the group. Told once a version.
    static bool? Apart(TableData t, WindowIndex index, int k, string group)
    {
        lock (index.Beyond) if (index.Apart.TryGetValue((k, group), out var known)) return known;
        if (Ends(t, index, k, group) is not { } here) return null;
        bool apart = true;
        if (index.Ends!.TryGetValue(group, out var ends))
        {
            int before = Under(ends.Lasts, here.First, false), after = ends.Firsts.Length - Under(ends.Firsts, here.Last, true);
            apart = before + after == ends.Firsts.Length - (index.Chunks[k].Counting.ContainsKey(group) ? 1 : 0);
        }
        lock (index.Beyond) index.Apart[(k, group)] = apart;
        return apart;
    }

    // Of a window with `sort`, of a group, all its rows that count, in order, once a version: those of the version before,
    // without those of the chunks that are not the same, and with theirs now put in where they come (DESIGN.md §11.58);
    // or, of none before, those of each chunk put in order.
    static Edge[] AllOf(TableData t, WindowIndex index, string group)
    {
        lock (index.Beyond)
        {
            if (index.All.TryGetValue(group, out var all)) return all;
            var was = index.Was?.All.GetValueOrDefault(group);
            if (was != null && index.AllSame) (all, index.Moved[group]) = (was, []);
            else
            {
                var come = new List<Edge>();
                foreach (int c in index.Having.GetValueOrDefault(group) ?? [])
                    if (was == null || !index.Same(c))
                    {
                        var (chunk, at) = (index.Chunks[c], t.Segments[c].FirstRow);
                        foreach (int r in chunk.Counting[group]) come.Add(new Edge(chunk.Keys![r], at + r, c));
                    }
                var added = come.ToArray();
                Array.Sort(added, Edge.Compare);
                if (was == null) all = added;
                else
                {
                    var (kept, gone) = (new List<Edge>(was.Length), new List<Edge>());
                    foreach (var e in was) (index.Same(e.Chunk) ? kept : gone).Add(e);
                    all = Among([.. kept], added);
                    index.Moved[group] = Among([.. gone], added);
                }
            }
            return index.All[group] = all;
        }
    }

    // Two runs of edges in order, as one: each of the second put in where it comes among the first.
    static Edge[] Among(Edge[] edges, Edge[] put)
    {
        if (put.Length == 0) return edges;
        var all = new Edge[edges.Length + put.Length];
        int from = 0, to = 0;
        foreach (var e in put)
        {
            int at = Under(edges, e, false, from);
            Array.Copy(edges, from, all, to, at - from);
            to += at - from;
            all[to++] = e;
            from = at;
        }
        Array.Copy(edges, from, all, to, edges.Length - from);
        return all;
    }

    // Of a window with `sort`, of a chunk, where the answer on each of its rows of a group not apart is, and the answers
    // that are of another chunk: read there, noted to none, as they are carried as values. Told once a version.
    Answers AcrossOf(TableData t, WindowIndex index, CallExpr call, Formula formula, int k)
    {
        lock (index.Beyond) if (index.Across.TryGetValue(k, out var known)) return known;
        var places = PlacesOf(t, index, call, k);
        var came = new Value?[places.Length];
        var own = t.Segments[k].Cells;
        var was = Enter(new Calc("window beyond", ""), null, -1);
        try
        {
            for (int i = 0; i < places.Length; i++)
                if (places[i].Chunk is { } of && !ReferenceEquals(of, own)) came[i] = AnswerAt(t, call, formula, places[i].Row);
        }
        finally { Leave(was); }
        var answers = new Answers(places, came);
        lock (index.Beyond) index.Across[k] = answers;
        return answers;
    }

    // Of a window with `sort`, of a chunk, where the answer on each of its rows of a group not apart is: the row that
    // counts, among all those of the group, before it (of next, after it). The chunk's rows of the group, in order, walked
    // beside all the group's: each answer is at or after the one before it. Told once a version (or taken with the index).
    static AnswerPlace[] PlacesOf(TableData t, WindowIndex index, CallExpr call, int k)
    {
        lock (index.Beyond) if (index.Places.TryGetValue(k, out var known)) return known;
        var chunk = index.Chunks[k];
        int first = t.Segments[k].FirstRow;
        if (index.Same(k) && index.Was!.Places.TryGetValue(k, out var was) && StillAt(t, index, call, k))
        {
            lock (index.Beyond) index.Places[k] = was;
            return was;
        }
        var places = new AnswerPlace[chunk.Keys!.Length];
        foreach (var (group, rows) in chunk.Ordered!)
        {
            if (Apart(t, index, k, group) != false) continue;
            var all = AllOf(t, index, group);
            // (The first that is not before the chunk's first row: the answers start about there.)
            int p = Under(all, new Edge(chunk.Keys[rows[0]], first + rows[0]), false);
            foreach (int i in rows)
            {
                var here = new Edge(chunk.Keys[i], first + i);
                while (p < all.Length && Edge.Compare(all[p], here) < 0) p++;
                // (p: the first that counts not before this row. Of next, after it: the one after when it is this row.)
                int j = call.Name == "next" ? (p < all.Length && all[p].Row == here.Row ? p + 1 : p) : p - 1;
                if (j >= 0 && j < all.Length)
                {
                    var e = all[j];
                    places[i] = new AnswerPlace(t.Segments[e.Chunk].Cells, e.Row - t.Segments[e.Chunk].FirstRow, e.Row);
                }
            }
        }
        lock (index.Beyond) index.Places[k] = places;
        return places;
    }

    // Whether where the answers on a chunk's rows are is as it was in the version before, of a chunk that is the same
    // (DESIGN.md §11.58): of each of its groups, it is apart or not as it was, and, of one that is not, no row that moved
    // comes between the first row's answer then and the last row (of next, the first row and the last row's answer then).
    // The answer on a row changes only when a row that moved comes between it and its answer then.
    static bool StillAt(TableData t, WindowIndex index, CallExpr call, int k)
    {
        var chunk = index.Chunks[k];
        int first = t.Segments[k].FirstRow;
        foreach (var (group, rows) in chunk.Ordered!)
        {
            bool? apart = Apart(t, index, k, group);
            if (!index.Was!.Apart.TryGetValue((k, group), out var then) || apart != then) return false;
            if (apart != false) continue;
            _ = AllOf(t, index, group);
            Edge[] moved, was;
            lock (index.Beyond) moved = index.Moved.GetValueOrDefault(group)!;
            if (moved is not { Length: > 0 }) { if (moved == null) return false; continue; }
            if ((was = index.Was.All.GetValueOrDefault(group)!) == null) return false;
            var (lo, hi) = (new Edge(chunk.Keys![rows[0]], first + rows[0]), new Edge(chunk.Keys[rows[^1]], first + rows[^1]));
            int from, to;
            if (call.Name == "next")
            {
                int after = Under(was, hi, true);
                (from, to) = (Under(moved, lo, false), after < was.Length ? Under(moved, was[after], true) : moved.Length);
            }
            else
            {
                int before = Under(was, lo, false);
                (from, to) = (before > 0 ? Under(moved, was[before - 1], false) : 0, Under(moved, hi, true));
            }
            if (to > from) return false;
        }
        return true;
    }

    // The window's answer on a row, from outside the chunk asking: a plain column read from its cell, as Aggregate reads it
    // (`direct`); anything more worked out there.
    Value AnswerAt(TableData t, CallExpr call, Formula formula, int row) =>
        call.Arg is PathExpr { Segs: [NameSeg only] } && t.Find(only.Name) is { } column ? Read(t, row, column) : Eval(call.Arg!, new Ctx(t, row, null, formula, null));

    // What came to a chunk from outside it, told in this version; null: it cannot be.
    Value? CarriedNow(TableData t, object what, ChunkCells chunk)
    {
        if (what is not WindowCarry window) return null;
        var index = WindowIndexOf(t, window.Call, window.Formula);
        if (window.What == Came.Chunks) return index == null ? BoolValue.False : BoolValue.True;
        int k = t.CellLayout.BlockOf(chunk);
        if (index == null || k < 0) return null;
        if (window.What == Came.Across) return window.Call.Sort == null ? null : AcrossOf(t, index, window.Call, window.Formula, k);
        string group = window.Group!;
        if (window.Call.Sort == null) return Beyond(t, index, window.Call, window.Formula, k, group);
        // (The chunk is the one the cells were worked out of, so its group is there; but say nothing when it is not.)
        if (Ends(t, index, k, group) == null) return null;
        return window.What == Came.Apart ? BoolValue.Of(Apart(t, index, k, group)!.Value) : Beyond(t, index, window.Call, window.Formula, k, group);
    }
}
