using Soro.Syntax;

namespace Soro;

/// <summary>
/// A `view`: a table laid out across the values of one of its key columns. The first
/// <paramref name="KeyColumns"/> columns name the row; the others are one for each value across
/// and each column shown. Cells are text, as a report shows them.
/// </summary>
public sealed record ViewTable(string Name, Statement At, string Source, string? Note, List<string> Columns, List<bool> Right, int KeyColumns, List<string[]> Rows)
{
    /// <summary>The shade of every other row, when the view says one.</summary>
    public string? Stripes { get; init; }

    /// <summary>The cells as they are copied to a spreadsheet: numbers without their units and without commas.</summary>
    public List<string[]> Plain { get; } = [];
}

/// <summary>One line or one set of bars of a chart: a number for each category, or none where there is none.</summary>
public sealed record ChartSeries(string Name, double?[] Values);

/// <summary>
/// A `chart`: what is along the bottom (<paramref name="Categories"/>), and the numbers over it.
/// <paramref name="Kind"/>: bar or line. <paramref name="Unit"/>: the unit of the numbers, when they have one.
/// </summary>
public sealed record Chart(string Name, Statement At, string Source, string? Note, string Kind, string X, List<string> Categories, List<ChartSeries> Series, string Unit)
{
    /// <summary>The colors it is drawn in and the shapes it is drawn with: its own, else the book's, else `standard`.</summary>
    public string Colors { get; init; } = ChartLooks.Standard;
    public string Style { get; init; } = ChartLooks.Standard;
    /// <summary>
    /// Where each place along the bottom is, when what is along it is one column of numbers and the chart is of lines or
    /// points (`line`, `area`, `scatter`): they are drawn as far apart as their numbers are, not one beside the next.
    /// Null: one beside the next (bars; names). Over days, times and months too: see <see cref="Time"/>. DESIGN.md §11.186.
    /// </summary>
    public double?[]? Places { get; init; }
    /// <summary>
    /// What the places are, when they are of time: "day" (days and times, in days from 0001-01-01: see
    /// <see cref="Workbook.TimePlace"/>) or "month" (months from the year 0). Null: numbers. Along time the bottom is
    /// marked in steps of time (hours, days, weeks, months, years). DESIGN.md §11.241.
    /// </summary>
    public string? Time { get; init; }
    /// <summary>
    /// Whether what is along the bottom runs on, one column of days, times, months or numbers (of bars too, which
    /// <see cref="Time"/> does not say): the places between two of them are then something, and read as numbers, with
    /// some left out, each stretch left out is a line where it stands (<see cref="Workbook.ChartLines"/>).
    /// </summary>
    public bool Run { get; init; }
    /// <summary>
    /// Of a histogram (`kind hist`): where its bins begin and end, one more than there are bins, and each as it is written
    /// along the bottom (the unit is said once, by the axis). Null: not a histogram. DESIGN.md §11.242.
    /// </summary>
    public double[]? Edges { get; init; }
    public List<string>? EdgeNames { get; init; }
    /// <summary>
    /// `error`: of each series in the order of <see cref="Series"/>, how far each of its values may be off (null: of a
    /// series without), drawn as a bar through the value. `xlog`, `ylog`: the axis in powers of ten. DESIGN.md §11.243.
    /// </summary>
    public List<double?[]?>? Errors { get; init; }
    public bool XLog { get; init; }
    public bool YLog { get; init; }
    /// <summary>Of a scatter: the series drawn as a line through the points of the others.</summary>
    public List<string> Lined { get; init; } = [];
    /// <summary>
    /// Of those, the lines of a fit: straight, so drawn on, dashed, past the points to the ends of the bottom where it
    /// reaches further (`xmin 0`: through the origin, or not). DESIGN.md §11.206.
    /// </summary>
    public List<string> Straight { get; init; } = [];
    public string? Title { get; init; }
    public string? XLabel { get; init; }
    public string? YLabel { get; init; }
    /// <summary>`xmin`, `ymin`: where an axis begins at most (null: where the numbers take it). XMin only along a column of numbers.</summary>
    public double? XMin { get; init; }
    public double? YMin { get; init; }
}

// What a book shows besides its tables: views and charts. Both are read off tables that are
// already calculated; neither calculates anything of its own, so neither can be wrong by itself.
public sealed partial class Workbook
{
    public List<ViewTable> Views { get; } = [];
    public List<Chart> Charts { get; } = [];

    /// <summary>The most marks along the bottom of a chart: more cannot be told apart, and are not drawn.</summary>
    public const int MostCategories = 500;

