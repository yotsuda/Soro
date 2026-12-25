using System.Text;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    // `TABLE overview`: what a log is looked at for first, in one answer (DESIGN.md §11.145). Who wrote, from when to
    // when; how often each writes, and where it was silent for long against that; how grave; the commonest kinds of row.
    // Each session put these together from three or four questions of its own, with a gap of ten minutes guessed for
    // "a run", and what went wrong for others came mostly of leaving one out.
    internal static readonly Regex OverviewQuery = new(@"^([\p{L}_][\p{L}\p{Nd}_]*)\s+overview$", RegexOptions.CultureInvariant);

    /// <summary>The most values a column has for its values to be writers (a source, a service, a version), not what each row says.</summary>
    const int MostWriters = 80;
    const int MostWriterRows = 60, MostSilences = 8;
    // Of files a run each, whether only the latest are left, so that the first row of a kind is the oldest kept and not
    // when it began: as many files of one kind as of another, whose oldest are of very different days (written together,
    // they would begin together); or the first row of a file names a file of the very shape of these that is not among
    // them (`Removing old logfile : …`), in whatever language. Null: neither. (15 files of each of three kinds, from
    // October and from December: "the first StandaloneUpdate" was seen to be none by the session itself. Soro-Lab r112,
    // DESIGN.md §11.408. A log written in turn, `.previous`, has SR288.)
    string? OnlyTheLatest(TableData t, IReadOnlyList<int> rows, long[] times, long over, Column ofFile, List<Column> kinds, IReadOnlyList<Column> columns)
    {
        var firstOf = new Dictionary<string, (long At, int Row)>(PathComparer);
        var ofKind = new Dictionary<string, HashSet<string>>();
        for (int i = 0; i < rows.Count; i++)
        {
            if (times[i] == long.MinValue || GetCell(t, rows[i], ofFile) is not TextValue { S: var file }) continue;
            if (firstOf.TryGetValue(file, out var had)) { if (times[i] < had.At) firstOf[file] = (times[i], rows[i]); continue; }
            firstOf[file] = (times[i], rows[i]);
            string kind = string.Join(", ", kinds.Select(k => GetCell(t, rows[i], k) is TextValue { S: var s } ? s : ""));
            if (!ofKind.TryGetValue(kind, out var files)) ofKind[kind] = files = new(PathComparer);
            files.Add(file);
        }
        const int FewestKept = 5;
        var alike = ofKind.Where(k => k.Value.Count >= FewestKept).GroupBy(k => k.Value.Count).Where(g => g.Count() > 1).OrderByDescending(g => g.Count()).FirstOrDefault(g =>
        {
            var begun = g.Select(k => k.Value.Min(f => firstOf[f].At)).ToList();
            return (begun.Max() - begun.Min()) * 20 > over;
        });
        static string Shape(string name) => Regex.Replace(name, @"\d+", "0");
        var names = firstOf.Keys.Select(f => f.Replace('\\', '/').Split('/')[^1]).ToHashSet(PathComparer);
        var shapes = names.Select(Shape).ToHashSet(PathComparer);
        (string Name, int Row)? gone = null;
        foreach (var (_, row) in firstOf.Values.OrderBy(f => f.At))
        {
            foreach (var c in columns)
                if (!ReferenceEquals(c, ofFile) && GetCell(t, row, c) is TextValue { S: var said })
                    foreach (Match named in Regex.Matches(said, @"[^\\/\s""'<>|:*?]+\.[A-Za-z]\w{0,5}\b"))
                        if (!names.Contains(named.Value) && shapes.Contains(Shape(named.Value))) gone ??= (named.Value, row);
            if (gone != null) break;
        }
        if (alike == null && gone == null) return null;
        return $"Only the latest files are kept, it seems: {(alike == null ? "" : $"{alike.Key} of each of {string.Join(", ", alike.Select(k => k.Key))}, whose oldest are of different days")}"
            + $"{(alike != null && gone != null ? "; and " : "")}{(gone is var (name, at) ? $"{PlaceName(t, at) ?? RowLabel(t, at)}, the first row of its file, names {name}, which is not among them" : "")}. "
            + "The first row of a kind is then the oldest left, not when it began: say so, and do not count from it (\"since …\", \"the first time\").";
    }

    /// <summary>The fewest rows of a writer for it to have a usual time between them (here, and for `gap … over usual` of a pair).</summary>
    internal const int FewestRowsOfARhythm = 20;

    // Whether a table's rows are events of logs of Windows events (`from "*.evtx"`, or a table made of one).
    static bool EventsOf(TableData t)
    {
        for (var of = t; of != null; of = of.Source)
            if (of.Files.Count > 0) return of.Files.All(f => Evtx.Is(Packed.Shown(f)));
        return false;
    }

    // What the overview has seen of a column's cells.
    sealed class ColumnSeen
    {
        public readonly HashSet<string> Seen = [];
        public long Length;
        public int Texts, Holds;
        public bool AllText = true, Done;
    }

    string? Overview(string text, int maxRows)
    {
        if (OverviewQuery.Match(text.Trim()) is not { Success: true } asked || FindTable(asked.Groups[1].Value) is not { } t) return null;
        if (t.Decl.IsPivot) return No($"'{t.Name}' is a pivot, a summary already: an overview is of the rows of a log (`{t.Source?.Name ?? "TABLE"} overview`).");
        if (TimeOf(t) is not { } time) return No($"'{t.Name}' has no column of times: an overview is of rows at moments (a log). Say the column with `time COLUMN` under the table.");
        var rows = Listed(t);
        if (rows.Count == 0) return $"{t.Name}: no rows";
        var masked = MaskOf(t).Columns;

        // What the columns hold, of the columns shown that are not masked: how many values (as far as it matters), whether
        // they are levels, and how long their texts are.
        AllCellsOf(t, time);
        var columns = t.Shown.Where(c => !ReferenceEquals(c, time) && !masked.Contains(c.Name)).ToList();
        // A log of Windows events says by its columns what each is (DESIGN.md §11.331): who wrote is the log and the
        // machine, what kind of row by its provider and its number, how grave by Level. Not who ran it (UserId, a SID
        // each, was a writer of its own), nor what an event holds (`Json`, a column of ten rows of 23,280, was "what
        // each row says").
        var provider = EventsOf(t) ? t.Find("ProviderName") : null;
        var eventId = provider != null ? t.Find("Id") : null;
        if (eventId != null) columns = [.. columns.Where(c => c.Name is "LogName" or "MachineName" or "Level")];
        var values = new Dictionary<Column, HashSet<string>>();
        var lengths = new Dictionary<Column, double>();
        var filled = new Dictionary<Column, int>();
        // (Row by row, each row's cells together: a file is read a window of rows at a time, and column by column the
        // windows were read again for each column. Of two logs of Windows events, 473 columns, it took 72 seconds.)
        var looked = columns.Select(_ => new ColumnSeen()).ToArray();
        foreach (int r in rows)
        {
            for (int i = 0; i < columns.Count; i++)
            {
                var l = looked[i];
                if (l.Done) continue;
                var v = GetCell(t, r, columns[i]);
                if (v is EmptyValue) continue;
                l.Holds++;
                if (v is not TextValue { S: var s }) { l.AllText = false; l.Done = true; continue; }
                if (l.Texts < 500) { l.Length += s.Length; l.Texts++; }
                if (l.Seen.Count <= MostWriters) l.Seen.Add(s);
                // (Of too many values to be writers or levels, and its length known: what more it holds says no more.
                // How many rows it fills is asked of a writer alone.)
                else if (l.Texts >= 500) l.Done = true;
            }
        }
        for (int i = 0; i < columns.Count; i++)
        {
            var l = looked[i];
            if (!l.AllText || l.Texts == 0) continue;
            values[columns[i]] = l.Seen;
            lengths[columns[i]] = (double)l.Length / l.Texts;
            filled[columns[i]] = l.Holds;
        }
        // (A column of levels: most of what it holds are levels, though a writer has one of its own, `VERBOSE1`.)
        var level = columns.FirstOrDefault(c => values.TryGetValue(c, out var of) && of.Count is > 0 and <= MostWriters && of.Count(IsLevel) * 2 >= of.Count && of.Any(IsLevel));
        // Who wrote: the columns of a few values, the fewest first, as many as leave the writers few enough to list.
        var keys = new List<Column>();
        int writers = 1;
        // (Not a column that says something else on nearly every row: of a log of sixteen lines, what each said.)
        // (Nor one most rows leave empty: a column one source of fifty fills told of that source, and of "the rest" as one
        // writer silent ten thousand times. DESIGN.md §11.149.)
        foreach (var c in columns.Where(c => !ReferenceEquals(c, level) && values.TryGetValue(c, out var of) && of.Count is >= 2 and <= MostWriters && of.Count * 5 <= rows.Count && filled[c] * 2 >= rows.Count).OrderBy(c => values[c].Count))
        {
            if (keys.Count == 3 || writers * values[c].Count > 400) break;
            keys.Add(c);
            writers *= values[c].Count;
        }
        // A log written in sections (`start`): a row is a section, and what a `find` took of it, how it ended, is no
        // writer of it. Who wrote is its file, when a column says that (`stem()`, `file()`, `source()`), else no one
        // apart; and its kinds are by what its first line names, its title. (`SUCCESS, setupapi.dev` and `FAILURE,
        // setupapi.dev` were two writers, each silent while the other wrote; and the kinds of 1,575 sections were two,
        // by the line of their time. DESIGN.md §11.155.)
        // (Of the table itself, the one it is made of, or the ones it puts together when all of them are so.)
        var sectioned = new[] { t, t.Source }.FirstOrDefault(x => x != null && x.Decl.Sections.Contains("\tstart"))?.Decl
            ?? (t.Decl.Parts.Count > 0 && t.Decl.Parts.Select(p => p.IsFile ? null : FindTable(p.Source)).ToList() is var parts && parts.All(p => p != null && p.Decl.Sections.Contains("\tstart")) ? parts[0]!.Decl : null);
        Column? title = sectioned?.Pattern is { } begun && PatternRows.Names(begun) is [var named, ..] ? t.Find(named) : null;
        if (sectioned != null)
        {
            keys = [.. keys.Where(k => k.Decl?.Formula is { } f && Regex.IsMatch(f.Text.Trim(), @"^(?:file|stem|series|source|folder|path)\(\)$"))];
            if (keys.Count == 0 && columns.FirstOrDefault(c => c.Decl?.Formula is { } f && Regex.IsMatch(f.Text.Trim(), @"^(?:file|stem|series|source)\(\)$") && values.TryGetValue(c, out var of) && of.Count is >= 2 and <= MostWriters) is { } from) keys.Add(from);
        }
        // (In the order the table has them: its source before who of it wrote, and that before its version.)
        keys = [.. keys.OrderBy(k => t.Columns.IndexOf(k))];
        // (How often one writes is of the writer whatever its version: a service that stopped at one version and came
        // back at the next was silent between them, which two writers of a version each do not show.)
        var writing = keys.Where(k => !values[k].All(v => Regex.IsMatch(v, @"^v?\d+(\.\d+)+$"))).ToList();
        // What each row says: the column of many values whose texts are the longest.
        var message = eventId != null ? null : title ?? columns.Where(c => values.TryGetValue(c, out var of) && of.Count > 1 && !ReferenceEquals(c, level) && !keys.Contains(c)).OrderByDescending(c => lengths[c]).FirstOrDefault();

        var times = new long[rows.Count];
        long first = long.MaxValue, last = long.MinValue;
        for (int i = 0; i < rows.Count; i++)
        {
            times[i] = GetCell(t, rows[i], time) is DateTimeValue { T: var at } ? at.Ticks : long.MinValue;
            if (times[i] == long.MinValue) continue;
            first = Math.Min(first, times[i]);
            last = Math.Max(last, times[i]);
        }
        if (last == long.MinValue) return $"{t.Name}: no row has a time in '{time.Name}'";
        string At(long ticks) => Format(new DateTimeValue(new DateTime(ticks)));
        string Place(int row) => PlaceName(t, row) ?? RowLabel(t, row);
        // (To the thousandth of a second, and no less than one.)
        static string Usual(long ticks) => ticks == 0 ? "at once" : SpanSaid(new TimeSpan(Math.Max(1, (long)Math.Round(ticks / (double)TimeSpan.TicksPerMillisecond)) * TimeSpan.TicksPerMillisecond));
        // (A question of its own, as it would be asked: what it masks and how it says a cell are the same.)
        string Part(string question)
        {
            string said = Asked(question, Math.Max(maxRows, 15), places: false).Replace("\r\n", "\n");
            int book = said.IndexOf("\nIn the book", StringComparison.Ordinal);
            return (book >= 0 ? said[..book] : said).TrimEnd();
        }

        var sb = new StringBuilder();
        sb.AppendLine($"{t.Name}: {rows.Count:#,0} rows from {At(first)} to {At(last)} ({SpanSaid(new TimeSpan(last - first))}), by {time.Name}.");
        string by = string.Join(", ", keys.Select(k => k.Name));
        // (Where the clock its times are written by is said, when its files tell one the book does not read them by: see ClockSaid.)
        int clockAt = sb.Length;

        // The files, when their names say what each is (`filename "{種類}_{開始:datetime …}_{pid:int}.log"`): each a run of
        // what wrote it, and the runs by what their names say, before who wrote. A session asked it of each file itself,
        // `by 元`, to say "every StandaloneUpdate's run": the book's own words for it were not said. Soro-Lab r94,
        // DESIGN.md §11.357.
        if (new[] { t, t.Source }.FirstOrDefault(x => x?.Decl.FileName != null)?.Decl.FileName is { } nameSays
            && t.Columns.FirstOrDefault(c => c.Decl?.Formula?.Text.Trim() is "file()" or "path()") is { } ofFile
            && Regex.Matches(nameSays, @"\{\s*([^{}:]+?)\s*(?::[^{}]*)?\}").Select(m => t.Find(m.Groups[1].Value)).Where(c => c != null && values.ContainsKey(c)).Select(c => c!.Name).ToList() is { Count: > 0 } kinds)
        {
            string graver = level != null && values[level].Any(v => v.Equals("Warn", StringComparison.OrdinalIgnoreCase)) ? $", warnOrMore = count(where {level.Name} >= \"Warn\")" : "";
            string ofKinds = string.Join(", ", kinds);
            sb.AppendLine();
            sb.AppendLine($"## The files, each a run (by {ofKinds}, of their names)");
            sb.AppendLine(Part($"{t.Name} show files = countDistinct({ofFile.Name}), earliest = min({time.Name}), latest = max({time.Name}), n = count(){graver} by {ofKinds} sort earliest"));
            sb.AppendLine($"Each file a row, kept in the book: `pivot sessions from {t.Name}` with `rows {ofFile.Name}, {ofKinds}`, `col earliest = min({time.Name})`, `col n = count()`, a count of the rows of a subset, `col failed = count(where failed)`; "
                + $"then of every run of one kind, `check all(sessions where {kinds[0]} = \"…\", failed > 0)`.");
            if (OnlyTheLatest(t, rows, times, last - first, ofFile, [.. kinds.Select(k => t.Find(k)!)], columns) is { } kept) sb.AppendLine(kept);
        }

        if (keys.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"## Who wrote, and when (by {by})");
            sb.AppendLine(Part($"{t.Name} show earliest = min({time.Name}), latest = max({time.Name}), n = count() by {by} sort earliest top {MostWriterRows}"));
        }

        // How often each writes, and where it was silent for long against that. A silence: twenty times the usual
        // time between its rows, and a minute at least. (Of the writers with rows enough to have a usual time.)
        var ofWriter = new Dictionary<string, List<int>>();
        // (What its columns hold, for a condition that says it: `元 = "robot" and 発信 = "Svc"`.)
        var valuesOf = new Dictionary<string, string[]>();
        for (int i = 0; i < rows.Count; i++)
        {
            if (times[i] == long.MinValue) continue;
            string who = writing.Count == 0 ? t.Name : string.Join(", ", writing.Select(k => GetCell(t, rows[i], k) is TextValue { S: var s } ? s : ""));
            if (!ofWriter.TryGetValue(who, out var its))
            {
                ofWriter[who] = its = [];
                valuesOf[who] = [.. writing.Select(k => GetCell(t, rows[i], k) is TextValue { S: var s } ? s : "")];
            }
            its.Add(i);
        }
        // The file each row is of, and when each file's first and last rows are. A log written a file a run (a task that
        // runs twice a day and writes a file each time, its process in the name) is silent between its files, and those
        // silences, the time it was not running, were the most and the longest said: 275 of one writer, "nobody wrote"
        // 306 times, and a session took the twelve hours before a failure for a sleep, which was the usual time between
        // two runs. A time nobody wrote that begins at the last row of a file and ends at the first of another is the time
        // between files, said apart; a writer's silence that it holds is no silence of the writer. Soro-Lab r82,
        // DESIGN.md §11.336.
        var fileOf = new int[rows.Count];
        var fileIds = new Dictionary<string, int>(StringComparer.Ordinal);
        var fileFirst = new List<long>();
        var fileLast = new List<long>();
        for (int i = 0; i < rows.Count; i++)
        {
            fileOf[i] = -1;
            if (times[i] == long.MinValue || Under(t, rows[i]) is not ({ } under, var at, _) || RowPlace(under, at) is not var (file, _)) continue;
            if (!fileIds.TryGetValue(file, out int id)) { fileIds[file] = id = fileFirst.Count; fileFirst.Add(times[i]); fileLast.Add(times[i]); }
            fileOf[i] = id;
            fileFirst[id] = Math.Min(fileFirst[id], times[i]);
            fileLast[id] = Math.Max(fileLast[id], times[i]);
        }
        if (ClockSaid(t, time, fileIds.Select(f => (f.Key, fileLast[f.Value]))) is { } clock) sb.Insert(clockAt, clock + Environment.NewLine);
        // The times nobody wrote, a minute at least, in their order; each between files or not.
        var quiet = new List<(long From, long To, int FromAt, int ToAt, bool Between)>();
        {
            var order = Enumerable.Range(0, rows.Count).Where(i => times[i] != long.MinValue).OrderBy(i => times[i]).ThenBy(i => i).ToList();
            for (int k = 1; k < order.Count; k++)
            {
                int a = order[k - 1], b = order[k];
                if (times[b] - times[a] < TimeSpan.TicksPerMinute) continue;
                bool between = fileIds.Count > 1 && fileOf[a] >= 0 && fileOf[b] >= 0 && fileOf[a] != fileOf[b] && times[a] == fileLast[fileOf[a]] && times[b] == fileFirst[fileOf[b]];
                quiet.Add((times[a], times[b], a, b, between));
            }
        }
        var quietStarts = quiet.Select(q => q.From).ToArray();
        bool runs = quiet.Any(q => q.Between);
        // How much of the time from one moment to another nobody wrote (of the times between files alone, or of all), and
        // the longest of those times in it.
        (long Covered, int Widest) Quiet(long from, long to, bool between)
        {
            long covered = 0;
            int widest = -1;
            int q = Array.BinarySearch(quietStarts, from);
            if (q < 0) q = Math.Max(0, ~q - 1);
            for (; q < quiet.Count && quiet[q].From < to; q++)
            {
                if (between && !quiet[q].Between) continue;
                long over = Math.Min(to, quiet[q].To) - Math.Max(from, quiet[q].From);
                if (over <= 0) continue;
                covered += over;
                if (widest < 0 || over > Math.Min(to, quiet[widest].To) - Math.Max(from, quiet[widest].From)) widest = q;
            }
            return (covered, widest);
        }
        var silences = new List<(string Who, long Gap, int From, int To, long Usual)>();
        int ofRuns = 0;   // the writers' silences that were the time between files
        var rhythm = new List<(string Who, int Rows, long Usual, int Silent, long Longest, long Last, int Days)>();
        // A writer in bursts: its usual time between rows is a moment, and it waits a minute or more between them, five
        // times at least (a task woken every twelve hours that writes for a few seconds). Every wait is a silence
        // against the moment; the usual wait is said beside it, the median of those of a minute or more, for a silence to
        // be held against. ("FSManagerImpl was silent for a day" was taken for something
        // that happened: it wrote a burst a day. Soro-Lab r85, DESIGN.md §11.339.)
        var bursts = new Dictionary<string, long>();
        foreach (var (who, its) in ofWriter)
        {
            if (its.Count < FewestRowsOfARhythm) continue;
            its.Sort((a, b) => times[a] != times[b] ? times[a].CompareTo(times[b]) : a.CompareTo(b));
            var gaps = new long[its.Count - 1];
            for (int k = 1; k < its.Count; k++) gaps[k - 1] = times[its[k]] - times[its[k - 1]];
            var sorted = (long[])gaps.Clone();
            Array.Sort(sorted);
            // (The median as `median()` has it: what a pair's `gap … over usual` counts by is the same.)
            long usual = sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
            long threshold = Math.Max(usual * 20, TimeSpan.TicksPerMinute);
            int silent = 0;
            long longest = 0;
            for (int k = 0; k < gaps.Length; k++)
            {
                if (gaps[k] >= threshold && runs && gaps[k] - Quiet(times[its[k]], times[its[k + 1]], between: true).Covered < threshold) { ofRuns++; continue; }
                longest = Math.Max(longest, gaps[k]);
                if (gaps[k] < threshold) continue;
                silent++;
                silences.Add((who, gaps[k], its[k], its[k + 1], usual));
            }
            rhythm.Add((who, its.Count, usual, silent, longest, times[its[^1]], its.Select(i => times[i] / TimeSpan.TicksPerDay).Distinct().Count()));
            if (usual * 20 < TimeSpan.TicksPerMinute && gaps.Where(g => g >= TimeSpan.TicksPerMinute).Order().ToList() is { Count: >= 5 } waits)
                bursts[who] = waits.Count % 2 == 1 ? waits[waits.Count / 2] : (waits[waits.Count / 2 - 1] + waits[waits.Count / 2]) / 2;
        }
        if (rhythm.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## How often each writes, and its silences");
            sb.AppendLine("(usual: the median time between its rows. A silence: twenty times that, and a minute at least. A writer that writes only when something is wrong is silent while all is well: read the rows about a silence before calling it an outage.)");
            if (bursts.Count > 0) sb.AppendLine("(bursts … apart: it writes many rows at once and then waits a minute or more, and this is the median of those waits. Each wait is a silence against `at once`: one about as long is its rhythm, not a stop.)");
            // (Of sections, on how many days each wrote: they are written many at once, when something is installed, and
            // the usual time between them, 16ms, said nothing of a log written on 40 days of 980. DESIGN.md §11.163.)
            if (sectioned != null) sb.AppendLine("(Sections are written many at once: `days` is on how many days it wrote any, and says more of it than `usual`.)");
            string Ended(long at, long usual) => last - at >= Math.Max(usual * 20, TimeSpan.TicksPerMinute) ? $"{At(at)} ({SpanSaid(new TimeSpan(last - at))} before the end)" : "to the end";
            // (Writers silent alike, as many silences, as long the longest, the last row in the same second, are one line:
            // those a program writes once each time it starts. Forty-three such were a line each, all "10, 27d, 5d 2h
            // before the end", and what told them apart was further down. Soro-Lab r75.)
            var lines = rhythm.OrderByDescending(r => r.Rows)
                .GroupBy(r => (r.Silent, Longest: r.Longest == 0 ? "" : SpanSaid(new TimeSpan(r.Longest)), Second: r.Last / TimeSpan.TicksPerSecond, End: Ended(r.Last, r.Usual) == "to the end"))
                .SelectMany(g => g.Count() < 3
                    ? g.Select(r => (string[])
                    [
                        r.Who, r.Rows.ToString("#,0"), .. sectioned != null ? [r.Days.ToString("#,0")] : Array.Empty<string>(), Usual(r.Usual) + (bursts.TryGetValue(r.Who, out var apart) ? $", bursts {SpanSaid(new TimeSpan(apart))} apart" : ""), r.Silent.ToString("#,0"),
                        g.Key.Longest, Ended(r.Last, r.Usual),
                    ])
                    : [(string[])
                    [
                        $"{g.First().Who} and {g.Count() - 1} more", Range(g.Select(r => r.Rows), n => n.ToString("#,0")), .. sectioned != null ? [Range(g.Select(r => r.Days), n => n.ToString("#,0"))] : Array.Empty<string>(),
                        Range(g.Select(r => r.Usual), Usual), g.Key.Silent.ToString("#,0"), g.Key.Longest, Ended(g.Max(r => r.Last), g.Min(r => r.Usual)),
                    ]])
                .Take(MostWriterRows).ToList();
            static string Range<T>(IEnumerable<T> of, Func<T, string> said) where T : IComparable<T> =>
                of.Min()! is var low && of.Max()! is var high && low.CompareTo(high) == 0 ? said(low) : $"{said(low)}…{said(high)}";
            string[] names = [writing.Count == 0 ? "table" : string.Join(", ", writing.Select(k => k.Name)), "rows", .. sectioned != null ? ["days"] : Array.Empty<string>(), "usual", "silences", "longest", "last row"];
            var widths = names.Select((h, c) => Math.Max(TextReport.Width(h), lines.Max(l => TextReport.Width(l[c])))).ToArray();
            string Line(string[] cells) => "  " + string.Join("  ", cells.Select((cell, c) => cell + new string(' ', widths[c] - TextReport.Width(cell)))).TrimEnd();
            sb.AppendLine(Line(names));
            foreach (var l in lines) sb.AppendLine(Line(l));
            if (ofRuns > 0)
            {
                // (How long the times between files are, as a few lengths: of a task run twice a day, `12h` and `9h 41m` again
                // and again, which a session read as a sleep before a failure.)
                var apart = quiet.Where(q => q.Between).ToList();
                var between = apart.Select(q => q.To - q.From).Order().ToList();
                long median = between.Count % 2 == 1 ? between[between.Count / 2] : (between[between.Count / 2 - 1] + between[between.Count / 2]) / 2;
                var widest = apart.MaxBy(q => q.To - q.From);
                sb.AppendLine();
                // (That they are counted out of the silences, by how many, was read twice and not understood. Soro-Lab r100.)
                sb.AppendLine($"Between files ({apart.Count:#,0} {(apart.Count == 1 ? "time" : "times")}; {fileIds.Count:#,0} files): one file had ended and the next had not begun. If a file is one run, nothing was running then: not counted as a silence. "
                    + $"The usual time between files {SpanSaid(new TimeSpan(median))}, from {SpanSaid(new TimeSpan(between[0]))} to {SpanSaid(new TimeSpan(between[^1]))}; the longest from {At(widest.From)} at {Place(rows[widest.FromAt])} to {At(widest.To)} at {Place(rows[widest.ToAt])}.");
            }
            if (silences.Count > 0)
            {
                // A silence of every writer at once is the log's, not one writer's: the machine off, the program not
                // running. Of forty writers that stop together when the PC is off, the longest silences were the same
                // eleven days eight times, and 23,323 of them hid the one silence of a writer while the others wrote.
                // Those whose time with others writing is less than a silence of its own (twenty times its usual, a
                // minute at least) are said once, as the times nobody wrote; the others after them. Soro-Lab r67,
                // DESIGN.md §11.301.
                var together = new List<(long Gap, int From, int To, int Writers)>();
                var alone = silences;
                if (ofWriter.Count > 1)
                {
                    var writersIn = new int[quiet.Count];
                    alone = [];
                    foreach (var s in silences)
                    {
                        var (covered, widest) = Quiet(times[s.From], times[s.To], between: false);
                        if (widest >= 0 && s.Gap - covered < Math.Max(s.Usual * 20, TimeSpan.TicksPerMinute)) writersIn[widest]++;
                        else alone.Add(s);
                    }
                    // (The times between files are said above, the longest of them too: here those within the files. Of 297
                    // times, the longest was the one "Between files" had just said, and the count was read as the times
                    // between runs, which were 19. Soro-Lab r90, DESIGN.md §11.346.)
                    for (int q = 0; q < quiet.Count; q++)
                        if (writersIn[q] > 0 && !(ofRuns > 0 && quiet[q].Between)) together.Add((quiet[q].To - quiet[q].From, quiet[q].FromAt, quiet[q].ToAt, writersIn[q]));
                }
                if (together.Count > 0)
                {
                    int ofThem = silences.Count - alone.Count, betweenFiles = ofRuns > 0 ? quiet.Count(q => q.Between) : 0;
                    sb.AppendLine();
                    sb.AppendLine(betweenFiles > 0
                        ? $"Nobody wrote within a file ({together.Count:#,0} {(together.Count == 1 ? "time" : "times")}, every writer silent at once, not counting the {betweenFiles:#,0} between files), the longest:"
                        : $"Nobody wrote ({together.Count:#,0} {(together.Count == 1 ? "time" : "times")}, every writer silent at once: {ofThem:#,0} of the silences above), the longest:");
                    // (As long as one another, to a hundredth, three or more are a rhythm, and one line: the three longest
                    // were 12h, 12h and 12h of a program that wakes twice a day, and what was no rhythm stood under them
                    // unsaid. Soro-Lab r101, DESIGN.md §11.393.)
                    // (And after those that are none: what the log does twice a day stood first, and the one stop, under it,
                    // was read past. Soro-Lab r104, DESIGN.md §11.396.)
                    var longest = together.OrderByDescending(q => q.Gap).ToList();
                    var rhythms = new List<string>();
                    for (int n = 0, line = 0; n < longest.Count && line < 3; line++)
                    {
                        var q = longest[n];
                        int alike = 1;
                        while (n + alike < longest.Count && q.Gap - longest[n + alike].Gap <= q.Gap / 100) alike++;
                        bool regular = alike >= 3;
                        if (regular) q = longest.Skip(n).Take(alike).MinBy(o => times[o.From]);
                        n += regular ? alike : 1;
                        if (regular) rhythms.Add($"  {SpanSaid(new TimeSpan(q.Gap))}, {alike:#,0} times, each as long to a hundredth (a rhythm, more likely than a stop): the first from {At(times[q.From])} at {Place(rows[q.From])}");
                        else sb.AppendLine($"  {SpanSaid(new TimeSpan(q.Gap))}, from {At(times[q.From])} at {Place(rows[q.From])} to {At(times[q.To])} at {Place(rows[q.To])} ({q.Writers:#,0} {(q.Writers == 1 ? "writer" : "writers")} silent)");
                    }
                    foreach (var one in rhythms) sb.AppendLine(one);
                }
                if (alone.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine(together.Count > 0
                        ? $"The longest silences while others wrote (of {alone.Count:#,0}):"
                        : $"The longest silences (of {alone.Count:#,0}):");
                    // (Writers that stopped together and wrote again together, each within a minute, are one line: a few
                    // wrote meanwhile, and the twelve that were silent were one stop, not twelve. §11.301.)
                    var stops = new List<List<(string Who, long Gap, int From, int To, long Usual)>>();
                    foreach (var s in alone.OrderByDescending(s => s.Gap))
                    {
                        if (stops.FirstOrDefault(l => Math.Abs(times[l[0].From] - times[s.From]) <= TimeSpan.TicksPerMinute && Math.Abs(times[l[0].To] - times[s.To]) <= TimeSpan.TicksPerMinute) is { } with) with.Add(s);
                        else if (stops.Count < MostSilences) stops.Add([s]);
                        else if (s.Gap < stops[^1][0].Gap - 2 * TimeSpan.TicksPerMinute) break;
                    }
                    foreach (var l in stops)
                    {
                        var s = l[0];
                        string who = l.Count == 1 ? s.Who : $"{string.Join(", ", l.Take(3).Select(x => x.Who))}{(l.Count > 3 ? $" and {l.Count - 3} more" : "")} ({l.Count} writers, together)";
                        string usualOf = bursts.TryGetValue(s.Who, out var wait) ? $" (usual {Usual(s.Usual)}, its bursts {SpanSaid(new TimeSpan(wait))} apart)" : $" (usual {Usual(s.Usual)})";
                        sb.AppendLine($"  {who}: {SpanSaid(new TimeSpan(s.Gap))}{(l.Count == 1 ? usualOf : "")}, from {At(times[s.From])} at {Place(rows[s.From])} to {At(times[s.To])} at {Place(rows[s.To])}");
                    }
                    // What anyone wrote meanwhile, as a question to send: the two places are there, and were passed over
                    // for the two times copied into a condition. Soro-Lab r54.
                    if (alone.MaxBy(s => s.Gap) is var longest && PlaceName(t, rows[longest.From]) is { } silentFrom && PlaceName(t, rows[longest.To]) is { } silentTo)
                        sb.AppendLine($"What was written meanwhile, of the longest: `{t.Name} after \"{silentFrom}\" before \"{silentTo}\"`{(writing.Count > 0 ? " (by anyone; the rows about its end, `" + t.Name + " around \"" + silentTo + "\" within 30s`)" : "")}.");
                }
                // What was written only while another was silent: a kind of row (a writer and the shape of what it
                // says) not one of whose rows falls where a writer with silences was writing, though by how often the
                // kind is written some would. (`Connect timed out`, 26,880 rows of one service, were all of the time
                // another wrote nothing: the lines were that service being down, not a fault of their own. It was the
                // finding of the trial, and came only of a pivot by day put together by hand. Soro-Lab r52, DESIGN.md
                // §11.275.) Of the four writers of the longest silences, the five commonest such kinds.
                if (message != null && title == null && Apart(t, rows, times, ofWriter, silences, message) is { Count: > 0 } apart)
                {
                    sb.AppendLine();
                    sb.AppendLine("Written only while another was silent (not one row while it wrote, where by how often they are written some would be):");
                    foreach (var a in apart)
                        sb.AppendLine($"  `{(a.Kind.Length > 80 ? a.Kind[..80] + "…" : a.Kind)}` ({a.Who}), {a.Rows:#,0} rows: none while {a.Other} was writing ({SpanSaid(new TimeSpan(a.Meanwhile))} of the time they span)");
                    sb.AppendLine("Such rows may be of the other's being down, not a fault of their own.");
                    // The first of them as a claim of the book, to paste: when the other wrote (its runs, cut where
                    // it was silent as counted here), and how many rows of the kind each run holds. (It was said in
                    // words, with `where …` and `gap SPAN` to fill in: someone with no AI beside them has the names
                    // above and no handbook. DESIGN.md §11.278.) Where the kind as shown is not what a formula reads
                    // (a secret hidden in it), in words as before.
                    if (apart.FirstOrDefault(a => a.Sayable) is { Kind: not null } claim)
                    {
                        // (Of a table of several sources, a writer of one of them is said of that source's own table, when
                        // what the claim reads there is that table's own column of the name: `pivot 稼働 from robot where 発信 =
                        // …`, not `from 全体 where 元 = "robot" and 発信 = …`. A book had both for the same rows. Soro-Lab r71,
                        // DESIGN.md §11.315.)
                        (string Of, string Where) Is(string who)
                        {
                            var said = writing.Select((k, n) => (Column: k, Says: valuesOf[who][n] is { Length: > 0 } v ? $"{k.Name} = {Soro.Syntax.ExprParser.Compared(v)}" : $"{k.Name} is empty")).ToList();
                            if (OwnSource(t, writing, valuesOf[who], [time, message]) is { } own)
                                return (own.Name, string.Join(" and ", said.Where(s => !ReferenceEquals(s.Column, own.By)).Select(s => s.Says)));
                            return (t.Name, string.Join(" and ", said.Select(s => s.Says)));
                        }
                        var (otherOf, otherWhere) = Is(claim.Other);
                        var (whoOf, whoWhere) = Is(claim.Who);
                        string kind = $"shape(firstLine({message.Name})) = {Soro.Syntax.Lexer.Literal(claim.Kind)}";
                        // (Its runs by `gap usual`: cut where it was silent as counted here, by the same measure.)
                        string name = "active";
                        for (int n = 2; FindTable(name) != null || Decl.Values.Any(v => v.Name == name); n++) name = "active" + n;
                        sb.AppendLine($"Kept in the book as a claim (the first of them; its `check` holds now, and says so when a later log has such a row while the other wrote):");
                        sb.AppendLine($"pivot {name} from {otherOf}");
                        if (otherWhere.Length > 0) sb.AppendLine($"  where {otherWhere}");
                        // (Of its rows: a pivot's `where` does not reach a window, which says its own. DESIGN.md §11.359.)
                        sb.AppendLine($"  rows runs({time.Name} gap usual{(otherWhere.Length > 0 ? $" where {otherWhere}" : "")})");
                        sb.AppendLine($"  col earliest = min({time.Name})");
                        sb.AppendLine($"  col latest = max({time.Name})");
                        sb.AppendLine($"  col meanwhile = count({whoOf} where {(whoWhere.Length > 0 ? whoWhere + " and " : "")}{kind} during this)");
                        sb.AppendLine($"check sum({name}.meanwhile) = 0");
                    }
                    else sb.AppendLine($"Kept in the book as a claim: a pivot of when the other wrote (`where` its rows, `rows runs({time.Name} gap usual where …)` of the same rows), under it `col n = count({t.Name} where … during this)`, and `check sum(PIVOT.n) = 0`.");
                }
                // These silences, kept in the book as rows: a version or a time typed to say "the row before it stopped"
                // is another row when the log has grown (DESIGN.md §11.169). Not said of a book that has them.
                if (!t.Decl.SaidAsPair && !Tables.Any(p => PairWritten(p) is { Decl: { PairGap: not null } gaps } && gaps.SourceTable == t.Name) && FindTable("silences") == null
                    && new[] { "since", "until", "length" }.All(n => t.Find(n) == null))
                {
                    sb.AppendLine();
                    sb.AppendLine("Kept in the book, these silences are rows (each from the last row before one, `since`, to the row after it, `until`: a column of either row after its name, `until.at`):");
                    sb.AppendLine($"pair silences from {t.Name}");
                    if (writing.Count > 0) sb.AppendLine($"  by {string.Join(", ", writing.Select(k => k.Name))}");
                    sb.AppendLine($"  time {time.Name}");
                    sb.AppendLine("  gap since to until over usual");
                    sb.AppendLine("  col length = until - since");
                    // (Of a writer in bursts every wait is a row, its rhythm among the stops: a session took the twelve
                    // hours before a failure, its usual wait, for a sleep. The median of its silences is what `bursts …
                    // apart` said above. Soro-Lab r102, DESIGN.md §11.394.)
                    if (bursts.Count > 0) sb.AppendLine($"  col typical = median(length{(writing.Count > 0 ? $" same {string.Join(", ", writing.Select(k => k.Name))}" : "")})");
                    // (Where the row that ended it is written: it was a mark of its own, `first(… after 途絶)`, then a
                    // column added under the pair, to have its place on a page. Soro-Lab r54, r57.)
                    bool placed = t.Find("at") == null;
                    sb.AppendLine($"Then the row before a writer's longest silence is `mark outage = largest(silences where …, length)`{(placed ? ", where that row is written `outage.since.at`, and where it wrote again `outage.until.at`" : "")}; what was written meanwhile, `{t.Name} where … during outage`; as it came back, `{t.Name} around outage.until within 30s`.");
                    if (bursts.Count > 0)
                        sb.AppendLine("`typical` is how long that writer is silent as a rule, `bursts … apart` above: a silence about as long is its rhythm, and those that are not, `silences where length > typical * 2`.");
                    // (Of the times nobody wrote: the same without `by`, which was found by trying. And of a log of a file a
                    // run, the times between files are rows of it too, unless `by` says the file. Soro-Lab r82.)
                    if (writing.Count > 0 && ofWriter.Count > 1)
                        sb.AppendLine("Without `by`, its rows are the times nobody wrote (twenty times the usual time between any two rows of the table, a minute at least).");
                    if (ofRuns > 0)
                        sb.AppendLine("The time between files is a row of it too: to leave it out, a column of the file (`col sessions = file()`) in its `by`.");
                }
            }
        }

        if (WentUp(t, rows, times, time, [.. columns.Where(values.ContainsKey)], keys) is { Count: > 0 } risen)
        {
            sb.AppendLine();
            sb.AppendLine("## What went up over time (a number with points, as a version is written: each for a while, and never again)");
            foreach (var one in risen) sb.AppendLine(one);
        }

        if (level != null)
        {
            sb.AppendLine();
            sb.AppendLine($"## How grave (by {level.Name}): the levels are what the writer chose, not what happened");
            // (Of the rows that have a level: of 42 writers one wrote levels, and the 41 others were 41 rows of none
            // before the levels of the one, which were far down. They are said in a line. Soro-Lab r63, DESIGN.md §11.297.)
            int none = rows.Count(r => GetCell(t, r, level) is EmptyValue);
            bool some = none > 0 && none < rows.Count;
            if (some)
            {
                string unleveled = "";
                if (keys.Count > 0)
                {
                    string Writer(int r) => GetCell(t, r, keys[0]) is TextValue { S: var s } ? s : "";
                    var leveled = new HashSet<string>(rows.Where(r => GetCell(t, r, level) is not EmptyValue).Select(Writer));
                    var silent = rows.Select(Writer).Distinct().Where(w => !leveled.Contains(w)).ToList();
                    if (silent.Count > 0) unleveled = $" ({silent.Count} {(silent.Count == 1 ? "writer writes" : "writers write")} none: {string.Join(", ", silent.Take(6))}{(silent.Count > 6 ? ", …" : "")})";
                }
                sb.AppendLine($"({none:#,0} rows have no level{unleveled}: those that have one are counted.)");
            }
            sb.AppendLine(Part($"{t.Name} show count(){(some ? $" where {level.Name} is not empty" : "")} by {(keys.Count > 0 ? keys[0].Name + ", " : "")}{level.Name}"));
        }
        if (eventId != null)
        {
            string of = keys.Count > 0 ? keys[0].Name + ", " : "";
            sb.AppendLine();
            sb.AppendLine($"## The commonest kinds of event (by {provider!.Name} and {eventId.Name}; what an event holds is in the columns it fills: `{t.Name} at \"FILE:N\"`)");
            sb.AppendLine(Part($"{t.Name} show count() by {of}{provider.Name}, {eventId.Name} top 15"));
            if (level != null)
            {
                sb.AppendLine();
                sb.AppendLine($"## The commonest kinds of event at Warn and above");
                sb.AppendLine(Part($"{t.Name} show count() where {level.Name} >= \"Warn\" by {of}{level.Name}, {provider.Name}, {eventId.Name} top 15"));
            }
        }
        else if (message != null)
        {
            sb.AppendLine();
            // (Of sections: by what the title names before its ` - `, the kind of thing done; what follows is what it was done to.)
            if (title != null)
            {
                sb.AppendLine($"## The commonest kinds of section (by {title.Name}, as far as its ` - `)");
                sb.AppendLine(Part($"{t.Name} show count() by form = shape(leftOf({title.Name}, \" - \")) top 15"));
            }
            else
            {
            sb.AppendLine($"## The commonest kinds of row (by the shape of the first line of {message.Name})");
            sb.AppendLine(Part($"{t.Name} show count() by {(keys.Count > 0 ? keys[0].Name + ", " : "")}form = shape(firstLine({message.Name})) top 15"));
            if (OfOneThing(t, rows, message, keys.Count > 0 ? keys[0] : null) is { } things) sb.AppendLine(things);
            // (Those at Warn and above apart, as of the events of Windows: the fifteen commonest were all what one writer
            // says at Info. Both, for a level is what the writer chose. Soro-Lab r103, DESIGN.md §11.395.)
            if (level != null && rows.Any(r => GetCell(t, r, level) is TextValue { S: var grave } && LevelRank(grave) >= LevelRank("Warn")))
            {
                sb.AppendLine();
                sb.AppendLine("## The commonest kinds of row at Warn and above");
                sb.AppendLine(Part($"{t.Name} show count() where {level.Name} >= \"Warn\" by {(keys.Count > 0 ? keys[0].Name + ", " : "")}{level.Name}, form = shape(firstLine({message.Name})) top 15"));
                if (WrittenTogether(t, rows, times, fileOf, message, level, keys.Count > 0 ? keys[0] : null, time) is { } together) sb.AppendLine(together);
            }
            }
        }
        sb.AppendLine();
        sb.Append($"Next: the rows about a silence or a change, `{t.Name} around TIME within 30s`; one kind of row, {(eventId != null ? $"`{t.Name} where {provider!.Name} = \"…\" and {eventId.Name} = …`" : $"`{t.Name} where {(message?.Name ?? "COLUMN")} has \"…\"`")}; when each wrote, kept in the book, a pivot of `rows {(keys.Count > 0 ? by + ", " : "")}runs({time.Name} gap usual)` (its runs, cut at such silences) with `col earliest = min({time.Name})` and `col latest = max({time.Name})`.");
        return sb.ToString();
    }

    // Of a table of several sources (`table 全体 from robot, studio` with `col 元 = source()`), the source table one
    // writer's rows are of, when the writer is said by that `source()` column, and every other column read of them (the
    // writer's others, the time, what the rows say) is that table's own column of the same name there: the column `By`
    // the condition need not say. Null otherwise (the rows are said of the table whole). Soro-Lab r71, DESIGN.md §11.315.
    (string Name, Column By)? OwnSource(TableData t, List<Column> writing, string[] values, Column?[] read)
    {
        if (t.Decl.Parts.Count == 0) return null;
        int at = writing.FindIndex(k => t.Decl.Cols.FirstOrDefault(c => c.Name == k.Name && c.ByPart == null)?.Formula?.Root is CallExpr { Name: "source", IsAggregate: false });
        if (at < 0) return null;
        int i = t.Decl.Parts.FindIndex(p => p.Alias == values[at]);
        if (i < 0 || t.Decl.Parts[i] is not { IsFile: false } part || FindTable(part.Source) is not { Built: true } source) return null;
        bool Own(Column c)
        {
            if (source.Find(c.Name) == null) return false;
            if (t.Decl.Cols.FirstOrDefault(d => d.Name == c.Name && d.ByPart != null) is { } mapped)
                return mapped.ByPart![i].Root is PathExpr { Segs: [NameSeg one] } && one.Name == c.Name
                    || mapped.ByPart[i].Root is PathExpr { Segs: [NameSeg by, NameSeg own] } && by.Name == part.Alias && own.Name == c.Name;
            // (Not one the table calculates of its own, `col 元 = source()`: one every source has by that name.)
            return !t.Decl.Cols.Any(d => d.Name == c.Name);
        }
        if (!writing.Where((_, n) => n != at).Concat(read.OfType<Column>()).All(Own)) return null;
        if (read.FirstOrDefault() is { } time && TimeOf(source)?.Name != time.Name) return null;
        return (source.Name, writing[at]);
    }

    /// <summary>The fewest rows of a kind, and the fewest of them that would fall where the other wrote were they written evenly, for "none did" to say something.</summary>
    const int FewestOfAKind = 20, FewestExpected = 10;

    // The kinds of row (a writer, and the shape of the first line of what it says) written only while another writer
    // was silent: see Overview. `times` by the place among `rows`; `ofWriter` each writer's places, in the order of
    // their times where it has silences. Nothing where what the rows say is masked.
    // `Sayable`: the kind is what `shape(firstLine(MESSAGE))` gives of each of its rows (not where what is shown hides
    // a secret the formula reads), so that a condition of a book can say it.
    List<(string Kind, string Who, int Rows, string Other, long Meanwhile, bool Sayable)>? Apart(TableData t, IReadOnlyList<int> rows, long[] times,
        Dictionary<string, List<int>> ofWriter, List<(string Who, long Gap, int From, int To, long Usual)> silences, Column message)
    {
        if (silences.Count == 0 || ofWriter.Count < 2) return null;
        var kinds = new Dictionary<(string Who, string Kind), List<long>>();
        var hidden = new HashSet<(string Who, string Kind)>();
        foreach (var (who, its) in ofWriter)
            foreach (int i in its)
            {
                Alive();
                if (GetCell(t, rows[i], message) is not TextValue text) continue;
                if (Shown(text, message.Name, t) is not { } shown || shown == Masked) return null;
                var kind = (who, Shape(FirstLine(shown)));
                if (!kinds.TryGetValue(kind, out var at)) kinds[kind] = at = [];
                at.Add(times[i]);
                if (!ReferenceEquals(shown, text.S) && shown != text.S && Shape(FirstLine(text.S)) != kind.Item2) hidden.Add(kind);
            }
        var found = new List<(string Kind, string Who, int Rows, string Other, long Meanwhile, bool Sayable)>();
        foreach (var silent in silences.GroupBy(s => s.Who).OrderByDescending(g => g.Max(s => s.Gap)).Take(4))
        {
            // (When it wrote: from its first row to its last, cut where it was silent.)
            var its = ofWriter[silent.Key];
            long[] starts = [times[its[0]], .. silent.Select(s => times[s.To])], ends = [.. silent.Select(s => times[s.From]), times[its[^1]]];
            Array.Sort(starts);
            Array.Sort(ends);
            foreach (var ((who, kind), at) in kinds)
            {
                if (who == silent.Key || at.Count < FewestOfAKind) continue;
                long first = at.Min(), last = at.Max();
                if (last == first) continue;
                long meanwhile = 0;
                for (int k = 0; k < starts.Length; k++) meanwhile += Math.Max(0, Math.Min(ends[k], last) - Math.Max(starts[k], first));
                if ((double)at.Count * meanwhile / (last - first) < FewestExpected) continue;
                bool none = true;
                foreach (long moment in at)
                {
                    int run = Array.BinarySearch(starts, moment);
                    if (run < 0) run = ~run - 1;
                    if (run >= 0 && moment <= ends[run]) { none = false; break; }
                }
                if (none) found.Add((kind, who, at.Count, silent.Key, meanwhile, !hidden.Contains((who, kind))));
            }
        }
        return [.. found.OrderByDescending(f => f.Rows).Take(5)];
    }
}
