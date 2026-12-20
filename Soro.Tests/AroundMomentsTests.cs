using System.Text;

namespace Soro.Tests;

/// <summary>
/// `around` of a row's condition (a subset's, an aggregate's) takes the moments a table's `where` takes (DESIGN.md
/// §11.350): several, with commas (`around A, B within 1s`), the rows of a table by its name (`around 落ち within 1s`,
/// a subset too), a column of times of one (`around 落ちt.時刻 within 1s`). It took one row or time.
/// </summary>
public class AroundMomentsTests
{
    const string Log = "[2026-11-18 08:00:00] start\n[2026-11-18 08:00:01] fail\n[2026-11-18 08:00:01] crash code 5\n"
        + "[2026-11-18 08:00:30] fail\n[2026-11-18 09:30:00] fail\n[2026-11-18 09:30:00] ok\n";

    const string Table = "table 全体 from \"app.log\"\n  format \"[{時刻:datetime}] {内容}\"\n  subset 落ち where 内容 starts \"crash\"\n";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return dir;
    }

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ")[^1].Trim();

    [Fact]
    public void A_subset_and_an_aggregate_take_the_moments_a_table_takes()
    {
        var wb = new Workbook(Table
            + "  subset 前後 where 内容 != \"start\" around 落ち within 1s\n"
            + "  subset 二つ where 内容 = \"fail\" around 最初の失敗, 2026-11-18 09:30:00 within 1s\n"
            + "  subset 列 where 内容 = \"fail\" around 落ちt.時刻 within 1s\n"
            + "table 落ちt from 全体\n  where 落ち\n"
            + "mark 最初の失敗 = first(全体 where 内容 = \"fail\")\n"
            + "table 前後t from 全体\n  where 内容 != \"start\" around 落ち within 1s\n", Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (The same rows as the table's `where` keeps.)
        Assert.Equal(Answer(wb, "count(前後t)"), Answer(wb, "count(前後)"));
        Assert.Equal("2", Answer(wb, "count(前後)"));
        Assert.Equal("2", Answer(wb, "count(二つ)"));
        Assert.Equal("1", Answer(wb, "count(列)"));
        // (An aggregate's condition alike; `before … after …` too.)
        Assert.Equal("1", Answer(wb, "count(全体 where 内容 = \"fail\" around 落ち within 1s)"));
        Assert.Equal("1", Answer(wb, "count(全体 where 内容 = \"fail\" around 落ち, 最初の失敗 within 1s)"));
        Assert.Equal("2", Answer(wb, "count(全体 where 内容 = \"fail\" around 落ち before 0s after 1min)"));
        // (Of the rows a condition keeps, as a table's `where` takes them; and the same moments in a question.)
        Assert.Equal("1", Answer(wb, "count(全体 where 内容 = \"fail\" around (全体 where 内容 starts \"crash\").時刻 within 1s)"));
        var subset = new Workbook(Table + "  subset 条件つき where 内容 != \"start\" around (全体 where 内容 starts \"crash\").時刻 within 1s\n", Dir());
        Assert.Equal("2", Answer(subset, "count(条件つき)"));
        Assert.Contains("2 rows within 1s of 1 moments", subset.Query("全体 where 内容 != \"start\" around (全体 where 内容 starts \"crash\").時刻 within 1s"));
        // (A comma after `within` is the aggregate's, as before.)
        Assert.Equal("true", Answer(wb, "all(全体 where 内容 = \"fail\" around 最初の失敗 within 1s, 時刻 > 2026-01-01)"));
    }

    // (Moments that are the rows of a table are the same whatever row asks: the aggregate is counted once for all, as
    // one of a time written. Of the rows a condition keeps that reads the row asking, on each row. DESIGN.md §11.352.)
    [Fact]
    public void Moments_of_the_rows_of_a_table_are_counted_once_and_come_to_what_each_row_would()
    {
        const string columns = "  col 近く = count(where 内容 = \"fail\" around 落ち within 1min)\n"
            + "  col 毎行 = count(where 内容 = \"fail\" and 時刻 > this.時刻 - 1d around 落ち within 1min)\n"
            + "  col 後 = count(where 内容 = \"fail\" and 時刻 >= this.時刻 around 落ち, (全体 where 内容 = \"ok\").時刻 within 1min)\n";
        var wb = new Workbook(Table + columns, Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("12", Answer(wb, "sum(全体.近く)"));
        Assert.Equal("12", Answer(wb, "sum(全体.毎行)"));
        // (Of the row asking, each its own: of the 3 fails near the moments, those from that row on: 3, 3, 3, 2, 1, 1.)
        Assert.Equal("13", Answer(wb, "sum(全体.後)"));

        // (And what was counted once is counted again when the rows of the subset change.)
        var work = Dir();
        string path = Path.Combine(work, "book.soro");
        string one = Table + columns, other = one.Replace("starts \"crash\"\n", "= \"ok\"\n");
        Assert.NotEqual(one, other);
        static string Seen(string path) { var book = BookCache.Get(path).Book; lock (book) return Equivalence.Seen(book); }
        foreach (var text in new[] { one, other, one })
        {
            File.WriteAllText(path, text);
            Assert.Equal(Equivalence.Seen(new Workbook(text, work)), Seen(path));
        }
    }

    // (Counted on each row, 8,000 rows took some 17 seconds, rows times rows; once for all, well under one.)
    [Fact]
    public void Moments_of_the_rows_of_a_table_over_many_rows_are_counted_at_once()
    {
        var dir = TestDirs.New();
        var log = new StringBuilder();
        var start = new DateTime(2027, 1, 1);
        for (int i = 0; i < 8000; i++) log.Append($"[{start.AddSeconds(i * 7):yyyy-MM-dd HH:mm:ss}] {(i % 97 == 0 ? "crash" : i % 3 == 0 ? "fail" : "ok")} {i}\n");
        File.WriteAllText(Path.Combine(dir, "app.log"), log.ToString(), new UTF8Encoding(false));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var wb = new Workbook(Table + "  col 近く = count(where 内容 starts \"fail\" around 落ち within 1min)\n", dir);
        string answer = Answer(wb, "max(全体.近く)");
        clock.Stop();
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.NotEqual("0", answer);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"{clock.Elapsed}");
    }

    [Fact]
    public void What_is_wrong_with_several_moments_is_said()
    {
        // (How the rows a condition keeps are written, said wherever `around` stands: of a subset too, as the book is read.)
        var unbracketed = new Workbook(Table + "  subset 近く where 内容 != \"start\" around 全体.時刻 where 内容 starts \"crash\" within 1s\n", Dir());
        Assert.Contains(unbracketed.Diagnostics, d => d.Code == "SR111" && d.Message.Contains("are written in brackets: around (全体 where 内容 starts \"crash\").時刻"));
        // (A table's `where` reads its `around` as the book is read: several moments, and what is wrong at its line.)
        var table = new Workbook(Table + "mark 最初の失敗 = first(全体 where 内容 = \"fail\")\ntable 周り from 全体\n  where 内容 = \"fail\" around 落ち, 最初の失敗 within 1s\n", Dir());
        Assert.DoesNotContain(table.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("1", Answer(table, "count(周り)"));
        Assert.Contains(new Workbook(Table + "table 周り from 全体\n  where around 落ち within soon\n", Dir()).Diagnostics, d => d.Message.Contains("unknown name 'soon'") && d.Message.Contains("how far is a length of time: `within 30s`, or `before 10s after 3min`"));
        var pivot = new Workbook(Table + "pivot 日別 from 全体\n  rows 日 = 時刻.date\n  col n = count()\nvalue x = count(全体 around 日別 within 1s)\n", Dir());
        Assert.Contains(pivot.Diagnostics, d => d.Message.Contains("the rows of the pivot '日別' stand for times from one to another"));
        // (A moment whose time cannot be told is said, not passed over: which rows are about it is not known either.)
        var failed = new Workbook(Table + "table 落ちt from 全体\n  where 落ち\n  col 時 = 時刻 + 未知\nvalue x = count(全体 around 落ちt.時 within 1s)\n", Dir());
        Assert.Contains(failed.Diagnostics, d => d.Message.Contains("a moment of `around`, cannot be told"));
        var noTime = new Workbook(Table + "table 名前\n  col 名 : text\n  - \"a\"\nvalue x = count(全体 around 名前 within 1s)\n", Dir());
        Assert.Contains(noTime.Diagnostics, d => d.Message.Contains("'名前' has no column of times to be moments of"));
    }

    // (What the moments are read of changes: the rows about them are what the book opened anew says.)
    [Fact]
    public void A_book_changed_in_its_moments_is_what_it_is_opened_anew()
    {
        var dir = Dir();
        string path = Path.Combine(dir, "book.soro");
        const string rest = "  subset 前後 where 内容 != \"start\" around 落ち within 1s\nvalue n = count(前後)\nvalue m = count(全体 where 内容 = \"fail\" around 落ち, 2026-11-18 09:30:00 before 0s after 1h)\n";
        string[] versions =
        [
            Table + rest,
            Table.Replace("starts \"crash\"", "has \"fail\"") + rest,
            Table.Replace("starts \"crash\"", "= \"ok\"") + rest,
            Table + rest.Replace("within 1s", "within 1h"),
            Table + rest.Replace("around 落ち within 1s", "around (全体 where 内容 has \"fail\").時刻 within 1s"),
            Table + rest,
        ];
        static string Seen(string path) { var wb = BookCache.Get(path).Book; lock (wb) return Equivalence.Seen(wb); }
        foreach (var text in versions)
        {
            File.WriteAllText(path, text);
            var anew = new Workbook(text, dir);
            Assert.DoesNotContain(anew.Diagnostics, d => d.Severity == Severity.Error);
            Assert.Equal(Equivalence.Seen(anew), Seen(path));
        }
    }
}