        /// <summary>
        /// The places of a chart given to one who reads it as numbers, and what is said of the rest. Of no more than
        /// `most`, all of them. Of more: the `most` of the largest numbers, in the chart's own order, for a chart is
        /// read for its shape, where it is high; with from where to where it runs and how many of the rest are nothing.
        /// (The first twenty of five hundred days were twenty days of nothing, and the one high day was not among
        /// them. DESIGN.md §11.162.)
        /// </summary>
        public static (List<int> Places, string? Said) ChartRead(Chart c, int most)
        {
            int count = c.Categories.Count;
            if (count <= most) return ([.. Enumerable.Range(0, count)], null);
            double Largest(int i) => c.Series.Max(s => Math.Abs(s.Values[i] ?? 0));
            var byLargest = Enumerable.Range(0, count).OrderByDescending(Largest).ThenBy(i => i).ToList();
            // Along days, times, months or numbers, what is left out is said where it stands, a line for each stretch
            // (ChartLines): so many of the largest that they and those lines are no more than `most`, and none of nothing (a
            // 0 is no "largest": it is said by the line of its stretch). One place alone
            // between two shown is shown, a line either way. (Twenty of thirty-two days were listed, and the day after
            // 11-12 was 11-25: that twelve days of nothing lay between was a note under the table. Soro-Lab r60,
            // DESIGN.md §11.294.)
            if (c.Run)
                for (int k = Math.Clamp(byLargest.Count(i => Largest(i) > 0), 1, most); k >= 1; k--)
                {
                    var some = byLargest.Take(k).ToHashSet();
                    for (int i = 1; i < count - 1; i++) if (!some.Contains(i) && some.Contains(i - 1) && some.Contains(i + 1)) some.Add(i);
                    if (!some.Contains(0) && some.Contains(1)) some.Add(0);
                    if (!some.Contains(count - 1) && some.Contains(count - 2)) some.Add(count - 1);
                    int stretches = Enumerable.Range(0, count).Count(i => !some.Contains(i) && (i == 0 || some.Contains(i - 1)));
                    if (some.Count + stretches > most && k > 1) continue;
                    double over = Enumerable.Range(0, count).Where(i => !some.Contains(i)).Select(Largest).DefaultIfEmpty(0).Max();
                    return ([.. some.Order()], some.Count == count ? null
                        : $"{some.Count} of {count:N0} {c.X} ({c.Categories[0]} to {c.Categories[^1]}), the largest; where `…` stands, so many are left out, {(over == 0 ? "all of them 0" : $"none of them over {over.ToString("#,##0.####", System.Globalization.CultureInfo.InvariantCulture)}")}");
                }
            var shown = byLargest.Take(most).Order().ToList();
            var kept = shown.ToHashSet();
            int nothing = Enumerable.Range(0, count).Count(i => !kept.Contains(i) && Largest(i) == 0);
            double next = Enumerable.Range(0, count).Where(i => !kept.Contains(i)).Max(Largest);
            string rest = nothing == count - most ? $"the other {count - most:N0} are 0"
                : $"{(nothing == 0 ? $"none of the other {count - most:N0}" : $"of the other {count - most:N0}, {nothing:N0} are 0 and none")} is over {next.ToString("#,##0.####", System.Globalization.CultureInfo.InvariantCulture)}";
            return (shown, $"the {most} largest of {count:N0} {c.X}, in their order ({c.Categories[0]} to {c.Categories[^1]}); {rest}");
        }

        /// <summary>
        /// A chart as lines of numbers, for one who reads it so: what is along the bottom, then each series, written by
        /// `number`; and what is said of those left out (ChartRead). Along what runs on (<see cref="Chart.Run"/>), each
        /// stretch left out is a line where it stands, `A … B (N)`: of a series, the number all N have, `≤` the largest
        /// where they differ (… where some are below 0), nothing where none has one.
        /// </summary>
        public static (List<string[]> Lines, string? Said) ChartLines(Chart c, int most, Func<double, string> number)
        {
            var (places, said) = ChartRead(c, most);
            var lines = new List<string[]>();
            void LeftOut(int from, int to)
            {
                if (!c.Run || said == null || from > to) return;
                lines.Add([$"{c.Categories[from]} … {c.Categories[to]} ({to - from + 1:N0})", .. c.Series.Select(s =>
                {
                    var among = s.Values[from..(to + 1)];
                    return among.All(v => v == null) ? "" : among.All(v => v == among[0]) ? number(among[0]!.Value)
                        : among.All(v => v is null or >= 0) ? "≤ " + number(among.Max(v => v ?? 0)) : "…";
                })]);
            }
            int next = 0;
            foreach (int i in places)
            {
                LeftOut(next, i - 1);
                lines.Add([c.Categories[i], .. c.Series.Select(s => s.Values[i] is { } v ? number(v) : "")]);
                next = i + 1;
            }
            LeftOut(next, c.Categories.Count - 1);
            return (lines, said);
        }

    // The unit of each chart, by its name: what quotes a chart in a text reads it.
    readonly Dictionary<string, Calc> _drawn = [];

    void Show()
    {
        var taken = new HashSet<string>(_tables.Keys);
        // Each a unit of the book (DESIGN.md §11.27): what it says of its table, and the rows and the columns of it. A chart
        // split `by` a column, or a view, goes through every row: a word of a page typed did that again. (Its cells are
        // asked for as they are, which notes nothing: every column of the table is noted, the few of a pivot.)
        foreach (var d in Decl.Views)
            if (Named(d.Name, d.At, taken) && Source(d.Source, d.At) is { } t
                && Made(new LeafKey("view", d.Name, t.Key), new Green(d.At, d.Across, string.Join("\u001f", d.Show), d.Note, d.Stripes, AsShown), () => { Note(t.Rows); Listed(FactKey.Columns, t); Listed(FactKey.Keys, t); foreach (var c in t.Columns) Note(t, c); return View(d, t); }) is { } view)
                Views.Add(view);
        foreach (var d in Decl.Charts)
            if (Named(d.Name, d.At, taken) && Source(d.Source, d.At) is { } t
                // (All it says under it: a title changed, or the column a line is drawn of, left the chart of the version before.)
                // (And whether it says its kind and its columns at all, which a finding is of: `kind bar` taken out left
                // the kind what it was, bars, and the chart of the version before, with no word that it says none. So with
                // the bins of a histogram, the bars of how far off, and the axes in powers of ten. Random edits, number
                // 1975; DESIGN.md §11.501.)
                && Made(new LeafKey("chart", d.Name, t.Key), new Green(d.At, d.Kind, d.Colors ?? Decl.Colors, d.Style ?? Decl.Style, string.Join("\u001f", d.Values), d.By, d.X, d.Note, AsShown,
                        string.Join("\u001f", d.Lines), string.Join("\u001f", d.Fits), d.Title, d.XLabel, d.YLabel, d.XMin, d.YMin, string.Join("\u001f", d.Legend),
                        d.KindAt != null, d.YSaid, d.Bins, d.BinsUnit, string.Join("\u001f", d.Errors), d.XLog, d.YLog),
                    () => { Note(t.Rows); Listed(FactKey.Columns, t); Listed(FactKey.Keys, t); foreach (var c in t.Columns) Note(t, c); return Draw(d, t); }) is { } chart)
            {
                Charts.Add(chart);
                if (_units.GetValueOrDefault(new LeafKey("chart", d.Name, t.Key)) is { } unit) _drawn[d.Name] = unit;
            }
    }

