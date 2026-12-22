using System.Text;
using System.Text.Json;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// What a book shows and says, all of it, as one text: to hold a book made from the one before (what is kept from it,
/// used again) against a book calculated from nothing. They must never differ (DESIGN.md §11.4).
/// </summary>
static class Equivalence
{
    /// <summary>The next version of a book, made as the editor makes it: from the book before, with what it keeps.</summary>
    public static Workbook Next(Workbook before, string text) => new(text, before.BaseDir, before.Sources, previous: before);

    /// <summary>The units of the calculation of a book made from the one before that it made anew (DESIGN.md §11.3): none, when nothing it calculates changed.</summary>
    public static List<string> Remade(Workbook before, Workbook after) =>
        [.. after.Units.Where(u => !before.Units.TryGetValue(u.Key, out var was) || !ReferenceEquals(was, u.Value)).Select(u => u.Key.ToString()!)];

    /// <summary>What marks a line of a table seen by its hashes.</summary>
    public const string Hashed = "…: ";

    /// <summary>The most cells of a table the random edits write out.</summary>
    public const long MostWritten = 1_000_000;

    /// <summary>Everything a reader is shown and told of a book, line by line.</summary>
    // A table of more cells than `most` is seen by what its cells are, not by how each is written: a hash of the values
    // of each 10,000 rows. Written out, a table of 24 million cells (a join of rows that share a day) took 20 of the 40
    // seconds of an edit of the random edits, and gigabytes of text; what is compared is the same values. Whoever sees
    // two that part there sees them again written out, to say where. DESIGN.md §11.372.
    public static string Seen(Workbook wb, long most = long.MaxValue)
    {
        var sb = new StringBuilder();
        sb.Append("text: ").Append(wb.Text.Length).Append(" chars\n");
        foreach (var d in Variants.All(wb)) sb.Append("finding: ").Append(d).Append('\n');
        foreach (var (name, value) in wb.Values) sb.Append("value ").Append(name).Append(" = ").Append(wb.Format(value)).Append('\n');
        foreach (var t in wb.Tables)
        {
            sb.Append("table ").Append(t.Name).Append(" @").Append(wb.LineOf(t.Decl.At)).Append(": ").Append(t.RowCount).Append(" rows; ")
              .AppendJoin(", ", t.Columns.Select(c => $"{c.Name}:{c.Type.Kind}@{wb.LineOf(c.Decl?.At)}")).Append('\n');
            sb.Append("  shown: ").AppendJoin(", ", t.Shown.Select(c => c.Name)).Append('\n');
            if ((long)t.RowCount * t.Columns.Count > most)
            {
                // (Of each 10,000 rows one hash: where two part is near enough to be found again written out.)
                for (int from = 0; from < t.RowCount; from += 10_000)
                {
                    var hash = new HashCode();
                    for (int r = from; r < Math.Min(t.RowCount, from + 10_000); r++)
                    {
                        hash.Add(wb.IsMarked(t, r));
                        foreach (var c in t.Columns) hash.Add(wb.GetCell(t, r, c));
                    }
                    sb.Append("  rows ").Append(from).Append("…: ").Append(hash.ToHashCode()).Append('\n');
                }
            }
            else for (int r = 0; r < t.RowCount; r++)
            {
                sb.Append("  ").Append(r).Append(wb.IsMarked(t, r) ? " *" : "").Append(": ");
                sb.AppendJoin(" | ", t.Columns.Select(c => wb.Format(wb.GetCell(t, r, c))));
                sb.Append('\n');
            }
            foreach (var (name, total) in t.Totals) sb.Append("  total ").Append(name).Append(" = ").Append(wb.Format(total)).Append('\n');
            sb.Append("  marked: ").AppendJoin(", ", wb.MarkedRows(t)).Append('\n');
            if (t.RowCount > 0)
                foreach (var c in t.Columns) sb.Append("  at ").Append(c.Name).Append(": ").Append(wb.Locate(t, 0, c)).Append('\n');
        }
        foreach (var v in Variants.Views(wb))
            sb.Append("view ").Append(v.Name).Append(" @").Append(wb.LineOf(v.At)).Append(": ").AppendJoin(" / ", v.Rows.Select(r => string.Join(" | ", r))).Append('\n');
        foreach (var c in wb.Charts) sb.Append("chart ").Append(c.Name).Append(" @").Append(wb.LineOf(c.At)).Append('\n');
        // (What the preview is sent: the texts as they are shown, with what they quote worked out, and every line.)
        sb.Append("model: ").Append(JsonSerializer.Serialize(BookModel.Build(wb))).Append('\n');
        return sb.ToString();
    }

