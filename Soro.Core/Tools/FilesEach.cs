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
