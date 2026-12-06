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
        return "table big from big.csv\n  col twice = amount * 2 + id\n  total twice\npivot byKind from big\n  rows kind\n  col all = sum(twice)\n";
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

    sealed class Client
    {
        public BlockingCollection<JsonElement> Previews { get; } = [];
        public BlockingCollection<JsonElement> Diagnostics { get; } = [];
        public BlockingCollection<JsonElement> Said { get; } = [];

        [JsonRpcMethod("soro/preview")] public void Preview(JsonElement p) => Previews.Add(p.Clone());
        [JsonRpcMethod("textDocument/publishDiagnostics")] public void Publish(JsonElement p) => Diagnostics.Add(p.Clone());
        [JsonRpcMethod("window/showMessage")] public void Show(JsonElement p) => Said.Add(p.Clone());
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
            Assert.True(client.Diagnostics.TryTake(out var found, TimeSpan.FromSeconds(5)));
            Assert.Equal("DC190", found.GetProperty("diagnostics")[0].GetProperty("code").GetString());
            Assert.Empty(client.Previews);

            // And the server goes on: another book is calculated.
            Server.CalculationLimit = before;
            await rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { textDocument = new { uri = small, languageId = "soro", version = 1, text = "table t\n  col a\n  - 1\n" } });
            Assert.True(client.Previews.TryTake(out var preview, TimeSpan.FromSeconds(20)), "the next book was not calculated");
            Assert.Equal(small, preview.GetProperty("uri").GetString());
        }
        finally { Server.CalculationLimit = before; }
    }
}
