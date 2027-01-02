namespace Soro.Syntax;

/// <summary>
/// Reads a book statement by statement: a keyword starts each line, and lines indented under `book` or `table`
/// belong to it. A statement that cannot be read becomes a diagnostic and the next one goes on.
/// <para>
/// The text is first cut into statements (a line without its comment, or a text with its fence lines; empty lines and
/// comments are none), each the one of the version before when its text is the same. The declarations are then put
/// together of them: what a statement is read as (a column, a check, a row, a text) is read once, and kept with it;
/// what is put together of statements (a table, the book) is put together again.
/// </para>
/// </summary>
public static partial class BookParser
{
    /// <summary>The declarations of a book's text, with what cannot be read in it.</summary>
    public static BookDecl Parse(string text, List<Diagnostic> diagnostics)
    {
        var tree = Read(text, null);
        diagnostics.AddRange(tree.Diagnostics);
        return tree.Book;
    }

    internal static BookTree Read(string text, BookTree? previous, OpenBook? open = null)
    {
        var letGo = previous?.LetGo ?? new LetGo();
        var (statements, at, more) = Cut(text, previous?.Statements, letGo);
        // The books it uses (`use "共通/uipath.soro"`), each read where its `use` line stands, as if its lines were written
        // there: what each of their statements is read as, the same. A book used twice (by two books it uses) is read once;
        // one that uses itself, by way of others, is not read again. DESIGN.md §11.232.
        var order = new List<(Statement S, string? Home)>();
        var used = new Dictionary<string, UsedBook>(Workbook.PathComparer);
        var from = new Dictionary<Statement, (Statement Use, string Path, int Line)>();
        var unopened = new List<(Statement, int, Diagnostic)>();
        void Use(string written, string? by, Statement use, List<string> chain)
        {
            string path, read;
            try { (path, read) = open!(written, by); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                string where = by == null ? "" : $" ({Path.GetFileName(by)})";
                unopened.Add((use, 0, new Diagnostic("SR110", Severity.Error, $"the book \"{written}\"{where} cannot be read: {e.Message}", 0)));
                return;
            }
            // (The book being read knows no path of its own: one that names itself is told by its text.)
            if (chain.Contains(path, Workbook.PathComparer) || by == null && read.Replace("\r\n", "\n") == text.Replace("\r\n", "\n"))
            {
                if (by == null && chain.Count == 0) chain = ["this book"];
                unopened.Add((use, 0, new Diagnostic("SR110", Severity.Error, $"{string.Join(" uses ", chain.Append(path).Select(Path.GetFileName))}: a book that uses itself is not read again", 0)));
                return;
            }
            if (used.ContainsKey(path)) return;
            var before = previous?.Used.GetValueOrDefault(path);
            var book = before != null && before.Text == read ? before : new UsedBook(path, read, before?.LetGo ?? new LetGo());
            if (!ReferenceEquals(book, before)) (book.Statements, book.Lines, book.More) = Cut(read, before?.Statements, book.LetGo);
            used[path] = book;
            foreach (var s in book.Statements)
            {
                from[s] = (use, path, book.Lines[s]);
                order.Add((s, path));
                if (UseOf(s.Text) is { } nested) Use(nested, path, use, [.. chain, path]);
            }
        }
        foreach (var s in statements)
        {
            order.Add((s, null));
            if (open != null && UseOf(s.Text) is { } written) Use(written, null, s, []);
        }
        var reader = new Reader { AskedBefore = previous?.Book.TablesAsked.GroupBy(t => t.At.Text).ToDictionary(g => g.Key, g => g.First().At) ?? [] };
        foreach (var (s, home) in order) reader.Read(s, home);
        reader.Finish();
        // (A table made of a question within a formula stands where the first formula that asks it does.)
        foreach (var (made, asker, inner) in reader.AskedAt)
            if (at.TryGetValue(asker, out int line)) at[made] = line + inner;
            else if (from.TryGetValue(asker, out var there)) from[made] = there with { Line = there.Line + inner };
        reader.Said.InsertRange(0, unopened);
        return new BookTree(text, statements, at, reader.Book, reader.Said, letGo) { More = more, Used = used, From = from, Asked = [.. reader.AskedAt.Select(a => a.Made)] };
    }

    // The book a `use` line at the margin names, as written (null: the line is none). DESIGN.md §11.232.
    static string? UseOf(string line) =>
        line.StartsWith("use ", StringComparison.Ordinal) ? Lexer.WholeText(line[4..], out _)?.Trim() is { Length: > 0 } said ? said : null : null;

    // A piece of a line that is one text, `format "…"`, `folder "…"`: what it says; null where it is no text. One that
    // cannot be read (a quote written twice inside quotes) is said, with how it is written. DESIGN.md §11.301.
    // What a word that says something in words takes: a text in quotes, `note "…"`, `book "…"`, `title "…"`. Unquoted,
    // the rest of a line was taken as it stood, and a line of a text under `about` written not deep enough, `note これは…`,
    // was read as the table's note, with nothing said: every word that takes words takes them quoted, and a line of a
    // text can be none of them. DESIGN.md §11.344.
    // What a `note` says, of a thing that has none yet: a second one took the place of the first without a word, under
    // whatever it stood (DESIGN.md §11.508).
    static string OneNote(string? before, string of, string keyword, string rest) => before == null ? Said(keyword, rest)
        : throw new SyntaxException($"{of} has one `note`, and the one above this says {Lexer.Literal(before)}: what there is to say of it is one text");

    internal static string Said(string keyword, string rest)
    {
        string said = rest.Trim();
        if (said.Trim('"', '`').Trim().Length == 0) throw new SyntaxException($"write: {keyword} \"WHAT IT SAYS\"");
        if (said[0] is not ('"' or '`'))
            throw new SyntaxException($"write what it says in quotes: {keyword} {Lexer.Literal(said)}");
        return TextOf(said) ?? throw new SyntaxException($"write what it says in quotes: {keyword} {Lexer.Literal(said.Trim('"'))}");
    }

    static string? TextOf(string piece)
    {
        var text = Lexer.WholeText(piece, out var wrong);
        return wrong != null ? throw new SyntaxException(wrong) : text;
    }

    // A text cut into its statements, each the one of the version before when its text is the same (or one let go a
    // while ago, of the same text), with the line each stands on.
    // (`more`: of a statement written over several lines, how many lines it has after its first. See Open.)
    static (List<Statement>, Dictionary<Statement, int>, Dictionary<Statement, int>) Cut(string text, IReadOnlyList<Statement>? before, LetGo letGo)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        // (The statements of the version before, by their text, in order: each is taken once.)
        var kept = new Dictionary<string, Queue<Statement>>(StringComparer.Ordinal);
        if (before != null)
            foreach (var s in before)
            {
                if (!kept.TryGetValue(s.Text, out var same)) kept[s.Text] = same = new Queue<Statement>();
                same.Enqueue(s);
            }
        // (Of the versions before that: what they let go, a while. DESIGN.md §11.41.)
        var statements = new List<Statement>();
        var at = new Dictionary<Statement, int>();
        var more = new Dictionary<Statement, int>();
        for (int i = 0; i < lines.Length; i++)
        {
            string written;
            int first = i;
            // A text: a line `about` (or `page NAME`), and the lines indented under it, the blank ones among them; it
            // ends at the first line indented no further than it, as every block of the book does. Nothing in it is read
            // as the book (a `//` there is two slashes). DESIGN.md §11.319.
            if (IsText(lines[i]))
            {
                int last = TextEnd(lines, i);
                written = string.Join("\n", lines[i..(last + 1)]);
                i = last;
            }
            else
            {
                written = StripComment(lines[i]).TrimEnd();
                if (written.Trim().Length == 0) continue;
                // A line that ends with a bracket open goes on over the lines under it that are indented further, as far
                // as the one that closes it: one statement, read as if written on one line, a blank between its lines.
                // (A long `if(…)` or a list of many names stood on one line of 300 letters. A line is not gone on with
                // by what it ends with, an operator or a comma alone: a bracket is what says more is to come, and the
                // indent what is of it. Not closed where the indent ends: the statement so far, said as it is. A blank
                // line ends it, a comment alone among its lines does not. DESIGN.md §11.493.)
                int open = Open(written, 0);
                if (open > 0)
                {
                    var whole = new System.Text.StringBuilder(written);
                    i = GoOn(lines, i, open, whole, null);
                    written = whole.ToString();
                }
            }
            var statement = kept.TryGetValue(written, out var same) && same.Count > 0 ? same.Dequeue()
                : letGo.Take(written, at) ?? new Statement(written);
            statements.Add(statement);
            at[statement] = first + 1;
            if (i > first && !IsText(lines[first])) more[statement] = i - first;
        }
        foreach (var left in kept.Values)
            foreach (var s in left) letGo.Add(s);
        return (statements, at, more);
    }

    // The lines a statement goes on over, from the line it begins on (`open` brackets open at its end): each put after
    // `whole`, what is read of it so far. The last of its lines. (`parts`: where each stands, see Several.)
    static int GoOn(string[] lines, int i, int open, System.Text.StringBuilder whole, List<Part>? parts)
    {
        int indent = IndentOf(lines[i]);
        while (open > 0 && i + 1 < lines.Length && GoesOn(lines[i + 1], indent))
        {
            i++;
            var read = StripComment(lines[i]);
            var next = read.Trim();
            if (next.Length == 0) continue;
            Join(whole, next);
            parts?.Add(new Part(i, read.Length - read.TrimStart().Length, whole.Length - next.Length, next.Length));
            open = Open(next, open);
        }
        return i;
    }

    // Whether a line is one that a statement begun `indent` far in, a bracket of it open, goes on over: one further in,
    // not blank. (The one rule of it, for what cuts a book into statements and for what reads a line so far. A line as
    // far in as the first is the next statement, the bracket that closes too: every block of a book ends at the first
    // line no further in, and what finds a block by its lines goes by that. Said where it is written: Closing.)
    static bool GoesOn(string line, int indent) => line.Trim().Length > 0 && IndentOf(line) > indent;

    /// <summary>
    /// What a line of a book gives to a statement written over several: the letters from <c>Start</c> of line <c>Line</c>
    /// (from 0), <c>Length</c> of them, which stand from <c>At</c> in the statement as it is read, on one line.
    /// </summary>
    public sealed record Part(int Line, int Start, int At, int Length);

    /// <summary>
    /// The statements of a book that are written over several lines (a bracket open at the end of a line: see Cut), each
    /// with its first and its last line (from 0), what it is read as, on one line, and where each letter of that stands
    /// in the book (<see cref="Part"/>); <c>Closed</c>: its brackets are closed where it ends (not: the indent ended first).
    /// What changes a book's text by its lines finds its way by these (SeveralLines).
    /// </summary>
    public static List<(int First, int Last, string Whole, List<Part> Parts, bool Closed)> Several(string[] lines)
    {
        var found = new List<(int, int, string, List<Part>, bool)>();
        for (int i = 0; i < lines.Length; i++)
        {
            if (IsText(lines[i])) { i = TextEnd(lines, i); continue; }
            string written = StripComment(lines[i]).TrimEnd();
            if (written.Trim().Length == 0 || Open(written, 0) is not (> 0 and var open)) continue;
            int first = i;
            var whole = new System.Text.StringBuilder(written);
            var parts = new List<Part> { new(i, 0, 0, written.Length) };
            i = GoOn(lines, i, open, whole, parts);
            if (i > first) found.Add((first, i, whole.ToString(), parts, Open(whole.ToString(), 0) == 0));
        }
        return found;
    }

    /// <summary>
    /// A line of a book as far as a place in it, with the lines above it that it goes on from: of a statement written
    /// over several lines (see Cut), the whole of it so far, as if on one line; of any other line, the line so far.
    /// What is offered and told at a place is of the statement, not of the line it happens to stand on.
    /// </summary>
    public static string WholeBefore(string[] lines, int at, int character)
    {
        string before = lines[at][..character];
        string? whole = null;
        int least = IndentOf(lines[at]);
        // Each line above that is less far in than every line between: the statement may go on from it. Where it begins
        // is the one furthest up from which it does. (The first of them was taken, and that was all: a line the
        // statement goes on over may open a bracket of its own, `x > 1, sum(`, and a line under that one was told as
        // if the statement began there, with what a `col` or a `where` before it says of the names unknown.)
        for (int k = at - 1; k >= 0 && k >= at - 200 && least > 0; k--)
        {
            if (lines[k].Trim().Length == 0) break;
            if (IndentOf(lines[k]) >= least) continue;
            if (IsText(lines[k])) break;
            least = IndentOf(lines[k]);
            int depth = Open(StripComment(lines[k]), 0);
            var so = new System.Text.StringBuilder(StripComment(lines[k]).TrimEnd());
            for (int j = k + 1; j < at && depth > 0; j++)
            {
                if (!GoesOn(lines[j], least)) { depth = 0; break; }
                var next = StripComment(lines[j]).Trim();
                if (next.Length == 0) continue;
                Join(so, next);
                depth = Open(next, depth);
            }
            if (depth > 0) whole = Join(so, before.TrimStart()).ToString();
        }
        return whole ?? before;
    }

    // The next line of a statement written over several, put after what is read of it so far: a blank between them,
    // but none after a bracket that opens nor before one that closes (`if(` and `a,` and `b)` are `if(a, b)`).
    static System.Text.StringBuilder Join(System.Text.StringBuilder whole, string next)
    {
        if (next.Length == 0) return whole;
        bool tight = whole.Length > 0 && whole[^1] is '(' or '[' || next[0] is ')' or ']';
        return (tight ? whole : whole.Append(' ')).Append(next);
    }

    // How many brackets a line leaves open at its end, with so many open before it: `(` and `[`, not in a text.
    static int Open(string line, int depth)
    {
        char quoted = '\0';
        foreach (char c in line)
        {
            if (Lexer.Step(ref quoted, c)) continue;
            if (c is '(' or '[') depth++;
            else if (c is ')' or ']' && depth > 0) depth--;
        }
        // (A line that ends within a text does not go on: the quote that the next line closed was read as one that
        // opens, the bracket after it as letters of a text, and `f("a,` over `b")` was f("a, b") without a word.)
        return quoted != '\0' ? 0 : depth;
    }

    // Said of a line that begins with the bracket that closes one, as other languages set it under the line that opened
    // it: it is no line of its own (see GoesOn).
    static string Closing(string keyword) => keyword.Length > 0 && keyword[0] is ')' or ']'
        ? $": a line that goes on from one with a bracket open is further in than that line, the one that closes it too. Write the `{keyword[0]}` at the end of the line above, or further in"
        : "";

    /// <summary>
    /// Whether a line opens a text: `about` (of the book, or of the table it is under), or `page NAME` at the margin (a tab
    /// that is text alone: what is under it is Markdown, as what is under `about`). Nothing more but a comment.
    /// </summary>
    public static bool IsText(string line)
    {
        int end = line.IndexOf('\n');
        var head = StripComment(end < 0 ? line : line[..end]).TrimEnd();
        return head.Trim() == "about" || head.StartsWith("page ", StringComparison.Ordinal);
    }

    static int IndentOf(string line) => line.Length - line.TrimStart(' ').Length;

    /// <summary>The last line of the text a line opens: the last one indented further than it, before one that is not.</summary>
    public static int TextEnd(string[] lines, int open)
    {
        int indent = IndentOf(lines[open]), last = open;
        for (int j = open + 1; j < lines.Length; j++)
        {
            if (lines[j].Trim().Length == 0) continue;
            if (IndentOf(lines[j]) <= indent) break;
            last = j;
        }
        return last;
    }

    // The words a line starts with, at the margin, under a table and under a pivot: what a finding about another word
    // lists (the editor offers the same, each with what it is for; a test holds the two together. DESIGN.md §11.120).
    internal static readonly string[] FitWords = ["y", "x", "where", "weight", "through origin", "by", "note"];
    internal static readonly string[] MarginWords = ["book", "table", "pivot", "pair", "compare", "fit", "view", "chart", "page", "value", "unit", "check", "warn", "mark", "solve", "scenario", "test", "use", "folder", "places", "sig", "about"];
    /// <summary>What stands under `book`: how the whole book is. DESIGN.md §11.490.</summary>
    internal static readonly string[] BookWords = ["note", "zone", "times", "spans", "weekend", "holidays", "colors", "style", "readonly", "mask"];
    internal static readonly string[] TableWords = ["key", "col", "hidden col", "subset", "marked subset", "others", "marked others", "where", "sort", "top", "join", "left join", "full join", "show", "hide", "total", "check", "warn", "mark", "exclude", "places", "sig", "mask", "readonly", "stripes", "note", "names", "widths", "each", "range", "format", "pattern", "lines", "rest", "day", "filename", "written", "zone", "time", "start", "find", "end", "level", "about"];
    internal static readonly string[] PivotWords = ["rows", "across", "cell", "col", "hidden col", "subset", "others", "where", "sort", "top", "show", "hide", "total", "check", "warn", "places", "sig", "mask", "note", "about"];

    internal static readonly string[] CompareWords = ["except", "same", "col", "hidden col", "subset", "marked subset", "others", "marked others", "where", "sort", "top", "show", "hide", "total", "check", "warn", "mark", "places", "sig", "mask", "stripes", "note", "about"];
    internal static readonly string[] PairWords = ["by", "start", "end", "run", "gap", "time", "col", "hidden col", "subset", "marked subset", "others", "marked others", "where", "sort", "top", "show", "hide", "total", "check", "warn", "mark", "mask", "stripes", "note", "about"];

    // What a word that begins no line of the margin is a line of: a table, a pivot, a pair, a compare (the first word of
    // `hidden col` and `marked subset` too). Null: of none.
    static string? UnderWhat(string keyword)
    {
        bool In(string[] words) => words.Any(w => w == keyword || w.StartsWith(keyword + " ", StringComparison.Ordinal));
        var kinds = new List<string>();
        if (In(TableWords)) kinds.Add("a table");
        if (In(PivotWords)) kinds.Add("a pivot");
        if (In(PairWords)) kinds.Add("a pair");
        if (In(CompareWords)) kinds.Add("a compare");
        return kinds.Count == 0 ? null : kinds.Count == 1 ? kinds[0] : string.Join(", ", kinds.Take(kinds.Count - 1)) + " or " + kinds[^1];
    }

    // `pivot updates from setupapi where title = …`, `table long from quiet where length > 3d`: what a table keeps, its
    // order and how many are lines under it, as all that is said of a table is. Said with the two lines to write: "write:
    // pivot NAME from TABLE" and "after `from`, a table by its name or a file in quotes" said nothing of the `where`, and
    // the second was read as "no table is made from a pair". Soro-Lab r134, DESIGN.md §11.519.
    static void LineOnHead(string keyword, string rest)
    {
        var words = SplitOutside(rest, ' ').Where(w => w.Length > 0).ToList();
        int at = words.FindIndex(w => w is "where" or "sort" or "top");
        if (at < 3 || words[1] != "from") return;
        throw new SyntaxException($"`{words[at]}` is a line of its own under the {keyword}, two spaces in:\n{keyword} {string.Join(' ', words.Take(at))}\n  {string.Join(' ', words.Skip(at))}");
    }

    // What the statements are put together into, one after another, and what cannot be read of them.
    sealed class Reader
    {
        static readonly object Unread = new();
        public readonly BookDecl Book = new();
        public readonly List<(Statement, int, Diagnostic)> Said = [];
        // An indented text, while the line read last is it: a line after it that cannot be read may be one of the text
        // written two spaces short.
        Statement? _afterText;
        object? _current;
        ColDecl? _lastCol;
        // The subsets the line read stands under, the outermost first, each with the names at its level so far (`Beside`), by
        // how far in they stand; the first is the table itself. DESIGN.md §11.407.
        readonly List<SubsetLevel> _levels = [];
        sealed record SubsetLevel(int Indent, string? Of)
        {
            public List<string> Named { get; } = [];
            public string? Others { get; set; }
            public string? Last { get; set; }
        }
        // How far in the leftmost line of the table stands that is no subset, of those after the last subset read: a line
        // further in than it is under it, not under the subset.
        int _plain = int.MaxValue;
        // What a column of a table of several sources is in each of them, said on lines under it (`web = ts`): the column
        // line they are of, and each source's formula by its name (DESIGN.md §11.97).
        Statement? _bySourceAt;
        readonly List<(string Source, Formula Formula, Statement At)> _bySource = [];

        // The column again, with a formula for each source: the one said for it, else the one on the column's own line
        // (`col 重さ = upper(重さ)`, then only the sources it differs in, DESIGN.md §11.101), else its column of the same
        // name. Made once for the same lines (as a column with a note is).
        ColDecl BySource(TableDecl table, ColDecl over)
        {
            // (The sources too, in their order: the column is a formula for each of them. With the table's first line
            // changed and the column's lines as they were, the one made for the sources there had been was taken: a source
            // more threw, the sources the other way round read each other's formula.)
            var key = $"col by source\u0001{over.Maybe}\u0001{over.TypeText}\u0001{over.Note}\u0001{over.Formula?.Text}\u0001" + string.Join("\u0002", _bySource.Select(b => $"{b.Source}={b.Formula.Text}"))
                + "\u0001" + string.Join("\u0002", table.Parts.Select(p => p.Alias));
            var said = _bySource.ToList();
            return over.At.Read(key, () => new ColDecl(over.Name, over.At)
            {
                TypeText = over.TypeText,
                Note = over.Note,
                Maybe = over.Maybe,
                OfItself = [.. table.Parts.Select(p => !said.Any(b => b.Source == p.Alias))],
                ByPart = [.. table.Parts.Select(p => said.FirstOrDefault(b => b.Source == p.Alias).Formula ?? over.Formula ?? ExprParser.Parse(over.Name))],
            });
        }

        // A column of a table of several sources whose formula reads its own name (`col 重さ = upper(重さ)`): that name
        // can only be each source's column (the table's would be itself), so the formula is calculated in each source,
        // as one said under it for every source is (DESIGN.md §11.101).
        ColDecl Sourced(TableDecl table, ColDecl col)
        {
            // (Of a table that reads files, too: the file's column, empty where the file has none. A column a customer's
            // file has in some versions and not in others was SR205, and the book of each version another. DESIGN.md §11.492.)
            if (col.Maybe && table.Parts.Count < 2 && table.SourceFile == null)
                throw new SyntaxException($"`col {col.Name}?` is a column the data may not have: of a table that reads files (`table NAME from \"FILE\"`: empty where the file has no column '{col.Name}'), or of several sources (`table NAME from A, B`: empty in those that have none)");
            if (col.Maybe && table.Parts.Count < 2 && col.Formula != null)
                throw new SyntaxException($"`col {col.Name}?` is the file's own column '{col.Name}', empty where the file has none: it has no formula (a column a formula makes: col {col.Name} = {col.Formula.Text.Trim()})");
            bool itself = col.Formula is { } formula && Workbook.Names(formula.Root).Contains(col.Name);
            if (col.Maybe && col.Formula != null && !itself)
                throw new SyntaxException($"`col {col.Name}?` is the sources' own column '{col.Name}', empty where there is none, and {col.Formula.Text} does not read it: write col {col.Name} = {col.Formula.Text}");
            // (With a type alone, the type of each source's column: DESIGN.md §11.122.)
            if (table.Parts.Count < 2 || !itself && !col.Maybe && (col.Formula != null || col.TypeText == null)) return col;
            _bySourceAt = col.At;
            _bySource.Clear();
            return BySource(table, col);
        }

        // The folders by name a book used says, taken where this book says none of that name: the book each is of (its
        // path is from there).
        readonly Dictionary<string, string> _folderHome = [];

        // What the books used say of how the whole book is, taken where this one says none: this book's own is what it
        // says, a book used says what it is read with on its own. Two that say two things, and this book none, is said:
        // which is meant is not to be guessed (a zone guessed reads every time of the logs wrong). DESIGN.md §11.232.
        void TakeDefaults()
        {
            string Named(string home) => Path.GetFileName(home);
            void Take(string what, Func<BookDecl, string?> get, Action<BookDecl> set)
            {
                if (get(Book) != null) return;
                string? firstHome = null;
                foreach (var (home, said) in _defaults)
                {
                    if (get(said) is not { } value) continue;
                    if (firstHome == null) { firstHome = home; set(said); }
                    else if (value != get(_defaults[firstHome]))
                        Say(_usedBy[home], "SR110", $"{Named(firstHome)} says `{what} {get(_defaults[firstHome])}` and {Named(home)} `{what} {value}`: say this book's own under its `book`, `{what} …`");
                }
            }
            Take("zone", d => d.ZoneLocal ? "local" : d.Zone, d => (Book.Zone, Book.ZoneLocal) = (d.Zone, d.ZoneLocal));
            Take("times", d => d.Times, d => Book.Times = d.Times);
            Take("spans", d => d.Spans == null ? null : $"d{d.Spans[0]}h{d.Spans[1]}m{d.Spans[2]}s{d.Spans[3]}", d => Book.Spans = d.Spans);
            Take("holidays", d => d.Holidays, d => Book.Holidays = d.Holidays);
            Take("weekend", d => d.Weekend, d => Book.Weekend = d.Weekend);
            Take("colors", d => d.Colors, d => Book.Colors = d.Colors);
            Take("style", d => d.Style, d => Book.Style = d.Style);
            foreach (var (home, said) in _defaults)
            {
                Book.ReadOnly |= said.ReadOnly;
                Book.MaskSecrets |= said.MaskSecrets;
                foreach (var (name, digits) in said.Digits) Book.Digits.TryAdd(name, digits);
                foreach (var (name, folder) in said.Folders)
                {
                    if (_folderHome.TryGetValue(name, out var taken))
                    {
                        if (Placed(taken, Book.Folders[name]) != Placed(home, folder))
                            Say(_usedBy[home], "SR110", $"{Named(taken)} and {Named(home)} each say a folder '{name}': say this book's own at its margin, folder {name} \"…\"");
                    }
                    else if (Book.Folders.TryAdd(name, folder)) _folderHome[name] = home;
                }
            }
        }

        // A path a book used writes, from where that book is (its `folder` too, when it says one): whole, as it was meant
        // there. Several, with commas between, each so. Whole already, or of a variable (`%LOCALAPPDATA%/…`), as written.
        string Placed(string home, string path)
        {
            var dir = Path.GetDirectoryName(home) ?? "";
            if (_defaults.GetValueOrDefault(home)?.Folder is { } folder) dir = Path.GetFullPath(Path.Combine(dir, Workbook.Expanded(folder)));
            string One(string p)
            {
                var expanded = Workbook.Expanded(p.Trim());
                return Path.IsPathRooted(expanded) ? p.Trim() : Path.GetFullPath(Path.Combine(dir, expanded)).Replace('\\', '/');
            }
            return File.Exists(Path.Combine(dir, Workbook.Expanded(path))) || !path.Contains(',') ? One(path) : string.Join(", ", path.Split(',').Select(One));
        }

