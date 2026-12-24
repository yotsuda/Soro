using ModelContextProtocol;
using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Soro.Mcp;

/// <summary>An edit to a book: <see cref="Old"/> copied from the book as it stands, replaced by <see cref="New"/>.</summary>
public sealed record BookEdit(
    [property: Description("What replaces it. Empty with `block`: the block is taken out.")] string New,
    [property: Description("Text copied exactly from the book: a line or several. It must occur once, unless `all` is true. Left out with `block` or `rename`. Left out, without them: `new` is added to the book: a table at its end, a `page` before its tables.")] string? Old = null,
    [property: Description("Replace every occurrence instead of exactly one.")] bool All = false,
    [property: Description("Instead of `old`: a block by the start of its first line, at the margin (`page 所見`, `table タイムアウト`, `check 名前`). The whole block, its first line and every line under it, is replaced by `new` (the block written anew, its first line too). For rewriting a page or a table without copying it, or putting a line before or after one at the margin (`new` is that line and the new one). A section of a page by the start of its heading, `page 所見 ## 2.`: the heading and what is under it, as far as the next heading (`new` written at the margin is set in as the page is).")] string? Block = null,
    [property: Description("Instead of `old`: a name of the book (a value, a mark, a named check, a table, pivot or pair, a chart, a fit), renamed to `new` on its own line and wherever the book says it, in formulas and in a page's `{{ }}`: not in quotes, comments, the words of a page, nor another name it is part of. Refused if a column has that name too.")] string? Rename = null);

/// <summary>A change to the rows of a CSV file; see <see cref="RowOp"/>.</summary>
public sealed record RowChange(
    [property: Description("`set` (one cell), `add` (a new row at the end) or `delete` (a row).")] string Op,
    [property: Description("For `set` and `delete`: the row, by its key as the book shows it (`設計`; `2027-01, 外注費` for a key of two columns). In a table without a key: `#3` for the third row of data.")] string? Row = null,
    [property: Description("For `set`: the column. Only a column of the data: a calculated one changes through its formula.")] string? Column = null,
    [property: Description("For `set`: the new text of the cell, written as in a CSV file (`80000`, not `80000円`). Empty to clear it.")] string? Value = null,
    [property: Description("For `add`: the cells of the new row, column name to text. A column left out is empty.")] Dictionary<string, string>? Values = null);

/// <summary>
/// The tools an AI keeps books with. The book is small and is read and written whole; the CSV files
/// may be large and are never read whole: they are inspected, queried and changed a row at a time.
/// </summary>
[McpServerToolType]
public static class BookTools
{
    public const string Instructions =
        "Soro is a spreadsheet language: a book (.soro file) sits beside plain CSV files and gives them types, calculated columns, pivots and checks; "
        + "Soro calculates and reports what does not add up, naming the row and the reason. "
        + "When a calculation over tabular data is to be built and kept (an estimate, a budget against actuals, a comparison of measurements, a profit and loss table) "
        + "and no other format is named, write a Soro book. "
        + "Read soro_readGuide once before writing the first book; for a task (reading logs, measurements, budget against actuals, an estimate, putting data right, presenting what you found), read its part `tasks:NAME` first (`tasks:logs`, `tasks:measure`, `tasks:budget`, …; of logs that part alone is enough to begin: it says when to read more). Look at a data file (CSV, rows of JSON, a log, a text of columns at fixed places) with soro_inspectFile instead of reading it. "
        + "Write and change a book only with soro_proposeBook, which writes it only if it can be read, and returns every table, total, check and finding; read one with soro_readBook. "
        + "soro_explain shows how one cell got its value, soro_query answers a question without changing anything, and soro_editRows changes cells and rows of the CSV files by key. "
        + "soro_solve finds values for a `solve` block of the book (what price breaks even, how to share out a budget: conditions to meet, something to make as large or small as it can be) and says whether what it found is the best there is: use it instead of trying values yourself. "
        + "soro_export hands the book on as an Excel workbook that calculates the same things itself: formulas, not results; or, with `tab`, one page of it as Markdown with what it quotes put in and its charts as pictures, to send to someone without Soro; or as one HTML file, a PDF or a Word document to hand in (an `output` ending in .html, .pdf or .docx).";

    // What went wrong in a tool, said to the AI that called it: thrown, the SDK said only that an error occurred, and the
    // AI could tell neither why nor what to do (a file held by another program, a path it may not read). Said on stderr too.
    static string Reported(string tool, Func<string> run)
    {
        try { return run(); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Console.Error.WriteLine($"{tool}: {e}");
            return Failed($"{tool} did not get through: {e.Message} ({e.GetType().Name})");
        }
    }

    // A call that did what it was asked for answers as it is; one that did not (nothing written, nothing exported, no
    // book there, an exception) says why in the same text, and is marked an error too (`isError`), so that a client
    // and the AI can tell it from an answer without reading it (the review of 0.2.0). Marked by the call, on a box the
    // filter round each call hands down to it.
    static readonly AsyncLocal<System.Runtime.CompilerServices.StrongBox<bool>?> Failing = new();

    /// <summary>What a call that did not do what it was asked answers: the reason, and the call marked as an error.</summary>
    static string Failed(string why)
    {
        if (Failing.Value is { } box) box.Value = true;
        return why;
    }

