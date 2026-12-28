namespace Soro;

/// <summary>
/// A change to the text of a book: <see cref="Old"/>, copied from the book as it stands, becomes <see cref="New"/>. Or
/// <see cref="Block"/>: a block by its first line (`page 所見`, `table タイムアウト`), the whole of it with the lines under
/// it, becomes <see cref="New"/> (DESIGN.md §11.110: a page of findings rewritten by copying it whole into `old` was
/// the most fragile thing a session did).
/// </summary>
public sealed record TextEdit(string Old, string New, bool All = false, string? Block = null)
{
    /// <summary>
    /// Instead of <see cref="Old"/>: the places of the book's text (LF line ends) that each become <see cref="New"/>, found
    /// before (a name renamed, <see cref="GridEditor.RenameName"/>).
    /// </summary>
    public IReadOnlyList<(int At, int Length)>? Spans { get; init; }
}

/// <summary>
/// Writes a book only when it can be read: a book that does not parse, or names a table, a column
/// or a file that is not there, is refused with what to fix, and the file stays as it was. What the
/// data makes of it (an empty cell, a check that does not hold) is written and reported: that is
/// what a book is for.
/// </summary>
public static partial class BookWriter
{
    /// <summary>How many files of a table a proposed book is checked on (see <see cref="Workbook.SampleFiles"/>).</summary>
    public const int TrialFiles = 5;

    /// <summary>The most rows a written book is answered with of a table that is the rows of files (see <see cref="TextReport.Render"/>).</summary>
    public const int FileRows = 3;

    // Where a block stands: its first line, at the margin, starts with the words given (and a blank or its end after them),
    // and it runs over the lines under it, further in or empty, but not the empty ones it ends with. Null: none, or more than one.
    // (`page 所見 ## 2.`: a section of a page, by the start of its heading: the heading and the lines under it, as far
    // as the next heading of its depth or less, or the end of the page's text. One sentence of a long page was changed
    // by copying it into `old` to the letter, its wide brackets and its quotes with it. Soro-Lab r50.)
    static (int At, int Length)? BlockAt(string book, string head)
    {
        if (head.Length == 0) return null;
        if (head.IndexOf(" #", StringComparison.Ordinal) is > 0 and var cut && head.StartsWith("page ", StringComparison.Ordinal))
            return BlockAt(book, head[..cut].TrimEnd()) is { } page ? SectionAt(book, page, head[(cut + 1)..].Trim()) : null;
        var lines = book.Split('\n');
        (int At, int Length)? found = null;
        for (int i = 0, at = 0; i < lines.Length; at += lines[i].Length + 1, i++)
        {
            var line = lines[i];
            if (!line.StartsWith(head, StringComparison.Ordinal) || line.Length > head.Length && !char.IsWhiteSpace(line[head.Length])) continue;
            if (found != null) return null;
            int end = at + line.Length + 1;
            for (int j = i + 1, to = end; j < lines.Length && (lines[j].Length == 0 || char.IsWhiteSpace(lines[j][0])); to += lines[j].Length + 1, j++)
                if (lines[j].Trim().Length > 0) end = to + lines[j].Length + 1;
            found = (at, Math.Min(end, book.Length) - at);
        }
        return found;
    }

    // Where a section of a page stands, in the page's block: null, no heading starts so, or more than one does.
    static (int At, int Length)? SectionAt(string book, (int At, int Length) page, string heading)
    {
        static int Depth(string line) => line.TrimStart() is var said && said.StartsWith('#') ? said.TakeWhile(c => c == '#').Count() : 0;
        var lines = book.Substring(page.At, page.Length).Split('\n');
        (int At, int Length)? found = null;
        for (int i = 0, at = page.At; i < lines.Length; at += lines[i].Length + 1, i++)
        {
            if (Depth(lines[i]) == 0 || !lines[i].TrimStart().StartsWith(heading, StringComparison.Ordinal)) continue;
            if (found != null) return null;
            int depth = Depth(lines[i]), end = at + lines[i].Length + 1;
            for (int j = i + 1, to = end; j < lines.Length && !(Depth(lines[j]) is > 0 and var next && next <= depth); to += lines[j].Length + 1, j++)
                if (lines[j].Trim().Length > 0) end = to + lines[j].Length + 1;
            found = (at, Math.Min(end, page.At + page.Length) - at);
        }
        return found;
    }

    // What is put in the place of a section: written at the margin, it is set as far in as the heading it replaces.
    static string SetIn(string replacement, string book, int at)
    {
        string indent = new(' ', book.AsSpan(at).IndexOfAnyExcept(' '));
        if (indent.Length == 0 || replacement.Length == 0 || char.IsWhiteSpace(replacement[0])) return replacement;
        return string.Join("\n", replacement.Split('\n').Select(line => line.Length == 0 ? line : indent + line));
    }