    /// <summary>The two the same, or the first line where they part, with the lines about it.</summary>
    public static void Same(Workbook fresh, Workbook kept, string what)
    {
        string a = Seen(fresh), b = Seen(kept);
        if (a == b) return;
        var x = a.Split('\n');
        var y = b.Split('\n');
        int at = 0;
        while (at < x.Length && at < y.Length && x[at] == y[at]) at++;
        // (Of a long line, where the two part: the model of the preview is one line of thousands of letters.)
        int from = 0;
        if (at < x.Length && at < y.Length) while (from < x[at].Length && from < y[at].Length && x[at][from] == y[at][from]) from++;
        string Cut(string l, int i) => l.Length <= 400 ? l : i == at && from > 200 ? "…" + l[(from - 200)..Math.Min(l.Length, from + 200)] + "…" : l[..400] + "…";
        string Near(string[] lines) => string.Join("\n", lines.Select((l, i) => (l, i)).Skip(Math.Max(0, at - 2)).Take(5).Select(p => Cut(p.l, p.i)));
        Assert.Fail($"{what}: the book made from the one before is not the book calculated from nothing, at line {at + 1}.\nfrom nothing:\n{Near(x)}\nkept:\n{Near(y)}");
    }

    /// <summary>
    /// Edits of each kind to a book's text, each to the text as it is: those that touch nothing calculated (a comment, a
    /// mark, the words of a text), those that move every line (a line at the top), and those that change what is
    /// calculated (a value, a column's formula, a column more, a check less, a table moved to the end).
    /// </summary>
    public static IEnumerable<(string What, string Text)> Edits(Workbook wb)
    {
        var text = wb.Text.Replace("\r\n", "\n");
        var lines = text.Split('\n');
        string With(Func<List<string>, List<string>> change) => string.Join("\n", change([.. lines]));
        int Find(Func<string, bool> found) => Array.FindIndex(lines, l => found(l));

        yield return ("a comment at the end", text + "\n// probe\n");
        yield return ("a comment at the top", "// probe\n" + text);
        int second = Array.FindIndex(lines, 1, l => l.Length > 0 && !char.IsWhiteSpace(l[0]) && !l.StartsWith("//"));
        if (second > 0) yield return ("an empty line before the second block", With(l => { l.Insert(second, ""); return l; }));

        var texts = BookParser.Texts(lines);
        if (texts.Count > 0 && texts[0].Last > texts[0].Open)
        {
            var (open, _) = texts[0];
            string indent = lines[open][..(lines[open].Length - lines[open].TrimStart().Length)] + "  ";
            yield return ("a word in a text", With(l => { l[open + 1] += " probe"; return l; }));
            yield return ("a line in a text", With(l => { l.Insert(open + 1, indent + "a new line"); return l; }));
        }

        // A row of a file marked at the margin, as the preview marks it.
        if (wb.Tables.FirstOrDefault(t => t.RowCount > 1 && wb.PlaceName(t, 1) != null) is { } read)
            yield return ("a row marked", text.TrimEnd('\n') + "\n\nmark at " + wb.PlaceName(read, 1) + "\n");

        int value = Find(l => l.StartsWith("value ") && l.Any(char.IsAsciiDigit));
        if (value >= 0)
        {
            int digit = lines[value].IndexOf('=') is var eq and >= 0 ? lines[value].IndexOfAny("0123456789".ToCharArray(), eq) : -1;
            if (digit >= 0) yield return ("a value changed", With(l => { var s = l[value]; l[value] = s[..digit] + (s[digit] == '9' ? '8' : (char)(s[digit] + 1)) + s[(digit + 1)..]; return l; }));
        }
        int formula = Find(l => l.StartsWith("  col ") && l.Contains(" = ") && !l.Contains(','));
        if (formula >= 0)
        {
            var s = lines[formula];
            int eq = s.IndexOf(" = ") + 3;
            int colon = s.IndexOf(" : ", eq);
            int end = colon < 0 ? s.Length : colon;
            yield return ("a column's formula written otherwise", With(l => { l[formula] = s[..eq] + "(" + s[eq..end].Trim() + ")" + s[end..]; return l; }));
        }
        int table = Find(l => l.StartsWith("table "));
        if (table >= 0) yield return ("a column more", With(l => { l.Insert(table + 1, "  col probe_more = 1"); return l; }));
        int check = Find(l => l.StartsWith("  check ") || l.StartsWith("check "));
        if (check >= 0) yield return ("a check less", With(l => { l.RemoveAt(check); return l; }));
        if (table >= 0)
        {
            int end = table + 1;
            while (end < lines.Length && (lines[end].Length == 0 || char.IsWhiteSpace(lines[end][0]))) end++;
            yield return ("a table moved to the end", With(l => { var block = l.GetRange(table, end - table); l.RemoveRange(table, end - table); l.Add(""); l.AddRange(block); return l; }));
        }
    }

