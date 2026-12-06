namespace Soro.Tests;

public class GridEditorTests
{
    const string Book = """
        table items from items.csv
          key id
          col qty : int
          col price : 円
          col amount = qty * price
        """;

    const string ItemsCsv = "id,qty,price,when\r\na,1,100,2027-01-05\r\nb,2,200,2027-01-06\r\n";

    static (Workbook Book, string Csv) Open()
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "items.csv");
        File.WriteAllText(csv, ItemsCsv);
        return (new Workbook(Book, dir), csv);
    }

    static string After(Workbook wb, GridChange change, string csv) => GridEditor.Apply(wb, change.Edits)[csv];

    [Fact]
    public void A_block_copied_from_a_spreadsheet_is_cells_by_tabs_and_lines()
    {
        var block = GridEditor.ParseClipboard("a\t1,200\t\"two\nlines\"\r\nb\t\t\"say \"\"hi\"\"\"\r\n");
        Assert.Equal(2, block.Count);
        Assert.Equal(["a", "1,200", "two\nlines"], block[0]);
        Assert.Equal(["b", "", "say \"hi\""], block[1]);
    }

    [Theory]
    [InlineData("1,200", "1200")]
    [InlineData("¥1,200", "1200")]
    [InlineData("１，２００円", "1200")]
    [InlineData("(1,200)", "-1200")]
    [InlineData("▲1,200.50", "-1200.5")]
    [InlineData("n/a", "n/a")]
    public void A_number_is_written_without_what_a_spreadsheet_adds_to_show_it(string pasted, string written) =>
        Assert.Equal(written, GridEditor.Normalize(pasted, new ColType(TypeKind.Unit, Unit.Of("円"))));

    [Theory]
    [InlineData("2027/1/5", "2027-01-05")]
    [InlineData("2027年1月5日", "2027-01-05")]
    [InlineData("someday", "someday")]
    public void A_date_is_written_the_one_way(string pasted, string written) =>
        Assert.Equal(written, GridEditor.Normalize(pasted, new ColType(TypeKind.Date)));

    [Fact]
    public void A_paste_changes_only_the_fields_it_covers()
    {
        var (wb, csv) = Open();
        var change = GridEditor.Paste(wb, Book, "items", 0, "qty", "5\t¥1,500\r\n6\t¥2,500\r\n");
        Assert.True(change.Ok, change.Message);
        Assert.Equal("id,qty,price,when\r\na,5,1500,2027-01-05\r\nb,6,2500,2027-01-06\r\n", After(wb, change, csv));
        Assert.Contains("4 cells written", change.Message);
    }

    [Fact]
    public void A_paste_past_the_last_row_adds_rows()
    {
        var (wb, csv) = Open();
        var change = GridEditor.Paste(wb, Book, "items", 1, "id", "b\t3\r\nc\t4\r\nd\t5\r\n");
        Assert.True(change.Ok, change.Message);
        Assert.Equal("id,qty,price,when\r\na,1,100,2027-01-05\r\nb,3,200,2027-01-06\r\nc,4,,\r\nd,5,,\r\n", After(wb, change, csv));
        Assert.Contains("2 rows added", change.Message);
    }

    [Fact]
    public void A_calculated_column_in_the_block_is_compared_instead_of_written()
    {
        var (wb, csv) = Open();
        // As copied from a sheet: price, date and the sheet's own amount (the grid shows amount last). The second amount is wrong.
        var change = GridEditor.Paste(wb, Book, "items", 0, "price", "150\t2027/2/1\t150\r\n250\t2027/2/2\t900\r\n");
        Assert.True(change.Ok, change.Message);
        Assert.Equal("id,qty,price,when\r\na,1,150,2027-02-01\r\nb,2,250,2027-02-02\r\n", After(wb, change, csv));
        Assert.Contains("'amount' is calculated, so it was not written: 1 of 2 pasted values agree", change.Message);
        Assert.Contains("b: pasted 900, calculated 500 円", change.Message);
    }

    [Fact]
    public void One_copied_cell_fills_the_selection_and_a_cut_empties_the_data()
    {
        var (wb, csv) = Open();
        var fill = GridEditor.Paste(wb, Book, "items", 0, "qty", "9", selectedRows: 2, selectedColumns: 1);
        Assert.Equal("id,qty,price,when\r\na,9,100,2027-01-05\r\nb,9,200,2027-01-06\r\n", After(wb, fill, csv));

        var cut = GridEditor.Clear(wb, "items", 0, 1, ["price", "amount"]);
        Assert.True(cut.Ok, cut.Message);
        Assert.Equal("id,qty,price,when\r\na,1,,2027-01-05\r\nb,2,,2027-01-06\r\n", After(wb, cut, csv));
    }

    [Fact]
    public void A_block_wider_than_the_columns_left_changes_nothing()
    {
        var (wb, _) = Open();
        var change = GridEditor.Paste(wb, Book, "items", 0, "when", "2027-02-01\textra\tmore");
        Assert.False(change.Ok);
        Assert.Empty(change.Edits);
    }

    // ---- one cell typed in the preview ----

    const string Typed = """
        table items from items.csv
          key id
          col qty : int
          col price : 円
          col amount = qty * price

        table rates
          key grade
          col rate : 円
          - a, 50000
          - b, 70000

        pivot byId from items
          rows id
          col all = sum(amount)
        """;

    static string AfterSet(Workbook wb, GridChange change, string csv) => After(wb, change, csv).Replace("\r\n", "\n");

    static (Workbook Book, string Csv, string Path) OpenTyped(string book = Typed)
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "items.csv");
        File.WriteAllText(csv, ItemsCsv);
        return (new Workbook(book, dir), csv, Path.Combine(dir, "book.soro"));
    }

    [Fact]
    public void A_cell_typed_in_the_preview_is_written_into_its_file_as_the_column_reads_it()
    {
        var (wb, csv, path) = OpenTyped();
        var items = wb.FindTable("items")!;
        // What is typed as the book shows it (200 円, 1,200) is written as the file keeps it.
        Assert.Equal("id,qty,price,when\na,1,100,2027-01-05\nb,2,1200,2027-01-06\n", AfterSet(wb, GridEditor.Set(wb, path, Typed, items, 1, "price", "1,200 円"), csv));
        // A cell with a comma is quoted; one emptied is empty.
        Assert.Equal("id,qty,price,when\n\"x, y\",1,100,2027-01-05\nb,2,200,2027-01-06\n", AfterSet(wb, GridEditor.Set(wb, path, Typed, items, 0, "id", "x, y"), csv));
        Assert.Equal("id,qty,price,when\na,,100,2027-01-05\nb,2,200,2027-01-06\n", AfterSet(wb, GridEditor.Set(wb, path, Typed, items, 0, "qty", ""), csv));
        // Filtered and sorted, the cell is found by its row: the last row first here.
        var sorted = wb.Viewed(items, [], 1, true);
        Assert.Equal("id,qty,price,when\na,1,100,2027-01-05\nb,9,200,2027-01-06\n", AfterSet(wb, GridEditor.Set(wb, path, Typed, sorted, 0, "qty", "9"), csv));
        var only = wb.Viewed(items, [new ColumnFilter(0, "b", null)]);
        Assert.Equal("id,qty,price,when\na,1,100,2027-01-05\nb,2,55,2027-01-06\n", AfterSet(wb, GridEditor.Set(wb, path, Typed, only, 0, "price", "55"), csv));
        Assert.True(BookModel.Build(wb).Tables.Single(t => t.Name == "items").Typed);
    }

    [Fact]
    public void A_cell_of_a_row_written_in_the_book_is_written_on_its_line_of_the_book()
    {
        var (wb, _, path) = OpenTyped();
        var change = GridEditor.Set(wb, path, Typed, wb.FindTable("rates")!, 1, "rate", "80,000 円");
        var edit = Assert.Single(change.Edits);
        Assert.Equal(path, edit.File);
        var lines = Typed.Replace("\r\n", "\n").Split('\n');
        Assert.Equal("  - b, 70000", lines[edit.Line]);
        Assert.Equal("  - b, 80000", lines[edit.Line][..edit.Start] + edit.Text + lines[edit.Line][edit.End..]);
        var first = Assert.Single(GridEditor.Set(wb, path, Typed, wb.FindTable("rates")!, 0, "grade", "s").Edits);
        Assert.Equal("  - s, 50000", lines[first.Line][..first.Start] + first.Text + lines[first.Line][first.End..]);
    }

    [Fact]
    public void What_is_calculated_or_read_only_is_not_typed()
    {
        var (wb, _, path) = OpenTyped();
        Assert.Contains("'amount' is calculated", GridEditor.Set(wb, path, Typed, wb.FindTable("items")!, 0, "amount", "1").Message);
        Assert.Contains("is a pivot", GridEditor.Set(wb, path, Typed, wb.FindTable("byId")!, 0, "id", "x").Message);
        Assert.False(BookModel.Build(wb).Tables.Single(t => t.Name == "byId").Typed);

        // `readonly` under a table: that one, by typing, pasting and emptying. At the margin: every table of the book.
        string one = Typed.Replace("  col amount = qty * price", "  col amount = qty * price\n  readonly");
        var (held, _, heldPath) = OpenTyped(one);
        Assert.Empty(held.Diagnostics);
        var refused = GridEditor.Set(held, heldPath, one, held.FindTable("items")!, 0, "qty", "5");
        Assert.False(refused.Ok);
        Assert.Contains("'items' is read only: the book says `readonly` under it", refused.Message);
        Assert.Contains("read only", GridEditor.Clear(held, "items", 0, 0, ["qty"]).Message);
        Assert.Contains("read only", GridEditor.Paste(held, one, "items", 0, "qty", "7").Message);
        Assert.True(GridEditor.Set(held, heldPath, one, held.FindTable("rates")!, 0, "rate", "1").Ok);
        Assert.Equal([false, true], BookModel.Build(held).Tables.Where(t => t.Name is "items" or "rates").Select(t => t.Typed));

        string all = "readonly\n" + Typed;
        var (book, _, bookPath) = OpenTyped(all);
        Assert.Empty(book.Diagnostics);
        Assert.Contains("The book is read only", GridEditor.Set(book, bookPath, all, book.FindTable("rates")!, 0, "rate", "1").Message);
        Assert.Contains("The book is read only", GridEditor.Set(book, bookPath, all, book.FindTable("items")!, 0, "qty", "1").Message);
        // (Said of a pivot, and with something after it, the word is refused by the line.)
        Assert.Contains(new Workbook(Typed + "\n  readonly\n", TestDirs.New()).Diagnostics, d => d.Message.Contains("a pivot is calculated"));
        Assert.Contains(new Workbook("readonly yes\n" + Typed, TestDirs.New()).Diagnostics, d => d.Message.Contains("`readonly` stands alone"));
    }
}
