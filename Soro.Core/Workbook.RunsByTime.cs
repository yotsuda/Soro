using Soro.Syntax;

namespace Soro;

// A pair of runs `by K`: how many runs its rows are by the time alone. A run is made by nearness in time, and `by K`
// makes one of each K: one outage written by two processes into two files, two seconds apart, was two rows, and the
// page counted them, "3 happenings", where there were 2. The count was right and what it was called was not, and
// nothing said that two of the rows stand within the gap of one another. Whether they are one thing or two is the
// writer's to say (downloads that go on side by side are two): so it is no finding, but a fact on the line of the
// pair, said only when the two numbers differ. Soro-Lab r127, DESIGN.md §11.432.
public sealed partial class Workbook
{
    /// <summary>
    /// Of a pair `run … gap G` with `by K` whose rows, were they not told apart by K, would be fewer runs: what the line
    /// of the pair says after its rows. Null: no such pair, or as many.
    /// </summary>
    internal string? RunsByTimeAlone(TableData pair)
    {
        // (Of the rows of the table named: of a pair with a `where`, those it keeps. What the pair says of itself is the pair's.)
        if (PairWritten(pair)?.Decl is not { PairRun: var (start, end, apart, _), PairBy: { Count: > 0 } keys } || pair.RowCount is < 2 or > 100_000) return null;
        if (pair.Find(start) is not { } began || pair.Find(end) is not { } ended) return null;
        Formula gapSaid;
        try { gapSaid = ExprParser.Parse(apart); }
        catch (SyntaxException) { return null; }
        if (Worked(gapSaid, new Ctx(null, 0, null, gapSaid, null)) is not SpanValue { S: var gap }) return null;
        var runs = new List<(DateTime From, DateTime To, int Row)>();
        for (int r = 0; r < pair.RowCount; r++)
            if (GetCell(pair, r, began) is DateTimeValue { T: var from } && GetCell(pair, r, ended) is DateTimeValue { T: var to }) runs.Add((from, to, r));
        if (runs.Count < 2) return null;
        runs.Sort((a, b) => a.From != b.From ? a.From.CompareTo(b.From) : a.Row.CompareTo(b.Row));
        // (A run that begins within the gap of where those before it have come to is one with them: between two rows of
        // a run there is no more than the gap, so a row that falls among them is within it of one of them.)
        int alone = 1, first = -1;
        var reached = runs[0].To;
        for (int i = 1; i < runs.Count; i++)
        {
            if (runs[i].From - reached <= gap) { if (first < 0) first = runs[i].Row; }
            else alone++;
            if (runs[i].To > reached) reached = runs[i].To;
        }
        if (first < 0) return null;
        string by = string.Join(", ", keys);
        return $"; by the time alone, without `by {by}`, {(alone == 1 ? "1 run" : $"{alone} runs")}: rows of different {by} are within `gap {apart.Trim()}` of one another (the first, the one that begins {Shown(pair, first, began)}), "
            + "one thing written by several or several things at one time";
    }
}
