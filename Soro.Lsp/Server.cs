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

        /// <summary>The version of the text <see cref="Book"/> was calculated from: what is said of the book is said of it.</summary>
        public int BookVersion { get; set; }
        public BookInputs? Inputs { get; set; }

        /// <summary>Where the book reads its CSV files, kept from calculation to calculation: an unchanged file is read once.
        /// Replaced when a calculation that did not stop is left behind (see Update): it keeps the one it had.</summary>
        public required BookSources Sources { get; set; }

        /// <summary>
        /// A calculation of the book was left behind, still going (it did not stop when it was given up): the next is made
        /// from nothing of what that one was made from, <see cref="Book"/> neither (the two would take the same parts of it
        /// at once). DESIGN.md §11.216.
        /// </summary>
        public bool Afresh { get; set; }

        /// <summary>The calculation of the book that is going on or was last asked for: given up when the book is to be calculated anew.</summary>
        public Calculation? Calculating { get; set; }

        /// <summary>
        /// What reads the whole book away from where the messages are read, while it does (an export): the book is read
        /// by one at a time, so what else asks for the book waits for it (see Server.Long). Null: nothing does.
        /// </summary>
        public volatile Task? Busy;

        /// <summary>The requests held back while the book is read whole elsewhere take this one at a time, in the order they came (see Server.InTurnRpc).</summary>
        public SemaphoreSlim Turn { get; } = new(1, 1);

        /// <summary>The editor closed it: what was being calculated of it is given up, and nothing more is said of it.</summary>
        public volatile bool Closed;

        /// <summary>How the reader looks at the book's tables in the preview: filtered and sorted, by table. Nothing of the book.</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<string, TableFilter> Views { get; } = [];

        /// <summary>What the book showed when the reader last looked, for what its data changed since to be marked (DESIGN.md §11.478).</summary>
        public Watched Watched { get; } = new();

        // The tables as looked at, of the book as it was last calculated.
        Workbook? _viewedOf;
        readonly Dictionary<string, TableData> _viewed = [];

        // Each look as the reader asked for it, with the names the table's columns had then: a look says its columns by
        // their places, and the places change when the book has a column more or fewer (see Rewritten).
        readonly Dictionary<string, (TableFilter View, string[] Columns)> _asked = [];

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
        /// The reader looks at a table anew (filters it, sorts it): what was kept of the look before goes, and the new look
        /// is kept, at once. (In three steps, a table asked for between them was made of the look before, and kept.)
        /// A look with no filter and in the table's own order is the table: nothing is kept of it.
        /// </summary>
        public void Look(TableData looked, TableFilter view)
        {
            string table = looked.Name;
            lock (_gate)
            {
                _asked[table] = (view, NamesOf(looked));
                _viewed.Remove(table);
                _outlined.Remove(table);
                Held.TryRemove(table, out _);
                if (view.Filters.Count == 0 && view.SortColumn == null && view.Around == null) Views.TryRemove(table, out _); else Views[table] = view;
            }
        }

        /// <summary>
        /// The book calculated anew: a table whose own order or rows were written otherwise (its `sort`, `where` or `top`)
        /// is shown as the book has it again. The reader who rewrote them wants to see what the book does now, and a look
        /// left over it hid that (DESIGN.md §11.63). Other lines rewritten leave the look as it is: its filters and its sort
        /// stay with the columns they were asked of, wherever those stand now. (Kept by their places alone, a column
        /// written before one filtered handed its filter to the column beside it. A column that is not there now, as while
        /// its line is typed, has none, and has it again when it is back. Code review of 2026-12-22, 9. DESIGN.md §11.380.)
        /// <paramref name="was"/>, <paramref name="now"/>: the text of the book before and now.
        /// </summary>
        public void Rewritten(Workbook? before, Workbook book, string? was, string now)
        {
            if (before == null) return;
            lock (_gate)
            {
                foreach (var name in _asked.Keys.ToList())
                {
                    if (book.FindTable(name) is not { } table) continue;
                    var had = before.FindTable(name);
                    if (had != null && Ordering(had.Decl) != Ordering(table.Decl))
                    {
                        _asked.Remove(name);
                        Views.TryRemove(name, out _);
                        Held.TryRemove(name, out _);
                        Forget(name);
                        continue;
                    }
                    var columns = NamesOf(table);
                    if (had != null && NamesOf(had).SequenceEqual(columns)) continue;
                    var view = Fitted(name, columns);
                    if (view.Filters.Count == 0 && view.SortColumn == null && view.Around == null) Views.TryRemove(name, out _); else Views[name] = view;
                    Forget(name);
                }
                // The rows held since a cell was typed are held against that typing alone: with a line of the book written
                // otherwise (a condition, a formula a filter reads) they are looked for again; a mark, where the look is of
                // the marked rows. (They stayed the rows of the marks before. Code review of 2026-12-22, 8.)
                if (was != now)
                    foreach (var name in Held.Keys.ToList())
                    {
                        bool marks = Views.TryGetValue(name, out var view) && view.Around != null;
                        if (!Said(was, marks).SequenceEqual(Said(now, marks))) Held.TryRemove(name, out _);
                    }
            }
        }

        static string[] NamesOf(TableData table) => [.. table.Shown.Select(c => c.Name)];

        // A look, its columns at the places they have now. (One name another at its place and the rest the same: the column
        // was renamed, and is the same.)
        TableFilter Fitted(string table, string[] columns)
        {
            var (view, had) = _asked[table];
            bool renamed = had.Length == columns.Length && Enumerable.Range(0, had.Length).Count(i => had[i] != columns[i]) == 1;
            int? At(int column) => renamed ? column : column >= 0 && column < had.Length && Array.IndexOf(columns, had[column]) is >= 0 and var at ? at : null;
            var fitted = view with
            {
                Filters = [.. view.Filters.Where(f => At(f.Column) != null).Select(f => f with { Column = At(f.Column)!.Value })],
                SortColumn = view.SortColumn is { } sort ? At(sort) : null,
            };
            // (All of it found: said of the columns as they are now, from which the next change is told. One gone: kept as asked.)
            if (fitted.Filters.Count == view.Filters.Count && fitted.SortColumn == null == (view.SortColumn == null)) _asked[table] = (fitted, columns);
            return fitted;
        }

        // The lines of a book but those of its rows (`- a, 1`), which are what is typed into, and, unless asked for, its marks.
        static IEnumerable<string> Said(string? text, bool marks) => (text ?? "").Split('\n').Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("- ", StringComparison.Ordinal) && !l.StartsWith("//", StringComparison.Ordinal) && (marks || !l.StartsWith("mark ", StringComparison.Ordinal)));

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
            try { return _outlined[table.Name] = book.Outline(table, view.Filters, view.Around); }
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
        var store = _stores.Values.FirstOrDefault(s => string.Equals(s.Path, path, Workbook.PathComparison));
        // A large file is not handed over as it stands in the grid: that would be all of it in memory. A book reads
        // it from the disk, in outline (BookSources), and sees what was changed in the grid once it is saved.
        if (store != null && store.Size > _large) store = null;
        if (store is { IsChanged: true }) return TreeOf(store);
        foreach (var sheet in _sheets.Values)
            if (string.Equals(sheet.Path, path, Workbook.PathComparison)) return sheet.Tree;
        return store == null ? null : TreeOf(store);
    }

    // A book another uses (`use "…"`) is read as it stands in its editor when it is open here, saved or not (DESIGN.md §11.232).
    string? OpenBook(string path)
    {
        foreach (var doc in _documents.Values)
            if (!doc.Closed && string.Equals(doc.Path, path, Workbook.PathComparison))
                lock (doc) return doc.Text;
        return null;
    }

    // The books open here that use this one (or that tried to, and it was not there): calculated again when it changes.
    Task UsersOf(string path)
    {
        var users = _documents.Values.Where(d => !string.Equals(d.Path, path, Workbook.PathComparison) && d.Book is { } b
            && (b.UsedBooks.Any(u => string.Equals(u.Path, path, Workbook.PathComparison)) || b.UsedBooksUnread.Contains(path, Workbook.PathComparer))).ToList();
        return users.Count == 0 ? Task.CompletedTask : Task.WhenAll(users.Select(u => Update(u)));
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
        var rpc = new InTurnRpc(handler);
        var server = new Server(rpc);
        rpc.Waits = server.WaitsForBook;
        rpc.AddLocalRpcTarget(server, new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        rpc.StartListening();
        return rpc;
    }

    // What is asked of a book while it is read whole away from where the messages are read (an export: see Long) is
    // not handed to where the messages are read until that is done: there it would wait (Find), and every message
    // after it with it, of other books and files, and the server told to end, for as long as the export takes (a PDF:
    // up to a minute and a half). Held back here instead, before it takes its place among the messages; what is asked
    // of the same book meanwhile is held back behind it, and they are done one at a time in the order they came, as
    // they were. (A book is read by one at a time: with a limit of time on the wait, the book would be read by two, or
    // a paste dropped without a word. Code review of 0.3.1, G; DESIGN.md §11.268.)
    sealed class InTurnRpc(IJsonRpcMessageHandler handler) : JsonRpc(handler)
    {
        public Func<StreamJsonRpc.Protocol.JsonRpcRequest, Document?>? Waits;

        protected override ValueTask<StreamJsonRpc.Protocol.JsonRpcMessage> DispatchRequestAsync(StreamJsonRpc.Protocol.JsonRpcRequest request, TargetMethod targetMethod, CancellationToken cancellationToken) =>
            Waits?.Invoke(request) is { } doc ? After(doc, request, targetMethod, cancellationToken) : base.DispatchRequestAsync(request, targetMethod, cancellationToken);

        async ValueTask<StreamJsonRpc.Protocol.JsonRpcMessage> After(Document doc, StreamJsonRpc.Protocol.JsonRpcRequest request, TargetMethod targetMethod, CancellationToken cancellationToken)
        {
            // (Its turn is to begin: handed on as far as a request is when it comes, to where it first waits for
            // something, and the next one after it. One that then takes long, a solve, holds the others up no more
            // than it would have, come at another time.)
            ValueTask<StreamJsonRpc.Protocol.JsonRpcMessage> begun;
            await doc.Turn.WaitAsync().ConfigureAwait(false);
            try
            {
                while (doc.Busy is { IsCompleted: false } busy) await Task.WhenAny(busy).ConfigureAwait(false);
                begun = base.DispatchRequestAsync(request, targetMethod, cancellationToken);
            }
            finally { doc.Turn.Release(); }
            return await begun.ConfigureAwait(false);
        }
    }

    // The book a request is of that is being read whole elsewhere, or that requests held back are waiting for: the
    // request waits its turn. Null: it is done as it comes (no book named by `uri`, or one nothing is waiting for).
    // (A notice, a letter typed or a file closed, is taken as it comes: nothing answers it, and it reads no book.)
    Document? WaitsForBook(StreamJsonRpc.Protocol.JsonRpcRequest request)
    {
        if (!request.IsResponseExpected || !request.TryGetArgumentByNameOrIndex("uri", -1, typeof(string), out object? named) || named is not string uri) return null;
        return _documents.TryGetValue(uri, out var doc) && (doc.Busy is { IsCompleted: false } || doc.Turn.CurrentCount == 0) ? doc : null;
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

    /// <summary>
    /// How long a calculation that was given up (too long, or a letter typed on) is waited for to stop. One that goes on
    /// after it (it does not look at being given up: a fault of Soro) is left behind to end by itself, and the books
    /// calculated one at a time go on without it. DESIGN.md §11.216.
    /// </summary>
    public static TimeSpan LeaveBehindAfter = TimeSpan.FromSeconds(10);

    /// <summary>At most this many calculations are left behind at once; past them one is waited for, as all were before.</summary>
    public const int MostLeftBehind = 2;
    int _leftBehind;

    /// <summary>For a test: run at the start of every calculation of a book, where it can hold it up and not look at being given up.</summary>
    public static Action<string>? BeforeCalculating;

    /// <summary>For a test: run at the start of what reads a book whole away from where the messages are read (an export), where it can hold it up.</summary>
    public static Action? BeforeReadingWhole;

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

    // VS Code writes a Windows path with its colon escaped: file:///c%3A/books/x.soro. Only the drive's colon is put back:
    // every `%3A` was, and a name with those letters in it, as a client may leave them, was another path. Code review of
    // 2026-12-21, low.
    // (A book not saved yet that says where it will be saved, `untitled:/c%3A/books/x.soro`, as the editor makes a new
    // book: that place, where its files are found from. One with no place, `untitled:Untitled-1`, is its name.)
    public static string PathOf(string uri)
    {
        if (uri.StartsWith("untitled:/", StringComparison.OrdinalIgnoreCase)) uri = "file://" + uri["untitled:".Length..];
        return Uri.TryCreate(DriveColon().Replace(uri, "$1:", 1), UriKind.Absolute, out var u) && u.IsFile ? u.LocalPath : uri;
    }

    /// <summary>
    /// What an edit of a file is sent under: the file's URI; of a book that is open and not saved yet, the URI of that
    /// document, `untitled:/…`, which is where its text is. (A fix of a finding, a rename and a change from the preview
    /// named the file the book is to be saved as: there is none yet, and the edit went nowhere; or, where a file of
    /// that name had been made since, into it, by the lines of the book in the editor. Code review of 2026-12-27.)
    /// </summary>
    internal string UriOfFile(string file)
    {
        foreach (var open in _documents.Values)
            if (open.Uri.StartsWith("untitled:/", StringComparison.OrdinalIgnoreCase) && string.Equals(open.Path, file, Workbook.PathComparison)) return open.Uri;
        return new Uri(file).AbsoluteUri;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^(file:///[A-Za-z])%3[Aa]")]
    private static partial System.Text.RegularExpressions.Regex DriveColon();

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
            // (Every place it says and is told is counted in UTF-16 code units, as VS Code counts them: said, so that a
            // client that asks for another way of counting (UTF-8) knows this is the one it gets, as the specification
            // has a server answer. Code review of 2026-12-21, 17.)
            positionEncoding = "utf-16",
            textDocumentSync = new { openClose = true, change = 2 /* what changed, not the whole text */, save = true },
            documentSymbolProvider = true,
            codeLensProvider = new { resolveProvider = false },
            // The light bulb on a finding: its fixes (DESIGN.md §3.44).
            // And on the condition of an aggregate: made a subset of its table (Refactor.SubsetOf).
            codeActionProvider = new { codeActionKinds = new[] { "quickfix", "refactor.extract" } },
            hoverProvider = true,
            definitionProvider = true,
            // Where a name is said (Shift+F12), and the same places marked while the cursor is on it.
            referencesProvider = true,
            documentHighlightProvider = true,
            // F2 on a column's name: the book (and the first line of its CSV file) changed wherever the column is named.
            // On a name the book gives (a value, a mark, a named check, a table, a chart, a fit): wherever the book says it.
            renameProvider = new { prepareProvider = true },
            // After a blank (`col `, `show a, `) and a comma: the columns that can stand there.
            completionProvider = new { triggerCharacters = new[] { " ", ",", "=", "(", ":", ".", "\"", "/", "`" } },
            // Inside the brackets of what a formula calls: what it is given.
            signatureHelpProvider = new { triggerCharacters = new[] { "(", "," } },
        },
        // (The version the release built it as, from its tag; written here by hand, it stayed at the first one.)
        serverInfo = new
        {
            name = "soro-lsp",
            version = (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Server).Assembly)?.InformationalVersion ?? "").Split('+')[0],
        },
    };

    [JsonRpcMethod("initialized")]
    public void Initialized(JsonElement _) { }

    // (Ended as the protocol has it: 0 after `shutdown`, 1 when told to end without it, so that a client sees an end it
    // did not ask for. Code review of 2026-12-21, low.)
    bool _shutDown;

    [JsonRpcMethod("shutdown")]
    public object? Shutdown() { _shutDown = true; return null; }

    [JsonRpcMethod("exit")]
    public void Exit() => Environment.Exit(_shutDown ? 0 : 1);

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
            var sheet = new Sheet { Uri = uri, Path = Path.GetFullPath(PathOf(uri)), Version = version, Tree = CsvTree.Read(text, Path.GetExtension(PathOf(uri))) };
            _sheets[uri] = sheet;
            return SheetChanged(sheet);
        }
        var doc = new Document { Uri = uri, Path = PathOf(uri), Version = version, Text = text, Sources = new BookSources(OpenTree) { Told = _told, OpenBooks = OpenBook } };
        _documents[uri] = doc;
        return Task.WhenAll(Update(doc), UsersOf(doc.Path));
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
                    if (!change.TryGetProperty("range", out var range)) { tree = CsvTree.Read(text, Path.GetExtension(sheet.Path)); continue; }
                    var (start, end) = (range.GetProperty("start"), range.GetProperty("end"));
                    tree = tree.WithChange(
                        start.GetProperty("line").GetInt32(), start.GetProperty("character").GetInt32(),
                        end.GetProperty("line").GetInt32(), end.GetProperty("character").GetInt32(), text);
                }
                // (What stands between its fields is told by its first lines, as of the file on the disk: after a
                // change that makes them tell another, the text is read by that one.)
                sheet.Tree = tree.Reread(Path.GetExtension(sheet.Path));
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
        return Task.WhenAll(Update(doc, version), UsersOf(doc.Path));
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
        // (What is being calculated of it is given up: it went on to the end, and its findings were said of a file that
        // was open no more, after the empty ones below.)
        if (_documents.TryRemove(uri, out var closed))
            lock (closed)
            {
                closed.Closed = true;
                closed.Calculating?.Stop.Cancel();
            }
        // (The rows it marked in the grids of its files are marked no more.)
        if (_fileMarks.TryRemove(uri, out var gone)) _ = MarksChanged(gone.Keys);
        // (Closed, perhaps unsaved: the books that use it read the disk's again.)
        return Task.WhenAll(rpc.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics", new { uri, diagnostics = Array.Empty<object>() }),
            closed == null ? Task.CompletedTask : UsersOf(closed.Path));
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
                if (file == null || field < 0 || !string.Equals(file, sheet.Path, Workbook.PathComparison)) continue;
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

    readonly ConcurrentDictionary<string, CsvFile> _files = new(Workbook.PathComparer);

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
        bool Empty(int r) => file.IsEmpty(r + 1, column);
        return new { row = GridMoves.Edge(row, Step(p), file.RowCount, file.KnowsEmpty(column) ? Empty : GridMoves.Blocks((from, count) =>
        {
            var (part, _) = file.Rows(from, count);
            return [.. part.Window(0, count).Select(r => Of(r.Cells, column))];
        }, whole: () => Empty)) };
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
}
