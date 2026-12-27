using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// What the editor does to a book's text beside renaming (GridEditor.Rename, RenameName): where a name is said, and a
/// condition written out in several places made a subset of its table. DESIGN.md §11.484.
/// </summary>
public static class Refactor
{
    /// <summary>
    /// Every place the book says the name at a place of it: a column of a table (GridEditor.Mentions), or a name the
    /// book gives, a value, a mark, a named check, a table, a chart, a fit (as RenameName finds them). The place where it
    /// is declared among them. Each a line (from 0) and where the name stands on it. Empty: no such name there.
    /// </summary>
    /// <remarks>Of a statement written over several lines, on whichever of its lines the name stands, and asked from
    /// whichever (it is looked for in the book with each statement on one line: SeveralLines. DESIGN.md §11.503).</remarks>
    public static List<(int Line, int Start, int End)> Said(Workbook wb, string bookText, int line, int character)
    {
        if (SeveralLines.Of(bookText) is not { } several) return SaidIn(wb, bookText, line, character);
        var (at, from) = several.There(line, character);
        return [.. SaidIn(wb, several.Text, at, from).Select(m => several.Here(m.Line, m.Start, m.End)).OfType<(int, int, int)>()];
    }

    /// <summary>
    /// The name at a place of the book (Names.At), on a line a statement goes on over too: where it stands is said of
    /// the book as it is written.
    /// </summary>
    public static Names.Named? NameAt(Workbook wb, string bookText, int line, int character)
    {
        if (SeveralLines.Of(bookText) is not { } several) return Names.At(wb, bookText.Replace("\r\n", "\n").Split('\n'), line, character);
        var (at, from) = several.There(line, character);
        return Names.At(wb, several.Text.Split('\n'), at, from) is { } named && several.Here(named.Line, named.Start, named.End) is var (l, s, e)
            ? named with { Line = l, Start = s, End = e } : null;
    }

    static List<(int Line, int Start, int End)> SaidIn(Workbook wb, string bookText, int line, int character)
    {
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        if (Names.At(wb, lines, line, character) is not { } named) return [];
        if (named.Of is { } of)
            return wb.FindTable(of.Name) is { } table && table.Own.Find(named.Word) is { } column
                ? [.. GridEditor.Mentions(wb, bookText, table.Own, column).Select(m => (m.Line, m.Start, m.End))] : [];
        if (named.Place.File != null || GridEditor.SaidAt(wb, named.Word) is not { } at || wb.LineOf(at) != named.Place.Line) return [];
        return [.. GridEditor.NameSaid("", bookText, named.Word, named.Word).Select(e => (e.Line, e.Start, e.End))];
    }

    /// <summary>What <see cref="SubsetOf"/> would do: the edits, the subset's name, where the name stands on its own line (to be renamed there), and whether the name was made up.</summary>
    public sealed record Extraction(string Title, string Name, IReadOnlyList<LineEdit> Edits, int NameLine, int NameStart, bool MadeUp);

    /// <summary>
    /// The condition of an aggregate the place is in, `count(jobs where status = "failed")`, made a subset of its table,
    /// `subset failed where status = "failed"`, and said by that name wherever the book writes the same condition over
    /// the same table: `count(failed)`, `sum(jobs.seconds where failed)`. A subset that says the condition already is
    /// the one named (no line is added). Null: the place is in no such condition; the table is named by no name of this
    /// book (a subset, a table of a book it uses); the condition reads the row that asks (`this.`), which a subset has
    /// not. (The same condition written in three places and changed in two is the mistake this is for.)
    /// </summary>
    /// <remarks>Of a statement written over several lines too, the condition on whichever of its lines: looked for in the
    /// book with each statement on one line, and written where the letters stand (SeveralLines). A condition that goes
    /// over two lines itself is none of them. DESIGN.md §11.508.</remarks>
    public static Extraction? SubsetOf(Workbook wb, string bookPath, string bookText, int line, int character)
    {
        if (SeveralLines.Of(bookText) is not { } several) return SubsetIn(wb, bookPath, bookText, line, character);
        var (at, from) = several.There(line, character);
        if (SubsetIn(wb, bookPath, several.Text, at, from) is not { } made) return null;
        var back = several.Back(bookPath, new GridChange(true, "", [.. made.Edits]));
        if (!back.Ok || back.Cuts.Count > 0) return null;
        // (The line of the new subset: under the last line of the statement it is put after.)
        var added = made.Edits.FirstOrDefault(e => e.Text.StartsWith('\n'));
        int nameLine = added == null ? made.NameLine : back.Edits.First(e => e.Text == added.Text).Line + 1;
        return made with { Edits = [.. back.Edits], NameLine = nameLine };
    }

