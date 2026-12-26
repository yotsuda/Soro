using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Soro;

/// <summary>What an export wrote, and what it could not write as a formula.</summary>
public sealed record ExportResult(string Path, int Sheets, int Formulas, IReadOnlyList<string> Notes);

/// <summary>
/// Writes a calculated book as an Excel workbook that calculates the same things itself: formulas,
/// not their results.
///
/// Each table is a sheet holding an Excel table of the same name. Data is written as values, a
/// calculated column as a formula over the columns by name, a pivot as formulas that total its
/// source table for the row's keys, a `total` line as the table's total row. Each `value` is a
/// named cell on the sheet "values", and each `check` a cell on the sheet "checks" that is TRUE
/// when it holds. The other tabs of the preview are sheets too, as values: a view as its rows, a chart as the numbers
/// it draws, a page as its text (what it quotes put in) in rich text. The sheets are in the order of the preview's tabs.
///
/// Every formula cell also carries the result the book calculated, so the file reads the same in
/// a viewer that does not calculate; Excel calculates everything again when it opens the file.
/// A column whose formula has no plain Excel form is written as values, and the export says which (a note to a reason).
///
/// The file is written here, without a library: a workbook is a zip of a few XML files.
/// </summary>
public static partial class XlsxExport
{
    /// <summary>Said when a workbook could not be made in memory (a sheet is made whole before it is written).</summary>
    public const string TooLarge = "the workbook is too large to be made in memory: export fewer rows (a table with `where` or `top`), or the tables apart as CSV files";

    /// <summary>
    /// A cell of a table of a page that is a number as the reader wrote it, to be one in Excel: not `00123` (a code,
    /// which came out 123), not one of more digits than Excel keeps (15: an id of 18 digits came out with its last three
    /// 0), not `1,5` (a comma puts digits in threes, as the book reads a number). Else null: the cell is its text.
    /// </summary>
    internal static decimal? AsNumber(string p)
    {
        if (p.Length > 1 && p[0] == '0' && char.IsAsciiDigit(p[1])) return null;
        if (!Workbook.CommasInThrees(p) || !decimal.TryParse(p, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var n)) return null;
        return Workbook.PastExcelDigits(n) ? null : n;
    }

