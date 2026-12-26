using Soro.Syntax;

namespace Soro.Tests;

/// <summary>The grammar made one (DESIGN.md §11.91 and after), and what another language writes told how Soro writes it.</summary>
public class GrammarReviewTests
{
    static string Refusal(string book)
    {
        var said = new List<Diagnostic>();
        BookParser.Parse(book, said);
        return Assert.Single(said, d => d.Severity == Severity.Error).Message;
    }

    [Fact]
    public void A_pivot_spreads_a_column_across_as_a_view_does()
    {
        var wb = new Workbook("table t\n  key id\n  col kind : text\n  col n : int\n  - a, x, 1\n  - b, y, 2\n\npivot p from t\n  rows kind\n  across id\n  cell sum(n)\n", Path.GetTempPath());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.NotNull(wb.FindTable("p")!.Find("a"));
        Assert.Contains("belongs under pivot or view", Refusal("table t\n  key id\n  across id\n"));
    }

    [Fact]
    public void A_length_of_time_is_made_from_a_text_by_the_name_of_its_type()
    {
        var wb = new Workbook("value a = 1\n", Path.GetTempPath());
        Assert.Contains("=> 0:00:02.500", wb.Query("timespan(\"2.5s\")"));
    }

    static Workbook Errors()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "e.csv"), "file,ms,status,msg\na.log,120,401,x\nb.log,300,200,\nc.log,90,401,y\na.log,50,500,z\n");
        return new Workbook("table e from \"e.csv\"\n\npivot byFile from e\n  rows file\n  col n = count()\n", dir);
    }

    [Fact]
    public void A_question_of_rows_is_put_in_order_and_cut_as_the_lines_under_a_table_say_it()
    {
        var wb = Errors();
        var slowest = wb.Query("e show file, ms where status != 200 sort ms desc top 2");
        Assert.StartsWith("e: 2 of 3 rows the question keeps (`top 2`), of 4", slowest);
        Assert.Matches(@"a\.log\s+120[\s\S]*c\.log\s+90", slowest);
        Assert.DoesNotContain("50", slowest);
        // (Of all the rows: no "of 4 rows the question keeps, of 4". And a `top` written before the condition or the
        // order is told where it goes: "cannot read 'ms top 2': unexpected 'top'", it was. DESIGN.md §11.460.)
        Assert.StartsWith("e: 2 of 4 rows (`top 2`)\n", wb.Query("e sort ms desc top 2").Replace("\r\n", "\n"));
        Assert.Equal("`top 2` is said last, after the condition and the order, as it keeps the first rows of those: e show file, ms where status != 200 sort ms desc top 2",
            wb.Query("e show file, ms top 2 where status != 200 sort ms desc"));
        Assert.Contains("e sort ms desc top 2", wb.Query("e top 2 sort ms desc"));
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
    [InlineData("e where msg is null", "write `A is empty`")]
    [InlineData("e where msg is not null", "write `A is not empty`")]
    [InlineData("e where msg = null", "whether a cell holds nothing is `A is empty` in Soro")]
    [InlineData("e where msg like \"x%\"", "there is no `like`")]
    [InlineData("e where msg contains \"x\"", "write `has`")]
    [InlineData("e where msg =~ \"x\"", "write `has`")]
    [InlineData("e where ms between 100 and 300", "write `A >= 1 and A <= 2`")]
    [InlineData("e where status = '401'", "double quotes")]
    [InlineData("e show count(*) by file", "not count(*)")]
    [InlineData("count(e where ms > 1 having ms > 2)", "`having` is of a question that groups")]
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
        Assert.EndsWith("e: 0 of 4 rows", wb.Query("e where msg = \"wow!\"").TrimEnd());
        Assert.Contains("ends too early", wb.Query("e where msg = \"it's\" +"));
        Assert.DoesNotContain("double quotes", wb.Query("e where msg = \"it's\" +"));
    }

    [Fact]
    public void A_chart_says_its_kind_on_a_line_under_it_as_the_rest_of_what_it_is()
    {
        var dir = TestDirs.New();
        const string table = "table t\n  key k\n  col n : int\n  - a, 1\n  - b, 2\n\n";
        var wb = new Workbook(table + "chart c from t\n  kind line\n  y n\n\nchart d from t\n  kind bar\n  y n\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["line", "bar"], wb.Charts.Select(c => c.Kind));
        // (One that says none is refused: it was bars. DESIGN.md §11.491.)
        Assert.Contains(new Workbook(table + "chart d from t\n  y n\n", dir).Diagnostics, d => d.Code == "SR233" && d.Message.Contains("the chart 'd' says what it draws"));
        // A kind there is not, or a second one, is said; the chart is drawn as it would be without that line.
        var odd = new Workbook(table + "chart c from t\n  kind donut\n  y n\n\nchart d from t\n  kind line\n  kind pie\n  y n\n", dir);
        Assert.Contains(odd.Diagnostics, d => d.Code == "SR110" && d.Message.StartsWith("'donut' is not a kind of chart"));
        Assert.Contains(odd.Diagnostics, d => d.Code == "SR110" && d.Message.StartsWith("a chart is of one kind"));
        Assert.Equal(["bar", "line"], odd.Charts.Select(c => c.Kind));
        Assert.DoesNotContain(odd.Diagnostics, d => d.Code == "SR233");
    }

    [Fact]
    public void What_a_column_is_in_each_source_is_said_on_a_line_of_its_own_by_the_sources_name()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "when,level,text\n2027-01-02,warn,one\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "at,code,text\n2027-01-01,500,two\n");
        // In any order; a formula of the source's columns by their names; a source with no line: its column of that
        // name; `: TYPE` on the column's line; a note before or after the lines.
        string book = "table all from \"a.csv\" as a, \"b.csv\" as b\n  col time : date\n    of b = at\n    of a = when\n  col level\n    note \"how bad\"\n    of a = upper(level)\n    of b = if(code >= 500, \"ERROR\", \"INFO\")\n  col said\n    of a = text + \"!\"\n    of b = text\n  sort time\n";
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
    [InlineData("percentile(ms where ok, 95%)")]
    [InlineData("percentile(ms same a, b, 50%)")]
    [InlineData("percentile(ms where ok same a sort t, 95%)")]
    public void Which_percentile_is_said_after_the_column_and_all_that_is_said_of_its_rows(string written) =>
        Assert.IsType<CallExpr>(ExprParser.Parse(written).Root);

    // A part of a date added later is added to the one list (Workbook.DateParts) and to what is offered after a point:
    // the two are the same (DESIGN.md §11.98).
    [Fact]
    public async Task The_parts_of_a_date_and_time_offered_after_a_point_are_those_a_formula_reads()
    {
        var offered = await CompletionAuditTests.Offered("table stamped from items\n  col stamp = datetime(bought, \"10:00:00\")\n\ntable later from stamped\n  col at = stamp.");
        Assert.Equal(Workbook.DateParts.Order(), offered.Order());
        var ofDate = await CompletionAuditTests.Offered("table dated from items\n  col at = bought.");
        Assert.Equal(["day", "month", "week", "weekday", "year", "yearMonth"], ofDate.Order(StringComparer.Ordinal));
    }

    // After the name of an end of a pair: the parts of its time, and the columns of the row at that end (DESIGN.md §11.289).
    [Fact]
    public async Task After_the_name_of_an_end_of_a_pair_the_columns_of_its_row_are_offered()
    {
        const string book = "table stamped from items\n  col stamp = datetime(bought, \"10:00:00\")\n\npair spans from stamped\n  time stamp\n  start began = stamp is not empty\n  end ended = stamp is not empty\n";
        var offered = await CompletionAuditTests.Offered(book + "  col what = ended.");
        Assert.Contains("at", offered);
        Assert.Contains("bought", offered);
        Assert.Contains("date", offered);
        // Of a mark of its rows, at the margin.
        Assert.Contains("bought", await CompletionAuditTests.Offered(book + "mark one = first(spans)\nvalue where = one.ended."));
    }

    // Which percentile is a part of a hundred, written with %: Excel says 0.95 and numpy 95, and either, read as the other,
    // gives a value that looks right (DESIGN.md §11.99).
    [Theory]
    [InlineData("50%", "3")]
    [InlineData("95", "percentile takes from 0% to 100% after the column, not '95': percentile(t.b, 95%)")]
    [InlineData("0.95", "percentile takes from 0% to 100% after the column, not '0.95'")]
    [InlineData("\"95\"", "percentile takes from 0% to 100% after the column, not '\"95\"': percentile(t.b, 95%)")]
    [InlineData("150%", "percentile takes from 0% to 100% after the column, not '150%'")]
    public void Which_percentile_is_written_as_a_part_of_a_hundred(string p, string says)
    {
        var wb = new Workbook($"table t\n  col b : number\n  - 1\n  - 3\n  - 5\n\nvalue p = percentile(t.b, {p})\n", TestDirs.New());
        string value = wb.Format(wb.Values.Single(v => v.Name == "p").Value);
        if (says.Length == 1) Assert.Equal(says, value);
        else Assert.Contains(wb.Diagnostics, d => d.Message.Contains(says));
    }

    // What a bracket or a call comes to is followed by a point as a name is (DESIGN.md §11.99).
    [Fact]
    public void A_part_follows_a_bracket_or_a_call_as_it_follows_a_name()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "jobs.csv"), "id,started,ended\n1,2027-01-31 09:00:00,2027-01-31 10:30:00\n2,2027-02-03 23:50:00,2027-02-04 00:05:30\n");
        var wb = new Workbook("table jobs from \"jobs.csv\"\n  key id\n  col took = (ended - started).minutes\n  col day = (started + 1h).date.day\n\nvalue last = max(jobs.ended).date\nvalue year = date(\"2027-03-04\", \"yyyy-MM-dd\").yearMonth.month\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("jobs")!;
        Assert.Equal(["90", "15.5"], Enumerable.Range(0, 2).Select(r => wb.Format(wb.GetCell(t, r, t.Find("took")!))));
        Assert.Equal(["31", "4"], Enumerable.Range(0, 2).Select(r => wb.Format(wb.GetCell(t, r, t.Find("day")!))));
        Assert.Equal("2027-02-04", wb.Format(wb.Values.Single(v => v.Name == "last").Value));
        Assert.Equal("3", wb.Format(wb.Values.Single(v => v.Name == "year").Value));
        // In Excel: the same parts of what the bracket comes to.
        var excel = new ExcelFormula(wb, x => x.Name, v => v);
        // (Two times apart, rounded to what they are written to: DESIGN.md §11.462.)
        Assert.Equal("((ROUND((jobs[[#This Row],[ended]]-jobs[[#This Row],[started]])*86400,3)/86400)*1440)", excel.ForColumn(t, t.Find("took")!));
    }

    // A check that warns is begun by `warn`, as every line says what it is by its first word; a check of a value named
    // warn is a check (DESIGN.md §11.99).
    [Fact]
    public void A_check_that_warns_is_a_line_begun_by_warn()
    {
        var wb = new Workbook("value x = 5\nvalue warn = 5\nwarn \"small\" x < 3\ncheck x = warn\n", TestDirs.New());
        Assert.Equal([(true, "small"), (false, null)], wb.Decl.Checks.Select(c => (c.Warn, c.Label)));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR402" && d.Severity == Severity.Warning);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
    }

    // A column of months of a year is `: yearMonth`, as 日付.yearMonth makes one (DESIGN.md §11.99).
    [Fact]
    public void A_column_of_months_of_a_year_is_typed_yearMonth()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "m.csv"), "at,n\n2027-01,1\n2027-03,2\n");
        var wb = new Workbook("table m from \"m.csv\"\n  col at : yearMonth\n  col y = at.year\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("m")!;
        Assert.Equal("2027", wb.Format(wb.GetCell(t, 0, t.Find("y")!)));
        // What the file is looked at says, and the book it is given starts with, are the same word.
        Assert.Contains("col at : yearMonth", Inspector.Describe(Path.Combine(dir, "m.csv")));
    }

    // ---- what a session that read logs with it asked for (DESIGN.md §11.100) ----

    [Fact]
    public void An_if_of_more_ways_says_a_condition_and_its_value_each_and_the_last_is_what_is_left()
    {
        var wb = new Workbook("table t\n  key k\n  col level : text\n  - a, ERROR\n  - b, Warning\n  - c, Info\n  - d, trace\n  col w = if(level has \"err\", \"Error\", level has \"warn\", \"Warn\", level has \"info\", \"Info\", level)\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("t")!;
        Assert.Equal(["Error", "Warn", "Info", "trace"], Enumerable.Range(0, 4).Select(r => wb.Format(wb.GetCell(t, r, t.Find("w")!))));
        Assert.Equal("IF(ISNUMBER(FIND(UPPER(\"err\"),UPPER(t[[#This Row],[level]]))),\"Error\",IF(ISNUMBER(FIND(UPPER(\"warn\"),UPPER(t[[#This Row],[level]]))),\"Warn\",IF(ISNUMBER(FIND(UPPER(\"info\"),UPPER(t[[#This Row],[level]]))),\"Info\",t[[#This Row],[level]])))",
            new ExcelFormula(wb, x => x.Name, v => v).ForColumn(t, t.Find("w")!));
        // An even count has no value for what is left.
        Assert.Contains("write if(CONDITION, THEN, ELSE), or more ways", wb.Query("if(true, 1, false, 2)"));
    }

    [Fact]
    public void One_of_several_is_said_with_in_and_not_in_as_SQL_says_it()
    {
        var wb = Errors();
        Assert.StartsWith("e: 3 of 4 rows", wb.Query("e where status in (401, 500)"));
        Assert.StartsWith("e: 1 of 4 rows", wb.Query("e where status not in (401, 500)"));
        Assert.StartsWith("e: 1 of 4 rows", wb.Query("e where file in (\"b.log\")"));
        // As `=` and `!=` are: an empty text is none of them.
        Assert.StartsWith("e: 1 of 4 rows", wb.Query("e where msg in (\"x\", \"q\")"));
        Assert.StartsWith("e: 3 of 4 rows", wb.Query("e where msg not in (\"x\")"));
        Assert.StartsWith("e: 3 of 4 rows", wb.Query("e where msg != \"x\""));
        // A column named in is a column.
        Assert.IsType<BinaryExpr>(ExprParser.Parse("in = 2").Root);
    }

    [Fact]
    public void A_list_in_in_is_one_operator_for_each_value_and_Excel_has_it_as_one_OR()
    {
        static string List(int n) => string.Join(", ", Enumerable.Range(1, n).Select(i => $"\"v{i}\""));
        // (Its `or`s were counted too: 251 values were "too long".)
        ExprParser.Parse($"k in ({List(500)})");
        Assert.Contains("too long", Assert.Throws<SyntaxException>(() => ExprParser.Parse($"k in ({List(501)})")).Message);
        ExprParser.Parse($"k has any ({List(500)})");

        // In Excel, one OR of them all (OR(OR(…)) 69 deep is past the 64 Excel takes); and a formula past the 8,192
        // characters Excel takes is written as values, and said.
        var wb = new Workbook($"table t\n  key k\n  col n : number\n  - v3, 1\n  - x, 2\n  col a = k in ({List(70)})\n  col b = k in ({List(500)})\n  col c = n > 1 and n < 5 and k != \"y\"\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("t")!;
        var excel = new ExcelFormula(wb, x => x.Name, v => v);
        var a = excel.ForColumn(t, t.Find("a")!);
        Assert.StartsWith("OR((t[[#This Row],[k]]=\"v1\"),(t[[#This Row],[k]]=\"v2\"),", a);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(a, @"OR\("));
        Assert.Contains("8,192", Assert.Throws<NotSupportedException>(() => excel.ForColumn(t, t.Find("b")!)).Message);
        Assert.Equal("AND((t[[#This Row],[n]]>1),(t[[#This Row],[n]]<5),(t[[#This Row],[k]]<>\"y\"))", excel.ForColumn(t, t.Find("c")!));
    }

    [Fact]
    public void A_formula_of_as_many_operators_as_a_book_takes_is_calculated_and_exported_on_a_stack_of_one_megabyte()
    {
        // (The workbook was made by going into the formula a step for each operator: 300 of them used up the stack, and
        // the process that wrote it ended, as the language server or the MCP server would have.)
        var dir = TestDirs.New();
        string sum = string.Join(" + ", Enumerable.Repeat("n", 500));
        string ors = string.Join(" or ", Enumerable.Range(1, 250).Select(i => $"k = \"v{i}\""));
        File.WriteAllText(Path.Combine(dir, "book.soro"), $"table t\n  key k\n  col n : number\n  - v3, 1\n  - x, 2\n  col s = {sum}\n  col o = {ors}\n");
        Exception? failed = null;
        ExportResult? written = null;
        var thread = new Thread(() =>
        {
            try { var wb = Workbook.Load(Path.Combine(dir, "book.soro")); written = XlsxExport.Write(wb, Path.Combine(dir, "book.xlsx")); }
            catch (Exception e) { failed = e; }
        }, 1 << 20);
        thread.Start();
        thread.Join();
        Assert.Null(failed);
        Assert.NotNull(written);
        Assert.True(File.Exists(Path.Combine(dir, "book.xlsx")));
    }

    [Fact]
    public void The_groups_of_a_question_are_put_in_the_order_sort_says_by_the_names_of_what_is_shown()
    {
        var wb = Errors();
        var byName = wb.Query("e show n = count(), slowest = max(ms) by file sort file");
        Assert.Contains("e show n = count(), slowest = max(ms) by file sort file — 3 groups", byName);
        Assert.Matches(@"a\.log[\s\S]*b\.log[\s\S]*c\.log", byName);
        Assert.Matches(@"b\.log[\s\S]*a\.log[\s\S]*c\.log", wb.Query("e show n = count(), slowest = max(ms) by file sort slowest desc"));
        Assert.Matches(@"c\.log[\s\S]*b\.log", wb.Query("e show n = count(), slowest = max(ms) by file sort n, slowest top 2"));
        Assert.DoesNotContain("a.log", wb.Query("e show n = count(), slowest = max(ms) by file sort n, slowest top 2"));
        Assert.Contains("cannot sort by `ms`: 'ms' is a column of the rows, one in each, and the groups are sorted by what is shown (file, n, slowest) or by a formula of each group: sort max(ms) desc", wb.Query("e show n = count(), slowest = max(ms) by file sort ms"));
        // A count of some of a group's rows.
        Assert.Matches(@"a\.log\s+1\s+2", wb.Query("e show bad = count(where status = 401), n = count() by file sort file"));
    }

    [Fact]
    public void The_shape_of_a_text_is_it_with_its_digits_and_its_GUIDs_named()
    {
        Assert.Equal("HeartbeatV2 Duration:<n>:<n>:<n>.<n> job <guid> took <n>ms", Workbook.Shape("HeartbeatV2 Duration:00:00:00.0412635 job 3f2504e0-4f89-11d3-9a0c-0305e82c3301 took 120ms"));
        // A short run of digits after a letter is part of a name; a long one is an id (DESIGN.md §11.104).
        Assert.Equal("Win32Exception x64 O365 json v1 TLS <n>.<n> [<n>] Client<n> Robot0.log", Workbook.Shape("Win32Exception x64 O365 json v1 TLS 1.3 [4] Client27858262 Robot0.log"));
        // (The hour of a time written after its day is a digit of the time, not of a name: one shape for every hour. §11.106.)
        Assert.Equal("Start:<n>-<n>-<n>T<n>:<n>:<n>.<n>+<n>:<n> HeartbeatV2", Workbook.Shape("Start:2026-12-03T14:05:01.12+09:00 HeartbeatV2"));
        // A number in hex, a trace's id, and what a URL asks after `?` (DESIGN.md §11.102); a word of hex letters alone stays.
        Assert.Equal("HRESULT <hex> trace <hex> GET https://x/api/Jobs?… ok? added", Workbook.Shape("HRESULT 0x80004005 trace 37d7e0737a90cc84f079c03672a4884d GET https://x/api/Jobs?$filter=State%20eq%201&top=5 ok? added"));
        // (An HRESULT or a status without its 0x, more of its digits than its letters: <hex>, not `9e`; a word of hex letters
        // alone, one of more letters than digits, and a run of digits alone, as before. §11.329.)
        Assert.Equal("failed to initialize!: <hex> <hex> deadbeef <n> abc<n> abc<n>def", Workbook.Shape("failed to initialize!: 8007007e C0000005 deadbeef 20261219 abc1234 abc1234def"));
        var wb = new Workbook("table t\n  key k\n  col m : text\n  - a, \"retry 1 of 3\"\n  - b, \"retry 2 of 3\"\n  - c, done\n", TestDirs.New());
        Assert.Matches(@"retry <n> of <n>\s+2", wb.Query("t show n = count() by s = shape(m)"));
        // An answer's status after the word keeps its digits, blanks and a colon between or not; and a long run of blanks
        // before digits is looked back over once, not once for every way to cut it in two (blanks not made one first,
        // ideographic spaces: 100,000 of them took minutes).
        Assert.Equal("status: 404 response <n>", Workbook.Shape("status: 404 response 4040"));
        Assert.Equal("code = 500 code　=　500 code　:500", Workbook.Shape("code  =  500 code　=　500 code　:500"));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("a" + new string('　', 100_000) + "<n>", Workbook.Shape("a" + new string('　', 100_000) + "12"));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"{watch.Elapsed}");
    }

    [Fact]
    public void A_log_that_is_no_rows_of_JSON_and_starts_with_no_time_is_shown_as_its_lines()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Robot.log"), "[Robot] [Robot] [23.10]\nService started\n[Robot] [Robot] [23.10]\nJob 12 ran\n");
        var said = Inspector.Describe(Path.Combine(dir, "Robot.log"));
        Assert.StartsWith("Robot.log is a text: no rows of JSON", said);
        Assert.Contains("Service started", said);
        Assert.Contains("table <name> from \"Robot.log\"", said);
    }

    [Fact]
    public void A_text_that_quotes_numbers_of_part_of_the_files_says_so_above_them()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "d1.csv"), "n\n1\n");
        File.WriteAllText(Path.Combine(dir, "d2.csv"), "n\n2\n");
        File.WriteAllText(Path.Combine(dir, "d3.csv"), "n\n3\n");
        Workbook.SampleFiles.Value = 1;
        Workbook.SampleAbove.Value = 0;
        try
        {
            var part = new Workbook("table d from \"d*.csv\"\n", dir);
            Assert.StartsWith("> ⚠ The numbers below are of part of the files only: d: 1 of 3 files", part.Embed("All: {{ sum(d.n) }}"));
            Assert.EndsWith("All: ≈1", part.Embed("All: {{ sum(d.n) }}"));
            Assert.Equal("No number here.", part.Embed("No number here."));
        }
        finally { Workbook.SampleFiles.Value = null; Workbook.SampleAbove.Value = null; }
        Assert.Equal("All: 6", new Workbook("table d from \"d*.csv\"\n", dir).Embed("All: {{ sum(d.n) }}"));
    }
}
