using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// What the names in a book's text are of: from a word to the line that writes it, and of a column, to the table that has
/// it. One reading for all that asks it: going to where a name is written, renaming a column, and whether a column is used
/// (DESIGN.md §11.401, §11.402).
/// </summary>
public static class Names
{
    /// <summary>
    /// A name at a place of the book: the word (Line from 0, Start..End), where it is written (Place), and, when it is
    /// a column, the table that has it (Of: the one it is written under, of the tables it is made from). Guessed: nothing says
    /// which column it is, and one table only has one so named. Both: a name two tables are matched by (`sum(取引.金額 same 月)`,
    /// `join 顧客 on 顧客ID`) is a column of each: the other one's.
    /// </summary>
    public sealed record Named(int Line, int Start, int End, string Word, Place Place, TableDecl? Of, bool Guessed = false, (Place Place, TableDecl Of)? Both = null);

    /// <summary>
    /// Where a name is gone to: a line (from 1), whole; or, From and To given, the characters From..To of it. File: of a
    /// book this one uses, its whole path (null: this book).
    /// </summary>
    public readonly record struct Place(int Line, int From = -1, int To = -1, string? File = null);

    public static Named? At(Workbook book, string[] mine, int at, int character)
    {
        if (at >= mine.Length) return null;
        var text = mine[at];
        Place PlaceOf(Statement s) => Where(book, s);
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
        (Place, TableDecl)? Column(TableDecl? t, string name, HashSet<TableDecl>? seen = null, bool written = false) => Of(book, mine, t, name, seen, written);
        Named Is((Place Place, TableDecl? Of) found) => new(at, start, end, word, found.Place, found.Of);
        Named? Line(Statement? written) => written == null ? null : Is((PlaceOf(written), null));

        // `{{ check 残り無し }}`, `{{ check 残り無し show label }}`: the check of that name, before anything else called so, as
        // the page reads it; in a formula after `check` the names are as in any. `{{ g in 予備 }}`: the scenario.
        if (asked && Regex.IsMatch(text[..start], @"\{\{\s*check\s+$") && Regex.IsMatch(text[end..], @"^\s*(?:show\b[^}]*)?\}\}")
            && Line(decl.Checks.Concat(decl.Tables.SelectMany(t => t.Checks)).FirstOrDefault(c => c.Name == word)?.At) is { } claim) return claim;
        // `{{ solve 配分 }}`: the solve of that name.
        if (asked && Regex.IsMatch(text[..start], @"\{\{\s*solve\s+$") && Regex.IsMatch(text[end..], @"^\s*\}\}")
            && Line(decl.Solves.FirstOrDefault(s => s.Name == word)?.At) is { } solve) return solve;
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
            .Where(t => t.Item1 > 0 && t.Item1 <= at + 1).OrderBy(t => t.Item1).ThenBy(t => t.Item2 != null).ToList();
        bool indented = text.Length > 0 && char.IsWhiteSpace(text[0]);
        var around = tops.Count > 0 && (text.Length == 0 || indented || tops[^1].Item1 == at + 1 && tops[^1].Item2?.IsCompare == true) ? tops[^1].Item2 : null;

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
        bool whole = asked || !indented && !Regex.IsMatch(text, @"^(?:table|pivot|pair|compare|view|chart|fit)\s") || Regex.IsMatch(text, @"^\s+given\s");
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
                if (!p!.IsFile && Column(Table(p.Source), word) is { } theirs) return Is(theirs);
            // (Of a file: its columns no line writes.)
            if (aliased.FirstOrDefault(p => p!.IsFile) is { } read && Table(word) == null && decl.Values.All(v => v.Name != word)) return Line(read.At);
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

        // `by 月` within the brackets of another table's rows, `sum(取引.金額 same 月)`: a column of those, and of the row asking.
        bool matched = Regex.Matches(Unnested(bare[head..start]), @"\b(?:same|by|where|sort|after|before|around|within|during|at)\b").LastOrDefault()?.Value is "same" or "by";
        Named Matched((Place Place, TableDecl Of) of, IEnumerable<TableDecl?> others) =>
            Is(of) with { Both = !matched ? null : others.Select(o => Column(o, word)).FirstOrDefault(o => o != null) is { } both && both != of ? both : null };
        for (int i = 0; i < among.Count; i++)
            if (Column(among[i], word) is { } inner) return Matched(inner, among.Skip(i + 1).Append(around));
        // Under a pivot and a pair, what is of the rows of the source: `rows 版 = lower(版)` after its =, and what a pivot
        // adds up, `col 額 = sum(額)`, though the column it makes has the same name. (What goes along a pivot's own rows is of
        // them, `cumsum(額)`, and so is what stands in no bracket that adds up, `round(額 / 数)`.)
        if (indented && !inText && around is { SourceTable: not null } && (around.IsPivot || around.IsPair)
            && Regex.Match(bare, @"^\s+(?:hidden\s+)?(rows|across|start|end|col|cell|where)\s") is { Success: true } says && start >= says.Length)
        {
            string until = bare[..start];
            bool adds = false;
            for (int i = start - 1, depth = 0; i >= 0; i--)
                if (bare[i] is ')' or ']') depth++;
                else if (bare[i] is '(' or '[' && depth-- == 0)
                {
                    depth = 0;
                    string called = Regex.Match(bare[..i], @"[\p{L}\p{Nd}_]*$").Value;
                    adds |= (ExprParser.Aggregates.Contains(called) || called is "first" or "last" or "all" or "any" or "none") && called is not ("cumsum" or "prev" or "next" or "rank");
                }
            // (`where` of a pivot: a name its `rows` calculates, else the source's.)
            if ((says.Groups[1].Value switch
                {
                    "col" or "cell" => around.IsPivot && adds,
                    "where" => around.IsPivot && !around.PivotRowsMade.Any(c => (c.As ?? c.Name) == word),
                    _ => Unnested(until[says.Length..]).Split(',')[^1].Contains('='),
                })
                && Column(Table(around.SourceTable), word) is { } theirs) return Is(theirs);
        }
        // `join 顧客 on 顧客ID`, `compare … with 入金 on 番号`: the one name of both.
        if (around?.Joins is [_, ..] && Regex.Match(bare[..start], @"\son\s+(?:.*,\s*)?$").Success && !Regex.IsMatch(bare[end..], @"^\s*=")
            && around.Joins.FirstOrDefault(j => around.IsCompare || book.LineOf(j.At) == at + 1) is { } on && Column(Table(around.SourceTable), word) is { } left)
            return Is(left) with { Both = Column(Table(on.Table), word) is { } right && right != left ? right : null };
        if (indented && Column(around, word) is { } under) return Is(under);
        if (Made() is { } shown) return shown;
        if (Line(Table(word)?.At ?? decl.Views.FirstOrDefault(v => v.Name == word)?.At ?? decl.Charts.FirstOrDefault(c => c.Name == word)?.At
                ?? decl.Values.FirstOrDefault(v => v.Name == word)?.At ?? decl.Fits.FirstOrDefault(f => f.Name == word)?.At) is { } named) return named;
        if (Column(around, word) is { } near) return Is(near);
        // A column's name alone, outside a table: when one table only has it, that one's.
        if (decl.Tables.Select(t => Column(t, word, written: true)).Where(c => c != null).Select(c => c!.Value).DistinctBy(c => c.Item1).ToList() is [var said]) return Is(said) with { Guessed = true };
        var some = decl.Tables.Select(t => Column(t, word)).Where(c => c != null).Select(c => c!.Value).DistinctBy(c => c.Item1).ToList();
        if (some.Count > 0) return some is [var only] ? Is(only) with { Guessed = true } : null;
        // A line that could not be read made nothing, and its name stands there all the same: a mistake in a line is when one
        // goes to it.
        return Array.FindIndex(mine, l => Regex.IsMatch(l, $@"^\s*(?:table|pivot|pair|compare|view|chart|fit|(?:marked\s+)?(?:subset|others)|mark|value|check|warn|(?:hidden\s+)?col)\s+{Regex.Escape(word)}(?![\p{{L}}\p{{Nd}}_.(\[])")) is >= 0 and var unread
            ? Is((new Place(unread + 1), null)) : null;
    }

