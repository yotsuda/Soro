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
/// tables it read with their rows and files. For one who has to say afterwards what went to the AI (a review of a
/// policy, an audit): the answer is what went, word for word; the tables, what it was drawn from. An answer that
/// cannot be recorded is not given: the call says why, as an error.
/// </summary>
public static class CallRecord
{
    /// <summary>The folder the record is written in; null: no record (the default).</summary>
    public static string? Folder { get; set; } =
        Environment.GetEnvironmentVariable("SORO_MCP_RECORD") is { Length: > 0 } folder ? Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder)) : null;

    // (This process among others writing to the same day: the server, by a name of its own, and its process.)
    static readonly string Server = Guid.NewGuid().ToString("N")[..12];

    static readonly JsonWriterOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The filter round every call of a tool: the call, and then its record. Without a folder, the call alone.</summary>
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Calls(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (request, cancel) =>
        {
            if (Folder is not { } folder) return await next(request, cancel);
            var read = new Read();
            Workbook.Calculated.Value = read.Note;
            var began = DateTimeOffset.Now;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            CallToolResult result;
            try { result = await next(request, cancel); }
            catch (Exception e)
            {
                // (Thrown past the tool: the SDK answers it as an error. Recorded as that, and thrown on.)
                await Write(folder, began, clock.Elapsed, request, null, read, e, CancellationToken.None);
                throw;
            }
            var unwritten = await Write(folder, began, clock.Elapsed, request, result, read, null, CancellationToken.None);
            return unwritten == null ? result : new CallToolResult
            {
                Content = [new TextContentBlock { Text = $"Not answered: the answer could not be put in the record of what this server hands an AI ({unwritten}), which SORO_MCP_RECORD asks for. Tell the user: the record is in {folder}." }],
                IsError = true,
            };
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
    static async Task<string?> Write(string folder, DateTimeOffset began, TimeSpan took, RequestContext<CallToolRequestParams> request,
        CallToolResult? result, Read read, Exception? thrown, CancellationToken cancel)
    {
        var info = request.Server.ClientInfo;
        var line = Line(began, took, request.Params?.Name ?? "", request.Params?.Arguments?.AsReadOnly(), info == null ? null : $"{info.Name} {info.Version}", result, read, thrown);
        try { await Append(folder, began, line, cancel); return null; }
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
                await using var stream = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read);
                await stream.WriteAsync(line, cancel);
                stream.Flush(true);
                return;
            }
            catch (IOException) when (tried < 250 && File.Exists(file)) { await Task.Delay(20, cancel); }
        }
    }
}