    /// <summary><paramref name="bookPath"/>: where the book is, which is not written over (nor a file it reads: Exported.OfTheBook).</summary>
    public static ExportResult Write(Workbook wb, string path, string? bookPath = null)
    {
        // (What is written is a workbook: whoever asks, and whatever it was told may be written over.)
        if (!path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException($"The output must be an .xlsx file, not {Path.GetFileName(path)}.");
        if (Exported.OfTheBook(wb, bookPath, path) is { } its) throw new InvalidOperationException(its);
        var notes = new List<string>();
        // (The columns written as values, each with why: said together at the end, a note to a reason. DESIGN.md §11.378.)
        var asValues = new List<(TableData Table, string Column, string Why)>();
        var names = new Names();
        // (Not the pair with every row that a pair with a `where` is kept of: a table of no line, which the book made for
        // that `where`, and which no formula of the workbook reads. It was a sheet, `jobs_whole`. DESIGN.md §11.457.)
        var ofTheBook = wb.EveryTable.Where(t => t.Decl.KeptAs == null).ToList();
        var tableNames = ofTheBook.ToDictionary(t => t, t => names.Defined(t.Name));
        var valueNames = wb.Decl.Values.Select(v => v.Name).Distinct().ToDictionary(n => n, n => names.Defined(n));
        // The name of each column in its table of the workbook: its own, but where another of the table has it in other
        // capitals (t2 and T2), which Excel takes for one and so does not open the file: then `T2 (2)`.
        var columnNames = ofTheBook.ToDictionary(t => t, t =>
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var named = new Dictionary<string, string>();
            foreach (var c in t.Columns)
            {
                string name = c.Name;
                for (int n = 2; !taken.Add(name); n++) name = $"{c.Name} ({n})";
                named.TryAdd(c.Name, name);
                if (name != c.Name) notes.Add($"'{t.Name}.{c.Name}' is '{name}' in the workbook: Excel takes names that differ only in capitals for one.");
            }
            return named;
        });
        string ColumnName(TableData t, string column) => columnNames.TryGetValue(t, out var named) && named.TryGetValue(column, out var name) ? name : column;
        // (A table without a name, which the book makes on the way to one it names, is no table of the workbook: a formula
        // that would read it cannot be written, and the column is written as values.)
        var formulas = new ExcelFormula(wb, t => tableNames.TryGetValue(t, out var name) ? name : throw new NotSupportedException("it reads rows the book puts together on the way (several sources, `where`, `sort`), which no table of the workbook holds"), n => valueNames[n], ColumnName);
        var styles = new Styles();
        // The tabs of the preview: the sheets are in the order the preview has them (the pages first, then the rest by
        // the line each is written on: a page of findings is the first sheet, as it is the first tab). DESIGN.md §11.116.
        // Each is written when its turn comes, a row at a time, straight into the file: a sheet is not held whole in
        // memory, which a table as large as a sheet holds did not fit in (§11.208). Its name is given here, in the order
        // names were always given (a second of one name is `_2`).
        var tabs = new List<(int Line, Action<Book> Write)>();
        int formulaCount = 0;
        // Where the book hides what some cell holds (`mask`): every cell as it is shown, and no formula. A formula over a
        // masked cell would calculate on the mask, and the mask goes on through what is made of the table (a pivot, a join,
        // a value): what is handed on is what the book shows. DESIGN.md §11.308.
        bool masking = wb.HidesCells;
        if (masking) notes.Add("The book masks what some cells hold (`mask`): the workbook holds every cell as the book shows it, a value, and no formula (a formula over a masked cell would calculate on the mask).");

        // ---- a sheet for each table ----

        foreach (var t in ofTheBook)
        {
            if (t.Columns.Count == 0) { notes.Add($"'{t.Name}' has no columns (its file was not read): it is left out."); continue; }
            var sheetName = names.Sheet(t.Name);
            tabs.Add((wb.LineOf(t.Decl.At), book => WriteTable(book, t, sheetName)));
        }

        void WriteTable(Book book, TableData t, string sheetName)
        {

            // What each column's cells are: a formula for every row, or values.
            var columnFormulas = new string?[t.Columns.Count];
            if (!masking && t is { Source: { } shown, RowMap: null } && t.Decl.Joins.Count == 0 && tableNames.ContainsKey(shown))
                formulas.EmptiesAll(shown, t.Columns.Where(c => c.Kind == ColumnKind.Linked).Select(c => c.LinkedTo!));
            for (int c = 0; c < t.Columns.Count; c++)
            {
                var column = t.Columns[c];
                if (masking) continue;
                try
                {
                    // (A compare, or a table made from one: a row may be of one of its two tables alone, where what one
                    // row is less the other is empty. Excel takes the empty cell for 0. DESIGN.md §11.248.)
                    if (column.Kind == ColumnKind.Computed && !t.Decl.IsPivot && Workbook.BetweenOf(t) != null)
                        throw new NotSupportedException("a row of a compare may be of one of its two tables alone, where what is calculated of the two is empty, and Excel would take the empty cell for 0");
                    if (column.Kind is ColumnKind.Computed or ColumnKind.Cell) columnFormulas[c] = Entered(formulas, formulas.ForColumn(t, column));
                    // A table made from another shows that one's columns: each cell is the cell of the same row there.
                    else if (column.Kind == ColumnKind.Linked && t.Decl.Joins.Count > 0)
                        throw new NotSupportedException("the table joins the rows of others (`join`), which a formula of a table cannot say");
                    else if (column.Kind == ColumnKind.Linked && t.Source != null && (t.RowMap != null || t.Source.Decl.KeptAs != null))
                        throw new NotSupportedException("the table takes some of the rows of another, or in another order (`where`, `sort`), which a formula of a table cannot say");
                    // (`from "app/web.log" as web, "db.csv" as db`: the rows of several sources, one after another.)
                    else if (column.Kind == ColumnKind.Linked && t.Source != null && !tableNames.ContainsKey(t.Source))
                        throw new NotSupportedException("the table puts together the rows of several sources, which a formula of a table cannot say");
                    else if (column.Kind == ColumnKind.Linked && t.Source != null)
                        columnFormulas[c] = formulas.ForLinked($"INDEX({tableNames[t.Source]}[{ExcelFormula.Name(ColumnName(t.Source, column.LinkedTo!.Name))}],ROW()-ROW({tableNames[t]}[[#Headers],[{ExcelFormula.Name(ColumnName(t, column.Name))}]]))", t.Source, column.LinkedTo!);
                }
                catch (NotSupportedException e)
                {
                    // (But for the column a pivot has of when its rows began, which no formula names: values, hidden.)
                    if (column.Name != Syntax.BookParser.RowsBegan) asValues.Add((t, column.Name, e.Message));
                }
            }
            // (Lengths of time beside numbers in s: all numbers in s, as formulas over the column take them, and as a
            // formula over such a column makes them. DESIGN.md §11.205.)
            formulas.HoldsAll(t, t.Columns);
            var inUnit = t.Columns.Select(column => formulas.CountedUnit(t, column)).ToList();
            Value Written(int c, Value v) => ExcelFormula.Written(wb, v) is var held && inUnit[c] is { } unit ? ExcelFormula.InUnit(held, unit) : held;
            var formats = t.Columns.Select((column, c) => styles.For(Format(wb, t, column, v => Written(c, v)))).ToList();
            for (int c = 0; c < t.Columns.Count; c++)
                if (inUnit[c] is { } unit && columnFormulas[c] == null)
                    notes.Add(formulas.TwoUnits(t, t.Columns[c])
                        // (Numbers in ms beside numbers in min, with lengths of time or without: it said "lengths of time beside numbers in s" of a column with neither.)
                        ? $"'{t.Name}.{t.Columns[c].Name}' holds numbers in two units of time or more: all of it is written as numbers in {unit}, as Soro holds each for the length of time it is. `: {unit}` or `: timespan` on the column makes them one."
                        : $"'{t.Name}.{t.Columns[c].Name}' holds lengths of time beside numbers in {unit}: the lengths are written as numbers in {unit} too, as Soro takes them where they meet. `: {unit}` or `: timespan` on the column makes them one.");

            var widths = t.Columns.Select((column, c) => Math.Clamp(
                Enumerable.Range(0, Math.Min(t.RowCount, 100)).Select(r => TextReport.Width(wb.Format(wb.GetCell(t, r, column)))).Append(TextReport.Width(column.Name) + 2).Max() + 3, 8, 60)).ToList();
            // A column the table does not show is there (formulas use it), hidden as a spreadsheet hides a column.
            var hidden = t.Shown.Count == t.Columns.Count ? null : t.Columns.Select((column, c) => (column, c)).Where(x => !t.Shown.Contains(x.column)).Select(x => x.c).ToHashSet();
            var sheet = book.Open(sheetName, widths, tablePart: true, freeze: true, hidden);
            sheet.Row(t.Columns.Select(c => Cell.Text(ColumnName(t, c.Name), Styles.Header)));
            bool totals = t.Totals.Count > 0;
            // (A sheet holds 1,048,576 rows, the header and the total among them: the rows past that are not written.)
            // (Of a pivot by two columns or more, the combinations that have rows: what a formula over it adds up, and
            // what Excel's over this table does then. DESIGN.md §11.171.)
            var written = wb.SolidRows(t);
            int rowCount = written?.Count ?? t.RowCount;
            int fits = Math.Min(rowCount, Sheet.MaxRows - 1 - (totals ? 1 : 0));
            if (fits < rowCount) notes.Add($"'{t.Name}' has {rowCount:N0} rows, more than a sheet holds: the first {fits:N0} are written.");
            // (A number of more digits than Excel keeps, the first of each column: said, not changed. DESIGN.md §11.194.)
            var rounded = new string?[t.Columns.Count];
            // (Cells of a formula the book could not calculate, the first of each column and how many: Excel calculates
            // them anyway, an empty cell 0 there. Said. DESIGN.md §11.207.)
            var failed = new (ErrorValue First, int Count)?[t.Columns.Count];
            for (int i = 0; i < fits; i++)
            {
                int r = written?[i] ?? i;
                sheet.Row(t.Columns.Select((column, c) =>
                {
                    var value = Written(c, wb.GetCell(t, r, column));
                    if (columnFormulas[c] != null) formulaCount++;
                    if (columnFormulas[c] != null && value is ErrorValue error) failed[c] = (failed[c]?.First ?? error, (failed[c]?.Count ?? 0) + 1);
                    if (rounded[c] == null && value is NumberValue n && Workbook.PastExcelDigits(n.N)) rounded[c] = n.N.ToString(CultureInfo.InvariantCulture);
                    // (Of significant figures: the places depend on the number, so each cell its own format. §11.202.)
                    int style = Workbook.DigitsOf(t, column) is { Sig: true } sig && value is NumberValue sn ? styles.For(DigitsFormat(sn, sig)) : formats[c];
                    if (masking && wb.Exported(t, value, column, wb.Format(value)) is var shown && shown != wb.Format(value)) return Cell.Text(shown);
                    return Cell.Of(wb, value, style, columnFormulas[c]);
                }));
            }
            // (Cells the book leaves out, `exclude`: written empty, so that what Excel calculates is what Soro does; said
            // with what they held and why. DESIGN.md §11.201.)
            foreach (var e in t.Decl.Excludes)
                foreach (var name in e.Columns)
                    if (t.Find(name) is { Raw: { } raw } column && Enumerable.Range(0, t.RowCount).Where(r => wb.IsExcluded(t, r, column)).ToList() is { Count: > 0 } left)
                        notes.Add($"'{t.Name}.{name}': {(left.Count == 1 ? "1 cell is" : $"{left.Count} cells are")} written empty, as the book leaves {(left.Count == 1 ? "it" : "them")} out ({string.Join(", ", left.Take(5).Select(r => raw[r]))}{(left.Count > 5 ? ", …" : "")}): {e.Reason}.");
            for (int c = 0; c < t.Columns.Count; c++)
                if (failed[c] is { First: var first, Count: var count })
                    notes.Add($"'{t.Name}.{t.Columns[c].Name}': {(count == 1 ? "1 cell is" : $"{count:N0} cells are")} an error in the book ({first.Code}: {first.Message}), and Excel calculates {(count == 1 ? "it" : "them")} anyway (an empty cell is 0 there, and what a formula left empty is a text, more than any number): what Excel shows there is not the book's.");
            for (int c = 0; c < t.Columns.Count; c++)
                if (rounded[c] is { } one)
                    notes.Add($"'{t.Name}.{t.Columns[c].Name}' has numbers of more than 15 digits ({one}): Excel keeps 15, and shows them rounded. If they are ids, `col {t.Columns[c].Name} : text` in the book writes them as they are.");
            // An Excel table has at least one row of data.
            if (rowCount == 0) sheet.Row(t.Columns.Select(_ => Cell.Blank));

            if (totals)
            {
                sheet.Row(t.Columns.Select((column, c) =>
                {
                    if (t.Totals.TryGetValue(column.Name, out var total))
                    {
                        formulaCount++;
                        return Cell.Of(wb, Written(c, total), styles.Bold(formats[c]), $"SUBTOTAL(109,{tableNames[t]}[{ExcelFormula.Name(ColumnName(t, column.Name))}])");
                    }
                    return c == 0 ? Cell.Text("total", Styles.Header) : Cell.Blank;
                }));
            }

            sheet.End();
            int dataRows = Math.Max(fits, 1);
            book.Table(id => TableXml(id, tableNames[t], t, dataRows, totals, c => ColumnName(t, c)));
        }

        // ---- the other tabs of the preview: views, charts, pages ----
        // Each a sheet, so that the workbook has every tab the preview has (DESIGN.md §11.116). What they show is
        // written as values: they are read off tables, whose sheets carry the formulas.

        // (A cell as a spreadsheet takes it: a number as a number, else text. A number written with a 0 before its digits,
        // 00123, is a code or a postcode, not 123: text, as it is written.)
        static Cell Plain(string text) => !LeadingZero().IsMatch(text) && decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
            ? new Cell(null, n.ToString(CultureInfo.InvariantCulture), 0, null) : Cell.Text(text);
        static List<int> Widths(IEnumerable<IReadOnlyList<string>> rows, int columns) =>
            [.. Enumerable.Range(0, columns).Select(c => Math.Clamp(rows.Take(100).Select(r => c < r.Count ? TextReport.Width(r[c]) : 0).DefaultIfEmpty(0).Max() + 3, 8, 60))];
        foreach (var view in Variants.Views(wb))
        {
            var sheetName = names.Sheet(view.Name);
            tabs.Add((wb.LineOf(view.At), book =>
            {
                var rows = view.Plain.Count == view.Rows.Count ? view.Plain : view.Rows;
                var sheet = book.Open(sheetName, Widths(rows.Prepend([.. view.Columns]), view.Columns.Count), tablePart: false, freeze: true);
                sheet.Row(view.Columns.Select(c => Cell.Text(c, Styles.Header)));
                foreach (var row in rows) sheet.Row(row.Select(Plain));
                sheet.End();
            }));
        }
        foreach (var chart in wb.Charts)
        {
            var sheetName = names.Sheet(chart.Name);
            tabs.Add((wb.LineOf(chart.At), book =>
            {
                // (The numbers it draws, a column for each line or set of bars: Excel draws the chart from them.)
                var head = new List<string> { chart.X };
                head.AddRange(chart.Series.Select(s => chart.Unit.Length > 0 ? $"{s.Name} ({chart.Unit})" : s.Name));
                var sheet = book.Open(sheetName, Widths([head, .. chart.Categories.Select(c => (IReadOnlyList<string>)[c])], head.Count), tablePart: false, freeze: true);
                sheet.Row(head.Select(h => Cell.Text(h, Styles.Header)));
                for (int i = 0; i < chart.Categories.Count; i++)
                    sheet.Row(chart.Series.Select(s => i < s.Values.Length && s.Values[i] is { } v ? new Cell(null, v.ToString("R", CultureInfo.InvariantCulture), 0, null) : Cell.Blank).Prepend(Cell.Text(chart.Categories[i])));
                sheet.End();
            }));
        }
        if (wb.Charts.Count > 0)
            notes.Add($"A chart is written as the numbers it draws, not drawn ({string.Join(", ", wb.Charts.Select(c => c.Name))}): Excel draws it from them (Insert > Chart).");
        foreach (var page in wb.Decl.Pages)
        {
            var sheetName = names.Sheet(page.Name);
            // (Before every other sheet, as a page is before every other tab: wherever in the book it is written.)
            tabs.Add((wb.LineOf(page.At) - (1 << 30), book =>
            {
                // (Its text, what it quotes put in, a line to a row, as rich text: see Markdown. A table in it, `| a | b |`,
                // a cell to a column. Read whole first, for the widths: a page is not long.)
                var rows = Markdown.Rows(CsvExport.Page(wb, page)).ToList();
                int widest = rows.Count == 0 ? 1 : rows.Max(r => r.Texts.Count);
                List<int> widths = widest == 1 ? [100] : Widths(rows.Select(r => (IReadOnlyList<string>)r.Texts).Where(c => c.Count > 1), widest);
                var sheet = book.Open(sheetName, widths, tablePart: false, freeze: false);
                foreach (var (row, _) in rows) sheet.Row(row);
                sheet.End();
            }));
        }
        var plan = tabs.OrderBy(x => x.Line).Select(x => x.Write).ToList();

        // ---- values ----

        var defined = new List<(string Name, string Refers)>();
        if (wb.Decl.Values.Count > 0)
        {
            var sheetName = names.Sheet("values");
            plan.Add(book => WriteValues(book, sheetName));
        }
        void WriteValues(Book book, string sheetName)
        {
            var sheet = book.Open(sheetName, [24, 20, 48], tablePart: false, freeze: true);
            sheet.Row([Cell.Text("value", Styles.Header), Cell.Text("", Styles.Header), Cell.Text("as written in the book", Styles.Header)]);
            var seen = new HashSet<string>();
            foreach (var v in wb.Decl.Values.Where(v => seen.Add(v.Name)))
            {
                var value = ExcelFormula.Written(wb, wb.Values.First(x => x.Name == v.Name).Value);
                string? formula = null;
                try { if (!masking) { formula = Entered(formulas, formulas.ForValue(v.Formula)); formulaCount++; } }
                catch (NotSupportedException e) { notes.Add($"The value '{v.Name}' is written as a value, not as a formula: {e.Message}."); }
                if (formula != null && value is ErrorValue failed)
                    notes.Add($"The value '{v.Name}' is an error in the book ({failed.Code}: {failed.Message}), and Excel calculates it anyway (an empty cell is 0 there, and what a formula left empty is a text, more than any number): what Excel shows there is not the book's.");
                defined.Add((valueNames[v.Name], $"'{sheetName.Replace("'", "''")}'!$B${sheet.Count + 1}"));
                sheet.Row([Cell.Text(v.Name), masking && wb.Shown(value, v.Name) is var shown && shown != wb.Format(value) ? Cell.Text(shown) : Cell.Of(wb, value, styles.For(Format(value, true, Fine(value))), formula), Cell.Text(v.Formula.Text)]);
            }
            sheet.End();
        }

        // ---- checks ----

        if (wb.Checks.Count > 0)
        {
            var sheetName = names.Sheet("checks");
            plan.Add(book => WriteChecks(book, sheetName));
        }
        void WriteChecks(Book book, string sheetName)
        {
            var sheet = book.Open(sheetName, [48, 16, 10, 8], tablePart: false, freeze: true);
            sheet.Row([Cell.Text("check", Styles.Header), Cell.Text("on", Styles.Header), Cell.Text("holds", Styles.Header), Cell.Text("", Styles.Header)]);
            foreach (var check in wb.Checks)
            {
                var table = check.Table == null ? null : wb.FindTable(check.Table);
                string? formula = null;
                try { if (!masking) { formula = Entered(formulas, formulas.ForCheck(table, check.Decl.Formula)); formulaCount++; } }
                catch (NotSupportedException e) { notes.Add($"The check {(check.Decl.Shown is { } l ? $"\"{l}\" " : "")}`{check.Decl.Formula.Text}` is written as its result, not as a formula: {e.Message}."); }
                sheet.Row([
                    Cell.Text(check.Decl.Shown ?? check.Decl.Formula.Text), Cell.Text(check.Table ?? ""),
                    check.NotEvaluated > 0 && formula == null ? Cell.Blank : Cell.Of(wb, BoolValue.Of(check.Passed), 0, formula),
                    Cell.Text(check.Decl.Warn ? "warn" : ""),
                ]);
            }
            sheet.End();
        }

        if (plan.Count == 0) throw new InvalidOperationException("The book has nothing to export: no table was read.");
        Exported.Write(path, file =>
        {
            using var book = new Book(file, notes);
            foreach (var write in plan) write(book);
            book.Finish(defined, styles);
        });
        notes.AddRange(WrittenAsValues(asValues));
        // (Times of a tenth of a microsecond, as many logs write them: Excel has each as a number of days, good to
        // 0.3 µs or so, and two of them apart are not rounded to what they are written to, as coarser ones are.)
        if (formulas.FinerThanHeld) notes.Add("Some times are written finer than 10 µs, finer than Excel holds a time (a number of days, good to a microsecond or so): how far apart two of them are, calculated there, may be a microsecond off the book's.");
        return new ExportResult(System.IO.Path.GetFullPath(path), plan.Count, formulaCount, notes);
    }

    // A note to each reason columns are written as values for, with all the columns it holds of: a table all of whose
    // columns are, by its name alone. (A note to a column was 273 notes, 48,000 letters, of a book of one log with eleven
    // subsets, each of them a table of the log's 22 columns. DESIGN.md §11.378.)
    static IEnumerable<string> WrittenAsValues(List<(TableData Table, string Column, string Why)> asValues)
    {
        foreach (var reason in asValues.GroupBy(x => x.Why))
        {
            var columns = reason.ToList();
            if (columns.Count == 1) { yield return $"'{columns[0].Table.Name}.{columns[0].Column}' is written as values, not as a formula: {reason.Key}."; continue; }
            var tables = columns.GroupBy(x => x.Table).ToLookup(g => g.Count() == g.Key.Columns.Count);
            var said = new List<string>();
            if (tables[true].Any()) said.Add("every column of " + string.Join(", ", tables[true].Select(g => $"'{g.Key.Name}'")));
            said.AddRange(tables[false].Select(g => string.Join(", ", g.Select(x => $"'{x.Table.Name}.{x.Column}'"))));
            yield return $"{columns.Count} columns are written as values, not as formulas ({string.Join("; ", said)}): {reason.Key}.";
        }
    }

    // ---- how a column's cells are shown ----

    // The number format of a column, from its first value: a unit after the number, a percentage, a date.
    // The number format of so many digits (`places T 3`: 0.000; `sig 濃度 3` of 0.03495: 0.0350), with the unit after it.
    static string DigitsFormat(NumberValue n, Syntax.DigitsDecl d)
    {
        string digits = Workbook.WithDigits(n with { Unit = Unit.None, Percent = false, N = n.Percent ? n.N * 100 : n.N }, d)!;
        int point = digits.IndexOf('.');
        int places = point < 0 ? 0 : digits.Length - point - 1;
        string pattern = "#,##0" + (places > 0 ? "." + new string('0', places) : "");
        return n.Percent ? pattern + "%" : n.Unit.IsNone || n.Unit.IsAny ? pattern : pattern + $"\" {n.Unit.ToString().Replace("\"", "")}\"";
    }

