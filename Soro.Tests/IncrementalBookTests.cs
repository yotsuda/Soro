using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// A book calculated again after an edit keeps the cells of the rows the edit did not touch. What
/// is kept must never differ from what a calculation from nothing gives: each test compares the two.
/// </summary>
public class IncrementalBookTests
{
    const string Book = """
        value rate = 10%
        table items from "items.csv"
          col price : 円
          col taxed = price * (1 + rate)
          col month = day.yearMonth
          col share = price / sum(price) : %
          check taxed > 0円

        pivot byMonth from items
          rows month
          col total = sum(price)
        unit 円
        """;

    static string Csv(int rows)
    {
        var sb = new StringBuilder("id,day,price,qty\n");
        for (int i = 0; i < rows; i++) sb.Append('r').Append(i).Append(",2027-0").Append(1 + i % 9).Append("-15,").Append(100 + i).Append(',').Append(i % 7).Append('\n');
        return sb.ToString();
    }

    // The file as an editor holds it: a tree that edits replace, and the sources a book keeps between calculations.
    sealed class Desk
    {
        public CsvTree Tree;
        public readonly BookSources Sources;
        public readonly string Dir = TestDirs.New();

        public Desk(string csv)
        {
            Tree = CsvTree.Parse(csv);
            File.WriteAllText(Path.Combine(Dir, "items.csv"), "");     // the book looks for the file; its text comes from the tree
            Sources = new BookSources(_ => Tree);
        }

        // (Each calculated from the one before, as the editor does: DESIGN.md §11.3.)
        Workbook? _last;
        public Workbook Calculate(string book = Book) => _last = new(book, Dir, Sources, default, _last);

        /// <summary>The same book and the same text, with nothing kept.</summary>
        public Workbook Fresh(string book = Book)
        {
            var text = Tree.Text;
            return new Workbook(book, Dir, new BookSources(_ => CsvTree.Parse(text)));
        }
    }

    // Everything a reader sees is the same: every cell, every total, every finding.
    static void Same(Workbook kept, Workbook fresh)
    {
        Assert.Equal(fresh.Diagnostics.Select(d => d.ToString()), kept.Diagnostics.Select(d => d.ToString()));
        Assert.Equal(fresh.Tables.Count, kept.Tables.Count);
        foreach (var (a, b) in fresh.Tables.Zip(kept.Tables))
        {
            Assert.Equal(a.RowCount, b.RowCount);
            Assert.Equal(a.Columns.Select(c => $"{c.Name}:{c.Type.Kind}"), b.Columns.Select(c => $"{c.Name}:{c.Type.Kind}"));
            foreach (var (ca, cb) in a.Columns.Zip(b.Columns))
                for (int r = 0; r < a.RowCount; r++)
                    Assert.Equal(fresh.Format(fresh.GetCell(a, r, ca)), kept.Format(kept.GetCell(b, r, cb)));
        }
        Assert.Equal(fresh.Checks.Select(c => (c.Failed, c.NotEvaluated)), kept.Checks.Select(c => (c.Failed, c.NotEvaluated)));
    }

    static Value Cell(Workbook wb, int row, string column)
    {
        var t = wb.FindTable("items")!;
        return wb.GetCell(t, row, t.Find(column)!);
    }

    // Whether a cell of the version after was taken from the one before, not worked out again: its column's cells taken
    // whole, or those of its chunk. (A cell is made into a value each time it is read: the values are not the same objects.)
    static bool Taken(Workbook before, Workbook after, int row, string column)
    {
        var t = after.FindTable("items")!;
        var c = t.Find(column)!;
        return ReferenceEquals(c.Cells, before.FindTable("items")!.Find(column)!.Cells) || c.Cells.Taken(row);
    }

    [Fact]
    public void A_line_under_a_scenario_and_the_same_line_under_a_test_are_read_each_as_its_own_says()
    {
        // `  expect x = 2` is refused under a scenario and is what a test expects: the book calculated after the one is
        // changed into the other says what the book read anew says.
        string[] versions =
        [
            "value x = 1\nscenario s\n  given x = 2\n",
            "value x = 1\ntest \"t\"\n  given x = 2\n  expect x = 2\n",
            "value x = 1\nscenario s\n  given x = 2\n  expect x = 2\n",
            "value x = 1\ntest \"t\"\n  given x = 2\n",
        ];
        var dir = TestDirs.New();
        static string Said(Workbook wb) => string.Join(" | ", wb.Diagnostics.Select(d => d.Code + " " + d.Message));
        foreach (var before in versions)
            foreach (var now in versions)
                Assert.Equal(Said(new Workbook(now, dir)), Said(new Workbook(now, dir, previous: new Workbook(before, dir))));
    }


    [Fact]
    public void A_name_of_the_row_that_asks_becomes_the_rows_when_they_are_given_a_column_of_it()
    {
        // (2nd code review, I: `count(t where k = mine)` is found as `k` of the rows equal to `mine` of the row that asks,
        // and that the rows have no `mine` was not noted. Given one, the book calculated on from the one before must read
        // the rows'. It did here before it was noted too: this holds it so.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,k\n1,a\n2,a\n3,b\n");
        const string asks = "table asks\n  col mine : text\n  col n = count(t where k = mine)\n  - a\n  - b\n";
        string before = "table t from \"t.csv\"\n" + asks, now = "table t from \"t.csv\"\n  col mine = \"b\"\n" + asks;
        Equivalence.Same(new Workbook(now, dir), new Workbook(now, dir, previous: new Workbook(before, dir)), "t given a column 'mine'");
        Equivalence.Same(new Workbook(before, dir), new Workbook(before, dir, previous: new Workbook(now, dir)), "t's column 'mine' taken out");
    }

    [Fact]
    public void A_pivot_that_could_not_be_made_and_is_made_now_has_the_names_of_its_formulas_looked_for_again()
    {
        // (Random edits, run 366 of pl.soro: the file's two columns of one name, its pivot not made, and the next version
        // of no rows. Nothing could be told of `g - c` while the pivot was not made, and that was kept: the book made on
        // said nothing of 'c', where the book opened anew says it is the source's. DESIGN.md §11.302.)
        var dir = TestDirs.New();
        const string book = "table t from \"t.csv\"\n\npivot p from t\n  rows m\n  across k\n  cell sum(v)\n  col g = a - b\n  col h = g - c\n";
        var csv = Path.Combine(dir, "t.csv");
        File.WriteAllText(csv, "m,k,v,v\n1,a,1,1\n");
        var before = new Workbook(book, dir);
        File.WriteAllText(csv, "m,k,v,c\n");
        var fresh = new Workbook(book, dir);
        Assert.Contains(fresh.Diagnostics, d => d.Code == "SR208");
        Equivalence.Same(fresh, new Workbook(book, dir, previous: before), "the pivot made now");
    }

    [Fact]
    public void A_pivot_an_aggregate_goes_over_that_could_not_be_made_and_is_made_now_has_the_names_looked_for_again()
    {
        // (As the one above, of the rows an aggregate goes over: `count(p where levle = 1)` of a table of no rows, with p
        // not made, said nothing, and that was kept when p was made. DESIGN.md §11.303.)
        var dir = TestDirs.New();
        const string book = "table t from \"t.csv\"\n\npivot p from t\n  rows m\n  col n = count()\n\ntable e from \"e.csv\"\n  col c = count(p where levle = 1)\n";
        var csv = Path.Combine(dir, "t.csv");
        File.WriteAllText(Path.Combine(dir, "e.csv"), "x\n");
        File.WriteAllText(csv, "m,v,v\n1,1,1\n");
        var before = new Workbook(book, dir);
        File.WriteAllText(csv, "m,v,level\n1,1,1\n");
        var fresh = new Workbook(book, dir);
        Assert.Contains(fresh.Diagnostics, d => d.Code == "SR201" && d.Message.Contains("levle"));
        Equivalence.Same(fresh, new Workbook(book, dir, previous: before), "the pivot made now");
    }

    [Fact]
    public void After_a_cell_is_typed_the_rows_far_from_it_are_the_cells_calculated_before()
    {
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate();
        Assert.Empty(before.Diagnostics);

        // Row 2500 is on line 2501: its price 2600 becomes 9600.
        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate();
        Same(after, desk.Fresh());
        Assert.Equal("9,600 円", after.Format(Cell(after, 2500, "price")));
        Assert.Equal("10,560 円", after.Format(Cell(after, 2500, "taxed")));

        // Far from the edit, the data and what is calculated from the row alone are the cells of the version before.
        foreach (var column in new[] { "price", "day", "taxed", "month" })
        {
            Assert.True(Taken(before, after, 10, column), $"{column} at 10 worked out again");
            Assert.True(Taken(before, after, 4990, column), $"{column} at 4990 worked out again");
            Assert.Equal(Cell(before, 10, column), Cell(after, 10, column));
        }
        // (Near it, worked out again.)
        Assert.False(Taken(before, after, 2500, "taxed"));
        // What reads other rows is calculated again: every share moved with the total.
        Assert.NotEqual(((NumberValue)Cell(before, 10, "share")).N, ((NumberValue)Cell(after, 10, "share")).N);
    }

    [Fact]
    public void After_a_cell_is_typed_only_its_chunk_is_grouped_added_up_keyed_and_checked_again()
    {
        // What is worked out chunk by chunk (DESIGN.md §11.5, §11.8): the keys of a pivot, its subtotals, a column added
        // up, the keys of the rows, a check, the rows a `where` keeps.
        string book = Book.Replace("table items from \"items.csv\"\n", "table items from \"items.csv\"\n  key id\n")
            + "\n\ntable dear from items\n  where taxed > 3000円\nunit 円\n";
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate(book);
        Assert.Empty(before.Diagnostics);
        var chunks = before.Units.Keys.OfType<ChunkKey>().ToList();
        Assert.Contains(chunks, k => k.What is ("keys", "month", -1, null));
        Assert.Contains(chunks, k => k.What is ("subtotal", "price"));
        Assert.Contains(chunks, k => k.What is ("keys of rows", "id"));
        Assert.Contains(chunks, k => k.What is ValueTuple<string, CheckDecl> { Item1: "check" });
        Assert.Contains(chunks, k => k.What is ("where", "taxed > 3000円"));

        // A version that changes nothing takes each kind of chunk whole, looking at no chunk by itself (DESIGN.md §11.16).
        var same = desk.Calculate(book);
        Same(same, desk.Fresh(book));
        Assert.Equal(0, same.ChunksTaken.ChunksLookedAt);
        Assert.True(same.ChunksTaken.KindsTaken >= 5, $"{same.ChunksTaken}");
        Assert.All(before.Units.Where(u => u.Key is ChunkKey), u => Assert.Same(u.Value, same.Units[u.Key]));
        // What puts the chunks together (the pivot) reads each kind whole, not each chunk (DESIGN.md §11.19).
        var pivot = same.Units.Single(u => u.Key is RowsKey { Table: "byMonth" }).Value;
        Assert.Contains(pivot.Reads.Keys, r => r.Key is KindKey);
        Assert.DoesNotContain(pivot.Reads.Keys, r => r.Key is ChunkKey);

        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate(book);
        Same(after, desk.Fresh(book));
        // Made again: those of the chunk the edit is in, and no other (the rest taken as they were: they read the blocks
        // of the columns' cells, which stayed, not the columns' units, which did not: DESIGN.md §11.9).
        var touched = after.FindTable("items")!.Segments.Single(s => s.FirstRow <= 2500 && 2500 < s.FirstRow + s.Cells.Rows.Length).Cells;
        var made = after.Units.Where(u => u.Key is ChunkKey && !(before.Units.TryGetValue(u.Key, out var was) && ReferenceEquals(was, u.Value)))
            .Select(u => (ChunkKey)u.Key).ToList();
        Assert.NotEmpty(made);
        Assert.Contains(made, k => k.What is ("where", "taxed > 3000円"));
        Assert.All(made, k => Assert.Same(touched, k.Chunk));
        Assert.True(after.Units.Keys.OfType<ChunkKey>().Count(k => !ReferenceEquals(k.Chunk, touched)) > made.Count);
        // (A chunk changed: the others of each kind are carried at once, DESIGN.md §11.22.)
        Assert.True(after.ChunksTaken.ChunksLookedAt > 0);
        Assert.True(after.ChunksTaken.KindsCarried >= 5, $"{after.ChunksTaken}");

        // Rows put at the end, as a log grows: the same as from nothing, and every chunk but the last two carried.
        int end = desk.Tree.Text.Count(c => c == '\n');
        desk.Tree = desk.Tree.WithChange(end, 0, end, 0, "r9000,2027-03-15,123,4\nr9001,2027-04-15,456,5\n");
        var grown = desk.Calculate(book);
        Same(grown, desk.Fresh(book));
        Assert.Equal(5002, grown.FindTable("items")!.RowCount);
        var segments = grown.FindTable("items")!.Segments;
        foreach (var u in after.Units.Where(u => u.Key is ChunkKey k && segments.Take(segments.Count - 2).Any(s => ReferenceEquals(s.Cells, k.Chunk))))
            Assert.Same(u.Value, grown.Units[u.Key]);
    }

