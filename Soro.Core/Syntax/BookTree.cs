namespace Soro.Syntax;

/// <summary>
/// A version of a book's text, read: its statements in their order, each where it stands (the red of Roslyn's
/// red-green trees), and the declarations read from them. Made from the version before, each statement whose text is
/// the same is that one, with what it was read as: only the statements that changed are read again, and nothing that
/// is read knows where it stands (DESIGN.md §11).
/// </summary>
public sealed class BookTree
{
    readonly Dictionary<Statement, int> _lines;
    readonly List<(Statement At, int Inner, Diagnostic Said)> _said;
    IReadOnlyList<Diagnostic>? _diagnostics;

    internal BookTree(string text, List<Statement> statements, Dictionary<Statement, int> lines, BookDecl book, List<(Statement, int, Diagnostic)> said, LetGo letGo)
    {
        LetGo = letGo;
        Text = text;
        Statements = statements;
        _lines = lines;
        Book = book;
        _said = said;
    }

    // The statements the versions before let go, of this tree's line of versions: shared by those read from it.
    internal LetGo LetGo { get; }

    /// <summary>The text of the book.</summary>
    public string Text { get; }

    /// <summary>The statements of the book, in order: a line (without its comment), or a text with its fence lines. An empty line, or a comment, is none.</summary>
    public IReadOnlyList<Statement> Statements { get; }

    /// <summary>What the book declares.</summary>
    public BookDecl Book { get; }

    /// <summary>The book's text read again, from this version: each statement that is the same is kept.</summary>
    public static BookTree Parse(string text, BookTree? previous = null, OpenBook? open = null) => BookParser.Read(text, previous, open);

    /// <summary>The line (from 1) where a statement stands in this version of the book; 0 when it is not in it (one of a book it uses, too).</summary>
    public int LineOf(Statement? at) => at != null && _lines.TryGetValue(at, out int line) ? line : 0;

    /// <summary>Of a statement written over several lines (a bracket open at the end of its line: DESIGN.md §11.493), how many lines it has after its first; 0 of any other.</summary>
    public int MoreLines(Statement? at) => at == null ? 0 : More.TryGetValue(at, out int own) ? own : UsedAt(at) is var (_, path, _) && Used[path].More.TryGetValue(at, out int theirs) ? theirs : 0;

    internal IReadOnlyDictionary<Statement, int> More { get; init; } = new Dictionary<Statement, int>();

    /// <summary>Whether a statement is of this version of the book.</summary>
    public bool Holds(Statement at) => _lines.ContainsKey(at);

    /// <summary>The books this one uses (`use "…"`), and those they use, by their whole paths, as they were read. DESIGN.md §11.232.</summary>
    public IReadOnlyDictionary<string, UsedBook> Used { get; init; } = new Dictionary<string, UsedBook>();

    internal IReadOnlyDictionary<Statement, (Statement Use, string Path, int Line)> From { get; init; } = new Dictionary<Statement, (Statement, string, int)>();

    /// <summary>The statements of the tables made of the questions within formulas (<see cref="GroupsAsked"/>): no lines of the book, each at the line of the formula that asks it (of a question asked of the book, at none).</summary>
    internal HashSet<Statement> Asked { get; init; } = [];

    /// <summary>
    /// Of a statement of a book this one uses: the `use` line of this book it was read by (of a book used by one it uses,
    /// that one's), the used book's whole path, and the line it stands on there. Null: a statement of this book (or none).
    /// </summary>
    public (Statement Use, string Path, int Line)? UsedAt(Statement? at) => at != null && From.TryGetValue(at, out var from) ? from : null;

    // What cannot be read, each said at its statement (and, of a text, so many lines into it).
    internal IReadOnlyList<(Statement At, int Inner, Diagnostic Said)> Said => _said;

    /// <summary>What cannot be read, each at the line of the statement it is of (and of a text, the line of it).</summary>
    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics ??= [.. _said.Select(s => Placed(s.Said, s.At, s.Inner))];

    /// <summary>
    /// A finding said at a statement, at its line: of a statement of a book this one uses, at the `use` line, the used
    /// book's file and line before what it says (`uipath.soro:12: …`), as the editor has no place in this book for it.
    /// </summary>
    public Diagnostic Placed(Diagnostic said, Statement? at, int inner)
    {
        if (UsedAt(at) is not var (use, path, line)) return OnItsLine(said, at, inner);
        return said with { Line = LineOf(use), Message = $"{System.IO.Path.GetFileName(path)}:{line + inner}: {said.Message}", From = -1, To = -1, Fixes = [] };
    }

