using System.Text.Encodings.Web;
using System.Text.Json;

namespace Soro;

/// <summary>
/// A calculated book as plain data, for a screen to draw: the preview in the editor gets this, and
/// `soro check --json` prints it. Everything is already text, formatted as the report shows it.
/// </summary>
public sealed record BookModel(string? Title, List<ValueModel> Values, List<TableModel> Tables, List<CheckModel> Checks, List<FindingModel> Findings, List<ChartModel> Charts, List<TextModel>? Texts = null, List<PageModel>? Pages = null)
{
    public List<SolveModel>? Solves { get; init; }

    /// <summary>The names of the files the book reads that have changes in their grids that are not saved (none: null).</summary>
    public List<string>? Unsaved { get; init; }

    /// <summary>The files the book reads, as of when: told by the preview's server alone (`soro check --json` says what is calculated, which a file's time is not).</summary>
    public ReadModel? Read { get; init; }

    /// <summary>What of it its data changed since the reader last looked (<see cref="Watched"/>): told by the preview's server alone. Null: nothing.</summary>
    public ChangedModel? Changed { get; init; }

    /// <param name="viewed">A table as a reader looks at it (filtered, sorted): shown in place of the table, under its name, with what was asked of it.</param>
    /// <param name="outlined">A pivot laid out as an outline as a reader has filtered it: shown as itself, without the rows that are left out.</param>
    public static BookModel Build(Workbook wb, int maxRows = 500, Func<TableData, (TableData Shown, TableFilter Filter)?>? viewed = null,
        Func<TableData, (Workbook.OutlineLook Look, TableFilter Filter)?>? outlined = null)
    {
        string? Failure(Value v) => v is ErrorValue e ? $"{e.Code}: {wb.Hidden(e.Message)}" : null;

        var values = wb.Decl.Values.Select(d =>
        {
            var v = wb.Values.First(x => x.Name == d.Name).Value;
            return new ValueModel(d.Name, wb.Shown(v, d.Name), d.Formula.Text, wb.LineShown(d.At), Failure(v));
        }).ToList();

        var tables = new List<TableModel>();
        foreach (var table in wb.Tables)
        {
            // (The rows a subset names are of the table they are of: no tab of their own.)
            if (table.Decl.Subset) continue;
            var looked = viewed?.Invoke(table);
            var t = looked?.Shown ?? table;
            // A row is marked by the worst check that does not hold for it.
            var failed = wb.RowStates(t);

            int shown = Math.Min(t.RowCount, maxRows);
            // What a grid needs before it has any row: which columns hold numbers and how wide the cells are, from the first rows.
            int sample = Math.Min(t.RowCount, 50);
            var widths = t.Shown.Select(c => Math.Max(
                TextReport.Width(c.Name) + (c.Type.Kind is TypeKind.Infer or TypeKind.Text or TypeKind.Number ? 0 : TextReport.Width(c.Type.ToString()) + 1),
                Enumerable.Range(0, sample).Select(r => TextReport.Width(wb.Shown(t, r, c))).Append(t.Totals.TryGetValue(c.Name, out var total) ? TextReport.Width(wb.Format(total)) : 0).Max())).ToList();
            // A column a table takes from another is what it is there: data stays data.
            static Column Origin(Column c) => c.Kind == ColumnKind.Linked && c.LinkedTo != null ? Origin(c.LinkedTo) : c;

            var columns = t.Shown.Select(c => new ColumnModel(
                c.Name,
                Origin(c).Kind switch
                {
                    ColumnKind.Computed => "computed",
                    ColumnKind.Cell => "cell",
                    _ => Origin(c).Raw != null ? "data" : "key",
                },
                c.Type.Kind == TypeKind.Infer ? null : c.Type.ToString(),
                wb.LineShown(c.Decl?.At ?? Origin(c).Decl?.At ?? t.Decl.At),
                Enumerable.Range(0, sample).Select(r => wb.GetCell(t, r, c)).FirstOrDefault(v => v is not EmptyValue) is NumberValue,
                Origin(c).Kind is ColumnKind.Computed or ColumnKind.Cell ? Origin(c).Decl?.Formula?.Text : null,
                c.Decl?.Note ?? Origin(c).Decl?.Note)).ToList();

            var files = new List<string>();
            var rows = Enumerable.Range(0, shown).Select(r =>
            {
                int? file = null, line = null;
                if (wb.RowPlace(t, r) is { } place)
                {
                    if (!files.Contains(place.File)) files.Add(place.File);
                    (file, line) = (files.IndexOf(place.File), place.Line);
                }
                return new RowModel(
                    t.Keys.Count > 0 ? wb.LabelShown(t, r) : $"#{r + 1}",
                    [.. t.Shown.Select(c =>
                    {
                        var v = wb.GetCell(t, r, c);
                        return new CellModel(wb.Shown(t, r, c), v is ErrorValue e ? $"{e.Code}: {wb.Hidden(wb.MaskedIn(e.Message, t, r, c))}" : null);
                    })],
                    failed.GetValueOrDefault(r), file, line);
            }).ToList();

            var outline = looked == null ? outlined?.Invoke(table) : null;
            IReadOnlyDictionary<string, Value> summed = outline?.Look.Totals ?? t.Totals;
            var totals = summed.Count == 0 ? null : t.Shown.Select(c => summed.TryGetValue(c.Name, out var v) ? wb.Shown(t, v, c) : null).ToList();
            tables.Add(new TableModel(t.Name, table.Decl.IsPivot, table.Origin, wb.LineShown(table.Decl.At), table.Decl.Note, files, columns, rows, t.RowCount, totals, widths, Levels: wb.Levels(t), Hollow: outline?.Look.Hidden ?? wb.Hollow(t), Filter: looked?.Filter ?? outline?.Filter, Stripes: table.Decl.Stripes, Typed: outline == null && GridEditor.Typed(wb, table), Marks: wb.HasMarks(table), Pair: table.Decl.SaidAsPair, Hidden: GridEditor.Hidden(table) is { Count: > 0 } hidden ? hidden : null,
                // The line of the `total` that names each column shown (the first of them for a column it does not name: the row's own line).
                TotalLines: totals == null ? null : [.. t.Shown.Select(c => wb.LineShown(table.Decl.TotalAt.GetValueOrDefault(c.Name))
                    is > 0 and var line ? line
                    : c.Kind == ColumnKind.Cell && table.Decl.TotalAt.TryGetValue("cell", out var cells) ? wb.LineShown(cells)
                    : table.Decl.TotalAt.Values.Select(wb.LineShown).DefaultIfEmpty(wb.LineShown(table.Decl.At)).Min())],
                Texts: TextsOf(wb, table.Decl.Texts),
                // (Where its files are: of a table of the files themselves what the grid says first, of any other when the mouse is over its line.)
                EachFile: table.Decl.EachFile, Folder: FilesEach.Folder(table.FilesRead)?.Folder, Folders: FilesEach.Folder(table.FilesRead)?.Folders ?? 0));
        }

        var checks = wb.Checks.Select(c => new CheckModel(wb.LineShown(c.Decl.At), c.Decl.Formula.Text, c.Table, c.Decl.Warn, c.Rows, c.Failed, c.NotEvaluated, c.Decl.Shown,
            wb.CheckTellsRows(c), c.Passed ? c.Tells switch { Telling.Less => "less", Telling.Nothing => "nothing", _ => null } : null)).ToList();
        // A view is a table to the screen: its cells are text, and nothing in it is typed or calculated there.
        // (The scenarios side by side are shown as one more: a tab of the preview.)
        foreach (var v in Variants.Views(wb))
        {
            var columns = v.Columns.Select((name, i) => new ColumnModel(name, i < v.KeyColumns ? "key" : "cell", null, wb.LineShown(v.At), v.Right[i], null, null)).ToList();
            var widths = v.Columns.Select((name, i) => Math.Max(TextReport.Width(name), v.Rows.Take(50).Select(r => TextReport.Width(r[i])).DefaultIfEmpty(0).Max())).ToList();
            var rows = v.Rows.Take(maxRows).Select(r => new RowModel(string.Join(", ", r.Take(v.KeyColumns)), [.. r.Select(text => new CellModel(text, null))], null, null, null)).ToList();
            tables.Add(new TableModel(v.Name, false, v.Source, wb.LineShown(v.At), v.Note, [], columns, rows, v.Rows.Count, null, widths, View: true, Stripes: v.Stripes, Texts: TextsOf(wb, wb.Decl.Views.FirstOrDefault(d => d.Name == v.Name)?.Texts)));
        }
        var charts = wb.Charts.Select(c => new ChartModel(c.Name, wb.LineShown(c.At), c.Source, c.Note, c.Kind, c.X, c.Categories, c.Series, c.Unit, TextsOf(wb, wb.Decl.Charts.FirstOrDefault(d => d.Name == c.Name)?.Texts)) { Colors = c.Colors, Style = c.Style, Places = c.Places, Time = c.Time, Edges = c.Edges, EdgeNames = c.EdgeNames, Errors = c.Errors, XLog = c.XLog, YLog = c.YLog, Lined = c.Lined, Straight = c.Straight, Title = c.Title, XLabel = c.XLabel, YLabel = c.YLabel, XMin = c.XMin, YMin = c.YMin }).ToList();
        var texts = TextsOf(wb, wb.Decl.Texts);
        List<PageModel>? pages = wb.Decl.Pages.Count == 0 ? null : [.. wb.Decl.Pages.Select(p => new PageModel(p.Name, wb.LineShown(p.At), TextsOf(wb, p.Texts) ?? []) { Title = p.Title })];
        // (The findings last: what the texts quote is worked out as they are put together, and what is to be said of it,
        // a quote not answered, is among them.)
        var findings = Variants.All(wb).Select(d => new FindingModel(
            d.Severity switch { Severity.Error => "error", Severity.Warning => "warning", _ => "info" }, d.Code, d.Message, d.Line, d.Table, d.Column,
            d.From >= 0 ? d.From + 1 : null, d.From >= 0 ? d.To + 1 : null)).ToList();
        return new BookModel(wb.Decl.Title, values, tables, checks, findings, charts, texts, pages)
        {
            // The solves, as the book stands: whether each one's conditions hold with the values written, and what its objective comes to.
            Solves = wb.Decl.Solves.Count == 0 ? null : [.. Solver.States(wb).Select(s => new SolveModel(s.Decl.Name, wb.LineShown(s.Decl.At), s.Wrong == null && s.Holds, s.Wrong,
                s.Decl.Objective == null ? null : $"{s.Decl.Sense} {s.Decl.Objective}" + (s.Objective == null ? "" : $" = {s.Objective}"),
                [.. s.Conditions.Select(c => new SolveConditionModel(c.Condition.Text, wb.LineShown(c.Condition.At), c.Holds, c.Says))]) { Note = s.Decl.Note })],
        };
    }

