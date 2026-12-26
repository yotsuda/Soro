using System.Text;

namespace Soro.Tests;

/// <summary>
/// `pair`: what the rows of a log begin and end, a row each (DESIGN.md §11.135). Thought of at the 21st trial and put
/// off for what it would take to make (§11.132); made when that was said to be no reason.
/// </summary>
public class PairTests
{
    const string Rows = "t,id,S,E,msg\n"
        + "2026-12-01 10:00:00,a,u1,,start a\n"
        + "2026-12-01 10:00:05,b,u2,,start b\n"
        + "2026-12-01 10:00:20,a,,12,end a\n"
        + "2026-12-01 10:01:00,c,,3,end c\n"
        + "2026-12-01 10:02:00,a,u1,,start a again\n"
        + "2026-12-01 10:03:00,a,u1,,start a third\n"
        + "2026-12-01 10:03:30,a,,9,end a\n";

    const string Pair = "pair ジョブ from sessions\n  by id\n  start began = S is not empty\n  end ended = E is not empty\n  col took = ended - began\n";

    static Workbook Book(string under, string rows = Rows, string table = "table sessions from \"ex.csv\"\n  col t: datetime\n")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "ex.csv"), rows, new UTF8Encoding(false));
        return new Workbook(table + under, dir);
    }

    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n").TrimEnd();

    [Fact]
    public void A_pair_is_a_row_for_each_row_that_begins_with_the_time_of_the_row_that_ends_it()
    {
        var wb = Book(Pair);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // The next that ends, of the same id; what begins again before it ended is not ended (the second 'a'), and the
        // end after it is of the one begun last.
        Assert.Equal(["a", "b", "a", "a"], Column(wb, "ジョブ", "id"));
        Assert.Equal(["2026-12-01 10:00:00", "2026-12-01 10:00:05", "2026-12-01 10:02:00", "2026-12-01 10:03:00"], Column(wb, "ジョブ", "began"));
        Assert.Equal(["2026-12-01 10:00:20", "", "", "2026-12-01 10:03:30"], Column(wb, "ジョブ", "ended"));
        // How long it took, of what ended: of what did not, nothing, and no mistake (there is no row that ends it).
        Assert.Equal(["0:00:20", "", "", "0:00:30"], Column(wb, "ジョブ", "took"));
        // Shown: what joins, the two times, what it calculates. The other columns of the row that begins are there.
        Assert.Equal(["id", "began", "ended", "took"], wb.FindTable("ジョブ")!.Shown.Select(c => c.Name));
        Assert.Matches(@"start a third\s+30\s", Asked(wb, "ジョブ show msg, 秒 = (ended - began).seconds where ended is not empty sort 秒 desc top 1"));
        Assert.StartsWith("ジョブ: 2 of 4 rows", Asked(wb, "ジョブ where ended is empty"));
        Assert.Contains("=> 0:00:25", Asked(wb, "avg(ジョブ.took where ジョブ.ended is not empty)"));
        // In the source the columns are not shown, nor listed among its columns not shown: they are the pair's, which no
        // name of the source reads (§11.255, §11.301).
        Assert.Equal(["t", "id", "S", "E", "msg"], wb.FindTable("sessions")!.Shown.Select(c => c.Name));
        Assert.DoesNotContain("for pair", TextReport.Render(wb, 0));
        Assert.Contains("pair ジョブ: 4 rows from sessions", TextReport.Render(wb, 10));
    }

    [Fact]
    public void What_ends_with_nothing_begun_before_it_is_in_no_row_and_is_counted()
    {
        var wb = Book(Pair);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR262");
        Assert.Equal((Severity.Info, 6), (said.Severity, said.Line));
        Assert.StartsWith("1 row of 'sessions' ends what no row before it began", said.Message);
        Assert.Contains("in no row of 'ジョブ'", said.Message);
        // Every end with its beginning: nothing said.
        Assert.DoesNotContain(Book(Pair, Rows.Replace("2026-12-01 10:01:00,c,,3,end c\n", "")).Diagnostics, d => d.Code == "SR262");
    }

    [Fact]
    public void Without_by_the_row_that_ends_is_the_next_and_the_other_lines_of_a_table_stand_under_a_pair()
    {
        // No `by`: one thing at a time, in the order of the rows.
        var wb = Book("pair stretch from sessions\n  start began = S is not empty\n  end ended = E is not empty\n  col took = ended - began\n  where id = \"a\"\n  sort took desc\n  show msg, took\n  warn ended is empty or took < 25s\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (b begins after a and before a's end: a is not ended, b is ended by the next end. Then `where` keeps a's.)
        Assert.Equal(["start a third", "start a", "start a again"], Column(wb, "stretch", "msg"));
        Assert.Equal(["0:00:30", "", ""], Column(wb, "stretch", "took"));
        Assert.Equal(["msg", "took"], wb.FindTable("stretch")!.Shown.Select(c => c.Name));
        Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Warning && d.Table == "stretch");
        // The column of times is the one a format reads as a time; a table made from the pair reads its columns.
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), "2026-12-01 10:00:00 [INFO] start req=a\n2026-12-01 10:00:05 [INFO] end req=a\n2026-12-01 10:01:00 [INFO] start req=b\n", new UTF8Encoding(false));
        var log = new Workbook("table app from \"app.log\"\n  format \"{time:datetime} [{level}] {message}\"\n  col 要求 = match(message, \"req=(\\w+)\")\npair 要求ごと from app\n  by 要求\n  start began = message starts \"start\"\n  end ended = message starts \"end\"\n  col took = ended - began\ntable 終わらない from 要求ごと\n  where ended is empty\n", dir);
        Assert.DoesNotContain(log.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["0:00:05", ""], Column(log, "要求ごと", "took"));
        Assert.Equal(["b"], Column(log, "終わらない", "要求"));
        Assert.Matches(@"app\.log:3$", Asked(log, "終わらない show 要求, at"));
        // The preview is told which of its tables is the pair (its tab has a mark of its own): not its source, nor a table made from it.
        Assert.Equal(["要求ごと"], BookModel.Build(log).Tables.Where(t => t.Pair).Select(t => t.Name));
        // (One with a `where` too, which is read as the rows kept of the pair with every row: TableDecl.SaidAsPair.)
        var kept = new Workbook("table app from \"app.log\"\n  format \"{time:datetime} [{level}] {message}\"\n  col 要求 = match(message, \"req=(\\w+)\")\npair 要求ごと from app\n  by 要求\n  start began = message starts \"start\"\n  end ended = message starts \"end\"\n  where ended is not empty\n", dir);
        Assert.DoesNotContain(kept.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["要求ごと"], BookModel.Build(kept).Tables.Where(t => t.Pair).Select(t => t.Name));
    }

    [Fact]
    public void What_a_pair_lacks_is_said_with_how_it_is_written()
    {
        string Said(string under, string table = "table sessions from \"ex.csv\"\n") => string.Join(" | ", Book(under, table: table).Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));
        Assert.Contains("a pair says what begins and what ends: `start began = CONDITION` and `end ended = CONDITION`", Said("pair ジョブ from sessions\n  by id\n  start began = S is not empty\n"));
        // (A CSV file's column of times is known when it is read, not when the book is: said, where no format names it.)
        Assert.Contains("say the column of 'sessions' they are in, `time COLUMN`", Said(Pair));
        Assert.DoesNotContain("time COLUMN", Said(Pair + "  time t\n"));
        Assert.Contains("write: start NAME = CONDITION", Said("pair ジョブ from sessions\n  start S is not empty\n"));
        Assert.Contains("a pair has one `start`", Said(Pair + "  start 別 = S = \"u2\"\n"));
        Assert.Contains("'key' does not stand under pair", Said(Pair + "  key id\n"));
        Assert.Contains("'rows' belongs under pivot", Said(Pair + "  rows id\n"));
        Assert.Contains("'start' belongs under pair", Said("table 別 from sessions\n  start began = S is not empty\n"));
        Assert.Contains("write: pair NAME from TABLE", Said("pair ジョブ\n"));
        // A name the source has: the pair's column is its own (the source's stays what it was).
        var same = Book("pair ジョブ from sessions\n  by id\n  start t = S is not empty\n  end ended = E is not empty\n");
        Assert.DoesNotContain(same.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(4, same.FindTable("ジョブ")!.RowCount);
        Assert.Equal("2026-12-01 10:00:20", Cell(same, "sessions", 2, "t"));
    }

    [Fact]
    public void What_the_row_that_ends_a_pair_holds_is_read_by_the_name_of_the_end_and_its_column()
    {
        // (How it ended, what it came to: a column only the row that ends fills. DESIGN.md §11.142.)
        var wb = Book(Pair + "  col 秒 = ended.E\n  col 終わりの文 = upper(ended.msg)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["12", "", "", "9"], Column(wb, "ジョブ", "秒"));
        Assert.Equal(["END A", "", "", "END A"], Column(wb, "ジョブ", "終わりの文"));
        Assert.Equal(["id", "began", "ended", "took", "秒", "終わりの文"], wb.FindTable("ジョブ")!.Shown.Select(c => c.Name));
        // In its `where` too; a text that says "終了.E" is a text.
        var kept = Book(Pair + "  where ended.E > 10\n  col 文 = \"ended.E\"\n");
        Assert.DoesNotContain(kept.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["2026-12-01 10:00:00"], Column(kept, "ジョブ", "began"));
        Assert.Equal(["ended.E"], Column(kept, "ジョブ", "文"));
    }

    [Fact]
    public void The_name_of_an_end_is_its_row_wherever_it_is_read()
    {
        // (Where a silence ended, on a page: a column was added under the pair for it, `col 再開 = end.at`, and the two
        // ends of a row were said four ways. Soro-Lab r54, r57; DESIGN.md §11.289.)
        var wb = Book(Pair + "mark 最初 = first(ジョブ)\nmark 最後 = last(ジョブ)\n"
            + "value 終わりの文 = 最初.ended.msg\nvalue 始まりの文 = 最初.began.msg\nvalue 終わりの場所 = 最後.ended.at\nvalue 始まりの場所 = 最後.began.at\n"
            + "table 未完 from ジョブ\n  where ended is empty\n  col 文 = ended.msg\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.EndsWith("=> \"end a\"", Asked(wb, "終わりの文"));
        Assert.EndsWith("=> \"start a\"", Asked(wb, "始まりの文"));
        Assert.EndsWith("=> \"ex.csv:8\"", Asked(wb, "終わりの場所"));
        Assert.EndsWith("=> \"ex.csv:7\"", Asked(wb, "始まりの場所"));
        // Of a row a formula finds, of the row that asks, in a question: no column was written for any of them.
        Assert.EndsWith("=> 12", Asked(wb, "first(ジョブ where ended is not empty).ended.E"));
        Assert.EndsWith("=> 1", Asked(wb, "count(ジョブ where ended.E > 10)"));
        Assert.Matches(@"a\s+end a\s+\S+\s+b\s+\S+\s+a\s+\S+\s+a\s+end a", Asked(wb, "ジョブ show id, ended.msg"));
        Assert.EndsWith("=> 2", Asked(wb, "count(ジョブ where count(sessions where msg = this.ended.msg) > 0)"));
        // What did not end has no such row: nothing, and no mistake.
        Assert.Equal(["", ""], Column(wb, "未完", "文"));
        // A part of the time goes first, as after any time; a column the source has none of is said so.
        Assert.EndsWith("=> 2026-12-01", Asked(wb, "最初.ended.date"));
        Assert.Contains("has no column 'nothing'", Asked(wb, "最初.ended.nothing"));
        // Two pairs whose ends have one name, of two tables: a column of the row that ends, read of the one, is no
        // mistake of the other, whose table has no such column.
        var two = Book(Pair + "  col 文 = ended.msg\ntable 別\n  col t : datetime\n  col n : int\n  - 2026-12-01 10:00:00, 1\n  - 2026-12-01 10:00:05, 2\npair 別ジョブ from 別\n  start began = n = 1\n  end ended = n = 2\n");
        Assert.DoesNotContain(two.Diagnostics, d => d.Severity != Severity.Info);
        // One that the pair's own table has none of is said, of the column that reads it, once.
        var none = Book(Pair + "  col 文 = ended.nothing\n");
        Assert.Single(none.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("unknown name 'nothing'", none.Diagnostics.Single(d => d.Severity == Severity.Error).Message);
        // The word `end` is no name here.
        var old = Book(Pair + "  col 秒 = end.E\n");
        Assert.Contains(old.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("unknown name 'end'"));

        // Of a silence: where the row before it and the row after it are written, and what the row after says.
        const string quiet = "t,who,msg\n2026-12-01 10:00:00,svc,one\n2026-12-01 10:00:10,svc,two\n2026-12-01 12:00:00,svc,three\n2026-12-01 12:00:10,svc,four\n";
        var silent = Book("pair silences from sessions\n  by who\n  gap 前 to 後 over 1h\n  col 長さ = 後 - 前\nmark outage = largest(silences, 長さ)\n", quiet);
        Assert.EndsWith("=> \"ex.csv:3\"", Asked(silent, "outage.前.at"));
        Assert.EndsWith("=> \"ex.csv:4\"", Asked(silent, "outage.後.at"));
        Assert.EndsWith("=> \"three\"", Asked(silent, "outage.後.msg"));
        Assert.EndsWith("=> \"two\"", Asked(silent, "outage.前.msg"));
    }
}