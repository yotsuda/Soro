using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;

namespace Soro;

/// <summary>
/// A text file each line of which is read by a regular expression (a log written as text: `2027-01-05 10:00:01
/// [ERROR] connection lost`): the book says the pattern (`pattern "(?&lt;時刻&gt;\S+ \S+) \[(?&lt;重さ&gt;\w+)\] (?&lt;内容&gt;.*)"`),
/// and its named groups are the columns, in their order. A line the pattern does not find goes on the row above,
/// in its last column (the lines of a stack trace under the line that says the error); one before the first row
/// is a row of its own, in the last column. Empty lines between rows are left out.
///
/// As for rows of JSON and columns at fixed places, the rows are set out as a CSV file (kept: see MadeFiles), with a
/// line of names over them, and everything that reads a CSV file reads that. A row stands on the line of the CSV
/// file that its first line of the text has (the lines that go on it are inside its last cell): so the line of a
/// row is its line in the text. For reading: nothing is written back to such a file.
/// </summary>
public static partial class PatternRows
{
    static void Delete(string file)
    {
        try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // (A space a pattern writes finds any kind of space, a no-break space among them: DESIGN.md §11.166.)
    static Regex Compiled(string pattern) => new(AnySpace.Pattern(pattern), RegexOptions.CultureInvariant, Patience);
    /// <summary>How long a pattern may take on one line before it is given up, here as in a book (SR303).</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);
    // (For reading every line of a large file: compiled, once for a pattern.)
    // (One for each thread: a Regex keeps one runner, and the threads that read the pieces of a file side by side, asking
    // one Regex, made a runner each for every line.)
    [ThreadStatic] static Dictionary<string, Regex>? _fast;
    internal static Regex Reading(string pattern)
    {
        _fast ??= [];
        if (!_fast.TryGetValue(pattern, out var rx)) _fast[pattern] = rx = new Regex(AnySpace.Pattern(pattern), RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
        return rx;
    }

    /// <summary>
    /// The most of what goes on one row from the lines under it (a stack trace, the body of an answer): it is cut there,
    /// and the cell says so (<see cref="CutMark"/>). A log of answers whose bodies all went on their rows was as large in
    /// memory as on the disk.
    /// </summary>
    public const int MostCarried = 500;

    /// <summary>
    /// What a cell says where it was cut, then how many more lines it would have had and a number that tells what was
    /// left out (`, 2 more lines left out, rest 3fa9c21b77e0`: see FoldBy): what stands past it is in the file alone,
    /// and is read from there by what searches the cell (Workbook.Whole). DESIGN.md §11.117, §11.134, §11.466.
    /// </summary>
    public static readonly string CutMark = $"… cut at {MostCarried} characters";

    // Of a line that is cut, how far past the cut it is looked at for a secret the cut would fall in.
    const int SecretReach = 8192;

    // ---- what a cell that was cut leaves out, told by a number in its mark (DESIGN.md §11.466) ----
    //
    // Two rows whose lines begin alike and differ past the 500 characters held the very same text, the mark and all,
    // and were one to all that holds a cell against another: one key of a pivot, one value of countDistinct, `=` each
    // other (the same exception with other frames further in). The mark ends with a number of what was left out,
    // `, rest 3fa9c21b77e0`: the cells are then the same text when the rows are, and nothing that compares them is
    // changed. Of each line, what of it did not go on the row; of the lines of a row, each folded into the one before,
    // in their order. (Empty lines are not told: how many there are is in the line breaks the cell keeps.) A piece's
    // head (Head) tells its lines the same way before it is known what the row holds: a line it keeps is cut where it
    // is put, so what stands past all that is kept of it (LooksAt) is told apart, when it is read; and the lines it
    // only counts are left out whole, folded among themselves, to be folded onto the row's as one.
    // (Told with a number of this machine's own, MadeFiles.Key: the mark is written out, in a page handed on, and
    // without that number it says nothing of a secret that stands past the cut.)
    const int LooksAt = MostCarried + SecretReach;
    const ulong FoldBy = 0x9E3779B97F4A7C15;

    static ulong Told(ReadOnlySpan<char> text)
    {
        // (Four characters at a time, as one number: a character at a time, a log of bodies longer than a row keeps was
        // read a third slower, 192 ms to 264 of 130 MB. Each step is spread downward too, for what is told is kept by
        // its upper digits.)
        const ulong By = 1099511628211;
        ulong told = 14695981039346656037 ^ MadeFiles.Key;
        var fours = System.Runtime.InteropServices.MemoryMarshal.Cast<char, ulong>(text);
        foreach (ulong four in fours) { told = (told ^ four) * By; told ^= told >> 29; }
        foreach (char c in text[(fours.Length * 4)..]) { told = (told ^ c) * By; told ^= told >> 29; }
        return told;
    }

    // What of a line stands past all a head keeps of it; 0 of one that has nothing there.
    static ulong TailOf(ReadOnlySpan<char> line) => line.Length > LooksAt ? Told(line[LooksAt..]) : 0;

    // What a line leaves out that `fits` of its characters went on the row of: the line as far as is looked at, and its tail.
    static ulong LeftOutOf(ReadOnlySpan<char> line, int fits, ulong tail) => Told(line[fits..Math.Min(line.Length, LooksAt)]) * FoldBy + tail;

    // How much of a line goes on a row that has room for so much of it, and not for all: not half of a character, and not
    // the first part of a secret, which `mask secrets` would not know for one any more (a JWT without its signature) and
    // would show. The line as far as SecretReach past the room is all that is looked at.
    static int Fit(ReadOnlySpan<char> line, int room)
    {
        int cut = char.IsHighSurrogate(line[room - 1]) ? room - 1 : room;
        return Workbook.BeforeSecret(line[..Math.Min(line.Length, room + SecretReach)], cut);
    }

    /// <summary>The names of the columns a pattern makes: its named groups, in their order.</summary>
    public static string[] Names(string pattern) => [.. Compiled(pattern).GetGroupNames().Where(n => !int.TryParse(n, out _))];

    /// <summary>The columns a table read by a pattern has: its groups, then the column `rest` names, if it names one.</summary>
    public static string[] Names(string pattern, string? rest) => rest == null ? Names(pattern) : [.. Names(pattern), rest];

    /// <summary>
    /// Where on a line of the book a pattern names a group, and calls it back: each place of the name itself in
    /// `(?<NAME>`, `(?'NAME'`, `\k<NAME>` and `\k'NAME'` (From..To, characters of the line). The first is where it is named.
    /// </summary>
    public static List<(int From, int To)> NameSpans(string line, string name)
    {
        var named = new List<(int From, int To)>();
        var called = new List<(int From, int To)>();
        // (A `format` line names it `{NAME}` or `{NAME:TYPE}`.)
        if (line.TrimStart().StartsWith("format ", StringComparison.Ordinal))
        {
            foreach (var whole in new[] { "{" + name + "}", "{" + name + ":" })
                for (int at = line.IndexOf(whole, StringComparison.Ordinal); at >= 0; at = line.IndexOf(whole, at + 1, StringComparison.Ordinal))
                    named.Add((at + 1, at + 1 + name.Length));
            return [.. named.OrderBy(s => s.From)];
        }
        foreach (var (open, close, into) in new[] { ("(?<", '>', named), ("(?'", '\'', named), (@"\k<", '>', called), (@"\k'", '\'', called) })
        {
            string whole = open + name + close;
            for (int at = line.IndexOf(whole, StringComparison.Ordinal); at >= 0; at = line.IndexOf(whole, at + 1, StringComparison.Ordinal))
                into.Add((at + open.Length, at + open.Length + name.Length));
        }
        return [.. named.OrderBy(s => s.From), .. called.OrderBy(s => s.From)];
    }

    /// <summary>
    /// The pattern a `format` says (`{時刻:datetime} => [{重さ}] {内容}`): each `{NAME}` or `{NAME:TYPE}` a named group,
    /// the rest as it is written, a run of blanks any blanks. A column runs to the next blank (`{NAME:text}`: to what
    /// follows it), the last to the end of the line. `{{` and `}}` are braces. DESIGN.md §11.104.
    /// </summary>
    /// <summary>The types a field of a format is read as: `{時刻:datetime}`, `{n:int}`.</summary>
    public static readonly string[] Types = ["datetime", "date", "time", "int", "number", "word", "hex", "text", "level"];

    // (A `?` after a bracket the line writes, `]` or `)`, says that the tag may be missing, `[{x}]?`, wherever the format is
    // written (`format`, `start`, `find`, `filename`), and nothing else: the letter `?` is `\?` there. Anywhere else it is
    // itself, after a column too: `Client/{版}?` reads 版 up to the `?` of an address. That was refused from §11.405 on, as
    // someone may mean a column some lines leave out, and every reading after it was refused once for an address. One who
    // means that is told all the same: a format so written reads no line (SR256), a `find` finds nothing (SR267), and both
    // say what the `?` is. Soro-Lab r111 to r120, DESIGN.md §11.418.)
    const char QuestionMark = '\u0004';     // the letter, `\?`, while a format is read

    static bool Closes(char c) => c is ']' or ')';

    /// <summary>What is said of a format that finds nothing and writes a `?` straight after a column; "" where it does not.</summary>
    public static string LetterAfterAColumn(string format) => Regex.Match(format, @"(?<!\{)\{[^{}]*\}(?=\?)") is { Success: true } m
        ? $". The `?` after `{m.Value}` is a letter the line writes: what some lines leave out stands in a bracket of its own, `[{m.Value}]?`, and a column that is blank on some lines has its width, `{m.Value.Split(':')[0].TrimEnd('}')}:6}}`" : "";

    // `{版}\?`: the letter is written as it is there, one way.
    static Syntax.SyntaxException NoBackslash(string closed) =>
        new($"`{closed}\\?`: after a column a `?` is itself, `{closed}?` (`\\?` is the letter after a bracket alone, `]\\?`, `)\\?`, where a `?` says that the bracket may be missing)");

    // Where a format has no column: its `\?` made that letter, and a `?` after a bracket refused.
    static string Lettered(string format)
    {
        var text = Regex.Replace(format, @"(?<=[\])])\\\?", QuestionMark.ToString());
        if (text.Contains(@"}\?")) throw NoBackslash("}}");
        if (Regex.Match(text, @"[\])]\?") is { Success: true } closed) throw NothingMissing(text, closed.Index + 1);
        return text;
    }

    static Syntax.SyntaxException NothingMissing(string text, int at)
    {
        int open = at > 1 ? text.LastIndexOf(text[at - 1] == ']' ? '[' : '(', at - 1) : -1;
        string closed = text[(open >= 0 ? open : at - 1)..at].Replace(QuestionMark, '?');
        return new($"`{closed}?`: after a bracket a `?` says that the bracket may be missing, and is so of one that holds one column, with another column after it (`[{{NAME}}]? {{message}}`, `({{NAME}})? {{message}}`). A `?` the line itself writes there: `{closed}\\?`");
    }

    /// <summary>What a line writes, as a format writes it: its braces twice, and a `?` after a bracket as `\?`.</summary>
    public static string Written(string text) => Regex.Replace(text.Replace("{", "{{").Replace("}", "}}"), @"(?<=[\])])\?", @"\?");

    public static string FromFormat(string format)
    {
        static string Of(string type) => type switch
        {
            // (With the zone written after it, `+09:00`, `Z`, `UTC`, straight after it or a blank after: a time's zone is
            // of the time, one column. Taken whole, never given back: a line is read as every other line is.
            // DESIGN.md §11.258.)
            "datetime" => @"(?>\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}(?::\d{2}(?:[.,]\d+)?)?" + ZoneAfter + ")",
            "date" => @"\d{4}[-/]\d{2}[-/]\d{2}",
            "time" => @"\d{1,2}:\d{2}(?::\d{2}(?:[.,]\d+)?)?",
            "int" => @"[+-]?\d+",
            "number" => @"[+-]?\d+(?:[.,]\d+)?",
            "word" => @"\w+",
            // (A code in hex, as it is written: `0x00000103`, `103h`. A text; hex() makes the number of it.)
            "hex" => @"(?:0[xX][0-9A-Fa-f]+|[0-9A-Fa-f]+[hH]?)",
            "text" => ".*?",
            // (A log's level, read as level() writes it: INFO, Information and I are Info. DESIGN.md §11.114.)
            "level" => @"[A-Za-z]+",
            // (A time written another way than Soro reads one, by how it is written: `{時刻:datetime MM/dd/yyyy HH:mm:ss:fff}`,
            // `{時刻:datetime MMM d HH:mm:ss}`. Read by that, and kept as a time is written. DESIGN.md §11.148.)
            // (Its zone after it too, where how it is written says none: `{時刻:datetime MMM d HH:mm:ss yyyy}` of `… 2026 UTC`.)
            // (And a moment kept as a number counted from 1970-01-01 00:00 UTC, `{ts:datetime unixms}`, `{ts:datetime unix}`:
            // what a column's type and `datetime()` say so, said in a format too. DESIGN.md §11.286.)
            _ when type.StartsWith("datetime ", StringComparison.Ordinal) && type["datetime ".Length..].Trim() is var how =>
                Workbook.UnixUnit(how) != null ? @"\d+(?:\.\d+)?" : "(?>" + StampShape(how) + (how.Contains('z') ? "" : ZoneAfter) + ")",
            // (A day written another way, `{晩:date yyyyMMdd}` of a file's name: as a column's type says it, `: date
            // "dd.MM.yyyy"`, and date(TEXT, "FORMAT") takes it. It was refused in a format alone, twice of two readers
            // of the same files. Soro-Lab kits/cases, 2026-12-23 and 2026-12-26.)
            _ when type.StartsWith("date ", StringComparison.Ordinal) => "(?>" + StampShape(type["date ".Length..].Trim()) + ")",
            _ => throw new Syntax.SyntaxException($"'{type}' is no type of a format: {string.Join(", ", Types)} (a time or a day written its own way: datetime MM/dd/yyyy HH:mm:ss, date yyyyMMdd; a column of a width: {{NAME:6}}, {{NAME:level 21}})"),
        };
        static char Closing(char open) => open switch { '[' => ']', '(' => ')', '<' => '>', '{' => '}', '"' => '"', '\'' => '\'', _ => '\0' };
        // One character of a column that runs to what is written after it: any but the start of that, the whole of it as
        // far as its first blank. `{_}|Exp: {}` reads to `|Exp:`, over the `|` before it. It was read to the first letter
        // of what is written, `[^|]`: of `Features|12,13|…|Exp: Tue` the column was nothing (the text begins with a `|`)
        // or stopped at a `|` no `Exp:` follows, and the find was empty on every row without a word. Nothing is given
        // back: the column ends at the first place the text stands, as before where the text is one letter.
        // Soro-Lab r137, DESIGN.md §11.523.
        // (Taken whole, `(?>…)`: a line that is not written so is told at the first such place, not tried again from each
        // character before it.)
        static string UpTo(string after, string many)
        {
            int end = 0;
            while (end < after.Length && !char.IsWhiteSpace(after[end])) end++;
            string first = Regex.Escape(after[..1]).Replace("]", @"\]");
            return end <= 1 ? $"[^{first}]{many}" : $"(?>(?:[^{first}\n]|{Regex.Escape(after[..1])}(?!{Regex.Escape(after[1..end])})){many})";
        }
        var parts = new List<(string? Name, string Text)>();   // a column, or what is written
        var written = new StringBuilder();
        for (int i = 0; i < format.Length; i++)
        {
            char ch = format[i];
            if ((ch == '{' || ch == '}') && i + 1 < format.Length && format[i + 1] == ch) { written.Append(ch); i++; continue; }
            if (ch == '\\' && i > 0 && Closes(format[i - 1]) && i + 1 < format.Length && format[i + 1] == '?') { written.Append(QuestionMark); i++; continue; }
            if (ch == '\\' && i > 0 && format[i - 1] == '}' && i + 1 < format.Length && format[i + 1] == '?')
            {
                string left = format[Math.Max(0, format.LastIndexOf('{', i - 1))..i];
                throw NoBackslash(left.Replace("{" + TakenName, "{"));
            }
            if (ch == '}') throw new Syntax.SyntaxException("a `}` closes no column: write `}}` for a brace");
            if (ch != '{') { written.Append(ch); continue; }
            int close = format.IndexOf('}', i);
            if (close < 0) throw new Syntax.SyntaxException("a column of a format is closed by `}`: {message}");
            if (written.Length > 0) { parts.Add((null, written.ToString())); written.Clear(); }
            var inside = format[(i + 1)..close];
            int colon = inside.IndexOf(':');
            var name = (colon < 0 ? inside : inside[..colon]).Trim();
            if (!Syntax.Lexer.IsName(name)) throw new Syntax.SyntaxException($"'{name}' cannot be the name of a column: {{NAME}} or {{NAME:TYPE}}");
            parts.Add((name, colon < 0 ? "" : inside[(colon + 1)..].Trim()));
            i = close;
        }
        if (written.Length > 0) parts.Add((null, written.ToString()));
        if (!parts.Any(p => p.Name is not (null or Unkept))) throw new Syntax.SyntaxException("name the columns of a line in braces: format \"{time:datetime} {message}\"");
        // A name is one column, written once. Written twice, what was read was put together without a word: `[{x}] [{x}]`
        // of `[UiPath.Oidc] [22.10.3.0]` made x `UiPath.Oidc22.10.3.0`. It is said; what is read and not kept is `{_}`,
        // as often as it is written (DESIGN.md §11.126).
        foreach (var twice in parts.Where(p => p.Name is not (null or Unkept)).GroupBy(p => p.Name).Where(g => g.Count() > 1))
        {
            if (twice.Any(p => p.Text == "zone")) _ = Of("zone");
            throw new Syntax.SyntaxException($"'{twice.Key}' is written {twice.Count()} times in the format, and a name is one column: give each its own ({{{twice.Key}}}, {{{twice.Key}2}}), or write {{{Unkept}}} for what is read and not kept");
        }
        int last = parts.FindLastIndex(p => p.Name != null);
        // (`[{操作}]?`: a tag that some lines write and others do not, with the blanks before it: empty where it is not.
        // DESIGN.md §11.108.)
        var optional = new string?[parts.Count];   // of such a column, the blanks before its bracket
        var bracket = new char[parts.Count];       // and the bracket: `[`, or `(` (`{状態:word}({コード})?`: a code some lines write after a word)
        var begun = new string[parts.Count];       // and what is written in the bracket before the column
        // (`[{タグ}]*`, for tags no one counted: no repeat is read so, and the `*` was a letter no line writes there, so the
        // format read no line at all. As many tags as lines may write, each its own `[{…}]?`: a tag is then not taken
        // from a message that begins with a bracket. DESIGN.md §11.110, §11.127.)
        for (int k = 1; k + 1 < parts.Count; k++)
            if (parts[k].Name is { } tag && parts[k - 1] is { Name: null, Text: [.., '['] } && parts[k + 1] is { Name: null, Text: [']', '*' or '+', ..] } repeat)
                throw new Syntax.SyntaxException($"`[{{{tag}}}]{repeat.Text[1]}` reads no run of tags: a format has `?` alone, for a tag that some lines write and others do not, one for each such tag (`[{{{tag}}}]? [{{{tag}2}}]?`, or `[{{{Unkept}}}]?` for one not kept; soro_inspectFile says how many the lines write). A `{repeat.Text[1]}` the lines themselves write there is read by a `pattern`");
        for (int k = 1; k + 1 < parts.Count; k++)
            // (`[robot-request-id={要求ID}]?`: what the tag begins with, written: a tag that begins so. Another tag at its
            // place is not taken for it, and is left to the columns after. A tag named by its place alone, `[{操作}]?`,
            // holds whatever tag stands there. DESIGN.md §11.170.)
            if (parts[k].Name != null && k != last && parts[k - 1] is { Name: null, Text: var before } && before.LastIndexOfAny(['[', '(']) is >= 0 and var open
                && !before[(open + 1)..].Any(ch => char.IsWhiteSpace(ch) || ch is '[' or ']' or '(' or ')')
                && parts[k + 1] is { Name: null, Text: var after } && after.StartsWith(before[open] == '[' ? "]?" : ")?"))
            {
                bracket[k] = before[open];
                begun[k] = before[(open + 1)..];
                var kept = before[..open].TrimEnd();
                optional[k] = kept.Length < open ? @"\s+" : "";
                parts[k - 1] = (null, kept);
                parts[k + 1] = (null, after[2..]);
            }
        for (int k = 0; k < parts.Count; k++)
        {
            if (parts[k] is not { Name: null, Text: var then }) continue;
            for (int j = 1; j < then.Length; j++) if (then[j] == '?' && Closes(then[j - 1])) throw NothingMissing(then, j);
        }
        var rx = new StringBuilder("^");
        // A column of a width, `{発信:6}`, `{重さ:level 21}`: so many characters of the line, whatever they are, without
        // the blanks around what they hold; empty where they are blanks. A log written in columns (Windows' setup and
        // servicing logs: the level in 21 characters, who wrote in 6) leaves a column blank on some lines, and a column
        // read to the next blank then took the first word of the message. The blanks written beside such a column are
        // as many as are written, not any blanks. A line that ends in such a column, or before it, is read as far as it
        // goes, the columns after it empty (a line is read without the blanks at its end). DESIGN.md §11.153.
        var shorter = new Stack<string>();
        bool Wide(int k) => k >= 0 && k < parts.Count && parts[k].Name != null && optional[k] == null && WidthOf(parts[k].Text) != null;
        for (int k = 0; k < parts.Count; k++)
        {
            var (name, text) = parts[k];
            // (`{_}`: read as a column is, and no column: a group without a name.)
            string group = name == Unkept ? "(?:" : $"(?<{name}>";
            if (name != null && optional[k] == null && WidthOf(text) is var (of, width))
            {
                // (With a type, `{重さ:level 21}`: the first thing of that type the column holds; the rest of its room is
                // read past.)
                string held = of.Length == 0 ? "" : $@"(?:(?=[ \t]*{group}{Of(of)})))?";
                rx.Append(of.Length == 0 ? $"(?:{group}.{{{width}}})" : $"(?:{held}.{{{width}}}");
                shorter.Push(of.Length == 0 ? $"|{group}.{{0,{width}}})$)" : $"|{held}.{{0,{width}}}$)");
                continue;
            }
            if (optional[k] is { } blanks)
            {
                string first = Regex.Escape(begun[k] ?? "");
                // (A tag read by how it begins, `[robot-request-id={要求ID}]?`: an empty bracket at its place, `[]`, is that
                // tag with nothing in it, as a line writes one it has nothing to say in. Passed over, it was taken by
                // the tag after, and that one's own bracket began the message: 84 lines whose first line was `[00-…]`,
                // the message a line down, and nothing said. Soro-Lab F0010.)
                string none = first.Length == 0 ? "" : bracket[k] == '(' ? @"|\(\)" : @"|\[\]";
                rx.Append(bracket[k] == '(' ? $@"(?:{blanks}(?:\({first}{group}{(text.Length > 0 ? Of(text) : @"[^)]*")})\){none}))?" : $@"(?:{blanks}(?:\[{first}{group}{(text.Length > 0 ? Of(text) : @"[^\]]*")})\]{none}))?");
                continue;
            }
            if (name == null)
            {
                // (Blanks are any blanks; before the last column, none too: a line may say nothing after its level.)
                bool beforeLast = k + 1 == last && parts.Count == last + 1;
                var runs = Regex.Split(text, @"(\s+)").Where(r => r.Length > 0).ToList();
                for (int j = 0; j < runs.Count; j++)
                    rx.Append(!char.IsWhiteSpace(runs[j][0]) ? Regex.Escape(runs[j])
                        : j == 0 && Wide(k - 1) || j == runs.Count - 1 && Wide(k + 1) ? $@"[ \t]{{{runs[j].Length}}}"
                        : beforeLast && j == runs.Count - 1 ? @"\s*" : @"\s+");
                continue;
            }
            // (A column without a type runs to the next blank; one before a mark, `[{重さ}]`, `{a},{b}`, to the mark. Between
            // brackets it may be empty, `[]`: what a bracket holds is that column, whatever it holds.)
            string type = text.Length > 0 ? Of(text) : k == last && parts.Count == last + 1 ? ".*"
                : k + 1 < parts.Count && parts[k + 1] is { Name: null, Text: [var mark, ..] } && !char.IsWhiteSpace(mark)
                    ? UpTo(parts[k + 1].Text, k > 0 && parts[k - 1] is { Name: null, Text: [.., var open] } && Closing(open) == mark ? "*" : "+")
                // (Before a mark that stands free between blanks, ` - `, ` | `: to that mark, blanks and all. `[{種類} - {対象}]`
                // of `Delete Device - usb\1`: read to the next blank, 種類 was `Delete`, the line was no row, and 126
                // sections of 130 were gone. DESIGN.md §11.158.)
                : k + 1 < parts.Count && parts[k + 1] is { Name: null, Text: [var lead, .., var trail] free } && char.IsWhiteSpace(lead) && char.IsWhiteSpace(trail) && free.Trim().Length > 0 ? ".+?"
                : @"\S+";
            if (k == last && parts.Count == last + 1 && type == ".*?") type = ".*";
            rx.Append($"{group}{type})");
            // (A level as logs write one: `INFO:`, `WARNING!` on the lines of one log. The mark is how the level is written,
            // not of the text after it: one `:` or `!` is read with it, where what the format writes next is text that does
            // not begin with that mark (`{重さ:level}: {内容}` says the colon itself). Not before another column, nor at the
            // end: what follows is then read as it is. Soro-Lab r73, DESIGN.md §11.318.)
            if (text == "level" && k + 1 < parts.Count && parts[k + 1] is { Name: null, Text: [var next, ..] } && next is not (':' or '!'))
                rx.Append("[:!]?");
        }
        rx.Append(parts.Count == last + 1 ? "$" : @"\s*$");
        // (Each column of a width, closed: or the line ends in it.)
        while (shorter.Count > 0) rx.Append(shorter.Pop());
        return rx.Replace(QuestionMark.ToString(), @"\?").ToString();
    }

