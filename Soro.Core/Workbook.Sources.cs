using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    /// <summary>
    /// What a quote of a page (`{{ … }}`) was worked out from, in one line, for a reader away from the book: the question
    /// as it is written, then what it names, each as the book says it, nearest first: a value and its formula, a column
    /// a formula reads and its formula, a fit, a named check, a chart, and a table by the lines that say its rows, how
    /// many rows it has and the files they are read from. What those name is followed in turn, to the files. A footnote
    /// of a page written out with its sources (DESIGN.md §11.230). (A manager who reads the report in a PDF cannot put the
    /// cursor on a number to see how it was calculated, as the one who wrote it can. Soro-Lab roadmap E8.)
    /// </summary>
    /// <param name="told">
    /// Of the footnotes of one page: what each that came before said, by which footnote said it first. What was said is
    /// not said again, nor what it was worked out from: it is pointed to (`see note 2`: in words, as a mark there would be one more place the note is read from). What this one says is put in with
    /// <paramref name="self"/>, its number.
    /// </param>
    public string SourcesOf(string question, IDictionary<string, int>? told = null, int self = 0)
    {
        question = question.Trim();
        var items = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var before = new SortedDictionary<int, List<string>>();
        var next = new Queue<(string Text, TableData? Home)>();
        next.Enqueue((question, null));
        bool more = false;
        void Add(string key, string name, string said, params (string? Text, TableData? Home)[] then)
        {
            if (!seen.Add(key)) return;
            if (told != null && told.TryGetValue(key, out int there) && there != self)
            {
                if (!before.TryGetValue(there, out var names)) before[there] = names = [];
                names.Add(name);
                return;
            }
            if (items.Count == MostSources) { more = true; return; }
            items.Add(said);
            if (told != null) told[key] = self;
            foreach (var t in then) if (t.Text is { Length: > 0 }) next.Enqueue((t.Text, t.Home));
        }
        // (A column of a table of several sources is a formula of each: `all.took`: `app = took`, `web = ms * 1ms`.)
        bool Column(TableData t, string column)
        {
            if (t.Decl.KeptAs != null || t.Lookup(column)?.Decl is not { } decl) return false;
            string name = Code($"{t.Name}.{column}");
            if (decl.Formula is { } f) Add($"col {t.Name}.{column}", name, $"{name} = {Code(f.Text)}", (f.Text, t));
            else if (decl.ByPart is { Count: > 0 } parts && t.Decl.Parts.Count == parts.Count)
                Add($"col {t.Name}.{column}", name, $"{name}: {string.Join(", ", t.Decl.Parts.Zip(parts, (p, g) => Code($"of {p.Alias} = {g.Text}")))}",
                    [.. t.Decl.Parts.Zip(parts, (p, g) => ((string?)g.Text, p.IsFile ? null : FindTable(p.Source)))]);
            else return false;
            return true;
        }
        while (next.Count > 0 && !more)
        {
            var (text, home) = next.Dequeue();
            var names = NamesIn(text);
            // (A name alone is a column of a table the same text names, or of the table it is written in.)
            var near = names.Select(n => FindTable(n.Head)).OfType<TableData>().Prepend(home).OfType<TableData>().Where(t => t.Decl.KeptAs == null).Distinct().ToList();
            foreach (var (head, member) in names)
            {
                if (FindTable(head) is { } table)
                {
                    var d = table.Decl;
                    // (What the book made of a pair or a compare with a `where`, the one with every row, is on no line:
                    // not said, and what it is made from follows. It was the pair's lines a second time with another
                    // number of rows, and "`c_whole.state` = `compared()`; table `c_whole`: 10 rows". DESIGN.md §11.457.)
                    if (d.KeptAs != null)
                    {
                        if (seen.Add($"table {table.Name}") && d.SourceTable is { Length: > 0 } under) next.Enqueue((under, null));
                        continue;
                    }
                    if (member != null) Column(table, member);
                    // (Where its rows come from, as the book names it: another table, those it joins, what it keeps.)
                    string from = string.Join(" ", new[] { d.SourceTable, d.LinesOf }.Concat(d.Parts.Where(p => !p.IsFile).Select(p => p.Source)).Concat(d.Joins.Select(j => j.Table)).OfType<string>());
                    Add($"table {table.Name}", Code(table.Name), TableSaid(table), (from, null), ($"{d.Where?.Text}{(d.Around is var (about, _) ? $" {about.Text}" : "")}".Trim() is { Length: > 0 } kept ? kept : null, table));
                }
                else if (Decl.Values.FirstOrDefault(v => v.Name == head) is { } value)
                    Add($"value {head}", Code(head), $"{Code(head)} = {Code(value.Formula.Text)}", (value.Formula.Text, null));
                else if (Decl.Fits.FirstOrDefault(f => f.Name == head) is { } fit)
                {
                    var of = FindTable(fit.Source);
                    var parts = new List<string>();
                    if (fit.Y != null) parts.Add($"y {Code(fit.Y.Text)}");
                    if (fit.X != null) parts.Add($"x {Code(fit.X.Text)}");
                    if (fit.Where != null) parts.Add($"where {Code(fit.Where.Text)}");
                    if (fit.Weight != null) parts.Add($"weight {Code(fit.Weight.Text)}");
                    if (fit.Origin) parts.Add("through origin");
                    if (fit.By.Count > 0) parts.Add($"by {string.Join(", ", fit.By)}");
                    Add($"fit {head}", $"fit {Code(head)}", $"fit {Code(head)} of {fit.Source}{(parts.Count > 0 ? ": " + string.Join(", ", parts) : "")}",
                        (fit.Source, null), (fit.Y?.Text, of), (fit.X?.Text, of), (fit.Where?.Text, of), (fit.Weight?.Text, of));
                }
                else if (Decl.Charts.FirstOrDefault(c => c.Name == head) is { } chart)
                    Add($"chart {head}", $"chart {Code(head)}", $"chart {Code(head)} of {chart.Source}",
                        (chart.Source, null), (string.Join(" ", chart.Fits), null), (string.Join(" ", (chart.Every ? [] : chart.Values).Concat(chart.Lines).Append(chart.X ?? "")), FindTable(chart.Source)));
                else if (AllChecks().FirstOrDefault(c => c.Check.Name == head) is { Check: { } check } named)
                    Add($"check {head}", $"check {Code(head)}", $"check {Code(head)}: {Code(check.Formula.Text)}", (check.Formula.Text, named.Table == null ? null : FindTable(named.Table)));
                // (A solve quoted by its name: what it makes large or small, and its conditions, as its lines say them.)
                else if (Decl.Solves.FirstOrDefault(s => s.Name == head) is { } solve)
                    Add($"solve {head}", $"solve {Code(head)}", $"solve {Code(head)}: {string.Join(", ", new[] { solve.Sense == null ? null : Code($"{solve.Sense} {solve.Objective}") }.Concat(solve.Conditions.Select(c => Code($"subject to {c.Text.Trim()}"))).OfType<string>())}",
                        [(solve.Objective, null), .. solve.Conditions.Select(c => ((string?)c.Text, (TableData?)null))]);
                else if (member == null)
                    foreach (var t in near)
                        if (Column(t, head)) break;
            }
        }
        foreach (var (there, names) in before) items.Add($"{string.Join(", ", names)}: see note {there}");
        // (The question first, unless it is a name alone, or a check by its name: what that is comes first.)
        string lead = Code(question);
        if (items.Count > 0 && System.Text.RegularExpressions.Regex.IsMatch(question, @"^((?:check|solve)\s+)?[\p{L}_][\p{L}\p{Nd}_]*$")) lead = "";
        string all = string.Join("; ", items) + (more ? "; …" : "");
        return Hidden(lead.Length == 0 ? all + "." : items.Count == 0 ? lead + "." : $"{lead}: {all}.");
    }
    /// <summary>At most this many things a footnote says a quote was worked out from (then `…`).</summary>
    public const int MostSources = 12;

    // A table as a footnote says it: the lines that say which rows it has, how many it has, and the files they come from.
    string TableSaid(TableData t)
    {
        var lines = t.Decl.Shape.Where(Says).Select(s => Code(s.Text.Trim())).ToList();
        if (lines.Count == 0) lines.Add($"table {Code(t.Name)}");
        string rows = t.RowCount == 1 ? "1 row" : $"{t.RowCount:#,0} rows";
        // (The files the rows are read from, when the lines do not say them as they are: a pattern, or several.)
        bool said = t.Decl.Shape.Any(s => s.Text.Contains(t.Origin, StringComparison.Ordinal));
        return $"{string.Join(" ", lines)}: {rows}{(t.FilesRead.Count > 0 && t.Origin.Length > 0 && !said ? $" of {t.Origin}" : "")}";
    }

    // Of the lines that say a table's rows: those a reader is told (where they come from and which are kept), not how a
    // file is read or what type each of its columns is.
    static bool Says(Statement s) =>
        Regex.Match(s.Text.TrimStart(), @"^[\p{L}]+").Value is "table" or "pivot" or "pair" or "compare" or "from" or "where" or "exclude" or "top" or "sort" or "join" or "left" or "full" or "rows" or "across" or "every" or "by" or "gap" or "run" or "lines" or "range" or "during" or "after" or "before";

    // The checks of the book with the table each is written under (null: at the margin).
    IEnumerable<(CheckDecl Check, string? Table)> AllChecks() =>
        Decl.Checks.Select(c => (c, (string?)null)).Concat(Decl.Tables.SelectMany(t => t.Checks.Select(c => (c, (string?)t.Name))));

    // The names a text says, each with the name after its dot (`表.列`), in order, each once: not in a text between quotes,
    // not the unit after a number (`100万円`).
    static List<(string Head, string? Member)> NamesIn(string text)
    {
        text = Regex.Replace(text, "\"(?:[^\"\\\\]|\\\\.)*\"|'(?:[^'\\\\]|\\\\.)*'", " ");
        var found = new List<(string, string?)>();
        foreach (Match m in NameIn.Matches(text))
        {
            var name = (m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : null);
            if (!found.Contains(name)) found.Add(name);
        }
        return found;
    }

    static readonly Regex NameIn = new(@"(?<![\p{L}\p{Nd}_.])([\p{L}_][\p{L}\p{Nd}_]*)(?:\.([\p{L}_][\p{L}\p{Nd}_]*))?", RegexOptions.Compiled);

    // Code in a line of Markdown: what it holds on one line, a backtick a quote.
    static string Code(string text) => "`" + Regex.Replace(text.Replace('`', '\''), @"\s+", " ").Trim() + "`";
}
