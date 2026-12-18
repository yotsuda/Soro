using System.Globalization;
using System.Text;

namespace Soro;

/// <summary>
/// A table of a book written as a CSV file: the columns it shows, every row, the values as a CSV file holds them
/// (a number without its unit and without separators of thousands, a date as 2027-01-31), so that the file reads
/// the same in a spreadsheet and in another book. What a table read from a log, from rows of JSON or from a text of
/// columns at fixed places holds becomes a plain CSV file this way; a calculated column is written as what it came to.
/// </summary>
public static class CsvExport
{
    /// <summary>
    /// Writes the table (UTF-8 with its mark, so that Excel reads it; CRLF), its cells as a book reads them back, with what
    /// the book masks hidden (as everywhere the table leaves the book: DESIGN.md §11.308). Answers with how many rows were
    /// written. <paramref name="guardFormulas"/>: a text that is no number and starts with = + - @, or any that starts with
    /// a tab or a carriage return (which Excel would run as a formula, `=HYPERLINK(…)` from a log) is written with a '
    /// before it, which Excel shows as the text and does not run. Off by default: the file holds what the table holds (the
    /// reader's choice, `soro.export.csvGuardFormulas`).
    /// </summary>
    public static int Write(Workbook wb, TableData t, string path, bool guardFormulas = false)
    {
        var columns = t.Shown;
        return Written(path, columns.Select(c => c.Name), Enumerable.Range(0, t.RowCount).Select(r => columns.Select(c => Cell(r, c))), guardFormulas);

        string Cell(int r, Column c)
        {
            var v = wb.GetCell(t, r, c);
            return wb.Exported(t, v, c, Text(wb, v));
        }
    }

    /// <summary>Writes a view as a CSV file: its cells as they are copied to a spreadsheet (numbers without units and commas).</summary>
    public static int Write(ViewTable view, string path, bool guardFormulas = false) =>
        Written(path, view.Columns, view.Plain.Count == view.Rows.Count ? view.Plain : view.Rows, guardFormulas);

    // (And one that starts with a tab or a carriage return, number or not: OWASP names them too, as what may stand before
    // a formula and be passed over. A book trims the cells it reads: such a cell comes another way, if at all.)
    internal static string Guarded(string cell) =>
        cell.Length > 0 && (cell[0] is '\t' or '\r' || cell[0] is '=' or '+' or '-' or '@' && !decimal.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) ? "'" + cell : cell;

    static int Written(string path, IEnumerable<string> names, IEnumerable<IEnumerable<string>> rows, bool guardFormulas)
    {
        int count = 0;
        Exported.Write(path, stream =>
        {
            using var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16, leaveOpen: true) { NewLine = "\r\n" };
            void Line(IEnumerable<string> cells)
            {
                bool first = true;
                foreach (var cell in cells)
                {
                    if (!first) writer.Write(',');
                    first = false;
                    if (cell.Length == 0) continue;
                    var text = guardFormulas ? Guarded(cell) : cell;
                    if (text.AsSpan().IndexOfAny(",\"\r\n") < 0 && text[0] != ' ' && text[^1] != ' ') writer.Write(text);
                    else { writer.Write('"'); writer.Write(text.Replace("\"", "\"\"")); writer.Write('"'); }
                }
                writer.Write("\r\n");
            }
            Line(names);
            foreach (var row in rows) { Line(row); count++; }
        });
        return count;
    }

    /// <summary>
    /// A page of the book as Markdown: its texts, what each quotes (`{{ … }}`) put in as the preview shows it, an empty
    /// line between them. A text that quotes nothing is as it is written. For its reader: a claim that holds is the
    /// sentence alone, without its ✓ (<see cref="Workbook.EmbedForReaders(string)"/>).
    /// </summary>
    /// <param name="sources">
    /// Each quote that was answered is given a footnote that says what it was worked out from (<see cref="Workbook.SourcesOf"/>),
    /// numbered in the order they stand, the same question the same footnote; the footnotes after the texts. For a reader
    /// who has not the book to put the cursor on a number in (DESIGN.md §11.230).
    /// </param>
    /// <param name="evidence">
    /// After the texts, the rows the page rests on as their files have them, with the lines around them (<see cref="Workbook.Evidence"/>).
    /// </param>
    public static string Page(Workbook wb, Syntax.PageDecl page, bool sources = false, bool evidence = false)
    {
        string after = evidence ? "\n\n" + wb.Evidence().TrimEnd('\n') : "";
        if (!sources) return string.Join("\n\n", page.Texts.Select(t => wb.EmbedForReaders(t.Text).Trim('\n'))) + after + "\n";
        var marks = new Dictionary<string, int>(StringComparer.Ordinal);
        var notes = new List<string>();
        var told = new Dictionary<string, int>(StringComparer.Ordinal);
        string? Note(string question)
        {
            if (!marks.TryGetValue(question, out int n))
            {
                marks[question] = n = marks.Count + 1;
                notes.Add($"[^{n}]: {wb.SourcesOf(question, told, n)}");
            }
            return $"[^{n}]";
        }
        string body = string.Join("\n\n", page.Texts.Select(t => wb.EmbedForReaders(t.Text, Note).Trim('\n')));
        body += after;
        return notes.Count == 0 ? body + "\n" : $"{body}\n\n{string.Join("\n", notes)}\n";
    }

    // A value as a cell of a CSV file: as a book reads it back. (A ratio as a number, 0.25: `25%` is how it is shown.)
    static string Text(Workbook wb, Value v) => v switch
    {
        EmptyValue => "",
        ErrorValue e => "#" + e.Code,
        NumberValue n => n.N.ToString("0.############################", CultureInfo.InvariantCulture),
        _ => wb.KeyText(v),
    };
}
