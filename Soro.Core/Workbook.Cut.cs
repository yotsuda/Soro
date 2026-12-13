using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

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
            Made<object?>(new LeafKey("cut", t.Key!), new Green(t.Decl.At), () =>
            {
                // (The first row is named by its file, by its path when another table reads a file of that name.)
                foreach (var files in Tables.Where(other => other.FilesRead.Count > 0)) Note(files.Rows);
                if (CutOf(t.Own) is ({ } column, var rows and > 0, var first))
                    Say(new Diagnostic("SR255", Severity.Info, $"'{column.Name}' is cut in {(rows == 1 ? "1 row" : $"{rows:#,0} rows")} of '{t.Name}' ({(rows == 1 ? "" : "the first ")}at {PlaceName(t.Own, first)}): a row keeps {PatternRows.MostCarried} characters of the lines under it, and `has` or `match` does not find what stands past them. A row whole, as the file has it: {t.Name} at {PlaceName(t.Own, first)}", 0, t.Name, column.Name), t.Decl.At);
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

    static bool IsCut(string text) => text.Contains(PatternRows.CutMark, StringComparison.Ordinal);

    // What a question looks through: the column before `has` or `ends` (`内容 has "x"`, `firstLine(内容) has "x"`), and the one
    // in a function that reads a text to its end.
    [GeneratedRegex(@"(?<name>[\p{L}_][\p{L}\p{Nd}_]*)\s*\)*\s+(?:has|ends)\b|\b(?:match|exception|body|len|right)\s*\(\s*(?:[A-Za-z]+\s*\(\s*)*(?:[\p{L}_][\p{L}\p{Nd}_]*\.)?(?<name>[\p{L}_][\p{L}\p{Nd}_]*)")]
    private static partial Regex LooksThrough();

    // A column looked through in its first line alone: `firstLine(内容) has "x"`, `firstLine(robot.内容) ends "x"`.
    [GeneratedRegex(@"\bfirstLine\s*\(\s*(?:[\p{L}_][\p{L}\p{Nd}_]*\.)?(?<name>[\p{L}_][\p{L}\p{Nd}_]*)\s*\)\s+(?:has|ends)\b")]
    private static partial Regex InFirstLine();

    [GeneratedRegex("\"[^\"]*\"")]
    private static partial Regex Quoted();

    [GeneratedRegex(@"[\p{L}_][\p{L}\p{Nd}_]*")]
    private static partial Regex Word();

    // Said before the answer to a question that looks through a column with cells that were cut: how many, and how to read
    // one whole. Null when it looks through none.
    string? CutIn(string question)
    {
        var bare = Quoted().Replace(question, "\"\"");
        // What is looked through: by the question itself, and by the formula of a column it reads (`robot show count() by
        // 当`, 当 a column `if(内容 has "x", …)` of the book or of the question: every row said "no", of a text the file
        // holds past the cut, and nothing was said. DESIGN.md §11.127).
        var through = new List<TableData>();
        var inFirst = new List<TableData>();
        var seenWhole = new HashSet<Column>();
        var seenFirst = new HashSet<Column>();
        var followed = new HashSet<Column>();
        void Looked(TableData t, string text)
        {
            // (A column looked through in its first line alone, `firstLine(内容) has "x"`: what is cut is of the lines under a
            // row, and its first line is all there but where that one line is itself longer than a row keeps. Said of every
            // row that was cut, the note stood before each answer and was read past where it counted. DESIGN.md §11.126.)
            var whole = LooksThrough().Matches(InFirstLine().Replace(text, "")).Select(m => m.Groups["name"].Value).ToHashSet();
            foreach (var name in whole)
                if (t.Find(name) is { } column) CutUnder(t, column, seenWhole, through);
            foreach (var name in InFirstLine().Matches(text).Select(m => m.Groups["name"].Value).Where(n => !whole.Contains(n)))
                if (t.Find(name) is { } column) CutUnder(t, column, seenFirst, inFirst);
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
        foreach (var t in Word().Matches(bare).Select(m => FindTable(m.Value)).OfType<TableData>().Distinct().ToList()) Looked(t, bare);
        if (through.Count == 0 && inFirst.Count == 0) return null;
        var said = new List<string>();
        foreach (var t in through)
            if (CutOf(t) is ({ } column, var rows and > 0, var first))
                said.Add($"{(rows == 1 ? "1 row" : $"{rows:#,0} rows")} of {t.Name} ({t.Name} at {PlaceName(t, first)} gives {(rows == 1 ? "it" : "the first")} whole)");
        foreach (var t in inFirst.Except(through))
        {
            if (CutOf(t) is not ({ } column, > 0, _)) continue;
            int rows = 0, first = -1;
            AllCellsOf(t, column);
            for (int r = 0; r < t.RowCount; r++)
                if (GetCell(t, r, column) is TextValue { S: var text } && IsCut(text) && IsCut(FirstLine(text)) && rows++ == 0) first = r;
            if (rows > 0) said.Add($"{(rows == 1 ? "1 row" : $"{rows:#,0} rows")} of {t.Name} whose first line is itself cut ({t.Name} at {PlaceName(t, first)} gives {(rows == 1 ? "it" : "the first")} whole)");
        }
        return said.Count == 0 ? null
            : $"(Not looked through: what stands past the {PatternRows.MostCarried} characters a row keeps of the lines under it, in {string.Join(", ", said)}.)";
    }

    // The tables read by a pattern whose cells with the lines under a row a column is made of: itself such a column, one
    // taken from a source, or a formula over one.
    void CutUnder(TableData t, Column c, HashSet<Column> seen, List<TableData> found)
    {
        if (!seen.Add(c)) return;
        if (c.Raw != null) { if (CutOf(t) is var (column, _, _) && ReferenceEquals(column, c) && !found.Contains(t)) found.Add(t); }
        else if (c.Joined is { } joined) foreach (var (table, _, of) in joined) CutUnder(table, of, seen, found);
        else if (c.LinkedTo is { } linked) { if (t.Source is { } source) CutUnder(source, linked, seen, found); }
        else if (c.Decl?.Formula is { } formula)
            foreach (Match word in Word().Matches(Quoted().Replace(formula.Text, "\"\"")))
                if (t.Find(word.Value) is { } read) CutUnder(t, read, seen, found);
    }
}
