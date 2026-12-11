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
    /// <summary>Writes the table (UTF-8 with its mark, so that Excel reads it; CRLF). Answers with how many rows were written.</summary>
    public static int Write(Workbook wb, TableData t, string path)
    {
        var columns = t.Shown;
        return Written(path, columns.Select(c => c.Name), Enumerable.Range(0, t.RowCount).Select(r => columns.Select(c => Text(wb, wb.GetCell(t, r, c)))));
    }

    /// <summary>Writes a view as a CSV file: its cells as they are copied to a spreadsheet (numbers without units and commas).</summary>
    public static int Write(ViewTable view, string path) =>
        Written(path, view.Columns, view.Plain.Count == view.Rows.Count ? view.Plain : view.Rows);

    static int Written(string path, IEnumerable<string> names, IEnumerable<IEnumerable<string>> rows)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20);
        using var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16) { NewLine = "\r\n" };
        void Line(IEnumerable<string> cells)
        {
            bool first = true;
            foreach (var text in cells)
            {
                if (!first) writer.Write(',');
                first = false;
                if (text.Length == 0) continue;
                if (text.AsSpan().IndexOfAny(",\"\r\n") < 0 && text[0] != ' ' && text[^1] != ' ') writer.Write(text);
                else { writer.Write('"'); writer.Write(text.Replace("\"", "\"\"")); writer.Write('"'); }
            }
            writer.Write("\r\n");
        }
        Line(names);
        int count = 0;
        foreach (var row in rows) { Line(row); count++; }
        return count;
    }

    /// <summary>
    /// A page of the book as Markdown: its texts, what each quotes (`{{ … }}`) put in as the preview shows it, an empty
    /// line between them. A text that quotes nothing is as it is written.
    /// </summary>
    public static string Page(Workbook wb, Syntax.PageDecl page) =>
        string.Join("\n\n", page.Texts.Select(t => wb.Embed(t.Text).Trim('\n'))) + "\n";

    // A value as a cell of a CSV file: as a book reads it back. (A ratio as a number, 0.25: `25%` is how it is shown.)
    static string Text(Workbook wb, Value v) => v switch
    {
        EmptyValue => "",
        ErrorValue e => "#" + e.Code,
        NumberValue n => n.N.ToString("0.############################", CultureInfo.InvariantCulture),
        _ => wb.KeyText(v),
    };
}