    /// <summary>The filter round every call of a tool: a call that said <see cref="Failed"/> answers with `isError`.</summary>
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> MarkFailures(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (request, cancel) =>
        {
            var box = new System.Runtime.CompilerServices.StrongBox<bool>();
            Failing.Value = box;
            var result = await next(request, cancel);
            if (box.Value) result.IsError = true;
            return result;
        };

    /// <summary>Whether a call of a tool would be marked an error (for the tests, which call the tools without the filter).</summary>
    public static async Task<(string Answer, bool Failed)> Marked(Func<Task<string>> call)
    {
        var box = new System.Runtime.CompilerServices.StrongBox<bool>();
        Failing.Value = box;
        var answer = await call();
        return (answer, box.Value);
    }

    // Where the client works (its roots: folders, as file URIs), when it says: a file written outside them is refused, so
    // that a path an AI was talked into (a prompt injected in what it read) writes nowhere the user did not open. A client
    // that names no roots is not asked; it is the user's own, which runs this server where they chose.
    // (Roots are deprecated as of the specification of 2026-07-28 (SEP-2577), which names nothing in their place: MCP9005.
    // They are asked for as long as a client says it has them, as the guard has nothing else to go by: the warning is
    // put out here, and here alone. When the SDK takes them away this no longer compiles, and the guard is decided anew.)
#pragma warning disable MCP9005
    static async Task<string?> OutsideRoots(McpServer server, string path, CancellationToken cancel) =>
        await Roots(server, cancel) switch
        {
            (_, { } unknown) => Unknown(path, unknown),
            ({ } folders, _) => Refused(path, folders),
            _ => null,
        };

    /// <summary>A write refused because the path is in none of the folders: why, and the call marked an error. Null: not refused.</summary>
    public static string? Refused(string path, IReadOnlyList<string> folders) => Outside(path, folders) is { } why ? Failed(why) : null;

    /// <summary>
    /// A write refused because the client says it has folders and did not say which (its answer failed): not written,
    /// as though it had none. It was written anywhere then, as by a client that names none. Code review of 2026-12-21, 5.
    /// </summary>
    public static string Unknown(string path, string why) =>
        Failed($"Not written: {Path.GetFullPath(path)}: this client works in folders it did not name when asked ({why}), and so whether the file is in one of them cannot be told. Ask again, or ask the user to write it.");

    // Whether a file may be written, asked of each file a call writes: why not, or null.
    static Func<string, string?>? Keeping((List<string>? Folders, string? Unknown) roots) => roots switch
    {
        (_, { } unknown) => file => $"Not written: {Path.GetFullPath(file)}: this client works in folders it did not name when asked ({unknown}).",
        ({ } folders, _) => file => Outside(file, folders),
        _ => null,
    };

    // The folders the client works in; null when it names none. `Unknown`: it says it has them, and did not answer
    // which (what went wrong), or named only places that are no folders of this machine.
    static async Task<(List<string>? Folders, string? Unknown)> Roots(McpServer server, CancellationToken cancel)
    {
        if (server.ClientCapabilities?.Roots == null) return (null, null);
        try
        {
            var listed = await server.RequestRootsAsync(new ModelContextProtocol.Protocol.ListRootsRequestParams(), cancel);
            return FoldersOf([.. listed.Roots.Select(r => r.Uri)]);
        }
        catch (Exception e) when (e is not OperationCanceledException) { return (null, e.Message); }
    }
#pragma warning restore MCP9005

    /// <summary>
    /// The folders among the roots a client names. None at all (an editor with no folder open): it works in no folder, and
    /// is as one that names none, not limited; refused, a book opened by itself could never be written. But where it
    /// names some and none of them is a folder of this machine (`vscode-vfs:`, another's), it does work somewhere, and
    /// nowhere this server can write: `Unknown`, and nothing is written. (They were dropped, and what was left, nothing,
    /// was taken for "anywhere". Code review of 2026-12-22, 3.)
    /// </summary>
    public static (List<string>? Folders, string? Unknown) FoldersOf(IReadOnlyList<string> roots)
    {
        if (roots.Count == 0) return (null, null);
        List<string> folders = [.. roots.Select(r => Uri.TryCreate(r, UriKind.Absolute, out var u) && u.IsFile ? Path.GetFullPath(u.LocalPath) : null).OfType<string>()];
        return folders.Count > 0 ? (folders, null) : (null, $"it named {string.Join(", ", roots)}, no folder of this machine");
    }

    /// <summary>
    /// Why a path may not be written, when it is in none of the folders (none: anywhere); else null. It only says: the
    /// call that refuses for it marks itself (<see cref="Refused"/>). (It marked the call itself, and soro_inspectFile,
    /// which asks it to say where a book may be written, answered as an error whenever the data was outside the
    /// client's folders: the whole answer, a draft of a book with it, came back as a failure. Soro-Lab r48.)
    /// </summary>
    /// <remarks>
    /// Where the path is on the disk, not as it is written: a folder among the client's that is a link to elsewhere (a
    /// junction, a symbolic link) holds nothing of its own, and `LINK/book.soro` was written where the link led,
    /// outside every folder, the letters of the path being inside one. The folders too are taken where they are. Code
    /// review of 2026-12-17, G.
    /// </remarks>
    public static string? Outside(string path, IReadOnlyList<string> folders)
    {
        if (folders.Count == 0) return null;
        var full = Path.GetFullPath(path);
        string real;
        List<string> within;
        try { (real, within) = (WhereItIs(full), [.. folders.Select(WhereItIs)]); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return $"Not written: where {full} is on the disk could not be told ({e.Message}), and so not whether it is in the folders this client works in ({string.Join(", ", folders)}).";
        }
        bool Under(string folder) => string.Equals(real, folder, Workbook.PathComparison)
            || real.StartsWith(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar, Workbook.PathComparison);
        return within.Any(Under) ? null
            : $"Not written: {full}{(string.Equals(real, full, Workbook.PathComparison) ? "" : $" (which is {real}, through a link)")} is outside the folders this client works in ({string.Join(", ", folders)}). Write it in one of them, or ask the user to open its folder there. (A copy of a book as it stands needs no writing of it: copy the file, .soro and the files it reads by a path beside it.)";
    }

    /// <summary>
    /// A path as the disk has it: the part of it that is there, each link in it followed to where it leads, and the
    /// rest (what is yet to be written) as it is written.
    /// </summary>
    public static string WhereItIs(string full)
    {
        var rest = new Stack<string>();
        string? there = full;
        while (there != null && !Directory.Exists(there) && !File.Exists(there))
        {
            if (Path.GetFileName(there) is { Length: > 0 } name) rest.Push(name);
            there = Path.GetDirectoryName(there);
        }
        if (there == null) return full;
        // (A link may lead through another: until nothing in it is one. A ring of links ends with what the system says of it.)
        for (int turn = 0; turn < 40; turn++)
        {
            string root = Path.GetPathRoot(there) ?? "";
            string at = root;
            bool led = false;
            foreach (var part in there[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
            {
                at = Path.Combine(at, part);
                FileSystemInfo info = Directory.Exists(at) ? new DirectoryInfo(at) : new FileInfo(at);
                if (info.LinkTarget == null) continue;
                at = Path.GetFullPath((info.ResolveLinkTarget(returnFinalTarget: true) ?? info).FullName);
                led = true;
            }
            there = at;
            if (!led) break;
        }
        foreach (var name in rest) there = Path.Combine(there, name);
        return there;
    }

    /// <summary>The tasks the guide tells (`tasks:NAME`), each with the words its sections are headed by.</summary>
    static readonly (string Name, string[] Headed)[] Tasks =
    [
        ("logs", ["logs:", "presenting"]), ("measure", ["measurements", "presenting"]), ("budget", ["budget"]), ("estimate", ["estimate"]), ("data", ["putting data"]), ("presenting", ["presenting"]), ("handing", ["handing"]),
    ];
    static IEnumerable<string> TaskNames => Tasks.Select(t => t.Name);

    // The section a reading of logs begins with, and the headings in it from which its second part (`tasks:logs2`) and
    // its third (`tasks:logs3`) run.
    const string LogsBegin = "Logs: what happened", LogsTables = "### 1. ", LogsLater = "### 4. ";

    /// <summary>The sections of the guide to writing that only logs need: in `write:logs`, and in `write` as their headings alone.</summary>
    static readonly string[] OfLogs = ["### 3.2 ", "### 3.3 ", "### 3.6 ", "### 3.7 ", "### 3.9 ", "### 3.11 "];

    /// <summary>The guide to writing: `write` without the sections of logs (each left as its heading and where it is),
    /// `write:logs` those sections alone. Null: no such part. (There was a `write:all`, the two at once: more than one
    /// answer holds, it went to a file and was read from there in pieces. Soro-Lab c02, DESIGN.md §11.392.)</summary>
    public static string? Writing(string guide, string which)
    {
        if (which is not ("" or "logs")) return null;
        bool logs = which == "logs";
        var kept = new System.Text.StringBuilder();
        bool ofLogs = false;
        foreach (var line in guide.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal) || line.StartsWith("### ", StringComparison.Ordinal))
            {
                ofLogs = OfLogs.Any(h => line.StartsWith(h, StringComparison.Ordinal));
                if (ofLogs && !logs) { kept.Append(line).Append("\n\nIn the part `write:logs` (with 3.2, 3.3, 3.6, 3.7, 3.9 and 3.11: what logs need).\n\n"); continue; }
            }
            if (logs ? ofLogs || line.StartsWith("# ", StringComparison.Ordinal) : !ofLogs) kept.Append(line).Append('\n');
        }
        return kept.ToString().TrimEnd('\n') + (logs
            ? "\n\n(This is the part of the guide to writing for logs: a log written as text, a table of several sources and `zone`, marks, `mask`, `pair`, rows in time and runs. The rest is `write`.)\n"
            : "\n\n(Sections 3.2, 3.3, 3.6, 3.7, 3.9 and 3.11 are in `write:logs`.)\n");
    }

    /// <summary>The guide to the tasks, of one task: what stands before the first task, what holds always, and the sections of that task. Null: no such task.</summary>
    public static string? OneTask(string guide, string task)
    {
        // (`logs` in three: what is enough to write the first book, `logs2`, a table for each kind of file and the
        // questions (steps 1 to 3), and `logs3`, what a reading goes on with (marks, what ran and did not end, the book
        // left, lines that took long, what went wrong for others, presenting). Whole it was 55 KB, more than one answer
        // of a tool holds: Soro-Lab r48, DESIGN.md §11.254. In two, a session read 100 KB before its first book, which
        // the draft of soro_inspectFile alone would have written: Soro-Lab r112, §11.408.)
        int asked = task switch { "logs2" => 2, "logs3" => 3, _ => 1 }, part = 1;
        if (asked > 1) task = "logs";
        if (Tasks.FirstOrDefault(t => t.Name == task).Headed is not { } headed) return null;
        var kept = new System.Text.StringBuilder();
        bool keep = true;
        foreach (var line in guide.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                keep = line.Contains("Always", StringComparison.OrdinalIgnoreCase) || headed.Any(h => line.Contains(h, StringComparison.OrdinalIgnoreCase));
                if (task == "logs" && keep) part = line.Contains("Always", StringComparison.OrdinalIgnoreCase) || line.Contains(LogsBegin, StringComparison.OrdinalIgnoreCase) ? 1 : 3;
            }
            if (task == "logs" && keep && part < 3) part = line.StartsWith(LogsTables, StringComparison.Ordinal) ? 2 : line.StartsWith(LogsLater, StringComparison.Ordinal) ? 3 : part;
            if (keep && (task != "logs" || part == asked || line.StartsWith("# ", StringComparison.Ordinal))) kept.Append(line).Append('\n');
        }
        string others = string.Join(", ", TaskNames.Where(n => n != task));
        return kept.ToString().TrimEnd('\n') + (task != "logs" ? $"\n\n(This is the part of the guide to tasks for `{task}`. The others: {others}; `tasks` gives all of them.)\n"
            : asked == 3 ? $"\n\n(This is the third part of the guide to reading logs, steps 4 to 6 and after. `tasks:logs`: where to begin; `tasks:logs2`: a table for each kind of file, one table of them all, questions. The other tasks: {others}.)\n"
            : asked == 2 ? $"\n\n(This is the second part of the guide to reading logs. `tasks:logs`: where to begin; `tasks:logs3`: marks, when something ran and what did not end, checks and the page, lines that took long, what went wrong for others, presenting. The other tasks: {others}.)\n"
            : $"\n\n(This is the first part of the guide to reading logs: enough to write the book, ask it and write its page. When there is more to read of, and where, is said at its head: `tasks:logs2`, `tasks:logs3`. The other tasks: {others}; `tasks` gives all of them.)\n");
    }

