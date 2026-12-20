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
    const string Lines = "table logs\n  col 時刻 : datetime\n  col 元 : text\n  col 発信 : text\n  col 内容 : text\n"
        + "  - 2026-10-24 02:30:00, \"a\", \"WebClient\", \"using BITS\"\n"
        + "  - 2026-10-24 02:30:01, \"a\", \"Chk\", \"failed\"\n"
        + "  - 2026-10-24 02:30:02, \"a\", \"Chk\", \"failed\"\n"
        + "  - 2026-10-24 02:31:00, \"b\", \"WebClient\", \"using BITS\"\n"
        + "  - 2026-10-24 02:31:01, \"b\", \"Chk\", \"failed\"\n"
        + "  - 2026-10-24 02:31:02, \"b\", \"WebClient\", \"done\"\n";

    // r90: `logs show n = count() where 発信 = "Chk" by 前 = shape(prev(内容 by 元))` said the lines before were Chk's; the
    // line before each in its file was a BITS line, and nothing said which rows `prev` had gone along.
    [Fact]
    public void A_window_of_a_key_under_a_condition_is_said_to_go_along_the_rows_kept()
    {
        var wb = new Workbook(Lines, TestDirs.New());
        var said = wb.Query("logs show n = count() where 発信 = \"Chk\" by 前 = prev(内容 by 元)");
        Assert.Contains("`prev(内容 by 元)` goes along the 3 rows the condition keeps, the one before among them", said);
        Assert.Contains("`logs col 前 = prev(内容 by 元) show … where 発信 = \"Chk\" by 前`", said);
        Assert.Contains("`logs col 前_prev = prev(内容 by 元) show … where 発信 = \"Chk\" by 前 = upper(前_prev)`",
            wb.Query("logs show n = count() where 発信 = \"Chk\" by 前 = upper(prev(内容 by 元))"));
        Assert.Contains("`prev(内容 where 発信 = \"Chk\" by 元)`", said);
        // (What it says is as it is: among the rows kept.)
        Assert.Matches(@"failed\s+1", said);
        // (Said by the window itself, it is what was meant, and nothing is told.)
        Assert.DoesNotContain("goes along", wb.Query("logs show n = count() where 発信 = \"Chk\" by 前 = prev(内容 where 発信 = \"Chk\" by 元)"));
        // (Of the whole table, a column of it: the line before in the file.)
        var whole = wb.Query("logs col 前 = prev(内容 by 元) show n = count() where 発信 = \"Chk\" by 前");
        Assert.Matches(@"using BITS\s+2", whole);
        Assert.DoesNotContain("goes along", whole);
        // (No condition, nothing narrowed: nothing told. An aggregate's window goes along its rows, and is not told either.)
        Assert.DoesNotContain("goes along", wb.Query("logs show n = count() by 前 = prev(内容 by 元)"));
        Assert.DoesNotContain("goes along", wb.Query("logs show m = max(next(時刻) - 時刻) where 発信 = \"Chk\" by 元"));
    }

    // r90 (and r80, where each was empty): the same of a column of the rows a question lists.
    [Fact]
    public void A_window_of_the_rows_listed_under_a_condition_is_said_to_go_along_the_rows_kept()
    {
        var wb = new Workbook(Lines, TestDirs.New());
        var said = wb.Query("logs show 時刻, p = prev(発信 by 元) where 発信 = \"Chk\"");
        Assert.Contains("`prev(発信 by 元)` goes along the 3 rows the condition keeps, the one before among them: of all the rows of 'logs', a column of it, `col p = prev(発信 by 元)`, and `show p`", said);
        Assert.Contains("`prev(発信 where 発信 = \"Chk\" by 元)`", said);
        Assert.DoesNotContain("goes along", wb.Query("logs show 時刻, p = prev(発信 where 発信 = \"Chk\" by 元) where 発信 = \"Chk\""));
        // (Each empty: said so too.)
        Assert.Contains("and is empty on each shown", wb.Query("logs show 時刻, n = next(時刻) where 内容 = \"done\""));
        // (A condition of `and`: in brackets in the window.)
        Assert.Contains("`next(時刻 where (発信 = \"Chk\" and 元 = \"a\"))`", wb.Query("logs show 時刻, n = next(時刻) where 発信 = \"Chk\" and 元 = \"a\""));
    }

    // r90: of eight moments `before 1s after 60s`, each cut at 10 rows, every moment gave the ten rows of the second before
    // it, and neither its own line nor what came after.
    [Fact]
    public void The_rows_given_of_a_moment_cut_short_begin_at_it()
    {
        var book = new System.Text.StringBuilder("table 行\n  col 時刻 : datetime\n  col 内容 : text\n");
        foreach (var hour in new[] { 10, 11 })
            for (int i = 0; i < 100; i++)
                book.Append($"  - 2026-10-24 {hour}:{i / 60:00}:{i % 60:00}, \"{(i == 60 ? "見つけた" : $"{(char)('あ' + i % 40)}{(char)('ア' + i / 40)}")}\"\n");
        var wb = new Workbook(book.ToString(), TestDirs.New());
        var said = wb.Query("行 around (行 where 内容 = \"見つけた\").時刻 before 2min after 1min");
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
        const string Urls = "table u\n  col 内容 : text\n"
            + "  - \"get /Win/Patch/26.1/26.2/x hr=0x0000001F\"\n"
            + "  - \"get /Win/Installers/26.2/x\"\n";
        var wb = new Workbook(Urls + "  find 内容 \"/Win/Patch/{元版}/{先版}/\"\n  find 内容 \"hr={結果:hex}\"\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("26.1", Answer(wb, "first(u).元版").Trim('"'));
        Assert.Equal("26.2", Answer(wb, "first(u).先版").Trim('"'));
        Assert.Equal("0x0000001F", Answer(wb, "first(u).結果").Trim('"'));
        Assert.Equal("1", Answer(wb, "count(u where 元版 is empty)"));
        // (The value of a formula: `{}`, no name.)
        Assert.Equal("26.2", Answer(wb, "find(\"/Win/Installers/26.2/x\", \"/Installers/{}/\")").Trim('"'));
        Assert.Contains("what find takes is {}, with no name ({v} here)", wb.Query("find(\"/Win/Installers/26.2/x\", \"/Installers/{v}/\")"));
        // (Not under a pivot; a name the table has is not made again.)
        Assert.Contains(new Workbook(Urls + "pivot p from u\n  rows 内容\n  find 内容 \"/{a}/\"\n", TestDirs.New()).Diagnostics, d => d.Message.Contains("under a pivot"));
        Assert.Contains(new Workbook(Urls + "  find 内容 \"get {内容}\"\n", TestDirs.New()).Diagnostics, d => d.Message.Contains("is a column of 'u' already"));
    }

    // r90: `first(logs where … after last(一時失敗) by wc)` was "unknown name 'wc'", of a column the table has.
    [Fact]
    public void By_where_no_row_asks_is_said_with_the_value_of_a_mark()
    {
        var wb = new Workbook(Lines + "mark 失敗 = last(logs where 発信 = \"Chk\")\n", TestDirs.New());
        var said = Answer(wb, "first(logs where 内容 = \"done\" after 失敗 by 元)");
        Assert.Contains("`by 元` keeps the rows whose 元 is that of the row that asks, and here no row asks", said);
        Assert.Contains("`and 元 = 印.元`", said);
        Assert.Contains("2026-10-24 02:31:02", Answer(wb, "first(logs where 内容 = \"done\" and 元 = 失敗.元 after 失敗).時刻"));
        // (Where a row asks, as before: of each row of a kind, a row of the same file.)
        Assert.Equal("true", Answer(wb, "all(logs where 発信 = \"WebClient\", any(logs where 内容 = \"using BITS\" by 元))"));
        Assert.Equal("false", Answer(wb, "all(logs where 発信 = \"WebClient\", any(logs where 内容 = \"done\" by 元))"));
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
        var wb = new Workbook("table 全体 from \"*.log\"\n  format \"{時刻:datetime} {発信}: {内容}\"\n", dir);
        var said = wb.Query("全体 overview");
        Assert.Contains("Between files (1 times; 2 files)", said);
        Assert.Contains("Nobody wrote within a file (1 times, besides the 1 between files above;", said);
        var nobody = said[said.IndexOf("Nobody wrote", StringComparison.Ordinal)..];
        Assert.Contains("1h, from 2026-12-01 09:04:55", nobody);
        Assert.DoesNotContain("to 2026-12-02 09:00:00", nobody[..nobody.IndexOf('\n', nobody.IndexOf('\n') + 1)]);
    }
}
