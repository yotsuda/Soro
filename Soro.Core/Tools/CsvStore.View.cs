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
        var rows = filters.Length == 0 ? null : Matching(filters);
        if (_sort is not { } sort) return rows;
        rows ??= [.. Enumerable.Range(0, RowCount)];

        // For each row: 0 a number, 1 text, 2 empty; turned round, text comes before the numbers. What a cell holds is
        // read into these as the file is gone over: a number is kept as a number and its text is let go, and a text that
        // many rows hold is kept once. (All the cells of a column as texts would be a gigabyte for ten million rows.)
        var kind = new byte[RowCount];
        var number = new decimal[RowCount];
        var values = new string?[RowCount];
        {
            var parts = Parts();
            Parallel.For(0, parts.Count, i =>
            {
                var sorter = new Sorter(sort.Column, parts[i].Record - 1, kind, number, values, sort.Descending);
                parts[i].Read(text => Scan(text, parts[i].Record, [sorter], [], _file.Delimiter));
            });
        }
        int turn = sort.Descending ? -1 : 1;
        var text = StringComparer.OrdinalIgnoreCase;
        // Array.Sort does not keep equal rows in order: the row itself is the last thing compared.
        Array.Sort(rows, (a, b) =>
        {
            int by = kind[a].CompareTo(kind[b]);
            if (by != 0) return by;
            if (kind[a] != 2)
            {
                bool numbers = kind[a] == (sort.Descending ? 1 : 0);
                by = turn * (numbers ? number[a].CompareTo(number[b]) : text.Compare(values[a], values[b]));
                if (by != 0) return by;
            }
            return a.CompareTo(b);
        });
        return rows;
    }

    // Not a test: notes what a column holds in each row, to sort by: whether it is a number, the number, or the text.
    sealed class Sorter(int column, int row, byte[] kind, decimal[] number, string?[] values, bool descending) : Test(new ColumnFilter(column, ""))
    {
        // The texts seen so far, each once: a column of names or kinds holds the same few over and over.
        readonly Dictionary<string, string> _seen = new(StringComparer.Ordinal);
        const int MostSeen = 100_000;

        public override bool Holds(ReadOnlySpan<char> field)
        {
            var value = Value(field);
            if (value.Length == 0) kind[row] = 2;
            else if (Number(value) is { } n) { kind[row] = descending ? (byte)1 : (byte)0; number[row] = n; }
            else
            {
                kind[row] = descending ? (byte)0 : (byte)1;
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
    static decimal? Number(ReadOnlySpan<char> text)
    {
        const NumberStyles Style = NumberStyles.Float | NumberStyles.AllowThousands;
        if (decimal.TryParse(text, Style, CultureInfo.InvariantCulture, out var n)) return n;
        if (text.Length < 2) return null;
        if (text[0] is '¥' or '￥' or '$' or '€' or '£') text = text[1..];
        else if (text[^1] is '%' or '％') text = text[..^1];
        else return null;
        return decimal.TryParse(text, Style, CultureInfo.InvariantCulture, out n) ? n : null;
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
        static decimal? Number(string s) => decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : null;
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
        var rows = new List<(int, string[])>();
        foreach (var (at, n) in Runs(from, count))
        {
            var (sheet, shift) = Rows(at, n);
            foreach (var (line, cells) in sheet.Window(0, n)) rows.Add((line + shift, cells));
        }
        return rows;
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
        if (text.Length == 0) return (SheetChange.Refuse("There is nothing to look for."), 0);
        var (pattern, put) = Replacement(text, with, regex);
        // The rows in the order of the file, whatever order they are shown in: next to one another they are read together.
        int[]? rows = _view == null ? null : _sort == null ? _view : [.. _view.Order()];
        int total = rows?.Length ?? RowCount, cells = 0;
        long held = 0;
        bool whole = _file.Delimiter != '"' && (regex
            ? text.IndexOfAny(['^', '$', '"', _file.Delimiter]) < 0 && !text.Contains("(?") && !text.Contains("\\A") && !text.Contains("\\z", StringComparison.OrdinalIgnoreCase)
            : !text.Contains('"'));

        _group = [];
        try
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
                Change(at, count, sheet =>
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
                if (changed == 0) continue;
                cells += changed;
                held += raw.Length * 2L;
                if (held <= MostToReshape) continue;

                // Too much to hold: what was done so far is taken back, and nothing is changed.
                var done = _group;
                _group = null;
                Done(done);
                Undo();
                _redo.Clear();
                return (SheetChange.Refuse($"The rows to change come to more than {MostToReshape / (1 << 20)} MB, which is all that is held in memory until a save. Filter to fewer rows, or replace in parts. Nothing was changed."), 0);
            }
            if (_group.Count > 0) Done(_group);
        }
        finally { _group = null; }
        return (new SheetChange(true, $"{cells:N0} cells changed.", []), cells);
    }
}
