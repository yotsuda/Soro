using System.Text;

namespace Soro.Tests;

/// <summary>The rows the number a quote of a page came to is of: pressed in the preview, they open under it (DESIGN.md §11.475).</summary>
public class RowsOfQuoteTests
{
    const string Csv = "id,kind,amount\na,tool,300\nb,server,1200\nc,tool,700\nd,tool,50\n";

    const string Book = """
        table m from "data.csv"
          key id
          subset big where amount > 500

        value tools = count(m where kind = "tool")
        mark firstBig = first(big)

        pivot byKind from m
          rows kind
          col total = sum(amount)

        page p
          Big ones: {{ count(big) }} of {{ count(m) }}, a share of {{ count(big) / count(m) }}.

          {{ m where amount > 500 }}
        """;

    static Workbook Calc()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "data.csv"), Csv, new UTF8Encoding(false));
        var wb = new Workbook(Book, dir);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        return wb;
    }

    static string? Told(Workbook wb, string quote) =>
        wb.RowsOfQuote(quote) is var (table, rows, said, held) ? $"{table.Name} [{string.Join(",", rows)}] {said}{(held > 0 ? $" ({held} hold it)" : "")}" : null;

    [Fact]
    public void The_rows_an_aggregate_went_over_are_those_its_condition_keeps()
    {
        var wb = Calc();
        Assert.Equal("m [1,2] count(m where amount > 500)", Told(wb, "count(m where amount > 500)"));
        Assert.Equal("m [0,2,3] sum(m.amount where kind = \"tool\")", Told(wb, "sum(m.amount where kind = \"tool\")"));
        Assert.Equal("m [0,1,2,3] count(m)", Told(wb, "count(m)"));
        // (Of a pivot's rows as of any table's.)
        Assert.Equal("byKind [1] count(byKind where total > 1100)", Told(wb, "count(byKind where total > 1100)"));
    }

    [Fact]
    public void The_rows_a_check_is_of_are_those_it_does_not_hold_for_or_those_its_claim_counted()
    {
        // (The checks listed at the foot of the preview open their rows: DESIGN.md §11.476.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "data.csv"), Csv, new UTF8Encoding(false));
        var wb = new Workbook("""
            table m from "data.csv"
              key id
              subset big where amount > 500
              check amount >= 100
              check amount > 0

            check count(big) = 0
            check count(m) = 4
            check sum(m.amount) / count(m) > 100
            """, dir);
        string? Of(int i) => wb.RowsOfCheck(i) is var (table, rows, said, _) ? $"{table.Name} [{string.Join(",", rows)}] {said}" : null;
        // In the order of their lines: under the table, the rows it does not hold for (none of one that holds).
        Assert.Equal(["m [3] amount >= 100", null, "m [1,2] count(big)", "m [0,1,2,3] count(m)", null, null], Enumerable.Range(0, 6).Select(Of));
        Assert.Equal([true, false, true, true, false], wb.Checks.Select(wb.CheckTellsRows));
        var model = BookModel.Build(wb);
        Assert.Equal([true, false, true, true, false], model.Checks.Select(c => c.Opens));
        // (When the files were written is told to the preview alone: not a thing calculated.)
        Assert.Null(model.Read);
        var (files, latest) = wb.FilesAsTheyStand();
        Assert.Equal((1, "data.csv", File.GetLastWriteTime(Path.Combine(dir, "data.csv"))), (files, latest[0].Name, latest[0].Written));
    }

    [Fact]
    public void The_rows_that_hold_the_most_or_the_least_come_first()
    {
        var wb = Calc();
        Assert.Equal("m [2,0,3] max(m.amount where kind = \"tool\") (1 hold it)", Told(wb, "max(m.amount where kind = \"tool\")"));
        Assert.Equal("m [3,0,1,2] min(m.amount) (1 hold it)", Told(wb, "min(m.amount)"));
        // (Of a subset's rows, and of a claim; one row alone is not told apart from itself.)
        Assert.Equal("m [1,2] max(big.amount) (1 hold it)", Told(wb, "check max(big.amount) < 2000"));
        Assert.Equal("m [1] max(m.amount where kind = \"server\")", Told(wb, "max(m.amount where kind = \"server\")"));
    }

    [Fact]
    public void A_claim_of_all_is_told_by_the_rows_it_is_not_so_of()
    {
        // (`all(T where W, C)` is read as the count of the rows of W that C fails for, against nought.)
        var wb = Calc();
        Assert.Equal("m [3]", Told(wb, "check all(m where kind = \"tool\", amount > 100)")?[..5]);
    }

    [Fact]
    public void A_place_is_a_line_of_a_file_the_book_reads()
    {
        var wb = Calc();
        var at = wb.FileAt("data.csv:3");
        Assert.NotNull(at);
        Assert.Equal(("data.csv", 3), (Path.GetFileName(at.Value.File), at.Value.Line));
        // (No file of the book, no line, no place.)
        Assert.Null(wb.FileAt("other.csv:3"));
        Assert.Null(wb.FileAt("data.csv"));
        Assert.Null(wb.FileAt("data.csv:0"));
        Assert.Null(wb.FileAt("12:30"));
    }

    [Fact]
    public void A_subsets_rows_are_told_as_rows_of_its_table()
    {
        var wb = Calc();
        Assert.Equal("m [1,2] count(big)", Told(wb, "count(big)"));
        Assert.Equal("m [2] count(big where kind = \"tool\")", Told(wb, "count(big where kind = \"tool\")"));
    }

    [Fact]
    public void A_value_and_a_mark_are_told_by_what_they_are_worked_out_of()
    {
        var wb = Calc();
        Assert.Equal("m [0,2,3] count(m where kind = \"tool\")", Told(wb, "tools"));
        Assert.Equal("m [1] first(big)", Told(wb, "firstBig.amount"));
        Assert.Equal("m [1] first(big)", Told(wb, "first(big).id"));
    }

    [Fact]
    public void A_claim_is_told_by_the_side_that_counts()
    {
        var wb = Calc();
        Assert.Equal("m [] count(m where amount > 5000)", Told(wb, "check count(m where amount > 5000) = 0"));
        Assert.Equal("m [1,2] count(big)", Told(wb, "check count(big) >= 2 show \"enough\""));
    }

    [Fact]
    public void What_is_of_no_one_set_of_rows_is_not_told()
    {
        var wb = Calc();
        Assert.Null(Told(wb, "count(big) / count(m)"));
        Assert.Null(Told(wb, "m where amount > 500"));
        Assert.Null(Told(wb, "1 + 2"));
        Assert.Null(Told(wb, "count(nothing)"));
    }

    [Fact]
    public void A_text_says_which_of_its_quotes_have_rows_to_tell()
    {
        var wb = Calc();
        var spans = wb.SpansOf(wb.Decl.Pages.Single().Texts.Single().Text)!;
        // count(big), count(m): 2. The share (two aggregates) and the rows quoted: 1.
        Assert.Equal([2, 2, 1, 1], spans.Select(s => s[7]));
    }

    [Fact]
    public void A_text_says_which_of_its_quotes_came_to_a_place_of_a_file_the_book_reads()
    {
        // (Pressed in the preview, the file opens at that line: DESIGN.md §11.479.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "data.csv"), Csv, new UTF8Encoding(false));
        var wb = new Workbook("""
            table m from "data.csv"

            value named = "other.csv:3"

            page p
              The first large one is at {{ first(m where amount > 500).at }}, of {{ count(m) }}; as code `{{ first(m).at }}`; no file of the book: {{ named }}.
            """, dir);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        var text = wb.Decl.Pages.Single().Texts.Single().Text;
        Assert.Contains("is at data.csv:3, of 4; as code `data.csv:2`; no file of the book: other.csv:3.", wb.Embedded(text).Text);
        // The place of a row: 3 (not 2, though its one row could be told: that row is the line). The count: 2. A
        // quote written as code (the page knows a place written as code by its shape) and what names no file: 1.
        Assert.Equal([3, 2, 1, 1], wb.SpansOf(text)!.Select(s => s[7]));
    }
}
