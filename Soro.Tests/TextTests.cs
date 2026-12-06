using System.Text;

namespace Soro.Tests;

/// <summary>A book says what it is about in words: texts in Markdown between ```md and ```, its own and its tables'.</summary>
public class TextTests
{
    const string Csv = "id,kind,amount\na,tool,300\nb,server,1200\n";

    static Workbook Calc(string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "data.csv"), Csv, new UTF8Encoding(false));
        return new Workbook(book, dir);
    }

    const string Book = """
        book Costs

        ```md
        # Costs of the month
        What was *spent*. // not a comment here
        ```

        table items from data.csv
          ```md
          One row a purchase.

          - `amount` is in 円
            - with tax
          ```
          key id
          col amount : 円

        pivot byKind from items
          rows kind
          col total = sum(amount)
          ```md
          Servers are **most** of it.
          ```
          ```markdown
          A second text.
          ```

        view wide from byKind
          ```md
          The same, sideways.
          ```

        chart bars from byKind
          bar total
          ```md
          As bars.
          ```

        ```md
        Written last, the book's all the same.
        ```
        """;

    [Fact]
    public void A_text_is_the_books_at_the_margin_and_the_tables_under_a_table()
    {
        var wb = Calc(Book);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error || d.Message.Contains("view")), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        // The book's: as written, with the line of the fence. Two slashes are two slashes there.
        Assert.Equal(["# Costs of the month\nWhat was *spent*. // not a comment here", "Written last, the book's all the same."], wb.Decl.Texts.Select(t => t.Text));
        Assert.Equal(3, wb.Decl.Texts[0].Line);
        // A table's: without the indent of its fence, and with what is indented further still indented.
        var items = wb.Decl.Tables.Single(t => t.Name == "items");
        Assert.Equal("One row a purchase.\n\n- `amount` is in 円\n  - with tax", Assert.Single(items.Texts).Text);
        // The lines after a text are the table's as before.
        Assert.Equal(["id"], items.Keys);
        Assert.Equal(["Servers are **most** of it.", "A second text."], wb.Decl.Tables.Single(t => t.Name == "byKind").Texts.Select(t => t.Text));
        Assert.Equal("As bars.", Assert.Single(wb.Decl.Charts.Single().Texts).Text);
        Assert.Equal("The same, sideways.", Assert.Single(wb.Decl.Views.Single().Texts).Text);

        // What a screen is given, and what the report prints: the texts with their tables.
        var model = BookModel.Build(wb);
        Assert.Equal(2, model.Texts!.Count);
        Assert.Equal("One row a purchase.\n\n- `amount` is in 円\n  - with tax", model.Tables.Single(t => t.Name == "items").Texts!.Single().Text);
        Assert.Equal("As bars.", model.Charts.Single().Texts!.Single().Text);
        var report = TextReport.Render(wb).Replace("\r\n", "\n");
        Assert.Contains("book Costs\n  | # Costs of the month\n  | What was *spent*. // not a comment here\n", report);
        Assert.Contains("\n  | One row a purchase.\n  |\n  | - `amount` is in 円\n  |   - with tax\n", report);
    }

    [Theory]
    [InlineData("```md\nnever closed\n", "this text is not closed")]
    [InlineData("```sql\nselect 1\n```\n", "'```sql' does not open a text")]
    [InlineData("```md end\ntext\n```\n", "does not open a text")]
    [InlineData("table t from data.csv\n  ```md\n text\n  ```\n", "starts left of its fence")]
    [InlineData("value x = 1\n  ```md\n  text\n  ```\n", "the line above takes nothing under it")]
    [InlineData("```md\ntext\n```md\n", "closes the text with more than ```")]
    public void A_text_that_is_not_written_so_is_said_with_how_it_is_written(string book, string says)
    {
        var wb = Calc(book);
        Assert.Contains(wb.Diagnostics, d => d.Code == "DC110" && d.Message.Contains(says));
    }
}