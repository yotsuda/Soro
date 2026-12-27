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
    // (SORO_BENCH_ONLY=log: the logs alone.)
    if (Environment.GetEnvironmentVariable("SORO_BENCH_ONLY") == "log") { Log(rows); continue; }
    var text = Make(rows);
    Console.WriteLine($"text: {text.Length / 1_000_000.0:N1} million characters");
    Tree(text, rows);
    await Server(text, rows);
    Book(text, rows);
    Names(text, rows);
    Log(rows);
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

// A book that cannot be read calculates next to nothing, and its figure says nothing of the others: no figure then.
// (A line said it under the figure, and for a day after the grammar changed nobody read it. DESIGN.md §11.514.)
static Workbook Sound(Workbook wb) =>
    wb.HasErrors ? throw new InvalidOperationException("the book of this figure has errors: " + wb.Diagnostics.First(d => d.Severity == Severity.Error)) : wb;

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
        unit 円

        table 経費 from "data.csv"
          col 金額 : 円
          col 月 = 日付.yearMonth
          col 税込 = 金額 * 110%

        pivot 月別 from 経費
          rows 月
          across 科目
          cell sum(金額)
          col 計 = sum(金額)

        check sum(月別.計) = sum(経費.金額)
        """;
    // Where the time goes: the same file under books that ask for more and more.
    int runs = rows > 50_000 ? 3 : 7;
    Workbook? wb = null;
    Report("book: only the table (read the file, type the columns)", Time(runs, () => wb = new Workbook("table 経費 from \"data.csv\"\n  col 金額 : 円\nunit 円\n", dir)));
    Sound(wb!);
    Report("book: and two calculated columns", Time(runs, () => wb = new Workbook("table 経費 from \"data.csv\"\n  col 金額 : 円\n  col 月 = 日付.yearMonth\n  col 税込 = 金額 * 110%\nunit 円\n", dir)));
    Sound(wb!);
    Report("book: and a check over every row", Time(runs, () => wb = new Workbook("table 経費 from \"data.csv\"\n  col 金額 : 円\n  col 月 = 日付.yearMonth\n  col 税込 = 金額 * 110%\n  check 税込 > 0円\nunit 円\n", dir)));
    Sound(wb!);

    Report("book: read the file and calculate everything", Time(runs, () => wb = new Workbook(book, dir)));
    Sound(wb!);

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
        Sound(wb!);
    }
    Again("book: calculated again after a keystroke", book);
    Again("  of which: only the table", "table 経費 from \"data.csv\"\n  col 金額 : 円\nunit 円\n");
    Again("  of which: and two calculated columns", "table 経費 from \"data.csv\"\n  col 金額 : 円\n  col 月 = 日付.yearMonth\n  col 税込 = 金額 * 110%\nunit 円\n");
    Again("  of which: and the pivot, without the check", book[..book.IndexOf("check", StringComparison.Ordinal)]);
    Report("book: the model for its preview (500 rows of each table)", Time(5, () => BookModel.Build(wb, 500).ToJson()));
    Directory.Delete(dir, true);
}

// The book layer, where a formula reads beyond its own row: a value, a table by its key, a table added up. Which name a
// formula reads is looked for at every cell (the row's columns, then the values, then the tables), and what was found
// there, or not found, is part of what the column read (DESIGN.md §11.172): this is where that costs. The first line
// reads its own row alone, to hold the others against. Every cell is asked for (a column nobody asks for is not worked out).
static void Names(string text, int rows)
{
    var dir = Directory.CreateTempSubdirectory("soro-bench").FullName;   // removed at the end of this method
    File.WriteAllText(Path.Combine(dir, "data.csv"), text);
    const string head = """
        unit 円

        value 税率 = 10%
        value 下限 = 5000円
        value 上限 = 80000円

        table 科目表
          key 科目
          col 区分
          col 係数 : int
          - サーバー, 固定, 1
          - ツール, 固定, 2
          - 外注, 変動, 3
          - 通信費, 固定, 4
          - 消耗品, 変動, 5

        table 経費 from "data.csv"
          col 金額 : 円

        """;
    const string own = "  col 税込 = 金額 * 110%\n  col 倍 = 金額 * 2\n",
        value = "  col 税込 = 金額 * (1 + 税率)\n",
        values = "  col 税率込 = 金額 * (1 + 税率) + 金額 * 税率\n  col 大口 = 金額 >= 下限 and 金額 <= 上限\n  col 帯 = if(金額 < 下限, \"小\", if(金額 > 上限, \"大\", \"中\"))\n",
        keyed = "  col 区分 = 科目表[科目].区分\n  col 重み = 金額 * 科目表[科目].係数\n",
        added = "  col 比 = 金額 / sum(経費.金額)\n  col 科目計 = sum(経費.金額 same 科目)\n",
        // (The same on every row: counted once. Counted on each row, it was the rows times the rows. DESIGN.md §11.173.)
        under = "  col 大口の数 = count(where 金額 >= 下限)\n  col 外注の額 = sum(金額 where 科目 = \"外注\")\n";
    static void Cells(Workbook wb)
    {
        foreach (var t in wb.Tables)
            foreach (var c in t.Columns)
                for (int r = 0; r < t.RowCount; r++) wb.GetCell(t, r, c);
    }

    var tree = CsvTree.Parse(text);
    int runs = rows > 50_000 ? 3 : 7;
    Workbook? wb = null;
    foreach (var (what, columns) in new[] { ("its own row alone (to hold the others against)", own), ("a value", value), ("three values", values),
        ("a table by its key", keyed), ("a table added up", added), ("an aggregate under a condition", under), ("all of them", values + keyed + added) })
    {
        Report("names: " + what, Time(runs, () => { wb = new Workbook(head + columns, dir, new BookSources(_ => tree)); Cells(wb); }));
        Sound(wb!);
    }

    // From the version before: after a keystroke in the file, and after a value of the book is changed.
    string book = head + values + keyed + added;
    var sources = new BookSources(_ => tree);
    var amount = new CsvSheet(tree).Locate(rows / 2, 3)!;
    bool typed = false, other = false;
    wb = new Workbook(book, dir, sources);
    Cells(wb);
    Report("names: all of them, after a keystroke", Time(21, () =>
    {
        tree = tree.WithChange(amount.StartLine, amount.StartCharacter, amount.StartLine, amount.StartCharacter + 1, typed ? "7" : "8");
        typed = !typed;
        wb = new Workbook(book, dir, sources, previous: wb);
        Cells(wb);
    }));
    Report("names: all of them, after a value is changed", Time(11, () =>
    {
        other = !other;
        wb = new Workbook(other ? book.Replace("税率 = 10%", "税率 = 8%") : book, dir, sources, previous: wb);
        Cells(wb);
    }));
    Directory.Delete(dir, true);
}

// The log layer: a log written as text, read by a format (its rows made into a CSV, kept: see MadeFiles), with the
// lines of a stack trace under some rows; then the same log with times of a day only, given their day (over many
// midnights). The file is touched before each run, so that it is read, not handed back; what a run made is deleted.
static void Log(int rows)
{
    var dir = Directory.CreateTempSubdirectory("soro-bench").FullName;   // removed at the end of this method
    const string Dated = "{時刻:datetime} [{重さ}] {内容}", Clock = "{時刻:time} [{重さ}] {内容}";
    var full = WriteLog(Path.Combine(dir, "app.log"), rows, withDay: true);
    var clock = WriteLog(Path.Combine(dir, "clock.log"), rows, withDay: false);
    Console.WriteLine($"log: {new FileInfo(full).Length / 1_000_000.0:N1} MB");
    int runs = rows > 200_000 ? 3 : 7;
    var day = new PatternRows.Dated(new DateOnly(2027, 1, 5), PatternRows.Clocks(Clock));
    var touched = DateTime.UtcNow.AddDays(-1);
    string Made(string path, string format, PatternRows.Dated? on) => PatternRows.Csv(path, PatternRows.FromFormat(format), dated: on);
    void Touch(string path) => File.SetLastWriteTimeUtc(path, touched = touched.AddSeconds(1));
    // (A book that holds a large one open in outline: left, to be swept with the made files of a month ago.)
    static void Gone(string made) { try { File.Delete(made); } catch (IOException) { } }

    Report("log: read the file into rows", Time(runs, () => { Touch(full); File.Delete(Made(full, Dated, null)); }));
    Report("log: the same, times of a day given their day", Time(runs, () => { Touch(clock); File.Delete(Made(clock, Clock, day)); }));
    // (Bodies longer than a row keeps, under a tenth as many rows: every cell cut, and what it leaves out told by its mark.)
    var bodies = WriteBodies(Path.Combine(dir, "bodies.log"), rows / 10);
    Console.WriteLine($"log: bodies {new FileInfo(bodies).Length / 1_000_000.0:N1} MB");
    Report("log: bodies longer than a row keeps, read into rows", Time(runs, () => { Touch(bodies); File.Delete(Made(bodies, Dated, null)); }));

    // As a book reads it: its level, its first line, the shape of that, and a pivot of the levels.
    Workbook? wb = null;
    void Whole(string what, string path, string format, PatternRows.Dated? on)
    {
        var book = $"table l from \"{Path.GetFileName(path)}\"\n" + (on != null ? "  day 2027-01-05\n" : "") + $"  format \"{format}\"\n"
            + "  col 段 = level(重さ)\n  col 頭 = firstLine(内容)\n  col 形 = shape(頭)\n\npivot 段別 from l\n  rows 段\n  col 件数 = count()\n";
        Report(what, Time(runs, () => { Touch(path); wb = new Workbook(book, dir); Gone(Made(path, format, on)); }));
        Sound(wb!);
    }
    Whole("log: a book of it: level, first line, shape, a pivot", full, Dated, null);
    Whole("log: the same, times of a day given their day", clock, Clock, day);
    Directory.Delete(dir, true);
}

// A log of requests: a time (with its day or without), a level, a message with an id, and every 50th row a stack trace.
static string WriteLog(string path, int rows, bool withDay)
{
    string[] levels = ["INF", "WRN", "ERR", "DBG"];
    var start = new DateTime(2027, 1, 5, 22, 0, 0);
    var sb = new StringBuilder();
    for (int r = 0; r < rows; r++)
    {
        var at = start.AddMilliseconds(r * 1337L);
        sb.Append(at.ToString(withDay ? "yyyy-MM-dd HH:mm:ss.fff" : "HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture))
          .Append(" [").Append(levels[r % 23 == 0 ? 2 : r % 7 == 0 ? 1 : r % 5 == 0 ? 3 : 0]).Append("] 要求 ").Append(r)
          .Append(" を処理しました id=").Append(r * 7919 % 100_000).Append(" in ").Append(r % 900).Append("ms\n");
        if (r % 50 == 0) sb.Append("   at Soro.Pay.Run() in Pay.cs:line 42\n   at Soro.Program.Main()\n");
    }
    File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    return path;
}

// A log of answers: under each row three lines of 400 characters, and under every 500th one line of 20,000.
static string WriteBodies(string path, int rows)
{
    var start = new DateTime(2027, 1, 5, 22, 0, 0);
    var sb = new StringBuilder();
    for (int r = 0; r < rows; r++)
    {
        sb.Append(start.AddMilliseconds(r * 1337L).ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture)).Append(" [INF] 応答 ").Append(r).Append('\n');
        for (int line = 0; line < 3; line++) sb.Append("  {\"id\": ").Append(r % 97).Append(", \"body\": \"").Append((char)('a' + (r + line) % 26), 380).Append("\"}\n");
        if (r % 500 == 0) sb.Append("  ").Append((char)('A' + r % 26), 20_000).Append('\n');
    }
    File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    return path;
}

sealed class Client
{
    public BlockingCollection<JsonElement> Changes { get; } = [];

    [JsonRpcMethod("soro/sheet/changed")]
    public void Changed(JsonElement p) => Changes.Add(p.Clone());
}
