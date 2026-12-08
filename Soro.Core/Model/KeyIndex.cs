namespace Soro;

/// <summary>
/// The rows of a table by their keys (DESIGN.md §11.8). Of a file's table, a key is found as the chunk its row is in and
/// where in the chunk, so the rows may move (a row put in above) and the index stays true; the row is the version's.
/// A version of the book makes its index from the one before: the index of the rows all at once (the base), shared, and
/// what changed since, of its own (the keys of the chunks that went, and those of the chunks that came). When what changed
/// grows to an eighth of the base, or a key is said twice, the index is made again all at once.
/// </summary>
internal sealed class KeyIndex
{
    readonly Dictionary<string, (ChunkCells? Chunk, int At)> _base;
    readonly Dictionary<string, (ChunkCells? Chunk, int At)>? _added;
    readonly HashSet<string>? _gone;
    /// <summary>
    /// Whether a key is said more than once. (It keeps one row in the base: which, once that row goes, only the index made
    /// all at once knows.)
    /// </summary>
    public bool Twice { get; private init; }

    /// <summary>Of a file's table: the keys of the rows of each chunk.</summary>
    public IReadOnlyDictionary<ChunkCells, string[]>? Chunks { get; }

    KeyIndex(Dictionary<string, (ChunkCells?, int)> @base, Dictionary<string, (ChunkCells?, int)>? added, HashSet<string>? gone,
        Dictionary<ChunkCells, string[]>? chunks)
    {
        _base = @base;
        _added = added;
        _gone = gone;
        Chunks = chunks;
    }

    /// <summary>
    /// The index of rows all at once: of the rows of a table without chunks (by row), or of each chunk's keys. Each key
    /// said more than once is given to <paramref name="twice"/> (the first row keeps it).
    /// </summary>
    public static KeyIndex All(int rows, Func<int, string> keyOf, Action<string> twice)
    {
        var index = new Dictionary<string, (ChunkCells?, int)>(rows);
        bool said = false;
        for (int r = 0; r < rows; r++)
        {
            var k = keyOf(r);
            if (!index.TryAdd(k, (null, r))) { twice(k); said = true; }
        }
        return new(index, null, null, null) { Twice = said };  // (of no chunks: made all at once each time)
    }

    public static KeyIndex All(IReadOnlyList<(ChunkCells Chunk, string[] Keys)> chunks, Action<string> twice)
    {
        int rows = 0;
        foreach (var (_, keys) in chunks) rows += keys.Length;
        var index = new Dictionary<string, (ChunkCells?, int)>(rows);
        var of = new Dictionary<ChunkCells, string[]>(chunks.Count, ReferenceEqualityComparer.Instance);
        bool said = false;
        foreach (var (chunk, keys) in chunks)
        {
            of.TryAdd(chunk, keys);
            for (int i = 0; i < keys.Length; i++)
                if (!index.TryAdd(keys[i], (chunk, i))) { twice(keys[i]); said = true; }
        }
        return new(index, null, null, of) { Twice = said };
    }

    /// <summary>
    /// The index of a version whose chunks are these, from the one before: null when it is to be made all at once (what
    /// changed is too much, or a key is said twice, which only that says).
    /// </summary>
    // (A chunk stayed when its keys are the very ones it had: its unit was taken.)
    public KeyIndex? Then(IReadOnlyList<(ChunkCells Chunk, string[] Keys)> chunks)
    {
        if (Chunks == null || Twice) return null;
        var now = new Dictionary<ChunkCells, string[]>(chunks.Count, ReferenceEqualityComparer.Instance);
        var came = new List<ChunkCells>();
        foreach (var (chunk, keys) in chunks)
        {
            if (!now.TryAdd(chunk, keys)) return null;
            if (!(Chunks.TryGetValue(chunk, out var known) && ReferenceEquals(known, keys))) came.Add(chunk);
        }
        if (came.Count == 0 && now.Count == Chunks.Count) return new(_base, _added, _gone, now);
        var added = _added == null ? new Dictionary<string, (ChunkCells?, int)>() : new(_added);
        var gone = _gone == null ? new HashSet<string>() : new(_gone);
        foreach (var (chunk, keys) in Chunks)
        {
            if (now.TryGetValue(chunk, out var still) && ReferenceEquals(still, keys)) continue;
            foreach (var k in keys)
            {
                added.Remove(k);
                gone.Add(k);
            }
        }
        foreach (var chunk in came)
        {
            var keys = now[chunk];
            for (int i = 0; i < keys.Length; i++)
            {
                var k = keys[i];
                if (added.ContainsKey(k) || !gone.Contains(k) && _base.ContainsKey(k)) return null;
                added[k] = (chunk, i);
            }
        }
        if ((added.Count + gone.Count) * 8 > _base.Count) return null;
        return new(_base, added, gone, now);
    }

    /// <summary>The row with a key in the table whose cells are cut so (-1: none).</summary>
    public int Find(string key, CellStore.Layout layout)
    {
        if (_added == null || !_added.TryGetValue(key, out var at))
        {
            if (_gone?.Contains(key) == true || !_base.TryGetValue(key, out at)) return -1;
        }
        if (at.Chunk == null) return at.At;
        int block = layout.BlockOf(at.Chunk);
        return block < 0 ? -1 : layout.Start(block) + at.At;
    }
}
