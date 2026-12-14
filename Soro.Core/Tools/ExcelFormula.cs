using System.Globalization;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// A formula of a book as a formula of Excel. Columns are named, as in the book: a cell of the same
/// row is <c>[@[金額]]</c>, a whole column of a table <c>明細[[金額]]</c>, a `value` a defined name.
///
/// Almost nothing here needs to be entered as an array formula: a condition over the rows of a
/// table is written with SUMPRODUCT, which takes arrays as they are. The exceptions are the
/// smallest, the largest and the middle value of the rows that match a condition
/// (<see cref="AsArray"/> says when), which Excel has no function for.
///
/// What has no plain formula (a running total by group, an aggregate of a formula) raises
/// <see cref="NotSupportedException"/> with the reason: that column is then written as values, and
/// the export says so.
/// </summary>
sealed class ExcelFormula(Workbook wb, Func<TableData, string> tableName, Func<string, string> valueName)
{
    // Where a formula stands: on a row of a table (`Array` false: its columns are cells of that
    // row), or over a table's rows at once (`Array` true: its columns are whole columns). Outer:
    // the row a condition inside an aggregate is asked from.
    sealed record Scope(TableData? Table, bool Array, Scope? Outer = null, Column? Cell = null);

    static NotSupportedException No(string why) => new(why);

    /// <summary>Whether the formula last made must be entered as an array formula (a cell of its own, with braces in Excel).</summary>
    public bool AsArray { get; private set; }

    string Entered(string formula)
    {
        AsArray = true;
        return formula;
    }

    string Start(Expr root, Scope scope)
    {
        AsArray = false;
        return Expr(root, scope);
    }

    /// <summary>The formula of a calculated column, or of a pivot's cell column, for each of its rows.</summary>
    public string ForColumn(TableData t, Column c) =>
        // (The cells of a pivot of `every day` are empty before the first row of their column and after its last, where a
        // formula of Excel says 0: written as values.)
        c.CellIndex >= 0 && t.Decl.PivotEvery.Count > 0 ? throw No("the cells of a pivot of `every` are empty outside the days their column has rows of, which a formula does not say")
        : Start(c.Decl!.Formula!.Root, new Scope(t, false, null, c.CellIndex >= 0 ? c : null));

    public string ForValue(Formula f) => Start(f.Root, new Scope(null, false));

    /// <summary>A check as one cell that is TRUE when it holds: for a check on a table, when no row fails it.</summary>
    public string ForCheck(TableData? t, Formula f) =>
        t == null ? Start(f.Root, new Scope(null, false)) : $"SUMPRODUCT(--NOT({Start(f.Root, new Scope(t, true))}))=0";

    // ---- pieces ----

