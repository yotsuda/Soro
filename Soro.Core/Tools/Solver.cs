using System.Globalization;
using Soro.Syntax;

namespace Soro;

/// <summary>How a condition of a `solve` stands with the values the book has: what its left side is less its right, and whether it holds.</summary>
public sealed record SolveConditionState(SolveCondition Condition, double? Difference, bool Holds, string Says);

/// <summary>A `solve` as the book stands: what its objective comes to, and its conditions.</summary>
public sealed record SolveState(SolveDecl Decl, string? Objective, List<SolveConditionState> Conditions, string? Wrong)
{
    public bool Holds => Wrong == null && Conditions.All(c => c.Holds);
}

/// <summary>A value that was varied: what the book said, and what it says now. <paramref name="Written"/>: the one line
/// it is written on now, in the place of its line and the <paramref name="More"/> lines its statement went on over.</summary>
public sealed record SolvedValue(string Name, int Line, string Was, string Now, int More, string Written);

/// <summary>
/// What solving came to. <paramref name="Status"/>: `optimal` (nothing better there is), `found` (the conditions are
/// met; none was to be made large or small), `as it was` (the book's values are the answer already), `infeasible`
/// (no values meet the conditions), `unbounded` (it can be made as large as wished), `not linear` (Soro cannot
/// solve this one), `stopped` (whole numbers were looked for, and none found before the search was given up),
/// `wrong` (the block cannot be solved as written).
/// </summary>
public sealed record SolveResult(string Name, string Status, string Message, List<SolvedValue> Values, string? Text, SolveState? Before, SolveState? After)
{
    public bool Solved => Status is "optimal" or "found" or "as it was";
}

/// <summary>
/// Solves a `solve` block of a book: finds numbers for the values it varies. It does not guess: what it answers it says
/// the standing of (see <see cref="SolveResult"/>). It solves what is linear in the values varied (any number of them:
/// the best there is, by the simplex method), and one value that makes an equation hold when it is not (by halving).
/// The book is calculated as it is for every trial, with other numbers in the lines of the values: nothing of how a
/// book calculates is done again here.
/// </summary>
public static class Solver
{
    const double Tolerance = 1e-7;

    /// <summary>
    /// A condition holds when it does to within a ten-millionth of the numbers it is made of (seven digits that tell).
    /// The numbers it is made of, not the two it compares: `利益 = 0円` compares two numbers near nothing, and 利益 is what
    /// is left of two large ones (see <see cref="Magnitude"/>). A number found is seldom one that can be written out
    /// (2,900,000 / 35), so what is written leaves a little over; that little is not the condition failing.
    /// </summary>
    static bool Holds(string op, double difference, double scale) =>
        op == "<=" ? difference <= Tolerance * scale : op == ">=" ? difference >= -Tolerance * scale : Math.Abs(difference) <= Tolerance * scale;

    /// <summary>
    /// Whether two numbers of a book compare so (`=`, `!=`, `&lt;`, `&lt;=`, `&gt;`, `&gt;=`), as near as a condition of a solve holds:
    /// to a ten-millionth of how large they are, so that a root or a quotient worked out by hand to its digits is the
    /// number. `&lt;` and `&gt;` are what `&gt;=` and `&lt;=` are not. Null: they are not two numbers of one unit.
    /// </summary>
    internal static bool? Compares(Workbook wb, string left, string op, string right)
    {
        if (wb.Evaluate(left) is not NumberValue || wb.Evaluate(right) is not NumberValue || wb.Evaluate($"({left}) - ({right})") is not NumberValue apart) return null;
        double scale = Math.Max(Magnitude(wb, left, 0), Magnitude(wb, right, 0));
        if (scale == 0) scale = 1;
        double difference = (double)apart.N;
        return op switch
        {
            "!=" => !Holds("=", difference, scale),
            "<" => !Holds(">=", difference, scale),
            ">" => !Holds("<=", difference, scale),
            _ => Holds(op, difference, scale),
        };
    }

    /// <summary>The solves of a book, as it stands.</summary>
    public static List<SolveState> States(Workbook wb) => [.. wb.Decl.Solves.Select(d => State(wb, d))];

    public static SolveState State(Workbook wb, SolveDecl d)
    {
        string? wrong = d.Vary.Count == 0 ? "it varies nothing: write `vary VALUE, …`"
            : d.Conditions.Count == 0 && d.Sense == null ? "it asks for nothing: write `maximize FORMULA`, `minimize FORMULA`, or conditions under `subject to`" : null;
        foreach (var name in d.Vary)
            if (wrong == null && Varied(wb, name, out _, out _) is { } why) wrong = why;
        string? objective = null;
        if (d.Objective != null)
        {
            var value = wb.Evaluate(d.Objective);
            if (value is NumberValue) objective = wb.Format(value);
            else wrong ??= $"`{d.Sense} {d.Objective}` is not a number: {Said(wb, value)}";
        }
        var (conditions, unread) = Conditions(wb, d.Conditions);
        return new SolveState(d, objective, conditions, wrong ?? unread);
    }

