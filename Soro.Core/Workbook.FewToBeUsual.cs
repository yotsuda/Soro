using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// `gap usual` of rows too few to have a usual time between them: `countDistinct(runs(更新.時刻 gap usual))` of eight updates
// over two months came to 1, and "it happened once" would have stood in a page with nothing said. (Fewer rows than
// FewestRowsOfARhythm are one run, as they have no silence in an overview: right of a writer that writes all the while,
// and no answer to how many times something happened.) Told where no group of the rows is large enough and an hour or
// more passes between two of one: of many writers, a few of them rare, the runs are told by the others, and nothing is
// said. DESIGN.md §11.408. SR316.
public sealed partial class Workbook
{
    void SayFewToBeUsual()
    {
        int told = 0;
        var seen = new HashSet<string>();
        void Look(Formula? f, Statement at, string? under)
        {
            if (f == null || !MaySayUsual(f.Text)) return;
            foreach (var said in FewToBeUsualIn(f, under))
                if (seen.Add(said) && told++ < 6) lock (_said) _said.Add((at, 0, new Diagnostic("SR316", Severity.Info, said, 0)));
        }
        foreach (var v in Decl.Values) Look(v.Formula, v.At, null);
        foreach (var c in Decl.Checks) Look(c.Formula, c.At, null);
        foreach (var d in Decl.Tables)
        {
            if (!_tables.ContainsKey(d.Name)) continue;
            foreach (var c in d.Cols.Where(c => c.ByPart == null)) Look(c.Formula, c.At, d.Name);
            foreach (var c in d.Checks) Look(c.Formula, c.At, d.Name);
            foreach (var m in d.Marks) Look(m.Condition, m.At, d.Name);
        }
        foreach (var page in Decl.Pages)
            foreach (var (quoted, at, line) in QuotedIn(page, MaySayUsual))
                foreach (var said in FewToBeUsualBy(quoted))
                    if (seen.Add(said) && told++ < 6) lock (_said) _said.Add((at, line, new Diagnostic("SR316", Severity.Info, said, 0)));
    }

    static bool MaySayUsual(string text) => text.Contains("gap usual", StringComparison.Ordinal);

    // Of a question: of the rows it lists (`TABLE show … by runs(時刻 gap usual)`), or of a formula.
    IEnumerable<string> FewToBeUsualBy(string question)
    {
        if (!MaySayUsual(question)) return [];
        string? listed = Regex.Match(question, @"^\s*([\p{L}_][\p{L}\p{Nd}_]*)\s") is { Success: true } head && _tables.ContainsKey(head.Groups[1].Value) ? head.Groups[1].Value : null;
        var said = new List<string>();
        // (Each call by itself, with the table it is of: a question is no one formula.)
        foreach (Match call in RunsWritten().Matches(question))
        {
            string? of = listed;
            // (Within an aggregate of a table, `last(切断 where runStart(時刻 gap usual))`: that table's rows.)
            if (Regex.Matches(question[..call.Index], @"\b(?:first|last|largest|smallest|count|sum|min|max|avg|median|any|all|none|only|countDistinct)\(\s*([\p{L}_][\p{L}\p{Nd}_]*)(?=[\s.])").LastOrDefault() is { } within
                && _tables.ContainsKey(within.Groups[1].Value) && Balance(question[within.Index..call.Index]) > 0) of = within.Groups[1].Value;
            try { said.AddRange(FewToBeUsualIn(ExprParser.Parse(call.Value), of)); }
            catch (SyntaxException) { }
        }
        return said.Distinct();

        static int Balance(string text) => text.Count(c => c == '(') - text.Count(c => c == ')');
    }

