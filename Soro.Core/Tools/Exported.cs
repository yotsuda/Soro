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
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soro", "exported.tsv");

    const int Kept = 500;       // the most noted: the latest

    /// <summary>Whether the file may be written: it is not there, or it is as Soro last wrote it.</summary>
    public static bool MayWrite(string path)
    {
        var full = Path.GetFullPath(path);
        var info = new FileInfo(full);
        if (!info.Exists) return true;
        return Read().Any(e => string.Equals(e.Path, full, StringComparison.OrdinalIgnoreCase)
            && e.Length == info.Length && e.Written == info.LastWriteTimeUtc.Ticks);
    }

    /// <summary>Said when a file is there that Soro did not write, or that was changed since.</summary>
    public static string NotOurs(string path) =>
        $"{Path.GetFileName(path)} is there already, and is not as Soro wrote it (made otherwise, or changed since): it is not written over without being asked.";

    /// <summary>Writes the file beside itself, then puts it in its place, and notes it as Soro's.</summary>
    public static void Write(string path, Action<Stream> write)
    {
        var full = Path.GetFullPath(path);
        if (Path.GetDirectoryName(full) is { } directory) Directory.CreateDirectory(directory);
        var temp = full + ".soro-saving";
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20)) write(stream);
            PutInPlace.Of(temp, full);
        }
        catch
        {
            try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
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
                entries.RemoveAll(e => string.Equals(e.Path, full, StringComparison.OrdinalIgnoreCase));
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
