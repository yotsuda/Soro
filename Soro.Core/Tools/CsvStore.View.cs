using System.Globalization;
using Soro.Syntax;

namespace Soro;

/// <summary>What a column must hold for a row to be shown: see <see cref="CsvStore.Filter"/>.</summary>
/// <summary>
/// What a column must hold for a row to be shown: see <see cref="CsvStore.Filter"/>. With
/// <paramref name="Values"/>, the cell must also be one of them (as chosen from a list of what the column holds).
/// </summary>
public sealed record ColumnFilter(int Column, string Text, IReadOnlyList<string>? Values = null);

// Which rows are shown (a filter on columns) and where a text is (find). Both look at the whole
// file, so both read it in pieces, on all the processors, without making a tree of it.
public sealed partial class CsvStore
{
    ColumnFilter[] _filters = [];
    int[]? _view;       // the rows shown, when a filter is on

    /// <summary>The rows shown, each by its place in the file, in the order they are shown; null when it is every row as in the file. (For the tests.)</summary>
    internal IReadOnlyList<int>? ShownRows => _view;

    public bool IsFiltered => _view != null;

    /// <summary>How many rows are shown: all of them, or those the filter lets through.</summary>
    public int ShownCount => _view?.Length ?? RowCount;

    /// <summary>The row of the file that is shown at a place.</summary>
    public int Actual(int shown) => _view == null ? shown : _view[shown];

    /// <summary>The place a row of the file is shown at, or -1 when the filter hides it.</summary>
    public int ShownOf(int row)
    {
        if (_view == null) return row < RowCount ? row : -1;
        // In the file's order the rows shown are in order too; in another order each is looked for.
        int at = _sort == null ? Array.BinarySearch(_view, row) : Array.IndexOf(_view, row);
        return at >= 0 ? at : -1;
    }

    public IReadOnlyList<ColumnFilter> Filters => _filters;

    /// <summary>
    /// Shows only the rows whose columns hold what is asked of them (all of the filters must hold).
    /// A filter's text is one condition, or several: `a &amp; b` is both, `a | b` is either (with a
    /// blank on each side of the sign; `&amp;` binds closer). A condition:
    /// `/…/` is a regular expression the cell must match somewhere;
    /// plain text is "contains", upper and lower case alike; `=x` is exactly x,
    /// `!=x` is not x; `&gt;`, `&gt;=`, `&lt;`, `&lt;=` compare, as numbers when both are numbers
    /// and as text otherwise; `=` alone is an empty cell and `!=` alone one that is not empty;
    /// `top 10`, `bottom 10`, `top 10%`: the largest or smallest numbers of the column (of every
    /// row of the file; rows that tie with the last are in); `&gt;avg`, `&lt;avg` (also `&gt;=`,
    /// `&lt;=`): above or below the average of the column's numbers.
    /// No filters: every row is shown again.
    /// </summary>
    public void Filter(IReadOnlyList<ColumnFilter> filters)
    {
        var wanted = filters.Where(f => f.Column >= 0 && (f.Text.Trim().Length > 0 || f.Values != null)).ToArray();
        var view = View(wanted);       // a condition that cannot be read throws here: nothing is changed
        _filters = wanted;
        _view = view;
    }

    // ---- the order of the rows shown ----

    (int Column, bool Descending)? _sort;

    /// <summary>The column the rows shown are in the order of, if any.</summary>
    public (int Column, bool Descending)? Sorted => _sort;

    /// <summary>
    /// Shows the rows in the order of a column's values: numbers by size, then text by the
    /// alphabet (upper and lower case alike), and empty cells last; <paramref name="descending"/>
    /// turns numbers and text round, with text first, and leaves the empty cells last. Rows that
    /// are equal stay in the file's order. Null: the file's order again. It is the rows shown
    /// that are put in order: the file is not changed, and a row keeps the line number it has in it.
    /// </summary>
    public void Sort(int? column, bool descending = false)
    {
        _sort = column is { } c && c >= 0 ? (c, descending) : null;
        _view = View(_filters);
    }

