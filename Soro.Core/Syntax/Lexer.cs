using System.Globalization;
using System.Text.RegularExpressions;

namespace Soro.Syntax;

public enum Tok { Number, String, Date, Month, Name, Sym, End, DateTime, Span, Unit }

public readonly record struct Token(
    Tok Kind, string Text, int Start, int End, decimal Number = 0, Unit? Unit = null, bool Percent = false);

/// <summary>
/// What cannot be read. <see cref="Inner"/>: of a statement of several lines (a text), the line of it that is wrong, from its first.
/// <see cref="Formula"/>: the formula it is of, when a formula could not be read (SR111); <see cref="From"/> and
/// <see cref="To"/>: where in that formula the reading stopped, -1 when it is not one place (DESIGN.md §11.223).
/// </summary>
public sealed class SyntaxException(string message, int inner = 0) : Exception(message)
{
    public int Inner => inner;
    public string? Formula { get; init; }
    public int From { get; init; } = -1;
    public int To { get; init; } = -1;

    /// <summary>Of a line's words (SR110): the piece of the line that is wrong, as it is written there (a name that is no name).</summary>
    public string? Written { get; init; }

    /// <summary>At a place of the text being read: the formula is said when the whole of it is known (<see cref="ExprParser.Parse"/>).</summary>
    public static SyntaxException At(string message, int from, int to) => new(message) { From = from, To = Math.Max(to, from) };

    /// <summary>The same, said again (a statement read before), or with another message.</summary>
    public SyntaxException Again(string? message = null) => new(message ?? Message, Inner) { Formula = Formula, From = From, To = To, Written = Written };
}

public static partial class Lexer
{
    public static bool IsNameStart(char c) => char.IsLetter(c) || c == '_';
    public static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c == '_';
    public static bool IsName(string s) => s.Length > 0 && IsNameStart(s[0]) && s.All(IsNameChar);

    // `Agent.log:120`, `internal/Agent0.log:37245` written bare where the colon at `colon` is: the place, or null. A file's
    // name before it (a letter in it, a point, no blank or bracket) and a line's number after it.
    static string? PlaceBefore(string s, int colon)
    {
        int from = colon;
        while (from > 0 && !char.IsWhiteSpace(s[from - 1]) && s[from - 1] is not ('(' or '[' or ',' or '"' or '=')) from--;
        int to = colon + 1;
        while (to < s.Length && char.IsDigit(s[to])) to++;
        string file = s[from..colon];
        return to > colon + 1 && file.Contains('.') && file.Any(char.IsLetter) ? s[from..to] : null;
    }

    [GeneratedRegex(@"\G([0-9]{4})-([0-9]{2})-([0-9]{2})(?![0-9])")]
    private static partial Regex DateRx();

    // A day and a time: 2027-01-31T10:24, 2027-01-31T10:24:19, and as a log writes it, with a blank: 2027-01-31 10:24:19.
    // (A date followed by a blank and a time can be nothing else in a formula: a time alone is no word of it.)
    [GeneratedRegex(@"\G[0-9]{4}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}(?::[0-9]{2}(?:\.[0-9]{1,7})?)?(?![0-9:.])")]
    private static partial Regex DateTimeRx();

    [GeneratedRegex(@"\G([0-9]{4})-([0-9]{2})(?![0-9-])")]
    private static partial Regex MonthRx();

    /// <summary>Said of a number of more digits than a number holds, a length of time of more years than a time holds.</summary>
    public const string TooLarge = "a number in the formula is too large: a number holds 28 digits, a length of time some 29,000 years";

    /// <summary>Said where a formula holds `\"` and cannot be read: how a quote inside a text is written (DESIGN.md §11.301).</summary>
    const string NotBackslash = "a text with a quote in it stands between backquotes, `Started \"` (not \\\"); in a pattern, \\x22 finds one too";

    // A text is written one way: between quotes, "Started", or, when it has a quote in it, between backquotes, as a log
    // writes it, `tracked process ""C:\…\app.exe" -run"`. A backquote inside backquotes is written twice. A quote was
    // written twice inside quotes before ("Started """), as CSV and SQL write it (§11.107): a text of a log that has
    // `""` was `""""`, and the answers wrote a value so too, where how many quotes the log has was not to be read.
    // Asked for four times (r47, r65, r67 and before). Two marks for one text would be two ways of writing it: a text
    // has one, by whether a quote is in it. DESIGN.md §11.301.