    bool Named(string name, Statement? line, HashSet<string> taken)
    {
        if (taken.Add(name) && !_values.ContainsKey(name) && !_fits.Has(name)) return true;
        Error("SR203", $"the name '{name}' is used twice: a table, a pivot, a fit, a view, a chart and a value each need a name of their own", line);
        return false;
    }

    TableData? Source(string name, Statement? line)
    {
        if (FindTable(name) is { } t) return t;
        Error("SR201", $"unknown table '{name}' (tables: {TableNames()})", line);
        return null;
    }

    Column? ColumnOf(TableData t, string name, Statement? line)
    {
        if (t.Find(name) is { } c) return c;
        Error("SR201", $"unknown column '{name}' in '{t.Name}' (columns: {ColumnNames(t, name)})", line, t.Name);
        return null;
    }

    // The values a column holds, each once: numbers by size, dates and months by time, anything else as it first comes.
    List<(string Key, Value Value)> Distinct(TableData t, Column c)
    {
        var seen = new Dictionary<string, Value>();
        for (int r = 0; r < t.RowCount; r++)
        {
            var v = GetCell(t, r, c);
            seen.TryAdd(Identity(v), v);
        }
        var all = seen.Select(s => (s.Key, s.Value)).ToList();
        if (all.All(a => a.Value is NumberValue)) return [.. all.OrderBy(a => ((NumberValue)a.Value).N)];
        if (all.All(a => a.Value is DateValue or DateTimeValue or MonthValue)) return [.. all.OrderBy(a => a.Key, StringComparer.Ordinal)];
        return all;
    }

    ViewTable? View(ViewDecl d, TableData t)
    {
        if (d.Across == null || d.Show.Count == 0)
        {
            Error("SR110", "a view needs `across COLUMN` and `show COLUMN, …` under it", d.At);
            return null;
        }
        var across = ColumnOf(t, d.Across, d.At);
        var shown = d.Show.Select(s => ColumnOf(t, s, d.At)).ToList();
        if (across == null || shown.Contains(null)) return null;
        // What is left of the key names a row of the view; with the value across, it names one row of the table.
        if (!t.Keys.Contains(across) || t.Keys.Count < 2)
        {
            Error("SR230", $"a view goes across a key column, and what is left of the key names its rows: '{d.Across}' is not {(t.Keys.Count == 0 ? $"that ('{t.Name}' has no key)" : $"one of two or more key columns of '{t.Name}' (key: {string.Join(", ", t.Keys.Select(k => k.Name))})")}", d.At, t.Name);
            return null;
        }

        var rowKeys = t.Keys.Where(k => k != across).ToList();
        var over = Distinct(t, across);
        var place = over.Select((o, i) => (o.Key, i)).ToDictionary(o => o.Key, o => o.i);
        var rows = new List<string[]>();
        var plain = new List<string[]>();
        var rowOf = new Dictionary<string, (string[] Shown, string[] Plain)>();
        int width = rowKeys.Count + over.Count * shown.Count;
        for (int r = 0; r < t.RowCount; r++)
        {
            var keys = rowKeys.Select(k => GetCell(t, r, k)).ToList();
            var id = Identity(keys);
            if (!rowOf.TryGetValue(id, out var both))
            {
                rowOf[id] = both = (new string[width], new string[width]);
                Array.Fill(both.Shown, "");
                Array.Fill(both.Plain, "");
                for (int k = 0; k < keys.Count; k++) (both.Shown[k], both.Plain[k]) = (Shown(t, keys[k], rowKeys[k]), Exported(t, keys[k], rowKeys[k], Plain(keys[k])));
                rows.Add(both.Shown);
                plain.Add(both.Plain);
            }
            var row = both.Shown;
            int at = rowKeys.Count + place[Identity(GetCell(t, r, across))] * shown.Count;
            for (int s = 0; s < shown.Count; s++)
            {
                var cell = GetCell(t, r, shown[s]!);
                (row[at + s], both.Plain[at + s]) = (Shown(t, cell, shown[s]!), Exported(t, cell, shown[s]!, Plain(cell)));
            }
        }

        // One name for each column: the value across, and the column shown when there is more than one.
        var names = rowKeys.Select(k => k.Name).ToList();
        var right = rowKeys.Select(_ => false).ToList();
        foreach (var (_, value) in over)
            foreach (var column in shown)
            {
                names.Add(shown.Count == 1 ? Shown(t, value, across) : $"{Shown(t, value, across)} {column!.Name}");
                // Numbers line up on the right: told by what the column holds (a calculated column has no declared type).
                right.Add(Enumerable.Range(0, t.RowCount).Select(r => GetCell(t, r, column!)).FirstOrDefault(v => v is not EmptyValue) is NumberValue);
            }
        var view = new ViewTable(d.Name, d.At, t.Name, d.Note, names, right, rowKeys.Count, rows) { Stripes = d.Stripes };
        view.Plain.AddRange(plain);
        return view;
    }

    static double? Number(Value v) => v is NumberValue n ? (double)(n.Percent ? n.N * 100 : n.N) : null;

    /// <summary>
    /// Where a day, a time or a month is along the bottom of a chart (see <see cref="Chart.Time"/>): a day and a time in days
    /// from 0001-01-01 (a time a part of its day), a month in months from the year 0.
    /// </summary>
    public static double? TimePlace(Value v) => v switch
    {
        DateValue d => d.D.DayNumber,
        DateTimeValue t => t.T.Ticks / (double)TimeSpan.TicksPerDay,
        MonthValue m => m.Year * 12 + m.Month - 1,
        _ => null,
    };

