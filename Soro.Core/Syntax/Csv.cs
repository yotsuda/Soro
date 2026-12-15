using System.Text;

namespace Soro.Syntax;

/// <summary>
/// Fields of a line, by the rules the file is read by (see <see cref="CsvTree"/>): a quote opens a quoted field only at
/// the start of a field, "" inside is a quote, a single " closes it; a quote anywhere else is a plain character
/// (`5",6"` are two fields, inches). A field quoted whole is its value without the quotes; one with more after its
/// closing quote is its text as written.
/// A row written in a book (`- a, "x, y"`) is read the same, except that blanks may stand before a field's opening
/// quote (<c>row: true</c>). (The grid wrote into CSV lines by another reading, where any quote opened one: a cell of a
/// line with inches in it was written into the wrong place. A review of 0.2.0. DESIGN.md §11.217.)
/// </summary>
public static class Csv
{
    /// <summary>The records of rows written in a book, each line one (CRLF, LF, or CR alone, as old Macs wrote; a line break in quotes stays in its field), an optional BOM.</summary>
    public static List<string[]> Parse(string text) => [.. ParseLines(text).Select(r => r.Fields)];

    /// <summary>The records with the line each starts on (from 0), so a cell can be shown in its file. Read as rows written in a book are.</summary>
    public static List<(string[] Fields, int Line)> ParseLines(string text)
    {
        var rows = new List<(string[] Fields, int Line)>();
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        int line = 0, from = 0;
        while (true)
        {
            int start = line;
            // (The record runs to the first line break outside quotes.)
            int end = from;
            bool quoted = false, atStart = true;
            for (; end < text.Length; end++)
            {
                char c = text[end];
                if (quoted)
                {
                    if (c == '\n') line++;
                    if (c != '"') continue;
                    if (end + 1 < text.Length && text[end + 1] == '"') end++;
                    else quoted = false;
                    continue;
                }
                if (c is '\n' or '\r') break;
                if (c == ',') atStart = true;
                else if (c == '"' && atStart) { quoted = true; atStart = false; }
                else if (c != ' ' && c != '\t') atStart = false;
            }
            string record = text[from..end];
            if (record.Length > 0)
                rows.Add(([.. Spans(record, ',', row: true).Spans.Select(s => Value(record, s, row: true))], start));
            if (end >= text.Length) break;
            // CRLF is one break; a CR alone is one too.
            from = end + (text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1);
            line++;
        }
        return rows;
    }

    // A field's value: quoted whole (blanks around it, in a row of a book), without its quotes and with "" read as ".
    static string Value(string line, (int Start, int End) span, bool row)
    {
        var (start, end) = span;
        if (row)
        {
            // (Blanks around a quoted field are not of it; any other field is given as written, blanks and all.)
            while (start < end && line[start] is ' ' or '\t') start++;
            while (end > start && line[end - 1] is ' ' or '\t') end--;
            if (!(end - start >= 2 && line[start] == '"' && line[end - 1] == '"')) (start, end) = span;
        }
        if (end - start >= 2 && line[start] == '"' && line[end - 1] == '"')
            return line[(start + 1)..(end - 1)].Replace("\"\"", "\"");
        return line[start..end];
    }

    /// <summary>
    /// Where each field of a line stands, quotes included, and whether the line ends inside a quoted field (its record
    /// goes on on the next line). A CR at its end is not of it. The empty line has no field.
    /// </summary>
    public static ((int Start, int End)[] Spans, bool RunsOver) Spans(string line, char delimiter = ',', bool row = false)
    {
        int length = line.EndsWith('\r') ? line.Length - 1 : line.Length;
        if (length == 0) return ([], false);
        var spans = new List<(int, int)>();
        int start = 0;
        bool quoted = false, atStart = true;
        for (int i = 0; i < length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c != '"') continue;
                if (i + 1 < length && line[i + 1] == '"') i++;
                else quoted = false;
            }
            else if (c == delimiter)
            {
                spans.Add((start, i));
                start = i + 1;
                atStart = true;
            }
            else if (c == '"' && atStart) { quoted = true; atStart = false; }
            else if (!(row && c is ' ' or '\t')) atStart = false;
        }
        spans.Add((start, length));
        return ([.. spans], quoted);
    }

    /// <summary>How many fields a line has (0 for the empty line).</summary>
    public static int FieldCount(string line, char delimiter = ',', bool row = false) => Spans(line, delimiter, row).Spans.Length;

    /// <summary>Whether a line ends inside a quoted field: its record goes on on the next line.</summary>
    public static bool RunsOver(string line, char delimiter = ',', bool row = false) => Spans(line, delimiter, row).RunsOver;

    /// <summary>
    /// Where the field at a position (from 0) stands in a line: from its first character to after its last, quotes
    /// included. A field the line does not have is at its end.
    /// </summary>
    public static (int Start, int End) FieldSpan(string line, int index, char delimiter = ',', bool row = false)
    {
        var spans = Spans(line, delimiter, row).Spans;
        int length = line.EndsWith('\r') ? line.Length - 1 : line.Length;
        return index < spans.Length ? spans[index] : (length, length);
    }
}
