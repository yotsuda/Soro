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

    /// <summary>The kinds of lines in the first <paramref name="most"/> lines, the most first; and how many lines were read, and how many there were with a secret in them.</summary>
    public static (List<Shape> Shapes, int Read, bool Whole, List<(string Kind, int Count, int FirstLine)> Secrets) Of(string path, int most = 200_000)
    {
        var counts = new Dictionary<string, (int Count, int First, string Example)>();
        var secrets = new Dictionary<string, (int Count, int First)>();
        int n = 0;
        bool whole = true;
        foreach (var line in PatternRows.AllLines(path))
        {
            if (n == most) { whole = false; break; }
            n++;
            if (line.Trim().Length == 0) continue;
            var key = KeyOf(line);
            counts[key] = counts.TryGetValue(key, out var c) ? (c.Count + 1, c.First, c.Example) : (1, n, line.Length > 120 ? line[..120] + "…" : line);
            if (Workbook.SecretIn(line) is { } kind) secrets[kind] = secrets.TryGetValue(kind, out var s) ? (s.Count + 1, s.First) : (1, n);
        }
        var shapes = counts.OrderByDescending(kv => kv.Value.Count).Select(kv => new Shape(kv.Key, kv.Value.Count, kv.Value.First, Workbook.WithoutSecrets(kv.Value.Example))).ToList();
        return (shapes, n, whole, [.. secrets.Select(kv => (kv.Key, kv.Value.Count, kv.Value.First))]);
    }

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
        var (shapes, read, whole, secrets) = Of(path);
        if (shapes.Count == 0) return;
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
        foreach (var (kind, count, first) in secrets)
            sb.AppendLine($"  ! {count:#,0} lines seem to hold {kind} (the first: line {first}): keep them out of what is shown with `mask secrets` under the table, and tell the user");
    }
}
