namespace Soro.Tests;

public class GridEditorTests
{
    const string Book = """
        table items from "items.csv"
          key id
          col qty : int
          col price : 円
          col amount = qty * price
        unit 円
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
        table items from "items.csv"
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
        unit 円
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
    public void A_cell_typed_in_the_preview_is_written_into_its_file_as_it_is_typed()
    {
        var (wb, csv, path) = OpenTyped();
        var items = wb.FindTable("items")!;
        // What is typed is written as it is, as the grid of the file writes it (DESIGN.md §11.62): not as the column reads it.
        Assert.Equal("id,qty,price,when\na,1,100,2027-01-05\nb,2,\"1,200 円\",2027-01-06\n", AfterSet(wb, GridEditor.Set(wb, path, Typed, items, 1, "price", "1,200 円"), csv));
        Assert.Equal("id,qty,price,when\na,1,100,2027/01/09\nb,2,200,2027-01-06\n", AfterSet(wb, GridEditor.Set(wb, path, Typed, items, 0, "when", "2027/01/09"), csv));
        // A paste is still written as the column reads it: what is copied from a spreadsheet is as it shows its values.
        Assert.Equal("id,qty,price,when\na,1,100,2027-01-05\nb,2,1200,2027-01-06\n", After(wb, GridEditor.Paste(wb, Typed, "items", 1, "price", "1,200 円"), csv).Replace("\r\n", "\n"));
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
        Assert.Equal("  - b, \"80,000 円\"", lines[edit.Line][..edit.Start] + edit.Text + lines[edit.Line][edit.End..]);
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

        string all = "book\n  readonly\n" + Typed;
        var (book, _, bookPath) = OpenTyped(all);
        Assert.Empty(book.Diagnostics);
        Assert.Contains("The book is read only", GridEditor.Set(book, bookPath, all, book.FindTable("rates")!, 0, "rate", "1").Message);
        Assert.Contains("The book is read only", GridEditor.Set(book, bookPath, all, book.FindTable("items")!, 0, "qty", "1").Message);
        // (Said of a pivot, and with something after it, the word is refused by the line.)
        Assert.Contains(new Workbook(Typed.Replace("  col all = sum(amount)", "  col all = sum(amount)\n  readonly"), TestDirs.New()).Diagnostics, d => d.Message.Contains("a pivot is calculated"));
        Assert.Contains(new Workbook("book\n  readonly yes\n" + Typed, TestDirs.New()).Diagnostics, d => d.Message.Contains("`readonly` stands alone"));
    }

    // ---- a table begun in the preview: its name, its columns, its rows ----

    static string Applied(string text, LineEdit e)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        lines[e.Line] = lines[e.Line][..e.Start] + e.Text + lines[e.Line][e.End..];
        return string.Join("\n", lines);
    }

    [Fact]
    public void A_table_is_begun_by_its_name_its_columns_and_its_rows_as_in_a_spreadsheet()
    {
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "book.soro"), csv = Path.Combine(dir, "prices.csv");
        string book = "book \"b\"\n";
        // Its name: a line of the book, and an empty file beside it.
        var (made, create) = GridEditor.NewTable(new Workbook(book, dir), path, book, "prices");
        Assert.Equal(csv, create);
        book = Applied(book, Assert.Single(made.Edits));
        Assert.Equal("book \"b\"\n\ntable prices from \"prices.csv\"\n", book);
        File.WriteAllText(csv, "");
        var wb = new Workbook(book, dir);
        // (An empty file is a table not begun: said, and no error.)
        Assert.Equal(("SR226", Severity.Warning), (wb.Diagnostics.Single().Code, wb.Diagnostics.Single().Severity));
        Assert.True(BookModel.Build(wb).Tables.Single().Typed);

        // Its columns: names typed, written into the first line of the file.
        File.WriteAllText(csv, GridEditor.Apply(wb, GridEditor.AddColumn(wb, path, book, wb.FindTable("prices")!, "item").Edits)[csv]);
        wb = new Workbook(book, dir);
        File.WriteAllText(csv, GridEditor.Apply(wb, GridEditor.AddColumn(wb, path, book, wb.FindTable("prices")!, "unit price").Edits)[csv]);
        Assert.Equal("item,unit price", File.ReadAllText(csv).TrimEnd());
        wb = new Workbook(book, dir);
        Assert.Equal(["item", "unit price"], wb.FindTable("prices")!.Columns.Select(c => c.Name));

        // Its rows: a cell typed under the last row.
        File.WriteAllText(csv, GridEditor.Apply(wb, GridEditor.Set(wb, path, book, wb.FindTable("prices")!, 0, "item", "tea").Edits)[csv]);
        wb = new Workbook(book, dir);
        File.WriteAllText(csv, GridEditor.Apply(wb, GridEditor.Set(wb, path, book, wb.FindTable("prices")!, 0, "unit price", "1200").Edits)[csv]);
        wb = new Workbook(book, dir);
        File.WriteAllText(csv, GridEditor.Apply(wb, GridEditor.Set(wb, path, book, wb.FindTable("prices")!, 1, "item", "milk").Edits)[csv]);
        Assert.Equal("item,unit price\ntea,1200\nmilk,", File.ReadAllText(csv).Replace("\r\n", "\n").TrimEnd('\n'));

        // A calculated column: NAME = FORMULA, a line of the book.
        wb = new Workbook(book, dir);
        book = Applied(book, Assert.Single(GridEditor.AddColumn(wb, path, book, wb.FindTable("prices")!, "double = item").Edits));
        Assert.Equal("book \"b\"\n\ntable prices from \"prices.csv\"\n  col double = item\n", book);

        // What cannot be: a name that is taken, a name that is none, a file there already (it is read, not made).
        wb = new Workbook(book, dir);
        Assert.Contains("has a column 'item' already", GridEditor.AddColumn(wb, path, book, wb.FindTable("prices")!, "item").Message);
        Assert.Contains("has a 'prices' already", GridEditor.NewTable(wb, path, book, "prices").Change.Message);
        Assert.Contains("cannot be the name of a table", GridEditor.NewTable(wb, path, book, "my table").Change.Message);
        File.WriteAllText(Path.Combine(dir, "other.csv"), "a\n1\n");
        Assert.Null(GridEditor.NewTable(wb, path, book, "other").Create);
    }

    [Fact]
    public void A_table_written_in_the_book_takes_a_column_and_a_row_as_lines_of_the_book()
    {
        var (wb, _, path) = OpenTyped();
        string book = Applied(Typed, Assert.Single(GridEditor.AddColumn(wb, path, Typed, wb.FindTable("rates")!, "since").Edits));
        Assert.Contains("  col rate : 円\n  col since\n  - a, 50000\n", book.Replace("\r\n", "\n"));
        string more = Applied(Typed, Assert.Single(GridEditor.Set(wb, path, Typed, wb.FindTable("rates")!, 2, "rate", "90,000 円").Edits));
        Assert.Contains("  - b, 70000\n  - , \"90,000 円\"\n", more.Replace("\r\n", "\n"));
        // A data column is added where the data is; a table made from another takes a calculated one.
        string made = Typed + "\n\ntable big from items\n  where qty > 1\n";
        var (other, _, otherPath) = OpenTyped(made);
        Assert.Contains("is made from 'items'", GridEditor.AddColumn(other, otherPath, made, other.FindTable("big")!, "x").Message);
        Assert.True(GridEditor.AddColumn(other, otherPath, made, other.FindTable("big")!, "twice = qty * 2").Ok);
        // Its cells are not typed, pasted or emptied there: they are those of items (DESIGN.md §11.62). Looked at sorted
        // too; and items, sorted by the reader, is typed.
        var big = other.FindTable("big")!;
        Assert.False(GridEditor.Typed(other, big));
        Assert.Contains("'big' is made from 'items'", GridEditor.Set(other, otherPath, made, big, 0, "qty", "5").Message);
        Assert.Contains("'big' is made from 'items'", GridEditor.Set(other, otherPath, made, other.Viewed(big, [], 1, true), 0, "qty", "5").Message);
        Assert.Contains("'big' is made from 'items'", GridEditor.Paste(other, made, "big", 0, "qty", "5").Message);
        Assert.Contains("'big' is made from 'items'", GridEditor.Clear(other, "big", 0, 0, ["qty"]).Message);
        Assert.True(GridEditor.Set(other, otherPath, made, other.Viewed(other.FindTable("items")!, [], 1, true), 0, "qty", "5").Ok);
        // A table that reads its file and chooses rows of its own (a `where` of its own) reads the file itself: typed.
        string own = Typed.Replace("table items from \"items.csv\"\n  key id\n", "table items from \"items.csv\"\n  key id\n  where qty >= 1\n");
        var (third, _, thirdPath) = OpenTyped(own);
        Assert.DoesNotContain(third.Diagnostics, d => d.Severity == Severity.Error);
        Assert.True(GridEditor.Typed(third, third.FindTable("items")!));
        Assert.True(GridEditor.Set(third, thirdPath, own, third.FindTable("items")!, 0, "qty", "5").Ok);
        Assert.Contains("is a pivot", GridEditor.AddColumn(other, otherPath, made, other.FindTable("byId")!, "x").Message);
    }

    // ---- a column's name, its type, whether it is shown; rows deleted ----

    static string AppliedAll(string text, IEnumerable<LineEdit> edits)
    {
        // (From the end of each line on, so that the places of the others stay.)
        foreach (var e in edits.OrderByDescending(e => e.Line).ThenByDescending(e => e.Start)) text = Applied(text, e);
        return text;
    }

    const string Shaped = """
        table items from "items.csv"
          key id
          col qty : int
          col price : 円   // each
          col amount = qty * price
          total amount
          check qty > 0