    // The rows to show: those the filters hold for, in the order asked for. Null: every row, as in the file.
    int[]? View(ColumnFilter[] filters)
    {
        using var open = _file.Held();
        var rows = filters.Length == 0 ? null : Matching(filters);
        if (_sort is not { } sort) return rows;
        rows ??= [.. Enumerable.Range(0, RowCount)];

        // For each row: 0 a number, 1 text, 2 empty. What a cell holds is read into these as the file is gone over: a
        // number is kept as a number and its text is let go, and a text that many rows hold is kept once. (All the cells
        // of a column as texts would be a gigabyte for ten million rows.)
        var kind = new byte[RowCount];
        var number = new decimal[RowCount];
        var values = new string?[RowCount];
        {
            var parts = Parts();
            Parallel.For(0, parts.Count, i =>
            {
                var sorter = new Sorter(sort.Column, parts[i].Record - 1, kind, number, values);
                parts[i].Read(text => Scan(text, parts[i].Record, [sorter], [], _file.Delimiter));
            });
        }

        // The rows of each kind, in the file's order, are put in order by their own keys: a list of keys is sorted far
        // faster than rows that are compared by looking each one up (ten million rows: seconds apart).
        var counts = new int[3];
        foreach (int row in rows) counts[kind[row]]++;
        int[] numbered = new int[counts[0]], texts = new int[counts[1]], empty = new int[counts[2]];
        var at = new int[3];
        foreach (int row in rows) (kind[row] switch { 0 => numbered, 1 => texts, _ => empty })[at[kind[row]]++] = row;

        int turn = sort.Descending ? -1 : 1;
        // (A sort does not keep equal rows in order: the row itself is the last thing compared.)
        ParallelSort(numbered, (a, b) => turn * number[a].CompareTo(number[b]) is var by and not 0 ? by : a.CompareTo(b));

        // Texts by their place among the different texts there are (upper and lower case alike), when those are few
        // enough to put in order first; else by comparing them, row against row.
        if (Ranks(values, texts) is { } ranks) SortByKeys(ranks, texts, sort.Descending);
        else
        {
            // Many different texts (codes, dates and times, names): compared row against row. Comparing two texts letter
            // by letter, upper and lower case alike, is slow; so the first sixteen letters of each, when they are plain
            // (ASCII), are packed into two numbers in the order the comparison gives, and the texts themselves are looked
            // at only when those are equal or a text is not plain. (The order is the same either way.)
            int count = texts.Length;
            ulong[] high = new ulong[count], low = new ulong[count];
            var plain = new bool[count];
            Parallel.For(0, count, i =>
            {
                var text = values[texts[i]]!;
                ulong h = 0, l = 0;
                bool ascii = true;
                for (int k = 0; k < 16; k++)
                {
                    char c = k < text.Length ? text[k] : '\0';
                    if (c >= 128) { ascii = false; break; }
                    if (c is >= 'a' and <= 'z') c = (char)(c - 32);
                    if (k < 8) h = h << 8 | c; else l = l << 8 | c;
                }
                (high[i], low[i], plain[i]) = (h, l, ascii);
            });
            var compare = StringComparer.OrdinalIgnoreCase;
            var places = new int[count];
            for (int i = 0; i < count; i++) places[i] = i;
            ParallelSort(places, (a, b) =>
            {
                int by;
                if (plain[a] && plain[b] && (high[a] != high[b] || low[a] != low[b]))
                    by = high[a] != high[b] ? high[a].CompareTo(high[b]) : low[a].CompareTo(low[b]);
                else by = compare.Compare(values[texts[a]], values[texts[b]]);
                return by != 0 ? turn * by : texts[a].CompareTo(texts[b]);
            });
            var sorted = new int[count];
            for (int i = 0; i < count; i++) sorted[i] = texts[places[i]];
            texts = sorted;
        }

        // Numbers, then text, and the empty cells last; turned round, text comes before the numbers, the empty still last.
        return sort.Descending ? [.. texts, .. numbered, .. empty] : [.. numbered, .. texts, .. empty];
    }

    // Rows put in order by comparing them, on all the processors: the rows are cut into as many runs, each run is put
    // in order by itself, and the runs are put together two by two; two long runs are put together in pieces, each by a
    // processor of its own. (`compare` must never say two rows are equal.)
    static void ParallelSort(int[] rows, Comparison<int> compare)
    {
        int n = rows.Length, runs = Math.Min(Environment.ProcessorCount, 32);
        if (n < 100_000 || runs < 2) { Array.Sort(rows, compare); return; }
        var bounds = new int[runs + 1];
        for (int i = 0; i <= runs; i++) bounds[i] = (int)((long)n * i / runs);
        Parallel.For(0, runs, i => rows.AsSpan(bounds[i], bounds[i + 1] - bounds[i]).Sort(compare));
        MergeRuns(rows, bounds, compare);
    }

    /// <summary>
    /// Runs of rows each in order (between <paramref name="bounds"/>, from 0 to the end) put together two by two, on all
    /// the processors, into one run in order. (`compare` must never say two rows are equal.)
    /// </summary>
    internal static void MergeRuns(int[] rows, int[] bounds, Comparison<int> compare)
    {
        int n = rows.Length, runs = bounds.Length - 1;

        static void Merge(int[] source, int[] target, int a, int endA, int b, int endB, int at, Comparison<int> compare)
        {
            while (a < endA && b < endB) target[at++] = compare(source[a], source[b]) <= 0 ? source[a++] : source[b++];
            while (a < endA) target[at++] = source[a++];
            while (b < endB) target[at++] = source[b++];
        }

        int[] from = rows, to = new int[n];
        for (int width = 1; width < runs; width *= 2)
        {
            int[] source = from, target = to;
            int step = width * 2, merges = (runs + step - 1) / step, pieces = Math.Max(runs / merges, 1);
            Parallel.For(0, merges, k =>
            {
                int low = bounds[Math.Min(k * step, runs)], middle = bounds[Math.Min(k * step + width, runs)], high = bounds[Math.Min(k * step + step, runs)];
                if (pieces < 2 || high - low < 200_000 || middle == low || middle == high) { Merge(source, target, low, middle, middle, high, low, compare); return; }
                // The first run is cut into even pieces; each cut is where it falls in the second run: what lies before
                // the two cuts is all that comes before, so the pieces are put together apart from one another.
                int[] cutA = new int[pieces + 1], cutB = new int[pieces + 1];
                (cutA[0], cutB[0], cutA[pieces], cutB[pieces]) = (low, middle, middle, high);
                for (int i = 1; i < pieces; i++)
                {
                    int cut = cutA[i] = low + (int)((long)(middle - low) * i / pieces);
                    int first = middle, last = high;
                    while (first < last)
                    {
                        int half = first + (last - first) / 2;
                        if (compare(source[half], source[cut]) < 0) first = half + 1; else last = half;
                    }
                    cutB[i] = first;
                }
                Parallel.For(0, pieces, i => Merge(source, target, cutA[i], cutA[i + 1], cutB[i], cutB[i + 1], cutA[i] + cutB[i] - middle, compare));
            });
            (from, to) = (to, from);
        }
        if (!ReferenceEquals(from, rows)) Array.Copy(from, rows, rows.Length);
    }

