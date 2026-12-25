using System.Text;

namespace Soro.Tests;

/// <summary>
/// What the 19th session that used Soro on a log found (DESIGN.md §11.127): places where a mistake or something not
/// looked at passed without a word (a search through a column of a formula, a `{{ }}` that is not answered, a column
/// of the name of its table, a format that reads no line), and what a question could not say.
/// </summary>
public class NineteenthTimeTests
{
    const string Robot =
        "2026-12-01 10:00:00 => [INFO] [Svc] [25.9.0] start\n"
        + "2026-12-01 10:00:10 => [INFO] [Svc] [25.9.0] beat Duration:00:00:01\n"
        + "2026-12-01 10:00:20 => [INFO] [Js] [1.0] Connect timed out\n"
        + "2026-12-01 10:00:30 => [ERROR] [Svc] [25.9.0] beat Duration:00:00:03\n"
        + "2026-12-01 12:00:00 => [INFO] [Svc] [25.9.0] start\n"
        + "2026-12-01 12:00:10 => [INFO] [Svc] [25.10.0] beat Duration:00:00:02\n"
        + "2026-12-01 12:00:20 => [INFO] [Js] [1.0] Connect timed out\n"
        + "2026-12-01 12:00:30 => [INFO] [Svc] [25.10.0] stop\n";

    const string Book = "table robot from \"Robot.log\"\n  format \"{時刻:datetime} => [{重さ:level}] [{発信}] [{版}] {内容}\"\n";