        table big from items
          where qty > 1
          col twice = qty * 2

        pivot byId from items
          rows id
          col all = sum(qty)

        chart c from items
          kind bar
          x id
          y qty

        value most = max(items.qty)
        value one = items["a"].qty
        value other = qty

        test t
          given items show id, qty
            - a, 3
          expect most = 3

        about
          qty is not renamed in a text.
        unit 円
        """;

    [Fact]
    public void A_column_renamed_in_the_preview_is_renamed_in_its_file_and_wherever_the_book_names_it()
    {
        var (wb, csv, path) = OpenTyped(Shaped);
        var change = GridEditor.Rename(wb, path, Shaped, wb.FindTable("items")!, "qty", "count");
        Assert.True(change.Ok, change.Message);
        Assert.StartsWith("id,count,price,when", GridEditor.Apply(wb, [.. change.Edits.Where(e => e.File == csv)])[csv]);
        string book = AppliedAll(Shaped, change.Edits.Where(e => e.File == path)).Replace("\r\n", "\n");
        // Under its table, and under what is made from it; after a dot behind their names; in the rows a test gives.
        foreach (string line in (string[])["  col count : int", "  col amount = count * price", "  check count > 0", "  where count > 1", "  col twice = count * 2", "  col all = sum(count)",
            "  y count", "value most = max(items.count)", "value one = items[\"a\"].count", "  given items show id, count"])
            Assert.Contains(line + "\n", book);
        // Not what is no column of it: a name by itself elsewhere, a text.
        Assert.Contains("value other = qty\n", book);
        Assert.Contains("qty is not renamed in a text.", book);
        File.WriteAllText(csv, ItemsCsv.Replace("id,qty", "id,count"));
        Assert.DoesNotContain(new Workbook(book.Replace("value other = qty\n", ""), Path.GetDirectoryName(csv)!).Diagnostics, d => d.Severity == Severity.Error);

        Assert.Contains("has a column 'price' already", GridEditor.Rename(wb, path, Shaped, wb.FindTable("items")!, "qty", "price").Message);
        Assert.Contains("letters and digits", GridEditor.Rename(wb, path, Shaped, wb.FindTable("items")!, "qty", "how many").Message);
        Assert.Contains("rename it there", GridEditor.Rename(wb, path, Shaped, wb.FindTable("big")!, "qty", "n").Message);
        // A calculated column: in the book alone.
        var calculated = GridEditor.Rename(wb, path, Shaped, wb.FindTable("items")!, "amount", "sum");
        Assert.All(calculated.Edits, e => Assert.Equal(path, e.File));
        Assert.Contains("  col sum = qty * price\n  total sum\n", AppliedAll(Shaped, calculated.Edits).Replace("\r\n", "\n"));
    }

    // A name in the brackets of a count, after a point behind a row, in the quotes of a page, and of a pivot that adds up a
    // column into one of the same name: each the column it is, and no other of that name (DESIGN.md §11.402).
    [Fact]
    public void A_column_renamed_is_renamed_in_every_place_that_is_it_and_in_no_other()
    {
        const string book = """
            page 所見
              計は {{ sum(items.price where price > 0) }}、{{ items where price > 0 show id, price }}、最初は {{ first(items).price }}。price は語。