    // Rows put in the order of their keys; rows whose keys are equal stay in the file's order (they come in that order).
    static void SortByKeys<TKey>(TKey[] keys, int[] rows, bool descending) where TKey : IComparable<TKey>
    {
        Array.Sort(keys, rows);
        if (descending) { Array.Reverse(keys); Array.Reverse(rows); }
        for (int i = 0; i < keys.Length;)
        {
            int j = i + 1;
            while (j < keys.Length && keys[j].CompareTo(keys[i]) == 0) j++;
            if (j - i > 1) Array.Sort(rows, i, j - i);
            i = j;
        }
    }

    // For each of some rows, the place of its text among the different texts of them all, in order (upper and lower
    // case alike: the same place). Null when there are too many different texts for that to be worth it.
    static int[]? Ranks(string?[] values, int[] rows)
    {
        const int Most = 4096;
        // A text is looked up as the very object first: the file was gone over in parts that each keep a text once.
        var known = new Dictionary<string, int>(ReferenceEqualityComparer.Instance);
        var different = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var ids = new int[rows.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            var text = values[rows[i]]!;
            if (!known.TryGetValue(text, out int id))
            {
                if (!different.TryGetValue(text, out id))
                {
                    if (different.Count >= Most) return null;
                    different[text] = id = different.Count;
                }
                if (known.Count < 1_000_000) known[text] = id;
            }
            ids[i] = id;
        }
        var ordered = different.Keys.ToArray();
        var order = different.Values.ToArray();
        Array.Sort(ordered, order, StringComparer.OrdinalIgnoreCase);
        var rank = new int[order.Length];
        for (int place = 0; place < order.Length; place++) rank[order[place]] = place;
        for (int i = 0; i < ids.Length; i++) ids[i] = rank[ids[i]];
        return ids;
    }

    // Not a test: notes what a column holds in each row, to sort by: whether it is a number, the number, or the text.
    sealed class Sorter(int column, int row, byte[] kind, decimal[] number, string?[] values) : Test(new ColumnFilter(column, ""))
    {
        // The texts seen so far, each once: a column of names or kinds holds the same few over and over.
        readonly Dictionary<string, string> _seen = new(StringComparer.Ordinal);
        const int MostSeen = 100_000;

        public override bool Holds(ReadOnlySpan<char> field)
        {
            var value = Value(field);
            if (value.Length == 0) kind[row] = 2;
            else if (Number(value) is { } n) { kind[row] = 0; number[row] = n; }
            else
            {
                kind[row] = 1;
                var lookup = _seen.GetAlternateLookup<ReadOnlySpan<char>>();
                if (!lookup.TryGetValue(value, out var text))
                {
                    text = value.ToString();
                    if (_seen.Count < MostSeen) _seen[text] = text;
                }
                values[row] = text;
            }
            row++;
            return true;
        }
    }

    // Not a test: keeps what a column holds, row after row.
    sealed class Keeper(int column, List<string> values) : Test(new ColumnFilter(column, ""))
    {
        public List<string> Values => values;

        public override bool Holds(ReadOnlySpan<char> field)
        {
            values.Add(Value(field).ToString());
            return true;
        }
    }

    // What a column holds in each row of the file (by the row's place in it).
    string[] ValuesOf(int column)
    {
        using var open = _file.Held();
        var parts = Parts();
        var keepers = new Keeper[parts.Count];
        Parallel.For(0, parts.Count, i =>
        {
            keepers[i] = new Keeper(column, []);
            parts[i].Read(text => Scan(text, parts[i].Record, [keepers[i]], [], _file.Delimiter));
        });
        var all = new string[RowCount];
        int at = 0;
        foreach (var keeper in keepers) foreach (var value in keeper.Values) all[at++] = value;
        return all;
    }

    // ---- a test of one cell ----

