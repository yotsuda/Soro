using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Nerdbank.Streams;
using Soro.Lsp;
using StreamJsonRpc;

namespace Soro.Tests;

/// <summary>
/// A book that takes long to calculate does not hold everything up: the calculation is given up when the text is typed
/// on, and when it goes on too long, which is said. (A pivot of 93,000 columns once made the server work for minutes,
/// and while it did no book was calculated and no preview drawn.)
/// </summary>
[Collection("server settings")]
public class GiveUpTests
{
    // Rows enough that calculating them takes a moment: a column worked out for each, and a pivot over them.
    static string Heavy(string dir, int rows = 400_000)
    {
        File.WriteAllText(Path.Combine(dir, "big.csv"), "id,kind,amount\n" + string.Concat(Enumerable.Range(0, rows).Select(i => $"{i},k{i % 50},{i % 977}\n")), new UTF8Encoding(false));
        return "table big from \"big.csv\"\n  col twice = amount * 2 + id\n  total twice\npivot byKind from big\n  rows kind\n  col all = sum(twice)\n";
    }

    [Fact]
    public void A_calculation_that_is_told_to_stop_stops_within_a_moment()
    {
        var dir = TestDirs.New();
        var book = Heavy(dir);
        // Told before it starts: nothing is calculated.
        Assert.ThrowsAny<OperationCanceledException>(() => new Workbook(book, dir, stop: new CancellationToken(true)));
        // Told while it goes on: it is given up there, long before it would have ended.
        var whole = System.Diagnostics.Stopwatch.StartNew();
        var done = new Workbook(book, dir);
        whole.Stop();
        Assert.DoesNotContain(done.Diagnostics, d => d.Severity == Severity.Error);
        using var soon = new CancellationTokenSource(TimeSpan.FromMilliseconds(Math.Max(whole.ElapsedMilliseconds / 10, 5)));
        var cut = System.Diagnostics.Stopwatch.StartNew();
        Assert.ThrowsAny<OperationCanceledException>(() => new Workbook(book, dir, stop: soon.Token));
        Assert.True(cut.ElapsedMilliseconds < whole.ElapsedMilliseconds, $"given up after {cut.ElapsedMilliseconds} ms of {whole.ElapsedMilliseconds} ms");
        // A book that was calculated is asked for its cells whatever became of what could stop it.
        using var later = new CancellationTokenSource();
        var kept = new Workbook("table t\n  col a\n  col b = a * 2\n  - 1\n  - 2\n", dir, stop: later.Token);
        later.Cancel();
        Assert.Equal("4", kept.Format(kept.GetCell(kept.FindTable("t")!, 1, kept.FindTable("t")!.Find("b")!)));
    }

    // A solve every trial of which calculates the large table again (its column is of the value varied), and that is not
    // linear: the value is found by halving, some hundred trials. (A solve had no limit of time and could not be stopped:
    // DESIGN.md §11.215.)
    static string HeavySolve(string dir) =>
        Heavy(dir, 200_000).Replace("col twice = amount * 2 + id", "col twice = amount * k + id")
        + "value k = 1\nvalue t = sum(big.twice) * k\n\nsolve s\n  vary k\n  subject to t = 123456789012\n";

    [Fact]
    public void A_solve_that_is_told_to_stop_stops_within_a_moment_and_writes_nothing()
    {
        var dir = TestDirs.New();
        var book = HeavySolve(dir);
        Assert.ThrowsAny<OperationCanceledException>(() => Solver.Solve(book, dir, stop: new CancellationToken(true)));
        var once = System.Diagnostics.Stopwatch.StartNew();
        Assert.DoesNotContain(new Workbook(book, dir).Diagnostics, d => d.Severity == Severity.Error);
        once.Stop();
        // Told while it goes on: given up within a moment, long before the hundred trials.
        var path = Path.Combine(dir, "book.soro");
        File.WriteAllText(path, book, new UTF8Encoding(false));
        using var soon = new CancellationTokenSource(TimeSpan.FromMilliseconds(Math.Max(once.ElapsedMilliseconds * 3, 50)));
        var cut = System.Diagnostics.Stopwatch.StartNew();
        Assert.ThrowsAny<OperationCanceledException>(() => Solver.SolveFile(path, stop: soon.Token));
        Assert.True(cut.ElapsedMilliseconds < once.ElapsedMilliseconds * 20 + 1000, $"given up after {cut.ElapsedMilliseconds} ms; one calculation is {once.ElapsedMilliseconds} ms");
        Assert.Equal(book, File.ReadAllText(path));
    }

