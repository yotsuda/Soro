using System.Collections.Concurrent;
using System.Text.Json;
using Soro.Syntax;
using StreamJsonRpc;

namespace Soro.Lsp;

// What the server does with a book: calculates it, previews it, explains a cell of it, writes it out.
public sealed partial class Server
{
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
            // (The text with its version, the two of one moment: the findings are said of the version they are of. With
            // the version asked for when they were sent, those of a text typed on meanwhile were said of the new one.)
            string text;
            int asOf;
            lock (doc) (text, asOf) = (doc.Text, doc.Version);
            if (doc.Closed) return;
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
                    bool behind = false;
                    var from = doc.Unfinished ?? (doc.Afresh ? null : doc.Book);
                    var sources = doc.Sources;
                    var calculating = Task.Run(() =>
                    {
                        Workbook.Progress.Value = (done, of, what) =>
                        {
                            if (Volatile.Read(ref behind)) return;
                            if (!patient) try { limit.CancelAfter(CalculationLimit); } catch (ObjectDisposedException) { }
                            long now = Environment.TickCount64;
                            // (A book calculated in a moment, as one is after a letter typed, shows no bar: it came and went at
                            // every letter. Only one that has gone on for a while is told.)
                            if (now - began < ProgressAfter.TotalMilliseconds) return;
                            if (now - Interlocked.Read(ref sent) < 200 && done != of) return;
                            Interlocked.Exchange(ref sent, now);
                            _ = rpc.NotifyWithParameterObjectAsync("soro/progress", new { uri = doc.Uri, done, of, what });
                        };
                        try
                        {
                            BeforeCalculating?.Invoke(text);
                            return new Workbook(text, doc.Dir, sources, limit.Token, from, b => begun = b);
                        }
                        finally
                        {
                            Workbook.Progress.Value = null;
                            if (Interlocked.Read(ref sent) != 0 && !Volatile.Read(ref behind)) _ = rpc.NotifyWithParameterObjectAsync("soro/progress", new { uri = doc.Uri, end = true });
                        }
                    });
                    // (Not waited out here: the next message is heard while it goes on, a letter typed meanwhile too, which
                    // gives this calculation up. What the editor asks of the book waits for it instead: see Settled.)
                    if (await LeftBehind(calculating, limit.Token))
                    {
                        // Given up, and it did not stop: the other books go on without it. What it was made from is its
                        // alone from here (the book before, what it had read): the next calculation of this book is made
                        // from nothing of it. And nothing more is told of it. DESIGN.md §11.216.
                        Volatile.Write(ref behind, true);
                        lock (doc)
                        {
                            doc.Unfinished = null;
                            doc.Afresh = true;
                            doc.Sources = new BookSources(OpenTree) { Told = _told, OpenBooks = OpenBook };
                        }
                        if (Interlocked.Read(ref sent) != 0) _ = rpc.NotifyWithParameterObjectAsync("soro/progress", new { uri = doc.Uri, end = true });
                        if (mine.Stop.IsCancellationRequested) return;
                        string behindSaid = $"Calculating this book was given up after {CalculationLimit.TotalSeconds:N0} seconds, and it did not stop: it goes on by itself, away from the other books, and uses a processor until it ends (if the machine is slow, reload the window to end it: Developer: Reload Window). This is a fault of Soro. The next calculation of this book begins from the start. Take the last change back, or make it smaller.";
                        await rpc.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics", new
                        {
                            uri = doc.Uri, version = asOf,
                            diagnostics = new[] { new { range = LineRange(text.Replace("\r\n", "\n").Split('\n'), 1), severity = 1, code = "SR190", source = "Soro", message = behindSaid } },
                        });
                        return;
                    }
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
                        uri = doc.Uri, version = asOf,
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
                        uri = doc.Uri, version = asOf,
                        diagnostics = new[] { new { range = LineRange(text.Replace("\r\n", "\n").Split('\n'), 1), severity = 1, code = "SR191", source = "Soro", message = said } },
                    });
                    return;
                }
            }
            if (doc.Closed) return;
            doc.Rewritten(doc.Book, book, doc.BookText, text);
            doc.Book = book;
            doc.Unfinished = null;
            doc.Afresh = false;
            (doc.BookText, doc.BookVersion) = (text, asOf);
            // (What it read, as its tables' units keep it: the disk is asked only when the editor asks whether it changed.)
            doc.Inputs = BookInputs.Of(book);
            // (Calculated: one who asks for the book from here on is shown this one. Left until the end, a preview that
            // asked while the bookmarks of the files were still being told was told nothing at all.)
            mine.Settle();

            var lines = text.Replace("\r\n", "\n").Split('\n');
            Task Findings()
            {
                var diagnostics = Variants.All(book).Select(d => new
                {
                    range = LineRange(lines, d.Line, d.From, d.To),
                    severity = d.Severity switch { Severity.Error => 1, Severity.Warning => 2, _ => 3 },
                    code = d.Code,
                    source = "Soro",
                    message = d.Table == null ? d.Message : $"{d.Message} ({(d.Column == null ? d.Table : $"{d.Table}.{d.Column}")})",
                }).ToArray();
                return rpc.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics", new { uri = doc.Uri, version = asOf, diagnostics });
            }
            await Findings();
            // The preview, at once. (Typed fast, the versions in between are not shown one by one: each letter gives the
            // calculation of the one before up, DESIGN.md §11.33, §11.35. A pause after each preview only kept the last
            // letter waiting, §11.36.)
            await SendPreview(doc, book);
            // (What a text quotes is worked out when the preview puts the text together: what is to be said of a quote, one
            // not answered, is known only now, and is told with the rest again. DESIGN.md §11.128.)
            if (book.QuoteFindings().Count > 0) await Findings();
            foreach (var sheet in _sheets.Values) await PublishSheet(sheet);
            _ = FileMarks(doc, book);
        }
        finally
        {
            mine.Settle();
            _gate.Release();
        }
    }

    // Whether a calculation was given up and did not stop within LeaveBehindAfter: then it is left to end by itself (what
    // it throws then is let go), and true. Waited out to its end when it stops, or when MostLeftBehind are going on.
    // (One that does not look at being given up held the gate for as long as it went on, and no other book was
    // calculated: a review of 0.2.0. DESIGN.md §11.216.)
    async Task<bool> LeftBehind(Task calculating, CancellationToken stop)
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (stop.Register(() => told.TrySetResult()))
            if (await Task.WhenAny(calculating, told.Task) == calculating) return false;
        if (await Task.WhenAny(calculating, Task.Delay(LeaveBehindAfter)) == calculating) return false;
        if (Interlocked.Increment(ref _leftBehind) > MostLeftBehind)
        {
            Interlocked.Decrement(ref _leftBehind);
            return false;
        }
        _ = calculating.ContinueWith(t => { _ = t.Exception; Interlocked.Decrement(ref _leftBehind); }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        return true;
    }

    // The preview of a book as it is now.
    Task SendPreview(Document doc, Workbook book) =>
        rpc.NotifyWithParameterObjectAsync("soro/preview", new { uri = doc.Uri, version = doc.BookVersion, book = Model(doc, book) });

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

    // A finding belongs to a line of the book: the range is that line, from its first word to its end; or the place on it
    // the finding names (a formula's, where its reading stopped: DESIGN.md §11.223).
    static object LineRange(string[] lines, int line, int from = -1, int to = -1)
    {
        int index = Math.Clamp(line - 1, 0, Math.Max(lines.Length - 1, 0));
        var text = lines.Length == 0 ? "" : lines[index];
        if (from >= 0 && to > from && to <= text.Length)
            return new { start = new { line = index, character = from }, end = new { line = index, character = to } };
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
        // (And for what reads the whole book away from here, an export: the book is read by one at a time. See Long.
        // A request that came while it was going on was held back before it got here, InTurnRpc: this is the one
        // that came as the export was beginning, in the moment before it was known to be.)
        if (doc.Busy is { IsCompleted: false } busy) try { busy.Wait(); } catch (AggregateException) { }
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
        // (And until what reads the whole book away from here is done, an export: see Long.)
        while (doc.Busy is { IsCompleted: false } busy) await Task.WhenAny(busy).ConfigureAwait(false);
        return doc;
    }

    // What writes the book out waits until it is calculated as it stands, however long that is: nothing else waits with it,
    // and what is written is what the reader typed. (Past `Patience` the book of before was written out, without a word.
    // Code review of 2026-12-22, 7. DESIGN.md §11.380.)
    async Task<Document?> Whole(JsonElement p)
    {
        if (!p.TryGetProperty("uri", out var uri) || !_documents.TryGetValue(uri.GetString() ?? "", out var doc)) return null;
        while (!doc.Closed && doc.Calculating is { Settled: { IsCompleted: false } going }) await going.ConfigureAwait(false);
        while (doc.Busy is { IsCompleted: false } busy) await Task.WhenAny(busy).ConfigureAwait(false);
        return doc;
    }

    // Why nothing is made of the book as it was calculated: its text has been typed on since, and is not calculated yet, or
    // could not be. An edit found in the book of before and made in the text of now would be made on other lines. Null: it
    // is the book of the text.
    static string? Behind(Document doc)
    {
        lock (doc)
            return doc.Text == doc.BookText ? null
                : doc.Calculating is { Settled.IsCompleted: false } ? "the book is being calculated: try again in a moment"
                : "the book as it is typed now could not be calculated (the finding on its first line says why): what is shown is the book as it was before";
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
            var advice = PivotAdvisor.For(path, by);
            return new { book = advice.Book, message = advice.Message };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or UriFormatException or ArgumentException or InvalidDataException) { return null; }
    }

    /// <summary>
    /// For a file a book is to be made for: whether it looks like one of columns at fixed places (no commas or tabs
    /// between its fields), its first lines, and the widths Soro would choose, for the reader to say where the columns are.
    /// </summary>
    /// <summary>
    /// A book to start from for a folder (New Book on a folder): the text to write at `book`, what it reads named from
    /// there, and what was said of the folder. `text` is null when nothing in it can be read as a table. Away from where
    /// the messages are read: a folder of many logs is read for a while. Soro-Lab roadmap E4. DESIGN.md §11.233.
    /// </summary>
    [JsonRpcMethod("soro/folderBook")]
    public async Task<object?> FolderBook(JsonElement p)
    {
        string folder, book;
        try { (folder, book) = (Path.GetFullPath(PathOf(p.GetProperty("uri").GetString()!)), Path.GetFullPath(p.GetProperty("book").GetString()!)); }
        catch (Exception e) when (e is UriFormatException or ArgumentException or KeyNotFoundException or InvalidOperationException) { return null; }
        return await Task.Run<object?>(() =>
        {
            try
            {
                var (text, said) = Inspector.NewBook(folder, book);
                return new { text, said };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { return new { text = (string?)null, said = e.Message }; }
        });
    }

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
            // (`books`: those it uses, `use "…"`, to be watched as its files are: DESIGN.md §11.232.)
            return new
            {
                files = book.DataFiles.Select(f => new Uri(f).AbsoluteUri).ToArray(), folders = book.ListedFolders.Select(f => new Uri(f).AbsoluteUri).ToArray(), inBook = false,
                books = book.UsedBooks.Select(u => u.Path).Concat(book.UsedBooksUnread).Select(f => new Uri(f).AbsoluteUri).ToArray(),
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
    bool Changed(string file) => _stores.Values.Any(s => s.IsChanged && string.Equals(s.Path, file, Workbook.PathComparison));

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
        var (start, end) = field >= 0 ? (file == null ? Csv.FieldSpan(text, field, row: true) : Csv.FieldSpan(text, field, book.Sources.Tree(file, outline: true).Delimiter)) :(text.Length - text.TrimStart().Length, text.TrimEnd().Length);
        return new { uri = file == null ? doc.Uri : new Uri(file).AbsoluteUri, line, start, end = Math.Max(start, end) };
    }

    /// <summary>
    /// Where a place a page or a row says is (`place`: `db.csv:3`): the file, one the book reads, and its line (from
    /// 0), to open it there. Null: no such file of the book, or none whose lines can be gone to. DESIGN.md §11.475.
    /// </summary>
    [JsonRpcMethod("soro/place")]
    public async Task<object?> Place(JsonElement p)
    {
        if (await Asked(p) is not { Book: { } book } || !p.TryGetProperty("place", out var said) || said.GetString() is not { } place
            || book.FileAt(place) is not var (file, line)) return null;
        return new { uri = new Uri(file).AbsoluteUri, line = line - 1 };
    }

    /// <summary>
    /// Writes the book, as it stands in the editor, as an Excel workbook of formulas beside it (or
    /// at `path`). Answers with where, and what had to be written as values.
    /// </summary>
    [JsonRpcMethod("soro/export")]
    public async Task<object> Export(JsonElement p)
    {
        if (await Whole(p) is not { Book: { } book } doc) return new { error = "The book is not open." };
        if (Behind(doc) is { } behind) return new { error = $"Not exported: {behind}." };
        if (Exported.NotRead(book) is { } notRead) return new { error = notRead };
        var path = p.TryGetProperty("path", out var given) && given.GetString() is { Length: > 0 } target ? target : Path.ChangeExtension(doc.Path, ".xlsx");
        // (Said before it is asked whether a file there may be written over: these may not, whatever is answered.)
        if (!path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) return new { error = $"Not exported: the output must be an .xlsx file, not {Path.GetFileName(path)}." };
        if (Exported.OfTheBook(book, doc.Path, path) is { } its) return new { error = $"Not exported: {its}" };
        if (!Overwrite(p) && !Exported.MayWrite(path)) return new { exists = Path.GetFullPath(path) };
        return await Long(doc, () =>
        {
            try
            {
                var result = XlsxExport.Write(book, path, doc.Path);
                return (object)new { path = result.Path, sheets = result.Sheets, formulas = result.Formulas, notes = result.Notes };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // A workbook that is open in Excel cannot be written over: say so, instead of failing.
                return new { error = e.Message };
            }
            // (A sheet is made whole in memory before it is written: one of a table as large as a sheet holds may not fit.
            // Said, and the server goes on.)
            catch (OutOfMemoryException) { return new { error = XlsxExport.TooLarge }; }
        });
    }

    // What reads the whole of a book and takes a while (an export of every table of it), away from where the messages
    // are read: the editor goes on being answered, a letter typed, another book, a file's grid, the server told to end.
    // A book is read by one at a time: what else asks for this book meanwhile waits until this is done (Find, Settled),
    // and is answered then, in the order asked. (Written where the messages are read, every message waited for the
    // export: a review of 0.2.0. DESIGN.md §11.183.)
    // (Known to be going on before it begins, and after the one before it: begun first and noted after, a request that
    // came in between found nothing to wait for; and of two exports asked at once, each past its wait when the other
    // was noted, both read the book, the first no longer waited for by anyone. Code review of 2026-12-17, H.)
    Task<T> Long<T>(Document doc, Func<T> read)
    {
        var reading = new Task<T>(() => { BeforeReadingWhole?.Invoke(); return read(); });
        Task? before;
        lock (doc.Turn) { before = doc.Busy; doc.Busy = reading; }
        if (before is { IsCompleted: false }) before.ContinueWith(_ => reading.Start(TaskScheduler.Default), TaskScheduler.Default);
        else reading.Start(TaskScheduler.Default);
        return reading;
    }

    /// <summary>
    /// Writes a tab of the book's preview, the book as it stands in the editor, beside the book (`BOOK-TAB.csv`, or at
    /// `path`): a table or a view as a CSV file of its values, the columns it shows; a page as Markdown (`BOOK-PAGE.md`),
    /// what its texts quote put in, each chart it quotes a picture beside it (`BOOK-PAGE.files/CHART.png`, and `.svg`:
    /// the ones soro-mcp writes, on their own ground, whatever the theme of the editor). Without `tab`, answers with the
    /// tabs there are to choose from.
    /// </summary>
    [JsonRpcMethod("soro/exportTab")]
    public async Task<object> ExportTab(JsonElement p)
    {
        if (await Whole(p) is not { Book: { } book } doc) return new { error = "The book is not open." };
        if (Behind(doc) is { } behind) return new { error = $"Not exported: {behind}." };
        var asked = p.TryGetProperty("tab", out var named) ? named.GetString() : null;
        if (string.IsNullOrEmpty(asked)) return new { tabs = TabExport.Tabs(book) };
        if (Exported.NotRead(book) is { } notRead) return new { error = notRead };
        bool guard = p.TryGetProperty("guardFormulas", out var g) && g.ValueKind == JsonValueKind.True;
        string? to = p.TryGetProperty("path", out var given) ? given.GetString() : null;
        // (`as`: a page as one HTML file or a PDF, beside the book where no path is said. DESIGN.md §11.204.)
        if (to == null && p.TryGetProperty("as", out var made) && made.GetString() is "html" or "pdf" or "docx" && TabExport.Pages(book).Contains(asked))
            to = Path.ChangeExtension(TabExport.PathOf(book, doc.Path, asked), "." + made.GetString());
        bool over = Overwrite(p);
        // (`sources`: of a page, a footnote to each quote of what it was worked out from. A table is written as ever. §11.230.)
        bool sources = p.TryGetProperty("sources", out var s) && s.ValueKind == JsonValueKind.True && TabExport.Pages(book).Contains(asked);
        bool evidence = p.TryGetProperty("evidence", out var ev) && ev.ValueKind == JsonValueKind.True && TabExport.Pages(book).Contains(asked);
        // (A table of many rows as CSV, a page with its charts drawn: away from where the messages are read. See Long.)
        var written = await Long(doc, () => TabExport.Write(book, doc.Path, asked, to, over, guard, Soro.Charts.ChartPicture.Paint, sources: sources, evidence: evidence));
        if (written.Error != null) return new { error = written.Error };
        if (written.Exists != null) return new { exists = written.Exists };
        return written.Page ? new { path = written.Path, pictures = written.Pictures } : (object)new { path = written.Path, rows = written.Rows };
    }

    /// <summary>
    /// Writes a CSV file as an Excel workbook beside it: one sheet, its rows as a table, numbers and dates as such.
    /// The file as it stands in its grid, saved or not. A file with more rows than a sheet holds is not written.
    /// </summary>
    [JsonRpcMethod("soro/exportCsv")]
    public Task<object> ExportCsv(JsonElement p) => Task.Run(() => ExportCsvNow(p));

    // (Away from where the messages are read: a file of a million rows takes a while to write as a workbook, and it is
    // read into a book of its own, which nobody else reads. DESIGN.md §11.181.)
    object ExportCsvNow(JsonElement p)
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
            var book = new Workbook($"table {name} from {Soro.Syntax.Lexer.Literal(Path.GetFileName(file))}\n", Path.GetDirectoryName(file) ?? ".", new BookSources(OpenTree));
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
        catch (OutOfMemoryException) { return new { error = XlsxExport.TooLarge }; }
    }

    // Whether the reader said to write over a file there that Soro did not write as it is (asked when the answer was `exists`).
    static bool Overwrite(JsonElement p) => p.TryGetProperty("overwrite", out var o) && o.ValueKind == JsonValueKind.True;

    const int MostOfAPicture = 64 * 1024 * 1024;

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
        // (A chart as the preview draws it is some hundreds of thousands of letters: what is a hundred times that is
        // no chart, and is not written, whoever sends it.)
        if (data.Length > MostOfAPicture) return new { error = "The picture is too large to be a chart of the preview: not written." };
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
}