    // A cell's number, as data files write numbers: 1200, 1,200, -3.5, 1.2e3, and with what is
    // often written round one: a currency sign before it (¥1,200, $5), a percent sign after it (12%).
    // (A comma puts digits in threes and does nothing else, as the book reads a number: "1,5", a half written as Europe
    // writes it, was 15, and was found by `> 10`.)
    static decimal? Number(ReadOnlySpan<char> text)
    {
        const NumberStyles Style = NumberStyles.Float | NumberStyles.AllowThousands;
        if (Workbook.CommasInThrees(text) && decimal.TryParse(text, Style, CultureInfo.InvariantCulture, out var n)) return n;
        if (text.Length < 2) return null;
        if (text[0] is '¥' or '￥' or '$' or '€' or '£') text = text[1..];
        else if (text[^1] is '%' or '％') text = text[..^1];
        else return null;
        return Workbook.CommasInThrees(text) && decimal.TryParse(text, Style, CultureInfo.InvariantCulture, out n) ? n : null;
    }

    // One condition on a cell's value.
    sealed class Condition
    {
        readonly string _op, _text;
        readonly decimal? _number;
        readonly System.Text.RegularExpressions.Regex? _pattern;

        // `numbers`: the numbers of the column, in order, when the condition speaks of them (the largest, the average).
        public Condition(string text, Func<decimal[]> numbers)
        {
            _text = "";
            // /…/ is a pattern the cell must match somewhere.
            if (text.Length > 2 && text[0] == '/' && text[^1] == '/') { _op = "/"; _pattern = Pattern(text[1..^1]); return; }

            var rank = System.Text.RegularExpressions.Regex.Match(text, @"^(top|bottom)\s*(\d+)\s*(%?)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var mean = System.Text.RegularExpressions.Regex.Match(text, @"^(>=|<=|>|<)\s*(avg|average)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (rank.Success || mean.Success)
            {
                var all = numbers();
                // A column without numbers has no largest and no average. To show no row at all would look
                // like a filter that found nothing: it is said instead, and the rows stay as they were.
                if (all.Length == 0)
                    throw new ArgumentException($"'{text}' asks about the numbers of the column, and the column holds no numbers. The rows are shown as before.");
                _op = "none";
                if (mean.Success) { _op = mean.Groups[1].Value; _number = all.Average(); return; }
                bool top = rank.Groups[1].Value.Equals("top", StringComparison.OrdinalIgnoreCase);
                long asked = long.Parse(rank.Groups[2].Value, CultureInfo.InvariantCulture);
                if (asked <= 0) return;
                long count = rank.Groups[3].Length > 0 ? Math.Max((long)Math.Ceiling(all.Length * Math.Min(asked, 100) / 100.0), 1) : Math.Min(asked, all.Length);
                _op = top ? ">=" : "<=";
                _number = top ? all[all.Length - count] : all[count - 1];
                return;
            }

            _op = new[] { ">=", "<=", "!=", "<>", ">", "<", "=" }.FirstOrDefault(o => text.StartsWith(o, StringComparison.Ordinal)) ?? "";
            _text = text[_op.Length..].Trim();
            if (_op == "<>") _op = "!=";
            _number = Number(_text);
        }

        public bool Holds(ReadOnlySpan<char> value)
        {
            switch (_op)
            {
                case "none": return false;
                case "/": return _pattern!.IsMatch(value);
                case "": return value.Contains(_text, StringComparison.OrdinalIgnoreCase);
                case "=": return value.Equals(_text, StringComparison.OrdinalIgnoreCase) || _number is { } n && Number(value) == n;
                case "!=": return !(value.Equals(_text, StringComparison.OrdinalIgnoreCase) || _number is { } m && Number(value) == m);
            }
            if (value.Length == 0) return false;            // an empty cell is neither more nor less than anything
            int order = _number is { } right
                ? Number(value) is { } left ? left.CompareTo(right) : int.MinValue
                : value.CompareTo(_text, StringComparison.OrdinalIgnoreCase);
            if (order == int.MinValue) return false;        // text in a column asked about as numbers
            return _op switch { ">" => order > 0, ">=" => order >= 0, "<" => order < 0, _ => order <= 0 };
        }
    }

    /// <summary>
    /// Whether a text is what a filter asks of its column: for a table that is not a file's (a book's table,
    /// filtered by hand in its preview). <paramref name="numbers"/>: the numbers of the column, in order, for
    /// "top 10" and ">avg". Throws ArgumentException for a condition that cannot be read.
    /// </summary>
    public static Func<string, bool> Matcher(ColumnFilter filter, Func<decimal[]> numbers)
    {
        var test = new Test(filter, _ => numbers());
        return text => test.Holds(text.Length >= 2 && text[0] == '"' ? "\"" + text.Replace("\"", "\"\"") + "\"" : text);
    }

    /// <summary>The number a text is, as data files write numbers (1,200 · ¥1,200 · 12%), or null.</summary>
    public static decimal? NumberOf(string text) => Number(text);

    // What one column must hold: one of the chosen values (when values were chosen), and the conditions.
    class Test
    {
        public readonly int Column;
        readonly HashSet<string>? _values;
        readonly Condition[][] _either = [];       // one of these groups must hold; in a group, every condition

