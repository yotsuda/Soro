namespace Soro.Tests;

/// <summary>
/// What the 148th reading found (Soro-Lab r148, DESIGN.md §11.535): a table of a database whose rows are not in the
/// order of their times, its column of times said by its type alone (`col timeStamp : datetime unixms`), gave
/// `first(…)` and `last(…)` as the earliest and the latest and a pair of runs cut where the rows turn back, and
/// nothing said so: SR261 was told of a column a `time` line names, which nobody writes since a pair takes the type.
/// </summary>
public class OneHundredFortyEighthTimeTests
{
    // Two times of trouble six days apart, three rows and two, listed as a database keeps them: by no time.
    const string Errors = "id,timeStamp,source\n1,1766197848000,ASSERT\n2,1765679448000,ASSERT\n3,1765679449000,ASSERT\n4,1766197849000,ASSERT\n5,1765679450000,ASSERT\n";
    const string Book = "book\n  zone Z\n\ntable errors from \"errors.csv\"\n  col timeStamp : datetime unixms\n";
    static string Rest(string of) => $"\npair times from {of}\n  run began to ended gap 10min\n  col n = count()\n\nvalue earliest = first({of}).timeStamp\nvalue latest = last({of}).timeStamp\nvalue runs = count(times)\n";

    static Workbook Calc(string book, string csv = Errors)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "errors.csv"), csv);
        return new Workbook(book, dir);
    }
    static string Said(Workbook wb, string name) => wb.Format(wb.Values.First(v => v.Name == name).Value);

    [Fact]
    public void Rows_not_in_the_order_of_a_column_typed_a_time_are_told()
    {
        var wb = Calc(Book + Rest("errors"));
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR261");
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.Contains("the rows of 'errors' are not in the order of their times: 3 rows are earlier than the row before them (the first at errors.csv:3, after errors.csv:2)", said.Message);
        Assert.Contains("a pair of its rows (`run`, `gap`) go by the order of the rows, not by 'timeStamp': write `sort timeStamp` under the table", said.Message);
        // (And of the pair made of the table itself, which a `sort` alone does not put right.)
        Assert.Contains("the pair 'times' of its rows is worked out in the order of the files too: make it from a table made from this one (`table NAME from errors`, then `pair times from NAME`)", said.Message);
        // (What it is told of: the first row as the file has it, of the later day.)
        Assert.Contains("12-20", Said(wb, "earliest"));
    }

    // Sorted, a pair made of the table itself is worked out in the order of the file still (DESIGN.md §11.47): said of
    // the pair, by its name, not of the columns it has the table calculate ('times_began_first', 'times_ended').
    [Fact]
    public void A_pair_of_a_sorted_table_that_reads_a_file_is_told_by_its_name()
    {
        var wb = Calc(Book + "  sort timeStamp\n" + Rest("errors"));
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR261");
        Assert.Contains("The table is sorted, but the pair 'times' of its rows is worked out in the order of the files", said.Message);
        Assert.Contains("(`table NAME from errors`, then `pair times from NAME`)", said.Message);
        Assert.DoesNotContain("times_", said.Message);
        Assert.Contains("12-14", Said(wb, "earliest"));
    }

    [Fact]
    public void Sorted_and_the_pair_made_of_a_table_made_from_it_the_runs_are_two()
    {
        var wb = Calc(Book + "  sort timeStamp\n\ntable inOrder from errors\n" + Rest("inOrder"));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR261");
        Assert.Contains("12-14", Said(wb, "earliest"));
        Assert.Contains("12-20", Said(wb, "latest"));
        Assert.Equal("2", Said(wb, "runs"));
        // (And of a subset of the sorted table, as the reading had it.)
        var subset = Calc(Book + "  sort timeStamp\n  subset asserts where source = \"ASSERT\"\n" + Rest("asserts"));
        Assert.DoesNotContain(subset.Diagnostics, d => d.Code == "SR261");
        Assert.Equal("2", Said(subset, "runs"));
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
