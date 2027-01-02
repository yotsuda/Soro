using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Soro;

/// <summary>
/// What is made of a file so that it can be read as CSV (rows of JSON, columns at fixed places, a log by a pattern),
/// kept on the disk from one run to the next: a server that starts again reads only the files that changed. (609 logs
/// of 10.8 GB made 1.5 million rows: each start read them all again, to keep 1 % of their bytes.)
///
/// A made file is named by what it is made of and how: the file's path, its length and the time it was written, and
/// what the book says of it (a pattern, widths, columns). So it never changes: a file that changes has another name,
/// and what was made of it before stays for whoever still reads it, until it is swept. It is written under a name of
/// its own and then moved to its name, so that two that make it at once (two servers, two threads) each get a whole
/// one.
/// </summary>
public static class MadeFiles
{
    /// <summary>
    /// What is made, as it is written. Made of the same file, another version of a maker must not be read as this one:
    /// one more, whenever what a maker writes changes.
    /// </summary>
    const int Version = 10;     // (10: the lines of a text of columns at fixed places are written beside the CSV made of it, §11.522. 9: the mark of a cell that was cut tells what it leaves out, `, rest 3fa9c21b77e0`, §11.466. 8: a blank and `Z:` after a time is no zone, §11.365. 7: a level of a format takes a `:` or `!` after it, §11.318. 6: a time takes the zone written a blank after it, §11.258. 5: a space of a pattern finds any kind of space, §11.166. 4: which files are read as UTF-8, and times written their own way: DESIGN.md §11.148, §11.151)

    /// <summary>
    /// The ending of a file a maker may write beside the one it makes, at the path it is given with this after it: what
    /// it knows of what it made that the made file does not hold (of a log read by a pattern, how many of its lines were
    /// read). Kept, used and swept with the made file.
    /// </summary>
    public const string Beside = ".read";

    /// <summary>The folder they are kept in. (The tests keep theirs apart.)</summary>
    internal static string Root { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Soro", "made");

    /// <summary>
    /// A number of this machine's own, made by chance once and kept with the made files: what is told of a text by a
    /// number that is written out (the mark of a cell that was cut tells what it leaves out, PatternRows) is told with
    /// it, so that the number says nothing of the text to one who has not this. (Without it, a short secret past the
    /// cut could be guessed and the guess held against the number, in a book that masks secrets.) A made file is named
    /// by it too: with another, all are made again, and none of one is read beside one of the other.
    /// </summary>
    internal static ulong Key
    {
        get
        {
            if (_key is { } known && ReferenceEquals(known.Root, Root)) return known.Key;
            lock (Making)
            {
                var root = Root;
                var file = Path.Combine(root, KeyFile);
                byte[]? held = null;
                for (int tried = 0; tried < 2 && held == null; tried++)
                {
                    try { if (File.ReadAllBytes(file) is { Length: 8 } read) { held = read; break; } }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    // (Written whole under a name of its own and moved there: of two that make it at once, one is kept, and read by both.)
                    var made = RandomNumberGenerator.GetBytes(8);
                    var temp = Temp(file);
                    try
                    {
                        Directory.CreateDirectory(root);
                        File.WriteAllBytes(temp, made);
                        File.Move(temp, file);
                        held = made;
                    }
                    catch (IOException) when (File.Exists(file)) { Delete(temp); }
                    // (Nowhere to keep it: for this process alone, which can keep no made file either.)
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Delete(temp); held = made; }
                }
                var key = BitConverter.ToUInt64(held ?? RandomNumberGenerator.GetBytes(8));
                _key = new KeyOf(root, key);
                return key;
            }
        }
    }

    sealed record KeyOf(string Root, ulong Key);
    static volatile KeyOf? _key;
    const string KeyFile = "key";

    /// <summary>Not used for so long, a made file is swept.</summary>
    static readonly TimeSpan Unused = TimeSpan.FromDays(30);

    /// <summary>All made files together, at most: past it, those used longest ago are swept.</summary>
    const long MostBytes = 4L << 30;

