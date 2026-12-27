using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Soro.Syntax;
using StreamJsonRpc;

namespace Soro.Lsp;

// What the editor asks of a book's text: fixes, lenses, symbols, where a name is defined, renaming it.
public sealed partial class Server
{
    // ---- the editor ----

    /// <summary>
    /// The quick fixes of the findings the editor asks about (the light bulb on a line of the book): each fix of each, as
    /// the book's text now stands. A fix whose text the line no longer says is not offered (DESIGN.md §3.44). And what
    /// the place the cursor is at can be made into, whether or not anything is found wrong there (DESIGN.md §11.484).
    /// </summary>
    [JsonRpcMethod("textDocument/codeAction")]
    public async Task<object> CodeAction(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString() ?? "";
        if (await Settled(uri) is not { } doc || doc.Book is not { } book) return Array.Empty<object>();
        string text;
        lock (doc) text = doc.Text;
        var lines = text.Split('\n');
        var actions = new List<object>();
        // What the place can be made into (the light bulb on a line with no finding too): the condition of an aggregate
        // the cursor is in, a subset of its table, said by its name wherever the book writes the same (Refactor.SubsetOf).
        // A name made up for it is asked for at once (`soro.renameAt`: the editor's own rename, on the new line).
        if (p.TryGetProperty("range", out var range) && Refactor.SubsetOf(book, Path.GetFullPath(doc.Path), text,
                range.GetProperty("start").GetProperty("line").GetInt32(), range.GetProperty("start").GetProperty("character").GetInt32()) is { } subset)
        {
            // (No `command` where there is none: left out, not null. See Completion.)
            var action = new Dictionary<string, object>
            {
                ["title"] = subset.Title, ["kind"] = "refactor.extract",
                ["edit"] = new { changes = new Dictionary<string, object> { [doc.Uri] = subset.Edits.Select(e => new { range = new { start = new { line = e.Line, character = e.Start }, end = new { line = e.Line, character = e.End } }, newText = e.Text }).ToArray() } },
            };
            if (subset.MadeUp) action["command"] = new { title = "Rename", command = "soro.renameAt", arguments = new object[] { doc.Uri, subset.NameLine, subset.NameStart } };
            actions.Add(action);
        }
        if (!p.TryGetProperty("context", out var context) || !context.TryGetProperty("diagnostics", out var asked)) return actions;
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
                        edit = new { changes = new Dictionary<string, object> { [UriOfFile(Path.GetFullPath(doc.Path))] = edits } },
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
            if (value != null) Lens(book.LineOf(v.At), value is ErrorValue e ? $"✗ {e.Code}" : "= " + book.Shown(value, v.Name));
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
        // A page: what it quotes of the book and whether what it claims holds (pressed, its tab is shown), and what
        // writes it out to hand on: a page is the part of a book that leaves it, and whether its numbers stand is asked
        // of it before it does. (One that quotes nothing says so: its numbers are typed, and nothing holds them.)
        foreach (var page in book.Decl.Pages)
        {
            var (quotes, unanswered, claims, held, less, nothing) = book.PageSays(page);
            var says = new List<string> { quotes == 0 ? "quotes nothing of the book" : Count(quotes, "quote") };
            if (unanswered > 0) says.Add($"⚠ {unanswered:N0} not answered");
            if (claims > 0)
                says.Add(held == claims ? $"✓ {(claims == 1 ? "its claim holds" : $"all {claims:N0} claims hold")}{(less + nothing > 0 ? $" ({less + nothing:N0} may say less: ✓? –)" : "")}"
                    : $"✗ {claims - held:N0} of {Count(claims, "claim")} {(claims - held == 1 ? "does" : "do")} not hold");
            Lens(book.LineOf(page.At), string.Join(" · ", says), "soro.showTable", uri, page.Name);
            Lens(book.LineOf(page.At), "Export…", "soro.export", null!, null!, page.Name);
        }
        // A chart: what it draws (pressed, its tab is shown), and its kind with how to change it: the keys that turn it
        // to the one before and the one after, and, pressed, a list of the kinds to choose from. (The kinds are not all
        // written over the line: there will be more of them than a line holds. As Kakiwari says its theme.)
        foreach (var d in book.Decl.Charts)
        {
            if (book.Charts.FirstOrDefault(c => c.Name == d.Name) is { } drawn)
                Lens(book.LineOf(d.At), $"{Count(drawn.Categories.Count, "place")} × {drawn.Series.Count:N0} series", "soro.showTable", uri, d.Name);
            Lens(book.LineOf(d.At), d.KindAt == null ? "Kind: not said · choose…" : $"Kind: {d.Kind} · Ctrl+Shift+↑/↓ to change · choose…", "soro.chooseChartKind", uri, book.LineOf(d.At) - 1,
                KindsOf(d).Select(k => new { name = k, says = ChartKindSays.GetValueOrDefault(k, "") }).ToArray());
        }
        // Over a `colors` and a `style` line (the book's, or a chart's own): the set it says, and how to change it.
        var written = doc.Text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < written.Length; i++)
        {
            var said = Regex.Match(written[i], @"^\s*(colors|style)\s+(\p{L}+)\s*(//.*)?$");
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
                ? (c.Tells == Telling.Nothing ? "– holds, and tells nothing of the data: " : c.Tells == Telling.Less ? "✓? holds, and may say less than it is meant to: " : "✓ ") + (c.Table == null ? "holds" : $"holds for {Count(c.Rows, "row")}")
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
        // (Of this book: what a book used writes is in that book's outline.)
        foreach (var v in book.Decl.Values.Where(v => book.LineOf(v.At) > 0)) symbols.Add((book.LineOf(v.At), Symbol(v.Name, v.Formula.Text, 14 /* constant */, book.LineOf(v.At))));
        foreach (var t in book.Decl.Tables.Where(t => book.LineOf(t.At) > 0))
        {
            var columns = t.Cols.Select(c => Symbol(c.Name, c.Formula?.Text ?? c.TypeText ?? "", c.Formula == null ? 8 /* field */ : 12 /* function */, book.LineOf(c.At)));
            var detail = t.IsPivot ? $"pivot from {t.SourceTable}" : t.SourceFile ?? t.SourceTable ?? "";
            symbols.Add((book.LineOf(t.At), Symbol(t.Name, detail, 5 /* class */, book.LineOf(t.At), columns)));
        }
        return symbols.OrderBy(s => s.Line).Select(s => s.Symbol).ToArray();
    }

