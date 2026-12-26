namespace Soro.Tests;

// The quick fixes of the findings (DESIGN.md §3.44): what each offers, and the book it makes.
public class QuickFixTests
{
    const string ItemsCsv = "id,price,amount\na,100,2\nb,200,3\n";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), ItemsCsv);
        return dir;
    }

    // The book with a fix made, as the editor makes it.
    static string Applied(string book, Diagnostic d, Fix fix)
    {
        var lines = book.Split('\n');
        var places = QuickFixes.Locate(lines, d.Line, fix) ?? throw new InvalidOperationException($"'{fix.Title}' finds its text no more");
        foreach (var p in places.OrderByDescending(p => p.Line).ThenByDescending(p => p.Start))
            lines[p.Line] = lines[p.Line][..p.Start] + p.Text + lines[p.Line][p.End..];
        return string.Join('\n', lines);
    }

    [Fact]
    public void A_name_that_is_not_there_is_offered_the_near_names_it_lists()
    {
        var dir = Dir();
        const string book = "table items from \"items.csv\"\n  col price : 円\n  col total = prise * amount\nunit 円\n";
        var said = Assert.Single(new Workbook(book, dir).Diagnostics, d => d.Code == "SR201");
        var fix = Assert.Single(said.Fixes);
        Assert.Equal("Change 'prise' to 'price'", fix.Title);
        var fixedBook = Applied(book, said, fix);
        Assert.Contains("col total = price * amount", fixedBook);
        Assert.DoesNotContain(new Workbook(fixedBook, dir).Diagnostics, d => d.Severity == Severity.Error);
    }

    [Theory]
    // Two letters swapped, small and capital letters, a table's name: each a slip of the one listed.
    [InlineData("table items from \"items.csv\"\n  col total = price * amonut\n", "amonut", "amount")]
    [InlineData("table items from \"items.csv\"\n  col total = Price * amount\n", "Price", "price")]
    [InlineData("table items from \"items.csv\"\npivot p from itmes\n  rows id\n  col n = count()\n", "itmes", "items")]
    public void A_slip_of_a_name_is_offered_the_name(string book, string written, string meant)
    {
        var dir = Dir();
        var said = Assert.Single(new Workbook(book, dir).Diagnostics, d => d.Fixes.Count > 0);
        Assert.Equal($"Change '{written}' to '{meant}'", said.Fixes[0].Title);
        Assert.DoesNotContain(new Workbook(Applied(book, said, said.Fixes[0]), dir).Diagnostics, d => d.Severity == Severity.Error);
    }

    [Theory]
    [InlineData("table items from \"items.csv\"\nvalue s = sun(items.price)\n", "sun", "sum")]
    [InlineData("table items from \"items.csv\"\n  col r = rond(price)\n", "rond", "round")]
    public void A_function_that_is_not_there_is_offered_the_near_functions(string book, string written, string meant)
    {
        var dir = Dir();
        var said = Assert.Single(new Workbook(book, dir).Diagnostics, d => d.Code == "SR216");
        Assert.Equal($"Change '{written}' to '{meant}'", said.Fixes[0].Title);
        Assert.DoesNotContain(new Workbook(Applied(book, said, said.Fixes[0]), dir).Diagnostics, d => d.Severity == Severity.Error);
    }

    [Fact]
    public void The_names_of_the_functions_are_the_ones_the_finding_lists()
    {
        // (The fixes take the names from a list of their own: the same as the finding of an unknown function says.)
        var said = Workbook.Functions.Replace("first and last", "first, last");
        var words = System.Text.RegularExpressions.Regex.Matches(said, @"(?<![(.])\b[a-z][A-Za-z0-9]*\b(?!\()").Select(m => m.Value)
            .Except(["and", "the", "aggregates", "a", "row", "where", "at"]);
        Assert.Equal(words.Order(), Workbook.FunctionNames.Order());
    }

    [Fact]
    public void A_name_is_changed_in_what_the_line_says_not_in_its_comment_or_its_texts()
    {
        var dir = Dir();
        const string book = "table items from \"items.csv\"\n  col total = if(prise > 0, \"prise\", \"x\") // prise: a slip\n";
        var said = Assert.Single(new Workbook(book, dir).Diagnostics, d => d.Code == "SR201");
        Assert.Equal("  col total = if(price > 0, \"prise\", \"x\") // prise: a slip", Applied(book, said, said.Fixes[0]).Split('\n')[1]);
    }

    [Fact]
    public void A_name_far_from_every_listed_one_is_offered_nothing()
    {
        var said = Assert.Single(new Workbook("table items from \"items.csv\"\n  col total = 単価 * amount\n", Dir()).Diagnostics, d => d.Code == "SR201");
        Assert.Empty(said.Fixes);
    }

    [Fact]
    public void A_name_is_changed_where_it_stands_alone_not_inside_a_longer_one()
    {
        var fix = new Fix("Change 'pri' to 'price'", [new Edit("pri", "price")]);
        var places = QuickFixes.Locate(["  col x = pri + prix + pri2 + (pri)"], 1, fix)!;
        Assert.Equal([10, 31], places.Select(p => p.Start));
    }

    [Fact]
    public void A_fix_whose_text_the_line_says_no_more_is_not_offered()
    {
        var fix = new Fix("Change 'prise' to 'price'", [new Edit("prise", "price")]);
        Assert.Null(QuickFixes.Locate(["  col total = price * amount"], 1, fix));
        Assert.Null(QuickFixes.Locate(["  col total = prise * amount"], 2, fix));
    }

    [Fact]
    public void And_and_or_are_offered_the_parentheses_as_read_and_the_other_way()
    {
        var dir = Dir();
        const string book = "table items from \"items.csv\"\n  check price > 0 or price < 10 and amount > 1\n";
        var said = Assert.Single(new Workbook(book, dir).Diagnostics, d => d.Code == "SR237");
        Assert.Equal(["Write it as it is read: price > 0 or (price < 10 and amount > 1)", "Write it as (price > 0 or price < 10) and amount > 1"], said.Fixes.Select(f => f.Title));
        foreach (var fix in said.Fixes)
            Assert.DoesNotContain(new Workbook(Applied(book, said, fix), dir).Diagnostics, d => d.Code == "SR237");
        Assert.Contains("check price > 0 or (price < 10 and amount > 1)", Applied(book, said, said.Fixes[0]));
        Assert.Contains("check (price > 0 or price < 10) and amount > 1", Applied(book, said, said.Fixes[1]));
    }

    [Theory]
    // (An `and` on each side, or one of three parts: more ways than two, so only the way it is read.)
    [InlineData("price > 0 and amount > 1 or price < 10 and amount < 5")]
    [InlineData("price > 0 or price < 10 and amount > 1 and amount < 5")]
    public void And_and_or_of_more_ways_than_two_are_offered_the_way_they_are_read(string formula)
    {
        var said = Assert.Single(new Workbook($"table items from \"items.csv\"\n  check {formula}\n", Dir()).Diagnostics, d => d.Code == "SR237");
        Assert.StartsWith("Write it as it is read: ", Assert.Single(said.Fixes).Title);
    }

    [Theory]
    [InlineData("book \"Sales\"\n  about\n    text\n\n      code\n", "book \"Sales\"\nabout\n  text\n\n    code\n")]
    [InlineData("value a = 1\n  about\n    text\n", "value a = 1\nabout\n  text\n")]
    public void A_text_indented_under_what_takes_it_not_is_offered_the_margin(string book, string moved)
    {
        var said = Assert.Single(new Workbook(book, Dir()).Diagnostics, d => d.Code == "SR112");
        var fix = Assert.Single(said.Fixes);
        Assert.Equal("Write the text at the margin", fix.Title);
        Assert.Equal(moved, Applied(book, said, fix));
        Assert.DoesNotContain(new Workbook(moved, Dir()).Diagnostics, d => d.Code == "SR112");
    }

    [Fact]
    public void A_book_not_written_says_the_fixes_of_what_stops_it()
    {
        // (What an AI that proposes a book is told: the fix under the error.)
        var path = Path.Combine(Dir(), "book.soro");
        var (written, message) = BookWriter.Propose(path, "table items from \"items.csv\"\n  col total = prise * amount\n", null);
        Assert.False(written);
        Assert.Contains("unknown name 'prise'", message);
        Assert.Contains("\n  fix: Change 'prise' to 'price'", message);
    }

    [Fact]
    public void The_report_says_each_fix_under_its_finding()
    {
        var report = TextReport.Render(new Workbook("table items from \"items.csv\"\n  col total = prise * amount\n", Dir()), 5);
        Assert.Contains("error SR201 line 2 (items.total): unknown name 'prise'", report);
        Assert.Contains("\n  fix: Change 'prise' to 'price'\n", report.Replace("\r\n", "\n"));
    }
}
