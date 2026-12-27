namespace Soro.Syntax;

/// <summary>
/// An expression. Start and End index into the text of its <see cref="Formula"/>: of one written in parentheses, with
/// them (<see cref="Grouped"/>), so that what it is cut from its formula is said as it is written.
/// </summary>
public abstract record Expr(int Start, int End)
{
    /// <summary>Written in parentheses of its own: `(a + b)`.</summary>
    public bool Grouped { get; init; }

    /// <summary>
    /// What the parser reads it with that none of its words says: the "not" of `all(T, C)`, which stands where C does;
    /// the "that has a value" of the rows `changed(X)` looks back over, which stands where X does. By its words alone
    /// it is another expression, and what is kept by the words of a condition is kept by this too: <see cref="Formula.Words"/>.
    /// </summary>
    public string? Unwritten { get; init; }

    /// <summary>
    /// The first expression that is <paramref name="such"/>, this one or one within it, as they are written; null: none.
    /// <paramref name="into"/>: whether to look within one that is not (null: within all).
    /// This is the one place that says what an expression has inside it (the operands, what a point follows, the keys
    /// between brackets, and of a call its arguments, what it works on, its condition and its `last N`): what asks
    /// "is there such a thing in this formula" goes by it, and so passes no part by. Each of some fifty such questions
    /// was written out by hand, a `switch` of its own, and looked into the parts its writer thought of (the arguments
    /// of a call and not its condition, or not the keys between brackets). DESIGN.md §11.455.
    /// (Not <see cref="CallExpr.ByOf"/>: the row a key of `same` is of is written among the arguments already.)
    /// </summary>
    public Expr? First(Func<Expr, bool> such, Func<Expr, bool>? into = null)
    {
        if (such(this)) return this;
        if (into != null && !into(this)) return null;
        switch (this)
        {
            case UnaryExpr u: return u.Operand.First(such, into);
            case BinaryExpr b: return b.Left.First(such, into) ?? b.Right.First(such, into);
            case MemberExpr m: return m.Of.First(such, into);
            case PathExpr p:
                foreach (var seg in p.Segs)
                    if (seg is IndexSeg index)
                        foreach (var key in index.Keys) if (key.First(such, into) is { } inKey) return inKey;
                return null;
            case CallExpr c:
                foreach (var a in c.Args) if (a.First(such, into) is { } inArg) return inArg;
                return c.Arg?.First(such, into) ?? c.Where?.First(such, into) ?? c.Last?.First(such, into);
            default: return null;
        }
    }

    /// <summary>Whether this expression, or one within it, is <paramref name="such"/> (<see cref="First"/>).</summary>
    public bool Any(Func<Expr, bool> such, Func<Expr, bool>? into = null) => First(such, into) != null;

    /// <summary>For <see cref="First"/>: not within an aggregate, whose rows are its own (what is asked of the rows a formula stands on stops there).</summary>
    public static readonly Func<Expr, bool> OutsideAggregates = e => e is not CallExpr { IsAggregate: true };
}

public sealed record NumberLit(decimal Value, Unit Unit, bool Percent, int Start, int End) : Expr(Start, End);
public sealed record TextLit(string Value, int Start, int End) : Expr(Start, End);
public sealed record DateLit(DateOnly Value, int Start, int End) : Expr(Start, End);
public sealed record DateTimeLit(DateTime Value, int Start, int End) : Expr(Start, End);
public sealed record SpanLit(TimeSpan Value, int Start, int End) : Expr(Start, End);
public sealed record MonthLit(int Year, int Month, int Start, int End) : Expr(Start, End);
public sealed record BoolLit(bool Value, int Start, int End) : Expr(Start, End);
public sealed record EmptyLit(int Start, int End) : Expr(Start, End);
public sealed record UnaryExpr(string Op, Expr Operand, int Start, int End) : Expr(Start, End)
{
    /// <summary>The `not` an `all(T where A, CONDITION)` is read with, written nowhere: true too of a row whose CONDITION an empty cell leaves untold, which is no row it holds for (DESIGN.md §11.407).</summary>
    public bool OfAll { get; init; }
}
public sealed record BinaryExpr(string Op, Expr Left, Expr Right, int Start, int End) : Expr(Start, End)
{
    /// <summary>`after this same 元`: the comparison `元 = this.元` it is read as, by this key (DESIGN.md §11.407).</summary>
    public string? SameAs { get; init; }
}

/// <summary>A name with what follows it: `単価`, `役割.単価`, `明細["設計"].金額`, `取引.金額`.</summary>
public sealed record PathExpr(IReadOnlyList<PathSeg> Segs, int Start, int End) : Expr(Start, End);

/// <summary>
/// A part of what an expression in brackets or a call comes to, after a point: `(終了 - 開始).minutes`, `max(時刻).date`,
/// `fileDate().year`. As after a name: the parts of a date or a length of time, or a column of the row it names.
/// </summary>
public sealed record MemberExpr(Expr Of, IReadOnlyList<string> Names, int Start, int End) : Expr(Start, End)
{
    /// <summary>The last of its names is the key of a `same`: <see cref="NameSeg.OfRow"/>.</summary>
    public bool OfRow { get; init; }
}

public abstract record PathSeg;
public sealed record NameSeg(string Name) : PathSeg
{
    /// <summary>The key of a `same`, `after 印.時刻 same 元`: a column of the row named before it, and where a time of that row is, of the row the time is read from (DESIGN.md §11.415).</summary>
    public bool OfRow { get; init; }
}
public sealed record IndexSeg(IReadOnlyList<Expr> Keys) : PathSeg;

/// <summary>
/// A function call. An aggregate (sum, count, avg, min, max, median, cumsum, prev) takes one
/// expression and the clauses `where`, `by` and `sort`; any other function takes plain arguments.
/// </summary>
public sealed record CallExpr(
    string Name, bool IsAggregate, IReadOnlyList<Expr> Args,
    Expr? Arg, Expr? Where, IReadOnlyList<string> By, string? Sort,
    int Start, int End) : Expr(Start, End)
{
    /// <summary>
    /// Whose each of the keys in <see cref="By"/> is, where it is not the row that asks itself: `after this.終了 same 元`, of
    /// the row 終了 is, not of the one that begins. Null of a key, or no list: the row that asks (DESIGN.md §11.415).
    /// </summary>
    public IReadOnlyList<Expr?>? ByOf { get; init; }

    /// <summary>`rank(… sort 金額 desc)`: the order turned around, the largest first (DESIGN.md §11.244).</summary>
    public bool Desc { get; init; }

    /// <summary>`avg(売上 sort 月 last 3)`: of this row and the rows before it, so many in all (DESIGN.md §11.244).</summary>
    public Expr? Last { get; init; }

    /// <summary>Written as `largest(TABLE …, COLUMN)` or `smallest(…)`: the row of a table by a column, which `first` and `last` of a table do not take a `sort` for.</summary>
    public bool Extreme { get; init; }

    /// <summary>
    /// Made of `gap usual` within `runs`, `runStart`, `runEnd`: how often the rows are written, a part of what is said
    /// of each row (it is no adding up of rows that the one who wrote the word asked for).
    /// </summary>
    public bool OfARun { get; init; }

    /// <summary>
    /// Written as `logs.file()`: a function of where a row is (`file()`, `line()`, …) of the rows of a table an aggregate
    /// counts, `countDistinct(logs.file() where 失敗)`, as `logs.時刻` is of its column (DESIGN.md §11.337).
    /// </summary>
    public string? OfTable { get; init; }

    /// <summary>Of <see cref="ExprParser.RowsFrom"/>: the word it is written with, `after`, `before` or `around`.</summary>
    public string? Side { get; init; }

    /// <summary>Whether it goes by the order of the rows, up to the row asking: cumsum, prev, next, rank, and any aggregate of `last N`.</summary>
    public bool IsWindow => IsAggregate && (Name is "cumsum" or "prev" or "next" or "rank" || Last != null);
}