    // Of what this process was given: the length and the time of the file each was made of (see IsOf).
    static readonly ConcurrentDictionary<string, (long Length, DateTime Written)> Given = new(Workbook.PathComparer);

    /// <summary>
    /// The file made of <paramref name="source"/> as it stands, by <paramref name="kind"/> (the maker) and
    /// <paramref name="how"/> (all else its content depends on): the one kept, or made now by <paramref name="make"/>,
    /// which writes the file whose path it is given.
    /// </summary>
    public static string Of(FileInfo source, string kind, string how, string ending, Action<string> make)
    {
        // (How long the file is and when it was written, read once for all who ask of this FileInfo: it reads them from
        // the disk when first asked, and of several asking at once, side by side, one could be told a length of nothing
        // while another was reading. That one made the file again, under another name: 8 times in 400.)
        long length;
        DateTime written;
        lock (source) { length = source.Length; written = source.LastWriteTimeUtc; }
        var made = Path.Combine(Root, Name(source, length, written, kind, how) + ending);
        // (Made once in this process, whoever asks: the files of a table are asked for side by side, and each of them for
        // the keys of all.)
        lock (Making.GetOrAdd(made, _ => new object()))
        {
            // (Seen there and said to be used today, by this process: a made file does not change, and it is swept only
            // when it is a month unused or among the least used of too many. Not asked of the disk again: a book asks for
            // the files of its tables at every version, 609 of them, three times each.)
            if (Seen.TryGetValue(made, out var seen) && DateTime.UtcNow - seen < TimeSpan.FromDays(1)) { }
            else if (File.Exists(made)) Used(made);
            else
            {
                Directory.CreateDirectory(Root);
                var temp = Temp(made);
                try
                {
                    make(temp);
                    // (What stands beside it first: where the made file is, that is too.)
                    if (File.Exists(temp + Beside)) File.Move(temp + Beside, made + Beside, overwrite: true);
                    File.Move(temp, made);
                    Seen[made] = DateTime.UtcNow;
                }
                // (Another process made it meanwhile: the same, whole. And is reading it by now: what stands beside it,
                // held open there, is not to be written over, which Windows says as access denied and not as a file
                // that is there. A question of a folder of logs another server was reading "did not get through" so.
                // Soro-Lab r152, DESIGN.md §11.538.)
                catch (Exception e) when (e is IOException or UnauthorizedAccessException && File.Exists(made)) { Delete(temp); Delete(temp + Beside); }
                catch { Delete(temp); Delete(temp + Beside); throw; }
            }
        }
        Given[made] = (length, written);
        return made;
    }

    static readonly ConcurrentDictionary<string, object> Making = new(Workbook.PathComparer);

    /// <summary>A file to write beside the made files (a piece of one being made): swept if left.</summary>
    public static string Temp(string near) => $"{near}.{Environment.ProcessId}-{Guid.NewGuid():N}.tmp";

    /// <summary>Whether <paramref name="made"/> was made of the file at <paramref name="path"/> as it stands now.</summary>
    public static bool IsOf(string path, string made)
    {
        var info = new FileInfo(path);
        return info.Exists && Given.TryGetValue(made, out var of) && of.Length == info.Length && of.Written == info.LastWriteTimeUtc && File.Exists(made);
    }

    static string Name(FileInfo source, long length, DateTime written, string kind, string how)
    {
        // (The same file, however its path is written: on Windows, in any case.)
        var path = OperatingSystem.IsWindows() ? source.FullName.ToUpperInvariant() : source.FullName;
        var said = $"{Version}\n{Key:x}\n{kind}\n{path}\n{length}\n{written.Ticks}\n{how}";
        return $"{kind}-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(said)).AsSpan(0, 16))}";
    }

