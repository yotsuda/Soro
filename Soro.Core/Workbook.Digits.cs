using System.Globalization;
using Soro.Syntax;

namespace Soro;

// How many digits a column or a value is shown with (`places T 3`, `sig 元濃度 3`), and a number with its uncertainty
// (`{{ g ± gの誤差 }}`). DESIGN.md §11.202. How it is shown only: a number calculates as it is, and is compared, grouped
// and written to Excel as it is; the digits are said where it becomes text (Shown), and to Excel as its number format.
public sealed partial class Workbook
{
    /// <summary>How a column of a table is shown, when the table says (`places`, `sig`).</summary>
    internal static DigitsDecl? DigitsOf(TableData t, Column c) => t.Decl.Digits.Count == 0 ? null : t.Decl.Digits.GetValueOrDefault(c.Name);

    /// <summary>
    /// A number with so many digits: places after the point, or significant figures (52.1, 5.21, 0.0350, 12,300), its
    /// unit after it as anywhere. Null: not a number (a text, an empty cell, an error), shown as it is.
    /// </summary>
    public static string? WithDigits(Value v, DigitsDecl d)
    {
        if (v is not NumberValue n) return null;
        decimal x = n.Percent ? n.N * 100 : n.N;
        string digits = Digits(x, d.N, d.Sig, grouped: !n.Plain);
        return digits + (n.Percent ? "%" : n.Unit.IsNone || n.Unit.IsAny ? "" : " " + n.Unit);
    }

    // The digits of a number: rounded half away from zero, as by hand; of significant figures, the places counted
    // from the number as rounded (9.996 to 3 is 10.0).
    static string Digits(decimal x, int n, bool sig, bool grouped)
    {
        int places = n;
        decimal rounded;
        if (!sig) rounded = Math.Round(x, places, MidpointRounding.AwayFromZero);
        else
        {
            rounded = Significant(x, n);
            places = rounded == 0 ? n - 1 : Math.Max(0, n - 1 - Magnitude(rounded));
        }
        string pattern = (grouped ? "#,##0" : "0") + (places > 0 ? "." + new string('0', places) : "");
        return rounded.ToString(pattern, CultureInfo.InvariantCulture);
    }

    // The power of ten of a number's first digit (52.1: 1; 0.035: -2).
    static int Magnitude(decimal x)
    {
        x = Math.Abs(x);
        int m = 0;
        if (x >= 1) while (x >= 10) { x /= 10; m++; }
        else while (x < 1) { x *= 10; m--; }
        return m;
    }

    static decimal Significant(decimal x, int n)
    {
        if (x == 0) return 0;
        int places = n - 1 - Magnitude(x);
        if (places >= 0) return Math.Round(x, Math.Min(places, 28), MidpointRounding.AwayFromZero);
        decimal scale = 1;
        for (int i = 0; i < -places; i++) scale *= 10;
        return Math.Round(x / scale, MidpointRounding.AwayFromZero) * scale;
    }

    /// <summary>
    /// A number and its uncertainty, `9.794 ± 0.035 m/s²`: the uncertainty to two significant figures, the number to the
    /// same place, the unit once at the end. Null and why, when the two are not a number and its uncertainty.
    /// </summary>
    public static (string? Said, string? Wrong) PlusMinus(Value value, Value uncertainty)
    {
        if (value is not NumberValue v || uncertainty is not NumberValue u) return (null, "both sides of ± are numbers: the value, then its uncertainty");
        if (v.Percent != u.Percent || !u.Unit.IsNone && !u.Unit.IsAny && !Unit.Compatible(v.Unit, u.Unit))
            return (null, $"the uncertainty is in another unit than the value ({(u.Percent ? "%" : u.Unit.ToString())}, {(v.Percent ? "%" : v.Unit.ToString())}): the same unit, or a plain number");
        decimal scale = v.Percent ? 100 : 1, x = v.N * scale, e = Math.Abs(u.N) * scale;
        string unit = v.Percent ? "%" : v.Unit.IsNone || v.Unit.IsAny ? "" : " " + v.Unit;
        if (e == 0) return ($"{Digits(x, Math.Max(0, Places(x)), sig: false, grouped: true)} ± 0{unit}", null);
        var two = Significant(e, 2);
        int places = Math.Max(0, 1 - Magnitude(two));
        return ($"{Digits(x, places, sig: false, grouped: true)} ± {Digits(two, places, sig: false, grouped: true)}{unit}", null);
    }

    // How many places a number has as written (2.50: 2), to 12.
    static int Places(decimal x) => Math.Min((decimal.GetBits(x)[3] >> 16) & 0xFF, 12);

    // Each `places` and `sig`: of a column the table has, or of a value of the book.
    void SayDigits()
    {
        foreach (var t in Tables.Where(t => t.Decl.Digits.Count > 0))
            foreach (var (name, d) in t.Decl.Digits)
                if (t.Find(name) == null) Error("SR274", $"`{(d.Sig ? "sig" : "places")} {name}`: '{t.Name}' has no column '{name}' (columns: {ColumnNames(t)})", d.At, t.Name);
        foreach (var (name, d) in Decl.Digits)
            if (Decl.Values.All(v => v.Name != name))
                Error("SR274", $"`{(d.Sig ? "sig" : "places")} {name}` at the margin is of a value, and the book has no value '{name}'{(Decl.Tables.Any(t => t.Cols.Any(c => c.Name == name)) ? ": a column is said under its table" : "")}", d.At);
    }
}