public sealed record Formula(Expr Root, string Text)
{
    /// <summary>The groups its aggregates go over, `max(T by K, count())`: each a table the book makes for it (<see cref="GroupsAsked"/>).</summary>
    public IReadOnlyList<GroupsAsked> Groups { get; init; } = [];

    public string Slice(Expr e) => e.End > e.Start ? Text[e.Start..e.End] : "";

    /// <summary>
    /// The words of a part with what it is read with that they do not say (<see cref="Expr.Unwritten"/>): what a thing
    /// remembered for a condition is kept by, so that two conditions of the same words that mean two things are two.
    /// (`all(logs, level = "Info")` and `count(logs where level = "Info")` in one book took each other's rows, and so
    /// did `changed(旗)` and `prev(値 where 旗)`: DESIGN.md §11.447, §11.448.) What is said to a reader is <see cref="Slice"/>.
    /// </summary>
    public string Words(Expr e) => e.Unwritten == null ? Slice(e) : $"\u0001{e.Unwritten} {Slice(e)}";
}

/// <summary>
/// The groups an aggregate goes over, where a table stands: `only(失敗 by 名, count())`, `count(T by K having count() > 1)`.
/// They are what a question of groups comes to, and that is a table: the book makes a pivot of it that is in no list
/// and has no tab (of one with `having`, a table of that pivot's rows), by the words written for a name, which nobody
/// can write as one. DESIGN.md §11.399, §11.436.
/// </summary>
/// <param name="Text">The groups as written (`失敗 by 名, count()`): the name of the table made.</param>
public sealed record GroupsAsked(string Text, string Table, string Where, IReadOnlyList<(string Name, string Formula, string? Every)> Keys,
    IReadOnlyList<(string Name, string Formula)> Columns, string? Having, string? Sort, int? Top)
{
    /// <summary>The name of the pivot the groups are, before `having` chooses among them.</summary>
    public string Pivot => Having == null ? Text : Text + BeforeHaving;

    /// <summary>What the name of that pivot ends with: written on no line, and not said (Workbook.ByItsName).</summary>
    public const string BeforeHaving = " (before having)";
}

/// <summary>
/// What is written at one place of the book: a line (without its comment), or a text (`about` or `page NAME` with the lines under it).
/// It is green, as Roslyn's syntax is: it knows its text and what it was read as, never where it stands. The tree of
/// a version of the book says that (<see cref="BookTree.LineOf"/>). A statement whose text is the same in the next
/// version is the same statement there, with what it was read as: the declarations are made again only of the lines
/// that changed, and what is calculated of a declaration is known to be of the same one (DESIGN.md §11).
/// </summary>
public sealed class Statement(string text)
{
    public string Text => text;

    // What the statement was read as, in each setting it was read in (a column, in a table of so many sources): what
    // was made of it, or what was wrong with it. (One setting, almost always.)
    List<(string Setting, object? Read, SyntaxException? Wrong)>? _read;

    /// <summary>What the statement is read as in a setting: read once, and the same object every time after.</summary>
    internal T Read<T>(string setting, Func<T> read) where T : class
    {
        lock (this)
        {
            if (_read != null)
                foreach (var (s, made, wrong) in _read)
                    if (s == setting) return wrong != null ? throw wrong.Again() : (T)made!;
            T value;
            try { value = read(); }
            catch (SyntaxException e) { (_read ??= []).Add((setting, null, e)); throw; }
            (_read ??= []).Add((setting, value, null));
            return value;
        }
    }

    public override string ToString() => text;
}

public sealed record ValueDecl(string Name, Formula Formula, Statement At)
{
    /// <summary>`mark NAME = ROW` at the margin: the value is the row the mark names. A `value` holds what is no row.</summary>
    public bool OfMark { get; init; }

    /// <summary>
    /// `value g = 4 * pi() ^ 2 / slope : m/s²`: what the value must be, after its formula as after a column's. It is
    /// checked, not changed (a number of another unit is said, with `in`). DESIGN.md §11.489.
    /// </summary>
    public string? TypeText { get; init; }
}

/// <summary>
/// A text written in Markdown under a line `about` (or `page NAME`), indented two spaces further: what the book, or a
/// table, is about, in words, or a page. It is shown over the tables (the book's), over its table, or as its tab.
/// <see cref="At"/> is the `about` line with the lines under it: its line is the one that opens it.
/// </summary>
public sealed record TextDecl(string Text, Statement At);
/// <summary>
/// A check: what must hold. <paramref name="Label"/>: what it is called where it is shown (`check "…" FORMULA`, DESIGN.md §11.88).
/// <paramref name="Name"/>: what a page says it by (`check NAME "…" FORMULA`, `check NAME FORMULA`, `{{ check NAME }}`, §11.166).
/// </summary>
public sealed record CheckDecl(Formula Formula, bool Warn, Statement At, string? Label = null, string? Name = null)
{
    /// <summary>What it is shown by: its label, or its name when it has no label (`check NAME FORMULA`, §11.390). Null: its formula alone.</summary>
    public string? Shown => Label ?? Name;
}

/// <summary>A column a table says (`col 金額 = 単価 * 数量`). One the book makes of another (of a source of a table of several) stands at that one's line.</summary>
public sealed class ColDecl(string name, Statement at)
{
    public string Name => name;
    public Statement At => at;
    public string? TypeText { get; init; }
    public Formula? Formula { get; init; }
    /// <summary>
    /// In a table of several sources (`from "web.log" as web, "db.csv" as db`): a formula for each of them, in their order
    /// (said on lines under the column: `web = timestamp`, `db = 日時`). Null: one formula for every row (<see cref="Formula"/>), or none.
    /// </summary>
    public List<Formula>? ByPart { get; init; }
    public string? Note { get; init; }
    /// <summary>`col 長さ from "長さ(cm)"`: the name the file gives the column, which this line names anew (DESIGN.md §11.185).</summary>
    public string? Written { get; init; }
    /// <summary>
    /// Of a column a pair or a pivot has its source calculate for it (`start 開始 = …`, `rows 日 = 時刻.date`): the name
    /// written, which is the column's name in the pair or the pivot. In the source the column goes by a name of its own
    /// (<see cref="Name"/>: `ジョブ_開始`), which nobody writes: it is no `開始` of the source, and a formula elsewhere that
    /// says `開始` among the source's rows does not come upon it. Null: any other column. DESIGN.md §11.255.
    /// </summary>
    public string? As { get; init; }

    /// <summary>Of a key a pivot calculates in its source: its formula as it is written there, where its windows are made to run within the other keys.</summary>
    public string? KeySaid { get; init; }
    /// <summary>With <see cref="As"/>: the pair or the pivot the column is calculated for.</summary>
    public string? For { get; init; }
    /// <summary>Of the column of a pair that holds the time of the row that ends: empty, it is of no row (what is taken from it is empty, and no mistake).</summary>
    public bool OfNoRow { get; init; }
    /// <summary>
    /// A column a pair's source calculates for it of the row that ends each of its rows (`終了.message`), found by the
    /// letters of the book: what fails in it is said by the cell that reads it, and by nothing where none does (the
    /// letters may be of another pair whose end has the same name). DESIGN.md §11.289.
    /// </summary>
    public bool OfEndRow { get; init; }
    /// <summary>
    /// A column written under a pair with a `where`, as the pair with every row calculates it too, for the pair's name
    /// in that `where` (BookParser.Pair): the column is said where it is written, of the rows kept, and what fails in
    /// this one, on a row the `where` leaves out, is said by the cell that reads it.
    /// </summary>
    public bool OfEveryRow { get; init; }
    /// <summary>Whether what fails in the column is said by the cell that reads it, and by nothing of the column itself.</summary>
    public bool SaidByItsReader => OfEndRow || OfEveryRow;
    /// <summary>`col 心拍 = count(where …) of robot` in a pivot whose rows run without a gap (`every day`): the column is of that source, and is empty on the rows before the first the source has a row at and after the last (nothing is known of it there). DESIGN.md §11.142.</summary>
    public string? OfSource { get; init; }
    /// <summary>Of a column calculated beside a source's own (<see cref="PartsBeside"/>), the name the book writes it by.</summary>
    public string? Beside { get; init; }
    /// <summary>`col 版?` in a table of several sources: empty in those that have no column of that name (DESIGN.md §11.122).</summary>
    public bool Maybe { get; init; }
    /// <summary>
    /// `hidden col 所要 = 終了 - 開始`: a column the table does not show (it is read all the same). How a column the
    /// book makes is shown is said on its own line, by its word; `hide A, B` is for those it does not make (of a file, of a
    /// pair or a pivot). DESIGN.md §11.335.
    /// </summary>
    public bool Hidden { get; set; }
    /// <summary>Made by `subset 失敗 where 状態 = "FAILURE"`: whether the row is one of those rows, not shown (DESIGN.md §11.349).</summary>
    public bool Subset { get; set; }
    /// <summary>Of `others 残り`: the subsets beside it, whose rows it leaves out (the kinds of the rows they stand under). Null: of any other column.</summary>
    public IReadOnlyList<string>? Kinds { get; set; }
    /// <summary>A number of a file's name (`filename "…_{pid:int}.log"`): it names the file, and is no amount, so it is shown as the name writes it, 12524 and not 12,524 (DESIGN.md §11.393).</summary>
    public bool Codes { get; init; }
    /// <summary>For each source (as <see cref="ByPart"/>), whether no line under the column says what it is there: it is the source's column of its name.</summary>
    public bool[]? OfItself { get; init; }

