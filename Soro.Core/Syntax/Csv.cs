using System.Text;

namespace Soro.Syntax;

/// <summary>Plain CSV: commas, double quotes with "" inside, any line ending (CRLF, LF, or CR alone, as old Macs wrote), an optional BOM.</summary>
public static class Csv
{
    public static List<string[]> Parse(string text) => [.. ParseLines(text).Select(r => r.Fields)];

    /// <summary>The records with the line each starts on (from 0), so a cell can be shown in its file.</summary>
    public static List<(string[] Fields, int Line)> ParseLines(string text)
    {
        var rows = new List<(string[] Fields, int Line)>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false, any = false;
        int line = 0, start = 0;
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];

        void EndRow()
        {
            if (any || field.Length > 0)
            {
                row.Add(field.ToString());
                rows.Add(([.. row], start));
            }
            row.Clear();
            field.Clear();
            any = false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\n') line++;
            if (quoted)
            {
                if (c != '"') field.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"') { quoted = true; any = true; }
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); any = true; }
            else if (c == '\n') { EndRow(); start = line; }
            // (A CR alone ends a line too: dropped, `a,b\rc,d` was one row, `a`, `bc`, `d`.)
            else if (c == '\r') { if (i + 1 >= text.Length || text[i + 1] != '\n') { line++; EndRow(); start = line; } }
            else field.Append(c);
        }
        EndRow();
        return rows;
    }

    /// <summary>
    /// Where the field at a position (from 0) stands in a line of a CSV file: from its first
    /// character to after its last, quotes included. A field the line does not have is at its end.
    /// </summary>
    public static (int Start, int End) FieldSpan(string line, int index)
    {
        line = line.TrimEnd('\r');
        int start = 0, field = 0;
        bool quoted = false;
        for (int i = 0; i <= line.Length; i++)
        {
            if (i < line.Length && line[i] == '"') quoted = !quoted;
            if (i < line.Length && (line[i] != ',' || quoted)) continue;
            if (field == index) return (start, i);
            field++;
            start = i + 1;
        }
        return (line.Length, line.Length);
    }
}
