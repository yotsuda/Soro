using System.IO.Compression;
using System.Xml.Linq;

namespace Soro.Tests;

/// <summary>
/// The Excel workbook an export writes, read back as the zip of XML it is. Whether Excel opens it
/// and calculates what the book calculates is tried with Excel itself (tools/Check-Xlsx.ps1).
/// </summary>
public class ExportTests
{
    static string SamplePath(string path)
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "samples"))) dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("samples");
        return Path.Combine(dir, "samples", path);
    }

    static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    // The parts of the workbook, each read as XML (which checks that each is well formed).
    static (ExportResult Result, Dictionary<string, XDocument> Parts) Export(string sample)
    {
        var target = Path.Combine(TestDirs.New(), "book.xlsx");
        var result = XlsxExport.Write(Workbook.Load(SamplePath(sample)), target);
        using var zip = ZipFile.OpenRead(target);
        return (result, zip.Entries.ToDictionary(e => e.FullName, e => { using var s = e.Open(); return XDocument.Load(s); }));
    }

    // The formulas of a sheet by the cell they are in.
    static Dictionary<string, string> Formulas(XDocument sheet) =>
        sheet.Descendants(Main + "c").Where(c => c.Element(Main + "f") != null).ToDictionary(c => c.Attribute("r")!.Value, c => c.Element(Main + "f")!.Value);

    static XDocument Sheet(Dictionary<string, XDocument> parts, string name)
    {
        var names = parts["xl/workbook.xml"].Descendants(Main + "sheet").Select(s => s.Attribute("name")!.Value).ToList();
        return parts[$"xl/worksheets/sheet{names.IndexOf(name) + 1}.xml"];
    }

    [Fact]
    public void Each_table_is_a_sheet_with_an_Excel_table_and_formulas_by_column_name()
    {
        var (result, parts) = Export("estimate/estimate.soro");
        Assert.Contains("役割別の金額", Assert.Single(result.Notes));         // the chart is not written, and that is said
        Assert.Equal(["単価表", "明細", "役割別", "values", "checks"], parts["xl/workbook.xml"].Descendants(Main + "sheet").Select(s => s.Attribute("name")!.Value));

        // A calculated column: the same formula on every row, over the columns of that row by name.
        var formulas = Formulas(Sheet(parts, "明細"));
        Assert.Equal("(明細[[#This Row],[工数]]*明細[[#This Row],[単価]])", formulas["F2"]);
        Assert.Equal(formulas["F2"], formulas["F5"]);
        // 特価 ?? 役割.単価: the special price when there is one, else the rate of the row's role in the other table.
        Assert.Equal("IF(明細[[#This Row],[特価]]=\"\",INDEX(単価表[単価],MATCH(明細[[#This Row],[役割]],単価表[役割],0)),明細[[#This Row],[特価]])", formulas["E2"]);
        // The total row is the table's own.
        Assert.Equal("SUBTOTAL(109,明細[金額])", formulas["F6"]);

        var table = parts["xl/tables/table2.xml"].Root!;
        Assert.Equal("明細", table.Attribute("name")!.Value);
        Assert.Equal("A1:F6", table.Attribute("ref")!.Value);
        Assert.Equal("1", table.Attribute("totalsRowCount")!.Value);
        Assert.Equal(["品目", "役割", "工数", "特価", "単価", "金額"], table.Descendants(Main + "tableColumn").Select(c => c.Attribute("name")!.Value));
    }

    [Fact]
    public void A_value_is_a_named_cell_and_a_check_a_cell_that_is_true_when_it_holds()
    {
        var (_, parts) = Export("estimate/estimate.soro");
        var names = parts["xl/workbook.xml"].Descendants(Main + "definedName").ToDictionary(n => n.Attribute("name")!.Value, n => n.Value);
        Assert.Equal("'values'!$B$2", names["税率"]);
        Assert.Equal("'values'!$B$3", names["予算"]);

        var checks = Formulas(Sheet(parts, "checks"));
        Assert.Equal("(INDEX(明細[金額],MATCH(\"設計\",明細[品目],0))=960000)", checks["C2"]);
        Assert.Equal("((SUM(明細[金額])*(1+税率))<=予算)", checks["C3"]);
        // Excel calculates everything again when it opens the file.
        Assert.Equal("1", parts["xl/workbook.xml"].Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad")!.Value);
    }

    [Fact]
    public void A_pivot_is_formulas_that_total_its_source_for_the_rows_keys()
    {
        var (_, parts) = Export("pl/pl.soro");
        var formulas = Formulas(Sheet(parts, "損益"));
        // 売上 of a month: the amounts of the transactions of that month and that account.
        Assert.Equal("SUMPRODUCT((取引[月]=損益[[#This Row],[月]])*(取引[科目]=\"売上\")*取引[金額])", formulas["B2"]);
        Assert.Equal("(損益[[#This Row],[売上]]-損益[[#This Row],[原価]])", formulas["E2"]);
        // The month of a date is its text, as the month's own cells are.
        Assert.Equal("TEXT(取引[[#This Row],[日付]],\"yyyy-mm\")", Formulas(Sheet(parts, "取引"))["D2"]);
    }

    [Fact]
    public void What_has_no_plain_formula_is_written_as_values_and_named()
    {
        var (result, parts) = Export("budget/budget.soro");
        var note = Assert.Single(result.Notes, n => n.Contains("written as values"));
        Assert.Contains("'月次.累計' is written as values", note);
        var sheet = Sheet(parts, "月次");
        Assert.DoesNotContain("F2", Formulas(sheet).Keys);                                        // 累計
        Assert.Equal("540000", sheet.Descendants(Main + "c").Single(c => c.Attribute("r")!.Value == "F2").Element(Main + "v")!.Value);
    }

    [Fact]
    public void The_middle_value_of_matching_rows_is_an_array_formula_in_its_own_cell()
    {
        var (_, parts) = Export("bench/bench.soro");
        var cell = Sheet(parts, "比較").Descendants(Main + "c").Single(c => c.Attribute("r")!.Value == "C2").Element(Main + "f")!;
        Assert.Equal("array", cell.Attribute("t")!.Value);
        Assert.Equal("C2", cell.Attribute("ref")!.Value);
        Assert.Contains("MEDIAN(IF((計測[題材]=比較[[#This Row],[題材]])*((計測[版]=基準))*(計測[時間]<>\"\"),計測[時間]))", cell.Value);
    }

    [Fact]
    public void The_sample_that_uses_every_way_of_writing_calculates_and_exports_whole()
    {
        var wb = Workbook.Load(SamplePath("orders/orders.soro"));
        Assert.Empty(wb.Diagnostics);
        Assert.All(wb.Checks, c => Assert.True(c.Passed));

        var (result, parts) = Export("orders/orders.soro");
        Assert.Empty(result.Notes);                                  // every column has a formula
        var formulas = Formulas(Sheet(parts, "受注"));
        // A row found by two key columns, without an array formula.
        Assert.Contains(formulas.Values, f => f == "INDEX(目標[目標額],MATCH(1,INDEX((目標[月]=受注[[#This Row],[月]])*(目標[担当]=受注[[#This Row],[担当]]),0),0))");
        Assert.Contains(formulas.Values, f => f == "IF((受注[[#This Row],[金額]]>=大口),\"大口\",\"通常\")");
    }

    [Theory]
    [InlineData(1, "A")]
    [InlineData(26, "Z")]
    [InlineData(27, "AA")]
    [InlineData(703, "AAA")]
    public void Columns_are_lettered_as_a_spreadsheet_letters_them(int column, string name) =>
        Assert.Equal(name, XlsxExport.ColumnName(column));

    [Fact]
    public void A_column_a_table_does_not_show_is_written_and_hidden()
    {
        var (_, parts) = Export("outline/outline.soro");
        // 売上 shows 日付, 地域, 担当, 商品, 金額: 原価 (F) and 月 (G) are in the sheet, for the formulas, and hidden.
        var sheet = Sheet(parts, "売上").ToString();
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(sheet, "<col [^>]*hidden=\"1\"").Count);
        Assert.Matches("<col min=\"6\" max=\"6\"[^>]*hidden=\"1\"", sheet);
        Assert.DoesNotMatch("<col min=\"5\" max=\"5\"[^>]*hidden=\"1\"", sheet);
    }
}
