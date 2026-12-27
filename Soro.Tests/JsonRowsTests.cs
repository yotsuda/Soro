using System.Text;

namespace Soro.Tests;

/// <summary>A file of JSON read as a table: each object a row, its keys the columns. Read, and not written.</summary>
public class JsonRowsTests
{
    // The log of a robot of UiPath: the time and the level, then an object, on each line.
    const string Log =
        "10:24:19.0937 Info {\"message\":\"Main execution started\",\"level\":\"Information\",\"timeStamp\":\"2026-11-07T10:24:19.0937+09:00\",\"processName\":\"Invoices\",\"jobId\":\"a1\"}\n" +
        "10:24:20.5121 Info {\"message\":\"Read 12 rows, 3 skipped\",\"level\":\"Information\",\"timeStamp\":\"2026-11-07T10:24:20.5121+09:00\",\"processName\":\"Invoices\",\"jobId\":\"a1\",\"rows\":12,\"activityInfo\":{\"name\":\"Read Range\",\"ok\":true}}\n" +
        "\n" +
        "10:24:21.0004 Error {\"message\":\"Could not find \\\"Save\\\"\\nat Main.xaml\",\"level\":\"Error\",\"timeStamp\":\"2026-11-07T10:24:21.0004+09:00\",\"processName\":\"Invoices\",\"jobId\":\"a1\",\"tags\":[\"ui\",1],\"note\":null}\n" +
        "the robot stopped here\n";

    static string Write(string name, string text)
    {
        var path = Path.Combine(TestDirs.New(), name);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }

    static List<string> Rows(CsvStore store) => [.. store.Shown(0, 100).Select(r => string.Join("|", r.Cells))];

    static string Header(CsvStore store) => string.Join(" ", store.Rows(0, 0).Sheet.Header);

    [Fact]
    public void Each_object_is_a_row_and_its_keys_are_the_columns()
    {
        var store = CsvStore.Open(Write("2026-11-07_Execution.log", Log));
        Assert.True(store.ReadOnly);
        // The columns in the order they first come; a key inside an object is named with both; a line with no object has a column of its own.
        Assert.Equal("message level timeStamp processName jobId rows activityInfo_name activityInfo_ok tags note _line", Header(store));
        Assert.Equal(4, store.RowCount);
        var rows = Rows(store);
        Assert.Equal("Main execution started|Information|2026-11-07T10:24:19.0937+09:00|Invoices|a1||||||", rows[0]);
        Assert.Equal("Read 12 rows, 3 skipped|Information|2026-11-07T10:24:20.5121+09:00|Invoices|a1|12|Read Range|true|||", rows[1]);
        Assert.Equal("Could not find \"Save\"\nat Main.xaml|Error|2026-11-07T10:24:21.0004+09:00|Invoices|a1||||[\"ui\",1]||", rows[2]);
        Assert.Equal("||||||||||the robot stopped here", rows[3]);
        store.Close();
    }

    [Fact]
    public void The_rows_are_filtered_and_sorted_as_those_of_a_CSV_file()
    {
        var store = CsvStore.Open(Write("run.jsonl", Log));
        store.Filter([new ColumnFilter(1, "Error", null)]);
        Assert.Equal(1, store.ShownCount);
        store.Filter([]);
        store.Sort(0, false);
        Assert.StartsWith("Could not find", store.Shown(0, 1)[0].Cells[0]);
    }

    [Fact]
    public void A_file_that_was_written_on_is_read_again()
    {
        var path = Write("run.log", Log);
        var store = CsvStore.Open(path);
        Assert.False(store.Reload());
        File.AppendAllText(path, "10:25:00.0000 Info {\"message\":\"done\",\"level\":\"Information\",\"seconds\":41.5}\n");
        Assert.True(store.Reload());
        Assert.Equal(5, store.RowCount);
        Assert.EndsWith("seconds", Header(store));
        Assert.Equal("41.5", store.Shown(4, 1)[0].Cells[^1]);
    }

    [Fact]
    public void An_array_of_objects_in_a_json_file_is_rows_too()
    {
        var store = CsvStore.Open(Write("people.json", "﻿ [\n  {\"name\": \"Aoki\", \"age\": 41, \"first name\": \"Rin\"},\n  {\"name\": \"Baba\", \"address\": {\"city\": \"Kobe\"}}\n]\n"));
        Assert.Equal("name age first_name address_city", Header(store));
        Assert.Equal(["Aoki|41|Rin|", "Baba|||Kobe"], Rows(store));
    }