            table items from "items.csv"
              key id

            table 別
              key 名
              col price : int
              - x, 5

            pivot 組 from items
              rows id
              col price = sum(price)
              col 倍 = price * 2

            value 計 = sum(items.price where price > 0)
            value 別計 = sum(別.price where price > 0)
            """;
        var (wb, csv, path) = OpenTyped(book);
        var change = GridEditor.Rename(wb, path, book, wb.FindTable("items")!, "price", "単価");
        Assert.True(change.Ok, change.Message);
        Assert.Equal("""
            page 所見
              計は {{ sum(items.単価 where 単価 > 0) }}、{{ items where 単価 > 0 show id, 単価 }}、最初は {{ first(items).単価 }}。price は語。

            table items from "items.csv"
              key id

            table 別
              key 名
              col price : int
              - x, 5

            pivot 組 from items
              rows id
              col price = sum(単価)
              col 倍 = price * 2

            value 計 = sum(items.単価 where 単価 > 0)
            value 別計 = sum(別.price where price > 0)
            """.Replace("\r\n", "\n"), AppliedAll(book, change.Edits.Where(e => e.File == path)).Replace("\r\n", "\n"));
        // The pivot's own.
        Assert.Contains("  col 額 = sum(price)\n  col 倍 = 額 * 2\n", AppliedAll(book, GridEditor.Rename(wb, path, book, wb.FindTable("組")!, "price", "額").Edits).Replace("\r\n", "\n"));
        // Used in a page alone, a column is used.
        Assert.Contains("is used in the book (line 2", GridEditor.DeleteColumn(wb, path, book, wb.FindTable("items")!, "price").Message);
    }

    [Fact]
    public void A_name_two_tables_are_matched_by_is_not_renamed_in_one_of_them()
    {
        const string book = """
            table a
              key 月
              col 月 : int
              - 1
              col 計 = sum(b.額 same 月)