    /// <summary>
    /// From a name to where it is written: a table, a view, a chart, a value, a check or a scenario to its line; a column
    /// (`月次.実績`, or a name alone under a table, or under what is made from one) to its `col` or `key` line,
    /// or, of a text read by a pattern, to its name in the pattern (`(?<時刻>…)`: the name itself).
    /// </summary>
    [JsonRpcMethod("textDocument/definition")]
    public async Task<object?> Definition(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString()!;
        if (await Settled(uri) is not { } doc || doc.Book is not { } book) return null;
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n');
        // (The book a `use` line names, from anywhere on the line: its top. DESIGN.md §11.232.)
        int row = p.GetProperty("position").GetProperty("line").GetInt32();
        if (row < lines.Length && book.Decl.Uses.FirstOrDefault(u => book.LineOf(u.At) == row + 1) is { At: not null } use && book.UsedPath(use.Written) is { } usedPath && File.Exists(usedPath))
            return new { uri = new Uri(usedPath).AbsoluteUri, range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 0 } } };
        if (NameAt(book, lines, p.GetProperty("position")) is not { Place: var place }) return null;
        // (Of a book used: the place in that book.)
        var there = place.File is { } file && book.Tree.Used.TryGetValue(file, out var used) ? used.Text.Replace("\r\n", "\n").Split('\n') : lines;
        return new
        {
            uri = place.File is { } other ? new Uri(other).AbsoluteUri : uri,
            range = place.From < 0 ? LineRange(there, place.Line)
                : new { start = new { line = place.Line - 1, character = place.From }, end = new { line = place.Line - 1, character = place.To } },
        };
    }

    /// <summary>
    /// Where the book says the name at a place: a column's, or one the book gives (a value, a mark, a named check, a
    /// table, a chart, a fit), the line that declares it among them. What F2 would change (DESIGN.md §11.484).
    /// </summary>
    [JsonRpcMethod("textDocument/references")]
    public async Task<object> References(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString()!;
        if (await Settled(uri) is not { } doc || doc.Book is not { } book) return Array.Empty<object>();
        var at = p.GetProperty("position");
        return Refactor.Said(book, doc.Text, at.GetProperty("line").GetInt32(), at.GetProperty("character").GetInt32())
            .Select(m => new { uri = doc.Uri, range = new { start = new { line = m.Line, character = m.Start }, end = new { line = m.Line, character = m.End } } }).ToArray();
    }

    /// <summary>The same places, marked in the text while the cursor is on the name.</summary>
    [JsonRpcMethod("textDocument/documentHighlight")]
    public async Task<object> DocumentHighlight(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString()!;
        if (await Settled(uri) is not { } doc || doc.Book is not { } book) return Array.Empty<object>();
        var at = p.GetProperty("position");
        return Refactor.Said(book, doc.Text, at.GetProperty("line").GetInt32(), at.GetProperty("character").GetInt32())
            .Select(m => new { range = new { start = new { line = m.Line, character = m.Start }, end = new { line = m.Line, character = m.End } }, kind = 1 }).ToArray();
    }

    static Names.Named? NameAt(Workbook book, string[] lines, JsonElement position) => Names.At(book, lines, position.GetProperty("line").GetInt32(), position.GetProperty("character").GetInt32());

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
        if (named is not { Of: not null } && (named == null || !NameOfBook(book, named)))
            throw new LocalRpcException(named == null ? "Only a name can be renamed here: a column's, or one the book gives (a value, a table, a chart, a check)."
                : $"'{named.Word}' is not a name this renames: a column's, or one the book gives (a value, a mark, a named check, a table, a chart, a fit).") { ErrorCode = -32803 };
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
        if (change.Ok && OverSeveralLines(change) is { } several) change = GridChange.Refuse(several);
        if (!change.Ok) throw new LocalRpcException(change.Message.Length > 0 ? change.Message : "Nothing is renamed.") { ErrorCode = -32803 };
        // (A file open as a text, or not open, is changed by the edit; one held in its own grid is not: there it is the
        // grid's, and is changed there, as `soro/rename` says.)
        if (change.Ops.FirstOrDefault(o => _stores.Values.Any(s => string.Equals(s.Path, o.File, Workbook.PathComparison))) is { } held)
            throw new LocalRpcException($"{Path.GetFileName(held.File)} is open in its own grid: rename the column from the book's preview.") { ErrorCode = -32803 };
        return new
        {
            changes = change.Edits.GroupBy(e => e.File, Workbook.PathComparer).ToDictionary(g => UriOfFile(g.Key),
                g => g.Select(e => new { range = new { start = new { line = e.Line, character = e.Start }, end = new { line = e.Line, character = e.End } }, newText = e.Text }).ToArray()),
        };
    }

    /// <summary>The rename of `textDocument/rename`, answered as a change of the preview is (files, stores: see Answer).</summary>
    [JsonRpcMethod("soro/rename")]
    public async Task<object?> RenameColumn(JsonElement p) => await Renamed(p) is { } change ? Answer(change) : null;

    // Whether a name is one of the book's own that is renamed as a whole (GridEditor.RenameName): a value, a mark, a
    // named check, a table, a pivot, a view, a chart, a fit, whose line the name leads to. (Not a column, which is its
    // table's; not a name of a book this one uses: that is renamed there.)
    static bool NameOfBook(Workbook book, Names.Named named) =>
        named.Of == null && named.Place.File == null && GridEditor.SaidAt(book, named.Word) is { } at && book.LineOf(at) == named.Place.Line;

    async Task<GridChange?> Renamed(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString()!;
        if (await Settled(uri) is not { } doc || doc.Book is not { } book) return null;
        if (Behind(doc) is { } behind) return GridChange.Refuse(behind);
        var named = NameAt(book, doc.Text.Replace("\r\n", "\n").Split('\n'), p.GetProperty("position"));
        // (A name the book gives, `value total = …`, `mark 最初 = …`, `table 明細 …`, `chart 推移 …`, `check 残り無し …`:
        // on its line and wherever the book says it, as soro_proposeBook's `rename` does.)
        if (named != null && NameOfBook(book, named)) return GridEditor.RenameName(book, PathOf(doc.Uri), doc.Text, named.Word, p.GetProperty("newName").GetString() ?? "");
        if (named is not { Of: { } of } || book.FindTable(of.Name) is not { } table) return GridChange.Refuse("Only a name can be renamed here: a column's, or one the book gives (a value, a table, a chart, a check).");
        return GridEditor.Rename(book, PathOf(doc.Uri), doc.Text, table, named.Word, p.GetProperty("newName").GetString() ?? "");
    }
}