    /// <summary>The marks a text stands between: a quote, or a backquote for a text with a quote in it.</summary>
    public static bool IsTextMark(char c) => c is '"' or '`';

    /// <summary>A text as a book writes it: between quotes, or between backquotes when it has a quote in it.</summary>
    public static string Literal(string text) =>
        text.Contains('"') ? "`" + text.Replace("`", "``") + "`" : "\"" + text + "\"";

    /// <summary>
    /// Steps over one character of a line, keeping whether it is inside a text: <paramref name="open"/> is the mark the
    /// text was opened with, or '\0' outside one. (A backquote written twice inside backquotes closes and opens again:
    /// inside all the same.) True: the character is inside a text, or is one of its marks.
    /// </summary>
    public static bool Step(ref char open, char ch)
    {
        if (open == '\0') { if (IsTextMark(ch)) { open = ch; return true; } return false; }
        if (ch == open) open = '\0';
        return true;
    }

    /// <summary>Whether a text is open at a place of a line: opened before it, and not closed.</summary>
    public static bool Inside(string line, int at)
    {
        char open = '\0';
        for (int i = 0; i < at && i < line.Length; i++) Step(ref open, line[i]);
        return open != '\0';
    }

    /// <summary>The texts of a formula, whole with their marks: to take them out before looking at its words.</summary>
    [GeneratedRegex("\"[^\"]*\"|`(?:[^`]|``)*`")]
    public static partial Regex Texts();

    /// <summary>A line with each text in it put as "" (its words left as they are).</summary>
    public static string WithoutTexts(string line) => Texts().Replace(line, "\"\"");

    /// <summary>
    /// The text that begins at <paramref name="open"/> (a quote or a backquote): what it says, and the place after its
    /// closing mark; or, when it cannot be read, why, and the place to say it of.
    /// </summary>
    public static (string? Text, int End, string? Wrong) ReadText(string s, int open)
    {
        char mark = s[open];
        var text = new System.Text.StringBuilder();
        int close = open + 1;
        if (mark == '`')
        {
            for (; close < s.Length; close++)
            {
                if (s[close] != '`') { text.Append(s[close]); continue; }
                if (close + 1 < s.Length && s[close + 1] == '`') { text.Append('`'); close++; continue; }
                break;
            }
            if (close >= s.Length) return (null, s.Length, "a text is not closed with `");
            string said = text.ToString();
            // (One way for a text: of one with no quote in it, the quotes.)
            if (!said.Contains('"')) return (null, close + 1, $"a text with no quote in it stands between quotes: \"{said}\" (backquotes are for a text that has a quote in it)");
            return (said, close + 1, null);
        }
        close = s.IndexOf('"', open + 1);
        if (close < 0)
            return (null, s.Length, s.Contains("\\\"") ? "a text is not closed with \": " + NotBackslash : "a text is not closed with \"");
        // (A quote written twice inside: the text as it was meant, between backquotes.)
        if (close + 1 < s.Length && s[close + 1] == '"')
        {
            for (close = open + 1; close < s.Length; close++)
            {
                if (s[close] != '"') { text.Append(s[close]); continue; }
                if (close + 1 < s.Length && s[close + 1] == '"') { text.Append('"'); close++; continue; }
                break;
            }
            string meant = text.ToString();
            return (null, Math.Min(close + 1, s.Length), meant.Length == 0
                ? "a quote stands between backquotes: `\"`"
                : $"a text with a quote in it stands between backquotes, as it is written: {Literal(meant)} (a quote is not written twice)");
        }
        return (s[(open + 1)..close], close + 1, null);
    }

    /// <summary>
    /// A whole piece of a line that is one text (`format "…"`, `folder "…"`): what it says. Null when it is no text
    /// (<paramref name="wrong"/> null), or one that cannot be read (why, in <paramref name="wrong"/>).
    /// </summary>
    public static string? WholeText(string piece, out string? wrong)
    {
        wrong = null;
        piece = piece.Trim();
        if (piece.Length < 2 || !IsTextMark(piece[0])) return null;
        var (text, end, why) = ReadText(piece, 0);
        if (why != null) { wrong = why; return null; }
        // (Quotes written inside quotes as they stand, `format "{a} "{b}""`: as a line took them before, between its
        // first quote and its last. Said, with the text between backquotes.)
        if (end != piece.Length && piece[0] == '"' && piece[^1] == '"')
            wrong = $"a text with a quote in it stands between backquotes, as it is written: {Literal(piece[1..^1])}";
        return end == piece.Length ? text : null;
    }

