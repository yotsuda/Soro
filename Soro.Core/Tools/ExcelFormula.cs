using System.Globalization;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// A formula of a book as a formula of Excel. Columns are named, as in the book: a cell of the same
/// row is <c>[@[金額]]</c>, a whole column of a table <c>明細[[金額]]</c>, a `value` a defined name.
///
/// Almost nothing here needs to be entered as an array formula: a condition over the rows of a
/// table is written with SUMPRODUCT, which takes arrays as they are. The exceptions are the
/// smallest, the largest and the middle value of the rows that match a condition
/// (<see cref="AsArray"/> says when), which Excel has no function for.
///
/// What has no plain formula (a running total by group, an aggregate of a formula) raises
/// <see cref="NotSupportedException"/> with the reason: that column is then written as values, and
/// the export says so.
/// </summary>
sealed class ExcelFormula(Workbook wb, Func<TableData, string> tableName, Func<string, string> valueName, Func<TableData, string, string>? columnName = null)
{
    // Where a formula stands: on a row of a table (`Array` false: its columns are cells of that
    // row), or over a table's rows at once (`Array` true: its columns are whole columns). Outer:
    // the row a condition inside an aggregate is asked from.
    sealed record Scope(TableData? Table, bool Array, Scope? Outer = null, Column? Cell = null);

    static NotSupportedException No(string why) => new(why);

    // (`.weekday` by its name in every language Excel runs in: TEXT(…,"ddd") is the day in the language of the machine.)
    static bool IsWeekday(Expr e) => e is MemberExpr { Names: [.., "weekday"] } or PathExpr { Segs: [.., NameSeg { Name: "weekday" }] };

