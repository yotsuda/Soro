using System.Collections.Concurrent;
using System.Text.Json;
using Soro.Syntax;
using StreamJsonRpc;

namespace Soro.Lsp;

// A table of a book in its grid: its rows as looked at, typed into, bookmarked; and its charts and pivots.
public sealed partial class Server
{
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
        // And at its foot, as of when its files are read: the time the last of them was written (DESIGN.md §11.476).
        static string? Iso(DateTime? at) => at is { } time ? new DateTimeOffset(time).ToString("yyyy-MM-ddTHH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture) : null;
        var (files, latest) = book.FilesAsTheyStand();
        if (files > 0) model = model with { Read = new ReadModel(files, Iso(latest[0].Written), [.. latest.Select(f => new FileReadModel(f.Name, Iso(f.Written)))]) };
        // And what of it its data changed since the reader last looked: held against what it showed while it was written
        // as it is now, with the books it uses (DESIGN.md §11.478).
        model = model with { Changed = doc.Watched.Shown(model, string.Join("\0", [book.Text, .. book.UsedBooks.Select(u => u.Path + "\0" + u.Text)]), Now()) };
        return unsaved.Count == 0 ? model : model with { Unsaved = unsaved };
    }

    /// <summary>The time, as the reader is told when they last looked (for the tests: a clock of their own).</summary>
    public static Func<DateTime> Now = () => DateTime.Now;

    /// <summary>
    /// The reader has looked at what changed (`uri`): nothing of the book is marked as changed, and what its data
    /// changes from here on is held against the book as it is shown now. The preview is told again. DESIGN.md §11.478.
    /// </summary>
    [JsonRpcMethod("soro/seen")]
    public async Task<object?> Seen(JsonElement p)
    {
        if (await Asked(p) is not { Book: { } book } doc) return null;
        doc.Watched.Look(Now());
        await SendPreview(doc, book);
        return new { seen = true };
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
        // (Its own ToArray first: OrderBy copies what it is given in two steps, and a book whose marks were put in between
        // them made the rows of the file an error. The CI of 2026-12-24, on Linux.)
        foreach (var byFile in _fileMarks.ToArray().OrderBy(b => b.Key, StringComparer.Ordinal).Select(b => b.Value))
            foreach (var (path, lines) in byFile)
            {
                if (!string.Equals(path, file, Workbook.PathComparison)) continue;
                all ??= [];
                foreach (var (line, mark) in lines) all[line] = all.TryGetValue(line, out var before) ? before.With(mark) : mark;
            }
        return all;
    }

    Task MarksChanged(IEnumerable<string> files)
    {
        var uris = _stores.Where(s => files.Contains(s.Value.Path, Workbook.PathComparer)).Select(s => s.Key).ToArray();
        return uris.Length == 0 ? Task.CompletedTask : rpc.NotifyWithParameterObjectAsync("soro/store/marks", new { uris });
    }