    // A log of requests and answers on four threads (and on a fifth near the top only): row i answers when i % 3 is 1.
    static string Log(int rows)
    {
        var sb = new StringBuilder("id,res,thr,n\n");
        for (int i = 0; i < rows; i++) sb.Append(LogLine(i));
        return sb.ToString();
    }

    static string LogLine(int i) => $"r{i},{(i % 3 == 1 ? "true" : "false")},{Thread(i)},{i}\n";

    static string Thread(int i) => i < 100 && i % 10 == 0 ? "z" : "a" + i % 4;

    const string Windows = """
        table items from "items.csv"
          col answer = next(n where res by thr)
          col asked = prev(n where res = false by thr)
          col after = next(n)
          col wait = (answer ?? n) - n

        pivot slow from items
          rows thr
          col most = max(wait)
        """;

    [Fact]
    public void Prev_and_next_over_a_files_table_are_worked_out_chunk_by_chunk_and_what_came_from_outside_a_chunk_is_compared_as_a_value()
    {
        // (DESIGN.md §11.49: a window over the rows of a log was worked out again over every row when the log grew.)
        var desk = new Desk(Log(5000));
        // As the rows say: the first row after (the last before) of the same thread that counts.
        string Expected(int rows, int i, string column)
        {
            string thread = Thread(i);
            IEnumerable<int> after = Enumerable.Range(i + 1, rows - i - 1).Where(j => Thread(j) == thread);
            IEnumerable<int> before = Enumerable.Range(0, i).Reverse().Where(j => Thread(j) == thread);
            int? found = column switch
            {
                "answer" => after.Where(j => j % 3 == 1).Cast<int?>().FirstOrDefault(),
                "asked" => before.Where(j => j % 3 != 1).Cast<int?>().FirstOrDefault(),
                _ => i + 1 < rows ? i + 1 : null,
            };
            return found is { } j ? $"{N(j):#,0}" : "";
        }
        var edited = new HashSet<int>();
        int N(int j) => edited.Contains(j) ? 9999 : j;
        void AsTheRowsSay(Workbook wb, int rows)
        {
            Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
            var t = wb.FindTable("items")!;
            Assert.Equal(rows, t.RowCount);
            foreach (int i in new[] { 0, 1, 10, 50, 2499, 2500, 2501, rows - 5, rows - 2, rows - 1 }.Concat(Enumerable.Range(0, rows).Where(i => i % 97 == 0)))
                foreach (var column in new[] { "answer", "asked", "after" })
                    Assert.True(Expected(rows, i, column) == wb.Format(wb.GetCell(t, i, t.Find(column)!)), $"{column} at {i}: {wb.Format(wb.GetCell(t, i, t.Find(column)!))}, not {Expected(rows, i, column)}");
        }
        bool Window(object k) => k is ChunkKey { What: System.Runtime.CompilerServices.ITuple what } && what[0] is "window";

        var before = desk.Calculate(Windows);
        AsTheRowsSay(before, 5000);
        var segments = before.FindTable("items")!.Segments;
        Assert.True(segments.Count > 2, $"{segments.Count} chunks");
        // One for each chunk of each `by` and `where`: the two windows of `thr` share none, `next(n)` has its own.
        Assert.Equal(3 * segments.Count, before.Units.Keys.Count(Window));

        // Row 2500's n becomes 9999: the windows of its chunk are worked out again, and those of the chunks before it,
        // whose answers on their last rows came from it; far from it, the cells are those of the version before.
        desk.Tree = desk.Tree.WithChange(2501, 14, 2501, 18, "9999");
        var after = desk.Calculate(Windows);
        edited.Add(2500);
        AsTheRowsSay(after, 5000);
        Equivalence.Same(desk.Fresh(Windows), after, "a cell under windows changed");
        foreach (var column in new[] { "answer", "asked", "after", "wait" })
        {
            Assert.True(Taken(before, after, 10, column), $"{column} at 10 worked out again");
            Assert.True(Taken(before, after, 4990, column), $"{column} at 4990 worked out again");
        }
        var touched = after.FindTable("items")!.Segments.Single(s => s.FirstRow <= 2500 && 2500 < s.FirstRow + s.Cells.Rows.Length).Cells;
        var again = after.Units.Where(u => Window(u.Key) && !(before.Units.TryGetValue(u.Key, out var was) && ReferenceEquals(was, u.Value))).Select(u => (ChunkKey)u.Key).ToList();
        Assert.All(again, k => Assert.Same(touched, k.Chunk));
        // (Most of the cells are not worked out again at all: not even to come to what they were, DESIGN.md §11.18.)
        Assert.True(after.Backdated < segments.Count, $"{after.Backdated} blocks worked out again to what they were");

        // The first answer of the third chunk: the answer on the last rows of its thread in the chunk before it came from
        // there. That chunk did not change, but what came to it did: its cells are worked out again.
        var third = segments[2];
        int border = Enumerable.Range(third.FirstRow, third.Cells.Rows.Length).First(j => j % 3 == 1);
        int from = $"r{border},true,{Thread(border)},".Length;
        desk.Tree = desk.Tree.WithChange(border + 1, from, border + 1, from + $"{border}".Length, "9999");
        edited.Add(border);
        var crossed = desk.Calculate(Windows);
        AsTheRowsSay(crossed, 5000);
        Equivalence.Same(desk.Fresh(Windows), crossed, "what came to a chunk from the next changed");
        var second = crossed.FindTable("items")!.Segments[1];
        int asking = Enumerable.Range(second.FirstRow, second.Cells.Rows.Length).Last(j => Thread(j) == Thread(border));
        Assert.Equal("9,999", crossed.Format(crossed.GetCell(crossed.FindTable("items")!, asking, crossed.FindTable("items")!.Find("answer")!)));
        Assert.False(Taken(after, crossed, asking, "answer"));
        Assert.True(Taken(after, crossed, 10, "answer"));
        desk.Tree = desk.Tree.WithChange(border + 1, from, border + 1, from + 4, $"{border}");
        edited.Remove(border);
        var restored = desk.Calculate(Windows);

        // The log grows: the same as from nothing, and the cells of the chunks before the last two are those of the
        // version before, and so is what the pivot knows of them.
        int end = desk.Tree.Text.Count(c => c == '\n');
        desk.Tree = desk.Tree.WithChange(end, 0, end, 0, LogLine(5000) + LogLine(5001) + LogLine(5002));
        var grown = desk.Calculate(Windows);
        AsTheRowsSay(grown, 5003);
        Equivalence.Same(desk.Fresh(Windows), grown, "the log grew under windows");
        var now = grown.FindTable("items")!.Segments;
        foreach (var column in new[] { "answer", "asked", "after", "wait" })
            foreach (var s in now.Take(now.Count - 2))
                Assert.True(Taken(restored, grown, s.FirstRow, column), $"{column} at {s.FirstRow} worked out again");
        foreach (var u in restored.Units.Where(u => u.Key is ChunkKey k && now.Take(now.Count - 2).Any(s => ReferenceEquals(s.Cells, k.Chunk))))
            Assert.Same(u.Value, grown.Units[u.Key]);

        // A condition that is neither true nor false on a row (res is text now): worked out over the whole table, and
        // what is wrong said as it always was; and back.
        // (Row 5001, on the line after the last there was: its res is false.)
        int line = end + 1;
        desk.Tree = desk.Tree.WithChange(line, 6, line, 11, "maybe");
        var wrong = desk.Calculate(Windows);
        Equivalence.Same(desk.Fresh(Windows), wrong, "a condition of a window that cannot be told");
        Assert.Contains(wrong.Diagnostics, d => d.Severity == Severity.Error);
        desk.Tree = desk.Tree.WithChange(line, 6, line, 11, "false");
        var back = desk.Calculate(Windows);
        Equivalence.Same(desk.Fresh(Windows), back, "a condition of a window told again");
        AsTheRowsSay(back, 5003);
    }

    // What lies between a row and the next, where there is none yet: a row that comes later and is of the same thread makes
    // it something, though far from the rows it is said of, and though its cell is empty (DESIGN.md §11.123).
    [Fact]
    public void A_row_that_comes_where_there_was_none_is_seen_by_the_difference_with_it()
    {
        const string book = "table items from \"items.csv\"\n  col gap = next(n by thr) - n\n";
        var desk = new Desk(Log(5000));
        string Gap(Workbook wb, int row) => wb.GetCell(wb.FindTable("items")!, row, wb.FindTable("items")!.Find("gap")!) is ErrorValue e ? e.Code : wb.Format(wb.GetCell(wb.FindTable("items")!, row, wb.FindTable("items")!.Find("gap")!));
        var before = desk.Calculate(book);
        Assert.Empty(before.Diagnostics);
        Assert.Equal(("10", "", ""), (Gap(before, 80), Gap(before, 90), Gap(before, 4999)));      // (the last of the thread z)
        int end = desk.Tree.Text.Count(c => c == '\n');
        desk.Tree = desk.Tree.WithChange(end, 0, end, 0, "r5000,false,z,\n");
        var grown = desk.Calculate(book);
        Equivalence.Same(desk.Fresh(book), grown, "a row with an empty cell came after the last of its thread");
        Assert.Equal("SR301", Gap(grown, 90));
        desk.Tree = desk.Tree.WithChange(end, 14, end, 14, "5000");
        var filled = desk.Calculate(book);
        Equivalence.Same(desk.Fresh(book), filled, "its cell was filled in");
        Assert.Equal("4,910", Gap(filled, 90));
    }

    [Fact]
    public void A_window_over_the_chunks_is_worked_out_side_by_side_and_what_each_thread_read_is_kept()
    {
        // (DESIGN.md §11.54: the cells of a window over the chunks were worked out on one thread. Beside others now, what a
        // cell read of its chunk and what came to it from outside is noted to its thread's stand-in, and merged.)
        var desk = new Desk(Log(52000));
        // (A window that answers with a column after it, not worked out yet: worked out first, as it reads no cell being
        // worked out, DESIGN.md §11.55.)
        string book = Windows.Replace("  col wait", "  col ahead = next(twice where res by thr)\n  col twice = n * 2\n  col wait");
        var before = desk.Calculate(book);
        Assert.DoesNotContain(before.Diagnostics, d => d.Severity == Severity.Error);
        foreach (var column in new[] { "answer", "asked", "after", "ahead" })
            Assert.Contains(before.ColumnsBeside, b => b.Table == "items" && b.Column == column && b.Refused == null);
        Equivalence.Same(desk.Fresh(book), before, "a window that answers with a column after it");

        // The first answer of a chunk far in: the answers on the last rows of its thread in the chunk before came from it.
        var segments = before.FindTable("items")!.Segments;
        var far = segments[segments.Count / 2];
        int border = Enumerable.Range(far.FirstRow, far.Cells.Rows.Length).First(j => j % 3 == 1);
        int from = $"r{border},true,{Thread(border)},".Length;
        desk.Tree = desk.Tree.WithChange(border + 1, from, border + 1, from + $"{border}".Length, "9999");
        var crossed = desk.Calculate(Windows);
        Equivalence.Same(desk.Fresh(Windows), crossed, "what came to a chunk worked out side by side changed");
        var t = crossed.FindTable("items")!;
        var second = t.Segments[segments.Count / 2 - 1];
        int asking = Enumerable.Range(second.FirstRow, second.Cells.Rows.Length).Last(j => Thread(j) == Thread(border));
        Assert.Equal("9,999", crossed.Format(crossed.GetCell(t, asking, t.Find("answer")!)));
    }

    static string Grouped(int rows)
    {
        var sb = new StringBuilder("id,res,thr,n,num,day,g\n");
        for (int i = 0; i < rows; i++) sb.Append(GroupedLine(i));
        return sb.ToString();
    }

    // (A number written with digits after the point on some rows: the same amount. Some rows of g empty.)
    static string GroupedLine(int i) =>
        $"r{i},{(i % 3 == 1 ? "true" : "false")},{Thread(i)},{i},{i % 5}{(i % 7 == 0 ? ".0" : "")},2026-01-{i % 3 + 1:00},{(i % 13 == 0 ? "" : "g" + i % 4)}\n";

    const string GroupedBook = """
        table items from "items.csv"
          col gx = if(n < 1600, g, g ?? "")
          col mixed = if(n = 777, 1, thr)
          col byNum = next(n by num)
          col byDay = prev(n by day)
          col byTwo = next(n where res by thr, num)
          col byEmpty = next(n by gx)
          col byEmptyToo = prev(n by thr, gx)
          col byMixed = next(n by mixed)

        table copy from items
          col byNum2 = next(n by num)
          col byDay2 = prev(n by day)
          col byTwo2 = next(n where res by thr, num)
          col byEmpty2 = next(n by gx)
          col byEmptyToo2 = prev(n by thr, gx)
          col byMixed2 = next(n by mixed)
        """;

