namespace Soro.Tests;

/// <summary>
/// What the 149th reading found (Soro-Lab r149, DESIGN.md §11.536): `{{ check all(sessions by kind, count() = 15) show
/// "15 本ずつ" }}` came out "0 15 本ずつ ✓", a nought nobody wrote and no finding of it. `show` of `all(…)` put there the
/// left of the comparison the parser writes it out as, the rows it does not hold of; it is the rows it holds of. A
/// claim that compares nothing had its `show` and the words after it left out in silence, and words that begin with
/// a number typed stood after the number shown: both are refused, with what to write.
/// </summary>
public class OneHundredFortyNinthTimeTests
{
    const string Jobs = "id,kind,ms\n1,a,10\n2,a,20\n3,b,30\n4,b,40\n5,c,50\n6,c,60\n";
    const string Book = "page groups\n  {{ check all(jobs by kind, count() = 2) show \"{} 種類とも\" }}; {{ check all(jobs by kind, count() = 2) show \"2 件ずつ\" }}\n\ntable jobs from \"jobs.csv\"\n  key id\n  subset slow where ms > 45\n\ncheck quick all(jobs, ms < 100)\ncheck few count(jobs) = 6 and count(slow) = 2\n";

    static Workbook Calc()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "jobs.csv"), Jobs);
        return new Workbook(Book, dir);
    }
    static string Embed(Workbook wb, string quote) => wb.Embed("{{ " + quote + " }}").Trim();
    // (What a quote asks of groups, `all(jobs by kind, …)`, is read with the book: the page of the book says it.)
    static string InPage(Workbook wb) => wb.Embed(wb.Decl.Pages[0].Texts[0].Text).Trim();

    [Fact]
    public void Show_of_all_is_how_many_rows_it_holds_of()
    {
        var wb = Calc();
        Assert.Equal("6 件 ✓", Embed(wb, "check all(jobs, ms < 100) show \"件\""));
        Assert.Equal("6 ✓", Embed(wb, "check all(jobs, ms < 100) show"));
        Assert.Equal("どれも（2 件）✓", Embed(wb, "check all(jobs where slow, ms > 45) show \"どれも（{} 件）\"").Replace(" ✓", "✓"));
        // Over groups: how many of the groups.
        Assert.StartsWith("3 種類とも ✓;", InPage(wb));
        // Where it does not hold: those it holds of still, and how many it does not is what stands in the finding.
        Assert.StartsWith("4 件 ✗", Embed(wb, "check all(jobs, ms < 45) show \"件\""));
        // By its name, a check of the margin.
        Assert.Equal("6 件 ✓", Embed(wb, "check quick show \"件\""));
        // `any` and `none`, as they were: how many rows there are.
        Assert.Equal("2 件 ✓", Embed(wb, "check any(slow) show \"件\""));
        Assert.Equal("0 件 ✓", Embed(wb, "check none(jobs where ms > 100) show \"件\""));
        Assert.Equal("6 件 ✓", Embed(wb, "check count(jobs) = 6 show \"件\""));
    }

    [Fact]
    public void Show_of_a_claim_that_compares_nothing_is_refused()
    {
        var wb = Calc();
        foreach (string claim in new[] { "count(jobs) = 6 and count(slow) = 2", "not any(jobs where ms > 100)", "few" })
            foreach (string show in new[] { "show", "show \"件\"" })
            {
                string said = Embed(wb, $"check {claim} {show}");
                Assert.Contains("has nothing to show", said);
                Assert.Contains($"{{{{ check {claim} }}}} puts its sign there", said);
                Assert.Equal(claim == "few", said.Contains("{{ check few show label }}"));
            }
        // Without `show`, as it was.
        Assert.Equal("✓", Embed(wb, "check count(jobs) = 6 and count(slow) = 2"));
    }

    // Found the same day, 2027-01-02, by a check that writes a log of today: a time with the day of the week and the
    // month by name, its day of one figure after one blank (`Sat Jan 2 05:26:24 2027`), was no time to a draft, and the
    // log was left out of the book as a text with no time. On the tenth of a month and after, it was read.
    [Theory]
    [InlineData("Sat Jan 2 05:26:0{0} 2027 UTC - ui line", "{time:datetime ddd MMM d HH:mm:ss yyyy}")]
    [InlineData("Sat Jan  2 05:26:0{0} 2027 UTC - ui line", "{time:datetime ddd MMM d HH:mm:ss yyyy}")]
    [InlineData("Jan 2 05:26:0{0} host app[1]: line", "{time:datetime MMM d HH:mm:ss}")]
    [InlineData("Jan  2 05:26:0{0} host app[1]: line", "{time:datetime MMM d HH:mm:ss}")]
    public void A_day_of_one_figure_after_one_blank_is_a_time_to_a_draft(string line, string time)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "ui.log"), string.Concat(Enumerable.Range(0, 8).Select(i => string.Format(line, i) + $" {i}\n")));
        string said = Inspector.Describe(dir);
        Assert.DoesNotContain("begin with no time Soro knows", said);
        Assert.Contains($"format \"{time} ", said);
    }

    [Fact]
    public void Words_after_show_that_begin_with_a_number_are_refused()
    {
        var wb = Calc();
        string said = InPage(wb);
        Assert.Contains("3 2 件ずつ", said);
        Assert.Contains("two numbers side by side", said);
        Assert.Contains("show \"{} …\"", said);
        Assert.Contains(wb.QuoteFindings(), d => d.Code == "SR257" && d.Message.Contains("`3 2 件ずつ`: two numbers side by side"));
        Assert.Contains("two numbers side by side", Embed(wb, "check count(jobs) = 6 show \"６ 件\""));
        // A number within the words, with the `{}` that says where the one shown stands, or after other words.
        Assert.Equal("6 件のうち 6 件 ✓", Embed(wb, "check count(jobs) = 6 show \"6 件のうち {} 件\""));
        Assert.Equal("6 件（全 6 件）✓", Embed(wb, "check count(jobs) = 6 show \"件（全 6 件）\"").Replace(" ✓", "✓"));
    }
}