    [McpServerTool(Name = "soro_readGuide", ReadOnly = true, Idempotent = true)]
    [Description("The guide, in two parts. `write` (the default): how to write a Soro book: every line, types and expressions, pivots, fit, solve, scenarios, bookmarks, and what Soro refuses to guess; read it once before writing the first book. What only logs need (a log written as text, a table of several sources, `zone`, marks, `mask`, `pair`, the rows `after`, `during` and `at` a time, runs) is its part `write:logs`. `tasks`: how to go about a task with Soro, step by step: reading logs (several applications, by time, bookmarks), measurements (units, a line through them), budget against actuals, an estimate and what-if, putting data right, handing a book on; `tasks:NAME` gives one task alone, and is short.")]
    public static string ReadGuide([Description("`write` (how to write a book), `write:logs` (what logs need of it), `tasks` (how to go about a task), or `tasks:NAME` for one task with what holds for all: logs (enough to begin; logs2: a table for each kind of file, the questions; logs3: marks, what ran, the page), measure, budget, estimate, data, presenting, handing.")] string part = "write")
        => Reported("soro_readGuide", () =>
    {
        string asked = part.Trim().ToLowerInvariant();
        // (`tasks:logs`: one task of them, with what holds for every task: a session that read logs read through
        // budgets and estimates for it. DESIGN.md §11.131.)
        string? task = asked.StartsWith("tasks:", StringComparison.Ordinal) || asked.StartsWith("task:", StringComparison.Ordinal) ? asked[(asked.IndexOf(':') + 1)..].Trim() : null;
        // (`write` whole was 79 KB: more than one answer holds, and it went to a file read in pieces. `write:logs`
        // takes out what only logs need. DESIGN.md §11.203.)
        string? writing = asked is "write" or "" ? "" : asked.StartsWith("write:", StringComparison.Ordinal) ? asked[6..].Trim() : null;
        string name = task != null ? "TASKS_FOR_LLM.md" : writing != null ? "GUIDE_FOR_LLM.md" : asked is "tasks" or "task" ? "TASKS_FOR_LLM.md" : "";
        string parts = $"the parts are `write` (how to write a book), `write:logs` (what logs need of it), `tasks` (how to go about a task) and `tasks:NAME` (one task: {string.Join(", ", TaskNames)})";
        if (name.Length == 0) return $"There is no part '{part}': {parts}.";
        using var stream = typeof(BookTools).Assembly.GetManifestResourceStream(name);
        if (stream is null) return "The guide is missing from this build.";
        string guide = new StreamReader(stream).ReadToEnd();
        if (writing != null) return Writing(guide, writing) ?? $"There is no part '{part}': {parts}.";
        return task == null ? guide : OneTask(guide, task) ?? $"There is no task '{task}' in the guide: the tasks are {string.Join(", ", TaskNames)} (`tasks:logs`), or `tasks` for all of them.";
    });

