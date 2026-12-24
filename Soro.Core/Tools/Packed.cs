using System.Collections.Concurrent;
using System.IO.Compression;
using System.IO.Enumeration;
using System.Security.Cryptography;
using System.Text;

namespace Soro;

/// <summary>
/// Files read as they were sent: a `.zip` is a folder (`case.zip/logs/*.log`, `logs/*.zip/**/*.log`), a `.gz` is the file
/// it holds (`app.1.log.gz` is read as `app.1.log`). Logs from a customer come packed, and unpacking them by hand put
/// another folder beside them each time (DESIGN.md §11.224).
///
/// What is read is unpacked once, beside the made files (<see cref="MadeFiles.Root"/>), into a folder named by the archive's
/// path, length and time of writing: so it never changes, and every reader reads it as any file (in outline, line by line,
/// a line again by its place). An archive that changes is another folder. Of a zip only the entries a pattern names are
/// unpacked, each the first time it is named. Where a row is from is said by the packed file (<see cref="Shown"/>): the
/// folder of the unpacked ones is no place a person knows.
/// </summary>
public static class Packed
{
    /// <summary>Of the folders: one more, whenever how a file is unpacked into them changes.</summary>
    const int Version = 4;      // (4: a log of Windows events, §11.324. 3: the NULs a text of a database ends with, §11.318. 2: the sheets of a workbook, with what is written beside each: §11.228)

    const string Prefix = "unpacked-";

    /// <summary>The file beside each folder that says which archive it holds, as it was (its path, length and time).</summary>
    const string Said = ".from";

    // Each folder of this process, by the archive it holds (the archive's whole path).
    static readonly ConcurrentDictionary<string, string> Sources = new(Workbook.PathComparer);
    static readonly ConcurrentDictionary<string, object> Making = new(Workbook.PathComparer);