    // The zone a time is written with, after it: `+09:00`, `-0500`, `Z`, `UTC`, `GMT`, a blank before it or none. Not the
    // start of a word or of a number that goes on (`Zone …`, `+12345`). Nor `Z` a blank after the time with a `:` after it,
    // `10:00:00 Z: started`: a name a line is written by, as `A: started` would be (read as the zone, the times moved by
    // it without a word. `10:00:00Z: started` and `10:00:00 UTC: started` are still the zone. DESIGN.md §11.365.)
    const string ZoneAfter = @"(?:[ \t](?:Z(?![A-Za-z0-9_:])|(?:UTC|GMT)(?![A-Za-z0-9_]))|(?:Z|UTC|GMT)(?![A-Za-z0-9_])|[ \t]?[+-]\d{2}:?\d{2}(?![\d:.]))?";

    static readonly Regex TagKey = new(@"^[A-Za-z][A-Za-z0-9_.-]*=", RegexOptions.CultureInvariant);
    // The traceparent of the W3C's trace context: version, trace id, parent id, flags.
    static readonly Regex TraceParent = new(@"^[0-9a-f]{2}-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$", RegexOptions.CultureInvariant);

    // `{発信:6}`, `{重さ:level 21}`: the width of a column of a format, and its type when it has one. Null: no width.
    static (string Type, int Width)? WidthOf(string text) =>
        Regex.Match(text, @"^(?:(?!datetime\b)([A-Za-z]+)\s+)?(\d{1,4})$") is { Success: true } m && int.Parse(m.Groups[2].Value) > 0 ? (m.Groups[1].Value, int.Parse(m.Groups[2].Value)) : null;

