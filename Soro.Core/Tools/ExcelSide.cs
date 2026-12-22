using System.Globalization;
using System.Text;

namespace Soro;

/// <summary>
/// What one side of a comparison may hold, as far as Excel compares it otherwise than the book.
///
/// Texts: to the book two are the same when every letter is; to Excel's <c>=</c>, MATCH and COUNTIF also <c>a</c> and
/// <c>A</c>, an é of one letter and of two, a text with and without a soft hyphen; and MATCH and COUNTIF read <c>*</c>,
/// <c>?</c> and <c>~</c> as wildcards. EXACT alone tells what the book tells.
///
/// Empty cells: to the book one is neither 0 nor false, nor less or more than anything; to Excel an empty cell is 0 and
/// FALSE, and the "" a formula gives for one is more than every number.
///
/// Tried on Excel itself: DESIGN.md §11.381.
/// </summary>
sealed class ExcelSide
{
    /// <summary>Texts not known before the formula is calculated (left(名, 1)).</summary>
    public static readonly ExcelSide Any = new() { Wild = true, Read = true };

    // Each text as Excel has it, with the text it was; those that more than one text comes to. (Their hashes: a column of
    // messages held whole, and once more folded, is hundreds of megabytes.)
    readonly Dictionary<ulong, ulong> _folded = [];
    readonly HashSet<ulong> _several = [];

    /// <summary>Whether a text is there that MATCH and COUNTIF do not look for as it is: a wildcard, or more than 255 letters.</summary>
    public bool Wild { get; private set; }

    /// <summary>Whether a text is there that COUNTIF may read as a number, a date or a condition: "01" is "1" to it, and ">5" is every number over 5.</summary>
    public bool Read { get; private set; }

    /// <summary>Whether an empty cell is there.</summary>
    public bool Empty { get; private set; }

    /// <summary>Whether what Excel takes an empty cell for is there: 0, or false.</summary>
    public bool Nought { get; private set; }

    /// <summary>A part of a cell that may be empty (日.month): a number or a text, not known which.</summary>
    public static readonly ExcelSide PartOfEmpty = new() { Empty = true, Nought = true };

    /// <summary>Whether any text is there.</summary>
    public bool Texts => this == Any || _folded.Count > 0;

    /// <summary>Whether two texts are there that Excel takes for one.</summary>
    public bool Blurred => this == Any || _several.Count > 0;

    public static ExcelSide Of(params IEnumerable<string> texts)
    {
        var made = new ExcelSide();
        foreach (var t in texts) made.Add(t);
        return made;
    }

    /// <summary>One more value the side may hold, as its cell in the workbook has it.</summary>
    public ExcelSide Add(Value held, Workbook wb)
    {
        if (held is TextValue or RowValue) Add(wb.KeyText(held));
        Empty |= held is EmptyValue;
        Nought |= held is NumberValue { N: 0 } or BoolValue { B: false } || held is SpanValue { S.Ticks: 0 };
        return this;
    }

    void Add(string text)
    {
        ulong fold = Hash(Fold(text)), own = Hash(text);
        if (!_folded.TryAdd(fold, own) && _folded[fold] != own) _several.Add(fold);
        Wild |= text.Length > 255 || text.AsSpan().ContainsAny('*', '?', '~');
        Read |= text.Length > 0 && (text[0] is '<' or '>' or '=' || text.Any(char.IsDigit)
            || text.Equals("true", StringComparison.OrdinalIgnoreCase) || text.Equals("false", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What either of two expressions may come to. Null: not known, nor that it is text.</summary>
    public static ExcelSide? Either(ExcelSide? a, ExcelSide? b)
    {
        if (a == null || b == null) return (a ?? b) is { Texts: true } ? Any : null;
        if (a == Any || b == Any) return Any;
        var both = new ExcelSide { Wild = a.Wild || b.Wild, Read = a.Read || b.Read, Empty = a.Empty || b.Empty, Nought = a.Nought || b.Nought };
        foreach (var side in (ExcelSide[])[a, b])
        {
            foreach (var (fold, own) in side._folded)
                if (!both._folded.TryAdd(fold, own) && both._folded[fold] != own) both._several.Add(fold);
            both._several.UnionWith(side._several);
        }
        return both;
    }

    /// <summary>Whether Excel may take a text of the one side for another of the other. (What is not known, beside a text, is a text.)</summary>
    public static bool Mistaken(ExcelSide? a, ExcelSide? b)
    {
        if (a is not { Texts: true } && b is not { Texts: true }) return false;
        a ??= Any;
        b ??= Any;
        if (!a.Texts || !b.Texts) return false;
        if (a == Any || b == Any) return true;
        var (few, many) = a._folded.Count <= b._folded.Count ? (a, b) : (b, a);
        foreach (var (fold, own) in few._folded)
            if (many._folded.TryGetValue(fold, out var other) && (other != own || few._several.Contains(fold) || many._several.Contains(fold))) return true;
        return false;
    }

    /// <summary>Whether Excel may take an empty cell of the one side for a 0 or a false of the other. (What is not known may be one.)</summary>
    public static bool EmptyForNought(ExcelSide? a, ExcelSide? b) =>
        a is { Empty: true } && b is null or { Nought: true } || b is { Empty: true } && a is null or { Nought: true };

    // A text as Excel has it, or further: two texts it takes for one come to one here. (Some it tells apart do too, ① and
    // 1: then EXACT is written where = would have done.)
    static string Fold(string text)
    {
        if (Ascii.IsValid(text)) return text.ToUpperInvariant();
        string apart;
        try { apart = text.Normalize(NormalizationForm.FormKD); }
        catch (ArgumentException) { apart = text; }     // (half of a pair of surrogates)
        var made = new StringBuilder(apart.Length);
        foreach (var c in apart)
            switch (c)
            {
                case 'ß' or 'ẞ': made.Append("SS"); break;
                case 'æ' or 'Æ': made.Append("AE"); break;
                case 'œ' or 'Œ': made.Append("OE"); break;
                case 'þ' or 'Þ': made.Append("TH"); break;
                case >= '︀' and <= '️': break;
                default:
                    if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format) made.Append(char.ToUpperInvariant(c));
                    break;
            }
        return made.ToString();
    }

    // (FNV-1a, 64 bits: the same on every run, as what is written is.)
    static ulong Hash(string text)
    {
        ulong h = 14695981039346656037;
        foreach (var c in text) h = (h ^ c) * 1099511628211;
        return h;
    }
}
