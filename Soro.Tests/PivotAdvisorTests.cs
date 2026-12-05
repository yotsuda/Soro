using System.Text;

namespace Soro.Tests;

/// <summary>The pivot chosen for a CSV file is one a person would choose first, and the book made of it calculates.</summary>
public class PivotAdvisorTests
{
    // The book made for a file, calculated: it must have no error, and its check (the pivot's total is the file's) must hold.
    static (string Book, Workbook Calculated) Advise(string csv, bool japanese = false, string name = "sales.csv")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, name), csv, new UTF8Encoding(false));
        var advice = PivotAdvisor.For(Path.Combine(dir, name), japanese);
        Assert.NotNull(advice.Book);
        var wb = new Workbook(advice.Book!, dir);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), advice.Book + "\n" + string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        return (advice.Book!, wb);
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
        Assert.Contains("pivot summary from data\n  rows payee\n  cols month\n  cell sum(amount)\n  col total = sum(amount)\n  total cell, total", book.Replace("\r\n", "\n"));
        Assert.Contains("check sum(summary.total) = sum(data.amount)", book);
        // id numbers the rows: it is not what is summed, and not what names them.
        Assert.DoesNotContain("id", book.Split('\n').Where(l => l.StartsWith("  ")).SelectMany(l => l.Split(' ', '(', ')')));
        var pivot = wb.Tables.Single(t => t.Name == "summary");
        Assert.Equal(40, pivot.RowCount);
    }

    [Fact]
    public void In_Japanese_with_names_that_are_taken_and_cells_that_are_empty()
    {
        // 計 and 月 are columns of the file already: the names made are others. 金額 has empty cells.
        var csv = "科目,担当,金額,計,月\n" + Rows(60, i => $"{(i % 2 == 0 ? "外注" : "通信")},{"田中,鈴木,佐藤".Split(',')[i % 3]},{(i % 7 == 0 ? "" : (i * 100).ToString())},x{i},2027-{i % 3 + 1:00}");
        var (book, wb) = Advise(csv, japanese: true, name: "経費.csv");
        Assert.Contains("table データ from 経費.csv", book);
        // 月 is a column of months as it is: used across without a formula. 担当 (three names) goes down; 科目 (two) is left.
        Assert.Contains("pivot 集計 from データ\n  rows 担当\n  cols 月\n  cell sum(金額 ?? 0)\n  col 計2 = sum(金額 ?? 0)\n  total cell, 計2", book.Replace("\r\n", "\n"));
        Assert.DoesNotContain(".month", book);
        Assert.Equal(3, wb.Tables.Single(t => t.Name == "集計").RowCount);
    }

    [Fact]
    public void Without_a_date_a_second_column_of_names_goes_across_and_without_numbers_the_rows_are_counted()
    {
        var csv = "region,status,owner\n" + Rows(90, i => $"r{i % 9},{(i % 3 == 0 ? "open" : "closed")},o{i}");
        var (book, wb) = Advise(csv);
        Assert.Contains("pivot summary from data\n  rows region\n  cols status\n  cell count()\n  col total = count()\n  total cell, total", book.Replace("\r\n", "\n"));
        Assert.Equal(9, wb.Tables.Single(t => t.Name == "summary").RowCount);

        // One column of names and a column of amounts: no column across.
        var (plain, _) = Advise("shop,amount\n" + Rows(30, i => $"s{i % 5},{i * 10}"));
        Assert.Contains("pivot summary from data\n  rows shop\n  col total = sum(amount)\n  total total", plain.Replace("\r\n", "\n"));

        // Only a date and amounts: by month.
        var (monthly, _) = Advise("date,amount\n" + Rows(30, i => $"2027-{i % 4 + 1:00}-10,{i * 10}"));
        Assert.Contains("  rows month\n  col total = sum(amount)", monthly.Replace("\r\n", "\n"));
    }

    [Fact]
    public void A_file_with_nothing_to_group_by_is_said_to_be_so()
    {
        var dir = TestDirs.New();
        string Refused(string csv)
        {
            var path = Path.Combine(dir, "x.csv");
            File.WriteAllText(path, csv);
            var advice = PivotAdvisor.For(path);
            Assert.Null(advice.Book);
            return advice.Message;
        }
        Assert.Contains("no rows", Refused("a,b\n"));
        Assert.Contains("No column to group", Refused("id,note\n" + Rows(30, i => $"{i},note {i}")));
        Assert.Contains("rename the columns", Refused("Order Date,Unit Price\n2027-01-01,5\n2027-01-02,6\n"));
    }
}
