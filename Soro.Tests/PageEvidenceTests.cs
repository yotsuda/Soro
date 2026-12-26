namespace Soro.Tests;

/// <summary>
/// A page written out with its evidence (DESIGN.md §11.231, Soro-Lab roadmap E9): after it, the rows it rests on as their
/// files have them, for a developer a case is escalated to, who reads lines and not the book.
/// </summary>
public class PageEvidenceTests
{
    const string Log = """
        2026-12-15 10:00:00 [INFO] job A start
        2026-12-15 10:00:01 [INFO] working
        2026-12-15 10:00:05 [INFO] job A end
        2026-12-15 10:01:00 [INFO] job B start
        2026-12-15 10:01:02 [ERROR] disk full
            at Disk.Write(Block b)
            at Job.Run()
        2026-12-15 10:01:09 [INFO] job B end
        2026-12-15 10:02:00 [INFO] job C start
        """;

    const string Book = """
        table app from "app.log"
          format "{時刻:datetime} [{重さ}] {内容}"

        pair ジョブ from app
          start 開始 = 内容 has "start"
          end 終了 = 内容 has "end"
          mark where 終了 - 開始 > 6s

        check "エラーなし" count(app where 重さ = "ERROR") = 0

        table 予定
          key 名前
          col 名前 : text
          col 時間 : int
          - A, 5
          - B, 9
          mark where 時間 > 8

        page 報告
          ジョブは {{ count(ジョブ) }} 件。
        """;

    static (Workbook Book, string Dir) Make(string book = Book, string log = Log)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), log.Replace("\r\n", "\n") + "\n");
        return (new Workbook(book, dir), dir);
    }

    [Fact]
    public void The_rows_a_page_rests_on_follow_it_as_their_files_have_them()
    {
        var (wb, dir) = Make();
        var page = CsvExport.Page(wb, wb.Decl.Pages[0], evidence: true);
        Assert.StartsWith("ジョブは 3 件。\n\n## Evidence\n", page);
        Assert.Contains("- `app`: 7 rows of app.log", page);
        // (As of when the file was read: when it was written last, with the offset of this clock.)
        Assert.Contains($"\nWritten last: {new DateTimeOffset(File.GetLastWriteTime(Path.Combine(dir, "app.log"))).ToString("yyyy-MM-dd HH:mm zzz", System.Globalization.CultureInfo.InvariantCulture)} (app.log).\n", page);
        Assert.Contains("**Checks**: 0 of 1 hold.", page);
        Assert.Contains("- ✗ エラーなし (`count(app where 重さ = \"ERROR\") = 0`)", page);
        // A check at the margin that no row should be so: the row it counted, the stack trace under it its own lines.
        Assert.Contains("""
            **app.log:5** · `app` · ✗ エラーなし (`count(app where 重さ = "ERROR") = 0`)

            ~~~text
              3  2026-12-15 10:00:05 [INFO] job A end
              4  2026-12-15 10:01:00 [INFO] job B start
            > 5  2026-12-15 10:01:02 [ERROR] disk full
            > 6      at Disk.Write(Block b)
            > 7      at Job.Run()
              8  2026-12-15 10:01:09 [INFO] job B end
              9  2026-12-15 10:02:00 [INFO] job C start
            ~~~
            """.Replace("\r\n", "\n"), page);
        // A row of a pair: from where it began to where it ended, both marked.
        Assert.Contains("**app.log:4** to **app.log:8** · `ジョブ` · `mark where 終了 - 開始 > 6s`", page);
        Assert.Contains("> 4  2026-12-15 10:01:00 [INFO] job B start\n  5  2026-12-15 10:01:02 [ERROR] disk full", page);
        Assert.Contains("> 8  2026-12-15 10:01:09 [INFO] job B end", page);
        // A row of no file: by its key and its cells.
        Assert.Contains("**`予定` B** · `予定` · `mark where 時間 > 8`\n\n> 名前: B · 時間: 9", page);
        // Without: the page alone.
        Assert.Equal("ジョブは 3 件。\n", CsvExport.Page(wb, wb.Decl.Pages[0]));
    }

    [Fact]
    public void What_a_book_masks_is_not_in_the_lines_it_shows()
    {
        var (wb, _) = Make("""
            book
              mask secrets

            table app from "app.log"
              format "{時刻:datetime} [{重さ}] {内容}"
              mark where 内容 has "login"

            page 報告
              {{ count(app) }}
            """, """
            2026-12-15 10:00:00 [INFO] login password=hunter2
            2026-12-15 10:00:01 [INFO] working
            """);
        var page = CsvExport.Page(wb, wb.Decl.Pages[0], evidence: true);
        Assert.Contains("**app.log:1**", page);
        Assert.DoesNotContain("hunter2", page);

        // A column masked by name: the row by its cells, that column not shown.
        (wb, _) = Make("""
            table app from "app.log"
              format "{時刻:datetime} [{重さ}] {内容}"
              mask 内容
              mark where 重さ = "ERROR"

            page 報告
              {{ count(app) }}
            """);
        page = CsvExport.Page(wb, wb.Decl.Pages[0], evidence: true);
        Assert.Contains("**app.log:5**", page);
        Assert.DoesNotContain("disk full", page);
        Assert.Contains("内容: (masked)", page);
    }

    [Fact]
    public void So_many_rows_and_no_more_and_none_is_said()
    {
        var lines = string.Join("\n", Enumerable.Range(0, Workbook.MostEvidenceRows + 5).Select(i => $"2026-12-15 10:{i / 60:00}:{i % 60:00} [ERROR] e{i}"));
        var (wb, _) = Make("""
            table app from "app.log"
              format "{時刻:datetime} [{重さ}] {内容}"
              mark where 重さ = "ERROR"

            page 報告
              {{ count(app) }}
            """, lines);
        var page = CsvExport.Page(wb, wb.Decl.Pages[0], evidence: true);
        Assert.Equal(Workbook.MostEvidenceRows, page.Split('\n').Count(l => l.StartsWith("**app.log:")));
        Assert.Contains("*… 5 rows more, not shown.*", page);

        (wb, _) = Make("""
            table app from "app.log"
              format "{時刻:datetime} [{重さ}] {内容}"

            page 報告
              {{ count(app) }}
            """);
        Assert.Contains("No row is marked, and every check that is of rows holds.", CsvExport.Page(wb, wb.Decl.Pages[0], evidence: true));
    }

    [Fact]
    public void A_table_is_written_without_evidence_and_a_page_as_HTML_with_it()
    {
        var (wb, dir) = Make();
        string book = Path.Combine(dir, "b.soro");
        var table = TabExport.Write(wb, book, "app", evidence: true);
        Assert.Null(table.Path);
        Assert.Contains("the evidence is of a page", table.Error);
        var html = TabExport.Write(wb, book, "報告", Path.Combine(dir, "報告.html"), evidence: true);
        Assert.Null(html.Error);
        Assert.Contains("disk full", File.ReadAllText(html.Path!));
    }
}
