namespace Soro;

// The kinds of row at Warn and above that are written together: one thing that happened, said in several lines (a
// call that fails says so as it leaves each function it is in, `Leaving GetNodeAttribute()`, `Leaving
// DownloadUpdateXml()`, …, all within a thousandth of a second). The commonest kinds list each line as a kind of its
// own, and a session counted "242 rows" of what had happened 45 times; sorting them, it took them by their writer
// alone, which takes whatever else that writer says at that level. Said under those kinds: which of them come
// together, how many times, and that the times are what to count (`pair … run … gap`, which the grammar has: no
// second way to say it was added). Soro-Lab r123, DESIGN.md §11.425.
public sealed partial class Workbook
{
    /// <summary>How far apart in time two rows of a file may be to be written together.</summary>
    const long TogetherWithin = 10 * TimeSpan.TicksPerMillisecond;
    /// <summary>The most kinds looked at, the commonest; and the fewest times kinds are together for it to be said.</summary>
    const int MostKindsTogether = 60, FewestTimesTogether = 3;

    // `times` and `fileOf` by the place among `rows`. Null: nothing to say, or what the rows say is masked.
    string? WrittenTogether(TableData t, IReadOnlyList<int> rows, long[] times, int[] fileOf, Column message, Column level, Column? writer, Column time)
    {
        int warn = LevelRank("Warn") ?? 0;
        var grave = new List<(int File, long At, int Order, string Kind)>();
        for (int i = 0; i < rows.Count; i++)
        {
            if (times[i] == long.MinValue || GetCell(t, rows[i], level) is not TextValue { S: var l } || LevelRank(l) is not { } rank || rank < warn) continue;
            if (GetCell(t, rows[i], message) is not TextValue text) continue;
            if (Shown(text, message.Name, t) is not { } shown || shown == Masked) return null;
            Alive();
            string who = writer != null && GetCell(t, rows[i], writer) is TextValue { S: var w } ? w + ": " : "";
            grave.Add((fileOf[i], times[i], i, who + Shape(FirstLine(shown))));
        }
        // Each time: the rows of one file with no more than that between one and the next. Which times each kind is in.
        var timesOf = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var rowsOf = new Dictionary<string, int>(StringComparer.Ordinal);
        int count = 0;
        foreach (var file in grave.GroupBy(g => g.File))
        {
            long before = long.MinValue;
            foreach (var (_, at, _, kind) in file.OrderBy(g => g.At).ThenBy(g => g.Order))
            {
                if (before == long.MinValue || at - before > TogetherWithin) count++;
                before = at;
                if (!timesOf.TryGetValue(kind, out var its)) timesOf[kind] = its = [];
                if (its.Count == 0 || its[^1] != count) its.Add(count);
                rowsOf[kind] = rowsOf.GetValueOrDefault(kind) + 1;
            }
        }
        // A kind with the kinds that are written only when it is, each a quarter as often at least (not the one line a
        // common kind has beside it now and then), the commonest first; a kind is of one such group.
        var kinds = timesOf.Where(k => k.Value.Count >= FewestTimesTogether).OrderByDescending(k => k.Value.Count).ThenByDescending(k => rowsOf[k.Key]).ThenBy(k => k.Key, StringComparer.Ordinal).Take(MostKindsTogether).ToList();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var groups = new List<(List<string> Kinds, int Times, int Rows)>();
        foreach (var (kind, its) in kinds)
        {
            if (!taken.Add(kind)) continue;
            var whole = its.ToHashSet();
            var with = kinds.Where(k => !taken.Contains(k.Key) && k.Value.Count * 4 >= its.Count && k.Value.All(whole.Contains)).Select(k => k.Key).ToList();
            if (with.Count == 0) continue;
            taken.UnionWith(with);
            groups.Add(([kind, .. with], its.Count, rowsOf[kind] + with.Sum(k => rowsOf[k])));
        }
        if (groups.Count == 0) return null;
        static string Short(string kind) => kind.Length > 70 ? kind[..69] + "…" : kind;
        var said = groups.OrderByDescending(g => g.Rows).Take(3).Select(g =>
            $"  {g.Rows:#,0} rows of {g.Kinds.Count} kinds, {g.Times:#,0} times: {string.Join("; ", g.Kinds.Take(3).Select(k => $"{Short(k)} ({rowsOf[k]:#,0})"))}{(g.Kinds.Count > 3 ? $"; and {g.Kinds.Count - 3} more" : "")}");
        string file1 = t.Columns.FirstOrDefault(c => c.Decl?.Formula?.Text.Trim() is "file()" or "path()")?.Name is { } own ? $" same {own}" : "";
        return "Written together, one thing each time it happens (rows of one file no more than 10 ms from the next):\n" + string.Join("\n", said) + "\n"
            + $"Count the times, not the rows: a `subset` of them, `pair episodes from SUBSET` with `run began to ended gap 10ms` under it, and `count(episodes)`. "
            + $"The subset by what the rows say, not by their writer alone, which takes whatever else it writes at that level: the one that names the thing (`{message.Name} has \"…\"`), and those about it, `any(THAT around this within 10ms{file1})`.";
    }

    // The rows that name no id and stand among the rows of one: see OfOneThing. Of each file, a row without the id
    // between a row of an id and the next row with one, which is of the same. By kind (the shape of its first line): those
    // of which nine rows in ten stand so.
    // `Writers`: the writers of those rows, where each of them writes its rows without an id so, nine in ten (the rows
    // are then told from the rest by their writer); null: there is no column of the writer, or a writer of them writes
    // other rows too.
    // `Between`, of a kind: how many of its rows stand between two rows of one id. The rest stand where the id before
    // and the id after are not one (or none is after): whose those are is not told by where they stand (§11.433).
    (List<(string Kind, int Rows, int Between)> Kinds, List<string>? Writers) AmongOneThing(TableData t, IReadOnlyList<int> rows, Column message, Column? ofFile, Column? writer, string named)
    {
        var last = new Dictionary<string, (string Id, List<(string Kind, string Who)> Since)>(StringComparer.Ordinal);
        var stood = new Dictionary<string, (int Among, int All)>(StringComparer.Ordinal);
        var stoodBy = new Dictionary<string, (int Among, int All)>(StringComparer.Ordinal);
        var writersOf = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        void Counted((string Kind, string Who) row, bool among)
        {
            var was = stood.GetValueOrDefault(row.Kind);
            stood[row.Kind] = (was.Among + (among ? 1 : 0), was.All + 1);
            was = stoodBy.GetValueOrDefault(row.Who);
            stoodBy[row.Who] = (was.Among + (among ? 1 : 0), was.All + 1);
            if (!writersOf.TryGetValue(row.Kind, out var its)) writersOf[row.Kind] = its = new(StringComparer.Ordinal);
            if (its.Count < 8) its.Add(row.Who);
        }
        foreach (int r in rows)
        {
            if (GetCell(t, r, message) is not TextValue { S: var s }) continue;
            string line = FirstLine(s), file = ofFile != null && GetCell(t, r, ofFile) is TextValue { S: var f } ? f : "";
            var m = line.AsSpan().IndexOfAny('(', '[') < 0 ? null : NamedById().Match(line);
            string? id = m is { Success: true } && m.Groups["name"].Value + m.Groups["open"].Value == named ? m.Groups["id"].Value : null;
            if (id == null)
            {
                var row = (Shape(line), writer != null && GetCell(t, r, writer) is TextValue { S: var w } ? w : "");
                if (last.TryGetValue(file, out var before) && before.Since.Count < 10_000) before.Since.Add(row);
                else Counted(row, false);
                continue;
            }
            if (last.TryGetValue(file, out var had))
                foreach (var row in had.Since) Counted(row, had.Id == id);
            last[file] = (id, []);
        }
        foreach (var (_, since) in last.Values)
            foreach (var row in since) Counted(row, false);
        List<(string Kind, int Rows, int Between)> kinds = [.. stood.Where(k => k.Value.All >= FewestRowsOfThings && k.Value.Among * 10 >= k.Value.All * 9).OrderByDescending(k => k.Value.All).Select(k => (k.Key, k.Value.All, k.Value.Among))];
        var who = kinds.SelectMany(k => writersOf[k.Kind]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        bool told = writer != null && who.Count is > 0 and <= 4 && who.All(w => w.Length > 0 && stoodBy[w] is var by && by.Among * 10 >= by.All * 9
            && Shown(new TextValue(w), writer.Name, t) is { } shown && shown != Masked);
        return (kinds, told ? who : null);
    }
}
