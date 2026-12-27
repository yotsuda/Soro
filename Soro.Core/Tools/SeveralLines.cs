using Soro.Syntax;

namespace Soro;

/// <summary>
/// A book's text with each statement on one line, and the way back. A statement may be written over several lines (a
/// bracket open at the end of a line: DESIGN.md §11.493), and what changes a book from its preview (GridEditor) finds
/// a statement on its line and writes there: the end of the line is the end of the statement, the line taken out is the
/// statement taken out. So it is given this text, in which that is so: a statement written over several lines stands
/// whole on its first, as it is read, and each line it had after that holds a comment alone, so that every line of the
/// book is where the book calculated has it. A change made of this text is then said of the book as it is written
/// (<see cref="Back"/>): what changes letters of one line of a statement changes them where they stand, and the
/// statement stays on its lines with their comments; an edit that reaches over lines of it writes those lines anew
/// (the comments among them go with them); a line put after the statement is put after its last line, and the
/// statement taken out is taken out with all its lines. DESIGN.md §11.503.
/// </summary>
public sealed class SeveralLines
{
    readonly string[] _lines, _flat;
    readonly List<(int First, int Last, string Whole, List<BookParser.Part> Parts, bool Closed)> _several;

    /// <summary>The book with each statement on one line (the lines are as many as the book's, and each statement begins where it did).</summary>
    public string Text { get; }

    SeveralLines(string[] lines, List<(int First, int Last, string Whole, List<BookParser.Part> Parts, bool Closed)> several)
    {
        (_lines, _several) = (lines, several);
        var flat = (string[])lines.Clone();
        // (A statement whose bracket is never closed is left as it is written: it is wrong, and what would change a part
        // of it is refused.)
        foreach (var (first, last, whole, _, closed) in several)
        {
            if (!closed) continue;
            flat[first] = whole;
            for (int k = first + 1; k <= last; k++) flat[k] = lines[k][..(lines[k].Length - lines[k].TrimStart().Length)] + "//";
        }
        (_flat, Text) = (flat, string.Join("\n", flat));
    }

    /// <summary>Of a book's text; null when each of its statements is on one line already.</summary>
    public static SeveralLines? Of(string bookText)
    {
        var lines = bookText.Replace("\r\n", "\n").Split('\n');
        var several = BookParser.Several(lines);
        return several.Count == 0 ? null : new SeveralLines(lines, several);
    }

    /// <summary>
    /// The lines of the book from one to before another, each statement of them on one line and the lines it went on
    /// over left out: for what writes a whole block anew by its statements (a pivot's, PivotEditor), where a statement
    /// found by its first line alone was half of one.
    /// </summary>
    public List<string> Joined(int from, int to)
    {
        var joined = new List<string>();
        for (int k = from; k < to; k++)
            if (!_several.Any(s => s.Closed && k > s.First && k <= s.Last)) joined.Add(_flat[k]);
        return joined;
    }

    /// <summary>A place of the book as it is written, in <see cref="Text"/>: of a line a statement goes on over, where that letter stands on the statement's one line.</summary>
    public (int Line, int Character) There(int line, int character)
    {
        foreach (var (first, last, _, parts, closed) in _several)
        {
            if (!closed || line < first || line > last) continue;
            // (In a comment, or on a line of comment alone: a line of this text that holds a comment alone, where no name is.)
            return parts.FirstOrDefault(p => p.Line == line) is { } p && character >= p.Start && character <= p.Start + p.Length
                ? (first, p.At + character - p.Start) : (first + 1, 0);
        }
        return (line, character);
    }

    /// <summary>Letters of a line of <see cref="Text"/>, in the book as it is written; null: they are not on one line of it.</summary>
    public (int Line, int Start, int End)? Here(int line, int start, int end)
    {
        foreach (var (first, last, _, parts, closed) in _several)
        {
            if (!closed || line < first || line > last) continue;
            return line == first && parts.FirstOrDefault(p => p.At <= start && end <= p.At + p.Length) is { } p ? (p.Line, p.Start + start - p.At, p.Start + end - p.At) : null;
        }
        return (line, start, end);
    }

