namespace Soro.Tests;

/// <summary>
/// The small things the trials of measurements found (Soro-Lab F0038, r44 and r45): a `warn` counted apart from the
/// checks, the picture of a chart taken out of the page taken away, every solve solved when none is named, a function
/// of another language said what to write instead and the functions there are said once, a mark that reads a column
/// that cannot be calculated not said again, a claim that holds written out without its ✓, the claims counted when
/// no page was asked for, the advice of no page for one who stops to ask, and several values asked at once.
/// </summary>
public class SmallThingsOfMeasuringTests
{
    [Fact]
    public void A_warn_is_counted_apart_from_the_checks()
    {
        var wb = new Workbook("value a = 1\ncheck a = 1\ncheck \"two\" a = 2\nwarn \"big\" a > 5\nwarn a < 5\n", TestDirs.New());
        var said = TextReport.Findings(wb);
        Assert.Contains("checks: 1 of 2 hold; warns: 1 of 2 hold", said);
        // (No warn: as it was.)
        Assert.Contains("checks: 1 of 1 hold\n", TextReport.Findings(new Workbook("value a = 1\ncheck a = 1\n", TestDirs.New())).ReplaceLineEndings("\n"));
    }

    const string Charted = """
        table t
          key 月
          col 月 : text
          col n : int
          - 1月, 3
          - 2月, 5

        chart 一つ目 from t
        chart 二つ目 from t

        page 報告
          ```md
          {{ 一つ目 }}

          {{ 二つ目 }}
          ```
        """;

