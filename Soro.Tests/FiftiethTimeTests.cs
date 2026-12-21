using System.Text;

namespace Soro.Tests;

/// <summary>What the 50th trial reported (Soro-Lab r50, DESIGN.md §11.258).</summary>
public class FiftiethTimeTests
{
    const string Log = "2026-12-01 10:00:00 [INFO] [svc] [25.10.19] Started\n"
        + "2026-12-01 10:00:05 [INFO] [js] [25.10.19] Started\n"
        + "2026-12-01 10:00:06 [INFO] [svc] [] heartbeat\n"
        + "2026-12-01 10:01:00 [INFO] [svc] [25.10.19] heartbeat\n"
        + "2026-12-01 10:09:00 [INFO] [js] [25.10.20] Started\n"
        + "2026-12-01 10:30:00 [INFO] [svc] [25.10.20] Started\n"
        + "2026-12-01 10:30:01 [ERROR] [svc] [25.10.20] System.IO.FileNotFoundException: Could not load file or assembly 'Microsoft.Management.Infrastructure, Culture=neutral, PublicKeyToken=31bf3856ad364e35'. The system cannot find the file specified.\n"
        + "2026-12-01 10:30:02 [ERROR] [svc] [25.10.20] System.IO.FileNotFoundException: Could not load file or assembly 'Microsoft.Management.Infrastructure, Version=1.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35'. The system cannot find the file specified.\n";
    const string Book = "table app from app.log\n  format \"{時刻:datetime} [{重さ}] [{発信}] [{版}] {内容}\"\n";

    static Workbook Calc(string more = "", string before = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return new Workbook(before + Book + more, dir);
    }

    static string Q(Workbook wb, string text) => wb.Embed(text).Replace("\r\n", "\n").Trim();

    [Fact]
    public void The_rows_a_value_changes_at_are_said_in_a_word()
    {
        // (`版 != prev(版 by 発信)` alone took the first row of each writer too, and `and prev(…) is not empty` was the half
        // left out. A row that says no version is no change, and the next that says the old one is none either.)
        var wb = Calc("  col 変わった = changed(版 by 発信)\nmark 更新 = first(app where 変わった)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("2", Q(wb, "{{ count(app where 変わった) }}"));
        Assert.Equal("app.log:5", Q(wb, "{{ 更新.at }}"));
        // (In a question, and without `by`: of the rows as they come.)
        Assert.Equal("2", Q(wb, "{{ count(app where changed(版 by 発信)) }}"));
        Assert.Equal("1", Q(wb, "{{ count(app where changed(重さ)) }}"));
        var no = new Workbook("table t\n  key a\n  col n = changed()\n  1\n", TestDirs.New());
        Assert.Contains(no.Diagnostics, d => d.Message.Contains("write changed(版)"));
    }

    [Fact]
    public void The_row_of_the_largest_is_asked_for_by_that_word()
    {
        var wb = Calc("  col 次まで = next(時刻 by 発信) - 時刻\nmark 途絶 = largest(app where 発信 = \"svc\", 次まで)\nmark 最短 = smallest(app, 次まで)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("app.log:4", Q(wb, "{{ 途絶.at }}"));
        // (Of two as small, the first; a row with none, the last of each writer, is not the smallest.)
        Assert.Equal("app.log:6", Q(wb, "{{ 最短.at }}"));
        Assert.Equal("app.log:4", Q(wb, "{{ largest(app where 発信 = \"svc\", 次まで).at }}"));
        // (The first by a column turned around was a second way to say it, and is told the word.)
        var turned = Calc("mark 途絶 = first(app sort 次まで desc)\n");
        Assert.Contains(turned.Diagnostics, d => d.Message.Contains("is largest(TABLE where …, 次まで)"));
        var no = Calc("mark 途絶 = largest(app where 発信 = \"svc\")\n");
        Assert.Contains(no.Diagnostics, d => d.Message.Contains("write largest(TABLE where …, COLUMN)"));
    }

    [Fact]
    public void An_exception_names_an_assembly_by_its_name_and_its_type_is_asked_for_alone()
    {
        var wb = Calc("  col 例外 = exception(内容)\n  col 型 = exceptionType(内容)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("1", Q(wb, "{{ countDistinct(app.例外) }}"));
        Assert.Equal("System.IO.FileNotFoundException: Could not load file or assembly 'Microsoft.Management.Infrastructure'. The system cannot find the file specified.", Q(wb, "{{ only(app.例外) }}"));
        Assert.Equal("System.IO.FileNotFoundException", Q(wb, "{{ only(app.型) }}"));
        Assert.Equal("1", Q(wb, "{{ countDistinct(app.内容 where 重さ = \"ERROR\") - 1 }}"));
        Assert.Equal("'A, B' loaded 'X'", Workbook.Shape("'A, B' loaded 'X, Version=2.0.0.0, Culture=neutral, PublicKeyToken=null'"));
    }

    [Fact]
    public void A_time_is_read_with_the_zone_written_a_blank_after_it()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "helm.log"), "2026-12-02 15:08:30.860 +09:00 [INF] up\n2026-12-02 06:08:31 UTC [INF] far\n2026-12-02 15:08:32 Zone [INF] opened\n", new UTF8Encoding(false));
        var wb = new Workbook("zone +09:00\ntable h from helm.log\n  format \"{時刻:datetime} [{重さ:level}] {内容}\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (Each told by the book's clock: the one written in UTC is moved to it. A word that begins with Z is no zone.)
        Assert.Equal("2026-12-02 15:08:30.860", Q(wb, "{{ first(h).時刻 }}"));
        Assert.Equal("2026-12-02 15:08:31", Q(wb, "{{ first(h where 内容 starts \"far\").時刻 }}"));
        Assert.Equal("2", Q(wb, "{{ count(h) }}"));
    }

    [Fact]
    public void A_name_Z_with_a_colon_a_blank_after_the_time_is_no_zone()
    {
        // (`Z: …` was read as the zone: the times moved by the book's clock and the line lost its writer. A `Z` close
        // after the time, and `UTC` with a colon, are still the zone. DESIGN.md §11.365.)
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), "2026-12-02 15:08:30 Z: started\n2026-12-02 06:08:31Z far\n2026-12-02 06:08:32 UTC: farther\n", new UTF8Encoding(false));
        var wb = new Workbook("zone +09:00\ntable h from app.log\n  format \"{時刻:datetime} {内容}\"\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("2026-12-02 15:08:30", Q(wb, "{{ first(h).時刻 }}"));
        Assert.Equal("Z: started", Q(wb, "{{ first(h).内容 }}"));
        Assert.Equal("2026-12-02 15:08:31", Q(wb, "{{ first(h where 内容 has \"far\").時刻 }}"));
        Assert.Equal("2026-12-02 15:08:32", Q(wb, "{{ last(h).時刻 }}"));
    }

