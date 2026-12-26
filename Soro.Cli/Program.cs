using System.Reflection;
using System.Text;
using Soro;

Console.OutputEncoding = Encoding.UTF8;

const string usage = """
    soro check BOOK.soro... [--rows N] [--json]   calculate the book: tables, checks, findings
                                        (several books, or a pattern as "reports/**/*.soro": each in turn, then a line of
                                        those that did not end well; --brief: the checks and findings alone)
                                        It ends with 1 when a book has an error (a check that does not hold, a test that
                                        fails), and with 0 when none has: for CI and cron. --strict: a warning too.
    soro explain BOOK.soro CELL         how one cell got its value: items["design"].amount
    soro query BOOK.soro QUERY          rows (items where amount > 100万円) or an expression (sum(items.amount))
                                        (both with --in NAME: in the book as a scenario or a test has it;
                                        query with --places: each row with where it is written, db.csv:3;
                                        --rows N: how many rows it shows, 50 unless said;
                                        one not answered says why on the errors and ends with 1)
    soro inspect FILE.csv              what each column of a CSV file holds (or "FOLDER/*.log": the files a pattern finds, together;
                                        or a FOLDER: its files by their kinds, and a book to start from that reads them all)
    soro new FOLDER [BOOK.soro]         write that book to start from, beside the folder (FOLDER.soro), then calculate it
                                        and show its overview: what each log is, who wrote when, how grave (or FILE.csv,
                                        a log, a pattern: a book of the table that reads it). A book there is never written over.
    soro export BOOK.soro [OUT.xlsx]    an Excel workbook that calculates the same: formulas, not results
                                        (--force: write over a file there that Soro did not write as it is;
                                        a book that cannot be read, an error of its text or its names, is not
                                        written out, a tab of it neither: it ends with 1)
    soro export BOOK.soro [OUT] --tab NAME   one tab alone: a page as Markdown (.md), what it quotes put in
                                        (or, by OUT, one HTML file .html, a PDF .pdf, a Word document .docx);
                                        a table or a view as a CSV file of its values (default: BOOK-NAME.md, BOOK-NAME.csv)
                                        (--attach-charts: the page links no picture; each chart's PNG is listed
                                        to attach to a message, as in Slack; --sources: each number the page
                                        quotes has a footnote of what it was worked out from, to the files;
                                        --evidence: after the page, the rows it rests on, marked or failing a
                                        check, as their files have them, with the lines around them; a page
                                        that says `attach sources, evidence` on its line is written so always)
    soro solve BOOK.soro [NAME] [--dry]  solve a `solve` block: the values found are written into the book (--dry: shown only)
    soro --version

    Each ends with 2 when what it was asked cannot be read (an option, a file that is not there).
    """;

if (args is ["--help" or "-h" or "help"])
{
    Console.WriteLine(usage);
    return 0;
}
if (args is ["--version"])
{
    Console.WriteLine("soro " + (typeof(Workbook).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "").Split('+')[0]);
    return 0;
}

// What each command takes after its name: so many things in order (a file first), and its options, each with or without
// a value. An option it does not know is said, not passed over: `check --jsoon` ended well without JSON, and
// `export BOOK --forc` wrote a file named `--forc`.
(int Least, int Most, (string Name, bool Takes)[] Options)? known = args.Length == 0 ? null : args[0] switch
{
    "check" => (1, int.MaxValue, [("--rows", true), ("--json", false), ("--brief", false), ("--strict", false)]),
    "explain" => (2, 2, [("--in", true)]),
    "query" => (2, 2, [("--in", true), ("--places", false), ("--rows", true)]),
    "inspect" => (1, 1, []),
    "new" => (1, 2, []),
    "export" => (1, 2, [("--force", false), ("--tab", true), ("--attach-charts", false), ("--sources", false), ("--evidence", false)]),
    "solve" => (1, 2, [("--dry", false)]),
    _ => null,
};
if (known is not var (least, most, options))
{
    Console.Error.WriteLine(usage);
    return 2;
}

