using Soro.Syntax;

namespace Soro.Tests;

/// <summary>The grammar made one (DESIGN.md §11.91 and after): each word that said a thing otherwise, refused with how to write it now.</summary>
public class GrammarReviewTests
{
    static string Refusal(string book)
    {
        var said = new List<Diagnostic>();
        BookParser.Parse(book, said);
        return Assert.Single(said, d => d.Severity == Severity.Error).Message;
    }

    [Fact]
    public void A_pivot_spreads_a_column_across_as_a_view_does_and_cols_is_told_so()
    {
        var wb = new Workbook("table t\n  key id\n  col kind : text\n  col n : int\n  - a, x, 1\n  - b, y, 2\n\npivot p from t\n  rows kind\n  across id\n  cell sum(n)\n", Path.GetTempPath());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.NotNull(wb.FindTable("p")!.Find("a"));
        Assert.Equal("a pivot spreads a column across, as a view does: across id",
            Refusal("table t\n  key id\n\npivot p from t\n  rows kind\n  cols id\n  cell count()\n"));
        Assert.Contains("belongs under pivot or view", Refusal("table t\n  key id\n  across id\n"));
    }

    [Fact]
    public void A_length_of_time_is_made_from_a_text_by_the_name_of_its_type_and_span_is_told_so()
    {
        var wb = new Workbook("value a = 1\n", Path.GetTempPath());
        Assert.Contains("=> 0:00:02.500", wb.Query("timespan(\"2.5s\")"));
        Assert.Contains("by the name of its type: timespan(\"2.5s\")", wb.Query("span(\"2.5s\")"));
    }