        // The columns the aggregates of the book are put in order by, where that is a formula (`cumsum(金額 sort 時刻.date)`,
        // `largest(沈黙, 後 - 前)`: ExprParser.SortedBy names it `sort: 時刻.date`): made under the table each goes over, a
        // column it works out and does not show, as a `sort` line makes one. Which table is told by what is written: one
        // named in the aggregate (`first(T …)`, `largest(T …)`), else the table the formula stands under (of a pivot, the
        // rows it is made of). Those of a question asked of the book, `Also`. DESIGN.md §11.342.
        void SortColumns()
        {
            var tables = new Dictionary<string, TableDecl>();
            foreach (var t in Book.Tables) tables.TryAdd(t.Name, t);
            // (Gathered first, then made: a table made from another's rows (not a pivot) has the other's columns, so one
            // made of the source is not made again of it, whichever was asked for first. Two of the same formula, over the
            // log and over a table made of it, were SR204, "already has a column 'by: …'". Soro-Lab r93.)
            var needed = new List<(TableDecl Table, string Name, Statement At)>();
            void Need(TableDecl t, string sort, Statement at) => needed.Add((t, sort, at));
            // (`sort 時刻.date`, `sort r.時刻` of a column that holds rows: a name of two parts, which may be a joined
            // table's column too (`顧客.名前`), told once the book is read. No join is called so: it is a formula, as
            // `sort 時刻.date + 0` is, and has the column of one. A pivot listed its rows by its keys and said nothing, and a
            // table said it had no such column. Soro-Lab r111, DESIGN.md §11.405.)
            // (`rows 時刻.date`, `across 元.部`: likewise a formula, and a key by the name a question gives it, `date`, `部`.
            // DESIGN.md §11.406.)
            foreach (var t in Book.Tables.Where(t => t.IsPivot))
            {
                var source = tables.GetValueOrDefault(t.SourceTable ?? "");
                string Key(string name, HashSet<string> taken)
                {
                    if (source == null || name.IndexOf('.') is not (> 0 and var dot)) return name;
                    string key = name;
                    if (Own(source, name) is { } own) key = own;
                    else if (Joined(source, name[..dot])) return name;
                    else
                    {
                        key = NameOf(name, taken);
                        var at = t.Shape.FirstOrDefault(s => System.Text.RegularExpressions.Regex.IsMatch(s.Text, @"^\s*(rows|across)\s") && s.Text.Contains(name, StringComparison.Ordinal)) ?? t.At;
                        t.PivotRowsMade.Add(at.Read($"key {key} = {name}", () => Sourced(t, new ColDecl(key, at) { Formula = ExprParser.Parse(name) })));
                    }
                    if (t.PivotEvery.Remove(name, out var every)) t.PivotEvery[key] = every;
                    return key;
                }
                for (int i = 0; i < t.PivotRows.Count; i++) t.PivotRows[i] = Key(t.PivotRows[i], [.. t.PivotRows.Where((_, k) => k != i)]);
                if (t.PivotCols != null) t.PivotCols = Key(t.PivotCols, [.. t.PivotRows]);
            }
            foreach (var t in Book.Tables)
                for (int i = 0; i < t.Sort.Count; i++)
                {
                    var (name, desc) = t.Sort[i];
                    if (!t.IsPivot && !Worked(name) && name.Contains('.') && Own(t, name) is { } ours) t.Sort[i] = (name = ours, desc);
                    if (Worked(name) || name.IndexOf('.') is not (> 0 and var dot) || Joined(t, name[..dot]) && name.IndexOf('.', dot + 1) < 0) continue;
                    if (t.Cols.Concat(t.PivotRowsMade).FirstOrDefault(c => c.Formula?.Text.Trim() == name) is { } same) { t.Sort[i] = (same.Name, desc); continue; }
                    string sort = SortedBy + name;
                    t.Sort[i] = (sort, desc);
                    if (t.Cols.Any(c => c.Name == sort)) continue;
                    var placed = Sourced(t, new ColDecl(sort, t.SortAt ?? t.At) { Formula = ExprParser.Parse(name), Hidden = true });
                    placed.Hidden = true;
                    t.Cols.Add(placed);
                    t.Hide.Add(sort);
                }
            // (`T.値` under the table T, or under one made from it: its own column, by its table's name, as a `where` there
            // reads it. Null: the name before the point is another's.)
            string? Own(TableDecl? t, string name)
            {
                int dot = name.IndexOf('.');
                string called = name[..dot];
                var seen = new HashSet<string>();
                for (var at = t; at != null && seen.Add(at.Name) && !at.Cols.Any(c => c.Name == called) && !at.Joins.Any(j => j.Alias == called); at = !at.IsPivot && at.SourceTable is { } up ? tables.GetValueOrDefault(up) : null)
                    if (at.Name == called) return name[(dot + 1)..];
                return null;
            }
            bool Joined(TableDecl t, string called)
            {
                if (t.Cols.Any(c => c.Name == called)) return false;
                if (tables.ContainsKey(called)) return true;
                var seen = new HashSet<string>();
                for (var at = t; at != null && seen.Add(at.Name); at = at.SourceTable is { } up ? tables.GetValueOrDefault(up) : null)
                    if (at.Joins.Any(j => j.Alias == called)) return true;
                return false;
            }
            bool Above(TableDecl t, string name)
            {
                var seen = new HashSet<string>();
                for (var at = t; !at.IsPivot && at.SourceTable is { } up && seen.Add(up) && tables.GetValueOrDefault(up) is { } source; at = source)
                    if (needed.Any(n => n.Table == source && n.Name == name) || source.Cols.Any(c => c.Name == name)) return true;
                return false;
            }
            void Make(TableDecl t, string sort, Statement at)
            {
                if (t.Cols.Any(c => c.Name == sort || c.As == sort) || Above(t, sort)) return;
                string said = Said(sort);
                // (One the table has by that very formula: sorted by it, as a `sort` line is. The name is the aggregate's, so
                // the column is made all the same, of the same formula.)
                ColDecl made;
                try { made = new ColDecl(sort, at) { Formula = ExprParser.Parse(said), Hidden = true }; }
                catch (SyntaxException) { return; }
                var placed = Sourced(t, made);
                placed.Hidden = true;
                t.Cols.Add(placed);
                t.Hide.Add(sort);
            }
            void Of(Formula? f, TableDecl? over, Statement at, TableDecl? along = null)
            {
                if (f != null && Sorting(f.Text))
                    SortsOf(f.Root, over?.Name, (along ?? over)?.Name, tables.ContainsKey, (table, sort) => Need(tables[table], sort, at));
            }
            TableDecl? Rows(TableDecl t) => t.IsPivot && t.SourceTable != null ? tables.GetValueOrDefault(t.SourceTable) : t;
            foreach (var v in Book.Values) Of(v.Formula, null, v.At);
            foreach (var c in Book.Checks) Of(c.Formula, null, c.At);
            foreach (var t in Book.Tables.ToList())
            {
                foreach (var c in t.Cols.ToList()) Of(c.Formula, Rows(t), c.At, t);
                // (A pivot's `where` is of the rows it is made of, as its columns' aggregates are: a window there put in
                // order by a formula, `where rank(sort 値 * -1) <= 3`, has its column under that table. Made under the
                // pivot it was SR208, "each row stands for several of its rows". DESIGN.md §11.451.)
                Of(t.Where, Rows(t), t.WhereAt ?? t.At);
                foreach (var c in t.Checks) Of(c.Formula, t, c.At);
                foreach (var m in t.Marks) Of(m.Condition, t, m.At);
                foreach (var x in t.Excludes) Of(x.Condition, t, x.At);
                if (t.SourceTable != null && tables.GetValueOrDefault(t.SourceTable) is { } source)
                {
                    if (t.PairStart is var (_, starts, startAt)) Of(starts, source, startAt);
                    if (t.PairEnd is var (_, ends, endAt)) Of(ends, source, endAt);
                }
            }
            foreach (var fit in Book.Fits)
            {
                var source = tables.GetValueOrDefault(fit.Source);
                Of(fit.Y, source, fit.At); Of(fit.X, source, fit.At); Of(fit.Where, source, fit.At); Of(fit.Weight, source, fit.At);
            }
            // (The aggregates a text quotes, `{{ largest(沈黙, 後 - 前).後 }}`, `{{ T show … sort … }}`: of the table a
            // question of rows asks of, or as an expression.)
            var texts = Book.Texts.Concat(Book.Tables.SelectMany(t => t.Texts)).Concat(Book.Views.SelectMany(v => v.Texts)).Concat(Book.Charts.SelectMany(c => c.Texts)).Concat(Book.Pages.SelectMany(p => p.Texts));
            foreach (var text in texts)
                foreach (System.Text.RegularExpressions.Match quote in System.Text.RegularExpressions.Regex.Matches(text.Text, @"\{\{(.*?)\}\}"))
                    foreach (var (table, sort) in SortsAsked(quote.Groups[1].Value, Book)) if (tables.GetValueOrDefault(table) is { } t) Need(t, sort, text.At);
            foreach (var (table, sort) in Also.Value ?? []) if (tables.GetValueOrDefault(table) is { } t) Need(t, sort, t.At);
            foreach (var (t, name, at) in needed) Make(t, name, at);
            // (When each row of a pivot began, the first of the rows it is made of: the column its rows are told in
            // time by, as a pair has the one its rows begin at. Not shown. DESIGN.md §11.453.)
            // (Not shown, as nothing the book works out for itself is: TableData.Shown.)
            foreach (var t in Book.Tables.Where(t => t.IsPivot && t.Cols.All(c => c.Name != RowsBegan)))
                t.Cols.Add(t.At.Read("col " + RowsBegan, () => new ColDecl(RowsBegan, t.At) { Formula = ExprParser.Made($"{ExprParser.RowsBegan}()"), Hidden = true }));
        }

        // What is put together of the whole book: the columns a pivot's `rows` calculates go into its source.
        public void Finish()
        {
            PutTogether();
            // (Read as the others all the way, then apart from them: they are in no list of the book's tables.)
            Book.TablesAsked.AddRange(Book.Tables.Where(t => t.Asked));
            Book.Tables.RemoveAll(t => t.Asked);
        }

        /// <summary>The statements the version before made for questions of groups within formulas, by the question: the same one is that table again.</summary>
        public IReadOnlyDictionary<string, Statement> AskedBefore { get; init; } = new Dictionary<string, Statement>();
        /// <summary>The statements made for those questions, each with the one that asks it (and how many lines into it).</summary>
        public readonly List<(Statement Made, Statement At, int Inner)> AskedAt = [];

        // The groups the book's aggregates go over (`only(失敗 by 名, count())`), each a question of groups: each made the pivot the
        // same lines written in the book would be, by the question's words for a name (GroupsAsked), once however many
        // ask it. Those of the texts' quotes, of a question asked of the book (`AlsoGroups`), and those within one
        // another too. DESIGN.md §11.399.
        void AskedTables()
        {
            var known = new HashSet<string>();
            var asked = new Queue<(GroupsAsked Groups, Statement At, int Inner)>();
            void Of(Formula? f, Statement at, int inner = 0)
            {
                foreach (var g in f?.Groups ?? []) if (known.Add(g.Text)) asked.Enqueue((g, at, inner));
            }
            void Text(string? said, Statement at, int inner = 0)
            {
                if (said != null) foreach (var g in GroupsIn(said)) if (known.Add(g.Text)) asked.Enqueue((g, at, inner));
            }
            void Under(TableDecl t)
            {
                foreach (var c in t.Cols.Concat(t.PivotRowsMade))
                {
                    Of(c.Formula, c.At);
                    foreach (var f in c.ByPart ?? []) Of(f, c.At);
                }
                if (t.Cell != null) Of(t.Cell.Formula, t.Cell.At);
                Of(t.Where, t.WhereAt ?? t.At);
                if (t.Around is var (around, aroundAt)) Of(around, aroundAt);
                foreach (var c in t.Checks) Of(c.Formula, c.At);
                foreach (var m in t.Marks) Of(m.Condition, m.At);
                foreach (var x in t.Excludes) Of(x.Condition, x.At);
                foreach (var s in t.CompareSame) Of(s.Near, s.At);
                if (t.PairStart is var (_, starts, startAt)) Of(starts, startAt);
                if (t.PairEnd is var (_, ends, endAt)) Of(ends, endAt);
            }
            foreach (var v in Book.Values) Of(v.Formula, v.At);
            foreach (var c in Book.Checks) Of(c.Formula, c.At);
            foreach (var t in Book.Tables) Under(t);
            foreach (var fit in Book.Fits) foreach (var f in new[] { fit.Y, fit.X, fit.Where, fit.Weight }) Of(f, fit.At);
            foreach (var solve in Book.Solves)
            {
                Text(solve.Objective, solve.ObjectiveAt ?? solve.At);
                foreach (var c in solve.Conditions) Text(c.Text, c.At);
            }
            foreach (var e in Book.Tests.SelectMany(t => t.Expect)) Text(e.Text, e.At);
            foreach (var text in Book.Texts.Concat(Book.Tables.SelectMany(t => t.Texts)).Concat(Book.Views.SelectMany(v => v.Texts)).Concat(Book.Charts.SelectMany(c => c.Texts)).Concat(Book.Pages.SelectMany(p => p.Texts)))
                if (HoldsGroups(text.Text) || text.Text.Contains(" every ", StringComparison.Ordinal) || text.Text.Contains(" having ", StringComparison.Ordinal))
                    foreach (System.Text.RegularExpressions.Match quote in System.Text.RegularExpressions.Regex.Matches(text.Text, @"\{\{(.*?)\}\}"))
                        Text(quote.Groups[1].Value, text.At, 1 + text.Text.AsSpan(0, quote.Index).Count('\n'));
            foreach (var g in AlsoGroups.Value ?? []) if (known.Add(g.Text)) asked.Enqueue((g, new Statement(g.Text), 0));

            while (asked.TryDequeue(out var one))
            {
                var (groups, by, inner) = one;
                var at = AskedBefore.GetValueOrDefault(groups.Text) ?? new Statement(groups.Text);
                Statement Line(string line)
                {
                    var made = at.Read("asked: " + line, () => new Statement(line));
                    AskedAt.Add((made, by, inner));
                    return made;
                }
                AskedAt.Add((at, by, inner));
                TableDecl Made(string name, string source, bool pivot)
                {
                    var t = new TableDecl(name, at) { IsPivot = pivot, SourceTable = source, Asked = true };
                    t.Shape.Add(at);
                    Book.Tables.Add(t);
                    return t;
                }
                void Put(TableDecl t, string keyword, string rest) => Child(t, Line($"  {keyword} {rest}"), keyword, rest, 2);
                try
                {
                    var its = Made(groups.Pivot, groups.Table, pivot: true);
                    if (groups.Where.Length > 0) Put(its, "where", groups.Where);
                    Put(its, "rows", string.Join(", ", groups.Keys.Select(k => (k.Name == k.Formula ? k.Name : $"{k.Name} = {k.Formula}") + (k.Every != null ? $" every {k.Every}" : ""))));
                    foreach (var (name, formula) in groups.Columns) Put(its, "col", $"{name} = {formula}");
                    Under(its);
                    if (groups.Having != null)
                    {
                        its = Made(groups.Text, groups.Pivot, pivot: false);
                        Put(its, "where", groups.Having);
                        Under(its);
                    }
                    if (groups.Sort != null) Put(its, "sort", groups.Sort);
                    if (groups.Top is { } top) Put(its, "top", $"{top}");
                }
                catch (SyntaxException e) { Say(at, "SR111", e.Message); }
            }
        }

        void PutTogether()
        {
            TakeDefaults();
            AskedTables();
            SortColumns();
            foreach (var pair in Book.Tables.Where(t => t.IsPair).ToList()) Pair(pair);
            // A compare shows how its rows agree first, and is a check of the book: that they all do (DESIGN.md §11.248).
            foreach (var compare in Book.Tables.Where(t => t.IsCompare).ToList())
            {
                if (compare.Show.Count == 0)
                {
                    compare.Show.AddRange([CompareState, CompareDiffers, "*"]);
                    compare.ShowAt = compare.At;
                }
                // (In its own `where`, and the moments that ends with, the compare's name is every row of the two as they
                // are paired, the table between: which of them are listed is what is being said. As under a pair.)
                // (That table goes by a name of its own, on no line, whenever a `where` is asked of its rows: the row that
                // asks, `where any(T after this)`, is a row of it, and by the compare's name it was looked for among the
                // rows being chosen, "no table with times", on every row.)
                if (compare.Where != null || compare.Around != null)
                {
                    string whole = compare.Name + "_whole";
                    while (Book.Tables.Any(t => t.Name == whole) || Book.Values.Any(v => v.Name == whole)) whole += "_";
                    compare.WholeAs = whole;
                    var names = new Dictionary<string, string> { [compare.Name] = whole };
                    bool own = compare.Cols.All(c => c.Name != compare.Name);
                    if (own && compare.Where is { } keeps && RenamedRead(keeps, names) is { } asked) compare.Where = asked;
                    if (own && compare.Around is var (moments, saidAt) && Renamed(moments.Text, names) is var about && about != moments.Text)
                        try { compare.Around = (ExprParser.Around(about), saidAt); } catch (SyntaxException) { }
                }
                // (Of every row of the two as they are paired: `where` under a compare says which rows it lists.)
                string agree = $"agree({compare.Name})";
                Book.Checks.Add(compare.At.Read("compare agrees", () => new CheckDecl(ExprParser.Made(agree), false, compare.At, $"{compare.SourceTable} and {compare.Joins[0].Alias} agree")));
            }
            // A table of sections: its lines in `内容`, as what the rows of other logs say is (a table of them all needs no line for it), when `rest` names no column; each `find` a column of what the
            // first line written so holds, read from that column as `match` reads (whole, past what a row keeps),
            // and made what its type says. Before the columns the book writes, which may read them.
            foreach (var t in Book.Tables.Where(t => t.Sections.Length > 0 || t.Finds.Count > 0 || t.LevelBy.Count > 0))
            {
                bool sections = t.Sections.Contains("\tstart");
                if (!sections && t.Sections.Length > 0) { Say(t.At, "SR110", "`end` says where a section ends: it goes with `start`, the line a section begins with"); continue; }
                if (t.Pattern == null) { Say(t.Finds.Count > 0 ? t.Finds[0].At : t.LevelAt!, "SR110", "`find` and `level` read the lines under a row of a text: they go with `start` (or `format` or `pattern`)"); continue; }
                if (sections) t.Rest ??= PatternRows.Names(t.Pattern).Contains("message") ? "body" : "message";
                string under = t.Rest ?? PatternRows.Names(t.Pattern)[^1];
                int at = 0;
                if (t.LevelBy.Count > 0)
                {
                    if (t.Cols.Any(c => c.Name == "level") || PatternRows.Names(t.Pattern, t.Rest).Contains("level"))
                        Say(t.LevelAt!, "SR110", $"'level' is a column of '{t.Name}' already: `level` makes the column level");
                    else
                    {
                        string grave = "\"Info\"";
                        foreach (var (pattern, level) in Enumerable.Reverse(t.LevelBy))
                            grave = $"if(matchCount({under}, {Lexer.Literal(pattern)}) > 0, \"{level}\", {grave})";
                        string made = grave;
                        t.Cols.Insert(at++, t.LevelAt!.Read($"level level = {made}", () => new ColDecl("level", t.LevelAt!) { Formula = ExprParser.Parse(made) }));
                    }
                }
                foreach (var (format, said) in t.Finds)
                    foreach (var (name, pattern, type) in PatternRows.Found(format))
                    {
                        if (t.Cols.Any(c => c.Name == name) || PatternRows.Names(t.Pattern, t.Rest).Contains(name))
                        { Say(said, "SR110", $"'{name}' is a column of '{t.Name}' already: a `find` names a column of its own"); continue; }
                        string found = $"match({under}, {Lexer.Literal(pattern)})";
                        string formula = type switch
                        {
                            "level" => $"level({found})",
                            "int" or "number" => $"number({found})",
                            "date" => $"date({found})",
                            "datetime" => $"datetime({found})",
                            _ when type.StartsWith("datetime ", StringComparison.Ordinal) => $"datetime({found}, {Lexer.Literal(type["datetime ".Length..].Trim())})",
                            _ when type.StartsWith("date ", StringComparison.Ordinal) => $"date({found}, {Lexer.Literal(type["date ".Length..].Trim())})",
                            _ => found,
                        };
                        t.Cols.Insert(at++, said.Read($"find {name} = {formula}", () => new ColDecl(name, said) { Formula = ExprParser.Parse(formula) }));
                    }
            }
            foreach (var pivot in Book.Tables.Where(t => t.IsPivot))
                foreach (var c in pivot.Cols.Where(c => c.OfSource != null))
                {
                    var from = Book.Tables.FirstOrDefault(t => t.Name == pivot.SourceTable && !t.IsPivot);
                    if (!pivot.PivotRows.Any(pivot.PivotEvery.ContainsKey))
                        Say(c.At, "SR110", $"`of {c.OfSource}` leaves a column empty before the first row '{c.OfSource}' has and after its last, of a pivot whose rows run without a gap: `rows day = time.date every day`. Here every row has rows of its own: write the column without it");
                    else if (from is { Parts.Count: > 0 } && from.Parts.All(p => p.Alias != c.OfSource))
                        Say(c.At, "SR110", $"'{c.OfSource}' is no source of '{from.Name}' (sources: {string.Join(", ", from.Parts.Select(p => p.Alias))})");
                }
            // The files of a folder the book names (`from steinberg "Activation Manager/Logs/*.txt"`): the folder's path
            // before the file's, now that every `folder NAME "…"` is read, wherever in the book it stands.
            // (Of a table of a book used: from where that book is, or where the book that says the folder is, the folder of
            // this book when it says one of that name. DESIGN.md §11.232.)
            foreach (var t in Book.Tables)
            {
                string? Within(string? file)
                {
                    if (file == null || file.Length == 0) return file;
                    string? home = t.Home;
                    if (file[0] == BookDecl.InFolder)
                    {
                        int end = file.IndexOf(BookDecl.InFolder, 1);
                        string folder = file[1..end], path = file[(end + 1)..];
                        if (Book.Folders.TryGetValue(folder, out var held))
                        {
                            file = held.TrimEnd('/', '\\') + "/" + path.TrimStart('/', '\\');
                            home = _folderHome.GetValueOrDefault(folder);
                        }
                        else
                        {
                            Say(t.At, "SR110", $"'{folder}' is no folder of the book: a folder is named at the margin, folder {folder} \"C:/…\", and a table reads a file of it, from {folder} \"{path}\""
                                + (Book.Folders.Count > 0 ? $" (folders: {string.Join(", ", Book.Folders.Keys)})" : "") + (Book.Tables.Any(x => x.Name == folder) ? $". The lines inside the rows of the table '{folder}' are `from {folder} lines \"PATTERN\"`" : ""));
                            file = path;
                        }
                    }
                    if (home == null) return file;
                    t.Written ??= file;
                    return Placed(home, file);
                }
                t.SourceFile = Within(t.SourceFile);
                for (int i = 0; i < t.Parts.Count; i++)
                    if (t.Parts[i].IsFile) t.Parts[i] = t.Parts[i] with { Source = Within(t.Parts[i].Source)! };
            }
            // The lines inside the rows of another table (`from 節 lines "^!!!"`): its files, and each of its columns by
            // rowOf. After the sections are made: the columns their `find` and `level` make are theirs too.
            foreach (var t in Book.Tables.Where(t => t.LinesOf != null))
            {
                var of = Book.Tables.FirstOrDefault(x => x.Name == t.LinesOf);
                if (of?.SourceFile == null || of.Pattern == null || of.LinesOf != null)
                {
                    Say(t.At, "SR110", of == null ? $"'{t.LinesOf}' is no table of the book: `from TABLE lines \"PATTERN\"` is the lines inside the rows of a table that reads a text file"
                        : $"'{t.LinesOf}' reads no text file by a `start`, `format` or `pattern`: `from TABLE lines \"PATTERN\"` is the lines inside the rows of a table that does (the sections of a log)");
                    (t.SourceFile, t.Pattern, t.Lines) = (null, null, null);
                    continue;
                }
                (t.SourceFile, t.Written, t.Home) = (of.SourceFile, of.Written, t.Home ?? of.Home);
                t.Except.AddRange(of.Except);
                t.Pattern ??= "^(?<message>.*)$";
                var own = PatternRows.Names(t.Pattern, t.Rest).Concat(t.Cols.Select(c => c.Name)).ToHashSet();
                int at = 0;
                foreach (var name in PatternRows.Names(of.Pattern).Where(n => n != PatternRows.Unkept).Concat(of.Cols.Select(c => c.Name)).Distinct())
                {
                    if (own.Contains(name) || name == of.Rest) continue;
                    string formula = $"rowOf({of.Name}).{name}";
                    t.Cols.Insert(at++, t.At.Read($"lines {name} = {formula}", () => new ColDecl(name, t.At) { Formula = ExprParser.Parse(formula) }));
                }
            }
            foreach (var t in Book.Tables.Where(t => t.Day != null && t.Clocks.Length == 0))
                Say(t.DayAt!, "SR110", "`day` gives a day to the times a format reads as {NAME:time}: format \"{time:time} [{level}] {message}\"");
            foreach (var pivot in Book.Tables.Where(t => t.IsPivot && t.PivotRowsMade.Count > 0))
                if (Book.Tables.FirstOrDefault(t => t.Name == pivot.SourceTable) is { } source)
                {
                    // What its `rows` calculate reads the rows of the source as the same formula does anywhere: the
                    // pivot's `where` chooses the rows grouped and changes none a window goes along. Where it could have
                    // been meant to, the key says which, or is refused: of `where 発信 = "Svc"` and `rows 区間 = runs(時刻
                    // gap 5min)`, the runs of Svc's rows (§11.112) are `runs(時刻 gap 5min where 発信 = "Svc")` or a
                    // pivot from a subset, those of every row `runs(logs.時刻 gap 5min)`. DESIGN.md §11.359.
                    // A window of a key beside other keys counts the rows of each of their groups apart, as an aggregate
                    // of a group does: of `rows 発信, 区間 = runs(時刻 gap 10min)`, the runs of each writer (DESIGN.md
                    // §11.114). The runs of every row, split by writer, are a column of the source: `col 区間 = runs(時刻
                    // gap 10min)`, `rows 区間, 発信`.
                    var keys = pivot.PivotRows.Where(k => pivot.PivotRowsMade.FirstOrDefault(m => m.Name == k) is not { Formula: { } f } || !HasWindow(f.Text)).ToList();
                    string? keeps = pivot.Where?.Text;
                    // In the source each goes by a name of its own, `日別_日`, which nobody writes (ColDecl.As): among the
                    // source's rows `日` is then no column, and a formula of another table that says `日` there means its
                    // own. What the pivot itself says of the source's rows by those names (its `where`, the keys its
                    // windows run within) is read by the names there. DESIGN.md §11.255.
                    var there = pivot.PivotRowsMade.Where(m => m.Formula != null).GroupBy(m => m.Name).ToDictionary(g => g.Key, g => Made(pivot.Name, g.Key));
                    if (pivot.Where is { } narrowing && RenamedRead(narrowing, there) is { } narrowed) pivot.Where = narrowed;
                    for (int i = 0; i < pivot.PivotRowsMade.Count; i++)
                    {
                        if (pivot.PivotRowsMade[i] is not { Formula: { } formula } made) continue;
                        string over = formula.Text;
                        if (made.Name != pivot.PivotCols)
                        {
                            if (keeps != null && Workbook.Unsaid(formula, source.Name, keeps, n => Book.Tables.Any(t => t.Name == n)) is { } unsaid) Say(made.At, "SR110", unsaid);
                            over = WindowsWithin(over, [.. keys.Where(k => k != made.Name).Select(k => there.GetValueOrDefault(k, k))]);
                        }
                        string name = there[made.Name];
                        pivot.PivotRowsMade[i] = made.At.Read($"rows {name} = {over}",
                            () => new ColDecl(name, made.At) { TypeText = made.TypeText, Formula = ExprParser.Parse(over), Note = made.Note, As = made.Name, For = pivot.Name, KeySaid = formula.Text });
                    }
                    source.Cols.AddRange(pivot.PivotRowsMade);
                    source.ForPivots.AddRange(pivot.PivotRowsMade.Select(c => (c, pivot.Name)));
                }
        }

