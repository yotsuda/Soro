namespace Soro;

/// <summary>
/// What a book read, as it was when it was read: each file's size and time of writing, and which files its patterns
/// found. <see cref="Unchanged"/>: whether all of it is as it was (a log added to the folder, or one written to, is a
/// change), so that a book need not be calculated again when nothing it reads has changed. A file is not read to tell:
/// one put back with the same length and an old time of writing (a copy that keeps the time) is not seen (DESIGN.md §11.221).
/// </summary>
public sealed class BookInputs
{
    readonly Workbook.ReadFiles[] _tables;
    readonly string[] _foundNothing;
    // The books it uses, with the texts they were read with (a book is small: its text is read again to tell).
    readonly (string Path, string Text)[] _books;

    // When it was known (as late as the book was read, or later): a file written so close to it is not taken as unchanged
    // by its length and time (see BookSources.Racy).
    readonly DateTime _at = DateTime.UtcNow;

    // Where those books are read from: as an editor has them, else the disk.
    readonly BookSources _sources;

    BookInputs(Workbook.ReadFiles[] tables, string[] foundNothing, (string, string)[] books, BookSources sources) => (_tables, _foundNothing, _books, _sources) = (tables, foundNothing, books, sources);

    /// <summary>
    /// What the book read, as it was when it was read: kept by the units of its tables' rows (a table taken from the
    /// version before, with what that version read), so the disk is not asked. And the books it uses (DESIGN.md §11.232).
    /// </summary>
    public static BookInputs Of(Workbook book)
    {
        var (tables, nothing) = book.WhatWasRead;
        return new BookInputs([.. tables], [.. nothing, .. book.UsedBooksUnread], [.. book.UsedBooks.Select(u => (u.Path, u.Text))], book.Sources);
    }

    /// <summary>Whether every file the book read is as it was, and its patterns find the same files.</summary>
    public bool Unchanged()
    {
        // (An archive that cannot be read now, which could before: changed.)
        try { return Same(); }
        catch (InvalidDataException) { return false; }
    }

    bool Same()
    {
        foreach (var read in _tables)
        {
            foreach (var (file, length, written) in read.Files)
                if (new FileInfo(file) is not { Exists: true } info || info.Length != length || info.LastWriteTimeUtc != written || BookSources.TooLate(written, _at, BookSources.RacyAll)) return false;
            foreach (var (pattern, found, whole) in read.Listings)
                if (!Workbook.Glob(pattern, whole).Order(StringComparer.Ordinal).SequenceEqual(found)) return false;
        }
        foreach (var pattern in _foundNothing)
            if (Workbook.Glob(pattern).Length > 0) return false;
        foreach (var (path, text) in _books)
            try { if (_sources.BookText(path) != text) return false; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        return true;
    }
}

/// <summary>
/// Books kept calculated, for a process that is asked about the same book again and again (the MCP server: count, narrow
/// down, count again). A book is taken again when its text is as it was and so is every file it reads: each file's size
/// and time of writing, and which files its patterns find (a log added to the folder is a change). At most
/// <see cref="Most"/> books are kept; one not asked for <see cref="Idle"/> is let go. Two who ask for the same book at
/// once share one calculation. A book kept is used by one caller at a time: lock it while asking it.
/// </summary>
public static class BookCache
{
    public static int Most = 2;
    public static TimeSpan Idle = TimeSpan.FromMinutes(10);

    sealed class Kept(string path, string text, Workbook book, BookInputs inputs, DateTime made)
    {
        public string Path => path;
        public string Text => text;
        public Workbook Book => book;
        public BookInputs Inputs => inputs;
        public DateTime Made { get; } = made;
        public DateTime Used { get; set; } = made;
    }

    static readonly object Gate = new();
    static readonly List<Kept> Books = [];
    static readonly Dictionary<string, Lazy<Kept>> Making = [];
    // (Let go of books nobody asks for, without waiting for the next question.)
    static readonly Timer Sweeper = new(_ => { lock (Gate) Books.RemoveAll(b => DateTime.UtcNow - b.Used > Idle); }, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));

    /// <summary>The book at the path, calculated, and since when it is (null: just now).</summary>
    public static (Workbook Book, DateTime? Since) Get(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        var text = File.ReadAllText(full);
        string key = (Workbook.PathComparison == StringComparison.Ordinal ? full : full.ToUpperInvariant()) + "\u0000" + text;
        Lazy<Kept> making;
        lock (Gate)
        {
            Books.RemoveAll(b => DateTime.UtcNow - b.Used > Idle);
            // (The book of the path as it was: the same, when neither its text nor what it read changed; else the version
            // the new one is made from, which takes what of it still holds.)
            var kept = Books.FirstOrDefault(b => string.Equals(b.Path, full, Workbook.PathComparison));
            if (kept != null && kept.Text == text)
            {
                if (kept.Inputs.Unchanged()) { kept.Used = DateTime.UtcNow; return (kept.Book, kept.Made); }
                Books.Remove(kept);
            }
            if (!Making.TryGetValue(key, out making!))
                Making[key] = making = new Lazy<Kept>(() => Make(full, text, kept?.Book), LazyThreadSafetyMode.ExecutionAndPublication);
        }
        try
        {
            var made = making.Value;
            lock (Gate)
            {
                if (!Books.Contains(made))
                {
                    Books.RemoveAll(b => string.Equals(b.Path, full, Workbook.PathComparison));
                    Books.Add(made);
                    while (Books.Count > Most) Books.Remove(Books.MinBy(b => b.Used)!);
                }
                made.Used = DateTime.UtcNow;
            }
            return (made.Book, null);
        }
        finally { lock (Gate) Making.Remove(key); }
    }

    /// <summary>
    /// The book kept of the path, whatever its text is now (null: none): what a new version of it is made from, by one
    /// who writes the book (BookWriter), as a question makes its own from it.
    /// </summary>
    public static Workbook? KeptOf(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        lock (Gate) return Books.FirstOrDefault(b => string.Equals(b.Path, full, Workbook.PathComparison))?.Book;
    }

    /// <summary>
    /// A book just calculated and written at the path, whole (on all its files): kept, as if it had been asked for. The
    /// question after a book is written is answered from it. (It was forgotten, and the first question calculated the
    /// book again: 15 seconds to write a book of logs, and 15 more to ask it anything. Soro-Lab F0017.)
    /// </summary>
    public static void Put(string path, Workbook book)
    {
        var full = System.IO.Path.GetFullPath(path);
        var kept = new Kept(full, File.ReadAllText(full), book, BookInputs.Of(book), DateTime.UtcNow);
        lock (Gate)
        {
            Books.RemoveAll(b => string.Equals(b.Path, full, Workbook.PathComparison));
            Books.Add(kept);
            while (Books.Count > Most) Books.Remove(Books.MinBy(b => b.Used)!);
        }
    }

    /// <summary>Forget the book at the path (it was written anew).</summary>
    public static void Forget(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        lock (Gate) Books.RemoveAll(b => string.Equals(b.Path, full, Workbook.PathComparison));
    }

    static Kept Make(string full, string text, Workbook? previous)
    {
        var dir = System.IO.Path.GetDirectoryName(full)!;
        // (Its files as they were read for it, read again when they changed on the disk: the same trees where they did not.)
        var book = new Workbook(text, dir, previous?.Sources, previous: previous);
        return new Kept(full, text, book, BookInputs.Of(book), DateTime.UtcNow);
    }
}
