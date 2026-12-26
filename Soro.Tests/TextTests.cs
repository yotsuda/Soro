using System.Text;

namespace Soro.Tests;

/// <summary>A book says what it is about in words: texts in Markdown under `about`, its own and its tables'; a page under `page NAME`.</summary>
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
        book "Costs"

        about
          # Costs of the month
          What was *spent*. // not a comment here

        table items from "data.csv"
          about
            One row a purchase.

            - `amount` is in 円
              - with tax
          key id
          col amount : 円

        pivot byKind from items
          rows kind
          col total = sum(amount)
          about
            Servers are **most** of it.
          about
            A second text.

        view wide from byKind
          about
            The same, sideways.

        chart bars from byKind
          kind bar
          y total
          about
            As bars.

        about
          Written last, the book's all the same.
        unit 円
        """;

    [Fact]
    public void A_text_is_the_books_at_the_margin_and_the_tables_under_a_table()
    {
        var wb = Calc(Book);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error || d.Message.Contains("view")), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        // The book's: as written, with the line of the fence. Two slashes are two slashes there.
        Assert.Equal(["# Costs of the month\nWhat was *spent*. // not a comment here", "Written last, the book's all the same."], wb.Decl.Texts.Select(t => t.Text));
        Assert.Equal(3, wb.LineOf(wb.Decl.Texts[0].At));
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
        Assert.Contains("book \"Costs\"\n  | # Costs of the month\n  | What was *spent*. // not a comment here\n", report);
        Assert.Contains("\n  | One row a purchase.\n  |\n  | - `amount` is in 円\n  |   - with tax\n", report);
    }

    [Theory]
    [InlineData("about\nvalue x = 1\n", "SR112", "`about` says nothing")]
    [InlineData("page p\n", "SR112", "`page p` says nothing")]
    [InlineData("table t from \"data.csv\"\n  about\n   text\n", "SR112", "is indented 3 spaces: a text is indented two spaces further than its `about` line (4 spaces)")]
    [InlineData("value x = 1\n  about\n    text\n", "SR112", "the line above takes nothing under it")]
    // (One way: a text of the book is at the margin. Indented under `book` it was the book's too, and a `colors` line put
    // between them made it a text under nothing.)
    [InlineData("book \"Sales\"\n  about\n    text\n", "SR112", "a text of the book is written at the margin, not under `book`")]
    // (A text named is a page: one word for a tab of text, as for a tab of rows.)
    [InlineData("about 所見\n  text\n", "SR110", "a tab of text alone is a page: page 所見")]
    [InlineData("table t from \"data.csv\"\n  about 所見\n    text\n", "SR110", "a page is written at the margin, page NAME")]
    // (A line of the text written two spaces short ends it: it is said as the line it is, and as one of the text.)
    [InlineData("table t from \"data.csv\"\n  about\n    One row a purchase.\n  amount is in 円\n", "SR110", "If it is a line of the text above, indent it two spaces further")]
    public void A_text_that_is_not_written_so_is_said_with_how_it_is_written(string book, string code, string says)
    {
        var wb = Calc(book);
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Message.Contains(says));
    }

    [Fact]
    public void A_block_of_code_in_a_text_is_written_as_Markdown_writes_one()
    {
        // (With no fence around the text, a fence in it is Markdown's own: three backticks, no more.)
        var wb = Calc("about\n  The query:\n\n  ```sql\n  select 1\n  ```\n\n  and on.\n");
        Assert.Equal("", string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message)));
        Assert.Equal("The query:\n\n```sql\nselect 1\n```\n\nand on.", wb.Decl.Texts.Single().Text);
    }

    const string Report = """
        page report
          # Costs
          **{{ count(items.id) }}** purchases, {{ sum(items.amount) }} in all.

          {{ items where amount > 500円 }}

          {{ byKind }}

          As it is written: `\{{ byKind }}`, a value as code: `{{ count(items.id) }}`, and in a block:
          ~~~
          {{ sum(items.amount) }}
          ~~~
          Nothing: {{ items where amount > 9999円 }}
          Wrong: {{ sum(items.nothing) }} and {{ nobody where x }} and {{ }}

        table items from "data.csv"
          key id
          col amount : 円
          show id, amount

        pivot byKind from items
          rows kind
          col total = sum(amount)
        unit 円
        """;

    [Fact]
    public void A_page_is_text_alone_and_a_text_quotes_values_and_rows_of_the_book()
    {
        var wb = Calc(Report);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        var page = Assert.Single(wb.Decl.Pages);
        Assert.Equal(("report", 1), (page.Name, wb.LineOf(page.At)));

        var model = BookModel.Build(wb).Pages!.Single();
        var text = model.Texts.Single();
        // As written, and as shown: a value where it was asked for, rows as a table of the columns their table shows
        // (numbers at the right), a table whole; a value between backticks as code, and `\{{` and a block of ~~~ as written.
        Assert.Contains("{{ count(items.id) }}", text.Text);
        var shown = text.Shown!;
        Assert.Contains("**2** purchases, 1,500 円 in all.", shown);
        Assert.Contains("\n\n| id | amount |\n|---|---:|\n| b | 1,200 円 |\n\n", shown);
        Assert.Contains("\n\n| kind | total |\n|---|---:|\n| tool | 300 円 |\n| server | 1,200 円 |\n\n", shown);
        Assert.Contains("As it is written: `{{ byKind }}`, a value as code: `2`, and in a block:\n~~~\n{{ sum(items.amount) }}\n~~~", shown);
        // No rows, and what cannot be answered, are said in their place.
        Assert.Contains("*items: no rows*", shown);
        Assert.Contains("⚠ `{{ sum(items.nothing) }}`: error SR201", shown);
        Assert.Contains("⚠ `{{ nobody where x }}`:", shown);
        Assert.Contains("⚠ `{{  }}`: nothing is asked", shown);
        Assert.DoesNotContain("\n\n\n", shown);
        // The report prints the page with what it quotes put in.
        Assert.Contains("page report\n  | # Costs\n  | **2** purchases, 1,500 円 in all.", TextReport.Render(wb).Replace("\r\n", "\n"));

        // More rows than a text shows: the first of them, and how many more there are.
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "data.csv"), "id,n\n" + string.Concat(Enumerable.Range(0, 50).Select(i => $"r{i},{i}\n")));
        var many = new Workbook("table rows from \"data.csv\"\nabout\n  {{ rows where n >= 10 }}\n", dir);
        var quoted = many.Embed(many.Decl.Texts.Single().Text);
        Assert.Equal(Workbook.MaxQuotedRows, quoted.Split('\n').Count(l => l.StartsWith("| r")));
        Assert.EndsWith("*… 20 more rows of 40*", quoted);
    }

    // (A reader filtered a pivot by the column of its rows, and the preview no longer showed it as a pivot: its rows
    // could not be opened, and the bar that says what it is made of was gone.)
    [Fact]
    public void A_pivot_that_is_filtered_in_its_preview_is_still_a_pivot_there()
    {
        var wb = Calc("table items from \"data.csv\"\n  col amount : 円\npivot byKind from items\n  rows kind\n  col total = sum(amount)\nunit 円\n");
        var pivot = wb.FindTable("byKind")!;
        var filter = new TableFilter(pivot.RowCount, [new ColumnFilter(0, "tool", null)], null, false);
        var model = BookModel.Build(wb, viewed: t => t == pivot ? (wb.Viewed(pivot, filter.Filters), filter) : null).Tables.Single(t => t.Name == "byKind");
        Assert.True(model.Pivot);
        Assert.Equal(1, model.RowCount);
        Assert.Equal("tool", model.Rows[0].Cells[0].Text);
        Assert.Equal("key", model.Columns[0].Kind);
    }

    [Fact]
    public void The_totals_of_a_table_that_is_filtered_are_of_the_rows_that_are_shown()
    {
        var wb = Calc("table items from \"data.csv\"\n  col amount : 円\n  total amount\npivot byKind from items\n  rows kind\n  col total = sum(amount)\n  total total\nunit 円\n");
        var items = wb.FindTable("items")!;
        Assert.Equal("1,500 円", wb.Format(items.Totals["amount"]));
        Assert.Equal("1,200 円", wb.Format(wb.Viewed(items, [new ColumnFilter(1, "server", null)]).Totals["amount"]));
        // Sorted only, every row is shown: the same total. No row: nothing to add up, which is zero.
        Assert.Equal("1,500 円", wb.Format(wb.Viewed(items, [], 2, true).Totals["amount"]));
        Assert.Equal("0", wb.Format(wb.Viewed(items, [new ColumnFilter(1, "nothing", null)]).Totals["amount"]));
        // Of a pivot too, and the screen is given it.
        var pivot = wb.FindTable("byKind")!;
        var filter = new TableFilter(pivot.RowCount, [new ColumnFilter(0, "tool", null)], null, false);
        var model = BookModel.Build(wb, viewed: t => t == pivot ? (wb.Viewed(pivot, filter.Filters), filter) : null).Tables.Single(t => t.Name == "byKind");
        Assert.Equal([null, "300 円"], model.Totals);
    }

    [Fact]
    public void A_text_quotes_the_columns_it_names_of_a_table_in_that_order()
    {
        var wb = Calc("table items from \"data.csv\"\n  col amount : 円\n  col double = amount * 2\nunit 円\n");
        Assert.Equal("| amount | id |\n|---:|---|\n| 300 円 | a |\n| 1,200 円 | b |", wb.Embed("{{ items show amount, id }}"));
        Assert.Equal("| double | kind |\n|---:|---|\n| 2,400 円 | server |", wb.Embed("{{ items show double,kind where amount > 1000円 }}"));
        // (The names there are to choose from are the finding's, SR257: in a sentence they made it a paragraph. Soro-Lab r77.)
        Assert.Contains("'items' has no column 'price' (the finding of the line lists the names)", wb.Embed("{{ items show id, price }}"));
        Assert.Contains("a column is missing after `items show`", wb.Embed("{{ items show id, }}").Replace("\\", ""));
        Assert.Contains("unknown table 'nobody'", wb.Embed("{{ nobody show id }}"));
        // (DESIGN.md §11.113: `show` and `where` either way round; §11.89: the colon it was written with once is not read so.)
        Assert.Equal(wb.Embed("{{ items show id where amount > 1000円 }}"), wb.Embed("{{ items where amount > 1000円 show id }}"));
        Assert.Contains("| id |", wb.Embed("{{ items where amount > 1000円 show id }}"));
        Assert.DoesNotContain("| id |", wb.Embed("{{ items: id }}"));
        // Asked on the command line and by an AI (soro query), it is the same question.
        // (Where each row is written, as rows of a file are listed by default: what a finding cites. DESIGN.md §11.107.)
        Assert.Equal("items: 1 of 2 rows\n    amount  id  at\n  1,200 円  b   data.csv:3", wb.Query("items show amount, id where kind = \"server\"").Replace("\r\n", "\n"));
        Assert.Equal("items: 1 of 2 rows\n    amount  id\n  1,200 円  b", wb.Query("items show amount, id where kind = \"server\"", places: false).Replace("\r\n", "\n"));
    }

    [Fact]
    public void Each_line_of_a_text_shown_says_the_line_it_is_written_on()
    {
        // (So that a click on a block of a text in the preview goes to its line: a table quoted is several lines of one,
        // and the empty lines around it are made one.)
        var wb = Calc("table items from \"data.csv\"\n  col amount : 円\nunit 円\n");
        var written = "\n# Items\n\nThere are {{ count(items.id) }}.\n\n{{ items show id }}\n\nThe end.\n";
        var (text, lines) = wb.Embedded(written);
        Assert.Equal(wb.Embed(written), text);
        Assert.Equal("# Items\n\nThere are 2.\n\n| id |\n|---|\n| a |\n| b |\n\nThe end.", text);
        Assert.Equal([1, 2, 3, 4, 5, 5, 5, 5, 5, 7], lines);
        Assert.Equal([0, 0, 0, 0], wb.Embedded("{{ items show id }}").Lines);
        // Quoting nothing, each line is its own.
        Assert.Equal(("# Plain\ntext", (int[]?)null), wb.Embedded("# Plain\ntext"));
        // The preview is given them with the text shown, and only then.
        var model = BookModel.Build(Calc("table items from \"data.csv\"\nabout\n  There are {{ count(items.id) }}.\nabout\n  Plain.\n"));
        Assert.Equal([0], model.Texts![0].ShownLines);
        Assert.Null(model.Texts[1].ShownLines);
    }

    [Fact]
    public void Where_a_text_shown_differs_from_the_text_written_is_told_by_place()
    {
        // (So that what is selected in the text is found in the preview, letter for letter, and the other way.
        // DESIGN.md §11.474.)
        var wb = Calc("table items from \"data.csv\"\n  col amount : 円\nunit 円\n");
        // Every span, put back, gives the text written: the letters between them are the same in both.
        void Same(string written)
        {
            var (text, _) = wb.Embedded(written);
            string[] shown = text.Split('\n'), lines = written.Split('\n');
            var spans = wb.SpansOf(written)!;
            var of = wb.Embedded(written).Lines!;
            for (int k = 0; k < shown.Length; k++)
            {
                if (of[k] < 0 || k > 0 && of[k - 1] == of[k]) continue;
                // The lines shown of one line written, with each span of that line put back from the last to the first.
                int last = k;
                while (last + 1 < shown.Length && of[last + 1] == of[k]) last++;
                var made = string.Join("\n", shown[k..(last + 1)]);
                int Place(int line, int column) => shown[k..line].Sum(l => l.Length + 1) + column;
                foreach (var s in spans.Where(s => s[0] == of[k]).Reverse())
                    made = made[..Place(s[3], s[4])] + lines[of[k]][s[1]..s[2]] + made[Place(s[5], s[6])..];
                Assert.Equal(lines[of[k]].TrimEnd(), made.TrimEnd());
            }
        }
        var one = "There are {{ count(items.id) }} of them, `{{ count(items.id) }}` and \\{{ so }}.";
        Assert.Equal("There are 2 of them, `2` and {{ so }}.", wb.Embed(one));
        // (The last of each: 2 a number whose rows can be told, 1 any other quote, one as code too, 0 `\{{`.)
        Assert.Equal([[0, 10, 31, 0, 10, 0, 11, 2], [0, 42, 63, 0, 22, 0, 23, 1], [0, 69, 72, 0, 29, 0, 31, 0]], wb.SpansOf(one));
        Same(one);
        // Rows quoted are several lines of one; the empty lines taken away move what is under them.
        var rows = "\n# Items\n\n{{ items show id }}\n\nThe end, {{ count(items.id) }}.\n";
        Assert.Equal("# Items\n\n| id |\n|---|\n| a |\n| b |\n\nThe end, 2.", wb.Embed(rows));
        // (The rows end with their line: the place after them is the start of the line under them.)
        Assert.Equal([[3, 0, 19, 2, 0, 6, 0, 1], [5, 9, 30, 7, 9, 7, 10, 2]], wb.SpansOf(rows));
        Same(rows);
        // The blank beside a quote that is not written is of the quote.
        var joined = "窓は {{ count(items.id) }} 件。";
        Assert.Equal("窓は 2 件。", wb.Embed(joined));
        Same(joined);
        // Quoting nothing, nothing differs; and the preview is given the places with the text shown.
        Assert.Null(wb.SpansOf("# Plain\ntext"));
        var model = BookModel.Build(Calc("table items from \"data.csv\"\nabout\n  There are {{ count(items.id) }}.\nabout\n  Plain.\n"));
        Assert.Equal([[0, 10, 31, 0, 10, 0, 11, 2]], model.Texts![0].Spans);
        Assert.Null(model.Texts[1].Spans);
    }

    [Theory]
    [InlineData("table t from \"data.csv\"\n  page report\n    text\n", "SR110", "unknown keyword 'page'")]
    [InlineData("page two words\n  text\n", "SR112", "after a page's name stands its title in quotes: page two \"words\"")]
    [InlineData("table report from \"data.csv\"\npage report\n  text\n", "SR202", "'report' is defined twice")]
    [InlineData("page a\n  text\npage a\n  more\n", "SR202", "'a' is defined twice")]
    public void A_page_that_is_not_written_so_is_said(string book, string code, string says)
    {
        var wb = Calc(book);
        Assert.Contains(wb.Diagnostics, d => d.Code == code && d.Message.Contains(says));
    }

    [Fact]
    public void A_text_opened_with_more_backticks_holds_fences_of_its_own()
    {
        // Opened with four, closed with four: a line of three inside is the Markdown's own fence (a score of Lily#, a query).
        var wb = Calc("about\n  The tune:\n\n  ```lily#\n  score { c'4 }\n  ```\n\n  and on.\n\ntable items from \"data.csv\"\n  about\n    ```sql\n    select 1\n    ```\n  key id\n");
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        Assert.Equal("The tune:\n\n```lily#\nscore { c'4 }\n```\n\nand on.", wb.Decl.Texts.Single().Text);
        var items = wb.Decl.Tables.Single();
        Assert.Equal("```sql\nselect 1\n```", items.Texts.Single().Text);
        Assert.Equal(["id"], items.Keys);
    }
}
