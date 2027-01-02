using System.Globalization;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// What is done with text in a formula: a text taken apart and put right (`left`, `replace`, `match`…), and a value
// read from a text, or made into one (`number`, `datetime`, `text`). For logs above all: a time written in a way of
// its own, a code inside a message, a level in lower case in one log and in upper case in another.
public sealed partial class Workbook
{
    // `内容 has word "429"`: the text holds the other where no letter, digit or `_` stands right before or after it, large
    // and small letters alike: `HTTP response 429`, not `Duration 14290ms` (DESIGN.md §11.108).
    static bool HasWord(string whole, string word)
    {
        if (word.Length == 0) return false;
        static bool Joins(char ch) => char.IsLetterOrDigit(ch) || ch == '_';
        for (int at = whole.IndexOf(word, StringComparison.OrdinalIgnoreCase); at >= 0; at = whole.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            int end = at + word.Length;
            if ((at == 0 || !Joins(whole[at - 1]) || !Joins(word[0])) && (end == whole.Length || !Joins(whole[end]) || !Joins(word[^1]))) return true;
        }
        return false;
    }

    // `内容 has "429"`: the text holds the other somewhere, large and small letters alike; and a number written at
    // either end of what is looked for is a number of its own there, with no digit and no letter of a name beside it:
    // `429` not in `14290ms`, not in `00:00:00.4291234`, not in an id, `…2bbdeb1c429c9f3c…`; `v25.10.1` not in
    // `v25.10.19`. Nobody looks for the middle of a number or of an id, and every text of digits looked for was a
    // number of its own (a status, a code, a port) found a hundred times in the times and ids beside it: 250 rows
    // for 11 in a robot's log, 18 of the last 29 in ids written in hex. Said under each answer of a question it was
    // (§11.133) and read past; in a book's mark it was said nowhere. Soro-Lab r22, r54; DESIGN.md §11.280.
    // (The letters and digits of ASCII alone: `エラー429が発生` holds the number, written as Japanese writes one. And
    // the `0x` before a number in hex is its sign, not a name: `80070005` is in `0x80070005`. The digits wherever
    // they stand: `match(内容, "429")`.)
    internal static bool HasText(ReadOnlySpan<char> whole, string part)
    {
        if (part.Length == 0) return true;
        bool head = char.IsAsciiDigit(part[0]), tail = EndsInNumber(part);
        if (!head && !tail) return whole.Contains(part, StringComparison.OrdinalIgnoreCase);
        for (int from = 0; from <= whole.Length - part.Length;)
        {
            int at = whole[from..].IndexOf(part, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return false;
            at += from;
            if ((!head || Apart(whole, at - 1, before: true)) && (!tail || Apart(whole, at + part.Length, before: false))) return true;
            from = at + 1;
        }
        return false;
    }

    // Whether what stands at a place beside a number looked for leaves it a number of its own: the edge of the text,
    // or anything but a letter or a digit of ASCII; before it, the `x` of `0x` too.
    static bool Apart(ReadOnlySpan<char> whole, int at, bool before) =>
        at < 0 || at >= whole.Length || !char.IsAsciiLetterOrDigit(whole[at])
        || before && whole[at] is 'x' or 'X' && at > 0 && whole[at - 1] == '0' && (at == 1 || !char.IsAsciiLetterOrDigit(whole[at - 2]));

    // Whether a text looked for ends in a number: digits, and not those of a name, written straight after a letter
    // (`Win32`, `x64`, `sha256`, which go on as names do: `Win32Exception` holds `Win32`). `429`, `exit code 1`,
    // `v25.10.1` end in one.
    internal static bool EndsInNumber(string part)
    {
        int k = part.Length;
        while (k > 0 && char.IsAsciiDigit(part[k - 1])) k--;
        return k < part.Length && !(k > 0 && char.IsAsciiLetter(part[k - 1]));
    }

    // `starts`, `ends`: what the text begins with, what it ends with, letter for letter (large and small alike). Not as
    // `has` takes a number: where the text is looked at is said, and a start that ends in digits is the start of a
    // number, as meant (`終了コード starts "-1073"`, the codes of a kind; `状態 starts "5"`, the answers 5xx). They took
    // the number as `has` does, and `starts "-1073"` found none of five codes with nothing said. Soro-Lab r65,
    // DESIGN.md §11.299.
    static bool StartsText(string whole, string part) => whole.StartsWith(part, StringComparison.OrdinalIgnoreCase);

    static bool EndsText(string whole, string part) => whole.EndsWith(part, StringComparison.OrdinalIgnoreCase);

    /// <summary>The functions of text a formula calls.</summary>
    public static readonly string[] TextFunctions = ["text", "number", "int", "timespan", "date", "datetime", "len", "trim", "lower", "upper", "left", "right", "mid", "replace", "match", "matchAll", "matchCount", "find", "leftOf", "rightOf", "leftOfLast", "rightOfLast", "bracket", "hex", "shape", "level", "exception", "exceptionType", "secret", "firstLine", "body"];

    // What shape() makes of a text: a GUID is <guid>, a number in hex <hex>, what a URL asks ?…, then a run of digits is <n> (as soro_inspectFile counts the kinds of a
    // log's lines). Lines that say the same but for an id, a time or a count come to one text (DESIGN.md §11.100).
    [GeneratedRegex(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b", RegexOptions.CultureInvariant)]
    private static partial Regex Guid();

    [GeneratedRegex(@"(?<=_)(?=[0-9A-Fa-f]*\d)(?=[0-9A-Fa-f]*[A-Fa-f])[0-9A-Fa-f]{4,}(?![A-Za-z0-9])")]
    private static partial Regex MixedHex();

    [GeneratedRegex(@"[ \t]{2,}|\t")]
    private static partial Regex BlankRun();
    // (Not a short run straight after a letter: a part of a name, Win32, x64, O365, v1, Robot0, which every line of its kind
    // writes the same. A longer one is an id, Client27858262. DESIGN.md §11.104. Nor one before a colon: the hour of a time
    // written after its day, 2026-12-03T14:05, which kept a group of its own for each hour, §11.106.)
    // (Nor the digits of a code: a word of capitals alone and at most five digits, NU1801, CS0246, SR255. `NU1801: Unable
    // to load…` came to `NU9: …`, and the code could not be read, nor searched for. A longer run is an id all the same,
    // KB5031455. DESIGN.md §11.124.)
    // (A run is taken from its first digit, or left whole.)
    // (Nor the three digits of an answer of HTTP, after `status`, `response`, `HTTP` or `code`: `Unsuccessful HTTP response
    // 429` came to `response 9`, and a table of errors did not say which. A status is a kind, not a number that differs
    // from row to row. DESIGN.md §11.133.)
    [GeneratedRegex(@"(?<![A-Za-z\d])(?!(?<=\b(?i:status|response|https?|code)\s*(?:[:=]\s*)?)\d{3}(?!\d))\d+|(?<=[A-Za-z])(?:(?<!(?<![A-Za-z0-9_])[A-Z]+)\d{4,}|\d{6,}|\d{4,5}(?=[A-Za-z_]))|(?<=[A-Za-z])(?<!(?<![A-Za-z0-9_])[A-Z]+)\d{1,3}(?=:)", RegexOptions.CultureInvariant)]
    private static partial Regex DigitRun();
    // (Also a number in hex, 0x80004005, which digits alone made 9x9D9; a long run of hex, a trace's id; and what a URL
    // asks after its `?`, which differs at every request: DESIGN.md §11.102.)
    [GeneratedRegex(@"\b0[xX][0-9a-fA-F]+\b|\b(?=[0-9a-fA-F]*\d)(?=[0-9a-fA-F]*[a-fA-F])[0-9a-fA-F]{16,}\b", RegexOptions.CultureInvariant)]
    private static partial Regex Hex();
    // (And a run of eight to fifteen, more of its digits than its letters: an HRESULT or a status written without its 0x,
    // `failed to initialize!: 8007007e`, `C0000005`, which came to `9e` and `C9`, and a table of kinds said neither that it
    // was a code nor which. A word of more letters, `abc1234def`, is a part of a name as before. DESIGN.md §11.329.)
    [GeneratedRegex(@"\b(?=[0-9a-fA-F]*\d)(?=[0-9a-fA-F]*[a-fA-F])[0-9a-fA-F]{8,15}\b", RegexOptions.CultureInvariant)]
    private static partial Regex ShortHex();

    static string ShortHexes(string text) => ShortHex().Replace(text, m =>
    {
        int digits = 0;
        foreach (char c in m.ValueSpan) if (c is >= '0' and <= '9') digits++;
        return digits * 2 > m.Length ? "<hex>" : m.Value;
    });
    [GeneratedRegex(@"(?<=\S)\?[\w.%$-]+=[^\s""'<>]*", RegexOptions.CultureInvariant)]
    private static partial Regex UrlAsks();
    // (A path in quotes, which differs from file to file of one message: `指定した依存関係 '…/msvcp140_1.dll' を読み込めません`
    // was nine kinds, one a DLL, and filled the top of a table of kinds. Not an address, `'https://…'`. DESIGN.md §11.143.)
    [GeneratedRegex(@"(?<q>['""])(?![^'""\r\n]*://)[^'""\r\n]*[\\/][^'""\r\n]*\k<q>", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedPath();

    // (An assembly by its name alone, without the version, culture and key .NET writes after it in a full name:
    // `'Microsoft.Management.Infrastructure, Version=1.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35'` and the
    // same with no version were two kinds of one failure, and two rows of a table of the top eight. Soro-Lab r50.)
    [GeneratedRegex(@"(?:,\s*(?:Version|Culture|PublicKeyToken|processorArchitecture|Retargetable|ContentType)=[^,'""\s\]\)]+)+", RegexOptions.CultureInvariant)]
    private static partial Regex AssemblyParts();

    static string AssemblyName(string text) =>
        text.Contains("Culture=", StringComparison.Ordinal) || text.Contains("Version=", StringComparison.Ordinal) || text.Contains("PublicKeyToken=", StringComparison.Ordinal) ? AssemblyParts().Replace(text, "") : text;

    /// <summary>A text with its GUIDs made &lt;guid&gt;, numbers in hex &lt;hex&gt;, what a URL asks after `?` `?…`, a path in quotes &lt;path&gt;, and each run of digits &lt;n&gt;.</summary>
    /// <remarks>
    /// A column of a log's rows shapes every row, side by side. Each pass is made as code (no interpreter's runner made
    /// for the threads that share it), and a pass that cannot find anything is not made: a GUID has its `-`, what a URL
    /// asks its `?`, a number in hex and a run of digits a digit. (A text that a pass leaves as it was is the same string.)
    /// </remarks>
    public static string Shape(string text)
    {
        // (A run of blanks is one: the same message written deeper in, `dvi:      Device not started`, is the same kind.
        // DESIGN.md §11.155.)
        if (text.Contains("  ", StringComparison.Ordinal) || text.Contains('\t')) text = BlankRun().Replace(text, " ");
        text = AssemblyName(text);
        if (text.Contains('-')) text = Guid().Replace(text, "<guid>");
        if (text.Contains('?')) text = UrlAsks().Replace(text, "?…");
        if (text.AsSpan().IndexOfAny('\\', '/') >= 0 && text.AsSpan().IndexOfAny('\'', '"') >= 0) text = QuotedPath().Replace(text, m => m.Groups["q"].Value + "<path>" + m.Groups["q"].Value);
        if (!HasDigit(text)) return text;
        // (An id written in hex after a `_`, letters and digits both, `dev_7d67`, `VID_0BDA`: one thing, not `9d9`. Its
        // digits alone made 9 left half an id, which told no device and joined none. DESIGN.md §11.156.)
        // (`<n>`, as the others stand between angles: written 9, `BG_ERROR_CONTEXT=9` of a line that said 2 was read as
        // what the log says. Soro-Lab r105, DESIGN.md §11.397.)
        return DigitRun().Replace(MixedHex().Replace(ShortHexes(Hex().Replace(text, "<hex>")), "<hex>"), "<n>");

        // (`\d`: any digit, as the regular expression reads one; most texts are ASCII, and asked so first.)
        static bool HasDigit(string text)
        {
            var span = text.AsSpan();
            if (span.IndexOfAnyInRange('0', '9') >= 0) return true;
            if (!System.Text.Ascii.IsValid(span)) foreach (char c in span) if (char.IsDigit(c)) return true;
            return false;
        }
    }

    /// <summary>The same, but what <paramref name="keep"/> finds is kept as it is (`shape(内容, "Status:\d+")`): the parts between are shaped.</summary>
    public static string Shape(string text, Regex keep)
    {
        var sb = new System.Text.StringBuilder();
        int at = 0;
        foreach (Match m in keep.Matches(text))
        {
            if (m.Length == 0) continue;
            sb.Append(Shape(text[at..m.Index])).Append(m.Value);
            at = m.Index + m.Length;
        }
        return sb.Append(Shape(text[at..])).ToString();
    }

    // What level() makes of the levels logs write (Serilog's INF, .NET's Information, a robot's INFO, I): one word each.
    // Another text is as it is: nothing a log says is lost. DESIGN.md §11.103.
    internal static readonly (string Level, string[] Spellings)[] LogLevels =
    [
        // (And as Windows writes them in an event log exported in Japanese: 詳細, 情報, 警告, エラー, 重大.)
        ("Trace", ["T", "TRC", "TRACE", "V", "VRB", "VERBOSE", "詳細"]),
        ("Debug", ["D", "DBG", "DEBUG"]),
        ("Info", ["I", "INF", "INFO", "INFORMATION", "INFORMATIONAL", "NOTICE", "情報"]),
        ("Warn", ["W", "WRN", "WARN", "WARNING", "警告"]),
        ("Error", ["E", "ERR", "ERROR", "エラー"]),
        ("Fatal", ["F", "FTL", "FATAL", "CRIT", "CRITICAL", "重大"]),
    ];

    // (Each spelling to its level, asked of the text as it stands, trimmed, in any case: a column of a log's rows asks it
    // of every row, without a string made for the asking.)
    static readonly System.Collections.Frozen.FrozenDictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> LevelOfSpelling =
        System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(LogLevels.SelectMany(l => l.Spellings.Select(s => KeyValuePair.Create(s, l.Level))), StringComparer.OrdinalIgnoreCase)
            .GetAlternateLookup<ReadOnlySpan<char>>();

    // Where a level stands among them, of the word level() gives for it (`Warn`: 3); null for any other text.
    // The number a text writes in hex, `0x00000103`, `0x103` or `103h`. Null: none.
    internal static ulong? HexOf(string written)
    {
        var digits = written.AsSpan().Trim();
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) digits = digits[2..];
        else if (digits.EndsWith("h", StringComparison.OrdinalIgnoreCase)) digits = digits[..^1];
        return digits.Length is > 0 and <= 16 && ulong.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code) ? code : null;
    }

    internal static bool IsLevel(string text) => LevelRank(text) != null;
    static int? LevelRank(string text) => Array.FindIndex(LogLevels, l => l.Level == text) is >= 0 and var i ? i : null;

    /// <summary>The days of the week as `.weekday` gives them, Monday first (ISO 8601, as `.week` begins).</summary>
    public static readonly string[] Weekdays = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

    // (Two days of the week, by the week's order: by their letters, Fri came first and Wed last. DESIGN.md §11.297.)
    static int? WeekdayRank(string text) => Array.IndexOf(Weekdays, text) is >= 0 and var i ? i : null;

    // A length of time to the smallest part its format writes, the nearest: 18.867s as `s秒` is 19秒, as a quote says it
    // (it was 18秒, cut off, beside a 19s of the same length on the same page). DESIGN.md §11.140.
    static TimeSpan Rounded(TimeSpan span, string format)
    {
        var plain = Regex.Replace(format, @"\\.|'[^']*'|""[^""]*""", "");
        long unit = plain.IndexOfAny(['f', 'F']) >= 0 ? 0 : plain.Contains('s') ? TimeSpan.TicksPerSecond : plain.Contains('m') ? TimeSpan.TicksPerMinute : plain.Contains('h') ? TimeSpan.TicksPerHour : plain.Contains('d') ? TimeSpan.TicksPerDay : 0;
        return unit == 0 ? span.Duration() : new TimeSpan((long)Math.Round(span.Duration().Ticks / (double)unit, MidpointRounding.AwayFromZero) * unit);
    }

    // A format of a length of time as .NET writes it, with the letters that are no part of it quoted for it (`d日h時間`).
    static string SpanFormat(string format)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < format.Length; i++)
        {
            char ch = format[i];
            if (ch is '\'' or '"') { int close = format.IndexOf(ch, i + 1); if (close < 0) close = format.Length - 1; sb.Append(format, i, close - i + 1); i = close; }
            else if (ch == '\\' && i + 1 < format.Length) { sb.Append(ch).Append(format[++i]); }
            else if (ch is 'd' or 'h' or 'm' or 's' or 'f' or 'F' or '%') sb.Append(ch);
            else sb.Append('\\').Append(ch);
        }
        return sb.ToString();
    }

    // (Of a text that goes on after its level, `Info       [0x0601c2]`, a column of a log that holds a tag beside it: its
    // first word, when that is a level. DESIGN.md §11.153.)
    public static string Level(string text)
    {
        var said = text.AsSpan().Trim();
        if (LevelOfSpelling.TryGetValue(said, out var level)) return level;
        int end = said.IndexOfAny(' ', '\t');
        var word = end > 0 ? said[..end] : said;
        if (end > 0 && LevelOfSpelling.TryGetValue(word, out var first)) return first;
        // (A level written with how deep it is, `VERBOSE1` of Chromium and what is built on it, `DEBUG3` of PostgreSQL:
        // the level of the word, a whole word of four letters or more, with digits after it. 59,510 rows of a browser's
        // log stayed `VERBOSE1`, and were held against by `starts "VERBOSE"`. Soro-Lab r62, DESIGN.md §11.296.)
        var bare = word.TrimEnd("0123456789");
        return bare.Length >= 4 && bare.Length < word.Length && LevelOfSpelling.TryGetValue(bare, out var deep) ? deep : said.ToString();
    }

    // A moment kept as a number, counted from 1970-01-01 00:00 UTC (Unix time): `unix` its seconds, `unixms` its
    // milliseconds. Written where a way a time is written is said: `col timestamp : datetime unixms` of a column of a
    // file, `datetime(timestamp, "unixms")` in a formula. A time is kept as a clock shows it (DESIGN.md §3.25): the
    // moment is told by the clock of the zone the table says (`zone +09:00`), else the book, else UTC. `zone local`:
    // this machine's, with its summer time as it was at each moment. (A column of 13 digits was made a time by
    // `1970-01-01 09:00:00 + timestamp * 1ms`, the nine hours of one machine written into the book. DESIGN.md §11.165.)
    // (`unixus` its microseconds, 16 figures: a driver's telemetry keeps its times so. Soro-Lab r73, DESIGN.md §11.318.)
    internal static long? UnixUnit(string how) => how switch { "unix" => TimeSpan.TicksPerSecond, "unixms" => TimeSpan.TicksPerMillisecond, "unixus" => TimeSpan.TicksPerMicrosecond, _ => null };

    // What a way of counting from 1970 counts, and its word.
    internal static string Counted(long unit) => unit == TimeSpan.TicksPerSecond ? "seconds" : unit == TimeSpan.TicksPerMillisecond ? "milliseconds" : "microseconds";
    internal static string Way(long unit) => unit == TimeSpan.TicksPerSecond ? "unix" : unit == TimeSpan.TicksPerMillisecond ? "unixms" : "unixus";

    /// <summary>The ways of counting from 1970, for what is said of one.</summary>
    internal const string UnixWays = "`datetime unix` (seconds), `datetime unixms` (milliseconds) or `datetime unixus` (microseconds)";

    // The zone the times of a table are told in: its own, else the book's; none said: UTC.
    // (The book's first: the clock every time of the book is told by. DESIGN.md §11.178.)
    internal TimeSpan ZoneOffset(TableDecl? of) => (Decl.Zone ?? of?.Zone) is { } zone ? OffsetOfZone(zone) ?? TimeSpan.Zero : TimeSpan.Zero;
    internal bool ZoneIsLocal(TableDecl? of) => Decl.Zone != null ? Decl.ZoneLocal : of?.ZoneLocal == true;
    internal bool ZoneSaidFor(TableDecl? of) => (of?.Zone ?? Decl.Zone) != null;

    internal static TimeSpan? OffsetOfZone(string zone) => zone is "Z" or "UTC" or "GMT" ? TimeSpan.Zero
        : Regex.Match(zone, @"^([+-])([0-9]{2}):?([0-9]{2})$") is { Success: true } m
            ? (m.Groups[1].Value == "-" ? -1 : 1) * new TimeSpan(int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), 0) : null;