    static Extraction? SubsetIn(Workbook wb, string bookPath, string bookText, int line, int character)
    {
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        if (line < 0 || line >= lines.Length) return null;
        var all = Conditions(wb, lines);
        if (all.FirstOrDefault(c => c.Line == line && character >= c.Where && character <= c.End) is not { Table: not null } here) return null;
        var table = wb.Decl.Tables.First(t => t.Name == here.Table);
        int head = wb.LineOf(table.At) - 1;
        if (head < 0) return null;
        string said = Spaced(here.Text);
        var same = all.Where(c => c.Table == here.Table && Spaced(c.Text) == said).ToList();

        // A subset of the table that says it already; else a new one, under the table's last subset (or column, or key).
        var edits = new List<LineEdit>();
        var has = table.Cols.FirstOrDefault(c => c.Subset && c.Formula != null && Spaced(c.Formula.Text) == said);
        string name = has?.Name ?? "";
        bool madeUp = false;
        int nameLine = has != null ? wb.LineOf(has.At) - 1 : -1, nameStart = 0;
        if (has == null)
        {
            name = NameFor(wb, table, here.Text, out madeUp);
            int after = head;
            for (int i = head + 1; i < lines.Length && (lines[i].Length == 0 || char.IsWhiteSpace(lines[i][0])); i++)
            {
                string t = lines[i].TrimStart();
                // (Its texts and its rows come after its lines: not among them.)
                if (BookParser.IsText(lines[i]) || t.StartsWith("- ", StringComparison.Ordinal)) break;
                if (t.StartsWith("subset ", StringComparison.Ordinal)) after = i;
                else if (after == head || !lines[after].TrimStart().StartsWith("subset ", StringComparison.Ordinal))
                    if (Regex.IsMatch(t, @"^(?:hidden\s+)?col\s|^key\s")) after = i;
            }
            edits.Add(new LineEdit(bookPath, after, lines[after].Length, lines[after].Length, $"\n  subset {name} where {here.Text}"));
            // (Counted after the edits above it on the same line are made: the line under `after`.)
            nameLine = after + 1;
            nameStart = "  subset ".Length;
        }
        else nameStart = lines[nameLine].IndexOf(has.Name, StringComparison.Ordinal);
        foreach (var c in same)
            // (`count(jobs where …)` is `count(failed)`; where a column is named, `sum(jobs.seconds where …)`, the rows
            // are said by the condition: `sum(jobs.seconds where failed)`.)
            edits.Add(c.Whole ? new LineEdit(bookPath, c.Line, c.Head, c.End, name) : new LineEdit(bookPath, c.Line, c.Start, c.End, name));
        string where = same.Count == 1 ? "here" : $"in {same.Count} places";
        return new Extraction(has != null ? $"Say it by the subset '{name}' of '{table.Name}' ({where})" : $"Make it a subset of '{table.Name}': subset {name} where … ({where})", name, edits, nameLine, nameStart, madeUp);
    }

    // A name for a subset of a condition: of `status = "failed"`, the text it is held against, where that is a name and
    // free; else `subset1`, `subset2`, … (made up: the editor asks for a better one at once).
    static string NameFor(Workbook wb, TableDecl table, string condition, out bool madeUp)
    {
        bool Free(string name) => Lexer.IsName(name) && GridEditor.SaidAt(wb, name) == null && wb.Tables.All(t => t.Find(name) == null) && !BookParser.TableWords.Contains(name);
        madeUp = false;
        if (Regex.Match(condition, @"^\s*[\p{L}_][\p{L}\p{Nd}_]*\s*=\s*""([^""]+)""\s*$") is { Success: true } held && Free(held.Groups[1].Value)) return held.Groups[1].Value;
        madeUp = true;
        for (int n = 1; ; n++) if (Free("subset" + n)) return "subset" + n;
    }

    static string Spaced(string text) => Regex.Replace(text.Trim(), @"\s+", " ");

    // The words a condition ends before, outside every bracket: what follows a `where` in an aggregate.
    static readonly string[] Ends = ["sort", "after", "before", "during", "around", "by", "last", "same", "within", "top", "show", "at"];

