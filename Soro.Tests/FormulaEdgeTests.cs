using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// What a formula cannot hold is said of its line, and the book goes on: a number too large, a day that is none, a formula
/// nested too deep. And what is cut from a formula is said as it is written, its parentheses with it.
/// </summary>
public class FormulaEdgeTests
{
    static Workbook Book(string text) => new(text, TestDirs.New());

    [Fact]
    public void An_expression_in_parentheses_is_cut_from_its_formula_with_them()
    {
        var f = ExprParser.Parse("(a + b) * 0.3");
        Assert.Equal("(a + b) * 0.3", f.Slice(f.Root));
        Assert.Equal("(a + b)", f.Slice(((BinaryExpr)f.Root).Left));
        var g = ExprParser.Parse("x >= (a + b) * 0.3");
        Assert.Equal("(a + b) * 0.3", g.Slice(((BinaryExpr)g.Root).Right));
    }

    [Fact]
    public void A_test_that_expects_a_formula_in_parentheses_reads_it_whole()
    {
        var wb = Book("""
            value 売上 = 100
            value 原価 = 60
            test "粗利率"
              expect (売上 - 原価) / 売上 = 40%
            """);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
    }

    [Fact]
    public void A_product_too_large_for_a_number_is_an_error_of_its_cell_and_the_book_goes_on()
    {
        var wb = Book("""
            table 板
              col 幅
              col 高さ
              col 面積 = 幅 * 高さ
              - 1000000000000000, 1000000000000000
              - 2, 3
            value 合計 = sum(板.幅)
            """);
        var t = wb.FindTable("板")!;
        Assert.IsType<ErrorValue>(wb.GetCell(t, 0, t.Find("面積")!));
        Assert.Equal(new NumberValue(6, Unit.None), wb.GetCell(t, 1, t.Find("面積")!));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR303" && d.Message.Contains("too large"));
    }

    [Fact]
    public void A_sum_too_large_for_a_number_is_an_error()
    {
        var wb = Book("""
            table 大
              col n
              - 70000000000000000000000000000
              - 70000000000000000000000000000
            value 合計 = sum(大.n)
            """);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR303" && d.Message.Contains("too large"));
    }