    [Fact]
    public void Several_logs_read_as_one_table_have_the_columns_of_them_all()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "day1.log"), "09:00 Info {\"message\":\"a\",\"level\":\"Information\"}\n09:01 Info {\"message\":\"b\",\"level\":\"Error\",\"code\":7}\n");
        // Another day: a key of its own, and the same keys in another order.
        File.WriteAllText(Path.Combine(dir, "day2.log"), "09:00 Info {\"level\":\"Error\",\"robot\":\"r2\",\"message\":\"c\"}\n");
        var wb = new Workbook("table logs from \"day*.log\"\ntable errors from logs\n  where level = \"Error\"\n", dir);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        var logs = wb.FindTable("logs")!;
        Assert.Equal("message level code robot", string.Join(" ", logs.Columns.Select(c => c.Name)));
        Assert.Equal(["a|Information||", "b|Error|7|", "c|Error||r2"],
            Enumerable.Range(0, logs.RowCount).Select(r => string.Join("|", logs.Columns.Select(c => wb.Format(wb.GetCell(logs, r, c))))));
        Assert.Equal(2, wb.FindTable("errors")!.RowCount);
        // The grid of one of them has that file's own columns.
        Assert.Equal("level robot message", Header(CsvStore.Open(Path.Combine(dir, "day2.log"))));
    }

    [Fact]
    public void The_time_of_a_line_is_a_day_and_a_time_with_parts_and_between_two_of_them_lies_a_length_of_time()
    {
        var path = Write("run.log", Log);
        var book = """
            table logs from "run.log"
              col day = timeStamp.date
              col hour = timeStamp.hour
              col second = timeStamp.second
              col month = timeStamp.yearMonth
              col since = timeStamp - prev(timeStamp)
            table late from logs
              where timeStamp >= 2026-11-07T10:24:20
            table thatDay from logs
              where timeStamp >= 2026-11-07 and level is not empty

            value took = max(thatDay.timeStamp) - min(thatDay.timeStamp)
            value last = max(thatDay.timeStamp)
            """;
        var wb = new Workbook(book, Path.GetDirectoryName(path)!);
        var logs = wb.FindTable("logs")!;
        string Cell(int row, string column) => wb.Format(wb.GetCell(logs, row, logs.Find(column)!));
        // Where it was written (+09:00) is left out: the time is as the machine's clock showed.
        Assert.Equal("2026-11-07 10:24:19.093", Cell(0, "timeStamp"));
        Assert.Equal("2026-11-07", Cell(0, "day"));
        Assert.Equal("10", Cell(0, "hour"));
        Assert.Equal("21", Cell(2, "second"));
        Assert.Equal("2026-11", Cell(2, "month"));
        Assert.Equal("0:00:01.418", Cell(1, "since"));
        Assert.Equal(2, wb.FindTable("late")!.RowCount);
        Assert.Equal(3, wb.FindTable("thatDay")!.RowCount);
        var values = wb.Values.ToDictionary(v => v.Name, v => wb.Format(v.Value));
        Assert.Equal("0:00:01.907", values["took"]);      // (the nearest thousandth, not cut off)
        Assert.Equal("2026-11-07 10:24:21", values["last"]);
        // A part a day and a time has not, and one a date has not.
        Assert.Contains("SR209", new Workbook("table logs from \"run.log\"\n  col x = timeStamp.quarter\n", Path.GetDirectoryName(path)!).Diagnostics.Select(d => d.Code));
    }

    // (That Excel calculates the same from them was seen with Excel itself: tools/Check-Xlsx.ps1 samples/logs/logs.soro.)
    [Fact]
    public void In_an_Excel_workbook_the_parts_are_Excels_and_a_length_of_time_is_its_days()
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "samples"))) dir = Path.GetDirectoryName(dir)!;
        var target = Path.Combine(TestDirs.New(), "logs.xlsx");
        XlsxExport.Write(Workbook.Load(Path.Combine(dir, "samples", "logs", "logs.soro")), target);
        using var zip = System.IO.Compression.ZipFile.OpenRead(target);
        var sheets = string.Concat(zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/")).Select(e => new StreamReader(e.Open()).ReadToEnd()));
        Assert.Contains("HOUR(logs[[#This Row],[timeStamp]])", sheets);
        Assert.Contains("INT(logs[[#This Row],[timeStamp]])", sheets);
        Assert.Contains("(IF(COUNT(logs[timeStamp])=0,\"\",MAX(logs[timeStamp]))-IF(COUNT(logs[timeStamp])=0,\"\",MIN(logs[timeStamp])))", sheets);
        Assert.Contains("[h]:mm:ss", string.Concat(zip.Entries.Where(e => e.FullName == "xl/styles.xml").Select(e => new StreamReader(e.Open()).ReadToEnd())));
    }

    [Fact]
    public void A_day_and_a_time_is_read_as_systems_write_it()
    {
        static string? Read(string text) => Workbook.TryDateTime(text, out var t) ? Workbook.DateTimeText(t) : null;
        Assert.Equal("2027-01-31 10:24:19", Read("2027-01-31T10:24:19Z"));
        Assert.Equal("2027-01-31 10:24:19.093", Read("2027-01-31T10:24:19.0937+09:00"));
        Assert.Equal("2027-01-31 10:24:00", Read("2027-01-31 10:24"));
        Assert.Equal("2027-01-05 09:05:07", Read("2027/1/5 9:05:07"));
        Assert.Null(Read("2027-01-31"));
        Assert.Null(Read("2027-01-31 25:00"));
        Assert.Null(Read("10:24:19"));
    }

    [Fact]
    public void A_file_with_no_object_in_it_is_not_a_table()
    {
        var e = Assert.Throws<InvalidDataException>(() => CsvStore.Open(Write("plain.log", "started\nstopped\n")));
        Assert.Contains("holds no rows of JSON", e.Message);
        // (Looked at, it is a text, with its lines: DESIGN.md §11.100. A broken .jsonl still says where.)
        Assert.StartsWith("other.log is a text: no rows of JSON", Inspector.Describe(Write("other.log", "nothing here\n")));
        Assert.Contains("holds no rows of JSON", Inspector.Describe(Write("other.jsonl", "nothing here\n")));
    }

    // (DESIGN.md §11.237: an empty session's log among 428 was said to hold no rows 428 times, and the table had none.)
    [Fact]
    public void An_empty_file_among_others_is_no_rows_and_one_that_is_no_JSON_is_said_once()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.jsonl"), "{\"type\":\"x\",\"n\":1}\n{\"type\":\"y\",\"n\":2}\n");
        File.WriteAllText(Path.Combine(dir, "b.jsonl"), "");
        File.WriteAllText(Path.Combine(dir, "c.jsonl"), "{\"type\":\"x\",\"n\":3}\n");
        var wb = new Workbook("table t from \"*.jsonl\"\n", dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        Assert.Equal(3, wb.FindTable("t")!.RowCount);

        File.WriteAllText(Path.Combine(dir, "d.jsonl"), "started\nstopped\n");
        wb = new Workbook("table t from \"*.jsonl\"\n", dir);
        Assert.Single(wb.Diagnostics, d => d.Code == "SR223" && d.Message.StartsWith("d.jsonl holds no rows of JSON"));
        Assert.Equal(3, wb.FindTable("t")!.RowCount);

        // Alone, an empty file has no columns either, and is said to be empty, as an empty CSV file is.
        Assert.Contains(new Workbook("table e from \"b.jsonl\"\n", dir).Diagnostics, d => d.Code == "SR223" && d.Message.Contains("'b.jsonl' is empty"));
    }

    // (DESIGN.md §11.237: the ids of the tool calls in Claude Code's logs were 230,000 columns, 200 GB of CSV.)
    [Fact]
    public void An_object_whose_keys_are_ids_is_one_column_and_a_wide_record_is_not()
    {
        var dir = TestDirs.New();
        // Spread over two files, each with fewer ids than a record may have: told by them together.
        for (int f = 0; f < 2; f++)
            File.WriteAllLines(Path.Combine(dir, $"s{f}.jsonl"), Enumerable.Range(0, 40).Select(i =>
            {
                int id = f * 40 + i;
                var wide = string.Join(",", Enumerable.Range(0, 100).Select(k => $"\"m{k}\":{k + i}"));
                return $"{{\"n\":{id},\"inputs\":{{\"toolu_{id:D4}\":{{\"file\":\"a{id}.cs\"}}}},\"metrics\":{{{wide}}}}}";
            }));
        var wb = new Workbook("table t from \"s*.jsonl\"\n  col total = sum(n)\n", dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var t = wb.FindTable("t")!;
        var names = t.Columns.Select(c => c.Name).ToList();
        Assert.Contains("inputs", names);
        Assert.DoesNotContain(names, n => n.StartsWith("inputs_"));
        Assert.Contains("metrics_m99", names);
        Assert.Equal(80, t.RowCount);
        Assert.Equal("{\"toolu_0041\":{\"file\":\"a41.cs\"}}", wb.Format(wb.GetCell(t, 41, t.Find("inputs")!)));
        Assert.Equal("100", wb.Format(wb.GetCell(t, 41, t.Find("metrics_m99")!)));
        // One file of them by itself has too few ids to tell: its keys are columns.
        Assert.Contains("inputs_toolu_0000_file", new Workbook("table t from \"s0.jsonl\"\n", dir).FindTable("t")!.Columns.Select(c => c.Name));
    }

    // (DESIGN.md §11.238: a log of 18 kinds by `type`, 933 columns told one by one, and its files said to be two kinds.)
    [Fact]
    public void Rows_of_kinds_are_said_by_kind_and_columns_few_rows_fill_are_named()
    {
        var dir = TestDirs.New();
        static string Row(int i) => (i % 3) switch
        {
            0 => $"{{\"type\":\"assistant\",\"uuid\":\"u{i}\",\"model\":\"m\",\"tokens\":{i}}}",
            1 => $"{{\"type\":\"user\",\"uuid\":\"u{i}\",\"text\":\"t{i}\"}}",
            _ => $"{{\"type\":\"title\",\"title\":\"x\"{(i == 2 ? ",\"rare\":1" : "")}}}",
        };
        File.WriteAllLines(Path.Combine(dir, "a.jsonl"), Enumerable.Range(0, 300).Select(Row));
        var said = Inspector.Describe(Path.Combine(dir, "a.jsonl"));
        Assert.Contains("Rows of 3 kinds by type", said);
        Assert.Contains("`where type = \"assistant\"`", said);
        Assert.Contains("  assistant ×100: model, tokens", said);   // not uuid: user rows fill it too
        Assert.Contains("  user ×100: text", said);
        Assert.Contains("columns fewer than 1% of the rows fill, not described: rare", said);
        Assert.DoesNotContain("\nrare:", said);

        // Another file of them, with a column of numbers the first has not: read alike, its column typed too.
        File.WriteAllLines(Path.Combine(dir, "b.jsonl"), Enumerable.Range(0, 30).Select(i => $"{{\"type\":\"cost\",\"usd\":{i}}}"));
        var both = Inspector.Describe(Path.Combine(dir, "*.jsonl"));
        Assert.Contains("They are read alike", both);
        Assert.Contains("  col tokens : <unit, or int / number>", both);
        Assert.Contains("  col usd : <unit, or int / number>", both);
    }

    // (DESIGN.md §11.239: a row written on line 53 was said at :102, the lines its messages took in the CSV made of it.)
    [Fact]
    public void A_row_is_where_the_file_writes_it_past_cells_of_several_lines_and_blank_lines()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "run.jsonl"),
            "{\"id\":\"a\",\"msg\":\"one\\ntwo\\nthree\"}\n" +
            "\n" +
            "{\"id\":\"b\",\"msg\":\"x\"}\n" +
            "{\"id\":\"c\",\"msg\":\"y\\r\\nz\"}\n" +
            "{\"id\":\"d\",\"msg\":\"w\"}\n");
        var wb = new Workbook("table t from \"run.jsonl\"\nmark at \"run.jsonl:4\"\n", dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var t = wb.FindTable("t")!;
        Assert.Equal(["run.jsonl:1", "run.jsonl:3", "run.jsonl:4", "run.jsonl:5"], Enumerable.Range(0, t.RowCount).Select(r => wb.PlaceName(t, r)));
        // The mark names the row the file writes on line 4.
        Assert.Contains("c", wb.Query("t marked"));
        Assert.DoesNotContain("| b", wb.Query("t marked"));
        // The file's own grid: its line 3 (b) is set out on the CSV's line 5 (names 1, a on 2 to 4).
        var path = Path.Combine(dir, "run.jsonl");
        Assert.Equal(5, Workbook.GridLine(path, 3));
        Assert.Equal(3, Workbook.PlaceOfGridLine(path, 5));
    }

    // (DESIGN.md §11.240: which tools a session called was in an array of each message, and `match` found the first.)
    [Fact]
    public void Each_item_of_an_array_is_a_row_with_the_rest_of_its_row()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.jsonl"),
            "{\"id\":\"m1\",\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"hi\"},{\"type\":\"tool_use\",\"name\":\"Read\",\"input\":{\"file\":\"a.cs\"}}]}}\n" +
            "{\"id\":\"m2\",\"message\":{\"content\":[]}}\n" +
            "{\"id\":\"m3\",\"message\":{\"content\":[\"plain\",{\"type\":\"tool_use\",\"name\":\"Grep\"}]}}\n" +
            "{\"id\":\"m4\"}\n");
        var wb = new Workbook("""
            table items from "log.jsonl"
              each message_content
            value tools = count(items where message_content_type = "tool_use")
            """, dir);
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var t = wb.FindTable("items")!;
        string Cell(int r, string c) => t.Find(c) is { } col ? wb.Format(wb.GetCell(t, r, col)) : "-";
        Assert.Equal(["m1|text|hi|", "m1|tool_use||Read", "m2|||", "m3||plain|", "m3|tool_use||Grep", "m4|||"],
            Enumerable.Range(0, t.RowCount).Select(r => $"{Cell(r, "id")}|{Cell(r, "message_content_type")}|{(Cell(r, "message_content_text") is { Length: > 0 } x ? x : Cell(r, "message_content"))}|{Cell(r, "message_content_name")}"));
        Assert.Equal("a.cs", Cell(1, "message_content_input_file"));
        Assert.Equal("2", wb.Format(wb.Values.First(v => v.Name == "tools").Value));
        // Each item is where its row is written.
        Assert.Equal(["log.jsonl:1", "log.jsonl:1", "log.jsonl:2", "log.jsonl:3", "log.jsonl:3", "log.jsonl:4"], Enumerable.Range(0, t.RowCount).Select(r => wb.PlaceName(t, r)));

        // With a `where` under it too (the table that reads the file is another then, and `each` went missing there).
        var chosen = new Workbook("table t from \"log.jsonl\"\n  each message_content\n  where message_content_type = \"tool_use\"\n", dir).FindTable("t")!;
        Assert.Equal(2, chosen.RowCount);

        // A column the rows have not, and a file of no JSON: said, once.
        var none = new Workbook("table t from \"log.jsonl\"\n  each content\n", dir);
        Assert.Single(none.Diagnostics, d => d.Code == "SR223" && d.Message.Contains("have no column content"));
        File.WriteAllText(Path.Combine(dir, "a.csv"), "x\n1\n");
        Assert.Contains(new Workbook("table t from \"a.csv\"\n  each x\n", dir).Diagnostics, d => d.Code == "SR223" && d.Message.Contains("rows of JSON"));
    }

    [Fact]
    public void A_book_reads_it_as_it_reads_a_CSV_file_and_does_not_write_to_it()
    {
        var path = Write("run.log", Log);
        var book = """
            table logs from "run.log"
              col rows : int
            table errors from logs
              where level = "Error"

            value read = sum(logs.rows ?? 0)
            """;
        var wb = new Workbook(book, Path.GetDirectoryName(path)!);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
        Assert.Equal(4, wb.FindTable("logs")!.RowCount);
        Assert.Equal(1, wb.FindTable("errors")!.RowCount);
        Assert.Contains("12", TextReport.Render(wb));

        var (written, message) = RowEditor.Apply(book, Path.GetDirectoryName(path)!, "logs", [new RowOp("delete", "1")]);
        Assert.False(written);
        Assert.Contains("file of JSON", message);
        Assert.Equal(Log, File.ReadAllText(path));
    }
}
