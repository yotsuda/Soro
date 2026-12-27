using Soro.Syntax;

namespace Soro;

/// <summary>
/// One line a fit found: of all the rows, or of those that hold one value of its `by` columns (<paramref name="By"/>).
/// <paramref name="N"/>: the rows it is of; <paramref name="Skipped"/>: those left out because their x, y or weight is
/// empty. <paramref name="R"/>: how nearly the points lie on a line (their correlation), null where it cannot be told
/// (every y the same). The errors: null where no row is left over to tell them by (two rows and a line through both).
/// <paramref name="Wrong"/>: why there is no line (too few rows, every x the same); the numbers are then nothing.
/// </summary>
public sealed record FitLine(IReadOnlyList<Value> By, int N, int Skipped, decimal Slope, decimal Intercept, decimal? R,
    decimal? SlopeError, decimal? InterceptError, decimal XMin, decimal XMax, ErrorValue? Wrong)
{
    /// <summary>What the error of an x read off the line is worked out from: the spread of the points about it (null: none left over to tell it), the weights' sum, the mean of y, and the sums of x² about its mean and about 0.</summary>
    public decimal? Spread { get; init; }
    public decimal Weights { get; init; }
    public decimal MeanY { get; init; }
    public decimal Sxx { get; init; }
    public decimal Sx2 { get; init; }
}

/// <summary>
/// A `fit`, calculated: the straight line nearest the rows of a table, y against x (least squares), or one for each
/// value of its `by` columns. <paramref name="Y"/> and <paramref name="X"/>: as written. The slope is in the unit of
/// y over that of x. <paramref name="Wrong"/>: why the whole fit could not be made. DESIGN.md §11.188.
/// </summary>
public sealed record Fit(string Name, Statement At, string Source, string Y, string X, bool Origin, bool Weighted, Unit YUnit, Unit XUnit,
    IReadOnlyList<string> By, IReadOnlyList<FitLine> Lines, ErrorValue? Wrong)
{
    /// <summary>Where the line of each value of the `by` columns is among <see cref="Lines"/>, by the value as a key says it.</summary>
    internal Dictionary<string, int> Places { get; init; } = [];
    public string? Note { get; init; }
    /// <summary>Of only the rows a where keeps.</summary>
    public bool Narrowed => Where != null;
    /// <summary>The condition of its `where`, for what writes the fit elsewhere as a formula of its own (a workbook's).</summary>
    public Formula? Where { get; init; }

    public Unit SlopeUnit => YUnit.Divide(XUnit);

    /// <summary>The line a value names, or null when the fit has none there.</summary>
    public FitLine? Line(FitValue of) => Lines.Count == 0 ? null : of.Group < 0 ? Lines[0] : of.Group < Lines.Count ? Lines[of.Group] : null;
}

/// <summary>Which unit: a `fit`.</summary>
internal sealed record FitKey(string Name);

public sealed partial class Workbook
{
    /// <summary>The fits of the book, each with what it came to, in the order they are written.</summary>
    public List<Fit> Fits { get; } = [];

    // (By their names, as the values: a name looked for and not found is noted to the unit being made.)
    readonly ByName<FitSlot> _fits;

    sealed class FitSlot(FitDecl decl)
    {
        public FitDecl Decl => decl;
        public Fit? Made;
        public bool Busy;
        public Calc? Calc;
    }

    // A fit is a unit of the book (DESIGN.md §11.3): made of its lines, it reads the rows of its table and the cells its
    // formulas read there, and what reads it (a value, a column, a chart, a quote) reads the unit.
    Calc? Settle(FitSlot slot)
    {
        if (slot.Calc != null) return ReferenceEquals(slot.Calc, Settling) ? null : slot.Calc;
        if (t_beside != null) Alone($"settling the fit {slot.Decl.Name}");
        var d = slot.Decl;
        var key = new FitKey(d.Name);
        var green = new Green(d.At, d.Source, d.Y?.Text, d.X?.Text, d.Where?.Text, d.Weight?.Text, d.Origin, string.Join("\u001f", d.By), d.Note);
        slot.Calc = Settling;
        Calc unit;
        try
        {
            if (Kept(key, green) is { } kept)
            {
                slot.Made = (Fit)kept.Made!;
                return slot.Calc = kept;
            }
            slot.Busy = true;
            unit = Make(key, green, () => MakeFit(d));
        }
        // (Worked out ahead, and met a table not made yet: not made here, and asked for again after. See NotAhead.)
        catch (NotMadeYet) { slot.Calc = null; throw; }
        finally { slot.Busy = false; }
        slot.Made = (Fit)unit.Made!;
        return slot.Calc = unit;
    }