    static string Dir(string log = Robot)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "Robot.log"), log, new UTF8Encoding(false));
        return dir;
    }

    static Workbook Calc(string more = "", string? dir = null) => new(Book + more, dir ?? Dir());
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();

    // A row with more under it than a row keeps (what is looked for stands past the cut), and a short one.
    const string Long = "2026-12-01 10:00:00 => [INFO] [Svc] [1.0] head of the first\n";
    static string Cut() => Dir(Long + new string('a', 400) + "\n" + new string('b', 400) + " needle\n" + "2026-12-01 10:00:20 => [INFO] [Js] [1.0] short\n");

    // (`left` and `mid` that go past what a row keeps read the cell whole, from its file, as `right` and `len` do:
    // `mid(内容, 815, 20)` was empty of a text `len` says is 826 long, and `left(内容, 600)` the 500 characters with the
    // words of the mark after them, with nothing said. A text made of the cell is of what is kept. DESIGN.md §11.466.)
    [Fact]
    public void What_reads_into_a_text_past_what_a_row_keeps_reads_it_whole()
    {
        var wb = Calc("  col 先 = len(left(内容, 600))\n  col 中 = mid(内容, 815, 20)\n  col 頭 = left(内容, 4)\n  col 小 = mid(upper(内容), 815, 20)\n  col 長 = len(内容)\n", Cut());
        NoErrors(wb);
        Assert.Equal("826", Cell(wb, "robot", 0, "長"));
        Assert.Equal("600", Cell(wb, "robot", 0, "先"));
        Assert.Equal("bbbbb needle", Cell(wb, "robot", 0, "中"));
        Assert.Equal("head", Cell(wb, "robot", 0, "頭"));
        Assert.Equal("", Cell(wb, "robot", 0, "小"));
        Assert.Equal("5", Cell(wb, "robot", 1, "先"));
    }

    // ---- what is not looked through is said, by whatever way the question reads it ----

    [Fact]
    public void A_search_through_a_column_of_a_formula_says_what_it_did_not_look_through()
    {
        var dir = Cut();
        var wb = Calc(dir: dir);
        const string note = "(Not looked through: what stands past the 500 characters a row keeps of the lines under it, in 1 row of robot";
        // (Since DESIGN.md §11.134 the column searched itself is read whole from its file, and found: the note is of a
        // text made of the cell as it is kept. Before, every search of the column was told so, and the note was read past.)
        Assert.Equal("robot: 1 of 2 rows; of them together:\n  count()\n        1", Asked(wb, "robot show count() where 内容 has \"needle\""));
        Assert.Matches(@"有\s+1\n", Asked(wb, "robot col 当 = if(内容 has \"needle\", \"有\", \"無\") show count() by 当"));
        // A column of the book made of the cell as kept, searched by a question; one made of it; a pivot's; a table's
        // made of the table. (Every row said "無", of a text the file holds, and nothing was said.)
        var book = Calc("  col 小 = lower(内容)\n  col 当 = 小 has \"needle\"\n  col 逆 = not 当\npivot 別 from robot\n  rows 発信\n  col n = count(where lower(内容) has \"needle\")\ntable 全 from robot\n  col 例 = body(内容)\n", dir);
        NoErrors(book);
        foreach (var asked in new[] { "robot show count() by 当", "robot show count() by 逆", "別 show 発信, n", "全 show count() where 例 has \"needle\"", "count(robot where 当)", "count(robot where lower(内容) not has \"needle\")" })
            Assert.Contains(note, Asked(book, asked));
        // And the book says it at each line that searches so, once, with the lines: whoever asks, or nobody. (Said at
        // each, it was one long sentence twenty times over. Not at a line that only reads a column that searches.)
        var said = Assert.Single(book.Diagnostics, d => d.Code == "SR258");
        Assert.Equal((4, Severity.Info), (said.Line, said.Severity));
        Assert.StartsWith("3 lines of the book search a text that is cut, and what they come to may miss rows: lines 4 ('robot.当'), 8 ('別.n'), 10 ('全.例'). Not looked through: what stands past the 500 characters", said.Message);
        // The column searched itself, in every kind of line: nothing to say.
        var itself = Calc("  check 内容 not has \"fatal\"\n  mark where 内容 has \"needle\"\n  col 当 = 内容 has \"needle\"\ntable 後 from robot\n  where 内容 has \"needle\"\nvalue 数 = count(robot where 内容 has \"needle\")\n", dir);
        Assert.DoesNotContain(itself.Diagnostics, d => d.Code == "SR258");
        Assert.Contains("=> 1", Asked(itself, "数"));
        // A search of first lines, by the function wherever it stands and through a column made of the first line.
        var firsts = Calc("  col 型 = shape(firstLine(内容))\n  col 頭 = match(firstLine(内容), \"(head)\")\n  col 長 = len(firstLine(内容))\ntable 後 from robot\n  where 型 has \"head\" and firstLine(内容) not has \"x\"\nvalue 数 = count(robot where 型 has \"head\")\n", dir);
        NoErrors(firsts);
        Assert.DoesNotContain(firsts.Diagnostics, d => d.Code == "SR258");
        Assert.DoesNotContain("Not looked through", Asked(firsts, "robot show count() where 型 has \"head\" by 頭"));
        Assert.DoesNotContain("Not looked through", Asked(wb, "robot col 型 = shape(firstLine(内容)) show count() where match(firstLine(内容), \"head\") is not empty by 型"));
        // No row cut, nothing said; nor of what reads no such column, or looks at the start of the text.
        Assert.DoesNotContain(Calc("  col 当 = lower(内容) has \"needle\"\n").Diagnostics, d => d.Code == "SR258");
        Assert.DoesNotContain("Not looked through", Asked(book, "robot show count() by 発信"));
        Assert.DoesNotContain("Not looked through", Asked(wb, "robot col 頭 = 内容 starts \"head\" show count() by 頭"));
    }

    // ---- what a text asks and is not answered is a finding ----

    [Fact]
    public void What_a_text_asks_and_is_not_answered_is_a_finding_with_its_line()
    {
        var dir = Dir();
        string page = "page 所見\n  All {{ count(robot) }} rows.\n\n  The last: {{ max(robot.無い) }} and `{{ first(robot).版x }}`.\n";
        var wb = Calc(page, dir);
        // (It stood as a ⚠ among the lines of the page, the book was `Written`, and the findings were none.)
        var report = TextReport.Render(wb).Replace("\r\n", "\n");
        Assert.Contains("warning SR257 line 6: a text asks what is not answered: {{ max(robot.無い) }}: error SR201: 'robot' has no column '無い'", report);
        Assert.Contains("warning SR257 line 6: a text asks what is not answered: {{ first(robot).版x }}: error SR201", report);
        Assert.Equal(2, wb.QuoteFindings().Count);
        // Among the findings wherever they are asked for, once the texts are put together (an editor's, a preview's).
        Assert.Equal(2, Variants.All(wb).Count(d => d.Code == "SR257"));
        Assert.Equal(2, BookModel.Build(Calc(page, dir)).Findings.Count(d => d.Code == "SR257"));
        // Written all the same, as a book whose data is wrong is; and said where the findings are.
        var written = BookWriter.Propose(Path.Combine(dir, "book.soro"), Book + page, null);
        Assert.True(written.Written, written.Message);
        Assert.Contains("warning SR257 line 6", written.Message);
        // Answered: none.
        var right = Calc("page 所見\n  All {{ count(robot) }} rows, written \\{{ so }}.\n", dir);
        TextReport.Render(right);
        Assert.Empty(right.QuoteFindings());
        Assert.DoesNotContain("SR257", TextReport.Render(right));
    }

    [Fact]
    public void A_page_an_edit_left_as_it_was_is_not_given_again_though_a_table_changed()
    {
        var dir = Dir();
        string path = Path.Combine(dir, "book.soro");
        string book = Book + "table 後 from robot\n  where 発信 = \"Js\"\nmark 印 = first(後)\n"
            + "page 甲\n  a {{ count(robot) }}\npage 乙\n  b {{ count(robot) }}\npage 丙\n  c {{ count(後) }}\npage 丁\n  d {{ 印.時刻 }}\n";
        Assert.True(BookWriter.Propose(path, book, null).Written);
        // (An edit of one table and one page gave every page again, whole.)
        var edited = BookWriter.Propose(path, null, [new TextEdit("where 発信 = \"Js\"", "where 発信 = \"Svc\""), new TextEdit("a {{ count(robot) }}", "a2 {{ count(robot) }}")]);
        Assert.True(edited.Written, edited.Message);
        string said = edited.Message.Replace("\r\n", "\n");
        Assert.Contains("page 甲: the lines that are new; the rest is as it was (soro_readBook gives it)\n  | a2 8", said);
        // An edit of lines of a page alone: its new lines as they are shown, and the findings that are other.
        var lined = BookWriter.Propose(path, null, [new TextEdit("b {{ count(robot) }}", "b {{ count(robot) }}\n\n  more: {{ count(robot where 発信 = \"Js\") }} of Js\n  and {{ max(robot.無い) }}")]);
        Assert.True(lined.Written, lined.Message);
        string lines = lined.Message.Replace("\r\n", "\n");
        Assert.Contains("page 乙: the lines that are new; the rest is as it was (soro_readBook gives it)\n  | …\n  | more: 2 of Js\n  | and ⚠", lines);
        Assert.DoesNotContain("| b 8", lines);
        Assert.Contains("page 甲: as it was", lines);
        Assert.Matches(@"findings: \d+ as before the edit \(soro_readBook gives them\), 1 new or of the texts given, 0 gone\nwarning SR257 line \d+: a text asks what is not answered: \{\{ max\(robot\.無い\) \}\}", lines);
        // A finding that is gone is said so.
        var mended = BookWriter.Propose(path, null, [new TextEdit("table 後 from robot", "table 後 from robot\n  col x = 無いもの"), new TextEdit("  and {{ max(robot.無い) }}", "  and nothing")]);
        Assert.False(mended.Written);
        var warned = BookWriter.Propose(path, null, [new TextEdit("table 後 from robot", "table 後 from robot\n  check 発信 = \"Js\"")]);
        Assert.Contains("new or of the texts given", warned.Message);
        var back = BookWriter.Propose(path, null, [new TextEdit("  check 発信 = \"Js\"\n", "")]);
        Assert.Matches(@"0 new or of the texts given, [1-9]\d* gone\ngone: ", back.Message.Replace("\r\n", "\n"));
        // (Without a line: the one it was on may be gone with it. Soro-Lab F0042.)
        Assert.Matches(@"\ngone: error SR\d+ \(後\): ", back.Message.Replace("\r\n", "\n"));
        Assert.Contains("page 乙: as it was", said);
        // One that quotes the table changed, or a name made of it, is given: what it says is other now.
        Assert.Contains("page 丙\n  | c 6", said);
        Assert.Contains("page 丁\n  | d 2026-12-01 10:00:00", said);
    }

    [Fact]
    public void A_text_that_quotes_a_search_of_a_text_that_is_cut_is_said_with_its_line()
    {
        var wb = Calc("page 所見\n  Rows: {{ count(robot) }}.\n  Found: {{ count(robot where lower(内容) has \"needle\") }} times, {{ count(robot where 内容 has \"needle\") }} in the file.\n", Cut());
        // (The page said 0, of a text the file holds past the cut: a question said so before its answer, a page nothing.)
        TextReport.Render(wb);
        var said = Assert.Single(wb.QuoteFindings());
        Assert.Equal(("SR258", Severity.Info, 5), (said.Code, said.Severity, said.Line));
        Assert.StartsWith("A text quotes a search of a text that is cut, and what it comes to may miss rows: line 5. Not looked through: what stands past the 500 characters", said.Message);
        Assert.Contains("| Found: 0 times, 1 in the file.", TextReport.Render(wb));
    }

    [Fact]
    public void A_text_quotes_a_question_that_groups()
    {
        var wb = Calc();
        // (Read as a list of rows, its `by` as part of what `show` names.)
        var groups = wb.Embed("{{ robot show 件数 = count(), 最後 = max(時刻) by 発信 }}").Replace("\r\n", "\n");
        Assert.Equal("| 発信 | 件数 | 最後 |\n|---|---:|---|\n| Svc | 6 | 2026-12-01 12:00:30 |\n| Js | 2 | 2026-12-01 12:00:20 |", groups);
        Assert.Equal("| 発信 | 件数 |\n|---|---:|\n| Svc | 6 |", wb.Embed("{{ robot show 件数 = count() by 発信 having 件数 > 2 }}").Replace("\r\n", "\n"));
        Assert.Contains("*no groups*", wb.Embed("{{ robot show 件数 = count() by 発信 having 件数 > 20 }}"));
        Assert.Contains("1 more groups", wb.Embed("{{ robot by 発信 top 1 }}"));
        // What cannot be answered is said in its place, and is a finding.
        Assert.Contains("has no column '無い' to group by", wb.Embed("{{ robot show count() by 無い }}"));
        Assert.Contains("groups are a table, which does not go between backticks", wb.Embed("`{{ robot by 発信 }}`"));
        Assert.Empty(wb.QuoteFindings());       // (of the texts of the book alone)
    }

    // ---- lines the format did not read ----

    [Fact]
    public void A_line_that_begins_as_rows_do_and_is_not_read_is_said()
    {
        // The third line is written without the `=>`: it went on the row above, and nothing was said.
        var dir = Dir("2026-12-01 10:00:00 => [INFO] [Svc] [1.0] start\n2026-12-01 10:00:10 => [ERROR] [Svc] [1.0] failed\n   at A()\n2026-12-01 10:00:20 [INFO] [Js] [1.0] other\n2026-12-01 10:00:30 => [INFO] [Svc] [1.0] stop\n");
        var wb = Calc(dir: dir);
        Assert.Equal(3, wb.FindTable("robot")!.RowCount);
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR259");
        Assert.Equal(Severity.Warning, said.Severity);
        Assert.Contains("1 line of the files of 'robot' begins with a day and a time, as a row does, and is not read by the format (or pattern) (at Robot.log:4)", said.Message);
        Assert.Contains("robot at \"Robot.log:4\"", said.Message);
        Assert.Contains("Robot.log:2, the row whole (3 lines; line 4 is within the row that begins at line 2)", Asked(wb, "robot at \"Robot.log:4\""));
        // Counted of every line, as they are read: past what a row keeps of the lines under it, and in a file after the first.
        var far = Dir("2026-12-01 10:00:00 => [INFO] [Svc] [1.0] start\n");
        File.WriteAllText(Path.Combine(far, "Robot1.log"), "2026-12-02 10:00:10 => [ERROR] [Svc] [1.0] failed\n" + string.Concat(Enumerable.Repeat("   at " + new string('x', 90) + "\n", 8)) + "2026-12-02 10:00:20 [INFO] [Js] [1.0] other\n[2026-12-02 10:00:21] other still\n", new UTF8Encoding(false));
        var both = new Workbook(Book.Replace("from \"Robot.log\"", "from \"Robot*.log\""), far);
        Assert.Contains("2 lines of the files of 'robot' begin with a day and a time, as a row does, and are not read by the format (or pattern) (the first at Robot1.log:10)", Assert.Single(both.Diagnostics, d => d.Code == "SR259").Message);
        // Lines under a row that begin otherwise (a stack trace) are the row's: nothing is said.
        Assert.DoesNotContain(Calc(dir: Dir("2026-12-01 10:00:10 => [ERROR] [Svc] [1.0] failed\n   at A()\n   2026 was a year\n")).Diagnostics, d => d.Code == "SR259");
        Assert.DoesNotContain(Calc().Diagnostics, d => d.Code == "SR259");
        // A log whose lines begin with a time of day, the day given by its file: a line that begins so, not read.
        var clock = TestDirs.New();
        File.WriteAllText(Path.Combine(clock, "2026-12-01_S.log"), "10:00:00.123 => [INFO] [Studio] start\n10:00:01.5 => [ERROR] [Studio] failed\n   at A()\n10:00:02 [WARN] no arrow\n10:00:03 => [INFO] [Studio] stop\n", new UTF8Encoding(false));
        const string studio = "table s from \"*_S.log\"\n  day fileDate()\n  format \"{時刻:time} => [{重さ:level}] [{発信}] {内容}\"\n";
        var timed = new Workbook(studio, clock);
        var of = Assert.Single(timed.Diagnostics, d => d.Code == "SR259");
        Assert.Contains("1 line of the files of 's' begins with a time, as a row does, and is not read by the format (or pattern) (at 2026-12-01_S.log:4)", of.Message);
    }

    [Fact]
    public void A_table_that_chooses_rows_of_its_file_reads_the_file_as_it_says()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "2026-12-01_S.log"), "10:00:00 => [INFO] [Studio]\n  the first\n10:00:01 => [WARNING] [Studio]\n  the second\n", new UTF8Encoding(false));
        const string read = "table s from \"*_S.log\"\n  day fileDate()\n  format \"{時刻:time} => [{重さ:level}] [{発信}]\"\n  rest 本文\n";
        // (With a `sort` under it, the table that read the file was made without its `day`, its levels and its `rest`.)
        foreach (var chosen in new[] { "", "  sort 時刻 desc\n", "  where 重さ != \"Error\"\n", "  top 5\n" })
        {
            var wb = new Workbook(read + chosen, dir);
            NoErrors(wb);
            int warned = chosen.Contains("desc") ? 0 : 1;
            Assert.Equal(["2026-12-01 10:00:01", "Warn", "the second"], new[] { "時刻", "重さ", "本文" }.Select(c => Cell(wb, "s", warned, c)));
        }
    }

    [Fact]
    public void A_format_that_reads_no_line_is_told_whatever_types_the_book_gives_its_columns()
    {
        var wb = new Workbook("table robot from \"Robot.log\"\n  format \"{時刻:datetime} [{重さ:level}] [{発信}] [{版}] {内容}\"\n  col 時刻 : datetime\n  col 版 : text\n", Dir());
        // (Told by the columns found empty, of those without a type: with one typed in the book it was not told.)
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR256" && d.Message.Contains("reads none of its 8 lines"));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR239");
        // A pattern with `rest`: every line a row of its own, in that column.
        var rest = new Workbook("table robot from \"Robot.log\"\n  format \"{時刻:datetime} [{重さ}] {内容}\"\n  rest 本文\n", Dir());
        Assert.Contains(rest.Diagnostics, d => d.Code == "SR256" && d.Message.Contains("whole in '本文'"));
        // A pattern of one column: no column before it to be empty, and the lines read are counted all the same.
        var one = new Workbook("table robot from \"Robot.log\"\n  pattern \"^\\d+ (?<内容>.*)$\"\n", Dir());
        Assert.Contains(one.Diagnostics, d => d.Code == "SR256" && d.Message.Contains("reads none of its 8 lines"));
        Assert.DoesNotContain(new Workbook("table robot from \"Robot.log\"\n  pattern \"^\\S+ (?<内容>.*)$\"\n", Dir()).Diagnostics, d => d.Code == "SR256");
    }

    // ---- what is of a source within a group ----

    [Fact]
    public void An_aggregate_of_a_source_that_is_empty_on_a_row_says_whose_rows_it_is_of()
    {
        var dir = Dir("2026-12-03 10:00:00 => [INFO] [Svc] [1.0] beat\n");
        File.WriteAllText(Path.Combine(dir, "Other.log"), "2026-12-01 09:00:00 => [INFO] [Ui] [2.0] open\n2026-12-03 09:00:00 => [INFO] [Ui] [2.0] open\n", new UTF8Encoding(false));
        var wb = Calc("table other from \"Other.log\"\n  format \"{時刻:datetime} => [{重さ:level}] [{発信}] [{版}] {内容}\"\ntable 全 from robot, other\n  sort 時刻\n"
            + "pivot 日別 from 全\n  rows 日 = 時刻.date every day\n  col 心拍 = if(日 < min(robot.時刻).date, empty, count())\n", dir);
        // (It said to write `?? <value>`: that min(robot.時刻) was of the day's own rows of robot, not of robot whole, it did not.)
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR301");
        Assert.Contains("Here `min(robot.時刻)` is of the rows of 'robot' among this row's own (empty where it has none of them)", said.Message);
        Assert.Contains("value NAME = min(robot.時刻)", said.Message);
        // Elsewhere an empty cell is said as before.
        var plain = new Workbook("table t\n  key k\n  col a : int\n  col b = a * 2\n  - x,\n", TestDirs.New());
        Assert.DoesNotContain("at the margin", Assert.Single(plain.Diagnostics, d => d.Code == "SR301").Message);
    }

    // ---- a column of the name of its table ----

    [Fact]
    public void A_column_of_the_name_of_a_table_read_as_the_table_says_which_it_was_read_as()
    {
        // (It said that a plain number has no `.量`, of the column to add up as of the condition: a column of the name of
        // its table could not be added up from outside the table at all.)
        const string table = "table 量\n  key k\n  col 量 : int\n  col 日 : date\n  - a, 1, 2027-01-05\n  - b, 3, 2027-02-05\n";
        var wb = new Workbook(table + "value v = sum(量.量 where 量.量 >= 2)\nvalue w = sum(量.量 where 量 >= 0)\nvalue n = count(量 where 量.日.month = 2)\n", TestDirs.New());
        NoErrors(wb);
        Assert.Contains("=> 3", Asked(wb, "v"));
        Assert.Contains("=> 4", Asked(wb, "w"));
        Assert.Contains("=> 1", Asked(wb, "n"));
        // On a row of another table, the name is that row's column, and what it holds has no such part: said so.
        var other = new Workbook(table + "table 写 from 量\n  col 倍 = 量.量 * 2\n", TestDirs.New());
        var said = Assert.Single(other.Diagnostics, d => d.Code == "SR209");
        Assert.Contains("'量' is read here as the column '量' of '写', a plain number, not as the table '量'", said.Message);
        Assert.Contains("write the column alone (`量`, not `量.量`)", said.Message);
        // A part the column's value has is the value's, as before: a name is a column first.
        var date = new Workbook("table 日\n  key k\n  col 日 : date\n  col month : int\n  - a, 2027-03-05, 7\nvalue m = sum(日.month)\ntable 写 from 日\n  col 月 = 日.month\n", TestDirs.New());
        NoErrors(date);
        Assert.Equal("3", Cell(date, "写", 0, "月"));
    }

    // ---- a format that reads no line ----

    [Fact]
    public void A_format_that_reads_no_line_is_one_mistake_and_the_book_is_not_written()
    {
        var dir = Dir();
        // (Without the `=>` the lines write: every line was a row of its own in 内容, and four findings said a column each was empty.)
        string book = "table robot from \"Robot.log\"\n  format \"{時刻:datetime} [{重さ:level}] [{発信}] [{版}] {内容}\"\n";
        var wb = new Workbook(book, dir);
        var said = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("SR256", said.Code);
        Assert.Contains("the format (or pattern) of 'robot' reads none of its 8 lines", said.Message);
        Assert.Contains("The first: `2026-12-01 10:00:00 => [INFO] [Svc] [25.9.0] start`", said.Message);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR239");
        var proposed = BookWriter.Propose(Path.Combine(dir, "book.soro"), book, null);
        Assert.False(proposed.Written);
        Assert.Contains("SR256", proposed.Message);
        // A format that reads the lines, one column of it empty on every row: that column is said, as before.
        var some = new Workbook("table robot from \"Robot.log\"\n  format \"{時刻:datetime} => [{重さ:level}] [{発信}] [{版}] [{無}]? {内容}\"\n", dir);
        NoErrors(some);
        Assert.Contains(some.Diagnostics, d => d.Code == "SR239" && d.Column == "無");
        // (`[{タグ}]*` was read with its `*` as a letter of the line, which no line writes: so it came to the above.)
        foreach (var repeat in new[] { "*", "+" })
        {
            var run = new Workbook($"table robot from \"Robot.log\"\n  format \"{{時刻:datetime}} => [{{重さ:level}}] [{{タグ}}]{repeat} {{内容}}\"\n", dir);
            Assert.Contains(run.Diagnostics, d => d.Severity == Severity.Error && d.Message.Contains($"`[{{タグ}}]{repeat}` reads no run of tags") && d.Message.Contains("[{タグ}]? [{タグ2}]?"));
        }
    }

    // ---- what a question says ----

    [Fact]
    public void Rows_are_put_in_order_by_a_name_show_gives_a_formula()
    {
        var wb = Calc();
        // (Refused as no column of the table; written as `robot col 長 = …` it was read.)
        var sorted = Asked(wb, "robot show 時刻, 長 = len(内容) sort 長 desc top 2");
        Assert.DoesNotContain("has no column", sorted);
        Assert.Matches(@"10:00:10\s+22\s+Robot\.log:2\n\s+2026-12-01 10:00:30\s+22\s+Robot\.log:4", sorted);
        Assert.Equal(Asked(wb, "robot col 長 = len(内容) show 時刻, 長 sort 長 desc top 2").Split("\nIn the book")[0].Split('\n')[1..], sorted.Split('\n')[1..]);
        // Of the rows `where` keeps, and beside a column of the table.
        Assert.Matches(@"12:00:20\s+17\s+Robot\.log:7\n\s+2026-12-01 10:00:20\s+17", Asked(wb, "robot show 時刻, 長 = len(内容) where 発信 = \"Js\" sort 長, 時刻 desc"));
        // A name that is neither is said as before.
        Assert.Contains("'robot' has no column '無い' to sort by", Asked(wb, "robot show 時刻, 長 = len(内容) sort 無い"));
    }

    [Fact]
    public void Groups_are_chosen_by_what_is_shown_of_them_with_having()
    {
        var wb = Calc();
        // (A `where` after `by` is not read, for what it could mean: the groups were chosen with a pivot and a table of it.)
        var many = Asked(wb, "robot show 件数 = count(), 最後 = max(時刻) by 発信 having 件数 > 2");
        Assert.StartsWith("robot show 件数 = count(), 最後 = max(時刻) by 発信 having 件数 > 2 — 1 groups of 2", many);
        Assert.Matches(@"Svc\s+6\s+2026-12-01 12:00:30\n", many);
        Assert.DoesNotMatch(@"\n\s+Js\s", many);
        Assert.Contains("  table robot_by_発信_having from robot_by_発信\n    where 件数 > 2\n    sort 件数 desc", many);
        // By a key, with `sort` and `top` after it, and none kept.
        Assert.Matches(@"Js\s+2\n", Asked(wb, "robot by 発信 having 発信 = \"Js\" sort count desc top 5"));
        Assert.Contains("— 0 groups of 2", Asked(wb, "robot show n = count() by 発信 having n > 100"));
        // What it is not: of the rows, an aggregate of its own, after `sort`, a `where`.
        Assert.Contains("'重さ' is a column of the rows: a condition of the rows is `where`, before `by`", Asked(wb, "robot show n = count() by 発信 having 重さ = \"Info\""));
        // (Of the group's rows, as the groups an aggregate goes over are asked, and with a name beside it: one `having`.
        // DESIGN.md §11.438.)
        var ofRows = Asked(wb, "robot by 発信 having count() > 2");
        Assert.StartsWith("robot show count() by 発信 having count() > 2 — 1 groups of 2", ofRows);
        Assert.Matches(@"Svc\s+6\n", ofRows);
        Assert.Contains("    col kept = count() > 2\n  table robot_by_発信_having from robot_by_発信\n    where kept\n", ofRows);
        Assert.Contains("— 1 groups of 2", Asked(wb, "robot show 件数 = count() by 発信 having 件数 > 1 and max(時刻) > min(時刻) + 1h and 発信 = \"Svc\""));
        Assert.EndsWith("=> 1", Asked(wb, "count(robot by 発信 having count() > 2)"));
        Assert.Contains("'重さ' is a column of the rows: a condition of the rows is `where`, before `by`", Asked(wb, "robot show n = count() by 発信 having count() > 1 and 重さ = \"Info\""));
        Assert.Contains("`having` comes before `sort`", Asked(wb, "robot show n = count() by 発信 sort n having n > 2"));
        Assert.Contains("`n > 2` names 'n', which is shown of each group, so it is of the groups, and a `where` is of the rows: of the groups it is `having`, robot show n = count() by 発信 having n > 2", Asked(wb, "robot show n = count() by 発信 where n > 2"));
        Assert.Contains("write the condition of the groups after `having`", Asked(wb, "robot show n = count() by 発信 having"));
        // Checked before the book is read.
        Assert.Null(Workbook.Unreadable("robot show n = count() by 発信 having n > 2 sort n desc top 3"));
        Assert.Contains("cannot read the condition after `having`", Workbook.Unreadable("robot show n = count() by 発信 having (n"));
        // In a text of the book too.
        Assert.Null(Workbook.UnknownNames(Book, "robot show n = count() by 発信 having n > 2"));
    }

    // ---- what the guide says to write, written ----

    [Fact]
    public void The_questions_the_guide_gives_are_answered_as_they_are_written()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "errors.csv"), "file,status,ms,msg\na.log,401,120,denied\na.log,500,300,server fell over\nb.log,401,90,denied\n" + string.Concat(Enumerable.Repeat("c.log,200,10,ok\n", 12)), new UTF8Encoding(false));
        var wb = new Workbook("table errors from \"errors.csv\"\n", dir);
        var groups = Asked(wb, "errors show n = count(), 最長 = max(ms) by file having n > 10 sort 最長 desc");
        Assert.StartsWith("errors show n = count(), 最長 = max(ms) by file having n > 10 sort 最長 desc — 1 groups of 3", groups);
        Assert.Matches(@"c\.log\s+12\s+10\n", groups);
        Assert.Matches(@"a\.log\s+16\s+errors\.csv:3\n\s+a\.log\s+6\s", Asked(wb, "errors show file, 長 = len(msg) sort 長 desc top 5"));
    }

    [Fact]
    public void A_day_before_a_log_begins_is_left_empty_and_a_length_of_time_is_cut_at_its_parts()
    {
        var dir = Dir("2026-12-03 10:00:00 => [INFO] [Svc] [1.0] beat\n2026-12-05 10:00:00 => [INFO] [Svc] [1.0] beat\n");
        File.WriteAllText(Path.Combine(dir, "Other.log"), "2026-12-01 09:00:00 => [INFO] [Ui] [2.0] open\n2026-12-05 09:00:00 => [INFO] [Ui] [2.0] open\n", new UTF8Encoding(false));
        var wb = Calc("table other from \"Other.log\"\n  format \"{時刻:datetime} => [{重さ:level}] [{発信}] [{版}] {内容}\"\ntable 全 from robot, other\n  sort 時刻\n"
            + "pivot 日別 from 全\n  rows 日 = 時刻.date every day\n  col 数 = count(where 内容 has \"beat\")\n  col 心拍 = if(日 < 記録の初日, empty, count(where 内容 has \"beat\"))\nvalue 記録の初日 = min(robot.時刻).date\n", dir);
        NoErrors(wb);
        // (Every day a 0, of days the log that writes the beats had no row left of: `every day` says no row was found.)
        Assert.Equal(["0", "0", "1", "0", "1"], Enumerable.Range(0, 5).Select(r => Cell(wb, "日別", r, "数")));
        Assert.Equal(["", "", "1", "0", "1"], Enumerable.Range(0, 5).Select(r => Cell(wb, "日別", r, "心拍")));
        // The parts of a length of time are cut, not rounded: the next part says the rest.
        // (To the nearest of its smallest part, as a quote says a length: cut off, `18秒` stood beside `19s`. DESIGN.md §11.140.)
        Assert.Contains("=> \"6日14時間\"", Asked(wb, "text(2026-12-07 13:56:00 - 2026-12-01 00:00:00, \"d日h時間\")"));
        Assert.Contains("=> \"6日13時間56分\"", Asked(wb, "text(2026-12-07 13:56:00 - 2026-12-01 00:00:00, \"d日h時間m分\")"));
    }

    [Fact]
    public void How_many_lines_of_its_file_a_row_is()
    {
        var dir = Dir("2026-12-01 10:00:00 => [ERROR] [Svc] [1.0] failed\n   at A()\n   at B()\n"
            + "2026-12-01 10:00:10 => [INFO] [Svc] [1.0] beat\n"
            + "2026-12-01 10:00:20 => [ERROR] [Js] [1.0] failed\n   at C()\n");
        var wb = Calc("  col 行数 = lineCount()\ntable 後 from robot\n  where 重さ = \"Error\"\n  col n = lineCount()\npivot 別 from robot\n  rows 重さ\n  col 行 = sum(lineCount())\n", dir);
        NoErrors(wb);
        // (Three columns, `next(line() by file()) - line()`, and nothing for the last row of each file.)
        Assert.Equal(["3", "1", "2"], [Cell(wb, "robot", 0, "行数"), Cell(wb, "robot", 1, "行数"), Cell(wb, "robot", 2, "行数")]);
        Assert.Equal(["3", "2"], [Cell(wb, "後", 0, "n"), Cell(wb, "後", 1, "n")]);
        Assert.Matches(@"Info\s+1\n\s+Error\s+5$", Asked(wb, "別"));
        Assert.Contains("=> 6", Asked(wb, "sum(robot.行数)"));
        // How much of the log one kind of row is.
        Assert.Matches(@"=> 83(\.\d+)?%", Asked(wb, "text(sum(robot.行数 where 重さ = \"Error\") / sum(robot.行数), \"0%\")").Replace("\"", ""));
        // Written out to Excel: its values, said, as no formula of Excel's knows the lines of a file.
        var excel = new ExcelFormula(wb, x => x.Name, v => v);
        Assert.Throws<NotSupportedException>(() => excel.ForColumn(wb.FindTable("robot")!, wb.FindTable("robot")!.Find("行数")!));
        var written = XlsxExport.Write(wb, Path.Combine(dir, "book.xlsx"));
        Assert.Contains(written.Notes, n => n.Contains("行数"));
        // The last record of a file that does not end with a line break: its lines all the same.
        var csv = TestDirs.New();
        File.WriteAllText(Path.Combine(csv, "d.csv"), "a,b\n1,x\n2,\"y\nz\"", new UTF8Encoding(false));
        var ended = new Workbook("table d from \"d.csv\"\n  col n = lineCount()\n", csv);
        NoErrors(ended);
        Assert.Equal(["1", "2"], [Cell(ended, "d", 0, "n"), Cell(ended, "d", 1, "n")]);
        // Of a row of no file: empty, as its line is.
        var inline = new Workbook("table t\n  col a\n  col n = lineCount()\n  - x\n", TestDirs.New());
        NoErrors(inline);
        Assert.Equal("", Cell(inline, "t", 0, "n"));
    }
}