    // Of a formula, each `runs(…)`, `runStart(…)` and `runEnd(…)` of `gap usual` in it. (`under`: the table its row is of.)
    List<string> FewToBeUsualIn(Formula f, string? under)
    {
        var found = new List<string>();
        void Walk(Expr? e, string? table)
        {
            switch (e)
            {
                case UnaryExpr u: Walk(u.Operand, table); break;
                case MemberExpr m: Walk(m.Of, table); break;
                case BinaryExpr b: Walk(b.Left, table); Walk(b.Right, table); break;
                case CallExpr { OfARun: true, Name: "count" } usual:
                    if (FewToBeUsual(f.Slice(usual), table) is { } said && !found.Contains(said)) found.Add(said);
                    break;
                case CallExpr c:
                    string? inside = c is { IsAggregate: true, Arg: PathExpr { Segs: [NameSeg named, ..] } } && _tables.ContainsKey(named.Name) ? named.Name : table;
                    foreach (var a in c.Args) Walk(a, table);
                    Walk(c.Arg, table);
                    Walk(c.Where, inside);
                    break;
            }
        }
        Walk(f.Root, under);
        return found;
    }

    // Of one such call as written: whether its rows are too few, and where an hour passes between two of them.
    string? FewToBeUsual(string call, string? table)
    {
        if (UsualSaid().Match(Regex.Replace(call, @"\s+", " ")) is not { Success: true } said) return null;
        if (said.Groups["table"].Success) table = said.Groups["table"].Value;
        if (table == null || !_tables.TryGetValue(table, out var t) || t.Find(said.Groups["time"].Value) is null) return null;
        string time = said.Groups["time"].Value, rest = said.Groups["rest"].Value.Trim(), where = "", by = "";
        int apart = rest.StartsWith("by ", StringComparison.Ordinal) ? 0 : TopLevel(rest, " by ");
        if (apart >= 0) (rest, by) = (rest[..apart].Trim(), rest[apart..].Trim()["by ".Length..].Trim());
        if (rest.StartsWith("where ", StringComparison.Ordinal)) where = rest["where ".Length..].Trim();
        // (Kept with what it read, as SR314's counts are.)
        lock (_units)
        {
            _asked = true;
            return Made(new LeafKey("few to be usual", (time, where + "\u001f" + by), table), new Green(where + "\u001f" + by, time, table), () =>
            {
                string kept = where.Length > 0 ? $" where ({where})" : "";
                if (Evaluate($"count({table}{kept})") is not NumberValue { N: > 1 and var all } || by.Length == 0 && all >= FewestRowsOfARhythm) return null;
                if (by.Length > 0 && Evaluate($"count({table} where {(where.Length > 0 ? $"({where}) and " : "")}count({table}{kept} same {by}) >= {FewestRowsOfARhythm})") is not NumberValue { N: 0 }) return null;
                string parted = $"{time} - prev({table}.{time}{kept}{(by.Length > 0 ? " by " + by : "")}) >= 1h";
                if (Evaluate($"first({table} where {(where.Length > 0 ? $"({where}) and " : "")}{parted})") is not RowValue far) return null;
                return $"`gap usual` of the {$"{all:#,0} rows of '{table}'{(where.Length > 0 && where != $"{time} is not empty" ? $" (`{where}`)" : "")}{(by.Length > 0 ? $", each {by} apart" : "")}"}: too few to have a usual time between them (it is told by {FewestRowsOfARhythm} or more), so they are one run however far apart they are, and an hour or more passes with none of them before {PlaceName(t, far.Row) ?? RowLabel(t, far.Row)}. "
                    + "Say how long a silence parts them, `gap 1h` (or a value of the book, `value pause = 1h` and `gap pause`, which a page can quote)";
            });
        }
    }

    // `runs(…)`, `runStart(…)`, `runEnd(…)` as written in a question, to the bracket that closes it.
    [GeneratedRegex(@"\b(?:runs|runStart|runEnd)\((?>[^()]+|(?<o>\()|(?<-o>\)))*(?(o)(?!))\)")]
    private static partial Regex RunsWritten();

    [GeneratedRegex(@"^(?:runs|runStart|runEnd) ?\( ?(?:(?<table>[\p{L}_][\p{L}\p{Nd}_]*) ?\. ?)?(?<time>[\p{L}_][\p{L}\p{Nd}_]*) gap usual(?<rest> .*)?\)$")]
    private static partial Regex UsualSaid();
}