    [Fact]
    public void A_window_by_numbers_dates_or_several_columns_is_worked_out_chunk_by_chunk_as_over_the_whole_table()
    {
        // (DESIGN.md §11.52: `by` matches rows as Aggregate does. A table made from the file's has no chunks: its windows
        // are worked out over the whole table, as they always were, and say what the file's should.)
        var desk = new Desk(Grouped(3000));
        string[] columns = ["byNum", "byDay", "byTwo", "byEmpty", "byEmptyToo", "byMixed"];
        void AsOverTheWholeTable(Workbook wb, int rows)
        {
            var t = wb.FindTable("items")!;
            var copy = wb.FindTable("copy")!;
            Assert.Equal(rows, t.RowCount);
            Assert.Equal(rows, copy.RowCount);
            for (int i = 0; i < rows; i++)
                foreach (var column in columns)
                {
                    var (chunked, whole) = (wb.GetCell(t, i, t.Find(column)!), wb.GetCell(copy, i, copy.Find(column + "2")!));
                    Assert.True(Same(chunked, whole), $"{column} at {i}: {wb.Format(chunked)}, not {wb.Format(whole)}");
                }
        }
        // (What is wrong names the table it was looked for in.)
        static bool Same(Value a, Value b) => a is ErrorValue x && b is ErrorValue y ? x.Code == y.Code && x.Message == y.Message.Replace("'copy'", "'items'") : a.Equals(b);
        bool Window(object k, string by) => k is ChunkKey { What: System.Runtime.CompilerServices.ITuple what } && what[0] is "window" && (string)what[1]! == by;

        var before = desk.Calculate(GroupedBook);
        AsOverTheWholeTable(before, 3000);
        var segments = before.FindTable("items")!.Segments;
        Assert.True(segments.Count > 2, $"{segments.Count} chunks");
        // Worked out chunk by chunk: by a number, a date, two columns, an empty cell that is (or is not) the empty text.
        foreach (var by in new[] { "num", "day", "thr,num", "gx", "thr,gx" })
            Assert.Equal(segments.Count, before.Units.Keys.Count(k => Window(k, by)));
        // A column of texts and a number: Aggregate cannot match them, and says so, over the whole table.
        var mixed = (ErrorValue)before.GetCell(before.FindTable("items")!, 10, before.FindTable("items")!.Find("byMixed")!);
        Assert.Equal("SR303", mixed.Code);

        // The log grows: the cells of the chunks before the last two are those of the version before.
        int end = desk.Tree.Text.Count(c => c == '\n');
        desk.Tree = desk.Tree.WithChange(end, 0, end, 0, GroupedLine(3000) + GroupedLine(3001) + GroupedLine(3002));
        var grown = desk.Calculate(GroupedBook);
        AsOverTheWholeTable(grown, 3003);
        Equivalence.Same(desk.Fresh(GroupedBook), grown, "the log grew under windows by numbers, dates and two columns");
        var now = grown.FindTable("items")!.Segments;
        foreach (var column in columns.SkipLast(1))
            foreach (var s in now.Take(now.Count - 2))
                Assert.True(Taken(before, grown, s.FirstRow, column), $"{column} at {s.FirstRow} worked out again");
    }

    static string Keyed(int rows)
    {
        var sb = new StringBuilder("id,res,thr,n,at,num\n");
        for (int i = 0; i < rows; i++) sb.Append(KeyedLine(i));
        return sb.ToString();
    }

    // The key a thread's rows are sorted by: a0 in the order of the rows, a few the same; a1 the other way; a2 in order
    // but for one row in fifty, thrown anywhere, so that rows of other chunks come among those of each; a3 in order, some
    // with digits after the point; z all the same. And a key of only five values, over the whole table.
    static int A2Key(int i) => i % 200 == 2 ? i * 7919 % 6000 / 8 : i / 8;

    static string KeyedLine(int i)
    {
        string at = Thread(i) switch
        {
            "a0" => $"{i / 8}",
            "a1" => $"{100000 - i}",
            "a2" => $"{A2Key(i)}",
            "a3" => $"{i / 8}{(i % 7 == 0 ? ".0" : "")}",
            _ => "5",
        };
        return $"r{i},{(i % 3 == 1 ? "true" : "false")},{Thread(i)},{i},{at},{i % 5}\n";
    }

    const string KeyedBook = """
        table items from "items.csv"
          col up = next(n by thr sort at)
          col down = prev(n where res by thr sort at)
          col byNum = prev(n sort num)
          col never = next(n where n < 0 by thr sort at)

        table copy from items
          col up2 = next(n by thr sort at)
          col down2 = prev(n where res by thr sort at)
          col byNum2 = prev(n sort num)
          col never2 = next(n where n < 0 by thr sort at)
        """;

    [Fact]
    public void A_window_with_sort_is_worked_out_chunk_by_chunk_as_over_the_whole_table()
    {
        // (DESIGN.md §11.57: in the order of a key, the rows of another chunk may come among a chunk's. A table made from
        // the file's has no chunks: its windows are worked out over the whole table, as they always were.)
        var desk = new Desk(Keyed(6000));
        string[] columns = ["up", "down", "byNum", "never"];
        void AsOverTheWholeTable(Workbook wb, int rows)
        {
            var t = wb.FindTable("items")!;
            var copy = wb.FindTable("copy")!;
            Assert.Equal(rows, t.RowCount);
            for (int i = 0; i < rows; i++)
                foreach (var column in columns)
                {
                    var (chunked, whole) = (wb.GetCell(t, i, t.Find(column)!), wb.GetCell(copy, i, copy.Find(column + "2")!));
                    Assert.True(Same(chunked, whole), $"{column} at {i} ({Thread(i)}): {wb.Format(chunked)}, not {wb.Format(whole)}");
                }
        }
        static bool Same(Value a, Value b) => a is ErrorValue x && b is ErrorValue y ? x.Code == y.Code && x.Message == y.Message.Replace("'copy'", "'items'") : a.Equals(b);
        bool Window(object k, string by) => k is ChunkKey { What: System.Runtime.CompilerServices.ITuple what } && what[0] is "window" && (string)what[1]! == by;

        var before = desk.Calculate(KeyedBook);
        Assert.DoesNotContain(before.Diagnostics, d => d.Severity == Severity.Error);
        AsOverTheWholeTable(before, 6000);
        var segments = before.FindTable("items")!.Segments;
        Assert.True(segments.Count > 3, $"{segments.Count} chunks");
        // Worked out chunk by chunk: three conditions by thread, one over the whole table.
        Assert.Equal(3 * segments.Count, before.Units.Keys.Count(k => Window(k, "thr sort at")));
        Assert.Equal(segments.Count, before.Units.Keys.Count(k => Window(k, " sort num")));

        // The log grows (by rows of the threads in order, and of the one the other way): the cells of the chunks before
        // the last two are those of the version before, a2's too, whose rows come among those of other chunks.
        int end = desk.Tree.Text.Count(c => c == '\n');
        desk.Tree = desk.Tree.WithChange(end, 0, end, 0, KeyedLine(6000) + KeyedLine(6001) + KeyedLine(6003));
        var grown = desk.Calculate(KeyedBook);
        AsOverTheWholeTable(grown, 6003);
        Equivalence.Same(desk.Fresh(KeyedBook), grown, "the log grew under windows with sort");
        var now = grown.FindTable("items")!.Segments;
        foreach (var column in new[] { "up", "down", "never" })
            foreach (var s in now.Take(now.Count - 2))
                Assert.True(Taken(before, grown, s.FirstRow, column), $"{column} at {s.FirstRow} worked out again");

        // A key of a2 in a chunk far in comes before all the others: the first row in order of its thread. What came to
        // the rows of other chunks before it changed (their next is it now); and back.
        var far = now[now.Count / 2];
        int row = Enumerable.Range(far.FirstRow, far.Cells.Rows.Length).First(j => Thread(j) == "a2");
        int line = row + 1, from = $"r{row},{(row % 3 == 1 ? "true" : "false")},a2,{row},".Length;
        string key = $"{A2Key(row)}";
        desk.Tree = desk.Tree.WithChange(line, from, line, from + key.Length, "-1");
        var moved = desk.Calculate(KeyedBook);
        AsOverTheWholeTable(moved, 6003);
        Equivalence.Same(desk.Fresh(KeyedBook), moved, "a key moved among the chunks");
        desk.Tree = desk.Tree.WithChange(line, from, line, from + 2, key);
        var back = desk.Calculate(KeyedBook);
        AsOverTheWholeTable(back, 6003);
        Equivalence.Same(desk.Fresh(KeyedBook), back, "a key moved back");

        // A key of a0 in the chunk far in comes before all the others: the rows of a0 of each chunk before it, apart from
        // the other chunks' until now, are not now (that chunk's come about theirs), though no row comes among theirs. Then
        // one in a chunk after it, before that one: so too the chunks between them, of a version that put a0 in order. Where
        // their answers are is told now, not taken from the version before, when there was none to tell (DESIGN.md §11.58).
        (int Line, int From, string Key) A0Key(Segment s)
        {
            int j = Enumerable.Range(s.FirstRow, s.Cells.Rows.Length).First(j => Thread(j) == "a0");
            return (j + 1, $"r{j},{(j % 3 == 1 ? "true" : "false")},a0,{j},".Length, $"{j / 8}");
        }
        var (one, other) = (A0Key(far), A0Key(now[now.Count - 2]));
        desk.Tree = desk.Tree.WithChange(one.Line, one.From, one.Line, one.From + one.Key.Length, "-1");
        var spanned = desk.Calculate(KeyedBook);
        AsOverTheWholeTable(spanned, 6003);
        Equivalence.Same(desk.Fresh(KeyedBook), spanned, "a chunk's rows came about others'");
        desk.Tree = desk.Tree.WithChange(other.Line, other.From, other.Line, other.From + other.Key.Length, "-2");
        var spannedMore = desk.Calculate(KeyedBook);
        AsOverTheWholeTable(spannedMore, 6003);
        Equivalence.Same(desk.Fresh(KeyedBook), spannedMore, "another chunk's rows came about others'");
        desk.Tree = desk.Tree.WithChange(other.Line, other.From, other.Line, other.From + 2, other.Key);
        desk.Tree = desk.Tree.WithChange(one.Line, one.From, one.Line, one.From + 2, one.Key);
        Equivalence.Same(desk.Fresh(KeyedBook), desk.Calculate(KeyedBook), "and back");

        // A row of a2 whose next is of its own chunk, before the chunk far in: the key there, made the same as that row's,
        // comes between them now (a key the same, in the order of the rows). The answer came from outside where it did not.
        var a2 = Enumerable.Range(0, 6000).Where(j => Thread(j) == "a2").OrderBy(A2Key).ThenBy(j => j).ToList();
        int ChunkOf(int j) => now.FindLastIndex(s => s.FirstRow <= j);
        int p = Enumerable.Range(0, a2.Count - 1).First(q => ChunkOf(a2[q]) == ChunkOf(a2[q + 1]) && ChunkOf(a2[q]) < ChunkOf(row) && A2Key(a2[q + 1]) > A2Key(a2[q])
            && !a2.Any(j => j != row && A2Key(j) == A2Key(a2[q]) && j > a2[q] && j < row));
        desk.Tree = desk.Tree.WithChange(line, from, line, from + key.Length, $"{A2Key(a2[p])}");
        var between = desk.Calculate(KeyedBook);
        AsOverTheWholeTable(between, 6003);
        Equivalence.Same(desk.Fresh(KeyedBook), between, "a key came between a row and its answer in its chunk");
        var items = between.FindTable("items")!;
        Assert.Equal($"{row:N0}", between.Format(between.GetCell(items, a2[p], items.Find("up")!)));
        desk.Tree = desk.Tree.WithChange(line, from, line, from + $"{A2Key(a2[p])}".Length, key);
        Equivalence.Same(desk.Fresh(KeyedBook), desk.Calculate(KeyedBook), "and back");

        // The answer of a2 on a row, from another chunk: its value changes, not where it is. The row asking reads it there.
        int q = Enumerable.Range(0, a2.Count - 1).First(q => ChunkOf(a2[q]) != ChunkOf(a2[q + 1]) && ChunkOf(a2[q]) > 0 && ChunkOf(a2[q + 1]) > 0);
        int answered = a2[q + 1], at = $"r{answered},{(answered % 3 == 1 ? "true" : "false")},a2,".Length;
        desk.Tree = desk.Tree.WithChange(answered + 1, at, answered + 1, at + $"{answered}".Length, "99999");
        var valued = desk.Calculate(KeyedBook);
        AsOverTheWholeTable(valued, 6003);
        Equivalence.Same(desk.Fresh(KeyedBook), valued, "the value of an answer from another chunk");
        Assert.Equal("99,999", valued.Format(valued.GetCell(valued.FindTable("items")!, a2[q], valued.FindTable("items")!.Find("up")!)));
        desk.Tree = desk.Tree.WithChange(answered + 1, at, answered + 1, at + 5, $"{answered}");
        Equivalence.Same(desk.Fresh(KeyedBook), desk.Calculate(KeyedBook), "and its value back");

        // A key that is empty: over the whole table, after all the others (as `sort` lists it, DESIGN.md §11.406); and back.
        desk.Tree = desk.Tree.WithChange(line, from, line, from + key.Length, "");
        var empty = desk.Calculate(KeyedBook);
        AsOverTheWholeTable(empty, 6003);
        Equivalence.Same(desk.Fresh(KeyedBook), empty, "an empty key");
        Assert.DoesNotContain(empty.Diagnostics, d => d.Severity == Severity.Error);
        desk.Tree = desk.Tree.WithChange(line, from, line, from, key);
        var told = desk.Calculate(KeyedBook);
        AsOverTheWholeTable(told, 6003);
        Equivalence.Same(desk.Fresh(KeyedBook), told, "a key told again");
    }