    static readonly DateTime UnixStart = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    // The time a count is, or why it is none. A count of seconds read as milliseconds is a day of January 1970, and
    // one of milliseconds read as seconds is past the year 9999: each is said with the word that reads it.
    internal static string? FromUnix(decimal n, UnixTime by, out DateTime at)
    {
        at = default;
        // (Of 9 to 11 figures a count of seconds, 12 to 14 of milliseconds, 15 to 17 of microseconds: one read by another
        // way is a day of 1970, or past the year 9999, and is said with the way that reads it.)
        string? Rather(long unit) => unit == by.Unit ? null : $"a count of {Counted(unit)}, which is `{Way(unit)}` ({UnixStart.AddTicks((long)(n * unit)):yyyy-MM-dd} so)";
        long? fits = n switch { >= 100_000_000m and < 100_000_000_000m => TimeSpan.TicksPerSecond, >= 100_000_000_000m and < 100_000_000_000_000m => TimeSpan.TicksPerMillisecond, >= 100_000_000_000_000m and < 100_000_000_000_000_000m => TimeSpan.TicksPerMicrosecond, _ => null };
        if (fits is { } unit && Rather(unit) is { } rather)
            return n * by.Unit > (DateTime.MaxValue - UnixStart).Ticks - TimeSpan.TicksPerDay
                ? $"{n:0.###} as {Counted(by.Unit)} since 1970 is past the year 9999: {rather}"
                : $"{n:0.###} as {Counted(by.Unit)} since 1970 is a day of {UnixStart.AddTicks((long)(n * by.Unit)):yyyy-MM}: {rather}";
        decimal ticks = n * by.Unit;
        if (ticks < 0 || ticks > (DateTime.MaxValue - UnixStart).Ticks - TimeSpan.TicksPerDay)
            return $"{n:0.###} is no count of {Counted(by.Unit)} since 1970-01-01 00:00 UTC";
        var utc = UnixStart.AddTicks((long)ticks);
        at = DateTime.SpecifyKind(by.Local ? TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local) : utc + by.Offset, DateTimeKind.Unspecified);
        return null;
    }

    // The first exception a text names, and what it says on its line: `System.TimeoutException: Connect timed out`.
    // (An assembly it names, by its name alone: see AssemblyName.)
    static readonly Regex Thrown = new(@"\b(?<type>(?:[A-Za-z_]\w*\.)*[A-Za-z_]\w*Exception)\b(?::[^\r\n]*)?", RegexOptions.CultureInvariant);

    public static string Exception(string text) => Thrown.Match(text) is { Success: true } m ? AssemblyName(m.Value.TrimEnd()) : "";

    // The exception alone, without what it says: `System.TimeoutException`. What the rows of one failure share when
    // what they say differs from row to row (a path, a count, a name): `by 型 = exceptionType(内容)`.
    public static string ExceptionType(string text) => Thrown.Match(text) is { Success: true } m ? m.Groups["type"].Value : "";

    // The first line of a text that is not empty, and the lines after it (a log's row with its stack trace under it):
    // found where it ends, not by cutting the text into its lines (a row may hold a stack of thousands).
    static string FirstLine(string text) => FirstFilled(text, out var line, out _) ? text.AsSpan(line).Trim().ToString() : "";

    static string Body(string text)
    {
        if (!FirstFilled(text, out _, out int after)) return "";
        var rest = text[after..];
        return (rest.Contains('\r') ? rest.Replace("\r\n", "\n") : rest).Trim('\n');
    }

    // Where the first line that is not empty is, and where the line after it starts (the end, if none does).
    static bool FirstFilled(string text, out Range line, out int after)
    {
        for (int at = 0; at <= text.Length;)
        {
            int end = text.IndexOf('\n', at);
            int next = end < 0 ? text.Length : end;
            if (!text.AsSpan(at, next - at).IsWhiteSpace()) { line = at..next; after = end < 0 ? text.Length : end + 1; return true; }
            if (end < 0) break;
            at = end + 1;
        }
        (line, after) = (default, 0);
        return false;
    }

    // The patterns of `match`, compiled once for each thread: a column of a log's rows runs one on every row (a million),
    // side by side (DESIGN.md §11.6). Of every version of every book (a book is made again at each edit; a pattern is the
    // same whoever asks). One for each thread, as a Regex keeps one runner: threads that asked one Regex made a runner for
    // nearly every match, 2.6 GB of them in one calculation of a book. (Patterns typed one letter at a time are each one:
    // past so many, they are let go.)
    // (`shape` and `match` each their own: the same pattern is read by them in two ways, `match` with `^` and `$` at
    // every line.)
    [ThreadStatic] static Dictionary<string, Regex>? _shapes, _matches;
    // (And the formats of `find`: the pattern each comes to and the type of its column, or why it is none.)
    [ThreadStatic] static Dictionary<string, (Regex? Rx, string Type, string? Wrong)>? _finds;
    const int MostPatterns = 500;

    Value TextFunction(CallExpr c, Ctx ctx)
    {
        string Written(int i) => ctx.Formula.Slice(c.Args[i]);
        ErrorValue Usage(string how) => Err("SR216", $"write {how}");
        // The arguments, calculated (an error in one is the answer): on the stack, as a column of a log calls one on
        // every row. No function of text takes more than three; past them, a call is told how to write it.
        var args = new Three();
        int count = c.Args.Count;
        for (int i = 0; i < count; i++)
        {
            var v = Eval(c.Args[i], ctx);
            if (v is ErrorValue) return v;
            if (i < 3) args[i] = v;
        }
        Value? TextOf(int i, out string s)
        {
            s = "";
            // (What reads a text to its end, or searches it, reads a cell that was cut whole, from its file: §11.134.)
            if (args[i] is TextValue t) { s = i == 0 && c.Name is "lineHas" or "match" or "matchAll" or "matchCount" or "find" or "rightOf" or "rightOfLast" or "bracket" or "exception" or "exceptionType" or "secret" or "len" or "right" ? Whole(t.S) : t.S; return null; }
            return Err("SR303", $"{c.Name} needs a text, but '{Written(i)}' is {Kind(args[i])}" + (args[i] is NumberValue or DateValue or DateTimeValue ? $": text({Written(i)}) makes one" : ""));
        }
        Value? WholeOf(int i, out int n)
        {
            n = 0;
            if (args[i] is NumberValue { } k && k.N == decimal.Truncate(k.N) && k.N is >= 0 and <= 1_000_000) { n = (int)k.N; return null; }
            return Err("SR303", $"{c.Name} needs a whole number from 0 for '{Written(i)}', but it is {(args[i] is ErrorValue ? Kind(args[i]) : Format(args[i]))}");
        }
        // An empty cell stays empty: there is nothing in it to take apart or to read.
        if (count > 0 && args[0] is EmptyValue) return EmptyValue.Instance;

        switch (c.Name)
        {
            case "text":
            {
                if (count is not (1 or 2)) return Usage("text(VALUE) or text(VALUE, \"FORMAT\"): the format as .NET writes one (\"yyyy-MM-dd HH\", \"0.00\")");
                string? format = null;
                if (count == 2) { if (TextOf(1, out var f) is { } bad) return bad; format = f; }
                try
                {
                    return new TextValue(args[0] switch
                    {
                        TextValue t => t.S,
                        // (A whole number in hex, `text(終了コード, "X8")`: C0000005, as .NET writes an integer: `X` in
                        // capitals, `x` small, then how many digits at least. One below nothing is the 32 bits it is
                        // kept in, as an exit code of Windows is written, -1073741819 the same code as 0xC0000005; one
                        // that does not fit them, the 64. What `hex(t)` reads, written. Soro-Lab r62, DESIGN.md §11.296.)
                        NumberValue n when format is ['x' or 'X', ..] && format.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0 =>
                            n.N != decimal.Truncate(n.N) || n.N < long.MinValue || n.N > ulong.MaxValue ? throw new FormatException()
                            : n.N >= 0 ? ((ulong)n.N).ToString(format, CultureInfo.InvariantCulture)
                            : n.N >= int.MinValue ? ((int)n.N).ToString(format, CultureInfo.InvariantCulture) : ((long)n.N).ToString(format, CultureInfo.InvariantCulture),
                        NumberValue n when format != null => n.N.ToString(format, CultureInfo.InvariantCulture),
                        NumberValue n => n.N.ToString("0.############################", CultureInfo.InvariantCulture),
                        DateValue d when format != null => d.D.ToString(format, CultureInfo.InvariantCulture),
                        DateTimeValue t when format != null => t.T.ToString(format, CultureInfo.InvariantCulture),
                        // (A length of time in words: text(再開 - 停止, "d日h時間") is 6日13時間. The letters of no part of it
                        // are written as they are, without the quotes .NET asks for. DESIGN.md §11.112.)
                        SpanValue span when format != null => (span.S < TimeSpan.Zero ? "-" : "") + Rounded(span.S, format).ToString(SpanFormat(format), CultureInfo.InvariantCulture),
                        BoolValue b => b.B ? "true" : "false",
                        var other => Format(other),
                    });
                }
                catch (FormatException) { return Err("SR303", $"'{format}' is not a format text() can write with (\"yyyy-MM-dd HH:mm\", \"0.00\"; a whole number in hex, \"X8\")"); }
            }
            case "number":
            {
                if (count != 1) return Usage("number(TEXT)");
                if (args[0] is NumberValue) return args[0];
                if (TextOf(0, out var s) is { } bad) return bad;
                var plain = s.Trim().Replace(",", "");
                return TryNumber(plain, out var n) ? new NumberValue(n, Unit.None) : Err("SR303", $"'{s}' is not a number");
            }
            case "int":
            {
                // A whole number a text writes, named as its type is (`: int`, `{n:int}`), as number() is: `int(match(内容,
                // "attempts: (\d+)"))`. A number with a part is not made whole: what way to make it so, round(), floor()
                // or ceil(), is said. (Written by a session that had `{n:int}` in a format and `: int` of a column, and
                // found no int(). Soro-Lab r73, DESIGN.md §11.318.)
                if (count != 1) return Usage("int(TEXT): the whole number a text writes (int(\"42\") is 42)");
                if (args[0] is EmptyValue) return args[0];
                decimal whole;
                if (args[0] is NumberValue counted) whole = counted.N;
                else
                {
                    if (TextOf(0, out var s) is { } bad) return bad;
                    if (!TryNumber(s.Trim().Replace(",", ""), out whole)) return Err("SR303", $"'{s}' is not a whole number");
                }
                return whole == decimal.Truncate(whole) ? new NumberValue(whole, args[0] is NumberValue { } kept ? kept.Unit : Unit.None)
                    : Err("SR303", $"{whole} is not a whole number: round({Written(0)}), floor({Written(0)}) or ceil({Written(0)}) makes it one");
            }
            case "hex":
            {
                // The number a text writes in hex: 0x00000103, 0x103 and 103h are 259. A code of a log stays as it is
                // written (a text, `0x00000103`: what is looked for in the log), and is a number where it is compared:
                // `コード = 0x103`, `コード >= 0xe0000000`, which are read as of hex(コード) (ExprParser.InHex); by its name
                // where it is sorted by or calculated with. An empty cell is empty. DESIGN.md §11.158, §11.395.
                if (count != 1) return Usage("hex(TEXT): the number a text writes in hex (hex(code) - 0x100)");
                if (args[0] is EmptyValue or NumberValue) return args[0];
                if (TextOf(0, out var written) is { } badHex) return badHex;
                return HexOf(written) is { } code ? new NumberValue(code, Unit.None) : EmptyValue.Instance;   // (what is no number in hex, `REBOOT_REQUIRED` among the codes: no number, as an empty cell)
            }
            case "timespan":
            {
                // A length of time a text writes: 4100ms, 2.5s, 10min, 1:30:00. (Named as its type is, as text(), number(),
                // date() and datetime() are: DESIGN.md §11.93.)
                if (count != 1) return Usage("timespan(TEXT): a length of time as it is written (4100ms, 2.5s, 0:01:30)");
                if (args[0] is SpanValue) return args[0];
                // (A number in s, ms, min, h or d: the length of time it is. DESIGN.md §11.187.)
                if (args[0] is NumberValue counted && AsSpan(counted) is { } length) return length;
                if (TextOf(0, out var s) is { } bad) return bad;
                return TrySpan(s.Trim().Replace(" ", ""), out var span) ? new SpanValue(span) : Err("SR303", $"'{s}' is not a length of time (4100ms, 2.5s, 10min, 1:30:00)");
            }
            case "date" or "datetime":
            {
                bool day = c.Name == "date";
                if (count is not (1 or 2)) return Usage($"{c.Name}(TEXT) or {c.Name}(TEXT, \"FORMAT\"): the format as .NET writes one (\"dd/MM/yyyy HH:mm:ss\")");
                if (day && args[0] is DateValue || !day && args[0] is DateTimeValue) return args[0];
                if (day && args[0] is DateTimeValue whole) return new DateValue(DateOnly.FromDateTime(whole.T));
                // A day and a time of day written apart: datetime(fileDate(), 時刻), the time as a log writes it (10:00:01.120).
                if (!day && args[0] is DateValue && count == 2 && args[1] is EmptyValue) return EmptyValue.Instance;
                if (!day && count == 2 && args[0] is DateValue on)
                {
                    if (TextOf(1, out var clock) is { } badClock) return badClock;
                    return TimeSpan.TryParse(clock.Trim(), CultureInfo.InvariantCulture, out var of) && of >= TimeSpan.Zero && of < TimeSpan.FromDays(1)
                        ? TimeOfText(on.D.ToDateTime(TimeOnly.MinValue) + of, null, ctx.Table)
                        : Err("SR303", $"'{clock}' is not a time of day (10:00:01.120)");
                }
                // A number that counts from 1970-01-01 00:00 UTC, as programs keep a moment: datetime(timestamp, "unixms")
                // of its milliseconds, "unix" of its seconds. The moment by the clock of the book's zone. DESIGN.md §11.165.
                if (count == 2 && args[1] is TextValue { S: var counted } && UnixUnit(counted) is { } unit)
                {
                    decimal n;
                    if (args[0] is NumberValue { } moment) n = moment.N;
                    else if (args[0] is TextValue { S: var digits } && TryNumber(digits.Trim(), out var read)) n = read;
                    else return Err("SR303", $"{c.Name}(…, \"{counted}\") needs a number, the {Counted(unit)} since 1970-01-01 00:00 UTC, but '{Written(0)}' is {(args[0] is TextValue { S: var no } ? $"'{no}'" : Kind(args[0]))}");
                    // (Told by the clock the book says: made again when it says another.)
                    if (_making is { } noting) noting.Read(ClockOfText(ctx.Table).Fact, false);
                    if (FromUnix(n, new UnixTime(unit, ZoneOffset(ctx.Table?.Decl), ZoneIsLocal(ctx.Table?.Decl)), out var at) is { } why) return Err("SR303", why);
                    return day ? new DateValue(DateOnly.FromDateTime(at)) : new DateTimeValue(at);
                }
                if (TextOf(0, out var s) is { } bad) return bad;
                s = s.Trim();
                if (count == 2)
                {
                    if (TextOf(1, out var format) is { } badFormat) return badFormat;
                    // (A time is told by the clock of the book, as one read of a cell is: see TimeOfText. One whose
                    // format reads its zone was told by the clock of this machine, whatever the book said.)
                    if (!day && format.Contains('z'))
                        return DateTimeOffset.TryParseExact(s, format, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var moment)
                            ? TimeOfText(moment.DateTime, moment.Offset, ctx.Table)
                            : Err("SR303", $"'{s}' is not a time written as \"{format}\"");
                    if (DateTime.TryParseExact(s, format, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var read))
                        return day ? new DateValue(DateOnly.FromDateTime(read)) : TimeOfText(read, null, ctx.Table);
                    return Err("SR303", $"'{s}' is not a {(day ? "date" : "time")} written as \"{format}\"");
                }
                if (day && TryDate(s, out var d)) return new DateValue(d);
                if (TryDateTime(s, out var t)) return day ? new DateValue(DateOnly.FromDateTime(t)) : TimeOfText(t, OffsetWritten(ZoneOf(s)), ctx.Table);
                // (A day alone is that day at its start, as a cell that writes one is: not moved.)
                if (!day && TryDate(s, out var midnight)) return new DateTimeValue(midnight.ToDateTime(TimeOnly.MinValue));
                return Err("SR303", $"'{s}' is not a {(day ? "date" : "time")} Soro reads by itself: say how it is written, {c.Name}({Written(0)}, \"dd/MM/yyyy HH:mm\")");
            }
            case "shape":
            {
                if (count is not (1 or 2)) return Usage("shape(TEXT), or shape(TEXT, \"PATTERN\"): what the pattern finds is kept as it is");
                if (TextOf(0, out var s) is { } bad) return bad;
                if (count == 1) return new TextValue(Shape(s).Trim(' '));
                if (TextOf(1, out var pattern) is { } badPattern) return badPattern;
                var patterns = _shapes ??= [];
                if (!patterns.TryGetValue(pattern, out var keep))
                {
                    try { keep = new Regex(AnySpace.Pattern(pattern), RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromSeconds(1)); }
                    catch (ArgumentException e) { return Err("SR303", $"'{pattern}' is not a pattern: {e.Message}"); }
                    if (patterns.Count >= MostPatterns) patterns.Clear();
                    patterns[pattern] = keep;
                }
                try { return new TextValue(Shape(s, keep).Trim(' ')); }
                catch (RegexMatchTimeoutException) { return Err("SR303", $"the pattern '{pattern}' took too long on '{(s.Length > 40 ? s[..40] + "…" : s)}'"); }
            }
            case "secret":
            {
                // The kind of secret a text seems to hold (`a JWT`, `a Bearer token`: what `mask secrets` hides and a
                // finding counts); empty where it holds none. The rows that hold one are found by what they are, not by
                // the place a finding named, which moves as the file is written on: `first(履歴 where secret(入力) !=
                // empty)`, `count(履歴 where secret(入力) is not empty)`. Never the secret itself. DESIGN.md §11.165.
                if (count != 1) return Usage("secret(TEXT): the kind of secret the text seems to hold (a JWT, a Bearer token, a password written out), empty where none (TABLE where secret(message) is not empty)");
                if (TextOf(0, out var held) is { } bad) return bad;
                // (And what the name of its column makes one, `secret(password)`: SecretNamed.)
                return (SecretIn(held) ?? SecretNamed(NameSaid(c.Args[0]), held)) is { } kind ? new TextValue(kind) : EmptyValue.Instance;
            }
            case "level" or "exception" or "exceptionType" or "firstLine" or "body":
            {
                if (count != 1) return Usage($"{c.Name}(TEXT)");
                if (TextOf(0, out var s) is { } bad) return bad;
                var made = c.Name switch
                {
                    "level" => Level(s),
                    "exception" => Exception(s),
                    "exceptionType" => ExceptionType(s),
                    // (A first line that is itself longer than a row keeps: from the file, whole.)
                    "firstLine" => FirstLine(s) is var line && IsCut(line) ? FirstLine(Whole(s)) : line,
                    _ => Body(s),
                };
                return made.Length == 0 ? EmptyValue.Instance : new TextValue(made);
            }
            case "len" or "trim" or "lower" or "upper":
            {
                if (count != 1) return Usage($"{c.Name}(TEXT)");
                if (TextOf(0, out var s) is { } bad) return bad;
                return c.Name switch
                {
                    "len" => new NumberValue(new StringInfo(s).LengthInTextElements, Unit.None),
                    "trim" => new TextValue(s.Trim()),
                    "lower" => new TextValue(s.ToLowerInvariant()),
                    _ => new TextValue(s.ToUpperInvariant()),
                };
            }
            case "left" or "right":
            {
                if (count != 2) return Usage($"{c.Name}(TEXT, COUNT)");
                if (TextOf(0, out var s) is { } bad) return bad;
                if (WholeOf(1, out var n) is { } badCount) return badCount;
                if (c.Name == "left") s = PastTheCut(s, n);
                n = Math.Min(n, s.Length);
                return new TextValue(c.Name == "left" ? s[..n] : s[^n..]);
            }
            case "mid":
            {
                if (count != 3) return Usage("mid(TEXT, FROM, COUNT): FROM counts from 1");
                if (TextOf(0, out var s) is { } bad) return bad;
                if (WholeOf(1, out var from) is { } badFrom) return badFrom;
                if (WholeOf(2, out var n) is { } badCount) return badCount;
                s = PastTheCut(s, (long)Math.Max(from - 1, 0) + Math.Max(n, 0));
                int start = Math.Clamp(from - 1, 0, s.Length);
                return new TextValue(s.Substring(start, Math.Min(n, s.Length - start)));
            }
            case "replace":
            {
                if (count != 3) return Usage("replace(TEXT, OLD, NEW)");
                if (TextOf(0, out var s) is { } bad) return bad;
                if (TextOf(1, out var old) is { } badOld) return badOld;
                if (args[2] is not (TextValue or EmptyValue)) return Err("SR303", $"replace puts a text in, but '{Written(2)}' is {Kind(args[2])}");
                if (old.Length == 0) return new TextValue(s);
                string put = (args[2] as TextValue)?.S ?? "";
                var looked = AnySpace.For(s, old);
                if (ReferenceEquals(looked, s)) return new TextValue(s.Replace(old, put));
                // (A space of what is replaced finds any kind of space: found in the text with its spaces made plain,
                // and taken out of the text as it is. §11.166.)
                var made = new System.Text.StringBuilder();
                int from = 0;
                for (int at = looked.IndexOf(old, StringComparison.Ordinal); at >= 0; at = looked.IndexOf(old, from, StringComparison.Ordinal))
                {
                    made.Append(s, from, at - from).Append(put);
                    from = at + old.Length;
                }
                return new TextValue(made.Append(s, from, s.Length - from).ToString());
            }
            case "lineHas":
            {
                // `内容 line has all ("7D67", "CM_PROB_FAILED_START")`: one line of the text holds them all. Of a row of
                // many lines (a section of a log, a stack trace), `has all` holds where each is on a line of its own:
                // a mark of "the device that failed to start" stood on a section of 172 lines that named the device
                // on one and the failure, of another device, on the next. DESIGN.md §11.156.
                if (args[0] is EmptyValue) return BoolValue.False;
                if (TextOf(0, out var lines) is { } badLines) return badLines;
                var parts = new string[count - 1];
                for (int i = 1; i < count; i++) { if (TextOf(i, out parts[i - 1]) is { } badPart) return badPart; }
                if (parts.Contains("")) return LooksForNothing("line has", c, ctx);
                foreach (var part in parts) if (part.Contains(' ') && !AnySpace.Holds(part)) { lines = AnySpace.Plain(lines); break; }
                foreach (var line in lines.AsSpan().EnumerateLines())
                {
                    bool every = true;
                    foreach (var part in parts) if (!HasText(line, part)) { every = false; break; }
                    if (every) return BoolValue.True;
                }
                return BoolValue.False;
            }
            case "leftOf" or "rightOf" or "leftOfLast" or "rightOfLast":
            {
                // What stands before, or after, the first place a text is written in another: leftOf("Install - C:\x.inf",
                // " - ") is Install. Where it is not written: all of the text before it, nothing after it. (A title
                // of `KIND - WHAT` was cut by replace(題, match(題, " - (.*)$") ?? "", ""). DESIGN.md §11.154.)
                bool last = c.Name.EndsWith("Last", StringComparison.Ordinal), left = c.Name.StartsWith("left", StringComparison.Ordinal);
                // (`rightOfLast(題, "\")`: the name at the end of a path, what stands after its last `\`. §11.157.)
                if (count != 2) return Usage($"{c.Name}(TEXT, \"MARK\"): what stands {(left ? "before" : "after")} the {(last ? "last" : "first")} MARK in the text ({c.Name}(title, \"{(last ? "\\" : " - ")}\"))");
                if (TextOf(0, out var whole) is { } badText) return badText;
                if (TextOf(1, out var sign) is { } badSign) return badSign;
                // (A space of the mark finds any kind of space. The places are the text's own: §11.166.)
                var looked = AnySpace.For(whole, sign);
                int found = sign.Length == 0 ? -1 : last ? looked.LastIndexOf(sign, StringComparison.Ordinal) : looked.IndexOf(sign, StringComparison.Ordinal);
                return left ? new TextValue(found < 0 ? whole : whole[..found]) : found < 0 ? EmptyValue.Instance : new TextValue(whole[(found + sign.Length)..]);
            }
            case "find":
            {
                // What a text holds at a place written as a line of a log is written: find(内容, "Initialising client
                // {製品} with senderID") is what stands between the two. The words of a `format`, and of the `find` of a
                // table of sections: what is written is itself, a run of blanks any blanks, `{NAME}` what is read (to
                // the text written after it; to the next blank where a blank and another column follow, or nothing),
                // `{NAME:TYPE}` of a type, `{_}` read and not kept. Anywhere in the text, on one line of it. Empty
                // where the text is not written so. No regular expression, and nothing to escape but `{{`. (The
                // same was leftOf(rightOf(内容, "Initialising client "), " with senderID"), or a pattern: both
                // gave no word of why they found nothing. DESIGN.md §11.166.)
                // What it takes is `{}` (of a kind, `{:hex}`), with no name: a name in braces is a column's, and names
                // the column where a `find` line under the table makes it, `find 内容 "…/Patch/{元版}/{先版}/"`. The name
                // written here was said nowhere, and was a letter put there for want of one. Soro-Lab r90, DESIGN.md §11.347.
                const string usage = "find(TEXT, \"FORMAT\"): what the text holds where the format has {} (of a kind, {:int}, {:hex}), written as a `format` is (find(message, \"Initialising client {} with senderID\"); {_} for what is read and not kept; {} is a word, to the next blank or to what is written after it, and {:text} last is to the end of the line); empty where the text is not written so. Columns named by what they read: a line under the table, find message \"… {product} …\"";
                if (count != 2) return Usage(usage);
                if (TextOf(0, out var s) is { } bad) return bad;
                if (TextOf(1, out var format) is { } badFormat) return badFormat;
                var finds = _finds ??= [];
                if (!finds.TryGetValue(format, out var reads))
                {
                    const string lead = @"^[ \t]*";
                    try
                    {
                        reads = PatternRows.Taken(format, out var named) is not { } taken
                            ? (null, "", named.Count > 0
                                ? $"what find takes is {{}}, with no name ({string.Join(", ", named.Select(n => $"{{{n}}}"))} here): find({Written(0)}, \"{PatternRows.Unnamed(format)}\"). A name in braces names a column, of a line under the table: find {Written(0)} \"{format}\", a column each"
                                : $"find takes one {{}} (\"{format}\" has {PatternRows.TakenCount(format)}): {{_}} for what is read and not kept; several, a line under the table with their names, find {Written(0)} \"…{{fromVersion}}/{{toVersion}}…\", a column each")
                            : PatternRows.Found(taken) is var columns && columns.Count == 1 && columns[0] is var one
                                ? (new Regex(AnySpace.Pattern(one.Pattern.StartsWith(lead, StringComparison.Ordinal) ? one.Pattern[lead.Length..] : one.Pattern), RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled, TimeSpan.FromSeconds(1)), one.Type, null)
                                : (null, "", usage);
                    }
                    catch (SyntaxException e) { reads = (null, "", e.Message + ". " + char.ToUpperInvariant(usage[0]) + usage[1..]); }
                    catch (ArgumentException e) { reads = (null, "", $"\"{format}\" is not a format find can read by: {e.Message}"); }
                    if (finds.Count >= MostPatterns) finds.Clear();
                    finds[format] = reads;
                }
                if (reads.Rx == null) return Err("SR303", reads.Wrong!);
                try
                {
                    var m = reads.Rx.Match(!s.Contains('\r') ? s : s.Replace("\r\n", "\n"));
                    if (!m.Success || !m.Groups[1].Success) return EmptyValue.Instance;
                    string held = m.Groups[1].Value.Trim();
                    if (held.Length == 0) return EmptyValue.Instance;
                    // (A number where the format says one, `{n:int}`; a time as Soro reads one, `{時刻:datetime}`.)
                    if (reads.Type is "int" or "number" && TryNumber(held.Replace(',', '.'), out var n)) return new NumberValue(n, Unit.None);
                    if (reads.Type == "datetime" && TryDateTime(held, out var at)) return new DateTimeValue(at);
                    if (reads.Type == "date" && TryDate(held.Replace('/', '-'), out var day)) return new DateValue(day);
                    // (A level as level() writes it, and a time written its own way, as a `format` reads both: `find 内容
                    // "!{重さ:level}! ({コード:hex})"` kept ERROR and WARNING as they are written, `重さ >= "Warn"` was of no
                    // row, and what a page claimed of those rows held of none. Soro-Lab r103, DESIGN.md §11.395.)
                    if (reads.Type == "level") return new TextValue(Level(held));
                    if (reads.Type.StartsWith("datetime ", StringComparison.Ordinal))
                    {
                        string how = reads.Type["datetime ".Length..].Trim();
                        if (UnixUnit(how) is { } unit)
                            return !TryNumber(held, out var since) ? new TextValue(held)
                                : FromUnix(since, new UnixTime(unit, ZoneOffset(ctx.Table?.Decl), ZoneIsLocal(ctx.Table?.Decl)), out var moment) is { } why ? Err("SR303", why) : new DateTimeValue(moment);
                        if (TryDateTime(PatternRows.Stamped(held, how, default), out var stamped)) return new DateTimeValue(stamped);
                    }
                    if (reads.Type.StartsWith("date ", StringComparison.Ordinal)
                        && TryDate(PatternRows.Stamped(held, PatternRows.DayWay + reads.Type["date ".Length..].Trim(), default), out var written)) return new DateValue(written);
                    return new TextValue(held);
                }
                catch (RegexMatchTimeoutException) { return Err("SR303", $"the format \"{format}\" took too long on '{(s.Length > 40 ? s[..40] + "…" : s)}'"); }
            }
            case "bracket":
            {
                // What the N-th pair of square brackets in a text holds, from 1: bracket("[0x0][{guid}][type:9] done", 3)
                // is type:9. Empty where the text has fewer. A pair inside another is part of what the outer holds. (A
                // log of `[time][writer][pid:tid][function][value][value]…`, as many values as the line has: the format
                // read the first four, and the result code was match(内容, "^\[(0x[0-9a-fA-F]+)\]"), written three times.
                // No `[{タグ}]*` in a format: a line would have as many columns as it has brackets. DESIGN.md §11.163.)
                if (count != 2) return Usage("bracket(TEXT, N): what the N-th [ ] of the text holds, from 1 (bracket(message, 2) of `[0x0][type:9] done` is type:9); empty where it has fewer");
                if (TextOf(0, out var s) is { } bad) return bad;
                if (WholeOf(1, out var nth) is { } badNth) return badNth;
                if (nth == 0) return Err("SR303", $"bracket counts from 1: bracket({Written(0)}, 1) is what the first [ ] holds");
                int depth = 0, open = 0, seen = 0;
                for (int i = 0; i < s.Length; i++)
                {
                    if (s[i] == '[') { if (depth++ == 0) open = i + 1; }
                    else if (s[i] == ']' && depth > 0 && --depth == 0 && ++seen == nth) return new TextValue(s[open..i]);
                }
                return EmptyValue.Instance;
            }
            case "match" or "matchAll" or "matchCount":
            {
                // The part of a text a pattern finds: what its first group holds when it has one, else all it found.
                // matchAll: of every place it finds, a line each; matchCount: how many places. (The errors of a section
                // of a log, `^!!!`, are seven lines, and match gave the first. DESIGN.md §11.154.)
                if (count != 2 && c.Name != "match") return Usage($"{c.Name}(TEXT, \"PATTERN\"): {(c.Name == "matchAll" ? "every part of the text the pattern finds, a line each" : "how many parts of the text the pattern finds")} ({c.Name}(body, \"^!!!.*\"))");
                if (count != 2) return Usage("match(TEXT, \"PATTERN\"): a regular expression; with a group, what the group holds (match(message, \"code=(\\d+)\"))");
                if (TextOf(0, out var s) is { } bad) return bad;
                if (TextOf(1, out var pattern) is { } badPattern) return badPattern;
                var patterns = _matches ??= [];
                if (!patterns.TryGetValue(pattern, out var rx))
                {
                    // `^` and `$` at the start and end of every line of the text: a row of a log with a stack trace under it holds
                    // several lines, and `(\d+)ms$` is meant for the end of its first one.
                    try { rx = new Regex(AnySpace.Pattern(pattern), RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled, TimeSpan.FromSeconds(1)); }
                    catch (ArgumentException e) { return Err("SR303", $"'{pattern}' is not a pattern: {e.Message}"); }
                    if (patterns.Count >= MostPatterns) patterns.Clear();
                    patterns[pattern] = rx;
                }
                try
                {
                    // (A line ends at \n: `$` would not see the end of a line ended by \r\n.)
                    var m = rx.Match(!s.Contains('\r') ? s : s.Replace("\r\n", "\n"));
                    if (c.Name == "matchCount") return new NumberValue(m.Success ? rx.Count(!s.Contains('\r') ? s : s.Replace("\r\n", "\n")) : 0, Unit.None);
                    if (!m.Success) return EmptyValue.Instance;
                    if (c.Name == "matchAll")
                    {
                        var each = new List<string>();
                        for (var one = m; one.Success; one = one.NextMatch()) each.Add((one.Groups.Count > 1 ? one.Groups[1].Value : one.Value).TrimEnd());
                        return new TextValue(string.Join("\n", each));
                    }
                    return new TextValue(m.Groups.Count > 1 ? m.Groups[1].Value : m.Value);
                }
                catch (RegexMatchTimeoutException) { return Err("SR303", $"the pattern '{pattern}' took too long on '{(s.Length > 40 ? s[..40] + "…" : s)}'"); }
            }
        }
        return Err("SR216", $"unknown function '{c.Name}'");
    }

    [System.Runtime.CompilerServices.InlineArray(3)]
    struct Three { Value _first; }
}
