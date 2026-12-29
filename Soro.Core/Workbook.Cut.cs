using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// The rows of a log whose last cell was cut (PatternRows.MostCarried): what stands past the cut is in the file alone, so
// `has` answers no of a row that says it. The book says how many rows are so (SR255), and a question that searches such a
// column says it before its answer (DESIGN.md §11.117: `count(robot where 内容 has "…")` was 0, with nothing said, of a
// text the file holds).
public sealed partial class Workbook
{
    // Of a chunk's rows, or of a file read in outline: how many are cut, and the first of them (its place there; -1: none).
    sealed record CutRows(int Rows, int First);

    // Known of the text alone, so kept with the chunk and with the file, as the kinds of their cells are.
    static readonly ConditionalWeakTable<object, CutRows> _cutRows = new();

    void CountCut()
    {
        foreach (var t in Tables.Where(t => t.Decl.Pattern != null && t.FilesRead.Count > 0))
            Made<object?>(new LeafKey("cut", t.Key!), new Green([t.Decl.At, .. ReadersOf(t).SelectMany(r => new object?[] { r.Pattern, r.Lines })]), () =>
            {
                // (The first row is named by its file, by its path when another table reads a file of that name.)
                foreach (var files in Tables.Where(other => other.FilesRead.Count > 0)) Note(files.Rows);
                // (That cells are cut is not said: a cell says so itself, where it is cut, and what searches the column reads the
                // row whole. Said of each table at every writing of the book, it was a finding nothing could be done about.
                // What is still to be said is of a text made of such a cell: SR258, at the line. DESIGN.md §11.134.)
                // (Lines that begin as rows do, and were not read: rows of nothing. A format that read 7 lines of 10 put the
                // other 3 on the rows above them, and said nothing.)
                if (UnreadOf(t.Own) is var (unread, file, line, clock))
                {
                    string place = $"{FileName(file)}:{line}";
                    // (Of sections: lines that begin as a section does, which the `start` does not read. `start ">>>  [{種類} -
                    // {対象}]"` read 4 sections of 130, and the 126 others were gone without a word. DESIGN.md §11.158.)
                    if (t.Own.Decl.Sections.Contains("\tstart"))
                        Say(new Diagnostic("SR259", Severity.Warning, $"{(unread == 1 ? "1 line" : $"{unread:#,0} lines")} of the files of '{t.Name}' {(unread == 1 ? "begins" : "begin")} as a section does, and {(unread == 1 ? "is" : "are")} not read by its `start` ({(unread == 1 ? "" : "the first ")}at {place}): {(unread == 1 ? "that section is" : "those sections are")} no {(unread == 1 ? "row" : "rows")}, and {(unread == 1 ? "its" : "their")} lines stand under the section before. The `start` says more than every such line writes: read the whole of what they have alike into one column (`start \"… [{{title}}]\"`), and take it apart in columns of its own (`col kind = leftOf(title, \" - \")`). The line: {t.Name} at \"{place}\"", 0, t.Name), t.Decl.At);
                    else
                    Say(new Diagnostic("SR259", Severity.Warning, $"{(unread == 1 ? "1 line" : $"{unread:#,0} lines")} of the files of '{t.Name}' {(unread == 1 ? "begins" : "begin")} with {(clock ? "a time" : "a day and a time")}, as a row does, and {(unread == 1 ? "is" : "are")} not read by the format (or pattern) ({(unread == 1 ? "" : "the first ")}at {place}): such a line is no row, and stands under the row above it. If it is a row, the format does not say how it is written (a tag some lines have: `[{{tag}}]?`; soro_inspectFile counts the kinds of lines). If it is a line of the row, of another kind, a table of those lines reads them: `table NAME from {t.Name} lines \"PATTERN\"` with a `format` of theirs, and they are not said again. The row it stands under, whole: {t.Name} at \"{place}\"", 0, t.Name), t.Decl.At);
                }
                return null;
            });
    }

    // Of a table that reads files by a pattern: the column the lines under a row go into, how many of its cells are cut,
    // and the first row of them. Null for any other table.
    (Column Column, int Rows, int First)? CutOf(TableData t)
    {
        if (t.Decl.Pattern == null || t.Segments.Count == 0 || t.Find(PatternRows.Names(t.Decl.Pattern, t.Decl.Rest)[^1]) is not { Raw: FieldColumn { Field: var field } } column) return null;
        int rows = 0, first = -1;
        void Add(CutRows of, int from)
        {
            if (of.Rows > 0 && first < 0) first = from + of.First;
            rows += of.Rows;
        }
        for (int i = 0; i < t.Segments.Count; i++)
        {
            var s = t.Segments[i];
            if (s.Outlined is not { } file) { Add(CutIn(s.Cells), s.FirstRow); continue; }
            // (The chunks of a file read in outline are one after another: the file's rows at once. A column the book does not
            // speak of is not read for this; the last of a pattern is in its text.)
            int from = s.FirstRow;
            while (i + 1 < t.Segments.Count && ReferenceEquals(t.Segments[i + 1].Outlined, file)) i++;
            if (!t.Aside.Contains(field)) Add(CutIn(file, t.RecordOf!, from, t.Segments[i].FirstRow + t.Segments[i].Cells.Rows.Length, field), from);
        }
        return (column, rows, first);
    }

    // (The text of the record, not of its cell, which would be a string made for each row: the mark is written by what
    // made the file. A record shorter than what a cut cell keeps is not looked through.)
    static CutRows CutIn(ChunkCells cells) => _cutRows.GetValue(cells, static key =>
    {
        int rows = 0, first = -1;
        var of = ((ChunkCells)key).Rows;
        for (int i = 0; i < of.Length; i++)
            if (IsCut(of[i].Text) && rows++ == 0) first = i;
        return new CutRows(rows, first);
    });

    static CutRows CutIn(CsvFile file, int[] records, int from, int to, int field) => _cutRows.GetValue(file, _ =>
    {
        int rows = 0, first = -1;
        var column = file.Column(field);
        for (int row = from; row < to; row++)
            if (IsCut(column[records[row]]) && rows++ == 0) first = row - from;
        return new CutRows(rows, first);
    });

    // ---- what the format read of the lines, as counted when they were read (DESIGN.md §11.129) ----
    //
    // A line the format (or pattern) does not read goes on the row above it: a stack trace, a message under its time.
    // But so does a row the format did not read (a tag it has not, a level written otherwise), and it is then counted
    // nowhere. Which lines were read is known where they are read, and is kept beside the rows made of them
    // (PatternRows.LinesRead): how many lines began a row, how many did not, and of those how many begin as the rows do,
    // with a day and a time (or a time of day, where the rows begin so). Of every line, whatever a row keeps of it.

    // What was read of the files of a table read by a pattern, each with its file: null when it is not known of one of
    // them (made before this was counted, or the count lost).
    List<(string File, PatternRows.LinesRead Read)>? ReadOf(TableData t)
    {
        if (t.Decl.Pattern == null || t.Files.Count == 0) return null;
        var read = new List<(string, PatternRows.LinesRead)>();
        foreach (var file in t.Files)
        {
            if (!t.Made.TryGetValue(file, out var made) || PatternRows.Read(made) is not { } of) return null;
            read.Add((file, of));
        }
        return read;
    }

    /// <summary>
    /// Whether the format (or pattern) of a table reads none of the lines of its files: each line is then a row of its
    /// own, whole in the last column. With it, the first line. Null: it reads some, or it is not known.
    /// </summary>
    string? ReadsNone(TableData t)
    {
        if (t.RowCount == 0 || ReadOf(t) is not { } read || read.Sum(r => r.Read.Rows) > 0 || read.Sum(r => r.Read.Others) == 0) return null;
        return t.Find(PatternRows.Names(t.Decl.Pattern!, t.Decl.Rest)[^1]) is { Raw: { Count: > 0 } raw } ? raw[0] : "";
    }

    // The lines of a table's files that begin as its rows do and were not read: how many, where the first is (its file
    // and its line), and whether the rows begin with a time of day (not a day and a time). Null: none, or not known.
    (long Lines, string File, long Line, bool Clock)? UnreadOf(TableData t)
    {
        if (ReadOf(t) is not { } read || read.Sum(r => r.Read.Unread) is not (> 0 and var lines)) return null;
        // (Lines a table made of this one's rows reads, `table トレース from robot lines "^\["`, are rows of that one: a log
        // whose rows carry lines written by another, each with its time, was warned of at every writing of the book,
        // though a table of it read every one. Those neither reads are said. Soro-Lab c02, DESIGN.md §11.392.)
        if (ReadersOf(t) is { Count: > 0 } readers)
        {
            (long Lines, string File, long Line, bool Clock)? left = null;
            foreach (var (path, of) in read.Where(r => r.Read.Unread > 0))
            {
                (long Lines, long First) beside;
                try { beside = PatternRows.UnreadBeside(path, t.Decl.Pattern!, t.Decl.Lines, of.Clock, readers); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { beside = (of.Unread, of.FirstUnread); }
                if (beside.Lines > 0) left = left is { } before ? before with { Lines = before.Lines + beside.Lines } : (beside.Lines, path, beside.First, of.Clock);
            }
            return left;
        }
        var (file, first) = read.First(r => r.Read.Unread > 0);
        return (lines, file, first.FirstUnread, first.Clock);
    }

    // How the tables of the lines inside a table's rows (`from TABLE lines "…"`) read them. None of a log of sections,
    // whose lines not read begin as a section does: each of those is a row of no table of its lines.
    List<(string Pattern, string? Lines)> ReadersOf(TableData t) => t.Decl.Sections.Contains("\tstart") ? []
        : [.. Decl.Tables.Where(x => x.LinesOf == t.Decl.Name && x.Pattern != null).Select(x => (x.Pattern!, x.Lines))];

    internal static bool IsCut(string text) => text.Contains(PatternRows.CutMark, StringComparison.Ordinal);

    /// <summary>
    /// Whether a text is a cell that was cut, which what searches it reads whole from its file (<see cref="Whole"/>):
    /// the cell's own text, not one made of it (`upper(内容)` holds the mark too, and is searched as it is kept).
    /// </summary>
    internal static bool ReadWhole(string text) => IsCut(text) && _cutAt.TryGetValue(text, out _);

    /// <summary>
    /// A text for what reads so many characters of it from its start (`left`, `mid`): the cell whole, from its file,
    /// when it was cut and what is read goes past what a row keeps; else the text itself. As `right` and `len` read
    /// such a cell: `mid(内容, 790, 20)` was empty of a text `len` says is 826 long, and `left(内容, 600)` the 500
    /// characters with the words of the mark after them, with nothing said. (No cell is cut before
    /// <see cref="PatternRows.MostCarried"/> characters: what reads no further looks for no mark.) DESIGN.md §11.466.
    /// </summary>
    internal static string PastTheCut(string s, long reach) =>
        reach > PatternRows.MostCarried && s.IndexOf(PatternRows.CutMark, StringComparison.Ordinal) is >= 0 and var cut && reach > cut ? Whole(s) : s;

    // ---- a cell that was cut, whole (DESIGN.md §11.134) ----
    //
    // What a row keeps of the lines under it is cut at 500 characters, so that a log is not held whole. What searches a
    // text or reads it to its end (`has`, `ends`, `match`, `exception`, `len`, `right`) reads such a cell whole: the
    // lines of its row, from the file they are in, there and then. So `count(robot where 内容 has "…")` is of all the
    // text the file holds, and nothing is to be said about what was not looked through. (Said instead, before nine
    // answers of thirteen and at every line of a book that searched, it was read past by the second time.)
    // The cell is shown as it is kept, cut and saying so; a column made of it (`shape(内容)`, `lower(内容)`) is made of
    // what is kept, and a search of that one is told as before (CutIn).

    // Where a text that was cut is a cell: its table and row. By the text itself, the one string a cell holds, so that
    // it is known wherever the value is handed on (a table made of the table, a source of several).
    // (Kept with the text, not with the book: a book made of the one before takes its cells as they were, without
    // reading them anew. Where its lines are is as it was when the cell was read; were the file written anew since, what
    // is read there would not go on from what the cell holds, and the cell stays as it is kept.)
    sealed record CutRow(string File, int Line, int Lines, string? Only, string? End = null);
    static readonly ConditionalWeakTable<string, CutRow> _cutAt = new();

    Value CutAt(Value v, TableData t, int row)
    {
        if (v is TextValue { S: var s } && t.Decl.Pattern != null && t.Segments.Count > 0 && IsCut(s) && !_cutAt.TryGetValue(s, out _)
            && Place(t, row) is var (file, _, line) && file.Length > 0)
            _cutAt.AddOrUpdate(s, new CutRow(file, line - 1, Math.Max(1, t.RecordAt(row).Newlines), t.Decl.Lines, t.Decl.Sections.FirstOrDefault(x => x.StartsWith("\tend\t", StringComparison.Ordinal))?[5..]));
        return v;
    }

    // The last cell asked whole, and what it came to: `内容 has "a" or 内容 has "b"` reads the row once.
    // (How many could not be read whole, counted for the question being answered: where it is asked, and in what it
    // starts side by side. One count for all was shared by questions answered at once, each told of the others' rows.)
    static readonly AsyncLocal<long[]?> _notWhole = new();
    [ThreadStatic] static string? t_cut;
    [ThreadStatic] static string? t_whole;

    /// <summary>A text as its file has it, when it is a cell that was cut; else the text itself.</summary>
    internal static string Whole(string s)
    {
        if (ReferenceEquals(s, t_cut)) return t_whole!;
        int mark = s.IndexOf(PatternRows.CutMark, StringComparison.Ordinal);
        if (mark < 0 || !_cutAt.TryGetValue(s, out var at)) return s;
        string whole = s;
        if (WholeLines.Read(at.File, at.Line, at.Lines) is { Length: > 1 } lines)
        {
            // What the row keeps of the lines under it is the start of them all, each without the blanks at its end, a
            // line `lines` leaves out an empty one: found at the end of what the cell holds before its mark, and what
            // comes after it in the file put in the mark's place.
            var only = at.Only is { } wanted ? PatternRows.Reading(wanted) : null;
            var under = new System.Text.StringBuilder();
            // (Of a section, to the line it ends with: what follows is of no section, and is not in the cell.)
            var ends = at.End is { } closing ? PatternRows.Reading(closing) : null;
            bool ended = false;
            for (int i = 1; i < lines.Length; i++)
            {
                under.Append('\n').Append(!ended && (only == null || only.IsMatch(lines[i])) ? lines[i] : "");
                if (ends != null && !ended) ended = ends.IsMatch(lines[i]);
            }
            string carried = under.ToString(), kept = s[..mark];
            if (kept.Length == 0) whole = carried.Trim();
            // (As much of them as the cell may hold: its 500 characters, and the line breaks between, which are not counted.)
            // (And the blanks the lines under begin with, where the row's own line holds nothing of the column: the cell
            // then begins at the first letter under it. `2026-09-11 09:33:40, Info   CSI` with all it says in the lines
            // under: counted as one character, such a row was not found again, and was said to be gone. §11.153.)
            else for (int k = Math.Min(carried.Length, kept.Length + carried.Length - carried.AsSpan().TrimStart().Length); k > 0; k--)
            {
                var start = carried.AsSpan(0, k).TrimStart();
                if (start.Length == 0 || kept[^1] != start[^1] || !kept.AsSpan().EndsWith(start, StringComparison.Ordinal)) continue;
                whole = string.Concat(kept, carried.AsSpan(k)).TrimEnd();
                break;
            }
        }
        // (Not read whole: the file gone, or written anew since. Counted, for the answer to say so.)
        if (ReferenceEquals(whole, s) && _notWhole.Value is { } counted) Interlocked.Increment(ref counted[0]);
        (t_cut, t_whole) = (s, whole);
        return whole;
    }

    // What a question looks through: the column before `has` or `ends` (`内容 has "x"`, `firstLine(内容) has "x"`), and the one
    // in a function that reads a text to its end.
    [GeneratedRegex(@"(?<name>[\p{L}_][\p{L}\p{Nd}_]*)\s*\)*\s+(?:not\s+)?(?:line\s+)?(?:has|ends)\b|\b(?:match|matchAll|matchCount|rightOf|exception|body|len|right)\s*\(\s*(?:[A-Za-z]+\s*\(\s*)*(?:[\p{L}_][\p{L}\p{Nd}_]*\.)?(?<name>[\p{L}_][\p{L}\p{Nd}_]*)")]
    private static partial Regex LooksThrough();

    // A column looked through in its first line alone: `firstLine(内容) has "x"`, `firstLine(robot.内容) ends "x"`.
    [GeneratedRegex(@"\bfirstLine\s*\(\s*(?:[\p{L}_][\p{L}\p{Nd}_]*\.)?(?<name>[\p{L}_][\p{L}\p{Nd}_]*)\s*\)\s+(?:not\s+)?(?:has|ends)\b")]
    private static partial Regex InFirstLine();

    [GeneratedRegex("\"[^\"]*\"|`(?:[^`]|``)*`")]
    private static partial Regex Quoted();

    [GeneratedRegex(@"[\p{L}_][\p{L}\p{Nd}_]*")]
    private static partial Regex Word();

    // Said before the answer to a question that looks through a column with cells that were cut: how many, and how to read
    // one whole. Null when it looks through none.
    string? CutIn(string question)
    {
        var bare = Quoted().Replace(question, "\"\"");
        return CutSaid([.. Word().Matches(bare).Select(m => FindTable(m.Value)).OfType<TableData>().Distinct().Select(t => (t, bare))], follow: true);
    }

    // The same of some texts, each a formula said of a table (its columns by their names). `follow`: what the columns
    // it reads search themselves is its search too (not for a line of the book: the line of that column says its own).
    //
    // A cell that was cut is read whole, from its file, by what searches it itself (`内容 has "x"`, `match(内容, …)`,
    // `firstLine(内容)`: see Whole), and nothing is to be said of that. What is left to say is of a text made of such a
    // cell as it is kept (`lower(内容) has "x"`, `型 has "x"` of `col 型 = shape(内容)`, `body(内容)`): that one is of
    // the 500 characters and no more. (DESIGN.md §11.134.)
    string? CutSaid(IReadOnlyList<(TableData Table, string Text)> looked, bool follow)
    {
        var through = new List<TableData>();
        var seen = new HashSet<(Column, bool)>();
        var followed = new HashSet<Column>();
        void Looked(TableData t, string text)
        {
            var (rest, _) = FirstLines(text);
            var itself = SearchesItself().Matches(rest).Select(m => m.Groups["name"].Index).ToHashSet();
            foreach (Match m in LooksThrough().Matches(rest))
                if (t.Find(m.Groups["name"].Value) is { } column) CutUnder(t, column, seen, through, made: !itself.Contains(m.Groups["name"].Index));
            if (follow)
                foreach (Match word in Word().Matches(text))
                    if (t.Find(word.Value) is { } read) Follow(t, read);
        }
        void Follow(TableData t, Column c)
        {
            if (!followed.Add(c)) return;
            if (c.Joined is { } joined) foreach (var (table, _, of) in joined) Follow(table, of);
            else if (c.LinkedTo is { } linked) { if (t.Source is { } source) Follow(source, linked); }
            else if (c.Decl?.Formula is { } formula)
            {
                string text = Quoted().Replace(formula.Text, "\"\"");
                Looked(t, text);
                // (A pivot's column is said of the rows of the table it is made of.)
                if (t.Groups != null && t.Source is { } of) Looked(of, text);
            }
        }
        foreach (var (t, text) in looked) Looked(t, text);
        if (through.Count == 0) return null;
        var said = new List<string>();
        // (Of several tables: where a row is to be read whole is said of the first, and the others by their rows alone.
        // Four lines before nine answers of thirteen were read past by the second. DESIGN.md §11.131.)
        string? itself = null;
        foreach (var t in through)
            if (CutOf(t) is ({ } column, var rows and > 0, var first))
            {
                said.Add($"{(rows == 1 ? "1 row" : $"{rows:#,0} rows")} of {t.Name}" + (said.Count == 0 ? $" ({t.Name} at \"{PlaceName(t, first)}\" gives {(rows == 1 ? "it" : "the first")} whole)" : ""));
                itself ??= column.Name;
            }
        return said.Count == 0 ? null
            : $"(Not looked through: what stands past the {PatternRows.MostCarried} characters a row keeps of the lines under it, in {string.Join(", ", said)}: the text searched is made of the cell as it is kept."
              + (itself != null ? $" Searched itself, `{itself} has …` or match({itself}, …), a cell is read whole from its file.)" : ")");
    }

    // What searches a column itself, and so reads a cell that was cut whole: the column straight before `has` or `ends`
    // (`内容 has "x"`, `robot.内容 not has "x"`), and the one a function that reads to the end is given (`match(内容, …)`).
    [GeneratedRegex(@"(?<name>[\p{L}_][\p{L}\p{Nd}_]*)\s+(?:not\s+)?(?:line\s+)?(?:has|ends)\b|\b(?:match|matchAll|matchCount|rightOf|exception|len|right)\s*\(\s*(?:[\p{L}_][\p{L}\p{Nd}_]*\.)?(?<name>[\p{L}_][\p{L}\p{Nd}_]*)\s*[,)]")]
    private static partial Regex SearchesItself();

    // `firstLine(内容)`, `firstLine(robot.内容)`, wherever it stands in a formula: the first line of a column.
    [GeneratedRegex(@"\bfirstLine\s*\(\s*(?:[\p{L}_][\p{L}\p{Nd}_]*\.)?(?<name>[\p{L}_][\p{L}\p{Nd}_]*)\s*\)")]
    private static partial Regex FirstLineOf();

    // A formula without the first lines it takes (`firstLine(内容)` is then no name), and the columns it takes them of.
    static (string Without, List<string> First) FirstLines(string text)
    {
        var first = new List<string>();
        string rest = FirstLineOf().Replace(text, m => { first.Add(m.Groups["name"].Value); return "\"\""; });
        return (rest, first);
    }

    // The lines of the book that search a text that is cut, said once for those that miss the same rows (SR258, as the
    // texts that quote such a search are): a column, a condition, a check, a mark or a value that says `has`, `match`…
    // of such a column. The book says how many rows are cut (SR255); which of its numbers that touches was said to a
    // question alone, and a table shown whole, with a column of "no" in it, said nothing (DESIGN.md §11.129). Said at
    // each line, it was the same long sentence twenty times, and was read past (§11.130). Told of the text of each
    // line: nothing is calculated for it.
    void SayCutSearches()
    {
        if (!Tables.Any(t => t.Decl.Pattern != null && CutOf(t.Own) is (_, > 0, _))) return;
        var found = new List<(string Cut, string What, Statement At)>();
        void Of(string what, Statement? at, IReadOnlyList<(TableData, string)> looked)
        {
            if (at != null && CutSaid(looked, follow: false) is { } cut) found.Add((cut.TrimStart('(').TrimEnd(')'), what, at));
        }
        static string Bare(Formula f) => Quoted().Replace(f.Text, "\"\"");
        // (A formula at the margin names its tables; one under a table reads that table's columns, a pivot's those of the
        // table it is made of.)
        IReadOnlyList<(TableData, string)> Named(string bare) => [.. Word().Matches(bare).Select(m => FindTable(m.Value)).OfType<TableData>().Distinct().Select(t => (t, bare))];
        IReadOnlyList<(TableData, string)> Under(TableData t, string bare) => [(t, bare), .. t.Groups != null && t.Source is { } of ? new[] { (of, bare) } : [], .. Named(bare)];
        foreach (var v in Decl.Values) Of($"'{v.Name}'", v.At, Named(Bare(v.Formula)));
        foreach (var t in Tables)
        {
            foreach (var c in t.Decl.Cols.Where(c => c.Formula != null)) Of($"'{t.Name}.{c.Name}'", c.At, Under(t, Bare(c.Formula!)));
            if (t.Decl.Where is { } where) Of($"the rows of '{t.Name}'", t.Decl.WhereAt, Under(t.Source ?? t, Bare(where)));
            foreach (var k in t.Decl.Checks) Of($"a check of '{t.Name}'", k.At, Under(t, Bare(k.Formula)));
            foreach (var m in MarksUnder(t).Where(m => m.Condition != null)) Of($"a mark of '{t.Name}'", m.At, Under(t, Bare(m.Condition!)));
            if (t.Decl.Cell?.Formula is { } cell) Of($"the cells of '{t.Name}'", t.Decl.Cell.At, Under(t, Bare(cell)));
        }
        foreach (var same in found.GroupBy(f => f.Cut))
        {
            var lines = same.OrderBy(f => LineOf(f.At)).ToList();
            string where = string.Join(", ", lines.Take(MostLinesSaid).Select(f => $"{LineOf(f.At)} ({f.What})")) + (lines.Count > MostLinesSaid ? $" and {lines.Count - MostLinesSaid} more" : "");
            Say(new Diagnostic("SR258", Severity.Info, $"{(lines.Count == 1 ? "A line" : $"{lines.Count} lines")} of the book {(lines.Count == 1 ? "searches" : "search")} a text that is cut, and what {(lines.Count == 1 ? "it comes" : "they come")} to may miss rows: {(lines.Count == 1 ? "line" : "lines")} {where}. {same.Key}", 0), lines[0].At);
        }
        SayNotReadWhole();
    }
    const int MostLinesSaid = 12;

    // A column a table calculates that is empty on every row of one of its files and filled on most rows of the others:
    // a file written otherwise than the formula reads, or read otherwise than the others. Said, for nothing else
    // shows it: the column is a column, and its empty cells are counted as the rest are. (`状態 = match(本文, …)` was
    // empty on all 151 rows of one file and all 192 of another, and 25 failures of 55 were not counted: it was seen by
    // chance. DESIGN.md §11.154.) Of tables of no more than a hundred thousand rows: every cell of the column is read.
    void SayEmptyInAFile()
    {
        const int MostRows = 100_000, FewestOfAFile = 10;
        foreach (var t in Tables)
        {
            if (t.Decl.SourceFile == null || t.Groups != null || t.Files.Count < 2 || t.RowCount > MostRows || t.RowCount < 2 * FewestOfAFile) continue;
            var made = t.Columns.Where(c => c.Decl?.Formula != null && c.Raw == null).Take(16).ToList();
            if (made.Count == 0) continue;
            var fileOf = new string[t.RowCount];
            for (int row = 0; row < t.RowCount; row++) fileOf[row] = Place(t, row).File;
            var rowsOf = fileOf.GroupBy(f => f).ToDictionary(g => g.Key, g => g.Count());
            if (rowsOf.Count(f => f.Value >= FewestOfAFile) < 2) continue;
            foreach (var c in made)
            {
                var filled = new Dictionary<string, int>();
                for (int row = 0; row < t.RowCount; row++)
                    if (Read(t, row, c) is not (EmptyValue or ErrorValue or TextValue { S.Length: 0 })) filled[fileOf[row]] = filled.GetValueOrDefault(fileOf[row]) + 1;
                var none = rowsOf.Where(f => f.Value >= FewestOfAFile && !filled.ContainsKey(f.Key)).OrderByDescending(f => f.Value).ToList();
                if (none.Count == 0 || none.Count * 2 > rowsOf.Count) continue;
                int others = rowsOf.Where(f => filled.ContainsKey(f.Key)).Sum(f => f.Value), theirs = filled.Values.Sum();
                if (theirs * 2 < others) continue;
                Say(new Diagnostic("SR266", Severity.Info, $"'{c.Name}' is empty on every row of {(none.Count == 1 ? $"{Path.GetFileName(none[0].Key)} ({none[0].Value:#,0} rows)" : $"{none.Count} files ({string.Join(", ", none.Take(3).Select(f => $"{Path.GetFileName(f.Key)}: {f.Value:#,0} rows"))}{(none.Count > 3 ? ", …" : "")})")}, and filled on {theirs:#,0} of the {others:#,0} rows of the other files of '{t.Name}': {(none.Count == 1 ? "that file" : "those files")} may be written otherwise than `{c.Decl!.Formula!.Text}` reads (look at a row: `{t.Name} where {c.Name} is empty top 3`), or it is as it should be", 0, t.Name, c.Name), c.Decl!.At);
            }
        }
    }

    // A pattern that writes `\\w`, `\\d`, `\\(`: the character `\` and then a letter, where `\w` was meant (the text
    // of a pattern is as it is written: a `\` is not doubled, as it is in JSON and in the strings of most languages).
    // What to say of it, or null. (Told where it finds nothing: `C:\\data` is a path, and finds one. And of the letters
    // of a class alone: `[^\\]+\\[^\\]+`, a part of a path between two `\`, is written right, and was told it was not.)
    internal static string? TwoBackslashes(string text) =>
        Regex.Match(text, @"\\\\([wdsWDSb])") is { Success: true } m
            ? $"the pattern writes `\\\\{m.Groups[1].Value}`, which looks for the character `\\` and then `{m.Groups[1].Value}`: for `\\{m.Groups[1].Value}`, write one `\\` (a text of Soro is as it is written; nothing is doubled in it)"
            : null;

    // A column a table calculates by a pattern (`match`, `matchAll`, `matchCount`) that finds nothing on any row:
    // empty, or 0, on every one. A formula that is wrong far more often than data that has nothing to find; and
    // nothing else shows it, for an empty column is a column. (`コード = match(本文, "…\\w+\\(…")`, its `\` doubled as
    // JSON has them, was empty on all 1,575 rows, with no finding. DESIGN.md §11.155.) Of tables of no more than a
    // hundred thousand rows: every cell of the column is read.
    void SayFindsNothing()
    {
        foreach (var t in Tables)
        {
            if (t.Groups != null || t.RowCount is < 5 or > 100_000) continue;
            foreach (var c in t.Columns.Where(c => c.Raw == null && c.Decl?.Formula is { } f && Regex.IsMatch(f.Text, @"\b(?:match(?:All|Count)?|find)\s*\(")).Take(16))
            {
                bool none = true;
                for (int row = 0; row < t.RowCount && none; row++)
                    none = Read(t, row, c) is EmptyValue or TextValue { S.Length: 0 } or NumberValue { N: 0 };
                if (!none) continue;
                string text = c.Decl!.Formula!.Text;
                // (How many are written some way may well be none, in a log where nothing went wrong: told, not warned of.)
                bool byFormat = Regex.IsMatch(text, @"\bfind\s*\(") && !Regex.IsMatch(text, @"\bmatch(?:All|Count)?\s*\(");
                Say(new Diagnostic("SR267", Regex.IsMatch(text, @"\b(?:match(?:All)?|find)\s*\(") || TwoBackslashes(text) != null ? Severity.Warning : Severity.Info, $"'{c.Name}' finds nothing on any of the {t.RowCount:#,0} rows of '{t.Name}': `{text}` comes to {(Regex.IsMatch(text, @"\bmatchCount\s*\(") ? "0" : "empty")} on every one"
                    + (TwoBackslashes(text) is { } twice ? $". {char.ToUpperInvariant(twice[0])}{twice[1..]}"
                        : byFormat ? $". Look at a row the format is meant for (`{t.Name} top 3`), and hold the format against it: what is written in it is looked for as it is written, large and small letters too; a column reads to the text written after it, and a single word where a blank and another column follow (`{{name:text}}` for more){PatternRows.LetterAfterAColumn(text)}"
                        : $". Look at a row the pattern is meant for (`{t.Name} top 3`), and hold the pattern against it: `^` and `$` are the start and end of each line"), 0, t.Name, c.Name), c.Decl.At);
            }
        }
    }

    // A column that cuts a text at a mark (`leftOf`, `rightOf` and the two by the last) whose mark is written on no row:
    // `leftOf` then gives the text whole, which looks like a value, and `rightOf` nothing. A mark that is on no row at
    // all is a mark written wrongly far more often than a column with nothing to cut. (`leftOf(rightOf(内容,
    // "Initialising client "), " with senderID")`, of a log that wrote another kind of space before `with`: 66 rows
    // of the text whole, one group each, and no finding. DESIGN.md §11.166.) Of tables of no more than a hundred
    // thousand rows.
    void SayMarkNowhere()
    {
        static void Cuts(Expr e, List<CallExpr> into)
        {
            switch (e)
            {
                case CallExpr { IsAggregate: false } c:
                    if (c.Name is "leftOf" or "rightOf" or "leftOfLast" or "rightOfLast" && c.Args is [_, TextLit { Value.Length: > 0 }]) into.Add(c);
                    foreach (var a in c.Args) Cuts(a, into);
                    break;
                case BinaryExpr b: Cuts(b.Left, into); Cuts(b.Right, into); break;
                case UnaryExpr u: Cuts(u.Operand, into); break;
            }
        }
        foreach (var t in Tables)
        {
            if (t.Groups != null || t.RowCount is < 5 or > 100_000) continue;
            foreach (var c in t.Columns.Where(c => c.Raw == null && c.Decl?.Formula is { } f && f.Text.Contains("Of", StringComparison.Ordinal)).Take(16))
            {
                var formula = c.Decl!.Formula!;
                var cuts = new List<CallExpr>();
                Cuts(formula.Root, cuts);
                foreach (var cut in cuts.Take(4))
                {
                    string mark = ((TextLit)cut.Args[1]).Value;
                    int texts = 0;
                    bool found = false;
                    for (int row = 0; row < t.RowCount && !found; row++)
                    {
                        if (Eval(cut.Args[0], new Ctx(t, row, null, formula, null)) is not TextValue { S: var s }) continue;
                        texts++;
                        found = IsCut(s) || AnySpace.For(s, mark).Contains(mark, StringComparison.Ordinal);
                    }
                    if (found || texts < 5) continue;
                    bool left = cut.Name.StartsWith("left", StringComparison.Ordinal);
                    Say(new Diagnostic("SR267", Severity.Warning, $"'{c.Name}': the mark \"{mark}\" of `{formula.Slice(cut)}` is written on none of the {texts:#,0} rows of '{t.Name}' that have a text there, so {cut.Name} gives {(left ? "the text whole on every one (as it does where the mark is not)" : "nothing on any of them")}. Look at a row (`{t.Name} show {formula.Slice(cut.Args[0])} top 3`) and hold the mark against it: its letters large and small as the text writes them"
                        , 0, t.Name, c.Name), c.Decl.At);
                }
            }
        }
    }

    // The tables that keep rows cut, of files whose lines cannot be read again where a row is searched (UTF-16; a file
    // gone): what searches such a row searches what is kept of it, and says so here, once, for the book. (Of Shift_JIS
    // it was so too, and nothing was said: a column of `match(本文, …)` was empty on every long row of two files, and
    // 25 failures of 55 were not counted. DESIGN.md §11.154.)
    void SayNotReadWhole()
    {
        foreach (var t in Tables)
        {
            if (t.Decl.Pattern == null || t.Files.Count == 0 || CutOf(t) is not var (column, rows, first) || rows == 0) continue;
            var not = t.Files.Where(f => !WholeLines.Readable(f)).ToList();
            if (not.Count == 0)
            {
                // (And tried, on the first of them: a row that is not found again in its file, whatever the reason, is
                // said and not passed over.)
                if (Read(t, first, column) is TextValue { S: var kept } && IsCut(kept) && ReferenceEquals(Whole(kept), kept) && Place(t, first) is var (file, _, line))
                    Say(new Diagnostic("SR265", Severity.Warning, $"{rows:#,0} {(rows == 1 ? "row" : "rows")} of '{t.Name}' {(rows == 1 ? "holds" : "hold")} more in '{column.Name}' than a row keeps ({PatternRows.MostCarried} characters of the lines under it), and the first of them was not found again in its file ({Path.GetFileName(file)}:{line}): what `has`, `match`, `len` and the like say of such rows is of what is kept, and may miss what stands after it. Its lines are not where they were read (the file written anew meanwhile: read the book again; or lines that end otherwise than the file is read by)", 0, t.Name), t.Decl.At);
                continue;
            }
            string why = not.Any(File.Exists) ? "written in UTF-16 or UTF-32, where a line is not found by its bytes" : "gone";
            Say(new Diagnostic("SR265", Severity.Warning, $"{rows:#,0} {(rows == 1 ? "row" : "rows")} of '{t.Name}' {(rows == 1 ? "holds" : "hold")} more in '{column.Name}' than a row keeps ({PatternRows.MostCarried} characters of the lines under it), and {(not.Count == 1 ? "its file" : $"{not.Count} of its files")} cannot be read again where a row is searched ({Path.GetFileName(not[0])}{(not.Count > 1 ? ", …" : "")}: {why}). What `has`, `match`, `len` and the like say of those rows is of what is kept, and may miss what stands after it: {(why == "gone" ? "put the file back" : "save the file as UTF-8, and read that")}", 0, t.Name), t.Decl.At);
        }
    }

    // ---- rows of files that are not in the order of their times (DESIGN.md §11.133) ----
    //
    // `first(T where …)`, `last`, `after`, `before`, `prev`, `next` go by the order of the rows, and the rows of files are
    // in the order they are read. Files written one after another are read in the order of their first times (§11.110),
    // but two written over the same hours (`…Studio.log` and `…Studio.Project.log` of one day) are in no order of time
    // however they are put: `first(studio where 時刻 >= 2026-12-10)` gave a row of 14:15:20 where one of 14:13:41 was.
    // Said, with the `sort` to write. Not put in order without a word: the windows and the lines of a book that is
    // there would come to other answers, and a large log would be sorted at every reading.

    // Of a chunk's rows, by the text of a field that holds times written alike (a day and a time): how many are earlier
    // than the row before them, the first such, and the first and last of them. Null: a row whose field is no such time.
    sealed record TimeOrder(int Earlier, int FirstEarlier, string First, string Last);
    static readonly ConditionalWeakTable<ChunkCells, Dictionary<int, TimeOrder?>> _timeOrder = new();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}:\d{2}")]
    private static partial Regex TimeWritten();

    static TimeOrder? OrderIn(ChunkCells cells, int field)
    {
        var known = _timeOrder.GetOrCreateValue(cells);
        lock (known)
        {
            if (known.TryGetValue(field, out var order)) return order;
            int earlier = 0, firstEarlier = -1;
            string? first = null, last = null;
            var rows = cells.Rows;
            for (int i = 0; i < rows.Length; i++)
            {
                string at = rows[i].Field(field).Trim();
                if (at.Length == 0) continue;
                if (at.Length < 19 || !char.IsAsciiDigit(at[0]) || at[4] != '-' || at[13] != ':') return known[field] = null;
                if (at[10] == 'T') at = string.Concat(at.AsSpan(0, 10), " ", at.AsSpan(11));
                if (last != null && string.CompareOrdinal(at, last) < 0 && earlier++ == 0) firstEarlier = i;
                first ??= at;
                last = at;
            }
            return known[field] = first == null ? new TimeOrder(0, -1, "", "") : new TimeOrder(earlier, firstEarlier, first, last!);
        }
    }

    // Of each pair: the rows of its source that end with nothing begun before them (the log begins in the middle of
    // one, or a start was not written). They are in no row of the pair, and nothing else says so. DESIGN.md §11.135.
    void SayPairs()
    {
        // (`said`: the table of the name written; `t`: the pair it is, that one or, of a pair with a `where`, the pair
        // with every row. PairWritten.)
        foreach (var (said, t) in Tables.Select(said => (said, PairWritten(said))).Where(p => p.Item2 is { Decl: { PairLost: not null, PairEnd: not null }, Source: not null }).Select(p => (p.said, p.Item2!)))
        {
            var (endName, endWhen, endAt) = t.Decl.PairEnd!.Value;
            if (!_tables.TryGetValue(t.Decl.SourceTable!, out var source)) continue;
            if (source.Columns.FirstOrDefault(c => c.Decl?.Name == t.Decl.PairLost && source.Decl.ForPivots.Any(p => ReferenceEquals(p.Col, c.Decl))) is not { } lost) continue;
            AllCellsOf(source, lost);
            int alone = 0, first = -1;
            for (int r = 0; r < source.RowCount; r++)
                if (GetCell(source, r, lost) is BoolValue { B: true } && alone++ == 0) first = r;
            if (alone == 0) continue;
            string why = t.Decl.PairBy.Count == 0 && PairedBy(t, source, lost) is { } by
                ? $"each of them has the {by} of a row that began before it, as when one thing begins several at once (processes, each by its id): `by {by}` under the pair takes each end to its own start"
                : "the file begins after it began, or what begins is written another way";
            Say(new Diagnostic("SR262", Severity.Info, $"{(alone == 1 ? "1 row" : $"{alone:#,0} rows")} of '{source.Name}' {(alone == 1 ? "ends" : "end")} what no row before {(alone == 1 ? "it" : "them")} began ({(alone == 1 ? "" : "the first ")}at {PlaceName(source, first) ?? RowLabel(source, first)}): {(alone == 1 ? "it is" : "they are")} in no row of '{said.Name}' (`end {endName} = {endWhen.Text}` with no `start` before{(t.Decl.PairBy.Count > 0 ? $", of the same {string.Join(", ", t.Decl.PairBy)}" : "")}: {why})", 0, said.Name), endAt);
        }
    }

    // Of a pair with no `by` some of whose ends come with nothing begun before them: a column of its source in which
    // every such end has the value of a row that began before it, and the rows that begin have more than one value.
    // (One launch of a game wrote three rows that begin, a process each with its id, and three that end: without `by`
    // the first end closed the row, the other two were "alone", and the pair was begun by the one line only that game
    // wrote. `by PID` pairs each with its own, and its end's exit code is its own. Soro-Lab r66, DESIGN.md §11.300.)
    // Null: none such. The columns the book or the files name, not those a pair or a pivot has made.
    string? PairedBy(TableData pair, TableData source, Column lost)
    {
        if (pair.Decl.PairStart is not var (startName, _, _)) return null;
        if (source.Columns.FirstOrDefault(c => c.Decl is { } d && d.For == pair.Name && d.As == startName) is not { } began) return null;
        var starts = new List<int>();
        var alone = new List<int>();
        for (int r = 0; r < source.RowCount; r++)
        {
            if (GetCell(source, r, began) is not (EmptyValue or ErrorValue)) starts.Add(r);
            if (GetCell(source, r, lost) is BoolValue { B: true }) alone.Add(r);
        }
        if (starts.Count < 2 || alone.Count == 0) return null;
        var time = TimeOf(source);
        foreach (var c in source.Columns)
        {
            if (c.Decl?.For != null || ReferenceEquals(c, time) || ReferenceEquals(c, began) || ReferenceEquals(c, lost) || GridEditor.Unnamed(source, c)) continue;
            var begun = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (int r in starts)
                if (GetCell(source, r, c) is TextValue or NumberValue && Format(GetCell(source, r, c)).Trim() is { Length: > 0 } v) begun.TryAdd(v, r);
            if (begun.Count < 2) continue;
            bool every = true;
            foreach (int r in alone)
                if (GetCell(source, r, c) is not (TextValue or NumberValue) || !begun.TryGetValue(Format(GetCell(source, r, c)).Trim(), out int at) || at > r) { every = false; break; }
            if (every) return c.Name;
        }
        return null;
    }

    // Whether the files of a table that reads several were written over the same hours, so that its rows, one file
    // after another, are not in the order of their times: the column of times (the first of the file's columns whose
    // first row is a day and a time), how many rows are earlier than the row before them, and the first. Null: in
    // order, or only out of it within a file (the order its writer wrote in: two threads a thousandth apart).
    (Column Time, int Earlier, int FirstAt)? OutOfOrder(TableData own)
    {
        if (own.Segments.Count == 0 || own.RowCount < 2 || own.Segments.Any(s => s.Outlined != null)) return null;
        var time = own.Columns.FirstOrDefault(c => c.Raw is FieldColumn && c.Type.Kind is TypeKind.DateTime or TypeKind.Infer && TimeWritten().IsMatch(c.Raw[0]));
        if (time?.Raw is not FieldColumn { Field: var field }) return null;
        int earlier = 0, firstAt = -1;
        string? last = null, lastFile = null;
        bool files = false;
        foreach (var s in own.Segments)
        {
            if (OrderIn(s.Cells, field) is not { } order) return null;
            if (order.First.Length == 0) continue;
            if (last != null && string.CompareOrdinal(order.First, last) < 0)
            {
                if (earlier++ == 0) firstAt = s.FirstRow;
                // (Where a file begins: it was written over the hours of the one before.)
                files |= lastFile != null && !string.Equals(lastFile, s.File, Workbook.PathComparison);
            }
            lastFile = s.File;
            if (order.Earlier > 0 && firstAt < 0) firstAt = s.FirstRow + order.FirstEarlier;
            earlier += order.Earlier;
            last = order.Last;
        }
        return files ? (time, earlier, firstAt) : null;
    }

    // Of a table that says its column of times, by a line (`time 列`) or by its type (`col timeStamp : datetime
    // unixms`, the column a pair of it goes by with no `time` line: BookParser.TimeTyped): how many rows are earlier
    // than the latest before them, by the times worked out. Null where it is in order, or none is said, or the table
    // is sorted. (By its type, of a table read whole only: one in outline is not read to its end for this.)
    // (The time was said by `time` alone. Since a pair takes a column typed a time, §11.533, nobody writes the line:
    // a table of a database, its GPU errors by their id, had `first(…)` and `last(…)` of its rows as the earliest and
    // the latest on a page, both of one day where the rows were of two, and a pair of runs of five where they were
    // two, one of them ending before it began, without a word. Soro-Lab r148, DESIGN.md §11.535.)
    (Column Time, int Earlier, int FirstAt)? TimesOutOfOrder(TableData t, TableData own)
    {
        string? said = t.Decl.PairTime ?? (own.Segments.Any(s => s.Outlined != null) ? null : Syntax.BookParser.TimeTyped(t.Decl));
        if (said == null || own.Find(said) is not { } time || own.RowCount < 2) return null;
        long latest = long.MinValue;
        int earlier = 0, firstAt = -1;
        for (int r = 0; r < own.RowCount; r++)
        {
            if (Moment(Read(own, r, time)) is not { } at) continue;
            if (at.Ticks < latest) { if (earlier++ == 0) firstAt = r; }
            else latest = at.Ticks;
        }
        return earlier > 0 ? (time, earlier, firstAt) : null;
    }

    void SayOutOfOrder()
    {
        foreach (var t in Tables)
        {
            var own = t.Own;
            // (Sorted: the rows are in order, but not what the table calculates over them. The columns of a table that
            // reads files are calculated in the order of the files, DESIGN.md §11.47: a `next` there is of the row
            // after it in its file, beside rows shown in another order, and nothing said so.)
            // (And the pairs made of it: what a pair has its source calculate, where its rows begin and end, are such
            // columns, by names nobody writes. They were listed as the table's, 'times_began_first', 'times_ended', to be
            // written in a table made from this one: the pair is what is made of that table. Soro-Lab r148.)
            var over = t.Decl.Cols.Where(c => c.Formula is { } f && Syntax.BookParser.HasWindow(f.Text)).ToList();
            // (By the name the pair is written by: one with a `where` has its columns made for the pair with every row.)
            var pairs = over.Where(c => c.For != null).Select(c => Decl.Tables.FirstOrDefault(d => d.Name == c.For)?.KeptAs ?? c.For!).Distinct().ToList();
            var windows = t.Decl.Sort.Count > 0 ? over.Where(c => c.For == null).Select(c => c.Name).ToList() : [];
            if (t.Decl.Sort.Count > 0 && windows.Count + pairs.Count == 0 || t.Decl.IsPivot || t.Decl.SaidAsPair || _inTime.Contains(t)) continue;
            // (Told of the letters of a file's time; of a column `time` names whose cells are no such letters (a time of
            // a database, `col timeStamp : datetime unixms`), of the times worked out. A table of GPU errors said `time
            // timeStamp` and listed them by their id, 02:30:48 before 02:30:46, without a word. Soro-Lab r75.)
            bool lettered = own.Segments.Count > 0 && own.RowCount >= 2 && !own.Segments.Any(s => s.Outlined != null);
            if (((lettered ? OutOfOrder(own) : null) ?? TimesOutOfOrder(t, own)) is not var (time, earlier, firstAt)) continue;
            bool files = own.Files.Count > 1;
            Say(new Diagnostic("SR261", Severity.Warning, $"the rows of '{t.Name}' are not in the order of their times: {(earlier == 1 ? "1 row is" : $"{earlier:#,0} rows are")} earlier than the row before {(earlier == 1 ? "it" : "them")} ({(earlier == 1 ? "" : "the first ")}at {PlaceName(own, firstAt)}, after {PlaceName(own, firstAt - 1)}){(files ? $": its {own.Files.Count} files are read one after another, and some were written over the same hours" : "")}. {(t.Decl.Sort.Count > 0
                ? "The table is sorted, but " + (windows.Count > 0
                    ? $"{(windows.Count == 1 ? $"its column '{windows[0]}' is" : $"its columns {string.Join(", ", windows.Select(w => $"'{w}'"))} are")} calculated in the order of the files, as every column of a table that reads files is (`prev`, `next`, `cumsum`, `runs` go by the row before and after in the file, not by the rows as they are shown): write {(windows.Count == 1 ? "it" : "them")} in a table made from this one, `table NAME from {t.Name}`, where they go by its order{(pairs.Count > 0 ? $"; and {OfPairs(false)}" : "")}"
                    : $"{OfPairs(true)}")
                : $"`first`, `last`, `after`, `before`, `prev`, `next` and a pair of its rows (`run`, `gap`) go by the order of the rows, not by '{time.Name}': write `sort {time.Name}` under the table for the order of time, and columns of `prev`, `next`, `cumsum` in a table made from it (`table NAME from {t.Name}`: those of a table that reads files are calculated in the order of the files){(pairs.Count > 0 ? $"; {OfPairs(false)}" : "")}")}", 0, t.Name), t.Decl.At);
            // What is said of the pairs made of the table itself: where their rows begin and end is worked out as its
            // columns are, in the order of the files, sorted or not.
            string OfPairs(bool why) =>
                $"{(pairs.Count == 1 ? $"the pair '{pairs[0]}' of its rows is" : $"the pairs {string.Join(", ", pairs.Select(p => $"'{p}'"))} of its rows are")} worked out in the order of the files{(why ? ", as every column of a table that reads files is, not in the order the rows are shown in" : " too")}: make {(pairs.Count == 1 ? "it" : "them")} from a table made from this one (`table NAME from {t.Name}`, then `pair {pairs[0]} from NAME`), where {(pairs.Count == 1 ? "it goes" : "they go")} by its order";
        }
    }

    // The tables read by a pattern whose cells with the lines under a row a text is made of, as they are kept: a column
    // of a formula that hands such a cell on (`shape(内容)`, `lower(内容)`, `内容 + …`), not what in it reads the cell
    // whole (`firstLine(内容)`, `match(内容, …)`). `made`: the text searched is one made of the column; the column
    // searched itself, a cell of a file, is read whole and is not said.
    // The columns a formula hands on as they are, one or another of them: a name, `A ?? B`, `if(…, A, B)`. Null: it
    // makes something of them (or of nothing: a text written out is no cell).
    static List<string>? HandsOn(Expr e) => e switch
    {
        PathExpr { Segs: [NameSeg name] } => [name.Name],
        EmptyLit or TextLit => [],
        BinaryExpr { Op: "??" } b => HandsOn(b.Left) is { } l && HandsOn(b.Right) is { } r ? [.. l, .. r] : null,
        CallExpr { Name: "if", Args: [_, var then, var otherwise] } => HandsOn(then) is { } a && HandsOn(otherwise) is { } o ? [.. a, .. o] : null,
        _ => null,
    };

    void CutUnder(TableData t, Column c, HashSet<(Column, bool)> seen, List<TableData> found, bool made)
    {
        if (!seen.Add((c, made))) return;
        if (c.Raw != null) { if (made && CutOf(t) is var (column, _, _) && ReferenceEquals(column, c) && !found.Contains(t)) found.Add(t); }
        else if (c.Joined is { } joined) foreach (var (table, _, of) in joined) CutUnder(table, of, seen, found, made);
        else if (c.LinkedTo is { } linked) { if (t.Source is { } source) CutUnder(source, linked, seen, found, made); }
        // (A formula that hands the cell on as it is, `本文 ?? 内容`, `if(元 = "a", 内容, 本文)`: the text is the cell's
        // own, and is read whole where it is searched. A table of several logs says its `内容` so, and every search
        // of it was told it had not looked. DESIGN.md §11.138.)
        else if (c.Decl?.Formula is { } handed && HandsOn(handed.Root) is { } names)
            foreach (var name in names) { if (t.Find(name) is { } read) CutUnder(t, read, seen, found, made); }
        else if (c.Decl?.Formula is { } formula)
        {
            var (rest, _) = FirstLines(Quoted().Replace(formula.Text, "\"\""));
            rest = SearchesItself().Replace(rest, "\"\"");
            foreach (Match word in Word().Matches(rest))
                if (t.Find(word.Value) is { } read) CutUnder(t, read, seen, found, made: true);
        }
    }
}
