namespace Soro.Tests;

/// <summary>
/// A text of no letters is no value, wherever an aggregate or a window reads it: in the cell of a column it was none
/// (DESIGN.md §11.430), and read off a formula it was one, so `count(t.tag ?? "")` and `count(t.z)` over
/// `col z = tag ?? ""` were two numbers. And what `countNumbers` counts is what `avg` takes. DESIGN.md §11.510.
/// </summary>
public class NoLettersHeldTests
{
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string Value(Workbook wb, string name) => wb.Format(wb.Values.First(v => v.Name == name).Value).Trim();

    // The file: a, "", b, nothing, a blank.
    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "e.csv"), "id,tag\n1,a\n2,\"\"\n3,b\n4,\n5,\" \"\n");
        return dir;
    }

    [Fact]
    public void What_is_read_off_a_formula_is_counted_as_what_a_column_of_it_holds()
    {
        // Each thing twice: of the column `z`, and of the formula `z` is of.
        var asked = new (string Name, string Of)[]
        {
            ("count", "count(t.{0})"), ("distinct", "countDistinct(t.{0})"), ("listed", "listDistinct(t.{0})"), ("list", "list(t.{0})"),
            ("only", "only(t.{0} where id = 2 or id = 3)"), ("first", "first(t.{0} where id > 1)"), ("last", "last(t.{0})"),
            ("least", "min(t.{0})"), ("most", "max(t.{0})"), ("kept", "count(t.{0} where id > 1)"),
        };
        var under = new (string Name, string Of)[]
        {
            ("n", "count({0} same grp)"), ("d", "countDistinct({0} same grp)"), ("before", "prev({0})"), ("after", "next({0})"),
            ("low", "min({0}, \"b\")"), ("high", "max({0}, \"b\")"), ("numbers", "countNumbers(id, {0})"),
        };
        var grouped = new (string Name, string Of)[]
        {
            ("n", "count({0})"), ("d", "countDistinct({0})"), ("first", "first({0})"), ("last", "last({0})"), ("least", "min({0})"), ("list", "list({0})"),
        };
        const string z = "z", formula = "tag ?? \"\"";
        string book = "table t from \"e.csv\"\n  key id\n  col z = tag ?? \"\"\n  col grp = if(id <= 3, \"p\", \"q\")\n"
            + string.Concat(under.Select(u => $"  col {u.Name}Via = {string.Format(u.Of, z)}\n  col {u.Name}Dir = {string.Format(u.Of, formula)}\n"))
            + "\npivot p from t\n  rows grp\n"
            + string.Concat(grouped.Select(g => $"  col {g.Name}Via = {string.Format(g.Of, z)}\n  col {g.Name}Dir = {string.Format(g.Of, formula)}\n"))
            + "\n" + string.Concat(asked.Select(a => $"value {a.Name}Via = {string.Format(a.Of, z)}\nvalue {a.Name}Dir = {string.Format(a.Of, formula)}\n"));
        var wb = new Workbook(book, Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        foreach (var a in asked) Assert.True(Value(wb, a.Name + "Via") == Value(wb, a.Name + "Dir"), $"{a.Name}: {Value(wb, a.Name + "Via")} of the column, {Value(wb, a.Name + "Dir")} of the formula");
        for (int row = 0; row < 5; row++)
            foreach (var u in under) Assert.True(Cell(wb, "t", row, u.Name + "Via") == Cell(wb, "t", row, u.Name + "Dir"), $"{u.Name}, row {row}: {Cell(wb, "t", row, u.Name + "Via")} of the column, {Cell(wb, "t", row, u.Name + "Dir")} of the formula");
        for (int row = 0; row < 2; row++)
            foreach (var g in grouped) Assert.True(Cell(wb, "p", row, g.Name + "Via") == Cell(wb, "p", row, g.Name + "Dir"), $"{g.Name}, group {row}: {Cell(wb, "p", row, g.Name + "Via")} of the column, {Cell(wb, "p", row, g.Name + "Dir")} of the formula");
        // And what they are: two rows hold something, of five (5 and 3 were said of the formula).
        Assert.Equal(("2", "2", "a, b", "b", "1"), (Value(wb, "countDir"), Value(wb, "distinctDir"), Value(wb, "listedDir"), Value(wb, "lastDir"), Value(wb, "keptDir")));
        Assert.Equal(("2", "0", "a", ""), (Cell(wb, "p", 0, "nDir"), Cell(wb, "p", 1, "nDir"), Cell(wb, "p", 0, "firstDir"), Cell(wb, "p", 1, "firstDir")));
        // (Across the row: the least of nothing and "b" is "b", where the text of no letters was the least.)
        Assert.Equal(("b", "1"), (Cell(wb, "t", 1, "lowDir"), Cell(wb, "t", 1, "numbersDir")));
    }

    [Fact]
    public void A_weighted_average_leaves_out_the_row_whose_value_is_a_text_of_no_letters()
    {
        var dir = TestDirs.New();
        string book = "table t\n  key id\n  col n\n  col w\n  - 1, 10, 1\n  - 2, , 5\n  - 3, 20, 3\n\nvalue plain = avg(t.n weight t.w)\nvalue held = avg((if(id = 2, \"\", n)) weight t.w)\n";
        var wb = new Workbook(book, dir);
        // (Both say the empty value of row 2, in the same words: SR306.)
        var said = wb.Diagnostics.Where(d => d.Code == "SR306").ToList();
        Assert.Equal(2, said.Count);
    }

    [Fact]
    public void What_countNumbers_counts_is_what_avg_takes_down_a_column_and_across_a_row()
    {
        string book = "table t\n  key id\n  col word\n  col a : timespan\n  col b : timespan\n  col n\n"
            + "  col spans = countNumbers(a, b)\n  col mixed = countNumbers(n, word)\n  col mean = avg(a, b)\n"
            + "  - 1, x, 1min, 3min, 5\n  - 2, y, 2min, , 6\n\n"
            + "value downSpans = countNumbers(t.a)\nvalue downB = countNumbers(t.b)\nvalue downWords = countNumbers(t.word)\nvalue downN = countNumbers(t.n)\n";
        var wb = new Workbook(book, TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // Lengths of time are counted (0 was said of a column of them, and across the row): `avg` beside it averages them.
        Assert.Equal(("2", "1", "0", "2"), (Value(wb, "downSpans"), Value(wb, "downB"), Value(wb, "downWords"), Value(wb, "downN")));
        Assert.Equal(("2", "1"), (Cell(wb, "t", 0, "spans"), Cell(wb, "t", 1, "spans")));
        // A text is no number across the row either (2 was said of a number and a word).
        Assert.Equal(("1", "1"), (Cell(wb, "t", 0, "mixed"), Cell(wb, "t", 1, "mixed")));
    }
}
