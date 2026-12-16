using System.Text;
using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    /// <summary>At most this many rows the evidence of a page shows, each with the lines around it (then how many more).</summary>
    public const int MostEvidenceRows = 40;

    /// <summary>At most this many lines of one row the evidence shows (a stack trace, a section): the rest is counted.</summary>
    const int MostEvidenceLines = 30;

    /// <summary>
    /// The rows a page rests on, for one who reads it without the book (a developer a case is passed to, who trusts lines
    /// more than tables): a section of Markdown to put after it. What the book read (each table that reads files: its
    /// rows, its files); how its checks stand; then each row a `mark` marks and each a check does not hold for, as its
    /// file has it, with <paramref name="around"/> lines before and after, its own lines marked `>`, under its place
    /// (`app.log:10`) and why it is there. A row of a pair, where it began and where it ended. A row of no file (of a
    /// pivot, written in the book) by its key and cells; a row of a sheet of Excel, or of a table that masks columns, by
    /// its cells, not its line. DESIGN.md §11.231 (Soro-Lab roadmap E9).
    /// </summary>
    public string Evidence(int around = 2)
    {
        var sb = new StringBuilder("## Evidence\n\n");
        sb.Append($"The rows this rests on, as their files have them: each row the book marks and each a check does not hold for, with {around} lines before and after (`>` marks the row's own lines).\n\n");

        // What was read.
        var reading = Tables.Where(t => t.FilesRead.Count > 0 && t.Origin.Length > 0).ToList();
        if (reading.Count > 0)
        {
            sb.Append("**Read**:\n\n");
            foreach (var t in reading) sb.Append($"- `{t.Name}`: {Rows(t.RowCount)} of {t.Origin}\n");
            sb.Append('\n');
        }

        // How the checks stand.
        if (Checks.Count > 0)
        {
            int held = Checks.Count(c => c.Failed == 0 && c.NotEvaluated == 0);
            sb.Append($"**Checks**: {held} of {Checks.Count} hold.");
            var failing = Checks.Where(c => c.Failed > 0 || c.NotEvaluated > 0).ToList();
            sb.Append(failing.Count == 0 ? "\n\n" : "\n\n");
            foreach (var c in failing)
                sb.Append($"- ✗ {CheckSaid(c)}{(c.Table != null ? $" (`{c.Table}`: {Rows(c.Failed)} {(c.Failed == 1 ? "does" : "do")} not hold{(c.NotEvaluated > 0 ? $", {c.NotEvaluated:#,0} could not be worked out" : "")})" : "")}\n");
            if (failing.Count > 0) sb.Append('\n');
        }

        // The rows: in the order of the tables of the book, each place once (a row a mark at the margin marks is a row of
        // every table that reads its line), with every reason it is there.
        var rows = new List<EvidenceRow>();
        var byPlace = new Dictionary<string, EvidenceRow>(StringComparer.Ordinal);
        int more = 0;
        foreach (var t in Tables)
        {
            var reasons = new SortedDictionary<int, List<string>>();
            void Reason(int row, string why)
            {
                if (!reasons.TryGetValue(row, out var list)) reasons[row] = list = [];
                if (!list.Contains(why)) list.Add(why);
            }
            foreach (int row in MarkedRows(t))
            {
                var (named, conditions) = WhyMarked(t, row);
                if (named) Reason(row, "marked by its place");
                foreach (var m in conditions) Reason(row, $"`{OneLine(m.At.Text)}`");
            }
            foreach (var c in Checks.Where(c => c.Table == t.Name && c.Failed > 0))
                foreach (int row in c.FailedRows) Reason(row, $"✗ {CheckSaid(c)}");
            // (A check at the margin that no row of a table should be so, `count(T where …) = 0` or `all(T where …, …)`,
            // which is read as that: the rows it counted.)
            foreach (var c in Checks.Where(c => c.Table == null && c.Failed > 0))
                if (c.Decl.Formula.Root is BinaryExpr { Op: "=", Left: CallExpr { Name: "count", Args: [], Arg: PathExpr { Segs: [NameSeg of] }, Where: { } where }, Right: NumberLit { Value: 0 } }
                    && of.Name == t.Name)
                    for (int row = 0; row < t.RowCount; row++)
                        if (Eval(where, new Ctx(t, row, null, c.Decl.Formula, null)) is BoolValue { B: true }) Reason(row, $"✗ {CheckSaid(c)}");
            // (The check a compare is: its rows that are not the same in the two tables.)
            if (t.Decl.IsCompare && t.Find(BookParser.CompareState) is { } state)
                foreach (var c in Checks.Where(c => c.Table == null && c.Failed > 0 && ReferenceEquals(c.Decl.At, t.Decl.At)))
                    for (int row = 0; row < t.RowCount; row++)
                        if (GetCell(t, row, state) is not TextValue { S: "same" }) Reason(row, $"✗ {CheckSaid(c)}");
            foreach (var (row, why) in reasons)
            {
                var (table, at, _) = Under(t, row);
                var place = table != null ? RowPlace(table, at) : null;
                string key = place is var (f, l) ? $"{f}\n{l}" : $"{t.Name}\n{row}";
                if (byPlace.TryGetValue(key, out var known))
                {
                    if (!known.Tables.Contains(t.Name)) known.Tables.Add(t.Name);
                    foreach (var w in why) if (!known.Why.Contains(w)) known.Why.Add(w);
                    continue;
                }
                if (rows.Count == MostEvidenceRows) { more++; continue; }
                var e = new EvidenceRow(t, row, place is var (file, line) && table != null ? (file, PlaceLine(table, file, line), table) : null, [t.Name], [.. why]);
                e.Ended = EndOf(t, row);
                rows.Add(e);
                byPlace[key] = e;
            }
        }
        if (rows.Count == 0)
        {
            sb.Append("No row is marked, and every check that is of rows holds.\n");
            return sb.ToString();
        }

        // The lines of each file, read once, as far as the last line asked.
        var wanted = new Dictionary<string, List<(int From, int To)>>(PathComparer);
        void Want(string file, int from, int to)
        {
            if (!wanted.TryGetValue(file, out var list)) wanted[file] = list = [];
            list.Add((Math.Max(1, from), to));
        }
        foreach (var e in rows)
        {
            if (Raw(e) is not var (file, line, _)) continue;
            Want(file, line - around, line + MostEvidenceLines + around);
            if (e.Ended is var (endFile, endLine, _)) Want(endFile, endLine - around, endLine + MostEvidenceLines + around);
        }
        var lines = new Dictionary<string, Dictionary<int, string>>(PathComparer);
        foreach (var (file, parts) in wanted) lines[file] = LinesOf(file, parts);

        foreach (var e in rows)
        {
            string where = e.Place is var (file, line, _) ? $"**{FileName(file)}:{line}**" : $"**`{e.Table.Name}` {RowLabel(e.Table, e.Row)}**";
            string ended = e.Ended is var (endFile, endLine, _) ? $" to **{FileName(endFile)}:{endLine}**" : "";
            sb.Append($"{where}{ended} · {string.Join(", ", e.Tables.Select(n => $"`{n}`"))} · {string.Join("; ", e.Why)}\n\n");
            if (Raw(e) is var (rawFile, rawLine, rawTable))
            {
                var had = lines[rawFile];
                int last = RowEnd(rawTable, rawFile, rawLine, had);
                // (A pair that ended close under where it began: one block, from its start to its end.)
                if (e.Ended is var (f2, l2, t2) && PathComparer.Equals(f2, rawFile) && l2 > rawLine && l2 - rawLine <= MostEvidenceLines)
                    LinesBlock(sb, had, rawLine, RowEnd(t2, f2, l2, had), around, [(rawLine, last), (l2, RowEnd(t2, f2, l2, had))]);
                else
                {
                    LinesBlock(sb, had, rawLine, last, around, [(rawLine, last)]);
                    if (e.Ended is var (f3, l3, t3) && lines.TryGetValue(f3, out var there) && !Sheet(t3, f3))
                        LinesBlock(sb, there, l3, RowEnd(t3, f3, l3, there), around, [(l3, RowEnd(t3, f3, l3, there))]);
                }
            }
            else sb.Append(CellsOf(e.Table, e.Row)).Append("\n\n");
        }
        if (more > 0) sb.Append($"*… {Rows(more)} more, not shown.*\n");
        return sb.ToString().TrimEnd('\n') + "\n";
    }

    sealed class EvidenceRow(TableData table, int row, (string File, int Line, TableData Table)? place, List<string> tables, List<string> why)
    {
        public TableData Table => table;
        public int Row => row;
        public (string File, int Line, TableData Table)? Place => place;
        public List<string> Tables => tables;
        public List<string> Why => why;
        public (string File, int Line, TableData Table)? Ended;
    }

    static string Rows(int n) => n == 1 ? "1 row" : $"{n:#,0} rows";

    static string OneLine(string text) => System.Text.RegularExpressions.Regex.Replace(text.Replace('`', '\''), @"\s+", " ").Trim();

    static string CheckSaid(CheckResult c) => c.Decl.Label is { } label ? $"{label} (`{OneLine(c.Decl.Formula.Text)}`)" : $"`{OneLine(c.Decl.Formula.Text)}`";

    // A row shown by its line of the file: of a file of lines (not a sheet of Excel), whose table masks no column.
    (string File, int Line, TableData Table)? Raw(EvidenceRow e) =>
        e.Place is var (file, line, table) && !Sheet(table, file) && MaskOf(table).Columns.Count == 0 && MaskOf(e.Table).Columns.Count == 0 ? (file, line, table) : null;

    static bool Sheet(TableData table, string file) => Sheets.Laid(table.Made.GetValueOrDefault(file) ?? file) != null;

    // A row by its cells, the columns its table shows, as the book shows them (what it masks, masked).
    string CellsOf(TableData t, int row)
    {
        var masked = MaskOf(t).Columns;
        var cells = t.Shown.Select(c => $"{c.Name}: {(masked.Contains(c.Name) ? "(masked)" : GetCell(t, row, c) is TextValue text ? text.S : Seen(GetCell(t, row, c), c.Name, t))}");
        return "> " + Hidden(string.Join(" · ", cells)).Replace("\n", " ");
    }

    // The last line of a row that begins at a line (from 1): of a text read by a pattern, up to the line before the next
    // that begins a row (a stack trace under it), at most so many; else the line itself.
    int RowEnd(TableData table, string file, int line, Dictionary<int, string> had)
    {
        if (table.Decl.Pattern is not { } pattern) return line;
        var begins = PatternRows.Reading(pattern);
        int last = line;
        while (last - line + 1 < MostEvidenceLines && had.TryGetValue(last + 1, out var next) && !begins.IsMatch(next.AsSpan().TrimEnd())) last++;
        return last;
    }

    // Lines of a file (from 1) in the parts asked, read once to the last of them, shared as a log being written is.
    static Dictionary<int, string> LinesOf(string file, List<(int From, int To)> parts)
    {
        var had = new Dictionary<int, string>();
        int end = parts.Max(p => p.To);
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            using var reading = new StreamReader(stream, PatternRows.EncodingOf(file).Encoding, detectEncodingFromByteOrderMarks: true);
            for (int n = 1; n <= end && reading.ReadLine() is { } l; n++)
                foreach (var (from, to) in parts)
                    if (n >= from && n <= to) { had[n] = l; break; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return had;
    }

    // The lines from `around` before the first to `around` after the last, each with its number, those of the rows marked.
    void LinesBlock(StringBuilder sb, Dictionary<int, string> had, int first, int last, int around, List<(int From, int To)> own)
    {
        var shown = new List<(int N, string Text)>();
        for (int n = Math.Max(1, first - around); n <= last + around; n++)
            if (had.TryGetValue(n, out var text)) shown.Add((n, Hidden(text.TrimEnd())));
        if (shown.Count == 0) { sb.Append($"*(line {first} could not be read)*\n\n"); return; }
        int width = shown[^1].N.ToString().Length;
        string fence = shown.Any(s => s.Text.Contains("~~~")) ? "````" : "~~~";
        sb.Append(fence).Append("text\n");
        foreach (var (n, text) in shown)
            sb.Append(own.Any(o => n >= o.From && n <= o.To) ? "> " : "  ").Append(n.ToString().PadLeft(width)).Append("  ").Append(text).Append('\n');
        sb.Append(fence).Append("\n\n");
    }

    // Of a row of a pair (or of a table made from one), where the row that ended it is: the next row of its `by`, after
    // the one that began it, that begins or ends one, when it ends one (of a `gap`, the next row of its `by`). As the
    // pair finds it (BookParser.Pair), found again here for the few rows shown: nothing is kept for it as the book is
    // calculated. Null: it did not end, or is of no file.
    (string File, int Line, TableData Table)? EndOf(TableData t, int row)
    {
        var pair = PairOf(t);
        if (pair == null || pair.Source is not { } source) return null;
        for (int depth = 0; !ReferenceEquals(t, pair) && depth < 32; depth++)
        {
            if (t.Source == null) return null;
            row = t.SourceRow(row);
            t = t.Source;
        }
        if (!ReferenceEquals(t, pair) || row < 0 || row >= pair.RowCount) return null;
        if (pair.Lookup(pair.Decl.PairEnd!.Value.Name) is not { } endColumn || Read(pair, row, endColumn) is EmptyValue or ErrorValue) return null;
        int begun = pair.SourceRow(row);
        var by = pair.Decl.PairBy.Select(source.Lookup).ToList();
        if (by.Any(c => c == null)) return null;
        string Of(int r) => string.Join('\u001f', by.Select(c => KeyText(Read(source, r, c!))));
        string mine = Of(begun);
        bool Holds(Formula f, int r) => Eval(f.Root, new Ctx(source, r, null, f, null)) is BoolValue { B: true };
        var (starts, ends) = (pair.Decl.PairStart!.Value.When, pair.Decl.PairEnd!.Value.When);
        for (int r = begun + 1; r < source.RowCount; r++)
        {
            if (Of(r) != mine) continue;
            if (pair.Decl.PairGap == null && !Holds(starts, r) && !Holds(ends, r)) continue;
            if (pair.Decl.PairGap == null && !Holds(ends, r)) return null;
            var (table, at, _) = Under(source, r);
            return table != null && RowPlace(table, at) is var (file, line) ? (file, PlaceLine(table, file, line), table) : null;
        }
        return null;
    }
}