    Chart? Draw(ChartDecl d, TableData t)
    {
        var by = d.By == null ? null : ColumnOf(t, d.By, d.At);
        var x = d.X == null ? null : ColumnOf(t, d.X, d.At);
        // (Without `y`: every column of numbers the table shows, but its keys and what goes along the bottom, as a pivot of
        // counts is drawn whole. DESIGN.md §11.114.)
        // (A column a scatter draws as a line is drawn: one of `y`, said there or not.)
        var named = d.Values.Count > 0 && !d.Every ? d.Values.Concat(d.Lines.Where(l => !d.Values.Contains(l))).ToList() : [];
        if (d.Lines.Count > 0 && d.Kind != "scatter")
            // (`line タイムアウト` for a chart of lines: a kind and what it draws on one line. Said as two: DESIGN.md §11.110.)
            Error("SR233", d.KindAt == null
                ? $"the kind and the columns are two lines under a chart: `kind line`, then `y {string.Join(", ", d.Lines)}` (`line COLUMN` alone is of a `kind scatter`: the columns it draws as a line through its points)"
                : $"`line {string.Join(", ", d.Lines)}` is of a `kind scatter` (the columns it draws as a line through its points): a chart of lines is `kind line`, its columns under `y`", d.At, t.Name);
        if (d.Lines.Count > 0 && d.Values.Count == 0)
            Error("SR233", $"a scatter with `line {string.Join(", ", d.Lines)}` names its points too: `y COLUMN, …`", d.At, t.Name);
        // What a chart draws is said, its kind and its columns. (Without `kind` it was bars, and without `y` every column
        // of numbers the table shows: a column added to the table was one more series, without a word, and which chart
        // a reader was given was told by what was left out. DESIGN.md §11.491; §11.114 said the other.)
        if (d.KindAt == null)
            Error("SR233", $"the chart '{d.Name}' says what it draws, on a line under it: `kind bar` (or {string.Join(", ", ChartDecl.Kinds.Where(k => k != "bar"))})", d.At, t.Name);
        if (d.Values.Count == 0 && d.Lines.Count == 0 && !d.YSaid)
        {
            var found = t.Columns.Where(c => c != by && c != x && !t.Keys.Contains(c) && Lexer.IsName(c.Name) && Enumerable.Range(0, t.RowCount).Select(r => GetCell(t, r, c)).FirstOrDefault(v => v is not EmptyValue) is NumberValue).Select(c => c.Name).ToList();
            Error("SR233", $"the chart '{d.Name}' names the columns it draws, on a line under it: `y {(found.Count > 0 ? string.Join(", ", found.Take(6)) + (found.Count > 6 ? ", …" : "") : "COLUMN, …")}`{(found.Count > 0 ? $" (the columns of numbers '{t.Name}' has)" : $" ('{t.Name}' has no column of numbers a name can say)")}; or `y *`, every column of numbers it shows (of a pivot spread `across`: whatever columns the data makes)", d.At, t.Name);
        }
        if (d.KindAt == null || d.Values.Count == 0) return null;
        var values = !d.Every ? named.Select(v => ColumnOf(t, v, d.At)).ToList()
            : t.Columns.Where(c => c != by && c != x && !t.Keys.Contains(c) && Enumerable.Range(0, t.RowCount).Select(r => GetCell(t, r, c)).FirstOrDefault(v => v is not EmptyValue) is NumberValue).Cast<Column?>().ToList();
        if (values.Count == 0)
        {
            // (None, for those it has are in error: said at their lines, and this is what they leave. `col amount = qty *
            // price + qty` was SR302 and, at the chart of a pivot of its sums, this too. DESIGN.md §11.534.)
            if (!t.Columns.Any(c => c != by && c != x && !t.Keys.Contains(c) && Enumerable.Range(0, t.RowCount).Any(r => GetCell(t, r, c) is ErrorValue)))
                Error("SR233", $"'{t.Name}' has no column of numbers for `y *` to draw", d.At, t.Name);
            return null;
        }
        if (values.Contains(null) || (d.By != null && by == null) || (d.X != null && x == null)) return null;
        if (by != null && values.Count > 1)
        {
            Error("SR231", $"a chart split `by {d.By}` draws one column, a line or a set of bars for each value of '{d.By}': it has {values.Count} ({string.Join(", ", values.Select(v => v!.Name))})", d.At, t.Name);
            return null;
        }

        // A pie is the parts of one whole: one column, a slice for each row.
        if (d.Kind == "pie" && (values.Count > 1 || by != null))
        {
            Error("SR233", $"a pie is of one column, a slice for each row: write one `y COLUMN`, and no `by`{(values.Count > 1 ? $" (it has {values.Count}: {string.Join(", ", values.Select(v => v!.Name))}; `kind stack` draws several as parts of a bar)" : " (`kind stack` draws what is split by a column)")}", d.At, t.Name);
            return null;
        }

        // `error`: a column of how far each value may be off, for each of `y` (DESIGN.md §11.243).
        var errorColumns = d.Errors.Select(e => ColumnOf(t, e, d.At)).ToList();
        if (errorColumns.Contains(null)) return null;
        bool erring = false;
        if (d.Errors.Count > 0)
        {
            int wanted = by != null ? 1 : d.Values.Count;
            if (d.Kind is not ("bar" or "line" or "scatter"))
                Error("SR233", $"`error` is of a `kind bar`, `line` or `scatter` (a bar through each value, as far as it may be off): the chart '{d.Name}' is `kind {d.Kind}`", d.At, t.Name);
            else if (d.Errors.Count != wanted)
                Error("SR233", $"`error` names {d.Errors.Count} and the chart '{d.Name}' draws {(d.Every ? "the columns it finds (name them, `y COLUMN, …`)" : $"{wanted} of `y` ({(by != null ? d.Values[0] : string.Join(", ", d.Values))})")}: a column of how far each may be off, for each of `y`, in its order", d.At, t.Name);
            else
            {
                erring = true;
                var listed = Listed(t);
                string UnitOf(NumberValue n) => n.Percent ? "%" : n.Unit.IsAny ? "" : n.Unit.ToString();
                for (int k = 0; k < errorColumns.Count && erring; k++)
                {
                    var value = listed.Select(r => GetCell(t, r, values[k]!)).OfType<NumberValue>().FirstOrDefault();
                    var error = listed.Select(r => GetCell(t, r, errorColumns[k]!)).OfType<NumberValue>().FirstOrDefault();
                    if (value != null && error != null && UnitOf(value) != UnitOf(error))
                    {
                        Error("SR233", $"the error '{errorColumns[k]!.Name}' is in {(UnitOf(error) is { Length: > 0 } eu ? eu : "numbers")} and '{values[k]!.Name}' in {(UnitOf(value) is { Length: > 0 } vu ? vu : "numbers")}: an error is in what its value is (`x in UNIT` makes it so)", d.At, t.Name);
                        erring = false;
                    }
                }
            }
        }
        if (!erring) errorColumns = [];
        var errors = new List<double?[]?>();
        // `xlog`, `ylog`: of lines and points (bars and areas stand on 0, which a side in powers of ten has not).
        if ((d.XLog || d.YLog) && d.Kind is not ("line" or "scatter"))
            Error("SR233", $"`{(d.YLog ? "ylog" : "xlog")}` is of a `kind line` or `scatter`: {(d.Kind == "hist" ? "a histogram's bins are of one width" : "bars and areas stand on 0, which an axis in powers of ten has not")}", d.At, t.Name);
        if (d.YLog && d.YMin is <= 0) Error("SR233", $"`ymin {d.YMin}` on a side in powers of ten (`ylog`): it begins above 0, `ymin 0.1`", d.At, t.Name);
        if (d.XLog && d.XMin is <= 0) Error("SR233", $"`xmin {d.XMin}` on a bottom in powers of ten (`xlog`): it begins above 0, `xmin 0.1`", d.At, t.Name);

        if (d.Kind == "hist") return Histogram(d, t, values!, by);
        if (d.Bins != null)
            Error("SR233", $"`bins` is of a `kind hist` (how wide each bin of it is): the chart '{d.Name}' is `kind {d.Kind}`", d.At, t.Name);

        // Along the bottom: the column named, else what the key says a row is (without the column the chart is split by).
        var along = x != null ? [x] : t.Keys.Where(k => k != by).ToList();
        if (along.Count == 0) along = [.. t.Columns.Where(c => c != by && !values.Contains(c)).Take(1)];
        if (along.Count == 0)
        {
            Error("SR232", $"the chart has nothing to put along the bottom: name a column with `x COLUMN`", d.At, t.Name);
            return null;
        }
        string Label(int row) => string.Join(" / ", along.Select(c => Format(GetCell(t, row, c))));
        // (As it is drawn: what is masked is hidden, and two places of one name there stay two.)
        string LabelDrawn(int row) => string.Join(" / ", along.Select(c => Shown(t, row, c)));

        // The rows as the table lists them: a pivot's `sort` and `top` (its bars stood in the order of its groups while its
        // grid listed them by its sort), and none of the combinations no row stands behind.
        var rows = Listed(t);
        var categories = new List<string>();
        var series = new List<ChartSeries>();
        // Lines and points over one column of numbers: each place where its number is (0, 0.5, 1, 2, 3, 4 were drawn one
        // beside the next, and a straight line bent at 1). Soro-Lab F0020, DESIGN.md §11.186.
        // So too over days, times and months: where each is in time (a day left out of a log was no gap, and the line ran
        // on as if it were the next). DESIGN.md §11.241.
        var one = along.Count == 1 && !rows.Take(1).Any(r => Shown(t, r, along[0]) == Masked)
            ? rows.Select(r => GetCell(t, r, along[0])).Where(v => v is not EmptyValue).ToList() : [];
        // (Whether what is along the bottom runs on, of any kind of chart: see Chart.Run.)
        bool run = one.Count > 0 && (one.All(v => v is DateValue or DateTimeValue) || one.All(v => v is MonthValue) || one.All(v => v is NumberValue));
        var there = d.Kind is "line" or "area" or "scatter" ? one : [];
        string? time = there.Count == 0 ? null
            : there.All(v => v is DateValue or DateTimeValue) ? "day"
            : there.All(v => v is MonthValue) ? "month" : null;
        bool measured = there.Count > 0 && (time != null || there.All(v => v is NumberValue));
        var places = measured ? new List<double?>() : null;
        // (The numbers themselves, for the line of a fit: a place is where a number is drawn, a percentage a hundred times it.)
        var numbers = measured && time == null ? new List<decimal?>() : null;
        double? Place(Value v) => time == null ? Number(v) : TimePlace(v);
        if (by == null)
        {
            var drawn = rows.Take(MostCategories).ToList();
            foreach (int r in drawn) categories.Add(LabelDrawn(r));
            if (places != null) foreach (int r in drawn) { places.Add(Place(GetCell(t, r, along[0]))); numbers?.Add((GetCell(t, r, along[0]) as NumberValue)?.N); }
            foreach (var c in values) series.Add(new ChartSeries(c!.Name, [.. drawn.Select(r => Number(GetCell(t, r, c)))]));
            foreach (var e in errorColumns) errors.Add([.. drawn.Select(r => Number(GetCell(t, r, e!)) is { } n ? Math.Abs(n) : (double?)null)]);
            if (rows.Count > drawn.Count)
            {
                // (What is left out, by its largest number and where that is: a chart cut before its one high day
                // was a chart of nothing, and "the first 500 are drawn" did not say so.)
                (double Most, int Row) Largest(IEnumerable<int> of)
                {
                    (double, int) most = (0, -1);
                    foreach (int r in of)
                        foreach (var c in values)
                            if (Math.Abs(Number(GetCell(t, r, c!)) ?? 0) is var n && (most.Item2 < 0 || n > most.Item1)) most = (n, r);
                    return most;
                }
                var (inside, _) = Largest(drawn);
                var (outside, at) = Largest(rows.Skip(drawn.Count));
                TooMany(d, rows.Count, LabelDrawn(drawn[0]), LabelDrawn(drawn[^1]), inside, outside, at >= 0 ? LabelDrawn(at) : "");
            }
        }
        else
        {
            // One place along the bottom for each label, in the order they come (a table is in the order its rows are);
            // one series for each value of the column the chart is split by.
            var place = new Dictionary<string, int>();
            var names = new List<string>();
            foreach (int r in rows)
                if (place.TryAdd(Label(r), place.Count))
                {
                    names.Add(LabelDrawn(r));
                    if (places != null && places.Count < MostCategories) { places.Add(Place(GetCell(t, r, along[0]))); numbers?.Add((GetCell(t, r, along[0]) as NumberValue)?.N); }
                }
            categories.AddRange(names.Take(MostCategories));
            var each = Distinct(t, by);
            var lines = each.ToDictionary(e => e.Key, _ => new double?[categories.Count]);
            var offs = errorColumns.Count > 0 ? each.ToDictionary(e => e.Key, _ => new double?[categories.Count]) : null;
            double inside = 0, outside = 0;
            string where = "";
            foreach (int r in rows)
            {
                int at = place[Label(r)];
                double n = Math.Abs(Number(GetCell(t, r, values[0]!)) ?? 0);
                if (at < categories.Count)
                {
                    lines[Identity(GetCell(t, r, by))][at] = Number(GetCell(t, r, values[0]!));
                    if (offs != null) offs[Identity(GetCell(t, r, by))][at] = Number(GetCell(t, r, errorColumns[0]!)) is { } off ? Math.Abs(off) : null;
                    inside = Math.Max(inside, n);
                }
                else if (n > outside || where.Length == 0) (outside, where) = (n, names[at]);
            }
            if (place.Count > MostCategories) TooMany(d, place.Count, categories[0], categories[^1], inside, outside, where);
            foreach (var (key, value) in each) { series.Add(new ChartSeries(Shown(t, value, by), lines[key])); if (offs != null) errors.Add(offs[key]); }
        }

        // Along a column of numbers, the unit is said once, by the axis (`L / m`), not at every mark (`0.2 m`, `0.3 m`, …):
        // what it says when `xlabel` says nothing. Soro-Lab F0044, DESIGN.md §11.189.
        string? xLabel = d.XLabel;
        if (numbers != null && rows.Select(r => GetCell(t, r, along[0])).OfType<NumberValue>().FirstOrDefault() is { Percent: false, Unit: { IsNone: false, IsAny: false } alongUnit })
        {
            string suffix = " " + alongUnit;
            for (int i = 0; i < categories.Count; i++) if (categories[i].EndsWith(suffix, StringComparison.Ordinal)) categories[i] = categories[i][..^suffix.Length];
            xLabel ??= $"{along[0].Name} / {alongUnit}";
        }

        // The unit of the numbers drawn: that of the first of them (a calculated column has no declared type to ask).
        var first = rows.Select(r => GetCell(t, r, values[0]!)).OfType<NumberValue>().FirstOrDefault();
        var unit = first == null ? "" : first.Percent ? "%" : first.Unit.ToString();

        // `fit 検量線`: the line of a fit through the points, its y at each place along the bottom (DESIGN.md §11.188).
        var lined = d.Lines.ToList();
        var straight = new List<string>();
        foreach (var name in d.Fits)
        {
            // (Looked for as a formula looks for a name: a fit written after makes the chart again.)
            if (!_fits.TryGetValue(name, out var slot))
            {
                Error("SR201", $"unknown fit '{name}' under the chart '{d.Name}'{(_fits.Count > 0 ? $" (fits: {string.Join(", ", _fits.Keys)})" : ": a fit is written at the margin, `fit NAME from TABLE`, with `y` and `x` under it")}{(t.Find(name) != null ? $"; a column drawn as a line is `line {name}`" : "")}", d.At, t.Name);
                continue;
            }
            // (One that could not be made says so at its own line.)
            if (ReadFit(slot) is not ({ } fit, null)) continue;
            if (d.Kind != "scatter" || numbers == null)
            {
                Error("SR233", $"`fit {name}` is of a `kind scatter` over a column of numbers (`x {fit.X}`): the line of the fit through the points", d.At, t.Name);
                continue;
            }
            if (fit.Source != t.Name || fit.X.Trim() != along[0].Name)
            {
                Error("SR233", $"the fit '{name}' is of `x {fit.X}` of '{fit.Source}', and the chart is over '{along[0].Name}' of '{t.Name}': the line of a fit is drawn over its own x, in a chart of its own table"
                    + (fit.Source == t.Name && t.Find(fit.X.Trim()) == null ? $" (a formula there is given a column: col NAME = {fit.X}, then `x NAME` under both)" : ""), d.At, t.Name);
                continue;
            }
            decimal times = first is { Percent: true } ? 100 : 1;
            double?[] Along(FitLine line) => [.. numbers.Select(x => x is { } at && line.Wrong == null ? (double?)(double)((line.Slope * at + line.Intercept) * times) : null)];
            if (fit.By.Count == 0)
            {
                series.Add(new ChartSeries(name, Along(fit.Lines[0])));
                lined.Add(name);
                straight.Add(name);
            }
            else if (by == null || fit.By.Count != 1 || fit.By[0] != by.Name)
                Error("SR233", $"the fit '{name}' is a line for each value of {string.Join(", ", fit.By)}: the chart is split the same way, `by {fit.By[0]}`{(fit.By.Count > 1 ? " (a chart is split by one column)" : "")}", d.At, t.Name);
            else
                foreach (var line in fit.Lines)
                {
                    string said = $"{Shown(t, line.By[0], by)} ({name})";
                    series.Add(new ChartSeries(said, Along(line)));
                    lined.Add(said);
                    straight.Add(said);
                }
        }
        // `legend`: each thing drawn called so, in the order drawn. More names than things, or fewer, is said: the
        // names would stand by the wrong lines. (Soro-Lab F0044.)
        if (d.Legend.Count > 0)
        {
            if (d.Legend.Count != series.Count)
                Error("SR233", $"`legend` names {d.Legend.Count} and the chart '{d.Name}' draws {series.Count} ({string.Join(", ", series.Select(s => s.Name))}): one name for each, in that order", d.At, t.Name);
            else
            {
                lined = [.. lined.Select(l => d.Legend[series.FindIndex(s => s.Name == l)])];
                straight = [.. straight.Select(l => d.Legend[series.FindIndex(s => s.Name == l)])];
                series = [.. series.Select((s, i) => s with { Name = d.Legend[i] })];
            }
        }
        if (d.XLog && numbers == null && d.Kind is "line" or "scatter")
            Error("SR233", $"`xlog` is of a chart along a column of numbers (`x` a column of numbers): along '{string.Join(" / ", along.Select(c => c.Name))}' {(time != null ? "each is drawn where it is in time" : "each is drawn beside the next")}", d.At, t.Name);
        bool xLog = d.XLog && numbers != null && d.Kind is "line" or "scatter", yLog = d.YLog && d.Kind is "line" or "scatter";
        // (What a side in powers of ten cannot show, 0 and less, is not drawn: said, with how many.)
        int below = yLog ? series.Where(s => !straight.Contains(s.Name)).Sum(s => s.Values.Count(v => v <= 0)) : 0, left = xLog ? places!.Count(p => p <= 0) : 0;
        if (below + left > 0)
            Say(new Diagnostic("SR233", Severity.Warning, $"the chart '{d.Name}' is in powers of ten ({(yLog && below > 0 ? "ylog" : "xlog")}), where 0 and less are not: {(below > 0 ? $"{below} value{(below == 1 ? "" : "s")} of {string.Join(", ", values.Select(c => c!.Name))}" : "")}{(below > 0 && left > 0 ? " and " : "")}{(left > 0 ? $"{left} row{(left == 1 ? "" : "s")} along '{along[0].Name}'" : "")} not drawn", 0, t.Name), d.At);
        // (A pie is the parts of one whole: what is below 0 is a part of none, and has no slice. Said, with how many and
        // the first. A part of 0 is a part of nothing, and is as it is. DESIGN.md §11.491.)
        if (d.Kind == "pie" && series.Count == 1)
        {
            var parts = series[0].Values;
            var under = Enumerable.Range(0, parts.Length).Where(i => parts[i] < 0).ToList();
            if (under.Count > 0)
                Say(new Diagnostic("SR233", Severity.Warning, $"the pie '{d.Name}' has no slice for what is below 0: {under.Count} of '{values[0]!.Name}' ({categories[under[0]]}: {parts[under[0]]:0.####}{(under.Count > 1 ? ", …" : "")}). The parts of a whole are 0 or more: `kind bar` shows what is below 0", 0, t.Name), d.At);
            else if (parts.Length > 0 && !parts.Any(p => p > 0))
                Say(new Diagnostic("SR233", Severity.Warning, $"the pie '{d.Name}' has nothing to draw: no '{values[0]!.Name}' is more than 0", 0, t.Name), d.At);
        }
        if (d.XMin != null && numbers == null)
            Error("SR233", $"`xmin` is of a chart along a column of numbers (a line, an area or a scatter, `x` a column of numbers): along '{string.Join(" / ", along.Select(c => c.Name))}' {(time != null ? "each is drawn where it is in time, from the first to the last" : "each is drawn beside the next")}", d.At, t.Name);
        return new Chart(d.Name, d.At, t.Name, d.Note, d.Kind, string.Join(" / ", along.Select(c => c.Name)), categories, series, unit)
        {
            Colors = d.Colors ?? Decl.Colors ?? ChartLooks.Standard, Style = d.Style ?? Decl.Style ?? ChartLooks.Standard,
            Places = places?.ToArray(), Time = time, Run = run, Errors = errors.Count > 0 ? errors : null, XLog = xLog, YLog = yLog, Lined = lined, Straight = straight, Title = d.Title, XLabel = xLabel, YLabel = d.YLabel,
            XMin = numbers != null && d.XMin is { } xMin ? (double)xMin : null, YMin = d.YMin is { } yMin ? (double)yMin : null,
        };
    }

    // `kind hist`: how many rows have a value of `y` in each bin, the bins of one width side by side from the least value
    // to the most (a bin of none is a bin of 0). A bin begins at a whole number of widths, as `floor(値, WIDTH)` cuts:
    // [0.90, 0.95) holds 0.90 and not 0.95. Of several columns, or `by`, a set of bars of each. DESIGN.md §11.242.
    Chart? Histogram(ChartDecl d, TableData t, List<Column?> values, Column? by)
    {
        if (d.X != null)
        {
            Error("SR233", $"a histogram counts the values of `y` in bins along the bottom, and has no `x` (how wide a bin is: `bins WIDTH`)", d.At, t.Name);
            return null;
        }
        var rows = Listed(t);
        // Each value as a number of the axis: a number in its unit (a percentage in %), a length of time in seconds
        // (a number of seconds and a length of time are one thing: DESIGN.md §11.187).
        string? unit = null;
        var each = by != null ? Distinct(t, by) : null;
        var slot = each?.Select((e, i) => (e.Key, i)).ToDictionary(p => p.Key, p => p.i);
        var read = new List<(int Series, decimal At)>();
        foreach (int r in rows)
            for (int k = 0; k < values.Count; k++)
            {
                var v = GetCell(t, r, values[k]!);
                (decimal At, string Unit)? n = v switch
                {
                    NumberValue num => (num.Percent ? num.N * 100 : num.N, num.Percent ? "%" : num.Unit.IsAny ? "" : num.Unit.ToString()),
                    SpanValue span => ((decimal)span.S.Ticks / TimeSpan.TicksPerSecond, "s"),
                    _ => null,
                };
                if (v is EmptyValue or ErrorValue) continue;
                if (n is not { } got)
                {
                    Error("SR233", $"a histogram counts numbers and lengths of time: '{values[k]!.Name}' of {RowLabel(t, r)} is {Format(v)}", d.At, t.Name);
                    return null;
                }
                if (unit != null && unit != got.Unit)
                {
                    Error("SR233", $"a histogram counts values of one unit along its bottom: '{values[k]!.Name}' holds {(got.Unit.Length == 0 ? "numbers" : got.Unit)} and {(unit.Length == 0 ? "numbers" : unit)} (`x in UNIT` makes them one)", d.At, t.Name);
                    return null;
                }
                unit = got.Unit;
                read.Add((by == null ? k : slot![Identity(GetCell(t, r, by))], got.At));
            }
        unit ??= "";
        // How wide a bin is: as `bins` says, in the unit of the values (a time in another unit of time is turned to it).
        decimal width;
        if (d.Bins is { } said)
        {
            width = said;
            if (d.BinsUnit.Length > 0 && d.BinsUnit != unit)
            {
                if (SpanSeconds(d.BinsUnit) is { } from && SpanSeconds(unit) is { } to) width = said * from / to;
                else
                {
                    Error("SR233", $"`bins {said}{d.BinsUnit}` is not in what '{string.Join(", ", values.Select(c => c!.Name))}' {(read.Count == 0 ? "is" : $"holds ({(unit.Length == 0 ? "numbers" : unit)})")}: write the width in that", d.At, t.Name);
                    return null;
                }
            }
        }
        else
        {
            // (None said: about as many bins as Sturges's rule gives, 1, 2 or 5 times a power of ten wide.)
            double least = read.Count == 0 ? 0 : (double)read.Min(p => p.At), most = read.Count == 0 ? 1 : (double)read.Max(p => p.At);
            double rough = (most - least) / (Math.Ceiling(Math.Log2(Math.Max(read.Count, 1))) + 1);
            if (rough <= 0) rough = Math.Max(Math.Abs(most), 1) / 10;
            double power = Math.Pow(10, Math.Floor(Math.Log10(rough)));
            width = OfDouble(new[] { 1, 2, 5, 10 }.Select(m => m * power).First(s => s >= rough * 0.999999));
        }
        long Bin(decimal at) => (long)Math.Floor(at / width);
        long first = read.Count == 0 ? 0 : Bin(read.Min(p => p.At)), last = read.Count == 0 ? 0 : Bin(read.Max(p => p.At));
        if (d.XMin is { } xMin) first = Math.Min(first, Bin(xMin));
        long count = last - first + 1;
        if (count > MostCategories)
        {
            Error("SR233", $"bins {Normal(width)}{unit} wide make {count:N0} bins of '{t.Name}': a histogram has at most {MostCategories} (a wider bin: `bins {Normal(width * (count / MostCategories + 1))}{unit}`)", d.At, t.Name);
            return null;
        }
        var names = by != null ? each!.Select(e => Shown(t, e.Value, by)).ToList() : values.Select(c => c!.Name).ToList();
        var counts = names.Select(_ => new double?[count]).ToList();
        foreach (var c in counts) Array.Fill(c, 0);
        foreach (var (s, at) in read) counts[s][Bin(at) - first]++;
        var edges = Enumerable.Range(0, (int)count + 1).Select(i => (first + i) * width).ToList();
        var categories = Enumerable.Range(0, (int)count).Select(i => $"{Normal(edges[i])}–{Normal(edges[i + 1])}").ToList();
        var series = names.Select((name, s) => new ChartSeries(name, counts[s])).ToList();
        if (d.Legend.Count > 0)
        {
            if (d.Legend.Count != series.Count)
                Error("SR233", $"`legend` names {d.Legend.Count} and the chart '{d.Name}' draws {series.Count} ({string.Join(", ", series.Select(s => s.Name))}): one name for each, in that order", d.At, t.Name);
            else series = [.. series.Select((s, i) => s with { Name = d.Legend[i] })];
        }
        string what = string.Join(", ", values.Select(c => c!.Name));
        string along = unit.Length > 0 ? $"{what} / {unit}" : what;
        return new Chart(d.Name, d.At, t.Name, d.Note, d.Kind, along, categories, series, "")
        {
            Colors = d.Colors ?? Decl.Colors ?? ChartLooks.Standard, Style = d.Style ?? Decl.Style ?? ChartLooks.Standard,
            Edges = [.. edges.Select(e => (double)e)], EdgeNames = [.. edges.Select(Normal)],
            Title = d.Title, XLabel = d.XLabel ?? along, YLabel = d.YLabel, YMin = d.YMin is { } yMin ? (double)yMin : null,
        };

        static string Normal(decimal v) => (v / 1.000000000000000000000000000000000m).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    // More places than are drawn. Said with what is drawn (from where to where) and what is not: where the largest
    // number of the chart is among those left out, it is a warning, for the chart then does not show what it is of
    // (987 days of a log, the first 500 drawn: every one of them but one was nothing, and the day of 1,117 was not
    // drawn). DESIGN.md §11.162.
    void TooMany(ChartDecl d, int count, string first, string last, double inside, double outside, string at)
    {
        string N(double n) => n.ToString("#,##0.####", System.Globalization.CultureInfo.InvariantCulture);
        bool missed = outside > inside;
        string left = missed
            ? $"The largest number of the chart is among the {count - MostCategories:N0} not drawn: {N(outside)} at {at}, and none of those drawn is over {N(inside)}. Draw fewer places that hold it: a `where` of the pivot for the time it is of, or rows of more each (a month, `.yearMonth`, where a day is drawn; without `every`, only the days that have rows)"
            : $"none of the {count - MostCategories:N0} not drawn is over {N(outside)} (the largest drawn is {N(inside)}); a pivot makes fewer of them";
        Say(new Diagnostic("SR901", missed ? Severity.Warning : Severity.Info, $"the chart '{d.Name}' has {count:N0} places along the bottom: the first {MostCategories} are drawn ({first} to {last}). {(missed ? left : char.ToUpperInvariant(left[0]) + left[1..])}", 0), d.At);
    }
}
