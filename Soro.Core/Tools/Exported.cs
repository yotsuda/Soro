namespace Soro;

/// <summary>
/// The files Soro writes as an export (a workbook, a tab as a CSV file or Markdown, a chart as a picture), and whether a
/// file that is there already may be written over without asking (DESIGN.md §6.3): one Soro wrote, as it wrote it, may;
/// one written otherwise (made by hand, or the export changed since, in Excel) is the reader's work, and is asked about.
/// Each is written beside itself and then put in its place, so that a write cut off leaves the file there as it was.
/// </summary>
public static class Exported
{
    /// <summary>
    /// Where the files written are noted, one to a line: the full path, its length, when it was last written. The user's
    /// own, and shared by the language server, the MCP server and the command line. (Settable: the tests note elsewhere.)
    /// </summary>
    public static string Record { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Soro", "exported.tsv");

    const int Kept = 500;       // the most noted: the latest

    /// <summary>Whether the file may be written: it is not there, or it is as Soro last wrote it.</summary>
    public static bool MayWrite(string path)
    {
        var full = Path.GetFullPath(path);
        var info = new FileInfo(full);
        if (!info.Exists) return true;
        return Read().Any(e => string.Equals(e.Path, full, Workbook.PathComparison)
            && e.Length == info.Length && e.Written == info.LastWriteTimeUtc.Ticks);
    }

    /// <summary>Whether the file is there and is as Soro last wrote it: one Soro may take away when it is not wanted any more.</summary>
    public static bool Ours(string path) => File.Exists(path) && MayWrite(path);

    /// <summary>
    /// Why a book is not written out, as a workbook or a tab of it: it cannot be read as it stands (a mistake of its
    /// text or of its names, SR1… and SR2…), and what is written of it would be a page of ⚠ and ✗, or a workbook
    /// without a table. Null: it is written. Asked by every way out, the same: soro-mcp refused such a book while `soro
    /// export` wrote it and ended with 0, and so did the editor (code review of 2026-12-17, J).
    /// </summary>
    public static string? NotRead(Workbook book)
    {
        var blocking = book.Diagnostics.Where(d => d.Severity == Severity.Error && (d.Code.StartsWith("SR1", StringComparison.Ordinal) || d.Code.StartsWith("SR2", StringComparison.Ordinal))).ToList();
        return blocking.Count == 0 ? null : $"Not exported: the book cannot be read as it stands.\n\n{string.Join("\n", blocking.Select(TextReport.Finding))}";
    }

    /// <summary>
    /// Why a file is not written as an export of a book, wherever it is asked to be and whoever says it may be written
    /// over: it is a file the book reads (or the workbook, the archive that file is in), a book it uses, or the book
    /// itself: its data, or itself, written over with what was made of it. By where each is on the disk, a link in its
    /// path followed. Null: it is none of them. Asked by what writes (XlsxExport.Write, TabExport.Write), so by every
    /// way out: the workbook was asked by none, and `output: data.xlsx` with `overwrite` put the export where the data
    /// was; a tab was asked by the letters of its path, which a folder that is a link writes otherwise. Code review of
    /// 2026-12-24, 3; DESIGN.md §11.430.
    /// </summary>
    public static string? OfTheBook(Workbook book, string? bookPath, string path)
    {
        string target = WhereItIs(Path.GetFullPath(path)), name = Path.GetFileName(path);
        bool Is(string file) => string.Equals(WhereItIs(Path.GetFullPath(file)), target, Workbook.PathComparison);
        if (bookPath is { Length: > 0 } && Is(bookPath)) return $"{name} is the book itself: it is not written over. Choose another name.";
        if (book.UsedBooks.Any(used => Is(used.Path))) return $"{name} is a book this one uses: it is not written over. Choose another name.";
        foreach (var read in book.DataFiles)
            // (A sheet of a workbook, a file of an archive, read from a copy made of it: the workbook, the archive.)
            for (string? at = Path.GetFullPath(Packed.Shown(read)); at != null; at = Path.GetDirectoryName(at))
            {
                if (File.Exists(at)) { if (Is(at)) return $"{name} is a file the book reads: it is not written over. Choose another name."; break; }
                if (Directory.Exists(at)) break;
            }
        return null;
    }

    /// <summary>
    /// A path as the disk has it: the part of it that is there, each link in it followed to where it leads, and the
    /// rest (what is yet to be written) as it is written. (A folder that is a link to elsewhere, a junction or a
    /// symbolic link, holds nothing of its own: by the letters of its path a file was in the book's folder, and it was
    /// written where the link led. Code review of 2026-12-17, G.)
    /// </summary>
    public static string WhereItIs(string full)
    {
        var rest = new Stack<string>();
        string? there = full;
        while (there != null && !Directory.Exists(there) && !File.Exists(there))
        {
            if (Path.GetFileName(there) is { Length: > 0 } name) rest.Push(name);
            there = Path.GetDirectoryName(there);
        }
        if (there == null) return full;
        // (Each part of what is there, from the root down: a link is followed, and the parts after it are looked at
        // where it led. Again while one led somewhere, so many times at most: links that lead round are no path.)
        for (int hops = 0; hops < 40; hops++)
        {
            string root = Path.GetPathRoot(there) ?? "", at = root;
            bool led = false;
            foreach (var part in there[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
            {
                at = Path.Combine(at, part);
                FileSystemInfo info = Directory.Exists(at) ? new DirectoryInfo(at) : new FileInfo(at);
                if (info.LinkTarget == null) continue;
                at = Path.GetFullPath((info.ResolveLinkTarget(returnFinalTarget: true) ?? info).FullName);
                led = true;
            }
            there = at;
            if (!led) break;
        }
        foreach (var name in rest) there = Path.Combine(there, name);
        return there;
    }

    /// <summary>Said when a file is there that Soro did not write, or that was changed since.</summary>
    public static string NotOurs(string path) =>
        $"{Path.GetFileName(path)} is there already, and is not as Soro wrote it (made otherwise, or changed since): it is not written over without being asked.";

    /// <summary>Writes the file beside itself, then puts it in its place, and notes it as Soro's.</summary>
    public static void Write(string path, Action<Stream> write)
    {
        var full = Path.GetFullPath(path);
        if (Path.GetDirectoryName(full) is { } directory) Directory.CreateDirectory(directory);
        PutInPlace.Write(full, write);
        Note(full);
    }

    record struct Entry(string Path, long Length, long Written);

    static List<Entry> Read()
    {
        // (Another that notes a file now holds the record for itself, for a moment: waited for, as `Note` waits. Read as
        // empty at once, a file Soro had written was said to be made otherwise: one export beside another, and a test
        // among the others, twice in some thousands of runs.)
        for (int tries = 0; ; tries++)
        {
            try
            {
                if (!File.Exists(Record)) return [];
                using var stream = new FileStream(Record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                return Parse(reader.ReadToEnd());
            }
            catch (IOException) when (tries < 20) { Thread.Sleep(50); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
        }
    }

    static List<Entry> Parse(string text)
    {
        var entries = new List<Entry>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.TrimEnd('\r').Split('\t');
            if (parts.Length == 3 && long.TryParse(parts[1], out var length) && long.TryParse(parts[2], out var written))
                entries.Add(new Entry(parts[0], length, written));
        }
        return entries;
    }

    // (Noting is a convenience: when the record cannot be written, the next export of the file asks, and nothing else.)
    static void Note(string full)
    {
        var info = new FileInfo(full);
        if (!info.Exists) return;
        try
        {
            if (Path.GetDirectoryName(Record) is { } directory) Directory.CreateDirectory(directory);
            // One process at a time: another that writes the record now is waited for a moment.
            FileStream? stream = null;
            for (int tries = 0; stream == null; tries++)
            {
                try { stream = new FileStream(Record, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) when (tries < 20) { Thread.Sleep(50); }
            }
            using (stream)
            {
                var entries = Parse(new StreamReader(stream, leaveOpen: true).ReadToEnd());
                entries.RemoveAll(e => string.Equals(e.Path, full, Workbook.PathComparison));
                entries.Add(new Entry(full, info.Length, info.LastWriteTimeUtc.Ticks));
                if (entries.Count > Kept) entries.RemoveRange(0, entries.Count - Kept);
                stream.SetLength(0);
                stream.Position = 0;
                using var writer = new StreamWriter(stream);
                foreach (var e in entries) writer.Write($"{e.Path}\t{e.Length}\t{e.Written}\n");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
