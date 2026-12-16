using System.Text;

namespace Soro.Tests;

/// <summary>What the 48th trial reported (Soro-Lab r48, DESIGN.md §11.254).</summary>
public class FortyEighthTimeTests
{
    // svc runs twice (10:00 to 10:02, 11:00 to 11:01); a job begins at 10:30 and ends at 10:31; a failure at 10:30:30 and at 11:00:30.
    const string Log = "2026-12-01 10:00:00 [INFO] [svc] up\n2026-12-01 10:01:00 [INFO] [svc] beat\n2026-12-01 10:02:00 [INFO] [svc] beat\n"
        + "2026-12-01 10:30:00 [INFO] [job] start a\n2026-12-01 10:30:30 [WARN] [js] Connect timed out\n2026-12-01 10:31:00 [INFO] [job] end a\n"
        + "2026-12-01 11:00:00 [INFO] [svc] up\n2026-12-01 11:00:30 [WARN] [js] Connect timed out\n2026-12-01 11:01:00 [INFO] [svc] beat\n";
    const string Book = "table app from app.log\n  format \"{時刻:datetime} [{重さ}] [{発信}] {内容}\"\n  col 失敗 = 内容 has \"timed out\"\n"
        + "pair ジョブ from app\n  start 開始 = 内容 starts \"start\"\n  end 終了 = 内容 starts \"end\"\n"
        + "pivot 稼働 from app\n  where 発信 = \"svc\"\n  rows 区間 = runs(時刻 gap 10min)\n  col 開始 = min(時刻)\n  col 終了 = max(時刻)\n";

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
    public void A_name_read_as_a_column_a_pair_put_into_the_table_looked_at_is_said()
    {
        // (`開始` of the row of 稼働 was meant: `pair ジョブ from app` had put a `開始` into app, empty on all rows but one,
        // and the count came to 0 where it was 3 and 7, with nothing said.)
        var wb = Calc("  col 前 = count(app where 時刻 < 開始)\n  col 前の行 = count(app where 時刻 < 稼働.開始)\n  col 始まり = count(app where app.開始 != empty)\n");
        Assert.Equal(["0", "0"], Column(wb, "稼働", "前"));
        Assert.Equal(["0", "6"], Column(wb, "稼働", "前の行"));
        Assert.Equal(["1", "1"], Column(wb, "稼働", "始まり"));
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR275");
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.StartsWith("`開始` in `count(app where 時刻 < 開始)` (the column '前') is read as a column of 'app': the one `pair ジョブ` puts there (not shown), not the `開始` of this row of '稼働'.", said.Message);
        Assert.EndsWith("For this row's, write `稼働.開始`; for the other, `app.開始`", said.Message);
        // (Where the row that asks has no such name, or the table looked at has it of its own: nothing to say.)
        Assert.DoesNotContain(Calc("  col 失敗数 = count(app where 失敗 and 時刻 >= 稼働.開始)\n").Diagnostics, d => d.Code == "SR275");
        // (In a question too.)
        Assert.Contains("SR275", Asked(wb, "稼働 col x = count(app where 時刻 < 終了) show x"));
    }

    [Fact]
    public void During_a_row_of_a_pivot_is_from_the_first_of_its_rows_to_the_last()
    {
        var wb = Calc("  col 間の失敗 = count(app where 失敗 during 稼働)\n  col 間の行 = count(app during 稼働)\n  col 挟んだ行 = count(app after 開始 before 終了)\n");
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
        // (As it was written: refused, with the line to write.)
        var old = new Workbook("table t\n  col a : number\n  mark a >= 2\n  - 1\n", TestDirs.New());
        Assert.Contains("under a table the rows a condition holds for are marked with `where`: mark where a >= 2", Assert.Single(old.Diagnostics, d => d.Severity == Severity.Error).Message);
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
        var wb = Calc("page p\n  ```md\n  失敗はない {{ check count(app where 失敗) = 0 }}\n  ```\n");
        Assert.Contains("✗", CsvExport.Page(wb, wb.Decl.Pages[0]));
        Assert.EndsWith("{{ check count(app where 失敗) = 0 }}: the first at app.log:5 (Connect timed out)", Assert.Single(wb.QuoteFindings(), d => d.Code == "SR264").Message);
    }
}
