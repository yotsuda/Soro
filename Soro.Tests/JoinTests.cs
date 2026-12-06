using System.Text;

namespace Soro.Tests;

/// <summary>A table made from another puts its rows beside the rows of other tables that go with them: `join`.</summary>
public class JoinTests
{
    const string Orders = "id,customer,item,qty\n1,c1,pen,2\n2,c2,ink,1\n3,c1,ink,5\n4,c9,pen,1\n5,,cap,3\n";
    const string Customers = "customer,name,region\nc1,Aoki,east\nc2,Baba,west\nc3,Chiba,east\n";

    const string Head = """
        table orders from orders.csv
          key id
        table customers from customers.csv
          key customer
        table items
          key code
          col price : 円
          col name
          - pen, 100, Pen
          - ink, 300, Ink

        """;

    static (Workbook Book, string Dir) Calc(string more)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "orders.csv"), Orders, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "customers.csv"), Customers, new UTF8Encoding(false));
        return (new Workbook(Head + more, dir), dir);
    }

    static List<string> Rows(Workbook wb, string table)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => string.Join("|", t.Shown.Select(c => wb.Format(wb.GetCell(t, r, c)))))];
    }

    static string Names(Workbook wb, string table) => string.Join(" ", wb.FindTable(table)!.Columns.Select(c => c.Name));

    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));

    [Fact]
    public void Rows_that_go_together_are_one_row_and_a_row_that_has_none_is_left_out()
    {
        var (wb, _) = Calc("table lines from orders\n  join customers on customer\n");
        NoErrors(wb);
        // The column they are joined on is there once; the joined table's columns stand after the table's own.
        Assert.Equal("id customer item qty name region", Names(wb, "lines"));
        // c9 is no customer, and an empty cell equals nothing: orders 4 and 5 are left out.
        Assert.Equal(["1|c1|pen|2|Aoki|east", "2|c2|ink|1|Baba|west", "3|c1|ink|5|Aoki|east"], Rows(wb, "lines"));
        // The tables joined are as they were.
        Assert.Equal(5, wb.FindTable("orders")!.RowCount);
    }

    [Fact]
    public void A_left_join_keeps_every_row_and_a_full_join_every_row_of_both()
    {
        var (left, _) = Calc("table lines from orders\n  left join customers on customer\n");
        NoErrors(left);
        Assert.Equal(["1|c1|pen|2|Aoki|east", "2|c2|ink|1|Baba|west", "3|c1|ink|5|Aoki|east", "4|c9|pen|1||", "5||cap|3||"], Rows(left, "lines"));

        var (full, _) = Calc("table lines from orders\n  full join customers on customer\n");
        NoErrors(full);
        // The customer no order names is a row too, and the column joined on holds its name there.
        Assert.Equal("||||Chiba|east".Replace("||||", "|c3|||"), Rows(full, "lines")[^1]);
        Assert.Equal(6, full.FindTable("lines")!.RowCount);
    }

    [Fact]
    public void Columns_with_other_names_are_joined_with_an_equals_sign_and_a_taken_name_gets_the_tables_before_it()
    {
        var (wb, _) = Calc("""
            table lines from orders
              join customers on customer
              join items on item = code
              col amount = qty * items.price
              col who = customers.name
              col what = items.name
              where customers.region = "east"
              sort amount desc
              show id, name, items.name, amount
            """);
        NoErrors(wb);
        // `name` is the customers' (joined first); the items' is items.name. `code` is a column of its own: the names differ.
        Assert.Equal("id customer item qty name region code price items.name amount who what", Names(wb, "lines"));
        Assert.Equal(["3|Aoki|Ink|1,500 円", "1|Aoki|Pen|200 円"], Rows(wb, "lines"));
        var t = wb.FindTable("lines")!;
        Assert.Equal("Aoki", wb.Format(wb.GetCell(t, 0, t.Find("who")!)));
        Assert.Equal("Ink", wb.Format(wb.GetCell(t, 0, t.Find("what")!)));

        // A pivot is made from it as from any table, by a column of either.
        var (pivot, _) = Calc("""
            table lines from orders
              join customers on customer
              join items on item = code
            pivot byRegion from lines
              rows region
              col total = sum(qty * price)
            """);
        NoErrors(pivot);
        Assert.Equal(["east|1,700 円", "west|300 円"], Rows(pivot, "byRegion"));
    }

    [Fact]
    public void A_row_is_made_for_every_row_that_goes_with_it_and_without_on_for_every_row()
    {
        // Each customer beside each of its orders: Aoki twice, Chiba (no orders) only with `left`.
        var (wb, _) = Calc("table perCustomer from customers\n  left join orders on customer\n  show name, id\n");
        NoErrors(wb);
        Assert.Equal(["Aoki|1", "Aoki|3", "Baba|2", "Chiba|"], Rows(wb, "perCustomer"));

        var (cross, _) = Calc("table all from customers\n  join items\n  show customer, code\n");
        NoErrors(cross);
        Assert.Equal(["c1|pen", "c1|ink", "c2|pen", "c2|ink", "c3|pen", "c3|ink"], Rows(cross, "all"));
    }

    [Fact]
    public void A_table_joined_twice_is_named_each_time()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "trips.csv"), "trip,start,end\nt1,a,b\nt2,b,c\n");
        var wb = new Workbook("""
            table places
              key code
              col city
              - a, Tokyo
              - b, Osaka
              - c, Fukuoka
            table trips from trips.csv
            table legs from trips
              join places as origin on start = code
              join places as goal on end = code
              col same = origin.city = goal.city
            """, dir);
        NoErrors(wb);
        var legs = wb.FindTable("legs")!;
        // The first keeps the names; the second, whose names are taken, has the name it was joined under before them.
        Assert.Equal("trip start end code city goal.code goal.city same", string.Join(" ", legs.Columns.Select(c => c.Name)));
        Assert.Equal("false", wb.Format(wb.GetCell(legs, 0, legs.Find("same")!)));
        Assert.Equal(["Tokyo|Osaka", "Osaka|Fukuoka"], Enumerable.Range(0, 2).Select(r => wb.Format(wb.GetCell(legs, r, legs.Find("city")!)) + "|" + wb.Format(wb.GetCell(legs, r, legs.Find("goal.city")!))));
    }

    [Fact]
    public void A_cell_is_where_its_table_keeps_it_and_typed_it_is_written_there()
    {
        const string more = "table lines from orders\n  left join customers on customer\n  sort id desc\n";
        var (wb, dir) = Calc(more);
        NoErrors(wb);
        var lines = wb.FindTable("lines")!;
        // Row 2 is order 3 (c1): its name is on line 2 of customers.csv, its qty on line 4 of orders.csv.
        Assert.Equal((Path.Combine(dir, "customers.csv"), 1, 1), wb.Locate(lines, 2, lines.Find("name")!));
        Assert.Equal((Path.Combine(dir, "orders.csv"), 3, 3), wb.Locate(lines, 2, lines.Find("qty")!));
        Assert.Equal(4, wb.RowPlace(lines, 2)!.Value.Line + 1);

        var change = GridEditor.Paste(wb, Head + more, "lines", 2, "name", "Aoki Ltd");
        Assert.True(change.Ok, change.Message);
        var edit = Assert.Single(change.Edits);
        Assert.Equal((Path.Combine(dir, "customers.csv"), 1), (edit.File, edit.Line));
        // A cell no row stands behind (order 4 names no customer) cannot be typed.
        var none = GridEditor.Paste(wb, Head + more, "lines", 1, "name", "x");
        Assert.False(none.Ok);
        Assert.Contains("no row of 'customers'", none.Message);
    }

    [Theory]
    [InlineData("table lines from orders\n  join nobody on customer\n", "DC201", "unknown table 'nobody' to join")]
    [InlineData("table lines from orders\n  join customers on who\n", "DC205", "'orders' has no column 'who' to join on")]
    [InlineData("table lines from orders\n  join customers on item\n", "DC205", "'customers' has no column 'item' to join on")]
    [InlineData("table lines from orders\n  join customers on customer\n  join customers on customer\n", "DC240", "'customers' is joined twice")]
    [InlineData("table lines from orders\n  join customers customer\n", "DC110", "write: join TABLE on COLUMN")]
    [InlineData("table lines from orders\n  left customers on customer\n", "DC110", "after `left` comes `join`")]
    [InlineData("pivot p from orders\n  join customers on customer\n  rows item\n", "DC110", "make a table with the join")]
    [InlineData("table more from orders.csv\n  join customers on customer\n", "DC240", "a `join` is written in a table made from another")]
    public void What_cannot_be_joined_is_said(string more, string code, string says)
    {
        var (wb, _) = Calc(more);
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Message.Contains(says));
    }
}
