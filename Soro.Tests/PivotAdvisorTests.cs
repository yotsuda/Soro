using System.Text;

namespace Soro.Tests;

/// <summary>The pivot chosen for a CSV file is one a person would choose first, and the book made of it calculates.</summary>
public class PivotAdvisorTests
{
    // The book made for a file, calculated: it must have no error, and its check (the pivot's total is the file's) must hold.
    static (string Book, Workbook Calculated) Advise(string csv, bool japanese = false, string name = "sales.csv", string? by = null)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, name), csv, new UTF8Encoding(false));
        var advice = PivotAdvisor.For(Path.Combine(dir, name), japanese, by);
        Assert.NotNull(advice.Book);
        var wb = new Workbook(advice.Book!, dir);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), advice.Book + "\n" + string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        // What the text quotes of the book is answered: a quote that cannot be is no error of the book, but a ⚠ in its text.
        var shown = wb.Embed(TextOf(advice.Book!));
        Assert.DoesNotContain("⚠", shown);
        return (advice.Book!, wb);
    }

    // The book's text: the lines under its `about`, without their two spaces.
    static string TextOf(string book)
    {
        var lines = book.Replace("\r\n", "\n").Split('\n');
        int from = Array.IndexOf(lines, "about") + 1;
        return string.Join("\n", lines.Skip(from).TakeWhile(l => l.Length == 0 || l.StartsWith("  ")).Select(l => l.Length == 0 ? l : l[2..])).TrimEnd('\n');
    }

    [Fact]
    public void The_book_says_what_it_holds_in_its_text_and_draws_the_pivot_the_months_and_the_rows_by_another_column()
    {
        // DESIGN.md §11.84: no comments over the book; an `about` text under its title, with the figure the file comes to.
        string[] kinds = ["server", "tool", "travel"];
        var csv = "id,date,kind,payee,amount,memo\n" + Rows(120, i => $"{i + 1},2027-{i % 6 + 1:00}-{i % 28 + 1:00},{kinds[i % 3]},p{i % 40},{(i * 37) % 900 + 100},m{i}");
        var (book, wb) = Advise(csv);
        var lines = book.Replace("\r\n", "\n").Split('\n');
        Assert.DoesNotContain(lines, l => l.StartsWith("//"));
        Assert.Equal(["book \"sales\"", "", "about"], lines[..3]);
        Assert.Contains("amount comes to **{{ sum(data.amount) }}** in {{ count(data.id) }} rows.", book);
        Assert.Contains("in 120 rows.", wb.Embed(TextOf(book)));
        // The pivot drawn; the months as a line; the rows by the column of fewest names left (kind).
        Assert.Contains("chart summaryChart from summary\n  kind bar\n  y total", book.Replace("\r\n", "\n"));
        Assert.Contains("pivot byMonth from data\n  rows month\n  col total = sum(amount)\n\nchart trend from byMonth\n  kind line\n  y total", book.Replace("\r\n", "\n"));
        Assert.Contains("pivot byKind from data\n  rows kind\n  col total = sum(amount)\n  total total", book.Replace("\r\n", "\n"));
        Assert.Equal(6, wb.Tables.Single(t => t.Name == "byMonth").RowCount);
        Assert.Equal(3, wb.Tables.Single(t => t.Name == "byKind").RowCount);
        // Every part the text names is in the book.
        foreach (var named in new[] { "summary", "summaryChart", "byMonth", "trend", "byKind" }) Assert.Contains($"**{named}**", book);

        // The months down the rows already: drawn as a line, and no second pivot of them.
        var (monthly, _) = Advise("date,amount\n" + Rows(30, i => $"2027-{i % 4 + 1:00}-10,{i * 10}"));
        Assert.Contains("chart trend from summary\n  kind line", monthly.Replace("\r\n", "\n"));
        Assert.DoesNotContain("byMonth", monthly);

        // In Japanese: the names made are Japanese, and those that are taken are not used.
        var (ja, jwb) = Advise("科目,担当,金額,日付\n" + Rows(60, i => $"{(i % 2 == 0 ? "外注" : "通信")},{"田中,鈴木,佐藤".Split(',')[i % 3]},{i * 100},2027-{i % 3 + 1:00}-05"), japanese: true, name: "経費.csv");
        Assert.Contains("chart 集計グラフ from 集計\n  kind bar", ja.Replace("\r\n", "\n"));
        Assert.Contains("pivot 月別 from データ", ja);
        Assert.Contains("chart 推移 from 月別\n  kind line", ja.Replace("\r\n", "\n"));
        Assert.Contains("pivot 科目別 from データ", ja);
        Assert.Contains("金額 の合計は **{{ sum(データ.金額) }}**", ja);
        Assert.Equal(2, jwb.Tables.Single(t => t.Name == "科目別").RowCount);
    }

    static string Rows(int count, Func<int, string> row) => string.Concat(Enumerable.Range(0, count).Select(i => row(i) + "\n"));

    [Fact]
    public void A_kind_down_the_months_of_a_date_across_and_the_amounts_summed()
    {
        string[] kinds = ["server", "tool", "travel"];
        var csv = "id,date,kind,payee,amount,memo\n" + Rows(120, i => $"{i + 1},2027-{i % 6 + 1:00}-{i % 28 + 1:00},{kinds[i % 3]},p{i % 40},{(i * 37) % 900 + 100},m{i}");
        var (book, wb) = Advise(csv);
        Assert.Contains("table data from sales.csv", book);
        Assert.Contains("  col month = date.yearMonth", book);
        // payee has more names than kind, and both come again: the one with more names goes down, the months across.
        Assert.Contains("pivot summary from data\n  rows payee\n  across month\n  cell sum(amount)\n  col total = sum(amount)\n  total cell, total", book.Replace("\r\n", "\n"));
        Assert.Contains("check \"the pivot's total is the file's\" sum(summary.total) = sum(data.amount)", book);
        // id numbers the rows: it is not what is summed, and not what names them.
        Assert.DoesNotContain("id", book.Split('\n').Where(l => l.StartsWith("  ")).SelectMany(l => l.Split(' ', '(', ')')));
        var pivot = wb.Tables.Single(t => t.Name == "summary");
        Assert.Equal(40, pivot.RowCount);
    }

    [Fact]
    public void A_column_chosen_in_the_grid_is_the_one_the_rows_are_grouped_by_or_the_one_summed()
    {
        // DESIGN.md §11.75: from the name of a column in the file's grid, "sum up by it" (or "add it up").
        string[] kinds = ["server", "tool", "travel"];
        var csv = "id,date,kind,payee,amount,qty,memo\n" + Rows(120, i => $"{i + 1},2027-{i % 6 + 1:00}-{i % 28 + 1:00},{kinds[i % 3]},p{i % 40},{(i * 37) % 900 + 100},{i % 5 + 1},m{i}");
        string Pivot(string? by) => Advise(csv, by: by).Book.Replace("\r\n", "\n");
        // A column of names: down the rows, in place of the one Soro would choose (payee); the months still across.
        Assert.Contains("  rows kind\n  across month\n  cell sum(amount)", Pivot("kind"));
        Assert.Equal(3, Advise(csv, by: "kind").Calculated.Tables.Single(t => t.Name == "summary").RowCount);
        // A column of numbers that are amounts: it is what is added up.
        Assert.Contains("  rows payee\n  across month\n  cell sum(qty)", Pivot("qty"));
        Assert.Contains("check \"the pivot's total is the file's\" sum(summary.total) = sum(data.qty)", Pivot("qty"));
        // A date: its months down the rows.
        Assert.Contains("  col month = date.yearMonth", Pivot("date"));
        Assert.Contains("  rows month\n  col total = sum(amount)", Pivot("date"));
        // A column of a name for every row: down the rows all the same (the reader asked for it).
        Assert.Contains("  rows memo\n", Pivot("memo"));
        // A name the file does not have: chosen as if none were.
        Assert.Equal(Pivot(null), Pivot("nothing"));
    }

    [Fact]
    public void In_Japanese_with_names_that_are_taken_and_cells_that_are_empty()
    {
        // 計 and 月 are columns of the file already: the names made are others. 金額 has empty cells.
        var csv = "科目,担当,金額,計,月\n" + Rows(60, i => $"{(i % 2 == 0 ? "外注" : "通信")},{"田中,鈴木,佐藤".Split(',')[i % 3]},{(i % 7 == 0 ? "" : (i * 100).ToString())},x{i},2027-{i % 3 + 1:00}");
        var (book, wb) = Advise(csv, japanese: true, name: "経費.csv");
        Assert.Contains("table データ from 経費.csv", book);
        // 月 is a column of months as it is: used across without a formula. 担当 (three names) goes down; 科目 (two) is left.
        Assert.Contains("pivot 集計 from データ\n  rows 担当\n  across 月\n  cell sum(金額 ?? 0)\n  col 計2 = sum(金額 ?? 0)\n  total cell, 計2", book.Replace("\r\n", "\n"));
        Assert.DoesNotContain(".month", book);
        Assert.Equal(3, wb.Tables.Single(t => t.Name == "集計").RowCount);
    }

    [Fact]
    public void Without_a_date_a_second_column_of_names_goes_across_and_without_numbers_the_rows_are_counted()
    {
        var csv = "region,status,owner\n" + Rows(90, i => $"r{i % 9},{(i % 3 == 0 ? "open" : "closed")},o{i}");
        var (book, wb) = Advise(csv);
        Assert.Contains("pivot summary from data\n  rows region\n  across status\n  cell count()\n  col total = count()\n  total cell, total", book.Replace("\r\n", "\n"));
        Assert.Equal(9, wb.Tables.Single(t => t.Name == "summary").RowCount);

        // One column of names and a column of amounts: no column across.
        var (plain, _) = Advise("shop,amount\n" + Rows(30, i => $"s{i % 5},{i * 10}"));
        Assert.Contains("pivot summary from data\n  rows shop\n  col total = sum(amount)\n  total total", plain.Replace("\r\n", "\n"));

        // Only a date and amounts: by month.
        var (monthly, _) = Advise("date,amount\n" + Rows(30, i => $"2027-{i % 4 + 1:00}-10,{i * 10}"));
        Assert.Contains("  rows month\n  col total = sum(amount)", monthly.Replace("\r\n", "\n"));
    }

    [Fact]
    public void A_file_with_nothing_to_group_by_gets_its_book_all_the_same_with_the_table_and_no_pivot()
    {
        // The reader asked for the book of the file. That there is no pivot to recommend is said, in the book and in
        // the message; it is not put in the way of the book (a file of two rows used to get nothing but a refusal).
        var dir = TestDirs.New();
        (string Book, string Message) Plain(string csv)
        {
            var path = Path.Combine(dir, "x.csv");
            File.WriteAllText(path, csv);
            var advice = PivotAdvisor.For(path);
            Assert.NotNull(advice.Book);
            Assert.DoesNotContain(advice.Book!.Split('\n'), l => l.StartsWith("pivot ") || l.StartsWith("//"));
            // The book it makes is one Soro reads without an error.
            File.WriteAllText(Path.Combine(dir, "x.soro"), advice.Book);
            Assert.DoesNotContain(Workbook.Load(Path.Combine(dir, "x.soro")).Diagnostics, d => d.Severity == Severity.Error);
            return (advice.Book, advice.Message);
        }
        Assert.Contains("no rows yet", Plain("a,b\n").Message);
        Assert.Contains("no column has few names that come again", Plain("id,note\n" + Rows(30, i => $"{i},note {i}")).Message);
        Assert.Contains("rename the columns", Plain("Order Date,Unit Price\n2027-01-01,5\n2027-01-02,6\n").Message);
        // A file of two rows, a column of numbers: the table, with that column added up.
        var (small, said) = Plain("列1,列2,列3\nあいうえお,かきくけこ,35\nあいうえほえほえ,かきくけほえほえ,25\n");
        Assert.Contains("table x from x.csv\n  total 列3\n", small.Replace("\r\n", "\n"));
        Assert.StartsWith("A book was made with the table and no pivot", said);
    }
}
