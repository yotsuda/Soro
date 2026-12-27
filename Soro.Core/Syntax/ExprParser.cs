using System.Globalization;
using System.Text.RegularExpressions;

namespace Soro.Syntax;

/// <summary>
/// Expressions, loosest first: `??`, or, and, not, comparison, + -, * /, unary -, then names,
/// calls and literals.
/// </summary>
public sealed class ExprParser
{
    public static readonly string[] Aggregates = ["sum", "count", "avg", "min", "max", "median", "percentile", "product", "countNumbers", "countDistinct", "list", "listDistinct", "stdev", "stdevp", "var", "varp", "only", "cumsum", "prev", "next", "rank"];
    /// <summary>The aggregates that may be of the last rows up to this one: `avg(売上 sort 月 last 3)` (DESIGN.md §11.244).</summary>
    public static readonly string[] OfTheLast = ["sum", "count", "avg", "min", "max", "median", "percentile", "product", "countNumbers", "countDistinct", "stdev", "stdevp", "var", "varp"];
    static readonly string[] Reserved = ["where", "by", "sort", "and", "or", "not", "has"];

    /// <summary>Whether a word is one a formula keeps for itself: no name of a unit.</summary>
    internal static bool IsReserved(string word) => Reserved.Contains(word);

    /// <summary>An order is said one way: as it goes, or `desc`. (`sort A asc` was read as `sort A`, where an aggregate's `sort` refused it.)</summary>
    public const string NoAsc = "`asc` is not written: `sort A` goes from the smallest up as it is (`sort A desc`: the largest first)";
    /// <summary>The aggregates that, given two values or more, are of those values of the row: avg(a, b, c).</summary>
    public static readonly string[] AcrossTheRow = ["sum", "avg", "min", "max", "median", "stdev", "stdevp", "var", "varp", "product", "countNumbers"];
    /// <summary>The words a formula goes on with after what it has read (`a and b`, `明細 where …`): not `not`, which only begins one.</summary>
    public static readonly string[] GoesOn = ["where", "same", "by", "sort", "and", "or", "has"];
    static readonly string[] Comparisons = ["=", "!=", "<", "<=", ">", ">="];

    readonly List<Token> _tokens;
    int _pos;

    // How deep the formula is nested, and how many operators it has: each a step deeper for whatever goes through it (the
    // parser, the calculation), and too many of them would use up the stack and end the server, not say what is wrong.
    // No formula written by hand comes near either.
    const int Deepest = 100, MostOperators = 500;
    int _depth, _operators;

    T Deeper<T>(Func<T> read)
    {
        if (++_depth > Deepest) throw new SyntaxException($"the formula is nested too deeply (more than {Deepest} parentheses, `not` or `-` inside one another)");
        try { return read(); } finally { _depth--; }
    }

    // (`counted: false`: the `or` that joins the values of a list, `重さ in ("A", "B", …)`: the list is one operator for
    // each value. Counted, its `or` and its `=` both, a list of 251 values was refused as "too long".)
    BinaryExpr Binary(string op, Expr left, Expr right, bool counted = true)
    {
        if (counted && ++_operators > MostOperators) throw new SyntaxException($"the formula is too long (more than {MostOperators} operators): calculate it in parts, as columns or values");
        return new BinaryExpr(op, left, right, left.Start, right.End);
    }

    ExprParser(List<Token> tokens) => _tokens = tokens;

    // The formula as written: for what a refusal says of it in its own words.
    string _text = "";

    /// <summary>The words of a formula's grammar, as against its names: what completion may offer where the parser takes one.</summary>
    public static readonly string[] Words =
        ["where", "same", "by", "sort", "desc", "last", "weight", "and", "or", "not", "in", "is", "empty", "has", "any", "all", "word", "starts", "ends", "line",
         "after", "before", "during", "at", "around", "within", "rows", "to", "next", "gap", "usual", "this", "true", "false"];

    /// <summary>
    /// The words of <see cref="Words"/> that the parser takes after <paramref name="text"/> (a formula up to the cursor, at a
    /// blank or a bracket): a word is taken where the reading goes past it, and is not read as any name would be read there
    /// (where a name may stand, `desc` is a name). So what completion offers is what the grammar is, and cannot be left
    /// behind by it. <paramref name="calls"/>: the names that are called too (`any(…)`, `next(…)`), offered as words only
    /// where no name stands.
    /// </summary>
    public static (List<string> Words, bool NameStands) WordsAt(string text, ISet<string> calls)
    {
        const int Whole = int.MaxValue, Nowhere = int.MaxValue - 1;
        // How far the reading went, from the end of what was tried, and what it said there (the word tried put back as a
        // name, so two readings compare). Read whole, or stopped where no place is said.
        (int At, string Said) Read(string tried, string after)
        {
            try { Parse(text + tried + " " + after + " "); return (Whole, ""); }
            catch (SyntaxException e) { return (e.From < 0 ? Nowhere : e.From - text.Length - tried.Length, e.Message.Replace($"'{tried}'", "'_'").Replace($"`{tried}`", "`_`")); }
        }
        const string Name = "zq_name";
        // Where even a word the grammar keeps for itself is read as a name (the unit after `in`: `長さ in m`), any name
        // stands, and no word of the grammar is offered.
        if (Read("where", "").At == Whole) return ([], true);
        bool nameStands = Read(Name, "").At > 0;
        // (What may follow a word: nothing yet, a text, a number, a length of time; after a value, a list too, and after its
        // `not`, what it goes on with: `not in (…)`, `not has …`. Where a name stands, a word before a list would be read as
        // a call.)
        string[] followers = nameStands ? ["", "\"x\"", "1", "1s"] : ["", "\"x\"", "(\"x\")", "1", "1s"];
        var asName = followers.Select(f => Read(Name, f)).ToList();
        var taken = new List<string>();
        foreach (var w in Words)
        {
            var read = (w is "not" or "line" && !nameStands ? [.. followers, "in (\"x\")", "has \"x\""] : followers).Select(f => Read(w, f)).ToList();
            // (Stopped before the word, or at it, whatever follows: not taken. At the end, where more is wanted, or read whole,
            // with what may follow it: taken. `in` and `not` after a value are read only with a list or `has` after them.)
            if (read.All(r => r.At < 0)) continue;
            // Where a name stands, a word is one only if something after it is read otherwise than after a name. A word that
            // is called too (`any(…)`) is offered there as what is called; and where a value stands, `empty`, `true` and
            // `false` are not offered (whether a cell holds nothing is asked with `is empty`, after a name).
            if (nameStands && (read.Take(asName.Count).SequenceEqual(asName) || calls.Contains(w) || w is "empty" or "true" or "false")) continue;
            taken.Add(w);
        }
        return (taken, nameStands);
    }

    /// <summary>
    /// The functions only the book's own formulas call: what a `pair` (`ended`), a `compare` (`agree`, `compared`,
    /// `differing`) and `line has` (`lineHas`) are read as. Written by hand they are no functions (one way to write each).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Inner = new Dictionary<string, string>
    {
        ["ended"] = "`end` under a `pair` says what ends a row: its column of the row that ends it is the pair's",
        ["lineHas"] = "what one line of a text holds is written `message line has \"x\"`",
        ["agree"] = "a `compare` is a check of the book itself: whether its two tables agree is said by it",
        ["compared"] = "a `compare` gives each row its `state` (same, differs, only in …)",
        ["differing"] = "a `compare` gives each row its `differs`, the columns that are not the same",
        [RowsBegan] = "a row of a pivot is told in time by the first of the rows it is made of: as a column, `col NAME = min(TIME)`",
        [Moments] = "several moments are written after `around`, with commas: around A, B within 1s",
        [RowsKept] = "the times of the rows of a table a condition keeps are written after `around`: around (jobs where ended is empty).began within 1s",
        [RowsFrom] = "the rows so many rows from one are written `after ROW within 3 rows`, `before ROW within 3 rows`, `around ROW within 3 rows`",
        [Weighted] = "how much each row counts in an average is written after what is averaged: avg(price weight qty)",
    };

    /// <summary>
    /// The name of what `avg(X weight W)` gathers: Args the value and its weight, each a formula of the row. No value
    /// of its own: the average reads the two (Workbook.WeightedAverage). DESIGN.md §11.495.
    /// </summary>
    public const string Weighted = "weighted";

    /// <summary>What a pivot's column of when each of its rows began calls (BookParser.RowsBegan): the time of the first of the rows a row is made of.</summary>
    public const string RowsBegan = "rowsBegan";

    /// <summary>The name of the moments `(T where C).COLUMN` of `around`: Arg the column, Where the condition.</summary>
    public const string RowsKept = "rowsKept";

    /// <summary>
    /// `around A, B within 30s` (or `before 10s after 3min`) as a table's `where` ends with it and a question asks it:
    /// read as after a condition in a formula, its Root the `around` (DESIGN.md §11.350). Thrown: what cannot be read.
    /// </summary>
    public static Formula Around(string text)
    {
        try
        {
            var parser = new ExprParser(Lexer.Tokenize(text)) { _text = text };
            if (!parser.IsWord("around")) throw parser.Here("write: around MOMENTS within 30s");
            var around = parser.InTime(null);
            if (parser.Cur.Kind != Tok.End) throw parser.Here($"unexpected '{parser.Cur.Text}'");
            return new Formula(around, text) { Groups = parser._groups };
        }
        catch (OverflowException) { throw new SyntaxException(Lexer.TooLarge) { Formula = text }; }
        catch (SyntaxException e) when (e.Formula == null) { throw new SyntaxException(e.Message, e.Inner) { Formula = text, From = e.From, To = e.To }; }
    }

    /// <summary>
    /// The name of `after ROW within 3 rows`, `before …`, `around …` (or `around … before 1 rows after 5 rows`): how far is
    /// said in rows, not in time. Args what it is told from (<see cref="Moments"/>: several), how many rows before it and
    /// how many after; By the keys of a `same` straight after it, the rows alike it counted alone;
    /// <see cref="CallExpr.Side"/> the word it is written with. DESIGN.md §11.409.
    /// </summary>
    public const string RowsFrom = "rowsFrom";

    /// <summary>Whether an expression is one of the words of time, said of the rows a condition is asked of: `after`, `before`, `during`, `around`, `at`.</summary>
    public static bool OfTime(Expr e) => e is CallExpr { IsAggregate: false, Name: "after" or "before" or "during" or "around" or "at" or RowsFrom };

    /// <summary>The name of what holds the moments of `around A, B within 1s` (the first argument of its `around`).</summary>
    public const string Moments = "moments";


    // Whether the formula is one the book writes itself (of a pair, a compare): it may call the functions of Inner.
    bool _made;

    /// <summary>A formula the book writes itself (of a pair, a compare): it may call what only the book calls (<see cref="Inner"/>).</summary>
    public static Formula Made(string text) => Parse(text, made: true);

    public static Formula Parse(string text) => Parse(text, made: false);

    static Formula Parse(string text, bool made)
    {
        if (text.Trim().Length == 0) throw new SyntaxException("an expression is missing") { Formula = text };
        try
        {
            try
            {
                var parser = new ExprParser(Lexer.Tokenize(text)) { _text = text, _made = made };
                // `重さ >= "Warn" during 途絶`, `after 再起動 before 起動失敗`: after a condition of a row, or alone, when
                // its row is: after (before) a row or a time, during a row of a pair, by the time of its table. As
                // the conditions of an aggregate go on (`count(robot where … after 再起動)`), so a `where` of a table,
                // a pivot and a question does, at its end. DESIGN.md §11.170.
                var root = parser.Condition();
                if (parser.Cur.Kind != Tok.End) throw parser.Here($"unexpected '{parser.Cur.Text}'");
                return new Formula(root, text) { Groups = parser._groups };
            }
            catch (OverflowException) { throw new SyntaxException(Lexer.TooLarge); }
        }
        // What another language writes otherwise, told how Soro writes it: only when the formula cannot be read, so a column
        // named `like` is no matter (DESIGN.md §11.95).
        // (Each is said of a formula, SR111, at the place the reading stopped when there is one: of this one, or of one
        // read inside it that said so already. DESIGN.md §11.223.)
        catch (SyntaxException e) when (Elsewhere(text) is { } how) { throw new SyntaxException($"{e.Message}: {how}", e.Inner) { Formula = e.Formula ?? text, From = e.From, To = e.To }; }
        catch (SyntaxException e) when (e.Formula == null) { throw new SyntaxException(e.Message, e.Inner) { Formula = text, From = e.From, To = e.To }; }
    }

    // The ways of other languages (SQL, C#, KQL, JavaScript) an AI writes from habit, and how Soro writes each.
    static readonly (Regex Written, string How)[] OtherWays =
    [
        (new(@"<>"), "`<>` is not how Soro says \"not equal\": write `!=` (kind != \"RES\"), or `not (A = B)`"),
        (new(@"={2,}"), "`=` compares, once: status = 401"),
        (new(@"&&"), "write `and`"),
        (new(@"\|\|"), "write `or`"),
        (new(@"=~"), "write `has` (the text anywhere, large and small letters alike), or match(A, \"REGEX\")"),
        (new(@"!\s*has\b"), "write `not has`: form not has \"Heartbeat\""),
        (new(@"!(?!=)"), "write `not (…)`; `!=` is not equal"),
        (new(@"\bis\s+not\s+null\b", RegexOptions.IgnoreCase), "write `A is not empty`"),
        (new(@"\bis\s+null\b", RegexOptions.IgnoreCase), "write `A is empty`"),
        (new(@"\blike\b", RegexOptions.IgnoreCase), "there is no `like`: `A has \"text\"` (anywhere in it), or match(A, \"^x\") for a pattern"),
        (new(@"\bcontains\b"), "write `has`: A has \"text\""),
        (new(@"\bbetween\b", RegexOptions.IgnoreCase), "write `A >= 1 and A <= 2`"),
        (new(@"'"), SingleQuotes),
        (new(@"\(\s*\*\s*\)"), "count() counts the rows: write count(), not count(*)"),
        (new(@"\border\s+by\b", RegexOptions.IgnoreCase), "write `sort A desc` (and `top N` for so many): TABLE where … sort A desc top 10"),
        (new(@"\blimit\s+\d", RegexOptions.IgnoreCase), "write `top N`: TABLE sort A desc top 10"),
        (new(@"\bhaving\b", RegexOptions.IgnoreCase), "`having` is of a question that groups, after its keys, of what is shown by its name or of each group's rows: TABLE show n = count() by A having n > 1, … having count() > 1. In the book, what each group comes to is a pivot (`col n = count()`), and a table from it chooses: `table NAME from PIVOT`, `where n > 1`. Of an aggregate over the groups of a table, after its keys too: count(TABLE by A having count() > 1)"),
        (new(@"\bdistinct\b", RegexOptions.IgnoreCase), "each value once, with how many: TABLE by A"),
        (new(@"^\s*[\p{L}_][\p{L}\p{Nd}_]*\s*\|"), "a question is one line, not a pipe: TABLE show A, B where … sort A desc top 10"),
    ];

