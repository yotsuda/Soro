using System.Text;

namespace Soro.Tests;

/// <summary>A table made from another takes the rows its `where` holds for, in the order its `sort` gives; everything else follows from that.</summary>
public class WhereSortTests
{
    const string Csv = "id,kind,amount,day\na,tool,300,2027-01-05\nb,server,1200,2027-01-03\nc,tool,,2027-02-01\nd,travel,50,2027-01-20\ne,server,700,2027-02-10\n";

    const string Head = """
        table all from data.csv
          key id
          col amount : 円
          col month = day.yearMonth

        """;

    static (Workbook Book, string Dir) Calc(string more)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "data.csv"), Csv, new UTF8Encoding(false));
        return (new Workbook(Head + more, dir), dir);
    }

    static List<string> Ids(Workbook wb, string table)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find("id")!)))];
    }

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));

    [Theory]
    [InlineData("  where kind = \"tool\"", "a, c")]
    [InlineData("  where (amount ?? 0円) >= 300円 and kind != \"tool\"", "b, e")]   // an empty cell is not zero: the condition says what it counts as
    [InlineData("  where month = 2027-01", "a, b, d")]                       // a calculated column of the table it is made from
    [InlineData("  sort amount", "d, a, e, b, c")]                           // numbers by size; the row without one last
    [InlineData("  sort amount desc", "b, e, a, d, c")]                      // …last the other way too
    [InlineData("  sort kind, amount desc", "b, e, a, c, d")]                // then by the next column
    [InlineData("  sort day desc", "e, c, d, a, b")]
    [InlineData("  where kind != \"travel\"\n  sort amount desc", "b, e, a, c")]
    public void The_rows_are_those_the_condition_holds_for_in_the_order_sorted_by(string lines, string ids)
    {
        var (wb, _) = Calc("table some from all\n" + lines + "\n");
        NoErrors(wb);
        Assert.Equal(ids, string.Join(", ", Ids(wb, "some")));
        // The table it is made from is as it was.
        Assert.Equal("a, b, c, d, e", string.Join(", ", Ids(wb, "all")));
    }

    [Fact]
    public void What_is_calculated_over_them_is_calculated_over_them()
    {
        const string more = """
            table tools from all
              where kind = "tool" or kind = "server"
              sort amount desc
              col running = cumsum(amount ?? 0円)

            pivot byKind from tools
              rows kind
              col sum = sum(amount ?? 0円)

            pivot early from all
              where month = 2027-01
              rows kind
              col sum = sum(amount)

            value total = sum(tools.amount ?? 0円)
            check sum(byKind.sum) = total
            """;
        var (wb, dir) = Calc(more);
        NoErrors(wb);
        var tools = wb.FindTable("tools")!;
        // A column calculated down the rows goes down them in their order: b 1200, e 700, a 300, c.
        Assert.Equal(["1,200 円", "1,900 円", "2,200 円", "2,200 円"], Enumerable.Range(0, 4).Select(r => wb.Format(wb.GetCell(tools, r, tools.Find("running")!))));
        Assert.Equal("2,200 円", wb.Format(wb.Values.Single(v => v.Name == "total").Value));
        var byKind = wb.FindTable("byKind")!;
        Assert.Equal(["server|1,900 円", "tool|300 円"], Enumerable.Range(0, byKind.RowCount).Select(r => string.Join("|", byKind.Columns.Select(c => wb.Format(wb.GetCell(byKind, r, c))))));
        // `where` in a pivot: only those rows of the table are grouped (travel is there, e and c are not).
        var early = wb.FindTable("early")!;
        Assert.Equal(["tool|300 円", "server|1,200 円", "travel|50 円"], Enumerable.Range(0, early.RowCount).Select(r => string.Join("|", early.Columns.Select(c => wb.Format(wb.GetCell(early, r, c))))));
        // The rows behind a row of it are rows of the table with the condition: gone to, they are lines of the file.
        var (kept, behind) = wb.Behind(early, 1)!.Value;
        Assert.Equal([2], behind.Select(r => wb.RowPlace(kept, r)!.Value.Line));

        // A row is where it is written in the file, whatever its place in the table: b is the first of tools, on line 2 of the file.
        Assert.Equal(2, wb.RowPlace(tools, 0)!.Value.Line);
        Assert.Equal((Path.Combine(dir, "data.csv"), 2, 2), wb.Locate(tools, 0, tools.Find("amount")!));
        // And from a line of the file to the row: line 5 is e, the second of tools; line 4 is d, which tools has not.
        Assert.Equal(1, wb.RowAtLine(tools, Path.Combine(dir, "data.csv"), 5));
        Assert.Equal(-1, wb.RowAtLine(tools, Path.Combine(dir, "data.csv"), 4));
        // A cell of it is not typed there: it is a cell of all (DESIGN.md §11.62). One of all is written to that row of the file.
        Assert.Contains("'tools' is made from 'all'", GridEditor.Paste(wb, Head + more, "tools", 0, "amount", "999").Message);
        var change = GridEditor.Paste(wb, Head + more, "all", 1, "amount", "999");
        Assert.True(change.Ok, change.Message);
        var edit = Assert.Single(change.Edits);
        Assert.Equal((2, "b,server,999,2027-01-03"), (edit.Line, File.ReadAllLines(Path.Combine(dir, "data.csv"))[edit.Line].Remove(edit.Start, edit.End - edit.Start).Insert(edit.Start, edit.Text)));
    }

    [Theory]
    [InlineData("table some from all\n  where amount\n", "SR233", "must come to true or false")]
    // 円 against a bare number: the unit is not guessed; how many rows it left out is said (every row with an amount,
    // not one: the empty one is not chosen, without a word), and how to write it (DESIGN.md §11.65).
    [InlineData("table some from all\n  where amount > 100\n", "SR233", "cannot be told for 4 of the 5 rows of 'all' (the first: 'a'); they are left out: cannot compare a number in 円 with a plain number in 'amount > 100': write the number with its unit (`100円`)")]
    [InlineData("table some from all\n  where amount > len(kind)\n", "SR233", "give it the unit (`(len(kind)) * 1円`)")]
    [InlineData("table some from all\n  where amount = 1200\n", "SR233", "write the number with its unit (`1200円`)")]
    [InlineData("table some from all\n  where kind = \"tool\" and amount > 100\n", "SR233", "cannot be told for the row 'a' of 'all'; it is left out")]   // one row of them (c is empty)    [InlineData("table some from all\n  sort price\n", "SR205", "'all' has no column 'price' to sort by")]
    [InlineData("table some from all\n  sort amount down\n", "SR110", "write: sort COLUMN, COLUMN desc")]
    [InlineData("table some from all\n  where kind = \"tool\"\n  where amount > 1円\n", "SR110", "one `where`")]
    public void What_cannot_be_done_is_said(string more, string code, string says)
    {
        var (wb, _) = Calc(more);
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Message.Contains(says));
    }

    [Theory]
    [InlineData("  col twice = (amount ?? 0円) * 2\n  sort twice desc", "b, e, a, d, c")]                        // sorted by what the table itself calculates
    [InlineData("  col twice = (amount ?? 0円) * 2\n  where twice >= 600円", "a, b, e")]                         // and chosen by it
    [InlineData("  col twice = (amount ?? 0円) * 2\n  col big = twice > 1000円\n  where big\n  sort twice", "e, b")]   // a column calculated from another
    [InlineData("  col late = month = 2027-02\n  where late or kind = \"travel\"\n  sort late, id desc", "d, e, c")]  // with the source's own columns
    public void The_rows_are_chosen_and_sorted_by_the_columns_the_table_calculates_too(string lines, string ids)
    {
        var (wb, _) = Calc("table some from all\n" + lines + "\n");
        NoErrors(wb);
        Assert.Equal(ids, string.Join(", ", Ids(wb, "some")));
    }

    [Fact]
    public void A_column_calculated_over_the_rows_cannot_say_which_rows_they_are()
    {
        // What is calculated down the rows goes down the rows as they are sorted: sorted by itself, it would have no order to go down.
        var (wb, _) = Calc("table some from all\n  col twice = (amount ?? 0円) * 2\n  col run = cumsum(twice)\n  sort twice desc\n");
        NoErrors(wb);
        var some = wb.FindTable("some")!;
        Assert.Equal(["2,400 円", "3,800 円", "4,400 円", "4,500 円", "4,500 円"], Enumerable.Range(0, 5).Select(r => wb.Format(wb.GetCell(some, r, some.Find("run")!))));

        var (sorted, _) = Calc("table some from all\n  col run = cumsum(amount ?? 0円)\n  sort run desc\n");
        Assert.Contains(sorted.Diagnostics, d => d.Code == "SR234" && d.Message.Contains("'run' is calculated over the rows of 'some' (cumsum(…))") && d.Message.Contains("`sort`"));
        // The rows are all there, in the order they had: the `sort` that could not be is left out.
        Assert.Equal("a, b, c, d, e", string.Join(", ", Ids(sorted, "some")));

        var (chosen, _) = Calc("table some from all\n  col share = (amount ?? 0円) / sum(amount ?? 0円)\n  col small = share < 0.1\n  where small\n");
        Assert.Contains(chosen.Diagnostics, d => d.Code == "SR234" && d.Message.Contains("'share' is calculated over the rows of 'some' (sum(…))") && d.Message.Contains("`where`"));
        Assert.Equal(5, chosen.FindTable("some")!.RowCount);
    }

    [Fact]
    public void A_pivot_is_sorted_by_a_table_made_from_it()
    {
        var (wb, _) = Calc("pivot byKind from all\n  rows kind\n  col sum = sum(amount ?? 0円)\n\ntable ranked from byKind\n  sort sum desc\n");
        NoErrors(wb);
        var ranked = wb.FindTable("ranked")!;
        Assert.Equal(["server|1,900 円", "tool|300 円", "travel|50 円"], Enumerable.Range(0, 3).Select(r => string.Join("|", ranked.Columns.Select(c => wb.Format(wb.GetCell(ranked, r, c))))));
    }

    [Fact]
    public void A_date_has_its_year_its_month_and_its_day_and_is_cut_at_its_month()
    {
        var (wb, _) = Calc("""
            table parts from all
              col y = day.year
              col m = day.month
              col d = day.day
              col ym = day.yearMonth
              col my = month.year
              col mm = month.month
              col deep = day.yearMonth.year
              col next = day.year + 1
              col big = day.year * 1000

            pivot byMonth from all
              rows month
              col n = count()
            """);
        NoErrors(wb);
        var parts = wb.FindTable("parts")!;
        string Row(int r) => string.Join("|", new[] { "y", "m", "d", "ym", "my", "mm", "deep", "next", "big" }.Select(c => wb.Format(wb.GetCell(parts, r, parts.Find(c)!))));
        // The month is the number every language gives (1 to 12); cut at its month, the date keeps its year: what rows
        // are grouped by. A year is shown without separating its thousands, and so is a year counted from it.
        Assert.Equal("2027|1|5|2027-01|2027|1|2027|2028|2,027,000", Row(0));
        Assert.Equal("2027|2|10|2027-02|2027|2|2027|2028|2,027,000", Row(4));
        Assert.Equal(2, wb.FindTable("byMonth")!.RowCount);

        // What a date does not have, and what is no date, is said with what there is.
        Assert.Contains(Calc("table parts from all\n  col q = day.quarter\n").Book.Diagnostics, d => d.Code == "SR209" && d.Message.Contains("a date has .year, .month (1 to 12), .day and .yearMonth (2027-01), not '.quarter'"));
        Assert.Contains(Calc("table parts from all\n  col q = month.day\n").Book.Diagnostics, d => d.Code == "SR209" && d.Message.Contains("a month (2027-01) has .year and .month (1 to 12), not '.day'"));
        Assert.Contains(Calc("table parts from all\n  col q = kind.year\n").Book.Diagnostics, d => d.Code == "SR209" && d.Message.Contains("needs a row of a table or a date before it"));
        // There are no functions for these: written, they are answered with how it is written.
        Assert.Contains(Calc("table parts from all\n  col q = month(day)\n").Book.Diagnostics, d => d.Code == "SR216" && d.Message.Contains("is written after a point: day.month (1 to 12), or day.yearMonth (2027-01)"));
    }
}