    ColDecl[]? _parts;

    /// <summary>
    /// Of a column with a formula for each source: the column each source calculates (with that one's formula), made
    /// once: the same declarations in every version of the book in which this line is the same.
    /// </summary>
    public IReadOnlyList<ColDecl>? Parts
    {
        get
        {
            if (ByPart == null) return null;
            if (_parts == null) Interlocked.CompareExchange(ref _parts, [.. ByPart.Select(f => new ColDecl(name, at) { Formula = f, TypeText = TypeText })], null);
            return _parts;
        }
    }

    ColDecl[]? _partsBeside;

    /// <summary>
    /// The same, each under a name of its own: for a source that has a column of the column's name already, which the
    /// formula reads (`a = upper(level)` under `col level`), made once as <see cref="Parts"/> are.
    /// </summary>
    public IReadOnlyList<ColDecl>? PartsBeside
    {
        get
        {
            if (ByPart == null) return null;
            if (_partsBeside == null) Interlocked.CompareExchange(ref _partsBeside, [.. ByPart.Select((f, i) => new ColDecl($"{name} (source {i + 1})", at) { Formula = f, TypeText = TypeText, Beside = name })], null);
            return _partsBeside;
        }
    }

    ColDecl[]? _partsTyped;

    /// <summary>The same, with the type alone: for a source whose own column it is (`col 額 : 円`, DESIGN.md §11.122).</summary>
    public IReadOnlyList<ColDecl>? PartsTyped
    {
        get
        {
            if (ByPart == null) return null;
            if (_partsTyped == null) Interlocked.CompareExchange(ref _partsTyped, [.. ByPart.Select(_ => new ColDecl(name, at) { TypeText = TypeText })], null);
            return _partsTyped;
        }
    }

    ColDecl[]? _absent;

    /// <summary>The same, empty: for a source that has no column of the name of one said with `?` (<see cref="Maybe"/>).</summary>
    public IReadOnlyList<ColDecl>? Absent
    {
        get
        {
            if (ByPart == null) return null;
            if (_absent == null) Interlocked.CompareExchange(ref _absent, [.. ByPart.Select(_ => new ColDecl(name, at) { Formula = ExprParser.Parse("empty"), TypeText = TypeText })], null);
            return _absent;
        }
    }
}

/// <summary>
/// `join TABLE on A = B`: of a table made from another, each row put together with the rows of a third whose
/// <c>B</c> equals its <c>A</c> (`on A`: the same name in both; none: with every row). <see cref="Kind"/>: "inner"
/// (only rows that have one), "left" (every row of the table, alone when it has none), "full" (every row of both).
/// The joined table's columns are read as <see cref="Alias"/>.COLUMN (its own name, or the one `as` gives).
/// </summary>
/// <summary>
/// `mark` under a table: rows that are bookmarked, to be looked at alone or with the rows about them. By a condition
/// (`mark where 内容 has "timeout"`, any formula a `where` takes), or named (`mark at "web.log:120", "db.csv:3"`: the file and
/// the line of each; `mark at "設計"`: the key of a row).
/// </summary>
public sealed record MarkDecl(Formula? Condition, IReadOnlyList<string> Named, Statement At)
{
    /// <summary>`mark 最後の心拍 = 全体["Robot0.log:37245"]` at the margin: the value of that name, a row, which the mark marks.</summary>
    public string? Row { get; init; }
}

/// <summary>One of the sources of a table that has several (`web.log as web`): a file (by its ending) or a table, and its name there.</summary>
public sealed record PartDecl(string Source, string Alias, bool IsFile, Statement At);

public sealed record JoinDecl(string Table, string Alias, string Kind, IReadOnlyList<(string Left, string Right, bool Same)> On, Statement At);

/// <summary>
/// `same 金額 = 入金額 within 1円` under a `compare`: the column of its source, the column of the other table, and, when
/// the two may be apart, the condition that says they are near enough (a formula of the row: the source's column by its
/// name, the other's with its table's name before it).
/// </summary>
public sealed record SameDecl(string Left, string Right, Formula? Near, string? Within, Statement At);

/// <summary>
/// A table, a pivot. It is made again whenever a line of it changes (it is only put together: what it is put together
/// of, each line, is kept where it did not change). One the book makes of another (a source of a table of several, a
/// table between, a level of a pivot) stands at that one's line.
/// </summary>
public sealed class TableDecl(string name, Statement at)
{
    public string Name => name;
    public Statement At => at;

    /// <summary>
    /// The statements that say what rows the table has: its first line, and the lines under it that say where the rows
    /// come from and how they are read, which of them and in what order, what they are joined to or grouped by, and the
    /// columns of the data with their types. Not the formulas of its columns, its checks, totals, marks and texts, or how
    /// it is shown: a change of those leaves its rows as they were (DESIGN.md §11.3).
    /// </summary>
    public List<Statement> Shape { get; } = [];
    public string? SourceFile { get; set; }
    /// <summary>
    /// The whole path of the book it is written in, when that is one this book uses (`use "…"`); null: this book. Its
    /// files were made whole from there when it was read (DESIGN.md §11.232).
    /// </summary>
    public string? Home { get; set; }
    /// <summary>
    /// Of a table whose files were made whole from where a book used is: its files as that book writes them (`sample/orders.csv`),
    /// for where it is said what the table reads (a path of this machine is long, and says nothing of whose it is).
    /// </summary>
    public string? Written { get; set; }
    public string? SourceTable { get; set; }
    /// <summary>`from "*.txt" except "cef_log*"`: the files its pattern finds that it does not read, by their names or patterns.</summary>
    public List<string> Except { get; } = [];
    /// <summary>Before a name in <see cref="Except"/>: not a file but a table of the book, `except cef`: the files that table reads are left out.</summary>
    public const string ExceptTable = "\u0002";
    /// <summary>
    /// `from "web.log" as web, "db.csv" as db`: the sources the table puts one under another, each a file or a table, with
    /// the name its columns are read by under the table (`web.timestamp`). Empty: the table has one source, or none.
    /// </summary>
    public List<PartDecl> Parts { get; } = [];
    public List<MarkDecl> Marks { get; } = [];
    /// <summary>`exclude COLUMN, … where CONDITION "WHY"`: cells of the file left out of every calculation. DESIGN.md §11.201.</summary>
    public List<ExcludeDecl> Excludes { get; } = [];
    /// <summary>`places 平均 2`, `sig 元濃度 3`: how many digits its columns are shown with, by name.</summary>
    public Dictionary<string, DigitsDecl> Digits { get; } = [];

