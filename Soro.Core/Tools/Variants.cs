using System.Runtime.CompilerServices;
using Soro.Syntax;

namespace Soro;

/// <summary>What a test expects, as it came out with the test's values: whether it holds, and what it is (both sides of one that compares).</summary>
public sealed record ExpectState(Expectation Condition, bool Holds, string Says);

/// <summary>A scenario calculated: the book with its values (null when it cannot be calculated so, and why).</summary>
public sealed record ScenarioState(ScenarioDecl Decl, Workbook? Book, string? Wrong);

/// <summary>A test as it comes out: each thing expected with both its sides, and whether all hold.</summary>
public sealed record TestState(TestDecl Decl, List<ExpectState> Expect, string? Wrong)
{
    /// <summary>The book as the test has it (null when it cannot be made): to ask it how a value came out.</summary>
    public Workbook? Book { get; init; }
    public bool Passed => Wrong == null && Expect.Count > 0 && Expect.All(c => c.Holds);
}

/// <summary>
/// The book with other values: its scenarios (laid out side by side) and its tests (held to). Each is the whole
/// book calculated again with other formulas in the lines of some values, by the book's own way of calculating, its
/// files read once. They are calculated when asked for, once for a book, not when the book is: a book with none
/// costs nothing, and a scenario's own book never calculates scenarios.
/// </summary>
public static class Variants
{
    sealed class Of
    {
        public List<ScenarioState>? Scenarios;
        public List<TestState>? Tests;
        public List<Diagnostic>? Findings;
    }
    static readonly ConditionalWeakTable<Workbook, Of> Kept = [];


    /// <summary>The name of the table the scenarios are laid out in.</summary>
    public const string Table = "scenarios";

    // The book with these values. The lines of the values are written anew; nothing else of the text is touched.
    /// <summary>
    /// The book as a scenario or a test has it, by its name: to ask it what the book as written is
    /// asked (how a cell got its value, a question). Null, and why, when there is none of that name or it cannot be made.
    /// </summary>
    public static (Workbook? Book, string? Wrong) BookOf(Workbook wb, string name)
    {
        if (Scenarios(wb).FirstOrDefault(s => s.Decl.Name == name) is { } scenario) return (scenario.Book, scenario.Wrong);
        if (Tests(wb).FirstOrDefault(t => t.Decl.Name == name) is { } test) return (test.Book, test.Wrong);
        var known = wb.Decl.Scenarios.Select(s => s.Name).Concat(wb.Decl.Tests.Select(t => t.Name)).ToList();
        return (null, known.Count == 0 ? "the book has no scenario and no test" : $"the book has no scenario or test '{name}' (it has: {string.Join(", ", known)})");
    }

    // A field as a CSV file writes it.
    static string Field(string text, char between) =>
        text.Contains(between) || text.Contains('"') || text.Contains('\n') || text.Contains('\r') ? "\"" + text.Replace("\"", "\"\"") + "\"" : text;