    [McpServerTool(Name = "soro_inspectFile", ReadOnly = true, Idempotent = true)]
    [Description("Of a folder: the files under it by their kinds, and a book to start from that reads them all (a table for each kind, one table of them all by time, a pair where rows begin and end something), read on a few files. Of a file: describes a data file without returning its rows (CSV, TSV, rows of JSON, a log written as text, a text of columns at fixed places): for each column its kind (number, date, yearMonth, text), how many cells are empty, its range or its values, and the cells that do not fit; then a start for the `table` that reads it, and of a log whose rows begin and end something (a job, by its id), the `pair` that gives each beginning its end. Also a log written as text (.log, .txt): its first lines, the kinds of its lines and how many of each, a `pattern` and a `lines` to read it by; and a text of columns at fixed places, with the `widths` to cut it by; and a workbook of Excel (.xlsx), each sheet with the `range` that reads its table; and a database (SQLite, LiteDB 5: by its bytes, whatever its name), its tables and their rows, each read as a table of its own; and a log of Windows events (.evtx), its kinds of event and the columns each fills. What looks like a secret (a token, a password written out) is said by kind and line, never shown. Use it before writing a table, instead of reading the file.")]
    public static async Task<string> InspectFile(McpServer server, [Description("A folder's absolute path (its files by their kinds, and a book that reads them all), or a file's: CSV or TSV, rows of JSON (.jsonl, .ndjson, .json, .log), a log written as text (.log, .txt), a text of columns at fixed places, a workbook of Excel (.xlsx; one sheet: C:/…/成績.xlsx/課題1), or a database (one table: C:/…/History/urls). Or a pattern of files, as a table's `from` writes one (C:/…/Logs/*_Jobs.log): whether one table reads them all, and by what.")] string path,
        CancellationToken cancel = default)
    {
        // (Where a book may be written, said where the data is looked at: a book proposed beside data outside those
        // folders was refused, and its whole text sent again. DESIGN.md §11.131.)
        var (folders, _) = await Roots(server, cancel);
        // (Of a folder: the folder itself is where the files are, not the one above it.)
        return Reported("soro_inspectFile", () => Inspector.Describe(path) + WhereToWrite(Directory.Exists(path) ? Path.Combine(path, "_") : path, folders));
    }

    /// <summary>Said after what a file is: where a book that reads it may be written, when the file is in none of the folders the client works in.</summary>
    public static string WhereToWrite(string path, IReadOnlyList<string>? folders) =>
        folders is not { Count: > 0 } || Outside(path, folders) == null ? ""
            : $"\n\nA book is written in a folder this client works in ({string.Join(", ", folders)}), not beside this file: soro_proposeBook writes nowhere else. It reads the file by its path in quotes (`folder \"{Path.GetDirectoryName(Path.GetFullPath(path.Replace('*', '_').Replace('?', '_')))!.Replace('\\', '/')}\"` at the margin, or `from \"…\"`).";

    // How reading a book of many files goes is sent to the client as progress (when it asked for it).
    static void Tell(IProgress<ProgressNotificationValue>? progress) =>
        Workbook.Progress.Value = progress == null ? null : (done, of, what) => progress.Report(new ProgressNotificationValue { Progress = done, Total = of, Message = what });

