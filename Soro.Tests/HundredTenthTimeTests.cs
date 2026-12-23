namespace Soro.Tests;

/// <summary>
/// The 110th trial (DESIGN.md §11.404): a product's setup logs again. A row found by a condition that is the same
/// whatever row asks is found once (`時刻.date`, `印.時刻`, another table's row); `count(where … sum(OTHER.列))` is of
/// this table's rows; the errors known already are the rows of a table; and the sign after `（…）` has no space.
/// </summary>
public class HundredTenthTimeTests
{
    static string Folder()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), """
            2026-12-01 10:00:00 Chk check failed (0x80004005)
            2026-12-01 10:00:01 Upd nothing newer (0xC025006E)
            2026-12-02 10:00:00 Ecs Failed to copy settings (0x80070005)
            2026-12-02 10:00:01 Ecs Failed to open settings (0x80070005)

            """.Replace("\r\n", "\n"));
        File.WriteAllText(Path.Combine(dir, "b.log"), """
            2026-12-03 10:00:00 Chk check failed (0x80004005)
            2026-12-03 10:00:01 Chk done

            """.Replace("\r\n", "\n"));
        return dir;
    }

    const string Read = """
        table logs from "*.log"
          format "{時刻:datetime} {発信} {内容}"
          find 内容 "({コード:hex})"
          col 元 = file()

        """;

    static string Lf(string text) => text.Replace("\r\n", "\n");

    static Workbook Book(string more = "", string? dir = null) => new(Lf(Read) + Lf(more), dir ?? Folder());

    static string Ask(Workbook wb, string question) => wb.Query(question).Split("=>")[^1].Trim();

    // What the same condition comes to on every row, whether it is found once or anew.
    [Theory]
    [InlineData("count(logs where 元 = first(logs where 時刻.date = 2026-12-02).元)", "4")]
    [InlineData("count(logs where 元 = first(logs where 時刻.date = 2026-12-03 and 発信 = \"Chk\").元)", "2")]
    [InlineData("count(logs where 時刻 > 印.時刻 and 発信 != 印.発信)", "2")]
    [InlineData("count(logs where 元 = last(logs where 発信 = 印.発信).元)", "4")]
    [InlineData("count(logs where 発信 != first(人 where 数 = 2).名)", "4")]
    [InlineData("count(logs where len(発信) != max(人.数) and 発信 != \"Upd\")", "0")]
    public void A_condition_the_same_for_every_row_keeps_the_same_rows(string question, string answer) =>
        Assert.Equal(answer, Ask(Book("""

            mark 印 = first(logs where 発信 = "Ecs")
            table 人
              col 名
              col 数 : int
              - Upd, 1
              - Ecs, 2
              - Chk, 3
            """), question));

    [Fact]
    public void What_asks_by_its_own_row_is_still_found_for_each()
    {
        var wb = Book("""
              col 前日まで = count(logs where 時刻.date < this.時刻.date)
              col 同じ日の頭 = first(logs where 時刻.date = this.時刻.date).発信

            """.TrimStart('\n'));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var logs = wb.FindTable("logs")!;
        Assert.Equal(["0", "0", "2", "2", "4", "4"], Enumerable.Range(0, 6).Select(r => wb.Format(wb.GetCell(logs, r, logs.Find("前日まで")!)).Trim()));
        Assert.Equal(["Chk", "Chk", "Ecs", "Ecs", "Chk", "Chk"], Enumerable.Range(0, 6).Select(r => wb.Format(wb.GetCell(logs, r, logs.Find("同じ日の頭")!)).Trim()));
    }

    // (Refused before: `qty` was looked for among the columns of the table the inner aggregate names.)
    [Fact]
    public void An_aggregate_of_another_table_in_a_condition_leaves_the_rows_this_tables()
    {
        var wb = new Workbook(Lf("""
            table 上限
              col 種
              col 数 : int
              - a, 2
              - b, 1

            table t
              col 量 : int
              col 違う = count(where 量 != max(上限.数 where 種 = "a"))
              col 逆 = count(where sum(上限.数) = 量)
              - 2
              - 3
              - 3

            """), TestDirs.New());
        Assert.Empty(wb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var t = wb.FindTable("t")!;
        // (And Excel's formula is of the rows of the same table.)
        var xlsx = Path.Combine(TestDirs.New(), "a.xlsx");
        Assert.DoesNotContain(XlsxExport.Write(wb, xlsx).Notes, n => n.Contains("is not known"));
        Assert.Equal(("2", "2"), (wb.Format(wb.GetCell(t, 0, t.Find("違う")!)).Trim(), wb.Format(wb.GetCell(t, 0, t.Find("逆")!)).Trim()));
    }

    // The errors known already, as the guide writes them: rows of a CSV file beside the common book, which a case uses.
    [Fact]
    public void The_errors_known_already_are_rows_of_a_table_every_case_reads()
    {
        var dir = Folder();
        var common = Path.Combine(dir, "common");
        Directory.CreateDirectory(common);
        File.WriteAllText(Path.Combine(common, "known.csv"), "発信,コード,語,意味\nChk,0x80004005,,無害\nEcs,,copy,設定の写し\n");
        File.WriteAllText(Path.Combine(common, "acme.soro"), Lf("""
            table logs from logs "*.log"
              format "{時刻:datetime} {発信} {内容}"
              find 内容 "({コード:hex})"
              col 意味 = first(既知 where 発信 = this.発信 and (コード is empty or コード = this.コード) and (語 is empty or this.内容 has 語)).意味
              subset 未知 where コード is not empty and 意味 is empty

            table 既知 from "known.csv"

            pivot 既知別 from logs
              where コード is not empty
              rows 意味
              col 件数 = count()

            """));
        var wb = new Workbook("use \"common/acme.soro\"\nfolder logs \".\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity >= Severity.Warning);
        Assert.Equal("2", Ask(wb, "count(未知)"));
        Assert.Equal("2", Ask(wb, "既知別[\"無害\"].件数"));
        Assert.Equal("1", Ask(wb, "既知別[\"設定の写し\"].件数"));
    }
}
