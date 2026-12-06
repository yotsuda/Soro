using System.Runtime.CompilerServices;
using Soro.Syntax;

namespace Soro;

/// <summary>A scenario calculated: the book with its values (null when it cannot be calculated so, and why).</summary>
public sealed record ScenarioState(ScenarioDecl Decl, Workbook? Book, string? Wrong);

/// <summary>A test as it comes out: each thing expected with both its sides, and whether all hold.</summary>
public sealed record TestState(TestDecl Decl, List<SolveConditionState> Expect, string? Wrong)
{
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
    static (Workbook? Book, string? Wrong) With(Workbook wb, IReadOnlyList<ValueSet> sets)
    {
        var lines = wb.Text.Replace("\r\n", "\n").Split('\n');
        var seen = new HashSet<string>();
        foreach (var set in sets)
        {
            if (wb.Decl.Values.FirstOrDefault(v => v.Name == set.Name) is not { } value)
                return (null, $"'{set.Name}' is not a value of the book (values: {string.Join(", ", wb.Decl.Values.Select(v => v.Name))})");
            if (!seen.Add(set.Name)) return (null, $"'{set.Name}' is given twice");
            lines[value.Line - 1] = Solver.Line(lines[value.Line - 1], set.Formula);
        }
        return (new Workbook(string.Join("\n", lines), wb.BaseDir, wb.Sources), null);
    }

    public static List<ScenarioState> Scenarios(Workbook wb)
    {
        var of = Kept.GetOrCreateValue(wb);
        return of.Scenarios ??= [.. wb.Decl.Scenarios.Select(d =>
        {
            if (d.Sets.Count == 0) return new ScenarioState(d, null, "it gives no value: write VALUE = NUMBER under it");
            var (book, wrong) = With(wb, d.Sets);
            return new ScenarioState(d, book, wrong);
        })];
    }

    public static List<TestState> Tests(Workbook wb)
    {
        var of = Kept.GetOrCreateValue(wb);
        return of.Tests ??= [.. wb.Decl.Tests.Select(d =>
        {
            if (d.Expect.Count == 0) return new TestState(d, [], "it expects nothing: write `expect`, and under it what must hold (A = B)");
            var (book, wrong) = With(wb, d.Given);
            if (book == null) return new TestState(d, [], wrong);
            var (states, unread) = Solver.Conditions(book, d.Expect);
            return new TestState(d, states, unread);
        })];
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
        names.AddRange(scenarios.Select(s => s.Decl.Name));
        var written = wb.Values.ToDictionary(v => v.Name, v => Shown(wb, v.Value));
        var others = scenarios.Select(s => s.Book?.Values.ToDictionary(v => v.Name, v => Shown(s.Book, v.Value))).ToList();
        var rows = new List<string[]>();
        foreach (var value in wb.Decl.Values)
        {
            var cells = new List<string> { value.Name, written.GetValueOrDefault(value.Name, "") };
            cells.AddRange(others.Select(o => o == null ? "✗" : o.GetValueOrDefault(value.Name, "")));
            if (cells.Skip(2).Any(c => c != cells[1])) rows.Add([.. cells]);
        }
        return new ViewTable(Table, scenarios[0].Decl.Line, "", null, names, [.. names.Select((_, i) => i > 0)], 1, rows);
    }

    static string Shown(Workbook wb, Value v) => v is ErrorValue e ? "#" + e.Code : wb.Format(v);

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
            found.Add(new Diagnostic("SR203", Severity.Error, $"the name '{Table}' is used: the scenarios of a book are laid out in a table of that name", wb.Decl.Scenarios[0].Line));
        foreach (var s in Scenarios(wb))
        {
            if (s.Wrong != null) found.Add(new Diagnostic("SR251", Severity.Error, $"scenario '{s.Decl.Name}': {s.Wrong}", s.Decl.Line));
            else if (s.Book!.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error && !wb.Diagnostics.Any(own => own.Code == d.Code && own.Line == d.Line && own.Message == d.Message)) is { } broken)
                found.Add(new Diagnostic("SR252", Severity.Warning, $"scenario '{s.Decl.Name}': with its values the book does not calculate: {broken.Message}", s.Decl.Line));
        }
        foreach (var t in Tests(wb))
        {
            if (t.Wrong != null) found.Add(new Diagnostic("SR253", Severity.Error, $"test '{t.Decl.Title}': {t.Wrong}", t.Decl.Line));
            else
                foreach (var c in t.Expect.Where(c => !c.Holds))
                    found.Add(new Diagnostic("SR420", Severity.Error, $"test '{t.Decl.Title}' fails: expected `{c.Condition.Text}`, but it is {c.Says}", c.Condition.Line));
        }
        return of.Findings = found;
    }

    /// <summary>Every finding of a book: its own, then what its scenarios and tests have to say, in the order of their lines.</summary>
    public static IReadOnlyList<Diagnostic> All(Workbook wb) =>
        wb.Decl.Scenarios.Count == 0 && wb.Decl.Tests.Count == 0 ? wb.Diagnostics : [.. wb.Diagnostics.Concat(Findings(wb)).OrderBy(d => d.Line)];
}
