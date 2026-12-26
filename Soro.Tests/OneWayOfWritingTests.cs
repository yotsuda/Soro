using System.Text;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// Three places where one thing was written two ways, or one word took its parts in another order than its like
/// (DESIGN.md §11.284): what an aggregate takes last comes after all that is said of its rows; the row of a table by a
/// column is `smallest` and `largest`; `around` says from so long before to so long after wherever it is written.
/// </summary>
public class OneWayOfWritingTests
{
    const string Log = "2026-12-01 10:00:00 [INFO] [svc] start\n"
        + "2026-12-01 10:00:05 [INFO] [js] start\n"
        + "2026-12-01 10:00:06 [INFO] [svc] heartbeat\n"
        + "2026-12-01 10:01:00 [WARN] [svc] heartbeat\n"
        + "2026-12-01 10:09:00 [INFO] [js] start\n"
        + "2026-12-01 10:30:00 [INFO] [svc] start\n";
    const string Book = "table app from \"app.log\"\n  format \"{time:datetime} [{level}] [{writer}] {message}\"\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    static string Q(Workbook wb, string text) => wb.Embed(text).Replace("\r\n", "\n").Trim();

    static string Refused(string formula) => Assert.Throws<SyntaxException>(() => ExprParser.Parse(formula)).Message;

    // What only the book's own formulas call (of a pair, a compare, `line has`) is no function written by hand: each is
    // written one way, as the book's lines say it (DESIGN.md §11.307).
    [Theory]
    [InlineData("ended(next(time))", "`end` under a `pair`")]
    [InlineData("lineHas(message, \"x\")", "message line has \"x\"")]
    [InlineData("agree(照合)", "a `compare` is a check")]
    [InlineData("compared()", "`state`")]
    [InlineData("differing()", "`differs`")]
    public void What_only_the_book_calls_is_no_function_written_by_hand(string formula, string instead)
    {
        var said = Refused(formula);
        Assert.StartsWith("there is no function ", said);
        Assert.Contains(instead, said);
        // (The book's own still read them: a pair, a compare, `line has`.)
        ExprParser.Made(formula);
        Assert.Equal("lineHas", Assert.IsType<CallExpr>(ExprParser.Parse("message line has \"x\"").Root).Name);
    }

    [Fact]
    public void A_word_of_a_formula_is_no_unit()
    {
        Assert.Contains("is a word of a formula, not a unit", Refused("長さ in where"));
        Assert.IsType<CallExpr>(ExprParser.Parse("長さ in m").Root);
    }