    /// <summary>
    /// What a `find` takes from the lines of a section: of each column it names, the pattern that finds it (its one
    /// group; the line may begin with blanks, and go on after what is written) and its type as the format says it.
    /// `find "Section start {時刻:datetime yyyy/MM/dd HH:mm:ss.fff}"`. DESIGN.md §11.154.
    /// </summary>
    public static List<(string Name, string Pattern, string Type)> Found(string format)
    {
        var columns = Regex.Matches(format.Replace("{{", "\u0001\u0001").Replace("}}", "\u0002\u0002"), @"\{\s*([^{}:]+?)\s*(?::\s*([^{}]*?)\s*)?\}")
            .Select(m => (Name: m.Groups[1].Value, Type: m.Groups[2].Value)).Where(c => c.Name != Unkept).ToList();
        if (columns.Count == 0) throw new Syntax.SyntaxException("a `find` names what it finds, a column in braces: find \"Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"");
        string whole = LineBegins(format, keep: true);
        return [.. columns.Select(c => (c.Name,
            Regex.Replace(whole, @"\(\?<([^<>!=]+)>", m => m.Groups[1].Value == c.Name ? "(" : "(?:"),
            WidthOf(c.Type) is var (of, _) ? of : c.Type))];
    }

    // The braces of a format, `{{` and `}}` (a brace written) aside: where each stands, its name ("" where it has none) and
    // its kind.
    static IEnumerable<(int At, int Length, string Name, string Type)> Braces(string format) =>
        Regex.Matches(format.Replace("{{", "\u0001\u0001").Replace("}}", "\u0002\u0002"), @"\{\s*([^{}:]*?)\s*(?::\s*([^{}]*?)\s*)?\}")
            .Select(m => (m.Index, m.Length, m.Groups[1].Value, m.Groups[2].Value));

    // The format with its braces written anew, each by what `put` makes of its name and kind.
    static string Rewritten(string format, Func<string, string, string> put)
    {
        var text = format;
        foreach (var b in Braces(format).Reverse()) text = text[..b.At] + put(b.Name, b.Type) + text[(b.At + b.Length)..];
        return text;
    }

    static string Brace(string name, string type) => type.Length == 0 ? $"{{{name}}}" : $"{{{name}:{type}}}";

    const string TakenName = "taken";

    /// <summary>
    /// What `find(TEXT, "…{}…")` reads, as a format of one column: its one `{}` (`{:hex}`), the others `{_}`. Null where it
    /// names a column (those names in <paramref name="named"/>), or has not one `{}`. DESIGN.md §11.347.
    /// </summary>
    public static string? Taken(string format, out List<string> named)
    {
        named = [.. Braces(format).Where(b => b.Name.Length > 0 && b.Name != Unkept).Select(b => b.Name)];
        if (named.Count > 0 || TakenCount(format) != 1) return null;
        return Rewritten(format, (name, type) => name.Length == 0 ? Brace(TakenName, type) : Brace(name, type));
    }

    /// <summary>How many `{}` a format of `find(…)` has.</summary>
    public static int TakenCount(string format) => Braces(format).Count(b => b.Name.Length == 0);

    /// <summary>A format whose braces name columns, as `find(…)` takes it: the first `{}`, the others `{_}`.</summary>
    public static string Unnamed(string format)
    {
        var text = format;
        var braces = Braces(format).ToList();
        int kept = braces.FindIndex(b => b.Name != Unkept);
        // (From the end, so that where each stands holds as the text before it changes.)
        for (int i = braces.Count - 1; i >= 0; i--)
        {
            var b = braces[i];
            string put = b.Name == Unkept ? Brace(b.Name, b.Type) : i == kept ? Brace("", b.Type) : Brace(Unkept, b.Type);
            text = text[..b.At] + put + text[(b.At + b.Length)..];
        }
        return text;
    }

    /// <summary>
    /// The columns of a line `find COLUMN "…/{元版}/{先版}/"` under a table: of each name, the format `find(COLUMN, …)`
    /// reads it by (that one `{}`, the others `{_}`). DESIGN.md §11.347.
    /// </summary>
    public static List<(string Name, string Format)> FindsOf(string format)
    {
        var braces = Braces(format).ToList();
        if (braces.Any(b => b.Name.Length == 0))
            throw new Syntax.SyntaxException("a `find` line names the columns it makes, in braces: find message \"/Patch/{fromVersion}/{toVersion}/\" ({} without a name is of find(message, \"…{}…\"), a value)");
        var names = braces.Where(b => b.Name != Unkept).Select(b => b.Name).ToList();
        if (names.Count == 0) throw new Syntax.SyntaxException("a `find` line names the columns it makes, in braces: find message \"result hr={result:hex}\"");
        if (names.GroupBy(n => n).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new Syntax.SyntaxException($"'{twice.Key}' is named twice: a column each");
        // (What cannot be read is said of the line as it is written, once: not of each cell, by names it does not have.)
        _ = FromFormat(format.TrimEnd() + " {" + Unkept + "}");
        return [.. names.Select(n => (n, Rewritten(format, (name, type) => name == n ? Brace("", type) : Brace(Unkept, type))))];
    }

    /// <summary>
    /// What a `filename` takes from the name of each file: of each column it names, the pattern that finds it in the
    /// whole name (its one group) and its type as the format says it. `filename "{種類}_{日:date}_{_}_{pid:int}.log"`.
    /// DESIGN.md §11.336.
    /// </summary>
    public static List<(string Name, string Pattern, string Type)> FileNamed(string format)
    {
        var columns = Regex.Matches(format.Replace("{{", "\u0001\u0001").Replace("}}", "\u0002\u0002"), @"\{\s*([^{}:]+?)\s*(?::\s*([^{}]*?)\s*)?\}")
            .Select(m => (Name: m.Groups[1].Value, Type: m.Groups[2].Value)).Where(c => c.Name != Unkept).ToList();
        if (columns.Count == 0) throw new Syntax.SyntaxException("a `filename` names what the name of a file says, a column in braces: filename \"{kind}_{day:date}_{_}.log\"");
        if (columns.FirstOrDefault(c => c.Type == "time" || WidthOf(c.Type) != null) is { Name: not null } odd)
            throw new Syntax.SyntaxException(odd.Type == "time"
                ? $"{{{odd.Name}:time}} is a time of a day, of no day: a name that says its day and its time is one column, {{{odd.Name}:datetime yyyy-MM-dd_HHmmss}}"
                : $"{{{odd.Name}:{odd.Type}}}: a name of a file is read by what it writes, not by places");
        // (The whole name: where the name is not written so, no column is said of it.)
        string whole = FromFormat(format);
        if (!whole.EndsWith('$')) whole += "$";
        return [.. columns.Select(c => (c.Name, Regex.Replace(whole, @"\(\?<([^<>!=]+)>", m => m.Groups[1].Value == c.Name ? "(" : "(?:"), c.Type))];
    }

    /// <summary>
    /// The pattern of a line that begins as a format says, after any blanks, whatever follows: the line a section ends
    /// with, `end "&lt;&lt;&lt;  [Exit status"`. (`keep`: with its columns as the groups they are.)
    /// </summary>
    public static string LineBegins(string format, bool keep = false)
    {
        string rx;
        if (!format.Replace("{{", "").Contains('{'))
            rx = "^" + string.Concat(Regex.Split(Lettered(format).Replace("{{", "{").Replace("}}", "}").Trim(), @"(\s+)").Where(r => r.Length > 0).Select(r => char.IsWhiteSpace(r[0]) ? @"\s+" : Regex.Escape(r).Replace(QuestionMark.ToString(), @"\?"))) + ".*$";
        // (Ending in a column of the type text, `Exp: {:text}`: to the end of the line, as the last column of a `format`
        // is. It was the shortest text before whatever came, nothing; and a column without a type is a word, so what a line
        // says to its end was not to be had. Soro-Lab r137, DESIGN.md §11.523.)
        else if (Regex.IsMatch(format.Replace("{{", "").Replace("}}", ""), @"\{[^{}:]*:\s*text\s*\}\s*$")) rx = FromFormat(format.TrimEnd());
        else rx = FromFormat(format.TrimEnd() + " {" + Unkept + "}") is var read && read.EndsWith(@"\s+(?:.*)$", StringComparison.Ordinal) ? read[..^@"\s+(?:.*)$".Length] + ".*$" : read;
        rx = @"^[ \t]*" + rx[1..];
        return keep ? rx : Regex.Replace(rx, @"\(\?<([^<>!=]+)>", "(?:");
    }

    /// <summary>The name of what a format reads and does not keep: `[{_}]`. No column has it.</summary>
    public const string Unkept = "_";

    /// <summary>The columns a format reads as times of a day: `{時刻:time}`.</summary>
    public static string[] Clocks(string format) => Typed(format, "time");

    /// <summary>The columns a format reads as a day and a time: `{時刻:datetime}`.</summary>
    public static string[] Times(string format) => Typed(format, @"datetime(?:\s[^{}]*)?");

    /// <summary>The columns a format reads as times written their own way, `{時刻:datetime MM/dd/yyyy HH:mm:ss}`: each as `NAME&lt;tab&gt;FORMAT`.</summary>
    /// <summary>And the days written their own way, `{日:date yyyyMMdd}`: each as `NAME&lt;tab&gt;date&lt;tab&gt;FORMAT` (<see cref="DayWay"/>).</summary>
    public static string[] Stamps(string format) =>
        [.. Regex.Matches(format.Replace("{{", "").Replace("}}", ""), @"\{\s*([^{}:]+?)\s*:\s*(datetime|date)\s+([^{}]+?)\s*\}")
            .Select(m => m.Groups[1].Value + "\t" + (m.Groups[2].Value == "date" ? DayWay : "") + m.Groups[3].Value)];

    /// <summary>What stands before the way a day is written, where the ways times are written are kept: a day, not a time.</summary>
    public const string DayWay = "date\t";

    /// <summary>The way itself, as .NET takes it, of one kept so (`NAME&lt;tab&gt;FORMAT`, `NAME&lt;tab&gt;date&lt;tab&gt;FORMAT`).</summary>
    public static string WayOf(string stamp)
    {
        string how = stamp[(stamp.IndexOf('\t') + 1)..];
        return how.StartsWith(DayWay, StringComparison.Ordinal) ? how[DayWay.Length..] : how;
    }

    // What a time written by a format of .NET looks like on a line: digits for its numbers, letters for the name of a
    // month or a day, the rest as written (a blank: any blanks).
    static string StampShape(string how)
    {
        var rx = new StringBuilder();
        for (int i = 0; i < how.Length;)
        {
            char ch = how[i];
            int n = 1;
            while (i + n < how.Length && how[i + n] == ch) n++;
            rx.Append(ch switch
            {
                'M' or 'd' when n >= 3 => @"\p{L}+",
                'y' or 'M' or 'd' or 'H' or 'h' or 'm' or 's' => @"\d{1," + Math.Max(n, 2) * (ch == 'y' ? 2 : 1) + "}",
                'f' or 'F' => @"\d{1,7}",
                't' => "[AaPp][Mm]?",
                'z' => @"[+-]\d{2}:?\d{0,2}",
                ' ' => @"\s+",
                _ => Regex.Escape(new string(ch, n)),
            });
            i += n;
        }
        return rx.ToString();
    }

    // A time read by how it is written, written as Soro reads one. Without its year (a syslog's `Dec 13 10:00:00`): of
    // the year its file was last written in, or the one before when that would be after it. What cannot be read so
    // stays as it is (and is then no time, which the column says).
    internal static string Stamped(string text, string how, DateTime asOf)
    {
        var said = Regex.Replace(text.Trim(), @"\s+", " ");
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        // (A day: read the same, without its year too, and written as Soro reads a day.)
        if (how.StartsWith(DayWay, StringComparison.Ordinal))
        {
            how = how[DayWay.Length..];
            if (!DateTime.TryParseExact(said, how, culture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out var day)) return text;
            if (!how.Contains('y') && asOf != default)
            {
                day = new DateTime(asOf.Year, day.Month, Math.Min(day.Day, DateTime.DaysInMonth(asOf.Year, day.Month)));
                if (day > asOf.AddDays(1)) day = day.AddYears(-1);
            }
            return day.ToString("yyyy-MM-dd", culture);
        }
        // (A count from 1970-01-01 00:00 UTC: the moment, written with UTC's zone after it, so that it is told by the
        // clock of the book's zone as any time written with its zone is.)
        if (Workbook.UnixUnit(how) is { } unit)
            return decimal.TryParse(said, System.Globalization.NumberStyles.AllowDecimalPoint, culture, out var count) && count * unit < (DateTime.MaxValue - DateTime.UnixEpoch).Ticks - TimeSpan.TicksPerDay
                ? DateTime.UnixEpoch.AddTicks((long)(count * unit)).ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", culture) + "+00:00" : text;
        // (Its zone, written after it under its name: read apart, and written after the time as Soro reads one.)
        if (Regex.Match(said, @"\s*(Z|UTC|GMT|[+-]\d{2}:?\d{2})$") is { Success: true } zone && !how.Contains('z')
            && Stamped(said[..zone.Index], how, asOf) is var alone && alone != said[..zone.Index])
            return alone.Replace(' ', 'T') + (zone.Groups[1].Value is "Z" or "UTC" or "GMT" ? "+00:00" : zone.Groups[1].Value.Contains(':') ? zone.Groups[1].Value : zone.Groups[1].Value.Insert(3, ":"));
        if (how.Contains('z'))
            return DateTimeOffset.TryParseExact(said, how, culture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out var with) ? with.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", culture) : text;
        // (A number of the thousandths of any length where the format writes one length: `fff` reads 8, 84, 842.)
        if (!DateTime.TryParseExact(said, how, culture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out var at)
            && !DateTime.TryParseExact(said, Regex.Replace(how, "f+", "FFFFFFF"), culture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out at)) return text;
        if (!how.Contains('y') && asOf != default)
        {
            at = new DateTime(asOf.Year, at.Month, Math.Min(at.Day, DateTime.DaysInMonth(asOf.Year, at.Month)), at.Hour, at.Minute, at.Second).AddTicks(at.Ticks % TimeSpan.TicksPerSecond);
            if (at > asOf.AddDays(1)) at = at.AddYears(-1);
        }
        return at.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", culture).TrimEnd('.');
    }

    /// <summary>The columns a format reads as levels: `[{重さ:level}]`.</summary>
    public static string[] Levels(string format) => Typed(format, @"level(?:\s+\d+)?");

    static string[] Typed(string format, string type) =>
        [.. Regex.Matches(format.Replace("{{", "").Replace("}}", ""), @"\{\s*([^{}:]+?)\s*:\s*" + type + @"\s*\}").Select(m => m.Groups[1].Value).Where(n => n != Unkept)];

    /// <summary>The pattern, when it is one a table can be read by; else what is wrong, as a SyntaxException.</summary>
    public static string Check(string pattern)
    {
        Regex rx;
        try { rx = Compiled(pattern); }
        catch (ArgumentException e) { throw new Syntax.SyntaxException($"the pattern cannot be read: {e.Message}"); }
        var names = rx.GetGroupNames().Where(n => !int.TryParse(n, out _)).ToList();
        if (names.Count == 0) throw new Syntax.SyntaxException("name the parts of a line that are columns: (?<time>…), (?<message>…)");
        if (names.FirstOrDefault(n => !Syntax.Lexer.IsName(n)) is { } odd) throw new Syntax.SyntaxException($"'{odd}' cannot be the name of a column: letters, digits and _");
        return pattern;
    }

    /// <summary>The rows of the file as a CSV file: made once for the file as it stands and the pattern (and kept: see MadeFiles), and again when either has changed.</summary>
    public static string Csv(string path, string pattern, string? lines = null, Action<long, long>? along = null, CancellationToken stop = default, string? rest = null, Dated? dated = null, string[]? levels = null) =>
        Csv(new FileInfo(Path.GetFullPath(path)), pattern, lines, along, stop, PieceBytes, rest, dated, levels);

    /// <summary>The same, of a file as a folder listed it (its length and time as the listing says: not asked again).</summary>
    public static string Csv(FileInfo file, string pattern, string? lines = null, Action<long, long>? along = null, CancellationToken stop = default, string? rest = null, Dated? dated = null, string[]? levels = null) =>
        Csv(file, pattern, lines, along, stop, PieceBytes, rest, dated, levels);

    // (Pieces of another size: a test cuts a small file.)
    internal static string Csv(string path, string pattern, string? lines, Action<long, long>? along, CancellationToken stop, long pieceBytes, string? rest = null, Dated? dated = null, string[]? levels = null) =>
        Csv(new FileInfo(Path.GetFullPath(path)), pattern, lines, along, stop, pieceBytes, rest, dated, levels);

    // (`levels`: the columns read as levels, `{重さ:level}`, each written as level() writes it.)
    static string Csv(FileInfo info, string pattern, string? lines, Action<long, long>? along, CancellationToken stop, long pieceBytes, string? rest, Dated? dated, string[]? levels)
    {
        var path = info.FullName;
        if (!info.Exists) throw new FileNotFoundException($"No file at {path}.", path);
        if (levels is { Length: 0 }) levels = null;
        return MadeFiles.Of(info, "pattern", $"{pattern}\n{(lines == null ? "-" : "+" + lines)}{(rest == null ? "" : "\nrest " + rest)}{(dated == null ? "" : $"\nday {dated.Day:yyyy-MM-dd} {string.Join(",", dated.Clocks)}")}{(levels == null ? "" : "\nlevel " + string.Join(",", levels))}", ".csv",
            csv => Make(path, info, csv, pattern, lines, along, stop, pieceBytes, rest, dated, levels));
    }

    /// <summary>
    /// The day the times of a file are of (`day fileDate()`), and the columns that are times of a day (`{時刻:time}`):
    /// each written with its day, the next day after a time earlier by an hour or more than the one before (a log over
    /// midnight). DESIGN.md §11.105.
    /// </summary>
    public sealed record Dated(DateOnly Day, string[] Clocks);

    // The CSV of the file as it was asked for: up to the length it had then (a log written on meanwhile is read again
    // the next time, longer), so that what is made is what the name it is kept under says.
    static void Make(string path, FileInfo info, string csv, string pattern, string? lines, Action<long, long>? along, CancellationToken stop, long pieceBytes, string? rest, Dated? dated, string[]? levels)
    {
        // (With `rest`: a column after the groups, empty on the line of the row, which the lines under it go into.)
        var names = Names(pattern, rest);
        var (encoding, mark) = EncodingOf(path);
        var cuts = Cuts(path, encoding, mark, info.Length, pieceBytes);
        int[]? clocked = dated == null ? null : [.. dated.Clocks.Select(c => Array.IndexOf(names, c)).Where(i => i >= 0)];
        // The pieces of the file, side by side, each into a CSV file of its own; the first is the CSV of the whole, and the
        // others are put after it in their order.
        var parts = new string[cuts.Length];
        parts[0] = csv;
        for (int k = 1; k < parts.Length; k++) parts[k] = MadeFiles.Temp(csv);
        long read = 0, end = info.Length;
        try
        {
            // Each piece: the lines before its first row (its head: they go on the row the pieces before it left open), then
            // its rows, the last left open. The first piece starts with the file, with no row open.
            var pieces = new Piece[cuts.Length];
            var counted = new Counted[cuts.Length];
            var heads = new Head[cuts.Length];
            var clocks = new Clock?[cuts.Length];
            var side = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2), CancellationToken = stop };
            void Read(int k, DateOnly day, bool tell)
            {
                long to = k + 1 < cuts.Length ? cuts[k + 1] : end;
                // (Less than the large objects' heap takes: what the writer holds is three bytes a character. DESIGN.md §11.59.)
                int room = (int)Math.Clamp(to - cuts[k], 4096, 1 << 14);
                using var stream = new FileStream(parts[k], FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete, room);
                using var writer = new StreamWriter(stream, new UTF8Encoding(k == 0), room) { NewLine = "\n" };
                var clock = clocks[k] = clocked == null ? null : new Clock(day, clocked);
                var piece = pieces[k] = new Piece(writer, Reading(pattern), lines == null ? null : Reading(lines), names, clock, levels, info.LastWriteTime);
                var head = heads[k] = new Head();
                if (k == 0) piece.Write(names);
                bool begun = k == 0;
                long told = 0;
                // (Every so many lines: how far the file has been read, of all its pieces, and whether to stop.)
                void Along(TextLines of)
                {
                    stop.ThrowIfCancellationRequested();
                    if (!tell) return;
                    along?.Invoke(Interlocked.Add(ref read, of.Read - told), info.Length);
                    told = of.Read;
                }
                using var own = new TextLines(path, encoding, cuts[k], to);
                var count = counted[k] = new Counted(levels?.FirstOrDefault(l => l.StartsWith("\tmark\t", StringComparison.Ordinal)) is { } marked ? Compiled(marked[6..]) : null);
                for (int n = 1; own.Next(out var line); n++)
                {
                    if ((n & 0x3FFF) == 0) Along(own);
                    var kind = piece.Kind(line, out var m);
                    count.Take(kind, line, n);
                    if (!begun && kind != Line.Row) { head.Add(kind, line); continue; }
                    begun = true;
                    piece.Take(line, kind, m);
                }
                Along(own);
                head.Begun = begun;
            }
            Parallel.For(0, cuts.Length, side, k => Read(k, dated?.Day ?? default, tell: true));
            // Times given a day: each piece dated its own as if the file began with it. Whether a day has passed at its first
            // time is of the last time of the pieces before it, so the day each truly starts on is known only now, in their
            // order; a piece that starts on another day than the file's (a log over midnight, after the midnight) is read
            // again from that day. (Of a log of one day: none.)
            if (dated != null)
            {
                var again = new List<(int Piece, DateOnly Day)>();
                var day = dated.Day;
                TimeSpan? last = null;
                for (int k = 0; k < cuts.Length; k++)
                {
                    if (clocks[k] is not { First: { } first } clock) continue;
                    var starts = Clock.Passed(last, first) ? day.AddDays(1) : day;
                    if (starts != dated.Day) again.Add((k, starts));
                    (day, last) = (starts.AddDays(clock.Crossed), clock.Last);
                }
                Parallel.ForEach(again, side, a => Read(a.Piece, a.Day, tell: false));
            }
            // Put together in their order, after the first piece: each head on the row left open, then the piece's rows.
            using (var whole = new FileStream(parts[0], FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete, 1 << 16))
            using (var writer = new StreamWriter(whole, new UTF8Encoding(false), 1 << 16) { NewLine = "\n" })
            {
                // (Only the lines no row is open for are taken here, and they start none: nothing to date.)
                var open = new Piece(writer, Reading(pattern), lines == null ? null : Reading(lines), names);
                open.Adopt(pieces[0]);
                for (int k = 1; k < cuts.Length; k++)
                {
                    if (open.HasRow) open.Apply(heads[k]);
                    else
                    {
                        // (No row yet before it: its head is rows of their own, line by line, as one reader writes them.)
                        using var again = new TextLines(path, encoding, cuts[k], k + 1 < cuts.Length ? cuts[k + 1] : end);
                        while (again.Next(out var line) && open.Kind(line, out var m) is var kind && kind != Line.Row) open.Take(line, kind, m);
                    }
                    if (!heads[k].Begun) continue;
                    open.Close();
                    writer.Flush();
                    using (var part = new FileStream(parts[k], FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.SequentialScan)) part.CopyTo(whole);
                    open.Adopt(pieces[k]);
                }
                open.Close();
            }
            // What was read of the lines, beside the rows made of them (the file the made one is moved with).
            File.WriteAllText(csv + MadeFiles.Beside, Counted.Together(counted).ToString());
        }
        catch (AggregateException e) when (e.InnerExceptions.All(x => x is OperationCanceledException)) { throw new OperationCanceledException(stop); }
        // (The first is the made file's own, deleted by MadeFiles if it is not made.)
        finally { for (int k = 1; k < parts.Length; k++) Delete(parts[k]); }
    }

