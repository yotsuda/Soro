using System.Text;

namespace Soro.Tests;

/// <summary>
/// A book read by two threads at once, as the editor's server reads it: the rows asked for while the preview of the same
/// book is put together (DESIGN.md §11.391). What a book keeps once it is asked for is kept for all who ask.
/// </summary>
public class ReadByTwoTests
{
    const int Readers = 8;

    static void AtOnce(Action<int> read)
    {
        using var start = new Barrier(Readers);
        var threads = Enumerable.Range(0, Readers).Select(i => Task.Factory.StartNew(() => { start.SignalAndWait(); read(i); }, TaskCreationOptions.LongRunning)).ToArray();
        Task.WaitAll(threads);
    }

    [Fact]
    public void The_rows_a_check_fails_for_are_asked_of_many_tables_at_once()
    {
        var text = new StringBuilder();
        for (int t = 0; t < 60; t++) text.Append($"table t{t}\n  key id\n  col id : text\n  col n : int\n  - a, 1\n  - b, 2\n  check n < 2\n\n");
        var dir = TestDirs.New();
        for (int round = 0; round < 20; round++)
        {
            var wb = new Workbook(text.ToString(), dir);
            AtOnce(i =>
            {
                for (int k = 0; k < wb.Tables.Count; k++)
                    Assert.Equal("fail", Assert.Single(wb.RowStates(wb.Tables[(k + i * 7) % wb.Tables.Count])).Value);
            });
        }
    }

    // A table as it is looked at (filtered) is made anew, and its columns are first looked for by whoever comes.
    [Fact]
    public void The_columns_of_a_table_are_found_by_all_who_look_for_them_at_once()
    {
        var text = new StringBuilder("table t\n");
        for (int c = 0; c < 200; c++) text.Append($"  col c{c} : int\n");
        text.Append("  - ").AppendJoin(", ", Enumerable.Range(0, 200)).Append('\n');
        var wb = new Workbook(text.ToString(), TestDirs.New());
        int missed = 0;
        for (int round = 0; round < 300; round++)
        {
            var looked = wb.Viewed(wb.Tables[0], [new ColumnFilter(0, "=0")]);
            AtOnce(_ => { if (looked.Find("c199") == null) Interlocked.Increment(ref missed); });
        }
        Assert.True(missed == 0, $"{missed} columns not found");
    }
}
