using System.Text;

namespace Soro.Tests;

/// <summary>
/// `subset NAME where CONDITION` under a table (DESIGN.md §11.349): one line, read as a condition of a row (`where NAME`,
/// `not NAME`, `count(where NAME)` in a pivot) and as the rows it keeps (`count(NAME)`, `first(NAME).at`, `NAME show …`,
/// `{{ NAME }}`). It replaced a condition's column `hidden col NAME = CONDITION` and a mark of rows at the margin
/// `mark NAME = TABLE where CONDITION`, which are refused with the line to write.
/// </summary>
public class SubsetTests
{
    const string Log = "[2026-10-24 02:39:00] Update: start\n"
        + "[2026-10-24 02:39:34] Update: result hr=0x8020006F\n"
        + "[2026-10-24 02:40:00] Install: result hr=0x8020006F\n"
        + "[2026-10-24 02:41:59] Update: result hr=0x00000000\n"
        + "[2026-10-24 02:42:01] Install: result hr=0x00000000\n"
        + "[2026-10-24 03:00:00] Update: done\n";

    const string Table = "table logs from \"app.log\"\n  format \"[{時刻:datetime}] {元}: {内容}\"\n  find 内容 \"result hr={結果:hex}\"\n";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), Log, new UTF8Encoding(false));
        return dir;
    }

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ")[^1].Trim();

    // A marked subset of a subset whose condition names nothing: what is wrong is said once, of the subset that names
    // it. The mark said it again, of the rows the inner condition holds of ("mark: `where 失敗` cannot be told for 2 of
    // the 6 rows"): 15 of the books of Soro-Lab's r112 to r127 got an error more. DESIGN.md §11.461.
    [Fact]
    public void What_a_subset_cannot_tell_is_not_said_again_of_the_mark_of_a_subset_of_it()
    {
        var wb = new Workbook(Table + "  subset 警告以上 where 重さ >= \"Warn\"\n    marked subset 失敗 where 結果 = 0x8020006F\n", Dir());
        var errors = wb.Diagnostics.Where(d => d.Severity == Severity.Error).ToList();
        Assert.Contains(errors, d => d.Message.Contains("unknown name '重さ'"));
        Assert.DoesNotContain(errors, d => d.Message.StartsWith("mark:", StringComparison.Ordinal));
        // (What the mark's own condition names wrongly is said of the mark.)
        var own = new Workbook(Table + "  mark where 結果 = 0x8020006F and 重さ >= \"Warn\"\n", Dir());
        Assert.Contains(own.Diagnostics, d => d.Message.StartsWith("mark: unknown name '重さ'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_subset_is_a_condition_of_a_row_and_the_rows_it_keeps()
    {
        var wb = new Workbook(Table + "  subset 失敗 where 結果 = 0x8020006F\n  subset 成功 where 結果 = 0x00000000\n"
            + "mark 最後の失敗 = last(失敗)\nmark 回復 = first(logs where 成功 and 元 = 最後の失敗.元 after 最後の失敗)\n"
            + "pivot 書き手 from logs\n  rows 元\n  col 失敗数 = count(where 失敗)\n", Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // (Of a row: a condition.)
        Assert.Equal("2", Answer(wb, "count(logs where 失敗)"));
        Assert.Equal("4", Answer(wb, "count(logs where not 失敗)"));
        Assert.Equal("1", Answer(wb, "sum(書き手.失敗数 where 元 = \"Update\")"));
        // (Where rows are meant: the rows.)
        Assert.Equal("2", Answer(wb, "count(失敗)"));
        Assert.Equal("\"app.log:2\"", Answer(wb, "first(失敗).at"));
        Assert.Contains("02:40:00", wb.Query("失敗 show 時刻, 元"));
        Assert.Contains("Install", wb.Embed("{{ 失敗 show 元 }}"));
        // (In a row of the table as anywhere: `last(失敗).元` within a condition of logs is the last of those rows.)
        Assert.Equal("\"app.log:5\"", Answer(wb, "回復.at"));
        Assert.Equal("\"app.log:5\"", Answer(wb, "first(logs where 成功 and 元 = last(失敗).元 after last(失敗)).at"));
        // (A column of its rows, `失敗.時刻`: in an aggregate, anywhere; alone it is a whole column, said with the ways to
        // say one of it, and on a row of logs with the row's own.)
        Assert.Equal("2026-10-24 02:40:00", Answer(wb, "max(失敗.時刻)"));
        Assert.Contains("02:40:00", wb.Query("logs show 時刻, m = max(失敗.時刻) where 元 = \"Update\""));
        Assert.Contains("SR207", wb.Query("失敗.時刻"));
        var onARow = wb.Query("logs show 時刻, x = 失敗.時刻 top 1");
        Assert.Contains("'失敗.時刻' is a whole column of the rows of the subset '失敗'", onARow);
        Assert.Contains("of one, first(失敗).時刻, last(失敗).時刻; of this row, `時刻`", onARow);
        // (Not shown, no tab, no star.)
        var logs = wb.FindTable("logs")!;
        Assert.DoesNotContain(logs.Shown, c => c.Name is "失敗" or "成功");
        Assert.Equal(["logs", "書き手"], BookModel.Build(wb).Tables.Select(t => t.Name));
        // (The stars are those of the two marks of one row each, 最後の失敗 and 回復: the subset's first row has none.)
        Assert.Equal([2, 4], Enumerable.Range(0, logs.RowCount).Where(r => wb.IsMarked(logs, r)));
        // (Starred, said under the table.)
        var starred = new Workbook(Table + "  subset 失敗 where 結果 = 0x8020006F\n  mark where 失敗\n", Dir());
        Assert.Equal(2, Enumerable.Range(0, logs.RowCount).Count(r => starred.IsMarked(starred.FindTable("logs")!, r)));
    }

    [Fact]
    public void A_condition_named_another_way_is_refused_with_the_subset_to_write()
    {
        var column = new Workbook(Table + "  hidden col 失敗 = 結果 = 0x8020006F\n", Dir());
        Assert.Contains(column.Diagnostics, d => d.Code == "SR110" && d.Message.Contains("a condition by a name is a subset: subset 失敗 where 結果 = 0x8020006F"));
        var marked = new Workbook(Table + "mark 失敗 = logs where 結果 = 0x8020006F\n", Dir());
        Assert.Contains(marked.Diagnostics, d => d.Message.Contains("`subset 失敗 where 結果 = 0x8020006F` under 'logs'"));
        var assigned = new Workbook(Table + "  subset 失敗 = 結果 = 0x8020006F\n", Dir());
        Assert.Contains(assigned.Diagnostics, d => d.Message.Contains("a subset says the condition its rows keep after `where`: subset 失敗 where 結果 = 0x8020006F"));
        // (What stays: a hidden column of what is no condition, and a column of a condition that is shown.)
        Assert.DoesNotContain(new Workbook(Table + "  hidden col 長さ = len(内容)\n  col 失敗 = 結果 = 0x8020006F\n", Dir()).Diagnostics, d => d.Severity == Severity.Error);
    }

    // (A subset's rows are all of them: by groups, `count(失敗)` gave each group the count of the whole.)
    [Fact]
    public void A_subset_counted_by_groups_says_which_rows_are_meant()
    {
        var wb = new Workbook(Table + "  subset 失敗 where 結果 = 0x8020006F\npivot 書き手 from logs\n  rows 元\n  col n = count(失敗)\n", Dir());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR216" && d.Message.Contains("of each group's rows, count(where 失敗); of all of them, count(logs where 失敗)"));
        Assert.Contains("count(where 失敗)", wb.Query("logs show n = count(失敗) by 元"));
        Assert.Equal("2", Answer(wb, "count(logs where 失敗)"));
    }

    [Fact]
    public void A_subset_is_of_a_pivot_and_ends_with_words_of_time()
    {
        var wb = new Workbook(Table + "  subset 失敗 where 結果 = 0x8020006F\n"
            + "  subset 直後 where 内容 starts \"result\" around first(失敗) before 0s after 30s\n"
            + "  subset 後 where 結果 is not empty after last(失敗)\n"
            + "pivot 書き手 from logs\n  rows 元\n  col n = count()\n  subset 多い where n >= 3\n", Dir());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("2", Answer(wb, "count(直後)"));
        Assert.Equal("2", Answer(wb, "count(後)"));
        Assert.Equal("\"Update\"", Answer(wb, "first(多い).元"));
        Assert.Equal("1", Answer(wb, "count(書き手 where 多い)"));
    }

    // A preview's "show again" of a subset's column: no line of `hidden col` to take the word off.
    [Fact]
    public void A_subset_is_no_column_to_show_again()
    {
        const string book = Table + "  subset 失敗 where 結果 = 0x8020006F\n";
        var dir = Dir();
        var wb = new Workbook(book, dir);
        var change = GridEditor.Unhide(wb, Path.Combine(dir, "b.soro"), book, wb.FindTable("logs")!, "失敗");
        Assert.False(change.Ok);
        Assert.Contains("'失敗' is a subset", change.Message);
    }

    // (Changed and taken away, as the book is opened anew each way.)
    [Fact]
    public void A_book_changed_in_its_subsets_is_what_it_is_opened_anew()
    {
        var dir = Dir();
        string path = Path.Combine(dir, "book.soro");
        const string rest = "mark 最後の失敗 = last(失敗)\nvalue n = count(logs where 結果 is not empty after 最後の失敗)\n";
        string[] versions =
        [
            Table + "  subset 失敗 where 結果 = 0x8020006F\n" + rest,
            Table + "  subset 失敗 where 結果 = 0x8020006F and 元 = \"Update\"\n" + rest,
            Table + "  subset 失敗 where 結果 = 0x8020006F\n  subset 成功 where 結果 = 0x00000000\n" + rest + "value m = count(成功 after 最後の失敗)\n",
            Table + "  subset 失敗 where 内容 has \"8020006F\"\n" + rest,
            Table + "  subset 失敗 where 結果 = 0x8020006F\n" + rest,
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