    [Fact]
    public void A_column_made_again_whose_cells_come_to_what_they_were_is_read_as_it_was()
    {
        // (DESIGN.md §11.18: the formula said another way, to the same cells. The keys of the pivot by it, chunk by chunk,
        // read the blocks of its cells: those of the version before, so they are taken as they were.)
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate();
        // (Written with another blank: a statement of another text, so a column made again.)
        string again = Book.Replace("col month = day.yearMonth", "col month =  day.yearMonth");
        Assert.NotEqual(Book, again);
        var after = desk.Calculate(again);
        Assert.Empty(after.Diagnostics);
        Assert.NotSame(before.Units[new CellsKey("items", "month")], after.Units[new CellsKey("items", "month")]);
        Same(after, desk.Fresh(again));
        int chunks = after.FindTable("items")!.Segments.Count;
        Assert.True(chunks > 1);
        Assert.Equal(chunks, after.Backdated);
        var keys = after.Units.Where(u => u.Key is ChunkKey { What: ("keys", "month", -1, null) }).ToList();
        Assert.Equal(chunks, keys.Count);
        Assert.All(keys, u => Assert.Same(before.Units[u.Key], u.Value));

        // Cells that come to something else: none is as it was.
        string other = Book.Replace("col month = day.yearMonth", "col month = day.year");
        var changed = desk.Calculate(other);
        Same(changed, desk.Fresh(other));
        Assert.Equal(0, changed.Backdated);
    }

    [Fact]
    public void What_level_made_no_level_of_is_taken_after_an_edit_elsewhere_and_read_again_only_in_the_chunk_typed_in()
    {
        // (DESIGN.md §11.105: it went through every row of the column at every keystroke, a log of millions of rows too.)
        string book = Book.Replace("check taxed > 0円", "check taxed > 0円\n  col lv = level(id)");
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate(book);
        Assert.Contains("made no level of 5,000 rows", Assert.Single(before.Diagnostics, d => d.Code == "SR236").Message);
        var key = Assert.Single(before.Units.Keys, k => k is LeafKey { Kind: "oddLevels" });

        // An edit of the book that the column does not read: the unit as it was, and what it said said again.
        string other = book.Replace("value rate = 10%", "value rate = 11%");
        var elsewhere = desk.Calculate(other);
        Equivalence.Same(desk.Fresh(other), elsewhere, "an edit the levels do not read");
        Assert.Same(before.Units[key], elsewhere.Units[key]);
        Assert.Single(elsewhere.Diagnostics, d => d.Code == "SR236");

        // A cell typed in the file: read again in its chunk only.
        desk.Tree = desk.Tree.WithChange(2501, 0, 2501, 1, "Q");
        var typed = desk.Calculate(other);
        Equivalence.Same(desk.Fresh(other), typed, "a cell typed under the levels");
        var chunks = typed.Units.Where(u => u.Key is ChunkKey { What: ("oddLevels", "lv") }).ToList();
        Assert.True(chunks.Count > 1);
        Assert.Equal(chunks.Count - 1, chunks.Count(u => elsewhere.Units.TryGetValue(u.Key, out var was) && ReferenceEquals(was, u.Value)));
        Assert.Contains("made no level of 5,000 rows", Assert.Single(typed.Diagnostics, d => d.Code == "SR236").Message);
    }

    [Fact]
    public void What_reads_a_column_made_again_is_taken_once_its_cells_came_to_what_they_were()
    {
        // (DESIGN.md §11.50: the blocks of a column made again come back to those of the version before when it is worked
        // out whole. What compares them before then, a table chosen by it, the pivot by a column read from it, a column
        // that reads it at its rows, saw new blocks, and was made again.)
        string book = Book.Replace("check taxed > 0円", "check taxed > 0円\n  col dear = taxed > 3000円\n  col level = if(dear, \"high\", \"low\")")
            + "\n\ntable high from items\n  where dear\n\npivot byLevel from items\n  rows level\n  col n = count()\n";
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate(book);
        Assert.Empty(before.Diagnostics);
        string again = book.Replace("col taxed = price * (1 + rate)", "col taxed =  price * (1 + rate)");
        Assert.NotEqual(book, again);
        var after = desk.Calculate(again);
        Equivalence.Same(desk.Fresh(again), after, "a column made again to the same cells");
        int chunks = after.FindTable("items")!.Segments.Count;
        Assert.True(chunks > 1);
        // Only taxed is worked out again; dear and level, which read it at their rows, take their cells as they were.
        Assert.Equal(chunks, after.Backdated);
        foreach (var column in new[] { "dear", "level" })
            Assert.All(after.FindTable("items")!.Segments, s => Assert.True(Taken(before, after, s.FirstRow, column), $"{column} at {s.FirstRow}"));
        // What the table chosen by dear and the pivot by level know of each chunk: as it was.
        var chunked = after.Units.Where(u => u.Key is ChunkKey { What: ("where", "dear") or ("keys", "level", -1, null) }).ToList();
        Assert.Equal(2 * chunks, chunked.Count);
        Assert.All(chunked, u => Assert.Same(before.Units[u.Key], u.Value));
    }

    [Fact]
    public void The_lines_of_the_rows_of_a_chunk_that_stayed_where_it_was_are_those_of_the_version_before()
    {
        // (DESIGN.md §11.21: `line()` reads the lines its rows stand on; a chunk that starts on the same line keeps them.)
        string book = Book.Replace("col month = day.yearMonth", "col month = day.yearMonth\n  col at = line()\n  col far = at * 2");
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate(book);
        Assert.Empty(before.Diagnostics);

        // A cell typed: no row moved, so the lines far from it are those of the version before.
        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate(book);
        Same(after, desk.Fresh(book));
        Assert.True(Taken(before, after, 10, "at"));
        Assert.True(Taken(before, after, 4990, "at"));
        Assert.True(Taken(before, after, 4990, "far"));

        // A row put in near the top: every chunk under it stands on other lines, though most stayed as they were.
        desk.Tree = desk.Tree.WithChange(3, 0, 3, 0, "x1,2027-01-15,100,1\n");
        var moved = desk.Calculate(book);
        Same(moved, desk.Fresh(book));
        Assert.Equal("4992", moved.Format(Cell(moved, 4990, "at")));
        Assert.False(Taken(after, moved, 4990, "at"));
        Assert.True(Taken(after, moved, 4990, "price"));
    }