    static string? Format(Workbook wb, TableData t, Column c, Func<Value, Value> written)
    {
        // (So many places after the point, when the table says: as Soro shows it. DESIGN.md §11.202.)
        if (Workbook.DigitsOf(t, c) is { Sig: false } places)
            for (int r = 0; r < Math.Min(t.RowCount, 200); r++)
                if (written(wb.GetCell(t, r, c)) is NumberValue n) return DigitsFormat(n, places);
        Value? first = null;
        bool whole = true, fine = false;
        for (int r = 0; r < Math.Min(t.RowCount, 200); r++)
        {
            var v = written(wb.GetCell(t, r, c));
            if (v is EmptyValue or ErrorValue) continue;
            first ??= v;
            if (v is NumberValue n && n.N != decimal.Truncate(n.N)) whole = false;
            fine |= Fine(v);
        }
        return first == null ? null : Format(first, whole, fine);
    }

    // Whether a time or a length of time has a part of a second: the column is shown to the millisecond then, as the
    // book shows it (7.2 s was 0:00:07 in Excel, and the times of a log were shown to the second. DESIGN.md §11.462).
    static bool Fine(Value v) => v is SpanValue { S: var span } && span.Ticks % TimeSpan.TicksPerSecond != 0 || v is DateTimeValue { T: var at } && at.Ticks % TimeSpan.TicksPerSecond != 0;