    /// <summary>A `pivot`: its rows are the values of <see cref="PivotRows"/>, its columns those of <see cref="PivotCols"/>.</summary>
    public bool IsPivot { get; set; }
    public List<string> PivotRows { get; } = [];
    /// <summary>A `rows` line is written under the pivot and could not be read: said of that line, and not again as a pivot without `rows` (SR225).</summary>
    public bool RowsUnread { get; set; }
    /// <summary>
    /// Of `rows 日 = 時刻.date` (and `across 月 = 時刻.month`): the columns a pivot's `rows` and `across` calculate. They are columns of its source (what its rows
    /// group by is a column there, as the others are), put there when the book has been read. DESIGN.md §11.102.
    /// </summary>
    public List<ColDecl> PivotRowsMade { get; } = [];
    /// <summary>
    /// Of `rows 日 = 時刻.date every day`: the rows columns whose rows run without a gap, by that step (a day, a month), a day nothing happened on a row of its own. DESIGN.md §11.109.
    /// </summary>
    public Dictionary<string, string> PivotEvery { get; } = [];

    /// <summary>
    /// Of a pivot's source: the columns pivots made of it calculate here (`rows 型 = shape(内容)`), each with the pivot's
    /// name. They are not shown here: the name was written in the pivot (DESIGN.md §11.105).
    /// </summary>
    public List<(ColDecl Col, string Pivot)> ForPivots { get; } = [];
    public string? PivotCols { get; set; }

    /// <summary>
    /// `subset 切断 where 内容 has "terminated"` under a table: the rows of the table a condition keeps, by a name. A
    /// table made from that one with a `where` of the column of that name the line makes too (whether a row is one of
    /// them: `where 切断`), read as any table is (`count(切断)`, `first(切断).at`, `{{ 切断 }}`); no tab of its own, and no
    /// star (`mark where 切断` stars them). DESIGN.md §11.349 (§11.259 made it a mark at the margin).
    /// </summary>
    public bool Subset { get; set; }

    /// <summary>Made of a question of groups within a formula (<see cref="GroupsAsked"/>), whose words are its name: in <see cref="BookDecl.TablesAsked"/>, not among the book's tables.</summary>
    public bool Asked { get; init; }

    /// <summary>
    /// A `pair`: a row for each row of its source that begins something (`start 開始 = CONDITION`), with the time of the
    /// row that ends it (`end 終了 = CONDITION`): the next that ends, of the same <see cref="PairBy"/>, before another
    /// begins. It is read as a table made from its source with a `where`, and columns its source calculates for it
    /// (<see cref="ForPivots"/>), when the book has been read. DESIGN.md §11.135.
    /// </summary>
    public bool IsPair { get; set; }
    public List<string> PairBy { get; } = [];
    public (string Name, Formula When, Statement At)? PairStart { get; set; }
    public (string Name, Formula When, Statement At)? PairEnd { get; set; }
    /// <summary>
    /// `end 終了 = next`: no row of the source ends one, and each lasts until the next of its <see cref="PairBy"/> begins,
    /// that row not in it. Its end is that row (its time; `終了.at`), empty of the last. <see cref="PairEnd"/>'s condition
    /// is then what begins one. DESIGN.md §11.334.
    /// </summary>
    public bool PairEndsAtNext { get; set; }
    /// <summary>`time 時刻`: the column of the source whose value the two columns of a pair hold. Null: the one its `format` reads as a time.</summary>
    public string? PairTime { get; set; }
    /// <summary>The column of the source the pair's times are read from, said or found (<see cref="PairTime"/> or the one its `format` reads as a time).</summary>
    public string? PairTimeRead { get; set; }
    /// <summary>The column of the source that says, of a row that ends, that nothing was begun before it: such rows are in no row of the pair, and are counted (SR262).</summary>
    public string? PairLost { get; set; }
    /// <summary>
    /// `gap 前 to 後 over usual`, `… over 10min`, in place of `start` and `end`: a row for each row of the source after
    /// which its <see cref="PairBy"/> wrote nothing for long, with the time of its next row. <c>Over</c> null: against
    /// how often it writes, as `TABLE overview` counts a silence. DESIGN.md §11.169.
    /// </summary>
    public (string Start, string End, string? Over, Statement At)? PairGap { get; set; }
    /// <summary>
    /// `run 開始 to 終了 gap 10min`, `… gap usual`, in place of `start` and `end`: a row for each run of the rows of its
    /// <see cref="PairBy"/>, from the first of them to the last (one row alone is both). What a `gap` keeps is the time
    /// between these. <c>Gap</c> as written. DESIGN.md §11.408.
    /// </summary>
    public (string Start, string End, string Gap, Statement At)? PairRun { get; set; }

    /// <summary>
    /// Of a pair of runs: the column its source calculates for it that says which run of its <see cref="PairBy"/> a row
    /// is in. A row of the pair is the rows of its run, as a row of a pivot is the rows behind it: an aggregate that
    /// names no table goes over them (Workbook.RunRows). DESIGN.md §11.435.
    /// </summary>
    public string? PairRunOf { get; set; }

    /// <summary>
    /// A `pair` with a `where`: read as two tables, the pair with every row of it (<see cref="Asked"/>, in no list, by
    /// the name <see cref="SourceTable"/> says here) and this one, the rows of that pair the condition keeps, with the
    /// columns, checks and marks written under the pair. So the condition is asked of the pair's rows, as its columns
    /// are: `where took > 5min`, `where count() > 3` of a run, `where none(T after this)` (after it ended). It was read
    /// on the rows of the source that begin one, where `after this` was after the row that begins it, and a column
    /// that adds up rows could not be named. DESIGN.md §11.439.
    /// </summary>
    public bool RowsOfPair { get; set; }

    /// <summary>
    /// Whether the book wrote it as a `pair`: one, or the rows of one its `where` keeps (<see cref="RowsOfPair"/>); not
    /// the pair with every row made for that one (<see cref="KeptAs"/>). What says of a table what it is, to a reader,
    /// asks this; what is said of a pair is asked of Workbook.PairWritten.
    /// </summary>
    public bool SaidAsPair => RowsOfPair || IsPair && KeptAs == null;

    /// <summary>Of the pair with every row that a pair with a `where` is made from (<see cref="RowsOfPair"/>): the name the book gave the pair, by which it is said.</summary>
    public string? KeptAs { get; init; }

    /// <summary>
    /// A `compare`: the rows of its source, each beside the one row of another table that holds the same in the `on`
    /// columns (the first with the first, the second with the second), and the rows of either no row of the other goes
    /// with, alone. It is a table made from its source with one <see cref="Joins"/> of the kind "compare"; the table
    /// between the two calculates its columns `state` and `differs`. DESIGN.md §11.248.
    /// </summary>
    public bool IsCompare { get; set; }

    /// <summary>
    /// Of a compare whose own `where` says its name (`where count(X same 顧客) > 1`, `where … around X.日付 within 3d`):
    /// the name, written on no line, that the table between it and its two tables goes by, every row of the two as they
    /// are paired. Its `where` reads that name where it wrote its own: which rows are kept is what is being said, as
    /// under a pair (<see cref="KeptAs"/>). Null: its `where` does not say its name. DESIGN.md §11.450.
    /// </summary>
    public string? WholeAs { get; set; }
    /// <summary>`except 備考, 更新日`: columns both tables have by one name that are not held against each other.</summary>
    public List<(string Name, Statement At)> CompareExcept { get; } = [];
    /// <summary>
    /// `same 金額 = 入金額 within 1円`: a column of the source held against one of the other table (of another name, or
    /// of the same), and how far apart the two may be (null: equal).
    /// </summary>
    public List<SameDecl> CompareSame { get; } = [];

    /// <summary>What a pivot calculates where a row and a column meet. Its name is "cell".</summary>
    public ColDecl? Cell { get; set; }
    public List<string> Keys { get; } = [];
    public List<ColDecl> Cols { get; } = [];
    public List<string> Totals { get; } = [];