        public Test(ColumnFilter filter, Func<int, decimal[]>? numbers = null)
        {
            Column = filter.Column;
            if (filter.Values != null) _values = new HashSet<string>(filter.Values.Select(v => v.Trim()), StringComparer.OrdinalIgnoreCase);
            var text = filter.Text.Trim();
            if (text.Length == 0) return;
            Func<decimal[]> column = () => numbers?.Invoke(Column) ?? [];
            // A pattern is one condition whatever is in it: | and & are its own there.
            _either = text[0] == '/' && text[^1] == '/'
                ? [[new Condition(text, column)]]
                : [.. text.Split(" | ").Select(group => group.Split(" & ").Select(one => new Condition(one.Trim(), column)).ToArray())];
        }

        // The value of a field as written: without its quotes and the blanks around it.
        protected static ReadOnlySpan<char> Value(ReadOnlySpan<char> field)
        {
            if (field.Length >= 2 && field[0] == '"' && field[^1] == '"')
                field = field.Contains("\"\"", StringComparison.Ordinal) ? field[1..^1].ToString().Replace("\"\"", "\"") : field[1..^1];
            return field.Trim();
        }

        // The field as written: quotes and all.
        public virtual bool Holds(ReadOnlySpan<char> field)
        {
            field = Value(field);
            if (_values != null && !_values.GetAlternateLookup<ReadOnlySpan<char>>().Contains(field)) return false;
            if (_either.Length == 0) return true;
            foreach (var group in _either)
            {
                bool all = true;
                foreach (var condition in group) if (!condition.Holds(field)) { all = false; break; }
                if (all) return true;
            }
            return false;
        }
    }

    // Not a test: gathers the numbers of a column, as the records go by.
    sealed class Gatherer(int column, List<decimal> numbers) : Test(new ColumnFilter(column, ""))
    {
        public List<decimal> Numbers => numbers;

        public override bool Holds(ReadOnlySpan<char> field)
        {
            if (Number(Value(field)) is { } n) numbers.Add(n);
            return true;
        }
    }

    // The numbers a column holds in every row of the file, in order.
    decimal[] NumbersOf(int column)
    {
        using var open = _file.Held();
        var parts = Parts();
        var gatherers = new Gatherer[parts.Count];
        Parallel.For(0, parts.Count, i =>
        {
            gatherers[i] = new Gatherer(column, []);
            parts[i].Read(text => Scan(text, parts[i].Record, [gatherers[i]], [], _file.Delimiter));
        });
        var all = gatherers.SelectMany(g => g.Numbers).ToArray();
        Array.Sort(all);
        return all;
    }

    /// <summary>
    /// A regular expression as the grid uses one: upper and lower case alike, and given up on
    /// after two seconds on one cell (a pattern can be written that never ends). Throws
    /// ArgumentException, with what is wrong, for a pattern that cannot be read.
    /// </summary>
    public static System.Text.RegularExpressions.Regex Pattern(string pattern) =>
        new(pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    // Not a test: counts what a column holds, as the records go by.
    sealed class Counter(int column, Dictionary<string, int> counts, int most) : Test(new ColumnFilter(column, ""))
    {
        public bool Full { get; private set; }
        public Dictionary<string, int> Counts => counts;

        public override bool Holds(ReadOnlySpan<char> field)
        {
            field = Value(field);
            var lookup = counts.GetAlternateLookup<ReadOnlySpan<char>>();
            if (lookup.TryGetValue(field, out int n)) lookup[field] = n + 1;
            else if (counts.Count < most) lookup[field] = 1;
            else Full = true;
            return true;
        }
    }

    /// <summary>
    /// What a column holds, each value with how many rows have it, for a list to choose from: of
    /// the rows the filters of the other columns let through (as a spreadsheet's list is: with
    /// the kind filtered to one, the names listed are those of that kind), whatever the column's
    /// own filter is. At most <paramref name="most"/> different values
    /// are told (Complete false when there are more); they come in order, numbers as numbers.
    /// </summary>
    public (List<(string Value, int Count)> Values, bool Complete) Values(int column, int most = 1000)
    {
        using var open = _file.Held();
        var all = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        bool complete = true;
        var others = _filters.Where(f => f.Column != column).ToArray();
        var parts = others.Length == 0 ? Parts() : [];
        var counters = new Counter[parts.Count];
        if (others.Length > 0)
        {
            // Among the rows the other columns let through.
            var held = ValuesOf(column);
            foreach (int row in Matching(others)) all[held[row]] = all.GetValueOrDefault(held[row]) + 1;
        }
        else Parallel.For(0, parts.Count, i =>
        {
            counters[i] = new Counter(column, new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase), most + 1);
            parts[i].Read(text => Scan(text, parts[i].Record, [counters[i]], [], _file.Delimiter));
        });
        for (int i = 0; i < parts.Count; i++)
        {
            complete &= !counters[i].Full;
            foreach (var (value, count) in counters[i].Counts) all[value] = all.GetValueOrDefault(value) + count;
        }
        complete &= all.Count <= most;
        static decimal? Number(string s) => Workbook.CommasInThrees(s) && decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : null;
        var values = all.Select(v => (v.Key, v.Value))
            .OrderBy(v => v.Key.Length == 0 ? 0 : Number(v.Key) != null ? 1 : 2).ThenBy(v => Number(v.Key)).ThenBy(v => v.Key, StringComparer.OrdinalIgnoreCase)
            .Take(most).ToList();
        return (values, complete);
    }

