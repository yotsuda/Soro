namespace Soro.Tests;

/// <summary>
/// A book that uses another (`use "共通/uipath.soro"`): its tables, values, checks… as if written where the line stands; the
/// files of a book used from where it is; what it says of the whole book taken where this one says none (DESIGN.md §11.232).
/// </summary>
public class UseTests
{
    static string Errors(Workbook wb) => string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => $"{d.Code} line {d.Line}: {d.Message}"));

    static string Value(Workbook wb, string name) => wb.Shown(wb.Values.First(v => v.Name == name).Value, name);

    // A shared book in a folder of its own, with a price list beside it, and a case in another folder with its orders.
    static (string Common, string Case) Folders()
    {
        var dir = TestDirs.New();
        var common = Directory.CreateDirectory(Path.Combine(dir, "common")).FullName;
        var @case = Directory.CreateDirectory(Path.Combine(dir, "cases", "c1")).FullName;
        File.WriteAllText(Path.Combine(common, "prices.csv"), "item,price\napple,100\npear,150\n");
        File.WriteAllText(Path.Combine(common, "shop.soro"), """
            book "Shop"
            folder orders "sample"

            table prices from "prices.csv"
              key item

            table orders from orders "orders.csv"
              col amount = qty * prices[item].price

            value limit = 1000
            value total = sum(orders.amount)
            check total <= limit

            page about
              The common book.
            """);
        Directory.CreateDirectory(Path.Combine(common, "sample"));
        File.WriteAllText(Path.Combine(common, "sample", "orders.csv"), "item,qty\napple,1\n");
        File.WriteAllText(Path.Combine(@case, "orders.csv"), "item,qty\napple,2\npear,3\n");
        return (common, @case);
    }

    [Fact]
    public void How_a_cell_of_a_book_used_got_its_value_is_said_with_where_that_book_writes_it()
    {
        var (common, _) = Folders();
        var beside = new Workbook("use \"shop.soro\"\n\nvalue twice = total * 2\n", common);
        Assert.Equal("", Errors(beside));
        // (This book has no line of it: `(line 0)`, it said. DESIGN.md §11.460.)
        Assert.Contains("(shop.soro:8)", beside.Explain("first(orders).amount"));
        Assert.Contains("(shop.soro:11)", beside.Explain("total"));
        Assert.Contains("(line 3)", beside.Explain("twice"));
        Assert.DoesNotContain("line 0", beside.Explain("first(orders).amount") + beside.Explain("total"));
        // What the book used gives this one is said in a line: the text of this book writes none of it.
        Assert.Contains("use \"shop.soro\": tables prices, orders; values limit, total; 1 check\n", TextReport.Render(beside).Replace("\r\n", "\n"));
        Assert.DoesNotContain("use \"", TextReport.Render(Workbook.Load(Path.Combine(common, "shop.soro"))));
    }

    [Fact]
    public void A_book_used_is_read_as_if_written_where_its_line_stands_its_files_from_where_it_is()
    {
        var (common, _) = Folders();
        // (On its own, the shared book reads its sample.)
        var alone = Workbook.Load(Path.Combine(common, "shop.soro"));
        Assert.Equal("", Errors(alone));
        Assert.Equal("100", Value(alone, "total"));
        // (Used from beside it, the same.)
        var beside = new Workbook("use \"shop.soro\"\n\nvalue twice = total * 2\n", common);
        Assert.Equal("", Errors(beside));
        Assert.Equal("200", Value(beside, "twice"));
        Assert.Equal(["prices", "orders"], beside.Tables.Select(t => t.Name));
        // (Its files as it writes them, and whose.)
        Assert.Equal("prices.csv (of shop.soro)", beside.FindTable("prices")!.Origin);
        Assert.Equal("sample/orders.csv (of shop.soro)", beside.FindTable("orders")!.Origin);
        // (Its page, its title are its own.)
        Assert.Empty(beside.Decl.Pages);
        Assert.Null(beside.Decl.Title);
    }

    [Fact]
    public void A_folder_this_book_names_is_the_one_a_book_used_reads_its_files_from()
    {
        var (_, @case) = Folders();
        var wb = new Workbook("use \"../../common/shop.soro\"\nfolder orders \".\"\n", @case);
        Assert.Equal("", Errors(wb));
        // (The case's orders, priced from the list beside the shared book.)
        Assert.Equal("650", Value(wb, "total"));
        Assert.Equal(2, wb.FindTable("orders")!.RowCount);
        // (This book's folder: its own file, as any of its tables says one.)
        Assert.Equal("orders.csv", wb.FindTable("orders")!.Origin);
        // (Not there: as the book used writes it, and where it looked.)
        var lost = new Workbook("use \"../../common/shop.soro\"\nfolder orders \"none\"\n", @case);
        Assert.Contains("no file matches 'none/orders.csv' (looked in", string.Join("\n", lost.Diagnostics.Select(d => d.Message)));
    }

    [Fact]
    public void A_finding_of_a_book_used_is_said_at_the_use_line_with_its_file_and_line()
    {
        var (_, @case) = Folders();
        File.WriteAllText(Path.Combine(@case, "orders.csv"), "item,qty\napple,20\n");
        var wb = new Workbook("// a case\nuse \"../../common/shop.soro\"\nfolder orders \".\"\n", @case);
        var broken = wb.Diagnostics.Single(d => d.Code == "SR401");
        Assert.Equal(2, broken.Line);
        Assert.StartsWith("shop.soro:12: ", broken.Message);
    }

    [Fact]
    public void A_name_written_in_both_is_said_with_where_the_other_is()
    {
        var (common, _) = Folders();
        var wb = new Workbook("use \"shop.soro\"\nvalue limit = 5\n", common);
        var twice = wb.Diagnostics.Single(d => d.Code == "SR202");
        Assert.Equal(2, twice.Line);
        Assert.Contains("also at shop.soro:10", twice.Message);
    }

    [Fact]
    public void What_a_book_used_says_of_the_whole_book_is_taken_where_this_one_says_none()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.soro"), "book\n  zone +09:00\n  times \"MM-dd HH:mm\"\nvalue a = 1\n");
        File.WriteAllText(Path.Combine(dir, "b.soro"), "book\n  zone +00:00\nvalue b = 2\n");
        Assert.Equal("+09:00", new Workbook("use \"a.soro\"\n", dir).Decl.Zone);
        Assert.Equal("MM-dd HH:mm", new Workbook("use \"a.soro\"\n", dir).Decl.Times);
        // (This book's own, whatever the book used says.)
        Assert.Equal("-05:00", new Workbook("use \"a.soro\"\nbook\n  zone -05:00\n", dir).Decl.Zone);
        // (Two that say two, and this one none: which is meant is not guessed.)
        var two = new Workbook("use \"a.soro\"\nuse \"b.soro\"\n", dir);
        Assert.Contains("a.soro says `zone +09:00` and b.soro `zone +00:00`", Errors(two));
        Assert.Equal("", Errors(new Workbook("use \"a.soro\"\nuse \"b.soro\"\nbook\n  zone +09:00\n", dir)));
    }

    [Fact]
    public void A_book_not_there_or_that_uses_itself_is_said_at_its_line()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.soro"), "use \"b.soro\"\nvalue a = 1\n");
        File.WriteAllText(Path.Combine(dir, "b.soro"), "use \"a.soro\"\nvalue b = 2\n");
        var missing = new Workbook("value x = 1\nuse \"none.soro\"\n", dir);
        Assert.Contains("SR110 line 2: the book \"none.soro\" cannot be read", Errors(missing));
        var ring = new Workbook("use \"a.soro\"\nvalue c = a + b\n", dir);
        Assert.Contains("a.soro uses b.soro uses a.soro", Errors(ring));
        Assert.Equal("3", Value(ring, "c"));
        Assert.Contains("write the book to use in quotes", Errors(new Workbook("use a.soro\n", dir)));
    }

    [Fact]
    public void A_book_used_by_two_it_uses_is_read_once()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "base.soro"), "value unit = 10\n");
        File.WriteAllText(Path.Combine(dir, "a.soro"), "use \"base.soro\"\nvalue a = unit * 2\n");
        File.WriteAllText(Path.Combine(dir, "b.soro"), "use \"base.soro\"\nvalue b = unit * 3\n");
        var wb = new Workbook("use \"a.soro\"\nuse \"b.soro\"\nvalue c = a + b\n", dir);
        Assert.Equal("", Errors(wb));
        Assert.Equal("50", Value(wb, "c"));
    }

    [Fact]
    public void A_book_used_that_changes_is_read_again_and_what_did_not_change_is_taken()
    {
        var dir = TestDirs.New();
        var used = Path.Combine(dir, "u.soro");
        File.WriteAllText(used, "value a = 1\nvalue b = 2\n");
        string text = "use \"u.soro\"\nvalue c = a + b\n";
        var first = new Workbook(text, dir);
        var inputs = BookInputs.Of(first);
        Assert.True(inputs.Unchanged());
        File.WriteAllText(used, "value a = 1\nvalue b = 5\n");
        Assert.False(inputs.Unchanged());
        var next = new Workbook(text, dir, first.Sources, previous: first);
        Assert.Equal("6", Value(next, "c"));
        // (The statement that stayed is the one it was.)
        Assert.Same(first.Decl.Values.First(v => v.Name == "a"), next.Decl.Values.First(v => v.Name == "a"));
        Equivalence.Same(new Workbook(text, dir), next, "a book used, changed");
    }

    [Fact]
    public void A_book_used_open_in_an_editor_is_read_as_it_stands_there()
    {
        var dir = TestDirs.New();
        var used = Path.Combine(dir, "u.soro");
        File.WriteAllText(used, "value a = 1\n");
        var sources = new BookSources { OpenBooks = p => string.Equals(p, used, StringComparison.OrdinalIgnoreCase) ? "value a = 7\n" : null };
        Assert.Equal("14", Value(new Workbook("use \"u.soro\"\nvalue c = a * 2\n", dir, sources), "c"));
    }

    [Fact]
    public void The_preview_does_not_change_a_table_of_a_book_used_but_types_into_its_file()
    {
        var (_, @case) = Folders();
        string text = "use \"../../common/shop.soro\"\nfolder orders \".\"\n";
        var wb = new Workbook(text, @case);
        var bookPath = Path.Combine(@case, "case.soro");
        var orders = wb.FindTable("orders")!;
        var added = GridEditor.AddColumn(wb, bookPath, text, orders, "x");
        Assert.False(added.Ok);
        Assert.Contains("written in shop.soro (line 7)", added.Message);
        Assert.False(GridEditor.Rename(wb, bookPath, text, orders, "qty", "n").Ok);
        Assert.False(PivotEditor.Set(wb, text, "orders", ["item"], null, null, null).Ok);
        // (A cell of its file: the data, typed as any table's.)
        var typed = GridEditor.Set(wb, bookPath, text, orders, 0, "qty", "4");
        Assert.True(typed.Ok, typed.Message);
        Assert.Equal(Path.Combine(@case, "orders.csv"), typed.Edits.Single().File, ignoreCase: true);
        // (A row of a file bookmarked: at this book's margin.)
        var marked = GridEditor.Mark(wb, bookPath, text, orders, orders, 1);
        Assert.True(marked.Ok, marked.Message);
        Assert.Contains("mark at \"orders.csv:3\"", marked.Edits.Single().Text);
    }

    [Fact]
    public void A_solve_does_not_vary_a_value_of_a_book_used()
    {
        var (common, _) = Folders();
        var solved = Solver.Solve("use \"shop.soro\"\nsolve big\n  vary limit\n  maximize limit\n  subject to limit <= 2000\n", common);
        Assert.Equal("wrong", solved.Status);
        Assert.Contains("'limit' is written in shop.soro", solved.Message);
    }

    [Fact]
    public void A_scenario_gives_a_value_of_a_book_used()
    {
        var (common, _) = Folders();
        var wb = new Workbook("use \"shop.soro\"\nscenario big\n  given limit = 50\n", common);
        Assert.Equal("", Errors(wb));
        var scenario = Variants.Scenarios(wb).Single();
        Assert.Null(scenario.Wrong);
        Assert.Equal("50", Value(scenario.Book!, "limit"));
        Assert.Contains(Variants.Findings(wb), d => d.Code == "SR252");
    }
}