    /// <summary>
    /// A finding said at a statement of this book, at its line. Of a statement written over several lines, one said of
    /// letters of it (read as it is on one line) is said at the line those letters stand on and where they stand there:
    /// it was said at the statement's first line, by where they are in the statement on one line, and the editor's
    /// mark was under other letters of the first line, or, past its end, under the whole of it. DESIGN.md §11.508.
    /// </summary>
    internal Diagnostic OnItsLine(Diagnostic said, Statement? at, int inner)
    {
        if (at == null) return said;
        int line = LineOf(at) + inner;
        if (said.From < 0 || inner != 0 || line == 0 || !More.ContainsKey(at)) return said with { Line = line };
        _several ??= BookParser.Several(Text.Replace("\r\n", "\n").Split('\n'));
        if (_several.FirstOrDefault(s => s.First == line - 1).Parts is not { } parts) return said with { Line = line };
        // (Letters over two of its lines: those of the line they begin on.)
        var part = parts.FirstOrDefault(p => said.From < p.At + p.Length) ?? parts[^1];
        int from = Math.Clamp(said.From - part.At, 0, part.Length), to = Math.Clamp(said.To - part.At, from, part.Length);
        // (A fix of it is looked for on the finding's line: on another line than the first, those that change words
        // there; one that writes a line under it, or sets the line further in, is of the statement's first line.)
        var fixes = part.Line + 1 == line ? said.Fixes : [.. said.Fixes.Where(f => f.Edits.All(e => e.Below == 0 && e.Old.Trim().Length > 0))];
        return said with { Line = part.Line + 1, From = part.Start + from, To = part.Start + to, Fixes = fixes };
    }

    List<(int First, int Last, string Whole, List<BookParser.Part> Parts, bool Closed)>? _several;
}

/// <summary>
/// A book another uses (`use "…"`), as it was read for it: its text cut into statements, each with its line there. The
/// next version of the book that uses it takes it as it is when its text is the same, its statements too. DESIGN.md §11.232.
/// </summary>
public sealed class UsedBook
{
    internal UsedBook(string path, string text, LetGo letGo) => (Path, Text, LetGo) = (path, text, letGo);
    public string Path { get; }
    public string Text { get; }
    internal LetGo LetGo { get; }
    public IReadOnlyList<Statement> Statements { get; internal set; } = [];
    internal Dictionary<Statement, int> Lines { get; set; } = [];
    internal Dictionary<Statement, int> More { get; set; } = [];
}

/// <summary>
/// How a book reads one it uses: the path as `use` writes it, and the whole path of the book that writes it (null: the
/// book being read), to the used book's whole path and its text. Throws what reading a file throws when it cannot.
/// </summary>
public delegate (string Path, string Text) OpenBook(string written, string? by);

/// <summary>
/// The statements versions of a book let go (a line changed, the line it was is no longer in the book), the last
/// <see cref="Most"/> of them, by their text: a version that writes one again is given it back, with what it was read
/// as (DESIGN.md §11.41). What reads it is the same again: a formula changed and changed back while the book was
/// calculated is the column it was, and its cells are taken. (As Roslyn keeps the green nodes of what it read.) What a
/// statement is read as is of its text and the setting it is read in alone, so one let go anywhere is right anywhere.
/// </summary>
internal sealed class LetGo
{
    // (As many as a few lines changed back and forth over the versions of a while; a letter typed in a text lets the
    // text go, so a burst of typing goes through them.)
    internal const int Most = 64;

    readonly LinkedList<Statement> _order = new();
    readonly Dictionary<string, List<LinkedListNode<Statement>>> _byText = new(StringComparer.Ordinal);

    public void Add(Statement s)
    {
        lock (this)
        {
            if (!_byText.TryGetValue(s.Text, out var same)) _byText[s.Text] = same = [];
            foreach (var node in same) if (ReferenceEquals(node.Value, s)) return;
            same.Add(_order.AddLast(s));
            while (_order.Count > Most) Remove(_order.First!);
        }
    }

    // One of this text that the tree being read does not hold yet (it may hold another of the same text: a statement
    // stands in one place of a tree), taken out; null: none.
    public Statement? Take(string text, IReadOnlyDictionary<Statement, int> held)
    {
        lock (this)
        {
            if (!_byText.TryGetValue(text, out var same)) return null;
            foreach (var node in same)
                if (!held.ContainsKey(node.Value)) { Remove(node); return node.Value; }
            return null;
        }
    }

    void Remove(LinkedListNode<Statement> node)
    {
        var same = _byText[node.Value.Text];
        same.Remove(node);
        if (same.Count == 0) _byText.Remove(node.Value.Text);
        _order.Remove(node);
    }
}