    // The books whose last whole text proposed was refused: what was in it is not in the file. Edits made after it to that
    // text find nothing there, and are told why (DESIGN.md §11.112).
    // The text is kept for a while: `edits` with `draft: true` change it, and the whole is proposed anew, without being
    // sent again. (One line of 150 was wrong, and all 150 were sent a second time. Soro-Lab r48, DESIGN.md §11.254.)
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Text, DateTime At)> Refused = new(Workbook.PathComparer);

    /// <summary>How long a whole text that was refused is kept, for edits to it.</summary>
    public static TimeSpan DraftKept = TimeSpan.FromMinutes(10);

    // The books as this process last read or wrote them: how long each was, and when it was written. A whole text put in
    // the place of a book that is other than that, one this process never read or one changed since, is not written
    // unless the user says it may be (`replace`, see Propose): a session told to leave the books of before alone wrote its
    // own at the path of one of them, and the answer was "Written" as of a new book. DESIGN.md §11.169, §11.422.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long Length, DateTime Written)> Seen = new(Workbook.PathComparer);

    /// <summary>Said when a book is read for the one who may write it next (soro_readBook, a question asked of it): it is known as it stands.</summary>
    public static void Saw(string path)
    {
        var info = new FileInfo(Path.GetFullPath(path));
        if (info.Exists) Seen[info.FullName] = (info.Length, info.LastWriteTimeUtc);
    }

    // What was said of the folder of a book, by its path: said once, not at every edit of the book (see OneFolder).
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> FolderSaid = new(Workbook.PathComparer);

    /// <summary>
    /// Whether a path is free to write a book at: no file there, no folder of that name, and no link that leads
    /// nowhere. (A folder `logs-2.soro`, or a link left over, was "free", and the book could not be written there.)
    /// </summary>
    public static bool NothingAt(string path)
    {
        if (File.Exists(path) || Directory.Exists(path)) return false;
        try { return new FileInfo(path).LinkTarget == null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static bool SeenAsItStands(FileInfo info) => Seen.TryGetValue(info.FullName, out var seen) && seen == (info.Length, info.LastWriteTimeUtc);

    /// <summary>
    /// Of a path a whole text is proposed at: the book that stands there and that this process has not read or written as
    /// it stands (how long it is and when it was written), which the text would take the place of; null: none such. It is
    /// the user's to say whether it may (<see cref="Propose"/>'s `replace`): asked by whoever can ask them.
    /// </summary>
    public static string? Unread(string path)
    {
        var full = Path.GetFullPath(path);
        if (!full.EndsWith(".soro", StringComparison.OrdinalIgnoreCase) || new FileInfo(full) is not { Exists: true } there || SeenAsItStands(there)) return null;
        int lines = File.ReadLines(full).Count();
        return $"a book of {lines:#,0} {(lines == 1 ? "line" : "lines")}, written {there.LastWriteTime:yyyy-MM-dd HH:mm}";
    }

    /// <summary>
    /// A book as it stands, told by what it holds: how long it is, when it was written, and a digest of its bytes. What
    /// a yes of the user to a book unread is a yes to; null: it cannot be read.
    /// </summary>
    public static string? AsItStands(string path)
    {
        try
        {
            var info = new FileInfo(Path.GetFullPath(path));
            using var stream = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return $"{info.Length}:{info.LastWriteTimeUtc.Ticks}:{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream))}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <param name="replace">The user said that the book standing there, unread by this process, may be replaced
    /// (asked by the server itself: no word of the AI's stands for theirs. DESIGN.md §11.422).</param>
    /// <param name="unseen">The edits name what they change and do not show it (a whole `block`, a `rename`): of a book
    /// unread, as a whole text is. Code review of 2026-12-24, 5.</param>
    public static (bool Written, string Message) Propose(string path, string? text, IReadOnlyList<TextEdit>? edits, int rows = 5, bool brief = false, bool replace = false, bool draft = false, bool unseen = false)
    {
        var full = Path.GetFullPath(path);
        // (`draft`: the edits are made in the whole text proposed last and refused, and that is proposed.)
        if (draft)
        {
            if (text != null || edits is not { Count: > 0 }) return (false, "Nothing was written. `draft: true` goes with `edits`: they change the whole text proposed before and refused, which is kept for ten minutes.");
            if (!Refused.TryGetValue(full, out var kept) || DateTime.UtcNow - kept.At > DraftKept)
                return (false, $"Nothing was written. No whole text refused in the last ten minutes is kept for {full}: propose the whole `text` (or, of a book that is there, give `edits` without `draft`).");
            var (edited, wrong) = Edited(kept.Text.Replace("\r\n", "\n"), edits);
            if (edited == null) return (false, wrong!.Replace("is not in the book. Copy it exactly from soro_readBook's source", "is not in the text that was refused") + " (The edits are made in the text refused, which is kept as it was.)");
            (text, edits) = (edited, null);
        }
        // (Before anything is calculated: what is refused here is refused whatever the text is.)
        string over = "";
        bool fresh = false;
        string? copy = null;
        if (text == null && (unseen || edits?.Any(e => e.Block != null) == true) && Unread(full) is { } unread)
        {
            if (!replace)
                return (false, $"Not written: the book at {full} ({unread}) is one {(Seen.ContainsKey(full) ? "changed since this session read or wrote it" : "this session has not read")}, and a `block` or a `rename` changes a part of it by its name, without its text. "
                    + "Read it (soro_readBook) and give the edits again; such an edit is made in a book unread only when the user says so.");
            try { copy = Keep(full); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return (false, $"Not written: the book at {full} ({unread}), which this session has not read, could not be kept before it is changed ({e.Message}).");
            }
            over = $" It was {unread}, which was not read: the user said it may be changed. What it was is kept, for {KeptDays} days, at {copy}.";
        }
        if (text != null && Unread(full) is { } what)
        {
            if (!replace)
                return (false, $"Not written: there is a book at {full} already ({what}), {(Seen.ContainsKey(full) ? "changed since this session read or wrote it" : "which this session has not read")}. "
                    + $"To change it, read it (soro_readBook) and give `edits`; or write the new book at another path ({Free(full)} is free). A whole text takes the place of such a book only when the user says so.");
            // (What stood there is kept: a yes is given in a moment, to a question read in passing or answered by the
            // client itself, and the book of another session was gone for good with it. Soro-Lab r124, DESIGN.md §11.426.)
            try { copy = Keep(full); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return (false, $"Not written: the book at {full} ({what}), which this session has not read, could not be kept before it is replaced ({e.Message}). Write the new book at another path ({Free(full)} is free).");
            }
            over = $" It is in the place of {what}, which was not read: the user said it may be. What it was is kept, for {KeptDays} days, at {copy}.";
            // (As a new book: nothing of it is "as it was" to the one who did not read it.)
            Seen.TryRemove(full, out _);
            Told.TryRemove(full, out _);
            fresh = true;
        }
        var (written, message) = Proposed(path, text, edits, rows, brief, fresh, out var whole);
        if (written && over.Length > 0) message = message.IndexOf('\n') is >= 0 and var at ? string.Concat(message.AsSpan(0, at), over, message.AsSpan(at)) : message + over;
        if (!written && copy != null) try { File.Delete(copy); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (written) Refused.TryRemove(full, out _);
        else if (text != null)
        {
            Refused[full] = (text, DateTime.UtcNow);
            if (Kept(text)) message += "\n\nThe text is kept for ten minutes: to fix it, give `edits` with `draft: true` (each `old` found in this text), and it is proposed whole again without being sent.";
        }
        // (Edits whose book cannot be read: the book with them made is kept as a whole text refused is, and the fix is
        // made in it. Three edits were refused for a line of one of them, and all three were sent again: `draft` was of a
        // whole `text` alone. Soro-Lab r62, DESIGN.md §11.296.)
        else if (whole != null && message.StartsWith("Not written", StringComparison.Ordinal))
        {
            Refused[full] = (whole, DateTime.UtcNow);
            message += "\n\nThe book with these edits made is kept for ten minutes: to fix what is said above, give `edits` with `draft: true` (each `old` found in that text, the book with these edits in it), and the whole is proposed again. Without `draft`, edits are made in the book on the disk, which is as it was.";
        }
        else if (Refused.ContainsKey(full) && message.StartsWith("Nothing was written. Edit", StringComparison.Ordinal) && (message.Contains("is not in the book") || message.Contains("no block of the book starts")))
            message += " The whole text proposed before was refused, so it was not written: the book is as it was. To change the text that was refused, give these `edits` with `draft: true`; or propose the whole `text` again, with the fix.";
        return (written, message);
    }

    /// <summary>For so many days a book that was replaced unread is kept.</summary>
    public const int KeptDays = 30;

    /// <summary>The folder the books replaced unread are kept in: beside the files Soro makes, not beside the book.</summary>
    public static string KeptIn => Path.Combine(Path.GetDirectoryName(MadeFiles.Root) ?? MadeFiles.Root, "replaced");

    /// <summary>Keeps a book that is about to be written unread, as it stands, and says where (see Propose).</summary>
    public static string KeepUnread(string path) => Keep(Path.GetFullPath(path));

    // A copy of the book at a path, as it stands, by its name and the time; those kept longer than KeptDays are swept.
    static string Keep(string full)
    {
        Directory.CreateDirectory(KeptIn);
        foreach (var old in new DirectoryInfo(KeptIn).EnumerateFiles("*.soro"))
            if (DateTime.UtcNow - old.LastWriteTimeUtc > TimeSpan.FromDays(KeptDays))
                try { old.Delete(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        string stem = $"{Path.GetFileNameWithoutExtension(full)}-{DateTime.Now:yyyyMMdd-HHmmss}";
        for (int n = 1; ; n++)
        {
            string to = Path.Combine(KeptIn, n == 1 ? stem + ".soro" : $"{stem}-{n}.soro");
            try { File.Copy(full, to); }
            catch (IOException) when (File.Exists(to) && n < 100) { continue; }
            // (Kept from now on, whenever the book was written.)
            File.SetLastWriteTimeUtc(to, DateTime.UtcNow);
            return to;
        }
    }

    // (A path beside it that no file has: `logs-2.soro`. One told to leave the book there unread had to make a name up,
    // and two sessions of a day made up the same. Soro-Lab r57. A path named, not kept: whoever writes there first has it,
    // and a book is written there only as a new file, WriteNew.)
    static string Free(string taken)
    {
        string dir = Path.GetDirectoryName(taken) ?? "", stem = Path.GetFileNameWithoutExtension(taken);
        for (int n = 2; ; n++)
            if (Path.Combine(dir, $"{stem}-{n}.soro") is var free && NothingAt(free)) return free;
    }

    /// <summary>
    /// Writes a new book: only where nothing is, never over a file that comes to be there meanwhile (another program,
    /// another window that chose the same name). False, and nothing written, where something is. Its text with LF line ends.
    /// DESIGN.md §11.309.
    /// </summary>
    public static bool WriteNew(string path, string text)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var bytes = new System.Text.UTF8Encoding(false).GetBytes(text.Replace("\r\n", "\n"));
        if (!PutInPlace.Write(full, stream => stream.Write(bytes), overwrite: false)) return false;
        Saw(full);
        return true;
    }

    /// <summary>
    /// Writes a book's text: its line ends as the book on the disk has them (CRLF stays CRLF: what is written is not a
    /// diff of every line, nor a book of both kinds), and beside it first, then in its place.
    /// </summary>
    internal static void WriteBook(string path, string text)
    {
        var full = Path.GetFullPath(path);
        text = text.Replace("\r\n", "\n");
        if (File.Exists(full) && File.ReadAllText(full).Contains("\r\n")) text = text.Replace("\n", "\r\n");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var bytes = new System.Text.UTF8Encoding(false).GetBytes(text);
        PutInPlace.Write(full, stream => stream.Write(bytes));
        Saw(full);
    }

    // (`fresh`: the whole text stands where a book was that was not read, and is answered as a book made now.)
    /// <summary>Whether a whole text refused is said to be kept, to be fixed by `edits` with `draft`: one of twenty lines or more (a shorter one is sooner sent again).</summary>
    static bool Kept(string text) => text.Count(c => c == '\n') >= 20;

    static (bool Written, string Message) Proposed(string path, string? text, IReadOnlyList<TextEdit>? edits, int rows, bool brief, bool fresh, out string? edited)
    {
        edited = null;
        if (!path.EndsWith(".soro", StringComparison.OrdinalIgnoreCase)) return (false, "A book's file name ends with .soro.");
        bool hasEdits = edits is { Count: > 0 };
        if ((text != null) == hasEdits) return (false, "Give either `text` (the whole book) or `edits` (changes to the book as it stands).");

        var result = text ?? "";
        string? before = null;
        if (hasEdits)
        {
            if (!File.Exists(path)) return (false, $"No book at {path} to edit (a book that could not be read was not written): propose its whole `text`, with the fixes; or, within ten minutes of a whole text refused, give these `edits` with `draft: true`, and they are made in that text.");
            before = File.ReadAllText(path).Replace("\r\n", "\n");
            var (made, wrong) = Edited(before, edits!);
            if (made == null) return (false, wrong!);
            result = edited = made;
        }
        return Checked(path, text, result, before, hasEdits, rows, brief, fresh);
    }

    /// <summary>
    /// The edit that renames a name of the book wherever the book says it (soro_proposeBook's `rename`), found in the book
    /// as it was calculated (<paramref name="wb"/>, of <paramref name="bookText"/>): null, with why, where it is refused.
    /// </summary>
    public static TextEdit? Renaming(Workbook wb, string bookPath, string bookText, string old, string name, out string? wrong)
    {
        bookText = bookText.Replace("\r\n", "\n");
        var change = GridEditor.RenameName(wb, bookPath, bookText, old, name);
        wrong = change.Ok ? null : change.Message;
        if (!change.Ok) return null;
        var starts = new List<int> { 0 };
        for (int i = 0; i < bookText.Length; i++) if (bookText[i] == '\n') starts.Add(i + 1);
        return new TextEdit("", name.Trim()) { Spans = change.Edits.Select(e => (starts[e.Line] + e.Start, e.End - e.Start)).ToList() };
    }

    // A text with edits made in it: each `old` found in the text as it stands, and what is added put at its end (a page,
    // before the tables). Null with what is wrong: an edit that finds nothing, or two that change the same text.
    static (string? Text, string? Wrong) Edited(string before, IReadOnlyList<TextEdit> edits)
    {
        string result;
        {
            // (Each `old` is found in the book as it stands, as the one who wrote the edits read it: not in what an edit
            // before it put there, a table added with a `sort 時刻` like one already in the book. DESIGN.md §11.108.)
            var places = new List<(int At, int Length, string New, int Edit)>();
            var added = new List<string>();
            for (int i = 0; i < edits!.Count; i++)
            {
                var old = edits[i].Old.Replace("\r\n", "\n");
                var replacement = edits[i].New.Replace("\r\n", "\n");
                if (edits[i].Spans is { } spans)
                {
                    places.AddRange(spans.Select(s => (s.At, s.Length, replacement, i)));
                    continue;
                }
                if (edits[i].Block is { } block)
                {
                    if (old.Length > 0) return (null, $"Nothing was written. Edit {i + 1}: give `block` or `old`, not both.");
                    if (BlockAt(before, block.Trim()) is not { } span)
                        return (null, $"Nothing was written. Edit {i + 1}: no block of the book starts `{block.Trim()}` at the margin (a line such as `page findings` or `table timeouts`; a section of a page, `page findings ## 2.`, by the start of its heading), or more than one does: write as much of its first line as tells it.");
                    if (block.Contains(" #", StringComparison.Ordinal)) replacement = SetIn(replacement, before, span.At);
                    places.Add((span.At, span.Length, replacement.Length == 0 || replacement.EndsWith('\n') ? replacement : replacement + "\n", i));
                    continue;
                }
                // (No `old`: `new` goes at the end of the book, after a line between, a table or a page added. DESIGN.md §11.107.)
                if (old.Length == 0) { added.Add(replacement); continue; }
                var found = new List<int>();
                for (int at = before.IndexOf(old, StringComparison.Ordinal); at >= 0; at = before.IndexOf(old, at + old.Length, StringComparison.Ordinal)) found.Add(at);
                if (found.Count == 0) return (null, $"Nothing was written. Edit {i + 1}: `old` is not in the book. Copy it exactly from soro_readBook's source." + Nearest(before, old));
                // (`old: "check 起動はStudioから "` was found in the page's `{{ check 起動はStudioから }}` too. A line at the
                // margin is found by its start as a block is; a name, everywhere it is said, by `rename`. Soro-Lab r70.)
                if (found.Count > 1 && !edits[i].All) return (null, $"Nothing was written. Edit {i + 1}: `old` occurs {found.Count} times. Add a line around it so it occurs once, or set `all`. "
                    + "A line at the margin (`check NAME`, `mark NAME`, `value NAME`) is found by the start of it as `block`, and replaced whole, its first line too; a name of the book is changed wherever it is said by `rename`.");
                places.AddRange(found.Select(at => (at, old.Length, replacement, i)));
            }
            places.Sort((a, b) => a.At.CompareTo(b.At));
            for (int k = 1; k < places.Count; k++)
                if (places[k].At < places[k - 1].At + places[k - 1].Length)
                    return (null, $"Nothing was written. Edits {Math.Min(places[k - 1].Edit, places[k].Edit) + 1} and {Math.Max(places[k - 1].Edit, places[k].Edit) + 1} change the same text of the book: make them one edit.");
            var written = new System.Text.StringBuilder(before.Length);
            int from = 0;
            foreach (var (at, length, replacement, _) in places) { written.Append(before, from, at - from).Append(replacement); from = at + length; }
            result = written.Append(before, from, before.Length - from).ToString();
            // (A page added goes where pages stand, before the tables: at the end it was under them all, and a page of
            // many lines was written again whole to put it at the head. DESIGN.md §11.155.)
            foreach (var more in added)
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(more.TrimStart('\n'), @"^page\s") && System.Text.RegularExpressions.Regex.Match(result, @"^(?:pivot|table|pair|chart|view)\s", System.Text.RegularExpressions.RegexOptions.Multiline) is { Success: true } first)
                    result = result[..first.Index].TrimEnd('\n') + (first.Index == 0 ? "" : "\n\n") + more.Trim('\n') + "\n\n" + result[first.Index..];
                else result = result.TrimEnd('\n') + "\n\n" + more.Trim('\n') + "\n";
            }
        }
        return (result, null);
    }

    // Where an `old` that is not in the book nearly is: its lines with other blanks at their start or end (the first may
    // begin in the middle of a line, the last end in one), or its first line, and the line of the book it parts from.
    // (r72 copied a line from its middle, without the two blanks before it, and the whole edit was refused with "not
    // in the book": where it differed was looked for by hand. Soro-Lab r72, DESIGN.md §11.316.)
    static string Nearest(string book, string old)
    {
        var lines = book.Split('\n');
        var said = old.Split('\n').Select(l => l.Trim()).ToArray();
        while (said.Length > 1 && said[^1].Length == 0) said = said[..^1];
        while (said.Length > 1 && said[0].Length == 0) said = said[1..];
        if (said.All(l => l.Length == 0)) return "";
        if (OtherLetters(book, old) is { Length: > 0 } letters) return letters;
        bool Is(int n, int k) =>
            said.Length == 1 ? lines[n].Contains(said[0], StringComparison.Ordinal)
            : k == 0 ? lines[n].TrimEnd().EndsWith(said[0], StringComparison.Ordinal)
            : k == said.Length - 1 ? lines[n].TrimStart().StartsWith(said[k], StringComparison.Ordinal)
            : lines[n].Trim() == said[k];
        var hits = Enumerable.Range(0, Math.Max(0, lines.Length - said.Length + 1)).Where(n => Enumerable.Range(0, said.Length).All(k => Is(n + k, k))).ToList();
        if (hits.Count == 1)
            return $" It is at line {hits[0] + 1} with other blanks at the start or end of {(said.Length > 1 ? "its lines" : "it")}: copy them as the book has them (`{lines[hits[0]].TrimEnd()}`).";
        if (hits.Count > 1) return $" It is with other blanks at the start or end of its lines at lines {string.Join(", ", hits.Take(5).Select(h => h + 1))}.";
        if (said.Length > 1 && Enumerable.Range(0, lines.Length).Where(n => Is(n, 0)).ToList() is [var first])
        {
            int k = 1;
            while (k < said.Length && first + k < lines.Length && Is(first + k, k)) k++;
            string theirs = first + k < lines.Length ? $" (`{lines[first + k].TrimEnd()}`)" : " (the book ends there)";
            return $" Its first line is at line {first + 1}; its line {k + 1} is not the book's line {first + k + 1}{theirs}.";
        }
        return PartsAt(book, old.Trim());
    }

    // Where an `old` is in the book but for how a letter of it is written: a figure, a letter or a blank of full width
    // for one of half, or the other way (`４` for `4`), which look the same where they are read. The first letter that
    // differs, each by its number, and its line. (`行、４ 種類。` for the book's `行、4 種類。` was "not in the book" and
    // no more: too short for where it parts to be said. Soro-Lab r146, DESIGN.md §11.533.)
    static string OtherLetters(string book, string old)
    {
        static (string Text, List<int> At) Plain(string text)
        {
            var plain = new System.Text.StringBuilder(text.Length);
            var at = new List<int>(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                string one = char.IsSurrogate(text[i]) ? text[i].ToString() : text[i].ToString().Normalize(System.Text.NormalizationForm.FormKC);
                plain.Append(one);
                for (int k = 0; k < one.Length; k++) at.Add(i);
            }
            return (plain.ToString(), at);
        }
        var (theirs, at) = Plain(book);
        var (mine, _) = Plain(old.Trim());
        if (mine.Length == 0 || theirs.IndexOf(mine, StringComparison.Ordinal) is not (>= 0 and var found)) return "";
        string said = old.Trim();
        int start = at[found], k = 0;
        while (k < said.Length && start + k < book.Length && said[k] == book[start + k]) k++;
        if (k == said.Length || start + k >= book.Length) return "";
        static string Named(char c) => $"`{c}` (U+{(int)c:X4})";
        return $" It is at line {book.AsSpan(0, start).Count('\n') + 1} but for how a letter is written: `old` has {Named(said[k])} where the book has {Named(book[start + k])}. Copy it from the book.";
    }

    // Where an `old` that is nearly in the book parts from it: how far it is there from its start, and what each has next;
    // or, when it parts near its start, how much of its end is there. (A bracket too many at the end of a line was "not in
    // the book" and no more. Soro-Lab r114, DESIGN.md §11.410.)
    static string PartsAt(string book, string old)
    {
        // (A few letters are in any book.)
        int least = Math.Max(8, old.Length / 3);
        int Longest(Func<int, bool> there)
        {
            int low = 0, high = old.Length;
            while (low < high) { int half = (low + high + 1) / 2; if (there(half)) low = half; else high = half - 1; }
            return low;
        }
        static string Some(string text) => text.Length == 0 ? "nothing" : $"`{(text.Split('\n')[0] is var line && line.Length > 40 ? line[..40] + "…" : line)}`";
        int LineAt(int at) => book.AsSpan(0, at).Count('\n') + 1;
        int head = Longest(n => book.Contains(old[..n], StringComparison.Ordinal)), tail = Longest(n => book.Contains(old[^n..], StringComparison.Ordinal));
        if (Math.Max(head, tail) < least) return "";
        if (head >= tail)
        {
            int at = book.IndexOf(old[..head], StringComparison.Ordinal);
            return $" It is there as far as `{(head > 40 ? "…" + old[(head - 40)..head] : old[..head])}` (line {LineAt(at + head)}): after that `old` has {Some(old[head..])}, and the book {Some(book[(at + head)..].Split('\n')[0])}.";
        }
        int end = book.IndexOf(old[^tail..], StringComparison.Ordinal);
        string before = book[..end].Split('\n')[^1];
        return $" Its end is there, from {Some(old[^tail..])} (line {LineAt(end)}): before that `old` has {Some(old[..^tail].Split('\n')[^1])}, and the book {Some(before.Length > 40 ? before[^40..] : before)}.";
    }

    // Whether a text of the book reads its files as the book kept does: every table of it that reads files is in that
    // one, of the same files and the same lines that say how they are read. The rows of the files are then taken from
    // the book kept, and calculating this one on all of them reads none again. (A line that cannot be read: not so.)
    static bool ReadsAsBefore(Workbook kept, string text)
    {
        if (kept.Sampled.Count > 0) return false;
        Syntax.BookDecl now;
        try { now = Syntax.BookParser.Parse(text, []); }
        catch (Exception e) when (e is Syntax.SyntaxException or InvalidOperationException) { return false; }
        if (now.Folder != kept.Decl.Folder || now.Zone != kept.Decl.Zone) return false;
        foreach (var t in now.Tables.Where(t => t.SourceFile != null))
        {
            if (kept.Decl.Tables.FirstOrDefault(x => x.Name == t.Name) is not { } was || was.SourceFile != t.SourceFile || !was.Except.SequenceEqual(t.Except)
                || !was.Shape.Select(s => s.Text).SequenceEqual(t.Shape.Select(s => s.Text))) return false;
        }
        return true;
    }

    static (bool Written, string Message) Checked(string path, string? text, string result, string? before, bool hasEdits, int rows, bool brief, bool fresh)
    {
        if (!result.EndsWith('\n')) result += "\n";

        var full = Path.GetFullPath(path);
        // (A new book: nothing was there when it was asked for. It is written only as a new file: what comes to be there
        // while it is calculated is not written over. 2026-12-18 code review, B; DESIGN.md §11.309.)
        bool isNew = !hasEdits && !fresh && NothingAt(full);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // A table of many files is checked on its first few: what is wrong with the book is said at once, and a book that
        // is right is written without waiting for hundreds of files (they are read when the book is asked, with progress).
        Workbook wb;
        var sampled = Workbook.SampleFiles.Value;
        // (From the book kept of this path, when one is: what did not change is taken from it, as a question takes it.
        // A book of logs was calculated whole at every proposal, an edit of one line of a page with it.)
        var kept = BookCache.KeptOf(full);
        // (And on all the files, when the book kept has read them all and this text reads the files as it did: their
        // rows are taken from it, and the findings are those of the whole. Checked on five files of forty-four at every
        // edit, a book whose marks were of rows in the others said "finds no row" of each, each time, after a question
        // had read them all a minute before. Soro-Lab r62, DESIGN.md §11.296.)
        Workbook.SampleFiles.Value = sampled ?? (kept != null && ReadsAsBefore(kept, result) ? null : TrialFiles);
        try { wb = new Workbook(result, Path.GetDirectoryName(full)!, kept?.Sources, previous: kept); }
        finally { Workbook.SampleFiles.Value = sampled; }
        var took = clock.Elapsed;
        var blocking = wb.Diagnostics.Where(d => d.Severity == Severity.Error && (d.Code.StartsWith("SR1") || d.Code.StartsWith("SR2"))).ToList();
        if (blocking.Count > 0)
            return (false, $"Not written: the book cannot be read as it stands. Fix these and propose it again"
                // (A text that is kept is fixed by `edits` with `draft`, as is said under the findings: "give the whole text
                // again" above them said the other thing of the same refusal. DESIGN.md §11.504.)
                + (File.Exists(full) ? " (the book on the disk is as it was)"
                    : text != null && Kept(text) ? ": there is no file yet (how to fix the text is said under these)"
                    : ": there is no file yet, so give the whole `text` again (`edits` change a book that is on the disk)")
                + $".\n\n{string.Join("\n", blocking.Select(TextReport.Finding))}");

        // (A whole text over a book that is there changes what it changes of it, as edits do: a second version that added a
        // finding to a page gave the rows of every table again. DESIGN.md §11.124.)
        if (!hasEdits && !fresh && File.Exists(full)) before = File.ReadAllText(full).Replace("\r\n", "\n");
        if (isNew)
        {
            if (!WriteNew(full, result))
                return (false, $"Not written: something came to be at {full} while the book was calculated, and it is not written over. Read it (soro_readBook), or propose the book at another path ({Free(full)} is free).");
        }
        else WriteBook(full, result);
        // (Calculated on all its files: the book the next question is answered from. One checked on part of them is not.)
        if (wb.Sampled.Count == 0) BookCache.Put(full, wb); else BookCache.Forget(full);
        var trial = wb.Sampled.Count == 0 ? ""
            : $"\n\nChecked on part of the files, and written: {string.Join("; ", wb.Sampled)}. The numbers below are of those files only. "
              + "The whole is read when the book is asked (soro_readBook, soro_query), which may take a while; try a pattern on one folder first.";
        // (Of a book changed: the tables changed with their rows, and those made from them; the others by their columns. A
        // book of a table of 22 columns gave all of it again at every edit of a page. DESIGN.md §11.106.)
        var (changed, same, quiet) = before != null ? Changed(before, result, wb) : (null, null, null);
        // (A page whose lines were changed, and nothing it quotes: its new lines alone. A page of findings was given whole
        // at every edit of three of its lines. DESIGN.md §11.130.)
        Dictionary<string, HashSet<string>>? edited = null;
        if (quiet != null && quiet.Count > same!.Count)
        {
            try
            {
                var old = Syntax.BookParser.Parse(before!, []);
                edited = old.Pages.Where(p => quiet.Contains(p.Name) && !same.Contains(p.Name)).GroupBy(p => p.Name)
                    .ToDictionary(g => g.Key, g => g.First().Texts.SelectMany(t => t.Text.Split('\n')).Select(l => l.Trim()).ToHashSet());
            }
            catch (Exception e) when (e is Syntax.SyntaxException or InvalidOperationException) { }
        }
        // (The findings the book had as this server last wrote it: counted, and only what is other now is said.)
        var known = before != null && Told.TryGetValue(full, out var told) && told.Text == before ? told.Findings : null;
        string by = hasEdits ? "the edits" : "this text";
        var shown = changed == null ? "" : changed.Count == 0 ? $"\n\nNo table changed{(hasEdits ? "" : " from the book as it was")}: they are named, not given again (soro_readBook gives them)."
            : $"\n\nThe tables {by} changed, and those made from them, are given with their rows ({string.Join(", ", changed)}); the others are named (soro_readBook gives them).";
        // (A word on how the book is written, once, as it is written: not a finding each reading of it repeats.)
        // (Once for a book and what there is to say of it: it was said at each of five edits of one book. And not of a
        // folder among the temporary files, which another's PC has none of. Soro-Lab F0019.)
        var advice = wb.OneFolder() is { } folder && !(wb.Decl.Folder is { } said && Path.GetFullPath(said).StartsWith(Path.GetFullPath(Path.GetTempPath()), Workbook.PathComparison))
            && !(FolderSaid.TryGetValue(full, out var before0) && before0 == folder) ? $"\n\nOne folder: {folder}." : "";
        if (advice.Length > 0) FolderSaid[full] = wb.OneFolder()!;
        if (!brief && wb.PageAdvice() is { } page) advice += "\n\n" + page;
        // (`brief`: of a book that was there, the lines of its pages that are new and the findings; the tables, the
        // values and the pages as they were are not given. A small edit of a page of a book of twelve tables. §11.141.)
        if (brief && before != null)
        {
            try
            {
                edited = Syntax.BookParser.Parse(before, []).Pages.GroupBy(p => p.Name)
                    .ToDictionary(g => g.Key, g => g.First().Texts.SelectMany(t => t.Text.Split('\n')).Select(l => l.Trim()).ToHashSet());
            }
            catch (Exception e) when (e is Syntax.SyntaxException or InvalidOperationException) { edited ??= []; }
            foreach (var p in wb.Decl.Pages) if (!edited!.ContainsKey(p.Name)) edited[p.Name] = [];
        }
        else brief = false;
        string report = TextReport.Render(wb, rows, changed, same, edited, known, mostOfFiles: FileRows, brief: brief);
        // (Kept after the texts were put together: what they quote is said of the texts given, each time, and is not of these.)
        var quoted = wb.QuoteFindings().Select(TextReport.KeyOf).ToHashSet();
        Told[full] = (result, [.. Variants.All(wb).Select(TextReport.KeyOf).Where(k => !quoted.Contains(k))]);
        return (true, $"Written: {full} {TextReport.Took(wb, took)}{trial}{(brief ? "" : shown)}{advice}\n\n{report}");
    }

    // The findings of each book as this process last wrote it, with its text: an edit of that text says what is other.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Text, HashSet<string> Findings)> Told = new(Workbook.PathComparer);

    // The tables whose lines differ between the two texts of a book (a table, a pivot: its line and the lines under it),
    // and those made from them, in the book's order. A line changed that every table may read (a `zone`, a `folder`, the
    // `book` block, one the book does not know): what any table holds may be other now, so all are. (What only reads the
    // tables changes none: a view, a chart, a page, a check or a warning of the book, a scenario, a test, a solve. Nor
    // does a comment.)
    // A name at the margin, a `value` or a `mark NAME = …`, changes the tables that say it, or say a name made of it; a
    // mark without a name (`mark at FILE:LINE`) changes none: it marks a row, and no cell is other for it. (A mark added
    // that pointed at a row of one table gave every table of the book with its rows. DESIGN.md §11.126.)
    // (And the pages the edits left as they were, when they changed no table: what such a page quotes is as it was.)
    static (HashSet<string> Tables, HashSet<string> SamePages, HashSet<string> QuietPages) Changed(string before, string after, Workbook wb)
    {
        static (Dictionary<string, string> Tables, Dictionary<string, string> Pages, Dictionary<string, string> Names, string Others) Blocks(string text)
        {
            var tables = new Dictionary<string, string>();
            var pages = new Dictionary<string, string>();
            var names = new Dictionary<string, string>();
            var others = new System.Text.StringBuilder();
            // (The block a line is of: a table's or a page's, with its lines; the others', all in one; or one that changes
            // no table.)
            System.Text.StringBuilder? into = null;
            (Dictionary<string, string> Of, string Name)? block = null;
            void End()
            {
                if (block is var (of, name)) of[name] = into!.ToString();
                block = null;
            }
            foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.Trim().Length == 0 || line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                if (char.IsWhiteSpace(line[0])) { into?.Append(line).Append('\n'); continue; }
                End();
                var m = Block().Match(line);
                switch (m.Groups[1].Value)
                {
                    case "table" or "pivot" or "pair" or "compare" or "page" when m.Groups[2].Success:
                        block = (m.Groups[1].Value == "page" ? pages : tables, m.Groups[2].Value);
                        into = new System.Text.StringBuilder();
                        break;
                    case "view" or "chart" or "page" or "check" or "warn" or "scenario" or "test" or "solve":
                        into = null;
                        continue;
                    case "value" or "mark" when Named().Match(line) is { Success: true } named && !names.ContainsKey(named.Groups[1].Value):
                        block = (names, named.Groups[1].Value);
                        into = new System.Text.StringBuilder();
                        break;
                    case "mark" when line.AsSpan(4).TrimStart().StartsWith("at ", StringComparison.Ordinal):
                        into = null;
                        continue;
                    default:
                        into = others;
                        break;
                }
                into.Append(line).Append('\n');
            }
            End();
            return (tables, pages, names, others.ToString());
        }
        var (was, now) = (Blocks(before), Blocks(after));
        if (was.Others != now.Others) return ([.. wb.Tables.Select(t => t.Name)], [], []);
        // The names that are other now (changed, added, taken away), and those made of them: `value 後 = 印.時刻 + 1h`.
        var other = now.Names.Where(n => !was.Names.TryGetValue(n.Key, out var old) || old != n.Value).Select(n => n.Key).Concat(was.Names.Keys.Where(n => !now.Names.ContainsKey(n))).ToHashSet();
        static bool Says(string text, IEnumerable<string> names) =>
            names.Any(n => System.Text.RegularExpressions.Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{Nd}}_]){System.Text.RegularExpressions.Regex.Escape(n)}(?![\p{{L}}\p{{Nd}}_])"));
        for (bool more = other.Count > 0; more;)
        {
            more = false;
            foreach (var (name, said) in now.Names)
                if (!other.Contains(name) && Says(said[(said.IndexOf('=') + 1)..], other)) more = other.Add(name);
        }
        var changed = now.Tables.Where(b => !was.Tables.TryGetValue(b.Key, out var old) || old != b.Value || Says(b.Value, other)).Select(b => b.Key).ToHashSet();
        // (A table made from a changed one: its rows are other rows now. And one whose lines say a changed one, a formula
        // over its rows or a `join`.)
        for (bool more = true; more;)
        {
            more = false;
            foreach (var t in wb.Tables)
                if (!changed.Contains(t.Name) && (t.Decl.SourceTable is { } from && changed.Contains(from) || t.Decl.Parts.Any(p => !p.IsFile && changed.Contains(p.Source))
                        || now.Tables.TryGetValue(t.Name, out var lines) && Says(lines, changed)))
                    more = changed.Add(t.Name);
        }
        // The pages that are as they were: their lines the same, and they say none of what is other now: a table changed
        // (or taken away), a name changed, a name made of either. (Every page was given again, whole, when an edit changed
        // one table and another page: what the edit did was looked for among pages that said the same as before.
        // DESIGN.md §11.127.)
        var moved = new HashSet<string>(changed.Concat(was.Tables.Keys.Where(t => !now.Tables.ContainsKey(t))).Concat(other));
        for (bool more = true; more;)
        {
            more = false;
            foreach (var (name, said) in now.Names)
                if (!moved.Contains(name) && Says(said[(said.IndexOf('=') + 1)..], moved)) more = moved.Add(name);
        }
        var quiet = now.Pages.Where(p => was.Pages.ContainsKey(p.Key) && !Says(p.Value, moved)).Select(p => p.Key).ToHashSet();
        var same = quiet.Where(p => was.Pages[p] == now.Pages[p]).ToHashSet();
        return (changed, same, quiet);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^(\S+)(?:\s+([\p{L}_][\p{L}\p{Nd}_]*))?")]
    private static partial System.Text.RegularExpressions.Regex Block();

    // `value 税率 = 10%`, `mark 最後の心拍 = last(robot where …)`: a name at the margin, and what it is.
    [System.Text.RegularExpressions.GeneratedRegex(@"^(?:value|mark)\s+([\p{L}_][\p{L}\p{Nd}_]*)\s*=(?!=)")]
    private static partial System.Text.RegularExpressions.Regex Named();
}
