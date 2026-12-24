using System.Text;

namespace Soro.Tests;

/// <summary>
/// The cells of a column of a large table are worked out side by side when they read only their own row (DESIGN.md
/// §11.6): what they come to, and what a version made from them takes, is what one thread makes.
/// </summary>
public class ColumnsBesideTests
{
    const int Rows = 70_000;     // (more than four blocks of rows)

    const string Book = """
        table sales from "sales.csv"
          col amount = qty * price
          col kind = match(item, "^(\w)")
          col big = amount > 200000
          col late = if(id > 40000, sum(sales.qty), qty)
          col tag = if(big, kind, region)
        """;

    static string Csv(int changed = -1)
    {
        var text = new StringBuilder("id,region,item,qty,price\n");
        var rng = new Random(3);
        string[] regions = ["north", "south", "east", "west"];
        for (int i = 1; i <= Rows; i++)
        {
            int qty = rng.Next(1, 50);
            if (i == changed) qty = 99;
            text.Append($"{i},{regions[rng.Next(4)]},{(char)('a' + rng.Next(26))}item{rng.Next(100)},{qty},{rng.Next(100, 10000)}\n");
        }
        return text.ToString();
    }

    static List<string> Cells(Workbook wb)
    {
        var t = wb.FindTable("sales")!;
        var all = new List<string>();
        foreach (var c in t.Columns)
            for (int r = 0; r < t.RowCount; r++) all.Add(wb.Format(wb.GetCell(t, r, c)));
        return all;
    }

    [Fact]
    public void Cells_worked_out_side_by_side_are_those_one_thread_works_out()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "sales.csv"), Csv(), new UTF8Encoding(false));
        var wb = new Workbook(Book, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("sales")!;
        Assert.Equal(Rows, t.RowCount);
        // The columns of their rows alone went side by side; the one that reads the whole column past row 40,000 stopped there.
        var beside = wb.ColumnsBeside.Where(b => b.Table == "sales").ToDictionary(b => b.Column, b => b.Refused);
        foreach (var column in new[] { "amount", "kind", "big", "tag" })
            Assert.True(beside.TryGetValue(column, out var refused) && refused == null, $"{column}: {(beside.ContainsKey(column) ? refused : "not side by side")}");
        Assert.Contains("keeping a part of a calculation", beside["late"]);

        // Worked out here, row by row, as the book says.
        var lines = Csv().Split('\n', StringSplitOptions.RemoveEmptyEntries)[1..].Select(l => l.Split(',')).ToArray();
        long allQty = lines.Sum(f => long.Parse(f[3]));
        string Cell(int r, string column) => wb.Format(wb.GetCell(t, r, t.Find(column)!));
        foreach (int r in new[] { 0, 1, 16383, 16384, 39999, 40000, 40001, 52000, Rows - 1 })
        {
            var f = lines[r];
            long amount = long.Parse(f[3]) * long.Parse(f[4]);
            Assert.Equal(wb.Format(new NumberValue(amount, Unit.None)), Cell(r, "amount"));
            Assert.Equal(f[2][..1], Cell(r, "kind"));
            Assert.Equal(amount > 200000 ? "true" : "false", Cell(r, "big"));
            // (Past row 40,000 the cell reads the whole column: it is worked out alone.)
            Assert.Equal(wb.Format(new NumberValue(int.Parse(f[0]) > 40000 ? allQty : long.Parse(f[3]), Unit.None)), Cell(r, "late"));
            Assert.Equal(amount > 200000 ? f[2][..1] : f[1], Cell(r, "tag"));
        }
    }

    [Fact]
    public void A_version_made_from_cells_worked_out_side_by_side_is_the_book_made_anew()
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "sales.csv");
        File.WriteAllText(csv, Csv(), new UTF8Encoding(false));
        string book = Book + "\n\ntable bigs from sales\n  where big and region != \"east\"\n";
        var first = new Workbook(book, dir);
        // One cell of the file changes (in a block worked out beside others): what read it is worked out again, the rows
        // a `where` told side by side too (what it read was noted by the threads).
        File.WriteAllText(csv, Csv(changed: 30_000), new UTF8Encoding(false));
        File.SetLastWriteTimeUtc(csv, DateTime.UtcNow.AddSeconds(5));
        var after = new Workbook(book, dir, previous: first);
        var fresh = new Workbook(book, dir);
        Assert.Equal(Cells(fresh), Cells(after));
        Assert.Equal("99", after.Format(after.GetCell(after.FindTable("sales")!, 29_999, after.FindTable("sales")!.Find("qty")!)));
        Assert.Equal(Ids(fresh, "bigs"), Ids(after, "bigs"));
        Assert.NotEqual(Ids(first, "bigs"), Ids(after, "bigs"));
    }

    static List<string> Ids(Workbook wb, string table)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find("id")!)).Replace(",", ""))];
    }

    [Fact]
    public void A_row_a_where_cannot_tell_is_said_once_the_first_in_order()
    {
        // Rows 45,000 and 60,000 divide by zero (of a condition over cells worked out side by side): the first is said.
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "sales.csv"), Csv(), new UTF8Encoding(false));
        var wb = new Workbook(Book + "\n\ntable some from sales\n  where 1 / ((id - 45000) * (id - 60000)) > 0\n", dir);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR233");
        // (How many, and the first in order: DESIGN.md §11.65.)
        Assert.Contains("cannot be told for 2 of the ", said.Message);
        Assert.Contains("(the first: 45000)", said.Message.Replace(",", ""));
        Assert.Equal(44_999 + 10_000, wb.FindTable("some")!.RowCount);
    }

    [Fact]
    public void The_rows_that_seem_to_hold_a_secret_are_counted_in_every_block()
    {
        var dir = TestDirs.New();
        var text = new StringBuilder("id,note\n");
        for (int i = 1; i <= Rows; i++) text.Append($"{i},{(i is 20_000 or 50_000 or 69_000 ? "password=hunter2hunter2" : "nothing to see here at all")}\n");
        File.WriteAllText(Path.Combine(dir, "notes.csv"), text.ToString(), new UTF8Encoding(false));
        var wb = new Workbook("table notes from \"notes.csv\"\n  mask secrets\n", dir);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR227");
        Assert.StartsWith("3 rows of 'notes' in 1 files seem to hold a secret (a password or key written out, the first at", said.Message);
        Assert.Contains("20001", said.Message.Replace(",", ""));
    }
}
