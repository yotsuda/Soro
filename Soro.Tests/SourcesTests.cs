namespace Soro.Tests;

/// <summary>A table of several sources, one under another, and what a row is read from.</summary>
public class SourcesTests
{
    static string Logs()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "app"));
        File.WriteAllText(Path.Combine(dir, "app", "web.log"),
            "{\"timestamp\":\"2027-01-05 10:00:00\",\"level\":\"Info\",\"message\":\"started\"}\n{\"timestamp\":\"2027-01-05 10:00:07\",\"level\":\"Error\",\"message\":\"timeout\"}\n");
        File.WriteAllText(Path.Combine(dir, "db.csv"), "日時,エラー内容,code\n2027-01-05 10:00:03,connection lost,57\n2027-01-05 10:00:09,retry ok,0\n");
        return dir;
    }

    static List<string> Rows(Workbook wb, string table)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => string.Join("|", t.Shown.Select(c => wb.Format(wb.GetCell(t, r, c)))))];
    }

    const string Book = """
        table 全体 from app/web.log as web, db.csv as db
          col 時刻 = web.timestamp, db.日時
          col 元 = source()
          col 内容 = web.level + ": " + web.message, db.エラー内容
          col ファイル = file()
          col 行 = line()
          sort 時刻

        """;

    [Fact]
    public void Sources_of_different_shapes_are_put_one_under_another_with_what_each_column_is_in_each()
    {
        var wb = new Workbook(Book, Logs());
        Assert.Empty(wb.Diagnostics);
        var t = wb.FindTable("全体")!;
        // The columns in the order the table says them; the rows of both, in the order of the time.
        Assert.Equal(["時刻", "元", "内容", "ファイル", "行"], t.Columns.Select(c => c.Name));
        Assert.Equal([
            "2027-01-05 10:00:00|web|Info: started|web.log|1",
            "2027-01-05 10:00:03|db|connection lost|db.csv|2",
            "2027-01-05 10:00:07|web|Error: timeout|web.log|2",
            "2027-01-05 10:00:09|db|retry ok|db.csv|3"], Rows(wb, "全体"));
        Assert.Equal("app/web.log as web, db.csv as db", t.Origin);
        // Both files are files the book reads (they are watched, and opened with the book's data).
        Assert.Equal(["db.csv", "web.log"], wb.DataFiles.Select(Path.GetFileName).Order());
        // Looked at, for now: not typed into from the preview.
        Assert.False(BookModel.Build(wb).Tables.Single().Typed);
    }

    [Fact]
    public void A_column_every_source_has_by_one_name_is_there_without_a_word_and_a_table_may_be_a_source()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "when,what,extra\n2027-01-02,one,x\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "when,what\n2027-01-01,two\n");
        string book = "table b from b.csv\n  col loud = what + \"!\"\n\ntable all from a.csv as a, b as b2\n  col said = a.what, b2.loud\n  col of = source()\n  sort when\n";
        var wb = new Workbook(book, dir);
        Assert.Empty(wb.Diagnostics);
        // `said` and `of` as the table says them, then `when` and `what`, which both have; `extra` (one has it) is not there.
        Assert.Equal(["said", "of", "when", "what"], wb.FindTable("all")!.Columns.Select(c => c.Name));
        Assert.Equal(["two!|b2|2027-01-01|two", "one|a|2027-01-02|one"], Rows(wb, "all"));
        // A source's own column by the column's name is that column: `col what = a.what, b2.what` changes nothing.
        var same = new Workbook(book.Replace("col said = a.what, b2.loud", "col what = a.what, b2.what"), dir);
        Assert.Empty(same.Diagnostics);
        Assert.Equal(["two|b2|2027-01-01", "one|a|2027-01-02"], Rows(same, "all"));
    }

    [Fact]
    public void What_a_row_is_read_from_is_said_in_any_table_that_reads_files()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "runs", "jan"));
        File.WriteAllText(Path.Combine(dir, "runs", "jan", "sales-01.csv"), "n\n1\n2\n");
        File.WriteAllText(Path.Combine(dir, "runs", "jan", "sales-02.csv"), "n\n3\n");
        string book = "table s from runs/jan/sales-*.csv\n  col f = file()\n  col st = stem()\n  col e = ext()\n  col d = folder()\n  col d2 = folder(2)\n  col l = line()\n\ntable big from s\n  where n > 1\n  col again = file()\n";
        var wb = new Workbook(book, dir);
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(["1|sales-01.csv|sales-01|csv|jan|runs|2", "2|sales-01.csv|sales-01|csv|jan|runs|3", "3|sales-02.csv|sales-02|csv|jan|runs|2"], Rows(wb, "s"));
        // Through a table made from it: the file of the row it is made from.
        Assert.Equal(["sales-01.csv", "sales-02.csv"], Rows(wb, "big").Select(r => r.Split('|')[^1]));
        var paths = new Workbook("table s from runs/jan/sales-*.csv\n  col p = path()\n  col fp = folderPath()\n  col up = folderPath(2)\n", dir);
        Assert.Equal($"1|{Path.Combine(dir, "runs", "jan", "sales-01.csv")}|{Path.Combine(dir, "runs", "jan")}|{Path.Combine(dir, "runs")}", Rows(paths, "s")[0]);
        // Rows written in the book are of no file: nothing. Outside a table, and of a table of one source, it is said.
        var inline = new Workbook("table t\n  col a\n  col f = file()\n  - 1\n", dir);
        Assert.Equal(["1|"], Rows(inline, "t"));
        Assert.Contains(new Workbook("value v = file()\n", dir).Diagnostics, d => d.Message.Contains("file() is of a row of a table that reads a file"));
        Assert.Contains("#SR217", Rows(new Workbook("table s from runs/jan/sales-*.csv\n  col x = source()\n", dir), "s")[0]);
    }

    [Theory]
    [InlineData("table t from a.csv as a, b.csv\n", "'b.csv' has no name")]
    [InlineData("table t from a.csv as a, b.csv as a\n", "'a' names two sources")]
    [InlineData("table t from a.csv as a, b.csv as b\n  col x = a.when\n  col y = a.when, b.when, 3\n", "the table has 2 sources and the column says 3 formulas")]
    public void What_is_not_written_so_is_said(string book, string says)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "when\n1\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "when\n2\n");
        Assert.Contains(new Workbook(book, dir).Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains(says));
    }

    [Fact]
    public void A_source_that_is_not_there_and_a_column_it_has_not_are_said_at_their_lines()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "when\n1\n");
        Assert.Contains(new Workbook("table t from a.csv as a, z.csv as z\n", dir).Diagnostics, d => d.Code == "SR222" && d.Line == 1);
        Assert.Contains(new Workbook("table t from a.csv as a, nothing as z\n", dir).Diagnostics, d => d.Code == "SR201" && d.Message.Contains("unknown table 'nothing'"));
        File.WriteAllText(Path.Combine(dir, "b.csv"), "at\n2\n");
        var wb = new Workbook("table t from a.csv as a, b.csv as b\n  col time = a.when, b.nope\n", dir);
        Assert.Contains("#", Rows(wb, "t")[1]);
    }
}
