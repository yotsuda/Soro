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

    // What a chunk knows for the windows of one `by` and one `where`: the group of each row (none without `by`), and of
    // each group the rows that count, from 0 in the chunk, in order. Untold: a row whose group is not a text or empty, or
    // whose condition is neither true nor false (then the windows are worked out over the whole table, as they were).
    sealed record WindowChunk(string[]? Groups, Dictionary<string, int[]> Counting, bool Untold);

    static readonly WindowChunk UntoldChunk = new(null, [], true);

    // What came to a chunk from outside it, for a window: whether the window was worked out over the chunks (no group),
    // or what came for a group. (The call is the same one in a version that keeps the column's formula.)
    sealed class WindowCarry(CallExpr call, Formula formula, string? group)
    {
        public CallExpr Call => call;
        public Formula Formula => formula;
        public string? Group => group;
        public override bool Equals(object? other) => other is WindowCarry w && ReferenceEquals(w.Call, call) && w.Group == group;
        public override int GetHashCode() => HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(call), group);
    }

    // Of a version, for one window over a file's table: what each chunk knows, of each group the chunks that have rows
    // that count (in order), and what came from outside each chunk for a group, told once.
    sealed class WindowIndex(WindowChunk[] chunks, Dictionary<string, List<int>> having)
    {
        public WindowChunk[] Chunks => chunks;
        public Dictionary<string, List<int>> Having => having;
        public readonly Dictionary<(int Chunk, string Group), Value> Beyond = [];
    }

    readonly Dictionary<(TableData Table, CallExpr Call), WindowIndex?> _windowIndexes = [];
    readonly HashSet<(TableData Table, CallExpr Call)> _windowsIndexed = [];

    // A window that may be worked out over the chunks: prev or next in the order of the rows, by no more than one column,
    // over a file's table whose chunks are its blocks.
    static bool OverChunks(CallExpr call, TableData t) =>
        call is { Name: "prev" or "next", Sort: null, Arg: not null, By.Count: <= 1 }
        && t is { Key: not null, Rows: not null, Segments.Count: > 0 } && t.CellLayout.Chunks != null
        && (call.By.Count == 0 || t.Find(call.By[0]) != null);

    // The group a value of `by` puts a row in, as the index of a column matches them (Matching): an empty cell is not the
    // empty text. Null: one it does not say here.
    static string? GroupOf(Value v) => v switch
    {
        TextValue text => "t" + text.S,
        EmptyValue => "e",
        _ => null,
    };

    // The cell of a window on the row of a cell being worked out, over the chunks; null when it cannot be (worked out as
    // it always was).
    Value? WindowByChunks(CallExpr call, Ctx ctx)
    {
        if (ctx.Table is not { } t || ctx.Pivot != null || !OverChunks(call, t)) return null;
        if (_making is not { Key: CellsKey } making || !ReferenceEquals(_makingTable, t) || _makingRow != ctx.Row) return null;
        Alone("a window over the chunks of a file's table");
        if (WindowIndexOf(t, call, ctx.Formula) is not { } index) return null;
        // (Which rows the table has: those of this chunk, and what came from outside it, said below.)
        Note(t.Rows, row: true);
        int k = t.CellLayout.Find(ctx.Row, out int i);
        var s = t.Segments[k];
        var chunk = WindowChunkOf(t, s, call, ctx.Formula);
        making.Carry(s.Cells, new WindowCarry(call, ctx.Formula, null), BoolValue.True);
        string group = chunk.Groups?[i] ?? "";
        if (chunk.Counting.TryGetValue(group, out var rows))
        {
            // The rows that count by their place in the chunk: the last before this row, the first after it.
            int found = Array.BinarySearch(rows, i);
            int j = call.Name == "next" ? (found >= 0 ? found + 1 : ~found) : (found >= 0 ? found - 1 : ~found - 1);
            if (j >= 0 && j < rows.Length) return Eval(call.Arg!, ctx.Inner(t, s.FirstRow + rows[j]));
        }
        var beyond = Beyond(t, index, call, ctx.Formula, k, group);
        making.Carry(s.Cells, new WindowCarry(call, ctx.Formula, group), beyond);
        return beyond;
    }

    // What a chunk knows for a window: a unit of the chunk, which the windows of the same `by` and `where` share.
    WindowChunk WindowChunkOf(TableData t, Segment s, CallExpr call, Formula formula)
    {
        var by = call.By.Count == 0 ? null : t.Find(call.By[0])!;
        return OfChunk(t, s, ("window", by?.Name ?? "", call.Where == null ? "" : formula.Slice(call.Where)), () =>
        {
            int count = s.Cells.Rows.Length;
            var groups = by == null ? null : new string[count];
            var counting = new Dictionary<string, List<int>>();
            for (int i = 0; i < count; i++)
            {
                int row = s.FirstRow + i;
                At(t, row);
                string group = "";
                if (by != null)
                {
                    if (GroupOf(Read(t, row, by)) is not { } of) return UntoldChunk;
                    groups![i] = group = of;
                }
                if (call.Where != null)
                {
                    if (Chooses(Eval(call.Where, RowCtx(t, row, formula, null))) is not BoolValue b) return UntoldChunk;
                    if (!b.B) continue;
                }
                if (!counting.TryGetValue(group, out var list)) counting[group] = list = [];
                list.Add(i);
            }
            return new WindowChunk(groups, counting.ToDictionary(p => p.Key, p => p.Value.ToArray()), false);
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
                if (told) index = new WindowIndex(chunks, having);
            }
            finally { Leave(was); }
        }
        lock (_windowIndexes) _windowIndexes[at] = index;
        return index;
    }

    // What comes to a chunk from outside it for a group: `x` on the first row that counts of a chunk after it (of `prev`,
    // the last of one before); empty when there is none. Told once a version.
    Value Beyond(TableData t, WindowIndex index, CallExpr call, Formula formula, int k, string group)
    {
        lock (index.Beyond) if (index.Beyond.TryGetValue((k, group), out var known)) return known;
        int row = -1;
        if (index.Having.TryGetValue(group, out var having))
        {
            int found = having.BinarySearch(k);
            int j = call.Name == "next" ? (found >= 0 ? found + 1 : ~found) : (found >= 0 ? found - 1 : ~found - 1);
            if (j >= 0 && j < having.Count)
            {
                var rows = index.Chunks[having[j]].Counting[group];
                row = t.Segments[having[j]].FirstRow + (call.Name == "next" ? rows[0] : rows[^1]);
            }
        }
        Value value = EmptyValue.Instance;
        if (row >= 0)
        {
            var was = Enter(new Calc("window beyond", ""), null, -1);
            try { value = Eval(call.Arg!, new Ctx(t, row, null, formula, null)); }
            finally { Leave(was); }
        }
        lock (index.Beyond) index.Beyond[(k, group)] = value;
        return value;
    }

    // What came to a chunk from outside it, told in this version; null: it cannot be.
    Value? CarriedNow(TableData t, object what, ChunkCells chunk)
    {
        if (what is not WindowCarry window) return null;
        var index = WindowIndexOf(t, window.Call, window.Formula);
        if (window.Group == null) return index == null ? BoolValue.False : BoolValue.True;
        int k = t.CellLayout.BlockOf(chunk);
        return index == null || k < 0 ? null : Beyond(t, index, window.Call, window.Formula, k, window.Group);
    }
}
