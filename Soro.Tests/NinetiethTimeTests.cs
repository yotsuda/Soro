namespace Soro.Tests;

/// <summary>
/// The 90th trial (DESIGN.md §11.346): a product's setup logs. A `prev` or `next` of a row under a question's `where`, a
/// key's or a column's, goes along the rows kept, and the answer says so, with the two ways to say either; the rows given of
/// a moment cut short begin at the moment; the overview's times nobody wrote are those within a file, apart from those
/// between files.
/// </summary>
public class NinetiethTimeTests
{
    // Two files of lines: in each, a download begins (BITS), a Chk error follows it, and another Chk error follows that.
    const string Lines = "table logs\n  col time : datetime\n  col 元 : text\n  col writer : text\n  col message : text\n"
        + "  - 2026-10-24 02:30:00, \"a\", \"WebClient\", \"using BITS\"\n"
        + "  - 2026-10-24 02:30:01, \"a\", \"Chk\", \"failed\"\n"
        + "  - 2026-10-24 02:30:02, \"a\", \"Chk\", \"failed\"\n"
        + "  - 2026-10-24 02:31:00, \"b\", \"WebClient\", \"using BITS\"\n"
        + "  - 2026-10-24 02:31:01, \"b\", \"Chk\", \"failed\"\n"
        + "  - 2026-10-24 02:31:02, \"b\", \"WebClient\", \"done\"\n";

    // r90: `logs show n = count() where 発信 = "Chk" by 前 = shape(prev(内容 by 元))` said the lines before were Chk's; the
    // line before each in its file was a BITS line, and nothing said which rows `prev` had gone along. Now the window
    // says which rows, or the question is refused (DESIGN.md §11.359).
    [Fact]
    public void A_window_of_a_key_under_a_condition_says_which_rows()
    {
        var wb = new Workbook(Lines, TestDirs.New());
        var said = wb.Query("logs show n = count() where writer = \"Chk\" by 前 = prev(message by 元)");
        Assert.Contains("`prev(message by 元)` reads rows of 'logs' other than its own, and the condition keeps some of them: say which it goes along", said);
        Assert.Contains("All of them, `prev(logs.message by 元)`", said);
        Assert.Contains("those the condition keeps, `prev(message where writer = \"Chk\" by 元)`", said);
        Assert.Contains("All of them, `prev(logs.message by 元)`", wb.Query("logs show n = count() where writer = \"Chk\" by 前 = upper(prev(message by 元))"));
        // (Each way says what it says: among the rows kept, and the line before in the file.)
        Assert.Matches(@"failed\s+1", wb.Query("logs show n = count() where writer = \"Chk\" by 前 = prev(message where writer = \"Chk\" by 元)"));
        Assert.Matches(@"using BITS\s+2", wb.Query("logs show n = count() where writer = \"Chk\" by 前 = prev(logs.message by 元)"));
        // (No condition, nothing narrowed: nothing refused. An aggregate's window goes along its rows, and is not either.)
        Assert.DoesNotContain("say which", wb.Query("logs show n = count() by 前 = prev(message by 元)"));
        Assert.DoesNotContain("say which", wb.Query("logs show m = max(next(time) - time) where writer = \"Chk\" by 元"));
    }

    // r90 (and r80, where each was empty): the same of a column of the rows a question lists.
    [Fact]
    public void A_window_of_the_rows_listed_under_a_condition_says_which_rows()
    {
        var wb = new Workbook(Lines, TestDirs.New());
        var said = wb.Query("logs show time, p = prev(writer by 元) where writer = \"Chk\"");
        Assert.Contains("All of them, `prev(logs.writer by 元)`; those the condition keeps, `prev(writer where writer = \"Chk\" by 元)`", said);
        Assert.DoesNotContain("say which", wb.Query("logs show time, p = prev(writer where writer = \"Chk\" by 元) where writer = \"Chk\""));
        // (A condition of `and`: in brackets in the window.)
        Assert.Contains("`next(time where (writer = \"Chk\" and 元 = \"a\"))`", wb.Query("logs show time, n = next(time) where writer = \"Chk\" and 元 = \"a\""));
    }
    // r90: of eight moments `before 1s after 60s`, each cut at 10 rows, every moment gave the ten rows of the second before
    // it, and neither its own line nor what came after.
    [Fact]
    public void The_rows_given_of_a_moment_cut_short_begin_at_it()
    {
        var book = new System.Text.StringBuilder("table 行\n  col time : datetime\n  col message : text\n");
        foreach (var hour in new[] { 10, 11 })
            for (int i = 0; i < 100; i++)
                book.Append($"  - 2026-10-24 {hour}:{i / 60:00}:{i % 60:00}, \"{(i == 60 ? "見つけた" : $"{(char)('あ' + i % 40)}{(char)('ア' + i / 40)}")}\"\n");
        var wb = new Workbook(book.ToString(), TestDirs.New());
        var said = wb.Query("行 around (行 where message = \"見つけた\").time before 2min after 1min");
        Assert.Contains("見つけた", said);
        Assert.Contains("2026-10-24 10:01:01", said);
        Assert.DoesNotContain("2026-10-24 10:00:00  ", said);
        Assert.Contains("before these, from 2026-10-24 10:00:00, not given: those of the moment and after it come first", said);
    }