    [Fact]
    public void A_sentence_that_says_none_and_then_quotes_the_nought_is_told()
    {
        var wb = Calc("page 所見\n  エラーの後には 1 回も出ていない {{ check count(app where 重さ = \"FATAL\") = 0 show \"回\" }}。\n\n  致命的な行は {{ check count(app where 重さ = \"FATAL\") = 0 show \"回\" }}。\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR277");
        Assert.Contains("says `いない` and then the number of a claim that it is 0", said.Message);
        Assert.Equal(Severity.Info, said.Severity);
    }

    [Fact]
    public void A_section_of_a_page_is_written_anew_by_its_heading()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        var path = Path.Combine(dir, "b.soro");
        const string page = "page 所見\n  # 分析\n\n  ## 1. 版（「全角」と \"quotes\"）\n\n  古い文。\n\n  ### 細目\n\n  細かいこと。\n\n  ## 2. 例外\n\n  {{ count(app) }} 行。\n\n";
        Assert.True(BookWriter.Propose(path, page + Book, null).Written);
        var (written, message) = BookWriter.Propose(path, null, [new TextEdit("", "## 1. 版\n\n新しい文: {{ count(app where changed(版 by 発信)) }} 回。", Block: "page 所見 ## 1.")]);
        Assert.True(written, message);
        Assert.Equal(page.Replace("  ## 1. 版（「全角」と \"quotes\"）\n\n  古い文。\n\n  ### 細目\n\n  細かいこと。\n", "  ## 1. 版\n\n  新しい文: {{ count(app where changed(版 by 発信)) }} 回。\n") + Book, File.ReadAllText(path).Replace("\r\n", "\n"));
        // (The last section ends where the page's text does. A heading that is not there, or is there twice, is said.)
        Assert.True(BookWriter.Propose(path, null, [new TextEdit("", "## 2. 例外\n\nなし。", Block: "page 所見 ## 2.")]).Written);
        Assert.Contains("  ## 2. 例外\n\n  なし。\n\n", File.ReadAllText(path).Replace("\r\n", "\n"));
        Assert.Contains("a section of a page, `page 所見 ## 2.`", BookWriter.Propose(path, null, [new TextEdit("", "x", Block: "page 所見 ## 9.")]).Message);
        Assert.Contains("or more than one does", BookWriter.Propose(path, null, [new TextEdit("", "x", Block: "page 所見 ##")]).Message);
    }

    [Fact]
    public void The_one_who_asks_says_how_wide_a_cell_is_shown()
    {
        var wb = Calc();
        Assert.DoesNotContain("The system cannot find the file specified.", wb.Query("app show 内容 where 重さ = \"ERROR\""));
        TextReport.CellWidth.Value = 400;
        try { Assert.Contains("The system cannot find the file specified.", wb.Query("app show 内容 where 重さ = \"ERROR\"")); }
        finally { TextReport.CellWidth.Value = null; }
    }

    [Fact]
    public void The_words_of_a_length_may_stand_apart_from_its_numbers()
    {
        var wb = Calc("value 窓 = 1min\nvalue 長め = 5min + 24s\n", "spans \"d 日 h 時間 m 分 s 秒\"\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("その 1 分 以内", Q(wb, "その {{ 窓 }} 以内"));
        Assert.Equal("5 分 24 秒", Q(wb, "{{ 長め }}"));
    }
}