    // What a book answers, and how long it took. A book answers one question at a time: what was waited for another to be
    // done is said apart, or a question of a moment, asked behind one of three minutes, said it took three minutes
    // itself, and the wrong one was looked into (DESIGN.md §11.118).
    static string Asked(string path, Func<Workbook, string> ask)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var (book, since) = BookCache.Get(path);
        // (Kept from a call before, it was not calculated now: what it read is what this answer is drawn from all the same.)
        Workbook.Calculated.Value?.Invoke(book);
        // (The book is known to this session as it stands: a whole text may be put in its place.)
        BookWriter.Saw(path);
        var got = clock.Elapsed;
        lock (book)
        {
            var waited = clock.Elapsed - got;
            var answer = ask(book);
            return answer + "\n" + TextReport.Took(book, clock.Elapsed - waited, since, waited);
        }
    }

    // (The attributes stand right over the tool: put over `Tell`, they made it the tool, and soro_readBook answered nothing.)
    [McpServerTool(Name = "soro_readBook", ReadOnly = true, Idempotent = true)]
    [Description("Calculates a book and returns it: every value, each table and pivot with its first rows and totals, how the checks came out, every finding with its line, and the source text to copy `old` from for soro_proposeBook.")]
    public static string ReadBook(
        [Description("The book's absolute path (.soro).")] string path,
        [Description("How many rows of each table to show (default 10).")] int rows = 10,
        IProgress<ProgressNotificationValue>? progress = null)
        => Reported("soro_readBook", () =>
    {
        if (!File.Exists(path)) return Failed($"No book at {path}.");
        Tell(progress);
        var text = File.ReadAllText(path);
        return Asked(path, book => TextReport.Render(book, Math.Max(rows, 0))) + "\n\n## Source\n\n```soro\n" + text + (text.EndsWith('\n') ? "" : "\n") + "```\n";
    });

    /// <summary>The command that opens a file in VS Code (`code`); null: a book that is made is not opened (a test).</summary>
    public static string? OpenInCode { get; set; }

    // A book opened in VS Code, in the window open there. What the command says is kept off this server's output,
    // which is the protocol. What is told of it, said as far as it is known: `code` hands the file to VS Code and ends,
    // and whether a window showed it is not seen here. "Opened in VS Code" was said as soon as `code` started, was passed
    // on to the user as so, and no window had opened (Soro-Lab r92): it waits for `code` to end, a few seconds at most,
    // and says how it ended. Null: no command (a test). (As Kakiwari opens a deck it made.)
    public static string? Open(string path, string? command = null)
    {
        if ((command ?? OpenInCode) is not { } code) return null;
        string file = Path.GetFullPath(path);
        string Yourself(string why) => $" VS Code did not open it ({why}): to open it, `code \"{file}\"`.";
        try
        {
            // (`code` is a .cmd on Windows: through cmd.exe, as a shell runs it; the whole line in one more pair of quotes.)
            bool windows = OperatingSystem.IsWindows();
            // (A `%` in the path: cmd.exe reads `%NAME%` as a variable even between quotes, and would hand VS Code another
            // path, or none. Not opened: said, with the line to open it by. Code review of 2026-12-21, 15.)
            if (windows && file.Contains('%')) return Yourself("its path holds %, which cmd.exe, which `code` runs through, would read as a variable");
            var start = new System.Diagnostics.ProcessStartInfo(windows ? "cmd.exe" : code)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            // (By its whole path, found on PATH here: cmd.exe runs a .cmd named in quotes and found on PATH with `%~dp0` the
            // folder it was started in, not the .cmd's own, and VS Code's `code.cmd` starts `"%~dp0..\Code.exe"`: from
            // the user's folder it ran `C:\Users\…\..\Code.exe`, which is not there, and ended with 9009. Soro-Lab r96.)
            if (windows) start.Arguments = $"/d /s /c \"\"{OnPath(code)}\" --reuse-window \"{file}\"\"";
            else { start.ArgumentList.Add("--reuse-window"); start.ArgumentList.Add(file); }
            using var process = System.Diagnostics.Process.Start(start);
            if (process is null) return Yourself("`code` could not be started");
            process.StandardInput.Close();
            _ = process.StandardOutput.ReadToEndAsync();
            var said = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromSeconds(5)))
                return " Asked VS Code to open it (`code` had not ended after 5 s, so whether it did is not known): do not open it yourself unless the user does not see it.";
            string error = said.Wait(TimeSpan.FromSeconds(1)) ? said.Result.Trim() : "";
            // (What it said whole, on one line: cmd.exe's "is not recognized as …" is two lines, and the first alone was a
            // sentence cut in half, `'"…\Code.exe"' は、内部コマンドまたは外部コマンド、`. Soro-Lab r93, DESIGN.md §11.356.)
            string first = System.Text.RegularExpressions.Regex.Replace(error, @"\s*\r?\n\s*", " ").Trim();
            if (first.Length > 300) first = first[..300] + "…";
            // (9009: cmd.exe found no program by that name, `code` itself or the VS Code it starts.)
            if (windows && process.ExitCode == 9009) return Yourself($"VS Code was not found: cmd.exe could not find the program `code` runs, and ended with 9009{(first.Length > 0 ? ": " + first : "")}");
            if (process.ExitCode != 0) return Yourself($"`code` ended with {process.ExitCode}{(first.Length > 0 ? ": " + first : "")}");
            if (first.Length > 0) return $" Handed to VS Code to open, and `code` said: {first}. If the user does not see it, `code \"{file}\"`.";
            return " Handed to VS Code to open (`code` ended without an error): do not open it yourself.";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { return Yourself($"`code` could not be started: {e.Message}"); }
    }

    // A command of no folder, by the whole path of the first file of it on PATH (with an extension PATHEXT says, on
    // Windows); as it is where none is found, or it names a folder.
    public static string OnPath(string command, string? path = null)
    {
        if (command.IndexOfAny(['/', '\\']) >= 0 || Path.IsPathRooted(command)) return command;
        string[] extensions = Path.HasExtension(command) || !OperatingSystem.IsWindows() ? [""]
            : [.. (Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD").Split(';', StringSplitOptions.RemoveEmptyEntries)];
        foreach (var folder in (path ?? Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            foreach (var extension in extensions)
            {
                try { if (Path.Combine(folder.Trim('"'), command + extension) is var whole && File.Exists(whole)) return whole; }
                catch (ArgumentException) { }
            }
        return command;
    }

    [McpServerTool(Name = "soro_proposeBook", Destructive = true)]
    [Description("Writes a book, or changes one. Give `text` (the whole book) to create or replace it, or `edits` to change the book as it stands. A `text` at the path of a book you have not read or written (or one changed since) is refused, and says so: read it, write at another path, or say `replace: true`. The result is calculated first: if it cannot be read (a line that does not parse, a table, column or file that is not there) nothing is written and the findings say what to fix (what was refused so, a whole `text` or the book with the `edits` made, is kept for ten minutes: fix it with `edits` and `draft: true`, not by sending it again). Otherwise it is written, and you get every table (with its first rows; of a book that was there, the tables that changed and the lines of a page that are new), the totals, the checks and the findings (after an edit of a book this server wrote: those that are new, and those that are gone). A written book may still have findings from its data (an empty cell, a check that does not hold): read them.")]
    public static async Task<string> ProposeBook(McpServer server,
        [Description("The book's absolute path (.soro). Its CSV files are found from its folder.")] string path,
        [Description("The whole text of the book. Leave out when giving `edits`.")] string? text = null,
        [Description("Changes to the existing book. Each `old` is found in the book as it stands (soro_readBook's source), not in what another edit puts there; edits that change the same text are refused. To rewrite a whole page or table, give its `block` (`page 所見`) instead of copying it into `old`. Leave out when giving `text`.")] BookEdit[]? edits = null,
        [Description("How many rows of each table to show in the answer (default 5; a subset is said in a line, how many and its first row).")] int rows = 5,
        [Description("What the answer gives of a book that was there: `all` (the default: the tables that changed, the pages, the findings) or `findings` (the lines of the pages that are new, and the findings: for a small edit of a book you have read).")] string show = "all",
        [Description("With `text`, where a book stands that this session has not read or written: put this text in its place all the same (default false: such a book is not written over).")] bool replace = false,
        [Description("With `edits`, after a whole `text`, or `edits`, was refused (the book could not be read): the edits are made in that text (the whole text, or the book with those edits in it), kept for ten minutes, and the whole is proposed again without being sent (default false: the edits are made in the book as it stands).")] bool draft = false,
        IProgress<ProgressNotificationValue>? progress = null,
        CancellationToken cancel = default)
        => await OutsideRoots(server, path, cancel) ?? Reported("soro_proposeBook", () =>
    {
        Tell(progress);
        if (show is not ("all" or "findings")) return Failed($"`show` is `all` or `findings`, not '{show}'. Nothing was written.");
        bool created = !File.Exists(path);
        var made = new List<TextEdit>();
        for (int i = 0; i < (edits?.Length ?? 0); i++)
        {
            var e = edits![i];
            if (e.Rename is not { } renamed) { made.Add(new TextEdit(e.Old ?? "", e.New, e.All, e.Block)); continue; }
            // (A name renamed where the book as it was calculated says it: of the book on the disk, never of a draft.)
            if (draft || created || !string.IsNullOrEmpty(e.Old) || e.Block != null || e.All)
                return Failed($"Nothing was written. Edit {i + 1}: `rename` goes with `new` alone, in a book that is there (not with `draft`).");
            var (book, _) = BookCache.Get(path);
            TextEdit? one; string? wrong;
            lock (book) one = BookWriter.Renaming(book, path, File.ReadAllText(path), renamed, e.New ?? "", out wrong);
            if (one == null) return Failed($"Nothing was written. Edit {i + 1}: {wrong}");
            made.Add(one);
        }
        cancel.ThrowIfCancellationRequested();       // (given up before it was begun: nothing is written)
        var (written, message) = BookWriter.Propose(path, text, edits == null ? null : made, Math.Max(rows, 0), brief: show == "findings", replace: replace, draft: draft);
        // (A book made now is opened in VS Code, where its preview is: once, as the guide asked the writer to. §11.141.)
        if (!written) return Failed(message);
        if (created && Open(path) is { } opened) message = message.IndexOf('\n') is >= 0 and var at ? string.Concat(message.AsSpan(0, at), opened, message.AsSpan(at)) : message + opened;
        return message;
    });

    [McpServerTool(Name = "soro_explain", ReadOnly = true, Idempotent = true)]
    [Description("Shows how one cell got its value: its formula, the value of every name in it for that row, and the result. Name the cell as in a formula: 明細[\"設計\"].金額, 月次[2027-01, \"外注費\"].実績, or the name of a `value`.")]
    public static string Explain(
        [Description("The book's absolute path (.soro).")] string path,
        [Description("The cell: TABLE[KEY].COLUMN, with text keys in double quotes; or its row by what it is, first(TABLE where …).COLUMN, MARK.COLUMN; or a value by its name.")] string cell,
        [Description("Optional: the name of a scenario or the title of a test of the book. The cell is then explained as the book has it there (why a test failed, how a scenario came to its number).")] string? @in = null,
        IProgress<ProgressNotificationValue>? progress = null)
        => Reported("soro_explain", () =>
    {
        if (!File.Exists(path)) return Failed($"No book at {path}.");
        Tell(progress);
        return Asked(path, book =>
        {
            var of = book;
            if (@in is not null)
            {
                var (other, wrong) = Variants.BookOf(book, @in);
                if (other == null) return Failed(wrong!);
                of = other;
            }
            // (A cell that could not be explained says why, and is marked an error too, as soro_query: §11.235.)
            var unanswered = new System.Runtime.CompilerServices.StrongBox<bool>();
            Workbook.NotAnswered.Value = unanswered;
            try
            {
                var answer = of.Explain(cell);
                return unanswered.Value ? Failed(answer) : answer;
            }
            finally { Workbook.NotAnswered.Value = null; }
        });
    });

    [McpServerTool(Name = "soro_query", ReadOnly = true, Idempotent = true)]
    [Description("Answers a question about a book without changing it. `TABLE overview`, of a log, to begin with: who wrote and when, how often each writes and where it was silent for long against that (with the rows a silence stands between), the levels, the commonest kinds of row. `TABLE` or `TABLE where CONDITION` lists rows (明細 where 金額 > 100万円); `TABLE show COLUMN, COLUMN` with or without a condition after it lists those columns of them (明細 show 品目, 金額 where 金額 > 100万円); `sort COLUMN desc` and `top N` after it put them in order and keep so many (明細 sort 金額 desc top 10), by a column or by a name `show` gives a formula (明細 show 品目, 差 = 金額 - 予算 sort 差 desc); `at` among the columns is where each row is written (web.log:120). `TABLE marked` lists the rows the table bookmarks (`mark at web.log:120` at the margin of the book, `mark where 内容 has \"timeout\"` under the table), and `TABLE marked within 5 rows` each of them with 5 rows before and after it, a * before the marked ones (★ before a row a `mark at` names, bookmarked by hand, whether or not a condition marks it too): to read what happened about an event in a log; `TABLE marked within 30s` with the rows of so long before and after each, by time (`marked before 10s after 3min`: so long before, and so long after). `TABLE around 2026-11-12 14:53:22, 2026-11-13 10:19:01 within 30s` (or `around 他の表.時刻 within 30s`, each of its rows a moment; `before 10s after 3min` for a window that is not the same on both sides) the rows about those times, without a mark, under each moment. `where CONDITION` goes before `marked` and `around`, to look only at the rows it keeps: `全体 where 元 != \"ui\" around 2026-11-12 14:53:22 within 30s`. `TABLE at \"Agent.log:69864\"` the row written at that line, whole as the file has it, past what a cell keeps. `TABLE show count(), most = max(ms) where CONDITION by COLUMN, COLUMN top 5` counts by those columns without changing the book (`count()` when `show` is left out; what to show comes first, as in SQL), the groups of the most rows first when `count()` is shown (else the largest of the first), or as `sort most desc` after the columns says (by the names of what is shown): where the 401s are, which files are slowest. `having CONDITION` after the columns of `by`, before `sort`, keeps the groups it holds of, by the names of what is shown (`TABLE show n = count() by COLUMN having n > 10`; a condition of the rows is `where`). `TABLE col NAME = FORMULA, NAME = FORMULA show …` gives the question columns of its own, for a formula that several of the things shown, `where` or `by` read: the columns the book would have, and the answer ends with their lines to copy into it. Anything else is an expression as in a `value` line, answered with the values it used: sum(明細.金額 where 役割 = \"実装\"), count(取引.金額 where 月 = 2027-01).")]
    public static string Query(
        [Description("The book's absolute path (.soro).")] string path,
        [Description("`TABLE`, `TABLE where CONDITION`, `TABLE show COLUMN, COLUMN [where CONDITION]`, an expression, or several expressions with commas between them (`傾き, g, text(g, \"0.000000\")`: each answered), a question of a table last among them (`count(A), max(A.ms), TABLE show … where …`).")] string query,
        [Description("The most rows to list (default 50).")] int rows = 50,
        [Description("List each row with where it is written, as a last column `at` (`db.csv:3`): to report a row by its file and line, or to write `mark at` for it. Default: so for the rows of a table that reads files, not for a pivot or a table written in the book. (A list of marked rows always has it.)")] bool? places = null,
        [Description("Optional: the name of a scenario or the title of a test of the book. The question is then asked of the book as it is there.")] string? @in = null,
        [Description("Optional: the most places a cell takes in the rows listed (default 120; a kanji takes two): 320 to read the messages of a log further without `left(内容, 160)` in the question.")] int? width = null,
        IProgress<ProgressNotificationValue>? progress = null)
        => Reported("soro_query", () =>
    {
        if (!File.Exists(path)) return Failed($"No book at {path}.");
        // (How the question is written, and the names it uses where the book alone says them: before any file is read.)
        if ((Workbook.Unreadable(query) ?? Workbook.UnknownNames(File.ReadAllText(path), query)) is { } early) return Failed(early);
        Tell(progress);
        return Asked(path, book =>
        {
            var of = book;
            if (@in is not null)
            {
                var (other, wrong) = Variants.BookOf(book, @in);
                if (other == null) return Failed(wrong!);
                of = other;
            }
            // (A question that went unanswered says why in its answer, and is marked an error too: §11.235.)
            var unanswered = new System.Runtime.CompilerServices.StrongBox<bool>();
            Workbook.NotAnswered.Value = unanswered;
            TextReport.CellWidth.Value = width is { } places1 ? Math.Clamp(places1, 20, 4000) : null;
            try
            {
                var answer = of.Query(query, Math.Max(rows, 1), places);
                return unanswered.Value ? Failed(answer) : answer;
            }
            finally { (Workbook.NotAnswered.Value, TextReport.CellWidth.Value) = (null, null); }
        });
    });

    [McpServerTool(Name = "soro_solve", Destructive = true)]
    [Description("Solves a `solve` block of a book: finds numbers for the values it varies so that its conditions hold and, when it says `maximize` or `minimize`, that is as large or as small as it can be; then writes them into the book (the lines `value NAME = NUMBER`). Write the block first with soro_proposeBook: `solve NAME`, under it `vary VALUE, …` (values that are numbers written in the book), optionally `maximize FORMULA` or `minimize FORMULA`, and conditions, a line `subject to CONDITION` for each (`A <= B`, `A >= B`, `A = B`, with units as anywhere). Answers with its standing: `optimal` (nothing better there is: for what is linear in the values), `found` (the conditions are met; nothing was to be made large or small, or one value makes one equation hold that is not linear), `as it was`, `infeasible` (no values meet the conditions), `unbounded` (a condition that holds it is missing), `not linear` (Soro cannot solve it: change the model or try values yourself with soro_proposeBook), `wrong` (what to fix). With it: each value found and what it was, the objective, and every condition with both its sides. Use it instead of trying values yourself.")]
    public static async Task<string> Solve(McpServer server,
        [Description("The book's absolute path (.soro).")] string path,
        [Description("The solve's name. Left out: the book's one, or every solve of the book, each in turn on the book as the one before left it (not two that vary one value).")] string? name = null,
        [Description("Write the values found into the book (default true). False: show them only.")] bool write = true,
        CancellationToken cancel = default)
        // (It writes the book, as soro_proposeBook does: where that one may not write, neither may this.)
        => (write ? await OutsideRoots(server, path, cancel) : null) ?? Reported("soro_solve", () =>
    {
        if (!File.Exists(path)) return Failed($"No book at {path}.");
        if (write) BookCache.Forget(path);
        return Solver.SolveFile(path, name, write, cancel).Report;
    });

    [McpServerTool(Name = "soro_export", Destructive = true)]
    [Description("Writes a book as an Excel workbook (.xlsx) that calculates the same things itself: each table is a sheet with an Excel table, calculated columns and pivots are formulas over the columns by name, each `value` is a named cell, each `check` a cell that is TRUE when it holds. Returns the path, and names any column that had to be written as values because its formula has no plain Excel form. With `tab`, writes one tab alone, for someone without Soro: a page as Markdown (.md), what it quotes put in (the numbers, the tables, each `check` with its ✓), and returns that Markdown as it was written, to send on as it is, with each chart the page quotes drawn as a picture beside it (BOOK-TAB.files/CHART.png and .svg; the page shows it over the chart's numbers); a page may also be written as one HTML file (.html: its charts drawn in it, styled to print) a PDF (.pdf: that HTML printed by Edge, Chrome or Chromium of this machine) or a Word document (.docx: headings, tables and lists as Word's own, its charts pictures in it; made here, no Word needed), by the `output` it is given, and with `sources` each number it quotes has a footnote of what it was worked out from; a table or a view as a CSV file of its values.")]
    public static async Task<string> Export(McpServer server,
        [Description("The book's absolute path (.soro).")] string path,
        [Description("Where to write it. Default: beside the book, with the extension .xlsx; of a tab, BOOK-TAB.md (a page) or BOOK-TAB.csv (a table, a view). A page to .html, .pdf or .docx is written as HTML, PDF or a Word document.")] string? output = null,
        [Description("Write over a file there that Soro did not write as it is (made otherwise, or changed since in Excel). Only when the user said so: by default such a file is left alone, and the answer says so.")] bool overwrite = false,
        [Description("One tab of the book, written alone: the name of a page (as Markdown), or of a table or a view (as CSV). Left out: the whole book as a workbook. With an `output` that ends in .md, .html, .pdf or .docx it may be left out when the book has one page.")] string? tab = null,
        [Description("Of a page as Markdown: the charts' pictures are still written beside it, but the page links none; it keeps the line that names each chart (`**chart: NAME** (bar)`), and the answer gives each chart's PNG to attach. For a message with files attached, as in Slack, where a picture linked in the text would show as a path of this machine.")] bool attachCharts = false,
        [Description("Of a page: each number, table and claim it quotes gets a footnote that says what it was worked out from: the formula as the book writes it, the values, columns and fits that formula names, and the tables to the files they read, with their rows. For a reader without Soro who wants to see where a number came from (a manager, a reviewer). Of Markdown, HTML, PDF and Word.")] bool sources = false,
        [Description("Of a page: after it, a section `## Evidence` with the rows it rests on, for one who reads it without the book (a developer a case is escalated to): the files read and their rows, how the checks stand, and each row the book marks (`mark`) and each a check does not hold for, as its file has it, with its place (`app.log:10`), why it is there, and 2 lines before and after; a row of a pair from where it began to where it ended. Mark the rows that matter before exporting.")] bool evidence = false,
        CancellationToken cancel = default)
    {
        // (Each file it writes is asked about, the pictures of a page too: see TabExport.Write.)
        var refused = Keeping(await Roots(server, cancel));
        return Reported("soro_export", () =>
    {
        if (refused?.Invoke(output ?? Path.ChangeExtension(path, ".xlsx")) is { } outside) return Failed(outside);
        if (!File.Exists(path)) return Failed($"No book at {path}.");
        // (What is written is a workbook, and only a workbook is written over: not a file of another kind by mistake.)
        if (tab != null || attachCharts || sources || evidence || TabExport.PageKinds.Any(k => output?.EndsWith(k, StringComparison.OrdinalIgnoreCase) == true)) return ExportTab(path, tab, output, overwrite, attachCharts, sources, evidence, refused, cancel);
        var target = Path.GetFullPath(output ?? Path.ChangeExtension(path, ".xlsx"));
        if (!target.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) return Failed($"Not exported: the output must be an .xlsx file, not {Path.GetFileName(target)} (one tab alone, a page as .md, .html, .pdf or .docx, or a table as .csv: say which with `tab`).");
        if (!overwrite && !Exported.MayWrite(target)) return Failed($"Not exported: {Exported.NotOurs(target)} Ask the user whether to write over it (then call again with overwrite: true), or give another output.");
        var book = Workbook.Load(path);
        if (Exported.NotRead(book) is { } notRead) return Failed(notRead);
        cancel.ThrowIfCancellationRequested();       // (given up while the book was calculated: nothing is written)
        try
        {
            var result = XlsxExport.Write(book, target);
            return $"Written: {result.Path} ({result.Sheets} sheets, {result.Formulas} formulas)" + string.Concat(result.Notes.Select(n => "\n- " + n));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return Failed($"Not exported: {e.Message}");
        }
        catch (OutOfMemoryException) { return Failed($"Not exported: {XlsxExport.TooLarge}"); }
    });
    }

    // One tab written alone: a page as Markdown, with the Markdown in the answer (it is what is sent on); a table or a
    // view as a CSV file. (Soro-Lab F0009.)
    public static string ExportTab(string path, string? tab, string? output, bool overwrite, bool attachCharts = false, bool sources = false, bool evidence = false,
        Func<string, string?>? refused = null, CancellationToken cancel = default)
    {
        var book = Workbook.Load(path);
        if (Exported.NotRead(book) is { } notRead) return Failed(notRead);
        var pages = TabExport.Pages(book);
        if (tab == null)
        {
            if (pages.Length != 1) return Failed(pages.Length == 0 ? "Not exported: an .md file is a page of the book, and the book has no page." : $"Not exported: say which page with `tab` (the book has {string.Join(", ", pages)}).");
            tab = pages[0];
        }
        if (!TabExport.Tabs(book).Contains(tab)) return Failed($"Not exported: the book has no table, view or page '{tab}'. It has: {string.Join(", ", TabExport.Tabs(book))}.");
        bool page = pages.Contains(tab);
        var target = Path.GetFullPath(output ?? TabExport.PathOf(book, path, tab));
        if (!(page ? TabExport.PageKinds : [".csv"]).Any(k => target.EndsWith(k, StringComparison.OrdinalIgnoreCase)))
            return Failed($"Not exported: '{tab}' is a {(page ? "page: the output must be an .md file (Markdown), .html (one HTML file), .pdf or .docx (a Word document)" : "table, written as its values: the output must be a .csv file")}, not {Path.GetFileName(target)}.");
        cancel.ThrowIfCancellationRequested();
        var written = TabExport.Write(book, path, tab, target, overwrite, painter: Soro.Charts.ChartPicture.Paint, attachCharts: attachCharts, sources: sources, evidence: evidence, refused: refused);
        if (written.Exists != null) return Failed($"Not exported: {Exported.NotOurs(written.Exists)} Ask the user whether to write over it (then call again with overwrite: true), or give another output.");
        if (written.Path == null) return Failed(written.Error?.StartsWith("Not written", StringComparison.Ordinal) == true ? written.Error : $"Not exported: {written.Error}");
        if (!written.Page) return $"Written: {written.Path} ({written.Rows:N0} rows of '{tab}', as values)";
        string kind = Path.GetExtension(target).ToLowerInvariant() switch { ".pdf" => "PDF", ".docx" => "a Word document, its charts pictures in it", ".html" or ".htm" => "one HTML file, its charts drawn in it", _ => "Markdown" };
        var said = new System.Text.StringBuilder($"Written: {written.Path} (the page '{tab}' as {kind}, what it quotes put in{(sources ? ", each with a footnote of what it was worked out from" : "")}{(evidence ? ", and after it the rows it rests on" : "")})");
        if (attachCharts)
            said.Append(written.Charts.Count == 0 ? "\nNo chart of the page was drawn: nothing to attach."
                    : "\nThe charts to attach, each with the name the page gives it in its `**chart: NAME**` line:")
                .AppendJoin("", written.Charts.Select(c => $"\n- {c.Chart}: {c.Png}"));
        else if (written.Pictures.Count > 0)
            said.Append("\nThe charts it quotes, as pictures beside it (the page shows each over its numbers; for a chat, where a linked picture shows as its path, export again with attachCharts: true and attach the PNGs):")
                .AppendJoin("", written.Pictures.Where(p => p.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).Select(p => $"\n- {p} (and .svg)"));
        foreach (var finding in written.Findings ?? []) said.Append("\n! ").Append(TextReport.Finding(finding));
        if (written.Findings is { Count: > 0 }) said.Append("\nThose stand in the page as ⚠ or ✗: put them right in the book before the page is sent on.");
        return said.Append(kind == "Markdown" ? "\n\nThe page as written (send it on as it is):\n\n" : "\n\nWhat it says, as Markdown (to read it by; the file is what is handed in):\n\n").Append(written.Markdown).ToString();
    }

    [McpServerTool(Name = "soro_editRows", Destructive = true)]
    [Description("Changes the data of a table that reads a CSV file: sets cells, adds rows, deletes rows. Only the rows touched change in the file. All the changes are written or none: an unknown row or column, or a change that would repeat a key, writes nothing. Returns how the book's checks and findings stand afterwards.")]
    public static async Task<string> EditRows(McpServer server,
        [Description("The book's absolute path (.soro).")] string path,
        [Description("The table, as named in the book. It must read a CSV file.")] string table,
        [Description("The changes, applied together.")] RowChange[] changes,
        CancellationToken cancel = default)
    {
        // (What is written is the file the table reads, which the book's `from` may put anywhere: each file is asked
        // about, not the book. A book in the client's folders wrote a CSV outside them.)
        var refused = Keeping(await Roots(server, cancel));
        return Reported("soro_editRows", () =>
        {
            if (!File.Exists(path)) return Failed($"No book at {path}.");
            var (done, message) = RowEditor.Apply(path, table, [.. changes.Select(c => new RowOp(c.Op, c.Row, c.Column, c.Value, c.Values))], refused, cancel);
            return done ? message : Failed(message);
        });
    }
}
