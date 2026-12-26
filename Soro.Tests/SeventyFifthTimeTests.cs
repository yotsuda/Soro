namespace Soro.Tests;

/// <summary>
/// The 75th trial (DESIGN.md §11.326): a question of a pair reads its two ends by their names, as the book does; `about
/// "…"` is told where the text goes; `1 回につき` is no count typed; a count over the count of a pair's rows is said
/// to be so many on the whole (SR292); a table whose `time` column holds no letters of a time is told it is not in order
/// (SR261); and writers silent alike are one line of an overview.
/// </summary>
public class SeventyFifthTimeTests
{
    const string Log = """
        [10:00:00.000 2026/12/01]INFO: [svc]: nvtopps initialize
        [10:00:00.100 2026/12/01]ERROR: [jpac]: NvAPI_InitializeEx
        [10:00:00.200 2026/12/01]ERROR: [jpac]: NvAPI_InitializeEx
        [10:30:00.000 2026/12/01]INFO: [svc]: nvtopps uninitialize
        [11:00:00.000 2026/12/01]INFO: [svc]: nvtopps initialize
        [11:00:00.100 2026/12/01]ERROR: [jpac]: NvAPI_InitializeEx

        """;

    const string Book = """
        table ログ from "nvtopps.log"
          format "[{time:datetime HH:mm:ss.fff yyyy/MM/dd}]{level:level} [{writer}]: {message}"

        pair active from ログ
          start began = message starts "nvtopps initialize"
          end 停止 = message starts "nvtopps uninitialize"

        pivot writer別 from ログ
          rows writer

        """;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "nvtopps.log"), Log.Replace("\r\n", "\n"));
        return dir;
    }

    // r75: `稼働 where 停止 is empty` was refused, "'稼働' has no column '停止'", where the book wrote
    // `count(稼働 where 停止 is empty)`; the columns listed were those the pair and the pivot have the log calculate.
    [Fact]
    public void A_question_of_a_pair_reads_its_ends_by_their_names_and_lists_no_hidden_column()
    {
        var wb = new Workbook(Book, Dir());
        Assert.StartsWith("active: 1 of 2 rows", wb.Query("active where 停止 is empty"));
        var unknown = Workbook.UnknownNames(Book, "active where ended is empty");
        Assert.NotNull(unknown);
        Assert.Contains("began, 停止", unknown);
        Assert.DoesNotContain("active_", unknown);
        Assert.DoesNotContain("writer別_", unknown);
    }

    // r74, r75: `about "…"` was told of a page, a tab, which was not meant.
    [Fact]
    public void Md_with_a_text_in_quotes_is_told_where_the_text_goes()
    {
        var wb = new Workbook("about \"一行の説明\"\n" + Book, Dir());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("`about`"));
        Assert.Contains("the text on the line under it, indented two spaces further (一行の説明), without quotes", said.Message);
        Assert.DoesNotContain("page", said.Message);
    }

    [Fact]
    public void One_for_each_is_no_count_typed_but_a_count_over_the_rows_of_a_pair_is_said_to_be_on_the_whole()
    {
        var wb = new Workbook(Book + """
            page findings
              起動 1 回につき、{{ round(count(ログ where message = "NvAPI_InitializeEx") / count(active)) }} 行。
              1 件ごとに見る。

            """, Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR268");
        var whole = Assert.Single(wb.Diagnostics, d => d.Code == "SR292");
        Assert.Contains("`col n = count(ログ where message = \"NvAPI_InitializeEx\" during this)` under active", whole.Message);
        Assert.Contains("only(active.n)", whole.Message);
        // What it tells to write says how many each has: 2 and 1, not the same.
        var each = new Workbook(Book.Replace("  end 停止 = message starts \"nvtopps uninitialize\"\n", "  end 停止 = message starts \"nvtopps uninitialize\"\n  col n = count(ログ where message = \"NvAPI_InitializeEx\" during this)\n") + "value 同じ = only(active.n)\n", Dir());
        Assert.IsType<ErrorValue>(each.Values.First(v => v.Name == "同じ").Value);
        // A count of the table over the count of its own rows, or over a table of no time, is not said.
        var not = new Workbook(Book + "page p\n  {{ count(ログ where level = \"Error\") / count(ログ) }}\n", Dir());
        Assert.DoesNotContain(not.Diagnostics, d => d.Code == "SR292");
    }

    // r75: a table of GPU errors of a database said `time timeStamp` and listed them by their id, 02:30:48 before
    // 02:30:46, and nothing said so: the times are numbers, no letters of a time to look at.
    [Fact]
    public void A_table_whose_time_column_holds_numbers_is_told_when_its_rows_are_not_in_order()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "errors.csv"), "id,timeStamp,source\n1,1765679448000,Boot\n2,1765679446000,Display\n3,1765679450000,Boot\n");
        var book = "book\n  zone UTC\n\ntable エラー from \"errors.csv\"\n  col timeStamp : datetime unixms\n  time timeStamp\n";
        var said = Assert.Single(new Workbook(book, dir).Diagnostics, d => d.Code == "SR261");
        Assert.Contains("1 row is earlier than the row before it", said.Message);
        Assert.DoesNotContain("files are read one after another", said.Message);
        Assert.DoesNotContain(new Workbook(book + "  sort timeStamp\n", dir).Diagnostics, d => d.Code == "SR261");
    }

    // r75: the writers a service writes once each time it starts were a line each, 43 lines of "10, 27d, 5d 2h before
    // the end".
    [Fact]
    public void Writers_silent_alike_are_one_line_of_an_overview()
    {
        var lines = new List<string> { "time,writer,message" };
        var start = new DateTime(2026, 11, 1, 0, 0, 0);
        for (int day = 0; day < 25; day++)
        {
            var at = start.AddDays(day);
            foreach (var (who, ms) in new[] { ("a", 1), ("b", 2), ("c", 3), ("d", 4) }) lines.Add($"{at.AddMilliseconds(ms):yyyy-MM-dd HH:mm:ss.fff},{who},start");
            for (int k = 0; k < 30; k++) lines.Add($"{at.AddMinutes(k):yyyy-MM-dd HH:mm:ss.fff},busy,tick");
        }
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), string.Join("\n", lines) + "\n");
        var said = new Workbook("table ログ from \"log.csv\"\n  col time : datetime\n", dir).Query("ログ overview").Replace("\r\n", "\n");
        var rhythm = said[said.IndexOf("## How often each writes", StringComparison.Ordinal)..];
        rhythm = rhythm[..rhythm.IndexOf("\n\n", StringComparison.Ordinal)];
        Assert.Contains(" and 3 more ", rhythm);
        Assert.DoesNotContain("\n  b, start", rhythm);
        Assert.Contains("\n  busy, tick ", rhythm);
    }
}