    public static string Number(decimal n) => n.ToString("0.############################", CultureInfo.InvariantCulture);
    public static string Text(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";

    /// <summary>A column's name inside a structured reference: [ ] # ' are written with ' before them.</summary>
    public static string Name(string column) => column.Replace("'", "''").Replace("[", "'[").Replace("]", "']").Replace("#", "'#");

    // As a file holds them, not as Excel shows them: on the screen a cell of the same row is [@金額],
    // in the file it is 明細[[#This Row],[金額]], and Excel does not open a file that says it the short way.
    string Whole(TableData t, string column) => $"{tableName(t)}[{Name(column)}]";
    string Ref(Scope s, Column c) => s.Array ? Whole(s.Table!, c.Name) : $"{tableName(s.Table!)}[[#This Row],[{Name(c.Name)}]]";

    /// <summary>A value of the book as Excel writes it in a formula; a month is the text 2027-01, as its cells are.</summary>
    public string Literal(Value v) => v switch
    {
        NumberValue n => Number(n.N),
        TextValue t => Text(t.S),
        MonthValue m => Text($"{m.Year:0000}-{m.Month:00}"),
        DateValue d => $"DATE({d.D.Year},{d.D.Month},{d.D.Day})",
        DateTimeValue t => Moment(t.T),
        SpanValue span => Days(span.S),
        BoolValue b => b.B ? "TRUE" : "FALSE",
        RowValue r => Text(wb.KeyText(r)),
        EmptyValue => "\"\"",
        _ => throw No("a failed cell cannot be written in a formula"),
    };

    static string Moment(DateTime t) =>
        $"(DATE({t.Year},{t.Month},{t.Day})+TIME({t.Hour},{t.Minute},{t.Second}){(t.Millisecond == 0 ? "" : "+" + Number(t.Millisecond / 86_400_000m))})";

    // A length of time is days in Excel (a part of a day, for less): what lies between two of its days and times.
    static string Days(TimeSpan span) => Number((decimal)span.Ticks / TimeSpan.TicksPerDay);

    string Expr(Expr e, Scope s)
    {
        switch (e)
        {
            case NumberLit n: return Number(n.Value);
            case TextLit t: return Text(t.Value);
            case DateLit d: return $"DATE({d.Value.Year},{d.Value.Month},{d.Value.Day})";
            case DateTimeLit at: return Moment(at.Value);
            case SpanLit span: return Days(span.Value);
            case MonthLit m: return Text($"{m.Year:0000}-{m.Month:00}");
            case BoolLit b: return b.Value ? "TRUE" : "FALSE";
            case EmptyLit: return "\"\"";
            case UnaryExpr u: return u.Op == "not" ? $"NOT({Expr(u.Operand, s)})" : $"(-{Expr(u.Operand, s)})";

            // (終了 - 開始).minutes, max(時刻).date: what it comes to is a date, a time or a length of time (a row is
            // named by a column, not by a bracket).
            case MemberExpr m:
            {
                var text = Expr(m.Of, s);
                bool monthText = false;
                foreach (var name in m.Names)
                {
                    text = name switch
                    {
                        "days" => text, "hours" => $"({text}*24)", "minutes" => $"({text}*1440)", "seconds" => $"({text}*86400)", "milliseconds" => $"({text}*86400000)",
                        "year" when monthText => $"VALUE(LEFT({text},4))", "month" when monthText => $"VALUE(RIGHT({text},2))",
                        "yearMonth" => $"TEXT({text},\"yyyy-mm\")", "year" => $"YEAR({text})", "month" => $"MONTH({text})", "day" => $"DAY({text})",
                        // (The Monday of its week: WEEKDAY(…,3) counts from Monday, 0.)
                        "week" => $"(INT({text})-WEEKDAY({text},3))",
                        "date" => $"INT({text})", "hour" => $"HOUR({text})", "minute" => $"MINUTE({text})", "second" => $"SECOND({text})",
                        _ => throw No($"'.{name}' after a bracket is a part of a date or of a length of time"),
                    };
                    monthText = name == "yearMonth";
                }
                return text;
            }

            case BinaryExpr b:
            {
                // (Levels are compared by how grave they are, `重さ >= "Warn"`: Excel compares the letters. Written as values.)
                if (b.Op is "<" or "<=" or ">" or ">=" && (b.Left as TextLit ?? b.Right as TextLit) is { Value: var level } && Workbook.IsLevel(level))
                    throw No("levels are compared by how grave they are, where Excel compares their letters");
                var (l, r) = (Expr(b.Left, s), Expr(b.Right, s));
                return b.Op switch
                {
                    "??" when s.Array => throw No("`??` over a whole column at once has no plain formula"),
                    "??" => $"IF({l}=\"\",{r},{l})",
                    // Over whole columns AND and OR would take everything at once: there, true is 1 and they are a product and a sum.
                    "and" => s.Array ? $"(({l})*({r})>0)" : $"AND({l},{r})",
                    "or" => s.Array ? $"(({l})+({r})>0)" : $"OR({l},{r})",
                    "!=" => $"({l}<>{r})",
                    // (The text anywhere in it, large and small letters alike. Not SEARCH: there * ? ~ are wildcards, and
                    // `has "*"` would hold of every text.)
                    "has" => $"ISNUMBER(FIND(UPPER({r}),UPPER({l})))",
                    "has word" => throw No("`has word` has no plain formula: write `has`"),
                    "starts" => $"(LEFT({l},LEN({r}))={r})",
                    "ends" => $"(RIGHT({l},LEN({r}))={r})",
                    _ => $"({l}{b.Op}{r})",
                };
            }

            case CallExpr c when c.IsAggregate:
                return Aggregate(c, s);

            case CallExpr c:
            {
                var args = c.Args.Select(a => Expr(a, s)).ToList();
                return (c.Name, args.Count) switch
                {
                    // (More ways: IFs one in another, as every Excel has them.)
                    ("if", >= 3) when args.Count % 2 == 1 => Enumerable.Range(0, args.Count / 2).Reverse().Aggregate(args[^1], (rest, i) => $"IF({args[2 * i]},{args[2 * i + 1]},{rest})"),
                    ("abs", 1) => $"ABS({args[0]})",
                    ("mod", 2) => $"MOD({args[0]},{args[1]})",
                    ("sqrt", 1) => $"SQRT({args[0]})", ("pi", 0) => "PI()",
                    ("exp", 1) => $"EXP({args[0]})", ("ln", 1) => $"LN({args[0]})", ("log10", 1) => $"LOG10({args[0]})",
                    ("round", 1) => $"ROUND({args[0]},0)",
                    ("round", 2) => $"ROUND({args[0]},{args[1]})",
                ("len", 1) => $"LEN({args[0]})", ("trim", 1) => $"TRIM({args[0]})",
                ("lower", 1) => $"LOWER({args[0]})", ("upper", 1) => $"UPPER({args[0]})",
                ("left", 2) => $"LEFT({args[0]},{args[1]})", ("right", 2) => $"RIGHT({args[0]},{args[1]})",
                ("mid", 3) => $"MID({args[0]},{args[1]},{args[2]})", ("replace", 3) => $"SUBSTITUTE({args[0]},{args[1]},{args[2]})",
                ("number", 1) => $"VALUE({args[0]})",
                // (A level: the spelling looked up among them all, as level() does (= is large and small letters alike, and
                // knows no wildcards); another text as it is, trimmed. The text is written twice, not once for each spelling:
                // a formula of its own in it stays well under Excel's length.)
                ("level", 1) when s.Array => throw No("level() over a whole column at once has no plain formula"),
                ("level", 1) => $"IFERROR(LOOKUP(2,1/(TRIM({args[0]})={{{string.Join(",", Workbook.LogLevels.SelectMany(l => l.Spellings).Select(w => $"\"{w}\""))}}}),"
                    + $"{{{string.Join(",", Workbook.LogLevels.SelectMany(l => l.Spellings.Select(_ => $"\"{l.Level}\"")))}}}),TRIM({args[0]}))",
                // (The first line and the rest, as cut at the first line break: a cell of Excel keeps them as CHAR(10).)
                ("firstLine", 1) => $"TRIM(IFERROR(LEFT({args[0]},FIND(CHAR(10),{args[0]})-1),{args[0]}))",
                ("body", 1) => $"IFERROR(MID({args[0]},FIND(CHAR(10),{args[0]})+1,LEN({args[0]})),\"\")",
                    _ => throw No($"the function '{c.Name}' has no Excel formula here"),
                };
            }

            case PathExpr p:
                return Path(p, s);

            default:
                throw No("this expression has no Excel formula");
        }
    }

    string Path(PathExpr p, Scope s)
    {
        var head = ((NameSeg)p.Segs[0]).Name;
        int next = 1;
        string text;
        Column? column = null;

        // A column of the row the formula stands on, or of a row around it.
        Scope? found = null;
        for (var scope = s; scope != null && found == null; scope = scope.Outer)
            if (scope.Table?.Find(head) is { } c) (found, column) = (scope, c);

        // A column that came by a `join`, read with the name its table was joined under (顧客.名前): a column of the row all the same.
        if (found == null && p.Segs is [_, NameSeg joinedName, ..])
        {
            bool within = false;
            if (wb.FindTable(head) is { } whole)
                for (var scope = s; scope != null && !within; scope = scope.Outer) within = scope.Table == whole;
            for (var scope = within ? null : s; scope != null && found == null; scope = scope.Outer)
                if (scope.Table?.Columns.FirstOrDefault(x => x.Alias == head && x.OfName == joinedName.Name) is { } c) (found, column, next) = (scope, c, 2);
        }

        if (found != null)
        {
            text = Ref(found, column!);
        }
        else if (wb.Decl.Values.Any(v => v.Name == head))
        {
            text = valueName(head);
        }
        else if (wb.FindTable(head) is { } table)
        {
            if (p.Segs is [_, IndexSeg index, NameSeg cell, ..])
            {
                if (index.Keys.Count != table.Keys.Count || table.Keys.Count == 0) throw No($"'{head}[…]' does not name one row of '{head}'");
                var keys = index.Keys.Select(k => Expr(k, s)).ToList();
                var match = keys.Count == 1
                    ? $"MATCH({keys[0]},{Whole(table, table.Keys[0].Name)},0)"
                    // Several key columns: the row where all of them match, without an array formula.
                    : $"MATCH(1,INDEX({string.Join("*", keys.Select((k, i) => $"({Whole(table, table.Keys[i].Name)}={k})"))},0),0)";
                column = table.Find(cell.Name) ?? throw No($"'{head}' has no column '{cell.Name}'");
                text = $"INDEX({Whole(table, cell.Name)},{match})";
                next = 3;
            }
            else if (p.Segs is [_, NameSeg name, ..])
            {
                // A column written with its table: inside an aggregate over that table it is the column itself.
                Scope? at = null;
                for (var scope = s; scope != null && at == null; scope = scope.Outer) if (scope.Table == table) at = scope;
                column = table.Find(name.Name);
                if (at == null || column == null) throw No($"'{head}.{name.Name}' is a whole column outside an aggregate");
                text = Ref(at, column);
                next = 2;
            }
            else throw No($"'{head}' is a table");
        }
        else throw No($"the name '{head}' is not known");

        // 役割.単価: from a cell that names a row of another table to a column of that row.
        bool monthText = false;
        for (; next < p.Segs.Count; next++)
        {
            // 所要.minutes: a length of time as a number. In Excel it is days, so its hours are 24 times it.
            if (p.Segs[next] is NameSeg span && column?.Type.Kind != TypeKind.Ref && span.Name is "days" or "hours" or "minutes" or "seconds" or "milliseconds")
            {
                text = span.Name switch { "days" => text, "hours" => $"({text}*24)", "minutes" => $"({text}*1440)", "seconds" => $"({text}*86400)", _ => $"({text}*86400000)" };
                column = null;
                continue;
            }
            // 日付.yearMonth: a part of a date. (A month is written as the text 2027-01, as everywhere in the workbook.)
            if (p.Segs[next] is NameSeg part && column?.Type.Kind != TypeKind.Ref && Workbook.DateParts.Contains(part.Name))
            {
                // (The year of a month is read from its text; of a date, from the date.)
                text = monthText || column?.Type.Kind == TypeKind.Month
                    ? part.Name switch { "year" => $"VALUE(LEFT({text},4))", "month" => $"VALUE(RIGHT({text},2))", _ => throw No($"a month has .year and .month, not .{part.Name}") }
                    : part.Name switch
                    {
                        "yearMonth" => $"TEXT({text},\"yyyy-mm\")", "year" => $"YEAR({text})", "month" => $"MONTH({text})", "day" => $"DAY({text})",
                        "week" => $"(INT({text})-WEEKDAY({text},3))",
                        "date" => $"INT({text})", "hour" => $"HOUR({text})", "minute" => $"MINUTE({text})", _ => $"SECOND({text})",
                    };
                // What a part is, for a part of it: 日付.yearMonth.year.
                monthText = part.Name == "yearMonth";
                column = null;
                continue;
            }
            if (p.Segs[next] is not NameSeg seg || column?.Type is not { Kind: TypeKind.Ref, Table: { Keys.Count: 1 } target })
                throw No("a column can be followed by `.name` only when its type is a table with one key column");
            var to = target.Find(seg.Name) ?? throw No($"'{target.Name}' has no column '{seg.Name}'");
            text = $"INDEX({Whole(target, to.Name)},MATCH({text},{Whole(target, target.Keys[0].Name)},0))";
            column = to;
        }
        return text;
    }

    // The table an aggregate names with one of its columns: 取引 in sum(取引.金額 by 月).
    TableData? Qualified(Expr? e, Scope s)
    {
        switch (e)
        {
            case PathExpr { Segs: [NameSeg head, NameSeg, ..] } when wb.FindTable(head.Name) is { } t && !InScope(head.Name, s): return t;
            case UnaryExpr u: return Qualified(u.Operand, s);
            case MemberExpr m: return Qualified(m.Of, s);
            case BinaryExpr b: return Qualified(b.Left, s) ?? Qualified(b.Right, s);
            case CallExpr c: return c.Args.Select(a => Qualified(a, s)).FirstOrDefault(t => t != null) ?? Qualified(c.Arg, s) ?? Qualified(c.Where, s);
            default: return null;
        }
    }

    static bool InScope(string name, Scope? s)
    {
        for (; s != null; s = s.Outer) if (s.Table?.Find(name) != null) return true;
        return false;
    }

    string Aggregate(CallExpr c, Scope s)
    {
        if (c.Name is "cumsum" or "prev" or "next") throw No($"'{c.Name}' follows the order of the rows, which a plain Excel formula does not");

        // The rows it runs over, as conditions on the columns of the table that holds them.
        var conditions = new List<string>();
        // (`count(TABLE where …)`: the rows of that table.)
        var counted = c is { Name: "count", Arg: PathExpr { Segs: [NameSeg whole] } } && wb.FindTable(whole.Name) is { } named && !InScope(whole.Name, s) ? named : null;
        if (counted != null) c = c with { Arg = null };
        var source = counted ?? Qualified(c.Arg, s) ?? Qualified(c.Where, s);
        if (source == null && s.Table is { Decl.IsPivot: true, Source: { } behind } pivot)
        {
            if (s.Array) throw No("an aggregate over the rows behind a pivot's row, asked for all rows at once");
            // In a pivot: the rows whose keys are this row's, and in a cell those of its spread value.
            source = behind;
            foreach (var key in pivot.Decl.PivotRows)
                conditions.Add($"({Whole(source, key)}={Ref(s, pivot.Find(key)!)})");
            if (s.Cell != null) conditions.Add($"({Whole(source, pivot.Decl.PivotCols!)}={Literal(pivot.Groups!.Across!.Value.Values[s.Cell.CellIndex])})");
        }
        // (Within an aggregate of a pivot's row, one without a table's name is of the rows behind that row, as the first is
        // (DESIGN.md §11.124): `count(where 金額 > avg(金額))`. Over the whole column it would be of every row.)
        if (source == null && s is { Array: true, Table: { } on, Outer.Table: { Decl.IsPivot: true, Source: { } behindRow } } && ReferenceEquals(on, behindRow))
            throw No("an aggregate of the rows behind a pivot's row, within another");
        source ??= s.Table ?? throw No($"'{c.Name}' has no table here");

        var inner = new Scope(source, true, s);
        foreach (var name in c.By)
        {
            if (source.Find(name) == null) throw No($"'{source.Name}' has no column '{name}' to match by");
            if (s.Array && s.Table?.Find(name) != null) throw No("`by` asked for all rows at once");
            conditions.Add($"({Whole(source, name)}={Path(new PathExpr([new NameSeg(name)], 0, 0), s)})");
        }
        if (c.Where != null) conditions.Add($"({Expr(c.Where, inner)})");

        string? range = null;
        if (c.Arg != null)
        {
            var column = c.Arg switch
            {
                PathExpr { Segs: [NameSeg only] } => source.Find(only.Name),
                PathExpr { Segs: [NameSeg of, NameSeg name] } when of.Name == source.Name => source.Find(name.Name),
                _ => null,
            };
            if (column == null) throw No($"'{c.Name}' of a formula: give the formula a column of its own, then aggregate that column");
            range = Whole(source, column.Name);
        }
        else if (c.Name != "count") throw No($"'{c.Name}' needs a column");

        var table = tableName(source);
        if (conditions.Count == 0)
        {
            return c.Name switch
            {
                "sum" => $"SUM({range})",
                "count" => range == null ? $"ROWS({table}[])" : $"COUNTA({range})",
                "avg" => $"IFERROR(AVERAGE({range}),\"\")",
                "min" => $"MIN({range})",
                "max" => $"MAX({range})",
                "median" => $"MEDIAN({range})",
                "product" => $"IF(COUNT({range})=0,\"\",PRODUCT({range}))",
                "countn" => $"COUNT({range})",
                // (Each value counted once: one over how many times it is there, added up. As every Excel has it.)
                "countDistinct" => $"SUMPRODUCT(({range}<>\"\")/COUNTIF({range},{range}&\"\"))",
                "stdev" => $"IFERROR(STDEV({range}),\"\")",
                "stdevp" => $"IFERROR(STDEVP({range}),\"\")",
                "var" => $"IFERROR(VAR({range}),\"\")",
                "varp" => $"IFERROR(VARP({range}),\"\")",
                _ => throw No($"'{c.Name}' has no formula here"),
            };
        }

        var when = string.Join("*", conditions);
        return c.Name switch
        {
            "sum" => $"SUMPRODUCT({when}*{range})",
            "count" => range == null ? $"SUMPRODUCT({when}*1)" : $"SUMPRODUCT({when}*({range}<>\"\"))",
            "avg" => $"IFERROR(SUMPRODUCT({when}*{range})/SUMPRODUCT({when}*({range}<>\"\")),\"\")",
            // The smallest, largest and middle of the rows that match have no function that takes a
            // condition: IF picks the matching cells (and leaves out empty ones, which it would read
            // as zero), and the cell is entered as an array formula. (AGGREGATE would do without
            // one, and does when typed into Excel, but read from a file Excel takes its array as a
            // range and gives an error.)
            "min" => Entered($"IF(SUMPRODUCT({when}*({range}<>\"\"))=0,\"\",MIN(IF({when}*({range}<>\"\"),{range})))"),
            "max" => Entered($"IF(SUMPRODUCT({when}*({range}<>\"\"))=0,\"\",MAX(IF({when}*({range}<>\"\"),{range})))"),
            "median" => Entered($"IF(SUMPRODUCT({when}*({range}<>\"\"))=0,\"\",MEDIAN(IF({when}*({range}<>\"\"),{range})))"),
            "countn" => $"SUMPRODUCT({when}*ISNUMBER({range}))",
            // (The first place of each value among the rows that match, counted once each.)
            "countDistinct" => Entered($"SUM(--(FREQUENCY(IF({when}*({range}<>\"\"),MATCH({range}&\"\",{range}&\"\",0)),ROW({range})-MIN(ROW({range}))+1)>0))"),
            // The others, of the cells that match: picked by IF, as for the smallest and the largest. (IFERROR: a deviation of one number is none.)
            // The functions are named as they always were (STDEV, not STDEV.S): the newer names need a mark in the file that says so.
            "product" or "stdev" or "stdevp" or "var" or "varp" => Entered(
                $"IF(SUMPRODUCT({when}*({range}<>\"\"))=0,\"\",IFERROR({(c.Name switch { "product" => "PRODUCT", "stdev" => "STDEV", "stdevp" => "STDEVP", "var" => "VAR", _ => "VARP" })}(IF({when}*({range}<>\"\"),{range})),\"\"))"),
            _ => throw No($"'{c.Name}' has no formula here"),
        };
    }
}
