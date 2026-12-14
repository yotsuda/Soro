using Soro.Syntax;

namespace Soro;

/// <summary>
/// One tab of a book written out by itself, beside the book (`BOOK-TAB.md`, `BOOK-TAB.csv`) or where it is said: a page
/// as Markdown, what its texts quote put in as the preview shows it; a table or a view as a CSV file of its values.
/// The same for the preview's Export button, `soro export --tab` and soro_export. (A page was copied out of an answer
/// by hand to be sent on, the `| ` before its lines taken off, and changed on the way. Soro-Lab F0009.)
/// </summary>
public static class TabExport
{
    /// <summary>
    /// What came of it. <paramref name="Path"/>: where it was written (null: not written). <paramref name="Exists"/>: a
    /// file is there that Soro did not write as it is, and it was not said to write over it. <paramref name="Error"/>:
    /// why else not. Of a page: its <paramref name="Markdown"/> as written, and what it quotes that was not answered or
    /// does not hold (<paramref name="Findings"/>). Of a table or a view: how many <paramref name="Rows"/>.
    /// </summary>
    public sealed record Written(string? Path, bool Page = false, int? Rows = null, string? Markdown = null, IReadOnlyList<Diagnostic>? Findings = null, string? Exists = null, string? Error = null);

    /// <summary>The tabs there are to write out: the tables, the views, the pages.</summary>
    public static string[] Tabs(Workbook book) =>
        [.. book.Tables.Select(t => t.Name).Concat(Variants.Views(book).Select(v => v.Name)).Concat(book.Decl.Pages.Select(g => g.Name))];

    /// <summary>The pages of a book, by their names.</summary>
    public static string[] Pages(Workbook book) => [.. book.Decl.Pages.Select(g => g.Name)];

    /// <summary>Where a tab is written when no place is said: beside the book, `BOOK-TAB.md` of a page, `BOOK-TAB.csv` of a table or a view.</summary>
    public static string PathOf(Workbook book, string bookPath, string tab) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(bookPath)) ?? ".", $"{Path.GetFileNameWithoutExtension(bookPath)}-{tab}.{(book.Decl.Pages.Any(g => g.Name == tab) ? "md" : "csv")}");

    public static Written Write(Workbook book, string bookPath, string tab, string? output = null, bool overwrite = false, bool guardFormulas = false)
    {
        var table = book.FindTable(tab);
        var view = table == null ? Variants.Views(book).FirstOrDefault(v => v.Name == tab) : null;
        var page = table == null && view == null ? book.Decl.Pages.FirstOrDefault(g => g.Name == tab) : null;
        if (table == null && view == null && page == null) return new Written(null, Error: $"The book has no table, view or page '{tab}'.");
        var path = Path.GetFullPath(output is { Length: > 0 } ? output : PathOf(book, bookPath, tab));
        try
        {
            // Never over a file the book reads: that would be its data written over with what was made of it.
            if (book.DataFiles.Any(f => string.Equals(Path.GetFullPath(f), path, StringComparison.OrdinalIgnoreCase)))
                return new Written(null, Error: $"{Path.GetFileName(path)} is a file the book reads: it is not written over. Choose another name.");
            if (!overwrite && !Exported.MayWrite(path)) return new Written(null, Exists: path);
            if (page != null)
            {
                string markdown = CsvExport.Page(book, page);
                Exported.Write(path, stream => { using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), leaveOpen: true); writer.Write(markdown); });
                // (What the page quotes that is said in its place, a `⚠` or a `✗` among its lines: told with the page, to
                // the one who sends it on.)
                var lines = page.Texts.Select(t => (From: book.LineOf(t.At) + 1, To: book.LineOf(t.At) + 1 + t.Text.Count(ch => ch == '\n'))).ToList();
                var findings = book.QuoteFindings().Where(d => d.Severity != Severity.Info && lines.Any(l => d.Line >= l.From && d.Line <= l.To)).ToList();
                return new Written(path, Page: true, Markdown: markdown, Findings: findings);
            }
            int rows = table != null ? CsvExport.Write(book, table, path, guardFormulas) : CsvExport.Write(view!, path, guardFormulas);
            return new Written(path, Rows: rows);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new Written(null, Error: e.Message);
        }
    }
}
