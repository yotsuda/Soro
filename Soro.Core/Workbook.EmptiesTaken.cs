using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// A condition that takes the rows with nothing to compare: `count(logs where 結果 != 0x0)`, 結果 a column `find` (or
// `match`) fills on the rows that write one. An empty cell is not that number, so `!=`, `not in` and `not has` take it
// (§11.339: `A != x` is `not (A = x)`, and the two counts are all the rows; that stays), and of a column 743 rows of
// 16,525 fill, "the attempts that failed" came to 15,790 where they were 8. The handbook says so, and each session that
// read it wrote `結果 is not empty and` before it; one that had not would have had a number two thousand times too large,
// and a ✓ by it. Said where most of the rows the condition keeps are such. Only of a column read by a pattern: there an
// empty cell is a row of another kind, while in a list of tasks `状態 != "完了"` means the ones with no 状態 yet too. Both
// meanings have a way to be written that says which, and neither is told: `A is not empty and A != x`, `(A is empty or A
// != x)`. Asked for by r85, r88, r94 and r104, and not done for want of the second (Soro-Lab r104, DESIGN.md §11.396). SR313.
public sealed partial class Workbook
{
    void SayEmptiesTaken()
    {
        int told = 0;
        void Tell(string? said, Statement at, int inner)
        {
            if (said == null || told >= 6) return;
            told++;
            lock (_said) _said.Add((at, inner, new Diagnostic("SR313", Severity.Warning, said, 0)));
        }
        void Look(Formula? f, Statement at, string? under, int inner = 0)
        {
            if (f == null || !MayTakeEmpties(f.Text)) return;
            foreach (var said in EmptiesTakenIn(f, under)) Tell(said, at, inner);
        }
        foreach (var v in Decl.Values) Look(v.Formula, v.At, null);
        foreach (var c in Decl.Checks) Look(c.Formula, c.At, null);
        foreach (var d in Decl.Tables)
        {
            if (d.IsCompare || !_tables.ContainsKey(d.Name)) continue;
            string? own = d.IsPivot ? d.Where == null && d.Around == null ? d.SourceTable : null : d.Name;
            foreach (var c in d.Cols.Where(c => c.For == null && c.ByPart == null && c.Formula != null))
            {
                if (c.Subset) Tell(EmptiesTaken(d.Name, c.Formula!.Text), c.At, 0);
                Look(c.Formula, c.At, own);
            }
            foreach (var c in d.Checks) Look(c.Formula, c.At, d.IsPivot ? null : own);
            foreach (var m in d.Marks) if (m.Condition is { } starred && !d.IsPivot) Tell(EmptiesTaken(d.Name, starred.Text), m.At, 0);
            // (The rows of a table's own `where` are asked of the table it is made from; of one that reads a file, of
            // itself, whose rows are those it kept. Of a subset, said at its line above.)
            if (d.Where is { } keeps && !d.Subset && d.Joins.Count == 0) Tell(EmptiesTaken(d.SourceTable ?? d.Name, keeps.Text), d.WhereAt ?? d.At, 0);
        }
        foreach (var page in Decl.Pages)
            foreach (var (quoted, at, line) in QuotedIn(page, MayTakeEmpties))
                foreach (var said in EmptiesTakenBy(Question.AsRead(quoted))) Tell(said, at, line);
    }

