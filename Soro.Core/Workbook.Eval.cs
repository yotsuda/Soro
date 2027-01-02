using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    /// <summary>Where an expression is being calculated: a row of a table, or no table for a `value` or a top-level `check`.</summary>
    sealed class Ctx(TableData? table, int row, Ctx? outer, Formula formula, List<(string Text, Value Value)>? trace, int cell = -1, bool grouped = false)
    {
        public TableData? Table => table;
        public int Row => row;
        public Ctx? Outer => outer;
        public Formula Formula => formula;
        public List<(string Text, Value Value)>? Trace => trace;

        /// <summary>
        /// On a row of a pivot: an aggregate without a table name runs over the rows of the source
        /// behind this row, and in a cell (<see cref="Cell"/> from 0) only those of that spread value.
        /// </summary>
        public PivotGroups? Pivot => grouped ? table?.Groups : null;

        /// <summary>In a question that groups (`T show count() by k`): an aggregate without a table name runs over these rows.</summary>
        public RowSet? Group { get; init; }

        /// <summary>
        /// The rows a table is, where it is narrowed: on a row an aggregate of a group goes over (a row of a pivot, a group
        /// of a question), the rows of the group; on a row a question lists, those its `where` keeps. A window there (prev,
        /// next, cumsum, runs) and an aggregate without a table's name are of these rows, not of every row of the table:
        /// what a pivot of the group alone would say (DESIGN.md §11.124). Null: the table whole.
        /// </summary>
        public RowSet? Among { get; init; }
        public int Cell => cell;

        /// <summary>The rows the table of this row is narrowed to; null when it is whole here.</summary>
        public RowSet? Narrowed => Among is { } among && ReferenceEquals(among.Source, table) ? among : null;

        /// <summary>
        /// Where an aggregate reads what it reads once, not of each row it goes over: the time after `after`, `before`,
        /// `during`, `around` and `at`, how long `within` is, which percentile, how many rows `last` takes. Between the
        /// brackets of an aggregate the row that asks is `this` wherever it is written: here `this` is this row itself
        /// (`during this`), `this.開始` its column, and a name alone is no column of it, but a name of the book (a value,
        /// a mark, a table). DESIGN.md §11.276.
        /// </summary>
        public bool Asking { get; init; }

        public Ctx Quiet() => trace == null ? this : new Ctx(table, row, outer, formula, null, cell, grouped) { Group = Group, Among = Among, Asking = Asking };
        // (On a row of the table narrowed, it stays so: what a window there reads of another row is read among the same rows.)
        // (A row of a pivot an aggregate goes over is its group there too, as where its own columns stand: `count(PIVOT
        // where count() > 3)` counted the pivot's rows in its condition, three of them on each, and kept none, where a
        // table made from the pivot with that `where` kept the groups of more than three rows. DESIGN.md §11.443.)
        public Ctx Inner(TableData t, int r) => new(t, r, this, formula, null, grouped: t.Groups != null) { Among = Among is { } among && ReferenceEquals(among.Source, t) ? among : null };
        /// <summary>The same place, the table narrowed to these rows (null: whole again, as an aggregate of a table named goes over it).</summary>
        public Ctx Amid(RowSet? rows) => ReferenceEquals(rows, Among) ? this : new Ctx(table, row, outer, formula, trace, cell, grouped) { Group = Group, Among = rows, Asking = Asking };
        /// <summary>The same place, as what an aggregate reads once is read there (see <see cref="Asking"/>).</summary>
        public Ctx Asked() => Asking ? this : new Ctx(table, row, outer, formula, trace, cell, grouped) { Group = Group, Among = Among, Asking = true };
        /// <summary>The same place, as the row itself reads: an aggregate written in what is read once stands on this row, as any on it.</summary>
        public Ctx Plain() => !Asking ? this : new Ctx(table, row, outer, formula, trace, cell, grouped) { Group = Group, Among = Among };
    }

    /// <summary>
    /// Some rows of a table, in its order: what the table is narrowed to somewhere (Ctx.Among). What is worked out of them
    /// (the order of a window over them, what a group of them comes to, the sums of a cumsum) is kept with them, by the call
    /// that asks and the group of it (`by`): there for the next of them that asks, and gone with them. (Kept by a name of
    /// the rows in the book's own tables, a question of 20,000 groups left 20,000 windows behind it, and made a text of
    /// each to look by on every row.)
    /// </summary>
    internal sealed class RowSet(TableData source, IReadOnlyList<int> rows)
    {
        public TableData Source => source;
        public IReadOnlyList<int> Rows => rows;

        readonly Dictionary<(CallExpr Call, string Group, char What), object> _kept = new();

        public T? Kept<T>(CallExpr call, string group, char what) where T : class
        {
            lock (_kept) return _kept.TryGetValue((call, group, what), out var kept) ? (T)kept : null;
        }

        /// <summary>Keeps it, unless another came first (`anew`: in its place): the one kept is returned.</summary>
        public T Keep<T>(CallExpr call, string group, char what, T made, bool anew = false) where T : class
        {
            lock (_kept)
            {
                if (!anew && _kept.TryGetValue((call, group, what), out var kept)) return (T)kept;
                _kept[(call, group, what)] = made;
                return made;
            }
        }
    }

    // A formula on a row of a table. In a pivot, a column's formula sees the rows behind its row,
    // and a cell's formula only those that also belong to its column.
    static Ctx RowCtx(TableData? t, int row, Formula formula, List<(string Text, Value Value)>? trace, Column? cell = null) =>
        new(t, row, null, formula, trace, cell?.CellIndex ?? -1, grouped: true);

    static ErrorValue Err(string code, string message) => new(code, message);

    static string Kind(Value v) => v switch
    {
        NumberValue { Unit: var u } when !u.IsNone && !u.IsAny => $"a number in {u}",
        NumberValue => "a plain number",
        TextValue => "text",
        DateValue => "a date",
        DateTimeValue => "a date and time",
        SpanValue => "a length of time",
        MonthValue => "a month of a year (yearMonth)",
        BoolValue => "true/false",
        RowValue r => $"a row of '{r.Table}'",
        FitValue f => $"the fit '{f.Fit}' (a line: its parts are read after a point, {f.Fit}.slope)",
        EmptyValue => "empty",
        _ => "an error",
    };

    // ---- cells ----

    internal static bool IsAside(TableData t, Column c) => t.Aside.Count > 0 && c.Raw is FieldColumn field && t.Aside.Contains(field.Field);

    /// <summary>The value of a cell, calculated the first time it is asked for.</summary>
    public Value GetCell(TableData t, int row, Column c)
    {
#if DEBUG
        if (UnnotedOut != null) Unnoted(t, c);
#endif
        // A cell of the file its table leaves out (`exclude`): empty, wherever it is read. DESIGN.md §11.201.
        if (c.Kind == ColumnKind.Data && t.Decl.Excludes.Count > 0 && LeftOut(t, row, c)) return EmptyValue.Instance;
        // A column of a large file that the book does not speak of: read when asked for, kept nowhere, checked by nobody.
        if (IsAside(t, c)) return CutAt(ParseData(c.Raw![row], c), t, row);
        if (IsThrough(c)) return Through(t, row, c);
        var v = c.Cells[row];
        if (v is not null) return v;      // (not != : a value is a record, whose == asks Equals)
        // (The first time a cell of the column is asked for: its cells may be those of the version before.)
        if (c.Calc == null && Settle(t, c) != null && c.Cells[row] is { } kept) return kept;

        // (A cell to work out: here it is seen that the book is not to be calculated any further.)
        _stop.ThrowIfCancellationRequested();
        // (Beside others: the cells of its own row only. Another row may be another thread's.)
        if (t_beside is { } beside && (!ReferenceEquals(t, beside.Table) || row != beside.Row)) Alone($"working out a cell of another row ({t.Name}.{c.Name})");
        var cells = c.Cells;
        cells.Begin(row);
        Interlocked.Increment(ref c.Working);
        int meanwhile = t_foundMeanwhile;
        // What the cell reads is noted to its column's unit. (A column of a table without a key has none: what it reads is
        // of whoever asked.)
        var unit = c.Calc is { Done: false } making && !ReferenceEquals(making, Settling) ? making : null;
        Making? before = unit != null ? Enter(unit, t, row) : null;
        int said = unit?.Said.Count ?? 0;
        try
        {
            v = c.Kind switch
            {
                // A table made from another shows that one's cell; with a `join`, the cell of the table the column came from
                // (empty where that table has no row for this one).
                ColumnKind.Linked => Linked(t, row, c),
                ColumnKind.Data => CutAt(ParseData(c.Raw![row], c), t, row),
                // (A day before the first row of what the column is of, or after its last: nothing is known of it there.)
                ColumnKind.Cell when Beyond(t, row, c.CellIndex) => EmptyValue.Instance,
                _ when c.Decl?.OfSource is { } of && t.Decl.IsPivot && BeyondOf(t, row, of) => EmptyValue.Instance,
                // (A name its formula reads that nothing is called by: that, on every row, read there or not. See WrongName.)
                _ => Formed(t, row, c, c.Decl!.Formula!),
            };
        }
        catch (Exception e)
        {
            cells.Abandon(row);
            // (Worked out ahead, and met a table not made yet: the cell says what it says when it is worked out. See NotAhead.)
            if (e is NotMadeYet && unit != null) Unsay(unit, said);
            throw;
        }
        finally
        {
            Interlocked.Decrement(ref c.Working);
            if (before is { } was) Leave(was);
        }

        // (Asked for while its column is looked at, by a way round: not kept, as nothing noted what it read.)
        // (Or while a column of times is being found, having met what is so only meanwhile: see t_foundMeanwhile.)
        if (ReferenceEquals(c.Calc, Settling) || t_foundMeanwhile != meanwhile && FindingTime) cells.Abandon(row);
        else cells.Set(row, v);
        return v;
    }

    Value Formed(TableData t, int row, Column c, Formula formula)
    {
        var on = RowCtx(t, row, formula, null, c);
        if (WrongName(formula.Root, on) is { } wrong) return wrong;
        var v = Eval(formula.Root, on);
        // (A subset is the rows its `where` keeps, as any `where` does: a row of which an empty cell leaves it untold is none
        // of them. It was a mistake on that row, where the same condition under a table or in an aggregate left the row
        // out; `not NAME` is every other row. DESIGN.md §11.406.)
        v = ApplyType(c.Decl?.Subset == true ? Chooses(v) : v, c);
        // (A time the name of the file says, `filename "{開始:datetime …}"`: of the clock the table's lines are written by,
        // and told by the book's as theirs are. See PrepareCsv.)
        return c.Into is { } into && v is DateTimeValue { T: var at } ? new DateTimeValue(InZone("", at, into)) : v;
    }

    /// <summary>Whether a subset leaves out some row as an empty cell leaves its condition untold: Excel, which compares a "" with a number, would keep it.</summary>
    public bool LeavesUntold(TableData t, Column c)
    {
        if (c.Decl is not { Subset: true, Formula: { } formula }) return false;
        for (int r = 0; r < t.RowCount; r++) if (Unsaid(Eval(formula.Root, RowCtx(t, r, formula, null, c)))) return true;
        return false;
    }

    // `rows 日 = 時刻.date every day` with `across 元`: every day from the first to the last is a row, a day nothing
    // happened a 0. Of each column spread across, the same holds from the first day it has a row to the last: outside
    // them its cell is empty, not 0. (A log that keeps fewer days than the others stood at 0 on the days it had no file
    // left of: "nothing happened", where nothing is known. Asked for three times. DESIGN.md §11.131.)
    // For each spread value of such a pivot: the first and the last place, among the days (or months), it has a row at.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TableData, Tuple<int, int, int[], int[]>?> _reach = new();

    // The same of a column said to be of one source, `col 心拍 = count(where …) of robot`: the first and the last key
    // (a day, a month) that source has a row at, as the keys are written; outside them the column is empty.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TableData, System.Collections.Concurrent.ConcurrentDictionary<string, Tuple<string, string>>> _reachOf = new();
    static readonly Formula SourceOfRow = ExprParser.Parse("source()");

    bool BeyondOf(TableData t, int row, string source)
    {
        if (t.Decl.PivotRows.FirstOrDefault(t.Decl.PivotEvery.ContainsKey) is not { } keyName || t.Source is not { } rows || t.Find(keyName) is not { } key) return false;
        // (A day of the week has no first and last of a source: every one of them is in its time. §11.299.)
        if (GetCell(t, row, key) is TextValue { S: var day } && WeekdayRank(day) != null) return false;
        var reach = _reachOf.GetValue(t, _ => new()).GetOrAdd(source, _ =>
        {
            string? first = null, last = null;
            if (rows.Find(_madeFor.GetValueOrDefault((t.Name, keyName), keyName)) is { } at)
                for (int r = 0; r < rows.RowCount; r++)
                {
                    if (Eval(SourceOfRow.Root, RowCtx(rows, r, SourceOfRow, null)) is not TextValue { S: var of } || of != source) continue;
                    string k = KeyText(GetCell(rows, r, at));
                    if (k.Length == 0) continue;
                    if (first == null || string.CompareOrdinal(k, first) < 0) first = k;
                    if (last == null || string.CompareOrdinal(k, last) > 0) last = k;
                }
            // (No row of it at all: empty everywhere.)
            return Tuple.Create(first ?? "￿", last ?? "");
        });
        string mine = KeyText(GetCell(t, row, key));
        return string.CompareOrdinal(mine, reach.Item1) < 0 || string.CompareOrdinal(mine, reach.Item2) > 0;
    }

    bool Beyond(TableData t, int row, int cell)
    {
        // (Columns that run without a gap themselves, `across 時 = 時刻.hour every 1`: a column of no rows is 0, as a row is.)
        if (cell < 0 || t.Groups is not { Across: { } across } groups || !t.Decl.PivotRows.Any(t.Decl.PivotEvery.ContainsKey)
            || t.Decl.PivotCols is { } spread && t.Decl.PivotEvery.ContainsKey(spread)) return false;
        var reach = _reach.GetValue(t, _ =>
        {
            int key = t.Decl.PivotRows.FindIndex(t.Decl.PivotEvery.ContainsKey);
            if (key < 0 || key >= groups.Sets.Length) return null;
            // (Of the days of the week: none is outside the time of a column. §11.299.)
            if (groups.Sets[key].Values.Any(v => v is TextValue { S: var day } && WeekdayRank(day) != null)) return null;
            int after = 1;
            for (int k = key + 1; k < groups.Sets.Length; k++) after *= groups.Sets[k].Values.Count;
            int count = groups.Sets[key].Values.Count;
            var first = Enumerable.Repeat(int.MaxValue, across.Values.Count).ToArray();
            var last = Enumerable.Repeat(-1, across.Values.Count).ToArray();
            for (int g = 0; g < t.RowCount; g++)
            {
                int at = g / after % count;
                for (int j = 0; j < first.Length; j++)
                    if ((at < first[j] || at > last[j]) && groups.Rows(g, j).Count > 0) (first[j], last[j]) = (Math.Min(first[j], at), Math.Max(last[j], at));
            }
            return Tuple.Create(after, count, first, last);
        });
        if (reach == null) return false;
        int place = row / reach.Item1 % reach.Item2;
        return place < reach.Item3[cell] || place > reach.Item4[cell];
    }

    /// <summary>
    /// A column of a table made from another that shows the source's column (not one that came by a `join`): it keeps
    /// no cells. Its cell is the source's, at the row this one is there, read through it each time (DESIGN.md §11.7: a
    /// table of 731,179 rows the book made of a log's rows kept a copy of each of its 13 columns, worked out on one thread).
    /// </summary>
    internal static bool IsThrough(Column c) => c is { Kind: ColumnKind.Linked, Joined: null };

    // The cell a column linked to its source's shows: the source's (through all the tables between), at the row this one
    // is there; empty where there is none.
    Value Through(TableData t, int row, Column c)
    {
        if (Home(ref t, ref row, ref c) is { } none) return none;
        if (!IsAside(t, c) && c.Cells.IsBusy(row))
        {
            if (FindingTime) t_foundMeanwhile++;
            return Err("SR305", $"'{t.Name}.{c.Name}' depends on itself");
        }
        var v = GetCell(t, row, c);
        return v is ErrorValue e ? e with { Propagated = true } : v;
    }

    // The table, row and column a column linked to its source's stands for; or empty, when there is no such row.
    static Value? Home(ref TableData t, ref int row, ref Column c)
    {
        while (IsThrough(c))
        {
            if (t.Source == null || c.LinkedTo == null) return EmptyValue.Instance;
            row = t.SourceRow(row);
            if (row < 0 || row >= t.Source.RowCount) return EmptyValue.Instance;
            (t, c) = (t.Source, c.LinkedTo);
        }
        return null;
    }

    // The cell a cell of a column that came by a `join` shows: of the table it came from (empty where no row of it goes
    // with this one).
    Value Linked(TableData t, int row, Column c)
    {
        var joined = c.Joined!;
        for (int i = 0; i < joined.Count; i++)
        {
            var (table, rows, column) = joined[i];
            if (rows[row] < 0) continue;
            var v = Read(table, rows[row], column);
            // (A time of a source written in another zone than the table's: the moment it is, by the table's clock.)
            return c.Shifts is { } shifts && shifts[i] != TimeSpan.Zero && v is DateTimeValue at ? at with { T = at.T + shifts[i] } : v;
        }
        return EmptyValue.Instance;
    }

    // Whether the cell is being worked out (one that reads it reads itself).
    static bool IsBusy(TableData t, int row, Column c) =>
        (!IsThrough(c) || Home(ref t, ref row, ref c) == null) && !IsAside(t, c) && c.Cells.IsBusy(row);

    // Reading a cell from a formula: an error that started elsewhere is marked, so it is reported once.
    Value Read(TableData t, int row, Column c)
    {
        Note(t, row, c);
        if (IsBusy(t, row, c))
        {
            if (FindingTime) t_foundMeanwhile++;
            return Err("SR305", $"'{t.Name}.{c.Name}' depends on itself");
        }
        var v = GetCell(t, row, c);
        return v is ErrorValue e ? e with { Propagated = true } : v;
    }

    Value ReadValue(ValueSlot slot)
    {
        // (Asked for while it is calculated, or looked at: by a way round, it reads itself.)
        if (slot.Value == null && slot.Busy || Settle(slot) is not { } unit) return Err("SR305", $"value '{slot.Decl.Name}' depends on itself");
        Note(unit);
        return slot.Value is ErrorValue err ? err with { Propagated = true } : slot.Value!;
    }

    // ---- a number of seconds and a length of time (DESIGN.md §11.187) ----

    static readonly Unit Second = Unit.Of("s");

    /// <summary>How many seconds one of a unit is, when it is one of the words a length of time is written with, alone (s, ms, min, h, d): else null.</summary>
    internal static decimal? SecondsPer(Unit unit) => unit.Seconds;

    /// <summary>A number in s, ms, min, h or d as the length of time it is, or null of a number in another unit or in none.</summary>
    internal static SpanValue? AsSpan(NumberValue n)
    {
        if (SecondsPer(n.Unit) is not { } per) return null;
        try { return new SpanValue(TimeSpan.FromTicks((long)Math.Round(n.N * per * TimeSpan.TicksPerSecond))); }
        catch (OverflowException) { return null; }
    }

    /// <summary>A length of time as its seconds, a number in s: what it is where it is multiplied with or divided by numbers of other units (m / 2s is in m/s).</summary>
    static NumberValue Seconds(SpanValue span) => new((decimal)span.S.Ticks / TimeSpan.TicksPerSecond, Second);

    /// <summary>
    /// A number in ms, min, h or d as the number in s it is; any other number, itself. What such a number is told the
    /// same by: a length of time is its seconds there (One), and `=` has 1000 ms the same as 1s. (Past what a number
    /// holds: itself.)
    /// </summary>
    internal static NumberValue InSeconds(NumberValue n)
    {
        if (SecondsPer(n.Unit) is not { } per || per == 1) return n;
        try { return new NumberValue(n.N * per, Second); }
        catch (OverflowException) { return n; }
    }

    /// <summary>
    /// The seconds of a length of time and of a number in s, ms, min, h or d: what they are held against one another
    /// by, compared, told the same and put in order, with nothing rounded. Null of anything else (and of a number
    /// past what a number holds).
    /// </summary>
    internal static decimal? SecondsOf(Value v)
    {
        if (v is SpanValue span) return (decimal)span.S.Ticks / TimeSpan.TicksPerSecond;
        if (v is not NumberValue n || SecondsPer(n.Unit) is not { } per) return null;
        if (per == 1) return n.N;
        try { return n.N * per; }
        catch (OverflowException) { return null; }
    }

    // The seconds a value is held against a length of time by: its own (SecondsOf), and of a nought of no unit yet, what
    // adding up no rows comes to, nought. (`sum(所要 where …) < 5min` of no rows was "cannot compare a plain number with
    // a length of time", where the same sum of a column in ms was held against it, and `same` and a pivot had that
    // nought one with a length of no time. DESIGN.md §11.486.)
    static decimal? BesideTime(Value v) => SecondsOf(v) ?? (v is NumberValue { Unit.IsAny: true } nought ? nought.N : null);

    // A formula's type says what its result must be: `: %` shows a ratio as a percentage, a unit is checked; and how it is
    // shown: `col x : int = 100%` is 1, not 100% (code review of 2026-12-22, 4).
    Value ApplyType(Value v, Column c) => Typed(v, c.Type, c.Decl?.Beside ?? c.Name, c.Decl is { Codes: true }, c.Decl?.Formula?.Text);

    // What a formula comes to, held to the type said after it: of a column, and of a value (`value g = … : m/s²`).
    Value Typed(Value v, ColType type, string name, bool codes, string? formula)
    {
        // (A length of time under `: s` is its seconds, under `: ms` its milliseconds; a number in s under `: timespan` the length it is.)
        if (v is SpanValue span && type is { Kind: TypeKind.Unit, Unit: { } declared } && SecondsPer(declared) is { } per) return new NumberValue(Seconds(span).N / per, declared);
        if (v is NumberValue counted && type.Kind == TypeKind.TimeSpan && AsSpan(counted) is { } length) return length;
        // (A cell that is empty for a row that is not there, `col took = ended - began` of what nothing ended, `col 前 =
        // prev(時刻)` of the first row, is that in its cell too: what another column calculates of it, `took / 1min`, is
        // empty as it is written in one formula, where it was a mistake, "an empty cell is not zero", of every such row.
        // DESIGN.md §11.464, which takes back the last line of §11.123.)
        if (v is EmptyValue) return v;
        // (And a text of no letters is an empty cell, wherever it is counted, grouped or matched: `= ""` and `is empty` said so, and what tells
        // values apart did not, each in its way. Code review of 2026-12-24, 2; DESIGN.md §11.430.)
        if (v is TextValue { S.Length: 0 }) return EmptyValue.Instance;
        if (codes && v is NumberValue code) v = code with { Plain = true };
        if (v is ErrorValue || type.Kind == TypeKind.Infer) return v;
        // (What is not a number is checked too: `col 日 = 時刻 : date` held a time and was read as a day, `col x = "foo" : m`
        // a text where a length was looked for, with nothing said. A day under `: datetime` is that day at its start, as
        // a file's cell is read. Code review of 2026-12-21, 3.)
        if (v is not NumberValue n)
            return (type.Kind, v) switch
            {
                (TypeKind.Text, TextValue said) when type.Level => Level(said.S) is var level && level == said.S ? v : new TextValue(level),
                (TypeKind.Text, TextValue) or (TypeKind.Date, DateValue) or (TypeKind.DateTime, DateTimeValue) or (TypeKind.TimeSpan, SpanValue)
                    or (TypeKind.Month, MonthValue) or (TypeKind.Bool, BoolValue) => v,
                (TypeKind.DateTime, DateValue day) => new DateTimeValue(day.D.ToDateTime(TimeOnly.MinValue)),
                (TypeKind.Ref, RowValue r) when type.Table is { } of && r.Table == of.Name => v,
                (TypeKind.Date, DateTimeValue) => Err("SR302", $"'{name}' is declared date, but its formula gives a date and time: its day is (…).date"),
                // (A unit the book says to be so much time, `unit コマ = 90min`: no length of time itself, DESIGN.md §11.489,
                // and what turns one into it is said, as of a number in another unit of its kind.)
                (TypeKind.Unit, SpanValue) when type.Unit is { } of => Err("SR302", $"'{name}' is declared {type}, but its formula gives {Kind(v)}{Converted(Unit.Of("s"), of, formula)}"),
                _ => Err("SR302", $"'{name}' is declared {type}, but its formula gives {Kind(v)}"),
            };
        switch (type.Kind)
        {
            case TypeKind.Percent:
                return n.Unit.IsNone || n.Unit.IsAny ? n with { Percent = true }
                    : Err("SR302", $"'{name}' is declared %, but its formula gives {Kind(n)}");
            case TypeKind.Unit:
                return Unit.Compatible(n.Unit, type.Unit!) ? n with { Unit = type.Unit!, Percent = false }
                    : Err("SR302", $"'{name}' is declared {type.Unit}, but its formula gives {Kind(n)}{Converted(n.Unit, type.Unit!, formula)}");
            case TypeKind.Int or TypeKind.Number:
                if (!(n.Unit.IsNone || n.Unit.IsAny)) return Err("SR302", $"'{name}' is declared {type}, but its formula gives {Kind(n)}");
                // (`: int` says a whole number, of a formula as of a column a file holds: 合計 / 3 is no count of people.)
                if (type.Kind == TypeKind.Int && n.N != decimal.Truncate(n.N))
                    return Err("SR320", $"'{name}' is declared int, but its formula gives {n.N.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}, which is not a whole number: write round(…), floor(…) or ceil(…), or declare it a number");
                return n with { Unit = Unit.None, Percent = false };
            default:
                return Err("SR302", $"'{name}' is declared {type}, but its formula gives {Kind(n)}");
        }
    }

    // ---- one unit as another: `長さ in m` (DESIGN.md §11.190) ----

    // The units a number is turned into another by, each as so many of what it is made of: the SI's and the litre.
    // A unit not among them, with or without a prefix (円, 人日, 件), is turned into none: nothing is guessed of it.
    static readonly HashSet<string> BaseUnits = ["m", "g", "s", "L", "mol", "A", "K", "cd", "N", "J", "W", "Pa", "V", "C", "Hz", "Ω", "cal", "B"];
    static readonly (string Prefix, decimal Times)[] Prefixes =
        [("G", 1_000_000_000m), ("M", 1_000_000m), ("k", 1000m), ("d", 0.1m), ("c", 0.01m), ("m", 0.001m), ("µ", 0.000001m), ("μ", 0.000001m), ("u", 0.000001m), ("n", 0.000000001m), ("p", 0.000000000001m)];

    // One of the units Soro knows by itself, as one of the base units and how many of it one is: cm is 0.01 m, min 60 s.
    // Null: none of them (a unit of the book's own, or nobody's).
    static (string Base, decimal Times)? KnownAs(string name)
    {
        if (SpanSeconds(name) is { } seconds) return ("s", seconds);
        if (name == "l") return ("L", 1);
        if (BaseUnits.Contains(name)) return (name, 1);
        foreach (var (prefix, by) in Prefixes)
            if (name.Length > prefix.Length && name.StartsWith(prefix, StringComparison.Ordinal) && name[prefix.Length..] is var rest && (BaseUnits.Contains(rest) || rest == "l"))
                return (rest == "l" ? "L" : rest, by);
        return null;
    }

    /// <summary>Whether a unit's name is one Soro knows by itself, written without a `unit` line: the SI's with their prefixes, the litre, the words of time.</summary>
    public static bool UnitKnown(string name) => KnownAs(name) != null;

    // A unit as the units nothing is said of (the base units Soro knows, and those of the book's own that are no
    // number of another), and how many of them one is: cm is 0.01 m, mg/L 0.001 g/L, 人月 20 人日 where the book says
    // `unit 人月 = 20人日`. Null: said round in a ring (`unit a = 2b`, `unit b = 3a`), which is said at its line.
    //
    // How many is two numbers, one over the other, and nothing is divided here: what a unit under a line is so many of
    // (the h of km/h, the ダース of 円/ダース) goes below. One over 3600, or over 12, is no decimal, and a number turned
    // by it came out beside itself: `36km/h in m/s` was shown as 10 m/s and was not equal to 10m/s.
    // (Too many for a number, `Gm4`: an OverflowException, which who asks says.)
    internal (Unit Base, decimal Up, decimal Down)? Based(Unit unit, int deep = 0)
    {
        if (deep > 32) return null;
        var made = Unit.None;
        decimal up = 1, down = 1;
        foreach (var (name, power) in unit.Parts)
        {
            (Unit Base, decimal Up, decimal Down) one;
            if (KnownAs(name) is var (of, each)) one = (Unit.Of(of), each, 1);
            else
            {
                // (What the book says of a unit of its own: a line written or changed makes what was turned by it again.)
                NoteUnits();
                if (Decl.Units.GetValueOrDefault(name) is { Of: { } another, Times: { } many })
                {
                    if (Based(another, deep + 1) is not var (below, over, under)) return null;
                    one = (below, over * many, under);
                }
                else one = (Unit.Of(name), 1, 1);
            }
            if (one.Base.Power(power) is not { } raised) return null;
            made = made.Multiply(raised);
            for (int i = 0; i < Math.Abs(power); i++)
                (up, down) = power > 0 ? (up * one.Up, down * one.Down) : (up * one.Down, down * one.Up);
        }
        return (made, up, down);
    }

    // What a number of one unit is multiplied by, and then divided by, to be a number of another of its kind (km/h in
    // m/s: by 1000, then by 3600), or null where the two are not of one kind.
    (decimal Up, decimal Down)? Turning(Unit from, Unit to) => from.Equals(to) ? (1, 1) :
        Based(from) is var (a, up, down) && Based(to) is var (b, over, under) && a.Equals(b) ? (up * under, down * over) : null;

    // A number turned so: multiplied first and divided once, so that what comes out even is even (1.5h in min is 90,
    // 1200円/ダース in 円/個 is 100). Where the product is too large for a number and the answer is not, divided first.
    static decimal AsManyOf(decimal n, (decimal Up, decimal Down) by)
    {
        if (by.Up == by.Down) return n;
        try { return n * by.Up / by.Down; }
        catch (OverflowException) { return n * (by.Up / by.Down); }
    }

    /// <summary>How many of one unit one of another is (cm in m: 0.01), or null where the two are not of one kind (or one is too many of the other for a number).</summary>
    internal decimal? Factor(Unit from, Unit to)
    {
        try { return Turning(from, to) is var (up, down) ? AsManyOf(1, (up, down)) : null; }
        catch (OverflowException) { return null; }
    }

    // Of a number in one unit declared another of its kind (cm declared m): how to write it. A type checks a unit and
    // does not change it (what is written stays what it says); `in` does. Soro-Lab F0040.
    string Converted(Unit given, Unit declared, string? formula)
    {
        if (given.IsNone || given.IsAny || Factor(given, declared) is null) return "";
        string written = formula == null ? "it" : ExprParser.Parse(formula).Root is PathExpr ? formula : $"({formula})";
        return $". A type checks a unit and does not change it: write {written} in {declared}";
    }

    // `長さ in m`: a number of a unit as so many of another of its kind; a length of time as so many seconds, minutes….
    Value InUnit(CallExpr c, Ctx ctx)
    {
        var v = Eval(c.Args[0], ctx);
        if (v is ErrorValue) return v;
        if (v is EmptyValue) return v;
        if (v is SpanValue span) v = Seconds(span);
        string to = ((TextLit)c.Args[1]).Value, said = ctx.Formula.Slice(c.Args[0]);
        // (`count(A where …) / count(A) in %`: a share, shown as a percentage, as `: %` shows a column's. A page wrapped it
        // in `text(…, "0%")`. Soro-Lab r64, DESIGN.md §11.298.)
        if (to == "%")
            return v is NumberValue { Unit: var plain } share && (plain.IsNone || plain.IsAny) ? share with { Percent = true, Unit = Unit.None }
                : Err("SR302", $"'{said} in %' shows a share as a percentage, but '{said}' is {Kind(v)}: a share is a plain number, of two of the same unit (A / B)");
        Unit.TryParse(to, out var unit);
        // (`id in 失敗`, a table where a unit is written: whether a row of it has the same.)
        if (_tables.ContainsKey(to)) return Err("SR303", ExprParser.OneOfTheirs(said, to, "", false));
        if (v is not NumberValue { Percent: false } n) return Err("SR303", $"'{said} in {to}' turns a number of a unit into another, but '{said}' is {Kind(v)}");
        if (n.Unit.IsAny) return n with { Unit = unit };
        try
        {
            if (Turning(n.Unit, unit) is not { } by)
                return Err("SR302", n.Unit.IsNone
                    ? $"'{said}' is a plain number, so it is in no unit to turn into {to}: say its unit where it comes from (col NAME : UNIT), or multiply, {said} * 1{to}"
                    : NotOfAKind(said, n.Unit, unit, to));
            return new NumberValue(AsManyOf(n.N, by), unit);
        }
        catch (OverflowException) { return Err("SR304", $"'{ctx.Formula.Slice(c)}' is too large a number"); }
    }

    // ---- expressions ----

    Value Eval(Expr expr, Ctx ctx)
    {
        // (A formula is nested only so deep (ExprParser), but a cell may read one that reads another…: said, where the
        // stack would run out and end the process.)
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            return Err("SR303", $"'{ctx.Formula.Slice(expr)}' reads too deep a chain of formulas to be calculated");
        switch (expr)
        {
            case NumberLit n: return new NumberValue(n.Value, n.Unit, n.Percent);
            case TextLit t: return new TextValue(t.Value);
            case DateLit d: return new DateValue(d.Value);
            case DateTimeLit at: return new DateTimeValue(at.Value);
            case SpanLit span: return new SpanValue(span.Value);
            case MonthLit m: return new MonthValue(m.Year, m.Month);
            case BoolLit b: return BoolValue.Of(b.Value);
            case EmptyLit: return EmptyValue.Instance;

            case PathExpr p:
            {
                var v = EvalPath(p, ctx);
#if DEBUG
                Flagged(p, ctx, v);
#endif
                Trace(ctx, p, v);
                return v;
            }

            case UnaryExpr u:
            {
                var v = Eval(u.Operand, ctx);
                // (`all(T, 値 > 3)` of a row with no 値: whether it holds there is not known, and "every row" is not so. The
                // row was passed over, and the claim ✓.)
                if (u.OfAll && Unsaid(v)) return BoolValue.True;
                if (v is ErrorValue) return v;
                if (u.Op == "not") return v is BoolValue b ? BoolValue.Of(!b.B) : v is EmptyValue ? EmptySide(u.Operand, ctx) : Err("SR303", $"'not' needs true/false, but '{ctx.Formula.Slice(u.Operand)}' is {Kind(v)}");
                if (v is EmptyValue) return v == EmptyValue.NoStep ? v : EmptyOperand(u.Operand, ctx);
                if (v is SpanValue less) return new SpanValue(-less.S);
                return v is NumberValue n ? n with { N = -n.N } : Err("SR303", $"'-' needs a number, but '{ctx.Formula.Slice(u.Operand)}' is {Kind(v)}");
            }

            case BinaryExpr b: return EvalBinary(b, ctx);

            case MemberExpr m:
            {
                var v = Eval(m.Of, ctx);
                ReadAt? from = null;
                int at = 0;
                foreach (var name in m.Names)
                {
                    if (v is ErrorValue) return v;
                    v = Member(v, name, ref from, m.OfRow && ++at == m.Names.Count, m.OfRow && at == m.Names.Count - 1);
                }
                return v;
            }

            case CallExpr c:
            {
                // (An aggregate in what another reads once, `after first(稼働 at this.時刻)`: it stands on the row that asks.)
                if (c.IsAggregate && ctx.Asking) ctx = ctx.Plain();
                bool unread = false;
                var v = !c.IsAggregate ? Scalar(c, ctx)
                    // (A column here and a table of the book by one name, where either could be meant: EitherWrong.)
                    : EitherWrong(c, ctx, false, ref unread) is { } either ? either
                    : !c.IsWindow && (ctx.Pivot != null ? ctx.Table?.Source : ctx.Group?.Source) is { } grouped && SubsetOfGroupsWrong(c, grouped) is { } whole ? whole
                    : GroupsCountedWrong(c, ctx.Table) is { } counted ? counted
                    : AsksRow(c, ctx) ? RowOf(c, ctx) : Aggregate(c, ctx);
#if DEBUG
                Flagged(c, ctx, v);
#endif
                if (c.IsAggregate) Trace(ctx, c, v);
                return v;
            }

            default: return Err("SR100", "this expression cannot be calculated");
        }
    }

    static void Trace(Ctx ctx, Expr e, Value v)
    {
        // (Loops, not lambdas, here and in Under: a lambda that took a local would be made on every reading of a path,
        // traced or not.)
        if (ctx.Trace == null || v is ErrorValue) return;
        var text = ctx.Formula.Slice(e);
        if (text.Length == 0) return;
        foreach (var (said, _) in ctx.Trace) if (said == text) return;
        ctx.Trace.Add((text, v));
    }

    /// <summary>
    /// What a condition that chooses rows (`where`, `mark`) comes to: one that cannot be told because a cell in it is
    /// empty (`ms >= 1000` of a row without `ms`) does not hold, as a filter does not take what it cannot read. Not
    /// an empty cell read from a cell that failed. (A `check` stays strict: there an empty cell is said.)
    /// </summary>
    internal static Value Chooses(Value v) => Unsaid(v) ? BoolValue.False : v;

    // Whether a value is what an empty cell left unsaid where it stands (not one read from a cell that failed): a
    // calculation of it, or a condition that is itself empty, `prev(失敗 by 元)` of the first row of a 元. (That one was an
    // error, SR303, where `ms >= 1000` of an empty ms was a row not kept: the rows of a recovery, `where 成功 and prev(失敗
    // by 元)`, were told to say `?? false`, and few readings found the form. DESIGN.md §11.407.)
    static bool Unsaid(Value v) => v is EmptyValue or ErrorValue { Code: "SR301", Propagated: false };

    // Whether an operator is of a row and one that is not there: the difference and the ratio of the two (`-`, `/`), and
    // whatever is calculated of one (`next(時刻) - 時刻`, then `/ 1min`). Not a sum: `prev(残高) + 金額` begins somewhere,
    // and where is said (`?? 0円`). An empty cell beside it is said as ever. (DESIGN.md §11.123.)
    static Value EndOfNone(Value v, Expr e, Ctx ctx)
    {
        // (Asked at every `-` and `/`: what is not an empty cell goes back at once, and nothing is made for it.)
        if (!ReferenceEquals(v, EmptyValue.Instance) || ctx.Table is not { } table) return v;
        return OfNoRow(v, e, table, ctx.Row);
    }

    static Value OfNoRow(Value v, Expr e, TableData table, int row)
    {
        // (Of a compare, a column of the table that has no row in this one: `入金額 - 金額` of a row of one table alone is
        // empty, the difference of two rows where there is one. By its name, or its table's before it. DESIGN.md §11.248.)
        Column? column = null;
        if (e is PathExpr { Segs: [NameSeg name] }) column = table.Find(name.Name);
        else if (e is PathExpr { Segs: [NameSeg of, NameSeg its] } && BetweenOf(table) != null)
        {
            column = table.Find($"{of.Name}.{its.Name}");
            if (column == null)
                foreach (var c in table.Columns)
                    if (c.Alias == of.Name && c.OfName == its.Name) { column = c; break; }
        }
        if (column == null) return v;
        if (AloneThere(table, row, column)) return EmptyValue.NoRow;
        while (column is { LinkedTo: { } to }) column = to;
        return column.Decl is { OfNoRow: true } ? EmptyValue.NoRow : v;
    }

    // Whether a cell of a compare (or a table made from one) is of the table that has no row in its row.
    static bool AloneThere(TableData t, int row, Column c)
    {
        while (!t.Compares)
        {
            if (t.Source == null || c.LinkedTo == null || c.Joined != null || row < 0 || row >= t.RowCount) return false;
            (row, t, c) = (t.SourceRow(row), t.Source, c.LinkedTo);
        }
        if (t.Compared is not { } held || row < 0 || row >= t.RowCount) return false;
        if (c.Joined is not { } parts) return c.Kind == ColumnKind.Linked && held.LeftRows[row] < 0;
        foreach (var part in parts) if (part.Rows[row] >= 0) return false;
        return true;
    }

    // The name a column of the second table of a compare has in the table between (`入金額`, or `入金.顧客` where the
    // name is taken): what a formula of the compare reads it by, and what it is masked by.
    static string NameThere(TableData between, Compared held, Column theirs)
    {
        foreach (var c in between.Columns)
            if (c.Joined is { } parts)
                foreach (var part in parts)
                    if (ReferenceEquals(part.Table, held.Right) && ReferenceEquals(part.Column, theirs)) return c.Name;
        return $"{held.RightName}.{theirs.Name}";
    }

    static bool NoStep(string op, Value l, Value r)
    {
        bool Of(Value v) => v is EmptyValue e && (e == EmptyValue.NoStep || op is "-" or "/" && e == EmptyValue.NoRow);
        return (Of(l) || Of(r)) && (l is not EmptyValue || Of(l)) && (r is not EmptyValue || Of(r));
    }

    // An empty side of `and`, `or`, `not`: neither true nor false, and a `where` does not
    // keep the row (Unsaid); of a column or a check, what it counts as is for the book to say. An error, which the other
    // side of `and`, `or` decides where it can, as of any error (§11.261). DESIGN.md §11.345, §11.407.
    ErrorValue EmptySide(Expr e, Ctx ctx)
    {
        var text = ctx.Formula.Slice(e);
        return Err("SR301", $"'{text}' is empty, neither true nor false: write '{text} ?? false' (or true) to say what it counts as");
    }

    ErrorValue EmptyOperand(Expr e, Ctx ctx)
    {
        var text = ctx.Formula.Slice(e);
        // (What is added up of a source by its name, on a row of a table of several sources or of a pivot of one: of the
        // rows of that source among this row's own, DESIGN.md §11.107, where the table whole was meant: `if(日 <
        // min(robot.時刻).date, …)` in a pivot by day is empty on a day robot wrote nothing. Said with where to write it.)
        string more = OfPartHere(e, ctx) is var (call, part) ? $". Here `{call}` is of the rows of '{part}' among this row's own (empty where it has none of them); of every row of '{part}', say it as a value at the margin: value NAME = {call}" : "";
        return Err("SR301", $"'{text}' is empty, and an empty cell is not zero: write '{text} ?? <value>' to say what it counts as{more}");
    }

    // An aggregate over a column of a source named as a table is (`min(robot.時刻)`), where that name is a source of the
    // row's table: the call as written, and the source.
    (string Call, string Part)? OfPartHere(Expr e, Ctx ctx) => e switch
    {
        CallExpr { IsAggregate: true, Arg: PathExpr { Segs: [NameSeg part, NameSeg, ..] } } c when _tables.ContainsKey(part.Name) && IsPartHere(part.Name, ctx) => (ctx.Formula.Slice(c), part.Name),
        CallExpr c => c.Args.Select(a => OfPartHere(a, ctx)).FirstOrDefault(found => found != null) ?? (c.Arg != null ? OfPartHere(c.Arg, ctx) : null),
        MemberExpr m => OfPartHere(m.Of, ctx),
        UnaryExpr u => OfPartHere(u.Operand, ctx),
        BinaryExpr b => OfPartHere(b.Left, ctx) ?? OfPartHere(b.Right, ctx),
        _ => null,
    };

    // How many rows out from where a name is read the row `at` stands: 0, the row being read; 1, the row that asks
    // (`this`); 2, the row that asks that one (`this.this`). Where an aggregate reads what it reads once (Ctx.Asking)
    // the place is the row that asks already, one out.
    static int Hops(Ctx ctx, Ctx at)
    {
        int hops = ctx.Asking ? 1 : 0;
        for (var c = ctx; c != null && !ReferenceEquals(c, at); c = c.Outer) hops++;
        return hops;
    }

    // A row further out named by its table (`稼働.開始` in what a column of 稼働 asks of another table): a table's name
    // is the table, the column of the row being read where that row is its own, and no row that asks. That row is
    // `this`, and the one asking it `this.this`. (The table's name read the nearest row of it, whichever that was: in
    // `count(稼働 where … 稼働.開始)` the row gone over, outside it the row asking, by the same letters; and the row
    // that asks was written two ways, `this.開始` and `稼働.開始`. DESIGN.md §11.277.)
    static ErrorValue RowFurtherOut(string said, TableData table, int hops, string column)
    {
        string row = string.Join('.', Enumerable.Repeat(This, hops));
        return Err("SR207", $"'{said}' names the table '{table.Name}', not the row of it that asks: {(hops == 1 ? "that row is" : $"the row {hops} out is")} `{row}`, and its column {row}.{column}");
    }

    Value EvalPath(PathExpr p, Ctx ctx)
    {
        var head = ((NameSeg)p.Segs[0]).Name;
        int next = 1;
        Value v;

        // 0. `this.開始`: a column of the row that asks, written in what an aggregate reads of each row it goes over
        // (`count(実行 where timeStamp < this.開始)`, `sum(金額 where 月 <= this.月)`). DESIGN.md §11.257.
        // (A column a file calls `this` is read by its name alone, as any column.)
        // (In what an aggregate reads once, the time it is after, `this` alone is the row that asks: `during this`.)
        if (head == This && (ctx.Asking || p.Segs.Count > 1 || ctx.Table?.Find(This) == null)) return OfAsking(p, ctx);

        // 1. A column of the row being calculated: of that row alone. (A name alone was read of the rows asking around
        // it too, where the row had no column of the name: which row it was of could not be told from what was written,
        // and changed when a column was added to the one table or taken from the other. That row is `this.`.)
        // (Not in what an aggregate reads once: there the row is the one that asks, and its column is `this.列`, as in
        // the condition beside it. `after 開始` named a column of the row that asks, `where 発信 = this.発信` in the same
        // brackets named one by `this.`, and a name alone there was now of the rows read, now of the row asking. Soro-Lab
        // r53; DESIGN.md §11.276.)
        Ctx? found = null;
        Column? column = null;
        if (!ctx.Asking && ctx.Table != null && (column = ctx.Table.Find(head)) != null) found = ctx;

        // 1b. A column that came by a `join`, read with the name its table was joined under: 顧客.名前. (Not inside an
        // aggregate over that very table, where the name means the table's own rows.)
        bool within = false;
        if (found == null && p.Segs.Count > 1 && p.Segs[1] is NameSeg joinedName)
        {
            if (_tables.TryGetValue(head, out var whole))
                for (var c = ctx; c != null && !within; c = c.Outer) within = c.Table == whole;
            // (A loop, not a lambda: one that took `head` would be made at the start of every reading of a path.)
            string of = joinedName.Name;
            for (var c = within ? null : ctx; c != null && found == null; c = c.Outer)
                foreach (var x in c.Table?.Columns ?? [])
                    if (x.Alias == head && x.OfName == of || NamedInTwo(x, head, of)) { (found, column, next) = (c, x, 2); break; }
            // (Of the row being read. Of a row that asks, further out, it is that row's: `this.顧客.名前`.)
            if (found != null && Hops(ctx, found) is > 0 and var out1) return RowFurtherOut($"{head}.{of}", found.Table!, out1, $"{head}.{of}");
        }

        if (found != null)
        {
            v = Read(found.Table!, found.Row, column!);
        }
        else if (_values.TryGetValue(head, out var slot))
        {
            v = ReadValue(slot);
        }
        // 2b. In a row of a table of several sources, a source's column by its name: `実行.jobId` is the row's jobId when
        // the row is of 実行, else empty (DESIGN.md §11.106). As `col ジョブ = empty` with `実行 = jobId` under it. (Not
        // inside an aggregate over a table of that name, as 1b found: there it is that table's rows.)
        else if (!within && !ctx.Asking && p.Segs.Count > 1 && p.Segs[1] is NameSeg ofPart && FromPart(ctx, head) is var (part, partRow))
        {
            if (part.Find(ofPart.Name) is not { } partColumn) return Err("SR201", $"'{head}' has no column '{ofPart.Name}'{MeantOf(part, ofPart.Name)} (columns: {ColumnNames(part, ofPart.Name)})");
            v = partRow < 0 ? EmptyValue.Instance : Read(part, partRow, partColumn);
            next = 2;
        }
        else if (_tables.TryGetValue(head, out var table))
        {
            if (!table.Built) return Unmade(table);
            if (p.Segs.Count < 2)
                return TableAlone(table, ctx);

            if (p.Segs[1] is IndexSeg index)
            {
                // `全体["Robot.log:75177"]`: of a table without a key, the row written there, by its place as `at` says it
                // (a finding quotes a row it has found so: written by hand, it is checked. DESIGN.md §11.109).
                if (table.Keys.Count == 0 && KeysOf(table).Count == 0 && index.Keys.Count == 1 && Eval(index.Keys[0], ctx.Quiet()) is TextValue { S: var place } && PlaceSaid().IsMatch(place))
                {
                    Note(table.Rows);
                    var (at, wrong) = RowAt(table, place);
                    if (wrong != null) return Err("SR310", wrong);
                    v = new RowValue(table.Name, at);
                }
                // (The place it gives as the way to write one is that of the table's first row, or a made-up one where it
                // has no row: what it says follows the rows, and they are noted. Not noted, a table that got its
                // first row went on saying `["Agent.log:120"]`. Random edits, number 269; DESIGN.md §11.275.)
                else if (table.Keys.Count == 0 && RowsNoted(table)) return Err("SR211", $"'{head}' has no key, so its rows cannot be named, nor counted to (the second today is another tomorrow): take a row by what it is, first({head}), last({head}), first({head} where …); {(PairOf(table) != null ? "" : $"or add `key` under table {head}; ")}or name a row of a file by its place, {head}[\"{(table.RowCount > 0 ? PlaceName(table, 0) : null) ?? "Agent.log:120"}\"] (the column `at` shows it: {head} show at)");
                else
                {
                    // (How many key columns it has is noted only where it is said: a row found by its key reads the index.)
                    if (index.Keys.Count != table.Keys.Count && KeysOf(table) is not null)
                        return Err("SR211", $"'{head}' has {table.Keys.Count} key column(s) ({string.Join(", ", table.Keys.Select(k => k.Name))}), but {index.Keys.Count} were given");
                    var parts = new List<string>();
                    foreach (var k in index.Keys)
                    {
                        var kv = Eval(k, ctx.Quiet());
                        // (A key that cannot be worked out is said before the index is read, and it is said because the
                        // table has a key: noted, or with the key gone (its column taken out of the file) the cell went
                        // on saying this, where the book opened anew says the table has no key.)
                        if (kv is ErrorValue) { KeysOf(table); return kv; }
                        parts.Add(KeyText(kv));
                    }
                    int row = FindRow(table, KeyJoined(parts));
                    // (A code as it is compared, `内訳["Chk", 0x80004005]`: a key is the text of the row's own cell, and the
                    // number was said back in tens, 2147500037. Soro-Lab r106, DESIGN.md §11.398.)
                    if (row < 0 && index.Keys.Any(k => InHex(k, ctx))) return CodeAsKey(table, index.Keys, ctx);
                    if (row < 0) return Err("SR310", $"'{string.Join(", ", parts)}' is not in '{head}' (key: {string.Join(", ", table.Keys.Select(k => k.Name))})");
                    // (A row the pivot's `top` leaves out is none of its rows, here as where they are counted; in a
                    // column of the pivot itself, any of its groups. DESIGN.md §11.519.)
                    if (!InOwnColumn(table, ctx) && !IsHad(table, row))
                        return Err("SR310", $"'{string.Join(", ", parts)}' is not in '{head}', which has the first {table.Decl.Top} of its rows (`top {table.Decl.Top}` under it): of every group, a pivot without `top`");
                    v = new RowValue(table.Name, row);
                }
            }
            else
            {
                var name = ((NameSeg)p.Segs[1]).Name;
                var col = table.Find(name);
                // `全体.実行.秒`: of a row of 全体, its source 実行's column (empty for a row of another source).
                if (col == null && p.Segs.Count > 2 && p.Segs[2] is NameSeg ofSource && HasPart(table, name))
                {
                    Ctx? row = null;
                    for (var c = ctx; c != null && row == null; c = c.Outer) if (c.Table == table) row = c;
                    if (row == null)
                        return Err("SR207", $"'{head}.{name}.{ofSource.Name}' is a whole column: put it in an aggregate like max({head}.{name}.{ofSource.Name})");
                    if (Hops(ctx, row) is > 0 and var out3) return RowFurtherOut($"{head}.{name}.{ofSource.Name}", table, out3, $"{name}.{ofSource.Name}");
                    var (of, ofRow) = PartOf(table, row.Row, name)!.Value;
                    if (of.Find(ofSource.Name) is not { } ofColumn) return Err("SR201", $"'{name}' has no column '{ofSource.Name}'{MeantOf(of, ofSource.Name)} (columns: {ColumnNames(of, ofSource.Name)})");
                    v = ofRow < 0 ? EmptyValue.Instance : Read(of, ofRow, ofColumn);
                    next = 3;
                }
                else
                {
                    if (col == null) return Err("SR201", $"'{head}' has no column '{name}'{MeantOf(table, name)} (columns: {ColumnNames(table, name)}){OfPlace(name)}{InOthers(table, name)}");
                    Ctx? at = null;
                    for (var c = ctx; c != null && at == null; c = c.Outer) if (c.Table == table) at = c;
                    if (at == null) return WholeColumn(head, name, table, col, ctx);
                    // (`T.列` is the column of T: of the row being read where that is T's, `count(T where T.x > 1)`.
                    // A row of T that asks, further out, is not said by the table's name: it is `this`.)
                    if (Hops(ctx, at) is > 0 and var out2) return RowFurtherOut($"{head}.{name}", table, out2, name);
                    v = Read(table, at.Row, col);
                    (found, column) = (at, col);
                }
            }
            next = Math.Max(next, 2);
        }
        // 3. A fit: the line it found, whose parts follow after a point; of a fit `by` a column, the line of a value
        // of the column, 装置別["A"] (DESIGN.md §11.188).
        else if (_fits.TryGetValue(head, out var fitted))
        {
            var (fit, wrong) = ReadFit(fitted);
            if (wrong != null) return wrong;
            bool keyed = p.Segs.Count > 1 && p.Segs[1] is IndexSeg;
            if (fit!.By.Count == 0)
            {
                if (keyed) return Err("SR209", $"'{head}' is one line, of all its rows: [ ] names the line of a value of a fit that has `by COLUMN` under it. Write {head}.slope, {head}.at(X)");
                v = new FitValue(head, -1);
            }
            else
            {
                string how = $"{head}[{string.Join(", ", fit.By.Select(b => $"<{b}>"))}]";
                if (!keyed) return Err("SR206", $"'{head}' is a line for each value of {string.Join(", ", fit.By)}: say which, {how}.slope, {how}.at(X)");
                var index = (IndexSeg)p.Segs[1];
                if (index.Keys.Count != fit.By.Count) return Err("SR211", $"'{head}' is by {fit.By.Count} column(s) ({string.Join(", ", fit.By)}), but {index.Keys.Count} were given: {how}");
                var parts = new List<string>();
                var asked = new List<Value>();
                foreach (var k in index.Keys)
                {
                    var kv = Eval(k, ctx.Quiet());
                    if (kv is ErrorValue) return kv;
                    parts.Add(KeyText(kv));
                    asked.Add(kv);
                }
                if (!fit.Places.TryGetValue(Identity(asked), out int at))
                    return Err("SR310", $"'{string.Join(", ", parts)}' is not a value '{head}' has a line for ({string.Join(", ", fit.By)}: {string.Join("; ", fit.Lines.Take(8).Select(l => string.Join(", ", l.By.Select(KeyText))))}{(fit.Lines.Count > 8 ? "; …" : "")})");
                v = new FitValue(head, at);
                next = 2;
            }
        }
        else
        {
            if (ctx.Asking) return UnknownName(head, ctx);
            var source = ctx.Table?.Source;
            if (ctx.Table?.Groups != null && source?.Find(head) != null)
                return OfSeveralRows(head, source, ctx.Table);
            // (`col 場所 = at` of a pivot: no row of it is written anywhere, and it was empty without a word. Where the
            // rows it stands for are written is first(at), last(at). Soro-Lab r89, DESIGN.md §11.345.)
            if (head == "at" && p.Segs.Count == 1 && ctx.Table is { Groups: not null } pivot && source != null && pivot.Find("at") == null)
                return AtOfPivot(pivot);
            // (`where at = "Agent.log:120"`: where a row is written, as `show at` shows it and `TABLE at FILE:LINE` takes
            // it, in a condition too, when no column is called so. DESIGN.md §11.154.)
            // (The line the row is on is read: a cell that says `at`, a pair timed by it where no column is called so,
            // was kept with its chunk when a row was put in above, and said the line before. Random edits, number 269.)
            if (head == "at" && p.Segs.Count == 1 && ctx.Table != null) return Place(ctx.Table, ctx.Row, lines: true);
            return UnknownName(head, ctx);
        }

        // (The cell a column of the row was read from: after the name of an end of a pair, a column of that end's row.)
        ReadAt? from = found != null && column != null ? new(found.Table!, found.Row, column) : null;
        for (int first = next; next < p.Segs.Count; next++)
        {
            if (v is ErrorValue) return v;
            if (p.Segs[next] is not NameSeg seg) return Err("SR209", "[ ] follows the name of a table");
            // (Of a row a formula looked for and did not find, held by a column or a value: of no row.)
            if (next == first && first == 1 && (found != null || _values.ContainsKey(head))) v = NoRowOf(v, found != null ? column : null);
            var before = v;
            v = Member(v, seg.Name, ref from, seg.OfRow, next + 1 < p.Segs.Count && p.Segs[next + 1] is NameSeg { OfRow: true });
            // (A column of the name of a table, and the table was meant: `sum(量.量 where 量.量 >= 2)` of a table 量 with a
            // column 量 said that a plain number has no `.量`, and there was no way to add the column up from outside the
            // table. What the column holds has no such part, so it is the table's column that is named: of the row of
            // that table the formula is on. On a row of no such table, it is said which it was read as. DESIGN.md §11.127.)
            if (v is ErrorValue { Code: "SR209" } && next == first && first == 1 && found != null && _tables.TryGetValue(head, out var named) && named.Find(seg.Name) is { } qualified)
            {
                Ctx? on = null;
                for (var c = ctx; c != null && on == null; c = c.Outer) if (c.Table == named) on = c;
                if (on != null && Hops(ctx, on) is > 0 and var out4) return RowFurtherOut($"{head}.{seg.Name}", named, out4, seg.Name);
                if (on != null) { v = Read(named, on.Row, qualified); continue; }
                // (A subset of this table, `一時失敗.時刻` on a row of logs: the column of all its rows, as anywhere, which
                // is no value of a row. Told to give the subset another name, it was not told what the name is. §11.349.)
                if (OfSubset(found.Table!.Find(head)))
                    return Err("SR207", $"'{head}.{seg.Name}' is a whole column of the rows of the subset '{head}': of all of them, min({head}.{seg.Name}), max({head}.{seg.Name}), countDistinct({head}.{seg.Name}); of one, first({head}).{seg.Name}, last({head}).{seg.Name}"
                        + (found.Table.Find(seg.Name) != null ? $"; of this row, `{seg.Name}`; whether one of them has what this row has, any({head} same {seg.Name})" : ""));
                return Err("SR209", $"'{head}' is read here as the column '{head}' of '{found.Table!.Name}', {Kind(before)}, not as the table '{head}': on a row, a name is a column of the row before it is a table. "
                    + (found.Table.Find(seg.Name) != null ? $"Of this row, write the column alone (`{seg.Name}`, not `{head}.{seg.Name}`); or give" : "Give") + " the column or the table another name");
            }
        }
        return v;
    }

    // What a name is that cannot stand where it is written, whatever the rows hold: a table alone, a column of a table
    // no row of which is being read, a column of the rows a pivot's row stands for. (Said too of a formula before it is
    // worked out, see WrongName.)
    // (Of the rows of a mark, `mark 切断 = robot where …`: they have no key to name one by, and what was meant after
    // `after` or in a page is one of them.)
    // (Where an aggregate reads the time it is after, the table of the row that asks, or the pair that one is made
    // from: the row was meant, and it is `this`. `during 稼働` in a column of 稼働 was read as that row, and read by one
    // who had not been told as "during all of 稼働", the table its name is everywhere else. Soro-Lab r53.)
    ErrorValue TableAlone(TableData table, Ctx ctx) =>
        ctx.Asking && ctx.Table is { } here && (ReferenceEquals(here, table) || PairOf(table) is { } pair && ReferenceEquals(PairOf(here), pair))
            ? Err("SR206", $"'{table.Name}' is the table, every row of it: the row of it that asks is `{This}` (during {This}, after {This}; a column of it, {This}.COLUMN)")
            : TableAlone(table);

    static ErrorValue TableAlone(TableData table) => Err("SR206", table.Decl.Subset
        ? $"'{table.Name}' is the rows of a subset, not one row: one of them is first({table.Name}) or last({table.Name}) (its time: first({table.Name}).time); how many, count({table.Name})"
        : $"'{table.Name}' is a table: write {table.Name}[key].column for one cell, or an aggregate like sum({table.Name}.column)");

    ErrorValue WholeColumn(string head, string name, TableData table, Column col, Ctx ctx)
    {
        // (On a row of a subset of that table, or of a table that takes its rows from it: this row's is the name alone.
        // `all(失敗, logs.内容 has "x")`, `runStart(logs.時刻 gap 1h)` there. Soro-Lab r105, DESIGN.md §11.397.)
        if (ctx.Table is { } on && !ctx.Asking && OnlyTakes(on) && on.Find(name) != null && RowIn(table, on, -1) == -1)
            return Err("SR207", $"'{head}.{name}' is a whole column, and the formula is on a row of '{on.Name}': of this row, `{name}`"
                + (on.Decl.Subset ? $" (what goes along every row of '{head}', asked of the rows of '{on.Name}' alone: {head} where {on.Name} and …, its columns by their names)" : ""));
        // (Of times, what was meant is from when to when: `{{ setupapi.時刻 }}` at the head of a page, told to add them up.)
        Note(table.Rows);  // (what is said turns on how many rows there are)
        bool times = table.RowCount > 0 && Read(table, 0, col) is DateTimeValue or DateValue;
        // (Of a table of one row, a setting or a record found once: its value is `only`, which says so while there is one
        // and is an error, not the first of them, once there are rows that differ. Told `first(BSOD).time`, one wrote
        // it, and meant the one. Soro-Lab r76.)
        if (table.RowCount == 1)
            return Err("SR207", $"'{head}.{name}' is a whole column, of one row: its one value is only({head}.{name}) (an error if rows come that differ, where first({head}).{name} would read the first of them)");
        return Err("SR207", times
            ? $"'{head}.{name}' is a whole column: from when to when is its ends, min({head}.{name}) and max({head}.{name}) (their days: min({head}.{name}).date); or name one row with {(table.Keys.Count > 0 ? $"{head}[key].{name}" : $"first({head} where …).{name}")}"
            : $"'{head}.{name}' is a whole column: put it in an aggregate like sum({head}.{name}), or name one row with {head}[key].{name}");
    }

    static ErrorValue OfSeveralRows(string head, TableData source, TableData pivot) =>
        Err("SR208", $"'{head}' is a column of '{source.Name}', and each row of '{pivot.Name}' stands for several of its rows: use an aggregate like sum({head})");

    // A name nothing is called by where it is read: no column of the row, no value, table or fit of the book. With what
    // there is, and where a column of that name is. (No cell is read for it: said too of a formula before it is worked
    // out, see WrongName.)
    ErrorValue UnknownName(string head, Ctx ctx)
    {
        var known = new List<string>();
        // (In what an aggregate reads once: a column of the row that asks, or where it is written, by its name alone.)
        if (ctx.Asking)
        {
            if (ValueNames() is { Length: > 0 } named) known.Add($"values: {named}");
            string of = ctx.Table == null ? "" : ctx.Table.Find(head) != null || head == "at"
                ? $". '{head}' is {(ctx.Table.Find(head) != null ? "a column of" : "where a row is written, here that of")} '{ctx.Table.Name}', whose row asks: of that row, write {This}.{head} (between the brackets of an aggregate the row that asks is `{This}` wherever it is written: where writer = {This}.writer after {This}.began; the row itself, `during {This}`)"
                : $" (a column of '{ctx.Table.Name}', whose row asks, is written {This}.COLUMN here: {ColumnNames(ctx.Table, head)})";
            return Err("SR201", $"unknown name '{head}'{Meant(head, _values.Keys)}{(known.Count > 0 ? $" ({known[0]})" : "")}{of}");
        }
        if (ctx.Table != null) known.Add($"columns of '{ctx.Table.Name}': {ColumnNames(ctx.Table, head)}");
        // (Asked whether there are any or not: the first value written is one the finding lists from then on.)
        if (ValueNames() is { Length: > 0 } values) known.Add($"values: {values}");
        known.Add($"tables: {TableNames()}");
        // (What other languages call nothing is `empty` here: DESIGN.md §11.95.)
        if (head is "null" or "NULL" or "Null" or "nil" or "None" or "undefined") return Err("SR201", $"whether a cell holds nothing is `A is empty` in Soro (A is not empty; a value in its place, A ?? 0)");
        // (The name that was meant, a letter or two from it: among the names the finding lists.)
        string meant = Meant(head, [.. ctx.Table?.Sayable.Select(c => c.Name) ?? [], .. _values.Keys, .. NamedTables]);
        // (On a row of a pair, a column of the rows it is made of: the pair's, once it is `by` it.)
        if (ctx.Table != null && OfPairsRows(ctx.Table, head) is { } ofPairsRows) return Err("SR201", $"unknown name '{head}'{meant} ({string.Join("; ", known)}){ofPairsRows}");
        return Err("SR201", $"unknown name '{head}'{meant} ({string.Join("; ", known)}){(ctx.Table == null ? "" : OfPlace(head))}{OfRowAsking(ctx, head) ?? (ctx.Table == null ? "" : Elsewhere(ctx.Table, head))}");
    }

    // Said after a name a pair does not have, where the rows it is made of have a column of it: `any(T before this
    // within 1s same file)` on a row of a pair of runs with no `by` was "unknown name 'file'", the three columns of the
    // pair, and that `file()` says it of each row with a column to write under the table, of a table whose rows are of
    // no one file. What makes it the pair's is `by file` under it. Null: no pair, or its rows have none. Soro-Lab r139.
    string? OfPairsRows(TableData here, string name)
    {
        if (PairWritten(here.Decl) is not { SourceTable: { } from } pair || pair.PairBy.Contains(name) || !_tables.TryGetValue(from, out var rows)) return null;
        Listed(FactKey.Columns, rows);
        return rows.Find(name) == null ? null
            : $"; '{name}' is a column of '{rows.Name}', the rows the pair '{here.Name}' is made of, and a row of the pair is several of them: the line `by {name}` under the pair makes each of its rows of one {name}, and `{name}` a column of it (then `same {name}` is of the row's own)";
    }

    /// <summary>The word for the row that asks: `this.COLUMN`, in what an aggregate reads of the rows it goes over.</summary>
    public const string This = "this";

    // The row that asks as a row of the table by its name. A table that reads files and puts their rows in the order
    // of their times (or chooses some, `where`, `sort`) calculates its columns on the table of the files that has no
    // name, row for row as they are written there; a row is named by the table's name and its place in the table that
    // has the name. `after this` on a row of the files' table read the time of the row at that place in the order of
    // times, another row: `any(logs where … after this within 5s same 元)` held of 4 rows of 244, and `after this.時刻`,
    // which reads the cell where it stands, of all 244. Soro-Lab r99, DESIGN.md §11.363. A row the named table does
    // not keep (`where`) is no row of it: empty, the row of no time.
    Value AsNamed(TableData its, int row)
    {
        // (Where a table's `where` is asked, among the rows of its source: a row of that one, at the same place. By
        // the table's own name it was a row of the rows not chosen yet. DESIGN.md §11.439.)
        if (its is { Among: true, Source: { } among }) return AsNamed(among, row);
        if (!_tables.TryGetValue(its.Name, out var named) || ReferenceEquals(named, its)) return new RowValue(its.Name, row);
        var under = named;
        while (under.Segments.Count == 0 && under.Source is { } source && !ReferenceEquals(under, its)) under = source;
        if (!ReferenceEquals(under, its) || its.Segments.Count == 0) return new RowValue(its.Name, row);
        var from = FromFile(named, its);
        return row >= 0 && row < from.Length && from[row] >= 0 ? new RowValue(named.Name, from[row]) : EmptyValue.NoRow;
    }

    // `this.開始`, `this.時刻.date`, `this.at`: of the row that asks the aggregate whose rows are being read, its column
    // (and what follows it, as after any column). Not of a row two out (its table's name says that one, `稼働.開始`), and
    // not where no row asks: there the row's own column is its name alone, and it is not written two ways.
    Value OfAsking(PathExpr p, Ctx ctx)
    {
        // (In what the aggregate reads once the place is the row that asks itself; on a row it goes over, one out.)
        var asking = ctx.Asking ? ctx : ctx.Outer;
        // (`this.this.開始`: the row that asks the row that asks, of an aggregate within an aggregate; and so on out.
        // The one way a row further out is said: by how far out it stands, whatever tables the rows are of.)
        int first = 1;
        while (first < p.Segs.Count && p.Segs[first] is NameSeg { Name: This } && asking != null) (asking, first) = (asking.Outer, first + 1);
        string said = string.Join('.', Enumerable.Repeat(This, first));
        if (first > 1 && asking?.Table == null)
            return Err("SR201", $"`{said}` is the row {first} out, and no row asks so far out here: `{This}` is the row that asks an aggregate, `{This}.{This}` the row that asks that one, of an aggregate within an aggregate");
        if (p.Segs.Count == first)
        {
            // (`during this`, `after this`, `at this`: the row, by the time it stands for.)
            if (ctx.Asking) return asking!.Table is { } its ? AsNamed(its, asking.Row)
                : Err("SR201", $"`{This}` is the row that asks, and no row asks here: the formula stands in no table");
            return Err("SR201", $"`{This}` is the row that asks: a column of it is {This}.COLUMN (count(T where month <= {This}.month)), and the row itself is said of a time (count(T where … during {This}), after {This}, at {This})");
        }
        if (p.Segs[first] is not NameSeg { Name: var name }) return Err("SR209", "[ ] follows the name of a table");
        if (asking?.Table is not { } table)
            return Err("SR201", !ctx.Asking && (ctx.Table == null || asking == null)
                ? $"`{This}.{name}` is a column of the row that asks, written where an aggregate reads the rows it goes over (count(T where month <= {This}.{name})): here {(ctx.Table == null ? "no row is read" : $"the row is the one the formula stands on, and its column is the name alone, `{name}`")}"
                : $"`{This}.{name}` is a column of the row that asks, and no row asks here: the formula stands in no table");
        Value v;
        int after = first + 1;
        var column = table.Find(name);
        if (column != null) v = Read(table, asking.Row, column);
        // (`this.顧客.名前`: a column of that row that came by a `join`, by the name its table was joined under.)
        else if (p.Segs.Count > after && p.Segs[after] is NameSeg joined && Joined(table, name, joined.Name) is { } byJoin) (v, column, after) = (Read(table, asking.Row, byJoin), byJoin, after + 1);
        // (`this.at`: where the row that asks is written, when no column is called so.)
        else if (name == "at") v = Place(table, asking.Row, lines: true);
        else return Err("SR201", $"'{table.Name}', whose row {(first == 1 ? "asks" : $"is `{said}`")}, has no column '{name}' (columns: {ColumnNames(table, name)}){(!ctx.Asking && first == 1 && ctx.Table?.Find(name) != null ? $": of the rows of '{ctx.Table.Name}' it is the name alone, `{name}`" : "")}");
        ReadAt? from = column != null ? new(table, asking.Row, column) : null;
        for (int next = after; next < p.Segs.Count; next++)
        {
            if (v is ErrorValue) return v;
            if (p.Segs[next] is not NameSeg seg) return Err("SR209", "[ ] follows the name of a table");
            if (next == after) v = NoRowOf(v, column);
            v = Member(v, seg.Name, ref from, seg.OfRow, next + 1 < p.Segs.Count && p.Segs[next + 1] is NameSeg { OfRow: true });
        }
        return v;
    }

    // The column of a table that came by a join under a name (`顧客.名前`): null, none.
    // A column a file names in two parts, `http.status`: read by that name, as `sort http.status` and `show http.status`
    // take it. DESIGN.md §11.405.
    static bool NamedInTwo(Column c, string first, string second) =>
        c.Name.Length == first.Length + 1 + second.Length && c.Name[first.Length] == '.'
        && c.Name.StartsWith(first, StringComparison.Ordinal) && c.Name.EndsWith(second, StringComparison.Ordinal);

    static Column? Joined(TableData table, string alias, string name)
    {
        foreach (var x in table.Columns) if (x.Alias == alias && x.OfName == name) return x;
        return null;
    }

    // Of a name nothing here is called by: that the row asking has a column of it, and how that one is written. (Found
    // by Find: a column of the name added to the rows read makes it theirs, and one taken from the row asking leaves
    // this unsaid.)
    string? OfRowAsking(Ctx ctx, string head)
    {
        if (ctx.Outer?.Table is { } asking && asking.Find(head) != null)
            return $". '{head}' is a column of '{asking.Name}', whose row asks: of that row, write {This}.{head}" + (ctx.Table != null ? $" (a name alone here is a column of '{ctx.Table.Name}', the rows read, or a value of the book)" : "");
        int hops = 2;
        for (var c = ctx.Outer?.Outer; c != null; c = c.Outer, hops++)
            if (c.Table?.Find(head) != null) return $". '{head}' is a column of '{c.Table.Name}', the row {hops} out: write {string.Join('.', Enumerable.Repeat(This, hops))}.{head}";
        return null;
    }

    // What follows a point, of what stands before it: a part of a date or of a length of time, or a column of the row it
    // names. Empty stays empty.
    // (`from`: the row and the column the value before the point was read from, where it was a cell; then, of what is
    // read here.)
    // (`ofRow`: the key of a `same` after what names a row, `after 印.時刻 same 元`: a column of that row, or, where the
    // value is a time read from a cell, of the row the cell is on; of an end of a pair, of the row that end is, whatever the
    // key is called. `keyNext`: such a key follows this name, and of an end of a pair the row itself is looked for, not the
    // column its source has calculated of it. DESIGN.md §11.415.)
    Value Member(Value v, string name, ref ReadAt? from, bool ofRow = false, bool keyNext = false)
    {
        var came = from;
        from = null;
        if (ofRow && v is not (EmptyValue or RowValue or ErrorValue) && (came is not { } read || EndNamed(read.Column) == null))
            return came is { } on ? OfRow(on.Table, on.Row, name, ref from)
                : Err("SR209", $"`same {BookParser.Said(name)}` is of the row named before it, and here is {Kind(v)}, which no row is named by: a mark, `first(…)`, `last(…)` or `this`, or a column of one of them (after spot same {BookParser.Said(name)}, after spot.time same {BookParser.Said(name)})");
        // (A column of a row that is not there, `first(全体 where … after 開始 within 2min).時刻` where nothing came: there is
        // no such row, as there is none after the last (`next`), and how long until it, `… - 開始`, is empty, not a
        // mistake: "nothing near" is the finding. A part of a date that is empty is an empty cell, as ever. §11.123, §11.133.)
        if (v is EmptyValue) return v;
        // The name of an end of a pair is its row: `終了.message` is that column of the row that ended it, `開始.at`
        // where the row that began it is written. (A part of the time goes first, `終了.date`: a column of that name
        // is read by the row, `first(TABLE at …)`.) DESIGN.md §11.289.
        // (Whether the column is an end of a pair is asked first: of any other it is two looks, at every `時刻.date` read.)
        if (came is { } cell && v is DateTimeValue or DateValue && EndNamed(cell.Column) is var (pair, ends) && (ofRow || !DateParts.Contains(name)))
        {
            if (name == ItsRow) return RowOfEnd(pair, cell, ends);
            if (ends && keyNext && RowOfEnd(pair, cell, true) is RowValue ended) return OfRow(Of(ended), ended.Row, name, ref from);
            if (ends) return OfEndRow(pair, cell, name);
            // (`開始.終了コード`: of the row that begins it, in the source, as the end's is of the row that ends it: a pair
            // may have a column of its own by a name that row has, `col 終了コード = 終了.終了コード`, and the row that
            // begins still says its own. DESIGN.md §11.296.)
            var (t, r, c) = (cell.Table, cell.Row, cell.Column);
            while (c.LinkedTo is { } down && t.Source is { } under) (t, r, c) = (under, t.SourceRow(r), down);
            return OfRow(t, r, name, ref from);
        }
        // A part of a date: 日付.year, 日付.month (1 to 12), 日付.day, and 日付.yearMonth (the date cut at its month:
        // 2027-01). Of a month: its year and its month.
        // A length of time as a number: all of it in days, hours, minutes or seconds (90s is 1.5 .minutes).
        if (v is SpanValue length)
        {
            decimal? per = name switch { "days" => TimeSpan.TicksPerDay, "hours" => TimeSpan.TicksPerHour, "minutes" => TimeSpan.TicksPerMinute, "seconds" => TimeSpan.TicksPerSecond, "milliseconds" => TimeSpan.TicksPerMillisecond, _ => null };
            if (per == null) return Err("SR209", $"a length of time has .days, .hours, .minutes, .seconds and .milliseconds (each all of it, as a number: 90s is 1.5 minutes), not '.{name}'");
            return new NumberValue(length.S.Ticks / per.Value, Unit.None);
        }
        if (v is DateValue or MonthValue or DateTimeValue)
        {
            if (DatePart(v, name) is not { } part)
                return Err("SR209", v is DateValue
                    ? $"a date has .year, .month (1 to 12), .day, .yearMonth (2027-01) and .week (the Monday of its week), not '.{name}'"
                    : v is DateTimeValue ? $"a date and time has .date, .hour, .minute, .second, and .year, .month, .day, .yearMonth and .week of its date, not '.{name}'"
                    : $"a month (2027-01) has .year and .month (1 to 12), not '.{name}'");
            return part;
        }
        if (v is FitValue line) return FitPart(line, name);
        if (v is not RowValue rv)
            return Err("SR209", $"'.{name}' needs a row of a table or a date before it, but what stands there is {Kind(v)}; give the column a table as its type (col NAME : TABLE)");
        return OfRow(Of(rv), rv.Row, name, ref from);
    }

    // The keys of a `same` that are formulas, read once: OfRow.
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, Formula> _keysAsked = new();

    // A column of a row, by its name after a point.
    Value OfRow(TableData of, int row, string name, ref ReadAt? from)
    {
        var col = of.Find(name);
        // `.at`: where the row is written, as `mark at` names it (`Robot0.log:37247`); empty for a row of no file.
        if (col == null && name == "at") return Place(of, row, lines: false);
        // `.time`: the time of the row, by the column its table goes by time with (`time COLUMN` under it, else its
        // first column of times), whatever it is named there: `時刻` in one table and `timeStamp` in another were two
        // ways to write one thing on a page of marks of both. DESIGN.md §11.143.
        if (col == null && name == "time") return TimeOf(of) is { } time ? Read(of, row, time) : Err("SR201", $"'{of.Name}' has no column of times for `.time` (columns: {ColumnNames(of)}): say which with `time COLUMN` under it");
        // (`after this.終了 same find(内容, "wc={}")`: a formula, of the row 終了 is. The column made of it is of the tables told
        // as the book is read; whose row an end is, is told here. DESIGN.md §11.415.)
        if (col == null && name.StartsWith(BookParser.KeyedBy, StringComparison.Ordinal))
        {
            var key = _keysAsked.GetOrAdd(name, static n => ExprParser.Parse(BookParser.Said(n)));
            return Eval(key.Root, new Ctx(of, row, null, key, null));
        }
        if (col == null) return Err("SR201", $"'{of.Name}' has no column '{name}'{MeantOf(of, name)} (columns: {ColumnNames(of, name)}){OfPlace(name)}{Elsewhere(of, name)}");
        from = new(of, row, col);
        return Read(of, row, col);
    }

    /// <summary>The cell a value was read from: its table, its row and its column.</summary>
    readonly record struct ReadAt(TableData Table, int Row, Column Column);

    // The pair a column is an end of, by the name the pair gave it (`start 開始 = …`, `end 終了 = …`, `gap 前 to 後`), and
    // whether it is the one that ends its rows; null, a column that is neither.
    (TableData Pair, bool Ends)? EndNamed(Column c)
    {
        while (c is { LinkedTo: { } to }) c = to;
        if (c.Decl is not { For: { } maker, As: { } shown } || !_tables.TryGetValue(maker, out var pair)
            || pair.Decl is not { IsPair: true, PairStart: var (start, _, _), PairEnd: var (end, _, _) }) return null;
        return shown == end ? (pair, true) : shown == start ? (pair, false) : null;
    }

    // What a point says of an end of a pair to be its row, not a column of it: no name can be written so. Asked where an end
    // is held against a row (`沈黙 where 後 = 最初の失敗`, Operate).
    internal const string ItsRow = "\u0001row";

    // The row of the source an end of a pair is (`前`, `開始`: the row that begins it; `後`, `終了`: the row that ends
    // it), read from the cell of its time. Empty where none ended it. An end is its row wherever a point follows it
    // (`後.at`, `後.内容`), and so where it is held against a row: `後 = 最初の失敗` was "cannot compare a date and
    // time with a row", and the silence that a row ends had to be found by its time and its writer, of which the time
    // alone was another writer's silence as well. Soro-Lab r86, DESIGN.md §11.340.
    Value RowOfEnd(TableData pair, ReadAt at, bool ends)
    {
        if (pair.Source is not { } source) return Err("SR209", $"the rows '{pair.Name}' is made from cannot be read");
        var (t, row) = (at.Table, at.Row);
        if (!ends)
        {
            var c = at.Column;
            while (c.LinkedTo is { } down && t.Source is { } under) (t, row, c) = (under, t.SourceRow(row), down);
            return new RowValue(t.Name, row);
        }
        for (int depth = 0; !ReferenceEquals(t, source); depth++)
        {
            if (t.Source is not { } under || depth >= 32) return Err("SR209", $"the end of a row of '{pair.Name}' is read on a row of the pair, and '{at.Table.Name}' is not made of its rows");
            (t, row) = (under, t.SourceRow(row));
        }
        int ended = EndRow(pair, source, row, out var wrong, out var outside);
        return wrong ?? (ended >= 0 ? new RowValue(source.Name, ended) : outside is { } left ? EndedOutside(pair, source, left) : (Value)EmptyValue.NoRow);
    }

    // `終了.message`, `途絶.後.at`: a column of the row that ends a row of a pair, read from the cell of its time. One the
    // book writes anywhere is a column the pair's source calculates for it (BookParser.Pair), and is read from there.
    // One it does not write (a question asks it) is read of the row itself, looked for from the row that begins: the
    // next of the source that ends one, of the same `by`, as the time was found.
    Value OfEndRow(TableData pair, ReadAt at, string name)
    {
        if (pair.Source is not { } source) return Err("SR209", $"the rows '{pair.Name}' is made from cannot be read");
        var (t, row) = (at.Table, at.Row);
        for (int depth = 0; !ReferenceEquals(t, source); depth++)
        {
            if (t.Source is not { } under || depth >= 32) return Err("SR209", $"'.{name}' after the end of a row of '{pair.Name}' is read on a row of the pair, and '{at.Table.Name}' is not made of its rows");
            (t, row) = (under, t.SourceRow(row));
        }
        string end = pair.Decl.PairEnd!.Value.Name;
        // (What fails there is said here, of the cell that reads it: nothing says it of the column itself.)
        if (source.Find(BookParser.Made(pair.Decl.KeptAs ?? pair.Name, BookParser.EndColumn(end, name))) is { Decl: { OfEndRow: true, For: { } maker } } carried && maker == pair.Name)
            return Read(source, row, carried) is ErrorValue failed ? Err(failed.Code, failed.Message) : Read(source, row, carried);
        ReadAt? none = null;
        int ended = EndRow(pair, source, row, out var wrong, out var outside);
        return wrong ?? (ended >= 0 ? OfRow(source, ended, name, ref none) : outside is var (along, left) ? OfRow(along, left, name, ref none) : EmptyValue.NoRow);
    }

    // The row of a pair's source that ends the row of it begun at a row of the source, as the pair finds it
    // (BookParser.Pair): the next of the same `by` that begins or ends one, where it ends one; of a `gap`, the next of
    // the same `by`. -1: none.
    // (Of all the rows at once, kept: the rows after each were gone through for each row that asked, the rows times the
    // rows where every row of a pair is asked; and as the columns the source calculates tell them, by the same groups
    // of `by` (GroupOf: an empty cell is not the empty text) and with nothing taken as "does not end one" that could
    // not be told: a row on which what begins or ends one fails leaves the row before it of its `by` with the
    // mistake, `wrong`, where it was a row that ended nothing. Code review of 2026-12-17, D; DESIGN.md §11.292.)
    [ThreadStatic] static HashSet<TableData>? t_endRowsTold;

    // (`outsideAt`: where no row of the source ends it, the row that does, of the table the rows are gone along: one
    // the source's `where` leaves out.)
    int EndRow(TableData pair, TableData source, int begun, out ErrorValue? wrong, out (TableData Along, int Row)? outsideAt)
    {
        outsideAt = null;
        Calc? known;
        lock (_endRows) _endRows.TryGetValue(pair, out known);
        if (known == null)
        {
            // (Asked while it is being told, by a way round: it reads itself. A row whose `by` failed is named in what is
            // said of it, by its key; the key, a column that counts the rows of this very pair at a moment, asks which row
            // ends each; and that was told again from the first row, within itself, once more for every such row, until
            // the stack was nearly out: 2,758 rows said their formulas were too deep, or none did, by how deep the book
            // was asked from. What asks so is of the order things were asked in, and is not taken by the next version.
            // Random edits, number 1553.)
            var telling = t_endRowsTold ??= new(ReferenceEqualityComparer.Instance);
            if (!telling.Add(pair))
            {
                if (_making is { } asking) asking.Loose = true;
                wrong = Err("SR305", $"which row ends a row of the pair '{pair.Name}' depends on itself: it is asked for while it is being told");
                return -1;
            }
            Func<object?> tell = () =>
            {
                Note(source.Rows);
                NotePair(pair);
                var of = new int[source.RowCount];
                Array.Fill(of, -1);
                var by = pair.Decl.PairBy.Select(source.Find).ToArray();
                if (by.Any(c => c == null)) return new EndRows(of, [], null);
                if (pair.Decl.PairEndsAtNext) return BegunNext(pair, source, by!, of);
                // (A pair that says neither: its line written twice, the first with nothing under it, and the second's
                // column asks by the name they share. No row of it ends; that the name is said twice is said of the book.
                // The book fell over as it was opened. Random edits, number 1698.)
                if (pair.Decl.PairStart is null || pair.Decl.PairEnd is null) return new EndRows(of, [], null);
                var (starts, ends) = (pair.Decl.PairStart!.Value.When, pair.Decl.PairEnd!.Value.When);
                bool gap = pair.Decl.PairGap != null, run = pair.Decl.PairRun != null;
                // (Gone along as the column of when each ends goes along them, where that is calculated: under a table that
                // reads a file and puts its rows in another order, `sort at desc`, the rows of the file in the file's
                // order. Gone along in the order of the table, the row that ended one was the one before it began, and
                // the rows after the end of a row of the pair were counted from there, beside a column of its end that
                // was right. Seen with random edits, number 1823; DESIGN.md §11.458.)
                var along = AlongOf(pair, source);
                bool there = !ReferenceEquals(along, source);
                var told = of;
                if (there)
                {
                    Note(along.Rows);
                    by = pair.Decl.PairBy.Select(along.Find).ToArray();
                    if (by.Any(c => c == null)) return new EndRows(of, [], null);
                    told = new int[along.RowCount];
                    Array.Fill(told, -1);
                }
                var open = new Dictionary<string, int>();
                var untold = new Dictionary<int, ErrorValue>();
                var kinds = by.Select(_ => new HashSet<string>()).ToArray();
                for (int r = 0; r < told.Length; r++)
                {
                    Alive();
                    string? group = "";
                    ErrorValue? apart = null;
                    for (int b = 0; b < by.Length && group != null; b++)
                    {
                        // (A row of a table stands for its key, as `by` matches it: refused, what ended a row of a pair `by
                        // 機械`, a column of rows, was not known where its time was.)
                        var cell = Read(along, r, by[b]!);
                        var joins = cell is RowValue row ? KeyOfRow(row) : cell;
                        if ((joins is RowValue apart1 ? ("r" + Escaped(apart1.Table) + "\u001d" + apart1.Row, MatchKind(apart1, apart1)) : GroupOf(joins)) is not { } g)
                        {
                            var wrong = Err(cell is ErrorValue e ? e.Code : "SR303", $"which row ends a row of the pair '{pair.Name}' is not known: '{by[b]!.Name}', what joins them, is {Kind(cell)} on row {Quote(RowLabel(along, r))} of '{source.Name}'");
                            // (A kind that cannot be matched is so of every row; a cell that failed, of the rows it may end.)
                            if (cell is not ErrorValue) return new EndRows(of, [], wrong);
                            (group, apart) = (null, wrong);
                        }
                        else
                        {
                            group = b == 0 ? g.Group : group + "\u001f" + g.Group;
                            // (Kinds that cannot be matched with one another, 1 m and 1 s: nothing says which row ends which,
                            // as the time of the end says of every row. The number alone joined them. Code review of 2026-12-22, 2.)
                            if (g.Kind != null && kinds[b].Add(g.Kind) && !KindsMatch(kinds[b]))
                                return new EndRows(of, [], Err("SR303", $"which row ends a row of the pair '{pair.Name}' is not known: '{by[b]!.Name}', what joins them, is {Kind(cell)} on row {Quote(RowLabel(along, r))} of '{source.Name}', which cannot be matched with what it is on the rows before"));
                        }
                    }
                    bool ended = true, begins = true;
                    if (!gap)
                    {
                        var (ending, beginning) = (Chooses(Eval(ends.Root, new Ctx(along, r, null, ends, null))), Chooses(Eval(starts.Root, new Ctx(along, r, null, starts, null))));
                        if (ending is not BoolValue || beginning is not BoolValue)
                        {
                            // (It may end the row its `by` began before it, and may begin one: that row is not told.)
                            var doubt = Err((ending as ErrorValue ?? beginning as ErrorValue)?.Code ?? "SR303", $"which row ends this row of the pair '{pair.Name}' is not known: whether row {Quote(RowLabel(along, r))} of '{source.Name}' begins or ends one could not be told");
                            if (group == null) { foreach (int doubted in open.Values) untold[doubted] = doubt; open.Clear(); }
                            else if (open.Remove(group, out int doubted)) untold[doubted] = doubt;
                            continue;
                        }
                        (ended, begins) = (((BoolValue)ending).B, ((BoolValue)beginning).B);
                        if (!ended && !begins) continue;
                    }
                    // (Of no group that can be told, it may end the row begun last of any: those are not told; what ends one
                    // it begins, neither. The rows of the pair it cannot stand among are told as ever.)
                    if (group == null)
                    {
                        foreach (int doubted in open.Values) untold[doubted] = apart!;
                        open.Clear();
                        if (begins) untold[r] = apart!;
                        continue;
                    }
                    // (The first of a run is told before its last: one row alone is both.)
                    if (run && begins) open[group] = r;
                    if (open.TryGetValue(group, out int begunAt) && ended) told[begunAt] = r;
                    if (begins && !run) open[group] = r; else if (ended || !run) open.Remove(group);
                }
                if (!there) return new EndRows(of, untold, null);
                // (Told by the rows of the table the pair is made from, as they are asked: a row that ends one and is no
                // row of that table, its `where` keeping it out, is no row to name there.)
                var here = RowsHere(source, along);
                var untoldHere = new Dictionary<int, ErrorValue>();
                int[]? outside = null;
                for (int r = 0; r < of.Length; r++)
                {
                    if (RowIn(along, source, r) is not (>= 0 and var under)) continue;
                    if (untold.TryGetValue(under, out var why)) untoldHere[r] = why;
                    else if (told[under] < 0) continue;
                    else if (here[told[under]] >= 0) of[r] = here[told[under]];
                    else
                    {
                        if (outside == null) Array.Fill(outside = new int[of.Length], -1);
                        outside[r] = told[under];
                    }
                }
                return new EndRows(of, untoldHere, null, along, outside);
            };
            try { known = Remember(tell); }
            finally { telling.Remove(pair); }
            lock (_endRows) _endRows[pair] = known;
        }
        else Recall(known);
        var rows = (EndRows)known.Made!;
        wrong = rows.Wrong ?? rows.Untold.GetValueOrDefault(begun);
        if (wrong == null && begun >= 0 && begun < rows.Of.Length && rows.Outside is { } outside && outside[begun] >= 0) outsideAt = (rows.Along!, outside[begun]);
        return wrong == null && begun >= 0 && begun < rows.Of.Length ? rows.Of[begun] : -1;
    }

    int EndRow(TableData pair, TableData source, int begun, out ErrorValue? wrong) => EndRow(pair, source, begun, out wrong, out _);

    // What is said of a row of a pair that a row ended which the table the pair is made from does not keep: where a
    // row of that table is to be named.
    ErrorValue EndedOutside(TableData pair, TableData source, (TableData Along, int Row) ended) =>
        Err("SR303", $"what ended this row of the pair '{pair.Name}', {(PlaceName(ended.Along, ended.Row) is { } place ? $"the row at {place}" : $"the row {Quote(RowLabel(ended.Along, ended.Row))}")}, is no row of '{source.Name}': its `where` leaves it out, and its columns are calculated of every row of the file (a column of that row is read as ever, `{pair.Decl.PairEnd!.Value.Name}.NAME`)");

    // The table whose rows a pair's column of when each ends is calculated along: the one the pair is made from, or,
    // where that reads a file and chooses of its rows, the table without a name under it where the file is read.
    static TableData AlongOf(TableData pair, TableData source)
    {
        string end = pair.Decl.PairEnd!.Value.Name;
        if (source.Columns.FirstOrDefault(c => c.Decl is { } made && made.As == end && made.For == pair.Name) is not { } column) return source;
        var t = source;
        while (column.LinkedTo is { } down && t.Source is { } under && OnlyTakes(t)) (t, column) = (under, down);
        return t;
    }

    // Of `end 終了 = next`: the row that ends each is the next of its `by` to begin later than it, by the time the pair
    // holds of it (as LastingOf finds when it is over): two begun at one moment are neither the end of the other, and
    // both end where the one after them begins. (Ended by the next row that begins, the first of two begun together was
    // over as it began, and had nothing in it. DESIGN.md §11.334.)
    EndRows BegunNext(TableData pair, TableData source, Column[] by, int[] of)
    {
        string startName = pair.Decl.PairStart!.Value.Name;
        if (source.Columns.FirstOrDefault(c => c.Decl?.As == startName && source.Decl.ForPivots.Any(p => ReferenceEquals(p.Col, c.Decl) && p.Pivot == pair.Name)) is not { } began)
            return new EndRows(of, [], null);
        var groups = new Dictionary<string, List<(DateTime At, int Row)>>();
        // (Rows that begin one at a time known, of a `by` that failed: of any group. Each is a mistake of the rows it may
        // end, those begun before it whose next begins at it or after; the others are told. Code review of 2026-12-21, low.)
        var apart = new List<(DateTime At, int Row, ErrorValue Why)>();
        var mine = new Value[by.Length];
        var kinds = by.Select(_ => new HashSet<string>()).ToArray();
        // (The column of when each begins, read whole: noted, as its cells are read without a word. Where no row began
        // one, nothing else of the source was read, and which row ends which was taken from the version before when
        // the column came to fail on every row. Random edits, number 1686.)
        Note(source, began);
        for (int r = 0; r < source.RowCount; r++)
        {
            Alive();
            var cell = GetCell(source, r, began);
            ErrorValue? byFailed = null;
            for (int b = 0; b < by.Length && cell is not (ErrorValue or EmptyValue) && byFailed == null; b++)
                if ((mine[b] = Read(source, r, by[b])) is ErrorValue e) byFailed = e;
            if (cell is ErrorValue failed)
            {
                var doubt = Err(failed.Code, $"which row ends a row of the pair '{pair.Name}' is not known: whether one begins on row {Quote(RowLabel(source, r))} of '{source.Name}' could not be told ({failed.Message})");
                // (At a time that is known, it may end those begun before it alone, as a row that ends one does in a pair
                // of `start` and `end`: EndRow. Where the time itself is not, which it may end is not known of any.)
                if (pair.Decl.PairTimeRead is { } timeSaid && source.Find(timeSaid) is { } times && Moment(Read(source, r, times)) is { } when)
                {
                    apart.Add((when, r, doubt));
                    continue;
                }
                return new EndRows(of, [], doubt);
            }
            if (Moment(cell) is not { } at) continue;
            if (byFailed != null)
            {
                apart.Add((at, r, Err(byFailed.Code, $"which row ends this row of the pair '{pair.Name}' is not known: '{by.First(c => Read(source, r, c) is ErrorValue).Name}', what joins them, failed on row {Quote(RowLabel(source, r))} of '{source.Name}', which begins one ({byFailed.Message})")));
                continue;
            }
            // (Kinds that cannot be matched with one another, 1 m and 1 s, a text and a number: nothing says which row is the
            // next of which, as of a pair with an end of its own (EndRow). They were told apart without a word, each the
            // last of its kind and so without an end. Code review of 2026-12-24, 6.)
            for (int b = 0; b < by.Length; b++)
                if ((One(mine[b]) is RowValue row ? MatchKind(row, row) : GroupOf(One(mine[b]))?.Kind) is { } kind && kinds[b].Add(kind) && !KindsMatch(kinds[b]))
                    return new EndRows(of, [], Err("SR303", $"which row ends a row of the pair '{pair.Name}' is not known: '{by[b].Name}', what joins them, is {Kind(mine[b])} on row {Quote(RowLabel(source, r))} of '{source.Name}', which cannot be matched with what it is on the rows before"));
            string group = by.Length == 0 ? "" : GroupText(mine);
            if (!groups.TryGetValue(group, out var rows)) groups[group] = rows = [];
            rows.Add((at, r));
        }
        apart.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.Row.CompareTo(b.Row));
        var untold = new Dictionary<int, ErrorValue>();
        foreach (var (_, r, why) in apart) untold[r] = why;
        foreach (var rows in groups.Values)
        {
            rows.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.Row.CompareTo(b.Row));
            for (int i = 0, later = 0; i < rows.Count; i++)
            {
                if (later <= i) later = i + 1;
                while (later < rows.Count && rows[later].At <= rows[i].At) later++;
                // (The first of those of no known group to begin later than it: before its next, or at the same moment.
                // Looked for, not walked to from the first in each group: the groups times those rows.)
                int doubt = 0, past = apart.Count;
                while (doubt < past) { int mid = (doubt + past) >> 1; if (apart[mid].At <= rows[i].At) doubt = mid + 1; else past = mid; }
                if (doubt < apart.Count && (later >= rows.Count || apart[doubt].At <= rows[later].At)) untold[rows[i].Row] = apart[doubt].Why;
                else if (later < rows.Count) of[rows[i].Row] = rows[later].Row;
            }
        }
        return new EndRows(of, untold, null);
    }

    // (`Along`, `Outside`: of a pair gone along another table than its source, the rows of that table that end a row
    // of the source and are no rows of it; -1 of the others.)
    sealed record EndRows(int[] Of, Dictionary<int, ErrorValue> Untold, ErrorValue? Wrong, TableData? Along = null, int[]? Outside = null);
    readonly Dictionary<TableData, Calc> _endRows = new(ReferenceEqualityComparer.Instance);

    static bool SaysWeekday(Expr e) => e is MemberExpr { Names: [.., "weekday"] } or PathExpr { Segs: [.., NameSeg { Name: "weekday" }] };

    /// <summary>The parts a date and a month have, by the name written after the point.</summary>
    public static readonly IReadOnlyList<string> DateParts = ["yearMonth", "week", "weekday", "year", "month", "day", "date", "hour", "minute", "second"];

    // .year, .month and .day are the numbers every language gives (month: 1 to 12). .yearMonth is the date cut at its
    // month (2027-01): what rows are grouped by, since a month alone would put January of two years in one group.
    static Value? DatePart(Value v, string name) => (v, name) switch
    {
        (DateValue d, "yearMonth") => new MonthValue(d.D.Year, d.D.Month),
        // (The date cut at its week: the Monday it begins with, as ISO 8601 counts weeks. A date, so that weeks stand in
        // the order of time across a year's end, and `every week` runs them. DESIGN.md §11.165.)
        (DateValue d, "week") => new DateValue(d.D.AddDays(-(((int)d.D.DayOfWeek + 6) % 7))),
        // (The day of the week by its name, not a number: Sunday is 1 to Excel's WEEKDAY and SQL, 0 to JavaScript, 7 to
        // ISO, and `= 3` would be Wednesday to some and Tuesday to others, with nothing said. The same in every culture:
        // `text(時刻, "ddd") = "Wed"` was not sure to be. Ordered by the week, Mon to Sun. Soro-Lab r63, DESIGN.md §11.297.)
        (DateValue d, "weekday") => new TextValue(Weekdays[((int)d.D.DayOfWeek + 6) % 7]),
        (DateValue d, "year") => new NumberValue(d.D.Year, Unit.None, Plain: true),
        (DateValue d, "month") => new NumberValue(d.D.Month, Unit.None, Plain: true),
        (DateValue d, "day") => new NumberValue(d.D.Day, Unit.None, Plain: true),
        (DateTimeValue t, "date") => new DateValue(DateOnly.FromDateTime(t.T)),
        (DateTimeValue t, "hour") => new NumberValue(t.T.Hour, Unit.None, Plain: true),
        (DateTimeValue t, "minute") => new NumberValue(t.T.Minute, Unit.None, Plain: true),
        (DateTimeValue t, "second") => new NumberValue(t.T.Second, Unit.None, Plain: true),
        (DateTimeValue t, _) => DatePart(new DateValue(DateOnly.FromDateTime(t.T)), name),
        (MonthValue m, "year") => new NumberValue(m.Year, Unit.None, Plain: true),
        (MonthValue m, "month") => new NumberValue(m.Month, Unit.None, Plain: true),
        _ => null,
    };

    // A number in a unit against a plain number: the unit is not guessed (`amount > 100` of a column in 円 could be
    // meant as 100円 or not), but how to write it is said, with the number as it was written.
    static string UnitHint(Value l, Value r, BinaryExpr b, Ctx ctx)
    {
        static bool Has(Unit u) => !u.IsNone && !u.IsAny;
        var (unit, plain) = (l, r) switch
        {
            (NumberValue { Unit: var u }, NumberValue { Unit: var p, Percent: false }) when Has(u) && p.IsNone => (u, b.Right),
            (NumberValue { Unit: var p, Percent: false }, NumberValue { Unit: var u }) when Has(u) && p.IsNone => (u, b.Left),
            _ => ((Unit?)null, (Expr?)null),
        };
        // (A code read in hex is a text, and `hr != 0` said only that a text is no number. Soro-Lab r102.)
        var (code, codeSaid, than) = (l, r) switch
        {
            (TextValue { S: var ls }, NumberValue) => (ls, b.Left, b.Right),
            (NumberValue, TextValue { S: var rs }) => (rs, b.Right, b.Left),
            _ => ("", b.Left, b.Right),
        };
        if (code.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && HexOf(code) != null || code.Length > 0 && ctx.Formula.Slice(than).StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            // (A comparison with a number: the number written in hex says how the code is read, ExprParser.InHex.)
            bool held = b.Op is "=" or "!=" or "<" or "<=" or ">" or ">=" && than is NumberLit { Value: >= 0 and <= ulong.MaxValue } plainly && plainly.Value == decimal.Truncate(plainly.Value);
            string number = held ? ctx.Formula.Slice(codeSaid) : $"hex({ctx.Formula.Slice(codeSaid)})";
            string other = held ? $"0x{(ulong)((NumberLit)than).Value:X}" : ctx.Formula.Slice(than);
            string asNumber = ReferenceEquals(codeSaid, b.Left) ? $"{number} {b.Op} {other}" : $"{other} {b.Op} {number}";
            return $": a code in hex is the text it is written as, and is compared with a number written so, {(held ? $"`{asNumber}`" : $"`{ctx.Formula.Slice(codeSaid)} = 0x103`; hex(…) is its number (`{asNumber}`)")}";
        }
        if (unit == null || plain == null) return "";
        string written = ctx.Formula.Slice(plain);
        return plain is NumberLit
            ? $": write the number with its unit (`{written}{unit}`)"
            : $": give it the unit (`({written}) * 1{unit}`)";
    }

    // A number held against a length of time: what makes the one the other. Of a number in a unit the book says to be
    // so much time (`unit コマ = 90min`), `in`; of any other, multiplied by one. (`5コマ > 3h` was told `ms * 1ms`.)
    string SpanHint(Value number, Expr said, Ctx ctx) => InTime(number, said, ctx) ?? ": a number becomes a length of time multiplied by one (`ms * 1ms`, `second * 1s`)";

    string? InTime(Value number, Expr said, Ctx ctx)
    {
        if (number is NumberValue { Unit: { IsNone: false, IsAny: false } unit })
            try
            {
                if (Turning(unit, Unit.Of("min")) != null)
                    return $": a number in {unit} is a length of time once it is turned into a unit of time with `in` (`({ctx.Formula.Slice(said)} in min)`)";
            }
            catch (OverflowException) { }
        return null;
    }

    // Two numbers of one kind and two units (m and cm, 人年 and 人月 where the book says how many): they are not added
    // or held against each other as they stand, and what makes them one unit is said. (It was "cannot add a number in
    // 人年 and a number in 人月", of a book whose own line says that a 人年 is 12 人月.)
    string OneKindHint(Value l, Value r, BinaryExpr b, Ctx ctx)
    {
        if ((l, r) is not (NumberValue { Unit: { IsNone: false, IsAny: false } from }, NumberValue { Unit: { IsNone: false, IsAny: false } to }) || from.Equals(to)) return "";
        try { if (Turning(from, to) == null) return ""; }
        catch (OverflowException) { return ""; }
        string left = ctx.Formula.Slice(b.Left);
        return $": the two are of one kind, and one is turned into the other's unit with `in` (`{(b.Left is PathExpr or NumberLit or CallExpr { Name: not "in" } ? left : $"({left})")} in {to}`)";
    }

    Value EvalBinary(BinaryExpr b, Ctx ctx)
    {
        if (b.Op is "and" or "or") return Logic(b, ctx);
        var l = Eval(b.Left, ctx);
        if (l is ErrorValue) return l;

        if (b.Op == "??") return l is EmptyValue ? Eval(b.Right, ctx) : l;

        var r = Eval(b.Right, ctx);
        if (r is ErrorValue) return r;
        return Operate(b, l, r, ctx);
    }

    // `and`, `or`. (Apart from EvalBinary, which calls itself as deep as a formula is long, `1 + 1 + … + 1`: its frame
    // stays small. A deep formula of 499 operators is calculated on a stack of 1 MB, FormulaEdgeTests.)
    Value Logic(BinaryExpr b, Ctx ctx)
    {
        var l = Eval(b.Left, ctx);
        // (An empty side of `and`, `or` itself, a column of true and false with nothing in the cell or `prev(失敗 by 種類)`
        // of the first row of a group, is an error the other side decides where it can, as any error is (§11.261). It was
        // an error on the left whatever the right said, and on the right only where the left did not decide, so `A and
        // prev(…)` and `prev(…) and A` came to different things. Soro-Lab r89, DESIGN.md §11.345.)
        if (l is EmptyValue) l = EmptySide(b.Left, ctx);
        // (What an empty cell leaves unsaid, `状態 >= 400` of a row with no 状態, is neither true nor false: beside
        // `or`, what the other side says is the answer when that is true, and beside `and` when it is false. The whole
        // condition was unsaid with it, and a row whose other side held was left out: `状態 >= 400 or 内容 has "ERROR"`
        // missed the errors of the lines that write no status. Soro-Lab r51, DESIGN.md §11.259.)
        // (So of any side that cannot be said, a cell that failed too: `金額 > 100 and 種別 = "a"` of a row whose 金額 is
        // no number is false where 種別 is not a, whichever side is written first. It was an error with the failed cell
        // on the left and false with it on the right; and what a condition comes to on a row is then told by its parts
        // in any order, which the ways that find rows without asking each of them go by. DESIGN.md §11.261.)
        if (l is ErrorValue)
            return Eval(b.Right, ctx) switch
            {
                BoolValue decides when decides.B == (b.Op == "or") => decides,
                ErrorValue wrong when Unsaid(l) && !Unsaid(wrong) => wrong,
                _ => l,
            };
        if (l is not BoolValue lb) return NoCondition(b, b.Left, l, ctx);
        if (lb.B == (b.Op == "or")) return lb;
        var rv = Eval(b.Right, ctx);
        if (rv is EmptyValue) return EmptySide(b.Right, ctx);
        return rv is ErrorValue or BoolValue ? rv : NoCondition(b, b.Right, rv, ctx);
    }

    // A side of `and`, `or` that is neither true nor false. (`時刻 during A to B`, a column before a word of time: the
    // word is of the rows, by the time of their table, and the column before it was read as one more condition,
    // `時刻 and during …`: "'and' needs true/false", of a formula with no `and` in it. Soro-Lab r124, DESIGN.md §11.426.)
    ErrorValue NoCondition(BinaryExpr b, Expr side, Value v, Ctx ctx)
    {
        string said = ctx.Formula.Slice(side), text = ctx.Formula.Text;
        if (side is PathExpr && side.End <= text.Length && System.Text.RegularExpressions.Regex.Match(text[side.End..], @"^\s+(after|before|during|around|at)\s") is { Success: true } time)
        {
            string word = time.Groups[1].Value;
            return Err("SR303", $"`{said} {word} …`: `{word}` is said of the rows, by the time of their table, and takes no column before it: `TABLE {word} …`, `TABLE where CONDITION {word} …`, "
                + $"`where not ({word} …)` for the rows it leaves out. ('{said}' is {Kind(v)}, and was read as a condition of its own. Of a column that is not the table's time, the comparison is written out: {(word == "during" ? $"`{said} >= A and {said} <= B`" : $"`{said} > A`, `{said} < A`")}.)");
        }
        return Err("SR303", $"'{b.Op}' needs true/false, but '{said}' is {Kind(v)}");
    }

    static bool InHex(Expr e, Ctx ctx) => ctx.Formula.Slice(e).StartsWith("0x", StringComparison.OrdinalIgnoreCase);

    // No row by a key with a code in it written as a number: how the row is named, and how it is found by the number.
    static ErrorValue CodeAsKey(TableData t, IReadOnlyList<Expr> keys, Ctx ctx)
    {
        string quoted = string.Join(", ", keys.Select(k => InHex(k, ctx) ? $"\"{ctx.Formula.Slice(k)}\"" : ctx.Formula.Slice(k)));
        string column = t.Keys.Zip(keys).First(k => InHex(k.Second, ctx)).First.Name;
        return Err("SR310", $"a row is named by its key as its cells write it, a code in quotes: {t.Name}[{quoted}] (by its number, `first({t.Name} where {column} = 0x…)`)");
    }

    // The `value` of the book a name alone is, on a row whose table has no column of that name. Null: none.
    string? NamesValue(Expr e, Ctx ctx) =>
        e is PathExpr { Segs: [NameSeg { Name: var name }] } && ctx.Table?.Find(name) == null && Decl.Values.Any(v => v.Name == name) ? name : null;

    // A `value` that is a code in hex as a text, `value 対象 = "0x0"`: held against a cell that writes the number with other
    // digits it is told (Operate), which an index of the texts of the cells would pass over: each row is asked.
    bool CodeAsText(Expr e, Value v, Ctx ctx) => v is TextValue { S: var s } && s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && NamesValue(e, ctx) != null;

    // `内容 has 語` where 語 is "" or an empty cell: every text holds nothing at all, which no one asks. (Written so in the
    // formula it is refused as it is read, ExprParser.LooksForSomething.)
    static ErrorValue LooksForNothing(string op, Expr of, Ctx ctx) =>
        Err("SR303", $"`{op}` looks for a text, but in '{ctx.Formula.Slice(of)}' what it is to look for is empty: every text would hold it (where that may be, say the rows it is asked of: term is not empty and message {op} term)");

    /// <summary>`0` as it is written in a formula, a number of nothing: the one number that is the same in hex and otherwise.</summary>
    internal static bool Nought(Expr e) => e is NumberLit { Value: 0, Percent: false, Unit: var unit } && (unit.IsNone || unit.IsAny);

    // What an operator comes to of the two values. (Apart from what evaluates them, which calls itself as deep as the
    // formula is: this one's frame is large, and is on the stack once, not once for each operator of a long formula.)
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    Value Operate(BinaryExpr b, Value l, Value r, Ctx ctx)
    {
        // (A day of the week against a text that is none, `時刻.weekday = "wed"`, `= "Wednesday"`: of no row, with
        // nothing said. DESIGN.md §11.297.)
        if (l is TextValue { S: var lday } && r is TextValue { S: var rday } && b.Op is "=" or "!=" or "<" or "<=" or ">" or ">="
            && (WeekdayRank(lday) == null) != (WeekdayRank(rday) == null) && (SaysWeekday(b.Left) || SaysWeekday(b.Right)))
            return Err("SR303", $"'{ctx.Formula.Slice(WeekdayRank(lday) == null ? b.Left : b.Right)}' is no day of the week: .weekday is one of {string.Join(", ", Weekdays.Select(d => $"\"{d}\""))}");
        // (A code against nought, `hr != 0`: nought is one number however its digits are read, so the text is the number it
        // writes, as beside `0x0`. Any other number written so, `hr = 80070005`, says nothing of how it is read, and is told.
        // Soro-Lab r115, DESIGN.md §11.412.)
        if (b.Op is "=" or "!=" or "<" or "<=" or ">" or ">=")
        {
            if (l is TextValue { S: var lcoded } && Nought(b.Right) && HexOf(lcoded) is { } lwrites) l = new NumberValue(lwrites, Unit.None);
            else if (r is TextValue { S: var rcoded } && Nought(b.Left) && HexOf(rcoded) is { } rwrites) r = new NumberValue(rwrites, Unit.None);
        }
        // A number in s (ms, min, h, d) is a length of time where it meets one or a day: compared, added, taken away,
        // divided (`所要 > 2s` of a column in ms; `開始 + 待ち` of one in s). And a length of time is its seconds, a number
        // in s, where it is multiplied with or divided by a number of a unit, or by another length, or raised: 距離 / 2s
        // is in m/s, T * T in s². DESIGN.md §11.187.
        // (Compared, a length of time and numbers of time in whatever units are held against one another by their
        // seconds: Order and Equal, as what puts values in order and what tells them apart have them. Two numbers of
        // time in two units are not added: what unit the sum is in is said with `in`. DESIGN.md §11.485, §11.486.)
        if (b.Op is "+" or "-" or "/")
        {
            bool days = b.Op is "+" or "-";
            // (A nought of no unit yet, the sum of no lengths of time: no time at all. `開始 + sum(待ち where …)`.)
            static SpanValue? Length(NumberValue n) => n is { Unit.IsAny: true, N: 0 } ? new SpanValue(TimeSpan.Zero) : AsSpan(n);
            if ((l is SpanValue || days && l is DateValue or DateTimeValue) && r is NumberValue rn && Length(rn) is { } rs) r = rs;
            else if ((r is SpanValue || days && r is DateValue or DateTimeValue) && l is NumberValue ln && Length(ln) is { } ls) l = ls;
        }
        if (b.Op is "*" or "/" or "^" && (l is SpanValue || r is SpanValue))
        {
            static bool United(Value v) => v is NumberValue { Unit: { IsNone: false, IsAny: false } };
            bool both = l is SpanValue && r is SpanValue;
            if (l is SpanValue sl && (b.Op == "^" || both && b.Op == "*" || United(r))) l = Seconds(sl);
            if (r is SpanValue sr && b.Op != "^" && l is NumberValue && (United(l) || b.Op == "/")) r = Seconds(sr);
            // (Both of time then, in seconds: s·ms is no unit.)
            if (l is NumberValue a && r is NumberValue c2 && SecondsPer(a.Unit) is { } pa && SecondsPer(c2.Unit) is { } pc)
                (l, r) = (new NumberValue(a.N * pa, Second), new NumberValue(c2.N * pc, Second));
        }
        if (b.Op is "=" or "!=")
        {
            // (One level written two ways, `重さ != "Info"` of a log that writes INFO: never equal, and every row was taken
            // without a word. Said, with how the two are one. DESIGN.md §11.114.)
            if ((l, r) is (TextValue { S: var ls }, TextValue { S: var rs }) && ls != rs && (b.Left is TextLit || b.Right is TextLit)
                && Level(ls) is var lv && lv == Level(rs) && LevelRank(lv) != null)
            {
                var (cell, written) = b.Right is TextLit ? (b.Left, rs) : (b.Right, ls);
                // (How the column itself is read so: by its name where the cell is a column, `orders["a"].lv` is none.)
                string said = ctx.Formula.Slice(cell), name = said.All(ch => char.IsLetterOrDigit(ch) || ch == '_') ? said : "NAME";
                return Err("SR303", $"\"{ls}\" and \"{rs}\" are one level written two ways, and as texts never equal: write \"{(written == ls ? rs : ls)}\" as the cells write it, or compare level({said}) with \"{lv}\" (a format reads it so, {{{name}:level}}; a column of a file, typed `col {name} : level`)");
            }
            // (One number written in hex two ways, `hr != "0x0"` of a log that writes 0x00000000: never equal as texts, and
            // every row was taken without a word. As the levels are. Soro-Lab r102, DESIGN.md §11.394. Written in the
            // formula, the text is refused as it is read (ExprParser.CodeInQuotes, §11.398); here, a `value` that is one.)
            if ((l, r) is (TextValue { S: var lh }, TextValue { S: var rh }) && lh != rh
                && lh.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && rh.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                && HexOf(lh) is { } lcode && HexOf(rh) == lcode && (NamesValue(b.Left, ctx) ?? NamesValue(b.Right, ctx)) is { } value)
                return Err("SR303", $"\"{lh}\" and \"{rh}\" are one number written in hex two ways, and as texts never equal: compare the numbers, hex({ctx.Formula.Slice(b.Left)}) {b.Op} hex({ctx.Formula.Slice(b.Right)}), or write the code as a number, `value {value} = 0x{(NamesValue(b.Left, ctx) != null ? lh : rh).Trim()[2..]}`, and compare hex(…) with it");
            // (A cell that is the text written but for the kind of a space, a no-break space where the book writes a
            // space: never equal, and the two look the same wherever they are shown. Said, as the levels are. §11.166.)
            if ((l, r) is (TextValue { S: var lt }, TextValue { S: var rt }) && lt.Length == rt.Length && lt != rt
                && (b.Right is TextLit && AnySpace.Holds(lt) && AnySpace.Plain(lt) == rt || b.Left is TextLit && AnySpace.Holds(rt) && AnySpace.Plain(rt) == lt))
            {
                var (cell, held) = b.Right is TextLit ? (b.Left, lt) : (b.Right, rt);
                int at = AnySpace.First(held);
                return Err("SR303", $"'{ctx.Formula.Slice(cell)}' holds {AnySpace.Name(held[at])} where \"{(b.Right is TextLit ? rt : lt)}\" writes a space (`{LogShapes.SpaceShown(held, at)}`), and as texts the two are never equal: compare them with the spaces made one, replace({ctx.Formula.Slice(cell)}, \" \", \" \") {b.Op} …, or look for the text with `has`, which takes any kind of space for a space");
            }
            // (An end of a pair held against a row, `後 = 最初の失敗`: the row it is, as after a point. See RowOfEnd.)
            if (l is DateTimeValue or DateValue && r is RowValue || r is DateTimeValue or DateValue && l is RowValue)
            {
                var end = l is RowValue ? b.Right : b.Left;
                // (As a path, which knows the cell it read: `後` of the row looked at, `this.後`, `first(沈黙).後`.)
                Expr asRow = end switch
                {
                    PathExpr p => new PathExpr([.. p.Segs, new NameSeg(ItsRow)], end.Start, end.End),
                    MemberExpr m => m with { Names = [.. m.Names, ItsRow] },
                    _ => new MemberExpr(end, [ItsRow], end.Start, end.End),
                };
                if (Eval(asRow, ctx) is RowValue its)
                {
                    if (l is RowValue) r = its; else l = its;
                }
            }
            var eq = Equal(l, r);
            if (eq == null) return Err("SR303", $"cannot compare {Kind(l)} with {Kind(r)} in '{ctx.Formula.Slice(b)}'{UnitHint(l, r, b, ctx)}{OneKindHint(l, r, b, ctx)}");
            return BoolValue.Of(eq.Value == (b.Op == "="));
        }

        // `内容 has "timeout"`: whether a text holds another somewhere, large and small letters alike (as a search does).
        // An empty cell holds nothing.
        // (`starts` and `ends` alike: at its start, at its end. `has word`: where no letter or digit stands beside it.)
        if (b.Op is "has" or "has word" or "starts" or "ends")
        {
            // (A text worked out to be "", as an empty cell: every text would hold it. Soro-Lab r106, DESIGN.md §11.398.)
            if (r is EmptyValue or TextValue { S.Length: 0 }) return LooksForNothing(b.Op, b, ctx);
            if (r is not TextValue part) return Err("SR303", $"`{b.Op}` looks for a text, but in '{ctx.Formula.Slice(b)}' the right is {Kind(r)}: write it in quotes");
            if (l is EmptyValue) return BoolValue.False;
            if (l is not TextValue whole) return Err("SR303", $"`{b.Op}` looks in a text, but in '{ctx.Formula.Slice(b)}' the left is {Kind(l)}");
            // (Of a cell that was cut, past the cut too: the row is read from its file, whole. Not for its start, which
            // the cell has. DESIGN.md §11.134.)
            // (A space written in what is looked for finds any kind of space, a no-break space among them: §11.166.)
            string In(string text) => AnySpace.For(text, part.S);
            return BoolValue.Of(b.Op switch
            {
                // (Of `has`, a number at an end of what is looked for is one of its own, no digit or letter beside it: HasText.
                // `starts` and `ends` look at the end they name, letter for letter.)
                "starts" => StartsText(In(whole.S), part.S),
                "ends" => EndsText(In(Whole(whole.S)), part.S),
                "has word" => HasWord(In(whole.S), part.S) || IsCut(whole.S) && HasWord(In(Whole(whole.S)), part.S),
                _ => HasText(In(whole.S), part.S) || IsCut(whole.S) && HasText(In(Whole(whole.S)), part.S),
            });
        }

        // Two texts put together: `level + ": " + message`. (An empty cell beside a text is no text at all: nothing is put
        // there. A number beside a text is refused as before: which of the two was meant is not guessed.)
        if (b.Op == "+" && (l is TextValue || r is TextValue) && l is TextValue or EmptyValue && r is TextValue or EmptyValue)
            return new TextValue(((l as TextValue)?.S ?? "") + ((r as TextValue)?.S ?? ""));

        // (The end of a pair that did not end, read from its column: no row, as where it was found. DESIGN.md §11.135.)
        if (b.Op is "-" or "/") (l, r) = (EndOfNone(l, b.Left, ctx), EndOfNone(r, b.Right, ctx));
        if (b.Op is "+" or "-" or "*" or "/" && NoStep(b.Op, l, r)) return EmptyValue.NoStep;
        if (l is EmptyValue) return EmptyOperand(b.Left, ctx);
        if (r is EmptyValue) return EmptyOperand(b.Right, ctx);

        if (b.Op is "<" or "<=" or ">" or ">=")
        {
            // (Levels are texts, and `重さ >= "Warn"` compared them by their letters: "Error" and "Fatal" came before "Warn",
            // and were left out without a word. Their order is no order of texts, in Soro as in Excel: said, with the
            // levels at and above it. DESIGN.md §11.112.)
            // (A level against a text that is no level, `重さ >= "Warning"`: by their letters it would be an answer, and a
            // wrong one. Said, with how the levels are written.)
            if ((l, r) is (TextValue { S: var ls }, TextValue { S: var rs }) && LevelRank(ls) != null != (LevelRank(rs) != null) && (LevelRank(ls) ?? LevelRank(rs)) != null
                && (b.Left is TextLit || b.Right is TextLit) && Level(LevelRank(ls) == null ? ls : rs) is var meant && LevelRank(meant) != null)
                return Err("SR303", $"a level is compared with a level as `level()` writes it: \"{meant}\", not \"{(LevelRank(ls) == null ? ls : rs)}\" ({string.Join(", ", LogLevels.Select(x => x.Level))})");
            var order = Order(l, r);
            // (A number of milliseconds against a length of time: what makes the one the other is said.)
            string hint = (l, r) is (NumberValue, SpanValue) or (SpanValue, NumberValue) ? SpanHint(l is NumberValue ? l : r, l is NumberValue ? b.Left : b.Right, ctx) : UnitHint(l, r, b, ctx);
            if (order == null) return Err("SR303", $"cannot compare {Kind(l)} with {Kind(r)} in '{ctx.Formula.Slice(b)}'{hint}{OneKindHint(l, r, b, ctx)}");
            return BoolValue.Of(b.Op switch { "<" => order < 0, "<=" => order <= 0, ">" => order > 0, _ => order >= 0 });
        }

        // Days, times and the lengths of time between them.
        if (l is DateValue or DateTimeValue or SpanValue || r is DateValue or DateTimeValue or SpanValue)
        {
            try
            {
                switch (l, r, b.Op)
                {
                    // One day or time less another is what lies between them.
                    case (DateValue or DateTimeValue, DateValue or DateTimeValue, "-"):
                        return new SpanValue(Moment(l)!.Value - Moment(r)!.Value);
                    // A day and whole days is a day; with a part of a day, or from a time, it is a time.
                    case (DateValue or DateTimeValue, SpanValue by, "+" or "-"):
                        return Moved(l, b.Op == "+" ? by.S : -by.S);
                    case (SpanValue by, DateValue or DateTimeValue, "+"):
                        return Moved(r, by.S);
                    case (SpanValue x1, SpanValue y1, "+"): return new SpanValue(x1.S + y1.S);
                    case (SpanValue x1, SpanValue y1, "-"): return new SpanValue(x1.S - y1.S);
                    case (SpanValue x1, SpanValue y1, "/"):
                        if (y1.S == TimeSpan.Zero) return Err("SR304", $"'{ctx.Formula.Slice(b.Right)}' is no time at all, and nothing divides by zero");
                        return new NumberValue((decimal)x1.S.Ticks / y1.S.Ticks, Unit.None);
                    case (SpanValue x1, NumberValue { Unit: { IsNone: true } or { IsAny: true } } k, "*"): return new SpanValue(TimeSpan.FromTicks((long)(x1.S.Ticks * k.N)));
                    case (NumberValue { Unit: { IsNone: true } or { IsAny: true } } k, SpanValue y1, "*"): return new SpanValue(TimeSpan.FromTicks((long)(y1.S.Ticks * k.N)));
                    case (SpanValue x1, NumberValue { Unit: { IsNone: true } or { IsAny: true } } k, "/"):
                        if (k.N == 0) return Err("SR304", $"'{ctx.Formula.Slice(b.Right)}' is zero, and nothing divides by zero");
                        return new SpanValue(TimeSpan.FromTicks((long)(x1.S.Ticks / k.N)));
                }
            }
            catch (Exception e) when (e is OverflowException or ArgumentOutOfRangeException)
            {
                return Err("SR303", $"'{ctx.Formula.Slice(b)}' is out of the days and times that can be written");
            }
            return Err("SR303", $"'{b.Op}' cannot be done with {Kind(l)} and {Kind(r)} in '{ctx.Formula.Slice(b)}'"
                + (l is SpanValue && r is NumberValue || l is NumberValue && r is SpanValue
                    ? InTime(l is NumberValue ? l : r, l is NumberValue ? b.Left : b.Right, ctx) ?? ": a length of time is written 0.25s, 90s, 10min, 1.5h or 3d, and its number is .milliseconds, .seconds, .minutes, .hours or .days" : ""));
        }

        if (l is not NumberValue x || r is not NumberValue y)
            return Err("SR303", $"'{b.Op}' needs numbers, but in '{ctx.Formula.Slice(b)}' the left is {Kind(l)} and the right is {Kind(r)}");

        try
        {
            switch (b.Op)
            {
                case "+" or "-":
                    if (!Unit.Compatible(x.Unit, y.Unit))
                        return Err("SR302", $"cannot {(b.Op == "+" ? "add" : "subtract")} {Kind(x)} and {Kind(y)} in '{ctx.Formula.Slice(b)}'{OneKindHint(x, y, b, ctx)}");
                    return new NumberValue(b.Op == "+" ? x.N + y.N : x.N - y.N, Unit.Pick(x.Unit, y.Unit), x.Percent && y.Percent, x.Plain || y.Plain);   // 日付.year + 1 is a year too
                case "*":
                    return new NumberValue(x.N * y.N, x.Unit.Multiply(y.Unit));
                case "^":
                {
                    if (!(y.Unit.IsNone || y.Unit.IsAny)) return Err("SR302", $"a number is raised to a plain number, but in '{ctx.Formula.Slice(b)}' the right is {Kind(y)}");
                    if (x.Unit.Power(y.N) is not { } unit) return Err("SR302", $"{Kind(x)} raised to {Plain(y.N)} has no unit in '{ctx.Formula.Slice(b)}': each unit is taken so many times (m ^ 2 is m2, m2 ^ 0.5 is m)");
                    return Raised(x.N, y.N) is { } to ? new NumberValue(to, unit)
                        : Err("SR304", x.N == 0 ? $"'{ctx.Formula.Slice(b.Left)}' is zero, and zero has no power below nothing" : $"'{ctx.Formula.Slice(b.Left)}' is less than nothing ({Plain(x.N)}), and has no power of {Plain(y.N)}");
                }
                default:
                    if (y.N == 0) return Err("SR304", $"'{ctx.Formula.Slice(b.Right)}' is zero, and nothing divides by zero");
                    return new NumberValue(x.N / y.N, x.Unit.Divide(y.Unit));
            }
        }
        catch (OverflowException) { return Err("SR303", $"'{ctx.Formula.Slice(b)}' is too large a number"); }
    }

    static string Plain(decimal n) => n.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// A number raised to another, or null where there is none (zero to less than nothing, less than nothing to a part).
    /// To a whole number it is multiplied out, with every digit a number holds; to a half it is the root; to another
    /// part, as a calculator has it (fifteen digits).
    /// </summary>
    internal static decimal? Raised(decimal x, decimal to)
    {
        if (to == 0) return 1;
        if (x == 0) return to > 0 ? 0 : null;
        if (to == decimal.Truncate(to) && Math.Abs(to) <= 256)
        {
            decimal made = 1, by = x;
            for (int n = (int)Math.Abs(to); n > 0; n >>= 1, by = n > 0 ? by * by : by)
                if ((n & 1) == 1) made *= by;
            return to > 0 ? made : 1 / made;
        }
        if (x < 0) return null;
        if (to == 0.5m) return Root(x);
        double d = Math.Pow((double)x, (double)to);
        if (double.IsNaN(d) || double.IsInfinity(d)) throw new OverflowException();
        return OfDouble(d);
    }

    /// <summary>
    /// A number worked out in binary (a root, a power, a logarithm, what Excel holds) as a number of the book: to the 15
    /// digits such a number tells, so that the root of 0.04 is 0.2. Not the runtime's own `(decimal)d`: .NET 10 rounds to
    /// 15 digits, .NET 11 gives every digit of the binary number (0.2000000000000000111…), and Soro runs on the newest
    /// runtime the machine has, so the same book gave other answers there (the tests of the CI, DESIGN.md §11.250).
    /// What is too large for a number, or none, throws <see cref="OverflowException"/>, as the cast does.
    /// </summary>
    internal static decimal OfDouble(double d)
    {
        if (!double.IsFinite(d)) throw new OverflowException();
        // (A whole number of 15 digits or fewer is itself.)
        if (Math.Abs(d) < 1e15 && d == Math.Truncate(d)) return (long)d;
        // (Its 15 digits as it is written, read as a number; the zeros at their end let go.)
        return decimal.Parse(d.ToString("E14", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture) / 1.0000000000000000000000000000m;
    }

    /// <summary>The square root of a number that is not less than nothing: to every digit a number holds, and exactly where it has one (the root of 6.25 is 2.5).</summary>
    internal static decimal Root(decimal n)
    {
        if (n <= 0) return 0;
        decimal r = OfDouble(Math.Sqrt((double)n));
        if (r == 0) return 0;
        for (int i = 0; i < 3; i++) r = (r + n / r) / 2;
        decimal near = Math.Round(r, 13);
        return near * near == n ? near : r;
    }

    /// <summary>Whether two values are the same; null when they are of kinds that cannot be compared.</summary>
    bool? Equal(Value a, Value b)
    {
        switch (a, b)
        {
            case (EmptyValue, EmptyValue): return true;
            // An empty cell holds no text: it is the text "" (`error = ""`, as a spreadsheet has it), and no other.
            case (EmptyValue, TextValue t): return t.S.Length == 0;
            case (TextValue t, EmptyValue): return t.S.Length == 0;
            case (EmptyValue, _) or (_, EmptyValue): return false;
            // (Two numbers of time in two units, and one beside a length of time: by their seconds, as Order has them
            // and as what tells values apart does, One. A number beside a length of time was rounded to a tick of
            // 100 ns here and not there: the same to `=`, and two groups. DESIGN.md §11.486.)
            case (NumberValue x, NumberValue y):
                return Unit.Compatible(x.Unit, y.Unit) ? x.N == y.N : SecondsOf(x) is { } sx && SecondsOf(y) is { } sy ? sx == sy : null;
            case (SpanValue, NumberValue) or (NumberValue, SpanValue): return BesideTime(a) is { } sa && BesideTime(b) is { } sb ? sa == sb : null;
            case (TextValue x, TextValue y): return x.S == y.S;
            case (DateValue x, DateValue y): return x.D == y.D;
            case (DateTimeValue or DateValue, DateTimeValue or DateValue): return Moment(a) == Moment(b);
            case (SpanValue x, SpanValue y): return x.S == y.S;
            case (MonthValue x, MonthValue y): return x.Year == y.Year && x.Month == y.Month;
            case (BoolValue x, BoolValue y): return x.B == y.B;
            // (Two lines of a fit: the same line, as what tells values apart has them. It was "cannot compare".)
            case (FitValue x, FitValue y): return x.Fit == y.Fit && x.Group == y.Group;
            case (RowValue x, RowValue y): return x.Table == y.Table ? x.Row == y.Row : SameRow(x, y);
            // A row stands for its key: 明細.役割 (a row of 単価表) matches 単価表.役割 (the key itself).
            case (RowValue x, _): return KeyOfRow(x) is var key && key is not RowValue ? Equal(key, b) : null;
            case (_, RowValue): return Equal(b, a);
            default: return null;
        }
    }

    // Two rows of tables of other names: a row of a subset, or of any table that only takes, orders or adds columns to
    // the rows of another, is the row of that other (`後 = 最初の失敗` of `mark 最初の失敗 = first(失敗)`, `subset 失敗`:
    // it was "cannot compare a row of 'logs' with a row of '失敗'", of one line of one log); and a row of a table of
    // several sources is its source's. A row of a pivot, of a pair or of a join stands for more than one row, and is its own
    // table's. Null: of tables that have nothing to do with one another. (Found by trying the handbook's own line with
    // the book of Soro-Lab r102, DESIGN.md §11.394.)
    bool? SameRow(RowValue x, RowValue y)
    {
        var (a, i) = Stands(Of(x), x.Row);
        var (b, j) = Stands(Of(y), y.Row);
        if (ReferenceEquals(a, b)) return i == j;
        return StandFor(Of(x)).Overlaps(StandFor(Of(y))) ? false : null;
    }

    // Whether each row of a table is a row of the one it is made from, and no more.
    static bool OnlyTakes(TableData t) => t.Source != null && !t.Decl.IsPivot && t.Groups == null && !t.Decl.IsPair;

    // The sources of a table of several, as the columns that take from them hold them. Null: a table of one, or a `join`.
    static Column? OfSeveral(TableData t) => t.Columns.FirstOrDefault(c => c.Joined != null) is { } of && of.Joined!.Any(p => p.Table?.PartAlias != null) ? of : null;

    // The row a row stands for, in the last table down it is a row of.
    (TableData Table, int Row) Stands(TableData t, int row)
    {
        while (OnlyTakes(t) && row >= 0 && row < t.RowCount)
        {
            Note(t.Rows);
            if (OfSeveral(t) is { } several)
            {
                if (several.Joined!.FirstOrDefault(p => p.Rows[row] >= 0) is not { Table: { } part } its) return (t, row);
                (t, row) = (part, its.Rows[row]);
            }
            else if (t.Columns.Any(c => c.Joined != null)) return (t, row);
            else (t, row) = (t.Source!, t.SourceRow(row));
        }
        return (t, row);
    }

    // The tables the rows of a table can be rows of, at the bottom.
    static HashSet<TableData> StandFor(TableData t)
    {
        var found = new HashSet<TableData>(ReferenceEqualityComparer.Instance);
        void Down(TableData of)
        {
            while (OnlyTakes(of))
            {
                if (OfSeveral(of) is { } several)
                {
                    foreach (var part in several.Joined!) if (part.Table != null) Down(part.Table);
                    return;
                }
                if (of.Columns.Any(c => c.Joined != null)) break;
                of = of.Source!;
            }
            found.Add(of);
        }
        Down(t);
        return found;
    }

    static Value Moved(Value from, TimeSpan by) =>
        from is DateValue d && by.Ticks % TimeSpan.TicksPerDay == 0 ? new DateValue(d.D.AddDays((int)(by.Ticks / TimeSpan.TicksPerDay))) : new DateTimeValue(Moment(from)!.Value + by);

    static DateTime? Moment(Value v) => v switch { DateTimeValue t => t.T, DateValue d => d.D.ToDateTime(TimeOnly.MinValue), _ => null };

    static int? Order(Value a, Value b) => (a, b) switch
    {
        // (Numbers of time in two units, and one beside a length of time: by their seconds. One order for `<`, for
        // `min`, `rank` and `sort`, and for the rows found by the order of a column: `<` answered where `min` said
        // "cannot compare". DESIGN.md §11.486.)
        (NumberValue x, NumberValue y) => Unit.Compatible(x.Unit, y.Unit) ? x.N.CompareTo(y.N) : SecondsOf(x) is { } sx && SecondsOf(y) is { } sy ? sx.CompareTo(sy) : null,
        (SpanValue, NumberValue) or (NumberValue, SpanValue) => BesideTime(a) is { } sa && BesideTime(b) is { } sb ? sa.CompareTo(sb) : null,
        // (Two levels of a log, as `level()` and `{重さ:level}` write them: by how grave they are, Trace to Fatal, not by
        // their letters, by which "Error" and "Fatal" come before "Warn". DESIGN.md §11.130.)
        (TextValue x, TextValue y) => LevelRank(x.S) is { } lx && LevelRank(y.S) is { } ly ? lx.CompareTo(ly)
            : WeekdayRank(x.S) is { } wx && WeekdayRank(y.S) is { } wy ? wx.CompareTo(wy) : string.CompareOrdinal(x.S, y.S),
        (DateValue x, DateValue y) => x.D.CompareTo(y.D),
        // (A time beside a day: the day is its start, so `時刻 >= 2027-01-31` is that day and after.)
        (DateTimeValue or DateValue, DateTimeValue or DateValue) => Moment(a)!.Value.CompareTo(Moment(b)!.Value),
        (SpanValue x, SpanValue y) => x.S.CompareTo(y.S),
        (MonthValue x, MonthValue y) => (x.Year * 12 + x.Month).CompareTo(y.Year * 12 + y.Month),
        _ => null,
    };

    // ---- functions ----

    /// <summary>
    /// What a row is read from, said in a formula: the file (its name, its name without the ending, the ending, its
    /// path), the folder it is in (its name, its path; with a number, so many folders up), the line of the file, and
    /// the name a source has in a table of several (`from "web.log" as web`).
    /// </summary>
    public static readonly string[] PlaceFunctions = ["file", "stem", "series", "ext", "path", "folder", "folderPath", "fileDate", "line", "lineCount", "source"];

    // The row of a table that reads a file which a row of a table made from it is: followed down through tables made
    // from others, joins (the table joined to) and tables of several sources (the source the row is of). With it, the
    // name of the source on the way, when there is one. Null: the row is written in the book, or is no row of a file
    // (a pivot's row stands for many).
    // (The rows of each table on the way are read: at the row being made, of the first, when it is that row. `line()`
    // reads them whole, as a chunk that stayed may stand on other lines; but at its own row of a file's table, it reads
    // them there and notes that it read the lines (`Lines`): what of it a chunk keeps, the chunk's place keeps too.)
    (TableData? Table, int Row, string? Source) Under(TableData t, int row, bool whole = false)
    {
        string? source = null;
        bool own = ReferenceEquals(t, _makingTable) && row == _makingRow;
        if (whole && own)
        {
            if (t.Source == null && t.Segments.Count > 0 && _making is { } making) making.Lines = true;
            else own = false;
        }
        while (row >= 0 && row < t.RowCount)
        {
            Note(t.Rows, own);
            own = false;
            source ??= t.PartAlias;
            if (t.Decl.IsPivot) return (null, -1, source);
            if (t.Source is not { } from) return (t.Decl.SourceFile != null ? t : null, row, source);
            // A table with `join`, a compare, a table of several sources: the row of the table it is made from (the first
            // of its tables) when the row is one of it; else of the first of the others that has it (a source after the
            // first; a row a `full join` or a compare has of the table joined alone).
            // (Not by the first column that takes from another table: that one may take from the table joined alone,
            // `on a = b` of two names, and the columns of a compare side by side; a row of both was then told by where
            // the second is written, and one of the first alone by where the first is. DESIGN.md §11.457.)
            (TableData Table, int Row)? into = null;
            if (t.SourceRow(row) < 0)
                foreach (var c in t.Columns)
                {
                    if (c.Joined == null) continue;
                    foreach (var part in c.Joined)
                        if (part.Rows[row] >= 0 && part.Table != null) { into = (part.Table, part.Rows[row]); break; }
                    if (into != null) break;
                }
            (t, row) = into ?? (from, t.SourceRow(row));
        }
        return (null, -1, source);
    }

    // The source of a table of several a row asking is of, by its name, and the row there (-1: the row is of another
    // source). Null: no row asking is of such a table with a source of that name. (Of a name that is a table whose own
    // rows are asked over, `sum(実行.秒 where …)` inside `count(実行 …)`, the caller has found it is that table's rows.)
    (TableData Part, int Row)? FromPart(Ctx ctx, string alias)
    {
        for (var c = ctx; c != null; c = c.Outer)
            if (c.Row >= 0 && HasPart(c.Table, alias) && PartOf(c.Table!, c.Row, alias) is { } found) return found;
        return null;
    }

    // The source of that name of the table of several sources a table's row is of (followed up through the tables made
    // from it), and the row there (-1: the row is of another source, or of none: one a `full join` added of the table
    // joined, which has no row in the table it is made from. DESIGN.md §11.379). Null: the table is of no such table.
    (TableData Part, int Row)? PartOf(TableData t, int row, string alias)
    {
        if (row >= t.RowCount) return null;
        for (int depth = 0; depth < 64; depth++)
        {
            foreach (var col in t.Columns)
            {
                if (col.Joined == null) continue;
                foreach (var part in col.Joined)
                    if (part.Table?.PartAlias == alias) { Note(t.Rows); return (part.Table, row < 0 ? -1 : part.Rows[row]); }
                break;
            }
            if (t.Source is not { } from) break;
            (t, row) = (from, row < 0 ? -1 : t.SourceRow(row));
        }
        return null;
    }

    // Whether a table, or one it is made from, is of several sources one of which has that name: in an aggregate over its
    // rows, `実行.秒` is that source's column of each row, not the table 実行 (DESIGN.md §11.107).
    // (Asked by every aggregate on every row, before the sum of a whole column is looked up: the names are found once a
    // table, not by going through its columns and the tables under it each time.)
    bool HasPart(TableData? t, string alias) => t != null && Array.IndexOf(_partAliases.GetOrAdd(t, PartAliases), alias) >= 0;

    readonly System.Collections.Concurrent.ConcurrentDictionary<TableData, string[]> _partAliases = new(ReferenceEqualityComparer.Instance);

    static string[] PartAliases(TableData? t)
    {
        List<string>? aliases = null;
        for (int depth = 0; t != null && depth < 64; t = t.Source, depth++)
            foreach (var col in t.Columns)
            {
                if (col.Joined == null) continue;
                foreach (var part in col.Joined)
                    if (part.Table?.PartAlias is { } alias && !(aliases ??= []).Contains(alias)) aliases.Add(alias);
                break;
            }
        return aliases == null ? [] : [.. aliases];
    }

    bool IsPartHere(string alias, Ctx ctx)
    {
        for (var c = ctx; c != null; c = c.Outer)
            if (HasPart(c.Table, alias) || HasPart(c.Group?.Source, alias)) return true;
        return false;
    }

    Value Place(CallExpr c, Ctx ctx)
    {
        // The row the formula is calculated for: the nearest table it stands in.
        var at = ctx;
        while (at != null && at.Table == null) at = at.Outer;
        if (c.OfTable is { } of)
        {
            if (!_tables.ContainsKey(of)) return UnknownName(of, ctx);
            // (Of the rows of that table an aggregate counts: `countDistinct(logs.file() where 失敗)`. Elsewhere it names no row.)
            if (at?.Table?.Name != of)
                return Err("SR217", $"{of}.{c.Name}() is of each row of '{of}' an aggregate counts: countDistinct({of}.{c.Name}() where CONDITION); in a `col` of '{of}', {c.Name}(); of one row, ROW.at");
        }
        if (at?.Table == null) return Err("SR217", $"{c.Name}() is of a row of a table that reads a file: write it in a `col` of such a table, or of the rows of a table in an aggregate, countDistinct(TABLE.{c.Name}() where …)");
        int up = 1;
        if (c.Name is "folder" or "folderPath")
        {
            if (c.Args.Count > 1) return Err("SR216", $"write {c.Name}() or {c.Name}(N): N folders up from the file (1: the folder it is in)");
            if (c.Args.Count == 1)
            {
                if (Eval(c.Args[0], ctx) is not NumberValue { N: >= 1 and <= 64 } n || n.N != decimal.Truncate(n.N)) return Err("SR216", $"write {c.Name}(N) with a whole number from 1: N folders up from the file");
                up = (int)n.N;
            }
        }
        else if (c.Args.Count > 0) return Err("SR216", $"write {c.Name}() with nothing between the parentheses");

        var (table, row, source) = Under(at.Table, at.Row, whole: c.Name is "line" or "lineCount");
        if (c.Name == "source") return source != null ? new TextValue(source) : Err("SR217", "source() is the name a source has in a table of several (`table NAME from FILE as NAME, FILE as NAME`): this row is of no such table");
        if (table == null || RowPlace(table, row) is not var (file, line)) return EmptyValue.Instance;
        // (How many lines of the file the row is: its own and those under it, up to the next row; a stack trace under an
        // error. What `next(line() by file()) - line()` came to in three columns, and not for the last row of each file.
        // The line breaks of its record: the lines under a row are kept in it as such, read or left out. DESIGN.md §11.127.)
        // (The last record of a file that does not end with a line break has one more line than breaks.)
        if (c.Name == "lineCount")
            return table.Segments.Count == 0 ? EmptyValue.Instance
                : table.RecordAt(row) is var record && record.Text is [.., not ('\n' or '\r')] ? new NumberValue(record.Newlines + 1, Unit.None)
                : new NumberValue(Math.Max(1, record.Newlines), Unit.None);
        // (The line as the file has it: of rows of JSON, and of a text whose columns the book names, the first row is the
        // first line; of a CSV file, the line under its names.)
        // (A number that names a line, as a year does: written without a separator, 28889, as `mark at` takes it.)
        if (c.Name == "line") return new NumberValue(PlaceLine(table, file, line), Unit.None, Plain: true);
        // (The name the file is said by, which is by the other files the book reads: of this book. DESIGN.md §11.524.)
        if (c.Name == "file") return FileSaid(file);
        return OfFile(file, c.Name, up);
    }

    // formula(COLUMN): of a row read from a sheet of Excel, the formula of its cell in that column, as the sheet holds it
    // (`=D4*2`, a formula filled down as it stands in that cell); empty: what is in the cell was typed (DESIGN.md §11.229).
    Value FormulaOf(CallExpr c, Ctx ctx)
    {
        const string how = "write formula(COLUMN), a column read from a sheet of Excel: the formula of the row's cell in it (`=D4*2`), empty where what is in the cell was typed";
        if (c.Args is not [PathExpr { Segs: [NameSeg { Name: var name }] }]) return Err("SR216", how);
        var at = ctx;
        while (at != null && at.Table == null) at = at.Outer;
        if (at?.Table == null) return Err("SR217", "formula() is of a row of a table that reads a sheet of Excel: write it in a `col` of such a table");
        var (table, row, _) = Under(at.Table, at.Row);
        if (table == null || RowPlace(table, row) is not var (file, line)) return EmptyValue.Instance;
        if (Sheets.Laid(table.Made.GetValueOrDefault(file) ?? file) is not { Sheet: true } sheet)
            return Err("SR217", $"formula() is of a row read from a sheet of Excel (from \"BOOK.xlsx/SHEET\"): '{table.Name}' reads {Path.GetFileName(Packed.Shown(file))}");
        // (Which column of the sheet: by the name its first line gives it, or by its place among those `names` says.)
        if (table.Find(name) is not { Kind: ColumnKind.Data } column)
            return Err("SR217", $"formula({name}): '{name}' is no column '{table.Name}' reads from its sheet");
        string written = column.Decl?.Written ?? column.Name;
        int field = table.Decl.ColumnNames is { } names ? names.IndexOf(column.Name) : Array.IndexOf(sheet.Names, written);
        if (field < 0) field = Array.FindIndex(sheet.Names, n => n.Trim() == written.Trim());
        if (field < 0) return Err("SR217", $"formula({name}): the sheet has no column named '{written}'");
        return sheet.FormulaAt(PlaceLine(table, file, line), field) is { } formula ? new TextValue("=" + formula) : EmptyValue.Instance;
    }

    // What a function of the place says of a file is the same for every row of it, and the rows of a file stand together:
    // what it said of the last file is kept, on each thread, and so made once for each file, not once for each row (a log
    // of a million rows made a million copies of its name).
    [ThreadStatic] static string? t_placeFile;
    [ThreadStatic] static Dictionary<(string Name, int Up), Value>? t_placeOf;

    static readonly System.Text.RegularExpressions.Regex Turned = new(@"[._\- ](?:previous|prev|old|bak|backup|orig)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>The name (without its ending) of a file a log is renamed to when it turns over: `stats_log.previous`.</summary>
    internal static System.Text.RegularExpressions.Regex TurnedOver() => Turned;

    internal static string SeriesOf(string stem)
    {
        // (What a log written in turn is given at its end, a number, a day, or a word: `console_log.previous`, `app.old`,
        // `app.log.bak`, `app.log.1` (of which the stem keeps `.log`). One writer; they were two sources, Soro-Lab r63,
        // DESIGN.md §11.297.)
        string of = System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(stem,
            @"(?:[._\- ]?\d[\d\-_.T]*|[._\- ](?:previous|prev|old|bak|backup|orig))+$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase), @"^\d[\d\-_.T]*[._\- ]+(?=\p{L})", "");
        of = System.Text.RegularExpressions.Regex.Replace(of, @"(?<=.)\.(?:log|txt)$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return of.Length > 0 ? of : stem;
    }

    static Value OfFile(string file, string name, int up)
    {
        var of = t_placeOf ??= [];
        if (!ReferenceEquals(t_placeFile, file) && t_placeFile != file) { t_placeFile = file; of.Clear(); }
        if (!of.TryGetValue((name, up), out var v)) of[(name, up)] = v = Said(file, name, up);
        return v;

        // (Of a file unpacked from an archive, where it is in the archive, `case.zip/logs/Robot.log`; its stem, its series and
        // its ending, of what it holds: `app.1.log.gz` is a log of app. DESIGN.md §11.224.)
        static Value Said(string read, string name, int up) => Packed.Shown(read) is var file ? name switch
        {
            "stem" => new TextValue(Path.GetFileNameWithoutExtension(read)),
            // (The log a file is one of: its name without the day or the number a log written in turn has in it,
            // `setupapi.dev.20260911_102534.log` and `setupapi.dev.log` are setupapi.dev, `Robot0.log` is Robot,
            // `2026-12-01_Execution.log` is Execution. One writer, where stem() is as many as there are files. §11.156.)
            "series" => new TextValue(SeriesOf(Path.GetFileNameWithoutExtension(read))),
            // (A sheet of a workbook has no ending of its own: what it was set out as is no file a person knows.)
            // (Of a sheet or a table of a database, none: what it was written to is no file of its own. §11.317.)
            "ext" => new TextValue(Sheets.Is(Path.GetDirectoryName(file) ?? "") || Databases.Holds(read) ? "" : Path.GetExtension(read).TrimStart('.')),
            "path" => new TextValue(file),
            "folderPath" => new TextValue(Up(file, up)),
            "folder" => new TextValue(Up(file, up) is { Length: > 0 } folder ? Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar)) is { Length: > 0 } named ? named : folder : ""),
            // The day the name of the file says (2025-11-30_Orch1.log, 20251130.log), or else the name of a folder it is in.
            _ => DayOf(file) is { } day ? new DateValue(day) : EmptyValue.Instance,
        } : EmptyValue.Instance;

        static string Up(string path, int levels) { for (int i = 0; i < levels && path.Length > 0; i++) path = Path.GetDirectoryName(path) ?? ""; return path; }
    }

    static readonly System.Text.RegularExpressions.Regex DayInName = new(@"(?<![0-9])(\d{4})-?(\d{2})-?(\d{2})(?![0-9])");

    internal static DateOnly? DayOf(string file)
    {
        for (string? at = file; !string.IsNullOrEmpty(at); at = Path.GetDirectoryName(at))
        {
            var name = Path.GetFileName(at);
            if (string.IsNullOrEmpty(name)) break;
            foreach (System.Text.RegularExpressions.Match m in DayInName.Matches(name))
                if (DateOnly.TryParseExact($"{m.Groups[1].Value}-{m.Groups[2].Value}-{m.Groups[3].Value}", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day)) return day;
        }
        return null;
    }

    /// <summary>
    /// The names of the functions of a formula, for the fixes of a name that is not one (`sun(…)`: `sum`). The same as
    /// <see cref="Functions"/> says, without its words (a test holds them together). DESIGN.md §3.44.
    /// </summary>
    internal static readonly string[] FunctionNames =
    [
        "if", "round", "floor", "ceil", "abs", "workday", "workdays", "isWorkday", "mod", "sqrt", "pi", "exp", "ln", "log10", "text", "number", "int", "timespan", "date", "datetime", "len", "trim", "lower", "upper", "left", "right", "mid",
        "replace", "match", "matchAll", "matchCount", "find", "leftOf", "rightOf", "leftOfLast", "rightOfLast", "bracket", "rowOf", "above", "hex", "shape", "level", "exception", "exceptionType", "secret", "firstLine", "body", "file", "stem", "series", "ext", "path", "folder", "folderPath",
        "fileDate", "line", "lineCount", "source", "formula", "asof", "any", "all", "none", "first", "last", "largest", "smallest", "sum", "count", "avg", "min", "max", "median", "product", "countNumbers",
        "countDistinct", "list", "listDistinct", "stdev", "stdevp", "var", "varp", "only", "percentile", "cumsum", "prev", "next", "changed", "rank",
    ];

    internal const string Functions = "if, round, floor, ceil, abs, workday, workdays, isWorkday, mod, sqrt, pi, exp, ln, log10, text, number, int, timespan, date, datetime, len, trim, lower, upper, left, right, mid, replace, match, matchAll, matchCount, find, leftOf, rightOf, leftOfLast, rightOfLast, bracket, rowOf, above, hex, shape, level, exception, exceptionType, secret, firstLine, body, file, stem, series, ext, path, folder, folderPath, fileDate, line, lineCount, source, formula, asof, any, all, none (none(TABLE where …)), first and last (a row: first(TABLE where …).COLUMN, .at), largest, smallest (a row: largest(TABLE where …, COLUMN)), and the aggregates sum, count, avg, min, max, median, only, first(COLUMN), last(COLUMN), product, countNumbers, countDistinct, list, listDistinct, stdev, stdevp, var, varp, percentile, cumsum, prev, next, changed, rank";

    // `after ROW`, `before TIME` in `first(…)` and `last(…)`: whether the row asked of comes after (before) that row or
    // that time, by the time of its table (the column it is sorted by, or its first of times). Later, not at the same
    // time: the row itself is not after itself.
    // `rowOf(節)`: the row of another table that reads the same file, which the line this row is written on is in: the
    // last of its rows that begins at or before that line. Of a table of the lines of a section (`lines "^!!!"`), the
    // section each is in: `rowOf(節).題`, `rowOf(節).時刻`. So the lines inside the sections of a log are rows, counted
    // by what they say, with what their section is. (A section a row gave how many of its lines were errors, and the
    // first of them: seven sections that ended well held fifty-one, and four of a device that did not start were not
    // seen. Asked for three trials running. DESIGN.md §11.157.)
    Value RowAround(CallExpr c, Ctx ctx)
    {
        if (c.Args is not [PathExpr { Segs: [NameSeg named] }] || !_tables.TryGetValue(named.Name, out var of))
            return Err("SR216", "rowOf(TABLE): the row of another table that reads the same file, which the line of this row is in (rowOf(section).title)");
        var on = ctx;
        while (on != null && on.Table == null) on = on.Outer;
        if (on?.Table is not { } t) return Err("SR216", "rowOf(TABLE) is said of a row of a table that reads a file: under `table NAME from \"FILE.log\"`, col title = rowOf(section).title");
        if (!of.Built) return Unmade(of);
        // (Through the tables made of the one that reads the file: where the row is written.)
        if (RowPlace(t, on.Row) is not var (file, line)) return EmptyValue.NoRow;
        Note(of.Rows);
        Dictionary<string, (int[] Lines, int[] Rows)> begun;
        lock (_rowsBegun)
        {
            if (!_rowsBegun.TryGetValue(of, out begun!))
            {
                var by = new Dictionary<string, List<(int Line, int Row)>>(Workbook.PathComparer);
                for (int row = 0; row < of.RowCount; row++)
                {
                    if (RowPlace(of, row) is not var (theirs, at)) continue;
                    if (!by.TryGetValue(theirs, out var list)) by[theirs] = list = [];
                    list.Add((at, row));
                }
                begun = by.ToDictionary(f => f.Key, f => f.Value.OrderBy(x => x.Line).ToList() is var sorted ? (sorted.Select(x => x.Line).ToArray(), sorted.Select(x => x.Row).ToArray()) : default, Workbook.PathComparer);
                _rowsBegun[of] = begun;
            }
        }
        if (!begun.TryGetValue(file, out var rows)) return EmptyValue.NoRow;
        int k = Array.BinarySearch(rows.Lines, line);
        if (k < 0) k = ~k - 1;
        return k < 0 ? EmptyValue.NoRow : new RowValue(of.Name, rows.Rows[k]);
    }

    readonly Dictionary<TableData, Dictionary<string, (int[] Lines, int[] Rows)>> _rowsBegun = new();

    // `above("\{Update Device: ([^}]+)\}")`: of a row of a table of lines, what the nearest line above it in its file
    // that the pattern finds holds (its group; without one, all it finds). No further up than the section the line is
    // in, where a table of sections reads the file. The heading a line stands under: a line of `!!!` says what went
    // wrong, and a line some way above it of what (a device, a step, a target). A section is its lines' section
    // (rowOf); this is what they stand under inside it. DESIGN.md §11.159.
    Value LineAbove(CallExpr c, Ctx ctx)
    {
        const string usage = "above(\"PATTERN\"): what the nearest line above this row's line in its file that the pattern finds holds (above(\"\\{Update Device: ([^}]+)\\}\"))";
        if (c.Args.Count != 1) return Err("SR216", usage);
        var said = Eval(c.Args[0], ctx);
        if (said is ErrorValue) return said;
        if (said is not TextValue { S: var pattern }) return Err("SR216", usage);
        var on = ctx;
        while (on != null && on.Table == null) on = on.Outer;
        if (on?.Table is not { } t) return Err("SR216", "above(\"PATTERN\") is said of a row of a table that reads a file: " + usage);
        if (RowPlace(t, on.Row) is not var (file, line)) return EmptyValue.Instance;
        Regex rx;
        lock (_above)
        {
            if (!_above.TryGetValue(pattern, out rx!))
            {
                try { rx = new Regex(AnySpace.Pattern(pattern), RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromSeconds(1)); }
                catch (ArgumentException e) { return Err("SR303", $"'{pattern}' is not a pattern: {e.Message}"); }
                if (_above.Count >= 64) _above.Clear();
                _above[pattern] = rx;
            }
        }
        // (The section the line is in: of a table of sections that reads the file, the last that begins at or before it.)
        int bound = 0;
        foreach (var sections in Tables)
        {
            if (!sections.Decl.Sections.Contains("\tstart") || !sections.Built || ReferenceEquals(sections, t)) continue;
            if (!sections.Files.Contains(file, Workbook.PathComparer)) continue;
            Note(sections.Rows);
            if (Begun(sections).TryGetValue(file, out var rows))
            {
                int k = Array.BinarySearch(rows.Lines, line);
                if (k < 0) k = ~k - 1;
                if (k >= 0) bound = rows.Lines[k];
            }
            break;
        }
        // (Upward, some hundreds of lines at a time: what is looked for is mostly near. No more than a hundred thousand.)
        const int Step = 400, Most = 100_000;
        try
        {
            for (int end = line; end > bound && line - end < Most;)
            {
                int from = Math.Max(bound, end - Step);
                if (WholeLines.Read(file, from, end - from) is not { } got) return EmptyValue.Instance;
                for (int i = Math.Min(got.Length, end - from) - 1; i >= 0; i--)
                    if (rx.Match(got[i]) is { Success: true } m) return new TextValue((m.Groups.Count > 1 ? m.Groups[1].Value : m.Value).Trim());
                end = from;
            }
        }
        catch (RegexMatchTimeoutException) { return Err("SR303", $"the pattern '{pattern}' took too long"); }
        return EmptyValue.Instance;
    }

    readonly Dictionary<string, Regex> _above = new(StringComparer.Ordinal);

    Dictionary<string, (int[] Lines, int[] Rows)> Begun(TableData of)
    {
        lock (_rowsBegun)
        {
            if (_rowsBegun.TryGetValue(of, out var known)) return known;
            var by = new Dictionary<string, List<(int Line, int Row)>>(Workbook.PathComparer);
            for (int row = 0; row < of.RowCount; row++)
            {
                if (RowPlace(of, row) is not var (theirs, at)) continue;
                if (!by.TryGetValue(theirs, out var list)) by[theirs] = list = [];
                list.Add((at, row));
            }
            var begun = by.ToDictionary(f => f.Key, f => f.Value.OrderBy(x => x.Line).ToList() is var sorted ? (sorted.Select(x => x.Line).ToArray(), sorted.Select(x => x.Row).ToArray()) : default, Workbook.PathComparer);
            return _rowsBegun[of] = begun;
        }
    }

    // (That what is being made read the rows of a table, where it is said in the middle of a condition.)
    bool RowsNoted(TableData t) { Note(t.Rows); return true; }

    Value AfterOrBefore(CallExpr c, Ctx ctx)
    {
        var on = ctx;
        while (on != null && on.Table == null) on = on.Outer;
        if (on?.Table is not { } t) return Err("SR216", $"`{c.Name}` is said of the rows of a table: first(TABLE where … {c.Name} ROW)");
        // (`around`: one moment or several, read one way, MomentTimes. DESIGN.md §11.350.)
        if (c is { Name: "around", Args.Count: 2 or 3 }) return AroundMany(c, c.Args[0] is CallExpr { Name: ExprParser.Moments } several ? several.Args : [c.Args[0]], t, on, ctx);
        if (MomentOf(c, t, on.Outer ?? new Ctx(null, 0, null, ctx.Formula, null), out var atOnce) is not var (moment, within, back)) return atOnce!;
        // (A row whose time is a cell that failed is not a row with no time: when it was written is not known, and
        // the mistake is said, as of a row of a pair whose end failed. It was neither after nor before anything, and
        // `count(log where 内容 has "error" after 開始) = 0` held with the one line of an error on such a row. An empty
        // cell alone is a row with no time. The ways that find rows by their times leave these rows to be asked:
        // FailedOf. Code review of 2026-12-17, C; DESIGN.md §11.292.)
        var when = Read(t, on.Row, TimeOf(t)!);
        if (when is ErrorValue) return when;
        if (Moment(when) is not { } at) return NoMoment(when, t, on.Row, TimeOf(t)!);
        // (`around … within 100ms`: on either side of it, and at it.)
        if (c.Name == "around") return BoolValue.Of(at - moment <= within && moment - at <= back);
        // (Of the very time of a line it is after or before: by the lines of the file, LineAnchor.)
        bool later = at > moment || at == moment && c.Name == "after" && LineAnchor(c, t, on.Outer ?? new Ctx(null, 0, null, ctx.Formula, null)) is { } after && BesideLine(t, on.Row, after, true);
        bool earlier = at < moment || at == moment && c.Name == "before" && LineAnchor(c, t, on.Outer ?? new Ctx(null, 0, null, ctx.Formula, null)) is { } before && BesideLine(t, on.Row, before, false);
        return BoolValue.Of(c.Name == "after" ? later && (within == null || at <= moment + within) : earlier && (within == null || at >= moment - within));
    }

    // Of `after ROW` and `before ROW`, ROW one row of a table read from files (a line of a log; not a row of a pair or
    // of a pivot, which is a time from one moment to another): where it is written. Of the rows of its very time, those
    // of the same file are after it or before it by their lines, as the file has them; those of other files are neither,
    // the order they were written in not known (SR289 says how many). A file's lines are written in their order, and
    // its time is no finer than the log writes it: `before this within 1s` left out the line just before, written in
    // the same millisecond (`hresult = 0` and then the failure it was before), and the claim failed of 9 rows of 30.
    // The way round it, `around this.時刻 before 1s after 0s`, took the lines after it of that millisecond too, and
    // "just before" could not be said. Soro-Lab r99; r62, r64, r66 came on the same (DESIGN.md §11.300, §11.363).
    // `after this.時刻` is of a time: the rows written later than it. Null: no such row (a time, a pair's or a pivot's
    // row, a row of no file).
    LinePlace? LineAnchor(CallExpr c, TableData t, Ctx outer)
    {
        if (c is not { Name: "after" or "before", Args.Count: 1 or 2 }) return null;
        var than = Eval(c.Args[0], outer.Asked());
        if (than is TextValue { S: var place } && PlaceSaid().IsMatch(place) && LineAt(t, place, out _) is { } there) than = there;
        if (than is not RowValue row || Of(row) is not { } of || RowsOf(of).Spans) return null;
        return OfFile(of, row.Row) is { } found ? new LinePlace(found.File, found.Row, SegmentAt(found.File, found.Row)) : null;
    }

    /// <summary>A row of a table that reads files, as the table of the files has it: that table, the row there, and the segment of it the row is in.</summary>
    internal readonly record struct LinePlace(TableData File, int Row, int Segment);

    // The table of the files a row of a table is read from, and the row there, as RowPlace goes down to it. Null: a row of
    // no file (of the book, a pivot's, one a `full join` added).
    static (TableData File, int Row)? OfFile(TableData t, int row)
    {
        (t, row) = RowUnder(t, row);
        return t.Decl.SourceFile == null || t.Segments.Count == 0 || row < 0 || row >= t.RowCount ? null : (t, row);
    }

    // Whether a row of `t` written at the very time of a line is after it (before it): of the same file, by its line.
    // Rows of one table of files are in the order of their files and, in each, of their lines: of the same file when of
    // the same segment or one of the same name, and after it when further on. Of another table of files, by where each
    // is written (Workbook.Place: the file's name and the line).
    bool BesideLine(TableData t, int row, LinePlace line, bool after)
    {
        if (OfFile(t, row) is not { } found) return false;
        var (file, at) = found;
        if (ReferenceEquals(file, line.File))
        {
            int segment = SegmentAt(file, at);
            bool same = segment == line.Segment || PathComparer.Equals(file.Segments[segment].File, file.Segments[line.Segment].File);
            return same && (after ? at > line.Row : at < line.Row);
        }
        var (itsFile, _, itsLine) = Place(file, at);
        var (thatFile, _, thatLine) = Place(line.File, line.Row);
        return PathComparer.Equals(itsFile, thatFile) && (after ? itsLine > thatLine : itsLine < thatLine);
    }

    // The moments of `around A, B within 1s`, or of `around 落ち within 1s` (the rows of a table, each a moment),
    // `around 終わらない.開始` (a column of times of another table) and `around (ジョブ where 終了 is empty).開始` (of the
    // rows a condition keeps). Null: one moment of one time, which the ways that bound rows by a time take (MomentOf).
    // DESIGN.md §11.350.
    internal IReadOnlyList<Expr>? OfManyMoments(CallExpr c, TableData asked)
    {
        if (c is not { Name: "around", Args.Count: 2 or 3 }) return null;
        IReadOnlyList<Expr> said = c.Args[0] is CallExpr { Name: ExprParser.Moments } several ? several.Args : [c.Args[0]];
        return said.Count > 1 || said[0] is CallExpr { Name: ExprParser.RowsKept } || ManyMoments(said[0], asked) != null ? said : null;
    }

    // A moment of `around` that is the rows of a table: a table by its name (a subset of the very table asked of too:
    // its name there is the rows, as an aggregate's table), a column of times of one, `終わらない.開始`, or of the rows
    // of one a condition keeps, `(ジョブ where 終了 is empty).開始`.
    (TableData Rows, Column? Column, Expr? Kept)? ManyMoments(Expr e, TableData asked)
    {
        if (e is CallExpr { Name: ExprParser.RowsKept, Arg: PathExpr { Segs: [NameSeg { Name: var from }, ..] its }, Where: var kept })
            return !_tables.TryGetValue(from, out var those) ? null : its.Count == 1 ? (those, null, kept) : its[1] is NameSeg { Name: var ofIt } && those.Find(ofIt) is { } theirs ? (those, theirs, kept) : null;
        if (e is not PathExpr { Segs: [NameSeg { Name: var name }, ..] segs } || name == This || segs.Count > 2 || Valued(asked.Find(name))
            || _values.TryGetValue(name, out _) || !_tables.TryGetValue(name, out var rows)) return null;
        if (segs.Count == 1) return (rows, null, null);
        return segs[1] is NameSeg { Name: var of } && rows.Find(of) is { } column ? (rows, column, null) : null;
    }

    // The moments one part of `around` says, of the rows of `asked`: their times, in order (none: a moment that is
    // empty, a mark that found no row). Null, with what is wrong. One way for all that read them: a table's and a
    // pivot's `where` and a question (About), and the condition of a row, a subset's or an aggregate's (AroundMany).
    // The rows of a table are read once for all the rows that ask (TimesAsMoments); one moment where the formula
    // stands, the row that asks being `this`. DESIGN.md §11.350.
    long[]? MomentTimes(Expr part, TableData asked, Ctx outer, out Value? wrong)
    {
        wrong = null;
        string said = outer.Formula.Slice(part);
        if (ManyMoments(part, asked) is var (rows, column, kept))
        {
            var times = TimesAsMoments(rows, column, kept, outer.Formula);
            if (times.Wrong is { } none) { wrong = none; return null; }
            return times.Ticks;
        }
        if (part is CallExpr { Name: ExprParser.RowsKept, Arg: PathExpr { Segs: [NameSeg of, ..] itsOwn } })
        {
            wrong = Err("SR303", _tables.TryGetValue(of.Name, out var none) ? $"'{of.Name}' has no column '{(itsOwn[^1] as NameSeg)?.Name}' (columns: {ColumnNames(none)})" : $"'{of.Name}' is no table (tables: {TableNames()})");
            return null;
        }
        var than = Eval(part, outer.Asked());
        if (than is ErrorValue) { wrong = OfTheRowsAsked(than, part, asked, outer, "around"); return null; }
        if (than is EmptyValue) return [];
        // (`around "Robot0.log:37245"`: the row written there, by its place as `at` and an overview say it. DESIGN.md §11.170.)
        if (than is TextValue { S: var place } && PlaceSaid().IsMatch(place))
        {
            if (LineAt(asked, place, out var nowhere) is not { } there) { wrong = Err("SR310", nowhere!); return null; }
            than = there;
        }
        // (A row: its time, of a row of a pair when it began.)
        if (than is RowValue row && Of(row) is var of2)
        {
            if (GroupsOf(of2) is { } lasting) { wrong = OfSeveralTimes(said, of2, lasting); return null; }
            if (TimeOf(of2) is not { } time) { wrong = Err("SR303", $"'{said}' is a row of '{of2.Name}', which has no column of times to look about"); return null; }
            than = Read(of2, row.Row, time);
            if (than is ErrorValue) { wrong = than; return null; }
            if (than is EmptyValue) return [];
        }
        if (Moment(than) is { } at) return [at.Ticks];
        wrong = Err("SR303", $"`{said}` is no time: a moment of `around` is a time as a formula writes it (2026-11-12 14:53:22), a row, the rows of a table (crashes), a column of times of one (unended.began), of the rows a condition keeps ((jobs where ended is empty).began)"
            + NoPlace(asked, than));
        return null;
    }

    // A column of the rows asked of, written by its name alone where `after`, `before`, `at`, `during` and `around` take
    // what they are told by (`count(T where after 開始)`, 開始 a column of T): that is read where the formula stands, one
    // row or time for all the rows asked of, and the name is none there. It was "unknown name '開始' (values: …)", the
    // values of the book listed, of a name the table has. DESIGN.md §11.445.
    Value OfTheRowsAsked(Value wrong, Expr said, TableData? asked, Ctx outer, string word)
    {
        if (wrong is not ErrorValue { Code: "SR201" } || asked == null || said is not PathExpr { Segs: [NameSeg { Name: var name }, ..] } || name == This
            || asked.Find(name) == null || _values.ContainsKey(name)) return wrong;
        // (A column of the row that asks too, a table over its own rows: that it is `this.COLUMN` is what was said. UnknownName.)
        if (outer.Table?.Find(name) != null) return wrong;
        return Err("SR201", $"'{name}' is a column of '{asked.Name}', the rows asked of: `{word}` takes one row or time for all of them, read where the formula stands (a time, a value or a mark of the book; within an aggregate, the row that asks: this.{name}). "
            + $"Each row against its own '{name}' is a comparison of its columns (of two times, `TIME > {outer.Formula.Slice(said)}`)");
    }

    // A row of a pivot said as one moment (`around ROW within W`, `at ROW`): it stands for the time from the first of
    // its rows to the last (Held), as `after`, `before` and `during` it take it, and which moment of that is meant is
    // not said. It was the row's cell in the first column of the pivot that holds times, whichever that was: `col 最後 =
    // max(時刻)` written above `col 最初 = min(時刻)` or below it, another answer with nothing said. As of all the rows
    // of a pivot (TimesAsMoments). DESIGN.md §11.445.
    // (A row of a table that takes its rows from a pivot is that row of the pivot: GroupsOf.)
    static ErrorValue OfSeveralTimes(string said, TableData of, TableData pivot) =>
        Err("SR303", $"'{said}' is a row of {(ReferenceEquals(of, pivot) ? $"the pivot '{pivot.Name}'" : $"'{of.Name}', whose rows are those of the pivot '{pivot.Name}'")}, which stands for the time from the first of its rows to the last: which moment of it is said by a column of its times, {said}.COLUMN (`col began = min(TIME)` under the pivot); the rows written from its first to its last are `during {said}`");

    // Whether the row asked of is about one of several moments: as `around X` of each, the rows of a table found once
    // for all the rows that ask (by where the row's time falls among their times).
    Value AroundMany(CallExpr c, IReadOnlyList<Expr> said, TableData t, Ctx on, Ctx ctx)
    {
        var outer = on.Outer ?? new Ctx(null, 0, null, ctx.Formula, null);
        if (TimeOf(t) is not { } time) return Err("SR216", $"'{t.Name}' has no column of times to tell `around` by: write the condition of its rows (first({t.Name} where … and COLUMN > …))");
        if (WindowOf(c, outer.Asked(), out var wrongWindow) is not var (within, back)) return wrongWindow!;
        var when = Read(t, on.Row, time);
        if (when is ErrorValue) return when;
        if (Moment(when) is not { } at) return NoMoment(when, t, on.Row, time);
        foreach (var part in said)
        {
            if (MomentTimes(part, t, outer, out var wrong) is not { } ticks) return wrong!;
            // (A moment no further than `within` before the row's time, or `back` after it.)
            int i = Array.BinarySearch(ticks, at.Ticks - within.Ticks);
            if (i < 0) i = ~i;
            if (i < ticks.Length && ticks[i] <= at.Ticks + back.Ticks) return BoolValue.True;
        }
        return BoolValue.False;
    }

    // The times of the rows of a table as moments, in order: of its column of times, or of the column named, of the
    // rows a condition keeps. Kept as a part of the calculation, what it read noted to each that asks (as the starts of
    // a pair, Starts).
    sealed record MomentTicks(long[] Ticks, ErrorValue? Wrong);
    readonly Dictionary<(TableData, Column?, Expr?), Calc> _momentTimes = [];

    MomentTicks TimesAsMoments(TableData rows, Column? column, Expr? kept, Formula f)
    {
        Calc? known;
        lock (_momentTimes) _momentTimes.TryGetValue((rows, column, kept), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                if (column == null && GroupsOf(rows) is { } lasting)
                    return new MomentTicks([], Err("SR303", $"the rows of {(ReferenceEquals(rows, lasting) ? $"the pivot '{rows.Name}'" : $"'{rows.Name}', those of the pivot '{lasting.Name}',")} stand for times from one to another: as moments, a column of its times, {rows.Name}.COLUMN"));
                if ((column ?? TimeOf(rows)) is not { } time) return new MomentTicks([], Err("SR303", $"'{rows.Name}' has no column of times to be moments of"));
                Note(rows.Rows);
                // (The column read whole, noted: its cells are read without a word. EditsOfEachKindTests.)
                Note(rows, time);
                AllCellsOf(rows, time);
                var ticks = new List<long>();
                foreach (int r in Listed(rows))
                {
                    Alive();
                    if (kept != null)
                    {
                        var holds = Chooses(Eval(kept, RowCtx(rows, r, f, null)));
                        if (holds is ErrorValue failed) return new MomentTicks([], Err(failed.Code, $"`where {f.Slice(kept)}` of the moments cannot be told for the row {Quote(RowLabel(rows, r))} of '{rows.Name}': {failed.Message}"));
                        // (Neither true nor false, of a row: what it says of the row is not known. It was left out with nothing
                        // said. Code review of 2026-12-21, 8.)
                        if (holds is not BoolValue)
                            return new MomentTicks([], Err("SR303", $"`where {f.Slice(kept)}` of the moments is {Kind(holds)} for the row {Quote(RowLabel(rows, r))} of '{rows.Name}': a condition is true or false"));
                        if (holds is not BoolValue { B: true }) continue;
                    }
                    // (A row whose time is a cell that failed is no row with no time: when it was written is not known,
                    // and which rows are about it neither. Said, as of a row asked of whose own time failed
                    // (AfterOrBefore, DESIGN.md §11.292); it was passed over with nothing said. An empty cell: no moment.)
                    var cell = GetCell(rows, r, time);
                    if (cell is ErrorValue untold)
                        return new MomentTicks([], Err(untold.Code, $"the time of the row {Quote(RowLabel(rows, r))} of '{rows.Name}', a moment of `around`, cannot be told: {untold.Message}"));
                    if (Moment(cell) is { } at) ticks.Add(at.Ticks);
                    // (A cell that is no time, a text or a number: no moment it was, and the column is no column of times.
                    // `around 落ち.内容 within 1s` was no row about any, a count of 0 and a check of it that held, with nothing
                    // said, where one moment of it is refused. Code review of 2026-12-21, 8.)
                    else if (cell is not EmptyValue)
                        return new MomentTicks([], Err("SR303", $"'{time.Name}' of '{rows.Name}' holds {Kind(cell)} at the row {Quote(RowLabel(rows, r))}, no time: the moments of `around` are times (a column of times, {rows.Name}.COLUMN)"));
                }
                ticks.Sort();
                return new MomentTicks([.. ticks], null);
            });
            lock (_momentTimes) _momentTimes[(rows, column, kept)] = known;
        }
        else Recall(known);
        return (MomentTicks)known.Made!;
    }

    // How far from a moment `around` looks: `within W` on either side, or `before A after B`. (Within, Back): no later
    // than Within after it, no earlier than Back before it, as MomentOf says them.
    (TimeSpan Within, TimeSpan Back)? WindowOf(CallExpr c, Ctx outer, out Value? wrong)
    {
        wrong = null;
        const string how = "how far is a length of time: `within 30s`, or `before 10s after 3min` (either alone)";
        // (One length, of the one that is no length: said by what it is, a name that is none among them.)
        Value? bad = null;
        TimeSpan? Length(Expr e)
        {
            var v = Eval(e, outer);
            if (v is SpanValue { S: var s } && s >= TimeSpan.Zero) return s;
            string said = outer.Formula.Slice(e);
            bad = v is ErrorValue failed ? Err(failed.Code, $"{failed.Message}: {how}")
                : Err("SR303", $"'{said}' is {(v is SpanValue ? "a length before nothing" : Kind(v))}, and {(c.Name == "around" ? how : $"`within` takes a length of time (`{c.Name} … within 2min`)")}");
            return null;
        }
        (TimeSpan, TimeSpan)? found = c.Args.Count == 3
            ? Length(c.Args[1]) is { } before && Length(c.Args[2]) is { } after ? (after, before) : null
            : Length(c.Args[1]) is { } span ? (span, span) : null;
        wrong = bad;
        return found;
    }

    // What `after X`, `before X` and `around X within W` say of the rows of a table, read where the formula stands
    // (`outer`): the moment, and how far from it (`within 2min`: no further than that). Null: none (`atOnce` false: X
    // is empty, a mark not found), or what is wrong, the same whatever row of the table is asked: the table has no
    // times, X is neither a time nor a row with one nor a place a row is written at, W is no length of time.
    (DateTime Moment, TimeSpan? Within, TimeSpan? Back)? MomentOf(CallExpr c, TableData t, Ctx outer, out Value? atOnce, Expr? asked = null)
    {
        atOnce = null;
        if (TimeOf(t) == null) { atOnce = Err("SR216", $"'{t.Name}' has no column of times to tell `{c.Name}` by: write the condition of its rows (first({t.Name} where … and COLUMN > …))"); return null; }
        // (One moment of `around`, as the ways that bound the rows by a time take it: read as every moment of it is,
        // MomentTimes. DESIGN.md §11.350.)
        if (c.Name == "around")
        {
            if (MomentTimes(asked ?? c.Args[0], t, outer, out var notOne) is not { } ticks) { atOnce = notOne; return null; }
            if (ticks.Length == 0) { atOnce = BoolValue.False; return null; }
            if (WindowOf(c, outer.Asked(), out atOnce) is not var (inside, behind)) return null;
            return (new DateTime(ticks[0]), inside, behind);
        }
        // (What it is after: not a column of the rows asked of, but of where the formula stands: a value or a mark of
        // the book by its name, the row that asks by `this`.)
        outer = outer.Asked();
        var than = Eval(asked ??= c.Args[0], outer);
        if (than is ErrorValue) { atOnce = OfTheRowsAsked(than, asked, t, outer, c.Name); return null; }
        if (than is EmptyValue) { atOnce = BoolValue.False; return null; }
        // (`after "Robot0.log:37245"`, or the place of the row that asks (`after at`, `at` no column): the row written
        // there, by its place as `at` and an overview say it. DESIGN.md §11.170.)
        if (than is TextValue { S: var place } && PlaceSaid().IsMatch(place))
        {
            if (LineAt(t, place, out var wrong) is not { } there) { atOnce = Err("SR310", wrong!); return null; }
            than = there;
        }
        DateTime? moment;
        // (A row of a pair or of a pivot stands for a time, from its beginning to its end, as `during` and `at` take it
        // (Held): `after` it is after it ended, `before` it before it began, and the three share out the times with
        // nothing twice. `after` a row of a pair was after it began, the lines `during` it among them: who marked where
        // a service began to stop and claimed that nothing was written after, counted the rest of its stopping, twice
        // (Soro-Lab r47, r52). After when it began is said by the column: `after ジョブ.開始`. A row that did not end
        // lasts until the next of its pair begins; with none after it, nothing is after it. DESIGN.md §11.275.)
        if (than is RowValue row && Of(row) is var of)
        {
            if (c.Name != "around" && RowsOf(of).Spans)
            {
                if (Held(of, row.Row, out var none) is not var (began, over)) { atOnce = none ?? BoolValue.False; return null; }
                // (`after` a row that has not ended, and no next of its pair began: there is no after, and every row
                // was not after it, a count of 0 and a check that held whatever the log said. The last row of `end 終了 =
                // next` is always so: `count(ログ where スキャン失敗 after last(起動))` was 0, of the six written since it began
                // (Soro-Lab r74). What was written since it began is `during` it.)
                if (c.Name == "after" && over == long.MaxValue)
                {
                    var said = outer.Formula.Slice(asked);
                    atOnce = Err("SR303", $"'{said}' has not ended (no next of its pair began after it): nothing is after it. What was written from when it began on is `during {said}`");
                    return null;
                }
                // (`after` a moment is later than it: from when the row is over on, that moment among them.)
                moment = new DateTime(c.Name == "after" ? over - 1 : began);
            }
            else
            {
                var theirs = TimeOf(of) is { } time ? Read(of, row.Row, time) : null;
                if (theirs is ErrorValue) { atOnce = theirs; return null; }
                moment = theirs == null ? null : Moment(theirs);
            }
        }
        else moment = Moment(than);
        if (moment == null) { atOnce = Err("SR303", $"`{c.Name}` takes a row of a table with times, or a time, but '{outer.Formula.Slice(asked)}' is {Kind(than)}{NoPlace(t, than)}"); return null; }
        if (c.Args.Count == 1) return (moment.Value, null, null);
        // (`around X before A after B`: from so long before it to so long after it, both ends of it.)
        if (WindowOf(c, outer, out atOnce) is not var (within, back)) return null;
        return (moment.Value, within, back);
    }

    // The rows of a table a condition keeps that says `after X` or `before X` (with `within`, or both) beside what else
    // it says: found among the rows in the order of their times, put so once for the condition, by where the moment
    // falls among them, not by asking every row. Said in a column, each row of the table went through the table
    // (`first(t where … after 時刻)` over 4,000 rows took five seconds, `count(全体 before 開始)` of a pivot's rows a
    // log each). The rows in the table's order, as the condition asked of each would keep them. DESIGN.md §11.174.
    // Null: not told so, and each row is asked, which says what there is to say: the rest of the condition reads the row
    // that asks, the table is a pivot. (A moment that is no moment was said before this is asked: WrongMoment.)
    // `thenAsked`: what else the condition says may hold the rows against the row that asks, in whatever way (`一行目
    // starts 本文 around timestamp within 1s`: the rows of the second about a time whose first line begins as a text of
    // the row asking). The rows of the time are found as ever, and each of them is asked the rest: the rows of a second,
    // not of the table, for each row that asks. Tried last, after the ways that find rows by what a column equals or is
    // over; null too when the time bounds nothing (`after 開始` alone: nearly every row would be asked). (276 rows of one
    // log each asked 33,690 of another: the book went from half a second to fifteen. Soro-Lab F0014.)
    // `failedOn`: the rows of the time on which what is asked of each (`thenAsked`) fails, none of it false: not
    // kept, and for FailedBefore to ask, as the rows a part that reads only the rows fails on are.
    IReadOnlyList<int>? KeptInTime(Expr where, Ctx ctx, TableData t) => KeptInTime(where, ctx, t, false, out _);

    IReadOnlyList<int>? KeptInTime(Expr where, Ctx ctx, TableData t, bool thenAsked, out List<int>? failedOn)
    {
        failedOn = null;
        if (t.Groups != null || t.Key == null) return null;
        // (What the condition says with `and`: of a moment, and the rest.)
        List<CallExpr>? moments = null;
        List<Expr>? rest = null;
        void Parts(Expr e)
        {
            if (e is BinaryExpr { Op: "and" } both) { Parts(both.Left); Parts(both.Right); }
            // (Of several moments, `around 落ち within 1s`: no bounds of one time, and asked of each row, AroundMany.)
            else if (e is CallExpr { Name: "after" or "before", IsAggregate: false, Args.Count: 1 or 2 } || e is CallExpr { Name: "around", IsAggregate: false, Args.Count: 2 or 3 } around && OfManyMoments(around, t) == null) (moments ??= []).Add((CallExpr)e);
            else if (e is CallExpr { Name: "during", IsAggregate: false } lasting && lasting.Args.Count is 1 or 2) (moments ??= []).Add(lasting);
            else (rest ??= []).Add(e);
        }
        Parts(where);
        if (moments == null || TimeOf(t) is not { } time) return null;
        List<Expr>? asked = null;
        if (rest != null)
        {
            foreach (var e in rest) if (!OfItsRows(t, e, ctx)) { if (!thenAsked) return null; (asked ??= []).Add(e); }
            if (asked != null) rest = rest.Count == asked.Count ? null : [.. rest.Except(asked)];
        }
        // (All of it of the rows themselves: told the plain way already, or not to be told so.)
        if (thenAsked && asked == null) return null;

        Calc? known;
        var chosen = Chosen(where, rest);
        lock (_keptInTime) _keptInTime.TryGetValue((where, t, chosen), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                var kept = new List<(long Ticks, int Row)>(t.RowCount);
                // (The rows the rest cannot be said of, where something more is asked of the rows found, which may
                // fail there: by their times as well. See RestOn.)
                List<(long Ticks, int Row)>? unsaid = null;
                bool failed = false;
                for (int r = 0; r < t.RowCount; r++)
                {
                    Alive();
                    // (Neither true nor false nor a failure on a row: told as each row asked would tell it.)
                    if (RestOn(rest, ctx.Inner(t, r), ref failed, out bool cannot) is not { } holds) return null;
                    if (!holds && !cannot) continue;
                    // (A time that failed: not among them, and its row is asked the whole condition. FailedOf.)
                    var when = Read(t, r, time);
                    if (when is ErrorValue) failed = true;
                    // (A time of another kind than a time: each row says so, asked as it would be. NoMoment.)
                    else if (Moment(when) is not { } at) { if (when is not EmptyValue) return null; continue; }
                    else if (holds) kept.Add((at.Ticks, r));
                    else if (asked != null) (unsaid ??= []).Add((at.Ticks, r));
                }
                if (failed) SomeFailed(where, t);
                // (In the order of the times; of one time, in the table's. A log read in the order of its times stays as it is.)
                bool inOrder = true;
                for (int i = 1; i < kept.Count && inOrder; i++) inOrder = kept[i].Ticks >= kept[i - 1].Ticks;
                if (!inOrder) kept.Sort();
                unsaid?.Sort();
                return new RowsInTime([.. kept.Select(k => k.Ticks)], [.. kept.Select(k => k.Row)], inOrder,
                    unsaid == null ? null : [.. unsaid.Select(k => k.Ticks)], unsaid == null ? null : [.. unsaid.Select(k => k.Row)]);
            });
            lock (_keptInTime) _keptInTime[(where, t, chosen)] = known;
        }
        else Recall(known);
        if (known.Made is not RowsInTime rows) return null;

        // Where the moments fall: from the first row kept to the one before `to`. (As bounds on the times, to be
        // put to the rows kept and to those the rest cannot be said of alike: `Low`, from the first not before it,
        // or `After` it; `High`, to the last not after it, or `Before` it.)
        var bounds = new List<(char Side, long Ticks)>();
        // (`after ROW`, `before ROW` of a line: the bound, and the line (LineAnchor), found where rows of its very time
        // are among those kept. Those of its file are after it or before it by their lines.)
        // (`during ROW to next` of a line, LineToNext: from it, itself among them, so all of its time but the lines above
        // it: bound as `after` it is, `From`. Its lines are known.)
        List<(int Bound, CallExpr? Said, LinePlace? Line, bool From)>? lines = null;
        var outer = ctx;
        foreach (var said in moments)
        {
            // (`during ROW`: from when the row of the pair began to when it ended, or to the next.)
            if (said.Name == "during")
            {
                if (Lasting(said, outer, out var atOnce, out var ties, t) is not var (began, over)) { if (atOnce is ErrorValue) return null; return []; }
                if (ties.From != null) (lines ??= []).Add((bounds.Count, null, ties.From, true));
                bounds.Add((ties.From != null ? 'A' : 'L', began.Ticks));
                if (over is { } end)
                {
                    if (ties.To != null) (lines ??= []).Add((bounds.Count, null, ties.To, false));
                    bounds.Add(('B', end.Ticks));
                }
                continue;
            }
            // (A moment that is none is said of the aggregate before its rows are looked for: WrongMoment.)
            if (MomentOf(said, t, outer, out var none) is not var (at, span, backSpan)) { if (none is ErrorValue) return null; return []; }
            long within = span?.Ticks ?? -1;
            // (After: later than it, and no later than so long after it. Before: earlier, and no earlier than so long before.)
            if (said.Name == "around")
            {
                if (backSpan is { Ticks: var back } && at.Ticks >= long.MinValue + back) bounds.Add(('L', at.Ticks - back));
                if (at.Ticks <= long.MaxValue - within) bounds.Add(('H', at.Ticks + within));
            }
            else if (said.Name == "after")
            {
                (lines ??= []).Add((bounds.Count, said, null, false));
                bounds.Add(('A', at.Ticks));
                if (within >= 0 && at.Ticks <= long.MaxValue - within) bounds.Add(('H', at.Ticks + within));
            }
            else
            {
                (lines ??= []).Add((bounds.Count, said, null, false));
                bounds.Add(('B', at.Ticks));
                if (within >= 0 && at.Ticks >= long.MinValue + within) bounds.Add(('L', at.Ticks - within));
            }
        }
        // (Which of them is of a line with rows of its very time among those kept, or those the rest cannot be said of.)
        if (lines != null)
            for (int k = lines.Count - 1; k >= 0; k--)
            {
                long at = bounds[lines[k].Bound].Ticks;
                bool tied = Upto(rows.Ticks, at) < Past(rows.Ticks, at) || asked != null && rows.UnsaidTicks is { } untold && Upto(untold, at) < Past(untold, at);
                if (tied && (lines[k].Line ?? LineAnchor(lines[k].Said!, t, outer)) is { } line) lines[k] = lines[k] with { Line = line };
                else lines.RemoveAt(k);
            }
        if (lines is { Count: 0 }) lines = null;
        // (`relaxed`: with the rows of the very time of a line, to be told by their lines, Edges.)
        (int From, int To) Between(long[] ticks, bool relaxed = false)
        {
            int low = 0, high = ticks.Length;
            for (int b = 0; b < bounds.Count; b++)
            {
                var (side, at) = bounds[b];
                if (relaxed && lines!.Exists(l => l.Bound == b)) side = side == 'A' ? 'L' : 'H';
                switch (side)
                {
                    case 'L': low = Math.Max(low, Upto(ticks, at)); break;
                    case 'A': low = Math.Max(low, Past(ticks, at)); break;
                    case 'H': high = Math.Min(high, Past(ticks, at)); break;
                    default: high = Math.Min(high, Upto(ticks, at)); break;
                }
            }
            return (low, Math.Max(low, high));
        }
        // (Of the rows from `wide` to `narrow` and from `narrow` to `wide` at either end, those of the very time of a line
        // that are after it or before it by their lines.)
        bool ByTheLines(long tick, int row)
        {
            foreach (var (bound, _, line, from) in lines!)
            {
                var (side, at) = bounds[bound];
                if (side == 'A' ? tick < at : tick > at) return false;
                if (tick == at && (from ? BesideLine(t, row, line!.Value, false) : !BesideLine(t, row, line!.Value, side == 'A'))) return false;
            }
            return true;
        }
        (int[] Before, int[] After) Edges(long[] ticks, int[] of, (int From, int To) narrow, (int From, int To) wide)
        {
            List<int>? before = null, after = null;
            for (int i = wide.From; i < Math.Min(narrow.From, wide.To); i++) if (ByTheLines(ticks[i], of[i])) (before ??= []).Add(of[i]);
            for (int i = Math.Max(narrow.To, wide.From); i < wide.To; i++) if (ByTheLines(ticks[i], of[i])) (after ??= []).Add(of[i]);
            return (before?.ToArray() ?? [], after?.ToArray() ?? []);
        }
        var (from, to) = Between(rows.Ticks);
        var (lo, hi) = lines == null ? ([], []) : Edges(rows.Ticks, rows.Rows, (from, to), Between(rows.Ticks, relaxed: true));
        // (The rows of the time the rest cannot be said of: what is asked of the rows found may fail on them, and
        // then the condition does. Asked whole, as the rows it fails on. See RestOn.)
        if (asked != null && rows.UnsaidTicks is { } unsaidAt)
        {
            var (first, past) = Between(unsaidAt);
            if (past - first > Math.Max(rows.Rows.Length / 4, 64)) return null;
            if (lines != null)
            {
                var (before, after) = Edges(unsaidAt, rows.UnsaidRows!, (first, past), Between(unsaidAt, relaxed: true));
                foreach (int r in before.Concat(after)) (failedOn ??= []).Add(r);
            }
            for (int i = first; i < past; i++) (failedOn ??= []).Add(rows.UnsaidRows![i]);
        }
        if (from >= to && lo.Length == 0 && hi.Length == 0) return [];
        IReadOnlyList<int> found = lo.Length == 0 && hi.Length == 0 ? new ArraySegment<int>(rows.Rows, from, to - from)
            : new Edged(lo, new ArraySegment<int>(rows.Rows, from, to - from), hi);
        if (asked != null)
        {
            // (Bounded by the time on neither side, or on one alone with most of the rows left: each row is asked anyway.)
            if (to - from > Math.Max(rows.Rows.Length / 4, 64)) { failedOn = null; return null; }
            var some = new List<int>();
            foreach (int r in found)
            {
                Alive();
                bool wrong = false;
                if (RestOn(asked, ctx.Inner(t, r), ref wrong) is not { } holds) { failedOn = null; return null; }
                if (holds) some.Add(r);
                else if (wrong) (failedOn ??= []).Add(r);
            }
            if (!rows.InOrder) some.Sort();
            return some;
        }
        if (found is ArraySegment<int> segment) return rows.InOrder ? segment : new RowsApart(segment);
        return rows.InOrder ? found : new RowsApart(new ArraySegment<int>([.. found]));
    }

    // Rows found by their times with the rows of the very time of a line at either end that are after it or before it by
    // their lines (KeptInTime): in the order of their times, which is the table's where the table is in that order. A
    // few at the ends, and the run between them not copied (a column `first(T where … after this)` asks of every row).
    sealed class Edged(int[] before, ArraySegment<int> run, int[] after) : IReadOnlyList<int>
    {
        public int Count => before.Length + run.Count + after.Length;
        public int this[int index] => index < before.Length ? before[index]
            : index - before.Length < run.Count ? run[index - before.Length] : after[index - before.Length - run.Count];
        public IEnumerator<int> GetEnumerator()
        {
            foreach (int r in before) yield return r;
            foreach (int r in run) yield return r;
            foreach (int r in after) yield return r;
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // Rows found by their times, of a table whose rows stand in another order: how many they are is known as they are
    // found (`count(t after 時刻)` asks no more); which they are, in the table's order, is told when it is asked.
    sealed class RowsApart(ArraySegment<int> found) : IReadOnlyList<int>
    {
        int[]? _inOrder;
        int[] InOrder
        {
            get
            {
                if (_inOrder == null) { var rows = found.ToArray(); Array.Sort(rows); _inOrder = rows; }
                return _inOrder;
            }
        }
        public int Count => found.Count;
        /// <summary>As they were found: in the order of what they were found by.</summary>
        public ArraySegment<int> Found => found;
        public int this[int index] => InOrder[index];
        /// <summary>The first of them in the table's order, and the last (there is one).</summary>
        public int First => Spans.Over(found).Least;
        public int Last => Spans.Over(found).Most;
        public IEnumerator<int> GetEnumerator() => ((IEnumerable<int>)InOrder).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // The least and the most row of a run of an index's rows (rows in the order of their times, or of a group). A short
    // run is gone over; of a long one, a tree over the whole array answers in the log of its length. `first(t after 時刻)`
    // over a table not in time order went over all the rows after, for every row that asked: rows × rows (2nd code
    // review, M11; DESIGN.md §11.210). The tree is made the first time a long run of an array is asked (two numbers for
    // each row), and kept as long as the index is: the arrays of an index do not change.
    sealed class Spans
    {
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<int[], Spans> Made = new();
        readonly int _n;
        readonly int[] _least, _most;

        Spans(int[] rows)
        {
            _n = rows.Length;
            (_least, _most) = (new int[2 * _n], new int[2 * _n]);
            for (int i = 0; i < _n; i++) _least[_n + i] = _most[_n + i] = rows[i];
            for (int i = _n - 1; i > 0; i--)
                (_least[i], _most[i]) = (Math.Min(_least[2 * i], _least[2 * i + 1]), Math.Max(_most[2 * i], _most[2 * i + 1]));
        }

        public static (int Least, int Most) Over(ArraySegment<int> run)
        {
            if (run.Count <= 64)
            {
                int least = int.MaxValue, most = int.MinValue;
                foreach (int r in run) (least, most) = (Math.Min(least, r), Math.Max(most, r));
                return (least, most);
            }
            return Made.GetValue(run.Array!, rows => new Spans(rows)).Of(run.Offset, run.Offset + run.Count);
        }

        (int, int) Of(int from, int to)
        {
            int least = int.MaxValue, most = int.MinValue;
            for (int l = from + _n, r = to + _n; l < r; l >>= 1, r >>= 1)
            {
                if ((l & 1) == 1) { (least, most) = (Math.Min(least, _least[l]), Math.Max(most, _most[l])); l++; }
                if ((r & 1) == 1) { r--; (least, most) = (Math.Min(least, _least[r]), Math.Max(most, _most[r])); }
            }
            return (least, most);
        }
    }

    // Whether what the condition says there is the same for every row asked of: of the row that asks (`this.開始`, or
    // a row further out by its table's name, `稼働.開始`) or a value of the book, not of the rows asked of (nor their
    // table itself). Read by Asked, as on one of those rows with none of them read. (Found by Find, which notes that the
    // rows have no column of the name: a column of it added to them later makes it theirs, and the incremental book
    // must ask again. 2nd code review, I.)
    bool OfAsker(TableData t, Expr e) => e switch
    {
        PathExpr { Segs: [NameSeg { Name: This }, NameSeg, ..] } p => p.Segs.All(s => s is NameSeg),
        PathExpr { Segs: [NameSeg head, ..] } p => head.Name != "at" && head.Name != t.Name && p.Segs.All(s => s is NameSeg) && t.Find(head.Name) == null
            && !t.Columns.Any(c => c.Alias == head.Name) && !HasPart(t, head.Name),
        MemberExpr m => OfAsker(t, m.Of),
        // (`price > this.price - 10`: worked out of such a thing and what is written, the same for every row too.)
        UnaryExpr { Op: "-" } u => OfAsker(t, u.Operand),
        BinaryExpr { Op: "+" or "-" or "*" or "/" } b => (OfAsker(t, b.Left) || Written(b.Left)) && (OfAsker(t, b.Right) || Written(b.Right)) && (OfAsker(t, b.Left) || OfAsker(t, b.Right)),
        _ => false,
    };

    static bool Written(Expr e) => e is NumberLit or TextLit or DateLit or DateTimeLit or SpanLit or MonthLit or BoolLit;

    // The column of the rows asked of that a part of a condition names alone (`price` of `price > this.least`): what
    // the rows may be found by. Null: something else, or a value of the book.
    Column? OwnColumn(TableData t, Expr e) => e is PathExpr { Segs: [NameSeg name] } && !_values.Has(name.Name) ? t.Lookup(name.Name) : null;

    // The rows of a table a condition keeps that says a column of theirs equals something of the row that asks
    // (`count(t.id where gid = mine)` in a column of another table, `mine` a column there), beside what else it says of
    // the rows themselves: looked up in the index of the column, as `by` looks its rows up, not asked of every row for
    // every row that asks (the rows of the one table times those of the other). DESIGN.md §11.174.
    // Null: not told so, and each row is asked: no such part, the rest reads the row that asks, what is held against
    // the column failed or is of a kind its cells are not (which each row says). (A cell of the column that
    // failed is not among the rows found, and its row is asked the whole condition after: FailedBefore.)
    IReadOnlyList<int>? KeptByMatch(Expr where, Ctx ctx, TableData t)
    {
        if (t.Groups != null) return null;
        Column? column = null;
        Expr? asked = null;
        List<Expr>? rest = null;
        Column? OfRows(Expr e) => OwnColumn(t, e);
        void Parts(Expr e)
        {
            if (e is BinaryExpr { Op: "and" } both) { Parts(both.Left); Parts(both.Right); }
            else if (column == null && e is BinaryExpr { Op: "=" } same && OfRows(same.Left) is { } left && OfAsker(t, same.Right)) (column, asked) = (left, same.Right);
            else if (column == null && e is BinaryExpr { Op: "=" } other && OfRows(other.Right) is { } right && OfAsker(t, other.Left)) (column, asked) = (right, other.Left);
            else (rest ??= []).Add(e);
        }
        Parts(where);
        if (column == null) return null;
        if (rest != null) foreach (var e in rest) if (!OfItsRows(t, e, ctx)) return null;

        // (Read as each row would read it, on a row of the table with none of them read (OfAsker): `this.` is the row that
        // asks from there. No step of it is told to one who asks how the cell came about.)
        var here = Eval(asked!, ctx.Inner(t, -1));
        // (What holds nothing equals the cells that hold nothing, as `=` has it: `jobId = this.jobId` on a row with no
        // jobId. It was asked of every row, for every such row: a log of which most lines name no job. §11.264.)
        if (here is ErrorValue || CodeAsText(asked!, here, ctx)) return null;
        Note(t.Rows);
        // (A cell of the column that failed: its row is not among them, and is asked the whole condition. FailedBefore.)
        if (Matching(t, column, here, asEqual: true) is not ({ } rows, _, var failed)) return null;
        if (failed) SomeFailed(where, t);
        if (rest == null || rows.Count == 0) return rows;

        // What the rest keeps of the rows, asked of each once for the condition.
        if (RestHolds(where, t, rest, ctx) is not { } kept) return null;
        // (Once for the rows found, not for every row that asks and finds the same ones: the rows of one value of the
        // column, with what the rest keeps of them, are the same whoever asks. `count(where tag = this.tag and msg has
        // "done")` over a log two thirds of whose lines have no tag went over those lines for each of them, the rows
        // times the rows: 256,000 rows did not end in a minute. DESIGN.md §11.273.)
        var both = _keptOfFound.GetValue(kept, _ => new(ReferenceEqualityComparer.Instance));
        lock (both)
        {
            if (!both.TryGetValue(rows, out var known)) both[rows] = known = [.. rows.Where(r => kept[r])];
            return known;
        }
    }

    // Of the rows an index finds by one value of a column (its list, which does not change while the index is), those
    // the rest of a condition keeps (RestHolds: the array is the condition's, as long as it is calculated so).
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<bool[], Dictionary<List<int>, int[]>> _keptOfFound = new();

    // What the parts of a condition that read only the rows come to on one of them: true; false, when one of them is
    // false whatever the others are; and when none is false and one failed, neither (`failed`; the row is not kept, and
    // what the whole condition comes to there is asked of it: FailedBefore). As `and` reads them, in any order. Null:
    // a part is neither true nor false nor a failure (a number), which each row says.
    bool? RestOn(List<Expr>? rest, Ctx on, ref bool failed) => RestOn(rest, on, ref failed, out _);

    // `unsaid`: not kept because a part cannot be said of the row (an empty cell), none of them false and none a
    // failure. Beside nothing else that is false too; but beside a part that fails there, what the condition holds
    // against the row that asks, the condition fails on the row, and the ways that ask such parts of the rows they
    // find, or know one to fail on every row, look at these rows as well (KeptAt, KeptInTime, PastAsker). They were
    // left out as rows the condition is false on: `count(明細 where 金額 > 100 and 種別 = this.種別)` of a row whose
    // 種別 failed was 0 where the only rows not over 100 had no 金額, and the mistake with a row that was over it.
    // Code review of 0.3.1, A; DESIGN.md §11.267.
    bool? RestOn(List<Expr>? rest, Ctx on, ref bool failed, out bool unsaid)
    {
        unsaid = false;
        if (rest == null) return true;
        bool fails = false;
        foreach (var e in rest)
        {
            var v = Eval(e, on);
            if (v is BoolValue { B: var so }) { if (!so) { unsaid = false; return false; } }
            else if (Unsaid(v)) unsaid = true;
            else if (v is ErrorValue) fails = true;
            else { unsaid = false; return null; }
        }
        if (fails) { failed = true; unsaid = false; return false; }
        return !unsaid;
    }

    // The conditions, each of a table, that failed on some row of it where they were asked of each once (RestOn):
    // of those alone, the rows that failed are asked what the whole condition comes to (FailedBefore).
    readonly HashSet<(Expr Where, TableData Table)> _failedOn = new();
    volatile bool _someFailed;

    void SomeFailed(Expr where, TableData t)
    {
        lock (_failedOn) _failedOn.Add((where, t));
        _someFailed = true;
    }

    // The rows of a table on which a condition may fail whatever row asks: those on which a part that reads only the
    // rows fails, and those with a cell that failed in a column the condition holds against the row that asks (`price
    // > this.least` of a row whose price is no number); none of them a row on which a part that reads only the rows
    // is false, where the condition is false. Once for the condition.
    // Together by what is left to ask of them (`Rest`): on a row, the parts that read only the rows are no more to be
    // asked (none is false there), nor a part whose column failed there, or is empty there where it is held over or
    // under something (it cannot be said, which beside a failure is the failure): the row fails for a row that asks
    // when every other part holds, and those are found among all the rows as ever, not asked of each row here.
    // `Ask`: of these rows the condition is asked whole, each in turn (a part left is none of those the ways find
    // rows by, or something on the row is neither true nor false nor a failure).
    sealed record FailedGroup(Expr? Rest, Expr[] Bounds, int[] Rows, HashSet<int> Set, bool Ask);
    // `Unsaid`: the rows on which no part is false and none fails, but one cannot be said (an empty cell in what
    // reads only the row, or in a column held over or under something), together the same way: the condition is
    // false on them, but beside a part that fails on every row for a row that asks (PastAsker), it fails.
    sealed record FailedOn(int[] All, FailedGroup[] Groups, FailedGroup[] Unsaid);

    int[] FailedRows(Expr where, TableData t, Ctx ctx) => FailedOf(where, t, ctx).All;

    FailedOn FailedOf(Expr where, TableData t, Ctx ctx)
    {
        Calc? known;
        lock (_failedOn) _failedRows.TryGetValue((where, t), out known);
        if (known == null)
        {
            var parts = new List<Expr>();
            var own = new List<Expr>();
            // (Each part that holds a column against the row asking: which part, the column, what it is held against, and whether over or under.)
            var held = new List<(int Part, Column Column, Expr Asked, bool Ordered)>();
            bool pure = true;
            Column? timed = null;
            void Parts(Expr e)
            {
                if (e is BinaryExpr { Op: "and" } both) { Parts(both.Left); Parts(both.Right); return; }
                parts.Add(e);
                if (OfItsRows(t, e, ctx)) own.Add(e);
                else if (e is BinaryExpr { Op: "=" or "<" or "<=" or ">" or ">=" } against && OwnColumn(t, against.Left) is { } left && OfAsker(t, against.Right))
                    held.Add((parts.Count - 1, left, against.Right, against.Op != "="));
                else if (e is BinaryExpr { Op: "=" or "<" or "<=" or ">" or ">=" } turned && OwnColumn(t, turned.Right) is { } right && OfAsker(t, turned.Left))
                    held.Add((parts.Count - 1, right, turned.Left, turned.Op != "="));
                // (A time: true or false of a row, never a failure of its own. What is wrong with it was said before: WrongMoment.)
                // (But `at` of a row that cannot say its time, a pair's whose end failed: HeldRows.)
                else if (e is CallExpr { IsAggregate: false, Name: "after" or "before" or "around" or "during" or "at" } time)
                {
                    if (time.Name == "at") { if (HeldRows(t) is not { Wrong.Length: 0 }) pure = false; }
                    // (But a row whose own time is a cell that failed: AfterOrBefore, During.)
                    else timed ??= TimeOf(t);
                }
                else pure = false;
            }
            Parts(where);
            if (parts.Count > 62) pure = false;
            known = Remember(() =>
            {
                Note(t.Rows);
                var all = new List<int>();
                var by = new Dictionary<long, List<int>>();
                var unsaidBy = new Dictionary<long, List<int>>();
                for (int r = 0; r < t.RowCount; r++)
                {
                    Alive();
                    var on = ctx.Inner(t, r);
                    bool no = false, fails = false, odd = false, unsaid = false;
                    foreach (var e in own)
                    {
                        var v = Eval(e, on);
                        if (v is BoolValue { B: var so }) { if (!so) { no = true; break; } }
                        else if (Unsaid(v)) unsaid = true;
                        else if (v is ErrorValue) fails = true;
                        else odd = true;
                    }
                    if (no) continue;
                    // (Its time failed, and the condition says a time: asked whole.)
                    if (timed != null && Read(t, r, timed) is ErrorValue) fails = odd = true;
                    long gone = 0;
                    foreach (var (part, column, _, ordered) in held)
                    {
                        var cell = Read(t, r, column);
                        if (cell is ErrorValue) { fails = true; if (part < 62) gone |= 1L << part; }
                        else if (ordered && cell is EmptyValue) { unsaid = true; if (part < 62) gone |= 1L << part; }
                    }
                    if (!fails && !odd && !unsaid) continue;
                    bool failed = fails || odd;
                    if (failed) all.Add(r);
                    long key = odd || !pure ? -1 : gone;
                    var into = failed ? by : unsaidBy;
                    if (!into.TryGetValue(key, out var rows)) into[key] = rows = [];
                    rows.Add(r);
                }
                FailedGroup[] Together(Dictionary<long, List<int>> of)
                {
                    var groups = new List<FailedGroup>();
                    foreach (var (gone, rows) in of)
                    {
                        if (gone < 0) { groups.Add(new(null, [], [.. rows], [], true)); continue; }
                        var left = new List<Expr>(own);
                        foreach (var (part, _, _, _) in held) if ((gone & 1L << part) != 0) left.Add(parts[part]);
                        var rest = Without(where, parts, left);
                        groups.Add(new(rest, [.. held.Where(h => h.Ordered && (gone & 1L << h.Part) == 0).Select(h => h.Asked)], [.. rows], [.. rows], false));
                    }
                    return [.. groups];
                }
                return new FailedOn([.. all], Together(by), Together(unsaidBy));
            });
            lock (_failedOn) _failedRows[(where, t)] = known;
        }
        else Recall(known);
        return (FailedOn)known.Made!;
    }

    readonly Dictionary<(Expr Where, TableData Table), Calc> _failedRows = new();

    // What an aggregate comes to because its condition fails on a row: asked of every row in turn, the first row the
    // condition fails on is the answer (and of `first`, only a row before the one found; of `last`, one after it).
    // The ways that find the rows without asking each (KeptInTime, KeptByMatch, KeptByOrder, KeptByAsker, KeptAt) leave
    // out the rows on which the parts that read only the rows fail; here those rows, and they alone, are looked at,
    // as each row asked would be. (Those ways gave up when one row failed, and every row was asked for every row
    // that asked, up to the one that failed: five cells of a column that were no numbers took a book of 5,000 rows
    // from one second to fifty. Random edits, number 190; DESIGN.md §11.261.)
    // Which of them fails for this row that asks is found, where it can be, without asking each (FailedOf): the rows
    // that hold all that is left to ask are found among all the rows, and those of them that are rows that failed
    // are it. (Asked each in turn, a column a tenth of whose cells failed cost that tenth of the table for every row
    // that asked, where what else the condition says held for few of them: DESIGN.md §11.265.)
    // `found`: the row `first` or `last` found (-1: none, or an aggregate over all of them). Null: it does not fail.
    // `also`: rows the way found to fail for this row that asks alone (what is asked of the rows found: KeptInTime, KeptAt).
    Value? FailedBefore(Expr where, Ctx ctx, TableData t, bool fromLast = false, int found = -1, List<int>? also = null)
    {
        if (!_someFailed && also == null) return null;
        bool noted;
        lock (_failedOn) noted = _failedOn.Contains((where, t));
        if (!noted && also == null) return null;
        bool Within(int r) => found < 0 || (fromLast ? r >= found : r <= found);
        // The rows that may be the first to fail (from the end, the last): one of each group at most, and those told.
        var may = also == null ? [] : new List<int>(also);
        if (noted) MayFail(FailedOf(where, t, ctx).Groups, where, ctx, t, fromLast, found, may);
        may.Sort();
        for (int i = 0; i < may.Count; i++)
        {
            int r = may[fromLast ? may.Count - 1 - i : i];
            if (!Within(r)) continue;
            if (FailsOn(where, ctx, t, r) is { } wrong) return wrong;
        }
        return null;
    }

    // What a condition fails with on a row, for the row that asks; null where it is true or false there.
    Value? FailsOn(Expr where, Ctx ctx, TableData t, int r)
    {
        Alive();
        var w = Chooses(Eval(where, ctx.Inner(t, r)));
        return w is ErrorValue ? w : w is BoolValue ? null : Err("SR303", $"'where' needs true/false, but '{ctx.Formula.Slice(where)}' is {Kind(w)}");
    }

    // Of rows put together by what is left to ask of them (FailedOf), those on which the condition `whole` may be the
    // first to fail for the row that asks (from the end, the last; of `first` and `last`, no further than the row
    // `found`): one of each group at most, added to `may`. `whole`: the condition the groups are of, or one that says
    // more (PastAsker: with the parts that fail on every row).
    void MayFail(FailedGroup[] groups, Expr whole, Ctx ctx, TableData t, bool fromLast, int found, List<int> may)
    {
        bool Within(int r) => found < 0 || (fromLast ? r >= found : r <= found);
        Value? Asked(int r) => FailsOn(whole, ctx, t, r);
        foreach (var group in groups)
        {
            var rows = group.Rows;
            // (Nothing left to ask: every one of them fails, whoever asks.)
            if (group is { Ask: false, Rest: null })
            {
                int end = rows[fromLast ? rows.Length - 1 : 0];
                if (Within(end)) may.Add(end);
                continue;
            }
            IReadOnlyList<int>? kept = null;
            List<int>? failedOn = null;
            // (What is held over or under nothing cannot be said, and beside a failure is the failure: asked.)
            bool ask = group.Ask || group.Bounds.Any(asked => Eval(asked, ctx.Inner(t, -1)) is EmptyValue or ErrorValue)
                || (kept = Found(group.Rest!, ctx, t, out failedOn)) == null || failedOn != null || kept.Count >= rows.Length;
            if (ask)
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    int r = rows[fromLast ? rows.Length - 1 - i : i];
                    if (!Within(r)) break;
                    if (Asked(r) != null) { may.Add(r); break; }
                }
                continue;
            }
            int first = -1;
            foreach (int r in kept is RowsApart apart ? apart.Found : kept!)
                if (group.Set.Contains(r) && Within(r) && (first < 0 || (fromLast ? r > first : r < first))) first = r;
            if (first >= 0) may.Add(first);
        }
    }

    // Of a condition none of the ways finds the rows of because what it holds a column of theirs against failed on
    // the row that asks (`shop = this.shop` of a row whose shop is no shop, `price > this.least` where least could
    // not be worked out): such a part is an error on every row, whatever the row holds, so the condition is false on
    // a row where another part is false, and an error on every other row. The rows the other parts keep are found
    // as ever, by the condition without those parts, and the first of them (from the end, the last) says the error,
    // or a row before it that the other parts fail on; with no such row, the condition keeps none and says nothing.
    // (Each row was asked, for every row that asked so: a column whose type's table was taken out of the book failed
    // on all its rows, and `count(where kind = this.kind and price > this.price)` went over them all for each. Random
    // edits, number 204; DESIGN.md §11.264.) False: no such part, or the other parts are not found so either.
    bool PastAsker(Expr where, Ctx ctx, TableData t, bool fromLast, out Value? wrong)
    {
        wrong = null;
        if (t.Groups != null) return false;
        List<Expr>? parts = null, failing = null;
        bool unsure = false;
        var quiet = ctx.Inner(t, -1);
        void Parts(Expr e)
        {
            if (e is BinaryExpr { Op: "and" } both) { Parts(both.Left); Parts(both.Right); return; }
            (parts ??= []).Add(e);
            if (e is not BinaryExpr { Op: "=" or "<" or "<=" or ">" or ">=" } held) return;
            var (column, asked) = OwnColumn(t, held.Left) is { } left && OfAsker(t, held.Right) ? (left, held.Right)
                : OwnColumn(t, held.Right) is { } right && OfAsker(t, held.Left) ? (right, held.Left) : (null, null);
            if (column == null) return;
            // (Or what is held against the column is of another sort of thing than every cell of it, `year = this.date`:
            // a mistake on every row as well. Each row was asked to say so: a sample of 3,000 rows took three seconds
            // to open. Random edits, number 205; DESIGN.md §11.266.)
            var here = Eval(asked!, quiet);
            if (here is ErrorValue || NeverComparable(t, column, here)) (failing ??= []).Add(e);
            // (Held over or under nothing: it cannot be said of any row, and beside the part that fails every row
            // the other parts do not make false fails. Each row says so.)
            else if (here is EmptyValue && held.Op != "=") unsure = true;
        }
        Parts(where);
        if (failing == null || unsure) return false;
        Note(t.Rows);
        // The rows that may say it, in the table's order: the first and the last the other parts keep, and those
        // they fail on.
        var others = Without(where, parts!, failing);
        var may = new List<int>();
        if (others == null) { if (t.RowCount > 0) { may.Add(0); may.Add(t.RowCount - 1); } }
        else
        {
            if (Found(others, ctx, t, out var failedOn) is not { } kept) return false;
            if (kept.Count > 0)
            {
                var (least, most) = kept is RowsApart apart ? (apart.First, apart.Last) : (kept[0], kept[kept.Count - 1]);
                may.Add(least);
                may.Add(most);
            }
            if (failedOn != null) may.AddRange(failedOn);
            // (And the rows the other parts fail on, or cannot be said of: none of them false there, so the part
            // that fails on every row is the answer on such a row. The first of them, found without asking each.)
            var known = FailedOf(others, t, ctx);
            MayFail(known.Groups, where, ctx, t, fromLast, -1, may);
            MayFail(known.Unsaid, where, ctx, t, fromLast, -1, may);
            may.Sort();
        }
        for (int i = 0; i < may.Count; i++)
        {
            int r = may[fromLast ? may.Count - 1 - i : i];
            Alive();
            var w = Chooses(Eval(where, ctx.Inner(t, r)));
            if (w is ErrorValue) { wrong = w; return true; }
            if (w is not BoolValue holds) { wrong = Err("SR303", $"'where' needs true/false, but '{ctx.Formula.Slice(where)}' is {Kind(w)}"); return true; }
            // (A row the condition holds for: the part was no mistake there after all. Each row is asked.)
            if (holds.B) return false;
        }
        return true;
    }

    // A condition without some of the parts it says with `and`, in the order they are written; null when none is
    // left. One for the condition and the parts left out, so that what is kept by it (the rows in order, the rows a
    // part fails on) is found once and not for every row that asks.
    Expr? Without(Expr where, List<Expr> parts, List<Expr> left)
    {
        if (parts.Count == left.Count) return null;
        var mask = Chosen(parts, left);
        lock (_without)
        {
            if (_without.TryGetValue((where, mask), out var known)) return known;
            Expr? made = null;
            for (int i = 0; i < parts.Count; i++)
                if (!left.Contains(parts[i], ReferenceEqualityComparer.Instance))
                    made = made == null ? parts[i] : new BinaryExpr("and", made, parts[i], made.Start, parts[i].End);
            return _without[(where, mask)] = made!;
        }
    }

    readonly Dictionary<(Expr Where, PartsChosen Left), Expr> _without = new();

    // Which of a condition's parts said with `and` (in the order they are written) some of them are: with the condition,
    // the key of what is found by those parts alone. Of one condition, the ways that find rows each take their own
    // parts (`kind = this.kind and after 印 and 内容 has "x"`: the rest beside the column equal is two of them, beside
    // the column and the time one), and what one of them found was taken for another's, by which asked first: a row
    // whose cell failed went the other way. Code review of 2026-12-21, 1.
    readonly record struct PartsChosen(long Mask, string? Beyond);

    static PartsChosen Chosen(List<Expr> parts, List<Expr>? chosen)
    {
        if (chosen == null) return default;
        long mask = 0;
        System.Text.StringBuilder? beyond = null;
        for (int i = 0; i < parts.Count; i++)
        {
            if (!chosen.Contains(parts[i], ReferenceEqualityComparer.Instance)) continue;
            if (i < 63) mask |= 1L << i;
            else (beyond ??= new()).Append(i).Append(',');
        }
        return new(mask, beyond?.ToString());
    }

    static PartsChosen Chosen(Expr where, List<Expr>? chosen)
    {
        if (chosen == null) return default;
        var parts = new List<Expr>();
        void Parts(Expr e) { if (e is BinaryExpr { Op: "and" } both) { Parts(both.Left); Parts(both.Right); } else parts.Add(e); }
        Parts(where);
        return Chosen(parts, chosen);
    }

    // The rows of a table a condition keeps, found by one of the ways that do not ask each row (the same as an
    // aggregate tries, in turn); or, when all it says is of the rows themselves, the rows it holds for, asked of each
    // once for the condition. Null: none of them finds them.
    IReadOnlyList<int>? Found(Expr where, Ctx ctx, TableData t, out List<int>? failedOn)
    {
        if (KeptAt(where, ctx, t, out failedOn) is { } held) return held;
        if (KeptInTime(where, ctx, t) is { } inTime) return inTime;
        if (KeptByMatch(where, ctx, t) is { } matched) return matched;
        if (KeptByOrder(where, ctx, t) is { } ordered) return ordered;
        if (KeptByAsker(where, ctx, t) is { } asked) return asked;
        if (KeptInTime(where, ctx, t, true, out failedOn) is { } near) return near;
        // (Of the rows themselves alone, `dear and qty > 3`: the same rows whoever asks.)
        var own = new List<Expr>();
        bool theirs = true;
        void Parts(Expr e)
        {
            if (e is BinaryExpr { Op: "and" } both) { Parts(both.Left); Parts(both.Right); }
            else { own.Add(e); theirs &= OfItsRows(t, e, ctx); }
        }
        Parts(where);
        if (!theirs || RestHolds(where, t, own, ctx) is not { } holds) return null;
        lock (_keptOfOwn)
        {
            if (!_keptOfOwn.TryGetValue(holds, out var rows))
            {
                var kept = new List<int>();
                for (int r = 0; r < holds.Length; r++) if (holds[r]) kept.Add(r);
                _keptOfOwn.Add(holds, rows = [.. kept]);
            }
            return rows;
        }
    }

    readonly System.Runtime.CompilerServices.ConditionalWeakTable<bool[], int[]> _keptOfOwn = new();

    readonly Dictionary<(Expr Where, TableData Table, PartsChosen Parts), Calc> _keptByRest = new();

    // The rows of a table a condition keeps that says a column of theirs is over, or under, something of the row that
    // asks (`count(t.id where price > least)` in a column of another table; with both, between), beside what else it
    // says of the rows themselves: found among the rows in the order of the column, put so once, by where the value
    // falls among them. Of numbers of one unit, days and times, lengths of time, months: what is put in one order
    // whatever is asked. DESIGN.md §11.174.
    // Null: not told so, and each row is asked: no such part, or of two columns, the rest reads the row that asks, a
    // cell of the column is of another kind than the others, what is held against it failed or is. (A row the rest
    // fails on, and one whose cell of the column failed, are not among the rows found, and are asked the whole
    // condition after: FailedBefore. DESIGN.md §11.261, §11.262.)
    IReadOnlyList<int>? KeptByOrder(Expr where, Ctx ctx, TableData t)
    {
        if (t.Groups != null) return null;
        Column? column = null;
        List<(string Op, Expr Asked)>? bounds = null;
        List<Expr>? rest = null;
        bool two = false;
        Column? OfRows(Expr e) => OwnColumn(t, e);
        static string Turned(string op) => op switch { "<" => ">", "<=" => ">=", ">" => "<", _ => "<=" };
        void Bound(Column of, string op, Expr asked)
        {
            if (column != null && !ReferenceEquals(column, of)) { two = true; return; }
            column = of;
            (bounds ??= []).Add((op, asked));
        }
        void Parts(Expr e)
        {
            if (e is BinaryExpr { Op: "and" } both) { Parts(both.Left); Parts(both.Right); }
            else if (e is BinaryExpr { Op: "<" or "<=" or ">" or ">=" } over && OfRows(over.Left) is { } left && OfAsker(t, over.Right)) Bound(left, over.Op, over.Right);
            else if (e is BinaryExpr { Op: "<" or "<=" or ">" or ">=" } under && OfRows(under.Right) is { } right && OfAsker(t, under.Left)) Bound(right, Turned(under.Op), under.Left);
            else (rest ??= []).Add(e);
        }
        Parts(where);
        if (column == null || two) return null;
        if (rest != null) foreach (var e in rest) if (!OfItsRows(t, e, ctx)) return null;

        Calc? known;
        var chosen = Chosen(where, rest);
        lock (_keptInTime) _keptByOrder.TryGetValue((where, t, chosen), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                var kept = new List<(decimal At, int Row)>(t.RowCount);
                Value? sample = null;
                bool failed = false;
                for (int r = 0; r < t.RowCount; r++)
                {
                    Alive();
                    if (RestOn(rest, ctx.Inner(t, r), ref failed) is not { } holds) return null;
                    // (An empty cell is over nothing and under nothing. One that failed is not among them, and its row is
                    // asked the whole condition: FailedBefore. One of another kind is said by each row.)
                    var cell = Read(t, r, column);
                    if (cell is EmptyValue) continue;
                    if (cell is ErrorValue) { failed = true; continue; }
                    if (Placed(cell) is not { } at || !OfOneKind(cell, ref sample)) return null;
                    if (holds) kept.Add((at, r));
                }
                if (failed) SomeFailed(where, t);
                bool inOrder = true;
                for (int i = 1; i < kept.Count && inOrder; i++) inOrder = kept[i].At >= kept[i - 1].At;
                if (!inOrder) kept.Sort();
                return new RowsInOrder([.. kept.Select(k => k.At)], [.. kept.Select(k => k.Row)], inOrder, sample);
            });
            lock (_keptInTime) _keptByOrder[(where, t, chosen)] = known;
        }
        else Recall(known);
        if (known.Made is not RowsInOrder rows) return null;

        int from = 0, to = rows.At.Length;
        bool unsaid = false;
        foreach (var (op, asked) in bounds!)
        {
            var than = Eval(asked, ctx.Inner(t, -1));
            if (than is ErrorValue) return null;
            // (Nothing to hold the rows against, an empty cell or a row that is not there, `this.終了.price` of what did
            // not end: no row is over it or under it, as each row would say. A row not there was asked of every row.)
            // (What else is held against them is read all the same: beside what cannot be said, a mistake there is the
            // answer of each row, and `金額 > this.空 and 金額 < this.壊` was no row with the empty one written first,
            // the mistake with it second. Code review of 2026-12-17, B; DESIGN.md §11.292.)
            // (Empty of whatever kind, as a cell now holds each: held against, they are the one thing, nothing. §11.464.)
            if (than is EmptyValue)
            {
                unsaid = true;
                continue;
            }
            if (rows.Sample == null) return null;       // (no cell to hold it against: each row says what it says)
            // (What cannot be held against the cells is each row's mistake, beside an empty one too: `金額 > this.空 and
            // 金額 > this.名前` was no row, said of nothing, with the empty one written first. Code review of 2026-12-21, 7.)
            if (Order(rows.Sample, than) == null || Placed(than) is not { } at) return null;
            if (unsaid) continue;
            switch (op)
            {
                case ">": from = Math.Max(from, Over(rows.At, at, among: false)); break;
                case ">=": from = Math.Max(from, Over(rows.At, at, among: true)); break;
                case "<": to = Math.Min(to, Over(rows.At, at, among: true)); break;
                default: to = Math.Min(to, Over(rows.At, at, among: false)); break;
            }
        }
        if (unsaid || from >= to) return [];
        var found = new ArraySegment<int>(rows.Rows, from, to - from);
        return rows.InOrder ? found : new RowsApart(found);
    }

    // The rows of a table a condition keeps that holds its rows against the row that asks in more than one way: a column
    // equal to something of it and another over something of it, two columns equal to two of its, a column and the
    // time (`count(t.id where kind = mine and price > least)`, `first(t where gid = id and qty >= few after began)`).
    // Found by one of them (a column that equals, when there is one: the fewest rows), and the others held against each
    // row found, cell against value, with no formula read. DESIGN.md §11.175.
    // Null: not told so (one way alone is KeptByMatch, KeptByOrder, KeptInTime), and what makes those null.
    IReadOnlyList<int>? KeptByAsker(Expr where, Ctx ctx, TableData t)
    {
        if (t.Groups != null) return null;
        List<(Column Column, Expr Asked)>? equals = null;
        List<(Column Column, string Op, Expr Asked)>? bounds = null;
        List<CallExpr>? moments = null;
        List<Expr>? rest = null;
        Column? OfRows(Expr e) => OwnColumn(t, e);
        static string Turned(string op) => op switch { "<" => ">", "<=" => ">=", ">" => "<", _ => "<=" };
        void Parts(Expr e)
        {
            if (e is BinaryExpr { Op: "and" } both) { Parts(both.Left); Parts(both.Right); }
            else if (e is BinaryExpr { Op: "=" } same && OfRows(same.Left) is { } left && OfAsker(t, same.Right)) (equals ??= []).Add((left, same.Right));
            else if (e is BinaryExpr { Op: "=" } other && OfRows(other.Right) is { } right && OfAsker(t, other.Left)) (equals ??= []).Add((right, other.Left));
            else if (e is BinaryExpr { Op: "<" or "<=" or ">" or ">=" } over && OfRows(over.Left) is { } of && OfAsker(t, over.Right)) (bounds ??= []).Add((of, over.Op, over.Right));
            else if (e is BinaryExpr { Op: "<" or "<=" or ">" or ">=" } under && OfRows(under.Right) is { } by && OfAsker(t, under.Left)) (bounds ??= []).Add((by, Turned(under.Op), under.Left));
            // (Of several moments, `around 落ち within 1s`: no bounds of one time, and asked of each row, AroundMany.)
            else if (e is CallExpr { Name: "after" or "before", IsAggregate: false, Args.Count: 1 or 2 } || e is CallExpr { Name: "around", IsAggregate: false, Args.Count: 2 or 3 } around && OfManyMoments(around, t) == null) (moments ??= []).Add((CallExpr)e);
            else if (e is CallExpr { Name: "during", IsAggregate: false } lasting && lasting.Args.Count is 1 or 2) (moments ??= []).Add(lasting);
            else (rest ??= []).Add(e);
        }
        Parts(where);
        int ways = (equals?.Count ?? 0) + (bounds?.Select(b => b.Column).Distinct().Count() ?? 0) + (moments == null ? 0 : 1);
        if (ways < 2) return null;
        if (rest != null) foreach (var e in rest) if (!OfItsRows(t, e, ctx)) return null;
        var time = moments == null ? null : TimeOf(t);
        if (moments != null && time == null) return null;
        Note(t.Rows);

        // What is known of the rows whoever asks, first: the rows the rest fails on and those with a cell that failed
        // in a column held over or under are noted (SomeFailed) before what the row that asks holds against them ends
        // the search early, and are asked the whole condition after it (FailedBefore).
        bool[]? holds = null;
        if (rest != null && (holds = RestHolds(where, t, rest, ctx)) == null) return null;
        var over = bounds?.GroupBy(b => b.Column).ToList() ?? [];
        var cellsOf = new List<(decimal?[] Cells, Value? Sample)>(over.Count);
        foreach (var of in over)
        {
            if (PlacedCells(t, of.Key) is not var (cells, sample, failed)) return null;
            if (failed) SomeFailed(where, t);
            cellsOf.Add((cells, sample));
        }

        // What the row that asks holds against each. (Read as each row would read it: see KeptByMatch.)
        var quiet = ctx.Inner(t, -1);
        var matched = new List<List<int>>();
        var wanted = new List<Value>();
        foreach (var (column, asked) in equals ?? [])
        {
            var here = Eval(asked, quiet);
            if (here is ErrorValue || CodeAsText(asked, here, ctx)) return null;
            if (Matching(t, column, here, asEqual: true) is not ({ } rows, _, var failed)) return null;
            if (failed) SomeFailed(where, t);
            if (rows.Count == 0) return [];
            matched.Add(rows);
            wanted.Add(Blank(here) ? EmptyValue.Instance : MatchKey(here));
        }
        // (Of each column held over or under: its cells as numbers, and from where to where they may be.)
        var ranges = new List<(decimal?[] Cells, decimal From, bool FromToo, decimal To, bool ToToo)>();
        // (Nothing to hold the rows against, or no cell to hold against it: no row is kept, once all that is held
        // against them has been read. What comes after it may be a mistake, and is then what each row says: see
        // KeptByOrder.)
        bool unsaid = false;
        for (int g = 0; g < over.Count; g++)
        {
            var (of, placed) = (over[g], cellsOf[g]);
            decimal from = decimal.MinValue, to = decimal.MaxValue;
            bool fromToo = true, toToo = true;
            foreach (var (_, op, asked) in of)
            {
                var than = Eval(asked, quiet);
                if (than is ErrorValue) return null;
                if (than is EmptyValue)
                {
                    unsaid = true;
                    continue;
                }
                if (placed.Sample == null) { unsaid = true; continue; }
                // (Checked beside an empty one too, of this column or another: see KeptByOrder. Code review of 2026-12-21, 7.)
                if (Order(placed.Sample, than) == null || Placed(than) is not { } at) return null;
                if (unsaid) continue;
                if (op is ">" or ">=") { if (at > from || at == from && op == ">") (from, fromToo) = (at, op == ">="); }
                else if (at < to || at == to && op == "<") (to, toToo) = (at, op == "<=");
            }
            ranges.Add((placed.Cells, from, fromToo, to, toToo));
        }
        // (Of the time: from which tick to which, both among them. `Wide`, with the rows of the very time of a line it is
        // after or before, which are told by their lines: LineAnchor, ByTheLines.)
        long since = long.MinValue, until = long.MaxValue, sinceWide = long.MinValue, untilWide = long.MaxValue;
        // (`From`: of the line itself on, `during ROW to next`: all of its time but the lines above it. LineToNext.)
        List<(bool After, long At, LinePlace Line, bool From)>? lines = null;
        bool ByTheLines(int row, long tick)
        {
            foreach (var (after, at, line, from) in lines!)
                if ((after ? tick < at : tick > at) || tick == at && (from ? BesideLine(t, row, line, false) : !BesideLine(t, row, line, after))) return false;
            return true;
        }
        long[]? ticks = null;
        if (moments != null)
        {
            if (TicksOf(t, time!, out bool someFailed) is not { } times) return null;
            if (someFailed) SomeFailed(where, t);
            ticks = times;
            foreach (var said in moments)
            {
                if (said.Name == "during")
                {
                    if (Lasting(said, ctx, out var atOnce, out var ties, t) is not var (began, done)) { if (atOnce is ErrorValue) return null; unsaid = true; continue; }
                    if (began.Ticks == long.MaxValue) return null;
                    (since, sinceWide) = (Math.Max(since, ties.From != null ? began.Ticks + 1 : began.Ticks), Math.Max(sinceWide, began.Ticks));
                    if (ties.From is { } begun) (lines ??= []).Add((true, began.Ticks, begun, true));
                    // (Here the bounds are both among the times: the last tick of the span.)
                    if (done is { } end)
                    {
                        (until, untilWide) = (Math.Min(until, end.Ticks - 1), Math.Min(untilWide, ties.To != null ? end.Ticks : end.Ticks - 1));
                        if (ties.To is { } next) (lines ??= []).Add((false, end.Ticks, next, false));
                    }
                    continue;
                }
                if (MomentOf(said, t, ctx, out var none) is not var (at, span, backSpan)) { if (none is ErrorValue) return null; unsaid = true; continue; }
                long within = span?.Ticks ?? -1;
                if (said.Name == "around")
                {
                    if (backSpan is { Ticks: var back } && at.Ticks >= long.MinValue + back) (since, sinceWide) = (Math.Max(since, at.Ticks - back), Math.Max(sinceWide, at.Ticks - back));
                    if (at.Ticks <= long.MaxValue - within) (until, untilWide) = (Math.Min(until, at.Ticks + within), Math.Min(untilWide, at.Ticks + within));
                }
                else if (said.Name == "after")
                {
                    var line = LineAnchor(said, t, ctx);
                    if (at.Ticks == long.MaxValue) return [];
                    since = Math.Max(since, at.Ticks + 1);
                    sinceWide = Math.Max(sinceWide, line != null ? at.Ticks : at.Ticks + 1);
                    if (line != null) (lines ??= []).Add((true, at.Ticks, line.Value, false));
                    if (within >= 0 && at.Ticks <= long.MaxValue - within) (until, untilWide) = (Math.Min(until, at.Ticks + within), Math.Min(untilWide, at.Ticks + within));
                }
                else
                {
                    var line = LineAnchor(said, t, ctx);
                    if (at.Ticks == long.MinValue) return [];
                    until = Math.Min(until, at.Ticks - 1);
                    untilWide = Math.Min(untilWide, line != null ? at.Ticks : at.Ticks - 1);
                    if (line != null) (lines ??= []).Add((false, at.Ticks, line.Value, false));
                    if (within >= 0 && at.Ticks >= long.MinValue + within) (since, sinceWide) = (Math.Max(since, at.Ticks - within), Math.Max(sinceWide, at.Ticks - within));
                }
            }
            if (sinceWide > untilWide) return [];
        }
        if (unsaid) return [];

        // Columns that equal: the rows that hold the same in those columns are kept together, once for the condition,
        // in the order of one thing more the condition holds them by (their times, when it says a time; else a column
        // held over or under); those asked for are found among them by where the value falls, and what else is held
        // over or under is held against each row found so. (By the column that equals alone, a column of five values
        // left a fifth of the table to hold against every row that asked; and with two things more, a time and a
        // column over something, `first(t where who = this.who and qty >= this.least after at within 5min)`, the rows
        // of the column that equals were gone over for every row, where the five minutes hold a few of them: 256,000
        // rows took 18 seconds. DESIGN.md §11.273.)
        if (matched.Count > 0)
        {
            var columns = equals!.Select(of => of.Column).ToArray();
            var cells = ticks == null && ranges.Count > 0 ? ranges[0].Cells : null;
            var groups = Together(where, t, columns, cells, ticks, holds);
            if (!groups.TryGetValue([.. wanted], out var group)) return [];
            int first = 0, end = group.Rows.Length;
            if (cells != null)
            {
                var (_, from, fromToo, to, toToo) = ranges[0];
                if (from != decimal.MinValue || !fromToo) first = Over(group.At, from, among: fromToo);
                if (to != decimal.MaxValue || !toToo) end = Over(group.At, to, among: !toToo);
            }
            int[] before = [], after = [];
            if (cells == null && ticks != null)
            {
                if (since != long.MinValue) first = Over(group.At, since, among: true);
                if (until != long.MaxValue) end = Over(group.At, until, among: false);
                // (The rows of the very time of a line it is after or before, at either end: by their lines.)
                if (lines != null)
                {
                    int wideFirst = sinceWide != long.MinValue ? Over(group.At, sinceWide, among: true) : 0;
                    int wideEnd = untilWide != long.MaxValue ? Over(group.At, untilWide, among: false) : group.Rows.Length;
                    List<int>? lo = null, hi = null;
                    for (int i = wideFirst; i < Math.Min(first, wideEnd); i++) if (ByTheLines(group.Rows[i], (long)group.At[i])) (lo ??= []).Add(group.Rows[i]);
                    for (int i = Math.Max(Math.Max(end, first), wideFirst); i < wideEnd; i++) if (ByTheLines(group.Rows[i], (long)group.At[i])) (hi ??= []).Add(group.Rows[i]);
                    (before, after) = (lo?.ToArray() ?? [], hi?.ToArray() ?? []);
                }
            }
            if (first >= end && before.Length == 0 && after.Length == 0) return [];
            var run = new ArraySegment<int>(group.Rows, first, Math.Max(0, end - first));
            IReadOnlyList<int> some = before.Length == 0 && after.Length == 0 ? run : new Edged(before, run, after);
            int left = cells != null ? 1 : 0;
            if (ranges.Count == left) return group.InOrder ? some : some is ArraySegment<int> alone ? new RowsApart(alone) : new RowsApart(new ArraySegment<int>([.. some]));
            var kept = new List<int>();
            foreach (int r in some)
            {
                bool so = true;
                for (int g = left; g < ranges.Count && so; g++)
                {
                    var (held, from, fromToo, to, toToo) = ranges[g];
                    so = held[r] is { } cell && !(cell < from || cell == from && !fromToo || cell > to || cell == to && !toToo);
                }
                if (so) kept.Add(r);
            }
            if (!group.InOrder) kept.Sort();
            return kept;
        }

        // No column that equals. The rows to look at: those of the time asked for, found among the rows in the order
        // of their times; else every row.
        IReadOnlyList<int> among = new AllRows(t.RowCount);
        bool apart = false;
        if (ticks != null && InTimeOrder(t, ticks) is var (inOrder, theirs))
        {
            int first = Upto(inOrder, sinceWide), end = untilWide == long.MaxValue ? inOrder.Length : Past(inOrder, untilWide);
            // (Rows with no time stand first there, at the least tick there is: none of them is asked for.)
            first = Math.Max(first, Past(inOrder, long.MinValue));
            if (first >= end) return [];
            among = new ArraySegment<int>(theirs, first, end - first);
            apart = true;
        }
        var found = new List<int>();
        foreach (int r in among)
        {
            if (holds != null && !holds[r]) continue;
            bool so = true;
            foreach (var (cells, from, fromToo, to, toToo) in ranges)
                if (cells[r] is not { } cell || cell < from || cell == from && !fromToo || cell > to || cell == to && !toToo) { so = false; break; }
            if (!so) continue;
            if (ticks != null && (ticks[r] == long.MinValue || ticks[r] < sinceWide || ticks[r] > untilWide)) continue;
            if (lines != null && (ticks![r] < since || ticks[r] > until) && !ByTheLines(r, ticks[r])) continue;
            found.Add(r);
        }
        if (apart) found.Sort();
        return found;
    }

    // The rows of a table in the order of their times (of one time, in the table's), with the times. Found once for the table.
    (long[] Ticks, int[] Rows) InTimeOrder(TableData t, long[] ticks)
    {
        lock (_inTimeOrder)
        {
            if (_inTimeOrder.TryGetValue(ticks, out var known)) return known;
            var rows = Enumerable.Range(0, ticks.Length).ToArray();
            var keys = (long[])ticks.Clone();
            Array.Sort(keys, rows);     // (not stable; the rows found are put in the table's order after)
            _inTimeOrder.Add(ticks, (keys, rows));
            return (keys, rows);
        }
    }

    readonly Dictionary<long[], (long[] Ticks, int[] Rows)> _inTimeOrder = new(ReferenceEqualityComparer.Instance);

    // The rows a condition keeps together by what some of their columns hold (as what equals them is matched), each such
    // group in the order of another column of theirs or of their times (of one value, in the table's order; with neither,
    // in the table's order). Rows the rest of the condition leaves out, or with an empty cell among those, are in none.
    // Made once for the condition.
    Dictionary<Value[], RowsInOrder> Together(Expr where, TableData t, Column[] columns, decimal?[]? cells, long[]? ticks, bool[]? holds)
    {
        Calc? known;
        lock (_together) _together.TryGetValue((where, t), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                var groups = new Dictionary<Value[], List<(decimal At, int Row)>>(new SameValues());
                for (int r = 0; r < t.RowCount; r++)
                {
                    Alive();
                    if (holds != null && !holds[r]) continue;
                    decimal at = 0;
                    if (cells != null) { if (cells[r] is { } cell) at = cell; else continue; }
                    else if (ticks != null) { if (ticks[r] == long.MinValue) continue; at = ticks[r]; }
                    var key = new Value[columns.Length];
                    bool whole = true;
                    for (int i = 0; i < key.Length && whole; i++)
                    {
                        var held = Read(t, r, columns[i]);
                        if (held is ErrorValue) whole = false; else key[i] = Blank(held) ? EmptyValue.Instance : MatchKey(held);
                    }
                    if (!whole) continue;
                    if (!groups.TryGetValue(key, out var group)) groups[key] = group = [];
                    group.Add((at, r));
                }
                var made = new Dictionary<Value[], RowsInOrder>(groups.Count, new SameValues());
                foreach (var (key, group) in groups)
                {
                    bool inOrder = true;
                    for (int i = 1; i < group.Count && inOrder; i++) inOrder = group[i].At >= group[i - 1].At;
                    if (!inOrder) group.Sort();
                    made[key] = new RowsInOrder([.. group.Select(g => g.At)], [.. group.Select(g => g.Row)], inOrder, null);
                }
                return made;
            });
            lock (_together) _together[(where, t)] = known;
        }
        else Recall(known);
        return (Dictionary<Value[], RowsInOrder>)known.Made!;
    }

    readonly Dictionary<(Expr Where, TableData Table), Calc> _together = new();

    // What is put in one order whatever is asked: a number, a moment, a length of time, a month, each as a number.
    // (A length of time and a number in s, ms, min, h or d: their seconds, as Order holds one against another. They
    // are of one kind, PlacedAs: as its ticks and as its own number, a column of both could not be held against
    // what Order compares it with. DESIGN.md §11.486.)
    static decimal? Placed(Value v) => SecondsOf(v) ?? v switch
    {
        NumberValue n => n.N,
        DateValue or DateTimeValue => Moment(v)!.Value.Ticks,
        MonthValue m => m.Year * 12 + m.Month,
        _ => null,
    };

    static string PlacedAs(Value v) => SecondsOf(v) != null ? "time" : v switch { NumberValue n => "number " + n.Unit, DateValue or DateTimeValue => "moment", MonthValue => "month", _ => "" };

    // A nought of no unit yet, what adding up no rows comes to: it agrees with a number of any unit and with a plain one,
    // so it tells the kind of none of them.
    static bool Unsettled(Value v) => v is NumberValue { Unit.IsAny: true };

    // Whether a cell is of the kind of the cells before it, which one of them stands for (`sample`: null before the
    // first): the first that tells its kind, a nought of no unit yet only while there is no other. (That nought stood
    // for the column when it came first: a plain 5 after it was then held against `1m` as a number in m, and counted,
    // where each row says it cannot be compared; with the plain one first, each row said so. Code review of
    // 2026-12-26, 1.)
    static bool OfOneKind(Value cell, ref Value? sample)
    {
        if (sample == null) sample = cell;
        // (Among numbers, and among lengths of time, where it is no time at all: Order.)
        else if (Unsettled(cell)) return sample is NumberValue or SpanValue;
        else if (Unsettled(sample)) { if (cell is not (NumberValue or SpanValue)) return false; sample = cell; }
        else return PlacedAs(cell) == PlacedAs(sample);
        return true;
    }

    // Whether a value can be put in one order with those before it, held against the first of them that tells its kind
    // (`told`: null before the first). (Held against the first of them all, or against the least so far, a nought of
    // no unit yet let plain numbers and numbers in m after it through, and they were in one order or were not by
    // which row came first. Code review of 2026-12-26, 3.)
    // (All of them, those that are empty aside: they have no place among the others.)
    static bool InOneOrder(IEnumerable<Value> values)
    {
        Value? told = null;
        foreach (var v in values) if (v is not EmptyValue && !InOneOrder(v, ref told)) return false;
        return true;
    }

    static bool InOneOrder(Value v, ref Value? told)
    {
        if (told == null) { told = v; return true; }
        if (Order(told, v) == null) return false;
        if (Unsettled(told)) told = v;
        return true;
    }

    // The cells of a column as numbers to hold a value against (null: an empty cell, or one that failed, `Failed` when
    // there is such a one: its row is asked the whole condition, FailedBefore), and one of them to tell what may be held
    // against them (null: none). Null: they are not all of one kind. Found once for the column.
    (decimal?[] Cells, Value? Sample, bool Failed)? PlacedCells(TableData t, Column c)
    {
        Calc? known;
        lock (_placedCells) _placedCells.TryGetValue((t, c), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                var cells = new decimal?[t.RowCount];
                Value? sample = null;
                bool failed = false;
                for (int r = 0; r < cells.Length; r++)
                {
                    Alive();
                    var cell = Read(t, r, c);
                    if (cell is EmptyValue) continue;
                    if (cell is ErrorValue) { failed = true; continue; }
                    if (Placed(cell) is not { } at || !OfOneKind(cell, ref sample)) return null;
                    cells[r] = at;
                }
                return new Tuple<decimal?[], Value?, bool>(cells, sample, failed);
            });
            lock (_placedCells) _placedCells[(t, c)] = known;
        }
        else Recall(known);
        return known.Made is Tuple<decimal?[], Value?, bool> made ? (made.Item1, made.Item2, made.Item3) : null;
    }

    readonly Dictionary<(TableData Table, Column Column), Calc> _placedCells = new();

    // The time of each row of a table, by its column of times, as ticks (the least there is: a row with no time).
    // (`failed`: some cell of it failed. Such a row is with no time here, and is asked the whole condition: FailedOf.)
    long[]? TicksOf(TableData t, Column time, out bool failed)
    {
        Calc? known;
        lock (_placedCells) _ticksOf.TryGetValue(t, out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                var ticks = new long[t.RowCount];
                bool some = false;
                for (int r = 0; r < ticks.Length; r++)
                {
                    Alive();
                    var when = Read(t, r, time);
                    some |= when is ErrorValue;
                    // (Of another kind than a time: not told so, each row says it. NoMoment.)
                    if (Moment(when) is { } at) ticks[r] = at.Ticks;
                    else if (when is EmptyValue or ErrorValue) ticks[r] = long.MinValue;
                    else return null;
                }
                return new Tuple<long[], bool>(ticks, some);
            });
            lock (_placedCells) _ticksOf[t] = known;
        }
        else Recall(known);
        failed = false;
        if (known.Made is not Tuple<long[], bool> made) return null;
        failed = made.Item2;
        return made.Item1;
    }

    readonly Dictionary<TableData, Calc> _ticksOf = new(ReferenceEqualityComparer.Instance);

    // What the part of a condition that reads only the rows keeps of them, asked of each once for the condition (a row
    // it fails on is not kept, and noted: RestOn). Null: on some row it is neither true nor false nor a failure.
    bool[]? RestHolds(Expr where, TableData t, List<Expr> rest, Ctx ctx)
    {
        Calc? known;
        var chosen = Chosen(where, rest);
        lock (_keptInTime) _keptByRest.TryGetValue((where, t, chosen), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                var holds = new bool[t.RowCount];
                bool[]? unsaid = null;
                bool failed = false;
                for (int r = 0; r < holds.Length; r++)
                {
                    Alive();
                    if (RestOn(rest, ctx.Inner(t, r), ref failed, out bool cannot) is not { } so) return null;
                    holds[r] = so;
                    if (cannot) (unsaid ??= new bool[holds.Length])[r] = true;
                }
                if (failed) SomeFailed(where, t);
                if (unsaid != null) _unsaidOf.Add(holds, unsaid);
                return holds;
            });
            lock (_keptInTime) _keptByRest[(where, t, chosen)] = known;
        }
        else Recall(known);
        return known.Made as bool[];
    }

    // Of the rows a condition's rest does not keep (RestHolds), those it cannot be said of: see RestOn. Null: none.
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<bool[], bool[]> _unsaidOf = new();

    // The rows a condition's rest keeps, by what a column of theirs holds, in order (of one value, by their place); a
    // cell of the column, to tell what may be held against it (null: every cell is empty).
    sealed record RowsInOrder(decimal[] At, int[] Rows, bool InOrder, Value? Sample);
    readonly Dictionary<(Expr Where, TableData Table, PartsChosen Parts), Calc> _keptByOrder = new();

    // How many of the values, in order, are under this one (`among`: under it); or no more than it.
    static int Over(decimal[] values, decimal at, bool among)
    {
        int lo = 0, hi = values.Length;
        while (lo < hi) { int mid = (lo + hi) >>> 1; if (among ? values[mid] < at : values[mid] <= at) lo = mid + 1; else hi = mid; }
        return lo;
    }

    // The rows a condition's rest keeps, by their times in order (of one time, by their place), and whether that is the
    // table's own order.
    // (`UnsaidTicks`, `UnsaidRows`: the rows the rest cannot be said of, the same way; null: none, or not looked for.)
    sealed record RowsInTime(long[] Ticks, int[] Rows, bool InOrder, long[]? UnsaidTicks = null, int[]? UnsaidRows = null);
    readonly Dictionary<(Expr Where, TableData Table, PartsChosen Parts), Calc> _keptInTime = new();

    // How many of the times, in order, are no later than this one; and how many are earlier.
    static int Past(long[] ticks, long at)
    {
        int lo = 0, hi = ticks.Length;
        while (lo < hi) { int mid = (lo + hi) >>> 1; if (ticks[mid] <= at) lo = mid + 1; else hi = mid; }
        return lo;
    }

    static int Upto(long[] ticks, long at)
    {
        int lo = 0, hi = ticks.Length;
        while (lo < hi) { int mid = (lo + hi) >>> 1; if (ticks[mid] < at) lo = mid + 1; else hi = mid; }
        return lo;
    }

    // `last(uia where 内容 has "x" during 未完)`: the rows of the time a row of a pair stands for. From when it began
    // to when it ended, both among them; of one that did not end, until the next of its `by` began (LastingOf), and
    // with none after it, with no end. What `after X before Y`
    // cannot say: `before` nothing is before nothing, no row, as a mark not found has to be; so the last of a pair
    // found nothing, and the length of time was guessed (`within 4min`). Asked for three times. DESIGN.md §11.167.
    // (`during this` in a column of the pair `ジョブ`, or of a table made from it: this row of it.)
    Value During(CallExpr c, Ctx ctx)
    {
        var on = ctx;
        while (on != null && on.Table == null) on = on.Outer;
        if (on?.Table is not { } t) return Err("SR216", "`during` is said of the rows of a table: count(TABLE where … during ROW), ROW a row of a pair");
        if (TimeOf(t) is not { } time) return Err("SR216", $"'{t.Name}' has no column of times to tell `during` by");
        var outer = on.Outer ?? new Ctx(null, 0, null, ctx.Formula, null);
        if (Lasting(c, outer, out var atOnce, out var ties, t) is not var (start, over)) return atOnce!;
        var when = Read(t, on.Row, time);
        if (when is ErrorValue) return when;
        if (Moment(when) is not { } at) return NoMoment(when, t, on.Row, time);
        // (Of the very time of the line it is from, or of the next: by the lines of the file. LineToNext.)
        if (at < start || at == start && ties.From is { } from && BesideLine(t, on.Row, from, false)) return BoolValue.False;
        return BoolValue.Of(over is not { } end || at < end || at == end && ties.To is { } to && BesideLine(t, on.Row, to, false));
    }

    // A row's own time that is no moment, of a time's word (`after`, `before`, `around`, `during`, `at`): empty, a row
    // with no time, of none of them (as ever); of another kind, a text or a number where a column of times was looked
    // at, said. It was of none of them with nothing said, where a row of a pair that is no time is refused. Code review
    // of 2026-12-21, 12.
    Value NoMoment(Value when, TableData t, int row, Column time) => when is EmptyValue ? BoolValue.False
        : Err("SR303", $"the time of the row {Quote(RowLabel(t, row))} of '{t.Name}' is {Kind(when)} ('{time.Name}'), no time: when it was written is not known");

    // The time `during ROW` says, of the row of a pair or a pivot it names (read where the formula stands, `outer`): from
    // the moment it began, that moment of it, up to the moment it was over, that moment not of it: a half-open span,
    // the one way a row's time is held anywhere (`during`, `at`, `after`, `before`), so that the times before a row,
    // during it and after it share no moment and leave none out, and neither do rows that follow one another. A row
    // that ended is over the moment after its last line (the line is of it); one that did not end, and `during ROW to
    // next`, when the next of its `by` began; a silence begins the moment after the line before it and is over when
    // the next line is written; with none after it, there is no end (`Over` null). DESIGN.md §11.275.
    // Null: no such time (`atOnce` false: no row, or one that never began), or what is wrong (`atOnce` an error).
    // (`ties`: of a row of any other table until its next, the lines of the two: LineToNext. None of a pair's or a pivot's.)
    (DateTime Began, DateTime? Over)? Lasting(CallExpr c, Ctx outer, out Value? atOnce, TableData? asked = null) => Lasting(c, outer, out atOnce, out _, asked);

    (DateTime Began, DateTime? Over)? Lasting(CallExpr c, Ctx outer, out Value? atOnce, out (LinePlace? From, LinePlace? To) ties, TableData? asked)
    {
        ties = default;
        atOnce = null;
        outer = outer.Asked();
        // (`during A to B`: from when A began to when B was over, both of it. Stood.)
        if (c.Args is [var from, var to] && to is not TextLit { Value: "next" })
        {
            if (Stood(from, outer, asked, out atOnce) is not var (first, _)) return null;
            if (Stood(to, outer, asked, out atOnce) is not var (_, last)) return null;
            return (first, last);
        }
        var than = Eval(c.Args[0], outer);
        if (than is ErrorValue) { atOnce = OfTheRowsAsked(than, c.Args[0], asked, outer, "during"); return null; }
        if (than is EmptyValue) { atOnce = BoolValue.False; return null; }
        // (`during "Agent.log:120" to next`: the row written there, as after `after`, `before`, `at`, `around` and in
        // `during A to B`. It was "a text", where every other of them took the place. DESIGN.md §11.445.)
        if (than is TextValue { S: var place } && PlaceSaid().IsMatch(place))
        {
            string? nowhere = null;
            if (asked == null || LineAt(asked, place, out nowhere) is not { } there) { atOnce = Err("SR310", nowhere ?? $"'{place}' names no row here"); return null; }
            than = there;
        }
        // (A row of a pivot: from the first of the rows it is made of to the last, both among them. `rows 区間 =
        // runs(時刻 gap 10min)` makes a row of each time something ran, and `during` it is what was written meanwhile.
        // It had to be said by two columns of the row, `after 開始 before 終了`, which leaves the two rows at its ends
        // out. Soro-Lab r47 and r48, DESIGN.md §11.254.)
        if (than is RowValue ofPivot && GroupOf(Of(ofPivot), ofPivot.Row) is var (pivot, itsRow))
        {
            if (c.Args.Count != 1) { atOnce = Err("SR303", $"`ROW to next` is of a row of a pair (until its next begins); a row of the pivot '{pivot.Name}' is from the first of its rows to the last: `during {outer.Formula.Slice(c.Args[0])}`, and after it `after {outer.Formula.Slice(c.Args[0])}`"); return null; }
            if (Spanned(pivot, itsRow, out atOnce) is not var (first, last)) return null;
            return (first, last.AddTicks(1));
        }
        if (than is RowValue plain && c.Args.Count != 1 && PairOf(Of(plain)) == null) return LineToNext(Of(plain), plain.Row, out atOnce, out ties);
        if (than is not RowValue row || PairOf(Of(row)) is not { } pair)
        {
            string name = outer.Formula.Slice(c.Args[0]);
            atOnce = Err("SR303", $"`during` takes a row of a pair (what began and ended: `during first(jobs where ended is empty)`), but '{name}' is {(than is RowValue other ? $"a row of '{other.Table}', which is no pair" : Kind(than))}: "
                + (than is RowValue ? $"until the next row of its table, `during {name} to next`; " : "") + "from one row or time to another, `during A to B` (both of it) or `after A before B` (neither)");
            return null;
        }
        return LastingOf(Of(row), row.Row, pair, c.Args.Count != 1, out atOnce);
    }

    // `during ROW to next` of a row of any table with times (a line of a log, a row of a table of its restarts): from that
    // row until the next row of its table, which is not of it; with none after it, with no end. A log is cut so by what
    // it says of itself, each restart, each deploy, each login, and there is no row that ends one: it took a column
    // `次 = next(時刻)`, two bounds held against it, and a day typed for the last, which has no next. Of a row of a pair
    // it is until the next of its `by` begins, as ever (LastingOf); rows of several writers are such a pair's, `end 終了 =
    // next`. The next is by the times, and of rows of one time by their lines; of the rows asked of written at the very
    // time of either line, those of its file by their lines too (`ties`), so that the spans of rows that follow one
    // another leave no row out and share none, and `after ROW to next` has every line after the row's own. Soro-Lab c02,
    // DESIGN.md §11.392.
    (DateTime Began, DateTime? Over)? LineToNext(TableData of, int row, out Value? atOnce, out (LinePlace? From, LinePlace? To) ties)
    {
        ties = default;
        atOnce = null;
        if (TimeOf(of) is not { } time) { atOnce = Err("SR216", $"'{of.Name}' has no column of times to tell when its next row was written"); return null; }
        var when = Read(of, row, time);
        if (Moment(when) is not { } at) { atOnce = when is ErrorValue ? when : NoMoment(when, of, row, time); return null; }
        var next = NextRows(of, time);
        if (next.Wrong != null) { atOnce = next.Wrong; return null; }
        LinePlace? Line(int r) => OfFile(of, r) is { } found ? new LinePlace(found.File, found.Row, SegmentAt(found.File, found.Row)) : null;
        int to = next.Of[row];
        ties = (Line(row), to < 0 ? null : Line(to));
        return (at, to < 0 ? null : Moment(Read(of, to, time)));
    }

    // The row of a table written next after each (-1: none), by their times, those of one time by their lines. `Wrong`: a
    // row whose time failed, or is no time: which is next is then known of none. (A row with no time is next of none.)
    sealed record RowsNext(int[] Of, ErrorValue? Wrong);
    readonly Dictionary<TableData, Calc> _nextRows = new(ReferenceEqualityComparer.Instance);

    RowsNext NextRows(TableData t, Column time)
    {
        Calc? known;
        lock (_nextRows) _nextRows.TryGetValue(t, out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                var timed = new List<(long At, int Line, int Row)>(t.RowCount);
                for (int r = 0; r < t.RowCount; r++)
                {
                    Alive();
                    var when = Read(t, r, time);
                    if (Moment(when) is { } at) timed.Add((at.Ticks, OfFile(t, r)?.Row ?? r, r));
                    else if ((when is ErrorValue ? when : NoMoment(when, t, r, time)) is ErrorValue failed)
                        return new RowsNext([], Err(failed.Code, $"which row of '{t.Name}' is the next is not known: when the row {Quote(RowLabel(t, r))} was written could not be told ({failed.Message})"));
                }
                timed.Sort();
                var of = new int[t.RowCount];
                Array.Fill(of, -1);
                for (int i = 0; i + 1 < timed.Count; i++) of[timed[i].Row] = timed[i + 1].Row;
                return new RowsNext(of, null);
            });
            lock (_nextRows) _nextRows[t] = known;
        }
        else Recall(known);
        return (RowsNext)known.Made!;
    }

    // `count(全体 where 失敗 during 前のログオン to 復帰)`: the rows written from one row or time to another, both of it:
    // the time from when the first began to when the second was over, as one span, held as every span is (Lasting).
    // What stands for a time: a row of a pair or a pivot, as `during` it says; a row of any other table, the moment it
    // was written; a time, that moment; a day, the whole of it. Either not there (a mark that finds no row): no row.
    // `after A before B` is the time between the two, neither of it, and leaves out what was written in the very
    // second of either: of 49,301 failures up to the line that ended them, ten were written in that line's second and
    // were not `before` it, and the bound was written `before 復帰.時刻 + 1s`. Asked for three times (Soro-Lab r41, r48,
    // r62) and twice put off as a second way to say `after A before B`, which it is not. DESIGN.md §11.296.
    (DateTime Began, DateTime? Over)? Stood(Expr said, Ctx outer, TableData? asked, out Value? atOnce)
    {
        atOnce = null;
        var v = Eval(said, outer);
        if (v is ErrorValue) { atOnce = OfTheRowsAsked(v, said, asked, outer, "during"); return null; }
        if (v is EmptyValue) { atOnce = BoolValue.False; return null; }
        if (v is TextValue { S: var place } && PlaceSaid().IsMatch(place))
        {
            string? wrong = null;
            if (asked == null || LineAt(asked, place, out wrong) is not { } there) { atOnce = Err("SR310", wrong ?? $"'{place}' names no row here"); return null; }
            v = there;
        }
        if (v is RowValue row)
        {
            var of = Of(row);
            if (GroupOf(of, row.Row) is var (pivot, itsRow)) return Spanned(pivot, itsRow, out atOnce) is var (first, last) ? (first, last.AddTicks(1)) : null;
            if (PairOf(of) is { } pair) return LastingOf(of, row.Row, pair, false, out atOnce);
            if (TimeOf(of) is not { } time) { atOnce = Err("SR216", $"'{of.Name}' has no column of times to tell when its row '{outer.Formula.Slice(said)}' was written"); return null; }
            var when = Read(of, row.Row, time);
            if (when is ErrorValue) { atOnce = when; return null; }
            if (when is EmptyValue) { atOnce = BoolValue.False; return null; }
            v = when;
        }
        if (v is DateValue day) return (day.D.ToDateTime(TimeOnly.MinValue), day.D.AddDays(1).ToDateTime(TimeOnly.MinValue));
        if (v is DateTimeValue at) return (at.T, at.T.AddTicks(1));
        atOnce = Err("SR303", $"`during A to B` takes two rows or times (from when the first began to when the second was over, both of it), but '{outer.Formula.Slice(said)}' is {Kind(v)}{NoPlace(asked, v)}");
        return null;
    }

    // The same of a row of a pair (of a table made from one), by its place. `toNext`: until the next begins, whether
    // this one ended or not.
    (DateTime Began, DateTime? Over)? LastingOf(TableData of, int row, TableData pair, bool toNext, out Value? atOnce)
    {
        atOnce = null;
        NotePair(pair);
        var (startName, endName) = (pair.Decl.PairStart!.Value.Name, pair.Decl.PairEnd!.Value.Name);
        if (of.Find(startName) is not { } startAt || of.Find(endName) is not { } endAt)
        {
            atOnce = Err("SR303", $"'{of.Name}' has not the columns '{startName}' and '{endName}' of the pair '{pair.Name}'");
            return null;
        }
        // (A cell that failed, or holds something that is no time, is neither "never began" nor "did not end": the
        // mistake is said. A job whose end could not be worked out was taken as still running, until the next began or
        // with no end at all: a moment long after was `at` it, and the lines after it `during` it. An empty cell alone
        // is one that did not end. Code review of 0.3.1, D; DESIGN.md §11.267.)
        var began = Read(of, row, startAt);
        if (began is ErrorValue) { atOnce = began; return null; }
        if (Moment(began) is not { } start)
        {
            atOnce = began is EmptyValue ? BoolValue.False : Err("SR303", $"'{startName}' of '{of.Name}', when a row of the pair '{pair.Name}' began, is {Kind(began)} on row {Quote(RowLabel(of, row))}: no time");
            return null;
        }
        var ended = Read(of, row, endAt);
        if (ended is ErrorValue) { atOnce = ended; return null; }
        if (ended is not EmptyValue && Moment(ended) == null)
        {
            atOnce = Err("SR303", $"'{endName}' of '{of.Name}', when a row of the pair '{pair.Name}' ended, is {Kind(ended)} on row {Quote(RowLabel(of, row))}: no time");
            return null;
        }
        // (A silence, `gap 前 to 後`, is the time between its two rows, neither of them in it: the row before it and
        // the row that ended it are what was written, and the silence is when nothing was. With them in it, nothing of
        // its own writer could be claimed absent `during` it, and the two times were held against by hand, `時刻 >
        // 途絶.前 and 時刻 < 途絶.後`; and the row that ended it was not `after` it. Soro-Lab r52, DESIGN.md §11.275.)
        bool silence = pair.Decl.PairGap != null;
        // (Of `end 終了 = next`, the row that ends one begins the next, and is in that one, not in both.)
        if (!toNext && Moment(ended) is { } end) return silence ? (start.AddTicks(1), end) : pair.Decl.PairEndsAtNext ? (start, end) : (start, end.AddTicks(1));
        // (The next of its `by`: the row that left this one without an end is the next its `by` began, and a row of
        // `end 終了 = next` lasts until then. Of two writers, A at 10:00, B at 10:01 and A at 11:00, the first of A was over at
        // 10:01, when B began: every start of the pair was taken, whatever its `by`. Where its `by` begins nothing
        // more, a row of a pair that says what ends one (a job by its id, begun once) is until the next of the pair
        // begins, and the last row of `end 終了 = next` has no end: its writer began nothing after it. Code review of 2026-12-17, A;
        // DESIGN.md §11.292.)
        var starts = Starts(pair);
        if (starts.Wrong != null) { atOnce = starts.Wrong; return null; }
        DateTime? Next(DateTime[] among)
        {
            int next = Array.BinarySearch(among, start.AddTicks(1));
            if (next < 0) next = ~next;
            return next >= among.Length ? null : among[next];
        }
        DateTime? until;
        if (pair.Decl.PairBy.Count == 0) until = Next(starts.All);
        else
        {
            var mine = new Value[pair.Decl.PairBy.Count];
            for (int b = 0; b < mine.Length; b++)
            {
                mine[b] = of.Find(pair.Decl.PairBy[b]) is { } by ? Read(of, row, by) : EmptyValue.Instance;
                if (mine[b] is ErrorValue) { atOnce = mine[b]; return null; }
            }
            until = starts.Of.TryGetValue(GroupText(mine), out var ofMine) ? Next(ofMine) : null;
            if (until == null && !pair.Decl.PairEndsAtNext) until = Next(starts.All);
        }
        // (A row that may have begun after it and before that, of its `by` or of any: when it was over is not known.)
        if (starts.Doubts.Length > 0)
        {
            int lo = 0, hi = starts.Doubts.Length;
            while (lo < hi) { int mid = (lo + hi) >> 1; if (starts.Doubts[mid].At <= start) lo = mid + 1; else hi = mid; }
            if (lo < starts.Doubts.Length && (until == null || starts.Doubts[lo].At <= until)) { atOnce = starts.Doubts[lo].Why; return null; }
        }
        return (silence ? start.AddTicks(1) : start, until);
    }

    // `first(稼働 at 途絶.前)`, `first(ジョブ where 発信 = this.発信 at 時刻)`: the rows a moment is in. A row of a
    // pair and a row of a pivot stand for a time, as `during` says it (Held), and are `at` every moment of it: a row
    // written at that moment would be `during` them. A row of any other table is at its own time. What a line of a log
    // was written in the middle of, and the run of a pivot something happened in, were said by the row's number
    // (`稼働[1]`, another row when the data grow) or by a column of it held against the time. Asked for in Soro-Lab r51;
    // DESIGN.md §11.260. (The moment is read where the formula stands: a time, or a row, by its time.)
    Value At(CallExpr c, Ctx ctx)
    {
        var on = ctx;
        while (on != null && on.Table == null) on = on.Outer;
        if (on?.Table is not { } t) return Err("SR216", "`at` is said of the rows of a table: first(TABLE at MOMENT), the row of a pair or a pivot that time is in");
        if (MomentAt(c, t, on.Outer ?? new Ctx(null, 0, null, ctx.Formula, null), out var atOnce) is not { } moment) return atOnce!;
        if (Held(t, on.Row, out atOnce) is not var (began, over)) return atOnce!;
        return BoolValue.Of(began <= moment && moment < over);
    }

    // The moment `at MOMENT` says, in ticks. Null: none (`atOnce` false: empty, no row), or what is wrong.
    long? MomentAt(CallExpr c, TableData t, Ctx outer, out Value? atOnce)
    {
        atOnce = null;
        outer = outer.Asked();
        var than = Eval(c.Args[0], outer);
        if (than is ErrorValue) { atOnce = OfTheRowsAsked(than, c.Args[0], t, outer, "at"); return null; }
        if (than is EmptyValue) { atOnce = BoolValue.False; return null; }
        // (`first(稼働 at "Agent.log:120")`: the row written there, as after `after`, `before`, `during` and `around`.)
        if (than is TextValue { S: var place } && PlaceSaid().IsMatch(place))
        {
            if (LineAt(t, place, out var wrong) is not { } there) { atOnce = Err("SR310", wrong!); return null; }
            than = there;
        }
        if (than is RowValue row && Of(row) is var of)
        {
            if (GroupsOf(of) is { } lasting) { atOnce = OfSeveralTimes(outer.Formula.Slice(c.Args[0]), of, lasting); return null; }
            than = TimeOf(of) is { } theirs ? Read(of, row.Row, theirs) : than;
        }
        if (than is ErrorValue) { atOnce = than; return null; }
        DateTime? moment = Moment(than);
        if (moment == null) atOnce = Err("SR303", $"`at` takes a time, or a row of a table with times (`first(active at outage.since)`: the row of active that time is in), but '{outer.Formula.Slice(c.Args[0])}' is {Kind(than)}{NoPlace(t, than)}");
        return moment?.Ticks;
    }

    // The time a row stands for, from its first tick to its last, both of it. Of a pivot, from the first of the rows it
    // is made of to the last; of a pair (a table made from one), from when it began to when it ended, and of one that
    // did not end, until the next of its `by` began (with none after it, without end): as `during` the row says. Of any
    // other table, the row's own time. Null: none (`atOnce` false: a row with no time), or what is wrong.
    // (Half-open, in ticks: from `Began`, of it, up to `Over`, not of it; without end, the last tick there is.)
    (long Began, long Over)? Held(TableData t, int row, out Value? atOnce)
    {
        // (Of a table that takes its rows from a pivot too: GroupsOf.)
        if (GroupOf(t, row) is var (pivot, itsRow)) return Spanned(pivot, itsRow, out atOnce) is var (first, last) ? (first.Ticks, last.Ticks + 1) : null;
        if (PairOf(t) is { } pair)
            return LastingOf(t, row, pair, false, out atOnce) is var (start, over) ? (start.Ticks, over?.Ticks ?? long.MaxValue) : null;
        atOnce = null;
        if (TimeOf(t) is not { } time) { atOnce = Err("SR216", $"'{t.Name}' has no column of times to tell `at` by"); return null; }
        var when = Read(t, row, time);
        if (Moment(when) is not { } at) { atOnce = when is ErrorValue ? when : NoMoment(when, t, row, time); return null; }
        return (at.Ticks, at.Ticks + 1);
    }

    // The rows of a table in the order they began, with a tree over when they end (the latest end of each half, of
    // each quarter, …): the rows a moment is in are found among those begun by then, going down only where one still
    // lasts. `Wrong`: the rows that could not say their time (when a row of a pair began or ended is a cell that
    // failed), in the table's order: `at` is a mistake on them whatever the moment, and they are asked the whole
    // condition (KeptAt). Null: no row could.
    sealed record RowsHeld(long[] Began, long[] Latest, int[] Rows, int[] Wrong);
    readonly Dictionary<TableData, Calc> _held = new(ReferenceEqualityComparer.Instance);

    RowsHeld? HeldRows(TableData t)
    {
        Calc? known;
        lock (_held) _held.TryGetValue(t, out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                var all = new List<(long Began, int Row, long Until)>(t.RowCount);
                var wrong = new List<int>();
                for (int r = 0; r < t.RowCount; r++)
                {
                    Alive();
                    if (Held(t, r, out var atOnce) is var (began, until)) all.Add((began, r, until));
                    else if (atOnce is ErrorValue) wrong.Add(r);
                }
                if (wrong.Count > 0 && wrong.Count == t.RowCount) return null;
                all.Sort();
                int size = 1;
                while (size < all.Count) size <<= 1;
                var latest = new long[2 * size];
                Array.Fill(latest, long.MinValue);
                for (int i = 0; i < all.Count; i++) latest[size + i] = all[i].Until;
                for (int i = size - 1; i >= 1; i--) latest[i] = Math.Max(latest[2 * i], latest[2 * i + 1]);
                return new RowsHeld([.. all.Select(a => a.Began)], latest, [.. all.Select(a => a.Row)], [.. wrong]);
            });
            lock (_held) _held[t] = known;
        }
        else Recall(known);
        return known.Made as RowsHeld;
    }

    // Of the rows before `upto` in the order they began, those that last until a moment or longer: their places there.
    static void StillLasting(long[] latest, int node, int from, int to, int upto, long moment, List<int> found)
    {
        if (from >= upto || latest[node] <= moment) return;
        if (to - from == 1) { found.Add(from); return; }
        int mid = (from + to) >>> 1;
        StillLasting(latest, 2 * node, from, mid, upto, moment, found);
        StillLasting(latest, 2 * node + 1, mid, to, upto, moment, found);
    }

    // The `at MOMENT` a condition says of its rows, beside what else it says with `and`. Null: none.
    static CallExpr? SaidAt(Expr e) => e is BinaryExpr { Op: "and" } both ? SaidAt(both.Left) ?? SaidAt(both.Right)
        : e is CallExpr { Name: "at", IsAggregate: false, Args.Count: 1 } at ? at : null;

    // What is wrong with a time an aggregate's condition says of its rows (`after X`, `before X`, `around X within W`,
    // `during ROW`, `at MOMENT`, beside what else it says with `and`) whatever row of the table is asked: a moment that
    // is none (a text, an error, a place nothing is written at), a row that is no pair's, a table whose rows have no
    // times. Said of the aggregate, once, before any row is asked. (Left to the rows, it was said only where a row got
    // as far as the time, past what else the condition says: `count(ジョブ where 発信 = this.発信 at 時刻)` of a row no
    // job is of went over every job to say 0, for every row that asked, once one cell of 時刻 was no time. Random edits,
    // number 190. And the ways that find the rows by their times gave up, so that every row was asked for every row
    // that asked: DESIGN.md §11.249 was one such, §11.262 the rest.) Null: nothing wrong, or no time said.
    // `counted`: the aggregate comes to a number of the rows whatever they are, none of them too (Counted): a time of
    // the row that asks that is empty is then wrong as well. "How many starts from this stop to the next", `count(起動
    // after this before this.次の停止)`, was 0 on the last stop, which has no next, with one start after it and nothing
    // said. Which rows are before a time that is not there is not known, and not known is not 0, as an empty cell is
    // not (SR306), and as `after` a row that has not ended is refused above. An aggregate that is empty over no rows
    // (first, max, avg) says so as it is; so does a mark at the margin that finds no row (SR254). Soro-Lab c02,
    // DESIGN.md §11.392.
    Value? WrongMoment(Expr where, Ctx ctx, TableData t, bool counted = false)
    {
        if (where is BinaryExpr { Op: "and" } both) return WrongMoment(both.Left, ctx, t, counted) ?? WrongMoment(both.Right, ctx, t, counted);
        if (where is not CallExpr { IsAggregate: false } said) return null;
        return WrongMomentOf(said, ctx, t, out bool none) ?? (none && counted && SaysThis(said) ? NoBound(said, ctx) : null);
    }

    // The aggregates that come to a number over no rows at all, where the others are empty (`any` and `all` are counts).
    static bool Counted(CallExpr call) => call.Name is "count" or "countDistinct" or "countNumbers" or "sum";

    ErrorValue NoBound(CallExpr said, Ctx ctx)
    {
        string time = Regex.Replace(ctx.Formula.Slice(said), @"\s+", " ").Trim();
        // (Which of the two of `during A to B` is empty.)
        var asked = ctx.Asked();
        var empty = said.Args.FirstOrDefault(a => a is not TextLit && SaysThis(a) && Eval(a, asked) is EmptyValue) ?? said.Args[0];
        string which = ctx.Formula.Slice(empty).Trim();
        // (Around the aggregate, where the `if` stands, the row is the one the formula is on: no `this` there.)
        string outside = Regex.Replace(which, @"\bthis\.", "");
        return Err("SR306", $"`{time}` says no time on this row, where '{which}' is empty: which rows those are is not known, and not known is not 0. "
            + $"Say what stands for it (`{which} ?? TIME`), or that there is no answer (`if({outside} is empty, empty, …)`); up to the next row of the table that asks, with no end after its last, is `after this to next`");
    }

    // `none`: nothing is wrong, and there is no such time (it is empty, a row that is not there).
    Value? WrongMomentOf(CallExpr said, Ctx ctx, TableData t, out bool none)
    {
        none = false;
        Value? atOnce = null;
        if (said.Name == ExprParser.RowsFrom)
        {
            var near = RowsNear(said, t, ctx);
            none = near.Wrong == null && near.From.Length == 0;
            return near.Wrong;
        }
        // (Of several moments: each, and how far.)
        if (OfManyMoments(said, t) is { } several)
        {
            if (TimeOf(t) == null) return Err("SR216", $"'{t.Name}' has no column of times to tell `around` by");
            if (WindowOf(said, ctx.Asked(), out var window) is null) return window as ErrorValue;
            foreach (var part in several)
                if (MomentTimes(part, t, ctx, out var wrong) == null) return wrong as ErrorValue;
            return null;
        }
        if (said.Name is "after" or "before" && said.Args.Count is 1 or 2 || said.Name == "around" && said.Args.Count is 2 or 3) MomentOf(said, t, ctx, out atOnce);
        else if (said.Name == "during" && said.Args.Count is 1 or 2)
        {
            if (TimeOf(t) == null) return Err("SR216", $"'{t.Name}' has no column of times to tell `during` by");
            Lasting(said, ctx, out atOnce, t);
        }
        else if (said.Name == "at" && said.Args.Count == 1) return WrongAt(said, ctx, t, out none);
        none = atOnce is BoolValue;
        return atOnce as ErrorValue;
    }

    Value? WrongAt(CallExpr said, Ctx ctx, TableData t, out bool none)
    {
        none = false;
        if (GroupsOf(t) is { } pivot)
        {
            if (!(pivot.Decl.SourceTable is { } from && _tables.TryGetValue(from, out var under) && TimeOf(under) != null))
                return Err("SR216", $"a row of the pivot '{pivot.Name}' lasts from the first to the last of the rows it is made of, by their times, and '{pivot.Decl.SourceTable}' has no column of times");
        }
        else if (PairOf(t) is { } pair)
        {
            var (startName, endName) = (pair.Decl.PairStart!.Value.Name, pair.Decl.PairEnd!.Value.Name);
            if (t.Find(startName) == null || t.Find(endName) == null) return Err("SR303", $"'{t.Name}' has not the columns '{startName}' and '{endName}' of the pair '{pair.Name}'");
        }
        else if (TimeOf(t) == null) return Err("SR216", $"'{t.Name}' has no column of times to tell `at` by");
        MomentAt(said, t, ctx, out var atOnce);
        none = atOnce is BoolValue;
        return atOnce as ErrorValue;
    }

    // The rows of a table a condition keeps that says `at MOMENT` beside what else it says: found by where the moment
    // falls among the rows in the order they began (HeldRows), not by asking every row; in the table's order. What else
    // the condition says of the rows themselves is asked of each once for the condition, as everywhere (RestHolds);
    // what it holds against the row that asks (`発信 = this.発信`), of the rows found. Said in a column, each row of a
    // log asks which job it was written in: by every row of the pair, the rows of the one times the rows of the other.
    // Null: not told so, and each row is asked, which says what there is to say: no `at`, a moment that is none, a row
    // that cannot say its time, something else than true or false of a row.
    // `failedOn`: the rows found on which what the condition holds against the row that asks fails, none of it false
    // (FailedBefore asks them).
    IReadOnlyList<int>? KeptAt(Expr where, Ctx ctx, TableData t, out List<int>? failedOn)
    {
        failedOn = null;
        if (t.Key == null || SaidAt(where) is not { } said) return null;
        List<Expr>? own = null, asked = null;
        void Parts(Expr e)
        {
            if (e is BinaryExpr { Op: "and" } both) { Parts(both.Left); Parts(both.Right); }
            else if (ReferenceEquals(e, said)) { }
            else if (OfItsRows(t, e, ctx)) (own ??= []).Add(e);
            else (asked ??= []).Add(e);
        }
        Parts(where);
        bool[]? holds = null;
        if (own != null && (holds = RestHolds(where, t, own, ctx)) == null) return null;
        if (MomentAt(said, t, ctx, out var atOnce) is not { } moment) return atOnce is BoolValue ? [] : null;
        if (HeldRows(t) is not { } held) return null;
        var found = new List<int>();
        StillLasting(held.Latest, 1, 0, held.Latest.Length / 2, Past(held.Began, moment), moment, found);
        var rows = new List<int>(found.Count);
        var unsaid = holds != null && asked != null && _unsaidOf.TryGetValue(holds, out var cannot) ? cannot : null;
        // (A row that could not say its time: `at` is a mistake on it, and so is the condition where nothing else of
        // it is false there. Asked.)
        foreach (int r in held.Wrong) if (holds == null || holds[r] || _unsaidOf.TryGetValue(holds, out var maybe) && maybe[r]) (failedOn ??= []).Add(r);
        foreach (int i in found)
        {
            int r = held.Rows[i];
            // (What reads only the row cannot be said of it, and what is held against the row that asks may fail
            // there: asked the whole condition, as a row that fails on. See RestOn.)
            if (unsaid != null && unsaid[r]) { (failedOn ??= []).Add(r); continue; }
            if (holds != null && !holds[r]) continue;
            bool so = true;
            if (asked != null)
            {
                Alive();
                bool wrong = false;
                if (RestOn(asked, ctx.Inner(t, r), ref wrong) is not { } kept) { failedOn = null; return null; }
                so = kept;
                if (wrong) (failedOn ??= []).Add(r);
            }
            if (so) rows.Add(r);
        }
        rows.Sort();
        return rows;
    }

    // The times of the rows a row of a pivot is made of, the first and the last (asked as a column of the pivot asks them, `min(時刻)`, and noted to whoever asks, as that is: not kept here). Null: none (`atOnce`
    // false: no row of it has a time; an error: its source has no column of times).
    (DateTime First, DateTime Last)? Spanned(TableData pivot, int row, out Value? atOnce)
    {
        atOnce = null;
        var source = pivot.Decl.SourceTable is { } from && _tables.TryGetValue(from, out var under) ? under : null;
        if (source == null || TimeOf(source) is not { } time)
        {
            atOnce = Err("SR216", $"a row of the pivot '{pivot.Name}' lasts from the first to the last of the rows it is made of, by their times, and '{pivot.Decl.SourceTable}' has no column of times");
            return null;
        }
        var of = new PathExpr([new NameSeg(time.Name)], 0, 0);
        var ctx = new Ctx(pivot, row, null, new Formula(of, time.Name), null, grouped: true);
        // (A time that failed among its rows: from when to when it lasted is not known, and is said. It was a row with
        // no time, `during` which nothing was and that was `at` no moment. Code review of 2026-12-17, C.)
        var (least, most) = (Eval(new CallExpr("min", true, [], of, null, [], null, 0, 0), ctx), Eval(new CallExpr("max", true, [], of, null, [], null, 0, 0), ctx));
        if ((least as ErrorValue ?? most as ErrorValue) is { } failed) { atOnce = failed; return null; }
        (DateTime, DateTime)? span = Moment(least) is { } first && Moment(most) is { } last ? (first, last) : null;
        if (span == null) atOnce = BoolValue.False;
        return span;
    }

    // When a row of a pivot began: the time of the first of the rows it is made of, what `after`, `before`, `around` and
    // `during A to B` tell the row by when they are asked of it, as a row of a pair is told by when it began (`at` is of
    // the whole time it lasted, Spanned). Empty: a row of no rows, or a source that has no times. A time that failed
    // among its rows is said where it is written. DESIGN.md §11.453.
    Value Began(TableData pivot, int row)
    {
        var source = pivot.Decl.SourceTable is { } from && _tables.TryGetValue(from, out var under) ? under : null;
        if (source == null || TimeOf(source) is not { } time) return EmptyValue.Instance;
        var of = new PathExpr([new NameSeg(time.Name)], 0, 0);
        var least = Eval(new CallExpr("min", true, [], of, null, [], null, 0, 0), new Ctx(pivot, row, null, new Formula(of, time.Name), null, grouped: true));
        return least is ErrorValue failed ? failed with { Propagated = true } : Moment(least) is { } first ? new DateTimeValue(first) : EmptyValue.Instance;
    }

    // Of an `all(TABLE where …, CONDITION)` that does not hold (read as the count it is, of the rows it fails for, against
    // nought: the parser): for how many of the rows, and where the first of them is. What a count against nought, written
    // out, could not say. Null of anything else. DESIGN.md §11.168.
    string? Failing(Formula f) => FailingOf(f)?.Said;

    // What `show` puts beside the sign of a claim: what the left of its comparison came to, `count(…) = 0 show`, and so of
    // `any(…)` and `none(…)` how many rows there are. Of `all(TABLE where …, CONDITION)`, for how many of its rows the
    // condition holds: all of them where the claim does. (Its left as the parser writes it out is the count of the rows
    // it does not hold of: "0 回 ✓" beside "each of the 62 …", a nought nobody wrote and nothing explained. Soro-Lab
    // r149, DESIGN.md §11.536.) Null of a claim that compares nothing, which has nothing to show.
    internal Value? ShownOf(Formula f)
    {
        if (f.Root is not BinaryExpr { Op: "=" or "!=" or "<" or ">" or "<=" or ">=" } sided) return null;
        var ctx = new Ctx(null, 0, null, f, null);
        if (sided is { Op: "=", Left: CallExpr { Name: "count" } count, Right: NumberLit { Value: 0 } } && count.Start == sided.Start && count.End == sided.End)
        {
            Expr? kept = count.Where is BinaryExpr { Op: "and", Right: UnaryExpr { OfAll: true } } both ? both.Left : null;
            if (kept != null || count.Where is UnaryExpr { OfAll: true })
            {
                var (rows, notSo) = (Eval(count with { Where = kept }, ctx), Eval(count, ctx));
                return rows is NumberValue of && notSo is NumberValue fails ? of with { N = of.N - fails.N } : rows as ErrorValue ?? notSo;
            }
        }
        return Eval(sided.Left, ctx);
    }

    // What is said of a `show` after a claim that has nothing to show.
    static string NothingToShow(string claimed, bool named) =>
        $"`show` puts beside the sign what the left of a comparison came to ({{{{ check count(…) = 0 show \"{{}} rows\" }}}}: `0 rows ✓`), and of any(…), none(…) and all(…) how many rows it is so of: `{claimed}` is none of these, and has nothing to show. "
        + $"What is said of it goes in the sentence, and {{{{ check {claimed} }}}} puts its sign there"
        + (named ? $"; {{{{ check {claimed} show label }}}}, its label and its sign" : "");

    // The same, and as briefly as a page puts it beside the sentence that claims it: how many (`5 rows`, `2 元 of 3`).
    // The whole, with where the first of them is, is the finding's (SR264). "✗ (not so of 15 rows, the first at …)" in
    // the middle of a Japanese sentence left the sentence unread (Soro-Lab r99, DESIGN.md §11.363).
    internal (string Said, string Brief)? FailingOf(Formula f)
    {
        if (f.Root is not BinaryExpr { Op: "=", Left: CallExpr { Name: "count" } count, Right: NumberLit { Value: 0 } } all || count.Start != all.Start || count.End != all.End) return null;
        var ctx = new Ctx(null, 0, null, f, null);
        if (Eval(count, ctx) is not NumberValue { N: > 0 and var n }) return null;
        string rowsSaid = $"{n:#,0} {(n == 1 ? "row" : "rows")}";
        string? firstSaid = FirstCounted(count, ctx);
        // (`none(TABLE where …)`, the same count with no condition of `all` in it: those there are, and the question of them,
        // which is what stands between its brackets. Soro-Lab r120, DESIGN.md §11.418.)
        if ((count.Where is BinaryExpr { Op: "and", Right: UnaryExpr last } ? last : count.Where as UnaryExpr) is not { OfAll: true })
        {
            string there = Regex.Replace(f.Text[(f.Text.IndexOf('(', count.Start) + 1)..(count.End - 1)], @"\s+", " ").Trim();
            return ($"there {(n == 1 ? "is" : "are")} {rowsSaid}{(firstSaid is { } one ? ", the first " + one : "")}{(n > 1 && Unreadable(there) == null ? $"; all of them: {there}" : "")}", rowsSaid);
        }
        // (More than the first of them: the question that lists them all. It was written anew from the check, with its
        // condition turned about. Soro-Lab r100, DESIGN.md §11.390.)
        string? asked = ThoseNotSo(f, count);
        // (And how each is seen where it stands, among the lines beside it: `marked 3`, for the rows of a mark, was tried of
        // it. Soro-Lab r113, DESIGN.md §11.409.)
        // (Of rows that are lines of a log: not of a pair's, nor of a table whose rows are a pair's, `table 遅い from
        // jobs`. The rows beside one of those are other jobs, which tell little of it; what is asked next of it is the
        // row itself, which the question after says, or the lines during it. It was said of a pair with a `where` and
        // of a table made from a pair, by the flag of the table. DESIGN.md §11.468.)
        string beside = asked != null && count.Arg is PathExpr { Segs: [NameSeg { Name: var of }] } && FindTable(of) is { } its && CountedAlong(its) is { RowCount: > 0 } along && RowsOf(along).Pair == null && PlaceName(along, 0) != null
            ? $", each with those beside it as `{along.Name} around (…) within 3 rows`" : "";
        string all1 = n > 1 && asked != null ? $"; all of them{beside}: {asked}" : "";
        // (Of a row where an empty cell leaves it untold, neither the condition nor its `not` holds: how many of them.)
        if (asked != null && Evaluate($"count({asked})") is NumberValue { N: var told } && told < n)
            all1 = $"; of {(told == 0 ? "each of them" : $"{n - told:#,0} of them")} an empty cell leaves it untold (keep the rows that hold something, `where … is not empty`, or say what an empty one counts as){(told > 0 ? $"; the others: {asked}" : "")}";
        if (ByKey(count) is var (table, key, kept) && ByKeySaid(count, table, key, kept, rowsSaid, firstSaid, ctx) is var (bySaid, byBrief)) return (bySaid + all1, byBrief);
        return ($"not so of {rowsSaid}{(firstSaid is { } first ? ", the first " + first : "")}{(AtTheirVeryTime(f, count, n) is { Length: > 0 } beside1 ? beside1 : HowFar(f, count, n) is { Length: > 0 } far ? far : JustOutside(f, count, n))}{all1}", rowsSaid);
    }

    // Of an `all(PAIR where A, any(U where C during this))` that is not so of some rows: of how many of them there is such
    // a row just outside it, before it began or after it ended and nearer to it than another row of the pair is, how far the
    // farthest of those is, and the words that take so much on either side. A run of the lines of an error begins at the
    // first of them, and the line that says why is written a millisecond before it, by another level: the claim failed of
    // 14 runs of 44, and only the lines themselves, listed by hand, told that the line meant stood 1 ms before each; the
    // window written then was a guess (`within 10ms`). "Just outside" is by the pair's own rows, with no length of its
    // own: what is nearer to another of them is that one's, or no one's. Soro-Lab r126, DESIGN.md §11.429. Empty: the
    // claim is no such one.
    string JustOutside(Formula f, CallExpr count, decimal failing)
    {
        if (count is not { Arg: PathExpr { Segs: [NameSeg over] }, Where: { } where, By.Count: 0 } || FindTable(over.Name) is not { } asking || PairWritten(asking)?.Decl is not { PairStart: var (start, _, _), PairEnd: var (end, _, _) }
            || (where is BinaryExpr { Op: "and", Right: UnaryExpr { Op: "not" } not } ? not : where as UnaryExpr) is not { Op: "not", Grouped: true, Operand: var condition }
            || condition is not BinaryExpr { Op: ">", Left: CallExpr { Name: "count", Arg: PathExpr { Segs: [NameSeg among] }, Where: { } looking } any, Right: NumberLit { Value: 0 } }
            || FindTable(among.Name) is not { } looked || TimeOf(looked) is not { } theirs) return "";
        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and" } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
        var parts = Each(looking).ToList();
        if (parts.OfType<CallExpr>().Where(ExprParser.OfTime).ToList() is not [{ Name: "during", Args: [PathExpr { Segs: [NameSeg { Name: This }] }] } moment]
            || !f.Slice(any).StartsWith("any(", StringComparison.Ordinal)) return "";
        // (`during this same 元`: the keys are conditions beside it, and are written after it. Of the pair's other rows too.)
        string alike = any.By.Count > 0 ? " same " + string.Join(", ", any.By.Select(BookParser.Said)) : "";
        string pair = BookParser.Said(asking.Name), began = BookParser.Said(start), ended = BookParser.Said(end);
        string Nearest(string side) => $"{(side == "after" ? "first" : "last")}({f.Text[(any.Start + "any(".Length)..moment.Start]}{side} this{f.Text[moment.End..any.End]}.{theirs.Name}";
        Formula before, after, beforeOther, afterOther;
        try
        {
            (before, after) = (ExprParser.Parse($"{began} - {Nearest("before")}"), ExprParser.Parse($"{Nearest("after")} - {ended}"));
            (beforeOther, afterOther) = (ExprParser.Parse($"{began} - last({pair} before this{alike}).{ended}"), ExprParser.Parse($"first({pair} after this{alike}).{began} - {ended}"));
        }
        catch (SyntaxException) { return ""; }
        var ctx = new Ctx(null, 0, null, f, null);
        (bool Told, long? Far) Far(Formula way, int r) => Eval(way.Root, new Ctx(asking, r, null, way, null)) switch
        {
            SpanValue { S: var span } => (true, span.Ticks),
            EmptyValue => (true, null),
            _ => (false, null),
        };
        Note(asking.Rows);
        var (all, has, sides) = (0, 0, new HashSet<string>());
        (long Far, int Row) farthest = (-1, -1);
        for (int r = 0; r < asking.RowCount; r++)
        {
            Alive();
            if (Eval(where, ctx.Inner(asking, r)) is not BoolValue { B: true }) continue;
            var (b, a, ob, oa) = (Far(before, r), Far(after, r), Far(beforeOther, r), Far(afterOther, r));
            if (!(b.Told && a.Told && ob.Told && oa.Told)) return "";
            all++;
            // (Its own: nearer to it than another of the pair on that side is.)
            long? back = b.Far is >= 0 and var nb && !(ob.Far <= 2 * nb) ? nb : null, on = a.Far is >= 0 and var na && !(oa.Far <= 2 * na) ? na : null;
            if ((back ?? on) == null) continue;
            has++;
            bool behind = on == null || back <= on;
            long near = behind ? back!.Value : on!.Value;
            sides.Add(behind ? "before" : "after");
            if (near > farthest.Far) farthest = (near, r);
        }
        if (all == 0 || all != failing) return "";
        if (has == 0) return failing == 1 ? $"; nor is there one just outside it, nearer to it than to another of '{asking.Name}'" : $"; none of them has one just outside it either, nearer to it than to another of '{asking.Name}'";
        var length = new TimeSpan(farthest.Far);
        string far = Format(new SpanValue(length));
        string side = sides.Count == 2 ? "from it" : sides.Contains("before") ? "before it began" : "after it ended";
        string within = length.TotalSeconds < 1 ? $"{Math.Max(1, (long)Math.Ceiling(length.TotalMilliseconds))}ms" : length.TotalMinutes < 1 ? $"{Math.Ceiling(length.TotalSeconds)}s"
            : length.TotalHours < 1 ? $"{Math.Ceiling(length.TotalMinutes)}min" : $"{Math.Ceiling(length.TotalHours)}h";
        string takes = $"`around this within {within}{alike}` takes so much on either side of it";
        if (failing == 1) return $"; there is one just outside it, {far} {side}: {takes}";
        int none = all - has;
        string place = PlaceName(asking, farthest.Row) is { } at ? $" ({at})" : "";
        return $"; just outside it, nearer to it than to another of '{asking.Name}', {(none == 0 ? "each of them has one" : $"{has:#,0} of them {(has == 1 ? "has" : "have")} one and {none:#,0} {(none == 1 ? "has" : "have")} none")}, the farthest {far} {side}{place}: {takes}";
    }

    // Of an `all(T where A, any(U where C after this within W same K))` that is not so of some rows: how far from each the
    // nearest such row is, the length left out, and how many have none at any distance. The length is a guess until the data
    // are asked, and the answer to it was only that the guess was wrong: a session read the lines about the first of them to
    // find that 2min was to be 2min 25s. Soro-Lab r115, DESIGN.md §11.412. So of `within 3 rows`, in rows; and where each has
    // one on the other side of it, how far that is: `before this` was a guess as much as the 3, and the line meant was three
    // below. Soro-Lab r118, DESIGN.md §11.416. Empty: the claim is no such one.
    string HowFar(Formula f, CallExpr count, decimal failing)
    {
        if (count is not { Arg: PathExpr { Segs: [NameSeg over] }, Where: { } where, By.Count: 0 } || FindTable(over.Name) is not { } asking
            || (where is BinaryExpr { Op: "and", Right: UnaryExpr { Op: "not" } not } ? not : where as UnaryExpr) is not { Op: "not", Grouped: true, Operand: var condition }
            || condition is not BinaryExpr { Op: ">", Left: CallExpr { Name: "count", Arg: PathExpr { Segs: [NameSeg among] }, Where: { } looking } any, Right: NumberLit { Value: 0 } }
            || FindTable(among.Name) is not { } looked) return "";
        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and" } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
        var parts = Each(looking).ToList();
        if (parts.OfType<CallExpr>().Where(ExprParser.OfTime).ToList() is not [{ Args: [PathExpr { Segs: [NameSeg { Name: This }] } asks, ..] } moment]) return "";
        bool inRows = moment.Name == ExprParser.RowsFrom;
        string side = inRows ? moment.Side! : moment.Name, within = Regex.Replace(f.Text[asks.End..moment.End], @"\s+", " ").Trim();
        if (inRows) within = Regex.Match(within, @"^within .+? rows?\b").Value;
        if (side is not ("after" or "before" or "around") || !inRows && moment.Args.Count != 2 || !f.Slice(any).StartsWith("any(", StringComparison.Ordinal) || !within.StartsWith("within ", StringComparison.Ordinal)) return "";

        var ctx = new Ctx(null, 0, null, f, null);
        // How far the nearest is on the side asked, and on the other (null: none there); false: it cannot be told.
        Func<int, (bool Told, decimal? Own, decimal? Other)> measured;
        try
        {
            if ((inRows ? RowsAway() : TimeAway()) is not { } way) return "";
            measured = way;
        }
        catch (SyntaxException) { return ""; }
        // (Of rows, how long that is too: the rows of other threads stand between, and the window is then said in time,
        // whose length was the next guess, `within 5min` of rows never 5 seconds apart. Soro-Lab r122, DESIGN.md §11.423.)
        Func<int, (bool Told, decimal? Own, decimal? Other)>? timed = null;
        if (inRows)
            try { timed = TimeAway(); }
            catch (SyntaxException) { }
        string Long(decimal far) => Format(new SpanValue(new TimeSpan((long)far)));
        string Length(decimal far) => inRows ? $"{far:#,0} {(far == 1 ? "row" : "rows")}" : Long(far);

        Note(asking.Rows);
        var (all, has) = (0, 0);
        (decimal Far, int Row) own = (-1, -1), other = (-1, -1), longest = (-1, -1);
        bool eachOther = side != "around";
        for (int r = 0; r < asking.RowCount; r++)
        {
            Alive();
            if (Eval(where, ctx.Inner(asking, r)) is not BoolValue { B: true }) continue;
            var (told, near, beyond) = measured(r);
            if (!told) return "";
            all++;
            if (near is { } n) { has++; if (n > own.Far) own = (n, r); }
            if (timed != null)
            {
                if (timed(r) is not (true, var nearInTime, _)) timed = null;
                else if (nearInTime is { } t && t > longest.Far) longest = (t, r);
            }
            if (beyond is { } o) { if (o > other.Far) other = (o, r); }
            else eachOther = false;
        }
        // (A row an empty cell leaves untold is counted too, and not measured here.)
        if (all == 0 || all != failing) return "";
        int none = all - has;
        string from = side == "around" ? "from" : side;
        string inTime = timed == null || longest.Far < 0 ? "" : failing == 1 ? $", {Long(longest.Far)} in time" : $", in time {Long(longest.Far)}{(longest.Row == own.Row ? "" : At(longest.Row))}";
        string said = failing == 1
            ? has == 0 ? $"; it has none without `{within}` either" : $"; the nearest is {Length(own.Far)} {from} it{inTime}"
            : has == 0 ? $"; none of them has one without `{within}` either"
            : $"; without `{within}`, {(none == 0 ? "each of them has one" : $"{has:#,0} of them {(has == 1 ? "has" : "have")} one and {none:#,0} {(none == 1 ? "has" : "have")} none")}, the farthest {Length(own.Far)} {from} its row{At(own.Row)}{inTime}";
        if (!eachOther || none == 0 && other.Far >= own.Far) return said;
        string away = side == "after" ? "before" : "after";
        return said + (failing == 1 ? $", and {Length(other.Far)} {away} it there is one" : $"; {away} it, each of them has one, the farthest {Length(other.Far)}{At(other.Row)}") + " (`around this` looks on both sides)";

        string At(int row) => PlaceName(asking, row) is { } place ? $" ({place})" : "";

        // In time: the length from the row to the nearest, as a formula says it.
        Func<int, (bool, decimal?, decimal?)>? TimeAway()
        {
            if (TimeOf(looked) is not { } theirs || TimeOf(asking) is not { } its) return null;
            // (`this` of a pair: what is after it is after it ended, what is before it before it began.)
            string Away(string side)
            {
                string ends = side == "after" && PairWritten(asking)?.Decl is { } pair ? pair.PairRun?.End ?? pair.PairEnd?.Name ?? its.Name : its.Name;
                // (Of rows, `within 3 rows same 元`, the keys are the moment's own.)
                string alike = moment.By.Count > 0 ? " same " + string.Join(", ", moment.By.Select(BookParser.Said)) : "";
                string nearest = $"{(side == "after" ? "first" : "last")}({f.Text[(any.Start + "any(".Length)..moment.Start]}{side} this{alike}{f.Text[moment.End..any.End]}.{theirs.Name}";
                return side == "after" ? $"{nearest} - {ends}" : $"{ends} - {nearest}";
            }
            var (on, back) = (ExprParser.Parse(Away("after")), ExprParser.Parse(Away("before")));
            (bool Told, decimal? Far) Far(Formula way, int r) => Eval(way.Root, new Ctx(asking, r, null, way, null)) switch
            {
                SpanValue { S: var span } => (true, span.Ticks),
                EmptyValue => (true, null),
                _ => (false, null),
            };
            return r =>
            {
                var (after, before) = (Far(on, r), Far(back, r));
                return Sides(after.Told && before.Told, after.Far, before.Far);
            };
        }

        // In rows: the places of the rows looked for, along the window each row that asks is in.
        Func<int, (bool, decimal?, decimal?)>? RowsAway()
        {
            var rest = parts.Where(c => !ReferenceEquals(c, moment)).ToList();
            if (any.By.Count > 0 || rest.Any(SaysThis)) return null;
            var along = CountedAlong(looked);
            Note(looked.Rows);
            Note(along.Rows);
            var sought = new bool[along.RowCount];
            for (int r = 0; r < looked.RowCount; r++)
            {
                Alive();
                if (rest.All(c => Chooses(Eval(c, ctx.Inner(looked, r))) is BoolValue { B: true })) sought[RowAlong(looked, r, along)] = true;
            }
            var places = new Dictionary<WindowRows, List<int>>(ReferenceEqualityComparer.Instance);
            // Where the row that asks stands (of a pair, `after` it from its last row, `before` it from its first), and the
            // nearest on that side.
            (bool Told, decimal? Far) Far(string side, int r)
            {
                var asked = new Ctx(asking, r, null, f, null);
                var from = new List<(int Row, bool Itself)>();
                if (RowsToldFrom(asks, moment with { Side = side }, looked, along, asked, from) != null || from is not [var (row, itself)]) return (false, null);
                if (RowsAbout(along, [(row, false)], 0, 0, "around", moment.By, asked, false) is not { Wrong: null, Stretches: [var (window, at, _)] }) return (false, null);
                if (!places.TryGetValue(window, out var there))
                    places[window] = there = [.. Enumerable.Range(0, window.Order.Length).Where(i => sought[window.Order[i]])];
                int own = itself ? 1 : 0;
                if (side == "after")
                {
                    int i = there.BinarySearch(at + 1 - own);
                    if (i < 0) i = ~i;
                    return (true, i < there.Count ? there[i] - at + own : null);
                }
                int k = there.BinarySearch(at - 1 + own);
                if (k < 0) k = ~k - 1;
                return (true, k >= 0 ? at - there[k] + own : null);
            }
            return r =>
            {
                var (after, before) = (Far("after", r), Far("before", r));
                return Sides(after.Told && before.Told, after.Far, before.Far);
            };
        }
        (bool, decimal?, decimal?) Sides(bool told, decimal? after, decimal? before) => side switch
        {
            "after" => (told, after, before),
            "before" => (told, before, after),
            _ => (told, after is { } a && before is { } b ? Math.Min(a, b) : after ?? before, null),
        };
    }
    // Of an `all(T where A, … any(U where C before this within 1s) …)` that is not so of some rows: of how many of them it
    // is so once the rows of U written at the row's very time, on the other side of it (the line under it, for `before`),
    // are taken too, and the words that take them. `before this` goes by the lines of a file within one time, and a log
    // writes a line and what it follows from in either order within a millisecond: the claim failed of 15 rows, each with
    // the line meant just under it, which only the lines themselves (`context`) told. Said here alone: a claim that holds
    // has nothing to be told. Soro-Lab r109, DESIGN.md §11.403. Empty: no such words, or it is so of none of them.
    string AtTheirVeryTime(Formula f, CallExpr count, decimal failing)
    {
        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and" } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
        if (count is not { Arg: PathExpr { Segs: [NameSeg over] }, Where: { } where, By.Count: 0 } || !_tables.TryGetValue(over.Name, out var asking)
            || (where is BinaryExpr { Op: "and", Right: UnaryExpr { Op: "not" } not } ? not : where as UnaryExpr) is not { Op: "not", Grouped: true, Operand: var condition } fails) return "";
        // (The `not` of the `all` is written nowhere: the condition with it, and what the rows are kept by.)
        string failed = $"not ({f.Slice(condition)})" + (ReferenceEquals(fails, where) ? "" : $" and ({f.Slice(((BinaryExpr)where).Left)})");
        foreach (var any in AggregatesIn(condition))
        {
            if (any is not { Name: "count", Arg: PathExpr { Segs: [NameSeg among] }, Where: { } looking } || !_tables.TryGetValue(among.Name, out var looked)) continue;
            var conditions = Each(looking).ToList();
            if (conditions.OfType<CallExpr>().FirstOrDefault(c => c is { IsAggregate: false, Name: "before" or "after", Args: [PathExpr { Segs: [NameSeg { Name: This }] }, not TextLit] }) is not { } moment) continue;
            var rest = conditions.Where(c => !ReferenceEquals(c, moment)).ToList();
            if (rest.Any(SaysThis)) continue;
            string said = f.Slice(moment), wider = $"around this {moment.Name} {f.Slice(moment.Args[1]).Trim()}";
            if (said.Length == 0) continue;
            // (`around` takes the row that asks as well, where it is one of the rows looked among: then it would hold by that
            // row itself, and is not said.)
            var itself = rest.Select(c => $"({f.Slice(c)})").ToList();
            if (!ReferenceEquals(asking, looked) && asking.Find(among.Name) is { Decl.Subset: true }) itself.Add(among.Name);
            bool sameRows = false;
            for (var t = asking; t != null && !sameRows; t = t.Source) sameRows = ReferenceEquals(t, looked);
            if (itself.Count == 0 && sameRows) continue;
            try
            {
                if (itself.Count > 0)
                {
                    var own = ExprParser.Parse($"count({asking.Name} where {string.Join(" and ", itself)} and {failed})");
                    if (Eval(own.Root, new Ctx(null, 0, null, own, null)) is NumberValue { N: > 0 }) continue;
                }
                var taken = ExprParser.Parse(f.Text[..moment.Start] + wider + f.Text[moment.End..]);
                if (taken.Root is not BinaryExpr { Left: CallExpr { Name: "count" } still } || Eval(still, new Ctx(null, 0, null, taken, null)) is not NumberValue { N: var left } || left >= failing) continue;
                decimal so = failing - left;
                return $"; {(so == failing ? (so == 1 ? "it has" : "each of them has") : $"{so:#,0} of them {(so == 1 ? "has" : "have")}")} such a row at its very time, which `{Regex.Replace(said, @"\s+", " ").Trim()}` leaves out (written {(moment.Name == "before" ? "under" : "above")} it, or in another file): `{wider}` takes those too";
            }
            catch (SyntaxException) { }
        }
        return "";
    }

    // The question that lists the rows an `all(TABLE where A, CONDITION)` is not so of: `TABLE where not (CONDITION) and A`
    // (A last: it may end with a time, `after 印`, which nothing goes on from). Null: it cannot be written so.
    static string? ThoseNotSo(Formula f, CallExpr count)
    {
        if (count is not { Arg: PathExpr { Segs: [NameSeg table] }, Where: { } where, By.Count: 0, OfTable: null }) return null;
        var (kept, fails) = where is BinaryExpr { Op: "and", Right: UnaryExpr { Op: "not" } not } both ? (both.Left, not) : (null, where as UnaryExpr);
        if (fails is not { Op: "not", Grouped: true, Operand: var condition }) return null;
        string so = f.Slice(condition).Trim();
        if (so.Length == 0) return null;
        string question = $"{table.Name} where not ({so})";
        if (kept != null)
        {
            // (Not between brackets of its own: it begins where its left side does.)
            static bool Bare(Expr e) => e is BinaryExpr b && b.Start == b.Left.Start;
            static bool Or(Expr e) => Bare(e) && e is BinaryExpr b && (b.Op == "or" || b.Op == "and" && (Or(b.Left) || Or(b.Right)));
            static bool Timed(Expr e) => ExprParser.OfTime(e) || Bare(e) && e is BinaryExpr { Op: "and" } b && (Timed(b.Left) || Timed(b.Right));
            string rest = f.Slice(kept).Trim();
            if (rest.Length == 0 || Or(kept) && Timed(kept)) return null;
            question += Regex.IsMatch(rest, @"^(?:after|before|during|at|around)\b") ? " " + rest : Or(kept) ? $" and ({rest})" : " and " + rest;
        }
        question = Regex.Replace(question, @"\s*\n\s*", " ");
        return Unreadable(question) == null ? question : null;
    }

    // Of `all(T where A, C)` whose condition reads the row it is asked of only by one key, `same K` (`any(失敗 same 元)`: every
    // row of a file holds it or none does): what does not hold is of so many K, not of so many rows, and is said so, with
    // the first of them. "Not so of 3 rows, the first at …" was said of a file with no failure, where every file was meant,
    // and a session wrote twice in five trials that it wanted the claim of each file (Soro-Lab r85 … r92, DESIGN.md
    // §11.353). The table, the key, and A (null: every row). Null: the condition reads the row otherwise, or no key.
    (TableData Table, Column Key, Expr? Kept)? ByKey(CallExpr count)
    {
        if (count is not { Arg: PathExpr { Segs: [NameSeg named] }, Where: { } where, By.Count: 0 } || !_tables.TryGetValue(named.Name, out var table)) return null;
        var (kept, fails) = where is BinaryExpr { Op: "and", Right: UnaryExpr { Op: "not" } not } both ? (both.Left, not) : (null, where as UnaryExpr);
        if (fails is not { Op: "not", Grouped: true, Operand: var condition }) return null;
        string? key = null;
        bool OfTheKey(Expr e)
        {
            switch (e)
            {
                case NumberLit or TextLit or DateLit or DateTimeLit or SpanLit or MonthLit or BoolLit or EmptyLit: return true;
                case UnaryExpr u: return OfTheKey(u.Operand);
                case BinaryExpr b: return OfTheKey(b.Left) && OfTheKey(b.Right);
                case CallExpr { IsAggregate: true, IsWindow: false, By: [var by] } c when !ReadsAsking(c) && (c.Where == null || !SaysThis(c.Where)):
                    if (key != null && key != by) return false;
                    key = by;
                    // (A time said of the row asked, `after 開始`, reads it without `this.`: only times the same for every row.)
                    return c.Where == null || TimesSame(c.Where);
                default: return false;
            }
        }
        bool TimesSame(Expr e) => e switch
        {
            CallExpr { IsAggregate: false, Name: "after" or "before" or "during" or "around" or "at" or ExprParser.RowsFrom } t => t.Args.All(SameForEveryRow),
            CallExpr { IsAggregate: true } => true,
            CallExpr c => c.Args.All(TimesSame),
            UnaryExpr u => TimesSame(u.Operand),
            BinaryExpr b => TimesSame(b.Left) && TimesSame(b.Right),
            _ => true,
        };
        if (!OfTheKey(condition) || key == null || !Valued(table.Find(key)) || table.Find(key) is not { } column) return null;
        return (table, column, kept);
    }

    (string Said, string Brief)? ByKeySaid(CallExpr count, TableData table, Column key, Expr? kept, string rowsSaid, string? firstSaid, Ctx ctx)
    {
        CallExpr Distinct(Expr? where) => new("countDistinct", true, [], new PathExpr([new NameSeg(table.Name), new NameSeg(key.Name)], 0, 0), where, [], null, count.Start, count.End);
        if (Eval(Distinct(count.Where), ctx) is not NumberValue { N: > 0 and var failing } || Eval(Distinct(kept), ctx) is not NumberValue { N: var all }) return null;
        string which = Eval(new CallExpr("first", true, [], count.Arg, count.Where, [], null, count.Start, count.End), ctx) is RowValue row
            && GetCell(Of(row), row.Row, key) is { } held and not ErrorValue ? $" {key.Name} {(held is TextValue { S: var s } ? Lexer.Literal(s) : Format(held))}," : "";
        return ($"not so of {failing:#,0} {key.Name} of {all:#,0} ({rowsSaid}){(firstSaid != null ? $"; the first,{which} {firstSaid}" : "")}", $"{failing:#,0} {key.Name} of {all:#,0}");
    }

    // A claim that nothing is so after (before) a row which is itself the last (first) of those very rows: `count(robot
    // where 発信 = "svc" after 停止後) = 0` with `mark 停止後 = last(robot where 発信 = "svc")`. It holds whatever the data
    // are, and a ✓ stood beside a sentence that nothing bore out. Told by the words: the mark is `last` (`first`) of the
    // same table, and every condition it says is one the count says too. Null of anything else. (Soro-Lab r49,
    // DESIGN.md §11.256.)
    string? Vacuous(Formula f)
    {
        if (OnlyHeldAgainstItsOwn(f) is { } same) return same;
        var root = f.Root is UnaryExpr { Op: "not", Operand: var inner } ? inner : f.Root;
        if (root is not BinaryExpr { Op: "=" or ">" } claim) return null;
        var count = claim.Left as CallExpr ?? claim.Right as CallExpr;
        if (count is not { Name: "count", IsAggregate: true, Arg: PathExpr { Segs: [NameSeg table] }, Where: not null, By.Count: 0 }
            || (ReferenceEquals(count, claim.Left) ? claim.Right : claim.Left) is not NumberLit { Value: 0 }
            || (claim.Op == ">") != (f.Root is UnaryExpr)) return null;
        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and", Grouped: false } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
        static string Said(Formula of, Expr e) => Regex.Replace(of.Slice(e), @"\s+", " ").Trim();
        var conditions = Each(count.Where).ToList();
        // (The row it is after or before, as a mark of it, `before 入替の始め`, or written in place, `before first(稼働 where
        // …)`; and the same said by the table's time held against that row's, `開始 < first(稼働 where …).開始`, which a
        // check of the first of some rows had written so, and was a ✓. Soro-Lab r80.)
        var time = _tables.TryGetValue(table.Name, out var asked) ? TimeOf(asked)?.Name : null;
        foreach (var condition in conditions)
        {
            string? word = null;
            Expr? row = null;
            if (condition is CallExpr { Name: "after" or "before", IsAggregate: false, Args: [var at] } moment) (word, row) = (moment.Name, at);
            else if (time != null && condition is BinaryExpr { Op: "<" or ">", Grouped: false } compared)
            {
                // (Strictly: `<=` holds of the first row itself, and the claim is not of nothing.)
                if (compared.Left is PathExpr { Segs: [NameSeg own] } && own.Name == time && OfRow(compared.Right, time) is { } right)
                    (word, row) = (compared.Op == "<" ? "before" : "after", right);
                else if (compared.Right is PathExpr { Segs: [NameSeg own2] } && own2.Name == time && OfRow(compared.Left, time) is { } left)
                    (word, row) = (compared.Op == "<" ? "after" : "before", left);
            }
            if (word == null || row == null) continue;
            string said, by;
            Formula theirs;
            CallExpr named;
            if (row is PathExpr { Segs: [NameSeg mark] })
            {
                if (Decl.Values.FirstOrDefault(v => v.Name == mark.Name)?.Formula is not { Root: CallExpr markOf } markFormula) continue;
                (said, theirs, named) = ($"'{mark.Name}'", markFormula, markOf);
            }
            else if (row is CallExpr inPlace) (said, theirs, named) = ($"`{Said(f, inPlace)}`", f, inPlace);
            else continue;
            if (named is not { IsAggregate: true, Arg: PathExpr { Segs: [NameSeg of] }, By.Count: 0, Sort: null, Extreme: false }
                || named.Name != (word == "after" ? "last" : "first") || of.Name != table.Name) continue;
            var others = conditions.Where(c => !ReferenceEquals(c, condition)).Select(c => Said(f, c)).ToHashSet();
            if (named.Where != null && !Each(named.Where).All(c => others.Contains(Said(theirs, c)))) continue;
            string kept = named.Where == null ? "" : $" that `{Said(theirs, named.Where)}` keeps";
            by = condition is BinaryExpr ? $" (`{Said(f, condition)}` is `{word}` it, said by the time)" : "";
            return $"holds whatever the data are: {said} is the {named.Name} row of '{table.Name}'{kept}, so none of those rows is {word} it{by}. "
                + $"To say that nothing of the kind was written {word} something happened, name the row where that happened (the {(word == "after" ? "last line of a shutdown, or the next start" : "first line of it")}) and say `{word}` that";
        }
        return null;

        // (`入替の始め.開始`, `first(稼働 where …).開始`: the row, of a column by the name of the table's time.)
        static Expr? OfRow(Expr e, string time) => e switch
        {
            PathExpr { Segs: [NameSeg mark, NameSeg column] } when column.Name == time => new PathExpr([mark], e.Start, e.End),
            MemberExpr { Of: CallExpr call, Names: [var column] } when column == time => call,
            _ => null,
        };
    }

    // `only(失敗.時刻.date) = min(失敗.時刻).date`: `only` comes to a value where the rows hold one, and then the least, the
    // greatest, the first and the last of them are that one; where they hold two it is an error (SR307), held against
    // whatever. The `=` is never false, and a ✓ stood beside a sentence whose claim was `only` alone. (With no rows both are
    // empty, and equal.) Told by the words: the same rows, by the same conditions, of the same column, its parts (`.date`)
    // said within the brackets or after them. Null of anything else. Soro-Lab r109, DESIGN.md §11.403.
    static string? OnlyHeldAgainstItsOwn(Formula f)
    {
        if (f.Root is not BinaryExpr { Op: "=" or ">=" or "<=" } claim) return null;
        static string Plain(string text) => Regex.Replace(text, @"\s+", " ").Trim();
        // (What it is of, with the parts after the brackets put to the column; and the conditions as they are written.)
        (string Name, string Of, string With, string Call)? Read(Expr e)
        {
            var (call, parts) = e is MemberExpr { Of: CallExpr inner } m ? (inner, string.Concat(m.Names.Select(n => "." + n))) : (e as CallExpr, "");
            if (call is not { IsAggregate: true, IsWindow: false, Name: "only" or "min" or "max" or "first" or "last", Arg: PathExpr { Segs.Count: > 1 } arg }) return null;
            string written = f.Slice(call), of = f.Slice(arg);
            if (!written.StartsWith(call.Name, StringComparison.Ordinal) || of.Length == 0 || !written.EndsWith(')')) return null;
            string within = written[call.Name.Length..].TrimStart();
            if (within.Length < 2 || within[0] != '(' || !(within = within[1..^1].Trim()).StartsWith(of, StringComparison.Ordinal)) return null;
            return (call.Name, Plain(of) + parts, Plain(within[of.Length..]), Plain(written));
        }
        if (Read(claim.Left) is not { } left || Read(claim.Right) is not { } right || left.Of != right.Of || left.With != right.With) return null;
        if ((left.Name == "only") == (right.Name == "only")) return null;
        string only = (left.Name == "only" ? left : right).Call, other = Plain(f.Slice(left.Name == "only" ? claim.Right : claim.Left));
        return $"holds whatever the data are: `{only}` is a value only where those rows hold one, and `{other}` is then that one; where they hold two it is an error (SR307), whatever it is held against. "
            + $"The claim is that there is one: `check countDistinct{only["only".Length..]} = 1`, or in a page the value itself, `{{{{ {only} }}}}`";
    }

    // A claim every table of which is one whose files are not there (`table robot? from …` in a folder with no such
    // log, and what is made from such alone: a pair, a pivot, a mark of their rows): it holds of no rows, "not one
    // timeout while the service ran" of a case that sent no log of the service, and a ✓ by it says the logs bore it
    // out. What it is of, and that there is no file of it; null of a claim that reads any rows there are, and of one
    // that names no table. `under`: the table a check is written under. DESIGN.md §11.283.
    string? OfNoLog(Formula f, TableData? under) => NoLog(f, under, partly: false);

    // A claim some of whose tables are such, and not all: it holds, of the rows there are, and of the others it says
    // nothing, `count(robot where …) + count(helm where …) = 0` of a case that sent no log of helm. Said as a claim
    // that may say less than it is meant to (SR282, `✓?`). Null of any other.
    string? PartlyOfNoLog(Formula f, TableData? under) => NoLog(f, under, partly: true);

    // (What escaped it, and was a ✓: a check written under a table of no file, asked of no row whatever it reads; a
    // table of several sources kept to the one that is not there, `count(全体 where 元 = "helm") = 0`; a claim of two
    // tables, one of them not there; a `fit` of such a table; and a column of the rows it goes over that counts such a
    // table, `all(稼働, 接続失敗数 = 0)` with `col 接続失敗数 = count(robot where … during this)`. Code review of
    // 2026-12-17, E; DESIGN.md §11.292.)
    string? NoLog(Formula f, TableData? under, bool partly)
    {
        static string Quoted(IEnumerable<string> names) => string.Join(", ", names.Select(n => $"'{n}'"));
        static string MayNotBe(List<string> files) => $"(a table of files that may not be there, `table {files[0]}? from …`)";
        var lacking = new List<string>();
        // (Under a table with no rows for want of its files: asked of each of its rows, of none.)
        if (under != null && NoFiles(under, lacking, 0))
        {
            if (partly) return null;
            var missing = lacking.Distinct().ToList();
            return $"is asked of each row of '{under.Name}', {(missing is [var one] && one == under.Name ? "of which this folder holds no file" : $"and this folder holds no file of {Quoted(missing)}")}"
                + $" {MayNotBe(missing)}: it is asked of no row, and says nothing of this case";
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var followed = new HashSet<Formula>(ReferenceEqualityComparer.Instance);
        var read = new List<TableData>();
        var unfollowed = new List<TableData>();
        void Table(TableData t) { if (!read.Contains(t)) read.Add(t); }
        // (A column of the rows gone over that is calculated: what it goes over in turn.)
        void Column(TableData t, string name)
        {
            if (t.Lookup(name)?.Decl?.Formula is { } formula && followed.Count < 64 && followed.Add(formula)) Of(formula.Root, t);
        }
        // (The tables whose rows it goes over: of an aggregate, the one it is of, not those its condition asks about.
        // `count(robot where … after first(oidc)) = 0` goes over the rows of robot, and of none it is nought whatever
        // oidc holds; `all(稼働, any(全体 where …))` over those of 稼働.)
        void Named(string name)
        {
            if (!seen.Add(name)) return;
            if (_tables.TryGetValue(name, out var t)) Table(t);
            else if (Decl.Values.FirstOrDefault(v => v.Name == name)?.Formula is { } named) Of(named.Root, null);
            else if (Decl.Fits.FirstOrDefault(x => x.Name == name) is { } fit && _tables.TryGetValue(fit.Source, out var fitted)) Table(fitted);
        }
        void Of(Expr? e, TableData? rows)
        {
            switch (e)
            {
                case PathExpr { Segs: [NameSeg head, ..] } p:
                    if (rows?.Lookup(head.Name) != null) { Column(rows, head.Name); break; }
                    Named(head.Name);
                    if (p.Segs is [_, NameSeg column, ..] && _tables.TryGetValue(head.Name, out var its)) Column(its, column.Name);
                    break;
                case UnaryExpr u: Of(u.Operand, rows); break;
                case MemberExpr m: Of(m.Of, rows); break;
                case BinaryExpr b: Of(b.Left, rows); Of(b.Right, rows); break;
                case CallExpr { IsAggregate: true, Arg: PathExpr { Segs: [NameSeg table, ..] } arg } c when _tables.TryGetValue(table.Name, out var over):
                    // (Kept to some of its sources by the condition: the rows of those.)
                    if (KeptSources(over, c.Where) is { Count: > 0 } kept) foreach (var one in kept) Table(one);
                    else
                    {
                        Table(over);
                        // (It says which sources, in a way not followed: `元 = this.元`, an aggregate within.)
                        if (c.Where != null && SaysSource(over, c.Where)) unfollowed.Add(over);
                    }
                    if (arg.Segs is [_, NameSeg counted, ..]) Column(over, counted.Name);
                    if (c.Where != null) foreach (var name in Names(c.Where)) Column(over, name);
                    foreach (var a in c.Args) foreach (var name in Names(a)) Column(over, name);
                    break;
                case CallExpr { IsAggregate: true, Arg: not null } c: Of(c.Arg, rows); break;
                case CallExpr c: foreach (var a in c.Args) Of(a, rows); break;
            }
        }
        Of(f.Root, under);
        var gone = new List<TableData>();
        // (A table of several some of whose sources have no files, gone over by what is not told to keep to those that
        // have: of the others it says nothing, as a claim of two tables one of which is not there. It was a ✓ whatever
        // way the condition had of keeping to sources that it could not be followed by (`this.`, an aggregate within):
        // what cannot be followed is `✓?`, not a plain ✓. Code review of 2026-12-21, 9; the brief's 4-1.)
        bool some = false;
        foreach (var t in read)
        {
            var theirs = new List<string>();
            if (NoFiles(t, theirs, 0))
            {
                gone.Add(t);
                lacking.AddRange(theirs);
                continue;
            }
            // (Of all its sources, with nothing said of which: what it says holds of the rows there are, a ✓ as ever.
            // Kept to some, by a `where` of its own or of the aggregate, in a way not followed: `✓?`.)
            var among = unfollowed.Contains(t) ? t
                : t.Decl.SourceTable is { } made && _tables.TryGetValue(made, out var whole) && t.Decl.Where?.Root is { } own && KeptSources(whole, own) == null && SaysSource(whole, own) ? whole
                : null;
            if (among == null) continue;
            foreach (var part in among.Decl.Parts.Where(p => !p.IsFile))
                if (_tables.TryGetValue(part.Source, out var lacked) && !ReferenceEquals(lacked, among) && NoFiles(lacked, theirs, 1))
                {
                    some = true;
                    if (!gone.Contains(lacked)) gone.Add(lacked);
                }
            lacking.AddRange(theirs);
        }
        if (some)
        {
            if (!partly) return null;
            var missing = lacking.Distinct().ToList();
            return $"it is of {Quoted(read.Select(t => t.Name).Distinct())}, and this folder holds no file of {Quoted(missing)} {MayNotBe(missing)}: of {Quoted(gone.Select(t => t.Name).Distinct())} it goes over no rows, and of that it says nothing of this case";
        }
        if (gone.Count == 0 || partly == (gone.Count == read.Count)) return null;
        var files = lacking.Distinct().ToList();
        var of = read.Select(t => t.Name).Distinct().ToList();
        if (partly)
            return $"it is of {Quoted(of)}, and this folder holds no file of {Quoted(files)} {MayNotBe(files)}: of {Quoted(gone.Select(t => t.Name).Distinct())} it goes over no rows, and of that it says nothing of this case";
        return (of.SequenceEqual(files) ? $"is of {Quoted(of)}, of which this folder holds no file" : $"is of {Quoted(of)}, and this folder holds no file of {Quoted(files)}")
            + $" {MayNotBe(files)}: it holds of no rows, and says nothing of this case";
    }

    // The sources a condition keeps a table of several to, by what it says of `source()` (or of a column that is it,
    // `元 = "helm"`): `=`, `!=`, `in (…)` and `not in (…)` (read as `=` with `or`, and `not`), `and`, `or`. Their
    // tables; null: it may keep any (it says nothing of the source, or what it says is not told so). Only the first
    // kind of these was told once, `元 = "helm"` alone or with `and`; `元 != "robot"`, `元 in ("helm")` kept to the
    // source that was not there were a ✓. Code review of 2026-12-21, 9. (The method is below SaysSource.)
    //
    // Whether a condition says anything of the source of the rows of a table of several: `source()`, or a column that is
    // it, anywhere in it.
    bool SaysSource(TableData t, Expr where)
    {
        bool Of(Expr? e) => e switch
        {
            CallExpr { Name: "source", IsAggregate: false } => true,
            PathExpr p => p.Segs.OfType<NameSeg>().Any(s => t.Lookup(s.Name)?.Decl?.Formula?.Root is CallExpr { Name: "source", IsAggregate: false }),
            UnaryExpr u => Of(u.Operand),
            MemberExpr m => Of(m.Of),
            BinaryExpr b => Of(b.Left) || Of(b.Right),
            CallExpr c => c.Args.Any(Of) || Of(c.Arg) || Of(c.Where),
            _ => false,
        };
        return t.Decl.Parts.Count > 0 && Of(where);
    }

    // (The sources a condition keeps: see above.)
    List<TableData>? KeptSources(TableData t, Expr? where)
    {
        if (where == null || t.Decl.Parts.Count == 0) return null;
        var all = t.Decl.Parts.Where(p => !p.IsFile && p.Alias != null).Select(p => p.Alias!).ToHashSet(StringComparer.Ordinal);
        bool OfSource(Expr e) => e is CallExpr { Name: "source", IsAggregate: false }
            || e is PathExpr { Segs: [NameSeg column] } && t.Lookup(column.Name)?.Decl?.Formula?.Root is CallExpr { Name: "source", IsAggregate: false };
        int depth = 0;
        // (What it keeps, and whether that is all it says: `not` turns only what is so.)
        (HashSet<string>? Kept, bool Exact) Of(Expr e)
        {
            switch (e)
            {
                case BinaryExpr { Op: "=" or "!=" } same:
                {
                    var (said, name) = same.Right is TextLit right ? (same.Left, right.Value) : same.Left is TextLit left ? (same.Right, left.Value) : (null, null);
                    if (said == null || !OfSource(said)) return (null, false);
                    var one = all.Contains(name!) ? new HashSet<string>(StringComparer.Ordinal) { name! } : [];
                    return (same.Op == "=" ? one : [.. all.Except(one)], true);
                }
                case BinaryExpr { Op: "and" } both:
                {
                    var (l, le) = Of(both.Left);
                    var (r, re) = Of(both.Right);
                    if (l == null) return (r, false);
                    if (r == null) return (l, false);
                    return ([.. l.Intersect(r)], le && re);
                }
                case BinaryExpr { Op: "or" } either:
                {
                    var (l, le) = Of(either.Left);
                    var (r, re) = Of(either.Right);
                    return l == null || r == null ? (null, false) : ([.. l.Union(r)], le && re);
                }
                case UnaryExpr { Op: "not" } not:
                {
                    var (k, exact) = Of(not.Operand);
                    return k != null && exact ? ([.. all.Except(k)], true) : (null, false);
                }
                // (A column of the condition, a subset's, `where 部分`, or one of true and false: what its formula says.)
                case PathExpr { Segs: [NameSeg named] } when depth < 8 && t.Lookup(named.Name)?.Decl?.Formula?.Root is { } cond:
                {
                    depth++;
                    try { return Of(cond); }
                    finally { depth--; }
                }
                default: return (null, false);
            }
        }
        if (Of(where).Kept is not { } names) return null;
        return [.. t.Decl.Parts.Where(p => !p.IsFile && p.Alias != null && names.Contains(p.Alias)).Select(p => _tables.GetValueOrDefault(p.Source)).OfType<TableData>()];
    }

    // Whether a table has no rows because the files it is of are not there: a table that says they may not be and
    // found none, or one made from such tables alone. `lacking`: those tables of files.
    bool NoFiles(TableData t, List<string> lacking, int depth)
    {
        if (depth > 16) return false;
        if (t.Decl.SourceFile != null && t.Decl.LinesOf == null)
        {
            if (!t.Decl.MayBeAbsent || t.Files.Count > 0) return false;
            lacking.Add(t.Name);
            return true;
        }
        var from = new List<string>();
        if (t.Decl.LinesOf is { } lines) from.Add(lines);
        // (Made from a table of several, kept by its own `where` to some of its sources: of those. A table, a pivot or a
        // subset kept to a source that is not there was counted of the table of all, and its claim was a ✓. Code
        // review of 2026-12-21, 9.)
        else if (t.Decl.SourceTable is { } source && _tables.TryGetValue(source, out var made) && KeptSources(made, t.Decl.Where?.Root) is { Count: > 0 } kept)
            return kept.All(one => !ReferenceEquals(one, t) && NoFiles(one, lacking, depth + 1));
        else if (t.Decl.SourceTable is { } source2) from.Add(source2);
        from.AddRange(t.Decl.Parts.Where(p => !p.IsFile).Select(p => p.Source));
        if (from.Count == 0 || t.Decl.Parts.Any(p => p.IsFile)) return false;
        return from.All(name => _tables.TryGetValue(name, out var of) && !ReferenceEquals(of, t) && NoFiles(of, lacking, depth + 1));
    }

    // A claim that something was written within a while of where a row that is a time (of a pair, of a pivot) begins or
    // ends, `all(稼働, any(全体 where 元 = "studio" before this.開始 within 1min))`, where the rows it looks among come
    // closer to one another than that while as a rule: it holds wherever they were being written at all, of any row
    // of them, and the sentence beside it may say that they began then ("the service came up right after Studio was
    // started"). A ✓ stood by the weaker claim in two trials running, the handbook's warning of this very example read
    // both times. Told by the data, not by the sentence: the claim with `runStart(…)` in it looks among rows far
    // apart, and so does one that names a line by its words; of those nothing is said. Null of anything else.
    // `under`: the table a check is written under (its rows ask); null at the margin and in a page, where the rows
    // that ask are those of `all(TABLE, …)`, `count(TABLE where …)`. (Soro-Lab r54 and r55, DESIGN.md §11.281.)
    string? AnyRowDoes(Formula f, TableData? under)
    {
        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and" } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
        // (The aggregates of an expression, not those within them.)
        static IEnumerable<CallExpr> Aggregates(Expr? e) => e switch
        {
            CallExpr { IsAggregate: true } c => [c],
            CallExpr c => c.Args.SelectMany(Aggregates),
            UnaryExpr u => Aggregates(u.Operand),
            BinaryExpr b => Aggregates(b.Left).Concat(Aggregates(b.Right)),
            MemberExpr m => Aggregates(m.Of),
            _ => [],
        };
        // (The names an expression says alone, outside its aggregates.)
        static IEnumerable<string> Alone(Expr? e) => e switch
        {
            PathExpr { Segs: [NameSeg name] } => [name.Name],
            CallExpr { IsAggregate: false } c => c.Args.SelectMany(Alone),
            UnaryExpr u => Alone(u.Operand),
            BinaryExpr b => Alone(b.Left).Concat(Alone(b.Right)),
            _ => [],
        };
        // What is claimed of each row that asks: the aggregates written there, and those of the columns of that row
        // said there by name, `all(稼働, Studioの起動直後)` with `col Studioの起動直後 = any(…)` under 稼働. (A long
        // claim is written so, its inner part a column, as the handbook has it: and written so, the weaker claim was
        // told nothing and got its ✓. Soro-Lab r59, DESIGN.md §11.291.)
        IEnumerable<(TableData Asking, CallExpr Of, Formula In, string? Column)> Claimed(Expr? e, Formula of, TableData asking, string? column, int depth)
        {
            foreach (var a in Aggregates(e)) yield return (asking, a, of, column);
            if (depth >= 4) yield break;
            foreach (string name in Alone(e).Distinct())
                if (asking.Find(name) is { Decl: { Formula: { } inner, ByPart: null } } named)
                    foreach (var deeper in Claimed(inner.Root, inner, asking, column ?? named.Name, depth + 1)) yield return deeper;
        }
        var asked = new List<(TableData Asking, CallExpr Of, Formula In, string? Column)>();
        if (under != null) asked.AddRange(Claimed(f.Root, f, under, null, 0));
        else
            foreach (var over in Aggregates(f.Root))
                if (over is { Arg: PathExpr { Segs: [NameSeg rows] }, Where: not null } && _tables.TryGetValue(rows.Name, out var asking))
                    asked.AddRange(Claimed(over.Where, f, asking, null, 0));
        foreach (var (asking, any, written, column) in asked)
        {
            f = written;
            if (any is not { Name: "count", Arg: PathExpr { Segs: [NameSeg among] }, Where: not null, By.Count: 0 } || !_tables.TryGetValue(among.Name, out var looked)) continue;
            if (asking.RowCount == 0 || looked.RowCount == 0 || !RowsOf(asking).Spans || TimeOf(looked) is not { } time) continue;
            var conditions = Each(any.Where).ToList();
            var near = conditions.OfType<CallExpr>().Where(c => c is { IsAggregate: false, Name: "after" or "before" or "around" or "during" or "at" }).ToList();
            if (near is not [{ Name: not ("during" or "at"), Args: [PathExpr { Segs: [NameSeg { Name: This }, ..] } end, var within and not TextLit] } moment]) continue;
            var rest = conditions.Where(c => !ReferenceEquals(c, moment)).ToList();
            if (rest.Any(SaysThis)) continue;
            // (Where the row that asks begins or ends: its first moment or its last, or the row itself.)
            var ctx = RowCtx(asking, 0, f, null).Asked();
            if (Held(asking, 0, out _) is not var (began, over) || Eval(within, ctx) is not SpanValue { S: var span } || span <= TimeSpan.Zero) continue;
            var said = Eval(end, ctx);
            if (!(said is RowValue || Moment(said) is { Ticks: var at } && (at == began || at == over - 1))) continue;
            // (How far apart the rows looked among are as a rule, and whether there are enough of them to have one.)
            string kept = string.Join(" and ", rest.Select(c => $"({f.Slice(c)})"));
            Formula apart, many;
            try
            {
                apart = ExprParser.Parse(kept.Length == 0 ? $"median({time.Name} - prev({time.Name}))" : $"median({time.Name} - prev({time.Name} where {kept}) where {kept})");
                many = ExprParser.Parse(kept.Length == 0 ? "count()" : $"count(where {kept})");
            }
            catch (SyntaxException) { continue; }
            if (Eval(many.Root, RowCtx(looked, 0, many, null)) is not NumberValue { N: >= 20 }
                || Eval(apart.Root, RowCtx(looked, 0, apart, null)) is not SpanValue { S: var usual } || usual > span) continue;
            return $"`{Regex.Replace(f.Slice(any), @"\s+", " ").Trim()}`{(column == null ? "" : $" (the column '{column}' of '{asking.Name}')")} holds wherever those rows of '{looked.Name}' were being written at all: they come {SpanSaid(usual)} apart as a rule, closer than the {SpanSaid(span)} it looks within. "
                + $"If the sentence is that they began just then (a start, not any line), say the first row of a run in the condition: `and runStart({time.Name} gap usual)`, with `by` the column that tells the writers where there are several; that they stopped then, `runEnd(…)`";
        }
        return null;
    }

    // Of a check at the margin that nothing is so, `count(TABLE where …) = 0` (or the sum of several), which does not
    // hold: where the first of the rows it counted is, and what that row says. (The count alone, 22, said that the
    // check failed and not why: the rows were what a service wrote as it stopped, after the row marked as its stop,
    // and another question had to be asked to see one. Soro-Lab r47, DESIGN.md §11.252.) Null of anything else.
    string? FirstOfCounted(Formula f)
    {
        if (f.Root is not BinaryExpr { Op: "=" } nought) return null;
        var sum = nought.Right is NumberLit { Value: 0 } ? nought.Left : nought.Left is NumberLit { Value: 0 } ? nought.Right : null;
        if (sum == null) return RowsNotOfBoth(f);
        var counts = new List<CallExpr>();
        bool Terms(Expr e)
        {
            if (e is BinaryExpr { Op: "+" } plus) return Terms(plus.Left) && Terms(plus.Right);
            if (e is not CallExpr { Name: "count" } count) return false;
            counts.Add(count);
            return true;
        }
        if (!Terms(sum)) return null;
        var ctx = new Ctx(null, 0, null, f, null);
        foreach (var count in counts)
            if (Eval(count, ctx) is NumberValue { N: > 0 } && FirstCounted(count, ctx) is { } first)
                return $"the first{(counts.Count > 1 ? $" of `{f.Slice(count)}`" : "")} {first}{AfterALine(count, ctx, f)}";
        return null;
    }

    // Of a count that was to be nought `after MARK`, MARK one line of a log: how long after that line the first row
    // counted was written, and how the end of what the line began is said. (The line marked was where a service began
    // to stop, the 22 rows counted were the rest of its stopping, and the claim was that nothing came after: the mark
    // was to be the last of those lines, or the claim `after` the run they are in. Stumbled on in Soro-Lab r47 and
    // again in r52, the handbook's word on it read both times. DESIGN.md §11.275.) Empty of anything else.
    string AfterALine(CallExpr count, Ctx ctx, Formula f)
    {
        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and" } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
        if (count.Where == null) return "";
        foreach (var said in Each(count.Where).OfType<CallExpr>())
        {
            if (said is not { Name: "after", IsAggregate: false, Args: [var than] }) continue;
            if (Eval(than, ctx.Asked()) is not RowValue mark || Of(mark) is not { } of || RowsOf(of).Spans) continue;
            if (TimeOf(of) is not { } theirs || Moment(Read(of, mark.Row, theirs)) is not { } then) continue;
            if (Eval(new CallExpr("first", true, count.Args, count.Arg, count.Where, count.By, count.Sort, count.Start, count.End) { ByOf = count.ByOf }, ctx) is not RowValue row
                || Of(row) is not { } counted || TimeOf(counted) is not { } time || Moment(Read(counted, row.Row, time)) is not { } at) continue;
            string name = f.Slice(than).Trim();
            return $", {SpanSaid(at - then)} after the line '{name}' is: if that is still of what the line began (a service stopping), `after` is to be said of where it ends, or of the run the line is in: a row of a pair or of a pivot is a time, and `after` it is after its end (after first(RUNS at {name}), RUNS a pivot with `rows stretch = runs(time gap 10min)`)";
        }
        return "";
    }

    // The aggregates of an expression, and those within what they are of.
    static IEnumerable<CallExpr> AggregatesIn(Expr? e) => e switch
    {
        CallExpr { IsAggregate: true } c => new[] { c }.Concat(AggregatesIn(c.Arg)).Concat(c.Args.SelectMany(AggregatesIn)),
        CallExpr c => c.Args.SelectMany(AggregatesIn),
        UnaryExpr u => AggregatesIn(u.Operand),
        BinaryExpr b => AggregatesIn(b.Left).Concat(AggregatesIn(b.Right)),
        MemberExpr m => AggregatesIn(m.Of),
        _ => [],
    };

    // Of the aggregates of a formula that look `after MARK` or `before MARK`, MARK one row of a log (not of a pair or a
    // pivot, which is a time of its own): the rows the rest of the condition keeps that were written at the very time of
    // that row (its second, where the log writes no finer). They are neither before it nor after it (§11.275: `before`,
    // `at`, `after` share the time out), and a count `after 最初の在庫失敗 within 30min` left out the 91 lines written in
    // the second the first one was, which the sentence beside it counted. Three trials came on it, each by two numbers
    // that did not agree (Soro-Lab r62, r64, r66; DESIGN.md §11.300). What is said, one for each such aggregate; nothing
    // where there are none.
    internal IEnumerable<string> SameMoments(Formula f)
    {
        static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and" } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
        static string Said(Formula of, Expr e) => Regex.Replace(of.Slice(e), @"\s+", " ").Trim();
        var ctx = new Ctx(null, 0, null, f, null);
        var told = new List<string>();
        foreach (var agg in AggregatesIn(f.Root))
        {
            if (agg is not { Arg: PathExpr { Segs: [NameSeg among, ..] }, Where: not null, By.Count: 0 } || !_tables.TryGetValue(among.Name, out var looked)) continue;
            var conditions = Each(agg.Where).ToList();
            foreach (var said in conditions.OfType<CallExpr>())
            {
                if (said is not { Name: "after" or "before", IsAggregate: false, Args: [var than, ..] } || SaysThis(than)) continue;
                if (Eval(than, ctx.Asked()) is not RowValue mark || Of(mark) is not { } of || RowsOf(of).Spans) continue;
                if (TimeOf(of) is not { } theirs || Moment(Read(of, mark.Row, theirs)) is not { } then) continue;
                var rest = conditions.Where(c => !ReferenceEquals(c, said)).ToList();
                if (rest.Any(SaysThis)) continue;
                string kept = string.Join(" and ", rest.Select(c => $"({Said(f, c)})")), name = Said(f, than);
                // (Of those of its very time, the rows of its own file are after it or before it by their lines (LineAnchor):
                // what is left out is of other files, whose order against it is not known.)
                if (RowPlace(of, mark.Row) is not { } line || TimeOf(looked) is not { } time) continue;
                Formula? keeps = null;
                try { if (kept.Length > 0) keeps = ExprParser.Parse(kept); }
                catch (SyntaxException) { continue; }
                // (The rows of that time, found among the rows in the order of their times, as the fast ways find them: a
                // log of a million rows was read through once for each such aggregate. Each row read, where the times
                // cannot be put so.)
                IEnumerable<int> sameTime;
                if (TicksOf(looked, time, out _) is { } ticks && InTimeOrder(looked, ticks) is var (inOrder, byTime))
                {
                    int from = Upto(inOrder, then.Ticks), past = Past(inOrder, then.Ticks);
                    sameTime = new ArraySegment<int>(byTime, from, past - from);
                }
                else sameTime = Enumerable.Range(0, looked.RowCount).Where(r => Moment(Read(looked, r, time)) == then);
                int n = 0;
                foreach (int r in sameTime)
                {
                    if (RowPlace(looked, r) is { } its && PathComparer.Equals(its.File, line.File)) continue;
                    if (keeps != null && Eval(keeps.Root, RowCtx(looked, r, keeps, null)) is not BoolValue { B: true }) continue;
                    n++;
                }
                if (n <= 0) continue;
                string at = then.ToString(then.Millisecond > 0 ? "yyyy-MM-dd HH:mm:ss.fff" : "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                string within = said.Args is [_, var span] ? Said(f, span) : "";
                string with = within.Length == 0
                    ? $"they are `at {name}`: `{(kept.Length == 0 ? $"count({among.Name} at {name})" : $"count({among.Name} where {kept} at {name})")}` counts them"
                    : said.Name == "after" ? $"to count them in, `around {name} after {within}`" : $"to count them in, `around {name} before {within}`";
                told.Add($"`{Said(f, agg)}` leaves out {n:#,0} {(n == 1 ? "row" : "rows")} of '{looked.Name}'{(kept.Length == 0 ? "" : $" that {string.Join(" and ", rest.Select(c => $"`{Said(f, c)}`"))} keeps")}, written in other files at the very time of '{name}' ({at}): "
                    + $"which was written first is not known, and {(n == 1 ? "it is" : "they are")} neither before it nor after it (the rows of its own file are, by their lines); {with}");
            }
        }
        return told;
    }

    // The first row a count counted: `at Robot.log:75117 (Application is shutting down...)`, by its place and the
    // longest of its texts that is of words (its first line; what a row of a log says: an id of a trace is longer and
    // has no space in it), or `row "A-3"` by its key. Null: no row. (Read inside the check: what it reads is noted
    // to the check, which is made again when the row changes.)
    string? FirstCounted(CallExpr count, Ctx ctx)
    {
        if (Eval(new CallExpr("first", true, count.Args, count.Arg, count.Where, count.By, count.Sort, count.Start, count.End) { ByOf = count.ByOf }, ctx) is not RowValue row) return null;
        return RowSaid(Of(row), row.Row);
    }

    /// <summary>A row by where it is and what it says: `at Robot.log:75117 (Application is shutting down...)`, `row "A-3"`.</summary>
    internal string RowSaid(TableData of, int row)
    {
        if (PlaceName(of, row) is not { } place) return $"row {Quote(RowLabel(of, row))}";
        string said = "";
        bool words = false;
        // (Which columns it went over is read too: a column taken away left its words in the check's message, which was
        // not made again. Random edits 476, DESIGN.md §11.349.)
        foreach (var c in ShownOf(of))
            if (Read(of, row, c) is TextValue text && Shown(text, c.Name, of) is var shown && shown != Masked && FirstLine(shown) is var line
                && line.Contains(' ') && line.Length > said.Length) (said, words) = (line, true);
        // (None of words: what the format reads last, `{内容}`, is what the line says, be it one word. Of a row of
        // another kind, a name or a level alone tells nothing the place does not.)
        if (!words && of.Decl.Pattern is { } pattern && PatternRows.Names(pattern) is [.., var last] && of.Find(last) is { } told
            && Read(of, row, told) is TextValue one && Shown(one, told.Name, of) is var shownOne && shownOne != Masked) said = FirstLine(shownOne);
        return $"at {place}{(said.Length > 0 ? $" ({(said.Length > 80 ? said[..80] + "…" : said)})" : "")}";
    }

    // The row of the pivot a table takes its rows from (GroupsOf) that a row of such a table is. Null: none (a row a `full join` added, which is of no row of it).
    (TableData Pivot, int Row)? GroupOf(TableData of, int row)
    {
        // (Which pivot, and that there is one, is what the table's rows are: the walk to it is there alone, RowsLookedAt.)
        if (RowsOf(of).Pivot is not { } pivot) return null;
        for (; row >= 0 && row < of.RowCount; (row, of) = (of.SourceRow(row), of.Source!))
            if (ReferenceEquals(of, pivot)) return (pivot, row);
        return null;
    }

    // When the rows of a pair began, every one of them (whatever the pair's `where` keeps), in the order of time: all
    // of them, and those of each `by` (by GroupText of its cells). `Wrong`: a row whose start, or whose `by`, could
    // not be told, a cell that failed: when the next begins is then known of none, and is not taken as "later".
    // (Kept as a part of the calculation, what it read noted to each that asks: it was kept by the table alone, and
    // only the first to ask had read the rows it is made of.)
    // (`Doubts`: the rows of a time known that may begin one, of any `by`, a cell having failed there, in the order of
    // time, each with what failed: a mistake of the rows they may end alone. Code review of 2026-12-21, low.)
    sealed record PairStarts(DateTime[] All, Dictionary<string, DateTime[]> Of, ErrorValue? Wrong, (DateTime At, ErrorValue Why)[] Doubts);
    readonly Dictionary<TableData, Calc> _starts = new(ReferenceEqualityComparer.Instance);

    PairStarts Starts(TableData pair)
    {
        Calc? known;
        lock (_starts) _starts.TryGetValue(pair, out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                string startName = pair.Decl.PairStart!.Value.Name;
                var (from, column) = (pair, pair.Find(startName));
                if (_tables.TryGetValue(pair.Decl.SourceTable ?? "", out var source)
                    && source.Columns.FirstOrDefault(c => c.Decl?.As == startName && source.Decl.ForPivots.Any(p => ReferenceEquals(p.Col, c.Decl) && p.Pivot == pair.Name)) is { } made)
                    (from, column) = (source, made);
                var all = new List<DateTime>();
                var of = new Dictionary<string, List<DateTime>>();
                ErrorValue? wrong = null;
                var doubts = new List<(DateTime At, ErrorValue Why)>();
                if (column != null)
                {
                    Note(from.Rows);
                    NotePair(pair);
                    // (The column read whole, noted: its cells are read without a word, as BegunNext reads them.)
                    Note(from, column);
                    AllCellsOf(from, column);
                    var by = pair.Decl.PairBy.Select(from.Find).ToArray();
                    var times = pair.Decl.PairTimeRead is { } timeSaid ? from.Find(timeSaid) : null;
                    var mine = new Value[by.Length];
                    for (int r = 0; r < from.RowCount; r++)
                    {
                        Alive();
                        var cell = GetCell(from, r, column);
                        var at = cell;
                        for (int b = 0; b < by.Length && cell is not (ErrorValue or EmptyValue); b++)
                            if ((mine[b] = by[b] is { } c ? Read(from, r, c) : EmptyValue.Instance) is ErrorValue) cell = mine[b];
                        if (cell is ErrorValue failed)
                        {
                            var why = Err(failed.Code, $"when the next of the pair '{pair.Name}' begins is not known: whether one begins on row {Quote(RowLabel(from, r))} of '{from.Name}', and of which{(by.Length > 0 ? $" `by {string.Join(", ", pair.Decl.PairBy)}`" : "")}, could not be told ({failed.Message})");
                            // (At a time known, the time it began, or that of its row: a mistake of the rows it may end.)
                            if ((Moment(at) ?? (times != null ? Moment(Read(from, r, times)) : null)) is { } when) doubts.Add((when, why));
                            else wrong ??= why;
                            continue;
                        }
                        if (Moment(cell) is not { } began) continue;
                        all.Add(began);
                        if (by.Length == 0) continue;
                        string group = GroupText(mine);
                        if (!of.TryGetValue(group, out var theirs)) of[group] = theirs = [];
                        theirs.Add(began);
                    }
                }
                all.Sort();
                foreach (var theirs in of.Values) theirs.Sort();
                doubts.Sort((a, b) => a.At.CompareTo(b.At));
                return new PairStarts([.. all], of.ToDictionary(g => g.Key, g => g.Value.ToArray()), wrong, [.. doubts]);
            });
            lock (_starts) _starts[pair] = known;
        }
        else Recall(known);
        return (PairStarts)known.Made!;
    }

    /// <summary>The column of times a table goes by (what `ROW.time`, `around` and `after` read), or null where it has none.</summary>
    public Column? TimesOf(TableData t) => TimeOf(t);

    // The column of times of a table, as `around` and `marked within` tell its rows by: asked once for a table.
    // (Found by reading cells of its columns, and a cell read may ask for it in turn, `first(t where … after 時刻)` in a
    // column of a table that has no column of times: asked again while it is being found, there is none yet. Each cell
    // read to find it asked again, as deep as the rows looked at, until the stack was nearly out, and every such cell
    // said its formulas were too deep. DESIGN.md §11.174.)
    Column? TimeOf(TableData t)
    {
        NoteTimes(t);
        if (_timeOf.TryGetValue(t, out var known)) return known.Item1;
        var finding = t_findingTime ??= new(ReferenceEqualityComparer.Instance);
        if (!finding.Add(t)) { t_foundMeanwhile++; return null; }
        try
        {
            var found = TimeColumnFound(t);
            _timeOf.AddOrUpdate(t, new Tuple<Column?>(found));
            return found;
        }
        finally { finding.Remove(t); }
    }

    [ThreadStatic] static HashSet<TableData>? t_findingTime;
    // How often, on this thread, something was answered as it is only while a column of times is being found: that
    // there is none yet (asked again of the table it is being found for), or that a cell depends on itself (the cell
    // whose formula asked for the column, read again by the cells looked at to find it). A cell worked out meanwhile
    // that met one is not kept: asked for again once the column is found, it is what it is by then, whichever cell was
    // asked for first. (Kept, a cell of a table made from the one that asked said "depends on itself" for good when the
    // table that asked was calculated first, and "no column of times" when its own was. Random edits, number 66.)
    [ThreadStatic] static int t_foundMeanwhile;
    // (Or the column of the dates of `holidays`, found the same way, by reading the cells of its columns: one of them may
    // read the calendar in turn, `col f_1 = count(工程.余裕 where …)` beside the dates. Random edits, number 675; DESIGN.md §11.366.)
    [ThreadStatic] static int t_findingDates;
    static bool FindingTime => t_findingTime is { Count: > 0 } || t_findingDates > 0;
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<TableData, Tuple<Column?>> _timeOf = new();

    static decimal Pow10(int n) { decimal p = 1; for (int i = 0; i < n; i++) p *= 10; return p; }

    // A value to a multiple of a step: down (floor), up (ceil) or the nearest, halves away from zero (round). Of a time,
    // a slot counted from its midnight (a length a day is a whole number of); of a length, of a number, a multiple of
    // the step, a step of another unit of the number's kind as so many of the number's (1m of a number in cm).
    // DESIGN.md §11.225, §11.246.
    Value ToStep(CallExpr c, Ctx ctx, string how, Value v, Value by)
    {
        string Text(int i) => ctx.Formula.Slice(c.Args[i]);
        decimal To(decimal q) => how switch { "floor" => Math.Floor(q), "ceil" => Math.Ceiling(q), _ => Math.Round(q, MidpointRounding.AwayFromZero) };
        string doing = how switch { "floor" => "cut down", "ceil" => "cut up", _ => "rounded" };
        // (A step in seconds is a length: 300s is 5min, §11.187.)
        TimeSpan? step = by is SpanValue sp ? sp.S : by is NumberValue { Unit: var u } bn && SecondsPer(u) is { } per ? TimeSpan.FromTicks((long)(bn.N * per * TimeSpan.TicksPerSecond)) : null;
        switch (v)
        {
            case DateTimeValue t:
                if (step is not { } s) return Err("SR303", $"a time is {doing} by a length of time, but '{Text(1)}' is {Kind(by)}: {how}({Text(0)}, 5min)");
                // (A day and longer is a date, a week, a month: `時刻.date`, `.week`, `.yearMonth`. `floor(時刻, 1d)` was a
                // second way to say `時刻.date`, a time at midnight where the other is a day, and `every 1d` beside
                // `every day`. One way each: a time is cut by a step within its day. DESIGN.md §11.322.)
                if (s >= TimeSpan.FromDays(1))
                    return Err("SR303", $"a time is {doing} by a step shorter than a day ({Text(1)} is not): a day is {Text(0)}.date, a week {Text(0)}.week, a month {Text(0)}.yearMonth (`rows day = {Text(0)}.date every day`)");
                if (s <= TimeSpan.Zero || TimeSpan.TicksPerDay % s.Ticks != 0)
                    return Err("SR303", $"a time is {doing} by a length that a day is a whole number of ({Text(1)} is not): 1min, 5min, 15min, 1h, 6h, 12h. A day and longer: {Text(0)}.date, .week, .yearMonth");
                var midnight = t.T.Date;
                return new DateTimeValue(midnight.AddTicks((long)To((decimal)(t.T - midnight).Ticks / s.Ticks) * s.Ticks));
            case SpanValue length:
                if (step is not { } ls || ls <= TimeSpan.Zero) return Err("SR303", $"a length is {doing} by a length greater than nothing, but '{Text(1)}' is {(step == null ? Kind(by) : "not")}");
                return new SpanValue(TimeSpan.FromTicks((long)To((decimal)length.S.Ticks / ls.Ticks) * ls.Ticks));
            case NumberValue n:
            {
                if (by is SpanValue span) by = Seconds(span);
                if (by is not NumberValue d) return Err("SR303", $"a number is {doing} by a number, but '{Text(1)}' is {Kind(by)}");
                if (d.N <= 0) return Err("SR303", $"{how} goes by a step greater than nothing, but '{Text(1)}' is {Plain(d.N)}");
                if (!d.Unit.IsNone && !d.Unit.IsAny && d.Unit != n.Unit)
                {
                    // (A step of another unit of the kind, 1m of a number in cm: as so many of the number's.)
                    (decimal Up, decimal Down)? turning;
                    try { turning = n.Unit.IsNone ? null : Turning(d.Unit, n.Unit); }
                    catch (OverflowException) { turning = null; }
                    if (turning is not { } times) return Err("SR302", $"'{Text(0)}' is {Kind(v)} and the step '{Text(1)}' is {Kind(by)}: a step of the number's kind");
                    d = new NumberValue(AsManyOf(d.N, times), n.Unit);
                }
                return n with { N = To(n.N / d.N) * d.N };
            }
            default:
                return Err("SR303", $"{how} takes a time, a length or a number, but '{Text(0)}' is {Kind(v)}");
        }
    }

    Value Scalar(CallExpr c, Ctx ctx)
    {
        string Text(int i) => ctx.Formula.Slice(c.Args[i]);
        ErrorValue Count(string usage) => Err("SR216", $"write {usage}");

        if (PlaceFunctions.Contains(c.Name)) return Place(c, ctx);
        if (c.Name == "formula") return FormulaOf(c, ctx);
        if (c.Name is "after" or "before" && c.Args.Count is 1 or 2 || c.Name == "around" && c.Args.Count is 2 or 3) return AfterOrBefore(c, ctx);
        if (c.Name == "during" && c.Args.Count is 1 or 2) return During(c, ctx);
        if (c.Name == ExprParser.RowsFrom) return SoManyRowsFrom(c, ctx);
        if (c.Name == "at" && c.Args.Count == 1) return At(c, ctx);
        if (c.Name is ".at" or ".xAt" or ".xAtError" or ".inRange") return FitAt(c, ctx);
        if (c.Name == "in" && c.Args is [_, TextLit]) return InUnit(c, ctx);
        // `avg(一回目, 二回目, 三回目)`: the values written, of the row. One that is empty is left out, as a measurement
        // not made; countNumbers says how many there were. None at all: empty (countNumbers: 0). DESIGN.md §11.190.
        if (c.Args.Count >= 2 && ExprParser.AcrossTheRow.Contains(c.Name))
        {
            var there = new List<Value>();
            foreach (var a in c.Args)
            {
                var v = Held(a, ctx);
                if (v is ErrorValue) return v;
                if (v is not EmptyValue) there.Add(v);
            }
            // (How many of them are numbers, as of the cells of a column: a text is none, a length of time is one, which
            // `avg` beside it takes. It counted whatever was there, a text too. DESIGN.md §11.510.)
            if (c.Name == "countNumbers") return new NumberValue(there.Count(v => v is NumberValue or SpanValue), Unit.None);
            if (there.Count == 0) return EmptyValue.Instance;
            // (Numbers of seconds beside lengths of time: as seconds, as everywhere a length meets numbers. §11.187.)
            // (The least and the most are one of the values as it is, a length of time a length of time, as of the cells
            // of a column: Order holds a length against a number of time. `max(所要, 上限)` of a column in s came to a
            // number in s where the length was the larger. And added up or averaged, a nought of no unit yet, the sum
            // of no lengths of time, is no time at all among lengths. DESIGN.md §11.486.)
            if (c.Name is not ("min" or "max") && there.Any(v => v is SpanValue))
            {
                if (there.All(v => v is SpanValue || Unsettled(v))) there = [.. there.Select(v => v is SpanValue ? v : new SpanValue(TimeSpan.Zero))];
                else if (there.Any(v => v is NumberValue)) there = [.. there.Select(v => v is SpanValue span ? Seconds(span) : v)];
            }
            return Combine(c.Name, there, ctx.Formula.Slice(c));
        }
        if (c.Name == "rowOf") return RowAround(c, ctx);
        if (c.Name == "above") return LineAbove(c, ctx);
        // (`内容 line has all ("a", "b")`: see the parser.)
        if (TextFunctions.Contains(c.Name) || c.Name == "lineHas") return TextFunction(c, ctx);
        switch (c.Name)
        {
            // if(c, a, b); more ways, a condition and its value each, the last what is left: if(c1, a, c2, b, else). The
            // first condition that holds says which (DESIGN.md §11.100).
            case "if":
            {
                if (c.Args.Count < 3 || c.Args.Count % 2 == 0) return Count("if(CONDITION, THEN, ELSE), or more ways: if(CONDITION, THEN, CONDITION, THEN, ELSE)");
                for (int i = 0; i + 1 < c.Args.Count; i += 2)
                {
                    var cond = Eval(c.Args[i], ctx);
                    if (cond is ErrorValue) return cond;
                    if (cond is not BoolValue b) return Err("SR303", $"if needs true/false for each condition, but '{Text(i)}' is {Kind(cond)}");
                    if (b.B) return Eval(c.Args[i + 1], ctx);
                }
                return Eval(c.Args[^1], ctx);
            }
            case "agree": return Agree(c);
            // (What an average gathers with its weights, which the average reads as the two it is: no value by itself.)
            case ExprParser.Weighted: return Err("SR216", $"`weight` is of the rows an average goes over: avg({(c.Args.Count == 2 ? $"{ctx.Formula.Slice(c.Args[0])} weight {ctx.Formula.Slice(c.Args[1])}" : "VALUE weight WEIGHT")})");
            // (Of a pivot, its column of when each row began: BookParser.RowsBegan. DESIGN.md §11.453.)
            case ExprParser.RowsBegan:
            {
                var at = ctx;
                while (at != null && at.Table == null) at = at.Outer;
                return c.Args.Count == 0 && at?.Table is { Decl.IsPivot: true } pivot ? Began(pivot, at.Row) : Err("SR216", $"{c.Name}() is what a pivot calculates for when each of its rows began");
            }
            // (Of a compare, in the table between it and its two tables: how the two rows of this row agree, and in which
            // columns they do not. The cells are read as any formula reads them. DESIGN.md §11.248.)
            case "compared" or "differing":
            {
                var at = ctx;
                while (at != null && at.Table == null) at = at.Outer;
                if (c.Args.Count != 0 || at?.Table is not { Compares: true } of || of.Find(BookParser.CompareDiffers) is not { } differs)
                    return Err("SR216", $"{c.Name}() is what a `compare` calculates for its columns `{BookParser.CompareState}` and `{BookParser.CompareDiffers}`: read those ({BookParser.HowToCompare})");
                // (The two could not be put beside each other: said where they are named.)
                if (of.Compared is not { } held) return new ErrorValue("SR201", "the two tables could not be held against each other", Propagated: true);
                int l = held.LeftRows[at.Row], r = held.RightRows[at.Row];
                if (c.Name == "compared")
                {
                    if (r < 0) return new TextValue($"only in {held.LeftName}");
                    if (l < 0) return new TextValue($"only in {held.RightName}");
                    var which = Read(of, at.Row, differs);
                    if (which is not (ErrorValue or EmptyValue)) ctx.Trace?.Add((BookParser.CompareDiffers, which));
                    return which is ErrorValue ? which : new TextValue(which is EmptyValue ? "same" : "differs");
                }
                if (l < 0 || r < 0) return EmptyValue.Instance;
                List<string>? names = null;
                foreach (var (name, mine, theirs, near) in held.Held)
                {
                    Value same;
                    Value a = EmptyValue.Instance, b = EmptyValue.Instance;
                    if (near != null) same = Eval(near.Root, RowCtx(of, at.Row, near, null));
                    else
                    {
                        a = Read(held.Left, l, mine);
                        if (a is ErrorValue) return a;
                        b = Read(held.Right, r, theirs);
                        if (b is ErrorValue) return b;
                        // (A number of seconds beside a length of time: the length it is, as `=` takes it. §11.187.)
                        if (a is SpanValue && b is NumberValue bn && AsSpan(bn) is { } bs) b = bs;
                        else if (b is SpanValue && a is NumberValue an && AsSpan(an) is { } asSpan) a = asSpan;
                        if (Equal(a, b) is not { } equal)
                            return Err("SR303", $"cannot compare {Kind(a)} with {Kind(b)}: '{mine.Name}' of '{held.LeftName}' and '{theirs.Name}' of '{held.RightName}'. Give the two columns one type where they are read (col {mine.Name} : TYPE), or leave them out: except {name}");
                        same = BoolValue.Of(equal);
                    }
                    if (same is ErrorValue) return same;
                    if (same is BoolValue { B: true }) continue;
                    (names ??= []).Add(name);
                    // (Asked how it came to this: the two values of each that differs, each by its table.)
                    if (ctx.Trace != null)
                    {
                        if (near != null) (a, b) = (Read(held.Left, l, mine), Read(held.Right, r, theirs));
                        // (By the names the two columns have in the compare: what it masks is masked by them.)
                        ctx.Trace.Add((mine.Name, a));
                        ctx.Trace.Add((NameThere(of, held, theirs), b));
                    }
                }
                return names == null ? EmptyValue.Instance : new TextValue(string.Join(", ", names));
            }
            // (Of a pair: what was found of the row that ends, or no row, where nothing was. DESIGN.md §11.135.)
            case "ended":
            {
                // (Only the lines of a `pair` write it, with its one value: ExprParser.Inner. Of `end 終了 = next`, with
                // the pair's name after it: the value read on the row that begins the next later, BegunNext.)
                if (c.Args is [var of, TextLit { Value: var named }] && ctx.Table is { } source && _tables.TryGetValue(named, out var atNext))
                {
                    // (Asked of the rows the pair is made from, as everything else asks which row ends one: under a table
                    // that reads a file and chooses of its rows, `where`, `sort`, this column is calculated where the
                    // file is read, of every row of the file in the file's order, a table without a name that no pair
                    // is of. Asked there, no row began one, and that was kept for all who asked after: under a `sort`
                    // no row of the pair ended; asked for first by the rows of the table, the rows were told by their
                    // places in another order. Random edits, number 1823; DESIGN.md §11.458.)
                    var rows = atNext.Source ?? source;
                    int begun = ctx.Row;
                    if (!ReferenceEquals(rows, source) && (begun = RowsHere(rows, source)[begun]) < 0) return EmptyValue.NoRow;
                    int e = EndRow(atNext, rows, begun, out var wrongly);
                    if (wrongly != null) return wrongly;
                    if (e >= 0 && !ReferenceEquals(rows, source)) e = RowIn(source, rows, e);
                    if (e < 0) return EmptyValue.NoRow;
                    var there = Eval(of, ctx.Inner(source, e));
                    return there is EmptyValue ? EmptyValue.NoRow : there;
                }
                var v = Eval(c.Args[0], ctx);
                return v is EmptyValue ? EmptyValue.NoRow : v;
            }
            case "abs":
            {
                if (c.Args.Count != 1) return Count("abs(NUMBER)");
                var v = Eval(c.Args[0], ctx);
                if (v is ErrorValue) return v;
                if (v is EmptyValue) return v == EmptyValue.NoStep ? v : EmptyOperand(c.Args[0], ctx);
                return v is NumberValue n ? n with { N = Math.Abs(n.N) } : Err("SR303", $"abs needs a number, but '{Text(0)}' is {Kind(v)}");
            }
            // `round(n, 2)`: to so many digits. `round(金額, 100円)`, `round(時刻, 5min)`: to the nearest multiple of a step, as
            // floor and ceil take it: a step of a unit or a length of time (a plain number is digits, as in Excel's ROUND).
            // Halves go away from zero, as on paper and in Excel. DESIGN.md §11.246.
            case "round":
            {
                if (c.Args.Count is not (1 or 2)) return Count("round(NUMBER), round(NUMBER, DIGITS), round(NUMBER, STEP) (round(amount, 100円))");
                var v = Eval(c.Args[0], ctx);
                if (v is ErrorValue) return v;
                if (v is EmptyValue) return v == EmptyValue.NoStep ? v : EmptyOperand(c.Args[0], ctx);
                int digits = 0;
                if (c.Args.Count == 2)
                {
                    var d = Eval(c.Args[1], ctx);
                    if (d is ErrorValue) return d;
                    if (d is EmptyValue) return d == EmptyValue.NoStep ? d : EmptyOperand(c.Args[1], ctx);
                    if (d is SpanValue || d is NumberValue { Unit: var du } && !du.IsNone && !du.IsAny) return ToStep(c, ctx, "round", v, d);
                    if (v is not NumberValue) return Err("SR303", $"round needs a number, but '{Text(0)}' is {Kind(v)}: of a time or a length, say the step, round({Text(0)}, 5min)");
                    // (`round(金額, -2)`, as Excel writes the hundreds: a step says it, of its unit.)
                    if (d is NumberValue { N: < 0 } back && back.N == decimal.Truncate(back.N) && back.N >= -20)
                        return Err("SR303", $"round takes the digits after the point, 0 to 20; to hundreds, say the step: round({Text(0)}, {Plain(Pow10(-(int)back.N))}{(v is NumberValue { Unit: { IsNone: false, IsAny: false } vu } ? vu.ToString() : "")})");
                    if (d is not NumberValue { N: >= 0 and <= 20 } dn || dn.N != decimal.Truncate(dn.N)) return Err("SR303", "round takes a whole number of digits from 0 to 20 (to a step, give it a unit: round(amount, 100円), round(time, 5min))");
                    digits = (int)dn.N;
                }
                if (v is not NumberValue n) return Err("SR303", $"round needs a number, but '{Text(0)}' is {Kind(v)}: of a time or a length, say the step, round({Text(0)}, 5min)");
                decimal rounded = Math.Round(n.N, digits, MidpointRounding.AwayFromZero);
                // (Whether it changed its number: noted for what looks for a `round` that changes none, see RoundsNothing.)
                if (digits > 0) t_rounded?.Add((c, n, rounded != n.N));
                return n with { N = rounded };
            }
            // The value cut down to a step: of a time, the start of its slot (`floor(時刻, 5min)`: 10:07:42 is 10:05:00, the
            // slots counted from the day's midnight); of a length, of a number, the multiple of the step at or below it
            // (`floor(所要, 100ms)`, `floor(長さ, 10cm)`). What the rows of a pivot run by, `every 5min` (DESIGN.md §11.225).
            // `ceil` the same, up: the multiple at or above it (`ceil(数量, 12個)`, how many in boxes of twelve; §11.246).
            case "floor" or "ceil":
            {
                if (c.Args.Count is not (1 or 2)) return Count($"{c.Name}(TIME, LENGTH): the {(c.Name == "floor" ? "start" : "end")} of its slot ({c.Name}(time, 5min)); {c.Name}(NUMBER, STEP), {c.Name}(NUMBER)");
                var v = Eval(c.Args[0], ctx);
                if (v is ErrorValue) return v;
                if (v is EmptyValue) return v == EmptyValue.NoStep ? v : EmptyOperand(c.Args[0], ctx);
                if (c.Args.Count == 1)
                    return v is NumberValue whole ? whole with { N = c.Name == "floor" ? Math.Floor(whole.N) : Math.Ceiling(whole.N) } : Err("SR303", $"{c.Name} needs a number, but '{Text(0)}' is {Kind(v)}: of a time or a length, say the step, {c.Name}({Text(0)}, 5min)");
                var by = Eval(c.Args[1], ctx);
                if (by is ErrorValue) return by;
                if (by is EmptyValue) return by == EmptyValue.NoStep ? by : EmptyOperand(c.Args[1], ctx);
                return ToStep(c, ctx, c.Name, v, by);
            }
            // What is left of a number divided by another: mod(17, 5) is 2. Of the sign of what it is divided by, as
            // Excel's MOD: mod(-1, 7) is 6 (a day of the week counted back stays a day of the week). DESIGN.md §11.165.
            case "mod":
            {
                if (c.Args.Count != 2) return Count("mod(NUMBER, BY): what is left of NUMBER divided by BY (mod(17, 5) is 2)");
                var v = Eval(c.Args[0], ctx);
                if (v is ErrorValue) return v;
                if (v is EmptyValue) return v == EmptyValue.NoStep ? v : EmptyOperand(c.Args[0], ctx);
                var by = Eval(c.Args[1], ctx);
                if (by is ErrorValue) return by;
                if (by is EmptyValue) return by == EmptyValue.NoStep ? by : EmptyOperand(c.Args[1], ctx);
                if (v is not NumberValue n) return Err("SR303", $"mod needs a number, but '{Text(0)}' is {Kind(v)}");
                if (by is not NumberValue d) return Err("SR303", $"mod divides by a number, but '{Text(1)}' is {Kind(by)}");
                // (What it is divided by is of its unit, or plain: mod(10m, 3s) was 1 m. Code review of 2026-12-21, 14.)
                if (!d.Unit.IsNone && !d.Unit.IsAny && !Unit.Compatible(n.Unit, d.Unit))
                    return Err("SR302", $"mod divides {Kind(n)} by {Kind(d)}: what is left is of the unit of both, or the divisor is a plain number (mod({Text(0)}, 3))");
                if (d.N == 0) return Err("SR303", $"mod divides by '{Text(1)}', which is 0");
                decimal left = n.N % d.N;
                return n with { N = left != 0 && left < 0 != d.N < 0 ? left + d.N : left };
            }
            // The square root, with the unit halved (the root of m2 is m): a standard deviation from a variance, a period
            // from its square. What a calculator has beside it: pi(), exp, ln, log10. DESIGN.md §11.184.
            case "workday" or "workdays" or "isWorkday":
                return Workday(c, ctx);
            case "sqrt":
            {
                if (c.Args.Count != 1) return Count("sqrt(NUMBER): the square root");
                var v = Eval(c.Args[0], ctx);
                if (v is ErrorValue) return v;
                if (v is EmptyValue) return v == EmptyValue.NoStep ? v : EmptyOperand(c.Args[0], ctx);
                if (v is not NumberValue n) return Err("SR303", $"sqrt needs a number, but '{Text(0)}' is {Kind(v)}");
                if (n.N < 0) return Err("SR304", $"'{Text(0)}' is less than nothing ({Plain(n.N)}), and has no square root");
                if (n.Unit.Power(0.5m) is not { } unit) return Err("SR302", $"the square root of {Kind(v)} has no unit: a root halves each unit (the root of m2 is m)");
                return new NumberValue(Root(n.N), unit);
            }
            case "pi":
                return c.Args.Count == 0 ? new NumberValue(3.1415926535897932384626433833m, Unit.None) : Count("pi(): 3.14159…");
            case "exp" or "ln" or "log10":
            {
                if (c.Args.Count != 1) return Count(c.Name switch { "exp" => "exp(NUMBER): e raised to it", "ln" => "ln(NUMBER): the natural logarithm", _ => "log10(NUMBER): the logarithm to base 10" });
                var v = Eval(c.Args[0], ctx);
                if (v is ErrorValue) return v;
                if (v is EmptyValue) return v == EmptyValue.NoStep ? v : EmptyOperand(c.Args[0], ctx);
                if (v is not NumberValue n) return Err("SR303", $"{c.Name} needs a number, but '{Text(0)}' is {Kind(v)}");
                if (!(n.Unit.IsNone || n.Unit.IsAny)) return Err("SR302", $"{c.Name} takes a plain number, but '{Text(0)}' is {Kind(v)}: divide it by one of its unit first");
                if (c.Name != "exp" && n.N <= 0) return Err("SR304", $"'{Text(0)}' is {(n.N == 0 ? "zero" : $"less than nothing ({Plain(n.N)})")}, and has no logarithm");
                double d = c.Name switch { "exp" => Math.Exp((double)n.N), "ln" => Math.Log((double)n.N), _ => Math.Log10((double)n.N) };
                try { return new NumberValue(OfDouble(d), Unit.None); }
                catch (OverflowException) { return Err("SR303", $"'{c.Name}({Text(0)})' is too large a number"); }
            }
            // When the files the book reads were last written (the last of them): what its numbers are as of, a log
            // being written on as it is read (DESIGN.md §11.105).
            case "asof":
            {
                if (c.Args.Count != 0) return Count("asof(): when the files the book reads were last written");
                // (Asked of the disk once a version, not on every row a column of it is calculated for.)
                Calc? known;
                lock (_wholeColumns) known = _asOf;
                if (known != null) { Recall(known); return (Value)known.Made!; }
                known = Remember(AsOf);
                lock (_wholeColumns) _asOf ??= known;
                return (Value)known.Made!;
            }
            // What a date has is written after a point: an AI that knows other languages writes month(…) first.
            case "month" or "year" or "day":
            {
                string of = c.Args.Count == 1 ? Text(0) : "DATE";
                return Err("SR216", $"a date's {c.Name} is written after a point: {of}.{c.Name}" + (c.Name == "month" ? $" (1 to 12), or {of}.yearMonth (2027-01)" : ""));
            }
            // (The same of a time: `hour(time)` was "unknown function 'hour'" with every function listed, to two readers
            // of three in one sitting, each grouping by the hour. Soro-Lab kits/cases, 2026-12-26.)
            case "hour" or "minute" or "second" or "weekday" or "week" or "yearMonth":
            {
                string of = c.Args.Count == 1 ? Text(0) : "TIME";
                return Err("SR216", $"a time's {c.Name} is written after a point: {of}.{c.Name}" + (c.Name switch
                {
                    "hour" => $" (0 to 23); the hour it falls in, with its day, is floor({of}, 1h)",
                    "minute" => $" (0 to 59); the minute it falls in, with its day and hour, is floor({of}, 1min)",
                    _ => "",
                }));
            }
            default:
                return NoFunction(c, ctx);
        }
    }

    // A function there is none of. (No cell is read for it: said too of a formula before it is worked out, see WrongName.)
    static ErrorValue NoFunction(CallExpr c, Ctx ctx)
    {
        // (`長さ(cm) / 100`: the file's column of that name, which a formula cannot write. DESIGN.md §11.185.)
        if (ctx.Table?.Columns.FirstOrDefault(x => x.Kind == ColumnKind.Data && x.Name.StartsWith(c.Name + "(", StringComparison.Ordinal)) is { } file)
            return Err("SR216", $"'{file.Name}' is a column of the file, and a formula cannot write its name (it reads '{c.Name}(…)' as a function): give it a name under the table, col {c.Name} from \"{file.Name}\", and write {c.Name}");
        // (`after (T where C)`: the rows a condition keeps, read as they are written after `around`, where one row or one
        // time is taken. It was "unknown function 'rowsKept'", a name no book writes.)
        if (c is { Name: ExprParser.RowsKept, Arg: PathExpr { Segs: [NameSeg of, ..] } })
        {
            string said = ctx.Formula.Slice(c);
            string rows = c.Where is { } kept ? $"{of.Name} where {ctx.Formula.Slice(kept)}" : of.Name;
            return Err("SR206", $"'{said}' is the rows a condition keeps, not one row or one time: one of them is first({rows}) or last({rows}); all of them are the moments of `around` (around {said} within 30s)");
        }
        return Err("SR216", UnknownFunction(c.Name));
    }

    /// <summary>
    /// What is said of a function that is not one: what to write in its place when it is one of another language
    /// (`power` is `^`), else the names near it, and the functions there are. (`unknown function 'sqrt'` with the list
    /// alone left the next step to be found. Soro-Lab F0038.)
    /// </summary>
    internal static string UnknownFunction(string name)
    {
        if (Instead.TryGetValue(name.ToLowerInvariant(), out var instead)) return $"unknown function '{name}': {instead}";
        // (The functions the name begins first, then those a letter or two from it: `countn` was near `count` alone, and
        // the fix offered made the count of numbers a count of rows; `countNumbers` begins with it. DESIGN.md §11.506.)
        var begun = name.Length < 4 ? [] : FunctionNames.Where(n => n != name && n.Length > name.Length && n.StartsWith(name, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToList();
        var near = begun.Concat(FunctionNames.Where(n => n != name && !begun.Contains(n)).Select(n => (Name: n, Apart: QuickFixes.Apart(name, n)))
            .Where(p => p.Apart <= Math.Max(1, Math.Min(name.Length, p.Name.Length) / 3)).OrderBy(p => p.Apart).ThenBy(p => p.Name, StringComparer.Ordinal).Select(p => p.Name)).Take(3).ToList();
        return $"unknown function '{name}'{(near.Count > 0 ? $": did you mean {string.Join(" or ", near)}?" : "")} (functions: {Functions})";
    }

    // (`between(内容, "ClientVersion=", "&")`: the list of functions said, and of `find` in it not that it cuts a text out, as
    // the line of a table does. Soro-Lab r113, DESIGN.md §11.409.)
    const string CutsOut = "of a text between two others, find(TEXT, \"from {} to\") gives what stands at the {}; a column for every row of a table, the line `find COLUMN \"from {NAME} to\"` under it (`{NAME:int}` a number)";

    // (`nearest(BITS開始 before this same 元)`: the row nearest before a row has a name, the last of those before it, and
    // the list of functions did not say so. Soro-Lab r122, DESIGN.md §11.423.)
    const string NearestRow = "the row nearest before a row is last(TABLE before this), the one nearest after it first(TABLE after this) (`same file`: of its file), "
        + "and its columns after a point, last(TABLE before this).time, .at; how long before, time - last(TABLE before this).time; that there is one, any(TABLE before this)";

    const string HowManyOfAUnit = "how long from one time or date to another is the one less the other, b - a, a length of time; how many days that is, a number, is it divided by a day, "
        + "(b - a) / 1d (hours / 1h, minutes / 1min, seconds / 1s; whole ones, int((b - a) / 1d)); the days a time is on, a.date";

    // The functions of other languages (Excel, SQL, Python) an AI or a person writes first, and what Soro writes for each.
    static readonly Dictionary<string, string> Instead = new()
    {
        ["nearest"] = NearestRow,
        ["closest"] = NearestRow,
        ["previous"] = NearestRow + "; the row just above in the table's order, prev(COLUMN), prev(COLUMN by file)",
        ["preceding"] = NearestRow,
        ["following"] = NearestRow,
        // (`days(max(logs.time).date - min(logs.time).date) + 1`: the list of functions, and none of them the answer; it
        // was put together from an earlier answer, "83d". Soro-Lab r139.)
        ["days"] = HowManyOfAUnit,
        ["hours"] = HowManyOfAUnit,
        ["minutes"] = HowManyOfAUnit,
        ["seconds"] = HowManyOfAUnit,
        ["totaldays"] = HowManyOfAUnit,
        ["totalhours"] = HowManyOfAUnit,
        ["totalminutes"] = HowManyOfAUnit,
        ["totalseconds"] = HowManyOfAUnit,
        ["datediff"] = HowManyOfAUnit,
        ["datedif"] = HowManyOfAUnit,
        ["power"] = "a power is written a ^ b (x ^ 0.5 is sqrt(x))",
        ["pow"] = "a power is written a ^ b (x ^ 0.5 is sqrt(x))",
        ["log"] = "write ln(x) for the natural logarithm, log10(x) for that of 10 (of another base b: ln(x) / ln(b))",
        ["log2"] = "write ln(x) / ln(2)",
        ["average"] = "write avg(COLUMN), or avg(a, b, c) of values side by side",
        ["mean"] = "write avg(COLUMN), or avg(a, b, c) of values side by side",
        ["stddev"] = "write stdev(COLUMN) (of a sample), stdevp(COLUMN) (of all there is)",
        ["std"] = "write stdev(COLUMN) (of a sample), stdevp(COLUMN) (of all there is)",
        ["variance"] = "write var(COLUMN) (of a sample), varp(COLUMN) (of all there is)",
        ["iif"] = "write if(CONDITION, THEN, ELSE)",
        ["ifnull"] = "write a ?? b: b where a is empty",
        ["nvl"] = "write a ?? b: b where a is empty",
        ["coalesce"] = "write a ?? b ?? c: the first that is not empty",
        ["isblank"] = "write x is empty",
        ["isempty"] = "write x is empty",
        ["isnull"] = "write x is empty",
        ["sumif"] = "write sum(TABLE.COLUMN where CONDITION)",
        ["sumifs"] = "write sum(TABLE.COLUMN where CONDITION and CONDITION)",
        ["countif"] = "write count(TABLE where CONDITION)",
        ["countifs"] = "write count(TABLE where CONDITION and CONDITION)",
        ["averageif"] = "write avg(TABLE.COLUMN where CONDITION)",
        ["concat"] = "texts are put together with +: a + \" \" + b",
        ["concatenate"] = "texts are put together with +: a + \" \" + b",
        ["between"] = CutsOut,
        ["extract"] = CutsOut,
        ["substringafter"] = CutsOut,
        ["substringbefore"] = CutsOut,
        ["split"] = CutsOut + "; up to a mark, leftOf(TEXT, \",\"), after it, rightOf(TEXT, \",\")",
        ["split_part"] = CutsOut + "; up to a mark, leftOf(TEXT, \",\"), after it, rightOf(TEXT, \",\")",
        ["slice"] = "write mid(TEXT, START, LENGTH) (from 1), left(TEXT, N), right(TEXT, N); " + CutsOut,
        ["substr"] = "write mid(TEXT, START, LENGTH) (from 1), left(TEXT, N), right(TEXT, N); " + CutsOut,
        ["substring"] = "write mid(TEXT, START, LENGTH) (from 1), left(TEXT, N), right(TEXT, N); " + CutsOut,
        ["length"] = "write len(TEXT)",
        ["today"] = "a book does not read the clock: asof() is when the files it reads were last written",
        ["now"] = "a book does not read the clock: asof() is when the files it reads were last written",
        ["slope"] = "a line through points is a fit: fit NAME from TABLE, y COLUMN and x COLUMN on the lines under it, then NAME.slope",
        ["intercept"] = "a line through points is a fit: fit NAME from TABLE, y COLUMN and x COLUMN on the lines under it, then NAME.intercept",
        ["correl"] = "a line through points is a fit: fit NAME from TABLE, y COLUMN and x COLUMN on the lines under it, then NAME.r",
        ["rsq"] = "a line through points is a fit: fit NAME from TABLE, y COLUMN and x COLUMN on the lines under it, then NAME.r2",
        ["vlookup"] = "a row of another table is first(TABLE where KEY = …).COLUMN, or TABLE[KEY].COLUMN by its key",
        ["xlookup"] = "a row of another table is first(TABLE where KEY = …).COLUMN, or TABLE[KEY].COLUMN by its key",
    };

    Calc? _asOf;

    Value AsOf()
    {
        // (Of the rows read: a file written on is read again, and what this came to with it.)
        foreach (var t in Tables) if (t.Files.Count > 0) Note(t.Rows);
        var files = Tables.SelectMany(t => t.Files).Concat(_keyed.Values.SelectMany(t => t.Files)).Distinct(Workbook.PathComparer).Where(File.Exists).ToList();
        return files.Count == 0 ? EmptyValue.Instance : new DateTimeValue(files.Max(File.GetLastWriteTime));
    }

    // A table read while the tables are made, before it is: each that can be is made after those it reads, so this one
    // reads one that reads it (Build). It is said, not read as having no rows.
    // (What read it so is of when it was read, among the tables being made, which nothing it read says: made again in the
    // next version, not taken. A column that read a table a join had kept from being made yet went on saying so after
    // the join was taken out of the book.)
    Value Unmade(TableData t)
    {
        NotAhead();
        if (_making is { } making) making.Loose = true;
        // (Met while a column of times is looked for: so only meanwhile, and the cell is not kept. See t_foundMeanwhile.)
        if (FindingTime) t_foundMeanwhile++;
        return UnmadeSaid(t);
    }

    static Value UnmadeSaid(TableData t) =>
        Err("SR215", $"'{t.Name}' is read while the tables are made, before it is made: it reads, in turn, what reads it here (a `where`, or a column a `where` or a pivot reads)");

    // `first(全体 where 内容 has "UserHost.dll")`, `last(…)`: the first or the last row of a table, in its order, that the
    // condition holds for (empty: none). Its columns after a point, and `.at`, where it is written: what a finding says of
    // one row (its time, its place, how long after another) is read from the book, not written by hand (DESIGN.md §11.107).
    // Whether `first(…)` or `last(…)` asks for a row: of a table named by itself, `first(全体 where …)`. Of a column or a
    // formula, `first(版)`, it is the first of the values the rows hold, as an aggregate goes over them (OneOf, DESIGN.md
    // §11.126). (A name that is a column here is the column, as `count(NAME)` reads it.)
    bool AsksRow(CallExpr c, Ctx ctx) =>
        c.Name is "first" or "last" && (c.Arg == null
            || c.Arg is PathExpr { Segs: [NameSeg whole] } && _tables.ContainsKey(whole.Name) && !IsColumnHere(whole.Name, ctx)
                && !Valued(ctx.Table?.Source?.Find(whole.Name)) && !Valued(ctx.Group?.Source.Find(whole.Name)));

    // `first(TABLE … sort COLUMN)`, `last(…)`: the row of a table by a column is said one way, `smallest(TABLE …, COLUMN)`
    // and `largest(…)`, by what is asked for. `first` and `last` of a table are of its own order. (The same row was
    // written two ways, and the one with `sort` could not be turned around. `first(COLUMN sort OTHER)`, the value of
    // a group by another column's order, is not a row and stays.)
    ErrorValue? RowBySort(CallExpr c, TableData t) => c.Sort == null || c.Extreme ? null
        : Err("SR216", $"the row of '{t.Name}' whose {SortSaid(c.Sort)} is the {(c.Name == "first" ? "smallest" : "largest")} is {(c.Name == "first" ? "smallest" : "largest")}({t.Name} where …, {SortSaid(c.Sort)}) (the other end: {(c.Name == "first" ? "largest" : "smallest")}(…)): {c.Name}(TABLE …) is the {c.Name} row in the table's own order, and takes no `sort`");

    Value RowOf(CallExpr c, Ctx ctx)
    {
        // (`col 結果 = last(where 終了).hr` under a pivot: of a group's own rows no row is asked for, and the value is the
        // column's, `last(hr where 終了)`. It was told what `last` is, in two forms, neither with the `where` it was
        // written with. Soro-Lab r124, DESIGN.md §11.426.)
        if (c.Arg == null && c.Where != null && c.Args.Count == 0)
            return Err("SR216", $"`{c.Name}(where {ctx.Formula.Slice(c.Where)})` names no table, and of the rows of a group no row is asked for: the {c.Name} value of a column among those the condition holds for, "
                + $"{c.Name}(COLUMN where {ctx.Formula.Slice(c.Where)}); the {c.Name} such row of a table, {c.Name}(TABLE where …).COLUMN");
        if (c.Arg is not PathExpr { Segs: [NameSeg named] } || !_tables.TryGetValue(named.Name, out var t))
            return Err("SR216", $"{c.Name}(TABLE where CONDITION) is the {c.Name} row of a table, in its order, that the condition holds for: {c.Name}(all where message has \"timeout\").time, {c.Name}(…).at; {c.Name}(COLUMN) is the {c.Name} value of the rows (of a group: {c.Name}(version))");
        if (RowBySort(c, t) is { } bySort) return bySort;
        if (!t.Built) return Unmade(t);
        if (c.By.Count > 0) return RowOfGroup(c, ctx, t);
        // The same row on whatever row asks, when the condition reads only the table's own rows: found once, not once a
        // row of a column that says it (each of which would go through the table).
        Calc? known;
        lock (_wholeColumns) _rowsOf.TryGetValue((c, t), out known);
        if (known != null)
        {
            Recall(known);
            return (Value)known.Made!;
        }
        return c.Where == null || OfItsRows(t, c.Where, ctx) ? RowOnce(c, ctx, t) : FirstOrLast(c, ctx, t);
    }

    readonly Dictionary<(CallExpr Call, TableData Table), Calc> _rowsOf = new();

    // `first(edge where 関数 = "Installing" same アプリID).表示名`: of the rows that hold in アプリID what the row asking
    // holds, as `by` of an aggregate keeps them: the row of the same id, of the same table or another, with no key to
    // name it by. (Written `where アプリID = アプリID`, both names are the row looked at, and it is the first row for
    // every row that asks; one who saw that asked for a `this.` and wrote the names of four ids by hand instead.
    // DESIGN.md §11.164.) Found once for a group when the condition reads only the table's own rows.
    Value RowOfGroup(CallExpr c, Ctx ctx, TableData t)
    {
        Note(t.Rows);
        IReadOnlyList<int> rows = new AllRows(t.RowCount);
        if (MatchedBy(c, ctx, t, ref rows, out var here) is { } unmatched) return unmatched;
        if (c.Where != null && !OfItsRows(t, c.Where, ctx)) return FirstOrLast(c, ctx, t, rows);
        var at = (c, t, GroupText(here));
        Calc? known;
        lock (_ofGroups) _ofGroups.TryGetValue(at, out known);
        if (known != null)
        {
            Recall(known);
            return (Value)known.Made!;
        }
        var group = rows;
        known = Remember(() => FirstOrLast(c, ctx, t, group));
        lock (_ofGroups) _ofGroups[at] = known;
        return (Value)known.Made!;
    }

    // Where each row of a pivot stands among the rows it lists (Listed: its own order, and not all of them), from 0;
    // -1 for a row it does not list. Once for the pivot.
    int[] PlacesListed(TableData t)
    {
        Calc? known;
        lock (_placesListed) _placesListed.TryGetValue(t, out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                var listed = Listed(t);
                var place = new int[t.RowCount];
                Array.Fill(place, -1);
                for (int i = 0; i < listed.Count; i++) place[listed[i]] = i;
                return place;
            });
            lock (_placesListed) _placesListed[t] = known;
        }
        else Recall(known);
        return (int[])known.Made!;
    }

    readonly Dictionary<TableData, Calc> _placesListed = new(ReferenceEqualityComparer.Instance);

    // (Apart, so that what it makes to be called later is made only here: once a call.)
    Value RowOnce(CallExpr c, Ctx ctx, TableData t)
    {
        var memo = Remember(() => FirstOrLast(c, ctx, t));
        lock (_wholeColumns) _rowsOf.TryAdd((c, t), memo);
        return (Value)memo.Made!;
    }

    // Whether a condition of first() or last() reads nothing but the row of its table it is asked of: its columns, by
    // their names (none of them a column of a row asking around it), the values of the book, and what is written in
    // it, and what is added up of the table's own rows. Else (a column of the row asking, another table) it may come to
    // another row for each row that asks.
    bool OfItsRows(TableData t, Expr e, Ctx ctx) => e switch
    {
        NumberLit or TextLit or DateLit or DateTimeLit or SpanLit or MonthLit or BoolLit or EmptyLit => true,
        UnaryExpr u => OfItsRows(t, u.Operand, ctx),
        MemberExpr m => OfItsRows(t, m.Of, ctx),
        BinaryExpr b => OfItsRows(t, b.Left, ctx) && OfItsRows(t, b.Right, ctx),
        // (Or a value of the book, the same whatever row asks. `this.列`, the row that asks, is none of these.)
        PathExpr { Segs: [NameSeg name] } => t.Find(name.Name) != null || _values.Has(name.Name),
        // (A subset's table has the column that says which rows are of it, of the subset's own name: `max(s.said)` in a
        // condition on the rows of s is no less of its rows. Not seen so, it was added up again for each row of each row
        // that asked: 1,500 rows took 6 minutes, and a random edit of 5,000 did not end. DESIGN.md §11.413.)
        PathExpr { Segs: [NameSeg table, NameSeg name] } when table.Name == t.Name && !Valued(t.Find(table.Name)) => t.Find(name.Name) != null
            && !IsPartHere(table.Name, ctx),
        // (A part of what its column holds, `時刻.date`, a column of the row its column names, `役割.単価`, and a column of
        // the row a mark or a value of the book is, `印.時刻`. Not seen so, `元 = first(logs where 時刻.date = 2026-12-22).元`
        // went through the log again for every row that asked: 25 seconds of 16,541 lines. Not a column called as a table
        // is, whose name may be the table's: see EvalPath. Soro-Lab r110, DESIGN.md §11.404.)
        PathExpr { Segs: [NameSeg column, ..] } p when p.Segs.All(s => s is NameSeg) && t.Find(column.Name) != null => !_tables.ContainsKey(column.Name),
        PathExpr p when OfAValue(p) => true,
        // (`after this.開始`: what it is after is of the row asking. Found once for all, every row was told the first
        // row after the first of them. A time written, or a value or a mark of the book by its name, `after 印`, is the
        // same whatever row asks. So with `within`: `within this.猶予` is another length for each row; found once, every
        // row was told the count of the first. 2nd code review, E.)
        // (`around 落ち within 1min`, `around A, B within 1s`, `around 終わらない.開始`: the rows of a table, or a column of
        // them, are the same whatever row asks; of the rows a condition keeps too (read once for all, TimesAsMoments: a
        // `this.` there is refused). Not seen so, every row counted the table again over all the moments: 4,000 rows took
        // 4 seconds, 16,000 did not end in 25. DESIGN.md §11.352.)
        CallExpr { Name: "around", IsAggregate: false, Args.Count: 2 or 3 } c when OfManyMoments(c, t) is { } many =>
            many.All(m => SameWhoeverAsks(m, ctx) || ManyMoments(m, t) != null) && c.Args.Skip(1).All(SameForEveryRow),
        CallExpr { Name: "after" or "before" or "around", IsAggregate: false } c => c.Args.All(a => SameWhoeverAsks(a, ctx)),
        CallExpr { Name: "during" or "at", IsAggregate: false } => false,
        CallExpr { Name: ExprParser.RowsFrom } c => SameRowsForAll(c, t, ctx),
        CallExpr { IsAggregate: false, Arg: null, Where: null, By.Count: 0, Sort: null } call => call.Args.All(a => OfItsRows(t, a, ctx)),
        // (What is added up of the table's own rows, `price > avg(price)`, `avg(price same kind)`, `prev(price)`: of the row
        // it is asked of and the rows about it, whatever row asks. Not of another table, whose rows may read the row that
        // asks; nor `first(TABLE …)`, which names one. Counted on each row, a condition with an average in it took the
        // rows times the rows: 4,000 rows were not done in 25 seconds. DESIGN.md §11.175.)
        CallExpr { IsAggregate: true, Name: not ("first" or "last") } inner =>
            (inner.Arg == null || OfItsRows(t, inner.Arg, ctx)) && (inner.Where == null || OfItsRows(t, inner.Where, ctx))
            && inner.By.All(by => t.Lookup(by) != null) && (inner.Sort == null || t.Lookup(inner.Sort) != null) && inner.Args.All(a => OfItsRows(t, a, ctx))
            || OfTheRowsNamed(t, inner, ctx),
        CallExpr { IsAggregate: true } inner => OfTheRowsNamed(t, inner, ctx),
        _ => false,
    };

    // Whether an aggregate in a condition on the rows of `t` names a table, and reads nothing but that table's own rows:
    // `元 = first(失敗).元`, `数 > max(上限.数 where 種類 = "a")`. It comes to one value, the same on every row of `t` and
    // whatever row asks. (No `by`: it reads the row of `t`. That a table it names may read, in turn, the cell being
    // worked out is so of a column of `t` read by its name too, and is said by that cell. DESIGN.md §11.404.)
    bool OfTheRowsNamed(TableData t, CallExpr inner, Ctx ctx)
    {
        if (inner.IsWindow || inner.By.Count > 0 || inner.Last != null) return false;
        var on = ctx.Inner(t, 0);
        bool row = AsksRow(inner, on);
        if (row && inner.Arg == null) return false;
        var named = row ? _tables[((NameSeg)((PathExpr)inner.Arg!).Segs[0]).Name] : CountedTable(inner, on);
        bool whole = named != null;
        named ??= QualifiedTable(inner, on);
        return named != null && (whole || inner.Arg != null && OfItsRows(named, inner.Arg, on)) && (inner.Where == null || OfItsRows(named, inner.Where, on))
            && (inner.Sort == null || named.Lookup(inner.Sort) != null) && inner.Args.All(SameForEveryRow);
    }

    // A column of the row a mark or a value of the book is, `印.時刻`, or a part of the value, `基準.date`: the same
    // whatever row asks, as the name alone is.
    bool OfAValue(PathExpr p) => p.Segs[0] is NameSeg { Name: not This } head && _values.Has(head.Name) && p.Segs.All(s => s is NameSeg);

    // What an aggregate reads once that is the same whatever row asks: written in it, or a value of the book (a name
    // alone there is no column: the row that asks is `this`).
    bool SameForEveryRow(Expr e) => e switch
    {
        NumberLit or TextLit or DateLit or DateTimeLit or SpanLit or MonthLit or BoolLit or EmptyLit => true,
        UnaryExpr u => SameForEveryRow(u.Operand),
        BinaryExpr b => SameForEveryRow(b.Left) && SameForEveryRow(b.Right),
        PathExpr p => OfAValue(p),
        _ => false,
    };

    // What a window is told from that is the same whatever row asks: as above, or a row of a table by a condition on that
    // table's own rows, `first(t)`, `last(t where 失敗).時刻`: what RowOf finds once, by the same test. (Not seen so,
    // `around A, first(t) before 1 rows after 2 rows` made its rows again for every row of the table it was asked of:
    // 5,000 rows took minutes. Random edits, number 1531. DESIGN.md §11.413.)
    bool SameWhoeverAsks(Expr e, Ctx ctx) => SameForEveryRow(e) || e switch
    {
        MemberExpr m => SameWhoeverAsks(m.Of, ctx),
        CallExpr { IsAggregate: true, Arg: PathExpr { Segs: [NameSeg named] }, By.Count: 0, Last: null } c when AsksRow(c, ctx) && _tables.TryGetValue(named.Name, out var t) =>
            c.Where == null || OfItsRows(t, c.Where, ctx),
        _ => false,
    };

    Value FirstOrLast(CallExpr c, Ctx ctx, TableData t, IReadOnlyList<int>? among = null)
    {
        Note(t.Rows);
        // (A row found without asking each: a row before it that the condition fails on, as each row asked in turn
        // would have met it, is the answer. See FailedBefore.)
        Value Picked(int row, List<int>? also = null) => FailedBefore(c.Where!, ctx.Amid(null), t, c.Name == "last", row, also) ?? (row < 0 ? EmptyValue.NoRow : new RowValue(t.Name, row));
        // (`first(稼働 at 途絶.前)`: the rows that time is in, found by where it falls among the times they began. See
        // KeptAt. Before the rows of a pivot are listed, which is as long as it has rows, for each row that asks; of one
        // that says how it lists them (`sort`, `top`), those it lists, as it lists them.)
        if (c.Where != null && WrongMoment(c.Where, ctx.Amid(null).Quiet(), t) is { } wrong) return wrong;
        // (`first(完了 after this within 3 rows)`: among the rows so many from the row that asks. See RowsBeside.)
        if (RowsBeside(c.Where, ctx.Amid(null), t) is { } beside) among = among == null ? beside : [.. beside.Where(new HashSet<int>(among).Contains)];
        if (among == null && c.Sort == null && c.Where != null && KeptAt(c.Where, ctx.Amid(null), t, out var heldWrong) is { } held)
        {
            if (t.Groups == null) return Picked(held.Count == 0 ? -1 : held[c.Name == "first" ? 0 : held.Count - 1], heldWrong);
            // (A pivot lists its rows in its own order, and not all of them (`sort`, `top`, the rows no row is behind):
            // the first of them the time is in, or a row before it there that the condition fails on, as each row
            // asked in that order would have met it. The rows that fail were looked for by their places in the
            // table, before the row found by its place: one listed earlier and standing later was passed, one never
            // listed was asked. Code review of 0.3.1, C; DESIGN.md §11.267.)
            var asking = ctx.Amid(null);
            var at = new HashSet<int>(held);
            HashSet<int>? may = heldWrong == null ? null : [.. heldWrong];
            bool noted;
            lock (_failedOn) noted = _failedOn.Contains((c.Where, t));
            if (noted) (may ??= []).UnionWith(FailedRows(c.Where, t, asking));
            // (Where each row stands among those listed is found once for the pivot, and the rows found, with those
            // that may fail, are gone over by it: the pivot was listed for every row that asked, and put in its
            // order where it says one. `first(p at 時刻).from` in a column of a log of 256,000 lines, p the runs of
            // some of them, took 37 seconds. DESIGN.md §11.273.)
            var place = PlacesListed(t);
            var look = new List<int>(at.Count + (may?.Count ?? 0));
            foreach (int r in at) if (place[r] >= 0) look.Add(r);
            if (may != null) foreach (int r in may) if (place[r] >= 0 && !at.Contains(r)) look.Add(r);
            look.Sort((a, b) => place[a].CompareTo(place[b]));
            for (int i = 0; i < look.Count; i++)
            {
                int r = look[c.Name == "first" ? i : look.Count - 1 - i];
                if (may != null && may.Contains(r) && FailsOn(c.Where, asking, t, r) is { } fails) return fails;
                if (at.Contains(r)) return new RowValue(t.Name, r);
            }
            return EmptyValue.NoRow;
        }
        var rows = Listed(t);
        // (`by`: of those rows alone, in the same order. They come in the table's; a pivot may list its rows in another.)
        if (among != null) rows = t.Groups == null ? among : [.. rows.Where(new HashSet<int>(among).Contains)];
        // (Of the table whole, whatever it is narrowed to where this is asked: `first` names its table.)
        ctx = ctx.Amid(null);
        // `first(節 where … sort 所要)`: of the rows the condition holds for, the one of the least in that column
        // (`last`: of the most); of several alike, the first of them (the last). "The cleanup that took longest",
        // named by what it is: by a day written by hand it was another row when the data grew. DESIGN.md §11.157.
        if (c.Sort != null)
        {
            if (t.Find(c.Sort) is not { } by) return Err("SR213", $"'{t.Name}' has no column '{SortSaid(c.Sort)}' to sort by (columns: {ColumnNames(t)})");
            int best = -1;
            Value? least = null, told = null;
            if (among == null && c.Where != null && WorthAsking(c.Where, ctx, t) is { } worthy) rows = worthy;
            for (int i = 0; i < rows.Count; i++)
            {
                int r = rows[c.Name == "first" ? i : rows.Count - 1 - i];
                if (c.Where != null)
                {
                    var w = Chooses(Eval(c.Where, ctx.Inner(t, r)));
                    if (w is ErrorValue) return w;
                    if (w is not BoolValue holds) return Err("SR303", $"'where' needs true/false, but '{ctx.Formula.Slice(c.Where)}' is {Kind(w)}");
                    if (!holds.B) continue;
                }
                var v = InOrder(Read(t, r, by));
                if (v is EmptyValue) continue;
                if (v is ErrorValue) return v;
                if (!InOneOrder(v, ref told)) return Err("SR303", $"cannot sort by '{SortSaid(c.Sort)}': its cells must all be numbers, dates, months, lengths of time or text");
                if (least == null || (c.Name == "first" ? Order(v, least) < 0 : Order(v, least) > 0)) (best, least) = (r, v);
            }
            return best < 0 ? EmptyValue.NoRow : new RowValue(t.Name, best);
        }
        // (`first(t where … after 時刻)`: the rows after the moment, found by their times in order. See KeptInTime.)
        // (The first of the rows found, or the last, in the table's order: of rows found in another order, without
        // putting them all in the table's. `first(t where kind = this.kind and price > this.least)` put a fifth of
        // the table in order for every row that asked.)
        int End(IReadOnlyList<int> found) => found.Count == 0 ? -1 : found is RowsApart apart ? c.Name == "first" ? apart.First : apart.Last : found[c.Name == "first" ? 0 : found.Count - 1];
        if (among == null && c.Where != null && KeptInTime(c.Where, ctx, t) is { } inTime) return Picked(End(inTime));
        if (among == null && c.Where != null && KeptByMatch(c.Where, ctx, t) is { } matched) return Picked(End(matched));
        if (among == null && c.Where != null && KeptByAsker(c.Where, ctx, t) is { } asked) return Picked(End(asked));
        if (among == null && c.Where != null && KeptByOrder(c.Where, ctx, t) is { } ordered) return Picked(End(ordered));
        // (`first(robot where 一行目 starts 本文 around 時刻 within 1s)`: the rows of the time, each asked the rest. See KeptInTime.)
        if (among == null && c.Where != null && KeptInTime(c.Where, ctx, t, true, out var nearWrong) is { } near) return Picked(End(near), nearWrong);
        // (What a column is held against failed on the row that asks: the error, where the other parts keep a row. See PastAsker.)
        if (among == null && c.Where != null && PastAsker(c.Where, ctx, t, c.Name == "last", out var past)) return past ?? EmptyValue.NoRow;
        if (among == null && c.Where != null && WorthAsking(c.Where, ctx, t) is { } worth) rows = worth;
        for (int i = 0; i < rows.Count; i++)
        {
            int r = rows[c.Name == "first" ? i : rows.Count - 1 - i];
            if (c.Where == null) return new RowValue(t.Name, r);
            var w = Chooses(Eval(c.Where, ctx.Inner(t, r)));
            if (w is ErrorValue) return w;
            if (w is not BoolValue holds) return Err("SR303", $"'where' needs true/false, but '{ctx.Formula.Slice(c.Where)}' is {Kind(w)}");
            if (holds.B) return new RowValue(t.Name, r);
        }
        // (No such row: what is read of it is of no row, as of the row after the last. See NoRowOf.)
        return EmptyValue.NoRow;
    }

    // A column of a row that is not there, `first(全体 where … after 開始 within 2min).時刻` where nothing came, or `次.時刻`
    // of a column or a value that holds such a row: there is no such row, as there is none after the last (`next`), so
    // how long until it, `… - 開始`, is empty and no mistake ("nothing near" is the finding). Told of what a formula
    // found: a cell of the data that names a row and is empty is an empty cell, and is said as ever. §11.123, §11.133.
    static Value NoRowOf(Value v, Column? column)
    {
        if (!ReferenceEquals(v, EmptyValue.Instance)) return v;
        while (column is { LinkedTo: { } to }) column = to;
        return column is null or { Kind: ColumnKind.Computed } ? EmptyValue.NoRow : v;
    }

    // ---- aggregates ----

    // A window (`prev`, `next`, `cumsum`, …) that reads the row asking. Written with a time after `this`, `next(id after
    // this within 50ms same file)`, what was meant is the value written next after the row, which is `first(id after
    // this …)` (as `last(id before this …)` is the one before): said so, from what was written. (It was said of `this.`,
    // which the formula did not write. Soro-Lab r128, DESIGN.md §11.433.)
    ErrorValue WindowReadsAsking(CallExpr call, string written)
    {
        if (call.Name is "next" or "prev" && Regex.IsMatch(written, @"\s(?:after|before|around|during|at)\s+this\b"))
        {
            string rest = written[(written.IndexOf('(') + 1)..];
            return Err("SR216", $"{call.Name}(…) goes along the rows in the table's order, the row right {(call.Name == "next" ? "after" : "before")} each (`{call.Name}(COLUMN by KEY)`), and reads no time about `{This}`. "
                + $"The value written first after a row is `first({Regex.Replace(rest, @"\bbefore(\s+this\b)", "after$1")}` (rows that hold none passed over), the one last before it `last({Regex.Replace(rest, @"\bafter(\s+this\b)", "before$1")}`");
        }
        return Err("SR216", $"`{This}.` is not read in {call.Name}(…): which rows it goes along is the same for every row that asks. The rows that hold what this row holds are said with `same COLUMN`; rows held against this row another way, with an aggregate: count(where month <= {This}.month), sum(amount where month <= {This}.month)");
    }

    // Which rows an aggregate runs over:
    //   sum(取引.金額 …)  a column written with its table: every row of that table
    //   sum(金額)          in a pivot: the rows of the source behind this row (and, in `cell`, this column)
    //   sum(金額)          elsewhere: every row of this table
    // `same a, b` keeps the rows whose a and b equal this row's; `where` keeps the rows it is true for.
    // cumsum and prev run over this table in order (`sort`), up to this row.
    // Where the table is narrowed (Ctx.Among: on a row an aggregate of a group goes over, on a row a question lists),
    // "this table" is those rows, for the windows and for an aggregate without a table's name: DESIGN.md §11.124.
    Value Aggregate(CallExpr call, Ctx ctx)
    {
        bool window = call.IsWindow;
        // (Which rows of a window count, and what is added up along them, is worked out once for all the rows that ask:
        // nothing of the row asking is read there. The rows like it are `by`; held against it, an aggregate. §11.257.)
        if (window && ReadsAsking(call))
            return WindowReadsAsking(call, ctx.Formula.Slice(call));
        if (window) ctx = AlongNamed(call, ctx);
        // (`max(count())`: an aggregate of an aggregate of the same rows. §11.300.)
        // (The table it goes over is looked for only where there is such an aggregate within it.)
        if (!window && OfTheSameRows(call.Arg) != null
            && SameRowsWrong(call, ctx.Formula, QualifiedTable(call, ctx) ?? (ctx.Pivot != null ? ctx.Table!.Source : ctx.Group?.Source ?? RunSource(ctx.Table) ?? ctx.Table)) is { } again) return again;
        // (`count(重さ = "Error")`: true and false are both values. §11.338.)
        if (TruthCountedWrong(call, ctx.Formula, null) is { } truth) return truth;
        // `count(全体 where …)`, `count(終わらないジョブ)`: the rows of a table, named by itself (DESIGN.md §11.105).
        TableData? counted = null;
        if (CountedTable(call, ctx) is { } named) (counted, call) = (named, call with { Arg = null });
        // `max(studio where 内容 has "…")`, written as `first(studio where …)` is: a table where a column goes. Said with
        // the formula that is meant, the table's column of times in it for the first or the last of them: "write
        // max(TABLE.column)" was the shape of it only, and was puzzled over. DESIGN.md §11.169.
        else if (!window && call.Name is not ("first" or "last") && call.Arg is PathExpr { Segs: [NameSeg tabled] } && _tables.TryGetValue(tabled.Name, out var table) && !IsColumnHere(tabled.Name, ctx))
        {
            var time = call.Name is "min" or "max" ? TimeOf(table) : null;
            string rest = ctx.Formula.Slice(call)[(ctx.Formula.Slice(call).IndexOf(tabled.Name, StringComparison.Ordinal) + tabled.Name.Length)..];
            // (The columns it lists, read as a fact: a column added to the table the subset is of, `col f_5` under it, and
            // the cell kept saying the columns without it. Random edits, number 640; DESIGN.md §11.363.)
            Listed(FactKey.Shown, table);
            return Err("SR212", $"'{call.Name}' is of a column, and '{tabled.Name}' is a table: write {call.Name}({tabled.Name}.{time?.Name ?? "COLUMN"}{rest}"
                + (time != null ? $" for the {(call.Name == "max" ? "last" : "first")} of its times" : "") + $" (its columns: {string.Join(", ", table.Shown.Select(c => c.Name))})");
        }
        var source = window ? null : counted ?? QualifiedTable(call, ctx);
        // The rows are only read here, never changed: a pivot's rows are used as they are, and "all of them" is not written out.
        IReadOnlyList<int> rows;
        PivotGroups? pivot = null;
        var among = ctx.Narrowed;
        if (source is { Built: false }) return Unmade(source);
        // (A table named is the whole of it, and what is read on its rows is read of the whole.)
        // (Of a pivot by two columns or more, "every row" is the combinations some row of its source stands behind, as
        // it is listed: one of none is a row nobody sees, with nothing in `min(時刻)` and nought in `count()`.
        // `count(稼働)` said 12 of a pivot shown as 7 rows, and `all(稼働 where …, any(全体 before 開始))` was false
        // for the five that began at no time. DESIGN.md §11.171.)
        bool entire = false;
        // (Named in a column of its own, `sum(P.n)` under P, it is the pivot as its columns see it: every group. Had.)
        if (source != null) { rows = (InOwnColumn(source, ctx) ? Solid(source) : Had(source)) ?? new AllRows(source.RowCount); entire = true; ctx = ctx.Amid(among = null); }
        else if (!window && ctx.Pivot != null) { source = ctx.Table!.Source!; pivot = ctx.Pivot; rows = []; }
        else if (!window && ctx.Group is { } asked) { source = asked.Source; rows = asked.Rows; ctx = ctx.Amid(asked); }
        // (On a row of a pair of runs: the rows of its run, as the rows behind a row of a pivot. DESIGN.md §11.435.)
        else if (!window && RunSource(ctx.Table) is { } ofRuns)
        {
            if (RunRows(ctx.Table!, ctx.Row, ofRuns, ctx.Formula, out var run) is { } wrong) return wrong;
            source = ofRuns; rows = run.Rows; ctx = ctx.Amid(run);
        }
        else if (ctx.Table != null) { source = ctx.Table; rows = among?.Rows ?? (window ? null : Solid(source)) ?? new AllRows(source.RowCount); entire = among == null; }
        // (One row by its name, `count(完了後の待ち)` of `mark 完了後の待ち = first(…)`: said as what it is. It was "unknown
        // name", with a table of a name near it offered and the name itself among the values listed. Soro-Lab r59.)
        else if (call.Arg is PathExpr { Segs: [NameSeg { Name: var one }] } && _values.TryGetValue(one, out var aValue) && ReadValue(aValue) is RowValue marked)
            return Err("SR212", $"'{one}' is one row of '{Of(marked).Name}', and '{call.Name}' is of the rows of a table: of that row, its columns ({one}.COLUMN); "
                + $"the rows a condition keeps, by a name: `subset NAME where CONDITION` under '{Of(marked).Name}', then {call.Name}(NAME)");
        // (A table's name a letter wrong, `count(ジョフ)` where no row asks: the name is what is wrong, and is said as
        // any name nothing is called by, with the one that was meant.)
        else if (call.Arg is PathExpr { Segs: [NameSeg { Name: var alone }] } && TableNames().Length >= 0 && Meant(alone, NamedTables).Length > 0) return UnknownName(alone, ctx);
        // (Nor the name of a column anywhere, `count(ジョブ一覧)`: "has no table here: write count(TABLE.column)" said nothing of
        // the name, and gave none of the tables. DESIGN.md §11.416.)
        else if (!window && call.Arg is PathExpr { Segs: [NameSeg { Name: var head }, ..] } && TableNames().Length >= 0 && !_tables.ContainsKey(head) && !_values.ContainsKey(head) && !Tables.Any(t => t.Find(head) != null)) return UnknownName(head, ctx);
        // (A window where no row asks, `{{ next(稼働.開始 where 開始 = 中断.開始) }}` in a page: it was told to write
        // next(TABLE.column), which it had. A window goes along the rows of the table its column is of; the row after
        // another, where no row asks, is `first(… after …)`. DESIGN.md §11.329.)
        else if (window)
            return Err("SR212", $"'{call.Name}' goes along the rows of the table it is a column of (`col NAME = {call.Name}(…)` under that table), and here no row asks"
                + call.Name switch
                {
                    "next" => ": the row after another, by time, is first(TABLE after ROW) (after a row of a pair or a pivot began, first(TABLE after ROW.COLUMN))",
                    "prev" => ": the row before another, by time, is last(TABLE before ROW)",
                    _ => "",
                });
        else if (call.Arg is CallExpr { OfTable: null } placeFn && PlaceFunctions.Contains(placeFn.Name))
            return Err("SR212", $"'{call.Name}' has no table here: of the rows of a table, write {call.Name}(TABLE.{placeFn.Name}(){(call.Where != null ? " where …" : "")}) (tables: {TableNames()})");
        // (`max(count(失敗 same 元))`, the most of any 元: over groups, which `same` makes none of. §11.399.)
        else if (call.Arg is CallExpr { IsAggregate: true, By.Count: > 0, Arg: PathExpr { Segs: [NameSeg { Name: var grouped }, ..] over } } of && _tables.ContainsKey(grouped))
            return Err("SR212", $"`same` within {of.Name}(…) keeps the rows alike the row that asks, and makes no groups: over the groups, {call.Name}({grouped}{(of.Where != null ? $" where {ctx.Formula.Slice(of.Where).Trim()}" : "")} by {string.Join(", ", of.By.Select(BookParser.Said))}, {of.Name}({string.Join(".", over.Skip(1).OfType<NameSeg>().Select(s => s.Name))}))");
        else return Err("SR212", $"'{call.Name}' has no table here: write {call.Name}(TABLE.column)" + (call.Name is "first" or "last" ? $" for a value, {call.Name}(TABLE where CONDITION) for a row" : ""));

        // (prev and next on a row of a file's table: of its chunk, and what came from outside it, DESIGN.md §11.49.)
        if (window && among == null && WindowByChunks(call, ctx) is { } chunked) return chunked;

        // (Which rows the table has is read: an aggregate over them is of them all, not of the row asking.)
        Note(source.Rows);
        if (call.Arg == null && call.Name is not ("count" or "rank")) return Err("SR216", $"'{call.Name}' needs something to work on: {call.Name}(COLUMN)");
        if (call.Sort != null && !window && call.Name is not ("first" or "last" or "list" or "listDistinct")) return Err("SR214", "'sort' belongs to cumsum, prev, next, rank, first and last, to list and listDistinct, and to an aggregate of the `last` rows, where the order of the rows matters");

        // A plain column (金額, or 取引.金額 of the table being read) is read straight from its cells;
        // anything more is calculated on each row.
        var direct = PlainColumn(call.Arg, source);

        if (pivot != null)
        {
            // In a pivot, a plain column over a row or a cell comes from the chunks' subtotals, of the rows a condition
            // keeps when there is one (DESIGN.md §11.20). The list of the rows behind it is made only when that cannot
            // be: a formula, a condition that cannot be told chunk by chunk, or a cell among them that is empty or failed
            // and has to be named.
            if (call.By.Count == 0 && (call.Arg == null || direct != null) && pivot.Quick(call.Name, direct, ctx.Row, ctx.Cell, ctx.Formula, call.Where) is { } quick) return quick;
            rows = pivot.Rows(ctx.Row, ctx.Cell);
            // (What it reads on each of them, a window or an aggregate, is of the rows behind the pivot's row: of a cell,
            // those of its row too, as the columns spread out share the rows of one group between them.)
            // (One for the row of the pivot: what is worked out of its rows is there for every cell and column of it.)
            ctx = ctx.Amid(pivot.Narrowed(ctx.Row, source));
        }

        // The rows, step by step: those of the same values as this row (`by`), those a condition keeps (`where`), and of a
        // window (cumsum, prev, next) those before this row in the order. Each step answers itself when it can.
        if (window) { if (InWindow(call, ctx, source, ref rows, direct, among) is { } windowed) return windowed; }
        else
        {
            // (Of a whole table, or of the rows it is narrowed to: what a group of them comes to is the same on each row that asks.)
            bool everyRow = rows is AllRows, all = entire || everyRow || among != null;
            // (So many rows from the row that asks, before those alike it are looked for: a few, not a group. See RowsBeside.)
            if (entire && SaysRowsFrom(call.Where) && WrongMoment(call.Where!, ctx.Quiet(), source, Counted(call)) == null && RowsBeside(call.Where, ctx, source) is { } beside) rows = beside;
            if (MatchedBy(call, ctx, source, ref rows, out var here) is { } unmatched) return unmatched;
            // (All the rows a table is narrowed to: kept with them however few, once for the rows of a group that ask it,
            // `count(where 金額 > avg(金額))` in a pivot of many small groups.)
            // (And all the rows of a table under a condition, or of a formula, with no `by`: the one group every row is of.
            // `count(where price > floor)` in a column counted the table again on each of its rows: 5,000 rows took 14
            // seconds. A plain column alone is kept below, as a whole column. DESIGN.md §11.173.)
            bool together = here.Length > 0 ? rows.Count > FewRows : among != null || rows.Count > FewRows && (call.Where != null || direct == null);
            if (all && together && OfItsGroup(call, source, ctx)) return OfGroup(call, ctx, source, rows, here, direct, among);
            if (!(everyRow && KeptOfGroup(call, ctx, source, here, ref rows)) && KeptWhere(call, ctx, source, ref rows) is { } told) return told;
            ctx = AlongKept(call, ctx, source, ref rows);
        }

        // A whole column of a table comes to the same on whatever row asks: `price / sum(price)` adds the column up once, not once a row.
        // (Not where which percentile is of the row that asks, `percentile(t.数, this.率)`: every row was told what the
        // first to ask came to.)
        bool whole = direct != null && (entire || rows is AllRows) && call.By.Count == 0 && call.Where == null && !window && (call.Args.Count == 0 || call.Args.All(SameForEveryRow));
        return whole ? OfWholeColumn(call, ctx, source, rows, direct) : OverRows(call, ctx, source, rows, direct);
    }

    // A window whose column is said of a table, `prev(logs.内容 by 元)`, asked on a row of a subset of it (`all(失敗, prev(logs.内容
    // by 元) has "…")`) or of a table that only takes rows of it: that row is a row of logs too (§11.394), and the window
    // goes along the rows of the table it names, as it does under a question's or a pivot's `where` (§11.359). It was "a
    // whole column", while `prev(内容 by 元)` there is of the subset's own rows. Soro-Lab r105, DESIGN.md §11.397.
    Ctx AlongNamed(CallExpr call, Ctx ctx)
    {
        if (ctx.Table is not { Source: not null } on || !OnlyTakes(on) || QualifiedTable(call, ctx) is not { Built: true } named || ReferenceEquals(named, on)) return ctx;
        return RowIn(named, on, ctx.Row) is >= -1 and var row ? new Ctx(named, row, ctx.Outer, ctx.Formula, ctx.Trace) { Asking = ctx.Asking } : ctx;
    }

    // The row of `named` that a row of a table taking its rows from it is (-1 of -1: no row, but of that table); -2:
    // the table takes none from it, or takes them of several.
    int RowIn(TableData named, TableData t, int row)
    {
        while (OnlyTakes(t))
        {
            Note(t.Rows);
            if (t.Columns.Any(c => c.Joined != null)) return -2;
            (t, row) = (t.Source!, row < 0 ? -1 : t.SourceRow(row));
            if (ReferenceEquals(t, named)) return row;
        }
        return -2;
    }

    // Of a pivot by two columns or more that has combinations no row of its source stands behind: the others, the rows
    // it is listed with, in the pivot's own order (its `sort` is the order it is made in; what its `top` leaves of them: Had). Null of
    // any other table: every row.
    public IReadOnlyList<int>? SolidRows(TableData t) => Had(t);

    // The rows a pivot has, for what reads it from outside (a formula that names it, a table, a pivot or a fit made
    // from it, a sheet written of it): those `Solid` gives, and of a pivot that says `top` the first so many in its
    // order, as it is listed. Null: every row. `top` was only how many rows a pivot is listed with: `count(warnTop)` of
    // a pivot shown as 10 rows said 181, `sum(warnTop.n)` was of them all, `last(warnTop)` of the tenth, and a table
    // made from it had the 181, with nothing said. One meaning, as `sort` has since §11.406: the pivot's rows are those
    // it lists. Its own columns are calculated before any is cut, of all its groups (`col share = n / sum(n)` is the
    // share of them all, and what the order is by cannot be of the rows the order leaves): they go by `Solid`.
    // Soro-Lab r134, DESIGN.md §11.519.
    IReadOnlyList<int>? Had(TableData t) => CutByTop(t) ? Standing(t)!.Had : Solid(t);

    internal static bool CutByTop(TableData t) => t.Decl.IsPivot && t.Decl.Top != null;

    // Whether what is asked is a column of this pivot, one that says `top`, on a row of it: there the pivot is all its
    // groups, as its columns are calculated before any row is cut. (By the formula, not by the row alone: a question's
    // `count(P where n >= avg(P.n))` is on a row of P too, and reads P from outside.)
    static bool InOwnColumn(TableData t, Ctx ctx) => ReferenceEquals(t, ctx.Table) && CutByTop(t) && t.Decl.Cols.Any(c => ReferenceEquals(c.Formula, ctx.Formula));

    // Whether a row of a pivot is one it has: not one its `top` leaves out (a row found by its key, `P["c"]`, a cell of
    // a column `: P`).
    bool IsHad(TableData t, int row) => !CutByTop(t) || Standing(t) is not { } standing || standing.Place[row] < Math.Min(t.Decl.Top!.Value, standing.Solid);

    IReadOnlyList<int>? Solid(TableData t)
    {
        if (t.Groups is not { Sets.Length: >= 2 } groups) return null;
        // (Kept by the groups, which are made again when the rows behind them change.)
        return _solid.GetValue(groups, _ =>
        {
            var solid = new List<int>(t.RowCount);
            for (int r = 0; r < t.RowCount; r++) if (groups.Rows(r).Count > 0) solid.Add(r);
            return new Tuple<IReadOnlyList<int>?>(solid.Count == t.RowCount ? null : solid);
        }).Item1;
    }
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<PivotGroups, Tuple<IReadOnlyList<int>?>> _solid = new();

    // The rows of a pivot in the order they stand in (`sort` under it), where that is not the order of its keys, or some
    // of its combinations have no row behind them (those last, from the place `Solid` on): what a window goes along, and
    // what a table or a pivot made from it takes them in. `sort` was only how the pivot is shown: `cumsum(n)` beside `sort
    // n desc` added up in the order of the keys, `prev(…)` was of another row than the one above, and `table X from P`
    // was back in the order of the keys, where of a table with a `sort` all three go by it. DESIGN.md §11.406.
    // (`Had`: of a pivot that says `top`, the rows it leaves, as they stand in the table; null where it cuts none and
    // every row has rows behind it.)
    sealed record PivotOrder(int[] Place, int Solid, IReadOnlyList<int>? Had);

    internal static bool Sorts(TableData t) => t.Decl.IsPivot && SortOf(t).Count > 0;

    PivotOrder? Standing(TableData t)
    {
        var solid = Solid(t);
        if (!Sorts(t) && solid == null && !CutByTop(t)) return null;
        Calc? known;
        lock (_standing) _standing.TryGetValue(t, out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                var rows = solid == null ? Enumerable.Range(0, t.RowCount).ToList() : [.. solid];
                var keys = new List<(Column, bool)>();
                foreach (var (name, descending) in SortOf(t)) if (t.Find(name) is { } c) keys.Add((c, descending));
                var place = new int[t.RowCount];
                Array.Fill(place, rows.Count);
                var order = Sorted(t, rows, keys);
                for (int i = 0; i < order.Length; i++) place[order[i]] = i;
                IReadOnlyList<int>? had = solid;
                if (CutByTop(t) && t.Decl.Top is int top && order.Length > top) had = [.. order.Take(top).Order()];
                return new PivotOrder(place, order.Length, had);
            });
            lock (_standing) _standing[t] = known;
        }
        else Recall(known);
        return (PivotOrder)known.Made!;
    }

    readonly Dictionary<TableData, Calc> _standing = new(ReferenceEqualityComparer.Instance);

    // Of `by K` with a condition the ways over the whole table tell (`any(logs where 発信 = "X" before this within 1s by
    // 元)`): the rows they find, those of them whose K is this row's. `by` kept the rows of the group first, and none of
    // those ways is of some rows of a table: each row that asked went over the rows of its group, a file of a log, the
    // rows times the rows (16,000 rows took 8 seconds; DESIGN.md §11.363). Matched as `by` matches them (SameBy). False:
    // not told so, and the rows of the group are asked as ever: no such way, a row where the condition or a cell of K
    // fails, or more rows found than the group has.
    // (Asked only where the group is of every row of the table: what the ways find is of them all. Of the rows behind a
    // row of a pivot, or of a question's group, the rows of the others came in with them. DESIGN.md §11.380.)
    bool KeptOfGroup(CallExpr call, Ctx ctx, TableData source, Value[] here, ref IReadOnlyList<int> group)
    {
        if (here.Length == 0 || call.Where == null || WrongMoment(call.Where, ctx.Quiet(), source, Counted(call)) != null) return false;
        var found = KeptInTime(call.Where, ctx, source) ?? KeptByAsker(call.Where, ctx, source);
        if (found == null)
        {
            found = KeptInTime(call.Where, ctx, source, true, out var nearWrong);
            if (nearWrong != null) return false;
        }
        if (found == null || found.Count > group.Count || FailedBefore(call.Where, ctx, source) != null) return false;
        var columns = call.By.Select(name => source.Find(name)!).ToArray();
        var kept = new List<int>();
        foreach (int r in found)
        {
            // (What cannot be held against this row's is the mistake the rows of the group say.)
            bool mine = true;
            for (int b = 0; b < columns.Length; b++)
            {
                if (SameBy(Read(source, r, columns[b]), here[b]) is not { } same) return false;
                mine &= same;
            }
            if (mine) kept.Add(r);
        }
        group = kept;
        return true;
    }

    // The rows whose `by` columns hold what this row's do (`here`). An error: what was wrong.
    Value? MatchedBy(CallExpr call, Ctx ctx, TableData source, ref IReadOnlyList<int> rows, out Value[] here)
    {
        if (ByHere(call, ctx, source, out here) is { } wrong) return wrong;
        if (rows is AllRows) return GroupRows(call, source, here, ref rows);
        for (int b = 0; b < here.Length; b++)
            if (MatchedOn(call.By[b], here[b], source, b == 0, ref rows) is { } unmatched) return unmatched;
        return null;
    }

    static ErrorValue ByUnasked(string name, TableData source)
    {
        // (A formula, `by: find(…)`, as it is written; a pivot names it.)
        bool formula = name.StartsWith(BookParser.KeyedBy, StringComparison.Ordinal);
        name = BookParser.Said(name);
        string pivot = formula ? $"`rows NAME = {name}`" : $"`rows {name}`";
        return Err("SR212", $"`same {name}` with no row named before it keeps the rows whose {name} is that of the row that asks, and here no row asks: straight after a row, it is of that row, `after spot same {name}` (a mark, a value, or `last(…)`); with no time, `where {name} = spot.{name}`; of each {name} apart, an aggregate over the groups, max({source.Name} by {name}, count()), or a pivot of '{source.Name}' with {pivot}");
    }

    // What this row holds in each column of `by`. An error: the table has no such column, or the cell failed.
    Value? ByHere(CallExpr call, Ctx ctx, TableData source, out Value[] here)
    {
        here = call.By.Count == 0 ? [] : new Value[call.By.Count];
        for (int b = 0; b < here.Length; b++)
        {
            var name = call.By[b];
            if (source.Find(name) == null) return Err("SR213", $"'{source.Name}' has no column '{BookParser.Said(name)}' to match by (columns: {ColumnNames(source)})");
            // (Where no row asks, a mark's, a value's, a page's: `by` has no row to be like, and was "unknown name 'wc'",
            // said of a column the table has. The same value as a row of a mark is said as it is. Soro-Lab r90, §11.347.)
            if (ctx.Table == null && ctx.Group == null && ctx.Pivot == null) return ByUnasked(name, source);
            // (`after this.終了 same 元`: of the row 終了 is. DESIGN.md §11.415.)
            here[b] = call.ByOf?[b] is { } whose ? Eval(whose, ctx.Quiet().Asked()) : Eval(new PathExpr([new NameSeg(name)], 0, 0), ctx.Quiet());
            if (here[b] is ErrorValue) return here[b];
        }
        return null;
    }

    // The group those name, as a text to keep what it came to by. (An empty cell is not the empty text, as the index
    // matches them: its group is another, DESIGN.md §11.52. Of what kind each is, too: 1 and "1" are not matched alike. A
    // length of time to its tick, and a row by its place: what is shown of them may be the same of two.)
    string GroupText(Value[] here)
    {
        // (Identity: of a unit, a part of a hundred, letters that join the parts, as the values themselves are told apart.
        // After the first column an empty cell is the empty text, as `by` matches them (GroupKey, GroupOf, DESIGN.md §11.52):
        // the rows of a pair by two columns were grouped otherwise when they ended than when they were counted. Code
        // review of 2026-12-21, 10.)
        return Identity(here);
    }

    // Of a whole table, the rows of a group: looked up, of several columns in an index of them together. (Each column after
    // the first was searched for among the rows the ones before it matched, on every row that asked: the rows times the
    // rows, and `by 発信, 版` of a log of 33,690 lines took four minutes. DESIGN.md §11.118.) An error: what was wrong.
    Value? GroupRows(CallExpr call, TableData source, Value[] here, ref IReadOnlyList<int> rows)
    {
        if (here.Length == 0) return null;
        if (here.Length == 1) return MatchedOn(call.By[0], here[0], source, true, ref rows);
        bool told = true;      // (no column in which the search would stop)
        for (int b = 0; b < here.Length && told; b++) told = Matching(source, source.Find(call.By[b])!, here[b]) is { Rows: not null };
        if (told)
        {
            rows = IndexOfGroups(call, source).GetValueOrDefault(GroupKey(here), NoRows);
            return null;
        }
        // Where the search would stop in one of the columns (a cell failed), it is made, once a group: the cell it stops at
        // may be of another one.
        var at = (source, string.Join('\u001f', call.By), GroupText(here));
        Calc? known;
        lock (_groupsSearched) _groupsSearched.TryGetValue(at, out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                IReadOnlyList<int> matched = new AllRows(source.RowCount);
                for (int b = 0; b < here.Length; b++)
                    if (MatchedOn(call.By[b], here[b], source, b == 0, ref matched) is { } unmatched) return unmatched;
                return matched;
            });
            lock (_groupsSearched) _groupsSearched[at] = known;
        }
        else Recall(known);
        if (known.Made is ErrorValue wrong) return wrong;
        rows = (IReadOnlyList<int>)known.Made!;
        return null;
    }

    readonly Dictionary<(TableData Table, string By, string Group), Calc> _groupsSearched = new();

    // The rows of a table by what they hold in several columns, made once for those columns. (Asked only where no cell of
    // them failed: Matching says so first.)
    Dictionary<Value[], List<int>> IndexOfGroups(CallExpr call, TableData source)
    {
        var at = (source, string.Join('\u001f', call.By));
        Calc? known;
        lock (_groupIndexes) _groupIndexes.TryGetValue(at, out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                var columns = call.By.Select(name => source.Find(name)!).ToArray();
                var made = new Dictionary<Value[], List<int>>(new SameValues());
                for (int r = 0; r < source.RowCount; r++)
                {
                    var key = new Value[columns.Length];
                    for (int b = 0; b < key.Length; b++) key[b] = Read(source, r, columns[b]);
                    key = GroupKey(key);
                    if (!made.TryGetValue(key, out var list)) made[key] = list = [];
                    list.Add(r);
                }
                return made;
            });
            lock (_groupIndexes) _groupIndexes[at] = known;
        }
        else Recall(known);
        return (Dictionary<Value[], List<int>>)known.Made!;
    }

    // What a row's values are matched by, together. (After the first column an empty cell is the empty text, as a search row
    // by row has it and the windows over the chunks do: GroupOf.)
    Value[] GroupKey(Value[] values) =>
        [.. values.Select(MatchKey)];

    readonly Dictionary<(TableData Table, string By), Calc> _groupIndexes = new();

    sealed class SameValues : IEqualityComparer<Value[]>
    {
        public bool Equals(Value[]? a, Value[]? b) => a.AsSpan().SequenceEqual(b);
        public int GetHashCode(Value[] values)
        {
            var hash = new HashCode();
            foreach (var v in values) hash.Add(v);
            return hash.ToHashCode();
        }
    }

    // A group of at most this many rows is added up for each row that asks: no more than keeping what it came to.
    const int FewRows = 64;

    // Whether an aggregate comes to the same on every row of a group: what it works on and its `where` read nothing but
    // the rows it goes over.
    bool OfItsGroup(CallExpr call, TableData source, Ctx ctx) =>
        (call.Arg == null || OfItsRows(source, call.Arg, ctx)) && (call.Where == null || OfItsRows(source, call.Where, ctx))
        && call.Args.All(a => a is NumberLit);

    // What an aggregate by columns comes to over a group, worked out once a group: added up again on every row, it was the
    // rows times the rows of a group (`sum(量 same 発信)` of 16,000 rows of two 発信 took half a minute, DESIGN.md §11.118).
    // (`among`: of the rows the table is narrowed to, which they are.)
    Value OfGroup(CallExpr call, Ctx ctx, TableData source, IReadOnlyList<int> rows, Value[] here, Column? direct, RowSet? among = null)
    {
        var at = (call, source, GroupText(here));
        Calc? known;
        if (among != null) known = among.Kept<Calc>(call, at.Item3, 'g');
        else lock (_ofGroups) _ofGroups.TryGetValue(at, out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                var kept = rows;
                if (KeptWhere(call, ctx, source, ref kept) is { } told) return told;
                var along = AlongKept(call, ctx, source, ref kept);
                return OverRows(call, along, source, kept, direct);
            });
            if (among != null) among.Keep(call, at.Item3, 'g', known);
            else lock (_ofGroups) _ofGroups[at] = known;
        }
        else Recall(known);
        return (Value)known.Made!;
    }

    readonly Dictionary<(CallExpr Call, TableData Table, string Group), Calc> _ofGroups = new();

    // A window in what an aggregate works on (`median(next(robot.時刻) - robot.時刻 where 接続失敗)`) goes along the rows
    // the aggregate counts, those its `where` and `by` keep, in the table's order: as in a pivot (the rows of the group)
    // and in a question (the rows its `where` keeps). It went along every row of the table, and the median above was
    // of the time from each failure to the next line of any kind: the same by chance, and the longest 2 minutes where
    // the failures were apart for a day. Every reading of logs since r43 wrote the question's form in a page for it.
    // (A column of the table is the window along all of its rows: `col 次まで = next(時刻) - 時刻`, then max(robot.次まで
    // where …).) Soro-Lab r72, DESIGN.md §11.316.
    Ctx AlongKept(CallExpr call, Ctx ctx, TableData source, ref IReadOnlyList<int> rows)
    {
        if (call.Where == null && call.By.Count == 0 || !WindowIn(call.Arg)) return ctx;
        var ordered = rows.ToArray();
        bool inOrder = true;
        for (int i = 1; i < ordered.Length && inOrder; i++) inOrder = ordered[i] > ordered[i - 1];
        if (!inOrder) Array.Sort(ordered);
        rows = ordered;
        return ctx.Amid(new RowSet(source, ordered));
    }

    // A window (prev, next, cumsum, rank, `last N`) in a formula, not within an aggregate of its own rows.
    static bool WindowIn(Expr? e) => e?.Any(static x => x is CallExpr { IsWindow: true }, Expr.OutsideAggregates) == true;

    Value OverRows(CallExpr call, Ctx ctx, TableData source, IReadOnlyList<int> rows, Column? direct)
    {
        if (call.Name == "count" && call.Arg == null) return new NumberValue(rows.Count, Unit.None);
        if (call.Name == "count" && TruthCountedWrong(call, ctx.Formula, source) is { } truth) return truth;
        if (PlaceOrderedWrong(call, ctx.Formula, source) is { } placed) return placed;
        // Rows found by where a time or a value falls among the rows in order (KeptInTime, KeptByOrder): what a column of
        // them adds up to, and its least and most, are told from the rows in that order, with no cell of them read.
        // (Of a formula of the rows too, `sum(price * qty after 時刻)`: worked out for each row once, and told as a column is.)
        if (rows.Count > 0 && call.Name is "count" or "sum" or "avg" or "min" or "max" && call.Arg is not CallExpr { Name: ExprParser.Weighted }
            && (rows is ArraySegment<int> or RowsApart) && (rows is RowsApart apart ? apart.Found : (ArraySegment<int>)rows) is { Array: { } all } found
            && (direct != null || call.Arg != null && OfItsRows(source, call.Arg, ctx)))
        {
            if (call.Name == "count") { if (direct != null ? Full(source, direct) : Along(source, null, call.Arg, ctx, all) != null) return new NumberValue(rows.Count, Unit.None); }
            else if (Along(source, direct, call.Arg, ctx, all) is { } along)
            {
                string text = ctx.Formula.Slice(call.Arg!);
                int from = found.Offset, to = found.Offset + found.Count;
                // (What it comes to is put through what adds values up, as one value: its unit and how it is shown are that one's.)
                if (call.Name is "sum" or "avg" && along.Sums is { } sums)
                {
                    decimal total;
                    try { total = sums[to] - sums[from]; }
                    catch (OverflowException) { return Err("SR303", $"the {call.Name} of '{text}' is too large a number"); }
                    return Combine(call.Name, [along.Sample! with { N = call.Name == "sum" ? total : total / found.Count }], text, 50);
                }
                if (call.Name is "min" or "max" && along.Least != null)
                {
                    int row = all[Extreme(call.Name == "min" ? along.Least : along.Most!, along.Keys!, from, to, call.Name == "min")];
                    return Combine(call.Name, [direct != null ? Read(source, row, direct) : Held(call.Arg!, ctx.Inner(source, row))], text, 50);
                }
            }
        }
        return AggregateOver(call, ctx, source, rows, direct);
    }

    // A column of rows in an order they were found in: what its cells add up to before each place (numbers of one unit,
    // shown one way), and the place of the least and of the most of any stretch of them (a tree over the places; of one
    // kind, none empty). Null where the cells do not allow it; null whole: a cell is empty or failed, which each row
    // read says. Found once for the rows and the column. DESIGN.md §11.175.
    sealed record AlongRows(decimal[]? Sums, NumberValue? Sample, decimal[]? Keys, int[]? Least, int[]? Most);

    AlongRows? Along(TableData t, Column? c, Expr? formula, Ctx ctx, int[] rows)
    {
        object of = (object?)c ?? formula!;
        Calc? known;
        lock (_along) _along.TryGetValue((rows, of), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                int n = rows.Length;
                decimal[]? sums = new decimal[n + 1], keys = new decimal[n];
                NumberValue? sample = null;
                Value? first = null;
                for (int i = 0; i < n; i++)
                {
                    Alive();
                    var cell = c != null ? Read(t, rows[i], c) : Eval(formula!, ctx.Inner(t, rows[i]));
                    if (cell is EmptyValue or ErrorValue) return null;
                    first ??= cell;
                    if (keys != null)
                    {
                        if (Placed(cell) is { } key && PlacedAs(cell) is var kind && kind == PlacedAs(first) && (kind == "time" || cell.GetType() == first.GetType())) keys[i] = key;
                        else keys = null;
                    }
                    if (sums != null)
                    {
                        if (cell is NumberValue number && (sample == null || number.Unit.Equals(sample.Unit) && number.Percent == sample.Percent && number.Plain == sample.Plain))
                        {
                            sample ??= number;
                            try { sums[i + 1] = checked(sums[i] + number.N); } catch (OverflowException) { sums = null; }
                        }
                        else sums = null;
                    }
                    if (keys == null && sums == null) return null;
                }
                int[]? least = null, most = null;
                if (keys != null && n > 0)
                {
                    // (A tree over the places, each node the place of the least, and of the most, under it: of two alike, the first.)
                    (least, most) = (new int[2 * n], new int[2 * n]);
                    for (int i = 0; i < n; i++) least[n + i] = most[n + i] = i;
                    for (int i = n - 1; i >= 1; i--)
                    {
                        least[i] = Better(least[2 * i], least[2 * i + 1], keys, true);
                        most[i] = Better(most[2 * i], most[2 * i + 1], keys, false);
                    }
                }
                return new AlongRows(sums, sample, keys, least, most);
            });
            lock (_along) _along[(rows, of)] = known;
        }
        else Recall(known);
        return known.Made as AlongRows;
    }

    readonly Dictionary<(int[] Rows, object Of), Calc> _along = new();

    static int Better(int a, int b, decimal[] keys, bool least) =>
        keys[a] == keys[b] ? Math.Min(a, b) : keys[a] < keys[b] == least ? a : b;

    // The place of the least (the most) of the places from one to before another, from the tree over them.
    static int Extreme(int[] tree, decimal[] keys, int from, int to, bool least)
    {
        int n = keys.Length, best = from;
        for (int lo = from + n, hi = to + n; lo < hi; lo >>= 1, hi >>= 1)
        {
            if ((lo & 1) == 1) best = Better(best, tree[lo++], keys, least);
            if ((hi & 1) == 1) best = Better(best, tree[--hi], keys, least);
        }
        return best;
    }

    // Whether every cell of a column holds something, and none failed: then `count(COLUMN)` of some of its rows is how
    // many rows they are, with no cell of them read. Asked of rows found by where a value falls among them (KeptInTime,
    // KeptByOrder): `count(t.id where price > least)` found its rows at once and then read the id of each, half the
    // table for every row that asked. Found once for the column. DESIGN.md §11.174.
    bool Full(TableData t, Column c)
    {
        Calc? known;
        lock (_full) _full.TryGetValue((t, c), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                Note(t.Rows);
                for (int r = 0; r < t.RowCount; r++)
                {
                    Alive();
                    if (Read(t, r, c) is EmptyValue or ErrorValue) return false;
                }
                return true;
            });
            lock (_full) _full[(t, c)] = known;
        }
        else Recall(known);
        return known.Made is true;
    }

    readonly Dictionary<(TableData Table, Column Column), Calc> _full = new();

    // Whether a cell of a column of `by` holds what this row's does, wherever a row is held against another so and not
    // looked up: as `=` has it, but of the first column (`first`) an empty cell is not the empty text, as the index has it
    // (Matching, GroupKey, GroupOf; DESIGN.md §11.52). Null: a cell that failed, or kinds that cannot be compared. (By `=`
    // alone, the way the rows were found decided which rows a group had. Code review of 2026-12-22, 1.)
    bool? SameBy(Value there, Value here) =>
        there is ErrorValue ? null : Equal(there, here);

    // Of these rows, those whose column (the first of its `by` or not) holds a value. An error: what was wrong.
    Value? MatchedOn(string name, Value here, TableData source, bool first, ref IReadOnlyList<int> rows)
    {
        var col = source.Find(name)!;
        // Over a whole table, the rows that match are looked up, not searched for: each row of this table asks the
        // same question of the other one. Where the search would stop (a cell failed, a kind that cannot be compared),
        // that row says what it would; should it not, the search is made.
        if (rows is AllRows && Matching(source, col, here) is { } found)
        {
            if (found.Rows != null) { rows = found.Rows; return null; }
            var stopped = Read(source, found.Stop, col);
            if (stopped is ErrorValue) return stopped;
            if (Equal(stopped, here) == null) return Err("SR303", $"cannot match by '{name}': it is {Kind(stopped)} in '{source.Name}' and {Kind(here)} here");
        }
        var kept = new List<int>();
        foreach (int r in rows)
        {
            var there = Read(source, r, col);
            if (there is ErrorValue) return there;
            var eq = SameBy(there, here);
            if (eq == null) return Err("SR303", $"cannot match by '{name}': it is {Kind(there)} in '{source.Name}' and {Kind(here)} here");
            if (eq.Value) kept.Add(r);
        }
        rows = kept;
        return null;
    }

    // The rows a `where` keeps (chunk by chunk, when it can be told so). An answer: a count of them, or what was wrong.
    // (Of cumsum, prev and next, `where` says which rows count: the row asking need not be one of them. See Window.)
    // (`listed`: the rows themselves are wanted, of a count too, which is else answered without them: Workbook.RowsOfQuote.)
    Value? KeptWhere(CallExpr call, Ctx ctx, TableData source, ref IReadOnlyList<int> rows, bool listed = false)
    {
        if (call.Where == null) return null;
        // (A time that is none, `after`, `during`, `at` what is no moment: said once, before any row is asked. See WrongMoment.)
        // (Read without a word to one who asks how the cell came about: the ways below read it again, and tell it.)
        if (WrongMoment(call.Where, ctx.Quiet(), source, Counted(call)) is { } wrong) return wrong;
        // (`any(完了 after this within 3 rows)`: the rows so many from the row that asks, each asked the whole. See RowsBeside.)
        if (rows is AllRows && RowsBeside(call.Where, ctx, source) is { } beside) rows = beside;
        if (rows is AllRows && ctx.Table == null && KeptByChunks(call.Where, ctx.Formula, source) is { } chunks)
        {
            // (A value the condition names is listed with the answer, `M = …`, as where the rows are asked one by one:
            // told by the pieces of a file, `count(logs where after M)` showed none, and the same of a table made
            // from `logs` showed it. DESIGN.md §11.469.)
            if (ctx.Trace != null)
                call.Where?.Any(e => { if (e is PathExpr { Segs: [NameSeg { Name: var name }, ..] } named && Decl.Values.Any(v => v.Name == name)) Eval(named, ctx); return false; }, Expr.OutsideAggregates);
            if (!listed && call.Name == "count" && call.Arg == null) return new NumberValue(chunks.Sum(c => c.Of.Rows.Length), Unit.None);
            var kept = new List<int>();
            foreach (var (first, of) in chunks) foreach (int r in of.Rows) kept.Add(first + r);
            rows = kept;
            return null;
        }
        // (`count(ジョブ at 時刻)`: the rows that time is in. See KeptAt.)
        if (rows is AllRows && KeptAt(call.Where, ctx, source, out var heldWrong) is { } held) { rows = held; return FailedBefore(call.Where, ctx, source, also: heldWrong); }
        // (`count(t before 時刻)`, `sum(ms after 開始 within 5s)`: by the times of the rows in order. See KeptInTime.)
        if (rows is AllRows && KeptInTime(call.Where, ctx, source) is { } inTime) { rows = inTime; return FailedBefore(call.Where, ctx, source); }
        // (`count(t.id where gid = mine)`, asked from another table: the rows that hold the value, from the index of the column.)
        if (rows is AllRows && KeptByMatch(call.Where, ctx, source) is { } matched) { rows = matched; return FailedBefore(call.Where, ctx, source); }
        // (`count(t.id where price > least)`: the rows over what the row asking holds, by the column put in order.)
        if (rows is AllRows && KeptByOrder(call.Where, ctx, source) is { } ordered) { rows = ordered; return FailedBefore(call.Where, ctx, source); }
        // (`count(t.id where price > least and kind = mine)`: by one of them, and the others held against each row found.)
        if (rows is AllRows && KeptByAsker(call.Where, ctx, source) is { } asked) { rows = asked; return FailedBefore(call.Where, ctx, source); }
        // (`any(t where 一行目 starts 本文 around 時刻 within 1s)`: the rows of the time, each asked the rest. See KeptInTime.)
        if (rows is AllRows && KeptInTime(call.Where, ctx, source, true, out var nearWrong) is { } near) { rows = near; return FailedBefore(call.Where, ctx, source, also: nearWrong); }
        // (What a column is held against failed on the row that asks: the error, where the other parts keep a row. See PastAsker.)
        if (rows is AllRows && PastAsker(call.Where, ctx, source, false, out var past)) { rows = Array.Empty<int>(); return past; }
        if (rows is AllRows && WorthAsking(call.Where, ctx, source) is { } worth) rows = worth;
        var chosen = new List<int>();
        foreach (int r in rows)
        {
            var w = Chooses(Eval(call.Where, ctx.Inner(source, r)));
            if (w is ErrorValue) return w;
            if (w is not BoolValue wb) return Err("SR303", $"'where' needs true/false, but '{ctx.Formula.Slice(call.Where)}' is {Kind(w)}");
            if (wb.B) chosen.Add(r);
        }
        rows = chosen;
        return null;
    }

    // A window over the rows in their order: prev and next answer with the row before or after this one; cumsum, with
    // what the rows up to it add up to, or leaves those rows to be added up. Null: the rows are those.
    // (`among`: the rows the table is narrowed to here, DESIGN.md §11.124: the window is over them, in their order.)
    Value? InWindow(CallExpr call, Ctx ctx, TableData source, ref IReadOnlyList<int> rows, Column? direct, RowSet? among)
    {
        if (ByHere(call, ctx, source, out var here) is { } bad) return bad;
        string group = GroupText(here);
        if (call.Name == "rank") return Rank(call, ctx, source, here, group, among);
        int? last = null;
        if (call.Last != null)
        {
            // (The window is made once for all the rows that ask: not of the row asking, whose column a name alone was.)
            if (!SameForEveryRow(call.Last))
                return Err("SR303", $"`last` takes how many rows, the same for every row: a number written (`last 3`) or a value of the book, not '{ctx.Formula.Slice(call.Last)}'");
            var n = Eval(call.Last, ctx.Quiet().Asked());
            if (n is ErrorValue) return n;
            if (n is not NumberValue { Percent: false } count || !(count.Unit.IsNone || count.Unit.IsAny) || count.N < 1 || count.N != decimal.Truncate(count.N) || count.N > int.MaxValue)
                return Err("SR303", $"`last` needs how many rows, a whole number of 1 or more: '{ctx.Formula.Slice(call.Last)}' is {Kind(n)}");
            last = (int)count.N;
        }
        var (w, wrong) = Window(call, ctx, source, here, group, among);
        if (w == null) return wrong!;
        int at = w.At(ctx.Row);
        if (at < 0) return EmptyValue.Instance;
        // The rows that count (`where`), by their place in the order: the last before this row, the first after it.
        int found = Array.BinarySearch(w.Counting, at);
        int before = found >= 0 ? found - 1 : ~found - 1, after = found >= 0 ? found + 1 : ~found;
        // (A row between it and the one it answers with, of which it is not known whether it counts: what failed there.)
        if (call.Name == "prev")
            return w.Between(before < 0 ? -1 : w.Counting[before], at) ?? (before < 0 ? EmptyValue.NoRow : Held(call.Arg!, ctx.Inner(source, w.Order[w.Counting[before]])));
        // The row after it: what comes next (the time until the next line, of the line before a silence; with `where`,
        // the next answer after a request).
        if (call.Name == "next")
            return w.Between(at, after >= w.Counting.Length ? w.Order.Length : w.Counting[after]) ?? (after >= w.Counting.Length ? EmptyValue.NoRow : Held(call.Arg!, ctx.Inner(source, w.Order[w.Counting[after]])));
        int upTo = found >= 0 ? found + 1 : ~found;
        // Of the last so many rows that count, up to this one (this one among them when it counts): empty where there
        // are fewer, as a moving average of three is none on the first two rows. DESIGN.md §11.244.
        if (last is int many)
        {
            if (w.Between(upTo < many ? -1 : w.Counting[upTo - many], at, andTo: true) is { } untold) return untold;
            if (upTo < many) return EmptyValue.NoRow;
            var lastRows = new int[many];
            for (int i = 0; i < many; i++) lastRows[i] = w.Order[w.Counting[upTo - many + i]];
            rows = lastRows;
            return null;
        }
        if (w.Between(-1, at, andTo: true) is { } unsure) return unsure;
        if (Cumsum(call, ctx, source, w, group, direct, upTo, among) is { } summed) return summed;
        rows = [.. w.Counting.Take(upTo).Select(p => w.Order[p])];
        return null;
    }

    // `rank(by 部門 sort 金額 desc)`: where this row stands in the order of a column among the rows of its group (`by`) that
    // count (`where`): one more than how many of them come before it, so rows of the same value stand at the same place
    // (1, 1, 3), as Excel's RANK.EQ has it; `desc`, the largest first. A row whose value is empty has none, and is not
    // counted. The values of the rows that count are put in order once a group, not once a row. DESIGN.md §11.244.
    // (`Told`: the first of the keys that tells its kind, which a value is held against before it is looked for among them.)
    sealed record RankRows(Value[] Keys, Value? Told);
    readonly Dictionary<(CallExpr Call, TableData Table, string Group), Calc> _ranks = new();

    Value Rank(CallExpr call, Ctx ctx, TableData source, Value[] here, string group, RowSet? among)
    {
        var col = source.Find(call.Sort!);
        if (col == null) return Err("SR213", $"'{source.Name}' has no column '{SortSaid(call.Sort)}' to rank by (columns: {ColumnNames(source)})");
        Calc? known;
        if (among != null) known = among.Kept<Calc>(call, group, 'r');
        else lock (_ranks) _ranks.TryGetValue((call, source, group), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                IReadOnlyList<int> rows = among?.Rows ?? new AllRows(source.RowCount);
                if (among == null) { if (GroupRows(call, source, here, ref rows) is { } unmatched) return unmatched; }
                else
                    for (int b = 0; b < here.Length; b++)
                        if (MatchedOn(call.By[b], here[b], source, b == 0, ref rows) is { } unmatched) return unmatched;
                var keys = new List<Value>(rows.Count);
                Value? told = null;
                bool someHollow = Solid(source) != null;   // a combination of a pivot no row stands behind has no place
                for (int i = 0; i < rows.Count; i++)
                {
                    int r = rows[i];
                    if (someHollow && source.Groups!.Rows(r).Count == 0) continue;
                    if (call.Where != null)
                    {
                        var w = Chooses(Eval(call.Where, ctx.Inner(source, r)));
                        if (w is ErrorValue failed) return failed;
                        if (w is not BoolValue b) return Err("SR303", $"'where' needs true/false, but '{ctx.Formula.Slice(call.Where)}' is {Kind(w)}");
                        if (!b.B) continue;
                    }
                    var key = InOrder(Read(source, r, col));
                    if (key is ErrorValue) return key;
                    if (key is EmptyValue) continue;
                    // (Values that cannot all be put in one order: said, not sorted with a comparison that cannot say.)
                    if (told is { } before && !InOneOrder(key, ref told)) return Unranked(call, before, key);
                    told ??= key;
                    keys.Add(key);
                }
                keys.Sort((a, b) => Order(a, b) ?? 0);
                return new RankRows([.. keys], told);
            });
            if (among != null) among.Keep(call, group, 'r', known);
            else lock (_ranks) _ranks[(call, source, group)] = known;
        }
        else Recall(known);
        if (known.Made is not RankRows made) return (Value)known.Made!;
        var mine = InOrder(Read(source, ctx.Row, col));
        if (mine is ErrorValue or EmptyValue) return mine;
        var all = made.Keys;
        if (made.Told is { } kind && Order(kind, mine) == null) return Unranked(call, kind, mine);
        // How many come before it: of the smallest first, those less than it; of the largest first, those more.
        int lo = 0, hi = all.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            int o = Order(all[mid], mine)!.Value;
            if (call.Desc ? o <= 0 : o < 0) lo = mid + 1; else hi = mid;
        }
        return new NumberValue((call.Desc ? all.Length - lo : lo) + 1, Unit.None);
    }

    ErrorValue Unranked(CallExpr call, Value a, Value b) =>
        Err("SR303", $"cannot rank by '{SortSaid(call.Sort)}': its values must be of one kind to be put in order (numbers of one unit, dates and times, months, lengths of time or texts), and it holds {Kind(a)} and {Kind(b)}");

    // A value as what it is put in order by, where a window, `first`, `last` and `rank` go by one: false before true, and a
    // row by its key, as a `sort` line has them (one whose key is of several columns, by its place in its table). As they
    // are, neither can be held against another with `<` (Order). DESIGN.md §11.406.
    Value InOrder(Value v) => v switch
    {
        BoolValue b => new NumberValue(b.B ? 1 : 0, Unit.None),
        RowValue r => KeyOfRow(r) is var key && key is RowValue itself ? new NumberValue(itself.Row, Unit.None) : InOrder(key),
        _ => v,
    };

    // Which of two such values a window comes to first (`desc`: the largest first); one that is empty after them all, whichever
    // way, as a `sort` line has it. Null: they cannot be put in order.
    static int? Placed(Value a, Value b, bool desc) => (a, b) switch
    {
        (EmptyValue, EmptyValue) => 0,
        (EmptyValue, _) => 1,
        (_, EmptyValue) => -1,
        _ => Order(a, b) is int o ? desc ? -o : o : null,
    };

    // What a whole column comes to, worked out once for whatever row asks.
    // (What failed is said on every row that asks, as it is where it is worked out on each row: of what was read from
    // another cell, as that cell's, which says it itself. Said as told by the row that asked first, the finding named
    // whichever row the calculation came to first: another one in a book made from the one before than in one opened
    // anew. And of `first(TABLE …)`, of a group's row and of `rank`, alike. DESIGN.md §11.245.)
    Value OfWholeColumn(CallExpr call, Ctx ctx, TableData source, IReadOnlyList<int> rows, Column? direct)
    {
        Calc? known;
        lock (_wholeColumns) _wholeColumns.TryGetValue((call, source), out known);
        if (known != null)
        {
            Recall(known);
            return (Value)known.Made!;
        }
        var memo = Remember(() => AggregateOver(call, ctx, source, rows, direct));
        lock (_wholeColumns) _wholeColumns[(call, source)] = memo;
        return (Value)memo.Made!;
    }

    readonly Dictionary<(CallExpr Call, TableData Table), Calc> _wholeColumns = new();

    // The rows cumsum, prev and next go over, worked out once for a call and a group (`by`), not once a row (a log of a
    // million lines asked `next(時刻 by スレッド)` of every line): the rows in their order, where each stands in it, and
    // the places of those `where` keeps.
    // (`Unknown`: the places in the order of the rows of which it cannot be told whether they count, a cell of `by` or
    // the `where` having failed there, and what failed, `Why`. Each is a mistake only of the rows whose answer it may
    // stand in: one line of a log whose thread could not be read made every `next(… by スレッド)` of the log a mistake,
    // and so every row of a pair by it. Code review of 2026-12-21, low.)
    // (`Across`: the rows of no group that can be told, shared by every group's window, not taken into each: they are as
    // many as the cells that failed, and the groups were as many again, each going over all of them and asking its
    // `where` of each: a pair by a column failing on one row in ten took 15 seconds of 64,000 rows. `Keys`: of a window
    // in the order of a column, its value at each place, to hold those rows against.)
    sealed record WindowRows(int[] Order, Dictionary<int, int>? Places, int[] Counting, int[]? Unknown = null, ErrorValue[]? Why = null,
        UntoldRows? Across = null, Value[]? Keys = null, bool Desc = false)
    {
        public int At(int row) => Places == null ? (row < Order.Length ? row : -1) : Places.TryGetValue(row, out var at) ? at : -1;

        // What failed on a row after the place `from` and before the place `to` (`andTo`: or at it, of this group's
        // own); null, none did. (A row of no group is never the one that asks: its own `by` failed, and said so.)
        public ErrorValue? Between(int from, int to, bool andTo = false)
        {
            if (Unknown != null)
            {
                int i = Array.BinarySearch(Unknown, from + 1);
                if (i < 0) i = ~i;
                if (i < Unknown.Length && (andTo ? Unknown[i] <= to : Unknown[i] < to)) return Why![i];
            }
            if (Across is not { Rows.Length: > 0 } across) return null;
            // The first of them after `from`, and whether it comes before `to`.
            int lo = 0, hi = across.Rows.Length;
            if (from >= 0)
                while (lo < hi) { int mid = (lo + hi) >> 1; if (Against(across, mid, from) <= 0) lo = mid + 1; else hi = mid; }
            return lo < across.Rows.Length && (to >= Order.Length || Against(across, lo, to) < 0) ? across.Why[lo] : null;
        }

        // Where the k-th of them stands against the row at a place: by the column of the order, then the row.
        int Against(UntoldRows across, int k, int place)
        {
            int o = Keys != null && across.Keys != null ? Placed(across.Keys[k], Keys[place], Desc) ?? 0 : 0;
            return o != 0 ? o : across.Rows[k].CompareTo(Order[place]);
        }
    }

    // Of a window over a table some of whose cells of `by` failed: those rows, in the window's order, the ones its
    // `where` may keep (one it does not keep is of no window), with what failed. Made once for the window.
    sealed record UntoldRows(int[] Rows, Value[]? Keys, ErrorValue[] Why);
    readonly Dictionary<(CallExpr Call, TableData Table), Calc> _untoldRows = new();

    object UntoldOf(CallExpr call, Ctx ctx, TableData source, UntoldGroups groups)
    {
        Calc? known;
        lock (_untoldRows) _untoldRows.TryGetValue((call, source), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                var col = call.Sort == null ? null : source.Find(call.Sort);
                if (call.Sort != null && col == null) return Err("SR213", $"'{source.Name}' has no column '{SortSaid(call.Sort)}' to sort by (columns: {ColumnNames(source)})");
                var kept = new List<(int Row, Value? Key, ErrorValue Why)>();
                bool someHollow = Solid(source) != null;
                foreach (int r in groups.Untold)
                {
                    if (someHollow && source.Groups!.Rows(r).Count == 0) continue;
                    var why = groups.Why[r];
                    if (call.Where != null)
                    {
                        var w = Chooses(Eval(call.Where, ctx.Inner(source, r)));
                        if (w is ErrorValue failed) why = failed;
                        else if (w is not BoolValue b) return Err("SR303", $"'where' needs true/false, but '{ctx.Formula.Slice(call.Where)}' is {Kind(w)}");
                        else if (!b.B) continue;
                    }
                    kept.Add((r, col == null ? null : InOrder(Read(source, r, col)), why));
                }
                if (col != null)
                {
                    bool bad = !InOneOrder(kept.Select(k => k.Key!));
                    if (bad) return Err("SR303", $"cannot sort by '{SortSaid(call.Sort)}': its cells must all be numbers, dates, months or text, and none empty");
                    kept.Sort((p, q) => Placed(p.Key!, q.Key!, call.Desc) is int o && o != 0 ? o : p.Row.CompareTo(q.Row));
                }
                return new UntoldRows([.. kept.Select(k => k.Row)], col == null ? null : [.. kept.Select(k => k.Key!)], [.. kept.Select(k => k.Why)]);
            });
            lock (_untoldRows) _untoldRows[(call, source)] = known;
        }
        else Recall(known);
        return known.Made!;
    }
    readonly Dictionary<(CallExpr Call, TableData Table, string Group), Calc> _windows = new();

    // (What is wrong instead, when the rows cannot be put in order.)
    (WindowRows? Rows, ErrorValue? Wrong) Window(CallExpr call, Ctx ctx, TableData source, Value[] here, string group, RowSet? among)
    {
        Calc? known;
        if (among != null) known = among.Kept<Calc>(call, group, 'w');
        else lock (_windows) _windows.TryGetValue((call, source, group), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                IReadOnlyList<int> rows = among?.Rows ?? new AllRows(source.RowCount);
                if (among == null)
                {
                    if (GroupRows(call, source, here, ref rows) is not { } wrong) return WindowOf(call, ctx, source, rows, null);
                    // (A cell of `by` failed on some row: the rows of the group, and those that may be of it.)
                    if (WindowGroups(call, source) is not { } groups) return wrong;
                    var across = UntoldOf(call, ctx, source, groups);
                    if (across is not UntoldRows noGroup) return across;
                    return WindowOf(call, ctx, source, (IReadOnlyList<int>?)groups.Rows.GetValueOrDefault(GroupKey(here)) ?? [], null, noGroup);
                }
                // (Of the rows the table is narrowed to, those of this row's `by`: looked for among them, once a group.)
                var (kept, untold) = (new List<int>(), new Dictionary<int, ErrorValue>());
                foreach (int r in rows)
                {
                    bool mine = true;
                    for (int b = 0; b < here.Length && mine; b++)
                    {
                        var there = Read(source, r, source.Find(call.By[b])!);
                        if (there is ErrorValue failed) { untold[r] = failed; mine = false; }
                        else if (SameBy(there, here[b]) is not { } eq) return Err("SR303", $"cannot match by '{BookParser.Said(call.By[b])}': it is {Kind(there)} in '{source.Name}' and {Kind(here[b])} here");
                        else mine = eq;
                    }
                    if (mine || untold.ContainsKey(r)) kept.Add(r);
                }
                return WindowOf(call, ctx, source, kept, untold.Count == 0 ? null : untold);
            });
            if (among != null) among.Keep(call, group, 'w', known);
            else lock (_windows) _windows[(call, source, group)] = known;
        }
        else Recall(known);
        return known.Made is WindowRows made ? (made, null) : (null, (ErrorValue)known.Made!);
    }

    // Of a table some of whose cells of `by` failed, the rows of each group (by GroupKey, as IndexOfGroups has them) and
    // the rows that may be of any, in their order, with what failed on each. Made once for the columns; null where a
    // window cannot be told by them anyway: kinds of value that cannot be matched with one another, as Aggregate says.
    sealed record UntoldGroups(Dictionary<Value[], List<int>> Rows, int[] Untold, Dictionary<int, ErrorValue> Why);
    readonly Dictionary<(TableData Table, string By), Calc> _untoldGroups = new();

    UntoldGroups? WindowGroups(CallExpr call, TableData source)
    {
        var at = (source, string.Join('\u001f', call.By));
        Calc? known;
        lock (_untoldGroups) _untoldGroups.TryGetValue(at, out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                var columns = call.By.Select(name => source.Find(name)!).ToArray();
                var made = new Dictionary<Value[], List<int>>(new SameValues());
                var (untold, why) = (new List<int>(), new Dictionary<int, ErrorValue>());
                var kinds = new HashSet<string>[columns.Length];
                for (int b = 0; b < kinds.Length; b++) kinds[b] = [];
                for (int r = 0; r < source.RowCount; r++)
                {
                    var key = new Value[columns.Length];
                    ErrorValue? failed = null;
                    for (int b = 0; b < key.Length && failed == null; b++)
                    {
                        key[b] = Read(source, r, columns[b]);
                        if (key[b] is ErrorValue e) failed = e;
                        else if (GroupOf(key[b]) is not { } g) return null;
                        else if (g.Kind != null) kinds[b].Add(g.Kind);
                    }
                    if (failed != null) { untold.Add(r); why[r] = failed; continue; }
                    key = GroupKey(key);
                    if (!made.TryGetValue(key, out var list)) made[key] = list = [];
                    list.Add(r);
                }
                if (!kinds.All(KindsMatch)) return null;
                return new UntoldGroups(made, [.. untold], why);
            });
            lock (_untoldGroups) _untoldGroups[at] = known;
        }
        else Recall(known);
        return known.Made as UntoldGroups;
    }

    // (`untold`: rows of which it is not known whether they are of the group, a cell of `by` having failed, with what
    // failed: they stand in the order, and are among the rows that may count, WindowRows.Unknown.)
    object WindowOf(CallExpr call, Ctx ctx, TableData source, IReadOnlyList<int> rows, Dictionary<int, ErrorValue>? untold, UntoldRows? across = null)
    {
        int[] order = rows is AllRows ? [.. Enumerable.Range(0, rows.Count)] : [.. rows];
        // (Of a pivot, in the order its `sort` says; a combination no row stands behind is none of its rows.)
        var standing = Standing(source);
        if (standing != null)
        {
            Array.Sort([.. order.Select(r => standing.Place[r])], order);
            order = [.. order.TakeWhile(r => standing.Place[r] < standing.Solid)];
        }
        if (call.Sort != null)
        {
            var col = source.Find(call.Sort);
            if (col == null) return Err("SR213", $"'{source.Name}' has no column '{SortSaid(call.Sort)}' to sort by (columns: {ColumnNames(source)})");
            var keys = order.ToDictionary(r => r, r => InOrder(Read(source, r, col)));
            bool bad = !InOneOrder(keys.Values);
            order = [.. order.Select((r, i) => (r, i)).OrderBy(x => x, Comparer<(int r, int i)>.Create((p, q) =>
            {
                var o = Placed(keys[p.r], keys[q.r], call.Desc);
                if (o == null) bad = true;
                return o is int k && k != 0 ? k : p.i.CompareTo(q.i);
            })).Select(x => x.r)];
            if (bad) return keys.Values.FirstOrDefault(k => k is ErrorValue) ?? Err("SR303", $"cannot sort by '{SortSaid(call.Sort)}': its cells must all be numbers, dates, months or text");
        }
        bool plain = call.Sort == null && rows is AllRows && standing == null;
        var places = plain ? null : new Dictionary<int, int>(order.Length);
        if (places != null) for (int i = 0; i < order.Length; i++) places[order[i]] = i;
        var counting = new List<int>(call.Where == null ? order.Length : 16);
        List<int>? unknown = null;
        List<ErrorValue>? why = null;
        void Unknown(int i, ErrorValue failed) { (unknown ??= []).Add(i); (why ??= []).Add(failed); }
        for (int i = 0; i < order.Length; i++)
        {
            ErrorValue? notMine = untold?.GetValueOrDefault(order[i]);
            if (call.Where == null) { if (notMine != null) Unknown(i, notMine); else counting.Add(i); continue; }
            var w = Chooses(Eval(call.Where, ctx.Inner(source, order[i])));
            // (Whether the row counts could not be told: a mistake of the rows whose answer it may be, not of all of them.)
            if (w is ErrorValue failed) { Unknown(i, failed); continue; }
            if (w is not BoolValue b) return Err("SR303", $"'where' needs true/false, but '{ctx.Formula.Slice(call.Where)}' is {Kind(w)}");
            if (b.B) { if (notMine != null) Unknown(i, notMine); else counting.Add(i); }
        }
        // (Of a window in the order of a column, with rows of no group beside it: each place's value, to hold them against.)
        Value[]? keyed = across is { Keys: not null, Rows.Length: > 0 } ? [.. order.Select(r => InOrder(Read(source, r, source.Find(call.Sort!)!)))] : null;
        return new WindowRows(order, places, [.. counting], unknown?.ToArray(), why?.ToArray(), across, keyed, call.Desc);
    }

    // The sums of cumsum, place by place in the order of its window, for a call and a group: each the one before and the
    // next row that counts, where adding all of them up again on each row went over the rows a number of times that grows
    // as the square of theirs (DESIGN.md §11.51). Added in the order the rows were added in, so to the same digits, and with
    // the same mistakes said. Worked out only as far as a row asks: the rows it reads are those its own sum reads, so a row
    // after it whose cells read this sum (a stock that orders more when it runs low) is no loop.
    sealed class CumsumRows
    {
        public readonly Calc Memo = new("memo", "") { Done = true };   // what was read to add them up
        public readonly List<Value?> Sums = [];   // [k]: the sum of the first k rows that count; null: not told here
        public bool Filling;
        // Added up while a column of times was being found, of what is so only meanwhile (t_foundMeanwhile): added up
        // anew once it is found. Kept, the sums went on saying that the column added up "depends on itself", when they
        // were asked for before it. Random edits, number 1459; DESIGN.md §11.404.
        public bool Meanwhile;
        public Value? Wrong;                       // the first that failed: the sum of each place from it on
        public int Empties, FirstEmpty = -1, Count;
        public bool Spans = true, Timed, Percent = true, Overflowed, UnitLooked;   // (Timed: a length of time is among them)
        public decimal Ticks, Total;
        public NumberValue? First;
        public Unit Unit = Unit.Any;
        public Unit? Fix;                          // the unit a sum of plain numbers is said in, from the column added up
        public ErrorValue? NotNumbers;             // where adding them as numbers stopped
    }
    readonly Dictionary<(CallExpr Call, TableData Table, string Group), CumsumRows> _cumsums = new();

    // The sum of the first upTo rows that count; null when it is to be added up as before (asked again while it is being
    // worked out, or too large a number).
    Value? Cumsum(CallExpr call, Ctx ctx, TableData source, WindowRows w, string group, Column? direct, int upTo, RowSet? among)
    {
        if (t_beside != null) Alone("adding up the rows before this one");
        CumsumRows? s;
        bool Stands(CumsumRows? had) => had != null && (!had.Meanwhile || had.Filling || FindingTime);
        if (among != null) s = among.Kept<CumsumRows>(call, group, 'c') is var kept && Stands(kept) ? kept! : among.Keep(call, group, 'c', new CumsumRows(), anew: kept != null);
        else lock (_cumsums)
            if (!_cumsums.TryGetValue((call, source, group), out s) || !Stands(s)) _cumsums[(call, source, group)] = s = new CumsumRows();
        lock (s)
        {
            // (Of what is so only meanwhile, whoever asks again: its cell is not to be kept either. Whether the sums are
            // there for it or added up further now: from a row that failed on, each more is that mistake again, and
            // nothing is read that would say so. `cumsum(s_1)` beside a subset that asks for the table's times, looked
            // at for the times of a table made from this one: the fourth row kept "s_1 depends on itself", where the
            // book opened anew had asked for it before. Random edits, number 1556.)
            bool onlyMeanwhile = s.Meanwhile && FindingTime;
            if (s.Sums.Count <= upTo && !s.Filling && !s.Overflowed)
            {
                s.Filling = true;
                int meanwhile = t_foundMeanwhile;
                var before = Enter(s.Memo, null, -1);
                try { AddUp(s, call, ctx, source, w, direct, upTo); }
                finally { Leave(before); s.Filling = false; }
                if (t_foundMeanwhile != meanwhile && FindingTime) s.Meanwhile = true;
            }
            if (onlyMeanwhile) t_foundMeanwhile++;
            Recall(s.Memo);
            return upTo < s.Sums.Count ? s.Sums[upTo] : null;
        }
    }

    void AddUp(CumsumRows s, CallExpr call, Ctx ctx, TableData source, WindowRows w, Column? direct, int upTo)
    {
        var text = ctx.Formula.Slice(call.Arg!);
        if (s.Sums.Count == 0) s.Sums.Add(SumSoFar(s, call, source, text, 0));
        while (s.Sums.Count <= upTo)
        {
            int k = s.Sums.Count;
            if (s.Wrong == null)
            {
                int r = w.Order[w.Counting[k - 1]];
                var v = direct != null ? Read(source, r, direct) : Held(call.Arg!, ctx.Inner(source, r));
                if (v is ErrorValue) s.Wrong = v;
                else if (v is EmptyValue) { if (s.Empties++ == 0) s.FirstEmpty = r; }
                else
                {
                    s.Count++;
                    // (A nought of no unit yet among lengths of time is no time at all, as Combine adds them.)
                    if (v is SpanValue span) { s.Ticks += span.S.Ticks; s.Timed = true; } else if (!Unsettled(v)) s.Spans = false;
                    // (As Combine adds them: the first that is not a number, or not of a unit that goes with the first one
                    // that says a unit, stops it. Held against the first number, a 0 of any unit before them, the sum of
                    // no rows, let 1円 and 1ドル after it be added to 2円. Code review of 0.3.1, B.)
                    if (s.NotNumbers == null)
                    {
                        if (v is not NumberValue n) s.NotNumbers = Err("SR303", $"cumsum needs numbers, but '{text}' is {Kind(v)}");
                        else if (s.First != null && !Unit.Compatible(s.First.Unit, n.Unit)) s.NotNumbers = Err("SR302", $"cumsum cannot mix {Kind(s.First)} and {Kind(n)} in '{text}'");
                        else
                        {
                            if (!n.Unit.IsAny) s.First ??= n;
                            if (s.Unit.IsAny && !n.Unit.IsAny) s.Unit = n.Unit;
                            s.Percent &= n.Percent;
                            try { s.Total += n.N; }
                            catch (OverflowException) { s.Overflowed = true; return; }
                        }
                    }
                }
            }
            s.Sums.Add(SumSoFar(s, call, source, text, k));
        }
    }

    // What AggregateOver came to over the first k rows that count.
    Value? SumSoFar(CumsumRows s, CallExpr call, TableData source, string text, int k)
    {
        if (s.Wrong != null) return s.Wrong;
        if (s.Empties > 0)
            return Err("SR306", $"{s.Empties} of the {k} values of '{text}' are empty (the first is row {Quote(RowLabel(source, s.FirstEmpty))} of '{source.Name}'), and an empty cell is not zero: fill them in, write '{text} ?? <value>' to count them, or 'where {text} is not empty' to leave them out");
        if (s.Count > 0 && s.Spans && s.Timed) return s.Ticks is >= long.MinValue and <= long.MaxValue ? new SpanValue(TimeSpan.FromTicks((long)s.Ticks)) : null;
        if (s.NotNumbers != null) return s.NotNumbers;
        var sum = s.Count == 0 ? new NumberValue(0, Unit.Any) : new NumberValue(s.Total, s.Unit, s.Percent);
        if (!sum.Unit.IsAny) return sum;
        // (A sum of plain numbers is said in the unit of the column it adds up, as AggregateOver has it: looked for once.)
        if (!s.UnitLooked)
        {
            s.UnitLooked = true;
            if (call.Arg is PathExpr { Segs: [.., NameSeg last] } && source.Find(last.Name) is { } added)
            {
                if (added.Type is { Kind: TypeKind.Unit, Unit: { } unit }) s.Fix = unit;
                else
                    for (int r = 0; r < source.RowCount; r++)
                        if (Read(source, r, added) is NumberValue { Unit.IsAny: false } first) { s.Fix = first.Unit; break; }
            }
        }
        return s.Fix is { } fix ? sum with { Unit = fix } : sum;
    }

    // ---- matching `by` ----

    // Of a condition none of the ways finds the rows of, the rows it need be asked of: where it says with `and` that a
    // column of theirs equals something of the row that asks (`kind = this.kind`), those that hold it, and those whose
    // cell of the column failed, in the table's order. On any other row that part is false, and so is the whole, whatever
    // the rest comes to there, a mistake too (Logic); so the first mistake met is the same. (Each row was asked for every
    // row that asks: `count(spans where kind = this.kind at this.at)` where no row of spans could say its time took 4
    // seconds where the rest of the book took one. Random edits, number 1528. DESIGN.md §11.413.)
    // Null: no such part, or one beside it may be neither true nor false (a number), which is a mistake on every row.
    List<int>? WorthAsking(Expr where, Ctx ctx, TableData t)
    {
        if (t.Groups != null) return null;
        List<(Column Column, Expr Asked)>? equals = null;
        List<Expr>? unsure = null;
        void Parts(Expr e)
        {
            if (e is BinaryExpr { Op: "and" } both) { Parts(both.Left); Parts(both.Right); }
            else if (e is BinaryExpr { Op: "=" } same && OwnColumn(t, same.Left) is { } left && OfAsker(t, same.Right)) (equals ??= []).Add((left, same.Right));
            else if (e is BinaryExpr { Op: "=" } other && OwnColumn(t, other.Right) is { } right && OfAsker(t, other.Left)) (equals ??= []).Add((right, other.Left));
            else if (e is not (BinaryExpr { Op: "=" or "!=" or "<" or "<=" or ">" or ">=" or "or" or "has" or "starts" or "ends" or "in" } or UnaryExpr { Op: "not" }
                or CallExpr { IsAggregate: false, Name: "at" or "after" or "before" or "around" or "during" or ExprParser.RowsFrom })) (unsure ??= []).Add(e);
        }
        Parts(where);
        if (equals == null) return null;
        if (unsure != null && (unsure.Any(e => !OfItsRows(t, e, ctx)) || RestHolds(where, t, unsure, ctx) == null)) return null;
        Note(t.Rows);
        List<int>? fewest = null, failed = null;
        var quiet = ctx.Inner(t, -1);
        foreach (var (column, asked) in equals)
        {
            var here = Eval(asked, quiet);
            if (here is ErrorValue || CodeAsText(asked, here, ctx) || Matching(t, column, here, asEqual: true) is not ({ } rows, _, _)) continue;
            if (fewest == null || rows.Count < fewest.Count) (fewest, failed) = (rows, IndexOfColumn(t, column).AllFailed);
        }
        if (fewest == null || failed!.Count == 0) return fewest;
        List<int> all = [.. fewest, .. failed];
        all.Sort();
        return all;
    }

    // The rows of a column by what they hold, made once for a table and a column: as far as the search row by row goes
    // (to the first cell that failed), with where it would stop for each kind of value that may not be compared.
    sealed class MatchIndex
    {
        public readonly Dictionary<Value, List<int>> Rows = new();
        public readonly Dictionary<string, int> Kinds = [];       // what kinds of value the column holds (empty cells aside), each with its first row
        public readonly Dictionary<string, int> Tables = [];      // the tables its cells point into, when they are rows, each with its first row
        public int Failed = -1;                                   // the first cell that failed (the search stops there), or -1
        public readonly List<int> AllFailed = [];                 // every row whose cell failed
        public readonly List<int> Blank = [];                     // the rows whose cell holds nothing: empty, or the text ""
        public int Empties;                                       // how many cells are empty
    }

    readonly Dictionary<(TableData, Column), Calc> _matchIndexes = new();
    static readonly List<int> NoRows = [];

    // What a row stands for: its key, followed while that is a row of a table of one key too (明細.役割 is a row of
    // 単価表, whose key may be a row of another). A row of a table of several keys, for itself. Of keys that come round to
    // a row met already (a table's key of the type of a table whose key is of its own type), the first row met again
    // stands for itself: the chain was followed for ever, and the process ended in a stack overflow (random edits, run
    // 612 of orders.soro: two lines of the book changed about). DESIGN.md §11.356.
    internal Value KeyOfRow(RowValue r)
    {
        Value at = r;
        List<(TableData, int)>? met = null;
        while (at is RowValue row && Of(row) is { Keys.Count: 1 } of)
        {
            (met ??= []).Add((of, row.Row));
            var next = Read(of, row.Row, of.Keys[0]);
            if (next is RowValue again && Of(again) is { } there && met.Contains((there, again.Row))) return again;
            at = next;
        }
        return at;
    }

    // What two values are matched by, as Equal has them the same: a row stands for its key (a row of a table keyed by
    // several columns, for itself), a number for its amount (its unit is checked apart, as a kind), a day for its start
    // (a day and a time at its midnight are the same).
    Value MatchKey(Value v) => One(v) is NumberValue n ? new NumberValue(n.N, Unit.None) : One(v);

    static string MatchKind(Value key, Value original) => original switch
    {
        NumberValue n => n.Unit.IsAny ? "number" : $"number in {(SecondsPer(n.Unit) != null ? Second : n.Unit)}",
        SpanValue => $"number in {Second}",
        RowValue r => $"row of {r.Table}",
        _ => key.GetType().Name,
    };

    /// <summary>
    /// The rows of a table whose column equals a value, in order, from an index: the same rows the search row by row
    /// finds. Or the row that search would stop at, with what is wrong there (`Stop`): the first cell that failed, or the
    /// first of a kind the value cannot be compared with. (Before, the search was made for every row that asked, when a
    /// cell failed or the kinds were mixed: the rows times the rows.) Null when the value's own key cannot be told.
    /// </summary>
    /// <param name="asEqual">As `=` holds a cell against a value, of a condition that finds its rows so (KeptByMatch,
    /// KeptByAsker). A cell that failed does not stop it: the rows found are those of the cells that did not fail, and
    /// <c>Failed</c> says there are others (asked the whole condition by who looks for them so: FailedBefore). And what
    /// holds nothing, an empty cell or the text "", finds the cells that hold nothing, both kinds of them.</param>
    (List<int>? Rows, int Stop, bool Failed)? Matching(TableData table, Column column, Value here, bool asEqual = false)
    {
        var index = IndexOfColumn(table, column);
        var wanted = MatchKey(here);
        if (wanted is ErrorValue) return null;

        int stop = index.Failed >= 0 && !asEqual ? index.Failed : int.MaxValue;
        if (here is not EmptyValue)
        {
            // Two rows are the same only in the same table; anything else is compared by kind.
            if (here is RowValue hr)
                foreach (var (other, first) in index.Tables) if (other != hr.Table) stop = Math.Min(stop, first);
            var kind = here is RowValue ? MatchKind(wanted, wanted) : MatchKind(wanted, here);
            foreach (var (other, first) in index.Kinds)
            {
                bool numbers = kind.StartsWith("number", StringComparison.Ordinal) && other.StartsWith("number", StringComparison.Ordinal);
                if (other != kind && !(numbers && (kind == "number" || other == "number"))) stop = Math.Min(stop, first);
            }
        }
        if (stop != int.MaxValue) return (null, stop, index.Failed >= 0);
        // (As `=` has it, Equal: an empty cell and the text "" are the same, and the same as nothing else.)
        if (asEqual && Blank(here)) return (index.Blank, -1, index.Failed >= 0);
        // (An empty cell is not the text "" here, as a window by the column has it: DESIGN.md §11.52.)
        return (index.Rows.GetValueOrDefault(wanted, NoRows), -1, index.Failed >= 0);
    }

    // Whether no cell of a column can be held against a value, equal or over or under, whatever row it is of: none
    // is empty, and each is of another sort of thing than the value (a number against a day, a text against a
    // number). Such a comparison is a mistake on every row, the same as one whose value failed (PastAsker). Said only
    // where it is sure: a number and a length of time are made one where they meet, a row stands for its key, and of
    // numbers of two units nothing is said here.
    bool NeverComparable(TableData table, Column column, Value here)
    {
        static string Sort(string kind) => kind.StartsWith("number", StringComparison.Ordinal) ? "number"
            : kind is nameof(TextValue) or nameof(DateTimeValue) or nameof(DateValue) or nameof(SpanValue) or nameof(MonthValue) or nameof(BoolValue) ? kind : "";
        string mine = here switch { NumberValue => "number", TextValue { S.Length: > 0 } => nameof(TextValue), DateValue or DateTimeValue => nameof(DateTimeValue), SpanValue => nameof(SpanValue), MonthValue => nameof(MonthValue), BoolValue => nameof(BoolValue), _ => "" };
        // (Nought may be held against a code: Operate.)
        if (mine.Length == 0 || here is NumberValue { N: 0 }) return false;
        var index = IndexOfColumn(table, column);
        if (index.Empties > 0 || index.Tables.Count > 0 || index.Kinds.Count == 0) return false;
        foreach (string kind in index.Kinds.Keys)
        {
            string theirs = Sort(kind) is nameof(DateValue) ? nameof(DateTimeValue) : Sort(kind);
            if (theirs.Length == 0 || theirs == mine || (theirs, mine) is ("number", nameof(SpanValue)) or (nameof(SpanValue), "number")) return false;
        }
        return true;
    }

    MatchIndex IndexOfColumn(TableData table, Column column)
    {
        Calc? known;
        lock (_matchIndexes) _matchIndexes.TryGetValue((table, column), out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                var made = new MatchIndex();
                for (int r = 0; r < table.RowCount; r++)
                {
                    var v = Read(table, r, column);
                    var key = v is ErrorValue ? v : MatchKey(v);
                    if (key is ErrorValue) { if (made.Failed < 0) made.Failed = r; made.AllFailed.Add(r); continue; }
                    if (v is RowValue row) made.Tables.TryAdd(row.Table, r);
                    if (v is not EmptyValue) made.Kinds.TryAdd(v is RowValue ? MatchKind(key, key) : MatchKind(key, v), r);
                    if (Blank(v)) made.Blank.Add(r);
                    if (v is EmptyValue) made.Empties++;
                    if (!made.Rows.TryGetValue(key, out var list)) made.Rows[key] = list = [];
                    list.Add(r);
                }
                return made;
            });
            lock (_matchIndexes) _matchIndexes[(table, column)] = known;
        }
        else Recall(known);
        return (MatchIndex)known.Made!;
    }

    // What holds nothing: an empty cell, or the text "". The two are equal (Equal), and equal to nothing else.
    static bool Blank(Value v) => v is EmptyValue or TextValue { S.Length: 0 };

    // What a row holds of what an aggregate or a window is of, read off a formula: a text of no letters is no value, as
    // it is none in the cell of a column (Typed). `count(t.tag ?? "")` counted every row and `countDistinct` the ""
    // for one more, where `col z = tag ?? ""` and `count(t.z)` counted the rows that hold something: one formula, two
    // numbers by where it stood. DESIGN.md §11.510, after §11.430.
    Value Held(Expr what, Ctx on)
    {
        var v = Eval(what, on);
        return v is TextValue { S.Length: 0 } ? EmptyValue.Instance : v;
    }

    // One of the values the rows hold (DESIGN.md §11.126): `first(版)`, `last(版)`, the first and the last in the order of
    // the rows (`sort 時刻`: in that column's, rows of the same in theirs); `only(版)`, the one value they all hold, and a
    // mistake when they hold more (SR307, with the rows): what a group is thought to have one of is said so, and checked.
    // (`max(版)` was written for it, which compares texts: of 25.9.0 and 25.10.0 it gives 25.9.0, without a word.)
    // An empty cell is none of the values, as for what picks the largest: empty when there are none.
    Value OneOf(CallExpr call, Ctx ctx, TableData source, IReadOnlyList<int> rows, Column? direct)
    {
        Value At(int r) => direct != null ? Read(source, r, direct) : Held(call.Arg!, ctx.Inner(source, r));
        if (call.Name == "only")
        {
            // (The values as `=` has them the same: 1 and 1.0 are one. Each with the first row that holds it.)
            var held = new List<(Value Value, int Row)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (int r in rows)
            {
                var v = At(r);
                if (v is ErrorValue) return v;
                if (v is not EmptyValue && seen.Add(Identity(v))) held.Add((v, r));
            }
            if (held.Count <= 1) return held.Count == 0 ? EmptyValue.Instance : held[0].Value;
            var text = ctx.Formula.Slice(call.Arg!);
            // (Each with its row, by where it is written when it is of a file: a row of the rows a pivot's `where` keeps has
            // a number among those, which is not its line.)
            string Said((Value Value, int Row) h) => $"{Seen(h.Value, text, source)} ({(PlaceName(source, h.Row) is { } place ? $"at {place}" : $"row {Quote(RowLabel(source, h.Row))}")})";
            return Err("SR307", $"only({text}) is of rows that hold one value, and these {rows.Count:#,0} of '{source.Name}' hold {held.Count:#,0}: {string.Join(", ", held.Take(3).Select(Said))}{(held.Count > 3 ? $" and {held.Count - 3:#,0} more" : "")}"
                + $": first({text}) or last({text}) takes one of them by the order of the rows, countDistinct({text}) says how many there are");
        }
        IReadOnlyList<int> order = rows;
        // Of a pivot that says how its rows are listed (`sort`, `top`): in that order, of those rows, as first(PIVOT) goes
        // over them. (first(p.g) was of the groups as they came, and first(p).g of them as listed: two values for one thing.)
        if (Ordered(source))
        {
            var listed = Listed(source);
            if (rows is AllRows) order = listed;
            else
            {
                var among = rows.ToHashSet();
                order = [.. listed.Where(among.Contains)];
            }
        }
        if (SortedBy(call, source, ref order) is { } unsorted) return unsorted;
        for (int i = 0; i < order.Count; i++)
        {
            var v = At(order[call.Name == "first" ? i : order.Count - 1 - i]);
            if (v is not EmptyValue) return v;
        }
        return EmptyValue.Instance;
    }

    // The rows in the order of what an aggregate's `sort` names (`first(版 sort 時刻)`, `list(版 sort 時刻 desc)`): by that
    // column, rows of the same in the order they came in. A row with nothing there has no place where one row is
    // picked, as of `first(TABLE … sort …)` and `largest` (which is first is not known of it); where all of them are
    // said (`list`), it comes last, as a table's `sort` puts it: a list that lost the rows whose other column is
    // empty would say less than the group holds, and not say so. No `sort`: as they are. An answer: what cannot be
    // put in order.
    Value? SortedBy(CallExpr call, TableData source, ref IReadOnlyList<int> order, bool emptyLast = false)
    {
        if (call.Sort == null) return null;
        var col = source.Find(call.Sort);
        if (col == null) return Err("SR213", $"'{source.Name}' has no column '{SortSaid(call.Sort)}' to sort by (columns: {ColumnNames(source)})");
        var keys = order.ToDictionary(r => r, r => InOrder(Read(source, r, col)));
        if (keys.Values.FirstOrDefault(k => k is ErrorValue) is { } failed) return failed;
        bool bad = !InOneOrder(keys.Values);
        var unplaced = emptyLast ? order.Where(r => keys[r] is EmptyValue).ToList() : [];
        order = [.. order.Where(r => keys[r] is not EmptyValue).Select((r, i) => (r, i)).OrderBy(x => x, Comparer<(int r, int i)>.Create((p, q) =>
        {
            var o = Order(keys[p.r], keys[q.r]);
            if (o == null) bad = true;
            return o is int k && k != 0 ? call.Desc ? -k : k : p.i.CompareTo(q.i);
        })).Select(x => x.r), .. unplaced];
        return bad ? Err("SR303", $"cannot sort by '{SortSaid(call.Sort)}': its cells must all be numbers, dates, months or text, and none empty") : null;
    }

    // `list(版)`, `listDistinct(file)`: the values the rows hold, said one after another with a comma between: every one
    // of them in the order of the rows (`sort`: in a column's), or each once, where it came first. As each is shown;
    // an empty cell is none of them, and of no values the list is empty. What a group had was told by how many
    // (`countDistinct`), by one of them (`first`, `only`) or by a table of its own: the versions of a run, the files of
    // a failure, in the one cell of its row. Review of the grammar of 2026-12-27; DESIGN.md §11.499.
    Value ListOf(CallExpr call, Ctx ctx, TableData source, IReadOnlyList<int> rows, Column? direct)
    {
        if (SortedBy(call, source, ref rows, emptyLast: true) is { } unsorted) return unsorted;
        var said = new List<string>();
        var seen = call.Name == "listDistinct" ? new HashSet<string>(StringComparer.Ordinal) : null;
        for (int i = 0; i < rows.Count; i++)
        {
            int r = rows[i];
            var v = direct != null ? Read(source, r, direct) : Held(call.Arg!, ctx.Inner(source, r));
            if (v is ErrorValue) return v;
            // (What is there: not an empty cell, nor the text "", which says as little. The same once, as `=` has them the same.)
            if (Blank(v) || seen != null && !seen.Add(Identity(v))) continue;
            said.Add(Format(v).Trim());
        }
        return said.Count == 0 ? EmptyValue.Instance : new TextValue(string.Join(", ", said));
    }

    Value AggregateOver(CallExpr call, Ctx ctx, TableData source, IReadOnlyList<int> rows, Column? direct)
    {
        if (call.Name is "first" or "last" or "only") return OneOf(call, ctx, source, rows, direct);
        if (call.Name is "list" or "listDistinct") return ListOf(call, ctx, source, rows, direct);
        if (call.Name == "count" && TruthCountedWrong(call, ctx.Formula, source) is { } truth) return truth;
        if (PlaceOrderedWrong(call, ctx.Formula, source) is { } placed) return placed;
        if (direct != null && rows is AllRows && !call.OfARun && ByChunks(call.Name, source, direct) is { } quick) return quick;
        if (call.Arg is CallExpr { Name: ExprParser.Weighted } weighted) return WeightedAverage(weighted, ctx, source, rows);

        var values = new List<Value>(rows.Count);
        int empties = 0, firstEmpty = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            int r = rows[i];
            var v = direct != null ? Read(source, r, direct) : Held(call.Arg!, ctx.Inner(source, r));
            // (How often the rows of a run are written, `gap usual`: of the times there are, and the gaps that go forward.
            // A row whose time failed made the median a mistake for every row of its group, a gap back in time (a table
            // not in its order) made it less than nothing, and the rows with no time were counted as rows of the
            // rhythm. The row itself says its own mistake, where its own gap is read. Code review of 2026-12-21, 11.)
            if (call.OfARun && (v is ErrorValue || v is SpanValue { S.Ticks: < 0 })) continue;
            if (v is ErrorValue) return v;
            if (v is not EmptyValue) { values.Add(v); continue; }
            // (A cell left out, `exclude`: not there, as the user said, and no empty cell to be said. DESIGN.md §11.201.)
            if (direct != null && IsExcluded(source, r, direct)) continue;
            if (empties++ == 0) firstEmpty = r;
        }
        if (call.Name == "count") return new NumberValue(values.Count, Unit.None);
        // How many of them are numbers: a cell that is empty or holds a text is not one, and is no mistake here.
        // (A length of time is one: what `sum` and `avg` take is what is counted. Of a column of lengths it said 0.)
        if (call.Name == "countNumbers") return new NumberValue(values.Count(v => v is NumberValue or SpanValue), Unit.None);
        // How many different values there are (on how many days, in how many jobs): an empty cell is none of them, as for
        // count; 1 and 1.0 are one, as `=` says (DESIGN.md §11.101). What `=` does not call the same are two, as `only`
        // has them: the text "1" and the number 1, 1 円 and 1 ドル.
        if (call.Name == "countDistinct") return new NumberValue(values.Select(Identity).Distinct(StringComparer.Ordinal).Count(), Unit.None);

        var text = ctx.Formula.Slice(call.Arg!);
        // What picks one of the values (the largest, the middle one, the 95th in a hundred) picks among those there are: an
        // empty cell is none of them (a log's lines that say no time, the rows of a source without the column). What
        // combines all of them (a sum, an average) would come out otherwise with the empty ones counted: it says so.
        if (empties > 0 && call.Name is not ("max" or "min" or "median" or "percentile")) return EmptiesSaid(empties, rows.Count, text, source, firstEmpty);

        // percentile(ms, 95%): which one, a part of a hundred written as one (as Excel's PERCENTILE.INC: between two values,
        // the part of the way). A plain number is not taken: Excel says 0.95 and numpy 95, and either, read as the other,
        // gives a value that looks right (DESIGN.md §11.99).
        decimal percent = 50;
        if (call.Name == "percentile")
        {
            if (call.Args.Count != 1) return Err("SR216", $"write percentile({text}, P): P as a part of a hundred (95%: the value 95% of them are at or under)");
            var p = Eval(call.Args[0], ctx.Asked());
            if (p is ErrorValue) return p;
            if (p is not NumberValue { Percent: true, Unit.IsNone: true, N: >= 0 and <= 1 } part)
                return Err("SR303", $"percentile takes from 0% to 100% after the column, not '{ctx.Formula.Slice(call.Args[0])}': percentile({text}, 95%)");
            percent = part.N * 100;
        }
        var result = Combine(call.Name, values, text, percent);

        // A sum of no rows is zero in the unit of the column it would have added: the unit the column
        // is declared in, or the one its first number has.
        if (result is NumberValue { Unit.IsAny: true } zero && call.Arg is PathExpr { Segs: [.., NameSeg last] } && source.Find(last.Name) is { } added)
        {
            if (added.Type is { Kind: TypeKind.Unit, Unit: { } unit }) return zero with { Unit = unit };
            if (FirstUnit(source, added) is { } first) return zero with { Unit = first };
        }
        return result;
    }

    // The unit of the first number of a column, looked for once a column: what a sum of no rows is zero in. It was looked
    // for on each such sum, from the column's first row: in a pivot of many empty cells over a column with no number (each
    // a mistake), every empty cell read the whole column, and a pivot of 4,604 rows across 530 columns did not end
    // (random edits, number 405: two names of columns of the file swapped about). Null: the column holds no number.
    Unit? FirstUnit(TableData source, Column column)
    {
        var at = (source, column);
        Calc? known;
        lock (_firstUnits) _firstUnits.TryGetValue(at, out known);
        if (known == null)
        {
            known = Remember(() =>
            {
                for (int r = 0; r < source.RowCount; r++)
                    if (Read(source, r, column) is NumberValue { Unit.IsAny: false } first) return first.Unit;
                return null;
            });
            lock (_firstUnits) _firstUnits[at] = known;
        }
        else Recall(known);
        return (Unit?)known.Made;
    }

    readonly Dictionary<(TableData Table, Column Column), Calc> _firstUnits = new();

    // The rows of a file's table a condition keeps, said where no row asks (a `value`, a check, a text): chunk by chunk,
    // each the unit of its chunk that a table's `where` of the same text reads too (DESIGN.md §11.12), so that after an
    // edit only the chunk it touched is gone through again. Null when the source has no chunks, or a row of it cannot be
    // told: then the rows are gone through one by one, and what is wrong is said as it always was.
    List<(int First, Keeping Of)>? KeptByChunks(Expr condition, Formula formula, TableData source)
    {
        // (A table over a file's table, in an order of its own: seen in the chunks of that one, its rows there taken back
        // to its own, DESIGN.md §11.48.)
        if (source.Segments.Count == 0)
            return OverFile(source) is { } under && OfFile(condition, source, under.File) && KeptOver(source, under.File, formula, condition) is { } rows
                ? [(0, new Keeping([.. rows], -1, null, null))] : null;
        AllCellsOf(source, condition);
        KeptBeside(source, formula, condition);
        var chunks = new List<(int First, Keeping Of)>(source.Segments.Count);
        foreach (var s in source.Segments)
        {
            var of = KeptIn(source, s, formula, condition);
            if (of.Untold >= 0) return null;
            chunks.Add((s.FirstRow, of));
        }
        return chunks;
    }

    // A whole column of a CSV table, added up chunk by chunk: the subtotal of a chunk is a unit of its own (DESIGN.md
    // §11.5), so after an edit only the chunk it touched is added up again. Only when the chunks are all plain numbers of
    // one unit; anything else (an empty cell, a failed one, text) gives null, and the row by row way reports it as it
    // always did.
    Value? ByChunks(string name, TableData source, Column column)
    {
        // (A table that has all the rows of a file's table, in an order of its own: added up there, DESIGN.md §11.48.)
        if (source.Segments.Count == 0)
            return OverFile(source) is { File: var file, Where.Length: 0 } && Down(column) is { } to && ReferenceEquals(file.Find(column.Name), to) && file != source
                ? ByChunks(name, file, to) : null;
        if (name is not ("sum" or "count" or "avg" or "min" or "max")) return null;
        // (The cells of a chunk added up before are not read again: the column is read whole all the same.)
        Note(source, column);

        decimal sum = 0, min = 0, max = 0;
        int count = 0;
        Unit unit = Unit.Any;
        bool percent = true, plain = true;
        foreach (var s in source.Segments)
        {
            var sub = OfChunk(source, s, ("subtotal", column.Name), () => Subtotal(source, s, column));
            if (!sub.Clean || !Unit.Compatible(unit, sub.Unit)) return null;
            if (sub.Count == 0) continue;
            (min, max) = count == 0 ? (sub.Min, sub.Max) : (Math.Min(min, sub.Min), Math.Max(max, sub.Max));
            try { sum += sub.Sum; } catch (OverflowException) { return null; }     // (said row by row)
            count += sub.Count;
            unit = Unit.Pick(unit, sub.Unit);
            percent &= sub.Percent;
            plain &= sub.Plain;
        }

        if (name == "count") return new NumberValue(count, Unit.None);
        if (count == 0)
        {
            if (name != "sum") return EmptyValue.Instance;
            // A sum of no rows is zero in the unit of the column it would have added.
            return new NumberValue(0, column.Type is { Kind: TypeKind.Unit, Unit: { } declared } ? declared : Unit.Any);
        }
        // (The least or the most of plain numbers, years, is one of them, plain as row by row it is: 2027, not 2,027.)
        return new NumberValue(name switch { "sum" => sum, "avg" => sum / count, "min" => min, _ => max }, unit, percent, Plain: plain && name is "min" or "max");
    }

    Subtotal Subtotal(TableData source, Segment s, Column column)
    {
        decimal sum = 0, min = 0, max = 0;
        int count = 0;
        Unit unit = Unit.Any;
        bool percent = true, plain = true;
        for (int i = 0; i < s.Cells.Rows.Length; i++)
        {
            At(source, s.FirstRow + i);
            if (Read(source, s.FirstRow + i, column) is not NumberValue n || !Unit.Compatible(unit, n.Unit)) return new Subtotal(false, 0, 0, 0, 0, Unit.Any, false);
            (min, max) = count == 0 ? (n.N, n.N) : (Math.Min(min, n.N), Math.Max(max, n.N));
            try { sum += n.N; } catch (OverflowException) { return new Subtotal(false, 0, 0, 0, 0, Unit.Any, false); }
            count++;
            unit = Unit.Pick(unit, n.Unit);
            percent &= n.Percent;
            plain &= n.Plain;
        }
        return new Subtotal(true, sum, count, min, max, unit, percent, plain);
    }

    /// <summary>Every row of a table, in order, without a list of them.</summary>
    sealed class AllRows(int count) : IReadOnlyList<int>
    {
        public int Count => count;
        public int this[int index] => index;
        public IEnumerator<int> GetEnumerator() => Enumerable.Range(0, count).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // The value `percent` per cent of sorted values are at or under, between two of them by the part of the way (PERCENTILE.INC).
    static decimal Percentile(List<decimal> sorted, decimal percent)
    {
        decimal rank = percent / 100m * (sorted.Count - 1);
        int low = (int)decimal.Floor(rank);
        return low >= sorted.Count - 1 ? sorted[^1] : sorted[low] + (sorted[low + 1] - sorted[low]) * (rank - low);
    }

    // (`weights`, of an average alone: how much each of the values counts against the others, one for each of them in
    // their order, their sum not nought. The kinds an average takes and what it says of them are told here once, for
    // the plain one and the weighted: DESIGN.md §11.508.)
    static Value Combine(string name, List<Value> values, string text, decimal at = 50, List<decimal>? weights = null)
    {
        if (name is "min" or "max")
        {
            if (values.Count == 0) return EmptyValue.Instance;
            // (Each against the first that tells its kind, as the numbers added up are: against the best so far alone, a
            // nought of no unit yet that stayed the least let plain numbers and numbers in m through after it, and was
            // the answer; in another order of the rows, they were said. Code review of 2026-12-26, 3.)
            Value best = values[0], told = values[0];
            foreach (var v in values.Skip(1))
            {
                var kind = told;
                if (!InOneOrder(v, ref told!)) return Err("SR303", $"{name} cannot compare {Kind(v)} with {Kind(kind)} in '{text}'");
                var order = Order(v, best);
                if (name == "min" ? order < 0 : order > 0) best = v;
            }
            return best;
        }

        // Lengths of time are added up and averaged as numbers are.
        // (A nought of no unit yet among them, the sum of no rows, is no time at all, as it is held against a length of
        // time and where the values of a row are added up: the cells of a column added up said "needs numbers". Code
        // review of 2026-12-27; DESIGN.md §11.488.)
        if (name is "sum" or "cumsum" or "avg" or "median" or "percentile" && values.Any(v => v is SpanValue) && values.Any(Unsettled) && values.All(v => v is SpanValue || Unsettled(v)))
            values = [.. values.Select(v => v is SpanValue ? v : new SpanValue(TimeSpan.Zero))];
        if (values.Count > 0 && values.All(v => v is SpanValue) && name is "sum" or "cumsum" or "avg" or "median" or "percentile")
        {
            var ticks = values.Select(v => (decimal)((SpanValue)v).S.Ticks).ToList();
            if (name is "median" or "percentile") ticks.Sort();
            // (Past the longest length of time there is, some 29,000 years: `sum` of two of 10000000d. It ended the
            // calculation of the whole book, SR191.)
            try
            {
                return new SpanValue(TimeSpan.FromTicks((long)(name switch
                {
                    "avg" => weights == null ? ticks.Sum() / ticks.Count : Weighed(ticks, weights),
                    "percentile" => Percentile(ticks, at),
                    "median" => ticks.Count % 2 == 1 ? ticks[ticks.Count / 2] : (ticks[ticks.Count / 2 - 1] + ticks[ticks.Count / 2]) / 2,
                    _ => ticks.Sum(),
                })));
            }
            catch (OverflowException) { return Err("SR303", $"the {name} of '{text}' is too long a length of time"); }
        }

        // (Each against the first that says a unit: against the first of them all, a zero that came from adding nothing,
        // which agrees with every unit, let 円 and ドル after it be added up.)
        var numbers = new List<NumberValue>();
        NumberValue? said = null;
        foreach (var v in values)
        {
            if (v is not NumberValue n) return Err("SR303", $"{name} needs numbers, but '{text}' is {Kind(v)}");
            if (said != null && !Unit.Compatible(said.Unit, n.Unit))
                return Err("SR302", $"{name} cannot mix {Kind(said)} and {Kind(n)} in '{text}'");
            if (!n.Unit.IsAny) said ??= n;
            numbers.Add(n);
        }

        if (numbers.Count == 0)
            return name is "sum" or "cumsum" ? new NumberValue(0, Unit.Any) : EmptyValue.Instance;

        var unit = numbers.Select(n => n.Unit).FirstOrDefault(u => !u.IsAny) ?? Unit.Any;
        bool percent = numbers.All(n => n.Percent);
        decimal total;
        try { total = weights == null ? numbers.Sum(n => n.N) : Weighed([.. numbers.Select(n => n.N)], weights); }
        catch (OverflowException) { return Err("SR303", $"the {name} of '{text}' is too large a number"); }
        switch (name)
        {
            case "sum" or "cumsum":
                return new NumberValue(total, unit, percent);
            case "avg":
                return new NumberValue(weights == null ? total / numbers.Count : total, unit, percent);
            case "product":
                // Units multiplied by one another say nothing (円 × 円 × 円): the product is a plain number.
                try { return new NumberValue(numbers.Aggregate(1m, (all, n) => all * n.N), Unit.None); }
                catch (OverflowException) { return Err("SR303", $"the product of '{text}' is too large a number"); }
            case "stdev" or "stdevp" or "var" or "varp":
            {
                // Of a sample (stdev, var: divided by one less than how many there are) or of all there is (stdevp, varp).
                int over = numbers.Count - (name is "stdev" or "var" ? 1 : 0);
                if (over <= 0) return EmptyValue.Instance;
                // (The deviations from the mean in decimal, as the numbers are: of a large offset and small changes (times
                // as numbers, 1e12 and a few units), the mean as a double lost the changes, and the variance came out 0 or
                // wrong. A double only where the squares are too large for a decimal. Code review of 2026-12-21, low.)
                double variance;
                try
                {
                    decimal mean = total / numbers.Count, squares = 0;
                    foreach (var n in numbers) squares += (n.N - mean) * (n.N - mean);
                    variance = (double)(squares / over);
                }
                catch (OverflowException)
                {
                    double mean = (double)total / numbers.Count;
                    variance = numbers.Sum(n => ((double)n.N - mean) * ((double)n.N - mean)) / over;
                }
                try
                {
                    // A variance is in the unit squared (m2 of a column in m), so that its root is in the unit again and a
                    // covariance over two deviations is a plain number. A deviation is in the unit. (It was a plain number,
                    // "no unit anyone reads": with `sqrt`, a correlation came out in m. DESIGN.md §11.185.)
                    return name is "var" or "varp" ? new NumberValue(OfDouble(variance), unit.Power(2) ?? Unit.None) : new NumberValue(OfDouble(Math.Sqrt(variance)), unit, percent);
                }
                catch (OverflowException) { return Err("SR303", $"the {name} of '{text}' is too large a number"); }
            }
            // (Between two values near the largest number there is, what lies between them is past it.)
            case "percentile":
                try { return new NumberValue(Percentile([.. numbers.Select(n => n.N).Order()], at), unit, percent); }
                catch (OverflowException) { return Err("SR303", $"the {name} of '{text}' is too large a number"); }
            default: // median
                var sorted = numbers.Select(n => n.N).Order().ToList();
                int mid = sorted.Count / 2;
                try { return new NumberValue(sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2, unit, percent); }
                catch (OverflowException) { return Err("SR303", $"the {name} of '{text}' is too large a number"); }
        }
    }

    // `avg(単価 weight 数量)`: what the values come to with each row counted for as much as its weight, the sum of value ×
    // weight over the sum of the weights. Its kind is the values' own (their unit, a percentage, a length of time), as a
    // plain average's is: the weights say only how much each counts against the others, so they are of one kind (numbers
    // of one unit, or lengths of time: `avg(負荷 weight 所要)`, the average over the time), none of them under nought. A
    // row of weight 0 counts for nothing; with nothing weighed, the average is empty, as of no rows. A row whose value
    // is empty is said, as a plain average says it; so is one whose weight is empty, which is not nought: the average
    // written as `sum(x * w) / sum(w)` left out the one and took in the other without a word. DESIGN.md §11.495.
    // What an aggregate gathers, where it is a column of the table as it stands (金額, or 取引.金額 of the table being
    // read): null, a formula.
    static Column? PlainColumn(Expr? arg, TableData source) => arg switch
    {
        PathExpr { Segs: [NameSeg only] } => source.Find(only.Name),
        PathExpr { Segs: [NameSeg table, NameSeg column] } when table.Name == source.Name && !Valued(source.Find(table.Name)) => source.Find(column.Name),
        _ => null,
    };

    Value WeightedAverage(CallExpr of, Ctx ctx, TableData source, IReadOnlyList<int> rows)
    {
        Expr what = of.Args[0], weight = of.Args[1];
        // (A cell left out, `exclude`, is not there, as of any aggregate: its row was said to hold an empty value.)
        Column? plain = PlainColumn(what, source), plainWeight = PlainColumn(weight, source);
        string text = ctx.Formula.Slice(what), by = ctx.Formula.Slice(weight);
        var values = new List<Value>(rows.Count);
        var weights = new List<decimal>(rows.Count);
        int empties = 0, firstEmpty = -1, unweighed = 0, firstUnweighed = -1;
        Value? told = null;
        (Value Weight, int Row)? under = null;
        for (int i = 0; i < rows.Count; i++)
        {
            int r = rows[i];
            var on = ctx.Inner(source, r);
            var v = Held(what, on);
            if (v is ErrorValue) return v;
            var w = Held(weight, on);
            if (w is ErrorValue) return w;
            if (v is EmptyValue && plain != null && IsExcluded(source, r, plain) || w is EmptyValue && plainWeight != null && IsExcluded(source, r, plainWeight)) continue;
            if (v is EmptyValue) { if (empties++ == 0) firstEmpty = r; continue; }
            if (w is EmptyValue) { if (unweighed++ == 0) firstUnweighed = r; continue; }
            if (w is not (NumberValue or SpanValue)) return Err("SR303", $"a weight is a number or a length of time, but '{by}' is {Kind(w)}");
            // (Each against the first that tells its kind, as the numbers added up are.)
            if (told != null && (told is SpanValue != w is SpanValue || told is NumberValue before && w is NumberValue now && !Unit.Compatible(before.Unit, now.Unit)))
                return Err("SR302", $"the weights of an average are of one kind, and '{by}' is {Kind(told)} and {Kind(w)}");
            if (told is null or NumberValue { Unit.IsAny: true }) told = w;
            decimal n = w is NumberValue number ? number.N : (decimal)((SpanValue)w).S.Ticks / TimeSpan.TicksPerSecond;
            if (n < 0) under ??= (w, r);
            values.Add(v);
            weights.Add(n);
        }
        if (empties > 0) return EmptiesSaid(empties, rows.Count, text, source, firstEmpty);
        if (unweighed > 0)
            return Err("SR306", $"{unweighed} of the {rows.Count} weights '{by}' are empty (the first is row {Quote(RowLabel(source, firstUnweighed))} of '{source.Name}'), and an empty cell is not zero: fill them in, write '{by} ?? 0' for those rows to count for nothing, or 'where {by} is not empty' to leave them out");
        if (under is var (less, at))
            return Err("SR303", $"a weight is 0 or more, and '{by}' is {Format(less)} (row {Quote(RowLabel(source, at))} of '{source.Name}')");

        try { if (weights.Sum() == 0) return EmptyValue.Instance; }
        catch (OverflowException) { return Err("SR303", $"the weights '{by}' come to too large a number"); }
        // (What the values are, and what an average says of those it does not take, is the plain average's: Combine.)
        return Combine("avg", values, text, weights: weights);
    }

    // What is said of empty values among those a sum or an average (plain or weighted) is of: an empty cell is not zero.
    Value EmptiesSaid(int empties, int of, string text, TableData source, int first) =>
        Err("SR306", $"{empties} of the {of} values of '{text}' are empty (the first is row {Quote(RowLabel(source, first))} of '{source.Name}'), and an empty cell is not zero: fill them in, write '{text} ?? <value>' to count them, or 'where {text} is not empty' to leave them out");

    // What numbers come to with each counted for as much as its weight: the sum of each times its weight, over the sum
    // of the weights (which is not nought).
    static decimal Weighed(List<decimal> of, List<decimal> weights)
    {
        decimal sum = 0;
        for (int i = 0; i < of.Count; i++) sum += of[i] * weights[i];
        return sum / weights.Sum();
    }

    // The table an aggregate names with one of its columns: 取引 in sum(取引.金額 same 月).
    TableData? QualifiedTable(CallExpr call, Ctx ctx)
    {
        var here = new TablesHere(this, ctx, false);
        return TableOf(call, ref here, GroupsOf(ctx));
    }

    // The table whose rows a row of groups stands for, where the formula is on one: a pivot's, a question's of groups, a
    // pair's of runs.
    TableData? GroupsOf(Ctx ctx) => ctx.Pivot != null ? ctx.Table?.Source : ctx.Group?.Source ?? RunSource(ctx.Table);

    // The table an aggregate names: with the column it works on, `sum(取引.金額)`, or, working on none of a table, in its
    // condition, `count(where 取引.金額 > 3)`. But not in the condition of an aggregate on a row of groups: there the
    // aggregate is of the group's rows (no table before its `where`), and its condition is one of those rows, in which
    // the name of the table the groups are of before a column is the row's own column, and another table's column a
    // whole column, as in every condition of rows. (`count(where logs.ms > 3)` under a pivot of logs counted the rows
    // of the whole of logs, the same for every group, while the pivot's own `where logs.ms > 3` kept its rows; and
    // `count(where other.n > 3)` there counted the rows of `other`. DESIGN.md §11.446, §11.447.)
    internal static TableData? TableOf<T>(CallExpr call, ref T names, TableData? groupsOf) where T : struct, ITableNames =>
        TableNamedIn(call.Arg, ref names) ?? (groupsOf == null ? TableNamedIn(call.Where, ref names) : null);

    // Which table a name in an aggregate says, where it stands: null, none, or a column of the row there (`path`: written
    // with a column after it, `取引.金額`).
    internal interface ITableNames { TableData? Table(string name, bool path); }

    // (`noted`: of a formula looked at before it is worked out, where what is known of a column is told or not, see Named.)
    struct TablesHere(Workbook wb, Ctx ctx, bool noted) : ITableNames
    {
        public bool Untold;

        public TableData? Table(string name, bool path) =>
            wb._tables.TryGetValue(name, out var t)
            && !(noted ? ctx.Table != null && Valued(wb.Named(ctx.Table, name, ref Untold)) : IsColumnHere(name, ctx))
            && !(path && wb.IsPartHere(name, ctx)) ? t : null;
    }

    // The table named in what an aggregate works on or in its condition. One reading for the calculation, for the names
    // looked at before it and for the formula of Excel: written three times, what was put right in the first, §11.293,
    // was wrong in the others, and `count(where 数 != sum(上限.数))` was refused as rows of 上限. DESIGN.md §11.404.
    internal static TableData? TableNamedIn<T>(Expr? e, ref T names) where T : struct, ITableNames
    {
        switch (e)
        {
            case PathExpr { Segs: [NameSeg head, NameSeg, ..] }: return names.Table(head.Name, true);
            case UnaryExpr u: return TableNamedIn(u.Operand, ref names);
            case MemberExpr m: return TableNamedIn(m.Of, ref names);
            case BinaryExpr b: return TableNamedIn(b.Left, ref names) ?? TableNamedIn(b.Right, ref names);
            // (Not what an aggregate within it names: that one goes over its own rows. `count(where 金額 >
            // avg(取引.金額))` in a pivot counted every row of 取引 in each group, not the group's rows above the
            // average of all: the table the inner one named was taken for the outer one's. DESIGN.md §11.293.)
            // (A window is of the rows the aggregate counts, of the table its column is of: `max(runs(logs.時刻 gap
            // 1s) where 失敗)`, `max(cumsum(logs.件数) where …)`. Its table was looked for outside it alone, and the
            // aggregate had "no table here" unless the column was written again beside it. Soro-Lab r83, §11.337.)
            case CallExpr { OfTable: { } of } when names.Table(of, false) is { } placed: return placed;
            case CallExpr c when !c.IsWindow && (c.IsAggregate || c.Where != null): return null;
            case CallExpr c:
                foreach (var a in c.Args) if (TableNamedIn(a, ref names) is { } inArgs) return inArgs;
                return TableNamedIn(c.Arg, ref names);
            default: return null;
        }
    }

    TableData? CountedTable(CallExpr call, Ctx ctx) =>
        call is { Name: "count", Arg: PathExpr { Segs: [NameSeg whole] } } && _tables.TryGetValue(whole.Name, out var t) && !IsColumnHere(whole.Name, ctx) ? t : null;

    // (Of the row the formula stands on alone: a column of a row asking around it is not read by its name. See EvalPath.)
    static bool IsColumnHere(string name, Ctx ctx) => Valued(ctx.Table?.Find(name));

    // (A subset's column, whether a row is one of them, is read by its name as a condition, `where 失敗`, `not 失敗`; where
    // the name stands for rows, an aggregate's table (`count(失敗)`, `last(失敗).元`) or a table's column (`失敗.時刻`), it
    // is the subset's rows, in a row of the table as anywhere. `first(logs where … after last(失敗))` read `last(失敗)` as
    // the last value of the column, true. DESIGN.md §11.349.)
    static bool Valued(Column? c) => c != null && !OfSubset(c);

    // Whether a column is a subset's, or the copy of one in a table made from the subset's table (`subset 単独` of logs
    // has logs' hidden `失敗` too, linked to it, with no declaration of its own). On a row of 単独, `count(失敗 same 元)`
    // read that copy as a column of true and false and counted every row of the file, and `all(単独, any(失敗 same 元))`
    // held of a file with no failure, with nothing said. Soro-Lab r92, DESIGN.md §11.353.
    internal static bool OfSubset(Column? c)
    {
        for (; c != null; c = c.LinkedTo) if (c.Decl?.Subset == true) return true;
        return false;
    }
}
