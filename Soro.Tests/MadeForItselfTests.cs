namespace Soro.Tests;

/// <summary>
/// What the book makes for itself is said nowhere: the column a pivot tells its rows in time by (`time: began`), and the
/// pair with every row that a pair with a `where` is kept of (`NAME_whole`). And a pair with a `where` is a pair still:
/// what is said of a pair is said of it.
/// </summary>
public class MadeForItselfTests
{
    static string Lf(string text) => text.Replace("\r\n", "\n");

    const string Logs = """
        table logs from "logs.csv"
          col time: datetime

        """;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "logs.csv"), "time,file,level,ms,msg\n2026-01-01T10:00:00,a.log,Info,5,start job\n2026-01-01T10:00:05,a.log,Error,7,failed one\n2026-01-01T10:00:09,b.log,Error,2,failed two\n"
            + "2026-01-01T10:00:20,a.log,Info,4,end job\n2026-01-01T11:00:00,b.log,Info,9,start job\n2026-01-01T11:00:03,b.log,Error,1,failed three\n2026-01-01T11:00:30,b.log,Info,3,end job\n"
            + "2026-01-01T12:00:00,a.log,Info,8,start job\n2026-01-01T12:00:04,a.log,Warn,6,slow\n");
        // (The same but for when the first row of a.log was written.)
        File.WriteAllText(Path.Combine(dir, "logs2.csv"), File.ReadAllText(Path.Combine(dir, "logs.csv")).Replace("2026-01-01T10:00:00,a.log", "2026-01-01T09:59:59,a.log"));
        return dir;
    }

    [Fact]
    public void A_compare_of_two_pivots_holds_no_column_the_book_made_against_another()
    {
        var wb = new Workbook(Lf(Logs) + Lf("""
            table logs2 from "logs2.csv"
              col time: datetime
            pivot a from logs
              rows file
              col n = count()
            pivot b from logs2
              rows file
              col n = count()
            compare ab from a with b on file
            table joined from a
              join b on file
            """), Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        string report = TextReport.Render(wb);
        Assert.DoesNotContain("began", report);
        Assert.Contains("2 the same", report);
        Assert.DoesNotContain("began", wb.Query("ab"));
        Assert.DoesNotContain("began", wb.Query("joined"));
        // (`show *` in a question: every column one may write, and none the book made. It was refused, "cannot read
        // '*'", and this line held of the refusal. DESIGN.md §11.460.)
        Assert.Contains("b.n", wb.Query("ab show *"));
        Assert.DoesNotContain("began", wb.Query("ab show *"));
    }

    [Fact]
    public void What_a_table_does_not_show_is_not_shown_beside_the_rows_joined_to_it_either()
    {
        var wb = new Workbook(Lf(Logs) + Jobs + Lf("""
            table owners
              key file
              col owner : text
              hidden col code = upper(owner)
              - a.log, ann
              - b.log, bob
            table owned from jobs
              join owners on file
              col long = ms > 5
            table all from jobs
              join owners on file
              show *
            """), Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // The pair shows what it is by, its two times and its `col`s, not the columns of the row that begins; the table
        // of owners does not show `code`. Beside each other they showed all of both.
        Assert.Equal(["s", "e", "took", "owner", "long"], wb.FindTable("owned")!.Shown.Select(c => c.Name));
        // (Said, they are shown; and a question shows them by `*`, the named one at its own place.)
        Assert.Contains("code", wb.FindTable("all")!.Shown.Select(c => c.Name));
        Assert.Contains("msg", wb.FindTable("all")!.Shown.Select(c => c.Name));
        string every = wb.Query("owned show long, *").Split('\n')[1];
        Assert.Matches(@"^\s*long\s+time\s+file\s.*\bcode\b", every);
        Assert.Contains("no column of 'owned' has a name like 'z*'", wb.Query("owned show z*"));
        // (A `*` between two names is a product still.)
        Assert.Contains("ms*2", wb.Query("logs show ms*2"));
    }

    // (A pivot that could not be made has no column but the one it keeps for itself, when each of its rows began: an
    // empty line stood under it where the names of its columns are, and "columns: " with none. Found by reading the books
    // of Soro-Lab's trials with the build before and the build now, tools/Compare-Checks.ps1 -Full; DESIGN.md §11.462.)
    [Fact]
    public void A_pivot_that_could_not_be_made_has_no_line_of_columns_under_it()
    {
        var wb = new Workbook(Lf(Logs) + "pivot p from logs\n  rows file\n  cell count()\npivot q from logs\n  rows file\n  col n = count()\n", Dir());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR225");
        Assert.Contains("pivot p: 0 rows from logs\n\npivot q:", TextReport.Render(wb).ReplaceLineEndings("\n"));
        Assert.DoesNotContain("columns: \n", TextReport.Render(wb, maxRows: 0).ReplaceLineEndings("\n"));
    }

    const string Eps = "pair eps from logs\n  run began to ended gap 10min\n  col n = count()\n";
    const string Jobs = "pair jobs from logs\n  start s = msg has \"start\"\n  end e = msg has \"end\"\n  col took = e - s\n";

    [Fact]
    public void A_pair_with_a_where_is_said_as_the_pair_it_is()
    {
        var wb = new Workbook(Lf(Logs) + Eps + "  where count(eps) > 1 and n > 2\n" + Jobs + "  where e is not empty\n", Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        string report = TextReport.Render(wb);
        Assert.DoesNotContain("_whole", report);
        Assert.Contains("pair eps: 2 rows from logs", report);
        Assert.Contains("pair jobs: 2 rows from logs", report);
        Assert.DoesNotContain("_whole", wb.Explain("first(eps).n"));
        Assert.DoesNotContain("_whole", wb.Query("eps"));
        Assert.DoesNotContain("_whole", wb.Query("eps where nosuch > 1"));

        // What is wrong with its `where` is said by the words written.
        var wrong = new Workbook(Lf(Logs) + Eps + "  where count(eps) > 1 and nosuch > 1\n", Dir());
        Assert.Contains(wrong.Diagnostics, d => d.Message.Contains("nosuch"));
        Assert.DoesNotContain(wrong.Diagnostics, d => d.Message.Contains("_whole"));
        Assert.Contains(wrong.Diagnostics, d => d.Message.Contains("`where count(eps) > 1 and nosuch > 1`"));
    }

    [Fact]
    public void In_its_own_where_the_pairs_name_has_the_columns_written_under_it()
    {
        // (Every row of the pair, with what the pair calculates of each: two of the three took 20s or more.)
        var wb = new Workbook(Lf(Logs) + Jobs + "  col lasted = took ?? 0s\n  col long = lasted >= 20s\n  where count(jobs where took >= 20s) = 2 and count(jobs where long) = 2 and took > 25s\n", Dir());
        Assert.Equal("", string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error)));
        Assert.Contains("=> 1", wb.Query("count(jobs)"));
        Assert.Contains("=> 0:00:30", wb.Query("first(jobs).took"));
        Assert.DoesNotContain("_whole", TextReport.Render(wb));
    }

    [Fact]
    public void A_key_named_as_a_word_of_the_grammar_is_no_book_that_cannot_be_opened()
    {
        // (The names a pivot's keys have in its source are put into its `where` by their letters: a key `empty` went
        // where the word stands, `is not empty`, and what was thrown was caught by nothing. Random edits, number 1799.)
        var wb = new Workbook(Lf(Logs) + "value v = max(logs where msg is not empty by (empty), count())\n", Dir());
        // (One group, of the rows that hold nothing there: all nine.)
        Assert.Contains("=> 9", wb.Query("v"));
        // A key `word` beside the word: `has word "job"` is the word, as it is written.
        var words = new Workbook(Lf(Logs) + "pivot p from logs\n  rows word = level\n  col n = count()\n  where msg has word \"job\"\n", Dir());
        Assert.Equal("", string.Join("\n", words.Diagnostics.Where(d => d.Severity == Severity.Error)));
        Assert.Contains("=> 5", words.Query("sum(p.n)"));
        // And a key by another name is still read by it in the pivot's `where`.
        var named = new Workbook(Lf(Logs) + "pivot p from logs\n  rows kind = level\n  col n = count()\n  where kind = \"Error\"\n", Dir());
        Assert.Equal("", string.Join("\n", named.Diagnostics.Where(d => d.Severity == Severity.Error)));
        Assert.Contains("=> 3", named.Query("sum(p.n)"));
    }

    [Fact]
    public void A_row_of_two_tables_is_told_by_where_the_first_has_it()
    {
        // (By the first column that takes from another table, it was: of a join `on a = b` of two names, and of a compare,
        // whose columns stand side by side, that one takes from the table joined alone, and a row of both was at
        // logs2.csv, a row of the first alone at logs.csv. DESIGN.md §11.457.)
        var dir = Dir();
        File.AppendAllText(Path.Combine(dir, "logs2.csv"), "2026-01-01T12:30:00,a.log,Info,1,extra\n");
        var wb = new Workbook(Lf(Logs) + Lf("""
            table logs2 from "logs2.csv"
              col time: datetime
              col m2 = msg
            table joined from logs
              left join logs2 on msg = m2
              col place = at
            table named from logs
              left join logs2 on msg
              col place = at
            compare c from logs with logs2 on msg
              col place = at
            """), dir);
        Assert.Equal("", string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error && d.Code != "SR401")));
        foreach (var table in new[] { "joined", "named" })
        {
            Assert.Contains("=> 0", wb.Query($"count({table} where place has \"logs2.csv\")"));
            Assert.Contains("logs.csv:2", wb.Query($"first({table}).place"));
        }
        // (The one row the second has alone is where the second has it; the nine others where the first does.)
        Assert.Contains("=> 1", wb.Query("count(c where place has \"logs2.csv\")"));
        Assert.Contains("=> 9", wb.Query("count(c where place has \"logs.csv\")"));
        Assert.Contains("logs2.csv:11", wb.Query("first(c where state = \"only in logs2\").place"));
        Assert.Contains("\"differs\"", wb.Explain("c[\"logs.csv:2\"].state"));
    }

    [Fact]
    public void What_a_pair_has_its_source_calculate_is_no_column_of_a_join_or_a_sheet_of_its_own()
    {
        // (A join and a compare of the table a pair is made from took the columns the pair has it calculate, `jobs_s`,
        // as their own: listed, shown, written to Excel. And the pair with every row, of a pair with a `where`, was a
        // sheet of the workbook, `jobs_whole`. DESIGN.md §11.457.)
        var dir = Dir();
        var wb = new Workbook(Lf(Logs) + "table logs2 from \"logs2.csv\"\n  col time: datetime\n" + Jobs + "  where e is not empty and count(jobs) > 1\n" + Eps.Replace("pair eps from logs", "pair eps from logs2")
            + "table joined from logs\n  left join logs2 on msg\ncompare c from logs with logs2 on msg\npivot byFile from logs\n  rows file\n  col n = count()\ntable timed from byFile\n  join logs2 on file\n", dir);
        Assert.Equal("", string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error && d.Code != "SR401")));
        foreach (var name in new[] { "joined", "c" })
        {
            var columns = wb.Tables.First(t => t.Name == name).Columns.Select(c => c.Name).ToList();
            Assert.DoesNotContain(columns, c => c.StartsWith("jobs_", StringComparison.Ordinal) || c.Contains("eps_", StringComparison.Ordinal));
            Assert.Contains("logs2.ms", columns);
        }
        Assert.DoesNotContain("jobs_", TextReport.Render(wb));
        // (Nor a column the preview offers to show again, of the table the pair is made from.)
        foreach (var name in new[] { "logs", "logs2", "joined", "c" }) Assert.Empty(GridEditor.Hidden(wb.Tables.First(t => t.Name == name)));
        // (What the first table works out for itself stays, unseen: the rows of a pivot joined to something are told in
        // time by when they began.)
        // (The five rows of a.log, which began at 10:00:00; by the times of logs2 it would be the one of 09:59:59.)
        Assert.Contains("=> 5", wb.Query("count(timed where before 2026-01-01T10:00:05)"));

        string target = Path.Combine(dir, "book.xlsx");
        var result = XlsxExport.Write(wb, target);
        using var zip = System.IO.Compression.ZipFile.OpenRead(target);
        using var reader = new StreamReader(zip.GetEntry("xl/workbook.xml")!.Open());
        string sheets = reader.ReadToEnd();
        Assert.Contains("name=\"jobs\"", sheets);
        Assert.DoesNotContain("_whole", sheets);
        Assert.DoesNotContain(result.Notes, n => n.Contains("_whole", StringComparison.Ordinal));
    }

    [Fact]
    public void How_a_cell_came_to_be_is_said_by_what_the_book_wrote()
    {
        // The two times of a pair with a `where`, which its source calculates for it: by the pair's name.
        var pair = new Workbook(Lf(Logs) + Jobs + "  where e is not empty and count(jobs) > 1\n" + Eps + "  where n > 0 and count(eps) > 1\n", Dir());
        Assert.Equal("", string.Join("\n", pair.Diagnostics.Where(d => d.Severity == Severity.Error)));
        foreach (var cell in new[] { "first(jobs).s", "first(jobs).e", "first(eps).began", "first(eps).ended" })
            Assert.DoesNotContain("_whole", pair.Explain(cell));
        Assert.Contains("'jobs_s' of 'logs'", pair.Explain("first(jobs).s"));

        // The two columns of a compare, and of one with a `where`: the same table once, by the row asked, and by no
        // formula the book cannot write.
        var dir = Dir();
        const string both = "table logs2 from \"logs2.csv\"\n  col time: datetime\ncompare c from logs with logs2 on msg\n";
        foreach (var where in new[] { "", "  where state != \"same\" and count(c) > 0\n" })
        {
            var wb = new Workbook(Lf(Logs) + both + where + "table d from c\n  where differs has \"time\"\n", dir);
            Assert.Equal("", string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error && d.Code != "SR401")));
            string state = wb.Explain("first(c).state"), differs = wb.Explain("first(d).differs");
            Assert.StartsWith("c row 1, state is how the rows of 'logs' and 'logs2' agree", state);
            Assert.DoesNotContain("compared()", state);
            Assert.DoesNotContain("of 'c'", state);
            Assert.StartsWith("d row 1, differs is 'differs' of 'c':\nc row 1, differs is the columns in which", Lf(differs));
            Assert.Contains("logs2.time = 2026-01-01 09:59:59", differs);
        }
    }

    [Fact]
    public void What_a_quote_was_worked_out_from_names_no_table_the_book_made()
    {
        // (The footnote of a page written out with its sources: the pair's lines twice, of 2 rows and of 3, and
        // "`c_whole.state` = `compared()`; table `c_whole`: 10 rows". DESIGN.md §11.457.)
        var wb = new Workbook(Lf(Logs) + "table logs2 from \"logs2.csv\"\n  col time: datetime\n" + Jobs + "  where e is not empty and count(jobs) > 1\n"
            + "compare c from logs with logs2 on msg\n  where state != \"same\" and count(c) > 0\n", Dir());
        string jobs = wb.SourcesOf("count(jobs)"), c = wb.SourcesOf("count(c)");
        Assert.Equal("`count(jobs)`: `pair jobs from logs` `where e is not empty and count(jobs) > 1`: 2 rows; `table logs from \"logs.csv\"`: 9 rows.", jobs);
        Assert.DoesNotContain("_whole", c);
        Assert.DoesNotContain("compared()", c);
        Assert.Contains("`table logs2 from \"logs2.csv\"`: 9 rows", c);
        Assert.Contains("`table logs from \"logs.csv\"`: 9 rows", c);
    }

    [Fact]
    public void What_an_aggregate_works_out_of_its_groups_is_said_by_the_words_written()
    {
        var wb = new Workbook(Lf(Logs) + "value x = max(logs by file, sum(msg))\nvalue z = max(logs by level having count() > 1, sum(ms) / (count() - 3))\n", Dir());
        var wrong = wb.Diagnostics.Where(d => d.Severity == Severity.Error).ToList();
        Assert.Equal(["SR303", "SR304"], wrong.Select(d => d.Code).Order());
        // (The column made for the formula, `sum_msg`, stands nowhere in the book.)
        Assert.All(wrong, d => Assert.Null(d.Column));
        Assert.Contains(wrong, d => d.Table == "logs by file, sum(msg)");
        Assert.Contains(wrong, d => d.Table == "logs by level having count() > 1, sum(ms) / (count() - 3)");
    }

    [Fact]
    public void What_is_said_of_a_pair_is_said_of_one_with_a_where()
    {
        var dir = Dir();
        // (A row that ends what no row began, before the others.)
        File.WriteAllText(Path.Combine(dir, "logs.csv"), File.ReadAllText(Path.Combine(dir, "logs.csv")).Replace("time,file,level,ms,msg\n", "time,file,level,ms,msg\n2026-01-01T09:00:00,a.log,Info,1,end job\n"));
        string Lost(string where) => string.Join("\n", new Workbook(Lf(Logs) + Jobs + where, dir).Diagnostics.Where(d => d.Code == "SR262").Select(d => d.Message));
        Assert.Contains("in no row of 'jobs'", Lost(""));
        Assert.Equal(Lost(""), Lost("  where e is not empty\n"));

        // Runs `by file` that the time alone would make fewer of: said on the line of the pair.
        string ByFile(string where) => Lf(TextReport.Render(new Workbook(Lf(Logs) + Eps.Replace("  run", "  by file\n  run") + where, Dir()))).Split('\n').First(l => l.StartsWith("pair eps", StringComparison.Ordinal));
        Assert.Contains("by the time alone", ByFile(""));
        Assert.Contains("by the time alone", ByFile("  where n > 0\n"));

        // A count by the time alone, over the rows of every file, under a pair `by file` (SR318).
        string OfEvery(string where) => string.Join("\n", new Workbook(Lf(Logs) + Jobs.Replace("  start", "  by file\n  start") + "  col errors = count(logs where level = \"Error\" during this)\n".Replace("where level = \"Error\" ", "") + where, Dir()).Diagnostics.Where(d => d.Code == "SR318").Select(d => d.Message));
        Assert.Contains("goes by the time alone", OfEvery(""));
        // (Of the rows it keeps: two of the three.)
        Assert.Contains("where 'jobs' is `by file`: on 1 of its 2 rows", OfEvery("  where e is not empty\n"));
    }
}