    static string? Format(Value v, bool whole, bool fine) => v switch
    {
        NumberValue { Percent: true } => "0.0%",
        NumberValue n when !n.Unit.IsNone && !n.Unit.IsAny => (whole ? "#,##0" : "#,##0.0#") + $"\" {n.Unit.ToString().Replace("\"", "")}\"",
        NumberValue { Plain: true } => whole ? "0" : null,
        NumberValue => whole ? "#,##0" : null,
        DateValue => "yyyy-mm-dd",
        DateTimeValue => fine ? "yyyy-mm-dd hh:mm:ss.000" : "yyyy-mm-dd hh:mm:ss",
        SpanValue => fine ? "[h]:mm:ss.000" : "[h]:mm:ss",
        _ => null,
    };

    // ---- names ----

    [GeneratedRegex(@"^([A-Za-z]{1,3}[0-9]+|[Rr][0-9]*[Cc][0-9]*|[RrCc])$")]
    private static partial Regex LooksLikeACell();

    [GeneratedRegex(@"^\s*[+-]?0[0-9]")]
    private static partial Regex LeadingZero();

    // Names Excel accepts, each used once: for tables and named cells (letters, digits, _ and .; not
    // a cell's address), and for sheets (31 characters, none of : \ / ? * [ ]).
    sealed class Names
    {
        readonly HashSet<string> _defined = new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _sheets = new(StringComparer.OrdinalIgnoreCase);

        public string Defined(string name)
        {
            var clean = new string([.. name.Select(ch => char.IsLetterOrDigit(ch) || ch is '_' or '.' ? ch : '_')]);
            if (clean.Length == 0 || char.IsDigit(clean[0]) || LooksLikeACell().IsMatch(clean)) clean = "_" + clean;
            return Unique(clean, _defined, 255);
        }

        public string Sheet(string name)
        {
            var clean = new string([.. name.Select(ch => ch is ':' or '\\' or '/' or '?' or '*' or '[' or ']' ? '_' : ch)]).Trim('\'');
            return Unique(clean.Length == 0 ? "sheet" : clean, _sheets, 31);
        }

        static string Unique(string name, HashSet<string> used, int max)
        {
            if (name.Length > max) name = name[..max];
            var unique = name;
            for (int n = 2; !used.Add(unique); n++)
            {
                var tail = "_" + n;
                unique = name[..Math.Min(name.Length, max - tail.Length)] + tail;
            }
            return unique;
        }
    }

    // ---- cells and sheets ----

    // Before a formula that must be entered as an array formula.
    const char ArrayMark = '\u0001';

    static string Entered(ExcelFormula formulas, string formula) => formulas.AsArray ? ArrayMark + formula : formula;

    readonly record struct Cell(string? Type, string? Value, int Style, string? Formula)
    {
        public static readonly Cell Blank = new(null, null, 0, null);
        public static Cell Text(string text, int style = 0) => new("inlineStr", text, style, null);
        /// <summary>Rich text: its runs (`&lt;r&gt;…&lt;/r&gt;`), each with its own font.</summary>
        public static Cell Rich(string runs) => new(RichType, runs, 0, null);
        public const string RichType = "rich";

        // A value of the book as a cell: a date as Excel's day number, a month as its text, a row as its key.
        public static Cell Of(Workbook wb, Value v, int style, string? formula)
        {
            var (type, value) = v switch
            {
                NumberValue n => ((string?)null, n.N.ToString(CultureInfo.InvariantCulture)),
                DateValue d => (null, (d.D.DayNumber - new DateOnly(1899, 12, 30).DayNumber).ToString(CultureInfo.InvariantCulture)),
                // (A day and a time: the day number, and the part of the day that has gone by.)
                DateTimeValue t => (null, (t.T - new DateTime(1899, 12, 30)).TotalDays.ToString("R", CultureInfo.InvariantCulture)),
                SpanValue span => (null, span.S.TotalDays.ToString("R", CultureInfo.InvariantCulture)),
                BoolValue b => ("b", b.B ? "1" : "0"),
                EmptyValue or ErrorValue => (null, (string?)null),
                _ => ("inlineStr", wb.KeyText(v)),
            };
            // The result of a formula that is text is written beside the formula, not as the cell's own text.
            if (formula != null && type == "inlineStr") type = "str";
            return new Cell(type, value, style, formula);
        }
    }

    // A sheet as it is written into the file (Book.Open): its head given, then its rows one at a time, then its end.
    sealed class Sheet(TextWriter rows, List<string> notes, string name, bool tablePart)
    {
        /// <summary>What a sheet of Excel holds: so many rows, so many characters in a cell.</summary>
        public const int MaxRows = 1_048_576, MaxText = 32_767;

        readonly TextWriter _rows = rows;
        public int Count { get; private set; }

        // The formulas as the file has them: a column's is the one text on every row of it. (Escaped anew on each row, a
        // table of 300 columns took half as long again to write. In the text of an element a " is itself: DESIGN.md §11.381.)
        readonly Dictionary<string, string> _formulas = new(ReferenceEqualityComparer.Instance);

        string Formula(string formula) =>
            _formulas.TryGetValue(formula, out var known) ? known : _formulas[formula] = Escaped(formula.TrimStart(ArrayMark)).Replace("&quot;", "\"");

        /// <summary>Rows not written, past the last a sheet holds; cells whose text was cut to what a cell holds.</summary>
        public int Dropped { get; private set; }
        public int Cut { get; private set; }

        public void Row(IEnumerable<Cell> cells)
        {
            if (Count == MaxRows) { Dropped++; return; }
            Count++;
            _rows.Write($"<row r=\"{Count}\">");
            int c = 0;
            foreach (var cell in cells)
            {
                c++;
                if (cell.Type == null && cell.Value == null && cell.Formula == null && cell.Style == 0) continue;
                _rows.Write($"<c r=\"{ColumnName(c)}{Count}\"");
                if (cell.Style != 0) _rows.Write($" s=\"{cell.Style}\"");
                if (cell.Type != null) _rows.Write($" t=\"{(cell.Type == Cell.RichType ? "inlineStr" : cell.Type)}\"");
                _rows.Write('>');
                if (cell.Type == Cell.RichType)
                {
                    _rows.Write("<is>");
                    _rows.Write(cell.Value);
                    _rows.Write("</is></c>");
                    continue;
                }
                if (cell.Formula is { } formula)
                {
                    // An array formula says so, and which cells it fills: its own.
                    bool array = formula.StartsWith(ArrayMark);
                    _rows.Write(array ? $"<f t=\"array\" ref=\"{ColumnName(c)}{Count}\">" : "<f>");
                    _rows.Write(Formula(formula));
                    _rows.Write("</f>");
                }
                if (cell.Value is { } value)
                {
                    // (Text longer than a cell holds is cut there, not on half a character.)
                    if (cell.Type is "inlineStr" or "str" && value.Length > MaxText)
                    {
                        value = value[..(char.IsHighSurrogate(value[MaxText - 1]) ? MaxText - 1 : MaxText)];
                        Cut++;
                    }
                    _rows.Write(cell.Type == "inlineStr"
                        ? $"<is><t xml:space=\"preserve\">{Escaped(value)}</t></is>"
                        : $"<v>{Escaped(value)}</v>");
                }
                _rows.Write("</c>");
            }
            _rows.Write("</row>");
        }

        /// <summary>What comes before the rows: the columns' widths (and which are hidden), the first row held in view.</summary>
        public static string Head(IReadOnlyList<int> widths, bool freeze, IReadOnlySet<int>? hidden)
        {
            var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
            if (freeze) sb.Append("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
            sb.Append("<cols>");
            for (int i = 0; i < widths.Count; i++) sb.Append($"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{widths[i]}\" customWidth=\"1\"{(hidden?.Contains(i) == true ? " hidden=\"1\"" : "")}/>");
            return sb.Append("</cols><sheetData>").ToString();
        }

        /// <summary>The end of the sheet: written, and what was not written of it said.</summary>
        public void End()
        {
            _rows.Write("</sheetData>");
            if (tablePart) _rows.Write("<tableParts count=\"1\"><tablePart r:id=\"rId1\"/></tableParts>");
            _rows.Write("</worksheet>");
            _rows.Dispose();
            if (Dropped > 0) notes.Add($"'{name}' has {Count + Dropped:N0} rows, more than a sheet holds: the first {Count:N0} are written.");
            if (Cut > 0) notes.Add($"'{name}': {Cut:N0} cell(s) held more text than a cell of Excel holds ({MaxText:N0} characters): each is cut there.");
        }
    }

    /// <summary>
    /// A page's Markdown as rows of rich text, as a reader sees it rendered, not its marks: a heading large and bold
    /// (`#` 18 points, `##` 15, `###` 13, deeper 11), `**bold**`, `*italic*`, `~~struck~~`, `` `code` `` in a font of
    /// one width, a link its text in blue underlined, an item of a list after a bullet (`•`), a quote in italic gray, a
    /// fenced block in the font of one width. A table, `| a | b |`, a cell to a column, its names bold, the line under
    /// them left out; a cell that is a plain number a number. An empty line an empty row. DESIGN.md §11.116.
    /// </summary>
    static partial class Markdown
    {
        const string Body = "Yu Gothic", Mono = "Consolas", Blue = "FF0563C1", Gray = "FF595959";

        // How a run is drawn. (A class: `new Look()` of a record struct is all zeros, a size of 0, not the defaults.)
        sealed record Look(bool Bold = false, bool Italic = false, bool Strike = false, bool Code = false, bool Link = false, double Size = 11, string? Color = null);

        public static IEnumerable<(List<Cell> Cells, List<string> Texts)> Rows(string markdown)
        {
            bool fenced = false, tableHead = false;
            foreach (var line in markdown.Replace("\r\n", "\n").TrimEnd('\n').Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("```") || trimmed.StartsWith("~~~")) { fenced = !fenced; continue; }
                if (fenced) { yield return One(Run(line, new Look(Code: true)), line); continue; }
                if (trimmed.StartsWith('|') && trimmed.EndsWith('|') && trimmed.Length > 1)
                {
                    var parts = TableCell().Split(trimmed[1..^1]).Select(x => x.Trim().Replace("\\|", "|")).ToList();
                    if (parts.All(x => x.Length > 0 && x.Trim(':', '-').Length == 0)) { tableHead = false; continue; }   // |---|---:|
                    // (The names: the first line of a table, the one the line of dashes is under.)
                    bool names = !tableHead;
                    tableHead = true;
                    var cells = parts.Select(p => !names && AsNumber(p) is { } n
                        ? new Cell(null, n.ToString(CultureInfo.InvariantCulture), 0, null)
                        : Cell.Rich(Inline(p, new Look(Bold: names)))).ToList();
                    yield return (cells, parts.Select(PlainText).ToList());
                    continue;
                }
                tableHead = false;
                if (trimmed.Length == 0 || HorizontalRule().IsMatch(trimmed)) { yield return ([], [""]); continue; }
                if (Heading().Match(trimmed) is { Success: true } h)
                {
                    double size = h.Groups[1].Length switch { 1 => 18, 2 => 15, 3 => 13, _ => 11 };
                    yield return One(Inline(h.Groups[2].Value, new Look(Bold: true, Size: size)), h.Groups[2].Value);
                    continue;
                }
                if (trimmed.StartsWith('>'))
                {
                    var quoted = trimmed.TrimStart('>', ' ');
                    yield return One(Inline(quoted, new Look(Italic: true, Color: Gray)), quoted);
                    continue;
                }
                // (An item of a list: its bullet, as deep as it is written.)
                if (Item().Match(line) is { Success: true } item)
                {
                    var lead = new string(' ', item.Groups[1].Length) + (char.IsDigit(item.Groups[2].Value[0]) ? item.Groups[2].Value : "•") + " ";
                    yield return One(Run(lead, new Look()) + Inline(item.Groups[3].Value, new Look()), lead + item.Groups[3].Value);
                    continue;
                }
                yield return One(Inline(line, new Look()), line);
            }
        }

        static (List<Cell>, List<string>) One(string runs, string text) => ([Cell.Rich(runs)], [PlainText(text)]);

        // The text as it is read, without its marks: for the widths of the columns.
        static string PlainText(string text) => Strip().Replace(text, m => m.Groups["text"].Success ? m.Groups["text"].Value : m.Groups["lit"].Value);

        // The runs of a line: its marks read, each part with how it is drawn. Marks nest (`**bold *and italic***`).
        static string Inline(string text, Look look)
        {
            var sb = new StringBuilder();
            int at = 0;
            foreach (Match m in Marks().Matches(text))
            {
                if (m.Index > at) sb.Append(Run(text[at..m.Index], look));
                at = m.Index + m.Length;
                if (m.Groups["lit"].Success) sb.Append(Run(m.Groups["lit"].Value, look));
                else if (m.Groups["code"].Success) sb.Append(Run(m.Groups["code"].Value, look with { Code = true }));
                else if (m.Groups["bold"].Success) sb.Append(Inline(m.Groups["bold"].Value, look with { Bold = true }));
                else if (m.Groups["strike"].Success) sb.Append(Inline(m.Groups["strike"].Value, look with { Strike = true }));
                else if (m.Groups["italic"].Success) sb.Append(Inline(m.Groups["italic"].Value, look with { Italic = true }));
                else if (m.Groups["link"].Success) sb.Append(Inline(m.Groups["link"].Value, look with { Link = true, Color = Blue }));
            }
            if (at < text.Length) sb.Append(Run(text[at..], look));
            return sb.ToString();
        }

        // One run. (The parts of its look in the order Excel reads them: font, bold, italic, struck, color, size, underline.)
        static string Run(string text, Look look)
        {
            if (text.Length == 0) return "";
            var sb = new StringBuilder("<r><rPr>");
            sb.Append($"<rFont val=\"{(look.Code ? Mono : Body)}\"/>");
            if (look.Bold) sb.Append("<b/>");
            if (look.Italic) sb.Append("<i/>");
            if (look.Strike) sb.Append("<strike/>");
            if (look.Color != null) sb.Append($"<color rgb=\"{look.Color}\"/>");
            sb.Append($"<sz val=\"{look.Size.ToString(CultureInfo.InvariantCulture)}\"/>");
            if (look.Link) sb.Append("<u/>");
            return sb.Append($"</rPr><t xml:space=\"preserve\">{Escaped(text)}</t></r>").ToString();
        }

        // A mark of Markdown in a line: what it holds is `bold`, `italic`, …; `lit` a character a backslash keeps as it is.
        const string MarkPattern = @"\\(?<lit>[\\`*_{}\[\]()#+\-.!|~>])|``?(?<code>[^`]+?)``?|\*\*(?<bold>.+?)\*\*|__(?<bold>.+?)__|~~(?<strike>.+?)~~"
            + @"|\*(?<italic>[^*\s](?:[^*]*?[^*\s])?)\*|(?<!\w)_(?<italic>[^_\s](?:[^_]*?[^_\s])?)_(?!\w)|\[(?<link>[^\]]+)\]\([^)\s]+(?:\s+""[^""]*"")?\)";

        [GeneratedRegex(MarkPattern)]
        private static partial Regex Marks();

        // (As Marks, all that a mark holds being its text: `text`, `lit`.)
        [GeneratedRegex(@"\\(?<lit>[\\`*_{}\[\]()#+\-.!|~>])|``?(?<text>[^`]+?)``?|\*\*(?<text>.+?)\*\*|__(?<text>.+?)__|~~(?<text>.+?)~~|\*(?<text>[^*\s](?:[^*]*?[^*\s])?)\*|(?<!\w)_(?<text>[^_\s](?:[^_]*?[^_\s])?)_(?!\w)|\[(?<text>[^\]]+)\]\([^)\s]+(?:\s+""[^""]*"")?\)")]
        private static partial Regex Strip();

        [GeneratedRegex(@"^(#{1,6})\s+(.*?)\s*#*$")]
        private static partial Regex Heading();

        [GeneratedRegex(@"^(\s*)([-*+]|\d+[.)])\s+(.*)$")]
        private static partial Regex Item();

        [GeneratedRegex(@"^(?:-{3,}|\*{3,}|_{3,})$")]
        private static partial Regex HorizontalRule();

        [GeneratedRegex(@"(?<!\\)\|")]
        private static partial Regex TableCell();
    }

    /// <summary>A1, B1, … Z1, AA1: the letters of a column counted from 1.</summary>
    // Text as XML holds it. A character XML cannot hold (the ESC of a log's colours, NUL, other controls) is written as
    // Excel writes it, _xHHHH_, which Excel reads back as the character; text that says _xHHHH_ itself has its _ so
    // written (_x005F_), so that it is read as it was. (Escaped as before, they made the XML wrong, and Excel "repaired"
    // the file by dropping what it could not read.)
    internal static string Escaped(string s)
    {
        if (!s.AsSpan().ContainsAny(ToEscape)) return s;
        var sb = new StringBuilder(s.Length + 16);
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            if (ch == '_' && i + 6 < s.Length && s[i + 1] == 'x' && s[i + 6] == '_' && s.AsSpan(i + 2, 4).ContainsAnyExcept(HexDigits) == false)
                sb.Append("_x005F_");
            else if (ch is '\t' or '\n' or '\r' || ch >= 0x20 && ch is not ('￾' or '￿')) sb.Append(ch switch
            {
                '&' => "&amp;", '<' => "&lt;", '>' => "&gt;", '"' => "&quot;", '\'' => "&apos;",
                _ => ch.ToString(),
            });
            else sb.Append($"_x{(int)ch:X4}_");
        }
        return sb.ToString();
    }

    // (What a text may hold that is not written as it is; most hold none of it.)
    static readonly System.Buffers.SearchValues<char> ToEscape =
        System.Buffers.SearchValues.Create([.. Enumerable.Range(0, 0x20).Select(i => (char)i), '&', '<', '>', '"', '\'', '_', '￾', '￿']);

    static readonly System.Buffers.SearchValues<char> HexDigits = System.Buffers.SearchValues.Create("0123456789ABCDEFabcdef");

    internal static string ColumnName(int column)
    {
        var name = "";
        for (; column > 0; column = (column - 1) / 26) name = (char)('A' + (column - 1) % 26) + name;
        return name;
    }

    static string TableXml(int id, string name, TableData t, int dataRows, bool totals, Func<string, string> columnName)
    {
        string last = ColumnName(t.Columns.Count);
        int end = 1 + dataRows + (totals ? 1 : 0);
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append($"<table xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" id=\"{id}\" name=\"{Escaped(name)}\" displayName=\"{Escaped(name)}\" ref=\"A1:{last}{end}\"");
        sb.Append(totals ? " totalsRowCount=\"1\">" : " totalsRowShown=\"0\">");
        sb.Append($"<autoFilter ref=\"A1:{last}{1 + dataRows}\"/><tableColumns count=\"{t.Columns.Count}\">");
        for (int c = 0; c < t.Columns.Count; c++)
        {
            var column = t.Columns[c];
            sb.Append($"<tableColumn id=\"{c + 1}\" name=\"{Escaped(columnName(column.Name))}\"");
            if (totals && t.Totals.ContainsKey(column.Name)) sb.Append(" totalsRowFunction=\"sum\"");
            else if (totals && c == 0) sb.Append(" totalsRowLabel=\"total\"");
            sb.Append("/>");
        }
        return sb.Append("</tableColumns><tableStyleInfo name=\"TableStyleLight9\" showFirstColumn=\"0\" showLastColumn=\"0\" showRowStripes=\"1\" showColumnStripes=\"0\"/></table>").ToString();
    }

    // ---- styles ----

    // Cell formats, each number format once. 0 is the plain cell, 1 the bold one for headers.
    sealed class Styles
    {
        public const int Header = 1;
        readonly List<(string? Format, bool Bold)> _formats = [(null, false), (null, true)];

        public int For(string? format) => Index(format, false);
        public int Bold(int style) => Index(_formats[style].Format, true);

        int Index(string? format, bool bold)
        {
            int at = _formats.IndexOf((format, bold));
            if (at >= 0) return at;
            _formats.Add((format, bold));
            return _formats.Count - 1;
        }

        public string Xml()
        {
            var custom = _formats.Select(f => f.Format).OfType<string>().Distinct().ToList();
            var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            if (custom.Count > 0)
            {
                sb.Append($"<numFmts count=\"{custom.Count}\">");
                for (int i = 0; i < custom.Count; i++) sb.Append($"<numFmt numFmtId=\"{164 + i}\" formatCode=\"{Escaped(custom[i])}\"/>");
                sb.Append("</numFmts>");
            }
            sb.Append("<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Yu Gothic\"/></font><font><b/><sz val=\"11\"/><name val=\"Yu Gothic\"/></font></fonts>");
            sb.Append("<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>");
            sb.Append("<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>");
            sb.Append("<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>");
            sb.Append($"<cellXfs count=\"{_formats.Count}\">");
            foreach (var (format, bold) in _formats)
            {
                int id = format == null ? 0 : 164 + custom.IndexOf(format);
                sb.Append($"<xf numFmtId=\"{id}\" fontId=\"{(bold ? 1 : 0)}\" fillId=\"0\" borderId=\"0\" xfId=\"0\"{(format == null ? "" : " applyNumberFormat=\"1\"")}{(bold ? " applyFont=\"1\"" : "")}/>");
            }
            return sb.Append("</cellXfs></styleSheet>").ToString();
        }
    }

    // ---- the file ----

    // The file as it is written: a sheet at a time, straight into the zip (an entry of a ZipArchive is written out as it is
    // given it, not held), then the parts that name them. Into the stream Exported.Write gives it: written beside the
    // file, then put in its place. DESIGN.md §11.208.
    sealed class Book(Stream file, List<string> notes) : IDisposable
    {
        const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";
        const string Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

        readonly ZipArchive _zip = new(file, ZipArchiveMode.Create, leaveOpen: true);
        readonly List<string> _sheets = [];
        int _tables;
        StreamWriter? _open;

        StreamWriter Part(string name)
        {
            // (One entry of a zip being made is open at a time: the sheet before is ended first.)
            if (_open != null) throw new InvalidOperationException("a sheet of the workbook was not ended");
            return new StreamWriter(_zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false), 1 << 16);
        }

        void Part(string name, string xml)
        {
            using var writer = Part(name);
            writer.Write(xml);
        }

        /// <summary>A sheet, the next: its rows are written as they are given (Sheet.Row), until Sheet.End.</summary>
        public Sheet Open(string name, IReadOnlyList<int> widths, bool tablePart, bool freeze, IReadOnlySet<int>? hidden = null)
        {
            var writer = Part($"xl/worksheets/sheet{_sheets.Count + 1}.xml");
            _sheets.Add(name);
            writer.Write(Sheet.Head(widths, freeze, hidden));
            _open = writer;
            return new Sheet(new Ending(writer, () => _open = null), notes, name, tablePart);
        }

        /// <summary>The table of the sheet last written: its part, by its number, and what ties it to the sheet.</summary>
        public void Table(Func<int, string> xml)
        {
            _tables++;
            Part($"xl/tables/table{_tables}.xml", xml(_tables));
            Part($"xl/worksheets/_rels/sheet{_sheets.Count}.xml.rels", Head + $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{Rel}/table\" Target=\"../tables/table{_tables}.xml\"/></Relationships>");
        }

        /// <summary>What names the sheets and the tables, the names of the values, and the styles the cells used.</summary>
        public void Finish(List<(string Name, string Refers)> defined, Styles styles)
        {
            var types = new StringBuilder(Head + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            types.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            types.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            types.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            var book = new StringBuilder(Head + $"<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"{Rel}\"><sheets>");
            var rels = new StringBuilder(Head + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 0; i < _sheets.Count; i++)
            {
                int n = i + 1;
                types.Append($"<Override PartName=\"/xl/worksheets/sheet{n}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
                book.Append($"<sheet name=\"{Escaped(_sheets[i])}\" sheetId=\"{n}\" r:id=\"rId{n}\"/>");
                rels.Append($"<Relationship Id=\"rId{n}\" Type=\"{Rel}/worksheet\" Target=\"worksheets/sheet{n}.xml\"/>");
            }
            for (int t = 1; t <= _tables; t++)
                types.Append($"<Override PartName=\"/xl/tables/table{t}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml\"/>");
            book.Append("</sheets>");
            if (defined.Count > 0)
            {
                book.Append("<definedNames>");
                foreach (var (name, refers) in defined) book.Append($"<definedName name=\"{Escaped(name)}\">{Escaped(refers)}</definedName>");
                book.Append("</definedNames>");
            }
            // Excel calculates every formula when it opens the file: what the book calculated is only what a viewer shows.
            book.Append("<calcPr fullCalcOnLoad=\"1\"/></workbook>");
            rels.Append($"<Relationship Id=\"rId{_sheets.Count + 1}\" Type=\"{Rel}/styles\" Target=\"styles.xml\"/></Relationships>");

            Part("[Content_Types].xml", types.Append("</Types>").ToString());
            Part("_rels/.rels", Head + $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{Rel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Part("xl/workbook.xml", book.ToString());
            Part("xl/_rels/workbook.xml.rels", rels.ToString());
            Part("xl/styles.xml", styles.Xml());
        }

        public void Dispose()
        {
            if (_open == null) { _zip.Dispose(); return; }
            // (Given up on half way, a sheet still open: closed so that the zip closes, though nothing of it is kept, and
            // what went wrong is what is said.)
            try { _open.Dispose(); _zip.Dispose(); }
            catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException) { }
        }

        // The writer of a sheet, which says when it is closed: the next entry may then be opened.
        sealed class Ending(StreamWriter writer, Action ended) : TextWriter
        {
            public override Encoding Encoding => writer.Encoding;
            public override void Write(char value) => writer.Write(value);
            public override void Write(string? value) => writer.Write(value);
            protected override void Dispose(bool disposing)
            {
                if (disposing) { writer.Dispose(); ended(); }
                base.Dispose(disposing);
            }
        }
    }

}
