using System.Text;
using System.Text.RegularExpressions;

namespace Soro;

/// <summary>
/// The kinds of lines a log written as text has, by their start: digits made 9 (`10:00:01.120 #12 GET` is
/// `9:9:9.9 #9 GET`), the first three words, a line that starts with a space as such. A log of requests and answers has
/// a few kinds of lines with a time and many without (the bodies of the answers): which they are, how many of each,
/// and a `lines` that keeps those with a time.
/// </summary>
public static class LogShapes
{
    public sealed record Shape(string Key, int Count, int FirstLine, string Example);

    static readonly Regex Digits = new(@"\d+", RegexOptions.CultureInvariant);
    static readonly Regex Time = new(@"^\[?(?:\d{4}-\d{2}-\d{2}[ T])?\d{2}:\d{2}:\d{2}", RegexOptions.CultureInvariant);

    public static string KeyOf(string line)
    {
        if (line.Length == 0) return "";
        var lead = line.Length > 0 && char.IsWhiteSpace(line[0]) ? "␣" : "";
        var body = line.TrimStart();
        if (body.Length > 0 && body[0] is '{' or '<' or '[' && !Time.IsMatch(body)) return lead + body[0] + "…";
        var words = body.Split(' ', 4, StringSplitOptions.RemoveEmptyEntries).Take(3).Select(w => Digits.Replace(w.Length > 24 ? w[..24] : w, "9"));
        return lead + string.Join(' ', words);
    }

    /// <summary>
    /// A line with a time that ends in an opening bracket alone, `… [Error] {`: what it says goes on in the lines under
    /// it (JSON written over several lines), and the first line of its row says `{`.
    /// </summary>
    static readonly Regex OpensAlone = new(@"[^\s{\[][\s:=>]*[\{\[]\s*$", RegexOptions.CultureInvariant);

    /// <summary>
    /// The kinds of lines in the first <paramref name="most"/> lines, the most first; and how many lines were read, how
    /// many there were with a secret in them, and how many of those with a time end in an opening bracket alone.
    /// </summary>
    public static (List<Shape> Shapes, int Read, bool Whole, List<(string Kind, int Count, int FirstLine)> Secrets, List<(char Space, int Count, int FirstLine, string Example)> Spaces, (int Count, int Timed, int FirstLine, char Bracket) Opened, (List<Shape> Keys, int Lines, int Of) Keyed) Of(string path, int most = 200_000)
    {
        var counts = new Dictionary<string, (int Count, int First, string Example)>();
        var keys = new Dictionary<string, (int Count, int First, string Example, int Last)>();
        int keyed = 0, filled = 0;
        var secrets = new Dictionary<string, (int Count, int First)>();
        var spaces = new Dictionary<char, (int Count, int First, string Example)>();
        int n = 0, timed = 0, opened = 0, openedFirst = 0;
        char bracket = '{';
        bool whole = true;
        foreach (var line in PatternRows.AllLines(path))
        {
            if (n == most) { whole = false; break; }
            n++;
            if (line.Trim().Length == 0) continue;
            filled++;
            if (line.Contains('='))
            {
                bool any = false;
                foreach (Match m in KeyValue.Matches(line))
                {
                    string k = m.Groups[1].Value;
                    if (!keys.TryGetValue(k, out var held))
                    {
                        if (keys.Count >= MostKeys) continue;
                        keys[k] = (1, n, ValueAt(line, m.Index), n);
                    }
                    // (Once a line: a key written twice on it is one line that holds it.)
                    else if (held.Last != n) keys[k] = (held.Count + 1, held.First, held.Example, n);
                    any = true;
                }
                if (any) keyed++;
            }
            var key = KeyOf(line);
            counts[key] = counts.TryGetValue(key, out var c) ? (c.Count + 1, c.First, c.Example) : (1, n, line.Length > 120 ? line[..120] + "…" : line);
            if (Workbook.SecretIn(line) is { } kind) secrets[kind] = secrets.TryGetValue(kind, out var s) ? (s.Count + 1, s.First) : (1, n);
            if (AnySpace.First(line) is >= 0 and var at) spaces[line[at]] = spaces.TryGetValue(line[at], out var sp) ? (sp.Count + 1, sp.First, sp.Example) : (1, n, SpaceShown(line, at));
            if (Time.IsMatch(line))
            {
                timed++;
                if (OpensAlone.IsMatch(line)) { if (opened++ == 0) (openedFirst, bracket) = (n, line.TrimEnd()[^1]); }
            }
        }
        var shapes = counts.OrderByDescending(kv => kv.Value.Count).Select(kv => new Shape(kv.Key, kv.Value.Count, kv.Value.First, Workbook.WithoutSecrets(kv.Value.Example))).ToList();
        var named = keys.OrderByDescending(kv => kv.Value.Count).ThenBy(kv => kv.Value.First).Select(kv => new Shape(kv.Key, kv.Value.Count, kv.Value.First, Workbook.WithoutSecrets(kv.Value.Example))).ToList();
        return (shapes, n, whole, [.. secrets.Select(kv => (kv.Key, kv.Value.Count, kv.Value.First))], [.. spaces.Select(kv => (kv.Key, kv.Value.Count, kv.Value.First, kv.Value.Example))], (opened, timed, openedFirst, bracket), (named, keyed, filled));
    }

