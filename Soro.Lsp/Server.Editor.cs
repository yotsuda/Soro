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
    /// A name at a place of the book: the word (Line from 0, Start..End), where it is written (Place), and, when it is
    /// a column, the table that has it (Of: the one it is written under, of the tables it is made from).
    /// </summary>
    sealed record Named(int Line, int Start, int End, string Word, Place Place, TableDecl? Of);

    /// <summary>
    /// Where a name is gone to: a line (from 1), whole; or, From and To given, the characters From..To of it. File: of a
    /// book this one uses, its whole path (null: this book).
    /// </summary>
    readonly record struct Place(int Line, int From = -1, int To = -1, string? File = null);

    static Named? NameAt(Workbook book, string[] mine, JsonElement position)
    {
        int at = position.GetProperty("line").GetInt32(), character = position.GetProperty("character").GetInt32();
        if (at >= mine.Length) return null;
        var text = mine[at];
        // (A statement of a book used: its line there, and the lines of that book to look under it in. DESIGN.md §11.232.)
        Place PlaceOf(Statement s, int from = -1, int to = -1) =>
            book.Tree.UsedAt(s) is var (_, path, line) ? new Place(line, from, to, path) : new Place(book.LineOf(s), from, to);
        int LineIn(Statement s) => book.Tree.UsedAt(s) is var (_, _, line) ? line : book.LineOf(s);
        string[] LinesOf(Statement s) => book.Tree.UsedAt(s) is var (_, path, _) ? book.Tree.Used[path].Text.Replace("\r\n", "\n").Split('\n') : mine;
        static bool Part(char c) => char.IsLetterOrDigit(c) || c == '_';
        int start = Math.Min(character, text.Length), end = start;
        while (start > 0 && Part(text[start - 1])) start--;
        while (end < text.Length && Part(text[end])) end++;
        if (end == start) return null;
        var word = text[start..end];
        // A name with ( after it is a function: it is written nowhere in the book.
        if (end < text.Length && text[end] == '(') return null;
        var decl = book.Decl;
        // Of a page and an `about`, only what is asked in {{ }} says names of the book: the rest is words.
        bool inText = BookParser.InText(mine)[at] && !BookParser.IsText(text);
        int opened = text.LastIndexOf("{{", start, StringComparison.Ordinal), closed = opened < 0 ? -1 : text.IndexOf("}}", opened, StringComparison.Ordinal);
        bool asked = opened >= 0 && (closed < 0 || closed >= end);
        if (inText && !asked) return null;
        // The line without what stands in quotes (as long as it was): the words left are names, not a text's.
        var bare = Unquoted(text);
        if (bare[start] == ' ' && !Regex.IsMatch(text, @"^\s*(?:format|pattern|filename|find|names)\b")) return null;
        TableDecl? Table(string? name) => name == null ? null : decl.Tables.FirstOrDefault(t => t.Name == name);
        // The line of a table's block (lines from 1, of the book it is written in) that starts with the word: `key`, `pattern`.
        int? Under(TableDecl t, string word)
        {
            var lines = LinesOf(t.At);
            int head = LineIn(t.At);
            for (int l = head; l < lines.Length && (l == head || lines[l].Length == 0 || char.IsWhiteSpace(lines[l][0])); l++)
                if (lines[l].TrimStart().StartsWith(word + " ", StringComparison.Ordinal)) return l + 1;
            return null;
        }
        string? FileOf(TableDecl t) => book.Tree.UsedAt(t.At)?.Path;
        // Where a column of a table is written, and the table it is written under: its name in the pattern the
        // table's text is read by (the name is made there: a `col` line under it gives it a type), its `col` line,
        // or the table's `key` line; of a table made from another (a pivot, `table B from A`), a name it does not
        // write itself is the other's. (`seen`: the tables looked in already, those of the sources of a table made of
        // several too; one looked in again has nothing new to say: a table among its own sources, or two tables each
        // other's, is gone round once.)
        // A column no line writes (of a CSV file, of rows of JSON, `state` of a compare) is where its table says what it is
        // read from: the table's first line. DESIGN.md §11.401.
        (Place, TableDecl?)? Column(TableDecl? t, string name, HashSet<TableDecl>? seen = null, bool written = false)
        {
            seen ??= new(ReferenceEqualityComparer.Instance);
            var gone = new List<TableDecl>();
            for (; t != null && seen.Add(t); t = Table(t.SourceTable))
            {
                gone.Add(t);
                if (t.PivotRowsMade.FirstOrDefault(c => (c.As ?? c.Name) == name) is { } row) return (PlaceOf(row.At), t);
                if (t.PairStart is { } begins && begins.Name == name) return (PlaceOf(begins.At), t);
                if (t.PairEnd is { } ends && ends.Name == name) return (PlaceOf(ends.At), t);
                if (t.PairGap is { } gap && (gap.Start == name || gap.End == name)) return (PlaceOf(gap.At), t);
                if (t.Pattern != null && (Under(t, "pattern") ?? Under(t, "format")) is { } read && PatternRows.NameSpans(LinesOf(t.At)[read - 1], name) is [var span, ..])
                    return (new Place(read, span.From, span.To, FileOf(t)), t);
                if (t.Cols.FirstOrDefault(c => c.Name == name) is { } col) return (PlaceOf(col.At), t);
                if (t.Keys.Contains(name)) return (new Place(Under(t, "key") ?? LineIn(t.At), File: FileOf(t)), t);
                // (Of a table made of several, a column each source has by that name: where the first that has it says
                // it; the column is the table's all the same, DESIGN.md §11.97.)
                foreach (var part in t.Parts)
                    if (!part.IsFile && Column(Table(part.Source), name, seen, written) is ({ } inSource, _)) return (inSource, t);
            }
            var holds = gone.LastOrDefault(g => book.FindTable(g.Name)?.Find(name) != null);
            // (Of a table put beside this one, `join`, `compare`: a column of it, when what this one is made from has none.)
            if (holds == null || holds.Joins.Count > 0)
                foreach (var joined in gone.SelectMany(g => g.Joins))
                    if (Column(Table(joined.Table), name, seen, written) is { } beside) return beside;
            // (Of no table to rename it in: what is said of its rename is of the columns the book writes.)
            return holds == null || written ? null : (PlaceOf(holds.At), null);
        }
        Named Is((Place Place, TableDecl? Of) found) => new(at, start, end, word, found.Place, found.Of);
        Named? Line(Statement? written) => written == null ? null : Is((PlaceOf(written), null));

        // `{{ check 残り無し }}`, `{{ check 残り無し show label }}`: the check of that name, before anything else called so, as
        // the page reads it; in a formula after `check` the names are as in any. `{{ g in 予備 }}`: the scenario.
        if (asked && Regex.IsMatch(text[..start], @"\{\{\s*check\s+$") && Regex.IsMatch(text[end..], @"^\s*(?:show\b[^}]*)?\}\}")
            && Line(decl.Checks.Concat(decl.Tables.SelectMany(t => t.Checks)).FirstOrDefault(c => c.Name == word)?.At) is { } claim) return claim;
        if (asked && Regex.IsMatch(text[..start], @"\{\{[^}]*\sin\s+$") && Regex.IsMatch(text[end..], @"^\s*\}\}")
            && Line(decl.Scenarios.FirstOrDefault(s => s.Name == word)?.At) is { } scenario) return scenario;
        // The name a line gives what it makes is written there (`check NAME …`, `page NAME`), as a table's is.
        if (!inText && Regex.IsMatch(text[..start], @"^(?:page|scenario|solve|folder)\s+$|^\s*(?:check|warn)\s+$") && !Regex.IsMatch(text[end..], @"^\s*[.\[]")
            && (!Regex.IsMatch(text, @"^\s*(?:check|warn)\b") || decl.Checks.Concat(decl.Tables.SelectMany(t => t.Checks)).Any(c => c.Name == word && book.LineOf(c.At) == at + 1)))
            return Is((new Place(at + 1), null));
        // `from steinberg "…"`: the line that names the folder.
        if (!inText && decl.Folders.ContainsKey(word) && Regex.IsMatch(text[..start], @"(?:\bfrom|,)\s*$") && Regex.IsMatch(text[end..], @"^\s+""")
            && Array.FindIndex(mine, l => Regex.IsMatch(l, $@"^folder\s+{Regex.Escape(word)}\s")) is >= 0 and var folder) return Is((new Place(folder + 1), null));

        // The block the line is in: a table, or a view or a chart of one. (Of this book: one of a book used is at no line here.)
        var tops = decl.Tables.Select(t => (book.LineOf(t.At), (TableDecl?)t))
            .Concat(decl.Views.Select(v => (book.LineOf(v.At), Table(v.Source)))).Concat(decl.Charts.Select(c => (book.LineOf(c.At), Table(c.Source))))
            .Concat(decl.Fits.Select(f => (book.LineOf(f.At), Table(f.Source))))
            .Concat(decl.Values.Select(v => v.At).Concat(decl.Checks.Select(c => c.At)).Concat(decl.Pages.Select(p => p.At)).Concat(decl.Solves.Select(s => s.At))
                .Concat(decl.Scenarios.Select(s => s.At)).Concat(decl.Tests.Select(t => t.At)).Select(s => (book.LineOf(s), (TableDecl?)null)))
            .Where(t => t.Item1 > 0 && t.Item1 <= at + 1).OrderBy(t => t.Item1).ToList();
        bool indented = text.Length > 0 && char.IsWhiteSpace(text[0]);
        var around = tops.Count > 0 && (text.Length == 0 || indented || tops[^1].Item1 == at + 1) ? tops[^1].Item2 : null;

        // A table with those it is made from, in turn.
        IEnumerable<TableDecl> Above(TableDecl? t)
        {
            for (var seen = new HashSet<TableDecl>(ReferenceEqualityComparer.Instance); t != null && seen.Add(t); t = Table(t.SourceTable)) yield return t;
        }
        // The table a column of a row leads to (`col 商品 : 商品表`, `商品.定価`).
        TableDecl? Linked(TableDecl? t, string name) => Above(t).SelectMany(a => a.Cols).Where(c => c.Name == name).Select(c => Table(c.TypeText?.Trim())).FirstOrDefault(l => l != null);
        // The table whose rows a name is read among: of `明細` its own, of a row by a name (`mark 最初 = first(明細 …)`) the
        // table its formula takes it from, of what a pair, a join or a source is called there, the table that is.
        TableDecl? Rows(string name, bool any, int deep = 0)
        {
            if (Table(name) is { } itself) return itself;
            if (decl.Values.FirstOrDefault(v => v.Name == name && (any || v.OfMark)) is { } row && deep < 8) return Among(row.Formula.Text, deep + 1);
            if (Above(around).SelectMany(a => a.Parts.Select(p => (Of: a, Part: p))).FirstOrDefault(p => p.Part.Alias == name) is { Part: { } part } from) return part.IsFile ? from.Of : Table(part.Source);
            if (Above(around).SelectMany(a => a.Joins).FirstOrDefault(j => j.Alias == name) is { } join) return Table(join.Table);
            return any ? decl.Tables.FirstOrDefault(t => t.PairStart?.Name == name || t.PairEnd?.Name == name) is { } pair ? Table(pair.SourceTable) : null : null;
        }
        TableDecl? Among(string formula, int deep = 0) =>
            Regex.Matches(Unquoted(formula), @"(?<![\p{L}\p{Nd}_.])[\p{L}_][\p{L}\p{Nd}_]*(?!\s*\()").Select(m => Rows(m.Value, true, deep)).FirstOrDefault(t => t != null);

        // The tables whose rows the place is among, from the innermost brackets out: `all(A where …, any(B where HERE))` is
        // among B's, then A's. In a quote and on a line at the margin, what stands outside every bracket too.
        int head = asked ? opened + 2 : 0;
        var among = new List<TableDecl>();
        bool whole = asked || !indented || Regex.IsMatch(text, @"^\s+given\s");
        for (int i = start - 1, depth = 0, until = start; i >= head - 1; i--)
        {
            char c = i < head ? '\0' : bare[i];
            if (c is ')' or ']') { depth++; continue; }
            if (c is '(' or '[' && depth > 0) { depth--; continue; }
            if (c is not ('(' or '[' or '\0')) continue;
            string within = Regex.Replace(Unnested(bare[(i + 1)..until]), @"^\s*(?:mark|value)\s+[\p{L}\p{Nd}_]+\s*=", "");
            var first = c != '\0'
                ? Regex.Match(within, @"^\s*([\p{L}_][\p{L}\p{Nd}_]*)(?![\p{L}\p{Nd}_])") is { Success: true } opens ? Rows(opens.Groups[1].Value, false) : null
                : whole ? Regex.Matches(within, @"(?<![\p{L}\p{Nd}_.])[\p{L}_][\p{L}\p{Nd}_]*").Select(m => Rows(m.Value, false)).FirstOrDefault(t => t != null) : null;
            if (first != null) among.Add(first);
            until = i;
        }

        // `明細.金額`, `first(明細 where …).金額`, `明細["設計"].金額`, `最初の失敗.時刻`: a column of the rows named before the point;
        // `this.元`, of the row the brackets stand in. (Not a part of a time or a date: `明細.時刻.date`.)
        if (start > 0 && text[start - 1] == '.')
        {
            int from = start - 1;
            while (from > head)
            {
                if (bare[from - 1] is ')' or ']')
                {
                    int depth = 0;
                    do { from--; if (bare[from] is ')' or ']') depth++; else if (bare[from] is '(' or '[') depth--; } while (from > head && depth > 0);
                }
                else if (Part(bare[from - 1]) || bare[from - 1] == '.') from--;
                else break;
            }
            string before = bare[from..(start - 1)];
            if (before == "this") return among.Skip(1).Append(around).Concat(among).Select(t => Column(t, word)).FirstOrDefault(c => c != null) is { } outer ? Is(outer) : null;
            var last = Regex.Match(before, @"^(?:(.+)\.)?([\p{L}_][\p{L}\p{Nd}_]*)$");
            var of = last.Groups[1].Value == "this" ? null : Among(before);
            if (last.Success && (last.Groups[1].Success || of == null))
            {
                // (The rows the column before the point is of: named before it, or those the place is among.)
                var those = last.Groups[1].Success && of != null ? [of] : among.Append(around).ToList();
                if (those.Select(t => Linked(t, last.Groups[2].Value)).FirstOrDefault(t => t != null) is { } linked) return Column(linked, word) is { } there ? Is(there) : null;
                if (those.Any(t => Column(t, last.Groups[2].Value) != null)) return null;
            }
            if (of != null) return Column(of, word) is { } dotted ? Is(dotted) : null;
            // (Of what could not be read: as a name alone.)
        }

        // A line of a source under a column of a table made of several (`    studio = 日時`, DESIGN.md §11.97): what
        // its formula names is that source's (a column of the same name the table makes is another); the alias is the
        // source.
        // (`    robot, oidc = 本文 ?? 内容`: each alias is its source; a name of the formula, the first of them that has it.)
        if (indented && around is { Parts.Count: > 0 } && Regex.Match(text, @"^\s+of\s+((?:[\p{L}_][\p{L}\p{Nd}_]*\s*,\s*)*[\p{L}_][\p{L}\p{Nd}_]*)\s*=(?!=)") is { Success: true } sourceLine
            && sourceLine.Groups[1].Value.Split(',').Select(n => n.Trim()).Select(n => around.Parts.FirstOrDefault(pt => pt.Alias == n)).ToList() is var aliased && aliased.All(p => p != null))
        {
            if (start < sourceLine.Length) return aliased.FirstOrDefault(p => p!.Alias == word) is { } part ? Line(part.IsFile ? part.At : Table(part.Source)?.At ?? part.At) : null;
            foreach (var p in aliased)
                if (Column(p!.IsFile ? around : Table(p.Source), word) is { } theirs) return Is(theirs);
        }
        // `join 商品 on 商品コード = コード`, `same 顧客 = 名義`: what is after the = is the other table's.
        if (indented && Above(around).SelectMany(a => a.Joins).FirstOrDefault() is { } with && Regex.Match(bare, @"^\s+(?:(?:left\s+|full\s+)?join\s+([\p{L}_][\p{L}\p{Nd}_]*).*?\son\s|same\s)") is { Success: true } beside && start >= beside.Length
            && bare[beside.Length..start].Split(',')[^1].Contains('=') && Column(Table(beside.Groups[1].Success ? beside.Groups[1].Value : with.Table), word) is { } others) return Is(others);

        // A name a question gives what it shows or groups by (`T show 件数 = count() by 型 = shape(内容) having 件数 > 3`): there,
        // in the line. After `having` and `sort` it is before a column of the same name.
        var made = Regex.Matches(bare[head..(asked && closed >= 0 ? closed : bare.Length)], $@"(?<=(?:\bshow|\bby|,)\s*){Regex.Escape(word)}(?=\s*=(?!=))")
            .Where(m => Regex.Matches(Unnested(bare[head..(head + m.Index)]), @"\b(?:show|by|where|having|sort|after|before|around|within|top)\b").LastOrDefault()?.Value is "show" or "by").ToList();
        Named? Made() => made.Count == 0 ? null : Is((new Place(at + 1, head + made[0].Index, head + made[0].Index + word.Length), null));
        if (made.Any(m => head + m.Index == start) || Regex.IsMatch(Unnested(bare[head..start]), @"\b(?:having|sort)\b(?!.*\b(?:show|where)\b)"))
            if (Made() is { } own) return own;

        foreach (var t in among)
            if (Column(t, word) is { } inner) return Is(inner);
        if (indented && Column(around, word) is { } under) return Is(under);
        if (Made() is { } shown) return shown;
        if (Line(Table(word)?.At ?? decl.Views.FirstOrDefault(v => v.Name == word)?.At ?? decl.Charts.FirstOrDefault(c => c.Name == word)?.At
                ?? decl.Values.FirstOrDefault(v => v.Name == word)?.At ?? decl.Fits.FirstOrDefault(f => f.Name == word)?.At) is { } named) return named;
        if (Column(around, word) is { } near) return Is(near);
        // A column's name alone, outside a table: when one table only has it, that one's.
        if (decl.Tables.Select(t => Column(t, word, written: true)).Where(c => c != null).Select(c => c!.Value).DistinctBy(c => c.Item1).ToList() is [var said]) return Is(said);
        var some = decl.Tables.Select(t => Column(t, word)).Where(c => c != null).Select(c => c!.Value).DistinctBy(c => c.Item1).ToList();
        if (some.Count > 0) return some is [var only] ? Is(only) : null;
        // A line that could not be read made nothing, and its name stands there all the same: a mistake in a line is when one
        // goes to it.
        return Array.FindIndex(mine, l => Regex.IsMatch(l, $@"^\s*(?:table|pivot|pair|compare|view|chart|fit|subset|mark|value|check|warn|(?:hidden\s+)?col)\s+{Regex.Escape(word)}(?![\p{{L}}\p{{Nd}}_.(\[])")) is >= 0 and var unread
            ? Is((new Place(unread + 1), null)) : null;
    }

    /// <summary>A line with blanks for what stands in quotes, the marks with it: as long as it was.</summary>
    static string Unquoted(string line) => Regex.Replace(line, "\"[^\"]*\"?", m => new string(' ', m.Length));

    /// <summary>What of a formula, up to a place in it, stands outside the brackets closed before the place, and within those still open.</summary>
    static string Unnested(string formula)
    {
        var open = new Stack<int>();
        var left = new System.Text.StringBuilder();
        foreach (char c in formula)
        {
            left.Append(c);
            if (c is '(' or '[') open.Push(left.Length - 1);
            else if (c is ')' or ']' && open.TryPop(out int from)) left.Length = from;
        }
        return open.Count == 0 ? left.ToString() : left.ToString()[(open.Peek() + 1)..];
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
            throw new LocalRpcException(named == null ? "Only the name of a column can be renamed here." : $"'{named.Word}' is not a column a line of the book writes: only the name of one can be renamed here.") { ErrorCode = -32803 };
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
        if (change.Ops.FirstOrDefault(o => _stores.Values.Any(s => string.Equals(s.Path, o.File, Workbook.PathComparison))) is { } held)
            throw new LocalRpcException($"{Path.GetFileName(held.File)} is open in its own grid: rename the column from the book's preview.") { ErrorCode = -32803 };
        return new
        {
            changes = change.Edits.GroupBy(e => e.File, Workbook.PathComparer).ToDictionary(g => new Uri(g.Key).AbsoluteUri,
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
        if (Behind(doc) is { } behind) return GridChange.Refuse(behind);
        var named = NameAt(book, doc.Text.Replace("\r\n", "\n").Split('\n'), p.GetProperty("position"));
        if (named is not { Of: { } of } || book.FindTable(of.Name) is not { } table) return GridChange.Refuse("Only the name of a column can be renamed here.");
        return GridEditor.Rename(book, PathOf(doc.Uri), doc.Text, table, named.Word, p.GetProperty("newName").GetString() ?? "");
    }
}
