using System.Collections.Concurrent;
using System.Text.Json;
using StreamJsonRpc;

namespace Soro.Lsp;

// ---- a CSV file edited in the grid ----
//
// The grid is the editor of a CSV file (the extension's custom editor): the file is read where it
// lies and what is changed is kept here, beside it, until the editor asks for it to be saved. The
// editor keeps the list of what can be undone; each step is taken back here when it says so.
public sealed partial class Server
{
    readonly ConcurrentDictionary<string, CsvStore> _stores = new();

    // A large file that is still being gone over: its start, which is shown meanwhile, and how far the going over has come.
    sealed class Reading(CsvStore head, long length)
    {
        public CsvStore Head => head;
        public long Length => length;
        public long Read;
        public long Told;
        public string Wait => $"The file is still being read ({Math.Min(Interlocked.Read(ref Read) * 100 / Math.Max(length, 1), 99)}%): its first {head.RowCount:N0} rows are shown. This can be done once all of it is read.";
    }

    readonly ConcurrentDictionary<string, Reading> _reading = new();

    /// <summary>A file of this size or more is shown from its start while the rest of it is gone over.</summary>
    public const long HeadFrom = 64L << 20;

    // The whole file, gone over while its start is shown: when it is there it takes the start's place, and the editor is told.
    void ReadWhole(string uri, string path, Reading reading)
    {
        CsvStore? store = null;
        string? error = null;
        try
        {
            store = CsvStore.Open(path, read: at =>
            {
                Interlocked.Exchange(ref reading.Read, at);
                // How far it has come is told a few times a second, not for every piece read.
                long now = Environment.TickCount64;
                if (now - Interlocked.Read(ref reading.Told) < 250) return;
                Interlocked.Exchange(ref reading.Told, now);
                _ = rpc.NotifyWithParameterObjectAsync("soro/store/reading", new { uri, read = at, length = reading.Length, rows = reading.Head.RowCount });
            });
            // (Now, not at the first Ctrl+↓: there it was waited for, a third of a second for every column. DESIGN.md §11.385.)
            store.FindEmpty();
        }
        // Whatever stops it is said to the editor (a reading that threw anything else was never taken off `_reading`,
        // and the grid said "reading" for good: the review of 0.2.0).
        catch (Exception e) { error = e.Message; }

        // (Closed meanwhile: nobody waits for it.)
        // (The start gives way to the whole under the start's lock, which what is asked of the file takes too (WithStore):
        // between the two, the file was neither being read nor read, and what was asked then was answered with nothing.
        // Seen on the CI's macOS, 2026-12-24.)
        lock (reading.Head)
        {
            if (!_reading.TryRemove(new KeyValuePair<string, Reading>(uri, reading))) { store?.Close(); return; }
            if (store != null) _stores[uri] = store;
            reading.Head.Close();
        }
        _ = rpc.NotifyWithParameterObjectAsync("soro/store/read", new { uri, ok = store != null, message = error ?? "" });
        SettleLater();
    }

    // Going over a large file (a sort, a filter, the values of a column, a search) takes memory for a moment: hundreds
    // of megabytes for ten million rows. The runtime keeps what it took for the next time, and on a machine with much
    // memory it keeps gigabytes. So when much was taken, it is given back to the system a moment after: said once the
    // work has stopped, since giving back holds everything up for a tenth of a second or two.
    long _settledAt = GC.GetTotalAllocatedBytes();
    int _settling;

