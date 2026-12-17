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

    const string Pair = "pair ジョブ from 実行\n  by id\n  start 開始 = S is not empty\n  end 終了 = E is not empty\n  col 所要 = 終了 - 開始\n";

    static Workbook Book(string under, string rows = Rows, string table = "table 実行 from ex.csv\n  col t: datetime\n")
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
        Assert.Equal(["2026-12-01 10:00:00", "2026-12-01 10:00:05", "2026-12-01 10:02:00", "2026-12-01 10:03:00"], Column(wb, "ジョブ", "開始"));
        Assert.Equal(["2026-12-01 10:00:20", "", "", "2026-12-01 10:03:30"], Column(wb, "ジョブ", "終了"));
        // How long it took, of what ended: of what did not, nothing, and no mistake (there is no row that ends it).
        Assert.Equal(["0:00:20", "", "", "0:00:30"], Column(wb, "ジョブ", "所要"));
        // Shown: what joins, the two times, what it calculates. The other columns of the row that begins are there.
        Assert.Equal(["id", "開始", "終了", "所要"], wb.FindTable("ジョブ")!.Shown.Select(c => c.Name));
        Assert.Matches(@"start a third\s+30\s", Asked(wb, "ジョブ show msg, 秒 = (終了 - 開始).seconds where 終了 is not empty sort 秒 desc top 1"));
        Assert.StartsWith("ジョブ: 2 of 4 rows", Asked(wb, "ジョブ where 終了 is empty"));
        Assert.Contains("=> 0:00:25", Asked(wb, "avg(ジョブ.所要 where ジョブ.終了 is not empty)"));
        // In the source the columns are not shown, and are said to be the pair's.
        Assert.Equal(["t", "id", "S", "E", "msg"], wb.FindTable("実行")!.Shown.Select(c => c.Name));
        Assert.Contains("(for pair ジョブ)", TextReport.Render(wb, 0));
        Assert.Contains("pair ジョブ: 4 rows from 実行", TextReport.Render(wb, 10));
    }

    [Fact]
    public void What_ends_with_nothing_begun_before_it_is_in_no_row_and_is_counted()
    {
        var wb = Book(Pair);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR262");
        Assert.Equal((Severity.Info, 6), (said.Severity, said.Line));
        Assert.StartsWith("1 row of '実行' ends what no row before it began", said.Message);
        Assert.Contains("in no row of 'ジョブ'", said.Message);
        // Every end with its beginning: nothing said.
        Assert.DoesNotContain(Book(Pair, Rows.Replace("2026-12-01 10:01:00,c,,3,end c\n", "")).Diagnostics, d => d.Code == "SR262");
    }

    [Fact]
    public void Without_by_the_row_that_ends_is_the_next_and_the_other_lines_of_a_table_stand_under_a_pair()
    {
        // No `by`: one thing at a time, in the order of the rows.
        var wb = Book("pair 区間 from 実行\n  start 開始 = S is not empty\n  end 終了 = E is not empty\n  col 所要 = 終了 - 開始\n  where id = \"a\"\n  sort 所要 desc\n  show msg, 所要\n  warn 終了 is empty or 所要 < 25s\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (b begins after a and before a's end: a is not ended, b is ended by the next end. Then `where` keeps a's.)
        Assert.Equal(["start a third", "start a", "start a again"], Column(wb, "区間", "msg"));
        Assert.Equal(["0:00:30", "", ""], Column(wb, "区間", "所要"));
        Assert.Equal(["msg", "所要"], wb.FindTable("区間")!.Shown.Select(c => c.Name));
        Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Warning && d.Table == "区間");
        // The column of times is the one a format reads as a time; a table made from the pair reads its columns.
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), "2026-12-01 10:00:00 [INFO] start req=a\n2026-12-01 10:00:05 [INFO] end req=a\n2026-12-01 10:01:00 [INFO] start req=b\n", new UTF8Encoding(false));
        var log = new Workbook("table app from app.log\n  format \"{時刻:datetime} [{重さ}] {内容}\"\n  col 要求 = match(内容, \"req=(\\w+)\")\npair 要求ごと from app\n  by 要求\n  start 開始 = 内容 starts \"start\"\n  end 終了 = 内容 starts \"end\"\n  col 所要 = 終了 - 開始\ntable 終わらない from 要求ごと\n  where 終了 is empty\n", dir);
        Assert.DoesNotContain(log.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["0:00:05", ""], Column(log, "要求ごと", "所要"));
        Assert.Equal(["b"], Column(log, "終わらない", "要求"));
        Assert.Matches(@"app\.log:3$", Asked(log, "終わらない show 要求, at"));
    }

    [Fact]
    public void What_a_pair_lacks_is_said_with_how_it_is_written()
    {
        string Said(string under, string table = "table 実行 from ex.csv\n") => string.Join(" | ", Book(under, table: table).Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));
        Assert.Contains("a pair says what begins and what ends: `start 開始 = CONDITION` and `end 終了 = CONDITION`", Said("pair ジョブ from 実行\n  by id\n  start 開始 = S is not empty\n"));
        // (A CSV file's column of times is known when it is read, not when the book is: said, where no format names it.)
        Assert.Contains("say the column of '実行' they are in, `time COLUMN`", Said(Pair));
        Assert.DoesNotContain("time COLUMN", Said(Pair + "  time t\n"));
        Assert.Contains("write: start NAME = CONDITION", Said("pair ジョブ from 実行\n  start S is not empty\n"));
        Assert.Contains("a pair has one `start`", Said(Pair + "  start 別 = S = \"u2\"\n"));
        Assert.Contains("'key' does not stand under pair", Said(Pair + "  key id\n"));
        Assert.Contains("'rows' belongs under pivot", Said(Pair + "  rows id\n"));
        Assert.Contains("'start' belongs under pair", Said("table 別 from 実行\n  start 開始 = S is not empty\n"));
        Assert.Contains("write: pair NAME from TABLE", Said("pair ジョブ\n"));
        // A name the source has: the pair's column is its own (the source's stays what it was).
        var same = Book("pair ジョブ from 実行\n  by id\n  start t = S is not empty\n  end 終了 = E is not empty\n");
        Assert.DoesNotContain(same.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(4, same.FindTable("ジョブ")!.RowCount);
        Assert.Equal("2026-12-01 10:00:20", Cell(same, "実行", 2, "t"));
    }

    [Fact]
    public void What_the_row_that_ends_a_pair_holds_is_read_by_end_and_its_column()
    {
        // (How it ended, what it came to: a column only the row that ends fills. DESIGN.md §11.142.)
        var wb = Book(Pair + "  col 秒 = end.E\n  col 終わりの文 = upper(end.msg)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["12", "", "", "9"], Column(wb, "ジョブ", "秒"));
        Assert.Equal(["END A", "", "", "END A"], Column(wb, "ジョブ", "終わりの文"));
        Assert.Equal(["id", "開始", "終了", "所要", "秒", "終わりの文"], wb.FindTable("ジョブ")!.Shown.Select(c => c.Name));
        // In its `where` too; a text that says "end.E" is a text.
        var kept = Book(Pair + "  where end.E > 10\n  col 文 = \"end.E\"\n");
        Assert.DoesNotContain(kept.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["2026-12-01 10:00:00"], Column(kept, "ジョブ", "開始"));
        Assert.Equal(["end.E"], Column(kept, "ジョブ", "文"));
    }
}