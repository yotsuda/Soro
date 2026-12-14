using System.Text.RegularExpressions;

namespace Soro;

/// <summary>
/// One change of a line of the book: <paramref name="Old"/>, written on the line of the finding (or so many lines
/// <paramref name="Below"/> it), becomes <paramref name="New"/>. Text, not a place: it is looked for on the line when the
/// fix is made, so a fix of a book typed on since is made only where the line still says what it said, never elsewhere.
/// An <paramref name="Old"/> of blanks alone is the line's indentation: the blanks at its start.
/// </summary>
public sealed record Edit(string Old, string New, int Below = 0);

/// <summary>A way to right a finding, by its title: what the editor's light bulb offers, and what the tools tell an AI.</summary>
public sealed record Fix(string Title, IReadOnlyList<Edit> Edits);

/// <summary>
/// The quick fixes of the findings (DESIGN.md §3.44): made where a finding is said when it knows the change (the
/// parentheses of `and` and `or`, a text written at the margin), and for a name that is not there, the names it lists
/// that are near it. <see cref="Locate"/> finds where a fix changes the book as it now stands.
/// </summary>
public static partial class QuickFixes
{
    /// <summary>A place of the book's text (line and characters from 0) and what is written there instead.</summary>
    public sealed record Place(int Line, int Start, int End, string Text);

    /// <summary>
    /// Where a fix of the finding on <paramref name="line"/> (from 1) changes the book's lines as they now stand. Null
    /// when one of its changes finds its text no more: the book was typed on since, and the fix is not offered.
    /// </summary>
    public static IReadOnlyList<Place>? Locate(IReadOnlyList<string> lines, int line, Fix fix)
    {
        var places = new List<Place>();
        foreach (var edit in fix.Edits)
        {
            int at = line - 1 + edit.Below;
            if (at < 0 || at >= lines.Count || edit.Old.Length == 0) return null;
            var text = lines[at].TrimEnd('\r');
            if (edit.Old.Trim().Length == 0)
            {
                if (!text.StartsWith(edit.Old, StringComparison.Ordinal)) return null;
                places.Add(new(at, 0, edit.Old.Length, edit.New));
                continue;
            }
            // (What the line says, not its comment after `//` nor a text in quotes: a name changed there is changed in
            // what is calculated alone.)
            int comment = Syntax.BookParser.IndexOutsideQuotes(text, "//") is >= 0 and var c ? c : text.Length;
            var found = Occurrences(text, edit.Old).Where(i => i + edit.Old.Length <= comment && !Quoted(text, i)).ToList();
            if (found.Count == 0) return null;
            places.AddRange(found.Select(i => new Place(at, i, i + edit.Old.Length, edit.New)));
        }
        return places;
    }

    /// <summary>
    /// Where a text is written on a line as a whole: a name is not found inside a longer one (`区間` in `区間名`), so a
    /// name changed is that name alone.
    /// </summary>
    static IEnumerable<int> Occurrences(string text, string old)
    {
        for (int i = text.IndexOf(old, StringComparison.Ordinal); i >= 0; i = text.IndexOf(old, i + 1, StringComparison.Ordinal))
        {
            int end = i + old.Length;
            if (Word(old[0]) && i > 0 && Word(text[i - 1])) continue;
            if (Word(old[^1]) && end < text.Length && Word(text[end])) continue;
            yield return i;
            i = end - 1;
        }
    }

    static bool Word(char c) => char.IsLetterOrDigit(c) || c == '_';

    // Whether a place of a line is inside a text in quotes: an odd number of quotes before it.
    static bool Quoted(string text, int at) => text.AsSpan(0, at).Count('"') % 2 == 1;

    /// <summary>A text indented under a line that takes it not: its lines moved to the margin.</summary>
    internal static Fix ToMargin(string written, int indent)
    {
        var blanks = new string(' ', indent);
        var lines = written.Split('\n');
        return new Fix("Write the text at the margin",
            [.. lines.Select((l, i) => (l.TrimEnd('\r'), i)).Where(p => p.Item1.StartsWith(blanks, StringComparison.Ordinal)).Select(p => new Edit(blanks, "", p.i))]);
    }

    // `unknown name 'x'`, `'t' has no column 'x'`, `no column of 't' has a name like 'x'`, `unknown function 'x'`: the name a
    // finding did not find (`f`: of a function).
    [GeneratedRegex(@"unknown (?:table|column|name) '(?<n>[^']+)'|has no column '(?<n>[^']+)'|has a name like '(?<n>[^']+)'|unknown function '(?<f>[^']+)'")]
    private static partial Regex Missing();

    // The names a finding lists beside it: `(columns: a, b)`, `(columns of 't': a, b; values: c; tables: d)`.
    [GeneratedRegex(@"(?:columns(?: of '[^']+')?|tables|values): (?<list>[^;)]*)")]
    private static partial Regex Listed();

    /// <summary>
    /// A finding of a name that is not there, written on its line: the names it lists that are near it, each a fix
    /// (`Change 'prise' to 'price'`), the nearest first. The finding as it is when it names none, or none is near.
    /// </summary>
    internal static Diagnostic WithNear(Diagnostic d, string? written)
    {
        if (d.Fixes.Count > 0 || written == null || Missing().Match(d.Message) is not { Success: true } m) return d;
        bool function = m.Groups["f"].Success;
        // (A function of another language is said what to write in its place, `power`: `a ^ b`; not `lower`.)
        if (function && !d.Message.Contains("(functions:", StringComparison.Ordinal)) return d;
        var name = function ? m.Groups["f"].Value : m.Groups["n"].Value;
        if (!Occurrences(written, name).Any()) return d;
        // (Of a function, the functions of a formula; else the names the finding lists.)
        var listed = function ? Workbook.FunctionNames
            : Listed().Matches(d.Message).SelectMany(l => l.Groups["list"].Value.Split(','));
        var near = listed
            .Select(n => n.Trim()).Where(n => n.Length > 0 && n != name).Distinct()
            .Select(n => (Name: n, Apart: Apart(name, n))).Where(p => p.Apart <= Allowed(name, p.Name))
            .OrderBy(p => p.Apart).ThenBy(p => p.Name, StringComparer.Ordinal).Take(3).ToList();
        if (near.Count == 0) return d;
        return d with { Fixes = [.. near.Select(p => new Fix($"Change '{name}' to '{p.Name}'", [new Edit(name, p.Name)]))] };
    }

    // How far apart two names may be and still be a slip of the other: a letter in three, one at least.
    static int Allowed(string a, string b) => Math.Max(1, Math.Min(a.Length, b.Length) / 3);

    /// <summary>
    /// How many letters set one name apart from the other, small and capital letters alike: one put in, left out, changed,
    /// or two side by side swapped (`amonut`, `amount`).
    /// </summary>
    internal static int Apart(string a, string b)
    {
        a = a.ToLowerInvariant();
        b = b.ToLowerInvariant();
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }
}