    [Fact]
    public void The_picture_of_a_chart_the_page_quotes_no_more_is_taken_away()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "b.soro");
        TabExport.Painter painter = _ => ([1, 2, 3], "<svg/>");
        var first = TabExport.Write(new Workbook(Charted, dir), book, "報告", painter: painter);
        Assert.Null(first.Error);
        string folder = Path.ChangeExtension(first.Path!, null) + ".files";
        Assert.True(File.Exists(Path.Combine(folder, "二つ目.png")));
        // (A picture there that Soro did not write stays.)
        File.WriteAllText(Path.Combine(folder, "mine.png"), "mine");

        var second = TabExport.Write(new Workbook(Charted.Replace("\n  \n  {{ 二つ目 }}", "").Replace("\n\n  {{ 二つ目 }}", ""), dir), book, "報告", painter: painter);
        Assert.Null(second.Error);
        Assert.True(File.Exists(Path.Combine(folder, "一つ目.png")));
        Assert.False(File.Exists(Path.Combine(folder, "二つ目.png")));
        Assert.False(File.Exists(Path.Combine(folder, "二つ目.svg")));
        Assert.True(File.Exists(Path.Combine(folder, "mine.png")));

        // (No chart quoted at all, and nothing else there: the folder goes too.)
        File.Delete(Path.Combine(folder, "mine.png"));
        var third = TabExport.Write(new Workbook(Charted.Replace("{{ 一つ目 }}", "none").Replace("{{ 二つ目 }}", "none"), dir), book, "報告", painter: painter);
        Assert.Null(third.Error);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void Charts_to_attach_keep_their_lines_in_the_page_and_are_named_with_their_pictures()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "b.soro");
        TabExport.Painter painter = _ => ([1, 2, 3], "<svg/>");
        var written = TabExport.Write(new Workbook(Charted, dir), book, "報告", painter: painter, attachCharts: true);
        Assert.Null(written.Error);
        Assert.DoesNotContain("![", written.Markdown);
        Assert.Contains("**chart: 一つ目**", written.Markdown);
        Assert.Contains("**chart: 二つ目**", written.Markdown);
        string folder = Path.ChangeExtension(written.Path!, null) + ".files";
        Assert.Equal([("一つ目", Path.Combine(folder, "一つ目.png")), ("二つ目", Path.Combine(folder, "二つ目.png"))], written.Charts);
        Assert.True(File.Exists(Path.Combine(folder, "一つ目.png")));
        Assert.Equal(written.Markdown, File.ReadAllText(written.Path!));

        // (Of HTML or PDF, which draw the charts in the page, and of a table: said, nothing written.)
        Assert.NotNull(TabExport.Write(new Workbook(Charted, dir), book, "報告", Path.Combine(dir, "r.html"), painter: painter, attachCharts: true).Error);
        Assert.False(File.Exists(Path.Combine(dir, "r.html")));
        Assert.NotNull(TabExport.Write(new Workbook(Charted, dir), book, "t", painter: painter, attachCharts: true).Error);
    }

    const string TwoSolves = "value a = 1\nvalue b = 1\n\nsolve s1\n  vary a\n  subject to a * 3 = 6\n\nsolve s2\n  vary b\n  subject to b + a = 10\n";

    [Fact]
    public void A_book_of_two_solves_asked_without_a_name_solves_both_in_turn()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "s.soro");
        File.WriteAllText(book, TwoSolves);
        var (result, report) = Solver.SolveFile(book);
        Assert.True(result.Solved, report);
        Assert.Contains("The book has 2 solves", report);
        // (The second on the book as the first left it: a is 2, so b is 8.)
        string written = File.ReadAllText(book);
        Assert.Contains("value a = 2", written);
        Assert.Contains("value b = 8", written);
        Assert.Contains("The book is written with these values.", report);

        // (Two that vary one value: refused, the names said.)
        File.WriteAllText(book, TwoSolves.Replace("vary b", "vary a"));
        var (shared, said) = Solver.SolveFile(book);
        Assert.Equal("wrong", shared.Status);
        Assert.Contains("both vary a", said);
        Assert.Contains("value b = 1", File.ReadAllText(book));
    }

    [Fact]
    public void A_later_solve_that_undoes_an_earlier_one_is_said()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "s.soro");
        // (s2 varies b, and s1's condition reads b: what s1 found does not hold after s2.)
        File.WriteAllText(book, "value a = 1\nvalue b = 1\n\nsolve s1\n  vary a\n  subject to a + b = 4\n\nsolve s2\n  vary b\n  subject to b * 2 = 10\n");
        var (_, report) = Solver.SolveFile(book, write: false);
        Assert.Contains("! solve s1 does not hold any more", report);
        Assert.Contains("Not written (asked to show only)", report);
    }

    [Theory]
    [InlineData("power(2, 3)", "a power is written a ^ b")]
    [InlineData("log(100)", "log10(x)")]
    [InlineData("average(1, 2)", "avg(")]
    [InlineData("countif(1)", "count(TABLE where CONDITION)")]
    [InlineData("slope(1, 2)", "fit NAME from TABLE")]
    [InlineData("sqtr(4)", "did you mean sqrt?")]
    public void A_function_that_is_not_one_says_what_to_write(string formula, string says)
    {
        var wb = new Workbook($"value x = {formula}\n", TestDirs.New());
        var finding = Assert.Single(wb.Diagnostics, d => d.Code == "SR216");
        Assert.Contains(says, finding.Message);
    }

    [Fact]
    public void The_functions_there_are_are_said_once_in_an_answer()
    {
        var wb = new Workbook("value x = sqx(1)\nvalue y = sqx(2)\nvalue z = sqx(3)\n", TestDirs.New());
        var said = TextReport.Findings(wb);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(said, "functions: if, round"));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(said, @"\(functions: as above\)"));
        // (Of another language's function: what to write, and no fix to a name near it, `lower` for `power`.)
        var power = Assert.Single(new Workbook("value x = power(2, 3)\n", TestDirs.New()).Diagnostics, d => d.Code == "SR216");
        Assert.DoesNotContain(power.Fixes, f => f.Title.Contains("lower"));
    }

    [Fact]
    public void A_mark_that_reads_a_column_that_cannot_be_calculated_leaves_it_to_the_column()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "p.csv"), "長さ,t1,t2\n20,a,b\n30,c,d\n");
        var wb = new Workbook("table 振り子 from p.csv\n  col 差12 = abs(t1 - t2)\n  mark where 差12 > 1\n", dir);
        var errors = wb.Diagnostics.Where(d => d.Severity == Severity.Error).ToList();
        var one = Assert.Single(errors);
        Assert.Equal(2, one.Line);
        Assert.Equal("差12", one.Column);
    }

    [Fact]
    public void A_claim_that_holds_is_written_out_without_its_mark()
    {
        var wb = new Workbook("value a = 3\n\npage 報告\n  ```md\n  a is small {{ check a < 5 }} and it is {{ check a = 3 show }}; not {{ check a > 5 }}.\n  ```\n", TestDirs.New());
        var page = wb.Decl.Pages[0];
        // (The preview keeps them.)
        Assert.Contains("✓", wb.Embed(page.Texts[0].Text));
        string written = CsvExport.Page(wb, page);
        Assert.DoesNotContain("✓", written);
        Assert.Contains("a is small and it is 3;", written);
        Assert.Contains("✗", written);
        // (What does not hold is among the findings still.)
        Assert.Contains(wb.QuoteFindings(), d => d.Code == "SR264");
    }

    [Fact]
    public void The_claims_of_a_page_are_counted_when_no_page_was_asked_for()
    {
        var wb = new Workbook("value a = 3\n\npage 報告\n  ```md\n  {{ check a < 5 }} {{ check a > 5 }}\n  ```\n", TestDirs.New());
        Assert.Equal((1, 2, 0, 0), wb.Claims());
    }

    const string Pendulum = "長さ(cm),1回目(s),2回目(s),3回目(s)\n20,9.00,8.96,9.04\n30,10.92,11.03,11.03\n40,12.73,12.60,12.83\n50,14.17,14.21,14.14\n60,15.59,15.61,15.58\n70,16.74,15.13,16.74\n80,17.87,18.01,17.91\n90,19.17,18.96,\n100,20.13,20.13,20.04\n";

    [Fact]
    public void Inspect_says_the_line_of_an_empty_cell_and_a_value_far_from_the_others_of_its_row()
    {
        var dir = TestDirs.New();
        string file = Path.Combine(dir, "振り子.csv");
        File.WriteAllText(file, Pendulum);
        string said = Inspector.Describe(file);
        Assert.Contains("3回目(s): number, 1 empty (line 9)", said);
        Assert.Contains("! a value far from the others of its row, among 1回目(s), 2回目(s), 3回目(s)", said);
        Assert.Contains("line 7, 2回目(s) 15.13 (the others 16.74, 16.74)", said);
        // (Only that one: the others of a row are close.)
        Assert.DoesNotContain("line 4,", said);

        // (Asked of the folder: what the file's description warns of, under its table.)
        string folder = Inspector.Describe(dir);
        Assert.Contains("! not usable as names in a formula", folder);
        Assert.Contains("line 7, 2回目(s) 15.13", folder);

        // (Two apart in one row, or columns that are not numbers: nothing said.)
        File.WriteAllText(file, Pendulum.Replace("70,16.74,15.13,16.74", "70,16.74,15.13,18.40"));
        Assert.DoesNotContain("far from the others", Inspector.Describe(file));
        File.WriteAllText(file, "a1,a2,a3\nx,y,z\np,q,r\ns,t,u\n");
        Assert.DoesNotContain("far from the others", Inspector.Describe(file));
    }

    [Fact]
    public void Numbers_typed_in_a_page_of_measurements_are_said_as_such_a_book_would_quote_them()
    {
        var wb = new Workbook("value g = 9.7936m/s2\nvalue L = 0.5m\n\npage p\n  ```md\n  g は 9.80 m/s² で、糸は 0.5 m、{{ \"20 倍\" }} と 20 倍、差は 0.3 s。\n  ```\n", TestDirs.New());
        var count = Assert.Single(wb.Diagnostics, d => d.Code == "SR268");
        var length = Assert.Single(wb.Diagnostics, d => d.Code == "SR270");
        var measure = Assert.Single(wb.Diagnostics, d => d.Code == "SR272");
        // (A book of no times is not told of marks and times.)
        Assert.DoesNotContain("時刻", count.Message + length.Message);
        Assert.Contains("max(TABLE.COLUMN) - min(TABLE.COLUMN)", length.Message);
        // (What it is said of, and how a number that is none of the data is left alone, in the sentence's letters.)
        Assert.Contains("Said of a number before a word that counts", count.Message);
        Assert.Contains("{{ \"20 倍\" }}", count.Message);
        Assert.Contains("(line 6: `20 倍`)", count.Message);
        Assert.Contains("`9.80 m/s²`, `0.5 m`", measure.Message);
        // (Quoted as a text, nothing is said of it, and it stands as written.)
        Assert.Contains("20 倍 と 20 倍", wb.Embed(wb.Decl.Pages[0].Texts[0].Text));
        // (A row named by its key, `70 cm の 2 回目`: not said. Another number in cm is.)
        var keyed = new Workbook("table t\n  key L\n  col L : cm\n  col T\n  - 70, 1.6\n  - 80, 1.8\n\npage p\n  ```md\n  70 cm の 2 回目は除いた。\n  ```\n", TestDirs.New());
        Assert.DoesNotContain(keyed.Diagnostics, d => d.Code == "SR272");
        Assert.Contains(new Workbook("table t\n  key L\n  col L : cm\n  col T\n  - 70, 1.6\n\npage p\n  ```md\n  75 cm\n  ```\n", TestDirs.New()).Diagnostics, d => d.Code == "SR272");
        // (A book of no units: no SR272.)
        Assert.DoesNotContain(new Workbook("value a = 3\n\npage p\n  ```md\n  0.5 m\n  ```\n", TestDirs.New()).Diagnostics, d => d.Code == "SR272");
    }

    const string Scenario = "value 除く = 1\nvalue g = if(除く = 1, 9.79, 9.87)\ncheck \"g は 9.8 に近い\" abs(g - 9.8) < 0.05\n\nscenario 外れ値も入れた場合\n  given 除く = 0\n\npage p\n  ```md\n  除かないと g = {{ g in 外れ値も入れた場合 }}、除くと {{ g }}。\n  ```\n";

    [Fact]
    public void A_check_that_does_not_hold_in_a_scenario_is_said_as_that()
    {
        var wb = new Workbook(Scenario, TestDirs.New());
        var said = Assert.Single(Variants.All(wb), d => d.Code == "SR252");
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("in it, a check of the book does not hold: check \"g は 9.8 に近い\"", said.Message);
        Assert.DoesNotContain("does not calculate", said.Message);
        // (And the scenarios side by side say how many checks hold in each.)
        var compared = Variants.Compared(wb)!;
        Assert.Contains(compared.Plain, r => r[0] == "checks hold" && r[1] == "1 of 1" && r[2] == "0 of 1");
        // (A book that does not calculate in it is said as before, a warning.)
        var broken = new Workbook("value d = 1\nvalue x = 1 / d\n\nscenario 無し\n  given d = 0\n", TestDirs.New());
        Assert.Contains(Variants.All(broken), d => d.Code == "SR252" && d.Severity == Severity.Warning && d.Message.Contains("does not calculate"));
    }

    [Fact]
    public void A_page_quotes_a_value_as_a_scenario_has_it()
    {
        var wb = new Workbook(Scenario, TestDirs.New());
        Assert.Equal("除かないと g = 9.87、除くと 9.79。", wb.Embed(wb.Decl.Pages[0].Texts[0].Text));
        // (`in` of a unit is as it was: no scenario of that name.)
        var units = new Workbook("value 長さ = 150cm\n\npage p\n  ```md\n  {{ 長さ in m }}\n  ```\n", TestDirs.New());
        Assert.Equal("1.5 m", units.Embed(units.Decl.Pages[0].Texts[0].Text));
        // A quote is a question: the same words asked of the book are answered of the scenario too (they were read as a
        // unit there, "Soro does not know how many 外れ値も入れた場合 that is". §11.293).
        Assert.Contains("=> 9.87", wb.Query("g in 外れ値も入れた場合"));
        Assert.Contains("=> 9.79", wb.Query("g"));
        Assert.Contains("=> 1.5 m", units.Query("長さ in m"));
    }

    // The text over a chart and over a view is read back as a table's is, and what it cannot answer is a finding (it was
    // shown in the preview alone: a quote of a name that is not there, under a chart, was said by nobody. §11.293).
    [Fact]
    public void The_text_over_a_chart_and_a_view_is_read_back_and_what_it_cannot_answer_is_said()
    {
        var wb = new Workbook("table t\n  key 月, 科目\n  col 額 : 円\n  - 2027-01, a, 10\n  - 2027-02, a, 20\n\nview 横 from t\n  across 月\n  show 額\n  ```md\n  月ごとに {{ count(t) }} 行\n  ```\n\nchart 図 from t\n  kind bar\n  y 額\n  ```md\n  合計 {{ sum(t.額) }}、{{ nosuch }}\n  ```\n", TestDirs.New());
        var said = TextReport.Render(wb, 5).Replace("\r\n", "\n");
        Assert.Contains("  | 月ごとに 2 行", said);
        Assert.Contains("  | 合計 30 円", said);
        Assert.Contains(wb.QuoteFindings(), d => d.Code == "SR257" && d.Message.Contains("nosuch"));
    }

    // What an audit of the guide against the tool found (2026-12-18, DESIGN.md §11.293).
    [Fact]
    public void An_aggregate_within_another_does_not_say_which_rows_the_outer_one_goes_over()
    {
        // (`count(where 額 > avg(t.額))` of a pivot counted every row of t in each group: 3 and 3.)
        var wb = new Workbook("table t\n  key k\n  col 部 : text\n  col 額\n  - a, A, 100\n  - b, A, 40\n  - c, A, 200\n  - d, B, 300\n  - e, B, 300\n  - f, B, 50\n\npivot p from t\n  rows 部\n  col 上 = count(where 額 > avg(t.額))\n  col 組の上 = count(where 額 > avg(額))\n", TestDirs.New());
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        Assert.Contains("=> 1", wb.Query("p[\"A\"].上"));
        Assert.Contains("=> 2", wb.Query("p[\"B\"].上"));
        Assert.Contains("=> 1", wb.Query("p[\"A\"].組の上"));
        // (A column with its table's name, as what is added up, still goes over that table.)
        Assert.Contains("=> 990", wb.Query("sum(t.額)"));
    }

    [Fact]
    public void A_solve_that_is_straight_only_where_it_stands_is_not_called_the_best_and_a_strict_bound_is_refused()
    {
        string book = "value x = 1\nvalue y = if(x > 3, 0 - x, x)\n\nsolve 条件\n  vary x\n  maximize y\n  subject to x <= 10\n  subject to x >= 0\n";
        var result = Solver.Solve(book, TestDirs.New());
        Assert.Equal("not linear", result.Status);
        var strict = new Workbook(book.Replace("x <= 10", "x < 10"), TestDirs.New());
        Assert.Contains(strict.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("write `A <= B`"));
    }

    [Fact]
    public void A_question_looks_about_a_row_by_its_name_as_it_looks_after_one()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2027-01-05 10:00:00 [INFO] a\n2027-01-05 10:00:10 [ERROR] b\n2027-01-05 10:05:00 [INFO] c\n");
        var wb = new Workbook("table a from a.log\n  format \"{時刻:datetime} [{重さ:level}] {内容}\"\n\nmark 誤り = first(a where 重さ = \"Error\")\n", dir);
        var said = wb.Query("a show 内容 around 誤り within 30s");
        Assert.Contains("a: 2 rows within 30s of 1 moments", said);
        Assert.DoesNotContain("is no time", said);
        // (`order by` and `limit` after a condition or a `sort`: said with how Soro writes them.)
        Assert.Contains("write `sort A desc`", wb.Query("a show 内容 where 重さ = \"Info\" order by 時刻 desc limit 2"));
        Assert.Contains("write `top N`", wb.Query("a sort 時刻 desc limit 2"));
    }

    [Fact]
    public void A_table_a_page_quotes_has_headings_of_any_words_in_quotes()
    {
        var wb = new Workbook("table t\n  key L\n  col L : m\n  col T2\n  - 0.2, 0.81\n  - 0.3, 1.21\n\npage p\n  ```md\n  {{ t show \"糸の長さ L / m\" = text(L, \"0.00\"), \"T² / s²\" = T2, L }}\n\n  {{ t show \"n\" = count() by L }}\n  ```\n", TestDirs.New());
        string page = CsvExport.Page(wb, wb.Decl.Pages[0]);
        Assert.Contains("| 糸の長さ L / m | T² / s² | L |", page);
        Assert.Contains("| 0.20 | 0.81 | 0.2 m |", page);
        // (Of groups, a name: said how.)
        Assert.Contains(wb.QuoteFindings(), d => d.Code == "SR257" && d.Message.Contains("a heading in quotes is for rows listed"));
    }

    [Fact]
    public void Several_values_are_asked_with_commas_between_them()
    {
        var wb = new Workbook("value a = 2.5\nvalue b = a * 3\n", TestDirs.New());
        string said = wb.Query("a, text(b, \"0.000\")");
        Assert.Contains("=> 2.5", said);
        Assert.Contains("=> \"7.500\"", said);
        Assert.Null(Workbook.Unreadable("a, text(b, \"0.000\")"));
        // (Digits on both sides of a comma are no list: a number written with a comma, which a formula does not read.)
        Assert.StartsWith("cannot read", wb.Query("1,000 * 2"));
        Assert.NotNull(Workbook.Unreadable("1,000 * 2"));
    }
}