    [Fact]
    public async Task A_solve_asked_of_the_server_is_given_up_when_the_editor_says_so()
    {
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new Client(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
        var dir = TestDirs.New();
        string uri = UriOf(Path.Combine(dir, "book.soro"));
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = HeavySolve(dir) } });
        using var soon = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        var cut = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/solve", new { uri }, soon.Token));
        // (The answer is the server's: it gave the solve up, and said so. Not waited out to its end.)
        Assert.True(cut.ElapsedMilliseconds < 15_000, $"answered after {cut.ElapsedMilliseconds} ms");
        // And the server goes on: what is asked next is answered.
        var lenses = await rpc.InvokeWithParameterObjectAsync<JsonElement>("textDocument/codeLens", new { textDocument = new { uri } }).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(JsonValueKind.Array, lenses.ValueKind);
    }

    // The edit that writes a value found takes the place of every line of its statement: of `value 単価 = (` alone, the
    // `5万円) : 円` under it stood on in the editor (DESIGN.md §11.509).
    [Fact]
    public async Task A_solve_asked_of_the_server_writes_a_value_of_several_lines_on_one()
    {
        var (a, b) = FullDuplexStream.CreatePair();
        Server.Listen(a, a);
        var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
        rpc.AddLocalRpcTarget(new Client(), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
        string uri = UriOf(Path.Combine(TestDirs.New(), "book.soro"));
        string text = "unit 円\nvalue 単価 = (\n    5万円) : 円 // a day\nvalue 日数 = 43\nvalue 上限 = 430万円\n\nsolve 予算内\n  vary 単価\n  subject to 単価 * 日数 = 上限\n";
        await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text } });
        var solved = await rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/solve", new { uri }).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(solved.GetProperty("ok").GetBoolean(), solved.GetProperty("report").GetString());
        var edit = Assert.Single(solved.GetProperty("edits").EnumerateArray());
        Assert.Equal((1, 3, "value 単価 = 100000円 : 円 // a day\n"), (edit.GetProperty("startLine").GetInt32(), edit.GetProperty("endLine").GetInt32(), edit.GetProperty("text").GetString()));
    }

    [Fact]
    public async Task A_calculation_that_does_not_stop_when_given_up_is_left_behind_and_the_other_books_go_on()
    {
        var (limit, after) = (Server.CalculationLimit, Server.LeaveBehindAfter);
        using var release = new ManualResetEventSlim();
        try
        {
            Server.CalculationLimit = TimeSpan.FromMilliseconds(30);
            Server.LeaveBehindAfter = TimeSpan.FromMilliseconds(300);
            // (A calculation that does not look at being given up: a fault of Soro, made here.)
            Server.BeforeCalculating = text => { if (text.Contains("stuck")) release.Wait(); };
            var (a, b) = FullDuplexStream.CreatePair();
            Server.Listen(a, a);
            var client = new Client();
            var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
            rpc.AddLocalRpcTarget(client, new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
            rpc.StartListening();
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
            var dir = TestDirs.New();
            string stuck = UriOf(Path.Combine(dir, "stuck.soro")), other = UriOf(Path.Combine(dir, "other.soro"));
            await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = stuck, languageId = "soro", version = 1, text = "// stuck\ntable t\n  col a\n  - 1\n" } });

            // Said on the book's first line: it did not stop.
            Assert.True(client.Diagnostics.TryTake(out var found, TimeSpan.FromSeconds(30)), "nothing was said of the book that did not stop");
            Assert.Equal(stuck, found.GetProperty("uri").GetString());
            Assert.Equal("SR190", found.GetProperty("diagnostics")[0].GetProperty("code").GetString());
            Assert.Contains("did not stop", found.GetProperty("diagnostics")[0].GetProperty("message").GetString());

            // Another book is calculated while it goes on.
            Server.CalculationLimit = limit;
            await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = other, languageId = "soro", version = 1, text = "table t\n  col a\n  - 2\n" } });
            Assert.True(client.Previews.TryTake(out var preview, TimeSpan.FromSeconds(20)), "the other book waited for the one that did not stop");
            Assert.Equal(other, preview.GetProperty("uri").GetString());

            // The book changed: calculated from the start, and shown.
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri = stuck, version = 2 }, contentChanges = new[] { new { text = "table t\n  col a\n  - 3\n" } } });
            Assert.True(client.Previews.TryTake(out var again, TimeSpan.FromSeconds(20)), "the book was not calculated again");
            Assert.Equal(stuck, again.GetProperty("uri").GetString());
            // (And what was said of it is taken back.)
            var said = client.Diagnostics.ToList();
            Assert.Contains(said, d => d.GetProperty("uri").GetString() == stuck && d.GetProperty("diagnostics").GetArrayLength() == 0);
        }
        finally
        {
            Server.BeforeCalculating = null;
            release.Set();
            (Server.CalculationLimit, Server.LeaveBehindAfter) = (limit, after);
        }
    }

    [Fact]
    public void A_pivot_over_a_large_table_tells_how_far_it_has_got()
    {
        // (Without it a pivot of a log of a million rows said nothing for a minute, and was given up as if it stood still.)
        var dir = TestDirs.New();
        var book = Heavy(dir, 200_000);
        var told = new List<(int Done, int Of, string What)>();
        Workbook.Progress.Value = (done, of, what) => told.Add((done, of, what));
        try { Assert.DoesNotContain(new Workbook(book, dir).Diagnostics, d => d.Severity == Severity.Error); }
        finally { Workbook.Progress.Value = null; }
        var pivot = told.Where(x => x.What.StartsWith("byKind: ")).ToList();
        Assert.True(pivot.Count >= 2, string.Join("\n", told.Select(x => x.What).Distinct()));
        Assert.All(pivot, x => Assert.Equal(200_000, x.Of));
        Assert.Contains(pivot, x => x.Done > 0);
        Assert.Contains(pivot, x => x.What.Contains("of big"));
    }

    [Fact]
    public void A_large_log_tells_how_far_it_has_been_read_and_stops_when_told()
    {
        // (A log of 2.6 GB took 80 seconds to read without a word, was given up for it, and was read to its end all the same.)
        var dir = TestDirs.New();
        var log = Path.Combine(dir, "big.log");
        File.WriteAllText(log, string.Concat(Enumerable.Range(0, 100_000).Select(i => $"2026-01-01 10:00:{i % 60:00} INFO line {i}\n")), new UTF8Encoding(false));
        var pattern = @"^(?<日時>\S+ \S+) (?<重さ>\w+) (?<内容>.*)$";
        var told = new List<(long At, long Of)>();
        PatternRows.Csv(log, pattern, along: (at, of) => told.Add((at, of)));
        Assert.True(told.Count >= 3, $"told {told.Count} times");
        Assert.All(told, x => Assert.Equal(new FileInfo(log).Length, x.Of));
        Assert.True(told[^1].At > told[0].At);

        // Told to stop: it stops (another pattern, so that what was made above is not simply handed back).
        Assert.ThrowsAny<OperationCanceledException>(() => PatternRows.Csv(log, pattern + " ", stop: new CancellationToken(true)));
    }

    sealed class Client
    {
        public BlockingCollection<JsonElement> Previews { get; } = [];
        public BlockingCollection<JsonElement> Diagnostics { get; } = [];
        public BlockingCollection<JsonElement> Said { get; } = [];

        [JsonRpcMethod("soro/preview")] public void Preview(JsonElement p) => Previews.Add(p.Clone());
        [JsonRpcMethod("textDocument/publishDiagnostics")] public void Publish(JsonElement p) => Diagnostics.Add(p.Clone());
        [JsonRpcMethod("window/showMessage")] public void Show(JsonElement p) => Said.Add(p.Clone());

        // The notice with a button: its button is pressed when Press says so (false: the notice is closed).
        public TaskCompletionSource<bool> Press { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        [JsonRpcMethod("window/showMessageRequest")]
        public async Task<object?> Ask(JsonElement p)
        {
            Said.Add(p.Clone());
            return await Press.Task ? new { title = p.GetProperty("actions")[0].GetProperty("title").GetString() } : null;
        }
    }

    static string UriOf(string path) => new Uri(path).AbsoluteUri.Replace(":", "%3A").Replace("file%3A", "file:");

    [Fact]
    public async Task A_book_that_takes_too_long_is_given_up_and_said_to_and_the_next_book_is_calculated()
    {
        var before = Server.CalculationLimit;
        try
        {
            Server.CalculationLimit = TimeSpan.FromMilliseconds(30);
            var (a, b) = FullDuplexStream.CreatePair();
            Server.Listen(a, a);
            var client = new Client();
            var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
            rpc.AddLocalRpcTarget(client, new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
            rpc.StartListening();
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });

            var dir = TestDirs.New();
            var heavy = Heavy(dir, 600_000);
            string big = UriOf(Path.Combine(dir, "big.soro")), small = UriOf(Path.Combine(dir, "small.soro"));
            await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = big, languageId = "soro", version = 1, text = heavy } });

            // Said on the book's first line and in a notice; no preview of it.
            Assert.True(client.Said.TryTake(out var said, TimeSpan.FromSeconds(30)), "nothing was said of the book that took too long");
            Assert.Contains("was given up after", said.GetProperty("message").GetString());
            Assert.Equal(Server.CalculateAgain, said.GetProperty("actions")[0].GetProperty("title").GetString());
            Assert.True(client.Diagnostics.TryTake(out var found, TimeSpan.FromSeconds(5)));
            Assert.Equal("SR190", found.GetProperty("diagnostics")[0].GetProperty("code").GetString());
            Assert.Empty(client.Previews);

            // And the server goes on: another book is calculated.
            Server.CalculationLimit = before;
            await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = small, languageId = "soro", version = 1, text = "table t\n  col a\n  - 1\n" } });
            Assert.True(client.Previews.TryTake(out var preview, TimeSpan.FromSeconds(20)), "the next book was not calculated");
            Assert.Equal(small, preview.GetProperty("uri").GetString());

            // The button of the notice calculates the book again with no limit, however short the limit.
            Server.CalculationLimit = TimeSpan.FromMilliseconds(30);
            client.Press.SetResult(true);
            Assert.True(client.Previews.TryTake(out var again, TimeSpan.FromSeconds(60)), "the book was not calculated again");
            Assert.Equal(big, again.GetProperty("uri").GetString());
        }
        finally { Server.CalculationLimit = before; }
    }

    // Code review of 2026-12-22, 7 (DESIGN.md §11.380): past a second, what was asked was done with the book of before.
    [Fact]
    public async Task While_the_book_is_calculated_an_export_waits_for_it_and_an_edit_of_its_lines_is_refused()
    {
        var patience = Server.Patience;
        using var release = new ManualResetEventSlim();
        try
        {
            Server.Patience = TimeSpan.FromMilliseconds(50);
            Server.BeforeCalculating = text => { if (text.Contains("held up")) release.Wait(); };
            var (a, b) = FullDuplexStream.CreatePair();
            Server.Listen(a, a);
            var client = new Client();
            var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(b, b, Server.Formatter()));
            rpc.AddLocalRpcTarget(client, new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
            rpc.StartListening();
            await rpc.InvokeWithParameterObjectAsync<JsonElement>("initialize", new { });
            var dir = TestDirs.New();
            string uri = UriOf(Path.Combine(dir, "book.soro"));
            await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri, languageId = "soro", version = 1, text = "table t\n  key a\n  col b : int\n  - x, 1\n" } });
            Assert.True(client.Previews.TryTake(out _, TimeSpan.FromSeconds(20)));
            await rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { textDocument = new { uri, version = 2 }, contentChanges = new[] { new { text = "// held up\ntable t\n  key a\n  col b : int\n  - y, 0\n  - x, 2\n" } } });

            // An edit found in the book of before would be made on the lines of now: the row of `x` is another line.
            foreach (var (method, p) in new (string, object)[]
            {
                ("soro/table/set", new { uri, table = "t", row = 0, column = 1, value = "9" }),
                ("soro/table/deleteRows", new { uri, table = "t", firstRow = 0, lastRow = 0 }),
                ("soro/table/column", new { uri, table = "t", what = "rename", column = 1, text = "c" }),
                ("soro/table/mark", new { uri, table = "t", row = 0 }),
                ("soro/table/stripes", new { uri, table = "t", shade = "gray" }),
            })
            {
                var refused = await rpc.InvokeWithParameterObjectAsync<JsonElement>(method, p);
                Assert.False(refused.GetProperty("ok").GetBoolean(), method);
                Assert.Contains("being calculated", refused.GetProperty("message").GetString());
            }

            var export = rpc.InvokeWithParameterObjectAsync<JsonElement>("soro/exportTab", new { uri, tab = "t" });
            await Task.Delay(300);
            Assert.False(export.IsCompleted);
            release.Set();
            var written = await export.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal("a,b\ny,0\nx,2\n", File.ReadAllText(written.GetProperty("path").GetString()!).Replace("\r\n", "\n").TrimStart('﻿'));
        }
        finally
        {
            release.Set();
            Server.BeforeCalculating = null;
            Server.Patience = patience;
        }
    }
}
