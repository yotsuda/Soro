using System.Text;
using Soro.Syntax;

namespace Soro;

/// <summary>How one `check` line came out. Rows is 1 for a check outside a table.</summary>
public sealed record CheckResult(CheckDecl Decl, string? Table, int Rows, int Failed, int NotEvaluated, IReadOnlyList<int> FailedRows)
{
    public bool Passed => Failed == 0 && NotEvaluated == 0;
}

public sealed partial class Workbook
{
    sealed class CellError(string message, string row, int line)
    {
        public string Message => message;
        public string Row => row;
        public int Line => line;
        public int Count = 1;
    }

    // The same mistake in a formula fails on every row: one diagnostic for the column, with the first row and a count.
    readonly Dictionary<(string Table, string Column, string Code), CellError> _cellErrors = new();

    /// <summary>
    /// The cells of CSV files that could not be read as their column's type (or name a row that is
    /// not there): each can be shown where it is written. At most <see cref="MaxDataErrors"/> are kept.
    /// </summary>
    public List<(TableData Table, int Row, Column Column, ErrorValue Error)> DataErrors { get; } = [];
    public const int MaxDataErrors = 300;

    void ReportCell(TableData t, int row, Column c, ErrorValue e)
    {
        if (_scratch.Contains(t)) return;
        if (c.Raw is FieldColumn && DataErrors.Count < MaxDataErrors) DataErrors.Add((t, row, c, e));
        var key = (t.Name, c.Name, e.Code);
        if (_cellErrors.TryGetValue(key, out var seen)) seen.Count++;
        else _cellErrors[key] = new CellError(e.Message, RowLabel(t, row), c.Decl?.Line ?? t.Decl.Line);
    }

    void Evaluate()
    {
        foreach (var slot in _values.Values) ReadValue(slot);

        // The failed cells among those kept from the calculation before are reported as if calculated now.
        foreach (var (table, row, column, error) in _keptErrors) ReportCell(table, row, column, error);

        var told = Progress.Value;
        foreach (var t in Tables)
        {
            if (t.Keys.Count > 0) FindRow(t, "");
            // (Of a large table, each column is told as it is calculated: a log of a million rows takes a while.)
            var columns = t.Columns.Where(c => !IsAside(t, c)).ToList();
            for (int i = 0; i < columns.Count; i++)
            {
                if (told != null && t.RowCount >= 100_000) told(i, columns.Count, $"{t.Name}: calculating {columns[i].Name} ({i + 1} of {columns.Count} columns, {t.RowCount:#,0} rows)");
                for (int r = 0; r < t.RowCount; r++) GetCell(t, r, columns[i]);
            }
            KeepCsv(t);
        }

        foreach (var ((table, column, code), e) in _cellErrors)
        {
            var rows = e.Count == 1 ? $"row {Quote(e.Row)}" : $"{e.Count} rows, first {Quote(e.Row)}";
            Error(code, $"{e.Message} [{rows}]", e.Line, table, column);
        }

        foreach (var t in Tables) Totals(t);

        var checks = Tables.SelectMany(t => t.Decl.Checks.Select(c => (Check: c, Table: (TableData?)t)))
            .Concat(Decl.Checks.Select(c => (Check: c, Table: (TableData?)null)))
            .OrderBy(c => c.Check.Line);
        foreach (var (check, table) in checks) RunCheck(check, table);

        Show();
    }

    static string Quote(string row) => row.StartsWith("row ") ? row[4..] : $"'{row}'";

    void Totals(TableData t)
    {
        // In a pivot, `cell` stands for all the columns it spreads out, whatever the data names them.
        var names = t.Decl.Totals.SelectMany(n => t.Decl.IsPivot && n == "cell" ? t.Columns.Where(c => c.Kind == ColumnKind.Cell).Select(c => c.Name) : [n]);
        foreach (var name in names)
        {
            var c = t.Find(name);
            if (c == null) { Error("SR205", $"'{t.Name}' has no column '{name}' to total (columns: {ColumnNames(t)})", t.Decl.Line, t.Name); continue; }

            var values = Enumerable.Range(0, t.RowCount).Select(r => Read(t, r, c)).ToList();
            Value total;
            if (values.OfType<ErrorValue>().FirstOrDefault() is { } error) total = error;
            else if (values.Any(v => v is EmptyValue))
                total = Err("SR306", $"{values.Count(v => v is EmptyValue)} of the {values.Count} cells of '{name}' are empty, and an empty cell is not zero: total a column that says what they count as (col NAME = {name} ?? <value>)");
            else total = Combine("sum", values, name);

            t.Totals[name] = total;
            if (total is ErrorValue { Propagated: false } e) Error(e.Code, $"total of '{name}': {e.Message}", t.Decl.Line, t.Name, name);
        }
    }

    // ---- checks ----

