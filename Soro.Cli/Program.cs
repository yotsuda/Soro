using System.Text;
using Soro;

Console.OutputEncoding = Encoding.UTF8;

const string usage = """
    soro check BOOK.soro [--rows N] [--json]   calculate the book: tables, checks, findings
    soro explain BOOK.soro CELL         how one cell got its value: 明細["設計"].金額
    soro query BOOK.soro QUERY          rows (明細 where 金額 > 100万円) or an expression (sum(明細.金額))
                                        (both with --in NAME: in the book as a scenario or a test has it;
                                        query with --places: each row with where it is written, db.csv:3)
    soro inspect FILE.csv              what each column of a CSV file holds (or "FOLDER/*.log": the files a pattern finds, together)
    soro export BOOK.soro [OUT.xlsx]    an Excel workbook that calculates the same: formulas, not results
                                        (--force: write over a file there that Soro did not write as it is)
    soro solve BOOK.soro [NAME] [--dry]  solve a `solve` block: the values found are written into the book (--dry: shown only)
    """;

if (args.Length < 2 || args[0] is not ("check" or "explain" or "query" or "inspect" or "export" or "solve"))
{
    Console.Error.WriteLine(usage);
    return 2;
}
if (!File.Exists(args[1]) && !(args[0] == "inspect" && (args[1].IndexOfAny(['*', '?']) >= 0 || Directory.Exists(args[1]))))
{
    Console.Error.WriteLine($"no such file: {args[1]}");
    return 2;
}

if (args[0] == "inspect")
{
    Console.WriteLine(Inspector.Describe(args[1]));
    return 0;
}

if (args[0] == "solve")
{
    var named = args.Skip(2).FirstOrDefault(a => a != "--dry");
    var (solved, report) = Solver.SolveFile(args[1], named, write: !args.Contains("--dry"));
    Console.WriteLine(report);
    return solved.Solved ? 0 : 1;
}

var book = Workbook.Load(args[1]);

if (args[0] == "export")
{
    var target = args.Skip(2).FirstOrDefault(a => a != "--force") ?? Path.ChangeExtension(args[1], ".xlsx");
    if (!args.Contains("--force") && !Exported.MayWrite(target)) { Console.Error.WriteLine(Exported.NotOurs(target) + " Give --force to write over it."); return 1; }
    var result = XlsxExport.Write(book, target);
    Console.WriteLine($"{result.Path}: {result.Sheets} sheets, {result.Formulas} formulas");
    foreach (var note in result.Notes) Console.WriteLine("note: " + note);
    return 0;
}

if (args[0] is "explain" or "query")
{
    if (args.Length < 3) { Console.Error.WriteLine(usage); return 2; }
    // `--in NAME`: asked of the book as a scenario or a test has it.
    int within = Array.IndexOf(args, "--in");
    var asked = book;
    if (within >= 0)
    {
        if (within + 1 >= args.Length) { Console.Error.WriteLine("--in takes the name of a scenario or the title of a test"); return 2; }
        var (other, wrong) = Variants.BookOf(book, args[within + 1]);
        if (other == null) { Console.Error.WriteLine(wrong); return 1; }
        asked = other;
    }
    Console.WriteLine(args[0] == "explain" ? asked.Explain(args[2]) : asked.Query(args[2], places: args.Contains("--places")));
    return 0;
}

int rows = 20;
int at = Array.IndexOf(args, "--rows");
if (at >= 0 && (at + 1 >= args.Length || !int.TryParse(args[at + 1], out rows) || rows < 0))
{
    Console.Error.WriteLine("--rows takes a number, 0 or more");
    return 2;
}

Console.Write(args.Contains("--json") ? BookModel.Build(book, rows).ToJson() : TextReport.Render(book, rows));
return Variants.All(book).Any(d => d.Severity == Severity.Error) ? 1 : 0;
