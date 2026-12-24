namespace Soro.Tests;

/// <summary>
/// Trial c02 (DESIGN.md §11.392): spans that run to the next row of any table, a bound that is empty, `lines` of rows of
/// JSON, one object over several lines, the lines another table reads, the columns that hold a secret.
/// </summary>
public class TrialC02Tests
{
    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text);
        return dir;
    }

    static string Asked(Workbook wb, string question) => wb.Query(question).Split("=> ")[^1].Split('\n')[0].Trim();

    static string[] Column(Workbook wb, string table, string column)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => wb.GetCell(t, r, t.Find(column)!) is ErrorValue e ? e.Code : wb.Format(wb.GetCell(t, r, t.Find(column)!)))];
    }

    // Lines written at the very time of a stop: x above the second in the file, y below it.
    const string Log = """
        2026-12-01 08:00:00 stop
        2026-12-01 08:01:00 start
        2026-12-01 08:02:00 start
        2026-12-01 09:00:00 x
        2026-12-01 09:00:00 stop
        2026-12-01 09:00:00 y
        2026-12-01 09:01:00 start

        """;
    const string Read = "table 全部 from \"app.log\"\n  format \"{時刻:datetime} {種類}\"\n\ntable 停止 from 全部\n  where 種類 = \"stop\"\n";

    [Fact]
    public void A_row_of_any_table_lasts_to_the_next()
    {
        var wb = new Workbook(Read + """
              col 起動 = count(全部 where 種類 = "start" during this to next)
              col 行 = count(全部 during this to next)
              col 後 = count(全部 after this to next)
              col 最初 = first(全部 after this to next).種類
              col 最後 = last(全部 where 種類 != "start" during this to next).種類
              col 同じ = count(全部 where 種類 = this.種類 during this to next)

            """, Dir(("app.log", Log)));
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        Assert.Equal(["2", "1"], Column(wb, "停止", "起動"));
        // The rows of the two together are every row, none twice.
        Assert.Equal(["4", "3"], Column(wb, "停止", "行"));
        Assert.Equal(["3", "2"], Column(wb, "停止", "後"));
        Assert.Equal(["start", "y"], Column(wb, "停止", "最初"));
        Assert.Equal(["x", "y"], Column(wb, "停止", "最後"));
        Assert.Equal(["1", "1"], Column(wb, "停止", "同じ"));
        Assert.Equal("4", Asked(wb, "count(全部 during first(停止) to next)"));
        Assert.Equal("3", Asked(wb, "count(全部 after last(停止) to next) + 1"));
        Assert.Contains("until the next row of its table, `during first(停止) to next`", wb.Query("count(全部 during first(停止))"));
    }

    // Of two rows written at one time, the first in the file lasts to the second.
    [Fact]
    public void Rows_of_one_time_go_by_their_lines()
    {
        var wb = new Workbook(Read + "  col 行 = count(全部 during this to next)\n", Dir(("app.log", "2026-12-01 08:00:00 stop\n2026-12-01 08:00:00 a\n2026-12-01 08:00:00 stop\n2026-12-01 08:00:00 b\n2026-12-01 08:00:01 c\n")));
        Assert.Equal(["2", "3"], Column(wb, "停止", "行"));
    }

    [Fact]
    public void A_bound_that_is_empty_is_no_answer_of_0()
    {
        const string Empty = """
              col 次 = next(時刻)
              col 数 = count(全部 where 種類 = "start" after this before this.次)
              col 有無 = any(全部 where 種類 = "start" after this before this.次)
              col 間 = count(全部 during this.時刻 to this.次)
              col 最初 = first(全部 after this before this.次).種類
              col 補う = count(全部 where 種類 = "start" after this before (this.次 ?? 2026-12-02))
              col 断る = if(this.次 is empty, empty, count(全部 where 種類 = "start" after this before this.次))

            """;
        var wb = new Workbook(Read + Empty.Replace("if(this.次", "if(次"), Dir(("app.log", Log)));
        Assert.Equal(["2", "SR306"], Column(wb, "停止", "数"));
        Assert.Equal("SR306", Column(wb, "停止", "有無")[1]);
        Assert.Equal("SR306", Column(wb, "停止", "間")[1]);
        Assert.Equal(["2", "1"], Column(wb, "停止", "補う"));
        Assert.Equal(["2", ""], Column(wb, "停止", "断る"));
        Assert.Equal("", Column(wb, "停止", "最初")[1]);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR306" && d.Message.Contains("`before this.次` says no time on this row, where 'this.次' is empty") && d.Message.Contains("`if(次 is empty, empty, …)`") && d.Message.Contains("`after this to next`"));
        // A mark that finds nothing is said as ever, and a count by it is 0.
        var marked = new Workbook(Read + "\nmark 無い = first(全部 where 種類 = \"none\")\n", Dir(("app.log", Log)));
        Assert.Equal("0", Asked(marked, "count(全部 after 無い)"));
    }

    const string Json = "{\"at\":\"2026-12-01 08:00:00\",\"msg\":\"start\"}\n{\"at\":\"2026-12-01 08:00:01\",\"msg\":\"DROP\",\"extra\":1}\n{\"at\":\"2026-12-01 08:00:02\",\"msg\":\"end\"}\n";

    [Fact]
    public void Lines_chooses_the_lines_of_rows_of_JSON()
    {
        var dir = Dir(("app.jsonl", Json), ("a.csv", "x\n1\n"), ("b.json", "[{\"x\":1}]"), ("c.json", "{\n  \"x\": 1\n}\n"));
        var wb = new Workbook("table 全部 from \"app.jsonl\"\n\ntable 選ぶ from \"app.jsonl\"\n  lines \"^(?!.*DROP)\"\n", dir);
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(["start", "end"], Column(wb, "選ぶ", "msg"));
        Assert.Equal(["start", "DROP", "end"], Column(wb, "全部", "msg"));
        // The columns are those of the rows read, and a row is named by its line of the file.
        Assert.Null(wb.FindTable("選ぶ")!.Find("extra"));
        Assert.Equal("app.jsonl:3", wb.PlaceName(wb.FindTable("選ぶ")!, 1));
        foreach (var file in new[] { "a.csv", "b.json", "c.json" })
            Assert.Contains(new Workbook($"table t from \"{file}\"\n  lines \"x\"\n", dir).Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("`lines` chooses") && d.Message.Contains("`where …`"));
        Assert.Contains(new Workbook("table t from \"a.csv\"\n  widths 3, 4\n  lines \"x\"\n", dir).Diagnostics, d => d.Code == "SR229" && d.Message.Contains("cut by `widths`"));
    }

    const string Settings = """
        // what was found
        {
          "Processes": {
            "Helper": { "PID": 100, "Elevated": false },
            "Host": { "PID": 200, "Elevated": true }
          },
          "Sinks": [ { "Name": "file" }, { "Name": "console" } ],
          "None": [],
          "Nothing": null,
          "Password": "hunter22",
        }
        """;

    [Fact]
    public void One_object_over_several_lines_is_a_row_for_each_value()
    {
        var dir = Dir(("s.json", Settings), ("one.json", "{\"a\":1,\"b\":{\"c\":2}}\n"), ("broken.json", "{\n  \"a\": \n"));
        var wb = new Workbook("table 採取 from \"s.json\"\n\ntable 一行 from \"one.json\"\n", dir);
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(["Processes.Helper.PID", "Processes.Helper.Elevated", "Processes.Host.PID", "Processes.Host.Elevated", "Sinks[0].Name", "Sinks[1].Name", "None", "Nothing", "Password"], Column(wb, "採取", "path"));
        Assert.Equal(["100", "false", "200", "true", "file", "console", "[]", "", "‹secret›"], Column(wb, "採取", "value"));
        Assert.Equal("Name", Column(wb, "採取", "key")[5]);
        Assert.Equal("s.json:5", wb.PlaceName(wb.FindTable("採取")!, 3));
        Assert.Equal("\"true\"", Asked(wb, "first(採取 where path = \"Processes.Host.Elevated\").value"));
        Assert.Equal("2", Asked(wb, "count(採取 where key = \"Elevated\")"));
        // A whole object on its line is a row of lines, as ever.
        Assert.Equal(1, wb.FindTable("一行")!.RowCount);
        Assert.NotNull(wb.FindTable("一行")!.Find("b_c"));
        Assert.Contains("one object of JSON over several lines", Inspector.Describe(Path.Combine(dir, "s.json")));
        Assert.Contains(new Workbook("table t from \"broken.json\"\n", dir).Diagnostics, d => d.Code == "SR223" && d.Message.Contains("broken.json"));
    }

    [Fact]
    public void Lines_a_table_of_the_lines_inside_reads_are_not_said_to_be_unread()
    {
        const string Robot = """
            2026-12-01 08:00:00 => [Info] host
            [2026-12-01T08:00:00.1][Info] one
            2026-12-01 08:01:00 => [Info] host
            [2026-12-01T08:01:00.1][Info] two
            2026-12-01 08:02:00 = [Info] odd

            """;
        const string Table = "table 行 from \"robot.log\"\n  format \"{時刻:datetime} => [{重さ:level}] {内容}\"\n";
        const string Inside = "\ntable 中 from 行 lines \"^\\[\"\n  format \"[{記録:datetime}][{種類}] {文}\"\n";
        var dir = Dir(("robot.log", Robot));
        string Said(string book) => Assert.Single(new Workbook(book, dir).Diagnostics, d => d.Code == "SR259").Message;
        Assert.Contains("3 lines", Said(Table));
        Assert.Contains("`table NAME from 行 lines \"PATTERN\"`", Said(Table));
        string left = Said(Table + Inside);
        Assert.StartsWith("1 line of the files of '行'", left);
        Assert.Contains("robot.log:5", left);
        // A table that reads some of them leaves the others said; the unit is made again when it is written otherwise.
        Assert.StartsWith("2 lines", Said(Table + Inside.Replace("^\\[\"", "one\"")));
    }

    [Fact]
    public void The_columns_that_hold_a_secret_are_named()
    {
        var dir = Dir(("a.csv", "id,note,head\n1,password=hunter2hunter2,x\n2,nothing here at all,x\n3,password=hunter2hunter2,Bearer abcdefghijklmnopqrstuvwxyz\n"));
        string said = Assert.Single(new Workbook("table t from \"a.csv\"\n  mask secrets\n", dir).Diagnostics, d => d.Code == "SR227").Message;
        Assert.Contains("in the columns 'note' (2), 'head' (1)", said);
        Assert.Contains("`t where secret(note) is not empty or secret(head) is not empty`", said);
        Assert.Equal("2", Asked(new Workbook("table t from \"a.csv\"\n", dir), "count(t where secret(note) is not empty or secret(head) is not empty)"));
    }

    // A finding that names lines of the book in its words is the same one when those lines have moved.
    [Fact]
    public void A_finding_is_the_same_where_its_lines_have_moved()
    {
        string Key(string code, string message) => TextReport.KeyOf(new Diagnostic(code, Severity.Info, message, 9));
        Assert.Equal(Key("SR283", "`x` is written out 3 times (lines 109, 116, 123): a copy"), Key("SR283", "`x` is written out 3 times (lines 112, 119, 126): a copy"));
        Assert.NotEqual(Key("SR283", "written out (lines 109, 116)"), Key("SR283", "written out (lines 109, 116, 123)"));
        Assert.Equal(Key("SR258", "lines 5 ('t.a'), 7 (a check of 't')."), Key("SR258", "lines 6 ('t.a'), 9 (a check of 't')."));
        Assert.NotEqual(Key("SR258", "line 5 ('t.a')."), Key("SR258", "line 5 ('t.b')."));
        Assert.NotEqual(Key("SR302", "no number on line 5 of a.csv"), Key("SR302", "no number on line 6 of a.csv"));
    }
}