var given = new List<string>();
var said = new Dictionary<string, string?>();
bool optionsOver = false;
for (int i = 1; i < args.Length; i++)
{
    // (After `--`, all is what the command takes, a question that begins with `--` too: it was read as an option, and
    // `--` itself as a book. Code review of 2026-12-21, low.)
    if (!optionsOver && args[i] == "--") { optionsOver = true; continue; }
    if (optionsOver || !args[i].StartsWith("--", StringComparison.Ordinal) || args[i].Length == 2) { given.Add(args[i]); continue; }
    // (`--rows=5` as `--rows 5`. An option said twice, and one that takes a value followed by another option, are
    // said: `--rows --json` took `--json` as the number of rows, and of `--tab A --tab B` the first was dropped.)
    int eq = args[i].IndexOf('=');
    var (name, value) = eq > 0 ? (args[i][..eq], args[i][(eq + 1)..]) : (args[i], null);
    var option = options.FirstOrDefault(o => o.Name == name);
    if (option.Name == null)
    {
        Console.Error.WriteLine($"soro {args[0]} has no option {name}{(options.Length == 0 ? "" : $" (it has: {string.Join(", ", options.Select(o => o.Name))})")}");
        return 2;
    }
    if (said.ContainsKey(option.Name)) { Console.Error.WriteLine($"{option.Name} is given twice"); return 2; }
    if (!option.Takes)
    {
        if (value != null) { Console.Error.WriteLine($"{option.Name} takes no value"); return 2; }
        said[option.Name] = null;
    }
    else if (value != null) said[option.Name] = value;
    else if (i + 1 < args.Length && !options.Any(o => o.Name == args[i + 1])) said[option.Name] = args[++i];
    else
    {
        Console.Error.WriteLine(option.Name == "--in" ? "--in takes the name of a scenario or the title of a test" : option.Name == "--tab" ? "--tab takes the name of a page, a table or a view of the book" : "--rows takes a number, 0 or more");
        return 2;
    }
}
if (given.Count < least || given.Count > most)
{
    Console.Error.WriteLine(usage);
    return 2;
}
if (args[0] == "check") return Check(given, said);
string file = given[0];
if (!File.Exists(file) && !(args[0] is "inspect" or "new" && (file.IndexOfAny(['*', '?']) >= 0 || Directory.Exists(file) || Packed.Into(Path.GetFullPath(file)) != null)))
{
    // (Of `inspect`, what the folder nearest to it holds, as soro_inspectFile says it.)
    Console.Error.WriteLine(args[0] == "inspect" ? Inspector.Describe(file, true) : $"no such file: {file}");
    return 2;
}

