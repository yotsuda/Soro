using System.Text.RegularExpressions;

namespace Soro;

// What a book keeps out of what it shows: `mask secrets` (the parts of any cell that look like a secret: a JWT, a
// Bearer token, password=…, an AWS key) and `mask COLUMN` (those columns whole). The data is as it was: what is
// calculated, filtered and exported reads it. What is hidden is what is shown: the report, the answers of the tools,
// the texts that quote a table, the preview. A table made from one that masks masks the same.
public sealed partial class Workbook
{
    /// <summary>What looks like a secret in a text, and what kind it is.</summary>
    public static readonly (string Kind, Regex Rx)[] SecretShapes =
    [
        ("a JWT", new Regex(@"\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{4,}", RegexOptions.CultureInvariant)),
        ("a Bearer token", new Regex(@"\bBearer\s+[A-Za-z0-9._~+/=-]{16,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)),
        ("a password or key written out", new Regex(@"\b(?:password|passwd|pwd|secret|api[_-]?key|access[_-]?token|client[_-]?secret)\b[""']?\s*[:=]\s*[""']?[^\s""'&,;]{4,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)),
        ("an AWS access key", new Regex(@"\bAKIA[0-9A-Z]{16}\b", RegexOptions.CultureInvariant)),
        ("a private key", new Regex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----", RegexOptions.CultureInvariant)),
    ];

    /// <summary>The kind of the first secret a text seems to hold; null when it holds none.</summary>
    public static string? SecretIn(string text)
    {
        if (text.Length < 16) return null;
        foreach (var (kind, rx) in SecretShapes) if (rx.IsMatch(text)) return kind;
        return null;
    }

    /// <summary>The text with what looks like a secret in it hidden.</summary>
    public static string WithoutSecrets(string text)
    {
        if (text.Length < 16) return text;
        foreach (var (_, rx) in SecretShapes) text = rx.Replace(text, m => (m.Value.Length > 6 && char.IsLetter(m.Value[0]) && m.Value.IndexOfAny([' ', '=', ':']) is > 0 and var cut ? m.Value[..(cut + 1)].TrimEnd() + " " : "") + "‹secret›");
        return text;
    }

    /// <summary>
    /// Where to cut a text that is to be cut at <paramref name="cut"/>: there, or before the secret the cut would fall in
    /// (what is left of one has no shape of a secret any more, and would be shown).
    /// </summary>
    internal static int BeforeSecret(ReadOnlySpan<char> text, int cut)
    {
        // (A secret whose word begins before the cut alone can show anything of itself.)
        bool some = false;
        foreach (var w in SecretWords) some |= text[..cut].Contains(w, StringComparison.OrdinalIgnoreCase);
        // (What a secret is, after its word, is one run of letters: none goes on past the first of these after the cut. The
        // whole of a long line looked at took 5 seconds of 100,000 rows.)
        if (text[cut..].IndexOfAny(" \t\"',;&") is >= 0 and var run) text = text[..(cut + run)];
        // (Again from the new place: one secret may stand in another, `secret="Bearer …"`.)
        // (`cut` only goes back, so the text looked at still reaches past it.)
        for (int from = -1; some && cut > 0 && cut != from;)
        {
            from = cut;
            foreach (var (_, rx) in SecretShapes)
                foreach (var m in rx.EnumerateMatches(text))
                    if (m.Index < cut && m.Index + m.Length > cut) cut = m.Index;
        }
        return cut;
    }

    // Words one of the shapes of a secret has in it: a cell without any of them is not looked at further.
    static readonly string[] SecretWords = ["eyJ", "bearer", "password", "passwd", "pwd", "secret", "key", "token", "AKIA", "PRIVATE"];

    // Of a table read from files with `mask secrets`: how many of its rows, in how many files, seem to hold a secret. A
    // finding of its own (a log that writes tokens out is worth telling), said by count, never by value.
    // (A unit for each table: what it reads is the table's rows.)
    void CountSecrets()
    {
        foreach (var t in Tables.Where(t => t.Decl.MaskSecrets && t.FilesRead.Count > 0))
            Made<object?>(new LeafKey("secrets", t.Key!), new Green(t.Decl.At), () =>
            {
                // (The first row is named by its file, by its path when another table reads a file of that name.)
                foreach (var files in Tables.Where(other => other.FilesRead.Count > 0)) Note(files.Rows);
                CountSecrets(t.Own);
                return null;
            });
    }

    // What one chunk holds of secrets: how many of its rows, the first of them (by its place in the chunk) and its kind.
    sealed record ChunkSecrets(int Rows, int First, string? Kind);

    void CountSecrets(TableData t)
    {
        var raw = t.Columns.Where(c => c.Raw != null).ToList();
        int rows = 0, first = -1;
        string? kind = null;
        var files = new HashSet<string>();
        // Of a file's table, chunk by chunk, each a unit of its own (DESIGN.md §11.20): when a log grows, only the chunk
        // that came is looked through. (Which fields are looked at is part of what the unit is.)
        if (t.Segments.Count > 0)
        {
            var what = ("secrets", string.Join(",", raw.Select(c => c.Raw is FieldColumn f ? $"{c.Name}:{f.Field}" : c.Name)));
            foreach (var s in t.Segments)
            {
                var of = OfChunk(t, s, what, () => SecretsIn(raw, s.FirstRow, s.Cells.Rows.Length));
                if (of.Rows == 0) continue;
                rows += of.Rows;
                kind ??= of.Kind;
                if (first < 0) first = s.FirstRow + of.First;
                if (RowPlace(t, s.FirstRow + of.First) is { } place) files.Add(place.File);
            }
        }
        else
            for (int r = 0; r < t.RowCount; r++)
            {
                if ((r & 4095) == 0) Alive();
                if (SecretAt(raw, r) is not { } found) continue;
                rows++;
                kind ??= found;
                if (first < 0) first = r;
                if (RowPlace(t, r) is { } place) files.Add(place.File);
            }
        if (rows > 0)
            Say(new Diagnostic("SR227", Severity.Warning, $"{rows:#,0} rows of '{t.Name}' in {files.Count:#,0} files seem to hold a secret ({kind}, the first at {PlaceName(t, first) ?? RowLabel(t, first)}); they are masked where the table is shown, but they are in the files: tell whoever keeps them", 0, t.Name), t.Decl.At);
    }

    ChunkSecrets SecretsIn(List<Column> raw, int from, int count)
    {
        int rows = 0, first = -1;
        string? kind = null;
        for (int i = 0; i < count; i++)
        {
            if ((i & 4095) == 0) Alive();
            if (SecretAt(raw, from + i) is not { } found) continue;
            rows++;
            kind ??= found;
            if (first < 0) first = i;
        }
        return new ChunkSecrets(rows, first, kind);
    }

    // The kind of the first secret a row's text seems to hold, in the first column that holds one.
    static string? SecretAt(List<Column> raw, int r)
    {
        foreach (var c in raw)
        {
            var text = c.Raw![r];
            if (text.Length >= 16 && HasSecretWord(text) && SecretIn(text) is { } found) return found;
        }
        return null;
    }

    // (A loop, not a lambda: it is asked of every cell of every row.)
    static bool HasSecretWord(string text)
    {
        foreach (var w in SecretWords) if (text.Contains(w, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    readonly Dictionary<TableData, (bool Secrets, HashSet<string> Columns)> _masks = [];

    // What every table masks, as a green: of what is shown of the tables (what a text quotes of them).
    Green? _hiding;
    Green Hiding => _hiding ??= new Green([.. Tables.Select(t => (object?)$"{t.Name}: {t.Decl.MaskSecrets} {string.Join(", ", t.Decl.Masked)}")]);

    // What a table masks: what it says, and what the tables it is made from say.
    (bool Secrets, HashSet<string> Columns) MaskOf(TableData t)
    {
        lock (_masks)
        {
            if (_masks.TryGetValue(t, out var known)) return known;
            bool secrets = false;
            var columns = new HashSet<string>();
            for (var at = t; at != null; at = at.Source)
            {
                secrets |= at.Decl.MaskSecrets;
                columns.UnionWith(at.Decl.Masked);
                foreach (var part in at.Decl.Parts) if (FindTable(part.Source) is { } source && source != at) { var (s, c) = MaskOf(source); secrets |= s; columns.UnionWith(c); }
            }
            return _masks[t] = (secrets, columns);
        }
    }

    /// <summary>A cell as it is shown: as <see cref="Format"/> writes it, with what the table masks hidden.</summary>
    public string Shown(TableData t, int row, Column c)
    {
        var text = Format(GetCell(t, row, c));
        var (secrets, columns) = MaskOf(t);
        if (columns.Count > 0 && columns.Contains(c.Name) && text.Length > 0) return "‹masked›";
        return secrets ? WithoutSecrets(text) : text;
    }
}