    [Fact]
    public void A_pivot_counts_and_adds_up_under_a_condition_chunk_by_chunk()
    {
        // (DESIGN.md §11.20: `count(where …)` and `sum(col where …)` in a pivot, from the chunks' subtotals of the rows the
        // condition keeps; of the pivot's source, and of the rows a `where` of the pivot keeps of a file's table.)
        string book = Book.Replace("col month = day.yearMonth", "col month = day.yearMonth\n  col stamp = datetime(day, \"10:00:00\")") + """


            value floor = 3000円

            pivot dearByMonth from items
              rows month
              col dear = count(where taxed > floor)
              col dearSum = sum(price where taxed > floor and qty > 2)
              col first = min(stamp)
              col last = max(stamp where qty > 2)

            pivot keptByMonth from items
              where qty > 0
              rows month
              col dear = count(where taxed > floor)
              col many = sum(price where qty >= 3)
              col first = min(stamp where qty >= 3)
            unit 円
            """;
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate(book);
        Assert.Empty(before.Diagnostics);
        Same(before, desk.Fresh(book));
        var grouped = before.Units.Keys.OfType<ChunkKey>().Where(k => k.What is ValueTuple<string, string, string, string?, string?> { Item1: "grouped", Item5: not null }).ToList();
        Assert.Contains(grouped, k => k.What is ValueTuple<string, string, string, string?, string?> { Item3: "", Item4: null, Item5: "taxed > floor" });
        Assert.Contains(grouped, k => k.What is ValueTuple<string, string, string, string?, string?> { Item3: "price", Item4: "qty > 0", Item5: "qty >= 3" });
        Assert.Contains(grouped, k => k.What is ValueTuple<string, string, string, string?, string?> { Item3: "stamp", Item4: "qty > 0", Item5: "qty >= 3" });
        var dear = before.FindTable("dearByMonth")!;
        Assert.Equal("2027-01-15 10:00:00", before.Format(before.GetCell(dear, 0, dear.Find("first")!)));

        // A cell typed: the same as from nothing, and only that chunk's subtotals made again.
        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate(book);
        Same(after, desk.Fresh(book));
        var touched = after.FindTable("items")!.Segments.Single(s => s.FirstRow <= 2500 && 2500 < s.FirstRow + s.Cells.Rows.Length).Cells;
        foreach (var key in grouped.Where(k => after.FindTable("items")!.Segments.Any(s => ReferenceEquals(s.Cells, k.Chunk))))
            Assert.Same(before.Units[key], after.Units[key]);
        Assert.Contains(after.Units.Keys.OfType<ChunkKey>(), k => ReferenceEquals(k.Chunk, touched) && k.What is ValueTuple<string, string, string, string?, string?> { Item1: "grouped", Item5: "taxed > floor" });

        // The value the condition reads changed: every chunk counted again, as from nothing.
        string lower = book.Replace("value floor = 3000円", "value floor = 2000円");
        var moved = desk.Calculate(lower);
        Same(moved, desk.Fresh(lower));
        Assert.NotEqual(before.Format(before.GetCell(before.FindTable("dearByMonth")!, 0, before.FindTable("dearByMonth")!.Find("dear")!)),
            moved.Format(moved.GetCell(moved.FindTable("dearByMonth")!, 0, moved.FindTable("dearByMonth")!.Find("dear")!)));

        // A condition that is not true or false on some row: said as it always was.
        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "x");
        string wrong = book.Replace("count(where taxed > floor)\n  col dearSum", "count(where price)\n  col dearSum");
        Assert.NotEqual(book, wrong);
        var failed = desk.Calculate(wrong);
        Same(failed, desk.Fresh(wrong));
        Assert.NotEmpty(failed.Diagnostics);
    }

    [Fact]
    public void After_a_secret_is_typed_only_its_chunk_is_looked_through_for_secrets()
    {
        // (DESIGN.md §11.20: the rows that seem to hold a secret are counted chunk by chunk.)
        const string book = "table items from \"items.csv\"\n  mask secrets\n";
        var csv = new StringBuilder("id,note\n");
        for (int i = 0; i < 5000; i++) csv.Append('r').Append(i).Append(',').Append(i % 1000 == 7 ? "password=hunter2hunter2" : "nothing here at all").Append('\n');
        var desk = new Desk(csv.ToString());
        var before = desk.Calculate(book);
        Assert.StartsWith("5 rows of 'items'", Assert.Single(before.Diagnostics).Message);
        var secrets = before.Units.Where(u => u.Key is ChunkKey { What: ValueTuple<string, string> { Item1: "secrets" } }).ToList();
        Assert.Equal(before.FindTable("items")!.Segments.Count, secrets.Count);

        // Row 2500 is on line 2501: "nothing" becomes "pwd=zzzzzz".
        desk.Tree = desk.Tree.WithChange(2501, 6, 2501, 13, "pwd=zzzzzz");
        var after = desk.Calculate(book);
        Same(after, desk.Fresh(book));
        Assert.StartsWith("6 rows of 'items'", Assert.Single(after.Diagnostics).Message);
        // (The chunk the edit is in is another chunk; every other is as it was, and so is what was found in it.)
        var now = after.FindTable("items")!.Segments.Select(s => s.Cells).ToHashSet(ReferenceEqualityComparer.Instance);
        Assert.Equal(secrets.Count - 1, secrets.Count(u => now.Contains(((ChunkKey)u.Key).Chunk)));
        foreach (var (key, unit) in secrets)
            if (now.Contains(((ChunkKey)key).Chunk)) Assert.Same(unit, after.Units[key]);
    }

    [Fact]
    public void A_condition_said_in_a_value_or_a_text_is_told_chunk_by_chunk()
    {
        // (DESIGN.md §11.12: where no row asks, the rows a condition keeps of a file's table are those of the chunks' units.)
        const string where = "price > 3000円";
        string book = Book + "\n\nvalue dear = sum(items.price where " + where + ")\n";
        const string text = "{{ count(items.id where " + where + ") }} and {{ dear }}";
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate(book);
        Assert.Empty(before.Diagnostics);
        Assert.Equal(desk.Fresh(book).Embed(text), before.Embed(text));
        Assert.Contains(before.Units.Keys.OfType<ChunkKey>(), k => k.What is ("where", where));
        // (The chunks side by side, DESIGN.md §11.13: all of them, as the condition reads only cells made already.)
        Assert.True(before.ChunksBesides.Any(b => b.What is ("where", where) && b.Made == b.Of && b.Of > 1),
            $"{before.FindTable("items")!.Segments.Count} chunks; beside: {string.Join("; ", before.ChunksBesides)}");

        // A condition only a text says: a version that changes nothing takes the quote as it was, and what is known of the
        // chunks of its condition (DESIGN.md §11.15), though nothing but the quote read them.
        const string cheap = "price < 1000円";
        const string quoting = "{{ count(items.id where " + cheap + ") }}";
        string told1 = before.Embed(quoting);
        var same = desk.Calculate(book);
        Assert.Equal(told1, same.Embed(quoting));
        var cheapChunks = same.Units.Where(u => u.Key is ChunkKey { What: ("where", cheap) }).ToList();
        Assert.True(cheapChunks.Count > 1);
        Assert.All(cheapChunks, u => Assert.Same(before.Units[u.Key], u.Value));
        Assert.DoesNotContain(same.ChunksBesides, b => b.What is ("where", cheap));

        // A condition that makes something as it is told (the whole column added up, kept for every row that asks): the
        // chunks that would make it are given up beside the others, and made alone, to the same end.
        const string above = "price > avg(items.price)";
        string averaged = book + "\nvalue above = count(items.id where " + above + ")\n";
        var other = new Desk(Csv(5000)).Calculate(averaged);
        Assert.Contains(other.ChunksBesides, b => b.What is ("where", above) && b.Made < b.Of);
        Assert.Equal(new Desk(Csv(5000)).Fresh(averaged).Embed("{{ above }}"), other.Embed("{{ above }}"));
        Assert.Equal("2,500", other.Embed("{{ above }}"));

        // Row 2500 (on line 2501) is kept now: its price 2600 becomes 9600. Only its chunk is told again.
        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate(book);
        Assert.Equal(desk.Fresh(book).Embed(text), after.Embed(text));
        Assert.NotEqual(before.Embed(text), after.Embed(text));
        var touched = after.FindTable("items")!.Segments.Single(s => s.FirstRow <= 2500 && 2500 < s.FirstRow + s.Cells.Rows.Length).Cells;
        var told = after.Units.Where(u => u.Key is ChunkKey { What: ("where", where) } && !(before.Units.TryGetValue(u.Key, out var was) && ReferenceEquals(was, u.Value)))
            .Select(u => (ChunkKey)u.Key).ToList();
        Assert.NotEmpty(told);
        Assert.All(told, k => Assert.Same(touched, k.Chunk));

        // A row it cannot tell (an empty price): as the rows gone through one by one say.
        var price = new CsvSheet(desk.Tree).Locate(3500, 2)!;
        desk.Tree = desk.Tree.WithChange(price.StartLine, price.StartCharacter, price.EndLine, price.EndCharacter, "");
        var third = desk.Calculate(book);
        var fresh = desk.Fresh(book);
        Assert.Equal(fresh.Embed(text), third.Embed(text));
        Same(third, fresh);
    }

    [Fact]
    public void A_column_worked_out_ahead_does_not_read_a_table_before_it_is_made()
    {
        // (DESIGN.md §11.263; random edits, number 201.) `lasted` reads `began` at its own rows, and `began` reads the
        // pair made from these very rows. In the next version the pair looks again for the rows that begin (the value
        // its condition reads changed), chunk by chunk, which settles the columns of `items`; `lasted` looks whether
        // the cells it read came to what they were, and `began` was worked out there, while the pair was being made:
        // every cell of it said SR215. Opened anew, its cells are worked out after the tables are made.
        static string Of(int low) => $$"""
            value low = {{low}}
            table items from "items.csv"
              col price : 円
              col qty : int
              col began = first(spans at this.day).started
              col lasted = day - began

            pair spans from items
              time day
              start started = qty = low
              end ended = qty = 5
            unit 円
            """;
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate(Of(0));
        Same(before, desk.Fresh(Of(0)));
        Assert.DoesNotContain(before.Diagnostics, d => d.Code == "SR215");
        Assert.True(before.FindTable("items")!.Segments.Count > 1);

        var after = desk.Calculate(Of(1));
        Assert.DoesNotContain(after.Diagnostics, d => d.Code == "SR215");
        Same(after, desk.Fresh(Of(1)));
        // (And the version after, which takes what this one left.)
        Same(desk.Calculate(Of(1)), desk.Fresh(Of(1)));
    }

    [Fact]
    public void A_value_looked_at_ahead_does_not_read_a_table_before_it_is_made()
    {
        // (DESIGN.md §11.265.) `more` reads the value `spanned`, which counts the pair made from these very rows. In the
        // next version the pair is made again, which settles the columns of `items`: whether `more` can be taken is
        // told by whether what it read is the same, and the value was worked out there to see, before the pair was.
        static string Of(int low) => $$"""
            value low = {{low}}
            value spanned = count(spans)
            table items from "items.csv"
              col price : 円
              col qty : int
              col more = qty + spanned

            pair spans from items
              time day
              start started = qty = low
              end ended = qty = 5
            unit 円
            """;
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate(Of(0));
        Same(before, desk.Fresh(Of(0)));
        Assert.DoesNotContain(before.Diagnostics, d => d.Code == "SR215");

        var after = desk.Calculate(Of(1));
        Assert.DoesNotContain(after.Diagnostics, d => d.Code == "SR215");
        Same(after, desk.Fresh(Of(1)));
        Assert.Equal(desk.Fresh(Of(1)).Embed("{{ spanned }}"), after.Embed("{{ spanned }}"));
        Same(desk.Calculate(Of(1)), desk.Fresh(Of(1)));
    }

    [Fact]
    public void A_quote_not_asked_for_in_one_version_is_taken_in_the_next()
    {
        // (DESIGN.md §11.32: a version whose preview was not shown, typed on fast, asked for no quote; the next counted every
        // quote of the whole file again, a second and more of a log of a million rows.)
        const string cheap = "price < 1000円";
        const string quoting = "{{ count(items.id where " + cheap + ") }}";
        var desk = new Desk(Csv(5000));
        var first = desk.Calculate();
        string told = first.Embed(quoting);
        Assert.Equal("900", told);
        bool Quote(object k) => k is LeafKey { Kind: "quote" };
        var quote = first.Units.Single(u => Quote(u.Key));

        // One version that shows nothing, then one that does: the quote of the first, and what it read of the chunks.
        desk.Calculate();
        var third = desk.Calculate();
        Assert.Equal(told, third.Embed(quoting));
        Assert.Same(quote.Value, third.Units[quote.Key]);
        var chunks = third.Units.Where(u => u.Key is ChunkKey { What: ("where", cheap) }).ToList();
        Assert.True(chunks.Count > 1);
        Assert.All(chunks, u => Assert.Same(first.Units[u.Key], u.Value));

        // A row it counts changed in the version that showed nothing: counted again, as from nothing.
        void Price(int row, string price)
        {
            var at = new CsvSheet(desk.Tree).Locate(row, 2)!;
            desk.Tree = desk.Tree.WithChange(at.StartLine, at.StartCharacter, at.EndLine, at.EndCharacter, price);
        }
        Price(100, "1200");      // (counted no more)
        desk.Calculate();
        Price(3000, "800");      // (counted now)
        desk.Calculate();
        Price(4000, "");         // (a row it cannot tell)
        desk.Calculate();
        var last = desk.Calculate();
        Assert.Equal(desk.Fresh().Embed(quoting), last.Embed(quoting));
    }

    /// <summary>A version given up while it was made, having made what the test is about. Given up later and later until one is
    /// made to the end; then between the last given up and that one, as what is wanted may be made only there (the CI, 2026-12-22:
    /// given up at one time with nothing made, made to the end at twice that).</summary>
    static Workbook GivenUp(Func<CancellationToken, Action<Workbook>, Workbook> make, Func<Workbook, bool> enough)
    {
        double early = 0, late = 2;
        bool ended = false;
        Workbook? most = null;
        for (int i = 0; i < 60; i++)
        {
            double ms = ended ? (early + late) / 2 : late;
            Workbook? begun = null;
            using var soon = new CancellationTokenSource(TimeSpan.FromMilliseconds(ms));
            try
            {
                make(soon.Token, b => begun = b);
                (ended, late) = (true, ms);
            }
            catch (OperationCanceledException)
            {
                if (begun is not null && enough(begun)) most = begun;
                early = ms;
                if (!ended) late = ms * 2;
            }
            if (ended && most is not null) return most;
            // (How long it takes is not the same each time: closed in on nothing, look again more widely.)
            if (ended && late - early < 1) (early, late) = (early / 2, late * 2);
        }
        throw new InvalidOperationException("no version given up had made what is wanted");
    }

    [Fact]
    public void What_a_version_given_up_made_to_the_end_is_taken_by_the_next()
    {
        // (DESIGN.md §11.37: a letter typed while a book was calculated gave up all it had made, and the next began again
        // where that one had: typed on, a book of many rows was never made at all until the typing stopped.)
        var desk = new Desk(Csv(50_000));
        var first = desk.Calculate();
        string book = Book.Replace("value rate = 10%", "value rate = 11%");
        // What it made to the end that the first had not: taken by the next, which is as a book made from nothing.
        List<KeyValuePair<object, Calc>> Made(Workbook w) =>
            w.Units.Where(u => u.Value.Done && !(first.Units.TryGetValue(u.Key, out var was) && ReferenceEquals(was, u.Value))).ToList();
        var most = GivenUp((soon, begun) => new Workbook(book, desk.Dir, desk.Sources, soon, first, begun), w => Made(w).Count > 0);
        var made = Made(most);
        var next = new Workbook(book, desk.Dir, desk.Sources, default, most);
        Assert.All(made, u => Assert.Same(u.Value, next.Units[u.Key]));
        Same(next, desk.Fresh(book));
    }

    [Fact]
    public void The_blocks_a_column_given_up_halfway_worked_out_are_taken_by_the_next()
    {
        // (DESIGN.md §11.39: typed on while a heavy column was calculated, each letter began it again from nothing.)
        // The rows of a high price read `rate2`, those of the first blocks do not: worked out side by side (§11.6), what
        // they read is the column's only when it is put in, given up too.
        var desk = new Desk(Csv(100_000));
        string Of(string rate2) => Book.Replace("value rate = 10%", "value rate = 10%\nvalue rate2 = " + rate2)
            .Replace("col taxed = price * (1 + rate)", "col taxed = if(price > 60000円, price * (1 + rate2), price * (1 + rate))");
        var first = desk.Calculate();
        string book = Of("5%");
        var most = GivenUp((soon, begun) => new Workbook(book, desk.Dir, desk.Sources, soon, first, begun),
            w => w.FindTable("items") is { } t && t.Find("taxed") is { } taxed
                && t.Segments.Select(s => s.Cells).Distinct().Any(chunk => taxed.Cells.BlockOf(chunk) is not null));
        object? BlockOf(Workbook w, ChunkCells chunk) => w.FindTable("items")!.Find("taxed")!.Cells.BlockOf(chunk);
        int Taken(Workbook next) =>
            next.FindTable("items")!.Segments.Select(s => s.Cells).Distinct().Count(chunk => BlockOf(next, chunk) is { } b && ReferenceEquals(b, BlockOf(most!, chunk)));

        // The same book: the blocks worked out there are taken, and it is as a book made from nothing.
        var same = new Workbook(book, desk.Dir, desk.Sources, default, most);
        Same(same, desk.Fresh(book));
        int taken = Taken(same);
        Assert.True(taken > 0, "no block taken");

        // `rate2` changed: no block whose rows read it is taken (each of a price over 60,000 is worked out again).
        string other = Of("6%");
        var next = new Workbook(other, desk.Dir, desk.Sources, default, most);
        Same(next, desk.Fresh(other));
        Assert.True(Taken(next) <= taken, $"taken {Taken(next)} of {taken}");
    }

    [Fact]
    public void A_column_given_up_after_a_value_it_reads_changed_is_taken_block_by_block()
    {
        // (DESIGN.md §11.39: the column of the same green, whole in the version before the one given up, hid the one made
        // in part there: it read the value as it was, and nothing was taken. Typed on, each letter began it again.)
        var desk = new Desk(Csv(100_000));
        var first = desk.Calculate();
        string book = Book.Replace("value rate = 10%", "value rate = 11%");
        var most = GivenUp((soon, begun) => new Workbook(book, desk.Dir, desk.Sources, soon, first, begun),
            w => w.FindTable("items") is { } t && t.Find("taxed") is { } taxed && !taxed.Cells.Taken(0)
                && t.Segments.Select(s => s.Cells).Distinct().Any(chunk => taxed.Cells.BlockOf(chunk) is not null));
        // Given up once more, at once: the one after takes the blocks from the first given up, through the second.
        Workbook? again = null;
        try { _ = new Workbook(book, desk.Dir, desk.Sources, new CancellationToken(true), most, b => again = b); } catch (OperationCanceledException) { }
        var next = new Workbook(book, desk.Dir, desk.Sources, default, again ?? most);
        object? BlockOf(Workbook w, ChunkCells chunk) => w.FindTable("items")!.Find("taxed")!.Cells.BlockOf(chunk);
        int taken = next.FindTable("items")!.Segments.Select(s => s.Cells).Distinct().Count(chunk => BlockOf(next, chunk) is { } b && ReferenceEquals(b, BlockOf(most!, chunk)));
        Assert.True(taken > 0, "no block taken");
        Same(next, desk.Fresh(book));
    }

    [Fact]
    public void Columns_changed_and_changed_back_while_calculated_are_taken_whole()
    {
        // (DESIGN.md §11.41: the formulas of two columns changed, the version given up while the first was worked out, then
        // changed back: both are the columns of the version before it, whole. Their statements were let go by the version
        // given up and given back to the next: read anew from that one's tree, they were other columns.)
        var desk = new Desk(Csv(100_000));
        const string book = "table items from \"items.csv\"\n  col price : 円\n  col a = price * 2\n  col b = price * 3\nunit 円\n";
        var first = new Workbook(book, desk.Dir, desk.Sources);
        string changed = book.Replace("price * 2", "price * 4").Replace("price * 3", "price * 5");
        Calc? UnitOf(Workbook w, string column) => w.Units.GetValueOrDefault(new CellsKey("items", column));
        Workbook? between = null;
        for (int ms = 1; ms <= 4096 && between == null; ms = ms < 64 ? ms + 1 : ms * 2)
        {
            Workbook? begun = null;
            using var soon = new CancellationTokenSource(TimeSpan.FromMilliseconds(ms));
            try { _ = new Workbook(changed, desk.Dir, desk.Sources, soon.Token, first, b => begun = b); break; }
            catch (OperationCanceledException) { if (UnitOf(begun!, "a") is { Done: false } && UnitOf(begun!, "b") != null) between = begun; }
        }
        Assert.NotNull(between);
        var back = new Workbook(book, desk.Dir, desk.Sources, default, between);
        Assert.True(ReferenceEquals(UnitOf(back, "a"), UnitOf(first, "a")), "a not taken whole");
        Assert.True(ReferenceEquals(UnitOf(back, "b"), UnitOf(first, "b")), "b not taken whole");
        Same(back, new Workbook(book, desk.Dir, desk.Sources));
    }

    [Theory]
    [InlineData("a formula", "col taxed = price * (1 + rate)", "col taxed = price * (2 + rate)")]
    [InlineData("a value", "value rate = 10%", "value rate = 8%")]
    public void A_line_changed_back_after_the_version_between_was_made_takes_what_it_was(string what, string from, string to)
    {
        // (DESIGN.md §11.42: changed, the book calculated and shown, then changed back: the columns of the version before
        // the one between, which that one made again, are handed on one version further, and taken.)
        var desk = new Desk(Csv(20_000));
        var first = desk.Calculate();
        desk.Calculate(Book.Replace(from, to)).Embed("{{ sum(items.taxed) }}");
        var back = desk.Calculate();
        var key = new CellsKey("items", "taxed");
        Assert.True(ReferenceEquals(back.Units[key], first.Units[key]), $"{what}: taxed not taken");
        Same(back, desk.Fresh(Book));
        // (One version further only: changed twice, the first is let go.)
        desk.Calculate(Book.Replace(from, to));
        desk.Calculate(Book.Replace(from, to).Replace("(", "( "));
        Assert.False(ReferenceEquals(desk.Calculate().Units[key], first.Units[key]), $"{what}: held two versions on");
    }

    [Fact]
    public void A_quote_typed_over_is_not_held_once_a_version_is_shown()
    {
        // (DESIGN.md §11.34: what a version held and never asked for was handed on whether or not it was shown, and a quote
        // typed on left one behind at every key, held for good with what it read.)
        var desk = new Desk(Csv(5000));
        desk.Calculate().Embed("{{ count(items.id where price < 1) }}");
        Workbook last = null!;
        for (int i = 2; i <= 20; i++) { last = desk.Calculate(); last.Embed("{{ count(items.id where price < " + i + ") }}"); }
        var held = (System.Collections.IEnumerable)typeof(Workbook).GetField("_before", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(last)!;
        int quotes = held.Cast<object>().Count(e => e.GetType().GetProperty("Key")!.GetValue(e) is LeafKey { Kind: "quote" });
        // (The last one, and the one before it, handed on one version further to be taken if it is written back: §11.42.)
        Assert.True(quotes <= 2, $"held {quotes} quotes");
    }

    [Fact]
    public void The_rows_a_table_marks_are_a_unit_taken_while_its_marks_and_rows_stay_and_told_chunk_by_chunk()
    {
        // (DESIGN.md §11.25: the grid of a file marks the rows a book marks after every version; they were asked of every row.)
        string book = Book.Replace("  check taxed > 0円\n", "  check taxed > 0円\n  mark where taxed > 3300円\n");
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate(book);
        var marked = before.MarkedRows(before.FindTable("items")!);
        // (taxed = (100 + i) × 1.1 > 3300: the rows from 2901.)
        Assert.Equal(Enumerable.Range(2901, 2099), marked);
        Assert.Contains(before.Units.Keys, k => k is LeafKey { Kind: "marked" });
        Assert.Contains(before.Units.Keys.OfType<ChunkKey>(), k => k.What is ("where", "taxed > 3300円"));

        // The book's text changed elsewhere (a page): the marked rows are those of the version before.
        string paged = book + "\n\npage notes\n  a word\n";
        var same = desk.Calculate(paged);
        Assert.Same(marked, same.MarkedRows(same.FindTable("items")!));
        Assert.True(same.IsMarked(same.FindTable("items")!, 2901));
        Assert.False(same.IsMarked(same.FindTable("items")!, 2900));

        // Row 2500 is marked now (its price 2600 becomes 9600): only its chunk is told again.
        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate(paged);
        var now = after.MarkedRows(after.FindTable("items")!);
        var fresh = desk.Fresh(paged);
        Assert.Equal(fresh.MarkedRows(fresh.FindTable("items")!), now);
        Assert.Contains(2500, now);
        var touched = after.FindTable("items")!.Segments.Single(s => s.FirstRow <= 2500 && 2500 < s.FirstRow + s.Cells.Rows.Length).Cells;
        var told = after.Units.Where(u => u.Key is ChunkKey { What: ("where", "taxed > 3300円") } && !(same.Units.TryGetValue(u.Key, out var was) && ReferenceEquals(was, u.Value)))
            .Select(u => (ChunkKey)u.Key).ToList();
        Assert.NotEmpty(told);
        Assert.All(told, k => Assert.Same(touched, k.Chunk));

        // The mark changed: found anew.
        string other = paged.Replace("mark where taxed > 3300円", "mark where taxed > 5400円");
        var changed = desk.Calculate(other);
        Assert.Equal(Enumerable.Range(4810, 190).Prepend(2500), changed.MarkedRows(changed.FindTable("items")!));
    }

    [Fact]
    public void The_marked_rows_alone_follow_the_marks_when_the_marks_were_asked_for_first()
    {
        // (DESIGN.md §11.376: the preview asks where the marks are, beside its scroll bar, before the ★ is pressed. The
        // look made after that noted nothing of the marks, and was taken as it was when a mark was written or changed.)
        string Marks(int over) => Book.Replace("  check taxed > 0円\n", $"  check taxed > 0円\n  mark where taxed > {over}円\n");
        var desk = new Desk(Csv(5000));
        foreach (int over in new[] { 3300, 5400, 4400 })
        {
            var now = desk.Calculate(Marks(over));
            var items = now.FindTable("items")!;
            var marked = now.MarkedRows(items);
            Assert.NotEmpty(marked);
            Assert.Equal(marked, now.Viewed(items, [], around: 0).RowMap!);
        }
    }

    [Fact]
    public void A_table_as_the_reader_filtered_and_sorted_it_is_taken_while_what_it_reads_stays()
    {
        // (DESIGN.md §11.26: the preview filtered and sorted a table again after every version, every row of it.)
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate();
        int price = before.FindTable("items")!.Shown.ToList().FindIndex(c => c.Name == "price");
        TableData Look(Workbook wb) => wb.Viewed(wb.FindTable("items")!, [new ColumnFilter(price, ">4000")], price, descending: true);
        var looked = Look(before);
        Assert.Equal(Enumerable.Range(3901, 1099).Reverse(), looked.RowMap!);
        Assert.Contains(before.Units.Keys, k => k is LeafKey { Kind: "looked" });

        // A page written: the rows of the look are those of the version before.
        string paged = Book + "\n\npage notes\n  a word\n";
        var same = desk.Calculate(paged);
        Assert.Same(looked.RowMap, Look(same).RowMap);
        // Another look of the same table is one of its own.
        Assert.Equal(1099, same.Viewed(same.FindTable("items")!, [new ColumnFilter(price, ">4000")]).RowCount);
        // A value its column reads changed, the rows the same: let through again. (A cell asked for as it is notes nothing:
        // a look that noted only the rows was taken, and showed the rows of the rate before.)
        int taxed = same.FindTable("items")!.Shown.ToList().FindIndex(c => c.Name == "taxed");
        TableData Dear(Workbook wb) => wb.Viewed(wb.FindTable("items")!, [new ColumnFilter(taxed, ">5000")], taxed);
        Assert.Equal(554, Dear(same).RowCount);
        foreach (var rate in new[] { "50%", "10%" })
        {
            string rated = paged.Replace("value rate = 10%", "value rate = " + rate);
            var now = desk.Calculate(rated);
            Assert.Equal(Dear(desk.Fresh(rated)).RowMap!, Dear(now).RowMap!);
            // (The filter of the chunks too.)
            Assert.Equal(desk.Fresh(rated).Viewed(desk.Fresh(rated).FindTable("items")!, [new ColumnFilter(taxed, ">5000")]).RowCount,
                now.Viewed(now.FindTable("items")!, [new ColumnFilter(taxed, ">5000")]).RowCount);
        }
        same = desk.Calculate(paged);
        Assert.Equal(looked.RowMap!, Look(same).RowMap!);

        // Row 2500's price 2600 becomes 9600: it is let through, first.
        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate(paged);
        var fresh = desk.Fresh(paged);
        Assert.Equal(Look(fresh).RowMap!, Look(after).RowMap!);
        Assert.Equal(2500, Look(after).RowMap![0]);
        // The filter asked chunk by chunk: of the chunks, only the one the edit touched again.
        var touched = after.FindTable("items")!.Segments.Single(s => s.FirstRow <= 2500 && 2500 < s.FirstRow + s.Cells.Rows.Length).Cells;
        bool Filtered(object k) => k is ChunkKey { What: System.Runtime.CompilerServices.ITuple what } && what[0] is "look" or ValueTuple<string, string> { Item1: "look sorted" };
        Assert.True(same.Units.Keys.Count(Filtered) > 1);
        var asked = after.Units.Where(u => Filtered(u.Key) && !(same.Units.TryGetValue(u.Key, out var was) && ReferenceEquals(was, u.Value))).Select(u => (ChunkKey)u.Key).ToList();
        Assert.NotEmpty(asked);
        Assert.All(asked, k => Assert.Same(touched, k.Chunk));
        // A filter of the numbers of the whole column: asked of the whole table, to the same end.
        TableData Top(Workbook wb) => wb.Viewed(wb.FindTable("items")!, [new ColumnFilter(price, "top 3")]);
        Assert.Equal(Top(fresh).RowMap!, Top(after).RowMap!);
        Assert.Contains(2500, Top(after).RowMap!);

        // (DESIGN.md §11.28) Sorted chunk by chunk, and the chunks put together: as the whole table sorted, rows alike in
        // the order they come (qty and month repeat), text by its letters (id), each way, with a filter and without.
        Assert.Contains(after.Units.Keys, k => k is ChunkKey { What: System.Runtime.CompilerServices.ITuple what } && what[0] is ValueTuple<string, string> { Item1: "look sorted" });
        var shown = after.FindTable("items")!.Shown.ToList();
        foreach (var name in new[] { "qty", "month", "id", "price" })
            foreach (var down in new[] { false, true })
                foreach (ColumnFilter[] filters in new[] { [], new[] { new ColumnFilter(price, ">3000") } })
                {
                    int by = shown.FindIndex(c => c.Name == name);
                    Assert.Equal(fresh.Viewed(fresh.FindTable("items")!, [.. filters], by, down).RowMap!, after.Viewed(after.FindTable("items")!, [.. filters], by, down).RowMap!);
                }

        // A filter that cannot be read is said each time it is asked for, and keeps nothing.
        int id = after.FindTable("items")!.Shown.ToList().FindIndex(c => c.Name == "id");
        for (int i = 0; i < 2; i++) Assert.Throws<ArgumentException>(() => after.Viewed(after.FindTable("items")!, [new ColumnFilter(id, "top 3")]));
    }

    [Fact]
    public void A_table_sorted_from_a_files_table_is_put_in_order_chunk_by_chunk()
    {
        // (DESIGN.md §11.29: a table chosen from a file's table and sorted was put in order again, every row it keeps, when
        // the file changed.)
        string book = Book + "\n\ntable dear from items\n  where price > 3000円\n  sort qty, month desc\nunit 円\n";
        var desk = new Desk(Csv(5000));
        // As the rows say: qty (i % 7) up, then month (1 + i % 9) down, rows alike in the order of the file.
        List<string> Expected(IEnumerable<int> kept) => [.. kept.OrderBy(i => i % 7).ThenByDescending(i => 1 + i % 9).ThenBy(i => i).Select(i => "r" + i)];
        List<string> Ids(Workbook wb)
        {
            var t = wb.FindTable("dear")!;
            return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find("id")!)))];
        }
        bool Sorting(object k) => k is ChunkKey { What: System.Runtime.CompilerServices.ITuple what } && what[0] is ValueTuple<string, string> { Item1: "sorted" };
        var before = desk.Calculate(book);
        Assert.Equal(Expected(Enumerable.Range(2901, 2099)), Ids(before));
        Assert.True(before.Units.Keys.Count(Sorting) > 1);

        // Row 2500's price 2600 becomes 9600: kept, in its place; of the chunks, only the one the edit touched is put in order again.
        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate(book);
        Assert.Equal(Expected(Enumerable.Range(2901, 2099).Prepend(2500)), Ids(after));
        Equivalence.Same(desk.Fresh(book), after, "a cell of a sorted table's source changed");
        var touched = after.FindTable("items")!.Segments.Single(s => s.FirstRow <= 2500 && 2500 < s.FirstRow + s.Cells.Rows.Length).Cells;
        var sorted = after.Units.Where(u => Sorting(u.Key) && !(before.Units.TryGetValue(u.Key, out var was) && ReferenceEquals(was, u.Value))).Select(u => (ChunkKey)u.Key).ToList();
        Assert.NotEmpty(sorted);
        Assert.All(sorted, k => Assert.Same(touched, k.Chunk));

        // Without `where`, and one way only: as the rows say.
        string all = Book + "\n\ntable dear from items\n  sort qty desc\n";
        Assert.Equal([.. Enumerable.Range(0, 5000).OrderByDescending(i => i % 7).ThenBy(i => i).Select(i => "r" + i)], Ids(desk.Calculate(all)));
    }

    [Fact]
    public void A_files_table_that_sorts_its_own_rows_puts_them_in_order_chunk_by_chunk()
    {
        // (DESIGN.md §11.47: `where` and `sort` under the table that reads the file. Its rows are put in order as those of
        // a table made from it are, chunk by chunk; what it reads and calculates, as before.)
        string book = Book.Replace("check taxed > 0円", "check taxed > 0円\n  where price > 3000円\n  sort qty, month desc");
        var desk = new Desk(Csv(5000));
        List<string> Expected(IEnumerable<int> kept) => [.. kept.OrderBy(i => i % 7).ThenByDescending(i => 1 + i % 9).ThenBy(i => i).Select(i => "r" + i)];
        List<string> Ids(Workbook wb)
        {
            var t = wb.FindTable("items")!;
            return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find("id")!)))];
        }
        bool Sorting(object k) => k is ChunkKey { What: System.Runtime.CompilerServices.ITuple what } && what[0] is ValueTuple<string, string> { Item1: "sorted" };
        var before = desk.Calculate(book);
        Assert.DoesNotContain(before.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(Expected(Enumerable.Range(2901, 2099)), Ids(before));
        Assert.True(before.Units.Keys.Count(Sorting) > 1);

        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate(book);
        Assert.Equal(Expected(Enumerable.Range(2901, 2099).Prepend(2500)), Ids(after));
        Equivalence.Same(desk.Fresh(book), after, "a cell of a files table that sorts its rows changed");
        var touched = after.FindTable("items")!.Own.Segments.Single(s => s.FirstRow <= 2500 && 2500 < s.FirstRow + s.Cells.Rows.Length).Cells;
        var sorted = after.Units.Where(u => Sorting(u.Key) && !(before.Units.TryGetValue(u.Key, out var was) && ReferenceEquals(was, u.Value))).Select(u => (ChunkKey)u.Key).ToList();
        Assert.NotEmpty(sorted);
        Assert.All(sorted, k => Assert.Same(touched, k.Chunk));
    }

    [Fact]
    public void What_is_chosen_grouped_and_marked_over_a_files_table_that_sorts_its_rows_is_worked_out_chunk_by_chunk()
    {
        // (DESIGN.md §11.48: the files table sorts its rows, so it has no chunks of its own. A table chosen from it, the
        // pivots over them and its marks are still worked out in the chunks of the file under it; after an edit, only the
        // chunk the edit touched is gone through again.)
        string book = Book.Replace("check taxed > 0円", "check taxed > 0円\n  sort month desc\n  mark where price > 5000円") +
            "\n\ntable dear from items\n  where price > 3000円\n\npivot byQty from dear\n  rows qty\n  col n = count()\n  col most = max(price)\nunit 円\n";
        var desk = new Desk(Csv(5000));
        string Of(object k) => k is ChunkKey { What: System.Runtime.CompilerServices.ITuple what } && what[0] is string kind ? kind : "";
        List<string> Ids(Workbook wb, string name)
        {
            var t = wb.FindTable(name)!;
            return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find("id")!)))];
        }
        // (month is 1 + i % 9: the latest month first, the rows of one month in the order of the file.)
        List<string> Expected(IEnumerable<int> kept) => [.. kept.OrderByDescending(i => 1 + i % 9).ThenBy(i => i).Select(i => "r" + i)];

        var before = desk.Calculate(book);
        Assert.DoesNotContain(before.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(Expected(Enumerable.Range(2901, 2099)), Ids(before, "dear"));
        // (price is 100 + i: over 5000円 from row 4901.)
        Assert.Equal(99, before.MarkedRows(before.FindTable("items")!).Count());
        foreach (var kind in new[] { "where", "keys", "grouped" }) Assert.True(before.Units.Keys.Count(k => Of(k) == kind) > 1, kind);

        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate(book);
        Assert.Equal(Expected(Enumerable.Range(2901, 2099).Prepend(2500)), Ids(after, "dear"));
        Equivalence.Same(desk.Fresh(book), after, "a cell of a files table that sorts its rows changed, under a table chosen from it and pivots");
        var touched = after.FindTable("items")!.Own.Segments.Single(s => s.FirstRow <= 2500 && 2500 < s.FirstRow + s.Cells.Rows.Length).Cells;
        var again = after.Units.Where(u => Of(u.Key) is "where" or "keys" or "grouped" && !(before.Units.TryGetValue(u.Key, out var was) && ReferenceEquals(was, u.Value))).Select(u => (ChunkKey)u.Key).ToList();
        Assert.NotEmpty(again);
        Assert.All(again, k => Assert.Same(touched, k.Chunk));

        // What the pivots come to is not of the order: the same as of the book that does not sort.
        string Cells(Workbook wb, string name)
        {
            var t = wb.FindTable(name)!;
            return string.Join("\n", Enumerable.Range(0, t.RowCount).Select(r => string.Join(",", t.Columns.Select(c => wb.Format(wb.GetCell(t, r, c))))));
        }
        var unsorted = desk.Calculate(book.Replace("\n  sort month desc", ""));
        foreach (var pivot in new[] { "byQty", "byMonth" }) Assert.Equal(Cells(unsorted, pivot), Cells(after, pivot));
        // The rows behind a row of a pivot are those of its table with that qty, in the table's order (by month: not the
        // order of the file).
        var dear = after.FindTable("dear")!;
        var byQty = after.FindTable("byQty")!;
        for (int g = 0; g < byQty.RowCount; g++)
        {
            string qty = after.Format(after.GetCell(byQty, g, byQty.Find("qty")!));
            var expected = Enumerable.Range(0, dear.RowCount).Where(r => after.Format(after.GetCell(dear, r, dear.Find("qty")!)) == qty).ToList();
            Assert.Equal(expected, byQty.Groups!.Rows(g));
        }
    }

    [Fact]
    public void A_chart_and_a_view_are_taken_while_what_they_read_stays()
    {
        // (DESIGN.md §11.27: a chart split `by` a column goes through every row of its table; a word of a page did it again.)
        string book = Book + "\n\nchart byQty from items\n  kind line\n  x month\n  y price\n  by qty\n\npivot grid from items\n  rows month, qty\n  col total = sum(price)\n\nview across from grid\n  across qty\n  show total\n";
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate(book);
        Assert.Empty(before.Diagnostics.Where(d => d.Severity == Severity.Error));
        var chart = before.Charts.Single(c => c.Name == "byQty");
        Assert.Equal(7, chart.Series.Count);
        Assert.Contains(before.Units.Keys, k => k is LeafKey { Kind: "chart" });

        string paged = book + "\n\npage notes\n  a word\n";
        var same = desk.Calculate(paged);
        Assert.Same(chart, same.Charts.Single(c => c.Name == "byQty"));
        Assert.Same(before.Views.Single(), same.Views.Single());

        // A price typed: drawn again, as from nothing.
        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate(paged);
        var fresh = desk.Fresh(paged);
        Assert.NotSame(chart, after.Charts.Single(c => c.Name == "byQty"));
        Assert.Equal(Drawn(fresh), Drawn(after));
        Assert.Equal(fresh.Views.SelectMany(v => v.Rows.SelectMany(r => r)), after.Views.SelectMany(v => v.Rows.SelectMany(r => r)));
        Same(after, fresh);

        // The chart's line changed: drawn anew.
        var other = desk.Calculate(paged.Replace("  y price\n  by qty", "  y taxed\n  by qty"));
        Assert.Equal(Drawn(desk.Fresh(paged.Replace("  y price\n  by qty", "  y taxed\n  by qty"))), Drawn(other));
        // A value the column drawn reads changed, the rows the same: drawn again. (A cell asked for as it is notes
        // nothing: a chart that noted only the rows was taken, and drew the rate before.)
        string rated = paged.Replace("  y price\n  by qty", "  y taxed\n  by qty").Replace("value rate = 10%", "value rate = 50%");
        Assert.Equal(Drawn(desk.Fresh(rated)), Drawn(desk.Calculate(rated)));

        static string Drawn(Workbook wb) => string.Join("; ", wb.Charts.Select(c => $"{c.Name}: {string.Join(",", c.Categories)} | {string.Join(" / ", c.Series.Select(s => $"{s.Name}={string.Join(",", s.Values)}"))}"));
    }

    [Fact]
    public void A_total_of_a_files_table_is_added_up_chunk_by_chunk_to_what_the_rows_give()
    {
        // (DESIGN.md §11.27: the `total` of a log read every row of it again when the log grew.)
        string book = Book.Replace("  check taxed > 0円\n", "  check taxed > 0円\n  total price, taxed\n") + "\n\ntable copy from items\n  total price, taxed\n";
        var desk = new Desk(Csv(5000));
        var before = desk.Calculate(book);
        string Totals(Workbook wb, string table) => string.Join(", ", wb.FindTable(table)!.Totals.OrderBy(t => t.Key).Select(t => $"{t.Key} = {wb.Format(t.Value)}"));
        // (The copy is no file's: its total is the rows', one by one.)
        Assert.Equal(Totals(before, "copy"), Totals(before, "items"));
        Assert.Contains("price = 12,997,500", Totals(before, "items"));

        desk.Tree = desk.Tree.WithChange(2501, 17, 2501, 18, "9");
        var after = desk.Calculate(book);
        Assert.Equal(Totals(after, "copy"), Totals(after, "items"));
        Assert.Equal(Totals(desk.Fresh(book), "items"), Totals(after, "items"));
        Assert.Contains("price = 13,004,500", Totals(after, "items"));

        // A cell that is no number: said as the rows say it.
        var cell = new CsvSheet(desk.Tree).Locate(3500, 2)!;
        desk.Tree = desk.Tree.WithChange(cell.StartLine, cell.StartCharacter, cell.EndLine, cell.EndCharacter, "");
        var empty = desk.Calculate(book);
        Same(empty, desk.Fresh(book));
        Assert.Equal(Totals(empty, "copy"), Totals(empty, "items"));
    }

    [Fact]
    public void The_rows_of_keys_are_found_where_they_are_after_each_edit()
    {
        // The index is made from the one before (DESIGN.md §11.8): a key is found where its row is now, a key said twice
        // is said, and once it is not, it is not.
        string book = Book.Replace("table items from \"items.csv\"\n", "table items from \"items.csv\"\n  key id\n");
        var desk = new Desk(Csv(5000));
        void Holds(Workbook wb, string key, int row)
        {
            Assert.Equal(row, wb.FindRow(wb.FindTable("items")!, key));
            Assert.Equal(row, desk.Fresh(book) is var fresh ? fresh.FindRow(fresh.FindTable("items")!, key) : -2);
        }
        var wb = desk.Calculate(book);
        Holds(wb, "r4990", 4990);

        // A row put in at the top: every row after it one further on.
        desk.Tree = desk.Tree.WithChange(1, 0, 1, 0, "r-1,2027-01-15,1,0\n");
        wb = desk.Calculate(book);
        Same(wb, desk.Fresh(book));
        Holds(wb, "r4990", 4991);
        Holds(wb, "r-1", 0);

        // A key typed over: the old one is gone, the new one found.
        desk.Tree = desk.Tree.WithChange(2502, 0, 2502, 5, "x2500");
        wb = desk.Calculate(book);
        Holds(wb, "r2500", -1);
        Holds(wb, "x2500", 2501);
        Holds(wb, "r4990", 4991);

        // Made the same as another's, it is said; made different again, it is not.
        desk.Tree = desk.Tree.WithChange(2502, 0, 2502, 5, "r4990");
        wb = desk.Calculate(book);
        Same(wb, desk.Fresh(book));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR210");
        desk.Tree = desk.Tree.WithChange(2502, 0, 2502, 5, "r2500");
        wb = desk.Calculate(book);
        Same(wb, desk.Fresh(book));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR210");
        Holds(wb, "r2500", 2501);
        Holds(wb, "r4990", 4991);

        // A row deleted: its key is gone, the rows after it one nearer.
        desk.Tree = desk.Tree.WithChange(12, 0, 13, 0, "");
        wb = desk.Calculate(book);
        Same(wb, desk.Fresh(book));
        Holds(wb, "r10", -1);
        Holds(wb, "r11", 11);
        Holds(wb, "r4990", 4990);
    }

    [Fact]
    public void Rows_added_and_deleted_keep_everything_in_step()
    {
        var desk = new Desk(Csv(3000));
        desk.Calculate();
        desk.Tree = desk.Tree.WithChange(1000, 0, 1500, 0, "");                              // five hundred rows gone
        Same(desk.Calculate(), desk.Fresh());
        desk.Tree = desk.Tree.WithChange(200, 0, 200, 0, "new,2027-03-01,5,1\nnew2,2027-04-01,6,2\n");
        var after = desk.Calculate();
        Same(after, desk.Fresh());
        Assert.Equal(2502, after.FindTable("items")!.RowCount);
    }

    [Fact]
    public void A_cell_that_changes_what_its_column_holds_changes_every_cell_of_it()
    {
        var desk = new Desk(Csv(3000));
        var before = desk.Calculate();
        Assert.Equal(TypeKind.Number, before.FindTable("items")!.Find("qty")!.Type.Kind);

        // One cell of the untyped column becomes a word: the column is text now, in every row.
        desk.Tree = desk.Tree.WithChange(2000, desk.Tree[2000].ContentLength - 1, 2000, desk.Tree[2000].ContentLength, "many");
        var after = desk.Calculate();
        Assert.Equal(TypeKind.Text, after.FindTable("items")!.Find("qty")!.Type.Kind);
        Assert.IsType<TextValue>(Cell(after, 5, "qty"));
        Same(after, desk.Fresh());

        // A date that is not one: the column of dates becomes text, and .month fails on every row, as a fresh calculation says.
        desk.Tree = desk.Tree.WithChange(1, 3, 1, 13, "someday");
        Same(desk.Calculate(), desk.Fresh());
    }

    [Fact]
    public void A_failed_cell_that_is_kept_is_reported_again()
    {
        var desk = new Desk(Csv(3000));
        var price = new CsvSheet(desk.Tree).Locate(49, 2)!;              // an empty price near the top
        desk.Tree = desk.Tree.WithChange(price.StartLine, price.StartCharacter, price.EndLine, price.EndCharacter, "");
        var first = desk.Calculate();
        Assert.Contains(first.Diagnostics, d => d.Code == "SR301");

        desk.Tree = desk.Tree.WithChange(2900, 0, 2900, 1, "x");         // an edit far away: the failed row is kept, not calculated
        var second = desk.Calculate();
        Assert.Contains(second.Diagnostics, d => d.Code == "SR301");
        Same(second, desk.Fresh());
    }

    // ---- pivots by chunk ----

    // Each plain aggregate beside the same one written so that the rows must be gone through
    // (a condition that is always true): the subtotals kept with the chunks must give what the rows give.
    const string Pivots = """
        table kinds
          key kind
          col label
          - a, A
          - b, B
          - c, C
          - unused, U

        table items from "items.csv"
          col kind : kinds
          col price : 円
          col month = day.yearMonth

        pivot byMonth from items
          rows month
          across kind
          cell sum(price)
          col total = sum(price)
          col total2 = sum(price where true)
          col n = count()
          col n2 = count(where true)
          col most = max(price)
          col most2 = max(price where true)
          col mean = avg(price)
          col mean2 = avg(price where true)
          check total = total2
          check n = n2
          check most = most2
          check mean = mean2

        pivot cells2 from items
          rows month
          across kind
          cell sum(price where true)

        pivot byKind from items
          rows kind, month
          col total = sum(price)
          col total2 = sum(price where true)
          check total = total2
        unit 円
        """;

    static string KindsCsv(int rows)
    {
        var sb = new StringBuilder("id,day,kind,price\n");
        for (int i = 0; i < rows; i++) sb.Append('r').Append(i).Append(",2027-0").Append(1 + i % 9).Append("-15,").Append("abc"[i % 3]).Append(',').Append(100 + i).Append('\n');
        return sb.ToString();
    }

    static void CellsAgree(Workbook wb)
    {
        var (quick, slow) = (wb.FindTable("byMonth")!, wb.FindTable("cells2")!);
        foreach (var name in new[] { "a", "b", "c", "unused" })
            for (int r = 0; r < quick.RowCount; r++)
                Assert.Equal(wb.Format(wb.GetCell(slow, r, slow.Find(name)!)), wb.Format(wb.GetCell(quick, r, quick.Find(name)!)));
    }

    [Fact]
    public void A_pivot_from_the_chunks_subtotals_gives_what_going_through_the_rows_gives()
    {
        var desk = new Desk(KindsCsv(4000));
        var first = desk.Calculate(Pivots);
        Assert.Empty(first.Diagnostics);
        Assert.All(first.Checks, c => Assert.True(c.Passed));
        CellsAgree(first);
        // A kind nothing uses is a column all the same, and a zero in the unit of what it would have added.
        Assert.Equal("0 円", first.Format(first.GetCell(first.FindTable("byMonth")!, 0, first.FindTable("byMonth")!.Find("unused")!)));

        // Edits of every sort, each compared with a calculation that kept nothing.
        desk.Tree = desk.Tree.WithChange(2001, desk.Tree[2001].ContentLength - 1, 2001, desk.Tree[2001].ContentLength, "9");   // a price
        desk.Tree = desk.Tree.WithChange(3000, 0, 3200, 0, "");                                                                 // rows gone
        desk.Tree = desk.Tree.WithChange(10, 0, 10, 0, "x,2027-11-15,b,5\n");                                                   // a month not seen before
        var second = desk.Calculate(Pivots);
        Same(second, desk.Fresh(Pivots));
        Assert.All(second.Checks, c => Assert.True(c.Passed));
        CellsAgree(second);
        Assert.Equal(10, second.FindTable("byMonth")!.RowCount);
    }

    [Fact]
    public void A_pivot_of_the_rows_a_condition_keeps_is_grouped_chunk_by_chunk_too()
    {
        // (DESIGN.md §11.10: the rows `where` keeps are, chunk by chunk of the file, those the chunk keeps.)
        const string where = "price > 2000円";
        string book = Pivots + $"""


            pivot dear from items
              where {where}
              rows month
              across kind
              cell sum(price)
              col total = sum(price)
              col total2 = sum(price where true)
              col n = count()
              col n2 = count(where true)
              col most = max(price)
              col most2 = max(price where true)
              check total = total2
              check n = n2
              check most = most2
            """;
        // (The pivot's own condition: the fourth of what the keys and the subtotals of a chunk are.)
        static bool Kept(ChunkKey k) => k.What is System.Runtime.CompilerServices.ITuple { Length: >= 4 } t && t[3] is where;
        var desk = new Desk(KindsCsv(4000));
        var before = desk.Calculate(book);
        Assert.Empty(before.Diagnostics);
        Assert.All(before.Checks, c => Assert.True(c.Passed));
        Assert.Contains(before.Units.Keys.OfType<ChunkKey>(), k => k.What is ("keys", "month", -1, where));
        Assert.Contains(before.Units.Keys.OfType<ChunkKey>(), k => Kept(k) && k.What is System.Runtime.CompilerServices.ITuple g && g[0] is "grouped");
        Same(before, desk.Fresh(book));

        // A price typed over: of the pivot's units of the chunks, only those of the chunk it is in are made again.
        desk.Tree = desk.Tree.WithChange(2001, desk.Tree[2001].ContentLength - 1, 2001, desk.Tree[2001].ContentLength, "9");
        var after = desk.Calculate(book);
        Same(after, desk.Fresh(book));
        Assert.All(after.Checks, c => Assert.True(c.Passed));
        var touched = after.FindTable("items")!.Segments.Single(s => s.FirstRow <= 2000 && 2000 < s.FirstRow + s.Cells.Rows.Length).Cells;
        var made = after.Units.Where(u => u.Key is ChunkKey k && Kept(k) && !(before.Units.TryGetValue(u.Key, out var was) && ReferenceEquals(was, u.Value)))
            .Select(u => (ChunkKey)u.Key).ToList();
        Assert.NotEmpty(made);
        Assert.All(made, k => Assert.Same(touched, k.Chunk));
        Assert.True(after.Units.Keys.OfType<ChunkKey>().Count(k => Kept(k) && !ReferenceEquals(k.Chunk, touched)) > made.Count);

        // Rows gone and put in, and a price that the condition no longer keeps: as a calculation that kept nothing.
        desk.Tree = desk.Tree.WithChange(3000, 0, 3200, 0, "");
        desk.Tree = desk.Tree.WithChange(10, 0, 10, 0, "x,2027-11-15,b,5000\n");
        desk.Tree = desk.Tree.WithChange(2501, desk.Tree[2501].ContentLength - 4, 2501, desk.Tree[2501].ContentLength, "1");
        var third = desk.Calculate(book);
        Same(third, desk.Fresh(book));
        Assert.All(third.Checks, c => Assert.True(c.Passed));
    }

    [Fact]
    public void A_group_with_an_empty_or_unknown_cell_is_reported_as_going_through_the_rows_reports_it()
    {
        var desk = new Desk(KindsCsv(3000));
        desk.Calculate(Pivots);
        var sheet = new CsvSheet(desk.Tree);
        var price = sheet.Locate(1500, 3)!;
        desk.Tree = desk.Tree.WithChange(price.StartLine, price.StartCharacter, price.EndLine, price.EndCharacter, "");   // an empty price
        var kind = new CsvSheet(desk.Tree).Locate(40, 2)!;
        desk.Tree = desk.Tree.WithChange(kind.StartLine, kind.StartCharacter, kind.EndLine, kind.EndCharacter, "zz");     // a kind that is not one

        var after = desk.Calculate(Pivots);
        Assert.Contains(after.Diagnostics, d => d.Code == "SR306");
        Assert.Contains(after.Diagnostics, d => d.Code == "SR310");
        Assert.NotNull(after.FindTable("byMonth")!.Find("(error)"));
        Same(after, desk.Fresh(Pivots));
    }

    [Fact]
    public void A_change_of_the_book_does_not_bring_back_cells_calculated_under_the_old_one()
    {
        var desk = new Desk(Csv(3000));
        var before = desk.Calculate();
        Assert.Equal("110 円", before.Format(Cell(before, 0, "taxed")));

        // The constant a formula reads: its text is not in the formula, but the cells depend on it.
        var eight = Book.Replace("rate = 10%", "rate = 8%");
        var after = desk.Calculate(eight);
        Assert.Equal("108 円", after.Format(Cell(after, 0, "taxed")));
        Same(after, desk.Fresh(eight));
        Assert.True(Taken(before, after, 0, "price"));   // the data is still kept

        var formula = Book.Replace("price * (1 + rate)", "price * 2");
        Same(desk.Calculate(formula), desk.Fresh(formula));

        var typed = Book.Replace("col price : 円", "col price : int");
        Same(desk.Calculate(typed), desk.Fresh(typed));
    }
}
