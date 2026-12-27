using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Text;
using Soro.Syntax;

namespace Soro;

/// <summary>How one `check` line came out. Rows is 1 for a check outside a table.</summary>
public sealed record CheckResult(CheckDecl Decl, string? Table, int Rows, int Failed, int NotEvaluated, IReadOnlyList<int> FailedRows)
{
    public bool Passed => Failed == 0 && NotEvaluated == 0;
    /// <summary>Of one that holds: how much that tells of the data.</summary>
    public Telling Tells { get; init; }
}

/// <summary>
/// How much a claim that holds tells: what it says (✓); less than its sentence may mean, by a finding that says how
/// (`✓?`, SR282); or nothing, holding whatever the data are or of logs that are not there (`–`, SR275, SR284).
/// </summary>
public enum Telling { All, Less, Nothing }

public sealed partial class Workbook
{
    /// <summary>
    /// The cells of CSV files that could not be read as their column's type (or name a row that is
    /// not there): each can be shown where it is written. At most <see cref="MaxDataErrors"/> are kept.
    /// </summary>
    public List<(TableData Table, int Row, Column Column, ErrorValue Error)> DataErrors { get; } = [];
    public const int MaxDataErrors = 300;

    void Evaluate()
    {
        Logic();
        foreach (var slot in _values.Values) ReadValue(slot);
        foreach (var slot in _fits.Values)
            if (ReadFit(slot).Fit is { } fit) Fits.Add(fit);

        var told = Progress.Value;
        foreach (var t in _everyTable)
        {
            if (t.Keys.Count > 0) FindRow(t, "");
            // (Of a large table, each column is told as it is calculated: a log of a million rows takes a while.)
            var columns = t.Columns.Where(c => !IsAside(t, c)).ToList();
            for (int i = 0; i < columns.Count; i++)
            {
                if (told != null && t.RowCount >= 100_000) told(i, columns.Count, $"{t.Name}: calculating {columns[i].Name} ({i + 1} of {columns.Count} columns, {t.RowCount:#,0} rows)");
                AllCells(t, columns[i]);
            }
        }
        // The tables the book makes of its own (between a table and those it joins, the rows a pivot's `where` keeps): their
        // cells too, so that each of their units is whole, for the next version to take.
        foreach (var t in _keyed.Values.Where(t => !_everyTable.Contains(t)))
            foreach (var c in t.Columns.Where(c => !IsAside(t, c))) AllCells(t, c);
        foreach (var t in _keyed.Values)
            foreach (var c in t.Columns) Finish(t, c);

        foreach (var t in _everyTable) Failed(t);
        foreach (var t in Tables) NamesOfNoRows(t);
        foreach (var t in Tables) OddLevels(t);
        ZonesApart();
        BeyondFits();
        RoundsNothing();

        foreach (var t in Tables) Totals(t);

        var checks = Tables.SelectMany(t => t.Decl.Checks.Select(c => (Check: c, Table: (TableData?)t)))
            .Concat(Decl.Checks.Select(c => (Check: c, Table: (TableData?)null)))
            .OrderBy(c => LineOf(c.Check.At));
        foreach (var (check, table) in checks) RunCheck(check, table);

        Show();
    }

    // The columns a formula told for every row reads (a `where`, the key of a pivot), each worked out whole first: side
    // by side where it can be, not one row after another as the formula asks. A column linked to the source's is the
    // source's. (A `where` over the rows of 609 logs read four columns of patterns on one thread: 7.4 seconds.)
    void AllCellsOf(TableData t, Expr e)
    {
        foreach (var name in Names(e)) if (t.Find(name) is { } c) AllCellsOf(t, c);
    }

    void AllCellsOf(TableData t, Column c)
    {
        while (c is { Kind: ColumnKind.Linked, LinkedTo: { } to, Joined: null } && t.Source is { } source) (t, c) = (source, to);
        if (c.Raw is not FieldColumn && !IsAside(t, c)) AllCells(t, c);
    }

