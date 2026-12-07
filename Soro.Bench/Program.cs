// Times the CSV layer on made-up files of several sizes, and the book layer on the same data.
//
//   dotnet run -c Release --project Soro.Bench [rows ...]      default: 10000 100000 1000000
//
// Run it on a quiet machine. Each figure is the median of several runs after a warm-up; "max" is
// the slowest of them. Times are milliseconds.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Soro;
using Soro.Lsp;
using Soro.Syntax;
using Nerdbank.Streams;
using StreamJsonRpc;

Console.OutputEncoding = Encoding.UTF8;
var sizes = args.Length > 0 ? args.Select(int.Parse).ToArray() : [10_000, 100_000, 1_000_000];

Console.WriteLine($"{Environment.ProcessorCount} logical processors, .NET {Environment.Version}, {(IsRelease() ? "Release" : "DEBUG: the figures mean nothing")}");
foreach (int rows in sizes)
{
    Console.WriteLine();
    Console.WriteLine($"=== {rows:N0} rows ===");
    var text = Make(rows);
    Console.WriteLine($"text: {text.Length / 1_000_000.0:N1} million characters");
    Tree(text, rows);
    await Server(text, rows);
    Book(text, rows);
}

static bool IsRelease()
{
#if DEBUG
    return false;
#else
    return true;
#endif
}

// A file like a ledger of expenses: a date, two words, an amount, a name, a note now and then.
static string Make(int rows)
{
    string[] accounts = ["サーバー", "ツール", "外注", "通信費", "消耗品"], payees = ["Azure", "GitHub", "デザイン事務所", "JetBrains", "Cloudflare"];
    var sb = new StringBuilder("日付,科目,支払先,金額,担当,メモ\n");
    var day = new DateOnly(2027, 1, 1);
    for (int r = 0; r < rows; r++)
    {
        sb.Append(day.AddDays(r % 365).ToString("yyyy-MM-dd")).Append(',').Append(accounts[r % 5]).Append(',').Append(payees[r * 7 % 5]).Append(',')
          .Append(1000 + r * 37 % 90000).Append(',').Append(r % 3 == 0 ? "鈴木" : "田中").Append(',').Append(r % 4 == 0 ? $"r{r} のメモ" : "").Append('\n');
    }
    return sb.ToString();
}

static (double Median, double Max) Time(int runs, Action action)
{
    action();                                   // warm-up
    var times = new double[runs];
    for (int i = 0; i < runs; i++)
    {
        var watch = Stopwatch.StartNew();
        action();
        times[i] = watch.Elapsed.TotalMilliseconds;
    }
    Array.Sort(times);
    return (times[runs / 2], times[^1]);
}

static void Report(string what, (double Median, double Max) t) => Console.WriteLine($"{what,-58} {t.Median,9:N3} ms   (max {t.Max:N3})");

static void Tree(string text, int rows)
{
    long before = GC.GetTotalMemory(true);
    var tree = CsvTree.Parse(text);
    long held = GC.GetTotalMemory(true) - before;
    Report("read the whole file into a tree", Time(rows > 200_000 ? 3 : 7, () => CsvTree.Parse(text)));
    Console.WriteLine($"{"the tree holds",-58} {held / 1_000_000.0,9:N1} MB");

    // One character typed, then deleted again, at three places: every other record is shared.
    foreach (var (name, line) in new[] { ("start", 1), ("middle", rows / 2), ("end", rows) })
    {
        var t = Time(201, () =>
        {
            var typed = tree.WithChange(line, 3, line, 3, "7");
            typed.WithChange(line, 3, line, 4, "");
        });
        Report($"a keystroke at the {name}: two edits of the tree", t);
    }

    var sheet = new CsvSheet(tree);
    Report("the size and the header, after an edit", Time(51, () =>
    {
        var s = new CsvSheet(tree.WithChange(rows / 2, 3, rows / 2, 3, "7"));
        _ = (s.RowCount, s.ColumnCount, s.Header);
    }));
    Report("200 rows for the grid, at the end of the file", Time(101, () => sheet.Window(rows - 200, 200)));
    Report("where a cell is, and the row of a line, at the end", Time(101, () => { sheet.Locate(rows - 1, 3); sheet.RowAtLine(rows - 1); }));

    // A block as a spreadsheet copies it: 1,000 rows of 3 columns, pasted in the middle.
    var block = string.Concat(Enumerable.Range(0, 1000).Select(i => $"2027/2/{1 + i % 28}\t科目{i}\t¥{1000 + i:N0}\r\n"));
    SheetChange? change = null;
    Report("paste 1,000 × 3 from a spreadsheet: the edits", Time(15, () => change = sheet.Paste(rows / 2, 0, block)));
    Report($"  and the tree after them ({change!.Edits.Count:N0} edits)", Time(15, () => sheet.Apply(change.Edits)));
    Report("copy 1,000 × 6", Time(31, () => sheet.Copy(rows / 2, 0, rows / 2 + 999, 5)));
    Report("copy a whole column", Time(5, () => sheet.Copy(0, 3, rows - 1, 3)));
    Report("the whole text again (a book that reads the file needs it)", Time(5, () => _ = tree.Text));
}

