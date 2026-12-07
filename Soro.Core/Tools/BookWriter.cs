namespace Soro;

/// <summary>A change to the text of a book: <see cref="Old"/>, copied from the book as it stands, becomes <see cref="New"/>.</summary>
public sealed record TextEdit(string Old, string New, bool All = false);

/// <summary>
/// Writes a book only when it can be read: a book that does not parse, or names a table, a column
/// or a file that is not there, is refused with what to fix, and the file stays as it was. What the
/// data makes of it (an empty cell, a check that does not hold) is written and reported: that is
/// what a book is for.
/// </summary>
public static class BookWriter
{
    public static (bool Written, string Message) Propose(string path, string? text, IReadOnlyList<TextEdit>? edits, int rows = 5)
    {
        if (!path.EndsWith(".soro", StringComparison.OrdinalIgnoreCase)) return (false, "A book's file name ends with .soro.");
        bool hasEdits = edits is { Count: > 0 };
        if ((text != null) == hasEdits) return (false, "Give either `text` (the whole book) or `edits` (changes to the book as it stands).");

        var result = text ?? "";
        if (hasEdits)
        {
            if (!File.Exists(path)) return (false, $"No book at {path} to edit (a book that could not be read was not written): propose its whole `text`, with the fixes.");
            result = File.ReadAllText(path).Replace("\r\n", "\n");
            for (int i = 0; i < edits!.Count; i++)
            {
                var old = edits[i].Old.Replace("\r\n", "\n");
                int count = old.Length == 0 ? 0 : result.Split(old).Length - 1;
                if (count == 0) return (false, $"Nothing was written. Edit {i + 1}: `old` is not in the book. Copy it exactly from soro_readBook's source.");
                if (count > 1 && !edits[i].All) return (false, $"Nothing was written. Edit {i + 1}: `old` occurs {count} times. Add a line around it so it occurs once, or set `all`.");
                result = result.Replace(old, edits[i].New.Replace("\r\n", "\n"));
            }
        }
        if (!result.EndsWith('\n')) result += "\n";

        var full = Path.GetFullPath(path);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var wb = new Workbook(result, Path.GetDirectoryName(full)!);
        var took = clock.Elapsed;
        var blocking = wb.Diagnostics.Where(d => d.Severity == Severity.Error && (d.Code.StartsWith("SR1") || d.Code.StartsWith("SR2"))).ToList();
        if (blocking.Count > 0)
            return (false, $"Not written: the book cannot be read as it stands. Fix these and propose it again"
                + (File.Exists(full) ? " (the book on the disk is as it was)" : ": there is no file yet, so give the whole `text` again (`edits` change a book that is on the disk)")
                + $".\n\n{string.Join("\n", blocking)}");

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, result);
        return (true, $"Written: {full} {TextReport.Took(wb, took)}\n\n{TextReport.Render(wb, rows)}");
    }
}
