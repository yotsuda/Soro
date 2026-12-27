using System.IO.Compression;
using System.Security;
using System.Text;

namespace Soro.Tests;

/// <summary>
/// A workbook of Excel read as a folder of its sheets, each sheet a table whose rows are named by their rows of the sheet
/// (DESIGN.md §11.228).
/// </summary>
public class SheetsTests
{
    // A workbook written as Excel writes one: its sheets, each as rows of cells (`B3` and what it holds: a text is a
    // shared string, `=…|v` a formula with its value, `=…` one without, `#…` an error, `n:STYLE` a number of a style).
    // Styles: 0 plain, 1 a date (14), 2 a date and time (22), 3 a percentage (10), 4 a length of time ([h]:mm:ss), 5 yyyy/m/d.
    static void Xlsx(string path, params (string Name, (string Cell, string Value)[] Cells)[] sheets)
    {
        var strings = new List<string>();
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        void Entry(string name, string text)
        {
            using var to = zip.CreateEntry(name).Open();
            to.Write(Encoding.UTF8.GetBytes(text));
        }
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var book = new StringBuilder($"<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook xmlns=\"{main}\" xmlns:r=\"{rel}\"><sheets>");
        var rels = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        for (int i = 0; i < sheets.Length; i++)
        {
            book.Append($"<sheet name=\"{SecurityElement.Escape(sheets[i].Name)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>");
            rels.Append($"<Relationship Id=\"rId{i + 1}\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet{i + 1}.xml\"/>");
            var sheet = new StringBuilder($"<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"{main}\"><sheetData>");
            foreach (var row in sheets[i].Cells.GroupBy(c => Sheets.ReadCell(c.Cell)!.Value.Row).OrderBy(g => g.Key))
            {
                sheet.Append($"<row r=\"{row.Key}\">");
                foreach (var (cell, value) in row)
                {
                    if (value.StartsWith('=') && value.Split('|') is [var f, var v]) sheet.Append($"<c r=\"{cell}\"><f>{SecurityElement.Escape(f[1..])}</f><v>{v}</v></c>");
                    else if (value.StartsWith('=')) sheet.Append($"<c r=\"{cell}\"><f>{SecurityElement.Escape(value[1..])}</f></c>");
                    else if (value.StartsWith('#')) sheet.Append($"<c r=\"{cell}\" t=\"e\"><v>{value}</v></c>");
                    else if (value.StartsWith("n:") && value[2..].Split(':') is [var style, var number]) sheet.Append($"<c r=\"{cell}\" s=\"{style}\"><v>{number}</v></c>");
                    else if (double.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out _)) sheet.Append($"<c r=\"{cell}\"><v>{value}</v></c>");
                    else
                    {
                        strings.Add(value);
                        sheet.Append($"<c r=\"{cell}\" t=\"s\"><v>{strings.Count - 1}</v></c>");
                    }
                }
                sheet.Append("</row>");
            }
            Entry($"xl/worksheets/sheet{i + 1}.xml", sheet.Append("</sheetData></worksheet>").ToString());
        }
        Entry("xl/workbook.xml", book.Append("</sheets></workbook>").ToString());
        Entry("xl/_rels/workbook.xml.rels", rels.Append("</Relationships>").ToString());
        // (A shared string with the reading of its kanji, which is not of the text.)
        Entry("xl/sharedStrings.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><sst xmlns=\"{main}\">"
            + string.Concat(strings.Select(s => $"<si><t xml:space=\"preserve\">{SecurityElement.Escape(s)}</t><rPh sb=\"0\" eb=\"1\"><t>ヨミ</t></rPh></si>")) + "</sst>");
        Entry("xl/styles.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><styleSheet xmlns=\"{main}\"><numFmts count=\"2\"><numFmt numFmtId=\"164\" formatCode=\"[h]:mm:ss\"/><numFmt numFmtId=\"165\" formatCode=\"yyyy/m/d;@\"/></numFmts>"
            + "<cellXfs count=\"6\"><xf numFmtId=\"0\"/><xf numFmtId=\"14\"/><xf numFmtId=\"22\"/><xf numFmtId=\"10\"/><xf numFmtId=\"164\"/><xf numFmtId=\"165\"/></cellXfs></styleSheet>");
    }

    static string Errors(Workbook wb) => string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => $"{d.Code}: {d.Message}"));

    static List<string> Column(Workbook wb, string table, string column)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Shown(t, r, t.Find(column)!))];
    }

    static string Value(Workbook wb, string name) => wb.Shown(wb.Values.First(v => v.Name == name).Value, name);

    // A sheet as a teacher's: a title over the table, a row left empty, a line break in a cell.
    static readonly (string, string)[] Report =
    [
        ("A1", "物理実験 第3回"),
        ("B3", "学籍番号"), ("C3", "氏名"), ("D3", "長さ"), ("E3", "提出日"),
        ("B4", "1001"), ("C4", "青木"), ("D4", "12.5"), ("E4", "n:1:46387"),
        ("B5", "1002"), ("C5", "井上\n(再提出)"), ("D5", "=D4*2|25"), ("E5", "n:5:46388"),
        ("B7", "1003"), ("C7", "上田"), ("D7", "0.30000000000000004"), ("E7", "n:1:46389"),
    ];

    // (Soro-Lab r136, DESIGN.md §11.521: said as the line of the CSV made of the sheet, "line 4" of the row the book names 課題2:7.)
    [Fact]
    public void A_sheet_looked_at_says_a_cell_by_its_row_of_the_sheet()
    {
        var dir = TestDirs.New();
        Xlsx(Path.Combine(dir, "成績.xlsx"), ("課題2", [.. Report.Skip(1).Where(c => c.Item1 != "E7")]));
        var said = Inspector.Describe(Path.Combine(dir, "成績.xlsx"));
        Assert.True(said.Contains("提出日: date, 1 empty (row 7)"), said);
    }

    [Fact]
    public void A_sheet_is_a_table_from_its_first_row_that_holds_anything_and_its_rows_are_named_by_the_rows_of_the_sheet()
    {
        var dir = TestDirs.New();
        Xlsx(Path.Combine(dir, "成績.xlsx"), ("課題1", [("A1", "x")]), ("課題2", [.. Report.Skip(1)]));
        var wb = new Workbook("table t from \"成績.xlsx/課題2\"\n  col f = file()\n  col l = line()\nvalue total = sum(t.長さ)\n", dir);
        Assert.Equal("", Errors(wb));
        var t = wb.FindTable("t")!;
        Assert.Equal(3, t.RowCount);
        Assert.Equal(["青木", "井上\n(再提出)", "上田"], Column(wb, "t", "氏名"));
        // (A formula is the value Excel calculated; a number as Excel keeps it, to 15 digits.)
        Assert.Equal("37.8", Value(wb, "total"));
        Assert.Equal(["2026-12-31", "2027-01-01", "2027-01-02"], Column(wb, "t", "提出日"));
        Assert.Equal(["課題2", "課題2", "課題2"], Column(wb, "t", "f"));
        // The rows of the sheet, past the cell that holds a line break and the row left empty.
        Assert.Equal(["4", "5", "7"], Column(wb, "t", "l"));
        // (By as much of its path as tells it from the other files the book reads, as a file of a zip is.)
        Assert.Equal(["課題2:4", "課題2:5", "課題2:7"],Enumerable.Range(0, 3).Select(r => wb.PlaceName(t, r)));
        // A place names its row.
        var marked = new Workbook("table t from \"成績.xlsx/課題2\"\nmark at \"課題2:7\"\n", dir);
        Assert.DoesNotContain(marked.Diagnostics, d => d.Severity != Severity.Info);
        Assert.Equal([7 - 3 + 1 + 1], marked.MarkedAtMargin().Select(m => m.Line));
    }

    [Fact]
    public void Range_says_which_cells_are_read_past_a_title_and_a_total()
    {
        var dir = TestDirs.New();
        Xlsx(Path.Combine(dir, "成績.xlsx"), ("課題", [.. Report, ("C9", "合計"), ("D9", "=SUM(D4:D7)|37.8")]));
        // Without it, the title would be the line of names: it is said, with where the table may start.
        var whole = new Workbook("table t from \"成績.xlsx/課題\"\n", dir);
        Assert.Contains(whole.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("`range B3:E7`"));
        var wb = new Workbook("table t from \"成績.xlsx/課題\"\n  range B3:E7\n  col l = line()\nvalue total = sum(t.長さ)\n", dir);
        Assert.Equal("", Errors(wb));
        Assert.Equal("37.8", Value(wb, "total"));
        Assert.Equal(["4", "5", "7"], Column(wb, "t", "l"));
        var open = new Workbook("table t from \"成績.xlsx/課題\"\n  range B3\n", dir);
        Assert.Equal(4, open.FindTable("t")!.RowCount);
    }

    [Fact]
    public void Cells_are_as_Excel_shows_them()
    {
        var dir = TestDirs.New();
        Xlsx(Path.Combine(dir, "b.xlsx"), ("s", [
            ("A1", "at"), ("B1", "rate"), ("C1", "took"), ("D1", "bad"), ("E1", "todo"), ("G1", "far"),
            ("A2", "n:2:46387.5"), ("B2", "n:3:0.125"), ("C2", "n:4:1.0625"), ("D2", "#DIV/0!"), ("E2", "=A2+1"), ("G2", "x"),
        ]));
        var wb = new Workbook("table t from \"b.xlsx\"\n", dir);
        var t = wb.FindTable("t")!;
        Assert.Equal("", Errors(wb));
        Assert.Equal(["at", "rate", "took", "bad", "todo", "F", "far"], t.Columns.Select(c => c.Name));
        string[] cells = [.. t.Columns.Select(c => wb.Shown(t, 0, c))];
        Assert.Equal("2026-12-31 12:00", cells[0][..16]);
        Assert.Equal("12.5%", cells[1]);
        Assert.Equal("#DIV/0!", cells[3]);
        Assert.Equal("=A2+1", cells[4]);
        Assert.Equal("1d 01:30:00", Sheets.Laid(t.Files[0]) is { } laid ? File.ReadAllLines(t.Files[0])[1].Split(',')[2] : "");
    }

    [Fact]
    public void A_workbook_of_many_sheets_is_read_by_a_sheet_s_name_and_says_its_sheets_when_none_is_named()
    {
        var dir = TestDirs.New();
        foreach (var student in new[] { "s1", "s2" })
        {
            Directory.CreateDirectory(Path.Combine(dir, student));
            Xlsx(Path.Combine(dir, student, "成績.xlsx"), ("課題1", [("A1", "n"), ("A2", student == "s1" ? "1" : "2")]), ("課題2", [("A1", "m")]));
        }
        // What Excel writes beside a workbook it has open is no workbook.
        File.WriteAllText(Path.Combine(dir, "s1", "~$成績.xlsx"), "owner");
        var wb = new Workbook("table t from \"*/成績.xlsx/課題1\"\n  col who = folder(2)\nvalue total = sum(t.n)\n", dir);
        Assert.Equal("", Errors(wb));
        Assert.Equal("3", Value(wb, "total"));
        Assert.Equal(["s1", "s2"], Column(wb, "t", "who"));
        var none = new Workbook("table t from \"s1/成績.xlsx\"\n", dir);
        Assert.Contains(none.Diagnostics, d => d.Message.Contains("課題1, 課題2"));
        var wrong = new Workbook("table t from \"s1/成績.xlsx/課題3\"\n", dir);
        Assert.Contains(wrong.Diagnostics, d => d.Message.Contains("no sheet '課題3'"));
    }

    [Fact]
    public void A_book_made_from_the_one_before_reads_a_sheet_as_a_book_opened_anew()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "成績.xlsx");
        Xlsx(path, ("課題", [.. Report, ("C9", "合計"), ("D9", "=SUM(D4:D7)|37.8")]));
        var sources = new BookSources();
        string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code}: {d.Message}"))
            + "|" + (wb.FindTable("t") is { } t ? string.Join(";", Enumerable.Range(0, t.RowCount).Select(r => wb.PlaceName(t, r) + "=" + string.Join(",", t.Columns.Select(c => wb.Shown(t, r, c)))))  : "")
            + "|" + string.Join(",", wb.Values.Select(v => wb.Shown(v.Value, v.Name)));
        Workbook? last = null;
        foreach (var book in new[]
        {
            "table t from \"成績.xlsx/課題\"\n  range B3:E7\n  col l = line()\nvalue total = sum(t.長さ)\n",
            "table t from \"成績.xlsx/課題\"\n  range B3:E5\n  col l = line()\nvalue total = sum(t.長さ)\n",
            "table t from \"成績.xlsx/課題\"\n  col l = line()\nvalue total = sum(t.長さ)\n",
            "table t from \"成績.xlsx/課題\"\n  range B3\n  col l = line()\nvalue total = sum(t.長さ)\n",
        })
        {
            last = new Workbook(book, dir, sources, default, last);
            Assert.Equal(Said(new Workbook(book, dir, new BookSources())), Said(last));
        }
        // The workbook written again: what is read of it is too.
        File.Delete(path);
        Xlsx(path, ("課題", [("B3", "長さ"), ("B4", "1"), ("B5", "2")]));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        last = new Workbook("table t from \"成績.xlsx/課題\"\n  range B3\nvalue total = sum(t.長さ)\n", dir, sources, default, last);
        Assert.Equal("3", Value(last, "total"));
    }

    [Theory]
    [InlineData("D3*2", 1, 0, "D4*2")]
    [InlineData("$D$3*D3+D$3+$D3", 2, 1, "$D$3*E5+E$3+$D5")]
    [InlineData("SUM(B2:B9)&\"A1\"", 1, 0, "SUM(B3:B10)&\"A1\"")]
    [InlineData("LOG10(A1)+'シート 2'!B2", 0, 1, "LOG10(B1)+'シート 2'!C2")]
    [InlineData("A1", -1, 0, "#REF!")]
    public void A_formula_filled_down_or_across_has_its_references_moved(string formula, int rows, int columns, string moved) =>
        Assert.Equal(moved, Sheets.Moved(formula, rows, columns));

    [Fact]
    public void Formula_says_which_cells_were_calculated_and_how_filled_down_ones_too()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "b.xlsx");
        Xlsx(path, ("s", [("A1", "x"), ("B1", "y"), ("A2", "1"), ("B2", "=A2*2|2"), ("A3", "2"), ("B3", "4"), ("A4", "3"), ("B4", "=A4*2|6")]));
        // (The third row's formula as Excel keeps one filled down: shared, written once.)
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            var entry = zip.GetEntry("xl/worksheets/sheet1.xml")!;
            string xml;
            using (var read = new StreamReader(entry.Open())) xml = read.ReadToEnd();
            xml = xml.Replace("<c r=\"B2\"><f>A2*2</f>", "<c r=\"B2\"><f t=\"shared\" ref=\"B2:B4\" si=\"0\">A2*2</f>")
                .Replace("<c r=\"B4\"><f>A4*2</f>", "<c r=\"B4\"><f t=\"shared\" si=\"0\"/>");
            entry.Delete();
            using var write = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open());
            write.Write(xml);
        }
        var wb = new Workbook("table t from \"b.xlsx\"\n  col f = formula(y)\n  col typed = formula(y) is empty\nvalue typedCount = count(t where typed)\n", dir);
        Assert.Equal("", Errors(wb));
        Assert.Equal(["=A2*2", "", "=A4*2"], Column(wb, "t", "f"));
        Assert.Equal("1", Value(wb, "typedCount"));
        // Of a table that reads no sheet, it is said.
        File.WriteAllText(Path.Combine(dir, "c.csv"), "y\n1\n");
        var csv = new Workbook("table t from \"c.csv\"\n  col f = formula(y)\n", dir);
        Assert.Contains(csv.Diagnostics, d => d.Message.Contains("sheet of Excel"));
    }

    [Fact]
    public void A_sheet_is_not_written_to()
    {
        var dir = TestDirs.New();
        Xlsx(Path.Combine(dir, "b.xlsx"), ("s", [("A1", "id"), ("B1", "n"), ("A2", "a"), ("B2", "1")]));
        var wb = new Workbook("table t from \"b.xlsx\"\n  key id\n", dir);
        Assert.Equal("", Errors(wb));
        var (written, said) = RowEditor.Apply("table t from \"b.xlsx\"\n  key id\n", dir, "t", [new RowOp("set", "a", "n", "2")]);
        Assert.False(written);
        Assert.Contains("b.xlsx", said);
    }
}
