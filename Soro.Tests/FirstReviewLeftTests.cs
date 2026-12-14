using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// What the first code review found that its fixes had left (the second review's "3", DESIGN.md §11.193): a value too
/// large for one cell ended the whole book's calculation, digits that are not 0 to 9, a month that is none, a comma that
/// is no thousands, a broken backup, and the cells a CSV file guards.
/// </summary>
public class FirstReviewLeftTests
{
    static Workbook Book(string text, Dictionary<string, string>? files = null)
    {
        var dir = TestDirs.New();
        foreach (var (name, content) in files ?? []) File.WriteAllText(Path.Combine(dir, name), content, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "book.soro"), text);
        return Workbook.Load(Path.Combine(dir, "book.soro"));
    }

    [Fact]
    public void A_sum_past_the_largest_number_or_length_of_time_is_an_error_of_its_cell_not_of_the_book()
    {
        // (Two of 10000000d come past the longest length of time there is; two near the largest number, their median.)
        var wb = Book("table t\n  key k\n  col v : number\n  - a, 79228162514264337593543950335\n  - b, 79228162514264337593543950335\n  col 長さ = 10000000d\n" +
                      "value 合計 = sum(t.長さ)\nvalue 中央 = median(t.長さ)\nvalue 真ん中 = median(t.v)\nvalue 九十 = percentile(t.v, 90)\nvalue 件数 = count(t)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR191");
        Assert.Contains("too long a length of time", wb.Query("合計"));
        Assert.DoesNotContain("too", wb.Query("中央"));
        Assert.Contains("too large a number", wb.Query("真ん中"));
        Assert.EndsWith("2", wb.Query("件数").Trim());
    }

    [Fact]
    public void A_cell_with_digits_other_than_0_to_9_is_a_text_and_the_book_is_calculated()
    {
        // (`１０:００`: the pattern took any digit, int.Parse took none but 0 to 9, and the whole book was SR191.)
        var wb = Book("table t from t.csv\n  key k\n", new() { ["t.csv"] = "k,at\na,2027-01-31 １０:００\nb,2027-01-31 10:00\n" });
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR191");
        var t = wb.FindTable("t")!;
        Assert.Equal(2, t.RowCount);
        Assert.Equal("2027-01-31 １０:００", wb.Format(wb.GetCell(t, 0, t.Find("at")!)));
    }

    [Fact]
    public void A_top_past_the_largest_int_is_all_rows()
    {
        var wb = Book("table t\n  key k\n  col n : number\n  - a, 1\n  - b, 2\n");
        Assert.StartsWith("t: 2 of 2 rows", wb.Query("t sort n top 99999999999"));
    }

    [Fact]
    public void A_month_that_is_none_is_said_as_a_day_that_is_none_is()
    {
        // (`2027-13` was 2027 - 13, 2014, and went on as that number.)
        Assert.Contains("'2027-13' is no month of the calendar", Assert.Throws<SyntaxException>(() => ExprParser.Parse("2027-13")).Message);
        Assert.Contains("'2027-00' is no month", Assert.Throws<SyntaxException>(() => ExprParser.Parse("2027-00")).Message);
        Assert.IsType<MonthLit>(ExprParser.Parse("2027-12").Root);
        // A year before 1900 is no month: a number less another, as before.
        Assert.IsType<BinaryExpr>(ExprParser.Parse("1000-13").Root);
    }

    [Fact]
    public void A_filter_of_the_grid_reads_a_comma_only_as_thousands()
    {
        var path = Path.Combine(TestDirs.New(), "data.csv");
        File.WriteAllText(path, "name,amount\na,\"1,5\"\nb,\"1,500\"\nc,12\n");
        var store = CsvStore.Open(path);
        store.Filter([new ColumnFilter(1, ">10")]);
        Assert.Equal(2, store.ShownCount);         // 1,500 and 12; "1,5" is a text, not 15
        store.Close();
    }

    [Fact]
    public void A_backup_whose_counts_add_up_past_the_largest_int_is_not_put_back()
    {
        var dir = TestDirs.New();
        var (path, backup) = (Path.Combine(dir, "data.csv"), Path.Combine(dir, "backup"));
        File.WriteAllText(path, "id,name\n0,a\n1,b\n2,c\n3,d\n4,e\n5,f\n6,g\n");
        var store = CsvStore.Open(path);
        Assert.True(store.SetCell(5, 1, "typed").Ok);
        store.SaveChanges(backup);
        store.Close();
        // The first piece is a run of the file's records: its start 1 and its length the largest int, which added
        // came out less than the records there are.
        var bytes = File.ReadAllBytes(backup);
        const int First = 15 + 8 + 8 + 4 + 4 + 4 + 4;
        Assert.Equal(0, bytes[First]);
        BitConverter.GetBytes(1).CopyTo(bytes, First + 1);
        BitConverter.GetBytes(int.MaxValue).CopyTo(bytes, First + 5);
        File.WriteAllBytes(backup, bytes);
        var again = CsvStore.Open(path, backup);
        Assert.Contains("could not be put back", again.Notice);
        Assert.Equal("f", again.Shown(5, 1).Single().Cells[1]);
        again.Close();
    }

    [Fact]
    public void A_cell_of_a_table_of_a_page_is_a_number_in_Excel_only_as_it_was_written()
    {
        static decimal? N(string s) => XlsxExport.AsNumber(s);
        Assert.Null(N("00123"));                    // a code: it came out 123
        Assert.Null(N("123456789012345678"));       // more digits than Excel keeps
        Assert.Null(N("1,5"));
        Assert.Equal(123456789012345m, N("123456789012345"));
        Assert.Equal(1200m, N("1,200"));
        Assert.Equal(0.000123m, N("0.000123"));
        Assert.Equal(0m, N("0"));
        Assert.Equal(-0.5m, N("-0.5"));
    }

    [Fact]
    public void A_CSV_file_that_guards_formulas_guards_a_cell_starting_with_a_tab_or_a_carriage_return()
    {
        Assert.Equal("'\t=1+1", CsvExport.Guarded("\t=1+1"));
        Assert.Equal("'\r=2", CsvExport.Guarded("\r=2"));
        Assert.Equal("'\t5", CsvExport.Guarded("\t5"));
        Assert.Equal("'=1", CsvExport.Guarded("=1"));
        Assert.Equal("-5", CsvExport.Guarded("-5"));
        Assert.Equal("plain", CsvExport.Guarded("plain"));
    }
}
