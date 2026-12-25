using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// The rows a pair `by K` is made of, counted by the time of its row alone: `pair 回 from 取得失敗`, `by wc`, and under it
// `col 件数 = count(取得失敗 during this)`. Two downloads failed in the same seconds, and each row counted the failures of
// both, 14 where 8 were its own, and nothing said so (Soro-Lab r117). The words of time say when, for any row they are
// asked of, and `same` whose: that `during this` should mean `same wc` under a pair `by wc`, and not under one without,
// could not be read off the formula, and the errors of every writer while a job ran, `count(全体 where 重さ >= "Error" during
// this)`, are asked as often. So it is told, where the answer is another: on some row of the pair the time holds rows of
// another K. Of the pair's own source by its name, with no condition beside the time: a condition, or another table,
// chooses whose rows are meant. DESIGN.md §11.415. SR318.
public sealed partial class Workbook
{
    void SayOfEveryKey()
    {
        int told = 0;
        foreach (var d in Decl.Tables)
        {
            // (The pair it is: of one with a `where`, the pair with every row, whose lines say what it is `by`. PairWritten.)
            if (PairWritten(d) is not { PairBy.Count: > 0, SourceTable: { } from } pair || !_tables.ContainsKey(d.Name) || !_tables.ContainsKey(from)) continue;
            foreach (var c in d.Cols.Where(c => c.For == null && c.ByPart == null))
            {
                if (c.Formula is not { } f || !f.Text.Contains(This, StringComparison.Ordinal)) continue;
                foreach (var call in AggregatesIn(f.Root))
                    if (OfEveryKey(f, call, pair, from, d.Name) is { } said && told++ < 6) lock (_said) _said.Add((c.At, 0, new Diagnostic("SR318", Severity.Info, said, 0)));
            }
        }
        foreach (var page in Decl.Pages)
            foreach (var (quoted, at, line) in QuotedIn(page, MayGoByTime))
                foreach (var said in OfEveryKeyBy(quoted))
                    if (told++ < 6) lock (_said) _said.Add((at, line, new Diagnostic("SR318", Severity.Info, said, 0)));
    }

    static bool MayGoByTime(string text) => text.Contains(" show ", StringComparison.Ordinal) && Regex.IsMatch(text, @"\b(?:during|after|before|around)\s+this\b");

    // Of a question of a pair's rows, the columns made in it: `回 show wc, n = count(失敗 during this)`.
    List<string> OfEveryKeyBy(string question)
    {
        var found = new List<string>();
        if (!MayGoByTime(question) || RowParts(SortTop(question).Asked) is not (var listed, { } show, _)
            || Decl.Tables.FirstOrDefault(d => d.Name == listed) is not { } written || PairWritten(written) is not { PairBy.Count: > 0, SourceTable: { } from } pair || !_tables.ContainsKey(listed) || !_tables.ContainsKey(from)) return found;
        foreach (var column in BookParser.SplitOutside(show, ','))
        {
            Formula f;
            try { f = ExprParser.Parse(Regex.Replace(column, @"^\s*[\p{L}_][\p{L}\p{Nd}_]*\s*=(?!=)\s*", "").Trim()); }
            catch (SyntaxException) { continue; }
            foreach (var call in AggregatesIn(f.Root))
                if (OfEveryKey(f, call, pair, from, listed) is { } said && !found.Contains(said)) found.Add(said);
        }
        return found;
    }

    // (`named`: the table of the pair's rows as the book names it, which the formula stands under or is asked of.)
    string? OfEveryKey(Formula f, CallExpr call, TableDecl pair, string from, string named)
    {
        if (call.IsWindow || call.By.Count > 0 || call.Arg is not PathExpr { Segs: [NameSeg { Name: var of }, ..] } || of != from || TimeOfThis(call.Where) is not { } time) return null;
        string Plain(string text) => Regex.Replace(text, @"\s+", " ").Trim();
        string keys = string.Join(", ", pair.PairBy.Select(BookParser.Said)), written = Plain(f.Slice(call));
        // (What `all` holds the rows to, and what `largest` goes by, stand after the time: `same` is of the time.)
        string alike = Plain($"{f.Text[call.Start..time.End]} same {keys}{f.Text[time.End..call.End]}");
        // (Of a run, the row's own rows are the rows of the row: no table named, no time. RunRows.)
        string own = pair.PairRun != null && call is { Args.Count: 0, Arg: PathExpr { Segs: var said } } && ReferenceEquals(TimeOfThis(call.Where), call.Where) && time.Name == "during" && time.Args.Count == 1
            ? $"{call.Name}({string.Join(".", said.Skip(1).OfType<NameSeg>().Select(s => s.Name))})" : alike;
        // (Kept with what it read, as SR316's counts are.)
        lock (_units)
        {
            _asked = true;
            return Made(new LeafKey("of every key", written, named), new Green(written, alike, named), () =>
            {
                string apart = $"({written}) != ({alike})";
                if (Evaluate($"count({named} where {apart})") is not NumberValue { N: > 0 and var n } || Evaluate($"count({named})") is not NumberValue { N: var all }
                    || Evaluate($"first({named} where {apart})") is not RowValue first || FindTable(named) is not { } t) return null;
                return $"`{written}` goes by the time alone, over the rows of every {keys}, where '{named}' is `by {keys}`: on {n:#,0} of its {all:#,0} rows it comes to another answer than over the row's own (the first, the row at {PlaceName(t, first.Row) ?? RowLabel(t, first.Row)}). "
                    + $"Of the row's own: `{own}`"
                    + (pair.PairBy is [var one] ? $". Of the others: `{from} where {BookParser.Said(one)} != this.{BookParser.Said(one)}`" : "");
            });
        }
    }

    // The time of the row that asks, where a condition is that and no more: `during this`, `after this.終了 within 5min` (and of `all`, before its comma).
    static CallExpr? TimeOfThis(Expr? where) =>
        where is BinaryExpr { Op: "and", Right: UnaryExpr { OfAll: true } } all ? TimeOfThis(all.Left) :
        where is CallExpr { IsAggregate: false, By.Count: 0, Name: "after" or "before" or "during" or "around" or ExprParser.RowsFrom, Args: [PathExpr { Segs: [NameSeg { Name: This }, ..] }, ..] } time ? time : null;
}
