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
        new DateTimeValue(DateTime.MaxValue), new BoolValue(true), new BoolValue(false), new MonthValue(2026, 12),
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
    public void The_cells_of_some_rows_are_taken_from_another()
    {
        var values = All();
        var before = new CellStore(values.Length);
        for (int r = 0; r < values.Length; r++) before.Set(r, values[r]);
        var now = new CellStore(values.Length + 5);
        now.Set(0, new TextValue("mine"));
        now.CopyFrom(before, 2, 5, values.Length - 2);
        Same(new TextValue("mine"), now[0]);
        Assert.False(now.Has(1));
        for (int r = 2; r < values.Length; r++) Same(values[r], now[r + 3]);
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
