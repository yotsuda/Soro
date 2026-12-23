using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// `count(BITS記録) = count(logs where 発信 = "Chk")`, written for "every line of Chk is one of BITS記録": two counts of the
// rows of one table. Not so, it said 250 and 252 and not which two rows; so, it says that the two are as many, not that
// they are the same rows. Which rows are of the one and not of the other is told, with the claim that is of each row.
// Only where the two share rows: the starts and the ends of something, as many and none of both, are counted and no
// more. (Told by the rows, not by the words of the sentence. Soro-Lab r116, DESIGN.md §11.413.)
public sealed partial class Workbook
{
    // One side: the rows as a question names them (`logs where 発信 = "Chk"`), and what is so of them, as a condition of a
    // row of the table (null: every row).
    sealed record CountedSide(TableData Of, string Rows, string[] Conditions)
    {
        public string? Condition => Conditions.Length == 0 ? null : All(Conditions);
    }

    // Conditions together, each between brackets unless it is a name, or alone.
    static string All(string[] conditions) => conditions is [var alone] ? alone : string.Join(" and ", conditions.Select(c => Lexer.IsName(c) ? c : $"({c})"));

    CountedSide? RowsCounted(Expr side, Formula f)
    {
        if (side is not CallExpr { Name: "count", IsAggregate: true, IsWindow: false, Args.Count: 0, By.Count: 0, Sort: null, OfTable: null, Arg: PathExpr { Segs: [NameSeg named] } arg } count
            || FindTable(named.Name) is not { } table) return null;
        // (What goes along the rows, `prev(…)`, goes along those of its own side: not to be asked beside another condition.)
        if (AggregatesIn(count.Where).Any(a => a.IsWindow)) return null;
        string written = f.Slice(count);
        if (!written.EndsWith(')') || arg.End > count.End - 1) return null;
        string asked = Regex.Replace(f.Text[arg.End..(count.End - 1)], @"\s*\n\s*", " ").Trim();
        string condition = Regex.Replace(asked, @"^where\s+", "");
        var of = CountedAlong(table);
        var said = new List<string>();
        if (!ReferenceEquals(of, table)) said.Add(named.Name);
        if (condition.Length > 0) said.Add(condition);
        return new(of, asked.Length == 0 ? named.Name : $"{named.Name} {asked}", [.. said]);
    }

    // Null: no such claim, the two are the same rows, or no row is of both.
    string? RowsNotOfBoth(Formula f)
    {
        if (f.Root is not BinaryExpr { Op: "=" } both || RowsCounted(both.Left, f) is not { } left || RowsCounted(both.Right, f) is not { } right
            || !ReferenceEquals(left.Of, right.Of) || left.Condition == right.Condition) return null;
        string table = left.Of.Name;
        decimal? Count(string? condition) => Evaluate(condition == null ? $"count({table})" : $"count({table} where {condition})") is NumberValue { N: var n } ? n : null;
        if (Count(left.Condition) is not { } l || Count(right.Condition) is not { } r || Count(All([.. left.Conditions, .. right.Conditions])) is not { } shared
            || shared == 0 || shared == l && shared == r) return null;
        string? Apart(CountedSide one, decimal count, CountedSide other)
        {
            if (count == shared) return null;
            // (A row an empty cell leaves untold is of no `not`: the question is given where it lists them all.)
            string only = string.Join(" and ", [.. one.Conditions.Select(c => Lexer.IsName(c) ? c : $"({c})"), Lexer.IsName(other.Condition!) ? $"not {other.Condition}" : $"not ({other.Condition})"]), found = $"count({table} where {only})";
            var asked = ExprParser.Parse(found);
            bool all = Evaluate(found) is NumberValue { N: var n } && n == count - shared;
            string? first = all ? FirstCounted((CallExpr)asked.Root, new Ctx(null, 0, null, asked, null)) : null;
            return $"{count - shared:#,0} of the {count:#,0} {(count == 1 ? "row" : "rows")} of `{one.Rows}` {(count - shared == 1 ? "is" : "are")} not of `{other.Rows}`{(first != null ? $", the first {first}" : "")}{(all ? $" ({table} where {only})" : "")}";
        }
        string Claim(CountedSide one, CountedSide other) => $"all({one.Rows}, {other.Condition})";
        string?[] apart = [Apart(left, l, right), Apart(right, r, left)];
        // (The claim of each row that these numbers were written for: of the side that has rows the other has not.)
        string claims = string.Join(" or ", new[] { apart[0] != null ? Claim(left, right) : null, apart[1] != null ? Claim(right, left) : null }.OfType<string>());
        return $"{string.Join("; ", apart.OfType<string>())}. The claim of each row: {claims}";
    }

    // Of such a claim that holds: as many, and not the same rows.
    string? AsManyRowsApart(Formula f) => RowsNotOfBoth(f) is { } apart ? $"the two sides count as many rows, not the same ones: {apart}" : null;
}