    static string Weekday(string text) => $"CHOOSE(WEEKDAY({text},2),{string.Join(",", Workbook.Weekdays.Select(d => $"\"{d}\""))})";

    /// <summary>Whether the formula last made must be entered as an array formula (a cell of its own, with braces in Excel).</summary>
    public bool AsArray { get; private set; }

    string Entered(string formula)
    {
        AsArray = true;
        return formula;
    }

    string Start(Expr root, Scope scope)
    {
        (AsArray, _finer) = (false, false);
        return Expr(root, scope);
    }

    /// <summary>The formula of a calculated column, or of a pivot's cell column, for each of its rows.</summary>
    public string ForColumn(TableData t, Column c) =>
        // (The cells of a pivot of `every day` are empty before the first row of their column and after its last, where a
        // formula of Excel says 0: written as values.)
        c.CellIndex >= 0 && t.Decl.PivotEvery.Count > 0 ? throw No("the cells of a pivot of `every` are empty outside the days their column has rows of, which a formula does not say")
        : wb.LeavesUntold(t, c) ? throw No("a row whose condition an empty cell leaves untold is none of the subset, where Excel compares the empty text")
        : Made(Typed(c, Result(c.Decl!.Formula!.Root, new Scope(t, false, null, c.CellIndex >= 0 ? c : null)), new Scope(t, false, null, c.CellIndex >= 0 ? c : null)));

    public string ForValue(Formula f) => Made(Result(f.Root, new Scope(null, false)));

    /// <summary>The cell of another table a column shows, `""` where it is empty (a formula that comes to an empty cell gives 0).</summary>
    public string ForLinked(string cell, TableData of, Column column) => Empties(of, column) ? $"IF({cell}=\"\",\"\",{cell})" : cell;

    string Result(Expr root, Scope scope)
    {
        (AsArray, _finer) = (false, false);
        return Given(root, scope);
    }

    // What a cell is given: as an expression, but where it comes to an empty cell the text "", as every formula here says
    // an empty cell. (`col 写 = 量` of an empty 量 was 0.)
    string Given(Expr e, Scope s)
    {
        Deep();
        switch (e)
        {
            case PathExpr p when Reach(p, s) is { Column: { } column, Of: { } of } cell: return ForLinked(cell.Text, of, column);
            case CallExpr { IsAggregate: false, Name: "if", Args: { Count: >= 3 } args } when args.Count % 2 == 1:
                OneKindOfTime(Enumerable.Range(0, args.Count / 2).Select(i => args[2 * i + 1]).Append(args[^1]), s);
                return Enumerable.Range(0, args.Count / 2).Reverse().Aggregate(Given(args[^1], s), (rest, i) => $"IF({Expr(args[2 * i], s)},{Given(args[2 * i + 1], s)},{rest})");
            case BinaryExpr { Op: "??" } b when Expr(b.Left, s) is var left:
                OneKindOfTime([b.Left, b.Right], s);
                return $"IF({left}=\"\",{Given(b.Right, s)},{left})";
            default: return Expr(e, s);
        }
    }

    // The ways of an `if`, the two sides of `??`: where they are a length of time and a number of time, or numbers in two
    // units of time, the book holds each as the length of time it is, and Excel has days for the one and the number
    // for the other, 60,000 for a minute written in ms: no formula. The cells are written as values, numbers in one
    // unit (Holds), which what reads the column takes them for. Found by Excel itself, DESIGN.md §11.485.
    void OneKindOfTime(IEnumerable<Expr> ways, Scope s)
    {
        if (ways.Select(way => TimeOf(way, s)).Where(k => k.Kind is Time.Span or Time.Counted).Distinct().Count() > 1)
            throw No("it is a length of time one way and a number of seconds another, or numbers in two units of time, which Excel holds as days and as numbers");
    }

    // (Excel takes a formula of 8,192 characters at most, and does not open a workbook with a longer one: a list of
    // hundreds of values in `in (…)` comes to that. Written as values, and said.)
    const int Longest = 8192;
    static string Fits(string formula) =>
        formula.Length < Longest ? formula : throw No($"the formula would be {formula.Length:#,0} characters long, and Excel takes {Longest:#,0} at most");

    /// <summary>
    /// Whether a formula made, and written, has two times apart that are written finer than Excel holds a time (finer
    /// than 10 µs: see <see cref="Rounded"/>): what it comes to there may be a microsecond off the book's.
    /// </summary>
    public bool FinerThanHeld { get; private set; }

    // (Of the formula being made: it may yet be left unwritten, a column of values.)
    bool _finer;

    string Made(string formula)
    {
        formula = Fits(formula);
        FinerThanHeld |= _finer;
        return formula;
    }

    // ---- a number of seconds and a length of time ----
    //
    // In Excel a length of time is days, and a number in s is that number. Where Soro takes the one for the other
    // (Workbook.Operate: 所要 > 2s of a column in ms, 距離 / 2s in m/s, T * T in s²; DESIGN.md §11.187) the formula
    // says what makes them the same. For that, what each side is has to be known as it is written: of a column, by a
    // value it holds; of the rest, by how it is put together. Where it is not known and seconds may be in it, there
    // is no formula (the column is written as values), not one that may be wrong.

    enum Time { Plain, Span, Moment, Counted, United, Unknown }
    // (A nought of no unit yet, the sum of no lengths of time, is Plain here as a value; as a formula it is what it
    // adds up, TimeOf, and Excel's sum of no days is 0 days: the same beside a length of time. DESIGN.md §11.486.)

    static (Time Kind, decimal Per) KindOf(Value v) => v switch
    {
        SpanValue => (Time.Span, 0),
        DateValue or DateTimeValue => (Time.Moment, 0),
        NumberValue { Unit: var u } when u.IsNone || u.IsAny => (Time.Plain, 0),
        NumberValue { Unit: var u } => Workbook.SecondsPer(u) is { } per ? (Time.Counted, per) : (Time.United, 0),
        _ => (Time.Plain, 0),
    };

    (Time Kind, decimal Per) KindOf(TableData t, Column c) => Holds(t, c) is var h ? (h.Kind, h.Per) : default;

    /// <summary>
    /// The unit of time a column of lengths of time beside numbers in one unit of time is written in (an untyped
    /// `a + (b ?? 0s)`: a number in s where b is there, a length of time where it is not), or null of any other column.
    /// Soro takes the one for the other (DESIGN.md §11.187); Excel has days for the one and the number for the other, so
    /// the lengths are written as numbers in that unit, and formulas over the column take it as such. §11.205.
    /// </summary>
    public Unit? CountedUnit(TableData t, Column c) => Holds(t, c).Counted;

    /// <summary>A length of time as a number in a unit of time (s, ms, min, h, d); anything else as it is.</summary>
    public static Value InUnit(Value v, Unit unit) =>
        v is SpanValue span && Workbook.SecondsPer(unit) is { } per ? new NumberValue(Workbook.OfDouble(span.S.Ticks / (double)TimeSpan.TicksPerSecond / (double)per), unit)
        // (A number in another unit of time, of a column that holds several: in the one unit the column is written in.)
        : v is NumberValue { Unit: var has } n && !has.Equals(unit) && Workbook.SecondsPer(has) is { } from && Workbook.SecondsPer(unit) is { } to ? new NumberValue(n.N * from / to, unit)
        : v;

    /// <summary>
    /// A cell as the workbook holds it: one that names a row holds that row's key, a number or a date where the key is one
    /// (as text, `番.名` was MATCH("1", …) over the numbers of the key column, and #N/A). DESIGN.md §11.381.
    /// </summary>
    public static Value Written(Workbook wb, Value v) => v is RowValue row ? wb.KeyOfRow(row) : v;

    Value Cell(TableData t, int r, Column c) => Written(wb, wb.GetCell(t, r, c));

    readonly Dictionary<(TableData, Column), (Time Kind, decimal Per, Unit? Counted)> _holds = [];

    // What a column holds, as its first value says; of lengths of time and numbers of seconds, every row's, as they may
    // be both (see CountedUnit), or numbers in two units of time (not known: no formula reads the column).
    (Time Kind, decimal Per, Unit? Counted) Holds(TableData t, Column c)
    {
        if (!_holds.ContainsKey((t, c))) HoldsAll(t, [c]);
        return _holds[(t, c)];
    }

    /// <summary>
    /// What each of the columns holds (see Holds), found row by row, each row's cells together: a file is read a window
    /// of rows at a time, and column by column, a column mostly empty read to its end, the windows were read again for
    /// each column. A table of two logs of Windows events, 473 columns, took 105 seconds to write. DESIGN.md §11.332.
    /// </summary>
    public void HoldsAll(TableData t, IReadOnlyList<Column> columns)
    {
        var looked = columns.Where(c => !_holds.ContainsKey((t, c))).Distinct().Select(c => new Seen(c)).ToList();
        var open = looked.ToList();
        for (int r = 0; r < t.RowCount && open.Count > 0; r++)
        {
            for (int i = open.Count - 1; i >= 0; i--)
            {
                var s = open[i];
                var v = Cell(t, r, s.Column);
                if (v is EmptyValue or ErrorValue) continue;
                var k = KindOf(v);
                s.First ??= k;
                if (s.First.Value.Kind is not (Time.Span or Time.Counted)) { open.RemoveAt(i); continue; }
                if (k.Kind == Time.Span) s.Span = true;
                else if (k.Kind == Time.Counted && (s.Counted == null || ((NumberValue)v).Unit.Equals(s.Counted))) s.Counted = ((NumberValue)v).Unit;
                // (Numbers in two units of time, `if(…, ms, minutes)`, with lengths of time or without: the book holds each
                // as the length of time it is, and tells 60,000 ms the same as 1 min. Written as numbers in s, all of
                // them. They were "not known", and a formula that read the column was written all the same: `c = 1min`
                // held 60,000 against a part of a day. DESIGN.md §11.485.)
                else if (k.Kind == Time.Counted) s.Units = true;
                else { s.Other = true; open.RemoveAt(i); }
            }
        }
        foreach (var s in looked)
        {
            if (s.Units && !s.Other) _twoUnits.Add((t, s.Column));
            _holds[(t, s.Column)] = s.First == null ? (OfType(s.Column).Kind, OfType(s.Column).Per, (Unit?)null)
                : s.Other ? (Time.Unknown, 0m, null)
                : s.Units ? (Time.Counted, 1m, Unit.Of("s"))
                : s.Span && s.Counted != null ? (Time.Counted, Workbook.SecondsPer(s.Counted)!.Value, s.Counted)
                : (s.First.Value.Kind, s.First.Value.Per, null);
        }
    }

    readonly HashSet<(TableData, Column)> _twoUnits = [];

    /// <summary>Whether a column written in one unit of time (CountedUnit) holds numbers in two units of time or more.</summary>
    public bool TwoUnits(TableData t, Column c) => Holds(t, c).Counted != null && _twoUnits.Contains((t, c));

    sealed class Seen(Column column)
    {
        public Column Column => column;
        public (Time Kind, decimal Per)? First;
        public Unit? Counted;
        public bool Span, Other, Units;
    }

    // (Of a column with no value: as its type says.)
    static (Time Kind, decimal Per) OfType(Column c) => c.Type.Kind switch
    {
        TypeKind.TimeSpan => (Time.Span, 0),
        TypeKind.Date or TypeKind.DateTime => (Time.Moment, 0),
        TypeKind.Unit => Workbook.SecondsPer(c.Type.Unit!) is { } per ? (Time.Counted, per) : (Time.United, 0),
        TypeKind.Int or TypeKind.Number or TypeKind.Percent or TypeKind.Text or TypeKind.Bool => (Time.Plain, 0),
        _ => (Time.Unknown, 0),
    };

    (Time Kind, decimal Per) TimeOf(Expr e, Scope s)
    {
        Deep();
        switch (e)
        {
            case NumberLit n: return KindOf(new NumberValue(n.Value, n.Unit));
            case SpanLit: return (Time.Span, 0);
            case DateLit or DateTimeLit: return (Time.Moment, 0);
            case TextLit or BoolLit or MonthLit or EmptyLit: return (Time.Plain, 0);
            case UnaryExpr u: return u.Op == "not" ? (Time.Plain, 0) : TimeOf(u.Operand, s);
            case MemberExpr m:
                return m.Names[^1] is "date" or "week" ? (Time.Moment, 0) : (Time.Plain, 0);
            case PathExpr path when path.Segs[0] is NameSeg head:
            {
                var (of, column, rest) = ColumnOf(path, head, s);
                if (column == null && head.Name == Workbook.This) return (Time.Unknown, 0);
                (Time Kind, decimal Per) kind;
                // (A part of a fit: a number in its unit.)
                if (column == null && rest is [NameSeg fitPart] && wb.Fits.FirstOrDefault(f => f.Name == head.Name) is { Wrong: null, By.Count: 0 } fit)
                    return KindOf(new NumberValue(0, fitPart.Name switch { "slope" or "slopeError" => fit.SlopeUnit, "intercept" or "interceptError" => fit.YUnit, "xMin" or "xMax" => fit.XUnit, _ => Unit.None }));
                if (column != null) kind = KindOf(of!, column);
                // (A name that is no value's is not known: `is { }` of a pair that FirstOrDefault did not find held, and a table's
                // name before a column, `sum(t.wait)`, passed for a plain number: a sum of seconds held against a length of
                // time was SUM(t[wait])=(91.5/86400), seconds against days, FALSE of a check that holds. DESIGN.md §11.462.)
                else if (wb.Values.FirstOrDefault(v => v.Name == head.Name) is { Name: not null } value) kind = KindOf(Written(wb, value.Value));
                else return (Time.Unknown, 0);
                if (rest.Count == 0) return kind;
                // (所要.seconds, 時刻.date, 時刻.hour: a part of a time is a number, its day a day.)
                return rest is [NameSeg part] && kind.Kind is Time.Span or Time.Moment ? part.Name is "date" or "week" ? (Time.Moment, 0) : (Time.Plain, 0) : (Time.Unknown, 0);
            }
            case BinaryExpr b:
            {
                if (b.Op is not ("+" or "-" or "*" or "/" or "^" or "??")) return (Time.Plain, 0);
                var (l, r) = (TimeOf(b.Left, s), TimeOf(b.Right, s));
                if (l.Kind == Time.Unknown || r.Kind == Time.Unknown) return (Time.Unknown, 0);
                bool Of(Time k, params Time[] among) => among.Contains(k);
                switch (b.Op)
                {
                    case "??": return l == r ? l : (Time.Unknown, 0);
                    case "+" or "-":
                        if (l.Kind == Time.Moment) return r.Kind == Time.Moment ? (Time.Span, 0) : (Time.Moment, 0);
                        if (r.Kind == Time.Moment) return (Time.Moment, 0);
                        if (l.Kind == Time.Span || r.Kind == Time.Span) return (Time.Span, 0);
                        return l;
                    case "*":
                        if (l.Kind == Time.Span && r.Kind == Time.Plain || l.Kind == Time.Plain && r.Kind == Time.Span) return (Time.Span, 0);
                        if (l.Kind == Time.Plain) return r;
                        if (r.Kind == Time.Plain) return l;
                        return (Time.United, 0);
                    case "/":
                        if (Of(l.Kind, Time.Span, Time.Counted) && Of(r.Kind, Time.Span, Time.Counted) && (l.Kind == Time.Span || r.Kind == Time.Span || l.Per == r.Per)) return (Time.Plain, 0);
                        if (r.Kind == Time.Plain) return l;
                        return (Time.United, 0);
                    default:
                        return l.Kind == Time.Plain ? l : (Time.United, 0);
                }
            }
            case CallExpr c when !c.IsAggregate && c.Name is "abs" or "round" or "floor" or "ceil" && c.Args.Count >= 1: return TimeOf(c.Args[0], s);
            // (What adds up or picks among the cells of a column is what they are: seconds, lengths of time, times.)
            case CallExpr { IsAggregate: true, Name: "sum" or "avg" or "min" or "max" or "median", Arg: { } of, Args.Count: 0 }: return TimeOf(of, s);
            case CallExpr { IsAggregate: true, Name: "percentile", Arg: { } of, Args.Count: 1 }: return TimeOf(of, s);
            // (`avg(X weight W)`: what the values are, whatever they are weighed by.)
            case CallExpr { Name: ExprParser.Weighted, Args: [var averaged, _] }: return TimeOf(averaged, s);
            case CallExpr { Name: "if" } c when c.Args.Count >= 3 && c.Args.Count % 2 == 1:
            {
                var ways = Enumerable.Range(0, c.Args.Count / 2).Select(i => TimeOf(c.Args[2 * i + 1], s)).Append(TimeOf(c.Args[^1], s)).Distinct().ToList();
                return ways.Count == 1 ? ways[0] : (Time.Unknown, 0);
            }
            case CallExpr { Name: "hex", Args: [var of] }: return TimeOf(of, s);   // (a number is itself; a text has no formula, below)
            case CallExpr { Name: "count" or "countNumbers" or "countDistinct" or "len" or "mod" or "pi" }: return (Time.Plain, 0);
            case CallExpr { Name: "in", Args: [_, TextLit to] }: return Unit.TryParse(to.Value, out var into) ? KindOf(new NumberValue(0, into)) : (Time.Unknown, 0);
            case CallExpr { IsAggregate: false, Args.Count: >= 2 } row when ExprParser.AcrossTheRow.Contains(row.Name):
            {
                if (row.Name == "countNumbers") return (Time.Plain, 0);
                var kinds = row.Args.Select(a => TimeOf(a, s)).Distinct().ToList();
                return kinds.Count == 1 && row.Name is not ("var" or "varp") ? kinds[0] : (Time.Unknown, 0);
            }
            case CallExpr { Name: ".at" or ".xAt", Args: [PathExpr { Segs: [NameSeg named] }, _] } c when wb.Fits.FirstOrDefault(f => f.Name == named.Name) is { Wrong: null } fit:
                return KindOf(new NumberValue(0, c.Name == ".at" ? fit.YUnit : fit.XUnit));
            default: return (Time.Unknown, 0);
        }
    }

    // Whether seconds may be in what is not known: a number in s, or a length of time or a day, named anywhere in it.
    bool Mentions(Expr? e, Scope s, params Time[] kinds)
    {
        switch (e)
        {
            case null: return false;
            case NumberLit or SpanLit or DateLit or DateTimeLit: return kinds.Contains(TimeOf(e, s).Kind);
            case PathExpr p: return TimeOf(new PathExpr([p.Segs[0]], p.Start, p.End), s) is var k && (kinds.Contains(k.Kind) || k.Kind == Time.Unknown && p.Segs.Count > 1 && TimeOf(p, s) is var whole && kinds.Contains(whole.Kind));
            case UnaryExpr u: return Mentions(u.Operand, s, kinds);
            case MemberExpr m: return Mentions(m.Of, s, kinds);
            case BinaryExpr b: return Mentions(b.Left, s, kinds) || Mentions(b.Right, s, kinds);
            case CallExpr c: return c.Args.Any(a => Mentions(a, s, kinds)) || Mentions(c.Arg, s, kinds) || Mentions(c.Where, s, kinds);
            default: return false;
        }
    }

    static string Times(string text, decimal by) => by == 1 ? text : $"({text}*{Number(by)})";

    // (A number of seconds as days, and so on: divided, by a whole number. Times 0.0000115740740740740740740741, Excel
    // kept fifteen digits of that, cut off, and what came of it was not what it holds for the same length of time
    // written or calculated another way: see Days.)
    static string Over(string text, decimal by) => by == 1 ? text : $"({text}/{Number(by)})";

    /// <summary>
    /// To which digit of a second the difference of two times is written rounded, or null of one left as it is. Excel
    /// does not hold a time as the book does: it is a number of days since 1900, a double, and of a day of this century
    /// its last digit is some 0.6 µs. Five minutes between two times were 0.00347222222626442 days, their minutes
    /// 5.00000000582 (shown so in a wide column), 7.2 s were 7.19999992, so that `took.seconds >= 7.2` was FALSE there.
    /// Rounded to what the times it is made of are written to, the millisecond for most (<see cref="Finest"/>), the
    /// difference is as the book has it to the sixteenth digit, and so what is calculated from it. To the microsecond
    /// (all Excel holds of a time) is not far enough: each time is off by up to 0.3 µs, and `ended + 90s - began` was
    /// 390.000001 s. Times written finer than 10 µs are left as they are, as are two days (whole numbers).
    /// DESIGN.md §11.462.
    /// </summary>
    int? Rounded(BinaryExpr b, Scope s)
    {
        if (b.Op != "-" || TimeOf(b.Left, s).Kind != Time.Moment || TimeOf(b.Right, s).Kind != Time.Moment) return null;
        if (Finest(b.Left, s) is not { } l || Finest(b.Right, s) is not { } r) return null;
        // (Finer than is rounded: left as it is, and said once of the workbook. XlsxExport.)
        if (Math.Max(l, r) > 5) _finer = true;
        return Math.Max(l, r) switch { WholeDays => (int?)null, <= 3 => 3, <= 5 => 5, _ => null };
    }

    const int WholeDays = -1;

    // How many digits of a second the times and lengths of time of what is written have (WholeDays: whole days all of them),
    // each column by every cell of it; null where that is not known as it is written.
    int? Finest(Expr e, Scope s)
    {
        static int Of(long ticks) => ticks % TimeSpan.TicksPerDay == 0 ? WholeDays : 7 - Math.Abs(ticks % TimeSpan.TicksPerSecond).ToString("0000000", CultureInfo.InvariantCulture).Reverse().TakeWhile(c => c == '0').Count();
        // (A number in a unit of time, `wait : s`, is the length of time it says: `b - (a + wait)`. Finer than a tick: not known.)
        static int? OfValue(Value v) => v switch
        {
            DateValue => WholeDays, DateTimeValue at => Of(at.T.Ticks), SpanValue span => Of(span.S.Ticks),
            NumberValue { Unit: var u } n when Workbook.SecondsPer(u) is { } per && Math.Abs(n.N * per) < 1e11m && n.N * per * TimeSpan.TicksPerSecond is var ticks && ticks == Math.Floor(ticks) => Of((long)ticks),
            _ => null,
        };
        int? Among(IEnumerable<Expr> ways)
        {
            int finest = WholeDays;
            foreach (var way in ways)
            {
                if (Finest(way, s) is not { } digits) return null;
                finest = Math.Max(finest, digits);
            }
            return finest;
        }
        switch (e)
        {
            case DateLit: return WholeDays;
            case DateTimeLit at: return Of(at.Value.Ticks);
            case SpanLit span: return Of(span.Value.Ticks);
            // (So many days: `期限 - 1`.)
            case NumberLit n when n.Unit.IsNone && n.Value == Math.Floor(n.Value): return WholeDays;
            case MemberExpr m: return m.Names[^1] is "date" or "week" ? WholeDays : null;
            case PathExpr path when path.Segs[0] is NameSeg head:
            {
                var (of, column, rest) = ColumnOf(path, head, s);
                if (rest is [NameSeg { Name: "date" or "week" }]) return WholeDays;
                if (rest.Count > 0) return null;
                if (column == null) return wb.Values.FirstOrDefault(v => v.Name == head.Name) is { Name: not null } value ? OfValue(Written(wb, value.Value)) : null;
                if (_finest.TryGetValue((of!, column), out var known)) return known;
                // (Of a column with no value, as most times are written: to the millisecond.)
                int? finest = column.Type.Kind == TypeKind.Date ? WholeDays : 3;
                bool any = false;
                for (int row = 0; row < of!.RowCount && finest != null; row++)
                {
                    var v = Cell(of, row, column);
                    if (v is EmptyValue or ErrorValue) continue;
                    finest = OfValue(v) is { } digits ? any ? Math.Max(finest.Value, digits) : digits : null;
                    any = true;
                }
                return _finest[(of, column)] = finest;
            }
            case BinaryExpr { Op: "+" or "-" } b: return Finest(b.Left, s) is { } l && Finest(b.Right, s) is { } r ? Math.Max(l, r) : null;
            // (The last and the first of a column of times, `max(logs.at) - min(logs.at)`: how long a log goes on.)
            case CallExpr { IsAggregate: true, Name: "max" or "min", Arg: { } of, Args.Count: 0 }: return Finest(of, s);
            // (One of the times written, whichever: `(stop ?? at) - at`, `if(stop is empty, at, stop) - at`, the later of two
            // on the row, `max(at, stop) - at`. They were left as they are, and 7.2 s were 7.20000055 in Excel.)
            case BinaryExpr { Op: "??" } b: return Among([b.Left, b.Right]);
            case CallExpr { Name: "if" } c when c.Args.Count >= 3 && c.Args.Count % 2 == 1: return Among(Enumerable.Range(0, c.Args.Count / 2).Select(i => c.Args[2 * i + 1]).Append(c.Args[^1]));
            case CallExpr { IsAggregate: false, Name: "max" or "min", Args.Count: >= 2 } c: return Among(c.Args);
            // (A time cut to a step, `floor(at, 1min)`: so many steps from midnight, a time as fine as the step is written.)
            case CallExpr { IsAggregate: false, Name: "floor" or "ceil" or "round", Args: [var cut, var step] } when TimeOf(cut, s).Kind == Time.Moment && TimeOf(step, s).Kind == Time.Span:
                return Finest(cut, s) == null ? null : Finest(step, s);
            default: return null;
        }
    }

    readonly Dictionary<(TableData, Column), int?> _finest = [];

    // The column a path begins with, of the table of the formula, of the row that asks (`this.`), or of a table named
    // before it, and what of the path comes after it; no column of a value, a fit, or a name not known.
    (TableData? Of, Column? Column, List<PathSeg> After) ColumnOf(PathExpr path, NameSeg head, Scope s)
    {
        var rest = path.Segs.Skip(1).ToList();
        (TableData? Of, Column? Column, List<PathSeg> After) at;
        if (head.Name == Workbook.This)
            at = rest is [NameSeg asked, ..] && s.Outer?.Table is { } asking && asking.Find(asked.Name) is { } theirs ? (asking, theirs, rest.Skip(1).ToList()) : (null, null, rest);
        else if (s.Table?.Find(head.Name) is { } c) at = (s.Table, c, rest);
        else if (rest is [NameSeg named, ..] && wb.FindTable(head.Name) is { } table && table.Find(named.Name) is { } qualified) at = (table, qualified, rest.Skip(1).ToList());
        // (A row named by its key, `logs["a"].at`: the column of that table, whichever row of it.)
        else if (rest is [IndexSeg, NameSeg cell, ..] && wb.FindTable(head.Name) is { } keyed && keyed.Find(cell.Name) is { } ofRow) at = (keyed, ofRow, rest.Skip(2).ToList());
        else return (null, null, rest);
        // (From a cell that names a row of another table to a column of that row, `役割.単価`, as Reach goes.)
        while (at is { Column.Type: { Kind: TypeKind.Ref, Table: { } target }, After: [NameSeg next, ..] } && target.Find(next.Name) is { } to)
            at = (target, to, at.After.Skip(1).ToList());
        return at;
    }

    // The two sides of an operator, as Excel must have them for what Soro does of them (see Workbook.Operate).
    (string Left, string Right) Timed(BinaryExpr b, string l, string r, Scope s)
    {
        if (b.Op is not ("=" or "!=" or "<" or "<=" or ">" or ">=" or "+" or "-" or "*" or "/" or "^")) return (l, r);
        var (kl, kr) = (TimeOf(b.Left, s), TimeOf(b.Right, s));
        const decimal Day = 86400;
        if (kl.Kind == Time.Unknown || kr.Kind == Time.Unknown)
        {
            // (Not known, and seconds in it: a number in s anywhere; or, where it is multiplied or divided, a length of
            // time on one side and a unit on the other.)
            bool may = Mentions(b, s, Time.Counted)
                || b.Op is "*" or "/" or "^" && Mentions(b, s, Time.Span, Time.Moment) && (b.Op != "*" && Mentions(b, s, Time.United) || Mentions(b.Left, s, Time.Span, Time.Moment) && Mentions(b.Right, s, Time.Span, Time.Moment, Time.United) || Mentions(b.Left, s, Time.United));
            if (may) throw No("a number of seconds beside a length of time, in a formula whose parts are not all known as it is written, has no plain formula");
            return (l, r);
        }
        if (b.Op is not ("*" or "^"))
        {
            bool days = b.Op is "+" or "-";
            if ((kl.Kind == Time.Span || days && kl.Kind == Time.Moment) && kr.Kind == Time.Counted) return (l, Over(r, Day / kr.Per));
            if ((kr.Kind == Time.Span || days && kr.Kind == Time.Moment) && kl.Kind == Time.Counted) return (Over(l, Day / kl.Per), r);
            // (Two numbers of time in two units, compared, `ms = minutes`: both in the smaller of the two, as the book
            // holds each as the length of time it is. The one in the larger unit is multiplied, by a whole number.
            // DESIGN.md §11.485.)
            if (b.Op is not ("+" or "-" or "/") && kl.Kind == Time.Counted && kr.Kind == Time.Counted && kl.Per != kr.Per)
                return kl.Per > kr.Per ? (Times(l, kl.Per / kr.Per), r) : (l, Times(r, kr.Per / kl.Per));
            if (b.Op != "/") return (l, r);
        }
        bool United(Time k) => k is Time.United or Time.Counted;
        bool both = kl.Kind == Time.Span && kr.Kind == Time.Span;
        bool leftSeconds = kl.Kind == Time.Span && (b.Op == "^" || both && b.Op == "*" || United(kr.Kind));
        bool rightSeconds = kr.Kind == Time.Span && b.Op != "^" && (leftSeconds || United(kl.Kind) || b.Op == "/" && kl.Kind == Time.Plain);
        if (!leftSeconds && !rightSeconds) return (l, r);
        // (Both of time then, in seconds: as Soro has them.)
        bool pair = (leftSeconds || kl.Kind == Time.Counted) && (rightSeconds || kr.Kind == Time.Counted);
        return (leftSeconds ? Times(l, Day) : pair ? Times(l, kl.Per) : l, rightSeconds ? Times(r, Day) : pair ? Times(r, kr.Per) : r);
    }

    // What a column's type makes of its formula: a length of time under `: s` is its seconds, a number in s under `: timespan` the length it is.
    string Typed(Column c, string formula, Scope s)
    {
        bool counted = c.Type is { Kind: TypeKind.Unit, Unit: { } unit } && Workbook.SecondsPer(unit) != null;
        if (!counted && c.Type.Kind != TypeKind.TimeSpan || c.Decl?.Formula == null) return formula;
        var made = TimeOf(c.Decl.Formula.Root, s);
        if (made.Kind == Time.Unknown) throw No($"what the formula of '{c.Name}' comes to (a length of time, or a number of seconds) is not known as it is written, and its type makes the one of the other");
        if (counted && made.Kind == Time.Span) return Times($"({formula})", 86400 / Workbook.SecondsPer(c.Type.Unit!)!.Value);
        if (!counted && made.Kind == Time.Counted) return Over($"({formula})", 86400 / made.Per);
        return formula;
    }

    /// <summary>A check as one cell that is TRUE when it holds: for a check on a table, when no row fails it.</summary>
    public string ForCheck(TableData? t, Formula f) =>
        Made(t == null ? Start(f.Root, new Scope(null, false)) : $"SUMPRODUCT(--NOT({Start(f.Root, new Scope(t, true))}){(Filled(t) is { } filled ? "*" + filled : "")})=0");

    // An Excel table has a row at least: one the book has no rows of is written with an empty one, which is no row of it
    // (`count(残り) = 0` was FALSE in Excel, and the smallest of no rows 0). The rows with something in their key, then:
    // one typed there in Excel is counted. Null for a table that has rows (DESIGN.md §11.393).
    string? Filled(TableData t) => t.RowCount > 0 ? null : $"({Whole(t, (t.Keys.Count > 0 ? t.Keys[0] : t.Columns[0]).Name)}<>\"\")";

    // ---- pieces ----

    public static string Number(decimal n) => n.ToString("0.############################", CultureInfo.InvariantCulture);
    public static string Text(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";

    /// <summary>A column's name inside a structured reference: [ ] # ' are written with ' before them.</summary>
    public static string Name(string column) => column.Replace("'", "''").Replace("[", "'[").Replace("]", "']").Replace("#", "'#");

    // As a file holds them, not as Excel shows them: on the screen a cell of the same row is [@金額],
    // in the file it is 明細[[#This Row],[金額]], and Excel does not open a file that says it the short way.
    // (A column by the name its table has it by in the workbook: Excel does not tell t2 from T2, and one of them is named anew.)
    string Col(TableData t, string column) => columnName?.Invoke(t, column) ?? column;
    string Whole(TableData t, string column) => $"{tableName(t)}[{Name(Col(t, column))}]";

    // The unit of what a name stands for, as it is written: of a column, by a number it holds; of a value, by what it is;
    // of a number written, its own. Null: not known so.
    Unit? UnitOf(Expr e, Scope s)
    {
        switch (e)
        {
            case NumberLit n: return n.Unit;
            case PathExpr { Segs: [NameSeg { Name: Workbook.This }, NameSeg asked] }:
                return s.Outer?.Table is { } asking && asking.Find(asked.Name) is { } theirs ? Held(asking, theirs) : null;
            case PathExpr { Segs: [NameSeg head] }:
                if (s.Table?.Find(head.Name) is { } c) return Held(s.Table, c);
                return wb.Values.FirstOrDefault(v => v.Name == head.Name).Value is NumberValue value ? value.Unit : null;
            default: return null;
        }
    }

    // ---- a fit (DESIGN.md §11.188) ----

    // A part of a fit as Excel finds it: SLOPE, INTERCEPT, CORREL, RSQ, and LINEST for the errors and for a line through
    // the origin. Only of a fit Excel's functions are of: one line of a table of the workbook, its x and its y columns
    // of it, no weight. Of every row a point, the functions as they are. Of the rows a `where` keeps, of the line of one
    // value of a `by` column (`byDevice["A"]`, `byDevice[device]` on a row) and past rows whose x or y is empty, the
    // points are picked by IF, in a formula entered as an array: SLOPE, INTERCEPT, CORREL and RSQ leave out a pair one
    // of which is no number (held against Excel itself), LINEST does not, and the errors are STEYX over the spread of
    // x. Else the number is written. DESIGN.md §11.513.
    string FitPart(Fit fit, string part, Scope s, Expr? key = null)
    {
        if (fit.Wrong != null) throw No($"the fit '{fit.Name}' is not made, which Excel's functions do not find");
        if (fit.Weighted) throw No($"the fit '{fit.Name}' is of rows weighted, which Excel's functions do not find");
        if (wb.FindTable(fit.Source) is not { } t || t.Find(fit.Y) is not { } y || t.Find(fit.X) is not { } x)
            throw No($"the fit '{fit.Name}' is of formulas ({fit.Y}, {fit.X}), not of columns: give them columns (col NAME = …) and fit those");
        if (KindOf(t, y).Kind is Time.Span or Time.Moment || KindOf(t, x).Kind is Time.Span or Time.Moment) throw No($"the fit '{fit.Name}' is of times or lengths of time, which Excel holds as days");
        string ys = Whole(t, y.Name), xs = Whole(t, x.Name), origin = fit.Origin ? "FALSE" : "TRUE";

        // Which rows are its points, where not every row is one.
        var among = new List<string>();
        if (fit.By.Count > 0)
        {
            if (fit.By.Count > 1 || key == null) throw No($"the fit '{fit.Name}' is a line for each value of {(fit.By.Count > 1 ? "several columns" : "a column")}, which Excel's functions do not find");
            if (s.Array) throw No($"a line of the fit '{fit.Name}' asked for all rows at once");
            var by = t.Find(fit.By[0]) ?? throw No($"'{t.Name}' has no column '{fit.By[0]}'");
            among.Add(Same(Whole(t, by.Name), Expr(key, s), SideOf(t, by), SideOf(key, s), array: true));
        }
        else if (key != null) throw No($"the fit '{fit.Name}' is one line, and a value in brackets names none");
        if (fit.Where != null) among.Add($"({Truth(fit.Where.Root, new Scope(t, true, s))})");
        int kept = among.Count;
        if (Empties(t, x)) among.Add($"({xs}<>\"\")");
        if (Empties(t, y)) among.Add($"({ys}<>\"\")");
        if (among.Count > 0)
        {
            string points = string.Join("*", among), py = $"IF({points},{ys})", px = $"IF({points},{xs})";
            string Sum(string of) => $"SUM(IF({points},{of}))";
            return Entered(part switch
            {
                "slope" => fit.Origin ? $"({Sum($"{xs}*{ys}")}/{Sum($"{xs}*{xs}")})" : $"SLOPE({py},{px})",
                "intercept" => fit.Origin ? "0" : $"INTERCEPT({py},{px})",
                "r" => $"CORREL({py},{px})",
                "r2" => $"RSQ({py},{px})",
                "n" => $"SUMPRODUCT({points}*1)",
                // (The rows it would be of, less its points.)
                "skipped" => kept == among.Count ? "0" : $"({(kept == 0 ? $"ROWS({xs})" : $"SUMPRODUCT({string.Join("*", among.Take(kept))}*1)")}-SUMPRODUCT({points}*1))",
                // (The errors are of the rows left over: none, of two points and a line through both, where STEYX divides by nought.)
                "slopeError" when !fit.Origin => $"IFERROR(STEYX({py},{px})/SQRT(DEVSQ({px})),\"\")",
                "interceptError" when !fit.Origin => $"IFERROR(STEYX({py},{px})*SQRT(SUMSQ({px})/(COUNT({px})*DEVSQ({px}))),\"\")",
                // (Through the origin: what is left of y² about the line, over the rows left over and the sum of x².)
                "slopeError" => $"IFERROR(SQRT(({Sum($"{ys}*{ys}")}-{Sum($"{xs}*{ys}")}^2/{Sum($"{xs}*{xs}")})/(SUMPRODUCT({points}*1)-1)/{Sum($"{xs}*{xs}")}),\"\")",
                "interceptError" => "0",
                "xMin" => $"MIN({px})",
                "xMax" => $"MAX({px})",
                _ => throw No($"'{fit.Name}.{part}' has no Excel formula here"),
            });
        }

        var line = fit.Lines[0];
        // (The errors are of the rows left over: none, of two points and a line through both.)
        int free = line.N - (fit.Origin ? 1 : 2);
        return part switch
        {
            "slope" => fit.Origin ? $"INDEX(LINEST({ys},{xs},FALSE),1)" : $"SLOPE({ys},{xs})",
            "intercept" => fit.Origin ? "0" : $"INTERCEPT({ys},{xs})",
            "r" => $"CORREL({ys},{xs})",
            "r2" => $"RSQ({ys},{xs})",
            "n" => $"COUNT({xs})",
            "skipped" => "0",
            "slopeError" when free > 0 => $"INDEX(LINEST({ys},{xs},{origin},TRUE),2,1)",
            "interceptError" when free > 0 => fit.Origin ? "0" : $"INDEX(LINEST({ys},{xs},TRUE,TRUE),2,2)",
            "xMin" => $"MIN({xs})",
            "xMax" => $"MAX({xs})",
            _ => throw No($"'{fit.Name}.{part}' has no Excel formula here"),
        };
    }
    // The fit a call is of, `検量線.at(x)`, or one line of it, `byDevice[device].at(x)`: whether it is written so, and the value in the brackets.
    static (bool Whole, Expr? Key) LineOf(PathExpr p) => p.Segs switch
    {
        [NameSeg] => (true, null),
        [NameSeg, IndexSeg { Keys: [var key] }] => (true, key),
        _ => (false, null),
    };

    // A value of the book that is a row (a mark), and a time across from it.
    bool RowAgainstTime(Expr row, Expr time, Scope s) =>
        row is PathExpr { Segs: [NameSeg named] } && (s.Table?.Find(named.Name) == null) && wb.Values.FirstOrDefault(v => v.Name == named.Name).Value is RowValue
        && TimeOf(time, s).Kind == Time.Moment;

    string Ref(Scope s, Column c) => s.Array ? Whole(s.Table!, c.Name) : $"{tableName(s.Table!)}[[#This Row],[{Name(Col(s.Table!, c.Name))}]]";

    /// <summary>A value of the book as Excel writes it in a formula; a month is the text 2027-01, as its cells are.</summary>
    public string Literal(Value v) => v switch
    {
        NumberValue n => Number(n.N),
        TextValue t => Text(t.S),
        MonthValue m => Text($"{m.Year:0000}-{m.Month:00}"),
        DateValue d => $"DATE({d.D.Year},{d.D.Month},{d.D.Day})",
        DateTimeValue t => Moment(t.T),
        SpanValue span => Days(span.S),
        BoolValue b => b.B ? "TRUE" : "FALSE",
        RowValue r => wb.KeyOfRow(r) is var key && key is not RowValue ? Literal(key) : Text(wb.KeyText(r)),
        EmptyValue => "\"\"",
        _ => throw No("a failed cell cannot be written in a formula"),
    };

    // (The part of a second as it is written, over 86400 for Excel to divide, as a length of time is (Days): what was
    // finer than a millisecond, `10:00:00.1234567`, was left out, and what is calculated from the time was up to a
    // millisecond off the book's with nothing said.)
    static string Moment(DateTime t) =>
        $"(DATE({t.Year},{t.Month},{t.Day})+TIME({t.Hour},{t.Minute},{t.Second}){(t.Ticks % TimeSpan.TicksPerSecond == 0 ? "" : $"+({Number((decimal)(t.Ticks % TimeSpan.TicksPerSecond) / TimeSpan.TicksPerSecond)}/86400)")})";

    // A length of time is days in Excel (a part of a day, for less): what lies between two of its days and times.
    // (Its seconds over 86400, for Excel to divide: written as a number of days, 0.0118055555555555555555555556 for 17
    // minutes, Excel kept fifteen digits of it, cut off, and a sum of lengths of time that came to 17 minutes was not
    // equal to it, nor `<=` it. The division is the one a difference of two times is rounded with: see Rounded.)
    static string Days(TimeSpan span) => span.Ticks % TimeSpan.TicksPerDay == 0 ? Number(span.Ticks / TimeSpan.TicksPerDay)
        : $"({Number((decimal)span.Ticks / TimeSpan.TicksPerSecond)}/86400)";

    // (A formula is made by going into it, a step for each operator: `a + b + c + …` of 300 used up the stack and ended
    // the process that wrote the workbook, the language server or the MCP server among them. Written as values instead.)
    static void Deep()
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw No("the formula is too long to be written as one formula of Excel: calculate it in parts, as columns");
    }

    string Expr(Expr e, Scope s)
    {
        string text = ExprOf(e, s);
        // (What is calculated of how long until an end that is not there, `round((終了 - 開始) / 1h, 2)`, `abs(…)`, `-(…)`:
        // empty in the book, and #VALUE! of "" in Excel. DESIGN.md §11.459. A part of it too, `(終了 - 開始).seconds`: §11.463.)
        return !s.Array && e is UnaryExpr { Op: not "not" } or CallExpr { IsAggregate: false } or MemberExpr && NoRowCell(e, s) is { } none ? $"IF({none}=\"\",\"\",{text})" : text;
    }

    string ExprOf(Expr e, Scope s)
    {
        Deep();
        switch (e)
        {
            case NumberLit n: return Number(n.Value);
            case TextLit t: return Text(t.Value);
            case DateLit d: return $"DATE({d.Value.Year},{d.Value.Month},{d.Value.Day})";
            case DateTimeLit at: return Moment(at.Value);
            case SpanLit span: return Days(span.Value);
            case MonthLit m: return Text($"{m.Year:0000}-{m.Month:00}");
            case BoolLit b: return b.Value ? "TRUE" : "FALSE";
            case EmptyLit: return "\"\"";
            // (Over a whole column, `not 量 < 3` is `量 >= 3`: of an empty cell neither holds. But of an `all`, whose empty ones are not so.)
            case UnaryExpr { Op: "not", Operand: var denied } not: return s.Array && !not.OfAll && Denied(denied) is { } said ? Expr(said, s) : $"NOT({Truth(denied, s)})";
            case UnaryExpr u: return $"(-{Expr(u.Operand, s)})";

            // (終了 - 開始).minutes, max(時刻).date: what it comes to is a date, a time or a length of time (a row is
            // named by a column, not by a bracket).
            case MemberExpr m:
            {
                var text = Expr(m.Of, s);
                bool monthText = false;
                foreach (var name in m.Names)
                {
                    text = name switch
                    {
                        "days" => text, "hours" => $"({text}*24)", "minutes" => $"({text}*1440)", "seconds" => $"({text}*86400)", "milliseconds" => $"({text}*86400000)",
                        "year" when monthText => $"VALUE(LEFT({text},4))", "month" when monthText => $"VALUE(RIGHT({text},2))",
                        "yearMonth" => $"TEXT({text},\"yyyy-mm\")", "year" => $"YEAR({text})", "month" => $"MONTH({text})", "day" => $"DAY({text})",
                        // (The Monday of its week: WEEKDAY(…,3) counts from Monday, 0.)
                        "week" => $"(INT({text})-WEEKDAY({text},3))",
                        "weekday" => Weekday(text),
                        "date" => $"INT({text})", "hour" => $"HOUR({text})", "minute" => $"MINUTE({text})", "second" => $"SECOND({text})",
                        _ => throw No($"'.{name}' after a bracket is a part of a date or of a length of time"),
                    };
                    monthText = name == "yearMonth";
                }
                return text;
            }

            case BinaryExpr b:
            {
                // (Levels are compared by how grave they are, `重さ >= "Warn"`: Excel compares the letters. Written as values.)
                if (b.Op is "<" or "<=" or ">" or ">=" && (b.Left as TextLit ?? b.Right as TextLit) is { Value: var level } && Workbook.IsLevel(level))
                    throw No("levels are compared by how grave they are, where Excel compares their letters");
                // (A number at an end of what `has` looks for is one of its own, not inside a longer one or an id, which FIND does
                // not tell: only a text written here that neither begins nor ends with a digit is a formula. `starts` and `ends`
                // are LEFT and RIGHT, whatever they look for: DESIGN.md §11.299.)
                if (b.Op is "has" && !(b.Right is TextLit { Value: { Length: > 0 } sought } && !char.IsAsciiDigit(sought[0]) && !Workbook.EndsInNumber(sought)))
                    throw No($"`{b.Op}` finds a number as one of its own, not inside a longer one or an id, which a plain formula does not tell (a text written in the formula that neither begins nor ends with a digit is one)");
                // (A run of `or`, or of `and`, is one OR(…) or AND(…): `重さ in (…)` of 70 values was OR(OR(OR(…))) 69 deep,
                // and Excel takes 64 functions inside one another at most. 255 to one OR at most, as Excel takes.)
                if (b.Op is "has" or "ends") WholeRead(b.Left, s, $"`{b.Op}` reads all of a text");
                if (b.Op is "or" or "and" && !s.Array)
                {
                    var parts = new List<string>();
                    void Gather(Expr e)
                    {
                        if (e is BinaryExpr { Op: var op } inner && op == b.Op) { Gather(inner.Left); Gather(inner.Right); }
                        else parts.Add(Truth(e, s));
                    }
                    Gather(b);
                    string fn = b.Op == "or" ? "OR" : "AND";
                    while (parts.Count > 255) parts = [.. parts.Chunk(255).Select(c => c.Length == 1 ? c[0] : $"{fn}({string.Join(",", c)})")];
                    return $"{fn}({string.Join(",", parts)})";
                }
                // (An end of a pair held against a row, `後 = 最初の失敗`, is that row (DESIGN.md §11.340): Excel has the end's
                // time and the row's place, and `沈黙[後]=最初の失敗` was 0 of a silence the row ended. Written as values.)
                if (b.Op is "=" or "!=" && (RowAgainstTime(b.Left, b.Right, s) || RowAgainstTime(b.Right, b.Left, s)))
                    throw No("an end of a pair held against a row is that row, which a formula of Excel does not tell (it has the time of the one and where the other is written)");
                var (l, r) = b.Op is "and" or "or" ? (Truth(b.Left, s), Truth(b.Right, s)) : (Expr(b.Left, s), Expr(b.Right, s));
                var (left, right) = b.Op is "=" or "!=" or "<" or "<=" or ">" or ">=" ? (SideOf(b.Left, s), SideOf(b.Right, s)) : (null, null);
                // (An empty cell is neither less nor more than anything: over a whole column its row is left out, and on
                // one row the book says what is wrong.)
                string there = !s.Array || b.Op is "=" or "!=" ? "" : (left is { Empty: true } ? $"*({l}<>\"\")" : "") + (right is { Empty: true } ? $"*({r}<>\"\")" : "");
                // (`hr != 0` of a code is the number it writes, as beside `0x0`; Excel holds a text never equal to a number.)
                if (left is { Texts: true } && Workbook.Nought(b.Right) || right is { Texts: true } && Workbook.Nought(b.Left))
                    throw No("a code in hex is compared as the number it writes, which a plain formula does not read");
                var (cellLeft, cellRight) = (l, r);
                (l, r) = Timed(b, l, r, s);
                // (Days of the week in the order of the week, `時刻.weekday >= "Sat"`: Excel compares their letters, and Mon came
                // after Fri. Each by where it stands in the week. Found by Excel itself, DESIGN.md §11.297.)
                if (b.Op is "<" or "<=" or ">" or ">=" && (IsWeekday(b.Left) || IsWeekday(b.Right)))
                {
                    string week = $"{{{string.Join(",", Workbook.Weekdays.Select(d => $"\"{d}\""))}}}";
                    string Placed(string day) => there.Length > 0 ? $"IFERROR(MATCH({day},{week},0),0)" : $"MATCH({day},{week},0)";
                    (l, r) = (Placed(l), Placed(r));
                }
                else if (b.Op is "<" or "<=" or ">" or ">=" && (left is { Texts: true } || right is { Texts: true }))
                    throw No("texts are compared in the order of their letters, where Excel puts them in an order of its own");
                return b.Op switch
                {
                    "??" when s.Array => throw No("`??` over a whole column at once has no plain formula"),
                    "??" => $"IF({l}=\"\",{r},{l})",
                    // Over whole columns AND and OR would take everything at once: there, true is 1 and they are a product and a sum.
                    "and" => s.Array ? $"(({l})*({r})>0)" : $"AND({l},{r})",
                    "or" => s.Array ? $"(({l})+({r})>0)" : $"OR({l},{r})",
                    "=" or "!=" => Same(l, r, left, right, s.Array, b.Op == "!=", (cellLeft, cellRight)),
                    "<" or "<=" or ">" or ">=" when there.Length > 0 => $"(({l}{b.Op}{r}){there})",
                    // (The text anywhere in it, large and small letters alike. Not SEARCH: there * ? ~ are wildcards, and
                    // `has "*"` would hold of every text.)
                    "has" => $"ISNUMBER(FIND(UPPER({r}),UPPER({l})))",
                    "has word" => throw No("`has word` has no plain formula: write `has`"),
                    "starts" => $"(LEFT({l},LEN({r}))={r})",
                    "ends" => $"(RIGHT({l},LEN({r}))={r})",
                    // (The end of a row of a pair that nothing ended is no row, and how long until it, `終了 - 開始`, is
                    // empty in the book, not a mistake: Excel took the empty cell for 0 and wrote -46,388 days, with no
                    // note of it. Found by Excel itself, DESIGN.md §11.459.)
                    // (Two times apart, rounded to what they are written to: see Rounded.)
                    "-" when Rounded(b, s) is { } digits && $"(ROUND(({l}-{r})*86400,{digits})/86400)" is var apart => !s.Array && NoRowCell(b, s) is { } none ? $"IF({none}=\"\",\"\",{apart})" : apart,
                    "-" or "/" when !s.Array && NoRowCell(b, s) is { } none => $"IF({none}=\"\",\"\",({l}{b.Op}{r}))",
                    // (And what is calculated of such a difference, `(終了 - 開始) * 2`: "" times 2 is #VALUE! there.)
                    // (A sum with it too, `(終了 - 開始) + 1min`, which the book leaves empty as it does the product.)
                    "*" or "+" when !s.Array && NoRowCell(b, s) is { } none => $"IF({none}=\"\",\"\",({l}{b.Op}{r}))",
                    _ => $"({l}{b.Op}{r})",
                };
            }

            case CallExpr c when c.IsAggregate:
                return Aggregate(c, s);

            // 検量線.at(濃度), 検量線.xAt(吸光度): the line at an x, the x of a y.
            case CallExpr { Name: ".at" or ".xAt", Args: [PathExpr { Segs: [NameSeg named, ..] } line, var given] } c when wb.Fits.FirstOrDefault(f => f.Name == named.Name) is { } fit && LineOf(line) is var (whole, key) && whole:
            {
                string slope = FitPart(fit, "slope", s, key), intercept = FitPart(fit, "intercept", s, key), number = Expr(given, s);
                // (A length of time is given as its seconds, as the book takes it: in Excel it is days.)
                var kind = TimeOf(given, s).Kind;
                if (kind == Time.Span) number = $"({number}*86400)";
                else if (kind is not (Time.Plain or Time.United or Time.Counted)) throw No("what is given the fit is not known to be a number");
                return c.Name == ".at" ? $"({slope}*{number}+{intercept})" : $"(({number}-{intercept})/{slope})";
            }

            case CallExpr { Name: ".inRange", Args: [PathExpr { Segs: [NameSeg named, ..] } line, var x] } when wb.Fits.FirstOrDefault(f => f.Name == named.Name) is { } fit && LineOf(line) is var (whole, key) && whole:
            {
                string low = FitPart(fit, "xMin", s, key), high = FitPart(fit, "xMax", s, key), number = Expr(x, s);
                if (fit.Origin) (low, high) = ($"MIN(0,{low})", $"MAX(0,{high})");
                if (TimeOf(x, s).Kind is not (Time.Plain or Time.United or Time.Counted)) throw No("what is given the fit is not known to be a number");
                return $"AND({number}>={low},{number}<={high})";
            }
            // `avg(一, 二, 三)` of the row: Excel's own, which leave out what is empty, as the book does. Of the cells of the
            // row only (a formula among them would make "" of an empty cell, which is no number to Excel).
            case CallExpr { IsAggregate: false, Args.Count: >= 2 } row when ExprParser.AcrossTheRow.Contains(row.Name):
            {
                if (row.Args.Any(a => a is not PathExpr { Segs: [NameSeg] })) throw No($"{row.Name}(A, B, …) of formulas: write each as a column, and {row.Name} of the columns");
                var kinds = row.Args.Select(a => TimeOf(a, s).Kind).Distinct().ToList();
                if (kinds.Count > 1 && kinds.Contains(Time.Span)) throw No("lengths of time beside numbers of seconds, which Excel holds as days and as numbers");
                // (Numbers in two units of time, `min(ms, minutes)`: the book puts them in one order by their seconds,
                // Excel by the numbers written. DESIGN.md §11.486.)
                if (row.Args.Select(a => TimeOf(a, s)).Where(k => k.Kind == Time.Counted).Distinct().Count() > 1) throw No("numbers in two units of time, which the book holds against one another by their seconds, and Excel as the numbers written");
                // (The least and the most of texts, the first and the last in their order: MIN and MAX take numbers alone,
                // and the cell was empty in Excel. DESIGN.md §11.511.)
                if (row.Name is "min" or "max" && row.Args.Any(a => SideOf(a, s) is { Texts: true }))
                    throw No($"{row.Name}(A, B, …) of texts: the {(row.Name == "min" ? "least" : "most")} of them is the {(row.Name == "min" ? "first" : "last")} in their order, and Excel's MIN and MAX take numbers alone");
                // (By the names they always had, STDEV not STDEV.S, as the aggregates are: the newer ones need a mark in the file.)
                string fn = row.Name switch { "avg" => "AVERAGE", "countNumbers" => "COUNT", _ => row.Name.ToUpperInvariant() };
                string all = string.Join(",", row.Args.Select(a => Expr(a, s)));
                // (Nothing there: the book's is empty, Excel's an error or 0.)
                return row.Name == "countNumbers" ? $"{fn}({all})" : row.Name is "stdev" or "var" ? $"IF(COUNT({all})<2,\"\",{fn}({all}))" : $"IF(COUNT({all})=0,\"\",{fn}({all}))";
            }
            // `長さ in m`: so many times the number, by what its unit is.
            case CallExpr { Name: "in", Args: [var of, TextLit to] }:
            {
                // (`in %`: the same number, a percentage only in how it is shown.)
                if (to.Value == "%") return Expr(of, s);
                Unit.TryParse(to.Value, out var target);
                var (kind, per) = TimeOf(of, s);
                string number = Expr(of, s);
                Unit from = kind == Time.Span ? Unit.Of("s") : UnitOf(of, s) ?? throw No($"what is turned into {to.Value} is not known to be of a unit as it is written");
                if (kind == Time.Span) number = $"({number}*86400)";
                if (wb.Factor(from, target) is not { } factor) throw No($"it is not known to be of the kind of {to.Value}");
                return factor == 1 ? number : $"({number}*{Number(factor)})";
            }
            // `floor(時刻, 5min)`: a time and a length are days in Excel; cut in seconds, rounded first so that 10:05:00, which
            // is no exact fraction of a day, is not cut to 10:00:00. A number by its multiples, rounded so too (0.3 by 0.1).
            // (`ceil` the same, up: -INT(-x); `round(x, 100円)` to the nearest, halves away from zero as ROUND has them.
            // A plain number after `round` is its digits, below. DESIGN.md §11.246.)
            case CallExpr { Name: "floor" or "ceil" or "round", Args: [var cut, var step] } stepped
                when stepped.Name != "round" || TimeOf(step, s).Kind == Time.Span || UnitOf(step, s) is { IsNone: false, IsAny: false }:
            {
                var (kind, _) = TimeOf(cut, s);
                string value = Expr(cut, s), by = Expr(step, s);
                // (Rounded first, so that 10:05:00, which is no exact fraction of a day, is not cut to 10:00:00.)
                string To(string q, int digits) => stepped.Name switch { "floor" => $"INT(ROUND({q},{digits}))", "ceil" => $"-INT(-ROUND({q},{digits}))", _ => $"ROUND(ROUND({q},{digits}),0)" };
                if (kind is Time.Moment or Time.Span)
                {
                    if (TimeOf(step, s).Kind != Time.Span) throw No("the step is not known to be a length of time as it is written");
                    string seconds = $"(({by})*86400)";
                    return kind == Time.Moment
                        ? $"(INT({value})+{To($"MOD({value},1)*86400/{seconds}", 6)}*{seconds}/86400)"
                        : $"({To($"({value})*86400/{seconds}", 6)}*{seconds}/86400)";
                }
                if (UnitOf(step, s) is { IsNone: false } stepUnit && !stepUnit.Equals(UnitOf(cut, s))) throw No("the step is in another unit than the number");
                return $"({To($"({value})/({by})", 9)}*({by}))";
            }
            // (Said before what it is said of is read: of the row asking, that was "the name is not known".)
            case CallExpr { IsAggregate: false, Name: ExprParser.RowsFrom } inRows:
                throw No($"so many rows `{inRows.Side}` a row have no Excel formula here");
            case CallExpr { IsAggregate: false, Name: "after" or "before" or "during" or "around" or "at" } inTime:
                throw No($"the rows `{inTime.Name}` a row or a time, told by their times, have no Excel formula here");
            // Working days (DESIGN.md §11.247): WORKDAY and NETWORKDAYS with the dates of the table of `holidays`, of a
            // weekend other than Saturday and Sunday their .INTL, which says the days off Monday first.
            case CallExpr { Name: "workday" or "workdays" or "isWorkday" } work:
            {
                var args = work.Args.Select(a => Expr(a, s)).ToList();
                if (args.Count != (work.Name == "isWorkday" ? 1 : 2)) throw No($"'{work.Name}' takes {(work.Name == "isWorkday" ? "one date" : "two")}");
                string holidays = "";
                if (wb.Decl.Holidays is { } name)
                {
                    var table = wb.FindTable(name) ?? throw No($"the table '{name}' of `holidays` is not there");
                    var dates = wb.HolidayDates(table) ?? throw No($"'{name}' of `holidays` has no column of dates");
                    if (dates.Type?.Kind != TypeKind.Date) throw No($"the days off of '{name}' are not typed `: date`");
                    holidays = "," + Whole(table, dates.Name);
                }
                string weekend = wb.Decl.Weekend ?? "Sat, Sun";
                string? mask = weekend == "Sat, Sun" ? null
                    : "\"" + string.Concat(Workbook.Weekdays.Select(d => weekend != "none" && weekend.Split(", ").Contains(d) ? '1' : '0')) + "\"";
                string Days(string a, string b) => mask == null ? $"NETWORKDAYS({a},{b}{holidays})" : $"_xlfn.NETWORKDAYS.INTL({a},{b},{mask}{holidays})";
                return work.Name switch
                {
                    "workday" => mask == null ? $"WORKDAY({args[0]},{args[1]}{holidays})" : $"_xlfn.WORKDAY.INTL({args[0]},{args[1]},{mask}{holidays})",
                    "workdays" => Days(args[0], args[1]),
                    _ => $"({Days(args[0], args[0])}=1)",
                };
            }
            // (What is left of a number made from times, `mod((終了 - 開始) / 1min, 7)`: Excel has a time as a fraction of
            // a day, two hours over a minute as 120.0000000035, and what is left over a whole multiple of 7 was
            // 1.0000000035, or nearly 7 where the book has 0. Written as values. Found by Excel itself, DESIGN.md §11.459.)
            case CallExpr { IsAggregate: false, Name: "mod", Args: [var of, _] } when Mentions(of, s, Time.Span, Time.Moment):
                throw No("what is left of a number made from times is not told exactly by Excel, which holds a time as a fraction of a day");
            // (`個数 = 0x10` of a column of numbers, read as of hex(個数): the number it is.)
            case CallExpr { Name: "hex", Args: [var of] } when SideOf(of, s) is { Texts: false }:
                return Expr(of, s);
            case CallExpr { Name: ".xAtError" }:
                throw No("the error of an x read off a fit has no plain formula of Excel's");

            case CallExpr c:
            {
                if (c.Name is "len" or "right" && c.Args.Count >= 1) WholeRead(c.Args[0], s, $"{c.Name}(…) reads all of a text");
                // (`left` and `mid` too, where they may go past what a row keeps: Workbook.PastTheCut.)
                else if (c is { Name: "left", Args: [var cell, var count] } && count is not NumberLit { Value: <= PatternRows.MostCarried }
                    || c is { Name: "mid", Args: [var from, var first, var many] } && !(first is NumberLit { Value: var a } && many is NumberLit { Value: var n } && a - 1 + n <= PatternRows.MostCarried))
                    WholeRead(c.Args[0], s, $"{c.Name}(…) may read further into a text than a row keeps of it");
                if (c.Name == "if" && c.Args.Count >= 3 && c.Args.Count % 2 == 1) OneKindOfTime(Enumerable.Range(0, c.Args.Count / 2).Select(i => c.Args[2 * i + 1]).Append(c.Args[^1]), s);
                var args = c.Args.Select(a => Expr(a, s)).ToList();
                return (c.Name, args.Count) switch
                {
                    // (More ways: IFs one in another, as every Excel has them.)
                    ("if", >= 3) when args.Count % 2 == 1 => Enumerable.Range(0, args.Count / 2).Reverse().Aggregate(args[^1], (rest, i) => $"IF({args[2 * i]},{args[2 * i + 1]},{rest})"),
                    ("abs", 1) => $"ABS({args[0]})",
                    ("mod", 2) => $"MOD({args[0]},{args[1]})",
                    ("sqrt", 1) => $"SQRT({args[0]})", ("pi", 0) => "PI()",
                    ("exp", 1) => $"EXP({args[0]})", ("ln", 1) => $"LN({args[0]})", ("log10", 1) => $"LOG10({args[0]})",
                    ("round", 1) => $"ROUND({args[0]},0)",
                    ("floor", 1) => $"INT({args[0]})",
                    ("ceil", 1) => $"-INT(-({args[0]}))",
                    ("round", 2) => $"ROUND({args[0]},{args[1]})",
                ("len", 1) => $"LEN({args[0]})", ("trim", 1) => $"TRIM({args[0]})",
                ("lower", 1) => $"LOWER({args[0]})", ("upper", 1) => $"UPPER({args[0]})",
                ("left", 2) => $"LEFT({args[0]},{args[1]})", ("right", 2) => $"RIGHT({args[0]},{args[1]})",
                ("mid", 3) => $"MID({args[0]},{args[1]},{args[2]})", ("replace", 3) => $"SUBSTITUTE({args[0]},{args[1]},{args[2]})",
                ("number", 1) => $"VALUE({args[0]})",
                // (A level: the spelling looked up among them all, as level() does (= is large and small letters alike, and
                // knows no wildcards); another text as it is, trimmed. The text is written twice, not once for each spelling:
                // a formula of its own in it stays well under Excel's length.)
                ("level", 1) when s.Array => throw No("level() over a whole column at once has no plain formula"),
                ("level", 1) => $"IFERROR(LOOKUP(2,1/(TRIM({args[0]})={{{string.Join(",", Workbook.LogLevels.SelectMany(l => l.Spellings).Select(w => $"\"{w}\""))}}}),"
                    + $"{{{string.Join(",", Workbook.LogLevels.SelectMany(l => l.Spellings.Select(_ => $"\"{l.Level}\"")))}}}),TRIM({args[0]}))",
                // (The first line and the rest, as cut at the first line break: a cell of Excel keeps them as CHAR(10).)
                ("firstLine", 1) => $"TRIM(IFERROR(LEFT({args[0]},FIND(CHAR(10),{args[0]})-1),{args[0]}))",
                ("body", 1) => $"IFERROR(MID({args[0]},FIND(CHAR(10),{args[0]})+1,LEN({args[0]})),\"\")",
                    _ => throw No($"the function '{c.Name}' has no Excel formula here"),
                };
            }

            case PathExpr p:
                return Path(p, s);

            default:
                throw No("this expression has no Excel formula");
        }
    }

    // ---- what Excel takes for the same, and the book does not (DESIGN.md §11.381) ----

    // Whether one is the other: `=`, but EXACT where it would take two texts of theirs for one (a and A), and with the
    // empty cells told where it would take one for 0. (`cells`: the two before their units were made the same. Over whole
    // columns, `array`, AND and OR are a product and a sum: see Expr.)
    static string Same(string l, string r, ExcelSide? left, ExcelSide? right, bool array, bool not = false, (string Left, string Right)? cells = null)
    {
        if (ExcelSide.Mistaken(left, right)) return not ? $"NOT(EXACT({l},{r}))" : $"EXACT({l},{r})";
        string same = $"{l}{(not ? "<>" : "=")}{r}";
        if (!ExcelSide.EmptyForNought(left, right)) return $"({same})";
        var (cl, cr) = cells ?? (l, r);
        string told = left is null or { Empty: true } && right is null or { Empty: true } ? $"({cl}=\"\"){(not ? "<>" : "=")}({cr}=\"\")"
            : $"{(left is { Empty: true } ? cl : cr)}{(not ? "=" : "<>")}\"\"";
        return not ? array ? $"((({told})+({same}))>0)" : $"OR({told},{same})" : array ? $"(({told})*({same}))" : $"AND({told},{same})";
    }

    // What says that a comparison does not hold, where an empty cell makes neither it nor its opposite hold; null of what
    // is true or false alone.
    static Expr? Denied(Expr e) => e switch
    {
        UnaryExpr { Op: "not" } u => u.Operand,
        BinaryExpr { Op: "<" } b => b with { Op = ">=" },
        BinaryExpr { Op: "<=" } b => b with { Op = ">" },
        BinaryExpr { Op: ">" } b => b with { Op = "<=" },
        BinaryExpr { Op: ">=" } b => b with { Op = "<" },
        BinaryExpr { Op: "and" or "or" } b => b with
        {
            Op = b.Op == "and" ? "or" : "and",
            Left = new UnaryExpr("not", b.Left, b.Left.Start, b.Left.End), Right = new UnaryExpr("not", b.Right, b.Right.Start, b.Right.End),
        },
        _ => null,
    };

    // A condition. (A cell of a whole column that is empty may be a "", which is no condition to Excel.)
    string Truth(Expr e, Scope s) => Expr(e, s) is var text && s.Array && e is PathExpr && SideOf(e, s) is { Empty: true } ? $"({text}=TRUE)" : text;

    // Where in a table's one key column a value is. (MATCH takes a for A as `=` does, and reads wildcards in what it looks for.)
    string Place(string wanted, ExcelSide? texts, TableData table, Scope s)
    {
        var (keys, held) = (Whole(table, table.Keys[0].Name), SideOf(table, table.Keys[0]));
        if (!held.Texts || !ExcelSide.Mistaken(texts, held) && texts is { Wild: false }) return $"MATCH({wanted},{keys},0)";
        if (s.Array) throw No($"a row of '{table.Name}' for each row at once, by a key Excel does not tell from another (capitals, or * ? ~ in it)");
        return $"MATCH(TRUE,INDEX(EXACT({keys},{wanted}),0),0)";
    }

    // The cell of a column at a place; over a whole column at once, those at each of its places. (INDEX given many places
    // gives the cell at the first alone, and `count(t where 品.単価 > 15)` was of one price for every row: N(IF(1,…))
    // has it take them all, in a formula entered as an array's.)
    string Picked(TableData table, string column, string place, Scope s) =>
        s.Array ? Entered($"INDEX({Whole(table, column)},N(IF(1,{place})))") : $"INDEX({Whole(table, column)},{place})";

    // The rows of a table whose column holds what the row asking does.
    string Matched(TableData source, string name, Scope s)
    {
        var here = new PathExpr([new NameSeg(name)], 0, 0);
        return Same(Whole(source, name), Path(here, s), SideOf(source, source.Find(name)!), SideOf(here, s), array: true);
    }

    readonly Dictionary<(TableData, Column), ExcelSide> _sides = [];

    // What the cells of a column hold, as they are written in the workbook (a row by its key).
    ExcelSide SideOf(TableData t, Column c)
    {
        if (_sides.TryGetValue((t, c), out var known)) return known;
        var made = new ExcelSide();
        for (int r = 0; r < t.RowCount; r++)
            made.Add(Cell(t, r, c), wb);
        return _sides[(t, c)] = made;
    }

    readonly Dictionary<(TableData, Column), bool> _cut = [];

    // What searches a text or reads it to its end (`has`, `ends`, `len`, `right`), of a column a cell of which holds the
    // beginning of a longer text: the 500 characters a row of a log keeps of the lines under it, and its mark. The book
    // reads such a cell whole, from its file (Workbook.Whole), and the workbook holds it as it is kept: LEN of it was 547
    // where the book has 953, and a text past the cut was not found, with no note. Written as values. (A text made of
    // such a cell, `lower(内容) has "x"`, or a column of one, `col 小 = lower(内容)`, is of what is kept in the book too:
    // told by the cell being the one its file is read for, not by the mark, which such a text holds as well.) Found by
    // Excel itself, DESIGN.md §11.466.
    void WholeRead(Expr text, Scope s, string by)
    {
        if (text is not PathExpr { Segs: [NameSeg head, ..] } path || ColumnOf(path, head, s) is not { Of: { } of, Column: { } column, After.Count: 0 }) return;
        if (!_cut.TryGetValue((of, column), out bool cut))
        {
            for (int r = 0; r < of.RowCount && !cut; r++) cut = Cell(of, r, column) is TextValue { S: var held } && Workbook.ReadWhole(held);
            _cut[(of, column)] = cut;
        }
        if (cut) throw No($"{by}, and some cells of '{of.Name}.{column.Name}' hold the beginning of a longer one (what a row keeps of the lines under it): the book reads those whole, from their file, which a formula over the cell does not");
    }

    readonly Dictionary<(TableData, Column), bool> _empties = [];

    // Whether a cell of a column is empty.
    bool Empties(TableData t, Column c)
    {
        if (!_empties.ContainsKey((t, c))) EmptiesAll(t, [c]);
        return _empties[(t, c)];
    }

    /// <summary>Which of the columns have an empty cell, found row by row, each row's cells together (as HoldsAll does, and why).</summary>
    public void EmptiesAll(TableData t, IEnumerable<Column> columns)
    {
        var open = columns.Distinct().Where(c => !_empties.ContainsKey((t, c))).ToList();
        for (int r = 0; r < t.RowCount && open.Count > 0; r++)
            for (int i = open.Count - 1; i >= 0; i--)
                if (wb.GetCell(t, r, open[i]) is EmptyValue) { _empties[(t, open[i])] = true; open.RemoveAt(i); }
        foreach (var c in open) _empties[(t, c)] = false;
    }

    ExcelSide SideOf(Value v) => new ExcelSide().Add(Written(wb, v), wb);

    // What an expression may come to. Null: not known as it is written, nor that it is text.
    ExcelSide? SideOf(Expr e, Scope s)
    {
        Deep();
        if (IsWeekday(e))
            return ExcelSide.Of(Workbook.Weekdays) is var days && e is PathExpr day && Reach(day, s).PartOfEmpty ? ExcelSide.Either(days, ExcelSide.PartOfEmpty) : days;
        switch (e)
        {
            case TextLit t: return ExcelSide.Of(t.Value);
            case NumberLit n: return SideOf(new NumberValue(n.Value, n.Unit));
            case SpanLit span: return SideOf(new SpanValue(span.Value));
            case BoolLit b: return SideOf(BoolValue.Of(b.Value));
            // (`empty` is written "", which is no 0.)
            case DateLit or DateTimeLit or MonthLit or EmptyLit: return new ExcelSide();
            case PathExpr p:
                var reached = Reach(p, s);
                if (reached is { Column: { } column, Of: { } of }) return SideOf(of, column);
                if (reached.PartOfEmpty) return ExcelSide.PartOfEmpty;
                return p.Segs is [NameSeg only] && wb.Values.FirstOrDefault(v => v.Name == only.Name).Value is { } value ? SideOf(value) : null;
            case BinaryExpr { Op: "??" or "+" } b:
                var either = ExcelSide.Either(SideOf(b.Left, s), SideOf(b.Right, s));
                return b.Op == "+" && either is { Texts: true } ? ExcelSide.Any : either;
            case CallExpr { IsAggregate: false, Name: "if", Args: { Count: >= 3 } args } when args.Count % 2 == 1:
                return Enumerable.Range(0, args.Count / 2).Select(i => SideOf(args[2 * i + 1], s)).Append(SideOf(args[^1], s)).Aggregate(ExcelSide.Either);
            case CallExpr { Name: "hex", Args: [var written] }: return SideOf(written, s);
            case CallExpr { IsAggregate: false, Name: "left" or "right" or "mid" or "lower" or "upper" or "trim" or "replace" or "level" or "firstLine" or "body" }:
                return ExcelSide.Any;
            default: return null;
        }
    }

    string Path(PathExpr p, Scope s) => Reach(p, s).Text;

    // The cell that, empty, is a row that is not there (the end of a row of a pair nothing ended), of what the book
    // then leaves empty: that end itself, and a difference or a ratio of it (Workbook.EndOfNone). Null: none such.
    string? NoRowCell(Expr e, Scope s)
    {
        if (e is BinaryExpr { Op: "-" or "/" } b) return Gone(b.Left, s, true) ?? Gone(b.Right, s, true);
        // (Of such a difference, not of the end itself: `終了 * 2` and `abs(終了)` are mistakes in the book.)
        if (e is BinaryExpr { Op: "*" or "+" } times) return Gone(times.Left, s, false) ?? Gone(times.Right, s, false);
        if (e is MemberExpr part) return Gone(part.Of, s, false);
        if (e is UnaryExpr { Op: not "not" } minus) return Gone(minus.Operand, s, false);
        if (e is CallExpr { IsAggregate: false, Name: "abs" or "round" or "floor" or "ceil" or "mod" or "sqrt" or "exp" or "ln" or "log10", Args: [var first, ..] }) return Gone(first, s, false);
        return null;
    }

    // The cell of what is calculated with that, empty, leaves the calculation empty in the book: a formula that is so
    // itself; a column some cell of which holds what was calculated of a row that is not there (`col took = ended - began`,
    // read by `took / 1min`: the cell keeps what it is empty of, DESIGN.md §11.464), a part of it too (`took.seconds`);
    // and, beside `-` and `/` (noRow), a column that is empty of such a row itself: the end of a pair, `col 前 = prev(時刻)`.
    string? Gone(Expr e, Scope s, bool noRow)
    {
        if (e is not PathExpr p) return NoRowCell(e, s);
        if (p.Segs is not [NameSeg name, ..]) return null;
        var head = p;
        if (p.Segs.Count > 1)
        {
            // (A part of a column of the row itself, `took.seconds`: empty where the column is.)
            if (s.Table?.Find(name.Name) is not { Type.Kind: not TypeKind.Ref }) return null;
            for (int i = 1; i < p.Segs.Count; i++)
                if (p.Segs[i] is not NameSeg { Name: var said } || !(said is "days" or "hours" or "minutes" or "seconds" or "milliseconds" || Workbook.DateParts.Contains(said))) return null;
            head = new PathExpr([name], p.Start, p.End);
        }
        if (Reach(head, s) is not { Column: { } column, Of: { } of, Text: var cell }) return null;
        var from = column;
        while (from is { LinkedTo: { } to }) from = to;
        if (noRow && from.Decl is { OfNoRow: true }) return cell;
        var (none, step) = NotThere(of, column);
        return step || noRow && none ? cell : null;
    }

    readonly Dictionary<(TableData, Column), (bool NoRow, bool NoStep)> _notThere = [];

    // Whether some cell of a column is empty of a row that is not there, and of what is calculated of one. (A cell of a
    // file is neither: only what a formula left so.)
    (bool NoRow, bool NoStep) NotThere(TableData t, Column c)
    {
        if (_notThere.TryGetValue((t, c), out var known)) return known;
        bool none = false, step = false;
        var from = c;
        while (from is { LinkedTo: { } to }) from = to;
        if (from.Kind != ColumnKind.Data)
            for (int r = 0; r < t.RowCount && !(none && step); r++)
                if (wb.GetCell(t, r, c) is EmptyValue e && !ReferenceEquals(e, EmptyValue.Instance))
                {
                    if (e == EmptyValue.NoStep) step = true; else none = true;
                }
        return _notThere[(t, c)] = (none, step);
    }

    // What a path is in a formula; and the column it ends on, when it ends on one.
    (string Text, TableData? Of, Column? Column, bool PartOfEmpty) Reach(PathExpr p, Scope s)
    {
        TableData? of = null;

        var head = ((NameSeg)p.Segs[0]).Name;
        int next = 1;
        string text;
        Column? column = null;

        // (A part of an empty cell is empty: Excel takes it for the day 0, whose month is 1.)
        bool partOfEmpty = false;
        string Part(string cell, string part)
        {
            if (!partOfEmpty && (column == null || of == null || !Empties(of, column))) return part;
            partOfEmpty = true;
            return $"IF({cell}=\"\",\"\",{part})" is var told && s.Array ? Entered(told) : told;
        }

        // A column of the row the formula stands on; of the row that asks, `this.列` (as Workbook.EvalPath reads them).
        Scope? found = null;
        if (head == Workbook.This)
        {
            if (p.Segs is [_, NameSeg { Name: Workbook.This }, ..]) throw No($"a row two out (`{Workbook.This}.{Workbook.This}`) has no Excel formula here");
            if (p.Segs is not [_, NameSeg asked, ..] || s.Outer?.Table is not { } asking) throw No($"`{Workbook.This}` names no row here");
            (found, column, next) = (s.Outer, asking.Find(asked.Name) ?? throw No($"'{asking.Name}' has no column '{asked.Name}'"), 2);
        }
        else if (s.Table?.Find(head) is { } own) (found, column) = (s, own);

        // A column that came by a `join`, read with the name its table was joined under (顧客.名前): a column of the row all the same.
        if (found == null && p.Segs is [_, NameSeg joinedName, ..])
        {
            bool within = false;
            if (wb.FindTable(head) is { } whole)
                for (var scope = s; scope != null && !within; scope = scope.Outer) within = scope.Table == whole;
            // (Of the row itself: a row further out is `this`, as Workbook.EvalPath reads it.)
            if (!within && s.Table?.Columns.FirstOrDefault(x => x.Alias == head && x.OfName == joinedName.Name) is { } c) (found, column, next) = (s, c, 2);
        }

        if (found != null)
        {
            text = Ref(found, column!);
            of = found.Table;
        }
        else if (wb.Decl.Values.Any(v => v.Name == head))
        {
            text = valueName(head);
        }
        else if (wb.FindTable(head) is { } table)
        {
            if (p.Segs is [_, IndexSeg index, NameSeg cell, ..])
            {
                if (index.Keys.Count != table.Keys.Count || table.Keys.Count == 0) throw No($"'{head}[…]' does not name one row of '{head}'");
                var keys = index.Keys.Select(k => Expr(k, s)).ToList();
                var match = keys.Count == 1
                    ? Place(keys[0], SideOf(index.Keys[0], s), table, s)
                    // Several key columns: the row where all of them match, without an array formula.
                    : $"MATCH(1,INDEX({string.Join("*", keys.Select((k, i) => Same(Whole(table, table.Keys[i].Name), k, SideOf(table, table.Keys[i]), SideOf(index.Keys[i], s), array: true)))},0),0)";
                column = table.Find(cell.Name) ?? throw No($"'{head}' has no column '{cell.Name}'");
                text = Picked(table, cell.Name, match, s);
                of = table;
                next = 3;
            }
            else if (p.Segs is [_, NameSeg name, ..])
            {
                // A column written with its table: inside an aggregate over that table it is the column itself.
                // (Of the row being read, where that is the table's: a row further out is `this`.)
                Scope? at = s.Table == table ? s : null;
                column = table.Find(name.Name);
                if (at == null || column == null) throw No($"'{head}.{name.Name}' is a whole column outside an aggregate");
                text = Ref(at, column);
                of = table;
                next = 2;
            }
            else throw No($"'{head}' is a table");
        }
        // 検量線.slope: a part of a fit, as Excel's own functions find it.
        else if (wb.Fits.FirstOrDefault(f => f.Name == head) is { } fit)
        {
            // (`byDevice["A"].slope`: the line of one value of the column the fit is `by`.)
            if (p.Segs is [_, IndexSeg { Keys: [var which] }, NameSeg ofLine]) return (FitPart(fit, ofLine.Name, s, which), null, null, false);
            if (p.Segs is not [_, NameSeg part]) throw No($"'{head}' is a fit: one of its parts is written in a formula (`{head}.slope`)");
            return (FitPart(fit, part.Name, s), null, null, false);
        }
        else throw No($"the name '{head}' is not known");

        // 役割.単価: from a cell that names a row of another table to a column of that row.
        bool monthText = false;
        for (; next < p.Segs.Count; next++)
        {
            // 所要.minutes: a length of time as a number. In Excel it is days, so its hours are 24 times it.
            if (p.Segs[next] is NameSeg span && column?.Type.Kind != TypeKind.Ref && span.Name is "days" or "hours" or "minutes" or "seconds" or "milliseconds")
            {
                text = Part(text, span.Name switch { "days" => text, "hours" => $"({text}*24)", "minutes" => $"({text}*1440)", "seconds" => $"({text}*86400)", _ => $"({text}*86400000)" });
                column = null;
                continue;
            }
            // 日付.yearMonth: a part of a date. (A month is written as the text 2027-01, as everywhere in the workbook.)
            if (p.Segs[next] is NameSeg part && column?.Type.Kind != TypeKind.Ref && Workbook.DateParts.Contains(part.Name))
            {
                // (The year of a month is read from its text; of a date, from the date.)
                text = Part(text, monthText || column?.Type.Kind == TypeKind.Month
                    ? part.Name switch { "year" => $"VALUE(LEFT({text},4))", "month" => $"VALUE(RIGHT({text},2))", _ => throw No($"a month has .year and .month, not .{part.Name}") }
                    : part.Name switch
                    {
                        "yearMonth" => $"TEXT({text},\"yyyy-mm\")", "year" => $"YEAR({text})", "month" => $"MONTH({text})", "day" => $"DAY({text})",
                        "week" => $"(INT({text})-WEEKDAY({text},3))",
                        "weekday" => Weekday(text),
                        "date" => $"INT({text})", "hour" => $"HOUR({text})", "minute" => $"MINUTE({text})", _ => $"SECOND({text})",
                    });
                // What a part is, for a part of it: 日付.yearMonth.year.
                monthText = part.Name == "yearMonth";
                column = null;
                continue;
            }
            if (p.Segs[next] is not NameSeg seg || column?.Type is not { Kind: TypeKind.Ref, Table: { Keys.Count: 1 } target })
                throw No("a column can be followed by `.name` only when its type is a table with one key column");
            var to = target.Find(seg.Name) ?? throw No($"'{target.Name}' has no column '{seg.Name}'");
            // (A cell that names no row has nothing of it, where MATCH finds nothing and says #N/A.)
            bool empties = Empties(of!, column);
            if (empties && s.Array) throw No($"some cells of '{of!.Name}.{column.Name}' are empty and name no row of '{target.Name}', which a formula over all of them at once does not leave out");
            var picked = Picked(target, to.Name, Place(text, SideOf(of!, column), target, s), s);
            text = empties ? $"IF({text}=\"\",\"\",{picked})" : picked;
            (of, column) = (target, to);
        }
        return (text, of, column, partOfEmpty);
    }

    // The table an aggregate names with one of its columns, as the book reads it: 取引 in sum(取引.金額 same 月).
    TableData? Qualified(CallExpr c, Scope s)
    {
        var here = new NamedInScope(wb, s);
        return Workbook.TableOf(c, ref here, s.Table is { Decl.IsPivot: true, Source: { } behind } ? behind : null);
    }

    readonly struct NamedInScope(Workbook wb, Scope s) : Workbook.ITableNames
    {
        public TableData? Table(string name, bool path) => wb.FindTable(name) is { } t && !InScope(name, s) ? t : null;
    }

    // (Of the row the formula stands on alone: a column of a row asking around it is `this.`, not its name.)
    static bool InScope(string name, Scope? s) => s?.Table?.Find(name) != null;

    Unit? Held(TableData t, Column c)
    {
        for (int r = 0; r < t.RowCount; r++)
            if (Cell(t, r, c) is NumberValue n) return n.Unit;
        return null;
    }

    // `rank(by 部門 sort 金額 desc)`: one more than how many of the rows of its group that count hold a larger value (of
    // `desc`; else a smaller one), as Soro has it (DESIGN.md §11.244): RANK.EQ, with the conditions. Of numbers, dates,
    // times and lengths alone: Excel puts texts in an order of its own.
    string Rank(CallExpr c, Scope s)
    {
        if (s.Array) throw No("rank asked for all rows at once");
        var table = s.Table ?? throw No("'rank' has no table here");
        if (Workbook.CutByTop(table)) throw No($"a rank among all the groups of '{table.Name}', where its sheet has the rows its `top` leaves");
        var by = table.Find(c.Sort!) ?? throw No($"'{table.Name}' has no column '{Workbook.SortSaid(c.Sort)}' to rank by");
        // (A column typed so; or of a formula, whose type is what its cells came to: each a number, a date, a time or a length.)
        bool ordered = by.Type?.Kind is TypeKind.Int or TypeKind.Number or TypeKind.Percent or TypeKind.Unit or TypeKind.Date or TypeKind.DateTime or TypeKind.TimeSpan
            || by.Type?.Kind is null or TypeKind.Infer && Enumerable.Range(0, table.RowCount).All(r => wb.GetCell(table, r, by) is NumberValue or DateValue or DateTimeValue or SpanValue or EmptyValue);
        if (!ordered)
            throw No($"rank by '{Workbook.SortSaid(c.Sort)}', which is not of numbers, dates, times or lengths of time: Excel puts texts in an order of its own");
        string range = Whole(table, by.Name), mine = Path(new PathExpr([new NameSeg(by.Name)], 0, 0), s);
        var conditions = new List<string>();
        foreach (var name in c.By)
        {
            if (table.Find(name) == null) throw No($"'{table.Name}' has no column '{name}' to match by");
            conditions.Add(Matched(table, name, s));
        }
        if (c.Where != null) conditions.Add($"({Truth(c.Where, new Scope(table, true, s))})");
        conditions.Add($"({range}<>\"\")");
        conditions.Add($"({range}{(c.Desc ? ">" : "<")}{mine})");
        return $"IF({mine}=\"\",\"\",SUMPRODUCT({string.Join("*", conditions)}*1)+1)";
    }

    string Aggregate(CallExpr c, Scope s)
    {
        if (c.Name is "cumsum" or "prev" or "next") throw No($"'{c.Name}' follows the order of the rows, which a plain Excel formula does not");
        if (c.Last != null) throw No($"'{c.Name}(… last N)' follows the order of the rows, which a plain Excel formula does not");
        if (c.Name == "rank") return Rank(c, s);
        // (Said before its rows are read: its `where` is of another table's rows, which would be read as this one's and
        // say "the name is not known".)
        if (c.Name is "first" or "last")
        {
            string said = c.Extreme ? (c.Name == "first" ? "smallest" : "largest") : c.Name;
            throw No($"'{said}(…)' picks one row, which has no plain Excel formula here");
        }

        // The rows it runs over, as conditions on the columns of the table that holds them.
        var conditions = new List<string>();
        // (`count(TABLE where …)`: the rows of that table.)
        var counted = c is { Name: "count", Arg: PathExpr { Segs: [NameSeg whole] } } && wb.FindTable(whole.Name) is { } named && !InScope(whole.Name, s) ? named : null;
        if (counted != null) c = c with { Arg = null };
        // (`count(失敗)` in a column of the table 失敗 is a subset of: its rows, not the cells of true and false that are there
        // on every row, which COUNTA counted. DESIGN.md §11.407.)
        else if (c is { Name: "count", Arg: PathExpr { Segs: [NameSeg kept] } rowsOf } && s.Table is { Decl.IsPivot: false } own && own.Find(kept.Name)?.Decl?.Subset == true)
            c = c with { Arg = null, Where = c.Where == null ? rowsOf : new BinaryExpr("and", rowsOf, c.Where, c.Start, c.End) };
        var source = counted ?? Qualified(c, s);
        if (source == null && s.Table is { Decl.IsPivot: true, Source: { } behind } pivot)
        {
            if (s.Array) throw No("an aggregate over the rows behind a pivot's row, asked for all rows at once");
            // In a pivot: the rows whose keys are this row's, and in a cell those of its spread value.
            source = behind;
            string Grouped(string key, string here, ExcelSide texts) =>
                wb.InSource(pivot, key) is var name && behind.Find(name) is { } column ? Same(Whole(behind, name), here, SideOf(behind, column), texts, array: true) : throw No($"'{behind.Name}' has no column '{name}'");
            foreach (var key in pivot.Decl.PivotRows)
                conditions.Add(Grouped(key, Ref(s, pivot.Find(key)!), SideOf(pivot, pivot.Find(key)!)));
            if (s.Cell != null && pivot.Groups!.Across!.Value.Values[s.Cell.CellIndex] is var across)
                conditions.Add(Grouped(pivot.Decl.PivotCols!, Literal(across), SideOf(across)));
        }
        // (Within an aggregate of a pivot's row, one without a table's name is of the rows behind that row, as the first is
        // (DESIGN.md §11.124): `count(where 金額 > avg(金額))`. Over the whole column it would be of every row.)
        if (source == null && s is { Array: true, Table: { } on, Outer.Table: { Decl.IsPivot: true, Source: { } behindRow } } && ReferenceEquals(on, behindRow))
            throw No("an aggregate of the rows behind a pivot's row, within another");
        // (On a row of a pair of runs: the rows of its run, which the sheet of the pair does not hold. Workbook.RunRows.)
        if (source == null && (s.Table is { RunsOf: not null } || s.Table is { Decl.RowsOfPair: true, Source.RunsOf: not null })) throw No("an aggregate over the rows of a run, which are rows of the table the pair is made from");
        source ??= s.Table ?? throw No($"'{c.Name}' has no table here");
        // (In a column of a pivot that says `top`, over the pivot itself: of all its groups, as its columns are
        // calculated, where its sheet has the rows `top` leaves. DESIGN.md §11.519.)
        if (Workbook.CutByTop(source) && ReferenceEquals(source, s.Table)) throw No($"an aggregate over all the groups of '{source.Name}', where its sheet has the rows its `top` leaves");

        var inner = new Scope(source, true, s);
        foreach (var name in c.By)
        {
            if (source.Find(name) == null) throw No($"'{source.Name}' has no column '{name}' to match by");
            if (s.Array && s.Table?.Find(name) != null) throw No("`same` asked for all rows at once");
            conditions.Add(Matched(source, name, s));
        }
        if (c.Where != null) conditions.Add($"({Truth(c.Where, inner)})");
        if (Filled(source) is { } filled) conditions.Add(filled);

        // `avg(単価 weight 数量)` of two columns: the sum of their products over the sum of the weights. (An empty cell
        // among either is said by the book, and would be nought to Excel: the value is written.) DESIGN.md §11.495.
        if (c.Arg is CallExpr { Name: ExprParser.Weighted, Args: [var averaged, var weight] })
        {
            Column? Of(Expr e) => e switch
            {
                PathExpr { Segs: [NameSeg only] } => source.Find(only.Name),
                PathExpr { Segs: [NameSeg of, NameSeg name] } when of.Name == source.Name => source.Find(name.Name),
                _ => null,
            };
            if (Of(averaged) is not { } x || Of(weight) is not { } w) throw No("an average weighted by, or of, a formula: give the formula a column of its own, then avg(COLUMN weight COLUMN)");
            if (Holds(source, x).Counted != null || Holds(source, w).Counted != null) throw No("lengths of time beside numbers of time among the values or the weights, which Excel holds as days and as numbers");
            if (Empties(source, x) || Empties(source, w)) throw No("an empty cell among the values or the weights of the average, which Excel would take for nought");
            string values = Whole(source, x.Name), weights = Whole(source, w.Name);
            if (conditions.Count == 0) return $"IFERROR(SUMPRODUCT({values},{weights})/SUM({weights}),\"\")";
            string kept = string.Join("*", conditions);
            return $"IFERROR(SUMPRODUCT({kept}*{values}*{weights})/SUMPRODUCT({kept}*{weights}),\"\")";
        }

        string? range = null;
        bool read = false, empties = false;
        if (c.Arg != null)
        {
            var column = c.Arg switch
            {
                PathExpr { Segs: [NameSeg only] } => source.Find(only.Name),
                PathExpr { Segs: [NameSeg of, NameSeg name] } when of.Name == source.Name => source.Find(name.Name),
                _ => null,
            };
            if (column == null) throw No($"'{c.Name}' of a formula: give the formula a column of its own, then aggregate that column");
            range = Whole(source, column.Name);
            // (The least and the most of a column of lengths of time beside numbers of time, or of numbers in two
            // units: the book's is the cell itself, a length or a number in its own unit; Excel's the number the
            // column is written as, which what reads this one would take for another. DESIGN.md §11.486.)
            if (c.Name is "min" or "max" && Holds(source, column).Counted != null)
                throw No($"'{source.Name}.{column.Name}' holds lengths of time beside numbers of time, or numbers in two units of time: the {(c.Name == "min" ? "least" : "most")} of them is one of the cells as it is, and Excel's a number in the unit the column is written in");
            // (The least and the most of a column of texts is the first and the last of them in their order; MIN and
            // MAX take numbers alone, and of texts say 0. DESIGN.md §11.511.)
            if (c.Name is "min" or "max" && SideOf(source, column).Texts)
                throw No($"'{source.Name}.{column.Name}' holds texts: the {(c.Name == "min" ? "least" : "most")} of them is the {(c.Name == "min" ? "first" : "last")} in their order, and Excel's MIN and MAX take numbers alone");
            empties = c.Name is "sum" or "avg" or "count" && Empties(source, column);
            if (c.Name == "countDistinct")
            {
                var texts = SideOf(source, column);
                if (texts.Blurred || texts.Wild) throw No($"'{source.Name}.{column.Name}' holds texts Excel does not count apart: some differ in capitals alone, have * ? or ~ in them, or are longer than 255 letters");
                read = texts.Read;
            }
        }
        else if (c.Name != "count") throw No($"'{c.Name}' needs a column");

        // (COUNTIF reads what it looks for, "01" as the number 1 and ">5" as a condition: of such texts, the way of a condition.)
        if (read && conditions.Count == 0) conditions.Add($"({range}<>\"\")");

        // `percentile(c, 95%)`: PERCENTILE, which is PERCENTILE.INC by the name it always had; the part of a hundred
        // is a formula of the row that asks. (Of no number at all the book says nothing, and PERCENTILE an error.)
        if (c.Name == "percentile")
        {
            if (c.Args.Count != 1) throw No("'percentile' needs the part of a hundred after the column");
            string part = Expr(c.Args[0], inner);
            if (conditions.Count == 0) return $"IF(COUNT({range})=0,\"\",PERCENTILE({range},{part}))";
            string kept = string.Join("*", conditions);
            return Entered($"IF(SUMPRODUCT({kept}*({range}<>\"\"))=0,\"\",PERCENTILE(IF({kept}*({range}<>\"\"),{range}),{part}))");
        }

        var table = tableName(source);
        if (conditions.Count == 0)
        {
            return c.Name switch
            {
                "sum" => $"SUM({range})",
                // (COUNTA counts the "" a formula gives for an empty cell.)
                "count" => range == null ? $"ROWS({table}[])" : empties ? $"SUMPRODUCT(({range}<>\"\")*1)" : $"COUNTA({range})",
                "avg" => $"IFERROR(AVERAGE({range}),\"\")",
                // (Of no number at all the book says nothing; MIN and MAX say 0 and MEDIAN an error.)
                "min" => $"IF(COUNT({range})=0,\"\",MIN({range}))",
                "max" => $"IF(COUNT({range})=0,\"\",MAX({range}))",
                "median" => $"IF(COUNT({range})=0,\"\",MEDIAN({range}))",
                "product" => $"IF(COUNT({range})=0,\"\",PRODUCT({range}))",
                "countNumbers" => $"COUNT({range})",
                // (Each value counted once: one over how many times it is there, added up. As every Excel has it.)
                "countDistinct" => $"SUMPRODUCT(({range}<>\"\")/COUNTIF({range},{range}&\"\"))",
                "stdev" => $"IFERROR(STDEV({range}),\"\")",
                "stdevp" => $"IFERROR(STDEVP({range}),\"\")",
                "var" => $"IFERROR(VAR({range}),\"\")",
                "varp" => $"IFERROR(VARP({range}),\"\")",
                _ => throw No($"'{c.Name}' has no formula here"),
            };
        }

        var when = string.Join("*", conditions);
        // (Apart from the conditions, a "" among the numbers is left out; multiplied, it is an error.)
        string added = empties ? $"SUMPRODUCT({when}*1,{range})" : $"SUMPRODUCT({when}*{range})";
        return c.Name switch
        {
            "sum" => added,
            "count" => range == null ? $"SUMPRODUCT({when}*1)" : $"SUMPRODUCT({when}*({range}<>\"\"))",
            "avg" => $"IFERROR({added}/SUMPRODUCT({when}*({range}<>\"\")),\"\")",
            // The smallest, largest and middle of the rows that match have no function that takes a
            // condition: IF picks the matching cells (and leaves out empty ones, which it would read
            // as zero), and the cell is entered as an array formula. (AGGREGATE would do without
            // one, and does when typed into Excel, but read from a file Excel takes its array as a
            // range and gives an error.)
            "min" => Entered($"IF(SUMPRODUCT({when}*({range}<>\"\"))=0,\"\",MIN(IF({when}*({range}<>\"\"),{range})))"),
            "max" => Entered($"IF(SUMPRODUCT({when}*({range}<>\"\"))=0,\"\",MAX(IF({when}*({range}<>\"\"),{range})))"),
            "median" => Entered($"IF(SUMPRODUCT({when}*({range}<>\"\"))=0,\"\",MEDIAN(IF({when}*({range}<>\"\"),{range})))"),
            "countNumbers" => $"SUMPRODUCT({when}*ISNUMBER({range}))",
            // (The first place of each value among the rows that match, counted once each.)
            // (Of fewer than two, how many there are: over a table of one row they are no array, and FREQUENCY an error.)
            "countDistinct" => Entered($"IF(SUMPRODUCT({when}*({range}<>\"\"))<2,SUMPRODUCT({when}*({range}<>\"\")),SUM(--(FREQUENCY(IF({when}*({range}<>\"\"),MATCH({range}&\"\",{range}&\"\",0)),ROW({range})-MIN(ROW({range}))+1)>0)))"),
            // The others, of the cells that match: picked by IF, as for the smallest and the largest. (IFERROR: a deviation of one number is none.)
            // The functions are named as they always were (STDEV, not STDEV.S): the newer names need a mark in the file that says so.
            "product" or "stdev" or "stdevp" or "var" or "varp" => Entered(
                $"IF(SUMPRODUCT({when}*({range}<>\"\"))=0,\"\",IFERROR({(c.Name switch { "product" => "PRODUCT", "stdev" => "STDEV", "stdevp" => "STDEVP", "var" => "VAR", _ => "VARP" })}(IF({when}*({range}<>\"\"),{range})),\"\"))"),
            _ => throw No($"'{c.Name}' has no formula here"),
        };
    }
}
