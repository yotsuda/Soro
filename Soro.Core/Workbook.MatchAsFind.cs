using System.Text;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// A `match` whose regular expression is words written, one part taken, and words written after it: what `find` says
// without a regular expression, as a `format` is written. `match(内容, "FileRepository\\([^\\]+)\\")` read back as
// hard to follow, where `find(内容, "FileRepository\{ドライバ}\")` would have done (Soro-Lab r76, DESIGN.md §11.327).
// Said only where the two take the same part: the part read up to the very sign written after it (`([^\\]+)\\`), or
// as little as reaches the words after it (`(.+?) with`). Nothing else of a regular expression: a class, a count, an
// anchor, a second group, is what `find` does not say, and that `match` is left as it is. SR293.
public sealed partial class Workbook
{
    static readonly Regex MatchCall = new(@"\bmatch\(\s*(?<of>[^,()""]+(?:\([^()""]*\))?)\s*,\s*""(?<rx>(?:[^""]|"""")*)""\s*\)", RegexOptions.CultureInvariant);

    void SayMatchesAsFinds()
    {
        int told = 0;
        void Look(Formula? f, Statement at, string? named)
        {
            if (f == null || told >= 6 || !f.Text.Contains("match(", StringComparison.Ordinal)) return;
            foreach (Match call in MatchCall.Matches(f.Text))
            {
                // (The column's own name, where the formula is the match alone; NAME where it is part of more.)
                string name = named != null && f.Text.Trim() == call.Value ? named : "NAME";
                if (AsFind(call.Groups["rx"].Value, name) is not { } format) continue;
                string of = call.Groups["of"].Value.Trim();
                lock (_said) _said.Add((at, 0, new Diagnostic("SR293", Severity.Info,
                    $"`{call.Value}` takes what stands between words written: `find({of}, \"{format}\")` says it as a `format` is written, with no regular expression and nothing to escape", 0)));
                if (++told >= 6) return;
            }
        }
        foreach (var v in Decl.Values) Look(v.Formula, v.At, v.Name);
        foreach (var c in Decl.Checks) Look(c.Formula, c.At, null);
        foreach (var d in Decl.Tables)
        {
            foreach (var c in d.Cols.Where(c => c.For == null && c.ByPart == null)) Look(c.Formula, c.At, c.Name);
            foreach (var c in d.Checks) Look(c.Formula, c.At, null);
        }
    }

    /// <summary>The format of `find` that takes what this regular expression's one group takes, or null where it is
    /// more than words, one part, and words: see SayMatchesAsFinds.</summary>
    internal static string? AsFind(string rx, string name)
    {
        var sb = new StringBuilder();
        int i = 0, before = 0;
        bool taken = false;
        char? until = null;      // the sign the part is read up to, which must be written right after it
        bool lazy = false;       // `(.+?)`: words must follow
        bool Literal(char c)
        {
            if (c is '{' or '}') return false;
            if (until is { } u) { if (c != u) return false; until = null; }
            lazy = false;
            sb.Append(c);
            return true;
        }
        while (i < rx.Length)
        {
            char c = rx[i];
            if (c == '\\')
            {
                if (i + 1 >= rx.Length || char.IsLetterOrDigit(rx[i + 1]) || !Literal(rx[i + 1])) return null;
                i += 2;
                continue;
            }
            if (c == '(')
            {
                if (taken || sb.Length == 0) return null;
                before = sb.Length;
                var rest = rx[i..];
                if (rest.StartsWith("(.+?)", StringComparison.Ordinal) || rest.StartsWith("(.*?)", StringComparison.Ordinal)) { lazy = true; i += 5; }
                else if (Regex.Match(rest, @"^\(\[\^(?<x>\\[^A-Za-z0-9]|[^\\\]^-])\][+*]\)") is { Success: true } m)
                {
                    string x = m.Groups["x"].Value;
                    until = x[^1];
                    i += m.Length;
                }
                else return null;
                sb.Append('{').Append(name).Append('}');
                taken = true;
                continue;
            }
            if (".*+?[](){}|^$".Contains(c)) return null;
            if (!Literal(c)) return null;
            i++;
        }
        // (Words after the part: `{x}` at the end reads to the end of the line, which neither form says.)
        return taken && until == null && !lazy && sb.Length > before + name.Length + 2 ? sb.ToString() : null;
    }
}