    // A fit read by what is being made: its unit noted. With why it has nothing to give, when it has not.
    (Fit? Fit, ErrorValue? Wrong) ReadFit(FitSlot slot)
    {
        // (Asked for while it is made, or looked at: by a way round, it reads itself.)
        if (slot.Made == null && slot.Busy || Settle(slot) is not { } unit) return (null, Err("SR305", $"fit '{slot.Decl.Name}' depends on itself"));
        Note(unit);
        return (slot.Made, slot.Made!.Wrong is { } wrong ? wrong with { Propagated = true } : null);
    }

    // The line a value names, read by what is being made; or why there is none.
    (Fit? Fit, FitLine? Line, ErrorValue? Wrong) LineOf(FitValue of)
    {
        if (_fits.Quietly(of.Fit) is not { } slot) return (null, null, Err("SR201", $"the book has no fit '{of.Fit}'"));
        var (fit, wrong) = ReadFit(slot);
        if (wrong != null) return (fit, null, wrong);
        if (fit!.Line(of) is not { } line) return (fit, null, Err("SR310", $"the fit '{of.Fit}' has no such line"));
        return line.Wrong is { } none ? (fit, null, none with { Propagated = true }) : (fit, line, null);
    }

    /// <summary>The fit a value names, as the book has it (null: none of that name, or it could not be made).</summary>
    public (Fit Fit, FitLine Line)? FitOf(FitValue of) =>
        _fits.Quietly(of.Fit) is { } slot && ReadFit(slot) is ({ } fit, null) && fit.Line(of) is { } line ? (fit, line) : null;

    // `検量線.slope`: a part of a line, after a point.
    Value FitPart(FitValue of, string name)
    {
        var (fit, line, wrong) = LineOf(of);
        if (wrong != null) return wrong;
        static Value Known(decimal? n, Unit unit) => n is { } known ? new NumberValue(known, unit) : EmptyValue.Instance;
        return name switch
        {
            "slope" => new NumberValue(line!.Slope, fit!.SlopeUnit),
            "intercept" => new NumberValue(line!.Intercept, fit!.YUnit),
            "r" => Known(line!.R, Unit.None),
            "r2" => Known(line!.R * line.R, Unit.None),
            "n" => new NumberValue(line!.N, Unit.None),
            "skipped" => new NumberValue(line!.Skipped, Unit.None),
            "slopeError" => Known(line!.SlopeError, fit!.SlopeUnit),
            "interceptError" => Known(line!.InterceptError, fit!.YUnit),
            "xMin" => new NumberValue(line!.XMin, fit!.XUnit),
            "xMax" => new NumberValue(line!.XMax, fit!.XUnit),
            _ => Err("SR209", $"a fit has .{string.Join(", .", FitDecl.Parts)}, and .at(X) (the y of its line at an x) and .xAt(Y) (the x where its line is at a y), not '.{name}'"),
        };
    }

