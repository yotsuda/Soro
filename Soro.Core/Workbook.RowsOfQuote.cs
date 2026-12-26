using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    // ---- the rows a number of a page is of (DESIGN.md §11.475) ----

    // A page says `{{ count(lost) }}`, and shows 45. Which 45 rows is what one who reads the page asks next: the number
    // is trusted for the rows that can be seen behind it. Told of a quote whose formula has one aggregate over the rows
    // of a table, where no row asks: the rows that aggregate went over (those its `where` keeps), or the one row a
    // `first`, `last`, `largest`, `smallest` picked. Through a value's name (`{{ lost }}` of `value lost = count(…)`),
    // a mark's (`{{ 印.時刻 }}`), and a claim's other side (`{{ check count(T where …) = 0 }}`).
    //
    // Not told: a formula of two aggregates (`count(a) / count(b)`: which rows?), one that groups (`by`), a window, and
    // a question of rows (`{{ T where … }}`), which lists them already.

    /// <summary>The most rows of a quote that are told (how many there are is told whole).</summary>
    public const int MostRowsOfQuote = 200;

    /// <summary>Whether <see cref="RowsOfQuote"/> has rows to tell of a quote, by how it is written (nothing is calculated).</summary>
    public bool TellsRows(string question) => RowsSaidBy(question) != null;

    /// <summary>
    /// The rows the number a quote of a page came to is of: as rows of the table they are shown in (of a subset, the
    /// table it is a subset of), in that table's order, and the aggregate as it is written. Of a `max` or a `min`,
    /// the rows that hold it first (<c>Held</c>: how many those are; 0 of anything else). Null: a quote that is of
    /// no such rows (see above), or one that could not be worked out.
    /// </summary>
    public (TableData Table, int[] Rows, string Said, int Held)? RowsOfQuote(string question)
    {
        if (RowsSaidBy(question) is not var (f, c)) return null;
        var ctx = new Ctx(null, 0, null, f, null);
        TableData? source = null;
        IReadOnlyList<int>? rows = null;
        if (c.Name is "first" or "last" or "largest" or "smallest" or "only")
        {
            var picked = Eval(c, ctx);
            if (picked is ErrorValue) return null;
            if (picked is RowValue row) (source, rows) = (Of(row), [row.Row]);
        }
        if (source == null || rows == null)
        {
            var call = c;
            if (CountedTable(c, ctx) is { } named) (source, call) = (named, c with { Arg = null });
            else source = RowsTableOf(c, ctx);
            if (source is not { Built: true }) return null;
            Note(source.Rows);
            rows = Solid(source) ?? new AllRows(source.RowCount);
            if (KeptWhere(call, ctx, source, ref rows, listed: true) != null) return null;
        }
        // (The most or the least of them: the rows that hold it come first, and how many they are is told. The number is
        // of those rows, and among 200 of the rows looked at they were not to be found.)
        int held = 0;
        if (c.Name is "max" or "min" && c.Arg != null && rows.Count > 1 && Eval(c, ctx) is var came && came is not (ErrorValue or EmptyValue))
        {
            var holding = new List<int>();
            var others = new List<int>();
            foreach (int r in rows) (Equal(Eval(c.Arg, ctx.Inner(source, r)), came) == true ? holding : others).Add(r);
            if (holding.Count > 0 && others.Count > 0) (held, rows) = (holding.Count, [.. holding, .. others]);
        }
        // (As rows of a table that has a tab, where a row can be gone to: a subset has none, nor has the table without
        // a name a `where` makes for a pivot.)
        var list = rows.ToArray();
        Tabbed(ref source, list);
        return (source, list, Regex.Replace(f.Slice(c), @"\s+", " ").Trim(), held);
    }

    // A line of a page counts some rows and ends in a colon, "NU1801 は {{ count(feed where first has "NU1801") }} 行。
    // 日ごと:", and the pivot quoted under it is of those rows and of others of the same table: `pivot feedByDay from
    // feed`, 743 rows where the sentence says 722. The table reads as the count told by day, and its numbers add up to
    // another: nothing was wrong in either, and nothing was said. (The other way about, a table of some of the rows a
    // sentence counts, "of {{ count(all) }} rows, the errors by day:", is what such a sentence means.) Null: no count
    // of rows above, no pivot under it, or the pivot is of the rows counted, of fewer, or of rows of another table.
    // Soro-Lab r130, DESIGN.md §11.487.
    string? CountedOfFewer(string lead, string name)
    {
        if (FindTable(name) is not { Built: true, Decl.IsPivot: true, Source: { } source, Groups: { } groups } pivot) return null;
        if (Regex.IsMatch(lead, @"^check\s") || RowsOfQuote(lead) is not var (table, rows, said, _) || !said.StartsWith("count(", StringComparison.Ordinal)) return null;
        long behind = 0;
        for (int g = 0; g < pivot.RowCount; g++) behind += groups.Rows(g).Count;
        // (Of a table of rows past counting one by one here, nothing is said.)
        if (behind <= rows.Length || rows.Length == 0 || behind > 500_000) return null;
        var counted = new HashSet<(TableData, int)>(rows.Select(r => Stands(table, r)));
        if (counted.Count != rows.Length) return null;
        int among = 0;
        TableData? under = null;
        for (int g = 0; g < pivot.RowCount; g++)
            foreach (int r in groups.Rows(g))
            {
                var row = Stands(source, r);
                under ??= row.Table;
                if (counted.Contains(row)) among++;
            }
        if (among != rows.Length) return null;
        return $"the line above counts {rows.Length:#,0} rows, {{{{ {lead} }}}}, and the table under it, '{name}', is of {behind:#,0} rows of '{pivot.Decl.SourceTable ?? under!.Name}': those counted and {behind - rows.Length:#,0} more. "
            + $"Where the table is to tell the rows counted apart, a pivot of those rows: the condition of the count under it (`where …`), or `pivot … from` a subset that is them; where it is of more on purpose, the sentence says so with a count of them, {{{{ count({name}) }}}} groups of {{{{ sum({name}.COLUMN) }}}} rows";
    }

    /// <summary>
    /// The file and the line (from 1) a place says, `db.csv:3`, `internal/Robot.log:120`, as a row's `at` and a page
    /// write it: one of the files the book reads, by as much of its path as tells it, where the file is a text whose
    /// lines can be gone to (not a sheet of a workbook, nor a file within an archive). Null: no place, no such file,
    /// or more than one. (A place of a page pressed in the preview opens the file there. DESIGN.md §11.475.)
    /// </summary>
    public (string File, int Line)? FileAt(string place)
    {
        if (Regex.Match(place.Trim(), @"^(.+):(\d+)$") is not { Success: true } said || !int.TryParse(said.Groups[2].Value, out int line) || line < 1) return null;
        var files = DataFiles.Where(f => Names(said.Groups[1].Value, f)).Take(2).ToList();
        return files is [var file] && Sheets.Laid(file) == null && File.Exists(file) ? (file, line) : null;
    }

    // What a place looks like, before the files are asked: a name with an extension and a line, no blank at its head.
    // (A time, `14:02`, and a sentence that ends in `: 3` are none. The preview knows a place by the same shape: PLACE
    // in grid.js.)
    [GeneratedRegex(@"^[^\s:""`][^""`]*\.[A-Za-z0-9]+:\d+$")]
    private static partial Regex PlaceShown();

    // The table whose rows an aggregate at the margin goes over: named by itself (`count(T where …)`, `first(T where …)`)
    // or with the column it works on (`sum(T.金額 where …)`).
    TableData? RowsTableOf(CallExpr c, Ctx ctx) =>
        CountedTable(c, ctx) ?? QualifiedTable(c, ctx)
        ?? (c.Arg is PathExpr { Segs: [NameSeg { Name: var whole }] } && _tables.TryGetValue(whole, out var t) ? t : null);

    // The aggregate whose rows a quote is of, with the formula it stands in; null of a quote that is of no such rows.
    (Formula Formula, CallExpr Call)? RowsSaidBy(string question)
    {
        string text = Regex.Replace(Regex.Replace(question.Trim(), @"^check\s+", ""), "\\s+show(\\s+(\"[^\"]*\"|`(?:[^`]|``)*`))?\\s*$", "");
        Formula f;
        try { f = ExprParser.Parse(text); }
        catch (SyntaxException) { return null; }
        return Said(f, 0);

        (Formula, CallExpr)? Said(Formula f, int depth)
        {
            var e = f.Root;
            // (A claim, `count(T where …) = 0`, `count(T) >= 最低`: the side that counts.)
            if (e is BinaryExpr { Op: "=" or "!=" or "<" or "<=" or ">" or ">=" } claim)
            {
                bool left = Outermost(claim.Left).Any(), right = Outermost(claim.Right).Any();
                if (left != right) e = left ? claim.Left : claim.Right;
            }
            // (A value by its name, and a column of the row a mark names: what the value is worked out of.)
            if (e is PathExpr { Segs: [NameSeg { Name: var name }, ..] and ([_] or [_, NameSeg]) } && !_tables.ContainsKey(name)
                && Decl.Values.FirstOrDefault(v => v.Name == name) is { } value)
                return depth < 8 ? Said(value.Formula, depth + 1) : null;
            if (Outermost(e).Take(2).ToList() is not [{ IsWindow: false, By.Count: 0 } c] || SaysThis(c)) return null;
            var ctx = new Ctx(null, 0, null, f, null);
            return RowsTableOf(c, ctx) is { Built: true } ? (f, c) : null;
        }

        // The aggregates of an expression that stand within no other.
        static IEnumerable<CallExpr> Outermost(Expr? e) => e switch
        {
            CallExpr { IsAggregate: true } c => [c],
            CallExpr c => c.Args.SelectMany(Outermost),
            UnaryExpr u => Outermost(u.Operand),
            BinaryExpr b => Outermost(b.Left).Concat(Outermost(b.Right)),
            MemberExpr m => Outermost(m.Of),
            _ => [],
        };
    }
}