    // What a line says as KEY=value: the key, a name with nothing of a path, an address or another key before it.
    // (Lines of one kind by their start, `ts=… level=info event=job.accepted`, 14,602 of them, of which 228 said
    // `reprint_of=J…` at their end: no first line showed the key, the kinds of lines were one, and the reader wrote
    // that the log names no job a reprint is of. Soro-Lab kits/cases, 2026-12-26.)
    static readonly Regex KeyValue = new(@"(?<![\w.=&?/:\-])([A-Za-z_][\w.\-]{0,39})=(?=[^\s=])", RegexOptions.CultureInvariant);
    const int MostKeys = 400;

    // The key and what it holds, as the line writes it: to the next blank, or to the quote that closes it; 48 letters.
    static string ValueAt(string line, int at)
    {
        int eq = line.IndexOf('=', at), to = eq + 1;
        if (line[to] == '"') { to = line.IndexOf('"', to + 1); to = to < 0 ? line.Length : to + 1; }
        else while (to < line.Length && !char.IsWhiteSpace(line[to])) to++;
        return to - at > 48 ? line[at..(at + 48)] + "…" : line[at..to];
    }

    /// <summary>
    /// The words about a space of another kind in a text, the space written as its number: `Cubase16[U+00A0]with`.
    /// (In what is shown it looks like a space; here it is said where it stands.)
    /// </summary>
    public static string SpaceShown(string text, int at)
    {
        int from = at, to = at + 1;
        for (int words = 0; from > 0 && at - from < 24; from--) if (char.IsWhiteSpace(text[from - 1]) && ++words == 2) break;
        for (int words = 0; to < text.Length && to - at < 24; to++) if (char.IsWhiteSpace(text[to]) && ++words == 2) break;
        return Workbook.WithoutSecrets(text[from..at] + $"[U+{(int)text[at]:X4}]" + text[(at + 1)..to]);
    }

    /// <summary>What is said of the spaces of another kind a file holds: how many lines (or cells), where first, and what finds them.</summary>
    public static string SpacesSaid(char space, int count, string what, string first, string example) =>
        $"  ! {count:#,0} {what} {(count == 1 ? "holds" : "hold")} {AnySpace.Name(space)} where a space would stand, which looks like a space in what is shown (the first: {first}, `{example}`). A space written in `has`, `starts`, `leftOf`, `rightOf`, a `format` or a pattern finds it; `=` and `in` compare a text as it is written, and a space is not equal to it";

    /// <summary>A `lines` pattern that keeps the lines that start with a time, when there are lines that do not: null when every line does, or none.</summary>
    public static string? LinesWithTime(List<Shape> shapes)
    {
        int timed = shapes.Where(s => Time.IsMatch(s.Example)).Sum(s => s.Count), all = shapes.Sum(s => s.Count);
        if (timed == 0 || timed == all) return null;
        var first = shapes.First(s => Time.IsMatch(s.Example)).Example;
        var stamp = Time.Match(first).Value;
        return "^" + Regex.Replace(Regex.Escape(stamp), @"\d+", m => $@"\d{{{m.Length}}}");
    }