    // `検量線.at(濃度)`, `検量線.xAt(吸光度)`: the y of the line at an x, the x where the line is at a y.
    Value FitAt(CallExpr c, Ctx ctx)
    {
        string call = c.Name[1..], said = ctx.Formula.Slice(c.Args[0]);
        var of = Eval(c.Args[0], ctx.Quiet());
        if (of is ErrorValue) return of;
        if (of is not FitValue named)
            return Err("SR209", $"'.{call}(…)' is of a fit (`fit NAME from TABLE`: NAME.{call}(…)), but '{said}' is {Kind(of)}");
        var (fit, line, wrong) = LineOf(named);
        if (wrong != null) return wrong;
        var given = Eval(c.Args[1], ctx);
        if (given is ErrorValue) return given;
        if (given is EmptyValue) return given == EmptyValue.NoStep ? given : EmptyOperand(c.Args[1], ctx);
        if (given is SpanValue span) given = Seconds(span);
        bool at = call is "at" or "inRange";
        var (unit, what, written) = at ? (fit!.XUnit, "x", fit.X) : (fit!.YUnit, "y", fit.Y);
        string text = ctx.Formula.Slice(c.Args[1]);
        if (given is not NumberValue n) return Err("SR303", $"{said}.{call}(…) takes a number (the fit's {what}, {written}), but '{text}' is {Kind(given)}");
        if (!Unit.Compatible(n.Unit, unit))
            return Err("SR302", $"{said}.{call}(…) takes {(unit.IsNone ? "a plain number" : $"a number in {unit}")} (the fit's {what}, {written}), but '{text}' is {Kind(n)}");
        // `検量線.inRange(x)`: whether x is among the points, as SR309 tells (DESIGN.md §11.189).
        if (call == "inRange")
        {
            var (low, high) = Reach(fit, line!);
            return BoolValue.Of(n.N >= low && n.N <= high);
        }
        Value v;
        try
        {
            if (call == "xAtError") return XAtError(c, ctx, fit, line!, n);
            if (at) v = new NumberValue(line!.Slope * n.N + line.Intercept, fit.YUnit);
            else if (line!.Slope == 0) return Err("SR304", $"the line of '{fit.Name}' is level (its slope is 0): no x is told by a y");
            else v = new NumberValue((n.N - line.Intercept) / line.Slope, fit.XUnit);
        }
        catch (OverflowException) { return Err("SR304", $"'{ctx.Formula.Slice(c)}' is too large a number"); }
        // (Asked beyond its points: noted for what looks for that, see BeyondFits.)
        if (t_beyondFit is { } beyond)
        {
            decimal x = at ? n.N : ((NumberValue)v).N;
            var (from, to) = Reach(fit, line);
            if (x < from || x > to) beyond.Add((named, x));
        }
        Trace(ctx, c, v);
        return v;
    }

    // `検量線.xAtError(y, m)`: the standard error of the x read off the line at y, the mean of m measurements: of the
    // spread of y (s / |slope|, over m), and of the line itself (its height and its slope), as a calibration is read:
    // s/|b| · √(1/m + 1/n + (y − ȳ)² / (b² Sxx)); through the origin, s/|b| · √(1/m + y² / (b² Σx²)). Weighted, n is
    // the weights' sum. Empty where nothing is left over to tell the spread (two points). DESIGN.md §11.189.
    Value XAtError(CallExpr c, Ctx ctx, Fit fit, FitLine line, NumberValue y)
    {
        decimal m = 1;
        if (c.Args.Count == 3)
        {
            var times = Eval(c.Args[2], ctx);
            if (times is ErrorValue) return times;
            if (times is not NumberValue { Unit.IsNone: true } count || count.N < 1 || count.N != decimal.Truncate(count.N))
                return Err("SR303", $"the second of {ctx.Formula.Slice(c.Args[0])}.xAtError(Y, M) is how many measurements y is the mean of, a whole number from 1, but '{ctx.Formula.Slice(c.Args[2])}' is {Kind(times)}");
            m = count.N;
        }
        if (line.Slope == 0) return Err("SR304", $"the line of '{fit.Name}' is level (its slope is 0): no x is told by a y");
        if (line.Spread is not { } s) return EmptyValue.Instance;
        decimal b = line.Slope, gone = fit.Origin ? y.N * y.N / (b * b * line.Sx2) : 1 / line.Weights + (y.N - line.MeanY) * (y.N - line.MeanY) / (b * b * line.Sxx);
        return new NumberValue(s / Math.Abs(b) * Root(1 / m + gone), fit.XUnit);
    }

