using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 18th session that used Soro on a log found (DESIGN.md §11.126): two places where a value that was not meant
/// came out without a word (a name written twice in a `format`; `max` of a text for "the one value of the group"), and
/// what made a question longer than what it asked.
/// </summary>
public class EighteenthTimeTests
{
    // A service that runs twice, two hours apart, and changes its version in the second run; another writer between.
    const string Robot =
        "2026-12-01 10:00:00 => [INFO] [Svc] [25.9.0] start\n"
        + "2026-12-01 10:00:10 => [INFO] [Svc] [25.9.0] beat Duration:00:00:01\n"
        + "2026-12-01 10:00:20 => [INFO] [Js] [1.0] Connect timed out\n"
        + "2026-12-01 10:00:30 => [ERROR] [Svc] [25.9.0] beat Duration:00:00:03\n"
        + "2026-12-01 12:00:00 => [INFO] [Svc] [25.9.0] start\n"
        + "2026-12-01 12:00:10 => [INFO] [Svc] [25.10.0] beat Duration:00:00:02\n"
        + "2026-12-01 12:00:20 => [INFO] [Js] [1.0] Connect timed out\n"
        + "2026-12-01 12:00:30 => [INFO] [Svc] [25.10.0] stop\n";

    const string Book = "table robot from Robot.log\n  format \"{時刻:datetime} => [{重さ:level}] [{発信}] [{版}] {内容}\"\n";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Robot.log"), Robot, new UTF8Encoding(false));
        return dir;
    }

    static Workbook Calc(string more = "", string? dir = null) => new(Book + more, dir ?? Dir());
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();

    // ---- a name of a format is one column ----

    [Fact]
    public void A_name_written_twice_in_a_format_is_said_and_what_is_not_kept_is_an_underscore()
    {
        var dir = Dir();
        // (It was read, and x was `Svc25.9.0`: the two put together, as a time and its zone are.)
        var twice = new Workbook("table r from Robot.log\n  format \"{時刻:datetime} => [{重さ:level}] [{x}] [{x}] {内容}\"\n", dir);
        Assert.Contains(twice.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains("'x' is written 2 times in the format") && d.Message.Contains("{_}"));
        // What is read and not kept: as often as it is written, and no column.
        var wb = new Workbook("table r from Robot.log\n  format \"{時刻:datetime} => [{重さ:level}] [{_}] [{_}] {内容}\"\n", dir);
        NoErrors(wb);
        Assert.Equal(["時刻", "重さ", "内容"], wb.FindTable("r")!.Columns.Select(c => c.Name));
        Assert.Equal("beat Duration:00:00:01", Cell(wb, "r", 1, "内容"));
        Assert.Equal(@"^\[(?:[^\]]*)]\s+(?<a>\S+)\s+(?:[+-]?\d+)\s*(?<b>.*)$", PatternRows.FromFormat("[{_}] {a} {_:int} {b}"));
        // A tag some lines write, not kept either.
        var some = new Workbook("table r from Robot.log\n  format \"{時刻:datetime} => [{重さ:level}] [{発信}] [{_}]? {内容}\"\n", dir);
        NoErrors(some);
        Assert.Equal("start", Cell(some, "r", 0, "内容"));
        // Nothing kept is no table.
        Assert.Contains(new Workbook("table r from Robot.log\n  format \"{_} {_}\"\n", dir).Diagnostics, d => d.Message.Contains("name the columns of a line in braces"));
        // (A time's zone is read with it, a blank after it or none: no column of its own, and no name written twice.)
        Assert.Matches(PatternRows.FromFormat("{時刻:datetime} {内容}"), "2026-12-02 15:08:30.860 +09:00 started");
        Assert.Equal("2026-12-02 15:08:30.860 +09:00", System.Text.RegularExpressions.Regex.Match("2026-12-02 15:08:30.860 +09:00 started", PatternRows.FromFormat("{時刻:datetime} {内容}")).Groups["時刻"].Value);
        Assert.Equal("2026-12-02 15:08:30", System.Text.RegularExpressions.Regex.Match("2026-12-02 15:08:30 Zone opened", PatternRows.FromFormat("{時刻:datetime} {内容}")).Groups["時刻"].Value);
        Assert.Contains(new Workbook("table r from Robot.log\n  format \"{時刻:datetime} {時刻:zone} {内容}\"\n", dir).Diagnostics, d => d.Message.Contains("a time is read with the zone written after it"));
        Assert.Contains(new Workbook("table r from Robot.log\n  format \"{時刻:datetime} {時差:zone} {内容}\"\n", dir).Diagnostics, d => d.Message.Contains("a time is read with the zone written after it"));
    }

    // ---- one of the values of a group ----

    const string Runs = """
        pivot 稼働 from robot
          where 発信 = "Svc"
          rows 区間 = runs(時刻 gap 5min)
          col 最大 = max(版)
          col 最初 = first(版)
          col 最後 = last(版)
          col 誤り = first(版 where 重さ = "Error")
          col 一つ = only(版)
        pivot 発信別 from robot
          rows 発信
          col 版数 = only(版 where 重さ = "Error")
          col 終わり = last(内容 sort 版)

        """;

    [Fact]
    public void The_first_the_last_and_the_only_value_of_a_group()
    {
        var wb = Calc(Runs);
        // (`max` of a text compares letters: of 25.9.0 and 25.10.0 it is 25.9.0. It was written for "the version of the run".)
        Assert.Equal(["25.9.0", "25.9.0"], [Cell(wb, "稼働", 0, "最大"), Cell(wb, "稼働", 1, "最大")]);
        Assert.Equal(["25.9.0", "25.9.0"], [Cell(wb, "稼働", 0, "最初"), Cell(wb, "稼働", 1, "最初")]);
        Assert.Equal(["25.9.0", "25.10.0"], [Cell(wb, "稼働", 0, "最後"), Cell(wb, "稼働", 1, "最後")]);
        // The rows a `where` keeps, as of any aggregate; none of them: empty.
        Assert.Equal(["25.9.0", ""], [Cell(wb, "稼働", 0, "誤り"), Cell(wb, "稼働", 1, "誤り")]);
        // One value: that. More: a mistake that names the rows, not one of them picked.
        Assert.Equal("25.9.0", Cell(wb, "稼働", 0, "一つ"));
        Assert.Equal("#SR307", Cell(wb, "稼働", 1, "一つ"));
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR307");
        Assert.Contains("only(版) is of rows that hold one value, and these 3 of 'robot' hold 2: \"25.9.0\" (at Robot.log:5), \"25.10.0\" (at Robot.log:6)", said.Message);
        Assert.Contains("first(版) or last(版)", said.Message);
        // (Of the rows `where` keeps: one row of Svc is an error, none of Js.)
        Assert.Equal(["25.9.0", ""], [Cell(wb, "発信別", 0, "版数"), Cell(wb, "発信別", 1, "版数")]);
        // `sort`: in that column's order, as text here (25.10.0 before 25.9.0), rows of the same in theirs: the last of
        // those of 25.9.0, the start of the second run.
        Assert.Equal("start", Cell(wb, "発信別", 0, "終わり"));
    }

    [Fact]
    public void They_are_aggregates_wherever_one_is_and_first_of_a_table_is_a_row_still()
    {
        var wb = Calc("  col 初版 = first(版 by 発信)\n  col 版は = only(版 by 発信)\nvalue 最後の版 = last(robot.版)\nvalue 行 = first(robot where 発信 = \"Js\").版\nvalue 一つ = only(robot.発信 where 版 = \"1.0\")\n");
        Assert.Equal(["25.9.0", "1.0"], [Cell(wb, "robot", 7, "初版"), Cell(wb, "robot", 2, "初版")]);
        Assert.Equal(["#SR307", "1.0"], [Cell(wb, "robot", 0, "版は"), Cell(wb, "robot", 2, "版は")]);
        Assert.Contains("=> \"25.10.0\"", Asked(wb, "最後の版"));
        Assert.Contains("=> \"1.0\"", Asked(wb, "行"));
        Assert.Contains("=> \"Js\"", Asked(wb, "一つ"));
        // An empty cell is none of the values, as for the largest.
        var some = new Workbook("table t\n  key k\n  col v : text\n  col n : int\n  - a, , 1\n  - b, x, 2\n  - c, , 3\nvalue f = first(t.v)\nvalue o = only(t.v)\nvalue l = last(t.n)\nvalue none = only(t.v where k = \"a\")\n", TestDirs.New());
        NoErrors(some);
        Assert.Contains("=> \"x\"", Asked(some, "f"));
        Assert.Contains("=> \"x\"", Asked(some, "o"));
        Assert.Contains("=> 3", Asked(some, "l"));
        Assert.Contains("=> empty", Asked(some, "none"));
        // What they are not written with.
        Assert.Contains("'sort' belongs to cumsum, prev, next, rank, first and last", Asked(some, "only(t.v sort n)"));
        Assert.Contains("first(TABLE where CONDITION) is the first row of a table", Asked(some, "first()"));
        Assert.Contains("first(COLUMN) is the first value of the rows", Asked(some, "first()"));
        // A question: of the rows of each group, and of those `where` keeps.
        var groups = Asked(wb, "robot show 最初 = first(版), 最後 = last(版) by 発信 sort 発信");
        Assert.Matches(@"Js\s+1\.0\s+1\.0\n", groups);
        Assert.Matches(@"Svc\s+25\.9\.0\s+25\.10\.0\n", groups);
        Assert.Matches(@"最後\n\s+25\.9\.0", Asked(wb, "robot show 最後 = last(版) where 時刻 < 2026-12-01 11:00:00 and 発信 = \"Svc\""));
        // Written out to Excel: its value, said, as no formula of Excel's gives it.
        var excel = new ExcelFormula(wb, x => x.Name, v => v);
        Assert.Throws<NotSupportedException>(() => excel.ForColumn(wb.FindTable("robot")!, wb.FindTable("robot")!.Find("初版")!));
    }

    [Fact]
    public void The_first_value_of_a_pivot_is_of_its_rows_as_it_lists_them()
    {
        // A pivot whose `sort` lists its rows otherwise than they came (Js 2, Svc 6: Svc first), and one that keeps one.
        var wb = Calc("""
            pivot 数 from robot
              rows 発信
              col 件数 = count()
              sort 件数
            pivot 上 from robot
              rows 発信
              col 件数 = count()
              sort 件数 desc
              top 1
            pivot 元 from robot
              rows 発信
              col 件数 = count()

            """);
        NoErrors(wb);
        // (first(数.発信) was of the groups as they came, first(数).発信 of them as listed: two values for one thing.)
        foreach (var (p, first, last) in new[] { ("数", "Js", "Svc"), ("上", "Svc", "Svc"), ("元", "Svc", "Js") })
        {
            Assert.Contains($"=> \"{first}\"", Asked(wb, $"first({p}.発信)"));
            Assert.Contains($"=> \"{first}\"", Asked(wb, $"first({p}).発信"));
            Assert.Contains($"=> \"{last}\"", Asked(wb, $"last({p}.発信)"));
            Assert.Contains($"=> \"{last}\"", Asked(wb, $"last({p}).発信"));
        }
        // With a condition, and by a column of its own: among the rows listed.
        Assert.Contains("=> \"Svc\"", Asked(wb, "first(数.発信 where 件数 > 2)"));
        Assert.Contains("=> empty", Asked(wb, "first(上.発信 where 件数 < 6)"));
        Assert.Contains("=> \"Svc\"", Asked(wb, "last(数.発信 sort 件数)"));
        // What adds up has every row of it, as before: `top` is how it is listed.
        Assert.Contains("=> 2", Asked(wb, "count(上)"));
        Assert.Contains("SR307", Asked(wb, "only(上.発信)"));
    }

    // ---- what a question says ----

    [Fact]
    public void A_question_says_why_a_cell_of_its_own_failed()
    {
        var wb = Calc();
        // (The cell said `#SR307` and nothing more: the book, which says why of its own columns, has not the question's.)
        var groups = Asked(wb, "robot show v = only(版), n = count() by 発信");
        Assert.Matches(@"Svc\s+#SR307\s+6\n", groups);
        Assert.Contains("  #SR307, v of Svc: only(版) is of rows that hold one value, and these 6 of 'robot' hold 2", groups);
        Assert.True(groups.IndexOf("#SR307, v of Svc", StringComparison.Ordinal) < groups.IndexOf("In the book, as a pivot", StringComparison.Ordinal));
        // Of rows listed: once for the rows of the same mistake, with the first.
        var rows = Asked(wb, "robot show 時刻, v = if(発信 = \"Js\", 版, only(版 by 発信)) where 重さ = \"Info\" sort 発信");
        Assert.Contains("#SR307, v of row 'Robot.log:1' and of 4 more: only(版) is of rows", rows);
        // Nothing wrong, nothing said.
        Assert.DoesNotContain("#SR", Asked(wb, "robot show v = first(版), n = count() by 発信"));
    }

    [Fact]
    public void Groups_without_a_sort_are_listed_by_how_many_rows_they_have_when_that_is_shown()
    {
        var wb = Calc();
        // (By the first thing shown, the newest first: with `top`, a group of many rows was among those left out.)
        var counted = Asked(wb, "robot show 最初 = min(時刻), 件数 = count() by 発信 top 1");
        Assert.Contains("the 1 with the largest 件数", counted);
        Assert.Matches(@"Svc\s+2026-12-01 10:00:00\s+6\n", counted);
        Assert.DoesNotMatch(@"Js\s+2026", counted);
        Assert.Contains("    sort 件数 desc", counted);
        // No count shown: by the first thing asked, as it was.
        var first = Asked(wb, "robot show 最初 = min(時刻), 最後 = max(時刻) by 発信");
        Assert.Contains("the largest 最初 first", first);
        Assert.True(first.IndexOf("Js ", StringComparison.Ordinal) < first.IndexOf("Svc ", StringComparison.Ordinal));
        // A `sort` says it, whatever is shown.
        Assert.Matches(@"Js\s+2026-12-01 10:00:20\s+2\n\s+Svc", Asked(wb, "robot show 最初 = min(時刻), 件数 = count() by 発信 sort 件数"));
    }

    // ---- a question with columns of its own ----

    [Fact]
    public void A_question_names_columns_of_its_own_and_they_are_what_the_book_would_have()
    {
        var dir = Dir();
        var wb = Calc(dir: dir);
        string text = wb.Text;
        // (The formula was written three times, once in each thing asked.)
        var together = Asked(wb, "robot col 所要 = timespan(match(内容, \"Duration:([\\d:.]+)\")) show 最大 = max(所要), 中央 = median(所要), n = count() where 発信 = \"Svc\"");
        Assert.Matches(@"0:00:03\s+0:00:02\s+6\n", together);
        Assert.EndsWith("In the book, under `table robot`:\n  col 所要 = timespan(match(内容, \"Duration:([\\d:.]+)\"))", together);
        // The same as the line in the book gives: the lines to keep are those.
        var book = Calc("  col 所要 = timespan(match(内容, \"Duration:([\\d:.]+)\"))\n", dir);
        Assert.StartsWith(Asked(book, "robot show 最大 = max(所要), 中央 = median(所要), n = count() where 発信 = \"Svc\""), together);
        // Several, one reading another; read by `where` and `by`; before the pivot the answer gives.
        var grouped = Asked(wb, "robot col 所要 = timespan(match(内容, \"Duration:([\\d:.]+)\")), 遅い = (所要 ?? 0s) > 1s show count() where 遅い by 版 sort 版");
        Assert.Matches(@"25\.10\.0\s+1\n\s+25\.9\.0\s+1\n", grouped);
        Assert.True(grouped.IndexOf("In the book, under `table robot`", StringComparison.Ordinal) < grouped.IndexOf("In the book, as a pivot", StringComparison.Ordinal));
        Assert.Contains("  col 遅い = (所要 ?? 0s) > 1s\nIn the book, as a pivot:", grouped);
        // Said as it was asked, its columns too; a cell of a column that fails, before the lines to keep.
        Assert.StartsWith("robot col 所要 = timespan(match(内容, \"Duration:([\\d:.]+)\")), 遅い = (所要 ?? 0s) > 1s show count() where 遅い by 版 sort 版 — 2 groups", grouped);
        var wrong = Asked(wb, "robot col 倍 = number(版) * 2 show n = count(), s = sum(倍) by 発信");
        Assert.Contains("\n  #SR303, s of Svc: '25.9.0' is not a number\n  SR303, col 倍 = number(版) * 2: '25.9.0' is not a number [6 rows, first 'Robot.log:1']\nIn the book, under `table robot`:\n  col 倍 = number(版) * 2\nIn the book, as a pivot:", wrong);
        // A column of the table, not of the rows asked: a window in it is over the table whole, as the book's is.
        var window = Asked(wb, "robot col 回 = runs(時刻 gap 5min) show 時刻, 回 where 発信 = \"Js\"");
        Assert.Matches(@"10:00:20\s+1\s", window);
        Assert.Matches(@"12:00:20\s+2\s", window);
        // The book is as it was, and so is what it answers without them.
        Assert.Equal(text, wb.Text);
        Assert.Contains("'robot' has no column '所要'", Asked(wb, "robot show 所要"));
        // What cannot be a column is said as the book would say it of the line.
        Assert.Contains("cannot add `col 所要 = len(内容x)` to 'robot': SR201: unknown name '内容x'", Asked(wb, "robot col 所要 = len(内容x) show 所要"));
        Assert.Contains("cannot add `col 版 = 1` to 'robot': SR204", Asked(wb, "robot col 版 = 1 show 版"));
        Assert.Contains("unknown table 'robo'", Asked(wb, "robo col n = 1 show n"));
        Assert.Contains("the columns of a question, after its table and before the rest", Asked(wb, "robot col len(内容) show 内容"));
        // A cell of it that fails: the answer, and under it what the book would say of the line.
        var failed = Asked(wb, "robot col 倍 = number(版) * 2 show 発信, 倍 where 発信 = \"Js\"");
        Assert.Matches(@"Js\s+2\s", failed);
        Assert.Contains("\n  SR303, col 倍 = number(版) * 2: '25.9.0' is not a number", failed);
        // Checked before the book is read, as any question is.
        Assert.Null(Workbook.Unreadable("robot col 所要 = len(内容), n = 所要 * 2 show max(n) where 発信 = \"Svc\" by 版"));
        Assert.Contains("cannot read `col 所要 = len(内容 show max(所要)`: ", Workbook.Unreadable("robot col 所要 = len(内容 show max(所要)"));
        Assert.Contains("cannot read the condition", Workbook.Unreadable("robot col n = 1 show n where (版"));
        Assert.Null(Workbook.UnknownNames(Book, "robot col n = len(内容) show max(n) where n > 3"));
    }

    // ---- what is said, and where ----

    [Fact]
    public void A_column_a_table_made_of_this_one_has_is_said_with_the_table()
    {
        var more = "table 全体 from robot\n  col 例外 = exception(内容)\npivot 数 from robot\n  rows 発信\n  col 件数 = count()\n";
        var wb = Calc(more);
        // (Refused with the columns of the table asked, and 例外 was a column of the table made of it.)
        Assert.Contains("'robot' has no column '例外' to group by", Asked(wb, "robot show count() by 例外"));
        Assert.Contains("; '例外' is a column of '全体', made of 'robot': ask of it", Asked(wb, "robot show count() by 例外"));
        Assert.Contains("; '件数' is a column of '数', made of 'robot': ask of it", Asked(wb, "robot show 発信, 件数"));
        Assert.Contains("; '例外' is a column of '全体', made of 'robot': ask of it", Asked(wb, "robot sort 例外"));
        Assert.DoesNotContain("made of", Asked(wb, "robot show count() by 無い"));
        // Found from the book alone, before its files are read: the same.
        Assert.Equal("'robot' has no column '例外' (columns: 時刻, 重さ, 発信, 版, 内容); '例外' is a column of '全体', made of 'robot': ask of it", Workbook.UnknownNames(Book + more, "robot show count() where 例外 != empty by 発信"));
    }

    [Fact]
    public void The_first_line_of_a_row_is_all_there_though_the_lines_under_it_are_cut()
    {
        var dir = TestDirs.New();
        // Two rows with more under them than a row keeps: of the first, the lines under a first line; the second's first
        // line is itself the long one (its line with the time says nothing after the tags).
        File.WriteAllText(Path.Combine(dir, "Robot.log"),
            "2026-12-01 10:00:00 => [INFO] [Svc] [1.0] head of the first\n" + new string('a', 400) + "\n" + new string('b', 400) + " needle\n"
            + "2026-12-01 10:00:10 => [INFO] [Svc] [1.0]\n" + new string('c', 700) + " needle\n"
            + "2026-12-01 10:00:20 => [INFO] [Svc] [1.0] short\n", new UTF8Encoding(false));
        var wb = Calc(dir: dir);
        // Looked through whole: both rows are said, as before.
        Assert.Equal("count(robot where 内容 has \"needle\")\n  => 2", Asked(wb, "count(robot where 内容 has \"needle\")"));      // (read whole from the file: DESIGN.md §11.134)
        // (Said of both before every answer, of a search that the first row's cut does not touch.)
        var first = Asked(wb, "count(robot where firstLine(内容) has \"needle\")");
        Assert.Contains("=> 1", first);
        Assert.DoesNotContain("Not looked through", first);
        // No first line cut: nothing to say.
        File.WriteAllText(Path.Combine(dir, "Robot.log"), "2026-12-01 10:00:00 => [INFO] [Svc] [1.0] head of the first\n" + new string('a', 400) + "\n" + new string('b', 400) + " needle\n");
        var only = Calc(dir: dir);
        Assert.DoesNotContain("Not looked through", Asked(only, "count(robot where firstLine(内容) has \"head\")"));
        Assert.DoesNotContain("Not looked through", Asked(only, "robot show count() where firstLine(内容) ends \"first\" by 発信"));
        Assert.Contains("=> 1", Asked(only, "count(robot where firstLine(内容) has \"head\" and 内容 has \"needle\")"));
    }

    [Fact]
    public void A_mark_or_a_value_changed_gives_the_tables_that_say_it()
    {
        var dir = Dir();
        string path = Path.Combine(dir, "book.soro");
        string book = Book + "table 後 from robot\n  where 時刻 > 境.時刻\npivot 数 from robot\n  rows 発信\n  col 件数 = count()\nmark 境 = first(robot where 内容 = \"start\")\nvalue 率 = 10%\n";
        Assert.True(BookWriter.Propose(path, book, null).Written);
        // (A mark added that pointed at one row gave every table of the book with its rows.)
        var at = BookWriter.Propose(path, null, [new TextEdit("", "mark at Robot.log:3")]);
        Assert.True(at.Written, at.Message);
        Assert.Contains("No table changed", at.Message);
        var named = BookWriter.Propose(path, null, [new TextEdit("", "mark 終 = last(robot where 内容 = \"stop\")")]);
        Assert.True(named.Written, named.Message);
        Assert.Contains("No table changed", named.Message);
        // A name the tables say: those tables, and those made from them; the others by their columns.
        var moved = BookWriter.Propose(path, null, [new TextEdit("first(robot where 内容 = \"start\")", "last(robot where 内容 = \"start\")")]);
        Assert.True(moved.Written, moved.Message);
        Assert.Contains("are given with their rows (後)", moved.Message);
        // A value no table says changes none; one made of the mark, said by a table, changes that table.
        Assert.Contains("No table changed", BookWriter.Propose(path, null, [new TextEdit("value 率 = 10%", "value 率 = 8%")]).Message);
        Assert.True(BookWriter.Propose(path, null, [new TextEdit("where 時刻 > 境.時刻", "where 時刻 > 時"), new TextEdit("value 率 = 8%", "value 率 = 8%\nvalue 時 = 境.時刻")]).Written);
        var through = BookWriter.Propose(path, null, [new TextEdit("last(robot where 内容 = \"start\")", "first(robot where 内容 = \"start\")")]);
        Assert.True(through.Written, through.Message);
        Assert.Contains("are given with their rows (後)", through.Message);
        // A line every table may read is as it was: all of them.
        Assert.Contains("(robot, 後, 数)", BookWriter.Propose(path, null, [new TextEdit("", "zone +09:00")]).Message);
    }

    [Fact]
    public void A_pattern_of_files_is_looked_at_together()
    {
        var dir = Dir();
        File.WriteAllText(Path.Combine(dir, "Robot1.log"), Robot.Replace("12:00", "13:00"), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "a.csv"), "k,v\nx,1\ny,2\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "b.csv"), "k,v\nz,3\n", new UTF8Encoding(false));
        // (Asked one by one, eleven times; a pattern was answered "No file".)
        var alike = Inspector.Describe(Path.Combine(dir, "Robot*.log")).Replace("\r\n", "\n");
        Assert.StartsWith("Robot*.log: 2 files in ", alike);
        Assert.Contains("(Robot.log, Robot1.log)", alike);
        Assert.Contains("They are read alike: one table reads them all, `table <name> from \"Robot*.log\"`", alike);
        Assert.Contains("\ntable <name> from \"Robot*.log\"\n  format \"{時刻:datetime} => [{重さ:level}] [{発信}] [{版}] {内容}\"", alike);
        Assert.Contains("They are read alike", Inspector.Describe(Path.Combine(dir, "?.csv")));
        // Files read otherwise: each kind, with a file of it.
        var mixed = Inspector.Describe(Path.Combine(dir, "*.*")).Replace("\r\n", "\n");
        Assert.Contains("They are not read alike: 2 kinds", mixed);
        Assert.Contains("  2 files: Robot.log, Robot1.log", mixed);
        Assert.Contains("  2 files: a.csv, b.csv", mixed);
        Assert.Contains(", and 1 read as it is ――", mixed);
        // One file, none.
        Assert.StartsWith("a.csv: 2 rows, 2 columns", Inspector.Describe(Path.Combine(dir, "a*.csv")));
        Assert.Equal($"No file matches {Path.Combine(dir, "*.txt")}.", Inspector.Describe(Path.Combine(dir, "*.txt")));
        Assert.Equal($"No file at {Path.Combine(dir, "none.txt")}.", Inspector.Describe(Path.Combine(dir, "none.txt")));
    }
}