    void RunCheck(CheckDecl check, TableData? t)
    {
        int rows = t?.RowCount ?? 1, failed = 0, notEvaluated = 0;
        var details = new List<string>();
        var failedRows = new List<int>();
        ErrorValue? error = null;
        string errorRow = "";

        for (int r = 0; r < rows; r++)
        {
            var trace = new List<(string Text, Value Value)>();
            var ctx = RowCtx(t, r, check.Formula, trace);
            var v = Eval(check.Formula.Root, ctx);
            switch (v)
            {
                case BoolValue { B: true }:
                    break;
                case BoolValue:
                    failed++;
                    failedRows.Add(r);
                    if (details.Count < 3) details.Add(Describe(t, r, check.Formula, ctx, trace));
                    break;
                case ErrorValue e:
                    notEvaluated++;
                    if (!e.Propagated && error == null) { error = e; errorRow = t == null ? "" : RowLabel(t, r); }
                    break;
                default:
                    notEvaluated++;
                    error ??= Err("SR404", $"a check must come to true or false, but this is {Kind(v)}");
                    break;
            }
        }

        var text = check.Formula.Text;
        if (failed > 0)
        {
            var more = failed > details.Count ? $"; and {failed - details.Count} more" : "";
            var scope = t == null ? "" : $" for {failed} of {rows} rows";
            Diagnostics.Add(new Diagnostic(check.Warn ? "SR402" : "SR401", check.Warn ? Severity.Warning : Severity.Error,
                $"check `{text}` does not hold{scope}: {string.Join("; ", details)}{more}", check.Line, t?.Name));
        }
        if (error != null)
            Error(error.Code, $"check `{text}`: {error.Message}{(errorRow.Length > 0 ? $" [row {Quote(errorRow)}]" : "")}", check.Line, t?.Name);
        else if (notEvaluated > 0)
            Diagnostics.Add(new Diagnostic("SR403", Severity.Warning, $"check `{text}` could not be decided{(t == null ? "" : $" for {notEvaluated} of {rows} rows")} because of the errors it depends on", check.Line, t?.Name));

        Checks.Add(new CheckResult(check, t?.Name, rows, failed, notEvaluated, failedRows));
    }

    // What a failed check saw: both sides of the comparison, then every name in it with its value.
    string Describe(TableData? t, int row, Formula formula, Ctx ctx, List<(string Text, Value Value)> trace)
    {
        var parts = new List<(string Text, Value Value)>();
        if (formula.Root is BinaryExpr { Op: "=" or "!=" or "<" or "<=" or ">" or ">=" } cmp)
        {
            foreach (var side in new[] { cmp.Left, cmp.Right })
            {
                if (side is NumberLit or TextLit or DateLit or MonthLit or BoolLit or EmptyLit) continue;
                parts.Add((formula.Slice(side), Eval(side, ctx.Quiet())));
            }
        }
        foreach (var entry in trace)
            if (!parts.Any(p => p.Text == entry.Text)) parts.Add(entry);

        var seen = string.Join(", ", parts.Select(p => $"{p.Text} = {Shown(p.Value)}"));
        return t == null ? seen : $"{RowLabel(t, row)} ({seen})";
    }

    string Shown(Value v) => v switch
    {
        EmptyValue => "empty",
        TextValue t => $"\"{t.S}\"",
        ErrorValue e => $"error {e.Code}",
        _ => Format(v),
    };

    // ---- explaining one cell ----

    /// <summary>
    /// Says how one cell got its value: `明細["設計"].金額` gives the formula, the value of each
    /// name in it for that row, and the result.
    /// </summary>
    public string Explain(string cell)
    {
        Formula formula;
        try { formula = ExprParser.Parse(cell); }
        catch (SyntaxException ex) { return $"cannot read '{cell}': {ex.Message}"; }

        const string usage = "name a cell as TABLE[KEY].COLUMN, or a value by its name";
        if (formula.Root is not PathExpr path) return usage;
        var head = ((NameSeg)path.Segs[0]).Name;
        var sb = new StringBuilder();

        if (path.Segs.Count == 1 && _values.TryGetValue(head, out var slot))
        {
            var trace = new List<(string Text, Value Value)>();
            var v = Eval(slot.Decl.Formula.Root, new Ctx(null, 0, null, slot.Decl.Formula, trace));
            sb.AppendLine($"{head} = {slot.Decl.Formula.Text}   (line {slot.Decl.Line})");
            foreach (var (text, value) in trace) sb.AppendLine($"  {text} = {Shown(value)}");
            sb.Append($"  => {Result(v)}");
            return sb.ToString();
        }

        if (path.Segs is not [NameSeg, IndexSeg index, NameSeg columnSeg] || !_tables.TryGetValue(head, out var table)) return usage;

        var rowValue = EvalPath(new PathExpr([path.Segs[0], index], 0, 0), new Ctx(null, 0, null, formula, null));
        if (rowValue is ErrorValue rowError) return rowError.Message;
        int row = ((RowValue)rowValue).Row;
        var column = table.Find(columnSeg.Name);
        if (column == null) return $"'{head}' has no column '{columnSeg.Name}' (columns: {ColumnNames(table)})";
        return ExplainCell(table, row, column);
    }