    // From where to where a line is known: the least and the largest x of its points, and 0 when it is said to go through it.
    static (decimal From, decimal To) Reach(Fit fit, FitLine line) => fit.Origin ? (Math.Min(line.XMin, 0), Math.Max(line.XMax, 0)) : (line.XMin, line.XMax);

    // While a formula is gone through again to see where it asks a fit beyond its points: what it asked, and where.
    [ThreadStatic] static List<(FitValue Of, decimal X)>? t_beyondFit;

    static bool AsksFit(Expr? e) => e switch
    {
        CallExpr { Name: ".at" or ".xAt" } => true,
        CallExpr c => c.Args.Any(AsksFit) || AsksFit(c.Arg) || AsksFit(c.Where),
        UnaryExpr u => AsksFit(u.Operand),
        BinaryExpr b => AsksFit(b.Left) || AsksFit(b.Right),
        MemberExpr m => AsksFit(m.Of),
        PathExpr p => p.Segs.OfType<IndexSeg>().Any(i => i.Keys.Any(AsksFit)),
        _ => false,
    };

    // A line says what lies among its points; beyond them it is a guess (a sample of 5.2 mg/L read off a line made of
    // 0 to 4 mg/L). The number comes out as any other, so nothing shows it: said, of each column and value that asks a
    // fit so, with how many rows and the first. Each a unit: the formula gone through once more, its rows in order.
    // DESIGN.md §11.188.
    void BeyondFits()
    {
        if (_fits.Count == 0) return;
        string Said(List<(FitValue Of, decimal X)> asked)
        {
            var (of, x) = asked[0];
            if (FitOf(of) is not var (fit, line)) return "";
            var (from, to) = Reach(fit, line);
            string N(decimal n) => Format(new NumberValue(n, fit.XUnit));
            return $"{N(x)}, where the fit '{fit.Name}'{(of.Group >= 0 ? $" [{string.Join(", ", line.By.Select(KeyText))}]" : "")} is made of {fit.X} from {N(from)} to {N(to)}";
        }
        const string why = "A line is known to hold among its points; beyond them it is a guess (extrapolation): say so where the number is used, or measure further out";
        foreach (var t in Tables)
            foreach (var c in t.Columns)
            {
                if (c.Kind is ColumnKind.Data or ColumnKind.Linked || c.Decl is not { Formula: { } formula, ByPart: null } || !AsksFit(formula.Root) || IsAside(t, c) || IsThrough(c)) continue;
                Made<object?>(new LeafKey("beyond fit", c.Name, t.Key), new Green(c.Decl.At, formula.Text), () =>
                {
                    Note(t.Rows);
                    int rows = 0, first = -1;
                    List<(FitValue Of, decimal X)>? firstAsked = null;
                    for (int r = 0; r < t.RowCount; r++)
                    {
                        if ((r & 4095) == 0) Alive();
                        if (c.Kind == ColumnKind.Cell && Beyond(t, r, c.CellIndex)) continue;
                        var asked = t_beyondFit = [];
                        try { Eval(formula.Root, RowCtx(t, r, formula, null, c)); }
                        finally { t_beyondFit = null; }
                        if (asked.Count == 0) continue;
                        rows++;
                        if (first < 0) (first, firstAsked) = (r, asked);
                    }
                    if (first >= 0 && Said(firstAsked!) is { Length: > 0 } said)
                    {
                        string at = PlaceName(t, first) is { Length: > 0 } place ? $"at {place}" : $"row {Quote(RowLabel(t, first))}";
                        Say(new Diagnostic("SR309", Severity.Warning, $"'{t.Name}.{c.Name}' asks a fit beyond its points on {(rows == t.RowCount ? rows == 1 ? "its row" : $"all {rows} rows" : $"{rows} of {t.RowCount} rows")}: {at} it asks at {said}. {why}", 0, t.Name, c.Name), c.Decl.At);
                    }
                    return null;
                });
            }
        foreach (var slot in _values.Values)
        {
            var d = slot.Decl;
            if (!AsksFit(d.Formula.Root)) continue;
            Made<object?>(new LeafKey("beyond fit", d.Name), new Green(d), () =>
            {
                var asked = t_beyondFit = [];
                try { Eval(d.Formula.Root, new Ctx(null, 0, null, d.Formula, null)); }
                finally { t_beyondFit = null; }
                if (asked.Count > 0 && Said(asked) is { Length: > 0 } said)
                    Say(new Diagnostic("SR309", Severity.Warning, $"value '{d.Name}' asks a fit beyond its points: it asks at {said}. {why}", 0), d.At);
                return null;
            });
        }
    }