    // (Of what stands outside the texts in double quotes: `"wow!"` is no `!`.)
    static string? Elsewhere(string text)
    {
        var bare = Lexer.WithoutTexts(text);
        var how = OtherWays.FirstOrDefault(w => w.Written.IsMatch(bare)).How;
        // (The text that was written, in double quotes: `helm['Helm/x.log:3']` answered with "401" was a moment's doubt
        // whether it spoke of this line.)
        return how == SingleQuotes && Regex.Match(bare, "'([^']+)'") is { Success: true } written ? $"text is written in double quotes: \"{written.Groups[1].Value}\"" : how;
    }

    const string SingleQuotes = "text is written in double quotes: \"401\"";

    Token Cur => _tokens[_pos];
    bool IsSym(string s) => Cur.Kind == Tok.Sym && Cur.Text == s;
    bool IsWord(string s) => Cur.Kind == Tok.Name && Cur.Text == s;
    Token Take() => _tokens[_pos++];

    void Expect(string sym)
    {
        if (!IsSym(sym)) throw Here($"expected '{sym}' but found '{(Cur.Kind == Tok.End ? "the end of the line" : Cur.Text)}'");
        _pos++;
    }

    // What an aggregate puts its rows in order by, after `sort` (or of `largest`, after the comma): a column's name, or a
    // formula of the row, `cumsum(金額 sort 時刻.date)`, `largest(沈黙, 後 - 前)`. A formula is sorted by the column the book
    // makes of it under the table the aggregate goes over, `sort: 時刻.date` (BookParser.SortColumns), and so goes the way
    // a column does, kept and worked out again as one. It was "expected ')'": a `sort` line takes a formula, and within an
    // aggregate the same word took a name alone. DESIGN.md §11.342.
    string SortedBy(string of)
    {
        if (Cur.Kind != Tok.Name && !IsSym("(") && !IsSym("-") && Cur.Kind is not (Tok.Number or Tok.String)) throw Here($"expected what to sort by, a column or a formula, but found '{(Cur.Kind == Tok.End ? "the end of the line" : Cur.Text)}'");
        if (Cur.Kind == Tok.Name && Reserved.Contains(Cur.Text)) throw Here($"expected what to sort by, a column or a formula, but found '{Cur.Text}'");
        // (A value to put in order by, or a comparison, false before true, as a `sort` line takes one. `and` and `or` end
        // it, as they do the rest of the aggregate.)
        // (A column named `same`, turned around: no `same` clause stands after `sort`, and `desc` is no key of one. It was
        // read as one and refused, where `sort same` alone, `by same` and `where same = 1` read the column.)
        if (IsWord("same") && (At(1, "desc") || At(1, "asc"))) return Take().Text;
        var e = Deeper(Compared);
        if (e is PathExpr { Segs: [NameSeg one] }) return one.Name;
        static bool SaysThis(Expr? x) => x switch
        {
            PathExpr { Segs: [NameSeg { Name: "this" }, ..] } => true,
            MemberExpr m => SaysThis(m.Of),
            UnaryExpr u => SaysThis(u.Operand),
            BinaryExpr b => SaysThis(b.Left) || SaysThis(b.Right),
            CallExpr c => SaysThis(c.Arg) || SaysThis(c.Where) || c.Args.Any(SaysThis),
            _ => false,
        };
        if (SaysThis(e)) throw SyntaxException.At($"within {of}(…), what its rows are put in order by is the same for every row that asks: `this.` is not read there", e.Start, e.End);
        if (e is CallExpr { IsAggregate: true }) throw SyntaxException.At($"within {of}(…), the rows are put in order by a formula of each of them, not by an aggregate of them all. What an aggregate tells of each row is a column of the table (`col NAME = {System.Text.RegularExpressions.Regex.Replace(_text[e.Start..e.End], @"\s+", " ").Trim()}` under it), and the order is by that column", e.Start, e.End);
        return BookParser.SortedBy + System.Text.RegularExpressions.Regex.Replace(_text[e.Start..e.End], @"\s+", " ").Trim();
    }

    // A key of `by` within an aggregate or a window: a column's name, or a formula of the row, `count(logs where … by
    // find(内容, "WebClient({})"))`, `prev(内容 by 元.lower())`. The rows kept are those whose formula comes to what the
    // row that asks comes to by it. A formula is a column the book makes of it, `by: find(…)`, under the table the
    // aggregate goes over and under the one whose row asks (BookParser.WorkedColumns), and is matched as a column is.
    // It was "expected ')'": a question's `by` and a pivot's `rows` took a formula, and the same word here a name alone.
    // Soro-Lab r93, DESIGN.md §11.356.
    string KeyedBy(string of)
    {
        if (IsSym("(") && System.Text.RegularExpressions.Regex.Match(_text[Cur.Start..], @"^\(\s*([\p{L}_][\p{L}\p{Nd}_.]*(?:\s*,\s*[\p{L}_][\p{L}\p{Nd}_.]*)+)\s*\)") is { Success: true } several)
            throw Here($"keys more than one stand with commas between them, in no brackets: `{(_pos > 0 && _tokens[_pos - 1].Text == "by" ? "by" : "same")} {several.Groups[1].Value}`");
        if (Cur.Kind != Tok.Name && !IsSym("(") && !IsSym("-") && Cur.Kind is not (Tok.Number or Tok.String)) throw Here($"expected what to match by, a column or a formula, but found '{(Cur.Kind == Tok.End ? "the end of the line" : Cur.Text)}'");
        if (Cur.Kind == Tok.Name && Reserved.Contains(Cur.Text)) throw Here($"expected what to match by, a column or a formula, but found '{Cur.Text}'");
        // (`値 > 3`, a comparison, as a question's `by` takes one: the rows it comes to the same of. After a name, `=` is not
        // one: it gives a key a name there, which this `by` has none of; said by who reads on.)
        int from = _pos;
        var e = Deeper(Add);
        if (!(e is PathExpr { Segs: [NameSeg] } && IsSym("="))) { _pos = from; e = Deeper(Compared); }
        if (e is PathExpr { Segs: [NameSeg one] }) return one.Name;
        static bool SaysThis(Expr? x) => x switch
        {
            PathExpr { Segs: [NameSeg { Name: "this" }, ..] } => true,
            MemberExpr m => SaysThis(m.Of),
            UnaryExpr u => SaysThis(u.Operand),
            BinaryExpr b => SaysThis(b.Left) || SaysThis(b.Right),
            CallExpr c => SaysThis(c.Arg) || SaysThis(c.Where) || c.Args.Any(SaysThis),
            _ => false,
        };
        if (SaysThis(e)) throw SyntaxException.At($"within {of}(…), a key is read of the row that asks and of each row gone over alike: no `this.` there ({_text[e.Start..e.End].Replace("this.", "")})", e.Start, e.End);
        if (e is CallExpr { IsAggregate: true }) throw SyntaxException.At($"within {of}(…), a key is a formula of each row, not an aggregate of them all", e.Start, e.End);
        return BookParser.KeyedBy + System.Text.RegularExpressions.Regex.Replace(_text[e.Start..e.End], @"\s+", " ").Trim();
    }

    string ExpectName()
    {
        if (Cur.Kind != Tok.Name || Reserved.Contains(Cur.Text)) throw Here($"expected a name but found '{Cur.Text}'");
        return Take().Text;
    }

    // Wrong at the token the reading stopped at: its place in the formula (at its end, the last letter of it). §11.223.
    SyntaxException Here(string message) => Cur.Kind == Tok.End
        ? SyntaxException.At(message, Math.Max(0, Cur.Start - 1), Cur.Start)
        : SyntaxException.At(message, Cur.Start, Cur.End);

    Expr Coalesce() => Deeper(CoalesceIn);

    // A formula, and `after ROW`, `around ROW within 30s` … said after a condition: in brackets, in `if(…)` and after a `where`
    // as at the top of a formula. DESIGN.md §11.406.
    Expr Condition()
    {
        var read = Coalesce();
        while (AtInTime(alone: false)) read = InTime(read);
        return read;
    }

    Expr CoalesceIn()
    {
        var left = Or();
        while (IsSym("??")) { _pos++; var right = Or(); left = Binary("??", left, right); }
        return left;
    }

    Expr Or()
    {
        var left = And();
        while (IsWord("or")) { _pos++; var right = And(); left = Binary("or", Truth(left, "or"), Truth(right, "or")); }
        return left;
    }

    Expr And()
    {
        var left = Not();
        while (IsWord("and")) { _pos++; var right = Not(); left = Binary("and", Truth(left, "and"), Truth(right, "and")); }
        return left;
    }

    Expr Not()
    {
        if (!IsWord("not")) return Compare();
        int start = Take().Start;
        var operand = Truth(Deeper(Not), "not");
        return new UnaryExpr("not", operand, start, operand.End);
    }

    // A side of `and`, `or`, `not` that by its form is no true or false (a number, a text, a date, a length of time, a
    // month, or a sum of them) is refused where the formula is read. It was an error on a row only where it was asked:
    // `5 and A` on every row, `A and 5` only where A held, so the rows where A was false came to false with nothing
    // said, and a way that finds rows by the parts of a condition could say otherwise than one that asks each row. What
    // only the row tells (a column of numbers) is still said by the row. DESIGN.md §11.355.
    Expr Truth(Expr side, string op)
    {
        string? kind = side switch
        {
            NumberLit => "a number",
            TextLit => "a text",
            DateLit => "a date",
            DateTimeLit => "a date and time",
            SpanLit => "a length of time",
            MonthLit => "a month",
            BinaryExpr { Op: "+" or "-" or "*" or "/" or "^" } b => $"worked out with `{b.Op}`",
            UnaryExpr { Op: "-" } => "worked out with `-`",
            _ => null,
        };
        if (kind == null) return side;
        throw SyntaxException.At($"'{op}' needs true/false, but '{(side.End <= _text.Length ? _text[side.Start..side.End].Trim() : "it")}' is {kind}: a condition is a comparison (A > 0, A = \"x\"), a column of true and false, or `A is not empty`", side.Start, side.End);
    }

    // `empty`, or the text "": what `is empty` asks of a cell, never held against one with `=`.
    static bool Nothing(Expr e) => e is EmptyLit or TextLit { Value.Length: 0 };

    Expr Compare()
    {
        // `after 札`, `around 札 within 10s`, where a condition stands: one as any other, beside `and`, `or` and `not`, in
        // brackets and in `if(…)`. (After another condition they need no `and`: InTime.) They could begin a table's
        // `where` or follow an `and` there, and within an aggregate, `count(T where after 札)`, were "expected ')'".
        // Several in a row are one, `not after A before B` being neither. DESIGN.md §11.406.
        if (AtInTime(alone: true))
        {
            var time = Phrase();
            while (AtInTime(alone: false)) time = Phrase() is var also ? new BinaryExpr("and", time, also, time.Start, also.End) : time;
            return time;
        }
        return Compared();
    }

