namespace Soro.Tests;

/// <summary>
/// `{{ solve 配分 }}`: how a solve of the book stands with the values the book has, as a claim of the page: what it makes
/// large or small and a ✓ where its conditions hold, a ✗ and the first that does not where one does not. DESIGN.md §11.496.
/// </summary>
public class SolveQuotedTests
{
    const string Plan = """
        unit 人日
        unit 円
        value 設計工数 = 10人日
        value 実装工数 = 20人日
        value 試験工数 = 5人日
        value 総費用 = 設計工数 * 10万円/人日 + 実装工数 * 8万円/人日 + 試験工数 * 6万円/人日
        value 利益 = 設計工数 * 3万円/人日 + 実装工数 * 5万円/人日 + 試験工数 * 2万円/人日

        solve 配分
          vary 設計工数, 実装工数, 試験工数
          maximize 利益
          subject to 総費用 <= 450万円
          subject to 試験工数 >= 実装工数 * 0.3
          subject to 設計工数 >= 10人日
          subject to 実装工数 <= 30人日
        solve 収まる
          vary 設計工数
          subject to 総費用 <= 450万円

        """;

    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}"));

    [Fact]
    public void A_solve_whose_conditions_hold_is_what_it_came_to_and_a_sign_and_one_that_does_not_the_first_that_fails()
    {
        var dir = TestDirs.New();
        // As written: 試験 5 人日 is under three tenths of 実装's 20.
        var before = new Workbook(Plan + "page 報告\n  配分は {{ solve 配分 }}。費用は {{ solve 収まる }}。\n", dir);
        Assert.StartsWith("配分は ✗ (", before.Embed("配分は {{ solve 配分 }}"));
        // (The two sides as they stand, with the sign that is so of them; `<` as Markdown shows one.)
        Assert.Equal("✗ (5 人日 \\< 6 人日)", before.Embed("{{ solve 配分 }}").Trim());
        Assert.Equal("✓", before.Embed("{{ solve 収まる }}").Trim());
        // (Written out for a reader, a claim that holds is the sentence alone: no sign.)
        Assert.Equal("配分は ✗ (5 人日 \\< 6 人日)。費用は。", CsvExport.Page(before, before.Decl.Pages[0]).Trim());
        var told = Assert.Single(before.QuoteFindings(), d => d.Code == "SR264");
        Assert.Equal("a text claims what does not hold: {{ solve 配分 }}: `試験工数 >= 実装工数 * 0.3` is not so: 5 人日 < 6 人日", told.Message);
        Assert.DoesNotContain(before.Diagnostics, d => d.Severity == Severity.Error);

        // With the values a solver found, it holds, and says what it makes as large as it can be.
        var found = Solver.Solve(Plan, dir, "配分");
        Assert.Equal("optimal", found.Status);
        var solved = new Workbook(found.Text!, dir);
        Assert.Equal("", Said(solved));
        Assert.Equal($"配分は {solved.Format(solved.Values.First(v => v.Name == "利益").Value).Trim()} ✓", solved.Embed("配分は {{ solve 配分 }}").Trim());
    }

    [Fact]
    public void It_is_asked_as_it_is_quoted_and_a_name_no_solve_has_is_said()
    {
        var wb = new Workbook(Plan, TestDirs.New());
        string asked = wb.Query("solve 配分");
        Assert.Contains("=> ✗ (", asked);
        Assert.Contains("maximize 利益: ", asked);
        Assert.Contains("✓ 総費用 <= 450万円: ", asked);
        Assert.Contains("✗ 試験工数 >= 実装工数 * 0.3: ", asked);
        Assert.Contains("the book has no solve named '配文'", wb.Embed("{{ solve 配文 }}"));
        Assert.Contains("配分", wb.Embed("{{ solve 配文 }}"));
        Assert.Contains("the book has no solve named '配文'", wb.Query("solve 配文"));
        // A solve that cannot be solved as it is written says so, where it is quoted.
        var none = new Workbook("value a = 1\nsolve 空\n  vary a\n", TestDirs.New());
        Assert.Contains("solve 空: it asks for nothing", none.Embed("{{ solve 空 }}"));
    }

    [Fact]
    public void A_table_called_solve_is_asked_of_as_any_table()
    {
        var wb = new Workbook("table solve\n  key k\n  col n\n  - a, 1\n  - b, 2\n", TestDirs.New());
        Assert.Contains("2", wb.Query("solve where n > 1"));
        Assert.DoesNotContain("no solve named", wb.Embed("{{ sum(solve.n) }}"));
    }
}