    /// <summary>A line as a reader is told it: `吸光度 = 0.2496 × 濃度 + 0.0012 (r = 0.99996, n = 6)`.</summary>
    string FitText(FitValue of)
    {
        var (fit, line, wrong) = LineOf(of);
        if (wrong != null) return "#" + wrong.Code;
        static string Side(string written) => ExprParser.Parse(written).Root is PathExpr or CallExpr ? written : $"({written})";
        string slope = Format(new NumberValue(line!.Slope, fit!.SlopeUnit));
        string more = fit.Origin ? "" : $" {(line.Intercept < 0 ? "-" : "+")} {Format(new NumberValue(Math.Abs(line.Intercept), fit.YUnit))}";
        string r = line.R is { } known ? $"r = {Format(new NumberValue(known, Unit.None))}, " : "";
        return $"{Side(fit.Y)} = {slope} × {Side(fit.X)}{more} ({r}n = {line.N}{(line.Skipped > 0 ? $", {line.Skipped} skipped" : "")})";
    }

    /// <summary>
    /// A fit as a report gives it: its line, and under it what a report of a measurement quotes, each with its error
    /// (`slope 4.031 s²/m ± 0.01337 s²/m, intercept …, L from 0.2 m to 1 m`); of a fit `by` a column, a line for each of
    /// the first <paramref name="most"/> values.
    /// </summary>
    public string FitSaid(Fit f, int most = 20)
    {
        var said = new System.Text.StringBuilder();
        if (f.Wrong is { } wrong) return said.AppendLine($"fit {f.Name} from {f.Source}: #{wrong.Code}: {wrong.Message}").ToString();
        string N(decimal n, Unit unit) => Format(new NumberValue(n, unit));
        string Parts(FitLine l) => $"slope {N(l.Slope, f.SlopeUnit)}{(l.SlopeError is { } se ? $" ± {N(se, f.SlopeUnit)}" : "")}"
            + (f.Origin ? ", through the origin" : $", intercept {N(l.Intercept, f.YUnit)}{(l.InterceptError is { } ie ? $" ± {N(ie, f.YUnit)}" : "")}")
            + $", {f.X} from {N(l.XMin, f.XUnit)} to {N(l.XMax, f.XUnit)}{(f.Weighted ? ", weighted" : "")}";
        if (f.By.Count == 0)
            return said.AppendLine($"fit {f.Name} from {f.Source}: {Format(new FitValue(f.Name, -1))}").AppendLine("  " + Parts(f.Lines[0])).ToString();
        said.AppendLine($"fit {f.Name} from {f.Source}: {f.Lines.Count} lines, by {string.Join(", ", f.By)}");
        for (int i = 0; i < f.Lines.Count && i < most; i++)
        {
            var l = f.Lines[i];
            string key = string.Join(", ", l.By.Select(KeyText));
            said.AppendLine(l.Wrong is { } none ? $"  [{key}] #{none.Code}: {none.Message}" : $"  [{key}] {Format(new FitValue(f.Name, i))}; {Parts(l)}");
        }
        if (f.Lines.Count > most) said.AppendLine($"  … {f.Lines.Count - most} more lines");
        return said.ToString();
    }

