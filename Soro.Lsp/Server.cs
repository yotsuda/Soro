using System.Collections.Concurrent;
using System.Text.Json;
using Soro.Syntax;
using StreamJsonRpc;

namespace Soro.Lsp;

/// <summary>
/// The language server, in two layers.
///
/// A CSV file open in the editor is kept as a tree of records (<see cref="CsvTree"/>). The editor
/// sends each change as the range it replaced, and the tree reads again only the records the
/// change touches: a keystroke costs the same in a file of a million rows as in one of ten. The
/// grid asks for the rows it shows, and what is done to a block of cells there (a paste, a cut)
/// comes back as edits for the editor to make.
///
/// A book (.soro) is small, so each change calculates it again from its text and the CSV files
/// beside it, as they stand in the editor when they are open there, then sends the findings and
/// the calculated book.
///
/// A change to a book is made in its editor, where it can be undone. The server writes files when it is asked to: a CSV
/// file of the grid saved (soro/store/save, a copy, a backup of what is not saved), and what is exported (soro/export,
/// exportTab, exportCsv).
/// </summary>
public sealed partial class Server(JsonRpc rpc)
{
    /// <summary>
    /// A calculation of an open book: of which text, how it is given up (a letter typed on, the time it took), and when the
    /// book may be asked of again: settled once it is made (before the findings and the preview go out) or given up.
    /// </summary>
    sealed class Calculation(string text)
    {
        readonly TaskCompletionSource _settled = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Text => text;
        public CancellationTokenSource Stop { get; } = new();
        public Task Settled => _settled.Task;
        public void Settle() => _settled.TrySetResult();
    }

    sealed class Document
    {
        public required string Uri { get; init; }
        public required string Path { get; init; }
        public int Version { get; set; }
        public string Text { get; set; } = "";
        public Workbook? Book { get; set; }

        /// <summary>
        /// The version last given up halfway, newer than <see cref="Book"/> (a letter typed on while it was calculated, or
        /// too long): the next is calculated from it, taking what it made to the end (DESIGN.md §11.37). Null once a
        /// version is calculated to the end.
        /// </summary>
        public Workbook? Unfinished { get; set; }
        public string Dir => System.IO.Path.GetDirectoryName(Path) ?? ".";

        /// <summary>The text <see cref="Book"/> was calculated from, and what it read as it was then: asked again with
        /// neither changed (the window came back to the front), the book is not calculated again.</summary>
        public string? BookText { get; set; }
        public BookInputs? Inputs { get; set; }

        /// <summary>Where the book reads its CSV files, kept from calculation to calculation: an unchanged file is read once.</summary>
        public required BookSources Sources { get; init; }

        /// <summary>The calculation of the book that is going on or was last asked for: given up when the book is to be calculated anew.</summary>
        public Calculation? Calculating { get; set; }

        /// <summary>How the reader looks at the book's tables in the preview: filtered and sorted, by table. Nothing of the book.</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<string, TableFilter> Views { get; } = [];

        // The tables as looked at, of the book as it was last calculated.
        Workbook? _viewedOf;
        readonly Dictionary<string, TableData> _viewed = [];

        // What the reader's look holds of the book (Views, Held and the tables made of them) is asked of and changed from
        // more than one thread: a calculation that settles goes on to the preview on the pool while a sort or the rows
        // asked for meanwhile go on too (StreamJsonRpc lets a request on after its first await). One at a time.
        readonly object _gate = new();

        /// <summary>A table as the reader looks at it (itself, without a filter or a sort). A filter that no longer fits the table is let go.</summary>
        public TableData Looked(Workbook book, TableData table) { lock (_gate) return LookedIn(book, table); }

        TableData LookedIn(Workbook book, TableData table)
        {
            if (!Views.TryGetValue(table.Name, out var view))
            {
                // A pivot with `sort` or `top` is shown as it is listed, until the reader filters or sorts it.
                if (!Workbook.Ordered(table)) return table;
                if (!ReferenceEquals(_viewedOf, book)) { _viewed.Clear(); _outlined.Clear(); _viewedOf = book; }
                return _viewed.TryGetValue(table.Name, out var listing) ? listing : _viewed[table.Name] = book.Listing(table)!;
            }
            // A pivot laid out as an outline, filtered: it is shown as itself, with rows left out (see Outlined).
            if (Outlined(book, table) != null) return table;
            if (!ReferenceEquals(_viewedOf, book)) { _viewed.Clear(); _outlined.Clear(); _viewedOf = book; }
            if (_viewed.TryGetValue(table.Name, out var known)) return known;
            // Typed in while filtered or sorted: the rows shown then, in that order, until the reader filters or sorts again.
            if (Held.TryGetValue(table.Name, out var held))
            {
                if (table.Own.RowCount == held.Count) return _viewed[table.Name] = book.Viewed(table, Order(table, held.Rows));
                Held.TryRemove(table.Name, out _);
            }
            try { return _viewed[table.Name] = book.Viewed(table, view.Filters, view.SortColumn, view.Descending, view.Around); }
            catch (ArgumentException) { Views.TryRemove(table.Name, out _); return table; }
        }

        public void Forget(string table) { lock (_gate) { _viewed.Remove(table); _outlined.Remove(table); } }

        /// <summary>
        /// The book calculated anew: a table whose own order or rows were written otherwise (its `sort`, `where` or `top`)
        /// is shown as the book has it again. The reader who rewrote them wants to see what the book does now, and a look
        /// left over it hid that (DESIGN.md §11.63). Other lines rewritten leave the look as it is.
        /// </summary>
        public void Rewritten(Workbook? before, Workbook book)
        {
            if (before == null) return;
            lock (_gate)
            {
                foreach (var name in Views.Keys.ToList())
                    if (before.FindTable(name)?.Decl is { } was && book.FindTable(name)?.Decl is { } now && Ordering(was) != Ordering(now))
                    {
                        Views.TryRemove(name, out _);
                        Held.TryRemove(name, out _);
                        Forget(name);
                    }
            }
        }

        static string Ordering(TableDecl d) => $"{d.SortAt?.Text}\n{string.Join("\n", d.WhereLines.Select(w => w.Text))}\n{d.TopAt?.Text}";

        /// <summary>
        /// The rows a table filtered or sorted in the preview showed when the reader typed in it, and how many rows the
        /// table that reads its file had then (DESIGN.md §11.62): shown again, in that order, as the grid of a CSV file
        /// holds its rows, until the reader filters or sorts again, or the rows of the file are more or fewer. A row is
        /// said by its place among the rows of the file the table reads (its own rows: the same row after a `sort` of the
        /// book's has put it elsewhere).
        /// </summary>
        public System.Collections.Concurrent.ConcurrentDictionary<string, (int[] Rows, int Count)> Held { get; } = [];

        /// <summary>Holds the rows a table shows, as it is shown filtered or sorted, when a cell of it is typed. See <see cref="Held"/>.</summary>
        public void Hold(Workbook book, TableData shown) { lock (_gate) HoldIn(book, shown); }

        void HoldIn(Workbook book, TableData shown)
        {
            if (!Views.ContainsKey(shown.Name) || Held.ContainsKey(shown.Name) || book.FindTable(shown.Name) is not { } table || ReferenceEquals(shown, table)) return;
            var own = new int[shown.RowCount];
            for (int i = 0; i < own.Length; i++) { int row = shown.SourceRow(i); own[i] = table.Reads != null ? table.SourceRow(row) : row; }
            Held[shown.Name] = (own, table.Own.RowCount);
        }

        // The rows of a table that are those of the file it reads, held: those the table still has, in the order held.
        static int[] Order(TableData table, int[] own)
        {
            if (table.Reads == null) return [.. own.Where(r => r < table.RowCount)];
            var at = new Dictionary<int, int>(table.RowCount);
            for (int r = 0; r < table.RowCount; r++) at[table.SourceRow(r)] = r;
            return [.. own.Where(at.ContainsKey).Select(o => at[o])];
        }

        readonly Dictionary<string, Workbook.OutlineLook?> _outlined = [];

        /// <summary>
        /// A pivot laid out as an outline, as the reader has filtered it (not sorted: sorted, its rows are no outline
        /// any more, and it is shown flat): what is left out of it, and what the rows shown come to. Null for any other table.
        /// </summary>
        public Workbook.OutlineLook? Outlined(Workbook book, TableData table) { lock (_gate) return OutlinedIn(book, table); }

        Workbook.OutlineLook? OutlinedIn(Workbook book, TableData table)
        {
            if (!table.Decl.IsPivot || !Views.TryGetValue(table.Name, out var view) || view.SortColumn != null || book.Levels(table) == null) return null;
            if (!ReferenceEquals(_viewedOf, book)) { _viewed.Clear(); _outlined.Clear(); _viewedOf = book; }
            if (_outlined.TryGetValue(table.Name, out var known)) return known;
            try { return _outlined[table.Name] = book.Outline(table, view.Filters); }
            catch (ArgumentException) { return _outlined[table.Name] = null; }
        }
    }

    sealed class Sheet
    {
        public required string Uri { get; init; }
        public required string Path { get; init; }
        public int Version { get; set; }
        public required CsvTree Tree { get; set; }
    }

