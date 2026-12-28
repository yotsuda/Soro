using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// `内容 has "exit code -1073"`, for the crashes whose code begins so: no row, and nothing said. A number at an end of what
// `has` looks for is a number of its own (HasText: `429` is not in `14290ms`), so the start of `-1073741819` is not found;
// a subset of it was of no rows, its count 0 in a page, and it was seen only because six such rows had been met by
// another question. (`starts "-1073"` had done the same, and was made to look letter for letter: §11.299. Of `has` the
// rule stays, for it is what keeps a status out of the times and ids beside it.) Said where it is so by the data alone:
// the text finds no row of its table, and rows write it within a longer number or name. How many they are, the first of
// them and what it writes, and the two ways to say what was meant. Not where it finds a row (the number is there on its
// own, and the longer ones are other numbers), nor where no row writes it at all (there is none to find).
// Soro-Lab r142, DESIGN.md §11.529. SR331.
public sealed partial class Workbook
{
    void SayNumbersGoOn()
    {
        var told = new HashSet<string>(StringComparer.Ordinal);
        void Tell(string? said, Statement at, int inner)
        {
            if (said == null || told.Count >= 6 || !told.Add(said)) return;
            lock (_said) _said.Add((at, inner, new Diagnostic("SR331", Severity.Warning, said, 0)));
        }
        void Look(Formula? f, Statement at, string? under, int inner = 0)
        {
            if (f == null || !MayLookForANumber(f.Text)) return;
            foreach (var said in OfConditionsIn(f, under, NumberGoesOn)) Tell(said, at, inner);
        }
        foreach (var v in Decl.Values) Look(v.Formula, v.At, null);
        foreach (var c in Decl.Checks) Look(c.Formula, c.At, null);
        foreach (var d in Decl.Tables)
        {
            if (d.IsCompare || !_tables.ContainsKey(d.Name)) continue;
            string? own = d.IsPivot ? d.Where == null && d.Around == null ? d.SourceTable : null : d.Name;
            foreach (var c in d.Cols.Where(c => c.For == null && c.ByPart == null && c.Formula != null))
            {
                // (A subset's condition, and a column that is one: `col crashed = 内容 has "exit code -1073"`.)
                if (!d.IsPivot) Tell(NumberGoesOn(d.Name, c.Formula!.Text), c.At, 0);
                Look(c.Formula, c.At, own);
            }
            foreach (var c in d.Checks) Look(c.Formula, c.At, d.IsPivot ? null : own);
            foreach (var m in d.Marks) if (m.Condition is { } starred && !d.IsPivot) Tell(NumberGoesOn(d.Name, starred.Text), m.At, 0);
            if (d.Where is { } keeps && !d.Subset && d.Joins.Count == 0) Tell(NumberGoesOn(d.SourceTable ?? d.Name, keeps.Text), d.WhereAt ?? d.At, 0);
        }
        foreach (var page in Decl.Pages)
            foreach (var (quoted, at, line) in QuotedIn(page, MayLookForANumber))
                foreach (var said in NumbersGoOnBy(Question.AsRead(quoted))) Tell(said, at, line);
    }

    static bool MayLookForANumber(string text) => text.Contains(" has ", StringComparison.Ordinal) && text.AsSpan().ContainsAnyInRange('0', '9');

    // What is said of a question: of the rows it lists or groups, or of the aggregates of a formula.
    IEnumerable<string> NumbersGoOnBy(Question asked) => MayLookForANumber(asked.Text) ? OfConditions(asked, NumberGoesOn) : [];

    // What is known of a text looked for in a column that finds no row: how many rows write it within something longer,
    // where the first of them is, and what it writes there.
    sealed record WithinLonger(long Rows, string? Place, string? Shown);

    // A text as a regular expression that finds it letter for letter (a space: any kind of space, as `has` takes one).
    static string AsPattern(string text, bool anySpace) =>
        string.Concat(text.Select(ch => ch == ' ' && anySpace ? @"\s" : @"\.^$|?*+()[]{}".Contains(ch) ? "\\" + ch : ch.ToString()));