    // A comparison, or what may be one side of it: what `by` and `sort` go by, which is no `after …`.
    Expr Compared()
    {
        // (`logs where same id as 失敗`: `same` follows a row or a table named, and a condition of a table's rows names none. It was
        // "unexpected 'id'". Soro-Lab r119, DESIGN.md §11.417.)
        if (AtSame())
            throw Here($"`same {_tokens[_pos + 1].Text}` follows what it is the same as, a row (after spot same {_tokens[_pos + 1].Text}) or the table of an aggregate, whose rows are held against this one: the rows whose {_tokens[_pos + 1].Text} a row of another table has are `where any({(At(2, "as") && _tokens[_pos + 3].Kind == Tok.Name ? _tokens[_pos + 3].Text : "TABLE")} same {_tokens[_pos + 1].Text})`");
        var left = Add();
        // `長さ in m`: what is to its left, as so many of another unit of its kind (cm as m, ms as s, a length of time as
        // min). Before a comparison: `長さ in m > 0.5m`. DESIGN.md §11.190.
        while (IsWord("in") && _pos + 1 < _tokens.Count && _tokens[_pos + 1].Kind == Tok.Unit)
        {
            _pos++;
            var unit = Take();
            // (A unit is any name, but not a word the formula keeps for itself: `長さ in where …` was a unit called "where".)
            if (Reserved.Contains(unit.Text))
                throw SyntaxException.At($"'{unit.Text}' is a word of a formula, not a unit: write `in` and a unit as after a number, length in m, duration in min", unit.Start, unit.End);
            if (unit.Text != "%" && (!Unit.TryParse(unit.Text, out var parsed) || parsed.IsNone))
                throw new SyntaxException($"'{unit.Text}' is not a unit: write `in` and a unit as after a number, length in m, conc in mg/L, duration in min");
            left = new CallExpr("in", false, [left, new TextLit(unit.Text, unit.Start, unit.End)], null, null, [], null, left.Start, unit.End);
        }
        // (`id in 失敗.id`, SQL's `in (SELECT …)`: whether a row of the other table has the same is `any`, with `same`. It was
        // "unexpected 'in'". Soro-Lab r119, DESIGN.md §11.417.)
        int over = IsWord("in") ? 1 : IsWord("not") && At(1, "in") ? 2 : 0;
        if (over > 0 && _tokens[_pos + over] is { Kind: Tok.Name } those)
        {
            string its = At(over + 1, ".") && _tokens[_pos + over + 2] is { Kind: Tok.Name } column ? column.Text : "";
            throw SyntaxException.At(OneOfTheirs(Said(left, "COLUMN"), those.Text, its, over == 2), Cur.Start, those.End);
        }
        // `終了 is empty`, `終了 is not empty`: whether the cell holds nothing. Asked with a word of its own: it is no
        // comparison with a value (it is said of every cell, where a comparison is said of what a cell holds), and
        // `col 未完 = 終了 = empty` read as one thing given to two names. (It was `= empty` and `!= empty`. Soro-Lab r56,
        // DESIGN.md §11.288.)
        // (What is compared, where the word or sign that compares it stands, and whether it said `not`: for Chained.)
        var operand = left;
        int wordAt = Cur.Start, opAt = IsWord("not") && _pos + 1 < _tokens.Count ? _tokens[_pos + 1].Start : Cur.Start;
        string? word = null;
        bool negated = false;
        if (IsWord("is"))
        {
            _pos++;
            bool not = IsWord("not");
            if (not) _pos++;
            // (`hr is not 0x0`, "it has a value, and another than that": two conditions, and SQL's IS NOT takes the
            // empty cells where this was asked to leave them out. Said with the two. Soro-Lab r108, DESIGN.md §11.400.)
            if (!IsWord("empty") && not) throw Here("`is not` asks whether a cell holds anything: A is not empty. Of the cells that hold something, those that are not a value: `A is not empty and A != x`; the empty ones among them, `A != x`");
            if (!IsWord("empty")) throw Here("`is` asks whether a cell holds nothing: A is empty, A is not empty (what a thing equals is said with `=`: A = 0, A = \"x\", A = B)");
            var empty = Take();
            left = Binary(not ? "!=" : "=", left, new EmptyLit(empty.Start, empty.End));
            (word, negated) = ("is", not);
        }
        else if (Cur.Kind == Tok.Sym && Comparisons.Contains(Cur.Text))
        {
            word = "=";
            var said = Cur;
            var op = Take().Text;
            var right = Add();
            // (`A = ""` too: the text "" and an empty cell are one and the same to `=` (Blank), so it was `A is empty`
            // written a second way, as a spreadsheet writes it. DESIGN.md §11.320.)
            if (op is "=" or "!=" && (Nothing(right) || Nothing(left)))
            {
                var of = Nothing(left) ? right : left;
                string asked = Nothing(of) || of.End > _text.Length || of.Start >= of.End ? "A" : _text[of.Start..of.End].Trim();
                throw SyntaxException.At($"whether a cell holds nothing is asked with `is`: {asked} is {(op == "!=" ? "not " : "")}empty (`empty` is the value of no cell, and the text \"\" is the same: if(A > 0, A, empty), A ?? 0)", said.Start, said.End);
            }
            // `first(edge where アプリID = アプリID)`: meant as "the row of this row's id", it is the row looked at on both
            // sides, true of every row, and the first row is the answer for all that ask, with nothing said. (What is meant
            // is what `by` says, DESIGN.md §11.164; held another way against the row that asks, `this.アプリID`: §11.257.)
            if (left is PathExpr { Segs: var l } && right is PathExpr { Segs: var r } && l.Count == r.Count
                && l.Zip(r).All(p => p is (NameSeg a, NameSeg b) && a.Name == b.Name))
            {
                string name = string.Join('.', l.Select(s => ((NameSeg)s).Name)), column = ((NameSeg)l[^1]).Name;
                throw new SyntaxException($"`{name} {op} {name}` holds a thing against itself: both are of the same row (within first(TABLE where …) or count(TABLE where …), a name alone is a column of the row looked at). The rows that hold in {column} what this row holds are said with `same`: first(TABLE where … same {column}), count(TABLE where … same {column}); held another way against the row that asks, its column is `{Workbook.This}.{column}` ({column} {(op == "=" ? "<=" : op)} {Workbook.This}.{column})");
            }
            if (CodeInQuotes(right) is { } code) throw InQuotes((TextLit)right, code, $"{Said(left, "code")} {op} {code}");
            if (CodeInQuotes(left) is { } first) throw InQuotes((TextLit)left, first, $"{first} {op} {Said(right, "code")}");
            left = Binary(op, WrittenInHex(right) ? InHex(left) : left, WrittenInHex(left) ? InHex(right) : right);
        }
        // `内容 has "timeout"`: the text holds that text somewhere; `starts`, `ends`: at its start, at its end. `not has`: it
        // does not (as `not in`, `not (… has …)`, DESIGN.md §11.106). A list in parentheses says which of it, `内容 has any
        // ("A", "B")`, `has all (…)`; `not has any (…)`, none of them (WhichOfAList). `has word "429"`: as a word of its own,
        // with no letter or digit beside it (not in `Duration 14290ms`, §11.108).
        // `内容 line has all ("a", "b")`: one line of the text holds them all (of a text of many lines; `has all` holds
        // where each is on a line of its own). With one text, or `any`, it is `has`: one line holds it. §11.156.
        else if (IsWord("line") && At(1, "has") || IsWord("not") && At(1, "line") && At(2, "has"))
        {
            bool not = IsWord("not");
            (word, negated) = ("has", not);
            _pos += not ? 3 : 2;
            bool any = IsWord("any") && At(1, "(");
            bool which = (IsWord("any") || IsWord("all")) && At(1, "(");
            if (which) _pos++;
            var parts = new List<Expr>();
            int end;
            if (IsSym("(") && ListAhead())
            {
                _pos++;
                parts.Add(Add());
                while (IsSym(",")) { _pos++; parts.Add(Add()); }
                end = Cur.End;
                Expect(")");
            }
            else { parts.Add(Add()); end = parts[0].End; }
            if (parts.Count > 1 && !which) throw WhichOfAList("line has", not);
            LooksForSomething(left, "line has", parts);
            Expr held = any
                ? parts.Select(p => (Expr)new CallExpr("lineHas", false, [left, p], null, null, [], null, left.Start, end)).Aggregate((a, b) => Binary("or", a, b, counted: false)) is BinaryExpr or ? or with { End = end } : new CallExpr("lineHas", false, [left, parts[0]], null, null, [], null, left.Start, end)
                : new CallExpr("lineHas", false, [left, .. parts], null, null, [], null, left.Start, end);
            left = not ? new UnaryExpr("not", held, left.Start, end) : held;
        }
        else if (TextOps.FirstOrDefault(op => IsWord(op) || IsWord("not") && At(1, op)) is { } textOp)
        {
            bool not = IsWord("not");
            (word, negated) = ("has", not);
            _pos += not ? 2 : 1;
            if (textOp == "has" && IsWord("word") && _pos + 1 < _tokens.Count && (_tokens[_pos + 1].Kind == Tok.String || At(1, "(") || (At(1, "any") || At(1, "all")) && At(2, "("))) { _pos++; textOp = "has word"; }
            // (`has any ("a", "b")`, `has all ("a", "b")`: which of a list is said. A list alone is any of them, as `in`
            // is; one who meant both of two wrote it, and found neither a word nor fewer rows. DESIGN.md §11.143.)
            bool all = false, which = false;
            if ((IsWord("any") || IsWord("all")) && At(1, "(")) { all = IsWord("all"); which = true; _pos++; }
            var parts = new List<Expr>();
            int end;
            if (IsSym("(") && ListAhead())
            {
                _pos++;
                parts.Add(Add());
                while (IsSym(",")) { _pos++; parts.Add(Add()); }
                end = Cur.End;
                Expect(")");
            }
            else { parts.Add(Add()); end = parts[0].End; }
            if (parts.Count > 1 && !which) throw WhichOfAList(textOp, not);
            LooksForSomething(left, textOp, parts);
            var any = parts.Select(p => (Expr)Binary(textOp, left, p))
                .Aggregate((a, b) => Binary(all ? "and" : "or", a, b, counted: false));
            if (any is BinaryExpr { Op: "or" or "and" } or && parts.Count > 1) any = or with { End = end };
            left = not ? new UnaryExpr("not", any, left.Start, end) : any;
        }
        // `重さ in ("Error", "Warn")`, `重さ not in (…)`: as SQL, KQL and Python say it. It is `=` to one of them, said with
        // `or`, so it is calculated, read back and handed to Excel as that is (DESIGN.md §11.100).
        else if (IsWord("in") && At(1, "(") || IsWord("not") && At(1, "in") && At(2, "("))
        {
            bool not = IsWord("not");
            _pos += not ? 2 : 1;
            Expect("(");
            var values = new List<Expr> { Add() };
            while (IsSym(",")) { _pos++; values.Add(Add()); }
            int end = Cur.End;
            Expect(")");
            if (values.FirstOrDefault(v => CodeInQuotes(v) != null) is TextLit quoted)
                throw InQuotes(quoted, CodeInQuotes(quoted)!, $"{Said(left, "code")} {(not ? "not " : "")}in ({string.Join(", ", values.Select(v => CodeInQuotes(v) ?? Said(v, "…")))})");
            var any = values.Select(v => (Expr)Binary("=", WrittenInHex(v) ? InHex(left) : left, v))
                .Aggregate((a, b) => Binary("or", a, b, counted: false));
            left = not ? new UnaryExpr("not", any, left.Start, end) : any is BinaryExpr or ? or with { End = end } : any;
            (word, negated) = ("in", not);
        }
        if (word != null && Cur.Kind == Tok.Sym && Comparisons.Contains(Cur.Text)) throw Chained(operand, left, wordAt, opAt, word, negated);
        return left;
    }

    // What is held against a number written in hex, `コード = 0x80070005`, `0x0 != hr`, `hr in (0x0, 0x103)`, is read as the
    // number it writes: a log's code is a text, and the number beside it says how it is read. Told by what is written alone,
    // whatever the column is (hex() of a number is that number). A number written as others are, `hr = 103`, says nothing of
    // the kind, and is told how it is written (Workbook.UnitHint): a text of digits, "103", is another number in hex. But
    // `hr != 0`: nought is the same in both, and the text is read as the code it is (Workbook.Operate, §11.412).
    // (`hex(コード) = 0x103` was the one way, and session after session wrote `コード = "0x00000103"`. Soro-Lab r102, r103,
    // DESIGN.md §11.395.)
    readonly HashSet<Expr> _inHex = new(ReferenceEqualityComparer.Instance);
    bool WrittenInHex(Expr e) => _inHex.Contains(e);
    Expr InHex(Expr e) => e is CallExpr { Name: "hex" } || WrittenInHex(e) ? e : new CallExpr("hex", false, [e], null, null, [], null, e.Start, e.End);

    // The same number in quotes, `hr = "0x00000000"`: a second way of writing the comparison, which held only while the
    // book and every line of the log write it with the same digits (`"0x0"` was refused, the longer one was not, and what
    // was learnt of it was that a code is compared as a text). The number, as it is written without the quotes; null of any
    // other text. Soro-Lab r106, DESIGN.md §11.398.
    static string? CodeInQuotes(Expr e) => e is TextLit { Value: var text } && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && Workbook.HexOf(text) != null ? "0x" + text.Trim()[2..] : null;

    static SyntaxException InQuotes(TextLit at, string code, string instead) => SyntaxException.At(
        $"a code in hex is compared as the number it is, without quotes: {instead} (however its digits are written, 0x0 and 0x00000000 are one)", at.Start, at.End);

    /// <summary>A cell's text as a formula compares a column with it: in quotes, and a code in hex as the number it is.</summary>
    public static string Compared(string text) => CodeInQuotes(new TextLit(text, 0, 0)) ?? Lexer.Literal(text);

    /// <summary>That a value is one of those a column of another table holds, as it is written: by a row of that table that has the same.</summary>
    internal static string OneOfTheirs(string value, string table, string column, bool not) =>
        $"whether a row of '{table}' has the same {(column.Length > 0 ? column : value)} is {(column.Length == 0 || column == value ? $"{(not ? "none" : "any")}({table} same {value})" : $"{(not ? "none" : "any")}({table} where {column} = this.{value})")} (`in` is followed by the values themselves, {value} in (A, B), or by a unit)";

    // What is written there, as it is; the other word where it cannot be cut out of the text.
    string Said(Expr e, string or) => e.Start >= 0 && e.End <= _text.Length && e.Start < e.End ? _text[e.Start..e.End].Trim() : or;

