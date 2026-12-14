using System.Buffers;
using System.Text;

namespace Soro;

/// <summary>
/// A space a book writes finds any kind of space the data writes: the no-break space (U+00A0), the wide space of
/// Japanese text (U+3000), the thin and narrow ones (the space separators of Unicode). Of what searches a text by a
/// text written in the book (`has`, `starts`, `ends`, `leftOf`, `rightOf`, `replace`) and by a pattern (`match`,
/// `pattern`, `lines`, `above`). What compares (`=`, `in`, a key) compares what is written, as it is.
/// (A log wrote `Cubase16&#160;with senderID`, a no-break space between the two words. `leftOf(…, " with senderID")`
/// gave the text whole, `match(…, "client (.+?) with")` was empty on every row, and `has "Cubase16 with"` was false:
/// in an answer the two spaces look the same, and the session told its user that Soro was wrong. DESIGN.md §11.166.)
/// A space of another kind written in the book itself is looked for as it is.
/// </summary>
internal static class AnySpace
{
    // The space separators of Unicode but the space itself: one character each, of the plane a `char` is.
    const string Kinds = "               　";
    // (As a class of a pattern writes them.)
    const string InClass = @"   -   　";
    static readonly SearchValues<char> Others = SearchValues.Create(Kinds);

    /// <summary>Whether a text holds a space of another kind than the one a keyboard writes.</summary>
    public static bool Holds(ReadOnlySpan<char> text) => text.IndexOfAny(Others) >= 0;

    /// <summary>Where the first of them is, or -1.</summary>
    public static int First(ReadOnlySpan<char> text) => text.IndexOfAny(Others);

    /// <summary>The text with each of them a space: as long as it was, each character where it was. The same string where it holds none.</summary>
    public static string Plain(string text)
    {
        int first = text.AsSpan().IndexOfAny(Others);
        if (first < 0) return text;
        return string.Create(text.Length, (text, first), static (made, of) =>
        {
            of.text.CopyTo(made);
            for (int i = of.first; i < made.Length; i++) if (Others.Contains(made[i])) made[i] = ' ';
        });
    }

    /// <summary>
    /// The text to look in for <paramref name="part"/>: with its spaces of other kinds made spaces, when the part
    /// writes a space (and none of another kind itself). Places in it are places in the text.
    /// </summary>
    public static string For(string whole, string part) =>
        part.Contains(' ') && Holds(whole) && !Holds(part) ? Plain(whole) : whole;

    /// <summary>What a space of that kind is called, with its number: `a no-break space (U+00A0)`.</summary>
    public static string Name(char space) => (space switch
    {
        ' ' => "a no-break space",
        '　' => "an ideographic (full-width) space",
        ' ' => "a narrow no-break space",
        ' ' => "a thin space",
        _ => "a space of another kind",
    }) + $" (U+{(int)space:X4})";

    /// <summary>
    /// A pattern whose spaces find any kind of space: each space written in it, outside a class, the class of them
    /// all; a class that holds a space holds them all. What is written after a `\` is as it is, and so is a pattern
    /// that tells its own blanks to be passed over (`(?x)`). The same string where it writes no space.
    /// </summary>
    public static string Pattern(string pattern)
    {
        if (!pattern.Contains(' ') || System.Text.RegularExpressions.Regex.IsMatch(pattern, @"\(\?[a-wyz]*x")) return pattern;
        var sb = new StringBuilder(pattern.Length + 48);
        int depth = 0;          // how deep in classes (`[a-z-[aeiou]]` is two)
        bool spaced = false;    // the outermost class holds a space
        bool dash = false;      // what was last written in it is a `-` as it is (not after a `\`)
        for (int i = 0; i < pattern.Length; i++)
        {
            char ch = pattern[i];
            if (ch == '\\' && i + 1 < pattern.Length) { sb.Append(ch).Append(pattern[++i]); dash = false; continue; }
            if (depth == 0)
            {
                if (ch == ' ') { sb.Append("[ ").Append(InClass).Append(']'); continue; }
                sb.Append(ch);
                if (ch != '[') continue;
                depth = 1;
                spaced = dash = false;
                // (A `]` straight after the opening, or after its `^`, is a character of the class.)
                if (i + 1 < pattern.Length && pattern[i + 1] == '^') sb.Append(pattern[++i]);
                if (i + 1 < pattern.Length && pattern[i + 1] == ']') sb.Append(pattern[++i]);
                continue;
            }
            if (ch == '[' && pattern[i - 1] == '-')
            {
                // (What is taken from a class, `[\w -[_]]`, is written last in it: the spaces go before it.)
                if (depth == 1 && spaced) { sb.Insert(sb.Length - 1, InClass); spaced = false; }
                depth++;
                sb.Append(ch);
                continue;
            }
            if (ch == ']')
            {
                // (At its end, not where the space stands: `[ -~]` is a range that begins at the space. Before a `-` that
                // ends it, which is a character: after it, the spaces would make it a range, `[ -]` all from the space on.)
                if (--depth == 0 && spaced) sb.Insert(dash ? sb.Length - 1 : sb.Length, InClass);
                sb.Append(ch);
                dash = false;
                continue;
            }
            spaced |= ch == ' ' && depth == 1;
            dash = ch == '-' && depth == 1;
            sb.Append(ch);
        }
        return sb.ToString();
    }
}