    // Of one condition over the rows of a table: the first `COLUMN has "…"` of it whose text has a number at an end, finds
    // no row of the table, and is written on rows of it within a longer number or name. Null: none.
    string? NumberGoesOn(string table, string condition)
    {
        if (!MayLookForANumber(condition) || !_tables.TryGetValue(table, out var t) || t.RowCount == 0 || t.Decl.IsCompare) return null;
        foreach (var word in new[] { " same ", " by ", " sort ", " last " })
            if (TopLevel(condition + " ", word) is >= 0 and var cut) condition = condition[..cut];
        Formula f;
        try { f = ExprParser.Parse(condition.Trim()); }
        catch (SyntaxException) { return null; }
        var held = new List<BinaryExpr>();
        void Walk(Expr? e)
        {
            switch (e)
            {
                case BinaryExpr { Op: "has", Left: PathExpr { Segs: [NameSeg] }, Right: TextLit { Value.Length: > 0 } } has: held.Add(has); break;
                case BinaryExpr b: Walk(b.Left); Walk(b.Right); break;
                case UnaryExpr u: Walk(u.Operand); break;
            }
        }
        Walk(f.Root);
        foreach (var part in held)
        {
            string source = ((NameSeg)((PathExpr)part.Left).Segs[0]).Name, text = ((TextLit)part.Right).Value;
            bool tail = EndsInNumber(text);
            if (!tail && !char.IsAsciiDigit(text[0]) || t.Find(source) is not { } column) continue;
            string name = BookParser.Said(source);
            bool masked = Masks(t, column) || GivesMasked(t, column);
            WithinLonger? found;
            // (Kept with what it read: a page's typing calculates the book anew, and the rows are not gone over again.)
            lock (_units)
            {
                _asked = true;
                found = Made(new LeafKey("number goes on", (source, text), table), new Green(source, text, table, masked), () =>
                {
                    if (Evaluate($"count({table} where {name} has {Lexer.Literal(text)})") is not NumberValue { N: 0 }) return null;
                    string written = $"match({name}, {Lexer.Literal("(?i)" + AsPattern(text, anySpace: true))}) is not empty";
                    if (Evaluate($"count({table} where {written})") is not NumberValue { N: > 0 and var rows }) return null;
                    string? place = Evaluate($"first({table} where {written}).at") is TextValue { S: { Length: > 0 } at } ? at : null;
                    string? shown = null;
                    if (!masked && Evaluate($"first({table} where {written}).{name}") is TextValue { S: var line })
                        try
                        {
                            if (Regex.Match(line, "[0-9A-Za-z]*" + AsPattern(text, anySpace: true) + "[0-9A-Za-z]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)) is { Success: true, Length: <= 80 } m)
                                shown = m.Value;
                        }
                        catch (RegexMatchTimeoutException) { }
                    return new WithinLonger((long)rows, place, shown);
                });
            }
            if (found == null) continue;
            string where = (found.Place, found.Shown) switch
            {
                ({ } place, { } shown) => $" ({(found.Rows == 1 ? "" : "the first ")}at {place}: `{shown}`)",
                ({ } place, null) => $" ({(found.Rows == 1 ? "" : "the first ")}at {place})",
                (null, { } shown) => $" (`{shown}`)",
                _ => "",
            };
            // (The number read whole, where words say which number it is: `exit code {:int}`.)
            string read = "";
            if (tail)
            {
                int k = text.Length;
                while (k > 0 && char.IsAsciiDigit(text[k - 1])) k--;
                if (k > 0 && text[k - 1] == '-' && (k == 1 || !char.IsLetterOrDigit(text[k - 2]))) k--;
                string lead = text[..k];
                if (lead.Count(char.IsLetter) >= 2 && !lead.Contains('{') && !lead.Contains('}'))
                    read = $"; the number read whole, to hold against another: `find({name}, {Lexer.Literal(lead + "{:int}")})`";
            }
            return $"`{f.Slice(part.Left).Trim()} has {Lexer.Literal(text)}` finds no row of '{table}': a number looked for is found as a number of its own, and "
                + $"{(found.Rows == 1 ? "the one row that writes this text writes" : $"the {found.Rows:#,0} rows that write this text write")} it within a longer number or name{where}. "
                + $"The digits wherever they stand: `match({name}, {Lexer.Literal(AsPattern(text, anySpace: false))}) is not empty`{read}";
        }
        return null;
    }
}
