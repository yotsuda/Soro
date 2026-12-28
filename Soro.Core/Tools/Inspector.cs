using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// Describes a CSV file before a `table` is written for it: what each column holds, what is
/// missing and what does not fit, so the declaration is right the first time and nobody has to
/// read the whole file.
/// </summary>
public static partial class Inspector
{
    // A log written as text (no commas, no tabs, no rows of JSON; its lines begin with a time): its first lines, and a
    // start for a table that reads each line by a pattern. Null: it does not look like one.
    static string? AsText(string path, string name)
    {
        var (lines, pattern, format, tags) = PatternRows.Guessed(path);
        if (pattern == null) return null;
        var sb = new StringBuilder();
        sb.AppendLine($"{name} is a text, not rows: its lines begin with a time{(format != null && !format.Contains(":datetime") && !format.Contains(":time}") ? ", or with a level" : "")} (a log written as text). A table reads each line by a regular expression whose named groups are the columns; a line it does not find goes on the row above (a stack trace under its error).{Written(path)}");
        sb.AppendLine();
        sb.AppendLine("Its first lines:");
        foreach (var line in lines.Select(Workbook.WithoutSecrets)) sb.AppendLine("  " + (line.Length > 160 ? line[..160] + "…" : line));
        sb.AppendLine();
        sb.AppendLine("A start for the book (check the pattern against the lines above, and change the names):");
        sb.AppendLine($"table <name> from {Syntax.Lexer.Literal(name)}");
        // (No `lines` in the start: the lines without a time are mostly what goes on a row, a stack trace or the message
        // under its time, and `lines` would leave them out. It is said below as a choice, with that. DESIGN.md §11.102.)
        bool below = PatternRows.MessageOnNextLine(path);
        // (The message on the line after: in 内容 itself when the format reads every [tag] of the line with the time, for
        // 内容 is empty there and the lines under it go on it; `rest 本文` only when tags would be left in 内容, to keep
        // the lines apart from them. A table of several logs then reads 内容 of each, without `本文 ?? 内容`. DESIGN.md
        // §11.110.)
        bool apart = below && (format == null || TagsLeft(path, PatternRows.FromFormat(format)));
        if (apart) sb.AppendLine("  rest body");
        // (As the line is written, when that reads the lines the pattern does: a pattern is the way out, DESIGN.md §11.104.)
        sb.AppendLine(format != null ? $"  format {Lexer.Literal(format)}" : $"  pattern {Lexer.Literal(pattern!)}");
        if (tags != null) sb.AppendLine($"  // {tags}");
        if (format != null) pattern = PatternRows.FromFormat(format);
        if (ReadAs(path, null, pattern, format == null ? null : PatternRows.Stamps(format)) is { } kinds) sb.AppendLine($"  // read so, its columns are: {kinds}{(apart ? ", body: text (the lines under each)" : "")}");
        if (apart) sb.AppendLine("  // the message of most lines is on the line after them (the line with the time holds only [tags]): `rest body` keeps those lines in a column of their own, and `lines` would leave them out");
        else if (below) sb.AppendLine("  // the message of most lines is on the line after them: it is message, for the format reads every [tag] of the line with the time (do not add `lines`, which would leave it out)");
        // (No level at a place of its own, and the lines say it inside what they say, `!ERROR!`, `!WARNING!`: the line
        // that makes 重さ of them, as of the lines of a section. The overview counted by none, and its commonest rows
        // were the noise around the errors. Soro-Lab r83, DESIGN.md §11.337.)
        if (LevelLines([path], format ?? pattern!) is { } marked)
            foreach (var line in marked) sb.AppendLine(line);
        // (A time of a day, and a day in the name of the file: `day fileDate()` under the table, as the guide writes it,
        // given as a line to copy. It was a remark that said another way, `col 日時 = datetime(fileDate(), 時刻)`.)
        if (!pattern.Contains(@"\d{4}") && format != null && format.Contains(":time}") && Workbook.DayOf(path) != null)
        {
            sb.AppendLine("  day fileDate()");
            sb.AppendLine("  // the lines have no day: `day fileDate()` gives each time the day the name of the file (or its folder) says, a time an hour or more earlier than the line before being of the next day");
        }
        else if (!pattern.Contains(@"\d{4}") && format?.Contains(":time}") != false) sb.AppendLine("  // the lines have no day: take it from the name of the file or its folder, col moment = datetime(fileDate(), time) (fileDate(): the day the name of the file or its folder says)");
        LogShapes.Describe(sb, path);
        // (A log written on in turn, `Robot.log` and `Robot1.log`: the first line of the older one is where the file begins,
        // not where what it says began. A session nearly took it so. DESIGN.md §11.109.)
        if (Rotated(path) is { } others)
            sb.AppendLine($"  // the log is written in turn with {others}: the first line of a file is where the file begins, not where what it says began (it may go on from the file before, which is gone)");
        return sb.ToString().TrimEnd();
    }

    // The lines of a draft these make: `level …`, and where most of the marks are followed by a code in hex, `!ERROR!
    // (0x80070005)`, a `find` of it from what every mark ends with, so that it reads the code of every level. (Written by
    // hand after each draft, and at first with the mark of one level: SR299. Soro-Lab r83 to r103, DESIGN.md §11.395.)
    // (`reads`: the format or the pattern of the draft. A column 重さ it reads itself is no `level` line's, and a `find`
    // is of its column 内容.) And a `find` of each code the lines name themselves, `result hr=0x80070005`.
    static List<string>? LevelLines(IEnumerable<string> paths, string reads)
    {
        var lines = new List<string>();
        var files = paths as IReadOnlyCollection<string> ?? [.. paths];
        string? code = null;
        if (!Regex.IsMatch(reads, @":level\b|level[:}>]") && LevelMarks(files, out code) is { } marks)
            lines.Add($"  level {marks}   // level: the gravest mark a row's lines hold, else Info (check the marks against the log)");
        if (reads.Contains("message", StringComparison.Ordinal))
        {
            if (code != null) lines.Add($"  find message {Lexer.Literal(code)}   // code: the code after the mark, a text; compared with a number in hex, code = 0x80070005");
            foreach (var (name, find) in CodesNamed(files))
                if (!Regex.IsMatch(reads, $@"[{{<]{name}[:}}>]")) lines.Add($"  find message {Lexer.Literal(find)}   // {name}: the code after `{name}=`, empty where a line has none; {name} = 0x80070005");
        }
        return lines.Count > 0 ? lines : null;
    }

    // The codes in hex the lines name, `result hr=0x80070005`, each with the `find` that reads it: of a name that stands
    // before one on twenty lines at least and one in a hundred, and never before a number `:hex` would read as another
    // (`port=443`; one digit, `hr=0`, is the same), the two commonest. What is nearly another each time is an address or a handle, and no code. The `find` begins with
    // the character before the name where that is one everywhere: `hr=` alone is in `thr=0x…` too. Soro-Lab r106,
    // DESIGN.md §11.398.
    static List<(string Name, string Find)> CodesNamed(IEnumerable<string> paths)
    {
        var seen = new Dictionary<string, (int Lines, bool Otherwise, HashSet<string> Before, HashSet<string> Codes)>(StringComparer.Ordinal);
        int lines = 0;
        try
        {
            foreach (var line in paths.SelectMany(PatternRows.AllLines).Take(SampleLines * 10))
            {
                lines++;
                if (!line.Contains('=')) continue;
                foreach (var m in NumberNamed().Matches(line).DistinctBy(m => m.Groups[1].Value))
                {
                    string name = m.Groups[1].Value;
                    var was = seen.TryGetValue(name, out var kept) ? kept : (0, false, [], []);
                    was.Before.Add(m.Index == 0 ? "" : line[(m.Index - 1)..m.Index]);
                    if (m.Groups[2].Success) was.Codes.Add(m.Groups[2].Value);
                    // (`hr=0` among them, one digit, is the number it is in hex too: read, and not counted as a code.)
                    seen[name] = (was.Lines + (m.Groups[2].Success ? 1 : 0), was.Otherwise || !m.Groups[2].Success && !m.Groups[3].Success, was.Before, was.Codes);
                }
            }
        }
        catch (IOException) { return []; }
        return [.. seen.Where(s => s.Value is { Lines: >= 20, Otherwise: false } v && v.Lines * 100 >= lines && v.Codes.Count * 2 <= v.Lines && !ExprParser.Words.Contains(s.Key))
            .Where(s => s.Value.Before.Count == 1 || !seen.Keys.Any(k => k != s.Key && k.EndsWith(s.Key, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(s => s.Value.Lines).ThenBy(s => s.Key, StringComparer.Ordinal).Take(2)
            .Select(s => (s.Key, $"{(s.Value.Before is { Count: 1 } one && one.First() is " " or "(" or "[" or "," ? one.First() : "")}{s.Key}={{{s.Key}:hex}}"))];
    }

    // A name, `=`, and a number: a code in hex (the second group), one digit (the third), or another.
    [GeneratedRegex(@"(?<![\p{L}\p{Nd}_.])([A-Za-z][A-Za-z0-9_]{0,29})=(?:(0[xX][0-9A-Fa-f]{1,16})(?![0-9A-Za-z_])|([0-9])(?![0-9A-Za-z_]|[.,:][0-9])|(?=[0-9A-Fa-f]))")]
    private static partial Regex NumberNamed();

    static bool OfLevel(string line) => line.TrimStart() is var said && (said.StartsWith("level \"", StringComparison.Ordinal) || said.StartsWith("find message ", StringComparison.Ordinal));

    // How grave a line is, said inside it by a level word in capitals between marks (`!ERROR!`, `*WARN*`, `[ERROR]`,
    // `<FATAL>`), as `level`'s patterns: the gravest first. Each on two lines at least. Null: none such.
    // (`code`: the `find` of the code in hex most of them are followed by; null where they are not.)
    static string? LevelMarks(IEnumerable<string> paths, out string? code)
    {
        code = null;
        int found = 0;
        var coded = new Dictionary<string, int>();   // what stands from the end of the mark to the code, `! (`
        var seen = new Dictionary<string, (string Level, int Lines)>();
        var marked = new Regex(@"(?<![\p{L}\p{Nd}])(?:!(FATAL|CRITICAL|ERROR|WARNING|WARN)!|\*(FATAL|CRITICAL|ERROR|WARNING|WARN)\*|#(FATAL|CRITICAL|ERROR|WARNING|WARN)#|\[(FATAL|CRITICAL|ERROR|WARNING|WARN)\]|<(FATAL|CRITICAL|ERROR|WARNING|WARN)>)", RegexOptions.CultureInvariant);
        try
        {
            // (At most so many lines of them all: a folder of logs of gigabytes is not read whole for it.)
            foreach (var line in paths.SelectMany(PatternRows.AllLines).Take(SampleLines * 10))
                foreach (var m in marked.Matches(line).DistinctBy(m => m.Value))
                {
                    string said = m.Value;
                    string level = Workbook.Level(said[1..^1]);
                    if (level is not ("Fatal" or "Error" or "Warn")) continue;
                    found++;
                    if (CodeAfter().Match(line, m.Index + m.Length) is { Success: true } open && said[^1] + open.Value.Replace('\t', ' ') is var to)
                        coded[to] = coded.GetValueOrDefault(to) + 1;
                    seen[said] = (level, seen.TryGetValue(said, out var was) ? was.Lines + 1 : 1);
                }
        }
        catch (IOException) { return null; }
        // (A mark of the same kind as one seen twice, once: a file of one `!ERROR!` among its `!WARNING!`s, whose error
        // would be Info by a `level` of the warnings alone.)
        var kinds = seen.Where(s => s.Value.Lines >= 2).Select(s => s.Key[0]).ToHashSet();
        var kept = seen.Where(s => kinds.Contains(s.Key[0])).ToList();
        if (kept.Count == 0) return null;
        int Rank(string l) => l switch { "Fatal" => 0, "Error" => 1, _ => 2 };
        // (Of most of the marks, and of one way of writing them.)
        if (coded.Count == 1 && coded.First() is { Key: var before, Value: >= 2 and var with } && with * 2 >= found) code = before + "{code:hex})";
        return string.Join(", ", kept.OrderBy(s => Rank(s.Value.Level)).ThenByDescending(s => s.Value.Lines)
            .Select(s => $"{Lexer.Literal(Regex.Escape(s.Key))} {s.Value.Level}"));
    }

    // What follows a mark up to a code in hex in brackets: the ` (` of `!ERROR! (0x80070005)`.
    [GeneratedRegex(@"\G[ \t]?\((?=0[xX][0-9A-Fa-f]+\))")]
    private static partial Regex CodeAfter();

    // A name for a folder, of the folder's own: its letters and digits, a letter first (`Activation Manager` is activationManager).
    static string FolderName(string folder)
    {
        var words = Regex.Split(folder, @"[^\p{L}\p{Nd}]+").Where(w => w.Length > 0).ToList();
        string name = string.Concat(words.Select((w, i) => i == 0 ? w.All(ch => !char.IsLower(ch)) ? w.ToLowerInvariant() : char.ToLowerInvariant(w[0]) + w[1..] : char.ToUpperInvariant(w[0]) + w[1..]));
        return name.Length == 0 || !char.IsLetter(name[0]) ? "logs" + name : name;
    }

    // Whether a format leaves tags in brackets in 内容, its last column, on lines with a time (`[UiPath.RobotJS.UserHost]
    // [25.10.20.0]` after a format that reads only the first): then the lines under a row are better apart from them.
    static bool TagsLeft(string path, string pattern)
    {
        var reading = new Regex(pattern, RegexOptions.None, PatternRows.Patience);
        if (PatternRows.Names(pattern) is not [.., var last]) return true;
        try
        {
            foreach (var line in PatternRows.AllLines(path).Take(SampleLines))
                if (reading.Match(line) is { Success: true } m && Regex.IsMatch(m.Groups[last].Value, @"^\s*(?:\[[^\]]*\]\s*)+$")) return true;
        }
        catch (RegexMatchTimeoutException) { return true; }   // (as when it cannot tell: the lines under a row apart)
        return false;
    }

    // The other files a log is written in turn with: `Robot.log`, `Robot0.log`, `Robot1.log`, `Robot.1.log`, of one stem but for
    // a number. Null: none.
    static string? Rotated(string path)
    {
        var stem = Regex.Replace(Path.GetFileNameWithoutExtension(path), @"[._-]?\d+$", "");
        if (stem.Length == 0 || Path.GetDirectoryName(path) is not { } folder) return null;
        var turn = new Regex("^" + Regex.Escape(stem) + @"(?:[._-]?\d+)?" + Regex.Escape(Path.GetExtension(path)) + "$", RegexOptions.IgnoreCase);
        var others = Directory.EnumerateFiles(folder).Select(Path.GetFileName).OfType<string>()
            .Where(n => turn.IsMatch(n) && !n.Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)).Order().Take(4).ToList();
        return others.Count == 0 ? null : string.Join(", ", others);
    }

    // A text that is neither rows of JSON nor lines that begin with a time Soro knows (a log whose first lines are a
    // header, or whose time is written in a way of its own): its first lines and the kinds of its lines, so the pattern
    // can be written from them. (DESIGN.md §11.100: a `.log` was said to hold no rows of JSON, and nothing more.)
    // A log written in sections: lines that begin with a mark of three signs or more (`>>>`), each followed in time by
    // lines that begin with another (`<<<`), and a time on some of them. The start of a table that reads a section as
    // a row: `start`, a `find` for each time, `end`. Null: it is not written so. (Windows' device install log,
    // setupapi: "no time at the start of its lines" was all that was said of it. DESIGN.md §11.154.)
    // How a file is written, when it is not UTF-8: said, so that what was told of it is seen (and a file read wrongly is
    // known for one). DESIGN.md §11.154.
    static string Written(string path)
    {
        try { return PatternRows.EncodingOf(path).Encoding is var e && e is not UTF8Encoding ? $" It is read as {e.WebName} (told from its bytes: no UTF-8)." : ""; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return ""; }
    }

    internal static List<string>? Sections(string path)
    {
        var lines = PatternRows.AllLines(path).Select(l => l.TrimEnd()).Where(l => l.Length > 0).Take(6000).ToList();
        static string Sign(string l) => Regex.Match(l, @"^([^\p{L}\p{Nd}\s\[\]()""'])\1{2,}(?=\s)") is { Success: true } m ? m.Value : "";
        var signed = lines.Select(l => (Line: l, Sign: Sign(l))).Where(x => x.Sign.Length > 0).ToList();
        var signs = signed.GroupBy(x => x.Sign).Where(g => g.Count() >= 4).OrderByDescending(g => g.Count()).Take(4).Select(g => g.Key).ToList();
        if (signs.Count < 2) return null;
        // Which opens: the one the first of them begins with. Which closes: the one that stands straight before the
        // next that opens, most often. (Another sign inside a section, `!!!` on the lines of its errors, is neither.)
        var marked = signed.Where(x => signs.Contains(x.Sign)).ToList();
        string open = marked[0].Sign;
        var before = Enumerable.Range(1, marked.Count - 1).Where(i => marked[i].Sign == open && marked[i - 1].Sign != open).Select(i => marked[i - 1].Sign).ToList();
        if (before.Count < 2) return null;
        string close = before.GroupBy(s => s).OrderByDescending(g => g.Count()).First().Key;
        if (before.Count(s => s == close) * 10 < before.Count * 9) return null;
        var of = marked.Where(x => x.Sign == open || x.Sign == close).ToList();
        // The line a section begins with: the first of its sign after one of the other; the line it ends with: the last
        // of the other before the next that begins.
        var begins = new List<string>();
        var ends = new List<string>();
        for (int i = 0; i < of.Count; i++)
        {
            if (of[i].Sign == open && (i == 0 || of[i - 1].Sign == close)) begins.Add(of[i].Line);
            if (of[i].Sign == close && (i + 1 == of.Count || of[i + 1].Sign == open)) ends.Add(of[i].Line);
        }
        if (begins.Count < 3 || ends.Count < 3 || Math.Abs(begins.Count - ends.Count) > Math.Max(2, begins.Count / 5)) return null;
        static string Said(string text) => PatternRows.Written(text);
        var draft = new List<string>();
        var bracket = Regex.Match(begins[0], @"^(\S+\s+)\[.*\]$");
        bool titled = bracket.Success && begins.Count(b => Regex.IsMatch(b, @"^\S+\s+\[.*\]$")) * 10 >= begins.Count * 9;
        draft.Add(titled ? $"  start \"{Said(bracket.Groups[1].Value)}[{{title}}]\"" : $"  start \"{Said(Regex.Match(begins[0], @"^\S+\s+").Value)}{{title:text}}\"");
        // A time on a line of each sign: what stands before it, and how it is written.
        var stamp = new Regex(@"(\d{4})([-/.])\d{2}\2\d{2}([ T])\d{2}:\d{2}:\d{2}(?:([.,])(\d{1,7}))?");
        foreach (var (sign, name) in new[] { (open, "time"), (close, "ended") })
        {
            if (of.Where(x => x.Sign == sign).Select(x => (x.Line, At: stamp.Match(x.Line))).FirstOrDefault(x => x.At.Success) is not { Line: { } line, At: { } at }) continue;
            string how = at.Groups[2].Value == "-" && at.Groups[4].Value != ":" ? "datetime"
                : $"datetime yyyy{at.Groups[2].Value}MM{at.Groups[2].Value}dd{(at.Groups[3].Value == "T" ? "'T'" : " ")}HH:mm:ss{(at.Groups[4].Success ? at.Groups[4].Value + new string('f', Math.Min(3, at.Groups[5].Length)) : "")}";
            draft.Add($"  find \"{Said(line[..at.Index])}{{{name}:{how}}}\"");
        }
        if (!draft.Any(d => d.Contains("{time:"))) return null;
        // What the lines that end a section have alike at their start; and the word after it, how it ended.
        string alike = ends[0];
        foreach (var e in ends) { int n = 0; while (n < Math.Min(alike.Length, e.Length) && alike[n] == e[n]) n++; alike = alike[..n]; }
        // (Up to its first `: `, when it has one: after it stands how the section ended, a word, which is a column.
        // All of one file may have ended alike, and the lines be the same to their end.)
        int colon = alike.IndexOf(": ", StringComparison.Ordinal);
        if (colon > close.Length)
        {
            alike = alike[..colon];
            // (And the code some of them write after it in brackets, `FAILURE(0x00000103)`: what a failure is told by.
            // Always: the lines looked at may all have ended well, and the files of a folder, read by one table when
            // they are said alike, were three tables for it, the largest without its codes. DESIGN.md §11.156.)
            if (ends.All(e => e.Length > colon + 2 && char.IsLetter(e[colon + 2]))) draft.Add($"  find \"{Said(alike)}: {{state:word}}({{code}})?\"");
        }
        draft.Add($"  end \"{Said(alike.TrimEnd())}\"");
        // Who wrote: the log the file is one of (a log written in turn is one writer, whatever day its name has).
        draft.Add("  col series = series()");
        // Another mark some lines inside a section begin with (`!!!` on the lines of its errors): how many of them a
        // section has. How it ended is one thing, what went wrong in it another: a section that ends well may have some.
        foreach (var inner in signs.Where(s => s != open && s != close).Take(1))
        {
            draft.Add($"  col marks = matchCount(message, {Lexer.Literal("^" + Regex.Escape(inner))})   // lines inside a section that begin with {inner}: one that ends well may have some");
            // (And the lines that begin with one of that sign alone, `!` beside `!!!`: the lesser of the two.)
            bool lesser = lines.Count(l => l.Length > 2 && l[0] == inner[0] && l[1] is ' ' or '\t') >= 4;
            if (lesser)
                draft.Add($"  col weakMarks = matchCount(message, \"^{Regex.Escape(inner[..1])}\\s\")   // and with {inner[..1]} alone");
            // (And how grave a section is by them, a column 重さ: what `overview` counts by, and `where 重さ >= "Warn"`. The
            // guide said to write the line, and the start did not have it. DESIGN.md §11.165.)
            draft.Add($"  level {Lexer.Literal("^" + Regex.Escape(inner))} Error{(lesser ? $", \"^{Regex.Escape(inner[..1])}\\s\" Warn" : "")}   // level: how grave a section is, by the gravest of its lines (check the marks against the log)");
        }
        draft.Add("  sort time");
        return draft;
    }

    static string AsLines(string path, string name)
    {
        if (Sections(path) is { } sections)
        {
            var written = new StringBuilder();
            written.AppendLine($"{name} is a text written in sections: each begins with a line of one mark and ends with a line of another, with many lines between, and its time is on a line inside it. A table reads a section as a row: `start` the line it begins with, `find` what a line inside it holds (a column each), `end` the line it ends with. The lines of a section are in the column message.{Written(path)}");
            written.AppendLine();
            written.AppendLine("Its first lines:");
            foreach (var line in PatternRows.AllLines(path).Take(14).Select(Workbook.WithoutSecrets)) written.AppendLine("  " + (line.Length > 160 ? line[..160] + "…" : line));
            written.AppendLine();
            written.AppendLine("A start for the book (check it against the lines above, and change the names):");
            written.AppendLine($"table <name> from {Syntax.Lexer.Literal(name)}");
            foreach (var l in sections) written.AppendLine(l);
            written.AppendLine();
            written.AppendLine("More of a section: `find \"TEXT {NAME:TYPE}\"` for what another of its lines holds; `col n = matchCount(message, \"^!!!\")` for how many of its lines are written so, `matchAll` for all of them; `message line has all (\"a\", \"b\")` for a line that holds both; the lines themselves as rows, `table NAME from <name> lines \"^!!!\"` (with the columns of the section each is in; a `format` under it for its own), and what such a line stands under, `col device = above(\"\\{Update Device: ([^}]+)\\}\")`; `col kind = leftOf(title, \" - \")`.");
            return written.ToString().TrimEnd();
        }
        var sb = new StringBuilder();
        string? keyed = KeyValueFormat(path);
        sb.AppendLine(keyed != null
            ? $"{name} is a text whose lines are written KEY=value, their time under the first key that holds one. A table reads each line as it is written (`format`): the keys every line begins with are columns, the rest of the line is message; a line it does not find goes on the row above.{Written(path)}"
            : $"{name} is a text: no rows of JSON, and no time Soro knows at the start of its lines. A table reads each line by a regular expression whose named groups are the columns (`pattern`); a line it does not find goes on the row above.{Written(path)}");
        sb.AppendLine();
        sb.AppendLine("Its first lines:");
        foreach (var line in PatternRows.AllLines(path).Take(12).Select(Workbook.WithoutSecrets)) sb.AppendLine("  " + (line.Length > 160 ? line[..160] + "…" : line));
        sb.AppendLine();
        if (keyed != null)
        {
            sb.AppendLine("A start for the book (the keys of some lines alone are in message, a column of one by a `find`: see the keys below; check it against the lines above):");
            sb.AppendLine($"table <name> from {Syntax.Lexer.Literal(name)}");
            sb.AppendLine($"  format {Lexer.Literal(keyed)}");
            // (In the start itself, which is all a folder's book shows of the file: the keys no first line may show.)
            var some = LogShapes.Of(path).Keyed.Keys.Where(k => !keyed.Contains($"{k.Key}={{", StringComparison.Ordinal)).ToList();
            if (some.Count > 0)
                sb.AppendLine($"  // keys some lines alone hold, each a column by `find message \"KEY={{NAME}}\"`: {string.Join(", ", some.Take(16).Select(k => $"{k.Key} ×{k.Count:#,0}"))}{(some.Count > 16 ? $", … {some.Count - 16} more" : "")}");
            if (ReadAs(path, null, PatternRows.FromFormat(keyed), PatternRows.Stamps(keyed)) is { } kinds) sb.AppendLine($"  // read so, its columns are: {kinds}");
        }
        else
        {
            sb.AppendLine("A start for the book (write the pattern from the lines above):");
            sb.AppendLine($"table <name> from {Syntax.Lexer.Literal(name)}");
            sb.AppendLine("  pattern \"^(?<time>…) (?<message>.*)$\"");
        }
        LogShapes.Describe(sb, path);
        return sb.ToString().TrimEnd();
    }

    // The format of lines written KEY=value, `ts=2027-01-31T10:00:00Z level=info event=job.accepted job=J1 …`: the keys
    // every line begins with, in their order, each a column (the time `time`, a level read as one), and the rest of the
    // line `message`. Null where the lines are not so, where none of those keys holds a time, or where the format
    // would not read each of the lines looked at. (Such a file was "no time Soro knows at the start of its lines", with
    // a pattern to write by hand. Soro-Lab kits/cases, 2026-12-26.)
    static string? KeyValueFormat(string path)
    {
        // (Every line, as the kinds of lines are counted: the first 200 of a log may all be of one kind, `job=` on each,
        // and a format made of them would not find the line of another kind, which then goes on the row above it.)
        var lines = new List<string>();
        var pair = new Regex(@"\G([A-Za-z_][\w.\-]*)=([^\s""]\S*)(?: |$)");
        List<(string Key, string Value)>? alike = null;
        foreach (var line in PatternRows.AllLines(path).Take(200_000).Where(l => l.Trim().Length > 0))
        {
            if (lines.Count < 200) lines.Add(line);
            var here = new List<(string Key, string Value)>();
            for (var m = pair.Match(line); m.Success; m = pair.Match(line, m.Index + m.Length)) here.Add((m.Groups[1].Value, m.Groups[2].Value));
            if (alike == null) alike = here;
            else
            {
                int n = 0;
                while (n < Math.Min(alike.Count, here.Count) && alike[n].Key == here[n].Key) n++;
                alike = alike[..n];
            }
            if (alike.Count == 0) return null;
        }
        if (lines.Count < 3) return null;
        var format = new StringBuilder();
        bool timed = false;
        foreach (var (key, value) in alike!)
        {
            bool time = !timed && Regex.IsMatch(value, @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}");
            string? column = time ? "time:datetime" : Regex.IsMatch(key, "^(?i:level|lvl|severity)$") ? "level:level" : Lexer.IsName(key) && key is not ("time" or "message" or "level") ? key : null;
            if (column == null) break;
            timed |= time;
            format.Append(PatternRows.Written(key)).Append("={").Append(column).Append("} ");
        }
        if (!timed) return null;
        string whole = format + "{message}";
        try
        {
            var rx = new Regex(PatternRows.FromFormat(whole), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            return lines.All(l => rx.IsMatch(l)) ? whole : null;
        }
        catch (Exception e) when (e is SyntaxException or ArgumentException or RegexMatchTimeoutException) { return null; }
    }

    // What each column of a table that reads a file by a pattern is read as (the kinds Soro makes of the groups: a
    // time is a datetime already, a run of digits a number), with a value of it: so no formula is written to make what
    // is there (DESIGN.md §11.101: `datetime(left(時刻, 27), …)` of a 時刻 read as a datetime failed on every row). Of
    // the rows of the first lines, as a table reads them: a look, not a reading of the whole file.
    internal static string? ReadAs(string path, string? lines, string pattern, string[]? stamps = null)
    {
        var sample = Path.Combine(Path.GetTempPath(), $"soro-sample-{Guid.NewGuid():N}.csv");
        try
        {
            File.WriteAllText(sample, PatternRows.SampleCsv(path, pattern, lines, SampleLines), new UTF8Encoding(false));
            // (Read whole, never in outline: nothing of it stays open, and it is deleted after.)
            var wb = new Workbook($"table t from \"{sample.Replace('\\', '/')}\"\n", Path.GetTempPath(), new BookSources { OutlineOver = long.MaxValue });
            if (wb.FindTable("t") is not { } t || t.RowCount == 0) return null;
            var groups = PatternRows.Names(pattern);
            var said = new List<string>();
            foreach (var c in t.Columns.Where(c => groups.Contains(c.Name)))
            {
                // (A time written its own way, read by its format: a time, as the table will have it.)
                if (stamps?.FirstOrDefault(s => s.StartsWith(c.Name + "\t", StringComparison.Ordinal)) is { } stamp)
                { said.Add($"{c.Name}: {(stamp[(c.Name.Length + 1)..].StartsWith(PatternRows.DayWay, StringComparison.Ordinal) ? "date" : "datetime")} (read by its format)"); continue; }
                var values = Enumerable.Range(0, Math.Min(t.RowCount, 200)).Select(r => wb.GetCell(t, r, c)).Where(v => v is not EmptyValue).ToList();
                var kind = values.GroupBy(KindName).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? "empty";
                var example = values.FirstOrDefault() is { } v && kind is not ("text" or "empty") ? $" ({wb.Format(v)})" : "";
                said.Add($"{c.Name}: {kind}{example}");
            }
            return said.Count == 0 ? null : string.Join(", ", said);
        }
        catch (Exception) { return null; }
        finally { try { File.Delete(sample); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    // The lines a look at a text's columns reads (LogShapes reads more, for the kinds of its lines).
    const int SampleLines = 20_000;

    internal static string KindName(Value v) => v switch
    {
        NumberValue => "number",
        DateTimeValue => "datetime",
        DateValue => "date",
        SpanValue => "timespan",
        MonthValue => "yearMonth",
        BoolValue => "bool",
        ErrorValue => "error",
        _ => "text",
    };

    // The rows looked at: at most so many. The whole file is counted, not read (a log of millions of rows is looked at in a
    // moment, and nothing of it held but these).
    const int SampleRows = 20_000;

    // The first rows of a CSV file, read as the grid and a book read it (its encoding and its sign between fields found;
    // blank lines left out), and how many rows it has in all. (Read whole as UTF-8 and split at commas, a file of
    // Shift_JIS came out garbled and one of tabs as one column, and a large one was held all in memory.)
    // Starts: the line of that file (from 0) each of the rows starts on (a cell of several lines takes lines, and a blank
    // line is no row: counted as `line + 2` of the row, a line said was not the one the book names).
    static (List<string[]> Rows, List<int> Starts, int Total) Sample(string path)
    {
        var file = CsvFile.Open(path);
        var rows = new List<string[]>();
        var starts = new List<int>();
        int total = 0, line = 0;
        if (file.RecordCount > 0)
            foreach (var record in CsvTree.Parse(file.Text(0, Math.Min(file.RecordCount, SampleRows + 1)), file.Delimiter).From(0))
            {
                if (!record.IsBlank) { rows.Add([.. Enumerable.Range(0, record.FieldCount).Select(record.Field)]); starts.Add(line); }
                line += record.Newlines;
            }
        // (The rows after the header in all: blank records are few, and counted only among those read.)
        total = Math.Max(file.RecordCount - 1 - (Math.Min(file.RecordCount, SampleRows + 1) - rows.Count), 0);
        return (rows, starts, total);
    }

    /// <summary>The most files of a pattern that are each looked at, to tell whether they are read alike: the largest.</summary>
    public const int MostCompared = 40;

    // The start a file's description gives for the book, without its remarks: what a table that reads the file says under
    // its first line. Two files with the same are read by one table.
    static string StartOf(string described, string name)
    {
        var lines = described.Replace("\r\n", "\n").Split('\n');
        int at = Array.FindIndex(lines, l => l == $"table <name> from {Syntax.Lexer.Literal(name)}");
        return at < 0 ? described : string.Join("\n", lines.Skip(at + 1).TakeWhile(l => l.Trim().Length > 0).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }

    // What stands above the marked lines of sections (`!!!`), in their sections: the labels of the lines there (`INF path:`
    // of `     ndv: INF path: C:\…`, after the two to four letters of who wrote it), by how many of the marked lines each
    // stands over, the four of the most, with what one of them says. Of the three largest files, 400,000 lines at most.
    static List<(string Label, int Over, int Of, string Example)> LabelsAbove(List<FileInfo> files, string mark, string begins)
    {
        var over = new Dictionary<string, (int Over, string Example, HashSet<string> Said)>();
        int of = 0, read = 0;
        try
        {
            var marked = new Regex(mark, RegexOptions.None, PatternRows.Patience);
            var labelled = new Regex(@"^\s*(?:\w{2,4}:\s+)?(\p{Lu}[\p{L} ]{2,30}):\s+(\S.*)$");
            foreach (var file in files)
            {
                var seen = new Dictionary<string, string>();
                foreach (var line in PatternRows.AllLines(file.FullName))
                {
                    if (++read > 400_000) break;
                    if (begins.Length > 0 && line.StartsWith(begins, StringComparison.Ordinal)) { seen.Clear(); continue; }
                    if (marked.IsMatch(line))
                    {
                        of++;
                        foreach (var (label, example) in seen)
                        {
                            var known = over.GetValueOrDefault(label);
                            var said = known.Said ?? [];
                            if (said.Count < 50) said.Add(example);
                            over[label] = (known.Over + 1, example, said);
                        }
                    }
                    else if (labelled.Match(line) is { Success: true } m) seen[m.Groups[1].Value.TrimEnd()] = m.Groups[2].Value.TrimEnd();
                }
                if (read > 400_000) break;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or RegexMatchTimeoutException) { }
        // (Not a label that says the same over every line, `Flags: 0x00000000`: it tells no line from another.)
        return [.. over.Where(o => o.Value.Said.Count > 1 || o.Value.Over < 3).OrderByDescending(o => o.Value.Over).ThenBy(o => o.Key, StringComparer.Ordinal).Take(4)
            .Select(o => (Regex.Escape(o.Key).Replace("\\ ", " "), o.Value.Over, of, o.Value.Example.Length > 40 ? o.Value.Example[..40] + "…" : o.Value.Example))];
    }

    // That, without the tags only some lines write (`[{タグ4}]?`): a format with them reads a file whose lines write none.
    // How the cells of a column write their times, or their days, when every one is written one way that Soro does not
    // read by itself (`12/17/2026 9:05:00 AM`, `17.12.2026`): the type that reads them, the way (as text() and
    // datetime() take it), and, where the month and the day could each stand first and no cell tells, the other way.
    // Null: not so written.
    static readonly string[] TimeWays = ["M/d/yyyy h:mm:ss tt", "M/d/yyyy h:mm tt", "d/M/yyyy h:mm:ss tt", "d/M/yyyy h:mm tt", "M/d/yyyy H:mm:ss", "M/d/yyyy H:mm", "d/M/yyyy H:mm:ss", "d/M/yyyy H:mm",
        "d.M.yyyy H:mm:ss", "d.M.yyyy H:mm", "d-MMM-yyyy H:mm:ss", "d MMM yyyy H:mm:ss", "yyyyMMdd HHmmss", "yyyyMMdd'T'HHmmss"];
    static readonly string[] DayWays = ["M/d/yyyy", "d/M/yyyy", "d.M.yyyy", "d-MMM-yyyy", "d MMM yyyy"];

    static (string Kind, string How, string? Other)? WrittenWay(List<string> cells)
    {
        static bool Time(string cell, string how) => !ReferenceEquals(PatternRows.Stamped(cell, how, default), cell);
        static bool Day(string cell, string how) => DateOnly.TryParseExact(cell.AsSpan().Trim(), how, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out _);
        foreach (var (kind, ways, reads) in new (string, string[], Func<string, string, bool>)[] { ("datetime", TimeWays, Time), ("date", DayWays, Day) })
            foreach (var how in ways)
            {
                if (!cells.All(cell => reads(cell, how))) continue;
                string? other = how.StartsWith("M/d/", StringComparison.Ordinal) && "d/M/" + how[4..] is var turned && cells.All(cell => reads(cell, turned)) ? turned : null;
                return (kind, how, other);
            }
        return null;
    }

    // The column a line of a start types (`  col 時刻 : datetime`), or null.
    static string? ColumnTyped(string line) => Regex.Match(line, @"^\s*col (\S+)") is { Success: true } m ? m.Groups[1].Value : null;

    static string Alike(string start) => Regex.Replace(start, @"\s*\[\{[^{}]*\}\]\?", "");

    // What of a start tells the kind of its file: not its comments, nor the marks of how grave a line is. Logs of
    // sections are alike when they begin and end alike: what else is said of each, a code some write, a mark some lines
    // begin with, is of the lines looked at, and the fullest of them is said of all. (Of a folder, and of a pattern:
    // the nine logs of C:\Windows\INF, one kind to their folder, were "3 kinds, each a table of its own" to the pattern
    // that finds them, by the `!!!` and the `!` their first lines held or not; and the folder, which asks of those of
    // one name by their pattern, took the start of the first of the three, without the lines that count the `!`. A
    // column of them was then written by a guess that found none. Soro-Lab r144, DESIGN.md §11.531.)
    static string Bare(string start) => Alike(string.Join("\n", start.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal) && !OfLevel(l))
        .Where(l => !Regex.IsMatch(start, "^\\s*start \"", RegexOptions.Multiline) || Regex.IsMatch(l, "^\\s*(?:start|end) \""))));

    // `…/Logs/*_Execution.log`: the files a pattern finds, as a table's `from` finds them, looked at together: whether
    // one table reads them all, and by what (the start of the largest, with the pattern in its place); or which are read
    // otherwise. (Eleven files of a day each were asked one by one, and a pattern was answered "No file". DESIGN.md §11.126.)
    // A zip, or a folder in one: as a folder; a file in one, or a .gz: as the file. Said of the unpacked copy, and then
    // with the names the archive gives (`case.zip/logs/Robot.log`, `app.1.log.gz`), so that the book it starts reads the
    // archive. DESIGN.md §11.224.
    static string Unpacked(string path, FileInfo archive, string[] inside, bool byCommand = false) => Unpacked(path, archive, inside, byCommand, out _);

    // `draft`: of a zip or a folder in one, the book to start from, reading the archive (null: none, or one file).
    static string Unpacked(string path, FileInfo archive, string[] inside, bool byCommand, out string? draft)
    {
        draft = null;
        try
        {
            if (Sheets.Is(archive.Name)) return OfWorkbook(archive, inside);
            if (Databases.Is(archive)) return OfDatabase(archive, inside);
            if (Evtx.Is(archive.Name) && inside.Length == 0) return OfEventLog(archive);
            if (Packed.IsGz(archive.Name))
            {
                var held = Packed.Gz(archive);
                return Said(Describe(held.FullName), held.FullName, archive.FullName).Replace(held.Name, archive.Name);
            }
            // (A log of Windows events in a zip: as one beside it, read from the zip.)
            if (inside.Length > 0 && Evtx.Is(inside[^1]) && Packed.Files(archive, inside) is [_])
            {
                var copy = new FileInfo(Path.Combine([Packed.Unpacked(archive), .. inside]));
                return OfEventLog(copy).Replace($" from {Syntax.Lexer.Literal(copy.Name)}", $" from \"{string.Join('/', [archive.Name, .. inside])}\"");
            }
            // (Its start reads it from the zip: `from "case.zip/logs/app.log"`, a book beside the zip.)
            if (inside.Length > 0 && Packed.Files(archive, inside) is [var one])
                return Regex.Replace(Said(Describe(one.FullName), one.FullName, Packed.Shown(one.FullName)),
                    $@"(?<= from ){Regex.Escape(Syntax.Lexer.Literal(one.Name))}(?=\r?$)", $"\"{string.Join('/', [archive.Name, .. inside])}\"", RegexOptions.Multiline);
            using (var zip = System.IO.Compression.ZipFile.OpenRead(archive.FullName))
                if (zip.Entries.Count > MostFolderFiles) return $"{path} holds more than {MostFolderFiles:#,0} files: ask of one of its folders, or of a pattern of files ({path.TrimEnd('/', '\\').Replace('\\', '/')}/**/*.log).";
            var files = Packed.Files(archive, [.. inside, "**"]);
            if (files.Length == 0) return inside.Length == 0 ? $"{path} holds no file." : $"No file at {path}.";
            var folder = Path.Combine([Packed.Unpacked(archive), .. inside]);
            string shown = Path.Combine([archive.FullName, .. inside]);
            string said = Said(Folder(folder, inside.Length > 0 ? inside[^1] : Path.GetFileNameWithoutExtension(archive.Name), byCommand, out var made), folder, shown);
            if (made != null) draft = Said(made, folder, shown);
            return said;
        }
        catch (InvalidDataException e) { return e.Message; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"Cannot read {path}: {e.Message}"; }

        static string Said(string text, string copy, string shown) =>
            text.Replace(copy, shown).Replace(copy.Replace('\\', '/'), shown.Replace('\\', '/'));
    }

    // A log of Windows events (DESIGN.md §11.324): when, how many of each level, and its commonest kinds of event (a
    // provider and an id) each with the columns its events fill, of the hundreds the log's table has; then a start. Said
    // as a CSV is, it was 383 columns one after another, and a start that typed twenty of them.
    static string OfEventLog(FileInfo evtx)
    {
        Evtx.Table(evtx);
        List<Dictionary<string, string>> events;
        int skipped;
        using (var file = new FileStream(evtx.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
            (events, skipped) = Evtx.Read(file, evtx.Name);
        var sb = new StringBuilder();
        var times = events.Select(e => e.GetValueOrDefault("TimeCreated")).OfType<string>().Order(StringComparer.Ordinal).ToList();
        sb.Append($"{evtx.Name}: a log of Windows events, {events.Count:#,0} events");
        if (times.Count > 0) sb.Append($", from {times[0]} to {times[^1]}");
        sb.AppendLine(skipped > 0 ? $". {skipped:#,0} records could not be read (a log copied while it was written ends so): left out." : ".");
        sb.AppendLine("Read as a table of its events, a row each, in the order of their numbers (a row's place: " + $"{evtx.Name}:{events.LastOrDefault()?.GetValueOrDefault("RecordId") ?? "1"}" + "). Its columns: those Get-WinEvent names (TimeCreated, Id, Level, ProviderName, LogName, MachineName, RecordId, ProcessId, ThreadId, UserId, Task, Opcode, Keywords, …), then what each event holds, by its name (EventData's `<Data Name=\"…\">`; one without a name Data1, Data2, …). The message Event Viewer shows is not: it is put together of the programs installed where it is read, and the values it is made of are the columns.");
        if (events.Count == 0) { sb.AppendLine().AppendLine("A start for the book:").AppendLine($"table <name> from {Syntax.Lexer.Literal(evtx.Name)}"); return sb.ToString().TrimEnd(); }
        sb.AppendLine();
        sb.AppendLine("Levels: " + string.Join(", ", events.GroupBy(e => e.GetValueOrDefault("Level") ?? "(none)").OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count():#,0}")));
        string[] system = ["TimeCreated", "Id", "Level", "ProviderName", "LogName", "MachineName", "RecordId", "ProcessId", "ThreadId", "UserId", "Task", "Opcode", "Keywords", "Version", "Qualifiers", "ActivityId", "RelatedActivityId"];
        var kinds = events.GroupBy(e => (Provider: e.GetValueOrDefault("ProviderName") ?? "", Id: e.GetValueOrDefault("Id") ?? "")).OrderByDescending(g => g.Count()).ToList();
        const int most = 25;
        sb.AppendLine();
        sb.AppendLine($"{kinds.Count:#,0} kinds of event (ProviderName, Id), the commonest first, with their levels and the columns of what they hold (`where ProviderName = \"…\" and Id = …`):");
        foreach (var kind in kinds.Take(most))
        {
            var levels = string.Join("/", kind.GroupBy(e => e.GetValueOrDefault("Level") ?? "").Select(g => g.Key).Where(l => l.Length > 0));
            var own = kind.SelectMany(e => e.Keys).Where(k => !system.Contains(k, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            string columns = own.Count == 0 ? "nothing more" : string.Join(", ", own.Take(8)) + (own.Count > 8 ? $", … ({own.Count} columns)" : "");
            sb.AppendLine($"  {kind.Key.Provider} {kind.Key.Id} ×{kind.Count():#,0} ({levels}): {columns}");
        }
        if (kinds.Count > most) sb.AppendLine($"  … {kinds.Count - most:#,0} more kinds, {kinds.Skip(most).Sum(k => k.Count()):#,0} events");
        sb.AppendLine();
        sb.AppendLine("A start for the book (`Level` as every log's level is written: Critical is Fatal, Warning Warn, Information Info, Verbose Trace; `where Level >= \"Warn\"`):");
        sb.AppendLine($"table <name> from {Syntax.Lexer.Literal(evtx.Name)}");
        sb.AppendLine("  col TimeCreated : datetime");
        // (In UTC, as the log keeps them, and nothing said of it: the nights a machine slept were read as its afternoons.
        // The clock it was written by is not in the log. DESIGN.md §11.331.)
        sb.AppendLine("  // TimeCreated is in UTC, as the log keeps it: `zone +09:00` under `book` tells it by the clock of the machine that wrote it (`zone local`: of this one)");
        return sb.ToString().TrimEnd();
    }

    // A workbook of Excel: its sheets, each as the table a book reads of it (DESIGN.md §11.228). Of each, what is read: the
    // cells `range` says when a title stands over the table or rows of totals under it (so that the start written reads
    // the table alone), how many formulas no program calculated, and how many cells are errors.
    static string OfWorkbook(FileInfo workbook, string[] inside)
    {
        var sheets = Packed.Files(workbook, inside.Length == 0 ? ["*"] : inside);
        if (sheets.Length == 0) return $"No sheet of {workbook.Name} is named {string.Join('/', inside)}.";
        var sb = new StringBuilder();
        if (inside.Length == 0 || sheets.Length > 1)
        {
            sb.AppendLine($"{workbook.Name}: a workbook of Excel, {sheets.Length} {(sheets.Length == 1 ? "sheet" : "sheets")} ({string.Join(", ", sheets.Select(s => Sheets.Unescape(s.Name)))}). Each is a table of its own: `table <name> from \"{workbook.Name}/SHEET\"`. Read only.");
            sb.AppendLine();
        }
        foreach (var sheet in sheets.Take(MostCompared))
        {
            var name = $"{workbook.Name}/{Sheets.Unescape(sheet.Name)}";
            var laid = Sheets.Laid(sheet.FullName);
            var range = laid?.Suggested;
            var csv = range != null ? Sheets.Csv(sheet.FullName, Sheets.ReadRange(range)!) : sheet.FullName;
            var said = Describe(csv).Replace(csv, name).Replace(csv.Replace('\\', '/'), name).Replace(Path.GetFileName(csv), name);
            // (A cell is said by its row of the sheet, as a book names it: the lines of the CSV made of the sheet were counted, and left out of what was said.)
            said = Regex.Replace(said, @"\bline(s?) (?=\d)", "row$1 ");
            said = Regex.Replace(said, @"^(table <name> from )(.*)$", m => $"{m.Groups[1].Value}\"{name}\"" + (range != null ? $"\n  range {range}" : ""), RegexOptions.Multiline);
            if (range != null && laid != null)
                sb.AppendLine($"! read as `range {range}`: {(laid.TableAt != null ? $"row {laid.Top} names fewer than half of the columns under it (a title over the table)" : "")}{(laid.TableAt != null && laid.TableEnd != null ? ", and " : "")}{(laid.TableEnd != null ? $"the rows under row {Sheets.ReadCell(laid.TableEnd)!.Value.Row} do (a row of totals, a note): they are left out" : "")}. Without `range`, the sheet is read from row {laid.Top}.");
            if (laid is { Uncalculated: > 0 }) sb.AppendLine($"! {(laid.Uncalculated == 1 ? "1 formula holds" : $"{laid.Uncalculated} formulas hold")} no value: no program calculated it since it was written (open the workbook in Excel and save it). It is read as its formula, `=SUM(B2:B9)`, which is no number.");
            if (laid is { Errors: > 0 }) sb.AppendLine($"! {(laid.Errors == 1 ? "1 cell is an error" : $"{laid.Errors} cells are errors")} of Excel (#DIV/0!, #N/A, …): read as written, no number.");
            sb.AppendLine(said.TrimEnd());
            sb.AppendLine();
        }
        if (sheets.Length > MostCompared) sb.AppendLine($"The other {sheets.Length - MostCompared} sheets were not looked at: name one, {workbook.Name}/SHEET.");
        return sb.ToString().TrimEnd();
    }

    // A database (SQLite, LiteDB 5): its tables and how many rows each has, and each as the table a book reads of it
    // (DESIGN.md §11.317). Of many tables, the first ones; the others by their names and rows.
    static string OfDatabase(FileInfo database, string[] inside)
    {
        var kind = Workbook.Database(database);
        bool lite = kind != "SQLite";
        string table = lite ? "collection" : "table", tables = lite ? "collections" : "tables";
        var all = Databases.Tables(database);
        var tablesNamed = Packed.Files(database, inside.Length == 0 ? ["*"] : inside).Take(MostCompared).ToArray();
        if (tablesNamed.Length == 0) return all.Length == 0 ? $"{database.Name} holds no {table}." : $"No {table} of {database.Name} is named {string.Join('/', inside)}.";
        var sb = new StringBuilder();
        if (inside.Length == 0 || tablesNamed.Length > 1)
        {
            sb.AppendLine($"{database.Name}: a database of {kind}, {all.Length} {(all.Length == 1 ? table : tables)} ({string.Join(", ", all.Take(MostCompared).Select(t => $"{t.Name} {t.Rows:#,0} {(t.Rows == 1 ? "row" : "rows")}"))}{(all.Length > MostCompared ? ", …" : "")}). Each is a table of its own: `table <name> from \"{database.Name}/{table.ToUpperInvariant()}\"`. Read only: a copy is read, the database is not opened.");
            sb.AppendLine(lite ? "A row's place is its count in the order of `_id` (`LogMessage:3`)." : "A row's place is its rowid (`urls:1234`), which stays as other rows are deleted; of a view, or a table without one, its count from 1.");
            sb.AppendLine();
        }
        foreach (var file in tablesNamed)
        {
            var name = $"{database.Name}/{Databases.Unescape(file.Name)}";
            // (A collection of no document is no file of no line of names: it is empty, and a book reads no row of it.)
            if (lite && file.Length == 0) { sb.AppendLine($"{name}: no rows (the collection is empty), and no columns to tell. A table reads it all the same, of no rows, its columns those it types: `table <name> from \"{name}\"` and `col NAME : text` under it."); sb.AppendLine(); continue; }
            var said = Describe(file.FullName).Replace(file.FullName, name).Replace(file.FullName.Replace('\\', '/'), name).Replace(file.Name, name);
            // (A cell is said by its row's place, as a book names it: the lines of the file made of the table were counted, and left out of what was said.)
            said = Regex.Replace(said, @"\bline(s?) (?=\d)", "row$1 ");
            said = Regex.Replace(said, @"^(table <name> from )(.*)$", m => $"{m.Groups[1].Value}\"{name}\"", RegexOptions.Multiline);
            sb.AppendLine(said.TrimEnd());
            sb.AppendLine();
        }
        if (inside.Length == 0 && all.Length > tablesNamed.Length) sb.AppendLine($"The other {all.Length - tablesNamed.Length} {tables} were not looked at: name one, {database.Name}/{table.ToUpperInvariant()}.");
        return sb.ToString().TrimEnd();
    }

    static string? Several(string path)
    {
        if (path.IndexOfAny(['*', '?']) < 0) return null;
        FileInfo[] files;
        try { files = [.. Workbook.GlobFiles(Path.GetFullPath(path)).OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return $"Cannot list {path}: {e.Message}"; }
        if (files.Length == 0) return $"No file matches {path}.{TwoPaths(path)}";
        if (files.Length == 1) return Describe(files[0].FullName);
        // (As a table names it: from the first part of the path that is a pattern.)
        var parts = path.Replace('\\', '/').Split('/');
        string pattern = string.Join("/", parts.Skip(Math.Max(0, Array.FindIndex(parts, p => p.IndexOfAny(['*', '?']) >= 0))));
        string folder = string.Join("/", parts.Take(parts.Length - pattern.Split('/').Length));
        var compared = files.OrderByDescending(f => f.Length).Take(MostCompared).ToList();
        // (Files of rows of JSON whose starts differ only by the columns typed are read alike: a table reads them with the
        // keys of them all. Eight logs of Claude Code were said to be two kinds, by a column of numbers six of them had.
        // DESIGN.md §11.238.)
        static bool OnlyColumns(string start) => start.Split('\n').All(l => l.Trim().Length == 0 || l.TrimStart().StartsWith("col ", StringComparison.Ordinal) || l.TrimStart().StartsWith("hide ", StringComparison.Ordinal));
        // (Not by the marks of how grave a line is: a file of one `!ERROR!` line and none of `!WARNING!` was said to be
        // of another kind than the rest, which a folder asked of said were one. The marks are of all the files of a kind,
        // as of a folder. Soro-Lab r88, DESIGN.md §11.343.)
        string KindOfFile((FileInfo File, string Said) d) => StartOf(d.Said, d.File.Name) is var start && JsonRows.Is(d.File.Name) && start != d.Said && OnlyColumns(start) ? "\0rows of JSON" : Bare(start);
        var kinds = compared.Select(f => (File: f, Said: Describe(f.FullName))).GroupBy(KindOfFile)
            .OrderByDescending(g => g.Count()).ThenByDescending(g => g.Max(d => d.File.Length)).ToList();
        // (Of a kind, the file whose start says the most: the tags some of its lines write, which the others' lines do not.)
        (FileInfo File, string Said) Fullest(IEnumerable<(FileInfo File, string Said)> kind) =>
            kind.OrderByDescending(d => StartOf(d.Said, d.File.Name).Length).ThenByDescending(d => d.File.Length).First();
        string Names(IEnumerable<FileInfo> of, int most = 6)
        {
            var names = of.Select(f => Path.GetRelativePath(folder.Length > 0 ? folder : ".", Packed.Shown(f.FullName)).Replace('\\', '/')).ToList();
            return string.Join(", ", names.Take(most)) + (names.Count > most ? $", … ({names.Count - most:#,0} more)" : "");
        }
        var sb = new StringBuilder();
        sb.AppendLine($"{pattern}: {files.Length:#,0} files{(folder.Length > 0 ? $" in {folder}" : "")}, {files.Sum(f => f.Length) / 1048576.0:#,0.##} MB in all ({Names(files)}).");
        if (compared.Count < files.Length) sb.AppendLine($"The {compared.Count} largest were looked at, each as a file asked alone is.");
        if (kinds.Count == 1)
        {
            var (largest, said) = Fullest(kinds[0]);
            sb.AppendLine($"They are read alike: one table reads them all, `table <name> from \"{pattern}\"`. What follows is of {largest.Name}, with the pattern in its place.");
            sb.AppendLine();
            // (Of rows of JSON, the columns the others type too, each once.)
            var typed = StartOf(said, largest.Name).Split('\n').Select(ColumnTyped).Where(n => n != null).ToHashSet();
            var more = kinds[0].Key == "\0rows of JSON"
                ? kinds[0].SelectMany(d => StartOf(d.Said, d.File.Name).Split('\n')).Where(l => ColumnTyped(l) is { } n && typed.Add(n)).ToList()
                : [];
            sb.Append(WithFileName(WithLevel(said, files.Select(f => f.FullName)), files.Select(f => f.Name)).Replace($"table <name> from {Syntax.Lexer.Literal(largest.Name)}", $"table <name> from \"{pattern}\"" + string.Concat(more.Select(l => "\n" + l))));
            return sb.ToString().TrimEnd();
        }
        sb.AppendLine($"They are not read alike: {kinds.Count} kinds, each a table of its own (or one table of them as sources: table <name> from A, B). One file of each kind follows{(kinds.Count > 3 ? ", of the three kinds with the most files" : "")}.");
        foreach (var kind in kinds) sb.AppendLine($"  {kind.Count():#,0} {(kind.Count() == 1 ? "file" : "files")}: {Names(kind.Select(d => d.File).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase), 4)}");
        foreach (var kind in kinds.Take(3))
        {
            var (largest, said) = Fullest(kind);
            sb.AppendLine();
            sb.AppendLine($"―― {largest.Name}{(kind.Count() > 1 ? $", and {kind.Count() - 1:#,0} read as it is" : "")} ――");
            sb.AppendLine(WithLevel(said, kind.Select(d => d.File.FullName)));
        }
        return sb.ToString().TrimEnd();
    }

    // The `filename` of files whose names are all written one way, `Install_2026-10-09_143624_24036-40064.log`: what is
    // the same in all of them as it is written, a day and a time, a day, a word and a number that differ as columns.
    // Two sessions in a row wrote it by hand from the guide, and one threw the time of the name away (`{_}`) not knowing
    // it reads as a day and a time. Null: fewer than two names, or not written alike. Soro-Lab r88, DESIGN.md §11.343.
    internal static string? FileNameShape(IReadOnlyList<string> names)
    {
        if (names.Count < 2) return null;
        string ext = Path.GetExtension(names[0]);
        if (names.Any(n => !Path.GetExtension(n).Equals(ext, StringComparison.OrdinalIgnoreCase))) return null;
        var token = new Regex(@"(?<dt>\d{4}-\d{2}-\d{2}(?<s>[_T ])\d{6})|(?<d>\d{4}-\d{2}-\d{2})|(?<n>\d+)|(?<w>\p{L}+)|(?<o>.)");
        var split = names.Select(n => token.Matches(Path.GetFileNameWithoutExtension(n)).Select(m =>
            m.Groups["dt"].Success ? ("dt", m.Value, m.Groups["s"].Value) : m.Groups["d"].Success ? ("d", m.Value, "") : m.Groups["n"].Success ? ("n", m.Value, "")
            : m.Groups["w"].Success ? ("w", m.Value, "") : ("o", m.Value, "")).ToList()).ToList();
        var first = split[0];
        if (split.Any(s => s.Count != first.Count || s.Zip(first).Any(p => p.First.Item1 != p.Second.Item1 || p.First.Item1 == "o" && p.First.Item2 != p.Second.Item2 || p.First.Item1 == "dt" && p.First.Item3 != p.Second.Item3)))
            return null;
        var sb = new StringBuilder();
        int words = 0, numbers = 0, said = 0;
        bool day = false;
        for (int i = 0; i < first.Count; i++)
        {
            var (kind, text, sep) = first[i];
            bool same = split.All(s => s[i].Item2 == text);
            if (kind == "o") sb.Append(text is "{" or "}" ? text + text : text);
            // (Not 開始: a pair of the table names its two ends 開始 and 終了, in the handbook and in a draft, and the row of
            // a pair shows the pair's own under that name, the file's time unseen behind it. Soro-Lab r126, DESIGN.md §11.429.)
            else if (kind == "dt" && !day) { sb.Append($"{{fileTime:datetime yyyy-MM-dd{sep}HHmmss}}"); day = true; said++; }
            else if (kind == "d" && !day) { sb.Append("{day:date}"); day = true; said++; }
            else if (same) sb.Append(text);
            else if (kind == "w") { sb.Append(++words == 1 ? "{kind}" : $"{{kind{words}}}"); said++; }
            else if (kind == "n") { sb.Append(++numbers == 1 ? "{num:int}" : $"{{num{numbers}:int}}"); said++; }
            else sb.Append("{_}");
        }
        // (Only a name that says when or a number: of words alone, `System.evtx`, `overlay_ui.txt`, it says no more than
        // `stem()` does.)
        return said == 0 || !day && numbers == 0 ? null : sb + ext;
    }

    // The `filename` line put under the `table` line of a start.
    static string WithFileName(string said, IEnumerable<string> names)
    {
        if (FileNameShape([.. names]) is not { } shape) return said;
        var lines = said.Split('\n').ToList();
        int table = lines.FindIndex(l => l.StartsWith("table ", StringComparison.Ordinal));
        // (A start of a folder's kind is the lines under its `table` line: at its head.)
        if (lines.Any(l => l.StartsWith("  filename ", StringComparison.Ordinal))) return said;
        lines.Insert(table + 1, $"  filename \"{shape}\"   // what the name of each file says: columns of its rows{(shape.Contains(":datetime", StringComparison.Ordinal) ? " (its time is told by the clock the lines are, `zone`, and moved as theirs)" : "")}{(shape.Contains("{num:int}-{num2:int}", StringComparison.Ordinal) ? ". num and num2 stand for names not known here: write what the numbers are (two side by side so are often a process and its thread: pid, tid)" : shape.Contains("{num", StringComparison.Ordinal) ? ". num stands for a name not known here: write what the number is (pid, …)" : " (check the names)")}");
        return string.Join("\n", lines);
    }

    static string NoLevel(string start) => string.Join("\n", start.Split('\n').Where(l => !OfLevel(l)));

    // The `level` line of a start, of the marks of all the files given (as a folder's draft has it): one file looked at
    // holds `!ERROR!` alone, another `!WARNING!` too. Not of sections, nor where the format reads how grave a row is.
    static string WithLevel(string said, IEnumerable<string> paths)
    {
        if (!Regex.IsMatch(said, "^  format ", RegexOptions.Multiline) || Regex.IsMatch(said, "^  start \"", RegexOptions.Multiline)) return said;
        var lines = said.Split('\n').ToList();
        int had = lines.FindIndex(l => l.StartsWith("  level \"", StringComparison.Ordinal));
        if (LevelLines(paths, lines.First(l => l.StartsWith("  format ", StringComparison.Ordinal))) is not { } marked) return said;
        lines.RemoveAll(OfLevel);
        int under = had;
        if (had < 0)
        {
            under = lines.FindIndex(l => l.StartsWith("  format ", StringComparison.Ordinal)) + 1;
            while (under < lines.Count && lines[under].StartsWith("  //", StringComparison.Ordinal)) under++;
        }
        lines.InsertRange(under, marked);
        return string.Join("\n", lines);
    }

    const int MostFolderFiles = 3000;

    // A folder: the files under it by their kinds, and a book to start from that reads them all, a table for each kind,
    // one table of them all by time, and what begins and ends as a pair. Each session asked of each kind of file in
    // turn (eight times, of six kinds) and put the same book together by hand. DESIGN.md §11.147.
    static string Folder(string path, string? named = null) => Folder(path, named, false, out _);

    // (byCommand: said to one at a command line, not to an AI: `soro inspect`, `soro new`, not the tools of the MCP server.
    // The draft is given apart, to be written as a book. Soro-Lab roadmap E4. DESIGN.md §11.233.)
    static string Folder(string path, string? named, bool byCommand, out string? draftOut)
    {
        draftOut = null;
        var root = new DirectoryInfo(Path.GetFullPath(path));
        string Asked(string what) => byCommand ? $"soro inspect \"{Path.Combine(root.FullName, what).Replace('\\', '/')}\"" : $"soro_inspectFile on {what}";
        List<FileInfo> all;
        try { all = [.. root.EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Take(MostFolderFiles + 1)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"Cannot list {path}: {e.Message}"; }
        if (all.Count == 0) return $"{path} holds no file.";
        if (all.Count > MostFolderFiles) return $"{path} holds more than {MostFolderFiles:#,0} files: ask of one of its folders, or of a pattern of files ({path.TrimEnd('/', '\\').Replace('\\', '/')}/**/*.log).";
        // (Each with the size it has, not the one its folder lists: a log its writer holds open was "empty", and the book
        // started here left it out by its name. Workbook.AsItIs.)
        all.RemoveAll(f => !Workbook.AsItIs(f));
        if (all.Count == 0) return $"{path} holds no file.";
        string Rel(FileInfo f) => Path.GetRelativePath(root.FullName, f.FullName).Replace('\\', '/');
        // (By their paths in the folder, not as the file system lists them: the same folder is the same draft on any disk.
        // tmpfs listed them in another order, and the groups came in another. 2026-12-18 code review, C; DESIGN.md §11.310.)
        all.Sort((a, b) => string.CompareOrdinal(Rel(a), Rel(b)));
        // (A folder named by a day or a number, a folder each run: its files are of one kind with those of the others.)
        string Dir(FileInfo f) => string.Join("/", Path.GetDirectoryName(Rel(f))!.Replace('\\', '/').Split('/').Select(part => part.Any(char.IsDigit) ? Shaped(part) : part));
        // What may not be opened is named with why, and the rest is looked at (one file of a folder that only an
        // administrator reads stopped the whole answer: DESIGN.md §11.153).
        var denied = new List<(FileInfo File, string Why)>();
        // (Not one of no length: it is named as empty below, unopened. A pipe or a device in the folder is no file of
        // data and has no length, and opening a pipe waits until something writes into it: the answer never came.)
        foreach (var f in all.Where(f => f.Length > 0))
        {
            try { using var opened = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1); }
            catch (UnauthorizedAccessException) { denied.Add((f, "access denied")); }
            catch (IOException e) { denied.Add((f, e is FileNotFoundException or DirectoryNotFoundException ? "gone" : "in use, or not to be opened")); }
        }
        int filesFound = all.Count;
        long bytesFound = all.Sum(f => f.Length);
        var listed = all.ToList();
        all = [.. all.Except(denied.Select(d => d.File))];
        // A workbook of Excel and a zip are read, each as a folder of its own (§11.228, §11.224), and are no table of this
        // folder's: a workbook beside logs is mostly a report written of them, and its sheets are no kind of the logs.
        // Named with how they are read. (They were "no text", which Soro has read since.) A file packed by gzip is the
        // file it holds, of its kind (`app.log.1.gz` with `app.log`).
        var workbooks = all.Where(f => Sheets.Is(f.Name) && !Sheets.IsOwner(f.Name) && f.Length > 0).ToList();
        var zips = all.Where(f => Packed.IsZip(f.Name) && f.Length > 0).ToList();
        // (And a database, as a folder of its tables: they were "not read", which Soro has read since. §11.317.)
        var databases = all.Where(f => Workbook.Database(f) is "SQLite" or "LiteDB").ToList();
        all = [.. all.Except(workbooks).Except(zips).Except(databases)];
        static string Inner(FileInfo f) => Packed.IsGz(f.Name) ? f.Name[..^3] : f.Name;
        // What is no text is named and left out. (A log of Windows events is read as the table it holds: §11.324.)
        var unread = all.Where(f => f.Length == 0 || Workbook.Database(f) != null || !Packed.IsGz(f.Name) && !Evtx.Is(f.Name) && Binary(f.FullName)).ToList();
        // (And what is named as no data and no log: the settings and sources beside them, `.inf`, `.xml`, `.ini`. A
        // folder of 1,598 files, eight of them logs, was 736 kinds of table. By the ending: a table's, a log's
        // (`.log`, and what is written after it, `.log.1`, `.log.bak`; `.out`, `.err`, `.trace`), or none.)
        static bool Looked(FileInfo f) => Path.GetExtension(Inner(f)).ToLowerInvariant() is "" or ".evtx" or ".csv" or ".tsv" or ".tab" or ".txt" or ".dat" or ".prn" or ".log" or ".out" or ".err" or ".trace" or ".json" or ".jsonl" or ".ndjson"
            || Inner(f).Contains(".log.", StringComparison.OrdinalIgnoreCase) || Inner(f).Contains(".log-", StringComparison.OrdinalIgnoreCase);
        var others = all.Except(unread).Where(f => !Looked(f)).ToList();
        var files = all.Except(unread).Except(others).ToList();

        // The files of one name but for its digits (a day, a number), in one folder; then those of them a table reads
        // alike, by one pattern, when the pattern finds no file of another kind there.
        static string Shaped(string name) => Regex.Replace(Regex.Replace(name, @"\d[\d\-_.:T]*\d|\d", "*"), @"\*+", "*");
        var groups = files.GroupBy(f => (Dir: Dir(f), Name: Shaped(f.Name))).Select(g => (g.Key.Dir, g.Key.Name, Files: g.OrderByDescending(f => f.Length).ToList())).ToList();
        var kinds = new List<(string Dir, string Pattern, List<FileInfo> Files, string Said, string Start)>();
        var apart = new List<string>();
        var unknown = new List<string>();
        var exceptOf = new Dictionary<(string Dir, string Pattern), List<string>>();
        foreach (var g in groups)
        {
            string from = g.Name.Contains('*') ? Path.Combine(root.FullName, g.Dir, g.Name) : g.Files[0].FullName;
            string said = Describe(from).Replace("\r\n", "\n");
            var lines = said.Split('\n');
            int at = Array.FindIndex(lines, l => l.StartsWith("table <name> from ", StringComparison.Ordinal));
            if (at < 0) { apart.Add(g.Dir.Length > 0 ? $"{g.Dir}/{g.Name}" : g.Name); continue; }
            // (Without what is to be filled in, and what only says how it was read.)
            string start = string.Join("\n", lines.Skip(at + 1).TakeWhile(l => l.Trim().Length > 0).Where(l => !Regex.IsMatch(l, @"<[^<>]+>") && !l.TrimStart().StartsWith("// read so", StringComparison.Ordinal) && !l.TrimStart().StartsWith("// no key", StringComparison.Ordinal)
                // (Not what the names of the files say: that is of the kinds as they come to be, below.)
                && !l.StartsWith("  filename ", StringComparison.Ordinal)));
            // (A text no way to read was found for: no table of the book, which would be one that reads nothing. Named,
            // to be asked of and given a `pattern`. Logs of lines that begin with no time Soro knows were given as tables
            // of a first line alone, and the book as one to start from. DESIGN.md §11.147.)
            if (said.Contains("no time Soro knows at the start of its lines", StringComparison.Ordinal)) { unknown.Add(g.Dir.Length > 0 ? $"{g.Dir}/{g.Name}" : g.Name); continue; }
            kinds.Add((g.Dir, g.Name.Contains('*') ? g.Name : g.Files[0].Name, g.Files, said, start));
        }
        // (Those of one folder a table reads alike, all at once: the pattern is what their names have alike, at the start
        // and at the end. When that finds a file of another kind there, they stay tables of their own.)
        foreach (var alike in kinds.Where(k => Bare(k.Start).Length > 0).GroupBy(k => (k.Dir, Bare(k.Start))).Where(g => g.Count() > 1).ToList())
        {
            var of = alike.ToList();
            string first = of[0].Pattern;
            int head = first.Length, tail = first.Length;
            foreach (var k in of.Skip(1))
            {
                int h = 0, t = 0;
                while (h < Math.Min(first.Length, k.Pattern.Length) && first[h] == k.Pattern[h]) h++;
                while (t < Math.Min(first.Length, k.Pattern.Length) && first[^(t + 1)] == k.Pattern[^(t + 1)]) t++;
                (head, tail) = (Math.Min(head, h), Math.Min(tail, t));
            }
            // (The two parts do not take the same letters of the shortest name: `…Studio.log` beside `…Studio.Project.log` is
            // `…Studio*.log`, not `…Studio.*.log`, which the first is not.)
            head = Math.Max(0, Math.Min(head, of.Min(k => k.Pattern.Length) - tail));
            string pattern = Regex.Replace(first[..head] + "*" + first[^tail..], @"\*+", "*");
            var found = new Regex("^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase);
            var both = of.SelectMany(k => k.Files).ToList();
            // (Their names have little alike, or the pattern finds files written otherwise: all the files of the ending
            // they share, but for those, `from "*.txt" except "cef_log*"`. Forty-five logs of one format, a name each,
            // were forty-five tables. Not when what is left out is as much as what is read.)
            var foreign = all.Where(f => Dir(f) == of[0].Dir && found.IsMatch(f.Name) && !both.Contains(f)).ToList();
            if (both.Any(f => !found.IsMatch(f.Name))) continue;
            // (In the order of their names: a folder gives its files in what order it will, by name on Windows only, and the
            // same folder had another book on Linux.)
            var left = foreign.Select(f => Shaped(f.Name)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
            if (left.Count > 0 && (left.Count > 12 || left.Count * 2 > of.Count) || left.Count == 0 && pattern.Replace("*", "").Trim('.', '_', '-').Length < 3) continue;
            if (left.Count > 0) exceptOf[(of[0].Dir, pattern)] = left;
            // (The start that says the most: the tags some of the lines write.)
            var fullest = of.OrderByDescending(k => k.Start.Length).First();
            int at = kinds.IndexOf(of[0]);
            foreach (var k in of) kinds.Remove(k);
            kinds.Insert(Math.Min(at, kinds.Count), (of[0].Dir, pattern, [.. both.OrderByDescending(f => f.Length)], fullest.Said, fullest.Start));
        }
        // (The marks of how grave a line is, of all the files of a kind of lines: a file looked at alone held `!ERROR!`,
        // and two of forty-five held `!WARNING!` too. Of sections their `level` is of the lines that begin with a mark.)
        for (int i = 0; i < kinds.Count; i++)
        {
            var k = kinds[i];
            if (Regex.IsMatch(k.Start, "^\\s*start \"", RegexOptions.Multiline) || !Regex.IsMatch(k.Start, "^\\s*format ", RegexOptions.Multiline)) continue;
            var startLines = k.Start.Split('\n').ToList();
            int had = startLines.FindIndex(l => l.TrimStart().StartsWith("level \"", StringComparison.Ordinal));
            int format = startLines.FindIndex(l => l.TrimStart().StartsWith("format ", StringComparison.Ordinal));
            if (LevelLines(k.Files.Select(f => f.FullName), format >= 0 ? startLines[format] : "") is not { } marked) continue;
            startLines.RemoveAll(OfLevel);
            startLines.InsertRange(had >= 0 ? had : format + 1, marked);
            kinds[i] = k with { Start = string.Join("\n", startLines) };
        }
        // (What the names of the files of a kind say, where they are all written one way. §11.343.)
        for (int i = 0; i < kinds.Count; i++)
            if (kinds[i].Pattern.Contains('*') && WithFileName(kinds[i].Start, kinds[i].Files.Select(f => f.Name)) is var withName && withName != kinds[i].Start)
                kinds[i] = kinds[i] with { Start = withName };

        // (Each kind read alone, as a proposed book is, on a few files: one that cannot be read so, or is cut at places
        // guessed where a log was meant, is named and no table of the book. A browser's log read as fields was a table of
        // 51,706 findings. DESIGN.md §11.149.)
        foreach (var k in kinds.ToList())
        {
            string from = k.Dir.Length > 0 ? $"{k.Dir}/{k.Pattern}" : k.Pattern;
            string shown = from + (exceptOf.TryGetValue((k.Dir, k.Pattern), out var but) ? $" (but {but.Count})" : "");
            bool guessedWidths = Regex.IsMatch(k.Start, @"^\s*widths ", RegexOptions.Multiline) && k.Files.Any(f => f.Extension.ToLowerInvariant() is ".txt" or ".log" or "");
            bool wrong = guessedWidths;
            if (!wrong)
            {
                var before = Workbook.SampleFiles.Value;
                Workbook.SampleFiles.Value = before ?? BookWriter.TrialFiles;
                try
                {
                    string alone = $"folder \"{root.FullName.Replace('\\', '/')}\"\ntable t from \"{from}\"{(but != null ? " except " + string.Join(", ", but.Select(b => $"\"{b}\"")) : "")}\n{k.Start}\n";
                    wrong = new Workbook(alone, root.FullName).Diagnostics.Any(d => d.Severity == Severity.Error);
                }
                catch (Exception e) when (e is IOException or InvalidDataException or Syntax.SyntaxException) { wrong = true; }
                finally { Workbook.SampleFiles.Value = before; }
            }
            if (!wrong) continue;
            kinds.Remove(k);
            unknown.Add(from);
        }

        // A file that holds the lines of another of its kind over again (a log of the errors alone beside the log of all:
        // `setuperr.log` is the Error lines of `setupact.log`): left out and said. In one table with the other, each of
        // its rows was counted twice. By the first and the last of its lines, each looked for among all the lines of the
        // largest file of the kind. DESIGN.md §11.153.
        var copies = new List<(string Copy, string Of)>();
        // (Among the files of one folder, whatever table reads each: the smaller one may be read otherwise, too short
        // for its columns to be told.)
        foreach (var folder in kinds.SelectMany(k => k.Files).GroupBy(Dir).Where(g => g.Count() is >= 2 and <= 40).ToList())
        {
            var whole = folder.OrderByDescending(f => f.Length).First();
            if (whole.Length > 1L << 30) continue;
            HashSet<int>? held = null;
            foreach (var small in folder.Where(f => f != whole && f.Length * 2 <= whole.Length).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Take(8))
            {
                try
                {
                    var theirs = PatternRows.AllLines(small.FullName).Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToList();
                    if (theirs.Count < 3) continue;
                    var looked = theirs.Take(40).Concat(theirs.Skip(Math.Max(40, theirs.Count - 40))).ToList();
                    held ??= [.. PatternRows.AllLines(whole.FullName).Select(l => string.GetHashCode(l.AsSpan().TrimEnd()))];
                    if (!looked.All(l => held.Contains(string.GetHashCode(l.AsSpan())))) continue;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                copies.Add((Rel(small), Rel(whole)));
                int i = kinds.FindIndex(k => k.Files.Contains(small));
                var kind = kinds[i];
                var kept = kind.Files.Where(f => f != small).ToList();
                exceptOf.Remove((kind.Dir, kind.Pattern), out var but);
                if (kept.Count == 0) kinds.RemoveAt(i);
                else if (kept.Count == 1) kinds[i] = (kind.Dir, kept[0].Name, kept, kind.Said, kind.Start);
                else
                {
                    kinds[i] = (kind.Dir, kind.Pattern, kept, kind.Said, kind.Start);
                    exceptOf[(kind.Dir, kind.Pattern)] = [.. (but ?? []), small.Name];
                }
            }
        }

        // A name for each table: the words of its files' names that say what it is (not `log`, not its ending), the first
        // two, small; of files of many names, the folder's. One of several by a number after it.
        var names = new List<string>();
        foreach (var k in kinds)
        {
            var words = Regex.Matches(Path.GetFileNameWithoutExtension(k.Pattern.Replace("*", " ")), @"\p{L}[\p{L}\p{Nd}]*").Select(m => m.Value.ToLowerInvariant())
                .Select(w => w == "previous" ? "prev" : w).Where(w => w is not ("log" or "logs" or "txt")).ToList();
            if (words.Count == 0) words = [.. Regex.Matches(k.Dir.Length > 0 ? k.Dir.Split('/')[^1] : root.Name, @"\p{L}[\p{L}\p{Nd}]*").Select(m => m.Value.ToLowerInvariant())];
            string name = words.Count > 0 ? string.Join("_", words.Count > 2 && words[^1] == "prev" ? [words[0], "prev"] : words.Take(2)) : "t";
            if (BookParser.MarginWords.Contains(name) || name is "empty" or "true" or "false") name += "s";
            // (A name taken: by the words that tell it from the other, the rest of its files' name or its folder, before a
            // number. `Helm/*_UiPath.Studio.Helm.log` was `uipath_studio2` beside `uipath_studio`: it is `helm`. Soro-Lab r49.)
            if (names.Contains(name))
            {
                var other = words.Skip(2).Concat(k.Dir.Length > 0 ? Regex.Matches(k.Dir.Split('/')[^1], @"\p{L}[\p{L}\p{Nd}]*").Select(m => m.Value.ToLowerInvariant()) : [])
                    .FirstOrDefault(w => !names.Contains(w) && !BookParser.MarginWords.Contains(w) && w is not ("empty" or "true" or "false" or "internal"));
                if (other != null) name = other;
            }
            string one = name;
            for (int n = 2; names.Contains(one); n++) one = name + n;
            names.Add(one);
        }
        // What each is by time, how grave, and what it says: of a format, by its types and its last column; of rows that
        // name their columns, the first of times, and a column called so.
        (string? Time, string? Level, string? Message, bool Levels) Of(string said, string start)
        {
            if (Regex.Match(start, "^\\s*format ((?:\".*\"|`.*`))\\s*$", RegexOptions.Multiline) is { Success: true } format && Lexer.WholeText(format.Groups[1].Value, out _) is { } f)
            {
                var last = Regex.Matches(f, @"\{([^{}:]+)(?::[^{}]*)?\}").LastOrDefault();
                // (A level the format reads as a word, `{重さ}`, where its levels are no words of letters: made one, `level(重さ)`.)
                bool typed = Regex.IsMatch(f, @"\{[^{}:]+:level(?:\s+\d+)?\}") || !f.Contains("{level}");
                return (Regex.Match(f, @"\{([^{}:]+):(?:datetime(?:\s[^{}]*)?|time)\}") is { Success: true } t ? t.Groups[1].Value : null,
                    Regex.Match(f, @"\{([^{}:]+):level(?:\s+\d+)?\}") is { Success: true } l ? l.Groups[1].Value : !typed || Regex.IsMatch(start, "^\\s*level \"", RegexOptions.Multiline) ? "level" : null,
                    Regex.IsMatch(start, @"^\s*rest (\S+)", RegexOptions.Multiline) ? null : last?.Groups[1].Value, typed);
            }
            // (Of sections: by the first time a `find` takes, and what they say is their lines.)
            if (Regex.IsMatch(start, "^\\s*start \"", RegexOptions.Multiline))
                return (Regex.Match(start, @"^\s*find "".*\{([^{}:]+):datetime[^{}]*\}", RegexOptions.Multiline) is { Success: true } found ? found.Groups[1].Value : null, Regex.IsMatch(start, "^\\s*level \"", RegexOptions.Multiline) ? "level" : null, "message", true);
            var columns = Regex.Matches(said, @"^([\p{L}_][\p{L}\p{Nd}_]*): (\w+)", RegexOptions.Multiline).Select(m => (Name: m.Groups[1].Value, Kind: m.Groups[2].Value)).ToList();
            // (Or the first of numbers counted from 1970, which its line in the start makes times.)
            return (columns.FirstOrDefault(c => c.Kind == "datetime").Name ?? (Regex.Match(start, @"^\s*col (\S+) : datetime unix", RegexOptions.Multiline) is { Success: true } counted ? counted.Groups[1].Value : null),
                // (By the names an event log exported as CSV gives them too, in Japanese: レベル, メッセージ. The one line of
                // such a log that said what went wrong stood in the table of them all with no level and no text.)
                columns.FirstOrDefault(c => c.Kind == "text" && c.Name.ToLowerInvariant() is "level" or "severity" or "loglevel" or "lvl" or "レベル" or "重大度" or "重要度").Name,
                columns.FirstOrDefault(c => c.Kind == "text" && c.Name.ToLowerInvariant() is "message" or "msg" or "text" or "body" or "description" or "メッセージ" or "説明" or "本文").Name, false);
        }

        var book = new StringBuilder();
        // (A folder in the user's own written as its variable, `%LOCALAPPDATA%/…`, as the book's finding would have it
        // written: the start that wrote it whole was then told to write it so. Not the copy an archive is unpacked to,
        // which is said by the archive's name after. DESIGN.md §11.358.)
        string folderWritten = root.FullName.StartsWith(MadeFiles.Root, Workbook.PathComparison) ? root.FullName.Replace('\\', '/') : Workbook.Portable(root.FullName);
        book.AppendLine($"folder \"{folderWritten}\"");
        // (The starts of two folders put in one book had one `folder` too many, and every path was written whole. §11.166.)
        book.AppendLine($"// in a book that reads another folder too, each has a name: folder {FolderName(named ?? root.Name)} \"{folderWritten}\", and its tables say it, table NAME from {FolderName(named ?? root.Name)} \"FILES\"");
        book.AppendLine();
        var timed = new List<(string Name, string Time, string? Level, string? Message, bool Levels)>();
        for (int i = 0; i < kinds.Count; i++)
        {
            var k = kinds[i];
            string from = k.Dir.Length > 0 ? $"{k.Dir}/{k.Pattern}" : k.Pattern;
            // (In quotes: a file whatever its ending, `messages`, `app.log.1`.)
            // (What its pattern finds and another table of the draft reads is left out by that table's name, `except cef,
            // overlay`: the files it reads, whatever they come to be. By their names, eight of them, the next file of
            // their kind was read by both tables. What no table reads, by its name. DESIGN.md §11.296.)
            string leftOut = "";
            if (exceptOf.TryGetValue((k.Dir, k.Pattern), out var but))
            {
                var (byTable, byName) = (new SortedSet<int>(), new List<string>());
                foreach (var b in but)
                {
                    var theirs = all.Where(f => Dir(f) == k.Dir && (string.Equals(Shaped(f.Name), b, StringComparison.OrdinalIgnoreCase) || string.Equals(f.Name, b, StringComparison.OrdinalIgnoreCase)))
                        .Select(f => kinds.FindIndex(x => x.Files.Contains(f))).ToList();
                    if (theirs.Count > 0 && theirs.All(o => o >= 0 && o != i)) byTable.UnionWith(theirs);
                    else byName.Add($"\"{b}\"");
                }
                leftOut = " except " + string.Join(", ", byTable.Select(o => names[o]).Concat(byName));
            }
            book.AppendLine($"table {names[i]} from \"{from}\"{leftOut}");
            if (k.Start.Length > 0) book.AppendLine(k.Start);
            // (The remark of what its lines write in brackets past the format, kept: how to take one is said nowhere else.)
            foreach (var remark in k.Said.Split('\n').Where(l => l.TrimStart().StartsWith("//", StringComparison.Ordinal) && l.Contains("`bracket(message, 1)`", StringComparison.Ordinal)
                // (Once: it stands in the start already unless what the brackets hold has a `<…>`, which is left out of a start. It was written twice.)
                && !k.Start.Contains(l.Trim(), StringComparison.Ordinal))) book.AppendLine(remark.TrimEnd());
            var of = Of(k.Said, k.Start);
            if (of.Time != null) timed.Add((names[i], of.Time, of.Level, of.Message, of.Levels));
            // (What its rows begin and end: the pair the file's description gives, by the table's name.)
            var said = k.Said.Split('\n');
            int pair = Array.FindIndex(said, l => l.StartsWith("pair <begun> from <name>", StringComparison.Ordinal));
            if (pair >= 0)
            {
                book.AppendLine();
                book.AppendLine($"pair {names[i]}_pair from {names[i]}");
                foreach (var l in said.Skip(pair + 1).TakeWhile(l => l.StartsWith("  ", StringComparison.Ordinal) && !l.TrimStart().StartsWith("//", StringComparison.Ordinal))) book.AppendLine(l);
            }
            // The lines inside the sections that begin with a mark of their own (`!!!`), each a row, with the section it
            // is in: what they say is counted by its kinds, which a count of them a section does not show.
            if (Regex.Match(k.Start, "^\\s*col marks = matchCount\\(message, \"(\\^[^\"]+)\"\\)", RegexOptions.Multiline) is { Success: true } marked)
            {
                book.AppendLine();
                // (With every column of its section, by `from TABLE lines`: who wrote it, how it ended, its code.)
                book.AppendLine($"table {names[i]}_lines from {names[i]} lines {Lexer.Literal(marked.Groups[1].Value)}");
                book.AppendLine($"  pattern {Lexer.Literal(marked.Groups[1].Value + @"\s*(?<message>.*)$")}");
                // (Said where it is written: the time of such a row was taken for the line's, and what a line stands under
                // was looked for by eye, twelve lines up, for want of `above`. DESIGN.md §11.163.)
                book.AppendLine("  // message is the line's. Every other column is of the section the line is in: its time is when the section began, not when the line was written.");
                // (With what stands above these lines in these files: the example was `Device: (\S+)` for every log, of no
                // line of this one, and the pattern was guessed, `(?:Driver|INF|Device|…)[^:]*:\s*(\S.*)`. DESIGN.md §11.164.)
                var above = LabelsAbove(k.Files, marked.Groups[1].Value, Regex.Match(k.Start, "^\\s*start \"([^\"{]*)", RegexOptions.Multiline).Groups[1].Value);
                book.AppendLine(above.Count == 0
                    ? "  // What a line stands under, the nearest line above it in its section that a pattern finds: col device = above(\"Device: (\\S+)\") (what the group holds)"
                    : $"  // What a line stands under, the nearest line above it in its section that a pattern finds: col upper = above(\"{above[0].Label}: (.*)\") (what the group holds). Above these lines, in their sections, stand: "
                        + string.Join("; ", above.Select(a => $"`{a.Label}:` (over {a.Over:#,0} of {a.Of:#,0}, as {a.Example})")));
                book.AppendLine("  sort time");
            }
            book.AppendLine();
        }
        // The tables of a database beside the logs that hold rows and say when: in the draft too, typed as the database's
        // own inspection types them, to be read beside the logs from the first book. (The draft left them out, and the
        // database was asked of again, an answer of 24 tables, for the two that held errors by time. Soro-Lab r76.)
        var drafted = new List<string>();
        foreach (var db in databases.Take(2))
        {
            HashSet<string> holding;
            List<FileInfo> tableFiles;
            try
            {
                var rowsOf = Databases.Tables(db).Where(t => t.Rows > 0).ToDictionary(t => t.Name, t => t.Rows, StringComparer.Ordinal);
                holding = [.. rowsOf.Keys];
                // (Those of the most rows first: the errors by time, not the settings written once.)
                tableFiles = [.. Packed.Files(db, ["*"]).Take(MostCompared).OrderByDescending(f => rowsOf.GetValueOrDefault(Databases.Unescape(f.Name)))];
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { continue; }
            int added = 0;
            foreach (var file in tableFiles)
            {
                string table = Databases.Unescape(file.Name);
                if (!holding.Contains(table) || file.Length == 0) continue;
                string said;
                try { said = Describe(file.FullName); }
                catch (Exception e) when (e is IOException or InvalidDataException) { continue; }
                var lines = said.Replace("\r\n", "\n").Split('\n');
                int head = Array.FindIndex(lines, l => l.StartsWith("table <name> from ", StringComparison.Ordinal));
                if (head < 0) continue;
                string start = string.Join("\n", lines.Skip(head + 1).TakeWhile(l => l.Trim().Length > 0).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal) && !l.Contains(": <", StringComparison.Ordinal)));
                if (Of(said, start).Time == null) continue;
                string name = Regex.Replace(table, @"[^\p{L}\p{Nd}_]", "_");
                if (!Regex.IsMatch(name, @"^[\p{L}_]") || BookParser.MarginWords.Contains(name)) name = "t_" + name;
                string one = name;
                for (int n = 2; names.Contains(one); n++) one = name + n;
                names.Add(one);
                book.AppendLine($"table {one} from \"{Rel(db)}/{table}\"");
                if (start.Length > 0) book.AppendLine(start);
                book.AppendLine();
                // (With its columns, to tell from the answer whether the table is wanted: "送信待ちの遠隔測定" was guessed
                // of a file's name, the table not looked at. Soro-Lab r84.)
                var columns = lines.Skip(1).TakeWhile(l => !l.StartsWith("table <name> from ", StringComparison.Ordinal))
                    .Select(l => Regex.Match(l, @"^([^\s:][^:]*): ")).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();
                // (And how many rows: a table of 2, of ids and bytes beside a time, was read into the book and asked of by
                // none. Soro-Lab r86.)
                string rows = Regex.Match(lines[0], @": ([\d,]+ rows?)\b") is { Success: true } count ? count.Groups[1].Value + "; " : "";
                drafted.Add($"{Rel(db)}/{table}" + (columns.Count == 0 && rows.Length == 0 ? "" : $": {rows}{string.Join(", ", columns.Take(10))}{(columns.Count > 10 ? ", …" : "")}"));
                if (++added >= 4) break;
            }
        }
        if (timed.Count > 1)
        {
            book.AppendLine($"table all from {string.Join(", ", timed.Select(t => t.Name))}");
            book.AppendLine("  col source = source()");
            // (A table of files of many names: which of them, by its name.)
            foreach (var many in Enumerable.Range(0, kinds.Count).Where(n => exceptOf.ContainsKey((kinds[n].Dir, kinds[n].Pattern)) && timed.Any(t => t.Name == names[n])))
                book.AppendLine($"    of {names[many]} = series()");
            // (A column some of the sources have not: `col 重さ?`, empty in those, not a line `= empty` for each of them.)
            void Column(string name, Func<(string Name, string Time, string? Level, string? Message, bool Levels), string?> of, Func<string, string>? made = null)
            {
                if (timed.All(t => of(t) == null)) return;
                book.AppendLine($"  col {name}{(timed.Any(t => of(t) == null) ? "?" : "")}");
                foreach (var t in timed)
                    if (of(t) is { } theirs && (theirs != name || made != null && !t.Levels)) book.AppendLine($"    of {t.Name} = {(made != null && !t.Levels ? made(theirs) : theirs)}");
            }
            Column("time", t => t.Time);
            Column("level", t => t.Level, l => $"level({l})");
            Column("message", t => t.Message);
            // (What some of the formats name beside those, a writer, a version: a column of the sources that have it.)
            var besides = kinds.SelectMany(k => Regex.Matches(Lexer.WholeText(Regex.Match(k.Start, "^\\s*format ((?:\".*\"|`.*`))\\s*$", RegexOptions.Multiline).Groups[1].Value, out _) ?? "", @"(?<!=)\{([^{}:]+)\}").Select(m => m.Groups[1].Value))
                .Where(n => n is not ("time" or "level" or "message" or "_" or "thread") && !n.StartsWith("tag", StringComparison.Ordinal)).Distinct().ToList();
            foreach (var some in besides) book.AppendLine($"  col {some}?");
            // (The file of each row: what the guide's `same file` and `by file` read (and its `countDistinct(all.file)` then; `all.path()` since r137). The start
            // had none, and the first of them written was refused. Soro-Lab r131.)
            if (!besides.Contains("file")) book.AppendLine("  col file = file()");
            book.AppendLine("  sort time");
            book.AppendLine();
        }

        // The draft is read as a proposed book is, on a few files of each table: what is wrong with it is said with it.
        string draft = book.ToString().TrimEnd() + "\n";
        string checkedSaid;
        var sampled = Workbook.SampleFiles.Value;
        Workbook.SampleFiles.Value = sampled ?? BookWriter.TrialFiles;
        try
        {
            var wb = new Workbook(draft, root.FullName);
            // Some of the logs write their zone and the others none (SR228 of the table of them all): one zone among
            // those that do, and the others are taken to be of the same clock, as logs of one machine are; said under
            // the table, with what to write were one of them in UTC. (A session added the line itself, from what it
            // remembered of the guide, and could not tell whether it was needed. DESIGN.md §11.170.)
            if (wb.Diagnostics.FirstOrDefault(d => d.Code == "SR228" && d.Table == "all") is { } zones
                && Regex.Matches(zones.Message[..Math.Max(0, zones.Message.IndexOf("): a time", StringComparison.Ordinal))], @"(?<![\d:])[+-]\d{2}:\d{2}\b").Select(m => m.Value).Distinct().ToList() is [var zone]
                && draft.IndexOf("\ntable all from ", StringComparison.Ordinal) is >= 0 and var whole && draft.IndexOf('\n', whole + 1) is >= 0 and var under)
            {
                // Which of them write it, and what tells the clock of the others: a log's last line is written the moment its
                // file is last written, so the two say which clock the lines are of: this machine's own, or UTC's. (A
                // game overlay's four small logs wrote `… 2026 UTC`, and forty-eight others no zone, by the machine's
                // clock, nine hours on: the draft said `zone +00:00` for them all, "some of these logs", and every row
                // of the overlay stood nine hours before what it was written beside. Soro-Lab r62, DESIGN.md §11.296.)
                var sources = wb.Tables.Where(t => t.Decl.Parts.Count == 0 && timed.Any(x => x.Name == t.Name)).ToList();
                // (As the finding lists them, `(logs none, cef none, gameoverlay +00:00)`: a table's column may stand for another's.)
                var writing = Regex.Match(zones.Message, @"\(([^()]*)\): a time").Groups[1].Value.Split(", ").Select(z => z.Split(' ')).Where(z => z.Length == 2 && z[1] != "none").Select(z => z[0]).ToList();
                (TimeSpan Offset, string Table, string File, DateTime Written)? told = null;
                bool agree = true;
                foreach (var t in sources.Where(t => !writing.Contains(t.Name)))
                {
                    try
                    {
                        var theirFiles = t.FilesRead.Where(f => !Packed.IsUnpacked(f)).Select(f => new FileInfo(f)).Where(f => f.Exists).ToList();
                        if (theirFiles.Count == 0 || wb.Evaluate($"max({t.Name}.{timed.First(x => x.Name == t.Name).Time})") is not DateTimeValue { T: var last }) continue;
                        var latest = theirFiles.MaxBy(f => f.LastWriteTimeUtc)!;
                        var near = TimeSpan.FromMinutes(2);
                        TimeSpan? offset = (last - latest.LastWriteTime).Duration() <= near ? TimeZoneInfo.Local.GetUtcOffset(latest.LastWriteTime)
                            : (last - latest.LastWriteTimeUtc).Duration() <= near ? TimeSpan.Zero : null;
                        if (offset is not { } found) continue;
                        if (told is { } before && before.Offset != found) agree = false;
                        told ??= (found, t.Name, latest.Name, latest.LastWriteTime);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
                string who = writing.Count == 0 ? "some of these logs" : string.Join(", ", writing.Select(w => $"'{w}'"));
                string said = zone, why;
                if (told is var (clock, table, file, written) && agree && Workbook.OffsetWritten(zone) is { } theirs)
                {
                    string own = (clock < TimeSpan.Zero ? "-" : "+") + clock.Duration().ToString(@"hh\:mm", System.Globalization.CultureInfo.InvariantCulture);
                    string tells = $"the last line of '{table}' is of the minute its file was last written by that clock ({file}, {written:yyyy-MM-dd HH:mm})";
                    if (clock == theirs) why = $"{who} write{(writing.Count == 1 ? "s" : "")} the zone of its times ({zone}) and the others none: those are of the same clock ({tells})";
                    else (said, why) = (own, $"{who} write{(writing.Count == 1 ? "s" : "")} the zone of its times ({zone}) and the others none: those are of the clock {own} ({tells}), and the times of {who} are moved to it. Were a table of another clock: `written …` under it");
                }
                else why = $"{who} write{(writing.Count == 1 ? "s" : "")} the zone of its times ({zone}) and the others none: those are taken to be of the same clock, which nothing here tells. Were they written by another (a machine's own clock, where a log beside them writes UTC): that zone on this line, `zone +09:00`, and the times of {who} are moved to it";
                draft = draft[..(under + 1)] + $"  zone {said}\n  // {why}\n" + draft[(under + 1)..];
                wb = new Workbook(draft, root.FullName);
            }
            // Logs written in zones of their own (one in +09:00, one in Z), and no zone said: the zone at the margin, so
            // that every time of the book is told by one clock, whichever tables are held against each other. (Within
            // the table of them all they are moved anyway; a row of one log held against the rows of another was not.
            // DESIGN.md §11.178.)
            if (wb.Diagnostics.FirstOrDefault(d => d.Code == "SR228" && d.Message.Contains("under `book`: zone ", StringComparison.Ordinal)) is { } zonesApart
                && Regex.Match(zonesApart.Message, @"all in, under `book`: zone (\S+)") is { Success: true } margin)
            {
                // (Which of them are moved, and from what: a reader is told "the times of this log were in UTC", which the
                // one who wrote the book had to find out by looking at each file. Soro-Lab F0012.)
                var into = Workbook.OffsetWritten(margin.Groups[1].Value);
                var moved = wb.Tables.Where(t => t.Decl.Parts.Count == 0)
                    .Select(t => (t.Name, Zone: t.Columns.Select(c => c.Zones).FirstOrDefault(z => z is [{ Length: > 0 }])?[0]))
                    .Where(z => z.Zone != null && Workbook.OffsetWritten(z.Zone) is { } written && written != into).ToList();
                string which = moved.Count == 0 ? "" : $": moved so, {string.Join(", ", moved.Select(z => $"{z.Name} (written in {z.Zone})"))}";
                draft = UnderBook(draft, $"  zone {margin.Groups[1].Value}\n  // these logs write their times in more than one zone: each is told by this one's clock (a time written with another zone is moved to it){which}\n");
                wb = new Workbook(draft, root.FullName);
            }
            // A log that writes no zone, whose files tell a clock that is not the one it would be read by (UTC, on a
            // machine of +09:00: the last line of each file is of the moment the file was last written, by that clock):
            // the zone it is written by, under its table, and how to have every time told by the clock of the place.
            // (Nothing said it, and the page of a session gave every time nine hours early. Soro-Lab r123, DESIGN.md §11.425.)
            foreach (var (name, time) in timed.Select(x => (x.Name, x.Time)))
            {
                if (wb.Tables.FirstOrDefault(x => x.Name == name) is not { } table || table.Find(time) is not { } column || wb.ClockFound(table, column) is not var (_, clock, taken, tells)) continue;
                var head = Regex.Match(draft, $@"(?m)^table {Regex.Escape(name)} from "".*""\n");
                if (!head.Success) continue;
                string writtenBy = Workbook.ZoneWritten(clock);
                draft = draft[..(head.Index + head.Length)] + $"  written {writtenBy}\n  // its times say no zone: of {(clock == TimeSpan.Zero ? "UTC" : writtenBy)}, it seems ({tells}). {(wb.Decl.Zone != null ? "Moved to the clock of the book as they are read" : $"Told as written; by the clock of this machine ({Workbook.ZoneWritten(taken)}), `zone local` under `book`: each time is then moved to it as it is read")}\n" + draft[(head.Index + head.Length)..];
                wb = new Workbook(draft, root.FullName);
            }
            // What looks like a secret in the files looked at (a token in an address, a password written out): the book
            // to start from hides it wherever it is shown, to a reader and to an AI. Found as the book finds it, with
            // `mask secrets` at the margin (SR227); a folder without any gets no such line. (A customer's logs are read
            // by an AI through what the book shows: the one who starts from this book had to know to write the line.)
            if (!Regex.IsMatch(draft, @"(?m)^\s*mask secrets\s*$"))
            {
                var masking = new Workbook(UnderBook(draft, "  mask secrets\n"), root.FullName);
                if (masking.Diagnostics.Any(d => d.Code == "SR227"))
                {
                    draft = UnderBook(draft, "  mask secrets\n  // some of these files hold what looks like a secret (a token, a password written out): hidden wherever the book is shown; the files are as they were\n");
                    wb = new Workbook(draft, root.FullName);
                }
            }
            var wrong = wb.Diagnostics.Where(d => d.Severity == Severity.Error).ToList();
            checkedSaid = wrong.Count == 0 ? "It was read, on a few files of each table, with no error." : $"Read on a few files of each table, it has {wrong.Count} error(s) to put right first:\n" + string.Join("\n", wrong.Take(8).Select(TextReport.Finding));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or Syntax.SyntaxException) { checkedSaid = $"It could not be read: {e.Message}"; }
        finally { Workbook.SampleFiles.Value = sampled; }

        var sb = new StringBuilder();
        sb.AppendLine($"{root.FullName.Replace('\\', '/')}: {filesFound:#,0} files, {bytesFound / 1048576.0:#,0.##} MB; {kinds.Count} kind(s) a table reads.");
        for (int i = 0; i < kinds.Count; i++)
        {
            sb.AppendLine($"  {names[i]}: {kinds[i].Files.Count:#,0} {(kinds[i].Files.Count == 1 ? "file" : "files")}, {kinds[i].Files.Sum(f => f.Length) / 1048576.0:#,0.##} MB ({(kinds[i].Dir.Length > 0 ? kinds[i].Dir + "/" : "")}{kinds[i].Pattern})");
            // (What its file's own description warns of, `!`: a heading that is no name, cells not of their column's
            // kind, a value apart. Said of a file asked of alone, and not of the folder it is in. Soro-Lab F0036.)
            var warned = kinds[i].Said.Split('\n').Select(l => l.TrimEnd()).Where(l => l.TrimStart().StartsWith("! ", StringComparison.Ordinal)).ToList();
            foreach (var w in warned.Take(4)) sb.AppendLine($"    {w.Trim()}");
            if (warned.Count > 4) sb.AppendLine($"    … {warned.Count - 4} more: {Asked((kinds[i].Dir.Length > 0 ? kinds[i].Dir + "/" : "") + kinds[i].Pattern)}");
        }
        if (denied.Count > 0)
            sb.AppendLine($"Could not be opened ({denied.Count:#,0}): {string.Join(", ", denied.Take(8).Select(d => $"{Rel(d.File)} ({d.Why})"))}{(denied.Count > 8 ? ", …" : "")}. They are in no table below{(denied.Any(d => d.Why == "access denied") ? "; to read them, run as one who may (an administrator), or copy them out" : "")}."
                // (A row for each, which opens none: how many they are was left out of a page, the table of them refused.
                // Soro-Lab r143, DESIGN.md §11.530.)
                + $" How many they are is said in a page by a table of the files themselves, which opens none: `table unopened from {(denied.Count <= 8 ? string.Join(", ", denied.Select(d => Syntax.Lexer.Literal(Rel(d.File)))) : "…")}`{(denied.Count <= 8 ? "" : " (each named, or patterns that find them alone)")} with `each file` under it (its columns file, size, modified): {{{{ count(unopened) }}}}.");
        // (Who holds files of it open now: the program that writes them is running, and they are not finished. A page
        // said of a service still running that it "ended after 8 seconds", by the time of the file it held. Asked of
        // them all at once, which is quick where none is held; then of the last written one by one, for two seconds.
        // Soro-Lab r140, DESIGN.md §11.527.)
        // (For three seconds, the last written first: Windows takes a tenth of a second for each file under its own
        // folder, and the answer about C:\Windows\INF, 1,595 files none of them held, came after 159 seconds, 155 of
        // them this question. Where it was not asked of them all, that is said, held or not: no word is not "none".
        // Soro-Lab r144, DESIGN.md §11.531.)
        string[] lastWritten = [.. listed.OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName)];
        var (holders, unasked) = HeldOpen.Within(lastWritten, TimeSpan.FromSeconds(3));
        string slow = unasked == 0 ? "" : $"Windows is slow to tell it of this folder, and the other {unasked:#,0} were not asked of.";
        if (holders.Count > 0)
        {
            var (held, notAsked) = HeldOpen.Each(lastWritten[..^unasked], TimeSpan.FromSeconds(2));
            string which = held.Count == 0 ? "" : $" (of those last written: {string.Join(", ", held.Take(8).Select(h => Path.GetRelativePath(root.FullName, h.File).Replace('\\', '/')))}{(held.Count > 8 ? ", …" : "")}{(notAsked > 0 ? $"; {notAsked:#,0} not asked of one by one" : "")})";
            sb.AppendLine($"Open in a program now: {HeldOpen.Said(holders)} {(holders.Count == 1 ? "holds" : "hold")} files of this folder open{which}. {HeldOpen.Means}{(slow.Length > 0 ? $" Asked of the {lastWritten.Length - unasked:#,0} files last written: {slow}" : "")} {Asked("one file")} says who holds that one.");
        }
        else if (unasked > 0 && HeldOpen.Told)
            sb.AppendLine($"Whether a program holds files of this folder open now was asked of the {lastWritten.Length - unasked:#,0} files last written, and none of them is held. {slow} {Asked("one file")} says who holds that one.");
        foreach (var (copy, of) in copies)
            sb.AppendLine($"{copy} holds lines of {of} over again (every line looked at, its first and its last, is in {of} too): it is left out of the book, where its rows would be counted twice.");
        if (unread.Count > 0)
        {
            // (By their endings, as many of each and why, and a file of each named: the first six of 66 were all of one
            // ending, and 45 logs among the rest were not seen to be unread. Soro-Lab r82.)
            static string Why(FileInfo f) => f.Length == 0 ? "empty" : Workbook.Database(f) is { } db ? db + " database" : "binary, no text";
            var endings = unread.GroupBy(f => (Ending: f.Extension.ToLowerInvariant(), Why: Why(f))).OrderByDescending(g => g.Count()).ToList();
            // (The table that counts them: patterns that find them and no other file of the folder. By an ending, where
            // every file of that ending is one of them; else by their names, where those are few and no other file
            // has one. "Not read (521): .pnf ×513, .dat ×8" was followed by `table unread from "*.pnf", "**/*.dat"`,
            // which counts 525: four more files end in .dat, texts named two lines below, and they were not among the
            // files that are read, which alone were looked at. Two pages wrote the 525, one of them as "binary".
            // Soro-Lab r134 and r144, DESIGN.md §11.531.)
            var notRead = unread.ToHashSet();
            var those = new List<string>();
            int counted = 0;
            foreach (var g in unread.Where(f => f.Extension.Length > 0).GroupBy(f => f.Extension.ToLowerInvariant()).OrderByDescending(g => g.Count()).Take(4))
            {
                string deep = g.Any(f => Rel(f).Contains('/')) ? "**/" : "";
                var sameEnding = listed.Where(f => f.Extension.Equals(g.Key, StringComparison.OrdinalIgnoreCase) && !notRead.Contains(f)).ToList();
                if (sameEnding.Count == 0)
                {
                    // (The ending as the files write it, where they all write it one way: a pattern is told from `.PNF` on Linux.)
                    those.Add(Syntax.Lexer.Literal(deep + "*" + (g.Select(f => f.Extension).Distinct().Count() == 1 ? g.First().Extension : g.Key)));
                    counted += g.Count();
                    continue;
                }
                var byName = g.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
                if (byName.Count > 4 || byName.Any(n => n.IndexOfAny(['*', '?', '[', '"']) >= 0) || sameEnding.Any(f => byName.Contains(f.Name, StringComparer.OrdinalIgnoreCase)))
                {
                    // (Or each by its path, of a few: `PERFLIB/0411/perfh.dat` is of bytes, `PERFLIB/0409/perfh.dat` a text.)
                    if (g.Count() > 8 || g.Any(f => Rel(f).IndexOfAny(['*', '?', '[', '"']) >= 0)) continue;
                    those.AddRange(g.Select(f => Syntax.Lexer.Literal(Rel(f))));
                    counted += g.Count();
                    continue;
                }
                those.AddRange(byName.Select(n => Syntax.Lexer.Literal(deep + n)));
                counted += g.Count();
            }
            string Whole() => string.Join(", ", those);
            string howMany = counted == unread.Count ? "How many they are is said in a page by a table of the files themselves," : $"How many of them a page says by a table of the files themselves, which finds {counted:#,0} of the {unread.Count:#,0} (the others are named by no pattern that finds them alone):";
            sb.AppendLine($"Not read ({unread.Count:#,0}): {string.Join(", ", endings.Take(8).Select(g => g.Count() == 1 ? $"{Rel(g.First())} ({g.Key.Why})" : $"{(g.Key.Ending.Length > 0 ? g.Key.Ending : "no ending")} ×{g.Count():#,0} ({g.Key.Why}, as {Rel(g.First())})"))}{(endings.Count > 8 ? ", …" : "")}."
                // (A row for each, to count them by: "{{ 21 }} files are not read" was typed. Soro-Lab r119, DESIGN.md §11.417.)
                + (Whole() is { Length: > 0 } from ? $" {howMany} `table unread from {from}` with `each file` under it (its columns file, size, modified): {{{{ count(unread) }}}}." : "")
                // (Said for the reader of the page too: the logs that were read may not be the ones that tell. Soro-Lab r117.)
                + (unread.Any(f => f.Length > 0 && Workbook.Database(f) == null) ? " What is binary is written in a form of its program's own, which that program's tools read and Soro does not: where such files are the program's logs, say in the page that they were not read." : ""));
        }
        if (workbooks.Count > 0)
            sb.AppendLine($"Workbooks of Excel, in no table below ({workbooks.Count:#,0}): {string.Join(", ", workbooks.Take(6).Select(Rel))}{(workbooks.Count > 6 ? ", …" : "")}. Each sheet is a table of its own, `table NAME from \"{Rel(workbooks[0])}/SHEET\"`: {Asked(Rel(workbooks[0]))} says its sheets.");
        if (zips.Count > 0)
            sb.AppendLine($"Zip archives, in no table below ({zips.Count:#,0}): {string.Join(", ", zips.Take(6).Select(Rel))}{(zips.Count > 6 ? ", …" : "")}. Each is read as a folder, its files as they are: {Asked(Rel(zips[0]))} looks through it.");
        if (databases.Count > 0)
            sb.AppendLine((drafted.Count > 0 ? $"Of the databases, the tables that hold rows and say when are in the draft ({string.Join("; ", drafted)}); the rest are in no table below. Databases" : "Databases, in no table below") + $" ({databases.Count:#,0}): {string.Join(", ", databases.Take(6).Select(f => $"{Rel(f)} ({Workbook.Database(f)})"))}{(databases.Count > 6 ? ", …" : "")}. Each table is a table of its own, `table NAME from \"{Rel(databases[0])}/TABLE\"`: {Asked(Rel(databases[0]))} says its tables.");
        if (others.Count > 0)
            sb.AppendLine($"Not looked at ({others.Count:#,0}), by their endings no data and no log: {string.Join(", ", others.GroupBy(f => f.Extension.ToLowerInvariant()).OrderByDescending(g => g.Count()).Take(6).Select(g => $"{g.Key} ×{g.Count():#,0}"))}. {(byCommand ? "soro inspect" : "soro_inspectFile")} on one of them looks at it all the same.");
        if (apart.Count > 0)
            sb.AppendLine($"Files of one name read in more ways than one, or in none this tells: ask of each ({string.Join(", ", apart.Take(6))}).");
        if (unknown.Count > 0)
            sb.AppendLine($"Texts whose lines begin with no time Soro knows, left out of the book ({unknown.Count:#,0}): {string.Join(", ", unknown.Take(8))}{(unknown.Count > 8 ? ", …" : "")}. {(byCommand ? "soro inspect" : "soro_inspectFile")} on one shows its lines: a `pattern` reads them (a regular expression, its named groups the columns).");
        // (A folder whose only tables are of a database has a book too: the answer said the tables were "in the draft",
        // and gave none. Soro-Lab r82.)
        if (kinds.Count == 0 && drafted.Count == 0) return sb.ToString().TrimEnd();
        draftOut = draft;
        string firstTable = timed.Count > 1 ? "all" : names.Count > 0 ? names[0] : "TABLE";
        sb.AppendLine();
        sb.AppendLine((byCommand ? root.FullName.StartsWith(MadeFiles.Root, Workbook.PathComparison) ? "A book to start from (written to a .soro file beside the archive; change the names). " : $"A book to start from (soro new \"{root.FullName.Replace('\\', '/')}\" writes it beside the folder; change the names). " : "A book to start from (soro_proposeBook with it as `text`; change the names). ") + checkedSaid);
        sb.AppendLine(byCommand
            ? $"Then soro query BOOK.soro \"{firstTable} overview\". What a file's own description says more (its first lines, the kinds of its lines, what looks like a secret): soro inspect on the file or its pattern."
            : $"Then `{firstTable} overview`. What a file's own description says more (its first lines, the kinds of its lines, what looks like a secret): soro_inspectFile on the file or its pattern.");
        sb.AppendLine();
        sb.AppendLine("```soro");
        sb.Append(draft);
        sb.Append("```");
        return sb.ToString();
    }

    // Two paths written as one, `C:\Windows\INFC:\Users\me\x.jsonl` (two lines pasted without the break between): a
    // drive named again inside the path. Said, with the two. DESIGN.md §11.165.
    static string TwoPaths(string path) =>
        Regex.Match(path, @"(?<=^[A-Za-z]:[\\/].*?)[A-Za-z]:[\\/]") is { Success: true } second
            ? $" It names a drive twice: two paths written as one? Ask of each: {path[..second.Index]} and {path[second.Index..]}" : Nearby(path);

    // (What is there, of the nearest folder that is: a path mistyped by one name, `…\nvtopps\ps`, was answered "No file
    // at" alone, and what its folder held was looked for outside Soro. The names nearest to the one not found first.
    // Soro-Lab r74.)
    static string Nearby(string path)
    {
        string? full;
        try { full = Path.GetFullPath(path); } catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return ""; }
        string missing = Path.GetFileName(full.TrimEnd('\\', '/'));
        string? folder = Path.GetDirectoryName(full.TrimEnd('\\', '/'));
        while (folder != null && !Directory.Exists(folder)) { missing = Path.GetFileName(folder); folder = Path.GetDirectoryName(folder); }
        if (folder == null) return "";
        string[] there;
        try { there = [.. Directory.EnumerateFileSystemEntries(folder).Select(e => Path.GetFileName(e) + (Directory.Exists(e) ? "/" : "")).Take(1000)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
        if (there.Length == 0) return $" {folder} is there, and holds nothing.";
        var near = there.OrderBy(n => Apart(n.TrimEnd('/'), missing)).ThenBy(n => n, StringComparer.OrdinalIgnoreCase).Take(12).ToList();
        return $" {folder} is there, and holds {there.Length:#,0}{(there.Length == 1000 ? "+" : "")} (the nearest to '{missing}' first): {string.Join(", ", near)}{(there.Length > near.Count ? ", …" : "")}";
    }

    // How far apart two names are: the edits from one to the other, case aside.
    static int Apart(string a, string b)
    {
        a = a.ToLowerInvariant(); b = b.ToLowerInvariant();
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0]; row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }
        return row[b.Length];
    }

    // A draft with lines of how the whole book is (`  zone +09:00`, each ended) under its `book`: the line `book` is
    // put first when it has none yet (its title is given it when the draft is done: Titled).
    static string UnderBook(string draft, string lines) =>
        draft.StartsWith("book\n", StringComparison.Ordinal) ? "book\n" + lines + draft[5..] : "book\n" + lines + "\n" + draft;

    // The draft with the title of its book.
    static string Titled(string title, string draft) =>
        draft.StartsWith("book\n", StringComparison.Ordinal) ? $"book {Lexer.Literal(title)}\n{draft[5..]}" : $"book {Lexer.Literal(title)}\n\n{draft}";

    /// <summary>Whether a path is read as a folder: one, or a zip, or a folder in a zip.</summary>
    public static bool AsFolder(string path) => Directory.Exists(path)
        || path.IndexOfAny(['*', '?']) < 0 && Packed.Into(Path.GetFullPath(path)) is { } packed && Packed.IsZip(packed.Archive.Name)
            && (packed.Inside.Length == 0 || Packed.Files(packed.Archive, packed.Inside).Length != 1);

    /// <summary>A book to start from for a folder (its draft, the same as `soro_inspectFile` gives) or for one file (the
    /// start its description gives), to be written at <paramref name="bookPath"/>: what it reads named from there. Null
    /// when nothing in it can be read as a table, with what was said of it. For one without an AI: `soro new`, and New
    /// Book in VS Code on a folder. Soro-Lab roadmap E4. DESIGN.md §11.233.</summary>
    public static (string? Text, string Said) NewBook(string path, string bookPath)
    {
        string bookDir = Path.GetDirectoryName(Path.GetFullPath(bookPath))!;
        string Rel(string full) => Path.GetRelativePath(bookDir, full).Replace('\\', '/');
        string title = Path.GetFileNameWithoutExtension(bookPath);
        if (Directory.Exists(path))
        {
            var full = Path.GetFullPath(path).TrimEnd('\\', '/');
            string said = Folder(full, null, true, out var draft);
            if (draft == null) return (null, said);
            draft = draft.Replace($"\"{Workbook.Portable(full)}\"", $"\"{Rel(full)}\"");
            return (Titled(title, draft).ReplaceLineEndings("\n"), said);
        }
        // (A zip, or a folder in one: a folder, as it is described. What a customer sends is one of these: `soro new
        // case.zip` said that nothing in it was read as a table, under the book `soro inspect` gives for it.)
        if (path.IndexOfAny(['*', '?']) < 0 && Packed.Into(Path.GetFullPath(path)) is { } packed && Packed.IsZip(packed.Archive.Name))
        {
            string said = Unpacked(path, packed.Archive, packed.Inside, true, out var draft);
            if (draft != null)
            {
                string shown = Path.Combine([packed.Archive.FullName, .. packed.Inside]).Replace('\\', '/');
                return (Titled(title, draft.Replace($"\"{shown}\"", $"\"{Rel(shown)}\"")).ReplaceLineEndings("\n"), said);
            }
            if (packed.Inside.Length == 0 || Packed.Files(packed.Archive, packed.Inside).Length != 1) return (null, said);
        }
        string of = Describe(path, true).Replace("\r\n", "\n");
        var lines = of.Split('\n');
        int at = Array.FindIndex(lines, l => l.StartsWith("table <name> from ", StringComparison.Ordinal));
        if (at < 0) return (null, of);
        var text = new StringBuilder($"book {Lexer.Literal(title)}\n\n");
        // (A name of the words of the file's name, as a folder's tables have.)
        var words = Regex.Matches(Path.GetFileNameWithoutExtension(Path.GetFileName(path).Replace("*", " ")), @"\p{L}[\p{L}\p{Nd}]*").Select(m => m.Value.ToLowerInvariant()).Where(w => w is not ("log" or "logs" or "txt")).Take(2).ToList();
        string name = words.Count > 0 ? string.Join("_", words) : "t";
        if (BookParser.MarginWords.Contains(name) || name is "empty" or "true" or "false") name += "s";
        text.AppendLine($"table {name} from \"{Rel(Path.GetFullPath(path))}\"");
        // (What its description says to keep out of what is shown, the book to start from does.)
        if (of.Contains(" seem to hold ", StringComparison.Ordinal) && of.Contains("`mask secrets`", StringComparison.Ordinal)) text.AppendLine("  mask secrets");
        foreach (var l in lines.Skip(at + 1).TakeWhile(l => l.Trim().Length > 0).Where(l => !Regex.IsMatch(l, @"<[^<>]+>") && !l.TrimStart().StartsWith("// read so", StringComparison.Ordinal)))
            text.AppendLine(l.TrimEnd());
        int pair = Array.FindIndex(lines, l => l.StartsWith("pair <begun> from <name>", StringComparison.Ordinal));
        if (pair >= 0)
        {
            text.AppendLine();
            text.AppendLine($"pair {name}_pair from {name}");
            foreach (var l in lines.Skip(pair + 1).TakeWhile(l => l.StartsWith("  ", StringComparison.Ordinal) && !l.TrimStart().StartsWith("//", StringComparison.Ordinal))) text.AppendLine(l.TrimEnd());
        }
        return (text.ToString().ReplaceLineEndings("\n"), of);
    }

    public static string Describe(string path) => Describe(path, false);

    /// <summary>What a file, a folder or a pattern of files holds. byCommand: said to one at a command line, its next
    /// steps the commands of `soro`, not the tools of the MCP server.</summary>
    public static string Describe(string path, bool byCommand)
    {
        string said = Described(path, byCommand);
        // (Of one file, who holds it open now: after what it holds. The folder says it of its files itself.)
        if (path.IndexOfAny(['*', '?']) < 0 && !Directory.Exists(path) && File.Exists(path) && HeldOpen.Of([Path.GetFullPath(path)]) is { Count: > 0 } holders)
            said += $"\n{Path.GetFileName(path)} is open in a program now: {HeldOpen.Said(holders)}. {HeldOpen.Means}";
        return said;
    }

    static string Described(string path, bool byCommand)
    {
        if (Directory.Exists(path)) return Folder(path, null, byCommand, out _);
        if (path.IndexOfAny(['*', '?']) < 0 && Packed.Into(Path.GetFullPath(path)) is { } packed) return Unpacked(path, packed.Archive, packed.Inside, byCommand);
        if (!File.Exists(path) && Several(path) is { } several) return several;
        if (!File.Exists(path)) return $"No file at {path}.{TwoPaths(path)}";
        // (By its whole path from here on: a name alone, `soro inspect app.log` where the log is, has no folder to
        // look beside it in, and a log written as text was answered "The path is empty".)
        path = Path.GetFullPath(path);
        var name = Path.GetFileName(path);
        // (Bytes that are no text: said in a line, not read as columns at fixed places, 81 KB of it given back.)
        if (Binary(path)) return $"{name} is no text (a binary file): Soro reads CSV, TSV, rows of JSON, logs written as text and texts of columns at fixed places. Leave it out, or export what it holds to one of those.";
        // A log whose lines mostly start with a time, with something after the time that is not an object of JSON
        // (`10:00:01.100 #0001 GET …`, the headers and bodies of answers between): a text, though some lines hold JSON.
        // Not the log of a robot, where a time and a level stand before each object.
        // (Not of a file named as a table of fields, where a time and a comma begin a row of them. And of a file of any
        // other name, a log too when its lines begin as one written another way does: `app.log.bak` was read as fields.)
        bool fields = Path.GetExtension(path).ToLowerInvariant() is ".csv" or ".tsv" or ".tab";
        if (!fields && (PatternRows.LooksLikeTextLog(path) || !JsonRows.Is(path) && PatternRows.Guessed(path).Format != null) && AsText(path, name) is { } log) return log;
        List<string[]> rows;
        List<int> starts;
        int total;
        string asRows = path;
        try { (rows, starts, total) = Sample(asRows = JsonRows.Data(path)); }
        catch (InvalidDataException e) { return AsText(path, name) ?? (Path.GetExtension(path).ToLowerInvariant() is ".json" or ".jsonl" or ".ndjson" ? e.Message : AsLines(path, name)); }
        // A text of one column whose lines begin with a time: a log written as text, to be read by a pattern.
        if (rows.Count > 0 && rows[0].Length == 1 && AsText(path, name) is { } text) return text;
        // Rows of JSON among many lines that are not (a log of requests that writes the bodies of some answers): a text.
        if (rows.Count > 1 && Array.IndexOf(rows[0], "_line") is >= 0 and var other && rows.Skip(1).Count(r => other < r.Length && r[other].Trim().Length > 0) * 2 > rows.Count - 1
            && AsText(path, name) is { } mostlyText) return mostlyText;
        // Columns at fixed places (a report printed as text): cut where Soro would cut, and looked at as those rows.
        int[]? widths = null;
        if (rows.Count > 0 && rows[0].Length == 1 && FixedRows.Guess(path) is { Fixed: true } guess)
        {
            widths = guess.Widths;
            (rows, starts, total) = Sample(asRows = FixedRows.Csv(path, widths));
        }
        if (rows.Count == 0) return $"{name} is empty: its first line must name the columns.";

        var header = rows[0].Select(h => h.Trim()).ToArray();
        var data = rows.Skip(1).ToList();
        // The line each row is said by: the one a book that reads the file names it by (`history.jsonl:1522`). Of rows of
        // JSON, the line of the file the row was read from (no line of names stands over them: a row was said one line
        // below itself); of a sheet of Excel, its row of the sheet; of the others, the line it starts on, the line of names 1.
        bool headless = JsonRows.Is(path) && asRows != path && widths == null;
        var laid = asRows != path ? JsonRows.Laid(asRows) : null;
        var sheetLaid = Sheets.Laid(path);
        int[] lineOf = [.. starts.Skip(1).Select(s => sheetLaid != null ? sheetLaid.Row(s) : laid != null ? laid.Place(s) : headless ? s : s + 1)];
        // (Many columns are said in short past the first ones: the answer is read whole by whoever asked.)
        const int MostColumns = 60;
        var sb = new StringBuilder();
        sb.AppendLine($"{name}: {total:N0} rows, {header.Length} columns" + (data.Count < total ? $" (what follows is of the first {data.Count:N0})" : "") + (widths != null ? $" (a text of columns at fixed places, cut as `widths {string.Join(", ", widths)}` would; check it against the file: a kanji takes two places)" : ""));

        // (Settings, what a tool found of a machine: one object, each value in it a row. DESIGN.md §11.392.)
        bool oneObject = JsonRows.IsOneObject(path);
        if (oneObject) sb.AppendLine("  one object of JSON over several lines: a row for each value in it, where it stands (path), its key and the value; a value is asked for by either (`first(NAME where path = \"…\").value`), and `at` is the line it is written on");

        var twice = header.GroupBy(h => h).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (twice.Count > 0) sb.AppendLine($"  ! two columns share the name {string.Join(", ", twice)}: a table cannot read this file until they differ");
        var blank = header.Count(h => h.Length == 0);
        if (blank > 0) sb.AppendLine($"  ! {blank} column(s) have no name");
        var notNames = header.Where(h => h.Length > 0 && !Lexer.IsName(h)).ToList();
        if (notNames.Count > 0) sb.AppendLine($"  ! not usable as names in a formula (letters, digits and _ only): {string.Join(", ", notNames)}. Each is given a name under the table, `col NAME from \"…\"` (the start below writes them)");
        // The name each column is spoken of by: its own, or one made of it (`長さ(cm)`: 長さ, and cm its unit).
        var spoken = new string[header.Length];
        var unitOf = new string?[header.Length];
        var ownUnits = new List<string>();
        for (int i = 0; i < header.Length; i++)
        {
            if (header[i].Length == 0 || Lexer.IsName(header[i])) { spoken[i] = header[i]; continue; }
            var (made, unit) = NameOf(header[i]);
            while (header.Contains(made) || spoken.Take(i).Contains(made)) made += "_";
            (spoken[i], unitOf[i]) = (made, unit);
        }
        var wide = data.Select((r, i) => (r, line: lineOf[i])).Where(x => x.r.Length > header.Length).Select(x => x.line).ToList();
        if (wide.Count > 0) sb.AppendLine($"  ! more fields than columns on line {Lines(wide)}");
        foreach (var apartLine in ApartInRow(header, data, lineOf)) sb.AppendLine(apartLine);
        foreach (var kindLine in KindsBy(header, data)) sb.AppendLine(kindLine);

        var skeleton = new List<string>();
        string? key = null;
        bool timed = false;
        string? counted = null;
        int? timeColumn = null;
        List<int> partly = [], repeated = [];
        // (What kind of row each is, by a column every row fills with few shapes of text (a message, `…の実行が終了しました。`):
        // a column only some rows fill is told by it, as one kind of row's. DESIGN.md §11.114.)
        var kindsOfRows = Enumerable.Range(0, Math.Min(header.Length, MostColumns))
            .Where(d => Lexer.IsName(header[d]) && data.All(r => d < r.Length && r[d].Trim().Length > 0))
            .Select(d => (Column: d, Shapes: data.Select(r => Workbook.Shape(r[d].Trim())).ToArray()))
            .Where(k => k.Shapes.Distinct().Count() is >= 2 and <= 12).ToList();
        // Columns that are one name but for a number, eight or more, nearly all their cells empty (the items of a list few
        // rows hold, a column for each part of each: `pastedContents__1_id` to `pastedContents__20_content`): said as
        // one, by the first of each part, and hidden in the start. Seventy of them were seventy descriptions, each with
        // what was pasted for an example, and eighteen lines of the start. DESIGN.md §11.165.
        static string Numberless(string name) => Regex.Replace(name, @"\d+", "*");
        var families = new Dictionary<int, List<int>>();
        foreach (var alike in Enumerable.Range(0, header.Length).Where(i => Lexer.IsName(header[i]) && header[i].Any(char.IsAsciiDigit))
            .GroupBy(i => Numberless(header[i])[..(Numberless(header[i]).IndexOf('*') + 1)]).Select(g => g.ToList()).Where(g => g.Count >= 8))
            if (alike.Sum(i => (long)data.Count(r => i < r.Length && r[i].Trim().Length > 0)) * 10 <= (long)alike.Count * data.Count) families[alike[0]] = alike;
        var inFamily = families.Values.SelectMany(f => f).ToHashSet();
        var hides = new List<string>();
        // (Of many rows, a column fewer than one in a hundred fill is named, not described: of a log of 18 kinds of row,
        // 933 columns, most of them of four rows, were told one by one. One that may hold a secret is told all the same;
        // and it is still one a row may begin or end something by. DESIGN.md §11.238.)
        var rare = new List<string>();
        int described = 0;
        for (int c = 0; c < header.Length; c++)
        {
            if (inFamily.Contains(c) && !families.ContainsKey(c)) continue;
            if (data.Count >= 200 && !families.ContainsKey(c) && Lexer.IsName(header[c]))
            {
                int n = data.Count(r => c < r.Length && r[c].Trim().Length > 0);
                if (n * 100 < data.Count && !data.Any(r => c < r.Length && (Workbook.SecretIn(r[c].Trim()) ?? Workbook.SecretNamed(header[c], r[c].Trim())) != null))
                {
                    rare.Add(header[c]);
                    if (n > 0) partly.Add(c);
                    continue;
                }
            }
            if (described++ == MostColumns)
            {
                sb.AppendLine();
                var rest = TextReport.Folded([.. Enumerable.Range(c, header.Length - c).Where(i => !inFamily.Contains(i) || families.ContainsKey(i) || i == c).Select(i => header[i])]);
                sb.AppendLine($"… {header.Length - c} more columns: {string.Join(", ", rest.Take(80))}{(rest.Count > 80 ? ", …" : "")}");
                break;
            }
            if (families.TryGetValue(c, out var family))
            {
                var names = family.Select(i => header[i]).ToList();
                int filling = data.Count(r => family.Any(i => i < r.Length && r[i].Trim().Length > 0));
                sb.AppendLine();
                sb.AppendLine($"{string.Join(", ", TextReport.Folded(names))}: one name but for a number, and nearly all empty: {filling:N0} of {data.Count:N0} rows fill any of them (the items of a list few rows hold, a column for each part of each). The first of each:");
                foreach (int first in family.GroupBy(i => Numberless(header[i])).Select(g => g.First()))
                {
                    var held = data.Where(r => first < r.Length && r[first].Trim().Length > 0).Select(r => r[first].Trim()).ToList();
                    sb.AppendLine($"  {header[first]}: {held.GroupBy(KindOf).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? "empty"}, {held.Count:N0} filled" + (held.Count > 0 ? $", like: {Short(Workbook.WithoutSecrets(held[0], header[first]))}" : ""));
                }
                var secrets = family.SelectMany(i => data.Select((r, n) => (Column: i, Line: lineOf[n], Kind: i < r.Length ? Workbook.SecretIn(r[i].Trim()) ?? Workbook.SecretNamed(header[i], r[i].Trim()) : null))).Where(x => x.Kind != null).ToList();
                if (secrets.Count > 0) sb.AppendLine($"  ! {secrets.Count} cells seem to hold {secrets[0].Kind} (the first: {header[secrets[0].Column]}, line {secrets[0].Line}): keep them out of what is shown with `mask secrets` under the table, and tell the user");
                string stem = names[0];
                foreach (var one in names) { int n = 0; while (n < Math.Min(stem.Length, one.Length) && stem[n] == one[n]) n++; stem = stem[..n]; }
                stem = stem.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
                if (stem.Length > 0 && !Enumerable.Range(0, header.Length).Any(i => !family.Contains(i) && header[i].StartsWith(stem, StringComparison.Ordinal)))
                {
                    hides.Add($"  hide {stem}*");
                    hides.Add($"  // {stem}*: {names.Count} columns, nearly all empty, not shown: a formula reads them all the same (without the line above, they are shown)");
                }
                continue;
            }
            var cells = data.Select((r, i) => (Text: c < r.Length ? r[c].Trim() : "", Line: lineOf[i])).ToList();
            var filled = cells.Where(x => x.Text.Length > 0).ToList();
            int empty = cells.Count - filled.Count;
            var distinct = filled.Select(x => x.Text).Distinct().ToList();

            // (A column whose name makes its cells secrets, `password`, `api_key`, `sessionId`: said by its name, how
            // many and where, and nothing of what it holds: no value, no range, and no part in what is drafted of the
            // rows. Its passwords were listed as its values. Soro-Lab r146, DESIGN.md §11.533.)
            var byName = filled.Select(x => (x.Line, Kind: Workbook.SecretNamed(header[c], x.Text))).Where(x => x.Kind != null).ToList();
            if (byName.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"{header[c]}: text{(empty > 0 ? $", {empty:N0} empty" : "")}{(distinct.Count == filled.Count && empty == 0 && data.Count > 1 ? ", all different" : $", {distinct.Count:N0} different")}");
                sb.AppendLine($"  ! {byName.Count:N0} cells seem to hold {byName[0].Kind}, by the name of the column (the first: line {byName[0].Line}): not shown here; keep them out of what is shown with `mask secrets` (or `mask {header[c]}`) under the table, and tell the user");
                continue;
            }

            var kinds = filled.GroupBy(x => KindOf(x.Text)).OrderByDescending(g => g.Count()).ToList();
            var main = kinds.Count == 0 ? "text" : kinds[0].Key;
            string? unix = null;
            // A column is of a kind when nearly all of it is; the rest are the cells to look at.
            bool mostly = kinds.Count > 1 && main != "text" && kinds[0].Count() >= filled.Count * 0.9;
            if (kinds.Count > 1 && !mostly) main = "text";
            // (Days and moments together, as a sheet of Excel writes a column of days where some have a time: moments, said
            // so by a line, which reads the days as their midnights. Lengths of time, `1:30:00`, `1d 12:00:00`: said so too.
            // Without the line the column is text, as before. DESIGN.md §11.228.)
            // (Days with some moments among them are no times a log's rows are at: the table keeps its key.)
            bool days = main == "text" && kinds.Count == 2 && kinds.All(k => k.Key is "date" or "datetime");
            if (days) main = "datetime";
            else if (main == "text" && filled.Count > 0 && filled.All(x => Workbook.TrySpan(x.Text, out _))) main = "timespan";
            // (Times, or days, written another way than Soro reads one, every cell alike: said, with the type that reads
            // them, how in quotes after it. They were text, and a second column was made of each. DESIGN.md §11.286.)
            var written = main == "text" && filled.Count > 0 ? WrittenWay([.. filled.Select(x => x.Text)]) : null;

            sb.AppendLine();
            sb.Append($"{header[c]}: {main}");
            // (Where, when they are few: "3回目(s): 1 empty" did not say which row, and the file was read by eye to find
            // it. Soro-Lab F0036.)
            if (empty > 0) sb.Append($", {empty} empty" + (empty <= 5 && filled.Count > 0 ? $" ({(empty == 1 ? "line" : "lines")} {Lines([.. cells.Where(x => x.Text.Length == 0).Select(x => x.Line)])})" : ""));
            if (filled.Count > 0 && distinct.Count == filled.Count && empty == 0 && data.Count > 1) sb.Append(", all different");
            sb.AppendLine();

            if (mostly)
            {
                var odd = kinds.Skip(1).SelectMany(g => g).OrderBy(x => x.Line).ToList();
                sb.AppendLine($"  ! {odd.Count} cells are not {main}: {string.Join(", ", odd.Take(5).Select(x => $"'{x.Text}' (line {x.Line})"))}{(odd.Count > 5 ? ", …" : "")}");
            }

            if (main == "number")
            {
                var numbers = filled.Where(x => KindOf(x.Text) == "number").Select(x => decimal.Parse(x.Text, NumberStyles.Number, CultureInfo.InvariantCulture)).ToList();
                bool whole = numbers.All(n => n == decimal.Truncate(n));
                sb.AppendLine($"  {(whole ? "whole numbers" : "numbers")} from {numbers.Min():#,0.####} to {numbers.Max():#,0.####}");
                // Every one of them a moment of 2000 to 2100 counted from 1970 (Unix time), in seconds or in milliseconds:
                // said, with the type that reads it as the times it is. (13 digits were "whole numbers, all different",
                // and the book made them times with the hours of its machine written in. DESIGN.md §11.165.)
                const decimal From = 946_684_800m, To = 4_102_444_800m;
                // (In microseconds too, 16 figures: a driver's telemetry keeps its times so, and they were said to be
                // numbers Excel rounds. Not of a column named as an id, `subsystemId`, `user_id`: a code of ten figures
                // is no time because it falls in the years. Soro-Lab r73, DESIGN.md §11.318.)
                bool named = Regex.IsMatch(header[c], @"(?:^|[a-z_\-\s])(?:id|ID|Id)s?$|^(?:id|ID|Id)s?$");
                long found = numbers.Count == 0 || named ? 0 : new[] { TimeSpan.TicksPerSecond, TimeSpan.TicksPerMillisecond, TimeSpan.TicksPerMicrosecond }
                    .FirstOrDefault(u => numbers.All(n => n * u >= From * TimeSpan.TicksPerSecond && n * u < To * TimeSpan.TicksPerSecond));
                long? per = found == 0 ? null : found;
                unix = per is { } unit ? Workbook.Way(unit) : null;
                if (per is { } by)
                {
                    DateTime At(decimal n) => new DateTime(1970, 1, 1).AddTicks((long)(n * by));
                    sb.AppendLine($"  they look like times counted from 1970-01-01 00:00 UTC, in {Workbook.Counted(by)} (Unix time): {Workbook.DateTimeText(At(numbers.Min()))} to {Workbook.DateTimeText(At(numbers.Max()))} UTC. `col {header[c]} : datetime {unix}` reads them as times");
                }
            }
            else if (main is "date" or "yearMonth" or "datetime")
            {
                // (The earliest and the latest, by when they are: as texts, `2027/03/02 9:59:05` came after `2027/03/02
                // 10:23:45`, and of days written 2027/1/5 and 2027/10/1 the first was the later.)
                static DateTime When(string text) => Workbook.TryDateTime(text, out var at) ? at : Workbook.TryDate(text, out var day) ? day.ToDateTime(default)
                    : Workbook.TryMonth(text, out var month) ? new DateTime(month.Year, month.Month, 1) : DateTime.MaxValue;
                var placed = filled.Where(x => When(x.Text) != DateTime.MaxValue).ToList();
                if (placed.Count == 0) placed = filled;
                sb.AppendLine($"  from {placed.MinBy(x => (When(x.Text), x.Text))!.Text} to {placed.MaxBy(x => (When(x.Text), x.Text))!.Text}");
            }
            else if (written is var (ofKind, way, otherWay))
            {
                string eg = filled[0].Text;
                string read = ofKind == "date" ? DateOnly.ParseExact(eg.Trim(), way, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : PatternRows.Stamped(eg, way, default);
                sb.AppendLine($"  they look like {(ofKind == "date" ? "days" : "times")} written as \"{way}\" ('{eg}' is {read}): `col {(Lexer.IsName(header[c]) ? header[c] : spoken[c])} : {ofKind} \"{way}\"` reads them as {(ofKind == "date" ? "days" : "times")}"
                    + (otherWay != null ? $" (the month first; if the day stands first, \"{otherWay}\": no cell tells which)" : ""));
            }
            else if (distinct.Count is > 0 and <= 12)
            {
                sb.AppendLine($"  values: {string.Join(", ", filled.GroupBy(x => x.Text).Select(g => $"{Short(g.Key)} ×{g.Count()}"))}");
            }
            else if (distinct.Count > 0)
            {
                sb.AppendLine($"  {distinct.Count} different values, like: {string.Join(", ", distinct.Take(5).Select(Short))}");
            }
            // (A column some rows fill: the kind of row it is of, when the others never are of it. Then a row is told by it,
            // not by the words of a message, which are in the language of the machine that wrote it.)
            if (empty > 0 && filled.Count > 0 && Lexer.IsName(header[c]))
            {
                var has = cells.Select(x => x.Text.Length > 0).ToArray();
                foreach (var (d, shapes) in kindsOfRows)
                {
                    if (d == c) continue;
                    var of = shapes.Where((_, i) => has[i]).Distinct().ToList();
                    if (of.Count > 3 || shapes.Where((_, i) => !has[i]).Any(of.Contains)) continue;
                    var like = of.Select(s => data[Array.FindIndex(shapes, x => x == s)][d].Trim()).Select(t => $"\"{Workbook.WithoutSecrets(t, header[d])}\"");
                    sb.AppendLine($"  filled on the rows whose {header[d]} is like {string.Join(" or ", like)} ({filled.Count} of {data.Count}), and on no other: those rows are `where {header[c]} is not empty`, in whatever language the {header[d]} is written");
                    break;
                }
            }
            if (filled.Any(x => x.Text.Length > 1 && x.Text[0] == '0' && char.IsAsciiDigit(x.Text[1]) && Workbook.TryNumber(x.Text, out _)))
                sb.AppendLine("  codes that start with 0: kept as text, so 007 stays 007");
            // (An id of 16 digits or more is a number to the book, exact there, and rounded by Excel to 15. Said here, where
            // the book is not yet written: `: text` keeps it as it is everywhere. Not made text without being said: a
            // time in nanoseconds is as long, and is calculated with. DESIGN.md §11.194.)
            if (main == "number" && unix == null && filled.FirstOrDefault(x => Workbook.TryNumber(x.Text, out var v) && Workbook.PastExcelDigits(v)) is { Text: { Length: > 0 } pastExcel })
                sb.AppendLine($"  numbers of more than 15 digits ({pastExcel}): Excel keeps 15, so a workbook shows them rounded; if they are ids, `col {header[c]} : text` keeps them as written");

            // What looks like a secret (a token, a password written out): said by kind and line, never shown.
            var secret = filled.Select(x => (x.Line, Kind: Workbook.SecretIn(x.Text))).Where(x => x.Kind != null).ToList();
            if (secret.Count > 0) sb.AppendLine($"  ! {secret.Count} cells seem to hold {secret[0].Kind} (the first: line {secret[0].Line}): keep them out of what is shown with `mask secrets` (or `mask {header[c]}`) under the table, and tell the user");
            // Arrays of objects (the parts of a message, the items of an order): a row of each item, by `each`. DESIGN.md §11.240.
            if (main == "text" && Lexer.IsName(header[c]) && filled.Count(x => x.Text.StartsWith("[{", StringComparison.Ordinal)) * 2 > filled.Count && ItemKeys(filled.Select(x => x.Text)) is { Count: > 0 } itemKeys)
                sb.AppendLine($"  arrays of objects: `each {header[c]}` under the table makes a row of each item, the rest of its row with it, the item's keys columns: {string.Join(", ", itemKeys.Take(10).Select(k => $"{header[c]}_{k}"))}{(itemKeys.Count > 10 ? ", …" : "")}");
            // A space of another kind (no-break, full-width) in its cells: it looks like a space, and is none to `=`.
            foreach (var spaced in filled.Where(x => AnySpace.Holds(x.Text)).GroupBy(x => x.Text[AnySpace.First(x.Text)]).OrderByDescending(g => g.Count()))
                sb.AppendLine(LogShapes.SpacesSaid(spaced.Key, spaced.Count(), spaced.Count() == 1 ? "cell" : "cells", $"line {spaced.First().Line}", LogShapes.SpaceShown(spaced.First().Text, AnySpace.First(spaced.First().Text))));

            bool times = written is { Kind: "datetime" };
            if (main == "datetime" && !days || unix != null || times) timed = true;
            if (unix != null) counted ??= header[c];
            // (For what its rows begin and end: see Paired.)
            if (Lexer.IsName(header[c]))
            {
                if ((main == "datetime" && !days || unix != null || times) && empty == 0) timeColumn ??= c;
                if (empty > 0 && filled.Count > 0) partly.Add(c);
                else if (empty == 0 && main == "text" && written == null && distinct.Count > 1 && distinct.Count < filled.Count) repeated.Add(c);
            }
            // A key is a name: a date that happens not to repeat yet is not one.
            if (key == null && main == "text" && written == null && filled.Count > 0 && distinct.Count == filled.Count && empty == 0 && Lexer.IsName(header[c])) key = header[c];
            string? typed = written is var (kindWritten, how, _) ? $"{kindWritten} \"{how}\"" : null;
            if (Lexer.IsName(header[c]))
            {
                if (unix != null) skeleton.Add($"  col {header[c]} : datetime {unix}");
                else if (typed != null) skeleton.Add($"  col {header[c]} : {typed}");
                else if (main == "number") skeleton.Add($"  col {header[c]} : <unit, or int / number>");
                else if (main is "date" or "yearMonth" or "datetime" or "timespan") skeleton.Add($"  col {header[c]} : {main}");
            }
            else if (header[c].Length > 0)
            {
                // (A column whose name a formula cannot write: named, with the unit its name says where it is one.)
                string from = $"  col {spoken[c]} from {Lexer.Literal(header[c])}";
                // (A unit Soro does not know by itself is said at the margin, over the table: `unit 円`.)
                if (unix == null && typed == null && main == "number" && unitOf[c] is { } says && Soro.Unit.TryParse(says, out var said))
                    foreach (var (part, _) in said.Parts)
                        if (!Workbook.UnitKnown(part) && !ownUnits.Contains(part)) ownUnits.Add(part);
                skeleton.Add(unix != null ? $"{from} : datetime {unix}"
                    : typed != null ? $"{from} : {typed}"
                    : main == "number" ? $"{from} : {unitOf[c] ?? "<unit, or int / number>"}"
                    : main is "date" or "yearMonth" or "datetime" or "timespan" ? $"{from} : {main}" : from);
            }
        }

        if (rare.Count > 0)
        {
            var named = TextReport.Folded(rare);
            sb.AppendLine();
            sb.AppendLine($"{rare.Count:#,0} columns fewer than 1% of the rows fill, not described: {string.Join(", ", named.Take(40))}{(named.Count > 40 ? $", … ({named.Count - 40:#,0} more)" : "")}");
        }
        sb.AppendLine();
        sb.AppendLine("A start for the book (a column without a line keeps the type found above):");
        foreach (var unit in ownUnits) sb.AppendLine($"unit {unit}");
        sb.AppendLine($"table <name> from {Syntax.Lexer.Literal(name)}");
        if (widths != null) sb.AppendLine($"  widths {string.Join(", ", widths)}");
        // (Not of a log: rows of JSON, or rows each at a moment, are events, and any value of them may come again. A
        // column that happens to have no value twice in what was read is no name of a row.)
        if (oneObject) key = null;
        if (key != null && (timed || JsonRows.Is(path))) { sb.AppendLine($"  // no key: the rows are events (a log), and a value may come again"); key = null; }
        if (key != null) sb.AppendLine($"  key {key}");
        foreach (var line in skeleton) sb.AppendLine(line);
        foreach (var line in hides) sb.AppendLine(line);
        if (counted != null) sb.AppendLine($"  // {counted} is counted from UTC: `zone local` under `book` (or `zone +09:00`) tells its times by that clock; without one, by UTC's");
        if (timeColumn is { } time && Paired(header, data, partly, repeated) is var (begins, ends, joins, begun, ended))
        {
            // (After an empty line: no part of the start two files are compared by. One file of a day may end all it began.)
            sb.AppendLine();
            sb.AppendLine($"Its rows begin and end something: a row with {header[begins]} begins, a row with {header[ends]} ends, and {header[joins]} joins the two ({begun:#,0} begun in this file, {begun - ended:#,0} of them not ended). Each beginning with its end and how long it took, a row each:");
            sb.AppendLine($"pair <begun> from <name>");
            sb.AppendLine($"  by {header[joins]}");
            sb.AppendLine($"  time {header[time]}");
            sb.AppendLine($"  start began = {header[begins]} is not empty");
            sb.AppendLine($"  end ended = {header[ends]} is not empty");
            sb.AppendLine($"  col took = ended - began");
            sb.AppendLine($"  // not ended: `<begun> where ended is empty`. What came next in another table: `col following = first(OTHER where … after this.began).at`. The rows about them: `OTHER around <begun>.began within 30s`");
        }
        return sb.ToString().TrimEnd();
    }

    // The keys of the objects in arrays of JSON (of the first 50 cells that hold one), in the order they first come.
    static List<string> ItemKeys(IEnumerable<string> cells)
    {
        var keys = new List<string>();
        foreach (var cell in cells.Where(t => t.StartsWith("[{", StringComparison.Ordinal)).Take(50))
        {
            try
            {
                using var read = System.Text.Json.JsonDocument.Parse(cell);
                foreach (var item in read.RootElement.EnumerateArray())
                    if (item.ValueKind == System.Text.Json.JsonValueKind.Object)
                        foreach (var p in item.EnumerateObject())
                            if (Lexer.IsName(p.Name) && !keys.Contains(p.Name)) keys.Add(p.Name);
            }
            catch (System.Text.Json.JsonException) { }
        }
        return keys;
    }

    // Rows of several kinds, told by a column nearly every row fills with a few words (`type`: assistant, user, …), each
    // kind filling columns of its own that most rows leave empty: the kinds, and those columns of each. Of the column that
    // gives its kinds the most such columns. (Claude Code's log: 18 kinds by `type`, 933 columns, and which were whose was
    // not said. DESIGN.md §11.238.)
    static List<string> KindsBy(string[] header, List<string[]> data)
    {
        if (data.Count < 20) return [];
        bool Has(string[] r, int c) => c < r.Length && r[c].Trim().Length > 0;
        var fill = new int[header.Length];
        foreach (var r in data) for (int c = 0; c < header.Length; c++) if (Has(r, c)) fill[c]++;
        (int Column, List<(string Value, int Count, List<string> Own)> Kinds, int Own)? best = null;
        for (int d = 0; d < Math.Min(header.Length, 60); d++)
        {
            if (!Lexer.IsName(header[d]) || fill[d] < data.Count * 0.95) continue;
            var groups = data.Where(r => Has(r, d)).GroupBy(r => r[d].Trim()).ToList();
            if (groups.Count is < 2 or > 30 || groups.Any(g => KindOf(g.Key) != "text")) continue;
            var kinds = groups.Select(g =>
            {
                var rows = g.ToList();
                // (Its own: half its rows fill it, and fewer than one in ten of the others: not parentUuid, which assistant,
                // user and attachment fill alike.)
                int others = data.Count - rows.Count;
                var own = Enumerable.Range(0, header.Length).Where(c => c != d && fill[c] * 2 < data.Count && rows.Count(r => Has(r, c)) is var mine
                    && mine * 2 >= rows.Count && (fill[c] - mine) * 10 < Math.Max(others, 1)).Select(c => header[c]).ToList();
                return (Value: g.Key, Count: rows.Count, Own: own);
            }).OrderByDescending(k => k.Count).ToList();
            int owning = kinds.Count(k => k.Own.Count > 0), all = kinds.Sum(k => k.Own.Count);
            if (owning >= 2 && (best == null || all > best.Value.Own)) best = (d, kinds, all);
        }
        if (best is not { } chosen) return [];
        var (column, found, _) = chosen;
        string name = header[column];
        var lines = new List<string> { "", $"Rows of {found.Count} kinds by {name}, each filling columns of its own (a table of one kind: `where {name} = {Lexer.Literal(found[0].Value)}` under it; the columns below are of all the rows):" };
        foreach (var (value, count, own) in found.Take(12))
        {
            var named = TextReport.Folded(own);
            lines.Add($"  {value} ×{count:#,0}: {(named.Count == 0 ? "no columns of its own" : string.Join(", ", named.Take(8)) + (named.Count > 8 ? $", … ({own.Count:#,0} columns)" : ""))}");
        }
        if (found.Count > 12) lines.Add($"  … {found.Count - 12} more kinds: {string.Join(", ", found.Skip(12).Select(k => $"{k.Value} ×{k.Count:#,0}"))}");
        return lines;
    }

    // Whether the rows of a log begin and end something, a row each, with a column that joins the two (a job's start and
    // its end, by its id): a column only the rows that begin fill, one only the rows that end fill, and a column every
    // row fills whose value is another for each beginning, and the same on the row that ends it, later. Null: no such
    // three. (What is begun and not ended was the finding of three sessions running, each written as a pivot by the id
    // with a count of its ends, and a table of those with none. DESIGN.md §11.132.)
    static (int Begins, int Ends, int Joins, int Begun, int Ended)? Paired(string[] header, List<string[]> data, List<int> partly, List<int> repeated)
    {
        bool Has(int row, int c) => c < data[row].Length && data[row][c].Trim().Length > 0;
        foreach (int begins in partly)
        {
            var starts = Enumerable.Range(0, data.Count).Where(r => Has(r, begins)).ToList();
            if (starts.Count < 2) continue;
            foreach (int ends in partly)
            {
                if (ends == begins) continue;
                var stops = Enumerable.Range(0, data.Count).Where(r => Has(r, ends)).ToList();
                if (stops.Count == 0 || stops.Count > starts.Count || stops.Any(r => Has(r, begins))) continue;
                foreach (int joins in repeated)
                {
                    var begunAt = new Dictionary<string, int>();
                    if (!starts.All(r => begunAt.TryAdd(data[r][joins].Trim(), r))) continue;
                    var ended = new HashSet<string>();
                    if (stops.All(r => begunAt.TryGetValue(data[r][joins].Trim(), out int at) && at < r && ended.Add(data[r][joins].Trim())))
                        return (begins, ends, joins, starts.Count, stops.Count);
                }
            }
        }
        return null;
    }

    // Whether a file is bytes and no text: a NUL among its first bytes, and no mark of UTF-16 or UTF-32 before them.
    static bool Binary(string path)
    {
        var head = new byte[4096];
        int n;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1)) n = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        if (n >= 2 && (head[0] == 0xFF && head[1] == 0xFE || head[0] == 0xFE && head[1] == 0xFF)) return false;
        if (head.AsSpan(0, n).IndexOf((byte)0) < 0) return false;
        // (UTF-16 with no mark before it, as the file is read: its zeros every other byte. Of a product's setup logs, 45
        // of them so, all were "no text (a binary file)" with what truly was, "leave it out", and were left out. Taken for
        // text only where nearly all of what it reads as is letters, blanks and ends of lines, not the control characters
        // a file of bytes reads as. Soro-Lab r82.)
        var (encoding, _) = CsvFile.EncodingAndMark(head.AsSpan(0, n));
        if (encoding is not UnicodeEncoding) return true;
        string text = encoding.GetString(head, 0, n & ~1);
        int control = text.Count(c => c < ' ' && c is not ('\t' or '\r' or '\n') || c == '�');
        return control * 50 > text.Length;
    }

    internal static string KindOf(string text) =>
        Workbook.TryNumber(text, out _) && !(text.Length > 1 && text[0] == '0' && char.IsAsciiDigit(text[1])) ? "number"
        : Workbook.TryDate(text, out _) ? "date"
        : Workbook.TryMonth(text, out _) ? "yearMonth"
        : Workbook.TryDateTime(text, out _) ? "datetime"
        : text is "true" or "false" ? "true/false"
        : "text";

    // A value given as an example: what looks like a secret hidden, on one line, 80 letters of it. (What was pasted into a
    // prompt, a score or a file of code whole, was the example of its column: tens of KB of an answer.)
    /// <summary>
    /// A name for a column whose own a formula cannot write, and the unit its name says: `長さ(cm)` is 長さ and cm,
    /// `濃度 [mg/L]` is 濃度 and mg/L, `1回目(s)` is _1回目 and s, `unit price` is unit_price. The unit only where what
    /// stands in the brackets is written as one (`金額(税込)` would be one too: the start says it, and the book's
    /// writer keeps it or not). DESIGN.md §11.185.
    /// </summary>
    internal static (string Name, string? Unit) NameOf(string written)
    {
        string name = written, inBrackets = "";
        if (Regex.Match(written, @"^(.*?)\s*[\(（\[［]\s*([^()（）\[\]［］]+?)\s*[\)）\]］]$") is { Success: true } m && m.Groups[1].Length > 0)
            (name, inBrackets) = (m.Groups[1].Value, m.Groups[2].Value);
        name = Regex.Replace(name.Trim(), @"[^\p{L}\p{Nd}_]+", "_").Trim('_');
        if (name.Length == 0) name = "c";
        if (!Lexer.IsNameStart(name[0])) name = "_" + name;
        // (As Soro writes the unit: m/s^2 and m/s2 are m/s².)
        string unit = inBrackets.Replace("^", "").Replace(" ", "");
        return (name, unit.Length > 0 && Soro.Unit.TryParse(unit, out var read) && !read.IsNone ? read.ToString() : null);
    }

    static string Short(string text)
    {
        var one = Regex.Replace(Workbook.WithoutSecrets(text), @"\s*[\r\n]+\s*", " ⏎ ");
        return one.Length > 80 ? one[..80] + "…" : one;
    }

    /// <summary>
    /// A value far from the others of its row, among three columns or more of one name but for a number (`1回目(s)`,
    /// `2回目(s)`, `3回目(s)`: a measurement made over again): one of the row, where the others of it are close, and
    /// farther from them than five times as far as the values of a row commonly are apart. (A 15.13 beside 16.74 and
    /// 16.74 was within each column's least and most, and found by reading the file. Soro-Lab F0036.) Said, not
    /// taken out: whether it is a slip is the user's to say.
    /// </summary>
    static IEnumerable<string> ApartInRow(string[] header, List<string[]> data, int[] lineOf)
    {
        var groups = Enumerable.Range(0, header.Length).Where(i => header[i].Any(char.IsAsciiDigit))
            .GroupBy(i => Regex.Replace(header[i], @"\d+", "*")).Select(g => g.ToList()).Where(g => g.Count >= 3);
        foreach (var g in groups)
        {
            var rows = new List<(int Line, List<(int Column, double Value)> Values)>();
            bool numbers = true;
            for (int r = 0; r < data.Count && numbers; r++)
            {
                var values = new List<(int, double)>();
                foreach (int c in g)
                {
                    string text = c < data[r].Length ? data[r][c].Trim() : "";
                    if (text.Length == 0) continue;
                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) { numbers = false; break; }
                    values.Add((c, v));
                }
                if (values.Count >= 3) rows.Add((lineOf[r], values));
            }
            if (!numbers || rows.Count < 3) continue;
            static double Median(IEnumerable<double> xs) { var s = xs.Order().ToList(); return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2; }
            // How far apart the values of a row commonly are: of each row, the most any is from the row's middle.
            var spread = rows.Select(r => { double m = Median(r.Values.Select(v => v.Value)); return r.Values.Max(v => Math.Abs(v.Value - m)); }).ToList();
            double common = Median(spread);
            if (common <= 0) continue;
            var found = new List<string>();
            foreach (var (line, values) in rows)
            {
                double m = Median(values.Select(v => v.Value));
                var far = values.OrderByDescending(v => Math.Abs(v.Value - m)).ToList();
                // (One apart, the others close: of two apart, which is the slip is not to be told.)
                if (Math.Abs(far[0].Value - m) > 5 * common && Math.Abs(far[1].Value - m) <= 2 * common)
                    found.Add($"line {line}, {header[far[0].Column]} {far[0].Value.ToString(CultureInfo.InvariantCulture)} (the others {string.Join(", ", far.Skip(1).OrderBy(v => v.Column).Select(v => v.Value.ToString(CultureInfo.InvariantCulture)))})");
            }
            if (found.Count == 0) continue;
            string common3 = common.ToString("G3", CultureInfo.InvariantCulture);
            yield return $"  ! a value far from the others of its row, among {string.Join(", ", g.Select(c => header[c]))} (in a row they are commonly within {common3} of their middle): {string.Join("; ", found.Take(3))}{(found.Count > 3 ? $"; and {found.Count - 3} more" : "")}. Ask the user before leaving one out; in the book, `if(CONDITION, empty, COLUMN)` makes it empty, and `avg(a, b, c)` leaves out what is empty";
        }
    }

    static string Lines(List<int> lines) => string.Join(", ", lines.Take(5)) + (lines.Count > 5 ? ", …" : "");
}