    [Fact]
    public void What_an_aggregate_takes_last_comes_after_all_that_is_said_of_its_rows()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "id,組,量,上限\n1,a,10,20\n2,a,30,20\n3,b,50,60\n4,b,70,60\n5,b,90,60\n");
        var wb = new Workbook("table t from \"t.csv\"\n  key id\n"
            + "  col 中 = percentile(量 same 組, 50%)\n"
            + "  col 上 = percentile(量 where 量 >= 30 same 組, 100%)\n"
            + "  col 皆 = all(t where 量 > 0 same 組, 量 <= this.上限)\n"
            + "  col 大 = largest(t where 量 > 0 same 組, 量).id\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("t")!;
        string Cell(int row, string col) => wb.Format(wb.GetCell(t, row, t.Find(col)!));
        Assert.Equal(["20", "70"], new[] { Cell(0, "中"), Cell(2, "中") });
        Assert.Equal(["30", "90"], new[] { Cell(0, "上"), Cell(4, "上") });
        // (Of each row's own group, held against that row's limit: 30 is over 20, and 90 over 60.)
        Assert.Equal(["false", "false"], new[] { Cell(0, "皆"), Cell(2, "皆") });
        Assert.Equal(["2", "5"], new[] { Cell(1, "大"), Cell(3, "大") });
        // (Which percentile stood before the clauses, alone of the three; the condition of `all` before `by`.)
        Assert.Contains("percentile(COLUMN where …, 95%)", Refused("percentile(ms, 95% where ok)"));
        Assert.Contains("percentile(COLUMN same …, 95%)", Refused("percentile(ms, 50% same a)"));
        Assert.Contains("all(TABLE where … same …, CONDITION)", Refused("all(t where a > 1, b > 2 same c)"));
        // (With nothing said of the rows, as ever.)
        Assert.IsType<CallExpr>(ExprParser.Parse("percentile(ms, 95%)").Root);
        Assert.IsType<CallExpr>(ExprParser.Parse("percentile(ms by a, b sort t last 3, 95%)").Root);
    }

    [Fact]
    public void The_row_of_a_table_by_a_column_is_the_smallest_or_the_largest_and_no_first_by_a_sort()
    {
        var wb = Calc("  col 次まで = next(time by writer) - time\n"
            + "mark 長 = last(app where writer = \"svc\" sort 次まで)\n"
            + "pivot writer別 from app\n  rows writer\n  col 重 = last(level sort time)\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("takes no `sort`"));
        Assert.Contains("largest(app where …, 次まで)", said.Message);
        // (The value of a group by another column's order is no row of a table, and is written as it was.)
        Assert.Equal("INFO", Q(wb, "{{ writer別[\"svc\"].重 }}"));
        Assert.Contains("smallest(app where …, 次まで)", Q(wb, "{{ first(app sort 次まで).at }}"));
        // (Of several things asked with commas between them, the one that cannot be read is told what it was to be: of
        // the whole it was "unexpected ','".)
        Assert.Contains("cannot read 'percentile(app.次まで, 50% where writer = \"svc\")': in percentile(…) what is said of the rows comes before the comma",
            wb.Query("count(app), percentile(app.次まで, 50% where writer = \"svc\")"));
        Assert.Equal("app.log:4", Q(wb, "{{ largest(app where writer = \"svc\", 次まで).at }}"));
    }

    [Fact]
    public void Around_says_so_long_before_and_so_long_after_within_an_aggregate_as_a_question_does()
    {
        var wb = Calc("  col 近く = count(app around this.time before 6s after 1min)\n"
            + "  col 同じ = count(app where time >= this.time - 6s and time <= this.time + 1min)\n"
            + "  col 前だけ = count(app around this.time before 6s)\n"
            + "  col 後だけ = count(app where writer = \"js\" around this.time after 10min and level = \"INFO\")\n"
            + "mark 警告 = first(app where level = \"WARN\")\n"
            + "check all(app, 近く = 同じ)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("app")!;
        string Cell(int row, string col) => wb.Format(wb.GetCell(t, row, t.Find(col)!));
        // (Both ends are of it, and the row's own time: 10:00:00, :05, :06 and 10:01:00 about the first, a minute after it
        // to the tick; the same four about :06, with :00 six seconds before it; the row of 10:01:00 alone about itself.)
        Assert.Equal(["4", "4", "1"], new[] { Cell(0, "近く"), Cell(2, "近く"), Cell(3, "近く") });
        Assert.Equal(["1", "3", "1"], new[] { Cell(0, "前だけ"), Cell(2, "前だけ"), Cell(3, "前だけ") });
        Assert.Equal(["2", "2", "1"], new[] { Cell(0, "後だけ"), Cell(1, "後だけ"), Cell(4, "後だけ") });
        // (About a row, by its time; in a question as in the book.)
        Assert.Equal("5", Q(wb, "{{ count(app around 警告 before 1min after 9min) }}"));
        Assert.Contains("not both", Refused("count(t around this.x before 2s within 3s)"));
        Assert.Contains("around this.time before 2s after 5min", Refused("count(t around this.x)"));
        // (At the end of a table's `where` as of an aggregate's conditions: one way, DESIGN.md §11.298.)
        var line = Calc("table 近い from app\n  where level = \"WARN\" around first(app) within 10s\n");
        Assert.DoesNotContain(line.Diagnostics, d => d.Severity == Severity.Error);
        // (A line of its own under a table, as it was, is no word of a table.)
        var old = Calc("table 近い from app\n  around first(app) within 10s\n");
        Assert.Contains(old.Diagnostics, d => d.Code == "SR110");
        // (And a condition as any other, in a column too: DESIGN.md §11.406.)
        Assert.Equal("and", Assert.IsType<BinaryExpr>(ExprParser.Parse("x > 1 around first(app) within 10s").Root).Op);
    }

    // What starts is `start` wherever it is said: the rows of a pair, the row of a run (`runStart`), and the line a
    // section of a log starts with (DESIGN.md §11.285).
    [Fact]
    public void A_section_of_a_log_starts_with_a_line_as_a_pair_starts_with_a_row()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "setup.log"), ">>>  [Install - a]\n  line one\n<<<  [Exit status: SUCCESS]\n>>>  [Delete - b]\n!!! bad\n<<<  [Exit status: FAILURE]\n", new UTF8Encoding(false));
        const string head = "table 節 from \"setup.log\"\n";
        var wb = new Workbook(head + "  start \">>>  [{題}]\"\n  end \"<<<  [Exit status\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(2, wb.FindTable("節")!.RowCount);
        // (Written as a pair's, under a table that reads a file: told how each is written. Under a table of the book it
        // is a pair's alone.)
        Assert.Contains(new Workbook(head + "  start began = 題 has \"Install\"\n", dir).Diagnostics, d => d.Message.Contains("write the line a section starts with in quotes") && d.Message.Contains("pair NAME from TABLE"));
        Assert.Contains(new Workbook(head + "  start \">>>  [{題}]\"\ntable 写し from 節\n  start \">>>\"\n", dir).Diagnostics, d => d.Message.Contains("'start' belongs under pair"));
    }

    [Fact]
    public void An_order_is_said_as_it_goes_or_turned_around_and_never_as_asc()
    {
        // (`sort A asc` was read as `sort A` under a table and in a question, and refused in an aggregate.)
        var wb = Calc("  sort time asc\n");
        Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("`asc` is not written"));
        var book = Calc();
        Assert.Contains("`asc` is not written", book.Query("app show time, message sort time asc"));
        Assert.Contains("`asc` is not written", book.Query("app show n = count() by writer sort n asc"));
        Assert.Contains("no `asc`", Refused("rank(by a sort b asc)"));
        Assert.IsType<CallExpr>(ExprParser.Parse("rank(by a sort b desc)").Root);
        Assert.DoesNotContain("not written", book.Query("app show n = count() by writer sort n desc"));
    }

    // How a time is written is said after `datetime`, wherever a time is read: in a `format`, in `datetime(…, "…")`, and
    // of a column of a file, in quotes after its type (it was said of the first two alone, and of a column only that it
    // counts from 1970: such a column was read by a second column made of it). DESIGN.md §11.286.
    [Fact]
    public void How_a_time_is_written_is_said_after_datetime_of_a_column_of_a_file_too()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "events.csv"), "id,when,day,zoned\n1,12/17/2026 9:05:00 AM,17.12.2026,2026-12-17 09:05:00 +00:00\n2,12/17/2026 1:30:00 PM,18.12.2026,2026-12-17 13:30:00 +01:00\n");
        const string book = "table e from \"events.csv\"\n  key id\n  col when : datetime \"M/d/yyyy h:mm:ss tt\"\n  col day : date \"dd.MM.yyyy\"\n  col zoned : datetime \"yyyy-MM-dd HH:mm:ss zzz\"\n";
        var wb = new Workbook(book + "  col later = e[2].when - when\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(new DateTime(2026, 12, 17, 13, 30, 0), Assert.IsType<DateTimeValue>(wb.Evaluate("e[2].when")).T);
        Assert.Equal(new TimeSpan(4, 25, 0), Assert.IsType<SpanValue>(wb.Evaluate("e[1].later")).S);
        Assert.Equal(new DateOnly(2026, 12, 18), Assert.IsType<DateValue>(wb.Evaluate("e[2].day")).D);
        // Written with its zone: as its own clock shows it; told by the clock of the book's zone when the book says one.
        Assert.Equal(new DateTime(2026, 12, 17, 13, 30, 0), Assert.IsType<DateTimeValue>(wb.Evaluate("e[2].zoned")).T);
        var inZone = new Workbook("book\n  zone +09:00\n" + book, dir);
        Assert.Equal(new DateTime(2026, 12, 17, 21, 30, 0), Assert.IsType<DateTimeValue>(inZone.Evaluate("e[2].zoned")).T);
        Assert.Equal(new DateTime(2026, 12, 17, 18, 5, 0), Assert.IsType<DateTimeValue>(inZone.Evaluate("e[1].zoned")).T);

        // A cell written otherwise is said at the cell, with the way it should be written.
        File.WriteAllText(Path.Combine(dir, "odd.csv"), "id,when\n1,12/17/2026 9:05:00 AM\n2,2026-12-17 13:30:00\n");
        var odd = new Workbook("table o from \"odd.csv\"\n  key id\n  col when : datetime \"M/d/yyyy h:mm:ss tt\"\n  col hour = when.hour\n", dir);
        Assert.Contains(odd.Diagnostics, d => d.Code == "SR320" && d.Message.Contains("is not a time written as \"M/d/yyyy h:mm:ss tt\""));

        // Not so written: the way without its quotes, of what a formula makes, a way that says no year.
        string Said(string line) => string.Join(" | ", new Workbook("table e from \"events.csv\"\n  key id\n" + line + "\n", dir).Diagnostics.Where(d => d.Code == "SR218").Select(d => d.Message));
        Assert.Contains("how the column is written stands in quotes, col when : datetime \"M/d/yyyy h:mm:ss tt\"", Said("  col when : datetime M/d/yyyy h:mm:ss tt"));
        Assert.Contains("What a formula makes is made one in the formula: col t = datetime(…, \"M/d/yyyy\")", Said("  col t = when : datetime \"M/d/yyyy\""));
        Assert.Contains("\"h:mm:ss tt\" says no year (yyyy)", Said("  col when : datetime \"h:mm:ss tt\""));
        Assert.Contains("says no hour (HH): a column of days is `date \"…\"`", Said("  col when : datetime \"M/d/yyyy\""));
        // (A count from 1970 as before, a word after the type.)
        Assert.Empty(Said("  col id : datetime unix"));

        // What is typed into such a column from the preview is written the column's way: as it is when it is typed
        // so, and a time typed as Soro writes one turned into it.
        var whenType = wb.FindTable("e")!.Find("when")!.Type;
        var dayType = wb.FindTable("e")!.Find("day")!.Type;
        Assert.Equal("12/19/2026 8:00:00 AM", GridEditor.Normalize("12/19/2026 8:00:00 AM", whenType));
        Assert.Equal("12/19/2026 8:00:00 AM", GridEditor.Normalize("2026-12-19 08:00:00", whenType));
        Assert.Equal("19.12.2026", GridEditor.Normalize("19.12.2026", dayType));
        Assert.Equal("19.12.2026", GridEditor.Normalize("2026/12/19", dayType));
    }

    [Fact]
    public void A_format_reads_a_count_from_1970_as_a_column_of_a_file_and_datetime_do()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), "1700000000123 INFO started\n1700000060.5 WARN slow\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "sec.log"), "1700000060.5 WARN slow\n", new UTF8Encoding(false));
        const string book = "table l from \"app.log\"\n  format \"{time:datetime unixms} {level} {message}\"\ntable s from \"sec.log\"\n  format \"{time:datetime unix} {level} {message}\"\n";
        var wb = new Workbook(book, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (No zone said: by UTC's clock, as a column typed `datetime unixms` is.)
        Assert.Equal(new DateTime(2023, 11, 14, 22, 13, 20, 123), Assert.IsType<DateTimeValue>(wb.Evaluate("first(l).time")).T);
        Assert.Equal(new DateTime(2023, 11, 14, 22, 14, 20, 500), Assert.IsType<DateTimeValue>(wb.Evaluate("first(s).time")).T);
        var inZone = new Workbook("book\n  zone +09:00\n" + book, dir);
        Assert.Equal(new DateTime(2023, 11, 15, 7, 13, 20, 123), Assert.IsType<DateTimeValue>(inZone.Evaluate("first(l).time")).T);
        // (And in a pattern's group.)
        var byPattern = new Workbook("book\n  zone +09:00\ntable l from \"app.log\"\n  pattern \"^(?<time:datetime unixms>\\d+) (?<message>.*)$\"\n", dir);
        Assert.Equal(new DateTime(2023, 11, 15, 7, 13, 20, 123), Assert.IsType<DateTimeValue>(byPattern.Evaluate("first(l).time")).T);
    }

    // What a column is in one source of a table of several is a line that begins with its word, `of`, as a pivot's
    // column says which source it is of (`… of robot`). It began with the source's name: the one line of a book, but a
    // row, that no word began, and of a source named as a word of a table is, `note = at` could be read two ways.
    // DESIGN.md §11.287.
    [Fact]
    public void What_a_column_is_in_one_source_is_a_line_that_begins_with_of()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "t,m\n2026-12-01 10:00:00,x\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "at,msg\n2026-12-01 10:00:05,y\n");
        File.WriteAllText(Path.Combine(dir, "note.csv"), "at,msg\n2026-12-01 10:00:09,z\n");
        const string head = "table all from \"a.csv\" as a, \"b.csv\" as b, \"note.csv\" as note\n";
        var wb = new Workbook(head + "  col time\n    of a = t\n    of b, note = at\n  col message\n    note \"what each said\"\n    of a = m\n    of b, note = msg\n  sort time\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(3, wb.FindTable("all")!.RowCount);
        Assert.Equal("z", Assert.IsType<TextValue>(wb.Evaluate("last(all).message")).S);
        Assert.Equal(new DateTime(2026, 12, 1, 10, 0, 5), Assert.IsType<DateTimeValue>(wb.Evaluate("first(all where message = \"y\").time")).T);

        string Said(string lines) => string.Join(" | ", new Workbook(head + lines, dir).Diagnostics.Where(d => d.Code == "SR110").Select(d => d.Message));
        // A source the table has not; a source said twice; no `col` over the line; no formula.
        Assert.Contains("'c' is no source of 'all' (sources: a, b, note)", Said("  col time\n    of c = t\n"));
        Assert.Contains("what 'time' is in 'a' is said once", Said("  col time\n    of a = t\n    of a, b = at\n"));
        Assert.Contains("`of SOURCE = FORMULA`", Said("  col time\n    of a\n"));
    }

    // The text "" and an empty cell are one to `=`: `A = ""` was `A is empty` written a second way (DESIGN.md §11.320).
    [Theory]
    [InlineData("ended = \"\"", "ended is empty")]
    [InlineData("ended != \"\"", "ended is not empty")]
    [InlineData("\"\" = left(message, 3)", "left(message, 3) is empty")]
    public void The_text_of_nothing_is_asked_with_is_empty(string formula, string instead)
    {
        Assert.Contains(instead, Refused(formula));
        // As a value it stays: what a formula gives, and what a function is given.
        ExprParser.Parse("if(ended is empty, \"\", message)");
        ExprParser.Parse("replace(message, \"x\", \"\")");
    }

    // A day of the week has one spelling in a book, the one `.weekday` gives (DESIGN.md §11.320).
    [Fact]
    public void A_day_of_the_week_is_written_as_weekday_gives_it()
    {
        Assert.DoesNotContain(Calc("book\n  weekend Fri, Sat\n").Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains(Calc("book\n  weekend fri, sat\n").Diagnostics, d => d.Code == "SR110" && d.Message.Contains("weekend Sat, Sun"));
        var wb = Calc("book\n  weekend Fri, Sat\n");
        Assert.EndsWith("=> false", wb.Query("isWorkday(2027-01-08)").Trim());      // a Friday
        Assert.Contains("Fri", wb.Query("(2027-01-08).weekday"));
    }

    // A part of the lines of a file is from one line to another, `to`, as `during A to B` says it (DESIGN.md §11.320).
    [Fact]
    public void A_part_of_a_row_by_its_lines_is_from_one_to_another()
    {
        var wb = Calc();
        Assert.Contains("lines 1 to 3", wb.Query("app at \"app.log:1\" lines 1 to 3"));
        Assert.Contains("is written with `to`: … lines 1 to 3", wb.Query("app at \"app.log:1\" lines 1..3"));
    }

    // A place in a formula and in a question is a text, in quotes, one way in both (it was bare or quoted in a question,
    // and quoted alone in a formula beside it). A line of the book that names files, `mark at`, takes it bare as `from`
    // takes a file. DESIGN.md §11.321.
    [Fact]
    public void A_place_is_a_text_in_a_formula_and_a_question_alike()
    {
        var wb = Calc("mark at \"app.log:2\"\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.StartsWith("app.log:1, the row whole", wb.Query("app at \"app.log:1\""));
        Assert.EndsWith("=> 5", wb.Query("count(app after \"app.log:1\")").Trim());
        Assert.StartsWith("app: 5 of 6 rows", wb.Query("app after \"app.log:1\""));
        const string bare = "a place is written in quotes, as a text: \"app.log:1\"";
        Assert.Contains(bare, wb.Query("app at app.log:1"));
        Assert.Contains(bare, wb.Query("app after app.log:1"));
        Assert.Contains(bare, wb.Query("count(app after app.log:1)"));
        Assert.Contains(bare, wb.Query("app during app.log:1 to \"app.log:3\""));
    }
}