    /// <summary>
    /// A change made of <see cref="Text"/>, as a change of the book as it is written (the same change, when it is of no
    /// statement written over several lines; of other files, as it is).
    /// </summary>
    public GridChange Back(string bookPath, GridChange change)
    {
        if (!change.Ok) return change;
        bool Ours(string file) => file == bookPath || file.Length > 0 && bookPath.Length > 0 && string.Equals(Path.GetFullPath(file), Path.GetFullPath(bookPath), Workbook.PathComparison);
        var edits = change.Edits.ToList();
        var cuts = change.Cuts.ToList();
        foreach (var (first, last, whole, parts, closed) in _several)
        {
            string Refused() => $"Line {first + 1} of the book is written over {last - first + 1} lines" + (closed ? $" (its bracket is closed on line {last + 1})" : " (its bracket is not closed)") + ", and this would change a part of it: change it in the book itself.";
            var here = edits.Where(e => Ours(e.File) && e.Line >= first && e.Line <= last).ToList();
            // (Lines taken out: the statement with all its lines, or none of them.)
            bool gone = false;
            for (int c = 0; c < cuts.Count; c++)
            {
                var cut = cuts[c];
                if (!Ours(cut.File) || cut.First > last || cut.Last < first) continue;
                if (!closed && !(cut.First <= first && cut.Last >= last)) return GridChange.Refuse(Refused());
                if (cut.First <= first) { cuts[c] = cut with { Last = Math.Max(cut.Last, last) }; gone = true; }
                else if (cut.Last <= last) return GridChange.Refuse(Refused());
                else cuts[c] = cut with { First = last + 1 };
            }
            if (here.Count == 0) continue;
            // A line put before the statement stays before it; one put after it (the end of the statement's line, or of
            // a line that was one of its own) is put after its last line, behind the comment there.
            bool Before(LineEdit e) => e.Line == first && e.Start == 0 && e.End == 0 && e.Text.EndsWith('\n');
            bool After(LineEdit e) => e.Start == e.End && e.Text.StartsWith('\n') && e.Start >= _flat[e.Line].Length;
            if (!closed)
            {
                if (here.Any(e => !Before(e))) return GridChange.Refuse(Refused());
                continue;
            }
            var before = here.Where(Before).ToList();
            var after = here.Where(e => !Before(e) && After(e)).ToList();
            var inner = here.Except(before).Except(after).ToList();
            if (gone && inner.Count + after.Count > 0 || inner.Any(e => e.Line > first)) return GridChange.Refuse(Refused());
            if (gone) continue;
            edits.RemoveAll(here.Contains);
            int end = _lines[last].Length;
            BookParser.Part? In(LineEdit e) => parts.FirstOrDefault(p => p.At <= e.Start && e.End <= p.At + p.Length);
            if (inner.All(e => In(e) != null))
            {
                // (Each where its letters stand.)
                edits.AddRange(before);
                edits.AddRange(inner.Select(e => In(e) is var p ? e with { Line = p!.Line, Start = p.Start + e.Start - p.At, End = p.Start + e.End - p.At } : e));
                edits.AddRange(after.Select(e => e with { Line = last, Start = end, End = end }));
                continue;
            }
            // An edit over more than one of its lines: the statement's lines written anew, with every edit of it made.
            var starts = new int[last - first + 1];
            for (int k = first + 1; k <= last; k++) starts[k - first] = starts[k - first - 1] + _lines[k - 1].Length + 1;
            var written = new System.Text.StringBuilder(string.Join("\n", _lines[first..(last + 1)]));
            // (Where a place of the statement on one line is in its lines: where what is written over begins, of the
            // first line that has a letter after it; where it ends, of the last that has one before it. So what begins
            // or ends between two lines leaves the break between them, and the comment before it, as they are.)
            int Place(BookParser.Part p, int at) => starts[p.Line - first] + p.Start + Math.Clamp(at - p.At, 0, p.Length);
            int From(int at) => Place(parts.FirstOrDefault(p => at < p.At + p.Length) ?? parts[^1], at);
            int To(int at) => Place(parts.LastOrDefault(p => at > p.At) ?? parts[0], at);
            foreach (var e in inner.OrderByDescending(e => e.Start).ThenByDescending(e => e.End))
            {
                int from = From(e.Start), to = Math.Max(from, To(e.End));
                written.Remove(from, to - from).Insert(from, e.Text);
            }
            written.Insert(0, string.Concat(before.Select(e => e.Text))).Append(string.Concat(after.Select(e => e.Text)));
            edits.Add(new LineEdit(here[0].File, first, 0, _lines[first].Length, written.ToString()));
            cuts.Add(new LineCut(here[0].File, first + 1, last));
        }
        return change with { Edits = edits, Cuts = cuts };
    }
}