    // (Shown: the text with what it quotes of the book put in, when it quotes something.)
    static List<TextModel>? TextsOf(Workbook wb, List<Syntax.TextDecl>? texts) =>
        texts is { Count: > 0 } ? [.. texts.Select(t => wb.Embedded(t.Text) is var (shown, lines) && shown != t.Text
            ? new TextModel(t.Text, wb.LineShown(t.At), shown, ShownLines: lines, Spans: wb.SpansOf(t.Text))
            : new TextModel(t.Text, wb.LineShown(t.At)))] : null;

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);
}

/// <summary>A `value` line: its name, what it came to, and its expression as written.</summary>
public sealed record ValueModel(string Name, string Text, string Formula, int Line, string? Error);

/// <summary><paramref name="Files"/>: the CSV files its rows come from (full paths); a row names one by its position here.
/// <paramref name="Pair"/>: a `pair`, each row a beginning and its end (its tab in the preview has a mark of its own).</summary>
public sealed record TableModel(
    string Name, bool Pivot, string Origin, int Line, string? Note, List<string> Files,
    List<ColumnModel> Columns, List<RowModel> Rows, int RowCount, List<string?>? Totals, List<int> Widths, bool View = false, int[]? Levels = null, int[]? Hollow = null, TableFilter? Filter = null, string? Stripes = null, int[]? TotalLines = null, List<TextModel>? Texts = null, bool Typed = false, List<string>? Hidden = null, bool Changed = false, bool Marks = false, bool Pair = false, bool EachFile = false, string? Folder = null, int Folders = 0);