    // r90: two parts of one line were two `find(…)`, each with the other `{_}`, and the names in the braces were said
    // nowhere. A line under the table names the columns it makes; the function takes `{}` (DESIGN.md §11.347).
    [Fact]
    public void A_find_line_makes_a_column_of_each_name_and_the_function_takes_braces_without_one()
    {
        const string Urls = "table u\n  col message : text\n"
            + "  - \"get /Win/Patch/26.1/26.2/x hr=0x0000001F\"\n"
            + "  - \"get /Win/Installers/26.2/x\"\n";
        var wb = new Workbook(Urls + "  find message \"/Win/Patch/{fromVersion}/{toVersion}/\"\n  find message \"hr={結果:hex}\"\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("26.1", Answer(wb, "first(u).fromVersion").Trim('"'));
        Assert.Equal("26.2", Answer(wb, "first(u).toVersion").Trim('"'));
        Assert.Equal("0x0000001F", Answer(wb, "first(u).結果").Trim('"'));
        Assert.Equal("1", Answer(wb, "count(u where fromVersion is empty)"));
        // (The value of a formula: `{}`, no name.)
        Assert.Equal("26.2", Answer(wb, "find(\"/Win/Installers/26.2/x\", \"/Installers/{}/\")").Trim('"'));
        Assert.Contains("what find takes is {}, with no name ({v} here)", wb.Query("find(\"/Win/Installers/26.2/x\", \"/Installers/{v}/\")"));
        // (Not under a pivot; a name the table has is not made again.)
        Assert.Contains(new Workbook(Urls + "pivot p from u\n  rows message\n  find message \"/{a}/\"\n", TestDirs.New()).Diagnostics, d => d.Message.Contains("under a pivot"));
        Assert.Contains(new Workbook(Urls + "  find message \"get {message}\"\n", TestDirs.New()).Diagnostics, d => d.Message.Contains("is a column of 'u' already"));
    }

    // r90: `first(logs where … same wc after last(一時失敗))` was "unknown name 'wc'", of a column the table has.
    [Fact]
    public void By_where_no_row_asks_is_said_with_the_value_of_a_mark()
    {
        var wb = new Workbook(Lines + "mark 失敗 = last(logs where writer = \"Chk\")\n", TestDirs.New());
        var said = Answer(wb, "first(logs where message = \"done\" same 元 before 失敗)");
        Assert.Contains("`same 元` with no row named before it keeps the rows whose 元 is that of the row that asks, and here no row asks", said);
        Assert.Contains("`after spot same 元`", said);
        Assert.Contains("2026-10-24 02:31:02", Answer(wb, "first(logs where message = \"done\" and 元 = 失敗.元 after 失敗).time"));
        // (Where a row asks, as before: of each row of a kind, a row of the same file.)
        Assert.Equal("true", Answer(wb, "all(logs where writer = \"WebClient\", any(logs where message = \"using BITS\" same 元))"));
        Assert.StartsWith("false\n  (not so of 1 元 of 2 (1 row); ", Answer(wb, "all(logs where writer = \"WebClient\", any(logs where message = \"done\" same 元))"));
    }

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ")[^1].Trim();

    // r90: "Nobody wrote (297 times …)" began with the longest time between files, which "Between files" had just said, and
    // was read as the times between runs; those were 19.
    [Fact]
    public void The_times_nobody_wrote_are_those_within_a_file()
    {
        var dir = TestDirs.New();
        string Lines(DateTime from, int count, TimeSpan? pauseAt = null)
        {
            var sb = new System.Text.StringBuilder();
            var t = from;
            for (int i = 0; i < count; i++)
            {
                if (pauseAt != null && i == count / 2) t += pauseAt.Value;
                sb.Append($"{t:yyyy-MM-dd HH:mm:ss} {(i % 2 == 0 ? "A" : "B")}: line {i}\n");
                t += TimeSpan.FromSeconds(5);
            }
            return sb.ToString();
        }
        File.WriteAllText(Path.Combine(dir, "run1.log"), Lines(new DateTime(2026, 12, 1, 9, 0, 0), 120, TimeSpan.FromHours(1)));
        File.WriteAllText(Path.Combine(dir, "run2.log"), Lines(new DateTime(2026, 12, 2, 9, 0, 0), 120));
        var wb = new Workbook("table all from \"*.log\"\n  format \"{time:datetime} {writer}: {message}\"\n", dir);
        var said = wb.Query("all overview");
        Assert.Contains("Between files (1 time; 2 files)", said);
        Assert.Contains("Nobody wrote within a file (1 time, every writer silent at once, not counting the 1 between files), the longest", said);
        var nobody = said[said.IndexOf("Nobody wrote", StringComparison.Ordinal)..];
        Assert.Contains("1h, from 2026-12-01 09:04:55", nobody);
        Assert.DoesNotContain("to 2026-12-02 09:00:00", nobody[..nobody.IndexOf('\n', nobody.IndexOf('\n') + 1)]);
    }
}
