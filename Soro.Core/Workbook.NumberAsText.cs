using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// A condition that holds as text a number a column of the table is: `内容 has "hr=0x0"` under a table with `find 内容
// " hr={hr:hex}"`. A number is written in more ways than one (`hr=0`, `hr=0x0`, `hr=0x00000000`), and a text is found in
// a longer one (`#1` in `#10`): "the lines whose hr is not 0", written `内容 has "hr=" and not (内容 has "hr=0x0")`, kept 32
// rows that say `hr=0`, and nothing told that the column was there (the handbook does: a code read `{hr:hex}` is held
// against a number). Said where the rows differ, by the data alone: where the condition with the column in the text's
// place keeps rows this one leaves out, or this one keeps rows of another number while some have that very number. Not
// where the two keep the same rows, nor of a text that begins numbers none of which is it (`has "hr=0x8"`, the codes that
// begin so). Soro-Lab r126, DESIGN.md §11.429. SR324.
public sealed partial class Workbook
{
    void SayNumbersAsText()
    {
        int told = 0;
        void Tell(string? said, Statement at, int inner)
        {
            if (said == null || told >= 6) return;
            told++;
            lock (_said) _said.Add((at, inner, new Diagnostic("SR324", Severity.Warning, said, 0)));
        }
        void Look(Formula? f, Statement at, string? under, int inner = 0)
        {
            if (f == null || !MayHoldNumberAsText(f.Text)) return;
            foreach (var said in OfConditionsIn(f, under, NumberAsText)) Tell(said, at, inner);
        }
        foreach (var v in Decl.Values) Look(v.Formula, v.At, null);
        foreach (var c in Decl.Checks) Look(c.Formula, c.At, null);
        foreach (var d in Decl.Tables)
        {
            if (d.IsCompare || !_tables.ContainsKey(d.Name)) continue;
            string? own = d.IsPivot ? d.Where == null && d.Around == null ? d.SourceTable : null : d.Name;
            foreach (var c in d.Cols.Where(c => c.For == null && c.ByPart == null && c.Formula != null))
            {
                if (c.Subset) Tell(NumberAsText(d.Name, c.Formula!.Text), c.At, 0);
                Look(c.Formula, c.At, own);
            }
            foreach (var c in d.Checks) Look(c.Formula, c.At, d.IsPivot ? null : own);
            foreach (var m in d.Marks) if (m.Condition is { } starred && !d.IsPivot) Tell(NumberAsText(d.Name, starred.Text), m.At, 0);
            if (d.Where is { } keeps && !d.Subset && d.Joins.Count == 0) Tell(NumberAsText(d.SourceTable ?? d.Name, keeps.Text), d.WhereAt ?? d.At, 0);
        }
        foreach (var page in Decl.Pages)
            foreach (var (quoted, at, line) in QuotedIn(page, MayHoldNumberAsText))
                foreach (var said in NumbersAsTextBy(Question.AsRead(quoted))) Tell(said, at, line);
    }

    static bool MayHoldNumberAsText(string text) => text.Contains(" has ", StringComparison.Ordinal) && text.Contains('"');

    // What is said of a question: of the rows it lists or groups, or of the aggregates of a formula.
    IEnumerable<string> NumbersAsTextBy(Question asked) => MayHoldNumberAsText(asked.Text) ? OfConditions(asked, NumberAsText) : [];