    /// <summary>
    /// The rows of the first lines of the file (as many as <paramref name="most"/>) as a CSV text, read as the whole file
    /// is: for a look at what its columns hold, without reading all of it (a log of hundreds of MB).
    /// </summary>
    internal static string SampleCsv(string path, string pattern, string? lines, int most)
    {
        var names = Names(pattern);
        var (encoding, mark) = EncodingOf(path);
        var text = new StringWriter { NewLine = "\n" };
        var piece = new Piece(text, Reading(pattern), lines == null ? null : Reading(lines), names);
        piece.Write(names);
        using var all = new TextLines(path, encoding, mark);
        for (int n = 0; n < most && all.Next(out var line); n++) piece.Take(line, piece.Kind(line, out var m), m);
        piece.Close();
        return text.ToString();
    }

    /// <summary>The bytes of a piece of a file read on its own: one of 2.6 GB took 33 seconds read through by one thread.</summary>
    const long PieceBytes = 64 << 20;

    // Where the pieces of the file start: the first after the file's mark, each other at the start of a line, about
    // so many bytes apart. Only where a line feed byte is a line feed whatever stands before it (UTF-8, an encoding of a
    // byte a character); else one piece. (In Shift_JIS a broken first byte of two can take the line feed after it: read
    // through, the two lines are one; cut there, two. A log of 2.6 GB read as Shift_JIS came out one byte apart.)
    static long[] Cuts(string path, Encoding encoding, int mark, long length, long apart)
    {
        if (!(encoding is UTF8Encoding || encoding.IsSingleByte) || length < 2 * apart) return [mark];
        var cuts = new List<long> { mark };
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        var buffer = new byte[1 << 16];
        for (long near = apart; near < length; near += apart)
        {
            if (near <= cuts[^1]) continue;
            stream.Position = near;
            long at = -1;
            for (int n; at < 0 && (n = stream.Read(buffer)) > 0;)
            {
                int i = buffer.AsSpan(0, n).IndexOf((byte)'\n');
                if (i >= 0) at = stream.Position - n + i + 1;
            }
            if (at < 0 || at >= length) break;
            cuts.Add(at);
        }
        return [.. cuts];
    }

    // The encoding of the file, found from its first MB, and the bytes of its mark.
    internal static (Encoding Encoding, int Mark) EncodingOf(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
        // (Lent by the pool: a table of many files asks this of each. DESIGN.md §11.59.)
        int most = (int)Math.Min(stream.Length, 1 << 20);
        var head = ArrayPool<byte>.Shared.Rent(most);
        try { return CsvFile.EncodingAndMark(head.AsSpan(0, stream.ReadAtLeast(head.AsSpan(0, most), most, throwOnEndOfStream: false))); }
        finally { ArrayPool<byte>.Shared.Return(head); }
    }

    enum Line { Empty, Row, Other }

    /// <summary>
    /// What a pattern read of the lines of a file: how many began a row (<see cref="Rows"/>), how many did not and went
    /// on the row above (<see cref="Others"/>: a stack trace, a message under its time), and how many of those begin as
    /// the rows of the file do, with a day and a time (<see cref="Clock"/>: with a time of day), which are likely rows
    /// the pattern did not read (<see cref="Unread"/>; the line of the first, from 1: <see cref="FirstUnread"/>).
    /// Counted as the lines are read, of every line, and kept beside the rows made of them. DESIGN.md §11.129.
    /// </summary>
    public sealed record LinesRead(long Rows, long Others, long Unread, long FirstUnread, bool Clock)
    {
        public override string ToString() => $"{Rows} {Others} {Unread} {FirstUnread} {(Clock ? 1 : 0)}";

