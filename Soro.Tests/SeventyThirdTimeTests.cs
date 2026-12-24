using Microsoft.Data.Sqlite;

namespace Soro.Tests;

/// <summary>
/// The 73rd trial (DESIGN.md §11.318), of a driver's service log and its SQLite database: a level of a format takes the
/// `:` or `!` a log writes after it; the time written before its day is read; `int()` as `: int` and `{n:int}`; what a
/// table hides stays hidden in a table made of it that hides more; times in microseconds since 1970 (`unixus`); a text
/// of a database that a program in C ended with NULs.
/// </summary>
public class SeventyThirdTimeTests
{
    const string Log = """
        [09:29:25.348 2026/09/11]INFO: [nvtopps::InitImpl::InitImpl]: nvtopps initialize... (session 0)
        [09:29:29.897 2026/09/11]INFO: [nvtopps::InitImpl::InitImpl]: NvapiAdapter initialized (attempts: 5)
        [09:29:30.112 2026/09/11]ERROR! [jpac::JpacCore::checkSbiosDbdc]: NvAPI_InitializeEx
        [09:29:30.118 2026/09/11]WARNING! [jpac::ControllerBase::init]: Controller settings are missing
        [09:37:19.811 2026/09/11]INFO: [nvtopps::InitImpl::InitImpl]: NvapiAdapter initialized (attempts: 1)

        """;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "nvtopps.log"), Log.Replace("\r\n", "\n"));
        return dir;
    }

    static string Errors(Workbook wb) => string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => $"{d.Code}: {d.Message}"));

    static List<string> Column(Workbook wb, string table, string column)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.Shown(t, r, t.Find(column)!))];
    }

    [Fact]
    public void A_level_takes_the_colon_or_the_bang_written_after_it()
    {
        var wb = new Workbook("""
            table ログ from "nvtopps.log"
              format "[{time:datetime HH:mm:ss.fff yyyy/MM/dd}]{level:level} [{writer}]: {message}"

            """, Dir());
        Assert.Equal("", Errors(wb));
        Assert.Equal(5, wb.FindTable("ログ")!.RowCount);
        Assert.Equal(["Info", "Info", "Error", "Warn", "Info"], Column(wb, "ログ", "level"));
        Assert.Equal("jpac::JpacCore::checkSbiosDbdc", Column(wb, "ログ", "writer")[2]);
        Assert.Equal("NvAPI_InitializeEx", Column(wb, "ログ", "message")[2]);
        // A format that writes the colon itself says it: the lines with `!` are no rows of it.
        var colon = new Workbook("""
            table ログ from "nvtopps.log"
              format "[{time:datetime HH:mm:ss.fff yyyy/MM/dd}]{level:level}: [{writer}]: {message}"

            """, Dir());
        Assert.Equal(3, colon.FindTable("ログ")!.RowCount);
    }

    [Fact]
    public void The_time_written_before_its_day_is_found_and_the_draft_reads_it()
    {
        var dir = Dir();
        var said = Inspector.Describe(Path.Combine(dir, "nvtopps.log"));
        Assert.Contains("format \"[{time:datetime HH:mm:ss.fff yyyy/MM/dd}]{level:level} [{writer}]: {message}\"", said);
        Assert.DoesNotContain("fileDate()", said);
        // The folder's book has the table too.
        Assert.Contains("format \"[{time:datetime HH:mm:ss.fff yyyy/MM/dd}]", Inspector.Describe(dir));
    }

    [Fact]
    public void Int_makes_the_whole_number_a_text_writes()
    {
        var wb = new Workbook("""
            table ログ from "nvtopps.log"
              format "[{time:datetime HH:mm:ss.fff yyyy/MM/dd}]{level:level} [{writer}]: {message}"
              col attempts = int(match(message, "attempts: (\d+)"))

            value 半 = int("3.5")
            value 和 = sum(ログ.attempts where attempts is not empty)

            """, Dir());
        Assert.Equal("6", wb.Format(wb.Values.First(v => v.Name == "和").Value));
        Assert.Contains("round(", wb.Values.First(v => v.Name == "半").Value is ErrorValue e ? e.Message : "");
    }

    [Fact]
    public void What_a_table_hides_stays_hidden_in_a_table_made_of_it_that_hides_more()
    {
        var wb = new Workbook("""
            table ログ from "nvtopps.log"
              format "[{time:datetime HH:mm:ss.fff yyyy/MM/dd}]{level:level} [{writer}]: {message}"
              subset 失敗 where level = "Error"

            table 起動 from ログ
              where message starts "NvapiAdapter initialized"
              col attempts = int(match(message, "attempts: (\d+)"))
              subset 再attempts where attempts > 1

            """, Dir());
        Assert.Equal("", Errors(wb));
        var shown = wb.FindTable("起動")!.Shown.Select(c => c.Name).ToList();
        Assert.DoesNotContain("失敗", shown);
        Assert.DoesNotContain("再attempts", shown);
        Assert.Contains("attempts", shown);
    }

    [Fact]
    public void Times_in_microseconds_since_1970_are_read_and_found()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "time,subsystemId\n1797184229247894,1393954856\n");
        var wb = new Workbook("table t from \"t.csv\"\n  col time : datetime unixus\n", dir);
        Assert.Equal("", Errors(wb));
        Assert.StartsWith("2026-12-13 17:50:29", Column(wb, "t", "time")[0]);
        var said = Inspector.Describe(Path.Combine(dir, "t.csv"));
        Assert.Contains("`col time : datetime unixus`", said);
        // An id of ten figures is no time because it falls in the years.
        Assert.DoesNotContain("subsystemId : datetime", said);
        // Read the wrong way, the way that reads it is said.
        var ms = new Workbook("table t from \"t.csv\"\n  col time : datetime unixms\n", dir);
        Assert.Contains(ms.Diagnostics, d => d.Message.Contains("`unixus`"));
    }

    [Fact]
    public void A_text_of_a_database_ended_with_NULs_is_read_without_them()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "nvtopps.db3");
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "CREATE TABLE nctGpuErrorEvents (id INTEGER PRIMARY KEY, diagBuffer TEXT, other TEXT); INSERT INTO nctGpuErrorEvents VALUES (1, 'whQEICcoAA==' || char(0), 'a' || char(1) || 'b')";
            command.ExecuteNonQuery();
        }
        var wb = new Workbook("table e from \"nvtopps.db3/nctGpuErrorEvents\"\n", dir);
        Assert.Equal("", Errors(wb));
        Assert.Equal("whQEICcoAA==", Column(wb, "e", "diagBuffer")[0]);
        Assert.Equal("a�b", Column(wb, "e", "other")[0]);
    }

    [Fact]
    public void A_count_of_places_written_by_hand_is_said()
    {
        var wb = new Workbook("""
            table ログ from "nvtopps.log"
              format "[{time:datetime HH:mm:ss.fff yyyy/MM/dd}]{level:level} [{writer}]: {message}"

            page findings
              Error は 5 か所で出た。

            """, Dir());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR268" && d.Message.Contains("`5`") && d.Message.Contains("value limit"));
    }
}
