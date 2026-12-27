using System.IO.Compression;
using System.Xml.Linq;

namespace Soro.Tests;

/// <summary>
/// The Excel workbook an export writes, read back as the zip of XML it is. Whether Excel opens it
/// and calculates what the book calculates is tried with Excel itself (tools/Check-Xlsx.ps1).
/// </summary>
public class ExportTests
{
    static string SamplePath(string path)
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "samples"))) dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("samples");
        return Path.Combine(dir, "samples", path);
    }

    static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    // The parts of the workbook, each read as XML (which checks that each is well formed).
    static (ExportResult Result, Dictionary<string, XDocument> Parts) Export(string sample)
    {
        var target = Path.Combine(TestDirs.New(), "book.xlsx");
        var result = XlsxExport.Write(Workbook.Load(SamplePath(sample)), target);
        using var zip = ZipFile.OpenRead(target);
        return (result, zip.Entries.ToDictionary(e => e.FullName, e => { using var s = e.Open(); return XDocument.Load(s); }));
    }

    // The formulas of a sheet by the cell they are in.
    static Dictionary<string, string> Formulas(XDocument sheet) =>
        sheet.Descendants(Main + "c").Where(c => c.Element(Main + "f") != null).ToDictionary(c => c.Attribute("r")!.Value, c => c.Element(Main + "f")!.Value);

    static XDocument Sheet(Dictionary<string, XDocument> parts, string name)
    {
        var names = parts["xl/workbook.xml"].Descendants(Main + "sheet").Select(s => s.Attribute("name")!.Value).ToList();
        return parts[$"xl/worksheets/sheet{names.IndexOf(name) + 1}.xml"];
    }

    [Fact]
    public void Text_XML_cannot_hold_is_written_as_Excel_writes_it_and_text_is_cut_where_a_cell_ends()
    {
        var dir = TestDirs.New();
        var log = "\u001b[31mERROR\u001b[0m disk full";
        var longText = new string('あ', 40_000);
        File.WriteAllText(Path.Combine(dir, "log.csv"), $"id,message\n1,{log}\n2,_x0041_ as written\n3,{longText}\n", new System.Text.UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "book.soro"), """
            table ログ from "log.csv"
            """);
        var target = Path.Combine(dir, "book.xlsx");
        var result = XlsxExport.Write(Workbook.Load(Path.Combine(dir, "book.soro")), target);
        using var zip = ZipFile.OpenRead(target);
        var parts = zip.Entries.ToDictionary(e => e.FullName, e => { using var s = e.Open(); return XDocument.Load(s); });     // well formed

        var texts = Sheet(parts, "ログ").Descendants(Main + "t").Select(t => t.Value).ToList();
        Assert.Contains("_x001B_[31mERROR_x001B_[0m disk full", texts);       // Excel reads it back as ESC
        Assert.Contains("_x005F_x0041_ as written", texts);                    // and this back as _x0041_, as written
        Assert.Contains(texts, t => t.Length == 32_767 && t.All(ch => ch == 'あ'));
        Assert.Contains(result.Notes, n => n.Contains("'ログ'") && n.Contains("32,767"));
    }

    static (ExportResult Result, Dictionary<string, XDocument> Parts) ExportBook(string book)
    {
        var dir = TestDirs.New();
        var target = Path.Combine(dir, "book.xlsx");
        var result = XlsxExport.Write(new Workbook(book, dir), target);
        using var zip = ZipFile.OpenRead(target);
        return (result, zip.Entries.ToDictionary(e => e.FullName, e => { using var s = e.Open(); return XDocument.Load(s); }));
    }

    // A table of no rows is written with an empty one, as Excel has it, which no formula counts (DESIGN.md §11.393).
    [Fact]
    public void The_empty_row_of_a_table_of_no_rows_is_counted_by_nothing()
    {
        const string Book = "table 残り\n  key k\n  col k : text\n  col n : int\n  check \"正の n\" n > 0\n";
        const string Asked = "\nvalue 数 = count(残り)\nvalue 小 = min(残り.n)\ncheck 無し count(残り) = 0\n";
        var none = Formulas(Sheet(ExportBook(Book + Asked).Parts, "values"));
        Assert.Equal("SUMPRODUCT((残り[k]<>\"\")*1)", none["B2"]);
        Assert.Equal("IF(SUMPRODUCT((残り[k]<>\"\")*(残り[n]<>\"\"))=0,\"\",MIN(IF((残り[k]<>\"\")*(残り[n]<>\"\"),残り[n])))", none["B3"]);
        var checks = Formulas(Sheet(ExportBook(Book + Asked).Parts, "checks")).Values;
        Assert.Contains("(SUMPRODUCT((残り[k]<>\"\")*1)=0)", checks);
        Assert.Contains(checks, f => f.StartsWith("SUMPRODUCT(--NOT(") && f.EndsWith("*(残り[k]<>\"\"))=0"));

        var some = Formulas(Sheet(ExportBook(Book + "  - a, 1\n" + Asked).Parts, "values"));
        Assert.Equal("ROWS(残り[])", some["B2"]);
        Assert.Equal("IF(COUNT(残り[n])=0,\"\",MIN(残り[n]))", some["B3"]);
    }

    // `percentile(c, 95%)` is Excel's PERCENTILE (it was written as its value: "has no formula here"), the rows it is of
    // picked as MEDIAN's are, and the part of a hundred a formula of the row that asks (DESIGN.md §11.512).
    [Fact]
    public void A_percentile_is_written_as_a_formula()
    {
        const string Book = "table t\n  key id\n  col n\n  col grp\n  col share : %\n  col own = percentile(n same grp, this.share)\n  - 1, 5, p, 50%\n  - 2, 7, p, 90%\n\n"
            + "pivot p from t\n  rows grp\n  col mid = percentile(n, 50%)\n\n"
            + "value p95 = percentile(t.n, 95%)\nvalue kept = percentile(t.n where grp = \"p\", 50%)\n";
        var (result, parts) = ExportBook(Book);
        var values = Formulas(Sheet(parts, "values"));
        Assert.Equal("IF(COUNT(t[n])=0,\"\",PERCENTILE(t[n],0.95))", values["B2"]);
        Assert.StartsWith("IF(SUMPRODUCT(", values["B3"]);
        Assert.EndsWith("*(t[n]<>\"\"),t[n]),0.5))", values["B3"]);
        Assert.Contains(Formulas(Sheet(parts, "t")).Values, f => f.Contains("PERCENTILE(IF((t[grp]=t[[#This Row],[grp]])*(t[n]<>\"\"),t[n]),t[[#This Row],[share]])"));
        Assert.Contains(Formulas(Sheet(parts, "p")).Values, f => f.Contains("PERCENTILE(IF("));
        Assert.DoesNotContain(result.Notes, n => n.Contains("percentile"));
    }

    // The least and the most of texts are the book's alone (MIN of them is 0 in Excel), and of a column with no number
    // in it the book says nothing, where MIN and MAX said 0 and MEDIAN an error (DESIGN.md §11.511).
    [Fact]
    public void The_least_of_texts_is_written_as_a_value_and_of_no_numbers_as_nothing()
    {
        const string Book = "table t\n  key id\n  col word\n  col n\n  col grp\n  col low = min(word, grp)\n  - 1, pear, , p\n  - 2, apple, , p\n\n"
            + "pivot p from t\n  rows grp\n  col first = min(word)\n\n"
            + "value leastWord = min(t.word)\nvalue mostWord = max(t.word)\nvalue least = min(t.n)\nvalue most = max(t.n)\nvalue middle = median(t.n)\n";
        var (result, parts) = ExportBook(Book);
        var values = Formulas(Sheet(parts, "values"));
        Assert.False(values.ContainsKey("B2") || values.ContainsKey("B3"));
        Assert.Equal(("IF(COUNT(t[n])=0,\"\",MIN(t[n]))", "IF(COUNT(t[n])=0,\"\",MAX(t[n]))", "IF(COUNT(t[n])=0,\"\",MEDIAN(t[n]))"), (values["B4"], values["B5"], values["B6"]));
        Assert.Empty(Formulas(Sheet(parts, "p")));
        Assert.Contains(result.Notes, n => n.Contains("'leastWord'") && n.Contains("'t.word' holds texts: the least of them is the first in their order"));
        Assert.Contains(result.Notes, n => n.Contains("'mostWord'") && n.Contains("the most of them is the last in their order"));
        Assert.Contains(result.Notes, n => n.Contains("'p.first'") && n.Contains("holds texts"));
        Assert.Contains(result.Notes, n => n.Contains("'t.low'") && n.Contains("min(A, B, …) of texts"));
    }

    // Excel has an empty cell and "" as the same (`=` of a formula that gives ""), and so has the book: a formula either way.
    [Theory]
    [InlineData("if(id = 1, \"\", if(id = 2, empty, \"x\"))", false)]
    [InlineData("if(id < 3, empty, \"x\")", false)]
    public void A_group_of_empty_cells_and_empty_texts_is_written_as_a_formula(string column, bool asValues)
    {
        var (result, parts) = ExportBook($"""
            table t
              key id
              col 元 = {column}
              col 件 = count(t same 元)
              - 1
              - 2
              - 3
            """);
        Assert.Equal(asValues, !Formulas(Sheet(parts, "t")).ContainsKey("C2"));
        Assert.Equal(asValues, result.Notes.Any(n => n.Contains("'t.件'") && n.Contains("empty cell")));
    }

    // What Excel takes for the same and the book does not (DESIGN.md §11.381): the formulas, as Excel itself was seen to
    // calculate them as the book does (tools/Check-Xlsx.ps1).
    const string Capitals = """
        table 単価表
          key 品
          col 単価 : number
          - a, 10
          - A, 20
          - "x*", 30

        table t
          key id
          col 組
          col 品 : 単価表
          col 番 = left(組, 1)
          col 件 = count(t same 組)
          col 同 = if(組 = "a", 1, 0)
          col 違 = if(組 != "a", 1, 0)
          col 別 = if(組 = "b", 1, 0)
          col 頭 = if(left(組, 1) = "a", 1, 0)
          col 単 = 品.単価
          col 順 = if(組 < "b", 1, 0)
          - 1, a, a
          - 2, A, A
          - 3, b, "x*"

        value 組の数 = countDistinct(t.組)
        """;

    // (The end of a row of a pair that nothing ended is no row: how long until it is empty in the book, and what is
    // calculated of that. Excel took the empty cell for 0, minus 46,388 days, without a note. A sum with it is a
    // mistake in the book, said in a note as any empty cell added to is. As Excel itself was seen to calculate them,
    // tools/Check-Xlsx.ps1; DESIGN.md §11.459.)
    [Fact]
    public void How_long_until_an_end_that_is_not_there_is_empty_in_Excel_too()
    {
        var (result, parts) = ExportBook("""
            table log
              key id
              col qty : int
              col at : datetime
              - r1, 1, 2027-01-01 10:00
              - r2, 1, 2027-01-01 12:00
              - r3, 0, 2027-01-01 13:00

            pair jobs from log
              time at
              start began = qty = 1
              end ended = qty = 0
              col took = ended - began
              col mins = (ended - began) / 1min
              col back = began - ended
              col twice = (ended - began) * 2
              col plus = ended + 1h
              col hours = round((ended - began) / 1h, 2)
              col away = -(ended - began)
              col over = mod((ended - began) / 1min, 7)
              col later = (ended - began) + 1min
              col secs = (ended - began).seconds
              col more = (ended - began).seconds + 1
            """);
        // (What is left of a number made from times: 1.0000000035 in Excel, of a fraction of a day. As values.)
        Assert.Contains(result.Notes, n => n.Contains("'jobs.over'") && n.Contains("a fraction of a day"));
        var formulas = Formulas(Sheet(parts, "jobs")).Values.ToList();
        const string ended = "jobs[[#This Row],[ended]]", began = "jobs[[#This Row],[began]]";
        // (Two times of day apart, to the millisecond they are written to: §11.462, the test below.)
        static string Apart(string a, string b) => $"(ROUND(({a}-{b})*86400,3)/86400)";
        Assert.Contains($"IF({ended}=\"\",\"\",{Apart(ended, began)})", formulas);
        Assert.Contains($"IF({ended}=\"\",\"\",{Apart(began, ended)})", formulas);
        Assert.Contains(formulas, f => f.StartsWith($"IF({ended}=\"\",\"\",(IF({ended}=\"\",\"\",{Apart(ended, began)})/"));
        Assert.Contains($"IF({ended}=\"\",\"\",(IF({ended}=\"\",\"\",{Apart(ended, began)})*2))", formulas);
        Assert.Contains(formulas, f => f.StartsWith($"({ended}+"));
        Assert.Contains(formulas, f => f.StartsWith($"IF({ended}=\"\",\"\",ROUND(IF({ended}=\"\",\"\",(IF("));
        Assert.Contains($"IF({ended}=\"\",\"\",(-IF({ended}=\"\",\"\",{Apart(ended, began)})))", formulas);
        // (A sum with it, a part of it and what is calculated of the part, which the book leaves empty as well: they were
        // #VALUE! in Excel, of "" added to and of "" times 86400. §11.463.)
        Assert.Contains(formulas, f => f.StartsWith($"IF({ended}=\"\",\"\",(IF({ended}=\"\",\"\",{Apart(ended, began)})+"));
        Assert.Contains($"IF({ended}=\"\",\"\",(IF({ended}=\"\",\"\",{Apart(ended, began)})*86400))", formulas);
        Assert.Contains($"IF({ended}=\"\",\"\",(IF({ended}=\"\",\"\",(IF({ended}=\"\",\"\",{Apart(ended, began)})*86400))+1))", formulas);
    }

    // (A column that reads the cell of such a difference, `col took = ended - began` and then `took / 1min`, leaves it empty
    // in the book as one formula of the two does (DESIGN.md §11.464): in Excel too, by the cell it reads, where "" over a
    // number is #VALUE!. A column empty of a row itself, `col 前 = prev(at)`, beside `-` and `/` alone, as the book has it.)
    [Fact]
    public void What_reads_a_cell_that_is_empty_of_a_row_not_there_is_empty_in_Excel_too()
    {
        var (result, parts) = ExportBook("""
            table log
              key id
              col qty : int
              col at : datetime
              - r1, 1, 2027-01-01 10:00
              - r2, 1, 2027-01-01 12:00
              - r3, 0, 2027-01-01 13:00

            pair jobs from log
              time at
              start began = qty = 1
              end ended = qty = 0
              col took = ended - began
              col mins = took / 1min
              col twice = mins * 2
              col secs = took.seconds + 1
              col later = took + 1min
              col qtys = qty * 2
            """);
        var formulas = Formulas(Sheet(parts, "jobs")).Values.ToList();
        const string took = "jobs[[#This Row],[took]]", mins = "jobs[[#This Row],[mins]]";
        Assert.Contains($"IF({took}=\"\",\"\",({took}/(60/86400)))", formulas);
        Assert.Contains($"IF({mins}=\"\",\"\",({mins}*2))", formulas);
        Assert.Contains($"IF({took}=\"\",\"\",(IF({took}=\"\",\"\",({took}*86400))+1))", formulas);
        Assert.Contains($"IF({took}=\"\",\"\",({took}+(60/86400)))", formulas);
        // (A column of the file's cells is as it was.)
        Assert.Contains("(jobs[[#This Row],[qty]]*2)", formulas);
        Assert.DoesNotContain(result.Notes, n => n.Contains("is an error in the book"));
    }

    // (A time in Excel is a number of days, a double: of a day of this century its last digit is some 0.6 µs, and five
    // minutes between two times were 0.00347222222626442 days there, their minutes 5.00000000582 and shown so, 7.2 s
    // were 7.19999992, and `took.seconds >= 7.2` FALSE where the book has true. The difference of two times of day is
    // written rounded to what the times are written to (the millisecond; 10 µs of finer ones; not of ones finer still).
    // Two days apart are whole numbers, left as they are.
    // As Excel itself was seen to calculate them, tools/Check-Xlsx.ps1; DESIGN.md §11.462.)
    [Fact]
    public void How_far_two_times_of_day_are_apart_is_rounded_to_what_Excel_holds_of_a_time_and_two_days_are_not()
    {
        var (_, parts) = ExportBook("""
            table jobs
              key id
              col began : datetime
              col ended : datetime
              col opened : date
              col due : date
              col took = ended - began
              col secs = took.seconds
              col left = due - opened
              col sooner = due - 1 - opened
              col since = ended - opened
              col days = ended.date - began.date
              - a, 2026-12-25 11:00:00.100, 2026-12-25 11:00:07.300, 2026-12-01, 2026-12-25
            """);
        var formulas = Formulas(Sheet(parts, "jobs")).Values.ToList();
        const string ended = "jobs[[#This Row],[ended]]", began = "jobs[[#This Row],[began]]", opened = "jobs[[#This Row],[opened]]", due = "jobs[[#This Row],[due]]";
        Assert.Contains($"(ROUND(({ended}-{began})*86400,3)/86400)", formulas);
        Assert.Contains("(jobs[[#This Row],[took]]*86400)", formulas);
        Assert.Contains($"({due}-{opened})", formulas);
        Assert.Contains($"(({due}-1)-{opened})", formulas);
        Assert.Contains($"(ROUND(({ended}-{opened})*86400,3)/86400)", formulas);
        Assert.Contains($"(INT({ended})-INT({began}))", formulas);
        // (And shown to the millisecond, as the book shows them: 7.2 s was 0:00:07 in Excel.)
        string styles = parts["xl/styles.xml"].ToString();
        Assert.Contains("[h]:mm:ss.000", styles);
        Assert.Contains("yyyy-mm-dd hh:mm:ss.000", styles);
    }

    // (Seconds added up, held against a length of time: SUM(t[wait])=(91.5/86400), seconds against days, FALSE in Excel
    // of a check that holds, and `max(t.wait) <= 2min` the same. What a formula comes to was read of a name that is no
    // value's as of a plain number, so that a table's name before a column of seconds went unseen; and an aggregate was
    // not known to be what its cells are. The last and the first of a column of times apart are rounded as two times
    // are. As Excel itself was seen to calculate them, tools/Check-Xlsx.ps1; DESIGN.md §11.462.)
    [Fact]
    public void Seconds_added_up_are_held_against_a_length_of_time_as_days_and_the_ends_of_a_column_of_times_are_apart_as_two_times()
    {
        var (result, parts) = ExportBook("""
            table t
              key id
              col wait : s
              col at : datetime
              - a, 1.5, 2026-12-25 10:00:00
              - b, 90, 2026-12-25 10:05:00.250

            value whole = max(t.at) - min(t.at)
            check sum(t.wait) = 91.5s
            check max(t.wait) <= 2min
            """);
        Assert.Empty(result.Notes);
        var checks = Formulas(Sheet(parts, "checks")).Values.ToList();
        Assert.Contains("((SUM(t[wait])/86400)=(91.5/86400))", checks);
        Assert.Contains("((IF(COUNT(t[wait])=0,\"\",MAX(t[wait]))/86400)<=(120/86400))", checks);
        Assert.Contains("(ROUND((IF(COUNT(t[at])=0,\"\",MAX(t[at]))-IF(COUNT(t[at])=0,\"\",MIN(t[at])))*86400,3)/86400)", Formulas(Sheet(parts, "values")).Values);
    }

    // (Two times apart where one of them is not a column of the row as it is written: the row named by its key, the row
    // a cell names, the one of two that is there (`??`, `if`), the later of two on the row, a time cut to a step. They
    // were left as they are, and 7.2 s were 7.20000055 in Excel; how far a row is from one named by its key, divided by
    // a length of time, was written as values, what the named row's column is being not known. Times of a tenth of a
    // microsecond are left as they are, and that is said once of the workbook. As Excel itself was seen to calculate
    // them, tools/Check-Xlsx.ps1; DESIGN.md §11.466.)
    [Fact]
    public void Two_times_apart_are_rounded_however_each_is_said_and_times_finer_than_Excel_holds_are_said_to_be()
    {
        const string Columns = """
            table logs
              key id
              col at : datetime
              col stop : datetime
              col ref : logs
              col keyed = (at - logs["a"].at) / 1min
              col viaRef = (at - ref.at).seconds
              col orElse = ((stop ?? at) - at).seconds
              col viaIf = (if(stop is empty, at, stop) - at).seconds
              col later = (max(at, stop) - at).seconds
              col cut = (at - floor(at, 1min)).seconds

            """;
        var (result, parts) = ExportBook(Columns + """
              - a, 2026-12-25 10:00:00.123, 2026-12-25 10:05:00.123, a
              - b, 2026-12-25 10:05:00.123, , a

            value whole = (logs["b"].at - logs["a"].at).seconds
            """);
        Assert.Empty(result.Notes);
        var formulas = Formulas(Sheet(parts, "logs")).Values.Distinct().ToList();
        Assert.Equal(6, formulas.Count);
        Assert.All(formulas, f => Assert.Contains("*86400,3)/86400)", f));
        Assert.Contains("""((ROUND((INDEX(logs[at],MATCH("b",logs[id],0))-INDEX(logs[at],MATCH("a",logs[id],0)))*86400,3)/86400)*86400)""", Formulas(Sheet(parts, "values")).Values);

        (result, parts) = ExportBook(Columns + """
              - a, 2026-12-25 10:00:00.1234567, 2026-12-25 10:05:00.123, a
              - b, 2026-12-25 10:05:00.123, , a
            """);
        Assert.Contains(result.Notes, n => n.StartsWith("Some times are written finer than 10 µs", StringComparison.Ordinal));
        Assert.Single(result.Notes);
        Assert.All(Formulas(Sheet(parts, "logs")).Values, f => Assert.DoesNotContain("ROUND((", f.Replace("INT(ROUND(", "")));
    }

    // (A row of a log keeps 500 characters of the lines under it, and what searches such a cell or reads it to its end
    // reads it whole, from the file: the workbook holds the cell as it is kept, and LEN of it was 547 where the book has
    // 953, a text past the cut not found, with no note. Written as values. What reads its beginning, or a text made of
    // it as it is kept, is a formula as before. Found by Excel itself, of a book of Soro-Lab r28; DESIGN.md §11.466.)
    [Fact]
    public void What_reads_all_of_a_text_is_written_as_values_where_a_cell_holds_the_beginning_of_a_longer_one()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "long.log"), "2026-12-01 10:00:00 [INFO] head of the first\n" + new string('a', 400) + "\n" + new string('b', 400) + " needle\n2026-12-01 10:00:20 [INFO] short\n");
        File.WriteAllText(Path.Combine(dir, "short.log"), "2026-12-01 10:00:00 [INFO] head with a needle\n2026-12-01 10:00:20 [INFO] short\n");
        (ExportResult Result, List<string> Formulas) Exported(string file)
        {
            var target = Path.Combine(dir, file + ".xlsx");
            var result = XlsxExport.Write(new Workbook($$"""
                table app from "{{file}}.log"
                  format "{time:datetime} [{level}] {message}"
                  col long = len(message)
                  col found = message has "needle"
                  col tail = message ends "needle"
                  col end = right(message, 6)
                  col head = message starts "head"
                  col small = lower(message) has "needle"
                  col upper = upper(message)
                  col inUpper = upper has "NEEDLE"

                value n = count(app where message has "needle")
                """, dir), target);
            using var zip = ZipFile.OpenRead(target);
            var parts = zip.Entries.ToDictionary(e => e.FullName, e => { using var s = e.Open(); return XDocument.Load(s); });
            return (result, [.. Formulas(Sheet(parts, "app")).Values.Concat(Formulas(Sheet(parts, "values")).Values).Distinct()]);
        }

        var (cut, kept) = Exported("long");
        // (And a column made of the cell as it is kept, searched: of the 500 characters in the book and in Excel alike.)
        Assert.Equal(4, kept.Count);
        Assert.Contains(kept, f => f.Contains("FIND(UPPER(\"NEEDLE\")"));
        Assert.Contains(kept, f => f.Contains("LEFT("));
        Assert.Contains(kept, f => f.Contains("LOWER("));
        Assert.Contains(cut.Notes, n => n.Contains("'app.long'") && n.Contains("len(…) reads all of a text, and some cells of 'app.message' hold the beginning of a longer one"));
        Assert.Contains(cut.Notes, n => n.Contains("'app.found'") && n.Contains("`has` reads all of a text"));
        Assert.Contains(cut.Notes, n => n.Contains("'app.tail'") && n.Contains("`ends` reads all of a text"));
        Assert.Contains(cut.Notes, n => n.Contains("'app.end'") && n.Contains("right(…) reads all of a text"));
        Assert.Contains(cut.Notes, n => n.Contains("The value 'n'") && n.Contains("`has` reads all of a text"));

        var (whole, all) = Exported("short");
        Assert.Equal(9, all.Count);
        Assert.DoesNotContain(whole.Notes, n => n.Contains("reads all of a text"));
    }

    // (A time written in a formula has the part of its second as it is written, over 86400: what was finer than a
    // millisecond was left out, and a comparison with it, or how far a row is from it, was that much off. DESIGN.md §11.466.)
    [Fact]
    public void A_time_written_in_a_formula_has_every_digit_of_its_second()
    {
        var (_, parts) = ExportBook("""
            table t
              key id
              col at : datetime
              col fine = at > 2026-12-25 10:00:00.1234567
              col quarter = at > 2026-12-25 10:00:00.250
              col whole = at > 2026-12-25 10:00:00
              - a, 2026-12-25 10:00:00.200
            """);
        var formulas = Formulas(Sheet(parts, "t")).Values.ToList();
        Assert.Contains(formulas, f => f.Contains("(DATE(2026,12,25)+TIME(10,0,0)+(0.1234567/86400))"));
        Assert.Contains(formulas, f => f.Contains("(DATE(2026,12,25)+TIME(10,0,0)+(0.25/86400))"));
        Assert.Contains(formulas, f => f.Contains("(DATE(2026,12,25)+TIME(10,0,0))"));
    }

    [Fact]
    public void Texts_that_differ_in_capitals_alone_are_told_apart_with_EXACT()
    {
        var (result, parts) = ExportBook(Capitals);
        var formulas = Formulas(Sheet(parts, "t"));
        Assert.Equal("SUMPRODUCT(EXACT(t[組],t[[#This Row],[組]])*1)", formulas["E2"]);
        Assert.Equal("IF(EXACT(t[[#This Row],[組]],\"a\"),1,0)", formulas["F2"]);
        Assert.Equal("IF(NOT(EXACT(t[[#This Row],[組]],\"a\")),1,0)", formulas["G2"]);
        Assert.Equal("IF((t[[#This Row],[組]]=\"b\"),1,0)", formulas["H2"]);          // (as it always was: nothing to mistake)
        Assert.Equal("IF(EXACT(LEFT(t[[#This Row],[組]],1),\"a\"),1,0)", formulas["I2"]);
        Assert.Equal("INDEX(単価表[単価],MATCH(TRUE,INDEX(EXACT(単価表[品],t[[#This Row],[品]]),0),0))", formulas["J2"]);
        Assert.False(formulas.ContainsKey("K2"));
        Assert.Contains(result.Notes, n => n.Contains("'t.順'") && n.Contains("an order of its own"));
        Assert.Contains(result.Notes, n => n.Contains("組の数") && n.Contains("differ in capitals alone"));
    }

    [Theory]
    [InlineData("a", "A", true)]
    [InlineData("é", "é", true)]                 // one letter, and two
    [InlineData("co­op", "coop", true)]           // a soft hyphen
    [InlineData("straße", "STRASSE", true)]
    [InlineData("\uD800a", "\uD800A", true)]           // half a pair of surrogates is no text to normalize
    [InlineData("ア", "ｱ", false)]
    [InlineData("a", "b", false)]
    public void Which_texts_Excel_may_take_for_one(string a, string b, bool mistaken)
    {
        if (a != "ア") Assert.Equal(mistaken, ExcelSide.Mistaken(ExcelSide.Of(a), ExcelSide.Of(b)));
        Assert.Equal(mistaken || a == "ア", ExcelSide.Of(a, b).Blurred);              // (kana of two widths: more than Excel does, and no harm)
        Assert.False(ExcelSide.Mistaken(ExcelSide.Of(a), ExcelSide.Of(a)));
    }

    [Fact]
    public void Codes_that_COUNTIF_would_read_as_numbers_are_counted_by_their_places()
    {
        var (_, parts) = ExportBook("table t\n  key id\n  col 版 : text\n  col 名\n  - 1, 1, あ\n  - 2, 01, い\n\nvalue 版の数 = countDistinct(t.版)\nvalue 名の数 = countDistinct(t.名)\n");
        var formulas = Formulas(Sheet(parts, "values"));
        Assert.Contains("FREQUENCY", formulas["B2"]);
        Assert.Contains("COUNTIF", formulas["B3"]);
    }

    [Fact]
    public void A_cell_that_names_a_row_holds_its_key_as_the_key_column_does()
    {
        var (_, parts) = ExportBook("table 番号\n  key 番\n  col 番 : int\n  col 値 : number\n  - 1, 10\n  - 2, 20\n\ntable t\n  key id\n  col 番 : 番号\n  col 値 = 番.値\n  - 1, 2\n\nvalue 高い数 = count(t where 番.値 > 15)\n");
        var cell = Sheet(parts, "t").Descendants(Main + "c").Single(c => c.Attribute("r")!.Value == "B2");
        Assert.Null(cell.Attribute("t"));                                             // a number: as text MATCH did not find it
        Assert.Equal("2", cell.Element(Main + "v")!.Value);
        Assert.Contains("N(IF(1,MATCH(", Formulas(Sheet(parts, "values"))["B2"]);     // (INDEX of many places gives the first alone)
    }

    [Fact]
    public void An_empty_cell_is_neither_0_nor_false_nor_less_than_anything()
    {
        var (_, parts) = ExportBook("""
            table t
              key id
              col 量 : number
              col 日 : date
              col 零 = if(量 = 0, 1, 0)
              col 非零 = if(量 != 0, 1, 0)
              col 五 = if(量 = 5, 1, 0)
              col 写 = 量
              col 月 = 日.month
              - 1, 0, 2027-01-01
              - 2, ,

            value 小 = count(t where 量 < 10)
            value 小さくない = count(t where not 量 < 10)
            value 零 = count(t where 量 = 0)
            value 和 = sum(t.写 where 写 is not empty)
            value 数 = count(t.写)
            """);
        var t = Formulas(Sheet(parts, "t"));
        Assert.Equal("IF(AND(t[[#This Row],[量]]<>\"\",t[[#This Row],[量]]=0),1,0)", t["D2"]);
        Assert.Equal("IF(OR(t[[#This Row],[量]]=\"\",t[[#This Row],[量]]<>0),1,0)", t["E2"]);
        Assert.Equal("IF((t[[#This Row],[量]]=5),1,0)", t["F2"]);
        Assert.Equal("IF(t[[#This Row],[量]]=\"\",\"\",t[[#This Row],[量]])", t["G2"]);
        Assert.Equal("IF(t[[#This Row],[日]]=\"\",\"\",MONTH(t[[#This Row],[日]]))", t["H2"]);
        var values = Formulas(Sheet(parts, "values"));
        Assert.Equal("SUMPRODUCT((((t[量]<10)*(t[量]<>\"\")))*1)", values["B2"]);
        Assert.Equal("SUMPRODUCT((((t[量]>=10)*(t[量]<>\"\")))*1)", values["B3"]);
        Assert.Equal("SUMPRODUCT((((t[量]<>\"\")*(t[量]=0)))*1)", values["B4"]);
        Assert.Equal("SUMPRODUCT(((t[写]<>\"\"))*1,t[写])", values["B5"]);
        Assert.Equal("SUMPRODUCT((t[写]<>\"\")*1)", values["B6"]);
    }

    const string Fitted = """
        table 点
          col x : m
          col y : s
          col 残差 = y - 線.at(x)
          - 1, 2
          - 2, 4
          - 3, 5
          - 4, 8

        fit 線 from 点
          y y
          x x

        fit 原点 from 点
          y y
          x x
          through origin

        fit 一部 from 点
          y y
          x x
          where x > 1m


        """;

    // A fit's parts are Excel's own functions over the columns of its table (they agree with Excel: tools/Check-Xlsx.ps1,
    // DESIGN.md §11.188); a fit Excel's functions are not of is written as its numbers, and said.
    [Fact]
    public void A_fit_is_written_as_the_functions_of_Excel_that_find_it()
    {
        var (result, parts) = ExportBook(Fitted + """
            value 傾き = 線.slope
            value 切片 = 線.intercept
            value 相関 = 線.r
            value 誤差 = 線.slopeError
            value 原点の傾き = 原点.slope
            value 原点の切片の誤差 = 原点.interceptError
            value 逆 = 線.xAt(3s)
            value 一部の傾き = 一部.slope
            value 線そのもの = 線
            """);
        var values = Formulas(Sheet(parts, "values")).Values.ToList();
        Assert.Equal([
            "SLOPE(点[y],点[x])", "INTERCEPT(点[y],点[x])", "CORREL(点[y],点[x])", "INDEX(LINEST(点[y],点[x],TRUE,TRUE),2,1)",
            "INDEX(LINEST(点[y],点[x],FALSE),1)", "0"], values.Take(6));
        // (3s is a length of time, days in Excel: given the fit as its seconds, as the book takes it.)
        Assert.Matches(@"^\(\(\(\(3/86400\)\*86400\)-INTERCEPT\(点\[y\],点\[x\]\)\)/SLOPE\(点\[y\],点\[x\]\)\)$", values[6]);
        // (Of the rows a `where` keeps: the points picked by IF, the pair of an x and a y left out together. DESIGN.md §11.513.)
        Assert.Equal("SLOPE(IF(((点[x]>1)),点[y]),IF(((点[x]>1)),点[x]))", values[7]);
        Assert.Equal(8, values.Count);
        Assert.Equal("(点[[#This Row],[y]]-(SLOPE(点[y],点[x])*点[[#This Row],[x]]+INTERCEPT(点[y],点[x])))", Formulas(Sheet(parts, "点")).Values.First());
        Assert.Contains(result.Notes, n => n.Contains("'線そのもの'"));
        // (The fit as words, where it is a value of its own.)
        Assert.Contains("y = 1.9 s/m × x + 0 s (r = 0.9812, n = 4)", Sheet(parts, "values").Descendants(Main + "t").Select(t => t.Value));
    }

    // The line of one value of a `by` column, and a fit past empty cells: the points picked by IF, the errors without
    // LINEST, which takes no such thing; weighted, the numbers (DESIGN.md §11.513; against Excel: tools/Check-Xlsx.ps1).
    [Fact]
    public void A_fit_by_a_column_and_past_empty_cells_is_written_as_formulas()
    {
        const string Book = "table m\n  key id\n  col x\n  col y\n  col dev\n  col w\n  col est = byDev[dev].at(x)\n"
            + "  - 1, 1, 2.1, a, 1\n  - 2, 2, 3.9, a, 2\n  - 3, 3, 6.2, a, 1\n  - 4, 4, 7.8, b, 1\n  - 5, 5, 10.1, b, 2\n  - 6, , 12.2, b, 1\n  - 7, 7, 14.1, b, 1\n\n"
            + "fit byDev from m\n  y y\n  x x\n  by dev\n\nfit all from m\n  y y\n  x x\n\nfit heavy from m\n  y y\n  x x\n  weight w\n\n"
            + "value a = byDev[\"a\"].slope\nvalue left = all.skipped\nvalue error = all.slopeError\nvalue weighed = heavy.slope\n";
        var (result, parts) = ExportBook(Book);
        var values = Formulas(Sheet(parts, "values")).Values.ToList();
        Assert.Equal([
            "SLOPE(IF((m[dev]=\"a\")*(m[x]<>\"\"),m[y]),IF((m[dev]=\"a\")*(m[x]<>\"\"),m[x]))",
            "(ROWS(m[x])-SUMPRODUCT((m[x]<>\"\")*1))",
            "IFERROR(STEYX(IF((m[x]<>\"\"),m[y]),IF((m[x]<>\"\"),m[x]))/SQRT(DEVSQ(IF((m[x]<>\"\"),m[x]))),\"\")"], values);
        Assert.Contains(Formulas(Sheet(parts, "m")).Values, f => f.Contains("SLOPE(IF((m[dev]=m[[#This Row],[dev]])*(m[x]<>\"\"),m[y])"));
        Assert.Contains(result.Notes, n => n.Contains("'weighed'") && n.Contains("rows weighted"));
        Assert.DoesNotContain(result.Notes, n => n.Contains("byDev") || n.Contains("'all'"));
    }

    // An empty cell is no 0 in Soro (SR301), and is in Excel: a formula the book could not calculate is calculated
    // there anyway. Said, column by column and of a value (DESIGN.md §11.207).
    [Fact]
    public void A_formula_the_book_could_not_calculate_is_said_as_Excel_calculates_it_anyway()
    {
        var (result, _) = ExportBook("table 点\n  col k : int\n  col a : number\n  col b = a * 2\n  - 1, 1\n  - 2,\n  - 3,\n\nvalue s = sum(点.b)\n");
        Assert.Contains(result.Notes, n => n.StartsWith("'点.b': 2 cells are an error in the book (SR301") && n.Contains("an empty cell is 0 there"));
        Assert.Contains(result.Notes, n => n.StartsWith("The value 's' is an error in the book"));
        var (clean, _) = ExportBook("table 点\n  col a : number\n  col b = a * 2\n  - 1\n");
        Assert.DoesNotContain(clean.Notes, n => n.Contains("an error in the book"));
    }

    // Excel takes column names that differ only in capitals for one, and did not open a workbook with t2 and T2.
    [Fact]
    public void Columns_whose_names_differ_only_in_capitals_are_two_in_the_workbook()
    {
        var (result, parts) = ExportBook("table 点\n  col t2 : number\n  col T2 = t2 * 2\n  total T2\n  - 1\n  - 2\n");
        var columns = parts["xl/tables/table1.xml"].Descendants(Main + "tableColumn").Select(c => c.Attribute("name")!.Value).ToList();
        Assert.Equal(["t2", "T2 (2)"], columns);
        Assert.Equal(["t2", "T2 (2)"], Sheet(parts, "点").Descendants(Main + "c").Where(c => c.Attribute("r")!.Value.EndsWith("1") && c.Attribute("r")!.Value.Length == 2).Select(c => c.Value));
        var formulas = Formulas(Sheet(parts, "点"));
        Assert.Equal("(点[[#This Row],[t2]]*2)", formulas["B2"]);
        Assert.Equal("SUBTOTAL(109,点[T2 (2)])", formulas["B4"]);
        Assert.Contains(result.Notes, n => n.Contains("'点.T2' is 'T2 (2)' in the workbook"));
    }

    [Fact]
    public void A_code_written_with_a_0_before_its_digits_stays_text_on_the_sheet_of_a_view()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "book.soro"), """
            table 郵便
              key 番号, 月
              col 件数
              - "00123", 1月, 4
            view 一覧 from 郵便
              across 月
              show 件数
            """);
        var target = Path.Combine(dir, "book.xlsx");
        XlsxExport.Write(Workbook.Load(Path.Combine(dir, "book.soro")), target);
        using var zip = ZipFile.OpenRead(target);
        var parts = zip.Entries.ToDictionary(e => e.FullName, e => { using var s = e.Open(); return XDocument.Load(s); });
        var cells = Sheet(parts, "一覧").Descendants(Main + "c").Where(c => c.Attribute("r")!.Value.EndsWith('2')).ToList();
        Assert.Equal("00123", cells[0].Value);
        Assert.Equal("inlineStr", cells[0].Attribute("t")!.Value);
        Assert.Equal("4", cells[1].Value);
    }



    [Fact]
    public void Each_table_is_a_sheet_with_an_Excel_table_and_formulas_by_column_name()
    {
        var (result, parts) = Export("estimate/estimate.soro");
        Assert.Contains("役割別の金額", Assert.Single(result.Notes));         // the chart is written as its numbers, not drawn, and that is said
        Assert.Equal(["単価表", "明細", "役割別", "役割別の金額", "values", "checks"], parts["xl/workbook.xml"].Descendants(Main + "sheet").Select(s => s.Attribute("name")!.Value));

        // A calculated column: the same formula on every row, over the columns of that row by name.
        var formulas = Formulas(Sheet(parts, "明細"));
        Assert.Equal("(明細[[#This Row],[工数]]*明細[[#This Row],[単価]])", formulas["F2"]);
        Assert.Equal(formulas["F2"], formulas["F5"]);
        // 特価 ?? 役割.単価: the special price when there is one, else the rate of the row's role in the other table.
        Assert.Equal("IF(明細[[#This Row],[特価]]=\"\",INDEX(単価表[単価],MATCH(明細[[#This Row],[役割]],単価表[役割],0)),明細[[#This Row],[特価]])", formulas["E2"]);
        // The total row is the table's own.
        Assert.Equal("SUBTOTAL(109,明細[金額])", formulas["F6"]);

        var table = parts["xl/tables/table2.xml"].Root!;
        Assert.Equal("明細", table.Attribute("name")!.Value);
        Assert.Equal("A1:F6", table.Attribute("ref")!.Value);
        Assert.Equal("1", table.Attribute("totalsRowCount")!.Value);
        Assert.Equal(["品目", "役割", "工数", "特価", "単価", "金額"], table.Descendants(Main + "tableColumn").Select(c => c.Attribute("name")!.Value));
    }

    [Fact]
    public void A_value_is_a_named_cell_and_a_check_a_cell_that_is_true_when_it_holds()
    {
        var (_, parts) = Export("estimate/estimate.soro");
        var names = parts["xl/workbook.xml"].Descendants(Main + "definedName").ToDictionary(n => n.Attribute("name")!.Value, n => n.Value);
        Assert.Equal("'values'!$B$2", names["税率"]);
        Assert.Equal("'values'!$B$3", names["予算"]);

        var checks = Formulas(Sheet(parts, "checks"));
        Assert.Equal("(INDEX(明細[金額],MATCH(\"設計\",明細[品目],0))=960000)", checks["C2"]);
        Assert.Equal("((SUM(明細[金額])*(1+税率))<=予算)", checks["C3"]);
        // Excel calculates everything again when it opens the file.
        Assert.Equal("1", parts["xl/workbook.xml"].Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad")!.Value);
    }

    [Fact]
    public void A_pivot_is_formulas_that_total_its_source_for_the_rows_keys()
    {
        var (_, parts) = Export("pl/pl.soro");
        var formulas = Formulas(Sheet(parts, "損益"));
        // 売上 of a month: the amounts of the transactions of that month and that account.
        Assert.Equal("SUMPRODUCT((取引[月]=損益[[#This Row],[月]])*(取引[科目]=\"売上\")*取引[金額])", formulas["B2"]);
        Assert.Equal("(損益[[#This Row],[売上]]-損益[[#This Row],[原価]])", formulas["E2"]);
        // The month of a date is its text, as the month's own cells are.
        Assert.Equal("TEXT(取引[[#This Row],[日付]],\"yyyy-mm\")", Formulas(Sheet(parts, "取引"))["D2"]);
    }

    [Fact]
    public void What_has_no_plain_formula_is_written_as_values_and_named()
    {
        var (result, parts) = Export("budget/budget.soro");
        Assert.Equal(2, result.Notes.Count(n => n.Contains("written as values")));
        Assert.Contains(result.Notes, n => n.Contains("'月次.累計' is written as values"));
        Assert.Contains(result.Notes, n => n.Contains("'月次.三か月平均' is written as values") && n.Contains("last N"));
        var sheet = Sheet(parts, "月次");
        Assert.DoesNotContain("F2", Formulas(sheet).Keys);                                        // 累計
        Assert.Equal("540000", sheet.Descendants(Main + "c").Single(c => c.Attribute("r")!.Value == "F2").Element(Main + "v")!.Value);
    }

    [Fact]
    public void A_row_picked_of_another_table_is_said_by_its_word_when_written_as_values()
    {
        // (Its `where` is of the other table's rows: it was read as the asking table's, and said "the name '下限' is not known".)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "price.csv"), "下限,単価\n1,100\n10,90\n100,80\n");
        File.WriteAllText(Path.Combine(dir, "order.csv"), "品,数量\na,5\nb,50\n");
        const string book = "table 価格表 from \"price.csv\"\ntable 注文 from \"order.csv\"\n"
            + "  col 単価 = largest(価格表 where 下限 <= this.数量, 下限).単価\n"
            + "  col 最初 = first(価格表 where 下限 <= this.数量).単価\n";
        var result = XlsxExport.Write(new Workbook(book, dir), Path.Combine(dir, "b.xlsx"));
        Assert.Contains(result.Notes, n => n.Contains("'注文.単価' is written as values") && n.Contains("'largest(…)' picks one row"));
        Assert.Contains(result.Notes, n => n.Contains("'注文.最初' is written as values") && n.Contains("'first(…)' picks one row"));
        Assert.DoesNotContain(result.Notes, n => n.Contains("is not known"));
    }

    [Fact]
    public void The_middle_value_of_matching_rows_is_an_array_formula_in_its_own_cell()
    {
        var (_, parts) = Export("bench/bench.soro");
        var cell = Sheet(parts, "比較").Descendants(Main + "c").Single(c => c.Attribute("r")!.Value == "C2").Element(Main + "f")!;
        Assert.Equal("array", cell.Attribute("t")!.Value);
        Assert.Equal("C2", cell.Attribute("ref")!.Value);
        Assert.Contains("MEDIAN(IF((計測[題材]=比較[[#This Row],[題材]])*((計測[版]=基準))*(計測[時間]<>\"\"),計測[時間]))", cell.Value);
    }

    [Fact]
    public void The_sample_that_uses_every_way_of_writing_calculates_and_exports_whole()
    {
        var wb = Workbook.Load(SamplePath("orders/orders.soro"));
        Assert.Empty(wb.Diagnostics);
        Assert.All(wb.Checks, c => Assert.True(c.Passed));

        var (result, parts) = Export("orders/orders.soro");
        Assert.Empty(result.Notes);                                  // every column has a formula
        var formulas = Formulas(Sheet(parts, "受注"));
        // A row found by two key columns, without an array formula.
        Assert.Contains(formulas.Values, f => f == "INDEX(目標[目標額],MATCH(1,INDEX((目標[月]=受注[[#This Row],[月]])*(目標[担当]=受注[[#This Row],[担当]]),0),0))");
        Assert.Contains(formulas.Values, f => f == "IF((受注[[#This Row],[金額]]>=大口),\"大口\",\"通常\")");
    }

    [Fact]
    public void A_table_of_several_sources_is_written_as_values_and_every_tab_is_a_sheet()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "app"));
        File.WriteAllText(Path.Combine(dir, "app", "web.log"), "{\"timestamp\":\"2027-01-05 10:00:00\",\"level\":\"Info\",\"message\":\"started\"}\n");
        File.WriteAllText(Path.Combine(dir, "db.csv"), "日時,エラー内容,code\n2027-01-05 10:00:03,connection lost,57\n");
        const string book = """
            page まとめ
              # まとめ

              行は {{ count(全体) }} 件。

              {{ 全体 show 内容, 長さ }}

            table 全体 from "app/web.log" as web, "db.csv" as db
              col 時刻
                of web = timestamp
                of db = 日時
              col 内容
                of web = message
                of db = エラー内容
              col 長さ = len(内容)

            chart 長さ別 from 全体
              kind bar
              y 長さ
            """;
        var wb = new Workbook(book, dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        // The rows of two sources, one after the other, are no table of the workbook: its columns are values (it fell
        // with "The given key 'Soro.TableData' was not present in the dictionary").
        var target = Path.Combine(dir, "book.xlsx");
        var result = XlsxExport.Write(wb, target);
        Assert.Contains(result.Notes, n => n.Contains("columns are written as values, not as formulas ('全体.時刻', '全体.内容'") && n.Contains("several sources"));
        using var zip = ZipFile.OpenRead(target);
        var parts = zip.Entries.ToDictionary(e => e.FullName, e => { using var s = e.Open(); return XDocument.Load(s); });
        // The sheets in the order of the preview's tabs: as they are written (a page at the head of the book first).
        Assert.Equal(["まとめ", "全体", "長さ別"], parts["xl/workbook.xml"].Descendants(Main + "sheet").Select(s => s.Attribute("name")!.Value));
        Assert.Contains("|7", Text(Sheet(parts, "長さ別")));
        Assert.EndsWith("|15", Text(Sheet(parts, "長さ別")));
        // A page: its text as it is read, what it quotes put in; the table in it a cell to a column, without the line
        // under its names, a number a number.
        Assert.Equal("まとめ|行は 2 件。|内容|長さ|started|7|connection lost|15", Text(Sheet(parts, "まとめ")));
        var heading = Sheet(parts, "まとめ").Descendants(Main + "r").First().Element(Main + "rPr")!;
        Assert.NotNull(heading.Element(Main + "b"));
        Assert.Equal("18", heading.Element(Main + "sz")!.Attribute("val")!.Value);
        // As Markdown, from its tab: the same text.
        Assert.Equal("# まとめ\n\n行は 2 件。\n\n| 内容 | 長さ |\n|---|---:|\n| started | 7 |\n| connection lost | 15 |\n", CsvExport.Page(wb, wb.Decl.Pages[0]));

        // A view: its rows as values, beside the table it is read off.
        var (_, budget) = Export("budget/budget.soro");
        Assert.Equal(["月次", "月別", "累計の推移"], budget["xl/workbook.xml"].Descendants(Main + "sheet").Select(s => s.Attribute("name")!.Value).Where(n => n is "月次" or "月別" or "累計の推移"));
        Assert.StartsWith("科目|", Text(Sheet(budget, "月別")));
    }

    static string Text(XDocument sheet) => string.Join("|", sheet.Descendants(Main + "c").Select(c => c.Descendants(Main + "t").Any() ? string.Concat(c.Descendants(Main + "t").Select(t => t.Value)) : c.Element(Main + "v")?.Value ?? ""));
    [Fact]
    public void The_columns_written_as_values_are_told_a_note_to_a_reason()
    {
        // (A note to a column was 273 of them for a book of one log with eleven subsets. DESIGN.md §11.378.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "名,額\nx,1\ny,2\nz,3\n");
        var wb = new Workbook("table 明細 from \"a.csv\"\n  col 倍 = 額 * 2\n  subset 大 where 額 > 1\n  subset 小 where 額 < 3\n", dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var notes = XlsxExport.Write(wb, Path.Combine(dir, "book.xlsx")).Notes;
        var said = Assert.Single(notes, n => n.Contains("written as values"));
        Assert.Contains("every column of '大', '小'", said);
        Assert.DoesNotContain("'大.", said);
        // One column alone is named, as ever.
        var one = new Workbook("table 明細 from \"a.csv\"\n  col 前 = prev(額)\n", dir);
        Assert.Contains(XlsxExport.Write(one, Path.Combine(dir, "one.xlsx")).Notes, n => n.StartsWith("'明細.前' is written as values, not as a formula: ", StringComparison.Ordinal));
    }



    [Fact]
    public void The_markdown_of_a_page_is_rich_text_as_it_is_rendered_not_its_marks()
    {
        var dir = TestDirs.New();
        const string book = """
            page 所見
              ## 何が起きたか

              **太字** と *斜体* と `コード` と [リンク](https://example.com) と \*そのまま\*。

              - 一つ目
                - 中の **項目**
              1. 番号
              > 引用
            """;
        var target = Path.Combine(dir, "book.xlsx");
        XlsxExport.Write(new Workbook(book, dir), target);
        using var zip = ZipFile.OpenRead(target);
        using var s = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var sheet = XDocument.Load(s);
        Assert.Equal("何が起きたか|太字 と 斜体 と コード と リンク と *そのまま*。|• 一つ目|  • 中の 項目|1. 番号|引用", Text(sheet));
        // Each run drawn as the mark says.
        var runs = sheet.Descendants(Main + "r").GroupBy(r => r.Element(Main + "t")!.Value).ToDictionary(g => g.Key, g => g.First().Element(Main + "rPr")!, StringComparer.Ordinal);
        bool Has(string run, string part) => runs[run].Element(Main + part) != null;
        Assert.True(Has("何が起きたか", "b"));
        Assert.Equal("15", runs["何が起きたか"].Element(Main + "sz")!.Attribute("val")!.Value);
        Assert.True(Has("太字", "b"));
        Assert.True(Has("斜体", "i") && !Has("斜体", "b"));
        Assert.Equal("Consolas", runs["コード"].Element(Main + "rFont")!.Attribute("val")!.Value);
        Assert.True(Has("リンク", "u") && Has("リンク", "color"));
        Assert.True(Has("項目", "b"));
        Assert.True(Has("引用", "i"));
        Assert.False(Has(" と ", "b"));
        Assert.Equal("11", runs[" と "].Element(Main + "sz")!.Attribute("val")!.Value);
    }

    [Theory]
    [InlineData(1, "A")]
    [InlineData(26, "Z")]
    [InlineData(27, "AA")]
    [InlineData(703, "AAA")]
    public void Columns_are_lettered_as_a_spreadsheet_letters_them(int column, string name) =>
        Assert.Equal(name, XlsxExport.ColumnName(column));

    [Fact]
    public void A_column_a_table_does_not_show_is_written_and_hidden()
    {
        var (_, parts) = Export("outline/outline.soro");
        // 売上 shows 日付, 地域, 担当, 商品, 金額: 原価 (F) and 月 (G) are in the sheet, for the formulas, and hidden.
        var sheet = Sheet(parts, "売上").ToString();
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(sheet, "<col [^>]*hidden=\"1\"").Count);
        Assert.Matches("<col min=\"6\" max=\"6\"[^>]*hidden=\"1\"", sheet);
        Assert.DoesNotMatch("<col min=\"5\" max=\"5\"[^>]*hidden=\"1\"", sheet);
    }
}