/// <summary>
/// What a reader asked of a table in its preview: the filters (each of a column, by its place among those shown)
/// and the column the rows are sorted by. <paramref name="Total"/>: the rows the table has, of which those shown are some.
/// </summary>
/// <summary><paramref name="Around"/>: only the marked rows are shown, each with so many rows before and after it (0: alone; null: every row).</summary>
public sealed record TableFilter(int Total, IReadOnlyList<ColumnFilter> Filters, int? SortColumn, bool Descending, int? Around = null);

/// <summary>
/// A chart, as data to draw: <paramref name="Kind"/> is bar or line; <paramref name="X"/> names what is along
/// the bottom, <paramref name="Categories"/> are its marks; each series has a number for each, or null.
/// </summary>
/// <summary>A `solve` as the book stands, for the preview: its conditions (each with both its sides), and whether they hold.</summary>
public sealed record SolveModel(string Name, int Line, bool Holds, string? Wrong, string? Objective, List<SolveConditionModel> Conditions)
{
    /// <summary>Its `note`: what is asked and why.</summary>
    public string? Note { get; init; }
}
public sealed record SolveConditionModel(string Text, int Line, bool Holds, string Says);

public sealed record ChartModel(string Name, int Line, string Source, string? Note, string Kind, string X, List<string> Categories, List<ChartSeries> Series, string Unit, List<TextModel>? Texts = null)
{
    public string Colors { get; init; } = Soro.Syntax.ChartLooks.Standard;
    public string Style { get; init; } = Soro.Syntax.ChartLooks.Standard;
    /// <summary>As <see cref="Chart.Places"/>, <see cref="Chart.Lined"/> and the words of the chart.</summary>
    public double?[]? Places { get; init; }
    public string? Time { get; init; }
    public double[]? Edges { get; init; }
    public List<string>? EdgeNames { get; init; }
    public List<double?[]?>? Errors { get; init; }
    public bool XLog { get; init; }
    public bool YLog { get; init; }
    public List<string> Lined { get; init; } = [];
    public List<string> Straight { get; init; } = [];
    public string? Title { get; init; }
    public string? XLabel { get; init; }
    public string? YLabel { get; init; }
    public double? XMin { get; init; }
    public double? YMin { get; init; }
}

