using System.Text;

namespace Soro.Tests;

/// <summary>
/// cumsum adds up the rows that count up to each row, in the order of its window (DESIGN.md §11.51): each sum the one
/// before and the next row, not all of them again on each row; to the same numbers and the same mistakes as adding them up.
/// </summary>
public class CumsumTests
{
    const int N = 300;

    static string Data()
    {
        var csv = new StringBuilder("n,g,amount,k,ms\n");
        for (int n = 1; n <= N; n++)
            csv.Append($"{n},{"abc"[n % 3]},{(n % 37 == 0 ? "" : (n * 10).ToString())},{n * 11 % 301},{n}ms\n");
        return csv.ToString();
    }

    const string Book = """
        table all from "data.csv"
          key n
          col amount : 円
          col run = cumsum(amount ?? 0円)
          col some = cumsum(amount ?? 0円 where g != "b" by g)
          col sorted = cumsum(n sort k)
          col gaps = cumsum(amount)
          col times = cumsum(timespan(ms))
          col mixed = cumsum(if(n = 50, timespan(ms), amount ?? 0円))
          col zeroes = cumsum(amount where n > 1000)
        unit 円
        """;

    static Workbook Calc(string book, string file, string data)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, file), data, new UTF8Encoding(false));
        return new Workbook(book, dir);
    }

    [Fact]
    public void Each_sum_is_of_the_rows_that_count_up_to_its_row_in_their_order()
    {
        var wb = Calc(Book, "data.csv", Data());
        var t = wb.FindTable("all")!;
        Value Cell(int r, string column) => wb.GetCell(t, r, t.Find(column)!);
        static decimal? Amount(int n) => n % 37 == 0 ? null : n * 10;

        decimal run = 0, sorted, ticks = 0;
        var some = new Dictionary<char, decimal>();
        int empties = 0;
        for (int r = 0; r < N; r++)
        {
            int n = r + 1;
            char g = "abc"[n % 3];
            run += Amount(n) ?? 0;
            Assert.Equal(new NumberValue(run, Unit.Of("円")), Cell(r, "run"));

            if (g != 'b') some[g] = some.GetValueOrDefault(g) + (Amount(n) ?? 0);
            var expected = g == 'b' ? new NumberValue(0, Unit.Any) : new NumberValue(some[g], Unit.Of("円"));
            Assert.Equal(expected, Cell(r, "some"));

            // (Sorted by k: the rows whose k is at most this row's.)
            int k = n * 11 % 301;
            sorted = Enumerable.Range(1, N).Where(m => m * 11 % 301 <= k).Sum(m => (decimal)m);
            Assert.Equal(sorted, ((NumberValue)Cell(r, "sorted")).N);

            // An empty cell is not zero: from the first, each sum says how many of the rows up to it are empty.
            if (Amount(n) == null) empties++;
            if (empties == 0) Assert.Equal(new NumberValue(run, Unit.Of("円")), Cell(r, "gaps"));
            else
            {
                var e = Assert.IsType<ErrorValue>(Cell(r, "gaps"));
                Assert.Equal("SR306", e.Code);
                Assert.StartsWith($"{empties} of the {n} values of 'amount' are empty (the first is row '37' of 'all')", e.Message);
            }

            ticks += TimeSpan.FromMilliseconds(n).Ticks;
            Assert.Equal(new SpanValue(TimeSpan.FromTicks((long)ticks)), Cell(r, "times"));

            // A length of time among amounts: from it on, what cannot be added.
            if (n < 50) Assert.Equal(new NumberValue(run, Unit.Of("円")), Cell(r, "mixed"));
            else
            {
                var e = Assert.IsType<ErrorValue>(Cell(r, "mixed"));
                Assert.Equal("SR303", e.Code);
                Assert.Contains("cumsum needs numbers, but 'if(n = 50, timespan(ms), amount ?? 0円)' is a length of time", e.Message);
            }

            // No row counts: zero, in the unit of the column it would have added.
            Assert.Equal(new NumberValue(0, Unit.Of("円")), Cell(r, "zeroes"));
        }
    }

    [Fact]
    public void A_row_may_read_the_sum_of_the_rows_before_it_that_its_own_sum_adds_up()
    {
        // A stock that orders more when it ran low the day before: what is ordered reads the sum of the day before, and the
        // sum of the day adds up what was ordered. The rows before a row are added up as far as it, no further.
        const string book = """
            table days from "days.csv"
              key day
              col ordered = if((prev(stock) ?? 10) < 5, 20, 0)
              col stock = 10 + cumsum(ordered - use)
            """;
        var csv = new StringBuilder("day,use\n");
        for (int d = 1; d <= 60; d++) csv.Append($"{d},3\n");
        var wb = Calc(book, "days.csv", csv.ToString());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("days")!;
        decimal stock = 10;
        for (int r = 0; r < 60; r++)
        {
            decimal ordered = (r == 0 ? 10 : stock) < 5 ? 20 : 0;
            stock += ordered - 3;
            Assert.Equal(ordered, ((NumberValue)wb.GetCell(t, r, t.Find("ordered")!)).N);
            Assert.Equal(stock, ((NumberValue)wb.GetCell(t, r, t.Find("stock")!)).N);
        }
    }
}
