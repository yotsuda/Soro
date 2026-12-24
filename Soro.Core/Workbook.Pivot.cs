using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    /// <summary>
    /// Which rows of the source stand behind each row and each cell of a pivot.
    ///
    /// When the source reads CSV files, this is worked out chunk by chunk, each a unit of its own (DESIGN.md §11.5): the
    /// values each grouping column takes in a chunk, how many rows each combination has there, and a column of numbers
    /// added up for each combination. After an edit only the chunk it touched is gone through again, and a plain
    /// `sum(金額)` in a cell comes from those subtotals. The lists of rows themselves are made only when something needs
    /// them: a formula that is more than a plain column, or a group with an empty or failed cell in it.
    ///
    /// What is found (<see cref="Grouping"/>) is the unit of the pivot's rows, kept from one version of the book to the
    /// next; this is it as one version reads it, with that version's source.
    /// </summary>
    internal sealed class PivotGroups
    {
        const int MaxLocalGroups = 1 << 16;

        readonly Workbook _wb;
        Value GroupKey(Value v) => _wb.GroupKey(v);
        readonly TableData _source;
        readonly Column[] _keys;          // the `rows` columns, then the `across` column if there is one
        readonly string _name;
        readonly Grouping _g;

        // The source's rows chunk by chunk (DESIGN.md §11.10): of a file's table, its chunks; of the rows a condition keeps
        // of one (`KeptBy`), the chunks of that table, each with the rows it keeps there. The units of a chunk are of the
        // file's table and read its columns (`_of`: the keys there) at its rows. Null: the source has no chunks.
        readonly TableData? _file;
        readonly Formula[] _where = [];
        readonly Column[] _of = [];
        Piece[]? _pieces;

        // A chunk of the file's table, the rows the source has of it (from 0 there; null: all), and the source's row of
        // the first of them.
        readonly record struct Piece(Segment Segment, int[]? Kept, int First)
        {
            public int Count => Kept?.Length ?? Segment.Cells.Rows.Length;
            public int Row(int i) => Segment.FirstRow + (Kept?[i] ?? i);
        }

        // (Of a source over a file's table in an order of its own, the chunks of that one too, DESIGN.md §11.48: what the
        // groups are, and what they add up to, does not hang on the order.)
        static (TableData? File, Formula[] Where, Column[] Of) Chunks(Workbook wb, TableData source, Column[] keys)
        {
            if (wb.OverFile(source) is not { } under) return (null, [], []);
            var of = new Column[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                if (Down(keys[i]) is not { } to || !ReferenceEquals(under.File.Find(keys[i].Name), to)) return (null, [], []);
                of[i] = to;
            }
            return (under.File, under.Where, of);
        }

        // (The conditions, as a unit of a chunk is told by: said of the columns of the file's table, by their names.)
        string? WhereText => _where.Length == 0 ? null : string.Join(" & ", _where.Select(w => w.Text));

        // From a place among the rows the chunks keep, in the order of the file, to the row of the source: null when they
        // are the same (the source stands in the order of the file).
        int[]? _places;
        bool _placed;

        int SourceRow(int place) => Places() is { } places ? places[place] : place;

        int[]? Places()
        {
            if (!Volatile.Read(ref _placed))
                lock (this)
                    if (!_placed)
                    {
                        if (!ReferenceEquals(_file, _source) && !InFileOrder(_source))
                        {
                            var from = FromFile(_source, _file!);
                            var pieces = Pieces();
                            var places = new int[pieces.Sum(p => p.Count)];
                            foreach (var piece in pieces) for (int i = 0; i < piece.Count; i++) places[piece.First + i] = from[piece.Row(i)];
                            _places = places;
                        }
                        Volatile.Write(ref _placed, true);
                    }
            return _places;
        }

        // (Each chunk's kept rows are its unit's: asked for again, it is the one this version has.)
        Piece[] Pieces()
        {
            if (_pieces != null) return _pieces;
            var pieces = new Piece[_file!.Segments.Count];
            for (int s = 0, first = 0; s < pieces.Length; s++)
            {
                var segment = _file.Segments[s];
                pieces[s] = new Piece(segment, Kept(segment), first);
                first += pieces[s].Count;
            }
            return _pieces = pieces;
        }

        // (Those every condition keeps: each a unit of the chunk.)
        int[]? Kept(Segment s)
        {
            if (_where.Length == 0) return null;
            var kept = _wb.KeptIn(_file!, s, _where[0]).Rows;
            for (int w = 1; w < _where.Length; w++) kept = [.. kept.Intersect(_wb.KeptIn(_file!, s, _where[w]).Rows)];
            return kept;
        }

        // The column of the file's table a column of the source is (null: none, as it is calculated in the source).
        Column? InFile(Column c) => Down(c) is { } to && ReferenceEquals(_file!.Find(c.Name), to) ? to : null;

        /// <summary>The groups found, of no version of the book: the values, and where each row of the source goes.</summary>
        internal sealed class Grouping
        {
            public required int RowKeys { get; init; }
            public required (List<Value> Values, Dictionary<Value, int> Index)[] Sets { get; init; }
            public required (List<Value> Values, Dictionary<Value, int> Index)? Across { get; init; }
            public int RowCount { get; set; }

            // By chunk: the keys of each grouping column there, and where each of them is in the column's set.
            public bool Chunked { get; init; }
            public ChunkKeys[][] ChunkKeys { get; init; } = [];
            public int[][][] Final { get; init; } = [];

            // Worked out when asked for (by whichever version asks first: each is of the source alone).
            public List<int>[]? Rows;
            public List<int>[][]? Cells;
        }

        // A column added up for every row and cell of the pivot, by the column's name (none: the rows counted) and the
        // text of the condition it is added up under (none: every row). Of this version: the column may be calculated
        // otherwise in the next, while the groups are the same. Each kept as a part of a calculation, with what it read,
        // noted to every unit that asks (not only the first).
        readonly Dictionary<(string Column, string? Where), Calc> _totals = new();

        public (List<Value> Values, Dictionary<Value, int> Index)[] Sets => _g.Sets;
        public (List<Value> Values, Dictionary<Value, int> Index)? Across => _g.Across;
        public int RowCount { get => _g.RowCount; set => _g.RowCount = value; }
        int Slots => (Across?.Values.Count ?? 0) + 1;        // one for each spread value, and the last for the whole row
        int RowKeys => _g.RowKeys;

        /// <summary>What was found, to be kept by the unit of the pivot's rows.</summary>
        public Grouping Found => _g;

        // How far going through the source has got, told of a large one (a pivot of a log of a million rows takes a
        // while, and its rows' calculated columns are worked out as it goes): said in the editor, and each step gives
        // the book its time again, so that a pivot that goes on is not given up for one that stands still.
        void Tell(int done, string doing)
        {
            if (_source.RowCount < 100_000 || Progress.Value is not { } told) return;
            told(done, _source.RowCount, $"{_name}: {doing} the rows of {_source.Name} ({done:#,0} of {_source.RowCount:#,0} rows)");
        }

        /// <summary>The groups found before, read by this version, over its source (of the same rows).</summary>
        public PivotGroups(Workbook wb, string name, TableData source, Column[] keys, Grouping found)
        {
            (_wb, _name, _source, _keys, _g) = (wb, name, source, keys, found);
            if (found.Chunked) (_file, _where, _of) = Chunks(wb, source, keys);
        }

        /// <summary>The groups of the source by the `rows` columns, and the `across` column if there is one: worked out now.</summary>
        public PivotGroups(Workbook wb, string name, TableData source, Column[] rowColumns, Column? spread, string?[]? every = null, (decimal Low, decimal High)?[]? cycles = null)
        {
            _wb = wb;
            _name = name;
            _source = source;
            _keys = spread == null ? rowColumns : [.. rowColumns, spread];
            // (What a key is read from: noted whole, as the chunks may give it without reading a cell.)
            foreach (var key in _keys) wb.Note(source, key);
            // (A key worked out from a formula: all its cells first, side by side where they can be, not one chunk after
            // another as the chunks ask. A pivot that stands before its table in the book is grouped before the table's
            // columns are worked out.)
            foreach (var key in _keys) wb.AllCellsOf(source, key);

            (_file, _where, _of) = Chunks(wb, source, _keys);
            bool chunked = _file != null;
            var sets = new (List<Value>, Dictionary<Value, int>)[_keys.Length];
            ChunkKeys[][] chunkKeys = [];
            int[][][] final = [];

            if (!chunked)
            {
                for (int k = 0; k < _keys.Length; k++)
                {
                    var key = _keys[k].Name;
                    sets[k] = Every(wb.ValueSet(source, _keys[k], done => Tell(done, $"grouping by {key}")), every, cycles, k);
                }
            }
            else
            {
                var pieces = Pieces();
                int segments = pieces.Length;
                chunkKeys = new ChunkKeys[segments][];
                final = new int[segments][][];
                for (int s = 0; s < segments; s++)
                {
                    Tell(pieces[s].First, "grouping");
                    chunkKeys[s] = new ChunkKeys[_keys.Length];
                    for (int k = 0; k < _keys.Length; k++) chunkKeys[s][k] = KeysOf(pieces[s].Segment, k);
                    final[s] = new int[_keys.Length][];
                }

                for (int k = 0; k < _keys.Length; k++)
                {
                    // The different keys over the whole file, as they first appear, each with a value read from a row that holds it.
                    var valueOf = new Dictionary<object, Value>();
                    var values = new List<Value>();
                    var seen = new HashSet<Value>();
                    for (int s = 0; s < segments; s++)
                    {
                        var keys = chunkKeys[s][k];
                        for (int d = 0; d < keys.Distinct.Length; d++)
                        {
                            if (valueOf.ContainsKey(keys.Distinct[d])) continue;
                            var value = wb.Read(source, SourceRow(pieces[s].First + keys.FirstRow[d]), _keys[k]);
                            valueOf[keys.Distinct[d]] = value;
                            if (seen.Add(GroupKey(value))) values.Add(value);
                        }
                    }
                    // (Of a source in an order of its own: as they first appear in that order, not in the file's.)
                    if (Places() is { } places)
                    {
                        var firstAt = new Dictionary<Value, int>();
                        for (int s = 0; s < segments; s++)
                        {
                            var keys = chunkKeys[s][k];
                            for (int i = 0; i < keys.Local.Length; i++)
                            {
                                var key = GroupKey(valueOf[keys.Distinct[keys.Local[i]]]);
                                int row = places[pieces[s].First + i];
                                if (!firstAt.TryGetValue(key, out int at) || row < at) firstAt[key] = row;
                            }
                        }
                        values = [.. values.OrderBy(v => firstAt[GroupKey(v)])];
                    }
                    sets[k] = Every(wb.Arrange(values, _keys[k]), every, cycles, k);
                    for (int s = 0; s < segments; s++)
                        final[s][k] = [.. chunkKeys[s][k].Distinct.Select(key => sets[k].Item2[GroupKey(valueOf[key])])];
                }
            }

            _g = new Grouping
            {
                RowKeys = rowColumns.Length,
                Sets = sets[..rowColumns.Length],
                Across = spread == null ? null : sets[rowColumns.Length],
                Chunked = chunked,
                ChunkKeys = chunkKeys,
                Final = final,
            };
        }

        // `rows 日 = 時刻.date every day`: the days between the first and the last, each one, those no row has among them (a
        // day the service ran and wrote no timeout is a row of 0, not a day left out); `every month` so of months. What is
        // no day stays after them, as it was. (No more than a pivot may have: past that, the rows are too many, as said.)
        (List<Value> Values, Dictionary<Value, int> Index) Every((List<Value> Values, Dictionary<Value, int> Index) set, string?[]? every, (decimal Low, decimal High)?[]? cycles, int k)
        {
            if (every is null || k >= every.Length || every[k] is not { } step) return set;
            // (`every 1` of numbers: the steps from the smallest to the largest, or round the whole of a part of a time,
            // `時刻.hour every 1` the hours 0 to 23; a step no row is on a row (a column) of 0. Soro-Lab r67, §11.301.)
            if (decimal.TryParse(step, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var by1))
            {
                var numbers = set.Values.OfType<NumberValue>().Where(v => v.Unit.IsNone).ToList();
                if (by1 <= 0 || numbers.Count == 0 && cycles?.ElementAtOrDefault(k) == null) return set;
                var like = numbers.FirstOrDefault() ?? new NumberValue(0, Unit.None, Plain: true);
                var (low, high) = cycles?.ElementAtOrDefault(k) ?? (numbers.Min(v => v.N), numbers.Max(v => v.N));
                var steps = new List<Value>();
                for (var x = low; x <= high && steps.Count <= MaxPivotRows; x += by1) steps.Add(like with { N = x });
                steps.AddRange(set.Values.Where(v => v is not NumberValue));
                return Indexed(steps, set.Values);
            }
            var days = set.Values.OfType<DateValue>().Select(d => d.D).ToList();
            var months = set.Values.OfType<MonthValue>().Select(m => m.Year * 12 + m.Month - 1).ToList();
            var filled = new List<Value>();
            if (step == "day" && days.Count > 0)
                for (var d = days.Min(); d <= days.Max() && filled.Count <= MaxPivotRows; d = d.AddDays(1)) filled.Add(new DateValue(d));
            // (`rows 曜日 = 時刻.weekday every day`: the seven days of the week, Mon to Sun, a day no row was written on a row
            // of 0. A week has no first and last day the rows fall on: all of it. Soro-Lab r65, DESIGN.md §11.299.)
            else if (step == "day" && set.Values.Any(v => v is TextValue { S: var s } && WeekdayRank(s) != null))
            {
                filled.AddRange(Weekdays.Select(d => (Value)new TextValue(d)));
                filled.AddRange(set.Values.Where(v => !(v is TextValue { S: var s } && WeekdayRank(s) != null)));
                return Indexed(filled, set.Values);
            }
            // (`rows 週 = 時刻.week every week`: the Mondays between, a week nothing happened in a row of 0. DESIGN.md §11.165.)
            else if (step == "week" && days.Count > 0)
                for (var d = days.Min(); d <= days.Max() && filled.Count <= MaxPivotRows; d = d.AddDays(7)) filled.Add(new DateValue(d));
            else if (step == "month" && months.Count > 0)
                for (int m = months.Min(); m <= months.Max() && filled.Count <= MaxPivotRows; m++) filled.Add(new MonthValue(m / 12, m % 12 + 1));
            // (`every 5min`: the slots between the first and the last, a slot nothing was written in a row of 0; so of
            // lengths too, `floor(所要, 100ms) every 100ms`. DESIGN.md §11.225.)
            else if (TrySpan(step, out var by) && by > TimeSpan.Zero && set.Values.OfType<DateTimeValue>().Select(v => v.T).ToList() is { Count: > 0 } times)
            {
                for (var t = times.Min(); t <= times.Max() && filled.Count <= MaxPivotRows; t += by) filled.Add(new DateTimeValue(t));
                filled.AddRange(set.Values.Where(v => v is not DateTimeValue));
                return Indexed(filled, set.Values);
            }
            else if (TrySpan(step, out by) && by > TimeSpan.Zero && set.Values.OfType<SpanValue>().Select(v => v.S).ToList() is { Count: > 0 } lengths)
            {
                for (var l = lengths.Min(); l <= lengths.Max() && filled.Count <= MaxPivotRows; l += by) filled.Add(new SpanValue(l));
                filled.AddRange(set.Values.Where(v => v is not SpanValue));
                return Indexed(filled, set.Values);
            }
            else return set;
            filled.AddRange(set.Values.Where(v => v is not (DateValue or MonthValue)));
            return Indexed(filled, set.Values);
        }

        // (And any value of the column that is not on the steps, after them: said (SR241), and counted where it is.)
        (List<Value> Values, Dictionary<Value, int> Index) Indexed(List<Value> filled, List<Value> had)
        {
            var index = new Dictionary<Value, int>(filled.Count);
            for (int i = 0; i < filled.Count; i++) index[GroupKey(filled[i])] = i;
            foreach (var v in had)
                if (!index.ContainsKey(GroupKey(v))) { index[GroupKey(v)] = filled.Count; filled.Add(v); }
            return (filled, index);
        }

        // The keys of a grouping column in one chunk, at the rows the source has of it (their places among those): a column
        // of the data by the text of its cell (whatever type the text is read as: so where it is in the file is part of
        // what this is), a calculated one by its value.
        ChunkKeys KeysOf(Segment s, int k)
        {
            var key = _of[k];
            return _wb.OfChunk(_file!, s, ("keys", key.Name, key.Raw is FieldColumn of ? of.Field : -1, WhereText), () =>
            {
                var piece = new Piece(s, Kept(s), 0);
                var index = new Dictionary<object, int>();
                var distinct = new List<object>();
                var firstRow = new List<int>();
                var local = new int[piece.Count];
                for (int i = 0; i < local.Length; i++)
                {
                    int row = piece.Row(i);
                    _wb.At(_file!, row);
                    object found = key.Raw is FieldColumn field ? field[row] : GroupKey(_wb.Read(_file!, row, key));
                    if (!index.TryGetValue(found, out int at))
                    {
                        at = index[found] = distinct.Count;
                        distinct.Add(found);
                        firstRow.Add(i);
                    }
                    local[i] = at;
                }
                return new ChunkKeys([.. distinct], [.. firstRow], local);
            });
        }

        // ---- the lists of rows ----

        /// <summary>The rows of the source behind a row of the pivot; with a cell (from 0), only those of that spread value.</summary>
        public IReadOnlyList<int> Rows(int group, int cell = -1)
        {
            if (_g.Rows == null) Materialize();
            return cell >= 0 && _g.Cells != null ? _g.Cells[group][cell] : _g.Rows![group];
        }

        // The rows behind each row of the pivot, as what the source is narrowed to in an aggregate of that row: made when
        // first asked for.
        RowSet?[]? _narrowed;

        /// <summary>
        /// The rows behind a row of the pivot, as what its source is narrowed to in an aggregate of that row (DESIGN.md
        /// §11.124): one for the row, so that what is worked out of them (the order of a window, what they come to) is
        /// there for every cell and every column of the row.
        /// </summary>
        public RowSet Narrowed(int group, TableData source)
        {
            var rows = Rows(group);
            var all = LazyInitializer.EnsureInitialized(ref _narrowed, () => new RowSet?[RowCount]);
            return all[group] ?? Interlocked.CompareExchange(ref all[group], new RowSet(source, rows), null) ?? all[group]!;
        }

        void Materialize()
        {
            lock (_g)
            {
                if (_g.Rows != null) return;
                int columns = Across?.Values.Count ?? 0;
                var rows = new List<int>[RowCount];
                var cells = Across == null ? null : new List<int>[RowCount][];
                for (int g = 0; g < RowCount; g++)
                {
                    rows[g] = [];
                    if (cells != null) cells[g] = [.. Enumerable.Range(0, columns).Select(_ => new List<int>())];
                }

                void Put(int row, int group, int cell)
                {
                    rows[group].Add(row);
                    cells?[group][cell].Add(row);
                }

                if (_g.Chunked)
                {
                    var pieces = Pieces();
                    for (int s = 0; s < pieces.Length; s++)
                    {
                        Tell(pieces[s].First, "sorting out");
                        for (int i = 0; i < pieces[s].Count; i++)
                        {
                            int g = 0;
                            for (int k = 0; k < RowKeys; k++) g = g * Sets[k].Values.Count + _g.Final[s][k][_g.ChunkKeys[s][k].Local[i]];
                            Put(SourceRow(pieces[s].First + i), g, Across == null ? 0 : _g.Final[s][RowKeys][_g.ChunkKeys[s][RowKeys].Local[i]]);
                        }
                    }
                    // (Put in the order of the file: of a source in an order of its own, the rows of each group in that.)
                    if (_places != null)
                        for (int g = 0; g < RowCount; g++)
                        {
                            rows[g].Sort();
                            if (cells != null) foreach (var list in cells[g]) list.Sort();
                        }
                }
                else
                {
                    for (int r = 0; r < _source.RowCount; r++)
                    {
                        if ((r & 1023) == 0) _wb.Alive();
                        if ((r & 0x3FFF) == 0) Tell(r, "sorting out");
                        int g = 0;
                        for (int k = 0; k < RowKeys; k++) g = g * Sets[k].Values.Count + Sets[k].Index[GroupKey(_wb.Read(_source, r, _keys[k]))];
                        Put(r, g, Across == null ? 0 : Across.Value.Index[GroupKey(_wb.Read(_source, r, _keys[RowKeys]))]);
                    }
                }
                (_g.Cells, _g.Rows) = (cells, rows);
            }
        }

        // ---- subtotals ----

        /// <summary>
        /// A plain aggregate of a column over a row or a cell of the pivot, from the chunks'
        /// subtotals. Null when it cannot be had that way: then the rows are gone through, and
        /// whatever is wrong with them is reported as it always was. A null column is `count()`.
        /// </summary>
        public Value? Quick(string name, Column? column, int group, int cell, Formula formula, Expr? where = null)
        {
            if (!_g.Chunked || name is not ("sum" or "count" or "avg" or "min" or "max") || column == null && name != "count") return null;
            // (Added up once for the pivot: what is read is noted for each column of it that asks.)
            if (column != null && InFile(column) == null) return null;
            if (where != null && !OfTheFile(where)) return null;
            if (column != null) _wb.Note(_source, column);
            if (Totals(column, formula, where) is not { } totals) return null;
            var t = totals[group * Slots + (cell >= 0 ? cell : Slots - 1)];

            if (column == null) return new NumberValue(t.Rows, Unit.None);
            if (t.Dirty) return null;
            // Times: the first and the last of them, when they are all there is. (Anything else of them, or numbers among
            // them, is gone through row by row, and said as it always was.)
            if (t.Times > 0) return name is "min" or "max" && t.Count == 0 ? new DateTimeValue(name == "min" ? t.First : t.Last) : null;
            if (name == "count") return new NumberValue(t.Count, Unit.None);
            if (t.Count == 0)
            {
                if (name != "sum") return EmptyValue.Instance;
                // A sum of no rows is zero in the unit of the column it would have added: the unit the
                // column is declared in, or the one its other rows and cells came to.
                var unit = column.Type is { Kind: TypeKind.Unit, Unit: { } declared } ? declared
                    : totals.FirstOrDefault(other => other.Count > 0 && other.Unit is { IsAny: false }).Unit ?? Unit.Any;
                return new NumberValue(0, unit);
            }
            return new NumberValue(name switch { "sum" => t.Sum, "avg" => t.Sum / t.Count, "min" => t.Min, _ => t.Max }, t.Unit!, t.Percent, Plain: t.Plain && name is "min" or "max");
        }

        // Whether a condition of an aggregate over the pivot's rows means on a row of the file's table what it means on the
        // source's (DESIGN.md §11.20): every column it names is one of the file's, through the source, and it adds up
        // nothing itself (which, over the file's table, would be over other rows).
        bool OfTheFile(Expr where)
        {
            if (Aggregate(where) != null || SaysThis(where)) return false;
            // (As of a table's `where` over a file's table, OfFile: a row of a pair is `at` the times it lasted, the row
            // of the file it began with at its own; rows are counted along the source; `SOURCE.column` is of its row.
            // `count(where at 印)` in a pivot of a pair, and in a question of its groups, counted the rows of the file
            // written at that time, none, where `count(PAIR where at 印)` found the row going on then. DESIGN.md §11.447.)
            if (!ReferenceEquals(_file, _source) && (SaysAt(where) || SaysRowsFrom(where) || _wb.ByTable(where, _source))) return false;
            foreach (var name in Names(where))
                if (_source.Find(name) is { } c ? InFile(c)?.Name != name : _file!.Find(name) != null && !ReferenceEquals(_file, _source)) return false;
            return true;
        }

        // A column added up for every row and cell of the pivot: the chunks' subtotals, put where their keys belong.
        GroupTotal[]? Totals(Column? column, Formula formula, Expr? where)
        {
            var key = (column?.Name ?? "", where == null ? null : formula.Words(where));
            Calc? known;
            lock (_totals) _totals.TryGetValue(key, out known);
            if (known != null) _wb.Recall(known);
            else
            {
                // (The rows the condition keeps, of all the chunks side by side, before each chunk asks for its own.)
                if (where != null) { _wb.AllCellsOf(_file!, where); _wb.KeptBeside(_file!, formula, where); }
                known = _wb.Remember(() => TotalsNow(column, formula, where));
                lock (_totals) _totals[key] = known;
            }
            return (GroupTotal[]?)known.Made;
        }

        GroupTotal[]? TotalsNow(Column? column, Formula formula, Expr? where)
        {
            GroupTotal[]? totals = new GroupTotal[RowCount * Slots];
            var sizes = new int[_keys.Length];
            var pieces = Pieces();
            for (int s = 0; s < pieces.Length && totals != null; s++)
            {
                Tell(pieces[s].First, column == null ? "counting" : $"adding up {column.Name} over");
                long combinations = 1;
                for (int k = 0; k < _keys.Length; k++) combinations *= sizes[k] = _g.ChunkKeys[s][k].Distinct.Length;
                if (combinations > MaxLocalGroups) { totals = null; break; }
                if (combinations == 0) continue;

                if (LocalTotals(pieces[s].Segment, column == null ? null : InFile(column), formula, where) is not { } local) { totals = null; break; }
                for (int i = 0; i < local.Length; i++)
                {
                    if (local[i].Rows == 0) continue;
                    // The keys of this combination, the last column's first.
                    int rest = i, cell = 0, group = 0, stride = 1;
                    if (Across != null)
                    {
                        cell = _g.Final[s][RowKeys][rest % sizes[RowKeys]];
                        rest /= sizes[RowKeys];
                    }
                    for (int k = RowKeys - 1; k >= 0; k--)
                    {
                        group += _g.Final[s][k][rest % sizes[k]] * stride;
                        stride *= Sets[k].Values.Count;
                        rest /= sizes[k];
                    }
                    totals[group * Slots + Slots - 1].Add(local[i]);
                    if (Across != null) totals[group * Slots + cell].Add(local[i]);
                }
            }
            return totals;
        }

        // One chunk's rows counted, and one of its columns added up, for each combination of keys the chunk holds, of the
        // rows a condition keeps when there is one: a unit of the chunk, which reads its keys (units of the chunk too), the
        // rows the condition keeps there (another) and the column's cells there. Null: the condition cannot be told on a
        // row of the chunk (the rows are gone through, and what is wrong said as it always was).
        // (The column is the file's table's.)
        GroupTotal[]? LocalTotals(Segment segment, Column? column, Formula formula, Expr? where)
        {
            var what = ("grouped", string.Join("|", _of.Select(k => $"{k.Name}@{(k.Raw is FieldColumn f ? f.Field : -1)}")), column?.Name ?? "", WhereText, where == null ? null : formula.Words(where));
            return _wb.OfChunk<GroupTotal[]?>(_file!, segment, what, () =>
            {
                var piece = new Piece(segment, Kept(segment), 0);
                // (Of the chunk's rows, from 0 there, in order: as the pivot's own condition keeps them.)
                int[]? passing = null;
                if (where != null)
                {
                    var kept = _wb.KeptIn(_file!, segment, formula, where);
                    if (kept.Untold >= 0) return null;
                    passing = kept.Rows;
                }
                var keys = new ChunkKeys[_of.Length];
                for (int k = 0; k < keys.Length; k++) keys[k] = KeysOf(segment, k);
                long combinations = 1;
                foreach (var k in keys) combinations *= k.Distinct.Length;
                var totals = new GroupTotal[combinations];
                for (int i = 0, p = 0; i < piece.Count; i++)
                {
                    if (passing != null)
                    {
                        int local = piece.Kept?[i] ?? i;
                        while (p < passing.Length && passing[p] < local) p++;
                        if (p == passing.Length || passing[p] != local) continue;
                    }
                    int at = 0;
                    for (int k = 0; k < keys.Length; k++) at = at * keys[k].Distinct.Length + keys[k].Local[i];
                    totals[at].Rows++;
                    if (column == null) continue;
                    int row = piece.Row(i);
                    _wb.At(_file!, row);
                    var v = _wb.Read(_file!, row, column);
                    if (v is NumberValue n) totals[at].Add(n);
                    else if (v is DateTimeValue time) totals[at].Add(time.T);
                    else totals[at].Dirty = true;
                }
                return totals;
            });
        }
    }
}