            table b
              key 番
              col 月 : int
              col 額 : int
              - 1, 1, 10
            """;
        var (wb, _, path) = OpenTyped(book);
        foreach (string table in (string[])["a", "b"])
        {
            var change = GridEditor.Rename(wb, path, book, wb.FindTable(table)!, "月", "時");
            Assert.False(change.Ok);
            Assert.Contains("matched by the name '月', which is a column of both (line 5)", change.Message);
        }
    }

    // Each column of each sample renamed: the book is read again with no finding it had not, or the rename was refused.
    [Theory]
    [MemberData(nameof(Equivalence.Samples), MemberType = typeof(Equivalence))]
    public void No_column_of_a_sample_renamed_breaks_its_book(string path)
    {
        static string Renamed(string text, IEnumerable<LineEdit> edits)
        {
            var lines = text.Split('\n');
            foreach (var e in edits.OrderByDescending(e => e.Line).ThenByDescending(e => e.Start)) lines[e.Line] = lines[e.Line][..e.Start] + e.Text + lines[e.Line][e.End..];
            return string.Join("\n", lines);
        }
        static Dictionary<string, int> Found(Workbook wb) => Variants.All(wb).Where(d => d.Severity != Severity.Info).GroupBy(d => d.Code).ToDictionary(g => g.Key, g => g.Count());
        var broken = new List<string>();
        string dir = Path.GetDirectoryName(path)!, text = File.ReadAllText(path).Replace("\r\n", "\n");
        var wb = new Workbook(text, dir);
        var had = Found(wb);
        foreach (var (t, c) in wb.Tables.SelectMany(t => t.Columns.Select(c => (t, c))).Where(x => Soro.Syntax.Lexer.IsName(x.c.Name)).ToList())
        {
            var change = GridEditor.Rename(wb, path, text, t, c.Name, "新名Q");
            if (!change.Ok) continue;
            string into = dir;
            if (change.Edits.Any(e => e.File != path))
            {
                into = TestDirs.New();
                foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    string to = Path.Combine(into, Path.GetRelativePath(dir, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    var own = change.Edits.Where(e => Path.GetFullPath(e.File) == Path.GetFullPath(file)).ToList();
                    if (own.Count == 0 || file == path) File.Copy(file, to); else File.WriteAllText(to, Renamed(File.ReadAllText(file).Replace("\r\n", "\n"), own));
                }
            }
            foreach (var (code, count) in Found(new Workbook(Renamed(text, change.Edits.Where(e => e.File == path)), into)))
                if (count > had.GetValueOrDefault(code)) broken.Add($"{t.Name}.{c.Name}: {code}");
        }
        Assert.True(broken.Count == 0, string.Join("\n", broken));
    }

    [Fact]
    public void A_column_is_given_its_type_and_hidden_from_the_preview()
    {
        var (wb, csv, path) = OpenTyped(Shaped);
        var items = wb.FindTable("items")!;
        string Lines(GridChange change) => AppliedAll(Shaped, change.Edits).Replace("\r\n", "\n");
        // Its line is written anew (the note stays); a column with no line gets one; an empty type takes the type away.
        Assert.Contains("  col qty : 個\n", Lines(GridEditor.SetType(wb, path, Shaped, items, "qty", "個")));
        Assert.Contains("  col price : USD   // each\n", Lines(GridEditor.SetType(wb, path, Shaped, items, "price", "USD")));
        Assert.Contains("  col qty\n", Lines(GridEditor.SetType(wb, path, Shaped, items, "qty", "")));
        Assert.Contains("  col amount = qty * price\n  col when : date\n", Lines(GridEditor.SetType(wb, path, Shaped, items, "when", "date")));
        Assert.Contains("is calculated", GridEditor.SetType(wb, path, Shaped, items, "amount", "円").Message);
        Assert.Contains("where its data is", GridEditor.SetType(wb, path, Shaped, wb.FindTable("big")!, "qty", "個").Message);
        // A new column with its type: NAME : TYPE.
        var added = GridEditor.AddColumn(wb, path, Shaped, items, "weight : kg");
        Assert.StartsWith("id,qty,price,when,weight", GridEditor.Apply(wb, [.. added.Edits.Where(e => e.File == csv)])[csv]);
        Assert.Contains("  col amount = qty * price\n  col weight : kg\n", Lines(added with { Edits = [.. added.Edits.Where(e => e.File == path)] }));

        // Hidden: a column with no line of its own, in a `hide` line; one with a line, `hidden` before its `col`
        // (DESIGN.md §11.335); out of a `show` line when the table has one.
        string hidden = Lines(GridEditor.Hide(wb, path, Shaped, items, "when"));
        Assert.Contains("  col amount = qty * price\n  hide when\n", hidden);
        var (again, _, againPath) = OpenTyped(hidden);
        string both = AppliedAll(hidden, GridEditor.Hide(again, againPath, hidden, again.FindTable("items")!, "price").Edits).Replace("\r\n", "\n");
        Assert.Contains("  hidden col price : 円   // each\n", both);
        Assert.Contains("  hide when\n", both);
        var (twice, _, _) = OpenTyped(both);
        Assert.DoesNotContain(twice.Diagnostics, d => d.Code is "SR110" or "SR205");
        Assert.Equal(["id", "qty", "amount"], twice.FindTable("items")!.Shown.Select(c => c.Name));
        string shows = Shaped.Replace("  total amount", "  show id, qty, amount\n  total amount");
        var (shown, _, shownPath) = OpenTyped(shows);
        Assert.Contains("  show id, amount\n", AppliedAll(shows, GridEditor.Hide(shown, shownPath, shows, shown.FindTable("items")!, "qty").Edits).Replace("\r\n", "\n"));
    }

    [Fact]
    public void Rows_deleted_in_the_preview_are_lines_taken_out_of_the_file_or_the_book()
    {
        var (wb, csv, path) = OpenTyped();
        var items = wb.FindTable("items")!;
        Assert.Equal([new LineCut(csv, 1, 2)], GridEditor.DeleteRows(wb, path, Typed, items, 0, 1).Cuts);
        // As the reader looks at it: the last row first.
        Assert.Equal([new LineCut(csv, 2, 2)], GridEditor.DeleteRows(wb, path, Typed, wb.Viewed(items, [], 1, true), 0, 0).Cuts);
        // A row written in the book: its line of the book.
        var cut = Assert.Single(GridEditor.DeleteRows(wb, path, Typed, wb.FindTable("rates")!, 1, 1).Cuts);
        Assert.Equal((path, "  - b, 70000"), (cut.File, Typed.Replace("\r\n", "\n").Split('\n')[cut.First]));
        Assert.Contains("is a pivot", GridEditor.DeleteRows(wb, path, Typed, wb.FindTable("byId")!, 0, 0).Message);
        string held = "book\n  readonly\n" + Typed;
        var (book, _, bookPath) = OpenTyped(held);
        Assert.Contains("read only", GridEditor.DeleteRows(book, bookPath, held, book.FindTable("items")!, 0, 0).Message);
    }

    // ---- a column deleted, moved, shown again ----

    static string Cut(string text, IEnumerable<LineCut> cuts)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        foreach (var c in cuts.OrderByDescending(c => c.First)) lines.RemoveRange(c.First, c.Last - c.First + 1);
        return string.Join("\n", lines);
    }

    [Fact]
    public void A_column_is_deleted_from_its_file_and_the_book_when_the_book_does_not_use_it()
    {
        var (wb, csv, path) = OpenTyped(Shaped);
        var items = wb.FindTable("items")!;
        // A column the book names somewhere is not deleted: said with the lines.
        var used = GridEditor.DeleteColumn(wb, path, Shaped, items, "qty");
        Assert.False(used.Ok);
        Assert.Contains("'qty' is used in the book (line 5, 7, 10, 11, 15, …)", used.Message);
        Assert.Contains("is the key", GridEditor.DeleteColumn(wb, path, Shaped, items, "id").Message);
        Assert.Contains("delete it there", GridEditor.DeleteColumn(wb, path, Shaped, wb.FindTable("big")!, "price").Message);
        // One it does not: out of every line of the file (the last field, with the comma before it).
        var gone = GridEditor.DeleteColumn(wb, path, Shaped, items, "when");
        Assert.True(gone.Ok, gone.Message);
        Assert.Equal("id,qty,price\na,1,100\nb,2,200\n", GridEditor.Apply(wb, gone.Edits)[csv].Replace("\r\n", "\n"));
        Assert.Empty(gone.Cuts);

        // With its `col` line, when it has one; a field in the middle; the first field of rows written in the book.
        string book = "table items from \"items.csv\"\n  col price : 円\n\ntable rates\n  col grade\n  col rate : 円\n  col since\n  - a, 50000, 2027\n  - b, 70000\nunit 円\n";
        var (other, otherCsv, otherPath) = OpenTyped(book);
        var price = GridEditor.DeleteColumn(other, otherPath, book, other.FindTable("items")!, "price");
        Assert.Equal("id,qty,when\na,1,2027-01-05\nb,2,2027-01-06\n", GridEditor.Apply(other, price.Edits)[otherCsv].Replace("\r\n", "\n"));
        Assert.Equal("table items from \"items.csv\"\n\ntable rates", Cut(book, price.Cuts)[..41]);
        var grade = GridEditor.DeleteColumn(other, otherPath, book, other.FindTable("rates")!, "grade");
        Assert.Contains("  col rate : 円\n  col since\n  - 50000, 2027\n  - 70000\n", Cut(AppliedAll(book, grade.Edits), grade.Cuts));
        var rate = GridEditor.DeleteColumn(other, otherPath, book, other.FindTable("rates")!, "rate");
        Assert.Contains("  col grade\n  col since\n  - a, 2027\n  - b\n", Cut(AppliedAll(book, rate.Edits), rate.Cuts));
        // A calculated column: its line of the book.
        string made = "table items from \"items.csv\"\n  col amount = qty * price\n";
        var (third, _, thirdPath) = OpenTyped(made);
        var amount = GridEditor.DeleteColumn(third, thirdPath, made, third.FindTable("items")!, "amount");
        Assert.Empty(amount.Edits);
        // Its place in a `show` or a `hide` line is no use of it: it is taken out of there with it.
        string listed = "table items from \"items.csv\"\n  col amount = qty * price\n  show id, when, amount\n";
        var (fourth, fourthCsv, fourthPath) = OpenTyped(listed);
        var when = GridEditor.DeleteColumn(fourth, fourthPath, listed, fourth.FindTable("items")!, "when");
        Assert.True(when.Ok, when.Message);
        Assert.Contains("  show id, amount\n", AppliedAll(listed, when.Edits.Where(e => e.File == fourthPath)));
        Assert.StartsWith("id,qty,price", GridEditor.Apply(fourth, [.. when.Edits.Where(e => e.File == fourthCsv)])[fourthCsv]);
        Assert.Equal("table items from \"items.csv\"\n", Cut(made, amount.Cuts));
    }

    [Fact]
    public void A_column_is_moved_by_the_show_line_and_a_hidden_one_is_shown_again()
    {
        var (wb, _, path) = OpenTyped(Shaped);
        var items = wb.FindTable("items")!;
        // One place to the right: the order is the book's, said by a `show` line.
        string moved = AppliedAll(Shaped, GridEditor.Move(wb, path, Shaped, items, "qty", 1).Edits).Replace("\r\n", "\n");
        Assert.Contains("  col amount = qty * price\n  show id, price, qty, when, amount\n", moved);
        var (again, _, againPath) = OpenTyped(moved);
        Assert.Equal(["id", "price", "qty", "when", "amount"], again.FindTable("items")!.Shown.Select(c => c.Name));
        // Again: the line is written anew. At an end, nothing.
        Assert.Contains("  show price, id, qty, when, amount\n", AppliedAll(moved, GridEditor.Move(again, againPath, moved, again.FindTable("items")!, "id", 1).Edits).Replace("\r\n", "\n"));
        Assert.Empty(GridEditor.Move(wb, path, Shaped, items, "id", -1).Edits);

        // Hidden columns are told to the preview, and each is shown again: out of the `hide` line (the line, with the
        // last); a column of `hidden col`, the word taken off its line (DESIGN.md §11.335).
        string hides = Shaped.Replace("  col price : 円", "  hidden col price : 円").Replace("  total amount", "  hide when\n  total amount");
        var (hidden, _, hiddenPath) = OpenTyped(hides);
        Assert.Equal(["price", "when"], BookModel.Build(hidden).Tables.Single(t => t.Name == "items").Hidden);
        var shownWhen = GridEditor.Unhide(hidden, hiddenPath, hides, hidden.FindTable("items")!, "when");
        Assert.Empty(shownWhen.Edits);
        string one = Cut(hides, shownWhen.Cuts);
        Assert.DoesNotContain("hide when", one);
        var (last, _, lastPath) = OpenTyped(one);
        Assert.Equal(Shaped.Replace("\r\n", "\n"), AppliedAll(one, GridEditor.Unhide(last, lastPath, one, last.FindTable("items")!, "price").Edits).Replace("\r\n", "\n"));
        Assert.Null(BookModel.Build(wb).Tables.Single(t => t.Name == "items").Hidden);

        // Two `hide` lines: shown again, the line that says it goes, the other stays.
        string apart = Shaped.Replace("  total amount", "  hide when\n  hide qty\n  total amount").Replace("  col qty : int\n", "");
        var (two, _, twoPath) = OpenTyped(apart);
        Assert.Equal(["qty", "when"], BookModel.Build(two).Tables.Single(t => t.Name == "items").Hidden);
        Assert.Equal(apart.Replace("  hide when\n", "").Replace("\r\n", "\n"), Cut(apart, GridEditor.Unhide(two, twoPath, apart, two.FindTable("items")!, "when").Cuts));
    }

    // A column a table does not show of itself (a pair, the columns of the row that begins; a table with rows joined to
    // it, what those tables do not show): shown again from the preview, the table gets a `show` of its own. It was
    // refused, "hides 'ms' by a pattern: change its `hide` or `show` line", of a table that has neither. DESIGN.md §11.461.
    [Fact]
    public void A_column_a_table_does_not_show_of_itself_is_shown_by_a_show_line_of_its_own()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "logs.csv"), "time,file,ms,msg\n2026-01-01T10:00:00,a.log,5,start job\n2026-01-01T10:00:20,a.log,4,end job\n2026-01-01T11:00:00,b.log,9,start job\n");
        const string book = "table logs from \"logs.csv\"\n  col time: datetime\npair jobs from logs\n  start s = msg has \"start\"\n  end e = msg has \"end\"\n  col took = e - s\n  where s is not empty\n"
            + "table owners\n  key file\n  col owner : text\n  hidden col code = upper(owner)\n  - a.log, ann\n  - b.log, bob\ntable owned from jobs\n  join owners on file\n";
        string path = Path.Combine(dir, "b.soro");
        var wb = new Workbook(book, dir);
        Assert.Equal(["time", "file", "ms", "msg"], GridEditor.Hidden(wb.FindTable("jobs")!));
        Assert.Equal(["time", "file", "ms", "msg", "code"], GridEditor.Hidden(wb.FindTable("owned")!));

        string pair = AppliedAll(book, GridEditor.Unhide(wb, path, book, wb.FindTable("jobs")!, "ms").Edits);
        Assert.Contains("  col took = e - s\n  show s, e, took, ms\n  where s is not empty\n", pair);
        Assert.Equal(["s", "e", "took", "ms"], new Workbook(pair, dir).FindTable("jobs")!.Shown.Select(c => c.Name));

        string joined = AppliedAll(book, GridEditor.Unhide(wb, path, book, wb.FindTable("owned")!, "code").Edits);
        Assert.EndsWith("  join owners on file\n  show s, e, took, owner, code\n", joined);
        var shows = new Workbook(joined, dir);
        Assert.DoesNotContain(shows.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["s", "e", "took", "owner", "code"], shows.FindTable("owned")!.Shown.Select(c => c.Name));
    }

    [Fact]
    public void An_empty_file_open_in_a_grid_is_a_table_not_begun_as_on_the_disk()
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "begun.csv");
        File.WriteAllText(csv, "");
        var store = CsvStore.Open(csv, null);
        var tree = store.WholeTree();
        var wb = new Workbook("table begun from \"begun.csv\"\n", dir, new BookSources(path => string.Equals(path, csv, StringComparison.OrdinalIgnoreCase) ? tree : null));
        Assert.Equal(("SR226", Severity.Warning), (wb.Diagnostics.Single().Code, wb.Diagnostics.Single().Severity));
        Assert.Empty(wb.FindTable("begun")!.Columns);
        Assert.True(BookModel.Build(wb).Tables.Single().Typed);
    }

    // ---- the file is changed in its own grid: what a table changes, said to the file's store ----

    static string Whole(CsvStore store) => store.WholeTree().Text.Replace("\r\n", "\n");

    [Fact]
    public void What_a_table_changes_is_made_in_the_grid_that_holds_its_file_and_comes_to_the_same_as_the_edits_of_its_text()
    {
        // Every change of a table from the preview is said twice: as edits of the file's text, and as changes for the
        // grid that holds the file (which is what VS Code saves). Both must come to the same file.
        void Same(Func<Workbook, string, string, GridChange> make, string? book = null)
        {
            var (wb, csv, path) = OpenTyped(book ?? Typed);
            var change = make(wb, path, book ?? Typed);
            Assert.True(change.Ok, change.Message);
            Assert.NotEmpty(change.Ops);
            var ofFile = change.Edits.Where(e => e.File == csv).ToList();
            string asText = Cut((ofFile.Count > 0 ? GridEditor.Apply(wb, ofFile)[csv] : File.ReadAllText(csv)).Replace("\r\n", "\n"), change.Cuts.Where(c => c.File == csv));
            var store = CsvStore.Open(csv, null);
            var made = store.Table(change.Ops);
            Assert.True(made.Ok, made.Message);
            Assert.Equal(asText.TrimEnd('\n'), Whole(store).TrimEnd('\n'));
            // One step for Undo: the file as it was.
            Assert.True(store.Undo());
            Assert.Equal(ItemsCsv.Replace("\r\n", "\n"), Whole(store));
        }
        Same((wb, path, book) => GridEditor.Set(wb, path, book, wb.FindTable("items")!, 1, "price", "1,200 円"));
        Same((wb, path, book) => GridEditor.Set(wb, path, book, wb.FindTable("items")!, 0, "id", "x, y"));
        Same((wb, path, book) => GridEditor.Set(wb, path, book, wb.FindTable("items")!, 2, "qty", "7"));                     // (the row under the last: a new one)
        Same((wb, path, book) => GridEditor.Set(wb, path, book, wb.Viewed(wb.FindTable("items")!, [], 1, true), 0, "qty", "9"));
        Same((wb, path, book) => GridEditor.Paste(wb, book, "items", 0, "qty", "5\t500\n6\t600\n7\t700"));
        Same((wb, path, book) => GridEditor.Clear(wb, "items", 0, 1, ["qty", "price"]));
        Same((wb, path, book) => GridEditor.DeleteRows(wb, path, book, wb.FindTable("items")!, 0, 0));
        Same((wb, path, book) => GridEditor.DeleteRows(wb, path, book, wb.FindTable("items")!, 0, 1));
        Same((wb, path, book) => GridEditor.AddColumn(wb, path, book, wb.FindTable("items")!, "weight"));
        Same((wb, path, book) => GridEditor.Rename(wb, path, book, wb.FindTable("items")!, "when", "day"));
        Same((wb, path, book) => GridEditor.DeleteColumn(wb, path, book, wb.FindTable("items")!, "when"));
        // What is the book's alone has nothing to say to a file.
        var (own, _, ownPath) = OpenTyped();
        Assert.Empty(GridEditor.Set(own, ownPath, Typed, own.FindTable("rates")!, 0, "rate", "1").Ops);
        Assert.Empty(GridEditor.AddColumn(own, ownPath, Typed, own.FindTable("items")!, "twice = qty * 2").Ops);
    }

    // The preview names a row by the line the book read it on. Changed in its grid since (a row put in over it, before
    // the book has read the file again), the file has another row on that line: a change from the preview, made then,
    // is made on the row the reader meant, or not at all, and never on the row that is on that line now.
    [Theory]
    [InlineData("set")]
    [InlineData("delete")]
    public void A_change_from_the_preview_after_the_file_changed_in_its_grid_is_not_made_on_another_row(string what)
    {
        var (wb, csv, path) = OpenTyped();
        var store = CsvStore.Open(csv, null);
        Assert.True(store.InsertRows(0).Ok);                  // in the file's grid: the book has not read it yet
        string before = Whole(store);
        var items = wb.FindTable("items")!;
        var change = what == "set" ? GridEditor.Set(wb, path, Typed, items, 0, "qty", "9") : GridEditor.DeleteRows(wb, path, Typed, items, 0, 0);
        Assert.True(change.Ok, change.Message);
        var made = store.Table(change.Ops);
        string now = Whole(store);
        // Row a, as the book shows it: given 9, or taken out; else nothing changed, and said why.
        bool meant = what == "set" ? now == before.Replace("a,1,", "a,9,") : now == before.Replace("a,1,100,2027-01-05\n", "");
        Assert.True(meant || !made.Ok && now == before, $"{(made.Ok ? "made" : "refused: " + made.Message)}\n{now}");
    }

    // Changes from the preview one after another, before the book has read the file again: each is made, on its row.
    [Fact]
    public void Changes_from_the_preview_one_after_another_are_each_made_before_the_book_reads_the_file_again()
    {
        var (wb, csv, path) = OpenTyped();
        var store = CsvStore.Open(csv, null);
        var items = wb.FindTable("items")!;
        Assert.True(store.Table(GridEditor.Set(wb, path, Typed, items, 0, "qty", "9").Ops).Ok);
        Assert.True(store.Table(GridEditor.Set(wb, path, Typed, items, 1, "qty", "8").Ops).Ok);
        Assert.True(store.Table(GridEditor.Set(wb, path, Typed, items, 2, "qty", "7").Ops).Ok);     // a new row
        Assert.True(store.Table(GridEditor.Set(wb, path, Typed, items, 0, "price", "1,500 円").Ops).Ok);
        Assert.Equal("id,qty,price,when\na,9,\"1,500 円\",2027-01-05\nb,8,200,2027-01-06\n,7,,\n", Whole(store));
    }

    // A row taken out in the grid: a change of it from the preview is refused, and nothing is changed. A row put in and
    // taken back, or taken out and put back: the rows are followed through Undo and Redo.
    [Fact]
    public void A_row_is_followed_through_Undo_and_Redo_and_a_change_of_a_row_taken_out_is_refused()
    {
        var (wb, csv, path) = OpenTyped();
        var items = wb.FindTable("items")!;
        GridChange SetB() => GridEditor.Set(wb, path, Typed, items, 1, "qty", "5");

        var store = CsvStore.Open(csv, null);
        Assert.True(store.InsertRows(0, 2).Ok);
        Assert.True(store.Undo());
        Assert.True(store.Redo());                          // two empty rows over a and b again
        Assert.True(store.Table(SetB().Ops).Ok);
        Assert.Equal("id,qty,price,when\n,,,\n,,,\na,1,100,2027-01-05\nb,5,200,2027-01-06\n", Whole(store));

        store = CsvStore.Open(csv, null);
        Assert.True(store.DeleteRows(1, 1).Ok);             // b, in the grid
        string before = Whole(store);
        var refused = store.Table(SetB().Ops);
        Assert.False(refused.Ok);
        Assert.Equal(CsvStore.Gone, refused.Message);
        Assert.Equal(before, Whole(store));
        Assert.True(store.Undo());                          // b is back: but it is not the row the book read, and is not taken for it
        Assert.False(store.Table(SetB().Ops).Ok);
    }

    // A book that reads the file as its grid holds it (not saved) is told the version by the tree it read.
    [Fact]
    public void A_book_that_read_the_file_from_its_grid_has_its_rows_followed_from_that_version()
    {
        var (_, csv, path) = OpenTyped();
        var store = CsvStore.Open(csv, null);
        Assert.True(store.InsertRows(0).Ok);                // not saved: the disk has a and b on rows 0 and 1
        var tree = store.WholeTree();
        var wb = new Workbook(Typed, Path.GetDirectoryName(csv)!, new BookSources(p => string.Equals(p, csv, StringComparison.OrdinalIgnoreCase) ? tree : null));
        Assert.True(store.InsertRows(0).Ok);                // and another, which the book has not read
        var change = GridEditor.Set(wb, path, Typed, wb.FindTable("items")!, 1, "qty", "9");     // the book's row 1: a
        Assert.True(store.Table(change.Ops).Ok);
        Assert.Equal("id,qty,price,when\n,,,\n,,,\na,9,100,2027-01-05\nb,2,200,2027-01-06\n", Whole(store));
    }

    // The rows are followed back so many changes; from further back, a change is refused.
    [Fact]
    public void A_change_read_too_many_changes_ago_is_refused()
    {
        var (wb, csv, path) = OpenTyped();
        var store = CsvStore.Open(csv, null);
        for (int i = 0; i < 400; i++) Assert.True(store.SetCell(1, 3, $"v{i}").Ok);
        Assert.True(store.Table(GridEditor.Set(wb, path, Typed, wb.FindTable("items")!, 0, "qty", "9").Ops).Ok);
        for (int i = 0; i < 400; i++) Assert.True(store.SetCell(1, 3, $"w{i}").Ok);
        Assert.False(store.Table(GridEditor.Set(wb, path, Typed, wb.FindTable("items")!, 0, "qty", "8").Ops).Ok);
    }

    // A version said of a grid that was closed is no version of the grid the file is opened in after it.
    [Fact]
    public void A_version_of_a_grid_closed_is_no_version_of_the_next()
    {
        var (_, csv, _) = OpenTyped();
        var first = CsvStore.Open(csv, null);
        Assert.True(first.InsertRows(0).Ok);
        int said = first.Version;
        var next = CsvStore.Open(csv, null);
        for (int i = 0; i < 5; i++) Assert.True(next.SetCell(0, 3, $"v{i}").Ok);
        Assert.Equal(-1, next.RowNow(1, said));
    }

    [Fact]
    public void A_file_with_nothing_in_it_is_begun_in_its_grid_by_its_first_column_and_its_first_row()
    {
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "book.soro"), csv = Path.Combine(dir, "begun.csv"), book = "table begun from \"begun.csv\"\n";
        File.WriteAllText(csv, "");
        var store = CsvStore.Open(csv, null);
        Workbook Read() { var tree = store.WholeTree(); return new Workbook(book, dir, new BookSources(p => string.Equals(p, csv, StringComparison.OrdinalIgnoreCase) ? tree : null)); }
        var wb = Read();
        Assert.True(store.Table(GridEditor.AddColumn(wb, path, book, wb.FindTable("begun")!, "item").Ops).Ok);
        wb = Read();
        Assert.True(store.Table(GridEditor.AddColumn(wb, path, book, wb.FindTable("begun")!, "price").Ops).Ok);
        wb = Read();
        Assert.True(store.Table(GridEditor.Set(wb, path, book, wb.FindTable("begun")!, 0, "item", "tea").Ops).Ok);
        wb = Read();
        Assert.True(store.Table(GridEditor.Set(wb, path, book, wb.FindTable("begun")!, 0, "price", "1200").Ops).Ok);
        Assert.Equal("item,price\ntea,1200", Whole(store).TrimEnd('\n'));
        Assert.True(store.IsChanged);
    }

    // ---- a table read from several files that are named ----

    [Fact]
    public void A_table_reads_several_files_named_with_commas_between_one_after_another()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "A.csv"), "id,n\na,1\nb,2\n");
        File.WriteAllText(Path.Combine(dir, "B.csv"), "id,n\nc,3\n");
        File.WriteAllText(Path.Combine(dir, "C.csv"), "id,n\nd,4\n");
        Workbook Read(string from) => new($"table t from {from}\n  total n\n", dir);
        string Ids(Workbook wb) => string.Join("", Enumerable.Range(0, wb.FindTable("t")!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable("t")!, r, wb.FindTable("t")!.Find("id")!))));
        // In the order they are written, with or without a blank after the comma; a pattern among them; a file named twice once.
        var two = Read("\"A.csv\",\"B.csv\"");
        Assert.Empty(two.Diagnostics);
        Assert.Equal("abc", Ids(two));
        Assert.Equal("6", two.Format(two.FindTable("t")!.Totals["n"]));
        Assert.Equal("cab", Ids(Read("\"B.csv\", \"A.csv\"")));
        Assert.Equal("dabc", Ids(Read("\"C.csv\", \"*.csv\"")));
        Assert.Equal("ab", Ids(Read("\"A.csv\", \"A.csv\"")));
        Assert.Equal(2, two.FindTable("t")!.FilesRead.Count);
        // One that is not there is named; the others are not read without it.
        var missing = Read("\"A.csv\", \"Z.csv\"").Diagnostics[0];
        Assert.Equal(("SR222", true), (missing.Code, missing.Message.Contains("no file matches 'Z.csv'")));
        // A cell typed into such a table goes into the file its row is in.
        var change = GridEditor.Set(two, Path.Combine(dir, "b.soro"), "table t from \"A.csv\",\"B.csv\"\n  total n\n", two.FindTable("t")!, 2, "n", "9");
        Assert.Equal(Path.Combine(dir, "B.csv"), Assert.Single(change.Edits).File);
    }
}
