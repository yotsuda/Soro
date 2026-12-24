using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// What a log says that went up as time went: a number with points, as a version is written (`26.218.1108.0006`), at one
// place of what its rows say (`…Client/26.218.1108.0006?…`). A client went through ten versions in the time a log was of,
// and a session came to see it late, by chance: the overview says who wrote and when, and a version stands in the middle
// of a message, where no column says it. Told by the figures alone (three parts or four, each value in one stretch of
// time and never again, each later one the higher), so in every language, and not of an address or a value that comes and
// goes. Said with the question that lists them, which has been held against the rows: it finds the same values on the same
// rows. Soro-Lab r120, DESIGN.md §11.418.
public sealed partial class Workbook
{
    [GeneratedRegex(@"(?<![\p{Nd}.])\d{1,9}(?:\.\d{1,9}){2,3}(?!\.?\p{Nd})")]
    private static partial Regex NumberWithPoints();

    // A day written with points, `24.12.2026`, `2026.12.24`.
    [GeneratedRegex(@"^(?:\d{1,2}\.\d{1,2}\.\d{4}|\d{4}\.\d{1,2}\.\d{1,2})$")]
    private static partial Regex DayWithPoints();

    // The most places of a message, and values of one, that are followed; and the most said.
    const int MostPlaces = 2_000, MostValues = 200, MostRisings = 3;

    sealed class Rising
    {
        public readonly Dictionary<string, (long First, long Last)> Values = [];
        public int Rows, LastRow = -1;
    }

    static int ByParts(string a, string b)
    {
        var (x, y) = (a.Split('.'), b.Split('.'));
        for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
            if (int.Parse(x[i], System.Globalization.CultureInfo.InvariantCulture).CompareTo(int.Parse(y[i], System.Globalization.CultureInfo.InvariantCulture)) is not 0 and var by) return by;
        return x.Length.CompareTo(y.Length);
    }

    // What is written before a number, as far back as says which number it is: the run of letters and signs it ends
    // (`…Client/`), with the word before where that is of signs alone (`version: `). Null: nothing with a letter in it.
    static string? NamedBefore(string s, int at)
    {
        const int Furthest = 40;
        bool Goes(int i) => i >= 0 && at - i <= Furthest && !char.IsWhiteSpace(s[i]) && !char.IsDigit(s[i]) && s[i] is not ('"' or '\'' or '{' or '}' or '`');
        int from = at;
        while (Goes(from - 1)) from--;
        if (!s.AsSpan(from, at - from).ContainsLetter() && from > 0 && s[from - 1] == ' ')
        {
            from--;
            while (Goes(from - 1)) from--;
        }
        return s.AsSpan(from, at - from).ContainsLetter() ? s[from..at] : null;
    }

    // `times` by the place among `rows`; `columns` those of texts, none masked; `told` those the overview has said already.
    List<string> WentUp(TableData t, IReadOnlyList<int> rows, long[] times, Column time, IReadOnlyList<Column> columns, IReadOnlyList<Column> told)
    {
        // (By the column, what stands before the number and the sign after it; both empty: the cell whole.)
        var places = new Dictionary<(Column Of, string Before, string After), Rising>();
        for (int i = 0; i < rows.Count; i++)
        {
            Alive();
            if (times[i] == long.MinValue) continue;
            foreach (var c in columns)
            {
                if (GetCell(t, rows[i], c) is not TextValue { S: var s } || !s.Contains('.')) continue;
                foreach (Match m in NumberWithPoints().Matches(s))
                {
                    if (DayWithPoints().IsMatch(m.Value)) continue;
                    int end = m.Index + m.Length;
                    (Column, string, string) key;
                    if (m.Length == s.Length) key = (c, "", "");
                    else if (NamedBefore(s, m.Index) is not { } before || end < s.Length && char.IsLetter(s[end])) continue;
                    // (A blank after it, or the end of the line or of its sentence: read to the next blank.)
                    else key = (c, before, end == s.Length || char.IsWhiteSpace(s[end]) ? "" : s[end].ToString());
                    if (!places.TryGetValue(key, out var place))
                    {
                        if (places.Count >= MostPlaces) continue;
                        places[key] = place = new Rising();
                    }
                    if (place.LastRow == i || place.Values.Count > MostValues) continue;
                    place.LastRow = i;
                    place.Rows++;
                    place.Values[m.Value] = place.Values.TryGetValue(m.Value, out var seen) ? (Math.Min(seen.First, times[i]), Math.Max(seen.Last, times[i])) : (times[i], times[i]);
                }
            }
        }
        var found = new List<((Column Of, string Before, string After) Key, int Rows, List<(string Value, long First, long Last)> Values)>();
        foreach (var (key, place) in places)
        {
            if (place.Values.Count is < 2 or > MostValues || place.Rows < place.Values.Count * 2) continue;
            var values = place.Values.Select(v => (Value: v.Key, v.Value.First, v.Value.Last)).OrderBy(v => v.First).ThenBy(v => v.Last).ToList();
            if (Enumerable.Range(1, values.Count - 1).All(k => values[k - 1].Last <= values[k].First && ByParts(values[k - 1].Value, values[k].Value) < 0))
                found.Add((key, place.Rows, values));
        }
        var said = new List<string>();
        var known = new HashSet<string>();
        string name = "version";
        for (int n = 2; t.Find(name) != null; n++) name = "version" + n;
        // (A column that is the number itself before the places a message says it at; and of several places that say the
        // same values, the one the most rows do.)
        foreach (var (key, count, values) in found.OrderByDescending(f => told.Contains(f.Key.Of)).ThenByDescending(f => f.Key.Before.Length == 0).ThenByDescending(f => f.Values.Count).ThenByDescending(f => f.Rows))
        {
            if (said.Count >= MostRisings) break;
            bool whole = key.Before.Length == 0;
            string all = string.Join(" ", values.Select(v => v.Value));
            if (known.Contains(all)) continue;
            string by = BookParser.Said(key.Of.Name), at = by;
            if (!whole)
            {
                string find = $"find({by}, {Lexer.Literal(PatternRows.Written(key.Before) + "{}" + PatternRows.Written(key.After))})";
                string over = find.Replace($"find({by}", $"find({t.Name}.{by}", StringComparison.Ordinal);
                if (Evaluate($"count({over})") is not NumberValue { N: var filled } || filled != count
                    || Evaluate($"countDistinct({over})") is not NumberValue { N: var kinds } || kinds != values.Count) continue;
                by = $"{name} = {find}";
                at = $"{key.Of.Name}, after `{key.Before}`";
            }
            known.Add(all);
            if (whole && told.Contains(key.Of)) continue;
            string At(long ticks) => Format(new DateTimeValue(new DateTime(ticks)));
            said.Add($"  {at}: {values.Count:#,0} values on {count:#,0} rows, {values[0].Value} (from {At(values[0].First)}) to {values[^1].Value} (from {At(values[^1].First)}): "
                + $"`{t.Name} show earliest = min({time.Name}), latest = max({time.Name}), n = count() by {by} sort earliest`");
        }
        return said;
    }
}

file static class Letters
{
    public static bool ContainsLetter(this ReadOnlySpan<char> text)
    {
        foreach (char c in text) if (char.IsLetter(c)) return true;
        return false;
    }
}
