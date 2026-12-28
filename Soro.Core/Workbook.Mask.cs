using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

// What a book keeps out of what it shows: `mask secrets` (the parts of any cell that look like a secret: a JWT, a
// Bearer token, password=…, an AWS key) and `mask COLUMN` (those columns whole). The data is as it was: what is
// calculated, filtered, copied and exported reads it. What is hidden is what is shown: the report, the answers of the
// tools, the findings, the texts that quote the book, the preview. A table made from one that masks masks the same, and
// `mask secrets` at the margin is said of the whole book (DESIGN.md §11.121). Whatever shows a value goes through one of
// the Shown here, not through Format.
public sealed partial class Workbook
{
    /// <summary>What looks like a secret in a text, and what kind it is.</summary>
    public static readonly (string Kind, Regex Rx)[] SecretShapes =
    [
        ("a JWT", new Regex(@"\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{4,}", RegexOptions.CultureInvariant)),
        ("a Bearer token", new Regex(@"\bBearer\s+[A-Za-z0-9._~+/=-]{16,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)),
        // (After a name it ends, `DB_PASSWORD=…`, `user_password: …`: a word begins after a `_` too, which `\b` does
        // not see. DESIGN.md §11.533.)
        ("a password or key written out", new Regex(@"(?<![A-Za-z0-9])(?:password|passwd|pwd|secret|api[_-]?key|access[_-]?token|client[_-]?secret)\b[""']?\s*[:=]\s*[""']?[^\s""'&,;]{4,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)),
        // (A token or a signature in an address or a setting, `?token=…`, `&sig=…` of a shared access signature,
        // `refresh_token: …`: by a name that is often no secret (`token: expired`), so only what is long and holds a
        // digit. The key of a storage account or a service bus in a connection string. DESIGN.md §11.274.)
        ("a token written out", new Regex(@"(?<![A-Za-z])(?:(?:auth|refresh|id|session|bearer|sas)[_-]?token|token|sig|signature|sessionid|apikey)[""']?\s*[:=]\s*[""']?(?=[^\s""'&,;]{0,200}\d)[^\s""'&,;]{12,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)),
        ("a key of a connection string", new Regex(@"\b(?:AccountKey|SharedAccessKey|SharedAccessSignature)\s*=\s*[^\s;""']{8,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)),
        ("a Basic authorization", new Regex(@"\bBasic\s+[A-Za-z0-9+/]{16,}={0,2}", RegexOptions.CultureInvariant)),
        // (Tokens that say what they are by how they begin: GitHub, Slack, Stripe, OpenAI and their like.)
        ("a token of a service", new Regex(@"\b(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|xox[abprs]-[A-Za-z0-9-]{10,}|sk_(?:live|test)_[A-Za-z0-9]{10,}|sk-[A-Za-z0-9_-]{20,})", RegexOptions.CultureInvariant)),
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
        if (text.Length < 16 || !HasSecretWord(text)) return text;
        foreach (var (_, rx) in SecretShapes)
            text = rx.Replace(text, m =>
                // (A value in quotes keeps the one that opens it, as it keeps the one that closes it, which is no part of
                // what was found: `"sessionId": ‹secret›"` was shown of a row of JSON. DESIGN.md §11.533.)
                QuotedValue().Match(m.Value) is { Success: true } quoted ? quoted.Value + Secret
                : (m.Value.Length > 6 && char.IsLetter(m.Value[0]) && m.Value.IndexOfAny([' ', '=', ':']) is > 0 and var cut ? m.Value[..(cut + 1)].TrimEnd() + " " : "") + Secret);
        return text;
    }

    /// <summary>
    /// The kind of secret a text is by the name it stands under, a column of a table or a key (`password`, `api_key`,
    /// `sessionId`, `user_password`): what the two are found as where a line writes them together, `password=…`. Null:
    /// the name says none, or the text is none under it (too short; of a token, with no figure). In a line of text and
    /// in a file of one object the secret of `"password": "…"` was hidden, and in a table of rows of JSON or of a CSV
    /// file, the name a column and the value a cell apart from it, it was shown, by the table and by what describes the
    /// file, and no finding counted it. Soro-Lab r146, DESIGN.md §11.533.
    /// </summary>
    public static string? SecretNamed(string? name, string text)
    {
        if (name == null || text.Length < 4 || text.Length > 4096 || SecretName(name) is not { } key) return null;
        // (What `secret(…)` gives, the kind of one, is none: `col secret = secret(message)`.)
        foreach (var (kind, _) in SecretShapes) if (text == kind) return null;
        return SecretIn($"{key}={BetweenSigns().Replace(text, "_")}");
    }

    [GeneratedRegex(@"[\s""'&,;]")]
    private static partial Regex BetweenSigns();

    // The name of a secret found, as far as the quote that opens its value: `password":"`, `token = '`.
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_\-]*[""']?\s*[:=]\s*[""']")]
    private static partial Regex QuotedValue();

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+|(?<=[\p{Ll}\p{Nd}])(?=\p{Lu})")]
    private static partial Regex BetweenWords();

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string?> SecretNames = new(StringComparer.Ordinal);

    // The name as a line would write it for its value to be a secret: its last words, `password` of `userPassword`,
    // `sessionid` of `session_id`. Null: it says none (`passwordChanges`, `note`).
    static string? SecretName(string name) => SecretNames.GetOrAdd(name, static name =>
    {
        var words = BetweenWords().Split(name).Where(w => w.Length > 0).ToArray();
        const string Long = "Aa1Aa1Aa1Aa1Aa1Aa1Aa1";
        for (int from = 0; from < words.Length; from++)
            foreach (string between in (string[])["_", ""])
                if (string.Join(between, words[from..]) is var said && SecretIn($"{said}={Long}") != null) return said;
        return null;
    });

    /// <summary>The text as it is shown under a name: hidden whole where the name makes it a secret, else without what looks like one in it.</summary>
    public static string WithoutSecrets(string text, string? name) => SecretNamed(name, text) != null ? Secret : WithoutSecrets(text);

    // The name a formula's value stands under: the column it ends in (`heavy.sessionId`, `first(users).password`), or the
    // one a function hands on of (`max(users.password)`). Null: it says none.
    static string? NameSaid(Expr? formula) => formula switch
    {
        PathExpr { Segs: [.., NameSeg last] } => last.Name,
        MemberExpr { Names: [.., var last] } => last,
        CallExpr { Name: "first" or "last" or "min" or "max" or "list" or "listDistinct" or "trim" or "lower" or "upper" or "text", Arg: { } of } => NameSaid(of),
        CallExpr { Name: "first" or "last" or "min" or "max" or "list" or "listDistinct" or "trim" or "lower" or "upper" or "text", Args: [var of, ..] } => NameSaid(of),
        _ => null,
    };

    readonly System.Collections.Concurrent.ConcurrentDictionary<string, string?> _secretNamesSaid = new(StringComparer.Ordinal);

    string? NameSaid(string? formula)
    {
        if (string.IsNullOrWhiteSpace(formula)) return null;
        return _secretNamesSaid.GetOrAdd(formula, static text => { try { return NameSaid(ExprParser.Parse(text).Root); } catch (SyntaxException) { return null; } });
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
    static readonly string[] SecretWords = ["eyJ", "bearer", "password", "passwd", "pwd", "secret", "key", "token", "AKIA", "PRIVATE", "sig", "sessionid", "SharedAccess", "Basic ", "ghp_", "gho_", "ghu_", "ghs_", "ghr_", "github_pat_", "xox", "sk_", "sk-"];

    // Of a table read from files with `mask secrets`: how many of its rows, in how many files, seem to hold a secret. A
    // finding of its own (a log that writes tokens out is worth telling), said by count, never by value.
    // (A unit for each table: what it reads is the table's rows.)
    // (A book that reads which rows they are, `secret(内容)` in a formula or a page, has looked at them, and its writer
    // has what to tell: then an information, not a warning said again at every edit beside the new ones. Soro-Lab r64,
    // DESIGN.md §11.298.)
    void CountSecrets()
    {
        bool looked = _tree.Statements.Any(s => s.Text.Contains("secret(", StringComparison.Ordinal));
        foreach (var t in Tables.Where(t => (Decl.MaskSecrets || t.Decl.MaskSecrets) && t.FilesRead.Count > 0))
            Made<object?>(new LeafKey("secrets", t.Key!), new Green(t.Decl.At, looked), () =>
            {
                // (The first row is named by its file, by its path when another table reads a file of that name.)
                foreach (var files in Tables.Where(other => other.FilesRead.Count > 0)) Note(files.Rows);
                CountSecrets(t.Own, looked);
                return null;
            });
    }

    // What one chunk holds of secrets: how many of its rows, the first of them (by its place in the chunk) and its kind,
    // and of each column looked at how many rows hold one in it.
    sealed record ChunkSecrets(int Rows, int First, string? Kind, int[] Of);

    void CountSecrets(TableData t, bool looked)
    {
        var raw = t.Columns.Where(c => c.Raw != null).ToList();
        int rows = 0, first = -1;
        string? kind = null;
        var each = new int[raw.Count];
        var files = new HashSet<string>();
        // Of a file's table, chunk by chunk, each a unit of its own (DESIGN.md §11.20): when a log grows, only the chunk
        // that came is looked through. (Which fields are looked at is part of what the unit is.)
        if (t.Segments.Count > 0)
        {
            var what = ("secrets", string.Join(",", raw.Select(c => c.Raw is FieldColumn f ? $"{c.Name}:{f.Field}" : c.Name)));
            foreach (var s in t.Segments)
            {
                var of = OfChunk(t, s, what, () => SecretsIn(t, raw, s.FirstRow, s.Cells.Rows.Length));
                if (of.Rows == 0) continue;
                rows += of.Rows;
                for (int c = 0; c < each.Length; c++) each[c] += of.Of[c];
                kind ??= of.Kind;
                if (first < 0) first = s.FirstRow + of.First;
                if (RowPlace(t, s.FirstRow + of.First) is { } place) files.Add(place.File);
            }
        }
        else
            for (int r = 0; r < t.RowCount; r++)
            {
                if ((r & 4095) == 0) Alive();
                if (SecretAt(t, raw, r, each) is not { } found) continue;
                rows++;
                kind ??= found;
                if (first < 0) first = r;
                if (RowPlace(t, r) is { } place) files.Add(place.File);
            }
        // (Which columns they are in, the most first: "of a column that holds them, `secret(COLUMN)`" was tried column by
        // column, of a table of eight. Soro-Lab c02, DESIGN.md §11.392.)
        const int MostNamed = 4;
        var held = Enumerable.Range(0, each.Length).Where(c => each[c] > 0).OrderByDescending(c => each[c]).ToList();
        string within = held.Count == 1 ? $" in the column '{raw[held[0]].Name}'"
            : $" in the columns {string.Join(", ", held.Take(MostNamed).Select(c => $"'{raw[c].Name}' ({each[c]:#,0})"))}{(held.Count > MostNamed ? $" and {held.Count - MostNamed} more" : "")}";
        string which = $"{t.Name} where " + string.Join(" or ", held.Take(MostNamed).Select(c => $"secret({raw[c].Name}) is not empty"));
        if (rows > 0 && looked)
            Say(new Diagnostic("SR227", Severity.Info, $"{rows:#,0} rows of '{t.Name}' in {files.Count:#,0} files seem to hold a secret ({kind}, the first at {PlaceName(t, first) ?? LabelShown(t, first)}){within}; they are masked where the table is shown, and the book reads which rows they are (`secret(…)`)", 0, t.Name), t.Decl.At);
        else if (rows > 0)
            Say(new Diagnostic("SR227", Severity.Warning, $"{rows:#,0} rows of '{t.Name}' in {files.Count:#,0} files seem to hold a secret ({kind}, the first at {PlaceName(t, first) ?? LabelShown(t, first)}){within}; they are masked where the table is shown, but they are in the files: tell whoever keeps them. Which rows: `{which}`", 0, t.Name), t.Decl.At);
    }

    ChunkSecrets SecretsIn(TableData t, List<Column> raw, int from, int count)
    {
        int rows = 0, first = -1;
        string? kind = null;
        var each = new int[raw.Count];
        for (int i = 0; i < count; i++)
        {
            if ((i & 4095) == 0) Alive();
            if (SecretAt(t, raw, from + i, each) is not { } found) continue;
            rows++;
            kind ??= found;
            if (first < 0) first = i;
        }
        return new ChunkSecrets(rows, first, kind, each);
    }

    // The kind of the first secret a row's text seems to hold, in the first column that holds one; each column that does
    // is counted in `each`.
    // (A cell that was cut, whole from its file where what is kept of it holds none, as `secret(COLUMN)` reads it: the
    // finding said 46 rows in 1 file of a table whose `subset … where secret(message) is not empty` held 47 in 2, the
    // one more a section whose token stands past what a row keeps. One count, by the one reading. Soro-Lab r134,
    // DESIGN.md §11.519.)
    string? SecretAt(TableData t, List<Column> raw, int r, int[] each)
    {
        string? kind = null;
        for (int c = 0; c < raw.Count; c++)
        {
            var text = raw[c].Raw![r];
            // (By the name of its column, a cell that alone looks like none: SecretNamed.)
            if (text.Length >= 4 && SecretName(raw[c].Name) != null && SecretNamed(raw[c].Name, text) is { } named)
            {
                kind ??= named;
                each[c]++;
                continue;
            }
            if (text.Length < 16) continue;
            string? found = HasSecretWord(text) ? SecretIn(text) : null;
            if (found == null && IsCut(text) && CutAt(new TextValue(text), t, r) is TextValue && Whole(text) is var whole && !ReferenceEquals(whole, text) && HasSecretWord(whole))
                found = SecretIn(whole);
            if (found == null) continue;
            kind ??= found;
            each[c]++;
        }
        return kind;
    }

    // (A loop, not a lambda: it is asked of every cell of every row.)
    static bool HasSecretWord(string text) => text.AsSpan().ContainsAny(SecretWordsSought);

    // (All the words looked for at once: a cell is gone over one time, however many words there are.)
    static readonly System.Buffers.SearchValues<string> SecretWordsSought = System.Buffers.SearchValues.Create(SecretWords, StringComparison.OrdinalIgnoreCase);

    readonly Dictionary<TableData, (bool Secrets, HashSet<string> Columns)> _masks = [];

    // How the tables and the values are shown, as a green: what each masks, and with how many digits (DESIGN.md §11.375).
    // Of every unit that keeps something as it is shown (a view, a chart, what a text quotes, what a check says).
    Green? _asShown;
    Green AsShown => _asShown ??= new Green([(object?)Decl.MaskSecrets, DigitsSaid(Decl.Digits),
        .. Decl.Tables.Select(t => (object?)$"{t.Name}: {t.MaskSecrets} {string.Join(", ", t.Masked)}; {DigitsSaid(t.Digits)}")]);

    static string DigitsSaid(Dictionary<string, DigitsDecl> digits) => string.Join(", ", digits.Select(d => $"{d.Key} {(d.Value.Sig ? "sig" : "places")} {d.Value.N}"));

    // Whether anything of the book is masked for its secrets: the book says it, or one of its tables. What is shown of no
    // one table (a value, an answer, a finding) may have been read from the table that says it, so it is hidden there too.
    bool HidesSecrets => Decl.MaskSecrets || Decl.Tables.Any(t => t.MaskSecrets);

    // The columns some table of the book masks whole.
    HashSet<string>? _maskedColumns;
    HashSet<string> MaskedColumns => _maskedColumns ??= [.. Decl.Tables.SelectMany(t => t.Masked)];

    // What a table masks: what it says, what the tables it is made from say, and what the book says.
    (bool Secrets, HashSet<string> Columns) MaskOf(TableData t)
    {
        lock (_masks)
        {
            if (_masks.TryGetValue(t, out var known)) return known;
            bool secrets = Decl.MaskSecrets;
            var columns = new HashSet<string>();
            var seen = new HashSet<TableData>();
            var under = new Stack<TableData>([t]);
            while (under.TryPop(out var at))
            {
                if (!seen.Add(at)) continue;
                secrets |= at.Decl.MaskSecrets;
                columns.UnionWith(at.Decl.Masked);
                if (at.Source != null) under.Push(at.Source);
                foreach (var name in at.Decl.Parts.Select(p => p.Source).Concat(at.Decl.Joins.Select(j => j.Table))) if (FindTable(name) is { } source) under.Push(source);
            }
            return _masks[t] = (secrets, columns);
        }
    }

    bool Masks(TableData t, Column c) => MaskOf(t).Columns is { Count: > 0 } columns && (columns.Contains(c.Name) || c.OfName != null && columns.Contains(c.OfName));

    /// <summary>A cell as it is shown: as <see cref="Format"/> writes it, with what the table masks hidden.</summary>
    public string Shown(TableData t, int row, Column c) => !Masks(t, c) && ShownExcluded(t, row, c) is { } struck ? struck : Shown(t, GetCell(t, row, c), c);

    /// <summary>The same of a value of a column of a table (a cell of one laid out otherwise: a view, a pivot's outline).</summary>
    public string Shown(TableData t, Value v, Column c) =>
        // (So many digits, when the table says: `places T 3`. DESIGN.md §11.202.)
        Exported(t, v, c, DigitsOf(t, c) is { } digits && WithDigits(v, digits) is { } with ? with : Format(v));

    /// <summary>
    /// A cell as it leaves the book, written <paramref name="written"/> (as it is shown, or as a file holds it: a CSV, a
    /// workbook): with what the table masks hidden. Every way out of the book goes through this. DESIGN.md §11.308.
    /// </summary>
    public string Exported(TableData t, Value v, Column c, string written)
    {
        if (written.Length > 0 && v is not ErrorValue && (Masks(t, c) || v is TextValue && GivesMasked(t, c))) return Masked;
        if (!MaskOf(t).Secrets) return written;
        // (Under a name that says what it is, the cell whole: SecretNamed.)
        // (And under the name of the column its formula hands on: `col p = password`, `show p = first(users).password`.)
        return v is not ErrorValue && (SecretNamed(c.Name, written) ?? SecretNamed(c.OfName, written) ?? SecretNamed(NameSaid((c.Decl?.Formula ?? c.Shows ?? t.Decl.PivotRowsMade.FirstOrDefault(made => (made.As ?? made.Name) == c.Name)?.Formula)?.Root), written)) != null ? Secret : WithoutSecrets(written);
    }

    /// <summary>
    /// Whether the book hides what some cell holds: a column it masks whole, or a secret found in what it reads (SR227).
    /// Then a workbook written of it holds the cells as they are shown, and no formula (one over a masked cell would
    /// calculate on the mask). DESIGN.md §11.308.
    /// </summary>
    public bool HidesCells => MaskedColumns.Count > 0 || HidesSecrets && Diagnostics.Any(d => d.Code == "SR227");

    // Whether a column the table calculates gives, as a text, what a masked column holds (`col up = upper(pin)`): its
    // texts are masked as the column is. Its numbers are not (how many, their sum), as of a formula asked (ReadsMasked).
    // (Shown as they were: 2nd code review, H.)
    bool GivesMasked(TableData t, Column c)
    {
        if (MaskOf(t).Columns.Count == 0 || c.Raw != null || c.Decl?.Formula is not { } formula) return false;
        lock (_givesMasked)
        {
            if (_givesMasked.TryGetValue(c, out var known)) return known;
            _givesMasked[c] = false;        // (while it is looked at: columns that read each other end there)
        }
        bool gives = Gives(formula.Root, true, t, 0);
        lock (_givesMasked) _givesMasked[c] = gives;
        return gives;
    }

    readonly Dictionary<Column, bool> _givesMasked = new(ReferenceEqualityComparer.Instance);

    // Whether a column of the name, of any table, gives as a text what a masked column holds (`first(log).up`: the table
    // of the row is not known from the formula).
    bool MadeOfMasked(string name) => Tables.Any(t => t.Lookup(name) is { } c && GivesMasked(t, c));

    /// <summary>What a value of a column's list (what its filter chooses from) is shown as, when that is not the value itself: null, the value.</summary>
    public string? ListedAs(TableData t, string value, Column c)
    {
        if (value.Length == 0) return null;
        if (Masks(t, c) || GivesMasked(t, c)) return Masked;
        return MaskOf(t).Secrets && WithoutSecrets(value, SecretName(c.Name) != null ? c.Name : c.OfName) is var shown && shown != value ? shown : null;
    }

    /// <summary>
    /// A value as it is shown where it is no cell of a table (a `value`, an answer, what a text quotes):
    /// <paramref name="of"/> is the formula it comes of. What looks like a secret is hidden when the book or any table of
    /// it masks secrets, and the whole of it when the formula reads a column that is masked (DESIGN.md §11.121).
    /// </summary>
    public string Shown(Value v, string? of = null, TableData? t = null)
    {
        // (A row is named by its key, which may be masked: `first(log)` of a table keyed by `pin`. 2nd code review, H.)
        if (v is RowValue row && Of(row) is { } rows && MaskOf(rows).Columns.Count > 0) return LabelShown(rows, row.Row);
        // (A value the book says the digits of, `sig g 3`, by its name. DESIGN.md §11.202.)
        var text = of != null && Decl.Digits.Count > 0 && Decl.Digits.GetValueOrDefault(of.Trim()) is { } digits && WithDigits(v, digits) is { } with ? with : Format(v);
        if (text.Length > 0 && v is not ErrorValue && of != null && ReadsMasked(of, v, t)) return Masked;
        return HidesSecrets && v is not ErrorValue ? WithoutSecrets(text, NameSaid(of)) : Hidden(text);
    }

    /// <summary>A text said of the book, without what looks like a secret in it when the book masks secrets.</summary>
    public string Hidden(string text) => HidesSecrets ? WithoutSecrets(text) : text;

    const string Masked = "‹masked›", Secret = "‹secret›";

    /// <summary>
    /// Why a text is not written into a cell: it holds what stands for something masked (`‹secret›`), so it was made of
    /// what was shown and not of what the cell holds, and would put the sign in place of the data. Null: it may be.
    /// </summary>
    internal string? Hides(string text) =>
        (HidesSecrets || MaskedColumns.Count > 0) && (text.Contains(Masked, StringComparison.Ordinal) || text.Contains(Secret, StringComparison.Ordinal))
            ? $"The text holds {(text.Contains(Masked, StringComparison.Ordinal) ? Masked : Secret)}, which stands for what the book masks: written, it would take the place of the data. Write the whole of the cell anew, or change it in the file itself."
            : null;

    // A row's name as it is shown: its key, with what the table masks hidden.
    internal string LabelShown(TableData t, int row) =>
        KeysOf(t).Count == 0 ? PlaceName(t, row) ?? RowLabel(t, row) : string.Join(", ", t.Keys.Select(k => Masks(t, k) ? Masked : MaskOf(t).Secrets ? WithoutSecrets(KeyText(Read(t, row, k)), k.Name) : KeyText(Read(t, row, k))));

    // What a cell's error says of its row, without what the row holds in a column the table masks: an error quotes the
    // value it could not read (`'pin-4711-pin' is not a number` of `number(pin)`), whatever the formula gives. (2nd code
    // review, H.)
    // An error a column that reads a masked column (itself, or through the columns it reads) took from another row
    // (`sum(num)` of `num = number(pin)`): what it quotes, `'…'`, is masked whatever row it is of.
    internal string MaskedIn(string said, TableData t, int row, Column of)
    {
        if (MaskOf(t).Columns.Count == 0) return said;
        foreach (var c in t.Columns)
            if (Masks(t, c) && Format(Read(t, row, c)) is { Length: > 0 } held && said.Contains(held, StringComparison.Ordinal))
                said = said.Replace(held, Masked, StringComparison.Ordinal);
        return ReadsMaskedColumn(t, of) ? QuotedInError().Replace(said, $"'{Masked}'") : said;
    }

    [GeneratedRegex("'[^'\n]*'")]
    private static partial Regex QuotedInError();

    bool ReadsMaskedColumn(TableData t, Column c)
    {
        if (Masks(t, c)) return true;
        if (c.Raw != null || c.Decl?.Formula is not { } formula) return false;
        lock (_readsMasked)
        {
            if (_readsMasked.TryGetValue(c, out var known)) return known;
            _readsMasked[c] = false;        // (while it is looked at)
        }
        bool reads = Names(formula.Root).Any(n => MaskedColumns.Contains(n) || t.Lookup(n) is { } other && other != c && ReadsMaskedColumn(t, other));
        lock (_readsMasked) _readsMasked[c] = reads;
        return reads;
    }

    readonly Dictionary<Column, bool> _readsMasked = new(ReferenceEqualityComparer.Instance);

    // Whether a formula gives what a masked column holds: the column itself, read of a row or by its name, and of a text
    // also what is made of it (its largest, its first letters). A number made of one (how many, their sum) is not it.
    bool ReadsMasked(string formula, Value v, TableData? t)
    {
        if (MaskedColumns.Count == 0) return false;
        try { return Gives(ExprParser.Parse(formula).Root, v is TextValue, t, 0); }
        catch (SyntaxException) { return false; }
    }

    bool Gives(Expr e, bool text, TableData? t, int depth) => e switch
    {
        PathExpr { Segs: [NameSeg alone] } when t?.Find(alone.Name) is { } own => Masks(t, own) || text && GivesMasked(t, own),
        PathExpr { Segs: [NameSeg alone] } when depth < 16 && Decl.Values.FirstOrDefault(d => d.Name == alone.Name) is { } value => Gives(value.Formula.Root, text, null, depth + 1),
        PathExpr path => path.Segs.Skip(path.Segs.Count > 1 ? 1 : 0).Any(s => s is NameSeg n && (MaskedColumns.Contains(n.Name) || text && MadeOfMasked(n.Name))),
        MemberExpr member => member.Names.Any(n => MaskedColumns.Contains(n) || text && MadeOfMasked(n)) || Gives(member.Of, text, t, depth),
        CallExpr { Name: "min" or "max" or "first" or "last" or "only" or "prev" or "next", Arg: { } arg } => Gives(arg, text, t, depth),
        CallExpr call when text => call.Arg is { } of && Gives(of, text, t, depth)
            // (Of `if`, what it gives, not what it asks.)
            || call.Args.Where((_, i) => call.Name != "if" || i % 2 == 1 || i == call.Args.Count - 1).Any(a => Gives(a, text, t, depth)),
        BinaryExpr { Op: "+" or "??" } both => Gives(both.Left, text, t, depth) || Gives(both.Right, text, t, depth),
        _ => false,
    };
}

