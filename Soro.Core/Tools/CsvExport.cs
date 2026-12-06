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
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20);
        using var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16) { NewLine = "\r\n" };
        var columns = t.Shown;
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
        Line(columns.Select(c => c.Name));
        for (int r = 0; r < t.RowCount; r++)
            Line(columns.Select(c => Text(wb, wb.GetCell(t, r, c))));
        return t.RowCount;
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
