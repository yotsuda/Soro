namespace Soro.Tests;

/// <summary>
/// What a second look at the grammar of 2026-12-27 found (DESIGN.md §11.507): a number turned into another unit comes
/// out even where it is even, two units of one kind are told how to be one, a line goes on only where a bracket is
/// open and no text is, and a pivot changed from the preview finds a `col` written over several lines.
/// </summary>
public class SecondLookAtTheGrammarTests
{
    const string Units = "unit 円\nunit 個\nunit ダース = 12個\nunit 人日\nunit 人月 = 20人日\nunit 人年 = 12人月\n";

    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}"));

    static string V(Workbook wb, string name) => wb.Values.First(v => v.Name == name).Value is var v && v is ErrorValue e ? e.Code + ": " + e.Message : wb.Format(v);

    [Fact]
    public void A_number_turned_into_another_unit_is_multiplied_first_and_divided_once()
    {
        // (What a unit under the line is so many of was divided out beforehand: one over 3600, over 12, is no decimal, and
        // 36km/h in m/s was shown as 10 m/s and was not 10m/s.)
        var wb = new Workbook(Units
            + "check (36km/h in m/s) = 10m/s\ncheck (1200g/min in g/s) = 20g/s\ncheck (1200円/ダース in 円/個) = 100円/個\n"
            + "check (240万円/人年 in 円/人日) = 10000円/人日\ncheck (90min in h) = 1.5h\ncheck (720人日 in 人年) = 3人年\ncheck (5cm in mm) = 50mm\n"
            + "check ceil(1300円/ダース, 1円/個) = 1308円/ダース\ncheck (1Gm3 in Mm3) = 1000000000Mm3\n", TestDirs.New());
        Assert.Equal("", Said(wb));
    }

    [Fact]
    public void A_unit_too_many_of_another_for_a_number_is_said_and_ends_nothing()
    {
        var wb = new Workbook("value v = 1Gm4 in m4\nvalue w = 1m4 in Gm4\n", TestDirs.New());
        Assert.Contains("SR304", V(wb, "v"));
        Assert.Contains("too large", V(wb, "v"));
        var said = new Workbook("unit c\nunit b = 100000000000000000000c\nunit a = 100000000000000000000b\nvalue v = 1a in c\n", TestDirs.New());
        Assert.Contains("SR304", Said(said));
    }

    [Fact]
    public void Two_units_of_one_kind_are_told_how_to_be_one()
    {
        var wb = new Workbook(Units + "value a = 1人年 + 6人月\nvalue b = 1m = 100cm\nvalue c = 3人月 > 60人日\nvalue d = 1円 + 1個\nvalue e = (1人年 in 人月) + 6人月\n", TestDirs.New());
        Assert.Contains("of one kind, and one is turned into the other's unit with `in` (`1人年 in 人月`)", V(wb, "a"));
        Assert.Contains("(`1m in cm`)", V(wb, "b"));
        Assert.Contains("(`3人月 in 人日`)", V(wb, "c"));
        // (Of two kinds: nothing turns one into the other.)
        Assert.DoesNotContain("of one kind", V(wb, "d"));
        Assert.Equal("18 人月", V(wb, "e"));
    }

    [Fact]
    public void A_cell_left_out_is_not_there_for_a_weighted_average_either()
    {
        // (`avg(単価)` left the cell out and `avg(単価 weight 数量)` said that a value is empty: fill it in.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "k,単価,数量\na,100,1\nb,999,3\nc,200,1\n");
        var wb = new Workbook("table t from \"t.csv\"\n  key k\n  exclude 単価 where k = \"b\" \"入力の誤り\"\nvalue 平均 = avg(t.単価)\nvalue 加重 = avg(t.単価 weight t.数量)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("150", V(wb, "平均"));
        Assert.Equal("150", V(wb, "加重"));
    }

    [Fact]
    public void A_line_goes_on_where_a_bracket_is_open_and_no_text_is()
    {
        const string Table = "table t\n  key k\n  col a : int\n  - x, 1\n  - y, 2\n";
        // A line that ends within a text is not gone on with: its quote was closed by the next line's, read as one that
        // opens, and f("a,` over `b") was f("a, b") without a word.
        var text = new Workbook("value q = len(\"a,\n  b\")\n" + Table, TestDirs.New());
        Assert.Contains("a text is not closed", Said(text));
        // The bracket that closes, set under the line that opened it as other languages set it, is no line of its own:
        // said with where it goes, at the margin and under a table.
        var closing = new Workbook("value v = sum(\n  t.a\n)\n" + Table + "  col b = if(\n    a > 1, \"big\",\n    \"small\"\n  )\n", TestDirs.New());
        Assert.Equal(2, closing.Diagnostics.Count(d => d.Message.Contains("')' begins no line: a line that goes on from one with a bracket open is further in than that line")));
        var deeper = new Workbook("value v = sum(\n  t.a\n  )\n" + Table + "  col b = if(\n    a > 1, \"big\",\n    \"small\"\n    )\n", TestDirs.New());
        Assert.Equal("", Said(deeper));
        Assert.Equal("3", V(deeper, "v"));
    }

    [Fact]
    public void A_pivot_changed_from_the_preview_finds_a_column_written_over_several_lines()
    {
        // (Found by its first line alone, `col 率 = if(`, it was no formula: the rows changed, a second column was added
        // for what the pivot calculates, and the lines it went on over stayed behind.)
        const string Head = "table t\n  key k\n  col g : text\n  col h : text\n  col v : int\n  - x, a, p, 1\n  - y, b, q, 2\n\npivot p from t\n  rows g\n";
        static string Changed(string book)
        {
            var wb = new Workbook(book, TestDirs.New());
            Assert.Equal("", Said(wb));
            var edit = PivotEditor.Set(wb, book, "p", ["h"], null, null, null);
            Assert.True(edit.Ok, edit.Message);
            var lines = book.Split('\n').ToList();
            lines.RemoveRange(edit.StartLine, edit.EndLine - edit.StartLine);
            lines.InsertRange(edit.StartLine, edit.Text.TrimEnd('\n').Split('\n'));
            Assert.Equal("", Said(new Workbook(string.Join("\n", lines), TestDirs.New())));
            return string.Join("\n", lines);
        }
        // The same book as when the column stands on one line.
        Assert.Equal(Changed(Head + "  col 計 = sum(v)\n"), Changed(Head + "  col 計 = sum(\n      v)\n"));
        Assert.Equal(Changed(Head + "  col 率 = if(sum(v) > 1, 1, 0)\n"), Changed(Head + "  col 率 = if(\n      sum(v) > 1, 1,\n      0)\n"));
    }
}
