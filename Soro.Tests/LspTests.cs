using System.Collections.Concurrent;
using System.Text.Json;
using Soro.Lsp;
using Soro.Syntax;
using Nerdbank.Streams;
using StreamJsonRpc;

namespace Soro.Tests;

[Collection("server settings")]       // (with GiveUpTests, which sets for a moment how long a book may take: not at the same time as these)
public class LspTests
{
    sealed class Client
    {
        public BlockingCollection<JsonElement> Previews { get; } = [];
        public BlockingCollection<JsonElement> Diagnostics { get; } = [];

        [JsonRpcMethod("soro/preview")]
        public void Preview(JsonElement p) => Previews.Add(p.Clone());

        [JsonRpcMethod("textDocument/publishDiagnostics")]
        public void Publish(JsonElement p) => Diagnostics.Add(p.Clone());

        // How many times the editor was asked to take the lines over the tables (code lenses) again.
        int _lensRefreshes;
        public int LensRefreshes => Volatile.Read(ref _lensRefreshes);

        [JsonRpcMethod("workspace/codeLens/refresh")]
        public void RefreshLenses() => Interlocked.Increment(ref _lensRefreshes);
    }

    static (JsonRpc Rpc, Client Client) Start()
    {
        Server.DataPause = TimeSpan.Zero;
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        var client = new Client();
        var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(client, new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        return (rpc, client);
    }

    static JsonElement Take(BlockingCollection<JsonElement> from) =>
        from.TryTake(out var item, TimeSpan.FromSeconds(10)) ? item : throw new TimeoutException("the server sent nothing");

    // As VS Code writes it: the colon of the drive escaped.
    static string UriOf(string path) => new Uri(path).AbsoluteUri.Replace(":", "%3A").Replace("file%3A", "file:");

    const string Book = """
        value limit = 250円
        table items from "items.csv"
          key id
          col price : 円
          col twice = price * 2
          check twice <= limit
        unit 円
        """;

    const string ItemsCsv = "id,price,note\na,100,\"x, y\"\nb,200,plain\n";

    /// <summary>The book with lines under its table, before the line that says its unit.</summary>
    static string Under(string lines) => Book.Replace("\r\n", "\n").Replace("\nunit 円", "\n" + lines + "\nunit 円");

    /// <summary>The book being typed in under its table: without the line of its unit, so that the last line is the table's.</summary>
    static string Typing => Book.Replace("\r\n", "\n").Replace("\nunit 円", "");

    [Fact]
    public async Task A_book_used_is_read_as_its_editor_has_it_and_its_names_lead_into_it()
    {
        // (DESIGN.md §11.232.)
        var dir = TestDirs.New();
        var usedPath = Path.Combine(dir, "common.soro");
        File.WriteAllText(usedPath, "value a = 1\n\ntable t\n  key k\n  - x\n");
        var used = UriOf(usedPath);
        var uri = UriOf(Path.Combine(dir, "book.soro"));
        const string book = "use \"common.soro\"\nvalue c = a * 2\nvalue n = count(t)\n";
        var (rpc, _) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = used, languageId = "soro", version = 1, text = "value a = 7\n\ntable t\n  key k\n  - x\n" } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
        // (Not saved: as its editor has it.)
        Assert.Equal("= 14 | = 1", await Lenses(rpc, uri));
        // (Typed into: the book that uses it is calculated again.)
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri = used, version = 2 }, contentChanges = new[] { new { text = "value a = 8\n\ntable t\n  key k\n  - x\n" } } });
        string lenses = "";
        for (int i = 0; i < 50 && (lenses = await Lenses(rpc, uri)) != "= 16 | = 1"; i++) await Task.Delay(100);
        Assert.Equal("= 16 | = 1", lenses);
        // (Closed unsaved: the disk's.)
        await rpc.NotifyWithParameterObjectAsync("textDocument/didClose", new { textDocument = new { uri = used } });
        for (int i = 0; i < 50 && (lenses = await Lenses(rpc, uri)) != "= 2 | = 1"; i++) await Task.Delay(100);
        Assert.Equal("= 2 | = 1", lenses);
        async Task<JsonElement> From(int line, string word) =>
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/definition", new { textDocument = new { uri }, position = new { line = line - 1, character = book.Split('\n')[line - 1].IndexOf(word, StringComparison.Ordinal) + 1 } });
        // (A name of the book used: its line there; the `use` line: the book.)
        var a = await From(2, " a ");
        Assert.Equal(new Uri(usedPath).AbsoluteUri, a.GetProperty("uri").GetString());
        Assert.Equal(0, a.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
        Assert.Equal(2, (await From(3, "(t)")).GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
        Assert.Equal(new Uri(usedPath).AbsoluteUri, (await From(1, "common")).GetProperty("uri").GetString());
    }

    [Fact]
    public async Task Over_a_page_what_it_quotes_and_whether_its_claims_hold_and_what_writes_it_out()
    {
        // (A page is what leaves the book: whether its numbers stand is said over its line, and pressed, it is shown;
        // `Export…` writes it out. The user asked what a line over a page could say, 2026-12-26.)
        var (rpc, _, uri, _) = await Open("""
            table items from "items.csv"
              key id

            page report
              # Report

              There are {{ count(items) }} items {{ check count(items) > 0 }}, and {{ nothingSuch }}.

            page plain
              Two items, typed by hand.

            page wrong
              {{ check count(items) = 0 }} and {{ check count(items) > 1 }}
            """);
        var lenses = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/codeLens", new { textDocument = new { uri } })).EnumerateArray()
            .Select(l => (Line: l.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32(), Command: l.GetProperty("command"))).ToList();
        string Over(int line) => string.Join(" | ", lenses.Where(l => l.Line == line).Select(l => l.Command.GetProperty("title").GetString()));
        Assert.Equal("3 quotes · ⚠ 1 not answered · ✓ its claim holds | Export…", Over(3));
        Assert.Equal("quotes nothing of the book | Export…", Over(8));
        Assert.Equal("2 quotes · ✗ 1 of 2 claims does not hold | Export…", Over(11));
        // Pressed: the page's tab; and the export of that page, asked of the command the preview's button runs.
        var shown = lenses.First(l => l.Line == 3).Command;
        Assert.Equal(("soro.showTable", "report"), (shown.GetProperty("command").GetString(), shown.GetProperty("arguments")[1].GetString()));
        var export = lenses.Last(l => l.Line == 3).Command;
        Assert.Equal(("soro.export", JsonValueKind.Null, JsonValueKind.Null, "report"), (export.GetProperty("command").GetString(), export.GetProperty("arguments")[0].ValueKind, export.GetProperty("arguments")[1].ValueKind, export.GetProperty("arguments")[2].GetString()));
        rpc.Dispose();
    }

    [Fact]
    public async Task A_book_not_saved_yet_reads_the_files_beside_where_it_will_be_saved()
    {
        // (A new book is opened unsaved, `untitled:/c%3A/…/book.soro`, with the place it will be saved to: its files
        // are found from there, as a saved book's are from where it lies. DESIGN.md §11.482.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), ItemsCsv);
        string file = UriOf(Path.Combine(dir, "book.soro")), uri = "untitled:" + file["file://".Length..];
        Assert.Equal(Path.Combine(dir, "book.soro"), Server.PathOf(uri), ignoreCase: true);
        // (One with no place is its name, as before.)
        Assert.Equal("untitled:Untitled-1", Server.PathOf("untitled:Untitled-1"));
        var (rpc, _) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = "table items from \"items.csv\"\n  key id\n" } });
        Assert.Equal("2 rows × 3 columns", await Lenses(rpc, uri));
        rpc.Dispose();
    }

    [Fact]
    public async Task A_rename_in_a_book_not_saved_yet_changes_the_book_in_the_editor()
    {
        // (The edit named the file the book is to be saved as, which is not there: the text is the document's,
        // `untitled:/…`. Code review of 2026-12-27.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), ItemsCsv);
        string uri = "untitled:" + UriOf(Path.Combine(dir, "book.soro"))["file://".Length..];
        var (rpc, _) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = "table items from \"items.csv\"\n  key id\n\nvalue total = count(items)\nvalue twice = total * 2\n" } });
        var edit = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/rename", new { textDocument = new { uri }, position = new { line = 3, character = 8 }, newName = "all" });
        var files = edit.GetProperty("changes").EnumerateObject().ToList();
        Assert.Equal(uri, Assert.Single(files).Name);
        Assert.Equal(2, files[0].Value.GetArrayLength());
        rpc.Dispose();
    }

    [Fact]
    public async Task F2_on_a_value_renames_it_on_its_line_and_wherever_the_book_names_it()
    {
        // (`value total = count(jobs)`: the user, 2026-12-26. A row by a name, `mark`, is a value too.)
        const string book = """
            value limit = 250円
            value total = count(items)
            value twice = total * 2

            table items from "items.csv"
              key id
              col share = price / total
              col many = count(where price > this.price) < total
              check price < limit * total
              note "total is a word here"

            mark cheapest = smallest(items, price)
            value least = cheapest.price + total

            page p
              The total is {{ total }}, twice {{ total * 2 }}, as code `{{ total }}`; the word total stays.

              The cheapest costs {{ cheapest.price }}.
            unit 円
            """;
        var (rpc, _, uri, _) = await Open(book);
        var lines = book.Replace("\r\n", "\n").Split('\n');
        async Task<(bool Ok, string Message, string Text)> Renamed(string onLine, string word, string to)
        {
            int line = Array.FindIndex(lines, l => l.Contains(onLine));
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/rename", new { textDocument = new { uri }, position = new { line, character = lines[line].IndexOf(word, lines[line].IndexOf(onLine, StringComparison.Ordinal), StringComparison.Ordinal) + 1 }, newName = to });
            var made = (string[])lines.Clone();
            if (answer.TryGetProperty("files", out var files))
                foreach (var e in files.EnumerateArray().SelectMany(f => f.GetProperty("edits").EnumerateArray()).OrderByDescending(e => e.GetProperty("startCharacter").GetInt32()))
                {
                    int l = e.GetProperty("startLine").GetInt32();
                    made[l] = made[l][..e.GetProperty("startCharacter").GetInt32()] + e.GetProperty("text").GetString() + made[l][e.GetProperty("endCharacter").GetInt32()..];
                }
            return (answer.GetProperty("ok").GetBoolean(), answer.GetProperty("message").GetString() ?? "", string.Join("\n", made));
        }
        // From its own line, and from a place that names it (a quote of a page): the same. What stands in quotes and the
        // words of a text are left.
        string expected = book.Replace("\r\n", "\n").Replace("total", "howMany").Replace("\"howMany is a word here\"", "\"total is a word here\"").Replace("The howMany is", "The total is").Replace("the word howMany stays", "the word total stays");
        foreach (var from in new[] { "value total", "twice {{ total * 2 }}" })
        {
            var (ok, message, text) = await Renamed(from, "total", "howMany");
            Assert.True(ok, message);
            Assert.Equal(expected, text);
        }
        // A row by a name.
        var mark = await Renamed("mark cheapest", "cheapest", "lowest");
        Assert.True(mark.Ok, mark.Message);
        Assert.Equal(book.Replace("\r\n", "\n").Replace("mark cheapest", "mark lowest").Replace("cheapest.price", "lowest.price"), mark.Text);
        // A name the book has already, and one that is no name: refused, and why.
        Assert.Equal((false, "'items' is a name of the book already: choose another."), ((await Renamed("value total", "total", "items")) is var taken ? (taken.Ok, taken.Message) : default));
        Assert.Equal((false, "'limit' is a name of the book already: choose another."), ((await Renamed("value total", "total", "limit")) is var twice ? (twice.Ok, twice.Message) : default));
        Assert.StartsWith("'how many' is not a name", (await Renamed("value total", "total", "how many")).Message);
        // A table, as a value: its line, and wherever the book says it. The file it reads, in quotes, keeps its name.
        var table = await Renamed("table items", "items", "things");
        Assert.True(table.Ok, table.Message);
        Assert.Equal(book.Replace("\r\n", "\n").Replace("count(items)", "count(things)").Replace("table items", "table things").Replace("smallest(items,", "smallest(things,"), table.Text);
        // F2 is offered on it (and on a column, as before; not on a table).
        int at = Array.FindIndex(lines, l => l.StartsWith("value total"));
        var ready = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/prepareRename", new { textDocument = new { uri }, position = new { line = at, character = 8 } });
        Assert.Equal("total", ready.GetProperty("placeholder").GetString());
        var onTable = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/prepareRename", new { textDocument = new { uri }, position = new { line = Array.FindIndex(lines, l => l.StartsWith("table items")), character = 8 } });
        Assert.Equal("items", onTable.GetProperty("placeholder").GetString());
        // (Not on a word of the language.)
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/prepareRename", new { textDocument = new { uri }, position = new { line = Array.FindIndex(lines, l => l.StartsWith("table items")), character = 2 } }));
        Assert.Contains("renamed here", refused.Message);
        rpc.Dispose();
    }

    [Fact]
    public async Task F2_on_a_value_renames_it_where_a_scenario_gives_it_another_formula()
    {
        const string book = "value rate = 2\nvalue twice = rate * 3\n\nscenario more\n  given rate = 5\n";
        var (rpc, _, uri, _) = await Open(book);
        var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/rename", new { textDocument = new { uri }, position = new { line = 0, character = 7 }, newName = "factor" });
        Assert.True(answer.GetProperty("ok").GetBoolean(), answer.GetProperty("message").GetString());
        var edits = answer.GetProperty("files")[0].GetProperty("edits").EnumerateArray().Select(e => (e.GetProperty("startLine").GetInt32(), e.GetProperty("startCharacter").GetInt32())).Order().ToList();
        // Its own line, the formula that reads it, and the line of the scenario that gives it.
        Assert.Equal([(0, 6), (1, 14), (4, 8)], edits);
        rpc.Dispose();
    }

    // A book in a folder of its own with its CSV file, opened in the server.
    static async Task<(JsonRpc Rpc, Client Client, string Uri, string Csv)> Open(string book = Book)
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "items.csv");
        File.WriteAllText(csv, ItemsCsv);
        var uri = UriOf(Path.Combine(dir, "book.soro"));

        var (rpc, client) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
        return (rpc, client, uri, csv);
    }

    // The titles of the lines over the tables (code lenses), one after another.
    static async Task<string> Lenses(JsonRpc rpc, string uri) => string.Join(" | ",
        (await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/codeLens", new { textDocument = new { uri } }))
            .EnumerateArray().Select(l => l.GetProperty("command").GetProperty("title").GetString()));

    // A row of the book's table as the grid asks for it.
    static async Task<JsonElement> Row(JsonRpc rpc, string uri, int row) =>
        (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "items", from = row, count = 1 })).GetProperty("rows")[0];

    // Waits for the book to be calculated again, then reads a cell of it.
    static async Task<string?> Cell(JsonRpc rpc, Client client, string uri, int row, int column)
    {
        Take(client.Previews);
        return (await Row(rpc, uri, row)).GetProperty("cells")[column].GetString();
    }

    // What the preview and the editor show of a book that masks: its rows, the rows behind a pivot's, the values a filter
    // is chosen from, the lines over the book, a name under the mouse, the values offered (DESIGN.md §11.121).
    [Fact]
    public async Task What_a_book_masks_is_not_shown_by_its_preview_or_its_editor()
    {
        const string book = "book\n  mask secrets\nvalue head = first(items).note\ntable items from \"items.csv\"\n  key id\n  mask price\n  check note is empty\n  check note = \"\npivot p from items\n  rows note\n  col n = count()\n";
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), "id,price,note\na,secretprice,password=hunter2hunter2\nb,secretprice,plain\n");
        var uri = UriOf(Path.Combine(dir, "book.soro"));
        var (rpc, client) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
        var preview = Take(client.Previews);

        // (As the page reads it: the letters written as ‹ are the letters.)
        static string Read(JsonElement e) => JsonSerializer.Serialize(e, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        async Task<string> Ask(string method, object p) => Read(await rpc.InvokeWithParameterObjectAsync<JsonElement>(method, p));
        var document = new { uri };
        var said = new Dictionary<string, string>
        {
            ["preview"] = Read(preview),
            ["rows"] = await Ask("soro/table/rows", new { uri, table = "items", from = 0, count = 10 }),
            ["pivot"] = await Ask("soro/table/rows", new { uri, table = "p", from = 0, count = 10 }),
            ["behind"] = await Ask("soro/table/detail", new { uri, table = "p", row = 0 }),
            ["lenses"] = await Lenses(rpc, uri),
            ["hover value"] = await Ask("textDocument/hover", new { textDocument = document, position = new { line = 2, character = 8 } }),
            ["explain"] = await Ask("soro/explain", new { uri, table = "items", row = 0, column = 1 }),
            ["offered"] = await Ask("textDocument/completion", new { textDocument = document, position = new { line = 7, character = 16 } }),
            ["columns"] = await Ask("textDocument/completion", new { textDocument = document, position = new { line = 4, character = 6 } }),
        };
        Assert.Contains("‹secret›", said["rows"]);
        Assert.Contains("‹masked›", said["rows"]);
        Assert.Contains("‹secret›", said["pivot"]);
        Assert.Contains("plain", said["offered"]);
        foreach (var (what, text) in said) Assert.False(text.Contains("hunter2") || text.Contains("secretprice"), $"{what}: {text}");
        // The list a filter chooses from: the value is what is asked for, the sign what is shown.
        var values = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/values", new { uri, table = "items", column = 2 })).GetProperty("values").EnumerateArray().ToList();
        Assert.Equal(["password= ‹secret›", null], values.OrderBy(v => v.GetProperty("value").GetString() == "plain").Select(v => v.TryGetProperty("shown", out var sign) ? sign.GetString() : null));
        // Copied, it is the data, as what is exported is: pasted back, the file is what it was.
        Assert.Contains("hunter2hunter2", await Ask("soro/table/copy", new { uri, table = "items", firstRow = 0, firstColumn = 2, lastRow = 0, lastColumn = 2 }));
    }

    [Fact]
    public async Task Versions_typed_while_one_is_calculated_are_not_each_calculated()
    {
        // (DESIGN.md §11.33: typed fast, the versions queued up and were shown one by one, each letter in turn.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "big.csv"), "n\n" + string.Concat(Enumerable.Range(0, 300_000).Select(i => $"{i}\n")));
        string Book(int rate) => $"value rate = {rate}\ntable big from \"big.csv\"\n  col n : int\n  col x = n * rate\n  total x\n";
        var uri = UriOf(Path.Combine(dir, "book.soro"));
        var (rpc, client) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = Book(1) } });
        Take(client.Previews);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text = Book(2) } } });
        Take(client.Previews);
        long one = clock.ElapsedMilliseconds;
        clock.Restart();
        for (int version = 3; version <= 8; version++)
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version }, contentChanges = new[] { new { text = Book(version) } } });
        var shown = new List<int>();
        // (Waited for as long as it takes, which is no time when the last is shown: with every other test running beside
        // it, none came within 3 seconds, twice in the whole run of Release and never alone, and the test said so by an
        // index out of range. What it holds is that the last is shown and not each one, not how soon. 2026-12-27.)
        while (client.Previews.TryTake(out var p, TimeSpan.FromSeconds(30))) { shown.Add(p.GetProperty("version").GetInt32()); if (shown[^1] == 8) break; }
        Assert.True(shown.Count > 0, $"no version was shown within 30 s of the last typed (one version takes {one} ms)");
        // (The messages are heard while a version is calculated: those typed meanwhile give it up. Not each of the six is
        // shown, as they were one by one; one given up may be the next's start and be done soon, so not only the last:
        // DESIGN.md §11.39.)
        Assert.Equal(8, shown[^1]);
        Assert.Equal(shown.Order(), shown);
        Assert.True(shown.Count < 6, $"shown {string.Join(", ", shown)} (one version takes {one} ms)");
    }

    [Fact]
    public async Task Versions_typed_with_completion_asked_at_each_are_not_each_calculated()
    {
        // (DESIGN.md §11.35: the editor asks for the words to offer at every letter, and the question waited for that
        // letter's book holding up the next: the versions were calculated one by one again.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "big.csv"), "n\n" + string.Concat(Enumerable.Range(0, 300_000).Select(i => $"{i}\n")));
        string Book(int rate) => $"value rate = {rate}\ntable big from \"big.csv\"\n  col n : int\n  col x = n * rate\n  total x\n";
        var uri = UriOf(Path.Combine(dir, "book.soro"));
        var (rpc, client) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = Book(1) } });
        Take(client.Previews);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var asked = new List<Task>();
        for (int version = 2; version <= 7; version++)
        {
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version }, contentChanges = new[] { new { text = Book(version) } } });
            asked.Add(rpc.InvokeWithParameterObjectAsync<JsonElement?>("textDocument/completion", new { textDocument = new { uri }, position = new { line = 3, character = 16 } }));
        }
        var shown = new List<int>();
        while (client.Previews.TryTake(out var p, TimeSpan.FromSeconds(5))) { shown.Add(p.GetProperty("version").GetInt32()); if (shown[^1] == 7) break; }
        long at = clock.ElapsedMilliseconds;
        await Task.WhenAll(asked);
        // (Not each of the six, as when each question held up the next letter: see the test above.)
        Assert.Equal(7, shown[^1]);
        Assert.Equal(shown.Order(), shown);
        Assert.True(shown.Count < 6, $"shown {string.Join(", ", shown)} in {at} ms");
    }

    [Fact]
    public async Task What_a_text_of_a_book_asks_and_is_not_answered_is_told_on_its_line_once_the_preview_is_made()
    {
        // (What a text quotes is worked out when the preview puts the text together: after the findings of the book.)
        var (rpc, client, uri, _) = await Open(Book + "\npage p\n  {{ sum(items.nothing) }}\n");
        Assert.Equal(["SR401"], Take(client.Diagnostics).GetProperty("diagnostics").EnumerateArray().Select(d => d.GetProperty("code").GetString()));
        var page = Take(client.Previews).GetProperty("book");
        Assert.Contains(page.GetProperty("findings").EnumerateArray(), f => f.GetProperty("code").GetString() == "SR257");
        var again = Take(client.Diagnostics).GetProperty("diagnostics").EnumerateArray().ToList();
        Assert.Equal(["SR401", "SR257"], again.Select(d => d.GetProperty("code").GetString()));
        Assert.Equal(8, again[1].GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
        Assert.Equal(2, again[1].GetProperty("severity").GetInt32());
        Assert.Contains("{{ sum(items.nothing) }}: error SR201", again[1].GetProperty("message").GetString());
        // A text that is answered: the findings are told once.
        var (_, plain, _, _) = await Open(Book + "\npage p\n  {{ sum(items.price) }}\n");
        Take(plain.Diagnostics);
        Take(plain.Previews);
        Assert.False(plain.Diagnostics.TryTake(out _, TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public async Task Opening_a_book_sends_its_findings_on_their_lines_and_the_book_without_its_rows()
    {
        var (rpc, client, uri, _) = await Open();

        var d = Take(client.Diagnostics).GetProperty("diagnostics").EnumerateArray().Single();
        Assert.Equal("SR401", d.GetProperty("code").GetString());
        Assert.Equal(5, d.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
        Assert.Equal(2, d.GetProperty("range").GetProperty("start").GetProperty("character").GetInt32());

        // The book goes out as what it is about: the grid asks for the rows it shows.
        var preview = Take(client.Previews);
        Assert.Equal(uri, preview.GetProperty("uri").GetString());
        var table = preview.GetProperty("book").GetProperty("tables")[0];
        Assert.Equal(["data", "data", "data", "computed"], table.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("kind").GetString()));
        Assert.Equal([false, true, false, true], table.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("right").GetBoolean()));
        Assert.Equal(2, table.GetProperty("rowCount").GetInt32());
        Assert.Equal(0, table.GetProperty("rows").GetArrayLength());
        Assert.Equal(4, table.GetProperty("widths").GetArrayLength());

        // Each row says which line of its file it is on, and whether a check does not hold for it.
        var second = await Row(rpc, uri, 1);
        Assert.Equal(3, second.GetProperty("line").GetInt32());
        Assert.Equal("fail", second.GetProperty("state").GetString());
        Assert.Equal(["b", "200 円", "plain", "400 円"], second.GetProperty("cells").EnumerateArray().Select(c => c.GetString()));
        Assert.False((await Row(rpc, uri, 0)).TryGetProperty("state", out _));
    }

    [Fact]
    public async Task What_is_done_to_a_block_of_a_books_table_comes_back_as_edits_by_file()
    {
        var (rpc, client, uri, csv) = await Open();
        Take(client.Previews);

        // Copied as another program takes it: numbers without their unit.
        var copied = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/copy", new { uri, table = "items", firstRow = 0, firstColumn = 0, lastRow = 1, lastColumn = 3 });
        Assert.Equal("a\t100\tx, y\t200\r\nb\t200\tplain\t400\r\n", copied.GetProperty("text").GetString());

        // A block that covers the calculated column: the data is written, the calculated cells compared.
        var pasted = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/paste",
            new { uri, table = "items", row = 0, column = 1, text = "¥150\tnote\t300\r\n¥250\tnote\t999\r\n", rows = 1, columns = 1 });
        Assert.True(pasted.GetProperty("ok").GetBoolean(), pasted.GetProperty("message").GetString());
        Assert.Contains("'twice' is calculated, so it was not written: 1 of 2 pasted values agree", pasted.GetProperty("message").GetString());
        // The file is changed in its own grid: the changes are said for it (`stores`), not as edits of its text.
        Assert.Empty(pasted.GetProperty("files").EnumerateArray());
        var file = pasted.GetProperty("stores").EnumerateArray().Single();
        Assert.Equal(csv, Server.PathOf(file.GetProperty("uri").GetString()!), ignoreCase: true);
        Assert.Equal(4, file.GetProperty("ops").GetArrayLength());
        Assert.All(file.GetProperty("ops").EnumerateArray(), op => Assert.Equal("set", op.GetProperty("kind").GetString()));

        var cut = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/clear", new { uri, table = "items", firstRow = 1, firstColumn = 1, lastRow = 1, lastColumn = 3 });
        Assert.Equal(2, cut.GetProperty("stores")[0].GetProperty("ops").GetArrayLength());     // price and note; the calculated cell follows

        // The editor's cursor in the price of the second row: that cell of the table.
        var at = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/cellAt", new { uri, table = "items", file = UriOf(csv), line = 2, character = 3 });
        Assert.Equal((1, 1), (at.GetProperty("row").GetInt32(), at.GetProperty("column").GetInt32()));
    }

    [Fact]
    public async Task Typing_in_the_book_calculates_the_newest_text()
    {
        var (rpc, client, uri, _) = await Open();
        Take(client.Previews);
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new
        {
            textDocument = new { uri, version = 2 },
            contentChanges = new[] { new { text = Book.Replace("price * 2", "price * 3") } },
        });
        Assert.Equal("600 円", await Cell(rpc, client, uri, 1, 3));
    }

    [Fact]
    public async Task Typing_in_a_csv_file_shows_in_the_book_before_it_is_saved()
    {
        var (rpc, client, uri, csv) = await Open();
        Take(client.Previews);
        var csvUri = UriOf(csv);

        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = csvUri, languageId = "csv", version = 1, text = ItemsCsv } });
        Assert.Equal("400 円", await Cell(rpc, client, uri, 1, 3));

        // A cell typed in the editor: the book is calculated from the editor's text, and the file is as it was.
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new
        {
            textDocument = new { uri = csvUri, version = 2 },
            contentChanges = new[] { new { text = ItemsCsv.Replace("b,200", "b,120") } },
        });
        var typed = client.Previews.TryTake(out var again, TimeSpan.FromSeconds(10)) ? again : throw new TimeoutException();
        Assert.Equal("240 円", (await Row(rpc, uri, 1)).GetProperty("cells")[3].GetString());
        Assert.All(typed.GetProperty("book").GetProperty("checks").EnumerateArray(), c => Assert.Equal(0, c.GetProperty("failed").GetInt32()));
        Assert.Equal(ItemsCsv, File.ReadAllText(csv));

        // Closed without saving: the file on the disk counts again.
        await rpc.NotifyWithParameterObjectAsync("textDocument/didClose", new { textDocument = new { uri = csvUri } });
        Assert.Equal("400 円", await Cell(rpc, client, uri, 1, 3));
    }

    [Fact]
    public async Task A_name_leads_to_where_it_is_written()
    {
        const string book = """
            value limit = 250円
            table items from "items.csv"
              key id
              col price : 円
              col twice = price * 2
              check twice <= limit

            pivot byId from items
              rows id
              col sum = sum(twice)

            view wide from items
              across id
              show price

            check sum(items.twice) <= limit * 4
            unit 円
            """;
        var (rpc, _, uri, _) = await Open(book);
        var lines = book.Replace("\r\n", "\n").Split('\n');
        // From the n-th place a word is written on a line (lines from 1), to the line it leads to (0: nowhere).
        async Task<int> From(int line, string word, int nth = 0)
        {
            int at = -1;
            for (int i = 0; i <= nth; i++) at = lines[line - 1].IndexOf(word, at + 1, StringComparison.Ordinal);
            Assert.True(at >= 0, $"'{word}' is not on line {line}");
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/definition", new { textDocument = new { uri }, position = new { line = line - 1, character = at + 1 } });
            return answer.ValueKind == JsonValueKind.Object ? answer.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32() + 1 : 0;
        }
        Assert.Equal(4, await From(5, "price"));            // a column, in a formula of its table
        Assert.Equal(1, await From(6, "limit"));            // a value
        Assert.Equal(5, await From(6, "twice"));
        Assert.Equal(2, await From(8, "items"));            // the table a pivot is made from
        Assert.Equal(3, await From(9, "id"));               // a key column: the `key` line
        Assert.Equal(5, await From(10, "twice"));           // a column of the table the pivot is made from
        Assert.Equal(3, await From(13, "id"));              // and of the table a view shows
        Assert.Equal(4, await From(14, "price"));
        Assert.Equal(2, await From(16, "items"));           // `table.column`: each part to its own
        Assert.Equal(5, await From(16, "twice"));
        Assert.Equal(1, await From(16, "limit"));
        Assert.Equal(0, await From(16, "sum"));             // a function is written nowhere in the book
        rpc.Dispose();
    }

    [Fact]
    public async Task A_column_named_in_a_pattern_leads_to_its_name_there()
    {
        const string book = """
            table log from "app.log"
              pattern "^(?<time>\d{2}:\d{2}:\d{2}(?:[.,]\d+)?)\s+(?'message'.*)$"
              col time : time
              col 長さ = length(message)
              check 長さ > 0

            pivot 毎時 from log
              rows time
              col n = count(message)
            """;
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), "10:00:01 started\n10:00:02 ready\n");
        var uri = UriOf(Path.Combine(dir, "book.soro"));
        var (rpc, _) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
        var lines = book.Replace("\r\n", "\n").Split('\n');
        // From a word on a line (lines from 1), to the line it leads to and the characters of it (-1 -1: the line whole).
        async Task<(int Line, int From, int To)> From(int line, string word, int nth = 0)
        {
            int at = -1;
            for (int i = 0; i <= nth; i++) at = lines[line - 1].IndexOf(word, at + 1, StringComparison.Ordinal);
            Assert.True(at >= 0, $"'{word}' is not on line {line}");
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/definition", new { textDocument = new { uri }, position = new { line = line - 1, character = at + 1 } });
            if (answer.ValueKind != JsonValueKind.Object) return (0, 0, 0);
            var range = answer.GetProperty("range");
            int l = range.GetProperty("start").GetProperty("line").GetInt32() + 1, from = range.GetProperty("start").GetProperty("character").GetInt32(), to = range.GetProperty("end").GetProperty("character").GetInt32();
            return lines[l - 1].Trim().Length == to - from ? (l, -1, -1) : (l, from, to);
        }
        int time = lines[1].IndexOf("time", StringComparison.Ordinal), text = lines[1].IndexOf("message", StringComparison.Ordinal);
        Assert.Equal((2, text, text + "message".Length), await From(4, "message"));      // in a formula of its table: its name in the pattern, the name alone
        Assert.Equal((2, time, time + "time".Length), await From(3, "time"));      // a `col` line that gives it a type: the name is made in the pattern
        Assert.Equal((2, time, time + "time".Length), await From(8, "time"));      // and of a pivot made from the table
        Assert.Equal((2, text, text + "message".Length), await From(9, "message"));
        Assert.Equal((2, time, time + "time".Length), await From(2, "time"));      // the name in the pattern itself
        Assert.Equal((4, -1, -1), await From(5, "長さ"));              // a column the pattern does not name: its `col` line, as before
        rpc.Dispose();
    }

    [Fact]
    public async Task A_table_among_its_own_sources_is_looked_in_once_for_a_name()
    {
        // (A name looked for in the sources of a table made of several, which are each other's or the table itself: it
        // went round them until the server's stack ran out, and the server with it.)
        const string book = """
            table c
              key k
              - 1

            table a from b as x, c as y
              col n = z
              col w = k

            table b from a as p, c as q
              col m = z

            table d from d as s, c as t
              col o = z
            """;
        var (rpc, _, uri, _) = await Open(book);
        var lines = book.Replace("\r\n", "\n").Split('\n');
        async Task<JsonElement> From(int line, string word) =>
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/definition", new { textDocument = new { uri }, position = new { line = line - 1, character = lines[line - 1].IndexOf(word, StringComparison.Ordinal) + 1 } });
        foreach (var line in new[] { 6, 10, 13 })
            Assert.NotEqual(JsonValueKind.Object, (await From(line, "z")).ValueKind);
        Assert.Equal(1, (await From(7, "k")).GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
    }

    // `{{ check 残り無し }}` led nowhere, beside `{{ count(警告) }}` that led to its subset.
    [Fact]
    public async Task A_check_and_a_scenario_a_page_names_lead_to_their_lines()
    {
        const string book = """
            page findings
              unsortedは無い {{ check unsorted無し }}。{{ check unsorted無し show label }}、{{ check 上限 = 3 }}、{{ check 小さい }}、{{ 上限 in 予備 }}

            table 数 from "items.csv"
              key id
              check 小さい id < 上限 * 100

            check unsorted無し "unsortedは無い" count(数 where id > 99) = 0
            value 上限 = 3

            scenario 予備
              上限 = 4
            """;
        var (rpc, _, uri, _) = await Open(book);
        string page = book.Replace("\r\n", "\n").Split('\n')[1];
        async Task<int> From(string before, string word)
        {
            int at = page.IndexOf(before + word, StringComparison.Ordinal) + before.Length;
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/definition", new { textDocument = new { uri }, position = new { line = 1, character = at + 1 } });
            return answer.ValueKind == JsonValueKind.Object ? answer.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32() + 1 : 0;
        }
        Assert.Equal(8, await From("無い {{ check ", "unsorted無し"));
        Assert.Equal(8, await From("。{{ check ", "unsorted無し"));
        Assert.Equal(9, await From("{{ check ", "上限"));      // a value, in a claim written there
        Assert.Equal(6, await From("{{ check ", "小さい"));    // a check under a table
        Assert.Equal(9, await From("{{ ", "上限 in"));
        Assert.Equal(11, await From("in ", "予備"));
    }

    // Every word of a book that names something of it leads to where that is written: each word below is led from, by the
    // text before it on its line, to the line that starts so ("": nowhere). DESIGN.md §11.401.
    [Fact]
    public async Task Every_name_a_book_says_leads_to_where_it_is_written()
    {
        const string book = """
            page findings
              最初は {{ first(失敗).time }}、{{ 最初の失敗.time.date }}、{{ count(行 where 組 = "a") }}、組の中 明細
              {{ 行 show n = count(), time by 種 = lower(組) having n > 0 sort n desc }}
              {{ first(items where price > 0円).price }} {{ all(失敗, any(行 where 組 = this.組 after this within 1h)) }}

            folder ログ "logs"

            table items from "items.csv"
              key id
              col double = price * 2

            table 行
              col time : datetime
              col 組 : text
              - 2026-12-01 10:00:00, a
              - 2026-12-01 11:00:00, b
              subset 失敗 where 組 = "a"
              check 組あり 組 is not empty

            table 明細
              key 番
              col 品 : items
              col 額 = 品.price
              col 時 : text
              - 1, a, x

            pivot 日別 from 行
              rows 日 = time.date
              col 数 = count()
              sort 日

            pair stretch from 行
              by 組
              start began = 組 = "a"
              end ended = 組 = "b"
              col 長さ = ended - began

            table 両方 from 明細
              join 行 on 時 = 組

            mark 最初の失敗 = first(行 where 組 = "a")
            value 上限 = 3
            check 数は足りる count(行 where time > 最初の失敗.time) <= 上限

            scenario 予備
              given 上限 = 4

            solve 配分
              vary 上限
              maximize 上限
              subject to 上限 <= 5
            unit 円
            """;
        var (rpc, _, uri, _) = await Open(book);
        var lines = book.Replace("\r\n", "\n").Split('\n');
        var wrong = new List<string>();
        async Task Leads(string line, string before, string word, string to)
        {
            int row = Array.FindIndex(lines, l => l.TrimStart().StartsWith(line, StringComparison.Ordinal));
            int at = lines[row].IndexOf(before + word, StringComparison.Ordinal) + before.Length;
            Assert.True(row >= 0 && at >= before.Length, $"no '{before}{word}' on '{line}'");
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/definition", new { textDocument = new { uri }, position = new { line = row, character = at + 1 } });
            string got = answer.ValueKind == JsonValueKind.Object ? lines[answer.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32()].Trim() : "";
            if (to.Length == 0 ? got.Length > 0 : !got.StartsWith(to, StringComparison.Ordinal)) wrong.Add($"{line} … {before}[{word}] leads to '{got}', not '{to}'");
        }
        // A page: of a row, of a mark's row, a part of a time, within a count's brackets; and its words are words.
        await Leads("最初は", "first(失敗).", "time", "col time");
        await Leads("最初は", "最初の失敗.", "time", "col time");
        await Leads("最初は", "time.", "date", "");
        await Leads("最初は", "where ", "組", "col 組");
        await Leads("最初は", "", "明細", "");
        // A question: the columns of its table, and the names it gives.
        await Leads("{{ 行 show", "count(), ", "time", "col time");
        await Leads("{{ 行 show", "lower(", "組", "col 組");
        await Leads("{{ 行 show", "having ", "n", "{{ 行 show");
        await Leads("{{ 行 show", "sort ", "n", "{{ 行 show");
        // A column of a file, which no line writes: the table's own line, that says the file.
        await Leads("{{ first(items", "where ", "price", "table items");
        await Leads("{{ first(items", ").", "price", "table items");
        await Leads("{{ first(items", "this.", "組", "col 組");
        await Leads("col double", "= ", "price", "table items");
        // Through a column that names a row of another table.
        await Leads("col 品", ": ", "items", "table items");
        await Leads("col 額", "= ", "品", "col 品");
        await Leads("col 額", "品.", "price", "table items");
        // What a pivot and a pair make on their lines.
        await Leads("rows 日", "", "日", "rows 日");
        await Leads("rows 日", "= ", "time", "col time");
        await Leads("sort 日", "", "日", "rows 日");
        await Leads("col 長さ", "- ", "began", "start began");
        await Leads("col 長さ", "= ", "ended", "end ended");
        // The two sides of a join.
        await Leads("join 行", "on ", "時", "col 時 ");
        await Leads("join 行", "= ", "組", "col 組");
        // At the margin.
        await Leads("mark 最初の失敗", "where ", "組", "col 組");
        await Leads("check 数は足りる", "where ", "time", "col time");
        await Leads("check 数は足りる", "失敗.", "time", "col time");
        await Leads("given 上限", "", "上限", "value 上限");
        await Leads("vary 上限", "", "上限", "value 上限");
        // The names themselves, as a table's leads to itself.
        foreach (var (line, name) in new[] { ("page findings", "findings"), ("folder ログ", "ログ"), ("check 組あり", "組あり"), ("check 数は足りる", "数は足りる"), ("scenario 予備", "予備"), ("solve 配分", "配分") })
            await Leads(line, "", name, line);
        // Nor a word in quotes.
        await Leads("subset 失敗", "\"", "a", "");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    // While a line cannot be read there is no such table, and its name is where one goes to put it right.
    [Fact]
    public async Task A_name_leads_to_its_line_though_the_line_cannot_be_read()
    {
        const string book = """
            page findings
              {{ count(失敗) }}

            table 行
              col 組 : text
              - a
              subset 失敗 where 組 = = "a"
            """;
        var (rpc, _, uri, _) = await Open(book);
        var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/definition", new { textDocument = new { uri }, position = new { line = 1, character = 12 } });
        Assert.Equal(6, answer.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
    }

    [Fact]
    public async Task A_name_on_a_line_of_a_source_is_that_sources_column_to_go_to_and_to_rename()
    {
        const string book = """
            table a
              key k
              col 日時 : text
              - x, t1

            table b
              key k
              col time : text
              - y, t2

            table all from a as a, b as b
              col 日時
                of a = 日時
                of b = time
              col n = 日時
              col m = k
            """;
        var (rpc, _, uri, _) = await Open(book);
        string bookPath = new Uri(uri.Replace("%3A", ":")).LocalPath;
        var lines = book.Replace("\r\n", "\n").Split('\n');
        async Task<int> From(int line, string word)
        {
            int at = lines[line - 1].IndexOf(word, StringComparison.Ordinal);
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/definition", new { textDocument = new { uri }, position = new { line = line - 1, character = at + 1 } });
            return answer.ValueKind == JsonValueKind.Object ? answer.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32() + 1 : 0;
        }
        Assert.Equal(3, await From(13, "日時"));    // a's 日時, not the line above that makes 全体's
        Assert.Equal(8, await From(14, "time"));
        Assert.Equal(1, await From(13, "a"));       // the alias: the source
        Assert.Equal(12, await From(15, "日時"));   // in a formula of 全体: its own
        Assert.Equal(2, await From(16, "k"));       // one every source has by its name: the first source's

        // Renamed, each is the column of its own table: a's from the line of its source, 全体's not there.
        object At(int line, string word) => new { line = line - 1, character = lines[line - 1].IndexOf(word, StringComparison.Ordinal) + 1 };
        string Renamed(JsonElement edit) => Applied(edit, new() { [bookPath] = book.Replace("\r\n", "\n") })[bookPath];
        string[] Changed(params (int Line, string From, string To)[] said)
        {
            var expected = (string[])lines.Clone();
            foreach (var (line, from, to) in said) expected[line - 1] = expected[line - 1].Replace(from, to);
            return expected;
        }
        Assert.Equal(Changed((3, "日時", "日付"), (13, "= 日時", "= 日付")), Renamed(await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/rename", new { textDocument = new { uri }, position = At(13, "日時"), newName = "日付" })).Split('\n'));
        Assert.Equal(Changed((12, "日時", "いつ"), (15, "日時", "いつ")), Renamed(await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/rename", new { textDocument = new { uri }, position = At(15, "日時"), newName = "いつ" })).Split('\n'));
        // One every source has by that name, not said by a `col` line: theirs, to rename in each.
        var theirs = await Assert.ThrowsAsync<RemoteInvocationException>(() => rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/rename", new { textDocument = new { uri }, position = At(16, "k"), newName = "鍵" }));
        Assert.Contains("of each source", theirs.Message);
        Assert.Contains("rename", theirs.Message);
        rpc.Dispose();
    }

    // The texts of the files a rename's WorkspaceEdit changes, each as it is after its edits (by its path).
    [Fact]
    public async Task The_light_bulb_on_a_finding_offers_its_fixes_and_makes_them()
    {
        // (DESIGN.md §3.44.)
        const string book = """
            value limit = 250円
            table items from "items.csv"
              key id
              col price : 円
              col twice = prise * 2
              check twice <= limit or price > 0 and twice > 0
            unit 円
            """;
        var (rpc, client, uri, _) = await Open(book);
        string bookPath = new Uri(uri.Replace("%3A", ":")).LocalPath;
        var published = Take(client.Diagnostics).GetProperty("diagnostics").EnumerateArray().ToList();

        async Task<List<JsonElement>> Actions(string code)
        {
            var said = published.First(d => d.GetProperty("code").GetString() == code);
            return [.. (await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/codeAction",
                new { textDocument = new { uri }, range = said.GetProperty("range"), context = new { diagnostics = new[] { said } } })).EnumerateArray()];
        }

        var name = Assert.Single(await Actions("SR201"));
        Assert.Equal("Change 'prise' to 'price'", name.GetProperty("title").GetString());
        Assert.Equal("quickfix", name.GetProperty("kind").GetString());
        Assert.True(name.GetProperty("isPreferred").GetBoolean());
        var renamed = Applied(name.GetProperty("edit"), new() { [bookPath] = book.Replace("\r\n", "\n") })[bookPath];
        Assert.Equal("  col twice = price * 2", renamed.Split('\n')[4]);

        var logic = await Actions("SR237");
        Assert.Equal(2, logic.Count);
        Assert.False(logic[0].GetProperty("isPreferred").GetBoolean());
        var read = Applied(logic[0].GetProperty("edit"), new() { [bookPath] = book.Replace("\r\n", "\n") })[bookPath];
        Assert.Equal("  check twice <= limit or (price > 0 and twice > 0)", read.Split('\n')[5]);

        // The name typed right meanwhile: nothing to fix on that line.
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { range = new { start = new { line = 4, character = 14 }, end = new { line = 4, character = 19 } }, text = "price" } } });
        Assert.Empty(await Actions("SR201"));
        rpc.Dispose();
    }

    static Dictionary<string, string> Applied(JsonElement edit, Dictionary<string, string> texts)
    {
        var after = new Dictionary<string, string>(texts, StringComparer.OrdinalIgnoreCase);
        foreach (var file in edit.GetProperty("changes").EnumerateObject())
        {
            string path = new Uri(file.Name).LocalPath;
            var lines = after[path].Split('\n');
            foreach (var e in file.Value.EnumerateArray().OrderByDescending(e => e.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32())
                .ThenByDescending(e => e.GetProperty("range").GetProperty("start").GetProperty("character").GetInt32()))
            {
                var start = e.GetProperty("range").GetProperty("start");
                Assert.Equal(start.GetProperty("line").GetInt32(), e.GetProperty("range").GetProperty("end").GetProperty("line").GetInt32());
                int line = start.GetProperty("line").GetInt32(), from = start.GetProperty("character").GetInt32(), to = e.GetProperty("range").GetProperty("end").GetProperty("character").GetInt32();
                lines[line] = lines[line][..from] + e.GetProperty("newText").GetString() + lines[line][to..];
            }
            after[path] = string.Join('\n', lines);
        }
        return after;
    }

    [Fact]
    public async Task F2_on_a_column_renames_it_in_the_book_and_in_its_file()
    {
        const string book = """
            value limit = 250円
            table items from "items.csv"
              key id
              col price : 円
              col twice = price * 2
              check twice <= limit
              show id, price, twice

            pivot byId from items
              rows id
              col sum = sum(price)

            check sum(items.price) <= limit * 4   // price, as a note: left
            unit 円
            """;
        var (rpc, _, uri, csv) = await Open(book);
        string bookPath = new Uri(uri.Replace("%3A", ":")).LocalPath;
        var lines = book.Replace("\r\n", "\n").Split('\n');
        object At(int line, string word, int nth = 0)
        {
            int at = -1;
            for (int i = 0; i <= nth; i++) at = lines[line - 1].IndexOf(word, at + 1, StringComparison.Ordinal);
            return new { textDocument = new { uri }, position = new { line = line - 1, character = at + 1 } };
        }
        // prepareRename: the word of a column; of what is not a column, why not.
        var ready = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/prepareRename", At(5, "price"));
        Assert.Equal("price", ready.GetProperty("placeholder").GetString());
        Assert.Equal(lines[4].IndexOf("price", StringComparison.Ordinal), ready.GetProperty("range").GetProperty("start").GetProperty("character").GetInt32());
        // (A value is renamed too: F2_on_a_value_…. A table is not.)
        Assert.Equal("limit", (await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/prepareRename", At(1, "limit"))).GetProperty("placeholder").GetString());
        var refused = await Assert.ThrowsAsync<RemoteInvocationException>(() => rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/prepareRename", At(2, "from")));
        Assert.Contains("renamed here", refused.Message);

        // From a formula of a pivot made from the table: wherever the book names it, and the first line of its file.
        var edit = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/rename", new { textDocument = new { uri }, position = ((dynamic)At(11, "price")).position, newName = "単価" });
        var after = Applied(edit, new() { [bookPath] = book.Replace("\r\n", "\n"), [csv] = File.ReadAllText(csv) });
        Assert.Equal(book.Replace("\r\n", "\n").Replace("price", "単価").Replace("// 単価, as a note", "// price, as a note"), after[bookPath]);
        Assert.Equal(ItemsCsv.Replace("price", "単価"), after[csv]);

        // A pivot's own column: its `col` line and where it is named; the file is not changed.
        edit = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/rename", new { textDocument = new { uri }, position = ((dynamic)At(11, "sum")).position, newName = "合計" });
        after = Applied(edit, new() { [bookPath] = book.Replace("\r\n", "\n") });
        Assert.Equal(book.Replace("\r\n", "\n").Replace("col sum =", "col 合計 ="), after[bookPath]);

        // A name the table has already, or one the book cannot name: refused, and why.
        var taken = await Assert.ThrowsAsync<RemoteInvocationException>(() => rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/rename", new { textDocument = new { uri }, position = ((dynamic)At(5, "price")).position, newName = "twice" }));
        Assert.Contains("already", taken.Message);
        rpc.Dispose();
    }

    [Fact]
    public async Task F2_on_a_column_a_pattern_names_renames_it_in_the_pattern()
    {
        const string book = """
            table log from "app.log"
              pattern "^(?<time>\d{2}:\d{2}:\d{2})\s+(?<message>.*?)(?:\s+\k<message>)?$"
              col time : time
              col 長さ = length(message)

            pivot 毎時 from log
              rows time
              col n = count(message)
            """;
        var dir = TestDirs.New();
        string log = Path.Combine(dir, "app.log");
        File.WriteAllText(log, "10:00:01 started\n10:00:02 ready\n");
        string bookPath = Path.Combine(dir, "book.soro");
        var uri = UriOf(bookPath);
        var (rpc, _) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
        var lines = book.Replace("\r\n", "\n").Split('\n');
        var edit = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/rename",
            new { textDocument = new { uri }, position = new { line = 7, character = lines[7].IndexOf("message", StringComparison.Ordinal) + 1 }, newName = "body" });
        var after = Applied(edit, new() { [bookPath] = book.Replace("\r\n", "\n") });
        // The group named and called back in the pattern, the formulas, the pivot made from the table; the log is not changed.
        Assert.Equal(book.Replace("\r\n", "\n").Replace("message", "body"), after[bookPath]);
        Assert.Single(edit.GetProperty("changes").EnumerateObject());
        Assert.Equal("10:00:01 started\n10:00:02 ready\n", File.ReadAllText(log));
        rpc.Dispose();
    }

    [Fact]
    public async Task What_a_view_and_a_chart_show_is_copied_as_a_spreadsheet_takes_it()
    {
        const string book = """
            table m
              key month, kind
              col amount : 円
              - 2027-01, a, 1200
              - 2027-01, b, 300
              - 2027-02, a, 1500

            view wide from m
              across month
              show amount

            chart drawn from m
              kind line
              y amount
              by kind
            unit 円
            """;
        var (rpc, _, uri, _) = await Open(book);
        async Task<string> Copy(string table, int r0, int c0, int r1, int c1) =>
            (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/copy", new { uri, table, firstRow = r0, firstColumn = c0, lastRow = r1, lastColumn = c1 })).GetProperty("text").GetString()!;
        // Numbers without their unit and commas; a cell the view has nothing for is empty.
        Assert.Equal("a\t1200\t1500\r\nb\t300\t\r\n", await Copy("wide", 0, 0, 1, 2));
        Assert.Equal("1500\r\n", await Copy("wide", 0, 2, 0, 2));
        // A chart's numbers, as the table under it shows them.
        Assert.Equal("2027-01\t1200\t300\r\n2027-02\t1500\t\r\n", await Copy("drawn", 0, 0, 5, 5));
        rpc.Dispose();
    }

    [Fact]
    public async Task The_rows_behind_a_row_of_a_pivot_are_given_with_the_columns_of_their_table()
    {
        const string book = """
            table m
              key id
              col kind
              col amount : 円
              col twice = amount * 2
              - a, tool, 1200
              - b, server, 300
              - c, tool, 1500

            pivot byKind from m
              rows kind
              col sum = sum(amount)
            unit 円
            """;
        var (rpc, _, uri, _) = await Open(book);
        async Task<JsonElement> Detail(string table, int row) => await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/detail", new { uri, table, row });
        var tool = await Detail("byKind", 0);
        Assert.Equal("m", tool.GetProperty("source").GetString());
        // (Without `kind`, which the pivot's rows are made of: every row under a row holds what the row says. Each column tells which of the table's it is.)
        Assert.Equal(["id", "amount", "twice"], tool.GetProperty("header").EnumerateArray().Select(h => h.GetString()));
        Assert.Equal([0, 2, 3], tool.GetProperty("columns").EnumerateArray().Select(c => c.GetInt32()));
        Assert.Equal([false, true, true], tool.GetProperty("right").EnumerateArray().Select(r => r.GetBoolean()));
        Assert.Equal(2, tool.GetProperty("total").GetInt32());
        // The rows of the table that are of the kind, each with where it is in its table (to be shown there) and its line.
        Assert.Equal(["a|1,200 円|2,400 円", "c|1,500 円|3,000 円"], tool.GetProperty("rows").EnumerateArray().Select(r => string.Join("|", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))));
        Assert.Equal([0, 2], tool.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("row").GetInt32()));
        Assert.Equal(["b|300 円|600 円"], (await Detail("byKind", 1)).GetProperty("rows").EnumerateArray().Select(r => string.Join("|", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))));
        // A table that is not a pivot has nothing behind its rows; nor has a row the pivot does not have.
        Assert.Equal(JsonValueKind.Null, (await Detail("m", 0)).ValueKind);
        Assert.Equal(JsonValueKind.Null, (await Detail("byKind", 5)).ValueKind);
        // The pivot filtered by the column its rows are made of: the one row left is the first the reader sees, and it
        // opens to the rows of its own kind (server), not to those of the row that was first before. Sorted the other
        // way too: the first row seen is the last of the pivot.
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/filter", new { uri, table = "byKind", filters = new object[] { new { column = 0, text = "", values = new[] { "server" } } } });
        Assert.Equal(["b|300 円|600 円"], (await Detail("byKind", 0)).GetProperty("rows").EnumerateArray().Select(r => string.Join("|", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))));
        Assert.Equal(JsonValueKind.Null, (await Detail("byKind", 1)).ValueKind);
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/filter", new { uri, table = "byKind", filters = Array.Empty<object>() });
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/sort", new { uri, table = "byKind", column = 1, descending = false });
        Assert.Equal(["b|300 円|600 円"], (await Detail("byKind", 0)).GetProperty("rows").EnumerateArray().Select(r => string.Join("|", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))));
        rpc.Dispose();
    }

    [Fact]
    public async Task The_rows_under_an_opened_row_of_a_pivot_are_filtered_and_sorted_as_the_reader_says_there()
    {
        // (Of every row behind the row, not only of those sent: the page keeps the filters and sends them each time. The
        // columns by their places under the row, which leaves out what the pivot's rows are made of.)
        const string book = """
            table m
              key id
              col kind
              col amount : 円
              - a, tool, 1200
              - b, server, 300
              - c, tool, 1500
              - d, tool, 800

            pivot byKind from m
              rows kind
              col sum = sum(amount)
            unit 円
            """;
        var (rpc, _, uri, _) = await Open(book);
        async Task<JsonElement> Detail(object filters, int? sort = null, bool descending = false) =>
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/detail", new { uri, table = "byKind", row = 0, filters, sort, descending });
        static string[] Ids(JsonElement d) => [.. d.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("cells")[0].GetString()!)];
        var none = Array.Empty<object>();
        Assert.Equal(["a", "c", "d"], Ids(await Detail(none)));
        // A condition on `amount` (the second column under the row, the third of the table), and the values chosen of `id`.
        var over = await Detail(new object[] { new { column = 1, text = ">1000" } });
        Assert.Equal(["a", "c"], Ids(over));
        Assert.Equal(2, over.GetProperty("total").GetInt32());
        Assert.Equal(3, over.GetProperty("all").GetInt32());
        Assert.Equal(["d"], Ids(await Detail(new object[] { new { column = 0, text = "", values = new[] { "d", "b" } } })));
        // "Top 1" is of the rows behind the row: c, not of the whole table.
        Assert.Equal(["c"], Ids(await Detail(new object[] { new { column = 1, text = "top 1" } })));
        // Sorted by a column under the row, either way; filtered and sorted at once.
        Assert.Equal(["d", "a", "c"], Ids(await Detail(none, sort: 1)));
        Assert.Equal(["c", "a"], Ids(await Detail(new object[] { new { column = 1, text = ">1000" } }, sort: 1, descending: true)));
        // A condition that cannot be held (the largest of a column of no numbers) is refused, with why.
        Assert.True((await Detail(new object[] { new { column = 0, text = "top 1" } })).TryGetProperty("refused", out _));
        // The values a column holds among the rows behind the row, of those the other columns' filters let through.
        async Task<string[]> Values(int column, object filters) => [.. (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/detailValues", new { uri, table = "byKind", row = 0, column, filters }))
            .GetProperty("values").EnumerateArray().Select(v => v.GetProperty("value").GetString()!)];
        Assert.Equal(["a", "c", "d"], await Values(0, none));
        Assert.Equal(["a", "c"], await Values(0, new object[] { new { column = 1, text = ">1000" } }));
        rpc.Dispose();
    }

    [Fact]
    public async Task The_rows_over_the_rows_of_a_pivot_of_two_columns_are_what_its_formulas_come_to_for_all_under_them()
    {
        const string book = """
            table m
              key id
              col kind
              col owner
              col month : yearMonth
              col amount : 円
              col cost : 円
              - a, tool, x, 2027-01, 1000, 400
              - b, tool, y, 2027-01, 3000, 600
              - c, tool, x, 2027-02, 2000, 1000
              - d, server, x, 2027-01, 500, 500

            pivot p from m
              rows kind, owner
              across month
              cell sum(amount)
              col total = sum(amount)
              col rate = sum(cost) / sum(amount) : %
            unit 円
            """;
        var (rpc, client, uri, _) = await Open(book);
        // The book says how many values each of the pivot's `rows` columns has: its rows are every combination.
        var model = Take(client.Previews).GetProperty("book").GetProperty("tables").EnumerateArray().Single(t => t.GetProperty("name").GetString() == "p");
        Assert.Equal([2, 2], model.GetProperty("levels").EnumerateArray().Select(l => l.GetInt32()));
        Assert.Equal(4, model.GetProperty("rowCount").GetInt32());

        async Task<List<string>> Rows(int? level) =>
            [.. (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "p", from = 0, count = 10, level }))
                .GetProperty("rows").EnumerateArray().Select(r => string.Join("|", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString())))];
        // (A combination no row has is a row all the same: its sums are 0, and its rate cannot be calculated.)
        Assert.Equal(["tool|x|1,000 円|2,000 円|3,000 円|46.7%", "tool|y|3,000 円|0 円|3,000 円|20%", "server|x|500 円|0 円|500 円|100%", "server|y|0 円|0 円|0 円|#SR304"], await Rows(null));
        // Over them, by kind alone: in the pivot's columns, the place of `owner` empty; the rate calculated again (not added up).
        Assert.Equal(["tool||4,000 円|2,000 円|6,000 円|33.3%", "server||500 円|0 円|500 円|100%"], await Rows(1));
        // There is nothing over the outermost column, and nothing at a level the pivot does not have.
        Assert.Equal(JsonValueKind.Null, (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "p", from = 0, count = 10, level = 2 })).ValueKind);
        rpc.Dispose();
    }

    [Fact]
    public async Task A_table_shows_the_columns_it_says_in_the_order_it_says_and_calculates_with_all_of_them()
    {
        const string book = """
            table items from "items.csv"
              key id
              col price : 円
              col twice = price * 2
              show twice, id, price

            pivot byNote from items
              rows note
              col sum = sum(price)

            table wrong from "items.csv"
              show id, nothing
            unit 円
            """;
        var (rpc, client, uri, csv) = await Open(book);
        var preview = Take(client.Previews).GetProperty("book");
        var items = preview.GetProperty("tables").EnumerateArray().Single(t => t.GetProperty("name").GetString() == "items");
        // The columns shown, in the order said; `note` is not among them.
        Assert.Equal(["twice", "id", "price"], items.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
        Assert.Equal(3, items.GetProperty("widths").GetArrayLength());
        async Task<JsonElement> Ask(string method, object more) => await rpc.InvokeWithParameterObjectAsync<JsonElement>(method, more);
        var rows = await Ask("soro/table/rows", new { uri, table = "items", from = 0, count = 5 });
        Assert.Equal(["200 円|a|100 円", "400 円|b|200 円"], rows.GetProperty("rows").EnumerateArray().Select(r => string.Join("|", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))));
        // A column is named by its place among those shown: copied, found where it is written, and found from the file.
        Assert.Equal("a\t100\r\n", (await Ask("soro/table/copy", new { uri, table = "items", firstRow = 0, firstColumn = 1, lastRow = 0, lastColumn = 2 })).GetProperty("text").GetString());
        var place = await Ask("soro/locate", new { uri, table = "items", row = 1, column = 2 });
        Assert.Equal((2, 2, 5), (place.GetProperty("line").GetInt32(), place.GetProperty("start").GetInt32(), place.GetProperty("end").GetInt32()));
        var at = await Ask("soro/table/cellAt", new { uri, table = "items", file = UriOf(csv), line = 2, character = 3 });
        Assert.Equal((1, 2), (at.GetProperty("row").GetInt32(), at.GetProperty("column").GetInt32()));
        // In a field of a column that is not shown: the row, and no column.
        var hidden = await Ask("soro/table/cellAt", new { uri, table = "items", file = UriOf(csv), line = 2, character = 7 });
        Assert.Equal((1, -1), (hidden.GetProperty("row").GetInt32(), hidden.GetProperty("column").GetInt32()));
        // A column that is not shown is still calculated with: the pivot groups by it.
        var pivot = await Ask("soro/table/rows", new { uri, table = "byNote", from = 0, count = 5 });
        Assert.Equal(["x, y|100 円", "plain|200 円"], pivot.GetProperty("rows").EnumerateArray().Select(r => string.Join("|", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))));
        // The rows behind a row of the pivot have the columns their table shows.
        Assert.Equal(["twice", "id", "price"], (await Ask("soro/table/detail", new { uri, table = "byNote", row = 0 })).GetProperty("header").EnumerateArray().Select(h => h.GetString()));
        // A name that is no column is said, with the columns there are; the columns that are named are shown.
        var said = Take(client.Diagnostics).GetProperty("diagnostics").EnumerateArray().Select(d => d.GetProperty("message").GetString()).ToList();
        Assert.Contains(said, m => m!.Contains("'wrong' has no column 'nothing' to show (columns: id, price, note)"));
        rpc.Dispose();
    }

    [Fact]
    public async Task The_grid_counts_the_rows_of_a_table_down_the_left_and_says_where_each_is_written()
    {
        // Sorted (b comes first) and narrowed (`where`): the lines of the file are 3 and 2, or 3 alone, not a count.
        const string book = """
            table items from "items.csv"

            table dear from items
              sort price desc

            table cheap from items
              where price < 150
            """;
        var (rpc, _, uri, _) = await Open(book);
        async Task<List<string>> Gutter(string table) => [.. (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table, from = 0, count = 5 }))
            .GetProperty("rows").EnumerateArray().Select(r => $"{r.GetProperty("number").GetInt32()} {r.GetProperty("place").GetString()} {r.GetProperty("line").GetInt32()}")];
        Assert.Equal(["1 items.csv:3 3", "2 items.csv:2 2"], await Gutter("dear"));
        Assert.Equal(["1 items.csv:2 2"], await Gutter("cheap"));
        rpc.Dispose();
    }

    [Fact]
    public async Task A_book_asked_for_again_is_calculated_again_only_when_what_it_reads_has_changed()
    {
        var (rpc, client, uri, csv) = await Open("table items from \"items.csv\"\n");
        int Rows(JsonElement preview) => preview.GetProperty("book").GetProperty("tables")[0].GetProperty("rowCount").GetInt32();
        Assert.Equal(2, Rows(Take(client.Previews)));
        // Asked again with nothing changed (the window came back to the front): the book as it was is shown again.
        var before = File.GetLastWriteTimeUtc(csv);
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/refreshPreview", new { uri });
        Assert.Equal(2, Rows(Take(client.Previews)));
        Assert.Equal(before, File.GetLastWriteTimeUtc(csv));
        int refreshes = client.LensRefreshes;
        // The file written to by another program: calculated again, with its third row.
        File.WriteAllText(csv, ItemsCsv + "c,300,new\n");
        File.SetLastWriteTimeUtc(csv, before.AddSeconds(5));
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/refreshPreview", new { uri });
        Assert.Equal(3, Rows(Take(client.Previews)));
        // And the lines over the tables are asked for again, and say so: VS Code asks for them only when the book's text
        // changes, and they said the rows of the file as it was (a screenshot showed 928 rows of a file of 4,604).
        Assert.True(client.LensRefreshes > refreshes);
        Assert.Contains("3 rows", await Lenses(rpc, uri));
        rpc.Dispose();
    }

    [Fact]
    public async Task A_client_that_tells_of_changes_is_given_the_folders_to_watch_and_what_it_tells_is_listed_again()
    {
        // (DESIGN.md §11.17: what a pattern finds is kept until the client tells of a change under its folder.)
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "logs"));
        File.WriteAllText(Path.Combine(dir, "logs", "a.csv"), "n\n1\n2\n");
        string uri = UriOf(Path.Combine(dir, "book.soro"));
        const string book = "table runs from \"logs/*.csv\"\n";
        var (rpc, client) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { }, initializationOptions = new { tellsFileChanges = true } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
        int Rows(JsonElement preview) => preview.GetProperty("book").GetProperty("tables")[0].GetProperty("rowCount").GetInt32();
        Assert.Equal(2, Rows(Take(client.Previews)));
        var files = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/book/files", new { uri });
        Assert.Equal([Path.Combine(dir, "logs")], files.GetProperty("folders").EnumerateArray().Select(f => new Uri(f.GetString()!).LocalPath));

        // A file put in the folder, told with the asking: found.
        var added = Path.Combine(dir, "logs", "b.csv");
        File.WriteAllText(added, "n\n3\n");
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/refreshPreview", new { uri, changed = new[] { UriOf(added) } });
        Assert.Equal(3, Rows(Take(client.Previews)));

        // The window back to the front: anything may have changed.
        File.WriteAllText(Path.Combine(dir, "logs", "c.csv"), "n\n4\n");
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/refreshPreview", new { uri, all = true });
        Assert.Equal(4, Rows(Take(client.Previews)));
        rpc.Dispose();
    }

    [Fact]
    public async Task A_marked_row_says_whether_a_line_names_it_and_which_conditions_mark_it()
    {
        const string book = """
            table m
              key k
              col v : int
              - a, 1
              - b, 5
              - c, 2
              mark where v >= 5
              mark at "c", "b"
            """;
        var (rpc, _, uri, _) = await Open(book);
        var rows = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "m", from = 0, count = 5 })).GetProperty("rows");
        string Why(JsonElement r) => r.TryGetProperty("markBy", out var by) && by.ValueKind == JsonValueKind.Object
            ? $"{(by.GetProperty("named").GetBoolean() ? "named" : "-")} {string.Join(";", by.GetProperty("by").EnumerateArray().Select(c => $"{c.GetProperty("text").GetString()}@{c.GetProperty("line").GetInt32()}"))}"
            : "none";
        // a: not marked. b: named and by the condition (on line 7). c: named alone (its bookmark can be taken away).
        Assert.Equal(["none", "named v >= 5@7", "named "], rows.EnumerateArray().Select(Why));
        rpc.Dispose();
    }

    [Fact]
    public async Task A_row_marked_at_the_end_of_the_book_shows_at_once_among_the_marked_rows()
    {
        const string book = "table items from \"items.csv\"\n  key id\n  col price : int\n";
        var (rpc, client, uri, _) = await Open(book);
        Take(client.Previews);
        async Task<int[]> Shown() =>
            [.. (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "items", from = 0, count = 10 }))
                .GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("number").GetInt32())];
        async Task<string> Mark(int row, bool whole = false)
        {
            var marked = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/mark", new { uri, table = "items", row, whole });
            Assert.True(marked.GetProperty("ok").GetBoolean(), marked.GetProperty("message").GetString());
            return string.Concat(marked.GetProperty("files")[0].GetProperty("edits").EnumerateArray().Select(e => e.GetProperty("text").GetString()));
        }
        async Task Typed(int version, string text)
        {
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version }, contentChanges = new[] { new { text } } });
            Take(client.Previews);
        }
        // Marked from the preview: a line at the end, which the book takes as it is (only marks changed).
        Assert.Equal("\n\nmark at \"items.csv:3\"", await Mark(1));
        string one = book + "\nmark at \"items.csv:3\"\n";
        await Typed(2, one);
        // Only the marked rows shown; then another marked on that line: what is shown follows it, though the book was
        // not calculated again (the rows shown before are not kept); and with the marks taken away, none.
        var only = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/marked", new { uri, table = "items", around = 0 });
        Assert.True(only.GetProperty("ok").GetBoolean(), only.GetProperty("message").GetString());
        Assert.Equal([2], await Shown());
        Assert.Equal(", \"items.csv:2\"", await Mark(0, whole: true));      // (a, which is not shown: the row of the table itself)
        await Typed(3, one.Replace("\"items.csv:3\"", "\"items.csv:3\", \"items.csv:2\""));
        Assert.Equal([1, 2], await Shown());
        var next = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/nextMark", new { uri, table = "items", row = -1, back = false });
        Assert.Equal(2, next.GetProperty("count").GetInt32());
        await Typed(4, book);
        Assert.Empty(await Shown());
        // A change to anything else is calculated as before.
        await Typed(5, book + "  col twice = price * 2\n");
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/marked", new { uri, table = "items", around = (int?)null });
        var row = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "items", from = 1, count = 1 })).GetProperty("rows")[0];
        Assert.Equal("400", row.GetProperty("cells")[3].GetString());
        rpc.Dispose();
    }

    [Fact]
    public async Task Alt_PageDown_goes_by_the_rows_a_mark_at_names_past_those_a_condition_marks()
    {
        // b and d are marked by the condition; c and d are named by their keys (d both). DESIGN.md §11.71.
        const string book = """
            table m
              key k
              col v : int
              - a, 1
              - b, 5
              - c, 2
              - d, 7
              mark where v >= 5
              mark at "c", "d"
            """;
        var (rpc, _, uri, _) = await Open(book);
        async Task<string> Step(int row, bool back, bool named)
        {
            var at = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/nextMark", new { uri, table = "m", row, back, named });
            return $"{at.GetProperty("row").GetInt32()} {at.GetProperty("index").GetInt32()}/{at.GetProperty("count").GetInt32()}";
        }
        Assert.Equal("2 1/2", await Step(-1, false, named: true));
        Assert.Equal("3 2/2", await Step(2, false, named: true));
        Assert.Equal("-1 0/2", await Step(2, true, named: true));
        // All the marks, as before: b, c, d.
        Assert.Equal("1 1/3", await Step(-1, false, named: false));
        var where = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/markedRows", new { uri, table = "m" });
        Assert.Equal([1, 2, 3], where.GetProperty("rows").EnumerateArray().Select(r => r.GetInt32()));
        Assert.Equal([2, 3], where.GetProperty("named").EnumerateArray().Select(r => r.GetInt32()));
        // Each row says what marks it: b the condition alone, c its name alone, d both.
        var rows = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "m", from = 0, count = 4 })).GetProperty("rows");
        Assert.Equal(["", "C", "N", "NC"], rows.EnumerateArray().Select(r => !r.GetProperty("mark").GetBoolean() ? ""
            : (r.GetProperty("markBy").GetProperty("named").GetBoolean() ? "N" : "") + (r.GetProperty("markBy").GetProperty("by").GetArrayLength() > 0 ? "C" : "")));
        rpc.Dispose();
    }

    [Fact]
    public async Task Each_row_says_the_lines_of_the_book_whose_condition_keeps_it()
    {
        // (The editor's cursor on a `subset` or a `mark where` marks its rows in the preview: DESIGN.md §11.474.)
        const string book = """
            table m
              key k
              col v : int
              - a, 1
              - b, 5
              - c, 2
              - d, 7
              subset small where v < 3
              subset large where v >= 5
              mark where v >= 7
            """;
        var (rpc, _, uri, _) = await Open(book);
        var rows = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "m", from = 0, count = 4 })).GetProperty("rows");
        // a and c are of the subset of line 8, b of that of line 9, d of it and starred by line 10.
        Assert.Equal(["8", "9", "8", "9,10"], rows.EnumerateArray().Select(r => string.Join(",", r.GetProperty("of").EnumerateArray().Select(l => l.GetInt32()))));
        // The first row a line keeps, for the preview to go to; of a line that is no condition of the table, none.
        async Task<int> First(int line) => (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/keptBy", new { uri, table = "m", line })).GetProperty("row").GetInt32();
        Assert.Equal([0, 1, 3, -1, -1], new[] { await First(8), await First(9), await First(10), await First(3), await First(1) });
        rpc.Dispose();
    }

    [Fact]
    public async Task The_rows_a_number_of_a_page_is_of_are_told_as_the_rows_under_a_row_of_a_pivot_are()
    {
        // (A number of a page pressed in the preview opens the rows it is of under it: DESIGN.md §11.475.)
        var (rpc, _, uri, _) = await Open(Under("  subset dear where price > 150円") + "\n");
        var told = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/quote/rows", new { uri, quote = "count(dear)" });
        Assert.Equal("items", told.GetProperty("source").GetString());
        Assert.Equal("count(dear)", told.GetProperty("said").GetString());
        Assert.Equal(1, told.GetProperty("total").GetInt32());
        var row = Assert.Single(told.GetProperty("rows").EnumerateArray());
        Assert.Equal(1, row.GetProperty("row").GetInt32());
        Assert.Equal("items.csv:3", row.GetProperty("place").GetString());
        Assert.Equal("b", row.GetProperty("cells")[told.GetProperty("header").EnumerateArray().Select(h => h.GetString()).ToList().IndexOf("id")].GetString());
        // (Every row, of an aggregate with no condition; none to tell of what is no aggregate over rows.)
        Assert.Equal(2, (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/quote/rows", new { uri, quote = "sum(items.price)" })).GetProperty("total").GetInt32());
        Assert.Equal(JsonValueKind.Null, (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/quote/rows", new { uri, quote = "limit * 2" })).ValueKind);
        // The place of a row, pressed: the file of the book and its line (from 0), to open it there.
        var at = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/place", new { uri, place = "items.csv:3" });
        Assert.EndsWith("/items.csv", at.GetProperty("uri").GetString());
        Assert.Equal(2, at.GetProperty("line").GetInt32());
        Assert.Equal(JsonValueKind.Null, (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/place", new { uri, place = "nothing.csv:3" })).ValueKind);
        rpc.Dispose();
    }

    [Fact]
    public async Task The_preview_is_told_as_of_when_the_files_are_read_and_the_rows_a_check_is_of()
    {
        // (What the numbers stand on, at the foot of the preview: DESIGN.md §11.476.)
        var (rpc, client, uri, csv) = await Open(Book + "\ncheck count(items where price > 150円) = 0\ncheck count(items) = 2\nunit 円\n");
        var book = Take(client.Previews).GetProperty("book");
        var read = book.GetProperty("read");
        Assert.Equal(1, read.GetProperty("files").GetInt32());
        Assert.Equal("items.csv", read.GetProperty("list")[0].GetProperty("name").GetString());
        Assert.Equal(new DateTimeOffset(File.GetLastWriteTime(csv)).ToString("yyyy-MM-ddTHH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture), read.GetProperty("latest").GetString());
        // The check under the table does not hold for b; the claims at the margin are of the rows they counted.
        Assert.Equal([true, true, true], book.GetProperty("checks").EnumerateArray().Select(c => c.GetProperty("opens").GetBoolean()));
        async Task<string> Rows(int check) => await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/check/rows", new { uri, check }) is { ValueKind: JsonValueKind.Object } told
            ? $"{told.GetProperty("said").GetString()}: {told.GetProperty("source").GetString()} {string.Join(",", told.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("place").GetString()))}" : "none";
        Assert.Equal("twice <= limit: items items.csv:3", await Rows(0));
        Assert.Equal("count(items where price > 150円): items items.csv:3", await Rows(1));
        Assert.Equal("count(items): items items.csv:2,items.csv:3", await Rows(2));
        Assert.Equal("none", await Rows(3));
        rpc.Dispose();
    }

    [Fact]
    public void Of_a_table_a_text_quotes_the_cells_that_are_other_than_they_were_are_marked_not_the_whole()
    {
        // (The whole of a table marked read as a table selected that could not be let go: DESIGN.md §11.478.)
        const string was = "| queue | n | time |\n|---|---:|---:|\n| invoices | 3 | 38 |\n| orders | 3 | 48 |";
        const string now = "| queue | n | time |\n|---|---:|---:|\n| invoices | 3 | 38 |\n| orders | 4 | 57 |\n| refunds | 1 | 12 |\n\nand a line";
        Assert.Equal(["4", "57", "refunds | 1 | 12", "and a line"], Watched.Parts(was, now).Select(p => now[p[0]..p[1]]));
        Assert.Empty(Watched.Parts(now, now));
    }

    [Fact]
    public async Task What_the_data_changed_since_the_reader_looked_is_marked_and_what_is_typed_is_not()
    {
        // (DESIGN.md §11.478: a file grows, and the numbers it changed are marked with what they were.)
        string text = Book + "\nvalue dear = count(items where price > 150円)\n\npivot byNote from items\n  rows note\n  col n = count()\n\nchart notes from byNote\n  kind bar\n  y n\n\ncheck count(items) = 2\n\npage p\n  Dear: {{ dear }} of {{ count(items) }}, under {{ limit }}.\nunit 円\n";
        var (rpc, client, uri, csv) = await Open(text);
        static string Said(JsonElement preview) => !preview.GetProperty("book").TryGetProperty("changed", out var changed) || changed.ValueKind != JsonValueKind.Object ? "none"
            : string.Join("; ", changed.GetProperty("list").EnumerateArray().Select(c => string.Join(" ", new[] { "kind", "name", "index", "was", "now" }
                .Where(p => c.TryGetProperty(p, out var v) && v.ValueKind is JsonValueKind.String or JsonValueKind.Number && !(v.ValueKind == JsonValueKind.Number && v.GetInt32() < 0)).Select(p => c.GetProperty(p).ToString()))));
        async Task<string> Cells(string table)
        {
            var rows = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table, from = 0, count = 100 })).GetProperty("rows");
            return string.Join("; ", rows.EnumerateArray().Select(r => string.Join(",", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))
                + (r.TryGetProperty("was", out var was) && was.ValueKind == JsonValueKind.Object ? " was " + string.Join(",", was.EnumerateObject().Select(w => $"{w.Name}:{w.Value.GetString()}")) : "")
                + (r.TryGetProperty("fresh", out var fresh) && fresh.ValueKind == JsonValueKind.True ? " new" : "")));
        }
        Assert.Equal("none", Said(Take(client.Previews)));
        Assert.Equal("x, y,1; plain,1", await Cells("byNote"));

        // The file grows: what it changed is marked, each with what it was; the check that held does not.
        var before = File.GetLastWriteTimeUtc(csv);
        File.WriteAllText(csv, ItemsCsv + "c,300,plain\nd,50,new\n");
        File.SetLastWriteTimeUtc(csv, before.AddSeconds(5));
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/refreshPreview", new { uri });
        const string grown = "value dear 1 2; table items 2 4; table byNote 2 3; chart notes; check 0 2/1/0; check 1 1/0/0; quote {{ dear }} 1 2; quote {{ count(items) }} 2 4";
        string said = Said(Take(client.Previews));
        Assert.Equal(grown, said);
        // (The cells of the rows that have names, held against what the preview was told of them; a row not told before is new.)
        Assert.Equal("x, y,1; plain,2 was 1:1; new,1 new", await Cells("byNote"));
        Assert.Equal("x, y,1; plain,2 was 1:1; new,1 new", await Cells("byNote"));

        // What is typed is not marked, and takes no mark away.
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text = text.Replace("250円", "900円") } } });
        said = Said(Take(client.Previews));
        Assert.Contains("quote {{ dear }} 1 2", said);
        Assert.DoesNotContain("limit", said);
        Assert.DoesNotContain("check 0", said);      // (the check holds now, by what was typed: it is not what the data took it to)

        // The reader has looked: nothing is marked; the file as it was again is a change from here.
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/seen", new { uri });
        Assert.Equal("none", Said(Take(client.Previews)));
        Assert.Equal("x, y,1; plain,2; new,1", await Cells("byNote"));
        File.WriteAllText(csv, ItemsCsv);
        File.SetLastWriteTimeUtc(csv, before.AddSeconds(10));
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/refreshPreview", new { uri });
        Assert.Contains("value dear 2 1", Said(Take(client.Previews)));
        Assert.Equal("x, y,1; plain,1 was 1:2", await Cells("byNote"));
        rpc.Dispose();
    }

    [Fact]
    public async Task A_named_bookmark_is_said_by_its_name_on_its_row_when_gone_to_and_on_the_ruler()
    {
        // (DESIGN.md §3.47: `mark NAME = ROW` named the row, and the grid could not say the name.)
        var (rpc, _, uri, _) = await Open(Under("  mark where price > 150円") + "\nmark 高い = first(items where price > 150円)\n");
        var rows = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "items", from = 0, count = 2 })).GetProperty("rows");
        Assert.True(rows[1].TryGetProperty("markBy", out var markBy) && markBy.ValueKind == JsonValueKind.Object, rows.ToString());
        Assert.Equal(["高い"], markBy.GetProperty("names").EnumerateArray().Select(n => n.GetString()));
        Assert.Equal(["price > 150円"], markBy.GetProperty("by").EnumerateArray().Select(b => b.GetProperty("text").GetString()));

        var at = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/nextMark", new { uri, table = "items", row = -1, back = false, named = true });
        Assert.Equal(1, at.GetProperty("row").GetInt32());
        Assert.Equal(["高い"], at.GetProperty("names").EnumerateArray().Select(n => n.GetString()));
        Assert.Equal("items.csv:3", at.GetProperty("place").GetString());
        Assert.Equal(["price > 150円"], at.GetProperty("by").EnumerateArray().Select(b => b.GetString()));

        var ruler = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/markedRows", new { uri, table = "items" });
        Assert.Equal("高い", ruler.GetProperty("names")[0][0].GetString());
        rpc.Dispose();
    }

    [Fact]
    public async Task The_next_marked_row_is_said_with_which_of_how_many_it_is()
    {
        const string book = """
            table m
              key k
              col v : int
              - a, 1
              - b, 5
              - c, 2
              - d, 7
              mark where v >= 5
            """;
        var (rpc, _, uri, _) = await Open(book);
        async Task<string> Step(int row, bool back)
        {
            var at = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/nextMark", new { uri, table = "m", row, back });
            return $"{at.GetProperty("row").GetInt32()} {at.GetProperty("index").GetInt32()}/{at.GetProperty("count").GetInt32()}";
        }
        // b and d are marked: from before the first row, b (1 of 2); from b, d (2 of 2); after d, none, and still 2 in all.
        Assert.Equal("1 1/2", await Step(-1, false));
        Assert.Equal("3 2/2", await Step(1, false));
        Assert.Equal("-1 0/2", await Step(3, false));
        // Back: from d, b; from c (not marked itself), b; from b, none.
        Assert.Equal("1 1/2", await Step(3, true));
        Assert.Equal("1 1/2", await Step(2, true));
        Assert.Equal("-1 0/2", await Step(1, true));
        // The first and the last (Alt+Home, Alt+End): from before the first row on, from after the last back.
        Assert.Equal("3 2/2", await Step(4, true));
        // Where they are, to be drawn beside the scroll bar: b and d, 2 of 4 rows.
        var where = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/markedRows", new { uri, table = "m" });
        Assert.Equal([1, 3], where.GetProperty("rows").EnumerateArray().Select(r => r.GetInt32()));
        Assert.Equal((2, 4), (where.GetProperty("count").GetInt32(), where.GetProperty("total").GetInt32()));

        // Only the marked rows shown (★ Marks): each keeps its number in the table, 2 and 4, not 1 and 2.
        var only = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/marked", new { uri, table = "m", around = 0 });
        Assert.True(only.GetProperty("ok").GetBoolean());
        var shown = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "m", from = 0, count = 10 });
        Assert.Equal([2, 4], shown.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("number").GetInt32()));

        // The row selected is said where it is shown then: d, the second of the two, is the fourth of all; and the marked
        // rows alone again with a selected, which is not among them: b, the nearest. DESIGN.md §11.377.
        async Task<int?> At(int? around, int row) =>
            (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/marked", new { uri, table = "m", around, row })).TryGetProperty("at", out var at) && at.ValueKind == JsonValueKind.Number ? at.GetInt32() : null;
        Assert.Equal(3, await At(null, 1));
        Assert.Equal(1, await At(0, 3));
        Assert.Equal(3, await At(null, 1));
        Assert.Equal(0, await At(0, 0));
        Assert.Null(await At(null, 99));
        // Filtered, the same, but a row that is not let through is not gone to another for; let go whole, the row is where
        // it was; and put in an order, nothing is gone to.
        async Task<int?> Asked(string what, object more) =>
            (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/" + what, more)).TryGetProperty("at", out var at) && at.ValueKind == JsonValueKind.Number ? at.GetInt32() : null;
        object Filter(string text, int row) => new { uri, table = "m", filters = new[] { new { column = 1, text } }, row };
        Assert.Equal(2, await Asked("filter", Filter(">1", 3)));
        Assert.Equal(3, await Asked("filter", Filter("", 2)));
        Assert.Null(await Asked("filter", Filter(">1", 0)));
        Assert.Null(await Asked("sort", new { uri, table = "m", column = 1, descending = true, row = 2 }));
        Assert.Equal(3, await Asked("sort", new { uri, table = "m", column = (int?)null, descending = false, all = true, row = 0 }));
        rpc.Dispose();
    }

    [Fact]
    public async Task The_marked_rows_alone_are_shown_of_a_pivot_laid_out_as_an_outline_and_a_table_with_none_is_left_as_it_is()
    {
        // (DESIGN.md §11.376: the outline was filtered by the columns' filters alone, so ★ changed nothing there; and a
        // table the book's marks name no row of was emptied by it.)
        const string book = """
            table m
              key k
              col a : text
              col b : text
              col v : int
              - 1, x, p, 1
              - 2, x, q, 5
              - 3, y, p, 2
              - 4, y, q, 7

            pivot g from m
              rows a, b
              col 計 = sum(v)
              total 計

            table n
              key k
              col v : int
              - 1, 1
              mark where v > 100

            mark 最大 = first(g where 計 = 7)
            """;
        var (rpc, client, uri, _) = await Open(book);
        Take(client.Previews);
        async Task<JsonElement> Marked(string table, int? around) =>
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/marked", new { uri, table, around });
        JsonElement Table(string name) => Take(client.Previews).GetProperty("book").GetProperty("tables").EnumerateArray().Single(t => t.GetProperty("name").GetString() == name);

        var only = await Marked("g", 0);
        Assert.True(only.GetProperty("ok").GetBoolean(), only.GetProperty("message").GetString());
        Assert.Equal((1, 4), (only.GetProperty("rows").GetInt32(), only.GetProperty("total").GetInt32()));
        var g = Table("g");
        Assert.Equal([0, 1, 2], g.GetProperty("hollow").EnumerateArray().Select(r => r.GetInt32()));
        Assert.Contains("7", g.GetProperty("totals").EnumerateArray().Select(t => t.GetString()));
        await Marked("g", 1);
        Assert.Equal([0, 1], Table("g").GetProperty("hollow").EnumerateArray().Select(r => r.GetInt32()));

        var none = await Marked("n", 0);
        Assert.False(none.GetProperty("ok").GetBoolean());
        var rows = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "n", from = 0, count = 5 });
        Assert.Equal(1, rows.GetProperty("total").GetInt32());
        rpc.Dispose();
    }

    [Fact]
    public async Task A_row_under_an_opened_row_of_a_pivot_says_its_mark_and_is_marked_as_a_row_of_its_table()
    {
        const string book = """
            table m
              key k
              col kind
              col v : int
              - a, x, 1
              - b, y, 5
              - c, x, 2
              - d, x, 7
              mark where v >= 5

            pivot byKind from m
              rows kind
              col all = sum(v)
            """;
        var (rpc, _, uri, _) = await Open(book);
        // The rows of x: a, c, d; d is marked, by the condition (not by a line that names it).
        var x = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/detail", new { uri, table = "byKind", row = 0 });
        var rows = x.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal([false, false, true], rows.Select(r => r.GetProperty("mark").GetBoolean()));
        var why = rows[2].GetProperty("markBy");
        Assert.False(why.GetProperty("named").GetBoolean());
        Assert.Equal("v >= 5", why.GetProperty("by")[0].GetProperty("text").GetString());

        // Marked from there: the row of the table itself (a), though its own tab shows it sorted (d first).
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/sort", new { uri, table = "m", column = 2, descending = true });
        var a = rows[0].GetProperty("row").GetInt32();
        var marked = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/mark", new { uri, table = "m", row = a, whole = true });
        Assert.True(marked.GetProperty("ok").GetBoolean(), marked.GetProperty("message").GetString());
        var written = string.Concat(marked.GetProperty("files").EnumerateArray().SelectMany(f => f.GetProperty("edits").EnumerateArray()).Select(e => e.GetProperty("text").GetString()));
        Assert.Contains("mark at", written);
        Assert.Contains("a", written.Replace("mark at", ""));
        Assert.DoesNotContain("d", written.Replace("mark at", ""));
        rpc.Dispose();
    }

    [Fact]
    public async Task A_table_of_a_book_is_filtered_and_sorted_in_its_preview_and_nothing_of_the_book_changes()
    {
        const string book = """
            table m
              key id
              col kind
              col amount : 円
              - a, tool, 1200
              - b, server, 300
              - c, tool, 1500
              - d, travel, 50

            pivot byKind from m
              rows kind
              col sum = sum(amount)
            unit 円
            """;
        var (rpc, client, uri, _) = await Open(book);
        Take(client.Previews);
        async Task<JsonElement> Ask(string method, object more) => await rpc.InvokeWithParameterObjectAsync<JsonElement>(method, more);
        async Task<List<string>> Rows(string table) => [.. (await Ask("soro/table/rows", new { uri, table, from = 0, count = 20 }))
            .GetProperty("rows").EnumerateArray().Select(r => string.Join("|", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString())))];

        // A condition on a column, as the grid of a CSV file takes it: the number is the cell's, without its unit.
        var done = await Ask("soro/table/filter", new { uri, table = "m", filters = new[] { new { column = 2, text = ">=300" } } });
        Assert.True(done.GetProperty("ok").GetBoolean());
        Assert.Equal((3, 4), (done.GetProperty("rows").GetInt32(), done.GetProperty("total").GetInt32()));
        Assert.Equal(["a|tool|1,200 円", "b|server|300 円", "c|tool|1,500 円"], await Rows("m"));
        // The preview is sent again: the table under its name, with its rows as looked at and what was asked of it.
        var shown = Take(client.Previews).GetProperty("book").GetProperty("tables").EnumerateArray().Single(t => t.GetProperty("name").GetString() == "m");
        Assert.Equal(3, shown.GetProperty("rowCount").GetInt32());
        Assert.Equal((4, 2, ">=300"), (shown.GetProperty("filter").GetProperty("total").GetInt32(),
            shown.GetProperty("filter").GetProperty("filters")[0].GetProperty("column").GetInt32(), shown.GetProperty("filter").GetProperty("filters")[0].GetProperty("text").GetString()));

        // Sorted too, the largest first; a second filter by values chosen from the list.
        await Ask("soro/table/sort", new { uri, table = "m", column = 2, descending = true });
        Take(client.Previews);
        Assert.Equal(["c|tool|1,500 円", "a|tool|1,200 円", "b|server|300 円"], await Rows("m"));
        // The list of a column: what it holds in the rows the other columns' filters let through.
        var kinds = await Ask("soro/table/values", new { uri, table = "m", column = 1 });
        Assert.Equal(["server ×1", "tool ×2"], kinds.GetProperty("values").EnumerateArray().Select(v => $"{v.GetProperty("value").GetString()} ×{v.GetProperty("count").GetInt32()}"));
        await Ask("soro/table/filter", new { uri, table = "m", filters = new object[] { new { column = 2, text = ">=300" }, new { column = 1, text = "", values = new[] { "tool" } } } });
        Take(client.Previews);
        Assert.Equal(["c|tool|1,500 円", "a|tool|1,200 円"], await Rows("m"));

        // A row shown is still its row of the table: copied, and found where it is written (c is on line 7 of the book).
        Assert.Equal("c\ttool\t1500\r\n", (await Ask("soro/table/copy", new { uri, table = "m", firstRow = 0, firstColumn = 0, lastRow = 0, lastColumn = 2 })).GetProperty("text").GetString());
        Assert.Equal(6, (await Ask("soro/locate", new { uri, table = "m", row = 0, column = 2 })).GetProperty("line").GetInt32());
        // Nothing of the book changes: the pivot made from the table counts every row of it.
        Assert.Equal(["tool|2,700 円", "server|300 円", "travel|50 円"], await Rows("byKind"));
        // A pivot is filtered too; a block of rows as shown is not written to.
        await Ask("soro/table/filter", new { uri, table = "byKind", filters = new[] { new { column = 1, text = "top 1" } } });
        Take(client.Previews);
        Assert.Equal(["tool|2,700 円"], await Rows("byKind"));
        var paste = await Ask("soro/table/paste", new { uri, table = "m", row = 0, column = 2, text = "1", rows = 1, columns = 1 });
        Assert.False(paste.GetProperty("ok").GetBoolean());
        Assert.Contains("filtered or sorted", paste.GetProperty("message").GetString());

        // A condition that cannot be read is refused, and the table stays as it was looked at.
        var refused = await Ask("soro/table/filter", new { uri, table = "m", filters = new[] { new { column = 1, text = "/(unclosed/" } } });
        Assert.False(refused.GetProperty("ok").GetBoolean());
        Assert.Equal(2, (await Rows("m")).Count);
        // The book is typed in: the filter stays on the table as it is calculated again.
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text = book.Replace("- c, tool, 1500", "- c, tool, 2500") } } });
        Take(client.Previews);
        Assert.Equal(["c|tool|2,500 円", "a|tool|1,200 円"], await Rows("m"));
        // Taken off: the table as it is.
        await Ask("soro/table/filter", new { uri, table = "m", filters = Array.Empty<object>() });
        await Ask("soro/table/sort", new { uri, table = "m", column = (int?)null, descending = false });
        Assert.Equal(4, (await Rows("m")).Count);
        rpc.Dispose();
    }

    // The book's own order or rows rewritten (its `sort`, `where`): the reader's look at the table is let go, and the
    // table is shown as the book has it now. Other lines rewritten leave the look as it is (DESIGN.md §11.63).
    [Fact]
    public async Task A_look_at_a_table_is_let_go_when_its_sort_or_where_is_written_otherwise()
    {
        const string book = """
            table all
              key id
              col kind
              col amount : 円
              - a, tool, 1200
              - b, server, 300
              - c, tool, 1500
              - d, travel, 50

            table m from all
              sort amount
            unit 円
            """;
        var (rpc, client, uri, _) = await Open(book);
        Take(client.Previews);
        async Task<JsonElement> Ask(string method, object more) => await rpc.InvokeWithParameterObjectAsync<JsonElement>(method, more);
        async Task<List<string>> Ids() => [.. (await Ask("soro/table/rows", new { uri, table = "m", from = 0, count = 20 }))
            .GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("cells")[0].GetString()!)];
        int version = 1;
        async Task Typed(string text)
        {
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = ++version }, contentChanges = new[] { new { text } } });
            Take(client.Previews);
        }
        Assert.Equal(["d", "b", "a", "c"], await Ids());

        // Sorted by its id here, from the last.
        await Ask("soro/table/sort", new { uri, table = "m", column = 0, descending = true });
        Take(client.Previews);
        Assert.Equal(["d", "c", "b", "a"], await Ids());
        // A cell of the book rewritten: the look stays.
        string now = book.Replace("- b, server, 300", "- b, server, 2000");
        await Typed(now);
        Assert.Equal(["d", "c", "b", "a"], await Ids());
        // Its `sort` rewritten: shown as the book sorts it now.
        now = now.Replace("  sort amount", "  sort amount desc");
        await Typed(now);
        Assert.Equal(["b", "c", "a", "d"], await Ids());

        // Filtered and sorted here, then its `where` written: shown as the book has it.
        await Ask("soro/table/filter", new { uri, table = "m", filters = new[] { new { column = 1, text = "tool" } } });
        await Ask("soro/table/sort", new { uri, table = "m", column = 0, descending = false });
        Take(client.Previews);
        Assert.Equal(["a", "c"], await Ids());
        await Typed(now.Replace("  sort amount desc", "  where kind != \"travel\"\n  sort amount desc"));
        Assert.Equal(["b", "c", "a"], await Ids());

        // Let go as a whole from the preview (`all`): the filter and the sort.
        await Ask("soro/table/filter", new { uri, table = "m", filters = new[] { new { column = 1, text = "tool" } } });
        await Ask("soro/table/sort", new { uri, table = "m", column = 0, descending = false });
        Take(client.Previews);
        Assert.Equal(["a", "c"], await Ids());
        await Ask("soro/table/sort", new { uri, table = "m", column = (int?)null, descending = false, all = true });
        Take(client.Previews);
        Assert.Equal(["b", "c", "a"], await Ids());
        rpc.Dispose();
    }

    // The order a table is sorted in here written into the book: its column first in the `sort`, the keys there after
    // it (what stands around them on the line stays); under the first line when there is none. Filters are not
    // written (DESIGN.md §11.64).
    [Fact]
    public async Task The_order_sorted_in_the_preview_is_written_first_in_the_books_sort()
    {
        const string book = """
            table all
              key id
              col kind
              col amount : 円
              - a, tool, 1200
              - b, server, 300
              - c, tool, 1500
              - d, travel, 50

            table m from all
              sort kind, amount  // by kind
            unit 円
            """;
        var (rpc, client, uri, _) = await Open(book);
        Take(client.Previews);
        async Task<JsonElement> Ask(string method, object more) => await rpc.InvokeWithParameterObjectAsync<JsonElement>(method, more);
        async Task<List<string>> Ids(string table) => [.. (await Ask("soro/table/rows", new { uri, table, from = 0, count = 20 }))
            .GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("cells")[0].GetString()!)];
        string Applied(string text, JsonElement answer)
        {
            var lines = text.Split('\n').ToList();
            foreach (var e in answer.GetProperty("edits").EnumerateArray().Reverse())
            {
                int from = e.GetProperty("startLine").GetInt32(), to = e.GetProperty("endLine").GetInt32();
                lines.RemoveRange(from, to - from);
                lines.InsertRange(from, e.GetProperty("text").GetString()!.TrimEnd('\n').Split('\n'));
            }
            return string.Join("\n", lines);
        }
        int version = 1;
        async Task Typed(string text)
        {
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = ++version }, contentChanges = new[] { new { text } } });
            Take(client.Previews);
        }

        // Not sorted here: nothing to write.
        Assert.False((await Ask("soro/table/sortToBook", new { uri, table = "m" })).GetProperty("ok").GetBoolean());

        // Sorted by amount from the largest, and filtered: the sort is written first, kind after it; the filter is not.
        await Ask("soro/table/filter", new { uri, table = "m", filters = new[] { new { column = 1, text = "tool" } } });
        await Ask("soro/table/sort", new { uri, table = "m", column = 2, descending = true });
        Take(client.Previews);
        Assert.Equal(["c", "a"], await Ids("m"));
        var answer = await Ask("soro/table/sortToBook", new { uri, table = "m" });
        Assert.True(answer.GetProperty("ok").GetBoolean(), answer.GetProperty("message").GetString());
        string now = Applied(book, answer);
        Assert.Contains("\n  sort amount desc, kind  // by kind", now);
        Assert.DoesNotContain("where", now);
        // Written: the book's `sort` is other, so the look is let go, and the book's order is the one sorted in.
        await Typed(now);
        Assert.Equal(["c", "a", "b", "d"], await Ids("m"));

        // Sorted again by the column first there: it is not written twice.
        await Ask("soro/table/sort", new { uri, table = "m", column = 1, descending = false });
        Take(client.Previews);
        now = Applied(now, await Ask("soro/table/sortToBook", new { uri, table = "m" }));
        Assert.Contains("\n  sort kind, amount desc  // by kind", now);

        // A formula the book sorts by stays as it is written, not by the name of the column made for it (§11.405).
        await Typed(now.Replace("sort kind, amount desc", "sort amount * 2 desc"));
        await Ask("soro/table/sort", new { uri, table = "m", column = 1, descending = false });
        Take(client.Previews);
        Assert.Contains("\n  sort kind, amount * 2 desc  // by kind",
            Applied(now.Replace("sort kind, amount desc", "sort amount * 2 desc"), await Ask("soro/table/sortToBook", new { uri, table = "m" })));
        await Typed(now);

        // A table with no `sort`: one is written under its first line.
        await Ask("soro/table/sort", new { uri, table = "all", column = 0, descending = true });
        Take(client.Previews);
        now = Applied(now, await Ask("soro/table/sortToBook", new { uri, table = "all" }));
        Assert.StartsWith("table all\n  sort id desc\n  key id\n", now);
        await Typed(now);
        Assert.Equal(["d", "c", "b", "a"], await Ids("all"));
        rpc.Dispose();
    }

    // A cell typed in a table the reader has filtered and sorted: its rows stay where they were, as in the grid of a CSV
    // file, until the reader filters or sorts again, or the table has more or fewer rows (DESIGN.md §11.62).
    [Fact]
    public async Task Rows_typed_in_a_filtered_and_sorted_preview_stay_where_they_are_until_it_is_filtered_again()
    {
        const string book = """
            table m
              key id
              col kind
              col amount : 円
              - a, tool, 1200
              - b, server, 300
              - c, tool, 1500
              - d, travel, 50
            unit 円
            """;
        var (rpc, client, uri, _) = await Open(book);
        Take(client.Previews);
        async Task<JsonElement> Ask(string method, object more) => await rpc.InvokeWithParameterObjectAsync<JsonElement>(method, more);
        async Task<List<string>> Rows() => [.. (await Ask("soro/table/rows", new { uri, table = "m", from = 0, count = 20 }))
            .GetProperty("rows").EnumerateArray().Select(r => string.Join("|", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString())))];
        int version = 1;
        async Task Typed(string text)
        {
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = ++version }, contentChanges = new[] { new { text } } });
            Take(client.Previews);
        }

        await Ask("soro/table/filter", new { uri, table = "m", filters = new[] { new { column = 2, text = ">=300" } } });
        await Ask("soro/table/sort", new { uri, table = "m", column = 2, descending = true });
        Take(client.Previews);
        Assert.Equal(["c|tool|1,500 円", "a|tool|1,200 円", "b|server|300 円"], await Rows());

        // a is typed below the filter, then c below b: neither goes, nor moves. (What is typed is written as typed.)
        var set = await Ask("soro/table/set", new { uri, table = "m", row = 1, column = 2, value = "100" });
        Assert.True(set.GetProperty("ok").GetBoolean(), set.GetProperty("message").GetString());
        string now = book.Replace("- a, tool, 1200", "- a, tool, 100");
        await Typed(now);
        Assert.Equal(["c|tool|1,500 円", "a|tool|100 円", "b|server|300 円"], await Rows());
        Assert.True((await Ask("soro/table/set", new { uri, table = "m", row = 0, column = 2, value = "200" })).GetProperty("ok").GetBoolean());
        now = now.Replace("- c, tool, 1500", "- c, tool, 200");
        await Typed(now);
        Assert.Equal(["c|tool|200 円", "a|tool|100 円", "b|server|300 円"], await Rows());
        // The book typed in too: the rows are held, the cells are as calculated now.
        now = now.Replace("- b, server, 300", "- b, server, 400");
        await Typed(now);
        Assert.Equal(["c|tool|200 円", "a|tool|100 円", "b|server|400 円"], await Rows());

        // Sorted again: filtered and sorted as the cells are now.
        await Ask("soro/table/sort", new { uri, table = "m", column = 2, descending = true });
        Take(client.Previews);
        Assert.Equal(["b|server|400 円"], await Rows());

        // Held again; then a row more in the table: held by their places, the rows would be others, so it is filtered again.
        await Ask("soro/table/filter", new { uri, table = "m", filters = new[] { new { column = 2, text = ">=100" } } });
        Take(client.Previews);
        Assert.Equal(["b|server|400 円", "c|tool|200 円", "a|tool|100 円"], await Rows());
        Assert.True((await Ask("soro/table/set", new { uri, table = "m", row = 0, column = 2, value = "10" })).GetProperty("ok").GetBoolean());
        now = now.Replace("- b, server, 400", "- b, server, 10");
        await Typed(now);
        Assert.Equal(["b|server|10 円", "c|tool|200 円", "a|tool|100 円"], await Rows());
        await Typed(now.Replace("- d, travel, 50", "- d, travel, 50\n  - e, tool, 900"));
        Assert.Equal(["e|tool|900 円", "c|tool|200 円", "a|tool|100 円"], await Rows());
        rpc.Dispose();
    }
    // A block may have several `show` and `hide` lines: a column one of them names already is not offered on another
    // (shown and hidden, or shown twice, it would be said against itself). Those of another block do not count.
    [Fact]
    public async Task After_show_and_hide_the_columns_another_show_or_hide_of_the_block_names_are_not_offered()
    {
        // (Joined, not one literal: the blank the cursor stands after, at the end of a line, is kept.)
        string[] lines = ["table items from \"items.csv\"", "  key id", "  col price : 円", "  col twice = price * 2", "  hide note", "  show id, ", "  hide ", "  // show price",
            "view v from items", "  show "];
        var (rpc, _, uri, _) = await Open(string.Join("\n", lines));
        async Task<List<string>> At(string text)
        {
            int line = Array.IndexOf(lines, text);
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line, character = text.Length } });
            return answer.ValueKind != JsonValueKind.Array ? [] : [.. answer.EnumerateArray().OrderBy(i => i.GetProperty("data").GetString(), StringComparer.Ordinal).Select(i => i.GetProperty("label").GetString()!)];
        }
        // (`note` is hidden by the line above; `id`, on this line, as before. A line put out of the book by // says nothing.)
        Assert.Equal(["price", "twice"], await At("  show id, "));
        // (`hide` names the columns with no line of their own: price and twice have one, `hidden col`; id is shown, note hidden.)
        Assert.Equal([], await At("  hide "));
        // The view is another block: the table's lines do not count there.
        Assert.Equal(["id", "price", "note", "twice"], await At("  show "));
    }

    [Fact]
    public async Task What_can_be_written_at_the_cursor_is_offered()
    {
        // Each line ends where the cursor is asked about; the book is one being typed, with lines that say nothing yet.
        const string book = """
            table items from "items.csv"
              key id
              col price : 円
              col twice = price * 2
              co
              col 
              show id, pr
              show id, 

            pivot byNote from items
              ro
              rows 
              col 
              total 

            view v from items
              across 

            ta
            table other from 
            pivot p from 
            unit 円
            """;
        var (rpc, _, uri, _) = await Open(book);
        var lines = book.Replace("\r\n", "\n").Split('\n');
        // What is offered at the end of the n-th line that is this text: the labels, in their order.
        async Task<(List<string> Labels, JsonElement Items)> At(string text, int nth = 0)
        {
            int line = Enumerable.Range(0, lines.Length).Where(i => lines[i] == text).ElementAt(nth);
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line, character = text.Length } });
            if (answer.ValueKind != JsonValueKind.Array) return ([], answer);
            return ([.. answer.EnumerateArray().OrderBy(i => i.GetProperty("data").GetString(), StringComparer.Ordinal).Select(i => i.GetProperty("label").GetString()!)], answer);
        }

        // At the start of a line under a table: the words a line starts with there. `col` is put in with a blank after it,
        // and then asks for the list again: the columns come without another key.
        var (words, items) = await At("  co");
        Assert.Equal(["col", "hidden col", "subset", "marked subset", "others", "marked others", "key", "check", "warn", "total", "show", "hide", "where", "sort", "join", "left join", "full join", "stripes", "readonly", "exclude", "places", "sig", "mark", "top", "mask", "lines", "rest", "start", "find", "end", "level", "time", "written", "zone", "day", "filename", "format", "pattern", "widths", "each", "names", "range", "note", "about"], words);
        // (What a finding about a word that is none lists is the same: here, under a pivot, and at the margin.)
        static void AsTheFindingSays(string[] listed, List<string> offered) => Assert.Equal(listed.Order(StringComparer.Ordinal), offered.Order(StringComparer.Ordinal));
        AsTheFindingSays(BookParser.TableWords, words);
        AsTheFindingSays(BookParser.PivotWords, (await At("  ro")).Labels);
        AsTheFindingSays(BookParser.MarginWords, (await At("ta")).Labels);
        var col = items.EnumerateArray().Single(i => i.GetProperty("label").GetString() == "col");
        Assert.Equal("col ", col.GetProperty("insertText").GetString());
        Assert.Equal("editor.action.triggerSuggest", col.GetProperty("command").GetProperty("command").GetString());
        Assert.False(items.EnumerateArray().Single(i => i.GetProperty("label").GetString() == "note").TryGetProperty("command", out var none) && none.ValueKind != JsonValueKind.Null);

        // After `col `: the columns of the file that have no line of their own yet (price has; twice is calculated), then a new one to fill in.
        Assert.Equal(["id", "note", "name = …"], (await At("  col ")).Labels);
        // In a list: every column, without those the line names already.
        Assert.Equal(["price", "note", "twice"], (await At("  show id, pr")).Labels);
        Assert.Equal(["price", "note", "twice"], (await At("  show id, ")).Labels);
        // After the name and `:`, its type: the units the book uses first.
        Assert.StartsWith("円", string.Join(" ", (await At("  col price : 円")).Labels));

        // Under a pivot: its own words; `rows` takes columns of the table it is made from; its `col` names a new column.
        Assert.Equal(["rows", "across", "cell", "col", "hidden col", "subset", "others", "total", "where", "sort", "top", "mask", "places", "sig", "check", "warn", "show", "hide", "note", "about"], (await At("  ro")).Labels);
        Assert.Equal(["id", "price", "note", "twice"], (await At("  rows ")).Labels);
        Assert.Equal(["name = sum(price)", "name = sum(twice)", "name = count()"], (await At("  col ", 1)).Labels);
        // (Its `total` takes its own columns: it has none while its `rows` line names nothing, and nothing is offered.)
        Assert.Empty((await At("  total ")).Labels);
        Assert.Equal(["id", "price", "note", "twice"], (await At("  across ")).Labels);

        // At the margin: the words a block starts with. After `from `: the tables, and for a table the files beside the book.
        Assert.Equal(["table", "pivot", "pair", "compare", "fit", "view", "chart", "value", "unit", "check", "warn", "book", "page", "solve", "scenario", "test", "places", "sig", "use", "folder", "mark", "about"], (await At("ta")).Labels);
        // (Then the folders to go into, and the one above last: a file may lie under the book's folder or beside it.)
        Assert.Equal(["items.csv", "items", "byNote", "../"], (await At("table other from ")).Labels);
        Assert.Equal(["items", "byNote"], (await At("pivot p from ")).Labels);
        rpc.Dispose();
    }

    [Fact]
    public async Task After_a_comma_of_from_the_next_file_or_table_is_offered_without_those_the_line_names()
    {
        // (A table of several files, `from "a.csv", "b.csv"`: after the first nothing was offered. Seen by the user, 2026-12-26.
        // And a file chosen within a quote that nothing closed was left open, `from "items.csv`: the same day.)
        string[] lines = ["table items from \"items.csv\"", "pivot byNote from items", "  rows note",
            "table a from \"items.csv\",", "table b from \"items.csv\", ", "table c from \"items.csv\", \"", "table d from \"items.csv\", \"more.csv\", \"", "table e from \"items.csv\" as i, ",
            "table f from items, ", "table g from items,", "table h from \"items.csv\", \"\"", "table i from \"\" // the first", "table j from \"sub/de", "table k from \"../", "use \"sub/", "use \"../"];
        var (rpc, _, uri, csv) = await Open(string.Join("\n", lines));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(csv)!, "more.csv"), "id\n1\n");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(csv)!, "other.log"), "x\n");
        async Task<List<string>> At(string text, int character = -1)
        {
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = Array.IndexOf(lines, text), character = character < 0 ? text.Length : character } });
            return answer.ValueKind != JsonValueKind.Array ? [] : [.. answer.EnumerateArray().OrderBy(i => i.GetProperty("data").GetString(), StringComparer.Ordinal).Select(i => i.GetProperty("label").GetString() + " -> " + i.GetProperty("insertText").GetString())];
        }
        // After a file: the other files (no table), each put in with its quotes; right after the comma, with a blank before it.
        Assert.Equal(["more.csv ->  \"more.csv\"", "other.log ->  \"other.log\"", "../ ->  \"../"], await At(lines[3]));
        Assert.Equal(["more.csv -> \"more.csv\"", "other.log -> \"other.log\"", "../ -> \"../"], await At(lines[4]));
        // Within a quote that nothing closes after the cursor: the file's name closes it (a folder's does not: its files
        // come next). A file named before is offered no more.
        Assert.Equal(["more.csv -> more.csv\"", "other.log -> other.log\"", "../ -> ../"], await At(lines[5]));
        Assert.Equal(["other.log -> other.log\"", "../ -> ../"], await At(lines[6]));
        // Within a quote that is closed after the cursor, as the editor closes one typed: the name alone. (The first
        // file too, with words after the quote.)
        Assert.Equal(["more.csv -> more.csv", "other.log -> other.log", "../ -> ../"], await At(lines[10], lines[10].Length - 1));
        Assert.Equal(["items.csv -> items.csv", "more.csv -> more.csv", "other.log -> other.log", "../ -> ../"], await At(lines[11], "table i from \"".Length));
        Assert.Equal(["more.csv -> \"more.csv\"", "other.log -> \"other.log\"", "../ -> \"../"], await At(lines[7]));
        // The folder above, after a folder gone into: the folder is taken away, with what is typed after it (`"sub/de`
        // is `"`), where `../` put after it left `"sub/../`. It is found by the folder and `../`. After `../` it is
        // `../` more, as after nothing. (After `use "` alike.)
        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(csv)!, "sub", "deep"));
        async Task<string> Up(string text, string label = "../")
        {
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = Array.IndexOf(lines, text), character = text.Length } });
            var up = answer.EnumerateArray().Single(i => i.GetProperty("label").GetString() == label);
            if (!up.TryGetProperty("textEdit", out var edit) || edit.ValueKind != JsonValueKind.Object) return "puts in " + up.GetProperty("insertText").GetString();
            var range = edit.GetProperty("range");
            return $"takes away {text[range.GetProperty("start").GetProperty("character").GetInt32()..range.GetProperty("end").GetProperty("character").GetInt32()]} for '{edit.GetProperty("newText").GetString()}', found by {up.GetProperty("filterText").GetString()}";
        }
        // (An item that takes the place of nothing more says no `textEdit` at all: one written as null fails VS Code's
        // client, and nothing of the list is shown.)
        foreach (var text in new[] { lines[3], lines[12] })
        {
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = Array.IndexOf(lines, text), character = text.Length } });
            Assert.DoesNotContain(answer.EnumerateArray(), i => i.TryGetProperty("textEdit", out var edit) && edit.ValueKind == JsonValueKind.Null);
        }
        Assert.Equal("takes away sub/de for '', found by sub/../", await Up(lines[12]));
        Assert.Equal("puts in ../", await Up(lines[13]));
        Assert.Equal("takes away sub/ for '', found by sub/../", await Up(lines[14]));
        Assert.Equal("puts in ../", await Up(lines[5]));
        // The folder the path has just come out of, the book's own after `"../`: chosen, the `../` is taken away, and
        // the path is empty again, where it was `"../NAME/`. Another folder there is gone into.
        string here = Path.GetFileName(Path.GetDirectoryName(csv)!);
        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(csv)!, "..", here + "-beside"));
        Assert.Equal($"takes away ../ for '', found by ../{here}/", await Up(lines[13], here + "/"));
        Assert.Equal($"puts in {here}-beside/", await Up(lines[13], here + "-beside/"));
        Assert.Equal("puts in deep/", await Up(lines[14], "deep/"));
        Assert.Equal($"takes away ../ for '', found by ../{here}/", await Up(lines[15], here + "/"));
        // After a table: the other tables (no file), not the one the line makes.
        Assert.Equal(["byNote -> byNote"], await At(lines[8]));
        Assert.Equal(["byNote ->  byNote"], await At(lines[9]));
        rpc.Dispose();
    }

    [Fact]
    public async Task While_a_file_is_saved_other_messages_are_answered_and_what_is_asked_of_the_file_waits_its_turn()
    {
        // (A review of 0.2.0: a large file was saved where the messages are read, and every message waited for it, a
        // book typed in, the server told to end. DESIGN.md §11.181.)
        var dir = TestDirs.New();
        string big = Path.Combine(dir, "big.csv"), small = Path.Combine(dir, "small.csv");
        using (var writer = new StreamWriter(big))
        {
            writer.Write("id,name,note\n");
            for (int i = 0; i < 900_000; i++) writer.Write($"{i},name {i},some words that make the line a little longer {i}\n");
        }
        File.WriteAllText(small, "a,b\n1,2\n");
        string uri = UriOf(big), other = UriOf(small);
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new StoreClient(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/open", new { uri });
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/open", new { uri = other });
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/set", new { uri, row = 0, column = 1, value = "before" });

        // Saved; then, at once, a cell of the same file typed and another file asked for its rows.
        var saving = rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/save", new { uri });
        var typed = rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/set", new { uri, row = 1, column = 1, value = "after" });
        var elsewhere = rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/rows", new { uri = other, from = 0, count = 1 });
        // The other file is answered while the save goes on.
        Assert.Same(elsewhere, await Task.WhenAny(saving, elsewhere).WaitAsync(TimeSpan.FromSeconds(60)));
        Assert.Equal("1", (await elsewhere).GetProperty("rows")[0].GetProperty("cells")[0].GetString());
        Assert.True((await saving.WaitAsync(TimeSpan.FromSeconds(60))).GetProperty("ok").GetBoolean());
        Assert.True((await typed.WaitAsync(TimeSpan.FromSeconds(60))).GetProperty("ok").GetBoolean());
        // What was typed after the save was asked for is not in the file: it waited its turn, and is in the grid, unsaved.
        var saved = File.ReadLines(big).Take(3).ToList();
        Assert.Equal("0,before,some words that make the line a little longer 0", saved[1]);
        Assert.Equal("1,name 1,some words that make the line a little longer 1", saved[2]);
        var rows = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/rows", new { uri, from = 0, count = 2 })).GetProperty("rows");
        Assert.Equal("after", rows[1].GetProperty("cells")[1].GetString());
        rpc.Dispose();
    }

    [Fact]
    public async Task While_a_book_is_exported_other_messages_are_answered_and_what_asks_for_the_book_waits()
    {
        // (A review of 0.2.0: a book was written out where the messages are read. Now away from there, and the book
        // read by one at a time: what asks for it meanwhile is answered when the export is done. DESIGN.md §11.183.)
        // (The export is held where it begins: once it is let go, its answer and the one that waited for it are sent side
        // by side, and which comes first says nothing. The CI of 2026-12-24.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "big.csv"), "id,price\n" + string.Concat(Enumerable.Range(0, 1000).Select(i => $"{i},{i % 97}\n")));
        File.WriteAllText(Path.Combine(dir, "small.csv"), "id,price\na,1\n");
        string uri = UriOf(Path.Combine(dir, "big.soro")), other = UriOf(Path.Combine(dir, "small.soro"));
        var (rpc, _) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = "table big from \"big.csv\"\n  col twice = price * 2\n" } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = other, languageId = "soro", version = 1, text = "table small from \"small.csv\"\n" } });
        async Task<int> Rows(string of, string table) => (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri = of, table, from = 0, count = 1 }).WaitAsync(TimeSpan.FromSeconds(60))).GetProperty("total").GetInt32();
        Assert.Equal(1000, await Rows(uri, "big"));
        Assert.Equal(1, await Rows(other, "small"));

        using var begun = new ManualResetEventSlim();
        using var hold = new ManualResetEventSlim();
        Server.BeforeReadingWhole = () => { begun.Set(); hold.Wait(TimeSpan.FromSeconds(60)); };
        try
        {
            var exporting = rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/export", new { uri });
            Assert.True(begun.Wait(TimeSpan.FromSeconds(30)), "the export did not begin");
            var same = Rows(uri, "big");
            // The other book is answered while the export goes on; the book being written out, when it is done.
            Assert.Equal(1, await Rows(other, "small"));
            await Task.Delay(100);
            Assert.False(exporting.IsCompleted, "the export was done before it was let go");
            Assert.False(same.IsCompleted, "the rows of the book were answered before its export was done");
            hold.Set();
            var written = await exporting.WaitAsync(TimeSpan.FromSeconds(60));
            Assert.True(File.Exists(written.GetProperty("path").GetString()!), written.GetRawText());
            Assert.Equal(1000, await same);
        }
        finally { Server.BeforeReadingWhole = null; hold.Set(); }
        rpc.Dispose();
    }

    [Fact]
    public async Task What_changes_a_book_while_it_is_written_out_waits_its_turn_and_holds_no_other_message_up()
    {
        // (It waited where the messages are read, for as long as the export took, and every message after it with it:
        // another book, a file's grid, the server told to end. Code review of 0.3.1, G; DESIGN.md §11.268.)
        var (rpc, client, uri, _) = await Open();
        Take(client.Previews);
        using var begun = new ManualResetEventSlim();
        using var hold = new ManualResetEventSlim();
        Server.BeforeReadingWhole = () => { begun.Set(); hold.Wait(TimeSpan.FromSeconds(60)); };
        try
        {
            var exporting = rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/exportTab", new { uri, tab = "items" });
            Assert.True(begun.Wait(TimeSpan.FromSeconds(30)), "the export did not begin");
            await Task.Delay(100);
            // Two sorts of the table, asked while it is written out: neither is done yet, and the server answers
            // what is no matter of this book.
            var first = rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/sort", new { uri, table = "items", column = 1 });
            var second = rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/sort", new { uri, table = "items", column = 0, descending = true });
            await rpc.InvokeAsync<object?>("shutdown").WaitAsync(TimeSpan.FromSeconds(20));
            Assert.False(exporting.IsCompleted, "the export was done before it was let go");
            Assert.False(first.IsCompleted || second.IsCompleted, "the table was sorted while the book was being written out");
            hold.Set();
            Assert.True(File.Exists((await exporting.WaitAsync(TimeSpan.FromSeconds(60))).GetProperty("path").GetString()!));
            Assert.True((await first.WaitAsync(TimeSpan.FromSeconds(60))).GetProperty("ok").GetBoolean());
            Assert.True((await second.WaitAsync(TimeSpan.FromSeconds(60))).GetProperty("ok").GetBoolean());
            // In the order they were asked: the table stands as the second sort left it.
            Assert.Equal("b", (await Row(rpc, uri, 0)).GetProperty("cells")[0].GetString());
        }
        finally { Server.BeforeReadingWhole = null; hold.Set(); }
        rpc.Dispose();
    }

    [Fact]
    public async Task The_tab_a_preview_shows_is_written_a_table_as_csv_and_a_page_as_markdown()
    {
        var (rpc, _, uri, csv) = await Open(Book + "\n\npage 報告\n  上限は {{ limit }}。\n\nchart 値段 from items\n  kind bar\n  y price\n\npage 絵\n  {{ 値段 }}\n");
        async Task<JsonElement> Export(string? tab) => await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/exportTab", new { uri, tab });
        // The tabs to choose from: the tables, then the pages.
        Assert.Equal(["items", "報告", "絵"], (await Export(null)).GetProperty("tabs").EnumerateArray().Select(t => t.GetString()));
        var table = (await Export("items")).GetProperty("path").GetString()!;
        Assert.Equal(Path.Combine(Path.GetDirectoryName(csv)!, "book-items.csv"), table, ignoreCase: true);
        Assert.StartsWith("id,price,note,twice\r\na,100,", File.ReadAllText(table).TrimStart('﻿'));
        // A page: Markdown, what it quotes put in; no mark at its head.
        var page = (await Export("報告")).GetProperty("path").GetString()!;
        Assert.EndsWith("book-報告.md", page);
        Assert.Equal("上限は 250 円。\n", File.ReadAllText(page));
        Assert.NotEqual(0xEF, File.ReadAllBytes(page)[0]);
        Assert.Contains("no table, view or page", (await Export("無い")).GetProperty("error").GetString());
        // A page that quotes a chart: the chart as a picture beside it, shown over its numbers (DESIGN.md §11.179).
        var drawn = await Export("絵");
        var pictures = drawn.GetProperty("pictures").EnumerateArray().Select(f => f.GetString()!).ToList();
        Assert.Equal(["値段.png", "値段.svg"], pictures.Select(Path.GetFileName));
        Assert.All(pictures, f => Assert.True(new FileInfo(f).Length > 200, f));
        Assert.StartsWith("![値段](book-絵.files/値段.png)\n\n| id | price |", File.ReadAllText(drawn.GetProperty("path").GetString()!));
        // `as`: a page as one HTML file beside the book, its chart drawn in it (DESIGN.md §11.204).
        var html = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/exportTab", new { uri, tab = "絵", @as = "html" });
        Assert.True(html.TryGetProperty("path", out var htmlPath), html.ToString());
        Assert.EndsWith("book-絵.html", htmlPath.GetString());
        Assert.Contains("<figure role=\"img\" aria-label=\"値段\"><svg", File.ReadAllText(htmlPath.GetString()!));
        rpc.Dispose();
    }

    [Fact]
    public async Task A_csv_file_is_written_as_a_workbook_of_one_sheet()
    {
        var (rpc, _, _, csv) = await Open();
        static string Part(string xlsx, string name)
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(xlsx);
            using var reader = new StreamReader(zip.GetEntry(name)!.Open());
            return reader.ReadToEnd();
        }
        async Task<JsonElement> Export(string file) => await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/exportCsv", new { uri = UriOf(file) });

        // Beside the file, under its name; the sheet is named after the file, and a number is a number.
        var done = await Export(csv);
        var path = done.GetProperty("path").GetString()!;
        Assert.Equal(Path.ChangeExtension(csv, ".xlsx"), path, ignoreCase: true);
        Assert.Contains("name=\"items\"", Part(path, "xl/workbook.xml"));
        var sheet = Part(path, "xl/worksheets/sheet1.xml");
        Assert.Contains("<v>100</v>", sheet);
        Assert.Contains("<v>200</v>", sheet);

        // A file whose name is no name of a table: the sheet is `data`.
        var other = Path.Combine(Path.GetDirectoryName(csv)!, "2027 sales.csv");
        File.WriteAllText(other, "a,b\n1,x\n");
        Assert.Contains("name=\"data\"", Part((await Export(other)).GetProperty("path").GetString()!, "xl/workbook.xml"));

        // What cannot be written is said: a file that is not there; one whose columns share a name.
        Assert.Contains("not on the disk", (await Export(Path.Combine(Path.GetDirectoryName(csv)!, "none.csv"))).GetProperty("error").GetString());
        var twice = Path.Combine(Path.GetDirectoryName(csv)!, "twice.csv");
        File.WriteAllText(twice, "a,a\n1,2\n");
        Assert.True((await Export(twice)).TryGetProperty("error", out var why) && why.GetString()!.Length > 0);
        rpc.Dispose();
    }

    [Fact]
    public async Task After_a_columns_name_the_sign_is_offered_and_after_the_sign_what_a_formula_is_made_of()
    {
        const string book = """
            value limit = 250円
            table items from "items.csv"
              key id
              col price : 円
              col twice = price * 2
              col price 
              col more 
              col more = 
              col more = price * 
              col more = round(
              col more = items.
              col more = count(where price > this.
              col more = price.
              col more = price : 
              col note : 

            pivot byNote from items
              rows note
              col total 
              col total = 
              col share = total / 

            check 
            warn 
            value x = 
            unit 円
            """;
        var (rpc, _, uri, _) = await Open(book);
        var lines = book.Replace("\r\n", "\n").Split('\n');
        async Task<List<(string Label, string Insert, bool Again)>> At(string text, int nth = 0)
        {
            int line = Enumerable.Range(0, lines.Length).Where(i => lines[i] == text).ElementAt(nth);
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line, character = text.Length } });
            if (answer.ValueKind != JsonValueKind.Array) return [];
            return [.. answer.EnumerateArray().OrderBy(i => i.GetProperty("data").GetString()).Select(i => (i.GetProperty("label").GetString()!, i.GetProperty("insertText").GetString()!,
                i.TryGetProperty("command", out var c) && c.ValueKind == JsonValueKind.Object))];
        }
        static string Labels(IEnumerable<(string Label, string Insert, bool Again)> items) => string.Join(" ", items.Select(i => i.Label));

        // After the name: `=` or `:`, each put in with a blank and opening the list after it. A column the file has gets a
        // type first; a name that is new can only be a formula, so `=` comes first.
        Assert.Equal([(":", ": ", true)], await At("  col price "));      // (a column the file has cannot be a formula too)
        Assert.Equal([("=", "= ", true), (":", ": ", true)], await At("  col more "));
        // In a pivot a column is always a formula.
        Assert.Equal([("=", "= ", true)], await At("  col total "));

        // After `=` in a table: its columns first (a formula is of the row), then what is called, the values, the other tables.
        var table = await At("  col more = ");
        Assert.StartsWith("id price note twice if round floor ceil abs workday workdays isWorkday mod sqrt pi exp ln log10 text number int timespan date datetime len trim lower upper left right mid replace match matchAll matchCount find leftOf rightOf leftOfLast rightOfLast bracket rowOf above hex shape level exception exceptionType secret firstLine body sum count avg", Labels(table));
        // (Last, `this`: the row that asks, where an aggregate reads other rows.)
        // (Then the words of the grammar a formula may begin with, `not`; last, `this`.)
        Assert.EndsWith("limit byNote not around this", Labels(table));
        Assert.Contains(("this", "this.", true), table);
        // What is called is put in with its bracket, and the list opens again inside it; a table with its point.
        Assert.Contains(("round", "round(", true), table);
        Assert.Contains(("byNote", "byNote.", true), table);
        // The same after an operator and inside a bracket; after `table.`, that table's columns.
        Assert.StartsWith("id price note twice if", Labels(await At("  col more = price * ")));
        Assert.StartsWith("id price note twice if", Labels(await At("  col more = round(")));
        Assert.Equal("id price note twice", Labels(await At("  col more = items.")));
        // After `this.`: the columns of the table the line is in, whose row asks.
        Assert.StartsWith("id price note twice", Labels(await At("  col more = count(where price > this.")));
        // After a column and a point: nothing for a column that is no date.
        Assert.Empty(await At("  col more = price."));

        // After `=` in a pivot: what adds rows up first, then the pivot's own columns (calculated with by name), then the table's.
        var pivot = await At("  col total = ");
        Assert.StartsWith("sum count avg max min median only product countNumbers countDistinct list listDistinct stdev stdevp var varp cumsum prev next changed runs runStart runEnd rank percentile note id price twice more if round", Labels(pivot));
        Assert.StartsWith("sum count avg", Labels(await At("  col share = total / ")));

        // After `:`: the units the book uses, the types, and the tables a column can name a row of.
        // (Last, a few of the units Soro knows without a line: another is said at the margin first, and is then the first here.)
        Assert.Equal("円 int number % date datetime datetime unixms datetime unix timespan yearMonth text bool level kg m s ms L", Labels(await At("  col note : ")));
        Assert.StartsWith("円 int number % date datetime datetime unixms datetime unix timespan yearMonth text bool level", Labels(await At("  col more = price : ")));

        // At the margin: a check and a value are formulas too (of no table: what is called, the values, the tables).
        Assert.StartsWith("if round floor ceil abs workday workdays isWorkday mod sqrt pi exp ln log10 text number int timespan date datetime len trim lower upper left right mid replace match matchAll matchCount find leftOf rightOf leftOfLast rightOfLast bracket rowOf above hex shape level exception exceptionType secret firstLine body sum", Labels(await At("check ")));
        Assert.EndsWith("limit items byNote not around", Labels(await At("check ")));
        Assert.Equal(Labels(await At("check ")), Labels(await At("warn ")));
        Assert.StartsWith("if round", Labels(await At("value x = ")));
        rpc.Dispose();
    }

    [Fact]
    public async Task After_a_date_and_a_point_its_parts_are_offered()
    {
        const string book = """
            table items from "items.csv"
              col day = 2027-01-05
              col cut = day.yearMonth
              col a = day.
              col b = cut.
              col c = price.
            """;
        var (rpc, _, uri, _) = await Open(book);
        var lines = book.Replace("\r\n", "\n").Split('\n');
        async Task<string> At(string text)
        {
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = Array.IndexOf(lines, text), character = text.Length } });
            return answer.ValueKind != JsonValueKind.Array ? "" : string.Join(" ", answer.EnumerateArray().OrderBy(i => i.GetProperty("data").GetString()).Select(i => i.GetProperty("label").GetString()));
        }
        Assert.Equal("yearMonth year month day week weekday", await At("  col a = day."));
        Assert.Equal("year month", await At("  col b = cut."));
        Assert.Equal("", await At("  col c = price."));
        rpc.Dispose();
    }

    [Fact]
    public async Task What_a_place_takes_is_offered_with_what_it_is_like()
    {
        const string book = """
            table items from "items.csv"
              key id
              col price : 円
              col twice = price * 2
              col 

            table some from items
              where note = 
              where note = "
              where note = "pl
              where price = 
              sort price 
              sort price desc, 
              col r = round(price, 

            pivot byNote from items
              rows note
              across id
              cell sum(price)
              col 
              col t
              total 

            table more 
            unit 円
            """;
        var (rpc, _, uri, _) = await Open(book);
        var lines = book.Replace("\r\n", "\n").Split('\n');
        async Task<List<JsonElement>> At(string text, int nth = 0)
        {
            int line = Enumerable.Range(0, lines.Length).Where(i => lines[i] == text).ElementAt(nth);
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line, character = text.Length } });
            return answer.ValueKind != JsonValueKind.Array ? [] : [.. answer.EnumerateArray().OrderBy(i => i.GetProperty("data").GetString(), StringComparer.Ordinal)];
        }
        static string Labels(IEnumerable<JsonElement> items) => string.Join(" | ", items.Select(i => i.GetProperty("label").GetString()));
        static string Inserts(IEnumerable<JsonElement> items) => string.Join(" | ", items.Select(i => i.GetProperty("insertText").GetString()));

        // After `col ` in a table: the file's columns that have no line yet, each with what it holds, then a new column to fill in.
        var cols = await At("  col ");
        Assert.Equal("id | note | name = …", Labels(cols));
        Assert.Equal("text, e.g. x, y", cols[1].GetProperty("detail").GetString());
        Assert.Equal(("${1:name} = $0", 2), (cols[2].GetProperty("insertText").GetString(), cols[2].GetProperty("insertTextFormat").GetInt32()));
        // In a pivot a column is a new name and a formula over the rows: the sums of the table's amounts, and the count.
        Assert.Equal("${1:name} = sum(price) | ${1:name} = sum(twice) | ${1:name} = count()", Inserts(await At("  col ", 1)));
        // Once a name is being typed, it is the name that is typed.
        Assert.Empty(await At("  col t"));

        // After a column of texts and `=`: the texts it holds, in their quotes, before what a formula is made of.
        var values = await At("  where note = ");
        Assert.StartsWith("\"x, y\" | \"plain\" | id | price", Labels(values));
        // Inside the quotes: the text, and the quote that closes it. Nothing else.
        Assert.Equal("x, y\" | plain\"", Inserts(await At("  where note = \"")));
        Assert.Equal("x, y | plain", Labels(await At("  where note = \"pl")));
        // A column of numbers has too many values to list.
        Assert.StartsWith("id | price", Labels(await At("  where price = ")));
        // A column of the formula says what it holds.
        Assert.Equal("円, e.g. 100 円", values.Single(i => i.GetProperty("label").GetString() == "price").GetProperty("detail").GetString());

        // After the column to sort by: the other way. After the comma, the next column.
        Assert.Equal("desc", Labels(await At("  sort price ")));
        Assert.StartsWith("id | note", Labels(await At("  sort price desc, ")));
        // `total` of a pivot with cells: the cells too, and not the columns the values made.
        Assert.Equal("cell", Labels(await At("  total ")));     // (nor the columns its rows are made of: they are names)
        // After the name of a block: `from`, and then what it can be made from.
        Assert.Equal("from ", Inserts(await At("table more ")));

        // Inside the brackets of what is called: what it is given, the one being written marked.
        int at = Array.IndexOf(lines, "  col r = round(price, ");
        var help = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/signatureHelp", new { textDocument = new { uri }, position = new { line = at, character = lines[at].Length } });
        Assert.Equal(("round(number, digits or step)", 1), (help.GetProperty("signatures")[0].GetProperty("label").GetString(), help.GetProperty("activeParameter").GetInt32()));
        Assert.Equal("digits or step", help.GetProperty("signatures")[0].GetProperty("parameters")[1].GetProperty("label").GetString());
        // Outside them: nothing.
        var none = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/signatureHelp", new { textDocument = new { uri }, position = new { line = at, character = 10 } });
        Assert.Equal(JsonValueKind.Null, none.ValueKind);
        rpc.Dispose();
    }

    [Fact]
    public async Task On_a_line_that_joins_the_tables_and_the_columns_to_join_on_are_offered()
    {
        string[] lines =
        [
            "table items from \"items.csv\"",
            "table sizes",
            "  key id",
            "  col size",
            "  - a, big",
            "table both from items",
            "  join ",
            "  left ",
            "  join sizes ",
            "  join sizes as s ",
            "  join sizes on ",
            "  join sizes on price = ",
            "  join sizes as s on id",
            "  col x = s.",
        ];
        var (rpc, _, uri, _) = await Open(string.Join("\n", lines));
        async Task<string> At(string text)
        {
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = Array.IndexOf(lines, text), character = text.Length } });
            return answer.ValueKind != JsonValueKind.Array ? "" : string.Join(" ", answer.EnumerateArray().OrderBy(i => i.GetProperty("data").GetString(), StringComparer.Ordinal).Select(i => i.GetProperty("insertText").GetString()!.Trim()));
        }
        // The table to join (not this one); after `left`, the word that follows.
        Assert.Equal("items sizes", await At("  join "));
        Assert.Equal("join", await At("  left "));
        // After the table: `on`, or another name for it; after the name, `on`.
        Assert.Equal("on as", await At("  join sizes "));
        Assert.Equal("on", await At("  join sizes as s "));
        // After `on`: the columns of the table this one is made from, those both have first; after `=`, the joined table's.
        Assert.Equal("id price note", await At("  join sizes on "));
        Assert.Equal("id size", await At("  join sizes on price = "));
        // In a formula, the name a table was joined under gives its columns.
        Assert.Equal("id size", await At("  col x = s."));

        // The preview shows the joined table as any table: its rows, and a cell where its own table keeps it.
        var shown = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "both", from = 0, count = 5 });
        // (The lines above join `sizes` several times over: its columns come once for each name it is joined by, and one
        // joined by a name a second time, `as s on id`, joins nothing: both rows of the file, not the one it would keep.)
        Assert.StartsWith("a|100|x, y|a|big|", string.Join("|", shown.GetProperty("rows")[0].GetProperty("cells").EnumerateArray().Select(c => c.GetString())));
        Assert.Equal(2, shown.GetProperty("total").GetInt32());
        var place = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/locate", new { uri, table = "both", row = 0, column = 4 });
        Assert.Equal((uri, 4), (place.GetProperty("uri").GetString(), place.GetProperty("line").GetInt32()));
        rpc.Dispose();
    }

    [Fact]
    public async Task A_cell_is_found_where_it_is_written()
    {
        var (rpc, client, uri, csv) = await Open();
        Take(client.Previews);

        async Task<JsonElement> Locate(int row, string column) =>
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/locate", new { uri, table = "items", row, column });
        static (int, int, int) Span(JsonElement p) => (p.GetProperty("line").GetInt32(), p.GetProperty("start").GetInt32(), p.GetProperty("end").GetInt32());

        // A cell of the data: its field in the CSV file, quotes and all.
        var price = await Locate(1, "price");
        Assert.Equal(csv, Server.PathOf(price.GetProperty("uri").GetString()!), ignoreCase: true);
        Assert.Equal((2, 2, 5), Span(price));
        Assert.Equal((1, 6, 12), Span(await Locate(0, "note")));

        // A calculated cell: the line of the book with its formula.
        var twice = await Locate(1, "twice");
        Assert.Equal(uri, twice.GetProperty("uri").GetString());
        Assert.Equal((4, 2, 23), Span(twice));
    }

    [Fact]
    public void A_field_is_found_on_its_line_past_the_commas_inside_quotes()
    {
        const string line = "a,\"x, y\",,last";
        Assert.Equal((0, 1), Csv.FieldSpan(line, 0));
        Assert.Equal((2, 8), Csv.FieldSpan(line, 1));
        Assert.Equal((9, 9), Csv.FieldSpan(line, 2));
        Assert.Equal((10, 14), Csv.FieldSpan(line, 3));
        Assert.Equal((14, 14), Csv.FieldSpan(line, 7));
    }

    [Fact]
    public async Task What_is_wrong_in_a_csv_file_is_shown_on_its_cells()
    {
        var (rpc, client, _, csv) = await Open();
        Take(client.Previews);
        var csvUri = UriOf(csv);
        // A price that is not a number, and a row with a field too many.
        const string text = "id,price,note\na,100,x\nb,abc,y\nc,5,z,extra\n";
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = csvUri, languageId = "csv", version = 1, text } });

        // (What the file alone shows may be sent before what the book finds in it: the one that has both is waited for.
        // On a slow machine the first held SR150 alone, and the test failed there: the CI's Linux, 2026-12-16.)
        JsonElement found = default;
        for (int i = 0; i < 10 && !(found.ValueKind != JsonValueKind.Undefined && found.GetProperty("diagnostics").EnumerateArray().Any(x => x.GetProperty("code").GetString() == "SR320")); i++)
        {
            var d = Take(client.Diagnostics);
            if (d.GetProperty("uri").GetString() == csvUri) found = d;
        }
        var all = found.GetProperty("diagnostics").EnumerateArray().ToList();
        static (int, int, int) Span(JsonElement d) => (d.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32(),
            d.GetProperty("range").GetProperty("start").GetProperty("character").GetInt32(), d.GetProperty("range").GetProperty("end").GetProperty("character").GetInt32());

        var wide = all.Single(d => d.GetProperty("code").GetString() == "SR150");
        Assert.Equal((3, 5, 11), Span(wide));                                // ",extra": the comma and the field too many
        Assert.Contains("4 fields, but the header names 3 columns", wide.GetProperty("message").GetString());

        var cell = all.Single(d => d.GetProperty("code").GetString() == "SR320");
        Assert.Equal((2, 2, 5), Span(cell));                                 // "abc", on its own line
        Assert.Contains("'abc' is not a number", cell.GetProperty("message").GetString());
        Assert.Contains("book.soro: items.price", cell.GetProperty("message").GetString());
    }

    // ---- a large CSV file, shown from its start while the rest is read ----

    sealed class StoreClient
    {
        public BlockingCollection<JsonElement> Read { get; } = [];

        [JsonRpcMethod("soro/store/reading")]
        public void Reading(JsonElement p) { }

        [JsonRpcMethod("soro/store/read")]
        public void WasRead(JsonElement p) => Read.Add(p.Clone());
    }

    // Ctrl and ↑ or ↓ in a grid go as a spreadsheet's do: to the end of the run of cells with something in them, or to
    // the next one with something in it. The extension asks where, as the rows may not be in the grid (DESIGN.md §11.66).
    [Fact]
    public async Task The_rows_of_a_file_of_JSON_are_shown_and_gone_to_at_the_lines_the_text_editor_has_them()
    {
        // (The grid reads the CSV made of the rows, whose first line is the keys: a row was shown one line below its own.)
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "api.jsonl");
        File.WriteAllText(path, "{\"level\":\"info\",\"ms\":12}\n{\"level\":\"warn\",\"ms\":2100}\n{\"level\":\"error\",\"ms\":5006}\n");
        var uri = UriOf(path);
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new StoreClient(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/open", new { uri });
        var rows = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/rows", new { uri, from = 0, count = 3 })).GetProperty("rows");
        Assert.Equal([1, 2, 3], rows.EnumerateArray().Select(r => r.GetProperty("line").GetInt32()));
        Assert.Equal("error", rows[2].GetProperty("cells")[0].GetString());
        // Ctrl+G 3 (the line from 0, as the extension asks): the third row, the error. Line 1 is a row, not a header.
        async Task<JsonElement> At(int line) => await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/rowAt", new { uri, line });
        Assert.Equal(2, (await At(2)).GetProperty("row").GetInt32());
        Assert.Equal(0, (await At(0)).GetProperty("row").GetInt32());
        Assert.False((await At(0)).GetProperty("header").GetBoolean());
        Assert.Equal(-1, (await At(3)).GetProperty("row").GetInt32());
        // The error's row bookmarked from the grid, which says its line 3: the book is told `mark at "api.jsonl:3"`.
        var bookUri = UriOf(Path.Combine(dir, "api.soro"));
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = bookUri, languageId = "soro", version = 1, text = "table api from \"api.jsonl\"\n" } });
        JsonElement marked = default;
        for (int tries = 0; tries < 100; tries++)
        {
            marked = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/mark", new { uri, line = 3, book = bookUri });
            if (marked.GetProperty("ok").GetBoolean()) break;
            await Task.Delay(50);       // (the book is being calculated: until it is, no book reads the file)
        }
        Assert.Contains("mark at \\u0022api.jsonl:3\\u0022", marked.GetRawText());
        rpc.Dispose();
    }

    [Fact]
    public async Task Ctrl_and_an_arrow_go_down_a_column_as_a_spreadsheet_goes()
    {
        // A CSV file of 10,000 rows: its note in the rows 0-4,999 and 8,000 alone.
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "gaps.csv");
        var text = new System.Text.StringBuilder("id,note\n");
        for (int i = 0; i < 10_000; i++) text.Append($"{i},{(i < 5000 || i == 8000 ? "n" + i : "")}\n");
        File.WriteAllText(path, text.ToString(), new System.Text.UTF8Encoding(false));
        var uri = UriOf(path);
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new StoreClient(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/open", new { uri });
        async Task<int> Edge(int row, int step, int column = 1) =>
            (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/edge", new { uri, row, column, step })).GetProperty("row").GetInt32();
        Assert.Equal(4999, await Edge(10, 1));
        Assert.Equal(8000, await Edge(4999, 1));
        Assert.Equal(9999, await Edge(8000, 1));
        Assert.Equal(8000, await Edge(9999, -1));
        Assert.Equal(4999, await Edge(8000, -1));
        Assert.Equal(0, await Edge(4999, -1));
        Assert.Equal(9999, await Edge(0, 1, column: 0));      // a column full to the end
        // Filtered, the rows shown are those gone along.
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/filter", new { uri, filters = new[] { new { column = 0, text = ">=4990" } } });
        Assert.Equal(9, await Edge(0, 1));                     // 4,990-4,999 are the rows 0-9 shown, then 8,000 is the row 3,010
        Assert.Equal(3010, await Edge(9, 1));
        // The row selected (the fourth shown) is said where it is shown when every row is; and not, when it is let out.
        async Task<int?> At(string text, int row) =>
            (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/filter", new { uri, filters = text == "" ? [] : new[] { new { column = 0, text } }, row })).TryGetProperty("at", out var at) && at.ValueKind == JsonValueKind.Number ? at.GetInt32() : null;
        int all = (await At("", 3))!.Value;
        Assert.Equal(3, await At(">=4990", all));
        Assert.Null(await At("<10", 3));
        rpc.Dispose();

        // A table of the book, as it is shown: sorted in the preview, its cells in that order.
        const string book = """
            table t
              key id
              col note
              - a, x
              - b, x
              - c,
              - d, x
              - e,
            """;
        var (brpc, client, buri, _) = await Open(book);
        Take(client.Previews);
        async Task<int> BookEdge(int row, int step) =>
            (await brpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/edge", new { uri = buri, table = "t", row, column = 1, step })).GetProperty("row").GetInt32();
        Assert.Equal(1, await BookEdge(0, 1));
        Assert.Equal(3, await BookEdge(1, 1));
        Assert.Equal(4, await BookEdge(3, 1));
        await brpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/sort", new { uri = buri, table = "t", column = 1, descending = false });
        Take(client.Previews);
        Assert.Equal(2, await BookEdge(0, 1));                 // x, x, x, then the two empty ones last
        Assert.Equal(4, await BookEdge(2, 1));
        brpc.Dispose();
    }

    [Fact]
    public async Task A_large_file_is_shown_from_its_start_at_once_and_whole_when_it_is_read()
    {
        // About 6 MB: more than the start that is gone over first (4 MB), so there is a rest to follow.
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "big.csv");
        const int rows = 120_000;
        using (var w = new StreamWriter(path, false, new System.Text.UTF8Encoding(false)))
        {
            w.Write("id,name,note\n");
            for (int i = 0; i < rows; i++) w.Write($"{i},name {i},\"a note, of row {i}, that is long enough\"\n");
        }
        var uri = UriOf(path);
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        var client = new StoreClient();
        var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(client, new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });

        // Opened: the answer is there before the file is gone over, with the rows its start holds.
        var head = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/open", new { uri, headFrom = 1 });
        Assert.True(head.GetProperty("reading").GetBoolean());
        int shown = head.GetProperty("rows").GetInt32();
        Assert.InRange(shown, 1000, rows - 1);
        Assert.Equal(["id", "name", "note"], head.GetProperty("header").EnumerateArray().Select(h => h.GetString()));
        var first = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/rows", new { uri, from = 0, count = 2 });
        Assert.Equal("name 0", first.GetProperty("rows")[0].GetProperty("cells")[1].GetString());
        // Ctrl+↓ (§11.382): the last row of the start is said to be no end. (Unless all of it was read by now.)
        async Task<(int Row, bool Reading)> Down()
        {
            var to = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/edge", new { uri, row = 0, column = 1, step = 1 });
            return (to.GetProperty("row").GetInt32(), to.GetProperty("reading").GetBoolean());
        }
        Assert.Contains(await Down(), new[] { (shown - 1, true), (rows - 1, false) });

        // When all of it is read, the editor is told, and the file is whole: every row, and a cell can be typed.
        Assert.True(Take(client.Read).GetProperty("ok").GetBoolean());
        var whole = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/layout", new { uri });
        Assert.False(whole.GetProperty("reading").GetBoolean());
        Assert.Equal(rows, whole.GetProperty("rows").GetInt32());
        Assert.Equal((rows - 1, false), await Down());
        var last = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/rows", new { uri, from = rows - 1, count = 1 });
        Assert.Equal($"name {rows - 1}", last.GetProperty("rows")[0].GetProperty("cells")[1].GetString());
        var typed = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/set", new { uri, row = rows - 1, column = 1, value = "typed" });
        Assert.True(typed.GetProperty("ok").GetBoolean());
        await rpc.NotifyWithParameterObjectAsync("soro/store/close", new { uri });
        rpc.Dispose();
    }

    [Fact]
    public void While_a_large_file_is_read_its_start_is_a_file_of_the_rows_that_end_in_it()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "big.csv");
        using (var w = new StreamWriter(path, false, new System.Text.UTF8Encoding(false)))
        {
            w.Write("id,text\n");
            for (int i = 0; i < 200_000; i++) w.Write($"{i},\"two\nlines {i}\"\n");
        }
        var head = CsvStore.OpenHead(path)!;
        var whole = CsvStore.Open(path);
        Assert.True(head.Partial);
        Assert.False(whole.Partial);
        Assert.InRange(head.RowCount, 1000, whole.RowCount - 1);
        // Its rows are the file's first rows, cell for cell and line for line; the row cut by the end of the start is not one of them.
        int lastRow = head.RowCount - 1;
        var (mine, theirs) = (head.Shown(lastRow, 1).Single(), whole.Shown(lastRow, 1).Single());
        Assert.Equal((theirs.Line, string.Join("|", theirs.Cells)), (mine.Line, string.Join("|", mine.Cells)));
        Assert.Equal($"two\nlines {lastRow}", mine.Cells[1]);
        // A small file has no start apart from itself.
        File.WriteAllText(Path.Combine(dir, "small.csv"), "a,b\n1,2\n");
        Assert.Null(CsvStore.OpenHead(Path.Combine(dir, "small.csv")));
    }

    // ---- a CSV file on its own ----

    sealed class SheetClient
    {
        public BlockingCollection<JsonElement> Changes { get; } = [];

        [JsonRpcMethod("soro/sheet/changed")]
        public void Changed(JsonElement p) => Changes.Add(p.Clone());
    }

    static async Task<(JsonRpc Rpc, SheetClient Client, string Uri)> OpenSheet(string text)
    {
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        var client = new SheetClient();
        var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(client, new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        var uri = UriOf(Path.Combine(Path.GetTempPath(), "soro-sheet", "data.csv"));
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "csv", version = 1, text } });
        return (rpc, client, uri);
    }

    [Fact]
    public async Task A_csv_file_needs_no_book_and_follows_each_change_by_its_range()
    {
        var (rpc, client, uri) = await OpenSheet(ItemsCsv);
        var opened = Take(client.Changes);
        Assert.Equal(2, opened.GetProperty("rows").GetInt32());
        Assert.Equal(["id", "price", "note"], opened.GetProperty("header").EnumerateArray().Select(h => h.GetString()));

        var layout = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/sheet/open", new { uri });
        Assert.Equal([false, true, false], layout.GetProperty("numbers").EnumerateArray().Select(n => n.GetBoolean()));

        // The editor sends what changed: "200" on line 2 becomes "250", and a line is added after it.
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new
        {
            textDocument = new { uri, version = 2 },
            contentChanges = new object[]
            {
                new { range = new { start = new { line = 2, character = 2 }, end = new { line = 2, character = 5 } }, text = "250" },
                new { range = new { start = new { line = 3, character = 0 }, end = new { line = 3, character = 0 } }, text = "c,300,new\n" },
            },
        });
        Assert.Equal(3, Take(client.Changes).GetProperty("rows").GetInt32());

        var rows = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/sheet/rows", new { uri, from = 1, count = 10 });
        var cells = rows.GetProperty("rows").EnumerateArray().Select(r => string.Join("|", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))).ToList();
        Assert.Equal(["b|250|plain", "c|300|new"], cells);
        Assert.Equal(3, rows.GetProperty("rows")[0].GetProperty("line").GetInt32());
    }

    [Fact]
    public async Task What_is_done_to_a_block_in_the_grid_comes_back_as_edits_for_the_editor()
    {
        var (rpc, _, uri) = await OpenSheet(ItemsCsv);

        var copied = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/sheet/copy", new { uri, firstRow = 0, firstColumn = 0, lastRow = 1, lastColumn = 1 });
        Assert.Equal("a\t100\r\nb\t200\r\n", copied.GetProperty("text").GetString());

        // A block from a spreadsheet, pasted at the price of the second row: one cell changed, one row added.
        var pasted = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/sheet/paste", new { uri, row = 1, column = 1, text = "¥1,250\r\n¥900\r\n", rows = 1, columns = 1 });
        Assert.True(pasted.GetProperty("ok").GetBoolean());
        Assert.Contains("1 rows added", pasted.GetProperty("message").GetString());
        var edits = pasted.GetProperty("edits").EnumerateArray().ToList();
        Assert.Equal((2, 2, 5, "1250"), (edits[0].GetProperty("startLine").GetInt32(), edits[0].GetProperty("startCharacter").GetInt32(), edits[0].GetProperty("endCharacter").GetInt32(), edits[0].GetProperty("text").GetString()));
        Assert.Equal((3, ",900,\n"), (edits[1].GetProperty("startLine").GetInt32(), edits[1].GetProperty("text").GetString()));

        var place = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/sheet/locate", new { uri, row = 0, column = 2 });
        Assert.Equal((1, 6, 12), (place.GetProperty("startLine").GetInt32(), place.GetProperty("startCharacter").GetInt32(), place.GetProperty("endCharacter").GetInt32()));
        var at = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/sheet/cellAt", new { uri, line = 2, character = 3 });
        Assert.Equal((1, 1), (at.GetProperty("row").GetInt32(), at.GetProperty("column").GetInt32()));
    }

    [Fact]
    public async Task A_cell_is_explained()
    {
        var (rpc, client, uri, _) = await Open();
        Take(client.Previews);
        var explained = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/explain", new { uri, table = "items", row = 1, column = "twice" });
        Assert.Contains("items[\"b\"].twice = price * 2", explained.GetProperty("text").GetString());
    }

    [Fact]
    public async Task The_outline_lists_values_and_tables_with_their_columns_and_hover_explains_a_formula()
    {
        var (rpc, client, uri, _) = await Open();
        Take(client.Previews);

        var symbols = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/documentSymbol", new { textDocument = new { uri } })).EnumerateArray().ToList();
        Assert.Equal(["limit", "items"], symbols.Select(s => s.GetProperty("name").GetString()));
        Assert.Equal(["price", "twice"], symbols[1].GetProperty("children").EnumerateArray().Select(c => c.GetProperty("name").GetString()));

        // Over the lines: what a value came to, a table's rows and columns (a press shows it), whether a check holds.
        var lenses = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/codeLens", new { textDocument = new { uri } })).EnumerateArray().Select(l => $"{l.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32()}: {l.GetProperty("command").GetProperty("title").GetString()} [{l.GetProperty("command").GetProperty("command").GetString()}]").ToList();
        Assert.Equal("0: = 250 円 [] | 1: 2 rows × 4 columns [soro.showTable] | 5: ✗ does not hold for 1 of 2 rows []", string.Join(" | ", lenses));

        var hover = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/hover", new { textDocument = new { uri }, position = new { line = 4, character = 8 } });
        Assert.Contains("=> 200 円", hover.GetProperty("contents").GetProperty("value").GetString());
    }

    [Fact]
    public async Task Hover_explains_a_formula_on_whichever_line_of_a_statement_written_over_several()
    {
        // (On the statement's first line alone: the lines it goes on over said nothing. DESIGN.md §11.508.)
        var (rpc, client, uri, _) = await Open("value v = sum(\n    1,\n    2)\ntable t\n  key k\n  col a : int\n  col b = if(\n      a > 1,\n      a * 2, 0)\n  - x, 3\n");
        Take(client.Previews);
        async Task<string?> At(int line) => await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/hover", new { textDocument = new { uri }, position = new { line, character = 6 } })
            is { ValueKind: JsonValueKind.Object } hover ? hover.GetProperty("contents").GetProperty("value").GetString() : null;
        Assert.Contains("=> 3", await At(0));
        Assert.Equal(await At(0), await At(2));
        Assert.Contains("=> 6", await At(6));
        Assert.Equal(await At(6), await At(8));
        Assert.Null(await At(5));
    }

    [Fact]
    public async Task A_table_begun_whose_empty_file_is_open_in_an_editor_is_calculated_and_shown()
    {
        // A table made from the preview (its name, an empty file beside the book), the file open in an editor: the book
        // is calculated and its preview told, with that file and after every change. (It was not: nothing more was shown.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), ItemsCsv);
        File.WriteAllText(Path.Combine(dir, "begun.csv"), "");
        string book = Book + "\n\ntable begun from \"begun.csv\"\n";
        string uri = UriOf(Path.Combine(dir, "book.soro")), empty = UriOf(Path.Combine(dir, "begun.csv"));
        var (rpc, client) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = empty, languageId = "csv", version = 1, text = "" } });
        // (As the grid of the file asks, the moment it opens.)
        var asked = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/sheet/open", new { uri = empty });
        Assert.Equal(0, asked.GetProperty("columns").GetInt32());
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/sheet/rows", new { uri = empty, from = 0, count = 200 });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
        var first = Take(client.Previews);
        Assert.Equal(["items", "begun"], first.GetProperty("book").GetProperty("tables").EnumerateArray().Select(t => t.GetProperty("name").GetString()));
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text = book.Replace("250円", "999円") } } });
        Assert.Contains("999", Take(client.Previews).GetRawText());
        // The grid of the empty file itself: no rows, no columns.
        var layout = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/sheet/open", new { uri = empty });
        Assert.Equal(0, layout.GetProperty("columns").GetInt32());
    }

    [Fact]
    public async Task A_book_opened_before_the_empty_file_it_reads_is_still_calculated_when_the_file_is_opened_and_after()
    {
        // As VS Code does it when both are open at its start: in no order one can count on, and with the server's own
        // pause for data that changes.
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), ItemsCsv);
        File.WriteAllText(Path.Combine(dir, "begun.csv"), "");
        string book = Book + "\n\ntable begun from \"begun.csv\"\n";
        string uri = UriOf(Path.Combine(dir, "book.soro")), empty = UriOf(Path.Combine(dir, "begun.csv"));
        var (rpc, client) = Start();
        Server.DataPause = TimeSpan.FromMilliseconds(150);
        try
        {
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
            await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
            await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = empty, languageId = "csv", version = 1, text = "" } });
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/sheet/open", new { uri = empty });
            Take(client.Previews);
            await Task.Delay(600);
            while (client.Previews.TryTake(out _)) { }
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text = book.Replace("250円", "999円") } } });
            // (The preview of the version typed: one of the version before, made for the data after its pause, may come
            // later than the 600 ms waited above when every other test runs beside this one, and was taken for it once
            // in a whole run. 2026-12-27.)
            var shown = Take(client.Previews);
            while (shown.GetProperty("version").GetInt32() < 2) shown = Take(client.Previews);
            Assert.Contains("999", shown.GetRawText());
            var lenses = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/codeLens", new { textDocument = new { uri } });
            Assert.NotEqual(0, lenses.GetArrayLength());
        }
        finally { Server.DataPause = TimeSpan.Zero; }
    }

    [Fact]
    public async Task A_table_begun_whose_empty_file_is_open_in_a_grid_of_its_own_is_calculated_and_shown()
    {
        // The file of a table made from the preview, open in its own grid (as VS Code has it after the first cell typed
        // into the table, and at its next start): the book is calculated all the same, at once and after every change.
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), ItemsCsv);
        File.WriteAllText(Path.Combine(dir, "begun.csv"), "");
        string book = Book + "\n\ntable begun from \"begun.csv\"\n";
        string uri = UriOf(Path.Combine(dir, "book.soro")), empty = UriOf(Path.Combine(dir, "begun.csv"));
        var (rpc, client) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        var layout = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/open", new { uri = empty }).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(layout.TryGetProperty("error", out _), layout.GetRawText());
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
        var first = Take(client.Previews);
        Assert.Equal(["items", "begun"], first.GetProperty("book").GetProperty("tables").EnumerateArray().Select(t => t.GetProperty("name").GetString()));
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text = book.Replace("250円", "999円") } } });
        Assert.Contains("999", Take(client.Previews).GetRawText());
    }

    [Fact]
    public async Task What_is_offered_is_shown_in_the_order_of_the_alphabet_wherever_it_is_offered()
    {
        var (rpc, client, uri, _) = await Open();
        Take(client.Previews);
        async Task<List<string>> Shown(string text)
        {
            var typed = text.Split('\n');
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text } } });
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = typed.Length - 1, character = typed[^1].Length } });
            // As the editor shows them: by what each says it is sorted by.
            return [.. answer.EnumerateArray().OrderBy(i => i.GetProperty("sortText").GetString(), StringComparer.Ordinal).Select(i => i.GetProperty("label").GetString()!)];
        }
        foreach (string place in (string[])[Book + "\n", Typing + "\n  ", Typing + "\n  col x = ", Book + "\nvalue v = ", Book + "\nchart c from "])
        {
            var shown = await Shown(place);
            Assert.NotEmpty(shown);
            Assert.Equal(shown.OrderBy(l => l.ToLowerInvariant(), StringComparer.Ordinal), shown);
        }
        // (Columns, what is called and the values of the book come mixed: `abs` before a column `id`, `sum` after `price`.)
        var formula = await Shown(Typing + "\n  col x = ");
        Assert.True(formula.IndexOf("abs") < formula.IndexOf("id") && formula.IndexOf("price") < formula.IndexOf("sum"));
        // What a row is read from is offered among them.
        Assert.Contains("file", formula);
        Assert.Contains("source", formula);
    }

    // A change from the preview of a file open in its grid says which version of the grid the book read (DESIGN.md
    // §11.45): a row put in there after the change was made, before it reaches the grid, does not turn it to another row.
    // (Said as of the file on the disk, the change would go to b: row 1 there.)
    [Fact]
    public async Task A_change_from_the_preview_is_made_on_the_row_the_book_read_in_the_grid_of_its_file()
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "items.csv");
        File.WriteAllText(csv, "id,qty\na,1\nb,2\n");
        string file = UriOf(csv), book = UriOf(Path.Combine(dir, "book.soro"));
        var (rpc, _) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/open", new { uri = file });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = book, languageId = "soro", version = 1, text = "table items from \"items.csv\"\n  col qty : int\n" } });
        Assert.True((await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/shape", new { uri = file, what = "insertRows", row = 0, count = 1 })).GetProperty("ok").GetBoolean());
        // The book reads the grid as it now is: a is its row 1.
        for (int i = 0; i < 100; i++)
        {
            var rows = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri = book, table = "items", from = 0, count = 10 });
            if (rows.ValueKind == JsonValueKind.Object && rows.GetProperty("total").GetInt32() == 3) break;
            await Task.Delay(50);
        }
        var set = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/set", new { uri = book, table = "items", row = 1, column = 1, value = "9" });
        Assert.True(set.GetProperty("ok").GetBoolean(), set.GetProperty("message").GetString());
        var ops = set.GetProperty("stores")[0].GetProperty("ops");
        Assert.Equal(JsonValueKind.Number, ops[0].GetProperty("read").ValueKind);
        // Another row put in, in the grid, while the change is on its way there.
        Assert.True((await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/shape", new { uri = file, what = "insertRows", row = 0, count = 1 })).GetProperty("ok").GetBoolean());
        var made = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/table", new { uri = file, ops });
        Assert.True(made.GetProperty("ok").GetBoolean(), made.GetProperty("message").GetString());
        var now = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/rows", new { uri = file, from = 0, count = 10 })).GetProperty("rows");
        Assert.Equal([",", ",", "a,9", "b,2"], now.EnumerateArray().Select(r => string.Join(",", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))));
    }

    // A row of a filtered preview, typed so that the filter lets it go: it is held where it is until the reader filters
    // again (DESIGN.md §11.62); filtered again, another row is in its place. A cell of it typed next, while the preview
    // still shows it there, is said by the row's place in the file (`at`), and goes to it, not to the row now in its place.
    [Fact]
    public async Task A_cell_typed_in_a_filtered_preview_goes_to_its_row_after_the_book_filtered_it_away()
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "items.csv");
        File.WriteAllText(csv, "id,qty,note\na,1,\nb,1,\nc,2,\n");
        string file = UriOf(csv), book = UriOf(Path.Combine(dir, "book.soro"));
        var (rpc, _) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/open", new { uri = file });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = book, languageId = "soro", version = 1, text = "table items from \"items.csv\"\n  col qty : int\n" } });
        async Task<JsonElement> Rows(int total)
        {
            JsonElement rows = default;
            for (int i = 0; i < 100; i++)
            {
                rows = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri = book, table = "items", from = 0, count = 10 });
                if (rows.ValueKind == JsonValueKind.Object && rows.GetProperty("total").GetInt32() == total) break;
                await Task.Delay(50);
            }
            Assert.Equal(total, rows.GetProperty("total").GetInt32());
            return rows;
        }
        async Task Made(JsonElement set)
        {
            Assert.True(set.GetProperty("ok").GetBoolean(), set.GetProperty("message").GetString());
            var made = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/table", new { uri = file, ops = set.GetProperty("stores")[0].GetProperty("ops") });
            Assert.True(made.GetProperty("ok").GetBoolean(), made.GetProperty("message").GetString());
        }
        await Rows(3);
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/filter", new { uri = book, table = "items", filters = new object[] { new { column = 1, text = "=1" } } });
        var shown = await Rows(2);                          // a and b
        var place = shown.GetProperty("rows")[0].GetProperty("at");
        var of = shown.GetProperty("files")[place[0].GetInt32()];
        var at = new { file = of.GetProperty("path").GetString(), row = place[1].GetInt32(), read = of.TryGetProperty("read", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetInt32() : (int?)null };
        Assert.Equal(0, at.row);

        await Made(await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/set", new { uri = book, table = "items", row = 0, column = 1, value = "2", at }));
        // Held: a stays where it was, with what was typed, until the reader filters again.
        for (int i = 0; i < 100 && (await Rows(2)).GetProperty("rows")[0].GetProperty("cells")[1].GetString() != "2"; i++) await Task.Delay(50);
        Assert.Equal(["a|2", "b|1"], (await Rows(2)).GetProperty("rows").EnumerateArray().Select(row => string.Join("|", row.GetProperty("cells").EnumerateArray().Take(2).Select(c => c.GetString()))));
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/filter", new { uri = book, table = "items", filters = new object[] { new { column = 1, text = "=1" } } });
        await Rows(1);                                      // b alone: in a's place
        // (Said by its place among the rows shown, the cell is b's now.)
        var byPlace = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/set", new { uri = book, table = "items", row = 0, column = 2, value = "x" });
        Assert.Equal(1, byPlace.GetProperty("stores")[0].GetProperty("ops")[0].GetProperty("row").GetInt32());
        await Made(await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/set", new { uri = book, table = "items", row = 0, column = 2, value = "x", at }));
        var now = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/rows", new { uri = file, from = 0, count = 10 })).GetProperty("rows");
        Assert.Equal(["a,2,x", "b,1,", "c,2,"], now.EnumerateArray().Select(row => string.Join(",", row.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))));
    }

    // A table that reads its file and chooses some of its rows in an order of its own (DESIGN.md §11.47): each row shown is
    // said by its place in the file (`at`), and a cell typed there goes to that line.
    [Fact]
    public async Task A_cell_typed_in_a_table_that_sorts_the_rows_of_its_file_goes_to_its_line_of_the_file()
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "items.csv");
        File.WriteAllText(csv, "id,qty\na,1\nb,1\nc,2\n");
        string file = UriOf(csv), book = UriOf(Path.Combine(dir, "book.soro"));
        var (rpc, _) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/open", new { uri = file });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = book, languageId = "soro", version = 1, text = "table items from \"items.csv\"\n  col qty : int\n  where qty = 1\n  sort id desc\n" } });
        JsonElement shown = default;
        for (int i = 0; i < 100; i++)
        {
            shown = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri = book, table = "items", from = 0, count = 10 });
            if (shown.ValueKind == JsonValueKind.Object && shown.GetProperty("total").GetInt32() == 2) break;
            await Task.Delay(50);
        }
        // b, then a: b is the file's second row.
        Assert.Equal(["b", "a"], shown.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("cells")[0].GetString()));
        var place = shown.GetProperty("rows")[0].GetProperty("at");
        Assert.Equal(1, place[1].GetInt32());
        var of = shown.GetProperty("files")[place[0].GetInt32()];
        var at = new { file = of.GetProperty("path").GetString(), row = place[1].GetInt32(), read = of.TryGetProperty("read", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetInt32() : (int?)null };
        var set = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/set", new { uri = book, table = "items", row = 0, column = 1, value = "5", at });
        Assert.True(set.GetProperty("ok").GetBoolean(), set.GetProperty("message").GetString());
        var made = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/table", new { uri = file, ops = set.GetProperty("stores")[0].GetProperty("ops") });
        Assert.True(made.GetProperty("ok").GetBoolean(), made.GetProperty("message").GetString());
        var now = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/rows", new { uri = file, from = 0, count = 10 })).GetProperty("rows");
        Assert.Equal(["a,1", "b,5", "c,2"], now.EnumerateArray().Select(row => string.Join(",", row.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))));
    }

    // A change from the preview is in the file's grid, unsaved, until it is saved there: the preview says so above the
    // tables, naming the file, and says it no more once it is saved.
    [Fact]
    public async Task The_preview_names_the_files_of_the_book_that_have_changes_not_saved()
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "items.csv");
        File.WriteAllText(csv, "id,qty\na,1\n");
        string file = UriOf(csv), book = UriOf(Path.Combine(dir, "book.soro"));
        var (rpc, client) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/open", new { uri = file });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = book, languageId = "soro", version = 1, text = "table items from \"items.csv\"\n  col qty : int\n" } });
        JsonElement Next(Func<JsonElement, bool> wanted)
        {
            for (var end = DateTime.UtcNow.AddSeconds(15); DateTime.UtcNow < end;)
                if (client.Previews.TryTake(out var one, 200) && one.GetProperty("uri").GetString() == book && wanted(one.GetProperty("book"))) return one.GetProperty("book");
            throw new TimeoutException("no such preview");
        }
        static bool Names(JsonElement model, string? name) => model.TryGetProperty("unsaved", out var u) && u.ValueKind == JsonValueKind.Array
            ? name != null && u.EnumerateArray().Select(e => e.GetString()).SequenceEqual([name]) : name == null;
        Assert.True(Names(Next(m => m.GetProperty("tables").GetArrayLength() == 1), null));

        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/set", new { uri = file, row = 0, column = 1, value = "2" });
        Next(m => Names(m, "items.csv"));
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/save", new { uri = file });
        Next(m => Names(m, null));
    }

    // A file the book reads from the disk (too large to be handed over from its grid) is not changed from the preview:
    // the change would stay in its grid, and the preview show the value it had until the file is saved.
    [Fact]
    public async Task A_file_too_large_for_the_book_to_read_from_its_grid_is_not_changed_from_the_preview()
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "big.csv");
        using (var w = new StreamWriter(csv))
        {
            w.Write("id,qty,note\n");
            var note = new string('x', 200);
            for (int i = 0; w.BaseStream.Length < (17L << 20); i++) w.Write($"r{i},1,{note}\n");
        }
        File.WriteAllText(Path.Combine(dir, "small.csv"), "id,qty\na,1\n");
        string book = UriOf(Path.Combine(dir, "book.soro"));
        var (rpc, _) = Start();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = book, languageId = "soro", version = 1, text = "table big from \"big.csv\"\n  col qty : int\ntable small from \"small.csv\"\n  col qty : int\n" } });
        async Task<JsonElement> Set(string table)
        {
            for (int i = 0; i < 200; i++)
            {
                var rows = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri = book, table, from = 0, count = 1 });
                if (rows.ValueKind == JsonValueKind.Object && rows.GetProperty("total").GetInt32() > 0) break;
                await Task.Delay(50);
            }
            return await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/set", new { uri = book, table, row = 0, column = 1, value = "5" });
        }
        var big = await Set("big");
        Assert.False(big.GetProperty("ok").GetBoolean());
        Assert.Contains("big.csv is too large", big.GetProperty("message").GetString());
        // (A file small enough is changed: what refuses is the size.)
        Assert.True((await Set("small")).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task The_rows_a_book_bookmarks_are_marked_in_the_grid_of_the_file_they_are_in_with_whose_they_are()
    {
        // Two books read one file; each marks rows of it, one by a condition on a table that is sorted, one by naming a
        // row. The file's own grid shows the marks of both, each with the book and the table it is of; a book that is
        // closed takes its marks with it.
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "log.csv");
        File.WriteAllText(csv, "time,text\n3,ok\n1,timeout here\n2,ok\n");
        string one = "table log from \"log.csv\"\n\ntable sorted from log\n  sort time\n  mark where text has \"TIMEOUT\"\n";
        string two = "mark at \"log.csv:4\"\n\ntable again from \"log.csv\"\n";
        string file = UriOf(csv), first = UriOf(Path.Combine(dir, "one.soro")), second = UriOf(Path.Combine(dir, "two.soro"));
        var (rpc, client) = Start();
        Server.MarkStretch = 1;
        try
        {
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { capabilities = new { } });
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/open", new { uri = file });
            await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = first, languageId = "soro", version = 1, text = one } });
            await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = second, languageId = "soro", version = 1, text = two } });
            async Task<string> Marks()
            {
                var rows = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/store/rows", new { uri = file, from = 0, count = 10 })).GetProperty("rows");
                return string.Join(" | ", rows.EnumerateArray().Select(r => $"{r.GetProperty("line").GetInt32()}:{(r.TryGetProperty("mark", out var who) && who.ValueKind == JsonValueKind.String ? who.GetString() + Kinds(r) : "")}"));
            }
            // (Which kinds mark it: N, a `mark at` names it; C, a condition marks it. DESIGN.md §11.71.)
            // (And the names it is bookmarked by, `mark NAME = ROW`, after `=`: DESIGN.md §3.47.)
            static string Kinds(JsonElement r) => " " + (r.GetProperty("named").GetBoolean() ? "N" : "") + (r.GetProperty("byCondition").GetBoolean() ? "C" : "")
                + (r.TryGetProperty("names", out var names) && names.ValueKind == JsonValueKind.Array ? "=" + string.Join(",", names.EnumerateArray().Select(n => n.GetString())) : "");
            async Task Until(string wanted)
            {
                string seen = "";
                for (int i = 0; i < 100 && (seen = await Marks()) != wanted; i++) await Task.Delay(50);
                Assert.Equal(wanted, seen);
            }
            await Until("2: | 3:one.soro: sorted C | 4:two.soro N");
            // The second book marks the same row as the first: both are said.
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri = second, version = 2 }, contentChanges = new[] { new { text = two.Replace("log.csv:4", "log.csv:3") } } });
            await Until("2: | 3:one.soro: sorted; two.soro NC | 4:");
            await rpc.NotifyWithParameterObjectAsync("textDocument/didClose", new { textDocument = new { uri = first } });
            await Until("2: | 3:two.soro N | 4:");
            // A row named by a name: the grid of the file says the name.
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri = second, version = 3 }, contentChanges = new[] { new { text = "mark 遅い = again[\"log.csv:3\"]\n\ntable again from \"log.csv\"\n" } } });
            await Until("2: | 3:two.soro N=遅い | 4:");
        }
        finally { Server.MarkStretch = 20_000; }
    }

    // The look of a table in its preview, while the book is written otherwise (code review of 2026-12-22, 8 and 9; DESIGN.md
    // §11.380): what is shown is by the names of the columns, and the rows held since a cell was typed are held against that alone.
    static async Task<int[]> Numbers(JsonRpc rpc, string uri, string table) =>
        [.. (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table, from = 0, count = 100 }))
            .GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("number").GetInt32())];

    static async Task Retyped(JsonRpc rpc, Client client, string uri, int version, string text)
    {
        while (client.Previews.TryTake(out _)) { }
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version }, contentChanges = new[] { new { text } } });
        Assert.Equal(version, Take(client.Previews).GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task A_filter_and_a_sort_stay_with_their_columns_when_the_book_has_a_column_more_or_fewer()
    {
        const string q = "  col q = v * 3\n", head = "table m\n  key k\n  col v : int\n  col p = v * 2\n", rows = "  - a, 1\n  - b, 5\n  - c, 2\n  - d, 7\n";
        var (rpc, client, uri, _) = await Open(head + q + rows);
        Take(client.Previews);
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/filter", new { uri, table = "m", filters = new[] { new { column = 3, text = ">10" } } });
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/sort", new { uri, table = "m", column = 3, descending = true });
        Assert.Equal([4, 2], await Numbers(rpc, uri, "m"));
        // A column before it: the filter and the sort are of `q` still, the fifth now.
        await Retyped(rpc, client, uri, 2, head + "  col n = 0\n" + q + rows);
        Assert.Equal([4, 2], await Numbers(rpc, uri, "m"));
        // Renamed: the same column.
        await Retyped(rpc, client, uri, 3, head + "  col n = 0\n" + q.Replace("q", "r") + rows);
        Assert.Equal([4, 2], await Numbers(rpc, uri, "m"));
        // Gone: every row, and the preview says no filter; and back again, as it was asked for.
        await Retyped(rpc, client, uri, 4, head + rows);
        Assert.Equal([1, 2, 3, 4], await Numbers(rpc, uri, "m"));
        await Retyped(rpc, client, uri, 5, head + q.Replace("q", "r") + rows);
        Assert.Equal([4, 2], await Numbers(rpc, uri, "m"));
        rpc.Dispose();
    }

    [Fact]
    public async Task The_rows_held_since_a_cell_was_typed_follow_a_mark_written_otherwise()
    {
        const string book = "table m\n  key k\n  col v : int\n  mark where v >= 5\n  - a, 1\n  - b, 5\n  - c, 2\n  - d, 7\n";
        var (rpc, client, uri, _) = await Open(book);
        Take(client.Previews);
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/marked", new { uri, table = "m", around = 0 });
        Assert.Equal([2, 4], await Numbers(rpc, uri, "m"));
        var set = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/set", new { uri, table = "m", row = 0, column = 1, value = "3" });
        Assert.True(set.GetProperty("ok").GetBoolean(), set.GetProperty("message").GetString());
        // (Typed: the row stays where it is, though it is marked no more: §11.62.)
        string typed = book.Replace("b, 5", "b, 3");
        await Retyped(rpc, client, uri, 2, typed);
        Assert.Equal([2, 4], await Numbers(rpc, uri, "m"));
        await Retyped(rpc, client, uri, 3, typed.Replace("v >= 5", "v < 3"));
        Assert.Equal([1, 3], await Numbers(rpc, uri, "m"));
        rpc.Dispose();
    }

    [Fact]
    public async Task A_marked_row_left_out_of_an_outline_is_not_gone_to()
    {
        const string book = "table m\n  key k\n  col a : text\n  col b : text\n  col v : int\n  - 1, x, p, 1\n  - 2, x, q, 5\n  - 3, y, p, 2\n  - 4, y, q, 7\n\n"
            + "pivot g from m\n  rows a, b\n  col 計 = sum(v)\n  total 計\n\nmark 最大 = first(g where 計 = 7)\nmark 次 = first(g where 計 = 5)\n";
        var (rpc, _, uri, _) = await Open(book);
        async Task<(int, int)> Step(int row, bool back = false)
        {
            var at = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/nextMark", new { uri, table = "g", row, back });
            return (at.GetProperty("row").GetInt32(), at.GetProperty("count").GetInt32());
        }
        Assert.Equal((3, 2), await Step(1));
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/filter", new { uri, table = "g", filters = new[] { new { column = 2, text = "<7" } } });
        Assert.Equal((-1, 1), await Step(1));
        Assert.Equal((1, 1), await Step(-1));
        Assert.Equal(1, (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/markedRows", new { uri, table = "g" })).GetProperty("count").GetInt32());
        rpc.Dispose();
    }
}