    /// <summary>The `total` line that names each column (in a pivot, "cell" for the columns its `across` makes).</summary>
    public Dictionary<string, Statement> TotalAt { get; } = [];

    /// <summary>`widths 8, 12, 20`: the file is one of columns at fixed places, each this wide (see FixedRows). Null: it is not.</summary>
    public List<int>? Widths { get; set; }

    /// <summary>`each message_content`: of rows of JSON, a row for each item of the array in that column (see JsonRows). DESIGN.md §11.240.</summary>
    public string? Each { get; set; }
    /// <summary>`each file`: a row for each of the files themselves, of what their folder says of them (see FilesEach). An array of that name is `each "file"`. DESIGN.md §11.417.</summary>
    public bool EachFile { get; set; }
    /// <summary>`range B3:F40`: of a sheet of Excel, the cells read (see Sheets). Null: from its first row that holds anything.</summary>
    public Sheets.Range? Range { get; set; }
    /// <summary>`pattern "(?<時刻>\S+ \S+) \[(?<重さ>\w+)\] (?<内容>.*)"`: the file is a text, each line read by this regular expression (see PatternRows). Null: it is not.</summary>
    public string? Pattern { get; set; }
    /// <summary>`lines "REGEX"`: of a text read by a pattern, only the lines this finds are read; the others are left out before the pattern (they do not go on the row above either). Null: every line.</summary>
    public string? Lines { get; set; }
    /// <summary>`table 印行 from 節 lines "^!!!"`: the table whose rows these lines are inside (its files are read, its columns had).</summary>
    public string? LinesOf { get; set; }
    /// <summary>
    /// `rest NAME`: of a text read by a pattern, the lines under a row that the pattern does not find go into a column
    /// of this name (a stack trace, the message of a log that writes it on the line after its time), not into the last
    /// group. Null: into the last group. DESIGN.md §11.102.
    /// </summary>
    public string? Rest { get; set; }

    /// <summary>
    /// `day fileDate()` (or `day 2026-12-01`): the day of the times a format reads as `{NAME:time}`, which are then
    /// times with their day. With the columns that are such times. DESIGN.md §11.105.
    /// </summary>
    public string? Day { get; set; }
    public Statement? DayAt { get; set; }
    /// <summary>
    /// `filename "{種類}_{日:date}_{_}_{pid:int}.log"`: what the name of each file says, read as a `format` reads a line,
    /// a column each, the same on every row of the file (empty where the name is not written so). DESIGN.md §11.336.
    /// </summary>
    public string? FileName { get; set; }
    public Statement? FileNameAt { get; set; }
    public string[] Clocks { get; set; } = [];
    public string[] Levels { get; set; } = [];        // the columns a `format` reads as levels, `{重さ:level}`
    public string[] Times { get; set; } = [];         // those it reads as a day and a time, `{時刻:datetime}`
    // (A log written in sections, `start`: `<tab>start`, and `<tab>end<tab>REGEX` for the line a section ends with. With the
    // levels and the stamps, what the lines are read by. `find`: what is found in the lines of a section, a column each.)
    public string[] Sections { get; set; } = [];
    public List<(string Format, Statement At)> Finds { get; } = [];
    /// <summary>`level "^!!!" Error, "^!\s" Warn`: how grave a row is by the lines it holds, the first written that finds one.</summary>
    public List<(string Pattern, string Level)> LevelBy { get; } = [];
    public Statement? LevelAt { get; set; }
    public string? Format { get; set; }                 // the `format` the pattern was made of, as it is written
    public string[] Stamps { get; set; } = [];        // of those, the ones written their own way, `{時刻:datetime MM/dd/yyyy HH:mm:ss}`: `NAME<tab>FORMAT`
    /// <summary>
    /// `zone +09:00` under a table of several sources: the clock its times are told by, when the book says none (the
    /// book's first: DESIGN.md §11.178). Of a source of it, the table's. Null: the book's, else none.
    /// </summary>
    public string? Zone { get; set; }
    /// <summary>
    /// `written +00:00` under a table that reads files: the clock its times are written by, where they say no zone (a
    /// log of UTC on a machine of +09:00). They are moved to the clock they are told by (`zone`, under `book`); none
    /// said, told as written. Null: of the clock they are told by. DESIGN.md §11.490.
    /// </summary>
    public string? WrittenBy { get; set; }
    /// <summary>It was said as `written local`: this machine's clock, whatever it comes to.</summary>
    public bool WrittenByLocal { get; set; }
    /// <summary>Whether the file is a text Soro reads in a way of its own (columns at fixed places, or a pattern): read, never written.</summary>
    /// <summary>The zone was said as `zone local`: this machine's, whatever it comes to.</summary>
    public bool ZoneLocal { get; set; }
    public bool ReadsText => Widths != null || Pattern != null || EachFile;
    /// <summary>A `format` or a `pattern` was written under the table and could not be read: its file is not read another way (as fields with commas between, a finding for every line).</summary>
    public bool Unread { get; set; }

    /// <summary>
    /// `table helm? from logs "Helm/*.log"`: the files may not be there, and the table is one of no rows then, with the
    /// columns its lines name (a `format`'s, `names`, each `col NAME : TYPE`), and nothing is said. Without the `?` a table
    /// that finds no file is a mistake (a pattern mistyped is not taken for no rows), with the same columns. A book kept for
    /// every case (`use`d by each case's book) reads what a product may write, and a customer sends some of it: one kind of
    /// log missing was a chain of errors, each formula that read a column of it. DESIGN.md §11.283.
    /// </summary>
    public bool MayBeAbsent { get; init; }

    /// <summary>`names A, B, C`: the names of the columns of a file whose first line is not them (a CSV file without a line of names, a text of columns at fixed places). The first line is then a row.</summary>
    public List<string>? ColumnNames { get; set; }

    /// <summary>`show A, B`: the columns shown, in this order (none: all of them). The others are still there to calculate with.</summary>
    public List<string> Show { get; } = [];
    public Statement? ShowAt { get; set; }

    /// <summary>`join`, `left join`, `full join`: the tables whose rows are put beside those of the table this one is made from, in order.</summary>
    public List<JoinDecl> Joins { get; } = [];

    /// <summary>
    /// `where CONDITION`: of a table made from another, only the rows of that one the condition holds for. Several `where`
    /// lines are one condition, each line in brackets and joined by `and` (DESIGN.md §11.112); what is wrong with it is
    /// said at the first.
    /// </summary>
    public Formula? Where { get; set; }
    /// <summary>`around 終わらない.開始 before 10s after 3min` under a table made from another: of the rows `where` keeps, those about the moments, as a question asks them. The moments follow the data. Read as `around` in a formula, its Root the `around` (DESIGN.md §11.143, §11.350).</summary>
    public (Formula Around, Statement At)? Around { get; set; }
    public List<Statement> WhereLines { get; } = [];
    public Statement? WhereAt => WhereLines.Count > 0 ? WhereLines[0] : null;

    /// <summary>`sort A, B desc`: the order of the rows of a table made from another.</summary>
    public List<(string Name, bool Descending)> Sort { get; } = [];
    public Statement? SortAt { get; set; }

    /// <summary>`top 20`: the first so many rows (after `sort`), of a table made from another or of a pivot.</summary>
    public int? Top { get; set; }
    public Statement? TopAt { get; set; }

    /// <summary>`mask secrets`: what looks like a secret in a cell is hidden where the table is shown. `mask A, B`: those columns are hidden whole.</summary>
    public bool MaskSecrets { get; set; }
    public List<string> Masked { get; } = [];

    /// <summary>`stripes blue`: the shade of every other row of the table in its preview (one of <see cref="Shades"/>); null: as the reader's setting says.</summary>
    public string? Stripes { get; set; }
    /// <summary>`readonly`: the cells of the table are not changed from the preview of the book (its file is changed as a file, or not at all).</summary>
    public bool ReadOnly { get; set; }
    public static readonly IReadOnlyList<string> Shades = ["gray", "blue", "green", "orange", "violet", "off"];