    /// <summary>The sample books, by their path.</summary>
    public static IEnumerable<object[]> Samples()
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "samples"))) dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("samples");
        return Directory.GetFiles(Path.Combine(dir, "samples"), "*.soro", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(p => new object[] { p });
    }

    /// <summary>
    /// The sample books that are given out: the ones git keeps. A book somebody is trying out beside them is theirs,
    /// and may be wrong as long as they like. (Where git cannot be asked, a copy of the source alone, every book is one.)
    /// </summary>
    public static IEnumerable<object[]> Shipped()
    {
        var all = Samples().ToList();
        string root = Path.GetDirectoryName(all.Select(s => (string)s[0]).First())!;
        while (Path.GetFileName(root) != "samples") root = Path.GetDirectoryName(root)!;
        root = Path.GetDirectoryName(root)!;
        HashSet<string>? kept = null;
        try
        {
            var asked = new System.Diagnostics.ProcessStartInfo("git", "ls-files -z -- samples")
            { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
            using var git = System.Diagnostics.Process.Start(asked)!;
            string said = git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            if (git.ExitCode == 0 && said.Length > 0)
                kept = said.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(p => Path.GetFullPath(Path.Combine(root, p))).ToHashSet(Workbook.PathComparer);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { }
        return kept == null ? all : all.Where(s => kept.Contains(Path.GetFullPath((string)s[0])));
    }
}

/// <summary>Every sample book, edited in each way, made from the version before it: as if calculated from nothing.</summary>
public class EquivalenceTests
{
    [Theory]
    [MemberData(nameof(Equivalence.Samples), MemberType = typeof(Equivalence))]
    public void Each_edit_of_a_sample_book_gives_the_book_calculated_from_nothing(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        var original = new Workbook(File.ReadAllText(path), dir);
        foreach (var (what, text) in Equivalence.Edits(original))
        {
            var before = new Workbook(original.Text, dir);
            Equivalence.Same(new Workbook(text, dir), Equivalence.Next(before, text), $"{Path.GetFileName(path)}, {what}");
        }
    }

    // (That the comparison sees what goes wrong: the book before, kept as it was, is not the book after an edit that moves
    // its lines or changes what it calculates.)
    [Theory]
    [MemberData(nameof(Equivalence.Samples), MemberType = typeof(Equivalence))]
    public void The_comparison_sees_a_book_left_as_it_was(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        var before = new Workbook(File.ReadAllText(path), dir);
        string seen = Equivalence.Seen(before);
        foreach (var (what, text) in Equivalence.Edits(before))
            if (what is "a comment at the top" or "a value changed" or "a column more" or "a table moved to the end" or "a line in a text")
                Assert.True(seen != Equivalence.Seen(new Workbook(text, dir)), $"{Path.GetFileName(path)}, {what}: nothing seen to change");
    }

    [Theory]
    [MemberData(nameof(Equivalence.Samples), MemberType = typeof(Equivalence))]
    public void The_edits_one_after_another_give_the_book_calculated_from_nothing(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        var book = new Workbook(File.ReadAllText(path), dir);
        // Each edit on the book the one before it made (what one version keeps, the next is made from).
        for (int step = 0; step < 6; step++)
        {
            var edits = Equivalence.Edits(book).ToList();
            var (what, text) = edits[step % edits.Count];
            book = Equivalence.Next(book, text);
            Equivalence.Same(new Workbook(text, dir), book, $"{Path.GetFileName(path)}, step {step + 1}: {what}");
        }
    }
}
