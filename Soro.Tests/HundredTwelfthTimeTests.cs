using Soro.Mcp;

namespace Soro.Tests;

/// <summary>
/// The 112th trial (DESIGN.md §11.408): each time something happened is a row (`run` of a pair); `gap usual` of rows too
/// few to have one is told; a row no run holds has no number of one; what an overview says of files only the latest of
/// which are kept; and a length of time in an answer as the page says it.
/// </summary>
public class HundredTwelfthTimeTests
{
    // Failures: A twice in a minute, B alone, A alone two days on. A recovers each time, B never.
    const string Read = """
        table 記録 from "log.csv"
          col 時刻 : datetime
          subset 失敗 where 種 = "失敗"
          subset 成功 where 種 = "成功"

        """;

    const string Log = "時刻,元,種,値\n2026-01-01 10:00:00,A,失敗,1\n2026-01-01 10:00:30,B,失敗,2\n2026-01-01 10:01:00,A,失敗,3\n"
        + "2026-01-01 10:02:00,A,成功,4\n2026-01-03 09:00:00,A,失敗,5\n2026-01-03 09:00:10,A,成功,6\n";

    static string Folder(string log = Log)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "log.csv"), log);
        return dir;
    }

    static string Lf(string text) => text.Replace("\r\n", "\n");

    static Workbook Book(string more = "", string log = Log) => new(Lf(Read) + Lf(more), Folder(log));

    static string Ask(Workbook wb, string question) => wb.Query(question).Split("=>")[^1].Trim().Split('\n')[0].Trim();

    static void NoErrors(Workbook wb) => Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);

    const string Runs = """

        pair 回 from 失敗
          run 開始 to 終了 gap 10min
          col 件数 = count(失敗 during this)
          col 回復 = first(成功 after this)

        pair 元別 from 失敗
          by 元
          run 開始 to 終了 gap 10min
          col 件数 = count(失敗 during this same 元)
          col 前から = 開始 - prev(終了 by 元)

        """;

    [Fact]
    public void Each_time_something_happened_is_a_row_whose_ends_are_rows()
    {
        var wb = Book(Runs);
        NoErrors(wb);
        Assert.Equal("2", Ask(wb, "count(回)"));
        Assert.Equal("3", Ask(wb, "first(回).件数"));
        Assert.Equal("1", Ask(wb, "last(回).件数"));
        Assert.Equal("1", Ask(wb, "first(回).開始.値"));
        Assert.Equal("3", Ask(wb, "first(回).終了.値"));
        Assert.Equal("4", Ask(wb, "first(回).回復.値"));
        // (A row alone is both its first and its last.)
        Assert.Equal("5", Ask(wb, "last(回).開始.値"));
        Assert.Equal("5", Ask(wb, "last(回).終了.値"));
        Assert.Equal("0:00:00", Ask(wb, "last(回).終了 - last(回).開始"));
        // Of each `by`, its own.
        Assert.Equal("3", Ask(wb, "count(元別)"));
        Assert.Equal("2", Ask(wb, "first(元別 where 元 = \"A\").件数"));
        Assert.Equal("1", Ask(wb, "first(元別 where 元 = \"B\").件数"));
        Assert.Equal("1d 22:59:00", Ask(wb, "last(元別 where 元 = \"A\").前から"));
        // The words of time are of it, as of any pair.
        Assert.Equal("3", Ask(wb, "count(失敗 during first(回))"));
        Assert.Equal("1", Ask(wb, "count(失敗 after first(回))"));
        Assert.Equal("3", Ask(wb, "first(回 at 2026-01-01 10:00:10).終了.値"));
    }

    [Fact]
    public void A_run_goes_by_a_length_of_the_book_and_leaves_a_row_without_a_time()
    {
        var wb = Book("\nvalue 間 = 40s\n\npair 回 from 失敗\n  by 元\n  run 開始 to 終了 gap 間\n", Log + ",A,失敗,7\n");
        NoErrors(wb);
        Assert.Equal("4", Ask(wb, "count(回)"));
        Assert.Equal("0", Ask(wb, "count(回 where 開始.値 = 7 or 終了.値 = 7)"));
    }

    [Fact]
    public void A_pair_is_told_by_one_of_its_three_ways()
    {
        static string Error(string under) => string.Join("\n", Book("\npair 回 from 失敗\n" + under).Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));
        Assert.Contains("run", Error("  run 開始 to 終了 gap 10min\n  start 始 = 値 = 1\n"));
        Assert.NotEqual("", Error("  start 始 = 値 = 1\n  end 終 = 値 = 3\n  run 開始 to 終了 gap 10min\n"));
        Assert.NotEqual("", Error("  run 開始 to 終了 gap 10min\n  gap 前 to 後 over 1h\n"));
        Assert.NotEqual("", Error("  run 開始 to 終了\n"));
        Assert.Contains("run", Error("  by 元\n"));
        Assert.Contains("belongs under pair", string.Join("\n", new Workbook(Lf(Read) + "table T from 失敗\n  run a to b gap 1h\n", Folder()).Diagnostics.Select(d => d.Message)));
    }

    [Fact]
    public void Too_few_rows_to_have_a_usual_time_are_told()
    {
        const string Few = "SR316";
        var wb = Book("\npair 回 from 失敗\n  run 開始 to 終了 gap usual\n");
        Assert.Equal("1", Ask(wb, "count(回)"));
        Assert.Contains("too few to have a usual time", Assert.Single(wb.Diagnostics, d => d.Code == Few).Message);
        // A question says so with its answer, a page's too, and a length says nothing.
        Assert.Contains("4 rows of '失敗'", Book().Query("countDistinct(runs(失敗.時刻 gap usual))"));
        Assert.Contains("too few", Book().Query("失敗 show n = count() by runs(時刻 gap usual)"));
        Assert.Contains("too few", Book().Query("last(失敗 where runStart(時刻 gap usual)).値"));
        Assert.DoesNotContain("too few", Book().Query("countDistinct(runs(失敗.時刻 gap 10min))"));
        Assert.Single(Book("\npage 所見\n  {{ countDistinct(runs(失敗.時刻 gap usual)) }} 回。\n").Diagnostics, d => d.Code == Few);
        Assert.DoesNotContain(Book(Runs).Diagnostics, d => d.Code == Few);
        // Rows of one hour are one run by any length one would say; and of rows enough, usual is what it says.
        var near = string.Join("\n", Log.Split('\n').Take(4)) + "\n";
        Assert.DoesNotContain("too few", Book("", near).Query("countDistinct(runs(失敗.時刻 gap usual))"));
        var many = Log + string.Concat(Enumerable.Range(0, 30).Select(i => $"2026-01-05 09:{i:00}:00,A,失敗,{i}\n"));
        Assert.DoesNotContain("too few", Book("", many).Query("countDistinct(runs(失敗.時刻 gap usual))"));
        // Of several writers, one that writes enough: the rare one beside it is not told of.
        Assert.DoesNotContain("too few", Book("", many).Query("countDistinct(runs(失敗.時刻 gap usual by 元))"));
    }

    [Fact]
    public void A_row_a_run_does_not_count_is_in_none()
    {
        var wb = Book("\ntable T from 記録\n  col 回 = runs(時刻 gap 10min where 元 = \"A\")\n");
        NoErrors(wb);
        Assert.Equal("1", Ask(wb, "count(T where 回 is empty)"));
        Assert.Equal("2", Ask(wb, "countDistinct(T.回)"));
        // (B's one row, after A's first: neither 0 nor the number of the run before it.)
        Assert.Equal("1", Ask(wb, "countDistinct(runs(記録.時刻 gap 10min where 元 = \"B\"))"));
    }

    // The line of an inner subset, and of `others`, is as it was when the name it reads changes: the formula made of it
    // read the name there had been (random edits, number 1498; it was so since §11.407).
    [Fact]
    public void A_subset_named_otherwise_is_read_so_by_those_under_and_beside_it()
    {
        const string book = "\ntable T from 記録\n  subset 外側 where 値 > 1\n    subset 内側 where 種 = \"失敗\"\n    others 残り\n\npair 回 from 記録\n  by 元\n  run 開始 to 終了 gap 10min\n  col 末 = 終了.値\n\nvalue v = count(残り)\n";
        var dir = Folder();
        var before = new Workbook(Lf(Read + book), dir);
        NoErrors(before);
        foreach (var (was, now) in new[] { ("外側", "外"), ("内側", "中"), ("終了", "最後"), ("10min", "20s"), ("  by 元\n", "") })
        {
            var text = Lf(Read + book).Replace(was, now);
            var opened = new Workbook(text, dir);
            NoErrors(opened);
            Equivalence.Same(opened, new Workbook(text, dir, previous: before), $"{was} → {now}");
        }
    }

    [Fact]
    public void A_length_of_time_is_answered_as_the_page_says_it_too()
    {
        Assert.Equal("1d 23:00:10 (on a page: 1日23時間)", Ask(Book("\nbook\n  spans \"d日h時間m分s秒\"\n"), "max(記録.時刻) - min(記録.時刻)"));
        Assert.Equal("1d 23:00:10", Ask(Book(), "max(記録.時刻) - min(記録.時刻)"));
        Assert.Contains("value 窓 = 0:05:00 (on a page: 5分)", TextReport.Render(Book("\nbook\n  spans \"d日h時間m分s秒\"\n\nvalue 窓 = 5min\n")));
    }

    static string Files(Func<int, string, string> begin, string first)
    {
        var dir = TestDirs.New();
        for (int i = 0; i < 6; i++)
            foreach (var kind in new[] { "Update", "Install" })
                File.WriteAllText(Path.Combine(dir, $"{kind}_{i}.log"), $"{begin(i, kind)} 09:00:00 {first}\n{begin(i, kind)} 09:00:05 done\n");
        return dir;
    }

    const string ByName = "table logs from \"*.log\"\n  filename \"{種類}_{番:int}.log\"\n  format \"{時刻:datetime} {内容}\"\n  hide 番\n  col 元 = file()\n";

    [Fact]
    public void An_overview_says_where_only_the_latest_files_are_kept()
    {
        static string Of(Func<int, string, string> begin, string first = "start") => new Workbook(ByName, Files(begin, first)).Query("logs overview");
        const string Kept = "Only the latest files are kept, it seems";
        // As many of each, begun months apart.
        var said = Of((i, kind) => kind == "Update" ? $"2026-0{i + 1}-01" : $"2026-06-0{i + 1}");
        Assert.Contains(Kept, said);
        Assert.Contains("6 of each of", said);
        // Written together: each run writes one of each, and nothing says one was removed.
        Assert.DoesNotContain(Kept, Of((i, _) => $"2026-0{i + 1}-01"));
        // Unless a file's first row names one that is gone.
        Assert.Contains("names Update_99.log, which is not among them", Of((i, _) => $"2026-0{i + 1}-01", "removing C:\\Logs\\Update_99.log"));
        Assert.DoesNotContain(Kept, Of((i, _) => $"2026-0{i + 1}-01", "opened C:\\Logs\\Update_3.log"));
    }

    [Fact]
    public void The_first_part_of_reading_logs_writes_a_book_that_holds()
    {
        var guide = Lf(BookTools.ReadGuide("tasks:logs"));
        var book = System.Text.RegularExpressions.Regex.Match(guide, @"what most first books come to\):\n\n````\n(.*?)````", System.Text.RegularExpressions.RegexOptions.Singleline).Groups[1].Value;
        Assert.NotEqual("", book);
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), "2026-01-01 10:00:05 [WARN] connect timed out\n2026-01-01 10:01:05 [ERROR] connect timed out\n2026-01-01 10:02:00 [INFO] connected\n"
            + "2026-01-02 10:00:05 [WARN] connect timed out\n2026-01-02 10:00:09 [INFO] connected\n2026-01-02 10:00:19 [ERROR] access denied\n");
        var wb = new Workbook(book.Replace("folder \"C:/…/Logs\"\n", ""), dir);
        Assert.Empty(wb.Diagnostics.Select(d => d.Code + " " + d.Message));
        var said = TextReport.Render(wb);
        Assert.Contains("3 rows in 2 episodes", said);
        Assert.Contains("3 of 3 hold", said);
    }
}