    // `内容 has ""`: held by every text there is, with nothing said: a slip of the hand, or a thing meant to be written in.
    // Soro-Lab r106, DESIGN.md §11.398.
    void LooksForSomething(Expr of, string op, List<Expr> parts)
    {
        if (parts.FirstOrDefault(Nothing) is { } nothing)
            throw SyntaxException.At($"`{op}` looks for a text, and \"\" is in every text there is: write what to look for{(parts.Count > 1 ? ", and take \"\" out of the list" : "")} (whether the cell holds anything at all: {Said(of, "A")} is not empty)", nothing.Start, nothing.End);
    }

    // A comparison after a comparison, `内容 has "timeout" = false`, `1 < A < 5`: what the first comes to is true or
    // false already, and Soro reads one at a time. Said by what was written, in the way Soro writes it: that it does not
    // hold is `not` (`内容 not has "timeout"`), that it holds is the condition alone, a value between two is two
    // comparisons with `and`. (It was "unexpected '='", at a place and with no way on: one who wrote `has … = false` as
    // another language's `contains(…) == false` found `not (…)` by trying. Soro-Lab r60, DESIGN.md §11.294.)
    SyntaxException Chained(Expr operand, Expr compared, int wordAt, int opAt, string word, bool negated)
    {
        string Written(int from, int to, string or) => from >= 0 && to <= _text.Length && from < to ? _text[from..to].Trim() : or;
        string whole = Written(operand.Start, compared.End, "A = B"), of = Written(operand.Start, wordAt, "A"), rest = Written(opAt, compared.End, "= B");
        string op = Cur.Text;
        bool? holds = op is "=" or "!=" && _pos + 1 < _tokens.Count && _tokens[_pos + 1] is { Kind: Tok.Name, Text: "true" or "false" } said
            ? (said.Text == "true") == (op == "=") : null;
        // (How the same is said the other way about: `A not has "x"`, `A is not empty`, `A not in (…)`; of a sign, `not (A = B)`.)
        string other = word switch
        {
            "is" => negated ? $"{of} is empty" : $"{of} is not empty",
            "has" or "in" => negated ? $"{of} {rest}" : $"{of} not {rest}",
            _ => $"not ({whole})",
        };
        return Here(holds switch
        {
            true => $"a condition is true or false as it stands: write `{whole}` alone, with no `{op} {_tokens[_pos + 1].Text}` after it",
            false => $"that a condition does not hold is said with `not`: write `{other}`",
            _ => $"one comparison at a time (`{whole}` is true or false already): a value between two is `A > 1 and A < 5`; what a comparison comes to, held against another thing, goes in brackets, `({whole}) {op} …`",
        });
    }

    // A list after `has`, `starts`, `ends` or `line has` says which of it is meant, `any` or `all`. (A list alone was
    // any of them after `has`, as `in` is, and all of them after `line has`; one who meant both of two wrote `has ("a",
    // "b")` and found neither a word said nor fewer rows, DESIGN.md §11.143, and the next wrote `has any` beside a
    // handbook that showed the list alone: one thing written two ways. Soro-Lab r53, DESIGN.md §11.276.)
    static SyntaxException WhichOfAList(string op, bool not) => new(
        $"a list after `{op}` says which of it: `{(not ? "not " : "")}{op} any (\"a\", \"b\")`, {(not ? "none of them" : "one of them or more")}; `{(not ? "not " : "")}{op} all (\"a\", \"b\")`, {(not ? "not every one of them" : "every one of them")}"
        + (op == "line has" ? " on one line" : ""));

    static readonly string[] TextOps = ["has", "starts", "ends"];

    // Whether the parentheses that open here hold a list (a comma at their own depth): `has ("A", "B")`, not `has ("A" + x)`.
    bool ListAhead()
    {
        int depth = 0;
        for (int k = _pos; k < _tokens.Count; k++)
        {
            var t = _tokens[k];
            if (t.Kind != Tok.Sym) continue;
            if (t.Text is "(" or "[") depth++;
            else if (t.Text is ")" or "]") { if (--depth == 0) return false; }
            else if (t.Text == "," && depth == 1) return true;
        }
        return false;
    }

    // Whether the token so many after the current one is this word or sign.
    bool At(int ahead, string text) => _pos + ahead < _tokens.Count && _tokens[_pos + ahead] is { Kind: Tok.Name or Tok.Sym } t && t.Text == text;

    Expr Add()
    {
        var left = Mul();
        while (IsSym("+") || IsSym("-")) { var op = Take().Text; var right = Mul(); left = Binary(op, left, right); }
        return left;
    }

    Expr Mul()
    {
        var left = Unary();
        while (IsSym("*") || IsSym("/")) { var op = Take().Text; var right = Unary(); left = Binary(op, left, right); }
        return left;
    }

    Expr Unary()
    {
        if (!IsSym("-")) return Power();
        int start = Take().Start;
        var operand = Deeper(Unary);
        return new UnaryExpr("-", operand, start, operand.End);
    }

    // `x ^ 2`, `x ^ 0.5`: a power, before `*` and `/` and before the sign in front of it (`-x ^ 2` is -(x ^ 2), as on
    // paper), from the right (`2 ^ 3 ^ 2` is 2 ^ 9). What it is raised to may have a sign: `10 ^ -3`. DESIGN.md §11.184.
    Expr Power()
    {
        var left = Primary();
        if (!IsSym("^")) return left;
        Take();
        return Binary("^", left, Deeper(Unary));
    }

    Expr Primary()
    {
        var t = Cur;
        switch (t.Kind)
        {
            case Tok.Number:
                _pos++;
                // (`7D67始動失敗.時刻`, a name that starts with a digit: read as the number 7 and a unit, and then
                // "expected ')' but found '.'" said nothing of the name. DESIGN.md §11.166.)
                if (IsSym(".") && t.Text.Any(char.IsLetter) && _pos + 1 < _tokens.Count && _tokens[_pos + 1].Kind == Tok.Name)
                    throw SyntaxException.At($"'{t.Text}' is not a name: a name does not start with a digit (it is read as a number and its unit, which has no '.{_tokens[_pos + 1].Text}'). Give the value, mark or column a name that starts with a letter or _", t.Start, _tokens[_pos + 1].End);
                var number = new NumberLit(t.Number, t.Unit!, t.Percent, t.Start, t.End);
                if (t.Text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) _inHex.Add(number);
                return number;
            case Tok.String:
                _pos++;
                return new TextLit(t.Text, t.Start, t.End);
            case Tok.Date:
                _pos++;
                return new DateLit(DateOnly.ParseExact(t.Text, "yyyy-MM-dd", CultureInfo.InvariantCulture), t.Start, t.End);
            case Tok.Span:
                _pos++;
                return new SpanLit(TimeSpan.FromTicks((long)(t.Number * TimeSpan.TicksPerSecond)), t.Start, t.End);
            case Tok.DateTime:
                _pos++;
                return new DateTimeLit(Workbook.TryDateTime(t.Text, out var moment) ? moment : default, t.Start, t.End);
            case Tok.Month:
                _pos++;
                return new MonthLit(int.Parse(t.Text[..4]), int.Parse(t.Text[5..]), t.Start, t.End);
            case Tok.Sym when t.Text == "(":
            {
                _pos++;
                var inner = Condition();
                int end = Cur.End;
                Expect(")");
                return Members(inner with { Start = t.Start, End = end, Grouped = true }, t.Start);
            }
            case Tok.Name when !Reserved.Contains(t.Text):
                _pos++;
                if (t.Text is "true" or "false") return new BoolLit(t.Text == "true", t.Start, t.End);
                if (t.Text == "empty") return new EmptyLit(t.Start, t.End);
                return IsSym("(") ? Members(Call(t), t.Start) : Path(t);
            default:
                throw Here(t.Kind == Tok.End ? "the expression ends too early" : $"unexpected '{t.Text}'");
        }
    }

    // What follows a bracket or a call after a point, as what follows a name does (DESIGN.md §11.99).
    Expr Members(Expr of, int start)
    {
        if (!IsSym(".")) return of;
        var names = new List<string>();
        int end = of.End;
        while (IsSym("."))
        {
            _pos++;
            end = Cur.End;
            names.Add(ExpectName());
        }
        return new MemberExpr(of, names, start, end);
    }

    Expr Path(Token head)
    {
        var segs = new List<PathSeg> { new NameSeg(head.Text) };
        int end = head.End;
        while (true)
        {
            if (IsSym("."))
            {
                _pos++;
                int nameEnd = Cur.End;
                string name = ExpectName();
                // `検量線.at(濃度)`, `装置別["A"].xAt(吸光度)`: what a fit calculates of a number given it, the y of its
                // line at an x and the x its line is at a y. Read as a call of what stands before the point and the
                // number (DESIGN.md §11.188).
                // `logs.file()`, `logs.line()`: where each row of a table is, in an aggregate of its rows, as `logs.時刻`
                // is its column there (`countDistinct(logs.file() where 失敗)`). In a `col`, `file()` (§11.337).
                if (IsSym("(") && segs.Count == 1 && Workbook.PlaceFunctions.Contains(name))
                {
                    _pos++;
                    var given = new List<Expr>();
                    if (!IsSym(")")) { given.Add(Coalesce()); while (IsSym(",")) { _pos++; given.Add(Coalesce()); } }
                    int closed = Cur.End;
                    Expect(")");
                    return Members(new CallExpr(name, false, given, null, null, [], null, head.Start, closed) { OfTable = head.Text }, head.Start);
                }
                if (IsSym("("))
                {
                    if (!FitDecl.Calls.Contains(name)) throw new SyntaxException($"'.{name}(…)' is not something a name calculates: of a fit, NAME.at(X) is the y of its line at an x, NAME.xAt(Y) the x where its line is at a y, NAME.xAtError(Y, M) that x's error, NAME.inRange(X) whether an x is among its points");
                    var of = new PathExpr(segs, head.Start, end);
                    _pos++;
                    string how = name switch
                    {
                        "at" => "write NAME.at(X): the y of the fit's line at that x",
                        "xAt" => "write NAME.xAt(Y): the x where the fit's line is at that y",
                        "xAtError" => "write NAME.xAtError(Y) or NAME.xAtError(Y, M): the standard error of the x read off the line at y, the mean of M measurements (1 if not said)",
                        _ => "write NAME.inRange(X): whether an x is among the points the line is made of",
                    };
                    if (IsSym(")")) throw new SyntaxException(how);
                    var given = new List<Expr> { of, Coalesce() };
                    while (IsSym(",")) { _pos++; given.Add(Coalesce()); }
                    if (given.Count > (name == "xAtError" ? 3 : 2)) throw new SyntaxException(how);
                    int closed = Cur.End;
                    Expect(")");
                    return Members(new CallExpr("." + name, false, given, null, null, [], null, head.Start, closed), head.Start);
                }
                end = nameEnd;
                segs.Add(new NameSeg(name));
            }
            else if (IsSym("["))
            {
                _pos++;
                var keys = new List<Expr> { Coalesce() };
                while (IsSym(",")) { _pos++; keys.Add(Coalesce()); }
                end = Cur.End;
                Expect("]");
                segs.Add(new IndexSeg(keys));
            }
            else break;
        }
        return new PathExpr(segs, head.Start, end);
    }

    Expr Call(Token name)
    {
        string? outer = _call;
        _call = name.Text is "any" or "all" or "none" or "first" or "last" or "largest" or "smallest" || Aggregates.Contains(name.Text) || Along(name.Text) ? name.Text : "";
        try { return CallOf(name); }
        finally { _call = outer; }
    }

    Expr CallOf(Token name)
    {
        if (!_made && Inner.TryGetValue(name.Text, out var instead))
            throw SyntaxException.At($"there is no function {name.Text}(…): {instead}", name.Start, name.End);
        if (name.Text is "runs" or "runStart" or "runEnd") return Runs(name);
        if (name.Text == "changed") return Changed(name);
        Expect("(");
        var args = new List<Expr>();
        Expr? arg = null, where = null;
        var by = new List<string>();
        string? sort = null;
        // (`first(全体 where …)` and `last(…)`, a row of a table, are written as an aggregate is: DESIGN.md §11.107.)
        // (`any(TABLE where …)`: whether there is such a row; `all(TABLE where …, CONDITION)`: whether it holds for every one
        // of them. Read as the counts they are, `count(…) > 0` and `count(… and not (CONDITION)) = 0`: "every one" and
        // "not one", as a finding says them, where a count against nought was left unwritten. DESIGN.md §11.168.)
        // (`none(TABLE where …)`: that there is no such row, `count(…) = 0`: the word the sentence has, "none failed". It was
        // `not any(…)`, or a count whose "0 件 ✓" stood in the middle of the sentence. Soro-Lab r120, DESIGN.md §11.418.)
        bool some = name.Text is "any" or "all" or "none";
        // (`largest(沈黙 where 発信 = "x", 長さ)`, `smallest(…, 長さ)`: the row whose 長さ is the largest, the smallest, of
        // those rows. The last and the first by that column, `last(… sort 長さ)`, said by what is asked for: "the first,
        // sorted by length, downwards" was read twice by who wrote it, and once left for a date copied by hand.
        // Soro-Lab r32, r50.)
        bool extreme = name.Text is "largest" or "smallest";
        bool aggregate = Aggregates.Contains(name.Text) || name.Text is "first" or "last" || some || extreme;
        Expr? every = null;
        List<Expr?>? byOf = null;
        bool turnedAround = false;

        if (aggregate)
        {
            // `min((全体 where 内容 has "x").時刻)`: within an aggregate, what is said of the rows is its own `where`, after
            // what it gathers: `min(全体.時刻 where 内容 has "x")`, one way, as `count(全体 where …)` and `first(全体 where
            // …)` say it. The brackets were read as that from §11.151 to §11.363: two ways of one thing, and the one in
            // brackets came to mind first (Soro-Lab r99), to be told the other all the same in the handbook. Refused, by
            // the way it is written. `around (ジョブ where …).開始` stays: no aggregate there has a `where` of its own.
            if (IsSym("(") && _pos + 2 < _tokens.Count && _tokens[_pos + 1].Kind == Tok.Name && At(2, "where"))
            {
                int start = Cur.Start;
                _pos++;
                var table = Take();
                _pos++;
                int from = Cur.Start;
                Coalesce();
                int to = _tokens[_pos - 1].End;
                Expect(")");
                var columns = new List<string>();
                int end0 = _tokens[_pos - 1].End;
                while (IsSym("."))
                {
                    _pos++;
                    end0 = Cur.End;
                    columns.Add(ExpectName());
                }
                string said = System.Text.RegularExpressions.Regex.Replace(_text[from..to], @"\s+", " ").Trim();
                throw SyntaxException.At(columns.Count == 0
                    ? $"within {name.Text}(…), what is said of the rows is written after them: {name.Text}({table.Text} where {said}), or of a column, {name.Text}({table.Text}.COLUMN where {said})"
                    : $"within {name.Text}(…), what is said of the rows is written after the column: {name.Text}({table.Text}.{string.Join('.', columns)} where {said})", start, end0);
            }
            else if (OfGroups(name) is { } ofGroups) return ofGroups;
            else if (!IsSym(")") && !IsWord("where") && !AtSame() && !IsWord("by") && !IsWord("sort"))
            {
                arg = Coalesce();
                // (`only(count(failed by file))`: how many groups there are is one number, and an aggregate of it that number
                // again. What each group comes to is asked of the groups themselves.)
                if (arg is CallExpr { Name: "count", Arg: PathExpr { Segs: [NameSeg counted] } } inner && _groups.Any(g => g.Text == counted.Name))
                    throw SyntaxException.At($"`{_text[inner.Start..inner.End]}` is how many groups there are, one number, and {name.Text}(…) of it comes to that number: of what each group comes to, {name.Text}({counted.Name}, count())", inner.Start, inner.End);
                // `avg(単価 weight 数量)`: each row counts for as much as its weight, straight after what is averaged and
                // before what is said of the rows; `weight`, as a `fit` weighs its points. It was `sum(単価 * 数量) /
                // sum(数量)`, where a row with no 単価 still gave its 数量 to the divisor, and nothing said so. The two
                // are held together as what the average gathers (Weighted), so that whatever reads what an aggregate
                // works on reads the weight as a formula of the same rows. DESIGN.md §11.495.
                if (IsWord("weight"))
                {
                    string averaged = System.Text.RegularExpressions.Regex.Replace(_text[arg.Start..arg.End], @"\s+", " ").Trim();
                    if (name.Text != "avg") throw Here($"`weight` says how much each row counts in an average, avg({averaged} weight COLUMN): {name.Text}(…) takes none");
                    _pos++;
                    if (IsSym(")") || GoesOnInAggregate() || IsWord("last")) throw Here($"after `weight`, what each row counts for, a column or a formula of the row: avg({averaged} weight qty)");
                    var weight = Coalesce();
                    if (IsWord("weight")) throw Here($"an average has one weight: of two together, their product, avg({averaged} weight A * B)");
                    if (IsSym(",")) throw Here($"avg(A, B, …) is of the values written, on the row, and `weight` of the rows of a column: avg({averaged} weight {_text[weight.Start..weight.End]}) alone, with what is said of its rows after it");
                    arg = new CallExpr(Weighted, false, [arg, weight], null, null, [], null, arg.Start, weight.End);
                }
            }
            // percentile(ms, 95%): which percentile, after the column and all that is said of its rows, as the condition
            // of `all` and the column of `largest` are: what an aggregate goes over and its clauses come first, then a
            // comma and what else it takes. (It stood before the clauses, `percentile(ms, 95% where …)`, alone of the three.)
            if (name.Text == "percentile" && IsSym(","))
            {
                _pos++;
                args.Add(Coalesce());
                if (GoesOnInAggregate()) throw new SyntaxException($"in percentile(…) what is said of the rows comes before the comma, and which percentile after it: percentile(COLUMN {Cur.Text} …, 95%)");
            }
            // `avg(一回目, 二回目, 三回目)`: two values or more, of the row, as a calculator takes them; what is empty is left
            // out (countNumbers says how many were there). Not over rows: an aggregate of one column is. DESIGN.md §11.190.
            else if (arg != null && IsSym(",") && AcrossTheRow.Contains(name.Text))
            {
                var across = new List<Expr> { arg };
                while (IsSym(",")) { _pos++; across.Add(Coalesce()); }
                if (IsWord("where") || IsWord("same") || IsWord("by") || IsWord("sort"))
                    throw new SyntaxException($"{name.Text}(A, B, …) is of the values written, on the row: no `{Cur.Text}` after them (over the rows of a column, {name.Text}(COLUMN {Cur.Text} …))");
                int closed = Cur.End;
                Expect(")");
                return new CallExpr(name.Text, false, across, null, null, [], null, name.Start, closed);
            }
            if (IsWord("where")) { _pos++; var more = Coalesce(); where = where == null ? more : Binary("and", where, more); }
            // `first(全体 where 内容 has "timed out" after 印)`, `last(実行 before 開始)`: of the rows after (before) a row or a
            // time, by the table's time: what came next, what came last before. One more condition of the rows, with
            // `and` (DESIGN.md §11.131: written as `… and 時刻 > 印.時刻`, it was long enough to be left for a line
            // number copied by hand).
            // (`first(act after 印 where …)`: the conditions in either order, each one more `and`. With the one order,
            // the `where` after `after` was refused in words that did not name `after`. DESIGN.md §11.153.)
            // (Of any aggregate: `count(節 where … after 印 before 印.終了)`, `sum(ms after 開始 within 5s)`. What `first`
            // took, `count` refused, and the same rows were written again as `時刻 >= 印.時刻 and …`. DESIGN.md §11.157.)
            // (`during ROW`: of the time a row of a pair stands for, to its end, or of one that did not end, until the
            // next began. No `within`: it has its length. DESIGN.md §11.167.)
            // (`around ROW within 100ms`: no further from it than that, before it or after it, the rows of its very time
            // among them: the question's `TABLE around MOMENT within 30s`, of the rows of an aggregate. It was written
            // twice, `any(… after 時刻 within 100ms) or any(… before 時刻 within 100ms)`, in three columns. Here alone:
            // a table and a question have `around` of their own, after their `where`. DESIGN.md §11.177.)
            // (`at MOMENT`: the rows that time is in, the row of a pair or a pivot by what was going on then. DESIGN.md §11.260.)
            // (`sum(取引.金額 same 科目)`, `any(成功 same 元 after 時刻)`: with no row named before it, alike the row that asks.
            // Straight after a row, `after 印 same 元`, it is read with that row: Phrase.)
            while (IsWord("after") || IsWord("before") || IsWord("during") || IsWord("around") || IsWord("at") || IsWord("where") || IsWord("same"))
            {
                if (IsWord("same"))
                {
                    if (Along(name.Text)) throw Apart(name.Text);
                    _pos++;
                    foreach (var key in Keys()) if (!by.Contains(key)) by.Add(key);
                    continue;
                }
                if (IsWord("where")) { _pos++; var also = Coalesce(); where = where == null ? also : Binary("and", where, also); continue; }
                where = InTime(where);
            }
            if (name.Text is "any" or "none" && arg == null && where == null) throw new SyntaxException($"write {name.Text}(TABLE where …): whether there is {(name.Text == "any" ? "a" : "no")} row of the table the condition holds for");
            // (`any(成功 after this within 1s same 元)`: the 元 of the row that `after` names; held against the row that asks,
            // they are matched as `same 元` alone is, by the index of the groups.)
            var whose = new List<Expr?>();
            where = SameAsThis(where, by, whose);
            if (whose.Exists(w => w != null)) byOf = whose;
            // What tells the rows apart by a column is one word, `by`, wherever it stands: a question's groups, a pivot's
            // rows, what goes along the rows of each (`prev(時刻 by 発信)`, `avg(売上 by 科目 sort 月 last 3)`). To keep the rows
            // alike one is another, `same`. The two were one word within an aggregate, and what it was refused for,
            // meaning two things, it did: DESIGN.md §11.407.
            int byAt = _pos;
            bool alike = by.Count > 0;
            if (IsWord("by"))
            {
                if (by.Count > 0) throw Here($"`same {string.Join(", ", by.Select(BookParser.Said))}` keeps the rows alike the row that asks, and `by` makes groups: one of the two within {name.Text}(…)");
                _pos++;
                by.Add(KeyedBy(name.Text));
                while (IsSym(",") && !LastOfACall(name.Text)) { _pos++; by.Add(KeyedBy(name.Text)); }
                if (!(IsWord("last") || IsWord("sort")) && !Along(name.Text)) throw NoGroups(name.Text, arg, byAt, by);
            }
            // (`none(T, C)`, as `all` takes its condition: what is asked of the rows of the two others is their `where`.)
            if (name.Text is "any" or "none" && IsSym(","))
                throw Here($"what {name.Text}(…) asks of the rows is their `where`: {name.Text}({(arg == null ? "TABLE" : _text[arg.Start..arg.End])} where CONDITION); a condition after a comma is of all(TABLE where …, CONDITION), which must hold for every one of the rows");
            if (name.Text == "all")
            {
                // (Said of the call, at its name: a refusal with no place is read by WordsAt as a word taken, and `all` was
                // offered after `sum(ms by `, where its brackets were read as this call.)
                if (arg == null && where == null || !IsSym(",")) throw SyntaxException.At("write all(TABLE where …, CONDITION): whether the condition holds for every one of those rows (all(active where writer = \"x\", ended is not empty)); `where` and what is before the comma may be left out: all(TABLE, CONDITION)", name.Start, name.End);
                _pos++;
                every = Coalesce();
                if (GoesOnInAggregate()) throw Here($"in all(…) what is said of the rows comes before the comma, and the condition that must hold after it: all(TABLE where … {Cur.Text} …, CONDITION)");
            }
            if (extreme)
            {
                string how = $"write {name.Text}(TABLE where …, COLUMN): the row of those whose COLUMN is the {name.Text} ({name.Text}(silences where writer = \"x\", length)); `where` may be left out";
                if (arg is not PathExpr { Segs: [NameSeg] } || !IsSym(",")) throw new SyntaxException(how);
                _pos++;
                // (By a column, or by a formula of the row, `largest(沈黙, 後 - 前)`, as `sort` takes one. §11.342.)
                sort = SortedBy(name.Text);
                if (!IsSym(")")) throw new SyntaxException(how);
            }
            // (`first(節 … sort 所要)`, `last(節 … sort 所要)`: the first and the last by a column, as it goes. Turned around,
            // `first(… sort 所要 desc)`, was a second way to say `last(… sort 所要)`, and is not written: the row of the
            // largest is `largest(節 …, 所要)`. A rank says which way it counts.)
            if (IsWord("sort"))
            {
                _pos++;
                sort = SortedBy(name.Text);
                string said = sort.StartsWith(BookParser.SortedBy, StringComparison.Ordinal) ? sort[BookParser.SortedBy.Length..] : sort;
                if (IsWord("desc") || IsWord("asc"))
                {
                    if (name.Text is "first" or "last") throw new SyntaxException(Cur.Text == "asc"
                        ? $"{name.Text}(… sort {said}) goes by {said} as it is: no `asc`"
                        : $"the row whose {said} is the largest is largest(TABLE where …, {said}), the smallest smallest(TABLE where …, {said}): {name.Text}(… sort {said}) goes by {said} as it is, and is not turned around. (Of a table that is in that order as it stands, a log by its times or a pair by when each row began, the latest row is last(TABLE where …) and the earliest first(TABLE where …): no `sort`)");
                    if (IsWord("asc")) throw new SyntaxException(name.Text == "rank" ? $"rank(… sort {said}) counts 1 the smallest as it is: no `asc` (`desc`: 1 the largest)" : $"{name.Text}(… sort {said}) goes by {said} as it is: no `asc` (`desc`: the largest first)");
                    turnedAround = Take().Text == "desc";
                }
                // (What is written under the table in that order is said as it is read there: a rank with no `sort` is
                // refused, and where a row stands among rows as they stand is a count along them; the first and the last
                // of a table are asked of it by its name.)
                if (IsSym(",") && name.Text != "percentile")
                    throw Here($"{name.Text}(… sort …) goes by one column or formula. By several: a table in that order (`table NAME from TABLE`, `sort A, B` under it), and " + name.Text switch
                    {
                        "rank" => "cumsum(1) under it, which counts along its rows as they stand: where each row stands (cumsum(1 by K), within each K)",
                        "first" or "last" => $"{name.Text}(NAME …), the {name.Text} of its rows as they stand",
                        _ => $"{name.Text}(…) under it, which goes along its rows as they stand",
                    });
            }
            // `avg(売上 by 科目 sort 月 last 3)`: of this row and the rows before it in the order, three in all (a moving
            // average); empty where there are fewer before it. DESIGN.md §11.244.
            Expr? lastRows = null;
            if (IsWord("last") && !(_pos + 1 < _tokens.Count && _tokens[_pos + 1] is { Kind: Tok.Sym, Text: "(" }))
            {
                _pos++;
                if (IsSym(")")) throw new SyntaxException($"after `last`, how many rows: {name.Text}(… sort month last 3), this row and the two before it");
                if (!OfTheLast.Contains(name.Text)) throw new SyntaxException(name.Text is "cumsum" or "prev" or "next" or "rank" or "only" or "first" or "last"
                    ? $"`last N` is of an aggregate over rows (sum, avg, min, max, …): {name.Text}(…) has no window of so many rows"
                    // (`list(x last 2)`: an aggregate over rows too, and it was told the aggregates over rows.)
                    : name.Text is "list" or "listDistinct" ? $"`last N` is of a number worked out of this row and the rows before it (sum, avg, min, max, …): {name.Text}(…) lists the values of all its rows"
                    : $"`last N` is said of the aggregates over rows ({string.Join(", ", OfTheLast)})");
                lastRows = Coalesce();
            }
            // (`list(x, ";")`, as string_agg, GROUP_CONCAT and TEXTJOIN take what stands between: it was "expected ')'".)
            if (name.Text is "list" or "listDistinct" && IsSym(","))
                throw new SyntaxException($"{name.Text}(…) puts `, ` between the values and takes nothing after a comma: another mark between them is replace({name.Text}(…), \", \", \"; \")");
            if (name.Text == "percentile" && args.Count == 0 && IsSym(",")) { _pos++; args.Add(Coalesce()); }
            // One order, so the same thing is always written the same way; say so instead of "expected ')'".
            if (IsWord("where") || IsWord("same") || IsWord("by") || IsWord("sort")) throw new SyntaxException(extreme
                ? $"in {name.Text}(…) the conditions come first, then the comma and the column: {name.Text}(TABLE where … after … same …, COLUMN)"
                : name.Text is "first" or "last"
                ? $"in {name.Text}(…) the conditions come first (where …, after …, before …, within … after its `after`, same …), then sort: {name.Text}(TABLE where … after … same … sort …)"
                : $"in {name.Text}(…) the clauses go in this order: where, same (or, with `last N`, by), sort, last");
            // `max(studio where 不通, 時刻)`, as `largest(T where …, COLUMN)` is written: the value is said by the column of
            // the rows, before the conditions, `max(studio.時刻 where 不通)`; a table first and a column after the comma is
            // the row of largest and smallest. Said so, not "expected ')' but found ','". Soro-Lab r71, DESIGN.md §11.315.
            if (IsSym(",") && where != null && arg is PathExpr { Segs: [NameSeg gone] } && name.Text is not ("cumsum" or "prev" or "next" or "rank" or "first" or "last") && Aggregates.Contains(name.Text))
            {
                // (The column as written after the comma, points and all, `時刻.date`.)
                var said = new System.Text.StringBuilder();
                int k = _pos + 1;
                for (; k < _tokens.Count && ((k - _pos) % 2 == 1 ? _tokens[k].Kind == Tok.Name : _tokens[k] is { Kind: Tok.Sym, Text: "." }); k++) said.Append(_tokens[k].Text);
                string column = (k - _pos) % 2 == 0 && k < _tokens.Count && _tokens[k] is { Kind: Tok.Sym, Text: ")" } ? said.ToString() : "COLUMN";
                throw new SyntaxException(name.Text == "count"
                    ? $"count(TABLE where …) counts its rows, and takes no column: count({gone.Name} where …); how many different values, countDistinct({gone.Name}.{column} where …)"
                    : $"what {name.Text}(…) gathers comes first, the column of the table's rows, then what is said of them: {name.Text}({gone.Name}.{column} where …). (A table first and a column after the comma is the row of largest(TABLE where …, COLUMN) and smallest(…))");
            }
            if (name.Text == "rank")
            {
                // (Where a row stands by a column: what it is ranked by is the order, so it is written as the order is.)
                if (arg != null) throw new SyntaxException($"rank goes by an order: rank(by … sort {(arg is PathExpr { Segs: [NameSeg one] } ? one.Name : "COLUMN")} desc), 1 the largest (without desc, 1 the smallest)");
                if (sort == null) throw new SyntaxException("rank needs the order it ranks by: rank(sort amount desc), 1 the largest; rank(by dept sort amount desc), within each dept");
            }
            if (by.Count > 0 && !Along(name.Text))
            {
                if (alike && lastRows != null) throw Here($"`last N` goes along the rows, of each {string.Join(", ", by.Select(BookParser.Said))} apart: {name.Text}(… by {string.Join(", ", by.Select(BookParser.Said))} sort … last N)");
                if (!alike && lastRows == null) throw NoGroups(name.Text, arg, byAt, by);
            }
            if (lastRows != null)
            {
                int closedAt = Cur.End;
                Expect(")");
                return new CallExpr(name.Text, true, args, arg, where, by, sort, name.Start, closedAt) { Last = lastRows, Desc = turnedAround };
            }
        }
        else if (!IsSym(")"))
        {
            args.Add(Condition());
            while (IsSym(",")) { _pos++; args.Add(Condition()); }
        }
        return Called(name, args, arg, where, by, sort, some, every, turnedAround, aggregate, byOf);
    }

    readonly List<GroupsAsked> _groups = [];

    // Whether the parser stands at a word that says more of the rows an aggregate goes over.
    bool GoesOnInAggregate() => IsWord("where") || IsWord("same") || IsWord("by") || IsWord("sort") || IsWord("after") || IsWord("before") || IsWord("during") || IsWord("around") || IsWord("at");

    // Whether the comma the parser stands at, after a key of `by` or `same`, is the one before what the call takes last (the
    // condition of `all`, the column of `largest` and `smallest`, which percentile): what follows is then not
    // a name with another comma, `sort` or `last` after it, as a key before the last thing is. In a call that is no
    // aggregate, `if(after 印 same 元, …)`, the comma is the call's.
    bool LastOfACall(string? call) => call == "" || call is "all" or "largest" or "smallest" or "percentile"
        && !(_pos + 2 < _tokens.Count && _tokens[_pos + 1].Kind == Tok.Name && _tokens[_pos + 2] is { Kind: Tok.Sym, Text: "," } or { Kind: Tok.Name, Text: "sort" or "last" or "after" or "before" or "during" or "around" or "at" or "where" });

    // The call whose brackets the parser is in: the name of an aggregate, "" of another; null outside any.
    string? _call;

    // What goes along the rows from the row that asks, each `by` apart.
    static bool Along(string call) => call is "cumsum" or "prev" or "next" or "rank" or "runs" or "runStart" or "runEnd" or "changed";

    // `prev(時刻 same 発信)`: what goes along the rows takes each group of them apart, which is `by`.
    SyntaxException Apart(string call) => Here($"{call}(…) goes along the rows, those of each COLUMN apart: `by`, as a question's groups are, {call}(… by {(_tokens[_pos + 1].Kind == Tok.Name ? _tokens[_pos + 1].Text : "COLUMN")} …). `same` is of what adds rows up or finds one");

    // The keys after `same`, as `by` takes its own: columns, or formulas of the row.
    List<string> Keys()
    {
        var keys = new List<string> { KeyedBy(_call is null or "" ? "same" : _call) };
        while (IsSym(",") && !LastOfACall(_call)) { _pos++; keys.Add(KeyedBy(_call is null or "" ? "same" : _call)); }
        return keys;
    }

    // Whether the parser stands at `same 元`, and not at a column of that name.
    bool AtSame() => IsWord("same") && (_tokens[_pos + 1] is { Kind: Tok.Sym, Text: "(" } || _tokens[_pos + 1] is { Kind: Tok.Name } next && !Reserved.Contains(next.Text) && !(next.Text == "same" && _tokens[_pos + 2] is { Kind: Tok.Name }) && next.Text is not ("in" or "is" or "starts" or "ends" or "line" or "after" or "before" or "during" or "around" or "at" or "last"));

    // `count(T by 元)`: `by` makes groups, and an aggregate alone comes to one thing. What may have been meant, each as it is written.
    SyntaxException NoGroups(string call, Expr? arg, int byAt, List<string> by)
    {
        string keys = string.Join(", ", by.Select(BookParser.Said));
        string what = arg == null ? "" : _text[arg.Start..arg.End] + " ";
        string table = arg is PathExpr { Segs: [NameSeg t, ..] } ? t.Name : "TABLE";
        string shown = call == "count" ? "count()" : arg is PathExpr { Segs: [_, NameSeg c] } ? $"{call}({c.Name})" : "count()";
        // (`only(countDistinct(logs.元) by 種類)`: the aggregate within is what is asked of each group, and the one about
        // it what is asked of the groups. Said as it is to be written. Soro-Lab r122, DESIGN.md §11.423.)
        string over = "only";
        if (arg is CallExpr { IsAggregate: true, By.Count: 0, Sort: null, Arg: PathExpr { Segs: [NameSeg of, ..] } counted } within && counted.Segs is [_] or [_, NameSeg])
        {
            (over, table) = (call, of.Name);
            shown = counted.Segs is [_, NameSeg col] ? $"{within.Name}({col.Name}{(within.Where is { } kept ? $" where {_text[kept.Start..kept.End]}" : "")})" : within.Where is { } some ? $"{within.Name}(where {_text[some.Start..some.End]})" : $"{within.Name}()";
        }
        if (IsWord("of")) return Here($"whose {keys} it is follows the row named: `after ROW same {keys}`, {call}({what}… after spot same {keys}); with no time, `where {BookParser.Said(by[0])} = ROW.{BookParser.Said(by[0])}`");
        if (IsSym("=")) keys += " = …";
        return SyntaxException.At($"`by` makes groups, one of each {keys}, and here {call}(…) comes to one thing: of the rows alike the row that asks, `same`, {call}({what}… same {keys}); over the groups of a table, the table first and what is asked of each group after the keys, {over}({table} by {keys}, {shown}), {(over == "max" ? "only" : "max")}(…), all({table} by {keys}, CONDITION OF A GROUP)", _tokens[byAt].Start, _tokens[_pos - 1].End);
    }

    // `max(failed by file, count())`, `only(logs by kind, countDistinct(file))`, `all(logs where kind = "X" by file, any(where
    // denied))`, `count(failed by file having count() > 2)`, where the parser stands at the table: an aggregate over the
    // groups of a table's rows. The rows and their groups come first, as a question says them (`where`, the words of
    // time, `by KEYS`, `every`, and `having`, which is the groups' `where`); then, after the last comma, what is asked
    // of each group, written of a group as a pivot's columns are: what `max`, `only`, `sum` gather, the condition of
    // `all`, what `largest` and `smallest` go by. `count`, `any` and `none` ask nothing of each: how many groups there
    // are, whether there is one. One shape for them all, the shape `all(T where …, CONDITION)` and `largest(T where …,
    // COLUMN)` have of rows. (`all` had it and the others were written as a question within, `max(T show count() by K)`:
    // "the same number in each group" was asked for as `only(count(…) by K)` by six readings. DESIGN.md §11.407, §11.436.)
    // Null: no table and `by` at the head (`avg(sales by account sort month last 3)` goes along rows, not over groups).
    Expr? OfGroups(Token name)
    {
        string call = name.Text;
        if (Cur.Kind != Tok.Name || Along(call) || call == "percentile" || !Aggregates.Contains(call) && call is not ("any" or "none" or "all" or "largest" or "smallest" or "first" or "last")
            || _tokens[_pos + 1] is { Kind: Tok.Sym, Text: "." or "(" or ")" or "," }) return null;
        int depth = 0, close = -1, comma = -1, by = -1, having = -1;
        bool ordered = false;
        for (int i = _pos; i < _tokens.Count && close < 0; i++)
        {
            var t = _tokens[i];
            if (depth == 0 && i > _pos && t.Kind == Tok.Name)
            {
                if (by < 0) { if (t.Text == "by") by = i; }
                // (`… sort M last N` goes along rows; `by K of ROW` is said of what it was: neither is of groups.)
                else if (t.Text is "sort" or "of" || t.Text == "last" && !(i + 1 < _tokens.Count && _tokens[i + 1] is { Kind: Tok.Sym, Text: "(" })) ordered = true;
                else if (having < 0 && t.Text == "having") having = i;
            }
            if (t.Kind != Tok.Sym) continue;
            if (t.Text is "(" or "[") depth++;
            else if (depth == 0 && t.Text == ")") close = i;
            else if (t.Text is ")" or "]") depth--;
            else if (depth == 0 && t.Text == "," && by >= 0) comma = i;
        }
        if (by < 0 || close < 0 || ordered) return null;
        var table = _tokens[_pos];
        // (`any(T after this within 1s by file)`, `count(T during this by id)`: nothing asked of each group, and the rows
        // are held against the row that asks. Those alike that row were meant, which is `same`: said as of any `by` there.)
        if (call is "count" or "any" or "none" && Enumerable.Range(_pos, by - _pos).Any(i => _tokens[i] is { Kind: Tok.Name, Text: "this" })) return null;
        // (What is asked of each group, after the last comma: not of `count`, `any`, `none`, whose commas are between keys.)
        bool each = call is not ("count" or "any" or "none" or "first" or "last");
        // (Nothing asked of each: of `all`, said; of the others the head may be a column, `sum(amount by account)`, and
        // what `by` is there is said of it as of any.)
        if (each && comma < 0)
        {
            if (call != "all") return null;
            throw SyntaxException.At($"all(…) over the groups of '{table.Text}' takes, after the keys and a comma, what must hold of each group: all({table.Text} … by KEY, count() > 5), all({table.Text} … by KEY, any(where …))", _tokens[by].Start, _tokens[close].Start);
        }
        int end = each ? comma : close;
        if (having > end) having = -1;
        string clauses = _text[table.End.._tokens[having >= 0 ? having : end].Start].Trim();
        string? held = having >= 0 ? _text[_tokens[having].End.._tokens[end].Start].Trim() : null;
        var (from, to) = each ? (_tokens[comma].End, _tokens[close].Start) : (_tokens[end].Start, _tokens[end].Start);
        string? asked = each ? _text[from..to].Trim() : null;
        if (asked is { Length: 0 } || held is { Length: 0 }) throw SyntaxException.At(asked is { Length: 0 } ? $"after the comma, what {call}(…) asks of each group" : "after `having`, the condition of the groups", _tokens[end].Start, _tokens[close].Start);
        if (asked != null)
        {
            Expr of;
            try { of = Parse(asked).Root; }
            catch (SyntaxException e) { throw SyntaxException.At(e.Message, from, to); }
            // (`any(拒否)`, a table there: the whole of it, the same for every group, and so true of all or of none.)
            if (OfNoGroup(of) is { } whole)
            {
                string said = asked[whole.Start..whole.End], kept = ((NameSeg)((PathExpr)whole.Arg!).Segs[0]).Name;
                // (The table the groups are of, named again, `all(T by k, all(T, x > 3))`: its rows in a group are the
                // group's rows, with nothing to keep them by. It was told to write `all(where T, x > 3)`, as of a subset,
                // which nothing reads. DESIGN.md §11.446.)
                string own = kept == table.Text
                    ? System.Text.RegularExpressions.Regex.Replace(said, $@"^(\w+\(\s*){System.Text.RegularExpressions.Regex.Escape(kept)}(\s+where\b|\s*,|\s*\))?", m => m.Groups[1].Value
                        + (m.Groups[2].Value.Trim() switch { "where" => "where", "," => "where true,", ")" => whole.Name == "count" ? ")" : "COLUMN)", _ => "" }))
                    : System.Text.RegularExpressions.Regex.Replace(said, $@"^(\w+\(\s*){System.Text.RegularExpressions.Regex.Escape(kept)}(?:\s+where\b)?", m => $"{m.Groups[1].Value}where {kept}{(m.Value.EndsWith("where", StringComparison.Ordinal) ? " and" : "")}");
                throw SyntaxException.At($"`{said}` is of the whole table, the same for every group: of a group's own rows, no table before the `where`, `{own}`", from, to);
            }
        }
        // (Read as the question of groups it is: what is asked of each is what it shows, the condition of the groups a
        // column it keeps them by. Named by what is written.)
        var shown = new List<string>();
        if (asked != null) shown.Add(asked);
        // (`having around M within 3d`: within brackets, as the question written out has an `around` of its rows.)
        if (held != null) shown.Add($"{Workbook.GroupsKept} = {(System.Text.RegularExpressions.Regex.IsMatch(held, @"\baround\b") ? $"({held})" : held)}");
        string written = System.Text.RegularExpressions.Regex.Replace(_text[table.Start.._tokens[close].Start], @"\s+", " ").Trim();
        GroupsAsked groups;
        try { groups = Workbook.GroupsWithin(call, $"{table.Text} show {(shown.Count > 0 ? string.Join(", ", shown) : "count()")} {clauses}{(held != null ? $" having {Workbook.GroupsKept}" : "")}", written); }
        catch (SyntaxException e) { throw SyntaxException.At(e.Message, table.Start, _tokens[close].Start); }
        // (`any(logs where denied by file)`: whether there is a group, which is whether there is a row, and `by` says
        // nothing there. Those of the file of the row that asks were meant, `same`: it was answered ✓ of every row, by
        // the rows of any file. A condition of the groups is what `any` and `none` ask of them. DESIGN.md §11.437.)
        if (call is "any" or "none" && held == null)
        {
            string keys = string.Join(", ", groups.Keys.Select(k => BookParser.Said(k.Name)));
            throw SyntaxException.At($"`by` makes groups, one of each {keys}, and whether there is one is whether there is a row, {call}({table.Text} …): of the rows alike the row that asks, `same`, {call}({table.Text} … same {keys}); "
                + $"of the groups, the condition that keeps them, {call}({table.Text} by {keys} having count() > 1)", _tokens[by].Start, _tokens[close].Start);
        }
        _groups.Add(groups);
        _pos = close;
        var rows = new PathExpr([new NameSeg(groups.Text)], table.Start, _tokens[end].Start);
        string first = groups.Columns[0].Name;
        return call switch
        {
            "all" => Called(name, [], rows, null, [], null, true, new PathExpr([new NameSeg(first)], from, to), false, true),
            "any" or "none" => Called(name, [], rows, null, [], null, true, null, false, true),
            "count" or "first" or "last" => Called(name, [], rows, null, [], null, false, null, false, true),
            "largest" or "smallest" => Called(name, [], rows, null, [], first, false, null, false, true),
            _ => Called(name, [], new PathExpr([new NameSeg(groups.Text), new NameSeg(first)], table.Start, to), null, [], null, false, null, false, true),
        };
    }

    // An aggregate of a table named, with nothing that ties it to the row that asks.
    static CallExpr? OfNoGroup(Expr e) => e switch
    {
        CallExpr { Name: "count" or "first" or "last", Arg: PathExpr { Segs: [NameSeg] }, By.Count: 0, IsAggregate: true } c when !Asks(c.Where) => c,
        CallExpr c => c.Args.Select(OfNoGroup).FirstOrDefault(x => x != null),
        BinaryExpr b => OfNoGroup(b.Left) ?? OfNoGroup(b.Right),
        UnaryExpr u => OfNoGroup(u.Operand),
        MemberExpr m => OfNoGroup(m.Of),
        _ => null,
    };

    static bool Asks(Expr? e) => e switch
    {
        PathExpr { Segs: [NameSeg { Name: "this" }, ..] } => true,
        CallExpr { IsAggregate: true } => true,
        CallExpr c => c.Args.Any(Asks) || Asks(c.Where),
        BinaryExpr { SameAs: not null } => true,
        BinaryExpr b => Asks(b.Left) || Asks(b.Right),
        UnaryExpr u => Asks(u.Operand),
        MemberExpr m => Asks(m.Of),
        _ => false,
    };

    // `first(成功 after 最後の失敗 same 元, wc)`, where the parser stands at `same`, after a word of time and the row it names: the rows whose 元
    // and wc are those of that row. The row is said once, and its keys beside it: `by (元, wc) of 最後の失敗` named it a second
    // time, and left out, the row found was of another file with nothing said (Soro-Lab r83 to r111, eighteen readings).
    // Read as the conditions it is, `元 = 最後の失敗.元 and wc = 最後の失敗.wc`; of `this` (or a time of it, `after this.時刻`), marked, for
    // an aggregate to match them as its own. DESIGN.md §11.407.
    Expr Alike(Expr time, Expr row)
    {
        int at = Take().Start;
        if (row is CallExpr { Name: Moments or RowsKept })
            throw SyntaxException.At("`same COLUMN` is of the one row named before it, and here are several: `where` says whose the rows are", at, _tokens[_pos - 1].End);
        if (row is not (PathExpr or CallExpr { Name: "first" or "last" } or MemberExpr))
            throw SyntaxException.At("`same COLUMN` is of the row named before it, and here is a time: a mark or a value that names a row, `first(…)`, `last(…)`, or `this` (after lastFailure same file)", row.Start, row.End);
        // (`after 印.時刻 same 元`, `after this.終了.時刻 same wc`: a time of a row names the row it is read from, and the key is
        // that row's: NameSeg.OfRow. It was "a date and time has .date, .hour, …, not '.wc'"; and `after this.終了 same 版` was
        // the 版 of the row that begins the pair, read as `this same 版`. Soro-Lab r117, DESIGN.md §11.415.)
        bool mine = row is PathExpr { Segs: [NameSeg { Name: "this" }, ..] own } && own.All(s => s is NameSeg);
        foreach (var key in Keys())
        {
            int end = _tokens[_pos - 1].End;
            Expr its = row is PathExpr path ? new PathExpr([.. path.Segs, new NameSeg(key) { OfRow = true }], row.Start, end)
                : row is MemberExpr member ? member with { Names = [.. member.Names, key], End = end, OfRow = true }
                : new MemberExpr(row, [key], row.Start, end) { OfRow = true };
            var alike = (BinaryExpr)Binary("=", new PathExpr([new NameSeg(key)], at, end), its) with { Grouped = true };
            time = Binary("and", time, mine ? alike with { SameAs = key } : alike);
        }
        return time;
    }

    // The conditions `K = this.K` of `after this same K`, among those that hold together, put into the keys the aggregate matches by.
    // (`of`: whose each key is, beside `keys`: null, the row that asks. A key said of two rows stays a condition of the second.)
    static Expr? SameAsThis(Expr? where, List<string> keys, List<Expr?> of)
    {
        while (of.Count < keys.Count) of.Add(null);
        if (where is BinaryExpr { SameAs: { } key } alike)
        {
            var whose = alike.Right is PathExpr { Segs.Count: > 2 } its ? its : null;
            int at = keys.IndexOf(key);
            if (at < 0) { keys.Add(key); of.Add(whose); return null; }
            return whose == null ? of[at] == null ? null : where
                : of[at] is PathExpr said && said.Segs.SequenceEqual(whose.Segs) ? null : where;
        }
        if (where is not BinaryExpr { Op: "and" } both || both.Grouped) return where;
        var (left, right) = (SameAsThis(both.Left, keys, of), SameAsThis(both.Right, keys, of));
        return left == null ? right : right == null ? left : ReferenceEquals(left, both.Left) && ReferenceEquals(right, both.Right) ? both : both with { Left = left, Right = right };
    }

    // Whether the parser stands at `after`, `before` or `during` said of a row's time. `alone`: nothing was read before
    // it, where the word may as well be a name (a column called `before`): then what follows must begin a row or a
    // time, not go on from a name (`before > 3`, `before has "x"`, `before.x`, `before(…)`).
    bool AtInTime(bool alone)
    {
        if (!(IsWord("after") || IsWord("before") || IsWord("during") || IsWord("at") || IsWord("around"))) return false;
        if (!alone) return true;
        var next = _tokens[Math.Min(_pos + 1, _tokens.Count - 1)];
        return next.Kind is Tok.Number or Tok.String or Tok.Date or Tok.DateTime or Tok.Month
            || next.Kind == Tok.Name && !Reserved.Contains(next.Text) && next.Text is not ("starts" or "ends" or "in" or "line" or "is" or "gap") && !(next.Text == "last" && !At(2, "("))
            || next is { Kind: Tok.Sym, Text: "(" } && _pos + 3 < _tokens.Count && _tokens[_pos + 2].Kind == Tok.Name && At(3, "where");
    }

    // `after ROW`, `before ROW within 2min`, `during ROW`, `during ROW to next`, `at MOMENT`, `around MOMENTS within 30s`, where
    // the parser stands at one: one more condition of the rows, with `and`, after what was read of them (null: nothing yet).
    Expr InTime(Expr? where)
    {
        string word = Cur.Text;
        var than = Phrase();
        where = where == null ? than : new BinaryExpr("and", where, than, where.Start, than.End);
        // (`after 停止 within 1h and 内容 has "Started"`: the conditions go on with `and`, in any order, as with `where`.
        // The time, and the length after `within`, took the whole of what followed, `1h and 内容 has "Started"`, and
        // said it was no length. Soro-Lab r52, DESIGN.md §11.275.)
        while (IsWord("and")) { _pos++; where = Binary("and", where, Not()); }
        if (IsWord("or")) throw Here($"`or` after `{word} …` could be read two ways: write what is either way in parentheses, before or after it (where (A or B) {word} …)");
        return where;
    }

    // One of them, as far as it goes.
    Expr Phrase()
    {
        var word = Take();
        var of = Moment();
        // (`around A, B within 1s`: several moments, as a table's `where` and a question take them. A comma after them
        // that begins no moment followed by how far, `all(T where … around A within 1s, …)`, is the aggregate's: there
        // `within` or `before` comes first. DESIGN.md §11.350.)
        if (word.Text == "around")
        {
            var several = new List<Expr> { of };
            while (IsSym(","))
            {
                int back = _pos;
                _pos++;
                Expr next;
                try { next = Moment(); }
                catch (SyntaxException) { _pos = back; break; }
                if (!(IsSym(",") || IsWord("within") || IsWord("before") || IsWord("after"))) { _pos = back; break; }
                several.Add(next);
            }
            if (several.Count > 1) of = new CallExpr(Moments, false, several, null, null, [], null, several[0].Start, several[^1].End);
            // (`around ジョブ.開始 where 終了 is empty within 2s`: the rows of a table a condition keeps written without their
            // brackets, where the `where` could as well be read of the table looked in (`全体 where … around …`); and
            // `around ジョブ where 終了 is empty).開始`, the bracket that opens left out. Said how they are written, wherever
            // `around` stands: it was said of a table's `where` and a question alone, by their text. DESIGN.md §11.143, §11.350.)
            if (IsWord("where") && several[^1] is PathExpr { Segs: [NameSeg table, ..] } last)
            {
                string rest = _text[Cur.End..].Trim();
                var unopened = System.Text.RegularExpressions.Regex.Match(rest, @"^(.+?)\)\s*\.\s*([\p{L}_][\p{L}\p{Nd}_]*)");
                var cut = System.Text.RegularExpressions.Regex.Match(rest, @"^(.+?)\s+(?:within|before|after)\s");
                if (unopened.Success && last.Segs.Count == 1)
                    throw new SyntaxException($"a bracket is closed that none opens: the rows of '{table.Name}' a condition keeps, as the moments, stand in brackets, around ({table.Name} where {unopened.Groups[1].Value.Trim()}).{unopened.Groups[2].Value}");
                if (last.Segs is [_, NameSeg column])
                    throw new SyntaxException($"the rows of '{table.Name}' a condition keeps, as the moments, are written in brackets: around ({table.Name} where {(cut.Success ? cut.Groups[1].Value.Trim() : rest)}).{column.Name} (a `where` after the column could be read of the table looked in, which is narrowed before `around`: TABLE where CONDITION around …)");
            }
        }
        if (word.Text == "during" && IsWord("within")) throw new SyntaxException("`during ROW` is the time of that row of a pair, from its beginning to its end: no `within` after it (so long after it began: `after ROW.began within 2min`, by the column of when it began)");
        if (word.Text == "at" && IsWord("within")) throw new SyntaxException("`at MOMENT` is of the rows that time is in (the row of a pair or a pivot that was going on then): no `within` after it (the rows no further from a time than so long: `around MOMENT within 30s`)");
        // (`around ROW before 2s after 5min`: from so long before it to so long after it, as a question and a table
        // say their `around MOMENTS before 10s after 3min`: one `around`, wherever it is written. Here it took `within`
        // alone, and the other was to be written out as `after this.時刻 - 2s before this.時刻 + 5min`, which a row cannot be.
        // Straight after `around ROW`, `before` and `after` are of how long; further on, of a row or a time as ever.)
        Expr? about = null;
        if (word.Text == "around" && (IsWord("before") || IsWord("after")))
        {
            Expr? back = null, on = null;
            bool backRows = false, onRows = false;
            if (IsWord("before")) { _pos++; back = Moment(); backRows = InRows(); }
            if (IsWord("after")) { _pos++; on = Moment(); onRows = InRows(); }
            if (IsWord("within")) throw new SyntaxException("`around ROW within 30s` is so long before it and after it; `around ROW before 10s after 3min` says each: not both");
            if (back != null && on != null && backRows != onRows) throw new SyntaxException("`around ROW before … after …` is in rows on both sides or in time on both: before 3 rows after 10 rows, before 10s after 3min");
            if (backRows || onRows) return FromRow(word, of, back, on);
            var none = new SpanLit(TimeSpan.Zero, of.End, of.End);
            about = new CallExpr("around", false, [of, back ?? none, on ?? none], null, null, [], null, word.Start, (on ?? back)!.End);
        }
        else if (word.Text == "around" && !IsWord("within")) throw new SyntaxException("after `around ROW`, how far from it: `around this within 3 rows` (so many rows before it and after it), `around this.time within 100ms` (the rows no further than that before it or after it), or `around this.time before 2s after 5min` (from so long before it to so long after it)");
        // (`after 開始 within 2min`: no later than so long after it. The first error after a job was one of sixteen
        // minutes later, of nothing to do with it; within a while, none is found, which says so. DESIGN.md §11.133.)
        Expr? within = null;
        if (IsWord("within"))
        {
            _pos++;
            within = Moment();
            if (InRows()) return FromRow(word, of, within, within);
        }
        // (`during ジョブ to next`: from when the row began until the next of its pair begins, ended or not: what
        // came after a job that ended and before the next one, which `during` stops short of and `after 開始
        // within 1min` guesses at. DESIGN.md §11.170.)
        // (`after ジョブ to next`: from when it was over until the next begins: the rest of `during ジョブ to next` after
        // `during ジョブ`, so that the three share no moment and leave none out. Of a row that did not end there is no
        // such time: it lasts until the next begins. What came after a job had ended, a timeout waiting for a
        // completion that never arrived, stood in one column with what came while a job ran. Soro-Lab r55, DESIGN.md
        // §11.281. Read as the two conditions it is: after the row, and before the next of its pair begins.)
        // (`during A to B`: from one row or time to another, both of it: from when A began to when B was over. The one
        // span between two rows that holds what was written in the very second of either, which `after A before B`
        // leaves out. Workbook.Stood; DESIGN.md §11.296.)
        bool afterToNext = false;
        if (within == null && word.Text is "during" or "after" && IsWord("to"))
        {
            _pos++;
            if (IsWord("next"))
            {
                within = new TextLit("next", Cur.Start, Cur.End);
                _pos++;
                afterToNext = word.Text == "after";
            }
            else if (word.Text == "after") throw new SyntaxException("after `after ROW to`, `next`: from when the row was over until the next of its pair begins. Up to another row or time: `during ROW to OTHER` (from the one to the other, both of it), or `after ROW before OTHER` (between the two, neither of it)");
            else within = Moment();
        }
        else if (word.Text == "after" && within != null && IsWord("to")) throw new SyntaxException("`after ROW to next` is the whole time from when the row was over until the next of its pair begins: no `within` in it (so long after it, and before the next: `after ROW within 1min and during ROW to next`)");
        Expr time = about ?? (afterToNext
            ? new BinaryExpr("and",
                new CallExpr("after", false, [of], null, null, [], null, word.Start, of.End),
                new CallExpr("during", false, [of, within!], null, null, [], null, word.Start, within!.End), word.Start, within.End)
            : new CallExpr(word.Text, false, within == null ? [of] : [of, within], null, null, [], null, word.Start, (within ?? of).End));
        // (`during A to B same 元`: of the row named last.)
        return IsWord("same") ? Alike(time, word.Text == "during" && within is not null and not TextLit ? within : of) : time;
    }

    // Whether how far is said in rows, `within 3 rows`, where the parser stands past the number (or the value that holds it).
    bool InRows()
    {
        if (!(IsWord("rows") || IsWord("row"))) return false;
        _pos++;
        return true;
    }

    // `after ROW within 3 rows`, with the keys of a `same` after it: counted among the rows alike that one, as `by` of
    // `next` counts them, not chosen from the three.
    CallExpr FromRow(Token word, Expr of, Expr? back, Expr? on)
    {
        var none = new NumberLit(0, Unit.None, false, of.End, of.End);
        var keys = new List<string>();
        if (IsWord("same")) { _pos++; keys = Keys(); }
        return new CallExpr(RowsFrom, false, [of, word.Text == "after" ? none : back ?? none, word.Text == "before" ? none : on ?? none], null, null, keys, null, word.Start, _tokens[_pos - 1].End) { Side = word.Text };
    }

    // The time `after`, `before`, `during`, `around` and `at` say, and the length after `within`: a value, or what is
    // worked out of some (`after this.時刻 - 2s`, `within 窓 * 2`, `after this.終了 ?? this.開始`), as far as the next word of the
    // condition: an `and` goes on with the rows, it is not of the time. A comparison in it is written in parentheses.
    Expr Moment()
    {
        // (`(ジョブ where 終了 is empty).開始`: the times of the rows of a table a condition keeps, moments of `around`, as
        // a table's `where` and a question take them. DESIGN.md §11.350. Within an aggregate the condition is its own `where`: §11.363.)
        if (IsSym("(") && _pos + 2 < _tokens.Count && _tokens[_pos + 1].Kind == Tok.Name && At(2, "where"))
        {
            int start = Cur.Start;
            _pos++;
            var table = Take();
            _pos++;
            Expr kept;
            try { kept = Condition(); Expect(")"); }
            catch (SyntaxException e) { throw new SyntaxException($"the condition of the rows of '{table.Text}' whose times are the moments cannot be read: {e.Message}", e.Inner) { From = e.From, To = e.To }; }
            // (`around (logs where 重さ = "Error") within 3 rows`: the rows themselves; of a time, those of the table's times, as
            // of a table by its name. DESIGN.md §11.409.)
            if (!IsSym(".")) return new CallExpr(RowsKept, false, [], new PathExpr([new NameSeg(table.Text)], start, _tokens[_pos - 1].End), kept, [], null, start, _tokens[_pos - 1].End);
            _pos++;
            var column = Take();
            if (column.Kind != Tok.Name) throw SyntaxException.At($"after ({table.Text} where …)., the column of those rows", column.Start, column.End);
            return new CallExpr(RowsKept, false, [], new PathExpr([new NameSeg(table.Text), new NameSeg(column.Text)], start, column.End), kept, [], null, start, column.End);
        }
        var left = Add();
        while (IsSym("??")) { _pos++; left = Binary("??", left, Add()); }
        return left;
    }

    // What a call comes to, read as far as its closing bracket.
    Expr Called(Token name, List<Expr> args, Expr? arg, Expr? where, List<string> by, string? sort, bool some, Expr? every, bool turnedAround, bool aggregate, List<Expr?>? byOf = null)
    {
        int end = Cur.End;
        // (`any(処理 containing this same 元)`: of the rows of a pair, those going on at a row are said `at` it. It was asked for as
        // a word to be added. Soro-Lab r118, DESIGN.md §11.416.)
        if (aggregate && Cur is { Kind: Tok.Name, Text: "containing" or "contains" or "covering" or "covers" or "spanning" or "enclosing" or "overlapping" })
            throw Here($"unexpected '{Cur.Text}': the rows of a pair (or a pivot) that a row or a time falls within, those going on then, are `at` it: {name.Text}(TABLE at this same COLUMN)");
        Expect(")");
        if (some)
        {
            if (every != null)
            {
                Expr fails = new UnaryExpr("not", every with { Grouped = true }, every.Start, every.End) { Grouped = true, OfAll = true, Unwritten = "not" };
                where = where == null ? fails : new BinaryExpr("and", where with { Grouped = true }, fails, where.Start, fails.End) { Grouped = true, Unwritten = "not" };
            }
            var count = new CallExpr("count", true, args, arg, where, by, sort, name.Start, end) { ByOf = byOf };
            if (++_operators > MostOperators) throw new SyntaxException($"the formula is too long (more than {MostOperators} operators): calculate it in parts, as columns or values");
            return new BinaryExpr(name.Text == "any" ? ">" : "=", count, new NumberLit(0, Unit.None, false, end, end), name.Start, end) { Grouped = true };
        }
        if (name.Text == "rank") return new CallExpr("rank", true, args, null, where, by, sort, name.Start, end) { Desc = turnedAround };
        string called = name.Text switch { "largest" => "last", "smallest" => "first", var said => said };
        return new CallExpr(called, aggregate, args, arg, where, by, sort, name.Start, end) { Extreme = called != name.Text, Desc = turnedAround, ByOf = byOf };
    }

    // `runs(時刻 gap 5min)`: which run of rows a row is in, 1, 2, …, a run ending where so long passes without a row (a
    // service up, then down for six days, then up again: the times it ran, as values, not read off a table and copied).
    // In the order of the table, `by` as `prev` takes it. It is what two columns write, said in one:
    // cumsum(if(prev(時刻) is empty or 時刻 - prev(時刻) >= 5min, 1, 0)). DESIGN.md §11.111.
    //
    // `runStart(時刻 gap 5min)`, `runEnd(…)`: whether a row is the first, the last, of its run: the row something came
    // up at, and the one it went quiet after, as a condition of the rows. The same runs, cut at the same rows. ("Each
    // start of the service is within a minute of a start of Studio" was checked as "of some line of Studio", the
    // weaker claim, and a start was told by what its line says, for want of this. Soro-Lab r54, DESIGN.md §11.280.)
    //
    // `gap usual`: long against how often the rows are written, as `TABLE overview` counts a silence and a pair's `gap
    // … over usual` does: twenty times the usual time between the rows (the median; of each `by`), a minute at least,
    // of twenty rows or more. The runs are then what lies between those silences, by one measure. (The length was
    // written by guess, `gap 1h` of a heartbeat of thirty seconds. Soro-Lab r54; left out in §11.278.)
    Expr Runs(Token name)
    {
        string how = name.Text == "runs"
            ? "write runs(time gap 5min): the rows in runs, a run ending where 5 minutes pass without a row (`gap usual`: where it is long against how often they are written, as an overview counts a silence; `where …` after it: of those rows alone; `by writer`: the rows of each apart)"
            : $"write {name.Text}(time gap 5min): whether the row is the {(name.Text == "runStart" ? "first" : "last")} of its run, a run ending where 5 minutes pass without a row (`gap usual`, `where …`, `by writer` as runs(…) takes them)";
        Expect("(");
        if (IsSym(")")) throw new SyntaxException(how);
        var of = Coalesce();
        if (!IsWord("gap")) throw new SyntaxException(how);
        _pos++;
        bool usual = IsWord("usual") && (At(1, ")") || At(1, "where") || At(1, "by"));
        if (usual) _pos++;
        var gap = usual ? null : Coalesce();
        // (`where`: only those rows, as `prev(x where …)` takes them; a pivot's `where` is put here for the runs of its rows.)
        Expr? where = null;
        if (IsWord("where")) { _pos++; where = Condition(); }
        var by = new List<string>();
        if (IsWord("same")) throw Apart(name.Text);
        if (IsWord("by"))
        {
            _pos++;
            by.Add(KeyedBy(name.Text));
            while (IsSym(",")) { _pos++; by.Add(KeyedBy(name.Text)); }
        }
        int end = Cur.End;
        Expect(")");
        int start = name.Start;
        // (The row beside it: the one before, where a run may begin; the one after, where it may end.)
        var before = new CallExpr(name.Text == "runEnd" ? "next" : "prev", true, [], of, where, by, null, start, end);
        Expr apart = name.Text == "runEnd" ? new BinaryExpr("-", before, of, start, end) : new BinaryExpr("-", of, before, start, end);
        Expr Number(decimal n) => new NumberLit(n, Unit.None, false, start, end);
        Expr long_ = gap != null ? new BinaryExpr(">=", apart, gap, start, end)
            : new BinaryExpr("and", new BinaryExpr("and",
                new BinaryExpr(">=", apart, new BinaryExpr("*", Number(20), new CallExpr("median", true, [], apart, where, by, null, start, end) { OfARun = true }, start, end), start, end),
                new BinaryExpr(">=", apart, new SpanLit(TimeSpan.FromMinutes(1), start, end), start, end), start, end),
                new BinaryExpr(">=", new CallExpr("count", true, [], of, where, by, null, start, end) { OfARun = true }, Number(Workbook.FewestRowsOfARhythm), start, end), start, end) { Grouped = true };
        if ((_operators += usual ? 8 : 3) > MostOperators) throw new SyntaxException($"the formula is too long (more than {MostOperators} operators): calculate it in parts, as columns or values");
        // (With no row beside it, where its own time is one: the first row of all, its time a cell that failed, was the
        // first of a run, the mistake taken up by the `or`; and with no time at all, likewise. Now it says what every
        // other row without a time says. Code review of 2026-12-17, F; DESIGN.md §11.292. Its own value is taken from
        // itself as every other row's is from the one beside it, so that a value of no time (a text) is the mistake it
        // is on the other rows, not a start: `時刻 - 時刻` is empty of an empty one alone. Code review of 2026-12-21.)
        var alone = new BinaryExpr("and", new BinaryExpr("=", before, new EmptyLit(start, end), start, end),
            new BinaryExpr("!=", new BinaryExpr("-", of, of, start, end) { Grouped = true }, new EmptyLit(start, end), start, end), start, end) { Grouped = true };
        var breaks = new BinaryExpr("or", alone, long_, start, end) { Grouped = true };
        // (`where …`: of those rows alone, this row too: a row the condition does not hold for is in no run of them.)
        if (name.Text != "runs") return where == null ? breaks : new BinaryExpr("and", where with { Grouped = true }, breaks, start, end) { Grouped = true };
        var step = new CallExpr("if", false, [breaks, new NumberLit(1, Unit.None, false, start, end), new NumberLit(0, Unit.None, false, start, end)], null, null, [], null, start, end);
        var run = new CallExpr("cumsum", true, [], step, where, by, null, start, end);
        // (A row the condition does not hold for is in no run, as it is no first and no last of one: it had the number of
        // the run before it, 0 before them all, and countDistinct(runs(… where …)) counted one more. DESIGN.md §11.408.)
        return where == null ? run : new CallExpr("if", false, [where with { Grouped = true }, run, new EmptyLit(end, end)], null, null, [], null, start, end);
    }

    // `changed(版 by 発信)`: whether a row's value is another than the one before it had (of the same 発信): the row a
    // version, a state, an address changes at. A row with none is no change and is not compared with (a line of a
    // log that says no version stands between two that say the same), and the first that says one changed from
    // nothing. It is what `版 != prev(版 by 発信) and prev(版 by 発信) != empty` writes, said once: the second half
    // was the one left out, and then the first row of each writer was a change. Soro-Lab r41, r50.
    Expr Changed(Token name)
    {
        const string how = "write changed(version): whether the value is another than on the row before that has one (`by writer`: the row before of the same writer; `where …`: of those rows alone); the first row with a value is no change";
        Expect("(");
        if (IsSym(")") || IsWord("where") || IsWord("by")) throw new SyntaxException(how);
        var of = Coalesce();
        int start = name.Start;
        // (Neither condition of the rows before is written: by its words the one is `of`, the other the `where`. Expr.Unwritten.)
        Expr filled = new BinaryExpr("!=", of, new EmptyLit(of.End, of.End), of.Start, of.End) { Grouped = true, Unwritten = "filled" };
        Expr where = filled;
        Expr? among = null;
        if (IsWord("where")) { _pos++; var said = Condition(); among = said with { Grouped = true }; where = new BinaryExpr("and", among, filled, said.Start, said.End) { Grouped = true, Unwritten = $"filled {_text[of.Start..of.End]} and" }; }
        var by = new List<string>();
        if (IsWord("same")) throw Apart(name.Text);
        if (IsWord("by"))
        {
            _pos++;
            by.Add(KeyedBy(name.Text));
            while (IsSym(",")) { _pos++; by.Add(KeyedBy("changed")); }
        }
        if (!IsSym(")")) throw new SyntaxException(how);
        int end = Cur.End;
        Expect(")");
        var before = new CallExpr("prev", true, [], of, where, by, null, start, end);
        if ((_operators += 4) > MostOperators) throw new SyntaxException($"the formula is too long (more than {MostOperators} operators): calculate it in parts, as columns or values");
        // (`where …`: of those rows alone, this row too. A row the condition does not hold for is none of them, and
        // no change: it was held against the last of them all the same, the condition being of the rows before it
        // only. Code review of 0.3.1.)
        Expr here = among == null ? filled : new BinaryExpr("and", among, filled, start, end);
        if (among != null && ++_operators > MostOperators) throw new SyntaxException($"the formula is too long (more than {MostOperators} operators): calculate it in parts, as columns or values");
        return new BinaryExpr("and",
            new BinaryExpr("and", here, new BinaryExpr("!=", before, new EmptyLit(end, end), start, end), start, end),
            new BinaryExpr("!=", of, before, start, end), start, end) { Grouped = true };
    }
}