    /// <summary>
    /// `hide A, B`: columns the book does not make (of the file, of a pair or a pivot) that are not shown. They are still
    /// there to calculate with. Those of `hidden col` are named here too (<see cref="ColDecl.Hidden"/>), with no line.
    /// </summary>
    public List<string> Hide { get; } = [];
    /// <summary>The `hide` lines, each with the names it says.</summary>
    public List<(Statement At, List<string> Names)> HideLines { get; } = [];
    /// <summary>The last `hide` line.</summary>
    public Statement? HideAt => HideLines.Count > 0 ? HideLines[^1].At : null;
    /// <summary>The `hide` line that says this name (null: none, or a pattern hides it).</summary>
    public Statement? HideLineOf(string name) => HideLines.FirstOrDefault(h => h.Names.Contains(name)).At;
    public List<CheckDecl> Checks { get; } = [];
    public List<RowDecl> Rows { get; } = [];
    public string? Note { get; set; }

    /// <summary>The texts written under it (`about`), in order: shown with the table.</summary>
    public List<TextDecl> Texts { get; } = [];
}

/// <summary>A row written in the book (`- 設計, 10`): its fields, as written.</summary>
public sealed record RowDecl(string[] Fields, Statement At);

/// <summary>`page NAME`: a tab of the preview that is text alone, the Markdown indented under it (one text).</summary>
public sealed class PageDecl(string name, Statement at)
{
    public string Name => name;
    public Statement At => at;
    /// <summary>`page NAME "TITLE"`: what its tab and what is written of it are called, where the name is not what to call it. Null: its name. DESIGN.md §11.491.</summary>
    public string? Title { get; init; }
    /// <summary>`… attach sources`: written out, each number it quotes has a footnote of what it was worked out from (DESIGN.md §11.230).</summary>
    public bool Sources { get; init; }
    /// <summary>`… attach evidence`: written out, the rows it rests on stand after it, as their files have them (DESIGN.md §11.231).</summary>
    public bool Evidence { get; init; }
    /// <summary>What it is called where it is shown: its title, else its name.</summary>
    public string Shown => Title ?? name;
    public List<TextDecl> Texts { get; } = [];
}

/// <summary>A value given another formula, in a scenario or a test: `given 売上 = 1200万円`.</summary>
public sealed record ValueSet(string Name, string Formula, Statement At)
{
    public static ValueSet Read(string text, Statement at)
    {
        int eq = text.IndexOf('=');
        if (eq <= 0 || eq == text.Length - 1) throw new SyntaxException($"write a value and what it is here: given NAME = NUMBER (this is: given {text})");
        string name = text[..eq].Trim(), formula = text[(eq + 1)..].Trim();
        if (!Lexer.IsName(name)) throw new SyntaxException($"'{name}' is not the name of a value: write given NAME = NUMBER");
        ExprParser.Parse(formula);
        return new ValueSet(name, formula, at);
    }
}

/// <summary>
/// The rows a table is to have, in a scenario or a test: `given 明細 show 品目, 数量` and under it one row a
/// line (`- 設計, 10`), as a table written in the book has its rows. The table then has these rows and no others;
/// a column of it that is not named is empty in them.
/// </summary>
public sealed record RowsSet(string Table, List<string> Columns, Statement At)
{
    public List<RowDecl> Rows { get; } = [];

    /// <summary>
    /// `TABLE show COLUMN, COLUMN`: the columns, in the order the rows under it give them, as `show` chooses columns under
    /// a table (DESIGN.md §11.89). Null when the line is not of that form (a value, then: `NAME = NUMBER`).
    /// </summary>
    public static RowsSet? Read(string text, Statement at)
    {
        var m = System.Text.RegularExpressions.Regex.Match(text, @"^\s*(\S+)\s+show\b\s*(.*)$");
        if (!m.Success || text.Contains('='))
        {
            return null;
        }
        var table = m.Groups[1].Value;
        var columns = m.Groups[2].Value.Split(',').Select(c => c.Trim()).ToList();
        if (!Lexer.IsName(table) || columns.Any(c => !Lexer.IsName(c))) throw new SyntaxException($"write the table and the columns its rows are given by: given TABLE show COLUMN, COLUMN (this is: given {text})");
        return new RowsSet(table, columns, at);
    }
}

/// <summary>
/// `scenario NAME`: the book as it would be with other values, each a line `given VALUE = FORMULA` under it. The
/// book is not changed: the scenarios are calculated beside it and laid out side by side (the table `scenarios`: a
/// row for each value that comes out otherwise in one of them, a column for the book as written and for each scenario).
/// <code>
/// scenario 楽観
///   given 売上 = 1200万円
///   given 原価率 = 55%
/// </code>
/// </summary>
public sealed class ScenarioDecl(string name, Statement at)
{
    public string Name => name;
    public Statement At => at;
    /// <summary>`scenario NAME "LABEL"`: what its column is headed, where the name is not what to call it. Null: its name. DESIGN.md §11.491.</summary>
    public string? Label { get; init; }
    /// <summary>What it is called where it is shown: its label, else its name.</summary>
    public string Shown => Label ?? name;
    /// <summary>`note "…"` under it: what it is for, said where its column is shown. DESIGN.md §11.497.</summary>
    public string? Note { get; set; }
    public List<ValueSet> Sets { get; } = [];
    public List<RowsSet> Rows { get; } = [];
    /// <summary>`exclude none`: every cell the tables leave out (`exclude`) used again.</summary>
    public bool KeepExcluded { get; set; }
}

/// <summary>
/// `places NAME N` (so many places after the point) or `sig NAME N` (so many significant figures): how a column or a
/// value is shown, `9.00` and `0.0350`. How it is shown, not what it is: what it calculates with is the number as it is.
/// DESIGN.md §11.202.
/// </summary>
public sealed record DigitsDecl(int N, bool Sig, Statement At);

/// <summary>`exclude COLUMN, … where CONDITION "WHY"` under a table.</summary>
public sealed record ExcludeDecl(List<string> Columns, Formula Condition, string Reason, Statement At);

/// <summary>
/// `test NAME`, `test NAME "WORDS"`: what the book must come to when its values are these. Where a `check` is about the data (it holds
/// or not as the files are), a test is about the formulas: it holds whatever the book's own values are, and tells
/// when a formula was changed into one that calculates something else.
/// <code>
/// test 通常 "通常の利益計算"
///   given 売上 = 1000万円
///   given 原価率 = 60%
///   expect 利益 = 200万円
/// </code>
/// A line each, as every line of a book is: what a scenario gives and what a test gives are written alike, `given …`.
/// </summary>
public sealed class TestDecl(string name, Statement at)
{
    /// <summary>The name it is asked for by (the book as the test has it), and said by in a finding.</summary>
    public string Name => name;
    public Statement At => at;
    /// <summary>`test NAME "WORDS"`: what it tests, in words. Null: its name says it. DESIGN.md §11.491.</summary>
    public string? Title { get; init; }
    /// <summary>What it is called where it is shown: its words, else its name.</summary>
    public string Shown => Title ?? name;
    /// <summary>`note "…"` under it: why it is tested, said with the test where it does not pass. DESIGN.md §11.497.</summary>
    public string? Note { get; set; }
    public List<ValueSet> Given { get; } = [];
    public List<RowsSet> Rows { get; } = [];
    public List<Expectation> Expect { get; } = [];
}

/// <summary>
/// `expect CONDITION` under a test: what must hold of the book with the test's values, any condition, as a `check`
/// says one (`expect 利益 = 200万円`, `expect 判定 = "合格"`, `expect all(明細, 金額 > 0円)`). Of one that compares, its two
/// sides and what stands between them, as written: a test that fails says both.
/// </summary>
public sealed record Expectation(string Text, string Left, string? Op, string? Right, Statement At)
{
    public static Expectation Read(string text, Statement at)
    {
        var formula = ExprParser.Parse(text);
        return formula.Root is BinaryExpr { Op: "=" or "!=" or "<" or "<=" or ">" or ">=" } compared
            ? new Expectation(text, formula.Slice(compared.Left).Trim(), compared.Op, formula.Slice(compared.Right).Trim(), at)
            : new Expectation(text, text, null, null, at);
    }
}

