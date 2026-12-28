using System.Text;

namespace Soro;

/// <summary>The whole book as text: each table with its first rows and totals, then the checks and the findings.</summary>
public static partial class TextReport
{
    /// <summary>
    /// Names said in short: those that are one name but for a number, four or more of them, as one
    /// (`pastedContents__*_{id, type, content} (60 columns)`, `q*_score (12 columns)`); the others as they are, in
    /// their order. (Rows of JSON that hold a list give a column for each part of each item: seventy names were said
    /// with every table, each time the book was written. DESIGN.md §11.165.)
    /// </summary>
    public static List<string> Folded(IReadOnlyList<string> names)
    {
        static string Pattern(string name) => System.Text.RegularExpressions.Regex.Replace(name, @"\d+", "*");
        var counts = names.Where(n => n.Any(char.IsAsciiDigit)).GroupBy(Pattern).Where(g => g.Count() >= 4).ToDictionary(g => g.Key, g => g.Count());
        if (counts.Count == 0) return [.. names];
        var said = new List<string>();
        var done = new HashSet<string>();
        foreach (var name in names)
        {
            string pattern = Pattern(name);
            if (!counts.ContainsKey(pattern)) { said.Add(name); continue; }
            if (!done.Add(pattern)) continue;
            // (Those that begin alike to their number: one, with what follows the number of each in braces.)
            string head = pattern[..(pattern.IndexOf('*') + 1)];
            var alike = counts.Keys.Where(p => p.StartsWith(head, StringComparison.Ordinal) && !p[head.Length..].Contains('*') && (p == pattern || !done.Contains(p))).ToList();
            if (alike.Count < 2 || alike.Any(p => p.Length == head.Length)) { said.Add($"{pattern} ({counts[pattern]} columns)"); continue; }
            alike = [.. alike.OrderBy(p => Array.FindIndex([.. names], n => Pattern(n) == p))];
            foreach (var p in alike) done.Add(p);
            var tails = alike.Select(p => p[head.Length..]).ToList();
            int same = 0;
            while (tails.All(t => same < t.Length - 1 && t[same] == tails[0][same]) && !char.IsLetterOrDigit(tails[0][same])) same++;
            said.Add($"{head}{tails[0][..same]}{{{string.Join(", ", tails.Select(t => t[same..]))}}} ({alike.Sum(p => counts[p])} columns)");
        }
        return said;
    }