// What goes wrong past this (a file held by another program, a folder that may not be written in) is said in a line.
try
{
    if (args[0] == "inspect")
    {
        Console.WriteLine(Inspector.Describe(file, byCommand: true));
        return 0;
    }

    // `soro new`: the book to start from written, calculated and looked at, with no AI: a folder of logs to an overview in
    // one command. Beside the folder or the file, never in a folder of data and never over a book. Soro-Lab roadmap E4.
    // DESIGN.md §11.233.
    if (args[0] == "new")
    {
        var full = Path.GetFullPath(file).TrimEnd('\\', '/');
        // (A zip, or a folder in one, is a folder here too: what a customer sends.)
        bool folder = Inspector.AsFolder(full), unpacked = Directory.Exists(full);
        string target, stemDir = "", stemOf = "";
        if (given.Count > 1)
        {
            target = Path.GetFullPath(given[1]);
            if (!target.EndsWith(".soro", StringComparison.OrdinalIgnoreCase)) { Console.Error.WriteLine($"Not written: a book is a .soro file, not {Path.GetFileName(target)}."); return 2; }
            if (File.Exists(target)) { Console.Error.WriteLine($"Not written: {target} is there, and a book is never written over. Name another."); return 1; }
        }
        else
        {
            // (A pattern, `logs/*.log`: by the folder it looks in.)
            string named = unpacked ? full : full.IndexOfAny(['*', '?']) >= 0 ? Path.GetDirectoryName(full[..full.IndexOfAny(['*', '?'])])! : full;
            // (Beside the archive, never in it: `case.zip/logs` is named by the zip.)
            if (!unpacked && Packed.Into(named) is { Inside.Length: > 0 } within) named = within.Archive.FullName;
            string dir = Path.GetDirectoryName(named) ?? named, stem = unpacked || named != full && !File.Exists(named) ? Path.GetFileName(named) : Path.GetFileNameWithoutExtension(named);
            if (stem.Length == 0) stem = "book";
            (stemDir, stemOf, target) = (dir, stem, Path.Combine(dir, stem + ".soro"));
            for (int n = 2; !BookWriter.NothingAt(target); n++) target = Path.Combine(dir, $"{stem}-{n}.soro");
        }
        var (text, of) = Inspector.NewBook(full, target);
        if (text == null) { Console.WriteLine(of); Console.Error.WriteLine("No book written: nothing in it was read as a table."); return 1; }
        // (Only as a new file: what came to be at the name since it was chosen is not written over. Named, it is refused; a
        // name chosen here gives way to the next free one, the book's first line, its title, with it. 2026-12-18 code
        // review, B; DESIGN.md §11.309.)
        while (!BookWriter.WriteNew(target, text))
        {
            if (given.Count > 1) { Console.Error.WriteLine($"Not written: {target} is there, and a book is never written over. Name another."); return 1; }
            for (int n = 2; !BookWriter.NothingAt(target); n++) target = Path.Combine(stemDir, $"{stemOf}-{n}.soro");
            text = $"book {Soro.Syntax.Lexer.Literal(Path.GetFileNameWithoutExtension(target))}" + text[text.IndexOf('\n')..];
        }
        var made = Workbook.Load(target);
        Console.WriteLine($"{target}: {made.Tables.Count} {(made.Tables.Count == 1 ? "table" : "tables")}. Change the names in it as you like; soro check \"{target}\" calculates it again.");
        Console.WriteLine();
        if (folder) Console.Write(TextReport.Findings(made));
        // (A folder: what its logs are, by the table of them all. One file: its table, a few rows.)
        var whole = text.Contains("\ntable all from ", StringComparison.Ordinal)
            ? System.Text.RegularExpressions.Regex.Match(text, @"^table (all) from ", System.Text.RegularExpressions.RegexOptions.Multiline)
            : System.Text.RegularExpressions.Regex.Match(text, @"^table (\S+) from ", System.Text.RegularExpressions.RegexOptions.Multiline);
        if (folder && whole.Success)
        {
            Console.WriteLine();
            Console.WriteLine($"> {whole.Groups[1].Value} overview");
            Console.WriteLine(made.Query(whole.Groups[1].Value + " overview"));
        }
        else if (!folder) Console.Write(TextReport.Render(made, 10));
        return Variants.All(made).Any(d => d.Severity == Severity.Error) ? 1 : 0;
    }

    if (args[0] == "solve")
    {
        var (solved, report) = Solver.SolveFile(file, given.ElementAtOrDefault(1), write: !said.ContainsKey("--dry"));
        Console.WriteLine(report);
        return solved.Solved ? 0 : 1;
    }

    if (args[0] == "export")
    {
        // (`--tab 所見`: that tab alone, a page as Markdown or a table as CSV. Soro-Lab F0009.)
        if (said.TryGetValue("--tab", out var tab))
        {
            var of = Workbook.Load(file);
            if (Exported.NotRead(of) is { } notRead) { Console.Error.WriteLine(notRead); return 1; }
            if (!TabExport.Tabs(of).Contains(tab!)) { Console.Error.WriteLine($"Not exported: the book has no table, view or page '{tab}'. It has: {string.Join(", ", TabExport.Tabs(of))}."); return 2; }
            bool page = TabExport.Pages(of).Contains(tab!);
            var to = Path.GetFullPath(given.ElementAtOrDefault(1) ?? TabExport.PathOf(of, file, tab!));
            // (A page also as one HTML file, or a PDF printed by a browser of the machine: by the output's end. §11.204.)
            if (!(page ? TabExport.PageKinds : [".csv"]).Any(k => to.EndsWith(k, StringComparison.OrdinalIgnoreCase))) { Console.Error.WriteLine($"Not exported: '{tab}' is a {(page ? "page: the output must be an .md, .html, .pdf or .docx file" : "table: the output must be a .csv file")}, not {Path.GetFileName(to)}."); return 2; }
            var written = TabExport.Write(of, file, tab!, to, said.ContainsKey("--force"), painter: Soro.Charts.ChartPicture.Paint, attachCharts: said.ContainsKey("--attach-charts"), sources: said.ContainsKey("--sources"), evidence: said.ContainsKey("--evidence"));
            if (written.Exists != null) { Console.Error.WriteLine(Exported.NotOurs(written.Exists) + " Give --force to write over it."); return 1; }
            if (written.Path == null) { Console.Error.WriteLine($"Not exported: {written.Error}"); return 1; }
            string kind = Path.GetExtension(to).ToLowerInvariant() switch { ".pdf" => "PDF", ".docx" => "a Word document", ".html" or ".htm" => "HTML", _ => "Markdown" };
            Console.WriteLine(written.Page ? $"{written.Path}: the page '{tab}' as {kind}" : $"{written.Path}: {written.Rows:N0} rows of '{tab}'");
            if (said.ContainsKey("--attach-charts")) foreach (var (chart, png) in written.Charts) Console.WriteLine($"{chart}: {png}");
            else foreach (var picture in written.Pictures) Console.WriteLine(picture);
            foreach (var finding in written.Findings ?? []) Console.WriteLine("note: " + TextReport.Finding(finding));
            return 0;
        }
        // (What is written is a workbook, and only a workbook is written over: `export book.soro data.csv --force` put one
        // where the data was.)
        if (new[] { "--attach-charts", "--sources", "--evidence" }.FirstOrDefault(said.ContainsKey) is { } pageOnly) { Console.Error.WriteLine($"Not exported: {pageOnly} is of a page written alone: say which with --tab."); return 2; }
        var target = Path.GetFullPath(given.ElementAtOrDefault(1) ?? Path.ChangeExtension(file, ".xlsx"));
        if (!target.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) { Console.Error.WriteLine($"Not exported: the output must be an .xlsx file, not {Path.GetFileName(target)}."); return 2; }
        if (!said.ContainsKey("--force") && !Exported.MayWrite(target)) { Console.Error.WriteLine(Exported.NotOurs(target) + " Give --force to write over it."); return 1; }
        var whole = Workbook.Load(file);
        if (Exported.NotRead(whole) is { } unread) { Console.Error.WriteLine(unread); return 1; }
        if (Exported.OfTheBook(whole, file, target) is { } its) { Console.Error.WriteLine($"Not exported: {its}"); return 1; }
        var result = XlsxExport.Write(whole, target, file);
        Console.WriteLine($"{result.Path}: {result.Sheets} sheets, {result.Formulas} formulas");
        foreach (var note in result.Notes) Console.WriteLine("note: " + note);
        return 0;
    }

    var book = Workbook.Load(file);

    if (args[0] is "explain" or "query")
    {
        // `--in NAME`: asked of the book as a scenario or a test has it.
        var asked = book;
        if (said.TryGetValue("--in", out var within))
        {
            var (other, wrong) = Variants.BookOf(book, within!);
            if (other == null) { Console.Error.WriteLine(wrong); return 1; }
            asked = other;
        }
        // (One not answered says why on the errors, and ends with 1, as soro_query marks it an error: a script or CI that
        // asks a question tells it from an answer. §11.236.)
        // (How many rows a question shows: 50, as soro_query; `--rows N` says. It had no way to. Code review of 2026-12-21, low.)
        int shownRows = 50;
        if (said.TryGetValue("--rows", out var shown) && (!int.TryParse(shown, out shownRows) || shownRows < 0)) { Console.Error.WriteLine("--rows takes a number, 0 or more"); return 2; }
        var unanswered = new System.Runtime.CompilerServices.StrongBox<bool>();
        Workbook.NotAnswered.Value = unanswered;
        string answer = args[0] == "explain" ? asked.Explain(given[1]) : asked.Query(given[1], shownRows, places: said.ContainsKey("--places"));
        Workbook.NotAnswered.Value = null;
        (unanswered.Value ? Console.Error : Console.Out).WriteLine(answer);
        return unanswered.Value ? 1 : 0;
    }

    return 2;
}
catch (Exception e) when (Said(e))
{
    Console.Error.WriteLine($"soro {args[0]}: {e.Message}");
    return 1;
}