    /// <summary>How conditions stand with the values a book has (a solve's, a test's): each with both its sides. And the first that does not compare two numbers, when one does not.</summary>
    public static (List<SolveConditionState> States, string? Wrong) Conditions(Workbook wb, IEnumerable<SolveCondition> all)
    {
        string? wrong = null;
        var conditions = new List<SolveConditionState>();
        foreach (var c in all)
        {
            var (left, right, apart) = (wb.Evaluate(c.Left), wb.Evaluate(c.Right), wb.Evaluate($"({c.Left}) - ({c.Right})"));
            if (apart is NumberValue n && left is NumberValue l && right is NumberValue r)
            {
                // (Of small numbers too: a variance of 0.0000877 held "to a ten-millionth of 1", and its root was written
                // with four digits. Where both sides are made of nothing, of 1. DESIGN.md §11.184.)
                double scale = Math.Max(Magnitude(wb, c.Left, 0), Magnitude(wb, c.Right, 0));
                if (scale == 0) scale = 1;
                conditions.Add(new SolveConditionState(c, (double)n.N, Holds(c.Op, (double)n.N, scale), $"{wb.Format(left)} {c.Op} {wb.Format(right)}"));
            }
            else
            {
                // (Two numbers that cannot be taken from one another are of two units: said with both, not with the
                // formula made here to compare them.)
                string why = left is NumberValue && right is NumberValue ? $"its two sides are not of one unit: {wb.Format(left)} and {wb.Format(right)}"
                    : Said(wb, left is ErrorValue || left is not NumberValue ? left : right is ErrorValue || right is not NumberValue ? right : apart);
                conditions.Add(new SolveConditionState(c, null, false, why));
                wrong ??= $"the condition `{c.Text}` does not compare two numbers: {why}";
            }
        }
        return (conditions, wrong);
    }

    static string Said(Workbook wb, Value v) => v is ErrorValue e ? e.Message : $"it is {wb.Format(v)}";

    // How large the numbers are that a formula is made of: of a sum or a difference, the larger of its two sides; of a
    // value of the book, those its own formula is made of (so that what is left of two large numbers is measured by them).
    static double Magnitude(Workbook wb, string text, int depth)
    {
        Formula formula;
        try { formula = ExprParser.Parse(text); } catch (SyntaxException) { return 0; }
        return Of(formula.Root);

        double Of(Expr e)
        {
            if (e is BinaryExpr { Op: "+" or "-" } sum) return Math.Max(Of(sum.Left), Of(sum.Right));
            if (e is UnaryExpr { Op: "-" } minus) return Of(minus.Operand);
            if (depth < 8 && e is PathExpr { Segs: [NameSeg named] } && wb.Decl.Values.FirstOrDefault(v => v.Name == named.Name) is { } value && value.Formula.Root is not NumberLit)
                return Magnitude(wb, value.Formula.Text, depth + 1);
            return wb.Evaluate(formula.Slice(e)) is NumberValue n ? Math.Abs((double)n.N) : 0;
        }
    }

    // A value that can be varied is a number written in the book: `value 単価 = 1200円`. Its number, and what stands after it.
    static string? Varied(Workbook wb, string name, out double number, out NumberLit? written)
    {
        (number, written) = (0, null);
        var value = wb.Decl.Values.FirstOrDefault(v => v.Name == name);
        if (value == null) return $"'{name}' is not a value of the book: `vary` names values (value {name} = 10)";
        var root = value.Formula.Root;
        bool minus = root is UnaryExpr { Op: "-" };
        if ((minus ? ((UnaryExpr)root).Operand : root) is not NumberLit lit) return $"'{name}' is calculated (`{value.Formula.Text}`): a value that is varied is a number written in the book (value {name} = 10)";
        (number, written) = ((double)(minus ? -lit.Value : lit.Value), lit);
        return null;
    }

    // A number as the book writes it: so many digits that tell, no more (0.1 + 0.2 is written 0.3), with the unit it had.
    static string Written(double number, NumberLit like, int digits)
    {
        if (like.Percent) number *= 100;
        decimal rounded = number == 0 ? 0 : Math.Round(Workbook.OfDouble(number), Math.Clamp(digits - 1 - (int)Math.Floor(Math.Log10(Math.Abs(number))), 0, 14));
        string text = rounded.ToString("0.############", CultureInfo.InvariantCulture);
        return text + (like.Percent ? "%" : like.Unit.IsNone ? "" : like.Unit.ToString());
    }