/// <summary>
/// `solve NAME`: values of the book to be found, so that conditions hold and, when one is said, something is as
/// large or as small as it can be.
/// <code>
/// solve 配分
///   vary 設計工数, 実装工数, 試験工数
///   maximize 利益
///   subject to 総費用 &lt;= 450万円
///   subject to 試験工数 &gt;= 実装工数 * 0.3
/// </code>
/// The book is not calculated by solving: the values varied are numbers written in it (`value 設計工数 = 12人日`), and
/// solving (a command: `soro solve`, the tool soro_solve, the editor's CodeLens) writes other numbers there. So a book
/// is calculated as fast as ever and comes to the same every time, and the block stays as the record of what was asked.
/// </summary>
public sealed class SolveDecl(string name, Statement at)
{
    public string Name => name;
    public Statement At => at;
    /// <summary>The values that may be changed.</summary>
    public List<string> Vary { get; } = [];
    /// <summary>Those of them that are whole numbers (`vary 人数 : int`): people, machines, days that are not shared.</summary>
    public HashSet<string> Whole { get; } = [];
    /// <summary>`maximize` or `minimize`, with what; null when the conditions alone are to be met.</summary>
    public string? Sense { get; set; }
    public string? Objective { get; set; }
    public Statement? ObjectiveAt { get; set; }
    /// <summary>The conditions, each as written, with its two sides and what stands between them (&lt;=, &gt;=, =).</summary>
    public List<SolveCondition> Conditions { get; } = [];
    /// <summary>`note "…"` under it: what is asked and why, said where the solve is. DESIGN.md §11.497.</summary>
    public string? Note { get; set; }
}

public sealed record SolveCondition(string Text, string Left, string Op, string Right, Statement At)
{
    /// <summary>A comparison of two formulas: `総費用 &lt;= 450万円`. (`&lt;` and `&gt;` are refused: they were read as
    /// `&lt;=` and `&gt;=`, without a word, and of a value that must be whole `x &lt; 5` then let 5 through. DESIGN.md §11.293.)</summary>
    public static SolveCondition Read(string text, Statement at)
    {
        var formula = ExprParser.Parse(text);
        if (formula.Root is BinaryExpr { Op: "<" or ">" } strict)
            throw new SyntaxException($"a solve finds values up to a bound, the bound itself too: write `A {strict.Op}= B` (of whole numbers, the last that is allowed: `x <= 4` for less than 5)");
        if (formula.Root is not BinaryExpr { Op: "<=" or ">=" or "=" } compared)
            throw new SyntaxException($"a condition compares two things: write `A <= B`, `A >= B` or `A = B` (this is: {text})");
        return new SolveCondition(text, formula.Slice(compared.Left), compared.Op, formula.Slice(compared.Right), at);
    }
}

/// <summary>
/// What a chart is drawn in (`colors NAME`) and how (`style NAME`): two things apart, any colors with any style, as
/// Kakiwari has its colors apart from its theme. The colors are Kakiwari's presets by their names, so that a chart of a
/// book and a slide of a deck are of the same colors; `standard` is Soro's own, drawn on the ground of the editor.
/// </summary>
public static class ChartLooks
{
    public const string Standard = "standard";
    /// <summary>The sets of colors, in the order a reader turns through them (Kakiwari's order, after Soro's own).</summary>
    public static readonly string[] Colors = [Standard, "paper", "field", "classic", "calm", "vivid", "ocean", "slate", "dusk", "sakura", "ember", "night", "ink"];
    /// <summary>The shapes: as they come, round and thick, square, thin and bare.</summary>
    public static readonly string[] Styles = [Standard, "soft", "sharp", "fine"];
    public static string[] Of(string what) => what == "colors" ? Colors : Styles;

    /// <summary>The name a `colors` or `style` line says, when it is one there is.</summary>
    public static string Named(string what, string rest)
    {
        string name = rest.Trim();
        if (!Of(what).Contains(name)) throw new SyntaxException($"{(name.Length == 0 ? $"`{what}` needs a name" : $"'{name}' is not a set of {(what == "colors" ? "colors" : "shapes")}")}: write `{what}` and one of {string.Join(", ", Of(what))}");
        return name;
    }
}

/// <summary>
/// `unit 円`, `unit 人月 = 20人日` at the margin: a unit of the book's own, and how many of another one of it is. A unit
/// is a name of the book, said before it is written after a number or as a type: `: 園` beside `: 円`, `: integer` and
/// `: level` were units nobody had said, and their columns numbers of them. DESIGN.md §11.489.
/// </summary>
/// <param name="Times">How many of <paramref name="Of"/> one of it is; null: a unit of its own kind.</param>
public sealed record UnitDecl(string Name, Statement At, decimal? Times = null, Unit? Of = null);

public sealed class BookDecl
{
    /// <summary>`unit NAME` at the margin, by name: the units of the book beside those Soro knows (the SI's, the litre, the words of time).</summary>
    public Dictionary<string, UnitDecl> Units { get; } = new(StringComparer.Ordinal);

    /// <summary>`places g 2`, `sig g 3` at the margin: how many digits its values are shown with, by name. DESIGN.md §11.202.</summary>
    public Dictionary<string, DigitsDecl> Digits { get; } = [];

    /// <summary>
    /// The columns and the subsets whose line could not be read (`col`, `subset`, `find`, `format` …), by table (a subset of no
    /// table as well, its rows being read by its name anywhere): what speaks of one is not said again (`'タイムアウト' has no column
    /// '区間'` beside the finding of the line itself: one mistake, one finding. DESIGN.md §11.111, §11.416).
    /// </summary>
    public HashSet<(string Table, string Column)> UnreadColumns { get; } = [];

    /// <summary>
    /// `mark at FILE:LINE, …` at the margin: rows of the files that are bookmarked, in every table of the book that reads
    /// them (a row of a file is the same row whichever table shows it). A mark by a condition stands under its table.
    /// </summary>
    public List<MarkDecl> Marks { get; } = [];
    /// <summary>`times "MM-dd HH:mm:ss"` under `book`: how a time is written where a text quotes one alone. Null: as everywhere.</summary>
    public string? Times { get; set; }
    /// <summary>`spans "d日h時間m分s秒"` under `book`: the words a length of time is said with where a text quotes one (days, hours, minutes, seconds), its two largest parts as ever. Null: d, h, min, s.</summary>
    public string[]? Spans { get; set; }
    /// <summary>`holidays 祝日` under `book`: the table whose dates are no working days, for workday, workdays and isWorkday. Null: none (only the weekend). DESIGN.md §11.247.</summary>
    public string? Holidays { get; set; }
    /// <summary>`weekend Sat, Sun` under `book`: the days of the week that are no working days, as written. Null: Saturday and Sunday. DESIGN.md §11.247.</summary>
    public string? Weekend { get; set; }
    /// <summary>`readonly` under `book`: no table of the book is changed from its preview.</summary>
    public bool ReadOnly { get; set; }
    /// <summary>
    /// `folder "C:/…/Logs"` at the margin: the folder a file a table names (`from …`) is found in, when its path is not
    /// whole; itself found from the book's folder when it is not whole. Null: the book's folder. DESIGN.md §11.101.
    /// </summary>
    public string? Folder { get; set; }
    /// <summary>
    /// `folder steinberg "C:/…/Steinberg"` at the margin, as often as there are folders: a folder by a name, and a
    /// table says which its files are in, `from steinberg "Activation Manager/Logs/*.txt"`. (A book of two folders
    /// wrote one long path five times. DESIGN.md §11.166.)
    /// </summary>
    public Dictionary<string, string> Folders { get; } = [];
    /// <summary>`use "common/uipath.soro"` at the margin: the books whose tables, values, checks… are this one's too, as written. DESIGN.md §11.232.</summary>
    public List<(string Written, Statement At)> Uses { get; } = [];
    /// <summary>What is written before a file's path of a named folder, until the folder is known: the name between two of these.</summary>
    public const char InFolder = '\u0002';
    /// <summary>`zone +09:00` under `book`: the clock every time of the book is told by. Those written without a zone are of it (a table says another by `written`), those written with another are moved to it. DESIGN.md §11.102, §11.178.</summary>
    public string? Zone { get; set; }
    /// <summary>The zone was said as `zone local`: this machine's, whatever it comes to.</summary>
    public bool ZoneLocal { get; set; }
    /// <summary>`mask secrets` under `book`: what looks like a secret is hidden wherever the book is shown, its tables, values, texts and findings. DESIGN.md §11.121.</summary>
    public bool MaskSecrets { get; set; }
    public string? Title { get; set; }
    public string? Note { get; set; }
    /// <summary>`colors NAME` and `style NAME` under `book`: for every chart of the book that does not say its own.</summary>
    public string? Colors { get; set; }
    public string? Style { get; set; }
    public List<ValueDecl> Values { get; } = [];
    public List<TableDecl> Tables { get; } = [];
    /// <summary>The tables made of the questions of groups its aggregates go over (<see cref="GroupsAsked"/>): calculated as the others, and in no list of the book's tables.</summary>
    public List<TableDecl> TablesAsked { get; } = [];
    public List<CheckDecl> Checks { get; } = [];

