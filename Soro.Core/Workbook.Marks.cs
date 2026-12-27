using Soro.Syntax;

namespace Soro;

// Bookmarks: the rows a table marks (`mark` under it), to be looked at alone, or each with the rows about it.
//
// Nothing of this is calculated with the book. Whether one row is marked is asked for the rows in view (a formula
// for one row, or a look into a set); which rows of all are marked is found when the marked rows are asked for, once
// for a table, and kept. A row that is named is found by where it is written (its file and line: it stays the same
// row when the table is sorted, or other files are put under it), or by its key.
public sealed partial class Workbook
{
    sealed class Marks
    {
        public HashSet<string> Places = new(StringComparer.OrdinalIgnoreCase);       // file:line, the file by its name and by its path from the book
        public HashSet<string> Keys = new(StringComparer.Ordinal);
        public HashSet<int> Rows = [];                                                 // the table's own rows a mark names, of no file
        public List<Formula> Conditions = [];
        public bool?[] Known = [];
        public int[]? All;
        public int[]? NamedAll;                                                        // the rows named (by place or key), once asked for
        public Dictionary<TableData, HashSet<int>> Named = [];                         // for a table that reads files: its rows the places name
    }

    // The rows of a table that reads files which places name (`web.log:120`, the file by its name or by its path from the book).
    HashSet<int> NamedRows(TableData table, HashSet<string> places)
    {
        var rows = new HashSet<int>();
        foreach (var place in places)
        {
            int colon = place.LastIndexOf(':');
            if (colon <= 0 || !int.TryParse(place[(colon + 1)..], out int n)) continue;
            string said = place[..colon];
            foreach (var file in table.Files)
            {
                if (!Names(said, file)) continue;
                int line = LineOfPlace(table, file, n);
                int row = line < 0 ? -1 : RowAtLine(table, file, line);
                if (row >= 0) rows.Add(row);
            }
        }
        return rows;
    }
    // The `mark` lines under each table, by its name (the first table of a name: a name said twice is said), and what
    // was found of them, for each table looked at.
    IReadOnlyDictionary<string, IReadOnlyList<MarkDecl>>? _marksUnder;
    readonly Dictionary<TableData, Marks> _found = [];

    /// <summary>The `mark` lines at the margin of the book (rows of files).</summary>
    public IReadOnlyList<MarkDecl> BookMarks => Decl.Marks;

    /// <summary>
    /// Of a mark found after, before or about another mark (`mark 復帰 = first(logs where … after 最後の失敗)`), in another
    /// file than that one: the words that say so, and how to keep to its file. Null: no such mark, the same file, or a
    /// formula that says something of the other mark's row itself (`元 = 最後の失敗.元`, `元 != …`: it chose).
    /// "8 seconds after the last failure, it came back" was said of a failure in Install's log and a line of Update's,
    /// two downloads; the formula picked the first such line of any file, and nothing said so. In the answer, beside the
    /// mark, where it is read as it is written: not a finding, which a book that means any file could not put away.
    /// Soro-Lab r94, DESIGN.md §11.357.
    /// </summary>
    public string? MarkOfAnotherFile(string name, RowValue row, Func<string, Value?> valueOf)
        => Decl.Values.FirstOrDefault(v => v.Name == name)?.Formula.Text is { } formula ? OfAnotherFile(formula, name, row, valueOf) : null;

    /// <summary>
    /// The same of the rows a question finds, `first(logs where hr = 0x0 after 最後の失敗)`, `first(…).時刻 - 最後の失敗.時刻`:
    /// asked first and written into the book after, it was seen only by the two files in the answer. Soro-Lab r106,
    /// DESIGN.md §11.398.
    /// </summary>
    IEnumerable<string> RowsOfAnotherFile(Formula f)
    {
        foreach (var found in AggregatesIn(f.Root).Where(c => c.Name is "first" or "last" or "largest" or "smallest" && c.Where != null && !SaysThis(c.Where)))
        {
            string said = f.Slice(found).Trim();
            if (Evaluate(said) is RowValue row && OfAnotherFile(said, "", row, Evaluate) is { } apart) yield return $"`{said}` is {apart}";
        }
    }

    /// <summary>
    /// Of a row of a pair by `gap`, a silence, that is about as long as its writer's silences are as a rule (no longer
    /// than twice their median): the words that say so. A writer in bursts is silent between them, and the last silence
    /// before a failure was taken for a machine asleep, "silent for 12 hours before it", of a writer that comes every
    /// 12 hours: the column `普段` the overview's draft has was left out as the pair was copied. In the answer, where the
    /// silence is named or quoted: not a finding, as a book may mean that silence. Null: not such a row.
    /// Soro-Lab r102, r107, DESIGN.md §11.399.
    /// </summary>
    public string? SilenceAsEver(RowValue row)
    {
        if (FindTable(row.Table) is not { Decl: { PairGap: not null, PairStart: var (from, _, _), PairEnd: var (to, _, _) } decl } pair
            || pair.Find(from) is not { } start || pair.Find(to) is not { } end) return null;
        long? Long(int r) => GetCell(pair, r, start) is DateTimeValue { T: var a } && GetCell(pair, r, end) is DateTimeValue { T: var b } ? (b - a).Ticks : null;
        if (Long(row.Row) is not { } its) return null;
        var by = decl.PairBy.Select(pair.Find).OfType<Column>().ToList();
        string Whose(int r) => Identity([.. by.Select(c => GetCell(pair, r, c))]);
        string whose = Whose(row.Row);
        var all = Enumerable.Range(0, pair.RowCount).Where(r => Whose(r) == whose).Select(Long).OfType<long>().Order().ToList();
        if (all.Count < FewestSilences) return null;
        long usual = (all[(all.Count - 1) / 2] + all[all.Count / 2]) / 2;
        if (its > usual * 2) return null;
        string writer = by.Count == 0 ? "the log" : string.Join(", ", by.Select(c => Shown(pair, row.Row, c)));
        string keys = by.Count == 0 ? "" : $" same {string.Join(", ", by.Select(c => c.Name))}";
        return $"a silence as long as {writer} is silent as a rule: {SpanSaid(new TimeSpan(its))}, and the median of its {all.Count:#,0} silences is {SpanSaid(new TimeSpan(usual))}. It is the writer's rhythm, and tells of no stop. Those that are none: under '{pair.Name}', `col typical = median({to} - {from}{keys})`, and `where {to} - {from} > typical * 2`";
    }
    const int FewestSilences = 5;

    // The same of the silences a formula finds, `last(沈黙 where …).長さ`.
    IEnumerable<string> SilencesAsEver(Formula f)
    {
        foreach (var found in AggregatesIn(f.Root).Where(c => c is { Name: "first" or "last" or "largest" or "smallest", Arg: PathExpr { Segs: [NameSeg { Name: var of }] } } && FindTable(of) is { Decl.PairGap: not null }))
        {
            string said = f.Slice(found).Trim();
            if (!SaysThis(found) && Evaluate(said) is RowValue row && SilenceAsEver(row) is { } ever) yield return $"`{said}` is {ever}";
        }
    }

    /// <summary>The same of those a text quotes, `{{ last(沈黙 where …).長さ }}`.</summary>
    public IEnumerable<string> SilencesQuoted(string text)
    {
        if (!Tables.Any(t => t.Decl.PairGap != null)) yield break;
        foreach (System.Text.RegularExpressions.Match quote in System.Text.RegularExpressions.Regex.Matches(text, @"\{\{(.*?)\}\}"))
        {
            Formula f;
            try { f = ExprParser.Parse(quote.Groups[1].Value.Trim()); }
            catch (SyntaxException) { continue; }
            foreach (var note in SilencesAsEver(f)) yield return note;
        }
    }

    /// <summary>The same as <see cref="OneOfSeveral(Formula)"/>, of a mark or a value of the book by its name.</summary>
    public IEnumerable<string> OneOfSeveral(string name) => Decl.Values.FirstOrDefault(v => v.Name == name)?.Formula is { } formula ? OneOfSeveral(formula) : [];