    // Every condition of an aggregate the book writes over the rows of a table it names: `AGG(TABLE where CONDITION …)`,
    // `AGG(TABLE.COLUMN where CONDITION …)`. Each: its line (from 0), where its `where` stands, where the condition
    // starts and ends, where what stands before the `where` starts (Head), whether that is the table alone (Whole), the
    // table, the condition. In a formula (not in a comment, nor in quotes), and in the `{{ … }}` of a text.
    static List<(int Line, int Where, int Start, int End, int Head, bool Whole, string? Table, string Text)> Conditions(Workbook wb, string[] lines)
    {
        var found = new List<(int, int, int, int, int, bool, string?, string)>();
        var inText = BookParser.InText(lines);
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (!line.Contains(" where ", StringComparison.Ordinal)) continue;
            bool fenced = inText[i] && !BookParser.IsText(line);
            var parts = new List<(int From, int To)>();
            if (fenced)
                for (int open = line.IndexOf("{{", StringComparison.Ordinal); open >= 0; open = line.IndexOf("{{", open + 2, StringComparison.Ordinal))
                {
                    int close = line.IndexOf("}}", open + 2, StringComparison.Ordinal);
                    if (close < 0) break;
                    parts.Add((open + 2, close));
                }
            else
            {
                int comment = BookParser.IndexOutsideQuotes(line, "//");
                parts.Add((0, comment < 0 ? line.Length : comment));
            }
            foreach (var (from, to) in parts)
            {
                // (Which letters of the part are in quotes.)
                var quotedAt = new bool[to - from];
                char quoted = '\0';
                for (int k = from; k < to; k++) quotedAt[k - from] = Lexer.Step(ref quoted, line[k]);
                bool Bare(int k) => k >= from && k < to && !quotedAt[k - from];
                for (int k = from; k + 7 <= to; k++)
                {
                    if (!Bare(k) || string.CompareOrdinal(line, k, " where ", 0, 7) != 0) continue;
                    int at = k + 1;
                    // The bracket the `where` stands in, and what is written in it before the `where`.
                    int open = -1;
                    for (int b = k, depth = 0; b >= from; b--)
                    {
                        if (!Bare(b)) continue;
                        if (line[b] is ')' or ']') depth++;
                        else if (line[b] is '(' or '[') { if (depth == 0) { open = line[b] == '(' ? b : -1; break; } depth--; }
                    }
                    if (open < 0) continue;
                    var before = Regex.Match(line[(open + 1)..k], @"^(\s*)([\p{L}_][\p{L}\p{Nd}_]*)(\.[\p{L}_][\p{L}\p{Nd}_]*)?\s*$");
                    if (!before.Success || wb.Decl.Tables.All(t => t.Name != before.Groups[2].Value)) continue;
                    // (An aggregate: a name before the bracket.)
                    if (open == 0 || !(char.IsLetterOrDigit(line[open - 1]) || line[open - 1] == '_')) continue;
                    int start = k + 7;
                    while (start < to && line[start] == ' ') start++;
                    int end = start;
                    for (int depth = 0; end < to; end++)
                    {
                        if (!Bare(end)) continue;
                        char ch = line[end];
                        if (ch is '(' or '[') depth++;
                        else if (ch is ')' or ']') { if (depth == 0) break; depth--; }
                        else if (depth == 0 && ch == ',') break;
                        else if (depth == 0 && ch == ' ' && Ends.Any(w => end + 1 + w.Length <= to && string.CompareOrdinal(line, end + 1, w, 0, w.Length) == 0
                            && (end + 1 + w.Length == to || !(char.IsLetterOrDigit(line[end + 1 + w.Length]) || line[end + 1 + w.Length] == '_')))) break;
                    }
                    while (end > start && line[end - 1] == ' ') end--;
                    string text = line[start..end];
                    // (Nothing, a subset's name already, or what reads the row that asks: none to make a subset of.)
                    if (text.Length == 0 || Regex.IsMatch(text, @"^[\p{L}_][\p{L}\p{Nd}_]*$") || Regex.IsMatch(text, @"(?<![\p{L}\p{Nd}_])this\.")) continue;
                    found.Add((i, at, start, end, open + 1 + before.Groups[1].Length, !before.Groups[3].Success, before.Groups[2].Value, text));
                }
            }
        }
        return found;
    }
}
