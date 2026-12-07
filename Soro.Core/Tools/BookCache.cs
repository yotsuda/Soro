namespace Soro;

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

    sealed class Kept(string path, string text, Workbook book, Dictionary<string, (long Length, DateTime Written)> files, string[] patterns, DateTime made)
    {
        public string Path => path;
        public string Text => text;
        public Workbook Book => book;
        public Dictionary<string, (long Length, DateTime Written)> Files => files;
        public string[] Patterns => patterns;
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
        string key = full.ToUpperInvariant() + "\u0000" + text;
        Lazy<Kept> making;
        lock (Gate)
        {
            Books.RemoveAll(b => DateTime.UtcNow - b.Used > Idle);
            var kept = Books.FirstOrDefault(b => string.Equals(b.Path, full, StringComparison.OrdinalIgnoreCase) && b.Text == text);
            if (kept != null)
            {
                if (Fresh(kept)) { kept.Used = DateTime.UtcNow; return (kept.Book, kept.Made); }
                Books.Remove(kept);
            }
            if (!Making.TryGetValue(key, out making!))
                Making[key] = making = new Lazy<Kept>(() => Make(full, text), LazyThreadSafetyMode.ExecutionAndPublication);
        }
        try
        {
            var made = making.Value;
            lock (Gate)
            {
                if (!Books.Contains(made))
                {
                    Books.RemoveAll(b => string.Equals(b.Path, full, StringComparison.OrdinalIgnoreCase));
                    Books.Add(made);
                    while (Books.Count > Most) Books.Remove(Books.MinBy(b => b.Used)!);
                }
                made.Used = DateTime.UtcNow;
            }
            return (made.Book, null);
        }
        finally { lock (Gate) Making.Remove(key); }
    }

    /// <summary>Forget the book at the path (it was written anew).</summary>
    public static void Forget(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        lock (Gate) Books.RemoveAll(b => string.Equals(b.Path, full, StringComparison.OrdinalIgnoreCase));
    }

    static Kept Make(string full, string text)
    {
        var dir = System.IO.Path.GetDirectoryName(full)!;
        var book = new Workbook(text, dir);
        var files = new Dictionary<string, (long, DateTime)>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in book.Tables.SelectMany(t => t.FilesRead).Distinct(StringComparer.OrdinalIgnoreCase))
            if (new FileInfo(file) is { Exists: true } info) files[file] = (info.Length, info.LastWriteTimeUtc);
        return new Kept(full, text, book, files, Patterns(book, dir), DateTime.UtcNow);
    }

    // What the book's patterns find now, written as one text per pattern: a file added or taken away is a change.
    static string[] Patterns(Workbook book, string dir) =>
        [.. book.Decl.Tables.SelectMany(t => (t.SourceFile ?? "").Split(',').Concat(t.Parts.Where(p => p.IsFile).Select(p => p.Source)))
            .Select(p => p.Trim()).Where(p => p.Contains('*') || p.Contains('?'))
            .Select(p => p + "\u0000" + string.Join("\u0000", Workbook.Glob(System.IO.Path.GetFullPath(System.IO.Path.Combine(dir, p))).Order(StringComparer.OrdinalIgnoreCase)))];

    static bool Fresh(Kept kept)
    {
        foreach (var (file, (length, written)) in kept.Files)
            if (new FileInfo(file) is not { Exists: true } info || info.Length != length || info.LastWriteTimeUtc != written) return false;
        return Patterns(kept.Book, System.IO.Path.GetDirectoryName(kept.Path)!).SequenceEqual(kept.Patterns);
    }
}