    // Goes over records written one after another in a text, and notes those all the tests hold for.
    // The fields are found as the tree finds them: a quote opens a quoted field only at the start of a field.
    static void Scan(ReadOnlySpan<char> text, int firstRecord, Test[] tests, List<int> hits, char delimiter)
    {
        int pos = 0, record = firstRecord, n = text.Length;
        while (pos < n)
        {
            bool all = true;
            for (int field = 0; ; field++)
            {
                int start = pos;
                if (pos < n && text[pos] == '"')
                {
                    for (pos++; pos < n; pos++)
                    {
                        if (text[pos] != '"') continue;
                        if (pos + 1 < n && text[pos + 1] == '"') { pos++; continue; }
                        pos++;
                        break;
                    }
                }
                int rest = pos < n ? text[pos..].IndexOfAny(delimiter, '\n') : -1;
                int end = rest < 0 ? n : pos + rest;
                bool last = end >= n || text[end] == '\n';
                if (all)
                {
                    var value = text[start..end];
                    if (last && value.Length > 0 && value[^1] == '\r') value = value[..^1];
                    foreach (var test in tests) if (test.Column == field && !test.Holds(value)) { all = false; break; }
                }
                pos = Math.Min(end + 1, n);
                if (!last) continue;
                // A column the record does not reach is an empty cell.
                if (all) foreach (var test in tests) if (test.Column > field && !test.Holds("")) { all = false; break; }
                break;
            }
            if (all) hits.Add(record);
            record++;
        }
    }

    // The records in parts to read, without the header: the first record's place in the whole, and how to read the
    // part (its text is handed over in a buffer that is used again: nothing of a file gone over is left behind).
    List<(int Record, Action<CsvFile.Reader> Read)> Parts()
    {
        var parts = new List<(int Record, Action<CsvFile.Reader> Read)>();
        for (int p = 0; p < _pieces.Count; p++)
        {
            var piece = _pieces[p];
            int before = _recordsBefore[p], skip = before == 0 ? 1 : 0;       // the header is not a row
            if (piece.Added == null)
            {
                foreach (var (from, to) in _file.Parts(piece.From + skip, piece.From + piece.Count))
                    parts.Add((before + from - piece.From, reader => _file.Read(from, to, reader)));
                continue;
            }
            const int Most = 4096;
            for (int a = skip; a < piece.Count; a += Most)
            {
                int from = a, count = Math.Min(Most, piece.Count - a);
                parts.Add((before + from, reader => reader(string.Concat(piece.Added.Skip(from).Take(count).Select(r => r.EndsWith('\n') ? r : r + "\n")))));
            }
        }
        return parts;
    }

    // The rows the filters hold for, in order.
    // `whole`: the largest and the average of a column are those of every row of the file (used
    // for the filters of the other columns, below, so that two columns do not wait for each other).
    int[] Matching(ColumnFilter[]? filters = null, bool whole = false)
    {
        using var open = _file.Held();
        filters ??= _filters;
        // The numbers of a column are read once, and only when a condition asks for them ("top 10",
        // ">avg"). They are the numbers of the rows the other columns' filters let through: with the
        // kind filtered to one, the ten largest amounts are the ten largest of that kind. (Of the
        // whole file they could all be of another kind, and no row would be shown.)
        var numbers = new Dictionary<int, decimal[]>();
        decimal[] NumbersFor(int column)
        {
            var others = filters.Where(f => f.Column != column).ToArray();
            if (whole || others.Length == 0) return NumbersOf(column);
            var values = ValuesOf(column);
            var among = new List<decimal>();
            foreach (int row in Matching(others, whole: true)) if (Number(values[row]) is { } n) among.Add(n);
            among.Sort();
            return [.. among];
        }
        var tests = filters.Select(f => new Test(f, column => numbers.TryGetValue(column, out var known) ? known : numbers[column] = NumbersFor(column))).ToArray();
        var parts = Parts();

        var found = new List<int>[parts.Count];
        Parallel.For(0, parts.Count, i =>
        {
            found[i] = [];
            parts[i].Read(text => Scan(text, parts[i].Record, tests, found[i], _file.Delimiter));
        });
        var rows = new int[found.Sum(f => f.Count)];
        int at = 0;
        foreach (var part in found) foreach (int record in part) rows[at++] = record - 1;
        return rows;
    }

    // ---- reading what is shown ----

    /// <summary>Some of the rows shown, as the grid shows them: each with the line of the file it is on (from 1) and its cells.</summary>
    public List<(int Line, string[] Cells)> Shown(int from, int count)
    {
        using var open = _file.Held();
        var rows = new List<(int, string[])>();
        foreach (var (at, n) in Runs(from, count))
        {
            var (sheet, shift) = Rows(at, n);
            foreach (var (line, cells) in sheet.Window(0, n)) rows.Add((line + shift, cells));
        }
        return rows;
    }