        public static LinesRead? Parse(string text) =>
            text.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var rows, var others, var unread, var first, var clock]
                && long.TryParse(rows, out long r) && long.TryParse(others, out long o) && long.TryParse(unread, out long u) && long.TryParse(first, out long f)
                ? new LinesRead(r, o, u, f, clock == "1") : null;
    }

    /// <summary>What was read of the lines the file <paramref name="made"/> was made of; null when it is not known (made otherwise, or the count is gone).</summary>
    public static LinesRead? Read(string made) => _read.GetOrAdd(made, static path =>
    {
        try { return File.Exists(path + MadeFiles.Beside) ? LinesRead.Parse(File.ReadAllText(path + MadeFiles.Beside)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    });
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, LinesRead?> _read = new(Workbook.PathComparer);

    // A line that begins as the rows of a log do: 1 with a day and a time, 2 with a time of day, 0 otherwise.
    [GeneratedRegex(@"^[ \t]*\[?\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}:\d{2}")]
    private static partial Regex BeginsDated();

    [GeneratedRegex(@"^[ \t]*\[?\d{1,2}:\d{2}:\d{2}(?:[.,]\d+)?(?=[\s\]]|$)")]
    private static partial Regex BeginsClocked();

    static int Begins(ReadOnlySpan<char> line)
    {
        // (Most lines under a row begin with neither a digit nor a bracket: a stack trace is not asked of a pattern.)
        var text = line.TrimStart();
        if (text.Length < 8 || !(char.IsAsciiDigit(text[0]) || text[0] == '[')) return 0;
        return BeginsDated().IsMatch(line) ? 1 : BeginsClocked().IsMatch(line) ? 2 : 0;
    }

    /// <summary>
    /// Of the lines of a file that begin as rows do (<paramref name="clock"/>: with a time of day) and are not read by a
    /// table's pattern, those none of the <paramref name="readers"/> reads either (tables of the lines inside its rows):
    /// how many, and the line of the first, from 1. Asked where there are such lines and such tables: the file is gone
    /// over again, and what it came to is kept.
    /// </summary>
    internal static (long Lines, long First) UnreadBeside(string path, string pattern, string? lines, bool clock, IReadOnlyList<(string Pattern, string? Lines)> readers)
    {
        var how = string.Join("\n", new[] { clock ? "clock" : "day", pattern, lines ?? "" }.Concat(readers.SelectMany(r => new[] { r.Pattern, r.Lines ?? "" })));
        var made = MadeFiles.Of(new FileInfo(path), "unread", how, ".unread", to =>
        {
            var own = (Reading(pattern), lines == null ? null : Reading(lines));
            var others = readers.Select(r => (Reading(r.Pattern), r.Lines == null ? null : Reading(r.Lines))).ToArray();
            var (encoding, mark) = EncodingOf(path);
            using var all = new TextLines(path, encoding, mark);
            long unread = 0, first = 0;
            for (long n = 1; all.Next(out var line); n++)
            {
                if (Begins(line) != (clock ? 2 : 1) || !Taken(own, line, out bool row) || row) continue;
                bool read = false;
                foreach (var other in others) if (Taken(other, line, out read) && read) break;
                if (!read && unread++ == 0) first = n;
            }
            File.WriteAllText(to, $"{unread} {first}");
        });
        var said = File.ReadAllText(made).Split(' ');
        return (long.Parse(said[0]), long.Parse(said[1]));

        // Whether a line is one of those looked at (`lines`), and whether the pattern reads it as a row (Piece.Kind).
        static bool Taken((Regex Pattern, Regex? Lines) by, ReadOnlySpan<char> line, out bool row)
        {
            row = false;
            line = line.TrimEnd();
            try
            {
                if (by.Lines != null && !by.Lines.IsMatch(line)) return false;
                row = by.Pattern.IsMatch(line);
            }
            catch (RegexMatchTimeoutException) { return by.Lines == null; }
            return true;
        }
    }

    // What is counted of one piece of a file as its lines are read: its lines, those that began a row, the others, and
    // of those how many begin each way, with the first of each (its line in the piece, from 1); and how its first row
    // begins (-1: it has none).
    // (`mark`: of a log of sections, how the line a section begins with begins, `>>>  [`. A line that begins so and is
    // no row is one the `start` does not read: counted as the lines that begin with a time are. DESIGN.md §11.158.)
    sealed class Counted(Regex? mark = null)
    {
        public long Lines, Rows, Others;
        public int RowBegins = -1;
        public readonly long[] Like = new long[4], First = new long[4];

        int How(ReadOnlySpan<char> line)
        {
            if (mark == null) return Begins(line);
            try { return mark.IsMatch(line) ? 3 : 0; } catch (RegexMatchTimeoutException) { return 0; }
        }

        public void Take(Line kind, ReadOnlySpan<char> line, long n)
        {
            Lines = n;
            if (kind == Line.Row) { Rows++; if (RowBegins < 0) RowBegins = How(line); }
            else if (kind == Line.Other)
            {
                Others++;
                if (How(line) is > 0 and var how && Like[how]++ == 0) First[how] = n;
            }
        }

        // Of the pieces of a file in their order: the rows begin as the first of them does, and the lines not read that
        // begin so are those counted.
        public static LinesRead Together(Counted[] pieces)
        {
            // (Of sections with no row at all, every line that begins as one would: a `start` that reads none of them.)
            int how = pieces.FirstOrDefault(p => p.RowBegins >= 0)?.RowBegins ?? (pieces.Any(p => p.Like[3] > 0) ? 3 : 0);
            long unread = how == 0 ? 0 : pieces.Sum(p => p.Like[how]), first = 0, before = 0;
            foreach (var p in pieces)
            {
                if (how > 0 && first == 0 && p.First[how] > 0) first = before + p.First[how];
                before += p.Lines;
            }
            return new LinesRead(pieces.Sum(p => p.Rows), pieces.Sum(p => p.Others), unread, first, how == 2);
        }
    }

    // The lines of a piece before its first row, as they go on the row left open before it: what such a line does to the
    // row depends only on how much its last cell holds, and every line under a row adds to it. So of the first lines (up
    // to the one that fills an empty cell: the cell is cut there or before, whatever it held) each is kept; of the rest,
    // only how many there are.
    sealed class Head
    {
        public bool Begun;                                              // whether a row starts in the piece
        public readonly List<(Line Kind, string? Text, int Count, ulong Tail)> First = [];   // (an empty line: Count of them, no Text; of a long line, as much as Fit looks at, and what stands past that told: TailOf)
        public ulong Fold = 1, Folded;                                  // the lines after those, each left out whole: what they make of what the row has left out so far (times Fold, plus Folded)
        int _length, _empties;                                          // what the lines kept come to with their line breaks, and the empty lines after them
        bool _full;
        public long Others, Breaks, Trailing;                           // after those: lines that go on it, the line breaks they add, the empty lines after the last

        public void Add(Line kind, ReadOnlySpan<char> line)
        {
            if (!_full)
            {
                if (kind == Line.Empty)
                {
                    if (First.Count > 0 && First[^1].Kind == Line.Empty) First[^1] = First[^1] with { Count = First[^1].Count + 1 };
                    else First.Add((Line.Empty, null, 1, 0));
                    _empties++;
                }
                else
                {
                    line = line.TrimEnd();
                    First.Add((Line.Other, line[..Math.Min(line.Length, LooksAt)].ToString(), 1, TailOf(line)));
                    _full = _length + line.Length > MostCarried;
                    _length += _empties + 1 + line.Length;
                    _empties = 0;
                }
                return;
            }
            if (kind == Line.Empty) Trailing++;
            else
            {
                Others++; Breaks += Trailing + 1; Trailing = 0;
                line = line.TrimEnd();
                (Fold, Folded) = (Fold * FoldBy, Folded * FoldBy + LeftOutOf(line, 0, TailOf(line)));
            }
        }
    }

    // The day the times of a piece of a file have come to, as its rows are read in their order, from the day it starts
    // on; and what the pieces after it need of it: its first and last times, and how many midnights it passed between.
    sealed class Clock(DateOnly day, int[] columns)
    {
        DateOnly _day = day;
        string? _said;                              // the day as it is written before a time, "2027-01-05 "

        public TimeSpan? First, Last;
        public int Crossed;

        // (A time earlier by an hour or more than the one before it is of the next day.)
        public static bool Passed(TimeSpan? before, TimeSpan time) => before is { } last && time < last - TimeSpan.FromHours(1);

        public void Date(string[] row)
        {
            foreach (int c in columns)
            {
                if (!TimeSpan.TryParse(row[c].Replace(",", "."), System.Globalization.CultureInfo.InvariantCulture, out var time)) continue;
                if (Passed(Last, time)) { _day = _day.AddDays(1); _said = null; Crossed++; }
                First ??= time;
                Last = time;
                row[c] = (_said ??= _day.ToString("yyyy-MM-dd ", System.Globalization.CultureInfo.InvariantCulture)) + row[c];
            }
        }
    }

    // Whether a pattern may find a group more than once on a line: its name written twice (a `pattern` may write it so),
    // or a repeat after a group, `(…)+`, `(…)*`, `(…){2}`, which may hold it. (Said of more than may: then it is asked.)
    static bool MayRepeat(string pattern, string name) =>
        Count(pattern, "(?<" + name + ">") + Count(pattern, "(?'" + name + "'") > 1 || GroupRepeated().IsMatch(pattern);

    static int Count(string text, string part)
    {
        int n = 0;
        for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal)) n++;
        return n;
    }

    [GeneratedRegex(@"\)[*+{]")]
    private static partial Regex GroupRepeated();

    // The rows of a piece of the file, as they are written into its CSV file.
    sealed class Piece(TextWriter writer, Regex rx, Regex? only, string[] names, Clock? clock = null, string[]? levels = null, DateTime asOf = default)
    {
        readonly bool[]? _level = levels == null ? null : [.. names.Select(levels.Contains)];
        // (Of the columns read as times written their own way, `NAME<tab>FORMAT` among the levels: how each is written.)
        readonly string?[]? _stamp = levels?.Any(l => l.Contains('\t')) == true ? [.. names.Select(n => levels.FirstOrDefault(l => l.StartsWith(n + "\t", StringComparison.Ordinal))?[(n.Length + 1)..])] : null;
        // Each column's group (-1: the column `rest` names, which no group is), and whether the pattern may find it more
        // than once on a line (a name written twice, or a group inside a repeat): asked once, not of every row.
        readonly int[] _groups = [.. names.Select(rx.GroupNumberFromName)];
        readonly bool[] _twice = [.. names.Select(n => MayRepeat(rx.ToString(), n))];
        // (A log written in sections, `start` and `end`: the lines before the first section are no rows, and those after
        // the line a section ends with are not of it. DESIGN.md §11.154.)
        readonly bool _sections = levels?.Contains("\tstart") == true;
        readonly Regex? _end = levels?.FirstOrDefault(l => l.StartsWith("\tend\t", StringComparison.Ordinal)) is { } ends ? Compiled(ends[5..]) : null;
        bool _ended;
        string[]? _row;
        readonly StringBuilder _carried = new();   // what goes on the row's last column, from the lines under it
        int _cutAt = -1;                            // where in it the cell was cut (past MostCarried); -1: it holds every line
        int _left;                                  // lines under it left out whole, after the cut
        ulong _rest;                                // what was left out, of every line under it, told by one number (LeftOutOf, each folded into the last)
        int _blanks;                                // empty lines met since the last line of the row: on it if a line goes on it, else between rows

        public void Write(IReadOnlyList<string> cells)
        {
            for (int c = 0; c < cells.Count; c++)
            {
                if (c > 0) writer.Write(',');
                var text = cells[c];
                if (text.AsSpan().IndexOfAny(",\"\r\n") < 0) writer.Write(text);
                else { writer.Write('"'); writer.Write(text.Replace("\"", "\"\"")); writer.Write('"'); }
            }
            writer.Write('\n');
        }

        // What a line is: one the pattern finds (a row starts), one that is empty, or another. (A line `lines` does not
        // find is as an empty one: it is not read, and the rows keep their lines. It is asked without a string for it.)
        public Line Kind(ReadOnlySpan<char> line, out Match? m)
        {
            m = null;
            line = line.TrimEnd();
            bool wanted = true;
            if (only != null) { try { wanted = only.IsMatch(line); } catch (RegexMatchTimeoutException) { wanted = false; } }
            if (!wanted || line.IsWhiteSpace()) return Line.Empty;
            try { m = rx.Match(line.ToString()); } catch (RegexMatchTimeoutException) { m = null; }
            return m is { Success: true } ? Line.Row : Line.Other;
        }

        public void Take(ReadOnlySpan<char> line, Line kind, Match? m)
        {
            line = line.TrimEnd();
            if (kind == Line.Empty) { if (_row != null) _blanks++; else writer.Write('\n'); }
            else if (kind == Line.Row)
            {
                Close();
                // (A group a `pattern` finds twice is one column, what was read put together.)
                // (Of a group found once, its text without asking for its captures: a collection of them made for every cell.)
                var row = new string[names.Length];
                for (int c = 0; c < row.Length; c++)
                {
                    if (_groups[c] < 0) { row[c] = ""; continue; }
                    var group = m!.Groups[_groups[c]];
                    row[c] = _twice[c] && group.Captures.Count > 1 ? string.Concat(group.Captures.Select(x => x.Value.Trim())) : group.ValueSpan.Trim().ToString();
                }
                if (_level != null) for (int c = 0; c < row.Length; c++) if (_level[c]) row[c] = Workbook.Level(row[c]);
            if (_stamp != null) for (int c = 0; c < row.Length; c++) if (_stamp[c] is { } how) row[c] = Stamped(row[c], how, asOf);
                _row = row;
                _ended = false;
                clock?.Date(_row);
            }
            else if (_row != null)
            {
                Under(line);
            }
            else if (_sections) writer.Write('\n');
            else
            {
                // (Before the first row: a row of its own, the line in its last column.)
                var alone = new string[names.Length];
                Array.Fill(alone, "");
                alone[^1] = line.ToString();
                Write(alone);
            }
        }

        // A line under the row, on its last cell: whole while there is room, then as much of one line as there is room for,
        // and nothing after it. (A line too long was left out whole, and the shorter ones after it still went on: a body
        // of one line of JSON came to nothing, and a text with its middle gone read as if it were whole. DESIGN.md §11.117.)
        // (The line breaks go on all the same, so that the rows after it keep their lines.)
        // A line under the row: on it, but for those after the line its section ends with, which are as empty lines.
        void Under(ReadOnlySpan<char> line, ulong? tail = null)
        {
            if (_ended) { _blanks++; return; }
            Put(line, tail);
            if (_end != null)
            {
                try { _ended = _end.IsMatch(line.ToString()); } catch (RegexMatchTimeoutException) { }
            }
        }

        // (`tail`: of a line a head kept as far as it is looked at, what stands past that; null of a line that is here whole.)
        void Put(ReadOnlySpan<char> line, ulong? tail)
        {
            int room = _cutAt >= 0 ? 0 : MostCarried - _carried.Length;
            int fits = line.Length <= room ? line.Length : room > 0 ? Fit(line, room) : 0;
            if (fits < line.Length) _rest = _rest * FoldBy + LeftOutOf(line, fits, tail ?? TailOf(line));
            if (fits == 0)
            {
                if (_cutAt < 0) _cutAt = _carried.Length;
                _left++;
            }
            _carried.Append('\n', _blanks + 1).Append(line[..fits]);
            if (fits > 0 && fits < line.Length) _cutAt = _carried.Length;
            _blanks = 0;
        }

        public bool HasRow => _row != null;

        // The row another piece left open, to be written here.
        public void Adopt(Piece other)
        {
            _row = other._row;
            _carried.Clear().Append(other._carried);
            _cutAt = other._cutAt;
            _left = other._left;
            _rest = other._rest;
            _blanks = other._blanks;
            _ended = other._ended;
        }

        // The head of the next piece, on the row open here: each of its first lines as it would be taken, then the rest
        // at once (the cell is full by then: they add line breaks, and are left out).
        public void Apply(Head head)
        {
            foreach (var (kind, text, count, tail) in head.First)
                if (kind == Line.Empty) _blanks += count;
                else Under(text, tail);
            if (head.Others > 0)
            {
                // (Left out whole, each of them. Not of a section that has ended: its cell has none of them.)
                if (!_ended) _rest = _rest * head.Fold + head.Folded;
                _carried.Append('\n', checked((int)(_blanks + head.Breaks)));
                _left += checked((int)head.Others);
                _blanks = checked((int)head.Trailing);
            }
            else _blanks += checked((int)head.Trailing);
        }

        public void Close()
        {
            if (_row != null)
            {
                // (The lines not read under a row are kept as line breaks inside its last cell, not as empty records: a
                // line each would be a record each, as many as the lines of the file, held in memory. The cell is read
                // trimmed, and the rows after it keep their lines.)
                _carried.Append('\n', _blanks);
                _blanks = 0;
                // (Said where it was cut, on the line it was cut in: no line is added, and the first line of a body says the same
                // whatever empty lines stand after it.)
                // (And what it leaves out, by a number: two rows that are the same as far as they are kept are the same text
                // only when they are the same past it too. Twelve digits of it.)
                if (_cutAt >= 0) _carried.Insert(_cutAt, CutMark + (_left > 0 ? $", {_left:#,0} more {(_left == 1 ? "line" : "lines")} left out" : "") + $", rest {_rest >> 16:x12}");
                if (_carried.Length > 0) _row[^1] += _carried.ToString();
                Write(_row);
            }
            _row = null;
            _carried.Clear();
            _cutAt = -1;
            _left = 0;
            _rest = 0;
            for (; _blanks > 0; _blanks--) writer.Write('\n');
        }
    }

    /// <summary>
    /// Whether a file looks like a log written as text: most of its first lines (that are not empty) start with a time,
    /// and few of those have an object of JSON straight after the time and a level (as a robot's log has).
    /// </summary>
    public static bool LooksLikeTextLog(string path)
    {
        int seen = 0, timed = 0, robot = 0;
        foreach (var line in Lines(path))
        {
            if (line.Trim().Length == 0) continue;
            if (++seen > 2000) break;
            var m = Stamp.Match(line);
            if (!m.Success) continue;
            timed++;
            var after = line[m.Length..].TrimStart();
            if (after.StartsWith('{') || after.Split(' ', 2) is [_, var more] && more.TrimStart().StartsWith('{')) robot++;
        }
        return seen > 0 && timed * 10 >= seen * 3 && robot * 2 < timed;
    }

    /// <summary>
    /// Whether a log writes the message of most of its lines on the line after them: the line with the time holds only
    /// tags in brackets after it (`2026-12-08T18:06:01+09:00 => [INFO] [UiPath.Service.UserHost] [25.10.20.0]`), and the
    /// line under it does not start with a time. Then the lines under a row are what it says: `lines` would leave them
    /// out (DESIGN.md §11.102: a robot's 33,000 rows read so came to nothing but INFO).
    /// </summary>
    public static bool MessageOnNextLine(string path)
    {
        int timed = 0, bare = 0;
        string? before = null;
        foreach (var line in Lines(path).Where(l => l.Trim().Length > 0).Take(2000))
        {
            var m = Stamp.Match(line);
            if (before != null && !m.Success) bare++;
            before = null;
            if (!m.Success) continue;
            timed++;
            if (Regex.IsMatch(line[m.Length..], @"^(?:\s*(?:=>\s*)?\[[^\]]*\])*\s*$")) before = line;
        }
        return timed > 0 && bare * 10 >= timed * 3;
    }

    /// <summary>
    /// The first time a log read by a pattern writes, of the first line the pattern reads (a time and its day: of a time
    /// alone, null): what puts its files in order, `Robot1.log` before `Robot0.log` before `Robot.log` (DESIGN.md §11.110).
    /// Asked once of a file for as long as it stays the same: a book is read again at every edit.
    /// </summary>
    public static DateTime? FirstTime(FileInfo file, string pattern)
    {
        if (_firstTimes.TryGetValue((file.FullName, pattern), out var known) && known.Length == file.Length && known.Written == file.LastWriteTimeUtc) return known.At;
        DateTime? at = null;
        try
        {
            var reading = new Regex(AnySpace.Pattern(pattern), RegexOptions.None, Patience);
            int[] groups = [.. reading.GetGroupNumbers().Where(n => n > 0)];
            foreach (var line in Lines(file.FullName).Take(1000))
            {
                if (reading.Match(line) is not { Success: true } m) continue;
                foreach (int n in groups)
                    if (m.Groups[n].Success && Workbook.TryDateTime(m.Groups[n].Value.Trim(), out var t)) { at = t; break; }
                break;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or RegexMatchTimeoutException) { }
        _firstTimes[(file.FullName, pattern)] = (file.Length, file.LastWriteTimeUtc, at);
        return at;
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(string File, string Pattern), (long Length, DateTime Written, DateTime? At)> _firstTimes = new();

    /// <summary>Every line of the file, in its own encoding (for the kinds of lines a log has).</summary>
    public static IEnumerable<string> AllLines(string path) => Lines(path);

    // Every line of the file (the empty ones too), in its own encoding, without the blanks at its end.
    static IEnumerable<string> Lines(string path)
    {
        var (encoding, mark) = EncodingOf(path);
        using var lines = new TextLines(path, encoding, mark);
        while (lines.Next(out var line)) yield return line.TrimEnd().ToString();
    }

    // A time at the start of a line, as logs write it (ISO 8601 too: `T`, and an offset or Z, as a datetime is read:
    // DESIGN.md §11.101), and a level in brackets after it (after `=>` too, or straight after the bracket of the time:
    // `[2026-11-11T16:35:40.591][Info]`).
    const string Offset = @"(?:Z|\s?[+-]\d{2}:?\d{2})";
    static readonly Regex Stamp = new(@"^\[?((?:\d{4}-\d{2}-\d{2}[ T])?\d{2}:\d{2}(?::\d{2}(?:[.,]\d{1,7})?)?" + Offset + @"?)(?![ \t]+\d{4}[-/]\d{1,2}[-/]\d{1,2})\]?(?:[,;|]?\s+|(?=\[))(?:=>\s*)?(\[?(?:TRACE|DEBUG|INFORMATION|INFO|NOTICE|WARNING|WARN|ERROR|FATAL|CRITICAL|VERBOSE|TRC|DBG|INF|WRN|ERR|FTL)\]?)?", RegexOptions.IgnoreCase);

    const string LevelWords = "TRACE|DEBUG|INFORMATION|INFO|NOTICE|WARNING|WARN|ERROR|FATAL|CRITICAL|VERBOSE|TRC|DBG|INF|WRN|ERR|FTL";

    // The ways a line begins with a time that Soro does not read as one, each with how it is written (a format of .NET).
    // Which of the day and the month comes first, of `09/11/2026`, is told by the values: a first number over 12 is a day.
    static readonly (Regex Begins, Func<IReadOnlyList<string>, string> How)[] OtherStamps =
    [
        (new(@"^\[?(\d{1,2})/(\d{1,2})/(\d{4}) \d{1,2}:\d{2}:\d{2}(?:([:.,])(\d{1,7}))?"), found =>
        {
            var ms = found.Select(l => Regex.Match(l, @"^\[?(\d{1,2})/(\d{1,2})/(\d{4}) \d{1,2}:\d{2}:\d{2}(?:([:.,])(\d{1,7}))?")).ToList();
            bool dayFirst = ms.Any(m => int.Parse(m.Groups[1].Value) > 12) && ms.All(m => int.Parse(m.Groups[2].Value) <= 12);
            var part = ms.FirstOrDefault(m => m.Groups[4].Success);
            return (dayFirst ? "dd/MM/yyyy" : "MM/dd/yyyy") + " HH:mm:ss" + (part != null ? part.Groups[4].Value + new string('f', part.Groups[5].Length) : "");
        }),
        // (A year of two figures: the month first, unless a first number over 12 says a day, or over 31 a year.)
        (new(@"^\[?(\d{2})/(\d{2})/(\d{2}) \d{2}:\d{2}:\d{2}(?:[.,]\d{1,7})?"), found =>
        {
            var ms = found.Select(l => Regex.Match(l, @"^\[?(\d{2})/(\d{2})/(\d{2}) [\d:]+(?:([.,])(\d+))?")).ToList();
            string day = ms.Any(m => int.Parse(m.Groups[1].Value) > 31) ? "yy/MM/dd" : ms.Any(m => int.Parse(m.Groups[1].Value) > 12) && ms.All(m => int.Parse(m.Groups[2].Value) <= 12) ? "dd/MM/yy" : "MM/dd/yy";
            var part = ms.FirstOrDefault(m => m.Groups[4].Success);
            return day + " HH:mm:ss" + (part != null ? part.Groups[4].Value + new string('f', part.Groups[5].Length) : "");
        }),
        (new(@"^\[?\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2}(?:[.,]\d{1,7})?"), found => "yyyy/MM/dd HH:mm:ss" + (Regex.Match(found[0], @"^\[?[\d/]+ [\d:]+([.,])(\d+)") is { Success: true } m ? m.Groups[1].Value + new string('f', m.Groups[2].Length) : "")),
        (new(@"^\[?\d{1,2}-\p{L}{3}-\d{4} \d{2}:\d{2}:\d{2}(?:[.,]\d{1,7})?"), found => "dd-MMM-yyyy HH:mm:ss" + (Regex.Match(found[0], @"^\[?\S+ [\d:]+([.,])(\d+)") is { Success: true } m ? m.Groups[1].Value + new string('f', m.Groups[2].Length) : "")),
        // (The day of the week before it, the year after the time: `Sun Dec 13 06:50:37 2026`.)
        // (A day of one figure after one blank or two, `Sat Jan 2 05:26:24 2027`, `Sat Jan  2 …`: with one blank it was
        // no time, and on the first nine days of a month such a log was left out of the draft as a text with no time.)
        (new(@"^\p{L}{3} \p{L}{3} {1,2}\d{1,2} \d{2}:\d{2}:\d{2} \d{4}"), _ => "ddd MMM d HH:mm:ss yyyy"),
        // (A syslog's: no year, the day of one figure after two blanks, or one.)
        (new(@"^\p{L}{3} {1,2}\d{1,2} \d{2}:\d{2}:\d{2}"), _ => "MMM d HH:mm:ss"),
        // (The time first, the day after it: `[09:29:25.348 2026/09/11]`. Taken for a time with no day, the day was left
        // out, and the lines were told to take theirs from the name of the file. Soro-Lab r73, DESIGN.md §11.318.)
        (new(@"^\[?\d{2}:\d{2}:\d{2}(?:[.,]\d{1,7})? \d{4}[-/]\d{2}[-/]\d{2}"), found =>
            Regex.Match(found[0], @"^\[?[\d:]+(?:([.,])(\d+))? \d{4}([-/])") is var m
                ? "HH:mm:ss" + (m.Groups[1].Success ? m.Groups[1].Value + new string('f', m.Groups[2].Length) : "") + $" yyyy{m.Groups[3].Value}MM{m.Groups[3].Value}dd" : ""),
    ];

    // The format with who wrote the line before what it says, `{発信}: {内容}`, when every line it reads writes a name and a
    // colon there (`WebClient: …`, `UpdateDownloader: …`), of a few names; else null. (The kinds of lines said so, `9/9/9
    // 9:9:9.9 WebClient:`, and the format read it into 内容: the column was added by hand. Soro-Lab r82.) Not a level
    // (`Error: …`), nor what a sentence begins with: as few names as half the lines at most, eighty at most.
    static string? Colon(string format, IEnumerable<string> lines)
    {
        Regex rx;
        try { rx = new Regex(FromFormat(format), RegexOptions.None, Patience); }
        catch (Exception e) when (e is Syntax.SyntaxException or ArgumentException) { return null; }
        var said = new List<string>();
        try
        {
            foreach (var l in lines)
                if (rx.Match(l) is { Success: true } m && m.Groups["message"] is { Success: true } g) said.Add(g.Value);
        }
        catch (RegexMatchTimeoutException) { return null; }
        if (said.Count < 5) return null;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in said)
        {
            if (WriterColon().Match(s) is not { Success: true } w || Regex.IsMatch(w.Groups[1].Value, "^(?:" + LevelWords + ")$", RegexOptions.IgnoreCase)) return null;
            names.Add(w.Groups[1].Value);
        }
        return names.Count <= 80 && names.Count * 2 <= said.Count ? format.Replace("{message}", "{writer}: {message}", StringComparison.Ordinal) : null;
    }
    [GeneratedRegex(@"^([A-Za-z_][\w.\-]*(?:::[\w.\-]+)*):[ \t]")]
    private static partial Regex WriterColon();

    // A line that begins with a time written another way than Soro reads one (`09/11/2026 09:16:23:842 …`, a syslog's
    // `Dec 13 10:00:00 …`): a format that reads it by how it is written, `{時刻:datetime MM/dd/yyyy HH:mm:ss:fff}`. Or
    // with no time, a level first, after a number or not (`3 info using npm`, `ERROR: …`, `[WARN] …`): the level and
    // what it says. Else nothing: it does not look like a log.
    static (string[] Lines, string? Pattern, string? Format, string? Tags) Wider(string[] lines, List<string> sample)
    {
        string? Reads(string format, string? said = null)
        {
            Regex rx;
            try
            {
                rx = new Regex(FromFormat(format), RegexOptions.None, Patience);
                // (Most of the lines: the others go on the row above, as lines under a row do.)
                // (Three lines in ten: the others go on the row above, a stack trace, a message of many lines.)
                return sample.Count(l => rx.IsMatch(l)) * 10 >= sample.Count * 3 ? format : null;
            }
            catch (Exception e) when (e is Syntax.SyntaxException or RegexMatchTimeoutException) { return null; }
        }
        // (A browser's: `[37608:26292:1213/145234.444:WARNING:chrome_main_delegate.cc(748)] …`, the process and the thread,
        // the month and the day and the time with no year, the level, where in the source.)
        // (Its levels have figures, `VERBOSE1`: a word to the colon, made a level where it is put with others, `level(重さ)`.)
        if (sample.Count(l => Regex.IsMatch(l, @"^\[\d+:\d+:\d{4}/\d{6}\.\d{3}:[A-Z0-9]+:[^\]]+\]")) * 10 >= sample.Count * 3
            && Reads("[{pid}:{tid}:{time:datetime MMdd/HHmmss.fff}:{level}:{writer}] {message}") is { } browser)
            return (lines, FromFormat(browser), browser, null);
        foreach (var (begins, how) in OtherStamps)
        {
            var found = sample.Where(l => begins.IsMatch(l)).ToList();
            if (found.Count * 10 < sample.Count * 3) continue;
            string written = how(found);
            bool bracketed = found.Count(l => l.StartsWith('[')) * 2 >= found.Count;
            string time = (bracketed ? "[" : "") + "{time:datetime " + written + "}" + (bracketed ? "]" : "");
            var after = found.Select(l => begins.Replace(l, "").TrimStart(']')).ToList();
            // (Its zone after a blank, `… 2026 UTC - Current process`: read with the time; and a dash before what it says.)
            if (after.Count(l => Regex.IsMatch(l, @"^ (?:Z|UTC|GMT|[+-]\d{2}:?\d{2})(?:\s|$)")) * 10 >= after.Count * 9)
            {
                after = [.. after.Select(l => Regex.Replace(l, @"^ \S+", ""))];
            }
            if (after.Count(l => l.StartsWith(" - ", StringComparison.Ordinal)) * 10 >= after.Count * 9)
            {
                time += " -";
                after = [.. after.Select(l => l.StartsWith(" - ", StringComparison.Ordinal) ? l[2..] : l)];
            }
            bool levelBracket = after.Count(l => Regex.IsMatch(l, @"^\s*\[(?:" + LevelWords + @")\]", RegexOptions.IgnoreCase)) * 2 >= after.Count;
            bool level = levelBracket || after.Count(l => Regex.IsMatch(l, @"^\s*(?:" + LevelWords + @")\b", RegexOptions.IgnoreCase)) * 2 >= after.Count;
            // (Tags in brackets straight after the time, `[12/03/26 06:52:01.849][Updater:core][21624:18164][…`: as many
            // as every line writes, two at most, a column each; what follows them is what the line says.)
            var tagged = after.Select(l => Regex.Match(l, @"^(?:(\s*)\[[^\]]*\]){0,2}")).ToList();
            int tags = level ? 0 : tagged.Min(m => m.Groups[1].Captures.Count);
            bool apart = tags > 0 && tagged.Count(m => m.Groups[1].Captures[0].Length > 0) * 2 >= tagged.Count;
            string tagColumns = string.Concat(Enumerable.Range(2, tags).Select(n => (apart ? " " : "") + "[{tag" + n + "}]"));
            // (What the line writes straight after the bracket of its time, with no blank: `[09:29:25.348 2026/09/11]INFO: …`.)
            string blank = bracketed && after.Count(l => l.Length > 0 && !char.IsWhiteSpace(l[0])) * 2 > after.Count ? "" : " ";
            // (Who wrote the line, in brackets after its level, and a colon after it or not: `INFO: [nvtopps::InitImpl]: …`.)
            var past = level && !levelBracket ? after.Select(l => Regex.Replace(l, @"^\s*(?:" + LevelWords + @")\b[:!]?", "", RegexOptions.IgnoreCase)).ToList() : [];
            string writer = past.Count > 0 && past.Count(l => Regex.IsMatch(l, @"^\s+\[[^\]\s]+\]:?\s")) * 10 >= past.Count * 9
                ? "[{writer}]" + (past.Count(l => Regex.IsMatch(l, @"^\s+\[[^\]\s]+\]:\s")) * 2 > past.Count ? ":" : "") + " " : "";
            foreach (var format in new[] { tags > 0 ? time + tagColumns + (after.Count(l => Regex.IsMatch(l, @"^(?:\s*\[[^\]]*\]){" + tags + @"}\s")) * 2 >= after.Count ? " " : "") + "{message}" : "",
                writer.Length > 0 ? time + blank + "{level:level} " + writer + "{message}" : "",
                tags == 0 && writer.Length == 0 ? Colon(time + blank + (level ? (levelBracket ? "[{level:level}] " : "{level:level} ") : "") + "{message}", found) ?? "" : "",
                time + blank + (level ? (levelBracket ? "[{level:level}] " : "{level:level} ") : "") + "{message}", time + blank + "{message}" }.Where(f => f.Length > 0))
                if (Reads(format) is { } read)
                {
                    // (More in brackets after those the format reads, `[fn][0x0][{guid}][type:9]`, as many as the line
                    // has: they stay in 内容, and `bracket(内容, N)` takes one. Said with what the first places hold: a
                    // result code was taken by a pattern written three times. DESIGN.md §11.163.)
                    string? more = null;
                    if (format.Contains("{tag", StringComparison.Ordinal))
                    {
                        // (As `bracket` counts them: a pair inside another is part of what the outer holds.)
                        static List<string> Pairs(string text)
                        {
                            var pairs = new List<string>();
                            int depth = 0, open = 0;
                            for (int i = 0; i < text.Length; i++)
                            {
                                if (text[i] == '[') { if (depth++ == 0) open = i + 1; }
                                else if (text[i] == ']' && depth > 0 && --depth == 0) pairs.Add(text[open..i]);
                            }
                            return pairs;
                        }
                        var rest = after.Select(l => Pairs(Regex.Replace(l, @"^(?:\s*\[[^\]]*\]){" + tags + "}", ""))).ToList();
                        var counts = rest.Select(r => r.Count).ToList();
                        if (counts.Count(n => n > 0) * 2 >= counts.Count)
                        {
                            var held = Enumerable.Range(1, Math.Min(3, counts.Max())).Select(n => (N: n, Values: rest.Where(r => r.Count >= n)
                                .Select(r => r[n - 1] is var v && v.Length > 30 ? v[..30] + "…" : v).Where(v => v.Length > 0).Distinct().Take(3).ToList())).Where(h => h.Values.Count > 0);
                            more = $"the lines write {counts.Min()} to {counts.Max()} more [ ] after those the format reads, and they are in message: `bracket(message, 1)` is what the first of them holds, `bracket(message, 2)` the second (empty where a line has fewer), a column each when named, `col result = bracket(message, 2)`. What they hold: "
                                + string.Join("; ", held.Select(h => $"{h.N}: {string.Join(", ", h.Values)}"));
                        }
                    }
                    return (lines.Count(l => begins.IsMatch(l)) * 2 < lines.Length ? [.. found.Take(8)] : lines, FromFormat(read), read, more);
                }
        }
        // A level first. The words of levels differ from one writer to the next (`silly`, `http`): a word in that place
        // of few values, some of them levels every writer knows.
        var first = sample.Select(l => Regex.Match(l, @"^(?:(\d+)\s+)?(\[)?([A-Za-z]+)(\])?(:)?\s")).ToList();
        if (first.Count(m => m.Success) * 10 >= sample.Count * 9)
        {
            var words = first.Where(m => m.Success).Select(m => m.Groups[3].Value).ToList();
            var kinds = words.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            bool numbered = first.Count(m => m.Groups[1].Success) * 10 >= sample.Count * 9;
            bool levelBracket = first.Count(m => m.Groups[2].Success && m.Groups[4].Success) * 2 >= sample.Count;
            bool colon = first.Count(m => m.Groups[5].Success) * 2 >= sample.Count;
            if (kinds.Count <= 12 && words.Count(w => Regex.IsMatch(w, "^(?:" + LevelWords + ")$", RegexOptions.IgnoreCase)) * 4 >= words.Count
                && Reads((numbered ? "{num:int} " : "") + (levelBracket ? "[{level:level}]" : "{level:level}") + (colon ? ": " : " ") + "{message}") is { } read)
                return (lines, FromFormat(read), read, "the lines have no time: the rows are in the order they are written in (`line()`), and what is asked by time (`around`, `overview`, a `pair`) is not asked of them");
        }
        return (lines, null, null, null);
    }

    /// <summary>
    /// For a text file that is no table as it stands (no commas, no tabs, no rows of JSON): its first lines, and a
    /// pattern to start from when its lines begin with a time (and a level). Null: it does not look like a log.
    /// </summary>
    public static (string[] Lines, string? Pattern) Guess(string path) => Guessed(path) is var (lines, pattern, _, _) ? (lines, pattern) : default;

    /// <summary>
    /// The same, and the `format` that says it as the line is written (`{時刻:datetime} => [{重さ}] {内容}`), when that
    /// reads every line the pattern reads (else null: the pattern is said). DESIGN.md §11.104. And, when the lines write
    /// more or fewer [tags] after the level, how many and how the format reads them (§11.108).
    /// </summary>
    public static (string[] Lines, string? Pattern, string? Format, string? Tags) Guessed(string path)
    {
        var lines = Lines(path).Where(l => l.Trim().Length > 0).Take(8).ToArray();
        // (Of a log whose lines with a time stand among many without, such as bodies of answers: the lines with a time.)
        var sample = Lines(path).Where(l => l.Trim().Length > 0).Take(2000).ToList();
        var timedLines = sample.Where(l => Stamp.IsMatch(l)).Take(8).ToArray();
        // (No time as Soro reads one at the start of the lines: one written another way, or a level alone. DESIGN.md §11.148.)
        if (timedLines.Length == 0) return Wider(lines, sample);
        if (lines.Count(l => Stamp.IsMatch(l)) * 2 < lines.Length) lines = timedLines;
        int timed = lines.Count(l => Stamp.IsMatch(l));
        // (Nearly every line: where half the lines write `Warning: …` after the time and the others begin with any word,
        // that word was read as a level, `Client` of `Client version: …`, and nothing said so. DESIGN.md §11.149.)
        bool level = lines.Count(l => Stamp.Match(l) is { Success: true } m && m.Groups[2].Success) * 10 >= timed * 9;
        // (A time without a day: the day is then in the name of the file or its folder, `stem()`, `folder()`.)
        bool dated = lines.Any(l => Regex.IsMatch(l, @"^\[?\d{4}-\d{2}-\d{2}"));
        // (The offset with the time, when the lines write one: a datetime is read with it.)
        bool offset = lines.Any(l => Stamp.Match(l) is { Success: true } m && Regex.IsMatch(m.Groups[1].Value, Offset + "$"));
        string zone = offset ? Offset + "?" : "";
        string time = dated ? @"(?<time>\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}:\d{2}(?:[.,]\d+)?" + zone + ")" : @"(?<time>\d{2}:\d{2}:\d{2}(?:[.,]\d+)?" + zone + ")";
        // (Of the lines with a time: a log that writes what it says on the line under the time, a robot's, has lines among
        // the first that begin with `[` and are no time, `[Workflow] started`, and its times were looked for in brackets,
        // which no line of it has. Soro-Lab F0002.)
        bool bracketed = lines.Count(l => l.StartsWith('[') && Stamp.IsMatch(l)) * 2 > timed;
        string start = bracketed ? @"^\[" + time + @"\]" : "^" + time;
        // (`2026-12-08T18:06:01.47+09:00 => [INFO] …`: the arrow between the time and the level.)
        bool arrow = lines.Count(l => Stamp.Match(l) is { Success: true } m && l[(m.Groups[1].Index + m.Groups[1].Length)..].TrimStart(']', ' ').StartsWith("=>")) * 2 >= timed;
        // (`2026-09-11 09:32:15, Info   DISM …`: a mark straight after the time, before the blank.)
        string mark = new[] { ",", ";", "|" }.FirstOrDefault(sign => lines.Count(l => Stamp.Match(l) is { Success: true } m && l[(m.Groups[1].Index + m.Groups[1].Length)..].TrimStart(']').StartsWith(sign)) * 2 >= timed) ?? "";
        string between = Regex.Escape(mark) + (bracketed || mark.Length > 0 ? @"\s*" : @"\s+") + (arrow ? @"=>\s*" : "");
        var guessed = level ? start + between + @"\[?(?<level>[A-Za-z]+)\]?\s+(?:-\s+)?(?<message>.*)$" : start + between + @"(?<message>.*)$";

        // The same as the line is written: what stands between the parts, as most of the lines write it.
        var stamps = lines.Select(l => (Line: l, M: Stamp.Match(l))).Where(x => x.M.Success).ToList();
        bool Most(Func<string, Match, bool> holds) => stamps.Count(x => holds(x.Line, x.M)) * 2 > stamps.Count;
        string after(string l, Match m) => l[(m.Groups[1].Index + m.Groups[1].Length + (bracketed ? 1 : 0))..];
        bool spaced = Most((l, m) => after(l, m).StartsWith(' ') || after(l, m).StartsWith('\t'));
        bool levelBracket = level && Most((l, m) => m.Groups[2].Success && m.Groups[2].Value.StartsWith('['));
        bool dash = level && Most((l, m) => m.Groups[2].Success && l[(m.Groups[2].Index + m.Groups[2].Length)..].TrimStart().StartsWith("- "));
        // (An offset written after a blank, `2026-12-02 15:08:30.860 +09:00`: the time's zone, read with it (DESIGN.md
        // §11.258). After a time without its day, a column of its own: a time of a day has no zone.)
        bool spacedOffset = Most((l, m) => Regex.IsMatch(m.Groups[1].Value, @"\s[+-]\d{2}:?\d{2}$"));
        string head = (bracketed ? "[" : "") + (dated ? "{time:datetime}" : "{time:time}" + (spacedOffset ? " {offset}" : "")) + (bracketed ? "]" : "")
            + mark + (arrow ? " => " : spaced || mark.Length > 0 ? " " : "")
            + (level ? (levelBracket ? "[{level:level}]" : "{level:level}") + (dash ? " - " : " ") : "");
        // (Tags in brackets after the level, `[UiPath.Studio] [4]`: a column each. Counted over every line of the file with
        // a time and a level, not the first few: a line that writes fewer than the format reads goes, unread, onto the row
        // above it (DESIGN.md §11.108); and lines that write more stood after the first 2,000 of a robot's log, which were
        // all of one writer, so the format had no `[{タグ}]?` for them (§11.110). What is kept of each line is how many
        // it writes and the kind at each place, not its tags.)
        string tags = "", someTags = "";
        string? told = null;
        if (level && !dash)
        {
            var bracketTags = new Regex(@"\G\s*\[([^\]\s]*)\]");
            static string KindOf(string tag) => tag.Length == 0 ? "" : tag.All(char.IsDigit) ? "thread" : Regex.IsMatch(tag, @"^\d+(\.\d+)+$") ? "version" : "writer";
            var linesOf = new SortedDictionary<int, int>();          // how many tags → how many lines write so many
            var kindsAt = new List<HashSet<string>>();               // the kinds each place holds, over every line
            var firstOf = new Dictionary<int, string[]>();           // a line's tags, the first of each number
            var valuesAt = new List<List<string>>();                 // what each place holds, the first three there are
            var keysAt = new List<HashSet<string>>();                // what the tags of each place begin with, `robot-request-id=` (none: ""), as far as two of them
            var tracesAt = new List<int>();                          // how many tags of each place are a W3C traceparent,
            var othersAt = new List<int>();                          // and how many are something else (the empty ones are neither)
            var sameAt = new List<int>();                            // how many lines write at each place what they write at the first,
            var linesAt = new List<int>();                           // of how many that have the place
            bool Traces(int at) => at < tracesAt.Count && tracesAt[at] > 0 && othersAt[at] == 0;
            foreach (var l in Lines(path))
            {
                if (Stamp.Match(l) is not { Success: true, Groups: var g } || !g[2].Success) continue;
                var found = bracketTags.Matches(l, g[2].Index + g[2].Length);
                linesOf[found.Count] = linesOf.GetValueOrDefault(found.Count) + 1;
                for (int i = 0; i < found.Count; i++)
                {
                    if (kindsAt.Count <= i) { kindsAt.Add([]); valuesAt.Add([]); }
                    kindsAt[i].Add(KindOf(found[i].Groups[1].Value));
                    if (keysAt.Count <= i) { keysAt.Add([]); tracesAt.Add(0); othersAt.Add(0); sameAt.Add(0); linesAt.Add(0); }
                    string written = found[i].Groups[1].Value;
                    linesAt[i]++;
                    if (i > 0 && written == found[0].Groups[1].Value) sameAt[i]++;
                    // (A tag left empty, `[]`, says nothing of what the place holds: 84 lines of a robot's log wrote
                    // `[]` where 6,499 wrote `[robot-request-id=…]`, and the place was named タグ5. Soro-Lab r58, DESIGN.md §11.290.)
                    if (written.Length == 0) continue;
                    if (keysAt[i].Count < 2) keysAt[i].Add(TagKey.Match(written).Value);
                    if (TraceParent.IsMatch(written)) tracesAt[i]++; else othersAt[i]++;
                    if (valuesAt[i].Count < 3 && found[i].Groups[1].Value is { Length: > 0 } tag && (tag.Length > 40 ? tag[..40] + "…" : tag) is var held && !valuesAt[i].Contains(held)) valuesAt[i].Add(held);
                }
                if (!firstOf.ContainsKey(found.Count)) firstOf[found.Count] = [.. found.Select(t => t.Groups[1].Value)];
            }
            int counted = linesOf.Values.Sum();
            int fewest = counted == 0 ? 0 : linesOf.Keys.First(), most = counted == 0 ? 0 : linesOf.Keys.Last();
            // (As many as every line writes. When some lines write more, those after them are `[{タグ}]?`, if the ones all
            // write are of a kind at each place on every line (a name, a number, a version): else past the first, which says
            // who wrote the line, a column would be one thing on one line and another on the next (`[UserHost] [HubConnection]
            // [版]` and `[UserHost] [版]`).)
            bool alike = fewest > 0 && Enumerable.Range(0, fewest).All(i => kindsAt[i].Count == 1);
            int common = fewest == most ? Math.Min(3, fewest) : alike && fewest <= 3 ? fewest : Math.Min(1, fewest);
            int some = fewest != most && alike && fewest <= 3 ? Math.Min(3, most - fewest) : 0;
            if (common > 0)
            {
                var named = new List<string>();
                foreach (var v in firstOf.First(f => f.Key >= common).Value.Take(common))
                    named.Add(Traces(named.Count) && !named.Contains("traceparent") ? "traceparent"
                        : KindOf(v) is var kind && kind.Length > 0 && !named.Contains(kind) ? kind : "tag" + (named.Count + 1));
                tags = string.Concat(named.Select(n => "[{" + n + "}] "));
                // (A tag some lines write that says what it is, `[robot-request-id=…]` on every line that has one at that
                // place: read by that, under that name, wherever it stands among them. Named by its place it had to be
                // given a name by guessing, and a line that left out the tag before it would have put another in its
                // column. DESIGN.md §11.170.)
                someTags = string.Concat(Enumerable.Range(common + 1, some).Select(n => n - 1 < keysAt.Count && keysAt[n - 1] is { Count: 1 } keys && keys.First() is { Length: > 1 } key
                    && Regex.Replace(key[..^1], @"[^\p{L}\p{Nd}_]", "_") is var named1 && Syntax.Lexer.IsName(named1)
                    ? "[" + key + "{" + named1 + "}]? "
                    // (What every tag of the place is, by how it is written: `00-<32 hex>-<16 hex>-<2 hex>` is the
                    // traceparent of the W3C's trace context, whatever the product.)
                    : Traces(n - 1) && !tags.Contains("{traceparent}", StringComparison.Ordinal) ? "[{traceparent}]? " : "[{tag" + n + "}]? "));
            }
            if (fewest != most)
                told = $"the lines write {fewest} to {most} [tags] after the level ("
                    + string.Join(", ", linesOf.OrderByDescending(n => n.Value).Take(4).Select(n => $"{n.Key}: {n.Value:#,0} lines"))
                    + $" of {counted:#,0}): " + (some > 0
                        ? $"the format reads the {common} every line writes, and `[{{tag}}]?` each of {some} more that some write (empty where a line does not); the rest of a line is message"
                        : $"the format reads {(common > 0 ? "the first, who wrote the line" : "none of them")}, and the rest are in message: past it, the same place holds one thing on one line and another on the next. `[{{x}}]?` reads a tag that some lines write");
            // (What the columns named by their place hold, the first values there are: `タグ4` says nothing, and was
            // never looked at; with what it holds it is given a name. DESIGN.md §11.141.)
            var placed = Regex.Matches(tags + someTags, @"\{(tag(\d+))\}").Select(m => (Name: m.Groups[1].Value, At: int.Parse(m.Groups[2].Value) - 1))
                .Where(p => p.At < valuesAt.Count && valuesAt[p.At].Count > 0)
                // (A place that mostly writes the writer of the line over again: said, for the values alone look like a
                // host's name or a second writer, and it was named so.)
                .Select(p => $"{p.Name}: {string.Join(", ", valuesAt[p.At])}"
                    + (p.At > 0 && p.At < sameAt.Count && linesAt[p.At] > 0 && sameAt[p.At] * 2 >= linesAt[p.At] ? $" (the same as the first tag on {sameAt[p.At] * 100 / linesAt[p.At]}% of the lines)" : "")).ToList();
            if (placed.Count > 0) told = (told == null ? "" : told + ". ") + $"What the tags named by their place hold (give them names of what they are): {string.Join("; ", placed)}";
        }
        // A log written in columns: after the level, the next thing begins at one of two places on every line, a word
        // (who wrote the line) at the nearer, and where that is blank, the message at the farther. Then the level and
        // the word are columns of a width, `{重さ:level 21} {発信:6}`: read to the next blank, the lines that leave the
        // word blank gave the first word of their message for it. (Windows' setup and servicing logs. DESIGN.md §11.153.)
        string? columns = null;
        if (level && !levelBracket && !dash && tags.Length == 0)
        {
            var held = new List<(string Line, int Level, int At, int Wide)>();
            foreach (var l in sample)
            {
                if (Stamp.Match(l) is not { Success: true } m || !m.Groups[2].Success) continue;
                int from = m.Groups[2].Index, at = from + m.Groups[2].Length;
                while (at < l.Length && l[at] == ' ') at++;
                if (at >= l.Length || l[at] == '[') continue;
                held.Add((l, from, at - from, m.Groups[2].Length));
            }
            // (Where the word stands on most lines, and where what follows it does.)
            static int Next(string line, int from)
            {
                int end = line.IndexOf(' ', from);
                if (end < 0) return -1;
                while (end < line.Length && line[end] == ' ') end++;
                return end < line.Length ? end : -1;
            }
            if (held.Count >= 20)
            {
                // (The nearer of the two places most lines begin at: the lines without a word may be the most.)
                int near = held.GroupBy(h => h.At).OrderByDescending(g => g.Count()).Take(2).Where(g => g.Count() * 50 >= held.Count).Min(g => g.Key);
                var worded = held.Where(h => h.At == near).ToList();
                var follows = worded.Select(h => Next(h.Line, h.Level + near) - h.Level).Where(n => n > 0).GroupBy(n => n).OrderByDescending(g => g.Count()).FirstOrDefault();
                int far = follows?.Key ?? 0, room = far - near - 1;
                // (Each word in its room, with what follows at the farther place; the lines without a word begin there.
                // And padded, the level and the word both: a level and a word of one length each on every line, a blank
                // between, are no columns to tell.)
                // (Nearly all: a message that begins with blanks of its own is one line in some hundreds.)
                bool inRoom = room is >= 2 and <= 40 && near >= 3 && worded.Count(h =>
                {
                    int end = h.Line.IndexOf(' ', h.Level + near);
                    if (end < 0) return h.Line.Length - (h.Level + near) <= room;
                    int next = Next(h.Line, h.Level + near);
                    return end - (h.Level + near) <= room && (next < 0 || next == h.Level + far);
                }) * 20 >= worded.Count * 19;
                bool others = held.Count(h => h.At != near && h.At != far) * 20 <= held.Count && worded.Count >= 10;
                bool padded = worded.Any(h => near - h.Wide >= 2) && worded.Any(h => h.Line.IndexOf(' ', h.Level + near) is var end && end >= 0 && end + 1 < h.Line.Length && h.Line[end + 1] == ' ');
                if (inRoom && others && padded)
                {
                    string before = head[..head.LastIndexOf("{level:level}", StringComparison.Ordinal)];
                    columns = before + $"{{level:level {near - 1}}} {{writer:{room}}} {{message}}";
                }
            }
        }
        // (Said only when it reads every line the pattern does: else the pattern. With the tags first, then fewer, then none.)
        // (Each pattern here is made of the file's own lines, and is given a second on each, as one a book writes is: a line
        // that keeps one longer is a guess given up, not a reading that never ends.)
        List<string> read;
        try
        {
            var byPattern = new Regex(guessed, RegexOptions.None, Patience);
            read = sample.Where(l => byPattern.IsMatch(l)).ToList();
        }
        catch (RegexMatchTimeoutException) { return (lines, guessed, null, told); }
        if (columns != null)
        {
            try
            {
                var byColumns = new Regex(FromFormat(columns), RegexOptions.None, Patience);
                if (read.Count > 0 && read.All(l => byColumns.IsMatch(l)))
                    return (lines, guessed, columns, "the lines are written in columns: the level and, after it, who wrote the line, each in its room (`{NAME:6}`: six characters, empty where they are blanks; a line that leaves the writer blank has its message after the room all the same). What else the level's room holds on some lines, a tag in brackets, is read past: to keep it, `{levelText:21}` with `col level = level(levelText)` and `col tag = match(levelText, \"\\[(.*)\\]\")`");
            }
            catch (Exception e) when (e is Syntax.SyntaxException or RegexMatchTimeoutException) { }
        }
        foreach (var format in new[] { tags.Length == 0 ? Colon(head + "{message}", read) ?? "" : "", head + tags + someTags + "{message}", head + tags + "{message}", head + "{message}" }.Where(f => f.Length > 0).Distinct())
        {
            try
            {
                var byFormat = new Regex(FromFormat(format), RegexOptions.None, Patience);
                if (read.Count > 0 && read.All(l => byFormat.IsMatch(l))) return (lines, guessed, format, told);
            }
            catch (Exception e) when (e is Syntax.SyntaxException or RegexMatchTimeoutException) { }
        }
        return (lines, guessed, null, told);
    }
}
