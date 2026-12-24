using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 63rd trial (DESIGN.md §11.297): a log written in turn is one writer (`series()` drops `.previous`, `.old`, …);
/// a mark by a place in a folder of logs written in turn is told how to name its row by what it says and when (SR286);
/// the day of the week (`.weekday`); a condition with a time of the book written out again is told (SR283).
/// </summary>
public class SixtyThirdTimeTests
{
    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return dir;
    }

    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");

    [Theory]
    [InlineData("console_log", "console_log")]
    [InlineData("console_log.previous", "console_log")]
    [InlineData("app.old", "app")]
    [InlineData("app.log", "app")]
    [InlineData("app.BAK", "app")]
    [InlineData("Robot0", "Robot")]
    [InlineData("setupapi.dev.20260911_102534", "setupapi.dev")]
    [InlineData("setupapi.dev", "setupapi.dev")]
    [InlineData("2026-12-01_Execution", "Execution")]
    [InlineData("oldfile", "oldfile")]
    public void A_log_written_in_turn_is_one_series(string stem, string series) => Assert.Equal(series, Workbook.SeriesOf(stem));

    const string Format = "  format \"[{時刻:datetime}] {内容}\"\n";

    [Fact]
    public void The_files_of_a_log_written_in_turn_are_one_source_and_a_place_in_them_is_told()
    {
        var dir = Dir(("connection_log.txt", "[2026-11-18 08:00:00] up\n[2026-11-18 08:02:40] Disconnected By Remote Host\n[2026-11-18 08:21:45] Logged On\n"),
            ("stats_log.txt", "[2026-11-18 08:00:01] stat 2\n"), ("stats_log.previous.txt", "[2026-11-17 08:00:01] stat 1\n"));
        var wb = new Workbook("table logs from \"*.txt\"\n" + Format + "  col 元 = series()\n"
            + "mark 切断 = logs[\"connection_log.txt:2\"]\nmark 再接続 = first(logs where 内容 has \"Logged On\")\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 2", Asked(wb, "count(logs where 元 = \"stats_log\")"));
        // Of the mark by its place, not of the one found by what it says; with the line that names the row so.
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR286");
        Assert.Contains("mark 切断 = first(logs where 内容 has \"Disconnected By Remote Host\" at 2026-11-18 08:02:40)", told.Message);
        Assert.Contains("connection_log.txt:2", Asked(wb, "first(logs where 内容 has \"Disconnected By Remote Host\" at 2026-11-18 08:02:40).at"));
    }

    // Files of a day are never renamed: a place in them stays where it is.
    [Fact]
    public void A_place_in_a_folder_of_logs_of_a_day_is_not_told()
    {
        var dir = Dir(("2026-11-17_app.log", "[2026-11-17 08:00:00] a\n"), ("2026-11-18_app.log", "[2026-11-18 08:00:00] b\n[2026-11-18 08:00:01] c\n"));
        var wb = new Workbook("table logs from \"*.log\"\n" + Format + "mark c = logs[\"2026-11-18_app.log:2\"]\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR286" || d.Severity == Severity.Error);
    }

    [Fact]
    public void The_day_of_the_week_by_its_name_in_the_order_of_the_week()
    {
        var log = new StringBuilder();
        for (var day = new DateTime(2026, 11, 16); day < new DateTime(2026, 11, 30); day = day.AddDays(1)) log.Append($"[{day:yyyy-MM-dd} 07:00:00] x\n");
        var wb = new Workbook("table logs from \"app.log\"\n" + Format + "  col 曜日 = 時刻.weekday\n", Dir(("app.log", log.ToString())));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> \"Mon\"", Asked(wb, "first(logs).曜日"));
        Assert.Contains("=> \"Sun\"", Asked(wb, "last(logs).曜日"));
        Assert.Contains("=> 2", Asked(wb, "count(logs where 時刻.weekday = \"Wed\")"));
        // Mon to Sun, not by the letters (by which Fri comes first).
        Assert.Contains("=> 4", Asked(wb, "count(logs where 時刻.weekday >= \"Sat\")"));
        Assert.Contains("=> \"Sun\"", Asked(wb, "max(logs.曜日)"));
        // A text that is no day is said, not of no row.
        Assert.Contains("is no day of the week", Asked(wb, "count(logs where 時刻.weekday = \"wed\")"));
        Assert.Contains("is no day of the week", Asked(wb, "count(logs where 時刻.weekday = \"Wednesday\")"));
    }

    // Of 42 writers one wrote levels: the others were rows of no level before its levels. And which word of `has any`
    // found the rows could not be seen.
    [Fact]
    public void An_overview_counts_the_rows_that_have_a_level_and_has_any_says_each_word()
    {
        var (a, b) = (new StringBuilder("[2026-11-18 08:00:00] [ERROR] x crash\n"), new StringBuilder("[2026-11-18 08:00:00] hung up\n[2026-11-18 08:00:01] crash\n"));
        for (int i = 1; i < 15; i++) a.Append($"[2026-11-18 08:00:{i:00}] [INFO] y\n");
        for (int i = 2; i < 15; i++) b.Append($"[2026-11-18 08:00:{i:00}] w\n");
        var dir = Dir(("a.log", a.ToString()), ("b.log", b.ToString()));
        var wb = new Workbook("table a from \"a.log\"\n  format \"[{時刻:datetime}] [{重さ:level}] {内容}\"\ntable b from \"b.log\"\n" + Format
            + "table 全体 from a, b\n  col 元 = source()\n  col 時刻\n  col 重さ?\n  col 内容\n  sort 時刻\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        string overview = Asked(wb, "全体 overview");
        Assert.Contains("(15 rows have no level (1 writer writes none: b): those that have one are counted.)", overview);
        Assert.Contains("where 重さ is not empty by 元, 重さ", overview);
        Assert.Contains("(of them, each word of `has any`: \"crash\" 2, \"hung\" 1, \"fatal\" 0)", Asked(wb, "全体 where 内容 has any (\"crash\", \"hung\", \"fatal\")"));
    }

    // `在庫失敗 during 切断 to 再接続` written out in a mark, a value and a page was cut to its column and said nothing.
    [Fact]
    public void A_condition_with_a_time_of_the_book_written_out_again_is_told()
    {
        var dir = Dir(("app.log", "[2026-11-18 08:00:00] up\n[2026-11-18 08:01:00] dropped\n[2026-11-18 08:01:01] fail\n[2026-11-18 08:01:02] fail\n[2026-11-18 08:02:00] back\n[2026-11-18 08:03:00] fail\n"));
        string head = "table logs from \"app.log\"\n" + Format + "  col 失敗 = 内容 = \"fail\"\n"
            + "mark 切断 = first(logs where 内容 = \"dropped\")\nmark 再接続 = first(logs where 内容 = \"back\")\n";
        // (Named under the table, as a subset: the copies are told its name.)
        var wb = new Workbook(head.Replace("  col 失敗 = 内容 = \"fail\"\n", "  col 失敗 = 内容 = \"fail\"\n  subset 連打 where 失敗 during 切断 to 再接続\n")
            + "value a = 1\n\nvalue 最初 = first(logs where 失敗 during 切断 to 再接続).時刻\n\n"
            + "page p\n  {{ count(logs where 失敗 during 切断 to 再接続) }}\n", dir);
        var told = Assert.Single(wb.Diagnostics, d => d.Code == "SR283");
        Assert.Contains("'連打'", told.Message);
        // Of the row that asks, `after 時刻`, other rows for each row: the condition is what stands before it, a column.
        var each = new Workbook(head + "table t from logs\n  col n = count(logs where 失敗 after 時刻)\n  col m = count(logs where 失敗 after 時刻 within 1min)\n", dir);
        Assert.DoesNotContain(each.Diagnostics, d => d.Code == "SR283");
    }
}
