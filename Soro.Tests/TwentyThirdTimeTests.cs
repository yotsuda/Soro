using System.Text;

namespace Soro.Tests;

/// <summary>What the 23rd trial reported (Soro-Lab r23, DESIGN.md §11.140).</summary>
public class TwentyThirdTimeTests
{
    const string Log = "2026-12-01 10:00:00 [INFO] job a start\n2026-12-01 10:00:06 [WARN] slow\n2026-12-01 10:00:18.867 [INFO] job a end\n"
        + "2026-12-01 10:05:00 [INFO] job b start\n2026-12-01 10:05:01 [ERROR] failed\n2026-12-01 10:10:24 [INFO] job c start\n2026-12-01 10:10:30 [INFO] job c end\n";
    const string Book = "table app from app.log\n  format \"{時刻:datetime} [{重さ}] {内容}\"\n  col 名 = match(内容, \"job (\\w)\")\n"
        + "pair ジョブ from app\n  by 名\n  start 開始 = 内容 ends \"start\"\n  end 終了 = 内容 ends \"end\"\n  col 所要 = 終了 - 開始\n";

    static Workbook Calc(string more = "", string before = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return new Workbook(before + Book + more, dir);
    }

    // (As the MCP server asks: the question is checked before the book is read. It refused there what was read here.)
    static string Asked(Workbook wb, string question) => (Workbook.Unreadable(question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();
    static string Q(Workbook wb, string text) => wb.Embed(text).Replace("\r\n", "\n").Trim();

    [Fact]
    public void The_moments_looked_about_are_the_rows_of_a_table_a_condition_keeps()
    {
        var wb = Calc();
        // ("What did not end" was asked of a pair at once: `unexpected 'where'`, and five times were typed by hand.)
        foreach (var asked in new[] { "app around (ジョブ where 終了 is empty).開始 within 2s", "app around (ジョブ where ジョブ.終了 is empty).開始 before 1s after 2s" })
        {
            var said = Asked(wb, asked);
            Assert.Contains("of 1 moments", said);
            Assert.Contains("failed", said);
            Assert.DoesNotContain("slow", said);
        }
        // With a condition of the rows looked through before it, and in a page.
        Assert.Contains("1 rows within 2s of 1 moments", Asked(wb, "app where 重さ = \"ERROR\" around (ジョブ where 終了 is empty).開始 within 2s"));
        Assert.Equal("| 内容 |\n|---|\n| job b start |\n| failed |", Q(wb, "{{ app show 内容 around (ジョブ where 終了 is empty).開始 within 2s }}"));
        // What is wrong with the condition is said; and moments with no length of time after them, with how it is written.
        Assert.Contains("unknown name '無い'", Asked(wb, "app around (ジョブ where 無い is empty).開始 within 2s"));
        Assert.Contains("after the moments, a length of time: `within 30s`", Asked(wb, "app around (ジョブ where 終了 is empty).開始"));
    }

    [Fact]
    public void A_length_of_time_is_said_one_way_on_a_page_with_the_words_the_book_gives()
    {
        // (The same 18.867 seconds stood on one page as `19s`, quoted, and as `18秒`, of text(…, "s秒"): cut off.)
        var wb = Calc();
        Assert.Equal("19s and 19秒", Q(wb, "{{ first(ジョブ).所要 }} and {{ text(first(ジョブ).所要, \"s秒\") }}"));
        Assert.Contains("=> \"0分19秒\"", Asked(wb, "text(18.867s, \"m分s秒\")"));
        Assert.Contains("=> \"18.867\"", Asked(wb, "text(18.867s, \"s\\.fff\")"));
        // `spans`: the words a quote says a length with, its two largest parts as ever; a time as `times` says.
        var words = Calc(before: "spans \"d日h時間m分s秒\"\n", more: "value 長 = 6d + 13h + 56min\nvalue 中 = 5min + 24s\n");
        Assert.True(words.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", words.Diagnostics.Select(d => d.Message)));
        Assert.Equal("19秒, 6日14時間, 5分24秒, 5分", Q(words, "{{ first(ジョブ).所要 }}, {{ 長 }}, {{ 中 }}, {{ 中 - 24s }}"));
        Assert.Contains("| 6秒 |", Q(words, "{{ ジョブ show 所要 where 名 = \"c\" }}"));
        // What `spans` lacks is said with how it is written.
        Assert.Contains(Calc(before: "spans \"h時間m分\"\n").Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("each after its letter: spans \"d日h時間m分s秒\""));
    }

    [Fact]
    public void What_only_cuts_a_column_is_headed_by_the_column_and_a_row_of_a_log_is_named_by_its_place()
    {
        var wb = Calc("  warn \"始まったものは終わる\" 終了 is not empty\n");
        // (A table of a page was headed `left(firstLine(内容), 150)`.)
        Assert.StartsWith("| 時刻 | 内容 |", Q(wb, "{{ app show 時刻, left(firstLine(内容), 5) top 1 }}"));
        Assert.Matches(@"\n  内容\s+at\n  job a", Asked(wb, "app show trim(left(内容, 5)) top 1"));
        // Not beside the column itself, nor twice, nor of what is made of it otherwise.
        Assert.Contains("left(内容, 3)", Asked(wb, "app show 内容, left(内容, 3) top 1"));
        Assert.Contains("upper(内容)", Asked(wb, "app show upper(内容) top 1"));
        // (SR402 said `row 2` of a table made of a log: where the row is written opens it.)
        Assert.Contains("does not hold for 1 of 3 rows: app.log:4 (終了 = empty)", Assert.Single(wb.Diagnostics, d => d.Code == "SR402").Message);
    }

    [Fact]
    public void A_file_of_bytes_is_said_to_be_no_text_in_a_line()
    {
        var dir = TestDirs.New();
        // (A LiteDB `.db` was read as a text of columns at fixed places, and 81 KB of it given back.)
        var lite = new byte[8192];
        Encoding.ASCII.GetBytes("** This is a LiteDB file **").CopyTo(lite, 25);
        File.WriteAllBytes(Path.Combine(dir, "data.db"), lite);
        var said = Inspector.Describe(Path.Combine(dir, "data.db"));
        Assert.StartsWith("data.db is a database of LiteDB 4: Soro reads those of LiteDB 5", said);
        Assert.DoesNotContain('\n', said);
        File.WriteAllBytes(Path.Combine(dir, "blob.dat"), [.. Enumerable.Range(0, 5000).Select(i => (byte)(i % 7 == 0 ? 0 : 65 + i % 20))]);
        var blob = Inspector.Describe(Path.Combine(dir, "blob.dat"));
        Assert.StartsWith("blob.dat is no text (a binary file)", blob);
        Assert.DoesNotContain('\n', blob);
    }

    [Fact]
    public void After_a_small_edit_the_answer_is_the_lines_that_are_new_and_the_findings()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        var path = Path.Combine(dir, "b.soro");
        const string page = "page 所見\n  ```md\n  Jobs: {{ count(ジョブ) }}.\n\n  Old line.\n  ```\npage 別\n  ```md\n  Untouched.\n  ```\n";
        var first = BookWriter.Propose(path, Book + page, null);
        Assert.True(first.Written, first.Message);
        Assert.Contains("pair ジョブ", first.Message);
        // (Eight small edits of a page came back with every table and the page whole.)
        var (written, said) = BookWriter.Propose(path, null, [new TextEdit("  Old line.", "  Not ended: {{ count(ジョブ where 終了 is empty) }}, and {{ 無い }}."), new TextEdit("", "value 件 = count(app)")], brief: true);
        Assert.True(written, said);
        said = said.Replace("\r\n", "\n");
        Assert.Contains("page 所見: the lines that are new", said);
        Assert.Contains("| Not ended: 1, and ⚠", said);
        Assert.Contains("SR257", said);
        foreach (var left in new[] { "pair ジョブ", "table app", "Jobs: 3", "page 別", "value 件", "are given with their rows" }) Assert.DoesNotContain(left, said);
        // A book made anew has nothing to be brief against: all of it.
        File.Delete(path);
        Assert.Contains("pair ジョブ", BookWriter.Propose(path, Book + page, null, brief: true).Message);
    }

    [Fact]
    public void A_column_of_a_pivot_said_to_be_of_one_source_is_empty_outside_the_days_that_source_has()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-12-01 10:00:00 [INFO] a\n2026-12-05 10:00:00 [INFO] a\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "b.log"), "2026-12-02 10:00:00 [INFO] beat\n2026-12-04 10:00:00 [INFO] other\n", new UTF8Encoding(false));
        const string logs = "table a from a.log\n  format \"{時刻:datetime} [{重さ}] {内容}\"\ntable b from b.log\n  format \"{時刻:datetime} [{重さ}] {内容}\"\ntable 全体 from a, b\n  col 時刻\n  col 内容\n";
        // (The same `if(日 < robotの初日, empty, …)` was written on three columns, with a value at the margin for it, and
        // the days after the log's last were not kept empty at all.)
        var wb = new Workbook(logs + "pivot 日別 from 全体\n  rows 日 = 時刻.date every day\n  col 全部 = count()\n  col 心拍 = count(where 内容 has \"beat\") of b\n", dir);
        Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => d.Message)));
        var t = wb.FindTable("日別")!;
        Assert.Equal(["", "1", "0", "0", ""], Enumerable.Range(0, 5).Select(r => wb.Format(wb.GetCell(t, r, t.Find("心拍")!))));
        Assert.Equal(["1", "1", "0", "1", "1"], Enumerable.Range(0, 5).Select(r => wb.Format(wb.GetCell(t, r, t.Find("全部")!))));
        // What it is of must be a source, and the rows must run without a gap: said.
        string Said(string pivot) => string.Join(" | ", new Workbook(logs + pivot, dir).Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));
        Assert.Contains("'c' is no source of '全体' (sources: a, b)", Said("pivot 日別 from 全体\n  rows 日 = 時刻.date every day\n  col 心拍 = count() of c\n"));
        Assert.Contains("of a pivot whose rows run without a gap", Said("pivot 日別 from 全体\n  rows 日 = 時刻.date\n  col 心拍 = count() of b\n"));
    }
}