    /// <summary>
    /// Of a row found alike to the last (the first) of some rows, `first(成功 after last(失敗) same 元, wc)`, where
    /// those rows are of more than one 元 or wc: that it is of one of them, how many there are, and the formula that is of
    /// each. Two downloads failed together and each recovered; the mark followed the later failure, and the page said
    /// "it recovered at" of both. Beside the answer, not a finding: the one of the last row may be what is meant.
    /// Soro-Lab r107, r108, DESIGN.md §11.400.
    /// </summary>
    IEnumerable<string> OneOfSeveral(Formula f)
    {
        foreach (var found in AggregatesIn(f.Root).Where(c => c.Name is "first" or "last" && !SaysThis(c.Where)))
        {
            string said = f.Slice(found).Trim();
            if (ToOne().Match(said) is not { Success: true } toOne) continue;
            string whose = Anchor(said, toOne.Groups["row"].Index);
            int past = toOne.Groups["row"].Index + whose.Length;
            if (AlikeIt().Match(said[past..]) is not { Success: true } alike) continue;
            Formula one;
            try { one = ExprParser.Parse(whose); }
            catch (SyntaxException) { continue; }
            if (one.Root is not CallExpr { Name: "first" or "last", Sort: null, By.Count: 0, Arg: PathExpr { Segs: [NameSeg { Name: var of }] } } row || FindTable(of) is not { } among) continue;
            string kept = whose[(whose.IndexOf(of, StringComparison.Ordinal) + of.Length)..^1].Trim();
            if (kept.Length > 0 && !kept.StartsWith("where ", StringComparison.Ordinal)) continue;
            kept = kept.Length > 0 ? " " + kept : "";
            string keys = alike.Groups["keys"].Value.Trim();
            var several = new List<string>();
            foreach (var key in keys.Split(',', StringSplitOptions.TrimEntries))
                if (Evaluate($"countDistinct({of}.{key}{kept})") is NumberValue { N: > 1 and var n }) several.Add($"{n:#,0} {key}");
            if (several.Count == 0) continue;
            string note = $"`{said}` goes by one row, the {row.Name} of '{of}'{(kept.Length > 0 ? $" ({kept.Trim()})" : "")}, and those rows are of {string.Join(" and ", several)}: it says nothing of the others";
            // (The one of each, by the group's own time in the place of that row: the last of them, or the first.)
            string which = row.Name == "last" ? "max" : "min";
            string after = $@"\b(?<w>after|before)\s+{System.Text.RegularExpressions.Regex.Escape(whose)}";
            if (TimeOf(among)?.Name is { } time && FindTable(found.Arg is PathExpr { Segs: [NameSeg { Name: var looked }] } ? looked : "") is { } @in && TimeOf(@in)?.Name is { } its
                && System.Text.RegularExpressions.Regex.IsMatch(said, after))
            {
                // (`same 元` before the time: of the group the question shows, the row that asks. The time is of no row.)
                string each = $"{said[..toOne.Index]}same {keys} {toOne.Groups["w"].Value} {which}({time}){alike.Groups["within"].Value}{said[(past + alike.Length)..]}";
                // (The row, not its time alone: starred, quoted by `at`, and its time `.時刻` all the same. One that has no
                // such row is passed over by `largest`, so what says that each has one goes beside it. Soro-Lab r111,
                // DESIGN.md §11.405.)
                string any = $"any{said[found.Name.Length..toOne.Index]}{toOne.Groups["w"].Value} this{alike.Groups["within"].Value} same {keys}{said[(past + alike.Length)..]}";
                note += $". Of each of them, when the last is: `max({of}{kept} by {keys}, {each}.{its})`; that each has one: `check all({of}{kept}, {any})`";
            }
            yield return note;
        }
    }

