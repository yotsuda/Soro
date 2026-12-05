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
}
