namespace Soro;

// A pair of `gap … over usual` that keeps no row: why. `over usual` is a measure the book does not write (twenty times
// the usual time between the rows, a minute at least, of twenty rows or more), and of a check that runs every hour it
// is twenty hours: the pair had no row, the mark of its longest marked nothing ("finds no row"), and what `usual` came
// to was learnt from an overview asked beside it. Said with what the measure is here (the usual time, what is long
// against it, the longest there is and where), and the line that says a length. No finding of its own: a pair with no
// silence is an answer, and a book that means it would carry the finding for good. It is said where the empty pair is
// met: on its line among the tables, before the answer of a question that names it, and with SR254 of a mark or a
// value that picks a row of it. Soro-Lab r135, DESIGN.md §11.520.
public sealed partial class Workbook
{
    /// <summary>Of a pair of `gap … over usual` with no row (or the rows of one a `where` keeps): why it has none. Null: no such pair, or it has rows.</summary>
    public string? NoneOverUsual(TableData pair)
    {
        if (PairWritten(pair) is not { Decl: { PairGap: (var since, var until, null, _), SourceTable: { } from } decl } written
            || written.RowCount != 0 || !_tables.TryGetValue(from, out var source)) return null;
        string gap = $"{decl.KeptAs ?? decl.Name}_{since}_gap", by = string.Join(", ", decl.PairBy);
        if (source.Find(gap) == null) return null;
        // (Kept with what it read, as SR316's counts are.)
        lock (_units)
        {
            _asked = true;
            return Made(new LeafKey("none over usual", (gap, by), written.Name), new Green(gap, by, from, until), () =>
            {
                if (Evaluate($"count({written.Name})") is not NumberValue { N: 0 } || Evaluate($"count({from})") is not NumberValue { N: > 1 and var all }) return null;
                string apart = by.Length > 0 ? $", each {by} apart" : "", rhythm = by.Length > 0 ? $" where count({from} same {by}) >= {FewestRowsOfARhythm}" : "";
                string Length(string length) => $"`gap {since} to {until} over {length}` (or a value of the book, `value limit = {length}` and `over limit`, which a page can quote)";
                // (Too few to have a usual time: no row is long against none.)
                if (by.Length == 0 ? all < FewestRowsOfARhythm : Evaluate($"count({from}{rhythm})") is NumberValue { N: 0 })
                    return $"`over usual` of the {all:#,0} rows of '{from}'{apart}: too few to have a usual time between them (it is told by {FewestRowsOfARhythm} or more{(by.Length > 0 ? $" of one {by}" : "")}), so nothing is long against it. Say how long is long: {Length("1h")}";
                string longestOf = $"largest({from}{rhythm}, {gap})";
                if (Evaluate(longestOf) is not RowValue far || FindTable(far.Table) is not { } t || Evaluate($"{longestOf}.{gap}") is not SpanValue { S: var longest }) return null;
                // (The usual time of the rows the longest is among: of its `by`.)
                string its = by.Length == 0 ? "" : " where " + string.Join(" and ", decl.PairBy.Select(k => $"{k} = {longestOf}.{k}"));
                if (Evaluate($"median({from}.{gap}{its})") is not SpanValue { S: var usual }) return null;
                var twenty = TimeSpan.FromTicks(usual.Ticks * 20);
                var asked = twenty < TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : twenty;
                string said = $"no time between two rows of '{from}'{apart}{(by.Length > 0 ? "," : "")} is `over usual`: {SpanSaid(usual)} passes between them as a rule (the median{(by.Length > 0 ? $", of the {by} of the longest" : "")}), "
                    + $"long is twenty times that{(twenty < asked ? ", and a minute at least" : "")}, {SpanSaid(asked)}, and the longest is {SpanSaid(longest)}, after {PlaceName(t, far.Row) ?? RowLabel(t, far.Row)}. ";
                // (A length between the usual and the longest, where the longest stands out: half as long again, or more.)
                return longest.Ticks >= usual.Ticks * 3 / 2 && longest > TimeSpan.FromSeconds(2)
                    ? said + $"Where less than that is long, a length says so: {Length(LengthWritten(TimeSpan.FromTicks((usual.Ticks + longest.Ticks) / 2)))}"
                    : said + $"None stands out. A length says what is long: {Length("10min")}";
            });
        }
    }

    // A length as a formula writes it, in one unit, the nearest: 90min, 3h, 2d.
    static string LengthWritten(TimeSpan s) =>
        s.TotalDays >= 2 ? $"{Math.Round(s.TotalDays):0}d" : s.TotalHours >= 2 ? $"{Math.Round(s.TotalHours):0}h" : s.TotalMinutes >= 2 ? $"{Math.Round(s.TotalMinutes):0}min" : $"{Math.Max(1, Math.Round(s.TotalSeconds)):0}s";

    // The same of the pairs a question names, before its answer.
    IEnumerable<string> NoneOverUsualBy(string question)
    {
        if (!Tables.Any(t => t.Decl.PairGap is (_, _, null, _))) yield break;
        foreach (var t in Tables)
            if (t.RowCount == 0 && System.Text.RegularExpressions.Regex.IsMatch(question, $@"(?<![\p{{L}}\p{{Nd}}_]){System.Text.RegularExpressions.Regex.Escape(t.Name)}(?![\p{{L}}\p{{Nd}}_])") && NoneOverUsual(t) is { } none)
                yield return $"'{t.Name}' has no row: {none}";
    }
}