    /// <param name="whole">When given: the tables shown with their rows; the others by their columns alone (what an edit
    /// changed, after the edit, DESIGN.md §11.106).</param>
    /// <param name="same">The pages an edit left as they were, of a book whose tables it changed none of: named, not given
    /// again (DESIGN.md §11.115).</param>
    /// <param name="edited">The pages an edit changed lines of, and nothing they quote: each with the lines it had before.
    /// The lines that are new are given, as they are shown; the rest is as it was (DESIGN.md §11.130).</param>
    /// <param name="known">The findings the book had before the edit (<see cref="KeyOf"/>): those are counted, not said
    /// again; the new ones are said, and those that are gone.</param>
    public static string Render(Workbook wb, int maxRows = 20, IReadOnlySet<string>? whole = null, IReadOnlySet<string>? same = null,
        IReadOnlyDictionary<string, HashSet<string>>? edited = null, IReadOnlySet<string>? known = null, int? mostOfFiles = null, bool brief = false)
    {
        var sb = new StringBuilder();
        // (`brief`: the lines of the pages that are new, and the findings; the rest is worked out and not said.)
        var rest = brief ? new StringBuilder() : sb;
        if (wb.Decl.Title != null) rest.AppendLine($"book {Soro.Syntax.Lexer.Literal(wb.Decl.Title)}");
        Texts(rest, wb, wb.Decl.Texts);

        // What each book used gives this one, a line for each: the text of this book writes none of it, and whoever
        // reads the report to change a table or a value has to know which file it is written in (the tables of a file
        // alone said so, by their file: `logs.csv (of base.soro)`. DESIGN.md §11.460).
        var ofUsed = wb.Tables.Select(t => (t.Decl.At, t.Name, Kind: "tables"))
            .Concat(wb.Decl.Values.Select(v => (v.At, v.Name, Kind: wb.BookMarks.Any(m => m.Row == v.Name) ? "marks" : "values")))
            .Concat(wb.Checks.Where(c => c.Table == null).Select(c => (c.Decl.At, Name: c.Decl.Name ?? "", Kind: "checks")))
            .Select(g => (Used: wb.Tree.UsedAt(g.At), g.Name, g.Kind)).Where(g => g.Used != null)
            .GroupBy(g => g.Used!.Value.Path).ToList();
        if (ofUsed.Count > 0) rest.AppendLine();
        foreach (var book in ofUsed)
            rest.AppendLine($"use {Soro.Syntax.Lexer.Literal(Path.GetFileName(book.Key))}: " + string.Join("; ", book.GroupBy(g => g.Kind).Select(kind =>
                kind.Key == "checks" ? (kind.Count() == 1 ? "1 check" : $"{kind.Count()} checks") : $"{(kind.Select(g => g.Name).Distinct().Count() == 1 ? kind.Key[..^1] : kind.Key)} {string.Join(", ", kind.Select(g => g.Name).Distinct())}")));

        var values = wb.Values.ToList();
        if (values.Count > 0)
        {
            rest.AppendLine();
            // (A row, as the book names it: its table and where it is written, `row 20305 of 全体, Robot0.log:37245`, not its
            // number alone. DESIGN.md §11.115.)
            // (A mark found after another, in another file: said beside it. DESIGN.md §11.357.)
            var byName = values.GroupBy(v => v.Item1).ToDictionary(g => g.Key, g => g.First().Item2);
            foreach (var (name, value) in values)
                rest.AppendLine($"{(wb.BookMarks.Any(m => m.Row == name) ? "mark" : "value")} {name} = {wb.Shown(value, name)}{wb.SpanOnPage(value)}" + (value is RowValue row && wb.FindTable(row.Table) is { } of ? $" of {of.Name}{(wb.PlaceName(of, row.Row) is { } place && place != wb.Shown(value, name) ? ", " + place : "")}" : "")
                    + (value is RowValue found && wb.MarkOfAnotherFile(name, found, n => byName.GetValueOrDefault(n)) is { } apart ? $" ({apart})" : "")
                    + (value is RowValue silent && wb.SilenceAsEver(silent) is { } ever ? $" ({ever})" : "")
                    + string.Concat(value is ErrorValue ? [] : wb.OneOfSeveral(name).Select(one => $" ({one})")));
        }

        // A fit: its line as it is read, and under it what a report quotes of it, each with its error.
        foreach (var f in wb.Fits)
        {
            rest.AppendLine();
            rest.Append(wb.FitSaid(f, Math.Max(maxRows, 1)));
        }

        // (Of a book changed: the tables that are as they were are named on one line, not each given by its columns. A word
        // changed in a page came back with sixty lines of them. DESIGN.md §11.133.)
        var asBefore = whole == null ? [] : wb.Tables.Where(t => !whole.Contains(t.Name)).Select(t => t.Name).ToList();
        if (asBefore.Count > 0)
        {
            rest.AppendLine();
            rest.AppendLine($"{(asBefore.Count == 1 ? "1 table" : $"{asBefore.Count} tables")} as before (soro_readBook gives them): {string.Join(", ", asBefore)}");
        }
        foreach (var t in wb.Tables)
        {
            if (asBefore.Contains(t.Name)) continue;
            rest.AppendLine();
            // (A key of a pivot's rows written without a name, by what it is: `runs(時刻 gap usual)`, not `_2`.)
            var key = t.Keys.Count > 0 ? $", key {string.Join(", ", t.Keys.Select(k => GridEditor.Unnamed(t, k) ? t.Decl.PivotRowsMade.FirstOrDefault(m => (m.As ?? m.Name) == k.Name)is { } made ? (made.KeySaid ?? made.Formula?.Text)?.Trim() ?? "…" : "…" : k.Name))}" : "";
            var listed = wb.Listed(t);
            // (What is not listed, and why: the combinations of a pivot by two columns that no row stands behind, and the
            // rows past `top`. Said apart: "30 of 192, as `sort` and `top` say" was said of a pivot with no `top`, 162 of
            // whose days and sources had no row. DESIGN.md §11.113.)
            int standing = t.Groups is { Sets.Length: >= 2 } groups ? Enumerable.Range(0, t.RowCount).Count(r => groups.Rows(r).Count > 0) : t.RowCount;
            var left = new List<string>();
            // (The combinations no row stands behind are not counted here: "2,128 combinations no row stands behind are
            // left out" was a number nobody asked for, and not understood. The rows listed are those there are. §11.131.)
            if (standing > listed.Count) left.Add($"the first {listed.Count:#,0} of {standing:#,0}, as `top` says");
            // (A book checked on part of its files: its tables' rows are of those files, `≈` as a value of them is in an
            // answer. "logs: 42231 rows" was taken for the log's. Soro-Lab r65, DESIGN.md §11.299.)
            string part = wb.Sampled.Count > 0 && !(t.Segments.Count == 0 && t.InlineRows.Count > 0) ? "≈" : "";
            rest.AppendLine($"{(t.Decl.IsPivot ? "pivot" : t.Decl.SaidAsPair ? "pair" : t.Decl.IsCompare ? "compare" : t.Decl.Subset ? "subset" : "table")} {t.Name}: {part}{listed.Count} rows from {(t.Origin.Length > 0 ? t.Origin : "nothing")}{(t.Decl.IsCompare ? $" with {t.Decl.Joins[0].Alias}" : "")}{(t.Decl.EachFile ? FilesEach.Said(t.FilesRead) : "")}{key}"
                + (left.Count > 0 ? $" ({string.Join("; ", left)})" : "")
                // (Runs `by K` that the time alone would make fewer of: DESIGN.md §11.432.)
                + wb.RunsByTimeAlone(t));
            // (A subset of a book just written: how many, and the first of them. Its rows are its table's, and seven subsets
            // gave five rows each of every column. Its rows are asked by its name. Soro-Lab r103, DESIGN.md §11.395.)
            // (What a subset is, as its `note` says: where the subset is said, as a solve's is. DESIGN.md §11.506.)
            if (t.Decl.Subset && t.Decl.Note is { } what) rest.AppendLine($"  ({what})");
            // (A pair of `gap … over usual` with no row: what the measure is here. DESIGN.md §11.520.)
            if (listed.Count == 0 && wb.NoneOverUsual(t) is { } none) rest.AppendLine($"  ({none})");
            if (t.Decl.Subset && mostOfFiles != null)
            {
                Texts(rest, wb, t.Decl.Texts);
                if (listed.Count > 0 && maxRows > 0) rest.AppendLine($"  the first {wb.RowSaid(t, listed[0])}");
                continue;
            }
            // (A compare: how its rows agree, and what was held against what, before the rows. DESIGN.md §11.248.)
            if (t.Decl.IsCompare && wb.Agreement(t) is { Length: > 0 } agreement) rest.AppendLine($"  {agreement}");
            if (t.Decl.IsCompare && wb.HeldSaid(t) is { Length: > 0 } heldSaid) rest.AppendLine($"  {heldSaid}");
            Texts(rest, wb, t.Decl.Texts);
            // (Of a table read by a pattern: what each group is read as, so no formula is written to make what is there:
            // a time is a datetime already. DESIGN.md §11.101.)
            // (Of the first 200 cells that hold something, wherever they are: a tag only the lines after the first 2,000
            // write was said "empty", and taken for one the format never reads. "empty" is of every row. DESIGN.md §11.115.)
            if (t.Decl.Pattern != null && t.RowCount > 0 && PatternRows.Names(t.Decl.Pattern, t.Decl.Rest).ToHashSet() is var grouped)
                rest.AppendLine("  read as: " + string.Join(", ", t.Columns.Where(c => grouped.Contains(c.Name)).Select(c =>
                {
                    var held = Enumerable.Range(0, t.RowCount).Select(r => (Row: r, Value: wb.GetCell(t, r, c))).Where(x => x.Value is not EmptyValue).Take(200).ToList();
                    if (held.Count == 0) return $"{c.Name} empty";
                    var kind = held.GroupBy(x => Inspector.KindName(x.Value)).OrderByDescending(g => g.Count()).First().Key;
                    // (Empty in the rows shown: where the first that is not.)
                    return held[0].Row >= Math.Min(t.RowCount, maxRows) && maxRows > 0 ? $"{c.Name} {kind} (from row {held[0].Row + 1:#,0})" : $"{c.Name} {kind}";
                })));
            // (No rows asked for: the names of its columns, on a line.)
            // (The columns `show` shows, as the preview has them: the others are calculated, and named after them.
            // DESIGN.md §11.104.)
            // (Not those a pivot's `rows` or a pair calculates among the rows of its source: they are the pivot's, and no
            // name of this table reads them (§11.255). Said here, `時 (for pivot 時間別), 時 (for pivot 曜日別)`, two
            // columns of one name seemed to stand in the table. Soro-Lab r67, DESIGN.md §11.301.)
            // (Nor the runs a pivot's `rows` gave no name, `rows 版, runs(時刻 gap usual)`: `_2` was no name to read.)
            // (Nor a subset's: it is said as a subset of its own, `subset 失敗: 30 rows from logs`. Under every table of a book
            // of nine subsets, the same nine names came again, ten times. Soro-Lab r94, DESIGN.md §11.357.)
            // (A column to say, shown or not: a pivot that could not be made has none but the one it keeps for itself, when
            // each of its rows began, and an empty line stood under it for the names of its columns. DESIGN.md §11.462.)
            bool any = t.Shown.Count > 0 || t.Columns.Except(t.Shown).Any(c => !Syntax.BookParser.Worked(c.Name));
            var hidden = Folded([.. t.Columns.Except(t.Shown).Where(c => !t.Decl.ForPivots.Any(p => ReferenceEquals(p.Col, c.Decl)) && !GridEditor.Unnamed(t, c) && !GridEditor.Sorting(c) && !Workbook.OfSubset(c)).Select(c => c.Name)]);
            // (And a table of files with many columns, by their names: three rows of twenty-three columns side by side are read by nobody.)
            // (Of rows of JSON whose keys hold ids, thousands of columns: 220,000 characters on this one line, an answer no AI
            // could take in. The columns the book writes first, then the files' up to 40, and how many more. DESIGN.md §11.237.)
            if ((maxRows == 0 || mostOfFiles != null && t.Shown.Count > MostColumnsShown && !t.Decl.IsPivot && wb.OverFile(t) != null) && any) { rest.AppendLine("  columns: " + SomeColumns(t.Shown) + (hidden.Count > 0 ? $" (not shown: {SomeNames(hidden)})" : "")); continue; }
            // (Of a table whose `show` the book wrote, the first few: it chose what is shown, and the names of all the others,
            // 48 columns of a database's table, came with every answer of a session that read it. DESIGN.md §11.329.)
            if (hidden.Count > 0) rest.AppendLine($"  not shown: {SomeNames(hidden, t.Decl.Show.Count > 0 ? MostLeftOut : MostColumnNames)}");
            // (A pivot with `sort` or `top`: as it is listed, with the totals of those rows.)
            if (any)
            {
                if (wb.Listing(t) is { } listing) Grid(rest, wb, listing, [.. Enumerable.Range(0, Math.Min(listing.RowCount, maxRows))], listing.RowCount, totals: true);
                // (The rows of files, and those a condition keeps of them, a few: a pivot asked to twelve rows came with
                // twelve lines of each log under it, the same exception twenty-four times. DESIGN.md §11.131.)
                // (Of more columns than a line lists, the rows of those the book writes, else of the first few, and the
                // names of the others: three rows of 4,000 columns were 880,000 characters. DESIGN.md §11.237.)
                else if (t.Shown.Count > MostColumnNames && !t.Decl.IsPivot)
                {
                    List<Column> written = [.. t.Shown.Where(c => c.Decl != null)];
                    var some = written.Count > 0 ? written : [.. t.Shown.Take(MostColumnsShown)];
                    Grid(rest, wb, t, [.. listed.Take(maxRows)], listed.Count, totals: true, only: some);
                    rest.AppendLine($"  {t.Shown.Count - some.Count:#,0} more columns: {SomeNames([.. t.Shown.Except(some).Select(c => c.Name)])}");
                }
                else Grid(rest, wb, t, [.. listed.Take(mostOfFiles is { } few && !t.Decl.IsPivot && wb.OverFile(t) != null ? Math.Min(maxRows, few) : maxRows)], listed.Count, totals: true);
            }
        }

        foreach (var v in wb.Views)
        {
            rest.AppendLine();
            rest.AppendLine($"view {v.Name}: {v.Rows.Count} rows from {v.Source}");
            // (The text over a view, and over a chart below: shown as a table's is, so that what it quotes is read, and
            // what it cannot answer said. It was shown in the preview alone. DESIGN.md §11.293.)
            if (wb.Decl.Views.FirstOrDefault(d => d.Name == v.Name) is { } viewDecl) Texts(rest, wb, viewDecl.Texts);
            Plain(rest, v.Columns, v.Right, [.. v.Rows.Take(maxRows)], v.Rows.Count);
        }
        // The scenarios side by side: the values that come out otherwise in one of them.
        if (Variants.Compared(wb) is { } compared)
        {
            rest.AppendLine();
            rest.AppendLine($"scenarios: {compared.Columns.Count - 2} beside the book as written, {compared.Rows.Count} values that differ");
            Plain(rest, compared.Columns, compared.Right, [.. compared.Rows.Take(Math.Max(maxRows, 50))], compared.Rows.Count);
            // (What each is for, where it says: its `note`.)
            foreach (var s in wb.Decl.Scenarios.Where(s => s.Note != null)) rest.AppendLine($"  {s.Shown}: {s.Note}");
        }

        foreach (var p in wb.Decl.Pages)
        {
            // (Brief: only the pages with lines that are new.)
            if (brief && (same?.Contains(p.Name) == true || edited?.ContainsKey(p.Name) != true)) continue;
            // (And not one whose lines are all as they were: what it quotes changed, a table's column, and no line of it
            // did. "Lines were taken out" was said of such a page, of which none was. Soro-Lab r59.)
            var its = p.Texts.SelectMany(t => t.Text.Split('\n')).Select(l => l.Trim()).Where(l => l.Length > 0).ToHashSet();
            bool asWas = edited != null && edited.TryGetValue(p.Name, out var had) && its.All(had.Contains) && had.All(l => l.Length == 0 || its.Contains(l));
            if (brief && asWas) continue;
            sb.AppendLine();
            if (asWas) { sb.AppendLine($"page {p.Name}: its lines are as they were (soro_readBook gives it)"); continue; }
            if (same?.Contains(p.Name) == true) { sb.AppendLine($"page {p.Name}: as it was (soro_readBook gives it)"); continue; }
            if (edited != null && edited.TryGetValue(p.Name, out var before))
            {
                // The lines of the page that are new, as they are shown (a table quoted on one: all of it), each after
                // `…` where lines as before stand between.
                var said = new StringBuilder();
                int given = 0;
                foreach (var text in p.Texts)
                {
                    var written = text.Text.Split('\n');
                    var (shown, from) = wb.Embedded(text.Text);
                    var lines = shown.Split('\n');
                    bool skipped = false;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        int of = from == null ? i : from[i];
                        if (of < 0 || of >= written.Length || written[of].Trim().Length == 0 || before.Contains(written[of].Trim())) { skipped = true; continue; }
                        if (skipped) said.AppendLine("  | …");
                        skipped = false;
                        said.AppendLine(lines[i].Length == 0 ? "  |" : $"  | {lines[i]}");
                        given++;
                    }
                    if (skipped && given > 0) said.AppendLine("  | …");
                }
                sb.AppendLine(given == 0 ? $"page {p.Name}: lines were taken out; the rest is as it was (soro_readBook gives it)" : $"page {p.Name}: the lines that are new; the rest is as it was (soro_readBook gives it)");
                sb.Append(said);
                if (given > 0) Notes(p);
                continue;
            }
            sb.AppendLine($"page {p.Name}");
            Texts(sb, wb, p.Texts);
            Notes(p);
        }
        // (A silence a page quotes that is its writer's rhythm: said under the page, as beside a mark. DESIGN.md §11.399.)
        void Notes(Soro.Syntax.PageDecl p)
        {
            foreach (var note in p.Texts.SelectMany(t => wb.SilencesQuoted(t.Text)).Distinct()) sb.AppendLine($"  ({note})");
        }