    static readonly string[] TwoChar = ["??", "!=", "<=", ">="];
    const string OneChar = "()[],.+-*/^=<>";

    public static List<Token> Tokenize(string s)
    {
        var tokens = new List<Token>();
        int i = 0, n = s.Length;
        while (i < n)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }

            if (char.IsAsciiDigit(c))
            {
                try { i = Number(s, i, tokens); }
                catch (OverflowException) { throw new SyntaxException(TooLarge); }
                continue;
            }

            if (IsTextMark(c))
            {
                // A text between quotes, or between backquotes when it has a quote in it (DESIGN.md §11.301).
                var (text, end, wrong) = ReadText(s, i);
                if (wrong != null) throw SyntaxException.At(wrong, i, end);
                tokens.Add(new Token(Tok.String, text!, i, end));
                i = end;
                continue;
            }

            if (IsNameStart(c))
            {
                int j = i;
                while (j < n && IsNameChar(s[j])) j++;
                tokens.Add(new Token(Tok.Name, s[i..j], i, j));
                i = j;
                // `長さ in m/s²`: after `in`, a unit, written as after a number (m², N·m, mg/L, 1/s). Not a list, `in ("a", "b")`.
                // (DESIGN.md §11.190.)
                if (tokens[^1].Text == "in" && tokens.Count > 1)
                {
                    int u = i;
                    while (u < n && s[u] == ' ') u++;
                    // (`A / B in %`: a share as a percentage, as `: %` shows a column. DESIGN.md §11.298.)
                    if (u < n && s[u] == '%')
                    {
                        tokens.Add(new Token(Tok.Unit, "%", u, u + 1));
                        i = u + 1;
                        continue;
                    }
                    if (u < n && (IsNameStart(s[u]) || s[u] == '1' && u + 1 < n && s[u + 1] == '/'))
                    {
                        int k = u;
                        bool InUnit(int at) => at < n && (IsNameChar(s[at]) || Unit.IsPowerOrPoint(s[at]) && (s[at] != '·' || at + 1 < n && IsNameStart(s[at + 1])));
                        if (s[k] == '1') k++;
                        while (InUnit(k)) k++;
                        while (k + 1 < n && s[k] == '/' && IsNameStart(s[k + 1])) { k++; while (InUnit(k)) k++; }
                        // (Followed by `(`, a call; by `.`, a name's part: neither is a unit.)
                        int after = k;
                        while (after < n && s[after] == ' ') after++;
                        if (after >= n || s[after] is not ('(' or '.' or '['))
                        {
                            tokens.Add(new Token(Tok.Unit, s[u..k], u, k));
                            i = k;
                        }
                    }
                }
                continue;
            }

            var two = i + 1 < n ? s.Substring(i, 2) : "";
            if (TwoChar.Contains(two)) { tokens.Add(new Token(Tok.Sym, two, i, i + 2)); i += 2; continue; }
            if (OneChar.Contains(c)) { tokens.Add(new Token(Tok.Sym, c.ToString(), i, i + 1)); i++; continue; }

