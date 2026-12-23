using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    // What is left of some rows once their kinds are taken out by name, and one more kind with no name: `subset 残り where
    // 警告以上 and not (BITS検査 or コピー失敗) and コード != 0x8020006F`. `check count(残り) = 0` then holds, and the sentence
    // beside it, "each is one of the kinds below", is not borne out for the rows that last part takes away: they are in no
    // kind, and nothing counts them. Told where two kinds or more are out by their names, so that it is such a leaving out,
    // with the subset to write. An `and` that only says which rows are meant (`重さ >= "Warn"`, `時刻 > …`, `版 is not
    // empty`) is none. Soro-Lab r109, DESIGN.md §11.403. SR315.
    void SayKindsUnnamed()
    {
        int told = 0;
        foreach (var d in Decl.Tables)
        {
            foreach (var left in d.Cols.Where(c => c.Subset && c.Formula != null))
            {
                var named = new List<string>();
                var unnamed = new List<(string Written, string Kind)>();
                foreach (var part in Parted(left.Formula!.Text, " and "))
                    if (NotOf(part) is { } without)
                        foreach (var kind in Parted(without, " or "))
                            // (A name is one, be it no subset's: a column of true and false, or a subset whose line cannot be
                            // read, which is said by itself.)
                            if (Lexer.IsName(kind)) named.Add(kind);
                            else unnamed.Add((kind, kind));
                    else if (OtherThan().Match(part) is { Success: true } other)
                        unnamed.Add((part, $"{other.Groups["column"].Value} {(other.Groups["not"].Success ? other.Groups["how"].Value : "=")} {other.Groups["what"].Value}"));
                if (named.Count < 2 || unnamed.Count == 0) continue;
                if (told++ >= 6) return;
                var (written, itsKind) = unnamed[0];
                lock (_said) _said.Add((left.At, 0, new Diagnostic("SR315", Severity.Info,
                    $"'{left.Name}' takes out the rows of {string.Join(", ", named.Take(4).Select(n => $"'{n}'"))}{(named.Count > 4 ? ", …" : "")} by name, and more of them by `{written}`{(unnamed.Count > 1 ? $" (and {unnamed.Count - 1} more so)" : "")}, a kind with no name: "
                    + $"where nothing is left, those rows are in none of the kinds, and nothing says so. Name it as the others, `subset NAME where {itsKind}`, and say it with them, `others {left.Name}` after them all (of some rows alone, `subset ROWS where …` over them, and the kinds further in under it), or `not ({string.Join(" or ", named.Take(4))}{(named.Count > 4 ? " or …" : "")} or NAME)`", 0)));
            }
        }

        // (What stands between the words at the top of a condition; one part where the other of `and`, `or` stands there too.)
        static List<string> Parted(string condition, string word)
        {
            condition = Regex.Replace(condition, @"\s+", " ").Trim();
            if (TopLevel(condition, word == " and " ? " or " : " and ") >= 0) return [condition];
            var parts = new List<string>();
            int from = 0;
            for (int at; (at = TopLevel(condition, word, from)) >= 0; from = at + word.Length) parts.Add(condition[from..at].Trim());
            parts.Add(condition[from..].Trim());
            return parts;
        }
        // (`not (A or B)`, `not A`: what is not so.)
        static string? NotOf(string part)
        {
            if (!part.StartsWith("not ", StringComparison.Ordinal) && !part.StartsWith("not(", StringComparison.Ordinal)) return null;
            string of = part[3..].Trim();
            return of.StartsWith('(') && of.EndsWith(')') && Balanced(of[1..^1]) ? of[1..^1].Trim() : of;
        }
    }

    [GeneratedRegex(@"^(?<column>[\p{L}_][\p{L}\p{Nd}_.]*) (?:!= ?|(?<not>not) (?<how>in|has|starts|ends) )(?<what>.+)$")]
    private static partial Regex OtherThan();
}