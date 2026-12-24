using System.Text;

namespace Soro.Tests;

/// <summary>What the 48th trial reported (Soro-Lab r48, DESIGN.md §11.254).</summary>
public class FortyEighthTimeTests
{
    // svc runs twice (10:00 to 10:02, 11:00 to 11:01); a job begins at 10:30 and ends at 10:31; a failure at 10:30:30 and at 11:00:30.
    const string Log = "2026-12-01 10:00:00 [INFO] [svc] up\n2026-12-01 10:01:00 [INFO] [svc] beat\n2026-12-01 10:02:00 [INFO] [svc] beat\n"
        + "2026-12-01 10:30:00 [INFO] [job] start a\n2026-12-01 10:30:30 [WARN] [js] Connect timed out\n2026-12-01 10:31:00 [INFO] [job] end a\n"
        + "2026-12-01 11:00:00 [INFO] [svc] up\n2026-12-01 11:00:30 [WARN] [js] Connect timed out\n2026-12-01 11:01:00 [INFO] [svc] beat\n";
    const string Book = "table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ}] [{発信}] {内容}\"\n  col 失敗 = 内容 has \"timed out\"\n"
        + "pair ジョブ from app\n  start 開始 = 内容 starts \"start\"\n  end 終了 = 内容 starts \"end\"\n"
        + "pivot 稼働 from app\n  where 発信 = \"svc\"\n  rows 区間 = runs(時刻 gap 10min where 発信 = \"svc\")\n  col 開始 = min(時刻)\n  col 終了 = max(時刻)\n";

