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
    public static BookTree Parse(string text, BookTree? previous = null) => BookParser.Read(text, previous);

    /// <summary>The line (from 1) where a statement stands in this version of the book; 0 when it is not in it.</summary>
    public int LineOf(Statement? at) => at != null && _lines.TryGetValue(at, out int line) ? line : 0;

    /// <summary>Whether a statement is of this version of the book.</summary>
    public bool Holds(Statement at) => _lines.ContainsKey(at);

    // What cannot be read, each said at its statement (and, of a text, so many lines into it).
    internal IReadOnlyList<(Statement At, int Inner, Diagnostic Said)> Said => _said;

    /// <summary>What cannot be read, each at the line of the statement it is of (and of a text, the line of it).</summary>
    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics ??= [.. _said.Select(s => s.Said with { Line = LineOf(s.At) + s.Inner })];
}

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

