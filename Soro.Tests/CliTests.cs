using System.Diagnostics;

namespace Soro.Tests;

/// <summary>
/// The command line itself (Soro.Cli/Program.cs), run as the program it is: what it ends with (0, 1 where a book has
/// an error or what was asked was not answered, 2 where what it was asked cannot be read), and that what is said
/// goes where it is looked for. It was tried by hand alone (code review of 2026-12-26): the tests call what it calls,
/// not it.
/// </summary>
public class CliTests
{
    static (int Exit, string Out, string Err) Soro(params string[] args)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8 };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "soro.dll"));
        foreach (string arg in args) start.ArgumentList.Add(arg);
        // (One heap: many of these run beside the other tests.)
        start.Environment["DOTNET_gcServer"] = "0";
        using var run = Process.Start(start)!;
        var said = run.StandardError.ReadToEndAsync();
        string written = run.StandardOutput.ReadToEnd();
        run.WaitForExit();
        return (run.ExitCode, written.Replace("\r\n", "\n"), said.Result.Replace("\r\n", "\n"));
    }

    static string Book(string text, params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, content) in files) File.WriteAllText(Path.Combine(dir, name), content);
        string book = Path.Combine(dir, "b.soro");
        File.WriteAllText(book, text);
        return book;
    }

    const string Items = "table items from \"items.csv\"\n  key id\n  col price : number\n\nvalue total = sum(items.price)\n";
    const string ItemsCsv = "id,price\na,100\nb,200\n";

    [Fact]
    public void Check_ends_with_0_of_a_book_that_holds_1_of_one_that_does_not_and_2_of_what_cannot_be_read()
    {
        string good = Book(Items + "\ncheck total = 300\n", ("items.csv", ItemsCsv));
        var (exit, said, wrong) = Soro("check", good);
        Assert.True(exit == 0, said + wrong);
        Assert.Contains("value total = 300", said);
        Assert.Contains("checks: 1 of 1 hold", said);
        string bad = Book(Items + "\ncheck total = 301\n", ("items.csv", ItemsCsv));
        Assert.Equal(1, Soro("check", bad).Exit);
        // Several: each in turn, and 1 when one of them did not end well.
        var both = Soro("check", good, bad, "--brief");
        Assert.Equal(1, both.Exit);
        Assert.Contains("b.soro", both.Out);
        // As JSON.
        var json = Soro("check", good, "--json");
        Assert.Equal(0, json.Exit);
        Assert.StartsWith("{", json.Out.TrimStart());
        // What cannot be read: an option it has not, an option without its value, a file that is not there, no command.
        var option = Soro("check", good, "--jsoon");
        Assert.Equal(2, option.Exit);
        Assert.Contains("soro check has no option --jsoon (it has: --rows, --json, --brief, --strict)", option.Err);
        Assert.Equal(2, Soro("check", good, "--rows", "--json").Exit);
        Assert.Equal(2, Soro("check", good, "--json", "--json").Exit);
        Assert.Equal(2, Soro("explain", Path.Combine(TestDirs.New(), "none.soro"), "total").Exit);
        Assert.Equal(2, Soro().Exit);
        Assert.Equal(2, Soro("chekc", good).Exit);
    }

    [Fact]
    public void A_question_is_answered_on_the_output_and_one_not_answered_says_why_on_the_errors()
    {
        string book = Book(Items, ("items.csv", ItemsCsv));
        var asked = Soro("query", book, "sum(items.price where price > 100)");
        Assert.True(asked.Exit == 0, asked.Out + asked.Err);
        Assert.Contains("=> 200", asked.Out);
        var rows = Soro("query", book, "items where price > 100", "--places");
        Assert.Equal(0, rows.Exit);
        Assert.Contains("items.csv:3", rows.Out);
        var none = Soro("query", book, "sum(nothing.price)");
        Assert.Equal(1, none.Exit);
        Assert.Contains("nothing", none.Err);
        // (A question that begins with `--`, after `--`.)
        Assert.Equal(0, Soro("query", book, "--", "--1 + total").Exit);
        var how = Soro("explain", book, "total");
        Assert.Equal(0, how.Exit);
        Assert.Contains("300", how.Out);
        Assert.Equal(1, Soro("explain", book, "nothing").Exit);
    }

    [Fact]
    public void An_export_is_written_where_no_file_is_and_over_no_file_the_book_reads()
    {
        string book = Book(Items + "\npage p\n  {{ total }}\n", ("items.csv", ItemsCsv));
        string dir = Path.GetDirectoryName(book)!, workbook = Path.Combine(dir, "out.xlsx"), data = Path.Combine(dir, "items.csv");
        var written = Soro("export", book, workbook);
        Assert.True(written.Exit == 0, written.Out + written.Err);
        Assert.True(File.Exists(workbook));
        // A file there that Soro did not write as it is: not without --force. A file the book reads, and the book: never.
        File.WriteAllText(workbook, "another's");
        Assert.NotEqual(0, Soro("export", book, workbook).Exit);
        Assert.Equal("another's", File.ReadAllText(workbook));
        Assert.Equal(0, Soro("export", book, workbook, "--force").Exit);
        var over = Soro("export", book, data, "--tab", "items", "--force");
        Assert.Equal(1, over.Exit);
        Assert.Contains("items.csv is a file the book reads", over.Err + over.Out);
        Assert.Equal(ItemsCsv, File.ReadAllText(data));
        Assert.NotEqual(0, Soro("export", book, book, "--tab", "p", "--force").Exit);
        // A tab: a page as Markdown, a table as CSV.
        string page = Path.Combine(dir, "p.md");
        Assert.Equal(0, Soro("export", book, page, "--tab", "p").Exit);
        Assert.Contains("300", File.ReadAllText(page));
        Assert.Equal(2, Soro("export", book, "--tab").Exit);
        // A book that cannot be read is not written out.
        string broken = Book("table t\n  key id\n  col x = nothing + 1\n  - 1\n\ntabel u\n");
        Assert.Equal(1, Soro("export", broken, Path.Combine(Path.GetDirectoryName(broken)!, "o.xlsx")).Exit);
    }

    [Fact]
    public void The_version_and_the_help_are_said()
    {
        var version = Soro("--version");
        Assert.Equal(0, version.Exit);
        Assert.StartsWith("soro ", version.Out);
        var help = Soro("--help");
        Assert.Equal(0, help.Exit);
        Assert.Contains("soro check BOOK.soro", help.Out);
    }
}