    // A book reads a CSV file that is open from where it is open: the same records its editor shows,
    // saved or not. A file edited in the grid that has changes there comes first; then a file open
    // as text (its text is the editor's); then a file open in the grid without changes.
    CsvTree? OpenTree(string path)
    {
        var store = _stores.Values.FirstOrDefault(s => string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase));
        // A large file is not handed over as it stands in the grid: that would be all of it in memory. A book reads
        // it from the disk, in outline (BookSources), and sees what was changed in the grid once it is saved.
        if (store != null && store.Size > _large) store = null;
        if (store is { IsChanged: true }) return TreeOf(store);
        foreach (var sheet in _sheets.Values)
            if (string.Equals(sheet.Path, path, StringComparison.OrdinalIgnoreCase)) return sheet.Tree;
        return store == null ? null : TreeOf(store);
    }

    // The tree of a file edited in the grid, made once for each state of it: a book that calculates
    // again gets the same tree while the file did not change, and with it the cells it already calculated.
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<CsvStore, Tuple<int, CsvTree>> _storeTrees = [];
    readonly long _large = new BookSources().OutlineOver;

    CsvTree TreeOf(CsvStore store)
    {
        lock (store)
        {
            if (_storeTrees.TryGetValue(store, out var kept) && kept.Item1 == store.Version) return kept.Item2;
            var tree = store.WholeTree();
            _storeTrees.AddOrUpdate(store, Tuple.Create(store.Version, tree));
            return tree;
        }
    }

    /// <summary>
    /// The rows of a table sent with the calculated book: none. The book goes out as what it is
    /// about (its checks, its findings, each table's columns and size); the grid asks for the rows it shows.
    /// </summary>
    public const int PreviewRows = 0;

    /// <summary>A server listening on a pair of streams (stdio in the real thing, a pipe in the tests).</summary>
    public static JsonRpc Listen(Stream output, Stream input)
    {
        var handler = new HeaderDelimitedMessageHandler(output, input, Formatter());
        var rpc = new JsonRpc(handler);
        rpc.AddLocalRpcTarget(new Server(rpc), new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        return rpc;
    }

    public static SystemTextJsonFormatter Formatter()
    {
        var formatter = new SystemTextJsonFormatter();
        formatter.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        formatter.JsonSerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
        return formatter;
    }

    readonly ConcurrentDictionary<string, Document> _documents = new();
    readonly ConcurrentDictionary<string, Sheet> _sheets = new();
    readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// How long a book may go on calculating with nothing going forward before it is given up, and said to have taken too
    /// long. A book of many files that tells how its reading goes (a file read, a column calculated) is not given up
    /// while it does: each step starts the time again.
    /// </summary>
    public static TimeSpan CalculationLimit = TimeSpan.FromSeconds(60);

    /// <summary>How long the next message of the editor waits for a book that is being calculated (see Update).</summary>
    public static TimeSpan Patience = TimeSpan.FromSeconds(1);
    int _dataChange;

    /// <summary>How long the data must rest before the books are calculated again, so a burst of typing is one calculation.</summary>
    public static TimeSpan DataPause { get; set; } = TimeSpan.FromMilliseconds(120);

    /// <summary>How long a book is calculated before the editor is told how its reading goes (a bar in a notice).</summary>
    public static TimeSpan ProgressAfter { get; set; } = TimeSpan.FromMilliseconds(500);

    static bool IsCsv(string uri) => uri.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);

    // Files on the disk and books not saved yet. Not another of a client's documents: the old version a diff shows
    // (`git:…?{…}`), whose CSV file was read as a book and whose book was calculated over the files as they are now.
    static bool Served(string uri) =>
        uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("untitled:", StringComparison.OrdinalIgnoreCase);

    // VS Code writes a Windows path with its colon escaped: file:///c%3A/books/x.soro.
    public static string PathOf(string uri) =>
        Uri.TryCreate(uri.Replace("%3A", ":", StringComparison.OrdinalIgnoreCase), UriKind.Absolute, out var u) && u.IsFile ? u.LocalPath : uri;

    // ---- lifecycle ----

    [JsonRpcMethod("initialize")]
    public object Initialize(JsonElement p)
    {
        // A client that watches the folders a book's patterns list (`soro/book/files` says which) and tells of each change
        // with `soro/refreshPreview` (DESIGN.md §11.17): what the patterns find is kept until it does.
        _told = p.ValueKind == JsonValueKind.Object && p.TryGetProperty("initializationOptions", out var options) && options.ValueKind == JsonValueKind.Object
            && options.TryGetProperty("tellsFileChanges", out var tells) && tells.ValueKind == JsonValueKind.True;
        // What servers before this one left in the temp folder when they were killed (copies of unsaved files, each as
        // large as its file) is deleted, aside from the start: it must not hold the editor up.
        System.Threading.Tasks.Task.Run(() => CsvStore.SweepLeftovers() + MadeFiles.Sweep());
        return Capabilities;
    }

    bool _told;

    static object Capabilities => new
    {
        capabilities = new
        {
            textDocumentSync = new { openClose = true, change = 2 /* what changed, not the whole text */, save = true },
            documentSymbolProvider = true,
            codeLensProvider = new { resolveProvider = false },
            // The light bulb on a finding: its fixes (DESIGN.md §3.44).
            codeActionProvider = new { codeActionKinds = new[] { "quickfix" } },
            hoverProvider = true,
            definitionProvider = true,
            // F2 on a column's name: the book (and the first line of its CSV file) changed wherever the column is named.
            renameProvider = new { prepareProvider = true },
            // After a blank (`col `, `show a, `) and a comma: the columns that can stand there.
            completionProvider = new { triggerCharacters = new[] { " ", ",", "=", "(", ":", ".", "\"", "/", "`" } },
            // Inside the brackets of what a formula calls: what it is given.
            signatureHelpProvider = new { triggerCharacters = new[] { "(", "," } },
        },
        serverInfo = new { name = "soro-lsp", version = "0.1" },
    };

    [JsonRpcMethod("initialized")]
    public void Initialized(JsonElement _) { }

    [JsonRpcMethod("shutdown")]
    public object? Shutdown() => null;

    [JsonRpcMethod("exit")]
    public void Exit() => Environment.Exit(0);

    // ---- documents ----

    [JsonRpcMethod("textDocument/didOpen")]
    public Task DidOpen(JsonElement p)
    {
        var item = p.GetProperty("textDocument");
        var uri = item.GetProperty("uri").GetString()!;
        int version = item.GetProperty("version").GetInt32();
        var text = item.GetProperty("text").GetString()!;
        if (!Served(uri)) return Task.CompletedTask;
        if (IsCsv(uri))
        {
            var sheet = new Sheet { Uri = uri, Path = Path.GetFullPath(PathOf(uri)), Version = version, Tree = CsvTree.Parse(text) };
            _sheets[uri] = sheet;
            return SheetChanged(sheet);
        }
        var doc = new Document { Uri = uri, Path = PathOf(uri), Version = version, Text = text, Sources = new BookSources(OpenTree) { Told = _told } };
        _documents[uri] = doc;
        return Update(doc);
    }

    [JsonRpcMethod("textDocument/didChange")]
    public Task DidChange(JsonElement p)
    {
        var id = p.GetProperty("textDocument");
        var uri = id.GetProperty("uri").GetString()!;
        int version = id.GetProperty("version").GetInt32();
        var changes = p.GetProperty("contentChanges");

        if (_sheets.TryGetValue(uri, out var sheet))
        {
            lock (sheet)
            {
                // Each change is against the text the one before it left: the tree follows them in order.
                var tree = sheet.Tree;
                foreach (var change in changes.EnumerateArray())
                {
                    var text = change.GetProperty("text").GetString()!;
                    if (!change.TryGetProperty("range", out var range)) { tree = CsvTree.Parse(text); continue; }
                    var (start, end) = (range.GetProperty("start"), range.GetProperty("end"));
                    tree = tree.WithChange(
                        start.GetProperty("line").GetInt32(), start.GetProperty("character").GetInt32(),
                        end.GetProperty("line").GetInt32(), end.GetProperty("character").GetInt32(), text);
                }
                sheet.Tree = tree;
                sheet.Version = version;
            }
            return SheetChanged(sheet);
        }

        if (!_documents.TryGetValue(uri, out var doc)) return Task.CompletedTask;
        lock (doc)
        {
            foreach (var change in changes.EnumerateArray()) doc.Text = Apply(doc.Text, change);
            doc.Version = version;
        }
        return Update(doc, version);
    }

    // A change to a book's text: a range and what replaces it, or the whole text. A book is small, so its text is one string.
    static string Apply(string text, JsonElement change)
    {
        var replacement = change.GetProperty("text").GetString()!;
        if (!change.TryGetProperty("range", out var range)) return replacement;
        int Offset(JsonElement position)
        {
            int line = position.GetProperty("line").GetInt32(), offset = 0;
            for (int l = 0; l < line; l++)
            {
                int next = text.IndexOf('\n', offset);
                if (next < 0) return text.Length;
                offset = next + 1;
            }
            int end = text.IndexOf('\n', offset);
            if (end < 0) end = text.Length;
            return Math.Min(offset + position.GetProperty("character").GetInt32(), end);
        }
        int start = Offset(range.GetProperty("start")), stop = Math.Max(Offset(range.GetProperty("end")), start);
        return string.Concat(text.AsSpan(0, start), replacement, text.AsSpan(stop));
    }

    [JsonRpcMethod("textDocument/didSave")]
    public void DidSave(JsonElement _) { }

    [JsonRpcMethod("textDocument/didClose")]
    public Task DidClose(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString()!;
        if (_sheets.TryRemove(uri, out _))
        {
            // Closed, perhaps unsaved: the file on the disk counts again, and its findings go with its editor.
            return Task.WhenAll(
                rpc.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics", new { uri, diagnostics = Array.Empty<object>() }),
                DataChanged());
        }
        _documents.TryRemove(uri, out _);
        // (The rows it marked in the grids of its files are marked no more.)
        if (_fileMarks.TryRemove(uri, out var gone)) _ = MarksChanged(gone.Keys);
        return rpc.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics", new { uri, diagnostics = Array.Empty<object>() });
    }

    // ---- CSV files ----

    // The grid is told at once that the file changed, and asks for the rows it shows. The books
    // that read the file are calculated again once the typing pauses.
    async Task SheetChanged(Sheet sheet)
    {
        var view = new CsvSheet(sheet.Tree);
        await rpc.NotifyWithParameterObjectAsync("soro/sheet/changed",
            new { uri = sheet.Uri, version = sheet.Version, rows = view.RowCount, columns = view.ColumnCount, header = view.Header });
        // With a book open, the findings wait for it: it has more to say about the cells, and says it once it is calculated.
        if (_documents.IsEmpty) await PublishSheet(sheet);
        await DataChanged();
    }

    // The findings of a CSV file, on the cells they are about: what is wrong with the file itself
    // (a header without a name, a row with too many fields), and what the open books cannot read
    // in it (text in a column of numbers, a name that is not in the table it should be in).
    async Task PublishSheet(Sheet sheet)
    {
        var view = new CsvSheet(sheet.Tree);
        static object Range(RangeEdit p) => new { start = new { line = p.StartLine, character = p.StartCharacter }, end = new { line = p.EndLine, character = p.EndCharacter } };
        var diagnostics = new List<object>();
        foreach (var (place, message) in view.Problems())
            diagnostics.Add(new { range = Range(place), severity = 2, code = "SR150", source = "Soro", message });

        foreach (var doc in _documents.Values)
        {
            if (doc.Book is not { } book) continue;
            foreach (var (table, row, column, error) in book.DataErrors)
            {
                var (file, line, field) = book.Locate(table, row, column);
                if (file == null || field < 0 || !string.Equals(file, sheet.Path, StringComparison.OrdinalIgnoreCase)) continue;
                // The book may be a moment behind the file: a cell it names that is not there any more is left out.
                var (record, _) = sheet.Tree.RecordAtLine(line);
                if (record < 1 || view.Locate(record - 1, field) is not { } place) continue;
                diagnostics.Add(new
                {
                    range = Range(place), severity = 1, code = error.Code, source = "Soro",
                    message = $"{error.Message} ({Path.GetFileName(doc.Path)}: {table.Name}.{column.Name})",
                });
            }
        }
        await rpc.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics", new { uri = sheet.Uri, version = sheet.Version, diagnostics });
    }

    async Task DataChanged()
    {
        if (_documents.IsEmpty) return;
        int change = Interlocked.Increment(ref _dataChange);
        await Task.Delay(DataPause);
        if (change != Volatile.Read(ref _dataChange)) return;
        foreach (var doc in _documents.Values) await Update(doc);
        await RefreshLenses();
    }

    // What the lines over the tables say (how many rows, what a value came to) has changed with the data, not with the
    // text: the editor is asked for them again. (VS Code asks for them only when the text changes.)
    async Task RefreshLenses()
    {
        try { await rpc.InvokeAsync("workspace/codeLens/refresh"); }
        catch (Exception e) when (e is StreamJsonRpc.RemoteRpcException or StreamJsonRpc.ConnectionLostException or ObjectDisposedException or OperationCanceledException) { }
    }

    CsvSheet? SheetOf(JsonElement p) =>
        p.TryGetProperty("uri", out var uri) && _sheets.TryGetValue(uri.GetString() ?? "", out var sheet) ? new CsvSheet(sheet.Tree) : null;

    // ---- a CSV file the editor does not hand over ----
    //
    // The editor keeps a file over 50 MB to itself: no text arrives here, and no edit of ours would
    // reach it. Such a file (and one that is in no editor at all) is read where it lies, to be looked
    // at: the grid shows it, copies from it and finds a cell's place, and changes nothing.

    const long MaxCopyBytes = 64_000_000;
    const string ReadOnly = "This file is shown as it is on the disk, to be read: it is not in an editor that Soro can change (VS Code keeps a file over 50 MB to itself). Nothing was changed.";

    readonly ConcurrentDictionary<string, CsvFile> _files = new(StringComparer.OrdinalIgnoreCase);

    // The file of a request, gone over once and again when it has changed on the disk. Null for a file that cannot be read.
    CsvFile? FileOf(JsonElement p)
    {
        if (!p.TryGetProperty("uri", out var uri) || uri.GetString() is not { Length: > 0 } text) return null;
        try
        {
            var path = Path.GetFullPath(PathOf(text));
            if (_files.TryGetValue(path, out var known) && known.IsCurrent()) return known;
            if (!File.Exists(path)) { _files.TryRemove(path, out _); return null; }
            return _files[path] = CsvFile.Open(path, before: known);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or UriFormatException or ArgumentException)
        {
            return null;
        }
    }

    static object FileLayout(CsvFile file)
    {
        var first = file.Rows(0, 500).Sheet;
        T[] Wide<T>(IEnumerable<T> some, T rest) => [.. some.Concat(Enumerable.Repeat(rest, file.ColumnCount)).Take(file.ColumnCount)];
        return new
        {
            rows = file.RowCount,
            columns = file.ColumnCount,
            header = Wide(first.Header, ""),
            widths = Wide(first.ColumnWidths(), 8),
            numbers = Wide(first.ColumnTypes().Select(t => t.Kind == TypeKind.Number), false),
            readOnly = true,
        };
    }

    /// <summary>What the grid needs to lay itself out: the size, the header, how wide each column's cells are and which hold numbers.</summary>
    [JsonRpcMethod("soro/sheet/open")]
    public object? SheetOpen(JsonElement p)
    {
        if (SheetOf(p) is not { } sheet) return FileOf(p) is { } file ? FileLayout(file) : null;
        return new
        {
            rows = sheet.RowCount,
            columns = sheet.ColumnCount,
            header = sheet.Header,
            widths = sheet.ColumnWidths(),
            numbers = sheet.ColumnTypes().Select(t => t.Kind == TypeKind.Number).ToArray(),
        };
    }

    /// <summary>The rows the grid shows: `from` (from 0) and `count`.</summary>
    [JsonRpcMethod("soro/sheet/rows")]
    public object? SheetRows(JsonElement p)
    {
        int from = p.GetProperty("from").GetInt32(), count = Math.Min(p.GetProperty("count").GetInt32(), 2000);
        if (SheetOf(p) is not { } sheet)
        {
            if (FileOf(p) is not { } file) return null;
            var (part, shift) = file.Rows(from, count);
            return new { from, total = file.RowCount, rows = part.Window(0, count).Select(r => new { line = r.Line + shift, cells = r.Cells }).ToArray() };
        }
        var rows = sheet.Window(from, count);
        return new { from, total = sheet.RowCount, rows = rows.Select(r => new { line = r.Line, cells = r.Cells }).ToArray() };
    }

    /// <summary>Where Ctrl and ↑ or ↓ take the active cell of the grid (DESIGN.md §11.66).</summary>
    [JsonRpcMethod("soro/sheet/edge")]
    public object? SheetEdge(JsonElement p)
    {
        int column = p.GetProperty("column").GetInt32(), row = p.GetProperty("row").GetInt32();
        static string? Of(string[] cells, int c) => c < cells.Length ? cells[c] : null;
        if (SheetOf(p) is { } sheet)
            return new { row = GridMoves.Edge(row, Step(p), sheet.RowCount, GridMoves.Blocks((from, count) => [.. sheet.Window(from, count).Select(r => Of(r.Cells, column))])) };
        if (FileOf(p) is not { } file) return null;
        return new { row = GridMoves.Edge(row, Step(p), file.RowCount, GridMoves.Blocks((from, count) =>
        {
            var (part, _) = file.Rows(from, count);
            return [.. part.Window(0, count).Select(r => Of(r.Cells, column))];
        })) };
    }
    static (int, int, int, int) Block(JsonElement p) =>
        (p.GetProperty("firstRow").GetInt32(), p.GetProperty("firstColumn").GetInt32(), p.GetProperty("lastRow").GetInt32(), p.GetProperty("lastColumn").GetInt32());

    /// <summary>A block of cells as text for the clipboard, the way a spreadsheet takes it.</summary>
    [JsonRpcMethod("soro/sheet/copy")]
    public object? SheetCopy(JsonElement p)
    {
        var (r0, c0, r1, c1) = Block(p);
        if (SheetOf(p) is not { } sheet)
        {
            if (FileOf(p) is not { } file) return null;
            r0 = Math.Max(r0, 0);
            long bytes = file.Bytes(r0, r1 - r0 + 1);
            if (bytes > MaxCopyBytes)
                return new { text = (string?)null, error = $"These rows are {bytes / 1_000_000:N0} MB of the file: too much to copy at once (the most is {MaxCopyBytes / 1_000_000} MB). Nothing was copied." };
            return new { text = (string?)file.Rows(r0, r1 - r0 + 1).Sheet.Copy(0, c0, r1 - r0, c1), error = (string?)null };
        }
        return new { text = (string?)sheet.Copy(r0, c0, r1, c1), error = (string?)null };
    }

    static object Answer(SheetChange change) => new
    {
        ok = change.Ok,
        message = change.Message,
        edits = change.Edits.Select(e => new { startLine = e.StartLine, startCharacter = e.StartCharacter, endLine = e.EndLine, endCharacter = e.EndCharacter, text = e.Text }).ToArray(),
    };

    /// <summary>The edits that paste the clipboard's text at a cell; `rows` and `columns` are the size of the selection.</summary>
    [JsonRpcMethod("soro/sheet/paste")]
    public object? SheetPaste(JsonElement p)
    {
        if (SheetOf(p) is not { } sheet) return FileOf(p) is null ? null : Answer(SheetChange.Refuse(ReadOnly));
        return Answer(sheet.Paste(p.GetProperty("row").GetInt32(), p.GetProperty("column").GetInt32(), p.GetProperty("text").GetString() ?? "",
            p.GetProperty("rows").GetInt32(), p.GetProperty("columns").GetInt32()));
    }

    /// <summary>The edits that empty a block of cells.</summary>
    [JsonRpcMethod("soro/sheet/clear")]
    public object? SheetClear(JsonElement p)
    {
        if (SheetOf(p) is not { } sheet) return FileOf(p) is null ? null : Answer(SheetChange.Refuse(ReadOnly));
        var (r0, c0, r1, c1) = Block(p);
        return Answer(sheet.Clear(r0, c0, r1, c1));
    }

    /// <summary>Where a cell is written in the file, for the editor to show it selected.</summary>
    [JsonRpcMethod("soro/sheet/locate")]
    public object? SheetLocate(JsonElement p)
    {
        int row = p.GetProperty("row").GetInt32(), column = p.GetProperty("column").GetInt32();
        if (SheetOf(p) is not { } sheet)
        {
            if (FileOf(p) is not { } file || row < 0 || row >= file.RowCount) return null;
            var (part, shift) = file.Rows(row, 1);
            if (part.Locate(0, column) is not { } there) return null;
            return new { startLine = there.StartLine + shift, startCharacter = there.StartCharacter, endLine = there.EndLine + shift, endCharacter = there.EndCharacter };
        }
        if (sheet.Locate(row, column) is not { } place) return null;
        return new { startLine = place.StartLine, startCharacter = place.StartCharacter, endLine = place.EndLine, endCharacter = place.EndCharacter };
    }

    /// <summary>
    /// The cell the editor's cursor is in (a line and a character of the file, from 0), for the
    /// grid to mark: the row (-1 for the header) and the column.
    /// </summary>
    [JsonRpcMethod("soro/sheet/cellAt")]
    public object? SheetCellAt(JsonElement p)
    {
        int line = p.GetProperty("line").GetInt32(), character = p.GetProperty("character").GetInt32();
        if (SheetOf(p) is not { } sheet)
        {
            if (FileOf(p) is not { } file) return null;
            int at = file.RowAtLine(line);
            if (at < 0) return new { row = -1, column = -1 };
            var (part, shift) = file.Rows(at, 1);
            return new { row = at, column = part.CellAt(line - shift, character).Column };
        }
        var (row, column) = sheet.CellAt(line, character);
        return new { row, column };
    }

    // ---- books ----

    // Calculates the book as it stands and sends the findings and the preview. With a version, a
    // text that has been replaced meanwhile is skipped: only the newest is worth calculating.
    // A book is calculated away from where the editor's messages are taken in, so that the next message is heard
    // while it goes on: a text typed on meanwhile gives the calculation up (it is of a text that is no more), and one
    // that goes on too long is given up and said to. Books are calculated one at a time; without this, one book
    // that took minutes held up every other book and every preview, and typing changed nothing.
    // Patient: asked for from the notice of a book given up, so calculated with no limit (typing on still gives it up).
    async Task Update(Document doc, int? version = null, bool patient = false)
    {
        Calculation mine;
        lock (doc)
        {
            doc.Calculating?.Stop.Cancel();
            mine = doc.Calculating = new Calculation(doc.Text);
        }
        await _gate.WaitAsync();
        try
        {
            if (version is { } v && v != doc.Version) return;
            if (mine.Stop.IsCancellationRequested) return;       // asked for anew since: that one calculates it
            var text = doc.Text;
            // The CSV files open in the editor are read as they stand there, saved or not. The book is calculated from the
            // one before: what neither its lines nor the files it read changed is taken as it was (DESIGN.md §11.3), a mark
            // or a word of a text in a moment, a cell typed in a file with the rows about it.
            Workbook book;
            Workbook? begun = null;
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(mine.Stop.Token))
            {
                if (!patient) limit.CancelAfter(CalculationLimit);
                try
                {
                    // How the reading goes is sent to the editor (a bar while a book of many files opens), at most a few times
                    // a second; and each step gives the book its time again.
                    long sent = 0, began = Environment.TickCount64;
                    var calculating = Task.Run(() =>
                    {
                        Workbook.Progress.Value = (done, of, what) =>
                        {
                            if (!patient) try { limit.CancelAfter(CalculationLimit); } catch (ObjectDisposedException) { }
                            long now = Environment.TickCount64;
                            // (A book calculated in a moment, as one is after a letter typed, shows no bar: it came and went at
                            // every letter. Only one that has gone on for a while is told.)
                            if (now - began < ProgressAfter.TotalMilliseconds) return;
                            if (now - Interlocked.Read(ref sent) < 200 && done != of) return;
                            Interlocked.Exchange(ref sent, now);
                            _ = rpc.NotifyWithParameterObjectAsync("soro/progress", new { uri = doc.Uri, done, of, what });
                        };
                        try { return new Workbook(text, doc.Dir, doc.Sources, limit.Token, doc.Unfinished ?? doc.Book, b => begun = b); }
                        finally
                        {
                            Workbook.Progress.Value = null;
                            if (Interlocked.Read(ref sent) != 0) _ = rpc.NotifyWithParameterObjectAsync("soro/progress", new { uri = doc.Uri, end = true });
                        }
                    });
                    // (Not waited out here: the next message is heard while it goes on, a letter typed meanwhile too, which
                    // gives this calculation up. What the editor asks of the book waits for it instead: see Settled.)
                    book = await calculating;
                }
                catch (OperationCanceledException)
                {
                    // (Given up, by a letter typed on or by the time it took: what it made to the end is the next one's.)
                    if (begun != null) doc.Unfinished = begun;
                    if (mine.Stop.IsCancellationRequested) return;
                    // Too long: said on the book's first line and in a notice, and what was shown before stays.
                    string said = $"Calculating this book was given up after {CalculationLimit.TotalSeconds:N0} seconds. Something in it makes very much: a pivot over a column of very many values, a join that pairs every row with every row, a file of very many rows read whole. Take the last change back, make it smaller, or calculate it again with no time limit.";
                    await rpc.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics", new
                    {
                        uri = doc.Uri, version = doc.Version,
                        diagnostics = new[] { new { range = LineRange(text.Replace("\r\n", "\n").Split('\n'), 1), severity = 1, code = "SR190", source = "Soro", message = said } },
                    });
                    // The notice holds a button for it: the editor waits for no answer, and the gate is not held while it is shown.
                    _ = OfferAgain(doc, $"Soro: {Path.GetFileName(doc.Path)}: {said}");
                    return;
                }
                catch (Exception e)
                {
                    // Something Soro itself got wrong while it calculated. It is said, on the book's first line: without
                    // a word the preview stood still at what it showed, and nothing told why (an empty file open in a
                    // grid did this once).
                    string said = $"Soro could not calculate this book ({e.GetType().Name}: {e.Message}). What is shown is the book as it was before. This is a fault of Soro, not of the book.";
                    await rpc.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics", new
                    {
                        uri = doc.Uri, version = doc.Version,
                        diagnostics = new[] { new { range = LineRange(text.Replace("\r\n", "\n").Split('\n'), 1), severity = 1, code = "SR191", source = "Soro", message = said } },
                    });
                    return;
                }
            }
            doc.Rewritten(doc.Book, book);
            doc.Book = book;
            doc.Unfinished = null;
            doc.BookText = text;
            // (What it read, as its tables' units keep it: the disk is asked only when the editor asks whether it changed.)
            doc.Inputs = BookInputs.Of(book);
            // (Calculated: one who asks for the book from here on is shown this one. Left until the end, a preview that
            // asked while the bookmarks of the files were still being told was told nothing at all.)
            mine.Settle();

            var lines = text.Replace("\r\n", "\n").Split('\n');
            var diagnostics = Variants.All(book).Select(d => new
            {
                range = LineRange(lines, d.Line),
                severity = d.Severity switch { Severity.Error => 1, Severity.Warning => 2, _ => 3 },
                code = d.Code,
                source = "Soro",
                message = d.Table == null ? d.Message : $"{d.Message} ({(d.Column == null ? d.Table : $"{d.Table}.{d.Column}")})",
            }).ToArray();
            await rpc.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics", new { uri = doc.Uri, version = doc.Version, diagnostics });
            // The preview, at once. (Typed fast, the versions in between are not shown one by one: each letter gives the
            // calculation of the one before up, DESIGN.md §11.33, §11.35. A pause after each preview only kept the last
            // letter waiting, §11.36.)
            await SendPreview(doc, book);
            foreach (var sheet in _sheets.Values) await PublishSheet(sheet);
            _ = FileMarks(doc, book);
        }
        finally
        {
            mine.Settle();
            _gate.Release();
        }
    }

    // The preview of a book as it is now.
    Task SendPreview(Document doc, Workbook book) =>
        rpc.NotifyWithParameterObjectAsync("soro/preview", new { uri = doc.Uri, version = doc.Version, book = Model(doc, book) });

    public const string CalculateAgain = "Calculate again, no time limit";

    // The notice of a book given up, with a button that calculates it again with no limit. Pressed after the book was
    // closed, it does nothing.
    async Task OfferAgain(Document doc, string message)
    {
        try
        {
            var chosen = await rpc.InvokeWithParameterObjectAsync<JsonElement?>("window/showMessageRequest",
                new { type = 2, message, actions = new[] { new { title = CalculateAgain } } });
            if (chosen is { ValueKind: JsonValueKind.Object } c && c.TryGetProperty("title", out var title) && title.GetString() == CalculateAgain
                && _documents.TryGetValue(doc.Uri, out var still) && still == doc)
                await Update(doc, patient: true);
        }
        catch (Exception) { }   // the editor gone, or one that cannot show buttons: the finding on the first line still says it
    }

    // A finding belongs to a line of the book: the range is that line, from its first word to its end.
    static object LineRange(string[] lines, int line)
    {
        int index = Math.Clamp(line - 1, 0, Math.Max(lines.Length - 1, 0));
        var text = lines.Length == 0 ? "" : lines[index];
        int start = text.Length - text.TrimStart().Length;
        return new { start = new { line = index, character = start }, end = new { line = index, character = Math.Max(text.TrimEnd().Length, start) } };
    }

    // What is asked of an open book waits until what is calculated of it is settled, for a moment at most (Patience): what
    // the editor asks after a letter typed is answered from the book as it now is. Two kinds of request wait two ways.

    // A request that changes the book or its files (a paste, a column added, a solve): the messages after it wait with it,
    // so that what is asked is done in the order asked, of the book the reader was shown. It waits for the calculation
    // going on when it was asked (none begins meanwhile: the messages wait).
    Document? Find(JsonElement p)
    {
        if (!p.TryGetProperty("uri", out var uri) || !_documents.TryGetValue(uri.GetString() ?? "", out var doc)) return null;
        doc.Calculating?.Settled.Wait(Patience);
        return doc;
    }

    // A request that only reads, asked as letters are typed (the words to offer, a hover, the rows the preview shows): the
    // messages after it are heard while it waits (DESIGN.md §11.35). The editor asks for the words to offer at every
    // letter, and a request that held the messages up made each letter's book in turn again. A letter typed meanwhile
    // gives the calculation up and begins another: that one is waited for in its turn.
    Task<Document?> Asked(JsonElement p) =>
        p.TryGetProperty("uri", out var uri) ? Settled(uri.GetString() ?? "") : Task.FromResult<Document?>(null);

    async Task<Document?> Settled(string uri)
    {
        if (!_documents.TryGetValue(uri, out var doc)) return null;
        long until = Environment.TickCount64 + (long)Patience.TotalMilliseconds;
        while (doc.Calculating is { Settled: { IsCompleted: false } going } && until - Environment.TickCount64 is > 0 and var left)
            await Task.WhenAny(going, Task.Delay((int)left)).ConfigureAwait(false);
        return doc;
    }

    /// <summary>The client asks for the book again: a preview panel just opened, or a CSV file changed on disk.</summary>
    [JsonRpcMethod("soro/refreshPreview")]
    public async Task<object> RefreshPreview(JsonElement p)
    {
        // (`known` false: the book is not open here yet, as when a preview that VS Code brought back asks before the
        // book's text has been handed over. The one who asked asks again.)
        if (await Asked(p) is not { } doc) return new { known = false };
        // What changed on the disk, told with the asking (so it is known before the book is calculated): `changed`, the
        // paths; `all`, anything may have (the window came back to the front). What the patterns found there is listed again.
        if (p.TryGetProperty("all", out var all) && all.ValueKind == JsonValueKind.True) doc.Sources.Changed(null);
        else if (p.TryGetProperty("changed", out var changed) && changed.ValueKind == JsonValueKind.Array)
            doc.Sources.Changed([.. changed.EnumerateArray().Select(c => c.GetString()).OfType<string>().Select(PathOf)]);
        // Nothing to calculate anew: the book is being calculated from this text now (a preview that opened as it
        // began: given up and begun again, a book of many files took twice as long), or it was, and nothing it reads has
        // changed since (the window came back to the front: a book of a million rows was calculated again for minutes).
        // The preview is told what there is.
        if (doc.Calculating is { Settled.IsCompleted: false } going && going.Text == doc.Text) return new { known = true };
        if (doc.Book is { } book && doc.BookText == doc.Text && doc.Inputs?.Unchanged() == true) { await Republish(doc); return new { known = true }; }
        await Update(doc);
        // (A CSV file changed on the disk: the lines over the tables said the rows of the file as it was, 928 rows of a
        // file of 4,604, until the book's text was typed into.)
        if (doc.BookText == doc.Text) await RefreshLenses();
        return new { known = true };
    }

    /// <summary>A book to start from for a CSV file: one pivot, chosen from what its columns hold (see PivotAdvisor).</summary>
    [JsonRpcMethod("soro/advisePivot")]
    public object? AdvisePivot(JsonElement p)
    {
        try
        {
            var path = Path.GetFullPath(PathOf(p.GetProperty("uri").GetString()!));
            if (!File.Exists(path)) return null;
            // (`by`: the column the reader chose in the file's grid.)
            string? by = p.TryGetProperty("by", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
            var advice = PivotAdvisor.For(path, p.TryGetProperty("japanese", out var j) && j.ValueKind == JsonValueKind.True, by);
            return new { book = advice.Book, message = advice.Message };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or UriFormatException or ArgumentException or InvalidDataException) { return null; }
    }

    /// <summary>
    /// For a file a book is to be made for: whether it looks like one of columns at fixed places (no commas or tabs
    /// between its fields), its first lines, and the widths Soro would choose, for the reader to say where the columns are.
    /// </summary>
    [JsonRpcMethod("soro/columnsAt")]
    public object? ColumnsAt(JsonElement p)
    {
        try
        {
            var path = Path.GetFullPath(PathOf(p.GetProperty("uri").GetString()!));
            if (!File.Exists(path)) return null;
            var (isFixed, lines, widths) = FixedRows.Guess(path);
            // (A log of rows of JSON has no commas either, when its objects have one key: it is not cut into columns.)
            if (isFixed && JsonRows.Is(path) && lines.Length > 0 && JsonRows.HoldsObject(lines[0])) isFixed = false;
            return new { @fixed = isFixed, lines, widths };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or UriFormatException or ArgumentException) { return null; }
    }

    /// <summary>The CSV files a book reads, to open them beside it.</summary>
    /// <summary>
    /// The CSV files a book reads; with `table`, those the cells of that table are kept in (its own, or those of the
    /// table it is made from). `inBook`: the rows of that table are written in the book itself.
    /// </summary>
    [JsonRpcMethod("soro/book/files")]
    public async Task<object?> BookFiles(JsonElement p)
    {
        if (await Asked(p) is not { Book: { } book }) return null;
        if (!p.TryGetProperty("table", out var named) || named.ValueKind != JsonValueKind.String)
            // (`folders`: those the patterns list, with the folders under them, to be watched: DESIGN.md §11.17.)
            // (`groups`: the files of each table that reads them, for the preview to choose one from: DESIGN.md §11.80.)
            return new
            {
                files = book.DataFiles.Select(f => new Uri(f).AbsoluteUri).ToArray(), folders = book.ListedFolders.Select(f => new Uri(f).AbsoluteUri).ToArray(), inBook = false,
                groups = book.Tables.Where(t => t.Source == null && t.FilesRead.Count > 0).Select(t => new { table = t.Name, files = t.FilesRead.Select(f => new Uri(f).AbsoluteUri).ToArray() }).ToArray(),
            };
        var table = book.FindTable(named.GetString() ?? "");
        // `unsaved`: those of them that are open in a grid with changes that are not saved (what a save is for).
        return new
        {
            files = FilesOf(table).Select(f => new Uri(f).AbsoluteUri).ToArray(),
            unsaved = FilesOf(table).Where(Changed).Select(f => new Uri(f).AbsoluteUri).ToArray(),
            inBook = table != null && Kept(table).Decl.SourceFile == null,
        };
    }

    // The table that keeps the rows of a table: itself, or the one it is made from (and that one from another).
    static TableData Kept(TableData table) { while (table.Source != null) table = table.Source; return table; }
    static IReadOnlyList<string> FilesOf(TableData? table) => table == null ? [] : Kept(table).FilesRead;

    // Whether a table has changes that are not saved: its file is open in a grid and changed there.
    bool Unsaved(TableData table) => FilesOf(table).Any(Changed);
    bool Changed(string file) => _stores.Values.Any(s => s.IsChanged && string.Equals(s.Path, file, StringComparison.OrdinalIgnoreCase));

    // The row of a table that a row of the preview is: another, while the reader has the table filtered or sorted there.
    static int TableRow(Document doc, Workbook book, TableData? table, int shown)
    {
        if (table == null) return -1;
        var looked = doc.Looked(book, table);
        return ReferenceEquals(looked, table) ? shown : shown >= 0 && shown < looked.RowCount ? looked.SourceRow(shown) : -1;
    }

    /// <summary>How the cell under the pointer got its value: `row` counts the preview's rows from 0.</summary>
    [JsonRpcMethod("soro/explain")]
    public async Task<object> Explain(JsonElement p)
    {
        if (await Asked(p) is not { Book: { } book } doc) return new { text = "" };
        var table = book.FindTable(p.GetProperty("table").GetString() ?? "");
        var column = ColumnOf(table, p);
        int row = TableRow(doc, book, table, p.GetProperty("row").GetInt32());
        if (table == null || column == null || row < 0 || row >= table.RowCount) return new { text = "" };
        return new { text = book.ExplainCell(table, row, column) };
    }

    /// <summary>
    /// Where a cell of the book's preview is written, for the editor to show it selected: a cell of
    /// the data is its field in the CSV file (typing then replaces it), a calculated cell is the line
    /// of the book with its formula. Lines and characters count from 0.
    /// </summary>
    [JsonRpcMethod("soro/locate")]
    public async Task<object?> Locate(JsonElement p)
    {
        if (await Asked(p) is not { Book: { } book } doc) return null;
        var table = book.FindTable(p.GetProperty("table").GetString() ?? "");
        var column = ColumnOf(table, p);
        int row = TableRow(doc, book, table, p.GetProperty("row").GetInt32());
        if (table == null || column == null || row < 0 || row >= table.RowCount) return null;

        var (file, line, field) = book.Locate(table, row, column);
        // A file open in the editor is looked up in its tree, without putting its whole text together.
        if (file != null && field >= 0 && OpenTree(file) is { } tree)
        {
            var (record, _) = tree.RecordAtLine(line);
            if (record >= 1 && new CsvSheet(tree).Locate(record - 1, field) is { } place)
                return new { uri = new Uri(file).AbsoluteUri, line = place.StartLine, start = place.StartCharacter, end = place.StartLine == place.EndLine ? place.EndCharacter : place.StartCharacter };
        }
        var lines = (file == null ? doc.Text : book.ReadFile(file)).Replace("\r\n", "\n").Split('\n');
        var text = line >= 0 && line < lines.Length ? lines[line] : "";
        var (start, end) = field >= 0 ? Csv.FieldSpan(text, field) : (text.Length - text.TrimStart().Length, text.TrimEnd().Length);
        return new { uri = file == null ? doc.Uri : new Uri(file).AbsoluteUri, line, start, end = Math.Max(start, end) };
    }

    /// <summary>
    /// Writes the book, as it stands in the editor, as an Excel workbook of formulas beside it (or
    /// at `path`). Answers with where, and what had to be written as values.
    /// </summary>
    [JsonRpcMethod("soro/export")]
    public object Export(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc) return new { error = "The book is not open." };
        var path = p.TryGetProperty("path", out var given) && given.GetString() is { Length: > 0 } target ? target : Path.ChangeExtension(doc.Path, ".xlsx");
        if (!Overwrite(p) && !Exported.MayWrite(path)) return new { exists = Path.GetFullPath(path) };
        try
        {
            var result = XlsxExport.Write(book, path);
            return new { path = result.Path, sheets = result.Sheets, formulas = result.Formulas, notes = result.Notes };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // A workbook that is open in Excel cannot be written over: say so, instead of failing.
            return new { error = e.Message };
        }
    }

    /// <summary>
    /// Writes a tab of the book's preview, the book as it stands in the editor, beside the book (`BOOK-TAB.csv`, or at
    /// `path`): a table or a view as a CSV file of its values, the columns it shows; a page as Markdown (`BOOK-PAGE.md`),
    /// what its texts quote put in. Without `tab`, answers with the tabs there are to choose from.
    /// </summary>
    [JsonRpcMethod("soro/exportTab")]
    public object ExportTab(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc) return new { error = "The book is not open." };
        var asked = p.TryGetProperty("tab", out var named) ? named.GetString() : null;
        var views = Variants.Views(book).ToList();
        if (string.IsNullOrEmpty(asked))
            return new { tabs = book.Tables.Select(t => t.Name).Concat(views.Select(v => v.Name)).Concat(book.Decl.Pages.Select(g => g.Name)).ToArray() };
        var table = book.FindTable(asked);
        var view = table == null ? views.FirstOrDefault(v => v.Name == asked) : null;
        var page = table == null && view == null ? book.Decl.Pages.FirstOrDefault(g => g.Name == asked) : null;
        if (table == null && view == null && page == null) return new { error = $"The book has no table, view or page '{asked}'." };
        var path = p.TryGetProperty("path", out var given) && given.GetString() is { Length: > 0 } target ? target
            : Path.Combine(Path.GetDirectoryName(doc.Path) ?? ".", $"{Path.GetFileNameWithoutExtension(doc.Path)}-{asked}.{(page != null ? "md" : "csv")}");
        try
        {
            // Never over a file the book reads: that would be its data written over with what was made of it.
            if (book.DataFiles.Any(f => string.Equals(Path.GetFullPath(f), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)))
                return new { error = $"{Path.GetFileName(path)} is a file the book reads: it is not written over. Choose another name." };
            if (!Overwrite(p) && !Exported.MayWrite(path)) return new { exists = Path.GetFullPath(path) };
            if (page != null)
            {
                CsvExport.WritePage(book, page, path);
                return new { path };
            }
            bool guard = p.TryGetProperty("guardFormulas", out var g) && g.ValueKind == JsonValueKind.True;
            int rows = table != null ? CsvExport.Write(book, table, path, guard) : CsvExport.Write(view!, path, guard);
            return new { path, rows };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new { error = e.Message };
        }
    }

    /// <summary>
    /// Writes a CSV file as an Excel workbook beside it: one sheet, its rows as a table, numbers and dates as such.
    /// The file as it stands in its grid, saved or not. A file with more rows than a sheet holds is not written.
    /// </summary>
    [JsonRpcMethod("soro/exportCsv")]
    public object ExportCsv(JsonElement p)
    {
        try
        {
            var file = Path.GetFullPath(PathOf(p.GetProperty("uri").GetString() ?? ""));
            if (!File.Exists(file)) return new { error = "The file is not on the disk." };
            const int most = 1_048_575;         // the rows of a sheet, less the one for the names
            if (new FileInfo(file).Length > 400L << 20)
                return new { error = $"The file is too large for a workbook: a sheet holds {most:N0} rows." };
            // A book of one table over the file, as a reader would write it; the table is named after the file when that is a name.
            var name = Path.GetFileNameWithoutExtension(file);
            if (!Lexer.IsName(name)) name = "data";
            var book = new Workbook($"table {name} from {Path.GetFileName(file)}\n", Path.GetDirectoryName(file) ?? ".", new BookSources(OpenTree));
            if (book.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error) is { } wrong) return new { error = wrong.Message };
            if (book.Tables.Count == 0 || book.Tables[0].RowCount > most)
                return new { error = $"The file has more rows than a sheet holds ({most:N0})." };
            var path = p.TryGetProperty("path", out var given) && given.GetString() is { Length: > 0 } target ? target : Path.ChangeExtension(file, ".xlsx");
            if (!Overwrite(p) && !Exported.MayWrite(path)) return new { exists = Path.GetFullPath(path) };
            var result = XlsxExport.Write(book, path);
            return new { path = result.Path, sheets = result.Sheets, formulas = result.Formulas, notes = result.Notes };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or UriFormatException or ArgumentException)
        {
            return new { error = e.Message };
        }
    }

    // Whether the reader said to write over a file there that Soro did not write as it is (asked when the answer was `exists`).
    static bool Overwrite(JsonElement p) => p.TryGetProperty("overwrite", out var o) && o.ValueKind == JsonValueKind.True;

    /// <summary>
    /// Writes a picture of a chart the preview made (`data`: base64 of a PNG, or the text of an SVG) at `path`, as the
    /// other exports are written (Exported): `exists` when a file is there that Soro did not write as it is.
    /// </summary>
    [JsonRpcMethod("soro/writePicture")]
    public object WritePicture(JsonElement p)
    {
        var path = p.GetProperty("path").GetString() ?? "";
        var data = p.GetProperty("data").GetString() ?? "";
        bool png = path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        if (!png && !path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) return new { error = "A picture is written as .png or .svg." };
        if (!Overwrite(p) && !Exported.MayWrite(path)) return new { exists = Path.GetFullPath(path) };
        try
        {
            var bytes = png ? Convert.FromBase64String(data) : new System.Text.UTF8Encoding(false).GetBytes(data);
            Exported.Write(path, stream => stream.Write(bytes));
            return new { path = Path.GetFullPath(path) };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            return new { error = e.Message };
        }
    }

    // ---- a table of a book, in the grid ----

    // The table and the book a request from the grid names.
    (Workbook Book, TableData Table, Document Doc)? TableOf(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc) return null;
        // The table as the reader looks at it in the preview: with a filter or a sort, some of its rows, in an order.
        return book.FindTable(p.GetProperty("table").GetString() ?? "") is { } table ? (book, doc.Looked(book, table), doc) : null;
    }

    // The book as the preview shows it: each table as the reader looks at it.
    BookModel Model(Document doc, Workbook book)
    {
        var model = BookModel.Build(book, PreviewRows, table =>
            doc.Looked(book, table) is var shown && !ReferenceEquals(shown, table)
                ? (shown, doc.Views.TryGetValue(table.Name, out var view) ? view with { Total = table.RowCount } : new TableFilter(table.RowCount, [], null, false))
                : null,
            table => doc.Outlined(book, table) is { } look && doc.Views.TryGetValue(table.Name, out var view) ? (look, view with { Total = table.RowCount }) : null);
        // A table whose file has changes that are not saved is marked so on its tab (as an editor's tab is).
        for (int i = 0; i < model.Tables.Count; i++)
            if (!model.Tables[i].Pivot && !model.Tables[i].View && book.FindTable(model.Tables[i].Name) is { } table && Unsaved(table))
                model.Tables[i] = model.Tables[i] with { Changed = true };
        // And the book says, above its tables, which of its files have them: a change made here is in the file's grid
        // until it is saved there.
        var unsaved = book.DataFiles.Where(Changed).Select(Path.GetFileName).OfType<string>().ToList();
        return unsaved.Count == 0 ? model : model with { Unsaved = unsaved };
    }

    // ---- the rows a book bookmarks, shown in the grids of the files it reads ----
    //
    // A CSV file's own grid marks the rows that a book bookmarks (`mark` under a table that reads the file), as it
    // shows what a book cannot read in the file: of every book that is open, and every table of it, together; each
    // mark says whose it is. They are found after the book is calculated, in a while and by the way: the marked rows of
    // a table (a unit of the book: taken from the version before while its marks and its rows stay, DESIGN.md §11.25)
    // are put at their places a stretch at a time, between which whatever else is asked is answered, and a book that
    // has been calculated anew meanwhile ends the going through.

    // By book (its URI): by file (its path): the lines of the file (from 1) that are marked, each with who marks it.
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<string, Dictionary<int, FileMark>>> _fileMarks = new();

    /// <summary>
    /// A row of a file that a book marks: which book and which tables (`who`), whether a `mark at` names it, and whether
    /// a condition marks it (DESIGN.md §11.71: the two are told apart, and a row may be both).
    /// </summary>
    readonly record struct FileMark(string Who, bool Named, bool ByCondition, IReadOnlyList<string>? Names = null)
    {
        // (`Names`: the names it is bookmarked by, `mark NAME = ROW`, for the grid to show by its number.)
        public FileMark With(FileMark other) => new(Who.Split("; ").Contains(other.Who) ? Who : Who + "; " + other.Who, Named || other.Named, ByCondition || other.ByCondition,
            Names == null ? other.Names : other.Names == null ? Names : [.. Names.Concat(other.Names).Distinct()]);
    }

    /// <summary>How many rows are asked about at a stretch (for the tests: a small number makes many stretches).</summary>
    public static int MarkStretch = 20_000;

    Dictionary<int, FileMark>? MarkedLines(string file)
    {
        Dictionary<int, FileMark>? all = null;
        // (The books in the order of their names: whose a mark is, is said the same way each time.)
        foreach (var byFile in _fileMarks.OrderBy(b => b.Key, StringComparer.Ordinal).Select(b => b.Value))
            foreach (var (path, lines) in byFile)
            {
                if (!string.Equals(path, file, StringComparison.OrdinalIgnoreCase)) continue;
                all ??= [];
                foreach (var (line, mark) in lines) all[line] = all.TryGetValue(line, out var before) ? before.With(mark) : mark;
            }
        return all;
    }

    Task MarksChanged(IEnumerable<string> files)
    {
        var uris = _stores.Where(s => files.Contains(s.Value.Path, StringComparer.OrdinalIgnoreCase)).Select(s => s.Key).ToArray();
        return uris.Length == 0 ? Task.CompletedTask : rpc.NotifyWithParameterObjectAsync("soro/store/marks", new { uris });
    }

    async Task FileMarks(Document doc, Workbook book)
    {
        try
        {
            _fileMarks.TryGetValue(doc.Uri, out var before);
            // Only for files that are open in a grid of their own, and tables that mark rows.
            var open = _stores.Values.Select(s => s.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var marking = book.Tables.Where(t => book.MarksUnder(t).Count > 0 && !t.Decl.IsPivot && t.FilesRead.Count + (t.Source == null ? 0 : 1) > 0).ToList();
            var found = new Dictionary<string, Dictionary<int, FileMark>>(StringComparer.OrdinalIgnoreCase);
            if (open.Count > 0)
                foreach (var t in marking)
                {
                    string who = $"{Path.GetFileName(doc.Path)}: {t.Name}";
                    await Task.Yield();
                    if (!ReferenceEquals(doc.Book, book)) return;       // calculated anew meanwhile: that book finds its own
                    // (The marked rows are a unit of the book: of a version whose marks and rows stayed, those of the one before.)
                    var marked = book.MarkedRows(t);
                    for (int i = 0; i < marked.Length; i++)
                    {
                        if (i > 0 && i % Math.Max(MarkStretch, 1) == 0)
                        {
                            await Task.Yield();
                            if (!ReferenceEquals(doc.Book, book)) return;
                        }
                        if (book.PlaceOf(t, marked[i]) is not var (file, line) || !open.Contains(file)) continue;
                        if (!found.TryGetValue(file, out var lines)) found[file] = lines = [];
                        // (Named, or not: then a condition marks it. Named, whether a condition marks it too is asked: the
                        // rows named are few, each written by hand.)
                        bool named = book.IsNamed(t, marked[i]);
                        var mark = new FileMark(who, named, !named || book.WhyMarked(t, marked[i]).Conditions.Count > 0,
                            named && book.MarkNames(t, marked[i]) is { Count: > 0 } names ? names : null);
                        lines[line + 1] = lines.TryGetValue(line + 1, out var had) ? had.With(mark) : mark;
                    }
                }
            // What the book marks at its margin: rows of files by their place, of no table. (Said by the book alone.)
            foreach (var (file, line, name) in book.MarkedAtMargin())
            {
                if (!open.Contains(file)) continue;
                if (!found.TryGetValue(file, out var lines)) found[file] = lines = [];
                var mark = new FileMark(Path.GetFileName(doc.Path), true, false, name == null ? null : [name]);
                lines[line] = lines.TryGetValue(line, out var had) ? had.With(mark) : mark;
            }
            if (found.Count == 0) _fileMarks.TryRemove(doc.Uri, out _); else _fileMarks[doc.Uri] = found;
            await MarksChanged((before?.Keys ?? Enumerable.Empty<string>()).Concat(found.Keys).Distinct(StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is OperationCanceledException or StreamJsonRpc.ConnectionLostException or ObjectDisposedException) { }
    }

    // The previews are told again without anything being calculated: a file was saved, or its changes let go.
    async Task PreviewsAgain()
    {
        foreach (var doc in _documents.Values) await Republish(doc);
    }

    async Task Republish(Document doc)
    {
        if (doc.Book is { } book) await SendPreview(doc, book);
    }

    static List<ColumnFilter> FiltersOf(JsonElement p) => !p.TryGetProperty("filters", out var filters) || filters.ValueKind != JsonValueKind.Array ? []
        : [.. filters.EnumerateArray().Select(f => new ColumnFilter(f.GetProperty("column").GetInt32(), f.TryGetProperty("text", out var text) ? text.GetString() ?? "" : "",
            f.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Array ? [.. values.EnumerateArray().Select(v => v.GetString() ?? "")] : null))];

    /// <summary>
    /// Filters a table of the book in its preview: `filters`, each of a column (by its place among those shown), as
    /// the grid of a CSV file takes them. Nothing of the book changes. A condition that cannot be read is refused,
    /// with why, and the table stays as it was looked at.
    /// </summary>
    [JsonRpcMethod("soro/table/filter")]
    public async Task<object?> TableFilter(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc || book.FindTable(p.GetProperty("table").GetString() ?? "") is not { } table) return null;
        var filters = FiltersOf(p).Where(f => f.Text.Trim().Length > 0 || f.Values != null).ToList();
        doc.Views.TryGetValue(table.Name, out var before);
        try { book.Viewed(table, filters); }
        catch (ArgumentException e) { return new { ok = false, message = e.Message }; }
        Look(doc, table, new TableFilter(table.RowCount, filters, before?.SortColumn, before?.Descending ?? false, before?.Around));
        await Republish(doc);
        var shown = doc.Looked(book, table);
        return new { ok = true, message = filters.Count == 0 ? "" : $"{shown.RowCount:N0} of {table.RowCount:N0} rows", rows = shown.RowCount, total = table.RowCount };
    }

    /// <summary>Puts the rows of a table of the book, in its preview, in the order of a column (`column` null: the table's own order).</summary>
    [JsonRpcMethod("soro/table/sort")]
    public async Task<object?> TableSort(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc || book.FindTable(p.GetProperty("table").GetString() ?? "") is not { } table) return null;
        doc.Views.TryGetValue(table.Name, out var before);
        int? column = p.TryGetProperty("column", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : null;
        // (`all`: the look let go as a whole, the filters and the marked rows too: as the book has it.)
        bool all = p.TryGetProperty("all", out var a) && a.ValueKind == JsonValueKind.True;
        Look(doc, table, new TableFilter(table.RowCount, all ? [] : before?.Filters ?? [], column, p.TryGetProperty("descending", out var d) && d.ValueKind == JsonValueKind.True, all ? null : before?.Around));
        await Republish(doc);
        return new { ok = true };
    }

    /// <summary>
    /// The edit of the book that makes the order a table is sorted in here its own: the column it is sorted by is put
    /// first in its `sort` (taken out of where it stood there), the other keys after it, so rows alike in it stay in
    /// the order the book had them. A table with no `sort` is given one, under its first line. The filters are not
    /// written: what a filter says (`top 10`, `>avg`) is no `where` (DESIGN.md §11.64).
    /// </summary>
    [JsonRpcMethod("soro/table/sortToBook")]
    public object? TableSortToBook(JsonElement p)
    {
        static object No(string message) => new { ok = false, message, edits = Array.Empty<object>() };
        if (Find(p) is not { Book: { } book } doc || book.FindTable(p.GetProperty("table").GetString() ?? "") is not { } table) return null;
        if (!doc.Views.TryGetValue(table.Name, out var view) || view.SortColumn is not { } c || c < 0 || c >= table.Shown.Count)
            return No($"'{table.Name}' is not sorted here: sort it by a column first");
        // (The lines are those of the book that was calculated: one typed since is waited for.)
        if (doc.Text != doc.BookText) return No("the book is being calculated: try again in a moment");
        string name = table.Shown[c].Name;
        if (name.Length == 0 || name.Any(ch => char.IsWhiteSpace(ch) || ch == ',')) return No($"the column '{name}' cannot be named in a `sort` line");
        var decl = table.Decl;
        var keys = new List<(string Name, bool Descending)> { (name, view.Descending) };
        keys.AddRange(decl.Sort.Where(k => k.Name != name));
        string sort = "sort " + string.Join(", ", keys.Select(k => k.Descending ? k.Name + " desc" : k.Name));
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n');
        if (decl.SortAt is { } at && book.LineOf(at) is > 0 and var line && line <= lines.Length)
        {
            // The words of the line are written anew; what stands before and after them (its indent, a comment) stays.
            var said = System.Text.RegularExpressions.Regex.Match(lines[line - 1], @"^(\s*)sort\b.*?(\s*//.*)?$");
            string now = said.Success ? said.Groups[1].Value + sort + said.Groups[2].Value : "  " + sort;
            return new { ok = true, message = "", edits = new object[] { new { startLine = line - 1, endLine = line, text = now + "\n" } } };
        }
        int head = book.LineOf(decl.At);
        if (head <= 0 || head > lines.Length) return No($"the first line of '{table.Name}' is not found in the book");
        // Under the first line, as indented as the line after it is (two spaces when none is).
        string next = head < lines.Length ? lines[head] : "";
        string indent = next.Length > 0 && char.IsWhiteSpace(next[0]) ? next[..(next.Length - next.TrimStart().Length)] : "  ";
        return new { ok = true, message = "", edits = new object[] { new { startLine = head, endLine = head, text = indent + sort + "\n" } } };
    }

    // A table looked at with no filter and in its own order is the table: nothing is kept of it.
    static void Look(Document doc, TableData table, TableFilter view)
    {
        doc.Forget(table.Name);
        doc.Held.TryRemove(table.Name, out _);
        if (view.Filters.Count == 0 && view.SortColumn == null && view.Around == null) doc.Views.TryRemove(table.Name, out _); else doc.Views[table.Name] = view;
    }

    /// <summary>What a column of a table of the book holds, for the list its filter chooses from: of the rows the other columns' filters let through.</summary>
    [JsonRpcMethod("soro/table/values")]
    public async Task<object?> TableValues(JsonElement p)
    {
        if (await Asked(p) is not { Book: { } book } doc || book.FindTable(p.GetProperty("table").GetString() ?? "") is not { } table) return null;
        var (values, complete) = book.ValuesOf(table, p.GetProperty("column").GetInt32(), doc.Views.TryGetValue(table.Name, out var view) ? view.Filters : []);
        return new { values = values.Select(v => new { value = v.Value, count = v.Count }), complete };
    }

    /// <summary>
    /// Where Ctrl and ↑ or ↓ take the active cell of a table of the book, as it is shown (filtered, sorted): a cell is
    /// empty when it shows nothing (DESIGN.md §11.66). Null for the rows of a pivot's outline: the grid goes to the first
    /// or the last row there.
    /// </summary>
    [JsonRpcMethod("soro/table/edge")]
    public async Task<object?> TableEdge(JsonElement p)
    {
        int column = p.GetProperty("column").GetInt32(), row = p.GetProperty("row").GetInt32();
        if (await Asked(p) is { Book: { } shown } && Variants.Views(shown).FirstOrDefault(v => v.Name == (p.GetProperty("table").GetString() ?? "")) is { } view)
            return new { row = GridMoves.Edge(row, Step(p), view.Rows.Count, r => column >= view.Rows[r].Length || string.IsNullOrEmpty(view.Rows[r][column])) };
        if (p.TryGetProperty("level", out var level) && level.ValueKind == JsonValueKind.Number && level.GetInt32() > 0) return null;
        if (TableOf(p) is not var (book, t, _) || column < 0 || column >= t.Shown.Count) return null;
        var by = t.Shown[column];
        return new { row = GridMoves.Edge(row, Step(p), t.RowCount, r => book.Format(book.GetCell(t, r, by)).Length == 0) };
    }
    /// <summary>
    /// The rows of a table the grid shows: `from` (from 0) and `count`. Each with the line of its
    /// CSV file (from 1; for a row no file holds, its place in the table), its cells as the report
    /// shows them, the cells that failed and why, and whether a check does not hold for it.
    /// </summary>
    [JsonRpcMethod("soro/table/rows")]
    public async Task<object?> TableRows(JsonElement p)
    {
        // A view: its rows are text already.
        if (await Asked(p) is { Book: { } shown } && Variants.Views(shown).FirstOrDefault(v => v.Name == (p.GetProperty("table").GetString() ?? "")) is { } view)
        {
            int start = Math.Clamp(p.GetProperty("from").GetInt32(), 0, view.Rows.Count);
            int some = Math.Clamp(p.GetProperty("count").GetInt32(), 0, Math.Min(2000, view.Rows.Count - start));
            return new
            {
                from = start, total = view.Rows.Count, table = view.Name,
                rows = view.Rows.Skip(start).Take(some).Select((cells, i) => new { line = start + i + 1, cells, errors = (Dictionary<int, string>?)null, state = (string?)null }).ToList(),
            };
        }
        if (TableOf(p) is not var (book, t, shownIn)) return null;
        // The rows that stand over a pivot's rows in its outline (`level` of its `rows` columns): laid out in the pivot's columns.
        if (p.TryGetProperty("level", out var asked) && asked.ValueKind == JsonValueKind.Number && asked.GetInt32() is > 0 and var level)
        {
            if (book.Coarser(t, level) is not { } over) return null;
            int first = Math.Clamp(p.GetProperty("from").GetInt32(), 0, over.RowCount);
            int some = Math.Clamp(p.GetProperty("count").GetInt32(), 0, Math.Min(2000, over.RowCount - first));
            var same = t.Shown.Select((c, i) => i < level ? over.Columns[i] : i < t.Decl.PivotRows.Count ? null : over.Find(c.Name)).ToArray();
            // Filtered, the outline says of each such row what the rows shown under it come to: asked of the pivot of the
            // rows that are shown (found by the row's names; a column it has not is one no row shown has anything in).
            var filtered = shownIn.Outlined(book, t);
            var nodes = new List<object>(some);
            for (int r = first; r < first + some; r++)
            {
                var cells = new string[same.Length];
                Dictionary<int, string>? errors = null;
                var seen = filtered == null ? null : book.CoarserShown(t, level, filtered, r);
                for (int c = 0; c < cells.Length; c++)
                {
                    if (same[c] == null) { cells[c] = ""; continue; }
                    // (The names of the row are its own; what it comes to is of the rows shown, when it is filtered.)
                    Value v;
                    if (filtered == null || c < level) v = book.GetCell(over, r, same[c]!);
                    else if (seen is var (part, at) && part.Find(same[c]!.Name) is { } there) v = book.GetCell(part, at, there);
                    else { cells[c] = ""; continue; }
                    cells[c] = book.Format(v);
                    if (v is ErrorValue e) (errors ??= [])[c] = $"{e.Code}: {e.Message}";
                }
                nodes.Add(new { line = 0, cells, errors, state = (string?)null });
            }
            return new { from = first, total = over.RowCount, table = t.Name, level, rows = nodes };
        }
        int from = Math.Clamp(p.GetProperty("from").GetInt32(), 0, t.RowCount);
        int count = Math.Min(p.GetProperty("count").GetInt32(), Math.Min(2000, t.RowCount - from));
        var states = book.RowStates(t);
        bool marks = book.HasMarks(t);
        // Filtered, sorted, or only the marked rows: each keeps the number it has in the table, so that a row is known by
        // its number whatever is shown with it (as a spreadsheet's filter keeps the numbers of the rows down its left).
        bool looked = book.FindTable(t.Name) is { } whole && !ReferenceEquals(whole, t);
        var rows = new List<object>(Math.Max(count, 0));
        // (`at`, of a row of a table that reads its file itself: the file (its place in `files`, with the version of the
        // file's grid the book read it in) and the row there. A cell typed is said by it, which the book calculating again
        // (filtering, sorting again) does not change: DESIGN.md §11.45.)
        var files = new List<(string Path, CsvTree Tree)>();
        int[]? At(int r)
        {
            if ((looked ? book.FindTable(t.Name) : t)?.Own is not { Source: null } own || own.Decl.SourceFile == null || own.Decl.IsPivot
                || book.RowPlace(t, r) is not var (file, line) || book.TreeRead(file) is not { } tree) return null;
            int at = files.FindIndex(f => ReferenceEquals(f.Tree, tree));
            if (at < 0) { at = files.Count; files.Add((file, tree)); }
            return [at, tree.RecordAtLine(line).Record - 1];
        }
        for (int r = from; r < from + count; r++)
        {
            var cells = new string[t.Shown.Count];
            Dictionary<int, string>? errors = null;
            for (int c = 0; c < cells.Length; c++)
            {
                var v = book.GetCell(t, r, t.Shown[c]);
                cells[c] = book.Format(v);
                if (v is ErrorValue e) (errors ??= [])[c] = $"{e.Code}: {e.Message}";
            }
            // (`mark`: the row is bookmarked. Asked for the rows in view alone: nothing goes over the table for it.)
            // (`number`: the row's place in the table, as the grid counts it down the left. `line` is where it is written in
            // its file, for the grid to bookmark it by; it starts again in each file and skips the lines a table leaves out,
            // so it is said as `place` (`web.log:120`) when the number is pointed at, not counted with.)
            // (`markBy`, of a marked row: whether a `mark at` names it, which the preview can take away, and the conditions
            // that mark it, which only the book changes: the preview says them, and goes to their lines.)
            bool marked = marks && book.IsMarked(t, r);
            object? markBy = null;
            if (marked && book.WhyMarked(t, r) is var (named, by))
                markBy = new { named, names = named ? book.MarkNames(t, r) : [], by = by.Select(m => new { text = m.Condition!.Text, line = book.LineOf(m.At) }).ToArray() };
            rows.Add(new { line = book.RowPlace(t, r) is { } place ? place.Line + 1 : r + 1, number = (looked ? t.SourceRow(r) : r) + 1, place = book.PlaceName(t, r), cells, errors, state = states.GetValueOrDefault(r), mark = marked, markBy, at = At(r) });
        }
        return new { from, total = t.RowCount, table = t.Name, rows, files = files.Select(f => new { path = f.Path, read = ReadIn(f.Path, f.Tree) }).ToArray() };
    }

    // The rows of the source behind a row of a pivot (`table`, `row`), as rows of the table that has the name, and which of
    // the source's columns shown are shown under the row. Null: no such row.
    async Task<(Workbook Book, TableData Source, int[] Behind, int[] Columns)?> DetailOf(JsonElement p)
    {
        // (The row is counted among the rows the reader sees: with a filter or a sort on the pivot, it is another row of
        // the pivot itself, and it is that one whose rows stand behind it. Asked of the rows as looked at, a pivot that
        // was filtered opened nothing.)
        if (await Asked(p) is not { Book: { } book } doc || book.FindTable(p.GetProperty("table").GetString() ?? "") is not { } t
            || book.Behind(t, TableRow(doc, book, t, p.GetProperty("row").GetInt32())) is not var (kept, behind)) return null;
        // A pivot with `where` is made of a table without a name (the rows the condition keeps): the rows are shown as
        // rows of the table that has the name, which is where they can be gone to.
        var source = kept;
        Func<int, int> named = r => r;
        while (book.FindTable(source.Name) != source && source.Source != null)
        {
            var (inner, before) = (source, named);
            named = r => inner.SourceRow(before(r));
            source = source.Source;
        }
        // The columns the pivot's rows are made of are not shown: every row under a row holds, in each of them, what the
        // row says already. (The column spread across is: the rows under a row are of all its values. And when the
        // table shows nothing else, they are all there is to show.)
        var grouped = t.Decl.PivotRows.ToHashSet();
        int[] columns = [.. Enumerable.Range(0, source.Shown.Count).Where(c => !grouped.Contains(source.Shown[c].Name))];
        if (columns.Length == 0) columns = [.. Enumerable.Range(0, source.Shown.Count)];
        return (book, source, [.. behind.Select(named)], columns);
    }

    // The filters said of the columns shown under an opened row (by their places there), as filters of the source's
    // columns shown (by theirs).
    static List<ColumnFilter> DetailFilters(JsonElement p, int[] columns) =>
        [.. FiltersOf(p).Where(f => f.Column >= 0 && f.Column < columns.Length && (f.Text.Trim().Length > 0 || f.Values != null)).Select(f => f with { Column = columns[f.Column] })];

    /// <summary>
    /// The rows of the source behind a row of a pivot, as the grid shows them under it when the row is
    /// opened: the source's columns, and at most 200 rows (`total` says how many there are; `all`, how many stand
    /// behind the row before the filters). `filters` (each of a column shown under the row, by its place there) and
    /// `sort` / `descending`: as the reader filtered and sorted them there, as a table's are (the page keeps them, and
    /// sends them each time). A condition that cannot be read: `refused`, with why, and nothing else.
    /// </summary>
    [JsonRpcMethod("soro/table/detail")]
    public async Task<object?> TableDetail(JsonElement p)
    {
        if (await DetailOf(p) is not var (book, source, behind, columns)) return null;
        int all = behind.Length;
        // (Filtered or sorted, every row behind the row is asked; as it is, only those shown are read.)
        var filters = DetailFilters(p, columns);
        int? sort = p.TryGetProperty("sort", out var s) && s.ValueKind == JsonValueKind.Number && s.GetInt32() is var sortBy && sortBy >= 0 && sortBy < columns.Length ? columns[sortBy] : null;
        if (filters.Count > 0 || sort != null)
        {
            try { behind = book.ViewedAmong(source, behind, filters, sort, p.TryGetProperty("descending", out var d) && d.ValueKind == JsonValueKind.True); }
            catch (ArgumentException e) { return new { refused = e.Message }; }
        }
        const int most = 200;
        var rows = new List<object>();
        var right = new bool[columns.Length];
        var seen = new bool[columns.Length];
        // (Each says whether its table marks it, and why, as a row of that table's own tab says: it is marked from here too.)
        bool marks = book.HasMarks(source);
        foreach (int r in behind.Take(most))
        {
            var cells = new string[columns.Length];
            for (int c = 0; c < cells.Length; c++)
            {
                var v = book.GetCell(source, r, source.Shown[columns[c]]);
                cells[c] = book.Format(v);
                // Numbers line up on the right: told by the first cell of the column that holds something.
                if (!seen[c] && v is not EmptyValue) { seen[c] = true; right[c] = v is NumberValue; }
            }
            bool marked = marks && book.IsMarked(source, r);
            object? markBy = null;
            if (marked && book.WhyMarked(source, r) is var (byName, by))
                markBy = new { named = byName, names = byName ? book.MarkNames(source, r) : [], by = by.Select(m => new { text = m.Condition!.Text, line = book.LineOf(m.At) }).ToArray() };
            rows.Add(new { row = r, line = book.RowPlace(source, r) is { } place ? place.Line + 1 : r + 1, number = rows.Count + 1, place = book.PlaceName(source, r), cells, mark = marked, markBy });
        }
        // (`columns`: which of the columns the table shows each is, for a cell to be gone to where it is written.)
        return new { source = source.Name, header = columns.Select(c => source.Shown[c].Name).ToArray(), columns, right, total = behind.Length, all, rows };
    }

    /// <summary>
    /// What a column shown under an opened row of a pivot (`column`, by its place there) holds among the rows behind
    /// the row, for the list its filter chooses from: of the rows the other columns' `filters` let through, as a table's.
    /// </summary>
    [JsonRpcMethod("soro/table/detailValues")]
    public async Task<object?> TableDetailValues(JsonElement p)
    {
        if (await DetailOf(p) is not var (book, source, behind, columns)) return null;
        int column = p.GetProperty("column").GetInt32();
        if (column < 0 || column >= columns.Length) return null;
        try
        {
            var (values, complete) = book.ValuesAmong(source, behind, columns[column], DetailFilters(p, columns));
            return new { values = values.Select(v => new { value = v.Value, count = v.Count }), complete };
        }
        // (Another column's condition that cannot be read: the values of every row are listed.)
        catch (ArgumentException)
        {
            var (values, complete) = book.ValuesAmong(source, behind, columns[column], []);
            return new { values = values.Select(v => new { value = v.Value, count = v.Count }), complete };
        }
    }

    /// <summary>A block of a table as text for the clipboard: numbers without their units and commas, so another program takes them as numbers.</summary>
    [JsonRpcMethod("soro/table/copy")]
    public object? TableCopy(JsonElement p)
    {
        // A view and a chart are read only, and what they show can be copied: as a spreadsheet takes it (numbers plain).
        if (Find(p) is { Book: { } shown } && p.TryGetProperty("table", out var named) && named.GetString() is { } name)
        {
            var cells = Variants.Views(shown).FirstOrDefault(v => v.Name == name)?.Plain
                ?? shown.Charts.Where(c => c.Name == name).Select(c => c.Categories.Select((category, i) =>
                    c.Series.Select(s => s.Values[i]?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "").Prepend(category).ToArray()).ToList()).FirstOrDefault();
            if (cells != null)
            {
                var (top, left, bottom, right) = Block(p);
                var text = new System.Text.StringBuilder();
                for (int r = Math.Max(top, 0); r <= bottom && r < cells.Count; r++)
                    text.Append(string.Join('\t', cells[r].Skip(Math.Max(left, 0)).Take(right - Math.Max(left, 0) + 1)
                        .Select(v => v.IndexOfAny(['\t', '\n', '\r', '"']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v))).Append("\r\n");
                return new { text = text.ToString() };
            }
        }
        if (TableOf(p) is not var (book, t, _)) return null;
        var (r0, c0, r1, c1) = Block(p);
        var sb = new System.Text.StringBuilder();
        for (int r = Math.Max(r0, 0); r <= r1 && r < t.RowCount; r++)
        {
            for (int c = Math.Max(c0, 0); c <= c1 && c < t.Shown.Count; c++)
            {
                if (c > c0) sb.Append('\t');
                var value = book.Plain(book.GetCell(t, r, t.Shown[c]));
                sb.Append(value.IndexOfAny(['\t', '\n', '\r', '"']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value);
            }
            sb.Append("\r\n");
        }
        return new { text = sb.ToString() };
    }

    // The edits of a change, by the file they are made in.
    // A change of a book's table, for the extension to make. The book's own lines are edits of its text. A CSV file is
    // changed in its own grid (`stores`: the file and the changes, see CsvStore.Table), which is what holds the file in
    // VS Code: there the change shows, is marked as unsaved, undone and saved. Only a CSV file that is open as text and
    // in no grid is changed as text.
    // The version of its grid a change's rows were read in: of the tree the grid handed the book; null when the book read
    // the file from the disk (no grid had it, or it was too large to be handed over).
    int? ReadIn(TableOp op) => op.Of == null ? null : ReadIn(op.File, op.Of);

    int? ReadIn(string file, CsvTree tree) => _stores.Values.FirstOrDefault(s => string.Equals(s.Path, file, StringComparison.OrdinalIgnoreCase)) is { } store
        ? store.VersionOf(tree) : null;

    // Whether a file is open as text, and not in a grid: a change of it is an edit of its text.
    bool AsText(string file) => _sheets.Values.Any(s => string.Equals(s.Path, file, StringComparison.OrdinalIgnoreCase))
        && !_stores.Values.Any(s => string.Equals(s.Path, file, StringComparison.OrdinalIgnoreCase));

    bool TooLargeToHand(string file)
    {
        long size = _stores.Values.FirstOrDefault(s => string.Equals(s.Path, file, StringComparison.OrdinalIgnoreCase))?.Size
            ?? (File.Exists(file) ? new FileInfo(file).Length : 0);
        return size > _large;
    }

    public const string TooLarge = "{0} is too large for the book to read from its grid: a change made here would not show in the preview until the file is saved. Change it in the file's own grid, and save it.";

    object Answer(GridChange change)
    {
        var inGrid = change.Ops.Select(o => o.File).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !AsText(f)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A file the book reads from the disk, not from its grid (too large to be handed over: see OpenTree), would take
        // a change into its grid and not show it here until it is saved: it is changed in its own grid, where it shows.
        if (change.Ok && inGrid.FirstOrDefault(TooLargeToHand) is { } large) return Answer(GridChange.Refuse(string.Format(TooLarge, Path.GetFileName(large))));
        return new
        {
            ok = change.Ok,
            message = change.Message,
            // (Lines taken out: from the start of the first to the start of the one after the last.)
            files = change.Edits.Select(e => (e.File, Edit: new { startLine = e.Line, startCharacter = e.Start, endLine = e.Line, endCharacter = e.End, text = e.Text }))
                .Concat(change.Cuts.Select(c => (c.File, Edit: new { startLine = c.First, startCharacter = 0, endLine = c.Last + 1, endCharacter = 0, text = "" })))
                .Where(e => !inGrid.Contains(e.File))
                .GroupBy(e => e.File, StringComparer.OrdinalIgnoreCase).Select(g => new
                {
                    uri = new Uri(g.Key).AbsoluteUri,
                    edits = g.Select(e => e.Edit).ToArray(),
                }).ToArray(),
            stores = change.Ops.Where(o => inGrid.Contains(o.File)).GroupBy(o => o.File, StringComparer.OrdinalIgnoreCase).Select(g => new
            {
                uri = new Uri(g.Key).AbsoluteUri,
                // (The version of the file's grid the book read the rows in, told by the tree it read: see TableOp.Read.)
                ops = g.Select(o => new { kind = o.Kind, row = o.Row, last = o.Last, read = o.Read ?? ReadIn(o), field = o.Field, value = o.Value, fields = o.Fields }).ToArray(),
            }).ToArray(),
        };
    }

    /// <summary>
    /// The edits that paste the clipboard's text at a cell of a table. Cells of the data are written
    /// to their CSV files; cells of calculated columns are not written but compared with what the
    /// book calculates from the pasted data, and the message says which differ.
    /// </summary>
    [JsonRpcMethod("soro/table/paste")]
    public object? TablePaste(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, doc)) return null;
        int column = p.GetProperty("column").GetInt32();
        if (column < 0 || column >= t.Shown.Count) return null;
        if (!ReferenceEquals(t, book.FindTable(t.Name))) return Answer(GridChange.Refuse(Filtered));
        return Answer(GridEditor.Paste(book, doc.Text, t.Name, p.GetProperty("row").GetInt32(), t.Shown[column].Name,
            p.GetProperty("text").GetString() ?? "", p.GetProperty("rows").GetInt32(), p.GetProperty("columns").GetInt32()));
    }

    /// <summary>
    /// The edit that writes what was typed into one cell of a table in the preview: into the CSV file the cell is kept
    /// in, or the line of the book for a row written there. The table is the one the reader looks at (filtered, sorted).
    /// </summary>
    [JsonRpcMethod("soro/table/set")]
    public object? TableSet(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, doc)) return null;
        int column = p.GetProperty("column").GetInt32();
        if (column < 0 || column >= t.Shown.Count) return null;
        string value = p.GetProperty("value").GetString() ?? "";
        // A row of a file, as the preview showed it (`at`: see TableRows), changed in the file's grid: by that row, not by
        // its place among the rows shown, which the book calculated again may have given another row.
        if (p.TryGetProperty("at", out var at) && at.ValueKind == JsonValueKind.Object && book.FindTable(t.Name) is { } own
            && Path.GetFullPath(at.GetProperty("file").GetString() ?? "") is var file && !AsText(file))
            return Held(GridEditor.SetAt(book, own, file, at.GetProperty("row").GetInt32(),
                at.TryGetProperty("read", out var read) && read.ValueKind == JsonValueKind.Number ? read.GetInt32() : null, t.Shown[column].Name, value));
        return Held(GridEditor.Set(book, PathOf(doc.Uri), doc.Text, t, p.GetProperty("row").GetInt32(), t.Shown[column].Name, value));
        // (What is typed in a table filtered or sorted leaves its rows where they are: see Document.Held.)
        object? Held(GridChange change)
        {
            if (change.Ok) doc.Hold(book, t);
            return Answer(change);
        }
    }

    /// <summary>The edits that add a column to a table, by what was typed over the place for a new one in the preview. See GridEditor.AddColumn.</summary>
    [JsonRpcMethod("soro/table/addColumn")]
    public object? TableAddColumn(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc || book.FindTable(p.GetProperty("table").GetString() ?? "") is not { } t) return null;
        return Answer(GridEditor.AddColumn(book, PathOf(doc.Uri), doc.Text, t, p.GetProperty("text").GetString() ?? ""));
    }

    /// <summary>
    /// What a column of a table is made from its preview: renamed (`rename`, with `text`), given a type (`type`, with
    /// `text`; empty: none), hidden (`hide`), shown again (`show`, `text` its name), deleted (`delete`) or moved one
    /// place (`left`, `right`). See GridEditor.Rename, SetType, Hide, Unhide, DeleteColumn and Move.
    /// </summary>
    [JsonRpcMethod("soro/table/column")]
    public object? TableColumn(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc || book.FindTable(p.GetProperty("table").GetString() ?? "") is not { } t) return null;
        int column = p.GetProperty("column").GetInt32();
        string what = p.GetProperty("what").GetString() ?? "";
        if (what != "show" && (column < 0 || column >= t.Shown.Count)) return null;
        string name = what == "show" ? "" : t.Shown[column].Name, text = p.TryGetProperty("text", out var typed) ? typed.GetString() ?? "" : "", path = PathOf(doc.Uri);
        return Answer(what switch
        {
            "rename" => GridEditor.Rename(book, path, doc.Text, t, name, text),
            "type" => GridEditor.SetType(book, path, doc.Text, t, name, text),
            "hide" => GridEditor.Hide(book, path, doc.Text, t, name),
            "show" => GridEditor.Unhide(book, path, doc.Text, t, text),
            "delete" => GridEditor.DeleteColumn(book, path, doc.Text, t, name),
            "left" => GridEditor.Move(book, path, doc.Text, t, name, -1),
            "right" => GridEditor.Move(book, path, doc.Text, t, name, 1),
            _ => GridChange.Refuse(""),
        });
    }

    /// <summary>
    /// Shows of a table, in its preview, only the rows it marks: `around` rows before and after each (0: the marked
    /// rows alone; left out or null: every row again). Nothing of the book changes.
    /// </summary>
    [JsonRpcMethod("soro/table/marked")]
    public async Task<object?> TableMarked(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc || book.FindTable(p.GetProperty("table").GetString() ?? "") is not { } table) return null;
        doc.Views.TryGetValue(table.Name, out var before);
        int? around = p.TryGetProperty("around", out var a) && a.ValueKind == JsonValueKind.Number ? Math.Clamp(a.GetInt32(), 0, 100_000) : null;
        if (around != null && !book.HasMarks(table)) return new { ok = false, message = $"'{table.Name}' marks no rows: write `mark CONDITION` or `mark at FILE:LINE` under it, or mark a row here (the right button on it)." };
        Look(doc, table, new TableFilter(table.RowCount, before?.Filters ?? [], before?.SortColumn, before?.Descending ?? false, around));
        await Republish(doc);
        var shown = doc.Looked(book, table);
        return new { ok = true, message = around == null ? "" : $"{book.MarkedRows(table).Length:N0} rows are marked; {shown.RowCount:N0} of {table.RowCount:N0} rows are shown", rows = shown.RowCount, total = table.RowCount };
    }

    /// <summary>
    /// The edit of the book that bookmarks a row of a table from its preview, or takes its bookmark away. See
    /// GridEditor.Mark. With `name`: bookmarked with that name (`mark NAME = TABLE["FILE:LINE"]`, GridEditor.MarkNamed).
    /// </summary>
    [JsonRpcMethod("soro/table/mark")]
    public object? TableMark(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, doc) || book.FindTable(t.Name) is not { } named) return null;
        // `whole`: the row is of the table itself, not as the reader looks at it (a row under an opened row of a pivot,
        // which counts the rows of its source so, filtered in its own tab or not).
        bool whole = p.TryGetProperty("whole", out var w) && w.ValueKind == JsonValueKind.True;
        int row = p.GetProperty("row").GetInt32();
        if (p.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
            return Answer(GridEditor.MarkNamed(book, PathOf(doc.Uri), doc.Text, named, whole ? named : t, row, n.GetString() ?? ""));
        return Answer(GridEditor.Mark(book, PathOf(doc.Uri), doc.Text, named, whole ? named : t, row));
    }

    /// <summary>
    /// A row of a CSV file bookmarked from the file's own grid, or its bookmark taken away: `line` as the grid counts it.
    /// The mark is written at the margin of a book that reads the file (`book`: which; left out, the one book that is
    /// open and reads it, or, for a row that is marked, the one that marks it). With several to choose from, they are
    /// answered (`choose`) and nothing is written.
    /// </summary>
    [JsonRpcMethod("soro/store/mark")]
    public object? StoreMark(JsonElement p)
    {
        if (!_stores.TryGetValue(p.GetProperty("uri").GetString() ?? "", out var store)) return null;
        // (The grid says the line of the file; of rows of JSON, the line of the CSV made of them is one more: see StoreRows.)
        int line = p.GetProperty("line").GetInt32() + (store.OfJson ? 1 : 0);
        string? asked = p.TryGetProperty("book", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
        var reading = _documents.Values.Where(d => d.Book is { } book && book.DataFiles.Contains(store.Path, StringComparer.OrdinalIgnoreCase)).ToList();
        if (reading.Count == 0)
            return new { ok = false, message = $"No book that is open reads {Path.GetFileName(store.Path)}: a bookmark is a line of a book. Open its book (or make one: the Σ at the top right), then mark the row." };
        // A row that is marked: of the books that mark it. One that is not: of those that read the file.
        var marking = reading.Where(d => _fileMarks.TryGetValue(d.Uri, out var byFile) && byFile.Any(f => string.Equals(f.Key, store.Path, StringComparison.OrdinalIgnoreCase) && f.Value.ContainsKey(line))).ToList();
        var among = marking.Count > 0 ? marking : reading;
        var doc = asked != null ? among.FirstOrDefault(d => d.Uri == asked) : among.Count == 1 ? among[0] : null;
        if (doc == null)
            return new { ok = true, message = "", choose = among.Select(d => new { uri = d.Uri, name = Path.GetFileName(d.Path) }).ToArray() };
        return Answer(GridEditor.MarkFile(doc.Book!, PathOf(doc.Uri), doc.Text, store.Path, line));
    }

    /// <summary>
    /// The next marked row of a table as it is looked at, after a row (`back`: before it); -1 when there is none.
    /// `named`: of the rows a `mark at` names alone (bookmarked by hand, DESIGN.md §11.71).
    /// </summary>
    [JsonRpcMethod("soro/table/nextMark")]
    public object? TableNextMark(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, _)) return null;
        int from = p.GetProperty("row").GetInt32();
        bool back = p.TryGetProperty("back", out var b) && b.ValueKind == JsonValueKind.True;
        bool named = p.TryGetProperty("named", out var n) && n.ValueKind == JsonValueKind.True;
        // With the marked rows, which of how many the row gone to is, for the preview to say (`3 / 12`); none further
        // that way: the row stays, and the count is said.
        int[] marked = named ? NamedAsLooked(book, t) : MarkedAsLooked(book, t);
        int at = Array.BinarySearch(marked, from);
        int next = at >= 0 ? at + (back ? -1 : 1) : back ? ~at - 1 : ~at;
        // (And of the row gone to, what the status bar says of it: its names, where it is written, the conditions that mark it.)
        if (next < 0 || next >= marked.Length) return new { row = -1, index = 0, count = marked.Length };
        int row = marked[next];
        var (isNamed, by) = book.WhyMarked(t, row);
        return new
        {
            row, index = next + 1, count = marked.Length,
            names = isNamed ? book.MarkNames(t, row) : [], place = book.PlaceName(t, row), by = by.Select(m => m.Condition!.Text).ToArray(),
        };
    }

    // The marked rows as the reader looks at the table, in its order: of the table itself, those found once and kept;
    // through a filter or a sort, each row asked (each is known once asked).
    static int[] MarkedAsLooked(Workbook book, TableData t) => book.FindTable(t.Name) == t ? book.MarkedRows(t)
        : [.. Enumerable.Range(0, t.RowCount).Where(r => book.IsMarked(t, r))];

    // The rows a `mark at` names, as the reader looks at the table, in its order. (Through a filter or a sort: each row
    // asked, which is a look-up, not a condition worked out.)
    static int[] NamedAsLooked(Workbook book, TableData t) => book.FindTable(t.Name) == t ? book.NamedMarkedRows(t)
        : [.. Enumerable.Range(0, t.RowCount).Where(r => book.IsNamed(t, r))];

    /// <summary>
    /// Where the marked rows of a table are, as the reader looks at it, for the preview to draw them beside its scroll
    /// bar: the rows (in order), `count` how many are marked and `total` how many rows there are. Of very many, the first
    /// of each of `most` stretches of the table: a bar a few hundred pixels tall shows no more than that.
    /// </summary>
    [JsonRpcMethod("soro/table/markedRows")]
    public object? TableMarkedRows(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, _)) return null;
        const int most = 1000;
        int[] marked = MarkedAsLooked(book, t);
        // (`named`: those of them a `mark at` names, drawn in their own color. Few, as they are each written by hand.)
        int[] named = NamedAsLooked(book, t);
        if (named.Length > most) named = named[..most];
        // (`names`: of each of those, the names it is bookmarked by, for the line of it to say.)
        var names = named.Select(r => book.MarkNames(t, r)).ToArray();
        if (marked.Length <= most) return new { rows = marked, count = marked.Length, total = t.RowCount, named, names };
        var some = new List<int>(most);
        long last = -1;
        foreach (int r in marked)
        {
            long stretch = (long)r * most / Math.Max(t.RowCount, 1);
            if (stretch != last) { some.Add(r); last = stretch; }
        }
        return new { rows = some, count = marked.Length, total = t.RowCount, named, names };
    }

    /// <summary>The lines taken out for rows of a table deleted in its preview (as the reader looks at it). See GridEditor.DeleteRows.</summary>
    [JsonRpcMethod("soro/table/deleteRows")]
    public object? TableDeleteRows(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, doc)) return null;
        return Answer(GridEditor.DeleteRows(book, PathOf(doc.Uri), doc.Text, t, p.GetProperty("firstRow").GetInt32(), p.GetProperty("lastRow").GetInt32()));
    }

    /// <summary>The edit that adds a table to the book, by its name, and the CSV file to make for it (`create`; null: it is there). See GridEditor.NewTable.</summary>
    [JsonRpcMethod("soro/table/new")]
    public object? TableNew(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc) return null;
        var (change, create) = GridEditor.NewTable(book, PathOf(doc.Uri), doc.Text, p.GetProperty("name").GetString() ?? "");
        var answer = Answer(change);
        return new { ok = change.Ok, message = change.Message, files = ((dynamic)answer).files, create = create == null ? null : new Uri(create).AbsoluteUri };
    }

    /// <summary>The edit of the book's text that gives a table its `stripes` line (`shade` null: takes the line away). See StripesEditor.</summary>
    [JsonRpcMethod("soro/table/stripes")]
    public object? TableStripes(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc) return null;
        var edit = StripesEditor.Set(book, doc.Text, p.GetProperty("table").GetString() ?? "", p.TryGetProperty("shade", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null);
        return new { ok = edit.Ok, message = edit.Message, edits = edit.Ok && edit.EndLine > edit.StartLine || edit.Text.Length > 0 ? new[] { new { startLine = edit.StartLine, endLine = edit.EndLine, text = edit.Text } } : [] };
    }

    /// <summary>
    /// The edit of the book's text that makes a chart of another kind: its `kind` line, written under its first line
    /// when it has none (DESIGN.md §11.96). The chart is named (`chart`), or is the one `line` (from 0) is of: its
    /// first line or a line under it; its kind is given (`kind`), or is `step` kinds on from the one it is, in the order
    /// of the kinds: at the first and at the last it stays (the order has two ends, so that a reader knows where it is).
    /// Lines from `startLine` (from 0) up to `endLine`, not with it, are replaced by `text`.
    /// </summary>
    // The kinds a chart can be: a pie is of one column, without `by` (SR233), and is not offered to one of more. Its own kind
    // stays among them, so a list says what it is.
    static string[] KindsOf(ChartDecl d) => d.Values.Count <= 1 && d.By == null ? ChartDecl.Kinds : [.. ChartDecl.Kinds.Where(k => k != "pie" || k == d.Kind)];

    [JsonRpcMethod("soro/chart/set")]
    public object? ChartSet(JsonElement p)
    {
        if (Find(p) is not { } doc) return null;
        string? name = p.TryGetProperty("chart", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
        string? kind = p.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;
        int at = p.TryGetProperty("line", out var l) && l.ValueKind == JsonValueKind.Number ? l.GetInt32() : -1;
        int step = p.TryGetProperty("step", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
        if (kind != null && !ChartDecl.Kinds.Contains(kind)) return new { ok = false, message = $"'{kind}' is not a kind of chart: one of {string.Join(", ", ChartDecl.Kinds)}", edits = Array.Empty<object>() };
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n');
        static bool Under(string line) => line.Length == 0 || char.IsWhiteSpace(line[0]);
        // The chart's first line: by its name (a book being typed may not be the one that was calculated), or the one
        // the line given is, or stands under.
        var first = new System.Text.RegularExpressions.Regex(@"^chart\s+" + (name == null ? @"\S" : System.Text.RegularExpressions.Regex.Escape(name) + @"(\s|$)"));
        int head = -1;
        if (name != null) head = Array.FindIndex(lines, line => first.IsMatch(line));
        else if (at >= 0 && at < lines.Length)
        {
            head = at;
            while (head > 0 && Under(lines[head])) head--;
            if (!first.IsMatch(lines[head]) || at > head && lines[at].Trim().Length == 0) head = -1;
        }
        if (head < 0) return new { ok = false, message = name == null ? "this line is not of a chart (chart NAME from TABLE, and under it kind bar)" : $"the book has no chart '{name}' to change", edits = Array.Empty<object>() };
        // Its `kind` line, if it has one: bars when it has none.
        int own = -1;
        for (int i = head + 1; i < lines.Length && Under(lines[i]); i++)
            if (System.Text.RegularExpressions.Regex.IsMatch(lines[i], @"^\s+kind(\s|$)")) { own = i; break; }
        string was = own < 0 ? "bar" : lines[own].Trim()[4..].Trim();
        // The kinds it can be: a pie is of one column, without `by` (a pie of two was written, the book refused it, SR233,
        // and the chart was gone from the preview). Stepped past; asked for, said.
        bool several = false;
        for (int i = head + 1; i < lines.Length && Under(lines[i]); i++)
            if (System.Text.RegularExpressions.Regex.Match(lines[i], @"^\s+(y|by)\s+(.*)$") is { Success: true } said)
                several |= said.Groups[1].Value == "by" || said.Groups[2].Value.Split(',', StringSplitOptions.RemoveEmptyEntries).Length > 1;
        var kinds = several ? ChartDecl.Kinds.Where(k => k != "pie" || k == was).ToArray() : ChartDecl.Kinds;
        if (kind != null && !kinds.Contains(kind))
            return new { ok = false, message = "a pie is of one column, a slice for each row: leave one column in `y` and no `by` (`kind stack` draws several as parts of a bar)", edits = Array.Empty<object>() };
        // (A kind that is none, being typed: the first.)
        string to = kind ?? kinds[Math.Clamp(Math.Max(Array.IndexOf(kinds, was), step > 0 ? -1 : 0) + step, 0, kinds.Length - 1)];
        if (was == to) return new { ok = true, message = "", edits = Array.Empty<object>() };
        string indent = own >= 0 ? lines[own][..(lines[own].Length - lines[own].TrimStart().Length)]
            : Enumerable.Range(head + 1, Math.Max(0, lines.Length - head - 1)).TakeWhile(i => Under(lines[i])).Select(i => lines[i]).FirstOrDefault(x => x.Trim().Length > 0) is { } below ? below[..(below.Length - below.TrimStart().Length)] : "  ";
        return new { ok = true, message = "", edits = new object[] { own >= 0
            ? new { startLine = own, endLine = own + 1, text = $"{indent}kind {to}\n" }
            : new { startLine = head + 1, endLine = head + 1, text = $"{indent}kind {to}\n" } } };
    }

    /// <summary>
    /// The edit of the book's text that gives charts other colors or another style (`what`: `colors` or `style`):
    /// the set named (`name`), or the one `step` sets on from the one it is (staying at the first and the last).
    /// `line` (from 0): that `colors` or `style` line itself. `chart`: the chart's own line when it has one, else the
    /// book's; and when the book has none, one is written at its head (after `book`), for all its charts.
    /// </summary>
    [JsonRpcMethod("soro/chart/look")]
    public object? ChartLook(JsonElement p)
    {
        if (Find(p) is not { } doc) return null;
        string what = p.GetProperty("what").GetString() == "style" ? "style" : "colors";
        string? chart = p.TryGetProperty("chart", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
        string? name = p.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
        int at = p.TryGetProperty("line", out var l) && l.ValueKind == JsonValueKind.Number ? l.GetInt32() : -1;
        int step = p.TryGetProperty("step", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
        var names = ChartLooks.Of(what);
        if (name != null && !names.Contains(name)) return new { ok = false, message = $"'{name}' is not one of: {string.Join(", ", names)}", edits = Array.Empty<object>() };
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n');
        var said = new System.Text.RegularExpressions.Regex(@"^(\s*)" + what + @"(\s+)(\p{L}*)(.*)$");
        object Write(int line, string indent, string was, string rest, bool insert = false)
        {
            string to = name ?? names[Math.Clamp(Math.Max(Array.IndexOf(names, was), 0) + step, 0, names.Length - 1)];
            if (!insert && to == was) return new { ok = true, message = "", edits = Array.Empty<object>() };
            return new { ok = true, message = "", edits = new object[] { new { startLine = line, endLine = insert ? line : line + 1, text = $"{indent}{what} {to}{rest}\n" } } };
        }
        if (chart == null)
            return at >= 0 && at < lines.Length && said.Match(lines[at]) is { Success: true } here
                ? Write(at, here.Groups[1].Value, here.Groups[3].Value, here.Groups[4].Value)
                : new { ok = false, message = $"this line is not a `{what}` line", edits = Array.Empty<object>() };
        // The chart's own line, under it.
        int head = Array.FindIndex(lines, line => System.Text.RegularExpressions.Regex.IsMatch(line, @"^chart\s+" + System.Text.RegularExpressions.Regex.Escape(chart) + @"(\s|$)"));
        for (int i = head + 1; head >= 0 && i < lines.Length && (lines[i].Length == 0 || char.IsWhiteSpace(lines[i][0])); i++)
            if (lines[i].Length > 0 && said.Match(lines[i]) is { Success: true } own) return Write(i, own.Groups[1].Value, own.Groups[3].Value, own.Groups[4].Value);
        // The book's, at the margin; and none yet: written at the head of the book.
        for (int i = 0; i < lines.Length; i++)
            if (lines[i].Length > 0 && !char.IsWhiteSpace(lines[i][0]) && said.Match(lines[i]) is { Success: true } whole) return Write(i, "", whole.Groups[3].Value, whole.Groups[4].Value);
        int title = Array.FindIndex(lines, line => line.StartsWith("book ", StringComparison.Ordinal) || line == "book");
        // (After the title, and after what of the look is said there already, so that `colors` and `style` stand together.)
        int put = title + 1;
        while (put > 0 && put < lines.Length && System.Text.RegularExpressions.Regex.IsMatch(lines[put], @"^(colors|style)\s")) put++;
        return Write(put, "", ChartLooks.Standard, "", insert: true);
    }

    /// <summary>
    /// Solves a `solve` of the book (see Solver), and answers with the edits of its text that write the values found:
    /// lines from `startLine` (from 0) up to `endLine`, not with it, replaced by `text`. `report`: what it came to, in words.
    /// </summary>
    [JsonRpcMethod("soro/solve")]
    public object? Solve(JsonElement p)
    {
        if (Find(p) is not { } doc) return null;
        string? name = p.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
        var result = Solver.Solve(doc.Text, doc.Dir, name);
        var was = doc.Text.Replace("\r\n", "\n").Split('\n');
        var now = result.Text?.Split('\n');
        var edits = now == null ? [] : result.Values.Where(v => v.Was != v.Now).Select(v => (object)new { startLine = v.Line - 1, endLine = v.Line, text = now[v.Line - 1] + "\n" }).ToList();
        return new { ok = result.Solved, status = result.Status, message = result.Message, report = Solver.Report(result, written: edits.Count > 0), edits };
    }

    /// <summary>What a pivot of the book is made of, as its lines say it, and the columns it could be made of (see PivotEditor).</summary>
    [JsonRpcMethod("soro/pivot/fields")]
    public async Task<object?> PivotFieldsOf(JsonElement p) =>
        await Asked(p) is { Book: { } book } && PivotEditor.Fields(book, p.GetProperty("table").GetString() ?? "") is { } f
            ? new { source = f.Source, columns = f.Columns.Select(c => new { name = c.Name, number = c.Number }), rows = f.Rows, cols = f.Cols, function = f.Function, column = f.Column, formula = f.Formula, own = f.Own, functions = PivotEditor.Functions }
            : null;

    /// <summary>
    /// The edits of the book's text that make a pivot of other columns: `rows` (names), `across` (a name or null),
    /// and `fn` with `column` for what is calculated (null: as it is written). Lines from `startLine` (from 0) up to
    /// `endLine`, not with it, are replaced by `text`.
    /// </summary>
    [JsonRpcMethod("soro/pivot/set")]
    public object? PivotSet(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc) return null;
        string? Text(string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var rows = p.GetProperty("rows").EnumerateArray().Select(r => r.GetString() ?? "").ToList();
        var edit = PivotEditor.Set(book, doc.Text, p.GetProperty("table").GetString() ?? "", rows, Text("cols"), Text("fn"), Text("column"));
        var all = edit.Also.Append(edit).ToList();
        return new
        {
            ok = edit.Ok,
            message = string.Join(" ", all.Select(e => e.Message).Where(m => m.Length > 0)),
            edits = edit.Ok ? all.Select(e => new { startLine = e.StartLine, endLine = e.EndLine, text = e.Text }) : [],
        };
    }

    // A block of the rows shown is not a block of the table while they are filtered or sorted: it is not written to.
    const string Filtered = "The table is filtered or sorted here: its rows are not side by side as they are shown. Take the filter and the sort off to paste or to empty cells.";

    /// <summary>The edits that empty the cells of the data in a block of a table.</summary>
    [JsonRpcMethod("soro/table/clear")]
    public object? TableClear(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, _)) return null;
        var (r0, c0, r1, c1) = Block(p);
        var columns = t.Shown.Skip(Math.Max(c0, 0)).Take(c1 - Math.Max(c0, 0) + 1).Select(c => c.Name).ToList();
        if (!ReferenceEquals(t, book.FindTable(t.Name))) return Answer(GridChange.Refuse(Filtered));
        return Answer(GridEditor.Clear(book, t.Name, r0, r1, columns));
    }

    /// <summary>
    /// The cell of a book's table that the editor's cursor is in, in a CSV file the table reads
    /// (a line and a character, from 0), for the grid to mark. Row -1 when the table has no row there.
    /// </summary>
    [JsonRpcMethod("soro/table/cellAt")]
    public object? TableCellAt(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, _)) return null;
        var file = Path.GetFullPath(PathOf(p.GetProperty("file").GetString() ?? ""));
        int line = p.GetProperty("line").GetInt32();
        int row = book.RowAtLine(t, file, line), column = -1;
        if (row >= 0)
        {
            // The cursor is in an editor, so the file is open and has its tree; one that is not is read.
            var tree = OpenTree(file) ?? CsvTree.Parse(book.ReadFile(file));
            column = book.ColumnOfField(t, new CsvSheet(tree).CellAt(line, p.GetProperty("character").GetInt32()).Column);
            // Among the columns shown (-1 for one that is not: the row is still marked).
            if (column >= 0) column = t.Shown.ToList().IndexOf(t.Columns[column]);
        }
        return new { table = t.Name, row, column };
    }

    // A column the grid names by its position, or a caller by its name.
    static Column? ColumnOf(TableData? table, JsonElement p)
    {
        var column = p.GetProperty("column");
        if (table == null) return null;
        if (column.ValueKind != JsonValueKind.Number) return table.Find(column.GetString() ?? "");
        int index = column.GetInt32();
        return index >= 0 && index < table.Shown.Count ? table.Shown[index] : null;
    }

    // ---- the editor ----

    /// <summary>
    /// The quick fixes of the findings the editor asks about (the light bulb on a line of the book): each fix of each, as
    /// the book's text now stands. A fix whose text the line no longer says is not offered (DESIGN.md §3.44).
    /// </summary>
    [JsonRpcMethod("textDocument/codeAction")]
    public async Task<object> CodeAction(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString() ?? "";
        if (await Settled(uri) is not { } doc || doc.Book is not { } book) return Array.Empty<object>();
        if (!p.TryGetProperty("context", out var context) || !context.TryGetProperty("diagnostics", out var asked)) return Array.Empty<object>();
        string text;
        lock (doc) text = doc.Text;
        var lines = text.Split('\n');
        var actions = new List<object>();
        foreach (var said in asked.EnumerateArray())
        {
            if (!said.TryGetProperty("code", out var code) || code.ValueKind != JsonValueKind.String) continue;
            int line = said.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32() + 1;
            foreach (var d in Variants.All(book).Where(d => d.Code == code.GetString() && d.Line == line && d.Fixes.Count > 0))
                foreach (var fix in d.Fixes)
                {
                    if (QuickFixes.Locate(lines, d.Line, fix) is not { } places) continue;
                    var edits = places.Select(e => new { range = new { start = new { line = e.Line, character = e.Start }, end = new { line = e.Line, character = e.End } }, newText = e.Text }).ToArray();
                    actions.Add(new
                    {
                        title = fix.Title, kind = "quickfix", diagnostics = new[] { said.Clone() },
                        // (The one fix of a finding is the one to take: Ctrl+. and Enter, or the editor's "fix all".)
                        isPreferred = d.Fixes.Count == 1,
                        // (The book by its path, as a rename names the files it changes.)
                        edit = new { changes = new Dictionary<string, object> { [new Uri(Path.GetFullPath(doc.Path)).AbsoluteUri] = edits } },
                    });
                }
        }
        return actions;
    }

    /// <summary>
    /// The lines shown over the lines of a book: what a table holds (rows and columns; a press shows it in the preview),
    /// what a value and a total came to, whether a check holds, and over `widths` a way to say the columns again.
    /// </summary>
    [JsonRpcMethod("textDocument/codeLens")]
    public async Task<object> CodeLens(JsonElement p)
    {
        if (await Settled(p.GetProperty("textDocument").GetProperty("uri").GetString() ?? "") is not { } doc || doc.Book is not { } book) return Array.Empty<object>();
        var uri = doc.Uri;
        var lenses = new List<object>();
        void Lens(int line, string title, string command = "", params object[] arguments)
        {
            if (line < 1) return;
            var at = new { line = line - 1, character = 0 };
            lenses.Add(new { range = new { start = at, end = at }, command = new { title, command, arguments } });
        }
        static string Count(int n, string one) => $"{n:N0} {one}{(n == 1 ? "" : "s")}";

        foreach (var v in book.Decl.Values)
        {
            var value = book.Values.FirstOrDefault(x => x.Name == v.Name).Value;
            if (value != null) Lens(book.LineOf(v.At), value is ErrorValue e ? $"✗ {e.Code}" : "= " + book.Format(value));
        }
        foreach (var t in book.Tables)
        {
            Lens(book.LineOf(t.Decl.At), $"{Count(t.RowCount, "row")} × {Count(t.Shown.Count, "column")}", "soro.showTable", uri, t.Name);
            // Each `total` line: what its columns come to.
            foreach (var group in t.Decl.TotalAt.Where(l => l.Key != "cell").GroupBy(l => book.LineOf(l.Value)))
            {
                var parts = group.Where(l => t.Totals.ContainsKey(l.Key)).Select(l => $"{l.Key} = {book.Format(t.Totals[l.Key])}").ToList();
                if (parts.Count > 0) Lens(group.Key, string.Join("   ", parts.Take(4)) + (parts.Count > 4 ? "   …" : ""));
            }
            if (t.Decl.Widths != null && t.Decl.SourceFile != null)
            {
                // (The line of `widths`: the first under the table that starts with the word.)
                var lines = doc.Text.Split('\n');
                for (int i = book.LineOf(t.Decl.At); i < lines.Length && (lines[i].Length == 0 || char.IsWhiteSpace(lines[i][0])); i++)
                    if (lines[i].TrimStart().StartsWith("widths ", StringComparison.Ordinal)) { Lens(i + 1, "Choose the columns…", "soro.chooseWidths", uri, i); break; }
            }
        }
        // A chart: what it draws (pressed, its tab is shown), and its kind with how to change it: the keys that turn it
        // to the one before and the one after, and, pressed, a list of the kinds to choose from. (The kinds are not all
        // written over the line: there will be more of them than a line holds. As Kakiwari says its theme.)
        foreach (var d in book.Decl.Charts)
        {
            if (book.Charts.FirstOrDefault(c => c.Name == d.Name) is { } drawn)
                Lens(book.LineOf(d.At), $"{Count(drawn.Categories.Count, "place")} × {drawn.Series.Count:N0} series", "soro.showTable", uri, d.Name);
            Lens(book.LineOf(d.At), $"Kind: {d.Kind} · Ctrl+Shift+↑/↓ to change · choose…", "soro.chooseChartKind", uri, book.LineOf(d.At) - 1,
                KindsOf(d).Select(k => new { name = k, says = ChartKindSays.GetValueOrDefault(k, "") }).ToArray());
        }
        // Over a `colors` and a `style` line (the book's, or a chart's own): the set it says, and how to change it.
        var written = doc.Text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < written.Length; i++)
        {
            var said = System.Text.RegularExpressions.Regex.Match(written[i], @"^\s*(colors|style)\s+(\p{L}+)\s*(//.*)?$");
            if (!said.Success || !ChartLooks.Of(said.Groups[1].Value).Contains(said.Groups[2].Value)) continue;
            string what = said.Groups[1].Value;
            Lens(i + 1, $"{(what == "colors" ? "Colors" : "Style")}: {said.Groups[2].Value} · Ctrl+Shift+↑/↓ to change · choose…", "soro.chooseLook", uri, i, what,
                ChartLooks.Of(what).Select(n => new { name = n, says = ChartLookSays.GetValueOrDefault(n, "") }).ToArray());
        }
        // A scenario: how many values come out otherwise (pressed: the table they are laid out in). A test: whether it
        // passes, and over each thing expected, both its sides.
        if (Variants.Compared(book) is { } compared)
            foreach (var sc in Variants.Scenarios(book))
            {
                int column = 2 + book.Decl.Scenarios.IndexOf(sc.Decl);
                int differ = compared.Rows.Count(r => r[column] != r[1]);
                Lens(book.LineOf(sc.Decl.At), sc.Wrong != null ? "✗ " + sc.Wrong : $"{Count(differ, "value")} come{(differ == 1 ? "s" : "")} out otherwise · show", sc.Wrong != null ? "" : "soro.showTable", uri, Variants.Table);
            }
        foreach (var t in Variants.Tests(book))
        {
            Lens(book.LineOf(t.Decl.At), t.Wrong != null ? "✗ " + t.Wrong : t.Passed ? "✓ passes" : $"✗ fails: {t.Expect.Count(c => !c.Holds):N0} of {t.Expect.Count:N0} not as expected");
            foreach (var c in t.Expect) Lens(book.LineOf(c.Condition.At), (c.Holds ? "✓ " : "✗ ") + c.Says);
        }
        // A solve: how it stands with the values written (its conditions hold or not, what its objective comes to), and
        // the command that solves it: the values found are written into their lines.
        foreach (var s in Solver.States(book))
        {
            Lens(book.LineOf(s.Decl.At), s.Wrong != null ? "✗ " + s.Wrong : (s.Holds ? "✓ the conditions hold" : $"✗ {s.Conditions.Count(c => !c.Holds):N0} of {s.Conditions.Count:N0} conditions not met") + (s.Objective == null ? "" : $" · {s.Decl.Objective} = {s.Objective}"));
            if (s.Wrong == null) Lens(book.LineOf(s.Decl.At), "Solve", "soro.solve", uri, s.Decl.Name);
            foreach (var c in s.Conditions) Lens(book.LineOf(c.Condition.At), (c.Holds ? "✓ " : "✗ ") + c.Says);
        }
        foreach (var c in book.Checks)
            Lens(book.LineOf(c.Decl.At), c.Failed == 0 && c.NotEvaluated == 0
                ? (c.Table == null ? "✓ holds" : $"✓ holds for {Count(c.Rows, "row")}")
                : c.Table == null ? "✗ does not hold" : $"✗ does not hold for {c.Failed + c.NotEvaluated:N0} of {Count(c.Rows, "row")}");
        return lenses;
    }

    [JsonRpcMethod("textDocument/documentSymbol")]
    public async Task<object> DocumentSymbol(JsonElement p)
    {
        if (await Settled(p.GetProperty("textDocument").GetProperty("uri").GetString()!) is not { } doc || doc.Book is not { } book) return Array.Empty<object>();
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n');
        object Symbol(string name, string detail, int kind, int line, IEnumerable<object>? children = null)
        {
            var range = LineRange(lines, line);
            return new { name, detail, kind, range, selectionRange = range, children = children?.ToArray() ?? [] };
        }

        var symbols = new List<(int Line, object Symbol)>();
        foreach (var v in book.Decl.Values) symbols.Add((book.LineOf(v.At), Symbol(v.Name, v.Formula.Text, 14 /* constant */, book.LineOf(v.At))));
        foreach (var t in book.Decl.Tables)
        {
            var columns = t.Cols.Select(c => Symbol(c.Name, c.Formula?.Text ?? c.TypeText ?? "", c.Formula == null ? 8 /* field */ : 12 /* function */, book.LineOf(c.At)));
            var detail = t.IsPivot ? $"pivot from {t.SourceTable}" : t.SourceFile ?? t.SourceTable ?? "";
            symbols.Add((book.LineOf(t.At), Symbol(t.Name, detail, 5 /* class */, book.LineOf(t.At), columns)));
        }
        return symbols.OrderBy(s => s.Line).Select(s => s.Symbol).ToArray();
    }

    /// <summary>
    /// From a name to where it is written: a table, a view, a chart or a value to its line; a column
    /// (`月次.実績`, or a name alone under a table, or under what is made from one) to its `col` or `key` line,
    /// or, of a text read by a pattern, to its name in the pattern (`(?<時刻>…)`: the name itself).
    /// </summary>
    [JsonRpcMethod("textDocument/definition")]
    public async Task<object?> Definition(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString()!;
        if (await Settled(uri) is not { } doc || doc.Book is not { } book) return null;
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n');
        if (NameAt(book, lines, p.GetProperty("position")) is not { Place: var place }) return null;
        return new
        {
            uri,
            range = place.From < 0 ? LineRange(lines, place.Line)
                : new { start = new { line = place.Line - 1, character = place.From }, end = new { line = place.Line - 1, character = place.To } },
        };
    }

    /// <summary>
    /// A name at a place of the book: the word (Line from 0, Start..End), where it is written (Place), and, when it is
    /// a column, the table that has it (Of: the one it is written under, of the tables it is made from).
    /// </summary>
    sealed record Named(int Line, int Start, int End, string Word, Place Place, TableDecl? Of);

    /// <summary>Where a name is gone to: a line (from 1), whole; or, From and To given, the characters From..To of it.</summary>
    readonly record struct Place(int Line, int From = -1, int To = -1);

    static Named? NameAt(Workbook book, string[] lines, JsonElement position)
    {
        int at = position.GetProperty("line").GetInt32(), character = position.GetProperty("character").GetInt32();
        if (at >= lines.Length) return null;
        var text = lines[at];
        static bool Part(char c) => char.IsLetterOrDigit(c) || c == '_';
        int start = Math.Min(character, text.Length), end = start;
        while (start > 0 && Part(text[start - 1])) start--;
        while (end < text.Length && Part(text[end])) end++;
        if (end == start) return null;
        var word = text[start..end];
        // A name with ( after it is a function: it is written nowhere in the book.
        if (end < text.Length && text[end] == '(') return null;
        // `table.column`: the name before the point says whose column it is.
        string? owner = null;
        if (start > 1 && text[start - 1] == '.')
        {
            int from = start - 1;
            while (from > 0 && Part(text[from - 1])) from--;
            if (from < start - 1) owner = text[from..(start - 1)];
        }

        var decl = book.Decl;
        TableDecl? Table(string? name) => name == null ? null : decl.Tables.FirstOrDefault(t => t.Name == name);
        // The line of a table's block (lines from 1) that starts with the word: `key`, `pattern`.
        int? Under(TableDecl t, string word)
        {
            for (int l = book.LineOf(t.At); l < lines.Length && (l == book.LineOf(t.At) || lines[l].Length == 0 || char.IsWhiteSpace(lines[l][0])); l++)
                if (lines[l].TrimStart().StartsWith(word + " ", StringComparison.Ordinal)) return l + 1;
            return null;
        }
        // Where a column of a table is written, and the table it is written under: its name in the pattern the
        // table's text is read by (the name is made there: a `col` line under it gives it a type), its `col` line,
        // or the table's `key` line; of a table made from another (a pivot, `table B from A`), a name it does not
        // write itself is the other's. (`seen`: the tables looked in already, those of the sources of a table made of
        // several too; one looked in again has nothing new to say: a table among its own sources, or two tables each
        // other's, is gone round once.)
        (Place, TableDecl)? Column(TableDecl? t, string name, HashSet<TableDecl>? seen = null)
        {
            seen ??= new(ReferenceEqualityComparer.Instance);
            for (; t != null && seen.Add(t); t = Table(t.SourceTable))
            {
                if (t.Pattern != null && (Under(t, "pattern") ?? Under(t, "format")) is { } written && PatternRows.NameSpans(lines[written - 1], name) is [var span, ..])
                    return (new Place(written, span.From, span.To), t);
                if (t.Cols.FirstOrDefault(c => c.Name == name) is { } col) return (new Place(book.LineOf(col.At)), t);
                if (t.Keys.Contains(name)) return (new Place(Under(t, "key") ?? book.LineOf(t.At)), t);
                // (Of a table made of several, a column each source has by that name: where the first that has it says
                // it; the column is the table's all the same, DESIGN.md §11.97.)
                foreach (var part in t.Parts)
                    if (!part.IsFile && Column(Table(part.Source), name, seen) is ({ } inSource, _)) return (inSource, t);
            }
            return null;
        }
        Named Is((Place Place, TableDecl? Of) found) => new(at, start, end, word, found.Place, found.Of);
        Named? Line(Statement? written) => written == null ? null : Is((new Place(book.LineOf(written)), null));

        if (owner != null) return Column(Table(owner), word) is { } dotted ? Is(dotted) : null;
        // The block the line is in: a table, or a view or a chart of one.
        var tops = decl.Tables.Select(t => (book.LineOf(t.At), Table: (TableDecl?)t))
            .Concat(decl.Views.Select(v => (book.LineOf(v.At), Table(v.Source)))).Concat(decl.Charts.Select(c => (book.LineOf(c.At), Table(c.Source))))
            .Concat(decl.Values.Select(v => (book.LineOf(v.At), (TableDecl?)null))).Concat(decl.Checks.Select(c => (book.LineOf(c.At), (TableDecl?)null)))
            .Where(t => t.Item1 <= at + 1).OrderBy(t => t.Item1).ToList();
        var around = tops.Count > 0 && (text.Length == 0 || char.IsWhiteSpace(text[0]) || tops[^1].Item1 == at + 1) ? tops[^1].Item2 : null;
        bool indented = text.Length > 0 && char.IsWhiteSpace(text[0]);
        // A line of a source under a column of a table made of several (`    studio = 日時`, DESIGN.md §11.97): what
        // its formula names is that source's (a column of the same name the table makes is another); the alias is the
        // source.
        // (`    robot, oidc = 本文 ?? 内容`: each alias is its source; a name of the formula, the first of them that has it.)
        if (indented && around is { Parts.Count: > 0 } && System.Text.RegularExpressions.Regex.Match(text, @"^\s+((?:[\p{L}_][\p{L}\p{Nd}_]*\s*,\s*)*[\p{L}_][\p{L}\p{Nd}_]*)\s*=(?!=)") is { Success: true } sourceLine
            && sourceLine.Groups[1].Value.Split(',').Select(n => n.Trim()).Select(n => around.Parts.FirstOrDefault(pt => pt.Alias == n)).ToList() is var aliased && aliased.All(p => p != null))
        {
            if (start < sourceLine.Length) return aliased.FirstOrDefault(p => p!.Alias == word) is { } part ? Line(part.IsFile ? part.At : Table(part.Source)?.At ?? part.At) : null;
            foreach (var p in aliased)
                if (!p!.IsFile && Column(Table(p.Source), word) is { } theirs) return Is(theirs);
        }
        if (indented && Column(around, word) is { } under) return Is(under);
        if (Line(Table(word)?.At ?? decl.Views.FirstOrDefault(v => v.Name == word)?.At ?? decl.Charts.FirstOrDefault(c => c.Name == word)?.At
                ?? decl.Values.FirstOrDefault(v => v.Name == word)?.At) is { } named) return named;
        if (Column(around, word) is { } near) return Is(near);
        // A column's name alone, outside a table: when one table only has it, that one's.
        return decl.Tables.Select(t => Column(t, word)).OfType<(Place, TableDecl)>().DistinctBy(c => c.Item1).ToList() is [var only] ? Is(only) : null;
    }

    /// <summary>
    /// Whether the name at a place can be renamed (F2): a column of a table, its word answered. Else an error that says
    /// why not, shown by the editor.
    /// </summary>
    [JsonRpcMethod("textDocument/prepareRename")]
    public async Task<object?> PrepareRename(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString()!;
        if (await Settled(uri) is not { } doc || doc.Book is not { } book) return null;
        var named = NameAt(book, doc.Text.Replace("\r\n", "\n").Split('\n'), p.GetProperty("position"));
        if (named is not { Of: not null })
            throw new LocalRpcException(named == null ? "Only the name of a column can be renamed here." : $"'{named.Word}' is not a column: only the name of a column can be renamed here.") { ErrorCode = -32803 };
        return new { range = new { start = new { line = named.Line, character = named.Start }, end = new { line = named.Line, character = named.End } }, placeholder = named.Word };
    }

    /// <summary>
    /// A column renamed from the book (F2), as from the preview (GridEditor.Rename): the edits of the book and of the
    /// first line of its CSV file. As LSP has it: one WorkspaceEdit, refused when the file is changed in its own grid
    /// (the extension asks `soro/rename` instead, which says those too).
    /// </summary>
    [JsonRpcMethod("textDocument/rename")]
    public async Task<object?> Rename(JsonElement p)
    {
        if (await Renamed(p) is not { } change) return null;
        if (!change.Ok) throw new LocalRpcException(change.Message.Length > 0 ? change.Message : "Nothing is renamed.") { ErrorCode = -32803 };
        // (A file open as a text, or not open, is changed by the edit; one held in its own grid is not: there it is the
        // grid's, and is changed there, as `soro/rename` says.)
        if (change.Ops.FirstOrDefault(o => _stores.Values.Any(s => string.Equals(s.Path, o.File, StringComparison.OrdinalIgnoreCase))) is { } held)
            throw new LocalRpcException($"{Path.GetFileName(held.File)} is open in its own grid: rename the column from the book's preview.") { ErrorCode = -32803 };
        return new
        {
            changes = change.Edits.GroupBy(e => e.File, StringComparer.OrdinalIgnoreCase).ToDictionary(g => new Uri(g.Key).AbsoluteUri,
                g => g.Select(e => new { range = new { start = new { line = e.Line, character = e.Start }, end = new { line = e.Line, character = e.End } }, newText = e.Text }).ToArray()),
        };
    }

    /// <summary>The rename of `textDocument/rename`, answered as a change of the preview is (files, stores: see Answer).</summary>
    [JsonRpcMethod("soro/rename")]
    public async Task<object?> RenameColumn(JsonElement p) => await Renamed(p) is { } change ? Answer(change) : null;

    async Task<GridChange?> Renamed(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString()!;
        if (await Settled(uri) is not { } doc || doc.Book is not { } book) return null;
        var named = NameAt(book, doc.Text.Replace("\r\n", "\n").Split('\n'), p.GetProperty("position"));
        if (named is not { Of: { } of } || book.FindTable(of.Name) is not { } table) return GridChange.Refuse("Only the name of a column can be renamed here.");
        return GridEditor.Rename(book, PathOf(doc.Uri), doc.Text, table, named.Word, p.GetProperty("newName").GetString() ?? "");
    }

    // The words a line under each kind of block starts with, each with what it is for (shown beside it in the list).
    static readonly (string Word, string For)[] TableWords =
    [
        ("col", "a column: its type (col 金額 : 円) or a formula (col 粗利 = 売上 - 原価)"), ("key", "the columns that name a row"),
        ("check", "what must hold for every row"), ("warn", "what should hold for every row: a warning when it does not"), ("total", "columns to add up in a row at the bottom"),
        ("show", "the columns shown, in this order"), ("hide", "columns not shown"),
        ("where", "of a table made from another: only the rows this holds for"), ("sort", "of a table made from another: the order of the rows"),
        ("join", "of a table made from another: each row beside the rows of TABLE that go with it (join 顧客 on 顧客ID); a row that has none is left out"),
        ("left join", "as join, and a row that has none is kept, with the joined columns empty"),
        ("full join", "as left join, and the rows of TABLE that no row took are added"),
        ("stripes", "the shade of every other row: gray, blue, green, orange, violet or off"),
        ("readonly", "the cells of the table are not changed from the preview of the book"),
        ("mark", "rows that are bookmarked: by a condition (mark 内容 has \"timeout\"), or by a key (mark at \"設計\"); the preview shows them alone or with the rows about them"),
        ("top", "of a table made from another: only the first so many rows, after sort (top 20)"),
        ("mask", "kept out of what is shown (report, answers, preview): mask secrets (what looks like a token or a password in any cell), or mask COLUMN (that column whole)"),
        ("lines", "of a table from a text file read by a pattern: only the lines this finds are read, the others are left out first (lines \"^\\d{2}:\\d{2}:\\d{2}\")"),
        ("rest", "of a table from a text file read by a pattern: the column the lines under a row go into (a stack trace, a message on the line after its time), not its last group (rest 本文)"),
        ("zone", "the zone of the table's times that are written without one (zone +09:00): they are then not said to be of another zone than those written with it"),
        ("day", "of a table from a text file read by a format: the day of its times of a day ({時刻:time}), day fileDate() (the day the name of the file says; a time an hour or more earlier than the one before is of the next day) or day 2026-12-01"),
        ("format", "of a table from a text file (a log written as text): each line as it is written, its columns in braces (format \"{時刻:datetime} => [{重さ}] {内容}\"; types datetime, date, time, int, number, word, text; a space is any blanks; the last column runs to the end of the line)"),
        ("pattern", "of a table from a text file (a log written as text): the regular expression each line is read by, its named groups the columns (pattern \"^(?<時刻>\\S+ \\S+) \\[(?<重さ>\\w+)\\] (?<内容>.*)$\")"),
        ("widths", "of a table from a file of columns at fixed places: how wide each column is (widths 8, 12, 20; a kanji takes two places)"),
        ("names", "of a table from a file whose first line is not the names of its columns: the names (names id, name, amount); the first line is then a row"),
        ("note", "what the table is"),
    ];
    static readonly (string Word, string For)[] PivotWords =
    [
        ("rows", "the columns whose values make the rows"), ("across", "the column whose values become columns"),
        ("cell", "what is calculated where a row and a column meet"), ("col", "a column calculated for each row (col 計 = sum(金額))"),
        ("total", "columns to add up in a row at the bottom"), ("where", "only the rows of the table this holds for"),
        ("sort", "the order its rows are listed in (sort n desc); it is then shown flat, not as an outline"), ("top", "only the first so many rows are listed, after sort (top 20)"),
        ("mask", "kept out of what is shown: mask secrets, or mask COLUMN"),
        ("check", "what must hold for every row"), ("warn", "what should hold for every row: a warning when it does not"), ("show", "the columns shown, in this order"), ("hide", "columns not shown"), ("note", "what the pivot is"),
    ];
    static readonly (string Word, string For)[] ViewWords = [("across", "the key column whose values go across"), ("show", "the columns under each of them"),
        ("stripes", "the shade of every other row: gray, blue, green, orange, violet or off"), ("note", "what the view is")];
    static readonly Dictionary<string, string> ChartKindSays = new()
    {
        ["bar"] = "bars, side by side: to compare numbers",
        ["barh"] = "bars lying, the names down the left: to compare numbers of things with long names, or of many",
        ["stack"] = "bars, one on another: the parts of each whole, and the wholes",
        ["line"] = "a line: how a number goes along days or months",
        ["area"] = "a line with what is under it filled: how much, along days or months",
        ["pie"] = "a pie: the parts of one whole (one column, a slice for each row)",
    };
    static readonly (string Word, string For)[] SolveWords =
    [
        ("vary", "the values that may be changed: numbers written in the book (value NAME = 10)"),
        ("maximize", "what is to be as large as it can be: a formula"), ("minimize", "what is to be as small as it can be: a formula"),
        ("subject to", "the conditions, one a line under it: A <= B, A >= B, A = B"),
    ];
    static readonly Dictionary<string, string> ChartLookSays = new()
    {
        ["standard"] = "as it comes: Soro's own, on the ground of the editor",
        ["paper"] = "warm light: red, blue, green, yellow, orange", ["field"] = "cool light: green, blue, orange, red, yellow",
        ["classic"] = "neutral light: blue, orange, green, red, yellow", ["calm"] = "soft light: blue, orange, green, red, teal",
        ["vivid"] = "white, saturated: blue, orange, green, red, yellow", ["ocean"] = "cool light, sea and sand: blue, teal, yellow, orange, red",
        ["slate"] = "quiet light, business: blue, teal, orange, green, red", ["dusk"] = "warm light, evening: pink, orange, yellow, blue, red",
        ["sakura"] = "pale light, pastel: pink, blue, green, yellow, purple", ["ember"] = "dark, warm: orange, yellow, red, blue, green",
        ["night"] = "dark, cool: blue, orange, green, red, yellow", ["ink"] = "dark: orange, blue, green, red, yellow",
        ["soft"] = "round and thick: round bars, a smooth line, no lines across, a pie with a hole",
        ["sharp"] = "square: square bars, square marks on a line",
        ["fine"] = "thin and bare: thin bars, a thin line, no lines across",
    };
    static readonly (string Word, string For)[] ChartWords = [("kind", "what is drawn: bar, barh, stack, line, area or pie (bars when it says none)"), ("x", "what it is drawn along: the column whose values stand along the bottom (left out: what the key says a row is)"), ("y", "the numbers it draws: one column or several"), ("by", "a series for each value of this column"),
        ("colors", "the colors of this chart, when not the book's"), ("style", "the shapes of this chart, when not the book's"), ("note", "what the chart is")];
    static readonly (string Word, string For)[] TopWords =
    [
        ("table", "table NAME from FILE.csv, or from another table"), ("pivot", "pivot NAME from TABLE"), ("view", "view NAME from TABLE"),
        ("chart", "chart NAME from TABLE, and under it kind bar (or line, pie…) and y COLUMN"), ("value", "value NAME = FORMULA"), ("check", "what must hold"), ("warn", "what should hold: a warning when it does not"), ("book", "the title of the book"),
        ("page", "page NAME: a tab of text alone, written under it between ```md and ```"),
        ("solve", "solve NAME: values to be found, so that conditions hold and something is as large or as small as it can be"),
        ("scenario", "scenario NAME: the book as it would be with other values (VALUE = NUMBER under it); the scenarios are laid out side by side"),
        ("test", "test WORDS: what the book must come to with given values (`given` and `expect` under it)"),
        ("colors", "colors NAME: what the charts of the book are drawn in (standard, or a set of Kakiwari's: paper, ocean, night…)"),
        ("style", "style NAME: the shapes the charts of the book are drawn with (standard, soft, sharp, fine)"),
        ("readonly", "no table of the book is changed from its preview (under a table: that one)"),
        ("folder", "folder \"C:/logs\": the folder the files a table names (from …) are found in, when their path is not whole"),
        ("zone", "zone +09:00: the zone of the book's times that are written without one (each table may say its own)"),
        ("mark", "mark at FILE:LINE: rows of files that are bookmarked, in every table that reads them (a mark by a condition stands under its table)"),
    ];
    // What a formula calls: each with what it is given, and what it gives.
    static readonly (string Name, string For)[] Scalars =
    [
        ("if", "if(condition, then, else): more ways, a condition and its value each, the last what is left: if(c1, a, c2, b, else)"), ("round", "round(number, digits)"), ("abs", "abs(number): without its sign"),
        ("text", "text(value) or text(value, \"format\"): as a text (text(時刻, \"yyyy-MM-dd HH\"))"), ("number", "number(text): the number a text writes (\"1,200\" → 1200)"),
        ("timespan", "timespan(text): the length of time a text writes (\"4100ms\", \"2.5s\", \"0:01:30\")"),
        ("date", "date(text) or date(text, \"format\"): the date a text writes (date(日付, \"dd/MM/yyyy\"))"),
        ("datetime", "datetime(text) or datetime(text, \"format\"): the time a text writes (datetime(when, \"dd/MM/yyyy HH:mm:ss\"))"),
        ("len", "len(text): how many letters"), ("trim", "trim(text): without blanks at its ends"),
        ("lower", "lower(text): in small letters"), ("upper", "upper(text): in capital letters"),
        ("left", "left(text, count): its first letters"), ("right", "right(text, count): its last letters"), ("mid", "mid(text, from, count): letters from the from-th (from 1)"),
        ("replace", "replace(text, old, new): every old put as new"),
        ("match", "match(text, \"pattern\"): what a regular expression finds; with a group, what the group holds (match(内容, \"code=(\\d+)\"))"),
        ("shape", "shape(text): the text with each run of digits 9, each GUID <guid>, a number in hex <hex> and what a URL asks ?…, so lines that differ only by an id, a time or a count come to one (by shape(内容)); shape(text, \"pattern\"): what the pattern finds is kept as it is"),
        ("level", "level(text): a level of a log, however it is written, as one of Trace, Debug, Info, Warn, Error, Fatal (INF, Information and I are Info); another text as it is"),
        ("exception", "exception(text): the first exception a text names, with what it says (System.TimeoutException: Connect timed out); empty when it names none"),
        ("firstLine", "firstLine(text): the first line of a text that is not empty"),
        ("body", "body(text): the lines of a text after its first that is not empty (the stack trace under an error)"),
    ];
    // What a row is read from: in a formula of a table that reads files. (Offered after what is used more.)
    static readonly (string Name, string For)[] Places =
    [
        ("file", "file(): the name of the file the row is read from (web.log)"), ("stem", "stem(): that name without its ending (web)"),
        ("ext", "ext(): the ending of the file's name (log)"), ("path", "path(): the whole path of the file"),
        ("folder", "folder(): the name of the folder the file is in; folder(2): of the folder that one is in"),
        ("folderPath", "folderPath(): the path of the folder the file is in; folderPath(2): one folder up"),
        ("asof", "asof(): when the files the book reads were last written, the last of them: what its numbers are as of ({{ asof() }})"),
        ("first", "first(TABLE where CONDITION): the first row of a table, in its order, that the condition holds for; a column after a point, or .at, where it is written: first(全体 where 内容 has \"timeout\").時刻"),
        ("last", "last(TABLE where CONDITION): the last row of a table, in its order, that the condition holds for: last(全体 where 重さ = \"Error\").at"),
        ("fileDate", "fileDate(): the day the name of the file says (2025-11-30_Orch1.log), or the name of a folder it is in; datetime(fileDate(), 時刻) a time of day on it"),
        ("line", "line(): the line of the file the row is written on"),
        ("source", "source(): the name of the source the row is of, in a table of several (from web.log as web, db.csv as db)"),
    ];
    // What is called with nothing in its brackets, ever; and what may be called with nothing or with something (folder(),
    // folder(2); count(), count(column)).
    static readonly HashSet<string> NoArguments = ["file", "stem", "ext", "path", "fileDate", "line", "source", "asof"];
    static readonly HashSet<string> MayHaveArguments = ["folder", "folderPath", "count"];
    static readonly (string Name, string For)[] Aggregates =
    [
        ("sum", "sum(column): added up"), ("count", "count(column): how many hold a value; count(): how many rows"), ("avg", "avg(column): the average"),
        ("max", "max(column): the largest"), ("min", "min(column): the smallest"), ("median", "median(column): the middle one"),
        ("product", "product(column): multiplied together"), ("countn", "countn(column): how many are numbers"), ("countDistinct", "countDistinct(column): how many different values (on how many days: countDistinct(日))"),
        ("stdev", "stdev(column): the deviation of a sample"), ("stdevp", "stdevp(column): the deviation of all there is"),
        ("var", "var(column): the variance of a sample"), ("varp", "varp(column): the variance of all there is"),
        ("cumsum", "cumsum(column): added up down to this row"), ("prev", "prev(column): the row before (prev(時刻 by スレッド): of the same thread)"),
        ("next", "next(column): the row after (the time until the next line: (next(時刻) ?? 時刻) - 時刻)"),
        ("percentile", "percentile(column, 95%): the value 95% of them are at or under (p95 of a latency)"),
    ];

    // The words after which the names of columns come: when one is chosen from the list, the list of columns opens.
    static readonly HashSet<string> TakeColumns = ["col", "key", "total", "show", "hide", "sort", "rows", "across", "by", "x", "y"];

    /// <summary>
    /// What can be written at the cursor: at the start of a line, the words a line starts with there; after a
    /// word that takes columns (`col `, `show a, `), the columns of the table; after `from `, the tables and the files.
    /// </summary>
    /// <summary>
    /// What can be written at the cursor, **in the order of the alphabet** (2026-12-07, the user: a few letters typed
    /// bring what is wanted, and a list in one order is found in). The groups it is made of below (columns, then what
    /// is called, …) say what is offered; the order is by the names alone.
    /// </summary>
    [JsonRpcMethod("textDocument/completion")]
    public async Task<object?> Completion(JsonElement p)
    {
        if (await Offered(p) is not { } offered) return null;
        var items = System.Text.Json.JsonSerializer.SerializeToNode(offered);
        if (items is System.Text.Json.Nodes.JsonArray list)
            foreach (var item in list)
                if (item is System.Text.Json.Nodes.JsonObject one && one["label"]?.GetValue<string>() is { } label)
                {
                    // (`data`: the place it has among what is offered here by what it is: columns, then what is called…
                    // Nothing shows by it; the tests read which groups are offered, and in what order they were thought of.)
                    one["data"] = one["sortText"]?.GetValue<string>() ?? "";
                    one["sortText"] = label.ToLowerInvariant();
                }
        return items;
    }

    async Task<object?> Offered(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString()!;
        if (await Settled(uri) is not { } doc) return null;
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n');
        int at = p.GetProperty("position").GetProperty("line").GetInt32(), character = p.GetProperty("position").GetProperty("character").GetInt32();
        if (at >= lines.Length) return null;
        var before = lines[at][..Math.Min(character, lines[at].Length)];
        var book = doc.Book;
        // In a text (between ```md and ```), nothing is the book: nothing is offered. But for what a text quotes of the book
        // (`{{ … }}`): there a value, a table and what a formula calls are written, as after `value NAME =`.
        bool quoting = false;
        if (InText(lines, at))
        {
            int open = before.LastIndexOf("{{", StringComparison.Ordinal);
            if (open < 0 || before.IndexOf("}}", open, StringComparison.Ordinal) >= 0) return null;
            var asked = before[(open + 2)..].TrimStart();
            // `{{ TABLE show ` the columns of that table; `{{ TABLE where ` what a condition on its rows is made of.
            var of = System.Text.RegularExpressions.Regex.Match(asked, @"^([\p{L}_][\p{L}\p{N}_]*)\s+show\s+(.*)$");
            if (of.Success && book?.FindTable(of.Groups[1].Value) is { } quoted && !of.Groups[2].Value.Contains(" where "))
            {
                var said = of.Groups[2].Value.Split(',');
                if (!said[^1].Trim().All(Lexer.IsNameChar)) return null;
                var taken = said.SkipLast(1).Select(n => n.Trim()).ToHashSet();
                return quoted.Columns.Where(c => Lexer.IsName(c.Name) && !taken.Contains(c.Name)).Select((c, i) => (object)new { label = c.Name, kind = 5, sortText = $"{i:D4}", insertText = c.Name }).ToList();
            }
            // (The rest is read as a formula written at the margin.)
            before = "value _ = " + asked;
            quoting = true;
        }
        // After `//`, the line is a note to the reader: nothing of the book is written there.
        if (!quoting)
        {
            bool inQuotes = false;
            for (int i = 0; i + 1 < before.Length; i++)
            {
                if (before[i] == '"') inQuotes = !inQuotes;
                else if (!inQuotes && before[i] == '/' && before[i + 1] == '/') return null;
            }
        }

        // The block the line is in: the line before it that starts at the margin.
        int head = at;
        while (head >= 0 && (head == at || lines[head].Length == 0 || char.IsWhiteSpace(lines[head][0]) || lines[head].StartsWith("//", StringComparison.Ordinal))) head--;
        var block = head < 0 ? [] : lines[head].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string kind = block.Length > 0 ? block[0] : "", name = block.Length > 1 ? block[1] : "";
        // Under a scenario, and under a test's `given`: the values of the book, each to be given a number; after its `=`,
        // and under a test's `expect`, what a formula at the margin is made of.
        if (kind is "scenario" or "test" && before.Length > 0 && char.IsWhiteSpace(before[0]))
        {
            string under = before.TrimStart();
            int depth = before.Length - under.Length;
            string part = "given";
            if (kind == "test")
            {
                part = "";
                for (int i = at - 1; i > head && part.Length == 0; i--)
                    if (lines[i].TrimStart() is var above && (above == "given" || above == "expect" || above.StartsWith("given ", StringComparison.Ordinal) || above.StartsWith("expect ", StringComparison.Ordinal)))
                        part = above.StartsWith("given", StringComparison.Ordinal) ? "given" : "expect";
                if (depth <= 2) part = "";
            }
            // (And the tables that can be given rows: those that read a CSV file or are written in the book. After
            // `TABLE show `, the columns its rows are given by.)
            if (part == "given" && under.All(Lexer.IsNameChar))
                return (book?.Decl.Values ?? []).Select((v, i) => (object)new { label = v.Name, kind = 21, detail = v.Formula.Text.Trim(), sortText = $"{i:D4}", insertText = v.Name + " = " })
                    .Concat((book?.Tables ?? []).Where(t => !t.Decl.IsPivot && t.Decl.SourceTable == null).Select((t, i) => (object)new { label = t.Name + " show", kind = 7, detail = "rows of this table, one a line under it: - a, b", sortText = $"{500 + i:D4}", insertText = t.Name + " show " })).ToList();
            var rowsOf = System.Text.RegularExpressions.Regex.Match(under, @"^([\p{L}_][\p{L}\p{N}_]*)\s+show\s+(.*)$");
            if (part == "given" && rowsOf.Success && !under.Contains('=') && book?.FindTable(rowsOf.Groups[1].Value) is { } givenTable)
            {
                var listedColumns = rowsOf.Groups[2].Value.Split(',');
                if (!listedColumns[^1].Trim().All(Lexer.IsNameChar)) return null;
                var taken = listedColumns.SkipLast(1).Select(n => n.Trim()).ToHashSet();
                return givenTable.Columns.Where(c => c.Kind == ColumnKind.Data && Lexer.IsName(c.Name) && !taken.Contains(c.Name)).Select((c, i) => (object)new { label = c.Name, kind = 5, sortText = $"{i:D4}", insertText = c.Name }).ToList();
            }
            if (part == "given" && under.StartsWith('-')) return null;
            if (part == "given" && under.Contains('=')) before = "value _ = " + under[(under.IndexOf('=') + 1)..];
            else if (part == "expect") before = "value _ = " + under;
        }
        // Under a solve: after `vary `, the values that are numbers written in the book; in what is made large or small and
        // in a condition, what a formula at the margin is made of (it is asked of the book, as a `value` line is).
        if (kind == "solve" && before.Length > 0 && char.IsWhiteSpace(before[0]))
        {
            string under = before.TrimStart();
            int depth = before.Length - under.Length;
            var varying = System.Text.RegularExpressions.Regex.Match(under, @"^vary\s+(.*)$");
            if (varying.Success && depth <= 2)
            {
                var said = varying.Groups[1].Value.Split(',');
                if (!said[^1].Trim().All(Lexer.IsNameChar)) return null;
                var taken = said.SkipLast(1).Select(n => n.Trim()).ToHashSet();
                return (book?.Decl.Values ?? []).Where(v => !taken.Contains(v.Name) && (v.Formula.Root is NumberLit || v.Formula.Root is UnaryExpr { Operand: NumberLit }))
                    .Select((v, i) => (object)new { label = v.Name, kind = 21, detail = v.Formula.Text.Trim(), sortText = $"{i:D4}", insertText = v.Name }).ToList();
            }
            var formula = System.Text.RegularExpressions.Regex.Match(under, @"^(?:maximize|minimize|subject\s+to)\s+(.*)$");
            if (formula.Success) before = "value _ = " + formula.Groups[1].Value;
            else if (depth > 2) before = "value _ = " + under;
        }
        var table = book?.FindTable(name);
        TableData? Source() => kind switch
        {
            "pivot" => table?.Decl.SourceTable is { } s ? book!.FindTable(s) : null,
            "view" or "chart" => block.Length > 3 ? book?.FindTable(block[3]) : null,
            _ => table,
        };

        // (`place`: ' ' puts an item before the others of the list, '~' after them; a pattern is a line to fill in, its name chosen first.)
        static object Item(string label, int itemKind, string? detail = null, string? insert = null, bool again = false, int order = 0, char? place = null, bool pattern = false, string? filter = null) => new
        {
            label, kind = itemKind, detail, insertText = insert ?? label, insertTextFormat = pattern ? 2 : 1, filterText = filter, sortText = $"{place}{order:D4}",
            // A word that takes columns: once it is in, the list of the columns is asked for.
            command = again ? new { title = "", command = "editor.action.triggerSuggest" } : null,
        };
        IEnumerable<object> Words((string Word, string For)[] words) =>
            words.Select((w, i) => Item(w.Word, 14 /* keyword */, w.For, w.Word + " ", TakeColumns.Contains(w.Word) || w.Word is "stripes", i));
        // The first value a column holds (of its first rows): what it is like, shown beside its name.
        Value? Sample(TableData? of, Column c)
        {
            if (of == null || book == null) return null;
            try { return Enumerable.Range(0, Math.Min(of.RowCount, 50)).Select(r => book.GetCell(of, r, c)).FirstOrDefault(v => v is NumberValue or TextValue or DateValue or DateTimeValue or SpanValue or MonthValue or BoolValue); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or KeyNotFoundException) { return null; }
        }
        string? About(TableData? of, Column c)
        {
            string? type = c.Type.Kind == TypeKind.Infer ? null : c.Type.ToString();
            if (Sample(of, c) is not { } v) return type;
            var shown = book!.Format(v);
            if (shown.Length > 24) shown = shown[..24] + "…";
            return type == null ? $"e.g. {shown}" : $"{type}, e.g. {shown}";
        }
        IEnumerable<object> Columns(TableData? of, IEnumerable<string> taken, Func<Column, bool>? which = null) =>
            (of?.Columns ?? []).Where(c => !taken.Contains(c.Name) && (Lexer.IsName(c.Name) || c.Alias != null) && which?.Invoke(c) != false).Select((c, i) => Item(c.Name, 5 /* field */, About(of, c), order: i));

        // After the name of a block: `from`.
        if (System.Text.RegularExpressions.Regex.IsMatch(before, @"^(table|pivot|view|chart)\s+[\p{L}_][\p{L}\p{N}_]*\s+\p{L}*$"))
            return new List<object> { Item("from", 14, "what it is made from", "from ", again: true) };

        // After `from `: the tables of the book, and for a table the CSV files beside it.
        var from = System.Text.RegularExpressions.Regex.Match(before, @"^(table|pivot|view|chart)\s+(?<own>\S+)\s+from\s+(\S*)$");
        if (from.Success)
        {
            // (What is typed so far may lead into a folder: `runs/`, `../data/`. The list is of that folder, and what is put in is the name alone.)
            var typedPath = from.Groups[2].Value.Replace('\\', '/');
            string into = typedPath.Contains('/') ? typedPath[..(typedPath.LastIndexOf('/') + 1)] : "";
            // (Any table but the one this line names: the block the line is in is this line itself, not the one before it.)
            var items = into.Length > 0 ? [] : (book?.Tables ?? []).Where(t => t.Name != from.Groups["own"].Value)
                .Select((t, i) => Item(t.Name, 7 /* class */, t.Decl.IsPivot ? "pivot" : "table", order: 100 + i)).ToList();
            if (from.Groups[1].Value == "table")
                try
                {
                    // (From the book's `folder` when it says one: the files of `from` are found there.)
                    var folder = Path.GetFullPath(Path.Combine(book?.FilesDir ?? doc.Dir, into));
                    items.AddRange(Directory.EnumerateFiles(folder).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".csv" or ".tsv" or ".tab" or ".jsonl" or ".ndjson" or ".log" or ".txt" or ".dat" or ".prn").Order().Select((f, i) => Item(Path.GetFileName(f), 17 /* file */, order: i)));
                    // The folders in it, to go into (not the hidden ones), and the one above it, last: a book mostly reads what lies beside it or under it.
                    items.AddRange(Directory.EnumerateDirectories(folder).Select(Path.GetFileName).OfType<string>().Where(d => !d.StartsWith('.') && d is not ("node_modules" or "bin" or "obj")).Order()
                        .Select((d, i) => Item(d + "/", 19 /* folder */, "a folder: the files in it", again: true, order: 300 + i)));
                    if (Directory.GetParent(folder) != null && !typedPath[into.Length..].StartsWith('.')) items.Add(Item("../", 19, "the folder above", again: true, order: 900));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            return items;
        }

        // ---- on a line that joins ----

        var joining = System.Text.RegularExpressions.Regex.Match(before, @"^\s+(?:(?:left|full)\s+)?join\s+(.*)$");
        if (joining.Success && kind == "table")
        {
            var said = joining.Groups[1].Value;
            // The table to join: any table but this one.
            if (!said.Any(char.IsWhiteSpace))
                return (book?.Tables ?? []).Where(t => t.Name != name).Select((t, i) => Item(t.Name, 7 /* class */, t.Decl.IsPivot ? "pivot" : "table", t.Name + " ", again: true, order: i)).ToList();
            var parts = said.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var other = book?.FindTable(parts[0]);
            int onAt = Array.IndexOf(parts, "on");
            // After the table: `on` (what the rows are matched by), or `as` (another name for it, when it is joined twice).
            if (onAt < 0)
                return System.Text.RegularExpressions.Regex.IsMatch(said, @"^\S+(\s+as\s+\S+)?\s+\p{L}*$")
                    ? new List<object> { Item("on", 14, "the columns the rows are matched by: on COLUMN (the same name in both), or on COLUMN = COLUMN_OF_" + parts[0], "on ", again: true, order: 0) }
                        .Concat(parts.Length == 1 || parts.Length == 2 && !said.EndsWith(' ') ? [Item("as", 14, "another name for the joined table: its columns are read as NAME.COLUMN", "as ", order: 1)] : Array.Empty<object>()).ToList()
                    : null;
            // After `on`: a column of the table this one is made from; after `=`, a column of the joined table.
            var last = said[(said.LastIndexOf(" on ", StringComparison.Ordinal) + 4)..].Split(',')[^1];
            if (last.Contains('='))
                return last[(last.IndexOf('=') + 1)..].Trim().All(Lexer.IsNameChar) ? Columns(other, []).ToList() : null;
            if (!last.Trim().All(c => Lexer.IsNameChar(c) || c == '.')) return null;
            var basis = block.Length > 3 ? book?.FindTable(block[3]) : null;
            // (The columns both have come first: joined on by one name, nothing more is written.)
            return (basis?.Columns ?? []).Where(c => Lexer.IsName(c.Name) || c.Alias != null).OrderBy(c => other?.Find(c.Name) == null)
                .Select((c, n) => Item(c.Name, 5 /* field */, About(basis, c), order: n)).ToList();
        }

        // ---- in a formula, and around it ----

        var line = before.TrimStart();
        bool indented = before.Length > 0 && char.IsWhiteSpace(before[0]);
        // `col NAME ` with nothing after: what comes next is `=` (a formula) or `:` (a type). A column the file has gets a
        // type first; a new name can only be a formula. Chosen, it is put in with a blank, and the list after it opens.
        var named = System.Text.RegularExpressions.Regex.Match(line, @"^col\s+([\p{L}_][\p{L}\p{N}_]*)\s+$");
        if (indented && named.Success && kind is "table" or "pivot")
        {
            bool there = kind == "table" && table?.Find(named.Groups[1].Value) is { Kind: not ColumnKind.Computed };
            // (A column the file has cannot be a formula too: only its type is said.)
            var next = new List<object>();
            if (!there) next.Add(Item("=", 24 /* operator */, "a formula: what the column is, calculated for each row", "= ", again: true, order: 0));
            if (kind == "table") next.Add(Item(":", 24, "its type: a unit (円), int, number, date, month, or a table it names a row of", ": ", again: true, order: there ? 0 : 1));
            return next;
        }

        // `value NAME ` with nothing after: `=` comes next.
        if (!indented && System.Text.RegularExpressions.Regex.IsMatch(line, @"^value\s+[\p{L}_][\p{L}\p{N}_]*\s+$"))
            return new List<object> { Item("=", 24 /* operator */, "what the value is: a number with its unit (250円), or a formula", "= ", again: true) };

        // Where a formula is written: after `col NAME =`, `cell`, `check`, `warn`, `where`, and at the margin `value NAME =`, `check` and `warn`.
        var written = System.Text.RegularExpressions.Regex.Match(line, indented
            ? @"^(col)\s+[\p{L}_][\p{L}\p{N}_]*\s*=(.*)$|^(cell|check|warn|where)\s(.*)$"
            : @"^(value)\s+[\p{L}_][\p{L}\p{N}_]*\s*=(.*)$|^(check|warn)\s(.*)$");
        if (written.Success)
        {
            string starts = written.Groups[1].Success ? written.Groups[1].Value : written.Groups[3].Value;
            string text = written.Groups[1].Success ? written.Groups[2].Value : written.Groups[4].Value;
            // After `:` at the end of a column's line: its type.
            if (starts == "col" && System.Text.RegularExpressions.Regex.IsMatch(text, @":\s*[^\s:]*$") || System.Text.RegularExpressions.Regex.IsMatch(line, @"^col\s+[\p{L}_][\p{L}\p{N}_]*\s*:\s*[^\s:=]*$"))
                return Types();
            // `table.`: the columns of that table.
            var dotted = System.Text.RegularExpressions.Regex.Match(text, @"([\p{L}_][\p{L}\p{N}_]*)\.[\p{L}\p{N}_]*$");
            // `NAME.` of a table joined under another name (`join 拠点 as 出発`): that table's columns.
            if (dotted.Success && book?.FindTable(dotted.Groups[1].Value) == null && indented
                && (table?.Decl.Joins ?? Source()?.Decl.Joins ?? []).FirstOrDefault(j => j.Alias == dotted.Groups[1].Value) is { } renamed)
                return Columns(book?.FindTable(renamed.Table), []).ToList();
            if (dotted.Success && book?.FindTable(dotted.Groups[1].Value) == null)
            {
                // `date.`: the parts a date has (its month with the year, its year, its day); of a month, its year.
                var owner = (indented ? table?.Find(dotted.Groups[1].Value) : null) ?? Source()?.Find(dotted.Groups[1].Value);
                var holder = indented && table?.Find(dotted.Groups[1].Value) != null ? table : Source();
                var first = owner == null || holder == null ? null : Enumerable.Range(0, Math.Min(holder.RowCount, 50)).Select(r => book!.GetCell(holder, r, owner)).FirstOrDefault(v => v is not EmptyValue);
                return first switch
                {
                    DateValue => [Item("yearMonth", 10 /* property */, "the date cut at its month: 2027-01 (to group rows by)", order: 0), Item("year", 10, "the year: 2027", order: 1),
                        Item("month", 10, "the month of the year: 1 to 12", order: 2), Item("day", 10, "the day of the month: 15", order: 3)],
                    MonthValue => [Item("year", 10, "the year: 2027", order: 0), Item("month", 10, "the month of the year: 1 to 12", order: 1)],
                    SpanValue => [Item("milliseconds", 10, "all of it in thousandths of a second: 0:00:01.500 is 1500", order: 4), Item("seconds", 10, "all of it in seconds, a number: 1:30:00 is 5400", order: 0), Item("minutes", 10, "all of it in minutes: 1:30:00 is 90", order: 1),
                        Item("hours", 10, "all of it in hours: 1:30:00 is 1.5", order: 2), Item("days", 10, "all of it in days: 36:00:00 is 1.5", order: 3)],
                    DateTimeValue => [Item("date", 10, "its day: 2027-01-31 (to group rows by day)", order: 0), Item("hour", 10, "the hour of the day: 0 to 23", order: 1),
                        Item("minute", 10, "the minute of the hour: 0 to 59", order: 2), Item("second", 10, "the second of the minute: 0 to 59", order: 3),
                        Item("yearMonth", 10, "its day cut at its month: 2027-01", order: 4), Item("year", 10, "the year: 2027", order: 5),
                        Item("month", 10, "the month of the year: 1 to 12", order: 6), Item("day", 10, "the day of the month: 15", order: 7)],
                    _ => (List<object>?)null,
                };
            }
            if (dotted.Success)
            {
                // (Of the table the line is in: not the column the line itself says.)
                var self = starts == "col" && dotted.Groups[1].Value == name ? System.Text.RegularExpressions.Regex.Match(line, @"^col\s+([\p{L}_][\p{L}\p{N}_]*)").Groups[1].Value : "";
                return Columns(book?.FindTable(dotted.Groups[1].Value), [self]).ToList();
            }
            // After a column and `=` or `!=`: the values the column holds, to compare it with (texts in their quotes, months as they are).
            var compared = System.Text.RegularExpressions.Regex.Match(text, @"([\p{L}_][\p{L}\p{N}_]*)\s*!?=\s*(?:(?<quote>"")(?<typed>[^""]*)|[\p{L}\p{N}_]*)$");
            var held = new List<object>();
            if (compared.Success && indented)
            {
                var holder = table?.Find(compared.Groups[1].Value) != null ? table : Source();
                var column = holder?.Find(compared.Groups[1].Value);
                bool quoted = compared.Groups["quote"].Success;
                if (column != null && Sample(holder, column) is TextValue or MonthValue)
                {
                    var distinct = new HashSet<string>();
                    foreach (var v in Enumerable.Range(0, Math.Min(holder!.RowCount, 5000)).Select(r => book!.GetCell(holder, r, column)))
                    {
                        string? said = v switch { TextValue t when !t.S.Contains('"') && t.S.Length <= 60 => t.S, MonthValue when !quoted => book!.Format(v), _ => null };
                        if (said == null || !distinct.Add(said) || distinct.Count > 40) continue;
                        // (Inside the quotes already: the rest of the text, and the quote that closes it.)
                        held.Add(v is MonthValue ? Item(said, 12 /* value */, order: distinct.Count, place: ' ')
                            : quoted ? Item(said, 12, insert: said + "\"", order: distinct.Count, place: ' ')
                            : Item($"\"{said}\"", 12, order: distinct.Count, place: ' ', filter: said));
                    }
                }
                if (quoted) return held;
            }
            // A name is to come: at the start, after a blank, an operator, a bracket or a comma. (Not in the middle of a number: 0円.)
            var partial = System.Text.RegularExpressions.Regex.Match(text, @"(^|[\s(,+\-*/=<>])[\p{L}_][\p{L}\p{N}_]*$|(^|[\s(,+\-*/=<>])$");
            if (!partial.Success) return null;

            // (One that is given nothing is put in whole, with its closing bracket: there is nothing to type between them. One
            // that may be given something or nothing is put in whole too, the cursor between the brackets and the list open
            // there: closed, it is given nothing.)
            IEnumerable<object> Calls((string Name, string For)[] some, int from) =>
                some.Select((f, i) => NoArguments.Contains(f.Name) ? Item(f.Name, 3 /* function */, f.For, f.Name + "()", order: from + i)
                    : MayHaveArguments.Contains(f.Name) ? Item(f.Name, 3 /* function */, f.For, f.Name + "($0)", again: true, order: from + i, pattern: true)
                    : Item(f.Name, 3 /* function */, f.For, f.Name + "(", again: true, order: from + i));
            // (Not the column the line itself says: a column is not calculated from itself.)
            var own = starts == "col" ? System.Text.RegularExpressions.Regex.Match(line, @"^col\s+([\p{L}_][\p{L}\p{N}_]*)").Groups[1].Value : "";
            IEnumerable<object> Named(TableData? of, int from) =>
                (of?.Columns ?? []).Where(c => (Lexer.IsName(c.Name) || c.Alias != null) && c.Name != own).Select((c, i) => Item(c.Name, 5 /* field */, About(of, c), order: from + i));
            // (Not the value the line itself says.)
            var ownValue = starts == "value" ? System.Text.RegularExpressions.Regex.Match(line, @"^value\s+([\p{L}_][\p{L}\p{N}_]*)").Groups[1].Value : "";
            var values = (book?.Decl.Values ?? []).Where(v => v.Name != ownValue).Select((v, i) => Item(v.Name, 21 /* constant */, v.Formula.Text, order: 600 + i));
            // (Every table but the one the line is in; a line at the margin is in none.)
            var tables = (book?.Tables ?? []).Where(t => !indented || t.Name != name).Select((t, i) => Item(t.Name, 7 /* class */, t.Decl.IsPivot ? "pivot" : "table", t.Name + ".", again: true, order: 700 + i));
            var all = new List<object>(held);
            if (indented && kind == "pivot")
            {
                // A pivot's formula is of many rows: what adds them up comes first, then the pivot's own columns (calculated
                // with by name), then those of the table it is made of (to go inside sum(…)).
                all.AddRange(Calls(Aggregates, 0));
                if (starts == "col") all.AddRange(Named(table, 100));
                all.AddRange(Named(Source(), 300));
                all.AddRange(Calls(Scalars, 500));
            }
            else
            {
                // A table's formula is of one row: its columns first, then what is called.
                all.AddRange(Named(indented ? table : null, 0));
                all.AddRange(Calls(Scalars, 300));
                all.AddRange(Calls(Aggregates, 400));
                if (indented) all.AddRange(Calls(Places, 450));
            }
            all.AddRange(values);
            all.AddRange(tables);
            // A name the list has twice (a column of the pivot and of its table) is offered once.
            var seen = new HashSet<string>();
            return all.Where(item => seen.Add((string)item.GetType().GetProperty("label")!.GetValue(item)!)).ToList();
        }
        // After `col NAME :` (no formula): its type.
        if (indented && System.Text.RegularExpressions.Regex.IsMatch(line, @"^col\s+[\p{L}_][\p{L}\p{N}_]*\s*:\s*[^\s:=]*$")) return Types();

        List<object> Types()
        {
            // The types there are, the units the book already uses, and the tables a column can name a row of.
            var units = (book?.Decl.Tables ?? []).SelectMany(t => t.Cols).Select(c => c.TypeText?.Trim()).OfType<string>()
                .Where(u => u.Length > 0 && u is not ("int" or "number" or "text" or "date" or "datetime" or "timespan" or "yearMonth" or "bool" or "%") && book?.FindTable(u) == null).Distinct().ToList();
            // (A unit is any name: 円 is offered in a book that has none yet, to show that one can be written.)
            var types = units.Select((u, i) => Item(u, 11 /* unit */, "a unit this book uses: amounts of it add up, and do not mix with another", order: i))
                .Concat(units.Count == 0 ? [Item("円", 11, "a unit: any name can be one (円, USD, 個, kg). Amounts of it add up, and do not mix with another", order: 0)] : [])
                .Concat(new (string Type, string For)[]
                {
                    ("int", "a whole number: 12"), ("number", "a number, with decimals or not: 12.5"), ("%", "a ratio, shown in percent: 0.25 is 25%"),
                    ("date", "a day: 2027-01-05"), ("datetime", "a day and a time: 2027-01-05 10:24:19"), ("timespan", "a length of time: 1:30:00 (in a formula 90min, 1.5h, 3d, 45s)"), ("yearMonth", "a month of a year: 2027-01"), ("text", "words, as they are"), ("bool", "true or false"),
                }.Select((type, i) => Item(type.Type, 25 /* type */, type.For, order: 100 + i)))
                .Concat((book?.Tables ?? []).Where(t => t.Name != name && !t.Decl.IsPivot).Select((t, i) => Item(t.Name, 7, "a row of this table", order: 200 + i)));
            // A unit is any name, so there is no list of them: a few are shown last, as examples of what can be written (money of
            // several countries, things counted), without those the book uses already.
            var examples = new[] { "円", "USD", "EUR", "個", "人", "時間", "kg" }.Where(u => !units.Contains(u) && !(units.Count == 0 && u == "円") && book?.FindTable(u) == null)
                .Select((u, i) => Item(u, 11, "a unit, for example: any name can be one", order: 300 + i));
            return types.Concat(examples).ToList();
        }

        // A text in Markdown: the fence that opens it, the place for the text, and the fence that closes it.
        object Text() => Item("```md", 15 /* a block to fill in */, "a text in Markdown: what the book, or the table, is about (shown over the tables, or over the table)", Fence(), place: '~', pattern: true);
        // (Begun as a page's is: a heading to write over (under a block, its name), an empty line as Markdown wants one
        // after a heading, and a line that quotes the book: under a table, a column of that table. The editor puts every
        // line as far in as the first, so none is indented here.)
        string Fence()
        {
            bool under = before.Length > 0 && char.IsWhiteSpace(before[0]);
            string title = under && Lexer.IsName(name) ? name : "Title";
            // (Not under a table: its name stands over its text in the preview already.)
            return "```md\n" + (under && kind != "page" ? "" : "# ${1:" + title + "}\n\n") + Quote(under ? table : null) + "$0\n```";
        }
        // A backtick typed at the start of a line (one, two or three): the fence is offered at once, and taken, it stands in
        // place of what was typed (and of the backticks the editor may have put after the cursor to close them).
        if (before.Trim().Length > 0 && before.Trim().All(c => c == '`'))
        {
            int first = before.Length - before.TrimStart().Length, last = character;
            while (last < lines[at].Length && lines[at][last] == '`') last++;
            return new List<object>
            {
                new
                {
                    label = "```md", kind = 15, detail = "a text in Markdown: what the book, or the table, is about (shown over the tables, or over the table)",
                    filterText = "```md", sortText = "0000", insertTextFormat = 2, preselect = true,
                    textEdit = new { range = new { start = new { line = at, character = first }, end = new { line = at, character = last } }, newText = Fence() },
                },
            };
        }
        // At the margin (a word begun there, or nothing yet): the words a block starts with. `page` comes whole: its name
        // to type, and under it the fence its text is written in (a page is nothing else).
        // (Its text comes with a line that quotes the book, so that a reader sees a text can: the sum of the first column
        // of numbers the book has, else its first value, else a sum of two numbers. The formula is chosen, to write over.)
        string Quote(TableData? first = null)
        {
            foreach (var t in (book?.Tables ?? []).OrderBy(t => t != first).ThenBy(t => t.Decl.IsPivot))
                if (Lexer.IsName(t.Name) && t.Columns.FirstOrDefault(c => Lexer.IsName(c.Name) && Sample(t, c) is NumberValue { Percent: false }) is { } c)
                    return $"{c.Name}: {{{{ ${{2:sum({t.Name}.{c.Name})}} }}}}";
            return (book?.Decl.Values ?? []).FirstOrDefault() is { } v ? $"{v.Name}: {{{{ ${{2:{v.Name}}} }}}}" : "{{ ${2:1 + 2} }}";
        }
        // After `colors ` and `style ` (at the margin for the book, under a chart for that chart): the sets there are.
        var look = System.Text.RegularExpressions.Regex.Match(before, @"^\s*(colors|style)\s+\p{L}*$");
        if (look.Success && (!char.IsWhiteSpace(before[0]) || kind == "chart"))
            return ChartLooks.Of(look.Groups[1].Value).Select((n, i) => Item(n, 20 /* an enum member */, ChartLookSays.GetValueOrDefault(n, ""), order: i)).ToList();
        // After `kind ` under a chart: the kinds of chart.
        if (kind == "chart" && System.Text.RegularExpressions.Regex.IsMatch(before, @"^\s+kind\s+\p{L}*$"))
            return (book?.Decl.Charts.FirstOrDefault(c => c.Name == name) is { } chart ? KindsOf(chart) : ChartDecl.Kinds).Select((k, i) => Item(k, 20 /* an enum member */, ChartKindSays.GetValueOrDefault(k, k), order: i)).ToList();
        if (before.Length == 0 || !char.IsWhiteSpace(before[0]))
        {
            string quote = before.All(Lexer.IsNameChar) ? Quote() : "";
            // `chart` comes as a chart worth drawing, each part of it chosen in turn to write over: of the pivot nearest
            // above the line (a chart is of few rows, and a pivot makes few), else of the table nearest above; its first
            // column of numbers, as bars, or as a line when the rows go along days or months.
            string? Drawn()
            {
                if (book == null) return null;
                bool Number(TableData t, Column c) => Lexer.IsName(c.Name) && !t.Keys.Contains(c) && Sample(t, c) is NumberValue;
                var of = book.Tables.Where(t => Lexer.IsName(t.Name) && t.Columns.Any(c => Number(t, c)))
                    .OrderByDescending(t => t.Decl.IsPivot).ThenByDescending(t => book.LineOf(t.Decl.At) <= at + 1).ThenByDescending(t => book.LineOf(t.Decl.At)).FirstOrDefault();
                if (of == null) return null;
                var value = of.Columns.FirstOrDefault(c => Number(of, c) && Sample(of, c) is NumberValue { Percent: false }) ?? of.Columns.First(c => Number(of, c));
                // Along the bottom: what the key says a row is; without a key, the first column that is no number (said
                // with `x` when it is not the one the chart would take by itself, the first).
                var along = of.Keys.FirstOrDefault() ?? of.Columns.FirstOrDefault(c => Lexer.IsName(c.Name) && Sample(of, c) is not (NumberValue or null));
                bool days = along != null && Sample(of, along) is DateValue or MonthValue or DateTimeValue;
                string x = of.Keys.Count == 0 && along != null && along != of.Columns.First(c => c != value) ? $"\n  x ${{4:{along.Name}}}" : "";      // (x stands over y, as it is read)
                return $"chart ${{1:name}} from ${{2:{of.Name}}}\n  kind {(days ? "line" : "bar")}{x}\n  y ${{3:{value.Name}}}$0";
            }
            string? drawn = before.All(Lexer.IsNameChar) ? Drawn() : null;
            return before.All(Lexer.IsNameChar)
                ? Words(TopWords).Select((item, i) => TopWords[i].Word == "page"
                    ? Item("page", 15 /* a block to fill in */, TopWords[i].For, "page ${1:name}\n  ```md\n  # ${1:name}\n\n  " + quote + "$0\n  ```", order: i, pattern: true)
                    // (No table to draw yet: the word, and the kinds to choose from after its stroke.)
                    : TopWords[i].Word == "scenario" ? Item("scenario", 15, TopWords[i].For, "scenario ${1:name}\n  ${2:value} = $0", order: i, pattern: true)
                    : TopWords[i].Word == "test" ? Item("test", 15, TopWords[i].For, "test ${1:what it tests}\n  given\n    ${2:value} = ${3:number}\n  expect\n    ${4:value} = $0", order: i, pattern: true)
                    : TopWords[i].Word == "solve" ? Item("solve", 15, TopWords[i].For, "solve ${1:name}\n  vary ${2:value}\n  maximize ${3:formula}\n  subject to\n    ${4:formula} <= ${5:limit}$0", order: i, pattern: true)
                    : TopWords[i].Word == "chart" ? drawn != null ? Item("chart", 15, TopWords[i].For, drawn, order: i, pattern: true) : Item("chart", 15, TopWords[i].For, "chart ${1:name} from ${2:table}\n  kind bar\n  y $0", order: i, pattern: true)
                    : item).Append(Text()).ToList()
                : null;
        }
        // Under a block, at the start of the line: the words of that kind of block.
        var typed = before.TrimStart();
        // (`left ` and `full `: `join` comes next.)
        if (kind == "table" && System.Text.RegularExpressions.Regex.IsMatch(typed, @"^(left|full)\s+\p{L}*$"))
            return new List<object> { Item("join", 14, "join TABLE on COLUMN", "join ", again: true) };
        if (typed.All(Lexer.IsNameChar))
            return (kind switch { "table" => Words(TableWords), "pivot" => Words(PivotWords), "view" => Words(ViewWords), "chart" => Words(ChartWords), "solve" => Words(SolveWords), "test" => Words([("given", "the values the test is made with, one a line under it: NAME = NUMBER"), ("expect", "what must hold then, one a line under it: A = B")]), "page" => Words([("note", "what the page is")]), _ => (IEnumerable<object>)[] })
                .Concat(kind is "table" or "pivot" or "view" or "chart" or "page" ? [Text()] : []).ToList();

        // After `stripes `: the shades.
        if (kind is "table" or "view" && System.Text.RegularExpressions.Regex.IsMatch(typed, @"^stripes\s+\p{L}*$"))
            return TableDecl.Shades.Select((shade, i) => Item(shade, 16 /* color */, order: i)).ToList();

        // After a word that takes columns: the columns, without those the line has already.
        var takes = System.Text.RegularExpressions.Regex.Match(typed, @"^(\p{L}+)\s+(.*)$");
        if (!takes.Success || !TakeColumns.Contains(takes.Groups[1].Value)) return null;
        string word = takes.Groups[1].Value, rest = takes.Groups[2].Value;
        // After a column to sort by: `desc`, for the other way.
        if (word == "sort" && System.Text.RegularExpressions.Regex.IsMatch(rest.Split(',')[^1], @"^\s*[\p{L}_][\p{L}\p{N}_]*\s+\p{L}*$"))
            return new List<object> { Item("desc", 14, "from the largest down") };
        // `col` names one column, then says its type or its formula: the list is for the name only. The others take a list.
        if (word is "col" or "across" or "by" or "x" ? rest.Any(c => !Lexer.IsNameChar(c)) : rest.Split(',')[^1].Trim().Any(c => !Lexer.IsNameChar(c) && c != '*')) return null;
        var listed = rest.Split(',').SkipLast(1).Select(n => n.Trim().Split(' ')[0]).ToHashSet();
        // After `show` and `hide`: nor those another `show` or `hide` line of the block names (a block may have several,
        // and a column both shown and hidden is said twice over, once against itself).
        if (word is "show" or "hide")
            for (int other = head + 1; other < lines.Length && (lines[other].Length == 0 || char.IsWhiteSpace(lines[other][0]) || lines[other].StartsWith("//", StringComparison.Ordinal)); other++)
                if (other != at && System.Text.RegularExpressions.Regex.Match(lines[other], @"^\s+(?:show|hide)\s+(.*)$") is { Success: true } said)
                    listed.UnionWith(said.Groups[1].Value.Split("//")[0].Split(',').Select(n => n.Trim()).Where(n => n.Length > 0));
        var source = Source();
        IEnumerable<object> Sums(TableData? of)
        {
            int i = 0;
            foreach (var c in of?.Columns ?? [])
            {
                if (!Lexer.IsName(c.Name) || Sample(of, c) is not NumberValue { Percent: false, Plain: false } n) continue;
                // An empty cell is nothing to add: said in the formula, as zero of the column's unit.
                bool empty = Enumerable.Range(0, Math.Min(of!.RowCount, 5000)).Any(r => book!.GetCell(of, r, c) is EmptyValue);
                string inside = empty ? $"{c.Name} ?? 0{(n.Unit.IsNone || n.Unit.IsAny ? "" : n.Unit.ToString())}" : c.Name;
                yield return Item($"name = sum({inside})", 15, $"the sum of {c.Name}", $"${{1:name}} = sum({inside})", order: i++, place: '~', pattern: true);
            }
            yield return Item("name = count()", 15, "the number of rows", "${1:name} = count()", order: i, place: '~', pattern: true);
        }
        return ((kind, word) switch
        {
            // A column of a table that has no line of its own yet: `col` gives it a type. (A new one, with a formula, is typed.)
            // And a new one, calculated: its name is typed, then its formula.
            ("table", "col") => Columns(table, table?.Decl.Cols.Select(c => c.Name) ?? [], c => c.Kind != ColumnKind.Computed)
                .Concat(rest.Length == 0 ? [Item("name = …", 15 /* a line to fill in */, "a new column, calculated for each row", "${1:name} = $0", place: '~', pattern: true)] : []),
            // (Its own calculated columns too: a table is sorted by what it calculates for each row.)
            ("table", "sort") => Columns(table, listed),
            // (What is added up is a number, or a length of time.)
            ("table", "total") => Columns(table, listed, c => Sample(table, c) is NumberValue or SpanValue),
            ("table", _) => Columns(table, listed),
            ("pivot", "rows" or "across") => Columns(source, listed),
            // A pivot's column is a new name and a formula over the rows: the sums of the table's numbers, and the count, to start from.
            ("pivot", "col") => rest.Length == 0 ? Sums(source) : [],
            // (`total cell`: the cells where a row and a column meet are added up too.)
            ("pivot", "total") => (table?.Decl.Cell != null && !listed.Contains("cell") ? new[] { Item("cell", 14, "the cells where a row and a column meet", place: ' ') } : [])
                .Concat(Columns(table, listed, c => c.Kind != ColumnKind.Cell && !table!.Keys.Contains(c))),
            ("pivot", _) => Columns(table, listed),
            // (A bar and a line are as long as a number is.)
            ("chart", "y") => Columns(source, listed, c => Sample(source, c) is NumberValue),
            ("view" or "chart", _) => Columns(source, listed),
            _ => [],
        }).ToList();
    }

    // Whether a line is in a text: after a line that opens a fence (```md) and not after the one that closes it.
    static bool InText(string[] lines, int at)
    {
        // (Opened by three backticks or more, closed by a line of as many or more: a line with fewer is of the text.)
        int open = 0;
        for (int i = 0; i < at && i < lines.Length; i++)
        {
            int ticks = BookParser.Ticks(lines[i]);
            if (open == 0) { if (ticks >= 3) open = ticks; }
            else if (ticks >= open) open = 0;
        }
        return open > 0;
    }

    /// <summary>Inside the brackets of what a formula calls: what it is given, the one being written marked.</summary>
    [JsonRpcMethod("textDocument/signatureHelp")]
    public async Task<object?> SignatureHelp(JsonElement p)
    {
        if (await Settled(p.GetProperty("textDocument").GetProperty("uri").GetString()!) is not { } doc) return null;
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n');
        int at = p.GetProperty("position").GetProperty("line").GetInt32(), character = p.GetProperty("position").GetProperty("character").GetInt32();
        if (at >= lines.Length) return null;
        var before = lines[at][..Math.Min(character, lines[at].Length)];
        // (Not in a line of words: a note, the title of the book, a comment.)
        if (System.Text.RegularExpressions.Regex.IsMatch(before, @"^\s*(note|book)\s|^\s*//") || InText(lines, at)) return null;

        // The brackets open at the cursor, each with the name before it and the commas passed inside it.
        var open = new List<(string Name, int Commas)>();
        bool quoted = false;
        for (int i = 0; i < before.Length; i++)
        {
            char c = before[i];
            if (c == '"') quoted = !quoted;
            else if (quoted) continue;
            else if (c == '(')
            {
                int start = i;
                while (start > 0 && Lexer.IsNameChar(before[start - 1])) start--;
                open.Add((before[start..i], 0));
            }
            else if (c == ')' && open.Count > 0) open.RemoveAt(open.Count - 1);
            else if (c == ',' && open.Count > 0) open[^1] = (open[^1].Name, open[^1].Commas + 1);
        }
        if (open.Count == 0) return null;
        var (name, commas) = open[^1];
        var called = Scalars.Concat(Aggregates).Concat(Places).FirstOrDefault(f => f.Name == name);
        if (called.Name == null) return null;
        // `sum(column): added up`: how it is written, then what it gives.
        int colon = called.For.IndexOf(':');
        string label = colon < 0 ? called.For : called.For[..colon];
        var given = label[(label.IndexOf('(') + 1)..label.IndexOf(')')].Split(", ", StringSplitOptions.RemoveEmptyEntries);
        return new
        {
            signatures = new[] { new { label, documentation = colon < 0 ? null : called.For[(colon + 1)..].Trim(), parameters = given.Select(g => new { label = g }).ToArray() } },
            activeSignature = 0,
            activeParameter = Math.Min(commas, Math.Max(given.Length - 1, 0)),
        };
    }

    /// <summary>On the line of a calculated column or a `value`: how its first row, or the value, came out.</summary>
    [JsonRpcMethod("textDocument/hover")]
    public async Task<object?> Hover(JsonElement p)
    {
        if (await Settled(p.GetProperty("textDocument").GetProperty("uri").GetString()!) is not { } doc || doc.Book is not { } book) return null;
        int line = p.GetProperty("position").GetProperty("line").GetInt32() + 1;

        string? text = null;
        if (book.Decl.Values.FirstOrDefault(v => book.LineOf(v.At) == line) is { } value) text = book.Explain(value.Name);
        else
        {
            foreach (var t in book.Tables)
            {
                var column = t.Columns.FirstOrDefault(c => c.Decl is { Formula: not null } decl && book.LineOf(decl.At) == line);
                if (column == null) continue;
                text = t.RowCount == 0 ? $"'{t.Name}' has no rows yet." : book.ExplainCell(t, 0, column);
                break;
            }
        }
        return text == null ? null : new { contents = new { kind = "markdown", value = "```\n" + text + "\n```" } };
    }
}
