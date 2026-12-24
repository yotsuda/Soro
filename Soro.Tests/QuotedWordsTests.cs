namespace Soro.Tests;

/// <summary>
/// Every word that says something in words takes it in quotes (DESIGN.md §11.344): `book "…"`, `note "…"`, as `title
/// "…"` did. Unquoted, the rest of the line was taken as it stood, and a line of a text under `about` written not deep
/// enough, `note これは…`, was read as the table's note with nothing said.
/// </summary>
public class QuotedWordsTests
{
    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), "id,price\na,100\nb,200\n");
        return dir;
    }

    [Fact]
    public void A_note_and_a_title_are_texts_in_quotes()
    {
        var wb = new Workbook("book \"保守見積\"\n  note \"2027 年度\"\ntable items from \"items.csv\"\n  key id\n  note `the \"price\" of each`\n  col price : number\n    note \"税抜き\"\n", Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("保守見積", wb.Decl.Title);
        Assert.Equal("the \"price\" of each", wb.FindTable("items")!.Decl.Note);
        Assert.Equal("税抜き", wb.FindTable("items")!.Find("price")!.Decl!.Note);
        // (`book` alone, its note under it: no title.)
        Assert.DoesNotContain(new Workbook("book\n  note \"x\"\nvalue a = 1\n", Dir()).Diagnostics, d => d.Severity == Severity.Error);
    }

    [Theory]
    [InlineData("book 保守見積\nvalue a = 1\n", "write what it says in quotes: book \"保守見積\"")]
    [InlineData("table items from \"items.csv\"\n  note 品目ごとの単価\n", "write what it says in quotes: note \"品目ごとの単価\"")]
    [InlineData("table items from \"items.csv\"\n  note\n", "write: note \"WHAT IT SAYS\"")]
    public void A_word_that_takes_words_unquoted_is_refused_with_how_it_is_written(string book, string said)
    {
        var wrong = Assert.Single(new Workbook(book, Dir()).Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("SR110", wrong.Code);
        Assert.Contains(said, wrong.Message);
    }

    // The hole the rule closes: a line of a table's text, two too few in, that begins with `note`.
    [Fact]
    public void A_line_of_a_text_written_not_deep_enough_is_no_note()
    {
        var wb = new Workbook("table items from \"items.csv\"\n  key id\n  about\n    単価の表。\n  note これは税抜きの単価\n", Dir());
        var wrong = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("write what it says in quotes: note \"これは税抜きの単価\". If it is a line of the text above, indent it two spaces further than its `about`", wrong.Message);
        Assert.Null(wb.FindTable("items")?.Decl.Note);
    }
}