    public List<ViewDecl> Views { get; } = [];
    public List<ChartDecl> Charts { get; } = [];
    public List<FitDecl> Fits { get; } = [];
    public List<PageDecl> Pages { get; } = [];
    public List<SolveDecl> Solves { get; } = [];
    public List<ScenarioDecl> Scenarios { get; } = [];
    public List<TestDecl> Tests { get; } = [];

    /// <summary>The texts written at the margin (`about`), in order: the book's own, shown with every table.</summary>
    public List<TextDecl> Texts { get; } = [];
}

/// <summary>
/// `view NAME from TABLE`: the rows of a table laid out across the values of one of its key
/// columns (`across 月`), with some of its columns under each (`show 実績, 予算`).
/// </summary>
public sealed class ViewDecl(string name, string source, Statement at)
{
    public string Name => name;
    public string Source => source;
    public Statement At => at;
    public string? Across { get; set; }
    public List<string> Show { get; } = [];
    public string? Note { get; set; }
    public List<TextDecl> Texts { get; } = [];

    /// <summary>`stripes blue`: the shade of every other row, as a table says it (one of <see cref="TableDecl.Shades"/>).</summary>
    public string? Stripes { get; set; }
}

/// <summary>
/// `fit NAME from TABLE`: the straight line that lies nearest the rows of a table (least squares), `y` against `x`,
/// each a column or a formula of the row. Read by its name: `NAME.slope`, `NAME.intercept`, `NAME.r`, `NAME.at(x)`,
/// `NAME.xAt(y)`; with `by COLUMN`, a line for each value of the column, `NAME["A"].slope`. DESIGN.md §11.188.
/// <code>
/// fit 検量線 from 標準液
///   y 吸光度
///   x 濃度
/// </code>
/// </summary>
public sealed class FitDecl(string name, string source, Statement at)
{
    public string Name => name;
    public string Source => source;
    public Statement At => at;
    public Formula? Y { get; set; }
    public Formula? X { get; set; }
    /// <summary>`where CONDITION`: only those rows (several lines: all of them hold).</summary>
    public Formula? Where { get; set; }
    /// <summary>`weight FORMULA`: how much each row counts (1 / its error squared).</summary>
    public Formula? Weight { get; set; }
    /// <summary>`through origin`: the line goes through 0, 0 (no intercept is found).</summary>
    public bool Origin { get; set; }
    /// <summary>`by COLUMN, …`: a line for each value of these columns.</summary>
    public List<string> By { get; } = [];
    public string? Note { get; set; }

    /// <summary>What a fit is read by, after a point: each a number (or empty, where it cannot be told).</summary>
    public static readonly string[] Parts = ["slope", "intercept", "r", "r2", "n", "skipped", "slopeError", "interceptError", "xMin", "xMax"];
    /// <summary>What a fit calculates of a number given it: `NAME.at(x)` the y of the line there, `NAME.xAt(y)` the x where the line is at that y, `NAME.xAtError(y, m)` the standard error of that x (y the mean of m measurements), `NAME.inRange(x)` whether x is among the points.</summary>
    public static readonly string[] Calls = ["at", "xAt", "xAtError", "inRange"];
}

/// <summary>
/// `chart NAME from TABLE`: columns of a table drawn as bars or as lines (`bar 金額`, `line 実績, 予算`),
/// one mark for each row, or with `by 科目` one series for each value of a column. `x 月` names the
/// column along the bottom when the table's key is not it.
/// </summary>
public sealed class ChartDecl(string name, string source, Statement at)
{
    public string Name => name;
    public string Source => source;
    public Statement At => at;
    /// <summary>The kinds of chart there are, in the order a reader turns through them: said under the chart, `kind bar` (a chart says one).</summary>
    /// (Those that draw alike stand together: bars side by side and stacked, a line and the area under it, then the pie.)
    public static readonly string[] Kinds = ["bar", "barh", "stack", "hist", "line", "area", "scatter", "pie"];
    public string Kind { get; set; } = "bar";
    /// <summary>The `kind` line, when the chart has one.</summary>
    public Statement? KindAt { get; set; }
    /// <summary>`colors NAME` and `style NAME` under the chart: its own, over the book's (see <see cref="ChartLooks"/>).</summary>
    public string? Colors { get; set; }
    public string? Style { get; set; }
    /// <summary>`y COLUMN, …`: the columns drawn. `y *`: every column of numbers the table shows but its keys and what goes along the bottom (a pivot spread `across`: its columns are what the data has). A chart says one of the two. DESIGN.md §11.491.</summary>
    public List<string> Values { get; } = [];
    /// <summary>A `y` line was written, read or not: what is wrong with it is said of it, once.</summary>
    public bool YSaid { get; set; }
    /// <summary>`y *` was said: every column of numbers.</summary>
    public bool Every => Values is ["*"];
    public string? By { get; set; }
    public string? X { get; set; }
    public string? Note { get; set; }
    public List<TextDecl> Texts { get; } = [];
    /// <summary>`line 回帰線` under a `kind scatter`: the columns drawn as a line through the points of the others (a fitted line). DESIGN.md §11.186.</summary>
    public List<string> Lines { get; } = [];
    /// <summary>`fit 検量線` under a `kind scatter`: the fits whose lines are drawn through the points. DESIGN.md §11.188.</summary>
    public List<string> Fits { get; } = [];
    /// <summary>`chart NAME "TITLE" from …`, `xlabel "…"`, `ylabel "…"`: what stands over the chart in place of its name, along its bottom and up its side.</summary>
    public string? Title { get; set; }
    public string? XLabel { get; set; }
    public string? YLabel { get; set; }
    /// <summary>`xmin 0`, `ymin 0`: where the axis begins at most (it runs further when the numbers do). DESIGN.md §11.200.</summary>
    public decimal? XMin { get; set; }
    public decimal? YMin { get; set; }
    /// <summary>`legend "測定値", "最小二乗直線"`: what each of the things drawn is called, in the order they are drawn.</summary>
    public List<string> Legend { get; } = [];
    /// <summary>`bins 0.05s` under a `kind hist`: how wide each bin is, and in what (empty: as the values are). Null: a width found from the values. DESIGN.md §11.242.</summary>
    public decimal? Bins { get; set; }
    public string BinsUnit { get; set; } = "";
    /// <summary>`error 周期の誤差`: the columns of how far each value of `y` may be off, one for each, in that order; drawn as a bar through the point, from value − error to value + error. DESIGN.md §11.243.</summary>
    public List<string> Errors { get; } = [];
    /// <summary>`xlog`, `ylog`: the axis in powers of ten (1, 10, 100 as far apart). DESIGN.md §11.243.</summary>
    public bool XLog { get; set; }
    public bool YLog { get; set; }
}