    static Workbook Errors()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "e.csv"), "file,ms,status,msg\na.log,120,401,x\nb.log,300,200,\nc.log,90,401,y\na.log,50,500,z\n");
        return new Workbook("table e from e.csv\n\npivot byFile from e\n  rows file\n  col n = count()\n", dir);
    }

    [Fact]
    public void A_question_of_rows_is_put_in_order_and_cut_as_the_lines_under_a_table_say_it()
    {
        var wb = Errors();
        var slowest = wb.Query("e show file, ms where status != 200 sort ms desc top 2");
        Assert.StartsWith("e: 2 of 4 rows", slowest);
        Assert.Matches(@"a\.log\s+120[\s\S]*c\.log\s+90", slowest);
        Assert.DoesNotContain("50", slowest);
        Assert.Contains("has no column 'x' to sort by", wb.Query("e sort x"));
        Assert.Null(Workbook.Unreadable("e where status != 200 sort ms desc top 2"));
        // What `having` is told to write is so.
        Assert.StartsWith("byFile: 1 of 3 rows", wb.Query("byFile where n > 1"));
        Assert.Contains("e show count(), most = max(ms)", wb.Query("e show count(), most = max(ms) by file top 1"));
    }

    [Theory]
    // KQL's `top N by` sorts; `by` here groups.
    [InlineData("e top 2 by ms", "the 2 rows with the largest ms: e sort ms desc top 2")]
    [InlineData("e where status == 401", "`=` compares, once")]
    [InlineData("e where status === 401", "`=` compares, once")]
    [InlineData("e where status = 401 && ms > 100", "write `and`")]
    [InlineData("e where status = 401 || ms > 100", "write `or`")]
    [InlineData("e where !(status = 401)", "write `not (…)`")]
    [InlineData("e where status <> 401", "write `!=`")]
    [InlineData("e where msg is null", "write `A = empty`")]
    [InlineData("e where msg is not null", "write `A != empty`")]
    [InlineData("e where msg = null", "an empty cell is `empty` in Soro")]
    [InlineData("e where status in (401, 403)", "there is no `in`")]
    [InlineData("e where msg like \"x%\"", "there is no `like`")]
    [InlineData("e where msg contains \"x\"", "write `has`")]
    [InlineData("e where msg =~ \"x\"", "write `has`")]
    [InlineData("e where ms between 100 and 300", "write `A >= 1 and A <= 2`")]
    [InlineData("e where status = '401'", "double quotes")]
    [InlineData("e show count(*) by file", "not count(*)")]
    [InlineData("e show count() by file having count() > 1", "PIVOT where n > 1")]
    [InlineData("e order by ms", "write `sort A desc`")]
    [InlineData("e limit 2", "write `top N`")]
    [InlineData("e | where status = 401", "not a pipe")]
    [InlineData("e show distinct file", "each value once, with how many rows have it: e by file")]
    public void What_another_language_writes_is_told_how_Soro_writes_it(string asked, string told) =>
        Assert.Contains(told, Errors().Query(asked));

    [Fact]
    public void A_way_of_another_language_inside_a_text_is_no_matter_and_a_formula_that_reads_is_not_told_anything()
    {
        var wb = Errors();
        Assert.StartsWith("e: 0 of 4 rows", wb.Query("e where msg = \"wow!\""));
        Assert.Contains("ends too early", wb.Query("e where msg = \"it's\" +"));
        Assert.DoesNotContain("double quotes", wb.Query("e where msg = \"it's\" +"));
    }

    [Fact]
    public void A_chart_says_its_kind_on_a_line_under_it_as_the_rest_of_what_it_is_and_chart_slash_is_told_so()
    {
        var dir = TestDirs.New();
        const string table = "table t\n  key k\n  col n : int\n  - a, 1\n  - b, 2\n\n";
        var wb = new Workbook(table + "chart c from t\n  kind line\n  y n\n\nchart d from t\n  y n\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (Bars when it says none.)
        Assert.Equal(["line", "bar"], wb.Charts.Select(c => c.Kind));
        Assert.Equal("the kind of a chart is a line under it, as the rest of what it is: chart c from t, and under it kind pie",
            Refusal(table + "chart/pie c from t\n  y n\n"));
        // A kind there is not, or a second one, is said; the chart is drawn as it would be without that line.
        var odd = new Workbook(table + "chart c from t\n  kind donut\n  y n\n\nchart d from t\n  kind line\n  kind pie\n  y n\n", dir);
        Assert.Contains(odd.Diagnostics, d => d.Code == "SR110" && d.Message.StartsWith("'donut' is not a kind of chart"));
        Assert.Contains(odd.Diagnostics, d => d.Code == "SR110" && d.Message.StartsWith("a chart is of one kind"));
        Assert.Equal(["bar", "line"], odd.Charts.Select(c => c.Kind));
    }

    [Fact]
    public void What_a_column_is_in_each_source_is_said_on_a_line_of_its_own_by_the_sources_name()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "when,level,text\n2027-01-02,warn,one\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "at,code,text\n2027-01-01,500,two\n");
        // In any order; a formula of the source's columns by their names; a source with no line: its column of that
        // name; `: TYPE` on the column's line; a note before or after the lines.
        string book = "table all from a.csv as a, b.csv as b\n  col time : date\n    b = at\n    a = when\n  col level\n    note how bad\n    a = upper(level)\n    b = if(code >= 500, \"ERROR\", \"INFO\")\n  col said\n    a = text + \"!\"\n    b = text\n  sort time\n";
        var wb = new Workbook(book, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("all")!;
        string Row(int r) => string.Join("|", new[] { "time", "level", "said" }.Select(c => wb.Format(wb.GetCell(t, r, t.Find(c)!))));
        Assert.Equal(["2027-01-01|ERROR|two", "2027-01-02|WARN|one!"], new[] { Row(0), Row(1) });
        Assert.Equal("how bad", t.Decl.Cols.Single(c => c.Name == "level").Note);
        // A line changed is read anew; the same text again is the same column.
        var again = new Workbook(book.Replace("upper(level)", "lower(level)"), dir);
        Assert.Equal("warn", again.Format(again.GetCell(again.FindTable("all")!, 1, again.FindTable("all")!.Find("level")!)));
    }

    [Theory]
    [InlineData("percentile(ms where ok, 95)", "percentile(ms, 95 where ok)")]
    [InlineData("percentile(ms by a, b, 50)", "percentile(ms, 50 by a, b)")]
    [InlineData("percentile(ms where ok by a sort t, 95)", "percentile(ms, 95 where ok by a sort t)")]
    public void Which_percentile_is_said_right_after_the_column_and_at_the_end_is_told_so(string written, string rewrite)
    {
        var e = Assert.Throws<SyntaxException>(() => ExprParser.Parse(written));
        Assert.EndsWith(rewrite, e.Message);
        // The rewrite is read.
        Assert.NotNull(ExprParser.Parse(rewrite).Root);
    }

    // A part of a date added later is added to the one list (Workbook.DateParts) and to what is offered after a point:
    // the two are the same (DESIGN.md §11.98).
    [Fact]
    public async Task The_parts_of_a_date_and_time_offered_after_a_point_are_those_a_formula_reads()
    {
        var offered = await CompletionAuditTests.Offered("table stamped from items\n  col stamp = datetime(bought, \"10:00:00\")\n\ntable later from stamped\n  col at = stamp.");
        Assert.Equal(Workbook.DateParts.Order(), offered.Order());
        var ofDate = await CompletionAuditTests.Offered("table dated from items\n  col at = bought.");
        Assert.Equal(["day", "month", "year", "yearMonth"], ofDate.Order(StringComparer.Ordinal));
    }
}