static bool Said(Exception e) => e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException
    or FormatException or OverflowException or System.Text.RegularExpressions.RegexMatchTimeoutException or System.Text.Json.JsonException or System.Security.SecurityException;

// `soro check`: one book, or several in turn (a pattern names them: a folder of reports, each student's book), for CI and
// cron as for a person. It ends with 1 when one of them has an error, 0 when none has: with --strict, a warning too.
// (Soro-Lab roadmap E15 and E16. DESIGN.md §11.226.)
static int Check(List<string> given, Dictionary<string, string?> said)
{
    bool json = said.ContainsKey("--json"), brief = said.ContainsKey("--brief"), strict = said.ContainsKey("--strict");
    if (json && brief) { Console.Error.WriteLine("--brief is of the report in words; --json gives everything"); return 2; }
    int rows = 20;
    if (said.TryGetValue("--rows", out var count))
    {
        if (brief) { Console.Error.WriteLine("--brief shows no rows: --rows is of the whole report"); return 2; }
        if (!int.TryParse(count, out rows) || rows < 0) { Console.Error.WriteLine("--rows takes a number, 0 or more"); return 2; }
    }

    // The books: each as it is given, or the files a pattern names (`*`, `?`, `**`; a shell that does not spread them,
    // as PowerShell's, leaves them to Soro). One that names nothing is said before any is read.
    var books = new List<string>();
    foreach (var each in given)
    {
        var full = Path.GetFullPath(each);
        string[] found = Workbook.ReadAsPattern(full) ? Workbook.Glob(full) : File.Exists(full) ? [full] : [];
        if (found.Length == 0) { Console.Error.WriteLine(full.IndexOfAny(['*', '?']) >= 0 ? $"no book matches: {each}" : $"no such file: {each}"); return 2; }
        // (Two books whose names differ only in capitals are two on Linux: one was left out unread. The
        // machine's way of telling paths apart, as everywhere: Workbook.PathComparer. Code review of 2026-12-21, 16.)
        foreach (var book in found) if (!books.Contains(book, Workbook.PathComparer)) books.Add(book);
    }
    bool many = books.Count > 1 || given.Any(g => g.IndexOfAny(['*', '?']) >= 0);
    string Shown(string path) => Path.GetRelativePath(Directory.GetCurrentDirectory(), path) is var relative && !relative.StartsWith("..", StringComparison.Ordinal) ? relative : path;

    var failed = new List<(string Book, string Why)>();
    var jsons = new List<string>();
    foreach (var path in books)
    {
        if (many && !json) Console.WriteLine($"{(path == books[0] ? "" : "\n")}== {Shown(path)}");
        try
        {
            var book = Workbook.Load(path);
            if (json)
            {
                var one = BookModel.Build(book, rows).ToJson();
                if (many) jsons.Add($"{{\"path\":{System.Text.Json.JsonSerializer.Serialize(Shown(path))},\"book\":{one}}}");
                else Console.Write(one);
            }
            else Console.Write(brief ? TextReport.Findings(book) : TextReport.Render(book, rows));
            var findings = Variants.All(book);
            int errors = findings.Count(d => d.Severity == Severity.Error), warnings = findings.Count(d => d.Severity == Severity.Warning);
            if (errors > 0) failed.Add((path, errors == 1 ? "1 error" : $"{errors} errors"));
            else if (strict && warnings > 0) failed.Add((path, warnings == 1 ? "1 warning" : $"{warnings} warnings"));
        }
        catch (Exception e) when (many || Said(e))
        {
            // (A book that cannot be read is one that did not end well, and the others are read still: whatever went
            // wrong with it, where there are others. One book of a folder stopped the rest of a night's run.)
            Console.Error.WriteLine($"soro check {Shown(path)}: {(Said(e) ? e.Message : e.ToString())}");
            failed.Add((path, "not read"));
            // (In the JSON too: a book left out of it was missed by what reads the JSON alone. Code review of 2026-12-22, 12.)
            if (json && many) jsons.Add($"{{\"path\":{System.Text.Json.JsonSerializer.Serialize(Shown(path))},\"error\":{System.Text.Json.JsonSerializer.Serialize(e.Message)}}}");
        }
    }
    if (json && many) Console.Write("[" + string.Join(",", jsons) + "]");
    if (many && !json)
    {
        Console.WriteLine();
        Console.WriteLine(failed.Count == 0
            ? $"{books.Count} books: all end well{(strict ? ", without a warning" : "")}"
            : $"{books.Count} books: {failed.Count} did not end well: " + string.Join(", ", failed.Select(f => $"{Shown(f.Book)} ({f.Why})")));
    }
    return failed.Count > 0 ? 1 : 0;
}