    // A made file is used: so it is the last to be swept. (Its time of last access says so, told at most once a day: the
    // files of a table are asked for at every version of a book. Not its time of writing: by that, one that is open is
    // read again.)
    static void Used(string made)
    {
        try
        {
            var now = DateTime.UtcNow;
            var last = File.GetLastAccessTimeUtc(made);
            if (now - last > TimeSpan.FromDays(1)) File.SetLastAccessTimeUtc(made, last = now);
            Seen[made] = last;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A folder of unpacked files (<see cref="Packed"/>) is used: said as of a made file, by the file in it that says what it holds.</summary>
    internal static void UsedFolder(string folder)
    {
        var mark = Packed.Mark(folder);
        if (Seen.TryGetValue(mark, out var seen) && DateTime.UtcNow - seen < TimeSpan.FromDays(1)) return;
        Used(mark);
    }

    // The made files this process has seen, each with the time it was last said to be used then.
    static readonly ConcurrentDictionary<string, DateTime> Seen = new(Workbook.PathComparer);

    /// <summary>As a process that starts: nothing seen yet. (A test, of what happens on another day.)</summary>
    internal static void Forget() => Seen.Clear();

    static void Delete(string file)
    {
        try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Sweeps the made files not used for a month, then those used longest ago while all are past their most; and
    /// what a process left half made (an hour old). Called when a server starts. Answers with how many were deleted.
    /// </summary>
    public static int Sweep()
    {
        int deleted = 0;
        try
        {
            if (!Directory.Exists(Root)) return 0;
            var now = DateTime.UtcNow;
            var kept = new List<FileInfo>();
            foreach (var file in new DirectoryInfo(Root).EnumerateFiles())
            {
                // (What stands beside a made file goes with it; left without one, it goes.)
                if (file.Name.EndsWith(Beside, StringComparison.OrdinalIgnoreCase))
                {
                    if (!File.Exists(file.FullName[..^Beside.Length]) && now - file.LastWriteTimeUtc > TimeSpan.FromHours(1)) Delete(file.FullName);
                    continue;
                }
                // (What says what a folder of unpacked files holds goes with the folder, below; left without one, it goes.)
                if (Packed.IsFolder(file.Name) && Packed.Mark("") is var mark && file.Name.EndsWith(mark, StringComparison.Ordinal))
                {
                    if (!Directory.Exists(file.FullName[..^mark.Length]) && now - file.LastWriteTimeUtc > TimeSpan.FromHours(1)) Delete(file.FullName);
                    continue;
                }
                if (file.Name == KeyFile) continue;
                bool half = file.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
                if (half ? now - file.LastWriteTimeUtc > TimeSpan.FromHours(1) : now - file.LastAccessTimeUtc > Unused) { if (Gone(file)) deleted++; }
                else if (!half) kept.Add(file);
            }
            // The folders of unpacked files (Packed): used when the file in each that says what it holds was; as large as all
            // their files. (One left without it, half made an hour ago, goes.)
            var folders = new List<(DirectoryInfo Folder, DateTime Used, long Length)>();
            foreach (var folder in new DirectoryInfo(Root).EnumerateDirectories())
            {
                if (!Packed.IsFolder(folder.Name)) continue;
                var mark = new FileInfo(Packed.Mark(folder.FullName));
                var used = mark.Exists ? mark.LastAccessTimeUtc : folder.LastWriteTimeUtc;
                if (now - used > (mark.Exists ? Unused : TimeSpan.FromHours(1))) { if (GoneFolder(folder)) deleted++; continue; }
                folders.Add((folder, used, folder.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)));
            }
            long bytes = kept.Sum(f => f.Length) + folders.Sum(f => f.Length);
            var all = kept.Select(f => (Used: f.LastAccessTimeUtc, f.Length, Go: (Func<bool>)(() => Gone(f))))
                .Concat(folders.Select(f => (f.Used, f.Length, Go: (Func<bool>)(() => GoneFolder(f.Folder)))));
            foreach (var one in all.OrderBy(f => f.Used))
            {
                if (bytes <= MostBytes) break;
                bytes -= one.Length;
                if (one.Go()) deleted++;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return deleted;

        static bool GoneFolder(DirectoryInfo folder)
        {
            try { Seen.TryRemove(Packed.Mark(folder.FullName), out _); folder.Delete(recursive: true); Delete(Packed.Mark(folder.FullName)); return true; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }

        static bool Gone(FileInfo file)
        {
            try { file.Delete(); Delete(file.FullName + Beside); Seen.TryRemove(file.FullName, out _); return true; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
    }
}