    /// <summary>The text of the book with other numbers in the lines of its values.</summary>
    static string With(string[] lines, IReadOnlyList<(ValueDecl Decl, int Line, int More, NumberLit Like, bool Whole)> varied, double[] x, int digits = 15)
    {
        var changed = new string?[lines.Length];
        lines.CopyTo(changed, 0);
        for (int i = 0; i < varied.Count; i++)
        {
            // (Of a value written over several lines, `value x = (` and `100円) : 円` under it, the statement whole is
            // the one line: the lines it went on over are no lines of the book any more, or the old number stood on
            // under the new one. DESIGN.md §11.509.)
            changed[varied[i].Line - 1] = LineWith(lines, varied[i], x[i], digits);
            for (int k = 1; k <= varied[i].More; k++) changed[varied[i].Line - 1 + k] = null;
        }
        return string.Join("\n", changed.Where(l => l != null));
    }

    // The one line a value is written on with another number: its own, or its statement whole where that went on over more.
    // (The statement as it is read has no notes: those of its lines are put after it, in their order.)
    static string LineWith(string[] lines, (ValueDecl Decl, int Line, int More, NumberLit Like, bool Whole) value, double number, int digits)
    {
        if (value.More == 0) return Line(lines[value.Line - 1], Shown(value, number, digits));
        var notes = lines.Skip(value.Line - 1).Take(value.More + 1)
            .Select(l => Syntax.BookParser.IndexOutsideQuotes(l, "//") is >= 0 and var at ? l[(at + 2)..].Trim() : "").Where(n => n.Length > 0);
        return Line(value.Decl.At.Text + string.Concat(notes.Select((n, i) => (i == 0 ? " // " : " ") + n)), Shown(value, number, digits));
    }

    // (A whole number is written whole, whatever the digits asked for.)
    static string Shown((ValueDecl Decl, int Line, int More, NumberLit Like, bool Whole) value, double number, int digits) =>
        value.Whole ? Written(Math.Round(number), value.Like, 15) : Written(number, value.Like, digits);

    // The line of a value with another number after its `=` (what stands after the formula, a note, stays).
    internal static string Line(string line, string number)
    {
        int eq = line.IndexOf('=');
        int note = line.IndexOf("//", eq + 1, StringComparison.Ordinal);
        // (And its type, `value 人数 = 3人 : 人`: what the number found must still be.)
        string said = line[(eq + 1)..(note < 0 ? line.Length : note)];
        int colon = Syntax.BookParser.TypeColon(said);
        return line[..(eq + 1)] + " " + number + (colon < 0 ? "" : " : " + said[(colon + 1)..].Trim()) + (note < 0 ? "" : " " + line[note..]);
    }