        // A chart in words: what a reader of the picture sees, as numbers.
        foreach (var c in wb.Charts)
        {
            rest.AppendLine();
            rest.AppendLine($"chart {c.Name}: {c.Kind}, {c.Series.Count} series over {c.Categories.Count} {c.X} from {c.Source}{(c.Unit.Length > 0 ? $" ({c.Unit})" : "")}");
            if (wb.Decl.Charts.FirstOrDefault(d => d.Name == c.Name) is { } chartDecl) Texts(rest, wb, chartDecl.Texts);
            // (No rows: the chart is named and not given in numbers, as a table is by its columns. `rows: 0` threw here
            // on asking for at least one of none. Soro-Lab r76.)
            if (maxRows == 0) continue;
            var names = new List<string> { c.X };
            names.AddRange(c.Series.Select(s => s.Name));
            var (rows, said) = Workbook.ChartLines(c, maxRows, n => n.ToString("#,##0.####", System.Globalization.CultureInfo.InvariantCulture));
            // (Of a chart of more than are shown: its largest, said so, not "… N more rows" after the first of them.)
            Plain(rest, names, [.. names.Select((_, i) => i > 0)], rows, said == null ? c.Categories.Count : rows.Count);
            if (said != null) rest.AppendLine($"  … {said}");
        }

