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

    /// <summary>Reads "円", "円/人日", "km/h/s".</summary>
    public static bool TryParse(string text, out Unit unit)
    {
        unit = None;
        var result = None;
        var parts = text.Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            var name = parts[i].Trim();
            if (!Lexer.IsName(name)) return false;
            result = i == 0 ? result.Multiply(Of(name)) : result.Divide(Of(name));
        }
        unit = result;
        return true;
    }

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
        static string Term(string name, int power) => power == 1 ? name : name + power;
        var over = _dims.Where(d => d.Value > 0).Select(d => Term(d.Key, d.Value)).ToList();
        var under = _dims.Where(d => d.Value < 0).Select(d => Term(d.Key, -d.Value)).ToList();
        var text = over.Count == 0 ? "1" : string.Join("·", over);
        return under.Count == 0 ? text : text + "/" + string.Join("/", under);
    }
}
