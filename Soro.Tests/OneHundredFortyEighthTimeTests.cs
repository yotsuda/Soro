namespace Soro.Tests;

/// <summary>
/// What the 148th reading found (Soro-Lab r148, DESIGN.md §11.535): a table of a database whose rows are not in the
/// order of their times, its column of times said by its type alone (`col timeStamp : datetime unixms`), gave
/// `first(…)` and `last(…)` as the earliest and the latest and a pair of runs cut where the rows turn back, and
/// nothing said so: SR261 was told of a column a `time` line names, which nobody writes since a pair takes the type.
/// And a pair made of a table that chooses its rows (`where`, `sort`, `top`) went by the rows and the order of the
/// file under it: it is of the rows the table has, in the order it shows them, as a pair of a subset of them is.
/// </summary>
public class OneHundredFortyEighthTimeTests
{
    // Two times of trouble six days apart, three rows and two, listed as a database keeps them: by no time.
    const string Errors = "id,timeStamp,source\n1,1766197848000,ASSERT\n2,1765679448000,ASSERT\n3,1765679449000,ASSERT\n4,1766197849000,ASSERT\n5,1765679450000,ASSERT\n";
    const string Book = "book\n  zone Z\n\ntable errors from \"errors.csv\"\n  col timeStamp : datetime unixms\n";
    static string Rest(string of) => $"\npair times from {of}\n  run began to ended gap 10min\n  col n = count()\n\nvalue earliest = first({of}).timeStamp\nvalue latest = last({of}).timeStamp\nvalue runs = count(times)\nvalue longest = max(times.n)\nvalue backwards = count(times where ended < began)\n";

    static Workbook Calc(string book, string csv = Errors, string file = "errors.csv")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, file), csv);
        return new Workbook(book, dir);
    }
    static string Said(Workbook wb, string name) => wb.Format(wb.Values.First(v => v.Name == name).Value);
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));

    [Fact]
    public void Rows_not_in_the_order_of_a_column_typed_a_time_are_told()
    {
        var wb = Calc(Book + Rest("errors"));
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR261");
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.Contains("the rows of 'errors' are not in the order of their times: 3 rows are earlier than the row before them (the first at errors.csv:3, after errors.csv:2)", said.Message);
        Assert.Contains("a pair of its rows (`run`, `gap`) go by the order of the rows, not by 'timeStamp': write `sort timeStamp` under the table", said.Message);
        // (What it is told of: the first row as the file has it, of the later day.)
        Assert.Contains("12-20", Said(wb, "earliest"));
    }

    // As it says: sorted, the first is the earliest, and the pair made of the table itself is of its rows in the
    // order shown. (It was cut in the order of the file still, two runs that began on the 20th and ended on the 14th,
    // and SR261 named the columns the pair has the table calculate, 'times_began_first', to be written elsewhere.)
    [Fact]
    public void A_pair_of_a_sorted_table_is_of_its_rows_in_the_order_shown()
    {
        var wb = Calc(Book + "  sort timeStamp\n" + Rest("errors"));
        NoErrors(wb);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR261");
        Assert.Contains("12-14", Said(wb, "earliest"));
        Assert.Contains("12-20", Said(wb, "latest"));
        Assert.Equal("2", Said(wb, "runs"));
        Assert.Equal("3", Said(wb, "longest"));
        Assert.Equal("0", Said(wb, "backwards"));
        // Shown latest first, or by another column: the pair goes along by time still, and is the same.
        foreach (string sort in new[] { "  sort timeStamp desc\n", "  sort id desc\n" })
        {
            var shown = Calc(Book + sort + Rest("errors"));
            NoErrors(shown);
            Assert.Equal("2", Said(shown, "runs"));
            Assert.Equal("3", Said(shown, "longest"));
            Assert.Equal("0", Said(shown, "backwards"));
        }
        // The same of a table made from it, and of a subset of it, as the reading had it.
        foreach (var (under, of) in new[] { ("\ntable inOrder from errors\n", "inOrder"), ("  subset asserts where source = \"ASSERT\"\n", "asserts") })
        {
            var other = Calc(Book + "  sort timeStamp\n" + under + Rest(of));
            Assert.DoesNotContain(other.Diagnostics, d => d.Code == "SR261");
            Assert.Equal("2", Said(other, "runs"));
            Assert.Equal("3", Said(other, "longest"));
        }
    }

    // A pair of a table with a `where` is of the rows the `where` keeps: the row it leaves out ends nothing, and is
    // between no two rows. (The `end` of line 3 ended the first job though the table has no such row, and the pair of
    // a subset of the same rows said the job had not ended: two answers of one thing.)
    [Fact]
    public void A_pair_of_a_table_with_a_where_is_of_the_rows_it_keeps()
    {
        const string jobs = "id,at,what\n1,2026-12-01 10:00:00,start\n2,2026-12-01 10:01:00,noise\n3,2026-12-01 10:02:00,end\n4,2026-12-01 10:03:00,start\n5,2026-12-01 10:04:00,noise\n6,2026-12-01 10:05:00,end\n";
        const string book = "table jobs from \"jobs.csv\"\n  col at : datetime\n  where id != 3\n  subset kept where id > 0\n";
        static string Pairs(string of, string name) => $"\npair {name} from {of}\n  start began = what = \"start\"\n  end ended = what = \"end\"\n\npair {name}Quiet from {of}\n  gap since to until over 90s\n\nvalue {name}Open = count({name} where ended is empty)\nvalue {name}Gaps = count({name}Quiet)\n";
        var wb = Calc(book + Pairs("jobs", "direct") + Pairs("kept", "sub"), jobs, "jobs.csv");
        NoErrors(wb);
        Assert.Equal("1", Said(wb, "directOpen"));
        Assert.Equal("1", Said(wb, "subOpen"));
        // (10:01 to 10:03, with the row of 10:02 left out.)
        Assert.Equal("1", Said(wb, "directGaps"));
        Assert.Equal("1", Said(wb, "subGaps"));
    }

    // In the order of its times, or sorted by what the book chose, or with no column typed a time: nothing to say.
    [Fact]
    public void A_table_in_order_or_sorted_another_way_is_told_nothing()
    {
        Assert.DoesNotContain(Calc(Book + Rest("errors"), "id,timeStamp,source\n1,1765679448000,ASSERT\n2,1765679449000,ASSERT\n3,1766197848000,ASSERT\n").Diagnostics, d => d.Code == "SR261");
        Assert.DoesNotContain(Calc(Book + "  sort id desc\n").Diagnostics, d => d.Code == "SR261");
        Assert.DoesNotContain(Calc("table errors from \"errors.csv\"\n").Diagnostics, d => d.Code == "SR261");
    }
}
