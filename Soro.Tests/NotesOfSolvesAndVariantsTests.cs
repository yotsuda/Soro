namespace Soro.Tests;

/// <summary>
/// `note "…"` under a solve, a scenario and a test, as under a table: what it is for, said where the thing is said.
/// DESIGN.md §11.497.
/// </summary>
public class NotesOfSolvesAndVariantsTests
{
    const string Plan = """
        unit 円
        value 単価 = 100円
        value 数量 = 3
        value 売上 = 単価 * 数量
        check 売上 >= 200円

        solve 値付け
          note "原価割れを避ける最低の単価"
          vary 単価
          subject to 売上 >= 500円
        scenario 値下げ "一割引"
          note "年末の販促の案"
          given 単価 = 90円
        test 赤字
          note "単価が半分でも検算が通ること"
          given 単価 = 50円
          expect 売上 >= 200円

        """;

    [Fact]
    public void A_note_is_read_under_each_and_said_where_the_thing_is_said()
    {
        var wb = new Workbook(Plan, TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code.StartsWith("SR1", StringComparison.Ordinal));
        Assert.Equal("原価割れを避ける最低の単価", wb.Decl.Solves[0].Note);
        Assert.Equal("年末の販促の案", wb.Decl.Scenarios[0].Note);
        Assert.Equal("単価が半分でも検算が通ること", wb.Decl.Tests[0].Note);

        string report = TextReport.Render(wb);
        // The solve with its note under its line; the scenarios' under their table; a test's where it does not pass.
        Assert.Contains("solve 値付け: vary 単価", report);
        Assert.Contains("  (原価割れを避ける最低の単価)", report);
        Assert.Contains("  一割引: 年末の販促の案", report);
        Assert.Contains("✗ 赤字", report);
        Assert.Contains("      (単価が半分でも検算が通ること)", report);

        // The preview: the solve's with it, the scenarios' over their tab.
        var model = BookModel.Build(wb);
        Assert.Equal("原価割れを避ける最低の単価", Assert.Single(model.Solves!).Note);
        Assert.Equal("一割引: 年末の販促の案", model.Tables.First(t => t.Name == Variants.Table).Note);
    }

    [Fact]
    public void A_test_that_passes_says_no_note_and_a_note_not_in_quotes_is_said()
    {
        var wb = new Workbook(Plan.Replace("given 単価 = 50円", "given 単価 = 80円"), TestDirs.New());
        Assert.DoesNotContain("単価が半分でも", TextReport.Render(wb));
        var bare = new Workbook(Plan.Replace("note \"年末の販促の案\"", "note 年末の販促の案"), TestDirs.New());
        Assert.Contains(bare.Diagnostics, d => d.Message.Contains("write what it says in quotes: note \"年末の販促の案\""));
        var unknown = new Workbook(Plan.Replace("  vary 単価", "  limit 単価"), TestDirs.New());
        Assert.Contains(unknown.Diagnostics, d => d.Message.Contains("unknown keyword 'limit' under solve (vary, maximize, minimize, subject to, note)"));
    }
}