    // Whether the rows of a table, which are, or the order they are in, read a fit: its `where` or its `sort`, by what
    // it names, and the formulas of its columns that names, in turn.
    static bool ShapeReads(TableData t, string fit)
    {
        var todo = new Stack<Expr>();
        if (t.Decl.Where?.Root is { } where) todo.Push(where);
        foreach (var (name, _) in t.Decl.Sort)
        {
            if (name == fit) return true;
            if (t.Lookup(name)?.Decl?.Formula?.Root is { } sorted) todo.Push(sorted);
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (todo.Count > 0 && seen.Count < 256)
            foreach (var name in Names(todo.Pop()))
            {
                if (name == fit) return true;
                if (seen.Add(name) && t.Lookup(name)?.Decl?.Formula?.Root is { } formula) todo.Push(formula);
            }
        return false;
    }

    // What a fit comes to, made now: every row of its table gone through once.
    Fit MakeFit(FitDecl d)
    {
        var none = new Fit(d.Name, d.At, d.Source, d.Y?.Text ?? "", d.X?.Text ?? "", d.Origin, d.Weight != null, Unit.None, Unit.None, d.By, [], null) { Note = d.Note, Where = d.Where };
        Fit Failed(string code, string message, string? table = null)
        {
            Error(code, $"fit '{d.Name}': {message}", d.At, table);
            return none with { Wrong = new ErrorValue(code, $"fit '{d.Name}': {message}") };
        }
        if (d.Y == null || d.X == null)
            return Failed("SR110", $"a fit needs `y` and `x` under it, each a column or a formula of the row: `y absorbance`, `x conc` (and when they are wanted: {string.Join(", ", BookParser.FitWords.Skip(2))})");
        if (!_tables.TryGetValue(d.Source, out var t)) return Failed("SR201", $"unknown table '{d.Source}' (tables: {TableNames()})");
        if (!t.Built)
        {
            // (Read while the tables are made, by one its table reads in turn: said by what reads it, and made anew after.)
            NotAhead();
            if (_making is { } making) making.Loose = true;
            return none with { Wrong = (ErrorValue)UnmadeSaid(t) };
        }
        Note(t.Rows);
        // (Its table puts its rows in order, or keeps them, by what reads the fit (`sort 残差 desc`, `col 残差 = 周期二乗 -
        // 直線.at(L)`): a ring, whatever is made first. The book opened anew met it while the table was made (above); the
        // book made from the one before, which had the table made, made the fit of it, and said otherwise (it had no rows,
        // SR308). Told by what the book says, the same either way. Random edits, number 590.)
        if (ShapeReads(t, d.Name)) return none with { Wrong = (ErrorValue)UnmadeSaid(t) };
        var by = new List<Column>();
        foreach (var name in d.By)
        {
            if (t.Find(name) is not { } column) return Failed("SR201", $"unknown column '{name}' in '{t.Name}' for `by` (columns: {ColumnNames(t, name)})", t.Name);
            by.Add(column);
        }

        // (A name one of its formulas reads that nothing is called by: said whatever the rows hold, and of a table of
        // none. See WrongName.)
        foreach (var (word, said) in new (string, Formula?)[] { ("where", d.Where), ("y", d.Y), ("x", d.X), ("weight", d.Weight) })
            if (said != null && WrongName(said.Root, RowCtx(t, 0, said, null)) is { } unknown)
                return Failed(unknown.Code, $"`{word} {said.Text}`: {unknown.Message}", t.Name);

        string At(int row) => PlaceName(t, row) is { Length: > 0 } place ? $"at {place}" : $"row {Quote(RowLabel(t, row))}";
        var groups = new List<(Value[] By, List<(decimal X, decimal Y, decimal W)> Points, int[] Skipped)>();
        var places = new Dictionary<string, int>();
        Unit? xUnit = null, yUnit = null;
        // A number of a row: null of an empty cell (the row is skipped), else the number; or what is wrong with it.
        (decimal? N, ErrorValue? Wrong) Number(Formula formula, string word, int row, ref Unit? unit)
        {
            var v = Eval(formula.Root, RowCtx(t, row, formula, null));
            if (v is SpanValue span) v = Seconds(span);
            switch (v)
            {
                case EmptyValue: return (null, null);
                case ErrorValue e: return (null, new ErrorValue(e.Code, $"`{word} {formula.Text}` cannot be calculated {At(row)}: {e.Message}"));
                case NumberValue n:
                    if (n.Unit.IsAny) return (n.N, null);
                    if (unit != null && !n.Unit.Equals(unit))
                        return (null, new ErrorValue("SR302", $"`{word} {formula.Text}` is {Kind(n)} {At(row)}, and {Kind(new NumberValue(0, unit))} on the rows before: one line is of one unit"));
                    unit ??= n.Unit;
                    return (n.N, null);
                default:
                    string how = v is DateValue or DateTimeValue ? $": a fit is of numbers (the days since a day are a number: ({formula.Text} - 2026-01-01).days)" : ": a fit is of numbers";
                    return (null, new ErrorValue("SR303", $"`{word} {formula.Text}` is {Kind(v)} {At(row)}{how}"));
            }
        }

        Unit? wUnit = null;
        var rows = Solid(t);
        int count = rows?.Count ?? t.RowCount;
        for (int i = 0; i < count; i++)
        {
            if ((i & 4095) == 0) Alive();
            int row = rows?[i] ?? i;
            if (d.Where is { } where)
            {
                var kept = Chooses(Eval(where.Root, RowCtx(t, row, where, null)));
                if (kept is ErrorValue e) return Failed(e.Code, $"`where {where.Text}` cannot be told {At(row)}: {e.Message}", t.Name);
                if (kept is not BoolValue holds) return Failed("SR303", $"`where {where.Text}` is {Kind(kept)} {At(row)}: a condition is true or false", t.Name);
                if (!holds.B) continue;
            }
            int at = 0;
            if (by.Count > 0)
            {
                var keys = new Value[by.Count];
                for (int k = 0; k < keys.Length; k++)
                {
                    keys[k] = Read(t, row, by[k]);
                    if (keys[k] is ErrorValue e) return Failed(e.Code, $"`by {by[k].Name}` cannot be read {At(row)}: {e.Message}", t.Name);
                }
                string key = Identity(keys);
                if (!places.TryGetValue(key, out at))
                {
                    places[key] = at = groups.Count;
                    groups.Add((keys, [], new int[1]));
                }
            }
            else if (groups.Count == 0) groups.Add(([], [], new int[1]));
            var (x, xWrong) = Number(d.X, "x", row, ref xUnit);
            if (xWrong != null) return Failed(xWrong.Code, xWrong.Message, t.Name);
            var (y, yWrong) = Number(d.Y, "y", row, ref yUnit);
            if (yWrong != null) return Failed(yWrong.Code, yWrong.Message, t.Name);
            decimal? w = 1;
            if (d.Weight != null)
            {
                (w, var wWrong) = Number(d.Weight, "weight", row, ref wUnit);
                if (wWrong != null) return Failed(wWrong.Code, wWrong.Message, t.Name);
                if (w <= 0) return Failed("SR304", $"`weight {d.Weight.Text}` is {Plain(w.Value)} {At(row)}: a weight is more than 0 (a row that is not to count is left out with `where`)", t.Name);
            }
            // (An empty cell is not zero: the row is left out, and counted, so that it is said.)
            if (x == null || y == null || w == null) groups[at].Skipped[0]++;
            else groups[at].Points.Add((x.Value, y.Value, w.Value));
        }
        if (groups.Count == 0) groups.Add(([], [], new int[1]));

        var lines = groups.Select(g => Regress(g.By, g.Points, g.Skipped[0], d)).ToList();
        var fit = none with { XUnit = xUnit ?? Unit.None, YUnit = yUnit ?? Unit.None, Lines = lines, Places = places };
        if (by.Count == 0)
        {
            if (lines[0].Wrong is not { } wrong) return fit;
            Error(wrong.Code, $"fit '{d.Name}': {wrong.Message}", d.At, t.Name);
            return fit with { Wrong = wrong with { Message = $"fit '{d.Name}': {wrong.Message}" } };
        }
        // (Of a fit by a column: the lines there are stand; those there are none of are said together, and each by what reads it.)
        var failed = lines.Where(l => l.Wrong != null).ToList();
        if (failed.Count > 0)
            Say(new Diagnostic("SR308", Severity.Warning, $"fit '{d.Name}' has no line for {failed.Count} of the {lines.Count} values of {string.Join(", ", d.By)}: "
                + string.Join("; ", failed.Take(5).Select(l => $"{string.Join(", ", l.By.Select(KeyText))}: {l.Wrong!.Message}")) + (failed.Count > 5 ? $"; and {failed.Count - 5} more" : ""), 0, t.Name), d.At);
        return fit;
    }

    // The line nearest the points: least squares, each point counted by its weight.
    static FitLine Regress(IReadOnlyList<Value> by, List<(decimal X, decimal Y, decimal W)> points, int skipped, FitDecl d)
    {
        int n = points.Count;
        FitLine None(string why) => new(by, n, skipped, 0, 0, null, null, null, 0, 0, new ErrorValue("SR308", why));
        string left = skipped > 0 ? $" ({skipped} left out: their x{(d.Weight != null ? ", y or weight" : " or y")} is empty)" : "";
        if (n == 0) return None($"no row has both `x {d.X!.Text}` and `y {d.Y!.Text}`{left}");
        if (n == 1 && !d.Origin) return None($"one row has both `x {d.X!.Text}` and `y {d.Y!.Text}`{left}: a line is of two points or more");
        try
        {
            // (Weights are of one point against another: put to a mean of 1, so that they say the same whatever they are
            // counted in. The error of an x read off the line, of the mean of m measurements, counts each measurement as
            // a point of weight 1: of weights ten times as large it came out otherwise. Code review of 2026-12-21, low.)
            if (d.Weight != null && points.Sum(p => p.W) is > 0 and var all && all != n)
                points = [.. points.Select(p => (p.X, p.Y, p.W * n / all))];
            decimal sw = 0, swx = 0, swy = 0, xMin = points[0].X, xMax = points[0].X;
            foreach (var (x, y, w) in points)
            {
                sw += w; swx += w * x; swy += w * y;
                if (x < xMin) xMin = x;
                if (x > xMax) xMax = x;
            }
            decimal mx = swx / sw, my = swy / sw, sxx = 0, syy = 0, sxy = 0, sx2 = 0, sxy0 = 0;
            foreach (var (x, y, w) in points)
            {
                decimal dx = x - mx, dy = y - my;
                sxx += w * dx * dx; syy += w * dy * dy; sxy += w * dx * dy;
                sx2 += w * x * x; sxy0 += w * x * y;
            }
            decimal slope, intercept;
            if (d.Origin)
            {
                if (sx2 == 0) return None($"`x {d.X!.Text}` is 0 on every row: a line through the origin has no slope told by them");
                (slope, intercept) = (sxy0 / sx2, 0);
            }
            else
            {
                if (sxx == 0) return None($"`x {d.X!.Text}` is {Plain(points[0].X)} on every row ({n} of them): a line has no slope told by one x");
                slope = sxy / sxx;
                intercept = my - slope * mx;
            }
            // How nearly the points lie on a line: of the points themselves, whichever line is drawn through them.
            decimal? r = null;
            if (n >= 2 && sxx > 0 && syy > 0 && Root(sxx) * Root(syy) is > 0 and var both) r = Math.Clamp(sxy / both, -1, 1);
            decimal? slopeError = null, interceptError = null, spreadOf = null;
            int free = n - (d.Origin ? 1 : 2);
            if (free > 0)
            {
                decimal left2 = 0;
                foreach (var (x, y, w) in points)
                {
                    decimal off = y - intercept - slope * x;
                    left2 += w * off * off;
                }
                decimal spread = left2 / free;
                spreadOf = Root(spread);
                slopeError = Root(spread / (d.Origin ? sx2 : sxx));
                interceptError = d.Origin ? 0 : Root(spread * (1 / sw + mx * mx / sxx));
            }
            return new FitLine(by, n, skipped, slope, intercept, r, slopeError, interceptError, xMin, xMax, null) { Spread = spreadOf, Weights = sw, MeanY = my, Sxx = sxx, Sx2 = sx2 };
        }
        catch (OverflowException) { return None("its numbers are too large to put a line through"); }
    }
}
