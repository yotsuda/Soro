using System.Globalization;
using System.Text;

namespace Soro;

/// <summary>
/// `each file` under a table that names files: a row for each file, of what its folder says of it, and nothing read of what
/// it holds. So the files Soro does not read (a program's binary logs) are counted and named by the book, as any rows are,
/// and what a page says of them follows the folder: "21 files are not read" was typed into page after page, no formula
/// having it. DESIGN.md §11.417.
///
/// Its columns: `file` (the name), `size` (bytes) and `modified` (when it was last written, with the zone of this machine, as
/// a log that writes its own says it). Where it is, is said as of any table's rows: folder(), path(), `filename "…"`.
/// </summary>
public static class FilesEach
{
    /// <summary>The columns, in their order.</summary>
    public static readonly IReadOnlyList<string> Columns = ["file", "size", "modified"];

    /// <summary>
    /// The folder some files are in, as it is shown (within an archive, the archive in its path); of files in several, the
    /// one they are all under, and how many they are in. Null: no file, or none they share (two drives). What a table of
    /// files is looked at for is where they are: the names say `*.odl`, and the reader is to go there. DESIGN.md §11.424.
    /// </summary>
    public static (string Folder, int Folders)? Folder(IReadOnlyList<string> files)
    {
        var folders = files.Select(f => Path.GetDirectoryName(Packed.Shown(f))).OfType<string>().Distinct(Workbook.PathComparer).ToList();
        if (folders.Count == 0) return null;
        string[] shared = folders[0].Split(Path.DirectorySeparatorChar);
        foreach (var folder in folders.Skip(1))
        {
            string[] parts = folder.Split(Path.DirectorySeparatorChar);
            int same = 0;
            while (same < shared.Length && same < parts.Length && Workbook.PathComparer.Equals(shared[same], parts[same])) same++;
            shared = shared[..same];
        }
        if (shared.Length == 0 || shared is [""]) return null;
        // (`C:` alone is the drive's folder.)
        string under = string.Join(Path.DirectorySeparatorChar, shared);
        return (shared.Length == 1 && under.EndsWith(':') ? under + Path.DirectorySeparatorChar : under, folders.Count);
    }

    /// <summary>The same, as an answer says it after where the rows are from: `, a row a file (nothing of what it holds is read), in C:\logs`.</summary>
    public static string Said(IReadOnlyList<string> files) =>
        ", a row a file (nothing of what it holds is read)" + (Folder(files) is var (folder, folders) ? folders == 1 ? $", in {folder}" : $", in {folders} folders under {folder}" : "");

    /// <summary>What a change of its rows is answered with.</summary>
    public static string ReadOnly(string table) => $"The rows of '{table}' are files (`each file`), which Soro lists and does not write. Nothing was changed.";

    /// <summary>The one row of a file, as a CSV file with the names of the columns over it: made of its name, size and time alone.</summary>
    public static string Csv(FileInfo file)
    {
        var name = Path.GetFileName(Packed.Shown(file.FullName));
        var modified = new DateTimeOffset(file.LastWriteTime).ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture);
        return MadeFiles.Of(file, "file", $"{name}\n{modified}", ".csv", made =>
            File.WriteAllText(made, $"{string.Join(',', Columns)}\n\"{name.Replace("\"", "\"\"")}\",{file.Length.ToString(CultureInfo.InvariantCulture)},{modified}\n", new UTF8Encoding(true)));
    }
}
