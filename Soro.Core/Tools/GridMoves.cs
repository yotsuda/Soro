namespace Soro;

/// <summary>Where the keys of a grid take its active cell, as a spreadsheet's do (DESIGN.md §11.66).</summary>
public static class GridMoves
{
    /// <summary>
    /// Where Ctrl and an arrow go from a cell, along its column (or its row), as Excel goes: from a cell with something
    /// in it, beside another with something in it, to the last of them before an empty one; else to the next cell with
    /// something in it; and to the first or the last cell when there is none. `place`: the cell's place along the line
    /// (from 0); `step`: +1 or -1; `count`: how many cells the line has; `empty`: whether the cell at a place is empty.
    /// The cells are asked one after another from the cell on: no more are read than the move goes over, and one.
    /// </summary>
    public static int Edge(int place, int step, int count, Func<int, bool> empty)
    {
        if (count <= 0) return 0;
        place = Math.Clamp(place, 0, count - 1);
        int end = step > 0 ? count - 1 : 0;
        int next = place + step;
        if (place == end || next < 0 || next >= count) return end;
        if (!empty(place) && !empty(next))
        {
            // Along a run of cells with something in them: to its last.
            for (int at = next; ; at += step)
            {
                int after = at + step;
                if (after < 0 || after >= count || empty(after)) return at;
            }
        }
        // To the next cell with something in it, over the empty ones (or out of a run that ends here).
        for (int at = next; at >= 0 && at < count; at += step)
            if (!empty(at)) return at;
        return end;
    }

    /// <summary>How many blocks a move goes over before the whole column is asked for (see <see cref="Blocks"/>).</summary>
    public const int Near = 20;

    /// <summary>
    /// Whether the cells of a long column are empty, read a block of rows at a time (`read`: the cells of the column
    /// in the rows from one, so many), the block a move is in kept: a move down a column of a million rows asks for
    /// blocks, not for each row.
    /// `whole`: of a file, which cells of the whole column are empty, found on all the processors. It is asked once, when
    /// the move has gone over <see cref="Near"/> blocks and not ended: down a full column of sixteen million rows the
    /// blocks took eight seconds, one after another (DESIGN.md §11.382).
    /// </summary>
    public static Func<int, bool> Blocks(Func<int, int, IReadOnlyList<string?>> read, int size = 2000, Func<Func<int, bool>>? whole = null)
    {
        int first = -1, blocks = 0;
        IReadOnlyList<string?> cells = [];
        Func<int, bool>? known = null;
        return row =>
        {
            if (known != null) return known(row);
            if (first < 0 || row < first || row >= first + cells.Count)
            {
                if (whole != null && ++blocks > Near) return (known = whole())(row);
                // (A move up reads the block that ends at the row; a move down, the one that begins there.)
                first = Math.Max(0, first >= 0 && row < first ? row - size + 1 : row);
                cells = read(first, size);
                if (row - first >= cells.Count) return true;
            }
            return string.IsNullOrEmpty(cells[row - first]);
        };
    }
}
