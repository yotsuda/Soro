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

    internal BookTree(string text, List<Statement> statements, Dictionary<Statement, int> lines, BookDecl book, List<(Statement, int, Diagnostic)> said)
    {
        Text = text;
        Statements = statements;
        _lines = lines;
        Book = book;
        _said = said;
    }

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