    [Theory]
    [InlineData("value x = 2027-０４")]                          // digits typed full width
    [InlineData("value x = 1234567890123456789012345678901")]   // more digits than a number holds
    [InlineData("value x = 20000000d")]                        // more years than a time holds
    [InlineData("value x = 2027-02-30")]                       // no day of the calendar
    [InlineData("value x = 2027-13-01")]
    public void What_a_formula_cannot_hold_is_an_error_of_its_line(string line)
    {
        var wb = Book(line + "\nvalue y = 1");
        Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Error && d.Line == 1);
        Assert.Equal(new NumberValue(1, Unit.None), wb.Evaluate("y"));
    }

    [Fact]
    public void A_formula_nested_too_deep_or_too_long_is_said_so_and_does_not_end_the_process()
    {
        var deep = Assert.Throws<SyntaxException>(() => ExprParser.Parse(new string('(', 5000) + "1" + new string(')', 5000)));
        Assert.Contains("nested too deeply", deep.Message);
        Assert.Throws<SyntaxException>(() => ExprParser.Parse(string.Concat(Enumerable.Repeat("not ", 5000)) + "true"));
        Assert.Throws<SyntaxException>(() => ExprParser.Parse(string.Concat(Enumerable.Repeat("- ", 5000)) + "1"));
        var lengthy = Assert.Throws<SyntaxException>(() => ExprParser.Parse(string.Join(" + ", Enumerable.Repeat("1", 100_000))));
        Assert.Contains("too long", lengthy.Message);
    }

    [Fact]
    public void A_formula_as_deep_and_as_long_as_is_let_is_calculated_on_a_small_stack()
    {
        // (A thread of the pool has a stack of 1 MB: the limits leave room for the calculation on one.)
        Value? got = null;
        var thread = new Thread(() =>
        {
            var wb = Book($"value a = {new string('(', 99)}1{new string(')', 99)} + {string.Join(" + ", Enumerable.Repeat("1", 499))}");
            got = wb.Evaluate("a");
        }, 1 << 20);
        thread.Start();
        thread.Join();
        Assert.Equal(new NumberValue(500, Unit.None), got);
    }

    [Fact]
    public void Two_times_a_ten_thousandth_of_a_second_apart_are_two_keys()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), "time,message\n2027-01-31 10:24:19.0931,a\n2027-01-31 10:24:19.0937,b\n");
        var wb = new Workbook("""
            table ログ from "log.csv"
              key time
            value 何通り = countDistinct(ログ.time)
            """, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR210");
        Assert.Equal(new NumberValue(2, Unit.None), wb.Evaluate("何通り"));
        var t = wb.FindTable("ログ")!;
        Assert.Equal("2027-01-31 10:24:19.093", wb.Format(wb.GetCell(t, 1, t.Find("time")!)));     // shown to the thousandth
    }


    [Theory]
    [InlineData("match(a, \"With exception: ([^\\\"]+)\")")]            // the text ends at \", and the last quote opens one
    [InlineData("match(a, \"(\\\"key\\\"[\\s\\S]{0,700})\")")]          // the \ of the second \" stands outside any text
    public void A_quote_written_with_a_backslash_is_answered_with_how_a_quote_is_written(string formula)
    {
        var said = Assert.Throws<SyntaxException>(() => ExprParser.Parse(formula));
        Assert.Contains("between backquotes", said.Message);
        Assert.Contains("\\x22", said.Message);
    }

    [Fact]
    public void A_name_a_table_of_many_columns_does_not_have_is_said_with_the_names_like_it_and_the_tables_that_have_it()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "wide.csv"), string.Join(",", Enumerable.Range(1, 60).Select(i => $"n{i}")) + ",content_text\n" + string.Join(",", Enumerable.Repeat("1", 61)) + "\n");
        var wb = new Workbook("table wide from \"wide.csv\"\ntable all\n  col content\n  - x\n", dir);
        var said = wb.Query("wide show n1 where content has \"x\"");
        Assert.Contains("like 'content': content_text", said);
        Assert.Contains("the first of 61: n1, n2,", said);
        Assert.DoesNotContain("n40", said);
        Assert.Contains("'content' is a column of 'all'", said);
        // (A table of few columns lists them all, as it did.)
        Assert.Contains("columns of 'all': content", wb.Query("all show content where nothing = 1"));
    }

    [Fact]
    public void Times_of_a_column_the_book_says_is_a_datetime_are_moved_to_the_zone_of_a_table_of_several_sources_too()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "ts,msg\n2026-12-08T09:44:21.551Z,utc\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "ts,msg\n2026-12-08T18:44:21.000+09:00,jst\n");
        // (With and without the type: the same.)
        foreach (var typed in new[] { "  col ts : datetime\n", "" })
        {
            var wb = new Workbook("table a from \"a.csv\"\n" + typed + "table b from \"b.csv\"\ntable all from a as a, b as b\n  zone +09:00\n  sort ts\n", dir);
            Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
            // (The two tables by themselves are of two zones, and the book says none at its margin: that alone is said.)
            Assert.Contains("under `book`: zone +09:00", Assert.Single(wb.Diagnostics, d => d.Code == "SR228").Message);
            var said = wb.Query("all show ts, msg");
            Assert.Contains("18:44:21.551", said);
            Assert.DoesNotContain("09:44:21", said);
            Assert.True(said.IndexOf("jst", StringComparison.Ordinal) < said.IndexOf("utc", StringComparison.Ordinal), said);
        }
        // (In one table, times of two zones are said, whether the book says the type or not.)
        File.WriteAllText(Path.Combine(dir, "c.csv"), "ts\n2026-12-08T09:44:21Z\n2026-12-08T18:44:22+09:00\n");
        Assert.Contains(new Workbook("table c from \"c.csv\"\n  col ts : datetime\n", dir).Diagnostics, d => d.Code == "SR228");
    }

    [Fact]
    public void A_condition_of_one_source_s_column_empty_in_the_rows_of_the_others_keeps_none_of_them()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "id,bad\n1,true\n2,false\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "id\n3\n");
        const string book = "table a from \"a.csv\"\ntable b from \"b.csv\"\ntable all from a as a, b as b\ntable those from all\n";
        foreach (var where in new[] { "a.bad", "a.bad ?? false" })
        {
            var so = new Workbook(book + $"  where {where}\n", dir);
            Assert.DoesNotContain(so.Diagnostics, d => d.Severity == Severity.Error);
            Assert.Equal(1, so.FindTable("those")!.RowCount);
        }
    }

    [Fact]
    public void After_and_before_of_an_aggregate_within_an_aggregate_are_told_by_the_row_that_asks()
    {
        // (Soro-Lab F0003 took `時刻` here for the row looked at, each row held against itself. It is the row of robot
        // that asks: one timeout has a cancel within a second of it, the other has none.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "robot.csv"), "time,message\n2027-01-01 10:00:00,timeout\n2027-01-01 11:00:00,timeout\n2027-01-01 12:00:00,other\n");
        File.WriteAllText(Path.Combine(dir, "uw.csv"), "time,message\n2027-01-01 10:00:00.500,cancel\n2027-01-01 12:30:00,cancel\n");
        var wb = new Workbook("table robot from \"robot.csv\"\ntable uw from \"uw.csv\"\n", dir);
        Assert.EndsWith("=> 1", wb.Query("count(robot where message has \"timeout\" and not any(uw where message has \"cancel\" after this.time - 1s before this.time + 1s))"));
    }

    [Fact]
    public void A_tag_read_by_how_it_begins_is_empty_where_the_line_writes_an_empty_bracket_at_its_place()
    {
        // (Soro-Lab F0010.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "r.log"),
            "2027-01-01T10:00:00+09:00 => [INFO] [Host] [Start] [robot-request-id=9f] [00-aa-01] with all three\n" +
            "2027-01-01T10:00:01+09:00 => [INFO] [Host] [Start] [] [00-bb-01] an empty one\n" +
            "2027-01-01T10:00:02+09:00 => [INFO] [Host] [Start] [00-cc-01] without it\n" +
            "2027-01-01T10:00:03+09:00 => [INFO] [Host] none of them\n");
        var wb = new Workbook("table r from \"r.log\"\n  format \"{time:datetime} => [{level:level}] [{writer}] [{操作}]? [robot-request-id={要求ID}]? [{トレース}]? {message}\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var r = wb.FindTable("r")!;
        string[] Of(string column) => [.. Enumerable.Range(0, r.RowCount).Select(i => wb.Format(wb.GetCell(r, i, r.Find(column)!)).Trim())];
        Assert.Equal(["with all three", "an empty one", "without it", "none of them"], Of("message"));
        Assert.Equal(["9f", "", "", ""], Of("要求ID"));
        Assert.Equal(["00-aa-01", "00-bb-01", "00-cc-01", ""], Of("トレース"));
    }

    [Fact]
    public void A_table_whose_where_names_a_mark_is_made_after_the_table_the_mark_reads()
    {
        // (Soro-Lab F0011: `where … after 途絶` under a table written before the pair the mark is a row of.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "r.csv"), "time,writer,message\n2027-01-01 10:00:00,a,one\n2027-01-01 10:00:10,a,two\n2027-01-01 12:00:00,a,Started\n2027-01-01 12:00:05,a,four\n2027-01-01 12:00:10,a,five\n");
        var wb = new Workbook("""
            value 窓 = 10min
            mark outage = largest(silences, 長さ)
            table 再開 from robot
              where message starts "Started" after outage within 3h
            table robot from "r.csv"
            pair silences from robot
              by writer
              time time
              gap 前 to 後 over 1h
              col 長さ = 後 - 前
            """, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var again = wb.FindTable("再開")!;
        Assert.Equal(1, again.RowCount);
        Assert.Equal("Started", wb.Format(wb.GetCell(again, 0, again.Find("message")!)).Trim());
    }

    [Fact]
    public void A_table_is_made_after_what_the_columns_it_reads_of_another_table_read()
    {
        // (2nd code review, F: `where 上限 > 1000` reads 上限, which reads 目標's 目安, which reads 売上. 目標 was waited
        // for, 売上 was not: 店舗 was made before it, and was told SR215 of a ring there is none of.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "stores.csv"), "店舗ID,名前\n1,A\n2,B\n");
        File.WriteAllText(Path.Combine(dir, "targets.csv"), "区分\nx\n");
        File.WriteAllText(Path.Combine(dir, "sales.csv"), "店舗ID,金額\n1,800\n2,700\n");
        var wb = new Workbook("""
            value 上限 = max(目標.目安)
            table 店舗 from "stores.csv"
              where 上限 > 1000
            table 目標 from "targets.csv"
              col 目安 = sum(売上.金額)
            table 売上 from "sales.csv"
              col 金額 : int
            """, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(2, wb.FindTable("店舗")!.RowCount);
    }

    [Fact]
    public void A_length_of_less_than_a_second_is_said_in_thousandths_the_nearest()
    {
        // (Soro-Lab F0013: `{{ median(遅れ) }}` of 119.54 ms was `0:00:00.119` in a sentence.)
        Assert.Equal("120ms", Workbook.SpanSaid(TimeSpan.FromMilliseconds(119.5372)));
        Assert.Equal("41ms", Workbook.SpanSaid(TimeSpan.FromMilliseconds(41)));
        Assert.Equal("0.12秒", Workbook.SpanSaid(TimeSpan.FromMilliseconds(119.5372), ["日", "時間", "分", "秒"]));
        Assert.Equal("0.25ms", Workbook.SpanSaid(TimeSpan.FromMilliseconds(0.25)));
        Assert.Equal("1s", Workbook.SpanSaid(TimeSpan.FromMilliseconds(999.7)));
        Assert.Equal("-120ms", Workbook.SpanSaid(TimeSpan.FromMilliseconds(-119.5372)));
        // (And as a clock writes it, the nearest thousandth, not cut off.)
        Assert.Equal("0:00:00.120", Workbook.SpanText(TimeSpan.FromMilliseconds(119.5372)));
        Assert.Equal("0:00:07.250", Workbook.SpanText(TimeSpan.FromMilliseconds(7250)));
        Assert.Equal("0:01:00", Workbook.SpanText(TimeSpan.FromMilliseconds(59999.6)));
    }

    [Fact]
    public void A_pivot_names_a_column_once_in_its_rows_and_not_in_its_across_too()
    {
        // (Random edits, number 75: `rows total, total` made two columns of one name, and the preview sorted by one
        // and showed the other, by how the book had come to be.)
        const string t = "table t\n  col a : text\n  col n : int\n  - x, 1\n  - y, 2\n\n";
        var twice = Book(t + "pivot p from t\n  rows a, a\n  col s = sum(n)\n");
        Assert.Contains("names 'a' twice", Assert.Single(twice.Diagnostics, d => d.Code == "SR225").Message);
        Assert.Equal(0, twice.FindTable("p")!.RowCount);
        var both = Book(t + "pivot p from t\n  rows a\n  across a\n  cell sum(n)\n");
        Assert.Contains("in `rows` and in `across`", Assert.Single(both.Diagnostics, d => d.Code == "SR225").Message);
        Assert.DoesNotContain(Book(t + "pivot p from t\n  rows a\n  col s = sum(n)\n").Diagnostics, d => d.Severity == Severity.Error);
    }

    [Fact]
    public void A_key_that_is_of_its_own_table_is_what_is_written_in_it()
    {
        // (Random edits, number 79: `key 科目` with `col 科目 : 科目表` under 科目表 itself. Its index read its keys as
        // cells, which are found by the index: begun again from within itself, "the key '#error' appears more than
        // once" said at each depth, and once more when the book was made from the version before.)
        const string book = "table 科目表\n  key 科目\n  col 科目 : 科目表\n  col 区分\n  - 原価, 費用\n  - 販管費, 費用\n\ntable 取引\n  col 科目 : 科目表\n  col 額 : int\n  - 原価, 10\n  - 交際費, 3\n";
        var wb = Book(book);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR210");
        // (A row is found by its key, and one that names no row says so, by what is written.)
        Assert.Equal("費用", wb.Format(wb.Evaluate("科目表[\"販管費\"].区分")).Trim());
        Assert.Contains("'交際費' is not in '科目表'", Assert.Single(wb.Diagnostics, d => d.Code == "SR310").Message);
        // (Two tables each keyed by the other's rows: no deeper.)
        var each = Book("table a\n  key k\n  col k : b\n  - x\n  - y\n\ntable b\n  key k\n  col k : a\n  - x\n  - z\n");
        Assert.DoesNotContain(each.Diagnostics, d => d.Code == "SR210");
        // (Made from the version before, after a change elsewhere: as opened anew.)
        var dir = TestDirs.New();
        var first = new Workbook(book, dir, null, default, null);
        string then = book + "\nvalue v = 1\n";
        Assert.Equal(Equivalence.Seen(new Workbook(then, dir)), Equivalence.Seen(new Workbook(then, dir, null, default, first)));
    }

    [Fact]
    public void A_table_in_a_ring_is_made_again_once_the_ring_is_undone()
    {
        // (Random edits, number 73: a pivot of a table that was then made from the pivot; written back as it was, the
        // pivot kept the rows of the ring, none, which had read nothing and so had not changed.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "id,kind\n1,x\n2,y\n3,x\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "id,kind\n4,y\n");
        const string pivot = "\npivot p from all\n  rows kind\n  col n = count()\n";
        string straight = "table all from \"a.csv\" as a, \"b.csv\" as b\n" + pivot, ring = "table all from \"a.csv\" as a, \"b.csv\" as b, p as c\n" + pivot;
        var first = new Workbook(straight, dir, null, default, null);
        Assert.Equal(2, first.FindTable("p")!.RowCount);
        var inRing = new Workbook(ring, dir, null, default, first);
        Assert.Contains(inRing.Diagnostics, d => d.Code == "SR215");
        var undone = new Workbook(straight, dir, null, default, inRing);
        Assert.Equal(Equivalence.Seen(new Workbook(straight, dir)), Equivalence.Seen(undone));
        Assert.Equal(2, undone.FindTable("p")!.RowCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_a_cell_is_while_a_column_of_times_is_looked_for_is_not_kept(bool askerFirst)
    {
        // (Random edits, number 66: a column that asks `after` of a table made from its own, which has no column of
        // times. The cells of the table made from it, read to find one, read the cell that asked, "depends on itself",
        // and kept that when the table that asked was calculated first: SR305 or SR216 by the order of the tables.)
        const string stock = "table stock\n  col 品番 : text\n  col 数 : int\n  col f = first(u where 品番 is not empty after this.品番).品番\n  - A, 1\n  - B, 2\n  - C, 3\n";
        const string made = "table t from stock as p, stock as q\ntable u from t\n";
        // (No value of the book reads the column: a value is worked out before the tables, and would ask from the far end.)
        var wb = new Workbook(askerFirst ? stock + made : made + stock, TestDirs.New());
        Assert.Equal("SR216", Assert.IsType<ErrorValue>(wb.Evaluate("max(u.f)")).Code);
        foreach (var name in new[] { "stock", "t", "u" })
        {
            var table = wb.FindTable(name)!;
            for (int r = 0; r < table.RowCount; r++) Assert.Equal("SR216", Assert.IsType<ErrorValue>(wb.GetCell(table, r, table.Find("f")!)).Code);
        }
    }

    [Fact]
    public void Times_written_in_two_zones_are_told_by_the_one_clock_the_book_says_and_said_when_it_says_none()
    {
        // (Soro-Lab F0003: a robot's log in +09:00 and a service's in Z. The cancel half a second after the first timeout
        // was nine hours from it, and the one found beside the second was of nine hours later.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "robot.csv"), "time,message\n2027-01-01T19:00:00.000+09:00,timeout\n2027-01-01T20:00:00.000+09:00,timeout\n");
        File.WriteAllText(Path.Combine(dir, "uw.csv"), "time,message\n2027-01-01T10:00:00.500Z,cancel\n2027-01-01T20:00:00.500Z,cancel\n2027-01-02T03:00:00+0100,cancel\n2027-01-02 12:00:00,cancel\n");
        const string tables = "table robot from \"robot.csv\"\n  col 近く = any(uw around this.time within 1s)\n  col 後 = (first(uw after this.time).time - time)\ntable uw from \"uw.csv\"\n";
        var wb = new Workbook("book\n  zone +09:00\n\n" + tables, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR228");
        var (robot, uw) = (wb.FindTable("robot")!, wb.FindTable("uw")!);
        string Cell(Workbook of, TableData t, int r, string column) => of.Format(of.GetCell(t, r, t.Find(column)!)).Trim();
        // (Each by the clock of +09:00: one written with Z, one with +0100, one with none, which is of it already.)
        Assert.Equal(["2027-01-01 19:00:00.500", "2027-01-02 05:00:00.500", "2027-01-02 11:00:00", "2027-01-02 12:00:00"], Enumerable.Range(0, 4).Select(r => Cell(wb, uw, r, "time")));
        Assert.Equal(["true", "false"], Enumerable.Range(0, 2).Select(r => Cell(wb, robot, r, "近く")));
        Assert.Equal(new SpanValue(TimeSpan.FromMilliseconds(500)), wb.GetCell(robot, 0, robot.Find("後")!));
        // (A zone under one table is of that table: its times by that clock.)
        // (`written` alone, in a file that writes other zones too, and no clock said to tell them by: refused, with the
        // line to write. A `zone` under the table was that clock too. DESIGN.md §11.490.)
        var under = new Workbook(tables + "  written Z\n", dir);
        Assert.Contains(under.Diagnostics, d => d.Code == "SR228" && d.Severity == Severity.Error && d.Message.Contains("Say it under `book`: zone Z"));
        Assert.Contains(new Workbook(tables + "  zone Z\n", dir).Diagnostics, d => d.Code == "SR110" && d.Message.Contains("`written Z` here"));
        // (The book's zone is the clock of the book: a table that says another says what its times without one are of,
        // and they are moved as the others are.)
        var both = new Workbook("book\n  zone +09:00\n\n" + tables + "  written Z\n", dir);
        Assert.DoesNotContain(both.Diagnostics, d => d.Code == "SR228");
        Assert.Equal(["2027-01-01 19:00:00.500", "2027-01-02 05:00:00.500", "2027-01-02 11:00:00", "2027-01-02 21:00:00"], Enumerable.Range(0, 4).Select(r => Cell(both, both.FindTable("uw")!, r, "time")));
        // (No zone said: nothing is moved, and it is said once, with the line to write.)
        File.WriteAllText(Path.Combine(dir, "uw.csv"), "time,message\n2027-01-01T10:00:00.500Z,cancel\n2027-01-01T20:00:00.500Z,cancel\n");
        var none = new Workbook(tables, dir);
        Assert.Equal("2027-01-01 10:00:00.500", Cell(none, none.FindTable("uw")!, 0, "time"));
        var said = Assert.Single(none.Diagnostics, d => d.Code == "SR228");
        Assert.Contains("'robot' are written in +09:00 and those of 'uw' in Z", said.Message);
        Assert.Contains("is 9 hours from the moment it is", said.Message);
        Assert.Contains("under `book`: zone +09:00", said.Message);
        // (Two tables of one zone: nothing to say.)
        File.WriteAllText(Path.Combine(dir, "uw.csv"), "time,message\n2027-01-01T19:00:00.500+09:00,cancel\n");
        Assert.DoesNotContain(new Workbook(tables, dir).Diagnostics, d => d.Code == "SR228");
    }

    [Fact]
    public void Around_within_in_an_aggregate_is_the_rows_no_further_than_that_on_either_side()
    {
        // (Soro-Lab F0004: written twice, `any(… after 時刻 within …) or any(… before 時刻 within …)`, which also leaves
        // out a row of the very time.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "robot.csv"), "time,message\n2027-01-01 10:00:00,timeout\n2027-01-01 11:00:00,timeout\n2027-01-01 12:00:00,timeout\n2027-01-01 13:00:00,timeout\n");
        File.WriteAllText(Path.Combine(dir, "uw.csv"), "time,message\n2027-01-01 09:59:59.950,cancel\n2027-01-01 11:00:00.100,cancel\n2027-01-01 12:00:00,cancel\n2027-01-01 13:00:00.101,cancel\n");
        var wb = new Workbook("table robot from \"robot.csv\"\n  col 近く = any(uw where message has \"cancel\" around this.time within 100ms)\n  col 数 = count(uw around this.time within 1h)\ntable uw from \"uw.csv\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var robot = wb.FindTable("robot")!;
        Assert.Equal(["true", "true", "true", "false"], Enumerable.Range(0, 4).Select(r => wb.Format(wb.GetCell(robot, r, robot.Find("近く")!)).Trim()));
        // (A row an hour away to the tick is among them; one a tenth of a second further is not.)
        Assert.Equal(["1", "2", "2", "2"],Enumerable.Range(0, 4).Select(r => wb.Format(wb.GetCell(robot, r, robot.Find("数")!)).Trim()));
        // (In a question, within the brackets of an aggregate; the question's own `around` stays what it was.)
        Assert.EndsWith("=> 3", wb.Query("count(robot where any(uw around this.time within 100ms))"));
        Assert.Contains("2 rows", wb.Query("uw around 2027-01-01 11:30:00 within 31min"));
        // (How far is always said; and what is no length of time is no `within`.)
        var none = Assert.Throws<SyntaxException>(() => ExprParser.Parse("count(uw around time)"));
        Assert.Contains("around this.time within 100ms", none.Message);
        var wrong = new Workbook("table robot from \"robot.csv\"\n  col 数 = count(uw around this.time within 3)\ntable uw from \"uw.csv\"\n", dir);
        Assert.Equal("SR303", Assert.IsType<ErrorValue>(wrong.GetCell(wrong.FindTable("robot")!, 0, wrong.FindTable("robot")!.Find("数")!)).Code);
    }

    [Fact]
    public void A_log_whose_lines_with_a_time_end_in_a_bracket_alone_is_said_so_when_it_is_looked_at()
    {
        // (Soro-Lab F0008: the errors of a log were a line with the time and `{`, the JSON under it; by the first line of
        // each they were one group, `{`.)
        var dir = TestDirs.New();
        var log = new System.Text.StringBuilder();
        for (int i = 0; i < 6; i++)
        {
            log.Append($"2027-01-01 10:00:0{i}.000 [Info] started job {i}\n");
            if (i % 2 == 1) log.Append($"2027-01-01 10:00:0{i}.500 [Error] {{\n  \"message\": \"Request to host{i} failed\",\n  \"code\": 500\n}}\n");
        }
        File.WriteAllText(Path.Combine(dir, "worker.log"), log.ToString());
        string said = Inspector.Describe(Path.Combine(dir, "worker.log"));
        Assert.Contains("3 of 9 lines with a time end in `{` alone (the first: line 3)", said);
        // (What it says to write reads the lines under the bracket.)
        var format = System.Text.RegularExpressions.Regex.Match(said, "(?m)^  (format|pattern) .*$").Value;
        var wb = new Workbook($"table w from \"worker.log\"\n{format}\n  col 文 = match(message, \"message\\x22: *\\x22([^\\x22]*)\")\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var w = wb.FindTable("w")!;
        Assert.Equal("Request to host1 failed", wb.Format(wb.GetCell(w, 2, w.Find("文")!)).Trim());
        // (A log with none says nothing of it.)
        File.WriteAllText(Path.Combine(dir, "plain.log"), "2027-01-01 10:00:00.000 [Info] a {x}\n2027-01-01 10:00:01.000 [Info] b\n");
        Assert.DoesNotContain("alone (the first", Inspector.Describe(Path.Combine(dir, "plain.log")));
    }

    [Fact]
    public void The_columns_of_a_question_written_with_col_twice_are_answered_with_the_comma()
    {
        var wb = Book("table t\n  col a\n  - 1\n");
        Assert.Contains("a comma stands between its columns", wb.Query("t col x = a * 2 col y = a * 3 show x, y"));
        Assert.Contains("3", wb.Query("t col x = a * 2, y = a * 3 show x, y"));
    }

    [Fact]
    public void Ended_written_by_hand_is_no_function_and_nothing_is_thrown()
    {
        // (Only a pair's lines call it: written by hand, with any number of values, it is refused as it is read. §11.307.)
        var wb = Book("value a = ended()\nvalue b = ended(1, 2)\nvalue c = 1");
        Assert.Equal(2, wb.Diagnostics.Count(d => d.Code == "SR111" && d.Message.Contains("there is no function ended(…)")));
        Assert.Equal(new NumberValue(1, Unit.None), wb.Evaluate("c"));
    }

    [Fact]
    public void Values_that_are_not_equal_are_counted_apart_one_yen_and_one_dollar()
    {
        var wb = Book("""
            table 払い
              col 円払い : 円
              col ドル払い : ドル
              col 額 = if(円払い is not empty, 円払い, ドル払い)
              - 1,
              - , 1
              - 1,
            value 何通り = countDistinct(払い.額)
            unit 円
            unit ドル
            """);
        Assert.Equal(new NumberValue(2, Unit.None), wb.Evaluate("何通り"));
    }

    [Fact]
    public void A_sum_of_nothing_before_them_does_not_let_two_units_be_added_up()
    {
        var wb = Book("""
            table 無
              col n
            table 払い
              col 円払い : 円
              col ドル払い : ドル
              col 額 = if(円払い is not empty, 円払い, if(ドル払い is not empty, ドル払い, sum(無.n)))
              - ,
              - 1,
              - , 1
            value 合計 = sum(払い.額)
            unit 円
            unit ドル
            """);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR302" && d.Message.Contains("cannot mix"));
    }

    [Fact]
    public void A_formula_of_a_column_declared_int_that_gives_no_whole_number_is_an_error()
    {
        var wb = Book("""
            table 班
              col 合計
              col 人数 = 合計 / 3 : int
              - 10
              - 9
            """);
        var t = wb.FindTable("班")!;
        Assert.Equal("SR320", Assert.IsType<ErrorValue>(wb.GetCell(t, 0, t.Find("人数")!)).Code);
        Assert.Equal(new NumberValue(3, Unit.None), wb.GetCell(t, 1, t.Find("人数")!));
    }


    [Fact]
    public void The_most_of_years_is_a_year_whether_the_chunks_of_a_file_or_its_rows_are_gone_through()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "s.csv"), "日付,金額\n2026-03-01,100\n2027-05-01,200\n");
        var wb = new Workbook("""
            table 売上 from "s.csv"
              col 年 = 日付.year
            value 最大 = max(売上.年)
            value 行ごと = max(売上.年 where 金額 > 0)
            """, dir);
        Assert.Equal("2027", wb.Format(wb.Evaluate("最大")));       // added up by the file's chunks
        Assert.Equal("2027", wb.Format(wb.Evaluate("行ごと")));     // row by row
    }


    [Fact]
    public void A_sum_by_a_column_of_days_and_times_mixed_or_with_a_failed_cell_is_looked_up_not_searched_for_on_every_row()
    {
        const int Rows = 6000;
        var dir = TestDirs.New();
        // 日: a day on even rows, the same day at midnight as a time on odd ones (Equal has them the same).
        File.WriteAllText(Path.Combine(dir, "log.csv"), "日,量\n" + string.Concat(Enumerable.Range(0, Rows).Select(i => $"{(i % 2 == 0 ? $"2027-01-{i % 3 + 1:00}" : $"2027-01-{i % 3 + 1:00} 00:00:00")},1\n")));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var wb = new Workbook("""
            table ログ from "log.csv"
              col 日 : text
              col 時 = if(日 has ":", datetime(日), date(日))
              col 同じ日 = sum(ログ.量 same 時)
              col 壊れ = if(量 = 1 and 日 = "2027-01-02", 1 / 0, 量)
              col 壊れた日 = sum(ログ.量 same 壊れ)
            """, dir);
        var t = wb.FindTable("ログ")!;
        // Each day's rows, a day or a time at its midnight: a third of them.
        Assert.Equal(new NumberValue(Rows / 3, Unit.None), wb.GetCell(t, 0, t.Find("同じ日")!));
        Assert.Equal(new NumberValue(Rows / 3, Unit.None), wb.GetCell(t, Rows - 1, t.Find("同じ日")!));
        // A cell of the column matched by failed: every row says so, as the search row by row says it.
        Assert.Equal("SR304", Assert.IsType<ErrorValue>(wb.GetCell(t, 0, t.Find("壊れた日")!)).Code);
        for (int r = 0; r < Rows; r++) { wb.GetCell(t, r, t.Find("同じ日")!); wb.GetCell(t, r, t.Find("壊れた日")!); }
        // (Looked up: the rows times the rows, searched, took minutes.)
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 20);
    }


    [Theory]
    [InlineData("1,200", true, 1200)]
    [InlineData("1,200,000.5", true, 1200000.5)]
    [InlineData("-12,345", true, -12345)]
    [InlineData("1,5", false, 0)]
    [InlineData("12,34,567", false, 0)]
    [InlineData("1200", true, 1200)]
    public void A_comma_in_a_number_puts_its_digits_in_threes_and_nothing_else(string text, bool read, decimal value)
    {
        Assert.Equal(read, Workbook.TryNumber(text, out var n));
        if (read) Assert.Equal(value, n);
    }
}