    // What a page quotes, outside its blocks of code, a claim without its `check`; with the text it stands in, and the line of it.
    static IEnumerable<(string Quoted, Statement At, int Line)> QuotedIn(PageDecl page, Func<string, bool> may)
    {
        foreach (var text in page.Texts)
        {
            if (!may(text.Text)) continue;
            bool block = false;
            var lines = text.Text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("~~~", StringComparison.Ordinal) || lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal)) { block = !block; continue; }
                if (block || !may(lines[i])) continue;
                foreach (Match quote in Regex.Matches(lines[i], @"\{\{(.*?)\}\}"))
                    yield return (Regex.Replace(quote.Groups[1].Value.Trim(), @"^check\s+", ""), text.At, 1 + i);
            }
        }
    }

    static bool MayTakeEmpties(string text) => text.Contains("!=", StringComparison.Ordinal) || text.Contains(" not ", StringComparison.Ordinal);

    // What is said of a question: of the rows it lists or groups, or of the aggregates of a formula.
    IEnumerable<string> EmptiesTakenBy(Question asked) => MayTakeEmpties(asked.Text) ? OfConditions(asked, EmptiesTaken) : [];

    // The same of any finding on a condition: what `tell` says of a table and a condition its rows are chosen by.
    IEnumerable<string> OfConditions(Question asked, Func<string, string, string?> tell)
    {
        string question = asked.Text;
        if (asked.Groups is var (grouped, _, keeping, _, _, wrong, _, _, _, _) && wrong == null && _tables.ContainsKey(grouped))
            return tell(grouped, keeping) is { } one ? [one] : [];
        if (asked.Rows is (var listed, _, { } keeps) && _tables.ContainsKey(listed))
            return tell(listed, keeps) is { } one ? [one] : [];
        try { return OfConditionsIn(ExprParser.Parse(Regex.Replace(question, "\\s+show(\\s+(\"[^\"]*\"|`(?:[^`]|``)*`))?\\s*$", "")), null, tell); }
        catch (SyntaxException)
        {
            // (Several formulas asked at once, `count(…), count(…)`: of each, as of it asked alone. What is told of a
            // condition was told of one question and of none of five. Soro-Lab r126, DESIGN.md §11.429.)
            if (!question.Contains(',') || BookParser.SplitOutside(question, ',') is not { Count: > 1 } several) return [];
            return [.. several.SelectMany(one => OfConditions(Question.AsRead(one.Trim()), tell)).Distinct()];
        }
    }

    // Of the aggregates of a formula, each by the condition it goes over the rows with. (`under`: the table whose rows one
    // that names none is of, `count(where C)` in a column of a pivot.)
    List<string> EmptiesTakenIn(Formula f, string? under) => OfConditionsIn(f, under, EmptiesTaken);

    List<string> OfConditionsIn(Formula f, string? under, Func<string, string, string?> tell)
    {
        var found = new List<string>();
        void Walk(Expr? e)
        {
            switch (e)
            {
                case UnaryExpr u: Walk(u.Operand); break;
                case MemberExpr m: Walk(m.Of); break;
                case BinaryExpr b: Walk(b.Left); Walk(b.Right); break;
                case CallExpr c:
                    foreach (var a in c.Args) Walk(a);
                    Walk(c.Arg);
                    Walk(c.Where);
                    if (c is not { IsAggregate: true, IsWindow: false, Where: { } where, By.Count: 0 } || SaysThis(where)) break;
                    string? of = c.Arg is PathExpr { Segs: [NameSeg named, ..] } && _tables.ContainsKey(named.Name) ? named.Name : c.Arg is null or PathExpr { Segs: [NameSeg] } ? under : null;
                    if (of != null && tell(of, ConditionIn(f.Text, where.Start)) is { } said && !found.Contains(said)) found.Add(said);
                    break;
            }
        }
        Walk(f.Root);
        return found;
    }

    // A condition as it is written in a formula, from where it begins to the bracket that closes it or the comma after it
    // (`all(T where C, CONDITION)`): what is read of a condition is not always where it was written, `has all (…)` being
    // two conditions of one place.
    static string ConditionIn(string text, int start)
    {
        int depth = 0, to = start;
        for (char inText = '\0'; to < text.Length; to++)
        {
            char ch = text[to];
            if (Lexer.Step(ref inText, ch)) continue;
            else if (ch is '(' or '[') depth++;
            else if (ch is ')' or ']' && --depth < 0 || ch == ',' && depth == 0) break;
        }
        return text[start..to];
    }

    // Of one condition over the rows of a table: which part of it takes the empty cells of a column a pattern reads, and
    // how many of the rows it keeps they are. Null: none, or not most of them.
    string? EmptiesTaken(string table, string condition)
    {
        if (!MayTakeEmpties(condition) || !_tables.TryGetValue(table, out var t) || RowsOf(t).Kind != RowKind.Plain) return null;
        foreach (var word in new[] { " same ", " by ", " sort ", " last " })
            if (TopLevel(condition + " ", word) is >= 0 and var cut)
            {
                // (`after ROW same 元`: a condition of the rows too, which the count here would leave out.)
                if (word == " same " && InTimeAt(condition) is >= 0 and var timed && timed < cut) return null;
                condition = condition[..cut];
            }
        condition = Regex.Replace(condition, @"\s+", " ").Trim();
        Formula f;
        try { f = ExprParser.Parse(condition); }
        catch (SyntaxException) { return null; }
        if (SaysThis(f.Root)) return null;
        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and", Grouped: false } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
        var parts = Each(f.Root).ToList();
        string Of(Expr e) => f.Slice(e).Trim();
        // (Asked already whether the cell holds anything, one way or the other.)
        var asked = parts.OfType<BinaryExpr>().Where(p => p is { Op: "=" or "!=", Right: EmptyLit }).Select(p => Of(p.Left)).ToHashSet();
        foreach (var part in parts)
        {
            if (Compared(part) is not { } cell || !ReadByPattern(t, cell) || Of(cell) is not { Length: > 0 } name || asked.Contains(name)) continue;
            // (Kept with what it read: a page's typing calculates the book anew, and the rows are not gone over again.)
            string? said;
            lock (_units)
            {
                _asked = true;
                said = Made(new LeafKey("empties taken", (condition, name), table), new Green(condition, name, table), () =>
                {
                    long? Count(string where) => Evaluate($"count({table} where {where})") is NumberValue { N: var n } ? (long)n : null;
                    if (Count($"{name} is empty and {condition}") is not (> 0 and var none) || Count(condition) is not { } all || none * 2 <= all) return null;
                    string written = Of(part);
                    return $"`{written}` holds of an empty cell too: of the {all:#,0} rows of '{table}' {(written == condition ? "it" : $"`{condition}`")} keeps, {(none == all ? "none has" : $"{none:#,0} have no")} {name}, and {(all - none == 1 ? "1 row has" : $"{all - none:#,0} rows have")} one. "
                        + $"Of the rows that have one: `{name} is not empty and {written}`; where those without are meant too, `({name} is empty or {written})` says so";
                });
            }
            if (said != null) return said;
        }
        return null;

        // The cell a part of the condition says something is not of: `A != x`, `A not in (…)`, `A not has …`. (Not of `not
        // (A = x)`, written as the opposite of a condition: the rows that do not hold it, all of them.)
        static Expr? Compared(Expr part)
        {
            static Expr Plain(Expr e) => e is CallExpr { Name: "hex", IsAggregate: false, Args: [var inner] } ? inner : e;
            static bool Said(Expr e) => e is NumberLit or TextLit or UnaryExpr { Operand: NumberLit } or CallExpr { Name: "hex", IsAggregate: false, Args: [NumberLit or TextLit] };
            if (part is BinaryExpr { Op: "!=", Left: var left, Right: var right })
                return right is EmptyLit || left is EmptyLit ? null : Said(left) ? Plain(right) : Plain(left);
            if (part is not UnaryExpr { Op: "not" } not || not.Start != not.Operand.Start) return null;
            var leaf = not.Operand;
            while (leaf is BinaryExpr { Op: "or" or "and" } several) leaf = several.Left;
            return leaf is BinaryExpr { Left: var of } ? Plain(of) : null;
        }
    }

    // `find` or `match`, written there or as the formula of the column named: an empty cell is then a row of another kind.
    static bool ReadByPattern(TableData t, Expr cell)
    {
        if (cell is PathExpr { Segs: [NameSeg column] })
        {
            var declared = t.Find(column.Name);
            while (declared is { Decl: null, LinkedTo: { } to }) declared = to;
            if (declared?.Decl?.Formula?.Root is not { } formula) return false;
            cell = formula;
        }
        return cell is CallExpr { Name: "find" or "match", IsAggregate: false };
    }
}