    static Workbook Calc(string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return new Workbook(Book + more, dir);
    }

    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => Cell(wb, table, r, column))];

    [Fact]
    public void What_a_pair_or_a_pivot_has_its_source_calculate_is_no_column_of_the_source_by_the_name_written()
    {
        // (`開始` of the row of 稼働 was meant: `pair ジョブ from app` had put a `開始` into app, empty on all rows but one,
        // and the count came to 0 where it is 0 and 6, with nothing said. DESIGN.md §11.255.)
        var wb = Calc("  col 前 = count(app where 時刻 < this.開始)\n"
            + "table 外 from app\n  col 終わった = count(ジョブ where 終了 is not empty)\n  col 自分の = 開始 ?? 0\n  col 開始 = 時刻\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["0", "6"], Column(wb, "稼働", "前"));
        // The pair has them by the names written, in its columns, its `where` and a question of it.
        Assert.Equal(["2026-12-01 10:30:00"], Column(wb, "ジョブ", "開始"));
        Assert.Equal(["2026-12-01 10:31:00"], Column(wb, "ジョブ", "終了"));
        Assert.Contains("=> 1", Asked(wb, "count(ジョブ where 終了 is not empty)"));
        Assert.Contains("=> 2", Asked(wb, "count(稼働 where 区間 is not empty)"));
        // The source has no column of those names: a table made from it may have one of its own.
        Assert.Null(wb.FindTable("app")!.Find("開始"));
        Assert.Null(wb.FindTable("app")!.Find("区間"));
        Assert.Equal("2026-12-01 10:00:00", Cell(wb, "外", 0, "開始"));
        var none = Asked(wb, "count(app where 区間 is not empty)");
        Assert.Contains("unknown name '区間'", none);
        // (What is listed of the source's columns is what one may write.)
        Assert.DoesNotContain("ジョブ_開始", none);
        Assert.DoesNotContain("稼働_区間", none);
    }

    [Fact]
    public void A_pair_and_a_pivot_say_their_own_columns_of_the_sources_rows_by_the_names_written()
    {
        // The pair's `where` and `sort` (asked of the source's rows), with a column of its own among them; a pivot's `where`.
        var wb = Calc("  col 日数 = count()\n"
            + "pair 対 from app\n  by 発信\n  start 始 = 内容 = \"up\"\n  end 終 = 内容 = \"beat\"\n  col 長 = 終 - 始\n  where 終 is not empty and 長 >= 1min\n  sort 始 desc\n"
            + "pivot 日ごと from app\n  rows 日 = 時刻.date, 発信\n  where 日 = 2026-12-01 and 発信 = \"svc\"\n  col 件 = count()\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["2026-12-01 11:00:00", "2026-12-01 10:00:00"], Column(wb, "対", "始"));
        Assert.Equal(["0:01:00", "0:01:00"], Column(wb, "対", "長"));
        Assert.Equal(["5"], Column(wb, "日ごと", "件"));
    }

    [Fact]
    public void During_a_row_of_a_pivot_is_from_the_first_of_its_rows_to_the_last()
    {
        var wb = Calc("  col 間の失敗 = count(app where 失敗 during this)\n  col 間の行 = count(app during this)\n  col 挟んだ行 = count(app after this.開始 before this.終了)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (Both ends among them: `after 開始 before 終了` leaves the two rows out.)
        Assert.Equal(["3", "3"], Column(wb, "稼働", "間の行"));
        Assert.Equal(["1", "1"], Column(wb, "稼働", "挟んだ行"));
        Assert.Equal(["0", "1"], Column(wb, "稼働", "間の失敗"));
        Assert.Contains("=> 1", Asked(wb, "count(app where 失敗 during last(稼働))"));
        Assert.Contains("=> 1", Asked(wb, "sum(稼働.間の失敗)"));
        Assert.Contains("a row of the pivot '稼働' is from the first of its rows to the last", Asked(wb, "count(app during first(稼働) to next)"));
    }

    [Fact]
    public void A_mark_by_a_condition_is_said_with_where()
    {
        var wb = new Workbook("table t\n  col a : number\n  mark where a >= 2\n  - 1\n  - 2\n  - 3\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal([1, 2], wb.MarkedRows(wb.FindTable("t")!));
        // (Without the word: told what a mark under a table is.)
        var old = new Workbook("table t\n  col a : number\n  mark a >= 2\n  - 1\n", TestDirs.New());
        Assert.Contains("under a table: mark where CONDITION", Assert.Single(old.Diagnostics, d => d.Severity == Severity.Error).Message);
    }

    [Fact]
    public void A_whole_text_refused_is_kept_and_edits_of_the_draft_change_it()
    {
        // (One line of 150 was wrong, and the 150 were sent again.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        string path = Path.Combine(dir, "book.soro"), lines = string.Concat(Enumerable.Range(0, 20).Select(i => $"value v{i} = {i}\n"));
        var (written, said) = BookWriter.Propose(path, Book + "  col n = nothing + 1\n" + lines, null);
        Assert.False(written);
        Assert.Contains("give `edits` with `draft: true`", said);
        // (Without `draft`: there is no book to edit, and it says how.)
        Assert.Contains("with `draft: true`", BookWriter.Propose(path, null, [new TextEdit("nothing + 1", "1 + 1")]).Message);
        // An edit that finds nothing leaves the draft as it was; one that fixes it writes the whole.
        Assert.Contains("is not in the text that was refused", BookWriter.Propose(path, null, [new TextEdit("no such text", "x")], draft: true).Message);
        (written, said) = BookWriter.Propose(path, null, [new TextEdit("nothing + 1", "1 + 1")], draft: true);
        Assert.True(written, said);
        Assert.Contains("  col n = 1 + 1\n", File.ReadAllText(path).Replace("\r\n", "\n"));
        // Written: no draft is kept any more.
        Assert.Contains("No whole text refused in the last ten minutes is kept", BookWriter.Propose(path, null, [new TextEdit("1 + 1", "2")], draft: true).Message);
    }

    [Fact]
    public void A_claim_of_a_page_that_does_not_hold_says_where_the_first_row_is()
    {
        var wb = Calc("page p\n  失敗はない {{ check count(app where 失敗) = 0 }}\n");
        Assert.Contains("✗", CsvExport.Page(wb, wb.Decl.Pages[0]));
        // (Beside the sentence how many; here what it came to and the first: DESIGN.md §11.363.)
        var said = Assert.Single(wb.QuoteFindings(), d => d.Code == "SR264").Message;
        Assert.Contains("{{ check count(app where 失敗) = 0 }}: count(app where 失敗) is ", said);
        Assert.EndsWith("; the first at app.log:5 (Connect timed out)", said);
    }
}