            // (`after Agent.log:120`: where a row is written, copied from the column `at`. In a formula and a question a place is
            // a text, as `全体["Agent.log:120"]` is, and so it is in the line of the book that bookmarks it, `mark at "Agent.log:120"`.
            // DESIGN.md §11.321, §11.441.)
            if (c == ':' && PlaceBefore(s, i) is { } place)
                throw SyntaxException.At($"a place is written in quotes, as a text: \"{place}\" (where a row is written, as the column `at` gives it)", i, i + 1);
            // (`"(\"key\"[\s\S]*)"`: the text ended at the first `\"`, and the `\` of the second stands outside any.)
            // (`failed ? "failed" : "other"`, as other languages choose between two: it was the character and no more.
            // Soro-Lab r131.)
            if (c == '?') throw SyntaxException.At("unexpected character '?': one of two values by a condition is if(CONDITION, A, B)", i, i + 1);
            throw SyntaxException.At($"unexpected character '{c}'" + (s.Contains("\\\"") ? ": " + NotBackslash : ""), i, i + 1);
        }
        tokens.Add(new Token(Tok.End, "", n, n));
        return tokens;
    }

    // 80000, 4_000_000, 1.5, 400万円, 10%, 12人日, 80000円/人日, 2027-01-10, 2027-01
    static int Number(string s, int i, List<Token> tokens)
    {
        int n = s.Length;

        var at = DateTimeRx().Match(s, i);
        if (at.Success && Workbook.TryDateTime(at.Value, out _))
        {
            tokens.Add(new Token(Tok.DateTime, at.Value, i, i + at.Length));
            return i + at.Length;
        }

        var m = DateRx().Match(s, i);
        if (m.Success)
        {
            // (Written as a day, it is one: 2027-02-30 is not 2027 - 2 - 30.)
            if (!DateOnly.TryParseExact(m.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                throw SyntaxException.At($"'{m.Value}' is no day of the calendar", i, i + m.Length);
            tokens.Add(new Token(Tok.Date, m.Value, i, i + m.Length));
            return i + m.Length;
        }
        m = MonthRx().Match(s, i);
        if (m.Success && int.Parse(m.Groups[1].Value) >= 1900)
        {
            // (Written as a month, it is one, as a day is: `2027-13` was 2027 - 13, 2014, and a `value 締め = 2027-13`
            // went on as that number.)
            if (int.Parse(m.Groups[2].Value) is not (>= 1 and <= 12)) throw SyntaxException.At($"'{m.Value}' is no month of the calendar", i, i + m.Length);
            tokens.Add(new Token(Tok.Month, m.Value, i, i + m.Length));
            return i + m.Length;
        }

        // `0x103`, `0xe0000201`: a number written in hex, as a log writes its codes (`hex(コード) = 0x103`). §11.158.
        if (s[i] == '0' && i + 2 < n + 0 && s[i + 1] is 'x' or 'X' && Uri.IsHexDigit(s[i + 2]))
        {
            int h = i + 2;
            while (h < n && Uri.IsHexDigit(s[h])) h++;
            if (h - i - 2 > 16 || h < n && IsNameChar(s[h])) throw SyntaxException.At($"'{s[i..Math.Min(n, h + 1)]}' is no number in hex: 0x and up to sixteen of 0-9 and a-f", i, Math.Min(n, h + 1));
            tokens.Add(new Token(Tok.Number, s[i..h], i, h, (decimal)ulong.Parse(s[(i + 2)..h], NumberStyles.HexNumber, CultureInfo.InvariantCulture), Unit.None, false));
            return h;
        }
        int j = i;
        while (j < n && (char.IsAsciiDigit(s[j]) || s[j] == '_')) j++;
        if (j + 1 < n && s[j] == '.' && char.IsAsciiDigit(s[j + 1]))
        {
            j++;
            while (j < n && char.IsAsciiDigit(s[j])) j++;
        }
        decimal value = decimal.Parse(s[i..j].Replace("_", ""), CultureInfo.InvariantCulture);

        if (j < n && s[j] is '万' or '億' or '兆' && j < n)
        {
            value *= s[j] switch { '万' => 10_000m, '億' => 100_000_000m, _ => 1_000_000_000_000m };
            j++;
        }

        var unit = Unit.None;
        bool percent = false;
        if (j < n && s[j] == '%')
        {
            value /= 100;
            percent = true;
            j++;
        }
        else if (j < n && IsNameStart(s[j]))
        {
            int u = j;
            // (A unit's own letters beside a name's: a power written small, m², and the point between two, N·m.)
            bool InUnit(int k) => k < n && (IsNameChar(s[k]) || Unit.IsPowerOrPoint(s[k]) && (s[k] != '·' || k + 1 < n && IsNameStart(s[k + 1])));
            while (InUnit(j)) j++;
            while (j + 1 < n && s[j] == '/' && IsNameStart(s[j + 1]))
            {
                j++;
                while (InUnit(j)) j++;
            }
            // A length of time: 250ms, 90s, 10min, 1.5h, 3d (these five words are not units). Its number is its seconds.
            if (!percent && Workbook.SpanSeconds(s[u..j]) is { } seconds)
            {
                tokens.Add(new Token(Tok.Span, s[i..j], i, j, value * seconds));
                return j;
            }
            Unit.TryParse(s[u..j], out unit);
        }

        tokens.Add(new Token(Tok.Number, s[i..j], i, j, value, unit, percent));
        return j;
    }
}