        // The solves, as the book stands: what each asks for, and whether its conditions hold with the values written.
        foreach (var s in Solver.States(wb))
        {
            rest.AppendLine();
            rest.AppendLine(Solver.Describe(s).TrimEnd());
        }

        sb.AppendLine();
        sb.Append(Findings(wb, known));
        return sb.ToString();
    }

    /// <summary>A finding without its line: the same finding, wherever the lines above it have moved it to.</summary>
    /// (Said as it is, without a line: "gone: error SR302 line 0 (振り子.L)" named a line there is none of. Soro-Lab F0042.)
    /// (And without the lines of the book its words name: a condition written out on "lines 109, 116, 123" was a new
    /// finding, and one gone, at every line written above them. Of the findings that name such lines alone: the line of a
    /// file in another's words is what it is about. How many lines there are is kept. Soro-Lab c02, DESIGN.md §11.392.)
    public static string KeyOf(Diagnostic d)
    {
        string said = System.Text.RegularExpressions.Regex.Replace((d with { Line = 0 }).ToString(), @"^(\w+ \S+) line 0", "$1");
        return !NamesLines.Contains(d.Code) ? said
            : LinesNamed().Replace(said, m => System.Text.RegularExpressions.Regex.Replace(m.Value, @"(?<=lines? |, )\d+", "#"));
    }

    static readonly HashSet<string> NamesLines = ["SR258", "SR260", "SR268", "SR280", "SR283", "SR292", "SR294", "SR300", "SR322"];

    // (`lines 5, 7`, `line 5`, and with what each is of, `lines 5 ('t.a'), 7 (a check of 't')`.)
    [System.Text.RegularExpressions.GeneratedRegex(@"\blines? \d+(?: \([^()]*\))?(?:, \d+(?: \([^()]*\))?)*")]
    private static partial System.Text.RegularExpressions.Regex LinesNamed();

    // A grid of cells that are text already (a view, a chart's numbers), lined up as a table's is.
    internal static void Plain(StringBuilder sb, List<string> names, List<bool> right, List<string[]> rows, int total)
    {
        var widths = names.Select((n, i) => Math.Max(Width(n), rows.Select(r => Width(r[i])).DefaultIfEmpty(0).Max())).ToList();
        string Cell(string text, int i) => right[i] ? new string(' ', widths[i] - Width(text)) + text : text + new string(' ', widths[i] - Width(text));
        sb.AppendLine("  " + string.Join("  ", names.Select(Cell)).TrimEnd());
        foreach (var row in rows) sb.AppendLine("  " + string.Join("  ", row.Select(Cell)).TrimEnd());
        if (total > rows.Count) sb.AppendLine($"  … {total - rows.Count} more rows");
    }

    /// <summary>How the checks came out, and every finding.</summary>
    /// <param name="known">The findings the book had before an edit (<see cref="KeyOf"/>; not those of what its texts
    /// quote, which are of the texts given): counted, not said again. The new ones are said, and those that are gone.</param>
    public static string Findings(Workbook wb, IReadOnlySet<string>? known = null)
    {
        var sb = new StringBuilder();
        // (With what its texts claim, `{{ check … }}`, when they claim: apart, for a claim is no `check` of the book.)
        var claims = wb.Claims();
        // (A `warn` apart from the `check`s: "checks: 6 of 7 hold" for a warning read as a check that failed. Soro-Lab F0038.)
        var checks = wb.Checks.Where(c => !c.Decl.Warn).ToList();
        var warns = wb.Checks.Where(c => c.Decl.Warn).ToList();
        // (Of those that hold, the ones whose sign is no ✓: `✓?` may say less than it is meant to, `–` tells nothing.)
        static string Doubts(IReadOnlyList<CheckResult> of) =>
            (of.Count(c => c.Passed && c.Tells == Telling.Less) is > 0 and var less ? $" ({less} of them ✓?: see SR282)" : "")
            + (of.Count(c => c.Passed && c.Tells == Telling.Nothing) is > 0 and var none ? $" ({none} of them –: see SR275, SR284)" : "");
        sb.AppendLine($"checks: {checks.Count(c => c.Passed)} of {checks.Count} hold{Doubts(checks)}"
            + (warns.Count > 0 ? $"; warns: {warns.Count(c => c.Passed)} of {warns.Count} hold" : "")
            + (claims.All > 0 ? $"; claims of the texts ({{{{ check … }}}}): {claims.Held} of {claims.All} hold"
                + (claims.Less > 0 ? $" ({claims.Less} of them ✓?: see SR282)" : "") + (claims.Nothing > 0 ? $" ({claims.Nothing} of them –: see SR275, SR284)" : "") : ""));
        // The tests: each with what it expected, and both sides of it.
        var tests = Variants.Tests(wb);
        if (tests.Count > 0)
        {
            sb.AppendLine($"tests: {tests.Count(t => t.Passed)} of {tests.Count} pass");
            foreach (var t in tests)
            {
                sb.AppendLine($"  {(t.Passed ? "✓" : "✗")} {t.Decl.Shown}{(t.Wrong == null ? "" : ": " + t.Wrong)}");
                // (Why it is tested, where it does not pass: its `note`.)
                if (!t.Passed && t.Decl.Note is { } why) sb.AppendLine($"      ({why})");
                foreach (var c in t.Expect.Where(c => !c.Holds))
                {
                    sb.AppendLine($"      expected {c.Condition.Text}, but it is {c.Says}");
                    // How its left side came out, with the test's values: what to look at first.
                    // (A value: by its own formula. Anything else: the names in it, each with what it is.)
                    if (t.Book != null)
                    {
                        string left = c.Condition.Left.Trim();
                        var steps = t.Book.Decl.Values.Any(v => v.Name == left) ? t.Book.Explain(left).Split('\n') : [.. t.Book.Query(left).Split('\n').Skip(1)];
                        foreach (var step in steps) sb.AppendLine("        " + step.TrimEnd());
                    }
                }
            }
        }
        // (And what the texts given above asked in `{{ }}` and were not answered: with its line, among the findings.)
        var all = Variants.All(wb);
        // (Of a book checked on some of its files: said where the findings are. A mark of a row that is in a file not
        // read "finds no row", what reads it is empty, a claim of a page does not hold: fifteen lines of them at each
        // edit of a book that was right, to be told from a mistake by guessing. Soro-Lab r62, DESIGN.md §11.296.)
        string ofPart = wb.Sampled.Count == 0 ? "" : "The findings below are of part of the files (" + string.Join("; ", wb.Sampled.Select(s => s.Split(" (")[0])) + "): one that says no row is found, a value is empty or a claim does not hold "
            + "(SR254, SR301, SR257, SR264, SR331), and what they count (SR227: secrets in so many rows), may be so of those files alone. Those of all the files: soro_readBook, or any question (soro_query); once one has read them all, later edits are checked on them all.\n";
        if (known != null)
        {
            // (An edit of three lines gave every finding of the book again: what the edit did was to be found among them.)
            var quoted = wb.QuoteFindings().Select(KeyOf).ToHashSet();
            var now = all.Select(KeyOf).Where(k => !quoted.Contains(k)).ToHashSet();
            var fresh = all.Where(d => !known.Contains(KeyOf(d))).ToList();
            var gone = known.Where(k => !now.Contains(k)).ToList();
            sb.AppendLine();
            sb.AppendLine($"findings: {all.Count - fresh.Count:#,0} as before the edit (soro_readBook gives them), {fresh.Count:#,0} new or of the texts given, {gone.Count:#,0} gone");
            if (fresh.Count > 0) sb.Append(ofPart);
            foreach (var d in fresh) sb.AppendLine(Finding(d));
            foreach (var k in gone) sb.AppendLine("gone: " + OneLine(k, 200));
            return OnceListed(sb.ToString());
        }
        if (all.Count > 0)
        {
            sb.AppendLine();
            sb.Append(ofPart);
            foreach (var d in all) sb.AppendLine(Finding(d));
        }
        return OnceListed(sb.ToString());
    }

    // The functions there are, said by a finding of a function that is not one: once in an answer, the rest point to
    // it. (Every `sqrt(…)` of a book said all seventy of them again. Soro-Lab F0038.)
    static string OnceListed(string said)
    {
        string list = $"(functions: {Workbook.Functions})";
        int first = said.IndexOf(list, StringComparison.Ordinal);
        if (first < 0) return said;
        int after = first + list.Length;
        return said[..after] + said[after..].Replace(list, "(functions: as above)", StringComparison.Ordinal);
    }

    /// <summary>
    /// A finding as the reports write it, with its fixes under it as the editor's light bulb offers them: what to write,
    /// for whoever reads it (DESIGN.md §3.44).
    /// </summary>
    public static string Finding(Diagnostic d) => d + string.Concat(d.Fixes.Select(f => $"\n  fix: {f.Title}"));

    /// <summary>Some rows of a table as aligned columns; <paramref name="of"/> is how many rows they were taken from.</summary>
    /// <para><paramref name="places"/>: a last column `at`, where each row is written (`db.csv:3`), as `mark at` names it.</para>
    /// <para><paramref name="asked"/>: the rows a question lists: the cells of several lines are given whole under them.</para>
    /// <summary>How long the book took to calculate, and how many rows it read from files: a sense of the scale.</summary>
    /// <para><paramref name="waited"/>: how long it waited for another question of the book first, which is none of what it took.</para>
    public static string Took(Workbook wb, TimeSpan took, DateTime? since = null, TimeSpan waited = default)
    {
        string before = waited.TotalSeconds >= 0.1 ? $" (and waited {waited.TotalSeconds:0.00} s before that: the book answers one question at a time, and was answering another)" : "";
        long read = wb.Tables.Where(t => t.FilesRead.Count > 0).Sum(t => (long)t.Own.RowCount);
        // (A book kept calculated, its files as they were: when it was calculated, and that nothing was read again.)
        if (since is { } made)
        {
            var ago = DateTime.UtcNow - made;
            return $"(answered in {took.TotalSeconds:0.00} s from the book as calculated {(ago.TotalMinutes >= 1 ? $"{ago.TotalMinutes:0} min" : $"{ago.TotalSeconds:0} s")} ago; its text and its files are as they were" + (read > 0 ? $", {read:#,0} rows)" : ")") + before;
        }
        return $"(calculated in {took.TotalSeconds:0.00} s" + (read > 0 ? $"; {read:#,0} rows read from files)" : ")") + before;
    }

    /// <summary>
    /// A key of a pivot's rows that is empty, as a list of its rows says it: `(empty)`, the rows of no value of it.
    /// Null: any other cell. (Left blank, the row of the runs that read no package stood under the one above it as if
    /// it went on that one, and what it was a row of could not be read. Soro-Lab r81, DESIGN.md §11.334.) A cell of the
    /// preview's grid, of a file written and of Excel stays empty.
    /// </summary>
    public static string? KeyShown(Workbook wb, TableData t, int r, Column c) =>
        t.Decl.IsPivot && t.Decl.PivotRows.Contains(c.Name) && wb.GetCell(t, r, c) is EmptyValue ? "(empty)" : null;

    public static void Grid(StringBuilder sb, Workbook wb, TableData t, IReadOnlyList<int> rows, int of, bool totals, IReadOnlyList<Column>? only = null, bool places = false, bool asked = false)
    {
        // (only: those of its columns, in that order; else all of them.)
        var columns = only ?? t.Shown;
        // (Asked for among the columns, `show 時刻, at`: it stands where it was asked for, once.)
        places = places && !columns.Any(c => c.Name == "at");
        string[] Extra(string text) => places ? [text] : [];
        var lines = new List<string[]>();
        lines.Add([.. columns.Select(c => c.Name), .. Extra("at")]);
        var cells = rows.Select(r => columns.Select(c => KeyShown(wb, t, r, c) ?? wb.Shown(t, r, c)).ToArray()).ToList();
        var at = rows.Select(r => places ? wb.PlaceName(t, r) ?? "" : "").ToList();
        // (A row of few columns has room that a row of many has not: a cell is cut at its most places only where the row
        // would be wider than MostRowWidth with it whole. `logs show time, message` was cut at 120 places of the message
        // with 200 to spare, and asked again with `width`. Not where the one who asks says how wide. Soro-Lab r127,
        // DESIGN.md §11.432.)
        var most = columns.Select(c => MostWidth(t, c)).ToArray();
        if (CellWidth.Value == null && cells.Count > 0)
        {
            var whole = columns.Select((c, i) => Math.Max(Width(c.Name), cells.Max(row => Width(OneLine(row[i], MostRowWidth))))).ToArray();
            int room = MostRowWidth - whole.Select((w, i) => Math.Min(w, most[i])).Sum() - 2 * (columns.Count - 1) - (places ? 2 + at.Max(Width) : 0);
            for (int i = 0; i < most.Length && room > 0; i++)
                if (whole[i] > most[i]) { int given = Math.Min(room, whole[i] - most[i]); most[i] += given; room -= given; }
        }
        for (int n = 0; n < cells.Count; n++)
            lines.Add([.. cells[n].Select((cell, i) => OneLine(cell, most[i])), .. Extra(at[n])]);

        string? more = of > rows.Count ? $"  … {of - rows.Count} more rows" : null;
        totals = totals && t.Totals.Count > 0;
        int totalLine = -1;
        if (totals)
        {
            totalLine = lines.Count;
            lines.Add([.. columns.Select((c, i) => t.Totals.TryGetValue(c.Name, out var v) ? wb.Shown(t, v, c) : i == 0 ? "total" : ""), .. Extra("")]);
        }

        // Numbers line up on the right, everything else on the left.
        var right = columns.Select(c => rows.Select(r => wb.GetCell(t, r, c)).FirstOrDefault(v => v is not EmptyValue) is NumberValue).Concat(places ? new[] { false } : []).ToArray();
        var widths = Enumerable.Range(0, right.Length).Select(i => lines.Max(l => Width(l[i]))).ToArray();

        for (int l = 0; l < lines.Count; l++)
        {
            if (l == totalLine && more != null) sb.AppendLine(more);
            var line = new StringBuilder("  ");
            for (int i = 0; i < widths.Length; i++)
            {
                var cell = lines[l][i];
                var pad = new string(' ', widths[i] - Width(cell));
                line.Append(right[i] ? pad + cell : cell + pad);
                if (i < widths.Length - 1) line.Append("  ");
            }
            sb.AppendLine(line.ToString().TrimEnd());
        }
        if (totalLine < 0 && more != null) sb.AppendLine(more);
        // (Without the empty lines at its start and end, and one for many between: a log's lines are kept as breaks in
        // the cell, so that the rows after it keep their lines.)
        static List<string> Held(string whole)
        {
            var held = whole.Split('\n').Select(l => l.TrimEnd('\r')).SkipWhile(l => l.Trim().Length == 0).ToList();
            while (held.Count > 0 && held[^1].Trim().Length == 0) held.RemoveAt(held.Count - 1);
            return [.. held.Where((l, i) => l.Trim().Length > 0 || held[i - 1].Trim().Length > 0)];
        }
        // (One row: what its cells cut to one line hold, whole, below it: a stack trace is read so, `… top 1`.)
        if (rows.Count == 1)
            foreach (var c in columns)
            {
                var whole = wb.Shown(t, rows[0], c);
                if (OneLine(whole) == whole) continue;
                sb.AppendLine($"  {c.Name}, whole:");
                foreach (var l in Held(whole)) sb.AppendLine(l.Trim().Length == 0 ? "" : "    " + l);
            }
        // (Several rows: the cells of more lines than the one shown, whole under the rows, each by its row's place, where
        // they are few lines in all. `sections show time, hits = matchAll(message, "^!!!.*")`, seven rows, gave the
        // first of each row's lines and "(+8 lines)", and the lines were read by asking of each section alone. Of more
        // lines, how they are had is said, once in an answer. Of the rows a question lists (`asked`): not of a book's
        // tables as an answer shows them, nor of rows listed about a moment, each after its sign. Soro-Lab r144,
        // DESIGN.md §11.531.)
        else if (asked)
        {
            var cut = new List<(string Of, List<string> Lines)>();
            int placed = Array.FindIndex([.. columns.Select(c => c.Name)], n => n == "at");
            for (int n = 0; n < cells.Count; n++)
                for (int i = 0; i < columns.Count; i++)
                    if (MoreLines(cells[n][i]) > 0)
                        cut.Add(($"{columns[i].Name}, whole, {(places && at[n].Length > 0 ? $"at {at[n]}" : placed >= 0 && cells[n][placed].Length > 0 ? $"at {cells[n][placed]}" : $"of row {n + 1}")}:", Held(cells[n][i])));
            if (cut.Count > 0 && cut.Sum(m => m.Lines.Count) <= MostWholeLines)
                foreach (var (which, held) in cut)
                {
                    sb.AppendLine("  " + which);
                    foreach (var l in held) sb.AppendLine(l.Trim().Length == 0 ? "" : "    " + l);
                }
            else if (cut.Count > 0 && !sb.ToString().Contains(WholeHow, StringComparison.Ordinal))
                sb.AppendLine(WholeHow);
        }
    }

    /// <summary>The most lines that cells of several lines are given whole in, under the rows of a list of several.</summary>
    public const int MostWholeLines = 40;

    static readonly string WholeHow = $"  (a cell of several lines shows its first, and how many more: the lines are given whole under the rows where they are {MostWholeLines} or fewer in all. Of fewer rows: `top 3`, or `top 1` for one whatever its lines)";

    // The first line of a cell that is shown of it, and how many lines more it holds that are not empty.
    static (string First, int More) FirstLine(string cell)
    {
        if (!cell.Contains('\n')) return (cell, 0);
        var lines = cell.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
        string first = lines.Count == 0 ? "" : lines[0];
        int shown = 1;
        // (A first line of tags in brackets alone says nothing: the line under it is what the row says, DESIGN.md §11.102.)
        if (lines.Count > 1 && System.Text.RegularExpressions.Regex.IsMatch(first, @"^(?:\s*\[[^\]]*\])+\s*$")) { first += " ⏎ " + lines[1].Trim(); shown = 2; }
        return (first, Math.Max(0, lines.Count - shown));
    }

    static int MoreLines(string cell) => FirstLine(cell).More;

    /// <summary>
    /// A cell as one line of a grid: its first line that is not empty, with how many more it has (a stack trace under its
    /// error is tens of lines), and at most <see cref="MostCellWidth"/> places of it. The whole is asked of the cell
    /// (soro_explain, soro_query). DESIGN.md §11.101: five rows of a log came to tens of thousands of letters.
    /// </summary>
    /// <param name="most">The most places it takes (more than the usual, for a column that says how long its cells are).</param>
    public static string OneLine(string cell, int most = MostCellWidth)
    {
        (cell, int hidden) = FirstLine(cell);
        string more = hidden > 0 ? $" (+{hidden} lines)" : "";
        if (Width(cell) > most)
        {
            var sb = new StringBuilder();
            int width = 0;
            foreach (var ch in cell) { width += Width(ch.ToString()); if (width >= most) break; sb.Append(ch); }
            cell = sb.Append('…').ToString();
        }
        return cell + more;
    }

    /// <summary>The most columns of a table of files that a written book is answered with the rows of: of more, their names.</summary>
    public const int MostColumnsShown = 12;

    /// <summary>The most names of columns on the line that lists them.</summary>
    public const int MostColumnNames = 40;

    // The columns the book writes (a `col` line) first, then the others in their order, up to MostColumnNames.
    static string SomeColumns(IReadOnlyList<Column> columns)
    {
        if (columns.Count <= MostColumnNames) return string.Join(", ", columns.Select(c => c.Name));
        var named = columns.Where(c => c.Decl != null).Concat(columns.Where(c => c.Decl == null)).Take(MostColumnNames).Select(c => c.Name);
        return $"{string.Join(", ", named)}, … and {columns.Count - MostColumnNames:#,0} more of its columns (soro_inspectFile names them)";
    }

    static string SomeNames(IReadOnlyList<string> names, int most = MostColumnNames) =>
        names.Count <= most ? string.Join(", ", names) : $"{string.Join(", ", names.Take(most))}, … and {names.Count - most:#,0} more";

    /// <summary>The most names of the columns a table's own `show` leaves out, on the line that lists them.</summary>
    public const int MostLeftOut = 8;

    /// <summary>The most places a cell takes in a grid of text.</summary>
    public const int MostCellWidth = 120;

    /// <summary>The places a row of a grid of text may take before a cell of it is cut at <see cref="MostCellWidth"/>.</summary>
    public const int MostRowWidth = 320;

    /// <summary>The most letters a formula may say its text is long, for all of them to be shown.</summary>
    const int MostSaidLength = 2000;

    /// <summary>
    /// The most places the cells of a column take in a grid of text: more than the usual when its formula says how long
    /// they are, `left(内容, 300)`: what was asked for is shown, not cut at 120 with nothing said (DESIGN.md §11.124). (A
    /// letter may take two places.)
    /// </summary>
    internal static int MostWidth(Syntax.Formula? formula) =>
        formula?.Root is Syntax.CallExpr { Name: "left" or "right" or "mid", Args: [_, .., Syntax.NumberLit { Value: > 0 and <= MostSaidLength and var letters }] }
            ? Math.Max(CellWidth.Value ?? MostCellWidth, (int)letters * 2 + 1) : CellWidth.Value ?? MostCellWidth;

    /// <summary>
    /// The most places a cell takes in the answer being made, where the one who asks says another than the usual
    /// (soro_query's `width`): the messages of a log were read by `left(内容, 160)` written into every question.
    /// </summary>
    public static readonly AsyncLocal<int?> CellWidth = new();

    /// <summary>That, of a column of a table: by the formula the book or a question gives it, or the pivot whose key it is.</summary>
    internal static int MostWidth(TableData t, Column c) =>
        MostWidth(c.Decl?.Formula ?? c.Shows ?? t.Decl.PivotRowsMade.FirstOrDefault(made => (made.As ?? made.Name) == c.Name)?.Formula);

    /// <summary>Columns a string takes in a terminal: kana, kanji and full-width forms take two.</summary>
    // The texts written with the book or a table (Markdown), as they are written: what the tables are about, in words.
    // (With what they quote of the book put in.)
    static void Texts(StringBuilder sb, Workbook wb, List<Syntax.TextDecl> texts)
    {
        foreach (var text in texts)
            foreach (var line in wb.Embed(text.Text).Split('\n')) sb.AppendLine(line.Length == 0 ? "  |" : $"  | {line}");
    }

    public static int Width(string s)
    {
        int width = 0;
        foreach (char c in s)
            width += c is (>= 'ᄀ' and <= 'ᅟ') or (>= '⺀' and <= '꓏') or (>= '가' and <= '힣')
                or (>= '豈' and <= '﫿') or (>= '︰' and <= '﹏') or (>= '＀' and <= '｠') or (>= '￠' and <= '￦') ? 2 : 1;
        return width;
    }
}
