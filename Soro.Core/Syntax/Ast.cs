namespace Soro.Syntax;

/// <summary>An expression. Start and End index into the text of its <see cref="Formula"/>.</summary>
public abstract record Expr(int Start, int End);

public sealed record NumberLit(decimal Value, Unit Unit, bool Percent, int Start, int End) : Expr(Start, End);
public sealed record TextLit(string Value, int Start, int End) : Expr(Start, End);
public sealed record DateLit(DateOnly Value, int Start, int End) : Expr(Start, End);
public sealed record MonthLit(int Year, int Month, int Start, int End) : Expr(Start, End);
public sealed record BoolLit(bool Value, int Start, int End) : Expr(Start, End);
public sealed record EmptyLit(int Start, int End) : Expr(Start, End);
public sealed record UnaryExpr(string Op, Expr Operand, int Start, int End) : Expr(Start, End);
public sealed record BinaryExpr(string Op, Expr Left, Expr Right, int Start, int End) : Expr(Start, End);

/// <summary>A name with what follows it: `単価`, `役割.単価`, `明細["設計"].金額`, `取引.金額`.</summary>
public sealed record PathExpr(IReadOnlyList<PathSeg> Segs, int Start, int End) : Expr(Start, End);

public abstract record PathSeg;
public sealed record NameSeg(string Name) : PathSeg;
public sealed record IndexSeg(IReadOnlyList<Expr> Keys) : PathSeg;

/// <summary>
/// A function call. An aggregate (sum, count, avg, min, max, median, cumsum, prev) takes one
/// expression and the clauses `where`, `by` and `sort`; any other function takes plain arguments.
/// </summary>
public sealed record CallExpr(
    string Name, bool IsAggregate, IReadOnlyList<Expr> Args,
    Expr? Arg, Expr? Where, IReadOnlyList<string> By, string? Sort,
    int Start, int End) : Expr(Start, End);

public sealed record Formula(Expr Root, string Text)
{
    public string Slice(Expr e) => e.End > e.Start ? Text[e.Start..e.End] : "";
}

public sealed record ValueDecl(string Name, Formula Formula, int Line);
public sealed record CheckDecl(Formula Formula, bool Warn, int Line);

public sealed class ColDecl(string name, int line)
{
    public string Name => name;
    public int Line => line;
    public string? TypeText { get; set; }
    public Formula? Formula { get; set; }
    public string? Note { get; set; }
}

public sealed class TableDecl(string name, int line)
{
    public string Name => name;
    public int Line => line;
    public string? SourceFile { get; set; }
    public string? SourceTable { get; set; }

    /// <summary>A `pivot`: its rows are the values of <see cref="PivotRows"/>, its columns those of <see cref="PivotCols"/>.</summary>
    public bool IsPivot { get; set; }
    public List<string> PivotRows { get; } = [];
    public string? PivotCols { get; set; }

    /// <summary>What a pivot calculates where a row and a column meet. Its name is "cell".</summary>
    public ColDecl? Cell { get; set; }
    public List<string> Keys { get; } = [];
    public List<ColDecl> Cols { get; } = [];
    public List<string> Totals { get; } = [];
    public List<CheckDecl> Checks { get; } = [];
    public List<(string[] Fields, int Line)> Rows { get; } = [];
    public string? Note { get; set; }
}

public sealed class BookDecl
{
    public string? Title { get; set; }
    public string? Note { get; set; }
    public List<ValueDecl> Values { get; } = [];
    public List<TableDecl> Tables { get; } = [];
    public List<CheckDecl> Checks { get; } = [];

    /// <summary>`view` and `chart` lines, kept as written until they are drawn.</summary>
    public List<(string Keyword, string Text, int Line)> Others { get; } = [];
}
