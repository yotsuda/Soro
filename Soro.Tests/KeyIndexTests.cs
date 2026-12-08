namespace Soro.Tests;

/// <summary>The index of rows by their keys made from the one before (DESIGN.md §11.8) finds what one made all at once finds.</summary>
public class KeyIndexTests
{
    static ChunkCells Chunk(int rows) => new(new Soro.Syntax.GreenRecord[rows], [], 1, false);

    // The chunks of a version, each with its keys, and how its cells are cut.
    sealed record Version(List<(ChunkCells Chunk, string[] Keys)> Chunks)
    {
        public CellStore.Layout Layout
        {
            get
            {
                var segments = new List<Segment>();
                int row = 0;
                foreach (var (chunk, _) in Chunks) { segments.Add(new Segment("f", null!, [], 0, chunk, row)); row += chunk.Rows.Length; }
                return CellStore.Layout.Of(segments, row);
            }
        }

        public IEnumerable<string> Keys => Chunks.SelectMany(c => c.Keys);

        public Version With(int at, params string[] keys) { var list = Chunks.ToList(); list[at] = (Chunk(keys.Length), keys); return new(list); }
        public Version Without(int at) { var list = Chunks.ToList(); list.RemoveAt(at); return new(list); }
        public Version Before(int at, params string[] keys) { var list = Chunks.ToList(); list.Insert(at, (Chunk(keys.Length), keys)); return new(list); }
    }

    static Version First()
    {
        var chunks = new List<(ChunkCells, string[])>();
        for (int c = 0; c < 200; c++) chunks.Add((Chunk(3), [$"k{c}a", $"k{c}b", $"k{c}c"]));
        return new(chunks);
    }

    // What the index finds for every key it was made of, and some it was not: what one made all at once finds.
    static void Finds(KeyIndex index, Version v)
    {
        var all = KeyIndex.All(v.Chunks, _ => Assert.Fail("said twice"));
        var layout = v.Layout;
        foreach (var k in v.Keys.Concat(First().Keys).Append("none"))
            Assert.Equal(all.Find(k, layout), index.Find(k, layout));
    }

    [Fact]
    public void Each_change_of_the_chunks_is_followed()
    {
        var v = First();
        var index = KeyIndex.All(v.Chunks, _ => Assert.Fail("said twice"));
        Finds(index, v);

        // Nothing changed: the same index, with the same chunks.
        Assert.NotNull(index.Then(v.Chunks));

        // A chunk made again with the same keys (a cell that is not a key typed over); then another with one changed.
        foreach (var next in new Func<Version, Version>[]
        {
            x => x.With(5, "k5a", "k5b", "k5c"),
            x => x.With(7, "k7a", "new", "k7c"),
            x => x.Before(0, "top"),                     // every row one further on
            x => x.Without(20),
            x => x.With(8, "k7a", "k7b", "k7c"),         // the key that went comes back (the chunk is one further on)
        })
        {
            v = next(v);
            index = index.Then(v.Chunks) ?? throw new Xunit.Sdk.XunitException("made all at once");
            Finds(index, v);
        }
        Assert.Equal(1, index.Find("k0a", v.Layout));
        Assert.Equal(-1, index.Find("new", v.Layout));
        Assert.Equal(-1, index.Find("k19a", v.Layout));     // (the chunk 20th when one was put in front)
        Assert.Equal(1 + 19 * 3, index.Find("k20a", v.Layout));
    }

    [Fact]
    public void A_key_said_twice_or_too_much_changed_is_made_all_at_once()
    {
        var v = First();
        var index = KeyIndex.All(v.Chunks, _ => Assert.Fail("said twice"));
        Assert.Null(index.Then(v.With(3, "k3a", "k9b", "k3c").Chunks));
        Assert.Null(index.Then(v.With(3, "k3a", "x", "x").Chunks));
        var much = v;
        for (int c = 0; c < 20; c++) much = much.With(c, $"m{c}a", $"m{c}b", $"m{c}c");
        Assert.Null(index.Then(much.Chunks));

        // One made all at once with a key said twice is made so again, until it is not.
        var twice = v.With(3, "k3a", "k9b", "k3c");
        var said = new List<string>();
        var withTwice = KeyIndex.All(twice.Chunks, said.Add);
        Assert.Equal(["k9b"], said);
        Assert.Null(withTwice.Then(twice.With(3, "k3a", "k3b", "k3c").Chunks));
    }
}
