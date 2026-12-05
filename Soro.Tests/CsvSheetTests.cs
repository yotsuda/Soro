using Soro.Syntax;

namespace Soro.Tests;

public class CsvSheetTests
{
    const string Text = "id,qty,price,when,note\r\na,1,100,2027-01-05,\"x, y\"\r\nb,2,200,2027-01-06,plain\r\nc,3\r\n";

    static CsvSheet Sheet(string text = Text) => new(CsvTree.Parse(text));

    static string After(CsvSheet sheet, SheetChange change)
    {
        Assert.True(change.Ok, change.Message);
        return sheet.Apply(change.Edits).Text;
    }

    [Fact]
    public void A_sheet_is_a_header_and_rows_read_a_window_at_a_time()
    {
        var sheet = Sheet();
        Assert.Equal(3, sheet.RowCount);
        Assert.Equal(["id", "qty", "price", "when", "note"], sheet.Header);

        var window = sheet.Window(1, 5);
        Assert.Equal(2, window.Count);
        Assert.Equal(3, window[0].Line);
        Assert.Equal(["b", "2", "200", "2027-01-06", "plain"], window[0].Cells);
        Assert.Equal(["c", "3"], window[1].Cells);     // a short row has the cells it has

        Assert.Equal([TypeKind.Text, TypeKind.Number, TypeKind.Number, TypeKind.Date, TypeKind.Text], sheet.ColumnTypes().Select(t => t.Kind));
    }

    [Fact]
    public void A_cell_is_found_in_the_file_and_a_line_of_the_file_in_the_sheet()
    {
        var sheet = Sheet();
        Assert.Equal(new RangeEdit(1, 19, 1, 25, ""), sheet.Locate(0, 4));     // "x, y" with its quotes
        Assert.Equal(new RangeEdit(3, 3, 3, 3, ""), sheet.Locate(2, 3));       // a cell the short row does not reach: its end
        Assert.Null(sheet.Locate(3, 0));
        Assert.Equal([-1, 0, 1, 2, -1], Enumerable.Range(0, 5).Select(sheet.RowAtLine));
    }

    [Fact]
    public void A_block_is_copied_the_way_a_spreadsheet_takes_it()
    {
        Assert.Equal("1\t100\r\n2\t200\r\n3\t\r\n", Sheet().Copy(0, 1, 2, 2));
        Assert.Equal("\"two\nlines\"\tsay \"\"hi\"\"\r\n".Replace("say \"\"hi\"\"", "\"say \"\"hi\"\"\""), Sheet("a,b\n\"two\nlines\",\"say \"\"hi\"\"\"\n").Copy(0, 0, 0, 1));
    }

    [Fact]
    public void A_block_from_a_spreadsheet_is_pasted_as_the_columns_hold_their_values()
    {
        var sheet = Sheet();
        // As Excel copies it: numbers with commas and a currency sign, dates with slashes.
        var change = sheet.Paste(0, 2, "¥1,500\t2027/2/1\r\n\"2,500\"\t2027/2/2\r\n");
        Assert.Equal("id,qty,price,when,note\r\na,1,1500,2027-02-01,\"x, y\"\r\nb,2,2500,2027-02-02,plain\r\nc,3\r\n", After(sheet, change));
        Assert.Equal("Pasted 2 × 2: 4 cells written.", change.Message);
        Assert.Equal(4, change.Edits.Count);        // only the four fields
    }

    [Fact]
    public void A_paste_fills_a_short_row_and_adds_rows_past_the_last()
    {
        var sheet = Sheet();
        var change = sheet.Paste(2, 2, "300\t2027/1/7\r\n400\t2027/1/8\r\n");
        Assert.Equal(Text.Replace("c,3\r\n", "c,3,300,2027-01-07\r\n,,400,2027-01-08,\r\n"), After(sheet, change));
        Assert.Contains("1 rows added", change.Message);

        var open = Sheet("a,b\n1,2");                 // no line break at the end of the file
        Assert.Equal("a,b\n1,2\n3,4\n5,6", After(open, open.Paste(1, 0, "3\t4\n5\t6")));
    }

    [Fact]
    public void One_copied_cell_fills_the_selection_and_text_with_a_comma_gets_quotes()
    {
        var sheet = Sheet();
        Assert.Equal(Text.Replace("a,1,", "a,9,").Replace("b,2,", "b,9,").Replace("c,3", "c,9"), After(sheet, sheet.Paste(0, 1, "9", selectedRows: 3)));
        Assert.Equal(Text.Replace("plain", "\"so, so\""), After(sheet, sheet.Paste(1, 4, "so, so")));
    }

    [Fact]
    public void A_block_too_wide_changes_nothing_and_a_cut_empties_the_cells()
    {
        var sheet = Sheet();
        var wide = sheet.Paste(0, 4, "a\tb");
        Assert.False(wide.Ok);
        Assert.Empty(wide.Edits);

        Assert.Equal("id,qty,price,when,note\r\na,,,2027-01-05,\"x, y\"\r\nb,,,2027-01-06,plain\r\nc,\r\n", After(sheet, sheet.Clear(0, 1, 2, 2)));
    }
}