    async Task FileMarks(Document doc, Workbook book)
    {
        try
        {
            _fileMarks.TryGetValue(doc.Uri, out var before);
            // Only for files that are open in a grid of their own, and tables that mark rows.
            var open = _stores.Values.Select(s => s.Path).ToHashSet(Workbook.PathComparer);
            var marking = book.Tables.Where(t => book.MarksUnder(t).Count > 0 && !t.Decl.IsPivot && t.FilesRead.Count + (t.Source == null ? 0 : 1) > 0).ToList();
            var found = new Dictionary<string, Dictionary<int, FileMark>>(Workbook.PathComparer);
            if (open.Count > 0)
                foreach (var t in marking)
                {
                    string who = $"{Path.GetFileName(doc.Path)}: {t.Name}";
                    await Task.Yield();
                    if (doc.Closed || !ReferenceEquals(doc.Book, book)) return;       // calculated anew meanwhile: that book finds its own
                    // (The marked rows are a unit of the book: of a version whose marks and rows stayed, those of the one before.)
                    var marked = book.MarkedRows(t);
                    for (int i = 0; i < marked.Length; i++)
                    {
                        if (i > 0 && i % Math.Max(MarkStretch, 1) == 0)
                        {
                            await Task.Yield();
                            if (doc.Closed || !ReferenceEquals(doc.Book, book)) return;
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
            // (With the closing, which takes them away: one that came between was undone, and the marks of a book that was
            // closed stayed in the grids of its files. Code review of 2026-12-22, 12.)
            lock (doc)
            {
                if (doc.Closed) return;
                if (found.Count == 0) _fileMarks.TryRemove(doc.Uri, out _); else _fileMarks[doc.Uri] = found;
            }
            await MarksChanged((before?.Keys ?? Enumerable.Empty<string>()).Concat(found.Keys).Distinct(Workbook.PathComparer));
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
        // (Not while the book is read whole elsewhere, an export: see Long.)
        while (doc.Busy is { IsCompleted: false } busy) await Task.WhenAny(busy);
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
        int selected = Selected(doc, book, table, p);
        Look(doc, table, new TableFilter(table.RowCount, filters, before?.SortColumn, before?.Descending ?? false, before?.Around));
        await Republish(doc);
        var shown = doc.Looked(book, table);
        return new { ok = true, message = filters.Count == 0 ? "" : $"{shown.RowCount:N0} of {table.RowCount:N0} rows", rows = shown.RowCount, total = table.RowCount, at = ShownAt(doc, book, table, selected) };
    }

    // The row of the table that is selected in its preview (`row` of a message, as it is shown); -1: none is said.
    static int Selected(Document doc, Workbook book, TableData table, JsonElement p) =>
        p.TryGetProperty("row", out var row) && row.ValueKind == JsonValueKind.Number ? TableRow(doc, book, table, row.GetInt32()) : -1;

    // Where a row of a table is shown, as the reader looks at it now, for the preview to keep it selected (DESIGN.md
    // §11.377). Not among the rows shown: null, or with `nearest` the row nearest to it in the table. (Of an outline, the
    // row itself: the page knows where it stands, or what stands over it when it is left out.)
    static int? ShownAt(Document doc, Workbook book, TableData table, int row, bool nearest = false)
    {
        if (row < 0 || row >= table.RowCount) return null;
        if (doc.Outlined(book, table) is { } outline) return nearest || !outline.Hidden.Contains(row) ? row : null;
        var looked = doc.Looked(book, table);
        if (ReferenceEquals(looked, table)) return row;
        if (looked.RowCount == 0) return null;
        int at = Enumerable.Range(0, looked.RowCount).MinBy(i => Math.Abs(looked.SourceRow(i) - row));
        return nearest || looked.SourceRow(at) == row ? at : null;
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
        int selected = Selected(doc, book, table, p);
        Look(doc, table, new TableFilter(table.RowCount, all ? [] : before?.Filters ?? [], column, p.TryGetProperty("descending", out var d) && d.ValueKind == JsonValueKind.True, all ? null : before?.Around));
        await Republish(doc);
        // (Let go, the row selected is still looked at. Put in an order, what is looked for is at the top: nothing is gone to.)
        return new { ok = true, at = all ? ShownAt(doc, book, table, selected) : null };
    }

    static object No(string message) => new { ok = false, message, edits = Array.Empty<object>() };

    /// <summary>
    /// The edit of the book that makes the order a table is sorted in here its own: the column it is sorted by is put
    /// first in its `sort` (taken out of where it stood there), the other keys after it, so rows alike in it stay in
    /// the order the book had them. A table with no `sort` is given one, under its first line. The filters are not
    /// written: what a filter says (`top 10`, `>avg`) is no `where` (DESIGN.md §11.64).
    /// </summary>
    [JsonRpcMethod("soro/table/sortToBook")]
    public object? TableSortToBook(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc || book.FindTable(p.GetProperty("table").GetString() ?? "") is not { } table) return null;
        if (!doc.Views.TryGetValue(table.Name, out var view) || view.SortColumn is not { } c || c < 0 || c >= table.Shown.Count)
            return No($"'{table.Name}' is not sorted here: sort it by a column first");
        // (The lines are those of the book that was calculated: one typed since is waited for.)
        if (Behind(doc) is { } behind) return No(behind);
        string name = table.Shown[c].Name;
        if (name.Length == 0 || name.Any(ch => char.IsWhiteSpace(ch) || ch == ',')) return No($"the column '{name}' cannot be named in a `sort` line");
        if (GridEditor.Elsewhere(book, table) is { } elsewhere) return No(elsewhere);
        var decl = table.Decl;
        var keys = new List<(string Name, bool Descending)> { (name, view.Descending) };
        keys.AddRange(decl.Sort.Where(k => k.Name != name));
        string sort = "sort " + string.Join(", ", keys.Select(k => Soro.Syntax.BookParser.Said(k.Name) + (k.Descending ? " desc" : "")));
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

    static void Look(Document doc, TableData table, TableFilter view) => doc.Look(table, view);

    /// <summary>What a column of a table of the book holds, for the list its filter chooses from: of the rows the other columns' filters let through.</summary>
    [JsonRpcMethod("soro/table/values")]
    public async Task<object?> TableValues(JsonElement p)
    {
        if (await Asked(p) is not { Book: { } book } doc || book.FindTable(p.GetProperty("table").GetString() ?? "") is not { } table) return null;
        var (values, complete) = book.ValuesOf(table, p.GetProperty("column").GetInt32(), doc.Views.TryGetValue(table.Name, out var view) ? view.Filters : []);
        // (`shown`: what stands in the list for a value the table masks. The value itself is what the filter asks for.)
        var of = p.GetProperty("column").GetInt32() is var at && at >= 0 && at < table.Shown.Count ? table.Shown[at] : null;
        return new { values = values.Select(v => new { value = v.Value, count = v.Count, shown = of == null ? null : book.ListedAs(table, v.Value, of) }), complete };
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
                    // (Both are as the pivot says of its column: what it masks is hidden in them alike.)
                    Value v;
                    if (filtered == null || c < level) v = book.GetCell(over, r, same[c]!);
                    else if (seen is var (part, at) && part.Find(same[c]!.Name) is { } there) v = book.GetCell(part, at, there);
                    else { cells[c] = ""; continue; }
                    cells[c] = book.Shown(t, v, t.Shown[c]);
                    if (v is ErrorValue e) (errors ??= [])[c] = $"{e.Code}: {book.Hidden(e.Message)}";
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
        var subsets = t.Columns.Where(c => c.Decl?.Subset == true).ToList();
        var names = new List<string?>(Math.Max(count, 0));
        var told = new List<string[]>(Math.Max(count, 0));
        for (int r = from; r < from + count; r++)
        {
            var cells = new string[t.Shown.Count];
            Dictionary<int, string>? errors = null;
            for (int c = 0; c < cells.Length; c++)
            {
                var v = book.GetCell(t, r, t.Shown[c]);
                cells[c] = book.Shown(t, v, t.Shown[c]);
                if (v is ErrorValue e) (errors ??= [])[c] = $"{e.Code}: {book.Hidden(e.Message)}";
            }
            // (`mark`: the row is bookmarked. Asked for the rows in view alone: nothing goes over the table for it.)
            // (`number`: the row's place in the table, as the grid counts it down the left. `line` is where it is written in
            // its file, for the grid to bookmark it by; it starts again in each file and skips the lines a table leaves out,
            // so it is said as `place` (`web.log:120`) when the number is pointed at, not counted with.)
            // (`markBy`, of a marked row: whether a `mark at` names it, which the preview can take away, and the conditions
            // that mark it, which only the book changes: the preview says them, and goes to their lines.)
            // (`markBy.line`: the line of the book that bookmarks it, `mark NAME = ROW` or `mark at …`: a press on the ★
            // goes there. Of a book taken in with `use`, the `use` line.)
            bool marked = marks && book.IsMarked(t, r);
            object? markBy = null;
            if (marked && book.WhyMarked(t, r) is var (named, by))
                markBy = new { named, names = named ? book.MarkNames(t, r) : [], line = NamedLine(book, t, r, named), by = by.Select(m => new { text = m.Condition!.Text, line = book.LineOf(m.At) }).ToArray() };
            // (`of`: the lines of the book whose condition keeps the row, a `subset` it is one of and a `mark where` that
            // stars it: the editor's cursor on such a line marks the row in the preview. Left out of a row of none.
            // DESIGN.md §11.474.)
            var kept = subsets.Where(c => book.GetCell(t, r, c) is BoolValue { B: true }).Select(c => book.LineShown(c.Decl!.At))
                .Concat(marked && book.WhyMarked(t, r) is var (_, conditions) ? conditions.Select(m => book.LineShown(m.At)) : []).Where(line => line > 0).Distinct().ToArray();
            names.Add(book.RowNamed(t, r));
            told.Add(cells);
            rows.Add(new Row(book.RowPlace(t, r) is { } place ? place.Line + 1 : r + 1, (looked ? t.SourceRow(r) : r) + 1, book.PlaceName(t, r), cells, errors, states.GetValueOrDefault(r), marked, markBy, At(r), kept.Length > 0 ? kept : null));
        }
        // (`was`, of a row that has a name: the cells its data changed since the reader last looked, by the column's
        // place, each with what it showed then; `fresh`: the row is new since. Held against the rows as they were told
        // here before: DESIGN.md §11.478.)
        if (shownIn.Watched.Rows(t.Name, [.. t.Shown.Select(c => c.Name)], names, told, whole: !looked && from == 0 && count == t.RowCount) is { } changed)
            for (int i = 0; i < rows.Count; i++)
                if (changed[i] is var (was, fresh) && (was != null || fresh)) rows[i] = (Row)rows[i] with { was = was, fresh = fresh ? true : null };
        return new { from, total = t.RowCount, table = t.Name, rows, files = files.Select(f => new { path = f.Path, read = ReadIn(f.Path, f.Tree) }).ToArray() };
    }

    // A row of a table as the grid is told it (see TableRows).
    sealed record Row(int line, int number, string? place, string[] cells, Dictionary<int, string>? errors, string? state, bool mark, object? markBy, int[]? at, int[]? of,
        Dictionary<int, string>? was = null, bool? fresh = null);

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
        var (rows, right) = RowsUnder(book, source, behind, columns, 200);
        // (`columns`: which of the columns the table shows each is, for a cell to be gone to where it is written.)
        return new { source = source.Name, header = columns.Select(c => source.Shown[c].Name).ToArray(), columns, right, total = behind.Length, all, rows };
    }

    /// <summary>
    /// The rows the number a quote of a page came to is of (`quote`: what stands between `{{` and `}}`), as the page
    /// shows them under the number when it is pressed: as the rows under an opened row of a pivot are told, the columns
    /// their table shows, at most <see cref="Workbook.MostRowsOfQuote"/> of them (`total`: how many there are), and
    /// `said`, the aggregate that went over them as it is written. Null: a quote of no such rows. DESIGN.md §11.475.
    /// </summary>
    [JsonRpcMethod("soro/quote/rows")]
    public async Task<object?> QuoteRows(JsonElement p)
    {
        if (await Asked(p) is not { Book: { } book } || !p.TryGetProperty("quote", out var asked) || asked.GetString() is not { } quote
            || book.RowsOfQuote(quote) is not var (source, behind, said, held)) return null;
        int[] columns = [.. Enumerable.Range(0, source.Shown.Count)];
        var (rows, right) = RowsUnder(book, source, behind, columns, Workbook.MostRowsOfQuote);
        // (`held`: of a `max` or a `min`, how many of the first rows hold it.)
        return new { said, source = source.Name, header = columns.Select(c => source.Shown[c].Name).ToArray(), columns, right, total = behind.Length, held, rows };
    }

    /// <summary>
    /// The rows a check is of (`check`: its place among the checks of the book as the preview has them), as those of a
    /// quote are told: the rows a check under a table does not hold for, the rows a claim at the margin counted. Null:
    /// a check of no such rows. DESIGN.md §11.476.
    /// </summary>
    [JsonRpcMethod("soro/check/rows")]
    public async Task<object?> CheckRows(JsonElement p)
    {
        if (await Asked(p) is not { Book: { } book } || !p.TryGetProperty("check", out var asked) || !asked.TryGetInt32(out int check)
            || book.RowsOfCheck(check) is not var (source, behind, said, held)) return null;
        int[] columns = [.. Enumerable.Range(0, source.Shown.Count)];
        var (rows, right) = RowsUnder(book, source, behind, columns, Workbook.MostRowsOfQuote);
        return new { said, source = source.Name, header = columns.Select(c => source.Shown[c].Name).ToArray(), columns, right, total = behind.Length, held, rows };
    }

    // Some rows of a table as they are told under what they stand behind (a row of a pivot, a number of a page): the
    // first `most` of them, of each the cells of these of the columns the table shows; and which columns hold numbers.
    (List<object> Rows, bool[] Right) RowsUnder(Workbook book, TableData source, int[] behind, int[] columns, int most)
    {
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
                cells[c] = book.Shown(source, v, source.Shown[columns[c]]);
                // Numbers line up on the right: told by the first cell of the column that holds something.
                if (!seen[c] && v is not EmptyValue) { seen[c] = true; right[c] = v is NumberValue; }
            }
            bool marked = marks && book.IsMarked(source, r);
            object? markBy = null;
            if (marked && book.WhyMarked(source, r) is var (byName, by))
                markBy = new { named = byName, names = byName ? book.MarkNames(source, r) : [], line = NamedLine(book, source, r, byName), by = by.Select(m => new { text = m.Condition!.Text, line = book.LineOf(m.At) }).ToArray() };
            rows.Add(new { row = r, line = book.RowPlace(source, r) is { } place ? place.Line + 1 : r + 1, number = rows.Count + 1, place = book.PlaceName(source, r), cells, mark = marked, markBy });
        }
        return (rows, right);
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
            return new { values = values.Select(v => new { value = v.Value, count = v.Count, shown = book.ListedAs(source, v.Value, source.Shown[columns[column]]) }), complete };
        }
        // (Another column's condition that cannot be read: the values of every row are listed.)
        catch (ArgumentException)
        {
            var (values, complete) = book.ValuesAmong(source, behind, columns[column], []);
            return new { values = values.Select(v => new { value = v.Value, count = v.Count, shown = book.ListedAs(source, v.Value, source.Shown[columns[column]]) }), complete };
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

    int? ReadIn(string file, CsvTree tree) => _stores.Values.FirstOrDefault(s => string.Equals(s.Path, file, Workbook.PathComparison)) is { } store
        ? store.VersionOf(tree) : null;

    // Whether a file is open as text, and not in a grid: a change of it is an edit of its text.
    bool AsText(string file) => _sheets.Values.Any(s => string.Equals(s.Path, file, Workbook.PathComparison))
        && !_stores.Values.Any(s => string.Equals(s.Path, file, Workbook.PathComparison));

    bool TooLargeToHand(string file)
    {
        long size = _stores.Values.FirstOrDefault(s => string.Equals(s.Path, file, Workbook.PathComparison))?.Size
            ?? (File.Exists(file) ? new FileInfo(file).Length : 0);
        return size > _large;
    }

    public const string TooLarge = "{0} is too large for the book to read from its grid: a change made here would not show in the preview until the file is saved. Change it in the file's own grid, and save it.";

    // Why a change is not made: it changes a part of a statement of an open book that is written over several lines
    // (GridEditor.OverSeveralLines), told by the book each edit is of. Null: it may be made.
    string? OverSeveralLines(GridChange change)
    {
        foreach (var file in change.Edits.Select(e => e.File).Concat(change.Cuts.Select(c => c.File)).Distinct(Workbook.PathComparer))
            if (_documents.Values.FirstOrDefault(d => d.Book != null && string.Equals(d.Path, file, Workbook.PathComparison)) is { Book: { } book } doc
                && GridEditor.OverSeveralLines(book, doc.Path, change) is { } why) return why;
        return null;
    }

    object Answer(GridChange change)
    {
        var inGrid = change.Ops.Select(o => o.File).Distinct(Workbook.PathComparer).Where(f => !AsText(f)).ToHashSet(Workbook.PathComparer);
        // A file the book reads from the disk, not from its grid (too large to be handed over: see OpenTree), would take
        // a change into its grid and not show it here until it is saved: it is changed in its own grid, where it shows.
        if (change.Ok && inGrid.FirstOrDefault(TooLargeToHand) is { } large) return Answer(GridChange.Refuse(string.Format(TooLarge, Path.GetFileName(large))));
        // (A file read out of an archive is a copy: changed, the change would be lost, and the archive stays. §11.224.)
        if (change.Ok && change.Edits.Select(e => e.File).Concat(change.Cuts.Select(c => c.File)).Concat(change.Ops.Select(o => o.File)).FirstOrDefault(Packed.IsUnpacked) is { } packed)
            return Answer(GridChange.Refuse(Packed.NotWritten(packed)));
        if (change.Ok && OverSeveralLines(change) is { } several) return Answer(GridChange.Refuse(several));
        return new
        {
            ok = change.Ok,
            message = change.Message,
            // (Lines taken out: from the start of the first to the start of the one after the last.)
            files = change.Edits.Select(e => (e.File, Edit: new { startLine = e.Line, startCharacter = e.Start, endLine = e.Line, endCharacter = e.End, text = e.Text }))
                .Concat(change.Cuts.Select(c => (c.File, Edit: new { startLine = c.First, startCharacter = 0, endLine = c.Last + 1, endCharacter = 0, text = "" })))
                .Where(e => !inGrid.Contains(e.File))
                .GroupBy(e => e.File, Workbook.PathComparer).Select(g => new
                {
                    uri = UriOfFile(g.Key),
                    edits = g.Select(e => e.Edit).ToArray(),
                }).ToArray(),
            stores = change.Ops.Where(o => inGrid.Contains(o.File)).GroupBy(o => o.File, Workbook.PathComparer).Select(g => new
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
        if (Behind(doc) is { } behind) return Answer(GridChange.Refuse(behind));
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
        // (By the row of the file, above, a cell is typed whatever the book is at; here by the lines of the book.)
        if (Behind(doc) is { } behind) return Answer(GridChange.Refuse(behind));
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
        if (Behind(doc) is { } behind) return Answer(GridChange.Refuse(behind));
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
        if (Behind(doc) is { } behind) return Answer(GridChange.Refuse(behind));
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
        if (around != null && !book.HasMarks(table)) return new { ok = false, message = $"'{table.Name}' marks no rows: write `mark where CONDITION` or `mark at FILE:LINE` under it, or mark a row here (the right button on it)." };
        // (The book marks rows, none of them of this table: shown alone they are an empty grid, which says nothing.)
        if (around != null && before?.Around == null && book.MarkedRows(table).Length == 0) return new { ok = false, message = $"No row of '{table.Name}' is marked: the rows shown stay as they are." };
        // (`row`: the row selected, as it was shown. `at`: where it is shown then, or, when it is not among them, the row
        // nearest to it in the table; none: null. DESIGN.md §11.377.)
        int selected = Selected(doc, book, table, p);
        Look(doc, table, new TableFilter(table.RowCount, before?.Filters ?? [], before?.SortColumn, before?.Descending ?? false, around));
        await Republish(doc);
        // (An outline is shown as the pivot itself, with rows left out.)
        int shown = doc.Outlined(book, table) is { } outline ? table.RowCount - outline.Hidden.Length : doc.Looked(book, table).RowCount;
        int? at = ShownAt(doc, book, table, selected, nearest: true);
        return new { ok = true, message = around == null ? "" : $"{book.MarkedRows(table).Length:N0} rows are marked; {shown:N0} of {table.RowCount:N0} rows are shown", rows = shown, total = table.RowCount, at };
    }

    /// <summary>
    /// The edit of the book that bookmarks a row of a table from its preview, or takes its bookmark away. See
    /// GridEditor.Mark. With `name`: bookmarked with that name (`mark NAME = TABLE["FILE:LINE"]`, GridEditor.MarkNamed).
    /// </summary>
    [JsonRpcMethod("soro/table/mark")]
    public object? TableMark(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, doc) || book.FindTable(t.Name) is not { } named) return null;
        if (Behind(doc) is { } behind) return Answer(GridChange.Refuse(behind));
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
        var reading = _documents.Values.Where(d => d.Book is { } book && book.DataFiles.Contains(store.Path, Workbook.PathComparer)).ToList();
        if (reading.Count == 0)
            return new { ok = false, message = $"No book that is open reads {Path.GetFileName(store.Path)}: a bookmark is a line of a book. Open its book (or make one: the Σ at the top right), then mark the row." };
        // A row that is marked: of the books that mark it. One that is not: of those that read the file.
        var marking = reading.Where(d => _fileMarks.TryGetValue(d.Uri, out var byFile) && byFile.Any(f => string.Equals(f.Key, store.Path, Workbook.PathComparison) && f.Value.ContainsKey(line))).ToList();
        var among = marking.Count > 0 ? marking : reading;
        var doc = asked != null ? among.FirstOrDefault(d => d.Uri == asked) : among.Count == 1 ? among[0] : null;
        if (doc == null)
            return new { ok = true, message = "", choose = among.Select(d => new { uri = d.Uri, name = Path.GetFileName(d.Path) }).ToArray() };
        if (Behind(doc) is { } behind) return Answer(GridChange.Refuse(behind));
        return Answer(GridEditor.MarkFile(doc.Book!, PathOf(doc.Uri), doc.Text, store.Path, line));
    }

    /// <summary>
    /// The next marked row of a table as it is looked at, after a row (`back`: before it); -1 when there is none.
    /// `named`: of the rows a `mark at` names alone (bookmarked by hand, DESIGN.md §11.71).
    /// </summary>
    [JsonRpcMethod("soro/table/nextMark")]
    public object? TableNextMark(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, doc)) return null;
        int from = p.GetProperty("row").GetInt32();
        bool back = p.TryGetProperty("back", out var b) && b.ValueKind == JsonValueKind.True;
        bool named = p.TryGetProperty("named", out var n) && n.ValueKind == JsonValueKind.True;
        // With the marked rows, which of how many the row gone to is, for the preview to say (`3 / 12`); none further
        // that way: the row stays, and the count is said.
        int[] marked = InSight(doc, book, t, named ? NamedAsLooked(book, t) : MarkedAsLooked(book, t));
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
    // The line of the book that bookmarks a row (as a condition's line is said); null: none names it.
    static int? NamedLine(Workbook book, TableData t, int row, bool named) =>
        named && book.MarksNaming(t, row) is [var first, ..] ? book.LineShown(first.At) : null;

    // Of a pivot laid out as an outline, the rows are those of the pivot itself, and those the look leaves out are not gone
    // to: they are not on the page. (Code review of 2026-12-22, 10.)
    static int[] InSight(Document doc, Workbook book, TableData t, int[] rows) =>
        doc.Outlined(book, t) is { Hidden: { Length: > 0 } hidden } && hidden.ToHashSet() is var left ? [.. rows.Where(r => !left.Contains(r))] : rows;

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
        if (TableOf(p) is not var (book, t, doc)) return null;
        const int most = 1000;
        int[] marked = InSight(doc, book, t, MarkedAsLooked(book, t));
        // (`named`: those of them a `mark at` names, drawn in their own color. Few, as they are each written by hand.)
        int[] named = InSight(doc, book, t, NamedAsLooked(book, t));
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

    /// <summary>
    /// The first row of a table (as the reader looks at it) that the condition written on a line of the book keeps: a
    /// `subset` the row is one of, a `mark where` that stars it; `row` -1 when the line is no such line of the table,
    /// or keeps no row. (The editor's cursor on that line: the preview goes to the row when none it keeps is in sight.
    /// A line that is neither is answered at once, no row looked at: this is asked each time the cursor moves.
    /// DESIGN.md §11.474.)
    /// </summary>
    [JsonRpcMethod("soro/table/keptBy")]
    public object? TableKeptBy(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, _)) return null;
        int line = p.GetProperty("line").GetInt32();
        var subset = t.Columns.FirstOrDefault(c => c.Decl?.Subset == true && book.LineShown(c.Decl.At) == line);
        bool marks = subset == null && book.MarksUnder(t).Any(m => m.Condition != null && book.LineShown(m.At) == line);
        if (subset == null && !marks) return new { row = -1 };
        for (int r = 0; r < t.RowCount; r++)
            if (subset != null ? book.GetCell(t, r, subset) is BoolValue { B: true }
                : book.IsMarked(t, r) && book.WhyMarked(t, r).Conditions.Any(m => book.LineShown(m.At) == line)) return new { row = r };
        return new { row = -1 };
    }

    /// <summary>The lines taken out for rows of a table deleted in its preview (as the reader looks at it). See GridEditor.DeleteRows.</summary>
    [JsonRpcMethod("soro/table/deleteRows")]
    public object? TableDeleteRows(JsonElement p)
    {
        if (TableOf(p) is not var (book, t, doc)) return null;
        if (Behind(doc) is { } behind) return Answer(GridChange.Refuse(behind));
        return Answer(GridEditor.DeleteRows(book, PathOf(doc.Uri), doc.Text, t, p.GetProperty("firstRow").GetInt32(), p.GetProperty("lastRow").GetInt32()));
    }

    /// <summary>The edit that adds a table to the book, by its name, and the CSV file to make for it (`create`; null: it is there). See GridEditor.NewTable.</summary>
    [JsonRpcMethod("soro/table/new")]
    public object? TableNew(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc) return null;
        var (change, create) = Behind(doc) is { } behind ? (GridChange.Refuse(behind), null) : GridEditor.NewTable(book, PathOf(doc.Uri), doc.Text, p.GetProperty("name").GetString() ?? "");
        var answer = Answer(change);
        return new { ok = change.Ok, message = change.Message, files = ((dynamic)answer).files, create = create == null ? null : new Uri(create).AbsoluteUri };
    }

    /// <summary>The edit of the book's text that gives a table its `stripes` line (`shade` null: takes the line away). See StripesEditor.</summary>
    [JsonRpcMethod("soro/table/stripes")]
    public object? TableStripes(JsonElement p)
    {
        if (Find(p) is not { Book: { } book } doc) return null;
        if (Behind(doc) is { } behind) return No(behind);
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
        // The book's, under `book`; and none yet: written there (under a `book` line of its own, where the book has none).
        int title = Array.FindIndex(lines, line => line.StartsWith("book ", StringComparison.Ordinal) || line == "book");
        if (title < 0) return Write(0, "book\n  ", ChartLooks.Standard, "", insert: true);
        for (int i = title + 1; i < lines.Length && (lines[i].Length == 0 || char.IsWhiteSpace(lines[i][0])); i++)
            if (lines[i].Length > 0 && said.Match(lines[i]) is { Success: true } whole) return Write(i, whole.Groups[1].Value, whole.Groups[3].Value, whole.Groups[4].Value);
        // (After the title, and after what of the look is said there already, so that `colors` and `style` stand together.)
        int put = title + 1;
        while (put < lines.Length && System.Text.RegularExpressions.Regex.IsMatch(lines[put], @"^\s+(colors|style)\s")) put++;
        return Write(put, "  ", ChartLooks.Standard, "", insert: true);
    }

    /// <summary>
    /// Solves a `solve` of the book (see Solver), and answers with the edits of its text that write the values found:
    /// lines from `startLine` (from 0) up to `endLine`, not with it, replaced by `text`. `report`: what it came to, in words.
    /// </summary>
    [JsonRpcMethod("soro/solve")]
    public async Task<object?> Solve(JsonElement p, CancellationToken cancel)
    {
        if (Find(p) is not { } doc) return null;
        string? name = p.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
        // (Of the text as it stands now, in books of its own, away from where the messages are read: a solve has no
        // limit of time, and every message waited for it. DESIGN.md §11.181. The editor may give it up ($/cancelRequest):
        // nothing is written then. §11.215.)
        string text = doc.Text, dir = doc.Dir;
        var result = await Task.Run(() => Solver.Solve(text, dir, name, stop: cancel), CancellationToken.None);
        // (Typed in meanwhile: the lines the values would be written on may be other lines now. Nothing is written.)
        if (doc.Text != text)
        {
            const string changed = "The book was changed while it was solved: nothing is written. Solve again.";
            return new { ok = false, status = result.Status, message = changed, report = changed, edits = Array.Empty<object>() };
        }
        var was = text.Replace("\r\n", "\n").Split('\n');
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
        if (Behind(doc) is { } behind) return No(behind);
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
        if (TableOf(p) is not var (book, t, doc)) return null;
        if (Behind(doc) is { } behind) return Answer(GridChange.Refuse(behind));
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
            var tree = OpenTree(file) ?? CsvTree.Read(book.ReadFile(file), Path.GetExtension(file));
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
}
