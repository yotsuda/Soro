using System.Text;

namespace Soro.Tests;

/// <summary>
/// A table whose files are none (DESIGN.md §11.283): of no rows, with the columns its own lines name; a mistake unless the
/// table says its files may not be there, `table helm? from …`. A book kept for every case reads what a product may
/// write, and a customer sends some of it.
/// </summary>
public class AbsentFilesTests
{
    const string Reading = "folder logs \"Logs\"\n"
        + "table app{0} from logs \"app*.log\"\n  format \"{{時刻:datetime}} [{{重さ:level}}] {{内容}}\"\n  col 失敗 = 内容 has \"failed\"\n"
        + "table jobs{0} from logs \"*_Execution.log\"\n  col timeStamp : datetime\n  col jobId : text\n  col message : text\n"
        + "table svc from logs \"svc.log\"\n  format \"{{時刻:datetime}} [{{重さ:level}}] {{内容}}\"\n"
        + "table 全体 from app, jobs, svc\n  col 元 = source()\n  col 時刻\n    jobs = timeStamp\n  col 内容\n    jobs = message\n  sort 時刻\n"
        + "pivot 日別 from app\n  rows 日 = 時刻.date\n  col 失敗数 = count(where 失敗)\n"
        + "check count(app where 失敗) = 0\n";

    static string Folder()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "Logs"));
        File.WriteAllText(Path.Combine(dir, "Logs", "svc.log"), "2026-12-01 10:00:00 [INFO] up\n2026-12-01 10:00:30 [ERROR] down\n", new UTF8Encoding(false));
        return dir;
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n");

    // One kind of log a customer did not send was an error of the table and of every formula that read a column of it.
    [Fact]
    public void Files_that_may_not_be_there_are_a_table_of_no_rows()
    {
        var wb = new Workbook(string.Format(Reading, "?"), Folder());
        Assert.Empty(wb.Diagnostics);
        Assert.True(Assert.Single(wb.Checks).Passed);
        Assert.Equal(0, wb.FindTable("app")!.RowCount);
        Assert.Equal(2, wb.FindTable("全体")!.RowCount);
        Assert.Contains("=> 0", Asked(wb, "count(jobs where jobId != empty)"));
        Assert.Contains("(no file)", wb.FindTable("app")!.Origin);
        // A name none of its lines says is unknown, as of any table: said, with the columns it has.
        var other = new Workbook(string.Format(Reading, "?") + "check count(jobs where robotName = \"x\") = 0\n", Folder());
        Assert.Contains("unknown name 'robotName' (columns of 'jobs': timeStamp, jobId, message", Assert.Single(other.Diagnostics, d => d.Severity == Severity.Error).Message);
        // Once the files are there, they are read.
        var dir = Folder();
        File.WriteAllText(Path.Combine(dir, "Logs", "app1.log"), "2026-12-01 09:00:00 [ERROR] login failed\n", new UTF8Encoding(false));
        var there = new Workbook(string.Format(Reading, "?"), dir);
        Assert.Equal(1, there.FindTable("app")!.RowCount);
        Assert.False(Assert.Single(there.Checks).Passed);
    }

    // "None of them after that line" of a log the case has not, and of rows a condition keeps none of today: the count
    // is nought. A table of no rows had no column of times, and `after` was a mistake there.
    [Fact]
    public void A_table_of_no_rows_has_the_column_of_times_the_book_says()
    {
        var wb = new Workbook(string.Format(Reading, "?")
            + "table 致命 from svc\n  where 重さ = \"Fatal\"\n"
            + "check count(app where 失敗 after first(svc)) = 0\n"
            + "check count(jobs where message has \"x\" before last(svc)) = 0\n"
            + "check count(致命 around first(svc).時刻 within 1min) = 0\n"
            + "check count(全体 where 元 = \"app\" after first(svc)) = 0\n", Folder());
        Assert.Empty(wb.Diagnostics);
        Assert.All(wb.Checks, c => Assert.True(c.Passed));
        Assert.Contains("app: no rows", Asked(wb, "app overview"));
    }

    // Without the `?` it is a mistake, said once, with the `?` to write: a pattern mistyped is not taken for no rows.
    [Fact]
    public void A_table_that_finds_no_file_is_a_mistake_said_once()
    {
        var wb = new Workbook(string.Format(Reading, ""), Folder());
        var said = wb.Diagnostics.Where(d => d.Severity == Severity.Error).ToList();
        Assert.Equal(2, said.Count);
        Assert.All(said, d => Assert.Equal("SR222", d.Code));
        Assert.Contains("no file matches 'Logs/app*.log'", said[0].Message);
        Assert.Contains("`table app? from …`", said[0].Message);
        Assert.Equal(2, wb.FindTable("全体")!.RowCount);
    }

    [Fact]
    public void Only_a_table_that_reads_files_may_be_absent()
    {
        var made = new Workbook("table a\n  col x : int\n  - 1\ntable b? from a\n", TestDirs.New());
        Assert.Contains("`table b?` is of a table that reads files", Assert.Single(made.Diagnostics, d => d.Severity == Severity.Error).Message);
    }

    // The book kept for every case, used by the book of one: of the case's folder, some kinds missing.
    [Fact]
    public void A_book_used_reads_what_the_case_has()
    {
        var dir = Folder();
        File.WriteAllText(Path.Combine(dir, "reading.soro"), string.Format(Reading, "?").Replace("folder logs \"Logs\"\n", ""), new UTF8Encoding(false));
        var wb = new Workbook("use \"reading.soro\"\nfolder logs \"Logs\"\n", dir);
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(2, wb.FindTable("全体")!.RowCount);
    }
}