// Through the server as the editor talks to it: a keystroke goes in as the range it changed, and
// the clock stops when the rows the grid shows have come back.
static async Task Server(string text, int rows)
{
    var (a, b) = FullDuplexStream.CreatePair();
    Soro.Lsp.Server.Listen(a, a);
    var client = new Client();
    var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Soro.Lsp.Server.Formatter()));
    rpc.AddLocalRpcTarget(client, new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
    rpc.StartListening();

    var uri = new Uri(Path.Combine(Path.GetTempPath(), "soro-bench", "data.csv")).AbsoluteUri;
    await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
    var open = Stopwatch.StartNew();
    await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "csv", version = 1, text } });
    client.Changes.Take();
    Console.WriteLine($"{"server: open the file, until it says it has it",-58} {open.Elapsed.TotalMilliseconds,9:N3} ms");

    int version = 1, line = rows / 2;
    var times = new List<double>();
    for (int i = 0; i < 120; i++)
    {
        bool type = i % 2 == 0;
        var watch = Stopwatch.StartNew();
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new
        {
            textDocument = new { uri, version = ++version },
            contentChanges = new[] { new { range = new { start = new { line, character = 3 }, end = new { line, character = type ? 3 : 4 } }, text = type ? "7" : "" } },
        });
        client.Changes.Take();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/sheet/rows", new { uri, from = line - 100, count = 200 });
        if (i >= 20) times.Add(watch.Elapsed.TotalMilliseconds);     // the first twenty are warm-up
    }
    times.Sort();
    Report("server: a keystroke, until the grid has its 200 rows", (times[times.Count / 2], times[^1]));
    rpc.Dispose();
}

// The book layer: a book calculated from nothing, then again after each keystroke, from the version before.
static void Book(string text, int rows)
{
    var dir = Directory.CreateTempSubdirectory("soro-bench").FullName;   // removed at the end of this method
    File.WriteAllText(Path.Combine(dir, "data.csv"), text);
    const string book = """
        table 経費 from data.csv
          col 金額 : 円
          col 月 = 日付.yearMonth
          col 税込 = 金額 * 110%

        pivot 月別 from 経費
          rows 月
          cols 科目
          cell sum(金額)
          col 計 = sum(金額)

        check sum(月別.計) = sum(経費.金額)
        """;
    // Where the time goes: the same file under books that ask for more and more.
    int runs = rows > 50_000 ? 3 : 7;
    Report("book: only the table (read the file, type the columns)", Time(runs, () => new Workbook("table 経費 from data.csv\n  col 金額 : 円\n", dir)));
    Report("book: and two calculated columns", Time(runs, () => new Workbook("table 経費 from data.csv\n  col 金額 : 円\n  col 月 = 日付.yearMonth\n  col 税込 = 金額 * 110%\n", dir)));
    Report("book: and a check over every row", Time(runs, () => new Workbook("table 経費 from data.csv\n  col 金額 : 円\n  col 月 = 日付.yearMonth\n  col 税込 = 金額 * 110%\n  check 税込 > 0円\n", dir)));

    Workbook? wb = null;
    Report("book: read the file and calculate everything", Time(runs, () => wb = new Workbook(book, dir)));

    // As in the editor: the file is a tree that a keystroke changes, and the book is calculated
    // again from the version before (DESIGN.md §11.3).
    var tree = CsvTree.Parse(text);
    var sources = new BookSources(_ => tree);
    var first = Stopwatch.StartNew();
    wb = new Workbook(book, dir, sources);
    Console.WriteLine($"{"book: the first calculation from the editor's tree",-58} {first.Elapsed.TotalMilliseconds,9:N3} ms");
    // The keystroke: the first digit of an amount in the middle of the file becomes another digit.
    // (A character typed into a date would make the column of dates a column of text, and every
    // row would be read again: true, but not what typing a number costs.)
    var amount = new CsvSheet(tree).Locate(rows / 2, 3)!;
    bool typed = false;
    void Again(string what, string text)
    {
        wb = new Workbook(text, dir, sources);
        Report(what, Time(21, () =>
        {
            tree = tree.WithChange(amount.StartLine, amount.StartCharacter, amount.StartLine, amount.StartCharacter + 1, typed ? "7" : "8");
            typed = !typed;
            wb = new Workbook(text, dir, sources, previous: wb);
        }));
    }
    Again("book: calculated again after a keystroke", book);
    Again("  of which: only the table", "table 経費 from data.csv\n  col 金額 : 円\n");
    Again("  of which: and two calculated columns", "table 経費 from data.csv\n  col 金額 : 円\n  col 月 = 日付.yearMonth\n  col 税込 = 金額 * 110%\n");
    Again("  of which: and the pivot, without the check", book[..book.IndexOf("check", StringComparison.Ordinal)]);
    if (wb!.HasErrors) Console.WriteLine("  ! the book has errors: " + wb.Diagnostics.First(d => d.Severity == Severity.Error));
    Report("book: the model for its preview (500 rows of each table)", Time(5, () => BookModel.Build(wb, 500).ToJson()));
    Directory.Delete(dir, true);
}

sealed class Client
{
    public BlockingCollection<JsonElement> Changes { get; } = [];

    [JsonRpcMethod("soro/sheet/changed")]
    public void Changed(JsonElement p) => Changes.Add(p.Clone());
}
