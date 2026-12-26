using Soro.Syntax;

namespace Soro;

/// <summary>A unit of measure as named dimensions with exponents: 円/人日 is { 円: 1, 人日: -1 }.</summary>
public sealed class Unit : IEquatable<Unit>
{
    readonly SortedDictionary<string, int> _dims;

    Unit(SortedDictionary<string, int> dims) => _dims = dims;

    /// <summary>A plain number.</summary>
    public static readonly Unit None = new(new(StringComparer.Ordinal));

    /// <summary>The unit of a zero that came from adding nothing: it agrees with every unit.</summary>
    public static readonly Unit Any = new(new(StringComparer.Ordinal));

    public bool IsAny => ReferenceEquals(this, Any);
    public bool IsNone => !IsAny && _dims.Count == 0;

    public static Unit Of(string name) => new(new(StringComparer.Ordinal) { [name] = 1 });

    const string Raised = "⁰¹²³⁴⁵⁶⁷⁸⁹";

    /// <summary>Whether a letter is one a unit is written with beside those of a name: a power written small (m²), the point between two units (N·m).</summary>
    public static bool IsPowerOrPoint(char c) => c == '·' || Raised.Contains(c);

    /// <summary>
    /// Reads "円", "円/人日", "km/h/s", and a unit with a power: "m2" and "m²" are both m to the second ("m/s2", "m/s²"),
    /// "N·m" is two units multiplied. So the digits a unit ends in are its power, and no unit's name ends in a digit
    /// (CO2 would be CO to the second): what is written is then the unit that calculating gives, m/s/s (DESIGN.md §11.187).
    /// </summary>
    public static bool TryParse(string text, out Unit unit)
    {
        unit = None;
        var result = None;
        var parts = text.Split('/');
        for (int i = 0; i < parts.Length; i++)
            foreach (var part in parts[i].Split('·'))
            {
                var name = part.Trim();
                int end = name.Length;
                while (end > 0 && (char.IsAsciiDigit(name[end - 1]) || Raised.Contains(name[end - 1]))) end--;
                int power = 1;
                if (end < name.Length && (!int.TryParse(string.Concat(name[end..].Select(c => Raised.IndexOf(c) is >= 0 and var d ? (char)('0' + d) : c)), out power) || power is < 1 or > 64)) return false;
                name = name[..end];
                // (A unit alone may be 1: "1/s" is under nothing.)
                if (name.Length == 0 && end == 0 && i == 0 && parts.Length > 1 && part.Trim() == "1") continue;
                if (!Lexer.IsName(name)) return false;
                var raised = Of(name).Power(power)!;
                result = i == 0 ? result.Multiply(raised) : result.Divide(raised);
            }
        unit = result;
        return true;
    }

    /// <summary>The units it is made of, each with its power (円/人日: 円 1, 人日 -1).</summary>
    public IEnumerable<(string Name, int Power)> Parts => _dims.Select(d => (d.Key, d.Value));

    /// <summary>The one unit this is, to the first power (cm, s), or null: of none, of several, of a power.</summary>
    public string? Single => !IsAny && _dims.Count == 1 && _dims.First() is { Value: 1 } one ? one.Key : null;

    /// <summary>
    /// How many seconds one of it is, when it is one of the units a length of time is written with, alone (s, ms, min,
    /// h, d): else null. Found once: it is asked of every number that is compared, grouped or matched (a unit is as it
    /// was made). (Held as an object: set whole from whatever thread asks first.)
    /// </summary>
    public decimal? Seconds => (_seconds ??= Single is { } word && Workbook.SpanSeconds(word) is { } per ? per : NotOfTime) is decimal seconds ? seconds : null;

    object? _seconds;
    static readonly object NotOfTime = new();

    public Unit Multiply(Unit other) => Combine(other, 1);
    public Unit Divide(Unit other) => Combine(other, -1);

    Unit Combine(Unit other, int sign)
    {
        if (IsAny || other.IsAny) return Any;
        var dims = new SortedDictionary<string, int>(_dims, StringComparer.Ordinal);
        foreach (var (name, power) in other._dims)
        {
            int sum = dims.GetValueOrDefault(name) + sign * power;
            if (sum == 0) dims.Remove(name); else dims[name] = sum;
        }
        return dims.Count == 0 ? None : new Unit(dims);
    }

    /// <summary>
    /// The unit of a value raised to a power: each of its units so many times (m to the 2nd is m2, m2 to the half is m).
    /// Null where a unit would be left with a part of itself (the root of 円, m to the 1.5th).
    /// </summary>
    public Unit? Power(decimal power)
    {
        if (IsAny || _dims.Count == 0) return this;
        var dims = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, has) in _dims)
        {
            decimal now = has * power;
            if (now != decimal.Truncate(now) || Math.Abs(now) > 64) return null;
            if (now != 0) dims[name] = (int)now;
        }
        return dims.Count == 0 ? None : new Unit(dims);
    }

    /// <summary>Whether two values may be added or compared.</summary>
    public static bool Compatible(Unit a, Unit b) => a.IsAny || b.IsAny || a.Equals(b);

    /// <summary>The unit of a sum of two compatible values.</summary>
    public static Unit Pick(Unit a, Unit b) => a.IsAny ? b : a;

    public bool Equals(Unit? other) =>
        other is not null && IsAny == other.IsAny && _dims.SequenceEqual(other._dims);

    public override bool Equals(object? obj) => Equals(obj as Unit);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var (name, power) in _dims) { hash.Add(name); hash.Add(power); }
        return hash.ToHashCode();
    }

    public override string ToString()
    {
        if (_dims.Count == 0) return "";
        // (A power written small, m²: `m2` beside a name that ends in a digit could not be told from it.)
        static string Term(string name, int power) => power == 1 ? name : name + string.Concat(power.ToString().Select(c => Raised[c - '0']));
        var over = _dims.Where(d => d.Value > 0).Select(d => Term(d.Key, d.Value)).ToList();
        var under = _dims.Where(d => d.Value < 0).Select(d => Term(d.Key, -d.Value)).ToList();
        var text = over.Count == 0 ? "1" : string.Join("·", over);
        return under.Count == 0 ? text : text + "/" + string.Join("/", under);
    }
}
