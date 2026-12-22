namespace Soro.Tests;

/// <summary>Ctrl and an arrow take the active cell where Excel's do (DESIGN.md §11.66).</summary>
public class GridMovesTests
{
    // A column: `x` a cell with something in it, `.` an empty one. From a place, a step: where it goes.
    [Theory]
    [InlineData("xxx..xxx.", 0, 1, 2)]     // along the run of cells with something in them, to its last
    [InlineData("xxx..xxx.", 2, 1, 5)]     // at the end of a run: over the empty ones, to the next with something in it
    [InlineData("xxx..xxx.", 3, 1, 5)]     // from an empty cell: the same
    [InlineData("xxx..xxx.", 5, 1, 7)]
    [InlineData("xxx..xxx.", 7, 1, 8)]     // nothing more below: to the last row
    [InlineData("xxx..xxx.", 8, 1, 8)]     // at the last row: it stays
    [InlineData("xxx..xxx.", 7, -1, 5)]    // up, the same way
    [InlineData("xxx..xxx.", 5, -1, 2)]
    [InlineData("xxx..xxx.", 4, -1, 2)]
    [InlineData("xxx..xxx.", 2, -1, 0)]
    [InlineData("..x.x", 0, 1, 2)]         // from an empty cell over empty ones
    [InlineData("x.x.x", 0, 1, 2)]         // cells alone: one to the next
    [InlineData("x.x.x", 2, 1, 4)]
    [InlineData(".....", 1, 1, 4)]         // a column with nothing in it: to the end
    [InlineData(".....", 3, -1, 0)]
    [InlineData("x", 0, 1, 0)]
    public void Ctrl_and_an_arrow_go_where_a_spreadsheet_goes(string column, int from, int step, int to)
    {
        var read = new List<int>();
        int at = GridMoves.Edge(from, step, column.Length, r => { read.Add(r); return column[r] == '.'; });
        Assert.Equal(to, at);
        // No more cells are read than the move goes over, and one past it.
        Assert.All(read, r => Assert.InRange(r, Math.Min(from, to) - 1, Math.Max(from, to) + 1));
    }

    [Fact]
    public void A_long_column_is_read_a_block_at_a_time()
    {
        // A million rows, something in them from 0 to 599,999 and at 900,000: down from 10 goes to 599,999, then 900,000.
        const int rows = 1_000_000;
        var blocks = new List<int>();
        IReadOnlyList<string?> Read(int from, int count)
        {
            blocks.Add(from);
            return [.. Enumerable.Range(from, Math.Max(0, Math.Min(count, rows - from))).Select(r => r < 600_000 || r == 900_000 ? "x" : "")];
        }
        Assert.Equal(599_999, GridMoves.Edge(10, 1, rows, GridMoves.Blocks(Read)));
        Assert.Equal(600_000 / 2000, blocks.Count);
        Assert.Equal(900_000, GridMoves.Edge(599_999, 1, rows, GridMoves.Blocks(Read)));
        Assert.Equal(599_999, GridMoves.Edge(900_000, -1, rows, GridMoves.Blocks(Read)));
        // Up, a block is the one that ends at the row asked.
        blocks.Clear();
        Assert.Equal(0, GridMoves.Edge(599_999, -1, rows, GridMoves.Blocks(Read)));
        Assert.Equal(599_998 - 1999, blocks[1]);
        // Of a file, a move that goes far asks for the whole column, once; one that ends near does not.
        int asked = 0;
        Func<int, bool> Whole() { asked++; return r => !(r < 600_000 || r == 900_000); }
        blocks.Clear();
        Assert.Equal(599_999, GridMoves.Edge(10, 1, rows, GridMoves.Blocks(Read, whole: Whole)));
        Assert.Equal((GridMoves.Near, 1), (blocks.Count, asked));
        Assert.Equal(599_999, GridMoves.Edge(900_000, -1, rows, GridMoves.Blocks(Read, whole: Whole)));
        Assert.Equal(2, asked);
        Assert.Equal(599_999, GridMoves.Edge(599_000, 1, rows, GridMoves.Blocks(Read, whole: Whole)));
        Assert.Equal(2, asked);
    }
}