/// <summary>A text of the book or of a table, as it is written (Markdown), with the line of the fence that opens it. <see cref="Html"/>: as a screen draws it, when someone has made that of it.</summary>
/// <param name="Shown">The text with what it quotes of the book (`{{ … }}`) put in; null when it quotes nothing.</param>
/// <param name="ShownLines">For each line of <see cref="Shown"/>, the line of <see cref="Text"/> it comes from (from 0; -1: of none). With Shown, and null with it.</param>
/// <param name="Spans">Where <see cref="Shown"/> differs from <see cref="Text"/>, by place: see <see cref="Workbook.SpansOf"/>. With Shown, and null with it.</param>
public sealed record TextModel(string Text, int Line, string? Shown = null, string? Html = null, int[]? ShownLines = null, int[][]? Spans = null);

/// <summary>A page: a tab of the preview that is text alone.</summary>
public sealed record PageModel(string Name, int Line, List<TextModel> Texts)
{
    /// <summary>What its tab is called, `page NAME "TITLE"`; null: its name.</summary>
    public string? Title { get; init; }
}

/// <summary><paramref name="Kind"/>: data, key (a pivot's rows), computed, or cell (a pivot's spread column). <paramref name="Right"/>: numbers, to line up on the right.</summary>
public sealed record ColumnModel(string Name, string Kind, string? Type, int Line, bool Right, string? Formula, string? Note);

/// <summary>
/// <paramref name="Id"/>: the row's key, or `#3`. <paramref name="State"/>: `fail` or `warn` when a check does not hold for it.
/// <paramref name="File"/> and <paramref name="Line"/>: where the row is written, a file of the table and a line from 0; none for a row no file holds.
/// </summary>
public sealed record RowModel(string Id, List<CellModel> Cells, string? State, int? File, int? Line);

public sealed record CellModel(string Text, string? Error);

/// <param name="Opens">Its rows can be told (<see cref="Workbook.RowsOfCheck"/>): those it does not hold for, or those its claim counted.</param>
/// <param name="Tells">Of one that holds, when its sign is no ✓: `less` (✓?: it may say less than it is meant to), `nothing` (–).</param>
public sealed record CheckModel(int Line, string Text, string? Table, bool Warn, int Rows, int Failed, int NotEvaluated, string? Label = null, bool Opens = false, string? Tells = null);

/// <summary>The files a book reads as they stand: how many, when the last was written (ISO 8601, with its offset), and the last of them written, each with its time.</summary>
public sealed record ReadModel(int Files, string? Latest, List<FileReadModel> List);
public sealed record FileReadModel(string Name, string? Written);
/// <paramref name="Col"/> to <paramref name="EndCol"/> (from 1, the end not in it): the place on the line the finding names, none when it is of the whole line (DESIGN.md §11.223).
public sealed record FindingModel(string Severity, string Code, string Message, int Line, string? Table, string? Column, int? Col = null, int? EndCol = null);
