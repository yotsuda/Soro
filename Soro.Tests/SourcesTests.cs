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
        File.WriteAllText(Path.Combine(dir, "db.csv"), "日時,エラーmessage,code\n2027-01-05 10:00:03,connection lost,57\n2027-01-05 10:00:09,retry ok,0\n");
        return dir;
    }

    static List<string> Rows(Workbook wb, string table)
    {
        var t = wb.FindTable(table)!;
        return [.. Enumerable.Range(0, t.RowCount).Select(r => string.Join("|", t.Shown.Select(c => wb.Format(wb.GetCell(t, r, c)))))];
    }

    const string Book = """
        table all from "app/web.log" as web, "db.csv" as db
          col time
            of web = timestamp
            of db = 日時
          col 元 = source()
          col message
            of web = level + ": " + message
            of db = エラーmessage
          col ファイル = file()
          col 行 = line()
          sort time

        """;

    [Fact]
    public void Sources_of_different_shapes_are_put_one_under_another_with_what_each_column_is_in_each()
    {
        var wb = new Workbook(Book, Logs());
        Assert.Empty(wb.Diagnostics);
        var t = wb.FindTable("all")!;
        // The columns in the order the table says them; the rows of both, in the order of the time.
        Assert.Equal(["time", "元", "message", "ファイル", "行"], t.Columns.Select(c => c.Name));
        Assert.Equal([
            "2027-01-05 10:00:00|web|Info: started|web.log|1",
            "2027-01-05 10:00:03|db|connection lost|db.csv|2",
            "2027-01-05 10:00:07|web|Error: timeout|web.log|2",
            "2027-01-05 10:00:09|db|retry ok|db.csv|3"], Rows(wb, "all"));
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
        string book = "table b from \"b.csv\"\n  col loud = what + \"!\"\n\ntable all from \"a.csv\" as a, b as b2\n  col said\n    of a = what\n    of b2 = loud\n  col of = source()\n  sort when\n";
        var wb = new Workbook(book, dir);
        Assert.Empty(wb.Diagnostics);
        // `said` and `of` as the table says them, then `when` and `what`, which both have; `extra` (one has it) is not there.
        Assert.Equal(["said", "of", "when", "what"], wb.FindTable("all")!.Columns.Select(c => c.Name));
        Assert.Equal(["two!|b2|2027-01-01|two", "one|a|2027-01-02|one"], Rows(wb, "all"));
        // A source's own column by the column's name is that column: `col what`, `a = what`, `b2 = what` changes nothing.
        var same = new Workbook(book.Replace("col said\n    of a = what\n    of b2 = loud\n", "col what\n    of a = what\n    of b2 = what\n"), dir);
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
        string book = "table s from \"runs/jan/sales-*.csv\"\n  col f = file()\n  col st = stem()\n  col e = ext()\n  col d = folder()\n  col d2 = folder(2)\n  col l = line()\n\ntable big from s\n  where n > 1\n  col again = file()\n";
        var wb = new Workbook(book, dir);
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(["1|sales-01.csv|sales-01|csv|jan|runs|2", "2|sales-01.csv|sales-01|csv|jan|runs|3", "3|sales-02.csv|sales-02|csv|jan|runs|2"], Rows(wb, "s"));
        // Through a table made from it: the file of the row it is made from.
        Assert.Equal(["sales-01.csv", "sales-02.csv"], Rows(wb, "big").Select(r => r.Split('|')[^1]));
        var paths = new Workbook("table s from \"runs/jan/sales-*.csv\"\n  col p = path()\n  col fp = folderPath()\n  col up = folderPath(2)\n", dir);
        Assert.Equal($"1|{Path.Combine(dir, "runs", "jan", "sales-01.csv")}|{Path.Combine(dir, "runs", "jan")}|{Path.Combine(dir, "runs")}", Rows(paths, "s")[0]);
        // Rows written in the book are of no file: nothing. Outside a table, and of a table of one source, it is said.
        var inline = new Workbook("table t\n  col a\n  col f = file()\n  - 1\n", dir);
        Assert.Equal(["1|"], Rows(inline, "t"));
        Assert.Contains(new Workbook("value v = file()\n", dir).Diagnostics, d => d.Message.Contains("file() is of a row of a table that reads a file"));
        Assert.Contains("#SR217", Rows(new Workbook("table s from \"runs/jan/sales-*.csv\"\n  col x = source()\n", dir), "s")[0]);
    }

    [Theory]
    [InlineData("table t from \"a.csv\" as a, \"b.csv\"\n", "\"b.csv\" has no name")]
    [InlineData("table t from \"a.csv\" as a, \"b.csv\" as a\n", "'a' names two sources")]
    [InlineData("table t from \"a.csv\" as a, \"b.csv\" as b\n  col y\n    of a = when\n    of a = when\n", "what 'y' is in 'a' is said once")]
    [InlineData("table t from \"a.csv\" as a, \"b.csv\" as b\n  col y\n    of a = when\n", "'b' has no column 'y': write `col y?` to have it empty there, or say what 'y' is there, on a line under `col y`: b = FORMULA")]
    public void What_is_not_written_so_is_said(string book, string says)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "when\n1\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "when\n2\n");
        Assert.Contains(new Workbook(book, dir).Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains(says));
    }

    // `col 版` where only some sources have one: which have it and which have not, and the line to write, which then does.
    // (It said that the table has none, and listed the table's columns. DESIGN.md §11.120.)
    [Fact]
    public void A_column_only_some_sources_have_is_said_with_the_sources_that_lack_it()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "when,版\n1,x\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "when\n2\n");
        File.WriteAllText(Path.Combine(dir, "c.csv"), "when\n3\n");
        const string book = "table 全 from \"a.csv\" as a, \"b.csv\" as b, \"c.csv\" as c\n  col 版\n";
        var said = Assert.Single(new Workbook(book, dir).Diagnostics);
        Assert.Equal(("SR205", 2), (said.Code, said.Line));
        Assert.Equal("'全' has no column '版', as not each of its sources has one: a has it, b, c have not. Write `col 版?`: empty in those (or say what it is there, on a line under it: of b, c = a formula of their columns)", said.Message);
        Assert.Empty(new Workbook(book + "    of b, c = empty\n", dir).Diagnostics);
        Assert.Empty(new Workbook(book.Replace("col 版", "col 版?"), dir).Diagnostics);
        // One that none has is a new column's, as it was.
        Assert.Contains(new Workbook("table 全 from \"a.csv\" as a, \"b.csv\" as b\n  col 新\n", dir).Diagnostics, d => d.Message.Contains("'全' has no column '新' (columns: when); a new column needs a formula"));
    }

    // `col NAME?`: the sources' own column, empty in those that have none (DESIGN.md §11.122).
    [Fact]
    public void A_column_said_with_a_question_mark_is_empty_in_the_sources_that_lack_it()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "when,版,額\n1,x,10\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "when,題\n2,t\n");
        File.WriteAllText(Path.Combine(dir, "c.csv"), "when,版,額\n3,y,20\n");
        string[] Of(string under, string from = "\"b.csv\" as b, \"a.csv\" as a, \"c.csv\" as c")
        {
            var wb = new Workbook($"unit 円\ntable 全 from {from}\n  col when\n{under}", dir);
            Assert.Empty(wb.Diagnostics);
            return [.. Rows(wb, "全")];
        }
        Assert.Equal(["2|", "1|x", "3|y"], Of("  col 版?\n"));
        // A source added later needs no line; a line under it is for one that says it another way.
        Assert.Equal(["1|x|10", "3|y|20"], Of("  col 版?\n", "\"a.csv\" as a, \"c.csv\" as c"));
        Assert.Equal(["2|t", "1|x", "3|y"], Of("  col 版?\n    of b = 題\n"));
        Assert.Equal(["2|", "1|x", "3|Y"], Of("  col 版?\n    note \"版のnum\"\n    of c = upper(版)\n"));
        // With a type, and with a formula of the column: of the sources that have it.
        Assert.Equal(["2|", "1|10円", "3|20円"], Of("  col 額? : 円\n").Select(r => r.Replace(" ", "")));
        Assert.Equal(["2|", "1|X", "3|Y"], Of("  col 版? = upper(版)\n"));
        Assert.Equal(["2|", "1|X", "3|Y"], Of("  col 版? = upper(版) : text\n"));
        // It is a column of the table: added up, asked for, passed on to a table made from it.
        var made = new Workbook("table 全 from \"b.csv\" as b, \"a.csv\" as a, \"c.csv\" as c\n  col 額? : 円\n  sort when\ntable 大 from 全\n  where 額 > 15円\nvalue 計 = sum(全.額 where 全.額 is not empty)\nunit 円\n", dir);
        Assert.Empty(made.Diagnostics);
        Assert.Contains("30 円", made.Query("計"));
        Assert.Equal(["20 円|3"], Rows(made, "大"));
        Assert.Equal(["版", "題"], made.InSomeSources(made.FindTable("全")!).Select(c => c.Name).Order(StringComparer.Ordinal));
        Assert.Equal("b", made.InSomeSources(made.FindTable("全")!).Single(c => c.Name == "題").Having);
    }

    [Theory]
    [InlineData("table 全 from \"a.csv\" as a, \"b.csv\" as b\n  col 版本?\n", "none of the sources of '全' has a column '版本'")]
    [InlineData("table 全 from \"a.csv\" as a, \"b.csv\" as b\n  col 版?\n    of b = 版\n", "'b' has no column '版'")]
    [InlineData("table 全 from \"a.csv\" as a, \"b.csv\" as b\n  col 新? = upper(when)\n", "does not read it: write col 新 = upper(when)")]
    [InlineData("table t from \"a.csv\"\ntable u from t\n  col 版?\n", "`col 版?` is a column the data may not have: of a table that reads files")]
    [InlineData("table t from \"a.csv\"\npivot p from t\n  rows 組? = upper(版)\n", "`col 組?` is a column the data may not have")]
    public void A_question_mark_after_a_column_is_for_what_some_sources_have(string book, string says)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "when,版\n1,x\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "when\n2\n");
        Assert.Contains(new Workbook(book, dir).Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains(says));
    }

    // A type on the column's line is that of each source's column (it was passed over without a word, DESIGN.md §11.122).
    [Fact]
    public void A_type_said_of_a_column_of_several_sources_is_that_of_each_sources_column()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "id,額\n001,10\n");
        File.WriteAllText(Path.Combine(dir, "b.csv"), "id,料\n002,20\n");
        // (A table of the book has its types by its own lines: what is not of the type there is said, not made so.)
        const string named = "table a from \"a.csv\"\n  col id : text\n  col 額 : 円\ntable b from \"b.csv\"\n  col id : text\n";
        foreach (var (tables, from) in new[] { ("", "\"a.csv\" as a, \"b.csv\" as b"), (named, "a, b") })
        {
            var wb = new Workbook($"unit 円\n{tables}table 全 from {from}\n  col id : text\n  col 額 : 円\n    of b = 料 * 1円\n  total 額\n", dir);
            Assert.Empty(wb.Diagnostics);
            Assert.Equal(["001|10 円", "002|20 円"], Rows(wb, "全"));
        }
        Assert.Contains(new Workbook("table a from \"a.csv\"\ntable b from \"a.csv\"\n  col 額 : 円\ntable 全 from a, b\n  col 額 : 円\nunit 円\n", dir).Diagnostics, d => d.Code == "SR302" && d.Message.Contains("'額' is declared 円"));
        // What is not of the type is said, where it is.
        File.WriteAllText(Path.Combine(dir, "c.csv"), "id,額\n003,two\n");
        Assert.Contains(new Workbook("table 全 from \"a.csv\" as a, \"c.csv\" as c\n  col id\n  col 額 : 円\nunit 円\n", dir).Diagnostics, d => d.Severity == Severity.Error);
        // None of them, some of them: said once, not for each source.
        var none = Assert.Single(new Workbook("table 全 from \"a.csv\" as a, \"b.csv\" as b\n  col 新 : text\n", dir).Diagnostics);
        Assert.Equal("none of the sources of '全' has a column '新' (a: id, 額; b: id, 料)", none.Message);
        var some = Assert.Single(new Workbook("table 全 from \"a.csv\" as a, \"b.csv\" as b, \"b.csv\" as c\n  col 額 : 円\nunit 円\n", dir).Diagnostics);
        Assert.Equal("'b', 'c' have no column '額': write `col 額?` to have it empty there, or say what '額' is there, on a line under `col 額`: b, c = FORMULA", some.Message);
    }

    // Each word a finding lists is one that is read there (DESIGN.md §11.120).
    [Fact]
    public void The_words_a_finding_lists_are_those_that_are_read()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "when\n1\n");
        string[] Unknown(string book) => [.. new Workbook(book, dir).Diagnostics.Select(d => d.Message).Where(m => m.Contains("unknown keyword"))];
        foreach (var word in Soro.Syntax.BookParser.MarginWords) Assert.Empty(Unknown(word + "\n"));
        foreach (var word in Soro.Syntax.BookParser.TableWords) Assert.Empty(Unknown($"table t from \"a.csv\"\n  {word}\n"));
        foreach (var word in Soro.Syntax.BookParser.PivotWords) Assert.Empty(Unknown($"table t from \"a.csv\"\n\npivot p from t\n  {word}\n"));
        Assert.Contains("use, folder, places, sig", Assert.Single(Unknown("fodler \"C:/logs\"\n")));
    }

    [Fact]
    public void A_source_that_is_not_there_and_a_column_it_has_not_are_said_at_their_lines()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.csv"), "when\n1\n");
        Assert.Contains(new Workbook("table t from \"a.csv\" as a, \"z.csv\" as z\n", dir).Diagnostics, d => d.Code == "SR222" && d.Line == 1);
        Assert.Contains(new Workbook("table t from \"a.csv\" as a, nothing as z\n", dir).Diagnostics, d => d.Code == "SR201" && d.Message.Contains("unknown table 'nothing'"));
        File.WriteAllText(Path.Combine(dir, "b.csv"), "at\n2\n");
        var wb = new Workbook("table t from \"a.csv\" as a, \"b.csv\" as b\n  col time\n    of a = when\n    of b = nope\n", dir);
        Assert.Contains("#", Rows(wb, "t")[1]);
    }

    // ---- bookmarks ----

    const string Marked = """
        table all from "app/web.log" as web, "db.csv" as db
          col time
            of web = timestamp
            of db = 日時
          col 元 = source()
          col message
            of web = level + ": " + message
            of db = エラーmessage
          sort time
          mark where message has "TIMEOUT"

        mark at "db.csv:2"

        """;

    [Fact]
    public void Rows_are_marked_by_a_condition_or_by_where_they_are_written_and_looked_at_with_the_rows_about_them()
    {
        var wb = new Workbook(Marked, Logs());
        Assert.Empty(wb.Diagnostics);
        var t = wb.FindTable("all")!;
        // `has`: the text somewhere in the cell, large and small letters alike. `at`: the file and the line, whatever the order of the rows.
        Assert.Equal([1, 2], wb.MarkedRows(t));
        Assert.Equal([false, true, true, false], Enumerable.Range(0, 4).Select(r => wb.IsMarked(t, r)));
        // Alone; with a row before and after each (stretches that meet are one); among rows in another order.
        Assert.Equal(2, wb.Viewed(t, [], around: 0).RowCount);
        Assert.Equal(4, wb.Viewed(t, [], around: 1).RowCount);
        var back = wb.Viewed(t, [], 0, true, around: 0);                     // (by the time, the latest first)
        Assert.Equal(["2027-01-05 10:00:07", "2027-01-05 10:00:03"], Enumerable.Range(0, 2).Select(r => wb.Format(wb.GetCell(back, r, back.Find("time")!))));
        Assert.True(wb.IsMarked(back, 0));
        // Asked as a question: the marked rows, or with rows about them and a sign before the marked ones.
        Assert.StartsWith("all: 2 of 4 rows are marked", wb.Query("all marked"));
        var about = wb.Query("all marked within 1 rows").Replace("\r\n", "\n").Split('\n');
        // (The row a `mark at` names has ★ before it, the one a condition marks *: DESIGN.md §11.71. Each list says so.)
        Assert.Equal(["★", "*"], about.Where(l => l.StartsWith('*') || l.StartsWith('★')).Select(l => l[..1]));
        Assert.Contains("1 of them named by `mark at` (★)", about[0]);
        var alone = wb.Query("all marked").Replace("\r\n", "\n").Split('\n');
        Assert.Equal(["★", "*"], alone.Where(l => l.StartsWith('*') || l.StartsWith('★')).Select(l => l[..1]));
        Assert.Equal(6, about.Length);
        Assert.True(BookModel.Build(wb).Tables.Single().Marks);
        Assert.Contains("marks no rows", new Workbook(Marked.Replace("  mark where message has \"TIMEOUT\"\n", "").Replace("mark at \"db.csv:2\"\n", ""), Logs()).Query("all marked"));
    }

    [Fact]
    public void Other_mark_at_lines_calculate_nothing_again_and_mark_the_rows_as_written_now()
    {
        var dir = Logs();
        var wb = new Workbook(Marked, dir);
        Assert.Equal([1, 2], wb.MarkedRows(wb.FindTable("all")!));
        // The book made from the one before, as the editor makes it: the rows marked as written now, and nothing of the
        // book calculated again.
        Workbook Next(string text, params int[] marked)
        {
            var next = Equivalence.Next(wb, text);
            Assert.Empty(Equivalence.Remade(wb, next));
            Assert.Equal(marked, next.MarkedRows(next.FindTable("all")!));
            return wb = next;
        }
        // A name added to a `mark at` line, a line of it added at the end.
        Next(Marked.Replace("mark at \"db.csv:2\"", "mark at \"db.csv:2\", \"web.log:1\""), 0, 1, 2);
        Next(Marked + "\nmark at \"db.csv:3\"\n", 1, 2, 3);
        Assert.True(BookModel.Build(wb).Tables.Single().Marks);
        Assert.Contains("3 of 4 rows are marked", wb.Query("all marked"));
        // Taken away: the rows a condition marks stay.
        string now = Marked.Replace("mark at \"db.csv:2\"\n", "");
        Next(now, 2);
        // Put at the head of the book, every line under it moves (where a line stands is not calculated).
        Next("mark at \"db.csv:2\"\n" + now, 1, 2);
        // Another condition: what it marks is found again (a mark is asked of the rows, not calculated with the book).
        var other = now.Replace("TIMEOUT", "ERROR");
        var changed = Equivalence.Next(wb, other);
        Assert.Empty(Equivalence.Remade(wb, changed));
        Equivalence.Same(new Workbook(other, dir), changed, "another condition");
    }

    [Fact]
    public void A_row_is_bookmarked_with_a_name_from_the_preview_and_the_name_goes_with_the_bookmark()
    {
        var dir = Logs();
        string path = Path.Combine(dir, "b.soro");
        static string Applied(string text, GridChange change)
        {
            Assert.True(change.Ok, change.Message);
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            foreach (var e in change.Edits) lines[e.Line] = lines[e.Line][..e.Start] + e.Text + lines[e.Line][e.End..];
            foreach (var c in change.Cuts.OrderByDescending(c => c.First)) lines.RemoveRange(c.First, c.Last - c.First + 1);
            return string.Join("\n", lines);
        }
        var wb = new Workbook(Marked, dir);
        var t = wb.FindTable("all")!;
        // A row no line names: `mark NAME = TABLE["FILE:LINE"]`, under the last mark at the margin. A text quotes it.
        string named = Applied(Marked, GridEditor.MarkNamed(wb, path, Marked, t, t, 0, "始まり"));
        Assert.Contains("\nmark at \"db.csv:2\"\nmark 始まり = all[\"web.log:1\"]\n", named);
        var nb = new Workbook(named, dir);
        var nt = nb.FindTable("all")!;
        Assert.Empty(nb.Diagnostics);
        Assert.Equal([0, 1, 2], nb.MarkedRows(nt));
        Assert.Contains("web.log:1", nb.Embed("{{ 始まり.at }}"));
        // A row a `mark at` names: the name in its place (one mark, with its name).
        string renamed = Applied(Marked, GridEditor.MarkNamed(wb, path, Marked, t, t, 1, "切断"));
        Assert.Contains("\nmark 切断 = all[\"db.csv:2\"]\n", renamed);
        Assert.DoesNotContain("mark at", renamed);
        var rb = new Workbook(renamed, dir);
        Assert.Empty(rb.Diagnostics);
        Assert.Equal([1, 2], rb.MarkedRows(rb.FindTable("all")!));
        // Not taken: what is no name, a name the book has, a row that has a name.
        Assert.Contains("cannot be the name", GridEditor.MarkNamed(wb, path, Marked, t, t, 0, "two words").Message);
        Assert.Contains("has a 'all' already", GridEditor.MarkNamed(wb, path, Marked, t, t, 0, "all").Message);
        // A row that has a name: renamed, and where the book says the name too (a formula, a text's `{{ }}`), not in a
        // comment nor in quotes (DESIGN.md §3.48). Its own name again: nothing.
        string quoting = named + "\nvalue 始時 = 始まり.at // 始まり: the first\nvalue 句 = \"始まり\"\n\nabout\n  始まり: {{ 始まり.at }}\n";
        var qb = new Workbook(quoting, dir);
        Assert.Empty(qb.Diagnostics.Where(d => d.Severity == Severity.Error));
        var change = GridEditor.MarkNamed(qb, path, quoting, qb.FindTable("all")!, qb.FindTable("all")!, 0, "began");
        Assert.Contains("Renamed '始まり' to 'began', and where the book says it (2)", change.Message);
        string renamedAgain = Applied(quoting, change);
        Assert.Contains("\nmark began = all[\"web.log:1\"]\n", renamedAgain);
        Assert.Contains("\nvalue 始時 = began.at // 始まり: the first\nvalue 句 = \"始まり\"\n", renamedAgain);
        Assert.Contains("\n  始まり: {{ began.at }}\n", renamedAgain);
        Assert.Empty(new Workbook(renamedAgain, dir).Diagnostics.Where(d => d.Severity == Severity.Error));
        Assert.False(GridEditor.MarkNamed(qb, path, quoting, qb.FindTable("all")!, qb.FindTable("all")!, 0, "始まり").Ok);
        // Its bookmark taken away: the line goes, and the name with it. (It was named again by a `mark at`, and stayed
        // marked; then the name stayed as a `value`, a row by a name written the other way.)
        var gone = GridEditor.Mark(nb, path, named, nt, nt, 0);
        Assert.Contains("taken away, and its name with it ('始まり')", gone.Message);
        string after = Applied(named, gone);
        Assert.DoesNotContain("始まり", after);
        var ab = new Workbook(after, dir);
        Assert.Empty(ab.Diagnostics);
        Assert.Equal([1, 2], ab.MarkedRows(ab.FindTable("all")!));
        // Where the book reads the name, the star goes and the name stays: the line is a `value` (DESIGN.md §11.396).
        var read = GridEditor.Mark(qb, path, quoting, qb.FindTable("all")!, qb.FindTable("all")!, 0);
        Assert.True(read.Ok);
        Assert.Contains("taken away; '始まり', which the book reads, still names the row (`value`)", read.Message);
        string kept = Applied(quoting, read);
        Assert.Contains("\nvalue 始まり = all[\"web.log:1\"]\n", kept);
        var asValue = new Workbook(kept, dir);
        Assert.Empty(asValue.Diagnostics.Where(d => d.Severity == Severity.Error));
        Assert.DoesNotContain(0, asValue.MarkedRows(asValue.FindTable("all")!));
        Assert.Equal(qb.Embed("{{ 始まり.at }}"), asValue.Embed("{{ 始まり.at }}"));
    }

    [Fact]
    public void A_mark_given_a_name_where_it_is_not_taken_is_told_how_the_name_is_written()
    {
        var dir = Logs();
        // `mark NAME at FILE:LINE` at the margin: the name goes with the table whose row it is.
        var at = new Workbook(Marked.Replace("mark at \"db.csv:2\"", "mark 切断 at db.csv:2"), dir);
        Assert.Contains(at.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("mark 切断 = TABLE[\"db.csv:2\"]"));
        // Any other line at the margin is told both forms.
        var other = new Workbook(Marked.Replace("mark at \"db.csv:2\"", "mark db.csv:2"), dir);
        Assert.Contains(other.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("mark NAME = TABLE[\"FILE:LINE\"]"));
        // Under a table it is a condition of a column the table does not have: it is said a name is given at the margin.
        var under = new Workbook(Marked.Replace("  mark where message has \"TIMEOUT\"", "  mark 失敗 = first(all where message has \"TIMEOUT\")"), dir);
        Assert.Contains(under.Diagnostics, d => d.Message.Contains("a name for one row, `mark NAME = first(TABLE where …)`, stands at the margin of the book"));
    }

    [Fact]
    public void A_row_is_marked_and_unmarked_from_the_preview_by_a_line_of_the_book()
    {
        var dir = Logs();
        string path = Path.Combine(dir, "b.soro");
        var wb = new Workbook(Marked, dir);
        var t = wb.FindTable("all")!;
        string Applied(string text, GridChange change)
        {
            Assert.True(change.Ok, change.Message);
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            foreach (var e in change.Edits) lines[e.Line] = lines[e.Line][..e.Start] + e.Text + lines[e.Line][e.End..];
            foreach (var c in change.Cuts.OrderByDescending(c => c.First)) lines.RemoveRange(c.First, c.Last - c.First + 1);
            return string.Join("\n", lines);
        }
        // A row of a file is named at the margin of the book: it is that row in every table that reads the file. On
        // the line that names rows there already; a book that has none gets one at its end, under an empty line (no
        // other line moves, so the book takes it without being calculated again: see Workbook.TakeMarks).
        Assert.Equal("web.log:1", wb.MarkName(t, 0));
        string more = Applied(Marked, GridEditor.Mark(wb, path, Marked, t, t, 0));
        Assert.Contains("\nmark at \"db.csv:2\", \"web.log:1\"\n", more);
        var again = new Workbook(more, dir);
        Assert.Empty(again.Diagnostics);
        Assert.Equal([0, 1, 2], again.MarkedRows(again.FindTable("all")!));
        string none = Marked.Replace("mark at \"db.csv:2\"\n", "");
        var plain = new Workbook(none, dir);
        string first = Applied(none, GridEditor.Mark(plain, path, none, plain.FindTable("all")!, plain.FindTable("all")!, 3));
        Assert.EndsWith("  mark where message has \"TIMEOUT\"\n\nmark at \"db.csv:3\"\n\n", first);
        Assert.StartsWith("table all from", first);
        var firstBook = new Workbook(first, dir);
        Assert.Equal([2, 3], firstBook.MarkedRows(firstBook.FindTable("all")!));

        // Unmarked: its name taken out of that line; the line with it, when it was the only one.
        string less = Applied(more, GridEditor.Mark(again, path, more, again.FindTable("all")!, again.FindTable("all")!, 1));
        Assert.Contains("\nmark at \"web.log:1\"\n", less);
        var last = new Workbook(less, dir);
        Assert.Equal([0, 2], last.MarkedRows(last.FindTable("all")!));
        Assert.DoesNotContain("mark at", Applied(less, GridEditor.Mark(last, path, less, last.FindTable("all")!, last.FindTable("all")!, 0)));
        // A row a condition marks is named too, apart from it (DESIGN.md §11.71): named, it is both; the name taken away,
        // the condition still marks it.
        Assert.False(wb.IsNamed(t, 2));
        Assert.True(wb.IsMarked(t, 2));
        string both = Applied(Marked, GridEditor.Mark(wb, path, Marked, t, t, 2));
        Assert.Contains("\nmark at \"db.csv:2\", \"web.log:2\"\n", both);
        var bothBook = new Workbook(both, dir);
        var bothTable = bothBook.FindTable("all")!;
        Assert.True(bothBook.IsNamed(bothTable, 2));
        Assert.Equal([1, 2], bothBook.NamedMarkedRows(bothTable));
        Assert.Equal([1, 2], bothBook.MarkedRows(bothTable));
        Assert.Equal((true, 1), (bothBook.WhyMarked(bothTable, 2).Named, bothBook.WhyMarked(bothTable, 2).Conditions.Count));
        string back = Applied(both, GridEditor.Mark(bothBook, path, both, bothTable, bothTable, 2));
        Assert.Equal(Marked.Replace("\r\n", "\n"), back);
        var backBook = new Workbook(back, dir);
        Assert.False(backBook.IsNamed(backBook.FindTable("all")!, 2));
        Assert.True(backBook.IsMarked(backBook.FindTable("all")!, 2));

        // From the grid of the file itself: the row by the file and the line there, at the margin of the book.
        string file = Path.Combine(dir, "db.csv");
        string fromGrid = Applied(Marked, GridEditor.MarkFile(wb, path, Marked, file, 3));
        Assert.Contains("\nmark at \"db.csv:2\", \"db.csv:3\"\n", fromGrid);
        var marked = new Workbook(fromGrid, dir);
        Assert.Equal([(file, 2), (file, 3)], marked.MarkedAtMargin().Select(m => (m.File, m.Line)));
        Assert.Contains("\nmark at \"db.csv:2\"\n", Applied(fromGrid, GridEditor.MarkFile(marked, path, fromGrid, file, 3)));
        // The line put at the top of a book goes with the empty line under it: the book is as it was.
        var top = new Workbook(none, dir);
        string put = Applied(none, GridEditor.MarkFile(top, path, none, file, 3));
        Assert.Equal(none.Replace("\r\n", "\n"), Applied(put, GridEditor.MarkFile(new Workbook(put, dir), path, put, file, 3)));
        // (A row a condition marks is named there too, by its line in the file's grid; a file the book does not read is none of its.)
        Assert.Contains("\nmark at \"db.csv:2\", \"web.log:2\"\n", Applied(Marked, GridEditor.MarkFile(wb, path, Marked, Path.Combine(dir, "app", "web.log"), 3)));
        Assert.Contains("does not read", GridEditor.MarkFile(wb, path, Marked, Path.Combine(dir, "other.csv"), 2).Message);
    }

    [Fact]
    public void A_mark_at_the_margin_marks_the_row_in_every_table_that_reads_the_file()
    {
        var dir = Logs();
        string book = "mark at \"db.csv:3\"\n\ntable db from \"db.csv\"\n\ntable late from db\n  sort 日時 desc\n\ntable all from \"app/web.log\" as web, \"db.csv\" as d\n  col time\n    of web = timestamp\n    of d = 日時\n  sort time\n\ntable rates\n  col a\n  - 1\n";
        var wb = new Workbook(book, dir);
        Assert.Empty(wb.Diagnostics);
        Assert.Equal([1], wb.MarkedRows(wb.FindTable("db")!));
        Assert.Equal([0], wb.MarkedRows(wb.FindTable("late")!));
        Assert.Equal([3], wb.MarkedRows(wb.FindTable("all")!));
        // A table that reads no file has nothing of it.
        Assert.False(wb.HasMarks(wb.FindTable("rates")!));
        // At the margin a mark names rows of files: a condition stands under its table.
        Assert.Contains(new Workbook("mark 日時 has \"x\"\n" + book, dir).Diagnostics, d => d.Message.Contains("at the margin a mark names rows of files"));
    }

    [Theory]
    [InlineData("  mark where message\n", "a mark is a condition")]
    [InlineData("  mark at 3\n", "'3' names no row")]
    [InlineData("  mark at \"db.csv:3\"\n", "is a row of a file: it is marked at the margin of the book")]
    [InlineData("  mark\n", "under a table: mark where CONDITION")]
    [InlineData("  mark where message has 3\n", "`has` looks for a text")]
    public void A_mark_that_is_not_written_so_is_said(string line, string says) =>
        Assert.Contains(new Workbook(Marked.Replace("  mark where message has \"TIMEOUT\"\n", "  mark where message has \"TIMEOUT\"\n" + line), Logs()).Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains(says));

    [Fact]
    public void A_row_of_a_table_with_a_key_and_no_file_is_marked_by_its_key()
    {
        string book = "table rates\n  key grade\n  col rate : 円\n  - a, 50000\n  - b, 70000\n  mark at \"b\"\nunit 円\n";
        var wb = new Workbook(book, TestDirs.New());
        Assert.Empty(wb.Diagnostics);
        Assert.Equal([1], wb.MarkedRows(wb.FindTable("rates")!));
        Assert.Equal("\"a\"", wb.MarkName(wb.FindTable("rates")!, 0));
    }

    // ---- a log written as text, the functions of text, and what makes logs easy to read ----

    const string TextLog = "starting app\n2027-01-05 10:00:01 [INFO] started\n2027-01-05 10:00:05 [ERROR] connection lost\n  at Db.Open()\n  at App.Main()\n\n2027-01-05 10:00:09 [WARN] retry\n";

    [Fact]
    public void A_text_log_is_read_by_a_pattern_a_line_it_does_not_find_going_on_the_row_above()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), TextLog);
        string book = "table app from \"app.log\"\n  pattern \"^(?<time>\\S+ \\S+) \\[(?<level>\\w+)\\] (?<message>.*)$\"\n  col 行 = line()\n  mark where level = \"ERROR\"\n";
        var wb = new Workbook(book, dir);
        Assert.Empty(wb.Diagnostics);
        var t = wb.FindTable("app")!;
        Assert.Equal(["time", "level", "message", "行"], t.Columns.Select(c => c.Name));
        // The line before the first row is a row of its own; the lines of the stack trace go on their error; the empty
        // line between two rows is no row. Each row keeps the line it starts on, and the time is a time.
        Assert.Equal(["|||1", "2027-01-05 10:00:01|INFO|started|2", "2027-01-05 10:00:05|ERROR|connection lost\n  at Db.Open()\n  at App.Main()|3", "2027-01-05 10:00:09|WARN|retry|7"],
            Rows(wb, "app").Select(r => r.Replace("starting app", "")));
        Assert.IsType<DateTimeValue>(wb.GetCell(t, 1, t.Find("time")!));
        Assert.Equal("app.log:3", wb.PlaceName(t, 2));
        Assert.Equal([2], wb.MarkedRows(t));
        // A row named at the margin is found by its line too.
        Assert.Equal([3], new Workbook("mark at \"app.log:7\"\n\n" + book.Replace("  mark where level = \"ERROR\"\n", ""), dir).MarkedRows(t: new Workbook("mark at \"app.log:7\"\n\n" + book.Replace("  mark where level = \"ERROR\"\n", ""), dir).FindTable("app")!));
        // Read, never written.
        Assert.False(BookModel.Build(wb).Tables.Single().Typed);
        Assert.Contains("read from a text file", GridEditor.Set(wb, Path.Combine(dir, "b.soro"), book, t, 1, "level", "x").Message);
    }

    [Theory]
    [InlineData("  pattern \"(\\d+\"\n", "the pattern cannot be read")]
    [InlineData("  pattern \"\\d+ .*\"\n", "name the parts of a line")]
    [InlineData("  pattern (?<a>.*)\n", "write the pattern in quotes")]
    public void A_pattern_that_cannot_be_used_is_said(string line, string says)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), TextLog);
        Assert.Contains(new Workbook("table app from \"app.log\"\n" + line, dir).Diagnostics, d => d.Message.Contains(says));
    }

    [Fact]
    public void A_text_log_is_described_with_its_first_lines_and_a_pattern_to_start_from()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), TextLog);
        var said = Inspector.Describe(Path.Combine(dir, "app.log"));
        Assert.Contains("is a text, not rows", said);
        // (Said as the line is written, `format`, when that reads it: else `pattern`.)
        var pattern = said.Split('\n').Single(l => l.TrimStart().StartsWith("format ") || l.TrimStart().StartsWith("pattern ")).Trim();
        // The pattern it gives reads the log.
        var wb = new Workbook($"table app from \"app.log\"\n  {pattern}\n", dir);
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(4, wb.FindTable("app")!.RowCount);
        Assert.Equal(["time", "level", "message"], wb.FindTable("app")!.Columns.Select(c => c.Name));
        // A log of rows (a time column, rows of JSON) is given no key: its rows are events.
        File.WriteAllText(Path.Combine(dir, "e.csv"), "at,what\n2027-01-05 10:00:00,a\n2027-01-05 10:00:01,b\n");
        Assert.DoesNotContain("\n  key ", Inspector.Describe(Path.Combine(dir, "e.csv")));
        File.WriteAllText(Path.Combine(dir, "k.csv"), "code,name\na,x\nb,y\n");
        Assert.Contains("\n  key code", Inspector.Describe(Path.Combine(dir, "k.csv")).Replace("\r\n", "\n"));
    }

    [Fact]
    public void Text_is_taken_apart_and_read_in_a_formula()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "x.csv"), "when,msg,lvl\n05/01/2027 10:00:01,req code=57 failed,error\n05/01/2027 10:00:09,ok,INFO\n");
        string book = "table x from \"x.csv\"\n  col t = datetime(when, \"dd/MM/yyyy HH:mm:ss\")\n  col h = text(t, \"HH:mm\")\n  col code = number(match(msg, \"code=(\\d+)\")) ?? 0\n"
            + "  col l = upper(lvl)\n  col f = left(msg, 3)\n  col r = right(msg, 2)\n  col m = mid(msg, 5, 4)\n  col n = len(msg)\n  col p = replace(msg, \"failed\", \"NG\")\n  col d = date(when, \"dd/MM/yyyy HH:mm:ss\")\n  col s = text(n) + \"文字\"\n";
        var wb = new Workbook(book, dir);
        Assert.Empty(wb.Diagnostics);
        Assert.Equal(["05/01/2027 10:00:01|req code=57 failed|error|2027-01-05 10:00:01|10:00|57|ERROR|req|ed|code|18|req code=57 NG|2027-01-05|18文字",
            "05/01/2027 10:00:09|ok|INFO|2027-01-05 10:00:09|10:00|0|INFO|ok|ok||2|ok|2027-01-05|2文字"], Rows(wb, "x"));
        // What cannot be read is said, with how to say it.
        Assert.Contains("datetime(\"05/01/2027 10:00\", \"dd/MM/yyyy HH:mm\")", wb.Query("datetime(\"05/01/2027 10:00\")"));
        Assert.Contains("text(", wb.Query("left(3, 1)"));
    }

    [Fact]
    public void A_time_is_written_in_a_formula_with_a_blank_as_a_log_writes_it_and_rows_are_listed_with_where_they_are()
    {
        var wb = new Workbook(Marked, Logs());
        Assert.Contains("2 of 4 rows", wb.Query("all where time >= 2027-01-05 10:00:05"));
        Assert.Contains("2 of 4 rows", wb.Query("all where time >= 2027-01-05T10:00:05"));
        var listed = wb.Query("all show time where time >= 2027-01-05 10:00:05", places: true).Replace("\r\n", "\n");
        Assert.Contains("  time                 at\n  2027-01-05 10:00:07  web.log:2\n  2027-01-05 10:00:09  db.csv:3", listed);
        // A list of the marked rows has it without being asked.
        Assert.Contains("db.csv:2", wb.Query("all marked"));
    }

    // ---- lines that took long ----

    const string Slow = "2027-01-05 10:00:01.120 [INFO] [t1] req=a start GET /api/users\n2027-01-05 10:00:01.450 [INFO] [t1] req=a end 330ms\n"
        + "2027-01-05 10:00:02.000 [INFO] [t2] req=b start GET /api/orders\n2027-01-05 10:00:05.200 [INFO] [t1] req=c start POST /api/pay\n"
        + "2027-01-05 10:00:04.900 [WARN] [t2] req=b end 2900ms\n2027-01-05 10:00:09.300 [INFO] [t1] req=c end 4100ms\n2027-01-05 10:00:09.350 [ERROR] [t1] req=d start GET /api/users\n";

    const string SlowBook = """
        table app from "app.log"
          pattern "^(?<time>\S+ \S+) \[(?<level>\w+)\] \[(?<thread>\w+)\] (?<message>.*)$"
          col 要求 = match(message, "req=(\w+)")
          col took = timespan(match(message, "(\d+ms)$"))
          col 次まで = (next(time by thread) ?? time) - time
          mark where took >= 1s

        table 遅い from app
          where took >= 1000ms
          sort took desc

        value p95 = percentile(app.took where took >= 0s, 95%)
        value p50 = percentile(app.took where took >= 0s, 50%)
        value 最長のsilences = max(app.次まで)

        """;

    static Workbook SlowLog(string book = SlowBook)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Slow);
        return new Workbook(book, dir);
    }

    [Fact]
    public void Lines_that_took_long_are_found_marked_and_measured()
    {
        var wb = SlowLog();
        Assert.Empty(wb.Diagnostics);
        // A row with no length of time is not chosen by `where` and `mark`, and is no error there.
        Assert.Equal(["req=c end 4100ms|0:00:04.100", "req=b end 2900ms|0:00:02.900"], Rows(wb, "遅い").Select(r => string.Join("|", r.Split('|')[3], r.Split('|')[5])));
        Assert.Equal([4, 5], wb.MarkedRows(wb.FindTable("app")!));
        // The 95th percentile, as Excel's PERCENTILE.INC (between two of them, the part of the way); the clause where it is written.
        Assert.Equal("0:00:03.980", wb.Format(wb.Values.Single(v => v.Name == "p95").Value));
        Assert.Equal("0:00:02.900", wb.Format(wb.Values.Single(v => v.Name == "p50").Value));
        // `$` is the end of a line: of a row with a stack trace under it, the end of its first line.
        var trace = SlowLog(SlowBook);
        Assert.Equal("4,100", trace.Query("number(match(\"req=c end 4100ms\r\n   at Pay.Run()\", \"(\\d+)ms$\"))").Split("=> ")[^1].Trim());
        Assert.Equal("\"at Pay.Run()\"", trace.Query("match(\"req=c end 4100ms\n   at Pay.Run()\", \"^\\s+(.*)$\")").Split("=> ")[^1].Trim());
        // The time until the next line of the same thread: the line before the longest silence.
        Assert.Equal("0:00:04.100", wb.Format(wb.Values.Single(v => v.Name == "最長のsilences").Value));
        Assert.Equal(["0:00:00.330", "0:00:03.750", "0:00:02.900", "0:00:04.100", "0:00:00", "0:00:00.050", "0:00:00"], Rows(wb, "app").Select(r => r.Split('|')[6]));
    }

    [Fact]
    public void A_check_stays_strict_with_an_empty_cell_and_lengths_of_time_are_written_in_milliseconds()
    {
        // A check says what must hold of every row: an empty cell there is said, as it was.
        var strict = SlowLog(SlowBook.Replace("  mark where took >= 1s\n", "  mark where took >= 1s\n  check took >= 0s\n"));
        Assert.Contains(strict.Diagnostics, d => d.Code == "SR301" && d.Message.Contains("check"));
        var wb = SlowLog();
        Assert.Contains("=> 0:00:01.500", wb.Query("1500ms"));
        Assert.Contains("=> 0:00:04.100", wb.Query("4100 * 1ms"));
        Assert.Contains("=> 0:00:02.500", wb.Query("timespan(\"2.5s\")"));
        Assert.Contains("not a length of time", wb.Query("timespan(\"soon\")"));
        // What picks one value picks among the cells that hold one; what adds all of them up says an empty cell.
        var some = new Workbook("table t\n  col a\n  col b : number\n  - x, 1\n  - , \n  - y, 5\n\nvalue m = max(t.b)\nvalue n = min(t.b)\nvalue md = median(t.b)\nvalue p = percentile(t.b, 50%)\nvalue s = sum(t.b)\nvalue av = avg(t.b)\nvalue none = max(t.b where b > 9)\n", TestDirs.New());
        Assert.Equal(["5", "1", "3", "3", "", ""], new[] { "m", "n", "md", "p", "none", "s" }.Select(v => some.Values.Single(x => x.Name == v).Value is ErrorValue ? "" : some.Format(some.Values.Single(x => x.Name == v).Value)));
        Assert.Contains(some.Diagnostics, d => d.Code == "SR306" && d.Message.Contains("value 's'"));
        Assert.Contains(some.Diagnostics, d => d.Code == "SR306" && d.Message.Contains("value 'av'"));
        // An empty cell is asked with `is empty`; `= ""` is that written a second way, and refused.
        Assert.Contains("a is empty", some.Query("t where a = \"\""));
        Assert.Contains("=> true", some.Query("count(t.b where a is empty) = 0"));
        Assert.Contains("t: 1 of 3 rows", some.Query("t where a is empty"));
        Assert.Contains("t: 2 of 3 rows", some.Query("t where a is not empty"));
        Assert.Contains("t: 0 of 3 rows", some.Query("t where b = 0"));
        // A column of a CSV file written in milliseconds is read as lengths of time.
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "op,took,at\na,1200ms,10:30\nb,80ms,11:00\n");
        var csv = new Workbook("table t from \"t.csv\"\n  total took\n", dir);
        Assert.Equal("0:00:01.280", csv.Format(csv.FindTable("t")!.Totals["took"]));
        // (A time of day written 10:30 is not taken for a length of time.)
        Assert.Equal(TypeKind.Text, csv.FindTable("t")!.Find("at")!.Type.Kind);
    }

    // ---- what another AI found, reading a large log (2026-12-07) ----

    [Fact]
    public void A_pivot_by_two_columns_lists_the_combinations_the_data_has()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "r.csv"), "kind,status\nREQ,200\nRES,200\nRES,401\nREQ,200\n");
        var wb = new Workbook("table r from \"r.csv\"\n\npivot pv from r\n  rows kind, status\n  col n = count()\n\nvalue all = count(pv.n)\n", dir);
        var report = TextReport.Render(wb, 10);
        Assert.Contains("pivot pv: 3 rows from r, key kind, status\n", report.Replace("\r\n", "\n"));
        Assert.DoesNotContain("REQ   401", report);
        Assert.Contains("pv: 3 of 3 rows", wb.Query("pv"));
        Assert.Contains("pv: 1 of 3 rows", wb.Query("pv where n > 1"));
        // (A formula over it is of the combinations that have rows, as it is listed: three, not the four there could be.
        // DESIGN.md §11.171.)
        Assert.Equal("3", wb.Format(wb.Values.Single(v => v.Name == "all").Value));
        // One column: a row for each of its values, as before.
        var one = new Workbook("table r from \"r.csv\"\n\npivot pv from r\n  rows kind\n  col n = count()\n", dir);
        Assert.Contains("pivot pv: 2 rows from r", TextReport.Render(one, 10));
    }

    [Fact]
    public void The_words_of_lengths_of_time_are_no_units_and_a_book_not_written_says_to_send_it_whole()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "t.csv"), "op,ms\na,1200\n");
        var wb = new Workbook("table t from \"t.csv\"\n  col ms : ms\n", dir);
        // (A column typed `: ms` is a number of them, and the length of time it is beside one: DESIGN.md §11.187. It was refused.)
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.DoesNotContain(new Workbook("table t from \"t.csv\"\n  col ms : ms\n  col slow = ms >= 1000ms\ncheck count(t where slow) = 1\n", dir).Diagnostics, d => d.Severity == Severity.Error);
        var plain = new Workbook("table t from \"t.csv\"\n  col slow = ms >= 1000ms\n", dir);
        Assert.Contains(plain.Diagnostics, d => d.Code == "SR303" && d.Message.Contains("`ms * 1ms`"));
        // A book that cannot be read is not written: there is no file, and edits are not what to send next.
        var path = Path.Combine(dir, "new.soro");
        var (ok, said) = BookWriter.Propose(path, "table x from\n", null, 5);
        Assert.False(ok);
        Assert.Contains("there is no file yet, so give the whole `text` again", said);
        Assert.Contains("propose its whole `text`, with the fixes", BookWriter.Propose(path, null, [new TextEdit("a", "b", false)], 5).Message);
        // What it took is said.
        var (written, answer) = BookWriter.Propose(path, "table t from \"t.csv\"\n", null, 5);
        Assert.True(written);
        Assert.Matches(@"\(calculated in \d+\.\d\d s; 1 rows read from files\)", answer);
    }

    const string Orders = "id,rep,product,qty\n1,a,desk,3\n2,a,pen,100\n3,b,desk,5\n4,b,desk,1\n5,c,pen,50\n6,c,lamp,7\n";

    [Fact]
    public void A_pivot_lists_its_rows_as_sort_and_top_say_and_a_table_keeps_its_first_rows()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "o.csv"), Orders);
        var wb = new Workbook("table o from \"o.csv\"\n\npivot byRep from o\n  rows rep, product\n  col n = count()\n  col units = sum(qty)\n  total units\n  sort units desc\n  top 2\n\ntable big from o\n  sort qty desc\n  top 2\n\nvalue all = count(byRep.n)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var report = TextReport.Render(wb, 10);
        Assert.Contains("pivot byRep: 2 rows from o, key rep, product (the first 2 of 5, as `top` says)", report);
        // The two with the most units, and the total of those two (as a filtered preview has it).
        Assert.Matches(@"a\s+pen\s+1\s+100\s*\n\s*c\s+pen\s+1\s+50\s*\n\s*total\s+150", report);
        Assert.Contains("byRep: 2 of 2 rows", wb.Query("byRep"));
        // A formula over the pivot has the rows `top` leaves, the 2 it is listed with (they were the 5 that have rows
        // behind them, of the 9 combinations there could be: DESIGN.md §11.171, §11.519); it is shown flat, not as an
        // outline.
        Assert.Equal("2", wb.Format(wb.Values.Single(v => v.Name == "all").Value));
        Assert.Null(wb.Levels(wb.FindTable("byRep")!));
        Assert.Equal(2, wb.FindTable("big")!.RowCount);
        // (A table that reads a file keeps its first rows too: DESIGN.md §11.47.)
        Assert.Equal(3, new Workbook("table o from \"o.csv\"\n  top 3\n", dir).FindTable("o")!.RowCount);
    }

    // A table that reads a file chooses some of its rows, in an order of its own (DESIGN.md §11.47). Its columns are
    // calculated in the file's order; a table made from it, a formula over it and its total have the rows it chose.
    // Each row is still its line of the file: changed there by its key, and by its place in the file from the preview.
    [Fact]
    public void A_table_that_reads_a_file_takes_where_sort_and_top_and_its_rows_stay_lines_of_the_file()
    {
        var dir = TestDirs.New();
        var csv = Path.Combine(dir, "o.csv");
        File.WriteAllText(csv, Orders);
        const string book = "table o from \"o.csv\"\n  key id\n  col qty : int\n  col run = (prev(run) ?? 0) + qty\n  where qty < 100\n  sort qty desc\n  top 3\n  total qty\n\n" +
            "table p from o\n\nvalue all = sum(o.qty)\n";
        var wb = new Workbook(book, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var o = wb.FindTable("o")!;
        string Ids(TableData t) => string.Join(" ", Enumerable.Range(0, t.RowCount).Select(r => wb.Format(wb.GetCell(t, r, t.Find("id")!))));
        // (qty 3, 100, 5, 1, 50, 7: under 100, the largest first, three of them.)
        Assert.Equal("5 6 3", Ids(o));
        Assert.Equal("5 6 3", Ids(wb.FindTable("p")!));
        Assert.Equal("62", wb.Format(wb.Values.Single(v => v.Name == "all").Value));
        Assert.Equal("62", wb.Format(o.Totals["qty"]));
        // (`run` adds up in the order of the file: 3, 103, 108, 109, 159…)
        Assert.Equal("159", wb.Format(wb.GetCell(o, 0, o.Find("run")!)));
        Assert.Equal(5, wb.RowPlace(o, 0)!.Value.Line);

        // From the preview, by the row's place in the file (id 6 is its sixth row).
        var typed = GridEditor.SetAt(wb, o, csv, 5, null, "qty", "8");
        Assert.True(typed.Ok, typed.Message);
        Assert.Equal(5, typed.Ops!.Single().Row);
        // By its key.
        var path = Path.Combine(dir, "book.soro");
        File.WriteAllText(path, book);
        var (written, message) = RowEditor.Apply(path, "o", [new RowOp("set", "6", "qty", "9")]);
        Assert.True(written, message);
        Assert.Contains("6,c,lamp,9", File.ReadAllText(csv));
    }

    [Fact]
    public void A_question_counts_by_columns_without_changing_the_book()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "o.csv"), Orders);
        var wb = new Workbook("table o from \"o.csv\"\n", dir);
        var answer = wb.Query("o by rep");
        Assert.Contains("o show count() by rep — 3 groups, the largest count first", answer);
        Assert.Matches(@"rep\s+count\s*\n\s*a\s+2", answer);
        var more = wb.Query("o show count(), most = max(qty) where qty > 2 by product top 1");
        Assert.Contains("o show count(), most = max(qty) where qty > 2 by product top 1 — 3 groups, the 1 with the largest count", more);
        Assert.Matches(@"product\s+count\s+most\s*\n\s*desk\s+2\s+5", more);
        Assert.DoesNotContain("more rows", more);
        Assert.Contains("'o' has no column 'x' to group by", wb.Query("o by x"));
        // DESIGN.md §11.113: before `by`, `show` and `where` are either way round (each is read one way alone); a `where`
        // after `by`, of the rows or of the groups, is said. A key named again among what is shown (as SQL names it in its
        // SELECT) is taken, and stands first once.
        Assert.Contains("o show count() where qty > 2 by product — ", wb.Query("o where qty > 2 show count() by product"));
        Assert.Contains("is of the groups, and a `where` is of the rows: of the groups it is `having`", wb.Query("o show count() by product where count() > 1"));
        var again = wb.Query("o show product, count() by product");
        Assert.Matches(@"product\s+count\s*\n", again);
        Assert.DoesNotMatch(@"product\s+product", again);
        Assert.Null(Workbook.Unreadable("o where qty > 2 show count() by product"));
        // The book is as it was.
        Assert.Single(wb.Tables);
    }

    [Fact]
    public void Logs_in_folders_below_are_read_with_double_star_and_lines_leaves_out_what_is_not_wanted()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "Logs", "2026-05-01"));
        Directory.CreateDirectory(Path.Combine(dir, "Logs", "x", "2026-05-02"));
        File.WriteAllText(Path.Combine(dir, "Logs", "2026-05-01", "a.log"), "10:00:01.100 GET /a\n<html>body</html>\n10:00:01.300 RES 200\n");
        File.WriteAllText(Path.Combine(dir, "Logs", "x", "2026-05-02", "b.log"), "11:00:00.000 GET /b\n{\"big\":1}\n  at Trace()\n11:00:02.500 RES 401\n");
        var wb = new Workbook("table raw from \"Logs/**/*.log\"\n  lines \"^\\d{2}:\\d{2}:\\d{2}\"\n  pattern \"^(?<time>\\S+) (?<message>.*)$\"\n  col day = folder()\n  col line = line()\n  col 日時 = datetime(day + \" \" + time, \"yyyy-MM-dd HH:mm:ss.fff\")\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal(["10:00:01.100|GET /a|2026-05-01|1", "10:00:01.300|RES 200|2026-05-01|3", "11:00:00.000|GET /b|2026-05-02|1", "11:00:02.500|RES 401|2026-05-02|4"],
            Rows(wb, "raw").Select(r => string.Join("|", r.Split('|').Take(4))));
        Assert.Contains(new Workbook("table raw from \"Logs/*.log\"\n", dir).Diagnostics, d => d.Code == "SR222");
    }

    [Fact]
    public void The_kinds_of_lines_of_a_log_and_what_looks_like_a_secret_are_said_and_masked()
    {
        var dir = TestDirs.New();
        var log = Path.Combine(dir, "2026-05-01.log");
        File.WriteAllText(log, "10:00:01.100 #1 GET /api/a\n  REQ HEAD Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.abcdefghijklmn\n<html><body>hi</body></html>\n10:00:01.300 RES Status: 200\n10:00:02.000 #2 POST /api/login password=hunter2secret\n10:00:02.400 RES Status: 401\n");
        var said = Inspector.Describe(log);
        Assert.Contains("lines \"^\\d{2}:\\d{2}:\\d{2}\"", said);
        Assert.Matches(@"2\s+9:9:9\.9 RES Status:", said);
        Assert.Contains("seem to hold a password or key written out (the first: line 5)", said);
        Assert.DoesNotContain("hunter2secret", said);
        Assert.DoesNotContain("eyJzdWIi", said);
        Assert.Contains("  day fileDate()\n", said.Replace("\r\n", "\n"));      // (a line to copy, as the guide writes it: DESIGN.md §11.147)
        // The same of a .txt; and a text of columns at fixed places is cut, with the widths to say.
        File.Copy(log, Path.Combine(dir, "server.txt"));
        Assert.Contains("server.txt is a text, not rows", Inspector.Describe(Path.Combine(dir, "server.txt")));
        File.WriteAllText(Path.Combine(dir, "cols.txt"), "id      name        qty\n1       desk        3\n2       pen         100\n");
        var cut = Inspector.Describe(Path.Combine(dir, "cols.txt"));
        Assert.Contains("cols.txt: 2 rows, 3 columns (a text of columns at fixed places", cut);
        Assert.Contains("  widths 8, 12, 3", cut);

        var wb = new Workbook("table raw from \"2026-05-01.log\"\n  pattern \"^(?<time>\\d{2}:\\d{2}:\\d{2}\\.\\d+)\\s+(?<message>.*)$\"\n  mask secrets\n\ntable posts from raw\n  where message has \"POST\"\n  mask time\n", dir);
        var report = TextReport.Render(wb, 10);
        Assert.DoesNotContain("hunter2secret", report);
        Assert.DoesNotContain("eyJzdWIi", report);
        Assert.Contains("password= ‹secret›", report);
        Assert.Contains("‹masked›", wb.Query("posts"));
        // What is calculated reads the data as it is.
        Assert.Contains("=> 1", wb.Query("count(raw.message where message has \"hunter2\")"));
    }

    [Fact]
    public void Next_and_prev_with_where_find_the_row_that_counts_after_or_before_this_one()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "p.csv"), "t,thread,kind,path\n2027-01-01 10:00:00,t1,REQ,/a\n2027-01-01 10:00:00.5,t2,REQ,/b\n2027-01-01 10:00:01,t1,RES,\n2027-01-01 10:00:03,t2,RES,\n2027-01-01 10:00:04,t1,REQ,/c\n");
        var wb = new Workbook("table r from \"p.csv\"\n  col 応答 = next(t where kind = \"RES\" by thread)\n  col took = if(kind = \"REQ\", (next(t where kind = \"RES\" by thread) ?? t) - t, empty)\n  col 前の要求 = prev(path where kind = \"REQ\")\n  col 要求数 = cumsum(1 where kind = \"REQ\")\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // A request, and the first answer after it on its thread: the row asking need not be one `where` keeps.
        Assert.Equal(["0:00:01", "0:00:02.500", "", "", "0:00:00"], Rows(wb, "r").Select(r => r.Split('|')[5]));
        Assert.Equal(["", "/a", "/b", "/b", "/b"], Rows(wb, "r").Select(r => r.Split('|')[6]));
        Assert.Equal(["1", "2", "2", "2", "3"], Rows(wb, "r").Select(r => r.Split('|')[7]));
    }

    // ---- what another AI found reading 609 logs of requests (2026-12-07, the second time) ----

    static string RequestLog(int requests, int from = 1)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = from; i < from + requests; i++)
        {
            sb.Append($"08:{i / 60 % 60:00}:{i % 60:00}.100 #{i:0000} POST https://x/odata/Jobs {{\"startInfo\":{{\"k{i % 50}\":1}}}}\n");
            sb.Append("  REQ HEAD Authorization: Bearer eyJhbGciOiJSUzI1NiJ9.eyJzdWIiOiJ1c2VyIn0.c2lnbmF0dXJlc2lnbmF0\n");
            sb.Append($"08:{i / 60 % 60:00}:{i % 60:00}.300 RES Status: {(i % 7 == 0 ? "400 BadRequest" : "200 OK")}\n");
            sb.Append($"  RES BODY {{\"message\":\"Folder does not exist {i % 50}\",\"f{i % 50}\":1}}\n");
        }
        return sb.ToString();
    }

    [Fact]
    public void A_log_of_requests_with_json_in_its_lines_is_seen_as_a_text_and_read_from_anywhere()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "Logs", "T1"));
        var log = Path.Combine(dir, "Logs", "T1", "2025-11-30_T1.log");
        File.WriteAllText(log, RequestLog(100));
        // Not 50 columns of JSON keys: a text, with its kinds of lines.
        var said = Inspector.Describe(log);
        Assert.Contains("is a text, not rows", said);
        Assert.True(said.Length < 6000);
        // A book elsewhere reads it by a path in quotes; the day is the file's.
        var books = TestDirs.New();
        var wb = new Workbook($"table log from \"{dir.Replace('\\', '/')}/Logs/**/*.log\"\n  pattern \"^(?<time>\\d{{2}}:\\d{{2}}:\\d{{2}}\\.\\d+) (?<message>.*)$\"\n  col 日時 = datetime(fileDate(), time)\n  col 種別 = if(message has \"RES\", \"RES\", \"REQ\")\n  col 行 = line()\n", books);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("2025-11-30 08:00:01.100", wb.Format(wb.GetCell(wb.FindTable("log")!, 0, wb.FindTable("log")!.Find("日時")!)));
        Assert.Equal(["1", "3", "5"], Enumerable.Range(0, 3).Select(r => wb.Format(wb.GetCell(wb.FindTable("log")!, r, wb.FindTable("log")!.Find("行")!))));
        // A question that cannot be read is said, and nothing is counted; `<>` is told how to write.
        var wrong = wb.Query("log show count() where 種別 <> \"RES\" by 種別");
        Assert.StartsWith("cannot read the condition", wrong);
        Assert.Contains("write `!=`", wrong);
        Assert.Contains("log show count() where message has \"400\" by 種別 — 1 groups", wb.Query("log show count() where message has \"400\" by 種別"));
    }

    [Fact]
    public void A_book_of_many_files_is_checked_on_its_first_few_and_written_and_a_long_body_is_cut()
    {
        var dir = TestDirs.New();
        for (int f = 1; f <= 8; f++) File.WriteAllText(Path.Combine(dir, $"2025-11-{f:00}.log"), RequestLog(20));
        var path = Path.Combine(dir, "all.soro");
        var told = new List<string>();
        // (Files of a few bytes are read whole all the same: these are checked on part only as larger ones would be.)
        var (whole, saidWhole) = BookWriter.Propose(Path.Combine(dir, "whole.soro"), "table log from \"*.log\"\n  pattern \"^(?<time>\\d{2}:\\d{2}:\\d{2}\\.\\d+) (?<message>.*)$\"\n", null, 3);
        Assert.True(whole);
        Assert.DoesNotContain("Checked on part", saidWhole);
        Assert.Contains("table log: 320 rows", saidWhole);
        Workbook.Progress.Value = (done, of, what) => { lock (told) told.Add(what); };
        Workbook.SampleAbove.Value = 0;
        try
        {
            var (ok, said) = BookWriter.Propose(path, "table log from \"*.log\"\n  pattern \"^(?<time>\\d{2}:\\d{2}:\\d{2}\\.\\d+) (?<message>.*)$\"\n", null, 3);
            Assert.True(ok);
            Assert.Contains($"Checked on part of the files, and written: log: {BookWriter.TrialFiles} of 8 files", said);
            Assert.True(File.Exists(path));
        }
        finally { Workbook.Progress.Value = null; Workbook.SampleAbove.Value = null; }
        Assert.Contains(told, w => w.Contains($"read {BookWriter.TrialFiles} of {BookWriter.TrialFiles} files"));
        // Read as a book is read: every file.
        Assert.Equal(8 * 40, Workbook.Load(path).FindTable("log")!.RowCount);
        // What goes on a row from the lines under it is cut, and said; the rows after keep their lines.
        var body = string.Join("\n", Enumerable.Range(0, 400).Select(i => $"  \"line{i}\": \"body text body text body text\","));
        File.WriteAllText(Path.Combine(dir, "long.txt"), $"10:00:00.000 RES Status: 200 OK\n{body}\n10:00:01.000 RES Status: 401\n");
        var cut = new Workbook("table t from \"long.txt\"\n  pattern \"^(?<time>\\S+) (?<message>.*)$\"\n  col 行 = line()\n", dir);
        var first = cut.Format(cut.GetCell(cut.FindTable("t")!, 0, cut.FindTable("t")!.Find("message")!));
        // (The lines left out still count, as empty ones: the rows after keep their lines.)
        Assert.True(first.Replace("\n", "").Length < PatternRows.MostCarried + 200);
        Assert.Contains("more lines left out", first);
        Assert.Equal("402", cut.Format(cut.GetCell(cut.FindTable("t")!, 1, cut.FindTable("t")!.Find("行")!)));
    }

    // ---- the third time: 610 files, 146 万 rows (2026-12-07) ----

    [Fact]
    public void A_question_groups_by_formulas_on_the_book_as_calculated_and_a_wrong_one_is_said_before_any_file_is_read()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "2025-11-30_T1.log"), RequestLog(30));
        string book = "table log from \"*.log\"\n  pattern \"^(?<time>\\d{2}:\\d{2}:\\d{2}\\.\\d+) (?<message>.*)$\"\n  mask secrets\n  col 日時 = datetime(fileDate(), time)\n  col 種別 = if(message has \"RES\", \"RES\", \"REQ\")\n";
        var wb = new Workbook(book, dir);
        var answer = wb.Query("log show n = count() by 日 = 日時.date, 種別 top 1");
        Assert.Contains("log show n = count() by 日 = 日時.date, 種別 top 1 — 2 groups, the 1 with the largest n", answer);
        Assert.Matches(@"日\s+種別\s+n\s*\n\s*2025-11-30\s+(REQ|RES)\s+30", answer);
        Assert.Contains("text(日時, \"HH\")", wb.Query("log by text(日時, \"HH\")"));
        // Before the files: how the question is written, and names the book alone says.
        Assert.Contains("write `!=`", Workbook.Unreadable("log show count() where 種別 <> \"RES\" by 種別"));
        Assert.Null(Workbook.Unreadable("log show count() where 種別 != \"RES\" by 日 = 日時.date"));
        Assert.Contains("'log' has no column '接続'", Workbook.UnknownNames(book, "log by 接続"));
        Assert.Null(Workbook.UnknownNames(book, "log show max(日時) where 種別 = \"REQ\" by time"));
        // A table with `mask secrets` says how many of its rows hold one; its files are said by their pattern.
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR227" && d.Message.StartsWith("30 rows of 'log' in 1 files seem to hold a secret"));
        Assert.Contains("table log: 60 rows from *.log (1 files)", TextReport.Render(wb, 1));
    }

    [Fact]
    public void A_book_of_many_folders_is_checked_on_the_largest_file_and_one_of_each_large_folder()
    {
        var dir = TestDirs.New();
        foreach (var (folder, files, requests) in new[] { ("A", 6, 2), ("B", 2, 50), ("C", 2, 10) })
        {
            Directory.CreateDirectory(Path.Combine(dir, folder));
            for (int f = 1; f <= files; f++) File.WriteAllText(Path.Combine(dir, folder, $"2025-11-{f:00}.log"), RequestLog(requests * f));
        }
        Workbook.SampleAbove.Value = 0;
        var (ok, said) = BookWriter.Propose(Path.Combine(dir, "all.soro"), "table log from \"**/*.log\"\n  pattern \"^(?<time>\\S+) (?<message>.*)$\"\n  col f = folder()\n", null, 0);
        Workbook.SampleAbove.Value = null;
        Assert.True(ok);
        Assert.Contains($"log: {BookWriter.TrialFiles} of 10 files", said);
        Assert.Contains("the largest, and one of each of the largest folders", said);
        // The largest (B's second) and one of each folder are among them.
        var trial = System.Text.RegularExpressions.Regex.Match(said, @"rows from \*\*/\*\.log \((\d+) files\)");
        Assert.Equal(BookWriter.TrialFiles.ToString(), trial.Groups[1].Value);
    }

    [Fact]
    public void A_book_asked_again_is_answered_as_calculated_until_its_text_or_a_file_changes()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "Logs"));
        File.WriteAllText(Path.Combine(dir, "Logs", "a.log"), RequestLog(5));
        var path = Path.Combine(dir, "logs.soro");
        File.WriteAllText(path, "table log from \"Logs/*.log\"\n  pattern \"^(?<time>\\S+) (?<message>.*)$\"\n");
        var (first, since) = BookCache.Get(path);
        Assert.Null(since);
        var (again, kept) = BookCache.Get(path);
        Assert.Same(first, again);
        Assert.NotNull(kept);
        Assert.Contains("from the book as calculated", TextReport.Took(again, TimeSpan.Zero, kept));
        // A file the pattern finds now: calculated again.
        File.WriteAllText(Path.Combine(dir, "Logs", "b.log"), RequestLog(3));
        var (added, _) = BookCache.Get(path);
        Assert.NotSame(again, added);
        Assert.Equal(16, added.FindTable("log")!.RowCount);
        // A file written anew, and the text of the book changed: calculated again.
        File.WriteAllText(Path.Combine(dir, "Logs", "b.log"), RequestLog(4));
        File.SetLastWriteTimeUtc(Path.Combine(dir, "Logs", "b.log"), DateTime.UtcNow.AddMinutes(1));
        var (written, _) = BookCache.Get(path);
        Assert.NotSame(added, written);
        Assert.Equal(18, written.FindTable("log")!.RowCount);
        File.AppendAllText(path, "  col n = 1\n");
        Assert.NotSame(written, BookCache.Get(path).Book);
        BookCache.Forget(path);
    }

    [Fact]
    public void What_a_book_read_is_kept_by_its_rows_and_is_asked_of_the_disk_only_when_wanted()
    {
        var dir = TestDirs.New();
        Directory.CreateDirectory(Path.Combine(dir, "Logs"));
        File.WriteAllText(Path.Combine(dir, "Logs", "a.log"), RequestLog(5));
        const string text = "table log from \"Logs/*.log\"\n  pattern \"^(?<time>\\S+) (?<message>.*)$\"\ntable more from \"More/*.log\"\n  pattern \"^(?<time>\\S+) (?<message>.*)$\"\n";
        var first = new Workbook(text, dir);
        // (A page of the book written again: its tables taken as they were, with what they read.)
        var next = new Workbook(text + "page p\n  x\n", dir, first.Sources, previous: first);
        Assert.Same(first.WhatWasRead.Tables.First(), next.WhatWasRead.Tables.First());
        var inputs = BookInputs.Of(next);
        Assert.True(inputs.Unchanged());
        // A file the pattern that found nothing finds now.
        Directory.CreateDirectory(Path.Combine(dir, "More"));
        File.WriteAllText(Path.Combine(dir, "More", "m.log"), RequestLog(1));
        Assert.False(inputs.Unchanged());
        File.Delete(Path.Combine(dir, "More", "m.log"));
        Assert.True(inputs.Unchanged());
        // A file written to, and one added.
        File.AppendAllText(Path.Combine(dir, "Logs", "a.log"), RequestLog(1));
        Assert.False(inputs.Unchanged());
        var after = BookInputs.Of(new Workbook(text, dir));
        Assert.True(after.Unchanged());
        File.WriteAllText(Path.Combine(dir, "Logs", "b.log"), RequestLog(1));
        Assert.False(after.Unchanged());
    }
}
