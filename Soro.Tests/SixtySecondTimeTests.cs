using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 62nd trial (DESIGN.md §11.296): the rows from one row or time to another, both of it (`during A to B`); a pair
/// of the rows of a table of several sources goes by that table's time without a `time` line; `except TABLE` leaves
/// out the files another table reads; a level written with how deep it is (`VERBOSE1`); a whole number in hex
/// (`text(n, "X8")`).
/// </summary>
public class SixtySecondTimeTests
{
    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text, new UTF8Encoding(false));
        return dir;
    }

    static string Asked(Workbook wb, string question) => wb.Query(question).Replace("\r\n", "\n");

    // A link that drops at 10:00:00 and is back at 10:00:05; a client that fails every second meanwhile, the last time
    // in the very second the link is back, on the line before it.
    const string Net = "2026-12-01 09:59:50 [net] logon OK\n2026-12-01 10:00:00 [net] dropped\n2026-12-01 10:00:00 [app] failed 0\n2026-12-01 10:00:01 [app] failed 1\n"
        + "2026-12-01 10:00:02 [app] failed 2\n2026-12-01 10:00:05 [app] failed 3\n2026-12-01 10:00:05 [net] logon OK\n2026-12-01 10:00:09 [app] failed 4\n2026-12-02 08:00:00 [app] failed 5\n";

    const string Book = "table app from \"app.log\"\n  format \"{時刻:datetime} [{発信}] {内容}\"\n  col 失敗 = 内容 starts \"failed\"\n"
        + "mark 切断 = first(app where 内容 = \"dropped\")\nmark 復帰 = first(app where 内容 = \"logon OK\" after 切断)\n";

    // `after 切断 before 復帰` is between the two lines, neither of them. What was written in the second of either was
    // left out, and the bound was moved by hand (`before 復帰.時刻 + 1s`); the lines of that second are told by where they
    // are in the file now (DESIGN.md §11.363). `during 切断 to 復帰` is from the one to the other, both of it.
    [Fact]
    public void From_one_row_to_another_both_of_it()
    {
        var wb = new Workbook(Book + "value 間 = count(app where 失敗 after 切断 before 復帰)\nvalue 通し = count(app where 失敗 during 切断 to 復帰)\n"
            + "table 行ごと from app\n  col n = count(app where 失敗 during 切断 to this)\n", Dir(("app.log", Net)));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 4", Asked(wb, "間"));
        Assert.Contains("=> 4", Asked(wb, "通し"));
        // By their times, and by a time alone; a day is the whole of it; the second before the first is no row.
        Assert.Contains("=> 4", Asked(wb, "count(app where 失敗 during 切断.時刻 to 復帰.時刻)"));
        Assert.Contains("=> 3", Asked(wb, "count(app where 失敗 during 2026-12-01 10:00:01 to 復帰)"));
        Assert.Contains("=> 5", Asked(wb, "count(app where 失敗 during 2026-12-01 to 2026-12-01)"));
        Assert.Contains("=> 6", Asked(wb, "count(app where 失敗 during 2026-12-01 to 2026-12-02)"));
        Assert.Contains("=> 0", Asked(wb, "count(app where 失敗 during 復帰 to 切断)"));
        // A mark that finds no row: no row, and no mistake.
        Assert.Contains("=> 0", Asked(wb, "count(app where 失敗 during 切断 to first(app where 内容 = \"never\"))"));
        // In a question, with the rows by their places as they are copied; and as each row asks it (the row it stands on).
        Assert.StartsWith("app: 4 of 9 rows", Asked(wb, "app where 失敗 during \"app.log:2\" to \"app.log:7\""));
        Assert.Contains("=> 4", Asked(wb, "max(行ごと.n where 時刻 = 2026-12-01 10:00:05)"));
        Assert.Contains("=> 1", Asked(wb, "min(行ごと.n where 時刻 = 2026-12-01 10:00:00)"));
        // What is neither a row nor a time; and `after … to` another than the next.
        Assert.Contains("`during A to B` takes two rows or times", Asked(wb, "count(app during 切断 to 3)"));
        Assert.Contains("`during ROW to OTHER` (from the one to the other, both of it)", Asked(wb, "count(app after 切断 to 復帰)"));
        Assert.Contains("`during A to B` (both of it) or `after A before B` (neither)", Asked(wb, "count(app during 復帰)"));
    }

    // Of the rows of a pair: from when the first began to when the second was over; found as each row asked would tell it.
    [Fact]
    public void From_a_row_of_a_pair_to_another_is_from_when_the_one_began_to_when_the_other_was_over()
    {
        var log = new StringBuilder();
        var at = new DateTime(2026, 12, 1, 10, 0, 0);
        for (int job = 0; job < 4; job++)
        {
            log.Append($"{at.AddMinutes(10 * job):yyyy-MM-dd HH:mm:ss} [job] start {job}\n");
            log.Append($"{at.AddMinutes(10 * job + 1):yyyy-MM-dd HH:mm:ss} [job] work {job}\n");
            log.Append($"{at.AddMinutes(10 * job + 2):yyyy-MM-dd HH:mm:ss} [job] end {job}\n");
            log.Append($"{at.AddMinutes(10 * job + 5):yyyy-MM-dd HH:mm:ss} [job] idle\n");
        }
        var wb = new Workbook("table app from \"app.log\"\n  format \"{時刻:datetime} [{発信}] {内容}\"\n"
            + "pair ジョブ from app\n  start 開始 = 内容 starts \"start\"\n  end 終了 = 内容 starts \"end\"\n  col ここまで = count(app during first(ジョブ) to this)\n", Dir(("app.log", log.ToString())));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // The second job to the third: its start, the lines between, the end of the third.
        Assert.Contains("=> 7", Asked(wb, "count(app during first(ジョブ where 開始 > 2026-12-01 10:05:00) to first(ジョブ where 開始 > 2026-12-01 10:15:00))"));
        // In a column of the pair, up to each of its rows: 3, 7, 11, 15.
        Assert.Contains("=> 3", Asked(wb, "min(ジョブ.ここまで)"));
        Assert.Contains("=> 15", Asked(wb, "max(ジョブ.ここまで)"));
        Assert.Contains("=> 36", Asked(wb, "sum(ジョブ.ここまで)"));
    }

    // A table of two logs, each read by a `format` that names its time, put in order by `sort 時刻`: a pair of its rows
    // goes by that column. It was refused (SR110: "say the column … `time COLUMN`"), and each line of the pair then
    // said an unknown name of every row.
    [Fact]
    public void A_pair_of_a_table_of_several_sources_goes_by_the_time_of_its_sources()
    {
        string a = "2026-12-01 10:00:00 start 1\n2026-12-01 10:00:09 end 1\n", b = "[2026-12-01T10:00:03] web said hello\n";
        string sources = "table a from \"a.log\"\n  format \"{時刻:datetime} {内容}\"\ntable b from \"b.log\"\n  format \"[{when:datetime}] {内容}\"\n";
        string pair = "pair 走り from 全体\n  start 開始 = 内容 starts \"start\"\n  end 終了 = 内容 starts \"end\"\n  col 間 = count(全体 during this)\n";
        var wb = new Workbook(sources + "table 全体 from a, b\n  col 元 = source()\n  col 時刻\n    of b = when\n  col 内容\n  sort 時刻\n" + pair, Dir(("a.log", a), ("b.log", b)));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("2026-12-01 10:00:09", Asked(wb, "first(走り).終了"));
        Assert.Contains("=> 3", Asked(wb, "first(走り).間"));
        // A column all the sources have by one name, with no line for it.
        var plain = new Workbook("table a from \"a.log\"\n  format \"{時刻:datetime} {内容}\"\ntable b from \"b.log\"\n  format \"[{時刻:datetime}] {内容}\"\ntable 全体 from a, b\n  sort 時刻\n" + pair, Dir(("a.log", a), ("b.log", b)));
        Assert.DoesNotContain(plain.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 3", Asked(plain, "first(走り).間"));
        // No column of times at all: said once, at the pair, and nothing of each of its lines.
        var none = new Workbook("table t from \"t.csv\"\npair 走り from t\n  start 開始 = n = 1\n  end 終了 = n = 2\n", Dir(("t.csv", "n,what\n1,a\n2,b\n")));
        Assert.Contains("a pair holds the times of its rows", Assert.Single(none.Diagnostics, d => d.Severity == Severity.Error).Message);
    }

    // `from "*.txt" except web`: the files the table `web` reads are left out, whatever they come to be.
    [Fact]
    public void The_files_another_table_reads_are_left_out_by_its_name()
    {
        var dir = Dir(("app_log.txt", "[2026-12-01 10:00:00] a\n"), ("net_log.txt", "[2026-12-01 10:00:01] b\n"),
            ("web_log.txt", "W 2026-12-01 10:00:02 c\n"), ("web_log.previous.txt", "W 2026-12-01 09:00:00 d\n"), ("web_old.txt", "W 2026-12-01 08:00:00 e\n"));
        string web = "table web from \"web_*.txt\" except \"web_old.txt\"\n  format \"W {時刻:datetime} {内容}\"\n";
        var wb = new Workbook("table logs from \"*.txt\" except web, \"web_old.txt\"\n  format \"[{時刻:datetime}] {内容}\"\n  col 元 = stem()\n" + web, dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 2", Asked(wb, "count(logs)"));
        Assert.Contains("=> 2", Asked(wb, "count(web)"));
        // A file of the other's kind written later is the other's, and no row of this one.
        File.WriteAllText(Path.Combine(dir, "web_log.2.txt"), "W 2026-12-01 07:00:00 f\n", new UTF8Encoding(false));
        var later = new Workbook("table logs from \"*.txt\" except web, \"web_old.txt\"\n  format \"[{時刻:datetime}] {内容}\"\n" + web, dir);
        Assert.Contains("=> 2", Asked(later, "count(logs)"));
        Assert.Contains("=> 3", Asked(later, "count(web)"));
        // The other's own `except` is its own: what it does not read is not left out here by its name.
        var own = new Workbook("table logs from \"web*.txt\" except web\n  format \"W {時刻:datetime} {内容}\"\n" + web, dir);
        Assert.Contains("=> 1", Asked(own, "count(logs)"));
        // A name that is no table that reads files.
        var wrong = new Workbook("table logs from \"*.txt\" except wev\n  format \"[{時刻:datetime}] {内容}\"\n" + web + "value n = count(logs where 内容 has \"a\")\n", dir);
        var said = Assert.Single(wrong.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("SR201", said.Code);
        Assert.Contains("'wev' after `except` is no table of the book: a name alone there is a table that reads files, whose files are left out (tables: web); a file is named in quotes, except \"wev.log\"", said.Message);
    }

    // `col 終了コード = 終了.終了コード` in a pair whose source has a column 終了コード: the pair's own, and the row that
    // began says its own by `開始.終了コード`. It was refused (SR204) for a column empty on every row that begins.
    [Fact]
    public void A_pair_has_a_column_of_its_own_by_a_name_its_row_that_begins_has()
    {
        const string log = "2026-12-01 10:00:00 start pid=7\n2026-12-01 10:00:05 stop pid=7 code=-1073741819\n2026-12-01 10:01:00 start pid=8\n2026-12-01 10:01:09 stop pid=8 code=0\n";
        var wb = new Workbook("table app from \"app.log\"\n  format \"{時刻:datetime} {内容}\"\n  col pid = match(内容, \"pid=(\\d+)\")\n  col 終了コード = match(内容, \"code=(-?\\d+)\")\n"
            + "pair 実行 from app\n  by pid\n  start 開始 = 内容 starts \"start\"\n  end 終了 = 内容 starts \"stop\"\n  col 終了コード = 終了.終了コード\n  col 始めの = 開始.終了コード\n  col 始めのpid = 開始.pid\n",
            Dir(("app.log", log)));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var rows = Asked(wb, "実行 show pid, 終了コード, 始めの, 始めのpid");
        Assert.Matches(@"7\s+-1073741819\s+7", rows);
        Assert.Matches(@"8\s+0\s+8", rows);
        Assert.Contains("=> 1", Asked(wb, "count(実行 where 終了コード = \"0\")"));
        // A table made from another is as it was: its formula would read itself.
        Assert.Contains(new Workbook("table app from \"app.log\"\n  format \"{時刻:datetime} {内容}\"\ntable b from app\n  col 内容 = 1\n", Dir(("app.log", log))).Diagnostics, d => d.Code == "SR204");
    }

    // A book checked on some of its files says so where its findings are; once a question has read them all, an edit
    // that reads the files as before is checked on them all.
    [Fact]
    public void Findings_of_part_of_the_files_are_said_so_and_an_edit_after_a_question_is_of_them_all()
    {
        // (More files than a proposed book is checked on; the row marked in the smallest, which is not among them.)
        var dir = Dir([.. Enumerable.Range(1, BookWriter.TrialFiles + 1).Select(i => ($"a{i}.log", $"2026-12-01 1{i}:00:00 hello, a line of the file {i}\n")),
            ($"a{BookWriter.TrialFiles + 2}.log", "2026-12-01 23:00:00 x\n")]);
        string path = Path.Combine(dir, "b.soro");
        string book = "table a from \"a*.log\"\n  format \"{時刻:datetime} {内容}\"\nmark 印 = first(a where 内容 = \"x\")\nvalue 一 = 1\n";
        Workbook.SampleAbove.Value = 0;
        try
        {
            var (written, said) = BookWriter.Propose(path, book, null);
            Assert.True(written, said);
            Assert.Contains($"The findings below are of part of the files (a: {BookWriter.TrialFiles} of {BookWriter.TrialFiles + 2} files)", said);
            Assert.Contains("SR254", said);
            // A question reads them all; the next edit, which reads the files as before, is of them all.
            Assert.Contains($"a{BookWriter.TrialFiles + 2}.log:1", BookCache.Get(path).Book.Query("印.at"));
            (written, said) = BookWriter.Propose(path, null, [new TextEdit("value 一 = 1", "value 一 = 2", false, null)], brief: true);
            Assert.True(written, said);
            Assert.DoesNotContain("part of the files", said);
            Assert.Contains("gone: warning SR254", said);
            // An edit that reads the files otherwise: on part of them again.
            (written, said) = BookWriter.Propose(path, null, [new TextEdit("table a from \"a*.log\"", "table a from \"a?*.log\"", false, null)]);
            Assert.True(written, said);
            Assert.Contains("Checked on part of the files", said);
        }
        finally { Workbook.SampleFiles.Value = null; Workbook.SampleAbove.Value = null; BookCache.Forget(path); }
    }

    // Edits that make a book that cannot be read: that book is kept, and `draft` edits it.
    [Fact]
    public void A_book_refused_for_its_edits_is_kept_for_a_draft()
    {
        var dir = Dir(("t.csv", "n\n1\n"));
        string path = Path.Combine(dir, "b.soro");
        Assert.True(BookWriter.Propose(path, "table t from \"t.csv\"\nvalue a = 1\nvalue b = 2\n", null).Written);
        var (written, said) = BookWriter.Propose(path, null, [new TextEdit("value a = 1", "value a = sum(t.n) +", false, null), new TextEdit("value b = 2", "value b = 3", false, null)]);
        Assert.False(written);
        Assert.Contains("give `edits` with `draft: true`", said);
        (written, said) = BookWriter.Propose(path, null, [new TextEdit("value a = sum(t.n) +", "value a = sum(t.n) + 1", false, null)], draft: true);
        Assert.True(written, said);
        Assert.Equal("table t from \"t.csv\"\nvalue a = sum(t.n) + 1\nvalue b = 3\n", File.ReadAllText(path).Replace("\r\n", "\n"));
    }

    // A folder of a log that writes its times in UTC beside one that writes none: the clock of the other is told by
    // its last line, written the minute its file was last written.
    [Fact]
    public void A_draft_tells_the_clock_of_logs_that_write_no_zone_by_when_their_files_were_written()
    {
        var dir = TestDirs.New();
        var now = DateTime.Now.AddMinutes(-3);
        var app = new StringBuilder();
        for (int i = 29; i >= 0; i--) app.Append($"[{now.AddSeconds(-i * 10):yyyy-MM-dd HH:mm:ss}] app line {i}\n");
        File.WriteAllText(Path.Combine(dir, "app_log.txt"), app.ToString(), new UTF8Encoding(false));
        File.SetLastWriteTime(Path.Combine(dir, "app_log.txt"), now);
        var ui = new StringBuilder();
        for (int i = 29; i >= 0; i--) ui.Append($"{now.ToUniversalTime().AddSeconds(-i * 10).ToString("ddd MMM d HH:mm:ss yyyy", System.Globalization.CultureInfo.InvariantCulture)} UTC - ui line {i}\n");
        File.WriteAllText(Path.Combine(dir, "overlay_ui.txt"), ui.ToString(), new UTF8Encoding(false));
        var said = Inspector.Describe(dir).Replace("\r\n", "\n");
        var own = TimeZoneInfo.Local.GetUtcOffset(now);
        string zone = (own < TimeSpan.Zero ? "-" : "+") + own.Duration().ToString(@"hh\:mm");
        if (own == TimeSpan.Zero)
            Assert.Matches(@"\n  zone \+00:00\n  // '\w+' writes the zone of its times \(\+00:00\) and the others none: those are of the same clock \(the last line of '\w+' is of the minute its file was last written by that clock", said);
        else
            Assert.Matches($@"\n  zone \{zone}\n  // '\w+' writes the zone of its times \(\+00:00\) and the others none: those are of the clock \{zone} \(the last line of '\w+' is of the minute its file was last written by that clock", said);
    }

    [Fact]
    public void A_level_written_with_how_deep_it_is_and_a_whole_number_in_hex()
    {
        var wb = new Workbook("value n = 1\n", TestDirs.New());
        Assert.Contains("=> \"Trace\"", Asked(wb, "level(\"VERBOSE1\")"));
        Assert.Contains("=> \"Debug\"", Asked(wb, "level(\"DEBUG3\")"));
        Assert.Contains("=> \"Info\"", Asked(wb, "level(\"INFO\")"));
        // (A letter and a digit is no level: a code, a name.)
        Assert.Contains("=> \"E1\"", Asked(wb, "level(\"E1\")"));
        Assert.Contains("=> true", Asked(wb, "level(\"VERBOSE2\") < \"Info\""));
        // An exit code of Windows as its log writes it, below nothing, is the 32 bits it is kept in.
        Assert.Contains("=> \"C0000005\"", Asked(wb, "text(number(\"-1073741819\"), \"X8\")"));
        Assert.Contains("=> \"0x40010004\"", Asked(wb, "\"0x\" + text(1073807364, \"x\")"));
        Assert.Contains("=> \"00FF\"", Asked(wb, "text(255, \"X4\")"));
        Assert.Contains("=> true", Asked(wb, "hex(text(3221225477, \"X\")) = 0xC0000005"));
        Assert.Contains("a whole number in hex, \"X8\"", Asked(wb, "text(1.5, \"X\")"));
    }
}