    // ---- which cells of a column are empty ----

    /// <summary>Finds which cells of the file are empty, before it is asked (see <see cref="Edge"/>).</summary>
    public void FindEmpty() => _file.FindEmpty();

    bool IsEmpty(int record, int column)
    {
        int p = PieceOf(record), offset = record - _recordsBefore[p];
        var piece = _pieces[p];
        return piece.Added == null ? _file.IsEmpty(piece.From + offset, column) : CsvFile.IsEmptyIn(piece.Added[offset], column, Delimiter);
    }

    // The first of the rows shown, from a place on, up or down, whose cell is empty, or is not; -1 when there is none.
    int Seek(int place, int step, int column, bool empty)
    {
        if (_view != null)
        {
            for (int at = place; at >= 0 && at < _view.Length; at += step) if (IsEmpty(_view[at] + 1, column) == empty) return at;
            return -1;
        }
        int record = place + 1;
        for (int p = PieceOf(record); p >= 0 && p < _pieces.Count; p += step)
        {
            var piece = _pieces[p];
            int before = _recordsBefore[p], low = Math.Max(before, 1), high = before + piece.Count - 1;      // (the header is not a row)
            if (high < low) continue;
            int from = Math.Clamp(record, low, high), to = step > 0 ? high : low;
            if (piece.Added == null)
            {
                int found = _file.SeekEmpty(piece.From + from - before, piece.From + to - before, column, empty);
                if (found >= 0) return found - piece.From + before - 1;
            }
            else for (int at = from; step > 0 ? at <= to : at >= to; at += step)
                if (CsvFile.IsEmptyIn(piece.Added[at - before], column, Delimiter) == empty) return at - 1;
        }
        return -1;
    }

    /// <summary>
    /// Where Ctrl and ↑ or ↓ go from a row shown, down (+1) or up (-1) a column (see <see cref="GridMoves.Edge"/>). As long as
    /// it is not known which cells of the file are empty, the rows near are read, and the whole column when it is not among them.
    /// </summary>
    public int Edge(int row, int column, int step)
    {
        using var open = _file.Held();
        bool Empty(int r) => IsEmpty(Actual(r) + 1, column);
        return _file.KnowsEmpty(column)
            ? GridMoves.Edge(row, step, ShownCount, Empty, (from, empty) => Seek(from, step, column, empty))
            : GridMoves.Edge(row, step, ShownCount, GridMoves.Blocks((from, count) => [.. Shown(from, count).Select(r => column < r.Cells.Length ? r.Cells[column] : null)], whole: () => Empty));
    }


    // ---- find ----

    /// <summary>
    /// The next cell, among the rows shown, that holds a text (upper and lower case alike), after a
    /// cell or, <paramref name="backward"/>, before it; from the last cell it goes on at the first.
    /// Null when no cell holds it. With <paramref name="regex"/> the text is a regular expression
    /// a cell must match somewhere (ArgumentException when it cannot be read).
    /// </summary>
    public (int Row, int Column)? Find(string text, int row, int column, bool backward = false, bool regex = false)
    {
        using var open = _file.Held();
        var pattern = regex && text.Length > 0 ? Pattern(text) : null;
        int total = ShownCount;
        if (text.Length == 0 || total == 0) return null;
        row = Math.Clamp(row, 0, total - 1);
        const int Most = 1000;

        // Twice over the rows from where the search starts: the rest of the file first, then round to the start.
        for (int pass = 0; pass < 2; pass++)
        {
            int first = pass == 0 == !backward ? row : 0, end = pass == 0 == !backward ? total : row + 1;
            for (int n = 0; first + n * Most < end; n++)
            {
                int start = backward ? Math.Max(end - (n + 1) * Most, first) : first + n * Most;
                int count = backward ? end - n * Most - start : Math.Min(Most, end - start);
                if (Cells(start, count, text, pattern) is not { } rows) continue;
                for (int i = backward ? rows.Count - 1 : 0; i >= 0 && i < rows.Count; i += backward ? -1 : 1)
                {
                    var cells = rows[i];
                    for (int c = backward ? cells.Length - 1 : 0; c >= 0 && c < cells.Length; c += backward ? -1 : 1)
                    {
                        // On the row the search starts on: only the cells past the start in the first pass, the others in the second.
                        if (start + i == row && pass == 0 == (backward ? c >= column : c <= column)) continue;
                        if (pattern?.IsMatch(cells[c]) ?? cells[c].Contains(text, StringComparison.OrdinalIgnoreCase)) return (start + i, c);
                    }
                }
            }
        }
        return null;
    }

    // The cells of some shown rows; without a filter, null at once when their text does not hold what is looked for.
    List<string[]>? Cells(int from, int count, string text, System.Text.RegularExpressions.Regex? pattern)
    {
        if (_view != null) return [.. Shown(from, count).Select(r => r.Cells)];
        var raw = Text(from + 1, count);
        // (A quote is written twice in the file: a text with one is looked for in the cells. So is a
        // pattern that speaks of where a cell starts or ends, or of what is around it: the text of the
        // rows has commas and line breaks there.)
        bool whole = pattern == null ? !text.Contains('"') : text.IndexOfAny(['^', '$', '"', _file.Delimiter]) < 0 && !text.Contains("(?") && !text.Contains("\\A") && !text.Contains("\\z", StringComparison.OrdinalIgnoreCase);
        if (whole && !(pattern?.IsMatch(raw) ?? raw.Contains(text, StringComparison.OrdinalIgnoreCase))) return null;
        return [.. new CsvSheet(CsvTree.Parse(Head().Text + raw, _file.Delimiter)).Window(0, count).Select(r => r.Cells)];
    }