    /// <summary>How the cell at a row and a column got its value.</summary>
    public string ExplainCell(TableData table, int row, Column column)
    {
        var sb = new StringBuilder();
        var head = table.Name;

        // Written the way a formula names the cell, so it can be pasted back.
        var label = table.Keys.Count == 0 ? $"{head} row {row + 1}, {column.Name}"
            : $"{head}[{string.Join(", ", table.Keys.Select(k => Shown(Read(table, row, k))))}].{column.Name}";
        var result = GetCell(table, row, column);
        switch (column.Kind)
        {
            case ColumnKind.Computed or ColumnKind.Cell:
            {
                var f = column.Decl!.Formula!;
                var trace = new List<(string Text, Value Value)>();
                Eval(f.Root, RowCtx(table, row, f, trace, column));
                sb.AppendLine($"{label} = {f.Text}   (line {column.Decl.Line})");
                if (column.CellIndex >= 0 && table.Groups != null)
                    sb.AppendLine($"  over the {table.Groups.Rows(row, column.CellIndex).Count} rows of '{table.Source!.Name}' where {table.Decl.PivotCols} is {column.Name}");
                foreach (var (text, value) in trace) sb.AppendLine($"  {text} = {Shown(value)}");
                break;
            }
            case ColumnKind.Linked:
                sb.AppendLine(Home(table, row, column) is var (home, homeRow, homeColumn)
                    ? $"{label} is '{homeColumn.Name}' of '{home.Name}'{(home.Keys.Count > 0 ? $" [{string.Join(", ", home.Keys.Select(k => Shown(Read(home, homeRow, k))))}]" : $", row {homeRow + 1}")}"
                    : $"{label} is empty: no row of the joined table goes with this row");
                break;
            default:
                sb.AppendLine(table.Groups != null
                    ? $"{label} is a value of '{column.Name}' in '{table.Source!.Name}'; {table.Groups.Rows(row).Count} rows stand behind this row"
                    : $"{label} is data from {table.Origin}, data row {row + 1}");
                break;
        }
        sb.Append($"  => {Result(result)}");
        return sb.ToString();
    }

    string Result(Value v) => v is ErrorValue e ? $"error {e.Code}: {e.Message}" : Shown(v);

    // ---- for a grid ----

    readonly Dictionary<string, Dictionary<int, string>> _rowStates = new();

    /// <summary>The rows of a table a check does not hold for: `fail`, or `warn` when only checks marked warn fail.</summary>
    public IReadOnlyDictionary<int, string> RowStates(TableData t)
    {
        if (_rowStates.TryGetValue(t.Name, out var states)) return states;
        states = new Dictionary<int, string>();
        foreach (var check in Checks.Where(c => c.Table == t.Name))
            foreach (int r in check.FailedRows)
                if (!check.Decl.Warn || !states.ContainsKey(r)) states[r] = check.Decl.Warn ? "warn" : "fail";
        return _rowStates[t.Name] = states;
    }

    /// <summary>A value as another program takes it from the clipboard: a number without its unit and its commas.</summary>
    public string Plain(Value v) => v switch
    {
        NumberValue { Percent: true } n => KeyText(n with { N = n.N * 100 }) + "%",
        ErrorValue => "",
        _ => KeyText(v),
    };

    /// <summary>The row of a table written on a line (from 0) of one of its CSV files, or -1.</summary>
    public int RowAtLine(TableData t, string file, int line)
    {
        var data = t;
        // The tables between this one and the one that reads the file: a row of the file is found in each in turn.
        var over = new List<TableData>();
        while (!data.Decl.IsPivot && data.Source != null) { over.Add(data); data = data.Source; }
        foreach (var s in data.Segments)
        {
            if (!string.Equals(s.File, file, StringComparison.OrdinalIgnoreCase)) continue;
            var (record, _) = s.Tree.RecordAtLine(line);
            if (record < s.FirstRecord || record >= s.FirstRecord + s.Chunk.Length) continue;
            int at = Array.IndexOf(s.Cells.Rows, s.Chunk[record - s.FirstRecord]);
            int row = at < 0 ? -1 : s.FirstRow + at;
            // A table that takes only some of the rows, or in another order: where the row is there, if it is.
            for (int k = over.Count - 1; k >= 0 && row >= 0; k--) if (over[k].RowMap is { } map) row = Array.IndexOf(map, row);
            return row;
        }
        return -1;
    }
}