    static (Workbook? Book, string? Wrong) With(Workbook wb, IReadOnlyList<ValueSet> sets, IReadOnlyList<RowsSet>? tables = null, bool keepExcluded = false)
    {
        var mine = wb.Text.Replace("\r\n", "\n").Split('\n');
        // (A line of a book used is written anew in that book's text, which the book is calculated with in its place: a
        // value of `use "共通.soro"` is given as one of the book's own is. DESIGN.md §11.232.)
        var used = new Dictionary<string, string[]>(Workbook.PathComparer);
        string[] LinesOf(Statement at, out int index)
        {
            if (wb.Tree.UsedAt(at) is not var (_, path, line)) { index = wb.LineOf(at) - 1; return mine; }
            index = line - 1;
            if (!used.TryGetValue(path, out var lines)) used[path] = lines = wb.Tree.Used[path].Text.Replace("\r\n", "\n").Split('\n');
            return lines;
        }
        // (A statement written over several lines, DESIGN.md §11.493: the lines after its first, emptied, so that what
        // is written in the place of the first is the whole of it and every line after stands where it stood.)
        void Alone(Statement at)
        {
            var lines = LinesOf(at, out int first);
            for (int k = 1; k <= wb.Tree.MoreLines(at); k++) lines[first + k] = "";
        }
        // (`exclude none`: the lines that leave cells out, taken away; every other line as it is.)
        if (keepExcluded)
            foreach (var exclude in wb.Decl.Tables.SelectMany(t => t.Excludes)) { var lines = LinesOf(exclude.At, out int at); lines[at] = lines[at][..(lines[at].Length - lines[at].TrimStart().Length)] + "// " + lines[at].TrimStart(); Alone(exclude.At); }
        // The rows a table is given: it has these and no others. Of a table that reads a CSV file, the file is taken to
        // hold them (the file on the disk is not touched); of one written in the book, its `- ` lines are.
        var files = new Dictionary<string, CsvTree>(Workbook.PathComparer);
        foreach (var given in tables ?? [])
        {
            if (wb.FindTable(given.Table)?.Own is not { } table) return (null, $"'{given.Table}' is not a table of the book (rows are given as TABLE show COLUMN, COLUMN)");
            if (table.Decl.IsPivot || table.Decl.SourceTable != null) return (null, $"'{given.Table}' is made from another table: give the rows to the table it is made from");
            var own = table.Columns.Where(c => c.Kind == ColumnKind.Data).Select(c => c.Name).ToList();
            if (given.Columns.FirstOrDefault(c => !own.Contains(c)) is { } unknown) return (null, $"'{given.Table}' has no column '{unknown}' to give rows by (its columns: {string.Join(", ", own)})");
            if (given.Rows.FirstOrDefault(r => r.Fields.Length != given.Columns.Count) is { Fields: not null } odd)
                return (null, $"a row of '{given.Table}' has {odd.Fields.Length} fields for {given.Columns.Count} columns ({string.Join(", ", given.Columns)}): line {wb.LineOf(odd.At)}");
            // Each row in the order of the table's own columns; a column that is not named is empty.
            var rows = given.Rows.Select(r => own.Select(c => given.Columns.IndexOf(c) is >= 0 and var at ? r.Fields[at] : "").ToArray()).ToList();
            if (table.Decl.SourceFile is { } file)
            {
                if (file.Contains('*') || file.Contains(',') || table.Decl.ReadsText || Path.GetExtension(file).ToLowerInvariant() is not (".csv" or ".tsv" or ".tab"))
                    return (null, $"'{given.Table}' reads {file}: rows can be given to a table that reads one CSV file, or is written in the book");
                char between = Path.GetExtension(file).ToLowerInvariant() == ".csv" ? ',' : '\t';
                var text = new System.Text.StringBuilder();
                // (A file whose book names its columns has no line of names.)
                if (table.Decl.ColumnNames == null) text.Append(string.Join(between, own.Select(c => Field(c, between)))).Append('\n');
                foreach (var row in rows) text.Append(string.Join(between, row.Select(f => Field(f, between)))).Append('\n');
                files[Path.GetFullPath(Path.Combine(wb.FilesDir, file))] = CsvTree.Parse(text.ToString(), between);
            }
            else
            {
                string written = string.Join("\n", rows.Select(r => "  - " + string.Join(", ", r.Select(f => Field(f, ',')))));
                foreach (var row in table.Decl.Rows) { var of = LinesOf(row.At, out int at); of[at] = ""; Alone(row.At); }
                // (Put where its first row was; a table with no row yet: after its last line.)
                var lines = LinesOf(table.Decl.At, out int last);
                while (last + 1 < lines.Length && lines[last + 1].Length > 0 && char.IsWhiteSpace(lines[last + 1][0])) last++;
                int put = last;
                if (table.Decl.Rows.Count > 0) LinesOf(table.Decl.Rows[0].At, out put);
                lines[put] = table.Decl.Rows.Count > 0 ? written : lines[put] + "\n" + written;
            }
        }
        var seen = new HashSet<string>();
        foreach (var set in sets)
        {
            if (wb.Decl.Values.FirstOrDefault(v => v.Name == set.Name) is not { } value)
                return (null, $"'{set.Name}' is not a value of the book (values: {string.Join(", ", wb.Decl.Values.Select(v => v.Name))})");
            if (!seen.Add(set.Name)) return (null, $"'{set.Name}' is given twice");
            var lines = LinesOf(value.At, out int at);
            // (Of a value written over several lines, the statement whole: its type may stand on its last.)
            lines[at] = Solver.Line(wb.Tree.MoreLines(value.At) > 0 ? value.At.Text : lines[at], set.Formula);
            Alone(value.At);
        }
        var sources = files.Count == 0 ? wb.Sources : wb.Sources.Over(path => files.GetValueOrDefault(path) ?? wb.Sources.Tree(path));
        if (used.Count > 0) sources = sources.WithBooks(path => used.TryGetValue(path, out var lines) ? string.Join("\n", lines) : null);
        return (new Workbook(string.Join("\n", mine), wb.BaseDir, sources, previous: wb), null);
    }

