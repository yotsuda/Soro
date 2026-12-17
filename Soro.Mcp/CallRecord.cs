using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Soro.Mcp;

/// <summary>
/// The record of what this server handed an AI (DESIGN.md §11.234): when the environment says a folder
/// (<c>SORO_MCP_RECORD</c>), each call of a tool is written there, a line of JSON in the file of its day
/// (<c>soro-mcp-2026-12-15.jsonl</c>): the tool, what it was asked, its answer whole as the AI got it, and the
/// tables of the books it calculated or answered from, with their rows and files. For one who has to say afterwards
/// what went to the AI (a review of a policy, an audit): the answer is what went, word for word; the tables, what the
/// call had before it. An answer that cannot be recorded is not given: the call says why, as an error.
/// </summary>
public static class CallRecord
{
    /// <summary>The folder the record is written in; null: no record (the default).</summary>
    public static string? Folder { get; } =
        Environment.GetEnvironmentVariable("SORO_MCP_RECORD") is { Length: > 0 } folder ? Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder)) : null;

    // (This process among others writing to the same day: the server, by a name of its own, and its process.)
    static readonly string Server = Guid.NewGuid().ToString("N")[..12];

    static readonly JsonWriterOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The filter round every call of a tool: the call, and then its record. Without a folder, the call alone.</summary>
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Calls(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (request, cancel) =>
        {
            if (Folder is not { } folder) return await next(request, cancel);
            var info = request.Server.ClientInfo;
            return await Recorded(folder, request.Params?.Name ?? "", request.Params?.Arguments?.AsReadOnly(),
                info == null ? null : $"{info.Name} {info.Version}", () => next(request, cancel).AsTask());
        };

    /// <summary>
    /// A call, and its line in the record of the folder: its result as it is, once the line is written; one that cannot
    /// be written, an error that says so in its place. (Apart from the filter, for the tests.)
    /// </summary>
    public static async Task<CallToolResult> Recorded(string folder, string tool, IReadOnlyDictionary<string, JsonElement>? arguments, string? client,
        Func<Task<CallToolResult>> call)
    {
        var read = new Read();
        Workbook.Calculated.Value = read.Note;
        var began = DateTimeOffset.Now;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        CallToolResult result;
        try { result = await call(); }
        catch (Exception e)
        {
            // (Thrown past the tool: the SDK answers it as an error, with what was thrown. Recorded as that, and thrown
            // on; where it cannot be recorded, what was thrown is not handed either. It was thrown on all the same, and
            // an answer the record has no line of went out. Code review of 2026-12-17, I. A call given up is answered
            // by nothing.)
            var lost = await Write(folder, Line(began, clock.Elapsed, tool, arguments, client, null, read, e), began);
            if (lost == null || e is OperationCanceledException) throw;
            return Withheld($"The call failed, and what it failed with is withheld: it could not be put in the record of what this server hands an AI, which SORO_MCP_RECORD asks for ({lost}). What it had written by then (a book, a CSV file, an export), if anything, is written.", folder);
        }
        var unwritten = await Write(folder, Line(began, clock.Elapsed, tool, arguments, client, result, read, null), began);
        // (What the call does it has done by now: a book, a CSV file or an export it writes is written. Said, or the AI,
        // told only that there is no answer, may do it once more.)
        return unwritten == null ? result
            : Withheld($"The answer is withheld: it could not be put in the record of what this server hands an AI, which SORO_MCP_RECORD asks for ({unwritten}). The call itself was carried out: what it writes (a book, a CSV file, an export), if anything, is written.", folder);
    }

    static CallToolResult Withheld(string why, string folder) => new()
    {
        Content = [new TextContentBlock { Text = $"{why} Do not call it again before the user has seen to the record, in {folder}; tell them." }],
        IsError = true,
    };

    /// <summary>The tables a call read, each once: from the books it calculated or answered from.</summary>
    public sealed class Read
    {
        readonly List<(string Table, int Rows, string[] Files)> _tables = [];

        public void Note(Workbook book)
        {
            var reading = book.Tables.Where(t => t.FilesRead.Count > 0)
                .Select(t => (t.Name, t.RowCount, Files: t.FilesRead.Select(Packed.Shown).Distinct(Workbook.PathComparer).ToArray())).ToList();
            lock (_tables)
                foreach (var one in reading)
                {
                    // (The same table of the same files, met again (a scenario, a solve's tries): its last rows.)
                    int at = _tables.FindIndex(k => k.Table == one.Name && k.Files.SequenceEqual(one.Files, Workbook.PathComparer));
                    if (at >= 0) _tables[at] = one; else _tables.Add(one);
                }
        }

        public List<(string Table, int Rows, string[] Files)> Tables { get { lock (_tables) return [.. _tables]; } }
    }

    /// <summary>The line of one call, as it is written (public for the tests).</summary>
    public static byte[] Line(DateTimeOffset began, TimeSpan took, string tool, IReadOnlyDictionary<string, JsonElement>? arguments,
        string? client, CallToolResult? result, Read read, Exception? thrown)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, Plain))
        {
            json.WriteStartObject();
            json.WriteString("time", began.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz"));
            json.WriteNumber("ms", (long)took.TotalMilliseconds);
            json.WriteString("server", Server);
            json.WriteNumber("process", Environment.ProcessId);
            if (client != null) json.WriteString("client", client);
            json.WriteString("tool", tool);
            json.WriteStartObject("arguments");
            if (arguments != null) foreach (var (name, value) in arguments) { json.WritePropertyName(name); value.WriteTo(json); }
            json.WriteEndObject();
            var text = result == null ? null : string.Join("\n", result.Content.OfType<TextContentBlock>().Select(b => b.Text));
            json.WriteBoolean("error", thrown != null || result?.IsError == true);
            if (thrown != null) json.WriteString("thrown", $"{thrown.GetType().Name}: {thrown.Message}");
            if (text != null)
            {
                json.WriteNumber("chars", text.Length);
                json.WriteString("sha256", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
                // (The guide is Soro's own text, the same in every call of a version: its size and hash say which it was.)
                if (tool != "soro_readGuide") json.WriteString("answer", text);
                int other = result!.Content.Count(b => b is not TextContentBlock);
                if (other > 0) json.WriteNumber("otherContent", other);
            }
            json.WriteStartArray("read");
            foreach (var (table, rows, files) in read.Tables)
            {
                json.WriteStartObject();
                json.WriteString("table", table);
                json.WriteNumber("rows", rows);
                json.WriteStartArray("files");
                foreach (var file in files) json.WriteStringValue(file.Replace('\\', '/'));
                json.WriteEndArray();
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        stream.WriteByte((byte)'\n');
        return stream.ToArray();
    }

    // The line written at the end of the day's file. Null: written; else why not. (Other servers write to the same file:
    // it is opened alone, and tried again while another has it.)
    static async Task<string?> Write(string folder, byte[] line, DateTimeOffset began)
    {
        try { await Append(folder, began, line); return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Console.Error.WriteLine($"record: {e}");
            return e.Message;
        }
    }

    /// <summary>A line put at the end of the file of its day in the folder.</summary>
    public static async Task Append(string folder, DateTimeOffset day, byte[] line, CancellationToken cancel = default)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"soro-mcp-{day:yyyy-MM-dd}.jsonl");
        for (int tried = 0; ; tried++)
        {
            try
            {
                // (Alone while it writes. On Windows another may read it meanwhile and none write. Elsewhere the runtime
                // holds a file by a lock that only `None` makes exclusive: with `Read`, two servers both wrote from where
                // the end was when each opened, one over the other, and lines were lost (the tests of the CI on Linux and
                // macOS: 182 lines of 320). DESIGN.md §11.250.)
                await using var stream = new FileStream(file, FileMode.Append, FileAccess.Write, OperatingSystem.IsWindows() ? FileShare.Read : FileShare.None);
                await stream.WriteAsync(line, cancel);
                stream.Flush(true);
                return;
            }
            catch (IOException) when (tried < 250 && File.Exists(file)) { await Task.Delay(20, cancel); }
        }
    }
}