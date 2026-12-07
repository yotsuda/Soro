namespace Soro.Syntax;

/// <summary>
/// Reads a book line by line: a keyword starts each line, and lines indented under `book` or
/// `table` belong to it. A line that cannot be read becomes a diagnostic and the next line goes on.
/// </summary>
public static class BookParser
{
    static readonly object Unread = new();

    public static BookDecl Parse(string text, List<Diagnostic> diagnostics)
    {
        var book = new BookDecl();
        object? current = null;
        ColDecl? lastCol = null;
        var lines = text.Replace("\r\n", "\n").Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            int line = i + 1;
            // A text: the lines from one that starts with ```md to one that starts with ```. Nothing between them is
            // read as the book (a `//` there is two slashes). At the margin it is the book's; indented, the block's it is under.
            if (lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                int fence = lines[i].Length - lines[i].TrimStart().Length;
                // It is closed by a line of as many backticks as opened it, or more. A line that starts with fewer is of the
                // text: a fence in the Markdown itself (```lily# … ``` in a text opened with ````md).
                int ticks = Ticks(lines[i]);
                int close = i + 1;
                while (close < lines.Length && Ticks(lines[close]) < ticks) close++;
                try
                {
                    var written = Fence(lines, i, close, fence);
                    if (fence == 0) { book.Texts.Add(written); current = null; lastCol = null; }
                    else if (current is TableDecl under) under.Texts.Add(written);
                    else if (current is ViewDecl viewUnder) viewUnder.Texts.Add(written);
                    else if (current is ChartDecl chartUnder) chartUnder.Texts.Add(written);
                    else if (current is PageDecl pageUnder) pageUnder.Texts.Add(written);
                    else if (current is BookDecl) book.Texts.Add(written);
                    else if (current != Unread) throw new SyntaxException("this text is indented, but the line above takes nothing under it: write it at the margin for the book, or under a table, a pivot, a view, a chart or a page");
                }
                catch (SyntaxException ex)
                {
                    diagnostics.Add(new Diagnostic("SR110", Severity.Error, ex.Message, line));
                }
                i = Math.Min(close, lines.Length - 1);
                continue;
            }
            var raw = StripComment(lines[i]).TrimEnd();
            if (raw.Trim().Length == 0) continue;

            int indent = 0;
            while (indent < raw.Length && raw[indent] == ' ') indent++;
            if (raw[indent] is '\t' or '　')
            {
                diagnostics.Add(new Diagnostic("SR101", Severity.Error, "indent with two half-width spaces, not a tab or a full-width space", line));
                continue;
            }

            var body = raw[indent..];
            string keyword, rest;
            if (body == "-" || body.StartsWith("- "))
            {
                keyword = "-";
                rest = body.Length > 1 ? body[2..].Trim() : "";
            }
            else
            {
                int space = body.IndexOf(' ');
                keyword = space < 0 ? body : body[..space];
                rest = space < 0 ? "" : body[(space + 1)..].Trim();
            }

            try
            {
                if (indent == 0)
                {
                    // If this line cannot be read, the lines under it belong to nothing: they are
                    // skipped, so one mistake is one finding and they do not land in the table above.
                    lastCol = null;
                    current = Unread;
                    current = Top(book, keyword, rest, line);
                }
                else if (current == Unread)
                {
                }
                else if (current is BookDecl)
                {
                    if (keyword != "note") throw new SyntaxException($"unknown keyword '{keyword}' under book (only: note)");
                    book.Note = rest;
                }
                else if (current is TableDecl table)
                {
                    lastCol = Child(table, keyword, rest, line, indent, lastCol);
                }
                else if (current is PageDecl page)
                {
                    if (keyword != "note") throw new SyntaxException($"unknown keyword '{keyword}' under page: a page is text, written between a line ```md and a line ``` (and `note`)");
                    page.Note = rest;
                }
                else if (current is ViewDecl view)
                {
                    switch (keyword)
                    {
                        case "across":
                            if (view.Across != null) throw new SyntaxException("a view goes across one column: write `across` once, with one name");
                            view.Across = RequireColumn(rest);
                            break;
                        case "show": view.Show.AddRange(Names(rest)); break;
                        case "note": view.Note = rest; break;
                        case "stripes":
                            if (!TableDecl.Shades.Contains(rest.Trim())) throw new SyntaxException($"'{rest.Trim()}' is not a shade of stripes: write one of {string.Join(", ", TableDecl.Shades)}");
                            view.Stripes = rest.Trim();
                            break;
                        default: throw new SyntaxException($"unknown keyword '{keyword}' under view (across, show, stripes, note)");
                    }
                }
                else if (current is ChartDecl chart)
                {
                    switch (keyword)
                    {
                        // (The same lines under every kind of chart: what it is drawn of, along what, split by what.)
                        case "y": chart.Values.AddRange(Names(rest)); break;
                        case "by":
                            if (chart.By != null) throw new SyntaxException("a chart is split by one column: write `by` once, with one name");
                            chart.By = RequireColumn(rest);
                            break;
                        case "x":
                            if (chart.X != null) throw new SyntaxException("a chart has one column along the bottom: write `x` once, with one name");
                            chart.X = RequireColumn(rest);
                            break;
                        case "note": chart.Note = rest; break;
                        case "colors": chart.Colors = ChartLooks.Named("colors", rest); break;
                        case "style": chart.Style = ChartLooks.Named("style", rest); break;
                        default: throw new SyntaxException($"unknown keyword '{keyword}' under chart (x, y, by, colors, style, note)");
                    }
                }
                else if (current is ScenarioDecl scenario)
                {
                    Given(body, line, scenario.Sets, scenario.Rows);
                }
                else if (current is TestDecl test)
                {
                    // `given` and `expect`, each with its lines further in (or one after it on the line).
                    if (keyword is "given" or "expect" && indent <= 2)
                    {
                        test.Part = keyword;
                        if (rest.Length > 0) { if (keyword == "given") Given(rest, line, test.Given, test.Rows); else test.Expect.Add(SolveCondition.Read(rest, line)); }
                    }
                    else if (indent > 2 && test.Part == "given") Given(body, line, test.Given, test.Rows);
                    else if (indent > 2 && test.Part == "expect") test.Expect.Add(SolveCondition.Read(body, line));
                    else throw new SyntaxException("under a test: `given` (values, one a line under it: NAME = NUMBER) and `expect` (what must hold then, one a line under it: A = B)");
                }
                else if (current is SolveDecl solve)
                {
                    // (Under `subject to`, further in: its conditions, one a line.)
                    if (solve.Subject && indent > 2) solve.Conditions.Add(SolveCondition.Read(body, line));
                    else
                    {
                        solve.Subject = false;
                        switch (keyword)
                        {
                            case "vary":
                                // (`NAME : int`: a value that is a whole number.)
                                foreach (var part in rest.Split(','))
                                {
                                    var said = part.Split(':');
                                    if (said.Length > 2 || (said.Length == 2 && said[1].Trim() != "int")) throw new SyntaxException($"after a value that is varied, only `: int` may stand (a whole number): {part.Trim()}");
                                    string varied = RequireColumn(said[0].Trim());
                                    solve.Vary.Add(varied);
                                    if (said.Length == 2) solve.Whole.Add(varied);
                                }
                                break;
                            case "maximize" or "minimize":
                                if (solve.Sense != null) throw new SyntaxException("one thing is made as large or as small as it can be: write `maximize` or `minimize` once");
                                if (rest.Length == 0) throw new SyntaxException($"write what is to be {(keyword == "maximize" ? "as large" : "as small")} as it can be: {keyword} FORMULA");
                                ExprParser.Parse(rest);
                                (solve.Sense, solve.Objective, solve.ObjectiveLine) = (keyword, rest, line);
                                break;
                            case "subject":
                                if (rest != "to" && !rest.StartsWith("to ", StringComparison.Ordinal)) throw new SyntaxException("write `subject to`, and the conditions under it, one a line (or one after it on the line)");
                                solve.Subject = true;
                                if (rest.Length > 2) solve.Conditions.Add(SolveCondition.Read(rest[3..].Trim(), line));
                                break;
                            default: throw new SyntaxException($"unknown keyword '{keyword}' under solve (vary, maximize, minimize, subject to)");
                        }
                    }
                }
                else
                {
                    throw new SyntaxException("this line is indented, but the line above takes nothing under it");
                }
            }
            catch (SyntaxException ex)
            {
                diagnostics.Add(new Diagnostic("SR110", Severity.Error, ex.Message, line));
            }
        }
        return book;
    }

    // A line of what a scenario or a test is given: a value (`NAME = NUMBER`), the rows of a table (`TABLE: COLUMN, …`),
    // or one of those rows (`- a, b`, under such a line).
    static void Given(string body, int line, List<ValueSet> values, List<RowsSet> rows)
    {
        if (body == "-" || body.StartsWith("- ", StringComparison.Ordinal))
        {
            if (rows.Count == 0) throw new SyntaxException("a row (`- a, b`) stands under the table it is of: write `TABLE: COLUMN, COLUMN` first");
            var parsed = Csv.Parse(body.Length > 1 ? body[2..] : "");
            rows[^1].Rows.Add((parsed.Count == 0 ? [] : [.. parsed[0].Select(f => f.Trim())], line));
        }
        else if (RowsSet.Read(body, line) is { } table) rows.Add(table);
        else values.Add(ValueSet.Read(body, line));
    }

    static object? Top(BookDecl book, string keyword, string rest, int line)
    {
        switch (keyword)
        {
            case "book":
                book.Title = rest;
                return book;

            // What the charts of the book are drawn in, and how: each chart may say its own under it.
            case "colors":
                book.Colors = ChartLooks.Named("colors", rest);
                return null;
            case "readonly":
                if (rest.Length > 0) throw new SyntaxException("`readonly` stands alone: at the margin for every table of the book, under a table for that one");
                book.ReadOnly = true;
                return null;
            case "mark":
            {
                // At the margin: rows of files, named by the file and the line (`mark at web.log:120, db.csv:3`).
                const string how = "at the margin a mark names rows of files: mark at FILE:LINE, FILE:LINE (a mark by a condition stands under its table: mark CONDITION)";
                if (rest != "at" && !rest.StartsWith("at ", StringComparison.Ordinal)) throw new SyntaxException(how);
                var named = SplitOutside(rest[2..], ',').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
                if (named.Count == 0 || named.Any(one => !System.Text.RegularExpressions.Regex.IsMatch(one, @":\d+$"))) throw new SyntaxException(how);
                book.Marks.Add(new MarkDecl(null, named, line));
                return null;
            }
            case "style":
                book.Style = ChartLooks.Named("style", rest);
                return null;

            case "value":
            {
                int eq = rest.IndexOf('=');
                if (eq < 0) throw new SyntaxException("write: value NAME = EXPRESSION");
                var name = RequireName(rest[..eq].Trim());
                book.Values.Add(new ValueDecl(name, ExprParser.Parse(rest[(eq + 1)..].Trim()), line));
                return null;
            }

            case "table":
            {
                int space = rest.IndexOf(' ');
                var table = new TableDecl(RequireName(space < 0 ? rest : rest[..space]), line);
                var tail = space < 0 ? "" : rest[(space + 1)..].Trim();
                if (tail.Length > 0)
                {
                    if (!tail.StartsWith("from ")) throw new SyntaxException("write: table NAME, table NAME from FILE.csv, or table NAME from TABLE");
                    // (A name in quotes is as written: a path with spaces, or one that starts with a drive, C:/Logs/**/*.log.)
                    static string Unquoted(string s) => s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;
                    var source = Unquoted(tail[5..].Trim());
                    // A file by its ending: .csv, or .tsv and .tab (tabs between the fields), or rows of JSON (.jsonl, .ndjson,
                    // .json, .log: see JsonRows), or columns at fixed places (.txt, .dat, .prn, or any of these with `widths`
                    // under the table: see FixedRows). Anything else names a table.
                    // Several files, with commas between (`from A.csv, B.csv`): read as one table, one after another.
                    string[] endings = [.. new[] { ".csv", ".tsv", ".tab", ".txt", ".dat", ".prn" }.Concat(JsonRows.Endings)];
                    bool IsFile(string name) => endings.Any(end => name.EndsWith(end, StringComparison.OrdinalIgnoreCase));
                    // Several sources of different shapes, each with a name (`from web.log as web, db.csv as db`): put one
                    // under another, with the columns the table says for each (`col 時刻 = web.timestamp, db.日時`).
                    var named = SplitOutside(source, ',').Select(p => p.Trim()).ToList();
                    if (named.Any(p => (" " + p + " ").Contains(" as ", StringComparison.Ordinal)))
                    {
                        const string how = "write: table NAME from FILE as NAME, FILE as NAME (a file or a table, each with a name of its own)";
                        foreach (var one in named)
                        {
                            int at = (" " + one).LastIndexOf(" as ", StringComparison.Ordinal);
                            if (at < 0) throw new SyntaxException($"'{one}' has no name: {how}");
                            string what = Unquoted(one[..Math.Max(at, 0)].Trim()), alias = one[(at + 3)..].Trim();
                            if (what.Length == 0) throw new SyntaxException(how);
                            if (!IsFile(what)) RequireName(what);
                            if (table.Parts.Any(p => p.Alias == alias)) throw new SyntaxException($"'{alias}' names two sources: each has a name of its own");
                            table.Parts.Add(new PartDecl(what, RequireName(alias), IsFile(what), line));
                        }
                    }
                    // (Which files there are is found when the book is calculated: a part that is none is said there.)
                    else if (IsFile(source)) table.SourceFile = source;
                    else table.SourceTable = RequireName(source);
                }
                book.Tables.Add(table);
                return table;
            }

            case "pivot":
            {
                var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 3 || parts[1] != "from") throw new SyntaxException("write: pivot NAME from TABLE");
                var pivot = new TableDecl(RequireName(parts[0]), line) { IsPivot = true, SourceTable = RequireName(parts[2]) };
                book.Tables.Add(pivot);
                return pivot;
            }

            case "check":
                book.Checks.Add(Check(rest, line));
                return null;

            case "scenario":
            {
                // scenario NAME: the book with other values, see ScenarioDecl.
                var scenario = new ScenarioDecl(RequireName(rest), line);
                book.Scenarios.Add(scenario);
                return scenario;
            }

            case "test":
            {
                // test TITLE: what the book must come to with given values, see TestDecl. (Its title is words: it is not named elsewhere.)
                if (rest.Length == 0) throw new SyntaxException("a test says what it tests: write `test WORDS`, and `given` and `expect` under it");
                var test = new TestDecl(rest, line);
                book.Tests.Add(test);
                return test;
            }

            case "solve":
            {
                // solve NAME: values to find, see SolveDecl.
                var solve = new SolveDecl(RequireName(rest), line);
                book.Solves.Add(solve);
                return solve;
            }

            case "page":
            {
                // page NAME: a tab of text alone.
                var page = new PageDecl(RequireName(rest), line);
                book.Pages.Add(page);
                return page;
            }

            case "view":
            {
                var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 3 || parts[1] != "from") throw new SyntaxException("write: view NAME from TABLE, and under it `across COLUMN` and `show COLUMN, …`");
                var view = new ViewDecl(RequireName(parts[0]), RequireName(parts[2]), line);
                book.Views.Add(view);
                return view;
            }

            // chart/KIND NAME from TABLE: the kind is said with the word, so that a reader sees at once what is drawn,
            // and the lines under it are the same for every kind (x, y, by).
            case { } said when said == "chart" || said.StartsWith("chart/", StringComparison.Ordinal):
            {
                string kinds = string.Join(", ", ChartDecl.Kinds.Select(k => "chart/" + k));
                string kind = said.Length > 6 ? said[6..] : "";
                if (kind.Length == 0) throw new SyntaxException($"a chart says what kind it is: write {ChartDecl.Kinds.Select(k => "chart/" + k).First()} NAME from TABLE (the kinds: {kinds})");
                if (!ChartDecl.Kinds.Contains(kind)) throw new SyntaxException($"'{kind}' is not a kind of chart: write one of {kinds}");
                var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 3 || parts[1] != "from") throw new SyntaxException($"write: chart/{kind} NAME from TABLE, and under it `y COLUMN, …` (the numbers it draws)");
                var chart = new ChartDecl(RequireName(parts[0]), RequireName(parts[2]), line) { Kind = kind };
                book.Charts.Add(chart);
                return chart;
            }

            default:
                throw new SyntaxException($"unknown keyword '{keyword}' (at the left edge: book, value, table, pivot, check, view, chart, page, solve, scenario, test, colors, style)");
        }
    }

    static ColDecl? Child(TableDecl table, string keyword, string rest, int line, int indent, ColDecl? lastCol)
    {
        const string pivotWords = "rows, cols, cell, col, total, check, note";
        const string tableWords = "key, col, total, check, note, names, widths, pattern, readonly, mark, or a row starting with '- '";
        if (table.IsPivot && keyword is "key" or "-")
            throw new SyntaxException($"a pivot takes its rows and its key from `rows` (under pivot: {pivotWords})");
        if (!table.IsPivot && keyword is "rows" or "cols" or "cell")
            throw new SyntaxException($"'{keyword}' belongs under pivot (under table: {tableWords})");

        switch (keyword)
        {
            case "rows":
                table.PivotRows.AddRange(Names(rest));
                return null;

            case "cols":
                if (table.PivotCols != null) throw new SyntaxException("a pivot spreads one column: write `cols` once, with one name");
                table.PivotCols = RequireColumn(rest);
                return null;

            case "cell":
                if (table.Cell != null) throw new SyntaxException("a pivot has one `cell`; more values per row are columns: col NAME = …");
                table.Cell = Col("cell = " + rest, line);
                return null;

            case "key":
                table.Keys.AddRange(Names(rest));
                return null;

            case "widths":
            {
                // widths 8, 12, 20: a file of columns at fixed places, each this wide (the last takes what is left of the line).
                const string how = "write: widths 8, 12, 20 (how wide each column of the file is, in places of the line; a kanji takes two)";
                if (table.SourceFile == null) throw new SyntaxException("`widths` says where the columns of a file are: it stands under `table NAME from FILE`");
                if (table.Widths != null) throw new SyntaxException("`widths` is said once for a table");
                var widths = new List<int>();
                foreach (var part in rest.Split(','))
                {
                    if (!int.TryParse(part.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int width) || width <= 0) throw new SyntaxException(how);
                    widths.Add(width);
                }
                table.Widths = widths;
                return null;
            }

            case "names":
                if (table.SourceFile == null) throw new SyntaxException("`names` names the columns of a file whose first line does not: it stands under `table NAME from FILE`");
                if (table.ColumnNames != null) throw new SyntaxException("`names` is said once for a table");
                table.ColumnNames = [.. Names(rest)];
                return null;

            case "col":
            {
                var col = Col(rest, line, table.Parts.Count);
                table.Cols.Add(col);
                return col;
            }

            case "total":
                foreach (var total in Names(rest))
                {
                    table.Totals.Add(total);
                    table.TotalLines[total] = line;
                }
                return null;

            case "join" or "left" or "full":
            {
                // join TABLE [as NAME] [on COLUMN | COLUMN = COLUMN, …]; `left join`, `full join` keep the rows that have none.
                const string how = "write: join TABLE on COLUMN, or join TABLE on COLUMN = COLUMN_OF_TABLE (also `left join`, `full join`, and `join TABLE as NAME`)";
                if (table.IsPivot) throw new SyntaxException("a pivot is made from one table: make a table with the join (`table NAME from TABLE`, `join …` under it), and the pivot from it");
                var text = rest;
                if (keyword != "join")
                {
                    if (text != "join" && !text.StartsWith("join ", StringComparison.Ordinal)) throw new SyntaxException($"after `{keyword}` comes `join`. {how}");
                    text = text[4..].Trim();
                }
                int on = (" " + text + " ").IndexOf(" on ", StringComparison.Ordinal);
                var named = (on < 0 ? text : text[..on]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (named.Length is not (1 or 3) || named.Length == 3 && named[1] != "as") throw new SyntaxException(how);
                var pairs = new List<(string, string, bool)>();
                if (on >= 0)
                {
                    foreach (var part in text[Math.Min(on + 2, text.Length)..].Split(','))
                    {
                        var sides = part.Split('=');
                        if (sides.Length > 2 || sides.Any(s => s.Trim().Length == 0)) throw new SyntaxException(how);
                        pairs.Add(sides.Length == 1 ? (RequireColumn(sides[0].Trim()), RequireColumn(sides[0].Trim()), true) : (RequireColumn(sides[0].Trim()), RequireName(sides[1].Trim()), false));
                    }
                }
                table.Joins.Add(new JoinDecl(RequireName(named[0]), RequireName(named[^1]), keyword == "join" ? "inner" : keyword, pairs, line));
                return null;
            }

            case "where":
                if (table.Where != null) throw new SyntaxException("a table has one `where`: join the conditions with `and`");
                table.Where = ExprParser.Parse(rest);
                table.WhereLine = line;
                return null;

            case "sort":
                foreach (var part in rest.Split(',').Select(p => p.Trim()))
                {
                    var words = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (words.Length is 0 or > 2 || words.Length == 2 && words[1] is not ("asc" or "desc"))
                        throw new SyntaxException($"write: sort COLUMN, COLUMN desc ('{part}' is not a column, with `desc` for the largest first)");
                    table.Sort.Add((RequireColumn(words[0]), words.Length == 2 && words[1] == "desc"));
                }
                table.SortLine = line;
                return null;

            case "mask":
                // `mask secrets`, `mask token, password`: kept out of what is shown (the report, the answers, the preview).
                foreach (var part in rest.Split(',').Select(p => p.Trim()))
                {
                    if (part.Length == 0) throw new SyntaxException("write: mask secrets (what looks like a secret in any cell), or mask COLUMN, COLUMN (those columns whole)");
                    if (part == "secrets") table.MaskSecrets = true;
                    else table.Masked.Add(RequireColumn(part));
                }
                return null;

            case "top":
                if (!int.TryParse(rest.Trim(), out var top) || top < 1) throw new SyntaxException($"write: top N, how many rows to keep (`top 20`); '{rest.Trim()}' is not a number of rows");
                table.Top = top;
                table.TopLine = line;
                return null;

            case "stripes":
                if (table.IsPivot) throw new SyntaxException("a pivot has no stripes: its bands are its groups");
                if (!TableDecl.Shades.Contains(rest.Trim())) throw new SyntaxException($"'{rest.Trim()}' is not a shade of stripes: write one of {string.Join(", ", TableDecl.Shades)}");
                table.Stripes = rest.Trim();
                return null;

            case "mark":
            {
                if (table.IsPivot) throw new SyntaxException("a pivot's rows stand for many: mark rows of the table it is made from");
                if (rest == "at" || rest.StartsWith("at ", StringComparison.Ordinal))
                {
                    // Rows that are named by their key: `mark at "設計"`. (A row of a file is named by the file and the line,
                    // and at the margin of the book: it is that row in every table that reads the file, so it is said
                    // once, of no table.)
                    var named = SplitOutside(rest[2..], ',').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
                    if (named.Count == 0) throw new SyntaxException("write: mark at \"KEY\", or mark CONDITION (a row of a file is marked at the margin of the book: mark at FILE:LINE)");
                    foreach (var one in named)
                    {
                        if (System.Text.RegularExpressions.Regex.IsMatch(one, @":\d+$") && one[0] != '"')
                            throw new SyntaxException($"'{one}' is a row of a file: it is marked at the margin of the book, not under a table (it is that row in every table that reads the file). Write `mark at {one}` on a line of its own, set at the margin");
                        if (!(one.Length >= 2 && one[0] == '"' && one[^1] == '"'))
                            throw new SyntaxException($"'{one}' names no row: under a table a row is named by its key in quotes (\"設計\")");
                    }
                    table.Marks.Add(new MarkDecl(null, named, line));
                }
                else
                {
                    if (rest.Length == 0) throw new SyntaxException("write: mark CONDITION (mark 内容 has \"timeout\"), or mark at \"KEY\"");
                    table.Marks.Add(new MarkDecl(ExprParser.Parse(rest), [], line));
                }
                return null;
            }

            case "pattern":
            {
                // `pattern "REGEX"`: each line of a text file read by a regular expression, its named groups the columns.
                if (table.SourceFile == null) throw new SyntaxException("`pattern` says how the lines of a text file are read: it stands under `table NAME from FILE.log`");
                if (table.Pattern != null) throw new SyntaxException("`pattern` is said once for a table");
                if (table.Widths != null) throw new SyntaxException("a file is read by `widths` or by `pattern`, not both");
                var text = rest.Trim();
                if (text.Length < 2 || text[0] != '"' || text[^1] != '"') throw new SyntaxException("write the pattern in quotes: pattern \"(?<時刻>\\S+ \\S+) \\[(?<重さ>\\w+)\\] (?<内容>.*)\"");
                table.Pattern = PatternRows.Check(text[1..^1]);
                return null;
            }

            case "lines":
            {
                // `lines "REGEX"`: the lines of a text that are read at all (a log whose lines of time are wanted, not the
                // bodies of the answers between them).
                if (table.SourceFile == null) throw new SyntaxException("`lines` says which lines of a text file are read: it stands under `table NAME from FILE.log`, with `pattern`");
                if (table.Lines != null) throw new SyntaxException("`lines` is said once for a table");
                var text = rest.Trim();
                if (text.Length < 2 || text[0] != '"' || text[^1] != '"') throw new SyntaxException("write the lines to read as a pattern in quotes: lines \"^\\d\\d:\\d\\d\"");
                try { _ = new System.Text.RegularExpressions.Regex(text[1..^1]); }
                catch (ArgumentException e) { throw new SyntaxException($"the pattern of `lines` cannot be read: {e.Message}"); }
                table.Lines = text[1..^1];
                return null;
            }

            case "readonly":
                if (table.IsPivot) throw new SyntaxException("a pivot is calculated: nothing is typed into it, with or without `readonly`");
                if (rest.Length > 0) throw new SyntaxException("`readonly` stands alone: at the margin for every table of the book, under a table for that one");
                table.ReadOnly = true;
                return null;

            case "hide":
                table.Hide.AddRange(rest.Split(',').Select(n => n.Trim()).Select(n => n.Contains('*') && !n.Any(char.IsWhiteSpace) ? n : RequireColumn(n)));
                table.HideLine = line;
                return null;

            case "show":
                // A name, or a pattern: * stands for any letters (金*: every column whose name starts with 金; * alone: all the others).
                table.Show.AddRange(rest.Split(',').Select(n => n.Trim()).Select(n => n.Contains('*') && !n.Any(char.IsWhiteSpace) ? n : RequireColumn(n)));
                table.ShowLine = line;
                return null;

            case "check":
                table.Checks.Add(Check(rest, line));
                return null;

            case "note":
                if (indent >= 4 && lastCol != null) { lastCol.Note = rest; return lastCol; }
                table.Note = rest;
                return null;

            case "-":
            {
                var parsed = Csv.Parse(rest);
                string[] fields = parsed.Count == 0 ? [] : [.. parsed[0].Select(f => f.Trim())];
                table.Rows.Add((fields, line));
                return null;
            }

            default:
                throw new SyntaxException($"unknown keyword '{keyword}' under {(table.IsPivot ? $"pivot ({pivotWords})" : $"table ({tableWords})")}");
        }
    }

    // col NAME | col NAME : TYPE | col NAME = EXPRESSION | col NAME = EXPRESSION : TYPE
    // The parts of a text between a sign, where the sign stands outside quotes, parentheses and brackets.
    static List<string> SplitOutside(string text, char sign)
    {
        var parts = new List<string>();
        int depth = 0, from = 0;
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch == '"') quoted = !quoted;
            else if (quoted) continue;
            else if (ch is '(' or '[') depth++;
            else if (ch is ')' or ']') depth--;
            else if (ch == sign && depth == 0) { parts.Add(text[from..i]); from = i + 1; }
        }
        parts.Add(text[from..]);
        return parts;
    }

    // `sources`: how many sources the table has (`from A as a, B as b`): a column may then say a formula for each.
    static ColDecl Col(string rest, int line, int sources = 0)
    {
        int k = 0;
        while (k < rest.Length && Lexer.IsNameChar(rest[k])) k++;
        var col = new ColDecl(RequireName(rest[..k]), line);
        var tail = rest[k..].Trim();

        if (tail.StartsWith('='))
        {
            var expr = tail[1..];
            int colon = IndexOutsideQuotes(expr, ":");
            if (colon >= 0)
            {
                col.TypeText = expr[(colon + 1)..].Trim();
                expr = expr[..colon];
            }
            var each = sources > 1 ? SplitOutside(expr, ',') : [expr];
            if (each.Count == 1) col.Formula = ExprParser.Parse(expr.Trim());
            else if (each.Count == sources) col.ByPart = [.. each.Select(e => ExprParser.Parse(e.Trim()))];
            else throw new SyntaxException($"the table has {sources} sources and the column says {each.Count} formulas: write one for each of them, in their order (col NAME = A, B), or one for every row");
        }
        else if (tail.StartsWith(':'))
        {
            col.TypeText = tail[1..].Trim();
        }
        else if (tail.Length > 0)
        {
            throw new SyntaxException("write: col NAME : TYPE, or col NAME = EXPRESSION");
        }
        return col;
    }

    static CheckDecl Check(string rest, int line)
    {
        bool warn = rest.EndsWith(" warn", StringComparison.Ordinal);
        if (warn) rest = rest[..^5].Trim();
        return new CheckDecl(ExprParser.Parse(rest), warn, line);
    }

    /// <summary>How many backticks a line starts with (after its indent): three or more open or close a text.</summary>
    public static int Ticks(string line)
    {
        var trimmed = line.TrimStart();
        int n = 0;
        while (n < trimmed.Length && trimmed[n] == '`') n++;
        return n;
    }

    // The text between the line that opens a fence and the line that closes it. The lines of a fence that is indented
    // are indented as it is.
    static TextDecl Fence(string[] lines, int open, int close, int indent)
    {
        const string how = "write ```md, the text in Markdown on the lines after it, and ``` on a line of its own";
        const string inside = "For a fence inside the text (```lily#, ```sql), open the text with four backticks (````md) and close it with four, or write the inner fence with ~~~";
        if (lines[open].Trim().TrimStart('`') is not ("md" or "markdown")) throw new SyntaxException($"'{lines[open].Trim()}' does not open a text: {how}");
        if (close >= lines.Length) throw new SyntaxException($"this text is not closed: {how}");
        if (lines[close].Trim().TrimStart('`').Length > 0) throw new SyntaxException($"line {close + 1} closes the text with more than backticks: {how}. {inside}");
        var text = new List<string>();
        for (int i = open + 1; i < close; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (line.Trim().Length == 0) { text.Add(""); continue; }
            int own = line.Length - line.TrimStart(' ').Length;
            // (So that a line of the text is never taken for a line of the book by what reads the book line by line.)
            if (own < indent) throw new SyntaxException($"line {i + 1} of the text starts left of its fence: indent the text as far as the ```md line ({indent} spaces)");
            text.Add(line[indent..]);
        }
        return new TextDecl(string.Join("\n", text), open + 1);
    }

    static List<string> Names(string text) => [.. text.Split(',').Select(n => RequireColumn(n.Trim()))];

    // The name of a column: a name, or of a joined table's column whose name was taken, the table's name and its own (顧客.名前).
    static string RequireColumn(string name)
    {
        var parts = name.Split('.');
        if (parts.Length == 2 && parts.All(Lexer.IsName)) return name;
        return RequireName(name);
    }

    static string RequireName(string name)
    {
        if (!Lexer.IsName(name)) throw new SyntaxException($"'{name}' is not a name: use letters, digits and _, not starting with a digit");
        return name;
    }

    static string StripComment(string line)
    {
        int at = IndexOutsideQuotes(line, "//");
        return at < 0 ? line : line[..at];
    }

    static int IndexOutsideQuotes(string text, string what)
    {
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '"') quoted = !quoted;
            else if (!quoted && string.CompareOrdinal(text, i, what, 0, what.Length) == 0) return i;
        }
        return -1;
    }
}
