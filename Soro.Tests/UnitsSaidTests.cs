using System.Text;

namespace Soro.Tests;

/// <summary>
/// A unit is a name of the book, said before it is written: `unit 円` at the margin, and with how many of another one
/// of it is, `unit 人月 = 20人日`. The SI's units, the litre and the words of time need no line. And `level` is a type.
/// DESIGN.md §11.489.
/// </summary>
public class UnitsSaidTests
{
    static Workbook Book(string text) => new(text, TestDirs.New());

    static string Said(Workbook wb) => string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}"));

    static string V(Workbook wb, string name) => wb.Values.First(v => v.Name == name).Value is var v && v is ErrorValue e ? e.Code + ": " + e.Message : wb.Format(wb.Values.First(x => x.Name == name).Value);

    [Fact]
    public void A_unit_the_book_says_is_written_and_one_nobody_said_is_refused_wherever_it_is_written()
    {
        var wb = Book("unit 円\nunit 人日\nvalue 予算 = 450万円\ntable 明細\n  key 項目\n  col 工数 : 人日\n  col 単価 : 円/人日\n  col 金額 = 工数 * 単価\n  - 設計, 12, 80000\n");
        Assert.Empty(wb.Diagnostics);
        Assert.Equal("4,500,000 円", V(wb, "予算"));
        Assert.Equal("960,000 円", wb.Format(wb.GetCell(wb.FindTable("明細")!, 0, wb.FindTable("明細")!.Find("金額")!)));

        // After a number, in a value and in a column of a table of no rows (the formula is so whatever its rows are).
        var number = Book("unit 円\nvalue 手数料 = 100園\ntable t\n  col a : 円\n  col b = a + 1園\n");
        Assert.Contains("SR201 line 2: value '手数料': unknown unit '園' in '100園'. A unit of the book's own is said at the margin, `unit 園` (the book's units: 円)", Said(number));
        Assert.Contains("unknown unit '園' in '1園'", Said(number));
        // As a type: the column is read as numbers of it all the same, and the line alone is said.
        var typed = Book("unit 円\ntable t\n  col a : 円\n  col b : 園\n  col c : 円/件\n  - 1, 2, 3\n");
        Assert.Equal(["SR218", "SR218"], typed.Diagnostics.Select(d => d.Code));
        Assert.Contains("'園' is not a unit the book says, nor a type", Said(typed));
        Assert.Contains("'件' is not a unit the book says (in '円/件')", Said(typed));
        // After `in`, and in what a question asks.
        Assert.Contains("unknown unit 'ドル'. A unit of the book's own", Said(Book("unit 円\nvalue v = 100円 in ドル\n")));
        // (One it may have been: asked once, with no point after the question. Not the unit whose own line writes it.)
        Assert.Contains("unknown unit '万円': did you mean '円'? A unit of the book's own", Said(Book("unit 円\nvalue v = 100円 in 万円\n")));
        Assert.Contains("unknown unit '人日' in `unit 人月 = 20人日`. A unit of the book's own", Said(Book("unit 人月 = 20人日\n")));
        Assert.Contains("unknown unit '園'", wb.Query("100園 + 予算"));
        Assert.Contains("4,500,100 円", wb.Query("100円 + 予算"));
        // (A book that cannot be read: not written by a proposal, nor exported.)
        Assert.All(number.Diagnostics.Concat(typed.Diagnostics), d => Assert.StartsWith("SR2", d.Code));
    }

    [Theory]
    [InlineData("12cm", "12 cm")]
    [InlineData("3mg/L", "3 mg/L")]
    [InlineData("2kPa * 3m²", "6 kPa·m²")]
    [InlineData("90s", "0:01:30")]
    [InlineData("5ms + 5ms", "0:00:00.010")]
    [InlineData("3kWh / 2", "1.5 kWh")]
    public void What_Soro_knows_by_itself_needs_no_line(string formula, string comes)
    {
        var wb = Book($"unit kWh = 3600000J\nvalue v = {formula}\n");
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(comes, V(wb, "v"));
    }

    [Theory]
    [InlineData("integer", "'integer' is not a type: a whole number is `int`")]
    [InlineData("string", "'string' is not a type: words are `text`")]
    [InlineData("double", "'double' is not a type: a number is `number`")]
    [InlineData("time", "'time' is not a type: a time of day alone is no type")]
    [InlineData("boolean", "'boolean' is not a type: true or false is `bool`")]
    public void What_another_language_calls_a_type_is_no_unit_of_that_name(string type, string says)
    {
        var wb = Book($"table t\n  col a : {type}\n  - 1\n");
        Assert.Contains(says, Assert.Single(wb.Diagnostics, d => d.Code == "SR218").Message);
    }

    [Fact]
    public void A_unit_said_as_so_many_of_another_is_turned_by_in()
    {
        var wb = Book("""
            unit 円
            unit 人日
            unit 人月 = 20人日
            unit 人年 = 12人月
            unit コマ = 90min
            unit ノット = 1852m/h
            value 月 = 3人月 in 人日
            value 年 = 0.5人年 in 人日
            value 逆 = 30人日 in 人月
            value 単価 = 80万円/人月 in 円/人日
            value 授業 = 2コマ in h
            value 速さ = 10ノット in km/h
            check 月 = 60人日
            check 3人月 in 人日 > 50人日
            """);
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(["60 人日", "120 人日", "1.5 人月", "40,000 円/人日", "3 h", "18.52 km/h"], new[] { "月", "年", "逆", "単価", "授業", "速さ" }.Select(n => V(wb, n)));
        // A type checks a unit and does not change it, as ever; what is not of a kind says what the margin may say.
        Assert.Contains("cannot compare a number in 人月 with a number in 人日", Said(Book("unit 人日\nunit 人月 = 20人日\ncheck 3人月 = 60人日\n")));
        Assert.Contains("the book does not say how many 人日 that is: '人月' is a unit of its own kind. Where one 人月 is so many 人日, say so at the margin (unit 人月 = <how many>人日)",
            Said(Book("unit 人日\nunit 人月\nvalue v = 3人月 in 人日\n")));
        // (The line it says is of the two units asked about, and of one that only one of them is made of: it was
        // `unit 円 = 20人日` of 人月 and 円, and of 円/人月 and 円/人日 the 円 both have.)
        Assert.Contains("'円' is a unit of its own kind. Where one 円 is so many 人月, say so at the margin (unit 円 = <how many>人月)",
            Said(Book("unit 円\nunit 人日\nunit 人月 = 20人日\nvalue v = 3人月 in 円\n")));
        Assert.Contains("'人月' is a unit of its own kind. Where one 人月 is so many 人日, say so at the margin (unit 人月 = <how many>人日)",
            Said(Book("unit 円\nunit 人日\nunit 人月\nvalue v = 80万円/人月 in 円/人日\n")));
        Assert.Contains("which is not of the kind of m", Said(Book("value v = 3kg in m\n")));
    }

    [Theory]
    [InlineData("unit m", "SR110", "'m' is a unit Soro knows")]
    [InlineData("unit kg = 1000g", "SR110", "'kg' is a unit Soro knows")]
    [InlineData("unit 円/人日", "SR110", "'円/人日' is made of units, and is said by saying each: unit 円, unit 人日")]
    [InlineData("unit CO2", "SR110", "ends in a digit, which after a unit is its power")]
    [InlineData("unit 3個", "SR110", "is not a unit's name")]
    [InlineData("unit where", "SR110", "'where' is a word of a formula, not a unit")]
    [InlineData("unit", "SR110", "write: unit NAME")]
    [InlineData("unit 箱 = 12", "SR110", "a number with its unit: unit 箱 = 20人日")]
    [InlineData("unit 箱 = 個", "SR110", "a number with its unit")]
    [InlineData("unit 箱 = 0個", "SR110", "more than nothing of another unit")]
    [InlineData("unit 箱 = 2箱", "SR110", "'箱' is said by itself")]
    [InlineData("unit 箱 = 12個\nunit 箱 = 10個\nunit 個", "SR110", "the unit '箱' is said twice, as two things (`unit 箱 = 12個`)")]
    [InlineData("unit 箱 = 12個", "SR201", "unknown unit '個' in `unit 箱 = 12個`")]
    [InlineData("unit 甲 = 2乙\nunit 乙 = 3甲", "SR305", "the unit '甲' is said by itself, through the units it is so many of")]
    [InlineData("unit 明細\ntable 明細\n  col a : int\n", "SR202", "'明細' is a table and a unit")]
    public void What_a_unit_line_cannot_say_is_said(string lines, string code, string says)
    {
        var wb = Book(lines + "\n");
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Severity == Severity.Error && d.Message.Contains(says));
    }

    [Fact]
    public void A_unit_said_twice_the_same_is_one_and_a_book_used_brings_its_units()
    {
        Assert.Empty(Book("unit 円\nunit 円\nunit 箱 = 12個\nunit 個\nunit 箱 = 12個\nvalue v = 2箱 in 個\n").Diagnostics);
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "common.soro"), "unit 円\nunit 人日\nunit 人月 = 20人日\ntable 単価表\n  key 役割\n  col 単価 : 円/人日\n  - 設計, 80000\n", new UTF8Encoding(false));
        var wb = new Workbook("use \"common.soro\"\nunit 円\nvalue 計 = 単価表[\"設計\"].単価 * (1人月 in 人日)\n", dir);
        Assert.Empty(wb.Diagnostics);
        Assert.Equal("1,600,000 円", V(wb, "計"));
        // (Said as two things by the two books: which is meant is not guessed.)
        Assert.Contains(new Workbook("use \"common.soro\"\nunit 人月 = 18人日\n", dir).Diagnostics, d => d.Code == "SR110" && d.Message.Contains("the unit '人月' is said twice, as two things"));
    }

    [Fact]
    public void Level_is_a_type_of_a_column_read_as_level_writes_one()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), "id,lv,text\n1,ERROR,a\n2,Information,b\n3,W,c\n4,VERBOSE1,d\n5,,e\n6,Aaa,f\n", new UTF8Encoding(false));
        var wb = new Workbook("table logs from \"log.csv\"\n  key id\n  col lv : level\n  col again = lower(lv) : level\n  subset bad where lv >= \"Warn\"\n", dir);
        Assert.Empty(wb.Diagnostics);
        var t = wb.FindTable("logs")!;
        string[] Column(string name) => [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find(name)!)))];
        // (Another text stays, as level() leaves it; an empty cell is empty.)
        Assert.Equal(["Error", "Info", "Warn", "Trace", "", "Aaa"], Column("lv"));
        Assert.Equal(["Error", "Info", "Warn", "Trace", "", "aaa"], Column("again"));
        Assert.Contains("=> 2", wb.Query("count(logs where lv >= \"Warn\")"));
        Assert.Contains("=> \"Error\"", wb.Query("max(logs.lv where lv != \"Aaa\")"));
        Assert.Equal("level", t.Find("lv")!.Type.ToString());
        // What is no text is not made one by the type.
        Assert.Contains("'n' is declared level, but its formula gives", Said(new Workbook("table logs from \"log.csv\"\n  col n = 1 : level\n", dir)));
    }

    [Theory]
    [InlineData("value v = 3m * 2m : m²", "6 m²", "")]
    [InlineData("value v = 450万円 : 円", "4,500,000 円", "")]
    [InlineData("value v = 1 / 4 : %", "25%", "")]
    [InlineData("value v = 7 : int", "7", "")]
    [InlineData("value v = 90s : s", "90 s", "")]
    [InlineData("value v = 2027-01-05 10:30:00 : datetime", "2027-01-05 10:30:00", "")]
    [InlineData("value v = \"a: b\" + \"c\" : text", "a: bc", "")]
    [InlineData("value v = 3m * 2m : m", "", "SR302: value 'v': 'v' is declared m, but its formula gives a number in m²")]
    [InlineData("value v = 20cm : m", "", "A type checks a unit and does not change it: write (20cm) in m")]
    [InlineData("value v = 7 / 2 : int", "", "SR320: value 'v': 'v' is declared int, but its formula gives 3.5")]
    [InlineData("value v = 1円 : 園", "", "SR218: '園' is not a unit the book says")]
    [InlineData("value v = 1 : integer", "", "SR218: 'integer' is not a type: a whole number is `int`")]
    [InlineData("value v = first(t) : t", "", "SR218: 't' is a table: after a value's formula stands a type or a unit")]
    [InlineData("value v = 1 :", "", "SR110: after `:`, what the value must be")]
    [InlineData("value v : 円 = 450万円", "", "SR110: a value's type stands after its formula, as a calculated column's: value v = 450万円 : 円")]
    public void A_value_says_its_type_after_its_formula_as_a_column_does(string line, string comes, string says)
    {
        var wb = Book($"unit 円\ntable t\n  col a : int\n  - 1\n{line}\n");
        if (says.Length == 0)
        {
            Assert.Empty(wb.Diagnostics);
            Assert.Equal(comes, V(wb, "v"));
        }
        else Assert.Contains(says, string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));
    }

    // What a writer of the grammar as it is now writes where it does not stand, found by writing books from the guide
    // alone after the review of 2026-12-27: each was said as something else (DESIGN.md §11.504).
    [Fact]
    public void What_is_written_where_it_does_not_stand_is_said_with_where_it_does()
    {
        // A column's type before its formula: it was "'円 = a * 2' is not a unit".
        Assert.Contains("a calculated column's type stands after its formula: col b = a * 2 : 円", Said(Book("unit 円\ntable t\n  col a : 円\n  col b : 円 = a * 2\n  - 1\n")));
        Assert.Empty(Book("table t\n  col a : datetime \"yyyy=MM=dd\"\n  - 2027=01=05\n").Diagnostics.Where(d => d.Code == "SR110"));
        // A note under a subset: it was read as a column's, "write: col NAME : TYPE, or col NAME = EXPRESSION". It is the
        // subset's, said where the subset is (DESIGN.md §11.506); a column's stays the column's.
        var noted = Book("table t\n  col a : int\n    note \"a number\"\n  subset big where a > 1\n    note \"the big ones\"\n    subset huge where a > 5\n      note \"the huge\"\n  - 1\n  - 7\n");
        Assert.Empty(noted.Diagnostics);
        Assert.Equal(("the big ones", "the huge", "a number"), (noted.FindTable("big")!.Decl.Note, noted.FindTable("huge")!.Decl.Note, noted.FindTable("t")!.Find("a")!.Decl!.Note));
        Assert.Null(noted.FindTable("t")!.Decl.Note);
        Assert.Contains("subset big: 1 rows from t\n  (the big ones)", TextReport.Render(noted).Replace("\r\n", "\n"));
        // (Taken away, with the book before to make this one from: the note is gone.)
        Assert.Null(new Workbook("table t\n  col a : int\n  subset big where a > 1\n  - 1\n  - 7\n", TestDirs.New(), previous: noted).FindTable("big")!.Decl.Note);
        // A formula that goes on over the next line with no bracket open: said under the line that was to go on.
        Assert.Contains("a line goes on over the next only where it ends with a bracket open", Said(Book("table t\n  col a : int\n  col b = a +\n      a\n  - 1\n")));
        Assert.DoesNotContain("goes on over the next", Said(Book("table t\n  col a : int\n  colour b\n  - 1\n")));
        // A chart's title on its first line, as a page's is: so it is written (DESIGN.md §11.505).
        var titled = Book("table t\n  key k\n  col a : int\n  - x, 1\nchart c \"題 from here\" from t\n  kind bar\n  y a\n");
        Assert.Empty(titled.Diagnostics);
        Assert.Equal(("c", "題 from here", "t"), (titled.Charts[0].Name, titled.Charts[0].Title, titled.Charts[0].Source));
        Assert.Contains("write: chart NAME from TABLE (chart NAME \"TITLE\" from TABLE", Said(Book("table t\n  key k\n  col a : int\n  - x, 1\nchart c \"題\"\n  kind bar\n  y a\n")));
        // A function that is none: those its name begins are offered first (`countn` was `count`, by the fix too).
        Assert.Contains("unknown function 'countn': did you mean countNumbers or count?", Said(Book("table t\n  col a : int\n  col b = countn(a)\n  - 1\n")));
        // What `list` does not take, said of `list`.
        Assert.Contains("list(…) puts `, ` between the values and takes nothing after a comma", Said(Book("table t\n  col a : int\n  col b = list(a, \";\")\n  - 1\n")));
        Assert.Contains("list(…) lists the values of all its rows", Said(Book("table t\n  col a : int\n  col b = list(a sort a last 2)\n  - 1\n")));
        // A unit named as a number's 万 and a unit: it is those ten thousand, or `450万円` and `: 万円` are two things.
        Assert.Contains("in a number 万 is 10,000 (450万円 is 450 × 10,000 円): a unit '万円' is as many of them, unit 万円 = 10000円", Said(Book("unit 円\nunit 万円\n")));
        Assert.Contains("unit 万円 = 10000円", Said(Book("unit 円\nunit 万円 = 100円\n")));
        var man = Book("unit 円\nunit 万円 = 10000円\nvalue v = 450万円 in 万円\nvalue w = 1万円 + 5000円\n");
        Assert.Empty(man.Diagnostics);
        Assert.Equal(("450 万円", "15,000 円"), (V(man, "v"), V(man, "w")));
        // All its columns hidden: said at the table, not at line 0, where no `hide` line hides them.
        Assert.Contains("SR205 line 1", Said(Book("table t\n  hidden col a : int\n  - 1\n")));
        // A text refused that is kept says one thing of what to send next, not two.
        var path = Path.Combine(TestDirs.New(), "new.soro");
        var (ok, said) = BookWriter.Propose(path, "table x from\n" + string.Concat(Enumerable.Repeat("// a line\n", 20)), null, 5);
        Assert.False(ok);
        Assert.Contains("there is no file yet (how to fix the text is said under these)", said);
        Assert.Contains("give `edits` with `draft: true`", said);
        Assert.DoesNotContain("give the whole `text` again", said);
    }

    [Fact]
    public void A_value_found_by_a_solve_and_one_given_by_a_scenario_keep_their_type()
    {
        Assert.Equal("value 人数 = 12人 : 人 // 体制", Solver.Line("value 人数 = 3人 : 人 // 体制", "12人"));
        Assert.Equal("value 率 = 55%", Solver.Line("value 率 = 60%", "55%"));
        var wb = Book("unit 円\nvalue 売上 = 1000万円 : 円\nvalue 利益 = 売上 * 10% : 円\nscenario 強気\n  given 売上 = 1200万円\ntest 型\n  given 売上 = 3人日\n  expect 利益 > 0円\n");
        // (The scenario's number is held to the type; the test's, of another unit, fails by it.)
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains(Variants.All(wb), d => d.Message.Contains("unknown unit '人日'") || d.Message.Contains("is declared 円"));
    }

    [Fact]
    public void A_unit_line_written_or_changed_makes_what_was_worked_out_by_it_again()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "work.csv"), "task,effort\na,2\nb,3\n", new UTF8Encoding(false));
        const string body = "table work from \"work.csv\"\n  key task\n  col effort : 人月\n  col days = effort in 人日\n  col more = effort + 1人月\n  total days\nvalue all = sum(work.days)\nvalue one = 1人月 in 人日\n";
        string[] books =
        [
            body,                                              // nothing said
            "unit 人日\n" + body,                               // one of the two
            "unit 人日\nunit 人月\n" + body,                     // both, of two kinds
            "unit 人日\nunit 人月 = 20人日\n" + body,             // one so many of the other
            "unit 人日\nunit 人月 = 18人日\n" + body,             // another number
            "unit 人日\n" + body,                               // and taken away again
            "unit 人日\nunit 人月 = 20人日\n" + body,
        ];
        Workbook? before = null;
        foreach (var book in books)
        {
            var made = new Workbook(book, dir, previous: before);
            var fresh = new Workbook(book, dir);
            Assert.Equal(Told(fresh), Told(made));
            before = made;
        }
        Assert.Equal("100 人日", V(before!, "all"));
        Assert.Equal("20 人日", V(before!, "one"));

        static string Told(Workbook wb)
        {
            var t = wb.FindTable("work")!;
            var cells = t.Columns.SelectMany(c => Enumerable.Range(0, t.RowCount).Select(r => wb.GetCell(t, r, c) is var v && v is ErrorValue e ? e.Code + ": " + e.Message : wb.Format(v)));
            return string.Join("\n", cells.Concat(wb.Values.Select(v => v.Value is ErrorValue e ? e.Code + ": " + e.Message : wb.Format(v.Value)))
                .Concat(wb.Diagnostics.Select(d => $"{d.Code} {d.Line} {d.Message}").Order(StringComparer.Ordinal)));
        }
    }

    [Fact]
    public void The_start_of_a_book_and_the_preview_say_the_unit_they_write()
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "items.csv");
        File.WriteAllText(csv, "item,価格(円),長さ(cm),単価(円/人日)\ntea,1200,30,500\nmilk,300,12,80\n", new UTF8Encoding(false));
        string said = Inspector.Describe(csv).Replace("\r\n", "\n");
        // (A unit Soro does not know, over the table; cm needs no line.)
        Assert.Contains("unit 円\nunit 人日\ntable <name> from \"items.csv\"\n", said);
        Assert.Contains("  col 価格 from \"価格(円)\" : 円\n", said);
        Assert.DoesNotContain("unit cm", said);

        File.WriteAllText(Path.Combine(dir, "plain.csv"), "item,長さ,価格\ntea,30,1200\n", new UTF8Encoding(false));
        const string book = "table items from \"plain.csv\"\n  key item\n  col 長さ : number\n  col 価格 : int\n";
        var path = Path.Combine(dir, "book.soro");
        File.WriteAllText(path, book, new UTF8Encoding(false));
        var wb = new Workbook(book, dir);
        var change = GridEditor.SetType(wb, path, book, wb.FindTable("items")!, "価格", "円/個");
        Assert.True(change.Ok, change.Message);
        string after = GridEditor.Apply(wb, change.Edits)[path].Replace("\r\n", "\n");
        Assert.Equal("unit 円\nunit 個\ntable items from \"plain.csv\"\n  key item\n  col 長さ : number\n  col 価格 : 円/個\n", after);
        // A unit Soro knows, and a type, add no line; what another language calls a type is refused.
        Assert.Single(GridEditor.SetType(wb, path, book, wb.FindTable("items")!, "長さ", "cm").Edits);
        Assert.Single(GridEditor.SetType(wb, path, book, wb.FindTable("items")!, "長さ", "int").Edits);
        var refused = GridEditor.SetType(wb, path, book, wb.FindTable("items")!, "長さ", "integer");
        Assert.False(refused.Ok);
        Assert.Contains("'integer' is not a type: a whole number is `int`", refused.Message);
    }
}
