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
        Assert.DoesNotContain("began", wb.Query("ab show *"));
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
