using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// `count(拒否) / countDistinct(拒否.元)`, written in a page for "two lines in each of the fifteen runs": it is how many a 元
// has on average, 2 of runs with 1 and 3 as well, and the sentence beside it says each has 2. Where every one has as
// many, which is when "each" is what was meant, it is told how that is said: `only(拒否 show count() by 元)`, the one
// number of them all (an error once they differ), and as a claim `all(拒否 by 元, count() = 2)`, which names the 元 it
// is not so of. Told by the data: of groups that differ the quotient is an average and nothing else, and nothing is
// said. (The claim was asked for as a new word, `each(T by K, …)`: `all` takes groups already.) Soro-Lab r121,
// DESIGN.md §11.419. SR319.
public sealed partial class Workbook
{
    void SayAsManyEach()
    {
        int told = 0;
        var seen = new HashSet<string>();
        void Look(Formula? f, Statement at, int line)
        {
            if (f == null || !MayBeAsManyEach(f.Text)) return;
            foreach (var said in AsManyEachIn(f))
                if (seen.Add(said) && told++ < 6) lock (_said) _said.Add((at, line, new Diagnostic("SR319", Severity.Info, said, 0)));
        }
        foreach (var v in Decl.Values) Look(v.Formula, v.At, 0);
        foreach (var page in Decl.Pages)
            foreach (var (quoted, at, line) in QuotedIn(page, MayBeAsManyEach))
            {
                Formula f;
                try { f = ExprParser.Parse(quoted); }
                catch (SyntaxException) { continue; }
                Look(f, at, line);
            }
    }

    static bool MayBeAsManyEach(string text) => text.Contains('/') && text.Contains("countDistinct(", StringComparison.Ordinal) && text.Contains("count(", StringComparison.Ordinal);

    // Of a question that is a formula.
    IEnumerable<string> AsManyEachBy(string question)
    {
        if (!MayBeAsManyEach(question)) return [];
        try { return AsManyEachIn(ExprParser.Parse(question)); }
        catch (SyntaxException) { return []; }
    }

    List<string> AsManyEachIn(Formula f)
    {
        var found = new List<string>();
        void Walk(Expr? e)
        {
            switch (e)
            {
                case UnaryExpr u: Walk(u.Operand); break;
                case MemberExpr m: Walk(m.Of); break;
                case BinaryExpr { Op: "/" } over when AsManyEach(f, over) is { } said: if (!found.Contains(said)) found.Add(said); break;
                case BinaryExpr b: Walk(b.Left); Walk(b.Right); break;
                case CallExpr { IsAggregate: false } c: foreach (var a in c.Args) Walk(a); break;
            }
        }
        Walk(f.Root);
        return found;
    }

    // `count(T where C) / countDistinct(T.K where C)`, the same rows on both sides: what it says where every K has as many.
    string? AsManyEach(Formula f, BinaryExpr over)
    {
        if (over.Left is not CallExpr { Name: "count", IsAggregate: true, IsWindow: false, By.Count: 0, OfTable: null, Args.Count: 0, Arg: PathExpr { Segs: [NameSeg counted] } } count
            || over.Right is not CallExpr { Name: "countDistinct", IsAggregate: true, IsWindow: false, By.Count: 0, OfTable: null, Arg: PathExpr { Segs: [NameSeg of, NameSeg key] } } distinct
            || counted.Name != of.Name || !_tables.TryGetValue(of.Name, out var table) || !table.Built || table.Find(key.Name) == null) return null;
        static string Plain(string text) => Regex.Replace(text, @"\s+", " ").Trim();
        string kept = count.Where == null ? "" : Plain(f.Slice(count.Where));
        // (Of rows a condition keeps, or of all: not of those of a time, `after 印`, which no `and` goes on from.)
        if (kept != (distinct.Where == null ? "" : Plain(f.Slice(distinct.Where))) || count.Where != null && (SaysThis(count.Where) || ExprParser.OfTime(count.Where) || kept.Length == 0)) return null;
        string written = Plain(f.Slice(over)), k = BookParser.Said(key.Name);
        string where = kept.Length == 0 ? "" : $" where {kept}", and = kept.Length == 0 ? "" : $"({kept}) and ";
        string only = $"only({of.Name} show count(){where} by {k})";
        // (Kept with what it read, as SR316's counts are.)
        lock (_units)
        {
            _asked = true;
            return Made(new LeafKey("as many each", (written, k), of.Name), new Green(written, only, of.Name), () =>
            {
                // (Every row has a K, and none is of a K with another count than the average. The question of groups itself,
                // `only(T show count() by K)`, is a table the book makes where it is written, and is not asked here.)
                if (Evaluate($"countDistinct({of.Name}.{k}{where})") is not NumberValue { N: > 1 and var groups } || Evaluate($"count({of.Name}{where})") is not NumberValue { N: var all } || all % groups != 0) return null;
                decimal each = all / groups;
                if (Evaluate($"count({of.Name} where {and}({k} is empty or count({of.Name}{where} same {k}) != {each:0}))") is not NumberValue { N: 0 }) return null;
                return $"`{written}` is how many rows a {k} has on average, and here each of the {groups:#,0} has as many, {each:#,0}. "
                    + $"That each has so many is said by `{only}`, which is that one number and an error once they differ; as a claim, `check all({of.Name}{where} by {k}, count() = {each:0})`, which names the {k} it is not so of";
            });
        }
    }
}
