namespace Soro.Tests;

/// <summary>
/// `col 長さ from "長さ(cm)" : cm`: a column the file names in a way a formula cannot write (a unit in its name, a
/// blank, a digit first), by a name the book gives it. DESIGN.md §11.185.
/// </summary>
public class NamedFromFileTests
{
    const string Pendulum = "長さ(cm),1回目(s),2回目(s),3回目(s)\n20,9.00,8.96,9.04\n70,16.74,15.13,16.74\n90,19.17,18.96,\n";

    static (Workbook Book, string Dir) Open(string book, string csv = Pendulum)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "振り子.csv"), csv);
        return (new Workbook(book, dir), dir);
    }

    static string[] Cells(Workbook wb, string table, string column) =>
        wb.Tables.First(t => t.Name == table) is var t ? [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find(column)!)))] : [];

    [Fact]
    public void A_column_of_the_file_is_named_by_the_book_and_typed_and_calculated_with_as_any_other()
    {
        var (wb, _) = Open("""
            table 振り子 from 振り子.csv
              key 長さ
              col 長さ from "長さ(cm)" : cm
              col t1 from "1回目(s)"
              col t2 from "2回目(s)"
              col t3 from "3回目(s)"
              col L = 長さ / 100cm * 1m
              col 平均 = (t1 + t2 + (t3 ?? t1)) / 3
            check 振り子[70cm].t2 = 15.13

            """);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.Tables.First(x => x.Name == "振り子");
        // The first line of the file is its names still: three rows, and numbers (not texts, as with `names` and `where line() > 1`).
        Assert.Equal(3, t.RowCount);
        Assert.Equal(["長さ", "t1", "t2", "t3", "L", "平均"], t.Columns.Select(c => c.Name));
        Assert.Equal(["20 cm", "70 cm", "90 cm"], Cells(wb, "振り子", "長さ"));
        Assert.Equal(["0.2 m", "0.7 m", "0.9 m"], Cells(wb, "振り子", "L"));
        Assert.Equal("9", Cells(wb, "振り子", "平均")[0]);
        Assert.Equal("", Cells(wb, "振り子", "t3")[2]);
    }

    [Theory]
    [InlineData("  col 長さ from \"長さ(m)\"\n", "SR205", "reads no column written \"長さ(m)\"")]
    [InlineData("  col t1 from \"長さ(cm)\"\n  col t1b from \"長さ(cm)\"\n", "SR110", "is named twice")]
    [InlineData("  col x from \"1回目(s)\" = 1\n", "SR110", "read from the file or calculated, not both")]
    [InlineData("  col x from 1回目\n", "SR110", "col NAME from \"THE NAME IN THE FILE\"")]
    [InlineData("  names a, b, c, d\n  col x from \"1回目(s)\"\n", "SR110", "`names` names every column")]
    [InlineData("  key 長さ(cm)\n", "SR110", "col NAME from \"長さ(cm)\"")]
    [InlineData("  col L = 長さ(cm) / 100\n", "SR216", "col 長さ from \"長さ(cm)\"")]
    public void What_cannot_be_is_said_with_what_to_write(string lines, string code, string says)
    {
        var (wb, _) = Open("table 振り子 from 振り子.csv\n" + lines);
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Message.Contains(says));
    }

    [Fact]
    public void It_is_of_a_table_that_reads_a_file()
    {
        var (wb, _) = Open("table 振り子 from 振り子.csv\n\npivot p from 振り子\n  rows 長さ\n  col x from \"1回目(s)\"\n");
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("stands under `table NAME from FILE`"));
    }

    [Fact]
    public void A_name_the_file_has_for_another_column_is_refused()
    {
        var (wb, _) = Open("table t from 振り子.csv\n  col b from \"a b\"\n", "a b,b\n1,2\n");
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR223" && d.Message.Contains("is a column of the file already"));
    }

    [Fact]
    public void A_cell_of_it_is_changed_in_the_file_by_the_name_the_book_gives()
    {
        var (wb, dir) = Open("table 振り子 from 振り子.csv\n  key 長さ\n  col 長さ from \"長さ(cm)\" : cm\n  col t3 from \"3回目(s)\"\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        string path = Path.Combine(dir, "b.soro");
        File.WriteAllText(path, "table 振り子 from 振り子.csv\n  key 長さ\n  col 長さ from \"長さ(cm)\" : cm\n  col t3 from \"3回目(s)\"\n");
        var (ok, message) = RowEditor.Apply(path, "振り子", [new RowOp("set", "90", "t3", "19.05")], null);
        Assert.True(ok, message);
        string[] lines = File.ReadAllLines(Path.Combine(dir, "振り子.csv"));
        Assert.Equal("長さ(cm),1回目(s),2回目(s),3回目(s)", lines[0]);      // the file keeps its own names
        Assert.Equal("90,19.17,18.96,19.05", lines[3]);
    }

    [Fact]
    public void Inspecting_the_file_writes_the_lines_with_the_unit_its_names_say()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "振り子.csv"), Pendulum);
        File.WriteAllText(Path.Combine(dir, "検量線.csv"), "濃度 [mg/L],吸光度,unit price,金額(円)\n0,0.002,1,10\n0.5,0.101,2,20\n");
        string pendulum = Inspector.Describe(Path.Combine(dir, "振り子.csv"));
        Assert.Contains("Each is given a name under the table, `col NAME from \"…\"`", pendulum);
        Assert.Contains("  col 長さ from \"長さ(cm)\" : cm", pendulum);
        // (s alone is no unit of a column: the name is made, the type is left to say.)
        Assert.Contains("  col _1回目 from \"1回目(s)\" : <unit, or int / number>", pendulum);
        string curve = Inspector.Describe(Path.Combine(dir, "検量線.csv"));
        Assert.Contains("  col 濃度 from \"濃度 [mg/L]\" : mg/L", curve);
        Assert.Contains("  col unit_price from \"unit price\" : <unit, or int / number>", curve);
        Assert.Contains("  col 金額 from \"金額(円)\" : 円", curve);
    }

    [Theory]
    [InlineData("長さ(cm)", "長さ", "cm")]
    [InlineData("濃度（mg/L）", "濃度", "mg/L")]
    [InlineData("加速度 [m/s²]", "加速度", null)]
    [InlineData("1回目(s)", "_1回目", null)]
    [InlineData("金額(税込)", "金額", "税込")]          // written as a unit is: the start says it, the writer keeps it or not
    [InlineData("unit price", "unit_price", null)]
    [InlineData("a-b.c", "a_b_c", null)]
    [InlineData("(%)", "c", null)]
    public void The_name_made_of_a_name_of_the_file(string written, string name, string? unit) => Assert.Equal((name, unit), Inspector.NameOf(written));
}
