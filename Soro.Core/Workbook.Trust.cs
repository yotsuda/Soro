using System.Text.RegularExpressions;

namespace Soro;

public sealed partial class Workbook
{
    // ---- what the numbers of a book stand on, told where it is always in sight (DESIGN.md §11.476) ----

    // The preview says at its foot, whatever tab is in front: how many of the checks hold, how many findings there are,
    // and as of when the files were read. Pressed, the checks are listed, each with the rows it is of: those a check
    // under a table does not hold for, those a claim at the margin counted.

    /// <summary>
    /// What a page says of the book, counted: how many things it quotes (`{{ … }}`), how many of them the book could
    /// not answer, and of what it claims (`{{ check … }}`) how many there are and how many hold (`Less`, `Nothing`:
    /// of those that hold, the ones whose sign is `✓?` and `–`). Said over the page's line in the editor: a page is
    /// what is handed on, and whether its numbers stand is asked of it first.
    /// </summary>
    public (int Quotes, int Unanswered, int Claims, int Held, int Less, int Nothing) PageSays(Syntax.PageDecl page)
    {
        int quotes = 0, unanswered = 0, claims = 0, held = 0, less = 0, nothing = 0;
        foreach (var text in page.Texts.Select(t => t.Text))
        {
            // (Put together, if nothing has asked for it yet: the counts are kept with what was made.)
            Embedded(text);
            quotes += _spans.GetValueOrDefault(text)?.Count(s => s[7] >= 1) ?? 0;
            unanswered += _unanswered.GetValueOrDefault(text)?.Count(f => f.Code == "SR257") ?? 0;
            if (_claims.TryGetValue(text, out var of)) { claims += of.All; held += of.Held; less += of.Less; nothing += of.Nothing; }
        }
        return (quotes, unanswered, claims, held, less, nothing);
    }

    /// <summary>Whether <see cref="RowsOfCheck"/> has rows to tell of a check: nothing is calculated.</summary>
    public bool CheckTellsRows(CheckResult c) => c.Table != null ? c.Failed > 0 : TellsRows(c.Decl.Formula.Text);

    /// <summary>
    /// The rows a check (by its place among <see cref="Checks"/>) is of, as <see cref="RowsOfQuote"/> tells those of a
    /// quote: of a check under a table, the rows it does not hold for; of a claim at the margin, the rows its aggregate
    /// went over (`count(T where …) = 0`: the rows counted, which are those that should not be there; `all(…)`: the
    /// rows it does not hold for). Null: a check of no such rows.
    /// </summary>
    public (TableData Table, int[] Rows, string Said, int Held)? RowsOfCheck(int index)
    {
        if (index < 0 || index >= Checks.Count) return null;
        var c = Checks[index];
        if (c.Table == null) return RowsOfQuote(c.Decl.Formula.Text);
        if (c.FailedRows.Count == 0 || FindTable(c.Table) is not { Built: true } source) return null;
        var list = c.FailedRows.ToArray();
        Tabbed(ref source, list);
        return (source, list, Regex.Replace(c.Decl.Formula.Text, @"\s+", " ").Trim(), 0);
    }

    // Rows of a table as rows of the table that has a tab, where a row can be gone to: a subset has none, nor has the
    // table without a name a `where` makes for a pivot.
    void Tabbed(ref TableData source, int[] rows)
    {
        while ((source.Decl.Subset || !ReferenceEquals(FindTable(source.Name), source)) && source.Source is { } under)
        {
            for (int i = 0; i < rows.Length; i++) rows[i] = source.SourceRow(rows[i]);
            source = under;
        }
    }

    /// <summary>
    /// A row's name, where the rows of its table have names (their keys, as they are shown): what the row showed before
    /// is found by it (<see cref="Watched"/>, DESIGN.md §11.478). Null of a table whose rows have none: a place in a
    /// file is another row's when a line is put in above it.
    /// </summary>
    public string? RowNamed(TableData t, int row) => KeysOf(t).Count == 0 ? null : LabelShown(t, row);

    /// <summary>A file the book reads, by the name a place says it by, and when it was written last (null: not to be told).</summary>
    public sealed record FileRead(string Name, DateTime? Written);

    /// <summary>
    /// The files the book reads as they stand: how many, and the <paramref name="most"/> written last, the last first.
    /// Of a file within an archive (a zip, a `.gz`, a sheet of a workbook, a table of a database), when the archive
    /// was written: what was unpacked of it here is written when it is read.
    /// </summary>
    public (int Files, List<FileRead> Latest) FilesAsTheyStand(int most = 50)
    {
        var all = new List<FileRead>();
        foreach (var file in DataFiles)
        {
            DateTime? written = null;
            try
            {
                var shown = Packed.Shown(file);
                var on = shown == file ? new FileInfo(file) : Packed.Into(shown)?.Archive;
                if (on is { Exists: true }) written = on.LastWriteTime;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
            all.Add(new FileRead(FileName(file), written));
        }
        return (all.Count, [.. all.OrderByDescending(f => f.Written ?? DateTime.MinValue).ThenBy(f => f.Name, StringComparer.Ordinal).Take(most)]);
    }
}