    // ---- replace ----

    // What is looked for, as a pattern, and what stands in its place as a pattern's replacement takes it
    // (for a plain text: with nothing in it read as "the first group").
    static (System.Text.RegularExpressions.Regex Pattern, string With) Replacement(string text, string with, bool regex) => regex
        ? (Pattern(text), with)
        : (new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(text),
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)), with.Replace("$", "$$"));

    /// <summary>
    /// In the cell at a place among the rows shown, puts <paramref name="with"/> where the text
    /// is (every time it is there; nothing when it is not), and tells the next cell that holds
    /// the text, to go on from. With <paramref name="regex"/>, `$1` in the replacement is the
    /// first group.
    /// </summary>
    public (SheetChange Change, (int Row, int Column)? Next) Replace(string text, string with, int row, int column, bool regex = false)
    {
        if (text.Length == 0) return (SheetChange.Refuse("There is nothing to look for."), null);
        var (pattern, put) = Replacement(text, with, regex);
        var change = new SheetChange(true, "", []);
        if (row >= 0 && row < ShownCount && column >= 0)
        {
            var cells = Shown(row, 1)[0].Cells;
            if (column < cells.Length && pattern.IsMatch(cells[column]))
            {
                var now = pattern.Replace(cells[column], put);
                if (now != cells[column]) change = SetCell(row, column, now);
            }
        }
        return (change, Find(text, row, column, false, regex));
    }

    /// <summary>
    /// Puts <paramref name="with"/> where the text is, in every cell of the rows shown: one change,
    /// taken back as one. Answers with how many cells were changed. The rows that change are held
    /// in memory until the file is saved; when they come to more than 256 MB, nothing is changed.
    /// </summary>
    public (SheetChange Change, int Cells) ReplaceAll(string text, string with, bool regex = false)
    {
        using var open = _file.Held();
        if (text.Length == 0) return (SheetChange.Refuse("There is nothing to look for."), 0);
        if (Unwritable(with) is { } refused) return (refused, 0);
        var (pattern, put) = Replacement(text, with, regex);
        // The rows in the order of the file, whatever order they are shown in: next to one another they are read together.
        int[]? rows = _view == null ? null : _sort == null ? _view : [.. _view.Order()];
        int total = rows?.Length ?? RowCount, cells = 0;
        long held = 0;
        bool whole = _file.Delimiter != '"' && (regex
            ? text.IndexOfAny(['^', '$', '"', _file.Delimiter]) < 0 && !text.Contains("(?") && !text.Contains("\\A") && !text.Contains("\\z", StringComparison.OrdinalIgnoreCase)
            : !text.Contains('"'));

        // (Worked out run by run from the rows as they are, and made at the end in one pass: under a filter, the runs are
        // many, and made one by one each went over all the pieces of the file. 2nd code review, M11; DESIGN.md §11.210.)
        var result = Batched(() =>
        {
            const int Most = 1000;
            for (int start = 0; start < total; )
            {
                // A run of rows that follow one another in the file, of at most a thousand.
                int at = rows?[start] ?? start, count = 1;
                while (count < Most && start + count < total && (rows == null || rows[start + count] == at + count)) count++;
                start += count;

                var raw = Text(at + 1, count);
                if (whole && !pattern.IsMatch(raw)) continue;
                int changed = 0;
                var made = Change(at, count, sheet =>
                {
                    var edits = new List<RangeEdit>();
                    var shown = sheet.Window(0, count);
                    for (int r = 0; r < shown.Count; r++)
                        for (int c = 0; c < shown[r].Cells.Length; c++)
                        {
                            var cell = shown[r].Cells[c];
                            if (!pattern.IsMatch(cell)) continue;
                            var now = pattern.Replace(cell, put);
                            if (now == cell) continue;
                            edits.AddRange(sheet.SetCell(r, c, now).Edits);
                            changed++;
                        }
                    return new SheetChange(true, "", edits);
                });
                // (A row that cannot be written anew, §11.209: nothing is changed.)
                if (!made.Ok) return made;
                if (changed == 0) continue;
                cells += changed;
                held += raw.Length * 2L;
                // Too much to hold: nothing is changed (what was worked out is not made).
                if (held > MostToReshape)
                    return SheetChange.Refuse($"The rows to change come to more than {MostToReshape / (1 << 20)} MB, which is all that is held in memory until a save. Filter to fewer rows, or replace in parts. Nothing was changed.");
            }
            return new SheetChange(true, "", []);
        });
        return result.Ok ? (new SheetChange(true, $"{cells:N0} cells changed.", []), cells) : (result, 0);
    }
}