    /// <summary>The kinds of lines, set out for the reader: the most first, each with how many and an example.</summary>
    public static void Describe(StringBuilder sb, string path)
    {
        var (shapes, read, whole, secrets, spaces, opened, keyed) = Of(path);
        if (shapes.Count == 0) return;
        // (Before the kinds of lines: of lines written KEY=value the kinds tell their first three words, and the keys
        // what a line may say. Where one line in five or more holds one; a key of few lines is the one worth seeing.)
        if (keyed.Keys.Count > 0 && keyed.Lines * 5 >= keyed.Of)
        {
            sb.AppendLine();
            sb.AppendLine($"Keys written KEY=value ({keyed.Lines:#,0} of {(whole ? "all" : "the first")} {read:#,0} lines hold one; how many lines hold each, the fewest last). A column of one: `find message \"KEY={{NAME}}\"` under the table, empty on a line without it:");
            int wide = Math.Min(24, keyed.Keys.Take(30).Max(k => k.Key.Length));
            foreach (var k in keyed.Keys.Take(30)) sb.AppendLine($"  {k.Count,9:#,0}  {k.Key.PadRight(wide)}  line {k.FirstLine}: {k.Example}");
            if (keyed.Keys.Count > 30)
                sb.AppendLine($"  … {keyed.Keys.Count - 30} more keys: {string.Join(", ", keyed.Keys.Skip(30).Take(40).Select(k => $"{k.Key} ×{k.Count:#,0}"))}{(keyed.Keys.Count > 70 ? ", …" : "")}");
        }
        sb.AppendLine();
        sb.AppendLine($"Kinds of lines ({(whole ? "all" : "the first")} {read:#,0} lines, by how they start; digits shown as 9):");
        foreach (var s in shapes.Take(12)) sb.AppendLine($"  {s.Count,9:#,0}  {s.Key,-28}  line {s.FirstLine}: {s.Example}");
        if (shapes.Count > 12) sb.AppendLine($"  … {shapes.Count - 12} more kinds ({shapes.Skip(12).Sum(s => s.Count):#,0} lines)");
        if (LinesWithTime(shapes) is { } lines)
        {
            int timed = shapes.Where(s => Time.IsMatch(s.Example)).Sum(s => s.Count);
            // (A choice, not the start: the others are mostly a stack trace or the message under its time, which go on the row
            // above as they are, and `lines` would leave them out. DESIGN.md §11.102.)
            sb.AppendLine($"  {timed:#,0} of {shapes.Sum(s => s.Count):#,0} lines start with a time; the others go on the row above them (a stack trace, a message under its time). Only when they are no part of a row (the bodies of answers between requests): lines \"{lines}\" reads the lines with a time alone");
        }
        // (86 errors of a log were one group, `{`, by `shape(firstLine(内容))`: the line with the time ended in the
        // bracket, the JSON under it. Said here, before the first question is asked so. Soro-Lab F0008.)
        if (opened.Count > 0)
            sb.AppendLine($"  {opened.Count:#,0} of {opened.Timed:#,0} lines with a time end in `{opened.Bracket}` alone (the first: line {opened.FirstLine}): what they say is in the lines under them (JSON over several lines), which are of their row. Of those rows firstLine(message) is `{opened.Bracket}`, and shape(firstLine(message)) one group: read what is under it, match(message, \"message\\x22: *\\x22([^\\x22]*)\") (`\\x22` is a quotation mark) or message has \"…\"");
        foreach (var (kind, count, first) in secrets)
            sb.AppendLine($"  ! {count:#,0} lines seem to hold {kind} (the first: line {first}): keep them out of what is shown with `mask secrets` under the table, and tell the user");
        // (A no-break space between two words of a log looked like a space, and no search by a space found it: §11.166.)
        foreach (var (space, count, first, example) in spaces.OrderByDescending(s => s.Count))
            sb.AppendLine(SpacesSaid(space, count, count == 1 ? "line" : "lines", $"line {first}", example));
    }
}