    /// <summary>A solve as the book stands, in words: what it asks for, and how each condition stands.</summary>
    public static string Describe(SolveState s)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"solve {s.Decl.Name}: vary {string.Join(", ", s.Decl.Vary)}{(s.Wrong != null ? "" : s.Holds ? " — the conditions hold with the values written" : " — NOT met by the values written (solve it: soro solve, or the tool soro_solve)")}");
        if (s.Decl.Note is { } note) sb.AppendLine($"  ({note})");
        if (s.Wrong != null) sb.AppendLine($"  ! {s.Wrong}");
        if (s.Decl.Objective != null) sb.AppendLine($"  {s.Decl.Sense} {s.Decl.Objective}{(s.Objective == null ? "" : $" = {s.Objective}")}");
        foreach (var c in s.Conditions) sb.AppendLine($"  {(c.Holds ? "✓" : "✗")} {c.Condition.Text}   ({c.Says})");
        return sb.ToString();
    }

    /// <summary>What solving came to, in words for a reader (a person, or an AI that asked): the standing first, then the values, then the conditions.</summary>
    public static string Report(SolveResult r, bool written)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"solve{(r.Name.Length == 0 ? "" : " " + r.Name)}: {r.Status}: {r.Message}");
        foreach (var v in r.Values) sb.AppendLine(v.Was == v.Now ? $"  {v.Name} = {v.Now}" : $"  {v.Name} = {v.Now}   (was {v.Was})");
        if ((r.After ?? r.Before) is { } state)
        {
            if (state.Decl.Objective != null && state.Objective != null)
                sb.AppendLine($"  {state.Decl.Sense} {state.Decl.Objective} = {state.Objective}{(r.After != null && r.Before?.Objective is { } was && was != state.Objective ? $"   (was {was})" : "")}");
            foreach (var c in state.Conditions) sb.AppendLine($"  {(c.Holds ? "✓" : "✗")} {c.Condition.Text}   ({c.Says})");
        }
        if (r.Solved && r.Text != null) sb.AppendLine(written ? "The book is written with these values." : "Not written (asked to show only): the book is as it was.");
        else if (!r.Solved) sb.AppendLine("Nothing is written: the book is as it was.");
        return sb.ToString().TrimEnd();
    }

    /// <summary>Solves a solve of a book on the disk, and (asked to) writes the values found into it, its line ends as they were.</summary>
    public static (SolveResult Result, string Report) SolveFile(string path, string? name = null, bool write = true, CancellationToken stop = default)
    {
        string text = File.ReadAllText(path);
        string dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if (name == null && new Workbook(text, dir, stop: stop).Decl.Solves is { Count: > 1 } solves) return SolveAll(path, text, dir, solves, write, stop);
        var result = Solve(text, dir, name, stop: stop);
        bool written = false;
        if (result.Solved && result.Text != null && write)
        {
            BookWriter.WriteBook(path, result.Text);
            written = true;
        }
        return (result, Report(result, written));
    }

    /// <summary>
    /// Every solve of a book, asked without a name: each in the order the book has them, on the book as the one before
    /// left it (soro_solve without a name answered "say which" of a book of two; one who asks for none means them all.
    /// Soro-Lab F0038). Two that vary one value are not solved together: the second would undo the first. A solve
    /// whose conditions a later one has undone is said. The result is the first that was not solved, or the last.
    /// </summary>
    static (SolveResult Result, string Report) SolveAll(string path, string text, string dir, List<SolveDecl> solves, bool write, CancellationToken stop)
    {
        if (solves.SelectMany(s => s.Vary.Distinct().Select(v => (Value: v, Solve: s.Name))).GroupBy(p => p.Value).FirstOrDefault(g => g.Count() > 1) is { } shared)
        {
            var refused = new SolveResult("", "wrong", $"the book has {solves.Count} solves, and {string.Join(" and ", shared.Select(p => p.Solve))} both vary {shared.Key}: solved one after the other, the second would undo the first. Say which ({string.Join(", ", solves.Select(s => s.Name))})", [], null, null, null);
            return (refused, Report(refused, false));
        }
        var results = new List<SolveResult>();
        string now = text;
        foreach (var s in solves)
        {
            var r = Solve(now, dir, s.Name, stop: stop);
            results.Add(r);
            if (r.Solved && r.Text != null) now = r.Text;
        }
        bool changed = now != text, written = false;
        if (changed && write)
        {
            BookWriter.WriteBook(path, now);
            written = true;
        }
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"The book has {solves.Count} solves: each is solved in turn, on the book as the one before left it.");
        foreach (var r in results)
        {
            sb.AppendLine();
            // (Each without the line on the book being written: said once, at the end, of them all.)
            sb.AppendLine(string.Join('\n', Report(r, written).Split('\n').Where(l => !l.StartsWith("The book is written", StringComparison.Ordinal) && !l.StartsWith("Not written", StringComparison.Ordinal) && !l.StartsWith("Nothing is written", StringComparison.Ordinal))).TrimEnd());
        }
        // How each stands on the book as it is at the end: one solved first that a later one has undone is said.
        if (changed)
        {
            // (Not given up: the book may be written already, and what it came to is to be said.)
            var end = new Workbook(now, dir);
            foreach (var r in results.Where(r => r.Solved))
                if (end.Decl.Solves.FirstOrDefault(d => d.Name == r.Name) is { } d && State(end, d) is { Holds: false } after)
                {
                    sb.AppendLine();
                    sb.Append($"! solve {r.Name} does not hold any more, with the values the solves after it found:\n{Describe(after).TrimEnd()}\n");
                }
        }
        sb.AppendLine();
        sb.AppendLine(!changed ? "Nothing is written: the book is as it was." : written ? "The book is written with these values." : "Not written (asked to show only): the book is as it was.");
        var first = results.FirstOrDefault(r => !r.Solved) ?? results[^1];
        return (first with { Text = changed ? now : null }, sb.ToString().TrimEnd());
    }

    /// <summary>
    /// <paramref name="stop"/>: solving is given up when it is asked to (OperationCanceledException), within a moment:
    /// every trial is a calculation of the book, and a book that takes long to calculate takes long to solve (a value
    /// found by halving is some hundred trials). Nothing is written then.
    /// </summary>
    public static SolveResult Solve(string text, string baseDir, string? name = null, BookSources? sources = null, CancellationToken stop = default)
    {
        sources ??= new BookSources();
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var wb = new Workbook(text, baseDir, sources, stop);
        var solves = wb.Decl.Solves;
        var d = name == null ? (solves.Count == 1 ? solves[0] : null) : solves.FirstOrDefault(s => s.Name == name);
        if (d == null)
            return new SolveResult(name ?? "", "wrong", solves.Count == 0 ? "the book has no `solve` block" : name == null ? $"the book has {solves.Count} solves: say which ({string.Join(", ", solves.Select(s => s.Name))})" : $"the book has no solve '{name}' (solves: {string.Join(", ", solves.Select(s => s.Name))})", [], null, null, null);
        SolveResult Stop(string status, string message, SolveState? before = null) => new(d.Name, status, message, [], null, before, null);
        if (wb.Diagnostics.FirstOrDefault(f => f.Severity == Severity.Error && f.Code.StartsWith("SR1", StringComparison.Ordinal)) is { } unread)
            return Stop("wrong", $"the book cannot be read (line {unread.Line}: {unread.Message})");
        var before = State(wb, d);
        if (before.Wrong != null) return Stop("wrong", before.Wrong, before);

        // (What it finds is written into the lines of the values it varies: of this book, not of one it uses, which every
        // book that uses it reads. DESIGN.md §11.232.)
        foreach (var vary in d.Vary)
            if (wb.Decl.Values.FirstOrDefault(v => v.Name == vary) is { } shared && GridEditor.Elsewhere(wb, shared.At, $"'{vary}'") is { } elsewhere)
                return Stop("wrong", $"{elsewhere} A solve varies the values of its own book.", before);
        var varied = new List<(ValueDecl Decl, int Line, int More, NumberLit Like, bool Whole)>();
        var x0 = new double[d.Vary.Count];
        for (int i = 0; i < d.Vary.Count; i++)
        {
            Varied(wb, d.Vary[i], out x0[i], out var like);
            var value = wb.Decl.Values.First(v => v.Name == d.Vary[i]);
            varied.Add((value, wb.LineOf(value.At), wb.Tree.MoreLines(value.At), like!, d.Whole.Contains(d.Vary[i])));
        }
        int n = x0.Length, m = d.Conditions.Count;

        // What the objective and the conditions come to with these numbers: [0] the objective (0 when none), then each
        // condition's left side less its right. Null when the book cannot say (a division by nothing on the way).
        double[]? At(double[] x)
        {
            var trial = new Workbook(With(lines, varied, x), baseDir, sources, stop, previous: wb);
            var at = new double[m + 1];
            if (d.Objective != null) { if (trial.Evaluate(d.Objective) is NumberValue o) at[0] = (double)o.N; else return null; }
            for (int j = 0; j < m; j++)
            {
                if (trial.Evaluate($"({d.Conditions[j].Left}) - ({d.Conditions[j].Right})") is NumberValue g) at[j + 1] = (double)g.N;
                else return null;
            }
            return at;
        }
        SolveResult Answer(string status, double[] x, string message)
        {
            // Written with as few digits as will do: the fewest with which the conditions hold in the book and what was
            // made large or small is what it can be (to a millionth). 18.3333 人日, not 18.3333333333333.
            // And the book then shows its conditions with the same numbers as with every digit: a cost held to 450万円
            // that comes to it is not shown as 4,499,999.8 円 for a digit saved in a value.
            static string Seen(SolveState state) => string.Join("|", state.Conditions.Select(c => c.Says));
            var whole = new Workbook(With(lines, varied, x), baseDir, sources, stop, previous: wb);
            double best = d.Objective != null && whole.Evaluate(d.Objective) is NumberValue full ? (double)full.N : 0;
            string seen = Seen(State(whole, d));
            int digits = 15;
            for (int fewer = 4; fewer < 15; fewer++)
            {
                var trial = new Workbook(With(lines, varied, x, fewer), baseDir, sources, stop, previous: wb);
                var state = State(trial, d);
                if (!state.Holds || Seen(state) != seen) continue;
                if (d.Objective != null && !(trial.Evaluate(d.Objective) is NumberValue o && Math.Abs((double)o.N - best) <= 1e-6 * Math.Max(1, Math.Abs(best)))) continue;
                digits = fewer;
                break;
            }
            string solved = With(lines, varied, x, digits);
            var after = State(new Workbook(solved, baseDir, sources, stop, previous: wb), d);
            var values = varied.Select((v, i) => new SolvedValue(v.Decl.Name, v.Line, v.Decl.Formula.Text.Trim(), Shown(v, x[i], digits), v.More, LineWith(lines, v, x[i], digits))).ToList();
            // (What was found is said only when, written into the book, it holds there: the book is the judge.)
            if (!after.Holds) return new SolveResult(d.Name, "wrong", "the numbers found do not meet the conditions when the book is calculated with them: " + string.Join("; ", after.Conditions.Where(c => !c.Holds).Select(c => $"{c.Condition.Text} ({c.Says})")), values, null, before, after);
            bool same = values.All(v => v.Was == v.Now);
            return new SolveResult(d.Name, same ? "as it was" : status, same ? "the values of the book are the answer already" : message, values, same ? null : solved, before, after);
        }

        var g0 = At(x0);
        if (g0 == null) return Stop("wrong", "the book cannot calculate what the solve asks for with the values it has", before);

        // Is it linear in the values? Each is moved by a step and by two (the second must change everything by twice as
        // much), and all are moved together (which must change everything by the sum).
        var step = x0.Select(v => Math.Max(1, Math.Abs(v) * 0.25)).ToArray();
        var slope = new double[m + 1, n];
        bool linear = true;
        for (int i = 0; i < n && linear; i++)
        {
            var one = (double[])x0.Clone(); one[i] += step[i];
            var two = (double[])x0.Clone(); two[i] += 2 * step[i];
            var (g1, g2) = (At(one), At(two));
            if (g1 == null || g2 == null) { linear = false; break; }
            for (int j = 0; j <= m; j++)
            {
                slope[j, i] = (g1[j] - g0[j]) / step[i];
                double scale = Math.Max(1, Math.Max(Math.Abs(g0[j]), Math.Abs(g2[j])));
                if (Math.Abs(g2[j] - g0[j] - 2 * (g1[j] - g0[j])) > 1e-6 * scale) linear = false;
            }
        }
        if (linear && n > 1)
        {
            var all = At([.. x0.Select((v, i) => v + step[i])]);
            if (all == null) linear = false;
            else
                for (int j = 0; j <= m; j++)
                {
                    double expected = g0[j] + Enumerable.Range(0, n).Sum(i => slope[j, i] * step[i]);
                    if (Math.Abs(all[j] - expected) > 1e-6 * Math.Max(1, Math.Max(Math.Abs(all[j]), Math.Abs(g0[j])))) linear = false;
                }
        }

        if (linear)
        {
            // In the moves from where the values stand (x = x0 + move): each condition is slope·move + g0 (<=, >=, =) 0.
            var rows = new List<(double[] A, string Op, double B)>();
            for (int j = 0; j < m; j++) rows.Add(([.. Enumerable.Range(0, n).Select(i => slope[j + 1, i])], d.Conditions[j].Op, -g0[j + 1]));
            double sign = d.Sense == "minimize" ? -1 : 1;
            var gain = d.Objective == null ? new double[n] : [.. Enumerable.Range(0, n).Select(i => sign * slope[0, i])];
            // Whole numbers: the best without that is found first; where a value that must be whole is not, the search
            // parts in two (it is at most the whole number under, or at least the one over) and goes on in each, leaving a
            // part that cannot do better than what is found already. Stopped after many parts, it says so.
            var (status, move) = Simplex.Maximize(gain, rows);
            bool proven = true;
            if (status == "optimal" && varied.Any(v => v.Whole))
            {
                double Gain(double[] at) => Enumerable.Range(0, n).Sum(i => gain[i] * at[i]);
                double[]? found = null;
                var open = new Stack<List<(double[] A, string Op, double B)>>();
                open.Push(rows);
                int parts = 0;
                while (open.Count > 0)
                {
                    if (++parts > 4000) { proven = false; break; }
                    stop.ThrowIfCancellationRequested();
                    var part = open.Pop();
                    var (standing, at) = Simplex.Maximize(gain, part);
                    if (standing != "optimal" || (found != null && Gain(at!) <= Gain(found) + 1e-9 * Math.Max(1, Math.Abs(Gain(found))))) continue;
                    int broken = Enumerable.Range(0, n).FirstOrDefault(i => varied[i].Whole && Math.Abs(x0[i] + at![i] - Math.Round(x0[i] + at[i])) > 1e-7, -1);
                    if (broken < 0) { found = at; if (d.Objective == null) break; continue; }
                    double value = x0[broken] + at![broken];
                    var only = new double[n]; only[broken] = 1;
                    // (The part with the whole number over is looked at first when more is better there, so that a good answer is found early.)
                    var under = new List<(double[] A, string Op, double B)>(part) { (only, "<=", Math.Floor(value) - x0[broken]) };
                    var over = new List<(double[] A, string Op, double B)>(part) { (only, ">=", Math.Ceiling(value) - x0[broken]) };
                    if (gain[broken] >= 0) { open.Push(under); open.Push(over); } else { open.Push(over); open.Push(under); }
                }
                if (found == null) (status, move) = (proven ? "infeasible" : "stopped", null);
                else move = found;
            }
            if (status == "stopped") return Stop("stopped", "no whole numbers that meet the conditions were found before the search was stopped: loosen a condition, or let a value be a number that is not whole", before);
            if (status == "infeasible") return Stop("infeasible", "no values meet all the conditions: " + string.Join(", ", d.Conditions.Select(c => c.Text)), before);
            if (status == "unbounded") return Stop("unbounded", $"`{d.Objective}` can be made as {(d.Sense == "minimize" ? "small" : "large")} as wished: a condition that holds it is missing. A value may be anything, less than nothing too, unless a condition says otherwise (how large and how small may {string.Join(", ", d.Vary)} be?)", before);
            var x = x0.Select((v, i) => v + move![i]).ToArray();
            bool one = d.Objective == null && n > d.Conditions.Count(c => c.Op == "=");
            // Linear about where the values stood is not linear all the way to the answer: an `if` that turns between
            // the two (`if(x > 3, 0 - x, x)`, asked from x = 1) was straight in the steps tried, and the answer, x = 10,
            // was called the best there is with -10, worse than the book's own value. What the book comes to at the
            // answer is held against what the straight line said it would: where they differ, it is not linear.
            // DESIGN.md §11.293.
            var there = At(x);
            bool straight = there != null && Enumerable.Range(0, m + 1).All(j =>
            {
                double expected = g0[j] + Enumerable.Range(0, n).Sum(i => slope[j, i] * move![i]);
                return Math.Abs(there[j] - expected) <= 1e-6 * Math.Max(1, Math.Max(Math.Abs(there[j]), Math.Abs(expected)));
            });
            if (straight) return Answer(d.Objective == null || !proven ? "found" : "optimal", x,
                d.Objective == null ? "the conditions are met" + (one ? " (by these values among others: nothing was to be made large or small)" : "")
                    : !proven ? $"`{d.Objective}` is the {(d.Sense == "minimize" ? "smallest" : "largest")} found with whole numbers, but the search was stopped before every way was tried: a better one may be there"
                    : $"`{d.Objective}` is as {(d.Sense == "minimize" ? "small" : "large")} as it can be under the conditions" + (varied.Any(v => v.Whole) ? " with whole numbers" : ""));
        }

        // Not linear. One value and one equation: the number that makes it hold, found by halving between two it lies between.
        var equations = Enumerable.Range(0, m).Where(j => d.Conditions[j].Op == "=").ToList();
        if (n == 1 && d.Objective == null && equations.Count == 1 && !varied[0].Whole)
        {
            int j = equations[0] + 1;
            double? Apart(double v) => At([v])?[j];
            double a = x0[0], fa = g0[j], reach = Math.Max(1, Math.Abs(a)) / (1L << 40);
            double? b = null; double fb = 0;
            // (Looked for on both sides, further and further out, from close by: the book's 0.01 beside a root at
            // 0.009365 was stepped over by a first step of 1, and the equation was said to have no answer. §11.184.)
            for (int k = 0; k < 100 && b == null; k++, reach *= 2)
                foreach (double candidate in new[] { a + reach, a - reach })
                    if (Apart(candidate) is { } f && Math.Sign(f) != Math.Sign(fa)) { (b, fb) = (candidate, f); break; }
            if (fa == 0) b = a;
            // (Not `infeasible`, which says that the conditions cannot be met: here none was found, and one may be there.)
            if (b == null) return Stop("not found", $"no value of {d.Vary[0]} was found that makes `{d.Conditions[equations[0]].Text}` hold (it was looked for between {a - reach:G6} and {a + reach:G6}, in steps from the book's {a:G6}): it may have none, or one that lies between two steps. Write a value nearer to it in the book and ask again", before);
            double lo = a, hi = b.Value, flo = fa;
            for (int k = 0; k < 200 && Math.Abs(hi - lo) > 1e-12 * Math.Max(1, Math.Abs(hi)); k++)
            {
                double mid = (lo + hi) / 2;
                if (Apart(mid) is not { } fm) break;
                if (fm == 0) { lo = hi = mid; break; }
                if (Math.Sign(fm) == Math.Sign(flo)) (lo, flo) = (mid, fm); else hi = mid;
            }
            return Answer("found", [(lo + hi) / 2], $"`{d.Conditions[equations[0]].Text}` holds (it is not linear in {d.Vary[0]}: this is one value that makes it hold, the nearest found to the one the book had)");
        }
        return Stop("not linear", "what is asked is not linear in the values varied (they are multiplied with one another, or stand in an `if`): Soro solves what is linear in them, and one value that makes one equation hold", before);
    }
}

