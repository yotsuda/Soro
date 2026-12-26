using System.Text;
using System.Text.Json;
using Nerdbank.Streams;
using Soro.Lsp;
using StreamJsonRpc;

namespace Soro.Tests;

/// <summary>
/// What is offered at the cursor, place by place: for every kind of line of a book, what a reader may write there
/// is offered, and nothing that cannot stand there. (Each place is a book with one line more, the cursor at its end.)
/// </summary>
[Collection("server settings")]
public class CompletionAuditTests
{
    const string Items = "id,kind,price,bought\na,tool,100,2027-01-05\nb,server,200,2027-02-10\n";
    const string Kinds = "kind,label\ntool,Tools\nserver,Servers\n";

    const string Head = """
        value limit = 250円
        table kinds from "kinds.csv"
          key kind
        table items from "items.csv"
          key id
          col price : 円
          col twice = price * 2
        pivot byKind from items
          rows kind
          col all = sum(price)
        unit 円

        """;

    sealed class Client
    {
        [JsonRpcMethod("soro/preview")] public void Preview(JsonElement p) { }
        [JsonRpcMethod("textDocument/publishDiagnostics")] public void Publish(JsonElement p) { }
    }

    static string UriOf(string path) => new Uri(path).AbsoluteUri.Replace(":", "%3A").Replace("file%3A", "file:");

    // The labels offered at the end of a book that is `Head` and these lines, in their order.
    internal static Task<List<string>> Offered(string more) => Offered(Head, more, new() { ["items.csv"] = Items, ["kinds.csv"] = Kinds });