    public static List<ScenarioState> Scenarios(Workbook wb)
    {
        var of = Kept.GetOrCreateValue(wb);
        return of.Scenarios ??= [.. wb.Decl.Scenarios.Select(d =>
        {
            if (d.Sets.Count == 0 && d.Rows.Count == 0 && !d.KeepExcluded) return new ScenarioState(d, null, "it gives no value: write `given VALUE = NUMBER` under it (or `exclude none`: every cell left out used again)");
            var (book, wrong) = With(wb, d.Sets, d.Rows, d.KeepExcluded);
            return new ScenarioState(d, book, wrong);
        })];
    }

    public static List<TestState> Tests(Workbook wb)
    {
        var of = Kept.GetOrCreateValue(wb);
        return of.Tests ??= [.. wb.Decl.Tests.Select(d =>
        {
            if (d.Expect.Count == 0) return new TestState(d, [], "it expects nothing: write what must hold, a line each: expect A = B");
            var (book, wrong) = With(wb, d.Given, d.Rows);
            if (book == null) return new TestState(d, [], wrong);
            string? unread = null;
            var states = d.Expect.Select(e => Expected(book, e, ref unread)).ToList();
            return new TestState(d, states, unread) { Book = book };
        })];
    }

    // What a test expects, held against the book with the test's values: any condition, as a `check` says one. Two
    // numbers are compared as near as a condition of a solve is (a number worked out by hand to its digits is the
    // number), each way as it is written: `<` is less, not `<=`. `wrong`: the first that cannot be told, and why.
    // (Only two numbers were compared, `<` as `<=`: "the grade is 合格" was no test, and one that expected less
    // passed on the same. DESIGN.md §11.286.)
    static ExpectState Expected(Workbook book, Expectation e, ref string? wrong)
    {
        string? sides = null;
        if (e.Op != null)
        {
            var (left, right) = (book.Evaluate(e.Left), book.Evaluate(e.Right!));
            if (left is not ErrorValue && right is not ErrorValue) sides = $"{book.Format(left)} {e.Op} {book.Format(right)}";
            if (Solver.Compares(book, e.Left, e.Op, e.Right!) is { } near) return new ExpectState(e, near, sides!);
        }
        var came = book.Evaluate(e.Text);
        if (came is BoolValue { B: var holds }) return new ExpectState(e, holds, sides ?? (holds ? "true" : "false"));
        string why = came is ErrorValue error ? error.Message : $"it is {book.Format(came)}, and what is expected comes to true or false (expect A = B)";
        wrong ??= $"`expect {e.Text}` cannot be told: {why}";
        return new ExpectState(e, false, why);
    }

    /// <summary>
    /// The scenarios side by side: a row for each value of the book that comes out otherwise in one of them (those
    /// that were given, and those calculated from them), a column for the book as written and one for each scenario.
    /// Null when the book has no scenario.
    /// </summary>
    public static ViewTable? Compared(Workbook wb)
    {
        var scenarios = Scenarios(wb);
        if (scenarios.Count == 0) return null;
        var names = new List<string> { "value", "as written" };
        names.AddRange(scenarios.Select(s => s.Decl.Shown));
        var written = wb.Values.ToDictionary(v => v.Name, v => Shown(wb, v.Name, v.Value));
        var others = scenarios.Select(s => s.Book?.Values.ToDictionary(v => v.Name, v => Shown(s.Book, v.Name, v.Value))).ToList();
        var rows = new List<string[]>();
        foreach (var value in wb.Decl.Values)
        {
            var cells = new List<string> { value.Name, written.GetValueOrDefault(value.Name, "") };
            cells.AddRange(others.Select(o => o == null ? "✗" : o.GetValueOrDefault(value.Name, "")));
            if (cells.Skip(2).Any(c => c != cells[1])) rows.Add([.. cells]);
        }
        // How many of the book's checks hold in each, when that differs: what a scenario does to them, in the table that
        // shows it, beside the values. (Soro-Lab F0033.)
        static string Held(Workbook b) { var checks = b.Checks.Where(c => !c.Decl.Warn).ToList(); return $"{checks.Count(c => c.Passed)} of {checks.Count}"; }
        if (wb.Checks.Any(c => !c.Decl.Warn))
        {
            var cells = new List<string> { "checks hold", Held(wb) };
            cells.AddRange(scenarios.Select(s => s.Book == null ? "✗" : Held(s.Book)));
            if (cells.Skip(2).Any(c => c != cells[1])) rows.Add([.. cells]);
        }
        // (What each scenario is for, where it says, `note "…"` under it: the table's note, as a view's own is.)
        string? notes = scenarios.Where(s => s.Decl.Note != null).Select(s => $"{s.Decl.Shown}: {s.Decl.Note}").ToList() is { Count: > 0 } said ? string.Join(" · ", said) : null;
        var table = new ViewTable(Table, scenarios[0].Decl.At, "", notes, names, [.. names.Select((_, i) => i > 0)], 1, rows);
        table.Plain.AddRange(rows);
        return table;
    }