/// <summary>
/// The simplex method, for the small problems of a book: the most a sum can be (gain·x) under conditions (A·x &lt;=, &gt;=
/// or = B), the numbers of x free to be more or less than nothing. In two phases on a full table, pivoting by Bland's rule.
/// </summary>
static class Simplex
{
    const double Eps = 1e-9;

    public static (string Status, double[]? X) Maximize(double[] gain, List<(double[] A, string Op, double B)> rows)
    {
        int n = gain.Length, m = rows.Count;
        // Each number is the difference of two that are nothing or more (x = u - v); each row gets what is spare in it
        // (<=: added, >=: taken away), and one more to start from when that cannot be the start (>=, =).
        var norm = rows.Select(r => r.B < 0 ? (A: r.A.Select(a => -a).ToArray(), Op: r.Op == "<=" ? ">=" : r.Op == ">=" ? "<=" : "=", B: -r.B) : (r.A, r.Op, r.B)).ToList();
        int spare = norm.Count(r => r.Op != "="), made = norm.Count(r => r.Op != "<=");
        int cols = 2 * n + spare + made;
        var table = new double[m + 1, cols + 1];
        var basis = new int[m];
        int nextSpare = 2 * n, nextMade = 2 * n + spare;
        for (int i = 0; i < m; i++)
        {
            for (int j = 0; j < n; j++) { table[i, j] = norm[i].A[j]; table[i, n + j] = -norm[i].A[j]; }
            table[i, cols] = norm[i].B;
            if (norm[i].Op == "<=") { table[i, nextSpare] = 1; basis[i] = nextSpare++; }
            else
            {
                if (norm[i].Op == ">=") table[i, nextSpare++] = -1;
                table[i, nextMade] = 1;
                basis[i] = nextMade++;
            }
        }
        // First: the made-up ones driven to nothing (the least their sum can be). If it is not nothing, no x meets the rows.
        if (made > 0)
        {
            for (int j = 0; j <= cols; j++)
                table[m, j] = -Enumerable.Range(0, m).Where(i => basis[i] >= 2 * n + spare).Sum(i => table[i, j]);
            for (int j = 2 * n + spare; j < cols; j++) table[m, j] = 0;
            if (!Run(table, basis, m, cols, cols)) return ("infeasible", null);
            if (table[m, cols] < -1e-7 * Math.Max(1, rows.Max(r => Math.Abs(r.B)))) return ("infeasible", null);
            // (One still in the basis, at nothing: put out for a column that is not made up, when there is one.)
            for (int i = 0; i < m; i++)
                if (basis[i] >= 2 * n + spare)
                    for (int j = 0; j < 2 * n + spare; j++)
                        if (Math.Abs(table[i, j]) > Eps) { Pivot(table, basis, m, cols, i, j); break; }
        }
        // Then: the gain, over the columns that are not made up.
        int real = 2 * n + spare;
        for (int j = 0; j <= cols; j++) table[m, j] = 0;
        for (int j = 0; j < n; j++) { table[m, j] = -gain[j]; table[m, n + j] = gain[j]; }
        for (int i = 0; i < m; i++)
            if (basis[i] < real && Math.Abs(table[m, basis[i]]) > 0)
            {
                double f = table[m, basis[i]];
                for (int j = 0; j <= cols; j++) table[m, j] -= f * table[i, j];
            }
        if (!Run(table, basis, m, cols, real)) return ("unbounded", null);
        var y = new double[cols];
        for (int i = 0; i < m; i++) y[basis[i]] = table[i, cols];
        return ("optimal", [.. Enumerable.Range(0, n).Select(j => y[j] - y[n + j])]);
    }

