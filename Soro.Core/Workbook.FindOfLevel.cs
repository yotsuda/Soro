using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// A `find` whose words written begin with a mark of one level (`level "!ERROR!" Error, "!WARNING!" Warn` and `find 内容
// "!ERROR! ({コード:hex})"`): its column is filled on the rows of that level only, and a row of another level that
// writes the same after its own mark (`!WARNING! (0x8020006F)`) is left empty there. r95 read the codes of the errors
// and the warnings in one pivot, by コード, and had a group (empty) of the warnings. Asked six times that `level` take
// the columns too (DESIGN.md §11.340 B and after): it does not, a `level` is a regular expression and a `find` a
// format, two ways of writing in one line; what went wrong is said here, with the `find` that reads both: the words
// after the mark, from what the two marks end with (`find 内容 "! ({コード:hex})"`). Soro-Lab r95, DESIGN.md §11.358.
// SR299. Of tables of no more than a hundred thousand rows, as SR267.
public sealed partial class Workbook
{
    void SayFindOfOneLevel()
    {
        foreach (var t in Tables)
        {
            var d = t.Decl;
            if (t.Groups != null || d.LevelBy.Count < 2 || t.RowCount is < 2 or > 100_000 || t.Find("level") is not { } grave) continue;
            foreach (var c in t.Columns)
            {
                if (c.Raw != null || c.Decl?.Formula?.Root is not CallExpr { Name: "find", IsAggregate: false, Args: [PathExpr { Segs: [NameSeg { Name: var under }] }, TextLit { Value: var format }] }
                    || t.Find(under) is not { } text) continue;
                int open = format.IndexOf('{');
                if (open <= 0) continue;
                foreach (var (pattern, level) in d.LevelBy)
                {
                    Match mark;
                    try { mark = Regex.Match(format[..open], pattern, RegexOptions.None, TimeSpan.FromSeconds(1)); }
                    catch (Exception e) when (e is ArgumentException or RegexMatchTimeoutException) { continue; }
                    if (!mark.Success || mark.Length == 0) continue;
                    string after = format[(mark.Index + mark.Length)..];
                    if (FindShape(after) is not { } shape) continue;
                    int first = -1, rows = 0;
                    string? other = null, before = null;
                    for (int row = 0; row < t.RowCount; row++)
                    {
                        if (Read(t, row, grave) is not TextValue { S: var of } || of == level || d.LevelBy.All(l => l.Level != of)) continue;
                        if (Read(t, row, c) is not (EmptyValue or TextValue { S.Length: 0 })) continue;
                        if (Read(t, row, text) is not TextValue { S: var line } || shape.Match(line) is not { Success: true } m) continue;
                        if (rows++ == 0) { first = row; other = of; before = line[..m.Index]; }
                    }
                    if (rows == 0) break;
                    // (What the two marks end with, `!` of `!ERROR!` and `!WARNING!`: the words the find then begins with.)
                    int same = 0;
                    while (same < mark.Value.Length && same < before!.Length && mark.Value[^(same + 1)] == before[^(same + 1)]) same++;
                    string both = mark.Value[^same..] + after;
                    // (Of a `find` line under the table, its line as written with the mark left out; of a column's formula, the formula.)
                    string written = c.Decl.At.Text.TrimStart() is var line0 && line0.StartsWith("find ", StringComparison.Ordinal)
                        && Regex.Match(line0, @"^find\s+\S+\s+(?<q>""(?:[^""]|"""")*""|`[^`]*`)") is { Success: true } quoted
                        ? $"find {under} {quoted.Groups["q"].Value}" : $"find({under}, {Lexer.Literal(format)})";
                    string instead = written.StartsWith("find(", StringComparison.Ordinal)
                        ? $"find({under}, {Lexer.Literal(both)})"
                        : Quoted(written) is var q && q.IndexOf(mark.Value, StringComparison.Ordinal) is >= 0 and var at
                            ? $"find {under} {Lexer.Literal(mark.Value[^same..] + q[(at + mark.Value.Length)..])}" : $"find({under}, {Lexer.Literal(both)})";
                    string place = PlaceName(t, first) is { Length: > 0 } p ? p : $"row {first + 1}";
                    Say(new Diagnostic("SR299", Severity.Info,
                        $"`{written}` begins with the mark of {level} ({Lexer.Literal(mark.Value)}), and fills '{c.Name}' on the rows of {level} only: "
                        + $"{rows:#,0} {(rows == 1 ? "row" : "rows")} of {other}{(d.LevelBy.Count > 2 ? " and other levels" : "")} write the same after their own mark, and '{c.Name}' is empty there (the first at {place}). "
                        + $"Of every level: `{instead}`; of {level} only, as it is, and `where level = \"{level}\"` where that is meant", 0, t.Name, c.Name), c.Decl.At);
                    break;
                }
            }
        }

        static string Quoted(string written) => Regex.Match(written, @"""((?:[^""]|"""")*)""$") is { Success: true } m ? m.Groups[1].Value.Replace("\"\"", "\"") : written;
    }

    // What `find(TEXT, FORMAT)` looks for, as the function reads it (Workbook.Text.cs), or null where it reads none.
    static Regex? FindShape(string format)
    {
        const string lead = @"^[ \t]*";
        try
        {
            return PatternRows.Taken(format, out _) is { } taken && PatternRows.Found(taken) is [var one]
                ? new Regex(AnySpace.Pattern(one.Pattern.StartsWith(lead, StringComparison.Ordinal) ? one.Pattern[lead.Length..] : one.Pattern), RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(1))
                : null;
        }
        catch (Exception e) when (e is SyntaxException or ArgumentException) { return null; }
    }
}