    /// <summary>Every table of text a book shows: its views, and its scenarios side by side when it has some.</summary>
    public static IEnumerable<ViewTable> Views(Workbook wb) => Compared(wb) is { } compared ? wb.Views.Append(compared) : wb.Views;

    static string Shown(Workbook wb, string name, Value v) => v is ErrorValue e ? "#" + e.Code : wb.Shown(v, name);

    /// <summary>
    /// What the scenarios and the tests have to say, as the book's own findings are said: a scenario or a test that
    /// cannot be calculated (at its line), and a test that does not pass (at the line of what it expected).
    /// </summary>
    public static List<Diagnostic> Findings(Workbook wb)
    {
        var of = Kept.GetOrCreateValue(wb);
        if (of.Findings != null) return of.Findings;
        var found = new List<Diagnostic>();
        if (wb.Decl.Scenarios.Count > 0 && (wb.FindTable(Table) != null || wb.Decl.Views.Any(v => v.Name == Table) || wb.Decl.Charts.Any(c => c.Name == Table) || wb.Decl.Pages.Any(p => p.Name == Table)))
            found.Add(new Diagnostic("SR203", Severity.Error, $"the name '{Table}' is used: the scenarios of a book are laid out in a table of that name", wb.LineOf(wb.Decl.Scenarios[0].At)));
        foreach (var s in Scenarios(wb))
        {
            if (s.Wrong != null) found.Add(new Diagnostic("SR251", Severity.Error, $"scenario '{s.Decl.Name}': {s.Wrong}", wb.LineOf(s.Decl.At)));
            else
            {
                var errors = s.Book!.Diagnostics.Where(d => d.Severity == Severity.Error && !wb.Diagnostics.Any(own => own.Code == d.Code && own.Line == d.Line && own.Message == d.Message)).ToList();
                // (A check that does not hold with the scenario's values is what the scenario shows, often what it was
                // written to show: said as that, for the reader, not as a book that does not calculate. It was a
                // warning, and a check of the book was made weaker to quiet it. Soro-Lab F0033.)
                if (errors.FirstOrDefault(d => d.Code != "SR401") is { } broken)
                    found.Add(new Diagnostic("SR252", Severity.Warning, $"scenario '{s.Decl.Name}': with its values the book does not calculate: {broken.Message}", wb.LineOf(s.Decl.At)));
                else if (errors.Count > 0)
                    found.Add(new Diagnostic("SR252", Severity.Info, $"scenario '{s.Decl.Name}': in it, {(errors.Count == 1 ? "a check of the book does" : $"{errors.Count} checks of the book do")} not hold: {errors[0].Message}{(errors.Count > 1 ? $"; and {errors.Count - 1} more" : "")} (the table '{Table}' has the checks of each)", wb.LineOf(s.Decl.At)));
            }
        }
        foreach (var t in Tests(wb))
        {
            if (t.Wrong != null) found.Add(new Diagnostic("SR253", Severity.Error, $"test '{t.Decl.Name}': {t.Wrong}", wb.LineOf(t.Decl.At)));
            else
                foreach (var c in t.Expect.Where(c => !c.Holds))
                    found.Add(new Diagnostic("SR420", Severity.Error, $"test '{t.Decl.Name}' fails: expected `{c.Condition.Text}`, but it is {c.Says}", wb.LineOf(c.Condition.At)));
        }
        return of.Findings = found;
    }

    /// <summary>Every finding of a book: its own, then what its scenarios and tests have to say, in the order of their lines.</summary>
    /// <para>And what is to be said of what its texts quote (<see cref="Workbook.QuoteFindings"/>), of the texts put together so far.</para>
    public static IReadOnlyList<Diagnostic> All(Workbook wb)
    {
        bool variants = wb.Decl.Scenarios.Count + wb.Decl.Tests.Count > 0;
        var quotes = wb.QuoteFindings();
        if (!variants && quotes.Count == 0) return wb.Diagnostics;
        IEnumerable<Diagnostic> all = wb.Diagnostics;
        if (variants) all = all.Concat(Findings(wb));
        return [.. all.Concat(quotes).OrderBy(d => d.Line)];
    }
}