    // `after last(失敗) same 元`, `before first(失敗) within 5min same 元, wc`: the row a formula of the last or the first, and what
    // follows it, keys that are columns.
    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?<w>after|before)\s+(?<row>(?:first|last)\s*\()")]
    private static partial System.Text.RegularExpressions.Regex ToOne();

    [System.Text.RegularExpressions.GeneratedRegex(@"^(?<within>\s+within\s+[^\s(),]+)?\s+same\s+(?<keys>[\p{L}_][\p{L}\p{Nd}_.]*(?:\s*,\s*[\p{L}_][\p{L}\p{Nd}_.]*)*)")]
    private static partial System.Text.RegularExpressions.Regex AlikeIt();

    string? OfAnotherFile(string formula, string name, RowValue row, Func<string, Value?> valueOf)
    {
        if (FindTable(row.Table) is not { } t || RowPlace(t, row.Row) is not var (file, _)) return null;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(formula, @"\b(?<w>after|before|around)\s+(?<n>[\p{L}_][\p{L}\p{Nd}_]*)"))
        {
            // (The row it is after: a mark by its name, or a formula of one row, `after last(DL失敗)`. Of the formula, the
            // note was not said, and the first such line of any file was taken for the recovery of a failure in another.
            // Soro-Lab r97, DESIGN.md §11.360.)
            string other = Anchor(formula, m.Groups["n"].Index);
            bool named = other == m.Groups["n"].Value;
            if (other == name || named && formula.AsSpan(m.Groups["n"].Index + other.Length).TrimStart() is [ '.' or '(' or '[', ..]) continue;
            if ((named ? valueOf(other) : Evaluate(other)) is not RowValue theirs || FindTable(theirs.Table) is not { } ot || RowPlace(ot, theirs.Row) is not var (theirFile, _)) continue;
            if (string.Equals(file, theirFile, Workbook.PathComparison)) continue;
            // (Or `after 最後の失敗 same 発信`: the rows alike to it, by what was chosen.)
            string theirName = System.Text.RegularExpressions.Regex.Escape(other);
            if (System.Text.RegularExpressions.Regex.IsMatch(formula, $@"(?<![\p{{L}}\p{{Nd}}_]){theirName}\s*\.|(?<![\p{{L}}\p{{Nd}}_]){theirName}(?:\s+within\s+\S+)?\s+same\s")) continue;
            string? ofFile = t.Columns.FirstOrDefault(c => c.Decl?.Formula?.Text.Trim() is "file()" or "stem()" or "path()")?.Name;
            string col = ofFile ?? "file", made = ofFile == null ? $", with `col file = file()` under '{t.Name}'" : "";
            // (Of a formula of a row alike, `after last(DL失敗) same 元`: a name for that row was asked for here,
            // and a line of the book written for it that nothing needed. Soro-Lab r107.)
            string how = $"`{m.Groups["w"].Value} {other} same {col}`{made}";
            return $"of another file than {other}, {Path.GetFileName(theirFile)}, which it is {m.Groups["w"].Value}: found among the rows of every file. Of the same file, {how}";
        }
        return null;
    }

    // What follows `after` at a place in a formula: a name, with what is in the brackets after it (`last(DL失敗)`,
    // `logs["a.log:3"]`) and any `[…]` after those.
    static string Anchor(string formula, int at)
    {
        int i = at;
        while (i < formula.Length && (char.IsLetterOrDigit(formula[i]) || formula[i] == '_')) i++;
        while (i < formula.Length && formula[i] is '(' or '[')
        {
            int depth = 0;
            char quoted = '\0';
            for (; i < formula.Length; i++)
            {
                char ch = formula[i];
                if (Lexer.Step(ref quoted, ch)) continue;
                if (ch is '(' or '[') depth++;
                else if (ch is ')' or ']' && --depth == 0) { i++; break; }
            }
        }
        return formula[at..i];
    }

    /// <summary>The `mark` lines under a table (a table looked at: under the table it is of).</summary>
    public IReadOnlyList<MarkDecl> MarksUnder(TableData t)
    {
        lock (_found) _marksUnder ??= Decl.Tables.GroupBy(d => d.Name).ToDictionary(g => g.Key, g => (IReadOnlyList<MarkDecl>)g.First().Marks);
        return _marksUnder.GetValueOrDefault(t.Name) ?? [];
    }

    Marks? MarksOf(TableData t)
    {
        var under = MarksUnder(t);
        // (A pivot's rows are of no file and no condition marks them: only a mark that names one of them.)
        bool pivot = t.Decl.IsPivot;
        if (pivot ? !BookMarks.Any(m => m.Row != null) : under.Count == 0 && BookMarks.Count == 0) return null;
        lock (_found) if (_found.TryGetValue(t, out var known)) return known;
        var marks = new Marks { Known = new bool?[t.RowCount] };
        // (The book's own, at its margin: rows of files, marked in every table that reads them. Then the table's.)
        foreach (var m in pivot ? BookMarks : BookMarks.Concat(under))
        {
            // (A row of no file a mark names, `mark 復帰 = first(稼働 where …)` of a pivot, a row written in the book:
            // marked where it stands, in its own table.)
            if (NamedMarkRow(m) is var (of, own) && ReferenceEquals(of, t)) marks.Rows.Add(own);
            if (pivot) continue;
            if (m.Condition != null) marks.Conditions.Add(m.Condition);
            if (NamedMarkPlace(m) is { } row) marks.Places.Add(row);
            foreach (var at in m.Named)
                if (Lexer.WholeText(at, out _) is { } key) marks.Keys.Add(key);
                else marks.Places.Add(at.Replace('\\', '/'));
        }
        if (pivot && marks.Rows.Count == 0) return null;
        lock (_found) return _found.TryAdd(t, marks) ? marks : _found[t];
    }

    // The row a named mark is, where it is written in no file (a row of a pivot, a row written in the book): its
    // table and its place there. A mark names any row; one of a file is marked by where it is written, in every
    // table that reads it (NamedMarkPlace), one of no file in its own table. (It was no mark: "the name for such a
    // row is a value", and one word for a row by a name became two by what table the row was of. Soro-Lab r53,
    // DESIGN.md §11.276.) Null: no row, or a row of a file.
    (TableData Of, int Row)? NamedMarkRow(MarkDecl m) =>
        m.Row is { } name && _values.TryGetValue(name, out var slot) && ReadValue(slot) is RowValue row && Of(row) is { } of && PlaceName(of, row.Row) == null
            ? (of, row.Row) : null;

    // Where the row a named mark is is written (`mark 最後の心拍 = 全体["internal/Robot0.log:37245"]`), as `at` gives it:
    // it is marked as `mark at` marks it, in every table that reads that row. Null: the value is no row, or a row of no
    // file (said: CheckMarks).
    string? NamedMarkPlace(MarkDecl m) =>
        m.Row is { } name && _values.TryGetValue(name, out var slot) && ReadValue(slot) is RowValue row && PlaceName(Of(row), row.Row) is { } place
            ? place.Replace('\\', '/') : null;

    /// <summary>The named marks (`mark NAME = ROW` at the margin) whose row is at a place, as <see cref="PlaceName"/> says it.</summary>
    public List<MarkDecl> NamedMarksAt(string place) =>
        [.. BookMarks.Where(m => m.Row != null && NamedMarkPlace(m) is { } at && string.Equals(at, place.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))];

    /// <summary>
    /// The names a row of a table is bookmarked by (`mark 最後の心拍 = 全体["Robot0.log:37245"]` at the margin), in the order of
    /// their lines: for the grid to show by its number, and say when it is gone to. Empty: no named mark is that row.
    /// </summary>
    public IReadOnlyList<string> MarkNames(TableData t, int row)
    {
        if (!BookMarks.Any(m => m.Row != null)) return [];
        if (PlaceName(t, row) is { } place) return [.. NamedMarksAt(place).Select(m => m.Row!)];
        var (own, at) = Named(t, row);
        return [.. BookMarks.Where(m => NamedMarkRow(m) is var (of, r) && ReferenceEquals(of, own) && r == at).Select(m => m.Row!)];
    }

    /// <summary>
    /// The lines of the book that bookmark a row of a table (as it is, or as a reader looks at it): `mark NAME = ROW`
    /// whose row it is, those first (the name is what the grid shows by the ★), then each `mark at` that says its place
    /// or its key. For the grid: a press on the ★ goes to the line. Empty: no line names it.
    /// </summary>
    public List<MarkDecl> MarksNaming(TableData t, int row)
    {
        (t, row) = Named(t, row);
        var found = new List<MarkDecl>();
        if (row < 0 || row >= t.RowCount) return found;
        var (table, at, _) = Under(t, row);
        string? key = t.Keys.Count > 0 ? RowLabel(t, row) : null;
        foreach (var m in BookMarks.Concat(MarksUnder(t)))
        {
            var places = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (NamedMarkPlace(m) is { } named) places.Add(named);
            foreach (var said in m.Named)
                if (!Lexer.IsTextMark(said[0])) places.Add(said.Replace('\\', '/'));
            if (table != null && places.Count > 0 && NamedRows(table, places).Contains(at)
                || key != null && m.Named.Any(said => Lexer.WholeText(said, out _) == key)
                || NamedMarkRow(m) is var (of, own) && ReferenceEquals(of, t) && own == row) found.Add(m);
        }
        return [.. found.OrderBy(m => m.Row == null)];
    }

    /// <summary>Whether a table marks rows at all (it has a `mark` line).</summary>
    public bool HasMarks(TableData t) => Named(t, 0).Table is { } named
        && (!named.Decl.IsPivot && (MarksUnder(named).Count > 0 || BookMarks.Count > 0 && named.RowCount > 0 && Under(named, 0).Table != null)
            || BookMarks.Any(m => m.Row != null) && MarksOf(named) is { Rows.Count: > 0 });

    // The table of the book a table looked at is of, and the row of it a row is: the same, or the one a reader's
    // filter and sort were laid on (a table without a name of its own, over the table that has the name).
    (TableData Table, int Row) Named(TableData t, int row)
    {
        while (!ReferenceEquals(FindTable(t.Name), t) && t.Source != null && t.Source.Name == t.Name)
        {
            row = row >= 0 && row < t.RowCount ? t.SourceRow(row) : -1;
            t = t.Source;
        }
        return (t, row);
    }

    /// <summary>
    /// How a row is named in a `mark at` line: the file it is read from and its line (`db.csv:3`), the file by its
    /// name alone when the table reads no other of that name; for a row no file holds, its key in quotes. Null: the
    /// row has neither.
    /// </summary>
    public string? MarkName(TableData t, int row)
    {
        if (PlaceName(t, row) is { } place) return place;
        return t.Keys.Count > 0 ? Lexer.Literal(RowLabel(t, row)) : null;
    }

    // `Robot.log:75177`, `internal/Robot.log:120`: a place as `at` says it, a file and a line.
    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*[^:""\s][^""]*:\d+\s*$")]
    private static partial System.Text.RegularExpressions.Regex PlaceSaid();

    // The row of a table at a place, as `at` or `mark at` says it (`全体["Robot.log:75177"]`, `robot["internal/Robot0.log:37245"]`:
    // the file by as much of its path as tells it): the row, or what is wrong (no row there, or more than one file of that
    // name). Each row by the file and the line it is read from, the line first: naming every row as `at` does took 35
    // seconds of a robot's 75,000 (DESIGN.md §11.111).
    (int Row, string? Wrong) RowAt(TableData t, string place) => _rowAt.GetOrAdd((t, place.Trim()), key =>
    {
        var (table, said) = key;
        int colon = said.LastIndexOf(':');
        if (colon <= 0 || !int.TryParse(said[(colon + 1)..], out int n)) return (-1, $"'{said}' is no place: a file and its line, Agent.log:120");
        string file = said[..colon].Replace('\\', '/');
        var found = new List<(int Row, string File)>();
        var (lines, rows) = _placed.GetOrAdd(table, Placed);
        int k = Array.BinarySearch(lines, n);
        while (k > 0 && lines[k - 1] == n) k--;
        for (; k >= 0 && k < lines.Length && lines[k] == n; k++)
        {
            var (under, at, _) = Under(table, rows[k]);
            if (under != null && RowPlace(under, at) is var (path, _) && Names(file, path)) found.Add((rows[k], path));
        }
        found.Sort((a, b) => a.Row.CompareTo(b.Row));
        return found.Select(f => f.File).Distinct(Workbook.PathComparer).Count() switch
        {
            0 => (-1, $"no row of '{table.Name}' is at {said}: {RowAbove(table, file, n) ?? "a row is named by its place as `at` gives it (a question lists it)"}"),
            1 => (found[0].Row, null),
            _ => (-1, $"'{file}' names {found.Count} files '{table.Name}' reads ({string.Join(", ", found.Select(f => FileName(f.File)).Distinct().Take(3))}): name one by its folder too, {table.Name}[\"{FileName(found[0].File)}:{n}\"]"),
        };
    });
    readonly System.Collections.Concurrent.ConcurrentDictionary<(TableData, string), (int, string?)> _rowAt = new();

    // Of a line no row begins at, the row it is under: a stack trace, a message under its time, go on the row above them,
    // and the place of a line read in the file itself names that line. Null: no row of such a file above it, or of more
    // than one file. Soro-Lab r105, DESIGN.md §11.397.
    string? RowAbove(TableData table, string file, int n)
    {
        if (DataFiles.Where(f => Names(file, f)).Take(2).ToList() is not [var its]) return null;
        var (lines, rows) = _placed.GetOrAdd(table, Placed);
        int k = Array.BinarySearch(lines, n);
        for (k = k < 0 ? ~k - 1 : k - 1; k >= 0; k--)
        {
            var (under, at, _) = Under(table, rows[k]);
            if (under != null && RowPlace(under, at) is var (path, _) && string.Equals(path, its, PathComparison))
                return $"the row above that line is at {FileName(path)}:{lines[k]} (a line that begins no row goes on the row above it, or is left out by what the table reads)";
        }
        return null;
    }

    // The rows of a table by the line each is written on, the lines in order (of whichever file: the files of a line are
    // told when one is asked). Put so once for a table: each place asked went over all its rows, and a column that names
    // every row's own place (`first(t where … after at)`, `at` no column of the table) went over the rows for each row.
    (int[] Lines, int[] Rows) Placed(TableData table)
    {
        var lines = new List<int>(table.RowCount);
        var rows = new List<int>(table.RowCount);
        for (int r = 0; r < table.RowCount; r++)
        {
            var (under, at, _) = Under(table, r);
            if (under == null || RowPlace(under, at) is not var (path, line)) continue;
            lines.Add(PlaceLine(under, path, line));
            rows.Add(r);
        }
        var (byLine, theirs) = (lines.ToArray(), rows.ToArray());
        Array.Sort(byLine, theirs);
        return (byLine, theirs);
    }
    readonly System.Collections.Concurrent.ConcurrentDictionary<TableData, (int[] Lines, int[] Rows)> _placed = new();

    // The row at a place, as a time is asked of it (`around "Robot0.log:37245"`, `after "Robot0.log:37245"`): of the table
    // looked in, or, when it reads no such row, of the first table of the book that does (the place an overview of one
    // table gave, asked about in another). Null with what is wrong, as the table looked in says it.
    RowValue? RowAtPlace(TableData t, string place, out string? wrong, bool line = false)
    {
        (int row, wrong) = RowAt(t, place);
        // (A row is named by its table's name, and that name is the book's table: of the rows a table with a `where` reads
        // before it keeps some, which go by the same name, the row is another number, or none. `after this.at` where `at`
        // was no column, under a table with a `where`: the number of the row read was taken for a row of the table kept,
        // past its last row, and the book could not be opened. Random edits, number 1580; DESIGN.md §11.425.)
        var named = _tables.GetValueOrDefault(t.Name);
        if (row >= 0 && ReferenceEquals(named, t)) return new RowValue(t.Name, row);
        if (row >= 0)
        {
            if (named != null && RowAt(named, place) is (>= 0 and var kept, _)) return new RowValue(named.Name, kept);
            wrong = $"no row of '{t.Name}' is at {place.Trim()}";
        }
        // (Which tables the book has is noted by nothing read here: worked out again in the next version, not taken. A row
        // that found its place in no table went on saying so after a table that reads it was added. Random edits, number
        // 1497; DESIGN.md §11.407.)
        if (_making is { } making) making.Loose = true;
        foreach (var other in _tables.Values)
        {
            if (ReferenceEquals(other, t) || !other.Built || other.Decl.IsPivot || other.Keys.Count > 0 || line && PairOf(other) != null) continue;
            if (RowAt(other, place) is (>= 0 and var there, _)) { wrong = null; return new RowValue(other.Name, there); }
        }
        return null;
    }

    // The line at a place, as a time is said by it (`after "Robot0.log:37245"`, `at`, `around`, `during … to next`, `within
    // 3 rows` of it): a place is a line of a file, one moment, with the lines of its second before it and after it. Asked
    // of the rows of a pair it is that line too, the row of the table the pair is made from, not the row of the pair
    // that began on it, which is a time from one moment to another: `count(jobs where after "Robot0.log:120")` was the
    // jobs begun after the line where the condition was read on the file's rows (a `where`, an aggregate's), and after
    // the job begun on that line had ended where each row of the pair was asked (a column, `if`, a subset); and the one
    // or the other by whether a job began on that very line. A row of a pair is said by itself, `first(jobs where …)`.
    // DESIGN.md §11.445.
    RowValue? LineAt(TableData t, string place, out string? wrong)
    {
        for (int depth = 0; depth < 32 && PairOf(t) is { Source: { } from }; depth++) t = from;
        return RowAtPlace(t, place, out wrong, true);
    }

    // Of a text where a moment is asked that is no place, `logs at "Update_2026-12-22"`: how a place is written, and,
    // where it is a part of the name of a file the book reads, how the rows of that file are asked. (It was "takes a
    // time … but it is text", of a word that takes a text, "FILE:LINE". Soro-Lab r102, DESIGN.md §11.394.) Nothing of
    // anything but a text.
    string NoPlace(TableData? asked, Value v)
    {
        if (v is not TextValue { S: var said }) return "";
        string part = System.Text.RegularExpressions.Regex.Replace(said.Trim(), @":\d+$", "").Replace('\\', '/');
        var files = part.Length == 0 ? [] : DataFiles.Where(f => FileName(f).Contains(part, StringComparison.OrdinalIgnoreCase)).ToList();
        if (files.Count == 0) return $": a place is a file and its line, \"FILE:LINE\", as `at` gives it{(part.Length > 0 ? $", and no file the book reads has {Lexer.Literal(part)} in its name" : "")}";
        // (The table asked, where it reads the file; else the first that does: a pivot has no file.)
        var reads = asked != null && asked.Files.Contains(files[0], Workbook.PathComparer) ? asked
            : Tables.FirstOrDefault(t => !t.Decl.IsPivot && !t.Decl.SaidAsPair && t.Files.Contains(files[0], Workbook.PathComparer));
        return $": a place is a file and its line, {Lexer.Literal(FileName(files[0]) + ":1")}. {(files.Count == 1 ? "One file" : $"{files.Count:#,0} files")} the book reads {(files.Count == 1 ? "has" : "have")} {Lexer.Literal(part)} in the name"
            + (reads != null ? $"; {(files.Count == 1 ? "its rows" : "the rows of the first")}: `{reads.Name} where file() = {Lexer.Literal(FileName(files[0]))}`" : "");
    }

    /// <summary>Where a row is written, as `mark at` names it: the file and its line (`db.csv:3`, the line as the file has it). Null: in no file.</summary>
    public string? PlaceName(TableData t, int row) => PlaceName(t, row, false);

    // (`lines`: said in a cell of that very row, which then holds the line it is on: noted as `line()` notes it
    // (Under), so that a chunk kept when a row is put in above it does not keep the line it was on.)
    string? PlaceName(TableData t, int row, bool lines)
    {
        var (table, at, _) = Under(t, row, lines);
        if (table == null || RowPlace(table, at) is not var (file, line)) return null;
        return $"{FileName(file)}:{PlaceLine(table, file, line)}";
    }

    // `at` of a row, as a value: where it is written, empty of a row of no file. Of a row of a pivot, or of a table made
    // from one, no place: each stands for several rows of the source, and it was empty without a word wherever but the
    // pivot's own column said `at` (`this.at`, `pivot["x"].at`, `first(pivot).at`, a question's `show at`). Code
    // review of 2026-12-21, 13 (the pivot's own column: Soro-Lab r89, DESIGN.md §11.345).
    Value Place(TableData t, int row, bool lines)
    {
        if (PlaceName(t, row, lines) is { Length: > 0 } place) return new TextValue(place);
        return PivotUnder(t, row) is { } pivot && pivot.Find("at") == null ? AtOfPivot(pivot) : EmptyValue.Instance;
    }

    ErrorValue AtOfPivot(TableData pivot) => new("SR208", $"'at' is where a row of '{pivot.Source?.Name}' is written, and each row of '{pivot.Name}' stands for several of them: where the first of them is written is first(at), the last last(at)");

    // The pivot a row is of, itself or through the tables made from it, one after another (Under stops at it, with no
    // place); null: none.
    TableData? PivotUnder(TableData t, int row)
    {
        while (row >= 0 && row < t.RowCount)
        {
            Note(t.Rows);
            if (t.Decl.IsPivot) return t;
            if (t.Source is not { } from || t.Columns.Any(c => c.Joined != null)) return null;
            (t, row) = (from, t.SourceRow(row));
        }
        return null;
    }

    /// <summary>
    /// Whether the text a table reads a file by has no line of names over its rows, so that the line of a row in it is
    /// its line in the file (from 1) as it stands: rows of JSON, columns at fixed places that the book names. Else the
    /// line under it is.
    /// </summary>
    internal static bool Headless(TableData table, string file) => table.Decl.EachFile || table.Decl.Pattern != null || JsonRows.Is(file) || table.Decl.Widths != null && table.Decl.ColumnNames != null;

    /// <summary>
    /// The line a place names (`db.csv:3`, `成績.xlsx/課題1:7`) of a row that starts on a line of the file read (from 0): of a CSV
    /// file, that line from 1 (the line of names is 1); of a text whose first line is a row (<see cref="Headless"/>), the
    /// line from 0 (so that the first row is 1); of a sheet of Excel, its row of the sheet (DESIGN.md §11.228).
    /// </summary>
    /// <para>Of rows of JSON, the line of the file it was read from (a cell of several lines takes lines of the CSV, and a
    /// blank line is no row: DESIGN.md §11.239).</para>
    internal static int PlaceLine(TableData table, string file, int line) =>
        table.Made.GetValueOrDefault(file) is { } made && JsonRows.Laid(made) is { } json ? json.Place(line)
        : Sheets.Laid(table.Made.GetValueOrDefault(file) ?? file) is { } sheet ? sheet.Row(line) : Headless(table, file) ? line : line + 1;

    /// <summary>The line (from 0) of the file read that a place's line names (<see cref="PlaceLine"/> the other way); -1: none.</summary>
    internal static int LineOfPlace(TableData table, string file, int n) =>
        table.Made.GetValueOrDefault(file) is { } made && JsonRows.Laid(made) is { } json ? json.Line(n)
        : Sheets.Laid(table.Made.GetValueOrDefault(file) ?? file) is { } sheet ? sheet.Line(n) : Headless(table, file) ? n : n - 1;

    /// <summary>
    /// The line of a file's own grid (from 1, its line of names 1) that a place's line names, of a file read by itself: of rows
    /// of JSON and of a sheet of Excel, the line its row is set out on in the CSV made of it (of JSON whose lines are each a
    /// row, one more than its place). -1: none.
    /// </summary>
    public static int GridLine(string file, int n) => Sheets.Laid(file) is { } sheet ? sheet.Line(n) is >= 0 and var line ? line + 1 : -1
        : JsonRows.Is(file) ? (JsonRows.LaidAlone(file) is { } json ? json.Line(n) is >= 0 and var at ? at + 1 : -1 : n + 1) : n;

    /// <summary>The line a place names of a line of a file's own grid (from 1): <see cref="GridLine"/> the other way.</summary>
    public static int PlaceOfGridLine(string file, int line) => Sheets.Laid(file) is { } sheet ? sheet.Row(line - 1)
        : JsonRows.Is(file) ? (JsonRows.LaidAlone(file) is { } json ? json.Place(line - 1) : line - 1) : line;

    /// <summary>
    /// A file the book reads, as a `mark at` line names it: by its name alone, or, when the book reads another of that
    /// name, by as much of its path as tells it from those (`internal/Robot.log`). DESIGN.md §11.102.
    /// </summary>
    public string FileName(string file)
    {
        // (What is being made reads the names of the files: made again when files of one name come or go. §11.524.)
        if (_making is { } noting && _namesFact is { } fact) noting.Read(fact, false);
        if (_allFiles is not { } all) return FileName(file, DataFiles);
        if (!_fileNames.TryGetValue(file, out var name)) _fileNames[file] = name = FileName(file, all);
        return name;
    }

    // The name of each file, by all the files the book reads, which are found before any table is made (FindAllFiles), and
    // worked out when it is first asked: a place is named on every row the preview or a report shows, which is no time to
    // go through the others.
    volatile IReadOnlyList<string>? _allFiles;
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _fileNames = new(Workbook.PathComparer);
    // What the names are by (the files of one name, FindAllFiles), and the fact a unit that asked a name read.
    string _namesSaid = "";
    Calc? _namesFact;

    // `file()` of a row: the name its file is said by, as its place says it (`at` is `file()`, `:`, `line()`): the name
    // alone, or with as many of its folders as tell it from another file of that name the book reads. What it said of the
    // last file is kept, on each thread and of this book: the rows of a file stand together (as OfFile keeps the others).
    // (Of this book by a mark of its own, not by the book: a thread that is done with a book does not keep it.)
    [ThreadStatic] static (object? Book, string? File, Value? Said) t_fileSaid;
    readonly object _fileNamesOf = new();

    Value FileSaid(string file)
    {
        var (book, last, said) = t_fileSaid;
        if (ReferenceEquals(book, _fileNamesOf) && (ReferenceEquals(last, file) || last == file))
        {
            if (_making is { } noting && _namesFact is { } fact) noting.Read(fact, false);
            return said!;
        }
        said = new TextValue(FileName(file));
        t_fileSaid = (_fileNamesOf, file, said);
        return said;
    }

    string FileName(string file, IReadOnlyList<string> files)
    {
        // (Of a file unpacked from an archive, its path in the archive: `case.zip/logs/Robot.log`. DESIGN.md §11.224.)
        var parts = Path.GetRelativePath(FilesDir, Packed.Shown(file)).Replace('\\', '/').Split('/');
        // (Of a file outside the book's folder, no end that climbs out of it: `../x.log` names no file, as Names reads it.)
        for (int k = parts.Length - 1, from = Array.LastIndexOf(parts, "..") + 1; k >= from; k--)
        {
            var tail = string.Join('/', parts[k..]);
            bool other = false;
            foreach (var f in files)
                if (!string.Equals(f, file, Workbook.PathComparison) && Names(tail, f)) { other = true; break; }
            if (!other) return tail;
        }
        // (No end of its path tells it from the others: the whole of it.)
        return FullPath(file);
    }

    /// <summary>
    /// Whether a `mark at` line names a file so (`Robot.log`, `internal/Robot.log`, its path from the book's files, or
    /// its whole path): the end of its path, folder by folder.
    /// </summary>
    internal bool Names(string said, string file)
    {
        said = Expanded(said).Replace('\\', '/').Trim('/');
        if (said.Length == 0) return false;
        var path = FullPath(file);
        if (Path.IsPathRooted(said)) return string.Equals(Path.GetFullPath(said).Replace('\\', '/'), path, StringComparison.OrdinalIgnoreCase);
        return path.Length > said.Length && path[^(said.Length + 1)] == '/' && path.EndsWith(said, StringComparison.OrdinalIgnoreCase);
    }

    // A file's whole path, with `/` between its folders: asked of the same few files again and again, so kept.
    string FullPath(string file) => _fullPaths.GetOrAdd(file, static f => Path.GetFullPath(Packed.Shown(f)).Replace('\\', '/'));
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _fullPaths = new(StringComparer.Ordinal);

    /// <summary>
    /// The rows of files that the book marks at its margin (`mark at FILE:LINE`): each file by its path, and the line
    /// as the file's own grid counts it (from 1; for rows of JSON, one more than the line of the file), and the name of
    /// a named mark (`mark NAME = ROW`; null of a `mark at`).
    /// </summary>
    public IEnumerable<(string File, int Line, string? Name)> MarkedAtMargin()
    {
        foreach (var (place, name) in BookMarks.SelectMany(m => m.Named.Select(p => (p, (string?)null))
                     .Concat(NamedMarkPlace(m) is { } row ? [(row, m.Row)] : [])))
        {
            int colon = place.LastIndexOf(':');
            if (colon <= 0 || !int.TryParse(place[(colon + 1)..], out int n)) continue;
            string said = place[..colon].Replace('\\', '/');
            foreach (var file in DataFiles)
                if (Names(said, file))
                    if (GridLine(file, n) is >= 0 and var line) yield return (file, line, name);
        }
    }

    /// <summary>Where a row of a table is written: the file and the line of it (from 0), followed down to the table that reads the file. Null: in no file.</summary>
    public (string File, int Line)? PlaceOf(TableData t, int row)
    {
        var (table, at, _) = Under(t, row);
        return table == null ? null : RowPlace(table, at);
    }

    /// <summary>Whether a row of a table (as it is, or as a reader looks at it) is marked.</summary>
    public bool IsMarked(TableData t, int row)
    {
        // (A table looked at through a filter or a sort: the row of the table itself.)
        (t, row) = Named(t, row);
        if (MarksOf(t) is not { } marks || row < 0 || row >= t.RowCount) return false;
        // (The marked rows found already: looked up among them.)
        if (marks.All is { } all) return Array.BinarySearch(all, row) >= 0;
        return IsMarked(t, row, marks);
    }

    bool IsMarked(TableData t, int row, Marks marks)
    {
        if (row < marks.Known.Length && marks.Known[row] is { } known) return known;
        bool marked = NamedHere(t, row, marks);
        for (int i = 0; !marked && i < marks.Conditions.Count; i++)
            marked = Eval(marks.Conditions[i].Root, new Ctx(t, row, null, marks.Conditions[i], null)) is BoolValue { B: true };
        if (row < marks.Known.Length) marks.Known[row] = marked;
        return marked;
    }

    // Whether a `mark at` names a row: by the place it is written (its file and line), or by its key.
    bool NamedHere(TableData t, int row, Marks marks)
    {
        if (marks.Rows.Contains(row)) return true;
        if (marks.Places.Count > 0)
        {
            // The row of the table that reads the file: is it one of those the places name? (Which rows those are is
            // found once for such a table, from the places: nothing is put into words for every row.)
            var (table, at, _) = Under(t, row);
            if (table != null)
            {
                HashSet<int>? rows;
                lock (marks.Named) if (!marks.Named.TryGetValue(table, out rows)) marks.Named[table] = rows = NamedRows(table, marks.Places);
                if (rows.Contains(at)) return true;
            }
        }
        return marks.Keys.Count > 0 && t.Keys.Count > 0 && marks.Keys.Contains(RowLabel(t, row));
    }

    /// <summary>
    /// Whether a `mark at` names a row of a table (as it is, or as a reader looks at it): a row bookmarked by hand, kept
    /// apart from the rows a condition marks (DESIGN.md §11.71). A row may be both.
    /// </summary>
    public bool IsNamed(TableData t, int row)
    {
        (t, row) = Named(t, row);
        return MarksOf(t) is { } marks && row >= 0 && row < t.RowCount && NamedHere(t, row, marks);
    }

    /// <summary>
    /// The rows of a table that a `mark at` names, in its own order: found once for a version of the book. Of a table
    /// that reads its files itself and names no row by its key, they are the rows the places name, looked up, no row
    /// gone through; else each row is asked.
    /// </summary>
    public int[] NamedMarkedRows(TableData t)
    {
        t = Named(t, 0).Table;
        if (MarksOf(t) is not { } marks || marks.Places.Count == 0 && marks.Keys.Count == 0 && marks.Rows.Count == 0) return [];
        if (marks.NamedAll != null) return marks.NamedAll;
        int[] rows;
        if (marks.Keys.Count == 0 && marks.Rows.Count == 0 && t.RowCount > 0 && ReferenceEquals(Under(t, 0).Table, t))
        {
            HashSet<int>? named;
            lock (marks.Named) if (!marks.Named.TryGetValue(t, out named)) marks.Named[t] = named = NamedRows(t, marks.Places);
            rows = [.. named.Order()];
        }
        else rows = [.. Enumerable.Range(0, t.RowCount).Where(r => NamedHere(t, r, marks))];
        return marks.NamedAll = rows;
    }

    /// <summary>
    /// Why a row of a table (as it is, or as a reader looks at it) is marked: whether a `mark at` names it (by its file
    /// and line, or its key: such a mark is taken away from the preview), and the `mark where CONDITION` lines that hold for
    /// it (changed only in the book). Neither: the row is not marked.
    /// </summary>
    public (bool Named, List<MarkDecl> Conditions) WhyMarked(TableData t, int row)
    {
        (t, row) = Named(t, row);
        var conditions = new List<MarkDecl>();
        if (MarksOf(t) is not { } marks || row < 0 || row >= t.RowCount) return (false, conditions);
        bool named = NamedHere(t, row, marks);
        if (!t.Decl.IsPivot)
            foreach (var m in BookMarks.Concat(MarksUnder(t)))
                if (m.Condition is { } condition && Eval(condition.Root, new Ctx(t, row, null, condition, null)) is BoolValue { B: true }) conditions.Add(m);
        return (named, conditions);
    }

    /// <summary>
    /// The marked rows of a table, in its own order: a unit of the book (DESIGN.md §11.25), made when they are first
    /// asked for (the grid of a file marks them, a reader asks for the marked rows alone), and taken from the version
    /// before while its `mark` lines, its rows and what their conditions read stay. A condition is asked of a file's table
    /// chunk by chunk, each the unit a `where` of the same text reads too: when the log grows, only its new chunks.
    /// </summary>
    public int[] MarkedRows(TableData t)
    {
        t = Named(t, 0).Table;
        if (MarksOf(t) is not { } marks) return [];
        // (Asked while a unit is made, a look at the marked rows alone: through the unit, which notes that it was read. Given
        // as they were found, the look read nothing of the marks, and was taken as it was when they changed. §11.376.)
        if (marks.All != null && _making == null) return marks.All;
        // (A table of no unit of its own, made to look at another: worked out, not kept.)
        if (t.Key == null || !ReferenceEquals(TableOf(t.Key), t)) return marks.All = MarkedNow(t, marks);
        // (And where the rows named marks are: `first(全体 where …)` finds another row when the files change.)
        var green = new Green([.. BookMarks.Concat(MarksUnder(t)).Select(m => m.At), .. BookMarks.Select(NamedMarkPlace), .. marks.Rows.Order().Select(r => (object)r)]);
        lock (_units) { _asked = true; return marks.All = Made(new LeafKey("marked", t.Key, t.Name), green, () => MarkedNow(t, marks)); }
    }

    int[] MarkedNow(TableData t, Marks marks)
    {
        Note(t.Rows);
        // (And what columns it has: a table of several sources whose columns come to be mistakes has the same rows and
        // none of them is of a file any more, so that no place names one. The rows marked before were taken as they
        // were, a ★ on a row the book opened anew does not mark. Random edits, number 263; DESIGN.md §11.275.)
        Listed(FactKey.Columns, t);
        var marked = new bool[t.RowCount];
        // The rows a place or a key names: asked of every row only when the book names some.
        if (marks.Places.Count > 0 || marks.Keys.Count > 0 || marks.Rows.Count > 0)
        {
            // (A key is asked of its cells as they are, which notes nothing: its columns are noted.)
            if (marks.Keys.Count > 0) foreach (var k in KeysOf(t)) Note(t, k);
            var named = new Marks { Places = marks.Places, Keys = marks.Keys, Rows = marks.Rows, Known = new bool?[t.RowCount], Named = marks.Named };
            for (int r = 0; r < t.RowCount; r++) marked[r] = IsMarked(t, r, named);
        }
        // The rows a condition holds for: of a file's table, the rows its chunks keep; else (or when a row of it cannot
        // be told) asked of each row.
        foreach (var condition in marks.Conditions)
        {
            if (KeptByChunks(condition.Root, condition, t) is { } chunks)
                foreach (var (first, of) in chunks) foreach (int r in of.Rows) marked[first + r] = true;
            else
                for (int r = 0; r < t.RowCount; r++)
                    if (!marked[r] && Eval(condition.Root, new Ctx(t, r, null, condition, null)) is BoolValue { B: true }) marked[r] = true;
        }
        var rows = new List<int>();
        for (int r = 0; r < marked.Length; r++) if (marked[r]) rows.Add(r);
        return [.. rows];
    }

    /// <summary>
    /// Of rows in an order (those a reader looks at), the ones that are marked, each with so many rows before and
    /// after it in that order (`around` 0: the marked rows alone). The order stays.
    /// </summary>
    public List<int> About(TableData t, IReadOnlyList<int> order, int around)
    {
        var marked = MarkedRows(t).ToHashSet();
        var keep = new bool[order.Count];
        // (Each marked row opens a stretch; stretches that meet are one.)
        for (int i = 0, until = -1; i < order.Count; i++)
        {
            if (!marked.Contains(order[i])) continue;
            for (int k = Math.Max(Math.Max(i - around, until + 1), 0); k <= Math.Min(i + around, order.Count - 1); k++) keep[k] = true;
            until = Math.Min(i + around, order.Count - 1);
        }
        var rows = new List<int>();
        for (int i = 0; i < order.Count; i++) if (keep[i]) rows.Add(order[i]);
        return rows;
    }

    // The row a formula begins by asking for, `last(ジョブ before 時刻)` of `last(ジョブ before 時刻).jobId`, as it is
    // written (its blanks made one); null: it begins with no such call, or is the call alone.
    static string? RowAsked(string formula)
    {
        var tokens = Lexer.Tokenize(formula);
        if (tokens.Count < 4 || tokens[0] is not { Kind: Tok.Name, Text: "first" or "last" or "largest" or "smallest" } || tokens[1] is not { Kind: Tok.Sym, Text: "(" }) return null;
        int depth = 0;
        for (int i = 1; i < tokens.Count; i++)
        {
            if (tokens[i] is { Kind: Tok.Sym, Text: "(" or "[" }) depth++;
            else if (tokens[i] is { Kind: Tok.Sym, Text: ")" or "]" } && --depth == 0)
                return i + 1 < tokens.Count && tokens[i + 1] is { Kind: Tok.Sym, Text: "." } ? Spaced(tokens.Take(i + 1), formula) : null;
        }
        return null;

        // (As one writes it: no blank inside the brackets, about a point, before a comma.)
        static string Spaced(IEnumerable<Token> said, string formula)
        {
            var text = new System.Text.StringBuilder();
            Token? before = null;
            foreach (var t in said)
            {
                bool tight = before is not { } last || last is { Kind: Tok.Sym, Text: "(" or "[" or "." } || t is { Kind: Tok.Sym, Text: ")" or "]" or "." or "," }
                    || t is { Kind: Tok.Sym, Text: "(" or "[" } && last.Kind == Tok.Name;
                if (!tight) text.Append(' ');
                text.Append(t.Kind == Tok.String ? formula[t.Start..t.End] : t.Text);
                before = t;
            }
            return text.ToString();
        }
    }

    // One row asked for by two columns of a table, `col 前のジョブ = last(ジョブ before 時刻).jobId` and `col 前のジョブの終了
    // = last(ジョブ before 時刻).終了`: the question is written twice, and the one changed later is one of them. Said,
    // with the column that holds the row. Soro-Lab r51, DESIGN.md §11.259.
    void SayRowsAskedTwice()
    {
        foreach (var d in Decl.Tables)
            foreach (var twice in d.Cols.Where(c => c.Formula != null && c.For == null).Select(c => (Col: c, Row: RowAsked(c.Formula!.Text))).Where(c => c.Row != null).GroupBy(c => c.Row!).Where(g => g.Count() > 1))
                Say(new Diagnostic("SR278", Severity.Info, $"{string.Join(", ", twice.Select(c => $"'{c.Col.Name}'"))} of '{d.Name}' each ask for the same row, `{twice.Key}`: ask once, `col found = {twice.Key}`, and read its columns by that name (`found.COLUMN`); `hidden col found = …` where the row itself is not to be shown", 0), twice.First().Col.At);
    }

    // `時刻 > 途絶.前 and 時刻 < 途絶.後`, written where `during 途絶` says the same: a time held between two times of
    // one row of a pair or a pivot, which are the very ends of the time that row stands for. What to write in its
    // place, for each such in a formula (or in what a page quotes); none where the two are not its ends, or not as
    // `during` takes them (a silence without its two rows, a job and a run with theirs). The handbook says `during`,
    // and was read, and the two times were written all the same, with nothing said. Soro-Lab r52, DESIGN.md §11.275.
    List<string> BetweenEnds(string text)
    {
        var said = new List<string>();
        List<Token> tokens;
        try { tokens = Lexer.Tokenize(text); }
        catch (Exception e) when (e is SyntaxException or OverflowException) { return said; }
        bool Sym(int i, params string[] any) => i >= 0 && i < tokens.Count && tokens[i].Kind == Tok.Sym && any.Contains(tokens[i].Text);
        bool Name(int i) => i >= 0 && i < tokens.Count && tokens[i].Kind == Tok.Name;
        // (`時刻 > 途絶.前`: five tokens, with nothing before the name nor after the column that goes on from them.)
        bool Held(int i) => Name(i) && Sym(i + 1, ">", ">=", "<", "<=") && Name(i + 2) && Sym(i + 3, ".") && Name(i + 4) && !Sym(i - 1, ".") && !Sym(i + 5, ".", "(", "[");
        for (int i = 0; i + 10 < tokens.Count; i++)
        {
            if (!Held(i) || !(Name(i + 5) && tokens[i + 5].Text == "and") || !Held(i + 6)) continue;
            var (one, other) = (tokens[i + 1].Text, tokens[i + 7].Text);
            if (tokens[i].Text != tokens[i + 6].Text || tokens[i + 2].Text != tokens[i + 8].Text || one[0] == other[0]) continue;
            int low = one[0] == '>' ? i : i + 6, high = one[0] == '>' ? i + 6 : i;
            string name = tokens[i + 2].Text;
            if (!_values.TryGetValue(name, out var slot) || ReadValue(slot) is not RowValue row || Of(row) is not { } of || GroupsOf(of) == null && PairOf(of) == null) continue;
            if (of.Find(tokens[low + 4].Text) is not { } from || of.Find(tokens[high + 4].Text) is not { } to) continue;
            if (Moment(Read(of, row.Row, from)) is not { } since || Moment(Read(of, row.Row, to)) is not { } until) continue;
            if (this.Held(of, row.Row, out _) is not var (began, ended)) continue;
            // (As the row's time is held: from a tick of it up to one not of it.)
            if (since.Ticks + (tokens[low + 1].Text == ">" ? 1 : 0) != began || until.Ticks + (tokens[high + 1].Text == "<" ? 0 : 1) != ended) continue;
            said.Add($"`{text[tokens[i].Start..tokens[i + 10].End]}` is `during {name}`: '{name}' is a row of '{of.Name}', which stands for that very time, and `during` it are the rows written in it (count(TABLE where … during {name})). One condition for the two, and it stays right when what the row is called changes");
        }
        return said;
    }

    // A count of a table's rows over the count of the rows of a pair or a pivot, quoted in a page, `{{ round(count(nvtopps
    // where 内容 = "…") / count(稼働)) }}`: how many there are for each of its rows on the whole. A sentence that says "each
    // time five" or "the same every time" says more than it holds: every row may have its own. The count each row has is
    // a column of it, and `only` says the one number they all have, or that they differ (SR307). Soro-Lab r75: "five for
    // each start, the same every time" was written of a rounded mean, and no check said whether it was so.
    string? PerRowOnTheWhole(string text)
    {
        Formula quoted;
        try { quoted = ExprParser.Parse(text); } catch (SyntaxException) { return null; }
        var e = quoted.Root;
        if (e is CallExpr { Name: "round" or "floor" or "ceil", Args: [var inner, ..] }) e = inner;
        if (e is not BinaryExpr { Op: "/", Left: CallExpr { Name: "count", Arg: PathExpr { Segs: [NameSeg counted] } } left, Right: CallExpr { Name: "count", Arg: PathExpr { Segs: [NameSeg per] }, Where: null } }) return null;
        if (counted.Name == per.Name || !_tables.TryGetValue(per.Name, out var rows) || !_tables.ContainsKey(counted.Name) || GroupsOf(rows) == null && PairOf(rows) == null) return null;
        string condition = left.Where is { } w ? $" where {quoted.Slice(w)}" : "";
        // (Of the runs of those very rows, a row is its rows: RunRows.)
        string each = rows.RunsOf != null && rows.Decl.SourceTable == counted.Name ? $"count({condition.TrimStart()})" : $"count({counted.Name}{condition} during this)";
        return $"`{text.Trim()}` is how many rows of '{counted.Name}' there are for each row of '{per.Name}' on the whole, not that each has so many: "
            + $"the count each has is a column of it, `col n = {each}` under {per.Name}, and {{{{ only({per.Name}.n) }}}} gives the one number they all have (or says they differ), "
            + $"{{{{ min({per.Name}.n) }}}} and {{{{ max({per.Name}.n) }}}} how far apart they are";
    }

    void SayBetweenEnds()
    {
        void Look(Formula? f, Statement at) { if (f != null && f.Text.Contains(" and ", StringComparison.Ordinal)) foreach (var said in BetweenEnds(f.Text)) Say(new Diagnostic("SR280", Severity.Info, said, 0), at); }
        foreach (var v in Decl.Values) Look(v.Formula, v.At);
        foreach (var c in Decl.Checks) Look(c.Formula, c.At);
        foreach (var d in Decl.Tables)
        {
            foreach (var c in d.Cols) if (c.For == null) Look(c.Formula, c.At);
            foreach (var c in d.Checks) Look(c.Formula, c.At);
        }
    }

    // The log a file is the oldest kept of, when that log is written in turn and the file is one it was turned over to:
    // `stats_log.previous.txt` (a word of turning over), or `app.log.3` beside `app.log.1` and `app.log.2` (the highest
    // number). Null of any other file: the one written now, a file of a day, a log never turned over.
    static string? OldestKept(string file, IReadOnlyList<string> files)
    {
        string stem = Path.GetFileNameWithoutExtension(file), series = SeriesOf(stem);
        if (TurnedOver().IsMatch(stem)) return series;
        if (System.Text.RegularExpressions.Regex.Match(Path.GetFileName(file), @"\.\w+\.(\d{1,3})$") is not { Success: true } numbered) return null;
        int mine = int.Parse(numbered.Groups[1].Value);
        foreach (var other in files)
            if (string.Equals(Path.GetDirectoryName(other), Path.GetDirectoryName(file), Workbook.PathComparison)
                && string.Equals(SeriesOf(Path.GetFileNameWithoutExtension(other)), series, StringComparison.OrdinalIgnoreCase)
                && System.Text.RegularExpressions.Regex.Match(Path.GetFileName(other), @"\.\w+\.(\d{1,3})$") is { Success: true } n && int.Parse(n.Groups[1].Value) > mine)
                return null;
        return series;
    }

    /// <summary>What is wrong with the `mark` lines of the tables: a condition that is not one, said at its line.</summary>
    void CheckMarks()
    {
        SayBetweenEnds();
        // (SR285, a mark of the rows a condition keeps that starred most of its table, is gone with such marks: the rows
        // of a condition by a name are a `subset`, which stars none. DESIGN.md §11.349.)
        // A place that names more than one file the book reads (Robot.log in two folders): every one of them is marked,
        // which is seldom what was meant. Said, with how to name one. DESIGN.md §11.102.
        var files = DataFiles;
        // (Each of them was found before the tables were made, and is named by all of them: FindAllFiles.)
        System.Diagnostics.Debug.Assert(_allFiles is { } found && files.All(f => found.Contains(f, PathComparer)), "a file read that FindAllFiles did not find");
        foreach (var m in BookMarks) if (m.Row is { } named) SayNamedRow(named, "mark", m.At);
        foreach (var v in Decl.Values) if (!v.OfMark && PicksARow(v.Formula.Root)) SayNamedRow(v.Name, "value", v.At);

        // What picks one row of a table: `first(T where …)`, `T["key"]` (not a column of it, `first(T.col)`).
        bool PicksARow(Expr e) => e switch
        {
            CallExpr { IsAggregate: true, IsWindow: false, Name: "first" or "last" or "largest" or "smallest" or "only", Arg: PathExpr { Segs: [NameSeg { Name: var of }] } } => _tables.ContainsKey(of),
            PathExpr { Segs: [NameSeg { Name: var of }, IndexSeg] } => _tables.ContainsKey(of),
            _ => false,
        };

        // A row by a name (`mark NAME = ROW`, `value NAME = ROW`): what is wrong with it, or may come to be.
        void SayNamedRow(string name, string word, Statement at)
        {
            // (A named mark marks its row, or it is said why it marks nothing. DESIGN.md §11.115.)
            if (_values.TryGetValue(name, out var slot) && ReadValue(slot) is EmptyValue)
            {
                // (Of a pair of `gap … over usual` that keeps no row: why it has none. DESIGN.md §11.520.)
                string none = AggregatesIn(slot.Decl.Formula.Root).Select(c => c.Arg is PathExpr { Segs: [NameSeg { Name: var of }, ..] } && FindTable(of) is { } t && NoneOverUsual(t) is { } why ? $". '{of}' has no row: {why}" : null).FirstOrDefault(w => w != null) ?? "";
                Say(new Diagnostic("SR254", Severity.Warning, $"'{name}' finds no row: {(word == "mark" ? "the mark marks nothing" : $"what is read of it (`{name}.at`) is empty, and no row is after it or before it")}{none}", 0), at);
            }
            // (A mark with the name of a column, `mark 終了 = last(…)` beside `ジョブ.終了`: each is read where it stands,
            // which the one who reads `after 終了` and `where 終了 is empty` on one page cannot see. Said once, with which
            // is read where. DESIGN.md §11.171.)
            if (Tables.Where(t => t.Shown.Any(c => c.Name == name)).Select(t => t.Name).ToList() is { Count: > 0 } having)
                Say(new Diagnostic("SR271", Severity.Info, $"the {word} '{name}' has the name of a column of {string.Join(", ", having.Take(4).Select(n => $"'{n}'"))}{(having.Count > 4 ? ", …" : "")}. At the margin and in a page (`after {name}`, `{{{{ {name}.at }}}}`) `{name}` is the {word}, as meant, and there is nothing to change. Only within a condition of {(having.Count == 1 ? "that table's" : "those tables'")} rows (`count({having[0]} where … {name} …)`, a column of it) is `{name}` the column: a {word} meant there needs another name", 0), at);
            // (A time typed in what finds the row, `mark 開き直し = first(… and 開始 > 2026-11-13 00:00:00)`: the mark is of
            // that day's data, and does not follow when the log grows. A page's typed time is said (SR260); the mark
            // the page quotes was not. Soro-Lab r51, DESIGN.md §11.259.)
            var formula = Decl.Values.FirstOrDefault(v => v.Name == name)?.Formula;
            if (formula is { } finds
                && Lexer.Tokenize(finds.Text).Where(t => t.Kind is Tok.DateTime or Tok.Date).Select(t => t.Text).ToList() is { Count: > 0 } typed)
                Say(new Diagnostic("SR279", Severity.Info, $"the {word} '{name}' is found by a time typed ({string.Join(", ", typed.Select(t => $"`{t}`"))}): it does not follow the data. Say the row it stands for by what it is (`last(TABLE where …)`, `after` another mark), or, where the time is given from outside, name it: `value NAME = {typed[0]}`", 0), at);
            // (A place in a log written in turn, `mark 切断 = 全体["connection_log.txt:6150"]`: when it turns over, that file
            // is `connection_log.previous.txt`, and line 6150 of the new one is another row, which the mark names with
            // nothing said. Said while the row is there, with the line that names it by what it says and when it was
            // written. Soro-Lab r63, DESIGN.md §11.297.)
            if (formula?.Root is PathExpr { Segs: [NameSeg, IndexSeg { Keys: [TextLit { Value: var written }] }] }
                && written.LastIndexOf(':') is > 0 and var cut && int.TryParse(written[(cut + 1)..], out _)
                && slot != null && ReadValue(slot) is RowValue { Table: var of, Row: var row } && _tables.TryGetValue(of, out var rows)
                && files.Where(f => Names(written[..cut], f)).ToList() is [var file]
                // (Turned: beside it a file a log is renamed to when it turns over, `stats_log.previous.txt`, `app.log.1`,
                // of its own log first: `connection_log.txt` had not yet been, and would be. A file of a day,
                // `2026-12-01_x.log`, is never renamed, and its lines stay where they are.)
                && files.Where(f => !string.Equals(f, file, Workbook.PathComparison) && string.Equals(Path.GetDirectoryName(f), Path.GetDirectoryName(file), Workbook.PathComparison))
                    .OrderBy(f => string.Equals(SeriesOf(Path.GetFileNameWithoutExtension(f)), SeriesOf(Path.GetFileNameWithoutExtension(file)), StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .FirstOrDefault(f => TurnedOver().IsMatch(Path.GetFileNameWithoutExtension(f)) || System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), @"\.\w+\.\d{1,3}$")) is { } sibling)
            {
                string instead = $"first({of} where COLUMN has \"…\" at TIME)";
                if (TimeOf(rows) is { } time && GetCell(rows, row, time) is DateTimeValue { T: var when })
                {
                    var said = rows.Shown.Where(c => !ReferenceEquals(c, time) && c.Name != "at")
                        .Select(c => (c.Name, Text: GetCell(rows, row, c) is TextValue { S: var s } ? (s.AsSpan().IndexOfAny('\r', '\n') is >= 0 and var end ? s[..end] : s).Trim() : "")).MaxBy(c => c.Text.Length);
                    string moment = when.ToString(when.Millisecond != 0 ? "yyyy-MM-dd HH:mm:ss.fff" : "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                    string words = said.Text.Length > 40 ? said.Text[..40].TrimEnd() : said.Text;
                    instead = words.Length == 0 ? $"first({of} at {moment})" : $"first({of} where {said.Name} has {Lexer.Literal(words)} at {moment})";
                }
                Say(new Diagnostic("SR286", Severity.Warning, $"{FileName(file)} is in a folder of logs written in turn ({FileName(sibling)}): when it turns over, line {written[(cut + 1)..]} is another row, "
                    + $"and the {word} names that one with nothing said. Name the row by what it says and when it was written: {word} {name} = {instead}", 0), at);
            }
            // (The first row a condition holds for, found on the first row of the oldest file a log written in turn keeps,
            // `mark 制限最初 = first(全体 where 制限)` at stats_log.previous.txt:3: the rows before it were turned over and are
            // gone, and it is the first row left, not when it began. A session saw it by chance, from `.at`, and would
            // have written "it began at 10:50". Said, as an information. Soro-Lab r62 (T5), r65; DESIGN.md §11.299.)
            if (formula?.Root is CallExpr { Name: "first" }
                && slot != null && ReadValue(slot) is RowValue { Table: var whose, Row: var which } && _tables.TryGetValue(whose, out var markedIn)
                && Under(markedIn, which) is ({ } read, >= 0 and var under, _) && Place(read, under) is { File.Length: > 0, Index: 0 } first
                && OldestKept(first.File, files) is { } series)
                Say(new Diagnostic("SR288", Severity.Info, $"'{name}' is the first row of {FileName(first.File)}, the oldest file kept of the log {series}, which is written in turn: "
                    + $"what was written before it was turned over and is gone. It is the first row left, not when it began; a page says so: \"the log kept begins at {{{{ {name}.at }}}}\"", 0), at);
        }

        foreach (var m in BookMarks.Concat(Decl.Tables.SelectMany(d => d.Marks)))
        {
            foreach (var place in m.Named)
            {
                int colon = place.LastIndexOf(':');
                if (colon <= 0 || !int.TryParse(place[(colon + 1)..], out _)) continue;
                var named = files.Where(f => Names(place[..colon], f)).ToList();
                // (A place that marks nothing was said nothing: a session wrote `internal/Robot0.log:37245` by guess and could
                // not tell whether a row was marked. Now each place marks a row, or it is said why not. DESIGN.md §11.113.)
                if (named.Count == 0 && m.Condition == null && BookMarks.Contains(m))
                    Say(new Diagnostic("SR254", Severity.Warning, $"'{place[..colon]}' names no file the book reads: the mark marks nothing. Copy the place as a question's `at` gives it", 0), m.At);
                // (Asked as the rows are marked, so what is said and what is marked never differ.)
                else if (named.Count == 1 && BookMarks.Contains(m) && !_keyed.Values.Concat(Tables).Any(t => t.Files.Contains(named[0], Workbook.PathComparer) && NamedRows(t, [place.Replace('\\', '/')]).Count > 0))
                    Say(new Diagnostic("SR254", Severity.Warning, $"no row begins at line {place[(colon + 1)..]} of {FileName(named[0])}: the mark marks nothing (a line under a row's first, or past the end). Copy the place as a question's `at` gives it", 0), m.At);
                if (named.Count > 1)
                    Say(new Diagnostic("SR235", Severity.Warning, $"'{place[..colon]}' names {named.Count} files the book reads ({string.Join(", ", named.Take(3).Select(FileName))}{(named.Count > 3 ? ", …" : "")}): the line is marked in each. Name one by its folder too: mark at \"{FileName(named[0])}:{place[(colon + 1)..]}\"", 0), m.At);
            }
        }
        // (A place under a table, `mark at "db.csv:3"`: in quotes it is written as a key is, and names no row by one. A row
        // of a file is marked at the margin, where it is that row in every table that reads the file. DESIGN.md §11.441.)
        foreach (var t in Tables)
            foreach (var m in t.Decl.Marks)
                foreach (var said in m.Named)
                    if (Lexer.WholeText(said, out _) is { } key && key.LastIndexOf(':') is > 0 and var colon && int.TryParse(key[(colon + 1)..], out _)
                        && files.Any(f => Names(key[..colon], f)) && !(t.Keys.Count > 0 && Enumerable.Range(0, t.RowCount).Any(r => RowLabel(t, r) == key)))
                        Error("SR254", $"'{key}' is a row of a file: it is marked at the margin of the book, not under a table (it is that row in every table that reads the file). Write `mark at \"{key}\"` on a line of its own, set at the margin", m.At, t.Name);
        foreach (var t in Tables.Where(t => MarksUnder(t).Count > 0))
            // (Those written under the table: the rows of a mark with a name, `mark 切断 = robot where …`, are a table's,
            // and what is wrong with its condition is said there, of its `where`. It was said twice.)
            foreach (var m in MarksUnder(t).Where(m => m.Condition != null && t.Decl.Marks.Any(own => ReferenceEquals(own, m))))
            {
                // (A name it reads that nothing is called by: said whatever the first row holds, and of a table of no
                // rows. Else what it comes to on the first row. See WrongName.)
                var on = new Ctx(t, 0, null, m.Condition!, null);
                Value? told = WrongName(m.Condition!.Root, on);
                if (told == null && t.RowCount == 0) continue;
                var v = told ?? Chooses(Eval(m.Condition.Root, on));
                // (Not of a calculated column it reads that cannot be calculated itself: that column says it, on its own
                // line, where it is put right. "mark: '-' needs numbers, but in 't1 - t2'…" sent one to the `mark`. Soro-Lab F0038.)
                bool SaidOfAColumn(int row, ErrorValue e) => t.Columns.Any(c => c.Kind != ColumnKind.Data && System.Text.RegularExpressions.Regex.IsMatch(m.Condition.Text, $@"(?<![\w]){System.Text.RegularExpressions.Regex.Escape(c.Name)}(?![\w])") && GetCell(t, row, c) is ErrorValue own && own.Message == e.Message);
                if (v is ErrorValue e)
                {
                    if (t.RowCount == 0 || !SaidOfAColumn(0, e))
                        Error(e.Code, $"mark: {e.Message}", m.At, t.Name);
                }
                else if (v is not BoolValue) Error("SR303", $"a mark is a condition (true or false for each row), but '{m.Condition.Text}' is {Kind(v)}: write, say, {m.Condition.Text} has \"text\", or mark at \"KEY\"", m.At, t.Name);
                // (Told of the first row, and not of others: a row it fails on was not marked, with nothing said, where
                // a table's `where` of the same words says which rows it leaves out. `mark where any(logs after this)`
                // under a pair, the last of whose rows has not ended. Of a file's table the chunks tell, as they do
                // for the rows marked. DESIGN.md §11.447.)
                else if (t.RowCount > 1 && KeptByChunks(m.Condition.Root, m.Condition, t) == null)
                {
                    (int First, int Count, ErrorValue? Why) untold = (-1, 0, null);
                    for (int r = 1; r < t.RowCount; r++)
                        if (Chooses(Eval(m.Condition.Root, new Ctx(t, r, null, m.Condition, null))) is ErrorValue failed && untold.Count++ == 0) (untold.First, untold.Why) = (r, failed);
                    // (Nor here of a column it reads that cannot be calculated on those rows: `mark where SUBSET`, the subset
                    // one of another whose condition names nothing. The other says it, once. DESIGN.md §11.461.)
                    if (untold.Why != null && !SaidOfAColumn(untold.First, untold.Why))
                        Error(untold.Why.Code, $"mark: `where {m.Condition.Text}` cannot be told for {(untold.Count > 1 ? $"{untold.Count:#,0} of the {t.RowCount:#,0} rows of '{t.Name}' (the first: {Quote(RowLabel(t, untold.First))}); they are not marked" : $"the row {Quote(RowLabel(t, untold.First))} of '{t.Name}'; it is not marked")}: {untold.Why.Message}", m.At, t.Name);
                }
            }
    }
}