    // The labels offered at the end of a book that is `head` and these lines, in their order.
    internal static async Task<List<string>> Offered(string head, string more, Dictionary<string, string> files)
    {
        Server.DataPause = TimeSpan.Zero;
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new Client(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
        var dir = TestDirs.New();
        foreach (var (name, content) in files) File.WriteAllText(Path.Combine(dir, name), content, new UTF8Encoding(false));
        var text = head + more;
        var uri = UriOf(Path.Combine(dir, "book.soro"));
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text } });
        var lines = text.Split('\n');
        var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = lines.Length - 1, character = lines[^1].Length } });
        if (answer.ValueKind != JsonValueKind.Array) return [];
        return [.. answer.EnumerateArray().OrderBy(i => i.GetProperty("data").GetString(), StringComparer.Ordinal).Select(i => i.GetProperty("label").GetString()!)];
    }

    // A code in hex is offered as it is compared, without quotes (DESIGN.md §11.398); another text of the column in them.
    [Fact]
    public async Task The_codes_a_column_holds_are_offered_as_they_are_compared()
    {
        const string codes = "table t from items\n  col code = if(id = \"a\", \"0x80070005\", \"none\")\n  col bad = code = ";
        var offered = await Offered(codes);
        Assert.Contains("0x80070005", offered);
        Assert.Contains("\"none\"", offered);
        Assert.DoesNotContain("\"0x80070005\"", offered);
        Assert.Equal(["none"], await Offered(codes + "\""));
    }

    // What the going through found, and was put right (2026-12-06): each place, and what is offered there now.
    [Theory]
    // Too much before:
    [InlineData("table t from items\n  col x = price // ", "")]                         // after `//`, a note: nothing
    [InlineData("value x = su", "!x")]                                                  // not the value the line itself says
    [InlineData("table t from items\n  col price ", ":")]                               // a column the file has: its type, not a formula
    [InlineData("table t from items\n  col x ", "= :")]
    [InlineData("table u from items, kinds\n  col ", "kind id? price? bought? twice? label? name = …")]         // of several sources, what only some have
    [InlineData("table t from items\n  total ", "price twice")]                         // what is added up is a number
    [InlineData("pivot p from items\n  rows kind\n  col all = sum(price)\n  total ", "all")]        // not the columns the rows are made of
    [InlineData("pivot p from items\n  rows kind\n  across id\n  cell sum(price)\n  total ", "cell")]
    [InlineData("chart c from byKind\n  kind bar\n  y ", "all")]                                  // a bar is as long as a number
    [InlineData("chart c from byKind\n  kind bar\n  x ", "kind all")]
    // A compare (DESIGN.md §11.248): its line, then its own words and the columns each takes.
    [InlineData("compare c from items ", "with")]
    [InlineData("compare c from items with ", "kinds items byKind")]
    [InlineData("compare c from items with kinds ", "on as")]
    [InlineData("compare c from items with kinds on ", "kind id price bought twice")]               // what both have first
    [InlineData("compare c from items with kinds on kind\n  ", "except same col hidden col subset marked subset others marked others where sort top show hide total check warn mark places sig mask stripes note about")]
    [InlineData("compare c from items with kinds on kind\n  except ", "kind")]                     // a column both have
    [InlineData("compare c from items with kinds on kind\n  same ", "id kind price bought twice")] // a column of the first
    [InlineData("compare c from items with kinds on kind\n  sort ", "id kind price bought twice label differs state")]   // its own columns: both tables', and the two it makes
    // Too little before:
    [InlineData("", "table pivot pair compare fit view chart value unit check warn book page solve scenario test colors style readonly places sig use folder zone spans holidays weekend times mask mark about")]              // an empty line at the margin
    [InlineData("value x ", "=")]
    [InlineData("chart c from ", "kinds items byKind")]                                 // a chart of a pivot (it left out the block before the line)
    [InlineData("view v from ", "kinds items byKind")]
    [InlineData("pivot p from ", "kinds items byKind")]                                 // (a pivot of a pivot is a pivot too)
    [InlineData("about\n  Some {{ items show id, ", "kind price bought twice")]               // what a text quotes of the book
    [InlineData("about\n  Some {{ items.", "id kind price bought twice")]
    [InlineData("about\n  Done {{ limit }} and ", "")]
    [InlineData("about\n  words ", "")]
    [InlineData("check 安い \"安い\" limit < 300円\nabout\n  So {{ check 安い ", "show label show")]       // of a check by its name: its label, or what its left came to (§11.343, §11.358)
    [InlineData("check 安い \"安い\" limit < 300円\nabout\n  So {{ check 安い show ", "label")]          // after `show`, its label (§11.358)
    [InlineData("check 安い \"安い\" limit < 300円\nabout\n  So {{ check limit ", "!label")]
    public async Task What_the_audit_found_is_put_right(string place, string offered)
    {
        var labels = await Offered(place);
        if (offered.StartsWith('!')) Assert.DoesNotContain(offered[1..], labels);
        else Assert.Equal(offered, string.Join(" ", labels));
    }

    // Of the rows a text quotes, `{{ TABLE where … sort … show … }}`: what the question takes at each place, and no name the
    // book made for itself (`jobs_s`, which a pair has its source calculate: they stood after `{{ logs show `). After
    // `where`, `sort` and `by` nothing was offered. DESIGN.md §11.461.
    [Fact]
    public async Task Of_the_rows_a_text_quotes_what_a_question_takes_is_offered_and_no_name_the_book_made()
    {
        const string head = "table logs from \"logs.csv\"\n  col time: datetime\npair jobs from logs\n  start s = msg has \"start\"\n  end e = msg has \"end\"\n  where e is not empty\n";
        async Task<string> At(string quoted, int first = int.MaxValue) =>
            string.Join(" ", (await Offered(head, "about\n  {{ " + quoted, new() { ["logs.csv"] = "time,file,ms,msg\n2026-01-01T10:00:00,a.log,5,start\n2026-01-01T10:00:20,a.log,4,end\n" })).Take(first));
        Assert.Equal("time file ms msg", await At("logs show "));
        Assert.Equal("file ms msg", await At("logs where ms > 1 sort ms desc show time, "));
        Assert.Equal("time file ms msg", await At("logs by "));
        Assert.Equal("time ms msg", await At("logs where ms > 1 by file, "));
        // (A condition, as between the brackets of `count(logs where …`: the columns first, the words of time last.)
        Assert.Equal("time file ms msg if", await At("logs where ", 5));
        Assert.EndsWith(" not after before during at around", await At("logs where "));
        Assert.Equal("time file ms msg s e if", await At("jobs sort ", 7));
        // (After what is whole: what the question goes on with. It chooses its rows once, and after their order says only
        // how many and which columns.)
        Assert.Equal("same by sort and or after before during at around show top", await At("logs where ms > 1 "));
        var ordered = (await At("logs where ms > 1 sort ms ")).Split(' ');
        Assert.Contains("desc", ordered);
        Assert.Equal(["show", "top"], ordered[^2..]);
        Assert.DoesNotContain(ordered, w => w is "where" or "by" or "sort" or "last" or "after");
    }

    [Fact]
    public async Task In_what_a_text_quotes_the_values_the_tables_and_what_a_formula_calls_are_offered()
    {
        var labels = await Offered("about\n  In all {{ ");
        Assert.Contains("sum", labels);
        Assert.Contains("limit", labels);
        Assert.Contains("items", labels);
        // (Under a table too: what is quoted is asked of the book, not of the table's row.)
        Assert.DoesNotContain("price", await Offered("table t from items\n  about\n    {{ "));
    }

    [Fact]
    public async Task A_page_is_offered_whole_its_name_to_type_and_the_fence_of_its_text()
    {
        Server.DataPause = TimeSpan.Zero;
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new Client(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
        var uri = UriOf(Path.Combine(TestDirs.New(), "book.soro"));
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = "p" } });
        var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = 0, character = 1 } });
        var page = answer.EnumerateArray().Single(i => i.GetProperty("label").GetString() == "page");
        // (Its text starts with its name, and a line that quotes the book: here a book of nothing, so a sum of two numbers.)
        Assert.Equal("page ${1:name}\n  # ${1:name}\n\n  {{ ${2:1 + 2} }}$0", page.GetProperty("insertText").GetString());
        Assert.Equal(2, page.GetProperty("insertTextFormat").GetInt32());
    }

    [Theory]
    [InlineData("", "", "about\n  # ${1:Title}\n\n  price: {{ ${2:sum(items.price)} }}$0")]
    // (Under a table: no heading, its name stands over its text already; a column of its own. The editor puts every line as far in as the first.)
    [InlineData("pivot p from items\n  rows kind\n  col most = max(price)\n", "  ", "about\n  most: {{ ${2:sum(p.most)} }}$0")]
    [InlineData("table t from kinds\n", "  ", "about\n  price: {{ ${2:sum(items.price)} }}$0")]     // (a table of no numbers: the book's first)
    public async Task The_text_a_fence_is_put_in_with_starts_as_a_pages_does(string block, string typed, string put)
    {
        Server.DataPause = TimeSpan.Zero;
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new Client(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), Items, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "kinds.csv"), Kinds, new UTF8Encoding(false));
        var uri = UriOf(Path.Combine(dir, "book.soro"));
        var lines = (Head + block + typed).Split('\n');
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = Head + block + typed } });
        var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = lines.Length - 1, character = lines[^1].Length } });
        var fence = answer.EnumerateArray().Single(i => i.GetProperty("label").GetString() == "about");
        Assert.Equal(put, fence.TryGetProperty("textEdit", out var edit) ? edit.GetProperty("newText").GetString() : fence.GetProperty("insertText").GetString());
        // As it stands, the book calculates.
        var text = put.Replace("$0", "");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\$\{\d:([^}]*)\}", "$1");
        var wb = new Workbook(Head + block + (typed.StartsWith(' ') ? "  " + text.Replace("\n", "\n  ") : text) + "\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
    }

    [Theory]
    // The pivot nearest above, its first column of numbers, as bars.
    [InlineData("", "chart ${1:name} from ${2:byKind}\n  kind bar\n  y ${3:all}$0")]
    // Rows that go along months: a line.
    [InlineData("table dated from items\n  col month = bought.yearMonth\npivot byMonth from dated\n  rows month\n  col spent = sum(price)\n", "chart ${1:name} from ${2:byMonth}\n  kind line\n  y ${3:spent}$0")]
    public async Task A_chart_is_offered_as_one_worth_drawing(string more, string put)
    {
        Assert.Equal(put, await Put(Head + more + "c", "chart"));
        var dir = Dir();
        var wb = new Workbook(Head + more + System.Text.RegularExpressions.Regex.Replace(put.Replace("$0", ""), @"\$\{\d:([^}]*)\}", "$1") + "\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Single(wb.Charts);
    }

    [Fact]
    public async Task A_chart_of_a_table_without_a_key_says_what_goes_along_the_bottom_and_a_book_of_no_numbers_gets_the_word_alone()
    {
        // (No pivot: the table. A column of numbers stands before the names, so what goes along the bottom is said.)
        var dir = Dir();
        File.WriteAllText(Path.Combine(dir, "sold.csv"), "qty,price,item\n3,100,pen\n5,250,ink\n");
        string book = "table sold from \"sold.csv\"\n";
        Assert.Equal("chart ${1:name} from ${2:sold}\n  kind bar\n  x ${4:item}\n  y ${3:qty}$0", await Put(book + "c", "chart", dir));
        var wb = new Workbook(book + "chart name from sold\n  kind bar\n  x item\n  y qty\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["pen", "ink"], wb.Charts.Single().Categories);
        Assert.Equal("chart ${1:name} from ${2:table}\n  kind bar\n  y $0", await Put("c", "chart"));
    }

    [Fact]
    public async Task A_chart_is_turned_to_another_kind_by_its_kind_line_written_or_put_under_its_first_line()
    {
        Server.DataPause = TimeSpan.Zero;
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new Client(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
        var uri = UriOf(Path.Combine(Dir(), "book.soro"));
        // (The first says no kind: bars. DESIGN.md §11.96.)
        string text = Head + "chart first from byKind\n  note \"what it is\"\n  y all\nchart second from byKind\n  kind line\n  y all\n  x kind\n";
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text } });
        int at = Head.Split('\n').Length - 1;
        var turned = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/chart/set", new { uri, chart = "first", kind = "line" });
        Assert.True(turned.GetProperty("ok").GetBoolean());
        var edit = turned.GetProperty("edits")[0];
        // (A chart that says no kind: its `kind` line put under its first line.)
        Assert.Equal((at + 1, at + 1, "  kind line\n"), (edit.GetProperty("startLine").GetInt32(), edit.GetProperty("endLine").GetInt32(), edit.GetProperty("text").GetString()));
        // The other chart's `kind` line is written over; the kind it is already is nothing to write; a kind there is not is said.
        Assert.Equal(at + 4, (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/chart/set", new { uri, chart = "second", kind = "bar" })).GetProperty("edits")[0].GetProperty("startLine").GetInt32());
        Assert.Equal(0, (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/chart/set", new { uri, chart = "second", kind = "line" })).GetProperty("edits").GetArrayLength());
        Assert.False((await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/chart/set", new { uri, chart = "second", kind = "donut" })).GetProperty("ok").GetBoolean());
        // Over a chart's first line: what it draws, and the kinds it can be (the one it is, marked and not to press).
        var lenses = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/codeLens", new { textDocument = new { uri } })).EnumerateArray()
            .Where(lens => lens.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32() == at)
            .Select(lens => (lens.GetProperty("command").GetProperty("title").GetString(), lens.GetProperty("command").GetProperty("command").GetString())).ToList();
        // (Its kind, the keys that turn it, and a list to choose from: not every kind over the line.)
        Assert.Equal([("2 places × 1 series", "soro.showTable"), ("Kind: bar · Ctrl+Shift+↑/↓ to change · choose…", "soro.chooseChartKind")], lenses);
        // By its line, a step on: the kind after; at the last, and before the first, nothing to write.
        async Task<string?> Step(int line, int step)
        {
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/chart/set", new { uri, line, step });
            return !answer.GetProperty("ok").GetBoolean() ? "refused" : answer.GetProperty("edits").GetArrayLength() == 0 ? null : answer.GetProperty("edits")[0].GetProperty("text").GetString();
        }
        // (The order: bar, barh, stack, hist, line, area, scatter, pie. The second chart is a line.)
        // (From its first line, or a line under it: its `kind` line.)
        Assert.Equal("  kind barh\n", await Step(at, 1));
        Assert.Equal("  kind barh\n", await Step(at + 2, 1));
        Assert.Null(await Step(at, -1));
        Assert.Equal("  kind area\n", await Step(at + 3, 1));
        Assert.Equal("  kind pie\n", await Step(at + 4, 9));
        Assert.Equal("  kind hist\n", await Step(at + 3, -1));
        Assert.Equal("refused", await Step(0, 1));

        // A chart of two columns is no pie (SR233): asked for, said; stepped, the last is the scatter; not in its list, nor
        // among the kinds typed after `kind`. (A pie of two was written, and the chart was gone from the preview.)
        string two = Head + "chart both from byKind\n  kind area\n  y all, all\n";
        await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text = two } } });
        var pie = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/chart/set", new { uri, chart = "both", kind = "pie" });
        Assert.False(pie.GetProperty("ok").GetBoolean());
        Assert.Contains("a pie is of one column", pie.GetProperty("message").GetString());
        Assert.Equal("  kind scatter\n", await Step(at, 1));
        Assert.Equal("  kind line\n", await Step(at, -1));
        var kinds = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/codeLens", new { textDocument = new { uri } })).EnumerateArray()
            .Where(lens => lens.GetProperty("command").GetProperty("command").GetString() == "soro.chooseChartKind")
            .Select(lens => lens.GetProperty("command").GetProperty("arguments")[2].EnumerateArray().Select(k => k.GetProperty("name").GetString()).ToList()).Single();
        Assert.Equal(["bar", "barh", "stack", "hist", "line", "area", "scatter"], kinds);
    }

    [Fact]
    public async Task The_colors_and_the_style_of_charts_are_the_books_or_a_charts_own_and_are_written_where_they_are_said()
    {
        string book = "book \"Looks\"\ncolors ocean\n\n" + Head + "chart first from byKind\n  kind bar\n  y all\nchart second from byKind\n  kind pie\n  y all\n  style soft\n";
        var dir = Dir();
        var wb = new Workbook(book, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // A name there is not is said, and the chart is drawn as the book has it.
        var odd = new Workbook(Head + "chart c from byKind\n  kind bar\n  y all\n  colors rainbow\n  style\n", dir);
        Assert.Contains(odd.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("'rainbow' is not a set of colors"));
        Assert.Contains(odd.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("`style` needs a name"));
        Assert.Single(odd.Charts);
        // The book's for a chart that says none; its own over the book's.
        Assert.Equal(["ocean/standard", "ocean/soft"], wb.Charts.Select(c => $"{c.Colors}/{c.Style}"));
        Assert.Equal("standard/standard", string.Join("", new Workbook(Head + "chart c from byKind\n  kind bar\n  y all\n", dir).Charts.Select(c => $"{c.Colors}/{c.Style}")));

        Server.DataPause = TimeSpan.Zero;
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new Client(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
        var uri = UriOf(Path.Combine(dir, "book.soro"));
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
        async Task<string> Look(object ask)
        {
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/chart/look", ask);
            if (!answer.GetProperty("ok").GetBoolean()) return "refused";
            if (answer.GetProperty("edits").GetArrayLength() == 0) return "nothing";
            var edit = answer.GetProperty("edits")[0];
            return $"{edit.GetProperty("startLine").GetInt32()}-{edit.GetProperty("endLine").GetInt32()}: {edit.GetProperty("text").GetString()!.TrimEnd('\n')}";
        }
        int last = book.Split('\n').Length - 2;
        // A chart that says no colors: the book's line is written. One that says its style: its own line.
        Assert.Equal("1-2: colors paper", await Look(new { uri, chart = "first", what = "colors", name = "paper" }));
        Assert.Equal($"{last}-{last + 1}:   style sharp", await Look(new { uri, chart = "second", what = "style", step = 1 }));
        // The book says no style: one is put at its head, under its colors (nothing is replaced).
        Assert.Equal("2-2: style soft", await Look(new { uri, chart = "first", what = "style", step = 1 }));
        // By the line itself (the editor's key): the set after; ocean is the seventh of thirteen. The ends stay.
        Assert.Equal("1-2: colors slate", await Look(new { uri, line = 1, what = "colors", step = 1 }));
        Assert.Equal("1-2: colors standard", await Look(new { uri, line = 1, what = "colors", step = -99 }));
        Assert.Equal("1-2: colors ink", await Look(new { uri, line = 1, what = "colors", step = 99 }));
        Assert.Equal("nothing", await Look(new { uri, line = last, what = "style", name = "soft" }));
        Assert.Equal("refused", await Look(new { uri, line = 0, what = "colors", step = 1 }));
        Assert.Equal("refused", await Look(new { uri, chart = "first", what = "colors", name = "rainbow" }));
        // Over a `colors` and a `style` line: the set it says, the keys that turn it, and a list to choose from.
        var lenses = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/codeLens", new { textDocument = new { uri } })).EnumerateArray()
            .Select(lens => (Line: lens.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32(), Title: lens.GetProperty("command").GetProperty("title").GetString(), Command: lens.GetProperty("command").GetProperty("command").GetString())).ToList();
        Assert.Contains((1, "Colors: ocean · Ctrl+Shift+↑/↓ to change · choose…", "soro.chooseLook"), lenses);
        Assert.Contains((last, "Style: soft · Ctrl+Shift+↑/↓ to change · choose…", "soro.chooseLook"), lenses);
        // What is offered after the words.
        var lines = book.Split('\n');
        async Task<string> Offered(string text)
        {
            var typed = text.Split('\n');
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text } } });
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = typed.Length - 1, character = typed[^1].Length } });
            return answer.ValueKind != JsonValueKind.Array ? "" : string.Join(" ", answer.EnumerateArray().OrderBy(i => i.GetProperty("data").GetString(), StringComparer.Ordinal).Select(i => i.GetProperty("label").GetString()));
        }
        Assert.Equal("standard soft sharp fine", await Offered(book + "style "));
        Assert.StartsWith("standard paper field classic calm vivid ocean", await Offered(book + "chart c from byKind\n  kind bar\n  colors "));
        Assert.Equal("kind x y by line fit error title xlabel ylabel xmin ymin xlog ylog bins legend colors style note about", await Offered(book + "chart c from byKind\n  "));
        Assert.Equal("bar barh stack hist line area scatter pie", await Offered(book + "chart c from byKind\n  kind "));
    }

    [Fact]
    public async Task A_solve_is_shown_as_it_stands_solved_from_the_editor_and_completed_as_it_is_written()
    {
        string book = "value price = 100\nvalue sold = 50\nvalue profit = price * sold - 8000\nvalue twice = price * 2\n\nsolve even\n  vary price\n  subject to profit = 0\n";
        Server.DataPause = TimeSpan.Zero;
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new Client(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
        var uri = UriOf(Path.Combine(Dir(), "book.soro"));
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
        // Over the block: how it stands, and the command; over each condition, its two sides.
        var lenses = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/codeLens", new { textDocument = new { uri } })).EnumerateArray()
            .Select(lens => (Line: lens.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32(), Title: lens.GetProperty("command").GetProperty("title").GetString(), Command: lens.GetProperty("command").GetProperty("command").GetString())).ToList();
        Assert.Contains((5, "✗ 1 of 1 conditions not met", ""), lenses);
        Assert.Contains((5, "Solve", "soro.solve"), lenses);
        Assert.Contains((7, "✗ -3,000 = 0", ""), lenses);
        // Solved: the line of the value, written anew.
        var solved = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/solve", new { uri, name = "even" });
        Assert.True(solved.GetProperty("ok").GetBoolean());
        Assert.Equal("found", solved.GetProperty("status").GetString());
        var edit = Assert.Single(solved.GetProperty("edits").EnumerateArray());
        Assert.Equal((0, 1, "value price = 160\n"), (edit.GetProperty("startLine").GetInt32(), edit.GetProperty("endLine").GetInt32(), edit.GetProperty("text").GetString()));
        Assert.Contains("price = 160   (was 100)", solved.GetProperty("report").GetString());

        async Task<string> Offered(string text)
        {
            var typed = text.Split('\n');
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text } } });
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = typed.Length - 1, character = typed[^1].Length } });
            return answer.ValueKind != JsonValueKind.Array ? "" : string.Join(" ", answer.EnumerateArray().OrderBy(i => i.GetProperty("data").GetString(), StringComparer.Ordinal).Select(i => i.GetProperty("label").GetString()));
        }
        // The words of a solve; after `vary`, the values that are numbers written in the book (not those calculated,
        // nor one the line has); in a condition and after `maximize`, what a formula is made of.
        Assert.Equal("vary maximize minimize subject to", await Offered(book + "solve more\n  "));
        Assert.Equal("price sold", await Offered(book + "solve more\n  vary "));
        Assert.Equal("sold", await Offered(book + "solve more\n  vary price, "));
        Assert.Contains("profit", (await Offered(book + "solve more\n  maximize ")).Split(' '));
        Assert.Contains("twice", (await Offered(book + "solve more\n  subject to ")).Split(' '));
        Assert.Contains("sum", (await Offered(book + "solve more\n  subject to profit <= ")).Split(' '));
    }

    [Fact]
    public async Task Scenarios_and_tests_are_shown_over_their_lines_and_completed_as_they_are_written()
    {
        string book = "value sales = 1000\nvalue rate = 0.6\nvalue profit = sales * (1 - rate) - 200\n\nscenario good\n  given sales = 1200\n\ntest the profit\n  given sales = 1000\n  expect profit = 300\n";
        Server.DataPause = TimeSpan.Zero;
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new Client(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
        var uri = UriOf(Path.Combine(Dir(), "book.soro"));
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = book } });
        var lenses = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/codeLens", new { textDocument = new { uri } })).EnumerateArray()
            .Select(lens => (Line: lens.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32(), Title: lens.GetProperty("command").GetProperty("title").GetString(), Command: lens.GetProperty("command").GetProperty("command").GetString())).ToList();
        Assert.Contains((4, "2 values come out otherwise · show", "soro.showTable"), lenses);
        Assert.Contains((7, "✗ fails: 1 of 1 not as expected", ""), lenses);
        Assert.Contains((9, "✗ 200 = 300", ""), lenses);
        // The rows of the scenarios are handed to the preview as those of a view are.
        var shownRows = (await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/table/rows", new { uri, table = "scenarios", from = 0, count = 10 })).GetProperty("rows");
        Assert.Equal(["sales|1,000|1,200", "profit|200|280"], shownRows.EnumerateArray().Select(r => string.Join("|", r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()))));

        async Task<string> Offered(string text)
        {
            var typed = text.Split('\n');
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text } } });
            var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = typed.Length - 1, character = typed[^1].Length } });
            return answer.ValueKind != JsonValueKind.Array ? "" : string.Join(" ", answer.EnumerateArray().OrderBy(i => i.GetProperty("data").GetString(), StringComparer.Ordinal).Select(i => i.GetProperty("label").GetString()));
        }
        // Under a scenario: its words; after `given`, the values of the book; after `=`, what a formula is made of.
        // Under a test: its two words, the values after `given`, a formula after `expect`.
        Assert.Equal("given exclude none", await Offered(book + "scenario more\n  "));
        Assert.Equal("sales rate profit", await Offered(book + "scenario more\n  given "));
        Assert.Contains("sum", (await Offered(book + "scenario more\n  given sales = ")).Split(' '));
        Assert.Equal("given expect", await Offered(book + "test more\n  "));
        Assert.Equal("sales rate profit", await Offered(book + "test more\n  given "));
        Assert.Contains("profit", (await Offered(book + "test more\n  given sales = 1\n  expect ")).Split(' '));
    }

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), Items, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "kinds.csv"), Kinds, new UTF8Encoding(false));
        return dir;
    }

    [Fact]
    public async Task A_function_given_nothing_is_put_in_with_its_closing_bracket_and_one_given_something_is_left_open()
    {
        var dir = Dir();
        foreach (var (label, put) in new[] { ("stem", "stem()"), ("line", "line()"), ("fileDate", "fileDate()"), ("folder", "folder($0)"), ("folderPath", "folderPath($0)"), ("count", "count($0)"), ("round", "round(") })
            Assert.Equal(put, await Put("table items from \"items.csv\"\n  col f = " + label[..2], label, dir));
        // One that may be given something or nothing: the cursor between the brackets ($0 of a snippet), the list opened there.
        // One given nothing: the list not opened again.
        static string? Asks(JsonElement item) => item.TryGetProperty("command", out var c) && c.ValueKind == JsonValueKind.Object ? c.GetProperty("command").GetString() : null;
        var count = await Chosen("table items from \"items.csv\"\n  col f = co", "count", dir);
        Assert.Equal((2, "editor.action.triggerSuggest"), (count.GetProperty("insertTextFormat").GetInt32(), Asks(count)));
        var stem = await Chosen("table items from \"items.csv\"\n  col f = st", "stem", dir);
        Assert.Equal((1, (string?)null), (stem.GetProperty("insertTextFormat").GetInt32(), Asks(stem)));
    }

    // What choosing a word at the end of a book puts in.
    [Fact]
    public async Task Under_given_a_table_is_offered_with_show_and_after_it_its_columns()
    {
        // (DESIGN.md §11.89: the columns a table's rows are given by come after `show`.)
        Assert.Equal("kinds show ", await Put(Head + "test t\n  given ", "kinds show"));
        Assert.Equal("label", await Put(Head + "test t\n  given kinds show kind, ", "label"));
    }

    static async Task<string> Put(string text, string label, string? dir = null) =>
        (await Chosen(text, label, dir)).GetProperty("insertText").GetString()!;

    // The item of the list a word is chosen from, at the end of a book.
    static async Task<JsonElement> Chosen(string text, string label, string? dir = null)
    {
        Server.DataPause = TimeSpan.Zero;
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new Client(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
        var uri = UriOf(Path.Combine(dir ?? Dir(), "book.soro"));
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text } });
        var lines = text.Split('\n');
        var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = lines.Length - 1, character = lines[^1].Length } });
        return answer.EnumerateArray().Single(i => i.GetProperty("label").GetString() == label);
    }

    [Fact]
    public async Task The_text_of_a_new_page_quotes_the_sum_of_a_column_of_the_book_and_what_it_puts_in_is_a_book_without_errors()
    {
        Server.DataPause = TimeSpan.Zero;
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new Client(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), Items, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "kinds.csv"), Kinds, new UTF8Encoding(false));
        var uri = UriOf(Path.Combine(dir, "book.soro"));
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = Head + "p" } });
        var answer = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/completion", new { textDocument = new { uri }, position = new { line = Head.Split('\n').Length - 1, character = 1 } });
        var put = answer.EnumerateArray().Single(i => i.GetProperty("label").GetString() == "page").GetProperty("insertText").GetString()!;
        Assert.Equal("page ${1:name}\n  # ${1:name}\n\n  price: {{ ${2:sum(items.price)} }}$0", put);
        // As it stands when nothing is typed over it, it is a book that calculates.
        var wb = new Workbook(Head + put.Replace("${1:name}", "name").Replace("${2:sum(items.price)}", "sum(items.price)").Replace("$0", "") + "\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
    }

    // Written out for a reader to go through (not a test of anything): `dotnet test --filter Audit_listing` with SORO_AUDIT set to a file.
    [Fact]
    public async Task Audit_listing()
    {
        var target = Environment.GetEnvironmentVariable("SORO_AUDIT");
        if (string.IsNullOrEmpty(target)) return;
        string[] places =
        [
            "", "t", "value ", "value x ", "value x = ", "value x = su", "value x = sum(", "value x = sum(items.", "value x = sum(items.price where ", "value x = limit + ",
            "check ", "check sum(items.price) ", "book ", "page ", "page notes\n  ", "page notes\n  note ",
            "table ", "table t ", "table t from ", "table t from items\n  ", "pivot ", "pivot p ", "pivot p from ", "view v ", "view v from ", "chart c from ",
            "table t from items\n  col ", "table t from items\n  col price ", "table t from items\n  col price : ", "table t from items\n  col x ", "table t from items\n  col x = ",
            "table t from items\n  col x = price * ", "table t from items\n  col x = bought.", "table t from items\n  col x = items.", "table t from items\n  col x = kind = \"",
            "table t from items\n  col x = if(", "table t from items\n  col x = price : ",
            "table t from items\n  key ", "table t from items\n  total ", "table t from items\n  check ", "table t from items\n  show ", "table t from items\n  show id, ", "table t from items\n  hide ",
            "table t from items\n  where ", "table t from items\n  where kind = ", "table t from items\n  where kind = \"", "table t from items\n  sort ", "table t from items\n  sort price ",
            "table t from items\n  join ", "table t from items\n  join kinds ", "table t from items\n  join kinds on ", "table t from items\n  left ", "table t from items\n  stripes ", "table t from items\n  note ",
            "table t from \"items.csv\"\n  widths ", "table t from \"items.csv\"\n  names ", "table t\n  col a\n  - ",
            "pivot p from items\n  ", "pivot p from items\n  rows ", "pivot p from items\n  rows kind, ", "pivot p from items\n  across ", "pivot p from items\n  cell ", "pivot p from items\n  cell sum(",
            "pivot p from items\n  rows kind\n  col x = ", "pivot p from items\n  rows kind\n  total ", "pivot p from items\n  where ", "pivot p from items\n  show ", "pivot p from items\n  rows kind\n  across id\n  cell sum(price)\n  col all = sum(price)\n  total ", "pivot p from items\n  rows kind\n  col all = sum(price)\n  show ", "chart c from byKind\n  kind line\n  y ",
            "view v from items\n  ", "view v from items\n  across ", "view v from items\n  show ", "chart c from byKind\n  kind bar\n  ", "chart c from byKind\n  kind bar\n  y ", "chart c from byKind\n  kind line\n  y ", "chart c from byKind\n  kind bar\n  by ", "chart c from byKind\n  kind bar\n  x ",
            "// a note ", "table t from items // ", "about\n  ", "about\n  Some {{ ", "about\n  Some {{ items.", "about\n  Some {{ items show ", "about\n  Some {{ items show id, ", "about\n  Done {{ limit }} and ", "table t from items\n  about\n    {{ ", "about\n  words\n", "table t from items\n  about\n    ", "table t from items\n  col x = price // ",
        ];
        var sb = new StringBuilder();
        foreach (var place in places)
        {
            var offered = await Offered(place);
            sb.AppendLine($"[{place.Replace("\n", "⏎")}|]");
            sb.AppendLine("    " + (offered.Count == 0 ? "(nothing)" : string.Join("  ", offered.Take(40)) + (offered.Count > 40 ? $"  … {offered.Count} in all" : "")));
        }
        File.WriteAllText(target, sb.ToString());
    }
}