    void SettleLater()
    {
        if (GC.GetTotalAllocatedBytes() - Interlocked.Read(ref _settledAt) < 512L << 20) return;
        if (Interlocked.Exchange(ref _settling, 1) == 1) return;
        _ = Task.Delay(TimeSpan.FromSeconds(2)).ContinueWith(_ =>
        {
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            }
            finally
            {
                Interlocked.Exchange(ref _settledAt, GC.GetTotalAllocatedBytes());
                Interlocked.Exchange(ref _settling, 0);
            }
        }, TaskScheduler.Default);
    }

    // Something done with the store of a request, one thing at a time (a store is not for two threads at once).
    // While a large file is still being gone over, only its start is there: what reads it (`whileRead`) is done with
    // the start, and anything else is refused, said in the shape of the request's own answer (`busy`).
    // What is asked of a file in its grid, each in its turn. As a rule it is answered at once, here, before the next
    // message is read. While the file is being saved (`later`: a save, which may take minutes on a slow disk) it is
    // answered after that, in the order asked, away from where the messages are read: the editor goes on being
    // answered meanwhile, a book typed in, another file's grid, the server told to end. (Saved here, every message
    // waited for the save: a review of 0.2.0. DESIGN.md §11.181.)
    Task<object?> InTurn(JsonElement p, Func<CsvStore, object?> act, bool whileRead = false, Func<CsvStore, string, object?>? busy = null, bool writes = false, bool later = false)
    {
        if (!p.TryGetProperty("uri", out var uri) || !_stores.TryGetValue(uri.GetString() ?? "", out var store))
            return Task.FromResult(WithStore(p, act, whileRead, busy, writes));
        lock (_turns)
        {
            _turns.TryGetValue(store, out var before);
            if (!later && before is not { IsCompleted: false }) { _turns.Remove(store); before = null; }
            else
            {
                // (After what is before it, whatever came of that; on a thread of the pool.)
                var turn = (before ?? Task.FromResult<object?>(null)).ContinueWith(_ => WithStore(p, act, whileRead, busy, writes), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
                _turns.AddOrUpdate(store, turn);
                return turn;
            }
        }
        return Task.FromResult(WithStore(p, act, whileRead, busy, writes));
    }

    // Of each file in a grid, what was last asked of it that is answered later (see InTurn).
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<CsvStore, Task<object?>> _turns = [];

    object? WithStore(JsonElement p, Func<CsvStore, object?> act, bool whileRead = false, Func<CsvStore, string, object?>? busy = null, bool writes = false)
    {
        if (p.TryGetProperty("uri", out var asked) && _reading.TryGetValue(asked.GetString() ?? "", out var reading))
            lock (reading.Head)
                // (Still the start, now that the lock is held: if not, the whole file took its place meanwhile, and is asked below.)
                if (_reading.TryGetValue(asked.GetString() ?? "", out var still) && ReferenceEquals(still, reading))
                    return whileRead ? act(reading.Head) : (busy ?? ((head, wait) => Changed(head, false, wait)))(reading.Head, reading.Wait);
        if (!p.TryGetProperty("uri", out var uri) || !_stores.TryGetValue(uri.GetString() ?? "", out var store)) return null;
        // Rows of JSON are only read: what would write to them is refused, in the shape of the request's own answer.
        if (writes && store.ReadOnly) lock (store) return (busy ?? ((s, why) => Changed(s, false, why)))(store, JsonRows.ReadOnlyFile);
        try
        {
            int before;
            object? answer;
            lock (store)
            {
                before = store.Version;
                answer = act(store);
                if (store.Version == before) return answer;
            }
            // What the file holds was changed: the books that read it calculate again, once the typing pauses.
            _ = DataChanged();
            return answer;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new { ok = false, message = e.Message };
        }
        finally { SettleLater(); }
    }

    static object StoreLayout(CsvStore store)
    {
        var first = store.Rows(0, 500).Sheet;
        T[] Wide<T>(IEnumerable<T> some, T rest) => [.. some.Concat(Enumerable.Repeat(rest, store.ColumnCount)).Take(store.ColumnCount)];
        return new
        {
            rows = store.ShownCount,
            total = store.RowCount,
            columns = store.ColumnCount,
            header = Wide(first.Header, ""),
            widths = Wide(first.ColumnWidths(), 8),
            numbers = Wide(first.ColumnTypes().Select(t => t.Kind == TypeKind.Number), false),
            // Rows of JSON are read and not written: filtered, sorted and searched, with nothing typed.
            editable = !store.ReadOnly,
            filterable = true,
            readOnly = store.ReadOnly,
            encoding = store.EncodingName,
            delimiter = store.Delimiter.ToString(),
            // Only the start of a large file, shown while the rest is gone over (the editor is told when all of it is there).
            reading = store.Partial,
            // Something to say to the reader about how the file was opened (changes not saved that could not be put back).
            notice = store.Notice,
            // For the reader to say otherwise: what can be chosen, and whether what is shown was found or said.
            encodingKey = store.EncodingName.ToLowerInvariant() is "utf-16" ? "utf-16le" : store.EncodingName.ToLowerInvariant(),
            encodings = CsvFile.Encodings,
            saidEncoding = store.Said.Encoding,
            saidDelimiter = store.Said.Delimiter,
        };
    }

    // What a change came to, and the size and the header the file has after it.
    static object Changed(CsvStore store, bool ok, string message, int? at = null)
    {
        var head = store.Rows(0, 0).Sheet.Header;
        return new
        {
            ok, message, rows = store.ShownCount, total = store.RowCount, columns = store.ColumnCount,
            header = head.Concat(Enumerable.Repeat("", store.ColumnCount)).Take(store.ColumnCount).ToArray(),
            changed = store.IsChanged, at,
        };
    }

    static object Changed(CsvStore store, SheetChange change) => Changed(store, change.Ok, change.Message);

    /// <summary>Opens a file to be edited in the grid; with `backup`, as it was left unsaved. Answers with what the grid lays itself out by.</summary>
    [JsonRpcMethod("soro/store/open")]
    public object? StoreOpen(JsonElement p)
    {
        var uri = p.GetProperty("uri").GetString()!;
        var backup = p.TryGetProperty("backup", out var b) && b.GetString() is { Length: > 0 } path ? path : null;
        try
        {
            if (_reading.TryGetValue(uri, out var already)) lock (already.Head) return StoreLayout(already.Head);
            if (!_stores.TryGetValue(uri, out var store))
            {
                // A large file is shown from its start at once, and the whole of it is gone over meanwhile.
                // (`headFrom`: the size from which it is done so, for the tests.)
                string file = PathOf(uri);
                long from = p.TryGetProperty("headFrom", out var given) && given.ValueKind == JsonValueKind.Number ? given.GetInt64() : HeadFrom;
                if (backup == null && new FileInfo(file).Length >= from && CsvStore.OpenHead(file) is { } head)
                {
                    var reading = new Reading(head, new FileInfo(file).Length);
                    _reading[uri] = reading;
                    _ = Task.Run(() => ReadWhole(uri, file, reading));
                    lock (head) return StoreLayout(head);
                }
                _stores[uri] = store = CsvStore.Open(file, backup);
                // (The books that are open may bookmark rows of it: found for this grid, in a while.)
                foreach (var doc in _documents.Values) if (doc.Book is { } book) _ = FileMarks(doc, book);
            }
            lock (store) return StoreLayout(store);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new { error = e.Message };
        }
    }

    [JsonRpcMethod("soro/store/layout")]
    public Task<object?> StoreLayoutOf(JsonElement p) => InTurn(p, StoreLayout, whileRead: true);

    [JsonRpcMethod("soro/store/close")]
    public void StoreClose(JsonElement p)
    {
        if (_reading.TryRemove(p.GetProperty("uri").GetString() ?? "", out var reading)) { lock (reading.Head) reading.Head.Close(); return; }
        if (!_stores.TryRemove(p.GetProperty("uri").GetString() ?? "", out var store)) return;
        lock (store) store.Close();
        // Closed, perhaps with changes let go: the books read the file on the disk again.
        _ = DataChanged();
    }

    [JsonRpcMethod("soro/store/rows")]
    public Task<object?> StoreRows(JsonElement p) => InTurn(p, store =>
    {
        int from = p.GetProperty("from").GetInt32(), count = Math.Min(p.GetProperty("count").GetInt32(), 2000);
        // (`mark`: a book that is open bookmarks the row: which book, and which table of it. `named`: a `mark at` names it,
        // `byCondition`: a condition marks it; a row may be both, DESIGN.md §11.71.)
        var marked = MarkedLines(store.Path);
        // (The line shown is the line of the file: of rows of JSON, the line of the CSV made of them less its line of keys.
        // A row of JSON was shown one line below where the text editor had it. The marks stand at the CSV's lines.)
        int shift = store.OfJson ? 1 : 0;
        return new
        {
            from, total = store.ShownCount,
            rows = store.Shown(from, count).Select(r => marked != null && marked.TryGetValue(r.Line, out var m)
                ? (object)new { line = r.Line - shift, cells = r.Cells, mark = m.Who, named = m.Named, byCondition = m.ByCondition, names = m.Names }
                : new { line = r.Line - shift, cells = r.Cells }).ToArray(),
        };
    }, whileRead: true);

    /// <summary>Where Ctrl and ↑ or ↓ take the active cell, as in a spreadsheet: `row` and `column` from 0, `step` +1 or -1 (DESIGN.md §11.66).</summary>
    [JsonRpcMethod("soro/store/edge")]
    public Task<object?> StoreEdge(JsonElement p) => InTurn(p, store =>
    {
        int column = p.GetProperty("column").GetInt32();
        int row = store.Edge(p.GetProperty("row").GetInt32(), column, Step(p));
        // (`reading`: the last row of the start of a large file is no end of the column: to be asked again when all of it is read.)
        return new { row, reading = store.Partial && Step(p) > 0 && row == store.ShownCount - 1 };
    }, whileRead: true);

    static int Step(JsonElement p) => p.GetProperty("step").GetInt32() < 0 ? -1 : 1;
    const int MaxCopyRows = 200_000;

    [JsonRpcMethod("soro/store/copy")]
    public Task<object?> StoreCopy(JsonElement p) => InTurn(p, store =>
    {
        var (r0, c0, r1, c1) = Block(p);
        r0 = Math.Max(r0, 0);
        r1 = Math.Min(r1, store.ShownCount - 1);
        if (r1 - r0 + 1 > MaxCopyRows)
            return new { text = (string?)null, error = (string?)$"{r1 - r0 + 1:N0} rows are too many to copy at once (the most is {MaxCopyRows:N0}). Nothing was copied." };
        return new { text = (string?)store.Copy(r0, c0, r1, c1), error = (string?)null };
    }, whileRead: true);

    /// <summary>
    /// Shows only the rows whose columns hold what is asked: `filters` is a list of a column and a
    /// text (CsvStore.Filter says how the text is read). An empty list shows every row again.
    /// </summary>
    [JsonRpcMethod("soro/store/filter")]
    public Task<object?> StoreFilter(JsonElement p) => InTurn(p, store =>
    {
        try
        {
            // (`row`: the row selected, as it was shown. `at`: where it is shown now, null when it is not. DESIGN.md §11.377.)
            int selected = p.TryGetProperty("row", out var r) && r.ValueKind == JsonValueKind.Number && r.GetInt32() is >= 0 and var shown && shown < store.ShownCount ? store.Actual(shown) : -1;
            store.Filter([.. p.GetProperty("filters").EnumerateArray().Select(f => new ColumnFilter(f.GetProperty("column").GetInt32(), f.TryGetProperty("text", out var text) ? text.GetString() ?? "" : "",
                f.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Array ? [.. values.EnumerateArray().Select(v => v.GetString() ?? "")] : null))]);
            return Changed(store, true, "", selected >= 0 && store.ShownOf(selected) is >= 0 and var at ? at : null);
        }
        catch (Exception e) when (e is ArgumentException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            // A pattern that cannot be read, or one that does not end: said, and the rows stay as they were shown.
            return Changed(store, false, e.Message);
        }
    });

    /// <summary>Shows the rows in the order of a column (`column`; left out or null: the file's order), `descending` turned round.</summary>
    [JsonRpcMethod("soro/store/sort")]
    public Task<object?> StoreSort(JsonElement p) => InTurn(p, store =>
    {
        store.Sort(p.TryGetProperty("column", out var column) && column.ValueKind == JsonValueKind.Number ? column.GetInt32() : null,
            p.TryGetProperty("descending", out var descending) && descending.GetBoolean());
        return Changed(store, true, "");
    });

    /// <summary>
    /// Puts `with` in place of a text: in the cell at `row` and `column` (then `row`, `column` in
    /// the answer are the next cell that holds the text, -1 when none), or, with `all`, in every
    /// cell of the rows shown (`cells`: how many were changed).
    /// </summary>
    [JsonRpcMethod("soro/store/replace")]
    public Task<object?> StoreReplace(JsonElement p) => InTurn(p, store =>
    {
        string text = p.GetProperty("text").GetString() ?? "", with = p.GetProperty("with").GetString() ?? "";
        bool regex = p.TryGetProperty("regex", out var r) && r.GetBoolean();
        try
        {
            if (p.TryGetProperty("all", out var all) && all.GetBoolean())
            {
                var (change, cells) = store.ReplaceAll(text, with, regex);
                return new { changed = Changed(store, change), cells, row = -1, column = -1 };
            }
            int before = store.Changes;
            var (one, next) = store.Replace(text, with, p.GetProperty("row").GetInt32(), p.GetProperty("column").GetInt32(), regex);
            // cells: 1 when the cell was changed, 0 when it did not hold the text.
            return new { changed = Changed(store, one), cells = store.Changes - before, row = next?.Row ?? -1, column = next?.Column ?? -1 };
        }
        catch (Exception e) when (e is ArgumentException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return new { changed = Changed(store, false, e.Message), cells = 0, row = -1, column = -1 };
        }
    }, busy: (head, wait) => new { changed = Changed(head, false, wait), cells = 0, row = -1, column = -1 }, writes: true);

    /// <summary>What a column holds, each value with how many rows have it, for a list to choose from; `complete` false when there are more than are told.</summary>
    [JsonRpcMethod("soro/store/values")]
    public Task<object?> StoreValues(JsonElement p) => InTurn(p, store =>
    {
        var (values, complete) = store.Values(p.GetProperty("column").GetInt32(), 1000);
        return new { values = values.Select(v => new { value = v.Value, count = v.Count }).ToArray(), complete };
    }, busy: (_, _) => new { values = Array.Empty<object>(), complete = false });

    /// <summary>The next cell that holds a text, after a cell or (`backward`) before it; `found` false when no cell holds it.</summary>
    [JsonRpcMethod("soro/store/find")]
    public Task<object?> StoreFind(JsonElement p) => InTurn(p, store =>
    {
        try
        {
            var at = store.Find(p.GetProperty("text").GetString() ?? "", p.GetProperty("row").GetInt32(), p.GetProperty("column").GetInt32(),
                p.TryGetProperty("backward", out var back) && back.GetBoolean(), p.TryGetProperty("regex", out var regex) && regex.GetBoolean());
            return new { found = at != null, row = at?.Row ?? -1, column = at?.Column ?? -1, error = (string?)null };
        }
        catch (Exception e) when (e is ArgumentException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return new { found = false, row = -1, column = -1, error = (string?)e.Message };
        }
    }, busy: (_, wait) => new { found = false, row = -1, column = -1, error = (string?)wait });

    /// <summary>Gives a cell the value that was typed into it.</summary>
    [JsonRpcMethod("soro/store/set")]
    public Task<object?> StoreSet(JsonElement p) => InTurn(p, store =>
        Changed(store, store.SetCell(p.GetProperty("row").GetInt32(), p.GetProperty("column").GetInt32(), p.GetProperty("value").GetString() ?? "")), writes: true);

    [JsonRpcMethod("soro/store/paste")]
    public Task<object?> StorePaste(JsonElement p) => InTurn(p, store =>
        Changed(store, store.Paste(p.GetProperty("row").GetInt32(), p.GetProperty("column").GetInt32(), p.GetProperty("text").GetString() ?? "",
            p.GetProperty("rows").GetInt32(), p.GetProperty("columns").GetInt32())), writes: true);

    [JsonRpcMethod("soro/store/clear")]
    public Task<object?> StoreClear(JsonElement p) => InTurn(p, store =>
    {
        var (r0, c0, r1, c1) = Block(p);
        return Changed(store, store.Clear(r0, c0, r1, c1));
    }, writes: true);

    /// <summary>
    /// The shape of the table: `what` is insertRows (`row`, `count`), deleteRows (`firstRow`,
    /// `lastRow`), insertColumn (`column`, `name`), deleteColumns (`firstColumn`, `lastColumn`) or
    /// renameColumn (`column`, `name`). When the columns changed place, `layout` is what the grid
    /// starts over from.
    /// </summary>
    [JsonRpcMethod("soro/store/shape")]
    public Task<object?> StoreShape(JsonElement p) => InTurn(p, store =>
    {
        int Int(string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        string Text(string name) => p.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
        int columns = store.ColumnCount;
        var change = Text("what") switch
        {
            "insertRows" => store.InsertRows(Int("row"), Math.Max(Int("count"), 1)),
            "deleteRows" => store.DeleteRows(Int("firstRow"), Int("lastRow")),
            "insertColumn" => store.InsertColumn(Int("column"), Text("name")),
            "deleteColumns" => store.DeleteColumns(Int("firstColumn"), Int("lastColumn")),
            "renameColumn" => store.RenameColumn(Int("column"), Text("name")),
            var other => SheetChange.Refuse($"'{other}' is not a change of shape."),
        };
        return Changed(store, change);
    }, writes: true);

    /// <summary>
    /// The changes a book's table asks of the file, made in the book's preview (`ops`: see TableOp): a cell typed, rows
    /// added and taken out, a column added, renamed, taken out. One step for Undo.
    /// </summary>
    [JsonRpcMethod("soro/store/table")]
    public Task<object?> StoreTable(JsonElement p) => InTurn(p, store =>
    {
        var ops = p.GetProperty("ops").EnumerateArray().Select(o => new TableOp(store.Path, o.GetProperty("kind").GetString() ?? "")
        {
            Row = o.TryGetProperty("row", out var row) ? row.GetInt32() : 0,
            Last = o.TryGetProperty("last", out var last) ? last.GetInt32() : 0,
            Read = o.TryGetProperty("read", out var read) && read.ValueKind == JsonValueKind.Number ? read.GetInt32() : null,
            Field = o.TryGetProperty("field", out var field) ? field.GetInt32() : 0,
            Value = o.TryGetProperty("value", out var value) ? value.GetString() ?? "" : "",
            Fields = o.TryGetProperty("fields", out var fields) && fields.ValueKind == JsonValueKind.Array ? [.. fields.EnumerateArray().Select(f => f.GetString() ?? "")] : [],
        }).ToList();
        return Changed(store, store.Table(ops));
    }, writes: true);

    [JsonRpcMethod("soro/store/undo")]
    public Task<object?> StoreUndo(JsonElement p) => InTurn(p, store => Changed(store, store.Undo(), ""));

    [JsonRpcMethod("soro/store/redo")]
    public Task<object?> StoreRedo(JsonElement p) => InTurn(p, store => Changed(store, store.Redo(), ""));

    /// <summary>Saves the file; with `path`, there, which becomes the file. With `copy`, writes a copy there and stays what it is.</summary>
    [JsonRpcMethod("soro/store/save")]
    public Task<object?> StoreSave(JsonElement p) => InTurn(p, store =>
    {
        var path = p.TryGetProperty("path", out var given) && given.GetString() is { Length: > 0 } target ? target : null;
        // (Rows of JSON are not saved; a copy of them, as CSV, can be written.)
        if (store.ReadOnly && !(path != null && p.TryGetProperty("copy", out var asCopy) && asCopy.GetBoolean())) return Changed(store, false, JsonRows.ReadOnlyFile);
        // What the editor keeps of unsaved changes, a moment after each: for a large file only the changes (written whole,
        // it would be the whole file again for every cell typed).
        if (path != null && p.TryGetProperty("backup", out var backup) && backup.GetBoolean() && store.Size >= HeadFrom) store.SaveChanges(path);
        else if (path != null && p.TryGetProperty("copy", out var copy) && copy.GetBoolean()) store.SaveCopy(path);
        else
        {
            // A large file takes a while to write (minutes, on a slow disk): the editor is told how far it has come.
            string uri = p.GetProperty("uri").GetString()!;
            long told = 0;
            // (`overwrite`: the reader said to write over what another program wrote on at its end: see CsvStore.Save.)
            bool overOthers = p.TryGetProperty("overwrite", out var o) && o.ValueKind == JsonValueKind.True;
            store.Save(path, overOthers: overOthers, progress: (done, total) =>
            {
                long now = Environment.TickCount64;
                if (now - told < 250) return;
                told = now;
                _ = rpc.NotifyWithParameterObjectAsync("soro/store/saving", new { uri, done, total });
            });
        }
        // (Written here: the books are told before they are calculated again, not when the watcher says it. DESIGN.md §11.17.)
        foreach (var doc in _documents.Values) doc.Sources.Changed([path ?? store.Path]);
        // (Saved: the tab of a table that reads it, in a book's preview, loses its mark of unsaved changes.)
        _ = PreviewsAgain();
        // (Said when changes before the last ones can no longer be taken back: see CsvStore.Save.)
        return Changed(store, true, store.SaveNote ?? "");
    }, later: true);

    [JsonRpcMethod("soro/store/revert")]
    public Task<object?> StoreRevert(JsonElement p) => InTurn(p, store =>
    {
        store.Revert();
        _ = PreviewsAgain();
        return Changed(store, true, "");
    });

    /// <summary>
    /// Reads the file again in the encoding and with the sign between fields the reader says
    /// (`encoding`, `delimiter`; left out or null: found from the file). Answers with `ok`, a
    /// message when it was not done, and the layout the grid starts over from.
    /// </summary>
    [JsonRpcMethod("soro/store/readAs")]
    public Task<object?> StoreReadAs(JsonElement p) => InTurn(p, store =>
    {
        string? Text(string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        try
        {
            var change = store.ReadAs(Text("encoding"), Text("delimiter") is { Length: 1 } sign ? sign[0] : null);
            return new { ok = change.Ok, message = change.Message, layout = change.Ok ? StoreLayout(store) : null };
        }
        catch (ArgumentException e)
        {
            return new { ok = false, message = e.Message, layout = (object?)null };
        }
    }, busy: (_, wait) => new { ok = false, message = wait, layout = (object?)null }, writes: true);

    /// <summary>
    /// Reads the file again when it changed on the disk and nothing is changed here; `ok` says whether it was read again.
    /// With changes here, `stale`: they cannot be saved over what the other wrote (CsvStore.Changed), and the reader is told.
    /// Unless it only wrote on at the end (`grew`: saved under another name, or over it), they cannot be saved at all: then
    /// `typed`, the rows written here, to copy before reverting (DESIGN.md §11.211).
    /// </summary>
    [JsonRpcMethod("soro/store/reload")]
    public Task<object?> StoreReload(JsonElement p) => InTurn(p, store =>
    {
        if (store.Reload()) return Changed(store, true, "");
        if (!store.IsChanged || !store.Stale) return Changed(store, false, "");
        bool grew = store.OnlyGrew;
        return new { ok = false, stale = true, grew, typed = grew ? null : store.Typed(64 << 20) };
    });

    /// <summary>The row written on a line of the file (from 0), -1 when the line has none.</summary>
    [JsonRpcMethod("soro/store/rowAt")]
    public Task<object?> StoreRowAt(JsonElement p) => InTurn(p, store =>
    {
        // (A line of a file of JSON is a line of the CSV made of it, after that CSV's line of keys: see StoreRows.)
        int line = p.GetProperty("line").GetInt32() + (store.OfJson ? 1 : 0);
        return new
        {
            row = store.RowAtLine(line) is >= 0 and var row ? store.ShownOf(row) : -1,
            // The header has no row, but it is somewhere: at the top. (A file of JSON has none.)
            header = !store.OfJson && line >= 0 && line < store.HeaderLines,
        };
    }, whileRead: true);
}