        // A pair, read as what it is made of: columns its source calculates for it (the time of a row that begins; on that
        // row, the time of the row that ends it), and a table of the rows that begin. The row that ends one is the next
        // that ends, of the same `by`, before another begins: what begins twice is twice begun, the first not ended.
        // (`ended`: nothing found is no row, so `終了 - 開始` of what did not end is empty and no mistake.)
        void Pair(TableDecl pair)
        {
            if (pair.PairStart is not var (startName, starts, startAt) || pair.PairEnd is not var (endName, ends, endAt))
            {
                Say(pair.At, "SR110", "a pair says what begins and what ends: `start began = CONDITION` and `end ended = CONDITION` under it (rows of its source; the two columns hold their times), and `by COLUMN` for what joins them; or `end ended = next` where no row ends one and each lasts until the next begins; or, for rows close in time as one, `run began to ended gap 10min`; or, for the silences of each `by`, `gap since to until over usual`");
                pair.IsPair = false;
                pair.Where ??= ExprParser.Parse("false");
                return;
            }
            if (startName == endName) { Say(endAt, "SR110", $"the two columns of a pair have two names: '{startName}' is its start"); return; }
            // A pair with a `where`: the pair with every row of it, by a name of no line, and under the name written the
            // rows of it the condition keeps, with what is written under the pair: as `table NAME from PAIR` and `where`
            // are, which is what was said to write where the condition could not be read (SR234). The condition is then
            // asked of the pair's rows. (TableDecl.RowsOfPair; DESIGN.md §11.439.)
            // (And one put in order by a column of its own that adds up rows, `sort n desc` of `col n = count()`: by what its
            // rows hold, which is known when they are made.)
            if ((pair.Where != null || pair.Around != null || pair.Sort.Any(by => pair.Cols.FirstOrDefault(c => c.Name == by.Name)?.Formula is { } made && Workbook.Aggregate(made.Root) != null)) && !pair.Asked)
            {
                string whole = pair.Name + "_whole";
                while (Book.Tables.Any(t => t.Name == whole) || Book.Values.Any(v => v.Name == whole)) whole += "_";
                var all = new TableDecl(whole, pair.At)
                {
                    IsPair = true, Asked = true, KeptAs = pair.Name, SourceTable = pair.SourceTable, PairStart = pair.PairStart, PairEnd = pair.PairEnd,
                    PairEndsAtNext = pair.PairEndsAtNext, PairTime = pair.PairTime, PairGap = pair.PairGap, PairRun = pair.PairRun,
                };
                all.PairBy.AddRange(pair.PairBy);
                all.Shape.AddRange(pair.Shape);
                Book.Tables.Add(all);
                // (In its own `where` the pair's name is the pair, every row of it: which of them are kept is what is
                // being said. `where count(X same K) > 1`, `where X.値 > 1` under `pair X` read the rows kept, which
                // are not made yet. DESIGN.md §11.443.)
                if (pair.Where is { } keeps && pair.Cols.All(c => c.Name != pair.Name) && RenamedRead(keeps, new Dictionary<string, string> { [pair.Name] = whole }) is { } asked)
                    pair.Where = asked;
                // (And in the moments its `where` ends with, `where … around first(X) within 3d`, `around X within 1
                // rows`: they were "read while the tables are made", "no column of times", and of rows counted, no row
                // kept with nothing said. DESIGN.md §11.445.)
                if (pair.Around is var (moments, saidAt) && pair.Cols.All(c => c.Name != pair.Name) && Renamed(moments.Text, new Dictionary<string, string> { [pair.Name] = whole }) is var about && about != moments.Text)
                    try { pair.Around = (ExprParser.Around(about), saidAt); } catch (SyntaxException) { }
                // (And there the pair has the columns written under it, `where count(X where took > 10s) > 1` of `col took
                // = e - s`: those the condition names, and what they read, are calculated of every row of the pair too.
                // They were of the rows kept alone, and the pair's name in its `where` had its two ends and no more:
                // "unknown name 'took'", and "'took' is a column of 'X'" in the same breath. Not one that goes over the
                // pair's own rows (a window, an aggregate of them): of the rows kept that is another thing, and is not
                // known before they are.)
                if (pair.Where?.Text.Contains(whole, StringComparison.Ordinal) == true || pair.Around?.Item1.Text.Contains(whole, StringComparison.Ordinal) == true)
                {
                    var under = pair.Cols.Where(c => c is { Formula: not null, Subset: false, ByPart: null, For: null }).GroupBy(c => c.Name).ToDictionary(g => g.Key, g => g.First());
                    static IEnumerable<string> Words(string? text) => text == null ? [] : System.Text.RegularExpressions.Regex.Matches(text, @"[\p{L}_][\p{L}\p{Nd}_]*").Select(m => m.Value);
                    var wanted = new HashSet<ColDecl>();
                    void Want(string name)
                    {
                        if (under.TryGetValue(name, out var c) && wanted.Add(c)) foreach (var read in Words(c.Formula!.Text)) Want(read);
                    }
                    foreach (var said in Words(pair.Where?.Text).Concat(Words(pair.Around?.Item1.Text))) Want(said);
                    bool OverItself(Expr? e) => e switch
                    {
                        CallExpr { IsAggregate: true, IsWindow: true } => true,
                        CallExpr { IsAggregate: true } c => (c.OfTable ?? (c.Arg is PathExpr { Segs: [NameSeg head, ..] } && !under.ContainsKey(head.Name) && Book.Tables.Any(t => t.Name == head.Name) ? head.Name : null)) is { } of
                            ? of == pair.Name || of == whole
                            : all.PairRun == null,
                        CallExpr c => c.Args.Any(OverItself) || OverItself(c.Arg) || OverItself(c.Where),
                        UnaryExpr u => OverItself(u.Operand),
                        MemberExpr m => OverItself(m.Of),
                        BinaryExpr b => OverItself(b.Left) || OverItself(b.Right),
                        PathExpr p => p.Segs.OfType<IndexSeg>().Any(i => i.Keys.Any(OverItself)),
                        _ => false,
                    };
                    var not = wanted.Where(c => OverItself(c.Formula!.Root)).ToHashSet();
                    while (wanted.FirstOrDefault(c => !not.Contains(c) && Words(c.Formula!.Text).Any(read => under.TryGetValue(read, out var one) && not.Contains(one))) is { } reads) not.Add(reads);
                    foreach (var c in pair.Cols.Where(c => wanted.Contains(c) && !not.Contains(c)))
                        all.Cols.Add(c.At.Read($"of every row: col {c.Name}", () => new ColDecl(c.Name, c.At) { Formula = c.Formula, TypeText = c.TypeText, Hidden = true, OfEveryRow = true }));
                }
                (pair.IsPair, pair.RowsOfPair, pair.SourceTable) = (false, true, whole);
                (pair.PairStart, pair.PairEnd, pair.PairGap, pair.PairRun, pair.PairTime, pair.PairEndsAtNext) = (null, null, null, null, null, false);
                pair.PairBy.Clear();
                Pair(all);
                return;
            }
            // (`end 終了 = next`: what ends a row is what begins the next, of its `by`. Each row is then found ended by
            // the next as any pair's is, and the row that ended it is not in it: LastingOf.)
            if (pair.PairEndsAtNext)
            {
                ends = starts;
                pair.PairEnd = (endName, starts, endAt);
            }
            var source = Book.Tables.FirstOrDefault(t => t.Name == pair.SourceTable && !t.IsPivot);
            // The column of times of a table, as the book's lines tell it: the one it says (`time COLUMN`), the first its
            // `format` reads as a time, a column typed one; of a table made from another, that one's; and of a table of
            // several sources, the column that is the time of one of them (by its name there, or by the line `of SOURCE =
            // COLUMN` under it). (A table of five logs, each with `{時刻:datetime}` in its format, put in order by `sort
            // 時刻`: a pair of its rows was refused until `time 時刻` was written, while `after` and `before` told its rows
            // by that column without a word. Soro-Lab r62, DESIGN.md §11.296.)
            string? TimeSaid(TableDecl? of, int deep = 0)
            {
                if (of == null || deep > 16) return null;
                if (!of.IsPair && of.PairTime is { } said) return said;
                if (of.Times.Concat(of.Day != null ? of.Clocks : []).FirstOrDefault() is { } read) return read;
                // (Typed one however its times are written: `: datetime unixms`, `: datetime "M/d/yyyy h:mm:ss tt"`. A pair
                // of a table whose one column of times was `col timestamp : datetime unixms` was refused with "no column is
                // typed `: datetime`". Soro-Lab r146, DESIGN.md §11.533.)
                if (TimeTyped(of) is { } typed) return typed;
                if (of.Parts.Count > 0)
                {
                    var theirs = of.Parts.Select(p => p.IsFile ? null : TimeSaid(Book.Tables.FirstOrDefault(t => t.Name == p.Source && t != of), deep + 1)).ToArray();
                    bool Theirs(ColDecl c) => c.Formula == null && !c.Maybe && c.As == null
                        && theirs.Select((time, i) => time != null && time == (c.ByPart != null && c.OfItself?[i] != true ? c.ByPart[i].Text.Trim() : c.Name)).Any(same => same);
                    return of.Sort.Select(by => of.Cols.FirstOrDefault(c => c.Name == by.Name)).FirstOrDefault(c => c != null && Theirs(c))?.Name ?? of.Cols.FirstOrDefault(Theirs)?.Name
                        // (A column all the sources have by one name is the table's without a line.)
                        ?? (theirs.Where(time => time != null).Distinct().ToList() is [{ } one] && of.Cols.All(c => c.Name != one) ? one : null);
                }
                return of.SourceTable is { } from && from != of.Name ? TimeSaid(Book.Tables.FirstOrDefault(t => t.Name == from), deep + 1) : null;
            }
            string? time = pair.PairTime ?? TimeSaid(source);
            if (time == null)
            {
                // (And nothing more of it: with a column that is none in the place of its time, each line of the pair said
                // an unknown name on every row of the source, and each quote of a page after them.)
                Say(pair.At, "SR110", $"a pair holds the times of its rows: say the column of '{pair.SourceTable}' they are in, `time COLUMN` under it (no `format` of it reads one as {{NAME:datetime}}, and no column is typed `: datetime`)");
                pair.IsPair = false;
                pair.Where ??= ExprParser.Parse("false");
                return;
            }
            pair.PairTimeRead = time;
            string by = pair.PairBy.Count > 0 ? " by " + string.Join(", ", pair.PairBy) : "";
            string either = $"({starts.Text}) or ({ends.Text})";
            // (What the pair has the source calculate for it goes by the name the pair is written by: the pair with every
            // row that a `where` is kept of made `jobs_whole_s`, which an explanation and a sheet of Excel said. DESIGN.md §11.457.)
            string writtenAs = pair.KeptAs ?? pair.Name;
            pair.PairLost = $"{writtenAs}_{endName}_alone";
            // `終了.COLUMN`, a column after the name of the end: that column of the row that ends it (how it ended, what
            // it came to, where it is written), empty where none does. The name of an end is its row: its time where a
            // value stands, and the row's columns after a point (as `開始.COLUMN` is of the row that begins it, the pair's
            // own). Read anywhere (Workbook.OfEndRow): those the book writes, wherever, are columns the pair's source
            // calculates for it, as its two times are, and are read from there; one a question asks is looked for. (It was written
            // `end.COLUMN`, under the pair alone: a page that said where a silence ended had a column added for it, and
            // the two ends were said four ways. Soro-Lab r54, r57; DESIGN.md §11.142, §11.289.)
            var ofEnd = new Dictionary<string, string>();
            void OfEnd(string text)
            {
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"(?<![\p{L}\p{Nd}_])" + System.Text.RegularExpressions.Regex.Escape(endName) + @"\s*\.\s*([\p{L}_][\p{L}\p{Nd}_]*)"))
                    if (!Workbook.DateParts.Contains(m.Groups[1].Value)) ofEnd[m.Groups[1].Value] = EndColumn(endName, m.Groups[1].Value);
            }
            // (Wherever the book writes one, a page too: found by the letters, of any table. One written of another pair
            // whose end has the same name, or no column at all, is a column nobody reads here: what fails in it is said by
            // nothing, ColDecl.OfEndRow.)
            foreach (var line in _written) OfEnd(line);
            // (`As`: the name the pair has the column by. In the source it is `ジョブ_開始`: DESIGN.md §11.255.)
            (string Name, string Formula, Statement At, string? As)[] made =
            [
                (Made(writtenAs, startName), $"if({starts.Text}, {time}, empty)", startAt, startName),
                (Made(writtenAs, endName), $"if({starts.Text}, ended(next(if({ends.Text}, {time}, empty) where {either}{by})), empty)", endAt, endName),
                (pair.PairLost, $"({ends.Text}) and not ({starts.Text}) and (prev(if({starts.Text}, 1, 0) where {either}{by}) ?? 0) = 0", endAt, null),
            ];
            var ofEnds = ofEnd.Select(e => (Made(writtenAs, e.Value), $"if({starts.Text}, next(if({ends.Text}, {e.Key}, empty) where {either}{by}), empty)", endAt, (string?)null));
            // (`end 終了 = next`: the row that begins the next later, of its `by`, Workbook.BegunNext; read there.)
            if (pair.PairEndsAtNext)
            {
                string named = Lexer.Literal(pair.Name);
                made[1] = (Made(writtenAs, endName), $"if({starts.Text}, ended({time}, {named}), empty)", endAt, endName);
                ofEnds = ofEnd.Select(e => (Made(writtenAs, e.Value), $"if({starts.Text}, ended({e.Key}, {named}), empty)", endAt, (string?)null));
            }
            // `gap 前 to 後 over …`: a row begins where the next of its `by` is long after it, and that next row ends it.
            // How long is long: a length written, or twenty times the usual time between the rows of that `by` (the
            // median), a minute at least, of a `by` of twenty rows or more: what `TABLE overview` calls a silence.
            if (pair.PairGap is var (_, _, over, _))
            {
                string gap = $"{writtenAs}_{startName}_gap", long_ = $"{writtenAs}_{startName}_over";
                // (What goes along the rows takes each `by` apart; what adds them up, the rows of the `same`.)
                string alike = by.Length > 0 ? " same " + by[" by ".Length..] : "";
                pair.PairLost = null;
                starts = ExprParser.Parse(long_);
                made =
                [
                    (gap, $"next({time}{by}) - {time}", startAt, null),
                    (long_, over != null ? $"{gap} is not empty and {gap} >= ({over})"
                        : $"{gap} is not empty and {gap} >= 20 * median({gap}{alike}) and {gap} >= 1min and count({alike.TrimStart()}) >= {Workbook.FewestRowsOfARhythm}", startAt, null),
                    (Made(writtenAs, startName), $"if({long_}, {time}, empty)", startAt, startName),
                    (Made(writtenAs, endName), $"if({long_}, ended(next({time}{by})), empty)", endAt, endName),
                ];
                ofEnds = ofEnd.Select(e => (Made(writtenAs, e.Value), $"if({long_}, next({e.Key}{by}), empty)", endAt, (string?)null));
            }
            // `run 開始 to 終了 gap …`: a row begins where the first of the rows close in time is, and the last of them ends
            // it, which may be that very row. (A row without a time is in no run, and parts none.)
            if (pair.PairRun is var (_, _, apart, _))
            {
                string first = $"{writtenAs}_{startName}_first", last = $"{writtenAs}_{startName}_last", of = $"({time} gap {apart} where {time} is not empty{by})";
                string run = pair.PairRunOf = $"{writtenAs}_{startName}_run";
                pair.PairLost = null;
                (starts, ends) = (ExprParser.Parse(first), ExprParser.Parse(last));
                (pair.PairStart, pair.PairEnd) = ((startName, starts, startAt), (endName, ends, endAt));
                made =
                [
                    (first, $"runStart{of}", startAt, null),
                    (last, $"runEnd{of}", startAt, null),
                    (run, $"runs{of}", startAt, null),
                    (Made(writtenAs, startName), $"if({first}, {time}, empty)", startAt, startName),
                    (Made(writtenAs, endName), $"if({first}, if({last}, {time}, next({time} where {last}{by})), empty)", endAt, endName),
                ];
                ofEnds = ofEnd.Select(e => (Made(writtenAs, e.Value), $"if({first}, if({last}, {e.Key}, next({e.Key} where {last}{by})), empty)", endAt, (string?)null));
            }
            try
            {
                var ofEndRows = ofEnds.Select(e => e.Item1).ToHashSet();
                foreach (var (name, formula, at, shown) in made.Concat(ofEnds))
                {
                    ColDecl col;
                    // (Kept by the pair it is for, too: a `where` written under a pair makes the same column for another
                    // pair, the one with every row, and the one kept from the book before was for the pair written.)
                    try { col = at.Read($"pair {pair.Name}: {name} = {formula}", () => new ColDecl(name, at) { Formula = ExprParser.Made(formula), OfNoRow = shown == endName, As = shown, For = pair.Name, OfEndRow = ofEndRows.Contains(name) }); }
                    // (Letters of a page that were no column of a row: no column is made of them.)
                    catch (SyntaxException) when (ofEndRows.Contains(name)) { continue; }
                    if (source == null) continue;
                    source.Cols.Add(col);
                    source.ForPivots.Add((col, pair.Name));
                }
                // (Which of the source's rows the pair keeps is asked of the source's rows: what its `where` says of its
                // own columns, `where 終了 is empty`, by the names they have there. Its `sort` too.)
                var there = made.Concat(ofEnds).Where(m => m.Item4 != null).ToDictionary(m => m.Item4!, m => m.Item1);
                pair.Where = pair.Where is { } kept ? ExprParser.Parse($"({starts.Text}) and ({Renamed(kept.Text, there)})") : starts;
                for (int i = 0; i < pair.Sort.Count; i++)
                    if (there.TryGetValue(pair.Sort[i].Name, out var sorted)) pair.Sort[i] = (sorted, pair.Sort[i].Descending);
            }
            catch (SyntaxException ex)
            {
                Say(startAt, ex);
                pair.Where = ExprParser.Parse("false");
            }
            pair.WhereLines.Insert(0, startAt);
            // Shown: what joins the two, their times, and what the pair calculates. The other columns of the row that
            // begins are there to calculate with, and to show (`show *`).
            if (pair.Show.Count == 0)
            {
                // (Not a subset under it, a condition by a name and no column shown: it was named here, and the pair was
                // refused for showing what is not shown.)
                pair.Show.AddRange(pair.PairBy.Append(startName).Append(endName).Concat(pair.Cols.Where(c => !c.Subset && !c.Hidden).Select(c => c.Name)).Distinct());
                pair.ShowAt = startAt;
            }
        }

        void Say(Statement s, string code, string message, int inner = 0) => Said.Add((s, inner, new Diagnostic(code, Severity.Error, message, 0)));

        // What could not be read, by what it is (DESIGN.md §11.223): a formula (SR111), at the place on the line where its
        // reading stopped when that is one place; else the words of the line (SR110). A text says its own (SR112).
        void Say(Statement s, SyntaxException wrong, string? code = null, (int From, int To)? keyword = null)
        {
            var (from, to) = Place(s.Text, wrong, keyword);
            Said.Add((s, wrong.Inner, new Diagnostic(code ?? (wrong.Formula != null ? "SR111" : "SR110"), Severity.Error, wrong.Message, 0) { From = from, To = to }));
        }

        // Where on the line the reading stopped. Of a formula: the place in it, where the formula is written last on the line
        // (a formula ends its line more often than it begins it: `col a = a`); none when it is not written there as it was
        // read (made of the line). Of the words: the piece said wrong (a name), or the keyword no one knows. §11.223.
        static (int From, int To) Place(string text, SyntaxException wrong, (int From, int To)? keyword)
        {
            var lines = text.Split('\n');
            if (wrong.Inner >= lines.Length) return (-1, -1);
            var line = lines[wrong.Inner];
            if (wrong.Formula is { Length: > 0 } formula)
            {
                if (wrong.From < 0) return (-1, -1);
                int at = line.LastIndexOf(formula, StringComparison.Ordinal);
                return at < 0 ? (-1, -1) : (at + wrong.From, at + Math.Min(wrong.To, formula.Length));
            }
            if (wrong.Formula != null) return (-1, -1);
            if (keyword is { } k) return k;
            if (wrong.Written is { Length: > 0 } written && line.LastIndexOf(written, StringComparison.Ordinal) is var there and >= 0)
                return (there, there + written.Length);
            return (-1, -1);
        }

        // The book the statement being read is written in, when it is one this book uses (its whole path); null: this book.
        // DESIGN.md §11.232.
        string? _home;

        // What a book used says at the margin of how the whole book is (`zone`, `folder`, `times`…), by its path: taken
        // where this book says none (Finish).
        readonly Dictionary<string, BookDecl> _defaults = new(Workbook.PathComparer);

        // Where a setting of the margin is put: this book's, or, of a book used, what it says for this one to take.
        BookDecl Settings => _home == null ? Book : _defaults.TryGetValue(_home, out var said) ? said : _defaults[_home] = new BookDecl();

        // The `use` line of this book each book used was read by (the first, of one used by two).
        readonly Dictionary<string, Statement> _usedBy = new(Workbook.PathComparer);
        Statement? _lastUse;

        // Every line of the book as it was written, those of the books it uses among them: where the columns a pair's
        // source calculates for it are looked for (Pair).
        readonly List<string> _written = [];

        public void Read(Statement s, string? home)
        {
            // (Into another book, or back: what the line above takes under it is of the book it is in.)
            if (home != _home) { _current = null; _lastCol = null; }
            _home = home;
            _written.Add(s.Text);
            if (home == null && UseOf(s.Text) != null) _lastUse = s;
            else if (home != null && _lastUse != null) _usedBy.TryAdd(home, _lastUse);
            Read(s);
        }

        void Read(Statement s)
        {
            var book = Book;
            if (IsText(s.Text))
            {
                // At the margin it is the book's (or a page); indented, the block's it is under.
                int fence = IndentOf(s.Text);
                _afterText = fence > 0 ? s : null;
                // (A text of the margin of a book used is its own, of what it is: not this book's; and its pages.)
                if (fence == 0 && _home != null) { _current = null; _lastCol = null; return; }
                try
                {
                    var written = s.Read("text", () => Text(s));
                    if (TextName(s.Text) != null)
                    {
                        var (name, title, sources, evidence) = s.Read("page", () => PageHead(s.Text));
                        var page = new PageDecl(name, s) { Title = title, Sources = sources, Evidence = evidence };
                        page.Texts.Add(written);
                        book.Pages.Add(page);
                        _current = null; _lastCol = null;
                    }
                    else if (fence == 0) { book.Texts.Add(written); _current = null; _lastCol = null; }
                    else if (_current is TableDecl under) under.Texts.Add(written);
                    else if (_current is ViewDecl viewUnder) viewUnder.Texts.Add(written);
                    else if (_current is ChartDecl chartUnder) chartUnder.Texts.Add(written);
                    // (A text of the book is written at the margin, one way: indented under `book` it was the book's too, and a
                    // line put between them, `colors ocean`, made it a text under nothing.)
                    // (Each with its fix: its lines moved to the margin. DESIGN.md §3.44.)
                    else if (_current is BookDecl) Said.Add((s, 0, new Diagnostic("SR112", Severity.Error, "a text of the book is written at the margin, not under `book`: take away the two spaces before its lines", 0) { Fixes = [QuickFixes.ToMargin(s.Text, fence)] }));
                    else if (_current != Unread) Said.Add((s, 0, new Diagnostic("SR112", Severity.Error, "this text is indented, but the line above takes nothing under it: write it at the margin for the book, or under a table, a pivot, a view or a chart", 0) { Fixes = [QuickFixes.ToMargin(s.Text, fence)] }));
                }
                catch (SyntaxException ex)
                {
                    // (A page's name that is none is said of the line's words, as of any block's name.)
                    Say(s, ex, ex.Written != null ? null : "SR112");
                }
                return;
            }

            var after = _afterText;
            _afterText = null;
            var raw = s.Text;
            int indent = 0;
            while (indent < raw.Length && raw[indent] == ' ') indent++;
            if (raw[indent] is '\t' or '　')
            {
                Say(s, "SR101", "indent with two half-width spaces, not a tab or a full-width space");
                return;
            }

            var body = raw[indent..];
            string keyword, rest;
            if (body == "-" || body.StartsWith("- "))
            {
                keyword = "-";
                rest = body.Length > 1 ? body[2..].Trim() : "";
            }
            else
            {
                int space = body.IndexOf(' ');
                keyword = space < 0 ? body : body[..space];
                rest = space < 0 ? "" : body[(space + 1)..].Trim();
            }

            try
            {
                // (`about` is a line of its own: a text named is a page, at the margin.)
                if (keyword == "about")
                {
                    // (The lines under it belong to nothing, as under any line at the margin that cannot be read.)
                    if (indent == 0) { _current = Unread; _lastCol = null; }
                    // (`about "…"`, a text in quotes on the line, as a check's words are written: told of a page first, which
                    // is a tab and was not meant. The text is said where it goes. Soro-Lab r74, r75.)
                    if (rest.StartsWith('"') || !Lexer.IsName(rest))
                        throw new SyntaxException($"`about` opens a text on a line of its own: `about` alone here, and the text on the line under it, indented two spaces further ({(rest.Length > 2 && rest[0] == '"' && rest[^1] == '"' ? rest[1..^1] : rest)}), without quotes");
                    throw new SyntaxException(indent == 0 ? $"`about` opens a text on a line of its own, the text indented under it; a tab of text alone is a page: page {rest}" : "`about` opens a text on a line of its own, the text indented under it; a page is written at the margin, page NAME");
                }
                if (indent == 0)
                {
                    // If this line cannot be read, the lines under it belong to nothing: they are
                    // skipped, so one mistake is one finding and they do not land in the table above.
                    _lastCol = null;
                    _levels.Clear();
                    _plain = int.MaxValue;
                    _current = Unread;
                    _current = Top(s, keyword, rest);
                    if (_current is TableDecl made) made.Home = _home;
                }
                else if (_current == Unread)
                {
                }
                else if (_current is BookDecl ofBook) OfBook(ofBook, keyword, rest);
                else if (_current is TableDecl table)
                {
                    // (A `rows` that cannot be read is one finding, of its line: "pivot 'kinds' needs `rows`" beside it
                    // was said of a pivot that has one. Soro-Lab r131.)
                    try { _lastCol = Child(table, s, keyword, rest, indent); }
                    catch (SyntaxException) when (keyword == "rows" && table.IsPivot) { table.RowsUnread = true; table.Shape.Add(s); throw; }
                    if (Shapes(keyword == "hidden" ? "col" : keyword, _lastCol)) table.Shape.Add(s);
                }
                else if (_current is ViewDecl view)
                {
                    switch (keyword)
                    {
                        case "across":
                            if (view.Across != null) throw new SyntaxException("a view goes across one column: write `across` once, with one name");
                            view.Across = RequireColumn(rest);
                            break;
                        case "show": view.Show.AddRange(Names(rest)); break;
                        case "note": view.Note = OneNote(view.Note, "a view", keyword, rest); break;
                        case "stripes":
                            if (!TableDecl.Shades.Contains(rest.Trim())) throw new SyntaxException($"'{rest.Trim()}' is not a shade of stripes: write one of {string.Join(", ", TableDecl.Shades)}");
                            view.Stripes = rest.Trim();
                            break;
                        default: throw new SyntaxException($"unknown keyword '{keyword}' under view (across, show, stripes, note, about)");
                    }
                }
                else if (_current is ChartDecl chart)
                {
                    switch (keyword)
                    {
                        // (The same lines under every kind of chart: what it is drawn of, along what, split by what.)
                        case "y":
                            // (`y *`: every column of numbers, said. It stands alone: with names beside it, which are drawn twice is not told.)
                            chart.YSaid = true;
                            if (rest.Trim() == "*" && chart.Values.Count == 0) chart.Values.Add("*");
                            else if (chart.Every || rest.Split(',').Any(n => n.Trim() == "*")) throw new SyntaxException("`y *` stands alone: every column of numbers the table shows (but its keys and what goes along the bottom); or the columns by their names, y COLUMN, …");
                            else chart.Values.AddRange(Names(rest));
                            break;
                        case "by":
                            if (chart.By != null) throw new SyntaxException("a chart is split by one column: write `by` once, with one name");
                            chart.By = RequireColumn(rest);
                            break;
                        case "x":
                            if (chart.X != null) throw new SyntaxException("a chart has one column along the bottom: write `x` once, with one name");
                            chart.X = RequireColumn(rest);
                            break;
                        case "kind":
                            if (chart.KindAt != null) throw new SyntaxException("a chart is of one kind: write `kind` once");
                            // (Said, if not rightly: one finding, of the word that is no kind.)
                            chart.KindAt = s;
                            if (!ChartDecl.Kinds.Contains(rest.Trim())) throw new SyntaxException($"'{rest.Trim()}' is not a kind of chart: write one of {string.Join(", ", ChartDecl.Kinds)}");
                            chart.Kind = rest.Trim();
                            break;
                        case "note": chart.Note = OneNote(chart.Note, "a chart", keyword, rest); break;
                        // (Under a scatter: columns drawn as a line through the points. They are drawn, so they are of `y` too.)
                        case "line":
                            if (rest.Trim().Length == 0) throw new SyntaxException("write: line COLUMN, … (the columns a scatter draws as a line through its points; the kind of a chart of lines is `kind line`)");
                            chart.Lines.AddRange(Names(rest));
                            break;
                        // (Under a scatter: the line of a fit through its points. DESIGN.md §11.188.)
                        case "fit":
                            if (rest.Trim().Length == 0) throw new SyntaxException("write: fit NAME (the fit whose line a scatter draws through its points: `fit NAME from TABLE` at the margin, with `y` and `x` under it)");
                            chart.Fits.AddRange(rest.Split(',').Select(n => RequireName(n.Trim())).ToList());
                            break;
                        // (In quotes, as every text a line says beside its word is: `legend`, `times`, a check's label. Written
                        // bare it was read too, the quotes of one way the text of the other. DESIGN.md §11.285.)
                        // (What the chart is called stands after its name on its first line, as a page's does: §11.505.)
                        case "xlabel" or "ylabel":
                        {
                            string said = Said(keyword, rest);
                            if (keyword == "xlabel") chart.XLabel = said; else chart.YLabel = said;
                            break;
                        }
                        // (Where an axis begins: a line through the origin is shown to pass through it. Soro-Lab F0044.)
                        case "xmin" or "ymin":
                        {
                            if (!decimal.TryParse(rest.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var least))
                                throw new SyntaxException($"write: {keyword} NUMBER (where the axis begins, as a number of what it shows without its unit: {keyword} 0)");
                            if (keyword == "xmin") chart.XMin = least; else chart.YMin = least;
                            break;
                        }
                        // (How far each value may be off, drawn as a bar through it. DESIGN.md §11.243.)
                        case "error":
                            if (rest.Trim().Length == 0) throw new SyntaxException("write: error COLUMN, … (how far each value of `y` may be off, a column for each, in the order of `y`)");
                            if (chart.Errors.Count > 0) throw new SyntaxException("write `error` once, a column for each of `y`, in its order");
                            chart.Errors.AddRange(Names(rest));
                            break;
                        // (An axis in powers of ten. DESIGN.md §11.243.)
                        case "xlog" or "ylog":
                            if (rest.Trim().Length > 0) throw new SyntaxException($"`{keyword}` is said alone: the axis is in powers of ten (1, 10, 100 as far apart)");
                            if (keyword == "xlog") chart.XLog = true; else chart.YLog = true;
                            break;
                        // (How wide each bin of a histogram is: a number, and its unit when it has one. DESIGN.md §11.242.)
                        case "bins":
                        {
                            const string how = "write: bins WIDTH (how wide each bin of a `kind hist` is, in what its values are: bins 0.05s, bins 100ms, bins 5)";
                            if (chart.Bins != null) throw new SyntaxException("a histogram has one width of bin: write `bins` once");
                            var m = System.Text.RegularExpressions.Regex.Match(rest.Trim(), @"^(\d+(?:\.\d+)?)(\s*)(\S.*)?$");
                            if (!m.Success || !decimal.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var width) || width <= 0)
                                throw new SyntaxException(how);
                            string unit = m.Groups[3].Success ? m.Groups[3].Value.Trim() : "";
                            if (unit.Length > 0 && !Unit.TryParse(unit, out _)) throw new SyntaxException($"'{unit}' is not a unit: {how}");
                            // (The unit right after the number, as a number is written anywhere: `bins 0.05 s` was read too,
                            // alone of all the places a number stands with its unit. DESIGN.md §11.285.)
                            if (unit.Length > 0 && m.Groups[2].Length > 0) throw new SyntaxException($"a unit stands right after its number, as in a formula: bins {m.Groups[1].Value}{unit}");
                            chart.Bins = width;
                            chart.BinsUnit = unit.Length > 0 && Unit.TryParse(unit, out var said) ? said.ToString() : "";
                            break;
                        }
                        // (What each thing drawn is called: its column's name, `T二乗`, was the legend. Soro-Lab F0044.)
                        case "legend":
                        {
                            var said = SplitOutside(rest, ',').Select(p => p.Trim()).ToList();
                            const string how = "write: legend \"NAME\", \"NAME\" (what each thing drawn is called, in the order of `y`, then `line`, then `fit`)";
                            if (said.Count == 0) throw new SyntaxException(how);
                            chart.Legend.AddRange(said.Select(p => TextOf(p) ?? throw new SyntaxException(how)));
                            break;
                        }
                        case "colors": chart.Colors = ChartLooks.Named("colors", rest); break;
                        case "style": chart.Style = ChartLooks.Named("style", rest); break;
                        // (`line タイムアウト`: a kind and what it draws on one line. Said as two, written out: DESIGN.md §11.110.)
                        default: throw new SyntaxException(ChartDecl.Kinds.Contains(keyword)
                            ? $"the kind and the columns are two lines under a chart: `kind {keyword}`{(rest.Length > 0 ? $", then `y {rest.Trim()}`" : " (and `y COLUMN, …` under it; `y *`: every column of numbers)")}"
                            : $"unknown keyword '{keyword}' under chart (kind, y, x, by, line, fit, error, bins, xlabel, ylabel, xmin, ymin, xlog, ylog, legend, colors, style, note, about)");
                    }
                }
                else if (_current is FitDecl fit)
                {
                    const string one = "a fit is of one `y` against one `x`: write each once (a column, or a formula of the row: `y period * period`)";
                    switch (keyword)
                    {
                        case "y":
                            if (fit.Y != null) throw new SyntaxException(one);
                            fit.Y = s.Read("formula", () => ExprParser.Parse(rest));
                            break;
                        case "x":
                            if (fit.X != null) throw new SyntaxException(one);
                            // (`x 濃度, 温度`: a line through several is another thing, and `.slope` would be of which.)
                            try { fit.X = s.Read("formula", () => ExprParser.Parse(rest)); }
                            catch (SyntaxException e) when (e.Message.Contains("unexpected ','")) { throw new SyntaxException("a fit is a straight line against one `x` (several, `x A, B`, are not fitted): write one column or formula"); }
                            break;
                        case "where":
                        {
                            var condition = s.Read("formula", () => ExprParser.Parse(rest));
                            fit.Where = fit.Where is { } before ? ExprParser.Parse($"({before.Text}) and ({condition.Text})") : condition;
                            break;
                        }
                        case "weight":
                            if (fit.Weight != null) throw new SyntaxException("a fit has one `weight`: how much each row counts (1 / its error squared: weight 1 / (err * err))");
                            fit.Weight = s.Read("formula", () => ExprParser.Parse(rest));
                            break;
                        case "through":
                            if (rest.Trim() != "origin") throw new SyntaxException("write: through origin (the line goes through 0, 0: no intercept is found)");
                            fit.Origin = true;
                            break;
                        case "by": fit.By.AddRange(Names(rest)); break;
                        case "note": fit.Note = OneNote(fit.Note, "a fit", keyword, rest); break;
                        default: throw new SyntaxException($"unknown keyword '{keyword}' under fit ({string.Join(", ", FitWords)})");
                    }
                }
                else if (_current is ScenarioDecl scenario)
                {
                    // (`exclude none`: the book as if no cell were left out, beside it. Soro-Lab F0028.)
                    if (body.Trim() == "exclude none") scenario.KeepExcluded = true;
                    // (`note "…"`: what the scenario is for, as under a table: DESIGN.md §11.497.)
                    else if (keyword == "note") scenario.Note = OneNote(scenario.Note, "a scenario", keyword, rest);
                    else if (keyword == "exclude") throw new SyntaxException("under a scenario, `exclude none`: the book with every cell its tables leave out used again");
                    else if (!Given(s, keyword, body, rest, scenario.Sets, scenario.Rows, "scenario"))
                        throw new SyntaxException($"under a scenario, each thing it gives is a line `given …`: {GivenHow}; and `exclude none`, `note \"…\"`");
                }
                else if (_current is TestDecl test)
                {
                    // A line each: `given …` (as under a scenario) and `expect CONDITION`.
                    if (keyword == "expect")
                    {
                        if (rest.Length == 0) throw new SyntaxException("`expect` says what must hold on its own line, a line for each: expect A = B (any condition, as a `check` says one)");
                        test.Expect.Add(s.Read("expect", () => Expectation.Read(rest, s)));
                    }
                    else if (keyword == "note") test.Note = OneNote(test.Note, "a test", keyword, rest);
                    else if (!Given(s, keyword, body, rest, test.Given, test.Rows, "given"))
                        throw new SyntaxException($"under a test, a line each: `given …` ({GivenHow}) and `expect CONDITION` (what must hold then); and `note \"…\"`");
                }
                else if (_current is SolveDecl solve)
                {
                    {
                        const string subjectHow = "a condition is a line `subject to A <= B` (or `>=`, `=`), a line for each";
                        switch (keyword)
                        {
                            case "vary":
                                // (`NAME : int`: a value that is a whole number.)
                            {
                                var vary = new List<(string Name, bool Whole)>();
                                foreach (var part in rest.Split(','))
                                {
                                    var said = part.Split(':');
                                    if (said.Length > 2 || (said.Length == 2 && said[1].Trim() != "int")) throw new SyntaxException($"after a value that is varied, only `: int` may stand (a whole number): {part.Trim()}");
                                    vary.Add((RequireColumn(said[0].Trim()), said.Length == 2));
                                }
                                foreach (var (varied, whole) in vary)
                                {
                                    solve.Vary.Add(varied);
                                    if (whole) solve.Whole.Add(varied);
                                }
                                break;
                            }
                            case "maximize" or "minimize":
                                if (solve.Sense != null) throw new SyntaxException("one thing is made as large or as small as it can be: write `maximize` or `minimize` once");
                                if (rest.Length == 0) throw new SyntaxException($"write what is to be {(keyword == "maximize" ? "as large" : "as small")} as it can be: {keyword} FORMULA");
                                s.Read("formula", () => ExprParser.Parse(rest));
                                (solve.Sense, solve.Objective, solve.ObjectiveAt) = (keyword, rest, s);
                                break;
                            case "subject":
                                if (rest != "to" && !rest.StartsWith("to ", StringComparison.Ordinal)) throw new SyntaxException($"write `subject to`, and the condition after it: {subjectHow}");
                                if (rest.Length <= 2) throw new SyntaxException($"`subject to` says its condition on its own line: {subjectHow}");
                                solve.Conditions.Add(s.Read("subject", () => SolveCondition.Read(rest[3..].Trim(), s)));
                                break;
                            case "note": solve.Note = OneNote(solve.Note, "a solve", keyword, rest); break;
                            default:
                                throw new SyntaxException($"unknown keyword '{keyword}' under solve (vary, maximize, minimize, subject to, note)");
                        }
                    }
                }
                else
                {
                    throw new SyntaxException("this line is indented, but the line above takes nothing under it");
                }
            }
            catch (SyntaxException ex)
            {
                // (A line under a text, indented as its `about` line is, that cannot be read: written two spaces short, it
                // ended the text, and is said as what it is. DESIGN.md §11.319.)
                if (after != null && indent > 0 && indent == IndentOf(after.Text) && ex.Formula == null)
                    ex = ex.Again(ex.Message + ". If it is a line of the text above, indent it two spaces further than its `about`, as the text's lines are");
                // (A keyword no one knows is said at the keyword: what each block takes is the list in the message.)
                Say(s, ex, keyword:ex.Formula == null && ex.Message.StartsWith($"unknown keyword '{keyword}'", StringComparison.Ordinal) ? (indent, indent + keyword.Length) : null);
                // (A `format` or a `pattern` that cannot be read: its file is not read as fields instead.)
                if (indent > 0 && _current is TableDecl unread && keyword is "format" or "pattern") unread.Unread = true;
                // (The columns, or the rows, the line would have named: what reads them follows from this, and is not said.)
                if (indent > 0 && _current is TableDecl named) foreach (var name in NamedBy(keyword, rest))
                {
                    Book.UnreadColumns.Add((named.Name, name));
                    // (The rows of a subset are read by its name anywhere, as a table's are.)
                    if (keyword is "subset" or "others" or "marked") Book.UnreadColumns.Add(("", name));
                }
            }
        }

        // What a line under a table, a pivot or a pair names, were it read: the column of a `col`, the rows of a `subset`, the
        // columns in the braces of a `find`, a `filename` or a `format`. `find 内容 "Client/{版}?"` could not be read, and with
        // it said that 'logs' has no column '版' to make rows from, that a `where` cannot be told for any of its rows, and the
        // same of each place a page reads it: one thing to put right, said as five. Soro-Lab r118, DESIGN.md §11.416.
        static IEnumerable<string> NamedBy(string keyword, string rest)
        {
            if (keyword is "hidden" or "marked" && System.Text.RegularExpressions.Regex.Match(rest, @"^(col|subset|others)\s+(.*)$") is { Success: true } said)
                (keyword, rest) = (said.Groups[1].Value, said.Groups[2].Value);
            string braces = keyword switch { "find" or "filename" or "format" or "start" => @"(?<!\{)\{\s*([\p{L}_][\p{L}\p{Nd}_]*)", "pattern" => @"\(\?<([\p{L}_][\p{L}\p{Nd}_]*)", _ => "" };
            if (braces.Length > 0) return System.Text.RegularExpressions.Regex.Matches(rest, braces).Select(m => m.Groups[1].Value).Where(n => n != "_");
            if (keyword is not ("col" or "subset" or "others")) return [];
            int k = 0;
            while (k < rest.Length && Lexer.IsNameChar(rest[k])) k++;
            return k > 0 ? [rest[..k]] : [];
        }

        // A line of what a scenario or a test is given, written alike under both: a value (`given NAME = NUMBER`), the rows
        // of a table (`given TABLE show COLUMN, …`), or one of those rows (`- a, b`, under such a line). False: the line
        // is none of them. `of`: whose, for what is read to be kept apart.
        static bool Given(Statement s, string keyword, string body, string rest, List<ValueSet> values, List<RowsSet> rows, string of)
        {
            if (body == "-" || body.StartsWith("- ", StringComparison.Ordinal))
            {
                if (rows.Count == 0) throw new SyntaxException("a row (`- a, b`) stands under the table it is of: write `given TABLE show COLUMN, COLUMN` first");
                rows[^1].Rows.Add(s.Read($"{of} row", () => Row(body.Length > 1 ? body[2..] : "", s)));
                return true;
            }
            if (keyword != "given") return false;
            if (rest.Length == 0) throw new SyntaxException($"`given` says what is given on its own line, a line for each: {GivenHow}");
            if (RowsSet.Read(rest, s) is { } table) rows.Add(table);
            else values.Add(s.Read($"{of} value", () => ValueSet.Read(rest, s)));
            return true;
        }

        // The `book` line of this book: said once.
        Statement? _bookAt;

        // A scenario or a test by a name another of them has: each is asked for by its name (the book as it has it).
        void Once(string name)
        {
            if (Book.Scenarios.Any(x => x.Name == name) || Book.Tests.Any(x => x.Name == name))
                throw new SyntaxException($"'{name}' is the name of a {(Book.Scenarios.Any(x => x.Name == name) ? "scenario" : "test")} already: a scenario and a test are asked for by their names, each its own") { Written = name };
        }

        // A line under `book`: how the whole book is. `book`: this book, or, of a book used, what it says for this one
        // to take where it says none (its note is its own). DESIGN.md §11.490.
        void OfBook(BookDecl book, string keyword, string rest)
        {
            switch (keyword)
            {
                case "note":
                    if (_home == null) book.Note = OneNote(book.Note, "a book", keyword, rest);
                    return;
                // What the charts of the book are drawn in, and how: each chart may say its own under it.
                case "colors":
                    if (book.Colors != null) throw new SyntaxException("`colors` is said once for a book (a chart may say its own under it)");
                    book.Colors = ChartLooks.Named("colors", rest);
                    return;
                case "style":
                    if (book.Style != null) throw new SyntaxException("`style` is said once for a book (a chart may say its own under it)");
                    book.Style = ChartLooks.Named("style", rest);
                    return;
                case "zone":
                    if (book.Zone != null) throw new SyntaxException("`zone` is said once for a book");
                    book.Zone = Zone(rest);
                    book.ZoneLocal = rest.Trim() == "local";
                    return;
                case "times":
                {
                    // `times "MM-dd HH:mm:ss"`: how a time is written where a text quotes one alone (DESIGN.md §11.131).
                    if (book.Times != null) throw new SyntaxException("`times` is said once for a book");
                    var format = TextOf(rest) ?? "";
                    const string how = "write how a time is written where a text quotes one, as text() takes it: times \"MM-dd HH:mm:ss\"";
                    if (format.Trim().Length == 0) throw new SyntaxException(how);
                    try { _ = new DateTime(2027, 1, 31, 13, 5, 9).ToString(format, System.Globalization.CultureInfo.InvariantCulture); }
                    catch (FormatException) { throw new SyntaxException($"'{format}' is no way to write a time: {how}"); }
                    book.Times = format;
                    return;
                }
                case "spans":
                {
                    // `spans "d日h時間m分s秒"`: the words a length of time is said with where a text quotes one (DESIGN.md §11.140).
                    if (book.Spans != null) throw new SyntaxException("`spans` is said once for a book");
                    const string how = "write the words for days, hours, minutes and seconds, each after its letter: spans \"d日h時間m分s秒\" (a length is said by its two largest parts, 5分24秒)";
                    // (The words in quotes of their own, as a format of .NET writes them, `d'日'h'時間'…`: the same.)
                    var said = TextOf(rest) is { } words ? System.Text.RegularExpressions.Regex.Match(words.Replace("'", "").Replace("%", ""), @"^d([^dhms]+)h([^dhms]+)m([^dhms]+)s([^dhms]+)$") : null;
                    if (said is not { Success: true }) throw new SyntaxException(how);
                    book.Spans = [said.Groups[1].Value, said.Groups[2].Value, said.Groups[3].Value, said.Groups[4].Value];
                    return;
                }
                // `holidays 祝日`: the table whose dates are no working days; `weekend Sat, Sun`: the days of the week that are
                // none (Saturday and Sunday when it is not said). One calendar a book, for workday, workdays and isWorkday.
                // No holiday is guessed: without `holidays`, every day but the weekend works. DESIGN.md §11.247.
                case "holidays":
                    if (book.Holidays != null) throw new SyntaxException("`holidays` is said once for a book: one table of the days off (the company's too)");
                    if (!System.Text.RegularExpressions.Regex.IsMatch(rest, @"^[\p{L}_][\p{L}\p{Nd}_]*$")) throw new SyntaxException("write the table of the days off: holidays daysOff (a table with a column of dates)");
                    book.Holidays = rest;
                    return;
                case "weekend":
                    if (book.Weekend != null) throw new SyntaxException("`weekend` is said once for a book");
                    book.Weekend = Weekend(rest);
                    return;
                case "readonly":
                    if (rest.Length > 0) throw new SyntaxException("`readonly` stands alone: under `book` for every table of the book, under a table for that one");
                    book.ReadOnly = true;
                    return;
                case "mask":
                    // `mask secrets`, of the whole book. (A column is one of a table's: it is masked there. DESIGN.md §11.121.)
                    if (rest != "secrets") throw new SyntaxException("under `book` only `mask secrets` is written (what looks like a secret is hidden in the whole book); a column is masked under its table: mask COLUMN");
                    book.MaskSecrets = true;
                    return;
                // (The clock a file's times are written by is of the table that reads it.)
                case "written":
                    throw new SyntaxException("`written` stands under the table whose files are written by that clock; under `book`, the clock every time of the book is told by: zone +09:00 (times that say no zone are of it, where their table says no `written`)");
                default:
                    throw new SyntaxException($"unknown keyword '{keyword}' under book ({string.Join(", ", BookWords)}){(MarginWords.Contains(keyword) ? $"; `{keyword}` is written at the margin" : "")}");
            }
        }

        const string GivenHow = "given NAME = NUMBER (a value of the book as another), or given TABLE show COLUMN, COLUMN with the rows a line each under it, `- a, b` (the table with those rows and no others)";

        object? Top(Statement s, string keyword, string rest)
        {
            // (Of a book used, what is of that book alone: its title, its pages, its scenarios, tests and solves, read
            // with it, not with this one. Its lines are passed over. DESIGN.md §11.232.)
            if (_home != null && keyword is "page" or "scenario" or "test" or "solve") return Unread;
            // (What a book used says of how the whole book is, it says for this one to take where it says none.)
            var book = keyword is "folder" or "places" or "sig" ? Settings : Book;
            // (How the whole book is, is said under `book`: the margin is for what has a name. DESIGN.md §11.490.)
            if (BookWords.Contains(keyword) && keyword != "note")
                throw new SyntaxException($"`{keyword}` is of the whole book, and stands under `book`, two spaces in:\nbook\n  {s.Text.Trim()}");
            switch (keyword)
            {
                case "book":
                    // (`book` alone, what is said of it under it: no title. Of a book used, its title is its own; what it
                    // says under it of how a book is, this one takes where it says none.)
                    if (_home == null)
                    {
                        if (_bookAt != null) throw new SyntaxException("`book` is said once: its title on the line, and under it how the whole book is (`zone`, `times`, `colors`…)");
                        _bookAt = s;
                        book.Title = rest.Trim().Length == 0 ? rest : Said(keyword, rest);
                    }
                    return Settings;

                // `use "共通/uipath.soro"`: the tables, values, checks… of another book, as if written here (read where the
                // line stands: BookParser.Read). DESIGN.md §11.232.
                case "use":
                    if (UseOf(s.Text) == null) throw new SyntaxException("write the book to use in quotes: use \"common/acme.soro\" (its path from this book's folder)");
                    if (_home == null) book.Uses.Add((UseOf(s.Text)!, s));
                    return null;

                case "folder":
                {
                    // (`folder steinberg "C:/…/Steinberg"`: a folder by a name, one of several. §11.166.)
                    if (System.Text.RegularExpressions.Regex.Match(rest, "^([\\p{L}_][\\p{L}\\p{Nd}_]*)\\s+\"([^\"]*)\"$") is { Success: true } byName)
                    {
                        if (byName.Groups[2].Value.Trim().Length == 0) throw new SyntaxException("write the folder the name stands for: folder logs \"C:/logs\"");
                        if (!book.Folders.TryAdd(byName.Groups[1].Value, byName.Groups[2].Value.Trim())) throw new SyntaxException($"the folder '{byName.Groups[1].Value}' is said twice: a name is one folder");
                        return null;
                    }
                    if (book.Folder != null) throw new SyntaxException("`folder` is said once for a book without a name (the folder of the files whose paths are not whole); any other by a name of its own: folder logs \"C:/logs\", and table NAME from logs \"*.log\"");
                    // (In quotes, as the folder of a name is and the book of a `use`: written bare, `folder logs C:/logs`, a
                    // name whose quotes were forgotten, was the one folder "logs C:/logs". DESIGN.md §11.285.)
                    var folder = TextOf(rest)?.Trim() ?? throw new SyntaxException(rest.Trim('"', '`').Trim().Length == 0 ? "write the folder the files are in: folder \"C:/logs\""
                            : $"write the folder in quotes: folder \"{rest.Trim('"')}\" (one of several by a name before it: folder logs \"C:/logs\")");
                    if (folder.Length == 0) throw new SyntaxException("write the folder the files are in: folder \"C:/logs\"");
                    book.Folder = folder;
                    return null;
                }
                case "places" or "sig":
                    Digits(keyword, rest, s, book.Digits);
                    return null;
                case "mark":
                    // A row by a name (`mark 最後の心拍 = 全体["internal/Robot0.log:37245"]`, `mark 起動失敗 = first(全体 where
                    // …)`): a value, a row, as `value` makes it, and that row marked; a finding quotes it by its name,
                    // `{{ 最後の心拍.時刻 }}`, and the preview stars it. DESIGN.md §11.115.
                    // (The rows a condition keeps, by a name, were a mark here, `mark 切断 = robot where …` (§11.259), and a
                    // condition by a name was also a column, `hidden col 切断 = …`: two names of one thing, each read in
                    // places the other was not. They are one line under the table, `subset 切断 where …`. DESIGN.md §11.349.)
                    if (MarkedRows().Match(rest) is { Success: true } kept && kept.Groups[1].Value != "at")
                        throw new SyntaxException($"the rows a condition keeps are named under their table: `subset {kept.Groups[1].Value} where {kept.Groups[3].Value.Trim()}` under '{kept.Groups[2].Value}' (then `count({kept.Groups[1].Value})`, `first({kept.Groups[1].Value})`, `where {kept.Groups[1].Value}`; starred in the preview, `mark where {kept.Groups[1].Value}` there too)");
                    if (NamedMark().Match(rest) is { Success: true } naming && naming.Groups[1].Value != "at")
                    {
                        book.Values.Add(s.Read("value", () => new ValueDecl(RequireName(naming.Groups[1].Value), ExprParser.Parse(naming.Groups[2].Value.Trim()), s) { OfMark = true }));
                        book.Marks.Add(s.Read("mark", () => new MarkDecl(null, [], s) { Row = naming.Groups[1].Value }));
                        return null;
                    }
                    // At the margin: rows of files, named by the file and the line (`mark at "web.log:120", "db.csv:3"`).
                    book.Marks.Add(s.Read("mark", () =>
                    {
                        const string how = "at the margin a mark names rows of files, each place in quotes, mark at \"FILE:LINE\", \"FILE:LINE\", or gives one row a name, mark NAME = TABLE[\"FILE:LINE\"] (a mark by a condition stands under its table: mark where CONDITION)";
                        // (`mark 失敗 at Robot.log:120`, the name before `at`: that form is not taken, as the name of a row needs
                        // the table whose columns it reads. It is said how the name is written. DESIGN.md §11.115.)
                        if (MarkNamedAt().Match(rest) is { Success: true } namedAt && namedAt.Groups[1].Value != "at")
                            throw new SyntaxException($"a mark is given a name with the table its row is of: mark {namedAt.Groups[1].Value} = TABLE[{Lexer.Literal(namedAt.Groups[2].Value.Trim().Trim('"', '`'))}] (TABLE: the table that reads the file, whose columns {namedAt.Groups[1].Value}.COLUMN reads)");
                        // (`mark 7D67始動失敗 = first(…)`: a name that starts with a digit was told how a mark is written,
                        // which it was. The name is what is wrong, and is said as `value` says it. DESIGN.md §11.166.)
                        if (System.Text.RegularExpressions.Regex.Match(rest, @"^(\p{Nd}[\p{L}\p{Nd}_]*)\s*=(?!=)") is { Success: true } digits) RequireName(digits.Groups[1].Value);
                        if (rest != "at" && !rest.StartsWith("at ", StringComparison.Ordinal)) throw new SyntaxException(how);
                        // (A place is in quotes, as `from` writes a file and an expression a place, `all["Robot.log:120"]`:
                        // `mark at "OneDrive - UiPath/Robot.log:120"`, the quotes not part of it. DESIGN.md §11.112, §11.441.)
                        var named = SplitOutside(rest[2..], ',').Select(n => n.Trim()).Where(n => n.Length > 0)
                            .Select(n => TextOf(n)?.Trim() ?? throw new SyntaxException(how)).ToList();
                        if (named.Count == 0 || named.Any(one => !LineOfFile().IsMatch(one))) throw new SyntaxException(how);
                        return new MarkDecl(null, named, s);
                    }));
                    return null;

                case "value":
                    book.Values.Add(s.Read("value", () =>
                    {
                        int eq = rest.IndexOf('=');
                        if (eq < 0) throw new SyntaxException("write: value NAME = EXPRESSION");
                        // (`value 予算 : 円 = 450万円`, as the languages that type a name write it: said with where the type
                        // stands. It was "'予算 : 円' is not a name", with how a file's column is named. DESIGN.md §11.504.)
                        string left = rest[..eq].Trim();
                        if (left.IndexOf(':') is > 0 and var typed && Lexer.IsName(left[..typed].Trim()) && left[(typed + 1)..].Trim().Length > 0)
                            throw new SyntaxException($"a value's type stands after its formula, as a calculated column's: value {left[..typed].Trim()} = {rest[(eq + 1)..].Trim()} : {left[(typed + 1)..].Trim()}");
                        var name = RequireName(left);
                        // (`value g = … : m/s²`: its type after its formula, as a calculated column's.)
                        string said = rest[(eq + 1)..];
                        int colon = TypeColon(said);
                        if (colon >= 0 && said[(colon + 1)..].Trim().Length == 0) throw new SyntaxException($"after `:`, what the value must be: value {name} = … : 円 (a type, or a unit)");
                        string formula = (colon < 0 ? said : said[..colon]).Trim();
                        // (`value wedMorning = cmEpisodes where began.weekday = "Wed"`: some rows of a table by a name, written
                        // as a value is. It was "unexpected 'where'", and the subset was a guess. Soro-Lab r132, DESIGN.md §11.517.)
                        if (System.Text.RegularExpressions.Regex.Match(formula, @"^(\S+)\s+where\s+(\S.*)$") is { Success: true } rows && Lexer.IsName(rows.Groups[1].Value))
                            throw new SyntaxException($"a value is one value, and `{rows.Groups[1].Value} where …` is rows: the rows of '{rows.Groups[1].Value}' a condition keeps have a name as a subset, a line under '{rows.Groups[1].Value}' (a table's, a pair's, a pivot's), `subset {name} where {rows.Groups[2].Value}`; then count({name}), first({name}), `{name} show …`. How many they are, as a value: value {name} = count({rows.Groups[1].Value} where {rows.Groups[2].Value})");
                        return new ValueDecl(name, ExprParser.Parse(formula), s) { TypeText = colon < 0 ? null : said[(colon + 1)..].Trim() };
                    }));
                    return null;

                // `unit 円`, `unit 人月 = 20人日`: a unit of the book's own, said before it is written (DESIGN.md §11.489).
                // Of a book used too: the units its columns are of are this book's, as its tables are.
                case "unit":
                {
                    var unit = s.Read("unit", () => UnitOf(rest, s));
                    if (!Book.Units.TryGetValue(unit.Name, out var said)) Book.Units[unit.Name] = unit;
                    // (Said again as the same thing, in this book or in one it uses: the one unit, and nothing of the
                    // first is lost by it, as of a `note` said twice it is. One rule wherever it is said. DESIGN.md §11.508.)
                    else if (said.Times != unit.Times || !Equals(said.Of, unit.Of))
                        throw new SyntaxException($"the unit '{unit.Name}' is said twice, as two things (`{said.At.Text.Trim()}`): a unit is one thing in a book, and in the books it uses");
                    return null;
                }

                case "table":
                {
                    var head = s.Read("table", () => { LineOnHead("table", rest); return Head(rest, s); });
                    var table = new TableDecl(head.Name, s) { SourceFile = head.SourceFile, SourceTable = head.SourceTable, MayBeAbsent = head.MayBeAbsent };
                    table.Except.AddRange(head.Except);
                    if (head.LinesOf != null) (table.LinesOf, table.Lines) = (head.LinesOf, head.Lines);
                    table.Parts.AddRange(head.Parts);
                    table.Shape.Add(s);
                    book.Tables.Add(table);
                    return table;
                }

                case "pivot":
                {
                    var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    LineOnHead("pivot", rest);
                    if (parts.Length != 3 || parts[1] != "from") throw new SyntaxException("write: pivot NAME from TABLE");
                    var pivot = new TableDecl(RequireName(parts[0]), s) { IsPivot = true, SourceTable = RequireName(parts[2]) };
                    pivot.Shape.Add(s);
                    book.Tables.Add(pivot);
                    return pivot;
                }

                case "check":
                    book.Checks.Add(s.Read("check", () => Check(rest, s, false)));
                    return null;
                case "warn":
                    book.Checks.Add(s.Read("warn", () => Check(rest, s, true)));
                    return null;

                // pair NAME from TABLE: what the rows of a log begin and end, a row each (DESIGN.md §11.135).
                case "pair":
                {
                    var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    LineOnHead("pair", rest);
                    if (parts.Length != 3 || parts[1] != "from") throw new SyntaxException("write: pair NAME from TABLE, and under it `start NAME = CONDITION` (a row that begins), `end NAME = CONDITION` (a row that ends), `by COLUMN` (what joins the two)");
                    var pair = new TableDecl(RequireName(parts[0]), s) { IsPair = true, SourceTable = RequireName(parts[2]) };
                    pair.Shape.Add(s);
                    book.Tables.Add(pair);
                    return pair;
                }

                // compare NAME from TABLE with TABLE on COLUMN: the rows of two tables held against each other (DESIGN.md §11.248).
                case "compare":
                {
                    var compare = s.Read("compare", () => CompareHead(rest, s));
                    var table = new TableDecl(compare.Name, s) { IsCompare = true, SourceTable = compare.From };
                    table.Joins.Add(compare.With);
                    table.Shape.Add(s);
                    book.Tables.Add(table);
                    return table;
                }

                case "scenario":
                {
                    // scenario NAME, scenario NAME "LABEL": the book with other values, see ScenarioDecl.
                    var (name, label, after) = s.Read("scenario", () => Named(rest, "scenario", "LABEL", "what its column is headed", "`given` under it"));
                    if (after.Length > 0) throw new SyntaxException($"after a scenario's name stands its label in quotes, and nothing more: scenario {name} {Lexer.Literal(label == null ? after : label + " " + after)}");
                    Once(name);
                    var scenario = new ScenarioDecl(name, s) { Label = label };
                    book.Scenarios.Add(scenario);
                    return scenario;
                }

                case "test":
                {
                    // test NAME, test NAME "WORDS": what the book must come to with given values, see TestDecl. (By its
                    // name it is asked for, the book as the test has it; its words say what it tests. It was words alone,
                    // and asked for by them: put right, the words were another test. DESIGN.md §11.491.)
                    var (name, words, after) = s.Read("test", () => Named(rest, "test", "WORDS", "what it tests", "`given` and `expect` under it"));
                    if (after.Length > 0) throw new SyntaxException($"a test has a name, and what it tests in quotes after it: test {(words == null ? "NAME" : name)} {Lexer.Literal(words == null ? rest.Trim() : words + " " + after)}");
                    Once(name);
                    var test = new TestDecl(name, s) { Title = words };
                    book.Tests.Add(test);
                    return test;
                }

                case "solve":
                {
                    // solve NAME: values to find, see SolveDecl.
                    var solve = new SolveDecl(RequireName(rest), s);
                    book.Solves.Add(solve);
                    return solve;
                }

                case "page":
                    throw new SyntaxException("a page has a name: page NAME, and under it, indented, the page in Markdown");

                case "view":
                {
                    var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length != 3 || parts[1] != "from") throw new SyntaxException("write: view NAME from TABLE, and under it `across COLUMN` and `show COLUMN, …`");
                    var view = new ViewDecl(RequireName(parts[0]), RequireName(parts[2]), s);
                    book.Views.Add(view);
                    return view;
                }

                // fit NAME from TABLE, and under it `y` and `x`: the straight line nearest the rows (DESIGN.md §11.188).
                case "fit":
                {
                    var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length != 3 || parts[1] != "from") throw new SyntaxException("write: fit NAME from TABLE, and under it `y COLUMN` and `x COLUMN` (the straight line nearest the rows: NAME.slope, NAME.intercept, NAME.r, NAME.at(x), NAME.xAt(y))");
                    var fit = new FitDecl(RequireName(parts[0]), RequireName(parts[2]), s);
                    book.Fits.Add(fit);
                    return fit;
                }

                // chart NAME from TABLE, and under it `kind bar`, `y`, `x`, `by`: what a chart is is said under it, as what
                // a pivot or a view is (DESIGN.md §11.96). What it is called where it is shown stands after its name, in
                // quotes, as a page's, a test's and a scenario's does: chart NAME "TITLE" from TABLE. (It was a line under
                // it, `title "…"`: the one thing called by a name and shown by words that said the words elsewhere.
                // DESIGN.md §11.505.)
                case "chart":
                {
                    var (name, title, after) = Named(rest, "chart", "TITLE", "what it is called where it is shown", "after it `from TABLE`");
                    var parts = after.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length != 2 || parts[0] != "from") throw new SyntaxException("write: chart NAME from TABLE (chart NAME \"TITLE\" from TABLE: what it is called where it is shown), and under it `kind bar` (or line, pie…) and `y COLUMN, …` (the numbers it draws)");
                    var chart = new ChartDecl(name, RequireName(parts[1]), s) { Title = title };
                    book.Charts.Add(chart);
                    return chart;
                }

                default:
                    // (A line of a table, written at the margin: `subset started from all where …`, as a table made of
                    // another is written. It was "unknown keyword", with the words of the margin; where it goes is said.
                    // Soro-Lab r131.)
                    if (UnderWhat(keyword) is { } under)
                    {
                        var of = keyword == "subset" || keyword == "marked" ? System.Text.RegularExpressions.Regex.Match(rest, @"^(?:subset\s+)?(\S+)\s+from\s+(\S+)\s+(where\b.*)$") : System.Text.RegularExpressions.Match.Empty;
                        throw new SyntaxException($"`{keyword}` is a line of {under}, and stands under it, two spaces in, not at the left edge"
                            + (of.Success ? $": under '{of.Groups[2].Value}',\n  {(keyword == "marked" ? "marked subset" : "subset")} {of.Groups[1].Value} {of.Groups[3].Value}" : ""));
                    }
                    throw new SyntaxException(Closing(keyword) is { Length: > 0 } closing ? $"'{keyword}' begins no line{closing}"
                        : $"unknown keyword '{keyword}' (at the left edge: {string.Join(", ", MarginWords)})");
            }
        }

        ColDecl? Child(TableDecl table, Statement s, string keyword, string rest, int indent)
        {
            // `hidden col NAME …`: a column as `col` makes it, not shown (DESIGN.md §11.335).
            bool hidden = keyword == "hidden";
            if (hidden)
            {
                if (System.Text.RegularExpressions.Regex.Match(rest, @"^col\s+(\S.*)$") is not { Success: true } said)
                    throw new SyntaxException("`hidden` goes before `col`: `hidden col NAME = FORMULA`, a column the table reads and does not show");
                (keyword, rest) = ("col", said.Groups[1].Value);
            }
            // `subset 失敗 where 状態 = "FAILURE"`: the rows of the table a condition keeps, by a name. One line makes the two
            // things the name is read as: a column of the table not shown, whether the row is one of them (`where 失敗`,
            // `not 失敗`, `count(where 失敗)` in a pivot of it, `mark where 失敗`), and a table of those rows (`count(失敗)`,
            // `first(失敗).時刻`, `失敗 show …`, `{{ 失敗 }}`), made from this one with that column as its `where`. A
            // condition was named as a column, `hidden col 失敗 = 状態 = "FAILURE"` (two `=` and a word of how it is shown,
            // where what is meant is a name for some rows), and its rows as a mark at the margin, `mark 失敗行 = T where …`,
            // each read where the other was not: asked for 19 times. Soro-Lab r60–r91, DESIGN.md §11.349.
            // (`marked subset 拒否 where …`: starred too, as `mark where 拒否` stars them. One line said the condition and another
            // the star, of six readings; as `hidden` before `col`, it is a word of how the thing is shown. DESIGN.md §11.407.)
            bool marked = keyword == "marked";
            if (marked)
            {
                if (System.Text.RegularExpressions.Regex.Match(rest, @"^(subset|others)(?:\s+(\S.*))?$") is not { Success: true } said)
                    throw new SyntaxException("`marked` goes before `subset` (or `others`): `marked subset NAME where CONDITION`, the rows the condition keeps, by a name, starred in the preview and quoted by a finding as those of a `mark`");
                (keyword, rest) = (said.Groups[1].Value, said.Groups[2].Value);
                if (table.IsPivot) throw new SyntaxException("a pivot's rows stand for many: a subset of them has no star (`marked` goes under the table it is made from)");
            }
            if (keyword is not ("subset" or "others"))
            {
                // (What stands further in than a subset is of its rows, and only more of them by a name is said there.)
                // (Under the subset: no other line of the table, as far in as it or less, stands between them. `col time`
                // after the subsets, and `of execution = timeStamp` under it, is under the column: it was read as under
                // the last subset, however many lines above, and the table lost the column. Soro-Lab r141, DESIGN.md §11.528.)
                if (keyword is not ("note" or "about"))
                {
                    if (_levels.LastOrDefault(l => l.Last != null && l.Indent < indent) is { } under && _plain > under.Indent)
                    {
                        // (A column meant of the subset's rows alone: written so three times, and the third went to a pair
                        // for it, since the words said where the line goes and not that the column is then read of those
                        // rows by the subset's name. The grammar stays: one depth for `col`. Soro-Lab r137, r147, r152,
                        // DESIGN.md §11.534, §11.538.)
                        string read = keyword == "col" && System.Text.RegularExpressions.Regex.Match(rest, @"^[\p{L}_][\p{L}\p{Nd}_]*") is { Success: true } name
                            ? $": a column of every row, read of these rows alone by the subset's name (`{under.Last}.{name.Value}`, `count({under.Last} where {name.Value} …)`)" : "";
                        throw new SyntaxException($"further in than the subset '{under.Last}' stand the subsets of its rows (`subset NAME where …`, `others NAME`): `{keyword}` is of the table, as far in as '{under.Last}'{read}");
                    }
                    _plain = Math.Min(_plain, indent);
                }
            }
            else _plain = int.MaxValue;
            // Further in than a subset, of its rows: `subset 拒否 where コード = 0x80070005` under `subset 警告以上 where …` keeps
            // those of 警告以上. `others 残り`, after some beside one another: the rows of what they are under that none of them
            // keeps. "Each error is of one of these kinds" was written `subset 残り where 警告以上 and not (拒否 or 更新なし or …)`,
            // each kind with `警告以上 and` before it, and a kind added to the kinds and not to the list (SR315 was for one of
            // these). Soro-Lab r84 to r111, DESIGN.md §11.407.
            if (keyword is "subset" or "others")
            {
                while (_levels.Count > 0 && _levels[^1].Indent > indent) _levels.RemoveAt(_levels.Count - 1);
                if (_levels.Count == 0 || _levels[^1].Indent < indent)
                    _levels.Add(new SubsetLevel(indent, _levels.Count == 0 ? null : _levels[^1].Last));
                var level = _levels[^1];
                string within = level.Of is { } outer ? $"'{outer}'" : $"'{table.Name}'";
                if (level.Others is { } closed) throw new SyntaxException($"`others {closed}` is what the subsets above it leave of {within}, and stands after the last of them: `{keyword}` goes above it");
                if (keyword == "others")
                {
                    var left = RequireName(rest.Trim());
                    if (level.Named.Count == 0) throw new SyntaxException($"`others {left}` is the rows of {within} that none of the subsets beside it keeps, and stands after them, as far in: no `subset NAME where …` is there");
                    level.Others = level.Last = left;
                    return Subset(left, $"not ({string.Join(" or ", level.Named)})", level.Of, [.. level.Named]);
                }
                const string how = "write: subset NAME where CONDITION (the rows of the table the condition keeps, by a name: count(NAME), first(NAME), and `where NAME` of the table's rows)";
                if (System.Text.RegularExpressions.Regex.Match(rest, @"^(\S+)\s+where\s+(\S.*)$") is not { Success: true } said)
                    throw new SyntaxException(rest.Contains('=') && System.Text.RegularExpressions.Regex.Match(rest, @"^(\S+?)\s*=\s*(\S.*)$") is { Success: true } assigned
                        ? $"a subset says the condition its rows keep after `where`: subset {assigned.Groups[1].Value} where {assigned.Groups[2].Value.Trim()}"
                        : how);
                var name = RequireName(said.Groups[1].Value);
                level.Last = name;
                level.Named.Add(name);
                return Subset(name, said.Groups[2].Value.Trim(), level.Of);
            }
            ColDecl Subset(string name, string condition, string? of, string[]? kinds = null)
            {
                // (Read again where what it stands under, or the names an `others` leaves out, are named otherwise: its own
                // line is as it was, and it read the name there had been. Random edits, number 1498; DESIGN.md §11.408.)
                var col = s.Read(keyword == "others" || of != null ? $"subset {of}\u0001{condition}" : "subset", () =>
                {
                    var own = ExprParser.Parse(condition);
                    return new ColDecl(name, s) { Formula = of == null ? own : ExprParser.Parse(condition.StartsWith("not (", StringComparison.Ordinal) && keyword == "others" ? $"{of} and {condition}" : $"{of} and ({condition})") };
                });
                var placed = Sourced(table, col);
                (col.Hidden, placed.Hidden, col.Subset, placed.Subset) = (true, true, true, true);
                (col.Kinds, placed.Kinds) = (kinds, kinds);
                table.Cols.Add(placed);
                table.Hide.Add(name);
                var rows = new TableDecl(name, s) { SourceTable = table.Name, Subset = true };
                Narrow(rows, name, s);
                rows.Shape.Add(s);
                Book.Tables.Add(rows);
                if (marked) table.Marks.Add(new MarkDecl(ExprParser.Parse(name), [], s));
                return col;
            }
            string pivotWords = string.Join(", ", PivotWords);
            string tableWords = string.Join(", ", TableWords) + ", or a row starting with '- '";
            // The words of the block the line is in, said with a word that belongs under another. (Under a pair or a compare,
            // those of a table were said: words the line could not take there either.)
            string Here() => table.IsPivot ? "pivot: " + pivotWords : table.IsPair ? "pair: " + string.Join(", ", PairWords)
                : table.IsCompare ? "compare: " + string.Join(", ", CompareWords) : "table: " + tableWords;
            if (table.IsPivot && keyword is "key" or "-")
                throw new SyntaxException($"a pivot takes its rows and its key from `rows` (under pivot: {pivotWords})");
            if (!table.IsPivot && keyword is "rows" or "across" or "cell")
                throw new SyntaxException($"'{keyword}' belongs under pivot{(keyword == "across" ? " or view" : "")} (under {Here()})");
            // Further in, under a column of a table of several sources: what it is in one of them, by its name (`web = ts`),
            // or in several, with commas between (`robot, oidc = 本文 ?? 内容`: one formula, DESIGN.md §11.104).
            // The line begins with its word, `of`, as a pivot's column says which source it is of at its end (`… of robot`).
            // (It began with the source's name, `web = ts`: the one line of a book, but a row, that no word began, told
            // from the lines about it by how far in it stood and by its first word being a source's; and of a source
            // named as a word of a table is, `note = 日時` was that source's formula or the column's note. DESIGN.md §11.287.)
            if (keyword == "of" && table.Parts.Count > 1 && !table.IsPivot)
            {
                const string how = "what a column is in one source of the table stands under its `col`: `of SOURCE = FORMULA` (several sources of one formula: `of A, B = FORMULA`)";
                if (OfSources().Match(rest) is not { Success: true } said) throw new SyntaxException(how);
                if (_lastCol is not { } over) throw new SyntaxException($"no `col` stands over this line: {how}");
                var names = said.Groups[1].Value.Split(',').Select(n => n.Trim()).ToList();
                if (names.FirstOrDefault(n => !table.Parts.Any(p => p.Alias == n)) is { } unknown)
                    throw new SyntaxException($"'{unknown}' is no source of '{table.Name}' (sources: {string.Join(", ", table.Parts.Select(p => p.Alias))})");
                if (_bySourceAt != over.At) { _bySourceAt = over.At; _bySource.Clear(); }
                var formula = s.Read("formula", () => ExprParser.Parse(said.Groups[2].Value.Trim()));
                if (names.FirstOrDefault(n => _bySource.Any(b => b.Source == n)) is { } again || (again = names.GroupBy(n => n).FirstOrDefault(g => g.Count() > 1)?.Key) != null)
                    throw new SyntaxException($"what '{over.Name}' is in '{again}' is said once");
                foreach (var n in names) _bySource.Add((n, formula, s));
                table.Cols[table.Cols.FindLastIndex(c => c.At == over.At)] = BySource(table, over);
                return over;
            }
            // (What the other sources are, as other languages say it, `else =` or `default =`: it is the formula on the
            // column's own line. DESIGN.md §11.102.)
            if (indent >= 4 && _lastCol is { } above && table.Parts.Count > 1 && keyword is "else" or "default" or "otherwise" or "_" && IsAssigned(rest))
                throw new SyntaxException($"what '{above.Name}' is in the sources not named under it is the formula on its own line: col {above.Name} = {rest[1..].Trim()}, then a line for each source it differs in (of {table.Parts[0].Alias} = …)");

            if (table.IsCompare)
            {
                switch (keyword)
                {
                    case "except":
                        if (rest.Trim().Length == 0) throw new SyntaxException("write: except COLUMN, … (columns both tables have by one name that are not held against each other: a note, the time a row was written)");
                        table.CompareExcept.AddRange(Names(rest).Select(name => (name, s)));
                        return null;
                    case "same":
                        table.CompareSame.Add(s.Read("same " + table.Joins[0].Alias, () => Same(table, rest, s)));
                        return null;
                }
                if (!CompareWords.Contains(keyword))
                    throw new SyntaxException($"'{keyword}' does not stand under compare ({string.Join(", ", CompareWords)}). `except COLUMN, …`: columns not held against each other; `same COLUMN = COLUMN_OF_THE_OTHER within 1円`: two of different names, or how far apart two may be");
            }
            else if (keyword is "except" or "same")
                throw new SyntaxException($"'{keyword}' belongs under compare: `compare NAME from TABLE with TABLE on COLUMN` holds the rows of two tables against each other (under {Here()})");

            if (table.IsPair)
            {
                const string how = "under pair: `start began = CONDITION` (a row of the source that begins; the column holds its time), `end ended = CONDITION` (a row that ends) or `end ended = next` (none does: each lasts until the next begins, which is its end); in their place `run began to ended gap 10min` (rows close in time, from the first to the last) or `gap since to until over usual` (the silences); `by COLUMN` (what the two have alike, a job's id), `time COLUMN` (the column of times, where the source's `format` does not say it)";
                (string, Formula, Statement) Edge(string word)
                {
                    int eq = rest.IndexOf('=');
                    if (eq <= 0 || !Lexer.IsName(rest[..eq].Trim())) throw new SyntaxException($"write: {word} NAME = CONDITION (the rows of '{table.SourceTable}' that {(word == "start" ? "begin" : "end")}; NAME is the column of their times). {how}");
                    var name = RequireColumn(rest[..eq].Trim());
                    return (name, s.Read("formula", () => ExprParser.Parse(rest[(eq + 1)..].Trim())), s);
                }
                switch (keyword)
                {
                    case "by":
                        table.PairBy.AddRange(Names(rest));
                        return null;
                    // `run 開始 to 終了 gap 10min`: the runs of the rows, a row each (DESIGN.md §11.408).
                    case "run":
                    {
                        const string write = "write: run NAME to NAME gap 10min (a row for each run of the rows of its `by`, a run ending where so long passes without one: the two columns are its first row and its last, as `start` and `end` name them; `gap usual`: where it is long against how often they are written, as runs(time gap usual) has it)";
                        if (table.PairRun != null) throw new SyntaxException("`run` is said once for a pair");
                        if (table.PairStart != null || table.PairEnd != null) throw new SyntaxException("a pair says `start` and `end` (rows that begin and end something), `run` (rows close in time, from the first to the last) or `gap` (the silences between them): one of the three");
                        if (System.Text.RegularExpressions.Regex.Match(rest, @"^(\S+)\s+to\s+(\S+)\s+gap\s+(\S.*)$") is not { Success: true } said) throw new SyntaxException(write);
                        var (from, to, longer) = (RequireColumn(said.Groups[1].Value), RequireColumn(said.Groups[2].Value), said.Groups[3].Value.Trim());
                        if (longer != "usual") s.Read("formula", () => ExprParser.Parse(longer));
                        table.PairRun = (from, to, longer, s);
                        // (What begins and ends one is filled in by Pair, by the columns it makes of the source.)
                        table.PairStart = (from, ExprParser.Parse("true"), s);
                        table.PairEnd = (to, ExprParser.Parse("true"), s);
                        return null;
                    }
                    case "start" or "end" when table.PairRun != null:
                        throw new SyntaxException($"a pair of a `run` has no `{keyword}`: a run is from the first of the rows close in time to the last, and its two columns are named on that line");
                    case "start" or "end" when table.PairGap != null:
                        throw new SyntaxException($"a pair of a `gap` has no `{keyword}`: the gap is from each row to the next of its `by`, and its two columns are named on that line");
                    case "start":
                        if (table.PairStart != null) throw new SyntaxException("a pair has one `start`: rows that begin in several ways are one condition, with `or`");
                        table.PairStart = Edge("start");
                        return null;
                    case "end":
                        if (table.PairEnd != null) throw new SyntaxException("a pair has one `end`: rows that end in several ways are one condition, with `or`");
                        // `end 終了 = next`: no row ends one, and each lasts until the next of its `by` begins, that row
                        // not in it. The runs of a writer that says when it starts, a line of its version, a row each.
                        // ("Each time Studio starts" was held to runs cut by silence, 29 of them where the log wrote
                        // its start 14 times. Soro-Lab r58, DESIGN.md §11.290.) Its end is named as any end is, and is
                        // the row that begins the next (the time; `終了.at`), as a silence's `後` is the row after it:
                        // written `end next`, its end had no name, and how long a run lasted was `next(開始) - 開始`
                        // by hand, or the pair was written again with an end of its own. Soro-Lab r81, DESIGN.md §11.334.
                        if (System.Text.RegularExpressions.Regex.Match(rest, @"^\s*(\S+?)\s*=\s*next\s*$") is { Success: true } atNext && Lexer.IsName(atNext.Groups[1].Value))
                        {
                            // (Its condition is filled in by Pair: what begins one, the next of which ends it.)
                            table.PairEnd = (RequireColumn(atNext.Groups[1].Value), ExprParser.Parse("false"), s);
                            table.PairEndsAtNext = true;
                        }
                        else table.PairEnd = Edge("end");
                        return null;
                    // `gap 前 to 後 over usual`: the silences of a writer, a row each (DESIGN.md §11.169).
                    case "gap":
                    {
                        const string write = "write: gap NAME to NAME over usual (a row for each row after which its `by` wrote nothing for long: the two columns hold its time and the time of the next row; `usual`: twenty times the usual time between its rows and a minute at least, as `TABLE overview` counts a silence), or `over 10min`";
                        if (table.PairGap != null) throw new SyntaxException("`gap` is said once for a pair");
                        if (table.PairStart != null || table.PairEnd != null) throw new SyntaxException("a pair says `start` and `end` (rows that begin and end something), or `gap` (each row and the next of its `by`), not both");
                        if (table.PairRun != null) throw new SyntaxException("a pair says `run` or `gap`, not both: the silences between the runs are a pair of their own");
                        if (System.Text.RegularExpressions.Regex.Match(rest, @"^(\S+)\s+to\s+(\S+)\s+over\s+(\S.*)$") is not { Success: true } said) throw new SyntaxException(write);
                        var (from, to, longer) = (RequireColumn(said.Groups[1].Value), RequireColumn(said.Groups[2].Value), said.Groups[3].Value.Trim());
                        if (longer != "usual") s.Read("formula", () => ExprParser.Parse(longer));
                        table.PairGap = (from, to, longer == "usual" ? null : longer, s);
                        // (As a pair of rows that begin and end: every row long before the next begins, and the next ends it.)
                        table.PairStart = (from, ExprParser.Parse("true"), s);
                        table.PairEnd = (to, ExprParser.Parse("true"), s);
                        return null;
                    }
                    case "time":
                        if (table.PairTime != null) throw new SyntaxException("`time` is said once for a pair");
                        table.PairTime = RequireColumn(rest);
                        return null;
                }
                if (!PairWords.Contains(keyword)) throw new SyntaxException($"'{keyword}' does not stand under pair ({string.Join(", ", PairWords)}). {how}");
            }
            else if (keyword == "time" && !table.IsPivot)
            {
                // `time COLUMN` under a table: the column its rows are in time by (`around`, `after`, `.time` of a row).
                if (table.PairTime != null) throw new SyntaxException("`time` is said once for a table");
                table.PairTime = RequireColumn(rest);
                return null;
            }
            // (`start "…"`, `end "…"` under a table that reads a file: the lines a section starts and ends with, below.)
            else if (keyword is "start" or "end" or "run" or "gap" or "time" or "by" && !(keyword is "start" or "end" && table.SourceFile != null && !table.IsPivot))
                throw new SyntaxException($"'{keyword}' belongs under pair: `pair NAME from TABLE` is a row for each row that begins something, with the time of the row that ends it (under {Here()})");

            switch (keyword)
            {
                case "rows":
                    // A name, or a name with a formula (`rows 日 = 時刻.date`, as a question groups `by`): that is a column
                    // calculated in the source, put there when the whole book has been read (see Finish).
                {
                    // (The whole line is read before the pivot takes any of it: a line that cannot be read is no part of
                    // the book, not its names up to the one that is wrong. DESIGN.md §11.222.)
                    var rows = new List<(string Name, ColDecl? Made, string? Every)>();
                    foreach (var written in SplitOutside(rest, ',').Select(p => p.Trim()))
                    {
                        // (`every day` after it: no day left out, DESIGN.md §11.109.)
                        var every = EveryStep().Match(written);
                        var one = every.Success ? written[..every.Index].TrimEnd() : written;
                        // (A name, then `=`: an `=` inside the formula is none, `rows runs(時刻 gap 5min where 発信 = "Svc")`,
                        // which was read as a name `runs(時刻 …` and refused. DESIGN.md §11.359.)
                        if (System.Text.RegularExpressions.Regex.IsMatch(one, @"^[\p{L}_][\p{L}\p{Nd}_]*\??\s*=(?!=)"))
                        {
                            var made = s.Read("rows " + one, () => Sourced(table, Col(one, s)));
                            rows.Add((made.Name, made, every.Success ? every.Groups[1].Value : null));
                        }
                        // (A formula without a name: named of what it is, `rows 時刻.date` the column `date`, as a question's
                        // `by` names it. They were refused but for those with a bracket, and those were not to be seen. §11.406.)
                        // (But runs, `rows 版, runs(時刻 gap 10min)`, which part the rows and are no column to see: `区間 =
                        // runs(…)` with `hide 区間` under it gave a name to what has none. Soro-Lab r49.)
                        else if (KeyFormula(one))
                        {
                            string unnamed = Runs(one) ? $"_{table.PivotRows.Count + rows.Count + 1}" : NameOf(one, [.. table.PivotRows, .. rows.Select(r => r.Name)]);
                            var made = s.Read($"rows {unnamed} = {one}", () => Sourced(table, Col($"{unnamed} = {one}", s)));
                            rows.Add((made.Name, made, every.Success ? every.Groups[1].Value : null));
                        }
                        else rows.Add((RequireColumn(one), null, every.Success ? every.Groups[1].Value : null));
                    }
                    foreach (var (name, made, every) in rows)
                    {
                        if (every != null) table.PivotEvery[name] = every;
                        table.PivotRows.Add(name);
                        if (made != null) table.PivotRowsMade.Add(made);
                        if (name.StartsWith('_') && made != null) table.Hide.Add(name);
                    }
                    return null;
                }

                case "across":
                {
                    if (table.PivotCols != null) throw new SyntaxException("a pivot spreads one column: write `across` once, with one name");
                    // (`every` after it as after a column of `rows`: the columns run without a gap, `across 時 = 時刻.hour
                    // every 1`. The two sides of a pivot are written alike. Soro-Lab r67, DESIGN.md §11.301.)
                    var every = EveryStep().Match(rest);
                    var one = every.Success ? rest[..every.Index].TrimEnd() : rest;
                    if (System.Text.RegularExpressions.Regex.IsMatch(one, @"^[\p{L}_][\p{L}\p{Nd}_]*\??\s*=(?!=)"))
                    {
                        var made = s.Read("across " + one, () => Sourced(table, Col(one, s)));
                        table.PivotCols = made.Name;
                        table.PivotRowsMade.Add(made);
                    }
                    // (A formula without a name, as `rows` takes one: no line shows it, the columns it makes do.)
                    else if (KeyFormula(one))
                    {
                        string unnamed = NameOf(one, [.. table.PivotRows]);
                        var made = s.Read($"across {unnamed} = {one}", () => Sourced(table, Col($"{unnamed} = {one}", s)));
                        table.PivotCols = made.Name;
                        table.PivotRowsMade.Add(made);
                    }
                    else table.PivotCols = RequireColumn(one);
                    if (every.Success) table.PivotEvery[table.PivotCols] = every.Groups[1].Value;
                    return null;
                }

                case "cell":
                    if (table.Cell != null) throw new SyntaxException("a pivot has one `cell`; more values per row are columns: col NAME = …");
                    table.Cell = s.Read("cell", () => Col("cell = " + rest, s));
                    return null;

                case "key":
                    table.Keys.AddRange(Names(rest));
                    return null;

                case "widths":
                {
                    // widths 8, 12, 20: a file of columns at fixed places, each this wide (the last takes what is left of the line).
                    const string how = "write: widths 8, 12, 20 (how wide each column of the file is, in places of the line; a kanji takes two)";
                    if (table.SourceFile == null) throw new SyntaxException("`widths` says where the columns of a file are: it stands under `table NAME from FILE`");
                    if (table.Widths != null) throw new SyntaxException("`widths` is said once for a table");
                    var widths = new List<int>();
                    foreach (var part in rest.Split(','))
                    {
                        if (!int.TryParse(part.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int width) || width <= 0) throw new SyntaxException(how);
                        widths.Add(width);
                    }
                    table.Widths = widths;
                    return null;
                }

                case "each":
                {
                    // each message_content: of rows of JSON, a row for each item of the array the column holds (DESIGN.md §11.240).
                    if (table.SourceFile == null) throw new SyntaxException("`each` makes a row of each item of an array in rows of JSON (`each message_content`), or of each file (`each file`): it stands under `table NAME from FILE`");
                    if (table.Each != null || table.EachFile) throw new SyntaxException("`each` is said once for a table: a row is made of the items of one array, or of each file");
                    // (`each file`: of any files, a row for each of them, and what it holds not read. An array a file names so is
                    // written in quotes, as a column a file names is after `from`. DESIGN.md §11.417.)
                    if (rest.Trim() == "file") { table.EachFile = true; return null; }
                    if (table.Widths != null || table.Pattern != null) throw new SyntaxException("`each` reads rows of JSON, not a file read by `widths` or `pattern`");
                    table.Each = rest.Trim() == "\"file\"" ? "file" : RequireName(rest.Trim());
                    return null;
                }

                case "range":
                {
                    // range B3:F40: the cells of a sheet of Excel that are read (B3 alone: from there to the last that holds anything).
                    if (table.SourceFile == null) throw new SyntaxException("`range` says which cells of a sheet of Excel are read: it stands under `table NAME from \"BOOK.xlsx/SHEET\"`");
                    if (table.Range != null) throw new SyntaxException("`range` is said once for a table");
                    table.Range = Sheets.ReadRange(rest) ?? throw new SyntaxException("write: range B3:F40 (the cells of the sheet, the first row naming the columns), or range B3 (from there to the last row and column that hold anything)");
                    return null;
                }

                case "names":
                    if (table.SourceFile == null) throw new SyntaxException("`names` names the columns of a file whose first line does not: it stands under `table NAME from FILE`");
                    if (table.ColumnNames != null) throw new SyntaxException("`names` is said once for a table");
                    table.ColumnNames = [.. Names(rest)];
                    return null;

                case "col":
                {
                    ColDecl col;
                    // (`… of SOURCE` at the end of a pivot's column: see ColDecl.OfSource.)
                    var ofSource = table.IsPivot ? System.Text.RegularExpressions.Regex.Match(rest, @"^(.*=.*\S)\s+of\s+([\p{L}_][\p{L}\p{Nd}_]*)$") : System.Text.RegularExpressions.Match.Empty;
                    col = ofSource.Success
                        ? s.Read("col of", () => Col(ofSource.Groups[1].Value, s) is var c ? new ColDecl(c.Name, c.At) { TypeText = c.TypeText, Formula = c.Formula, Note = c.Note, OfSource = ofSource.Groups[2].Value } : null!)
                        : s.Read("col", () => Col(rest, s));
                    if (col.Written != null)
                    {
                        if (table.SourceFile == null || table.IsPivot) throw new SyntaxException($"`col {col.Name} from \"{col.Written}\"` names a column of the file a table reads: it stands under `table NAME from FILE`");
                        if (table.ColumnNames != null) throw new SyntaxException("`names` names every column of the file already: name this one there");
                        if (table.Cols.Any(c => c.Written == col.Written)) throw new SyntaxException($"the file's column \"{col.Written}\" is named twice: once is enough");
                    }
                    var placed = Sourced(table, col);
                    // (A condition by a name is a subset: the same column, and its rows a table. DESIGN.md §11.349.)
                    if (hidden && col.Formula is { } named && IsCondition(named.Root))
                        throw new SyntaxException($"a condition by a name is a subset: subset {col.Name} where {named.Text.Trim()} (whether a row is one of them, `where {col.Name}`; the rows, count({col.Name}), first({col.Name}))");
                    table.Cols.Add(placed);
                    if (hidden)
                    {
                        (col.Hidden, placed.Hidden) = (true, true);
                        table.Hide.Add(col.Name);
                    }
                    return col;
                }

                case "places" or "sig":
                    Digits(keyword, rest, s, table.Digits);
                    return null;

                case "total":
                    foreach (var total in Names(rest))
                    {
                        table.Totals.Add(total);
                        table.TotalAt[total] = s;
                    }
                    return null;

                case "join" or "left" or "full":
                    // join TABLE [as NAME] [on COLUMN | COLUMN = COLUMN, …]; `left join`, `full join` keep the rows that have none.
                    if (table.IsPivot) throw new SyntaxException("a pivot is made from one table: make a table with the join (`table NAME from TABLE`, `join …` under it), and the pivot from it");
                    table.Joins.Add(s.Read("join", () => Join(keyword, rest, s)));
                    return null;

                case "where":
                {
                    // Each `where` narrows the rows more: the rows to take on one line, those to leave out on the next, and
                    // no brackets to forget between them (as `mark`, a line each; DESIGN.md §11.112). One condition is
                    // read of them, each in brackets, said at the first.
                    Narrow(table, rest, s);
                    return null;
                }

                case "sort":
                {
                    var sort = new List<(string, bool)>();
                    foreach (var part in SortParts(rest))
                    {
                        if (System.Text.RegularExpressions.Regex.IsMatch(part, @"\sasc$")) throw new SyntaxException(ExprParser.NoAsc) { Written = "asc" };
                        bool desc = System.Text.RegularExpressions.Regex.IsMatch(part, @"\sdesc$");
                        string by = desc ? part[..^5].Trim() : part;
                        // (A name and a word after it, `sort amount down`: a way of saying the order that is not Soro's, not a
                        // formula that cannot be read.)
                        if (by.Length == 0 || System.Text.RegularExpressions.Regex.Match(by, @"^\S+\s+([\p{L}_][\p{L}\p{Nd}_]*)$") is { Success: true } word && Lexer.IsName(by.Split(' ')[0]))
                            throw new SyntaxException($"write: sort COLUMN, COLUMN desc ('{part}' is not a column or a formula, with `desc` for the largest first)") { Written = part };
                        if (by.Split('.') is var parts && parts.All(Lexer.IsName))
                        {
                            sort.Add((parts.Length > 2 ? by : RequireColumn(by), desc));
                            continue;
                        }
                        // (A formula, as `by` takes one: `sort count() desc`, `sort 最後 - 最初 desc`, `sort len(内容)`. It is a
                        // column the table works out and does not show, by a name no formula can write; one the table has by
                        // that very formula is that one. A name and a formula are one way to say it: a name is the formula of
                        // its column. It was "not a column", and a formula had a column of its own written for it first.
                        // DESIGN.md §11.341.)
                        string said = System.Text.RegularExpressions.Regex.Replace(by, @"\s+", " ");
                        if (table.Cols.Concat(table.PivotRowsMade).FirstOrDefault(c => c.Formula is { } f && System.Text.RegularExpressions.Regex.Replace(f.Text, @"\s+", "") == said.Replace(" ", "")) is { } same)
                        {
                            sort.Add((same.Name, desc));
                            continue;
                        }
                        string name = SortedBy + said;
                        if (table.Cols.Any(c => c.Name == name)) { sort.Add((name, desc)); continue; }
                        var made = new ColDecl(name, s) { Formula = s.Read("sort", () => ExprParser.Parse(by)), Hidden = true };
                        var placed = Sourced(table, made);
                        placed.Hidden = true;
                        table.Cols.Add(placed);
                        table.Hide.Add(name);
                        sort.Add((name, desc));
                    }
                    table.Sort.AddRange(sort);
                    table.SortAt = s;
                    return null;
                }

                case "mask":
                {
                    // `mask secrets`, `mask token, password`: kept out of what is shown (the report, the answers, the preview).
                    bool secrets = false;
                    var masked = new List<string>();
                    foreach (var part in rest.Split(',').Select(p => p.Trim()))
                    {
                        if (part.Length == 0) throw new SyntaxException("write: mask secrets (what looks like a secret in any cell), or mask COLUMN, COLUMN (those columns whole)");
                        if (part == "secrets") secrets = true;
                        else masked.Add(RequireColumn(part));
                    }
                    if (secrets) table.MaskSecrets = true;
                    table.Masked.AddRange(masked);
                    return null;
                }

                case "top":
                    if (!int.TryParse(rest.Trim(), out var top) || top < 1) throw new SyntaxException($"write: top N, how many rows to keep (`top 20`); '{rest.Trim()}' is not a number of rows");
                    table.Top = top;
                    table.TopAt = s;
                    return null;

                case "stripes":
                    if (table.IsPivot) throw new SyntaxException("a pivot has no stripes: its bands are its groups");
                    if (!TableDecl.Shades.Contains(rest.Trim())) throw new SyntaxException($"'{rest.Trim()}' is not a shade of stripes: write one of {string.Join(", ", TableDecl.Shades)}");
                    table.Stripes = rest.Trim();
                    return null;

                // `exclude 記録2 where 長さ = 70 "数え間違い"`: cells of the file left out of every calculation, with why: the
                // data stays as it is, and the book says what it does not use. (A measurement to leave out was a switch
                // and a column `if(…, empty, …)` in two places, or the CSV was written over. Soro-Lab F0028.)
                case "exclude":
                {
                    if (table.IsPivot) throw new SyntaxException("a pivot's cells are made: leave out cells of the table it is made from");
                    // (Why, the last text of the line, between quotes or backquotes.)
                    var reason = System.Text.RegularExpressions.Regex.Match(rest, @"\s(""[^""]*""|`(?:[^`]|``)*`)\s*$");
                    string? why = reason.Success ? TextOf(reason.Groups[1].Value) : null;
                    var whereSaid = System.Text.RegularExpressions.Regex.Match(rest, @"\swhere\s"); int whereAt = whereSaid.Success ? whereSaid.Index : -1;
                    if (why == null || why.Trim().Length == 0 || whereAt <= 0 || whereAt > reason.Index)
                        throw new SyntaxException("write: exclude COLUMN, … where CONDITION \"WHY\" (the cells of those columns, in the rows the condition holds of, are left out of every calculation, and why is said: exclude rerun where length = 70 \"miscounted\")");
                    var columns = rest[..whereAt].Split(',').Select(c => RequireColumn(c.Trim())).ToList();
                    string conditionText = rest[(whereAt + whereSaid.Length)..reason.Index].Trim();
                    var condition = s.Read("condition", () => ExprParser.Parse(conditionText));
                    table.Excludes.Add(new ExcludeDecl(columns, condition, why, s));
                    return null;
                }

                case "mark":
                    if (table.IsPivot) throw new SyntaxException("a pivot's rows stand for many: mark rows of the table it is made from");
                    table.Marks.Add(s.Read("mark", () => Mark(rest, s)));
                    return null;

                case "pattern":
                {
                    // `pattern "REGEX"`: each line of a text file read by a regular expression, its named groups the columns.
                    if (table.SourceFile == null) throw new SyntaxException("`pattern` says how the lines of a text file are read: it stands under `table NAME from \"FILE.log\"`");
                    if (table.Pattern != null) throw new SyntaxException("a text is read by one `format` or `pattern`");
                    if (table.Widths != null) throw new SyntaxException("a file is read by `widths` or by `pattern`, not both");
                    if (table.Each != null) throw new SyntaxException("`each` reads rows of JSON, not a file read by `pattern`");
                    var text = TextOf(rest) ?? throw new SyntaxException("write the pattern in quotes: pattern \"(?<time>\\S+ \\S+) \\[(?<level>\\w+)\\] (?<message>.*)\"");
                    // (`(?<重さ:level>\w+)`, `(?<時刻:datetime MM/dd/yyyy HH:mm:ss>…)`: what a format says of a column after its
                    // name, said of a group: a level read as level() writes it, a time written its own way. A regular
                    // expression has no such name, so it is taken off before the pattern is read. DESIGN.md §11.153.)
                    var levels = new List<string>();
                    var clocks = new List<string>();
                    var times = new List<string>();
                    var stamps = new List<string>();
                    string plain = System.Text.RegularExpressions.Regex.Replace(text, @"\(\?<([^<>:!=]+):([^<>]+)>", m =>
                    {
                        string name = m.Groups[1].Value.Trim(), type = m.Groups[2].Value.Trim();
                        if (type == "level") levels.Add(name);
                        else if (type == "time") clocks.Add(name);
                        else if (type == "datetime") times.Add(name);
                        else if (type.StartsWith("datetime ", StringComparison.Ordinal)) { times.Add(name); stamps.Add(name + "\t" + type["datetime ".Length..].Trim()); }
                        else if (type.StartsWith("date ", StringComparison.Ordinal)) stamps.Add(name + "\t" + PatternRows.DayWay + type["date ".Length..].Trim());
                        else throw new SyntaxException($"'{type}' is not said of a group of a pattern: level, time, datetime, or a time or a day written its own way (datetime MM/dd/yyyy HH:mm:ss, date yyyyMMdd). A number or a day is read as one from what the column holds: (?<{name}>…)");
                        return $"(?<{name}>";
                    });
                    table.Pattern = PatternRows.Check(plain);
                    if (levels.Count > 0) table.Levels = [.. levels];
                    if (clocks.Count > 0) table.Clocks = [.. clocks];
                    if (times.Count > 0) table.Times = [.. times];
                    if (stamps.Count > 0) table.Stamps = [.. stamps];
                    foreach (var stamp in stamps)
                    {
                        try { _ = new DateTime(2027, 1, 31, 13, 5, 9).ToString(PatternRows.WayOf(stamp), System.Globalization.CultureInfo.InvariantCulture); }
                        catch (FormatException) { throw new SyntaxException($"'{PatternRows.WayOf(stamp)}' is no way to write a time: as text() and datetime() take it, (?<time:datetime MM/dd/yyyy HH:mm:ss>…)"); }
                    }
                    return null;
                }
                case "format":
                {
                    // `format "{時刻:datetime} => [{重さ}] {内容}"`: the same, said as the line is written (DESIGN.md §11.104).
                    if (table.SourceFile == null) throw new SyntaxException("`format` says how the lines of a text file are read: it stands under `table NAME from \"FILE.log\"`");
                    if (table.Pattern != null) throw new SyntaxException("a text is read by one `format` or `pattern`");
                    if (table.Widths != null) throw new SyntaxException("a file is read by `widths` or by `format`, not both");
                    if (table.Each != null) throw new SyntaxException("`each` reads rows of JSON, not a file read by `format`");
                    var text = TextOf(rest) ?? throw new SyntaxException("write the format in quotes: format \"{time:datetime} [{level}] {message}\"");
                    table.Pattern = PatternRows.Check(PatternRows.FromFormat(text));
                    table.Format = text;
                    table.Clocks = PatternRows.Clocks(text);
                    table.Levels = PatternRows.Levels(text);
                    table.Times = PatternRows.Times(text);
                    table.Stamps = PatternRows.Stamps(text);
                    foreach (var stamp in table.Stamps)
                    {
                        // (A way to write a time that .NET does not read is said where it is written.)
                        try { _ = new DateTime(2027, 1, 31, 13, 5, 9).ToString(PatternRows.WayOf(stamp), System.Globalization.CultureInfo.InvariantCulture); }
                        catch (FormatException) { throw new SyntaxException($"'{PatternRows.WayOf(stamp)}' is no way to write a time: as text() and datetime() take it, {{time:datetime MM/dd/yyyy HH:mm:ss}}"); }
                    }
                    return null;
                }

                case "filename":
                {
                    // `filename "{種類}_{日:date}_{_}_{pid:int}.log"`: what the name of each file says, a column each, as a
                    // `format` reads a line (DESIGN.md §11.336).
                    if (table.SourceFile == null) throw new SyntaxException("`filename` reads what the name of each file says: it stands under `table NAME from FILES`");
                    if (table.FileName != null) throw new SyntaxException("`filename` is said once for a table");
                    var text = TextOf(rest) ?? throw new SyntaxException("write how the names are written in quotes: filename \"{kind}_{day:date}_{_}.log\"");
                    var found = s.Read("filename", () => PatternRows.FileNamed(text));
                    table.FileName = text;
                    table.FileNameAt = s;
                    foreach (var (name, pattern, type) in found)
                    {
                        string of = $"match(file(), {Lexer.Literal(pattern)})";
                        string formula = type switch
                        {
                            "level" => $"level({of})",
                            "int" or "number" => $"number({of})",
                            "date" => $"date({of})",
                            "datetime" => $"datetime({of})",
                            _ when type.StartsWith("datetime ", StringComparison.Ordinal) => $"datetime({of}, {Lexer.Literal(type["datetime ".Length..].Trim())})",
                            _ when type.StartsWith("date ", StringComparison.Ordinal) => $"date({of}, {Lexer.Literal(type["date ".Length..].Trim())})",
                            _ => of,
                        };
                        if (table.Cols.Any(c => c.Name == name)) throw new SyntaxException($"'{name}' is a column of '{table.Name}' already: a `filename` names columns of its own");
                        table.Cols.Add(s.Read($"filename {name} = {formula}", () => new ColDecl(name, s) { Formula = ExprParser.Parse(formula), Codes = type is "int" or "number" }));
                    }
                    return null;
                }

                case "lines":
                {
                    // `lines "REGEX"`: the lines of a text that are read at all (a log whose lines of time are wanted, not the
                    // bodies of the answers between them).
                    if (table.SourceFile == null) throw new SyntaxException("`lines` says which lines of a text file are read: it stands under `table NAME from \"FILE.log\"`, with `pattern`");
                    if (table.Lines != null) throw new SyntaxException("`lines` is said once for a table");
                    var text = TextOf(rest) ?? throw new SyntaxException("write the lines to read as a pattern in quotes: lines \"^\\d\\d:\\d\\d\"");
                    // (Tried once for the statement: not each time the book is read again.)
                    table.Lines = s.Read("lines", () =>
                    {
                        try { _ = new System.Text.RegularExpressions.Regex(text); }
                        catch (ArgumentException e) { throw new SyntaxException($"the pattern of `lines` cannot be read: {e.Message}"); }
                        return text;
                    });
                    return null;
                }
                // `written +00:00`: the clock the files' times are written by, where they say no zone. Said where files
                // are read; the clock they are told by is the book's (`zone`, under `book`). DESIGN.md §11.490.
                case "written":
                    if (table.SourceFile == null && !table.Parts.Any(p => p.IsFile))
                        throw new SyntaxException(table.Parts.Count > 0
                            ? "`written` says the clock a file's times are written by: under the table that reads the file (each source its own); the clock this table tells them by is `zone +09:00`"
                            : "`written` says the clock a file's times are written by: it stands under the table that reads the file, `table NAME from \"FILE\"`");
                    if (table.WrittenBy != null) throw new SyntaxException("`written` is said once for a table");
                    try { table.WrittenBy = Zone(rest); }
                    catch (SyntaxException) { throw new SyntaxException("write the clock the times are written by as a time writes it: written +00:00 (or written Z; written local for this machine's)"); }
                    table.WrittenByLocal = rest.Trim() == "local";
                    return null;
                // `zone +09:00` under a table of several sources: the clock it tells their times by, where the book says none.
                case "zone":
                    if (table.Parts.Count == 0)
                        throw new SyntaxException(table.SourceFile != null
                            ? $"the clock a file's times are written by is `written {rest.Trim()}` here; the clock the book tells every time by is `zone`, under `book`"
                            : "the clock the book tells every time by is said under `book`: zone +09:00 (under a table that reads a file, the clock its times are written by: written +00:00)");
                    if (table.Zone != null) throw new SyntaxException("`zone` is said once for a table");
                    table.Zone = Zone(rest);
                    table.ZoneLocal = rest.Trim() == "local";
                    return null;
                case "day":
                {
                    // `day fileDate()`: the day of the times of a day a format reads (DESIGN.md §11.105).
                    const string how = "day fileDate() (the day the name of the file or its folder says), or day 2026-12-01";
                    if (table.SourceFile == null) throw new SyntaxException("`day` gives a day to the times of a text file: it stands under `table NAME from \"FILE.log\"`, with `format`");
                    if (table.Day != null) throw new SyntaxException("`day` is said once for a table");
                    var said = rest.Trim();
                    table.Day = FileDateCall().IsMatch(said) ? "fileDate()"
                        : DateOnly.TryParseExact(said, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _) ? said
                        : throw new SyntaxException(how);
                    table.DayAt = s;
                    return null;
                }
                // A log written in sections, each of many lines: `start "FORMAT"` the line a section begins with (its columns
                // as a format's), `find "FORMAT"` what is found in the lines of a section (a column each, of the first line
                // written so), `end "FORMAT"` the line it ends with (what follows, to the next that begins, is of no
                // section). The lines of a section are in `内容`, or the column `rest` names. DESIGN.md §11.154, §11.156.
                case "start":
                {
                    if (table.SourceFile == null) throw new SyntaxException("`start` says the line a section of a text file begins with: it stands under `table NAME from \"FILE.log\"`");
                    if (table.Pattern != null) throw new SyntaxException("a text is read by one `format`, `pattern` or `start`");
                    if (table.Widths != null) throw new SyntaxException("a file is read by `widths` or by `start`, not both");
                    var text = TextOf(rest) ?? throw new SyntaxException("write the line a section starts with in quotes, as a format: start \">>>  [{title}]\" (the rows that start and end something are a pair's: `pair NAME from TABLE`, with `start NAME = CONDITION` under it)");
                    table.Pattern = PatternRows.Check(PatternRows.FromFormat(text));
                    table.Clocks = PatternRows.Clocks(text);
                    table.Levels = PatternRows.Levels(text);
                    table.Times = PatternRows.Times(text);
                    table.Stamps = PatternRows.Stamps(text);
                    // (How such a line begins, before its first column: a line that begins so and is not read is said.)
                    string before = text.Split('{')[0].TrimEnd();
                    table.Sections = before.Length >= 2 ? ["\tstart", "\tmark\t" + PatternRows.LineBegins(before), .. table.Sections] : ["\tstart", .. table.Sections];
                    return null;
                }
                case "end":
                {
                    if (table.SourceFile == null) throw new SyntaxException("`end` says the line a section of a text file ends with: it stands under `table NAME from \"FILE.log\"`, with `start`");
                    if (table.Sections.Any(x => x.StartsWith("\tend\t", StringComparison.Ordinal))) throw new SyntaxException("`end` is said once for a table: the line a section ends with");
                    var text = TextOf(rest) ?? throw new SyntaxException("write how the line a section ends with begins, in quotes: end \"<<<  [Exit status\"");
                    table.Sections = [.. table.Sections, "\tend\t" + PatternRows.LineBegins(text)];
                    return null;
                }
                case "level":
                {
                    // `level "^!!!" Error, "^!\s" Warn`: how grave a row of many lines is, by the lines it holds: the first
                    // written that finds a line, else Info. A column 重さ, as the rows of other logs have one: a section
                    // that ends well with lines of `!!!` in it is found by `重さ = "Error"`. DESIGN.md §11.157.
                    if (table.SourceFile == null) throw new SyntaxException("`level` says how grave a row is by the lines it holds: it stands under `table NAME from \"FILE.log\"`, with `start` (or `format` or `pattern`)");
                    if (table.LevelBy.Count > 0) throw new SyntaxException("`level` is said once for a table, the gravest first: level \"^!!!\" Error, \"^!\\s\" Warn");
                    const string how = "write each pattern in quotes with the level of a row that holds such a line, the gravest first: level \"^!!!\" Error, \"^!\\s\" Warn";
                    var said = SplitOutside(rest, ',').Select(p => p.Trim()).ToList();
                    if (said.Count == 0) throw new SyntaxException(how);
                    foreach (var one in said)
                    {
                        // (Each a text, then the level: `"^!!!" Error`.)
                        int space = one.Length > 0 && Lexer.IsTextMark(one[0]) && Lexer.ReadText(one, 0) is { Wrong: null, End: var e1 } ? e1 : -1;
                        string? pattern = space > 0 ? TextOf(one[..space]) : null;
                        string word = space > 0 ? one[space..].Trim() : "";
                        if (pattern == null || !System.Text.RegularExpressions.Regex.IsMatch(word, "^[A-Za-z]+$")) throw new SyntaxException(how);
                        string named = Workbook.Level(word);
                        if (named is not ("Trace" or "Debug" or "Info" or "Warn" or "Error" or "Fatal")) throw new SyntaxException($"'{word}' is no level: Trace, Debug, Info, Warn, Error, Fatal");
                        try { _ = new System.Text.RegularExpressions.Regex(pattern); }
                        catch (ArgumentException e) { throw new SyntaxException($"the pattern of `level` cannot be read: {e.Message}"); }
                        table.LevelBy.Add((pattern, named));
                    }
                    table.LevelAt = s;
                    return null;
                }
                case "find" when rest.TrimStart() is var said && said.Length > 0 && said[0] is not ('"' or '`'):
                {
                    // `find 内容 "/Win/Patch/{元版}/{先版}/"`: what a column holds where the format names columns, a column
                    // each, as `filename` reads the name of a file and `format` a line; where the column is not written so,
                    // empty. (Two parts of one line were two `find(…)`, each with the other written `{_}`, and the name in
                    // the braces of either was said nowhere. Soro-Lab r90, DESIGN.md §11.347.)
                    if (table.IsPivot) throw new SyntaxException("a `find` line makes columns of the rows of a table: under a pivot, `rows` and `col` say what it has");
                    var named = System.Text.RegularExpressions.Regex.Match(said, @"^([\p{L}_][\p{L}\p{Nd}_]*)\s+(.*)$");
                    if (!named.Success) throw new SyntaxException("a `find` line says the column it reads and how it is written, the columns it makes in braces: find message \"/Win/Patch/{fromVersion}/{toVersion}/\"");
                    string of = named.Groups[1].Value;
                    var text = TextOf(named.Groups[2].Value) ?? throw new SyntaxException($"write how '{of}' is written in quotes, the columns it makes in braces: find {of} \"/Win/Patch/{{fromVersion}}/{{toVersion}}/\"");
                    foreach (var (name, format) in PatternRows.FindsOf(text))
                    {
                        if (table.Cols.Any(c => c.Name == name)) throw new SyntaxException($"'{name}' is a column of '{table.Name}' already: a `find` line names columns of its own");
                        string formula = $"find({of}, {Lexer.Literal(format)})";
                        table.Cols.Add(s.Read($"find {name} = {formula}", () => new ColDecl(name, s) { Formula = ExprParser.Parse(formula) }));
                    }
                    return null;
                }
                case "find":
                {
                    if (table.SourceFile == null) throw new SyntaxException("`find` takes columns from the lines of a section: it stands under `table NAME from \"FILE.log\"`, with `start` (or `format` or `pattern`)");
                    var text = TextOf(rest) ?? throw new SyntaxException("write the line to find in quotes, as a format, its columns in braces: find \"Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"");
                    // (Read here, so that what is wrong with it is said at its line.)
                    _ = PatternRows.Found(text);
                    table.Finds.Add((text, s));
                    return null;
                }
                // (Nothing says how a file is written: Soro tells it. Said, so that no copy of the file is made for it.)
                case "encoding" or "charset" or "codepage":
                    throw new SyntaxException($"`{keyword}` is not written: how a file is written is told from the file (UTF-8, UTF-16 by its mark, else Shift_JIS or the like), and soro_inspectFile says what it was told to be. A file read wrongly all the same is to be saved as UTF-8");
                case "rest":
                {
                    // `rest 本文`: the lines under a row go into a column of their own, not into the last group.
                    if (table.SourceFile == null) throw new SyntaxException("`rest` names the column the lines under a row go into: it stands under `table NAME from \"FILE.log\"`, with `pattern`");
                    if (table.Rest != null) throw new SyntaxException("`rest` is said once for a table");
                    table.Rest = RequireName(rest.Trim());
                    return null;
                }

                case "readonly":
                    if (table.IsPivot) throw new SyntaxException("a pivot is calculated: nothing is typed into it, with or without `readonly`");
                    if (rest.Length > 0) throw new SyntaxException("`readonly` stands alone: at the margin for every table of the book, under a table for that one");
                    table.ReadOnly = true;
                    return null;

                case "hide":
                {
                    // (`hide` alone under a column, read as "this one": it is told how that column is not shown, not "'' is
                    // not a name". Soro-Lab r74. A column the book makes says so on its own line: DESIGN.md §11.335.)
                    const string own = "a column with a line of its own is not shown by that line, `hidden col NAME …`; `hide` names those that have none (of the file, of a pair or a pivot)";
                    if (rest.Trim().Length == 0)
                        throw new SyntaxException(table.Cols.LastOrDefault()?.Name is { } over ? $"`hide` alone hides nothing: the column above it is not shown written `hidden col {over} …` ({own})" : $"`hide` names the columns it hides: `hide NAME` ({own})");
                    if (rest.Contains('=') || rest.Contains(':')) throw new SyntaxException($"{char.ToUpperInvariant(own[0])}{own[1..]}: `hidden col {rest.Trim()}`");
                    List<string> names = [.. NamesOrPatterns(rest)];
                    table.Hide.AddRange(names);
                    table.HideLines.Add((s, names));
                }
                    return null;

                case "show":
                    // A name, or a pattern: * stands for any letters (金*: every column whose name starts with 金; * alone: all the others).
                    table.Show.AddRange(NamesOrPatterns(rest));
                    table.ShowAt = s;
                    return null;

                case "check":
                    table.Checks.Add(s.Read("check", () => Check(rest, s, false)));
                    return null;
                case "warn":
                    table.Checks.Add(s.Read("warn", () => Check(rest, s, true)));
                    return null;

                case "note":
                    // Further in, under a column: the column's (the column read again with it, as one with a note).
                    if (indent >= 4 && _lastCol != null)
                    {
                        // (Under a subset: what the subset is, kept with its rows and said where they are said. It was read
                        // as the note of a column written `col NAME where …`, and said how a `col` is written. DESIGN.md
                        // §11.504, §11.506.)
                        if (_lastCol.Subset)
                        {
                            var subset = Book.Tables.Last(rows => rows.Subset && rows.Name == _lastCol.Name);
                            subset.Note = OneNote(subset.Note, "a subset", keyword, rest);
                            // (Still the subset's lines: a second `note` under it was the table's, and took the place
                            // of the table's own without a word.)
                            return _lastCol;
                        }
                        var col = _lastCol;
                        OneNote(col.Note, "a column", keyword, rest);
                        string said = Words(col.At.Text).After;
                        var noted = col.At.Read($"col\u0001{rest}", () => Col(said, col.At, Said(keyword, rest)));
                        // (Said in each source on lines of its own, before or after the note: those kept.)
                        var placed = _bySourceAt == col.At ? BySource(table, noted) : Sourced(table, noted);
                        table.Cols[table.Cols.FindLastIndex(c => c.At == col.At)] = placed;
                        return noted;
                    }
                    table.Note = OneNote(table.Note, table.IsPivot ? "a pivot" : "a table", keyword, rest);
                    return null;

                case "-":
                    table.Rows.Add(s.Read("row", () => Row(rest, s)));
                    return null;

                default:
                    // (Further in than the lines of the block: what was meant to go on from the line above, `col x = a +`
                    // and `b` under it. Only a bracket left open goes on: DESIGN.md §11.493, §11.504.)
                    if (Closing(keyword) is { Length: > 0 } closing) throw new SyntaxException($"'{keyword}' begins no line{closing}");
                    throw new SyntaxException($"unknown keyword '{keyword}' under {(table.IsPivot ? $"pivot ({pivotWords})" : $"table ({tableWords})")}"
                        + (indent >= 4 ? ". If it goes on from the line above: a line goes on over the next only where it ends with a bracket open, `col x = (a +` and `b)` under it" : ""));
            }
        }
    }

    // Whether a line under a table says what rows it has (see TableDecl.Shape): where they come from and how they are read,
    // which of them, in what order, joined to what, grouped by what; a column of the data with its type.
    // (`run` and `gap` of a pair, as its `start` and `end`: they were not, and a pair whose `run` was taken away, a table
    // of no rows, and put back kept no rows: the rows of the version between, by the same lines. Random edits, number 1955.)
    static bool Shapes(string keyword, ColDecl? col) => keyword switch
    {
        "rows" or "across" or "key" or "widths" or "each" or "range" or "names" or "join" or "left" or "full" or "where" or "sort" or "top" or "by" or "start" or "end" or "run" or "gap" or "time" or "pattern" or "format" or "lines" or "rest" or "zone" or "written" or "day" or "exclude" or "-" => true,
        "col" => col is { Formula: null, ByPart: null },
        _ => false,
    };

    // `places 平均 2, T 3`, `sig 元濃度 3`: how many digits each is shown with (DESIGN.md §11.202). Said once for a name.
    static void Digits(string keyword, string rest, Statement s, Dictionary<string, DigitsDecl> into)
    {
        bool sig = keyword == "sig";
        string how = sig ? "write: sig NAME N, … (shown with N significant figures: sig stock 3 shows 52.1 and 5.21)" : "write: places NAME N, … (shown with N places after the point: places T 3 shows 1.674 and 0.900)";
        var said = new List<(string Name, int N)>();
        foreach (var part in rest.Split(',').Select(p => p.Trim()))
        {
            var m = System.Text.RegularExpressions.Regex.Match(part, @"^([\p{L}_][\p{L}\p{Nd}_]*)\s+(\d+)$");
            if (!m.Success || !int.TryParse(m.Groups[2].Value, out int n) || n > 15 || sig && n == 0) throw new SyntaxException(how + (m.Success ? " (N from " + (sig ? "1" : "0") + " to 15)" : ""));
            string name = m.Groups[1].Value;
            if (into.ContainsKey(name) || said.Any(d => d.Name == name)) throw new SyntaxException($"how '{name}' is shown is said once: `places` or `sig`, on one line");
            said.Add((name, n));
        }
        foreach (var (name, n) in said) into.Add(name, new DigitsDecl(n, sig, s));
    }

    // The words of a line: its keyword (`-` for a row) and what follows it.
    static (string Keyword, string After) Words(string raw)
    {
        var body = raw.TrimStart(' ');
        if (body == "-" || body.StartsWith("- ")) return ("-", body.Length > 1 ? body[2..].Trim() : "");
        int space = body.IndexOf(' ');
        return space < 0 ? (body, "") : (body[..space], body[(space + 1)..].Trim());
    }

    // What the first line of a table says: its name, and what it is made from.
    sealed record TableHead(string Name, string? SourceFile, string? SourceTable, List<PartDecl> Parts)
    {
        /// <summary>`from "*.txt" except "cef_log*", "runprocess_log.txt"`: the files a pattern finds that the table does not read.</summary>
        public List<string> Except { get; init; } = [];
        /// <summary>`from 節 lines "^!!!"`: the table of sections whose lines these are, and which of them.</summary>
        public string? LinesOf { get; init; }
        public string? Lines { get; init; }
        /// <summary>`table helm? from …`: its files may not be there (see TableDecl.MayBeAbsent).</summary>
        public bool MayBeAbsent { get; init; }
    }

    // (`table helm? from logs "Helm/*.log"`: the `?` after the name, as after a column some sources have not, `col 版?`.)
    static TableHead Head(string rest, Statement s)
    {
        int end = rest.IndexOf(' ') is >= 0 and var at ? at : rest.Length;
        if (end == 0 || rest[end - 1] != '?') return HeadOf(rest, s);
        var head = HeadOf(rest[..(end - 1)] + rest[end..], s);
        if (head.SourceFile == null || head.LinesOf != null)
            throw new SyntaxException($"`table {head.Name}?` is of a table that reads files, where there may be none of them (table {head.Name}? from \"Helm/*.log\": of no rows then, with the columns its lines name): a table made from tables, or written in the book, is always there");
        return head with { MayBeAbsent = true };
    }

    static TableHead HeadOf(string rest, Statement s)
    {
        int space = rest.IndexOf(' ');
        var name = RequireName(space < 0 ? rest : rest[..space]);
        var tail = space < 0 ? "" : rest[(space + 1)..].Trim();
        var parts = new List<PartDecl>();
        if (tail.Length == 0) return new TableHead(name, null, null, parts);
        if (!tail.StartsWith("from ")) throw new SyntaxException("write: table NAME, table NAME from \"FILE.csv\", or table NAME from TABLE");
        // (A name in quotes is as written: a path with spaces, or one that starts with a drive, C:/Logs/**/*.log.)
        static string Unquoted(string s) => s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;
        // `table 印行 from 節 lines "^!!!"`: the lines inside the rows of a table that reads files (the sections of a log),
        // those a pattern finds, each a row: read from the same files, with every column of the row each is in (its
        // title, its time, who wrote it), by their names. Its own columns are what a `format` or `pattern` under it reads
        // of the line (without one, the line is 内容). The same as `from` the files with `lines` and a `col N =
        // rowOf(節).N` for each: written so, the files were named twice and the columns copied one by one. §11.159.
        if (System.Text.RegularExpressions.Regex.Match(tail, "^from\\s+([\\p{L}_][\\p{L}\\p{Nd}_]*)\\s+lines\\s+\"(.*)\"$") is { Success: true } inside)
        {
            try { _ = new System.Text.RegularExpressions.Regex(inside.Groups[2].Value); }
            catch (ArgumentException e) { throw new SyntaxException($"the pattern of `lines` cannot be read: {e.Message}"); }
            return new TableHead(name, "\u0001" + inside.Groups[1].Value, null, parts) { LinesOf = inside.Groups[1].Value, Lines = inside.Groups[2].Value };
        }
        // `from steinberg "Activation Manager/Logs/*.txt"`: a file in a folder the book names (`folder steinberg "C:/…"`).
        // The name is kept before the path, and the folder put there once every line of the book is read. §11.166.
        tail = System.Text.RegularExpressions.Regex.Replace(tail, "(?<=^from\\s+|,\\s*)([\\p{L}_][\\p{L}\\p{Nd}_]*)\\s+\"([^\"]*)\"",
            m => $"\"{BookDecl.InFolder}{m.Groups[1].Value}{BookDecl.InFolder}{m.Groups[2].Value}\"");
        // (`from "*.txt" except "cef_log*", "runprocess_log.txt"`: all the files of a folder that are written alike, but
        // for those written otherwise. Forty-five tables of one format were written, one a file. DESIGN.md §11.149.)
        var except = new List<string>();
        if (System.Text.RegularExpressions.Regex.Match(tail, "^(from\\s+\"[^\"]*\")\\s+except\\s+(.+)$") is { Success: true } but)
        {
            foreach (var written in SplitOutside(but.Groups[2].Value, ',').Select(p => p.Trim()))
            {
                var one = Unquoted(written);
                if (one.Length == 0) throw new SyntaxException("after `except`, the files left out, by their names or patterns, or the tables that read them, with commas between: from \"*.txt\" except \"cef_log*\", \"runprocess_log.txt\"; from \"*.txt\" except cef, overlay");
                // (`except cef, overlay`: a name alone is a table of the book, and what is left out is the files it
                // reads, whatever they come to be. A draft listed eight files by name, those its other tables read: a
                // ninth of their kind, written the day after, is read by both tables and counted twice. Soro-Lab r62,
                // DESIGN.md §11.296. Kept with the mark of a table before its name: TableDecl.ExceptTable.)
                except.Add(one == written && Lexer.IsName(one) ? TableDecl.ExceptTable + one : one);
            }
            tail = but.Groups[1].Value;
            if (tail.IndexOfAny(['*', '?']) < 0) throw new SyntaxException("`except` leaves out some of the files a pattern finds: from \"*.txt\" except \"cef_log*\"");
        }
        // (Of several files each is in quotes of its own where one is, `from "*.odl", "*.aodl"`, as after `except`. One pair of
        // quotes about them all was read as well, and theirs were not: a quote holds one file. DESIGN.md §11.417.)
        static bool InQuotesWhole(string one) => one is ['"', .., '"'] && one.IndexOf('"', 1) == one.Length - 1;
        // After `from`, a name alone is a table of the book and what is in quotes is a file: `from 明細`, `from "items.csv"`,
        // `from "runs/*.csv"`. No file is written without quotes and no table in them, so which of the two a source is
        // is read off the line, not off an ending, and a path ends where its quote does. DESIGN.md §11.441.
        // Several files, with commas between (`from "A.csv", "B.csv"`): read as one table, one after another.
        // (How a file is read is by its ending: .csv, .tsv and .tab, rows of JSON, columns at fixed places, a sheet of a
        // workbook `"成績.xlsx/課題1"`, a table of a database `"app.db/events"`. Any other ending, or none, is a log:
        // `"messages"`, `"app.log.1"`. DESIGN.md §11.148.)
        const string how = "after `from`, a table by its name or a file in quotes: table NAME from TABLE, table NAME from \"items.csv\", table NAME from \"logs/*.log\" (several with commas between, each file in quotes of its own)";
        var named = SplitOutside(tail[5..], ',').Select(p => p.Trim()).ToList();
        // (One pair of quotes about several files was read as well: a quote holds one file. DESIGN.md §11.417.)
        string[] endings = [".csv", ".tsv", ".tab", ".txt", ".dat", ".prn", ".xlsx", ".xlsm", ".evtx", .. Databases.Endings, .. JsonRows.Endings];
        if (named.Count == 1 && InQuotesWhole(named[0]) && Unquoted(named[0]).Split(',') is { Length: > 1 } several
            && several.All(p => endings.Any(end => p.Trim().EndsWith(end, StringComparison.OrdinalIgnoreCase)) || p.IndexOfAny(['*', '?']) >= 0))
            throw new SyntaxException($"a quote holds one file: write each in quotes of its own, from {string.Join(", ", several.Select(p => Lexer.Literal(p.Trim())))}");
        // Each source: what it is, the name it is given with `as` (or none), and whether it is a file.
        var sources = new List<(string What, string? Alias, bool File)>();
        foreach (var one in named)
        {
            string what = one;
            string? alias = null;
            if (!InQuotesWhole(one) && (" " + one).LastIndexOf(" as ", StringComparison.Ordinal) is >= 0 and var at)
                (what, alias) = (one[..at].Trim(), RequireName(one[(at + 3)..].Trim()));
            bool file = InQuotesWhole(what);
            if (file ? what.Length == 2 : !Lexer.IsName(what)) throw new SyntaxException(how);
            sources.Add((file ? Unquoted(what) : what, alias, file));
        }
        // Files alone, with no `as`, are one table read from all of them. (Which files there are is found when the book
        // is calculated: a part that is none is said there.)
        if (sources.All(p => p.File && p.Alias == null))
            return new TableHead(name, string.Join(", ", sources.Select(p => p.What)), null, parts) { Except = except };
        if (sources is [{ File: false, Alias: null }]) return new TableHead(name, null, sources[0].What, parts);
        // Several sources of different shapes, each with a name (`from "web.log" as web, "db.csv" as db`): put one
        // under another, with the columns the table says for each (`col 時刻 = web.timestamp, db.日時`).
        // A table of the book is named by its own name when it says none (`from studio, uia, exec`, DESIGN.md §11.102); a
        // file is named with `as`.
        foreach (var (what, alias, file) in sources)
        {
            if (file && alias == null) throw new SyntaxException($"\"{what}\" has no name: write: table NAME from TABLE, TABLE, or \"FILE\" as NAME (a file has a name of its own; a table is named by its name)");
            var by = alias ?? what;
            if (parts.Any(p => p.Alias == by)) throw new SyntaxException($"'{by}' names two sources: each has a name of its own");
            parts.Add(new PartDecl(what, by, file, s));
        }
        return new TableHead(name, null, null, parts);
    }

    // join TABLE [as NAME] [on COLUMN | COLUMN = COLUMN, …]; `left join`, `full join` keep the rows that have none.
    static JoinDecl Join(string keyword, string rest, Statement s)
    {
        const string how = "write: join TABLE on COLUMN, or join TABLE on COLUMN = COLUMN_OF_TABLE (also `left join`, `full join`, and `join TABLE as NAME`)";
        var text = rest;
        if (keyword != "join")
        {
            if (text != "join" && !text.StartsWith("join ", StringComparison.Ordinal)) throw new SyntaxException($"after `{keyword}` comes `join`. {how}");
            text = text[4..].Trim();
        }
        int on = (" " + text + " ").IndexOf(" on ", StringComparison.Ordinal);
        var named = (on < 0 ? text : text[..on]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (named.Length is not (1 or 3) || named.Length == 3 && named[1] != "as") throw new SyntaxException(how);
        var pairs = new List<(string, string, bool)>();
        if (on >= 0)
        {
            foreach (var part in text[Math.Min(on + 2, text.Length)..].Split(','))
            {
                var sides = part.Split('=');
                if (sides.Length > 2 || sides.Any(side => side.Trim().Length == 0)) throw new SyntaxException(how);
                pairs.Add(sides.Length == 1 ? (RequireColumn(sides[0].Trim()), RequireColumn(sides[0].Trim()), true) : (RequireColumn(sides[0].Trim()), RequireName(sides[1].Trim()), false));
            }
        }
        return new JoinDecl(RequireName(named[0]), RequireName(named[^1]), keyword == "join" ? "inner" : keyword, pairs, s);
    }

    internal sealed record CompareHeadDecl(string Name, string From, JoinDecl With);

    /// <summary>The two columns a compare makes: how a row agrees, and in which columns it does not.</summary>
    public const string CompareState = "state", CompareDiffers = "differs";

    internal const string HowToCompare = "write: compare NAME from TABLE with TABLE on COLUMN (or `on COLUMN = COLUMN_OF_THE_OTHER`; several with commas between): each row of the first beside the one row of the other that holds the same there, and the rows of either that have none. Its columns `state` (same, differs, only in TABLE) and `differs` (which columns) say how they agree";

    // compare NAME from TABLE with TABLE [as NAME] on COLUMN | COLUMN = COLUMN, …
    static CompareHeadDecl CompareHead(string rest, Statement s)
    {
        var said = System.Text.RegularExpressions.Regex.Match(rest, @"^(\S+)\s+from\s+(\S+)\s+with\s+(\S.*)$");
        if (!said.Success) throw new SyntaxException(HowToCompare);
        string name = RequireName(said.Groups[1].Value), from = RequireName(said.Groups[2].Value);
        JoinDecl with;
        try { with = Join("join", said.Groups[3].Value.Trim(), s) with { Kind = "compare" }; }
        catch (SyntaxException wrong) when (wrong.Written == null) { throw new SyntaxException(HowToCompare); }
        if (with.On.Count == 0) throw new SyntaxException($"a compare says what the rows of the two are paired by, `on COLUMN`: an id, or what else names a row in both. {HowToCompare}");
        if (with.Alias == from) throw new SyntaxException($"the two tables of a compare are read by two names: compare {name} from {from} with {with.Table} as NAME on …, and the other's columns are NAME.COLUMN");
        return new CompareHeadDecl(name, from, with);
    }

    // `same 金額 = 入金額 within 1円` under a compare: see SameDecl.
    static SameDecl Same(TableDecl compare, string rest, Statement s)
    {
        const string how = "write: same COLUMN = COLUMN_OF_THE_OTHER (two columns of different names, held against each other), same COLUMN within 1円 (how far apart the two may be: a number of the column's unit, or a length of time, `within 3d`), or both: same amount = paid within 1円";
        var said = System.Text.RegularExpressions.Regex.Match(rest, @"^(.*?)(?:\s+within\s+(\S.*))?$");
        var sides = said.Groups[1].Value.Split('=');
        if (sides.Length > 2 || sides.Any(side => side.Trim().Length == 0)) throw new SyntaxException(how);
        string left = RequireName(sides[0].Trim()), right = sides.Length == 2 ? RequireName(sides[1].Trim()) : left;
        if (!said.Groups[2].Success)
        {
            if (sides.Length == 1) throw new SyntaxException($"columns of one name in both tables are held against each other without a word: `same {left}` says nothing more. {how}");
            return new SameDecl(left, right, null, null, s);
        }
        string within = said.Groups[2].Value.Trim(), other = $"{compare.Joins[0].Alias}.{right}";
        ExprParser.Parse(within);
        // (Where one of the two is empty they are near when both are: nothing is taken from an empty cell.)
        var near = ExprParser.Parse($"if({left} is empty or {other} is empty, {left} = {other}, {left} - {other} <= ({within}) and {other} - {left} <= ({within}))");
        return new SameDecl(left, right, near, within, s);
    }

    /// <summary>The name a column goes by in the source, which a pair or a pivot has it calculate for it (ColDecl.As): `ジョブ_開始`.</summary>
    internal static string Made(string maker, string name) => $"{Sayable(maker)}_{name}";

    // The column of a table its lines type a time, however its times are written (`: datetime`, `: datetime unixms`,
    // `: datetime "M/d/yyyy h:mm:ss tt"`): the first of them, the time a pair of the table goes by without a `time`
    // line, and the one its rows are told not to be in the order of (Workbook.TimesOutOfOrder).
    internal static string? TimeTyped(TableDecl of) =>
        of.Cols.FirstOrDefault(c => c.Formula == null && c.TypeText is { } type && (type == "datetime" || type.StartsWith("datetime ", StringComparison.Ordinal) || type.StartsWith("datetime\t", StringComparison.Ordinal)))?.Name;

    // The maker's name as a formula says a name: its own, of a pair or a pivot of the book. Of a table made of a
    // question within a formula (`sum(logs show count() where 分 >= 1 by 分 = 時刻.minute)`) the name is the question's
    // words, which no formula says: its letters and digits, and a number told by all of it (two questions of the same
    // letters are two tables). The question's condition is read by the names its keys go by among the rows (Renamed),
    // and with the words in it could not be read: the book fell over, opened anew. Random edits, number 1582.
    static string Sayable(string maker)
    {
        bool name = maker.Length > 0 && !char.IsDigit(maker[0]);
        foreach (char c in maker) if (!(char.IsLetterOrDigit(c) || c == '_')) { name = false; break; }
        if (name) return maker;
        uint told = 2166136261;
        foreach (char c in maker) told = (told ^ c) * 16777619;
        return $"asked_{System.Text.RegularExpressions.Regex.Replace(maker, @"[^\p{L}\p{Nd}]+", "_").Trim('_')}_{told:x8}";
    }

    /// <summary>The name a pair's source has a column of the row that ends a row of the pair by, after the pair's own (<see cref="Made"/>).</summary>
    internal static string EndColumn(string end, string column) => $"{end}_{column}";

    // A formula's text with some names said by others, where they stand alone (not in a text, not after a point, not as
    // the name of a function): what a pair or a pivot says of its source's rows by the names of its own columns.
    // A formula with some names said by others (Renamed), read; null: it says none of them. The names are put in by
    // their letters, and a name that is a word of the grammar too (a key `word`, `last`, `empty`) is put where the word
    // stands, `msg has word "x"`, `x is not empty`: what comes of that is no formula, and then the names that are such
    // words are left as they are written, the words they are there. (It was read with nothing to catch what it threw:
    // `max(T where a is not empty by (empty), count())` and the book could not be opened at all. Random edits, number
    // 1799; DESIGN.md §11.456.)
    static Formula? RenamedRead(Formula said, IReadOnlyDictionary<string, string> names)
    {
        for (int tried = 0; tried < 2; tried++)
        {
            string renamed = Renamed(said.Text, names);
            if (renamed == said.Text) return null;
            try { return ExprParser.Parse(renamed); }
            catch (SyntaxException) { names = names.Where(n => !ExprParser.Words.Contains(n.Key)).ToDictionary(n => n.Key, n => n.Value); }
        }
        return null;
    }

    static string Renamed(string text, IReadOnlyDictionary<string, string> names) => names.Count == 0 ? text
        : System.Text.RegularExpressions.Regex.Replace(text, @"""[^""]*""|`(?:[^`]|``)*`|(?<![\p{L}\p{Nd}_.])([\p{L}_][\p{L}\p{Nd}_]*)(?![\p{L}\p{Nd}_]|\s*\()",
            m => m.Groups[1].Success && names.TryGetValue(m.Groups[1].Value, out var other) ? other : m.Value);

    // `mark` under a table: by a condition, or rows named by their key.
    static MarkDecl Mark(string rest, Statement s)
    {
        if (rest == "at" || rest.StartsWith("at ", StringComparison.Ordinal))
        {
            // Rows that are named by their key: `mark at "設計"`. (A row of a file is named by the file and the line,
            // and at the margin of the book: it is that row in every table that reads the file, so it is said
            // once, of no table.)
            var named = SplitOutside(rest[2..], ',').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
            if (named.Count == 0) throw new SyntaxException("write: mark at \"KEY\", or mark where CONDITION (a row of a file is marked at the margin of the book: mark at \"FILE:LINE\")");
            foreach (var one in named)
            {
                if (LineOfFile().IsMatch(one) && !Lexer.IsTextMark(one[0]))
                    throw new SyntaxException($"'{one}' is a row of a file: it is marked at the margin of the book, not under a table (it is that row in every table that reads the file). Write `mark at \"{one}\"` on a line of its own, set at the margin");
                if (TextOf(one) == null)
                    throw new SyntaxException($"'{one}' names no row: under a table a row is named by its key in quotes (\"design\")");
            }
            return new MarkDecl(null, named, s);
        }
        // `mark where CONDITION`: the rows a condition holds for, said as every other condition of a table is.
        if (rest != "where" && !rest.StartsWith("where ", StringComparison.Ordinal))
            throw new SyntaxException("under a table: mark where CONDITION (mark where message has \"timeout\"), or mark at \"KEY\" (a name for one row, `mark NAME = first(TABLE where …)`, stands at the margin of the book)");
        rest = rest[5..].Trim();
        if (rest.Length == 0) throw new SyntaxException("write: mark where CONDITION (mark where message has \"timeout\")");
        return new MarkDecl(ExprParser.Parse(rest), [], s);
    }

    // `weekend Sat, Sun`, `weekend Fri, Sat`, `weekend Sun`, `weekend none`: the days said, Monday first, as they are kept
    // (two books that say the same days alike say the same thing). A day is written as `.weekday` gives it
    // (`時刻.weekday = "Sat"`): one spelling of a day in the whole book. DESIGN.md §11.320.
    static string Weekend(string rest)
    {
        const string how = "write the days of the week that are no working days, as .weekday names them: weekend Sat, Sun (Mon, Tue, Wed, Thu, Fri, Sat, Sun; `weekend none` for none)";
        if (rest.Trim() == "none") return "none";
        var days = rest.Split(',', StringSplitOptions.TrimEntries);
        if (days.Any(d => !Workbook.Weekdays.Contains(d))) throw new SyntaxException(how);
        var said = Workbook.Weekdays.Where(days.Contains).ToList();
        if (said.Count == 7) throw new SyntaxException("a week of no working days has no working day: " + how);
        return string.Join(", ", said);
    }

    static RowDecl Row(string rest, Statement s)
    {
        var parsed = Csv.Parse(rest);
        return new RowDecl(parsed.Count == 0 ? [] : [.. parsed[0].Select(f => f.Trim())], s);
    }

    // A formula whose windows (`prev`, `next`, `cumsum`, `runs`) count only the rows a condition holds of: ` where (…)` put
    // in each that has no `where` of its own, before its `by` or `sort`, as it is written.
    static readonly string[] Windows = ["prev", "next", "cumsum", "runs", "runStart", "runEnd", "changed", "rank"];
    internal static bool IsWindowName(string name) => Windows.Contains(name);
    internal static string WindowsOver(string formula, string condition)
    {
        var tokens = Lexer.Tokenize(formula);
        var put = new List<int>();
        for (int i = 0; i + 1 < tokens.Count; i++)
        {
            if (!WindowAt(tokens, i)) continue;
            int depth = 0, at = -1, j = i + 1;
            bool own = false;
            for (; j < tokens.Count; j++)
            {
                var t = tokens[j];
                if (t.Kind == Tok.Sym && t.Text is "(" or "[") depth++;
                else if (t.Kind == Tok.Sym && t.Text is ")" or "]") { if (--depth == 0) break; }
                else if (depth == 1 && t.Kind == Tok.Name && t.Text == "where") own = true;
                else if (depth == 1 && t.Kind == Tok.Name && (t.Text is "by" or "sort" || LastAt(tokens, j)) && at < 0) at = t.Start;
            }
            if (!own && j < tokens.Count) put.Add(at >= 0 ? at : tokens[j].Start);
        }
        var text = formula;
        foreach (int at in put.OrderDescending()) text = text[..at].TrimEnd() + $" where ({condition}) " + text[at..];
        return text;
    }

    // A formula whose windows count the rows of each group apart: ` by NAME, …` put in each that has no `by` of its own,
    // before its `sort`, as it is written. Of `rows 発信, 区間 = runs(時刻 gap 10min)`: the runs of each writer, not of
    // every row, where another writer's lines filled one's silences (DESIGN.md §11.114).
    internal static string WindowsWithin(string formula, IReadOnlyCollection<string> names)
    {
        if (names.Count == 0) return formula;
        var tokens = Lexer.Tokenize(formula);
        var put = new List<int>();
        for (int i = 0; i + 1 < tokens.Count; i++)
        {
            if (!WindowAt(tokens, i)) continue;
            int depth = 0, at = -1, j = i + 1;
            bool own = false;
            for (; j < tokens.Count; j++)
            {
                var t = tokens[j];
                if (t.Kind == Tok.Sym && t.Text is "(" or "[") depth++;
                else if (t.Kind == Tok.Sym && t.Text is ")" or "]") { if (--depth == 0) break; }
                else if (depth == 1 && t.Kind == Tok.Name && t.Text == "by") own = true;
                else if (depth == 1 && t.Kind == Tok.Name && (t.Text == "sort" || LastAt(tokens, j)) && at < 0) at = t.Start;
            }
            if (!own && j < tokens.Count) put.Add(at >= 0 ? at : tokens[j].Start);
        }
        var text = formula;
        foreach (int at in put.OrderDescending()) text = text[..at].TrimEnd() + $" by {string.Join(", ", names)} " + text[at..];
        return text;
    }

    // Whether a formula has a window (`prev`, `next`, `cumsum`, `runs`, `rank`, an aggregate of the `last` rows) in it.
    internal static bool HasWindow(string formula)
    {
        var tokens = Lexer.Tokenize(formula);
        for (int i = 0; i + 1 < tokens.Count; i++)
            if (WindowAt(tokens, i)) return true;
        return false;
    }

    // Whether a call that goes by the order of the rows begins at a token: one of the windows, or an aggregate with `last
    // N` in its own brackets (`avg(売上 sort 月 last 3)`, DESIGN.md §11.244).
    static bool WindowAt(List<Token> tokens, int i)
    {
        if (tokens[i].Kind != Tok.Name || i + 1 >= tokens.Count || tokens[i + 1] is not { Kind: Tok.Sym, Text: "(" }) return false;
        if (Windows.Contains(tokens[i].Text)) return true;
        if (!ExprParser.OfTheLast.Contains(tokens[i].Text)) return false;
        int depth = 0;
        for (int j = i + 1; j < tokens.Count; j++)
        {
            var t = tokens[j];
            if (t.Kind == Tok.Sym && t.Text is "(" or "[") depth++;
            else if (t.Kind == Tok.Sym && t.Text is ")" or "]") { if (--depth == 0) return false; }
            else if (depth == 1 && LastAt(tokens, j)) return true;
        }
        return false;
    }

    // Whether the `last` of `… last 3)` stands at a token, not a call of `last(…)`.
    static bool LastAt(List<Token> tokens, int j) =>
        tokens[j] is { Kind: Tok.Name, Text: "last" } && !(j + 1 < tokens.Count && tokens[j + 1] is { Kind: Tok.Sym, Text: "(" });

    // A `where` of a table, a pivot or a mark of rows: the condition, and at its end, as an aggregate's conditions end,
    // `around MOMENTS within 30s` (the rows about them: several moments, a column of times, the rows of a mark). It was a
    // line of its own under a table, and not to be said of a pivot or a mark of rows; `after`, `before`, `during`, `at`
    // ended the `where` there as everywhere. Soro-Lab r64, DESIGN.md §11.298.
    // Whether a formula is a condition, true or false of a row by what it says: a comparison, `has`, `starts`, `ends`, `in`,
    // `is empty`, `not`, `and`, `or`, `changed(…)`, `any(…)`, `all(…)`, words of time (`after 印`), `isWorkday(…)`.
    internal static bool IsCondition(Expr e) => e switch
    {
        BinaryExpr { Op: "=" or "!=" or "<" or ">" or "<=" or ">=" or "and" or "or" or "has" or "starts" or "ends" or "has word" } => true,
        UnaryExpr { Op: "not" } => true,
        CallExpr { IsAggregate: false, Name: "lineHas" or "after" or "before" or "during" or "around" or "at" or "isWorkday" or ExprParser.RowsFrom } => true,
        CallExpr { Name: "changed" or "any" or "all" or "none" } => true,
        _ => false,
    };

    static void Narrow(TableDecl table, string said, Statement s)
    {
        string? about = null;
        if (AroundAt(said) is int at && BeforeAround(said[..at], said[at..]) is { } narrowed)
        {
            about = said[(at + "around".Length)..].Trim();
            said = narrowed;
            // (Of a pair, its rows about the moments, as a table made from it keeps them: its `where` is asked of its rows.
            // DESIGN.md §11.439, §11.443.)
            if (table.Around != null) throw new SyntaxException("`around` is said once of a table: several moments with commas between, `where … around A.time, B.time within 30s`");
            if (about.Length == 0) throw new SyntaxException("write: where … around MOMENTS within 30s (the moments: a row, a time, a column of times of a table, `unended.began`, the rows of a mark; then `within 30s`, or `before 10s after 3min`; of rows, `within 3 rows`)");
        }
        if (said.Length > 0)
        {
            var condition = s.Read("formula", () => ExprParser.Parse(said));
            table.Where = table.Where is { } before ? ExprParser.Parse($"({before.Text}) and ({condition.Text})") : condition;
        }
        // (Read now, as `around` in a formula: what cannot be read is said at this line. DESIGN.md §11.350.)
        if (about != null) table.Around = (s.Read("around", () => ExprParser.Around("around " + about)), s);
        table.WhereLines.Add(s);
    }

    /// <summary>What a condition says before its `around`, without the word that goes on with it (`where around …`, `A and around …`). Null where the `around` is one part of the condition, and is read with it: after `or` and `not`, with an `or` before its `and`, which `and` binds closer than, and where the condition goes on after it.</summary>
    internal static string? BeforeAround(string before, string from) =>
        // (With `same K` after the window it is a condition of each row beside its own: read as a part of the condition too.
        // Not after so many rows, `within 3 rows same K`: there it is what the rows are counted among. DESIGN.md §11.409.)
        (WordAt(from, "or") ?? WordAt(from, "and")) != null || WordAt(from, "same") is int same && !System.Text.RegularExpressions.Regex.IsMatch(from[..same], @"\srows?\s*$") ? null
        : System.Text.RegularExpressions.Regex.Match(before, @"(?:^|\s)(where|and|or|not)\s*$") is not { Success: true } word ? before.Trim()
        : word.Groups[1].Value is "or" or "not" || word.Groups[1].Value == "and" && WordAt(before, "or") != null ? null : before[..word.Index].Trim();

    internal static int? AroundAt(string text) => WordAt(text, "around");

    // Where a word stands in a condition, outside brackets and quotes; null where it does not.
    static int? WordAt(string text, string word)
    {
        int depth = 0;
        char quoted = '\0';
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (Lexer.Step(ref quoted, ch)) continue;
            else if (ch is '(' or '[') depth++;
            else if (ch is ')' or ']') depth--;
            else if (depth == 0 && string.CompareOrdinal(text, i, word, 0, word.Length) == 0 && (i == 0 || char.IsWhiteSpace(text[i - 1]))
                && (i + word.Length == text.Length || char.IsWhiteSpace(text[i + word.Length])))
                return i;
        }
        return null;
    }

    // The parts of a text between a sign, where the sign stands outside quotes, parentheses and brackets.
    internal static List<string> SplitOutside(string text, char sign)
    {
        var parts = new List<string>();
        int depth = 0, from = 0;
        char quoted = '\0';
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (Lexer.Step(ref quoted, ch)) continue;
            else if (ch is '(' or '[') depth++;
            else if (ch is ')' or ']') depth--;
            else if (ch == sign && depth == 0) { parts.Add(text[from..i]); from = i + 1; }
        }
        parts.Add(text[from..]);
        return parts;
    }

    // col NAME | col NAME : TYPE | col NAME = EXPRESSION | col NAME = EXPRESSION : TYPE
    // In a table of several sources, what it is in each is said on lines under it (see BySource), and `col NAME?` is
    // empty in those that have no column of that name (DESIGN.md §11.122).
    static ColDecl Col(string rest, Statement s, string? note = null)
    {
        int k = 0;
        while (k < rest.Length && Lexer.IsNameChar(rest[k])) k++;
        var name = RequireName(rest[..k]);
        var tail = rest[k..].Trim();
        bool maybe = tail.StartsWith('?');
        if (maybe) tail = tail[1..].TrimStart();
        string? type = null;
        Formula? formula = null;
        // `col 長さ from "長さ(cm)" : cm`: the column the file names so, by a name a formula can write (a unit in its
        // name, a blank, a digit first). DESIGN.md §11.185.
        string? written = null;
        if (tail.StartsWith("from ", StringComparison.Ordinal) || tail.StartsWith("from\"", StringComparison.Ordinal))
        {
            const string how = "write: col NAME from \"THE NAME IN THE FILE\", and a type after it if it has one (col length from \"length(cm)\" : cm)";
            var rest1 = tail[4..].TrimStart();
            if (rest1.Length == 0 || !Lexer.IsTextMark(rest1[0])) throw new SyntaxException(how);
            var (text, end, wrong) = Lexer.ReadText(rest1, 0);
            if (wrong != null) throw new SyntaxException(wrong);
            if (string.IsNullOrWhiteSpace(text)) throw new SyntaxException(how);
            written = text.Trim();
            tail = rest1[end..].Trim();
            if (maybe) throw new SyntaxException("`?` is of a column some sources do not have; a column named `from` the file's own name is of one file");
            if (tail.StartsWith('=')) throw new SyntaxException($"a column is read from the file or calculated, not both: col {name} from \"{written}\", and its formula on a column of its own");
        }

        if (tail.StartsWith('='))
        {
            var expr = tail[1..];
            int colon = TypeColon(expr);
            if (colon >= 0)
            {
                type = expr[(colon + 1)..].Trim();
                expr = expr[..colon];
            }
            formula = ExprParser.Parse(expr.Trim());
        }
        else if (tail.StartsWith(':'))
        {
            type = tail[1..].Trim();
            // (`col 金額 : 円 = 数量 * 単価`: the type before the formula. It was "'円 = 数量 * 単価' is not a unit".)
            if (IndexOutsideQuotes(type, "=") is > 0 and var eq && type[(eq + 1)..].Trim().Length > 0 && type[eq - 1] is not ('<' or '>' or '!'))
                throw new SyntaxException($"a calculated column's type stands after its formula: col {name} = {type[(eq + 1)..].Trim()} : {type[..eq].Trim()}");
        }
        else if (tail.Length > 0)
        {
            throw new SyntaxException("write: col NAME : TYPE, or col NAME = EXPRESSION");
        }
        return new ColDecl(name, s) { TypeText = type, Formula = formula, Note = note, Maybe = maybe, Written = written };
    }

    // Where the type of a calculated column begins (`= 単価 * 数量 : 円`): a colon outside quotes and brackets that is not
    // in a time (`if(時刻 < 2026-12-02 15:08:38, …)`: the colon of 15:08 was taken for it, and the formula cut there, so
    // a time was refused under a table and taken in a question. DESIGN.md §11.111). -1: none.
    internal static int TypeColon(string expr)
    {
        char quoted = '\0';
        int depth = 0;
        for (int i = 0; i < expr.Length; i++)
        {
            char ch = expr[i];
            if (Lexer.Step(ref quoted, ch)) continue;
            else if (ch is '(' or '[') depth++;
            else if (ch is ')' or ']') depth--;
            else if (ch == ':' && depth == 0 && !(i > 0 && char.IsAsciiDigit(expr[i - 1]) && i + 1 < expr.Length && char.IsAsciiDigit(expr[i + 1]))) return i;
        }
        return -1;
    }

    // `check` for an error when it does not hold, `warn` for a warning: the word that begins the line says it, as every
    // other line does (DESIGN.md §11.99).
    static CheckDecl Check(string rest, Statement s, bool warn)
    {
        // A label first (DESIGN.md §11.88): `check "合計がファイルと合う" sum(…) = sum(…)`. No mark between: a formula never
        // goes on from a string with a name, a number, a date, a string or `(`. A string it does go on from (`"a" = x`,
        // `"a" - x`) begins the formula, as it always did.
        // A name before the label: `check omni無し "Omnivocal は一度も通っていない" count(…) = 0`, and a page says
        // `{{ check omni無し }}`. (The label was the only way to say which check: a sentence, written twice, letter
        // for letter. As §11.88 left it to be added when something would point at a check. DESIGN.md §11.166.)
        // A name alone, `check 残り無し count(残り) = 0`: what is shown is the name (§11.390, below).
        string? name = null;
        if (CheckName().Match(rest) is { Success: true } named && named.Groups[1].Value is not ("not" or "if"))
        {
            int open = named.Length - 1;
            if (Lexer.ReadText(rest, open) is { Wrong: null, End: var shut } && rest[shut..].TrimStart() is { Length: > 0 } then && Begins(then)) (name, rest) = (named.Groups[1].Value, rest[open..]);
        }
        // (`check 429の後も心拍 "…" all(…)`: a name that begins with a digit is no name, as of `value` and `mark`, and is
        // said of the name. It was read as the formula's first word, a number, and the label was said to be unexpected.
        // Soro-Lab r70, DESIGN.md §11.314.)
        else if (DigitName().Match(rest) is { Success: true } numbered && Lexer.ReadText(rest, numbered.Length - 1) is { Wrong: null, End: var shut } && rest[shut..].TrimStart() is { Length: > 0 } then && Begins(then))
            throw new SyntaxException($"'{numbered.Groups[1].Value}' is not a name: a name is letters (of any language), digits and _, not starting with a digit") { Written = numbered.Groups[1].Value };
        string? label = null;
        if (rest.Length > 0 && Lexer.IsTextMark(rest[0]) && Lexer.ReadText(rest, 0) is { Wrong: null, Text: { } said, End: var close })
        {
            var after = rest[close..].TrimStart();
            if (after.Length > 0 && Begins(after))
            {
                label = said.Trim();
                if (label.Length == 0) throw new SyntaxException("a check's label says what must hold: write it between the quotes, or leave them out");
                rest = after;
            }
        }
        if (label != null || NameAlone(rest) is not var (alone, formula)) return new CheckDecl(ExprParser.Parse(rest), warn, s, label, name);
        return new CheckDecl(ExprParser.Parse(formula), warn, s, null, alone);
    }

    /// <summary>
    /// The name of a check without a label and the formula after it, `残り無し` and `count(残り) = 0`. What reads as a
    /// formula whole is one (`check 件数 - 1 = 0`, `check 合計(…) = 3`): two names, or a name and a number, stand side by
    /// side in none, so a name before what begins a formula is the check's. Null: no name stands there. The label, the
    /// name and the sentence of the page said one thing three times over. Soro-Lab r100, DESIGN.md §11.390.
    /// </summary>
    public static (string Name, string Formula)? NameAlone(string rest)
    {
        if (NameThenMore().Match(rest) is not { Success: true } m || m.Groups[1].Value == "if" || ExprParser.Words.Contains(m.Groups[1].Value)) return null;
        string then = rest[m.Length..];
        Token first;
        try { first = Lexer.Tokenize(then)[0]; }
        catch (SyntaxException) { return null; }
        // (A word that goes on from a name, `重さ in (…)`, `x is empty`, begins no formula; `not`, `any`, `all` do.)
        if (first.Kind is Tok.Sym or Tok.End || first.Kind == Tok.Name && (ExprParser.GoesOn.Contains(first.Text)
            || first.Text is "in" or "is" or "starts" or "ends" or "line" or "after" or "before" or "during" or "at" or "around" or "within")) return null;
        try { ExprParser.Parse(rest); return null; }
        catch (SyntaxException) { }
        // (A label with no formula after it, `check 残り無し "残りは無い"`: a text alone is no claim, and that is what is wrong.)
        if (first.Kind == Tok.String && Lexer.ReadText(then, 0) is { Wrong: null, End: var shut } && then[shut..].Trim().Length == 0) return null;
        return (m.Groups[1].Value, then);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^([\p{L}_][\p{L}\p{Nd}_]*)\s+(?=\S)")]
    private static partial System.Text.RegularExpressions.Regex NameThenMore();

    // `check NAME "…`: a name, and the quote that opens its label.
    [System.Text.RegularExpressions.GeneratedRegex(@"^([\p{L}_][\p{L}\p{Nd}_]*)\s+[""`]")]
    private static partial System.Text.RegularExpressions.Regex CheckName();

    // `check 429の後 "…`: what would be a name but for its first letter, a digit, and the quote of a label after it.
    [System.Text.RegularExpressions.GeneratedRegex(@"^(\p{Nd}[\p{L}\p{Nd}_]*\p{L}[\p{L}\p{Nd}_]*)\s+[""`]")]
    private static partial System.Text.RegularExpressions.Regex DigitName();

    // Whether a formula begins here and does not go on from what stood before it.
    static bool Begins(string text)
    {
        Token first;
        try { first = Lexer.Tokenize(text)[0]; }
        catch (SyntaxException) { return true; }   // (Not a formula at all: said so of the formula, not of the label.)
        return first.Kind switch
        {
            Tok.Name => !ExprParser.GoesOn.Contains(first.Text),
            Tok.Sym => first.Text == "(",
            Tok.End => false,
            _ => true,
        };
    }

    /// <summary>
    /// The texts (`about` blocks) of a book's lines as <see cref="Parse"/> finds them: the line that opens each and the
    /// last of its lines (from 0).
    /// </summary>
    public static List<(int Open, int Last)> Texts(string[] lines)
    {
        var found = new List<(int, int)>();
        for (int i = 0; i < lines.Length; i++)
        {
            if (!IsText(lines[i])) continue;
            int last = TextEnd(lines, i);
            found.Add((i, last));
            i = last;
        }
        return found;
    }

    /// <summary>Of each line of a book, whether it is of a text (its `about` line, or one under it).</summary>
    public static bool[] InText(string[] lines)
    {
        var inText = new bool[lines.Length];
        foreach (var (open, last) in Texts(lines))
            for (int i = open; i <= last; i++) inText[i] = true;
        return inText;
    }

    /// <summary>What `NAME "WORDS"` after the word of a block says: see <see cref="Named"/>.</summary>
    internal sealed record NamedHead(string Name, string? Words, string After);
    /// <summary>What the head of a page says: see <see cref="PageHead"/>.</summary>
    internal sealed record PageSaid(string Name, string? Title, bool Sources, bool Evidence);

    /// <summary>The name a line `page NAME …` gives its page; null of `about`.</summary>
    public static string? TextName(string line)
    {
        var head = StripComment(line.Split('\n')[0]).Trim();
        if (!head.StartsWith("page ", StringComparison.Ordinal)) return null;
        var rest = head[5..].Trim();
        int end = 0;
        while (end < rest.Length && !char.IsWhiteSpace(rest[end]) && rest[end] is not ('"' or '`')) end++;
        return rest[..end];
    }

    /// <summary>
    /// `NAME` or `NAME "WORDS"` after the word of a block that is asked for by a name and shown by words (`test`,
    /// `scenario`, `page`): the name, the words (null: none said), and what follows them. DESIGN.md §11.491.
    /// </summary>
    internal static NamedHead Named(string rest, string word, string words, string whatTheyAre, string under)
    {
        rest = rest.Trim();
        int end = 0;
        while (end < rest.Length && !char.IsWhiteSpace(rest[end]) && rest[end] is not ('"' or '`')) end++;
        string name = rest[..end], after = rest[end..].TrimStart();
        string how = $"a {word} has a name: {word} NAME, or {word} NAME \"{words}\" ({whatTheyAre}), and {under}";
        if (name.Length == 0) throw new SyntaxException(how);
        if (!Lexer.IsName(name)) throw new SyntaxException($"'{name}' is not a name (letters of any language, digits and _, not starting with a digit): {how}") { Written = name };
        if (after.Length == 0 || after[0] is not ('"' or '`')) return new(name, null, after);
        char quoted = '\0';
        int close = 0;
        for (; close < after.Length; close++)
            if (!Lexer.Step(ref quoted, after[close]) && close > 0) break;
        if (quoted != '\0') throw new SyntaxException($"the quotes of {words.ToLowerInvariant() switch { "label" => "the label", "title" => "the title", _ => "the words" }} are not closed: {word} {name} \"{words}\"");
        string said = TextOf(after[..close]) ?? "";
        if (said.Trim().Length == 0) throw new SyntaxException($"the quotes after the name hold {whatTheyAre}: {word} {name} \"{words}\" (or the name alone)");
        return new(name, said, after[close..].Trim());
    }

    /// <summary>
    /// The head of a page, `page NAME`, `page NAME "TITLE"`, each with `attach sources, evidence` after it: what is
    /// written out with the page, said where the page is (not by who writes it out). DESIGN.md §11.491.
    /// </summary>
    internal static PageSaid PageHead(string line)
    {
        var head = StripComment(line.Split('\n')[0]).Trim();
        var (name, title, after) = Named(head[4..], "page", "TITLE", "what its tab is called", "under it, indented, the page in Markdown");
        const string how = "what is written out with a page stands after `attach`: page NAME attach sources (a footnote of what each number was worked out from), page NAME attach evidence (the rows it rests on, after it), or both, page NAME attach sources, evidence";
        if (after.Length == 0) return new(name, title, false, false);
        if (after != "attach" && !after.StartsWith("attach ", StringComparison.Ordinal))
            throw new SyntaxException($"after a page's name stands its title in quotes: page {name} {Lexer.Literal(title == null ? after : title + " " + after)}; {how}");
        var said = after[6..].Split(',').Select(a => a.Trim()).ToList();
        if (said.Any(a => a is not ("sources" or "evidence")) || said.Distinct().Count() != said.Count) throw new SyntaxException(how);
        return new(name, title, said.Contains("sources"), said.Contains("evidence"));
    }

    // The text under a line `about` or `page NAME`: its lines, indented two spaces further than it, without those two spaces
    // and its indent. A line of Markdown indented further keeps what is more (a list in a list, a block of code).
    static TextDecl Text(Statement s)
    {
        var lines = s.Text.Split('\n');
        int indent = IndentOf(lines[0]) + 2;
        string word = TextName(lines[0]) is { } name ? $"page {name}" : "about";
        if (lines.Length == 1) throw new SyntaxException($"`{word}` says nothing: write {(word == "about" ? "the text" : "the page")} in Markdown on the lines under it, indented two spaces further");
        var text = new List<string>();
        for (int i = 1; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (line.Trim().Length == 0) { text.Add(""); continue; }
            if (IndentOf(line) < indent) throw new SyntaxException($"this line of the text is indented {IndentOf(line)} spaces: a text is indented two spaces further than its `{word.Split(' ')[0]}` line ({indent} spaces)", i);
            text.Add(line[indent..]);
        }
        return new TextDecl(string.Join("\n", text).Trim('\n'), s);
    }

    // `zone +09:00`, `zone Z`: the zone of the times written without one, as a time writes it.
    static string Zone(string text)
    {
        var zone = text.Trim();
        if (zone is "Z" or "z") return "Z";
        // (`zone local`: this machine's, as it is now: the clock the logs of this machine were written by.)
        if (zone == "local") { var o = TimeZoneInfo.Local.GetUtcOffset(DateTime.Now); return $"{(o < TimeSpan.Zero ? "-" : "+")}{o:hh\\:mm}"; }
        if (!ZoneOffset().IsMatch(zone)) throw new SyntaxException("write the zone as a time writes it: zone +09:00 (or zone Z; zone local for this machine's)");
        return zone;
    }

    static List<string> Names(string text) => [.. text.Split(',').Select(n => RequireColumn(n.Trim()))];

    // `show 金*, 数量`: names, or patterns where * stands for any letters. (A list, read whole before a table takes it.)
    static List<string> NamesOrPatterns(string text) => [.. text.Split(',').Select(n => n.Trim()).Select(n => n.Contains('*') && !n.Any(char.IsWhiteSpace) ? n : RequireColumn(n))];

    // The name of a column: a name, or of a joined table's column whose name was taken, the table's name and its own (顧客.名前).
    /// <summary>
    /// The columns a question's aggregates are put in order by, as formulas (`sort: 時刻.date` of the table each goes
    /// over), which the book is to make when it is read for that question: see SortColumns. Null: none.
    /// </summary>
    public static readonly AsyncLocal<IReadOnlyList<(string Table, string Sort)>?> Also = new();

    static bool Sorting(string text) => text.Contains("sort", StringComparison.Ordinal) || text.Contains("largest", StringComparison.Ordinal) || text.Contains("smallest", StringComparison.Ordinal) || text.Contains("by", StringComparison.Ordinal) || text.Contains("same", StringComparison.Ordinal);

    // Of the aggregates in a formula that put their rows in order by a formula (`sort: …`), the table each goes over:
    // one named in it (`first(T …)`), else the one the formula is of: `over` of an aggregate, `along` of a window (of a
    // pivot's column, the rows it is made of and its own rows).
    static void SortsOf(Expr? e, string? over, string? along, Func<string, bool> isTable, Action<string, string> need)
    {
        switch (e)
        {
            case CallExpr c:
            {
                var rows = c.IsWindow ? along : over;
                if (c.IsAggregate && c.Arg is PathExpr { Segs: [NameSeg named, ..] } && isTable(named.Name)) rows = named.Name;
                // (The table it names within what it works on, `sum(T.桁 * if(rank(sort 値 * -1) <= 3, 1, 0))`, or, working
                // on none, in its condition: as the calculation reads it, Workbook.TableNamedIn. A window in there had no
                // table to have its column under, and was "no column '値 * -1' to sort by". DESIGN.md §11.451.)
                else if (c.IsAggregate && (NamedIn(c.Arg, isTable) ?? (rows == null ? NamedIn(c.Where, isTable) : null)) is { } within) rows = within;
                if (c.Sort is { } sort && sort.StartsWith(SortedBy, StringComparison.Ordinal) && rows != null) need(rows, sort);
                // (A key of `by` that is a formula, `by: …`: of the rows gone over, and of the row that asks, which is of
                // the table the formula stands along: of a window the same rows; of an aggregate the table of its column,
                // of a pivot's column the pivot, of one within another's `where` the other's rows. Where no row asks,
                // none: `by` is refused there, SR212. DESIGN.md §11.356.)
                foreach (var key in c.By)
                    if (key.StartsWith(KeyedBy, StringComparison.Ordinal))
                    {
                        if (rows != null) need(rows, key);
                        if (along != null && along != rows) need(along, key);
                    }
                var inside = c.IsAggregate ? rows : over;
                SortsOf(c.Arg, inside, c.IsAggregate ? rows : along, isTable, need);
                SortsOf(c.Where, inside, c.IsAggregate ? rows : along, isTable, need);
                SortsOf(c.Last, over, along, isTable, need);
                foreach (var a in c.Args) SortsOf(a, over, along, isTable, need);
                break;
            }
            case UnaryExpr u: SortsOf(u.Operand, over, along, isTable, need); break;
            case BinaryExpr b: SortsOf(b.Left, over, along, isTable, need); SortsOf(b.Right, over, along, isTable, need); break;
            case MemberExpr m:
                // (`by find(…) of last(失敗)`: the formula, of that row.)
                foreach (var key in m.Names) if (key.StartsWith(KeyedBy, StringComparison.Ordinal) && over != null) need(over, key);
                SortsOf(m.Of, over, along, isTable, need);
                break;
            // (`by find(…) of 最後の失敗`: the formula, of each row gone over and of the row named, which are of one table.
            // ExprParser.AlikeRow.)
            case PathExpr p:
                foreach (var seg in p.Segs) if (seg is NameSeg { Name: var key } && key.StartsWith(KeyedBy, StringComparison.Ordinal) && over != null) need(over, key);
                break;
        }
    }

    // The table named, with a column of it, in what an aggregate works on or in its condition: Workbook.TableNamedIn, as
    // it is read before the book has tables (a column of the row called as a table is, is not told apart here: the
    // column made for nothing is not shown, and the calculation reads the name its own way).
    static string? NamedIn(Expr? e, Func<string, bool> isTable) => e switch
    {
        PathExpr { Segs: [NameSeg head, NameSeg, ..] } => isTable(head.Name) ? head.Name : null,
        UnaryExpr u => NamedIn(u.Operand, isTable),
        MemberExpr m => NamedIn(m.Of, isTable),
        BinaryExpr b => NamedIn(b.Left, isTable) ?? NamedIn(b.Right, isTable),
        CallExpr { OfTable: { } of } when isTable(of) => of,
        CallExpr c when !c.IsWindow && (c.IsAggregate || c.Where != null) => null,
        CallExpr c => c.Args.Select(a => NamedIn(a, isTable)).FirstOrDefault(n => n != null) ?? NamedIn(c.Arg, isTable),
        _ => null,
    };

    /// <summary>
    /// Of a question (or a text's quote), the aggregates in it put in order by a formula, and the table each goes over: a
    /// question of rows, `T where … sort …`, is of T. Each aggregate is read on its own, its brackets whole.
    /// </summary>
    public static List<(string Table, string Sort)> SortsAsked(string question, BookDecl book)
    {
        var found = new List<(string, string)>();
        if (!Sorting(question)) return found;
        // (The questions of groups in it, each a table by its own words, made with the columns it is put in order by:
        // `largest(T show n = count() by K, n * 2)`. DESIGN.md §11.405.)
        var groups = GroupsIn(question);
        bool IsTable(string n) => book.Tables.Any(t => t.Name == n) || groups.Any(g => g.Text == n);
        string? asked = System.Text.RegularExpressions.Regex.Match(question.Trim(), @"^([\p{L}_][\p{L}\p{Nd}_]*)\s") is { Success: true } head && IsTable(head.Groups[1].Value) ? head.Groups[1].Value : null;
        string? over = asked != null && book.Tables.First(t => t.Name == asked) is { IsPivot: true, SourceTable: { } under } ? under : asked;
        foreach (var f in CallsIn(question, Sorting))
            SortsOf(f.Root, over, asked, IsTable, (t, s) => { if (!found.Contains((t, s))) found.Add((t, s)); });
        return found;
    }

    // The outermost calls written in a question or a quote, each read on its own, its brackets whole (one inside it is
    // read with it), of those worth reading. One that cannot be read is left out: what reads the question says it.
    static IEnumerable<Formula> CallsIn(string question, Func<string, bool> worth)
    {
        int covered = -1;
        foreach (System.Text.RegularExpressions.Match call in System.Text.RegularExpressions.Regex.Matches(question, @"(?<![\p{L}\p{Nd}_.])[\p{L}_][\p{L}\p{Nd}_]*\("))
        {
            if (call.Index <= covered) continue;
            int depth = 0, close = -1;
            char quoted = '\0';
            for (int i = call.Index + call.Length - 1; i < question.Length && close < 0; i++)
                if (Lexer.Step(ref quoted, question[i])) continue;
                else if (question[i] == '(') depth++;
                else if (question[i] == ')' && --depth == 0) close = i;
            if (close < 0) continue;
            covered = close;
            string said = question[call.Index..(close + 1)];
            if (!worth(said)) continue;
            Formula f;
            try { f = ExprParser.Parse(said); }
            catch (SyntaxException) { continue; }
            yield return f;
        }
    }

    // Whether a text may hold an aggregate over the groups of a table, `max(T by K, count())`, `all(T where … by K, …)`: looked at before it is read.
    static bool HoldsGroups(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, @"[\p{L}\p{Nd}_]\(\s*[\p{L}_][\p{L}\p{Nd}_]*\s(?:.*\s)?by\b");

    /// <summary>The groups the aggregates of a question (or a quote) go over, `max(T by K, count()) * 2`; of a question of groups that runs by steps, asked alone, its own.</summary>
    public static List<GroupsAsked> GroupsIn(string question)
    {
        if (EveryAsked(question) && Workbook.StepsAsked(question) is { } steps)
        {
            try { return [Workbook.GroupsWithin("count", steps)]; }
            catch (SyntaxException) { return []; }
        }
        return HoldsGroups(question) ? [.. CallsIn(question, HoldsGroups).SelectMany(f => f.Groups).DistinctBy(g => g.Text)] : [];
    }

    /// <summary>What a key of a question of groups says, and the steps its groups run by (`日 = 時刻.date every day`): null, by none.</summary>
    internal static (string Key, string? Every) EveryOf(string key) =>
        EveryStep().Match(key) is { Success: true } m ? (key[..m.Index].TrimEnd(), m.Groups[1].Value) : (key, null);

    // A question of groups that runs by steps, asked alone, `T show count() by 日 = 時刻.date every day`: answered of the
    // pivot it is, as one within an aggregate is, so that the steps are run in one place. DESIGN.md §11.405.
    // (Or one whose `having` may ask of each group as a row among rows, `having after M`, `having cumsum(n) > 4`:
    // whether it does is told as it is read, Workbook.StepsAsked. DESIGN.md §11.453.)
    static bool EveryAsked(string question) =>
        System.Text.RegularExpressions.Regex.IsMatch(question, @"^\s*[\p{L}_][\p{L}\p{Nd}_]*\s.*\bby\s.*\s(every|having)\s");

    /// <summary>The questions of groups a question asked of the book goes over, which the book is to make as it is read for it (as <see cref="Also"/>). Null: none.</summary>
    public static readonly AsyncLocal<IReadOnlyList<GroupsAsked>?> AlsoGroups = new();

    /// <summary>
    /// What the name of a column a `sort` works out begins with: `sort count() desc` sorts by the column `sort: count()`.
    /// No formula can write it (a name has no colon), and it is not shown.
    /// </summary>
    public const string SortedBy = "sort: ";

    /// <summary>
    /// What the name of a column a `by` of an aggregate or a window works out begins with: `count(T where … by
    /// find(内容, "id={}"))` matches by the column `by: find(内容, "id={}")`. Not shown. DESIGN.md §11.356.
    /// </summary>
    public const string KeyedBy = "by: ";

    /// <summary>
    /// The name of the column of a pivot that holds when each of its rows began (the time of the first of the rows it is
    /// made of): what its rows are told in time by. No formula can write it, and it is not shown. DESIGN.md §11.453.
    /// </summary>
    public const string RowsBegan = "time: began";

    /// <summary>Whether a column is one the book works out for a formula after `sort` or `by` (`sort: …`, `by: …`), or for the times of a pivot's rows: not shown, not said.</summary>
    public static bool Worked(string name) => name.StartsWith(SortedBy, StringComparison.Ordinal) || name.StartsWith(KeyedBy, StringComparison.Ordinal) || name == RowsBegan;

    /// <summary>A column's name as it is written: of one the book works out, its formula (`by: len(名前)` is `len(名前)`).</summary>
    public static string Said(string name) =>
        name.StartsWith(SortedBy, StringComparison.Ordinal) ? name[SortedBy.Length..] : name.StartsWith(KeyedBy, StringComparison.Ordinal) ? name[KeyedBy.Length..] : name;

    // The parts of a `sort` line, by the commas outside brackets (`sort percentile(ms, 90) desc, 発信`).
    static List<string> SortParts(string text)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '"') quoted = !quoted;
            else if (quoted) continue;
            else if (c is '(' or '[') depth++;
            else if (c is ')' or ']') depth--;
            else if (c == ',' && depth == 0) { parts.Add(text[start..i].Trim()); start = i + 1; }
        }
        parts.Add(text[start..].Trim());
        return parts;
    }

    // Whether a key of `rows`, `across` (or a `sort`) is a formula, and not a name: a name alone, or two with a point between
    // (a joined table's column, or a formula, told once the book is read: SortColumns).
    static bool KeyFormula(string one) => !(one.Split('.') is { Length: <= 2 } parts && parts.All(Lexer.IsName)) && one.IndexOfAny([' ', '.', '(', '[', '"', '-', '*', '/', '>', '<', '=', '?']) >= 0;

    static bool Runs(string item) => System.Text.RegularExpressions.Regex.IsMatch(item, @"^\s*runs\s*\(");

    /// <summary>The name of a key, or of a thing asked, that is written without one: of `時刻.date`, `date`; of `count()`, `count`; of `max(ms)`, `max_ms`. As it is, or with `_` after it where the name is taken.</summary>
    internal static string NameOf(string item, HashSet<string> taken)
    {
        // (`by 実行.jobId`: jobId, the name a book gives it too, `rows jobId = 実行.jobId`. DESIGN.md §11.108.)
        // (Runs without a name are `run`: `runs_時刻_gap_usual` headed the answer. Soro-Lab r56.)
        string name = System.Text.RegularExpressions.Regex.Match(item.Trim(), @"^(?:[\p{L}_][\p{L}\p{Nd}_]*\.)+([\p{L}_][\p{L}\p{Nd}_]*)$") is { Success: true } path ? path.Groups[1].Value
            : Runs(item) ? "run"
            : System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(item, @"[^\p{L}\p{Nd}_]+", "_"), "^_+|_+$", "") is { Length: > 0 } made ? made : "value";
        if (char.IsDigit(name[0])) name = "v" + name;
        while (taken.Contains(name)) name += "_";
        return name;
    }

    static string RequireColumn(string name)
    {
        var parts = name.Split('.');
        if (parts.Length == 2 && parts.All(Lexer.IsName)) return name;
        return RequireName(name);
    }

    // `unit 円`, `unit 人月 = 20人日`, `unit ノット = 1852m/h`: the name, and how many of another unit one of it is.
    static UnitDecl UnitOf(string rest, Statement s)
    {
        const string how = "write: unit NAME (a unit of the book's own: unit 円, unit 人日), or with how many of another one of it is: unit 人月 = 20人日";
        int eq = rest.IndexOf('=');
        string name = (eq < 0 ? rest : rest[..eq]).Trim();
        if (name.Length == 0) throw new SyntaxException(how);
        if (name.Contains('/') || name.Contains('·'))
            throw new SyntaxException($"'{name}' is made of units, and is said by saying each: {string.Join(", ", name.Split('/', '·').Select(p => $"unit {p.Trim()}"))} (円/人日 is then written as it is)") { Written = name };
        if (!Lexer.IsName(name)) throw new SyntaxException($"'{name}' is not a unit's name: letters (of any language), digits and _, not starting with a digit. {how}") { Written = name };
        if (char.IsAsciiDigit(name[^1])) throw new SyntaxException($"'{name}' ends in a digit, which after a unit is its power (m2 is m²): a unit's name ends in a letter") { Written = name };
        if (ExprParser.IsReserved(name)) throw new SyntaxException($"'{name}' is a word of a formula, not a unit") { Written = name };
        if (Workbook.UnitKnown(name)) throw new SyntaxException($"'{name}' is a unit Soro knows (the SI's units with their prefixes, the litre, the words of time s, ms, min, h, d): it is written without a line") { Written = name };
        // (`unit 万円`: in a number 万 is ten thousand, and `450万円` is 4,500,000 円 whatever a unit is called. A unit of
        // that name is those ten thousand, or `450万円` and a column `: 万円` are two things. DESIGN.md §11.506.)
        decimal? many = name.Length > 1 ? name[0] switch { '万' => 10_000m, '億' => 100_000_000m, '兆' => 1_000_000_000_000m, _ => null } : null;
        string Many() => $"in a number {name[0]} is {many:#,0} (450{name} is 450 × {many:#,0} {name[1..]}): a unit '{name}' is as many of them, unit {name} = {many:0}{name[1..]}";
        if (eq < 0) return many == null ? new UnitDecl(name, s) : throw new SyntaxException(Many()) { Written = name };
        string said = rest[(eq + 1)..].Trim();
        var tokens = Lexer.Tokenize(said);
        if (tokens is not [{ } one, { Kind: Tok.End }] || one.Kind is not (Tok.Number or Tok.Span) || one.Percent
            || one.Kind == Tok.Number && one.Unit is null or { IsNone: true })
            throw new SyntaxException($"after `=`, how many of another unit one {name} is, a number with its unit: unit {name} = 20人日, unit {name} = 0.5h");
        // (A length of time, 0.5h: so many seconds.)
        var (times, of) = one.Kind == Tok.Span ? (one.Number, Unit.Of("s")) : (one.Number, one.Unit!);
        if (times <= 0) throw new SyntaxException($"one {name} is more than nothing of another unit: unit {name} = 20人日");
        if (of.Parts.Any(p => p.Name == name)) throw new SyntaxException($"'{name}' is said by itself: after `=`, another unit, unit {name} = 20人日");
        if (many != null && (times != many || of.ToString() != name[1..])) throw new SyntaxException(Many()) { Written = name };
        return new UnitDecl(name, s, times, of);
    }

    static string RequireName(string name)
    {
        // (Letters of any language. And what to write for a column a file names so: DESIGN.md §11.185.)
        if (!Lexer.IsName(name)) throw new SyntaxException($"'{name}' is not a name: a name is letters (of any language), digits and _, not starting with a digit"
            + (name.Length > 0 && !name.Contains(',') ? $". A column the file names so is given one under its table: col NAME from {Lexer.Literal(name)}" : "")) { Written = name };
        return name;
    }

    static string StripComment(string line)
    {
        int at = IndexOutsideQuotes(line, "//");
        return at < 0 ? line : line[..at];
    }

    internal static int IndexOutsideQuotes(string text, string what)
    {
        char quoted = '\0';
        for (int i = 0; i < text.Length; i++)
        {
            if (!Lexer.Step(ref quoted, text[i]) && string.CompareOrdinal(text, i, what, 0, what.Length) == 0) return i;
        }
        return -1;
    }

    // (`= formula`, not `==`: what a source of a table of several is said to be.)
    static bool IsAssigned(string rest) => rest.StartsWith('=') && !rest.StartsWith("==", StringComparison.Ordinal);

    // (The patterns a statement is tried against each time the book is read: made once.)
    [System.Text.RegularExpressions.GeneratedRegex(@"\s+every\s+(day|week|month|\d+(?:\.\d+)?(?:ms|s|min|h|d)?)\s*$")]
    private static partial System.Text.RegularExpressions.Regex EveryStep();

    // `web = ts`, `robot, oidc = 本文 ?? 内容`: the sources, and the formula, of a line `of …` under a column.
    [System.Text.RegularExpressions.GeneratedRegex(@"^((?:[\p{L}_][\p{L}\p{Nd}_]*\s*,\s*)*[\p{L}_][\p{L}\p{Nd}_]*)\s*=(?!=)(.*)$")]
    private static partial System.Text.RegularExpressions.Regex OfSources();

    [System.Text.RegularExpressions.GeneratedRegex(@":\d+$")]
    private static partial System.Text.RegularExpressions.Regex LineOfFile();

    // `mark NAME = TABLE where CONDITION` at the margin: the rows of a table a condition keeps, by a name.
    [System.Text.RegularExpressions.GeneratedRegex(@"^([\p{L}_][\p{L}\p{Nd}_]*)\s*=\s*([\p{L}_][\p{L}\p{Nd}_]*)\s+where\s+(\S.*)$")]
    private static partial System.Text.RegularExpressions.Regex MarkedRows();

    // `mark NAME = FORMULA` at the margin: a row by a name.
    [System.Text.RegularExpressions.GeneratedRegex(@"^([\p{L}_][\p{L}\p{Nd}_]*)\s*=(?!=)(.+)$")]
    private static partial System.Text.RegularExpressions.Regex NamedMark();

    // `mark NAME at FILE:LINE`: a name written where it is not taken (see the margin's `mark`).
    [System.Text.RegularExpressions.GeneratedRegex(@"^([\p{L}_][\p{L}\p{Nd}_]*)\s+at\s+(\S.*)$")]
    private static partial System.Text.RegularExpressions.Regex MarkNamedAt();

    [System.Text.RegularExpressions.GeneratedRegex(@"^fileDate\(\s*\)$")]
    private static partial System.Text.RegularExpressions.Regex FileDateCall();

    [System.Text.RegularExpressions.GeneratedRegex(@"^[+-]\d{2}:\d{2}$")]
    private static partial System.Text.RegularExpressions.Regex ZoneOffset();
}
