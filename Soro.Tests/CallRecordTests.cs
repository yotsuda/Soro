using System.Text;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using Soro.Mcp;

namespace Soro.Tests;

/// <summary>The record of what the MCP server handed an AI (DESIGN.md §11.234).</summary>
public class CallRecordTests
{
    const string ItemsBook = """
        table items from "items.csv"
          key id
          col price : 円
        unit 円
        """;

    const string ItemsCsv = "id,price,note\r\na,100,田中\r\nb,200,plain\r\n";

    [Fact]
    public void A_call_notes_the_tables_its_answer_is_drawn_from_whether_the_book_was_calculated_now_or_kept()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "book.soro"), ItemsBook);
        File.WriteAllText(Path.Combine(dir, "items.csv"), ItemsCsv);
        string book = Path.Combine(dir, "book.soro");
        try
        {
            foreach (var _ in new[] { "calculated", "kept" })
            {
                var read = new CallRecord.Read();
                Workbook.Calculated.Value = read.Note;
                Assert.Contains("300", BookTools.Query(book, "sum(items.price)"));
                var (table, rows, files) = Assert.Single(read.Tables);
                Assert.Equal("items", table);
                Assert.Equal(2, rows);
                Assert.Equal(Path.Combine(dir, "items.csv"), Assert.Single(files), ignoreCase: OperatingSystem.IsWindows());
            }
        }
        finally { Workbook.Calculated.Value = null; }

        // Nobody asking: nothing is noted, and nothing is held.
        Assert.Contains("300", BookTools.Query(book, "sum(items.price)"));
    }

    [Fact]
    public void The_line_of_a_call_is_its_answer_word_for_word_with_what_it_was_asked_and_read()
    {
        var read = new CallRecord.Read();
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), ItemsCsv);
        read.Note(new Workbook(ItemsBook, dir));
        var arguments = new Dictionary<string, JsonElement>
        {
            ["path"] = JsonSerializer.SerializeToElement("C:/x/book.soro"),
            ["query"] = JsonSerializer.SerializeToElement("items where note = \"田中\""),
            ["rows"] = JsonSerializer.SerializeToElement(5),
        };
        string answer = "| id | price | note |\n| a | 100円 | 田中 |";
        var result = new CallToolResult { Content = [new TextContentBlock { Text = answer }] };
        var line = CallRecord.Line(new DateTimeOffset(2026, 12, 15, 21, 0, 0, TimeSpan.FromHours(9)), TimeSpan.FromMilliseconds(12), "soro_query", arguments, "claude-code 2.1", result, read, null);

        Assert.Equal((byte)'\n', line[^1]);
        Assert.DoesNotContain((byte)'\n', line[..^1]);
        // (Read as it is written: what is not English is written as it is, not as \u escapes.)
        Assert.Contains("田中", Encoding.UTF8.GetString(line));
        var json = JsonDocument.Parse(line).RootElement;
        Assert.Equal("2026-12-15T21:00:00.000+09:00", json.GetProperty("time").GetString());
        Assert.Equal("soro_query", json.GetProperty("tool").GetString());
        Assert.Equal("claude-code 2.1", json.GetProperty("client").GetString());
        Assert.Equal("items where note = \"田中\"", json.GetProperty("arguments").GetProperty("query").GetString());
        Assert.Equal(5, json.GetProperty("arguments").GetProperty("rows").GetInt32());
        Assert.False(json.GetProperty("error").GetBoolean());
        Assert.Equal(answer, json.GetProperty("answer").GetString());
        Assert.Equal(answer.Length, json.GetProperty("chars").GetInt32());
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(answer))), json.GetProperty("sha256").GetString());
        var table = Assert.Single(json.GetProperty("read").EnumerateArray());
        Assert.Equal("items", table.GetProperty("table").GetString());
        Assert.Equal(2, table.GetProperty("rows").GetInt32());
        Assert.EndsWith("/items.csv", Assert.Single(table.GetProperty("files").EnumerateArray()).GetString());

        // An error is one; the guide, Soro's own text, by its size and hash alone.
        var failed = JsonDocument.Parse(CallRecord.Line(DateTimeOffset.Now, TimeSpan.Zero, "soro_query", null, null,
            new CallToolResult { Content = [new TextContentBlock { Text = "No book at x." }], IsError = true }, new CallRecord.Read(), null)).RootElement;
        Assert.True(failed.GetProperty("error").GetBoolean());
        Assert.Equal("No book at x.", failed.GetProperty("answer").GetString());
        var guide = JsonDocument.Parse(CallRecord.Line(DateTimeOffset.Now, TimeSpan.Zero, "soro_readGuide", null, null,
            new CallToolResult { Content = [new TextContentBlock { Text = "# Soro" }] }, new CallRecord.Read(), null)).RootElement;
        Assert.False(guide.TryGetProperty("answer", out _));
        Assert.Equal(6, guide.GetProperty("chars").GetInt32());
        // A call that threw: what it threw, and no answer.
        var thrown = JsonDocument.Parse(CallRecord.Line(DateTimeOffset.Now, TimeSpan.Zero, "soro_query", null, null, null, new CallRecord.Read(), new IOException("held"))).RootElement;
        Assert.True(thrown.GetProperty("error").GetBoolean());
        Assert.Equal("IOException: held", thrown.GetProperty("thrown").GetString());
        Assert.False(thrown.TryGetProperty("answer", out _));
    }

    [Fact]
    public async Task A_call_is_answered_once_its_line_is_written_and_withheld_when_it_cannot_be()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), ItemsCsv);
        File.WriteAllText(Path.Combine(dir, "book.soro"), ItemsBook);
        string book = Path.Combine(dir, "book.soro");
        var folder = Path.Combine(dir, "record");
        var arguments = new Dictionary<string, JsonElement> { ["query"] = JsonSerializer.SerializeToElement("count(items)") };

        // Answered as it was, the tables of the book it was answered from in its line.
        var result = await CallRecord.Recorded(folder, "soro_query", arguments, "test 1",
            () => Task.FromResult(new CallToolResult { Content = [new TextContentBlock { Text = BookTools.Query(book, "count(items)") }] }));
        Assert.NotEqual(true, result.IsError);
        var line = JsonDocument.Parse(Assert.Single(File.ReadAllLines(Assert.Single(Directory.GetFiles(folder))))).RootElement;
        Assert.Equal(((TextContentBlock)result.Content[0]).Text, line.GetProperty("answer").GetString());
        Assert.Equal("items", Assert.Single(line.GetProperty("read").EnumerateArray()).GetProperty("table").GetString());

        // An error is recorded as one, and stays one.
        result = await CallRecord.Recorded(folder, "soro_query", null, null,
            () => Task.FromResult(new CallToolResult { Content = [new TextContentBlock { Text = "No book at x." }], IsError = true }));
        Assert.True(result.IsError);
        Assert.True(JsonDocument.Parse(File.ReadAllLines(Directory.GetFiles(folder)[0])[1]).RootElement.GetProperty("error").GetBoolean());

        // Thrown: recorded, and thrown on.
        await Assert.ThrowsAsync<InvalidOperationException>(() => CallRecord.Recorded(folder, "soro_query", null, null, () => throw new InvalidOperationException("held")));
        Assert.Equal("InvalidOperationException: held", JsonDocument.Parse(File.ReadAllLines(Directory.GetFiles(folder)[0])[2]).RootElement.GetProperty("thrown").GetString());

        // Where no record can be written (a file where its folder would be): the call is carried out, its answer withheld,
        // and the AI told that what it writes is written, not to do it again.
        var blocked = Path.Combine(dir, "blocked");
        File.WriteAllText(blocked, "");
        bool called = false;
        result = await CallRecord.Recorded(blocked, "soro_editRows", null, null,
            () => { called = true; return Task.FromResult(new CallToolResult { Content = [new TextContentBlock { Text = "Changed 1 row: a value only the AI should see" }] }); });
        Assert.True(called);
        Assert.True(result.IsError);
        var said = ((TextContentBlock)Assert.Single(result.Content)).Text;
        Assert.StartsWith("The answer is withheld", said);
        Assert.Contains("what it writes (a book, a CSV file, an export), if anything, is written", said);
        Assert.DoesNotContain("only the AI should see", said);

        // A call that throws, where no record can be written: what it threw is not handed on either. (It was thrown
        // on, and went out as the error of the call, with no line of it anywhere.)
        result = await CallRecord.Recorded(blocked, "soro_query", null, null, () => throw new InvalidOperationException("a value only the AI should see"));
        Assert.True(result.IsError);
        said = ((TextContentBlock)Assert.Single(result.Content)).Text;
        Assert.StartsWith("The call failed, and what it failed with is withheld", said);
        Assert.DoesNotContain("only the AI should see", said);
        // (A call given up is answered by nothing: thrown on.)
        await Assert.ThrowsAsync<OperationCanceledException>(() => CallRecord.Recorded(blocked, "soro_query", null, null, () => throw new OperationCanceledException()));
    }

    [Fact]
    public async Task Calls_recorded_at_once_by_several_servers_are_each_a_whole_line_of_the_days_file()
    {
        var folder = Path.Combine(TestDirs.New(), "record");
        var day = new DateTimeOffset(2026, 12, 15, 23, 59, 0, TimeSpan.FromHours(9));
        var lines = Enumerable.Range(0, 8).Select(w => Task.Run(async () =>
        {
            for (int i = 0; i < 40; i++)
                await CallRecord.Append(folder, day, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { w, i, pad = new string('x', 3000 + i) }) + "\n"));
        })).ToArray();
        await Task.WhenAll(lines);

        var file = Path.Combine(folder, "soro-mcp-2026-12-15.jsonl");
        Assert.Equal(["soro-mcp-2026-12-15.jsonl"], Directory.GetFiles(folder).Select(Path.GetFileName));
        var written = File.ReadAllLines(file);
        Assert.Equal(320, written.Length);
        var seen = written.Select(l => JsonDocument.Parse(l).RootElement).Select(j => (j.GetProperty("w").GetInt32(), j.GetProperty("i").GetInt32())).ToHashSet();
        Assert.Equal(320, seen.Count);
    }
}