    /// <summary>Whether a file is read as a folder.</summary>
    public static bool IsZip(string name) => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a file is read as the one it holds. (A tar is not: what it holds is many files, which Soro does not read.)</summary>
    public static bool IsGz(string name) => name.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) && !IsTar(name);

    /// <summary>A tar, packed or not: many files in one, which Soro does not read.</summary>
    public static bool IsTar(string name) =>
        name.EndsWith(".tar", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The path a person knows a file by: of a file unpacked here, the archive's path with the file's path in it after it
    /// (`C:\cases\case.zip\logs\Robot.log`); of a `.gz`, the `.gz`. Any other path as it is.
    /// </summary>
    public static string Shown(string path)
    {
        if (!path.StartsWith(MadeFiles.Root, Workbook.PathComparison)) return path;
        var rest = path[MadeFiles.Root.Length..].TrimStart('\\', '/');
        int cut = rest.IndexOfAny(['\\', '/']);
        if (cut < 0 || !rest.StartsWith(Prefix, StringComparison.Ordinal)) return path;
        var folder = Path.Combine(MadeFiles.Root, rest[..cut]);
        if (Source(folder) is not { } archive) return path;
        // (A .gz in a zip: the zip's, followed up.)
        archive = Shown(archive);
        // (A sheet of a workbook: by the sheet's name, `成績.xlsx/課題1`. DESIGN.md §11.228.)
        if (Sheets.Is(archive)) return Path.Combine(archive, Sheets.Unescape(rest[(cut + 1)..]));
        // (A table of a database: by the table's name, `History/urls`. DESIGN.md §11.317.)
        if (Databases.Is(new FileInfo(archive))) return Path.Combine(archive, Databases.Unescape(rest[(cut + 1)..]));
        // (A log of Windows events: by the log, `System.evtx:12345`. DESIGN.md §11.324.)
        return IsGz(archive) || Evtx.Is(archive) ? archive : Path.Combine(archive, rest[(cut + 1)..]);
    }

    /// <summary>Whether a file is one unpacked here: read, never written.</summary>
    public static bool IsUnpacked(string path) => Shown(path) != path;

    /// <summary>Why a file unpacked here is not written (to say when something would): of what it was read out of, and how to write it.</summary>
    public static string NotWritten(string path)
    {
        var shown = Shown(path);
        return Databases.Holds(path) ? $"{shown} is a table of a database, which Soro reads and does not write to."
            : Evtx.Is(shown) ? $"{shown} is a log of Windows events, which Soro reads and does not write to."
            : $"{shown} is read out of an archive, which is not written into. Unpack it, and read the file from there.";
    }

    // The archive a folder holds: as this process unpacked it, or as the folder says.
    static string? Source(string folder)
    {
        if (Sources.TryGetValue(folder, out var known)) return known;
        try
        {
            var said = File.ReadAllLines(folder + Said);
            if (said.Length > 0) return Sources[folder] = said[0];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>
    /// Where a path goes into an archive: the archive (a zip that the path goes on in, or a `.gz` that is the path) and
    /// the rest of the path in it, by its parts. Null: the path is in no archive (or the archive is not there).
    /// </summary>
    public static (FileInfo Archive, string[] Inside)? Into(string full)
    {
        var parts = full.Replace('\\', '/').Split('/');
        for (int i = parts.Length; i >= 1; i--)
        {
            // (A workbook of Excel is a folder of its sheets; named alone, it is its one sheet. A database, which its first
            // bytes say and not its name (Chrome's `History`), is a folder of its tables. DESIGN.md §11.317.)
            bool named = IsZip(parts[i - 1]) || Sheets.Is(parts[i - 1]) || i == parts.Length && (IsGz(parts[i - 1]) || Evtx.Is(parts[i - 1]));
            var path = string.Join(Path.DirectorySeparatorChar, parts[..i]);
            if (path.EndsWith(':') || path.Length == 0) continue;
            // (No `*` in the archive's own name: a pattern lists the zips, and goes into each.)
            if (path.Contains('*') || path.Contains('?')) { if (named) return null; continue; }
            var info = new FileInfo(path);
            if (info.Exists && (named || Databases.Is(info))) return (info, parts[i..]);
        }
        return null;
    }

    /// <summary>
    /// The files of an archive a path names: of a `.gz`, what it holds; of a zip, the entries the rest of the path names
    /// (`*`, `?` within a name, `**` for any folders), each unpacked when first named, a `.gz` among them unpacked too.
    /// InvalidDataException: it cannot be read as one.
    /// </summary>
    /// <param name="whole">The files themselves (`each file`): a `.gz` or a log of events among them is itself, not what it holds.</param>
    public static FileInfo[] Files(FileInfo archive, string[] rest, bool whole = false)
    {
        if (IsGz(archive.Name)) return rest.Length == 0 ? [Gz(archive)] : [];
        if (Evtx.Is(archive.Name)) return rest.Length == 0 ? [Evtx.Table(archive)] : [];
        if (Sheets.Is(archive.Name)) return Sheets.Files(archive, rest, Unpacked(archive));
        if (Databases.Is(archive)) return Databases.Files(archive, rest, Unpacked(archive, Databases.Logs(archive)));
        if (rest.Length == 0) return [];
        var folder = Unpacked(archive);
        var found = new List<FileInfo>();
        try
        {
            using var zip = ZipFile.OpenRead(archive.FullName);
            foreach (var entry in zip.Entries)
            {
                // A folder, or a name that would be written outside the folder (`../x`, `C:/x`): none of its files.
                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) continue;
                var names = entry.FullName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (names.Length == 0 || names.Any(n => n is "." or ".." || n.Contains(':')) || entry.FullName.StartsWith('/')) continue;
                if (!Matches(names, 0, rest, 0)) continue;
                var target = Path.Combine([folder, .. names]);
                Unpack(target, entry.Length, temp => entry.ExtractToFile(temp, overwrite: true));
                var info = new FileInfo(target);
                found.Add(whole ? info : IsGz(info.Name) ? Gz(info) : Evtx.Is(info.Name) ? Evtx.Table(info) : info);
            }
        }
        catch (InvalidDataException e) { throw new InvalidDataException($"{archive.Name} cannot be read as a zip: {e.Message}", e); }
        return [.. found.OrderBy(f => f.FullName, StringComparer.Ordinal)];
    }

    /// <summary>The file a `.gz` holds, unpacked once. InvalidDataException: it is no gzip.</summary>
    public static FileInfo Gz(FileInfo gz)
    {
        var target = Path.Combine(Unpacked(gz), gz.Name[..^3]);
        try
        {
            Unpack(target, -1, temp =>
            {
                using var from = new GZipStream(new FileStream(gz.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), CompressionMode.Decompress);
                using var to = new FileStream(temp, FileMode.CreateNew, FileAccess.Write);
                from.CopyTo(to);
            });
        }
        catch (InvalidDataException e) { throw new InvalidDataException($"{gz.Name} cannot be read as gzip: {e.Message}", e); }
        return new FileInfo(target);
    }

    // A file unpacked to its place, when it is not there whole yet (of a known length: that length): written under a name of
    // its own and moved there, so that two who unpack it at once (two threads, two servers) each find a whole one. (What the
    // writer wrote beside it, at its name with MadeFiles.Beside after it, is moved first: where the file is, that is too.)
    internal static void Unpack(string target, long length, Action<string> write)
    {
        lock (Making.GetOrAdd(target, _ => new object()))
        {
            if (new FileInfo(target) is { Exists: true } there && (length < 0 || there.Length == length)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temp = MadeFiles.Temp(target);
            try
            {
                write(temp);
                if (File.Exists(temp + MadeFiles.Beside)) File.Move(temp + MadeFiles.Beside, target + MadeFiles.Beside, overwrite: true);
                File.Move(temp, target, overwrite: true);
            }
            catch (IOException) when (File.Exists(target)) { Delete(temp); Delete(temp + MadeFiles.Beside); }
            catch { Delete(temp); Delete(temp + MadeFiles.Beside); throw; }
        }
    }

    // The folder an archive is unpacked into, as it stands: made, and said to be used (it is swept as the made files are).
    // (`with`: what is written beside it that holds part of it, a database's log: when it changes, so does the folder.)
    internal static string Unpacked(FileInfo archive, params FileInfo[] with)
    {
        long length;
        DateTime written;
        lock (archive) { archive.Refresh(); length = archive.Length; written = archive.LastWriteTimeUtc; }
        var path = OperatingSystem.IsWindows() ? archive.FullName.ToUpperInvariant() : archive.FullName;
        var also = string.Concat(with.Select(f => { f.Refresh(); return f.Exists ? $"\n{f.Name}\n{f.Length}\n{f.LastWriteTimeUtc.Ticks}" : ""; }));
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{Version}\n{path}\n{length}\n{written.Ticks}{also}")).AsSpan(0, 16));
        var folder = Path.Combine(MadeFiles.Root, Prefix + hash);
        // (Asked whether it is still there: swept, it is made again.)
        if (!Sources.ContainsKey(folder) || !File.Exists(folder + Said))
        {
            lock (Making.GetOrAdd(folder, _ => new object()))
            {
                var said = folder + Said;
                if (!File.Exists(said))
                {
                    Directory.CreateDirectory(folder);
                    var temp = MadeFiles.Temp(said);
                    File.WriteAllText(temp, $"{archive.FullName}\n{length}\n{written:O}\n");
                    try { File.Move(temp, said); } catch (IOException) when (File.Exists(said)) { Delete(temp); }
                }
                Sources[folder] = archive.FullName;
            }
        }
        MadeFiles.UsedFolder(folder);
        return folder;
    }

    // Whether the names of an entry (from `at`) are those the parts of a pattern (from `of`) say: `*`, `?` within a name,
    // `**` any folders.
    static bool Matches(string[] names, int at, string[] parts, int of)
    {
        if (of == parts.Length) return at == names.Length;
        if (parts[of] == "**") return Matches(names, at, parts, of + 1) || at < names.Length && Matches(names, at + 1, parts, of);
        if (at == names.Length) return false;
        return FileSystemName.MatchesWin32Expression(FileSystemName.TranslateWin32Expression(parts[of]), names[at], ignoreCase: !OperatingSystem.IsLinux())
            && Matches(names, at + 1, parts, of + 1);
    }

    static void Delete(string file)
    {
        try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The prefix of the folders, for the sweeping (<see cref="MadeFiles.Sweep"/>).</summary>
    internal static bool IsFolder(string name) => name.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>The file of a folder whose time of access says when it was last used.</summary>
    internal static string Mark(string folder) => folder + Said;
}