    // Of one condition over the rows of a table: the first `COLUMN has "…"` of it whose text writes out a number that a
    // column `find` reads from that column is, where the rows differ. Null: none.
    string? NumberAsText(string table, string condition)
    {
        if (!MayHoldNumberAsText(condition) || !_tables.TryGetValue(table, out var t) || RowsOf(t).Kind != RowKind.Plain || t.RowCount == 0) return null;
        foreach (var word in new[] { " same ", " by ", " sort ", " last " })
            if (TopLevel(condition + " ", word) is >= 0 and var cut)
            {
                if (word == " same " && InTimeAt(condition) is >= 0 and var timed && timed < cut) return null;
                condition = condition[..cut];
            }
        condition = Regex.Replace(condition, @"\s+", " ").Trim();
        Formula f;
        try { f = ExprParser.Parse(condition); }
        catch (SyntaxException) { return null; }
        if (SaysThis(f.Root)) return null;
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
            foreach (var (column, lead, type) in NumbersFoundIn(t, source))
            {
                if (Written(text, lead, type) is not var (number, from, to)) continue;
                string name = BookParser.Said(column.Name), written = condition[part.Left.Start..part.Right.End];
                // (`内容 not has "hr=0x0"`: the `not` is within what the part is written as.)
                bool not = Regex.IsMatch(written, @"^\S+\s+not\s+has\b");
                // (What the text holds besides the number, `result hr=0x0`: still held, as a text.)
                var besides = new[] { text[..from], text[to..] }.Where(rest => rest.Trim().Length > 0).Select(rest => $"{condition[part.Left.Start..part.Left.End]} has {Lexer.Literal(rest)}").ToList();
                string inPlace = besides.Count == 0 ? $"{name} {(not ? "!=" : "=")} {number}" : $"{(not ? "not (" : "")}{name} = {number} and {string.Join(" and ", besides)}{(not ? ")" : "")}";
                string other = $"{condition[..part.Left.Start]}({inPlace}){condition[part.Right.End..]}";
                bool masked = t.Find(source) is { } read && (Masks(t, read) || GivesMasked(t, read));
                string? said;
                lock (_units)
                {
                    _asked = true;
                    said = Made(new LeafKey("number as text", (condition, written, column.Name), table), new Green(condition, written, column.Name, table), () =>
                    {
                        long? Count(string where) => Evaluate($"count({table} where {where})") is NumberValue { N: var n } ? (long)n : null;
                        if (Count(condition) is not { } asText || Count(other) is not { } asNumber || Count($"({condition}) and ({other})") is not { } both) return null;
                        long only = asNumber - both, more = asText - both;
                        // (A text that begins numbers none of which is it: the codes that begin `0x8`. Meant as a text.)
                        long? ofIt = more > 0 ? Count($"{name} = {number}") : null;
                        if (only <= 0 && !(more > 0 && ofIt > 0)) return null;
                        // How one of them is written, where it is seen: `hr=0`.
                        string As(string kept, string left)
                        {
                            if (masked || Evaluate($"first({table} where ({kept}) and not ({left})).{BookParser.Said(source)}") is not TextValue { S: var line }) return "";
                            int at = line.IndexOf(lead, StringComparison.OrdinalIgnoreCase);
                            if (at < 0) return "";
                            return (lead + Regex.Match(line[(at + lead.Length)..], @"^\S*").Value).Trim().TrimEnd(',', ';', '.', ')', ']') is { Length: > 0 and <= 60 } shown ? $" (one of them writes `{shown}`)" : "";
                        }
                        var differs = new List<string>();
                        if (only > 0) differs.Add($"keeps {only:#,0} {(only == 1 ? "row" : "rows")} that this one leaves out{As(other, condition)}");
                        if (more > 0) differs.Add($"leaves out {more:#,0} {(more == 1 ? "row" : "rows")} that this one keeps{As(condition, other)}");
                        return $"`{written}` holds as a text a number that '{column.Name}' is of each row, and the rows are not the same: with `{inPlace}` in its place, the condition {string.Join(", and ", differs)}, of '{table}'. "
                            + "The column says the number however it is written; a text finds one way of writing it";
                    });
                }
                if (said != null) return said;
            }
        }
        return null;
    }

    // The columns of a table that `find` reads as a number from a column of it (`find 内容 " hr={hr:hex}"`, `col n =
    // find(内容, "attempt #{:int} ")`): each with what is written just before the number, and its kind.
    static IEnumerable<(Column Column, string Lead, string Type)> NumbersFoundIn(TableData t, string source)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var of = t; of != null; of = of.Source)
            foreach (var c in of.Columns)
            {
                var declared = c;
                while (declared is { Decl: null, LinkedTo: { } to }) declared = to;
                if (declared.Decl?.Formula?.Root is not CallExpr { Name: "find", IsAggregate: false, Args: [PathExpr { Segs: [NameSeg { Name: var from }] }, TextLit { Value: var format }] }
                    || from != source || format.Contains("{{", StringComparison.Ordinal) || !seen.Add(c.Name) || t.Find(c.Name) == null) continue;
                if (Regex.Match(format, @"\{\s*:\s*(int|hex|number)\s*\}") is not { Success: true } taken) continue;
                string before = format[..taken.Index];
                string lead = before[(before.LastIndexOf('}') + 1)..].TrimStart();
                // (What says which number it is: a name of two letters at the least, `hr=`, `attempt #`.)
                if (lead.Count(char.IsLetterOrDigit) >= 2) yield return (c, lead, taken.Groups[1].Value);
            }
    }

    // The number a text writes out after what a format has before it, as a formula says it (`0x0`, `4`): `hr=0x0` of
    // ` hr={:hex}`. Null: the text does not hold it so, or goes on with letters where the number would end.
    // (`From`, `To`: where in the text what comes before it and the number stand.)
    static (string Number, int From, int To)? Written(string text, string lead, string type)
    {
        int at = text.IndexOf(lead, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return null;
        string rest = text[(at + lead.Length)..];
        var number = Regex.Match(rest, type switch { "hex" => @"^(?:0[xX][0-9A-Fa-f]+|[0-9A-Fa-f]+[hH]?)", "int" => @"^[+-]?\d+", _ => @"^[+-]?\d+(?:\.\d+)?" });
        if (!number.Success || number.Length < rest.Length && char.IsLetterOrDigit(rest[number.Length])) return null;
        string said = number.Value.TrimStart('+');
        if (type == "hex")
        {
            string digits = said.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? said[2..] : said.TrimEnd('h', 'H');
            said = digits.TrimStart('0') is { Length: > 0 } some ? "0x" + some.ToUpperInvariant() : "0";
        }
        return (said, at, at + lead.Length + number.Length);
    }
}