    // Every cell of a column (not one left aside): none to work out when its unit was taken whole from the version
    // before, and none of the chunks whose cells it took from there. In blocks of rows: the first alone; then, when all
    // it read there was of its own row or already made, the others side by side (DESIGN.md §11.6); what is left, alone.
    void AllCells(TableData t, Column c)
    {
        if (t.RowCount == 0 || IsThrough(c) || Settle(t, c) is { Done: true }) return;
        var cells = c.Cells;
        var blocks = new List<(int From, int To)>();
        void Rows(int from, int to)
        {
            for (int at = from; at < to; at += Block) blocks.Add((at, Math.Min(at + Block, to)));
        }
        // (Of the blocks not taken from the version before; next to each other, as one run.)
        int start = -1, end = -1;
        foreach (var (from, to) in cells.Made())
        {
            if (from != end) { if (start >= 0) Rows(start, end); start = from; }
            end = to;
        }
        if (start >= 0) Rows(start, end);
        void Work(int from, int to)
        {
#if DEBUG
            var noting = t_notToNote;
            t_notToNote = c;
            try
            {
#endif
            for (int r = from; r < to; r++)
                if (!cells.Has(r)) GetCell(t, r, c);
#if DEBUG
            }
            finally { t_notToNote = noting; }
#endif
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long first = 0, beside = -1;
        string? why = null;
        for (int b = 0; b < blocks.Count; b++)
        {
            // (Not under the lock of the units, which a thread beside may wait for: inside what is known of a chunk.)
            if (b == 1 && blocks.Count > 2 && OfItsRow(c) && !Monitor.IsEntered(_units))
            {
                first = clock.ElapsedMilliseconds;
                why = Besides(t, c, blocks.GetRange(1, blocks.Count - 1));
                beside = clock.ElapsedMilliseconds - first;
            }
            Work(blocks[b].From, blocks[b].To);
        }
        if (beside >= 0) lock (ColumnsBeside) ColumnsBeside.Add((t.Name, c.Name, why, first, beside, clock.ElapsedMilliseconds));
        // (A column made again, as when its formula changed: the blocks whose cells came to what they were in the version
        // before are those blocks, and what read them there is taken. DESIGN.md §11.18.)
        if (t.Key != null && _before?.GetValueOrDefault(new CellsKey(t.Key, c.Name))?.FirstOrDefault(u => u.Made is Cells)?.Made is Cells { Values: var was } && !ReferenceEquals(was, cells))
            Interlocked.Add(ref _backdated, cells.Backdate(was));
    }

    int _backdated;

    /// <summary>How many blocks of cells of columns made again came to what they were, and are those of the version before.</summary>
    internal int Backdated => _backdated;

    // The rows of a block of cells worked out by one thread.
    const int Block = 16384;

    /// <summary>
    /// The columns whose cells were worked out side by side, in the order they were: whether a cell said they could not
    /// all be, and how long the first block (alone), the blocks side by side and the whole took, in ms.
    /// </summary>
    internal List<(string Table, string Column, string? Refused, long First, long Beside, long All)> ColumnsBeside { get; } = [];

    // Whether the cells of a column worked out so far read only cells of their own row, or what was already made.
    static bool OfItsRow(Column c) =>
        c.Calc is { Loose: false } unit && unit.Reads.All(read => read.Value || read.Key.Done);

    // Blocks of the cells of a column, side by side. Each thread notes what its cells read to stand-ins of its own, put
    // into the units after; a cell that may not be worked out beside others is given up, for the pass alone after.
    // (What stopped them, when something did.)
    string? Besides(TableData t, Column c, List<(int From, int To)> blocks)
    {
        // (The units of the table's columns are settled first: a cell reads the cells of its row, and settling is making.)
        foreach (var other in t.Columns) if (!IsAside(t, other) && !IsThrough(other)) Settle(t, other);
        var cells = c.Cells;
        var done = new List<Beside>();
        // (One cell that may not be worked out beside others says the column is not one of its rows alone: the threads
        // stop there, and the rest is worked out alone. Given up cell by cell, a column of a million cost one exception each.)
        int refused = 0;
        string? why = null;
        try
        {
            Parallel.ForEach(Partitioner.Create(blocks, EnumerablePartitionerOptions.NoBuffering),
                new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2), CancellationToken = _stop },
                () => new Beside(t),
                (block, loop, beside) =>
                {
                    var was = new Making(t_book, t_unit, t_table, t_row);
                    (t_book, t_unit, t_table, t_row, t_beside) = (this, null, null, -1, beside);
                    try
                    {
                        for (int r = block.From; r < block.To && Volatile.Read(ref refused) == 0; r++)
                        {
                            if (cells.Has(r)) continue;
                            beside.Row = r;
                            try { GetCell(t, r, c); }
                            catch (NotBeside no)
                            {
                                if (Interlocked.Exchange(ref refused, 1) == 0) why = $"row {r}: {no.Message}";
                                loop.Stop();
                            }
                        }
                    }
                    finally
                    {
                        t_beside = null;
                        Leave(was);
                    }
                    return beside;
                },
                beside => { lock (done) done.Add(beside); });
        }
        catch (AggregateException e) when (e.InnerExceptions.All(x => x is OperationCanceledException)) { throw new OperationCanceledException(_stop); }
        catch (AggregateException e) when (e.InnerExceptions.Count == 1) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e.InnerExceptions[0]); }
        finally
        {
            // (Given up too: what the cells worked out read is the column's, for the next version to take their blocks by.
            // Every thread has ended by now: Parallel.ForEach waits for them. DESIGN.md §11.39.)
            foreach (var beside in done) Merge(beside);
        }
        return why;
    }

    // What a thread beside others read, noted to its stand-ins: put into the units they stand for.
    static void Merge(Beside beside)
    {
        foreach (var (unit, stand) in beside.StandIns)
        {
            foreach (var (read, row) in stand.Reads) unit.Read(read, row);
            foreach (var (column, read) in stand.CellsRead ?? []) unit.ReadCells(column, read);
            // (A window over the chunks: the chunks read at the rows, and what came to them from outside, DESIGN.md §11.54.)
            foreach (var (chunk, read) in stand.ChunksRead ?? []) foreach (var (key, of) in read) unit.ReadChunk(chunk, key, of);
            foreach (var (chunk, carried) in stand.Carried ?? []) foreach (var (what, value) in carried) unit.Carry(chunk, what, value);
            if (stand.Loose) unit.Loose = true;
            if (stand.Lines) unit.Lines = true;
        }
    }

    // The cells of a table's columns that failed (where an error started, not one read from another cell): one finding
    // for each column and each kind of error, with its first row in the table's order and how many there are (the same
    // mistake in a formula fails on every row). Of a column of a file, each cell, to be shown where it is written.
    void Failed(TableData t)
    {
        // (A table made of several: what is said for each source is calculated in that source's rows, a table the book
        // makes of its own; its failures are the table's, said with the source. They were said nowhere: a column of
        // 33,000 rows all #SR303 came out of a book without a word, DESIGN.md §11.101.)
        foreach (var p in t.Decl.Parts)
            if (_keyed.TryGetValue($"{t.Key}/part {p.Alias}", out var part))
                foreach (var c in part.Columns)
                {
                    if (c.Calc?.Made is not Cells { Failed.Length: > 0 } cells || c.Decl == null) continue;
                    // (Calculated beside a column of the source's of the same name: `日時 (source 1)`.)
                    var name = c.Decl.At == null ? c.Name : t.Decl.Cols.FirstOrDefault(d => d.At == c.Decl.At)?.Name ?? c.Name;
                    foreach (var code in cells.Failed.GroupBy(r => cells.Values.FailedAt(r)!.Code))
                    {
                        int first = code.First(), count = code.Count();
                        var label = LabelShown(part, first);
                        var rows = count == 1 ? $"of {p.Alias}, row {Quote(label)}" : $"{count} rows of {p.Alias}, first {Quote(label)}";
                        Error(code.Key, $"of {p.Alias} = {c.Decl.Formula?.Text}: {MaskedIn(cells.Values.FailedAt(first)!.Message, part, first, c)} [{rows}]", c.Decl.At, t.Name, name);
                    }
                }
        // (A compare: its two columns are calculated in the table between it and its two tables, of every row as they are
        // paired. What fails there is the compare's: two columns of kinds that cannot be held against each other.)
        if (t.Decl.IsCompare && BetweenOf(t) is { } between && !ReferenceEquals(between, t))
            foreach (var c in between.Columns)
            {
                if (c.Kind != ColumnKind.Computed || c.Calc?.Made is not Cells { Failed.Length: > 0 } cells) continue;
                foreach (var code in cells.Failed.GroupBy(r => cells.Values.FailedAt(r)!.Code))
                {
                    int first = code.First(), count = code.Count();
                    var label = LabelShown(between, first);
                    var rows = count == 1 ? $"row {Quote(label)}" : $"{count} rows, first {Quote(label)}";
                    Error(code.Key, $"{cells.Values.FailedAt(first)!.Message} [{rows}]", t.Decl.At, t.Name, c.Name);
                }
            }
        // (A table that reads a file and chooses or orders its rows, `where`, `sort`, `top`, or files put in the order of
        // time: what it calculates is calculated in the table under it that reads them, which has no name, and its own
        // columns are those of that one. What failed there was said nowhere, a column all #SR201 under a `sort` with "0
        // errors" beside it: of the rows this table has. Found while Soro-Lab r107 was looked into, DESIGN.md §11.399.)
        if (t.Reads != null)
            foreach (var c in t.Columns)
            {
                if (c.Decl is { SaidByItsReader: true } || !FailedUnder(c)) continue;
                var failing = new List<int>();
                for (int r = 0; r < t.RowCount; r++) if (GetCell(t, r, c) is ErrorValue) failing.Add(r);
                foreach (var code in failing.GroupBy(r => ((ErrorValue)GetCell(t, r, c)).Code))
                {
                    int first = code.First(), count = code.Count();
                    var label = LabelShown(t, first);
                    var rows = count == 1 ? $"row {Quote(label)}" : $"{count} rows, first {Quote(label)}";
                    Error(code.Key, $"{MaskedIn(((ErrorValue)GetCell(t, first, c)).Message, t, first, c)} [{rows}]", c.Decl?.At ?? t.Decl.At, t.Name, c.Name);
                }
                if (Written(c))
                    foreach (int r in failing.Take(MaxDataErrors - DataErrors.Count)) DataErrors.Add((t, r, c, (ErrorValue)GetCell(t, r, c)));
            }
        static bool Written(Column c)
        {
            for (var of = c; of != null; of = of.LinkedTo) if (of.Raw is FieldColumn) return true;
            return false;
        }
        static bool FailedUnder(Column c)
        {
            for (var of = c.LinkedTo; of != null; of = of.LinkedTo)
                if (of.Calc?.Made is Cells { Failed.Length: > 0 }) return true;
            return false;
        }
        foreach (var c in t.Columns)
        {
            if (c.Calc?.Made is not Cells { Failed.Length: > 0 } cells) continue;
            // (A column of the row that ends a pair's row: said by the cell that reads it, see ColDecl.OfEndRow.)
            if (c.Decl is { SaidByItsReader: true }) continue;
            // (Of a pivot of several keys, a combination no row stands behind is left out where it is shown, and what fails
            // there is not said: `開始 - prev(終了)` of a writer's third run, which it never had. DESIGN.md §11.114.)
            var failed = t.Groups is { Sets.Length: >= 2 } groups ? cells.Failed.Where(r => groups.Rows(r).Count > 0) : cells.Failed;
            foreach (var code in failed.GroupBy(r => cells.Values.FailedAt(r)!.Code))
            {
                int first = code.First(), count = code.Count();
                var label = LabelShown(t, first);
                var rows = count == 1 ? $"row {Quote(label)}" : $"{count} rows, first {Quote(label)}";
                Error(code.Key, $"{MaskedIn(cells.Values.FailedAt(first)!.Message, t, first, c)} [{rows}]", c.Decl?.At ?? t.Decl.At, t.Name, c.Name);
            }
            if (c.Raw is FieldColumn)
                foreach (int r in cells.Failed)
                {
                    if (DataErrors.Count >= MaxDataErrors) break;
                    DataErrors.Add((t, r, c, cells.Values.FailedAt(r)!));
                }
        }
    }

    // Of a table without rows: the columns whose formulas read a name nothing is called by. No cell of theirs is worked
    // out to say it, and the table has rows another day (the errors of a log that had none today). A unit for each
    // column, which reads what the names were looked up among. See WrongName.
    void NamesOfNoRows(TableData t)
    {
        // (A table made of several: what is said for each source is a column of that source's rows, a table the book
        // makes of its own. Of a source without rows, `other = levle` under a column, as Failed says it of one with rows.)
        foreach (var p in t.Decl.Parts)
            if (_keyed.TryGetValue($"{t.Key}/part {p.Alias}", out var part)) NamesOfNoRows(part, t, p.Alias);
        NamesOfNoRows(t, t, null);
    }

    void NamesOfNoRows(TableData t, TableData said, string? source)
    {
        if (t.RowCount > 0 || t.Key == null) return;
        foreach (var c in t.Columns)
        {
            if (c.Kind is ColumnKind.Data or ColumnKind.Linked || c.Decl?.Formula is not { } formula || c.Decl.SaidByItsReader) continue;
            Made(new LeafKey("names", c.Name, t.Key), new Green(c.Decl, formula, c.CellIndex), () =>
            {
                if (WrongName(formula.Root, RowCtx(t, 0, formula, null, c)) is not { } unknown) return false;
                // (Calculated beside a column of the source's of the same name, `日時 (source 1)`: the name the book writes.)
                var name = source == null || c.Decl.At == null ? c.Name : said.Decl.Cols.FirstOrDefault(d => d.At == c.Decl.At)?.Name ?? c.Name;
                Error(unknown.Code, source == null ? unknown.Message : $"of {source} = {formula.Text}: {unknown.Message}", c.Decl.At, said.Name, name);
                return true;
            });
        }
    }

    // Two tables of the book whose times are written in zones of their own (a robot's log in `+09:00`, a service's in
    // `Z`), in a book that says no zone: a time is read as its clock shows it, so where a row of the one is held against
    // the rows of the other (`after`, `before`, `around`, a comparison, a difference) the two are hours apart, and the
    // row found is another, or none. Said once, with the line that puts it right: with `zone` said, each time written
    // with a zone is moved to it as it is read. (Within one table of several sources they are moved already, which is why
    // the rows looked right there. Soro-Lab F0003, DESIGN.md §11.178.) A unit that reads the tables' rows.
    void ZonesApart()
    {
        if (Decl.Zone != null) return;
        var tables = Tables.Where(t => t.Key != null && t.Decl.Parts.Count == 0 && t.Columns.Any(c => c.Zones != null)).ToList();
        if (tables.Count < 2) return;
        Made(new LeafKey("zonesApart", "book"), new Green([.. tables.Select(t => (object?)t.Key)]), () =>
        {
            var each = new List<(TableData Table, Column Column, string Zone, TimeSpan Offset)>();
            var unzoned = new List<(TableData Table, Column Column)>();
            foreach (var t in tables)
            {
                Note(t.Rows);
                Listed(FactKey.Columns, t);
                // (The column its rows are in time by, when a file holds it; else the first of times a file holds.)
                var time = TimeOf(t) is { Zones: not null } told ? told : t.Columns.First(c => c.Zones != null);
                if (time.Zones is [{ Length: > 0 } zone] && OffsetWritten(zone) is { } offset) each.Add((t, time, zone, offset));
                else if (time.Zones is [""]) unzoned.Add((t, time));
            }
            // One table writes its zone and another writes none: whether the two are of one clock is not known, and was
            // not said (a log in `Z` beside one of a machine in +09:00 that writes no zone: `after`, a difference, nine
            // hours off without a word). Told, as within a table of several sources. DESIGN.md §11.293.
            // (Not of two that a table of several sources puts together: it says so itself, of its column.)
            var together = Tables.Where(t => t.Decl.Parts.Count > 0).Select(t => t.Decl.Parts.Where(p => !p.IsFile).Select(p => p.Source).ToHashSet()).ToList();
            unzoned.RemoveAll(u => together.Any(s => s.Contains(u.Table.Name) && each.Any(z => s.Contains(z.Table.Name))));
            if (each.Select(z => z.Offset).Distinct().Count() < 2 && each.Count > 0 && unzoned.Count > 0)
            {
                var (known, bare) = (each[0], unzoned[0]);
                Say(new Diagnostic("SR228", Severity.Info, $"the times of '{known.Table.Name}' are written in {known.Zone} and those of '{bare.Table.Name}' say no zone{(unzoned.Count > 1 ? $" (nor do those of {string.Join(", ", unzoned.Skip(1).Select(z => $"'{z.Table.Name}'"))})" : "")}: a time is read as its clock shows it, so where the two are not of one clock, a row of the one held against the rows of the other (`after`, `before`, `around`, a comparison, a difference) is hours from the moment it is. Say the clock to tell them by, under `book`: zone +09:00 (those written without one are of it, and those written with another are moved to it)", 0, bare.Table.Name, bare.Column.Name), bare.Table.Decl.At);
                return true;
            }
            if (each.Select(z => z.Offset).Distinct().Count() < 2) return false;
            var (first, other) = (each[0], each.First(z => z.Offset != each[0].Offset));
            var apart = (first.Offset - other.Offset).Duration();
            Say(new Diagnostic("SR228", Severity.Warning, $"the times of '{first.Table.Name}' are written in {first.Zone} and those of '{other.Table.Name}' in {other.Zone}{(each.Count > 2 ? $" ({string.Join(", ", each.Skip(1).Where(z => z != other).Select(z => $"'{z.Table.Name}' {z.Zone}"))})" : "")}: a time is read as its clock shows it, so a row of the one held against the rows of the other (`after`, `before`, `around`, a comparison, a difference) is {(apart.Minutes == 0 ? $"{apart.TotalHours:0} hours" : $"{(int)apart.TotalHours}:{apart.Minutes:00}")} from the moment it is. Say the zone to tell them all in, under `book`: zone {Tables.Select(t => t.Decl.WrittenBy ?? t.Decl.Zone).FirstOrDefault(z => z != null) ?? (OffsetWritten(first.Zone) == TimeSpan.Zero ? other.Zone : first.Zone)} (each time written with another is then moved to it)", 0, other.Table.Name, other.Column.Name), other.Table.Decl.At);
            return true;
        });
    }

    // What level() could make no level of (`UiPath.Studio.Helm`: a line read a column off, or a level it does not
    // know): kept as it is, so it came out as a level of its own, a column of a pivot, without a word. Said, with how
    // many and the first row (DESIGN.md §11.105). A unit, which reads the column: a keystroke elsewhere in the book
    // takes it as it was, and of a file's table, each chunk's odd levels are a unit of their own, so a log that grows
    // is read again only in its new chunks.
    void OddLevels(TableData t)
    {
        void Of(TableData table, Column c, string? source, string name)
        {
            if (c.Decl?.Formula is not { Root: CallExpr { Name: "level" } } formula || table.Key == null) return;
            Made(new LeafKey("oddLevels", c.Name, table.Key), new Green(c.Decl.At, t.Name, name, source), () =>
            {
                Note(table.Rows);
                Note(table, c);
                var odd = new Dictionary<string, (int First, int Count)>();
                void Add(IReadOnlyDictionary<string, (int First, int Count)> found, int firstRow)
                {
                    foreach (var (level, (first, count)) in found)
                        odd[level] = odd.TryGetValue(level, out var was) ? (was.First, was.Count + count) : (firstRow + first, count);
                }
                if (table.Segments.Count > 0)
                    foreach (var s in table.Segments)
                    {
                        _stop.ThrowIfCancellationRequested();
                        Add(OfChunk(table, s, ("oddLevels", c.Name), () => OddIn(table, c, s.FirstRow, s.Cells.Rows.Length, chunk: true)), s.FirstRow);
                    }
                else Add(OddIn(table, c, 0, table.RowCount, chunk: false), 0);
                if (odd.Count == 0) return false;

                var most = odd.OrderByDescending(o => o.Value.Count).ToList();
                var first = most[0].Value.First;
                var where = PlaceName(table, first) ?? LabelShown(table, first);
                Say(new Diagnostic("SR236", Severity.Warning,
                    $"{(source == null ? "" : source + " = ")}{formula.Text} made no level of {most.Sum(o => o.Value.Count):#,0} rows ({string.Join(", ", most.Take(3).Select(o => $"'{o.Key}' {o.Value.Count:#,0}"))}{(most.Count > 3 ? ", …" : "")}; the first at {where}): "
                    + "a line read a column off (see the line), or a level of its own (Trace, Debug, Info, Warn, Error, Fatal are what it makes)", 0, t.Name, name), c.Decl.At);
                return true;
            });
        }
        foreach (var p in t.Decl.Parts)
            if (_keyed.TryGetValue($"{t.Key}/part {p.Alias}", out var part))
                foreach (var c in part.Columns)
                    Of(part, c, p.Alias, c.Decl?.At == null ? c.Name : t.Decl.Cols.FirstOrDefault(d => d.At == c.Decl.At)?.Name ?? c.Name);
        foreach (var c in t.Columns) Of(t, c, null, c.Name);
    }

    // (Of a class of its own: the levels are those of another part of the book's class, whose fields may be set after this part's.)
    static class Known
    {
        public static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> Levels =
            LogLevels.Select(l => l.Level).ToFrozenSet(StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();
    }

    // The levels level() could not make of some rows (from `from`, `count` of them): each with its first row, counted
    // from `from`, and how many. Of a chunk, read at its own rows.
    Dictionary<string, (int First, int Count)> OddIn(TableData table, Column c, int from, int count, bool chunk)
    {
        var odd = new Dictionary<string, (int First, int Count)>();
        for (int i = 0; i < count; i++)
        {
            if ((i & 0xFFF) == 0xFFF) _stop.ThrowIfCancellationRequested();
            Value v;
            if (chunk) { At(table, from + i); v = Read(table, from + i, c); }
            else v = GetCell(table, from + i, c);
            var said = Format(v).AsSpan().Trim();
            if (said.Length == 0 || Known.Levels.Contains(said)) continue;
            var level = said.ToString();
            odd[level] = odd.TryGetValue(level, out var was) ? (was.First, was.Count + 1) : (i, 1);
        }
        return odd;
    }

    /// <summary>
    /// How a formula that says `and` and `or` side by side without parentheses is read (`and` first, as everywhere):
    /// `A or (B and C)`. Null when it says them apart. DESIGN.md §11.105.
    /// </summary>
    internal static string? MixedLogic(Formula f) => MixedLogicFixes(f)?.Read;

    /// <summary>
    /// A formula that says `and` and `or` side by side without parentheses: how it is read, what of it is written so, and
    /// the fixes that write the parentheses (DESIGN.md §3.44): as it is read, and the other way, `(A or B) and C`, when
    /// there is one other way (one `and` beside the `or`, of two parts).
    /// </summary>
    internal static (string Read, IReadOnlyList<Fix> Fixes)? MixedLogicFixes(Formula f)
    {
        // (An `and` written in parentheses stands alone; one the parser put under an `or` was not.)
        static bool Bare(Expr e) => !e.Grouped;
        bool BareAnd(Expr e) => e is BinaryExpr { Op: "and" } && Bare(e);
        BinaryExpr? Find(Expr e) => e switch
        {
            BinaryExpr { Op: "or" } b when BareAnd(b.Left) || BareAnd(b.Right) => b,
            BinaryExpr b => Find(b.Left) ?? Find(b.Right),
            UnaryExpr u => Find(u.Operand),
            MemberExpr m => Find(m.Of),
            CallExpr c => c.Args.Select(Find).FirstOrDefault(s => s != null) ?? (c.Arg == null ? null : Find(c.Arg)) ?? (c.Where == null ? null : Find(c.Where)),
            _ => null,
        };
        string Part(Expr e) => BareAnd(e) ? $"({f.Slice(e)})" : f.Slice(e);
        if (Find(f.Root) is not { } either) return null;
        string read = $"{Part(either.Left)} or {Part(either.Right)}", written = f.Slice(either);
        var fixes = new List<Fix> { new($"Write it as it is read: {read}", [new Edit(written, read)]) };
        // The other way: the `or` first. Only of `A or B and C` and `A and B or C` (not of an `and` on each side, nor of
        // `A or B and C and D`, `A or B or C and D` and `A and B and C or D`, which have more ways than two).
        string? other = (either.Left, either.Right) switch
        {
            (var l, BinaryExpr { Op: "and" } r) when !BareAnd(l) && l is not BinaryExpr { Op: "or" } && BareAnd(r) && r.Left is not BinaryExpr { Op: "and" } =>
                $"({f.Slice(l)} or {f.Slice(r.Left)}) and {f.Slice(r.Right)}",
            (BinaryExpr { Op: "and" } l, var r) when BareAnd(l) && !BareAnd(r) && l.Left is not BinaryExpr { Op: "and" } =>
                $"{f.Slice(l.Left)} and ({f.Slice(l.Right)} or {f.Slice(r)})",
            _ => null,
        };
        if (other != null) fixes.Add(new($"Write it as {other}", [new Edit(written, other)]));
        return (read, fixes);
    }

    // Each formula of the book that says `and` and `or` without parentheses: said, with how it is read. Read as meant
    // or not, whoever wrote it could not tell (DESIGN.md §11.105).
    void Logic()
    {
        void Of(Formula? f, Statement at, string? table, string? column = null)
        {
            if (f != null && MixedLogicFixes(f) is { } mixed)
                Say(new Diagnostic("SR237", Severity.Warning, $"`and` and `or` without parentheses: read as {mixed.Read}. Write the parentheses as it is meant", 0, table, column) { Fixes = mixed.Fixes }, at);
        }
        foreach (var v in Decl.Values) Of(v.Formula, v.At, null);
        foreach (var c in Decl.Checks) Of(c.Formula, c.At, null);
        foreach (var t in Decl.Tables)
        {
            Of(t.Where, t.At, t.Name);
            foreach (var c in t.Checks) Of(c.Formula, c.At, t.Name);
            foreach (var c in t.Cols)
            {
                Of(c.Formula, c.At, t.Name, c.Name);
                foreach (var f in c.ByPart ?? []) Of(f, c.At, t.Name, c.Name);
            }
        }
        foreach (var m in Decl.Marks) Of(m.Condition, m.At, null);
    }

    static string Quote(string row) => row.StartsWith("row ") ? row[4..] : $"'{row}'";

    // The totals of a table (`total`): a unit, which reads the columns totalled.
    void Totals(TableData t)
    {
        if (t.Decl.Totals.Count == 0) return;
        var made = Made(new LeafKey("totals", t.Key!), new Green([t.Decl.At, .. t.Decl.Totals]), () =>
        {
            Note(t.Rows);
            var totals = new Dictionary<string, Value>();
            // In a pivot, `cell` stands for all the columns it spreads out, whatever the data names them.
            var names = t.Decl.Totals.SelectMany(n => t.Decl.IsPivot && n == "cell" ? t.Columns.Where(c => c.Kind == ColumnKind.Cell).Select(c => c.Name) : [n]);
            foreach (var name in names)
            {
                var c = t.Find(name);
                if (c == null) { Error("SR205", $"'{t.Name}' has no column '{name}' to total (columns: {ColumnNames(t)})", t.Decl.At, t.Name); continue; }

                Value total;
                // Of a file's table, added up chunk by chunk (DESIGN.md §11.27): when the log grows, only its new chunks.
                // (Not all plain numbers of one unit: gone through row by row, which says what is wrong. A table that has the
                // rows of a file's table in an order of its own, the same: §11.48.)
                if (ByChunks("sum", t, c) is NumberValue byChunks)
                {
                    totals[name] = byChunks;
                    continue;
                }
                var values = Enumerable.Range(0, t.RowCount).Select(r => Read(t, r, c)).ToList();
                if (values.OfType<ErrorValue>().FirstOrDefault() is { } error) total = error;
                else if (values.Any(v => v is EmptyValue))
                    total = Err("SR306", $"{values.Count(v => v is EmptyValue)} of the {values.Count} cells of '{name}' are empty, and an empty cell is not zero: total a column that says what they count as (col NAME = {name} ?? <value>)");
                else total = Combine("sum", values, name);

                totals[name] = total;
                if (total is ErrorValue { Propagated: false } e) Error(e.Code, $"total of '{name}': {e.Message}", t.Decl.At, t.Name, name);
            }
            return totals;
        });
        foreach (var (name, total) in made) t.Totals[name] = total;
    }

    // ---- checks ----

    // A `check`: a unit, which reads what its condition reads, and the rows of its table.
    void RunCheck(CheckDecl check, TableData? t) =>
        Checks.Add(Made(new LeafKey("check", check, t?.Key), new Green(check, AsShown), () =>
        {
            if (t != null) Note(t.Rows);
            return Check(check, t);
        }));

    // How a check came out over some rows (from 0 there): those it did not hold for, how many it could not decide, and
    // the first error it met (with its row; -1: none, as a check that comes to neither true nor false has).
    sealed record Checked(int[] Failed, int Undecided, ErrorValue? Error, int ErrorRow);

    Checked CheckRows(CheckDecl check, TableData? t, int first, int count)
    {
        var failed = new List<int>();
        int undecided = 0, errorRow = -1;
        ErrorValue? error = null;
        for (int i = 0; i < count; i++)
        {
            if (t != null) At(t, first + i);
            var v = Eval(check.Formula.Root, RowCtx(t, first + i, check.Formula, null));
            switch (v)
            {
                case BoolValue { B: true }:
                    break;
                case BoolValue:
                    failed.Add(i);
                    break;
                case ErrorValue e:
                    undecided++;
                    if (!e.Propagated && error == null) (error, errorRow) = (e, i);
                    break;
                default:
                    undecided++;
                    error ??= Err("SR404", $"a check must come to true or false, but this is {Kind(v)}");
                    break;
            }
        }
        return new Checked([.. failed], undecided, error, errorRow);
    }

    CheckResult Check(CheckDecl check, TableData? t)
    {
        int rows = t?.RowCount ?? 1, notEvaluated = 0;
        var failedRows = new List<int>();
        ErrorValue? error = null;
        string errorRow = "";

        // Of a file's table, chunk by chunk, each a unit of its own (DESIGN.md §11.5): after an edit only the chunk it
        // touched is checked again.
        // (A name it reads that nothing is called by: undecided, of every row and of a table of none. A check of a table
        // without rows held, and one at the margin whose count went over no row. See WrongName.)
        // (Of a pivot, the rows it has: a check under one with `top 10` was said not to hold for a row the pivot does not
        // list, and for a combination no row stands behind. Had; DESIGN.md §11.519.)
        var had = t is { Segments.Count: 0, Decl.IsPivot: true } ? Had(t) : null;
        if (had != null) rows = had.Count;
        var unknown = WrongName(check.Formula.Root, RowCtx(t, 0, check.Formula, null));
        if (unknown != null) (error, notEvaluated) = (unknown, Math.Max(rows, 1));
        var parts = unknown != null ? []
            : t is { Segments.Count: > 0 }
            ? t.Segments.Select(s => (First: s.FirstRow, Of: OfChunk(t, s, ("check", check), () => CheckRows(check, t, s.FirstRow, s.Cells.Rows.Length))))
            : had != null ? [.. had.Select(r => (First: r, Of: CheckRows(check, t, r, 1)))]
            : [(First: 0, Of: CheckRows(check, t, 0, rows))];
        foreach (var (first, of) in parts)
        {
            foreach (int r in of.Failed) failedRows.Add(first + r);
            notEvaluated += of.Undecided;
            if (error == null && of.Error != null) (error, errorRow) = (of.Error, t == null || of.ErrorRow < 0 ? "" : LabelShown(t, first + of.ErrorRow));
        }
        int failed = failedRows.Count;
        // What it saw at the first rows it did not hold for.
        var details = new List<string>();
        foreach (int r in failedRows.Take(3))
        {
            var trace = new List<(string Text, Value Value)>();
            var ctx = RowCtx(t, r, check.Formula, trace);
            Eval(check.Formula.Root, ctx);
            details.Add(Describe(t, r, check.Formula, ctx, trace));
        }

        // (`all(…)` at the margin: for how many rows it does not hold, and where the first is, not `all(…) = 2`.)
        if (t == null && failedRows.Count > 0 && Failing(check.Formula) is { } notAll) details = [notAll];
        // (`count(TABLE where …) = 0` written out: the count, and where the first of the rows is.)
        else if (t == null && failedRows.Count > 0 && FirstOfCounted(check.Formula) is { } firstCounted) details.Add(firstCounted);
        // (The check a compare is: how its rows agree, not `count(…) = 6`. DESIGN.md §11.248.)
        if (t == null && failedRows.Count > 0 && Tables.FirstOrDefault(c => c.Decl.IsCompare && ReferenceEquals(c.Decl.At, check.At)) is { } compare && Agreement(compare) is { Length: > 0 } agreement)
            details = [$"{agreement} (the table '{compare.Name}' has the rows: {compare.Name} where {BookParser.CompareState} != \"same\")"];

        // (With a label, it is named by it, and the formula is said after it: DESIGN.md §11.88.)
        var text = check.Label is { } label ? $"\"{label}\" (`{check.Formula.Text}`)" : check.Name is { } itsName ? $"{itsName} (`{check.Formula.Text}`)" : $"`{check.Formula.Text}`";
        if (failed > 0)
        {
            var more = failed > details.Count ? $"; and {failed - details.Count} more" : "";
            var scope = t == null ? "" : $" for {failed} of {rows} rows";
            Say(new Diagnostic(check.Warn ? "SR402" : "SR401", check.Warn ? Severity.Warning : Severity.Error,
                $"check {text} does not hold{scope}: {string.Join("; ", details)}{more}", 0, t?.Name), check.At);
        }
        // (One that holds and could not but hold: said, for the ✓ it gets says nothing of the data.)
        var tells = Telling.All;
        if (t == null && failed == 0 && error == null && notEvaluated == 0 && Vacuous(check.Formula) is { } vacuous)
        {
            Say(new Diagnostic("SR275", Severity.Warning, $"check {text} {vacuous}", 0), check.At);
            tells = Telling.Nothing;
        }
        // (One that holds of logs this folder has no file of: said, a note. It holds of no rows, in a case that was not
        // sent them; the table said they may not be there, and a check of them is not a mistake of the case.)
        string? noLog = failed == 0 && error == null && notEvaluated == 0 ? OfNoLog(check.Formula, t) : null;
        if (noLog != null)
        {
            Say(new Diagnostic("SR284", Severity.Info, $"check {text} {noLog}", 0, t?.Name), check.At);
            tells = Telling.Nothing;
        }
        // (One that holds of any row where a beginning or an end may be meant: said, for the ✓ is of the weaker claim.
        // Its sign is `✓?` while that is said: a ✓ beside the finding was taken for the claim borne out. Soro-Lab r57.)
        else if (noLog == null && failed == 0 && error == null && notEvaluated == 0 && (PartlyOfNoLog(check.Formula, t) ?? AnyRowDoes(check.Formula, t) ?? (t == null ? AsManyNotTheSame(check.Formula) ?? AsManyRowsApart(check.Formula) ?? EveryOfNone(check.Formula) : null)) is { } weak)
        {
            Say(new Diagnostic("SR282", Severity.Info, $"check {text} may say less than it is meant to: {weak}", 0, t?.Name), check.At);
            if (tells == Telling.All) tells = Telling.Less;
        }
        if (error != null)
            Error(error.Code, $"check {text}: {error.Message}{(errorRow.Length > 0 ? $" [row {Quote(errorRow)}]" : "")}", check.At, t?.Name);
        else if (notEvaluated > 0)
            Say(new Diagnostic("SR403", Severity.Warning, $"check {text} could not be decided{(t == null ? "" : $" for {notEvaluated} of {rows} rows")} because of the errors it depends on", 0, t?.Name), check.At);

        return new CheckResult(check, t?.Name, rows, failed, notEvaluated, failedRows) { Tells = tells };
    }

    // A claim that two kinds of rows are of as many things, `countDistinct(logs.元 where 失敗) = countDistinct(logs.元
    // where 種類 = "StandaloneUpdate")`, written for "each StandaloneUpdate file has a failure": the numbers are the same,
    // the things need not be (a file of another kind with a failure, and one StandaloneUpdate file without, hold it).
    // That each of the one has the other is said with the conditions of both on one side; written so, nothing is said
    // here (one side's conditions are all among the other's). Null of anything else. (Soro-Lab r85, DESIGN.md §11.339.)
    string? AsManyNotTheSame(Formula f)
    {
        static IEnumerable<Expr> Each(Expr? e) => e switch
        {
            null => [],
            BinaryExpr { Op: "and" } both => Each(both.Left).Concat(Each(both.Right)),
            _ => [e],
        };
        static string Bare(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\s+", "");
        if (f.Root is not BinaryExpr { Op: "=", Left: CallExpr { Name: "countDistinct", Arg: { } la, By.Count: 0 } left, Right: CallExpr { Name: "countDistinct", Arg: { } ra, By.Count: 0 } right }
            || Bare(f.Slice(la)) != Bare(f.Slice(ra)) || left.Where == null && right.Where == null) return null;
        // (A part that is an `or` keeps its brackets where it is put beside another with `and`.)
        (string Text, string Bare) Part(Expr c) => (c is BinaryExpr { Op: "or" } && !f.Slice(c).TrimStart().StartsWith('(') ? $"({f.Slice(c).Trim()})" : f.Slice(c).Trim(), Bare(f.Slice(c)).Trim('(', ')'));
        var l = Each(left.Where).Select(Part).ToList();
        var r = Each(right.Where).Select(Part).ToList();
        if (l.All(c => r.Any(o => o.Bare == c.Bare)) || r.All(c => l.Any(o => o.Bare == c.Bare))) return null;
        string what = f.Slice(la).Trim(), all = string.Join(" and ", r.Select(c => c.Text));
        string only = string.Join(" and ", l.Where(c => !r.Any(o => o.Bare == c.Bare)).Select(c => c.Text));
        string said = $"the two sides count as many of {what}, not the same ones (one where `{string.Join(" and ", l.Select(c => c.Text))}` need not be one where `{all}`)";
        // (Of a column of a table, as it is said: of each row where the one holds, a row of the same value where the other
        // does, `by` its column. Whether the one is of the thing itself or of some of its rows. Soro-Lab r90, §11.347.)
        if (la is PathExpr { Segs: [NameSeg { Name: var ofTable }, NameSeg { Name: var ofColumn }] })
            return $"{said}: that each {ofColumn} with a row where `{all}` has a row where `{only}` is all({ofTable} where {all}, any({ofTable} where {only} same {ofColumn}))";
        // (Both conditions on one side say it where `all` is of the thing itself, as a kind of file is of every row of
        // the file: no value of it is of rows where it holds and of rows where it does not. Where it is of some rows
        // only (the line that says the version, and another that is the error), no row is of both, and the count
        // is 0: then a pivot of the things says it.)
        if (Of(what, all))
            return $"{said}: that every one where `{all}` is one where `{only}` too is countDistinct({what} where {all} and {only}) = countDistinct({what} where {all})";
        string table = la is PathExpr { Segs: [NameSeg t, NameSeg c] } ? t.Name : "TABLE", column = la is PathExpr { Segs: [_, NameSeg col] } ? col.Name : what;
        return $"{said}: that every one with a row where `{all}` has a row where `{only}` too is said of a pivot of them, `pivot perKey from {table}` with `rows {column}`, `col some = count(where {all})` and `col matching = count(where {only})`, and `check all(perKey where some > 0, matching > 0)`";
    }

    // Whether a condition is of the thing a value of a column names: of every row of it or of none (`種類 =
    // "StandaloneUpdate"` of a file, with `logs.元` its stem).
    bool Of(string what, string condition)
    {
        try
        {
            Value Asked(string formula) => ExprParser.Parse(formula) is var asked ? Eval(asked.Root, new Ctx(null, 0, null, asked, null)) : EmptyValue.Instance;
            Value Count(string where) => Asked($"countDistinct({what} where {where})");
            Value all = Asked($"countDistinct({what})");
            return (Count(condition), Count($"not ({condition})"), all) is (NumberValue yes, NumberValue no, NumberValue every) && yes.N + no.N == every.N;
        }
        catch (Soro.Syntax.SyntaxException) { return false; }
    }

    // What a failed check saw: both sides of the comparison, then every name in it with its value.
    string Describe(TableData? t, int row, Formula formula, Ctx ctx, List<(string Text, Value Value)> trace)
    {
        var parts = new List<(string Text, Value Value)>();
        if (formula.Root is BinaryExpr { Op: "=" or "!=" or "<" or "<=" or ">" or ">=" } cmp)
        {
            foreach (var side in new[] { cmp.Left, cmp.Right })
            {
                if (side is NumberLit or TextLit or DateLit or MonthLit or BoolLit or EmptyLit) continue;
                parts.Add((formula.Slice(side), Eval(side, ctx.Quiet())));
            }
        }
        foreach (var entry in trace)
            if (!parts.Any(p => p.Text == entry.Text)) parts.Add(entry);

        var seen = string.Join(", ", parts.Select(p => $"{p.Text} = {Seen(p.Value, p.Text, t)}"));
        return t == null ? seen : $"{LabelShown(t, row)} ({seen})";
    }

    // (`of`, `t`: the formula it comes of, and the table it is of a row of. What is masked is hidden: see Shown.)
    string Seen(Value v, string of, TableData? t) => v switch
    {
        EmptyValue => "empty",
        ErrorValue e => $"error {e.Code}",
        TextValue when Shown(v, of, t) is var text => text == Masked ? text : Lexer.Literal(text),
        // (What a formula was made of is said with the digits to make it again by hand: from `円周率 = 3.1416` and
        // `傾き = 4.031` a calculator gets 9.7945, and the answer was 9.7936. DESIGN.md §11.184.)
        NumberValue n when Shown(v, of, t) is var text => text == Format(v) ? Closely(n) : text,
        _ => Shown(v, of, t),
    };

    /// <summary>A number with ten digits that tell, where it is shown with fewer: for what is calculated on from it.</summary>
    string Closely(NumberValue n)
    {
        decimal shown = n.Percent ? n.N * 100 : n.N;
        int usual = n.Percent ? 1 : Decimals(shown);
        if (shown == 0 || Math.Round(shown, usual) == shown) return Format(n);
        int digits = Math.Clamp(9 - (int)Math.Floor(Math.Log10((double)Math.Abs(shown))), usual, 12);
        string text = shown.ToString((n.Plain ? "0." : "#,##0.") + new string('#', digits), System.Globalization.CultureInfo.InvariantCulture);
        return n.Percent ? text + "%" : n.Unit.IsNone || n.Unit.IsAny ? text : text + " " + n.Unit;
    }

    // ---- explaining one cell ----

    /// <summary>
    /// Says how one cell got its value: `明細["設計"].金額` gives the formula, the value of each
    /// name in it for that row, and the result.
    /// </summary>
    public string Explain(string cell)
        // (What the book made of a pair or a compare with a `where` goes by a name of no line: said by the name written.)
        => ByItsName(Explained(cell));

    string Explained(string cell)
    {
        if (Wider(cell) is { } wider) return wider.Explain(cell);
        Formula formula;
        try { formula = ExprParser.Parse(cell); }
        catch (SyntaxException ex) { return No($"cannot read '{cell}': {ex.Message}"); }

        // (What could not be explained says why, and is marked so as a question is: §11.235. A cell that is an error
        // is explained all the same: how it came to be one is the answer.)
        const string usage = "name a cell as TABLE[KEY].COLUMN, or by what its row is, first(TABLE where …).COLUMN, MARK.COLUMN; or a value by its name";
        // (`first(回 where …).回復`, `印.重さ`: the row by what it is, as a formula takes it. `回[1].回復` was refused with those
        // words, and they were refused in turn. Soro-Lab r119, DESIGN.md §11.417.)
        var (said, of) = formula.Root switch
        {
            MemberExpr { Names: [var last], Of: CallExpr { IsAggregate: true } call } => ((Expr?)call, last),
            PathExpr { Segs: [NameSeg mark, NameSeg last] } when _values.ContainsKey(mark.Name) => (new PathExpr([mark], 0, 0), last.Name),
            _ => (null, ""),
        };
        if (said != null)
        {
            var one = Eval(said, new Ctx(null, 0, null, formula, null));
            if (one is ErrorValue none) return No(none.Message);
            if (one is EmptyValue) return No($"no row is `{cell.Trim()[..^(of.Length + 1)].TrimEnd()}`, so no cell of it can be explained");
            if (one is not RowValue at || Of(at) is not { } its) return No(usage);
            return its.Find(of) is { } its1 ? ExplainCell(its, at.Row, its1) : No($"'{its.Name}' has no column '{of}' (columns: {ColumnNames(its)})");
        }
        if (formula.Root is not PathExpr path) return No(usage);
        var head = ((NameSeg)path.Segs[0]).Name;
        var sb = new StringBuilder();

        if (path.Segs.Count == 1 && _values.TryGetValue(head, out var slot))
        {
            var trace = new List<(string Text, Value Value)>();
            var v = Eval(slot.Decl.Formula.Root, new Ctx(null, 0, null, slot.Decl.Formula, trace));
            sb.AppendLine($"{head} = {slot.Decl.Formula.Text}   ({WrittenAt(slot.Decl.At)})");
            foreach (var (text, value) in trace) sb.AppendLine($"  {text} = {Seen(value, text, null)}");
            sb.Append($"  => {Result(v, head, null)}");
            return sb.ToString();
        }

        if (path.Segs.Count == 1 && !_tables.ContainsKey(head)) return No($"unknown value '{head}': {usage}");
        if (path.Segs is not [NameSeg, IndexSeg index, NameSeg columnSeg]) return No(usage);
        if (!_tables.TryGetValue(head, out var table))
        {
            var near = Tables.Select(t => t.Name).FirstOrDefault(t => string.Equals(t, head, StringComparison.OrdinalIgnoreCase));
            return No($"unknown table '{head}' (tables: {TableNames()}){(near != null ? $"; there is '{near}'" : "")}");
        }

        var rowValue = EvalPath(new PathExpr([path.Segs[0], index], 0, 0), new Ctx(null, 0, null, formula, null));
        if (rowValue is ErrorValue rowError) return No(rowError.Message);
        int row = ((RowValue)rowValue).Row;
        var column = table.Find(columnSeg.Name);
        if (column == null) return No($"'{head}' has no column '{columnSeg.Name}' (columns: {ColumnNames(table)})");
        return ExplainCell(table, row, column);
    }

    /// <summary>How the cell at a row and a column got its value.</summary>
    /// <param name="saidAs">The cell as it was asked, when it is explained where it is calculated: in the table of every
    /// row that a compare with a `where` is kept of, the same table to its reader, with other numbers of its rows.</param>
    public string ExplainCell(TableData table, int row, Column column, string? saidAs = null)
    {
        var sb = new StringBuilder();
        var head = table.Name;

        // Written the way a formula names the cell, so it can be pasted back.
        var label = saidAs ?? (table.Keys.Count == 0 ? $"{head} row {row + 1}, {column.Name}"
            : $"{head}[{string.Join(", ", table.Keys.Select(k => Seen(Read(table, row, k), k.Name, table)))}].{column.Name}");
        var result = GetCell(table, row, column);
        // (A column that stands in another table, where that one calculates it: said as it is calculated there, not
        // only where it stands. `振り子["70"].T` gave "is 'T' of '振り子' ["70"]" and no formula. DESIGN.md §11.184.)
        if (column.Kind == ColumnKind.Linked && Home(table, row, column) is var (at, atRow, atColumn) && atColumn.Kind is ColumnKind.Computed or ColumnKind.Cell or ColumnKind.Linked && !ReferenceEquals(at, table))
        {
            // (The table of every row of a compare with a `where`, `c_whole`, is the compare to its reader: "c row 3, state
            // is 'state' of 'c': c row 6, …" said the same table twice, by two numbers. DESIGN.md §11.457.)
            // (And from a table made of the compare, the row is said by its number among the rows the compare keeps.)
            if (at.Decl.KeptAs is { } written && written != table.Name && _tables.GetValueOrDefault(written) is { } kept && ReferenceEquals(kept.Source, at)
                && kept.Find(atColumn.Name) is { } keptColumn && (kept.RowMap == null ? atRow : Array.IndexOf(kept.RowMap, atRow)) is >= 0 and var keptRow)
                return $"{label} is '{keptColumn.Name}' of '{kept.Name}':\n{ExplainCell(kept, keptRow, keptColumn)}";
            bool same = (at.Decl.KeptAs ?? at.Name) == table.Name;
            string there = ExplainCell(at, atRow, atColumn, same ? label : null);
            return same ? there : $"{label} is '{atColumn.Name}' of '{at.Name}':\n{there}";
        }
        switch (column.Kind)
        {
            case ColumnKind.Computed or ColumnKind.Cell:
            {
                var f = column.Decl!.Formula!;
                var trace = new List<(string Text, Value Value)>();
                Eval(f.Root, RowCtx(table, row, f, trace, column));
                // (The two columns a compare makes are of no formula a book writes: `state = compared()` was said.)
                if (table.Compares && column.Name is BookParser.CompareState or BookParser.CompareDiffers && ComparedOf(table) is { } held)
                    sb.AppendLine($"{label} is {(column.Name == BookParser.CompareState ? "how the rows" : "the columns in which the rows")} of '{held.LeftName}' and '{held.RightName}' {(column.Name == BookParser.CompareState ? "agree" : "differ")}, as the compare holds them against each other   ({WrittenAt(column.Decl.At)})");
                else sb.AppendLine($"{label} = {f.Text}   ({WrittenAt(column.Decl.At)})");
                if (column.CellIndex >= 0 && table.Groups != null)
                    sb.AppendLine($"  over the {table.Groups.Rows(row, column.CellIndex).Count} rows of '{table.Source!.Name}' where {table.Decl.PivotCols} is {column.Name}");
                foreach (var (text, value) in trace) sb.AppendLine($"  {text} = {Seen(value, text, table)}{(text == This ? ToItsEnd(table, row, f) : "")}");
                break;
            }
            case ColumnKind.Linked:
                sb.AppendLine(Home(table, row, column) is var (home, homeRow, homeColumn)
                    ? $"{label} is '{homeColumn.Name}' of '{home.Name}'{(home.Keys.Count > 0 ? $" [{string.Join(", ", home.Keys.Select(k => Seen(Read(home, homeRow, k), k.Name, home)))}]" : $", row {homeRow + 1}")}"
                    : $"{label} is empty: no row of the joined table goes with this row");
                break;
            default:
                sb.AppendLine(table.Groups != null
                    ? $"{label} is a value of '{column.Name}' in '{table.Source!.Name}'; {table.Groups.Rows(row).Count} rows stand behind this row"
                    : $"{label} is data from {table.Origin}, data row {row + 1}");
                break;
        }
        sb.Append($"  => {Result(result, column.Name, table)}");
        return sb.ToString();
    }

    // Of the row of a pair that asks, named by the row that begins it: where it ends, and what `before`, `after` and `during`
    // are from. `this = Update.log:944` was read as "after this is after its first row", and `after this.終了` asked for as a
    // change of the grammar, which it was not. Soro-Lab r119, DESIGN.md §11.417.
    string ToItsEnd(TableData table, int row, Formula f)
    {
        if (PairOf(table)?.Decl.PairEnd is not { } end) return "";
        var at = Eval(ExprParser.Parse($"{end.Name}.at").Root, RowCtx(table, row, f, null));
        string from = $"`before {This}` is before the first of them, `after {This}` after the last, `during {This}` from the one to the other";
        return at switch
        {
            EmptyValue => $", which has not ended (`before {This}` is before it)",
            ErrorValue => "",
            _ => $" to {Format(at)} ({from})",
        };
    }

    string Result(Value v, string of, TableData? t) => v is ErrorValue e ? $"error {e.Code}: {Hidden(e.Message)}" : Seen(v, of, t) + SpanOnPage(v);

    // A length of time as a page of the book says it, beside the value: a book that writes `spans "d日h時間m分s秒"` reads
    // `4:10:22.060` in an answer and 4時間10分 on its page, and the two were held against each other by eye. Of one
    // value alone (a cell of a table is as a formula writes it), and of a book that says how. Soro-Lab r112, DESIGN.md §11.408.
    internal string SpanOnPage(Value v) => Decl.Spans != null && v is SpanValue { S: var span } && span != TimeSpan.Zero ? $" (on a page: {SpanSaid(span, Decl.Spans)})" : "";

    // ---- for a grid ----

    readonly Dictionary<string, Dictionary<int, string>> _rowStates = new();

    /// <summary>The rows of a table a check does not hold for: `fail`, or `warn` when only checks marked warn fail.</summary>
    public IReadOnlyDictionary<int, string> RowStates(TableData t)
    {
        // (The editor asks for rows while the preview of the same book is put together on another thread: kept without a
        // lock, the dictionary broke, and the rows asked for were answered with an exception. DESIGN.md §11.391.)
        lock (_rowStates)
        {
            if (_rowStates.TryGetValue(t.Name, out var states)) return states;
            states = new Dictionary<int, string>();
            foreach (var check in Checks.Where(c => c.Table == t.Name))
                foreach (int r in check.FailedRows)
                    if (!check.Decl.Warn || !states.ContainsKey(r)) states[r] = check.Decl.Warn ? "warn" : "fail";
            return _rowStates[t.Name] = states;
        }
    }

    /// <summary>A value as another program takes it from the clipboard: a number without its unit and its commas.</summary>
    public string Plain(Value v) => v switch
    {
        NumberValue { Percent: true } n => KeyText(n with { N = n.N * 100 }) + "%",
        ErrorValue => "",
        _ => KeyText(v),
    };

    /// <summary>The row of a table written on a line (from 0) of one of its CSV files, or -1.</summary>
    public int RowAtLine(TableData t, string file, int line)
    {
        var data = t;
        // The tables between this one and the one that reads the file: a row of the file is found in each in turn.
        var over = new List<TableData>();
        while (!data.Decl.IsPivot && data.Source != null) { over.Add(data); data = data.Source; }
        foreach (var s in data.Segments)
        {
            if (!string.Equals(s.File, file, Workbook.PathComparison)) continue;
            var (record, _) = s.Tree.RecordAtLine(line);
            if (record < s.FirstRecord || record >= s.FirstRecord + s.Chunk.Length) continue;
            int at = Array.IndexOf(s.Cells.Rows, s.Chunk[record - s.FirstRecord]);
            int row = at < 0 ? -1 : s.FirstRow + at;
            // A table that takes only some of the rows, or in another order: where the row is there, if it is.
            for (int k = over.Count - 1; k >= 0 && row >= 0; k--) if (over[k].RowMap is { } map) row = Array.IndexOf(map, row);
            return row;
        }
        return -1;
    }
}
