namespace Soro.Tests;

/// <summary>The cells of a column kept by type: what a cell is given is what it gives back, to the last digit.</summary>
public class CellStoreTests
{
    static readonly Unit Yen = Unit.Of("円");

    static Value[] All() =>
    [
        EmptyValue.Instance, new TextValue(""), new TextValue("RES Status: 200"), new TextValue("日本語"),
        new NumberValue(1.0m, Unit.None), new NumberValue(1.00m, Unit.None), new NumberValue(-0.5m, Unit.Any),
        new NumberValue(1200m, Yen), new NumberValue(0.25m, Unit.None, Percent: true), new NumberValue(2027m, Unit.None, Plain: true),
        new NumberValue(decimal.MaxValue, Unit.None), new DateValue(new DateOnly(2026, 12, 8)), new DateValue(DateOnly.MinValue),
        new DateTimeValue(new DateTime(2026, 12, 8, 10, 0, 1, 120)), new DateTimeValue(new DateTime(2026, 12, 8, 1, 2, 3, DateTimeKind.Utc)),
        new DateTimeValue(DateTime.MaxValue), BoolValue.True, BoolValue.False, new MonthValue(2026, 12),
        new SpanValue(TimeSpan.FromMinutes(90)), new RowValue("顧客", 3), new ErrorValue("SR303", "not a number"),
        new ErrorValue("SR303", "read from elsewhere", Propagated: true),
    ];

    // (Shown the same: the same kind, the same value, a number with the same digits and the same unit.)
    static void Same(Value expected, Value? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected, actual);
        if (expected is NumberValue n)
        {
            Assert.Equal(n.N.ToString(System.Globalization.CultureInfo.InvariantCulture), ((NumberValue)actual).N.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(n.Unit.IsAny, ((NumberValue)actual).Unit.IsAny);
        }
        if (expected is DateTimeValue t) Assert.Equal(t.T.Kind, ((DateTimeValue)actual).T.Kind);
    }

    [Fact]
    public void A_cell_gives_back_what_it_was_given()
    {
        var values = All();
        var store = new CellStore(values.Length);
        for (int r = 0; r < values.Length; r++)
        {
            Assert.False(store.Has(r));
            Assert.Null(store[r]);
            store.Begin(r);
            Assert.True(store.IsBusy(r));
            store.Set(r, values[r]);
            Assert.True(store.Has(r));
        }
        for (int r = 0; r < values.Length; r++) Same(values[r], store[r]);
        // An error is the one it was given (it says where it started), and only one that started there failed there.
        Assert.Same(values[^2], store[values.Length - 2]);
        Assert.Same(values[^2], store.FailedAt(values.Length - 2));
        Assert.Null(store.FailedAt(values.Length - 1));
        Assert.Null(store.FailedAt(2));
    }

    [Fact]
    public void A_cell_given_up_is_as_it_was()
    {
        var store = new CellStore(2);
        store.Begin(0);
        store.Abandon(0);
        Assert.False(store.Has(0));
        Assert.False(store.IsBusy(0));
        Assert.Null(store[0]);
    }

    [Fact]
    public void The_block_of_a_chunk_that_stayed_is_taken_where_the_chunk_is_now()
    {
        // Chunks of 3, 23 and 4 rows; after an edit, one put in front, the first gone, the third half worked out before.
        var values = All();
        ChunkCells Chunk(int rows) => new(new Soro.Syntax.GreenRecord[rows], [], 1, false);
        static List<Segment> Segments(params ChunkCells[] chunks)
        {
            var list = new List<Segment>();
            int row = 0;
            foreach (var c in chunks) { list.Add(new Segment("f", null!, [], 0, c, row)); row += c.Rows.Length; }
            return list;
        }
        ChunkCells a = Chunk(3), b = Chunk(values.Length), c = Chunk(4), d = Chunk(2);
        var before = new CellStore(CellStore.Layout.Of(Segments(a, b, c), 3 + values.Length + 4));
        for (int r = 0; r < values.Length; r++) before.Set(3 + r, values[r]);
        before.Set(3 + values.Length, EmptyValue.Instance);

        // (Not one whose cells read others that did not stay.)
        var refused = new CellStore(CellStore.Layout.Of(Segments(d, b, c), 2 + values.Length + 4));
        Assert.False(refused.Take(before, _ => false));
        Assert.False(refused.Taken(2));

        var now = new CellStore(CellStore.Layout.Of(Segments(d, b, c), 2 + values.Length + 4));
        Assert.True(now.Take(before, _ => true));
        for (int r = 0; r < values.Length; r++) Same(values[r], now[2 + r]);
        Assert.True(now.Taken(2));
        // (Not the chunk put in, nor one whose cells were not all worked out.)
        Assert.False(now.Taken(0));
        Assert.False(now.Taken(2 + values.Length));
        Assert.False(now.Has(2 + values.Length));
        Assert.Equal([(0, 2), (2 + values.Length, 6 + values.Length)], now.Made());
        // The rows that failed there, where they are now.
        Assert.Equal([2 + values.Length - 2], now.Failed());
    }

    [Fact]
    public void A_row_is_found_in_blocks_of_every_size()
    {
        int[] sizes = [1, 0, 700, 1, 1023, 2, 512, 511, 3000];
        var rows = new List<Segment>();
        int count = 0;
        foreach (int n in sizes) { rows.Add(new Segment("f", null!, [], 0, new ChunkCells(new Soro.Syntax.GreenRecord[n], [], 1, false), count)); count += n; }
        var store = new CellStore(CellStore.Layout.Of(rows, count));
        for (int r = 0; r < count; r++) store.Set(r, new NumberValue(r, Unit.None));
        for (int r = 0; r < count; r++) Assert.Equal(new NumberValue(r, Unit.None), store[r]);
    }

    [Fact]
    public void Cells_written_side_by_side_are_all_kept()
    {
        const int n = 200_000;
        var store = new CellStore(n);
        Parallel.For(0, n, r => store.Set(r, (r % 4) switch
        {
            0 => new TextValue($"t{r}"),
            1 => new NumberValue(r, Unit.None),
            2 => new DateValue(DateOnly.FromDayNumber(r)),
            _ => new ErrorValue("SR303", $"e{r}"),
        }));
        for (int r = 0; r < n; r++)
            Assert.Equal((r % 4) switch
            {
                0 => new TextValue($"t{r}"),
                1 => new NumberValue(r, Unit.None),
                2 => new DateValue(DateOnly.FromDayNumber(r)),
                _ => (Value)new ErrorValue("SR303", $"e{r}"),
            }, store[r]);
    }
}
