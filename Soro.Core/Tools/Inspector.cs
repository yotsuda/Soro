using System.Globalization;
using System.Text;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// Describes a CSV file before a `table` is written for it: what each column holds, what is
/// missing and what does not fit, so the declaration is right the first time and nobody has to
/// read the whole file.
/// </summary>
public static class Inspector
{
    public static string Describe(string path)
    {
        if (!File.Exists(path)) return $"No file at {path}.";
        List<string[]> rows;
        try { rows = Csv.Parse(File.ReadAllText(JsonRows.Data(path))); }
        catch (InvalidDataException e) { return e.Message; }
        var name = Path.GetFileName(path);
        if (rows.Count == 0) return $"{name} is empty: its first line must name the columns.";

        var header = rows[0].Select(h => h.Trim()).ToArray();
        var data = rows.Skip(1).ToList();
        var sb = new StringBuilder();
        sb.AppendLine($"{name}: {data.Count} rows, {header.Length} columns");

        var twice = header.GroupBy(h => h).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (twice.Count > 0) sb.AppendLine($"  ! two columns share the name {string.Join(", ", twice)}: a table cannot read this file until they differ");
        var blank = header.Count(h => h.Length == 0);
        if (blank > 0) sb.AppendLine($"  ! {blank} column(s) have no name");
        var notNames = header.Where(h => h.Length > 0 && !Lexer.IsName(h)).ToList();
        if (notNames.Count > 0) sb.AppendLine($"  ! not usable as names in a formula (letters, digits and _ only): {string.Join(", ", notNames)}");
        var wide = data.Select((r, i) => (r, line: i + 2)).Where(x => x.r.Length > header.Length).Select(x => x.line).ToList();
        if (wide.Count > 0) sb.AppendLine($"  ! more fields than columns on line {Lines(wide)}");

        var skeleton = new List<string>();
        string? key = null;
        for (int c = 0; c < header.Length; c++)
        {
            var cells = data.Select((r, i) => (Text: c < r.Length ? r[c].Trim() : "", Line: i + 2)).ToList();
            var filled = cells.Where(x => x.Text.Length > 0).ToList();
            int empty = cells.Count - filled.Count;
            var distinct = filled.Select(x => x.Text).Distinct().ToList();

            var kinds = filled.GroupBy(x => KindOf(x.Text)).OrderByDescending(g => g.Count()).ToList();
            var main = kinds.Count == 0 ? "text" : kinds[0].Key;
            // A column is of a kind when nearly all of it is; the rest are the cells to look at.
            bool mostly = kinds.Count > 1 && main != "text" && kinds[0].Count() >= filled.Count * 0.9;
            if (kinds.Count > 1 && !mostly) main = "text";

            sb.AppendLine();
            sb.Append($"{header[c]}: {main}");
            if (empty > 0) sb.Append($", {empty} empty");
            if (filled.Count > 0 && distinct.Count == filled.Count && empty == 0 && data.Count > 1) sb.Append(", all different");
            sb.AppendLine();

            if (mostly)
            {
                var odd = kinds.Skip(1).SelectMany(g => g).OrderBy(x => x.Line).ToList();
                sb.AppendLine($"  ! {odd.Count} cells are not {main}: {string.Join(", ", odd.Take(5).Select(x => $"'{x.Text}' (line {x.Line})"))}{(odd.Count > 5 ? ", …" : "")}");
            }

            if (main == "number")
            {
                var numbers = filled.Where(x => KindOf(x.Text) == "number").Select(x => decimal.Parse(x.Text, NumberStyles.Number, CultureInfo.InvariantCulture)).ToList();
                bool whole = numbers.All(n => n == decimal.Truncate(n));
                sb.AppendLine($"  {(whole ? "whole numbers" : "numbers")} from {numbers.Min():#,0.####} to {numbers.Max():#,0.####}");
            }
            else if (main is "date" or "month" or "datetime")
            {
                sb.AppendLine($"  from {filled.Min(x => x.Text)} to {filled.Max(x => x.Text)}");
            }
            else if (distinct.Count is > 0 and <= 12)
            {
                sb.AppendLine($"  values: {string.Join(", ", filled.GroupBy(x => x.Text).Select(g => $"{g.Key} ×{g.Count()}"))}");
            }
            else if (distinct.Count > 0)
            {
                sb.AppendLine($"  {distinct.Count} different values, like: {string.Join(", ", distinct.Take(5))}");
            }
            if (filled.Any(x => x.Text.Length > 1 && x.Text[0] == '0' && char.IsAsciiDigit(x.Text[1]) && Workbook.TryNumber(x.Text, out _)))
                sb.AppendLine("  codes that start with 0: kept as text, so 007 stays 007");

            // A key is a name: a date that happens not to repeat yet is not one.
            if (key == null && main == "text" && filled.Count > 0 && distinct.Count == filled.Count && empty == 0 && Lexer.IsName(header[c])) key = header[c];
            if (Lexer.IsName(header[c]))
            {
                if (main == "number") skeleton.Add($"  col {header[c]} : <unit, or int / number>");
                else if (main is "date" or "month" or "datetime") skeleton.Add($"  col {header[c]} : {main}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("A start for the book (a column without a line keeps the type found above):");
        sb.AppendLine($"table <name> from {name}");
        if (key != null) sb.AppendLine($"  key {key}");
        foreach (var line in skeleton) sb.AppendLine(line);
        return sb.ToString().TrimEnd();
    }

    internal static string KindOf(string text) =>
        Workbook.TryNumber(text, out _) && !(text.Length > 1 && text[0] == '0' && char.IsAsciiDigit(text[1])) ? "number"
        : Workbook.TryDate(text, out _) ? "date"
        : Workbook.TryMonth(text, out _) ? "month"
        : Workbook.TryDateTime(text, out _) ? "datetime"
        : text is "true" or "false" ? "true/false"
        : "text";

    static string Lines(List<int> lines) => string.Join(", ", lines.Take(5)) + (lines.Count > 5 ? ", …" : "");
}