    // Pivots until no column would add to what is sought (the last row). False when one would, without end.
    static bool Run(double[,] table, int[] basis, int m, int cols, int upTo)
    {
        for (int turn = 0; turn < 10_000; turn++)
        {
            int enter = -1;
            for (int j = 0; j < upTo; j++) if (table[m, j] < -Eps) { enter = j; break; }
            if (enter < 0) return true;
            int leave = -1;
            double least = double.MaxValue;
            for (int i = 0; i < m; i++)
                if (table[i, enter] > Eps)
                {
                    double ratio = table[i, cols] / table[i, enter];
                    if (ratio < least - Eps || (ratio < least + Eps && (leave < 0 || basis[i] < basis[leave]))) (least, leave) = (ratio, i);
                }
            if (leave < 0) return false;
            Pivot(table, basis, m, cols, leave, enter);
        }
        return true;
    }

    static void Pivot(double[,] table, int[] basis, int m, int cols, int row, int col)
    {
        double p = table[row, col];
        for (int j = 0; j <= cols; j++) table[row, j] /= p;
        for (int i = 0; i <= m; i++)
        {
            if (i == row || table[i, col] == 0) continue;
            double f = table[i, col];
            for (int j = 0; j <= cols; j++) table[i, j] -= f * table[row, j];
        }
        basis[row] = col;
    }
}
