using Soro.Syntax;
using Xunit;

namespace Soro.Tests;

// What `mask` keeps out of whatever shows the book (DESIGN.md §11.121).
public class MaskTests
{
    const string Secret = "hunter2hunter2", Pin = "pin-4711-pin";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), $"id,at,text,pin\n1,x,login password={Secret} ok,{Pin}\n2,y,plain text that is long enough,none\n");
        return dir;
    }

    // Everything that shows a book's values: the report, the plain data of the preview, each question, each explanation.
    static IEnumerable<(string Where, string Text)> Shown(Workbook wb)
    {
        yield return ("report", TextReport.Render(wb));
        yield return ("json", BookModel.Build(wb).ToJson());
        yield return ("findings", string.Join("\n", wb.Diagnostics));
        foreach (var q in new[]
                 {
                     "log", "log show id, text, pin", "log where id = 1", "first(log).text", "first(log).pin", "head", "code", "max(log.text)", "max(log.pin)",
                     "log[1].text", "log[1].pin", "log by text", "log show max(text), max(pin) by at", "log at \"log.csv:2\"", "upper(first(log).text)", "upper(first(log).pin)", "copy", "log show n = text",
                 }) yield return (q, wb.Query(q));
        foreach (var cell in new[] { "head", "code", "log[1].text", "log[1].pin", "log[1].both", "log[1].first", "copy[1].text", "copy[1].pin" }) yield return ("explain " + cell, wb.Explain(cell));
        foreach (var q in new[] { "head", "code", "log", "log show text, pin", "log[1].text", "copy", "log[1].text * 2", "first(log).pin" }) yield return ("quote " + q, wb.Embed("{{ " + q + " }} and `{{ " + q + " }}`"));
        foreach (var chart in wb.Charts) yield return ("chart", string.Join("|", chart.Categories.Concat(chart.Series.Select(s => s.Name))));
        foreach (var view in wb.Views) yield return ("view", string.Join("|", view.Columns.Concat(view.Rows.SelectMany(r => r))));
        // What is written out of the book: a table and a view as CSV, the book as a workbook. DESIGN.md §11.308.
        var dir = TestDirs.New();
        foreach (var t in wb.Tables.Where(t => t.Columns.Count > 0))
        {
            var csv = Path.Combine(dir, t.Name + ".csv");
            CsvExport.Write(wb, t, csv);
            yield return ("csv " + t.Name, File.ReadAllText(csv));
        }
        foreach (var view in wb.Views)
        {
            var csv = Path.Combine(dir, view.Name + ".view.csv");
            CsvExport.Write(view, csv);
            yield return ("csv " + view.Name, File.ReadAllText(csv));
        }
        yield return ("xlsx", Workbook(wb, Path.Combine(dir, "book.xlsx")));
    }

    // Every text a workbook written of the book holds (its sheets, its shared strings), one after another.
    static string Workbook(Workbook wb, string path)
    {
        XlsxExport.Write(wb, path);
        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        return string.Join("\n", zip.Entries.Where(e => e.FullName.EndsWith(".xml", StringComparison.Ordinal)).Select(e => new StreamReader(e.Open()).ReadToEnd()));
    }

    const string Rest = """

          col first = left(text, 30)
          col number = text + 1
          check text has "plain"
          check pin = "none"

        table copy from log
          key id

        table two from log
          key text, at
          col n = 1

        pivot kinds from log
          rows text
          col n = count()

        view laid from two
          across at
          show text

        view across from two
          across text
          show n

        chart bars from kinds
          kind bar
          y n

        chart split from log
          kind bar
          y id
          x at
          by text

        value head = first(log).text
        value code = first(log).pin
        value taken = code

        about
          {{ head }} {{ code }} {{ log }}
        """;

    [Theory]
    [InlineData("table log from \"log.csv\"\n  key id\n  mask secrets\n  mask pin")]
    [InlineData("book\n  mask secrets\n\ntable log from \"log.csv\"\n  key id\n  mask pin")]
    public void Nothing_that_shows_the_book_shows_what_it_masks(string head)
    {
        var wb = new Workbook(head + Rest, Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code is "SR110" or "SR201" or "SR205");
        Assert.NotEmpty(wb.Charts);
        Assert.NotEmpty(wb.Views);
        Assert.Contains("‹secret›", TextReport.Render(wb));
        Assert.Contains("‹masked›", TextReport.Render(wb));
        foreach (var (where, text) in Shown(wb))
        {
            Assert.False(text.Contains(Secret), $"{where} shows the secret:\n{text}");
            Assert.False(text.Contains(Pin, StringComparison.OrdinalIgnoreCase), $"{where} shows the masked column:\n{text}");
        }
        // What is calculated reads the data as it is.
        Assert.Contains("=> 1", wb.Query($"count(log where text has \"{Secret}\")"));
        Assert.Equal(4, Assert.IsType<NumberValue>(wb.Evaluate("len(first(log).pin) - 8")).N);
        // A number made of a masked column is not it.
        Assert.Contains("=> 2", wb.Query("count(log where pin is not empty)"));
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR227" && d.Table == "log");
    }

    [Fact]
    public void A_masked_key_and_what_is_calculated_of_a_masked_column_are_not_shown()
    {
        // (2nd code review, H: a row named by its key in a finding, a value quoted by an error of `number()`, a column
        // calculated of the masked one.)
        var wb = new Workbook("table log from \"log.csv\"\n  key pin\n  mask pin\n  col up = upper(pin)\n  col low = lower(up)\n  col num = number(pin)\n  col total = sum(num)\n  col size = len(pin)\n", Dir());
        var shown = Shown(wb).Concat(new[] { "log show up, low, num", "first(log).up", "first(log).low", "log show pin, up by at" }.Select(q => (q, wb.Query(q))))
            .Append(("explain", wb.Explain("log[1].up") + wb.Explain("log[1].num")));
        foreach (var (where, text) in shown)
            Assert.False(text.Contains(Pin, StringComparison.OrdinalIgnoreCase), $"{where} shows the masked column:\n{text}");
        // (A number made of it is shown: how long it is.)
        Assert.Contains("12", TextReport.Render(wb));
    }

    [Fact]
    public void A_workbook_of_a_book_that_masks_holds_what_is_shown_and_no_formula()
    {
        var wb = new Workbook("table log from \"log.csv\"\n  key id\n  mask secrets\n  mask pin" + Rest, Dir());
        var dir = TestDirs.New();
        var result = XlsxExport.Write(wb, Path.Combine(dir, "book.xlsx"));
        Assert.Equal(0, result.Formulas);
        Assert.Contains(result.Notes, n => n.StartsWith("The book masks what some cells hold", StringComparison.Ordinal));
        Assert.DoesNotContain("<f>", Workbook(wb, Path.Combine(dir, "again.xlsx")));
        // (A book that masks nothing it reads keeps its formulas: `mask secrets` where no secret is found.)
        var clean = TestDirs.New();
        File.WriteAllText(Path.Combine(clean, "log.csv"), "id,at,text,pin\n1,x,a,b\n");
        var plain = new Workbook("book\n  mask secrets\n\ntable log from \"log.csv\"\n  key id\n  col twice = id * 2", clean);
        Assert.True(XlsxExport.Write(plain, Path.Combine(dir, "plain.xlsx")).Formulas > 0);
    }

    [Fact]
    public void Without_a_mask_everything_is_shown()
    {
        var wb = new Workbook("table log from \"log.csv\"\n  key id" + Rest, Dir());
        Assert.Contains(Secret, TextReport.Render(wb));
        Assert.Contains(Secret, wb.Explain("head"));
        Assert.Contains(Pin, wb.Query("log at \"log.csv:2\""));
    }

    // Typed again with a mask, what a check saw is not taken from the version before it.
    [Fact]
    public void A_mask_written_later_hides_what_was_worked_out_before_it()
    {
        var dir = Dir();
        var sources = new BookSources();
        var before = new Workbook("table log from \"log.csv\"\n  key id" + Rest, dir, sources);
        Assert.Contains(Pin, string.Join("\n", before.Diagnostics));
        _ = BookModel.Build(before);
        var after = new Workbook("book\n  mask secrets\ntable log from \"log.csv\"\n  key id\n  mask pin" + Rest, dir, sources, previous: before);
        foreach (var (where, text) in Shown(after)) Assert.False(text.Contains(Secret) || text.Contains(Pin, StringComparison.OrdinalIgnoreCase), $"{where}:\n{text}");
    }

    [Fact]
    public void Under_book_only_secrets_are_masked()
    {
        var said = Assert.Single(new Workbook("book\n  mask pin\n", Dir()).Diagnostics);
        Assert.Contains("a column is masked under its table", said.Message);
    }

    // The sign that stands for what is masked is never written in place of it: an answer, or the preview, written back.
    [Fact]
    public void What_stands_for_a_secret_is_not_written_into_the_file()
    {
        var dir = Dir();
        const string book = "book\n  mask secrets\ntable log from \"log.csv\"\n  key id\n";
        var path = Path.Combine(dir, "log.csv");
        var was = File.ReadAllText(path);
        var (written, message) = RowEditor.Apply(book, dir, "log", [new RowOp("set", "1", "text", "login password= ‹secret› OK")]);
        Assert.False(written);
        Assert.Contains("stands for what the book masks", message);
        Assert.False(RowEditor.Apply(book, dir, "log", [new RowOp("add", Values: new() { ["id"] = "3", ["text"] = "‹secret›" })]).Written);
        var wb = new Workbook(book, dir);
        var t = wb.FindTable("log")!;
        Assert.False(GridEditor.Set(wb, Path.Combine(dir, "b.soro"), book, t, 0, "text", "password= ‹secret›").Ok);
        Assert.False(GridEditor.SetAt(wb, t, path, 0, null, "text", "password= ‹secret›").Ok);
        Assert.False(GridEditor.Paste(wb, book, "log", 0, "text", "‹secret›").Ok);
        Assert.Equal(was, File.ReadAllText(path));
        Assert.True(GridEditor.Set(wb, Path.Combine(dir, "b.soro"), book, t, 0, "text", "another").Ok);
    }
}