    // Where a statement stands: of a book this one uses, its line there (DESIGN.md §11.232).
    static Place Where(Workbook book, Statement s) => book.Tree.UsedAt(s) is var (_, path, line) ? new Place(line, File: path) : new Place(book.LineOf(s));

    /// <summary>
    /// Where a column of a table is written, and the table it is written under: its name in the pattern the
    /// table's text is read by (the name is made there: a `col` line under it gives it a type), its `col` line,
    /// or the table's `key` line; of a table made from another (a pivot, `table B from A`), a name it does not
    /// write itself is the other's. (`seen`: the tables looked in already, those of the sources of a table made of
    /// several too; one looked in again has nothing new to say: a table among its own sources, or two tables each
    /// other's, is gone round once.)
    /// A column no line writes (of a CSV file, of rows of JSON, `state` of a compare) is where its table says what it is
    /// read from: the table's first line. DESIGN.md §11.401.
    /// </summary>
    public static (Place Place, TableDecl Of)? Of(Workbook book, string[] mine, TableDecl? t, string name, HashSet<TableDecl>? seen = null, bool written = false)
    {
        Place PlaceOf(Statement s) => Where(book, s);
        TableDecl? Table(string? of) => of == null ? null : book.Decl.Tables.FirstOrDefault(x => x.Name == of);
        // (The lines of the book the table is written in, to look under it in.)
        int LineIn(Statement s) => book.Tree.UsedAt(s) is var (_, _, line) ? line : book.LineOf(s);
        string[] LinesOf(Statement s) => book.Tree.UsedAt(s) is var (_, path, _) ? book.Tree.Used[path].Text.Replace("\r\n", "\n").Split('\n') : mine;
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
        seen ??= new(ReferenceEqualityComparer.Instance);
        var gone = new List<TableDecl>();
        for (; t != null && seen.Add(t); t = Table(t.SourceTable))
        {
            gone.Add(t);
            if (t.PivotRowsMade.FirstOrDefault(c => (c.As ?? c.Name) == name) is { } row) return (PlaceOf(row.At), t);
            if (t.PairStart is { } begins && begins.Name == name) return (PlaceOf(begins.At), t);
            if (t.PairEnd is { } ends && ends.Name == name) return (PlaceOf(ends.At), t);
            if (t.PairRun is { } run && (run.Start == name || run.End == name)) return (PlaceOf(run.At), t);
            if (t.PairGap is { } gap && (gap.Start == name || gap.End == name)) return (PlaceOf(gap.At), t);
            if (t.Pattern != null && (Under(t, "pattern") ?? Under(t, "format")) is { } read && PatternRows.NameSpans(LinesOf(t.At)[read - 1], name) is [var span, ..])
                return (new Place(read, span.From, span.To, FileOf(t)), t);
            if (t.Cols.FirstOrDefault(c => c.Name == name) is { } col) return (PlaceOf(col.At), t);
            if (t.ColumnNames?.Contains(name) == true && Under(t, "names") is { } names) return (new Place(names, File: FileOf(t)), t);
            if (t.Keys.Contains(name)) return (new Place(Under(t, "key") ?? LineIn(t.At), File: FileOf(t)), t);
            // (Of a table made of several, a column each source has by that name: where the first that has it says
            // it; the column is the table's all the same, DESIGN.md §11.97.)
            foreach (var part in t.Parts)
                if (!part.IsFile && Of(book, mine, Table(part.Source), name, seen, written) is ({ } inSource, _)) return (inSource, t);
        }
        var holds = gone.LastOrDefault(g => book.FindTable(g.Name)?.Find(name) != null);
        // (Of a table put beside this one, `join`, `compare`: a column of it, when what this one is made from has none.)
        if (holds == null || holds.Joins.Count > 0)
            foreach (var joined in gone.SelectMany(g => g.Joins))
                if (Of(book, mine, Table(joined.Table), name, seen, written) is { } beside) return beside;
        return holds == null || written ? null : (PlaceOf(holds.At), holds);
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
}
